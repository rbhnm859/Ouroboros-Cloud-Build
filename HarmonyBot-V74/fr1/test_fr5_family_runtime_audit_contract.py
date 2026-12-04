"""Read-only C# family witness contracts. Not live market pattern accuracy."""
import pathlib,re,unittest
ROOT=pathlib.Path(__file__).resolve().parents[2]
S=(ROOT/'HarmonyBot-V71/src/Architecture/HarmonyBotV71.V73OpportunityUniverse.cs').read_text()
N=(ROOT/'HarmonyBot-V71/src/HarmonyBotV71.cs').read_text()
class FamilyRuntimeAuditContract(unittest.TestCase):
    def test_is_research_guarded(self):
        self.assertIn('!EnableV74FR5NativeShadowAudit || !EnableV73OpportunityUniverse',S)
        self.assertIn('if (n >= 3) return;',S)
        self.assertIn('availableIndex = s.D.Index + s.PivotScale',S)
        self.assertIn('if (availableAt > observedAt) return;',S)
    def test_original_native_profile_count(self):
        c=N.split('if (EnableCanonicalFamilyContracts)',1)[1].split('\n            else',1)[0]
        a=re.findall(r'AddStd\("([^"]+)"',c)
        b=re.findall(r'Name = "([^"]+)", Mode = PatternMode\.',N)
        self.assertEqual(len(a),8)
        self.assertEqual(set(a+b),{'Gartley','Bat','Alt Bat','Butterfly','Crab',
            'Deep Crab','Deep Gartley','Rat','Cypher','Shark','5-0','AB=CD'})
    def test_witness_never_claims_execution(self):
        start=S.index('private void V74FR5EmitFamilyWitness(')
        end=S.index('private HashSet<string> _v74AllowedHashes;',start)
        part=S[start:end]
        for api in ('ExecuteMarketOrder(', 'PlaceLimitOrder(', 'PlaceStopOrder(',
                    'ModifyPosition(', 'ClosePosition(', 'CancelPendingOrder('):
            self.assertNotIn(api,part)
        self.assertIn('research_only=true',part)
    def test_shadow_payload_covers_all_four_bands_and_availability(self):
        for name in ('xab=', 'abc=', 'bcd=', 'adxa=', 'abcd=', 'availableAt=', 'observedAt='):
            self.assertIn(name,S)
        self.assertIn('V74FR5EmitFamilyWitness(s, m15Index);',S)
if __name__=='__main__':unittest.main()
