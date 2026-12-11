#!/usr/bin/env python3
"""Run the four pre-registered arms against Director-approved yearly snapshots."""
import csv
from datetime import datetime
import hashlib
import json
import math
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys

from audit_v73_mtf_runtime import CONTRACT, seal

PLANS = [(year, arm) for year in (2018, 2020) for arm in ("control", "challenger")]
FATAL = 90


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def snapshot(path, year, expected_hash):
    if not re.fullmatch(r"[0-9a-f]{64}", expected_hash) or digest(path) != expected_hash:
        raise ValueError("snapshot_sha256")
    previous = None
    first = None
    with path.open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.reader(stream, strict=True):
            if len(row) != 7:
                raise ValueError("snapshot_csv_schema")
            stamp = datetime.strptime(f"{row[0]} {row[1]}", "%Y.%m.%d %H:%M")
            if stamp.year != year or (previous is not None and stamp <= previous):
                raise ValueError("snapshot_year_or_order")
            prices = list(map(float, row[2:]))
            if not all(math.isfinite(value) for value in prices):
                raise ValueError("snapshot_nonfinite")
            first = first or stamp
            previous = stamp
    if first is None or first.month != 1 or previous.month != 12:
        raise ValueError("snapshot_coverage")
    return {"year": year, "sha256": expected_hash, "first_utc": first.isoformat(),
            "last_utc": previous.isoformat()}


def run_arms(execute, evidence):
    statuses = []
    stopped = False
    for year, arm in PLANS:
        path = evidence / f"MTF-{year}-{arm}.diagnostic.json"
        if stopped:
            rc, status = None, "BLOCKED"
            diagnostic = {"first_failed_check": "prior_global_stop"}
        else:
            rc = execute(year, arm)
            status = "PASS" if rc == 0 else "FAIL"
            stopped = rc == FATAL
            diagnostic = json.loads(path.read_text()) if path.exists() else {
                "first_failed_check": "arm_runner_exit" if rc else "missing_diagnostic"}
            if rc == 0 and not path.exists():
                status = "FAIL"
        diagnostic.update(execution_contract=CONTRACT, year=year, arm=arm, status=status,
                          arm_exit=rc, global_stop=stopped)
        path.write_text(json.dumps(diagnostic, indent=2))
        statuses.append({"year": year, "arm": arm, "status": status, "exit": rc,
                         "first_failed_check": diagnostic["first_failed_check"]})
    (evidence / "ARM_STATUS.json").write_text(json.dumps(statuses, indent=2))
    return 0 if all(row["status"] == "PASS" for row in statuses) else 57


def main(source, algos, evidence, work):
    wrapper = Path(__file__).resolve().with_name("run_backtest.sh")
    staged = {}
    def execute(year, arm):
        report = evidence / f"MTF-{year}-{arm}.diagnostic.json"
        stage = "snapshot_preflight"
        try:
            if not staged:
                if os.environ.get("DEV_ISOLATION_APPROVAL") != CONTRACT:
                    raise ValueError("native_isolation_approval_missing")
                for key in ("CTRADER_PASSWORD", "CTRADER_CTID", "CTRADER_ACCOUNT"):
                    if not os.environ.get(key):
                        raise ValueError("credentials_missing")
                for dev_year in (2018, 2020):
                    csv_path = source / f"XAUUSD-M1-{dev_year}.csv"
                    expected = os.environ.get(f"DEV_SHA_{dev_year}", "")
                    meta = snapshot(csv_path, dev_year, expected)
                    staged[dev_year] = (csv_path, expected)
                    (evidence / f"DATA_{dev_year}.json").write_text(json.dumps(meta, indent=2))
            csv_path, expected = staged[year]
            stage = "arm_setup"
            directory = work / f"{year}-{arm}"
            for sub in ("algo", "data"):
                (directory / "seal" / sub).mkdir(parents=True, exist_ok=False)
            shutil.copyfile(algos / f"{arm}.algo", directory / "seal" / "algo" / f"{arm}.algo")
            target = directory / "seal" / "data" / "year.csv"
            shutil.copyfile(csv_path, target)
            if digest(target) != expected:
                stage = "snapshot_postflight"
                raise ValueError("snapshot_copy_mismatch")
            env = dict(os.environ, RUN_NAME=f"MTF-{year}-{arm}", START_DATE=f"02/01/{year}",
                       END_DATE=f"31/12/{year} 23:59", EVAL_DATE=f"{year}-01-09T00:00:00Z",
                       BALANCE="10000", ALGO=f"seal/algo/{arm}.algo", BACKTEST_DATA_MODE="m1-csv",
                       BACKTEST_DATA_FILE="/work/data/year.csv", IMMUTABLE_DATA="true",
                       BACKTEST_TIMEOUT_SECONDS="630", REQUIRE_NATIVE_EXIT="true",
                       V73_MTF_STRICT_ACCOUNT="true",
                       CTRADER_IMAGE="ghcr.io/spotware/ctrader-console@sha256:3a02ffe1e29d5db17f7d593c1f84813b1f1779beebe634f0c73cf973f552b75d")
            for key in ("EXPSHADOW", "EXPEXEC", "EXPGRID", "EXPADAPRISK", "V72BIFURCATION",
                        "V72FAMILYNATIVE", "V72FAILUREAUCTION", "V72HCOG", "V72HCAP", "V73UNIVERSE",
                        "V73EVENTFIRST", "V74EXTERNAL", "V74EMBEDDED", "V74R17TICK", "V74R18OUTCOME"):
                env[key] = "false"
            stage = "native_wrapper"
            with (directory / "wrapper.log").open("wb") as wrapper_log:
                rc = subprocess.run(["bash", str(wrapper)], cwd=directory, env=env,
                                    stdout=wrapper_log, stderr=subprocess.STDOUT).returncode
            stage = "snapshot_postflight"
            if digest(target) != expected or list(target.parent.iterdir()) != [target]:
                raise ValueError("snapshot_modified")
            stage = "runtime_audit"
            return seal(year, arm, rc, expected, evidence, directory / "seal")
        except (OSError, ValueError, csv.Error) as exc:
            # Exception details may contain paths or input rows. Only emit fixed stages.
            report.write_text(json.dumps({"first_failed_check": stage, "exception_type": type(exc).__name__}))
            return FATAL if stage in ("snapshot_preflight", "snapshot_postflight") else 56

    return run_arms(execute, evidence)


if __name__ == "__main__":
    raise SystemExit(main(*map(Path, sys.argv[1:])))
