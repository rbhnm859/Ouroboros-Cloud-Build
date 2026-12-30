using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using cAlgo.API;

namespace cAlgo.Robots
{
    public partial class HarmonyBotV71
    {
        // V74-R18 research-only execution-semantic outcome engine.
        // It never places/cancels/modifies an order. It shadows legal V74 actions after
        // completed-bar admission and resolves them on chronological server ticks.
        private sealed class V74R18OutcomeTracker
        {
            public string Key;
            public string FnearEvent;
            public DateTime FnearBarClose;
            public double FillNetRr, FnearBid, FnearAsk;
            public string Setup;
            public string Family;
            public string Source;
            public string Route;
            public TradeDirection Direction;
            public DateTime DecisionUtc;
            public DateTime DeadlineUtc;
            public double PlannedEntry;
            public double FillPrice;
            public double Stop;
            public double Target;
            public double Risk;
            public double PlannedNetRr;
            public double EntrySpreadPips;
            public bool MinCapitalFeasible;
            public bool Resolved;
        }

        // Lifetime keys preserve exact once-per-action semantics. Only live actions
        // stay in the tick hot path (the former ever-growing dictionary was O(history)
        // for every server tick and could stall a late-year research window).
        private readonly HashSet<string> _v74R18Seen =
            new HashSet<string>(StringComparer.Ordinal);
        private readonly List<V74R18OutcomeTracker> _v74R18Active =
            new List<V74R18OutcomeTracker>();
        private int _v74R18Registered;
        private int _v74R18Resolved;
        private int _v74R18NoFill;
        private int _v74R18Censored;
        private int _v74R18Divergence;

        private static string V74R18OutcomeKey(string setup,string source,string route)
            => (setup??"")+"|"+(source??"")+"|"+(route??"");

        private DateTime V74R18DecisionUtc(int i)
        {
            if(i<0||i>=_m1Bars.Count)return Server.Time.ToUniversalTime();
            return DateTime.SpecifyKind(_m1Bars.OpenTimes[i],DateTimeKind.Utc).AddMinutes(1);
        }

        private double V74R18ExitPrice(TradeDirection direction)
            => direction==TradeDirection.Buy?_symbol.Bid:_symbol.Ask;

        private double V74R18EntryPrice(TradeDirection direction)
            => direction==TradeDirection.Buy?_symbol.Ask:_symbol.Bid;

        private double V74R18ExtraCostPips()
            => Math.Max(0.0,RoundTurnCommissionPips)+Math.Max(0.0,SlippageStressPips);

        private bool V74R18GeometryValid(TradeDirection d,double entry,double stop,double target)
        {
            if(!(double.IsFinite(entry)&&double.IsFinite(stop)&&double.IsFinite(target)))return false;
            return d==TradeDirection.Buy
                ? stop+_symbol.TickSize<entry&&entry+_symbol.TickSize<target
                : target+_symbol.TickSize<entry&&entry+_symbol.TickSize<stop;
        }

