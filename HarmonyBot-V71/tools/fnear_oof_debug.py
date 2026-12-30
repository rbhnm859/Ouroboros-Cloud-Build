"""Independent OOF-only action audit. DEV evaluator remains unchanged."""
from collections import Counter, defaultdict
from datetime import datetime
from math import isclose, isfinite

OOF = {2020, 2021, 2022, 2023}
SETTLED = {"TP_FIRST", "SL_FIRST", "TIME_EXPIRE", "SESSION_EXPIRE"}


NO_FILL = {"DEFER_SESSION", "DEFER_SPREAD", "DEFER_PRICE", "NO_FILL_STRUCTURE_OR_TARGET", "CANCELLED"}
UNRESOLVED = {"CENSORED", "AMBIGUOUS"}
ERRORS = ("[FNEAR-ERROR]", "[FNEAR-BLOCKED]", "[V51-FATAL]", "crashed in on")


def utc(value):
    t = datetime.fromisoformat(value.replace("Z", "+00:00"))
    if t.tzinfo is None or t.utcoffset().total_seconds() != 0:
        raise ValueError("expected UTC evidence")
    return t


def fields(payload):
    pairs = [field.split("=", 1) for field in payload.split() if "=" in field]
    row = dict(pairs)
    if len(row) != len(pairs):
        raise ValueError("duplicate evidence field")
    return row


def common_r(direction, fill, stop, exit_px, cost):
    """Cost-inclusive initial risk; spread is already in executable quotes."""
    if direction not in {"BUY", "SELL"} or not all(map(isfinite, (fill, stop, exit_px, cost))):
        raise ValueError("invalid common R inputs")
    sign = 1 if direction == "BUY" else -1
    risk = sign * (fill - stop)
    if risk <= 0 or cost < 0:
        raise ValueError("invalid executable risk or cost")
    return (sign * (exit_px - fill) - cost) / (risk + cost)


