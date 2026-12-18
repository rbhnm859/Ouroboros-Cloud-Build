#!/usr/bin/env python3
"""Capture one fixed FxPro Demo sample to CMS. Requires websockets 16.0 and OpenSSL."""
import argparse
from datetime import datetime, timezone
from decimal import Decimal
from hashlib import sha256
from io import BytesIO
import json
import os
from pathlib import Path
import subprocess
import sys
import tarfile
from time import monotonic, sleep
from uuid import uuid4

CONTRACT = "FNEAR-DEV-MARKET-CUSTODY-V1"
PROTO = "a9676f27f40b60569fb8a510aeadedba901b74e9"
DEMO = "wss://demo.ctraderapi.com:5036"
BASE = Path(__file__).resolve().parent
CERT = BASE / "FNEAR_DEV_CUSTODY_PUBLIC.pem"
SYMBOL = "XAUUSD"
MINUTE = 60_000
START = 1_594_645_200_000  # 2020-07-13 13:00Z
STOP = START + 5 * MINUTE
MAX_REQUESTS = 40
HISTORY = {"M1": (2137, 2138, "trendbar", {"period": 1}),
           "BID": (2145, 2146, "tickData", {"type": 1}),
           "ASK": (2145, 2146, "tickData", {"type": 2})}


class Rejected(Exception):
    pass


def require(condition, reason):
    if not condition:
        raise Rejected(reason)


def integer(value):
    if type(value) is int:
        return value
    if type(value) is str and value.lstrip("-").isascii() and value.lstrip("-").isdigit():
        return int(value)
    raise Rejected("WIRE_INTEGER_INVALID")


def utc(ms):
    return datetime.fromtimestamp(ms / 1000, timezone.utc).isoformat(timespec="milliseconds")


class OpenApi:
    def __init__(self, connection):
        self.ws = connection
        self.last_send = 0.0

    def call(self, request_type, response_type, payload):
        request = {"clientMsgId": uuid4().hex, "payloadType": request_type, "payload": payload}
        sleep(max(0.0, 0.26 - (monotonic() - self.last_send)))
        self.last_send = monotonic()
        self.ws.send(json.dumps(request))
        deadline = monotonic() + 12
        while monotonic() < deadline:
            response = json.loads(self.ws.recv(timeout=max(0.001, deadline - monotonic())))
            if response.get("payloadType") == 51:
                continue
            require(response.get("clientMsgId") == request["clientMsgId"], "API_CORRELATION_MISMATCH")
            require(response.get("payloadType") == response_type, "API_UNEXPECTED_RESPONSE")
            result = response.get("payload", {})
            require(isinstance(result, dict), "API_PAYLOAD_INVALID")
            return request, response, result
        raise Rejected("API_TIMEOUT")


def verify_demo(api, client_id, secret, token, demo_login, *, historical_start=None):
    api.call(2100, 2101, {"clientId": client_id, "clientSecret": secret})
    _, _, result = api.call(2149, 2150, {"accessToken": token})
    require(result.get("permissionScope") in ("SCOPE_VIEW", 0)
            and type(result.get("permissionScope")) is not bool, "OAUTH_VIEW_SCOPE_REQUIRED")
    accounts = result.get("ctidTraderAccount", [])
    # Refuse a grant spanning multiple accounts or an account with an unknown environment.
    require(len(accounts) == 1 and accounts[0].get("isLive") is False, "GRANT_MUST_CONTAIN_ONE_DEMO")
    row = accounts[0]
    require(integer(row.get("traderLogin")) == demo_login
            and str(row.get("brokerTitleShort", "")).casefold() == "fxpro", "FXPRO_DEMO_MISMATCH")
    account = integer(row.get("ctidTraderAccountId"))
    identity = {"ctidTraderAccountId": account}

    def account_call(request_type, response_type, **payload):
        request, response, result = api.call(request_type, response_type, {**identity, **payload})
        require(integer(result.get("ctidTraderAccountId")) == account, "API_ACCOUNT_MISMATCH")
        return request, response, result

    account_call(2102, 2103, accessToken=token)
    _, _, result = account_call(2121, 2122)
    trader = result["trader"]
    require(integer(trader["ctidTraderAccountId"]) == account
            and integer(trader["leverageInCents"]) == 50_000, "DEMO_LEVERAGE_MISMATCH")
    if historical_start is not None:
        require(0 < integer(trader.get("registrationTimestamp")) <= historical_start,
                "ACCOUNT_HISTORY_LOWER_BOUND")
    _, _, result = account_call(2112, 2113)
    require(any(a.get("name") == "USD" and integer(a["assetId"]) == integer(trader["depositAssetId"])
                for a in result.get("asset", [])), "DEMO_CURRENCY_MISMATCH")
    _, _, result = account_call(2114, 2115, includeArchivedSymbols=False)
    matches = [s for s in result.get("symbol", []) if s.get("symbolName") == SYMBOL and s.get("enabled") is True]
    require(len(matches) == 1, "XAUUSD_MAPPING_UNAVAILABLE")
    symbol = integer(matches[0]["symbolId"])
    _, _, result = account_call(2116, 2117, symbolId=[symbol])
    details = result["symbol"]
    require(len(details) == 1 and integer(details[0]["symbolId"]) == symbol, "XAUUSD_DETAILS_MISMATCH")
    digits = integer(details[0]["digits"])
    require(0 <= digits <= 5, "PRICE_PRECISION_UNSUPPORTED")
    return account_call, symbol, digits