        private void V74R18Emit(V74R18OutcomeTracker t,string cause,double exitPx,DateTime utc,bool executed)
        {
            if(t==null||t.Resolved)return;
            t.Resolved=true;
            _v74R18Resolved++;

            double riskPips=PriceToPips(Math.Max(_symbol.PipSize,t.Risk));
            double grossR=0.0,netR=0.0;
            if(executed)
            {
                grossR=(t.Direction==TradeDirection.Buy?exitPx-t.FillPrice:t.FillPrice-exitPx)/Math.Max(_symbol.PipSize,t.Risk);
                netR=grossR-V74R18ExtraCostPips()/Math.Max(1e-9,riskPips);
            }
            else _v74R18NoFill++;
            if(cause=="CENSORED")_v74R18Censored++;
            if(cause=="RUNTIME_DIVERGENCE")_v74R18Divergence++;

            if (t.FnearEvent != null)
            {
                double cost = PipsToPrice(V74R18ExtraCostPips());
                bool settled = executed && cause != "CENSORED" && cause != "AMBIGUOUS" && cause != "RUNTIME_DIVERGENCE";
                double move = t.Direction == TradeDirection.Buy ? exitPx - t.FillPrice : t.FillPrice - exitPx;
                string result = settled ? ((move - cost) / (t.Risk + cost)).ToString("R", CultureInfo.InvariantCulture) : "NA";
                FnearEvidence(FormattableString.Invariant($"[FNEAR-OUTCOME] event={t.FnearEvent} hypothesis={t.Setup} action={t.Key} family={t.Family} source={t.Source} route={t.Route} dir={t.Direction} bar_close={t.FnearBarClose:o} decision={t.DecisionUtc:o} exit={utc:o} expiry={t.DeadlineUtc:o} cause={cause} executed={executed} bid={t.FnearBid:R} ask={t.FnearAsk:R} exit_bid={_symbol.Bid:R} exit_ask={_symbol.Ask:R} entry_spread_pips={t.EntrySpreadPips:R} commission_pips={Math.Max(0, RoundTurnCommissionPips):R} slippage_pips={Math.Max(0, SlippageStressPips):R} pip_size={_symbol.PipSize:R} planned_entry={t.PlannedEntry:R} executable_quote={t.FillPrice:R} stop={t.Stop:R} target={t.Target:R} exit_px={exitPx:R} cost={cost:R} net_r={result} fill_rr={t.FillNetRr:R} min_cap_proxy={t.MinCapitalFeasible}"));
                V73FnearCount(t.Family, cause);
                return;
            }

            V74R15ResearchPrint(
                "[V74-R18-OUTCOME] schema=V74_R18_OUTCOME_V1 setup={0} family={1} source={2} route={3} dir={4} decision={5} exit={6} cause={7} executed={8} planned_entry={9} fill={10} stop={11} target={12} exit_px={13} risk={14} gross_r={15} net_r={16} planned_rr={17} entry_spread_pips={18} extra_cost_pips={19} min_cap_feasible={20}",
                t.Setup,t.Family,t.Source,t.Route,t.Direction==TradeDirection.Buy?"BUY":"SELL",
                t.DecisionUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ",CultureInfo.InvariantCulture),
                utc.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ",CultureInfo.InvariantCulture),
                cause,executed?"true":"false",
                t.PlannedEntry.ToString("R",CultureInfo.InvariantCulture),
                t.FillPrice.ToString("R",CultureInfo.InvariantCulture),
                t.Stop.ToString("R",CultureInfo.InvariantCulture),
                t.Target.ToString("R",CultureInfo.InvariantCulture),
                exitPx.ToString("R",CultureInfo.InvariantCulture),
                t.Risk.ToString("R",CultureInfo.InvariantCulture),
                grossR.ToString("R",CultureInfo.InvariantCulture),
                netR.ToString("R",CultureInfo.InvariantCulture),
                t.PlannedNetRr.ToString("R",CultureInfo.InvariantCulture),
                t.EntrySpreadPips.ToString("R",CultureInfo.InvariantCulture),
                V74R18ExtraCostPips().ToString("R",CultureInfo.InvariantCulture),
                t.MinCapitalFeasible?"true":"false");
        }

