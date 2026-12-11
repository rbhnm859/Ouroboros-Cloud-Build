#!/usr/bin/env python3
"""Bounded, non-trading FxPro history and cTrader CSV diagnostic."""
from datetime import datetime, timedelta
import csv
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile

IMAGE = "ghcr.io/spotware/ctrader-console@sha256:3a02ffe1e29d5db17f7d593c1f84813b1f1779beebe634f0c73cf973f552b75d"
DATES = (("2018-07-16", "2018-07-17"), ("2020-07-13", "2020-07-14"))


def native(args, timeout=120):
    with tempfile.TemporaryDirectory(prefix="hb-r4-container-") as directory:
        cidfile = Path(directory) / "id"
        command = [*args[:2], "--cidfile", str(cidfile), *args[2:]]
        try:
            run = subprocess.run(command, capture_output=True, text=True, errors="replace", timeout=timeout)
            return run.returncode, run.stdout, run.stderr
        except subprocess.TimeoutExpired as exc:
            if cidfile.exists():
                container = cidfile.read_text().strip()
                if re.fullmatch(r"[0-9a-f]{64}", container):
                    subprocess.run(["docker", "rm", "-f", container], capture_output=True,
                                   check=False, timeout=15)
            return 124, (exc.stdout or b"").decode(errors="replace"), (exc.stderr or b"").decode(errors="replace")


def category(output):
    output = "\n".join(line for line in output.splitlines() if not line.startswith(("dotnet ", "Usage:")))
    for label, pattern in (
        ("transport", r"failed to connect|connection refused|connection timeout"),
        ("invalid_dates", r"invalid (?:date|from|to)|(?:from|to) date format"),
        ("authentication", r"(?:wrong|invalid|missing) (?:--)?(?:password|ctid)|authentication|unauthori[sz]ed"),
        ("syntax", r"unknown (command|argument)|invalid (arguments|date)|usage:"),
        ("csv", r"csv|data.file"),
        ("data_unavailable", r"no (data|candles|bars)|not available"),
    ):
        if re.search(pattern, output, re.I):
            return label
    return "unclassified"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def candle_summary(stdout, start_day, end_day):
    decoder = json.JSONDecoder()
    for match in re.finditer(r"(?m)^\s*\[\s*(?=\{)", stdout):
        try:
            rows, _ = decoder.raw_decode(stdout[match.start():].lstrip())
        except ValueError:
            continue
        if not isinstance(rows, list) or not rows or not all(isinstance(row, dict) for row in rows):
            continue
        keys = sorted(key for key in rows[0] if key.lower() in {
            "time", "opentime", "timestamp", "utc", "date", "open", "high", "low", "close", "volume", "tickvolume"})
        stamps = []
        for row in rows:
            values = [row[key] for key in keys if key.lower() in ("time", "opentime", "timestamp", "utc", "date")
                      and isinstance(row.get(key), str)]
            if len(values) == 1 and re.fullmatch(r"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?Z", values[0]):
                stamps.append(values[0])
        in_scope = len(stamps) == len(rows) and all(start_day <= stamp[:10] < end_day for stamp in stamps)
        payload = json.dumps(rows, sort_keys=True, separators=(",", ":")).encode()
        return {"rows": len(rows), "keys": keys, "utc_first": min(stamps) if in_scope else None,
                "utc_last": max(stamps) if in_scope else None, "all_times_in_scope": in_scope,
                "canonical_payload_sha256": hashlib.sha256(payload).hexdigest()}
    return None


