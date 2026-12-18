#!/usr/bin/env python3
"""Owner-operated OAuth and an allowlisted Demo-only command for Work/Codex."""
import argparse
from contextlib import contextmanager
import ctypes
from ctypes import wintypes
from getpass import getpass
from hmac import compare_digest
import http.client
from http.server import BaseHTTPRequestHandler, HTTPServer
import json
import os
from pathlib import Path
from secrets import randbelow, token_urlsafe
import sys
from tempfile import NamedTemporaryFile
from time import monotonic, sleep, time
from urllib.parse import parse_qs, urlencode, urlsplit
import webbrowser

import fnear_open_api_sample as market

HOST = "127.0.0.1"
PORT = 17643
CALLBACK = "/harmonybot/oauth/callback"
REDIRECT = f"http://{HOST}:{PORT}{CALLBACK}"
AUTHORIZE = "https://id.ctrader.com/my/settings/openapi/grantingaccess/"
TOKEN_HOST = "openapi.ctrader.com"
MAX_REPLY = 65_536


class Rejected(Exception):
    pass


def require(value, stage):
    if not value:
        raise Rejected(stage)


class Blob(ctypes.Structure):
    _fields_ = [("size", wintypes.DWORD), ("data", ctypes.c_void_p)]


def dpapi(data, decrypt=False):
    """Use Windows DPAPI's current-user scope and forbid interactive API prompts."""
    require(sys.platform == "win32", "WINDOWS_VAULT_HOST_REQUIRED")
    library = ctypes.WinDLL("crypt32", use_last_error=True)
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.LocalFree.argtypes = (ctypes.c_void_p,)
    kernel.LocalFree.restype = ctypes.c_void_p
    function = library.CryptUnprotectData if decrypt else library.CryptProtectData
    function.argtypes = (ctypes.POINTER(Blob), ctypes.c_void_p, ctypes.c_void_p,
                         ctypes.c_void_p, ctypes.c_void_p, wintypes.DWORD, ctypes.POINTER(Blob))
    function.restype = wintypes.BOOL
    buffer = ctypes.create_string_buffer(data)
    source = Blob(len(data), ctypes.cast(buffer, ctypes.c_void_p))
    output = Blob()
    try:
        require(function(ctypes.byref(source), None, None, None, None, 1, ctypes.byref(output)),
                "DPAPI_OPERATION_FAILED")
        return ctypes.string_at(output.data, output.size)
    finally:
        ctypes.memset(buffer, 0, len(buffer))
        if output.data:
            ctypes.memset(output.data, 0, output.size)
            kernel.LocalFree(output.data)


class Vault:
    def __init__(self, root, protect=dpapi):
        self.root = root
        self.path = root / "oauth.dpapi"
        self.protect = protect

    def load(self):
        require(self.path.is_file(), "OAUTH_VAULT_EMPTY")
        return json.loads(self.protect(self.path.read_bytes(), decrypt=True))

    def save(self, values):
        encrypted = self.protect(json.dumps(values, separators=(",", ":")).encode())
        temporary = None
        try:
            with NamedTemporaryFile(dir=self.root, prefix=".oauth-", delete=False) as handle:
                temporary = Path(handle.name)
                handle.write(encrypted)
                handle.flush()
                os.fsync(handle.fileno())
            os.replace(temporary, self.path)
        finally:
            if temporary is not None:
                temporary.unlink(missing_ok=True)

    @contextmanager
    def locked(self):
        import msvcrt
        self.root.mkdir(parents=True, exist_ok=True)
        with (self.root / "oauth.lock").open("ab+") as handle:
            handle.seek(0)
            if not handle.read(1):
                handle.write(b"\0")
                handle.flush()
            handle.seek(0)
            try:
                msvcrt.locking(handle.fileno(), msvcrt.LK_NBLCK, 1)
            except OSError:
                raise Rejected("OAUTH_SESSION_ALREADY_RUNNING") from None
            try:
                yield
            finally:
                handle.seek(0)
                msvcrt.locking(handle.fileno(), msvcrt.LK_UNLCK, 1)


def connect_token_endpoint():
    # A retry before the HTTP request is sent cannot consume a code or rotate a token.
    for attempt in range(3):
        connection = http.client.HTTPSConnection(TOKEN_HOST, timeout=4)
        try:
            connection.connect()
            return connection
        except (TimeoutError, ConnectionRefusedError, ConnectionResetError):
            connection.close()
            if attempt == 2:
                raise Rejected("TOKEN_ENDPOINT_UNREACHABLE") from None
            sleep(0.25 * 2 ** attempt + randbelow(200) / 1000)
        except OSError:
            connection.close()
            raise


