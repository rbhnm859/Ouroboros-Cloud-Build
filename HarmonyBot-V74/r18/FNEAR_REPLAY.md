# FNEAR engineering and replay contract

The first confirmed loss of hypotheses in the source is the V73 pool cutoff. Legacy confidence ordering can cut through an event. Event-First instead retains one geometry per family, then HCOG runs one primary signal per event. The recovered aggregate counts do not establish which family first loses most supply in the actual data. FNEAR records the unchanged pivot topology, primary family contract, matcher/PRZ, completion-age and budget stages. Matcher rejection remains an aggregate. Candidate tuples repeat across scans, so discovery stage counts are not unique events.

FNEAR uses the UTC completion minute and integer D-price ticks for the event ID. The log maps each event to its old decimal-price key. The hypothesis ID adds family and timestamp/price for each pivot. Its scale-independent key retains alternative geometries. The first registered batch fixes the primary label. A 1,024-hypothesis per-bar budget accepts complete groups in completion time and key order. Rejections are counted per family and can be reconsidered on later scans while the original detector age permits. No family quota or PnL enters discovery. These IDs and metrics are isolated from the official universe evaluator.

The research branch reuses M15 detection, completed H4/H1 context, strict completed M1 proof, and existing R18 route generation. An observed slot has its own PRZ, structure and original HCOG TTL. Confirmed proof can retry after a new closed M1 until the original proof expiry. Existing R18 routes can retry only while their generating route remains active, inside overall TTL and the original 180-minute bound. Structure and target conflicts prevent candidate revival. The fill uses Ask for buys, Bid for sells and the opposite side for exits. The cost includes modeled commission and slippage, with spread reflected in the quote sides. The minimum-capital field remains the old R18 minimum-volume risk proxy and needs broker margin evidence for actual capital eligibility.

The FNEAR backtest entry points exit before account event subscriptions and order routing. Turning the research flag off restores existing orchestration. The native outcome rows are hypothetical fills and carry a distinct schema. Stops, targets and expiry retain first observed passage semantics with the underlying replay data resolution. Censored or divergent rows have no usable realized R. The evaluator's MILP joins event uniqueness, single-slot intervals, minimum N, WR, MeanR and PF_R on observed resolved actions. AvgRR, LCB95, order eligibility and causal selector performance require separate evidence.

## Director replay

Use the engineering artifact's exact Control and FNEAR algo hashes. First authorize a bounded non-capital native replay on a pinned DEV Broker M1 cache and document its SHA256, prefetch controls, account and actual consumed closed Bars. R5/R6 showed shared read-only replay on the bounded July 2020 probe. The recovered outcome ZIP does not provide the sealed quote path for these new actions. The original V73 custody lock remains in effect for its own data.

Use the fixed CLI digest in the command below. Reuse the sealed cache, same Demo configuration, XAUUSD, UTC, m1 chart and broker data mode. Start with the already diagnosed 2020-07-13 to 2020-07-14 23:59 bounded window only if its cache and replay access are approved. Use the existing fixed cost assumptions and these FNEAR overrides in the native backtest:

```text
--TradingEnabled=false --EnableV73FnearResearch=true --EnableV73OpportunityUniverse=true
--EnableV74R18OutcomeResearch=true --EnableV71ExpansionExecution=false
--EnableV74ExternalPolicy=false --EnableV74EmbeddedPolicy=false
--MinimumNetRR=2 --MaxSpreadPips=60 --MinStopLossPips=10
--RoundTurnCommissionPips=0.5 --SlippageStressPips=0.3 --V71ExpansionTtlM15Bars=16
```

Require native exit 0, FNEAR START and seal, zero order/position executions and unchanged cache SHA. Check all consumed timestamps against the authorized window and require a complete hypothesis/action result join. Preserve native log and report plus the R6 observations from the sealed cache diagnostic. Analyze the native log with the command below. The short window establishes native behavior only. Verify the same windows, source hashes and cache custody before widening any run. PR #33 remains the separately registered fixed M15/M30 comparison. The FNEAR workflow builds and tests only. A new outcome replay for FNEAR requires Director approval and original or separately approved price data. Rollback is research switch off or the pinned Control algo.

## Evidence parity patch

For both arms, use the executable opening quote (buy Ask, sell Bid) and corresponding closing quote (buy Bid, sell Ask). With direction sign s = +1 for buy or −1 for sell, common R is `(s * (exit - fill) - C) / (s * (fill - stop) + C)`. Common fill RR uses target in place of exit. `C = (commission_pips + slippage_pips) * PipSize` using RoundTurnCommissionPips and SlippageStressPips from the identical run config. Broker bid/ask already carries spread. The CLI's account report commission is a separate capital ledger and is not added to research R. FNEAR preserves native R and verifies both quote sides, spread, cost, common R and fill RR. Control retains its raw R18 V1 values; the converter appends common R and common fill RR using the recorded executable prices and broker-verified PipSize. Report the common RR eligibility filter (≥2.0) and its exclusions alongside native admissions when comparing arms. Control V1 did not log both bid and ask per action, so full historical quote-side verification requires the new paired quote provenance. No-fill, ambiguous and censored records have no realized R in this comparison.

