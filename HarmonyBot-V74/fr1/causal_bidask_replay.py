#!/usr/bin/env python3
"""V74 FR3: deterministic, fail-closed, event-native research replay.

Only models executable quote-side first passage. This does NOT attest broker fills,
market data provenance, cTrader parity, or profitability. No live trading API.
"""
from __future__ import annotations

from dataclasses import dataclass, replace
from datetime import datetime, timezone, timedelta
from decimal import Decimal
import re
from typing import Sequence

from dual_horizon_research import Proposal, assess, utc, value

# Fail closed for unobserved order-entry latency and missing tick coverage.
MAX_QUOTE_GAP = timedelta(seconds=60)


class ReplayContractError(ValueError):
    pass


@dataclass(frozen=True)
class Quote:
    at: datetime
    bid: Decimal
    ask: Decimal

    def __post_init__(self):
        try:
            utc(self.at)
            b, a = value(self.bid), value(self.ask)
        except Exception as exc:
            raise ReplayContractError('invalid time or executable quote') from exc
        if b <= 0 or a < b:
            raise ReplayContractError('nonpositive or crossed bid/ask')


@dataclass(frozen=True)
class Ticket:
    """An event candidate. Exit command must precede actual broker market close."""
    proposal: Proposal
    force_exit_at: datetime
    priority: int = 100
    source_sha256: str | None = None
    source_kind: str = 'SYNTHETIC'

    def __post_init__(self):
        p = self.proposal
        if not isinstance(p, Proposal):
            raise ReplayContractError('invalid proposal')
        if not utc(p.decision_at) < utc(self.force_exit_at) < utc(p.broker_horizon_close_at):
            raise ReplayContractError('forced exit must be before actual broker close')
        if utc(p.expires_at) >= utc(self.force_exit_at):
            raise ReplayContractError('entry must expire before forced exit')
        if not isinstance(self.priority, int) or isinstance(self.priority, bool) or self.priority < 0:
            raise ReplayContractError('unregistered negative/invalid selection priority')
        if self.source_kind not in ('SYNTHETIC','SOURCE_UNVERIFIED','HASH_DECLARED_UNVERIFIED'):
            raise ReplayContractError('unknown source type')
        if self.source_kind == 'HASH_DECLARED_UNVERIFIED':
            if not isinstance(self.source_sha256,str) or not re.fullmatch('[0-9a-f]{64}',self.source_sha256):
                raise ReplayContractError('missing pinned source sha256')
        elif self.source_sha256 is not None:
            raise ReplayContractError('no unsupported source fingerprint claims')


@dataclass(frozen=True)
class ReplayResult:
    event_id: str
    family: str
    horizon: str
    outcome: str
    reason: str
    entry_at: datetime | None = None
    exit_at: datetime | None = None
    units: Decimal | None = None
    net_usd: Decimal | None = None
    realized_r: Decimal | None = None
    risk_budget_breached: bool = False
    research_only: bool = True
    executable_broker_fill_verified: bool = False
    eligible_for_formal_gate: bool = False


def _result(t, outcome, reason, **fields):
    p=t.proposal
    return ReplayResult(p.event_id,p.family,p.horizon,outcome,reason,**fields)


def _verify_quotes(ticks: Sequence[Quote]):
    if isinstance(ticks,(str,bytes)):
        raise ReplayContractError('not a quote sequence')
    prev = None
    duplicates = False
    for q in ticks:
        if not isinstance(q,Quote):
            raise ReplayContractError('invalid quote record')
        stamp=utc(q.at)
        if prev is not None and stamp<prev:
            raise ReplayContractError('nonmonotonic tick ordering')
        if prev is not None and stamp == prev:
            duplicates = True
        prev=stamp
    return duplicates


