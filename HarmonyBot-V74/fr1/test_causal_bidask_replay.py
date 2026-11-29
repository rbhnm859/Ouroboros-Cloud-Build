from dataclasses import replace
from datetime import datetime,timedelta,timezone
from decimal import Decimal as D
import unittest
from causal_bidask_replay import Quote,Ticket,replay,replay_portfolio,ReplayContractError
from dual_horizon_research import Proposal
T=datetime(2020,1,2,tzinfo=timezone.utc)

def proposal(**kw):
    x=dict(event_id='BUY|20200102|1500',family='Bat',side='BUY',horizon='DAY',
           available_at=T,decision_at=T,expires_at=T+timedelta(minutes=3),
           broker_horizon_close_at=T+timedelta(hours=5),bid=D('1500'),ask=D('1500.1'),
           stop=D('1499'),target=D('1504.1'),equity_usd=D('1000'),available_margin_usd=D('1000'),
           broker_margin_usd_per_unit=D('10'),broker_min_units=D('1'),broker_unit_step=D('1'),
           roundtrip_fee_usd_per_unit=D('.08'),swap_usd_per_unit=D('0'),
           entry_slippage_usd_per_unit=D('.01'),exit_slippage_usd_per_unit=D('.01'),
           broker_spec_sha256='a'*64,used_event=False,active_basket=False)
    x.update(kw)
    return Proposal(**x)

def tick(n,b,a=None):
    b=D(str(b));return Quote(T+timedelta(minutes=n,seconds=1),b,b+D('.1') if a is None else D(str(a)))

def ticket(p=None,force=60,**kw):
    return Ticket(p or proposal(),T+timedelta(minutes=force),**kw)