def price(relative, digits):
    require(relative > 0, "PRICE_NONPOSITIVE")
    rounded = Decimal(relative).scaleb(-5).quantize(Decimal(1).scaleb(-digits))
    require(rounded > 0, "ROUNDED_PRICE_NONPOSITIVE")
    return format(rounded, "f")


def decode_bar(row, digits):
    ts = integer(row.get("utcTimestampInMinutes")) * MINUTE
    low = integer(row.get("low"))
    offsets = [integer(row.get(k, 0)) for k in ("deltaOpen", "deltaHigh", "deltaClose")]
    opening, high, close = offsets
    volume = integer(row.get("volume"))
    require(0 <= opening <= high and 0 <= close <= high and volume >= 0, "M1_OHLC_OR_VOLUME")
    return [ts, price(low + opening, digits), price(low + high, digits),
            price(low, digits), price(low + close, digits), volume]


def decode_ticks(rows, digits):
    decoded = []
    timestamp = None
    sign = None
    for row in rows:
        step = integer(row.get("timestamp"))
        # A newer-first response yields the same earlier timestamp whether the
        # server represents the documented difference as signed or unsigned.
        if timestamp is not None and step:
            current_sign = step > 0
            require(sign is None or sign == current_sign, "TICK_DELTA_SIGN_CHANGED")
            sign = current_sign
        timestamp = step if timestamp is None else timestamp - abs(step)
        decoded.append([timestamp, price(integer(row.get("tick")), digits)])
    return list(reversed(decoded))