def replay(t: Ticket, ticks: Sequence[Quote]) -> ReplayResult:
    """Market-entry-only execution model with strict quote-side exit ordering.

    No limit fill assumption is made. Every result is unverified research, never
    a proof a broker would have filled. Unknown ordering or missing exit =>
    AMBIGUOUS/CENSORED, never silently counted as a win or a loss.
    """
    if not isinstance(t,Ticket):
        raise ReplayContractError('invalid ticket')
    ticks=tuple(ticks)
    if _verify_quotes(ticks):
        return _result(t,'AMBIGUOUS','DUPLICATE_TICK_TIME_WITHOUT_SEQUENCE')
    p=t.proposal
    deadline=utc(t.force_exit_at)
    market_close=utc(p.broker_horizon_close_at)
    dec=utc(p.decision_at)
    expires=utc(p.expires_at)
    if not ticks:
        return _result(t,'CENSORED','NO_QUOTE_COVERAGE')
    if utc(ticks[-1].at)<dec:
        return _result(t,'CENSORED','DATA_ENDS_BEFORE_DECISION')

    fill = None
    eligible = None
    accepted_quote = None
    units = None
    for i,q in enumerate(ticks):
        tm=utc(q.at)
        # Same-time quote has no causal ordering proof relative to a decision.
        if tm<=dec:
            continue
        if tm>expires:
            break
        if tm>=deadline:
            break
        if tm-dec>MAX_QUOTE_GAP:
            return _result(t,'CENSORED','ENTRY_QUOTE_LATENCY_UNVERIFIED')
        # Re-evaluate risk on the FIRST executable quote after decision. No
        # retroactive search for a more profitable quote or improved margin.
        proposed=replace(p,bid=value(q.bid),ask=value(q.ask))
        eligible=assess(proposed)
        if eligible['status']!='ELIGIBLE_FOR_RESEARCH':
            return _result(t,'REJECT',eligible['reason'])
        fill=i
        accepted_quote=q
        units=value(eligible['units'])
        break
    if fill is None:
        if utc(ticks[-1].at)<=expires:
            return _result(t,'CENSORED','MISSING_QUOTES_THROUGH_ENTRY_EXPIRY')
        return _result(t,'NO_FILL','NO_ENTRY_QUOTE_BEFORE_EXPIRY')

    entry_at=utc(accepted_quote.at)
    exit_bid=value(accepted_quote.bid)
    exit_ask=value(accepted_quote.ask)
    stop=value(p.stop)
    target=value(p.target)
    # Bracket cannot be assigned an ordered exit from the same quote tick
    # as its entry without actual broker fill and acknowledgement timestamps.
    if (p.side=='BUY' and (exit_bid<=stop or exit_bid>=target)) or (
        p.side=='SELL' and (exit_ask>=stop or exit_ask<=target)):
        return _result(t,'AMBIGUOUS','BRACKET_TOUCHED_ON_ENTRY_QUOTE',entry_at=entry_at,units=units)

    buy=p.side=='BUY'
    cost_fee=value(p.roundtrip_fee_usd_per_unit)+value(p.swap_usd_per_unit)
    entry_slip=value(p.entry_slippage_usd_per_unit)
    exit_slip=value(p.exit_slippage_usd_per_unit)
    quoted_entry=value(accepted_quote.ask if buy else accepted_quote.bid)
    executed_entry=quoted_entry+(entry_slip if buy else -entry_slip)
    planned_loss=value(eligible['planned_loss_usd'])
    budget=value(p.equity_usd)*(Decimal('.005') if p.horizon=='DAY' else Decimal('.010'))

    def close(q, label):
        actual_exit=value(q.bid if buy else q.ask)+(-exit_slip if buy else exit_slip)
        net=(actual_exit-executed_entry if buy else executed_entry-actual_exit)*units-cost_fee*units
        return _result(t,label,'ORDERED_MODELLED_BID_ASK_FIRST_PASSAGE',entry_at=entry_at,
                       exit_at=utc(q.at),units=units,net_usd=net,
                       realized_r=net/planned_loss,risk_budget_breached=(-net>budget))

    previous_at=entry_at
    for q in ticks[fill+1:]:
        tm=utc(q.at)
        if tm>=market_close:
            return _result(t,'CENSORED','BROKER_CLOSE_REACHED_WITHOUT_EXECUTABLE_EXIT',
                           entry_at=entry_at,units=units)
        if tm-previous_at>MAX_QUOTE_GAP:
            return _result(t,'AMBIGUOUS','UNOBSERVED_PRICE_PATH_TICK_GAP',
                           entry_at=entry_at,units=units)
        previous_at=tm
        observable=value(q.bid if buy else q.ask)
        # A scheduled force-exit command precedes later quote observations.
        # Do not reclassify a post-deadline price move as TP_FIRST/SL_FIRST.
        if tm>=deadline:
            if tm==deadline and ((observable<=stop if buy else observable>=stop) or
                                 (observable>=target if buy else observable<=target)):
                return _result(t,'AMBIGUOUS','BRACKET_AND_FORCE_EXIT_SAME_TIMESTAMP',
                               entry_at=entry_at,units=units)
            return close(q,'TIME_EXIT')
        if (observable<=stop if buy else observable>=stop):
            return close(q,'SL_FIRST')
        if (observable>=target if buy else observable<=target):
            return close(q,'TP_FIRST')
    return _result(t,'CENSORED','NO_EXIT_QUOTE_AT_SCHEDULED_FORCE_EXIT',
                   entry_at=entry_at,units=units)


def replay_portfolio(candidates: Sequence[Ticket], ticks: Sequence[Quote]):
    """One active basket, one selected hypothesis per physical event.

    Priority is registered before replay and independent of future PnL. On
    unresolved prior trades, reject all later candidates conservatively.
    """
    items=tuple(candidates)
    for c in items:
        if not isinstance(c,Ticket):
            raise ReplayContractError('non-ticket candidate')
    ordered=sorted(items,key=lambda t:(utc(t.proposal.decision_at),t.proposal.event_id,t.priority,t.proposal.family,t.proposal.horizon))
    seen=set()
    active_until=None
    halt_reason=None
    expected_equity=None
    peak_equity=None
    results=[]
    for t in ordered:
        p=t.proposal
        if p.event_id in seen:
            results.append(_result(t,'REJECT','ALTERNATE_HYPOTHESIS_SAME_EVENT'))
            continue
        seen.add(p.event_id)
        if halt_reason is not None:
            results.append(_result(t,'REJECT',halt_reason))
            continue
        if active_until is not None and utc(p.decision_at)<=active_until:
            results.append(_result(t,'DEFER','ONE_ACTIVE_BASKET'))
            continue
        if expected_equity is not None and value(p.equity_usd)!=expected_equity:
            halt_reason='ACCOUNT_EQUITY_SNAPSHOT_NOT_RECONCILED'
            results.append(_result(t,'REJECT',halt_reason))
            continue
        r=replay(t,ticks)
        results.append(r)
        if r.entry_at is not None:
            if r.exit_at is None:
                halt_reason='PRIOR_BASKET_OUTCOME_UNRESOLVED'
            else:
                active_until=r.exit_at
                if peak_equity is None:
                    peak_equity=value(p.equity_usd)
                expected_equity=value(p.equity_usd)+r.net_usd
                peak_equity=max(peak_equity,expected_equity)
                if expected_equity<=0 or (peak_equity-expected_equity)/peak_equity>Decimal('.10'):
                    halt_reason='PORTFOLIO_MAX_DRAWDOWN_BREACH'
                elif r.risk_budget_breached:
                    halt_reason='PRIOR_RISK_BUDGET_BREACH'
    return tuple(results)
