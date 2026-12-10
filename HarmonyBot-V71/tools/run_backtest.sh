#!/usr/bin/env bash
set -euo pipefail
: "${CTRADER_PASSWORD:?}"; : "${CTRADER_CTID:?}"; : "${CTRADER_ACCOUNT:?}"
: "${RUN_NAME:?}"; : "${START_DATE:?}"; : "${END_DATE:?}"; : "${EVAL_DATE:?}"
BALANCE="${BALANCE:-10000}"
ALGO="${ALGO:-seal/algo/HarmonyBot_V71_Protected_Champion_Core_Incremental_Alpha.algo}"
IMAGE="${CTRADER_IMAGE:-ghcr.io/spotware/ctrader-console:5.9.11}"
BACKTEST_TIMEOUT_SECONDS="${BACKTEST_TIMEOUT_SECONDS:-2700}"
mkdir -p seal/{reports,logs,data}
if [ ! -s seal/ctrader.pwd ]; then printf '%s' "$CTRADER_PASSWORD" > seal/ctrader.pwd; chmod 600 seal/ctrader.pwd; fi
docker image inspect "$IMAGE" >/dev/null 2>&1 || docker pull "$IMAGE" >/dev/null
if [ ! -s seal/accounts.json ]; then
 docker run --rm -v "$PWD/seal:/work" "$IMAGE" accounts --ctid="$CTRADER_CTID" --pwd-file=/work/ctrader.pwd > seal/accounts.json
fi
account_rc=0
ACCT=$(python3 - <<'PY'
import json,os,sys
a=json.load(open('seal/accounts.json',encoding='utf-8-sig')); e=os.environ['CTRADER_ACCOUNT'].strip()
m=next((x for x in a if str(x.get('Number',''))==e or str(x.get('Id',''))==e),None)
if not m or m.get('Broker','').lower()!='fxpro' or m.get('Live') is not False or m.get('DepositCurrency')!='USD' or int(m.get('Leverage',0))!=500:
 print("FxPro demo USD 1:500 mismatch", file=sys.stderr)
 raise SystemExit(90 if os.environ.get("V73_MTF_STRICT_ACCOUNT") == "true" else 1)
print(m['Number'])
PY
) || account_rc=$?
if (( account_rc != 0 )); then exit "$account_rc"; fi
DATA_FILE_ARGS=()
if [[ -n "${BACKTEST_DATA_FILE:-}" ]]; then
 DATA_FILE_ARGS+=(--data-file="$BACKTEST_DATA_FILE")
fi
DATA_MOUNT_ARGS=()
if [[ "${IMMUTABLE_DATA:-false}" == "true" ]]; then
 test -d seal/data || { echo "[V71-DATA-CUSTODY-FAIL] reason=MISSING_IMMUTABLE_DATA_DIR"; exit 18; }
 DATA_MOUNT_ARGS+=(-v "$PWD/seal/data:/work/data:ro")
fi
CNAME="v71-$(echo "$RUN_NAME"|tr '[:upper:]_' '[:lower:]-')-${GITHUB_RUN_ID:-local}"
HCAP_MODEL_ARGS=()
if [[ -n "${HCAP_REV_MODEL:-}" || -n "${HCAP_CONT_MODEL:-}" ]]; then
  [[ -n "${HCAP_REV_MODEL:-}" && -n "${HCAP_CONT_MODEL:-}" ]] || { echo "[HCAP-MODEL-FAIL] partial model arguments"; exit 19; }
  HCAP_MODEL_ARGS+=(--V72HcapReversalModel="$HCAP_REV_MODEL" --V72HcapContinuationModel="$HCAP_CONT_MODEL")
fi
V74_POLICY_ARGS=()
if [[ "${V74EXTERNAL:-false}" == "true" ]]; then
  [[ -n "${V74_ALLOWED_HASHES:-}" ]] || { echo "[V74-POLICY-FAIL] empty allowed hash set"; exit 21; }
  V74_POLICY_ARGS+=(--V74AllowedSetupHashes="$V74_ALLOWED_HASHES")
  [[ -z "${V74_POLICY_UTILITY:-}" ]] || V74_POLICY_ARGS+=(--V74PolicyUtility="$V74_POLICY_UTILITY")
  [[ -z "${V74_POLICY_HOLD:-}" ]] || V74_POLICY_ARGS+=(--V74PolicyHoldBars="$V74_POLICY_HOLD")
  [[ -z "${V74_POLICY_PROTECTION:-}" ]] || V74_POLICY_ARGS+=(--V74PolicyProtection="$V74_POLICY_PROTECTION")
fi
if [[ "${REQUIRE_NATIVE_EXIT:-false}" == true ]]; then
 test ! -e "seal/reports/$RUN_NAME.json" || { echo '[V71-NATIVE-EXIT] reason=STALE_REPORT'; exit 21; }
