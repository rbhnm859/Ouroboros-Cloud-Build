#!/usr/bin/env python3
"""One fixed DEV day to distinguish native startup, CSV and multi-TF initialization."""
from concurrent.futures import ThreadPoolExecutor
import csv
from datetime import datetime, timedelta
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import sys
import tempfile

from probe_v73_r4 import IMAGE, native, sha

START = datetime(2020, 7, 13)
END = START + timedelta(days=2) - timedelta(seconds=1)
CLOCK = r"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}"
TRACE = re.compile(rf"\[R5-END\] first=({CLOCK}) last=({CLOCK}) ticks=(\d+) bars=(\d+) csv=(\d+) fnv=([A-F0-9]{{16}})")


def cache_receipt(directory):
    files = sorted(path for path in directory.rglob("*") if path.is_file())
    content = "".join(f"{path.relative_to(directory).as_posix()}\0{sha(path)}\n" for path in files)
    return {"files": len(files), "sha256": hashlib.sha256(content.encode()).hexdigest() if files else None}


def receipt(rc, stdout, stderr, report, challenger=False):
    trace = TRACE.search(stdout)
    summary = dict(zip(("first_utc", "last_utc", "ticks", "closed_bars", "csv_bars", "bars_fnv64"),
                       trace.groups())) if trace else None
    inside = bool(trace and START <= datetime.fromisoformat(trace[1]) <= datetime.fromisoformat(trace[2]) <= END)
    # Check actual auth and parser phrases without disclosing broker output.
    console = "\n".join(line for line in (stdout + "\n" + stderr).splitlines()
                        if not line.startswith(("dotnet ", "Usage:")))
    stages = [
        stage for stage, pattern in (
            ("connecting", r"connecting as|connecting to"),
            ("authenticated", r"login successful|logged in|authentication successful"),
            ("connection_error", r"login failed|failed to connect"),
            ("unsupported_mode", r"(?:invalid|unknown|unsupported) data mode"),
            ("data_file_error", r"(?:can't|cannot|failed to) (?:read|find|open|load) (?:the )?(?:csv|data file)"),
            ("started_backtest", r"backtest(?:ing)? (?:started|running)|starting backtest"),
            ("report_written", r"report (?:saved|generated|written)"),
        ) if re.search(pattern, console, re.I)
    ]
    m30 = "primaryPattern=M30 execution=M1 macro=H4 intermediate=H1 allCompletedBars=true" in stdout
    phases = re.findall(r"\[R5-M30\] (before_get_bars|after_get_bars|before_warmup|after_warmup)\b", stdout)
    bars_objects = re.search(r"\[R5-M30\] after_get_bars H4=(True|False) H1=(True|False) M30=(True|False) M1=(True|False)", stdout)
    earliest = re.search(rf"\[R5-M30\] after_warmup H4=({CLOCK}) H1=({CLOCK}) M30=({CLOCK}) M1=({CLOCK})", stdout)
    fatal = sorted(set(re.findall(r"\[V51-FATAL\] (TIMEFRAME_OBJECT_LOAD_FAILED|SYMBOL_NOT_FOUND|DST_TIMEZONE_UNAVAILABLE)", stdout)))
    report_ok = False
    try:
        main = json.loads(report.read_text(encoding="utf-8-sig"))["main"]
        report_ok = isinstance(main.get("endEquity", main.get("endingEquity")), (int, float))
    except (OSError, ValueError, KeyError, AttributeError, TypeError):
        pass
    initialized = m30 if challenger else "[R5-START]" in stdout
    completed = bool(rc == 0 and report_ok and initialized and (
        "[V71-CORE-PRESERVATION]" in stdout if challenger else inside and int(trace[3]) > 0 and int(trace[4]) > 0 and trace[6] != "CBF29CE484222325"))
    return {"exit": rc, "status": "PASS" if completed else "FAIL", "initialized": initialized,
            "report_complete": report_ok, "observations": summary, "inside_requested_window": inside,
            "stages": stages, "m30_phases": phases, "fatal": fatal,
            "bars_objects": dict(zip(("H4", "H1", "M30", "M1"), (value == "True" for value in bars_objects.groups()))) if bars_objects else None,
            "earliest_warmup_utc": dict(zip(("H4", "H1", "M30", "M1"), earliest.groups())) if earliest else None,
            "algo_crash_types": sorted(set(re.findall(r"(?i)crashed in (?:onbar|ontick|onstart|onstop) with ([A-Za-z]+Exception)", stdout))),
            "causal_violations": stdout.count("[V73-MTF-CAUSAL-VIOLATION]")}


