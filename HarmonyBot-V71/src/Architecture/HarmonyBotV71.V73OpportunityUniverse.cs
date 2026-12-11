using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using cAlgo.API;

namespace cAlgo.Robots
{
    // V73/V74 research-deployment bridge.
    // V73 broadens ONLY the research opportunity universe; the V51 protected core
    // continues to use its frozen M15SwingDepth and economic path.
    public partial class HarmonyBotV71
    {
        [Parameter("Enable V73 Opportunity Universe", DefaultValue = false)]
        public bool EnableV73OpportunityUniverse { get; set; }

        // Research-only event-first admission. Default OFF preserves the exact
        // V73 legacy pool, capital execution and V51 core semantics.
        [Parameter("V73 Event-First Research Only", DefaultValue = false)]
        public bool EnableV73EventFirstResearch { get; set; }

        [Parameter("Enable V74 R17 Tick Research", DefaultValue = false)]
        public bool EnableV74R17TickResearch { get; set; }

        [Parameter("Enable V74 R18 Outcome Research", DefaultValue = false)]
        public bool EnableV74R18OutcomeResearch { get; set; }

        [Parameter("Enable V74 External Frozen Policy", DefaultValue = false)]
        public bool EnableV74ExternalPolicy { get; set; }

        [Parameter("Enable V74 Embedded Frozen Policy", DefaultValue = false)]
        public bool EnableV74EmbeddedPolicy { get; set; }

        [Parameter("V74 Allowed Setup Hashes", DefaultValue = "")]
        public string V74AllowedSetupHashes { get; set; }

        [Parameter("V74 Policy Utility", DefaultValue = "")]
        public string V74PolicyUtility { get; set; }

        [Parameter("V74 Policy Hold Bars", DefaultValue = "")]
        public string V74PolicyHoldBars { get; set; }

        [Parameter("V74 Policy Protection", DefaultValue = "")]
        public string V74PolicyProtection { get; set; }

        private readonly int[] _v73ResearchSwingDepths = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 };


        // Unique completion EVENT + FAMILY witnesses, not bar-by-bar counts.
        // No filter is allowed to reference PnL, future MFE/MAE, or burned OOF.
        private readonly HashSet<string> _v73RawEventFamilies = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _v73SelectedEventFamilies = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _v73RawEvents = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _v73SelectedEvents = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _v73RawFamilyCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _v73SelectedFamilyCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, long> _v73CoreTerminalReasons = new Dictionary<string, long>(StringComparer.Ordinal);

        private void V73RecordFamilySelection(IEnumerable<PatternSignal> signals, bool selected)
        {
            if (!EnableV73OpportunityUniverse || signals == null) return;
            var seen = selected ? _v73SelectedEventFamilies : _v73RawEventFamilies;
            var events = selected ? _v73SelectedEvents : _v73RawEvents;
            var counts = selected ? _v73SelectedFamilyCounts : _v73RawFamilyCounts;
            foreach (var s in signals)
            {
                if (s == null) continue;
                string eventKey = V73EventIdentityKey(s);
                if (string.IsNullOrEmpty(eventKey)) continue;
                string family = V71FamilyKey(s.PatternName);
                events.Add(eventKey);
                if (!seen.Add(eventKey + "|" + family)) continue;
                int n; counts.TryGetValue(family, out n);
                counts[family] = n + 1;
            }
        }

        private void V73RecordCoreTerminal(PatternSignal s, string stage, string reason)
        {
            if (!EnableV73OpportunityUniverse || s == null) return;
            string key = V71FamilyKey(s.PatternName) + "|" + stage + "|" + (reason ?? "UNKNOWN");
            long n; _v73CoreTerminalReasons.TryGetValue(key, out n);
            _v73CoreTerminalReasons[key] = n + 1;
        }

