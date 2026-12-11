using System;
using System.Collections.Generic;
using System.Linq;
using cAlgo.API;

namespace cAlgo.Robots
{
    // Terminal V71 one-shot challenger. Alpha truth is counterfactual and independent
    // of V51 capital-slot ownership; deployment remains V51-Core-first.
    public partial class HarmonyBotV71
    {
        // CI semantic epoch: intentionally compiled so a semantic Rapid can be
        // restarted after workflow-only isolation changes without altering trading behavior.
        private const string V74RapidSemanticEpoch = "V12_POST_STOP_FAILURE_CONTINUATION_20261005A";

        [Parameter("Enable V72 HCOG Alpha", DefaultValue = false)]
        public bool EnableV72HcogAlpha { get; set; }

        private enum V72HcogState { WAIT_PRZ, WAIT_LIQUIDITY, WAIT_RECLAIM, WAIT_BOS, WAIT_RETEST, FAILURE_WAIT_RETEST, ACTIVE, CLOSED, EXPIRED }

        private static readonly double[] V74ProtectionTriggerR = { .25, .50, .75, 1.00, 1.50 };
        private static readonly double[] V74ProtectionFloorR = { .05, .10, .20, .40, .80 };
        private static readonly string[] V74ProtectionKey = { "025", "050", "075", "100", "150" };
        private static readonly double[] V74RcrReactionR = { .50, .75, 1.00 };
        private static readonly double[] V74RcrRetraceR = { .10, .25, .40 };
        private static readonly string[] V74RcrKey = { "R050_010", "R075_025", "R100_040" };
        private static readonly double[] V74HybridAdverseCutR = { -.20, -.30, -.40, -.50 };
        private static readonly string[] V74HybridKey = { "HS20", "HS30", "HS40", "HS50" };
        // Reaction-commit ladder: observe the harmonic thesis in shadow first, then commit
        // capital only after a completed-bar reaction hold. These are fixed research routes.
        private static readonly double[] V74ReactionCommitR = { .75, .75, 1.00, 1.00 };
        private static readonly double[] V74ReactionCommitStopFloorR = { .25, .25, .60, .60 };
        private static readonly double[] V74ReactionCommitAdverseCutR = { -.20, -.30, -.20, -.30 };
        private static readonly string[] V74ReactionCommitKey = { "RC075_C20", "RC075_C30", "RC100_C20", "RC100_C30" };
        private static readonly double[] V74ReactionCommitStageR = { .25, .50, .75, 1.00, 1.50 };
        private static readonly double[] V74ReactionCommitFloorR = { .05, .20, .40, .65, 1.00 };

        // V74 Survival-Fresh Alpha routes: use the empirically stable reaction->hold
        // state as PRE-ENTRY evidence, then open a fresh raw basket. No floor, partial,
        // BE, Grid or post-entry protection is used in these qualification outcomes.
        // V74 V8 strong-impulse pullback-reclaim fresh entries. The original
        // harmonic basket remains virtual. Capital is admitted only after a completed
        // strong impulse, a later controlled pullback, and a subsequent completed-bar
        // reclaim/reacceleration. Qualification is one fresh raw 2.30R basket.
        // V74 V10 Fibonacci pullback-rejection fresh entries. Each route first
        // observes a real completed-bar displacement, then freezes/extends that impulse
        // until price retraces to a canonical Fibonacci level. Capital is admitted only
        // after the completed retracement bar (or a later bar) rejects/reclaims that
        // level. This improves entry location instead of chasing stronger confirmation.
        // Full causal Cartesian lattice: displacement strength and Fibonacci
        // retracement depth are independent pre-entry dimensions.
        // Theory-complete bounded Fibonacci re-entry lattice. Every level is a
        // canonical Fibonacci pullback; actions are fixed before OOF, not optimized.
        private static string[] V74BuildSurvivalFreshKeys()
        {
            var keys=new List<string>();
            foreach(var r in new[]{"025","050","075","100"})
                foreach(var f in new[]{"236","382","500","618","786"})
                    foreach(var rr in new[]{"23","25"})
                    {
                        string b="R"+r+"_F"+f+"_RR"+rr;
                        keys.Add(b);
                        keys.Add(b+"_C1");
                    }
            return keys.ToArray();
        }
        private static readonly string[] V74SurvivalFreshKey=V74BuildSurvivalFreshKeys();
        private static double V74SurvivalFreshReactionForKey(string k)
        {
            if(k.StartsWith("R025_"))return .25;
            if(k.StartsWith("R050_"))return .50;
            if(k.StartsWith("R075_"))return .75;
            return 1.00;
        }
        private static double V74SurvivalFreshFibForKey(string k)
        {
            if(k.Contains("_F236_"))return .236;
            if(k.Contains("_F382_"))return .382;
            if(k.Contains("_F500_"))return .500;
            if(k.Contains("_F618_"))return .618;
            return .786;
        }
        private static double V74SurvivalFreshDesiredRrForKey(string k) => k.Contains("_RR25")?2.50:2.30;
        private static bool V74SurvivalFreshRequiresConfirmation(string k) => k.EndsWith("_C1");
        private static readonly double[] V74SurvivalFreshReactionR=V74SurvivalFreshKey.Select(V74SurvivalFreshReactionForKey).ToArray();
        private static readonly double[] V74SurvivalFreshFibRetrace=V74SurvivalFreshKey.Select(V74SurvivalFreshFibForKey).ToArray();
        private static readonly double[] V74SurvivalFreshDesiredRr=V74SurvivalFreshKey.Select(V74SurvivalFreshDesiredRrForKey).ToArray();
        // High-conviction delayed capital: preserve canonical payoff asymmetry by waiting
        // until the virtual harmonic thesis has already demonstrated 1.75R/2.00R reaction.
        // Capital then enters only after a later completed M1 hold; stop is the completed
        // confirmation bar micro-structure and route NetRR must remain >=2.30.
        private static readonly double[] V74HighConvictionReactionR = { 1.75, 1.75, 2.00, 2.00 };
        private static readonly bool[] V74HighConvictionRequireDirectional = { false, true, false, true };
        private static readonly string[] V74HighConvictionKey = { "HC175_HOLD", "HC175_DIR", "HC200_HOLD", "HC200_DIR" };

        // V74 micro-positive-arm barbell reconstruction after Run #72.
        // The entry remains the same completed-bar causal reaction/hold route. Only
        // post-entry first-passage management changes: +0.05R/+0.10R/+0.15R is
        // observed, then a later completed M1 close must still hold +0.02/+0.05/+0.08R
        // before a single-basket 20%/30% crystallization. The remaining runner moves
        // to break-even and keeps the unchanged canonical target. No same-bar arm,
        // no stop widening, Grid, DCA, recovery, duplicate thesis or future label.
        // V74 physical EARLY action space. F00/F10 are now first-class real
        // completed-bar routes rather than diagnostic extrapolations from F20/F30.
        private static string[] V74BuildSequentialKeys()
        {
            var keys=new List<string>();
            foreach(var m in new[]{"05","10","15"})
                foreach(var rr in new[]{"35","40"})
                    foreach(var r in new[]{"025","050"})
                        foreach(var h in new[]{"H","D"})
                            foreach(var f in new[]{"00","10","20","30"})
                                keys.Add("M"+m+"_R"+r+"_"+h+"_RR"+rr+"_F"+f);
            return keys.ToArray();
        }
        private static double V74SequentialReactionForKey(string k) => k.Contains("_R025_")?.25:.50;
        private static double V74SequentialHoldForKey(string k) => k.Contains("_R025_")?.10:.25;
        private static bool V74SequentialDirectionalForKey(string k) => k.Contains("_D_");
        // Legacy RR35/RR40 labels are retained for artifact compatibility only.
        // V74 qualification economics are fixed at 2.30/2.50 NetRR.
        private static double V74SequentialDesiredRrForKey(string k) => k.Contains("_RR40_")?2.50:2.30;
        private static double V74SequentialFractionForKey(string k)
        {
            if(k.EndsWith("_F00"))return 0.0;
            if(k.EndsWith("_F10"))return .10;
            if(k.EndsWith("_F20"))return .20;
            return .30;
        }
        private static double V74SequentialTriggerForKey(string k) => k.StartsWith("M05_")?.05:(k.StartsWith("M10_")?.10:.15);
        private static double V74SequentialPartialHoldForKey(string k) => k.StartsWith("M05_")?.02:(k.StartsWith("M10_")?.05:.08);

        private static readonly string[] V74SequentialKey = V74BuildSequentialKeys();
        private static readonly double[] V74SequentialReactionR = V74SequentialKey.Select(V74SequentialReactionForKey).ToArray();
        private static readonly double[] V74SequentialHoldR = V74SequentialKey.Select(V74SequentialHoldForKey).ToArray();
        private static readonly bool[] V74SequentialRequireDirectional = V74SequentialKey.Select(V74SequentialDirectionalForKey).ToArray();
        private static readonly double[] V74SequentialDesiredRr = V74SequentialKey.Select(V74SequentialDesiredRrForKey).ToArray();
        private static readonly double[] V74SequentialPartialFraction = V74SequentialKey.Select(V74SequentialFractionForKey).ToArray();
        private static readonly double[] V74SequentialTriggerR = V74SequentialKey.Select(V74SequentialTriggerForKey).ToArray();
        private static readonly double[] V74SequentialPartialHoldR = V74SequentialKey.Select(V74SequentialPartialHoldForKey).ToArray();
        private static readonly double[] V74SequentialAdverseCutR = V74SequentialKey.Select(_=>-.15).ToArray();


        // V74_EVENT_NATIVE_FIB_CARTESIAN_RAW_ALPHA_V11_REBUILD
        // True late-entry auction reuses the proven 48-route family/native payoff
        // geometry (M05/M10/M15 x R025/R050 x H/D x RR35/RR40 x F20/F30),
        // but moves capital admission to the completed-bar M-stage. Post-entry
        // F20/F30 crystallization is downstream execution only and can never feed
        // back into entry selection.
        private static string[] V74BuildLateAuctionKeys()
        {
            var keys=new List<string>();
            foreach(var m in new[]{"05","10","15"})
                foreach(var rr in new[]{"35","40"})
                    foreach(var r in new[]{"025","050"})
                        foreach(var h in new[]{"H","D"})
                            foreach(var f in new[]{"20","30"})
                                keys.Add("M"+m+"_R"+r+"_"+h+"_RR"+rr+"_F"+f);
            return keys.ToArray();
        }
        private static readonly string[] V74LateAuctionKey = V74BuildLateAuctionKeys();

        // V74 final bounded LATE action space. Legacy route labels are retained only so the
        // evidence parser remains stable; semantics are decoded from the route key itself.
        private static double V74LateQualificationReactionR(int k)
        {
            string key=V74LateAuctionKey[k];
            return key.StartsWith("M05_")?.50:(key.StartsWith("M10_")?.75:1.00);
        }
        private static double V74LateQualificationPullbackR(int k)
        {
            return V74LateAuctionKey[k].Contains("_R050_")?.30:.20;
        }
        private static bool V74LateQualificationTwoBar(int k)
        {
            return V74LateAuctionKey[k].Contains("_D_");
        }
        private static double V74LateQualificationNetRr(int k)
        {
            return V74LateAuctionKey[k].Contains("_RR40_")?2.50:2.30;
        }
        private static bool V74LateQualificationStrictClose(int k)
        {
            return V74LateAuctionKey[k].EndsWith("_F30");
        }

        // Pure universe generation has a much smaller formal V74 qualification
        // surface than the historical research harness.  These guards remove only
        // routes/telemetry that evaluate_v74_sequential.py never reads.  External
        // and embedded/runtime modes remain untouched.
        private bool V74ResearchQualificationOnly =>
            EnableV73OpportunityUniverse&&!EnableV74ExternalPolicy&&!EnableV74EmbeddedPolicy&&
            !EnableV72HcogAlpha&&!EnableV72HcapAlpha;
        private static bool V74SequentialQualificationKey(int k)
        {
            string key=V74SequentialKey[k];
            // Formal V74 EARLY qualification is raw F00. F10/F20/F30 are
            // post-entry crystallization variants owned by V75 and must not be
            // substituted by the performance kernel.
            // M05/M10/M15 are completed-M1 confirmation horizons, not HFT and not
            // post-entry management. Keep all raw F00 entry timings in the V74
            // physical action space; selector decides causally among matured routes.
            return key.EndsWith("_F00");
        }
        private static bool V74LateQualificationKey(int k)
        {
            // F20/F30 encode pre-entry confirmation strictness in the late auction.
            // They do not crystallize post-entry PnL, so both are legitimate V74
            // fresh-entry actions. Qualification economics remain >=2.30 NetRR.
            return V74LateAuctionKey[k].EndsWith("_F20")||V74LateAuctionKey[k].EndsWith("_F30");
        }

        private sealed class V72HcogOpportunity
        {
            public string Id, SetupKey, Family, Hypotheses, Lane, Result, FnearEventId;
            public PatternSignal Signal;
            public MtfConflict Conflict;
            public RegimeSnapshot Regime;
            public V72HcogState State;
            public bool Active = true, HasAbcdConfluence, StandaloneAbcd, CapitalSemantic, CoreOverlapAtEntry, CapitalQueued;
            public DateTime DetectedUtc, OverallExpiryUtc, ProofExpiryUtc, LastStageUtc, EntryUtc, FailureBreakUtc;
            public DateTime? PrzTouchUtc, ProofUtc;
            public TradeDirection Direction;
            public double LiquidityExtreme, BosBoundary, FailureBoundary, Entry, Stop, Target, RiskDistance, NetRr, MfeR, MaeR;
            public double HcapQ, HcapLcb, HcapHoldBars;
            public double HypothesisCount, FamilyCount, ParentFamilyCount, MeanGeometryQuality, GeometryQualityRange, MeanPrzConfluence, MeanConfidence;
            public double ProofBodyAtr, ProofRejectionRatio, ProofSweepDepthAtr, ProofReclaimAtr, ProofBosAtr, ProofRetestAtr;
            public bool HcapSelected = true;
            public string HcapFeatureCsv = "", V74FeatureCsv = "", V74LiveProtectionKey = "NONE";
            public int BarsActive;
            public int V74R15AnchorIndex = -1;
            public HashSet<int> V74R15Emitted = new HashSet<int>();
            public List<string> V74R15FrozenFrames = new List<string>();
            public int[] V74ProtectionTriggerBar = Enumerable.Repeat(-1, 5).ToArray();
            public double[] V74ProtectionOutcomeR = Enumerable.Repeat(double.NaN, 5).ToArray();
            public string[] V74MilestoneFeatureCsv = new string[5];
            public int[] V74RcrReactionBar = Enumerable.Repeat(-1, 3).ToArray();
            public bool[] V74RcrActive = new bool[3];
            public int[] V74RcrBars = new int[3];
            public double[] V74RcrEntry = new double[3];
            public double[] V74RcrStop = new double[3];
            public double[] V74RcrTarget = new double[3];
            public double[] V74RcrRisk = new double[3];
            public double[] V74RcrNetRr = new double[3];
            public double[] V74RcrOutcomeR = Enumerable.Repeat(double.NaN, 3).ToArray();
            public double[] V74HybridOutcomeR = Enumerable.Repeat(double.NaN, 4).ToArray();
            public int[] V74ReactionCommitReactionBar = Enumerable.Repeat(-1, 4).ToArray();
            public int[] V74ReactionCommitEntryBar = Enumerable.Repeat(-1, 4).ToArray();
            public bool[] V74ReactionCommitActive = new bool[4];
            public int[] V74ReactionCommitBars = new int[4];
            public int[] V74ReactionCommitStage = Enumerable.Repeat(-1, 4).ToArray();
            public int[] V74ReactionCommitStageBar = Enumerable.Repeat(-1, 4).ToArray();
            public string[] V74ReactionCommitMaturityStateCsv = new string[4];
            public string[] V74ReactionCommitEntryStateCsv = new string[4];
            public string[] V74ReactionCommitPathR7Csv = new string[4];
            public double[] V74ReactionCommitEntry = new double[4];
            public double[] V74ReactionCommitStop = new double[4];
            public double[] V74ReactionCommitTarget = new double[4];
            public double[] V74ReactionCommitRisk = new double[4];
            public double[] V74ReactionCommitNetRr = new double[4];
            public double[] V74ReactionCommitOutcomeR = Enumerable.Repeat(double.NaN, 4).ToArray();
            public int[] V74SurvivalFreshReactionBar = Enumerable.Repeat(-1, V74SurvivalFreshKey.Length).ToArray();
            public int[] V74SurvivalFreshPullbackBar = Enumerable.Repeat(-1, V74SurvivalFreshKey.Length).ToArray();
            public int[] V74SurvivalFreshTriggerBar = Enumerable.Repeat(-1, V74SurvivalFreshKey.Length).ToArray();
            public int[] V74SurvivalFreshEntryBar = Enumerable.Repeat(-1, V74SurvivalFreshKey.Length).ToArray();
            public bool[] V74SurvivalFreshPending = new bool[V74SurvivalFreshKey.Length];
            public bool[] V74SurvivalFreshActive = new bool[V74SurvivalFreshKey.Length];
            public int[] V74SurvivalFreshBars = new int[V74SurvivalFreshKey.Length];
            public double[] V74SurvivalFreshImpulseExtreme = new double[V74SurvivalFreshKey.Length];
            public double[] V74SurvivalFreshPullbackExtreme = new double[V74SurvivalFreshKey.Length];
            public double[] V74SurvivalFreshReclaimHigh = new double[V74SurvivalFreshKey.Length];
            public double[] V74SurvivalFreshReclaimLow = new double[V74SurvivalFreshKey.Length];
            // R9 proof-of-reversal state.  Base routes now require reclaim -> next-bar
            // BOS; C1 routes require the stronger reclaim -> BOS -> retest/hold ->
            // rebreak sequence.  Every timestamp is a completed M1 bar.
            public int[] V74SurvivalFreshProofBar = Enumerable.Repeat(-1, V74SurvivalFreshKey.Length).ToArray();
            public int[] V74SurvivalFreshProofRetestBar = Enumerable.Repeat(-1, V74SurvivalFreshKey.Length).ToArray();
            public double[] V74SurvivalFreshProofHigh = new double[V74SurvivalFreshKey.Length];
            public double[] V74SurvivalFreshProofLow = new double[V74SurvivalFreshKey.Length];
            public double[] V74SurvivalFreshProofRetestExtreme = new double[V74SurvivalFreshKey.Length];
            public double[] V74SurvivalFreshEntry = new double[V74SurvivalFreshKey.Length];
            public double[] V74SurvivalFreshStop = new double[V74SurvivalFreshKey.Length];
            public double[] V74SurvivalFreshTarget = new double[V74SurvivalFreshKey.Length];
            public double[] V74SurvivalFreshRisk = new double[V74SurvivalFreshKey.Length];
            public double[] V74SurvivalFreshNetRr = new double[V74SurvivalFreshKey.Length];
            public double[] V74SurvivalFreshOutcomeR = Enumerable.Repeat(double.NaN, V74SurvivalFreshKey.Length).ToArray();
            public string[] V74SurvivalFreshMaturityStateCsv = new string[V74SurvivalFreshKey.Length];
            public string[] V74SurvivalFreshEntryStateCsv = new string[V74SurvivalFreshKey.Length];
            public string[] V74SurvivalFreshMorphologyCsv = new string[V74SurvivalFreshKey.Length];
            // V74 path-information V2: frozen at the causal fresh-entry decision bar.
            // These are online sufficient statistics of completed M1 bars only; no
            // post-entry price, MFE/MAE, TP/SL or outcome can enter this vector.
            public string[] V74SurvivalFreshPathV2Csv = new string[V74SurvivalFreshKey.Length];

