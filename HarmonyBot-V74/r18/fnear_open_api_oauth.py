#!/usr/bin/env python3
"""Owner-operated OAuth and an allowlisted Demo-only command for Work/Codex."""
import argparse
from contextlib import contextmanager
import ctypes
from ctypes import wintypes
from http.cookies import CookieError, SimpleCookie
from hmac import compare_digest
import http.client
from http.server import BaseHTTPRequestHandler, HTTPServer
import json
import os
from pathlib import Path
from secrets import randbelow, token_urlsafe
import sys
import subprocess
import shutil
import re
from tempfile import NamedTemporaryFile
from time import monotonic, sleep, time
from urllib.parse import parse_qs, urlencode, urlsplit
import webbrowser

import fnear_open_api_sample as market
from fnear_credential_vault import VaultError, check_private_dir, default_unix_root, hidden_input, portable_protector

HOST = "127.0.0.1"
PORT = 17643
CALLBACK = "/harmonybot/oauth/callback"
START_PATH = "/harmonybot/oauth/start"
RESULT_PATH = "/harmonybot/oauth/complete"
SESSION_COOKIE = "harmonybot_oauth_session"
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
    def __init__(self, root, protect=dpapi, *, portable=False):
        self.root = root
        self.path = root / ("oauth.aesgcm" if portable else "oauth.dpapi")
        self.protect = protect
        self.portable = portable

    def load(self):
        require(self.path.is_file(), "OAUTH_VAULT_EMPTY")
        return json.loads(self.protect(self.read_ciphertext(self.path), decrypt=True))

    def save(self, values):
        encrypted = self.protect(json.dumps(values, separators=(",", ":")).encode())
        self.write_record(self.path, encrypted)

    @staticmethod
    def write_record(path, encrypted, *, replace=True):
        temporary = None
        try:
            with NamedTemporaryFile(dir=path.parent, prefix=".oauth-", delete=False) as handle:
                temporary = Path(handle.name)
                handle.write(encrypted)
                handle.flush()
                os.fsync(handle.fileno())
            if replace:
                os.replace(temporary, path)
            else:
                os.link(temporary, path)
            if os.name != "nt":
                parent = os.open(path.parent, os.O_RDONLY | os.O_DIRECTORY)
                try:
                    os.fsync(parent)
                finally:
                    os.close(parent)
        finally:
            if temporary is not None:
                temporary.unlink(missing_ok=True)

    def read_ciphertext(self, path):
        with path.open("rb") as record:
            encrypted = record.read(96 * 1024 + 1)
        require(len(encrypted) <= 96 * 1024, "VAULT_RECORD_TOO_LARGE")
        return encrypted

    def backup(self, destination):
        require_outside_git(destination.parent)
        require(self.portable and destination.parent.is_dir() and not destination.exists(),
                "BACKUP_DESTINATION_INVALID")
        encrypted = self.read_ciphertext(self.path)
        json.loads(self.protect(encrypted, decrypt=True))
        self.write_record(destination, encrypted, replace=False)

    def restore(self, source):
        require(self.portable and not self.path.exists(), "RESTORE_DESTINATION_NOT_EMPTY")
        encrypted = self.read_ciphertext(source)
        values = json.loads(self.protect(encrypted, decrypt=True))
        require(isinstance(values, dict) and all(key in values for key in
                ("client_id", "client_secret", "access", "refresh", "demo_login", "expires")),
                "VAULT_RESTORE_SCHEMA_INVALID")
        self.write_record(self.path, encrypted, replace=False)
        require(self.load() == values, "VAULT_READ_AFTER_WRITE_FAILED")

    @contextmanager
    def locked(self):
        check_private_dir(self.root)
        path = self.root / "oauth.lock"
        if os.name != "nt":
            import fcntl
            descriptor = os.open(path, os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
            with os.fdopen(descriptor, "rb+") as handle:
                try:
                    fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
                except BlockingIOError:
                    raise Rejected("OAUTH_SESSION_ALREADY_RUNNING") from None
                yield
            return
        import msvcrt
        with path.open("ab+") as handle:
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


def exchange(config, *, code=None, refresh=None, redirect=REDIRECT):
    require(bool(code) != bool(refresh), "TOKEN_GRANT_INVALID")
    params = {"client_id": config["client_id"], "client_secret": config["client_secret"]}
    if code:
        params.update(grant_type="authorization_code", code=code, redirect_uri=redirect)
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
    def __init__(self, state, finish, address=(HOST, PORT), *, ingress=None, authorization_url=None):
        self.expected_state = state
        self.authorization_url = authorization_url
        self.ingress = ingress
        self.session_cookie = None
        self.started = False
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

    def reply(self, status, text, *, location=None, cookie=None):
        body = text.encode()
        self.send_response(status)
        self.send_header("Content-Type", "text/plain; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.send_header("Referrer-Policy", "no-referrer")
        if location:
            self.send_header("Location", location)
        if cookie:
            self.send_header("Set-Cookie", cookie)
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        local_host = f"{HOST}:{self.server.server_port}"
        host = self.headers.get("Host")
        if self.server.ingress:
            matches = (host == self.server.ingress
                       or (host in {local_host, f"localhost:{self.server.server_port}"}
                           and self.headers.get("X-Forwarded-Host") == self.server.ingress
                           and self.headers.get("X-Forwarded-Proto") == "https"))
        else:
            matches = host == local_host
        if not matches:
            self.reply(400, "Unexpected callback host.")
            return
        try:
            cursor = urlsplit(self.path)
            params = parse_qs(cursor.query, max_num_fields=12)
        except ValueError:
            self.reply(400, "Invalid callback.")
            return
        if (cursor.path == START_PATH and not cursor.netloc and not cursor.query
                and self.server.authorization_url and not self.server.started):
            self.server.started = True
            self.server.session_cookie = token_urlsafe(32)
            cookie = f"{SESSION_COOKIE}={self.server.session_cookie}; Path=/harmonybot/oauth; HttpOnly; SameSite=Lax; Max-Age=300"
            if self.server.ingress:
                cookie += "; Secure"
            self.reply(303, "Continue with cTrader.", location=self.server.authorization_url, cookie=cookie)
            return
        if cursor.path == RESULT_PATH and self.server.complete:
            self.reply(200, "Read-only Demo OAuth verified. Close this tab.")
            return
        if cursor.path != CALLBACK or cursor.netloc or self.server.complete or self.server.failed:
            self.reply(404, "Callback unavailable.")
            return
        if self.server.authorization_url:
            try:
                cookie = SimpleCookie(self.headers.get("Cookie", ""))
                supplied = cookie[SESSION_COOKIE].value if SESSION_COOKIE in cookie else ""
            except CookieError:
                supplied = ""
            if not (self.server.session_cookie and supplied.isascii()
                    and compare_digest(supplied, self.server.session_cookie)):
                self.reply(400, "Use the same browser session that started authorization.")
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
        self.reply(303, "OAuth verified.", location=RESULT_PATH)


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
    config = {"client_id": hidden_input("cTrader Client ID: ").strip(),
              "client_secret": hidden_input("cTrader Client Secret: ").strip(),
              "demo_login": int(hidden_input("FxPro Demo login number: ").strip())}
    require(config["client_id"] and config["client_secret"] and config["demo_login"] > 0,
            "OWNER_APPLICATION_INPUTS_REQUIRED")
    return config


def require_outside_git(path):
    resolved = path.resolve()
    require(not any((directory / ".git").exists() for directory in (resolved, *resolved.parents)),
            "VAULT_MUST_BE_OUTSIDE_REPOSITORY")


def callback_origin(mode):
    if mode == "loopback":
        return f"http://{HOST}:{PORT}", None
    name = os.environ.get("CODESPACE_NAME", "")
    domain = os.environ.get("GITHUB_CODESPACES_PORT_FORWARDING_DOMAIN")
    require(os.environ.get("CODESPACES") == "true" and domain == "app.github.dev"
            and re.fullmatch(r"[a-z0-9-]{1,56}", name), "CODESPACE_PRIVATE_FORWARD_REQUIRED")
    host = f"{name}-{PORT}.{domain}"
    return f"https://{host}", host


def check_private_forward(origin):
    result = subprocess.run(
        ["gh", "codespace", "ports", "--codespace", os.environ["CODESPACE_NAME"],
         "--json", "sourcePort,visibility,browseUrl"],
        capture_output=True, timeout=12, check=False,
    )
    require(result.returncode == 0, "CODESPACE_PORT_VISIBILITY_UNVERIFIED")
    ports = json.loads(result.stdout)
    require(any(row.get("sourcePort") == PORT and row.get("visibility") == "private"
                and row.get("browseUrl", "").rstrip("/") == origin for row in ports),
            "CODESPACE_PORT_NOT_PRIVATE_HTTPS")


def open_owner_browser(url):
    termux_browser = shutil.which("termux-open-url")
    if termux_browser and "TERMUX_VERSION" in os.environ:
        result = subprocess.run([termux_browser, url], capture_output=True, timeout=10)
        require(result.returncode == 0, "OWNER_BROWSER_OPEN_FAILED")
    else:
        require(webbrowser.open(url, new=1), "OWNER_BROWSER_OPEN_FAILED")


def authorize(vault, mode="loopback"):
    require(not vault.path.exists(), "EXISTING_VAULT_REQUIRES_OWNER_REVIEW")
    require(vault.protect(vault.protect(b"HarmonyBot DPAPI preflight"), decrypt=True)
            == b"HarmonyBot DPAPI preflight", "VAULT_PROBE_FAILED")
    origin, ingress = callback_origin(mode)
    redirect = origin + CALLBACK
    config = owner_config()
    state = token_urlsafe(32)

    def finish(code):
        if ingress:
            check_private_forward(origin)
        config.update(exchange(config, code=code, redirect=redirect))
        verify(config, config["access"])
        vault.save(config)
        require(vault.load() == config, "VAULT_READ_AFTER_WRITE_FAILED")

    url = AUTHORIZE + "?" + urlencode({"client_id": config["client_id"], "redirect_uri": redirect,
                                       "scope": "accounts", "product": "web", "state": state})
    with Callback(state, finish, ingress=ingress, authorization_url=url) as server:
        if ingress:
            check_private_forward(origin)
            print(json.dumps({"owner_browser_start": origin + START_PATH}), flush=True)
        else:
            open_owner_browser(origin + START_PATH)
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
    parser.add_argument("action", choices=("callback-uri", "health-check", "playground-check", "authorize", "verify", "refresh", "sample", "backup", "restore"))
    parser.add_argument("--output", type=Path)
    parser.add_argument("--input", type=Path)
    parser.add_argument("--vault-dir", type=Path)
    parser.add_argument("--callback", choices=("loopback", "codespaces"), default="loopback")
    args = parser.parse_args()
    try:
        require((args.output is not None) == (args.action in {"sample", "backup"})
                and (args.input is not None) == (args.action == "restore"), "INVALID_ACTION_ARGUMENTS")
        if args.action == "callback-uri":
            origin, _ = callback_origin(args.callback)
            print(json.dumps({"redirect_uri": origin + CALLBACK}))
            return 0
        if sys.platform == "win32":
            require(os.environ.get("LOCALAPPDATA"), "WINDOWS_LOCALAPPDATA_REQUIRED")
            root = args.vault_dir or Path(os.environ["LOCALAPPDATA"]) / "HarmonyBot" / "OpenAPI"
            vault = Vault(root)
        else:
            require(sys.platform.startswith("linux") or sys.platform == "android", "VAULT_PLATFORM_UNSUPPORTED")
            require(os.environ.get("CODESPACES") != "true" or args.vault_dir is not None,
                    "CODESPACE_PERSISTENT_VAULT_DIRECTORY_REQUIRED")
            root = args.vault_dir or default_unix_root()
            vault = Vault(root, portable_protector(), portable=True)
        require_outside_git(root)
        with vault.locked():
            if args.action == "backup":
                vault.backup(args.output)
                receipt = {"status": "PASS", "encrypted_backup_written": True}
            elif args.action == "restore":
                vault.restore(args.input)
                receipt = {"status": "PASS", "encrypted_backup_restored": True}
            elif args.action == "health-check":
                receipt = health_check(vault)
            elif args.action == "playground-check":
                config = owner_config()
                token = hidden_input("Playground Access Token: ").strip()
                require(bool(token), "PLAYGROUND_ACCESS_TOKEN_REQUIRED")
                receipt = verify(config, token)
            elif args.action == "authorize":
                receipt = authorize(vault, args.callback)
            else:
                config = current(vault, force=args.action == "refresh")
                receipt = verify(config, config["access"], output=args.output)
                if args.action == "refresh":
                    receipt["rotated_pair_reopened"] = True
        print(json.dumps(receipt))
        return 0
    except (Rejected, market.Rejected, VaultError) as error:
        print(json.dumps({"status": "BLOCKED", "stage": str(error)}))
    except Exception as error:
        print(json.dumps({"status": "BLOCKED", "stage": type(error).__name__}))
    return 2


if __name__ == "__main__":
    sys.exit(main())
