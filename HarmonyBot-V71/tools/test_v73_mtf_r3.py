#!/usr/bin/env python3
import json
from pathlib import Path
import tempfile
import unittest

from audit_v73_mtf_runtime import seal
from run_v73_mtf import FATAL, PLANS, digest, run_arms, snapshot


class R3Tests(unittest.TestCase):
    def test_year_gate_rejects_cross_year_and_warmup_rows(self):
        with tempfile.TemporaryDirectory() as folder:
            file = Path(folder) / "data.csv"
            data = "2020.01.02,00:00,1,2,1,2,1\n2020.12.31,23:59,1,2,1,2,1\n"
            file.write_text(data)
            self.assertEqual(snapshot(file, 2020, digest(file))["last_utc"], "2020-12-31T23:59:00")
            with self.assertRaisesRegex(ValueError, "snapshot_sha256"):
                snapshot(file, 2020, "0" * 64)
            for bad in (
                data + "2021.01.01,00:00,1,2,1,2,1\n",
                "2019.12.31,23:59,1,2,1,2,1\n" + data,
            ):
                file.write_text(bad)
                with self.assertRaisesRegex(ValueError, "snapshot_year_or_order"):
                    snapshot(file, 2020, digest(file))

    def test_cross_year_trade_or_callback_is_global_even_after_native_failure(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            for dirname in ("reports", "logs"):
                (root / dirname).mkdir()
            report = root / "reports/MTF-2020-control.json"
            log = root / "logs/MTF-2020-control.log"
            report.write_text(json.dumps({"main": {}, "history": {"items": [
                {"entryTime": 1609459140000, "closeTime": 1609459200000}
            ]}}))
            self.assertEqual(seal(2020, "control", 7, "a" * 64, root, root), FATAL)
            report.unlink()
            log.write_text("01/01/2021 00:00:00.000 | Info | Synthetic callback")
            self.assertEqual(seal(2020, "control", 7, "a" * 64, root, root), FATAL)

    def test_four_arm_failure_and_global_stop(self):
        for failure, return_code in [(0, 7), (1, 56), (1, FATAL)]:
            with self.subTest(failure=failure, return_code=return_code), tempfile.TemporaryDirectory() as folder:
                root = Path(folder)
                visited = []

                def execute(year, arm):
                    visited.append((year, arm))
                    rc = return_code if len(visited) - 1 == failure else 0
                    diagnostic = {"first_failed_check": "synthetic_failure" if rc else None}
                    (root / f"MTF-{year}-{arm}.diagnostic.json").write_text(json.dumps(diagnostic))
                    return rc

                self.assertEqual(run_arms(execute, root), 57)
                self.assertEqual(visited, PLANS[:failure + 1] if return_code == FATAL else PLANS)
                statuses = json.loads((root / "ARM_STATUS.json").read_text())
                self.assertEqual(len(statuses), 4)
                self.assertEqual(statuses[failure]["status"], "FAIL")
                for row in statuses[failure + 1:]:
                    self.assertEqual(row["status"], "BLOCKED" if return_code == FATAL else "PASS")


if __name__ == "__main__":
    unittest.main()
