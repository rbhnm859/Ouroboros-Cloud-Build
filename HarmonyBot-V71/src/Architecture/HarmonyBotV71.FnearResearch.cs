using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using cAlgo.API;

namespace cAlgo.Robots
{
    public partial class HarmonyBotV71
    {
        [Parameter("V73 FNEAR No-Capital Research", DefaultValue = false)]
        public bool EnableV73FnearResearch { get; set; }

        [Parameter("FNEAR Debug Evidence File (Backtest Only)", DefaultValue = false)]
        public bool EnableFnearDebugEvidence { get; set; }

        private StreamWriter _fnearDebugWriter;
        private void FnearDebugOpen()
        {
            if (!EnableFnearDebugEvidence) return;
            if (!IsBacktesting || !EnableV73FnearResearch || TradingEnabled)
                throw new InvalidOperationException("Debug evidence requires no-capital backtest");
            _fnearDebugWriter = new StreamWriter("fnear-oof-debug-v1.log", false, new System.Text.UTF8Encoding(false), 65536);
        }

        private void FnearEvidence(string message)
        {
            if (_fnearDebugWriter == null) Print(message);
            else _fnearDebugWriter.WriteLine(message);
        }

        private void FnearEvidence(string format, params object[] args)
            => FnearEvidence(string.Format(CultureInfo.InvariantCulture, format, args));

        private void FnearDebugClose()
        {
            _fnearDebugWriter?.Dispose();
            _fnearDebugWriter = null;
        }

        private bool _fnearStarted;
        private int _fnearErrors, _fnearTerminals, _fnearBars;
        private DateTime _fnearFirstBar, _fnearLastBar;
        private readonly HashSet<string> _fnearTerminalEvents = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, DateTime> _fnearEventObserved = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        private readonly HashSet<string> _fnearHypotheses = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _fnearPrimary = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, long> _fnearFunnel = new Dictionary<string, long>(StringComparer.Ordinal);

        private void V73FnearCount(string family, string stage)
        {
            if (!EnableV73FnearResearch) return;
            string key = V71FamilyKey(family) + " " + stage;
            _fnearFunnel.TryGetValue(key, out long count);
            _fnearFunnel[key] = count + 1;
        }

        private string V73FnearTick(double price)
            => Math.Round(price / _symbol.TickSize, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);

        private string V73FnearEventKey(PatternSignal signal)
            => signal.Direction + "|" + signal.CompletionTime.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture) +
                "|" + V73FnearTick(signal.D.Price);

        private string V73FnearHypothesisKey(PatternSignal signal)
        {
            string PivotKey(PivotPoint pivot) => _m15Bars.OpenTimes[pivot.Index].Ticks.ToString(CultureInfo.InvariantCulture)
                + ":" + V73FnearTick(pivot.Price);
            return V73FnearEventKey(signal) + "|" + V71FamilyKey(signal.PatternName) + "|" +
                string.Join("|", new[] { signal.X, signal.A, signal.B, signal.C, signal.D }.Select(PivotKey));
        }

        private List<PatternSignal> V73FnearSelect(List<PatternSignal> all, int budget)
        {
            var result = new List<PatternSignal>();
            foreach (var group in all.Where(V71ExpansionIntegrity)
                .GroupBy(V73FnearEventKey, StringComparer.Ordinal)
                .OrderBy(g => g.First().CompletionTime).ThenBy(g => g.Key, StringComparer.Ordinal))
            {
                var hypotheses = group.GroupBy(V73FnearHypothesisKey, StringComparer.Ordinal)
                    .Where(g => !_fnearHypotheses.Contains(g.Key))
                    .OrderBy(g => g.Key, StringComparer.Ordinal)
                    .Select(g => g.OrderBy(s => s.PivotScale).First()).ToList();
                if (hypotheses.Count <= budget - result.Count)
                    result.AddRange(hypotheses);
                else
                    foreach (var signal in hypotheses)
                        V73FnearCount(signal.PatternName, "BAR_HYPOTHESIS_BUDGET");
            }
            return result;
        }

