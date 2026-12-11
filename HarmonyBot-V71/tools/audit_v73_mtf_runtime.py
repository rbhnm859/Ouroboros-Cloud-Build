#!/usr/bin/env python3
"""Seal only allowlisted evidence from a fixed V73 A/B arm."""
import argparse
from datetime import datetime, timedelta, timezone
import json
import math
from pathlib import Path
import re

from analyze_v73_event_first import parse_log, parse_report


CONTRACT = "V73_MTF_R3"

def safe_numeric(value):
    if type(value) in (int, float) and math.isfinite(value):
        return value
    if isinstance(value, dict):
        return {key: safe_numeric(value[key]) for key in ("all", "long", "short") if key in value}
    return None


def seal(year, arm, native_rc, data_sha, evidence, seal_root=Path("seal")):
    stem = f"MTF-{year}-{arm}"
    report = seal_root / "reports" / f"{stem}.json"
    log = seal_root / "logs" / f"{stem}.log"
    if log.exists():
        lines = log.read_text(errors="replace").splitlines()
    else:
        lines = []
    expected = "M15" if arm == "control" else "M30"
    audit = re.compile(
        r"\[V51-TIMEFRAME-AUDIT\] primaryPattern=(M15|M30) execution=M1 "
        r"macro=H4 intermediate=H1 allCompletedBars=true$"
    )
    starts = [match[1] for line in lines if (match := audit.search(line))]
    start_marker = next((line for line in lines if "[V51-START]" in line), "")
    end_marker = next((line for line in reversed(lines) if "[V71-CORE-PRESERVATION]" in line), "")

    def stamp(line):
        try:
            return datetime.strptime(line.split(" ", 1)[0], "%d/%m/%Y").date()
        except ValueError:
            return None

    start, end = stamp(start_marker), stamp(end_marker)
    requested_start = datetime(year, 1, 2).date()
    requested_end = datetime(year, 12, 31).date()
    # cTrader timestamps reflect the first and last market callbacks. Allow
    # holidays/weekends at both ends while rejecting prematurely stopped runs.
    span_ok = (start is not None and end is not None
               and requested_start <= start <= requested_start + timedelta(days=7)
               and requested_end - timedelta(days=7) <= end <= requested_end)
    markers = {
        tag: sum(f"[{tag}]" in line for line in lines)
        for tag in ("V51-FATAL", "V51-WARMUP", "V51-WARMUP-PENDING", "V51-WARMUP-ERROR",
                    "V73-MTF-CAUSAL-VIOLATION", "V51-EXECUTION-ERROR")
    }
    metrics = {}
    stats = {}
    has_history = False
    history = []
    parsed = False
    try:
        raw = json.loads(report.read_text(encoding="utf-8-sig"))
        metrics = parse_report(report)
        stats = raw.get("tradeStatistics", {})
        parsed = isinstance(stats, dict)
        rows = raw.get("history", {}).get("items")
        has_history = isinstance(rows, list)
        history = rows if has_history else []
    except (OSError, ValueError, TypeError, AttributeError):
        pass
    for key in ("net_profit", "ending_equity", "pf_reported", "max_equity_drawdown_pct"):
        metrics[key] = safe_numeric(metrics.get(key))
    stats = stats if isinstance(stats, dict) else {}
    stat_keys = ("totalTrades", "winningTrades", "losingTrades", "winRate", "profitFactor",
                 "averageTrade", "largestWinningTrade", "largestLosingTrade",
                 "maxConsecutiveWinningTrades", "maxConsecutiveLosingTrades", "grossProfit", "grossLoss")
    metrics["position_level_statistics"] = {key: safe_numeric(stats[key]) for key in stat_keys if key in stats}
    funnel = parse_log(log) if log.exists() else {}
    checks = {
        "native_exit": native_rc == 0,
        "timeframe_audit": starts == [expected],
        "core_initialized": bool(re.search(r"\bprofiles=12\b", start_marker)) and not markers["V51-FATAL"],
        "observed_run_span": span_ok,
        "core_summary": funnel.get("core_count") is not None and (bool(funnel.get("core")) or funnel["core_count"] == 0),
        "closed_bar_audit": not markers["V73-MTF-CAUSAL-VIOLATION"],
        "report_complete": (parsed and all(type(metrics[key]) in (int, float) for key in
                            ("net_profit", "ending_equity", "max_equity_drawdown_pct"))
                            and has_history
                            and type(stats.get("totalTrades", {}).get("all") if isinstance(stats.get("totalTrades"), dict) else None) is int),
        "data_sha256": bool(re.fullmatch(r"[0-9a-f]{64}", data_sha)),
    }
    # Inspect every timestamp we can parse even if an earlier check failed.
    # An unknown timestamp schema fails admission without asserting a leak.
    low_ms = int(datetime(year, 1, 1, tzinfo=timezone.utc).timestamp() * 1000)
    high_ms = int(datetime(year + 1, 1, 1, tzinfo=timezone.utc).timestamp() * 1000)
    log_dates = [stamp(line) for line in lines]
    outside = sum(day is not None and day.year != year for day in log_dates)
    missing_times = 0
    for row in history:
        row = row if isinstance(row, dict) else {}
        exits = [row[key] for key in ("closeTime", "closingTime", "exitTime") if key in row]
        times = [row.get("entryTime"), *exits]
        if not exits or any(type(value) is not int for value in times):
            missing_times += 1
        outside += sum(type(value) is int and not low_ms <= value < high_ms for value in times)
    total_trades = stats.get("totalTrades")
    total_all = total_trades.get("all") if isinstance(total_trades, dict) else None
    checks["execution_timestamps"] = has_history and not missing_times and total_all == len(history)
    checks["year_isolation"] = not outside
    critical = sum(bool(re.search(r"\[V51-EXECUTION-ERROR\] code=(?:FAIL_CLOSE_|SERVER_SL_FAILED_|SERVER_TP_FAILED_|STOP_CANCEL_FAILED_)", line)) for line in lines)
    checks["critical_execution_safety"] = critical == 0
    global_stop = bool(outside or critical or native_rc == 90)
    stage = next((name for name, passed in checks.items() if not passed), None)
    fatal_codes = sorted({code for code in ("SYMBOL_NOT_FOUND", "TIMEFRAME_OBJECT_LOAD_FAILED",
                         "DST_TIMEZONE_UNAVAILABLE") if any(f"[V51-FATAL] {code}" in line for line in lines)})
    diagnosis = {
        "execution_contract": CONTRACT, "arm": arm, "year": year,
        "first_failed_check": stage, "native_wrapper_exit": native_rc,
        "checks": checks, "out_of_year_observations": outside, "critical_execution_errors": critical, "expected_timeframe": expected, "observed_timeframes": starts,
        "requested_dates": [str(requested_start), str(requested_end)],
        "observed_bot_dates": [str(value) if value else None for value in (start, end)],
        "log_marker_counts": markers, "fatal_codes": fatal_codes, "data_sha256": data_sha or None, "report": metrics,
    }
    (evidence / f"{stem}.diagnostic.json").write_text(json.dumps(diagnosis, indent=2, allow_nan=False))
    print(f"[MTF-VALIDATION] arm={arm} year={year} failed={stage} native_wrapper_exit={native_rc}")
    if global_stop:
        return 90
    if stage:
        return native_rc or 56
    metrics["initial_equity"] = 10000
    metrics["return_pct"] = metrics["net_profit"] / 100
    result = {
        "year": year, "arm": arm, "execution_contract": CONTRACT, "mode": "m1-csv", "data_sha256": data_sha, "report": metrics,
        "funnel": {key: funnel[key] for key in ("core", "core_count", "core_fnv", "core_basket_executed_total",
                                               "core_family_execution_share", "reject_reasons", "alpha")},
        "basket_R_statistics": "NOT_VERIFIED", "tick_proven": False,
    }
    (evidence / f"{stem}.json").write_text(json.dumps(result, indent=2, allow_nan=False))
    print("[MTF-RESULT]", json.dumps({"year": year, "arm": arm, "net_profit": metrics["net_profit"],
                                     "PF": metrics["pf_reported"], "DD": metrics["max_equity_drawdown_pct"],
                                     "basket": funnel["core_basket_executed_total"]}))
    return 0


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("year", type=int, choices=(2018, 2020))
    parser.add_argument("arm", choices=("control", "challenger"))
    parser.add_argument("native_rc", type=int)
    parser.add_argument("data_sha")
    parser.add_argument("evidence", type=Path)
    raise SystemExit(seal(**vars(parser.parse_args())))