            // V74 V12: event-native post-stop failure continuation. The original
            // harmonic reversal remains a -1R outcome; this is a distinct fresh,
            // opposite-direction action that becomes legal only after completed-bar
            // structural invalidation -> later retest -> later BOS.
            public bool V74FailureObserved, V74FailureRetestObserved, V74FailureFreshActive;
            public int V74FailureBreakBar=-1, V74FailureRetestBar=-1, V74FailureEntryBar=-1, V74FailureFreshBars;
            public double V74FailureBoundary, V74FailureRetestHigh, V74FailureRetestLow;
            public double V74FailureEntry, V74FailureStop, V74FailureTarget, V74FailureRisk, V74FailureNetRr;
            public double V74FailureOutcomeR=double.NaN;
            public string V74FailureMaturityStateCsv="", V74FailureEntryStateCsv="", V74FailurePathR7Csv="";
            public int[] V74HighConvictionReactionBar = Enumerable.Repeat(-1, 4).ToArray();
            public int[] V74HighConvictionEntryBar = Enumerable.Repeat(-1, 4).ToArray();
            public int[] V74HighConvictionBars = new int[4];
            public bool[] V74HighConvictionActive = new bool[4];
            public bool[] V74HighConvictionPositiveArmed = new bool[4];
            public string[] V74HighConvictionMaturityStateCsv = new string[4];
            public string[] V74HighConvictionEntryStateCsv = new string[4];
            public string[] V74HighConvictionPathR7Csv = new string[4];
            public double[] V74HighConvictionEntry = new double[4];
            public double[] V74HighConvictionStop = new double[4];
            public double[] V74HighConvictionTarget = new double[4];
            public double[] V74HighConvictionRisk = new double[4];
            public double[] V74HighConvictionNetRr = new double[4];
            public double[] V74HighConvictionOutcomeR = Enumerable.Repeat(double.NaN, 4).ToArray();
            public int[] V74SequentialReactionBar = Enumerable.Repeat(-1,V74SequentialKey.Length).ToArray();
            public int[] V74SequentialEntryBar = Enumerable.Repeat(-1,V74SequentialKey.Length).ToArray();
            public bool[] V74SequentialActive = new bool[V74SequentialKey.Length];
            public bool[] V74SequentialPositiveArmed = new bool[V74SequentialKey.Length];
            public int[] V74SequentialBars = new int[V74SequentialKey.Length];
            public int[] V74SequentialTriggerBar = Enumerable.Repeat(-1,V74SequentialKey.Length).ToArray();
            public int[] V74SequentialLockBar = Enumerable.Repeat(-1,V74SequentialKey.Length).ToArray();
            public double[] V74SequentialLockedR = new double[V74SequentialKey.Length];
            public double[] V74SequentialRouteMfeR = new double[V74SequentialKey.Length];
            public double[] V74SequentialRouteMaeR = new double[V74SequentialKey.Length];
            public double[] V74SequentialEntry = new double[V74SequentialKey.Length];
            public double[] V74SequentialStop = new double[V74SequentialKey.Length];
            public double[] V74SequentialTarget = new double[V74SequentialKey.Length];
            public double[] V74SequentialRisk = new double[V74SequentialKey.Length];
            public double[] V74SequentialNetRr = new double[V74SequentialKey.Length];
            public double[] V74SequentialOutcomeR = Enumerable.Repeat(double.NaN,V74SequentialKey.Length).ToArray();
            public string V74SequentialState025Csv = "", V74SequentialState050Csv = "";
            public string[] V74SequentialEntryStateCsv = new string[V74SequentialKey.Length];
            public string[] V74SequentialPathR7Csv = new string[V74SequentialKey.Length];
            public string[] V74SequentialTriggerStateCsv = new string[V74SequentialKey.Length];
            public string[] V74SequentialDecisionStateCsv = new string[V74SequentialKey.Length];

            // True late-entry auction telemetry. Reaction/anchor/trigger bars are all
            // observed before capital entry. Outcome starts only after V74LateAuctionEntryBar.
            public int[] V74LateAuctionReactionBar = Enumerable.Repeat(-1,V74LateAuctionKey.Length).ToArray();
            public int[] V74LateAuctionAnchorBar = Enumerable.Repeat(-1,V74LateAuctionKey.Length).ToArray();
            public int[] V74LateAuctionTriggerBar = Enumerable.Repeat(-1,V74LateAuctionKey.Length).ToArray();
            public int[] V74LateAuctionEntryBar = Enumerable.Repeat(-1,V74LateAuctionKey.Length).ToArray();
            public bool[] V74LateAuctionPending = new bool[V74LateAuctionKey.Length];
            public bool[] V74LateAuctionActive = new bool[V74LateAuctionKey.Length];
            public int[] V74LateAuctionBars = new int[V74LateAuctionKey.Length];
            public double[] V74LateAuctionAnchorEntry = new double[V74LateAuctionKey.Length];
            public double[] V74LateAuctionAnchorStop = new double[V74LateAuctionKey.Length];
            public double[] V74LateAuctionAnchorRisk = new double[V74LateAuctionKey.Length];
            public double[] V74LateAuctionAnchorMfeR = new double[V74LateAuctionKey.Length];
            public double[] V74LateAuctionAnchorMaeR = new double[V74LateAuctionKey.Length];
            public double[] V74LateAuctionEntry = new double[V74LateAuctionKey.Length];
            public double[] V74LateAuctionStop = new double[V74LateAuctionKey.Length];
            public double[] V74LateAuctionTarget = new double[V74LateAuctionKey.Length];
            public double[] V74LateAuctionRisk = new double[V74LateAuctionKey.Length];
            public double[] V74LateAuctionNetRr = new double[V74LateAuctionKey.Length];
            public double[] V74LateAuctionOutcomeR = Enumerable.Repeat(double.NaN,V74LateAuctionKey.Length).ToArray();
            public string[] V74LateAuctionMaturityStateCsv = new string[V74LateAuctionKey.Length];
            public string[] V74LateAuctionEntryStateCsv = new string[V74LateAuctionKey.Length];
            public string[] V74LateAuctionPathR7Csv = new string[V74LateAuctionKey.Length];

            public bool[] V74LateAuctionPositiveArmed = new bool[V74LateAuctionKey.Length];
            public int[] V74LateAuctionPostTriggerBar = Enumerable.Repeat(-1,V74LateAuctionKey.Length).ToArray();
            public int[] V74LateAuctionLockBar = Enumerable.Repeat(-1,V74LateAuctionKey.Length).ToArray();
            public double[] V74LateAuctionLockedR = new double[V74LateAuctionKey.Length];
            public double[] V74LateAuctionRouteMfeR = new double[V74LateAuctionKey.Length];
            public double[] V74LateAuctionRouteMaeR = new double[V74LateAuctionKey.Length];

        }

        private readonly Dictionary<string,V72HcogOpportunity> _v72Hcog = new Dictionary<string,V72HcogOpportunity>(StringComparer.Ordinal);
        private readonly HashSet<string> _v72HcogSeen = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string,V72PayoffAccumulator> _v72HcogCensus = new Dictionary<string,V72PayoffAccumulator>(StringComparer.Ordinal);
        private readonly HashSet<string> _v72HcogPayoffSeen = new HashSet<string>(StringComparer.Ordinal);
        private int _v72HcogSeq, _v72HcogDetected, _v72HcogPrzTouched, _v72HcogProofs, _v72HcogArmed, _v72HcogClosed;
        private int _v72HcogFailureArmed, _v72HcogCoreOverlapAtEntry, _v72HcogAbcdPrimitive, _v72HcogCapitalQueued;

        private double V72HcogRatioResidual(double value,double lo,double hi)
        {
            if(hi<=0||hi<lo)return 0;
            if(!double.IsFinite(value)||value<=0)return 4.0;
            double mid=(lo+hi)*.5,half=Math.Max(.03,Math.Abs(hi-lo)*.5);
            return Math.Abs(value-mid)/half;
        }

        private double V72HcogGeometryLoss(PatternSignal s)
        {
            if(s==null||s.Profile==null)return 999;
            var p=s.Profile;double sum=0;int n=0;
            Action<double,double,double> add=(v,lo,hi)=>{if(hi<=0||hi<lo)return;sum+=V72HcogRatioResidual(v,lo,hi);n++;};
            add(s.Xab,p.XabMin,p.XabMax);add(s.Abc,p.AbcMin,p.AbcMax);add(s.Bcd,p.BcdMin,p.BcdMax);add(s.Xad,p.XadMin,p.XadMax);add(s.AbCd,p.AbcDMin,p.AbcDMax);
            return (n>0?sum/n:0)-.25*VClamp(s.GeometryQuality)-.25*VClamp(s.PrzConfluence);
        }

        private PatternSignal V72HcogSelectPrimary(List<PatternSignal> xs)
        {
            var parent=xs.Where(x=>!string.Equals(V71FamilyKey(x.PatternName),"ABCD",StringComparison.OrdinalIgnoreCase))
                .OrderBy(V72HcogGeometryLoss).ThenByDescending(x=>x.PrzConfluence).ThenByDescending(x=>x.GeometryQuality).FirstOrDefault();
            return parent??xs.OrderBy(V72HcogGeometryLoss).ThenByDescending(x=>x.PrzConfluence).ThenByDescending(x=>x.GeometryQuality).FirstOrDefault();
        }

        private void V72HcogTrackRawPool(IEnumerable<PatternSignal> pool,HarmonicState h4,HarmonicState h1,RegimeSnapshot regime)
        {
            if(!EnableV72HcogAlpha && !EnableV72HcapAlpha && !EnableV73OpportunityUniverse && !EnableV74ExternalPolicy && !EnableV74EmbeddedPolicy)return;
            if (EnableV73FnearResearch)
            {
                V73FnearTrack(pool, h4, h1, regime);
                return;
            }
            // Event-native identity: alternate X/A/B/C geometries ending at the
            // same direction/time/D pivot are hypotheses of one harmonic completion.
            bool eventNative=EnableV73OpportunityUniverse||EnableV74ExternalPolicy||EnableV74EmbeddedPolicy;
            foreach(var g in (pool??Enumerable.Empty<PatternSignal>()).Where(V71ExpansionIntegrity)
                .GroupBy(x=>eventNative?V73EventIdentityKey(x):BuildSetupGeometryKey(x)))
            {
                string eventKey=g.Key;if(string.IsNullOrWhiteSpace(eventKey)||!_v72HcogSeen.Add(eventKey))continue;
                var xs=g.ToList();var s=V72HcogSelectPrimary(xs);if(s==null)continue;
                string setup=eventNative?eventKey:BuildSetupGeometryKey(s);
                string fam=V71FamilyKey(s.PatternName);bool abcd=xs.Any(x=>V71FamilyKey(x.PatternName)=="ABCD");bool standalone=fam=="ABCD";
                var eventFamilies=xs.Select(x=>V71FamilyKey(x.PatternName)).Distinct().ToList();
                var parentFamilies=eventFamilies.Where(x=>x!="ABCD").ToList();
                double meanG=xs.Count>0?xs.Average(x=>x.GeometryQuality):0.0;
                double rangeG=xs.Count>0?xs.Max(x=>x.GeometryQuality)-xs.Min(x=>x.GeometryQuality):0.0;
                double meanPrz=xs.Count>0?xs.Average(x=>x.PrzConfluence):0.0;
                double meanConf=xs.Count>0?xs.Average(x=>x.Confidence):0.0;
                if(abcd)_v72HcogAbcdPrimitive++;
                DateTime now=Server.Time.ToUniversalTime();
                var o=new V72HcogOpportunity{Id="HCOG-"+(++_v72HcogSeq).ToString("D7"),SetupKey=setup,Family=fam,
                    Hypotheses=string.Join(",",xs.Select(x=>V71FamilyKey(x.PatternName)).Distinct().OrderBy(x=>x)),Signal=s,
                    Conflict=ClassifyMtfConflict(s.Direction,h4,h1),Regime=regime,State=V72HcogState.WAIT_PRZ,DetectedUtc=now,
                    OverallExpiryUtc=now.AddMinutes(15.0*Math.Max(2,Math.Min(V71ExpansionTtlM15Bars,s.Profile.MaxAgeM15Bars))),
                    Direction=s.Direction,HasAbcdConfluence=abcd,StandaloneAbcd=standalone,CapitalSemantic=!standalone,
                    HypothesisCount=xs.Count,FamilyCount=eventFamilies.Count,ParentFamilyCount=parentFamilies.Count,
                    MeanGeometryQuality=meanG,GeometryQualityRange=rangeG,MeanPrzConfluence=meanPrz,MeanConfidence=meanConf,
                    Lane=standalone?"HCOG_ABCD_STANDALONE_SHADOW":"HCOG_PENDING"};
                _v72Hcog[o.Id]=o;_v72HcogDetected++;
                if(!EnableV73OpportunityUniverse)Print("[V72-HCOG-DETECTED] id={0} setup={1} family={2} hypotheses={3} abcd={4} fitLoss={5:F6} conflict={6}",
                    o.Id,o.SetupKey,o.Family,o.Hypotheses,o.HasAbcdConfluence,V72HcogGeometryLoss(s),o.Conflict);
            }
        }

        private bool V72HcogStructuralBreak(int i,PatternSignal s)
        {
            double c=_m1Bars.ClosePrices[i];return s.Direction==TradeDirection.Buy?c<s.StructuralInvalidation:c>s.StructuralInvalidation;
        }

        private void V72HcogStartFailure(DateTime utc,V72HcogOpportunity o)
        {
            o.Direction=V72OppositeDirection(o.Signal.Direction);o.FailureBoundary=o.Signal.StructuralInvalidation;o.FailureBreakUtc=utc;
            o.ProofExpiryUtc=V72NextM15Boundary(utc).AddMinutes(15);if(o.ProofExpiryUtc>o.OverallExpiryUtc)o.ProofExpiryUtc=o.OverallExpiryUtc;
            o.LastStageUtc=utc;o.State=V72HcogState.FAILURE_WAIT_RETEST;
            if(!EnableV73OpportunityUniverse)Print("[V72-HCOG-FAILURE-BREAK] id={0} family={1} boundary={2:F5} dir={3} expiry={4:o}",o.Id,o.Family,o.FailureBoundary,o.Direction,o.ProofExpiryUtc);
        }

        private double[] V74ResearchFeatures(V72HcogOpportunity o)
        {
            var s=o==null?null:o.Signal;var r=o==null?null:o.Regime;
            if(s==null)return Enumerable.Repeat(0.0,53).ToArray();
            double atrPips=r==null?0.0:Math.Max(1e-9,r.AtrM15Pips);
            double riskPips=Math.Max(1e-9,PriceToPips(Math.Abs(o.Entry-o.Stop)));
            double targetPips=Math.Max(0.0,PriceToPips(Math.Abs(o.Target-o.Entry)));
            double przWidthPips=Math.Max(0.0,PriceToPips(Math.Abs(s.PrzHigh-s.PrzLow)));
            DateTime entryUtc=o.EntryUtc==default(DateTime)?Server.Time.ToUniversalTime():o.EntryUtc;
            double detectBars=Math.Max(0.0,(entryUtc-o.DetectedUtc).TotalMinutes/15.0);
            double touchBars=o.PrzTouchUtc.HasValue?Math.Max(0.0,(entryUtc-o.PrzTouchUtc.Value).TotalMinutes/15.0):detectBars;
            double completionBars=Math.Max(0.0,(entryUtc-s.CompletionTime.ToUniversalTime()).TotalMinutes/15.0);
            double liquidityR=0.0;
            if(o.RiskDistance>1e-12)
                liquidityR=o.Direction==TradeDirection.Buy?(o.Entry-o.LiquidityExtreme)/o.RiskDistance:(o.LiquidityExtreme-o.Entry)/o.RiskDistance;
            double bosR=o.RiskDistance>1e-12?Math.Abs(o.Entry-o.BosBoundary)/o.RiskDistance:0.0;
            var p=s.Profile;
            double rxab=p==null?4.0:V72HcogRatioResidual(s.Xab,p.XabMin,p.XabMax);
            double rabc=p==null?4.0:V72HcogRatioResidual(s.Abc,p.AbcMin,p.AbcMax);
            double rbcd=p==null?4.0:V72HcogRatioResidual(s.Bcd,p.BcdMin,p.BcdMax);
            double rxad=p==null?4.0:V72HcogRatioResidual(s.Xad,p.XadMin,p.XadMax);
            double rabcd=p==null?4.0:V72HcogRatioResidual(s.AbCd,p.AbcDMin,p.AbcDMax);
            double geometryLoss=Math.Max(0.0,V72HcogGeometryLoss(s));
            return new[]
            {
                VClamp(s.GeometryQuality),VClamp(s.PrzConfluence),VClamp(s.Confidence),
                VClamp(s.TimeSymmetry),VClamp(s.PivotQuality),VClamp(o.NetRr/4.0),
                r==null?0.0:VClamp(r.Efficiency),r==null?0.0:V71AtrFit(r),
                r==null?0.0:VClamp(r.ExtensionAtr/2.0),r==null?0.0:VClamp(r.TrendStrength),
                r==null?0.5:VClamp((r.AdxH1Slope+1.0)*0.5),V71MtfScore(o.Conflict),
                VClamp(s.Xab/1.5),VClamp(s.Abc/2.0),VClamp(s.Bcd/4.0),
                VClamp(s.Xad/2.0),VClamp(s.AbCd/3.0),VClamp(s.PivotScale/12.0),
                VClamp((przWidthPips/atrPips)/2.0),VClamp((riskPips/atrPips)/4.0),
                VClamp((targetPips/atrPips)/8.0),VClamp(detectBars/16.0),VClamp(touchBars/8.0),
                VClamp(Math.Max(0.0,liquidityR)/4.0),VClamp(bosR/2.0),
                r==null?0.0:VClamp(r.AtrRatio/3.0),r==null?0.0:VClamp(r.AtrPercentile),
                r==null?0.0:VClamp(r.AdxH1/60.0),r==null?0.0:VClamp(r.AdxH4/60.0),
                r!=null&&r.Transition?1.0:0.0,VClamp((ModeledCostPips()/riskPips)*4.0),
                o.Direction==TradeDirection.Buy?1.0:0.0,o.HasAbcdConfluence?1.0:0.0,
                VClamp(completionBars/16.0),VClamp(o.ProofBodyAtr/2.0),
                VClamp(o.ProofRejectionRatio/3.0),VClamp(o.ProofSweepDepthAtr/2.0),
                VClamp(o.ProofReclaimAtr/2.0),VClamp(o.ProofBosAtr/2.0),VClamp(o.ProofRetestAtr/2.0),
                VClamp(geometryLoss/4.0),VClamp(rxab/4.0),VClamp(rabc/4.0),
                VClamp(rbcd/4.0),VClamp(rxad/4.0),VClamp(rabcd/4.0),
                VClamp(o.HypothesisCount/12.0),VClamp(o.FamilyCount/12.0),VClamp(o.ParentFamilyCount/11.0),
                VClamp(o.MeanGeometryQuality),VClamp(o.GeometryQualityRange),
                VClamp(o.MeanPrzConfluence),VClamp(o.MeanConfidence)
            };
        }