        private void V73FnearOnBar()
        {
            DateTime now = Server.Time.ToUniversalTime();
            int m15 = LastClosedIndex(_m15Bars), m1 = LastClosedIndex(_m1Bars);
            int h1 = LastClosedIndex(_h1Bars), h4 = LastClosedIndex(_h4Bars);
            if (m15 < 50 || m1 < 10 || h1 < 0 || h4 < 0) return;
            if (_m15Bars.OpenTimes[m15].AddMinutes(15) > now || _m1Bars.OpenTimes[m1].AddMinutes(1) > now ||
                _h1Bars.OpenTimes[h1].AddHours(1) > now || _h4Bars.OpenTimes[h4].AddHours(4) > now)
                return;
            if (_evaluationStartUtc.HasValue && now < _evaluationStartUtc.Value) return;

            DateTime open = _m1Bars.OpenTimes[m1];
            if (open > _lastM1Closed)
            {
                _lastM1Closed = open;
                DateTime close = DateTime.SpecifyKind(open, DateTimeKind.Utc).AddMinutes(1);
                if (_fnearBars++ == 0) _fnearFirstBar = close;
                _fnearLastBar = close;
                V72HcogProcessM1(m1, close);
            }

            open = _m15Bars.OpenTimes[m15];
            if (open > _lastM15Closed)
            {
                _lastM15Closed = open;
                var pool = V73BuildOpportunityPool(m15, 128);
                if (pool.Count > 0)
                    V72HcogTrackRawPool(pool, GetActiveHarmonicState(_h4Bars, H4SwingDepth, 220, 3),
                        GetActiveHarmonicState(_h1Bars, H1SwingDepth, 260, 4), BuildRegimeSnapshot());
            }
        }

        private void V73FnearTrack(IEnumerable<PatternSignal> pool, HarmonicState h4, HarmonicState h1, RegimeSnapshot regime)
        {
            DateTime now = Server.Time.ToUniversalTime();
            var liveEvents = new HashSet<string>(_v72Hcog.Values
                .Where(o => o.Active && !o.V74FailureObserved && o.OverallExpiryUtc > now &&
                    (o.State == V72HcogState.WAIT_PRZ || o.State == V72HcogState.ACTIVE || o.ProofExpiryUtc > now))
                .Select(o => o.FnearEventId), StringComparer.Ordinal);
            foreach (var group in pool.GroupBy(V73FnearEventKey, StringComparer.Ordinal))
            {
                var signals = group.ToList();
                var families = signals.Select(s => V71FamilyKey(s.PatternName)).Distinct().ToArray();
                bool known = _fnearEventObserved.TryGetValue(group.Key, out DateTime firstSeen);
                if (known && (_fnearTerminalEvents.Contains(group.Key) || !liveEvents.Contains(group.Key)))
                {
                    _fnearTerminalEvents.Add(group.Key);
                    foreach (var signal in signals) V73FnearCount(signal.PatternName, "EVENT_TERMINAL_REJECT");
                    continue;
                }
                if (!known)
                {
                    firstSeen = now;
                    _fnearEventObserved.Add(group.Key, firstSeen);
                }
                if (!_fnearPrimary.TryGetValue(group.Key, out string primary))
                {
                    primary = V71FamilyKey(V72HcogSelectPrimary(signals).PatternName);
                    _fnearPrimary.Add(group.Key, primary);
                }

                foreach (var signal in signals)
                {
                    string hypothesis = V73FnearHypothesisKey(signal);
                    string family = V71FamilyKey(signal.PatternName);
                    DateTime expiry = firstSeen.AddMinutes(15.0 * Math.Max(2, Math.Min(V71ExpansionTtlM15Bars, signal.Profile.MaxAgeM15Bars)));
                    if (now >= expiry)
                    {
                        V73FnearCount(family, "HYPOTHESIS_EXPIRY_REJECT");
                        continue;
                    }
                    if (!_fnearHypotheses.Add(hypothesis)) continue;
                    var opportunity = new V72HcogOpportunity
                    {
                        Id = "FNEAR-" + (++_v72HcogSeq).ToString("D7", CultureInfo.InvariantCulture),
                        SetupKey = hypothesis, FnearEventId = group.Key, Signal = signal, Family = family,
                        Hypotheses = string.Join(",", families), Conflict = ClassifyMtfConflict(signal.Direction, h4, h1),
                        Regime = regime, State = V72HcogState.WAIT_PRZ, DetectedUtc = now,
                        OverallExpiryUtc = expiry,
                        Direction = signal.Direction, StandaloneAbcd = family == "ABCD",
                        HasAbcdConfluence = families.Contains("ABCD"), HypothesisCount = signals.Count,
                        FamilyCount = families.Length, ParentFamilyCount = families.Count(f => f != "ABCD"),
                        MeanGeometryQuality = signals.Average(s => s.GeometryQuality),
                        GeometryQualityRange = signals.Max(s => s.GeometryQuality) - signals.Min(s => s.GeometryQuality),
                        MeanPrzConfluence = signals.Average(s => s.PrzConfluence), MeanConfidence = signals.Average(s => s.Confidence),
                        Lane = "HCOG_PENDING"
                    };
                    _v72Hcog.Add(opportunity.Id, opportunity);
                    V73FnearCount(family, "REGISTERED");
                    FnearEvidence(FormattableString.Invariant($"[FNEAR-HYPOTHESIS] event={group.Key} legacy_event={V73EventIdentityKey(signal)} hypothesis={hypothesis} primary={primary} family={family} event_at={DateTime.SpecifyKind(signal.CompletionTime, DateTimeKind.Utc):o} first_seen={firstSeen:o} observed_at={now:o} available_at={now:o} expiry={opportunity.OverallExpiryUtc:o} d={signal.D.Price:R} prz_low={signal.PrzLow:R} prz_high={signal.PrzHigh:R} invalidation={signal.StructuralInvalidation:R}"));
                }
            }
        }