        private List<PatternSignal> V73ChooseEventFirst(List<PatternSignal> familyNative, int budget)
        {
            // Retain at most ONE highest-confidence geometry per FAMILY in each
            // physical completion event, but retain ALL eligible family hypotheses
            // from that event. Never hard-blacklist ABCD or weight by final returns.
            // Selection of events is score-ranked; does not equalize all families.
            var events = familyNative.GroupBy(V73EventIdentityKey)
                .Select(g => g.GroupBy(s => V71FamilyKey(s.PatternName))
                    .Select(f => f.OrderByDescending(x => x.Confidence)
                        .ThenByDescending(x => x.GeometryQuality)
                        .ThenBy(x => BuildSetupGeometryKey(x), StringComparer.Ordinal).First())
                    .OrderByDescending(x => x.Confidence)
                    .ThenBy(x => V71FamilyKey(x.PatternName), StringComparer.Ordinal).ToList())
                .OrderByDescending(g => g.Max(x => x.Confidence))
                .ThenBy(g => V73EventIdentityKey(g[0]), StringComparer.Ordinal);
            var result = new List<PatternSignal>();
            foreach (var group in events)
            {
                if (result.Count >= budget) break;
                // At most 12 distinct families per event, so at most 11 over
                // the legacy hypothesis budget; never truncate a physical event.
                result.AddRange(group);
            }
            return result;
        }

        // Physical completion-event identity. BuildSetupGeometryKey format:
        // Direction|CompletionTime|X|A|B|C|D. X/A/B/C alternatives sharing
        // direction/time/D are confluence hypotheses, not independent supply.
        private string V73EventIdentityKey(PatternSignal s)
        {
            if(s==null)return string.Empty;
            string g=BuildSetupGeometryKey(s);
            var p=(g??string.Empty).Split('|');
            if(p.Length>=7)return p[0]+"|"+p[1]+"|"+p[p.Length-1];
            return g;
        }
        private HashSet<string> _v74AllowedHashes;
        private Dictionary<string,double> _v74Utility;
        private Dictionary<string,double> _v74HoldBars;
        private Dictionary<string,string> _v74Protection;
        private bool _v74PolicyParsed;

        private string V74SetupHash(string s)
        {
            unchecked
            {
                ulong h = 14695981039346656037UL;
                foreach(char c in (s ?? string.Empty))
                {
                    h ^= (byte)(c & 0xff); h *= 1099511628211UL;
                    h ^= (byte)((c >> 8) & 0xff); h *= 1099511628211UL;
                }
                return h.ToString("X16", CultureInfo.InvariantCulture);
            }
        }

        private Dictionary<string,double> V74ParseMap(string raw)
        {
            var d = new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
            if(string.IsNullOrWhiteSpace(raw)) return d;
            foreach(var item in raw.Split(new[]{';'}, StringSplitOptions.RemoveEmptyEntries))
            {
                var p=item.Split('=');
                if(p.Length!=2) continue;
                double v;
                if(double.TryParse(p[1],NumberStyles.Float,CultureInfo.InvariantCulture,out v) && double.IsFinite(v))
                    d[p[0].Trim()]=v;
            }
            return d;
        }

        private Dictionary<string,string> V74ParseStringMap(string raw)
        {
            var d = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            if(string.IsNullOrWhiteSpace(raw)) return d;
            foreach(var item in raw.Split(new[]{';'}, StringSplitOptions.RemoveEmptyEntries))
            {
                var p=item.Split('=');
                if(p.Length!=2) continue;
                string k=p[0].Trim(),v=p[1].Trim();
                if(k.Length>0&&v.Length>0)d[k]=v;
            }
            return d;
        }

        private void V74EnsurePolicyParsed()
        {
            if(_v74PolicyParsed) return;
            _v74PolicyParsed=true;
            _v74AllowedHashes=new HashSet<string>((V74AllowedSetupHashes??"")
                .Split(new[]{';'},StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Trim()),
                StringComparer.OrdinalIgnoreCase);
            _v74Utility=V74ParseMap(V74PolicyUtility);
            _v74HoldBars=V74ParseMap(V74PolicyHoldBars);
            _v74Protection=V74ParseStringMap(V74PolicyProtection);
            Print("[V74-EXTERNAL-POLICY] allowed={0} utility={1} hold={2} protection={3}",
                _v74AllowedHashes.Count,_v74Utility.Count,_v74HoldBars.Count,_v74Protection.Count);
        }

        // Optional generated implementation is compiled into the post-V77 .algo.
        // With no generated implementation the call is erased by the compiler.
        partial void V74EmbeddedScore(V72HcogOpportunity o, ref bool handled, ref bool selected,
            ref double mean, ref double lcb, ref double holdBars);
        partial void V74EmbeddedProtect(V72HcogOpportunity o, int milestoneIndex, double[] milestoneFeatures,
            ref bool handled, ref bool protect, ref double delta, ref double lcb);

