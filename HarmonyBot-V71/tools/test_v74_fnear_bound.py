import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from v74_fnear_bound import common_r, control_common_rows, evaluate_log, necessary_joint, read_fnear, utc


class FnearBoundTest(unittest.TestCase):
    def test_same_event_cannot_supply_two_actions(self):
        rows = [(2020, "same", 0, 1, 3, True), (2020, "same", 2, 3, 3, True)]
        self.assertEqual(necessary_joint(rows, single_basket=False, minimum_n=2)["status"], "FAIL")

    def test_overlap_and_touch_exclude_joint_witness(self):
        rows = [(2020, "a", 0, 1, 3, True), (2020, "b", 1, 2, 3, True)]
        self.assertEqual(necessary_joint(rows, single_basket=False, minimum_n=2)["status"],
                         "NECESSARY CONDITIONS PASS")
        self.assertEqual(necessary_joint(rows, single_basket=True, minimum_n=2)["status"], "FAIL")
        rows[1] = (2020, "b", 2, 3, 3, True)
        self.assertEqual(necessary_joint(rows, single_basket=True, minimum_n=2)["status"],
                         "NECESSARY CONDITIONS PASS")

    def test_sufficient_wins_can_fail_mean_r(self):
        rows = [(2020, str(i), i*2, i*2+1, .1, True) for i in range(3)]
        self.assertEqual(necessary_joint(rows, single_basket=True, minimum_n=3)["status"], "FAIL")

    def fixture(self):
        start = "[FNEAR-START] mode=NO_CAPITAL signal=M15"
        header = "[FNEAR-HYPOTHESIS] event=E hypothesis=H primary=Bat family=Bat event_at=2020-01-02T00:00:00Z first_seen=2020-01-02T01:00:00Z observed_at=2020-01-02T01:00:00Z available_at=2020-01-02T01:00:00Z expiry=2020-01-02T03:00:00Z"
        action = "[FNEAR-ACTION] event=E hypothesis=H action=A decision=2020-01-02T01:01:00Z"
        row = "[FNEAR-OUTCOME] event=E hypothesis=H family=Bat decision=2020-01-02T01:01:00Z bar_close=2020-01-02T01:01:00Z expiry=2020-01-02T02:00:00Z exit=2020-01-02T01:02:00Z net_r=NA action=A executed=False cause=DEFER_SESSION"
        terminal = "[FNEAR-TERMINAL] event=E hypothesis=H family=Bat reason=STRUCTURAL_INVALIDATION utc=2020-01-02T01:03:00Z"
        seal = "[FNEAR-END] events=1 hypotheses=1 terminals=1 registered=1 resolved=1 nofill=1 censored=0 divergence=0 errors=0 bars=3 first=2020-01-02T01:01:00Z last=2020-01-02T01:03:00Z capital=false"
        return [start, header, action, row, terminal, seal]

    def test_no_fill_structure_and_censor_have_no_r(self):
        for cause in ("DEFER_SESSION", "NO_FILL_STRUCTURE_OR_TARGET", "CANCELLED", "CENSORED"):
            rows = self.fixture()
            rows[3] = rows[3].replace("DEFER_SESSION", cause)
            if cause == "CENSORED":
                rows[3] = rows[3].replace("executed=False", "executed=True")
                rows[-1] = rows[-1].replace("nofill=1 censored=0", "nofill=0 censored=1")
            actions, supply = read_fnear(rows)
            self.assertEqual(actions, [])
            self.assertEqual(supply["action_causes"], {cause: 1})

    def test_missing_duplicate_and_divergent_evidence_fails(self):
        rows = self.fixture()
        for index in range(len(rows)):
            with self.subTest(index=index), self.assertRaises((ValueError, KeyError)):
                read_fnear(rows[:index] + rows[index+1:])
        for index in (1, 2, 3, 4, 5):
            with self.subTest(duplicate=index), self.assertRaises(ValueError):
                read_fnear(rows[:index] + [rows[index]] + rows[index:])
        divergent = rows.copy()
        divergent[3] = divergent[3].replace("DEFER_SESSION", "RUNTIME_DIVERGENCE")
        with self.assertRaisesRegex(ValueError, "divergence"):
            read_fnear(divergent)
        with self.assertRaisesRegex(ValueError, "runtime error"):
            read_fnear(rows + ["[FNEAR-ERROR] stage=ONSTOP"])

    def test_terminal_event_cannot_register_new_hypothesis(self):
        rows = self.fixture()
        with self.assertRaisesRegex(ValueError, "resurrected"):
            read_fnear(rows[:-1] + [rows[1].replace("hypothesis=H", "hypothesis=H2")] + rows[-1:])

    def test_zero_action_year_and_short_window_have_different_scope(self):
        with TemporaryDirectory() as temp:
            log = Path(temp) / "native.log"
            log.write_text("\n".join(self.fixture()), encoding="utf-8")
            result = evaluate_log(log, expected_years=[2020])
            self.assertEqual(result["years"][2020]["status"], "FAIL")
            window = (utc("2020-01-02T00:00:00Z"), utc("2020-01-02T23:59:59Z"))
            short = evaluate_log(log, expected_years=[2020], window=window)
            self.assertEqual(short["years"][2020]["A_event_unique"], "NOT RUN_SHORT_WINDOW")

    def test_native_quotes_reproduce_common_r_and_control_preserves_native_r(self):
        rows = self.fixture()
        rows[3] = rows[3].replace("net_r=NA", "net_r=2.2").replace("False cause=DEFER_SESSION", "True cause=TP_FIRST")
        rows[3] += (" dir=Buy bid=100.9 ask=101 exit_bid=107 exit_ask=107.1 executable_quote=101"
                    " stop=99 target=107 exit_px=107 entry_spread_pips=1 commission_pips=3 slippage_pips=2"
                    " pip_size=0.1 cost=0.5 fill_rr=2.2 min_cap_proxy=True")
        rows[-1] = rows[-1].replace("nofill=1", "nofill=0")
        self.assertEqual(read_fnear(rows)[0][0][4], 2.2)
        rows[3] = rows[3].replace("cost=0.5", "cost=0.6")
        with self.assertRaisesRegex(ValueError, "economics"):
            read_fnear(rows)
        legacy = ("[V74-R18-OUTCOME] schema=V74_R18_OUTCOME_V1 setup=E source=EARLY route=R"
                  " cause=TP_FIRST executed=true dir=BUY fill=101 stop=99 target=107 exit_px=107"
                  " extra_cost_pips=5 net_r=2.75 decision=2020-01-02T01:01:00Z exit=2020-01-02T01:02:00Z")
        control = list(control_common_rows([legacy], 0.1))[0]
        self.assertEqual(control["net_r"], "2.75")
        self.assertEqual(control["common_r"], 2.2)

    def test_common_r_mirror_and_cost(self):
        self.assertEqual(common_r("BUY", 101, 99, 106, .5), 1.8)
        self.assertEqual(common_r("SELL", 99, 101, 94, .5), 1.8)
        self.assertEqual(common_r("BUY", 101, 99, 99, .5), -1)
        with self.assertRaises(ValueError):
            common_r("BUY", 99, 101, 105, .5)


if __name__ == "__main__":
    unittest.main()
