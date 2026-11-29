#!/usr/bin/env python3
"""Deterministic 10,000 *distinct* synthetic fault-injection cases.

Not 10k GitHub CI runs, not broker fills, not 10k independent backtests.
Fails at first counterexample. Reproducible by Python + seed + sources.
"""
from __future__ import annotations
from collections import Counter
from dataclasses import replace
from datetime import timedelta
from decimal import Decimal as D
from hashlib import sha256
from pathlib import Path
from random import Random
import json

from causal_bidask_replay import Quote, Ticket, ReplayContractError, replay, replay_portfolio
from dual_horizon_research import FAMILIES
from test_causal_bidask_replay import proposal, ticket, tick, T

SEED = 740410
N = 10_000
rng = Random(SEED)
counts = Counter()
failures=[]

for i in range(N):
    typ = i % 12
    family = rng.choice(FAMILIES)
    horizon = rng.choice(('DAY', 'WEEK'))
    p = proposal(event_id=f'RESEARCH-CASE-{i:05d}',family=family,horizon=horizon)
    t = ticket(p)
    spread = D(rng.randrange(10, 80))/D('1000')
    jitter = D(rng.randrange(1, 200))/D('100')
    marker = f'{i:05d}:{typ}:{family}:{horizon}'
    try:
        if typ==0:  # BUY ordered TP: later SL cannot reverse it
            q=[tick(0,'1500'),tick(1,D('1504.1')+jitter),tick(2,'1495')]
            r=replay(t,q)
            assert r.outcome=='TP_FIRST' and r.net_usd>0
        elif typ==1: # BUY ordered SL: later TP cannot reverse it
            q=[tick(0,'1500'),tick(1,D('1499')-jitter),tick(2,'1507')]
            r=replay(t,q)
            assert r.outcome=='SL_FIRST' and r.net_usd<0
        elif typ==2: # SELL ordered TP: ask not bid
            ps=replace(p,side='SELL',stop=D('1501.5'),target=D('1495'))
            r=replay(ticket(ps),[tick(0,'1500'),tick(1,D('1494.8')-jitter),tick(2,'1504')])
            assert r.outcome=='TP_FIRST' and r.net_usd>0
        elif typ==3: # SELL ordered SL
            ps=replace(p,side='SELL',stop=D('1501.5'),target=D('1495'))
            r=replay(ticket(ps),[tick(0,'1500'),tick(1,D('1501.6')+jitter),tick(2,'1492')])
            assert r.outcome=='SL_FIRST' and r.net_usd<0
        elif typ==4: # Identical time stamps cannot be sequenced
            stamp=T+timedelta(seconds=1)
            r=replay(t,[Quote(stamp,D('1500'),D('1500.1')),
                        Quote(stamp,D('1504.2'),D('1504.3'))])
            assert r.outcome=='AMBIGUOUS'
        elif typ==5: # Unobserved interval invalidates first passage
            q=[tick(0,'1500'),Quote(T+timedelta(seconds=61+rng.randrange(2,60)),D('1505'),D('1505.1'))]
            r=replay(t,q)
            assert r.outcome=='AMBIGUOUS' and r.net_usd is None
        elif typ==6: # Entry quote too late after decision
            q=[Quote(T+timedelta(seconds=61+rng.randrange(2,70)),D('1500'),D('1500.1'))]
            r=replay(t,q)
            assert r.outcome=='CENSORED' and r.reason=='ENTRY_QUOTE_LATENCY_UNVERIFIED'
        elif typ==7: # After forced exit, new TP cannot be claimed
            xs=[Quote(T+timedelta(seconds=1+j*30),D('1500'),D('1500.1')) for j in range(10)]
            xs+=[Quote(T+timedelta(minutes=5,seconds=rng.randrange(1,21)),D('1506'),D('1506.1'))]
            r=replay(ticket(p,force=5),xs)
            assert r.outcome=='TIME_EXIT' and r.exit_at>T+timedelta(minutes=5)
        elif typ==8: # Decision and quote same time: no temporal proof
            q=[Quote(T,D('1500'),D('1500.1')),
               Quote(T+timedelta(seconds=10),D('1504.2'),D('1504.3'))]
            r=replay(t,q)
            assert r.outcome!='TP_FIRST' and r.entry_at is None
        elif typ==9: # Physical event cannot be counted twice
            alternate=ticket(replace(p,family=rng.choice([f for f in FAMILIES if f!=family])), priority=200)
            rs=replay_portfolio([alternate,t],[tick(0,'1500'),tick(1,'1504.3')])
            assert len(rs)==2 and rs[0].outcome=='TP_FIRST' and rs[1].reason=='ALTERNATE_HYPOTHESIS_SAME_EVENT'
            r=rs[0]
        elif typ==10: # Any crossed quote rejected
            try:
                Quote(T+timedelta(seconds=i),D('1500')+spread,D('1500'))
            except ReplayContractError:
                counts['CROSSED_QUOTE_REJECTED']+=1
                continue
            raise AssertionError('crossed quote accepted')
        else: # Explicit market-entry expiry, not a fictional fill
            short=replace(p,expires_at=T+timedelta(seconds=30))
            r=replay(ticket(short),[tick(1,'1500'),tick(2,'1506')])
            assert r.outcome=='NO_FILL' and r.entry_at is None
        assert not r.eligible_for_formal_gate
        assert not r.executable_broker_fill_verified
        assert r.research_only
        if r.net_usd is not None:
            assert r.exit_at is not None and r.units>0
            assert (r.realized_r>0)==(r.net_usd>0)
        counts[r.outcome]+=1
    except Exception as e:
        failures.append({'iteration':i,'case':marker,'exception':repr(e)})
        break

result={
    'audit':'FR4_SYNTHETIC_CAUSAL_FAULT_INJECTION',
    'seed':SEED,'planned_iterations':N,
    'executed_iterations':sum(counts.values())+len(failures),
    'invariants_checked':'time_order,bid_ask,first_passage,entry_expiry,basket_dedup,fail_closed,origin_is_research',
    'counts':dict(sorted(counts.items())),
    'failures':failures,
    'source_sha256':sha256(Path(__file__).with_name('causal_bidask_replay.py').read_bytes()).hexdigest(),
    'test_script_sha256':sha256(Path(__file__).read_bytes()).hexdigest(),
    'status':'PASS' if not failures and sum(counts.values())==N else 'FAIL',
    'market_backtest':False,
    'broker_fill_verified':False,
    'formal_gate_eligible':False,
}
if __name__=='__main__':
    print(json.dumps(result,indent=2))
    raise SystemExit(0 if result['status']=='PASS' else 2)
