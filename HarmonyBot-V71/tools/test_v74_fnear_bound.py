import unittest
from v74_fnear_bound import necessary_joint, read_fnear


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

    def test_unfilled_and_censored_actions_do_not_count(self):
        header = "[FNEAR-HYPOTHESIS] event=E hypothesis=H primary=Bat family=Bat event_at=2020-01-02T00:00:00Z observed_at=2020-01-02T01:00:00Z available_at=2020-01-02T01:00:00Z expiry=2020-01-02T03:00:00Z"
        row = "[FNEAR-OUTCOME] event=E hypothesis=H family=Bat decision=2020-01-02T01:01:00Z bar_close=2020-01-02T01:01:00Z expiry=2020-01-02T02:00:00Z exit=2020-01-02T01:02:00Z net_r=NA"
        seal = "[FNEAR-END] events=1 hypotheses=1 capital=false"
        actions, supply = read_fnear([header, row+" action=A executed=False cause=DEFER_SESSION",
                                      row+" action=B executed=True cause=CENSORED", seal])
        self.assertEqual(actions, [])
        self.assertEqual(supply["events"], 1)
        with self.assertRaises(ValueError):
            read_fnear([header, row+" action=A executed=False cause=DEFER_SESSION"])


if __name__ == "__main__":
    unittest.main()