def read_oof_fnear(lines, window, year):
    if year not in OOF:
        raise ValueError("OOF year not registered")
    actions, hypotheses, terminal, funnel, attempts, outcomes = [], {}, {}, Counter(), {}, {}
    end = None
    starts = 0
    event_members = defaultdict(set)
    event_origins = {}
    for line in lines:
        if any(marker.lower() in line.lower() for marker in ERRORS):
            raise ValueError("FNEAR runtime error")
        for marker in ("START", "HYPOTHESIS", "ACTION", "OUTCOME", "TERMINAL", "FUNNEL", "END"):
            tag = f"[FNEAR-{marker}] "
            if tag in line:
                break
        else:
            continue
        if end is not None:
            raise ValueError("evidence after FNEAR seal")
        payload = line.split(tag, 1)[1]
        row = fields(payload)
        if marker == "START":
            starts += 1
            if starts != 1 or row.get("mode") != "NO_CAPITAL" or row.get("signal") != "M15":
                raise ValueError("invalid FNEAR startup")
        elif starts != 1:
            raise ValueError("missing FNEAR startup")
        elif marker == "END":
            end = row
        elif marker == "HYPOTHESIS":
            event, first, observed, available, expiry = (utc(row[k]) for k in
                ("event_at", "first_seen", "observed_at", "available_at", "expiry"))
            key, event_id = row["hypothesis"], row["event"]
            if (event.year not in {year-1, year} or observed.year != year or not event <= first <= observed <= available < expiry
                    or key in hypotheses or (window and not window[0] <= observed <= window[1])):
                raise ValueError("invalid FNEAR hypothesis provenance")
            if event_origins.setdefault(event_id, (event, first)) != (event, first):
                raise ValueError("inconsistent event origin")
            if event_members[event_id] and event_members[event_id] <= terminal.keys():
                raise ValueError("hypothesis resurrected terminal event")
            event_members[event_id].add(key)
            hypotheses[key] = (row, available, expiry)
        elif marker in {"ACTION", "TERMINAL", "OUTCOME"}:
            key = row["hypothesis"]
            hypothesis, available, expiry = hypotheses[key]
            if row["event"] != hypothesis["event"] or ("family" in row and row["family"] != hypothesis["family"]):
                raise ValueError("mismatched hypothesis identity")
            if marker == "TERMINAL":
                at = utc(row["utc"])
                if key in terminal or at < available or (window and not window[0] <= at <= window[1]):
                    raise ValueError("invalid or duplicate hypothesis terminal")
                terminal[key] = row["reason"]
                continue

            action, decision = row["action"], utc(row["decision"])
            if decision.year != year or not available < decision < expiry or (window and not window[0] <= decision <= window[1]):
                raise ValueError("action outside causal window")
            if marker == "ACTION":
                if action in attempts or key in terminal:
                    raise ValueError("duplicate action or action after hypothesis terminal")
                attempts[action] = (key, decision)
                continue
            if action in outcomes or attempts.get(action) != (key, decision):
                raise ValueError("duplicate or unregistered action result")
            close, exit_at, deadline = (utc(row[k]) for k in ("bar_close", "exit", "expiry"))
            if (not available < close <= decision <= exit_at or not decision < deadline <= expiry
                    or exit_at.year != decision.year or (window and exit_at > window[1])):
                raise ValueError("invalid FNEAR outcome interval")
            cause, executed = row["cause"], row["executed"]
            if cause == "RUNTIME_DIVERGENCE":
                raise ValueError("FNEAR runtime divergence")
            if not ((executed == "True" and cause in SETTLED | UNRESOLVED)
                    or (executed == "False" and cause in NO_FILL)):
                raise ValueError("unknown cause or execution state")
            outcomes[action] = (cause, executed)
            if executed == "True" and cause in SETTLED:
                rr, cost, pip, commission, slippage, spread = (float(row[k]) for k in
                    ("fill_rr", "cost", "pip_size", "commission_pips", "slippage_pips", "entry_spread_pips"))
                if (not all(map(isfinite, (rr, cost, pip, commission, slippage, spread))) or rr < 2 or
                        pip <= 0 or min(commission, slippage, spread) < 0 or decision >= exit_at or
                        not isclose(cost, (commission + slippage) * pip, abs_tol=1e-10)):
                    raise ValueError("invalid resolved fill economics")
                bid, ask, exit_bid, exit_ask, fill, stop, target, exit_px = (float(row[k]) for k in
                    ("bid", "ask", "exit_bid", "exit_ask", "executable_quote", "stop", "target", "exit_px"))
                direction = row["dir"].upper()
                buy = direction == "BUY"
                if (not all(map(isfinite, (bid, ask, exit_bid, exit_ask, fill, stop, target, exit_px)))
                        or not 0 < bid <= ask or not 0 < exit_bid <= exit_ask
                        or fill != (ask if buy else bid) or exit_px != (exit_bid if buy else exit_ask)
                        or not isclose(spread, (ask - bid) / pip, abs_tol=1e-8)
                        or not isclose(rr, common_r(direction, fill, stop, target, cost), abs_tol=1e-10)):
                    raise ValueError("invalid executable quote sides or fill RR")
                net_r = common_r(direction, fill, stop, exit_px, cost)
                if not isclose(net_r, float(row["net_r"]), abs_tol=1e-10):
                    raise ValueError("FNEAR native/common R mismatch")
                actions.append((decision.year, row["event"], decision, exit_at, net_r, row["min_cap_proxy"] == "True", rr, row["family"], row["action"], row["dir"], cause))
            elif row["net_r"] != "NA":
                raise ValueError("unexecuted or unresolved action carries realized R")
        else:
            funnel[tuple(payload.split()[:2])] += int(row["count"])

    counts = Counter(cause for cause, _ in outcomes.values())
    expected = dict(events=len(event_members), hypotheses=len(hypotheses), terminals=len(terminal),
                    registered=len(attempts), resolved=len(outcomes),
                    nofill=sum(executed == "False" for _, executed in outcomes.values()),
                    censored=counts["CENSORED"], divergence=0, errors=0)
    if (not end or end["capital"] != "false" or set(hypotheses) != set(terminal)
            or set(attempts) != set(outcomes) or any(int(end[k]) != v for k, v in expected.items())):
        raise ValueError("missing or inconsistent FNEAR seal")
    first, last = utc(end["first"]), utc(end["last"])
    if int(end["bars"]) <= 0 or first > last or (window and not window[0] <= first <= last <= window[1]):
        raise ValueError("missing or out-of-window observed bars")
    event_families = defaultdict(set)
    primary = {}
    for row, _, _ in hypotheses.values():
        event_families[row["event"]].add(row["family"])
        if primary.setdefault(row["event"], row["primary"]) != row["primary"]:
            raise ValueError("inconsistent FNEAR primary")
    return actions, {
        **expected, "first_observed_utc":first.isoformat(), "last_observed_utc":last.isoformat(), "closed_m1_bars":int(end["bars"]), "action_causes": dict(counts), "hypothesis_terminal_reasons": dict(Counter(terminal.values())),
        "parent_events": sum(bool(families - {"ABCD"}) for families in event_families.values()),
        "primary": dict(Counter(primary.values())),
        "family_hypotheses": dict(Counter(row["family"] for row, _, _ in hypotheses.values())),
        "funnel": {"|".join(key): count for key, count in funnel.items()},
    }