        private void V74R18Register(V72HcogOpportunity o,int i,string source,string route,
            TradeDirection direction,double plannedEntry,double stop,double target,double plannedRisk,double plannedNetRr)
        {
            if(!EnableV74R18OutcomeResearch||o==null||direction==TradeDirection.Neutral)return;
            if (EnableV73FnearResearch)
            {
                V74FnearRegister(o, i, source, route, direction, plannedEntry, stop, target);
                return;
            }
            string key=V74R18OutcomeKey(o.SetupKey,source,route);
            if(!_v74R18Seen.Add(key))return;

            DateTime decision=V74R18DecisionUtc(i);
            double spreadPips=Math.Max(0.0,SpreadPips());
            double fill=V74R18EntryPrice(direction);
            double risk=Math.Abs(fill-stop);
            double riskPips=PriceToPips(risk);
            DateTime deadline=o.EntryUtc==default(DateTime)
                ? decision.AddMinutes(180)
                : o.EntryUtc.ToUniversalTime().AddMinutes(180);
            if(o.OverallExpiryUtc!=default(DateTime)&&o.OverallExpiryUtc.ToUniversalTime()<deadline)
                deadline=o.OverallExpiryUtc.ToUniversalTime();

            double minRiskUsd=_symbol.VolumeInUnitsMin*_symbol.PipValue*
                (Math.Max(0.0,riskPips)+V74R18ExtraCostPips());
            bool minCapFeasible=minRiskUsd<=100.0*.01+1e-8;

            var t=new V74R18OutcomeTracker{
                Key=key,Setup=o.SetupKey,Family=o.Family,Source=source,Route=route,
                Direction=direction,DecisionUtc=decision,DeadlineUtc=deadline,
                PlannedEntry=plannedEntry,FillPrice=fill,Stop=stop,Target=target,
                Risk=risk,PlannedNetRr=plannedNetRr,EntrySpreadPips=spreadPips,
                MinCapitalFeasible=minCapFeasible
            };
            _v74R18Active.Add(t);
            _v74R18Registered++;

            if(!IsInstitutionalSession(decision)){V74R18Emit(t,"NO_FILL_SESSION",fill,decision,false);return;}
            if(spreadPips>MaxSpreadPips+1e-9){V74R18Emit(t,"NO_FILL_SPREAD",fill,decision,false);return;}
            if(!V74R18GeometryValid(direction,fill,stop,target)){V74R18Emit(t,"NO_FILL_GEOMETRY",fill,decision,false);return;}
            if(riskPips+1e-9<MinStopLossPips){V74R18Emit(t,"NO_FILL_MIN_STOP",fill,decision,false);return;}

            V74R15ResearchPrint(
                "[V74-R18-ADMISSION] schema=V74_R18_ADMISSION_V1 setup={0} family={1} source={2} route={3} dir={4} decision={5} planned_entry={6} fill={7} stop={8} target={9} risk={10} planned_rr={11} spread_pips={12} min_cap_feasible={13}",
                t.Setup,t.Family,t.Source,t.Route,direction==TradeDirection.Buy?"BUY":"SELL",
                decision.ToString("yyyy-MM-ddTHH:mm:ss.fffZ",CultureInfo.InvariantCulture),
                plannedEntry.ToString("R",CultureInfo.InvariantCulture),
                fill.ToString("R",CultureInfo.InvariantCulture),
                stop.ToString("R",CultureInfo.InvariantCulture),
                target.ToString("R",CultureInfo.InvariantCulture),
                risk.ToString("R",CultureInfo.InvariantCulture),
                plannedNetRr.ToString("R",CultureInfo.InvariantCulture),
                spreadPips.ToString("R",CultureInfo.InvariantCulture),
                minCapFeasible?"true":"false");
        }

        private void V74FnearRegister(V72HcogOpportunity opportunity, int index, string source, string route,
            TradeDirection direction, double plannedEntry, double stop, double target)
        {
            DateTime close = V74R18DecisionUtc(index);
            DateTime now = Server.Time.ToUniversalTime();
            if (close > now || close <= opportunity.DetectedUtc) return;

            string routeKey = V74R18OutcomeKey(opportunity.SetupKey, source, route);
            if (_v74R18Seen.Contains(routeKey)) return;
            DateTime expiry = opportunity.OverallExpiryUtc;
            DateTime horizon = opportunity.EntryUtc.AddMinutes(180);
            if (horizon < expiry) expiry = horizon;
            if (now >= expiry) return;
            // Confirmed proof can defer only within its original proof window.
            if (source == "CONFIRMED" && now >= opportunity.ProofExpiryUtc) return;

            double bid = _symbol.Bid, ask = _symbol.Ask;
            double fill = direction == TradeDirection.Buy ? ask : bid;
            double exitSide = direction == TradeDirection.Buy ? bid : ask;
            double spreadPips = PriceToPips(ask - bid), cost = PipsToPrice(V74R18ExtraCostPips());
            double risk = Math.Abs(fill - stop);
            double rr = V73FnearNetRr(direction == TradeDirection.Buy, fill, stop, target, cost);
            var tracker = new V74R18OutcomeTracker
            {
                Key = routeKey + "|" + close.Ticks.ToString(CultureInfo.InvariantCulture),
                Setup = opportunity.SetupKey, FnearEvent = opportunity.FnearEventId, FnearBarClose = close,
                Family = opportunity.Family, Source = source, Route = route, Direction = direction,
                DecisionUtc = now, DeadlineUtc = expiry, PlannedEntry = plannedEntry, FillPrice = fill,
                Stop = stop, Target = target, Risk = risk, FillNetRr = rr, EntrySpreadPips = spreadPips, FnearBid = bid, FnearAsk = ask,
                MinCapitalFeasible = _symbol.VolumeInUnitsMin * _symbol.PipValue * PriceToPips(risk + cost) <= 1.0 + 1e-8
            };

            bool buy = direction == TradeDirection.Buy;
            string reason = null;
            bool terminal = false;
            if (!double.IsFinite(bid) || !double.IsFinite(ask) || bid <= 0 || ask < bid)
                reason = "RUNTIME_DIVERGENCE";
            else if (buy ? exitSide <= stop || exitSide >= target : exitSide >= stop || exitSide <= target)
            {
                reason = "NO_FILL_STRUCTURE_OR_TARGET";
                terminal = true;
            }
            else if (!IsInstitutionalSession(now)) reason = "DEFER_SESSION";
            else if (spreadPips > MaxSpreadPips) reason = "DEFER_SPREAD";
            else if (!V74R18GeometryValid(direction, fill, stop, target) ||
                PriceToPips(risk) < MinStopLossPips || !(rr >= Math.Max(2.0, MinimumNetRR)))
                reason = "DEFER_PRICE";

            _v74R18Registered++;
            FnearEvidence(FormattableString.Invariant($"[FNEAR-ACTION] event={tracker.FnearEvent} hypothesis={tracker.Setup} action={tracker.Key} decision={now:o}"));
            V73FnearCount(opportunity.Family, "ACTION_ATTEMPT");
            if (reason != null)
            {
                if (terminal) _v74R18Seen.Add(routeKey);
                V74R18Emit(tracker, reason, exitSide, now, false);
                return;
            }

            _v74R18Seen.Add(routeKey);
            _v74R18Active.Add(tracker);
            V73FnearCount(opportunity.Family, "EXECUTABLE");
        }

