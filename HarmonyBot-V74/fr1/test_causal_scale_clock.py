"""FR2 arithmetic and source-guard tests; not a cTrader build or market replay."""
import unittest
from pathlib import Path

AGE={'Gartley':8,'Bat':8,'AltBat':7,'Butterfly':7,'Crab':6,'DeepCrab':6,
     'DeepGartley':7,'Rat':7,'Cypher':6,'Shark':6,'FiveZero':6,'ABCD':8}
ROOT=Path(__file__).resolve().parents[2]
SRC=ROOT/'HarmonyBot-V71/src/Architecture/HarmonyBotV71.V73OpportunityUniverse.cs'
BASE=ROOT/'HarmonyBot-V71/src/HarmonyBotV71.cs'

def eligible(depth, age_limit, elapsed, causal=False):
    if not (1<=depth<=12 and elapsed>=0):raise ValueError('future/unconfirmed')
    old=depth+elapsed
    new=elapsed
    age=new if causal else old
    return age<=10 and age<=max(2,age_limit)

class CausalScaleClock(unittest.TestCase):
    def test_gate_math_82_to_144(self):
        old=sum(eligible(d,a,0) for a in AGE.values() for d in range(1,13))
        new=sum(eligible(d,a,0,True) for a in AGE.values() for d in range(1,13))
        self.assertEqual((old,new),(82,144))
    def test_old_depth_9_to_12_always_blocked(self):
        for a in AGE.values():
            for d in range(9,13):
                self.assertFalse(eligible(d,a,0))
                self.assertTrue(eligible(d,a,0,True))
    def test_causal_wait_still_expires(self):
        for a in AGE.values():
            for d in range(1,13):
                self.assertFalse(eligible(d,a,a+1,True))
    def test_no_early_observation(self):
        with self.assertRaises(ValueError):eligible(4,8,-1,True)
    def test_disabled_by_default_and_capital_veto(self):
        s=SRC.read_text()
        self.assertIn('[Parameter("V74 Causal Pivot Age Research Only", DefaultValue = false)]',s)
        self.assertIn('EnableV74ResearchCausalPivotAge && EnableV71ExpansionExecution',s)
        self.assertIn('RESEARCH_MODE_REQUIRES_NO_EXPANSION_EXECUTION',s)
    def test_both_gates_reinterpreted_reversibly(self):
        s=SRC.read_text()
        self.assertEqual(s.count('EnableV74ResearchCausalPivotAge?confirmedAgeBars:pivotAgeBars'),2)
        self.assertIn('int availableIndex=d.Index+depth;',s)
        self.assertIn('if(availableIndex>m15Index)continue;',s)
    def test_original_pivot_confirmation_rule_pinned(self):
        s=BASE.read_text()
        self.assertIn('int last = Math.Min(endIndex - depth, bars.Count - 1 - depth);',s)
    def test_all_twelve_profiles_pinned(self):
        s=BASE.read_text()
        self.assertIn('AddStd("Gartley"',s)
        self.assertIn('AddStd("Bat"',s)
        self.assertIn('Name = "AB=CD"',s)
        self.assertIn('Name = "Shark"',s)

if __name__=="__main__":unittest.main()