import os,sys,json,hashlib,re,math,subprocess,shutil,tempfile,tarfile,traceback,statistics,gzip
from pathlib import Path
sys.path.insert(0,"HarmonyBot-V71/tools")
from probe_v73_r4 import IMAGE,native
year=int(os.environ["OOF_YEAR"])
smoke=year==2020
mode=os.environ["DATA_MODE"]
assert (smoke and mode=="m1") or (year in {2021,2022,2023} and mode in {"m1","ticks"})
root=Path(os.environ["RUNNER_TEMP"])
out=root/"debug-report";out.mkdir(exist_ok=True)
start=utc("2020-07-13T00:00:00Z" if smoke else f"{year}-01-01T00:00:00Z")
end=utc("2020-07-14T23:59:59.999999Z" if smoke else f"{year}-12-31T23:59:59.999999Z")
summary={"year":year,"data_mode":mode,"scope":"DEBUG_SMOKE" if smoke else "UNSEALED_OOF_NO_CAPITAL_DIAGNOSTIC","base_strategy":"012949deb33512c17ba8e58412484b29360dc34c","debug_commit":os.environ["GITHUB_SHA"],"image":IMAGE,"start":start.isoformat(),"end":end.isoformat(),"gate":"NOT VERIFIED","trading_enabled":False,"oof_training":False,"status":"FAIL","stage":"init"}
work=None;cid=None
def require(ok,stage):
    if not ok:
        summary["stage"]=stage
        raise RuntimeError(stage)
def metrics(rows):
    rs=[a[4] for a in rows];rr=[a[6] for a in rows];wins=[x for x in rs if x>0];loss=[x for x in rs if x<0];gp=sum(wins);gl=-sum(loss)
    return {"N":len(rs),"unique_events":len({a[1] for a in rows}),"wins":len(wins),"losses":len(loss),"breakeven":len(rs)-len(wins)-len(loss),"WR":len(wins)/len(rs) if rs else None,"MeanR":statistics.mean(rs) if rs else None,"PF_R":gp/gl if gl else None,"AvgRR":statistics.mean(rr) if rr else None,"sum_R_not_portfolio":sum(rs),"gross_positive_R":gp,"gross_negative_R":gl,"average_win_R":statistics.mean(wins) if wins else None,"average_loss_R":statistics.mean(loss) if loss else None,"best_R":max(rs) if rs else None,"worst_R":min(rs) if rs else None}