        private bool V72HcogArm(DateTime utc,V72HcogOpportunity o,TradeDirection direction,double entry,double stop,double target,double rr,string lane)
        {
            if(direction==TradeDirection.Neutral||rr+1e-9<MinimumNetRR||!GeometryValid(direction,entry,stop,target))return false;
            double risk=Math.Abs(entry-stop);if(PriceToPips(risk)<MinStopLossPips)return false;
            o.Direction=direction;o.Entry=entry;o.Stop=stop;o.Target=target;o.RiskDistance=risk;o.NetRr=rr;o.EntryUtc=utc;o.ProofUtc=utc;o.State=V72HcogState.ACTIVE;
            o.Lane=o.StandaloneAbcd
                ? (lane=="HCOG_FAILURE_CONTINUATION"?"HCOG_ABCD_STANDALONE_CONTINUATION_SHADOW":"HCOG_ABCD_STANDALONE_REVERSAL_SHADOW")
                : lane;
            o.Regime=BuildRegimeSnapshot();
            o.V74R15AnchorIndex=LastClosedIndex(_m1Bars);
            o.V74FeatureCsv=string.Join(",",V74ResearchFeatures(o).Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
            if (EnableV73FnearResearch)
            {
                V73FnearCount(o.Family, "CAUSAL_PROOF");
                return true;
            }
            if(EnableV74ExternalPolicy||EnableV74EmbeddedPolicy)V74FrozenPolicyScoreOpportunity(o); else V72HcapScoreOpportunity(o);
            o.CoreOverlapAtEntry=V71CoreHasActiveThesis()||_activeSetupOwners.ContainsKey(o.SetupKey)||_executedSetupKeys.Contains(o.SetupKey);
            if(o.CoreOverlapAtEntry)_v72HcogCoreOverlapAtEntry++;_v72HcogProofs++;_v72HcogArmed++;if(lane=="HCOG_FAILURE_CONTINUATION")_v72HcogFailureArmed++;
            if(!EnableV73OpportunityUniverse)Print("[V72-HCOG-PROVED] id={0} family={1} lane={2} dir={3} entry={4:F5} stop={5:F5} target={6:F5} netRR={7:F4} coreOverlap={8} abcd={9}",
                o.Id,o.Family,o.Lane,o.Direction,o.Entry,o.Stop,o.Target,o.NetRr,o.CoreOverlapAtEntry,o.HasAbcdConfluence);
            bool v74StandaloneCapital=o.StandaloneAbcd&&(EnableV74ExternalPolicy||EnableV74EmbeddedPolicy)&&o.HcapSelected;
            if((o.CapitalSemantic||v74StandaloneCapital)&&EnableV71ExpansionExecution&&((!EnableV72HcapAlpha&&!EnableV74ExternalPolicy&&!EnableV74EmbeddedPolicy)||o.HcapSelected))V72HcogQueueCapital(o,utc);
            return true;
        }

        private void V72HcogQueueCapital(V72HcogOpportunity o,DateTime utc)
        {
            if(o==null||o.CapitalQueued)return;
            bool v74StandaloneCapital=o.StandaloneAbcd&&(EnableV74ExternalPolicy||EnableV74EmbeddedPolicy)&&o.HcapSelected;
            if(o.StandaloneAbcd&&!v74StandaloneCapital)return;
            DateTime exp=V72NextM15Boundary(utc).AddMinutes(15);if(exp>o.OverallExpiryUtc)exp=o.OverallExpiryUtc;if(exp<=utc.AddSeconds(1))return;
            string cid=((EnableV74ExternalPolicy||EnableV74EmbeddedPolicy)?"V71EXP-V74-":(EnableV72HcapAlpha?"V71EXP-HCAP-":"V71EXP-HCOG-"))+o.Id.Substring(Math.Max(0,o.Id.Length-7));if(_v71Expansion.ContainsKey(cid))return;
            var e=new V71ExpansionCandidate{CandidateId=cid,IdentityKey=o.SetupKey+((EnableV74ExternalPolicy||EnableV74EmbeddedPolicy)?"|V74":(EnableV72HcapAlpha?"|HCAP":"|HCOG")),SetupKey=o.SetupKey,Signal=o.Signal,Conflict=o.Conflict,
                Route=o.Lane=="HCOG_FAILURE_CONTINUATION"?HarmonicRoute.FAILURE_CONTINUATION:V71ExpansionRoute(o.Signal,o.Conflict,o.Regime),Regime=o.Regime,
                State=V71ExpansionState.ARMED,IsActive=true,DetectedUtc=o.DetectedUtc,ExpiryUtc=exp,PrzTouchUtc=o.PrzTouchUtc,ReactionProofUtc=o.ProofUtc,
                ConfirmationScore=1.0,NetRR=o.NetRr,EntryAnchor=o.Entry,StructuralStop=o.Stop,CanonicalTarget=o.Target,RiskDistance=o.RiskDistance,
                TargetR=Math.Abs(o.Target-o.Entry)/Math.Max(o.RiskDistance,_symbol.PipSize),CapitalDirection=o.Direction,CapitalEligible=true,CoreOverlapObserved=false,
                CapitalReady=true,AwaitingPullbackFill=true,PullbackFilled=false,PullbackExpiryUtc=exp,CapitalLane=o.Lane,
                AbcdRole=o.StandaloneAbcd?"ABCD_STANDALONE_OOF_PROVED":(o.HasAbcdConfluence?"PARENT_PLUS_ABCD_CONFLUENCE":"PARENT_FAMILY"),V74ProtectionKey=o.V74LiveProtectionKey,AsymmetryCompression=(EnableV72HcapAlpha||EnableV74ExternalPolicy||EnableV74EmbeddedPolicy)?Math.Max(.0001,o.HcapLcb/Math.Max(.25,o.HcapHoldBars/60.0)):Math.Max(.10,Math.Abs(o.Signal.D.Price-o.Stop)/Math.Max(o.RiskDistance,_symbol.PipSize)),
                EdgeMean=(EnableV72HcapAlpha||EnableV74ExternalPolicy||EnableV74EmbeddedPolicy)?o.HcapQ:o.NetRr,EdgeLcb=(EnableV72HcapAlpha||EnableV74ExternalPolicy||EnableV74EmbeddedPolicy)?o.HcapLcb:o.NetRr};
            _v71Expansion[cid]=e;_v71ExpansionDetected++;o.CapitalQueued=true;_v72HcogCapitalQueued++;
            Print("[V72-HCOG-CAPITAL-QUEUE] id={0} cid={1} setup={2} family={3} lane={4} expiry={5:o}",o.Id,cid,o.SetupKey,o.Family,o.Lane,exp);
        }

        private void V72HcogProcessFailureRetest(int i,DateTime utc,V72HcogOpportunity o)
        {
            if(utc<=o.FailureBreakUtc)return;if(utc>=o.ProofExpiryUtc){o.Active=false;o.State=V72HcogState.EXPIRED;return;}
            double open=_m1Bars.OpenPrices[i],close=_m1Bars.ClosePrices[i],high=_m1Bars.HighPrices[i],low=_m1Bars.LowPrices[i];
            bool touched=o.Direction==TradeDirection.Buy?low<=o.FailureBoundary:high>=o.FailureBoundary;
            bool side=o.Direction==TradeDirection.Buy?close>o.FailureBoundary:close<o.FailureBoundary;
            bool directional=o.Direction==TradeDirection.Buy?close>open:close<open;if(!(touched&&side&&directional))return;
            double buffer=Math.Max(PipsToPrice(ModeledCostPips()),_symbol.PipSize),entry=close;
            double stop=o.Direction==TradeDirection.Buy?Math.Min(low,o.FailureBoundary)-buffer:Math.Max(high,o.FailureBoundary)+buffer;
            double risk=Math.Abs(entry-stop);if(PriceToPips(risk)<MinStopLossPips)return;double cost=PipsToPrice(ModeledCostPips());
            double target=o.Direction==TradeDirection.Buy?entry+2.0*risk+cost:entry-2.0*risk-cost;
            double rr=(PriceToPips(Math.Abs(target-entry))-ModeledCostPips())/Math.Max(1e-9,PriceToPips(risk));
            double atr=Atr(_m1Bars,14,i);
            o.ProofBodyAtr=atr>0?Math.Abs(close-open)/atr:0.0;
            o.ProofRetestAtr=atr>0?Math.Abs(close-o.FailureBoundary)/atr:0.0;
            V72HcogArm(utc,o,o.Direction,entry,stop,target,rr,"HCOG_FAILURE_CONTINUATION");
        }

        private void V72HcogProcessProof(int i,DateTime utc,V72HcogOpportunity o)
        {
            if(utc>=o.ProofExpiryUtc){o.Active=false;o.State=V72HcogState.EXPIRED;return;}
            var s=o.Signal;double open=_m1Bars.OpenPrices[i],close=_m1Bars.ClosePrices[i],high=_m1Bars.HighPrices[i],low=_m1Bars.LowPrices[i];
            double pc=_m1Bars.ClosePrices[i-1],ph=Math.Max(_m1Bars.HighPrices[i-1],_m1Bars.HighPrices[i-2]),pl=Math.Min(_m1Bars.LowPrices[i-1],_m1Bars.LowPrices[i-2]);
            double body=Math.Max(Math.Abs(close-open),_symbol.PipSize),atr=Atr(_m1Bars,14,i);bool buy=s.Direction==TradeDirection.Buy;
            bool directional=buy?close>open:close<open,reclaim=buy?(close>s.PrzLow&&close>=pc):(close<s.PrzHigh&&close<=pc),bos=buy?close>ph:close<pl;
            double rejectionWick=buy?Math.Max(0,Math.Min(open,close)-low):Math.Max(0,high-Math.Max(open,close));
            double rejectionRatio=rejectionWick/Math.Max(body,_symbol.PipSize);
            double sweepDepth=buy?Math.Max(0,_m1Bars.LowPrices[i-1]-low):Math.Max(0,high-_m1Bars.HighPrices[i-1]);
            double sweepDepthAtr=atr>0?sweepDepth/atr:0.0;
            bool rejection=rejectionRatio>=.5;
            bool failed=buy?(low<_m1Bars.LowPrices[i-1]&&close>_m1Bars.LowPrices[i-1]):(high>_m1Bars.HighPrices[i-1]&&close<_m1Bars.HighPrices[i-1]);
            bool sweep=buy?low<_m1Bars.LowPrices[i-1]:high>_m1Bars.HighPrices[i-1];
            bool inside=close>=Math.Min(s.PrzLow,s.PrzHigh)&&close<=Math.Max(s.PrzLow,s.PrzHigh),displacement=atr>0&&body>=atr*.30;
            if(buy)o.LiquidityExtreme=o.LiquidityExtreme==0?low:Math.Min(o.LiquidityExtreme,low);else o.LiquidityExtreme=o.LiquidityExtreme==0?high:Math.Max(o.LiquidityExtreme,high);
            bool extension=o.Family=="AltBat"||o.Family=="Butterfly"||o.Family=="Crab"||o.Family=="DeepCrab";
            bool transition=o.Family=="Shark"||o.Family=="FiveZero";bool liquidity=extension?(sweep&&failed):(transition?failed:(rejection||failed));
            if(o.State==V72HcogState.WAIT_LIQUIDITY){if(!liquidity)return;o.ProofBodyAtr=atr>0?body/atr:0.0;o.ProofRejectionRatio=rejectionRatio;o.ProofSweepDepthAtr=sweepDepthAtr;o.LastStageUtc=utc;o.State=V72HcogState.WAIT_RECLAIM;return;}
            if(o.State==V72HcogState.WAIT_RECLAIM){if(utc<=o.LastStageUtc)return;bool pass=(extension||transition)?(reclaim||inside):reclaim;if(!pass)return;double reclaimDist=buy?Math.Max(0,close-s.PrzLow):Math.Max(0,s.PrzHigh-close);o.ProofReclaimAtr=atr>0?reclaimDist/atr:0.0;o.LastStageUtc=utc;o.State=V72HcogState.WAIT_BOS;return;}
            if(o.State==V72HcogState.WAIT_BOS){if(utc<=o.LastStageUtc)return;bool pass=transition?(bos&&directional):(bos&&displacement);if(!pass)return;o.BosBoundary=buy?ph:pl;o.ProofBosAtr=atr>0?Math.Abs(close-o.BosBoundary)/atr:0.0;o.ProofBodyAtr=Math.Max(o.ProofBodyAtr,atr>0?body/atr:0.0);o.LastStageUtc=utc;o.State=V72HcogState.WAIT_RETEST;return;}
            if(o.State==V72HcogState.WAIT_RETEST)
            {
                if(utc<=o.LastStageUtc)return;bool touched=buy?low<=o.BosBoundary:high>=o.BosBoundary,side=buy?close>o.BosBoundary:close<o.BosBoundary;
                if(!(touched&&side&&directional))return;o.ProofRetestAtr=atr>0?Math.Abs(close-o.BosBoundary)/atr:0.0;double buffer=Math.Max(PipsToPrice(ModeledCostPips()),_symbol.PipSize);
                double causalStop=buy?o.LiquidityExtreme-buffer:o.LiquidityExtreme+buffer,stop=buy?Math.Max(s.StructuralInvalidation,causalStop):Math.Min(s.StructuralInvalidation,causalStop);
                double target,rr;if(!SelectCanonicalBasketTarget(s,close,stop,out target,out rr))return;V72HcogArm(utc,o,s.Direction,close,stop,target,rr,"HCOG_REVERSAL");
            }
        }

        private void V72HcogRecord(V72HcogOpportunity o,double r)
        {
            string dedupe=o.SetupKey+"|"+o.Lane;if(!_v72HcogPayoffSeen.Add(dedupe))return;string key=o.Lane+"|"+o.Family;V72PayoffAccumulator z;
            if(!_v72HcogCensus.TryGetValue(key,out z)){z=new V72PayoffAccumulator();_v72HcogCensus[key]=z;}z.N++;z.SumR+=r;z.SumSqR+=r*r;
            if(r>0){z.GrossProfitR+=r;z.Wins++;}else if(r<0)z.GrossLossR+=-r;
        }

        private double[] V74MilestoneFeatures(V72HcogOpportunity o,int i,double milestoneR)
        {
            if(o==null||o.RiskDistance<=0||i<0||i>=_m1Bars.Count)return Enumerable.Repeat(0.0,12).ToArray();
            double open=_m1Bars.OpenPrices[i],close=_m1Bars.ClosePrices[i],high=_m1Bars.HighPrices[i],low=_m1Bars.LowPrices[i];
            double atr=Math.Max(_symbol.PipSize,Atr(_m1Bars,14,i)),body=Math.Max(_symbol.PipSize,Math.Abs(close-open));
            bool buy=o.Direction==TradeDirection.Buy;
            double closeR=(buy?close-o.Entry:o.Entry-close)/o.RiskDistance;
            double favWick=buy?Math.Max(0,high-Math.Max(open,close)):Math.Max(0,Math.Min(open,close)-low);
            double adverseWick=buy?Math.Max(0,Math.Min(open,close)-low):Math.Max(0,high-Math.Max(open,close));
            bool directional=buy?close>open:close<open;
            double remainingR=Math.Abs(o.Target-close)/Math.Max(o.RiskDistance,_symbol.PipSize);
            var rr=BuildRegimeSnapshot();
            return new[]
            {
                VClamp(milestoneR/2.0),
                VClamp(o.BarsActive/180.0),
                VClamp((closeR+1.0)/4.0),
                VClamp(o.MfeR/3.0),
                VClamp(o.MaeR/2.0),
                VClamp((body/atr)/2.0),
                VClamp((favWick/body)/3.0),
                VClamp((adverseWick/body)/3.0),
                VClamp(Math.Max(0.0,o.MfeR-closeR)/2.0),
                VClamp(remainingR/4.0),
                directional?1.0:0.0,
                rr==null?0.0:VClamp(rr.Efficiency)
            };
        }

        private double[] V74RouteStateFeatures(V72HcogOpportunity o,int i,double entry,double risk,double target,
            int bars,double mfeR,double maeR,double milestoneR,bool reverseDirection=false)
        {
            const int FeatureCount=10*8;
            if(o==null||risk<=0||i<0||i>=_m1Bars.Count)return Enumerable.Repeat(0.0,FeatureCount).ToArray();
            double open=_m1Bars.OpenPrices[i],close=_m1Bars.ClosePrices[i],high=_m1Bars.HighPrices[i],low=_m1Bars.LowPrices[i];
            double atr=Math.Max(_symbol.PipSize,Atr(_m1Bars,14,i)),body=Math.Max(_symbol.PipSize,Math.Abs(close-open));
            bool buy=reverseDirection?o.Direction==TradeDirection.Sell:o.Direction==TradeDirection.Buy;
            double closeR=(buy?close-entry:entry-close)/risk;
            double favWick=buy?Math.Max(0,high-Math.Max(open,close)):Math.Max(0,Math.Min(open,close)-low);
            double adverseWick=buy?Math.Max(0,Math.Min(open,close)-low):Math.Max(0,high-Math.Max(open,close));
            double remainingR=Math.Abs(target-close)/Math.Max(risk,_symbol.PipSize);
            double mom3=0.0,mom5=0.0;
            if(i>=3){double p3=_m1Bars.ClosePrices[i-3];mom3=(buy?close-p3:p3-close)/atr;}
            if(i>=5){double p5=_m1Bars.ClosePrices[i-5];mom5=(buy?close-p5:p5-close)/atr;}
            double range=Math.Max(_symbol.PipSize,high-low);
            double alignedClose=buy?(close-low)/range:(high-close)/range;
            var rr=BuildRegimeSnapshot();
            DateTime utc=_m1Bars.OpenTimes[i].ToUniversalTime();
            double phase=(utc.Hour*60.0+utc.Minute)/1440.0;

            // V74 causal path-state v3: every term below is observable no later than
            // this completed M1 decision bar. No future MFE/MAE/outcome is referenced.
            double v1=0.0,prevV1=0.0,dir3=0.0,dir5=0.0,abs3=0.0,abs5=0.0,avgRange5=0.0;
            if(i>=1)
            {
                double p1=_m1Bars.ClosePrices[i-1];
                v1=(buy?close-p1:p1-close)/atr;
            }
            if(i>=2)
            {
                double p1=_m1Bars.ClosePrices[i-1],p2=_m1Bars.ClosePrices[i-2];
                prevV1=(buy?p1-p2:p2-p1)/atr;
            }
            for(int j=0;j<5;j++)
            {
                int ix=i-j;
                if(ix<1)break;
                double c0=_m1Bars.ClosePrices[ix],c1=_m1Bars.ClosePrices[ix-1];
                bool aligned=buy?c0>c1:c0<c1;
                if(j<3&&aligned)dir3+=1.0;
                if(aligned)dir5+=1.0;
                double step=Math.Abs(c0-c1);
                if(j<3)abs3+=step;
                abs5+=step;
                avgRange5+=Math.Max(_symbol.PipSize,_m1Bars.HighPrices[ix]-_m1Bars.LowPrices[ix]);
            }
            int n3=Math.Min(3,Math.Max(0,i)),n5=Math.Min(5,Math.Max(0,i));
            double pathEff3=i>=3?Math.Abs(close-_m1Bars.ClosePrices[i-3])/Math.Max(_symbol.PipSize,abs3):0.0;
            double pathEff5=i>=5?Math.Abs(close-_m1Bars.ClosePrices[i-5])/Math.Max(_symbol.PipSize,abs5):0.0;
            double rangeCompression=n5>0?range/Math.Max(_symbol.PipSize,avgRange5/n5):1.0;
            double sincePrz=o.PrzTouchUtc.HasValue?Math.Max(0.0,(utc-o.PrzTouchUtc.Value.ToUniversalTime()).TotalMinutes):0.0;
            double sinceProof=o.ProofUtc.HasValue?Math.Max(0.0,(utc-o.ProofUtc.Value.ToUniversalTime()).TotalMinutes):0.0;

            // Actual route geometry block. Previous schemas could describe the
            // harmonic path but could not distinguish the fresh basket's real risk
            // geometry. Every quantity is known at the completed decision bar.
            double originalRisk=Math.Max(o.RiskDistance,_symbol.PipSize);
            double routeStop=buy?entry-risk:entry+risk;
            double entryShiftR=(buy?entry-o.Entry:o.Entry-entry)/originalRisk;
            double stopTighteningR=(buy?routeStop-o.Stop:o.Stop-routeStop)/originalRisk;
            double targetGapR=Math.Abs(o.Target-target)/originalRisk;
            double riskAtr=risk/atr;
            double targetAtr=Math.Abs(target-entry)/atr;
            double costR=ModeledCostPips()/Math.Max(1e-9,PriceToPips(risk));
            double riskVsOriginal=risk/originalRisk;
            double runwayUse=Math.Abs(target-entry)/Math.Max(_symbol.PipSize,Math.Abs(o.Target-entry));

            // V74-R7 causal reaction-state telemetry generation 2. These sixteen coordinates
            // are frozen on the completed decision bar for every lane. They measure
            // morphology, persistence, expansion and PRZ interaction without using
            // any post-entry MFE/MAE, target/stop result or future bar.
            double priorRangeSum=0.0,priorBodySum=0.0;
            int priorN=0;
            for(int j=Math.Max(1,i-5);j<i;j++)
            {
                priorRangeSum+=Math.Max(_symbol.PipSize,_m1Bars.HighPrices[j]-_m1Bars.LowPrices[j]);
                priorBodySum+=Math.Abs(_m1Bars.ClosePrices[j]-_m1Bars.OpenPrices[j]);
                priorN++;
            }
            double priorRangeMean=priorN>0?priorRangeSum/priorN:atr;
            double priorBodyMean=priorN>0?priorBodySum/priorN:Math.Max(_symbol.PipSize,body);
            double signedPath=0.0,absPath=0.0,sqPath=0.0,alignedSteps=0.0,adverseSteps=0.0;
            double localFavR=0.0,localAdvR=0.0,przTouches=0.0,przReclaims=0.0;
            int recentN=0;
            int recentStart=Math.Max(1,i-7);
            for(int j=recentStart;j<=i;j++)
            {
                double c0=_m1Bars.ClosePrices[j],c1=_m1Bars.ClosePrices[j-1];
                double hi=_m1Bars.HighPrices[j],lo=_m1Bars.LowPrices[j];
                double step=(buy?c0-c1:c1-c0)/atr;
                signedPath+=step;absPath+=Math.Abs(step);sqPath+=step*step;
                if(step>0)alignedSteps++;else if(step<0)adverseSteps++;
                localFavR=Math.Max(localFavR,(buy?hi-entry:entry-lo)/Math.Max(risk,_symbol.PipSize));
                localAdvR=Math.Max(localAdvR,(buy?entry-lo:hi-entry)/Math.Max(risk,_symbol.PipSize));
                if(o.Signal!=null)
                {
                    if(hi+_symbol.PipSize>=o.Signal.PrzLow&&lo-_symbol.PipSize<=o.Signal.PrzHigh)przTouches++;
                    if(buy?c0>=o.Signal.PrzHigh:c0<=o.Signal.PrzLow)przReclaims++;
                }
                recentN++;
            }
            double signedEffR7=signedPath/Math.Max(1e-9,absPath);
            double stepVolR7=Math.Sqrt(Math.Max(0.0,sqPath/Math.Max(1,recentN)));
            double prevMom3=0.0;
            if(i>=4)
            {
                double p0=_m1Bars.ClosePrices[i-1],p3=_m1Bars.ClosePrices[i-4];
                prevMom3=(buy?p0-p3:p3-p0)/atr;
            }
            double momAccel3=mom3-prevMom3;
            double przMid=o.Signal==null?close:(o.Signal.PrzLow+o.Signal.PrzHigh)*.5;
            double przSigned=(buy?close-przMid:przMid-close)/atr;
            double przReclaimMargin=o.Signal==null?0.0:(buy?close-o.Signal.PrzHigh:o.Signal.PrzLow-close)/atr;

            return new[]
            {
                VClamp(milestoneR),VClamp(bars/120.0),VClamp((closeR+1.0)/4.0),
                VClamp(mfeR/3.0),VClamp(maeR/2.0),VClamp((body/atr)/2.0),
                VClamp((favWick/body)/3.0),VClamp((adverseWick/body)/3.0),
                VClamp(Math.Max(0.0,mfeR-closeR)/2.0),VClamp(remainingR/4.0),
                (buy?close>open:close<open)?1.0:0.0,rr==null?0.0:VClamp(rr.Efficiency),
                VClamp((mom3+3.0)/6.0),VClamp((mom5+4.0)/8.0),VClamp((range/atr)/3.0),VClamp(alignedClose),
                rr==null?0.0:VClamp(rr.TrendStrength),rr==null?0.0:VClamp(rr.AdxH1/60.0),
                rr==null?0.0:VClamp(rr.AdxH4/60.0),rr==null?0.0:VClamp(rr.AtrPercentile),
                rr==null?0.0:VClamp(rr.AtrRatio/3.0),rr!=null&&rr.Transition?1.0:0.0,
                VClamp((Math.Sin(2.0*Math.PI*phase)+1.0)*0.5),
                VClamp((Math.Cos(2.0*Math.PI*phase)+1.0)*0.5),

                VClamp(o.ProofBodyAtr/3.0),
                VClamp(o.ProofRejectionRatio/4.0),
                VClamp(o.ProofSweepDepthAtr/3.0),
                VClamp(o.ProofReclaimAtr/3.0),
                VClamp(o.ProofBosAtr/3.0),
                VClamp(o.ProofRetestAtr/3.0),
                VClamp((v1+3.0)/6.0),
                VClamp(((v1-prevV1)+3.0)/6.0),
                VClamp(n3>0?dir3/n3:0.0),
                VClamp(n5>0?dir5/n5:0.0),
                VClamp(pathEff3),
                VClamp(pathEff5),
                VClamp(rangeCompression/2.0),
                VClamp(sincePrz/180.0),
                VClamp(sinceProof/120.0),
                o.HasAbcdConfluence?1.0:0.0,
                o.StandaloneAbcd?1.0:0.0,
                VClamp(Math.Max(0.0,mfeR-maeR+1.0)/4.0),

                // V74 causal reaction->decision path block. All values are computed
                // from bars at or before i. This repairs the information gap where
                // EARLY entry-state previously passed mfeR=maeR=0 and therefore lost
                // the persistence/giveback structure between reaction and capital entry.
                VClamp(Math.Max(0.0,mfeR)/3.0),
                VClamp(Math.Max(0.0,maeR)/2.0),
                VClamp(Math.Max(0.0,mfeR-closeR)/2.0),
                VClamp((closeR+1.0)/4.0),
                VClamp(mfeR>1e-9?Math.Max(0.0,Math.Min(1.5,closeR/mfeR))/1.5:0.0),
                VClamp(Math.Max(0.0,mfeR-maeR+1.0)/4.0),
                VClamp((mom3+3.0)/6.0),
                VClamp((mom5+4.0)/8.0),
                VClamp(pathEff3),
                VClamp(pathEff5),
                VClamp(n3>0?dir3/n3:0.0),
                VClamp(n5>0?dir5/n5:0.0),
                VClamp(sincePrz/180.0),
                VClamp(sinceProof/120.0),

                VClamp(riskVsOriginal/2.0),
                VClamp(riskAtr/4.0),
                VClamp((entryShiftR+1.0)/4.0),
                VClamp((stopTighteningR+1.0)/4.0),
                VClamp(targetGapR/4.0),
                VClamp(targetAtr/8.0),
                VClamp(costR*4.0),
                VClamp(runwayUse),

                // R7 generic causal reaction-state block (indices 64..79).
                VClamp(body/range),
                VClamp(favWick/range),
                VClamp(adverseWick/range),
                VClamp((signedEffR7+1.0)*0.5),
                VClamp(recentN>0?alignedSteps/recentN:0.0),
                VClamp(recentN>0?adverseSteps/recentN:0.0),
                VClamp(stepVolR7/2.0),
                VClamp((range/Math.Max(_symbol.PipSize,priorRangeMean))/3.0),
                VClamp((body/Math.Max(_symbol.PipSize,priorBodyMean))/3.0),
                VClamp((Math.Tanh(momAccel3)+1.0)*0.5),
                VClamp((Math.Tanh(przSigned)+1.0)*0.5),
                VClamp((Math.Tanh(przReclaimMargin)+1.0)*0.5),
                VClamp(recentN>0?przTouches/recentN:0.0),
                VClamp(recentN>0?przReclaims/recentN:0.0),
                VClamp(Math.Max(0.0,localFavR)/3.0),
                VClamp(Math.Max(0.0,localAdvR)/2.0)
            };
        }

        private void V74PropagateProtectionDecision(V72HcogOpportunity o,string key)
        {
            if(o==null||string.IsNullOrWhiteSpace(key)||key=="NONE")return;
            string cid="V71EXP-V74-"+o.Id.Substring(Math.Max(0,o.Id.Length-7));
            V71ExpansionCandidate e;
            if(_v71Expansion.TryGetValue(cid,out e))e.V74ProtectionKey=key;
            foreach(var basket in _baskets.Values.Where(b=>b.IsActive&&b.CandidateId==cid).ToList())
            {
                basket.V74ProtectionKey=key;
                double triggerR,floorR;
                if(V74ProtectionLevels(key,out triggerR,out floorR))
                {
                    basket.V74ProtectionTriggerR=triggerR;
                    basket.V74ProtectionFloorR=floorR;
                }
            }
            Print("[V74-PROTECTION-DECISION] id={0} cid={1} setup={2} key={3}",o.Id,cid,o.SetupKey,key);
        }

        private void V74UpdateProtectionCounterfactuals(V72HcogOpportunity o,int i,bool stop,bool target)
        {
            if(o==null||o.RiskDistance<=0||i<0||i>=_m1Bars.Count)return;
            double high=_m1Bars.HighPrices[i],low=_m1Bars.LowPrices[i];
            bool buy=o.Direction==TradeDirection.Buy;
            double fav=buy?(high-o.Entry)/o.RiskDistance:(o.Entry-low)/o.RiskDistance;
            for(int k=0;k<V74ProtectionTriggerR.Length;k++)
            {
                if(o.V74ProtectionTriggerBar[k]<0&&!stop&&fav+1e-12>=V74ProtectionTriggerR[k])
                {
                    o.V74ProtectionTriggerBar[k]=o.BarsActive;
                    double[] mf=V74MilestoneFeatures(o,i,V74ProtectionTriggerR[k]);
                    o.V74MilestoneFeatureCsv[k]=string.Join(",",mf
                        .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                    if(EnableV74EmbeddedPolicy&&o.V74LiveProtectionKey=="NONE")
                    {
                        bool handled=false,protect=false;double delta=0,lcb=-999;
                        V74EmbeddedProtect(o,k,mf,ref handled,ref protect,ref delta,ref lcb);
                        if(handled)
                        {
                            Print("[V74-EMBEDDED-PROTECT-SCORE] id={0} setupHash={1} key={2} delta={3:F9} lcb={4:F9} protect={5}",
                                o.Id,V74SetupHash(o.SetupKey),V74ProtectionKey[k],delta,lcb,protect);
                            if(protect)
                            {
                                o.V74LiveProtectionKey=V74ProtectionKey[k];
                                V74PropagateProtectionDecision(o,o.V74LiveProtectionKey);
                            }
                        }
                    }
                }
                if(o.V74ProtectionTriggerBar[k]<0||!double.IsNaN(o.V74ProtectionOutcomeR[k]))continue;
                if(o.BarsActive<=o.V74ProtectionTriggerBar[k])continue; // completed-bar activation: never same-bar protect
                double floor=o.Direction==TradeDirection.Buy
                    ?o.Entry+o.RiskDistance*V74ProtectionFloorR[k]
                    :o.Entry-o.RiskDistance*V74ProtectionFloorR[k];
                bool floorHit=buy?low<=floor:high>=floor;
                // Conservative OHLC ambiguity: if floor and target are both touched after activation, protection fires first.
                if(floorHit){o.V74ProtectionOutcomeR[k]=V74ProtectionFloorR[k];continue;}
                if(target){o.V74ProtectionOutcomeR[k]=o.NetRr;continue;}
                if(stop){o.V74ProtectionOutcomeR[k]=-1.0;continue;}
            }
        }


        private void V74UpdateReactionConfirmedReentry(V72HcogOpportunity o,int i,bool nativeStop,bool nativeTarget)
        {
            if(o==null||o.RiskDistance<=0||i<0||i>=_m1Bars.Count)return;
            double open=_m1Bars.OpenPrices[i],close=_m1Bars.ClosePrices[i],high=_m1Bars.HighPrices[i],low=_m1Bars.LowPrices[i];
            bool buy=o.Direction==TradeDirection.Buy;
            bool directional=buy?close>open:close<open;
            double fav=buy?(high-o.Entry)/o.RiskDistance:(o.Entry-low)/o.RiskDistance;
            for(int k=0;k<V74RcrKey.Length;k++)
            {
                if(o.V74RcrReactionBar[k]<0&&!nativeStop&&fav+1e-12>=V74RcrReactionR[k])
                {
                    o.V74RcrReactionBar[k]=o.BarsActive;
                    // RCR reaction is summarized once at finalization to preserve cTrader log budget.
                }
                if(double.IsFinite(o.V74RcrOutcomeR[k]))continue;
                if(!o.V74RcrActive[k])
                {
                    if(o.V74RcrReactionBar[k]<0||o.BarsActive<=o.V74RcrReactionBar[k]||nativeStop||nativeTarget)continue;
                    double retrace=buy?o.Entry+o.RiskDistance*V74RcrRetraceR[k]:o.Entry-o.RiskDistance*V74RcrRetraceR[k];
                    bool touched=buy?low<=retrace:high>=retrace;
                    bool side=buy?close>retrace:close<retrace;
                    if(!(touched&&side&&directional))continue;
                    double buffer=Math.Max(PipsToPrice(ModeledCostPips()),_symbol.PipSize);
                    double entry=close;
                    double localStop=buy?low-buffer:high+buffer;
                    double stop=buy?Math.Max(o.Stop,localStop):Math.Min(o.Stop,localStop);
                    double risk=Math.Abs(entry-stop);
                    if(PriceToPips(risk)<MinStopLossPips||!GeometryValid(o.Direction,entry,stop,o.Target))continue;
                    double rr=(PriceToPips(Math.Abs(o.Target-entry))-ModeledCostPips())/Math.Max(1e-9,PriceToPips(risk));
                    if(rr+1e-9<MinimumNetRR)continue;
                    o.V74RcrActive[k]=true;o.V74RcrEntry[k]=entry;o.V74RcrStop[k]=stop;o.V74RcrTarget[k]=o.Target;
                    o.V74RcrRisk[k]=risk;o.V74RcrNetRr[k]=rr;o.V74RcrBars[k]=0;
                    continue; // completed-bar entry: no same-bar outcome; summarized at finalization
                }
                o.V74RcrBars[k]++;
                bool stopHit=buy?low<=o.V74RcrStop[k]:high>=o.V74RcrStop[k];
                bool targetHit=buy?high>=o.V74RcrTarget[k]:low<=o.V74RcrTarget[k];
                if(stopHit){o.V74RcrOutcomeR[k]=-1.0;o.V74RcrActive[k]=false;continue;} // conservative if both
                if(targetHit){o.V74RcrOutcomeR[k]=o.V74RcrNetRr[k];o.V74RcrActive[k]=false;continue;}
            }
        }

        private void V74UpdateHybridSurvivalFrontiers(V72HcogOpportunity o,int i,bool nativeStop,bool nativeTarget)
        {
            if(o==null||o.RiskDistance<=0||i<0||i>=_m1Bars.Count)return;
            double high=_m1Bars.HighPrices[i],low=_m1Bars.LowPrices[i],close=_m1Bars.ClosePrices[i];
            bool buy=o.Direction==TradeDirection.Buy;
            double closeR=(buy?close-o.Entry:o.Entry-close)/o.RiskDistance;
            for(int p=0;p<V74HybridKey.Length;p++)
            {
                if(double.IsFinite(o.V74HybridOutcomeR[p]))continue;
                // Native stop/target has priority on the bar it occurs. This avoids assuming
                // an intrabar ordering that completed-bar logic cannot observe.
                if(nativeStop){o.V74HybridOutcomeR[p]=-1.0;continue;}
                if(nativeTarget){o.V74HybridOutcomeR[p]=o.NetRr;continue;}

                int stage=-1;
                for(int k=0;k<V74ProtectionTriggerBarLength(o);k++)
                    if(o.V74ProtectionTriggerBar[k]>=0&&o.BarsActive>o.V74ProtectionTriggerBar[k])stage=k;

                if(stage<0)
                {
                    // Early adverse cut is evaluated only at a completed M1 close and only
                    // before a positive-reaction milestone has armed. It can never widen risk.
                    if(closeR<=V74HybridAdverseCutR[p])
                        o.V74HybridOutcomeR[p]=Math.Max(-1.0,closeR);
                    continue;
                }

                double floor=buy
                    ?o.Entry+o.RiskDistance*V74ProtectionFloorR[stage]
                    :o.Entry-o.RiskDistance*V74ProtectionFloorR[stage];
                bool floorHit=buy?low<=floor:high>=floor;
                // Conservative ambiguity: if a floor and a later favorable excursion share
                // one bar, the already-armed protective floor is assumed to fire first.
                if(floorHit)o.V74HybridOutcomeR[p]=V74ProtectionFloorR[stage];
            }
        }

        private double[] V74DecisionPathR7(V72HcogOpportunity o,int i,int causalStartBar,double decisionEntry,double decisionRisk,bool invertDirection=false)
        {
            V74R15EmitTrajectory(o,i);
            // R7 common 32-D causal trajectory signature. Frozen at the completed
            // decision bar for EVERY source. No post-entry bar, outcome, MFE/MAE,
            // Validation/Fresh label or future trigger is referenced.
            if(o==null||i<1||i>=_m1Bars.Count)return new double[32];
            bool buy=invertDirection?o.Direction==TradeDirection.Sell:o.Direction==TradeDirection.Buy;
            double risk=Math.Max(_symbol.PipSize,decisionRisk);
            double atr=Math.Max(_symbol.PipSize,Atr(_m1Bars,14,i));
            int age=Math.Max(0,o.BarsActive-Math.Max(0,causalStartBar));
            int n=Math.Max(2,Math.Min(32,age+1));
            int start=Math.Max(1,i-n+1);
            double signed=0,absPath=0,sq=0,pos=0,neg=0,turns=0,acc=0,jerk=0;
            double maxFav=double.NegativeInfinity,maxAdv=double.NegativeInfinity;
            double closeLoc=0,rangeAtr=0,bodyFrac=0,alignedWick=0,opposedWick=0,przOcc=0;
            double prevStep=0,prevAcc=0,firstClose=_m1Bars.ClosePrices[start-1];
            for(int j=start;j<=i;j++)
            {
                double op=_m1Bars.OpenPrices[j],cl=_m1Bars.ClosePrices[j],hi=_m1Bars.HighPrices[j],lo=_m1Bars.LowPrices[j],pc=_m1Bars.ClosePrices[j-1];
                double step=(buy?cl-pc:pc-cl)/risk;signed+=step;absPath+=Math.Abs(step);sq+=step*step;
                if(step>0)pos++;else if(step<0)neg++;
                if(j>start&&step*prevStep<0)turns++;
                if(j>start){double a=step-prevStep;acc+=Math.Abs(a);if(j>start+1)jerk+=Math.Abs(a-prevAcc);prevAcc=a;}
                prevStep=step;
                double range=Math.Max(_symbol.PipSize,hi-lo),body=Math.Abs(cl-op);
                closeLoc+=buy?(cl-lo)/range:(hi-cl)/range;rangeAtr+=range/atr;bodyFrac+=body/range;
                double upper=hi-Math.Max(op,cl),lower=Math.Min(op,cl)-lo;
                alignedWick+=buy?lower/range:upper/range;opposedWick+=buy?upper/range:lower/range;
                maxFav=Math.Max(maxFav,(buy?hi-decisionEntry:decisionEntry-lo)/risk);
                maxAdv=Math.Max(maxAdv,(buy?decisionEntry-lo:hi-decisionEntry)/risk);
                if(hi+_symbol.PipSize>=o.Signal.PrzLow&&lo-_symbol.PipSize<=o.Signal.PrzHigh)przOcc++;
            }
            double nn=Math.Max(1,i-start+1),eff=Math.Abs(signed)/Math.Max(1e-9,absPath);
            double last=_m1Bars.ClosePrices[i],d1=(buy?last-_m1Bars.ClosePrices[Math.Max(0,i-1)]:_m1Bars.ClosePrices[Math.Max(0,i-1)]-last)/risk;
            double d3=(buy?last-_m1Bars.ClosePrices[Math.Max(0,i-3)]:_m1Bars.ClosePrices[Math.Max(0,i-3)]-last)/risk;
            double d8=(buy?last-_m1Bars.ClosePrices[Math.Max(0,i-8)]:_m1Bars.ClosePrices[Math.Max(0,i-8)]-last)/risk;
            double przMid=(o.Signal.PrzLow+o.Signal.PrzHigh)*.5,przHalf=Math.Max(_symbol.PipSize,Math.Abs(o.Signal.PrzHigh-o.Signal.PrzLow)*.5);
            double przSigned=(buy?last-przMid:przMid-last)/risk;
            double originalSigned=(buy?last-o.Entry:o.Entry-last)/Math.Max(_symbol.PipSize,o.RiskDistance);
            double decisionVsOriginal=(buy?decisionEntry-o.Entry:o.Entry-decisionEntry)/Math.Max(_symbol.PipSize,o.RiskDistance);
            double pathFromFirst=(buy?last-firstClose:firstClose-last)/risk;
            double er8=EfficiencyRatio(_m1Bars.ClosePrices,i,Math.Min(8,Math.Max(1,i)));
            return new[]{
                signed,absPath,eff,Math.Sqrt(Math.Max(0,sq)),pos/nn,neg/nn,turns/nn,
                maxFav,maxAdv,maxFav-maxAdv,closeLoc/nn,rangeAtr/nn,bodyFrac/nn,
                alignedWick/nn,opposedWick/nn,przOcc/nn,d1,d3,d8,acc/nn,jerk/nn,
                przSigned,Math.Abs(last-przMid)/przHalf,originalSigned,decisionVsOriginal,
                pathFromFirst,er8,Math.Min(1.0,age/60.0),Math.Min(1.0,n/32.0),
                VClamp((signed+2.0)/4.0),VClamp((maxFav+1.0)/4.0),VClamp((1.0-maxAdv)/2.0)
            };
        }

        private double[] V74SurvivalPathV2(V72HcogOpportunity o,int i,int reactionBar,int pullbackBar,
            double fibPrice,double impulseExtreme,double pullbackExtreme)
        {
            V74R15EmitTrajectory(o,i);
            // V74-R7 Path-V4: multiscale causal path signature frozen at the completed
            // fresh-entry decision bar. No post-entry price, MFE/MAE, TP/SL or
            // outcome is referenced. The first 32 coordinates preserve Path-V3;
            // the final 16 explicitly encode rejection/reclaim velocity, expansion,
            // persistence and pullback asymmetry around the Fibonacci boundary.
            int n=Math.Max(1,Math.Min(60,o.BarsActive-reactionBar+1));
            int start=Math.Max(1,i-n+1);
            bool buy=o.Direction==TradeDirection.Buy;
            double atr=Math.Max(_symbol.PipSize,Atr(_m1Bars,14,i));
            double risk=Math.Max(_symbol.PipSize,o.RiskDistance);
            double signedNet=0,absVar=0,sqVar=0,pos=0,neg=0,turns=0;
            double maxFav=double.NegativeInfinity,maxAdv=double.NegativeInfinity;
            double prevStep=0,curv=0,przOcc=0,reclaimOcc=0,closeLocSum=0,rangeSum=0;
            for(int j=start;j<=i;j++)
            {
                double op=_m1Bars.OpenPrices[j],cl=_m1Bars.ClosePrices[j],hi=_m1Bars.HighPrices[j],lo=_m1Bars.LowPrices[j];
                double pc=_m1Bars.ClosePrices[j-1];
                double step=(buy?cl-pc:pc-cl)/risk;
                signedNet+=step;absVar+=Math.Abs(step);sqVar+=step*step;
                if(step>0)pos++;else if(step<0)neg++;
                if(j>start&&step*prevStep<0)turns++;
                if(j>start)curv+=Math.Abs(step-prevStep);
                prevStep=step;
                double fav=(buy?hi-o.Entry:o.Entry-lo)/risk;
                double adv=(buy?o.Entry-lo:hi-o.Entry)/risk;
                maxFav=Math.Max(maxFav,fav);maxAdv=Math.Max(maxAdv,adv);
                double range=Math.Max(_symbol.PipSize,hi-lo);
                closeLocSum+=buy?(cl-lo)/range:(hi-cl)/range;
                rangeSum+=range/atr;
                bool touchesPrz=hi+_symbol.PipSize>=o.Signal.PrzLow&&lo-_symbol.PipSize<=o.Signal.PrzHigh;
                if(touchesPrz)przOcc++;
                if(buy?cl>=fibPrice:cl<=fibPrice)reclaimOcc++;
            }
            double nn=Math.Max(1,i-start+1);
            double eff=Math.Abs(signedNet)/Math.Max(1e-9,absVar);
            double rv=Math.Sqrt(Math.Max(0,sqVar));
            double imbalance=(pos-neg)/nn;
            double duration=Math.Max(0,o.BarsActive-reactionBar);
            double pullAge=pullbackBar>=0?Math.Max(0,o.BarsActive-pullbackBar):duration;
            double impulse=Math.Max(_symbol.PipSize,Math.Abs(impulseExtreme-o.Entry));
            double pbDepth=buy?(impulseExtreme-pullbackExtreme)/impulse:(pullbackExtreme-impulseExtreme)/impulse;

            // Local eight-bar path signature.  These coordinates approximate the
            // first/second discrete derivatives and a Haar-like multiscale component
            // of the approach/reclaim trajectory around the Fibonacci boundary.
            int localStart=Math.Max(1,i-7);
            int ln=Math.Max(1,i-localStart+1);
            double lSigned=0,lAbs=0,lSq=0,lPos=0,lNeg=0,lTurns=0,lAcc=0,lJerk=0;
            double lCloseLoc=0,lRange=0,fdSum=0,fdSq=0,fdFirst=0,fdLast=0,fdAcc=0;
            double reclaimed=0,crossings=0,prevLStep=0,prevAcc=0,prevFd=0,prevPrevFd=0;
            double earlyWave=0,lateWave=0;
            bool havePrevFd=false,havePrevPrevFd=false;
            for(int j=localStart;j<=i;j++)
            {
                double op=_m1Bars.OpenPrices[j],cl=_m1Bars.ClosePrices[j],hi=_m1Bars.HighPrices[j],lo=_m1Bars.LowPrices[j];
                double pc=_m1Bars.ClosePrices[j-1];
                double step=(buy?cl-pc:pc-cl)/risk;
                lSigned+=step;lAbs+=Math.Abs(step);lSq+=step*step;
                if(step>0)lPos++;else if(step<0)lNeg++;
                if(j>localStart&&step*prevLStep<0)lTurns++;
                if(j>localStart)
                {
                    double acc=step-prevLStep;
                    lAcc+=Math.Abs(acc);
                    if(j>localStart+1)lJerk+=Math.Abs(acc-prevAcc);
                    prevAcc=acc;
                }
                prevLStep=step;

                double range=Math.Max(_symbol.PipSize,hi-lo);
                lCloseLoc+=buy?(cl-lo)/range:(hi-cl)/range;
                lRange+=range/atr;

                double fd=(buy?cl-fibPrice:fibPrice-cl)/impulse;
                if(j==localStart)fdFirst=fd;
                fdLast=fd;fdSum+=fd;fdSq+=fd*fd;
                if(fd>=0)reclaimed++;
                if(havePrevFd&&fd*prevFd<0)crossings++;
                if(havePrevPrevFd)fdAcc+=Math.Abs(fd-2.0*prevFd+prevPrevFd);
                prevPrevFd=prevFd;havePrevPrevFd=havePrevFd;
                prevFd=fd;havePrevFd=true;

                int rel=j-localStart;
                if(rel<Math.Max(0,ln-4))earlyWave+=step;
                if(rel>=Math.Max(0,ln-4))lateWave+=step;
            }
            double lEff=Math.Abs(lSigned)/Math.Max(1e-9,lAbs);
            double lRv=Math.Sqrt(Math.Max(0,lSq));
            double lImbalance=(lPos-lNeg)/ln;
            double fdMean=fdSum/ln;
            double fdVar=Math.Max(0,fdSq/ln-fdMean*fdMean);
            double fdStd=Math.Sqrt(fdVar);
            double fdSlope=(fdLast-fdFirst)/Math.Max(1.0,ln-1.0);
            double fdAccel=fdAcc/Math.Max(1.0,ln-2.0);
            double wave=lateWave-earlyWave;

            // R7 Fibonacci-boundary morphology at the causal entry decision.
            int pullIdx=Math.Max(1,Math.Min(i,i-Math.Max(0,o.BarsActive-pullbackBar)));
            double pOpen=_m1Bars.OpenPrices[pullIdx],pClose=_m1Bars.ClosePrices[pullIdx];
            double pHigh=_m1Bars.HighPrices[pullIdx],pLow=_m1Bars.LowPrices[pullIdx];
            double pRange=Math.Max(_symbol.PipSize,pHigh-pLow),pBody=Math.Abs(pClose-pOpen);
            double pAdverseWick=buy?Math.Max(0.0,Math.Min(pOpen,pClose)-pLow):Math.Max(0.0,pHigh-Math.Max(pOpen,pClose));
            double eOpen=_m1Bars.OpenPrices[i],eClose=_m1Bars.ClosePrices[i];
            double eHigh=_m1Bars.HighPrices[i],eLow=_m1Bars.LowPrices[i];
            double eRange=Math.Max(_symbol.PipSize,eHigh-eLow),eBody=Math.Abs(eClose-eOpen);
            double eFavWick=buy?Math.Max(0.0,eHigh-Math.Max(eOpen,eClose)):Math.Max(0.0,Math.Min(eOpen,eClose)-eLow);
            double fibMargin=(buy?eClose-fibPrice:fibPrice-eClose)/impulse;
            double fibPenetration=(buy?fibPrice-pullbackExtreme:pullbackExtreme-fibPrice)/impulse;
            int reactionToPull=Math.Max(1,pullbackBar-reactionBar);
            int pullToEntry=Math.Max(1,o.BarsActive-pullbackBar);
            double reclaim3=0.0,touchN=0.0;
            int reclaimN=0;
            for(int j=Math.Max(1,i-2);j<=i;j++)
            {
                double c0=_m1Bars.ClosePrices[j];
                if(buy?c0>=fibPrice:c0<=fibPrice)reclaim3++;
                reclaimN++;
            }
            int touchStart=Math.Max(1,pullIdx);
            int touchCount=0;
            for(int j=touchStart;j<=i;j++)
            {
                if(_m1Bars.HighPrices[j]+_symbol.PipSize>=fibPrice&&_m1Bars.LowPrices[j]-_symbol.PipSize<=fibPrice)touchN++;
                touchCount++;
            }
            double priorR=0.0,priorB=0.0;int priorCount=0;
            for(int j=Math.Max(1,i-5);j<i;j++)
            {
                priorR+=Math.Max(_symbol.PipSize,_m1Bars.HighPrices[j]-_m1Bars.LowPrices[j]);
                priorB+=Math.Abs(_m1Bars.ClosePrices[j]-_m1Bars.OpenPrices[j]);
                priorCount++;
            }
            double priorRMean=priorCount>0?priorR/priorCount:atr;
            double priorBMean=priorCount>0?priorB/priorCount:Math.Max(_symbol.PipSize,eBody);
            double pullVelocity=pbDepth/reactionToPull;
            double recoveryVelocity=Math.Max(-1.0,Math.Min(2.0,fibMargin))/pullToEntry;
            double impulseVelocity=(impulse/risk)/reactionToPull;
            double pathAsymmetry=recoveryVelocity-pullVelocity;

            return new[]{
                // V2 invariant block.
                VClamp((signedNet+3.0)/6.0),VClamp(absVar/6.0),VClamp(rv/3.0),VClamp(eff),
                VClamp((imbalance+1.0)/2.0),VClamp(turns/Math.Max(1.0,nn-1.0)),VClamp(curv/6.0),
                VClamp((maxFav+1.0)/4.0),VClamp(maxAdv/3.0),VClamp(przOcc/nn),VClamp(reclaimOcc/nn),
                VClamp(closeLocSum/nn),VClamp(rangeSum/nn/3.0),VClamp(duration/60.0),VClamp(pullAge/30.0),
                VClamp(pbDepth/1.5),

                // V3 local/multiscale block.
                VClamp((lSigned+2.0)/4.0),VClamp(lRv/2.0),VClamp(lEff),VClamp((lImbalance+1.0)/2.0),
                VClamp(lTurns/Math.Max(1.0,ln-1.0)),VClamp(lAcc/Math.Max(1.0,ln-1.0)/2.0),
                VClamp(lJerk/Math.Max(1.0,ln-2.0)/2.0),VClamp(lCloseLoc/ln),
                VClamp(lRange/ln/3.0),VClamp((fdMean+1.0)/2.0),VClamp(fdStd),
                VClamp((fdSlope+.50)/1.0),VClamp(fdAccel),VClamp(reclaimed/ln),
                VClamp(crossings/Math.Max(1.0,ln-1.0)),VClamp((wave+2.0)/4.0),

                // R7 Path-V4 targeted pullback/reclaim block (indices 32..47).
                VClamp(pBody/pRange),
                VClamp(pAdverseWick/pRange),
                VClamp(eBody/eRange),
                VClamp(eFavWick/eRange),
                VClamp((Math.Tanh(fibMargin*2.0)+1.0)*0.5),
                VClamp(Math.Max(0.0,fibPenetration)/.75),
                VClamp(reclaimN>0?reclaim3/reclaimN:0.0),
                VClamp(touchCount>0?touchN/touchCount:0.0),
                VClamp((eRange/Math.Max(_symbol.PipSize,priorRMean))/3.0),
                VClamp((eBody/Math.Max(_symbol.PipSize,priorBMean))/3.0),
                VClamp(reactionToPull/60.0),
                VClamp(pullToEntry/30.0),
                VClamp(pullVelocity*8.0),
                VClamp(Math.Max(0.0,recoveryVelocity)*8.0),
                VClamp(impulseVelocity*8.0),
                VClamp((Math.Tanh(pathAsymmetry*8.0)+1.0)*0.5)
            };
        }

        private void V74UpdateSurvivalFresh(V72HcogOpportunity o,int i,bool nativeStop,bool nativeTarget)
        {
            if(o==null||o.RiskDistance<=0||i<1||i>=_m1Bars.Count)return;
            double open=_m1Bars.OpenPrices[i],close=_m1Bars.ClosePrices[i],high=_m1Bars.HighPrices[i],low=_m1Bars.LowPrices[i];
            double prevClose=_m1Bars.ClosePrices[i-1];
            bool buy=o.Direction==TradeDirection.Buy;
            bool directional=buy?close>open:close<open;
            bool reaccelerating=buy?close>prevClose:close<prevClose;
            double range=Math.Max(_symbol.PipSize,high-low);
            double atr=Math.Max(_symbol.PipSize,Atr(_m1Bars,14,i));
            double alignedClose=buy?(close-low)/range:(high-close)/range;
            double virtualFav=buy?(high-o.Entry)/o.RiskDistance:(o.Entry-low)/o.RiskDistance;

            for(int k=0;k<V74SurvivalFreshKey.Length;k++)
            {
                if(double.IsFinite(o.V74SurvivalFreshOutcomeR[k]))continue;

                if(o.V74SurvivalFreshActive[k])
                {
                    o.V74SurvivalFreshBars[k]++;
                    bool stopHit=buy?low<=o.V74SurvivalFreshStop[k]:high>=o.V74SurvivalFreshStop[k];
                    bool targetHit=buy?high>=o.V74SurvivalFreshTarget[k]:low<=o.V74SurvivalFreshTarget[k];
                    if(stopHit){o.V74SurvivalFreshOutcomeR[k]=-1.0;o.V74SurvivalFreshActive[k]=false;continue;}
                    if(targetHit){o.V74SurvivalFreshOutcomeR[k]=o.V74SurvivalFreshNetRr[k];o.V74SurvivalFreshActive[k]=false;continue;}
                    continue;
                }

                if(nativeStop||nativeTarget)
                {
                    o.V74SurvivalFreshPending[k]=false;
                    continue;
                }

                double reactionR=V74SurvivalFreshReactionR[k];
                if(o.V74SurvivalFreshReactionBar[k]<0)
                {
                    if(virtualFav+1e-12>=reactionR)
                    {
                        o.V74SurvivalFreshReactionBar[k]=o.BarsActive;
                        o.V74SurvivalFreshImpulseExtreme[k]=buy?high:low;
                        o.V74SurvivalFreshPullbackBar[k]=-1;
                        o.V74SurvivalFreshTriggerBar[k]=-1;
                        o.V74SurvivalFreshProofBar[k]=-1;
                        o.V74SurvivalFreshProofRetestBar[k]=-1;
                        o.V74SurvivalFreshProofHigh[k]=0.0;
                        o.V74SurvivalFreshProofLow[k]=0.0;
                        o.V74SurvivalFreshProofRetestExtreme[k]=0.0;
                        o.V74SurvivalFreshPending[k]=false;
                    }
                    continue; // displacement bar is observation only
                }
                if(o.BarsActive<=o.V74SurvivalFreshReactionBar[k])continue;

                // The impulse extreme may extend only before the first retracement touch.
                // Once touched it is frozen, preventing a moving Fibonacci anchor from
                // using information from the eventual entry bar.
                if(!o.V74SurvivalFreshPending[k])
                    o.V74SurvivalFreshImpulseExtreme[k]=buy?
                        Math.Max(o.V74SurvivalFreshImpulseExtreme[k],high):
                        Math.Min(o.V74SurvivalFreshImpulseExtreme[k],low);

                double impulseExtreme=o.V74SurvivalFreshImpulseExtreme[k];
                double impulse=Math.Abs(impulseExtreme-o.Entry);
                if(impulse<_symbol.PipSize)continue;
                double fib=V74SurvivalFreshFibRetrace[k];
                double fibPrice=buy?impulseExtreme-fib*impulse:impulseExtreme+fib*impulse;

                if(!o.V74SurvivalFreshPending[k])
                {
                    bool touched=buy?low<=fibPrice:high>=fibPrice;
                    if(!touched)continue;
                    o.V74SurvivalFreshPending[k]=true;
                    o.V74SurvivalFreshPullbackBar[k]=o.BarsActive;
                    o.V74SurvivalFreshPullbackExtreme[k]=buy?low:high;
                }
                else
                    o.V74SurvivalFreshPullbackExtreme[k]=buy?
                        Math.Min(o.V74SurvivalFreshPullbackExtreme[k],low):
                        Math.Max(o.V74SurvivalFreshPullbackExtreme[k],high);

                // R9 completed-bar proof-of-reversal semantics.
                //
                // Stage A (all routes): the first quality Fibonacci reclaim is
                // observation only.  No capital may enter on the noisy rejection bar.
                // Stage B (all routes): the immediately following completed M1 bar
                // must still hold the Fib level and close through the reclaim bar's
                // favourable extreme (BOS).  Legacy base routes enter only here.
                // Stage C (C1 routes): BOS is still observation only.  Within six
                // completed M1 bars price must retest the frozen breakout boundary,
                // close on the favourable side, then a later completed bar must
                // rebreak the BOS extreme with directional reacceleration.  This
                // turns C1 into a genuine reclaim->BOS->retest->rebreak proof state.
                //
                // Every branch is online/causal.  No later bar is read before it
                // closes; no MFE/MAE/outcome, Validation or Fresh label is consulted.
                bool reclaimed=buy?close>=fibPrice:close<=fibPrice;
                bool quality=directional&&reaccelerating&&alignedClose+1e-12>=.55;
                bool confirm=V74SurvivalFreshRequiresConfirmation(V74SurvivalFreshKey[k]);

                if(o.V74SurvivalFreshTriggerBar[k]<0)
                {
                    if(!(reclaimed&&quality))continue;
                    o.V74SurvivalFreshTriggerBar[k]=o.BarsActive;
                    o.V74SurvivalFreshReclaimHigh[k]=high;
                    o.V74SurvivalFreshReclaimLow[k]=low;
                    o.V74SurvivalFreshProofBar[k]=-1;
                    o.V74SurvivalFreshProofRetestBar[k]=-1;
                    continue; // first reclaim is observation only for every R9 route
                }

                if(o.V74SurvivalFreshProofBar[k]<0)
                {
                    // The BOS proof must be the independent next completed bar.
                    if(o.BarsActive!=o.V74SurvivalFreshTriggerBar[k]+1)
                    {
                        o.V74SurvivalFreshTriggerBar[k]=-1;
                        continue;
                    }
                    if(!reclaimed)
                    {
                        o.V74SurvivalFreshTriggerBar[k]=-1;
                        continue;
                    }
                    bool bos=buy?close>o.V74SurvivalFreshReclaimHigh[k]
                                :close<o.V74SurvivalFreshReclaimLow[k];
                    if(!(bos&&quality))
                    {
                        o.V74SurvivalFreshTriggerBar[k]=-1;
                        continue;
                    }

                    if(!confirm)
                    {
                        // Base R9 route: reclaim -> independent next-bar BOS.
                        o.V74SurvivalFreshProofBar[k]=o.BarsActive;
                    }
                    else
                    {
                        // Strong R9 C1 route: BOS remains observation only.
                        o.V74SurvivalFreshProofBar[k]=o.BarsActive;
                        o.V74SurvivalFreshProofHigh[k]=high;
                        o.V74SurvivalFreshProofLow[k]=low;
                        o.V74SurvivalFreshProofRetestBar[k]=-1;
                        continue;
                    }
                }

                if(confirm)
                {
                    int proofAge=o.BarsActive-o.V74SurvivalFreshProofBar[k];
                    if(proofAge<=0)continue;
                    if(proofAge>6)
                    {
                        // Expired proof may start a new reclaim sequence later.
                        o.V74SurvivalFreshTriggerBar[k]=-1;
                        o.V74SurvivalFreshProofBar[k]=-1;
                        o.V74SurvivalFreshProofRetestBar[k]=-1;
                        continue;
                    }

                    bool fibInvalid=buy?close<fibPrice:close>fibPrice;
                    if(fibInvalid)
                    {
                        o.V74SurvivalFreshTriggerBar[k]=-1;
                        o.V74SurvivalFreshProofBar[k]=-1;
                        o.V74SurvivalFreshProofRetestBar[k]=-1;
                        continue;
                    }

                    if(o.V74SurvivalFreshProofRetestBar[k]<0)
                    {
                        // Retest the frozen first-reclaim breakout boundary; the
                        // completed close must hold the favourable side.
                        bool retestTouch=buy?low<=o.V74SurvivalFreshReclaimHigh[k]
                                             :high>=o.V74SurvivalFreshReclaimLow[k];
                        bool retestHold=buy?close>=o.V74SurvivalFreshReclaimHigh[k]
                                            :close<=o.V74SurvivalFreshReclaimLow[k];
                        if(!(retestTouch&&retestHold))continue;
                        o.V74SurvivalFreshProofRetestBar[k]=o.BarsActive;
                        o.V74SurvivalFreshProofRetestExtreme[k]=buy?low:high;
                        continue; // retest is observation only
                    }

                    if(o.BarsActive<=o.V74SurvivalFreshProofRetestBar[k])continue;
                    bool rebreak=buy?close>o.V74SurvivalFreshProofHigh[k]
                                      :close<o.V74SurvivalFreshProofLow[k];
                    bool proofQuality=directional&&reaccelerating&&alignedClose+1e-12>=.60&&reclaimed;
                    if(!(rebreak&&proofQuality))continue;
                }

                double entry=close;
                double buffer=Math.Max(PipsToPrice(ModeledCostPips()),_symbol.PipSize);
                double stopExtreme=(confirm&&o.V74SurvivalFreshProofRetestBar[k]>=0)?
                    o.V74SurvivalFreshProofRetestExtreme[k]:o.V74SurvivalFreshPullbackExtreme[k];
                double localStop=buy?stopExtreme-buffer:stopExtreme+buffer;
                double stop=buy?Math.Max(o.Stop,localStop):Math.Min(o.Stop,localStop);
                double risk=Math.Abs(entry-stop),riskPips=PriceToPips(risk);
                if(riskPips<MinStopLossPips)continue;

                double desiredNetRr=V74SurvivalFreshDesiredRr[k];
                double grossTargetPips=desiredNetRr*riskPips+ModeledCostPips();
                double target=buy?entry+PipsToPrice(grossTargetPips):entry-PipsToPrice(grossTargetPips);
                bool runway=buy?target<=o.Target+_symbol.PipSize*.5:target>=o.Target-_symbol.PipSize*.5;
                if(!runway||!GeometryValid(o.Direction,entry,stop,target))continue;
                double rr=(PriceToPips(Math.Abs(target-entry))-ModeledCostPips())/Math.Max(1e-9,riskPips);
                if(rr+1e-9<2.30)continue;

                // TriggerBar is always the first reclaim-observation bar in R9.
                // ProofBar is the independent BOS bar; C1 also records a later retest.

                // V74 causal rejection-morphology v1. These values describe only the
                // observed reaction -> Fibonacci touch -> completed-bar reclaim path.
                // Every term is known before the fresh basket is admitted; no future
                // MFE/MAE/outcome or Validation/Fresh information is referenced.
                double pullbackExtreme=o.V74SurvivalFreshPullbackExtreme[k];
                double actualRetrace=buy?(impulseExtreme-pullbackExtreme)/impulse:(pullbackExtreme-impulseExtreme)/impulse;
                double penetration=buy?Math.Max(0.0,fibPrice-pullbackExtreme)/impulse:Math.Max(0.0,pullbackExtreme-fibPrice)/impulse;
                double reclaimImpulse=buy?(close-fibPrice)/impulse:(fibPrice-close)/impulse;
                double reclaimAtr=buy?(close-fibPrice)/atr:(fibPrice-close)/atr;
                double impulseOriginalR=impulse/Math.Max(o.RiskDistance,_symbol.PipSize);
                double reactionToPullback=Math.Max(0,o.V74SurvivalFreshPullbackBar[k]-o.V74SurvivalFreshReactionBar[k]);
                double pullbackToTrigger=Math.Max(0,o.BarsActive-o.V74SurvivalFreshPullbackBar[k]);
                double pullbackOriginalR=(buy?pullbackExtreme-o.Entry:o.Entry-pullbackExtreme)/Math.Max(o.RiskDistance,_symbol.PipSize);
                o.V74SurvivalFreshMorphologyCsv[k]=string.Join(",",new[]
                {
                    VClamp(actualRetrace/1.5),
                    VClamp(penetration/.50),
                    VClamp(Math.Max(0.0,reclaimImpulse)/.50),
                    VClamp(Math.Max(0.0,reclaimAtr)/2.0),
                    VClamp(impulseOriginalR/3.0),
                    VClamp(reactionToPullback/60.0),
                    VClamp(pullbackToTrigger/30.0),
                    VClamp((pullbackOriginalR+1.0)/4.0)
                }.Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));

                o.V74SurvivalFreshMaturityStateCsv[k]=string.Join(",",V74RouteStateFeatures(
                    o,i,o.Entry,o.RiskDistance,o.Target,
                    Math.Max(0,o.BarsActive-o.V74SurvivalFreshReactionBar[k]),o.MfeR,o.MaeR,reactionR)
                    .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                o.V74SurvivalFreshEntryStateCsv[k]=string.Join(",",V74RouteStateFeatures(
                    o,i,entry,risk,target,0,0,0,reactionR)
                    .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                o.V74SurvivalFreshPathV2Csv[k]=string.Join(",",V74SurvivalPathV2(
                    o,i,o.V74SurvivalFreshReactionBar[k],o.V74SurvivalFreshPullbackBar[k],
                    fibPrice,impulseExtreme,pullbackExtreme)
                    .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));

                o.V74SurvivalFreshPending[k]=false;o.V74SurvivalFreshActive[k]=true;
                o.V74SurvivalFreshEntryBar[k]=o.BarsActive;o.V74SurvivalFreshEntry[k]=entry;
                o.V74SurvivalFreshStop[k]=stop;o.V74SurvivalFreshTarget[k]=target;
                o.V74SurvivalFreshRisk[k]=risk;o.V74SurvivalFreshNetRr[k]=rr;o.V74SurvivalFreshBars[k]=0;
            }
        }

        private void V74UpdatePostStopFailureContinuation(V72HcogOpportunity o,int i,bool nativeStop)
        {
            if(o==null||o.RiskDistance<=0||i<1||i>=_m1Bars.Count||double.IsFinite(o.V74FailureOutcomeR))return;
            double open=_m1Bars.OpenPrices[i],close=_m1Bars.ClosePrices[i],high=_m1Bars.HighPrices[i],low=_m1Bars.LowPrices[i];

            if(o.V74FailureFreshActive)
            {
                o.V74FailureFreshBars++;
                bool activeContinuationBuy=o.Direction==TradeDirection.Sell;
                bool stopHit=activeContinuationBuy?low<=o.V74FailureStop:high>=o.V74FailureStop;
                bool targetHit=activeContinuationBuy?high>=o.V74FailureTarget:low<=o.V74FailureTarget;
                if(stopHit){o.V74FailureOutcomeR=-1.0;o.V74FailureFreshActive=false;return;}
                if(targetHit){o.V74FailureOutcomeR=o.V74FailureNetRr;o.V74FailureFreshActive=false;return;}
                return;
            }

            if(!o.V74FailureObserved)
            {
                if(!nativeStop)return;
                o.V74FailureObserved=true;
                o.V74FailureBreakBar=o.BarsActive;
                o.V74FailureBoundary=o.Stop;
                return; // invalidation bar is observation only
            }
            if(o.BarsActive<=o.V74FailureBreakBar)return;

            bool continuationBuy=o.Direction==TradeDirection.Sell;
            double boundary=o.V74FailureBoundary;
            bool directional=continuationBuy?close>open:close<open;

            if(!o.V74FailureRetestObserved)
            {
                bool touched=low<=boundary&&high>=boundary;
                bool heldFailureSide=continuationBuy?close>boundary:close<boundary;
                if(!(touched&&heldFailureSide&&directional))return;
                o.V74FailureRetestObserved=true;
                o.V74FailureRetestBar=o.BarsActive;
                o.V74FailureRetestHigh=high;o.V74FailureRetestLow=low;
                return; // retest bar is observation only
            }
            if(o.BarsActive<=o.V74FailureRetestBar)return;

            bool reclaimedPatternSide=continuationBuy?close<=boundary:close>=boundary;
            if(reclaimedPatternSide)
            {
                // The failed harmonic failure thesis itself failed. No trade.
                o.V74FailureOutcomeR=0.0;
                return;
            }

            bool bos=continuationBuy?close>o.V74FailureRetestHigh:close<o.V74FailureRetestLow;
            if(!(bos&&directional))return;

            double buffer=Math.Max(PipsToPrice(ModeledCostPips()),_symbol.PipSize);
            double entry=close;
            double stop=continuationBuy?o.V74FailureRetestLow-buffer:o.V74FailureRetestHigh+buffer;
            double risk=Math.Abs(entry-stop),riskPips=PriceToPips(risk);
            if(riskPips<MinStopLossPips)return;
            const double desiredNetRr=2.30;
            double grossTargetPips=desiredNetRr*riskPips+ModeledCostPips();
            double target=continuationBuy?entry+PipsToPrice(grossTargetPips):entry-PipsToPrice(grossTargetPips);
            if(!GeometryValid(continuationBuy?TradeDirection.Buy:TradeDirection.Sell,entry,stop,target))return;
            double rr=(PriceToPips(Math.Abs(target-entry))-ModeledCostPips())/Math.Max(1e-9,riskPips);
            if(rr+1e-9<2.30)return;

            // Failure continuation is an opposite-direction fresh action. Its
            // telemetry must be expressed in the continuation direction, not the
            // invalidated harmonic-reversal direction. The maturity vector uses
            // only the already-observed failure boundary/retest/BOS state; no
            // future route payoff participates in inference.
            o.V74FailureMaturityStateCsv=string.Join(",",V74RouteStateFeatures(
                o,i,o.V74FailureBoundary,Math.Max(o.RiskDistance,_symbol.PipSize),target,
                Math.Max(0,o.BarsActive-o.V74FailureBreakBar),0,0,0.0,true)
                .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
            o.V74FailureEntryStateCsv=string.Join(",",V74RouteStateFeatures(
                o,i,entry,risk,target,0,0,0,0.0,true)
                .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
            o.V74FailurePathR7Csv=string.Join(",",V74DecisionPathR7(o,i,o.V74FailureBreakBar,entry,risk,true)
                .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
            o.V74FailureEntryBar=o.BarsActive;o.V74FailureEntry=entry;o.V74FailureStop=stop;
            o.V74FailureTarget=target;o.V74FailureRisk=risk;o.V74FailureNetRr=rr;
            o.V74FailureFreshBars=0;o.V74FailureFreshActive=true;
        }

        private void V74UpdateReactionCommitLadders(V72HcogOpportunity o,int i,bool nativeStop,bool nativeTarget)
        {
            if(o==null||o.RiskDistance<=0||i<1||i>=_m1Bars.Count)return;
            double open=_m1Bars.OpenPrices[i],close=_m1Bars.ClosePrices[i],high=_m1Bars.HighPrices[i],low=_m1Bars.LowPrices[i];
            bool buy=o.Direction==TradeDirection.Buy;
            bool directional=buy?close>open:close<open;
            double virtualFav=buy?(high-o.Entry)/o.RiskDistance:(o.Entry-low)/o.RiskDistance;

            for(int k=0;k<V74ReactionCommitKey.Length;k++)
            {
                if(double.IsFinite(o.V74ReactionCommitOutcomeR[k]))continue;

                if(o.V74ReactionCommitReactionBar[k]<0&&!nativeStop&&!nativeTarget&&virtualFav+1e-12>=V74ReactionCommitR[k])
                {
                    o.V74ReactionCommitReactionBar[k]=o.BarsActive;
                    o.V74ReactionCommitMaturityStateCsv[k]=string.Join(",",V74RouteStateFeatures(
                        o,i,o.Entry,o.RiskDistance,o.Target,o.BarsActive,o.MfeR,o.MaeR,V74ReactionCommitR[k])
                        .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                    continue; // reaction bar itself is observation only; capital cannot enter same bar
                }

                if(!o.V74ReactionCommitActive[k])
                {
                    if(o.V74ReactionCommitReactionBar[k]<0||o.BarsActive<=o.V74ReactionCommitReactionBar[k]||nativeStop||nativeTarget)continue;
                    double holdR=Math.Max(0.0,V74ReactionCommitR[k]-.25);
                    double holdPrice=buy?o.Entry+o.RiskDistance*holdR:o.Entry-o.RiskDistance*holdR;
                    bool holds=buy?close>holdPrice:close<holdPrice;
                    if(!(holds&&directional))continue;

                    double entry=close;
                    double stop=buy?o.Entry+o.RiskDistance*V74ReactionCommitStopFloorR[k]
                                   :o.Entry-o.RiskDistance*V74ReactionCommitStopFloorR[k];
                    double risk=Math.Abs(entry-stop);
                    if(PriceToPips(risk)<MinStopLossPips||!GeometryValid(o.Direction,entry,stop,o.Target))continue;
                    double rr=(PriceToPips(Math.Abs(o.Target-entry))-ModeledCostPips())/Math.Max(1e-9,PriceToPips(risk));
                    if(rr+1e-9<2.30)continue;

                    o.V74ReactionCommitActive[k]=true;
                    o.V74ReactionCommitEntryBar[k]=o.BarsActive;
                    o.V74ReactionCommitEntry[k]=entry;o.V74ReactionCommitStop[k]=stop;o.V74ReactionCommitTarget[k]=o.Target;
                    o.V74ReactionCommitRisk[k]=risk;o.V74ReactionCommitNetRr[k]=rr;o.V74ReactionCommitBars[k]=0;
                    o.V74ReactionCommitStage[k]=-1;o.V74ReactionCommitStageBar[k]=-1;
                    o.V74ReactionCommitEntryStateCsv[k]=string.Join(",",V74RouteStateFeatures(
                        o,i,entry,risk,o.Target,0,0,0,V74ReactionCommitR[k])
                        .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                    o.V74ReactionCommitPathR7Csv[k]=string.Join(",",V74DecisionPathR7(
                        o,i,o.V74ReactionCommitReactionBar[k],entry,risk)
                        .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                    continue;
                }

                o.V74ReactionCommitBars[k]++;
                bool stopHit=buy?low<=o.V74ReactionCommitStop[k]:high>=o.V74ReactionCommitStop[k];
                bool targetHit=buy?high>=o.V74ReactionCommitTarget[k]:low<=o.V74ReactionCommitTarget[k];

                // R11 V74 qualification is deliberately fixed SL/TP only.
                // No post-entry floor, trailing, break-even, partial, early adverse
                // cut or V75 profit-capture semantics may influence the Alpha label.
                if(stopHit){o.V74ReactionCommitOutcomeR[k]=-1.0;o.V74ReactionCommitActive[k]=false;continue;}
                if(targetHit){o.V74ReactionCommitOutcomeR[k]=o.V74ReactionCommitNetRr[k];o.V74ReactionCommitActive[k]=false;continue;}
            }
        }

        private void V74FinalizeReactionCommitLadders(V72HcogOpportunity o,double close)
        {
            if(o==null)return;
            for(int k=0;k<V74ReactionCommitKey.Length;k++)
            {
                if(double.IsFinite(o.V74ReactionCommitOutcomeR[k])||!o.V74ReactionCommitActive[k]||o.V74ReactionCommitRisk[k]<=0)continue;
                double closeR=(o.Direction==TradeDirection.Buy?close-o.V74ReactionCommitEntry[k]:o.V74ReactionCommitEntry[k]-close)/o.V74ReactionCommitRisk[k];
                o.V74ReactionCommitOutcomeR[k]=Math.Max(-1.0,Math.Min(o.V74ReactionCommitNetRr[k],closeR));
                o.V74ReactionCommitActive[k]=false;
            }
        }

        private void V74UpdateHighConvictionDelayedCommit(V72HcogOpportunity o,int i,bool nativeStop,bool nativeTarget)
        {
            if(o==null||o.RiskDistance<=0||i<1||i>=_m1Bars.Count)return;
            double open=_m1Bars.OpenPrices[i],close=_m1Bars.ClosePrices[i],high=_m1Bars.HighPrices[i],low=_m1Bars.LowPrices[i];
            bool buy=o.Direction==TradeDirection.Buy;
            bool directional=buy?close>open:close<open;
            double virtualFav=buy?(high-o.Entry)/o.RiskDistance:(o.Entry-low)/o.RiskDistance;
            double virtualCloseR=(buy?close-o.Entry:o.Entry-close)/o.RiskDistance;

            for(int k=0;k<V74HighConvictionKey.Length;k++)
            {
                if(double.IsFinite(o.V74HighConvictionOutcomeR[k]))continue;
                if(o.V74HighConvictionReactionBar[k]<0&&!nativeStop&&!nativeTarget&&virtualFav+1e-12>=V74HighConvictionReactionR[k])
                {
                    o.V74HighConvictionReactionBar[k]=o.BarsActive;
                    o.V74HighConvictionMaturityStateCsv[k]=string.Join(",",V74RouteStateFeatures(
                        o,i,o.Entry,o.RiskDistance,o.Target,o.BarsActive,o.MfeR,o.MaeR,V74HighConvictionReactionR[k])
                        .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                    continue; // reaction bar is observation only; no same-bar capital
                }

                if(!o.V74HighConvictionActive[k])
                {
                    if(o.V74HighConvictionReactionBar[k]<0||o.BarsActive<=o.V74HighConvictionReactionBar[k]||nativeStop||nativeTarget)continue;
                    double holdR=V74HighConvictionReactionR[k]-.25;
                    if(virtualCloseR+1e-12<holdR)continue;
                    if(V74HighConvictionRequireDirectional[k]&&!directional)continue;

                    double buffer=Math.Max(PipsToPrice(ModeledCostPips()),_symbol.PipSize);
                    double entry=close;
                    double stop=buy?low-buffer:high+buffer; // completed-bar micro invalidation
                    double risk=Math.Abs(entry-stop);
                    if(PriceToPips(risk)<MinStopLossPips||!GeometryValid(o.Direction,entry,stop,o.Target))continue;
                    double rr=(PriceToPips(Math.Abs(o.Target-entry))-ModeledCostPips())/Math.Max(1e-9,PriceToPips(risk));
                    if(rr+1e-9<2.30)continue;

                    o.V74HighConvictionActive[k]=true;
                    o.V74HighConvictionEntryBar[k]=o.BarsActive;o.V74HighConvictionBars[k]=0;
                    o.V74HighConvictionEntry[k]=entry;o.V74HighConvictionStop[k]=stop;o.V74HighConvictionTarget[k]=o.Target;
                    o.V74HighConvictionRisk[k]=risk;o.V74HighConvictionNetRr[k]=rr;o.V74HighConvictionPositiveArmed[k]=false;
                    o.V74HighConvictionEntryStateCsv[k]=string.Join(",",V74RouteStateFeatures(
                        o,i,entry,risk,o.Target,0,0,0,V74HighConvictionReactionR[k])
                        .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                    o.V74HighConvictionPathR7Csv[k]=string.Join(",",V74DecisionPathR7(
                        o,i,o.V74HighConvictionReactionBar[k],entry,risk)
                        .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                    continue;
                }

                o.V74HighConvictionBars[k]++;
                double routeFav=buy?(high-o.V74HighConvictionEntry[k])/o.V74HighConvictionRisk[k]
                                   :(o.V74HighConvictionEntry[k]-low)/o.V74HighConvictionRisk[k];
                double routeCloseR=(buy?close-o.V74HighConvictionEntry[k]:o.V74HighConvictionEntry[k]-close)/o.V74HighConvictionRisk[k];
                if(routeFav+1e-12>=.25)o.V74HighConvictionPositiveArmed[k]=true;

                bool stopHit=buy?low<=o.V74HighConvictionStop[k]:high>=o.V74HighConvictionStop[k];
                bool targetHit=buy?high>=o.V74HighConvictionTarget[k]:low<=o.V74HighConvictionTarget[k];
                if(stopHit){o.V74HighConvictionOutcomeR[k]=-1.0;o.V74HighConvictionActive[k]=false;continue;}
                if(targetHit){o.V74HighConvictionOutcomeR[k]=o.V74HighConvictionNetRr[k];o.V74HighConvictionActive[k]=false;continue;}

                // R9 V74 qualification deliberately has no post-entry early cut,
                // break-even, partial or profit floor.  Fresh qualification is a raw
                // SL/TP basket so V75 exit/profit-capture semantics remain downstream.
            }
        }

        private void V74UpdateCausalSequentialDelayedCommit(V72HcogOpportunity o,int i,bool nativeStop,bool nativeTarget)
        {
            if(o==null||o.RiskDistance<=0||i<1||i>=_m1Bars.Count)return;
            double open=_m1Bars.OpenPrices[i],close=_m1Bars.ClosePrices[i],high=_m1Bars.HighPrices[i],low=_m1Bars.LowPrices[i];
            bool buy=o.Direction==TradeDirection.Buy;
            bool directional=buy?close>open:close<open;
            double virtualFav=buy?(high-o.Entry)/o.RiskDistance:(o.Entry-low)/o.RiskDistance;
            double virtualCloseR=(buy?close-o.Entry:o.Entry-close)/o.RiskDistance;

            for(int k=0;k<V74SequentialKey.Length;k++)
            {
                if(V74ResearchQualificationOnly&&!V74SequentialQualificationKey(k))continue;
                if(double.IsFinite(o.V74SequentialOutcomeR[k]))continue;
                double reactionR=V74SequentialReactionR[k];
                if(o.V74SequentialReactionBar[k]<0&&!nativeStop&&!nativeTarget&&virtualFav+1e-12>=reactionR)
                {
                    o.V74SequentialReactionBar[k]=o.BarsActive;
                    string state=string.Join(",",V74RouteStateFeatures(o,i,o.Entry,o.RiskDistance,o.Target,o.BarsActive,o.MfeR,o.MaeR,reactionR).Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                    if(reactionR<.40&&string.IsNullOrWhiteSpace(o.V74SequentialState025Csv))o.V74SequentialState025Csv=state;
                    if(reactionR>=.40&&string.IsNullOrWhiteSpace(o.V74SequentialState050Csv))o.V74SequentialState050Csv=state;
                    continue;
                }
                if(!o.V74SequentialActive[k])
                {
                    if(o.V74SequentialReactionBar[k]<0||o.BarsActive<=o.V74SequentialReactionBar[k]||nativeStop||nativeTarget)continue;
                    if(virtualCloseR+1e-12<V74SequentialHoldR[k])continue;
                    if(V74SequentialRequireDirectional[k]&&!directional)continue;
                    double entry=close,stop=o.Stop,risk=Math.Abs(entry-stop);
                    double riskPips=PriceToPips(risk);if(riskPips<MinStopLossPips)continue;
                    double desiredNetRr=V74SequentialDesiredRr[k];
                    double grossTargetPips=desiredNetRr*riskPips+ModeledCostPips();
                    double target=buy?entry+PipsToPrice(grossTargetPips):entry-PipsToPrice(grossTargetPips);
                    bool runway=buy?target<=o.Target+_symbol.PipSize*.5:target>=o.Target-_symbol.PipSize*.5;
                    if(!runway||!GeometryValid(o.Direction,entry,stop,target))continue;
                    double rr=(PriceToPips(Math.Abs(target-entry))-ModeledCostPips())/Math.Max(1e-9,riskPips);
                    if(rr+1e-9<2.30)continue;
                    o.V74SequentialActive[k]=true;o.V74SequentialEntryBar[k]=o.BarsActive;o.V74SequentialEntry[k]=entry;o.V74SequentialStop[k]=stop;o.V74SequentialTarget[k]=target;
                    o.V74SequentialRisk[k]=risk;o.V74SequentialNetRr[k]=rr;o.V74SequentialBars[k]=0;o.V74SequentialTriggerBar[k]=-1;
                    o.V74SequentialLockBar[k]=-1;o.V74SequentialLockedR[k]=0;o.V74SequentialRouteMfeR[k]=0;o.V74SequentialRouteMaeR[k]=0;
                    o.V74SequentialPositiveArmed[k]=false;
                    o.V74SequentialEntryStateCsv[k]=string.Join(",",V74RouteStateFeatures(
                        o,i,entry,risk,target,0,0,0,reactionR)
                        .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                    o.V74SequentialPathR7Csv[k]=string.Join(",",V74DecisionPathR7(o,i,o.V74SequentialReactionBar[k],entry,risk)
                        .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                    continue;
                }
                o.V74SequentialBars[k]++;
                double ce=o.V74SequentialEntry[k],cr=o.V74SequentialRisk[k];
                double routeFav=buy?(high-ce)/cr:(ce-low)/cr,routeAdv=buy?(ce-low)/cr:(high-ce)/cr;
                double routeCloseR=(buy?close-ce:ce-close)/cr;
                o.V74SequentialRouteMfeR[k]=Math.Max(o.V74SequentialRouteMfeR[k],routeFav);
                o.V74SequentialRouteMaeR[k]=Math.Max(o.V74SequentialRouteMaeR[k],routeAdv);
                if(o.V74SequentialPositiveArmed[k]&&o.V74SequentialBars[k]>o.V74SequentialLockBar[k])
                {
                    // Run #74 proved that an intrabar BE runner preserves positive-basket
                    // supply but destroys too much right-tail payoff. Keep the original
                    // structural stop and canonical target as real intrabar orders, while
                    // the runner frontier is evaluated only on a later COMPLETED M1 close.
                    // Ambiguous stop+target remains stop-first conservative.
                    double remain=1.0-V74SequentialPartialFraction[k];
                    bool runnerStop=buy?low<=o.V74SequentialStop[k]:high>=o.V74SequentialStop[k];
                    bool runnerTarget=buy?high>=o.V74SequentialTarget[k]:low<=o.V74SequentialTarget[k];
                    if(runnerStop){o.V74SequentialOutcomeR[k]=o.V74SequentialLockedR[k]-remain;o.V74SequentialActive[k]=false;continue;}
                    if(runnerTarget){o.V74SequentialOutcomeR[k]=o.V74SequentialLockedR[k]+remain*o.V74SequentialNetRr[k];o.V74SequentialActive[k]=false;continue;}
                    if(routeCloseR<0.0)
                    {
                        double runnerR=Math.Max(-1.0,Math.Min(o.V74SequentialNetRr[k],routeCloseR));
                        o.V74SequentialOutcomeR[k]=o.V74SequentialLockedR[k]+remain*runnerR;
                        o.V74SequentialActive[k]=false;continue;
                    }
                    continue;
                }
                bool stopHit=buy?low<=o.V74SequentialStop[k]:high>=o.V74SequentialStop[k],targetHit=buy?high>=o.V74SequentialTarget[k]:low<=o.V74SequentialTarget[k];
                if(stopHit){o.V74SequentialOutcomeR[k]=-1.0;o.V74SequentialActive[k]=false;continue;}
                if(targetHit){o.V74SequentialOutcomeR[k]=o.V74SequentialNetRr[k];o.V74SequentialActive[k]=false;continue;}
                if(V74SequentialPartialFraction[k]<=1e-12)continue; // F00 = pure raw stop/target qualification
                if(routeCloseR<=V74SequentialAdverseCutR[k]){o.V74SequentialOutcomeR[k]=Math.Max(-1.0,routeCloseR);o.V74SequentialActive[k]=false;continue;}
                if(o.V74SequentialTriggerBar[k]<0&&routeFav+1e-12>=V74SequentialTriggerR[k])
                {
                    o.V74SequentialTriggerBar[k]=o.V74SequentialBars[k];
                    if(!V74ResearchQualificationOnly)
                        o.V74SequentialTriggerStateCsv[k]=string.Join(",",V74RouteStateFeatures(o,i,ce,cr,o.V74SequentialTarget[k],o.V74SequentialBars[k],
                            o.V74SequentialRouteMfeR[k],o.V74SequentialRouteMaeR[k],V74SequentialTriggerR[k])
                            .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                    continue;
                }
                if(o.V74SequentialTriggerBar[k]>=0&&o.V74SequentialBars[k]>o.V74SequentialTriggerBar[k]&&routeCloseR+1e-12>=V74SequentialPartialHoldR[k])
                {
                    if(!V74ResearchQualificationOnly)
                        o.V74SequentialDecisionStateCsv[k]=string.Join(",",V74RouteStateFeatures(o,i,ce,cr,o.V74SequentialTarget[k],o.V74SequentialBars[k],
                            o.V74SequentialRouteMfeR[k],o.V74SequentialRouteMaeR[k],routeCloseR)
                            .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                    double fraction=V74SequentialPartialFraction[k];o.V74SequentialLockedR[k]=fraction*routeCloseR;
                    o.V74SequentialPositiveArmed[k]=true;o.V74SequentialLockBar[k]=o.V74SequentialBars[k];
                }
            }
        }


        private void V74UpdateTrueLateEntryAuction(V72HcogOpportunity o,int i,bool nativeStop,bool nativeTarget)
        {
            if(o==null||o.RiskDistance<=0||i<1||i>=_m1Bars.Count)return;
            double open=_m1Bars.OpenPrices[i],close=_m1Bars.ClosePrices[i],high=_m1Bars.HighPrices[i],low=_m1Bars.LowPrices[i];
            bool buy=o.Direction==TradeDirection.Buy;
            bool directional=buy?close>open:close<open;
            double virtualFav=buy?(high-o.Entry)/o.RiskDistance:(o.Entry-low)/o.RiskDistance;

            for(int k=0;k<V74LateAuctionKey.Length;k++)
            {
                if(V74ResearchQualificationOnly&&!V74LateQualificationKey(k))continue;
                if(double.IsFinite(o.V74LateAuctionOutcomeR[k]))continue;

                // Once capital is committed V74 evaluates only the qualification payoff:
                // fresh structural stop versus a fixed 2.30/2.50 NetRR target. Partial
                // realization, trailing and profit capture belong to V75 and are excluded.
                if(o.V74LateAuctionActive[k])
                {
                    o.V74LateAuctionBars[k]++;
                    double ae=o.V74LateAuctionEntry[k],ar=o.V74LateAuctionRisk[k];
                    double routeFav=buy?(high-ae)/ar:(ae-low)/ar;
                    double routeAdv=buy?(ae-low)/ar:(high-ae)/ar;
                    o.V74LateAuctionRouteMfeR[k]=Math.Max(o.V74LateAuctionRouteMfeR[k],routeFav);
                    o.V74LateAuctionRouteMaeR[k]=Math.Max(o.V74LateAuctionRouteMaeR[k],routeAdv);
                    bool stopHit=buy?low<=o.V74LateAuctionStop[k]:high>=o.V74LateAuctionStop[k];
                    bool targetHit=buy?high>=o.V74LateAuctionTarget[k]:low<=o.V74LateAuctionTarget[k];
                    // Conservative OHLC ambiguity: stop precedes target.
                    if(stopHit){o.V74LateAuctionOutcomeR[k]=-1.0;o.V74LateAuctionActive[k]=false;continue;}
                    if(targetHit){o.V74LateAuctionOutcomeR[k]=o.V74LateAuctionNetRr[k];o.V74LateAuctionActive[k]=false;continue;}
                    continue;
                }

                // Before entry this arm owns zero capital. Native structural invalidation
                // or canonical target completion kills the deferred thesis without trade.
                if(nativeStop||nativeTarget)
                {
                    o.V74LateAuctionPending[k]=false;
                    continue;
                }

                double reactionR=V74LateQualificationReactionR(k);
                if(o.V74LateAuctionReactionBar[k]<0)
                {
                    if(virtualFav+1e-12>=reactionR)
                    {
                        o.V74LateAuctionReactionBar[k]=o.BarsActive;
                        // Freeze the first completed reaction impulse extreme. Before a
                        // pullback is observed this boundary may extend only on later
                        // completed bars; the pullback bar itself can never move it.
                        o.V74LateAuctionAnchorEntry[k]=buy?high:low;
                    }
                    continue; // reaction bar is observation only
                }
                if(o.BarsActive<=o.V74LateAuctionReactionBar[k])continue;

                // Stage 2: require a genuine pullback after the observed harmonic
                // reaction. The pre-pullback impulse extreme is the future rebreak
                // boundary; this prevents a weak pullback-bar micro-BOS from qualifying.
                if(!o.V74LateAuctionPending[k])
                {
                    double pullbackDepth=V74LateQualificationPullbackR(k);
                    double pullbackR=Math.Max(.05,reactionR-pullbackDepth);
                    double pullbackPrice=buy?o.Entry+o.RiskDistance*pullbackR:o.Entry-o.RiskDistance*pullbackR;
                    bool touched=buy?low<=pullbackPrice:high>=pullbackPrice;
                    if(!touched)
                    {
                        o.V74LateAuctionAnchorEntry[k]=buy?
                            Math.Max(o.V74LateAuctionAnchorEntry[k],high):
                            Math.Min(o.V74LateAuctionAnchorEntry[k],low);
                        continue;
                    }

                    double buffer=Math.Max(PipsToPrice(ModeledCostPips()),_symbol.PipSize);
                    o.V74LateAuctionPending[k]=true;
                    o.V74LateAuctionAnchorBar[k]=o.BarsActive;
                    o.V74LateAuctionAnchorStop[k]=buy?low-buffer:high+buffer;
                    o.V74LateAuctionAnchorRisk[k]=Math.Max(_symbol.PipSize,
                        Math.Abs(o.V74LateAuctionAnchorEntry[k]-o.V74LateAuctionAnchorStop[k]));
                    o.V74LateAuctionAnchorMfeR[k]=0;
                    o.V74LateAuctionAnchorMaeR[k]=0;
                    o.V74LateAuctionTriggerBar[k]=-1;
                    continue; // pullback bar itself cannot enter
                }

                // Track the full pullback extreme until a later completed-bar reclaim.
                double pathBuffer=Math.Max(PipsToPrice(ModeledCostPips()),_symbol.PipSize);
                double extremeStop=buy?low-pathBuffer:high+pathBuffer;
                o.V74LateAuctionAnchorStop[k]=buy?
                    Math.Min(o.V74LateAuctionAnchorStop[k],extremeStop):
                    Math.Max(o.V74LateAuctionAnchorStop[k],extremeStop);
                double boundary=o.V74LateAuctionAnchorEntry[k];
                double anchorRisk=Math.Max(_symbol.PipSize,Math.Abs(boundary-o.V74LateAuctionAnchorStop[k]));
                double anchorFav=buy?(high-boundary)/anchorRisk:(boundary-low)/anchorRisk;
                double anchorAdv=buy?(boundary-low)/anchorRisk:(high-boundary)/anchorRisk;
                o.V74LateAuctionAnchorMfeR[k]=Math.Max(o.V74LateAuctionAnchorMfeR[k],anchorFav);
                o.V74LateAuctionAnchorMaeR[k]=Math.Max(o.V74LateAuctionAnchorMaeR[k],anchorAdv);

                // Stage 3 is a true second impulse. Capital cannot enter merely because
                // price reclaimed the pullback bar; a completed close must break the
                // frozen pre-pullback reaction extreme in the harmonic thesis direction.
                bool rebreak=buy?close>boundary:close<boundary;
                double range=Math.Max(_symbol.PipSize,high-low);
                double alignedClose=buy?(close-low)/range:(high-close)/range;
                bool quality=!V74LateQualificationStrictClose(k)||alignedClose+1e-12>=.65;
                bool strictTwoBar=V74LateQualificationTwoBar(k);

                if(!(rebreak&&directional&&quality))
                {
                    if(strictTwoBar&&o.V74LateAuctionTriggerBar[k]>=0)o.V74LateAuctionTriggerBar[k]=-1;
                    continue;
                }

                if(strictTwoBar)
                {
                    if(o.V74LateAuctionTriggerBar[k]<0)
                    {
                        o.V74LateAuctionTriggerBar[k]=o.BarsActive;
                        continue; // first rebreak bar is observation only
                    }
                    if(o.BarsActive<=o.V74LateAuctionTriggerBar[k])continue;
                    // A later completed bar still holds beyond the first impulse extreme.
                }
                else o.V74LateAuctionTriggerBar[k]=o.BarsActive;

                // Stage 4: fresh capital only after reaction -> pullback -> second-impulse
                // re-acceleration. Stop is the full observed retrace extreme, never wider
                // than the original structural stop. Qualification target remains exactly
                // 2.30/2.50 NetRR and must fit inside the canonical target runway.
                double entry=close;
                double stop=buy?Math.Max(o.Stop,o.V74LateAuctionAnchorStop[k]):
                                Math.Min(o.Stop,o.V74LateAuctionAnchorStop[k]);
                double risk=Math.Abs(entry-stop);
                double riskPips=PriceToPips(risk);
                if(riskPips<MinStopLossPips)continue;
                double desiredNetRr=V74LateQualificationNetRr(k);
                double grossTargetPips=desiredNetRr*riskPips+ModeledCostPips();
                double target=buy?entry+PipsToPrice(grossTargetPips):entry-PipsToPrice(grossTargetPips);
                bool runway=buy?target<=o.Target+_symbol.PipSize*.5:target>=o.Target-_symbol.PipSize*.5;
                if(!runway||!GeometryValid(o.Direction,entry,stop,target))continue;
                double rr=(PriceToPips(Math.Abs(target-entry))-ModeledCostPips())/Math.Max(1e-9,riskPips);
                if(rr+1e-9<2.30)continue;

                // Both vectors are contemporaneous. Maturity is expressed in original
                // harmonic coordinates; entry-state is expressed in the fresh basket.
                o.V74LateAuctionMaturityStateCsv[k]=string.Join(",",V74RouteStateFeatures(
                    o,i,o.Entry,o.RiskDistance,o.Target,
                    Math.Max(0,o.BarsActive-o.V74LateAuctionReactionBar[k]),o.MfeR,o.MaeR,reactionR)
                    .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                o.V74LateAuctionEntryStateCsv[k]=string.Join(",",V74RouteStateFeatures(
                    o,i,entry,risk,target,0,0,0,reactionR)
                    .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));
                o.V74LateAuctionPathR7Csv[k]=string.Join(",",V74DecisionPathR7(o,i,o.V74LateAuctionReactionBar[k],entry,risk)
                    .Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));

                o.V74LateAuctionPending[k]=false;
                o.V74LateAuctionActive[k]=true;
                o.V74LateAuctionEntryBar[k]=o.BarsActive;
                o.V74LateAuctionEntry[k]=entry;
                o.V74LateAuctionStop[k]=stop;
                o.V74LateAuctionTarget[k]=target;
                o.V74LateAuctionRisk[k]=risk;
                o.V74LateAuctionNetRr[k]=rr;
                o.V74LateAuctionBars[k]=0;
                o.V74LateAuctionPositiveArmed[k]=false;
                o.V74LateAuctionPostTriggerBar[k]=-1;
                o.V74LateAuctionLockBar[k]=-1;
                o.V74LateAuctionLockedR[k]=0;
                o.V74LateAuctionRouteMfeR[k]=0;
                o.V74LateAuctionRouteMaeR[k]=0;
                // Completed-bar admission: no same-bar payoff is evaluated.
            }
        }

        private void V74FinalizeTrueLateEntryAuction(V72HcogOpportunity o,double close)
        {
            if(o==null)return;
            for(int k=0;k<V74LateAuctionKey.Length;k++)
            {
                if(double.IsFinite(o.V74LateAuctionOutcomeR[k])||!o.V74LateAuctionActive[k]||o.V74LateAuctionRisk[k]<=0)continue;
                double closeR=(o.Direction==TradeDirection.Buy?close-o.V74LateAuctionEntry[k]:o.V74LateAuctionEntry[k]-close)/o.V74LateAuctionRisk[k];
                o.V74LateAuctionOutcomeR[k]=Math.Max(-1.0,Math.Min(o.V74LateAuctionNetRr[k],closeR));
                o.V74LateAuctionActive[k]=false;
            }
        }

        private void V74FinalizeCausalSequentialDelayedCommit(V72HcogOpportunity o,double close)
        {
            if(o==null)return;
            for(int k=0;k<V74SequentialKey.Length;k++)
            {
                if(double.IsFinite(o.V74SequentialOutcomeR[k])||!o.V74SequentialActive[k]||o.V74SequentialRisk[k]<=0)continue;
                double closeR=(o.Direction==TradeDirection.Buy?close-o.V74SequentialEntry[k]:o.V74SequentialEntry[k]-close)/o.V74SequentialRisk[k];
                if(o.V74SequentialPositiveArmed[k])
                {
                    double remain=1.0-V74SequentialPartialFraction[k],runnerR=Math.Max(-1.0,Math.Min(o.V74SequentialNetRr[k],closeR));
                    o.V74SequentialOutcomeR[k]=o.V74SequentialLockedR[k]+remain*runnerR;
                }
                else o.V74SequentialOutcomeR[k]=Math.Max(-1.0,Math.Min(o.V74SequentialNetRr[k],closeR));
                o.V74SequentialActive[k]=false;
            }
        }

        private void V74FinalizeHighConvictionDelayedCommit(V72HcogOpportunity o,double close)
        {
            if(o==null)return;
            for(int k=0;k<V74HighConvictionKey.Length;k++)
            {
                if(double.IsFinite(o.V74HighConvictionOutcomeR[k])||!o.V74HighConvictionActive[k]||o.V74HighConvictionRisk[k]<=0)continue;
                double closeR=(o.Direction==TradeDirection.Buy?close-o.V74HighConvictionEntry[k]:o.V74HighConvictionEntry[k]-close)/o.V74HighConvictionRisk[k];
                o.V74HighConvictionOutcomeR[k]=Math.Max(-1.0,Math.Min(o.V74HighConvictionNetRr[k],closeR));
                o.V74HighConvictionActive[k]=false;
            }
        }

        private int V74ProtectionTriggerBarLength(V72HcogOpportunity o)
        {
            return o==null||o.V74ProtectionTriggerBar==null?0:o.V74ProtectionTriggerBar.Length;
        }

        private void V74FinalizeSurvivalFresh(V72HcogOpportunity o,double close)
        {
            if(o==null)return;
            for(int k=0;k<V74SurvivalFreshKey.Length;k++)
            {
                if(double.IsFinite(o.V74SurvivalFreshOutcomeR[k])||!o.V74SurvivalFreshActive[k]||o.V74SurvivalFreshRisk[k]<=0)continue;
                double closeR=(o.Direction==TradeDirection.Buy?close-o.V74SurvivalFreshEntry[k]:o.V74SurvivalFreshEntry[k]-close)/o.V74SurvivalFreshRisk[k];
                o.V74SurvivalFreshOutcomeR[k]=Math.Max(-1.0,Math.Min(o.V74SurvivalFreshNetRr[k],closeR));
                o.V74SurvivalFreshActive[k]=false;
            }
        }

        private void V74FinalizePostStopFailureContinuation(V72HcogOpportunity o,double close)
        {
            if(o==null||double.IsFinite(o.V74FailureOutcomeR)||!o.V74FailureFreshActive||o.V74FailureRisk<=0)return;
            bool continuationBuy=o.Direction==TradeDirection.Sell;
            double closeR=(continuationBuy?close-o.V74FailureEntry:o.V74FailureEntry-close)/o.V74FailureRisk;
            o.V74FailureOutcomeR=Math.Max(-1.0,Math.Min(o.V74FailureNetRr,closeR));
            o.V74FailureFreshActive=false;
        }

        private void V74FinalizeReactionConfirmedReentry(V72HcogOpportunity o,double close)
        {
            if(o==null)return;
            for(int k=0;k<V74RcrKey.Length;k++)
            {
                if(double.IsFinite(o.V74RcrOutcomeR[k])||!o.V74RcrActive[k]||o.V74RcrRisk[k]<=0)continue;
                double closeR=(o.Direction==TradeDirection.Buy?close-o.V74RcrEntry[k]:o.V74RcrEntry[k]-close)/o.V74RcrRisk[k];
                o.V74RcrOutcomeR[k]=Math.Max(-1.0,Math.Min(o.V74RcrNetRr[k],closeR));
                o.V74RcrActive[k]=false;
            }
        }

        private int V74ProtectionOutcomeRLength(V72HcogOpportunity o){return o==null||o.V74ProtectionOutcomeR==null?0:o.V74ProtectionOutcomeR.Length;}

        private void V72HcogFinalizeOutcome(V72HcogOpportunity o,int i,string result,double? forcedR=null)
        {
            if(o==null||!o.Active||o.State!=V72HcogState.ACTIVE||o.RiskDistance<=0)return;
            double close=i>=0&&i<_m1Bars.Count?_m1Bars.ClosePrices[i]:(o.Direction==TradeDirection.Buy?_symbol.Bid:_symbol.Ask);
            double closeR=(o.Direction==TradeDirection.Buy?close-o.Entry:o.Entry-close)/o.RiskDistance,r=forcedR.HasValue?forcedR.Value:Math.Max(-1.0,Math.Min(o.NetRr,closeR));
            if(!V74ResearchQualificationOnly)
            {
                for(int k=0;k<V74ProtectionOutcomeRLength(o);k++)if(double.IsNaN(o.V74ProtectionOutcomeR[k]))o.V74ProtectionOutcomeR[k]=r;
                for(int k=0;k<o.V74HybridOutcomeR.Length;k++)if(double.IsNaN(o.V74HybridOutcomeR[k]))o.V74HybridOutcomeR[k]=r;
                V74FinalizeReactionConfirmedReentry(o,close);
            }
            // R11 qualification actions are active in both normal and research-only
            // evidence modes; their payoff remains fixed SL/TP.
            V74FinalizeReactionCommitLadders(o,close);
            V74FinalizeHighConvictionDelayedCommit(o,close);
            V74FinalizeSurvivalFresh(o,close);
            V74FinalizePostStopFailureContinuation(o,close);
            V74FinalizeCausalSequentialDelayedCommit(o,close);
            V74FinalizeTrueLateEntryAuction(o,close);
            if(EnableV74R18OutcomeResearch)V74R18FinalizeOpportunity(o,result);
            o.Result=result;o.Active=false;o.State=V72HcogState.CLOSED;
            if (EnableV73FnearResearch) return;
            _v72HcogClosed++;V72HcogRecord(o,r);
            V74R15ResearchPrint("[V72-HCOG-OUTCOME] id={0} setup={1} family={2} lane={3} abcd={4} coreOverlap={5} r={6:F6} mfeR={7:F6} maeR={8:F6} bars={9} result={10} hcapSelected={11} q={12:F9} lcb={13:F9} hold={14:F3} features={15} v74features={16}",
                o.Id,o.SetupKey,o.Family,o.Lane,o.HasAbcdConfluence,o.CoreOverlapAtEntry,r,o.MfeR,o.MaeR,o.BarsActive,result,
                o.HcapSelected,o.HcapQ,o.HcapLcb,o.HcapHoldBars,string.IsNullOrWhiteSpace(o.HcapFeatureCsv)?"NONE":o.HcapFeatureCsv,
                string.IsNullOrWhiteSpace(o.V74FeatureCsv)?"NONE":o.V74FeatureCsv);
            V74R15FlushTrajectory(o);
            if(!V74ResearchQualificationOnly)
            {
                V74R15ResearchPrint("[V74-PROTECTION-PATH] setup={0} family={1} lane={2} p025={3:F6} p050={4:F6} p075={5:F6} p100={6:F6} p150={7:F6} m025={8} m050={9} m075={10} m100={11} m150={12} r050010={13} rr050010={14:F6} r075025={15} rr075025={16:F6} r100040={17} rr100040={18:F6} hs20={19:F6} hs30={20:F6} hs40={21:F6} hs50={22:F6} rc075c20={23} rc075c30={24} rc100c20={25} rc100c30={26} hc175h={27} hc175d={28} hc200h={29} hc200d={30}",
                    o.SetupKey,o.Family,o.Lane,o.V74ProtectionOutcomeR[0],o.V74ProtectionOutcomeR[1],o.V74ProtectionOutcomeR[2],o.V74ProtectionOutcomeR[3],o.V74ProtectionOutcomeR[4],
                    string.IsNullOrWhiteSpace(o.V74MilestoneFeatureCsv[0])?"NONE":o.V74MilestoneFeatureCsv[0],
                    string.IsNullOrWhiteSpace(o.V74MilestoneFeatureCsv[1])?"NONE":o.V74MilestoneFeatureCsv[1],
                    string.IsNullOrWhiteSpace(o.V74MilestoneFeatureCsv[2])?"NONE":o.V74MilestoneFeatureCsv[2],
                    string.IsNullOrWhiteSpace(o.V74MilestoneFeatureCsv[3])?"NONE":o.V74MilestoneFeatureCsv[3],
                    string.IsNullOrWhiteSpace(o.V74MilestoneFeatureCsv[4])?"NONE":o.V74MilestoneFeatureCsv[4],
                    double.IsFinite(o.V74RcrOutcomeR[0])?o.V74RcrOutcomeR[0].ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA",o.V74RcrNetRr[0],
                    double.IsFinite(o.V74RcrOutcomeR[1])?o.V74RcrOutcomeR[1].ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA",o.V74RcrNetRr[1],
                    double.IsFinite(o.V74RcrOutcomeR[2])?o.V74RcrOutcomeR[2].ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA",o.V74RcrNetRr[2],
                    o.V74HybridOutcomeR[0],o.V74HybridOutcomeR[1],o.V74HybridOutcomeR[2],o.V74HybridOutcomeR[3],
                    double.IsFinite(o.V74ReactionCommitOutcomeR[0])?o.V74ReactionCommitOutcomeR[0].ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA",
                    double.IsFinite(o.V74ReactionCommitOutcomeR[1])?o.V74ReactionCommitOutcomeR[1].ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA",
                    double.IsFinite(o.V74ReactionCommitOutcomeR[2])?o.V74ReactionCommitOutcomeR[2].ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA",
                    double.IsFinite(o.V74ReactionCommitOutcomeR[3])?o.V74ReactionCommitOutcomeR[3].ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA",
                    double.IsFinite(o.V74HighConvictionOutcomeR[0])?o.V74HighConvictionOutcomeR[0].ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA",
                    double.IsFinite(o.V74HighConvictionOutcomeR[1])?o.V74HighConvictionOutcomeR[1].ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA",
                    double.IsFinite(o.V74HighConvictionOutcomeR[2])?o.V74HighConvictionOutcomeR[2].ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA",
                    double.IsFinite(o.V74HighConvictionOutcomeR[3])?o.V74HighConvictionOutcomeR[3].ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA");
            }
            var hcParts=new List<string>{"setup="+o.SetupKey,"family="+o.Family,"lane="+o.Lane};
            for(int k=0;k<V74HighConvictionKey.Length;k++)
            {
                hcParts.Add("m"+k+"="+(string.IsNullOrWhiteSpace(o.V74HighConvictionMaturityStateCsv[k])?"NONE":o.V74HighConvictionMaturityStateCsv[k]));
                hcParts.Add("e"+k+"="+(string.IsNullOrWhiteSpace(o.V74HighConvictionEntryStateCsv[k])?"NONE":o.V74HighConvictionEntryStateCsv[k]));
                hcParts.Add("p"+k+"="+(string.IsNullOrWhiteSpace(o.V74HighConvictionPathR7Csv[k])?"NONE":o.V74HighConvictionPathR7Csv[k]));
                hcParts.Add("b"+k+"="+(double.IsFinite(o.V74HighConvictionOutcomeR[k])?o.V74HighConvictionOutcomeR[k].ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA"));
                hcParts.Add("rr"+k+"="+o.V74HighConvictionNetRr[k].ToString("R",System.Globalization.CultureInfo.InvariantCulture));
                hcParts.Add("re"+k+"="+o.V74HighConvictionReactionBar[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                hcParts.Add("eb"+k+"="+o.V74HighConvictionEntryBar[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                hcParts.Add("rb"+k+"="+o.V74HighConvictionBars[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            V74R15ResearchPrint("[V74-HIGH-CONVICTION-PATH] "+string.Join(" ",hcParts));

            var rcParts=new List<string>{"setup="+o.SetupKey,"family="+o.Family,"lane="+o.Lane};
            for(int k=0;k<V74ReactionCommitKey.Length;k++)
            {
                rcParts.Add("m"+k+"="+(string.IsNullOrWhiteSpace(o.V74ReactionCommitMaturityStateCsv[k])?"NONE":o.V74ReactionCommitMaturityStateCsv[k]));
                rcParts.Add("e"+k+"="+(string.IsNullOrWhiteSpace(o.V74ReactionCommitEntryStateCsv[k])?"NONE":o.V74ReactionCommitEntryStateCsv[k]));
                rcParts.Add("p"+k+"="+(string.IsNullOrWhiteSpace(o.V74ReactionCommitPathR7Csv[k])?"NONE":o.V74ReactionCommitPathR7Csv[k]));
                rcParts.Add("b"+k+"="+(double.IsFinite(o.V74ReactionCommitOutcomeR[k])?o.V74ReactionCommitOutcomeR[k].ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA"));
                rcParts.Add("rr"+k+"="+o.V74ReactionCommitNetRr[k].ToString("R",System.Globalization.CultureInfo.InvariantCulture));
                rcParts.Add("re"+k+"="+o.V74ReactionCommitReactionBar[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                rcParts.Add("eb"+k+"="+o.V74ReactionCommitEntryBar[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                rcParts.Add("rb"+k+"="+o.V74ReactionCommitBars[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            V74R15ResearchPrint("[V74-REACTION-COMMIT-PATH] "+string.Join(" ",rcParts));

            var sfParts=new List<string>{"setup="+o.SetupKey,"family="+o.Family,"lane="+o.Lane};
            for(int k=0;k<V74SurvivalFreshKey.Length;k++)
            {
                // These three fields are part of the deployed V74 causal feature
                // contract (maturity->entry delta and pullback/trigger timing).
                // They must remain present even in the accelerated research kernel.
                sfParts.Add("m"+k+"="+(string.IsNullOrWhiteSpace(o.V74SurvivalFreshMaturityStateCsv[k])?"NONE":o.V74SurvivalFreshMaturityStateCsv[k]));
                sfParts.Add("pb"+k+"="+o.V74SurvivalFreshPullbackBar[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                sfParts.Add("tb"+k+"="+o.V74SurvivalFreshTriggerBar[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                sfParts.Add("e"+k+"="+(string.IsNullOrWhiteSpace(o.V74SurvivalFreshEntryStateCsv[k])?"NONE":o.V74SurvivalFreshEntryStateCsv[k]));
                sfParts.Add("q"+k+"="+(string.IsNullOrWhiteSpace(o.V74SurvivalFreshMorphologyCsv[k])?"NONE":o.V74SurvivalFreshMorphologyCsv[k]));
                sfParts.Add("p"+k+"="+(string.IsNullOrWhiteSpace(o.V74SurvivalFreshPathV2Csv[k])?"NONE":o.V74SurvivalFreshPathV2Csv[k]));
                sfParts.Add("b"+k+"="+(double.IsFinite(o.V74SurvivalFreshOutcomeR[k])?o.V74SurvivalFreshOutcomeR[k].ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA"));
                sfParts.Add("rr"+k+"="+o.V74SurvivalFreshNetRr[k].ToString("R",System.Globalization.CultureInfo.InvariantCulture));
                sfParts.Add("re"+k+"="+o.V74SurvivalFreshReactionBar[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                sfParts.Add("eb"+k+"="+o.V74SurvivalFreshEntryBar[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                sfParts.Add("rb"+k+"="+o.V74SurvivalFreshBars[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            V74R15ResearchPrint("[V74-SURVIVAL-FRESH-PATH] "+string.Join(" ",sfParts));
            V74R15ResearchPrint("[V74-FAILURE-CONTINUATION-PATH] setup={0} family={1} lane={2} observed={3} bb={4} rb={5} eb={6} m={7} e={8} p={9} b={10} rr={11:F6} bars={12}",
                o.SetupKey,o.Family,o.Lane,o.V74FailureObserved,o.V74FailureBreakBar,o.V74FailureRetestBar,o.V74FailureEntryBar,
                string.IsNullOrWhiteSpace(o.V74FailureMaturityStateCsv)?"NONE":o.V74FailureMaturityStateCsv,
                string.IsNullOrWhiteSpace(o.V74FailureEntryStateCsv)?"NONE":o.V74FailureEntryStateCsv,
                string.IsNullOrWhiteSpace(o.V74FailurePathR7Csv)?"NONE":o.V74FailurePathR7Csv,
                double.IsFinite(o.V74FailureOutcomeR)?o.V74FailureOutcomeR.ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA",
                o.V74FailureNetRr,o.V74FailureFreshBars);

            var seqParts=new List<string>{"setup="+o.SetupKey,"family="+o.Family,"lane="+o.Lane,
                "m025="+(string.IsNullOrWhiteSpace(o.V74SequentialState025Csv)?"NONE":o.V74SequentialState025Csv),
                "m050="+(string.IsNullOrWhiteSpace(o.V74SequentialState050Csv)?"NONE":o.V74SequentialState050Csv)};
            for(int k=0;k<V74SequentialKey.Length;k++)
            {
                if(V74ResearchQualificationOnly&&!V74SequentialQualificationKey(k))continue;
                seqParts.Add("e"+k+"="+(string.IsNullOrWhiteSpace(o.V74SequentialEntryStateCsv[k])?"NONE":o.V74SequentialEntryStateCsv[k]));
                seqParts.Add("p"+k+"="+(string.IsNullOrWhiteSpace(o.V74SequentialPathR7Csv[k])?"NONE":o.V74SequentialPathR7Csv[k]));
                if(!V74ResearchQualificationOnly)
                {
                    seqParts.Add("t"+k+"="+(string.IsNullOrWhiteSpace(o.V74SequentialTriggerStateCsv[k])?"NONE":o.V74SequentialTriggerStateCsv[k]));
                    seqParts.Add("d"+k+"="+(string.IsNullOrWhiteSpace(o.V74SequentialDecisionStateCsv[k])?"NONE":o.V74SequentialDecisionStateCsv[k]));
                    seqParts.Add("tb"+k+"="+(o.V74SequentialEntryBar[k]>=0&&o.V74SequentialTriggerBar[k]>=0?o.V74SequentialEntryBar[k]+o.V74SequentialTriggerBar[k]:-1).ToString(System.Globalization.CultureInfo.InvariantCulture));
                    seqParts.Add("lb"+k+"="+(o.V74SequentialEntryBar[k]>=0&&o.V74SequentialLockBar[k]>=0?o.V74SequentialEntryBar[k]+o.V74SequentialLockBar[k]:-1).ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                seqParts.Add("b"+k+"="+(double.IsFinite(o.V74SequentialOutcomeR[k])?o.V74SequentialOutcomeR[k].ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA"));
                seqParts.Add("rr"+k+"="+o.V74SequentialNetRr[k].ToString("R",System.Globalization.CultureInfo.InvariantCulture));
                seqParts.Add("rb"+k+"="+o.V74SequentialBars[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                seqParts.Add("re"+k+"="+o.V74SequentialReactionBar[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                seqParts.Add("eb"+k+"="+o.V74SequentialEntryBar[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            V74R15ResearchPrint("[V74-SEQUENTIAL-PATH] "+string.Join(" ",seqParts));

            var auctionParts=new List<string>{"setup="+o.SetupKey,"family="+o.Family,"lane="+o.Lane};
            for(int k=0;k<V74LateAuctionKey.Length;k++)
            {
                if(V74ResearchQualificationOnly&&!V74LateQualificationKey(k))continue;
                auctionParts.Add("m"+k+"="+(string.IsNullOrWhiteSpace(o.V74LateAuctionMaturityStateCsv[k])?"NONE":o.V74LateAuctionMaturityStateCsv[k]));
                auctionParts.Add("e"+k+"="+(string.IsNullOrWhiteSpace(o.V74LateAuctionEntryStateCsv[k])?"NONE":o.V74LateAuctionEntryStateCsv[k]));
                auctionParts.Add("p"+k+"="+(string.IsNullOrWhiteSpace(o.V74LateAuctionPathR7Csv[k])?"NONE":o.V74LateAuctionPathR7Csv[k]));
                auctionParts.Add("b"+k+"="+(double.IsFinite(o.V74LateAuctionOutcomeR[k])?o.V74LateAuctionOutcomeR[k].ToString("R",System.Globalization.CultureInfo.InvariantCulture):"NA"));
                auctionParts.Add("rr"+k+"="+o.V74LateAuctionNetRr[k].ToString("R",System.Globalization.CultureInfo.InvariantCulture));
                auctionParts.Add("rx"+k+"="+o.V74LateAuctionReactionBar[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                auctionParts.Add("ab"+k+"="+o.V74LateAuctionAnchorBar[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                auctionParts.Add("tb"+k+"="+o.V74LateAuctionTriggerBar[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                auctionParts.Add("eb"+k+"="+o.V74LateAuctionEntryBar[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                auctionParts.Add("rb"+k+"="+o.V74LateAuctionBars[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                if(!V74ResearchQualificationOnly)
                {
                    auctionParts.Add("pt"+k+"="+o.V74LateAuctionPostTriggerBar[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                    auctionParts.Add("lb"+k+"="+o.V74LateAuctionLockBar[k].ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            }
            V74R15ResearchPrint("[V74-LATE-AUCTION-PATH] "+string.Join(" ",auctionParts));

        }

        private void V72HcogProcessActive(int i,DateTime utc,V72HcogOpportunity o)
        {
            if(utc<=o.EntryUtc)return;o.BarsActive++;double high=_m1Bars.HighPrices[i],low=_m1Bars.LowPrices[i];
            double fav=o.Direction==TradeDirection.Buy?(high-o.Entry)/o.RiskDistance:(o.Entry-low)/o.RiskDistance,adv=o.Direction==TradeDirection.Buy?(o.Entry-low)/o.RiskDistance:(high-o.Entry)/o.RiskDistance;
            o.MfeR=Math.Max(o.MfeR,fav);o.MaeR=Math.Max(o.MaeR,adv);bool stop=o.Direction==TradeDirection.Buy?low<=o.Stop:high>=o.Stop,target=o.Direction==TradeDirection.Buy?high>=o.Target:low<=o.Target;
            if(!V74ResearchQualificationOnly)
            {
                V74UpdateProtectionCounterfactuals(o,i,stop,target);
                V74UpdateReactionConfirmedReentry(o,i,stop,target);
                V74UpdateHybridSurvivalFrontiers(o,i,stop,target);
            }
            // R11 is a V74 qualification action, not downstream profit management.
            // It must be generated in qualification-only universe mode.
            V74UpdateReactionCommitLadders(o,i,stop,target);
            V74UpdateHighConvictionDelayedCommit(o,i,stop,target);
            V74UpdateSurvivalFresh(o,i,stop,target);
            V74UpdateCausalSequentialDelayedCommit(o,i,stop,target);
            V74UpdateTrueLateEntryAuction(o,i,stop,target);
            V74UpdatePostStopFailureContinuation(o,i,stop);
            if (EnableV73FnearResearch)
            {
                if (!stop && !target && !V72HcogStructuralBreak(i, o.Signal))
                    V74R18SyncOpportunity(o, i);
                else if (o.V74FailureFreshActive && o.V74FailureEntryBar == i)
                    V74R18SyncOpportunity(o, i, failureOnly: true);
            }
            else if(EnableV74R18OutcomeResearch)V74R18SyncOpportunity(o,i);

            // A structural stop still fixes the original reversal payoff at -1R,
            // but qualification research keeps the event alive to observe a distinct
            // later failure-continuation action. This never rewrites the original loss.
            if(o.V74FailureObserved)
            {
                if(double.IsFinite(o.V74FailureOutcomeR)){V72HcogFinalizeOutcome(o,i,"STRUCTURAL_STOP_WITH_FAILURE_CONTINUATION_OBSERVED",-1.0);return;}
                if(o.BarsActive>=180){V72HcogFinalizeOutcome(o,i,"STRUCTURAL_STOP_FAILURE_CONTINUATION_TIMEOUT",-1.0);return;}
                return;
            }
            if(stop&&target){V72HcogFinalizeOutcome(o,i,"AMBIGUOUS_STOP_FIRST_CONSERVATIVE",-1.0);return;}if(stop){V72HcogFinalizeOutcome(o,i,"STRUCTURAL_STOP",-1.0);return;}
            if(target){V72HcogFinalizeOutcome(o,i,"CANONICAL_TARGET",o.NetRr);return;}if(o.BarsActive>=180)V72HcogFinalizeOutcome(o,i,"FIXED_180M_HORIZON");
        }

        private void V72HcogProcessM1(int i,DateTime utc)
        {
            if((!EnableV72HcogAlpha&&!EnableV72HcapAlpha&&!EnableV73OpportunityUniverse&&!EnableV74ExternalPolicy&&!EnableV74EmbeddedPolicy)||i<3)return;
            if (EnableV73FnearResearch)
            {
                V73FnearProcessM1(i, utc);
                return;
            }
            foreach(var o in _v72Hcog.Values.Where(x=>x.Active).ToList())
            {
                if(utc<=o.DetectedUtc)continue;if(o.State==V72HcogState.ACTIVE){V72HcogProcessActive(i,utc,o);continue;}
                if(utc>=o.OverallExpiryUtc){o.Active=false;o.State=V72HcogState.EXPIRED;continue;}
                if(o.State!=V72HcogState.WAIT_PRZ&&o.State!=V72HcogState.FAILURE_WAIT_RETEST&&o.PrzTouchUtc.HasValue&&V72HcogStructuralBreak(i,o.Signal)){V72HcogStartFailure(utc,o);continue;}
                if(o.State==V72HcogState.WAIT_PRZ){if(!BarTouchesPrz(i,o.Signal))continue;o.PrzTouchUtc=utc;o.ProofExpiryUtc=V72NextM15Boundary(utc).AddMinutes(15);if(o.ProofExpiryUtc>o.OverallExpiryUtc)o.ProofExpiryUtc=o.OverallExpiryUtc;
                    o.LiquidityExtreme=o.Signal.Direction==TradeDirection.Buy?_m1Bars.LowPrices[i]:_m1Bars.HighPrices[i];o.LastStageUtc=utc;o.State=V72HcogState.WAIT_LIQUIDITY;_v72HcogPrzTouched++;continue;}
                if(o.State==V72HcogState.FAILURE_WAIT_RETEST){V72HcogProcessFailureRetest(i,utc,o);continue;}V72HcogProcessProof(i,utc,o);
            }
        }

        private void V72HcogFinalizeAndPrint()
        {
            if(!EnableV72HcogAlpha&&!EnableV72HcapAlpha&&!EnableV73OpportunityUniverse&&!EnableV74ExternalPolicy&&!EnableV74EmbeddedPolicy)return;int i=LastClosedIndex(_m1Bars);
            foreach(var o in _v72Hcog.Values.Where(x=>x.Active&&x.State==V72HcogState.ACTIVE).ToList())V72HcogFinalizeOutcome(o,i,"BACKTEST_END");
            foreach(var kv in _v72HcogCensus.OrderBy(x=>x.Key)){string[] p=kv.Key.Split('|');string lane=p.Length>0?p[0]:"UNKNOWN",fam=p.Length>1?p[1]:"UNKNOWN";var z=kv.Value;
                Print("[V72-HCOG-CENSUS] lane={0} family={1} n={2} sumR={3:F9} sumSqR={4:F9} gpR={5:F9} glR={6:F9} wins={7}",lane,fam,z.N,z.SumR,z.SumSqR,z.GrossProfitR,z.GrossLossR,z.Wins);}
            Print("[V72-HCOG-SUMMARY] detected={0} przTouched={1} proofs={2} armed={3} failureArmed={4} closed={5} coreOverlapAtEntry={6} abcdPrimitive={7} capitalQueued={8} active={9} counterfactualCoreIndependent=True",
                _v72HcogDetected,_v72HcogPrzTouched,_v72HcogProofs,_v72HcogArmed,_v72HcogFailureArmed,_v72HcogClosed,_v72HcogCoreOverlapAtEntry,_v72HcogAbcdPrimitive,_v72HcogCapitalQueued,_v72Hcog.Values.Count(x=>x.Active));
            V72HcapPrintSummary();
            V73PrintUniverseSummary();
            if(EnableV74R18OutcomeResearch)V74R18Seal();
            V74R15SealEvidence();
        }
    }
}
