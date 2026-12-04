using System;
using cAlgo.API;

namespace cAlgo.Robots
{
    // Read-only opt-in audit inside existing HarmonyBot C#. No order or risk mutation.
    public partial class HarmonyBotV71
    {
        [Parameter("V74 FR5 Native Causal Audit Only", DefaultValue = false)]
        public bool EnableV74FR5NativeShadowAudit { get; set; }

        private int _fr5CausalEntryQuotes;
        private int _fr5Uncertain;
        private int _fr5ExitDiscrepancies;
        private int _fr5Observations;

        // Pure quote-side classifier. No access to orders or broker positions.
        private static string V74FR5Classify(
            DateTime decisionUtc, DateTime deadlineUtc, DateTime priorUtc, DateTime atUtc,
            bool isBuy, double bid, double ask, double stop, double target, bool first)
        {
            if (!double.IsFinite(bid) || !double.IsFinite(ask) || bid<=0 || ask<bid)
                return "INVALID_EXECUTABLE_QUOTE";
            if (atUtc<=decisionUtc) return "NO_CAUSAL_ENTRY_QUOTE";
            if (priorUtc!=default(DateTime))
            {
                if (atUtc<=priorUtc) return "QUOTE_ORDER_UNPROVEN";
                if (atUtc-priorUtc>TimeSpan.FromSeconds(60)) return "QUOTE_GAP_UNKNOWN";
            }
            else if (atUtc-decisionUtc>TimeSpan.FromSeconds(60))
                return "DECISION_QUOTE_GAP_UNKNOWN";
            bool sl=isBuy ? bid<=stop : ask>=stop;
            bool tp=isBuy ? bid>=target : ask<=target;
            if (atUtc>=deadlineUtc)
            {
                if (atUtc>deadlineUtc) return "FORCE_EXIT_DELAY_UNVERIFIED";
                if (sl||tp) return "FORCE_AND_BRACKET_SAME_TIMESTAMP";
                return "SCHEDULED_EXIT_NO_ORDER_ACK";
            }
            if (first&&(sl||tp)) return "BRACKET_ON_FIRST_CAUSAL_QUOTE";
            if (sl) return "OBSERVED_SL_FIRST";
            if (tp) return "OBSERVED_TP_FIRST";
            return "OBSERVED_ONLY_NO_BROKER_ACK";
        }

        private void V74FR5AuditTick(V74R18OutcomeTracker t,DateTime now,double bid,double ask)
        {
            if (!EnableV74FR5NativeShadowAudit || t==null || t.Resolved) return;
            if (now<=t.DecisionUtc) return;
            bool first=!t.Fr5FirstQuoteObserved;
            string label=V74FR5Classify(t.DecisionUtc,t.DeadlineUtc,t.Fr5PriorQuoteUtc,now,
                t.Direction==TradeDirection.Buy,bid,ask,t.Stop,t.Target,first);
            _fr5Observations++;
            // A malformed, stale or gap-censored first quote is NOT a proven
            // eligible entry observation; do not inflate causal-entry counters.
            // An immediate bracket touch is ambiguous, not an acknowledged fill.
            if (first && label=="OBSERVED_ONLY_NO_BROKER_ACK")
            {
                _fr5CausalEntryQuotes++;
                t.Fr5FirstQuoteObserved=true;
            }
            if (label!="OBSERVED_ONLY_NO_BROKER_ACK" &&
                label!="OBSERVED_TP_FIRST" && label!="OBSERVED_SL_FIRST" &&
                label!="SCHEDULED_EXIT_NO_ORDER_ACK")
            {
                if (!string.Equals(t.Fr5LastWarning,label,StringComparison.Ordinal))
                {
                    _fr5Uncertain++;
                    V74R15ResearchPrint(
                        "[V74-FR5-CAUSAL-WARNING] schema=V74_FR5_SHADOW_V1 family={0} label={1} at={2} no_order=true",
                        t.Family,label,now.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"));
                }
                t.Fr5LastWarning=label;
            }
            if (now>t.Fr5PriorQuoteUtc) t.Fr5PriorQuoteUtc=now;
        }

        private void V74FR5CompareExit(V74R18OutcomeTracker t,string legacyCause,bool executed)
        {
            if (!EnableV74FR5NativeShadowAudit || !executed) return;
            if (!t.Fr5FirstQuoteObserved || !string.IsNullOrEmpty(t.Fr5LastWarning))
            {
                _fr5ExitDiscrepancies++;
                V74R15ResearchPrint(
                    "[V74-FR5-DISCREPANCY] schema=V74_FR5_SHADOW_V1 legacy={0} reason={1} broker_ack=false",
                    legacyCause,string.IsNullOrEmpty(t.Fr5LastWarning)
                        ?"NO_CAUSAL_ENTRY_QUOTE":t.Fr5LastWarning);
            }
        }

        private void V74FR5Seal()
        {
            V74R15ResearchPrint(
                "[V74-FR5-SHADOW-SUMMARY] schema=V74_FR5_SHADOW_V1 observations={0} causal_entry_quotes={1} uncertain={2} legacy_discrepancies={3} broker_acks=0 live_orders=false formal_eligible=false",
                _fr5Observations,_fr5CausalEntryQuotes,_fr5Uncertain,_fr5ExitDiscrepancies);
        }
    }
}