try:
    algos=root/"algos";algo=algos/"Debug.algo";manifest=json.loads((algos/"manifest.json").read_text())
    require(manifest["commit"]==os.environ["GITHUB_SHA"] and hashlib.sha256(algo.read_bytes()).hexdigest()==manifest["sha256"],"verify_build")
    summary["algo_sha256"]=manifest["sha256"]
    ctid,pwd,account=(os.environ.get(k) for k in ("CTRADER_CTID","CTRADER_PASSWORD","CTRADER_ACCOUNT"))
    require(all((ctid,pwd,account)),"credentials")
    work=Path(tempfile.mkdtemp(prefix="fnear-debug-"))
    pw=work/"password"
    with os.fdopen(os.open(pw,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600),"w") as f:f.write(pwd)
    docker=["docker","run","--rm","--mount",f"type=bind,src={pw},dst=/password,readonly"]
    auth=[f"--ctid={ctid}","--pwd-file=/password"]
    rc,stdout,_=native([*docker,IMAGE,"accounts",*auth],timeout=90)
    try: matches=[a for a in json.loads(stdout) if account in (str(a.get("Id")),str(a.get("Number")))]
    except (ValueError,TypeError,AttributeError):matches=[]
    require(rc==0 and len(matches)==1,"demo_auth")
    a=matches[0];require(str(a.get("Broker","")).lower()=="fxpro" and a.get("Live") is False and a.get("DepositCurrency")=="USD" and str(a.get("Leverage"))=="500","demo_verify")
    summary["demo_verified"]=True
    auth.append(f"--account={a['Number']}")
    cache=work/"cache";cache.mkdir();dest=work/"run";dest.mkdir()
    flags=["--symbol=XAUUSD","--period=m1",f"--start={start:%d/%m/%Y} 00:00",f"--end={end:%d/%m/%Y} 23:59",f"--data-mode={mode}","--data-dir=/cache","--balance=10000","--commission=35","--spread=1","--SymbolName=XAUUSD","--TradingEnabled=false","--EnableV73OpportunityUniverse=true","--EnableV74R18OutcomeResearch=true","--EnableV71ExpansionExecution=false","--EnableV74ExternalPolicy=false","--EnableV74EmbeddedPolicy=false","--EnableV73FnearResearch=true","--EnableFnearDebugEvidence=true","--MinimumNetRR=2","--MaxSpreadPips=60","--MinStopLossPips=10","--RoundTurnCommissionPips=0.5","--SlippageStressPips=0.3","--V71ExpansionTtlM15Bars=16",f"--EvaluationStartUtcIso={start:%Y-%m-%d}T00:00:00Z","--report-json=/work/report.json","--exit-on-stop"]
    cmd=["docker","create",*docker[3:],"--mount",f"type=bind,src={algos},dst=/algos,readonly","--mount",f"type=bind,src={dest},dst=/work","--mount",f"type=bind,src={cache},dst=/cache",IMAGE,"backtest","/algos/Debug.algo",*auth,*flags]
    summary["stage"]="create_native"
    r=subprocess.run(cmd,capture_output=True,text=True,timeout=120)
    require(r.returncode==0 and re.fullmatch(r"[0-9a-f]{64}",r.stdout.strip()),"create_native")
    cid=r.stdout.strip()
    summary["stage"]="native_backtest"
    log=work/"native.log"
    with log.open("w") as f:
        try: rc=subprocess.run(["docker","start","-a",cid],stdout=f,stderr=subprocess.STDOUT,timeout=2400 if mode=="ticks" else 1500).returncode
        except subprocess.TimeoutExpired:rc=124
    summary["native_exit"]=rc
    if rc:
        types=Counter()
        with log.open(errors="replace") as f:
            for line in f: types.update(re.findall(r"\b(?:[A-Za-z]+\.){0,5}[A-Za-z][A-Za-z0-9]*Exception\b",line))
        summary["exception_types"]=dict(types)
        require(False,"native_backtest")
    summary["stage"]="native_report"
    report=json.loads((dest/"report.json").read_text(encoding="utf-8-sig"))
    trades=report["tradeStatistics"]["totalTrades"]["all"];ending=report["main"].get("endEquity",report["main"].get("endingEquity"))
    require(type(trades)is int and trades==0 and type(ending) in (float,int) and math.isfinite(ending) and abs(ending-10000)<1e-6,"zero_capital_report")
    summary["native_capital"]={"initial_USD":10000,"end_equity_USD":ending,"trades":trades,"net_profit_USD":ending-10000}
    summary["stage"]="extract_debug_file"
    file=work/"evidence.log"
    matches=0
    proc=subprocess.Popen(["docker","export",cid],stdout=subprocess.PIPE,stderr=subprocess.DEVNULL)
    try:
        with tarfile.open(fileobj=proc.stdout,mode="r|*") as tar:
            for member in tar:
                if member.isfile() and member.name.rsplit("/",1)[-1]=="fnear-oof-debug-v1.log":
                    matches+=1;require(0<member.size<1100000000,"debug_file_size")
                    with tar.extractfile(member) as src,file.open("wb") as dst:shutil.copyfileobj(src,dst)
    finally:
        proc.stdout.close()
        erc=proc.wait(timeout=120)
    require(erc==0 and matches==1 and file.exists(),"debug_file_missing_or_duplicate")
    summary["evidence_bytes"]=file.stat().st_size
    h=hashlib.sha256()
    with file.open("rb") as f:
        for chunk in iter(lambda:f.read(1048576),b""):h.update(chunk)
    summary["evidence_sha256"]=h.hexdigest()
    summary["stage"]="strict_join"
    with file.open(encoding="utf-8") as stream:actions,supply=read_oof_fnear(stream,(start,end),year)
    summary["supply"]=supply
    summary["action_metrics"]=metrics(actions)
    summary["families"]={family:metrics([a for a in actions if a[7]==family]) for family in sorted(supply["family_hypotheses"])}
    summary["directions"]={d:metrics([a for a in actions if a[9]==d]) for d in sorted({a[9] for a in actions})}
    summary["status"]="EVIDENCE_PASS";summary["stage"]="done"
