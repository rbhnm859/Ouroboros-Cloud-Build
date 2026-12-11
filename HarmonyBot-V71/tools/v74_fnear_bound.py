"""Necessary joint feasibility on observed, resolved FNEAR research actions."""
from collections import Counter, defaultdict
from datetime import datetime
from math import isclose, isfinite

DEV = {2016, 2017, 2018, 2019, 2020}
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


def read_fnear(lines, window=None):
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
            if (event.year not in DEV or observed.year not in DEV or not event <= first <= observed <= available < expiry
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
            if decision.year not in DEV or not available < decision < expiry or (window and not window[0] <= decision <= window[1]):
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
                actions.append((decision.year, row["event"], decision, exit_at, net_r, row["min_cap_proxy"] == "True"))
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
        **expected, "action_causes": dict(counts), "hypothesis_terminal_reasons": dict(Counter(terminal.values())),
        "parent_events": sum(bool(families - {"ABCD"}) for families in event_families.values()),
        "primary": dict(Counter(primary.values())),
        "family_hypotheses": dict(Counter(row["family"] for row, _, _ in hypotheses.values())),
        "funnel": {"|".join(key): count for key, count in funnel.items()},
    }


def control_common_rows(lines, pip_size):
    if not isfinite(pip_size) or pip_size <= 0:
        raise ValueError("invalid broker pip size")
    seen = set()
    for line in lines:
        if any(marker.lower() in line.lower() for marker in (*ERRORS, "EXCEPTION_ONBAR", "EXCEPTION_ONTICK")):
            raise ValueError("Control runtime error")
        if "[V74-R18-OUTCOME] " not in line:
            continue
        row = fields(line.split("[V74-R18-OUTCOME] ", 1)[1])
        key = (row["setup"], row["source"], row["route"])
        if row["schema"] != "V74_R18_OUTCOME_V1" or key in seen or row["cause"] == "RUNTIME_DIVERGENCE":
            raise ValueError("invalid Control evidence")
        seen.add(key)
        if utc(row["decision"]).year not in DEV or utc(row["exit"]).year not in DEV:
            raise ValueError("non-DEV Control outcome")
        if row["executed"] != "true" or row["cause"] not in SETTLED:
            continue
        cost = float(row["extra_cost_pips"]) * pip_size
        fill, stop, target = (float(row[k]) for k in ("fill", "stop", "target"))
        yield {**row, "common_r": common_r(row["dir"], fill, stop, float(row["exit_px"]), cost),
               "common_fill_rr": common_r(row["dir"], fill, stop, target, cost)}


def necessary_joint(actions, *, single_basket, minimum_n=250, solver_seconds=30):
    """Event uniqueness plus joint N, WR, MeanR and PF_R; AvgRR and LCB remain open."""
    import numpy as np
    from scipy.optimize import Bounds, LinearConstraint, milp
    from scipy.sparse import coo_matrix

    if len({a[1] for a in actions if a[4] > 0}) < (70 * minimum_n + 99) // 100:
        return {"status": "FAIL", "reason": "INSUFFICIENT_WINNING_EVENTS"}
    slots = defaultdict(list)
    for i, action in enumerate(actions):
        slots[action[1]].append(i)

    row_indices, columns, values, lower, upper = [], [], [], [], []

    def add(indices, coefficients, lo=-np.inf, hi=np.inf):
        indices = list(indices)
        row_indices.extend([len(lower)] * len(indices))
        columns.extend(indices)
        values.extend(coefficients)
        lower.append(lo)
        upper.append(hi)

    for indices in slots.values():
        add(indices, [1] * len(indices), hi=1)

    if single_basket:
        # Touching endpoints compete because callback ordering is unverified.
        active, points = set(), defaultdict(lambda: ([], []))
        for i, (_, _, start, stop, _, _) in enumerate(actions):
            points[start][0].append(i)
            points[stop][1].append(i)
        for start, stop in (points[t] for t in sorted(points)):
            active.update(start)
            if start and len(active) > 1:
                add(sorted(active), [1] * len(active), hi=1)
            active.difference_update(stop)

    n = len(actions)
    returns = np.array([action[4] for action in actions])
    add(range(n), np.ones(n), lo=minimum_n)
    add(range(n), (returns > 0).astype(float) - .70, lo=0)
    add(range(n), returns - .90, lo=0)
    add(range(n), np.where(returns > 0, returns, returns * 3.30), lo=0)
    matrix = coo_matrix((values, (row_indices, columns)), shape=(len(lower), n)).tocsc()
    result = milp(np.zeros(n), integrality=np.ones(n), bounds=Bounds(0, 1),
                  constraints=LinearConstraint(matrix, lower, upper),
                  options={"time_limit": solver_seconds})
    if result.status == 2:
        return {"status": "FAIL", "reason": "JOINT_N_WR_MEAN_R_PF_R_INFEASIBLE"}
    if result.x is not None:
        x = np.rint(result.x)
        lhs = matrix @ x
        if np.all(x >= 0) and np.all(x <= 1) and np.all(lhs >= np.array(lower)-1e-8) and np.all(lhs <= np.array(upper)+1e-8):
            return {"status": "NECESSARY CONDITIONS PASS", "joint_sufficiency": "NOT VERIFIED"}
    return {"status": "NOT VERIFIED", "reason": str(result.message)}


def evaluate_log(path, *, expected_years, window=None):
    expected_years = set(expected_years)
    if not expected_years or not expected_years <= DEV:
        raise ValueError("explicit authorized DEV years required")
    with open(path, encoding="utf-8") as stream:
        actions, supply = read_fnear(stream, window)
    if not {a[0] for a in actions} <= expected_years:
        raise ValueError("unexpected evaluation year")
    years = {}
    for year in sorted(expected_years):
        rows = [a for a in actions if a[0] == year]
        years[year] = {
            "status": "NOT VERIFIED" if window else ("FAIL" if not rows else "NOT VERIFIED"),
            "resolved_executable_actions": len(rows),
            "resolved_min_cap_proxy_actions": sum(a[5] for a in rows),
            "unique_winning_events": len({a[1] for a in rows if a[4] > 0}),
            "A_event_unique": "NOT RUN_SHORT_WINDOW" if window else necessary_joint(rows, single_basket=False),
            "B_event_unique_and_nonoverlapping": "NOT RUN_SHORT_WINDOW" if window else necessary_joint(rows, single_basket=True),
            "C_causal_selection": "NOT VERIFIED",
        }
    return {"scope": "M1_SHORT_WINDOW_DIAGNOSTIC" if window else "OBSERVED_RESOLVED_ACTIONS_ONLY",
            "evidence_status": "PASS", "supply": supply, "years": years,
            "avg_rr_lcb95_joint_sufficiency": "NOT VERIFIED", "promotion_gate": False}