def execute(minimal, challenger, root, evidence):
    result = {"schema": "V73_R5_NATIVE_ROUTE", "image": IMAGE, "source_sha": os.getenv("GITHUB_SHA"),
              "window_utc": [START.isoformat(), END.isoformat()], "trading_enabled": False,
              "minimal_algo_sha256": sha(minimal), "challenger_algo_sha256": sha(challenger), "arms": {}}
    try:
        ctid, password, account = (os.getenv(key) for key in ("CTRADER_CTID", "CTRADER_PASSWORD", "CTRADER_ACCOUNT"))
        if not all((ctid, password, account)):
            result["blocked_at"] = "credentials_unavailable"
            return 1
        password_file = root / "password"
        with os.fdopen(os.open(password_file, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600), "w") as file:
            file.write(password)
        docker = ["docker", "run", "--rm", "--mount", f"type=bind,src={password_file},dst=/password,readonly"]
        auth = [f"--ctid={ctid}", "--pwd-file=/password"]
        rc, stdout, _ = native([*docker, IMAGE, "accounts", *auth])
        try:
            matches = [row for row in json.loads(stdout) if account in (str(row.get("Number")), str(row.get("Id")))]
        except (ValueError, TypeError, AttributeError):
            matches = []
        if rc or len(matches) != 1 or not (
            str(matches[0].get("Broker", "")).lower() == "fxpro" and matches[0].get("Live") is False
            and matches[0].get("DepositCurrency") == "USD" and str(matches[0].get("Leverage")) == "500"
        ):
            result["blocked_at"] = "fxpro_demo_verification"
            return 1
        auth.append(f"--account={matches[0]['Number']}")
        result["fxpro_demo_usd_500"] = True
        fixture = root / "synthetic.csv"
        with fixture.open("w", newline="") as file:
            writer = csv.writer(file)
            for minute in range(-60, 2881):
                stamp = START + timedelta(minutes=minute)
                writer.writerow([stamp.strftime("%Y.%m.%d"), stamp.strftime("%H:%M"),
                                 "1901.00", "1901.03", "1900.99", "1901.02", "7"])
        result["synthetic_csv_sha256"] = sha(fixture)
        broker_cache = root / "broker-cache"
        broker_cache.mkdir()

        def run(label, algo, cache, mode, immutable=False, full=False):
            work = root / label
            work.mkdir()
            shutil.copyfile(algo, work / "probe.algo")
            cache_mode = ",readonly" if immutable else ""
            mounts = ["--mount", f"type=bind,src={work},dst=/work",
                      "--mount", f"type=bind,src={cache},dst=/cache{cache_mode}"]
            flags = ["--data-file=/fixture.csv"] if mode == "m1-csv" else []
            if flags:
                mounts += ["--mount", f"type=bind,src={fixture},dst=/fixture.csv,readonly"]
            if full:
                flags += ["--SymbolName=XAUUSD", "--TradingEnabled=false"]
            before = cache_receipt(cache)
            rc, out, err = native([*docker, *mounts, IMAGE, "backtest", "/work/probe.algo", *auth,
                                   "--symbol=XAUUSD", "--period=m1", "--start=13/07/2020 00:00",
                                   "--end=14/07/2020 23:59", f"--data-mode={mode}", "--data-dir=/cache",
                                   "--report-json=/work/report.json", "--balance=10000", "--commission=35",
                                   "--spread=1", "--exit-on-stop", *flags], timeout=150)
            data = receipt(rc, out, err, work / "report.json", challenger=full)
            data.update(mode=mode, cache_before=before, cache_after=cache_receipt(cache))
            if label == "csv_minimal" and not int((data["observations"] or {}).get("csv_bars", 0)):
                data["status"] = "FAIL"
            print(json.dumps({"arm": label, **data}), flush=True)
            return data

        if os.getenv("V73_R5_BROKER_ONLY") == "true":
            result["arms"]["broker_minimal"] = first = run("broker_minimal", minimal, broker_cache, "m1")
            result["csv_comparison"] = "Retained earlier matched R5 diagnostic"
        else:
            csv_cache = root / "csv-cache"
            csv_cache.mkdir()
            with ThreadPoolExecutor(max_workers=2) as pool:
                broker = pool.submit(run, "broker_minimal", minimal, broker_cache, "m1")
                csv_run = pool.submit(run, "csv_minimal", minimal, csv_cache, "m1-csv")
                result["arms"]["broker_minimal"] = first = broker.result()
                result["arms"]["csv_minimal"] = csv_run.result()
        if first["status"] != "PASS":
            result["blocked_at"] = "minimal_broker_unproven"
            return 1
        if not first["cache_after"]["files"]:
            result["blocked_at"] = "broker_cache_missing"
            return 1
        with ThreadPoolExecutor(max_workers=2) as pool:
            replay = pool.submit(run, "broker_replay", minimal, broker_cache, "m1", True)
            full = pool.submit(run, "challenger_broker", challenger, broker_cache, "m1", True, True)
            result["arms"]["broker_replay"] = second = replay.result()
            result["arms"]["challenger_broker"] = target = full.result()
        result["short_window_cache_parity"] = bool(
            second["status"] == "PASS" and first["observations"] == second["observations"]
            and first["cache_after"] == second["cache_before"] == second["cache_after"] == target["cache_after"])
        if target["status"] == "PASS":
            return 0 if result["short_window_cache_parity"] else 1
        if "TIMEFRAME_OBJECT_LOAD_FAILED" not in target["fatal"]:
            return 1
        # One controlled change: allow the challenger to populate a copy of
        # the already verified broker cache. Never mutate the observed cache.
        writable = root / "challenger-cache"
        shutil.copytree(broker_cache, writable)
        result["arms"]["challenger_writable"] = seeded = run(
            "challenger_writable", challenger, writable, "m1", full=True)
        if seeded["status"] != "PASS":
            return 1
        result["arms"]["challenger_seeded_replay"] = sealed = run(
            "challenger_seeded_replay", challenger, writable, "m1", True, True)
        return 0 if sealed["status"] == "PASS" and seeded["cache_after"] == sealed["cache_after"] else 1
    finally:
        (evidence / "R5_NATIVE_ROUTE.json").write_text(json.dumps(result, indent=2))
        print(json.dumps(result), flush=True)


if __name__ == "__main__":
    minimal, challenger, evidence = map(Path, sys.argv[1:])
    with tempfile.TemporaryDirectory(prefix="hb-r5-") as directory:
        raise SystemExit(execute(minimal, challenger, Path(directory), evidence))