def exchange(config, *, code=None, refresh=None):
    require(bool(code) != bool(refresh), "TOKEN_GRANT_INVALID")
    params = {"client_id": config["client_id"], "client_secret": config["client_secret"]}
    if code:
        params.update(grant_type="authorization_code", code=code, redirect_uri=REDIRECT)
    else:
        params.update(grant_type="refresh_token", refresh_token=refresh)
    # http.client does not follow redirects or read proxy variables.
    connection = connect_token_endpoint()
    try:
        connection.request("GET" if code else "POST", "/apps/token?" + urlencode(params),
                           headers={"Accept": "application/json", "Cache-Control": "no-store"})
        with connection.getresponse() as response:
            require(response.status in (200, 400, 401), "TOKEN_HTTP_FAILED")
            status = response.status
            raw = response.read(MAX_REPLY + 1)
            require(len(raw) <= MAX_REPLY, "TOKEN_RESPONSE_TOO_LARGE")
    finally:
        connection.close()
    result = json.loads(raw)
    upstream_error = str(result.get("errorCode") or result.get("error") or "").upper()
    if upstream_error in {"INVALID_GRANT", "INVALID_TOKEN", "ACCESS_TOKEN_INVALID", "CH_ACCESS_TOKEN_INVALID"}:
        raise Rejected("OAUTH_REAUTHORIZATION_REQUIRED")
    require(status == 200 and not upstream_error
            and str(result.get("tokenType", "")).lower() == "bearer",
            "TOKEN_RESPONSE_REJECTED")
    access = result.get("accessToken")
    replacement = result.get("refreshToken")
    lifetime = result.get("expiresIn")
    require(all(isinstance(x, str) and 0 < len(x) <= 16_384 for x in (access, replacement))
            and type(lifetime) is int and lifetime > 0, "TOKEN_FIELDS_INVALID")
    return {"access": access, "refresh": replacement, "expires": int(time()) + lifetime}


class Callback(HTTPServer):
    def __init__(self, state, finish, address=(HOST, PORT)):
        self.expected_state = state
        self.finish = finish
        self.complete = False
        self.failed = False
        super().__init__(address, CallbackHandler)
        self.timeout = 0.3

    def get_request(self):
        connection, address = super().get_request()
        connection.settimeout(3)
        return connection, address

    def handle_error(self, request, client_address):
        # Suppress exception text and requests containing OAuth query parameters.
        pass


