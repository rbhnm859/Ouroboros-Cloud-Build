"""Non-mutating tests: exactly one event per family and default-off research switch."""
import importlib.util,pathlib,tempfile,unittest
ROOT=pathlib.Path(__file__).resolve().parents[2]
V=(ROOT/"HarmonyBot-V71/src/Architecture/HarmonyBotV71.V73OpportunityUniverse.cs").read_text()
T=(ROOT/"HarmonyBot-V71/src/Architecture/HarmonyBotV71.TelemetryMath.cs").read_text()
SH=(ROOT/"HarmonyBot-V71/tools/run_backtest.sh").read_text()
s=importlib.util.spec_from_file_location("a",ROOT/"HarmonyBot-V71/tools/analyze_v73_event_first.py")
m=importlib.util.module_from_spec(s);s.loader.exec_module(m)
class V73Fairness(unittest.TestCase):
 def test_scope(self):
  self.assertIn('V73 Event-First Research Only", DefaultValue = false',V)
  self.assertIn('EnableV73EventFirstResearch && EnableV71ExpansionExecution',V)
  self.assertIn('V73EVENTFIRST:-false',SH)
  self.assertIn(': familyNative.Take(budget).ToList();',V)
 def test_event_group(self):
  z=V.split("private List<PatternSignal> V73ChooseEventFirst(",1)[1].split("private string V73EventIdentityKey(",1)[0]
  self.assertIn("GroupBy(V73EventIdentityKey)",z)
  self.assertIn("GroupBy(s => V71FamilyKey(s.PatternName))",z)
  self.assertIn("result.AddRange(group)",z)
  self.assertNotIn("ExecuteMarketOrder(",z)
 def test_core_veto_telemetry(self):
  for stage in ("REJECTED","EXPIRED","INVALIDATED"):
   self.assertIn('V73RecordCoreTerminal(c.Signal, "'+stage+'", reason)',T)
 def test_fixture(self):
  with tempfile.TemporaryDirectory() as td:
   p=pathlib.Path(td)/"log"
   p.write_text("\n".join([
    "[V73-EVENT-FIRST-SUMMARY] enabled=True rawEvents=20 selectedEvents=12 capitalExecutionUsed=False",
    "[V73-FAMILY-SELECTION] family=Shark rawUniqueEventHypotheses=16 selectedUniqueEventHypotheses=11",
    "[V73-CORE-TERMINAL] family=Shark stage=REJECTED reason=ROUTER_NO_TRADE count=7",
    "[V51-PIPELINE] pattern=Shark detected=10 validated=8 routed=7 prz=7 confirming=5 nativeTemporalPass=0 armed=3 slotBlocked=0 parked=0 revalidated=0 revalidationRejected=0 basketPlanned=2 leg0=2 leg1=0 leg2=0 leg3=0 basketClosed=2 executed=2 expired=2 rejected=4 invalidated=1",
    "[V71-CORE-PRESERVATION] executed=2 fnv64=1234ABCD"]))
   a=m.parse_log(p)
   self.assertTrue(a["event_first"])
   self.assertEqual(a["family"]["Shark"]["chosen"],11)
   self.assertEqual(a["core_basket_executed_total"],2)
   self.assertEqual(a["reject_reasons"]["Shark|REJECTED|ROUTER_NO_TRADE"],7)
if __name__=="__main__":unittest.main()