fi
docker run --name "$CNAME" -v "$PWD/seal:/work" "${DATA_MOUNT_ARGS[@]}" "$IMAGE" backtest "/work/${ALGO#seal/}"  --ctid="$CTRADER_CTID" --pwd-file=/work/ctrader.pwd --account="$ACCT" --symbol=XAUUSD --period=m1  --start="$START_DATE" --end="$END_DATE" --balance="$BALANCE" --data-mode="${BACKTEST_DATA_MODE:-m1}" --data-dir=/work/data "${DATA_FILE_ARGS[@]}" --commission=35 --spread=1  --SymbolName=XAUUSD --TradingEnabled=true --BasketRiskPercent=1.0 --AdaptiveCapitalMode=true --MinimumSupportedEquity=100  --MicroCapitalThreshold=500 --MaxDrawdownPercent=10 --DailyLossLimitPercent=3 --MaxSpreadPips=60 --RoundTurnCommissionPips=0.5  --SlippageStressPips=0.3 --MinimumNetRR=2.0 --MinStopLossPips=10 --MinFreeMarginRiskMultiple=5  --M15SwingDepth=3 --M15SwingLookback=320 --H1SwingDepth=3 --H4SwingDepth=2 --PortfolioMaxCandidates=12 --CandidateTtlM15Bars=12  --MinGeometryQuality=0.55 --MinPrzConfluence=0.55 --EnableHarmonicRobustnessGate=false --EnableRegimeContextGate=false  --EnableEnhancedM1Confirmation=false --EnableCapitalFeasibilityGate=false --EnableTransitionStateVeto=false  --EnableExhaustionEvidenceVeto=true --EnableRouteSpecificM1Veto=false  --EnableDeferredCandidateRetention=true --EnableFrequencyAgingPriority=true --CandidateAgeRankBoost=0.08  --EnableStructuredRecallExpansion=true --RecallMinGeometry=0.72 --RecallMinPrz=0.72 --RecallMinConfidence=0.68  --EnableCanonicalSetupIdentity=true --EnableCanonicalStandardCoordinates=true --EnableIndependentPivotGraph=true  --EnableTransitionProofGate=true --EnableM1RescueLane=false --M1RescueMaxBars=3 --EnableDiversityScheduler=true  --EnableScaleRouteAdmission=true --EnableM1TemporalRescue=false --EnableArmedExecutionGrace=false --ArmedGraceMinutes=90  --EnablePreExecutionGridRevalidation=false --EnablePersistentArmedQueue=false --EnableEventDrivenSerialHandoff=false  --EnablePatternNativeM1Expansion=false --PatternNativeM1MaxBars=4 --EnableOpportunityDecayRanking=false --ParkedHardLifetimeMinutes=180  --EnableFamilyNativeConversion=false --EnableFamilyNativeObservation=true --EnableCanonicalFamilyContracts=true  --EnableFamilyCompletionContract=true --FamilyConfirmationWindowBars=6 --EnableGridSpanSemanticV2=true  --EnableStructuralInvalidationV2=true --EnableFamilyNativeJointGeometry=true --EnableFamilyNativeExecutionCorridor=true  --EnableEntryAnchorForensics=true  --EnableV71ExpansionShadow="${EXPSHADOW:-false}" --EnableV71ExpansionExecution="${EXPEXEC:-false}"  --EnableV71ExpansionGrid="${EXPGRID:-false}" --EnableV71ExpansionAdaptiveRisk="${EXPADAPRISK:-false}"  --V71ExpansionRiskPercent="${EXPRISK:-1.0}" --EnableV72BifurcationAlpha="${V72BIFURCATION:-false}" --EnableV72FamilyNativeCausalAlpha="${V72FAMILYNATIVE:-false}" --EnableV72FailureAuctionCausalAlpha="${V72FAILUREAUCTION:-false}" --EnableV72HcogAlpha="${V72HCOG:-false}" --EnableV72HcapAlpha="${V72HCAP:-false}" --V72HcapLcbZ=1.645 "${HCAP_MODEL_ARGS[@]}" --EnableV73OpportunityUniverse="${V73UNIVERSE:-false}" --EnableV73EventFirstResearch="${V73EVENTFIRST:-false}" --EnableV74R17TickResearch="${V74R17TICK:-false}" --EnableV74R18OutcomeResearch="${V74R18OUTCOME:-false}" --EnableV74ExternalPolicy="${V74EXTERNAL:-false}" --EnableV74EmbeddedPolicy="${V74EMBEDDED:-false}" "${V74_POLICY_ARGS[@]}" --V71ExpansionMaxCandidates=24 --V71ExpansionTtlM15Bars=16  --V71ExpansionShadowHorizonM1Bars=180  --GridCancelMfeR=0.50 --NoMfeProofR=0.15 --NoMfeKillR=0.80 --NoMfeMinAgeMinutes=3  --BreakEvenTriggerR=1.0 --BreakEvenLockR=0.10 --TrailTriggerR=1.50 --TrailDistanceR=0.75  --EvaluationStartUtcIso="$EVAL_DATE" --report="/work/reports/$RUN_NAME.html" --report-json="/work/reports/$RUN_NAME.json" --exit-on-stop  > "seal/logs/$RUN_NAME.log" 2>&1 &
PID=$!; DONE=0; CLEANED=0
cleanup() {
 if [ "$CLEANED" = 1 ]; then return 0; fi
 CLEANED=1
 docker stop --time 3 "$CNAME" >/dev/null 2>&1 || true
 docker rm -f "$CNAME" >/dev/null 2>&1 || true
 kill "$PID" >/dev/null 2>&1 || true
 wait "$PID" 2>/dev/null || true
}
trap 'cleanup; exit 143' TERM INT
trap cleanup EXIT
echo "[V71-WATCHDOG] run=$RUN_NAME pid=$PID timeoutSeconds=$BACKTEST_TIMEOUT_SECONDS"
if [[ "${REQUIRE_NATIVE_EXIT:-false}" == true ]]; then
 deadline=$((SECONDS + BACKTEST_TIMEOUT_SECONDS))
 while kill -0 "$PID" 2>/dev/null; do
   if (( SECONDS >= deadline )); then
     echo '[V71-NATIVE-EXIT] reason=TIMEOUT'
     exit 124
   fi
   sleep 1
 done
 native_rc=0
 wait "$PID" || native_rc=$?
 echo "[V71-NATIVE-EXIT] code=$native_rc"
 if (( native_rc != 0 )); then exit "$native_rc"; fi
 container_state=$(docker inspect --format '{{.State.Status}} {{.State.ExitCode}} {{.State.OOMKilled}}' "$CNAME")
 if [[ "$container_state" != 'exited 0 false' ]]; then
   echo '[V71-NATIVE-EXIT] reason=UNEXPECTED_CONTAINER_STATE'
   exit 22
 fi