class CallbackHandler(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def reply(self, status, text, *, location=None):
        body = text.encode()
        self.send_response(status)
        self.send_header("Content-Type", "text/plain; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.send_header("Referrer-Policy", "no-referrer")
        if location:
            self.send_header("Location", location)
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        require_host = f"{HOST}:{self.server.server_port}"
        if self.headers.get("Host") != require_host:
            self.reply(400, "Unexpected callback host.")
            return
        try:
            cursor = urlsplit(self.path)
            params = parse_qs(cursor.query, max_num_fields=12)
        except ValueError:
            self.reply(400, "Invalid callback.")
            return
        if cursor.path == "/harmonybot/oauth/complete" and self.server.complete:
            self.reply(200, "Read-only Demo OAuth verified. Close this tab.")
            return
        if cursor.path != CALLBACK or cursor.netloc or self.server.complete or self.server.failed:
            self.reply(404, "Callback unavailable.")
            return
        states = params.get("state", [])
        codes = params.get("code", [])
        if (len(states) != 1 or not states[0].isascii()
                or not compare_digest(states[0], self.server.expected_state)):
            self.reply(400, "OAuth state missing or invalid.")
            return
        if len(codes) != 1 or not 0 < len(codes[0]) <= 2048 or "error" in params:
            self.server.failed = True
            self.reply(400, "Authorization was not granted.")
            return
        try:
            self.server.finish(codes[0])
        except Exception:
            self.server.failed = True
            self.reply(502, "OAuth verification failed. Check the local status.")
            return
        self.server.complete = True
        self.reply(303, "OAuth verified.", location="/harmonybot/oauth/complete")


def verify(config, token, output=None):
    import websockets
    from websockets.sync.client import connect
    require(websockets.__version__ == "16.0", "WEBSOCKET_VERSION_MISMATCH")
    with connect(market.DEMO, proxy=None, open_timeout=12, close_timeout=2,
                 max_size=4 * 1024 * 1024) as ws:
        call, symbol_id, digits = market.verify_demo(
            market.OpenApi(ws), config["client_id"], config["client_secret"], token,
            config["demo_login"], historical_start=market.START if output else None)
        if output:
            require(output.parent.is_dir() and not output.exists(), "CUSTODY_DESTINATION_INVALID")
            files = {}
            manifest = market.capture(call, symbol_id, digits, files, market.utc(int(time() * 1000)))
            manifest.update(contract=market.CONTRACT, protocol_commit=market.PROTO,
                            scope="accounts", broker="FxPro", symbol=market.SYMBOL, digits=digits,
                            custody="sample-only", replay_compatible=False,
                            tick_merge="separate sides; same-ms cross-side sequence unknown")
            return {"status": "SAMPLE_CAPTURED_AWAITING_QUALITY_AND_RESTORE",
                    "encrypted_sha256": market.seal(files, manifest, output)}
        return {"status": "PASS", "scope": "accounts", "broker": "FxPro",
                "environment": "Demo", "symbol": market.SYMBOL, "symbol_id": symbol_id, "digits": digits}


def health_check(vault):
    require(vault.protect(vault.protect(b"HarmonyBot health probe"), decrypt=True)
            == b"HarmonyBot health probe", "VAULT_PROBE_FAILED")
    connection = connect_token_endpoint()
    connection.close()
    import websockets
    from websockets.sync.client import connect
    require(websockets.__version__ == "16.0", "WEBSOCKET_VERSION_MISMATCH")
    with connect(market.DEMO, proxy=None, open_timeout=8, close_timeout=2,
                 max_size=4 * 1024 * 1024):
        pass
    receipt = {"status": "PASS", "demo_transport": "PASS", "token_endpoint_tls": "PASS",
               "local_vault_probe": "PASS", "vault_record_exists": vault.path.is_file()}
    if vault.path.is_file():
        remaining = vault.load()["expires"] - int(time())
        receipt["expiry"] = "refresh_due" if remaining <= 60 else "valid"
    return receipt


def owner_config():
    require(sys.stdin.isatty(), "OWNER_LOCAL_TERMINAL_REQUIRED")
    config = {"client_id": getpass("cTrader Client ID: ").strip(),
              "client_secret": getpass("cTrader Client Secret: ").strip(),
              "demo_login": int(getpass("FxPro Demo login number: ").strip())}
    require(config["client_id"] and config["client_secret"] and config["demo_login"] > 0,
            "OWNER_APPLICATION_INPUTS_REQUIRED")
    return config


def authorize(vault):
    require(not vault.path.exists(), "EXISTING_VAULT_REQUIRES_OWNER_REVIEW")
    require(vault.protect(vault.protect(b"HarmonyBot DPAPI preflight"), decrypt=True)
            == b"HarmonyBot DPAPI preflight", "VAULT_PROBE_FAILED")
    config = owner_config()
    state = token_urlsafe(32)

    def finish(code):
        config.update(exchange(config, code=code))
        verify(config, config["access"])
        vault.save(config)
        require(vault.load() == config, "VAULT_READ_AFTER_WRITE_FAILED")

    url = AUTHORIZE + "?" + urlencode({"client_id": config["client_id"], "redirect_uri": REDIRECT,
                                       "scope": "accounts", "product": "web", "state": state})
    with Callback(state, finish) as server:
        require(webbrowser.open(url, new=1), "OWNER_BROWSER_OPEN_FAILED")
        deadline = monotonic() + 180
        while not server.complete and not server.failed and monotonic() < deadline:
            server.handle_request()
        require(server.complete, "CALLBACK_OR_VERIFICATION_INCOMPLETE")
        # Serve the clean redirect without prolonging the authorization listener.
        deadline = monotonic() + 1
        while monotonic() < deadline:
            server.handle_request()
    return {"status": "PASS", "scope": "accounts", "persisted": True}


def current(vault, *, force=False, exchanger=exchange):
    config = vault.load()
    if force or config["expires"] <= time() + 60:
        replacement = exchanger(config, refresh=config["refresh"])
        config.update(replacement)
        vault.save(config)
        require(vault.load() == config, "VAULT_READ_AFTER_WRITE_FAILED")
    return config


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("health-check", "playground-check", "authorize", "verify", "refresh", "sample"))
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    try:
        require(sys.platform == "win32" and os.environ.get("LOCALAPPDATA"), "WINDOWS_VAULT_HOST_REQUIRED")
        require((args.output is not None) == (args.action == "sample"), "INVALID_ACTION_ARGUMENTS")
        vault = Vault(Path(os.environ["LOCALAPPDATA"]) / "HarmonyBot" / "OpenAPI")
        with vault.locked():
            if args.action == "health-check":
                receipt = health_check(vault)
            elif args.action == "playground-check":
                config = owner_config()
                token = getpass("Playground Access Token: ").strip()
                require(bool(token), "PLAYGROUND_ACCESS_TOKEN_REQUIRED")
                receipt = verify(config, token)
            elif args.action == "authorize":
                receipt = authorize(vault)
            else:
                config = current(vault, force=args.action == "refresh")
                receipt = verify(config, config["access"], output=args.output)
                if args.action == "refresh":
                    receipt["rotated_pair_reopened"] = True
        print(json.dumps(receipt))
        return 0
    except (Rejected, market.Rejected) as error:
        print(json.dumps({"status": "BLOCKED", "stage": str(error)}))
    except Exception as error:
        print(json.dumps({"status": "BLOCKED", "stage": type(error).__name__}))
    return 2


if __name__ == "__main__":
    sys.exit(main())