def capture(call, symbol, digits, files, now):
    calls = 0
    segments = []
    series = {}
    for name, (request_type, response_type, field, params) in HISTORY.items():
        intervals = [(START, STOP)]
        normalized = []
        quantum = MINUTE if name == "M1" else 1
        while intervals:
            lower, upper = intervals.pop()
            require(START <= lower < upper <= STOP and upper - lower <= 5 * MINUTE
                    and lower % quantum == upper % quantum == 0, "HISTORY_RANGE_REJECTED")
            require(calls < MAX_REQUESTS, "HISTORY_PAGE_BUDGET_EXHAUSTED")
            calls += 1
            request, response, result = call(request_type, response_type, symbolId=symbol,
                                             fromTimestamp=lower, toTimestamp=upper - 1, **params)
            # Preserve the wire fields and values except for the private account ID.
            request["payload"].pop("ctidTraderAccountId", None)
            response["payload"].pop("ctidTraderAccountId", None)
            key = f"raw/{calls:03d}-{name}.json"
            files[key] = json_bytes({"request": request, "response": response})
            more = result.get("hasMore", False if name == "M1" else None)
            require(type(more) is bool, "HISTORY_PAGINATION_FLAG_INVALID")
            if name == "M1":
                require(result.get("period") in (1, "M1") and
                        integer(result.get("symbolId", symbol)) == symbol, "BAR_SOURCE_MISMATCH")
            rows = result.get(field, [])
            if name == "M1":
                decoded = sorted((decode_bar(row, digits) for row in rows))
            else:
                decoded = decode_ticks(rows, digits)
            require(all(lower <= row[0] < upper for row in decoded), "HISTORY_RESPONSE_OUTSIDE_REQUEST")
            segments.append({"raw": key, "series": name, "from_ms": lower,
                             "to_inclusive_ms": upper - 1, "has_more": more, "rows": len(rows)})
            if more:
                midpoint = lower + ((upper - lower) // quantum // 2) * quantum
                require(lower < midpoint < upper, "HISTORY_UNSPLITTABLE_TIMESTAMP")
                # Re-request disjoint child intervals. At no point discard events
                # sharing one millisecond or guess a server row cursor.
                intervals.extend(((midpoint, upper), (lower, midpoint)))
                continue
            normalized.extend(decoded)
        timestamps = [row[0] for row in normalized]
        if name == "M1":
            require(timestamps == list(range(START, STOP, MINUTE)), "M1_SAMPLE_COVERAGE")
        else:
            require(bool(timestamps), "TICK_SIDE_EMPTY")
        files[f"normalized/{name}.json"] = json_bytes(normalized)
        series[name] = {"count": len(timestamps), "first_utc": utc(timestamps[0]),
                        "last_utc": utc(timestamps[-1]), "same_ms_rows": len(timestamps) - len(set(timestamps))}
    return {"retrieved_utc": now, "parts": segments, "series": series}


def json_bytes(value):
    return (json.dumps(value, sort_keys=True, separators=(",", ":")) + "\n").encode()


def seal(files, manifest, output):
    manifest["files"] = {key: {"bytes": len(data), "sha256": sha256(data).hexdigest()}
                         for key, data in files.items()}
    files["manifest.json"] = json_bytes(manifest)
    buffer = BytesIO()
    with tarfile.open(fileobj=buffer, mode="w:gz") as archive:
        for key, data in files.items():
            entry = tarfile.TarInfo(key)
            entry.size, entry.mode = len(data), 0o600
            archive.addfile(entry, BytesIO(data))
    result = subprocess.run(["openssl", "cms", "-encrypt", "-binary", "-aes-256-gcm",
                             "-outform", "DER", str(CERT)],
                            input=buffer.getvalue(), capture_output=True, check=True)
    temporary = output.with_name(f".{output.name}.{uuid4().hex}.tmp")
    try:
        with temporary.open("xb") as destination:
            destination.write(result.stdout)
            destination.flush()
            os.fsync(destination.fileno())
        os.link(temporary, output)
    finally:
        temporary.unlink(missing_ok=True)
    return sha256(result.stdout).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("encrypted_output", type=Path)
    output = parser.parse_args().encrypted_output
    os.umask(0o077)
    files = {}
    manifest = {"contract": CONTRACT, "protocol_commit": PROTO, "endpoint": DEMO,
                "broker": "FxPro", "account_type": "Demo USD 1:500", "symbol": SYMBOL,
                "oauth_permission": "SCOPE_VIEW", "from_utc": utc(START), "to_exclusive_utc": utc(STOP),
                "purposes": ["DEV_SAMPLE"], "replay_compatible": False,
                "tick_merge": "separate sides; same-ms cross-side sequence unknown",
                "source_code_sha256": sha256(Path(__file__).read_bytes()).hexdigest(),
                "status": "BLOCKED"}
    try:
        require(not output.exists() and output.parent.is_dir() and CERT.is_file(),
                "CUSTODY_DESTINATION_OR_CERTIFICATE_INVALID")
        values = [os.environ.get(k) for k in ("CTRADER_OPEN_API_CLIENT_ID", "CTRADER_OPEN_API_CLIENT_SECRET",
                                             "CTRADER_OPEN_API_ACCESS_TOKEN", "CTRADER_ACCOUNT")]
        require(all(values), "SECURE_DEMO_OAUTH_INPUTS_MISSING")
        import websockets
        from websockets.sync.client import connect
        require(websockets.__version__ == "16.0", "WEBSOCKET_VERSION_MISMATCH")
        with connect(DEMO, proxy=None, open_timeout=12, close_timeout=2, max_size=4 * 1024 * 1024) as ws:
            account_call, symbol, digits = verify_demo(OpenApi(ws), *values[:3], integer(values[3]),
                                                       historical_start=START)
            manifest.update(symbol_id=symbol, price_digits=digits, price_divisor=100_000)
            manifest.update(capture(account_call, symbol, digits, files,
                                    datetime.now(timezone.utc).isoformat()))
            manifest["status"] = "SAMPLE_CAPTURED_AWAITING_QUALITY_AND_RESTORE"
    except Rejected as exc:
        manifest["first_failure"] = str(exc)
        print(f"BLOCKED {exc}", file=sys.stderr)
    except Exception as exc:
        # Provider errors can include authentication or account data.
        manifest["first_failure"] = type(exc).__name__
        print(f"BLOCKED {type(exc).__name__}", file=sys.stderr)
    if not files:
        return 2
    try:
        print(f"{manifest['status']} SHA256={seal(files, manifest, output)}")
    except Exception:
        print("BLOCKED CUSTODY_WRITE_FAILED", file=sys.stderr)
        return 2
    return 0 if manifest["status"].startswith("SAMPLE_CAPTURED") else 2


if __name__ == "__main__":
    sys.exit(main())