def probe(algo, work, evidence):
    evidence.mkdir(parents=True, exist_ok=True)
    result = {"image": IMAGE, "source_sha": os.environ.get("GITHUB_SHA"),
              "algo_sha256": sha(algo), "symbol": "XAUUSD",
              "broker": "FxPro", "mode": "m1-csv", "trading_enabled": False,
              "historical_requests": [], "status": "BLOCKED"}
    try:
        keys = ("CTRADER_CTID", "CTRADER_PASSWORD", "CTRADER_ACCOUNT")
        if not all(os.environ.get(key) for key in keys):
            result["blocked_at"] = "credentials_unavailable"
            return 1
        ctid, password, account = [os.environ[key] for key in keys]
        secret = work / "password"
        fd = os.open(secret, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
        with os.fdopen(fd, "w") as stream:
            stream.write(password)
        docker = ["docker", "run", "--rm", "--mount", f"type=bind,src={secret},dst=/password,readonly"]
        auth = [f"--ctid={ctid}", "--pwd-file=/password"]
        rc, stdout, stderr = native([*docker, IMAGE, "accounts", *auth])
        result["accounts_exit"] = rc
        try:
            accounts = json.loads(stdout)
            matches = [row for row in accounts if account in (str(row.get("Number")), str(row.get("Id")))]
        except (ValueError, TypeError, AttributeError):
            matches = []
        if rc or len(matches) != 1 or not (
            str(matches[0].get("Broker", "")).lower() == "fxpro"
            and matches[0].get("Live") is False and matches[0].get("DepositCurrency") == "USD"
            and str(matches[0].get("Leverage")) == "500"
        ):
            result["blocked_at"] = "fxpro_demo_verification"
            result["failure_category"] = category(stderr)
            return 1
        auth.append(f"--account={matches[0]['Number']}")
        print("[R4] FxPro Demo account contract verified", flush=True)
        for start_day, end_day in DATES:
            rc, stdout, stderr = native([*docker, IMAGE, "candles", *auth, "-q", "--symbol=XAUUSD",
                                         "--period=m1", f"--from={start_day}", f"--to={end_day}"])
            # Export shape and counts only, because the repository is public.
            lines = stdout.splitlines()
            try:
                data = json.loads(stdout)
                kind = "json_list" if isinstance(data, list) else "json_object"
                count = len(data) if isinstance(data, list) else None
            except ValueError:
                kind, count = "text", None
            result["historical_requests"].append({
                "from_utc": f"{start_day}T00:00:00Z", "to_utc": f"{end_day}T00:00:00Z", "exit": rc,
                "format": kind, "json_list_rows": count, "stdout_lines": len(lines),
                "failure_category": category(stdout + stderr) if rc else None,
                "candle_receipt": candle_summary(stdout, start_day, end_day) if rc == 0 else None,
            })
            print(json.dumps(result["historical_requests"][-1]), flush=True)

        source = work / "input"
        output = work / "output"
        source.mkdir()
        output.mkdir()
        cache = output / "cache"
        cache.mkdir()
        shutil.copyfile(algo, source / "challenger.algo")
        fixture = source / "synthetic.csv"
        start = datetime(2020, 7, 13, 11)
        with fixture.open("w", newline="") as stream:
            writer = csv.writer(stream)
            for index in range(181):
                stamp = start + timedelta(minutes=index)
                writer.writerow([stamp.strftime("%Y.%m.%d"), stamp.strftime("%H:%M"),
                                 "1901.00", "1901.03", "1900.99", "1901.02", "7"])
        result["synthetic_csv_sha256"] = sha(fixture)
        rc, stdout, stderr = native([*docker, "--mount", f"type=bind,src={source},dst=/input,readonly",
                                     "--mount", f"type=bind,src={output},dst=/output",
                                     IMAGE, "backtest", "/input/challenger.algo", *auth,
                                     "--symbol=XAUUSD", "--period=m1", "--start=13/07/2020 12:00",
                                     "--end=13/07/2020 12:05", "--data-mode=m1-csv",
                                     "--data-file=/input/synthetic.csv", "--data-dir=/output/cache",
                                     "--report-json=/output/report.json",
                                     "--balance=10000", "--commission=35", "--spread=1",
                                     "--SymbolName=XAUUSD", "--TradingEnabled=false", "--exit-on-stop"],
                                    timeout=180)
        result["native_exit"] = rc
        result["runtime_stage_markers"] = {
            "login": bool(re.search(r"(?i)connecting as|login", stdout + stderr)),
            "downloading": bool(re.search(r"(?i)downloading|loading history|market data", stdout + stderr)),
            "backtest_start": bool(re.search(r"(?i)backtest(?:ing)? (?:start|run)|start(?:ing)? backtest", stdout + stderr)),
        }
        result["cache_files"] = sum(path.is_file() for path in cache.rglob("*"))

        result["report_present"] = (output / "report.json").is_file()
        result["m30_start_marker"] = "primaryPattern=M30 execution=M1 macro=H4 intermediate=H1 allCompletedBars=true" in stdout
        result["native_failure_category"] = category(stdout + stderr) if rc else None
        # Capture only fixed fields, never broker output or client identifiers.
        result["bar_counts"] = [list(map(int, match)) for match in
                                re.findall(r"H4=(\d+) H1=(\d+) M30=(\d+) M1=(\d+)", stdout)]
        result["fatal_types"] = [code for code in ("SYMBOL_NOT_FOUND", "TIMEFRAME_OBJECT_LOAD_FAILED",
                                                    "DST_TIMEZONE_UNAVAILABLE")
                                 if f"[V51-FATAL] {code}" in stdout]
        result["warmup_errors"] = stdout.count("[V51-WARMUP-ERROR]")
        result["observed_bot_clock"] = [
            [stamp, marker] for stamp, marker in
            re.findall(r"(?m)^(\d{2}/\d{2}/\d{4} \d{2}:\d{2}:\d{2}(?:\.\d+)?) [^\n]*?"
                       r"\[(V51-START|V71-CORE-PRESERVATION)\]", stdout)
        ]
        stamp_pattern = r"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}"
        end = re.search(rf"\[V73-R4-END\] lastTick=({stamp_pattern}) ticks=(\d+) csvBars=(\d+) otherBars=(\d+)", stdout)
        warmup = re.search(rf"\[V73-R4-WARMUP\] H4=({stamp_pattern}) H1=({stamp_pattern}) M30=({stamp_pattern}) M1=({stamp_pattern})", stdout)
        result["endpoint_trace"] = dict(zip(("last_tick_utc", "tick_count", "csv_bars", "other_bars"), end.groups())) if end else None
        result["oldest_warmup_utc"] = dict(zip(("H4", "H1", "M30", "M1"), warmup.groups())) if warmup else None
        result["csv_sentinel_observed"] = bool(end and int(end[3]) > 0)
        result["warmup_predates_fixture"] = bool(warmup and any(
            "0001-01-01T00:00:00" < opening < start.isoformat() for opening in warmup.groups()
        ))
        if rc == 0 and result["m30_start_marker"] and result["report_present"] and result["csv_sentinel_observed"]:
            result["status"] = "PASS"
            return 0
        result["status"] = "FAIL"
        return 1
    finally:
        (evidence / "R4_NATIVE_PROBE.json").write_text(json.dumps(result, indent=2))
        print(json.dumps(result))


if __name__ == "__main__":
    algo, evidence = map(Path, sys.argv[1:])
    with tempfile.TemporaryDirectory(prefix="hb-r4-") as directory:
        raise SystemExit(probe(algo, Path(directory), evidence))