The terminal priority on an observation strictly after decision is invalid quote → deadline → closed session → stop → target. The stop wins a simultaneous price tie. Expiry and session close use the first eligible observed exit quote at or after the boundary; this includes gap effects. Hypothesis expiry is measured from the event's first observation under the existing family TTL. Once no hypothesis survives, discovery cannot revive the event. The seal independently reconciles each hypothesis terminal and each action registration/outcome and rejects native exceptions, divergence and incomplete evidence.

### Approved short M1 run

From the repo root, point `FNEAR_WORK` to a dedicated writable directory with `FNEAR.algo` copied from the CI artifact. Verify its SHA256 against the artifact manifest. Use `FNEAR_CACHE` for the approved sealed joint cache and `CTRADER_PWD_FILE` for the existing mounted password file. Use the same verified FxPro USD Demo 1:500 account as R6. Disable shell tracing and keep credentials and raw account output out of published evidence.

```bash
docker run --rm \
  --mount "type=bind,src=$FNEAR_WORK,dst=/work" \
  --mount "type=bind,src=$FNEAR_CACHE,dst=/cache,readonly" \
  --mount "type=bind,src=$CTRADER_PWD_FILE,dst=/password,readonly" \
  ghcr.io/spotware/ctrader-console@sha256:3a02ffe1e29d5db17f7d593c1f84813b1f1779beebe634f0c73cf973f552b75d \
  backtest /work/FNEAR.algo --ctid="$CTRADER_CTID" --pwd-file=/password --account="$CTRADER_ACCOUNT" \
  --symbol=XAUUSD --period=m1 --start="13/07/2020 00:00" --end="14/07/2020 23:59" \
  --data-mode=m1 --data-dir=/cache --balance=10000 --commission=35 --spread=1 \
  --SymbolName=XAUUSD --TradingEnabled=false --EnableV73FnearResearch=true \
  --EnableV73OpportunityUniverse=true --EnableV74R18OutcomeResearch=true \
  --EnableV71ExpansionExecution=false --EnableV74ExternalPolicy=false --EnableV74EmbeddedPolicy=false \
  --MinimumNetRR=2 --MaxSpreadPips=60 --MinStopLossPips=10 --RoundTurnCommissionPips=0.5 \
  --SlippageStressPips=0.3 --V71ExpansionTtlM15Bars=16 --EvaluationStartUtcIso=2020-07-13T00:00:00Z \
  --report-json=/work/report.json --exit-on-stop > "$FNEAR_WORK/native.log" 2>&1
rc=$?
python3 HarmonyBot-V71/tools/v74_r18_oracle_bound.py "$FNEAR_WORK/native.log" "$FNEAR_WORK/evidence" \
  --fnear-log --fnear-scope m1-short --expected-year 2020 \
  --native-exit "$rc" --native-report "$FNEAR_WORK/report.json"
```

Verify the same cache receipt before and after with R6's `probe_v73_r5.cache_receipt`. Preserve the native exit, log, report, algo/source hashes and joint-cache receipt. The parser checks actual closed M1 evidence inside the requested window; the R6 cache/observation contract covers loaded H4/H1/M15/M1 and authorized prefetch. The evaluator skips annual feasibility bounds for this fixed short window. Evidence PASS applies to the run's evidence checks.

### Tick pair after approval

Use `--data-mode=ticks` in both arms with a common approved, sealed tick cache, identical evaluation dates, warm-up, data, timeframe, account and cost setup, and separate output folders. Use Control.algo with `--EnableV73FnearResearch` omitted, `--TradingEnabled=false`, universe and R18 enabled, and the same disabled expansion/frozen policy flags. Use the above FNEAR flags for the challenger. Require zero capital executions, same consumed tick and closed bar fingerprints from the approved replay custody evidence, valid native exits and sealed logs. Use `--fnear-scope tick-short` for the fixed July check, then `--fnear-scope tick-dev --expected-year YEAR` for approved DEV non-short evaluation. A year with zero resolved eligible actions receives FAIL in the DEV feasibility layer; a completed seal does not certify full-year data coverage. Normalize Control using `python3 HarmonyBot-V71/tools/v74_r18_oracle_bound.py CONTROL_LOG OUTPUT --control-pip-size BROKER_PIP_SIZE`. Compare common R only on eligible settled actions. Native quote and path evidence for the pair remains necessary before any Tick performance claim.