        private void V74R18SyncOpportunity(V72HcogOpportunity o,int i,bool failureOnly=false)
        {
            if(!EnableV74R18OutcomeResearch||o==null)return;

            if (EnableV73FnearResearch && !failureOnly)
                V74R18Register(o, i, "CONFIRMED", "BOS_RETEST", o.Direction,
                    o.Entry, o.Stop, o.Target, o.RiskDistance, o.NetRr);
            if (!failureOnly)
            {
                for(int k=0;k<V74SequentialKey.Length;k++)
                    if(o.V74SequentialActive[k]&&o.V74SequentialEntryBar[k]>=0)
                        V74R18Register(o,i,"EARLY",V74SequentialKey[k],o.Direction,
                            o.V74SequentialEntry[k],o.V74SequentialStop[k],o.V74SequentialTarget[k],
                            o.V74SequentialRisk[k],o.V74SequentialNetRr[k]);

                for(int k=0;k<V74LateAuctionKey.Length;k++)
                    if(o.V74LateAuctionActive[k]&&o.V74LateAuctionEntryBar[k]>=0)
                        V74R18Register(o,i,"LATE",V74LateAuctionKey[k],o.Direction,
                            o.V74LateAuctionEntry[k],o.V74LateAuctionStop[k],o.V74LateAuctionTarget[k],
                            o.V74LateAuctionRisk[k],o.V74LateAuctionNetRr[k]);

                for(int k=0;k<V74SurvivalFreshKey.Length;k++)
                    if(o.V74SurvivalFreshActive[k]&&o.V74SurvivalFreshEntryBar[k]>=0)
                        V74R18Register(o,i,"SURVIVAL",V74SurvivalFreshKey[k],o.Direction,
                            o.V74SurvivalFreshEntry[k],o.V74SurvivalFreshStop[k],o.V74SurvivalFreshTarget[k],
                            o.V74SurvivalFreshRisk[k],o.V74SurvivalFreshNetRr[k]);

                for(int k=0;k<V74HighConvictionKey.Length;k++)
                    if(o.V74HighConvictionActive[k]&&o.V74HighConvictionEntryBar[k]>=0)
                        V74R18Register(o,i,"SURVIVAL",V74HighConvictionKey[k],o.Direction,
                            o.V74HighConvictionEntry[k],o.V74HighConvictionStop[k],o.V74HighConvictionTarget[k],
                            o.V74HighConvictionRisk[k],o.V74HighConvictionNetRr[k]);

                for(int k=0;k<V74ReactionCommitKey.Length;k++)
                    if(o.V74ReactionCommitActive[k]&&o.V74ReactionCommitEntryBar[k]>=0)
                        V74R18Register(o,i,"REACTION",V74ReactionCommitKey[k],o.Direction,
                            o.V74ReactionCommitEntry[k],o.V74ReactionCommitStop[k],o.V74ReactionCommitTarget[k],
                            o.V74ReactionCommitRisk[k],o.V74ReactionCommitNetRr[k]);

            }

            if(o.V74FailureFreshActive&&o.V74FailureEntryBar>=0)
            {
                TradeDirection d=o.Direction==TradeDirection.Buy?TradeDirection.Sell:TradeDirection.Buy;
                V74R18Register(o,i,"FAILURE","FC230",d,
                    o.V74FailureEntry,o.V74FailureStop,o.V74FailureTarget,
                    o.V74FailureRisk,o.V74FailureNetRr);
            }
        }