        private void V74FrozenPolicyScoreOpportunity(V72HcogOpportunity o)
        {
            if(o==null)return;
            bool handled=false,selected=false; double mean=0,lcb=0,hold=180;
            if(EnableV74EmbeddedPolicy)
                V74EmbeddedScore(o,ref handled,ref selected,ref mean,ref lcb,ref hold);
            if(handled)
            {
                o.HcapQ=mean;o.HcapLcb=lcb;o.HcapHoldBars=Math.Max(1,hold);o.HcapSelected=selected;
                Print("[V74-EMBEDDED-POLICY] id={0} setupHash={1} family={2} lane={3} mean={4:F9} lcb={5:F9} holdBars={6:F3} selected={7}",
                    o.Id,V74SetupHash(o.SetupKey),o.Family,o.Lane,mean,lcb,o.HcapHoldBars,selected);
                return;
            }
            V74ExternalPolicyScoreOpportunity(o);
        }

        private void V74ExternalPolicyScoreOpportunity(V72HcogOpportunity o)
        {
            if(o==null) return;
            V74EnsurePolicyParsed();
            string h=V74SetupHash(o.SetupKey);
            double u=0,hold=180;
            _v74Utility.TryGetValue(h,out u);
            if(!_v74HoldBars.TryGetValue(h,out hold)) hold=180;
            o.HcapQ=u;
            o.HcapLcb=u;
            o.HcapHoldBars=Math.Max(1,hold);
            o.HcapSelected=_v74AllowedHashes.Contains(h);
            string pk;
            o.V74LiveProtectionKey=_v74Protection.TryGetValue(h,out pk)?pk:"NONE";
            Print("[V74-POLICY-SCORE] id={0} setupHash={1} family={2} lane={3} utility={4:F9} holdBars={5:F3} selected={6} protection={7}",
                o.Id,h,o.Family,o.Lane,u,o.HcapHoldBars,o.HcapSelected,o.V74LiveProtectionKey);
        }