        private void V73FnearProcessM1(int index, DateTime close)
        {
            DateTime now = Server.Time.ToUniversalTime();
            foreach (var opportunity in _v72Hcog.Values.ToList())
            {
                if (close <= opportunity.DetectedUtc) continue;
                if (now >= opportunity.OverallExpiryUtc)
                {
                    V73FnearRetire(opportunity, "TIME_EXPIRE");
                    continue;
                }

                if (opportunity.State == V72HcogState.ACTIVE)
                {
                    V72HcogProcessActive(index, close, opportunity);
                    if (!opportunity.Active) V73FnearRetire(opportunity, opportunity.Result);
                    continue;
                }

                if (V72HcogStructuralBreak(index, opportunity.Signal))
                {
                    V73FnearRetire(opportunity, "STRUCTURAL_INVALIDATION");
                    continue;
                }

                if (opportunity.State == V72HcogState.WAIT_PRZ)
                {
                    if (!BarTouchesPrz(index, opportunity.Signal)) continue;
                    opportunity.PrzTouchUtc = close;
                    opportunity.ProofExpiryUtc = V72NextM15Boundary(close).AddMinutes(15);
                    if (opportunity.ProofExpiryUtc > opportunity.OverallExpiryUtc)
                        opportunity.ProofExpiryUtc = opportunity.OverallExpiryUtc;
                    opportunity.LiquidityExtreme = opportunity.Direction == TradeDirection.Buy
                        ? _m1Bars.LowPrices[index] : _m1Bars.HighPrices[index];
                    opportunity.LastStageUtc = close;
                    opportunity.State = V72HcogState.WAIT_LIQUIDITY;
                    V73FnearCount(opportunity.Family, "PRZ_TOUCH");
                    continue;
                }

                if (now >= opportunity.ProofExpiryUtc)
                {
                    V73FnearRetire(opportunity, "PROOF_EXPIRE");
                    continue;
                }

                V72HcogProcessProof(index, close, opportunity);
                if (opportunity.State == V72HcogState.ACTIVE)
                    V74R18SyncOpportunity(opportunity, index);
            }
        }

        private void V73FnearRetire(V72HcogOpportunity opportunity, string reason)
        {
            if (!_v72Hcog.Remove(opportunity.Id)) throw new InvalidOperationException("duplicate hypothesis terminal");
            opportunity.Active = false;
            _fnearTerminals++;
            V73FnearCount(opportunity.Family, reason);
            FnearEvidence("[FNEAR-TERMINAL] event={0} hypothesis={1} family={2} stage={3} reason={4} utc={5:o}",
                opportunity.FnearEventId, opportunity.SetupKey, opportunity.Family, opportunity.State, reason, Server.Time.ToUniversalTime());
        }

        private void V73FnearSeal()
        {
            foreach (var opportunity in _v72Hcog.Values.ToList())
                V73FnearRetire(opportunity, "CENSORED");
            V74R18Seal();
            foreach (var stage in _fnearFunnel.OrderBy(k => k.Key, StringComparer.Ordinal))
                FnearEvidence("[FNEAR-FUNNEL] {0} count={1}", stage.Key, stage.Value);
            FnearEvidence(FormattableString.Invariant($"[FNEAR-END] events={_fnearPrimary.Count} hypotheses={_fnearHypotheses.Count} terminals={_fnearTerminals} registered={_v74R18Registered} resolved={_v74R18Resolved} nofill={_v74R18NoFill} censored={_v74R18Censored} divergence={_v74R18Divergence} errors={_fnearErrors} bars={_fnearBars} first={_fnearFirstBar:o} last={_fnearLastBar:o} capital=false"));
            FnearDebugClose();
        }
    }
}
