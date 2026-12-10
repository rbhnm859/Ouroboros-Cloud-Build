#!/usr/bin/env python3
"""Synthetic V73 reporting and strict Docker lifecycle regression tests."""
import contextlib
import io
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest

from audit_v73_mtf_runtime import seal


class EvidenceTests(unittest.TestCase):
    def test_partial_evidence_and_fail_closed_checks(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            for name in ("logs", "reports", "evidence"):
                (root / name).mkdir()
            evidence = root / "evidence"
            data_hash = "a" * 64
            report = {"main": {"netProfit": -1, "endingEquity": 9999},
                      "history": {"items": []}, "equity": {"maxEquityDrawdownPercent": 0.01},
                      "tradeStatistics": {"totalTrades": {"all": 0}}}
            for arm, timeframe in (("control", "M15"), ("challenger", "M30")):
                (root / "reports" / f"MTF-2018-{arm}.json").write_text(json.dumps(report))
                log = root / "logs" / f"MTF-2018-{arm}.log"
                log.write_text(
                    f"03/01/2018 00:00:00 | [V51-START] profiles=12\n"
                    f"03/01/2018 00:00:00 | [V51-TIMEFRAME-AUDIT] primaryPattern={timeframe} "
                    "execution=M1 macro=H4 intermediate=H1 allCompletedBars=true\n"
                    "31/12/2018 00:00:00 | [V71-CORE-PRESERVATION] executed=0 fnv64=0001\n"
                    "synthetic sensitive payload\n"
                )
            challenger_log = root / "logs/MTF-2018-challenger.log"
            original = challenger_log.read_text()
            with contextlib.redirect_stdout(io.StringIO()):
                self.assertEqual(seal(2018, "control", 0, data_hash, evidence, root), 0)
                diagnostic_path = evidence / "MTF-2018-challenger.diagnostic.json"
                cases = [
                    (original, 9, data_hash, "native_exit"),
                    (original.replace("M30", "M15"), 0, data_hash, "timeframe_audit"),
                    (original.replace("31/12/2018", "01/02/2018"), 0, data_hash, "observed_run_span"),
                    (original + "[V73-MTF-CAUSAL-VIOLATION]\n", 0, data_hash, "closed_bar_audit"),
                    (original, 0, "bad-digest", "data_sha256"),
                ]
                for content, rc, digest, check in cases:
                    with self.subTest(check=check):
                        challenger_log.write_text(content)
                        self.assertNotEqual(seal(2018, "challenger", rc, digest, evidence, root), 0)
                        self.assertEqual(json.loads(diagnostic_path.read_text())["first_failed_check"], check)
                        self.assertNotIn("synthetic sensitive payload", diagnostic_path.read_text())
                        self.assertTrue((evidence / "MTF-2018-control.json").exists())
                        self.assertFalse((evidence / "MTF-2018-challenger.json").exists())
                challenger_log.write_text(original)
                self.assertEqual(seal(2018, "challenger", 0, data_hash, evidence, root), 0)


class NativeExitTests(unittest.TestCase):
    def test_process_exit_and_timeout(self):
        wrapper = Path(__file__).with_name("run_backtest.sh").resolve()
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            docker = root / "docker"
            docker.write_text("""#!/usr/bin/env bash
case "$1" in
  inspect) printf '%s\n' "${FAKE_CONTAINER_STATE:-exited 0 false}" ;;
  run)
    if [[ "$2" == --rm ]]; then
      echo '[{"Number":"1","Broker":"FxPro","Live":false,"DepositCurrency":"USD","Leverage":500}]'
    else
      echo '{"main":{"endingEquity":1,"netProfit":0}}' > "seal/reports/$RUN_NAME.json"
      if [[ "$FAKE_EXIT" == timeout ]]; then exec sleep 20; fi
      exit "$FAKE_EXIT"
    fi ;;
esac
""")
            docker.chmod(0o755)
            env = dict(os.environ, PATH=f"{root}:{os.environ['PATH']}", CTRADER_PASSWORD="fixture",
                       CTRADER_CTID="fixture", CTRADER_ACCOUNT="1", START_DATE="02/01/2018",
                       END_DATE="31/12/2018", EVAL_DATE="2018-01-09T00:00:00Z",
                       REQUIRE_NATIVE_EXIT="true", BACKTEST_TIMEOUT_SECONDS="2")
            for fake_exit, state, expected in (("0", "exited 0 false", 0), ("7", "exited 7 false", 7),
                                                ("0", "exited 0 true", 22), ("timeout", "running 0 false", 124)):
                with self.subTest(expected=expected):
                    case = root / str(expected)
                    case.mkdir()
                    proc = subprocess.run(["bash", wrapper], cwd=case, capture_output=True, text=True,
                                          env=dict(env, RUN_NAME="fixture", FAKE_EXIT=fake_exit,
                                                   FAKE_CONTAINER_STATE=state), timeout=10)
                    self.assertEqual(proc.returncode, expected, proc.stdout + proc.stderr)
                    self.assertEqual("status=complete" in proc.stdout, expected == 0)


if __name__ == "__main__":
    unittest.main()