        private List<PatternSignal> V73BuildOpportunityPool(int m15Index,int defaultLimit)
        {
            var all=new List<PatternSignal>();
            double atr=Atr(_m15Bars,14,m15Index);
            if(atr<=0)return all;

            // Supply reconstruction only. All family identity / Fibonacci ratio / PRZ
            // contracts stay inside the frozen V71 matcher. V73 only broadens the
            // confirmed-pivot topology (depths 2..8) before canonical de-duplication.
            foreach(int depth in _v73ResearchSwingDepths)
            {
                var pivots=BuildConfirmedPivots(_m15Bars,m15Index,M15SwingLookback,depth);
                if(pivots.Count<5)continue;

                for(int dPos=Math.Max(4,pivots.Count-24);dPos<pivots.Count;dPos++)
                {
                    var d=pivots[dPos];
                    if(m15Index-d.Index>10)continue;

                    int c0=Math.Max(3,dPos-5);
                    for(int cPos=c0;cPos<dPos;cPos++)
                    {
                        if(!V71SparseLegInsideEnvelope(pivots,cPos,dPos))continue;
                        int b0=Math.Max(2,cPos-5);
                        for(int bPos=b0;bPos<cPos;bPos++)
                        {
                            if(!V71SparseLegInsideEnvelope(pivots,bPos,cPos))continue;
                            int a0=Math.Max(1,bPos-5);
                            for(int aPos=a0;aPos<bPos;aPos++)
                            {
                                if(!V71SparseLegInsideEnvelope(pivots,aPos,bPos))continue;
                                int x0=Math.Max(0,aPos-5);
                                for(int xPos=x0;xPos<aPos;xPos++)
                                {
                                    if(dPos-xPos>16||!V71SparseLegInsideEnvelope(pivots,xPos,aPos))continue;
                                    var x=pivots[xPos];var a=pivots[aPos];var b=pivots[bPos];var c=pivots[cPos];

                                    foreach(var profile in _profiles)
                                    {
                                        V73FnearCount(profile.Name, "PIVOT_TOPOLOGY");
                                        string rejectReason;
                                        if(!V71ExpansionPrimaryContractPass(profile,x,a,b,c,d,atr,out rejectReason))
                                        {
                                            if (EnableV73FnearResearch) V73FnearCount(profile.Name, "PRIMARY_" + rejectReason);
                                            continue;
                                        }
                                        V73FnearCount(profile.Name, "PRIMARY_CONTRACT_PASS");

                                        PatternSignal sig;
                                        if(!TryMatchProfile(profile,x,a,b,c,d,atr,_m15Bars.OpenTimes[d.Index],"M15",depth,out sig,false))
                                        {
                                            V73FnearCount(profile.Name, "MATCH_REJECT");
                                            continue;
                                        }
                                        V73FnearCount(profile.Name, "MATCHED_GEOMETRY_PRZ");
                                        if(m15Index-d.Index>Math.Max(2,profile.MaxAgeM15Bars))
                                            continue;
                                        V73FnearCount(profile.Name, "COMPLETION_AGE_PASS");
                                        all.Add(sig);
                                    }
                                }
                            }
                        }
                    }
                }
            }

            if (EnableV73FnearResearch)
                return V73FnearSelect(all, Math.Max(128, Math.Min(1024, defaultLimit * 8)));

            // Preserve family interpretation first, then canonicalize exact geometry.
            // No PnL, year, route profitability or capital availability enters this pool.
            var familyNative=all
                .GroupBy(x=>V71FamilyKey(x.PatternName)+"|"+BuildSetupGeometryKey(x)+"|"+x.PivotScale)
                .Select(g=>g.OrderByDescending(x=>x.Confidence).ThenByDescending(x=>x.GeometryQuality).First())
                .OrderByDescending(x=>x.Confidence).ThenByDescending(x=>x.GeometryQuality).ToList();

            foreach(var signal in familyNative)
                signal.ResearchRole=V71AbcdResearchRole(signal,familyNative);

            int budget = Math.Max(128, Math.Min(1024, defaultLimit * 8));
            V73RecordFamilySelection(familyNative, false);
            // Refuse research-mode selection changes if an expansion alpha
            // could allocate any capital. Protected V51 core remains untouched.
            if (EnableV73EventFirstResearch && EnableV71ExpansionExecution)
            {
                Print("[V73-EVENT-FIRST-BLOCKED] reason=CAPITAL_EXECUTION_ENABLED");
                return new List<PatternSignal>();
            }
            var selected = EnableV73EventFirstResearch
                ? V73ChooseEventFirst(familyNative, budget)
                : familyNative.Take(budget).ToList();
            V73RecordFamilySelection(selected, true);
            return selected;
        }

        private void V73PrintUniverseSummary()
        {
            if(!EnableV73OpportunityUniverse)return;
            Print("[V73-UNIVERSE-SUMMARY] swingDepths=1,2,3,4,5,6,7,8,9,10,11,12 independentDetected={0} przTouched={1} causalProofs={2} closedOutcomes={3} abcdPrimitive={4} coreOverlapObserved={5} capitalExecutionUsed=False",
                _v72HcogDetected,_v72HcogPrzTouched,_v72HcogProofs,_v72HcogClosed,_v72HcogAbcdPrimitive,_v72HcogCoreOverlapAtEntry);
            Print("[V73-EVENT-FIRST-SUMMARY] enabled={0} rawEvents={1} selectedEvents={2} capitalExecutionUsed=False",
                EnableV73EventFirstResearch, _v73RawEvents.Count, _v73SelectedEvents.Count);
            foreach (var family in _profiles.Select(p => V71FamilyKey(p.Name)).Distinct().OrderBy(s => s))
            {
                int raw, chosen;
                _v73RawFamilyCounts.TryGetValue(family, out raw);
                _v73SelectedFamilyCounts.TryGetValue(family, out chosen);
                Print("[V73-FAMILY-SELECTION] family={0} rawUniqueEventHypotheses={1} selectedUniqueEventHypotheses={2}",
                    family, raw, chosen);
            }
            foreach (var kv in _v73CoreTerminalReasons.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                string[] parts = kv.Key.Split('|');
                if (parts.Length != 3) continue;
                Print("[V73-CORE-TERMINAL] family={0} stage={1} reason={2} count={3}",
                    parts[0], parts[1], parts[2], kv.Value);
            }
        }
    }
}