        private void V74R18OnTick()
        {
            if(!EnableV74R18OutcomeResearch||_symbol==null)return;
            DateTime now=Server.Time.ToUniversalTime();
            double bid=_symbol.Bid,ask=_symbol.Ask;
            // Iterate backwards so a terminal action can be removed in-place;
            // no LINQ snapshots or history-sized allocations on every tick.
            for(int j=_v74R18Active.Count-1;j>=0;j--)
            {
                var t=_v74R18Active[j];
                if(!t.Resolved&&now>t.DecisionUtc)
                {
                    double exitPx=t.Direction==TradeDirection.Buy?bid:ask;
                    if (t.FnearEvent != null)
                    {
                        bool validQuote = double.IsFinite(bid) && double.IsFinite(ask) && bid > 0 && ask >= bid;
                        bool buy = t.Direction == TradeDirection.Buy;
                        string cause = V73FnearTickTerminal(validQuote, now >= t.DeadlineUtc,
                            IsInstitutionalSession(now), buy ? bid <= t.Stop : ask >= t.Stop,
                            buy ? bid >= t.Target : ask <= t.Target);
                        if (cause != null) V74R18Emit(t, cause, exitPx, now, true);
                    }
                    else if(now>=t.DeadlineUtc)V74R18Emit(t,"TIME_EXPIRE",exitPx,now,true);
                    else if(!IsInstitutionalSession(now))V74R18Emit(t,"SESSION_EXPIRE",exitPx,now,true);
                    else
                    {
                        bool sl=t.Direction==TradeDirection.Buy?bid<=t.Stop:ask>=t.Stop;
                        bool tp=t.Direction==TradeDirection.Buy?bid>=t.Target:ask<=t.Target;
                        // Preserve loss-side tie-break on a malformed quote.
                        if(sl)V74R18Emit(t,"SL_FIRST",exitPx,now,true);
                        else if(tp)V74R18Emit(t,"TP_FIRST",exitPx,now,true);
                    }
                }
                if(t.Resolved)_v74R18Active.RemoveAt(j);
            }
        }

        private void V74R18FinalizeOpportunity(V72HcogOpportunity o,string result)
        {
            if(!EnableV74R18OutcomeResearch||o==null||EnableV73FnearResearch)return;
            string prefix=(o.SetupKey??"")+"|";
            DateTime now=Server.Time.ToUniversalTime();
            for(int j=_v74R18Active.Count-1;j>=0;j--)
            {
                var t=_v74R18Active[j];
                if(!t.Resolved&&t.Key.StartsWith(prefix,StringComparison.Ordinal))
                {
                    string cause;
                    string r=result??"";
                    if(r.Contains("180M")||r.Contains("TIMEOUT"))cause="TIME_EXPIRE";
                    else if(r.Contains("STRUCTURAL_STOP")||r.Contains("AMBIGUOUS_STOP"))cause="STRUCTURAL_INVALIDATION";
                    else if(r.Contains("CANONICAL_TARGET"))cause="PARENT_TARGET_TERMINATION";
                    else if(r.Contains("BACKTEST_END"))cause="CENSORED";
                    else cause="CENSORED";
                    V74R18Emit(t,cause,V74R18ExitPrice(t.Direction),now,true);
                }
                if(t.Resolved)_v74R18Active.RemoveAt(j);
            }
        }

        private void V74R18Seal()
        {
            if(!EnableV74R18OutcomeResearch)return;
            DateTime now=Server.Time.ToUniversalTime();
            for(int j=_v74R18Active.Count-1;j>=0;j--)
            {
                var t=_v74R18Active[j];
                if(!t.Resolved)V74R18Emit(t,"CENSORED",V74R18ExitPrice(t.Direction),now,true);
                _v74R18Active.RemoveAt(j);
            }
            V74R15ResearchPrint(
                "[V74-R18-SUMMARY] schema=V74_R18_OUTCOME_V1 registered={0} resolved={1} nofill={2} censored={3} divergence={4} burnedUsed=false validationUsed=false freshUsed=false",
                _v74R18Registered,_v74R18Resolved,_v74R18NoFill,_v74R18Censored,_v74R18Divergence);
        }
    }
}
