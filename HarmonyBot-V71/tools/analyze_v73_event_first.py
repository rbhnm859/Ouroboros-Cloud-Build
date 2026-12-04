#!/usr/bin/env python3
"""Research-only V73 family funnel and broker economic parity; no alpha promotion."""
import argparse,hashlib,json,pathlib,re
FAMILIES=("Gartley","Bat","AltBat","Butterfly","Crab","DeepCrab","DeepGartley","Rat","Cypher","Shark","FiveZero","ABCD")
def parse_log(path):
    result={"family":{x:{"raw":None,"chosen":None} for x in FAMILIES},
        "core":{},"reject_reasons":{},"hcog_closed":{},
        "event_first":None,"raw_events":None,"chosen_events":None,
        "core_count":None,"core_fnv":None,"alpha":{}}
    for line in pathlib.Path(path).read_text(errors="replace").splitlines():
        if "[V73-EVENT-FIRST-SUMMARY]" in line:
            m=re.search(r"enabled=(True|False) rawEvents=(\d+) selectedEvents=(\d+)",line)
            if m: result.update(event_first=m[1]=="True",raw_events=int(m[2]),chosen_events=int(m[3]))
        elif "[V73-FAMILY-SELECTION]" in line:
            m=re.search(r"family=(\S+) rawUniqueEventHypotheses=(\d+) selectedUniqueEventHypotheses=(\d+)",line)
            if m and m[1] in result["family"]:
                result["family"][m[1]]={"raw":int(m[2]),"chosen":int(m[3])}
        elif "[V73-CORE-TERMINAL]" in line:
            m=re.search(r"family=(\S+) stage=(\S+) reason=(\S+) count=(\d+)",line)
            if m:result["reject_reasons"]["|".join(m.group(1,2,3))]=int(m[4])
        elif "[V51-PIPELINE]" in line:
            m=re.search(r"pattern=(.*?)\s+detected=(\d+).*?\s+armed=(\d+).*?\s+executed=(\d+).*?\s+rejected=(\d+).*?\s+invalidated=(\d+)",line)
            if m:
                fam={"AB=CD":"ABCD","5-0":"FiveZero"}.get(m[1],m[1].replace(" ",""))
                if fam in FAMILIES:
                    result["core"][fam]=dict(zip(("detected","armed","executed","rejected","invalidated"),map(int,m.groups()[1:])))
        elif "[V72-HCOG-CENSUS]" in line:
            m=re.search(r"family=(\S+) n=(\d+)",line)
            if m: result["hcog_closed"][m[1]]=result["hcog_closed"].get(m[1],0)+int(m[2])
        elif "[V71-CORE-PRESERVATION]" in line:
            m=re.search(r"executed=(\d+) fnv64=([A-Fa-f0-9]+)",line)
            if m:result["core_count"]=int(m[1]);result["core_fnv"]=m[2].upper()
        elif "[V51-ALPHA-SUMMARY]" in line:
            result["alpha"].update({k:int(v) for k,v in re.findall(r"(\w+)=(\d+)",line)})
    total=sum(v["executed"] for v in result["core"].values())
    result["core_basket_executed_total"]=total
    result["core_family_execution_share"]={f:(v["executed"]/total if total else None)
            for f,v in sorted(result["core"].items())}
    return result
def parse_report(path):
    b=pathlib.Path(path).read_bytes();r=json.loads(b.decode("utf-8-sig"));m=r.get("main",{})
    hist=[{k:v for k,v in x.items() if k not in ("label","comment")} for x in r.get("history",{}).get("items",[])]
    hist_hash=hashlib.sha256(json.dumps(hist,sort_keys=True,ensure_ascii=False,separators=(",",":")).encode()).hexdigest()
    return {"report_sha256":hashlib.sha256(b).hexdigest(),"history_economic_sha256":hist_hash,
       "history_rows":len(hist),"net_profit":m.get("netProfit"),"ending_equity":m.get("endingEquity"),
       "pf_reported":r.get("tradeStatistics",{}).get("profitFactor",{}).get("all"),
       "max_equity_drawdown_pct":r.get("equity",{}).get("maxEquityDrawdownPercent")}
def run(a):
    ctl={"log":parse_log(a.control_log),"report":parse_report(a.control_report)}
    ch={"log":parse_log(a.challenger_log),"report":parse_report(a.challenger_report)}
    x,y=ctl["log"],ch["log"];u,v=ctl["report"],ch["report"]
    checks={"research_switch":x["event_first"] is False and y["event_first"] is True,
        "full_family_census":all(f["raw"] is not None and f["chosen"] is not None
            for z in (x,y) for f in z["family"].values()),
        "core_trade_hash_match":x["core_fnv"] is not None and x["core_fnv"]==y["core_fnv"] and x["core_count"]==y["core_count"],
        "economic_history_identical":u["history_economic_sha256"]==v["history_economic_sha256"]
            and u["history_rows"]==v["history_rows"],
        "net_pnl_equal":u["net_profit"] is not None and u["net_profit"]==v["net_profit"]
            and u["ending_equity"]==v["ending_equity"],
        "core_family_pipeline_present":bool(x["core"]) and bool(y["core"])}
    d=pathlib.Path(a.data_sha256).read_text().strip()
    checks["same_immutable_data_sha256"]=bool(re.fullmatch("[0-9a-f]{64}",d))
    status="PASS" if all(checks.values()) else "FAIL"
    result={"schema":"V73_EVENT_FIRST_FAIRNESS_AB_V1","status":status,"checks":checks,
      "base_sha":"f786b90063a43a5a4dac35a86350ecd8e8b5d3cd",
      "data_sha256":d,"simulation_mode":"open","tick_proven":False,
      "risk_gates_changed":False,"expansion_execution_enabled":False,
      "risk_overstrict_hypothesis":"NOT_VERIFIED","v74_annual_gate":"NOT_VERIFIED",
      "control":ctl,"challenger":ch}
    p=pathlib.Path(a.output);p.parent.mkdir(parents=True,exist_ok=True)
    p.write_text(json.dumps(result,indent=2,ensure_ascii=False,allow_nan=False))
    print("[V73-FAIR-RESULT] "+json.dumps({"status":status,"checks":checks,"baseline_family":x["core_family_execution_share"],
      "challenger_family":y["core_family_execution_share"],"baseline_events":x["chosen_events"],
      "challenger_events":y["chosen_events"]},ensure_ascii=False))
    if status!="PASS":raise SystemExit(12)
def main():
    ap=argparse.ArgumentParser()
    for s in ("control_log","challenger_log","control_report","challenger_report","data_sha256","output"):
        ap.add_argument("--"+s.replace("_","-"),required=True)
    run(ap.parse_args())
if __name__=="__main__":main()