except Exception as exc:
    summary["failure_type"]=type(exc).__name__
    summary["validator_location"]=[{"function":f.name,"line":f.lineno} for f in traceback.extract_tb(exc.__traceback__) if f.filename.endswith("fnear_oof_debug.py")]
    known_messages=["expected UTC evidence","duplicate evidence field","invalid common R inputs","invalid executable risk or cost","OOF year not registered","FNEAR runtime error","evidence after FNEAR seal","invalid FNEAR startup","missing FNEAR startup","invalid FNEAR hypothesis provenance","inconsistent event origin","hypothesis resurrected terminal event","mismatched hypothesis identity","invalid or duplicate hypothesis terminal","action outside causal window","duplicate action or action after hypothesis terminal","duplicate or unregistered action result","invalid FNEAR outcome interval","FNEAR runtime divergence","unknown cause or execution state","invalid resolved fill economics","invalid executable quote sides or fill RR","FNEAR native/common R mismatch","unexecuted or unresolved action carries realized R","missing or inconsistent FNEAR seal","missing or out-of-window observed bars","inconsistent FNEAR primary"]
    if type(exc) is ValueError and str(exc) in known_messages:summary["failure_reason"]=str(exc)
finally:
    if cid:
        subprocess.run(["docker","rm","-f",cid],capture_output=True,timeout=60,check=False)
    if work:
        (work/"password").unlink(missing_ok=True)
        try:
            c=subprocess.run(["sudo","-n","chown","-R",f"{os.getuid()}:{os.getgid()}",str(work)],capture_output=True,timeout=120).returncode
            if c==0:shutil.rmtree(work);summary["cleanup"]="PASS"
            else:summary["cleanup"]="FAIL"
        except Exception:summary["cleanup"]="FAIL"
    (out/"summary.json").write_text(json.dumps(summary,indent=2,allow_nan=False))
    print(json.dumps(summary,allow_nan=False),flush=True)
sys.exit(0 if summary["status"]=="EVIDENCE_PASS" and summary.get("cleanup")=="PASS" else 1)
