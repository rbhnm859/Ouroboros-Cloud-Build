# FNEAR engineering and replay contract

The first confirmed loss of hypotheses in the source is the V73 pool cutoff. Legacy confidence ordering can cut through an event. Event-First instead retains one geometry per family, then HCOG runs one primary signal per event. The recovered aggregate counts do not establish which family first loses most supply in the actual data. FNEAR records the unchanged pivot topology, primary family contract, matcher/PRZ, completion-age and budget stages. Matcher rejection remains an aggregate. Candidate tuples repeat across scans, so discovery stage counts are not unique events.

FNEAR uses the UTC completion minute and integer D-price ticks for the event ID. The log maps each event to its old decimal-price key. The hypothesis ID adds family and timestamp/price for each pivot. Its scale-independent key retains alternative geometries. The first registered batch fixes the primary label. A 1,024-hypothesis per-bar budget accepts complete groups in completion time and key order. Rejections are counted per family and can be reconsidered on later scans while the original detector age permits. No family quota or PnL enters discovery. These IDs and metrics are isolated from the official universe evaluator.

The research branch reuses M15 detection, completed H4/H1 context, strict completed M1 proof, and existing R18 route generation. An observed slot has its own PRZ, structure and original HCOG TTL. Confirmed proof can retry after a new closed M1 until the original proof expiry. Existing R18 routes can retry only while their generating route remains active, inside overall TTL and the original 180-minute bound. Structure and target conflicts prevent candidate revival. The fill uses Ask for buys, Bid for sells and the opposite side for exits. The cost includes modeled commission and slippage, with spread reflected in the quote sides. The minimum-capital field remains the old R18 minimum-volume risk proxy and needs broker margin evidence for actual capital eligibility.

The FNEAR backtest entry points exit before account event subscriptions and order routing. Turning the research flag off restores existing orchestration. The native outcome rows are hypothetical fills and carry a distinct schema. Stops, targets and expiry retain first observed passage semantics with the underlying replay data resolution. Censored or divergent rows have no usable realized R. The evaluator's MILP joins event uniqueness, single-slot intervals, minimum N, WR, MeanR and PF_R on observed resolved actions. AvgRR, LCB95, order eligibility and causal selector performance require separate evidence.

## Director replay

Use the engineering artifact's exact Control and FNEAR algo hashes. First authorize a bounded non-capital native replay on a pinned DEV Broker M1 cache and document its SHA256, prefetch controls, account and actual consumed closed Bars. R5/R6 showed shared read-only replay on the bounded July 2020 probe. The recovered outcome ZIP does not provide the sealed quote path for these new actions. The original V73 custody lock remains in effect for its own data.

Use the fixed CLI digest in V73_R6_REPLAY_CONTRACT.md. Reuse the sealed cache, same Demo configuration, XAUUSD, UTC, m1 chart and broker data mode. Start with the already diagnosed 2020-07-13 to 2020-07-14 23:59 bounded window only if its cache and replay access are approved. Use the existing fixed cost assumptions and these FNEAR overrides in the native backtest:

```text
--TradingEnabled=false --EnableV73FnearResearch=true --EnableV73OpportunityUniverse=true
--EnableV74R18OutcomeResearch=true --EnableV71ExpansionExecution=false
--EnableV74ExternalPolicy=false --EnableV74EmbeddedPolicy=false
--MinimumNetRR=2 --MaxSpreadPips=60 --MinStopLossPips=10
--RoundTurnCommissionPips=0.5 --SlippageStressPips=0.3 --V71ExpansionTtlM15Bars=16
```

Require native exit 0, FNEAR START and seal, zero order/position executions and unchanged cache SHA. Check all consumed timestamps against the authorized window and require a complete hypothesis/action result join. Preserve native log and report plus the R6 observations from the sealed cache diagnostic. Analyze the native log with `python HarmonyBot-V71/tools/v74_r18_oracle_bound.py <native-log> <output-dir> --fnear-log`. The short window establishes native behavior only. Verify the same windows, source hashes and cache custody before widening any run. PR #33 remains the separately registered fixed M15/M30 comparison. The FNEAR workflow builds and tests only. A new outcome replay for FNEAR requires Director approval and original or separately approved price data. Rollback is research switch off or the pinned Control algo.
