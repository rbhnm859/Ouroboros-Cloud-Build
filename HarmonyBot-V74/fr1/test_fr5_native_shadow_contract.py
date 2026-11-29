import pathlib
import unittest
ROOT=pathlib.Path(__file__).resolve().parents[2]
NATIVE=(ROOT/'HarmonyBot-V71/src/Architecture/HarmonyBotV74.FR5NativeCausalShadow.cs').read_text()
R18=(ROOT/'HarmonyBot-V71/src/Architecture/HarmonyBotV74.R18OutcomeEngine.cs').read_text()
SCRIPT=(ROOT/'HarmonyBot-V71/tools/run_backtest.sh').read_text()

class NativeShadowContractTests(unittest.TestCase):
    def test_optin_disabled_by_default(self):
        self.assertIn('DefaultValue = false',NATIVE)
    def test_native_hook_is_research_only(self):
        self.assertIn('if(EnableV74FR5NativeShadowAudit&&!t.Resolved)',R18)
        self.assertIn('if(!EnableV74R18OutcomeResearch||_symbol==null)return;',R18)
    def test_no_order_apis(self):
        for name in ('ExecuteMarketOrder(', 'PlaceLimitOrder(', 'PlaceStopOrder(',
                     'ModifyPosition(', 'ClosePosition(', 'CancelPendingOrder('):
            self.assertNotIn(name,NATIVE)
    def test_force_exit_causality(self):
        self.assertIn('FORCE_EXIT_DELAY_UNVERIFIED',NATIVE)
        self.assertIn('FORCE_AND_BRACKET_SAME_TIMESTAMP',NATIVE)
    def test_real_quotes_used(self):
        self.assertIn('bid<=stop : ask>=stop',NATIVE)
        self.assertIn('bid>=target : ask<=target',NATIVE)
    def test_unknown_data_fails_closed(self):
        self.assertIn('QUOTE_GAP_UNKNOWN',NATIVE)
        self.assertIn('DECISION_QUOTE_GAP_UNKNOWN',NATIVE)
    def test_causal_entry_counter_excludes_invalid_or_ambiguous_first_quote(self):
        # A first post-decision quote may be invalid, delayed or bracket-touched.
        # None can prove an admitted causal entry, even as research-only.
        self.assertIn('if (first && label=="OBSERVED_ONLY_NO_BROKER_ACK")',NATIVE)
        self.assertNotIn('if (first) { _fr5CausalEntryQuotes++;',NATIVE)
    def test_discrepancy_preserves_unknown_quote_reason(self):
        self.assertIn('string.IsNullOrEmpty(t.Fr5LastWarning)',NATIVE)
        self.assertIn('?"NO_CAUSAL_ENTRY_QUOTE":t.Fr5LastWarning',NATIVE)
    def test_no_broker_ack_claimed(self):
        self.assertIn('broker_acks=0 live_orders=false formal_eligible=false',NATIVE)
    def test_original_r18_decisions_preserved(self):
        self.assertIn('if(sl)V74R18Emit(t,"SL_FIRST"',R18)
        self.assertIn('else if(tp)V74R18Emit(t,"TP_FIRST"',R18)
    def test_cli_opt_in_flag(self):
        self.assertIn('EnableV74FR5NativeShadowAudit',SCRIPT)
        self.assertIn('V74FR5SHADOW:-false',SCRIPT)