else
 for ((i=0;i<BACKTEST_TIMEOUT_SECONDS;i+=5)); do
  if (( i % 60 == 0 )); then echo "[V71-WATCHDOG] run=$RUN_NAME elapsedSeconds=$i status=running"; fi
  if test -s "seal/reports/$RUN_NAME.json" && python3 - <<PY
 import json
 m=json.load(open("seal/reports/$RUN_NAME.json",encoding="utf-8-sig")).get("main",{})
 raise SystemExit(0 if "endingEquity" in m and "netProfit" in m else 1)
PY
  then DONE=1; sleep "${REPORT_FLUSH_GRACE_SECONDS:-8}"; break; fi
  if ! kill -0 "$PID" 2>/dev/null; then break; fi
  sleep 5
 done
 test "$DONE" = 1 || { echo "[V71-WATCHDOG-FAIL] run=$RUN_NAME"; tail -400 "seal/logs/$RUN_NAME.log" || true; exit 20; }
fi

if [[ "${V73UNIVERSE:-false}" == "true" ]]; then
 # No credentials are inspected: list only the named relative sandbox evidence.
 docker export "$CNAME" | tar -tf - > seal/r15-container-paths.txt
 mapfile -t R15_PATHS < <(python3 - <<'PYPATH'
from pathlib import Path
for line in Path('seal/r15-container-paths.txt').read_text().splitlines():
 if line.rsplit('/',1)[-1]=='V74_R15_EVIDENCE.log':print(line)
PYPATH
 )
 [[ "${#R15_PATHS[@]}" == 1 ]] || { echo "[R15-SIDECAR-FAIL] count=${#R15_PATHS[@]}"; exit 52; }
 docker cp "$CNAME:/${R15_PATHS[0]}" "seal/logs/$RUN_NAME-R15.log"
 test -s "seal/logs/$RUN_NAME-R15.log"
 python3 - "seal/logs/$RUN_NAME-R15.log" <<'PYSEAL'
from pathlib import Path
import sys
with Path(sys.argv[1]).open() as f:
 valid=any(line.startswith('[V74-R15-EVIDENCE-END] schema=V74_R15_EVIDENCE_V3 ') for line in f)
if not valid:raise SystemExit('R15 sidecar missing END seal')
PYSEAL
 sha256sum "seal/logs/$RUN_NAME-R15.log" > "seal/logs/$RUN_NAME-R15.sha256"
 rm seal/r15-container-paths.txt
 echo "[R15-SIDECAR] sealed=true"
fi
cleanup
trap - EXIT
echo "[V71-WATCHDOG] run=$RUN_NAME status=complete"