class FirstPassageTests(unittest.TestCase):
    def test_buy_bid_tp_first(self):
        r=replay(ticket(),[tick(0,'1500'),tick(1,'1502'),tick(2,'1504.1'),tick(3,'1498')])
        self.assertEqual(r.outcome,'TP_FIRST');self.assertGreater(r.net_usd,D(0));self.assertFalse(r.eligible_for_formal_gate)
    def test_buy_bid_sl_first(self):
        r=replay(ticket(),[tick(0,'1500'),tick(1,'1499'),tick(2,'1506')]);self.assertEqual(r.outcome,'SL_FIRST')
    def test_sell_ask_tp_first(self):
        p=proposal(side='SELL',event_id='SELL|20200102|1500',bid=D('1500'),ask=D('1500.1'),stop=D('1501.5'),target=D('1495'))
        r=replay(ticket(p),[tick(0,'1500'),tick(1,'1494.8',a='1494.9'),tick(2,'1502')]);self.assertEqual(r.outcome,'TP_FIRST')
    def test_sell_ask_sl_first(self):
        p=proposal(side='SELL',event_id='SELL|20200102|1500',stop=D('1501.5'),target=D('1495'))
        r=replay(ticket(p),[tick(0,'1500'),tick(1,'1501.5',a='1501.6')]);self.assertEqual(r.outcome,'SL_FIRST')
    def test_limit_not_inferred_no_fill(self):
        p=proposal(expires_at=T+timedelta(seconds=30))
        r=replay(ticket(p),[tick(1,'1500'),tick(2,'1504')]);self.assertEqual(r.outcome,'NO_FILL')
    def test_never_confuse_missing_coverage_with_no_fill(self):
        r=replay(ticket(),[tick(-1,'1499')]);self.assertEqual(r.outcome,'CENSORED')
        r=replay(ticket(),[tick(0,'1500')]);self.assertEqual(r.outcome,'CENSORED')
    def test_stop_gap_can_breach_budget_and_not_hidden(self):
        r=replay(ticket(),[tick(0,'1500'),tick(1,'1496')]);self.assertEqual(r.outcome,'SL_FIRST');self.assertTrue(r.risk_budget_breached)
    def test_no_future_exit_used_for_admission(self):
        z=ticket();a=replay(z,[tick(0,'1500'),tick(1,'1504.2')]);b=replay(z,[tick(0,'1500'),tick(1,'1498')]);
        self.assertEqual(a.units,b.units);self.assertEqual(a.entry_at,b.entry_at)
    def test_entry_tick_stop_touch_ambiguous(self):
        r=replay(ticket(),[tick(0,'1498.95'),tick(1,'1506')]);self.assertIn(r.outcome,('REJECT','AMBIGUOUS'))
    def test_quote_wrong_order_rejected(self):
        with self.assertRaises(ReplayContractError):replay(ticket(),[tick(2,'1500'),tick(1,'1501')])
    def test_duplicate_timestamp_is_ambiguous(self):
        r=replay(ticket(),[tick(0,'1500'),tick(0,'1504.2'),tick(1,'1499')]);self.assertEqual(r.outcome,'AMBIGUOUS')
    def test_invalid_spread_fail_closed(self):
        with self.assertRaises(ReplayContractError):Quote(T,D('1500.2'),D('1500.1'))
    def test_exit_at_time_forced(self):
        p=proposal(expires_at=T+timedelta(minutes=1))
        r=replay(ticket(p,force=2),[tick(0,'1500'),tick(1,'1501'),tick(2,'1502')]);self.assertEqual(r.outcome,'TIME_EXIT')
    def test_no_price_after_broker_close(self):
        p=proposal(broker_horizon_close_at=T+timedelta(minutes=61))
        r=replay(ticket(p,force=60),[tick(0,'1500'),tick(62,'1508')]);self.assertEqual(r.outcome,'CENSORED')
    def test_rejected_broker_min_units(self):
        p=proposal(broker_min_units=D('100'))
        r=replay(ticket(p),[tick(0,'1500'),tick(1,'1505')]);self.assertEqual(r.outcome,'REJECT')
    def test_gap_before_first_quote_is_censored(self):
        p=proposal(expires_at=T+timedelta(minutes=3))
        r=replay(ticket(p),[tick(2,'1500'),tick(3,'1505')])
        self.assertEqual(r.outcome,'CENSORED')
        self.assertEqual(r.reason,'ENTRY_QUOTE_LATENCY_UNVERIFIED')
    def test_gap_after_entry_cannot_claim_profitable_first_passage(self):
        r=replay(ticket(),[tick(0,'1500'),tick(2,'1504.5')])
        self.assertEqual(r.outcome,'AMBIGUOUS')
        self.assertEqual(r.reason,'UNOBSERVED_PRICE_PATH_TICK_GAP')
    def test_source_claim_requires_provenance(self):
        with self.assertRaises(ReplayContractError):ticket(source_kind='HASH_DECLARED_UNVERIFIED')
    def test_shared_one_basket_across_horizons(self):
        p=proposal(horizon='WEEK',event_id='LONG',decision_at=T,broker_horizon_close_at=T+timedelta(days=2))
        j=ticket(p,force=180)
        k=ticket(proposal(event_id='SHORT',decision_at=T+timedelta(minutes=1)),force=120)
        a=replay_portfolio([k,j],[tick(0,'1500'),tick(1,'1500'),tick(2,'1500'),tick(3,'1500'),tick(4,'1504.1')]);
        self.assertEqual([x.outcome for x in a],['TP_FIRST','DEFER'])
    def test_same_event_two_family_hypotheses_not_two_trades(self):
        z=ticket();alt=ticket(replace(z.proposal,family='Gartley'),priority=999)
        a=replay_portfolio([alt,z],[tick(0,'1500'),tick(1,'1504.2')]);
        self.assertEqual([x.outcome for x in a],['TP_FIRST','REJECT'])
    def test_unresolved_basket_blocks_all_later(self):
        x=ticket();y=ticket(proposal(event_id='LATER',decision_at=T+timedelta(minutes=1)))
        a=replay_portfolio([x,y],[tick(0,'1500'),tick(1,'1500.1')]);self.assertEqual([r.outcome for r in a],['CENSORED','REJECT'])
    def test_declared_digest_never_promotes_to_broker_verified(self):
        r=replay(ticket(source_kind='HASH_DECLARED_UNVERIFIED',source_sha256='a'*64),
                 [tick(0,'1500'),tick(1,'1504.2')])
        self.assertFalse(r.eligible_for_formal_gate)
        self.assertFalse(r.executable_broker_fill_verified)
    def test_risk_breach_halts_later_trades(self):
        a=ticket();b=ticket(proposal(event_id='LATER',decision_at=T+timedelta(minutes=2)))
        results=replay_portfolio([a,b],[tick(0,'1500'),tick(1,'1496'),tick(2,'1500')])
        self.assertEqual(results[0].outcome,'SL_FIRST')
        self.assertTrue(results[0].risk_budget_breached)
        self.assertEqual(results[1].reason,'PRIOR_RISK_BUDGET_BREACH')
    def test_stale_equity_snapshot_blocks_second_trade(self):
        a=ticket();b=ticket(proposal(event_id='LATER',decision_at=T+timedelta(minutes=2)))
        results=replay_portfolio([a,b],[tick(0,'1500'),tick(1,'1504.2'),tick(2,'1500')])
        self.assertEqual(results[0].outcome,'TP_FIRST')
        self.assertEqual(results[1].reason,'ACCOUNT_EQUITY_SNAPSHOT_NOT_RECONCILED')
    def test_reconciled_equity_allows_second_ticket(self):
        a=ticket()
        first=replay(a,[tick(0,'1500'),tick(1,'1504.2')])
        updated=D('1000')+first.net_usd
        b=ticket(proposal(event_id='LATER',decision_at=T+timedelta(minutes=2),
                          equity_usd=updated))
        result=replay_portfolio([a,b],[tick(0,'1500'),tick(1,'1504.2'),tick(2,'1500'),tick(3,'1504.2')])
        self.assertEqual([r.outcome for r in result],['TP_FIRST','TP_FIRST'])
    def test_decision_tick_cannot_be_used_for_instant_entry(self):
        same=Quote(T,D('1500'),D('1500.1'))
        later=Quote(T+timedelta(seconds=10),D('1504.2'),D('1504.3'))
        r=replay(ticket(),[same,later])
        self.assertNotEqual(r.outcome,'TP_FIRST')
        self.assertIsNone(r.entry_at)
    def test_post_force_tick_cannot_be_reclassified_as_tp(self):
        q=[tick(i,'1500') for i in range(60)]
        q.append(Quote(T+timedelta(minutes=59,seconds=50),D('1500'),D('1500.1')))
        q.append(Quote(T+timedelta(minutes=60,seconds=30),D('1504.5'),D('1504.6')))
        r=replay(ticket(),q)
        self.assertEqual(r.outcome,'TIME_EXIT')
        self.assertNotEqual(r.outcome,'TP_FIRST')
    def test_bracket_and_force_exit_same_timestamp_ambiguous(self):
        q=[tick(i,'1500') for i in range(60)]
        q.append(Quote(T+timedelta(minutes=60),D('1504.5'),D('1504.6')))
        r=replay(ticket(),q)
        self.assertEqual(r.outcome,'AMBIGUOUS')
        self.assertEqual(r.reason,'BRACKET_AND_FORCE_EXIT_SAME_TIMESTAMP')
    def test_portfolio_max_drawdown_halts_after_accumulated_small_losses(self):
        quotes=[]
        for i in range(70):
            quotes.extend([tick(i*2,'1500'),tick(i*2+1,'1499')])
        equity=D('1000'); tickets=[]
        for i in range(70):
            dt=T+timedelta(minutes=i*2)
            p=proposal(event_id=f'LOSS-{i}',available_at=T,decision_at=dt,
                       expires_at=dt+timedelta(minutes=1),equity_usd=equity)
            tx=Ticket(p,dt+timedelta(minutes=90))
            result=replay(tx,quotes)
            if result.net_usd is None:
                break
            tickets.append(tx)
            equity+=result.net_usd
        res=replay_portfolio(tickets,quotes)
        self.assertTrue(any(r.reason=='PORTFOLIO_MAX_DRAWDOWN_BREACH' for r in res))
        self.assertFalse(any(r.eligible_for_formal_gate for r in res))
    def test_same_timestamp_previous_close_and_next_decision_defers(self):
        a=ticket()
        q=[tick(0,'1500'),tick(1,'1504.2'),tick(2,'1500'),tick(3,'1504.2')]
        first=replay(a,q)
        second_decision=first.exit_at
        b=ticket(proposal(event_id='NEXT',decision_at=second_decision,
                          expires_at=second_decision+timedelta(minutes=3),
                          equity_usd=D('1000')+first.net_usd))
        results=replay_portfolio([b,a],q)
        self.assertEqual([r.outcome for r in results],['TP_FIRST','DEFER'])
    def test_episode_must_expire_before_forced_close(self):
        with self.assertRaises(ReplayContractError):ticket(force=2)

if __name__=='__main__':unittest.main()
