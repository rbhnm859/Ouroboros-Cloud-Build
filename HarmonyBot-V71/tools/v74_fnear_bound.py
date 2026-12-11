"""Necessary joint feasibility on observed, resolved FNEAR research actions."""
from collections import Counter, defaultdict
from datetime import datetime
from math import isfinite

DEV = {2016, 2017, 2018, 2019, 2020}
SETTLED = {"TP_FIRST", "SL_FIRST", "TIME_EXPIRE", "SESSION_EXPIRE"}


def read_fnear(lines):
    actions, hypotheses, terminals, funnel = [], {}, Counter(), Counter()
    keys = set()
    ends = 0
    for line in lines:
        for marker in ("HYPOTHESIS", "OUTCOME", "TERMINAL", "FUNNEL", "END"):
            tag = f"[FNEAR-{marker}] "
            if tag in line:
                break
        else:
            continue
        payload = line.split(tag, 1)[1].split()
        row = dict(field.split("=", 1) for field in payload if "=" in field)
        if marker == "END":
            ends += 1
            end = row
        elif marker == "HYPOTHESIS":
            event, observed, available, expiry = (datetime.fromisoformat(row[k]) for k in
                                                     ("event_at", "observed_at", "available_at", "expiry"))
            if (event.year not in DEV or not event <= observed <= available < expiry
                    or any(t.tzinfo is None or t.utcoffset().total_seconds() != 0
                           for t in (event, observed, available, expiry))
                    or row["hypothesis"] in hypotheses):
                raise ValueError("invalid FNEAR hypothesis provenance")
            hypotheses[row["hypothesis"]] = (row, available, expiry)
        elif marker == "OUTCOME":
            if row["action"] in keys:
                raise ValueError("duplicate FNEAR action")
            keys.add(row["action"])
            hypothesis, available, expiry = hypotheses[row["hypothesis"]]
            decision, close, exit_at, deadline = (datetime.fromisoformat(row[k]) for k in
                                                       ("decision", "bar_close", "exit", "expiry"))
            if (row["event"] != hypothesis["event"] or row["family"] != hypothesis["family"]
                    or decision.year not in DEV or not available < close <= decision <= exit_at
                    or not decision < deadline <= expiry or exit_at.year != decision.year):
                raise ValueError("invalid FNEAR action provenance or interval")
            if row["executed"] == "True" and row["cause"] in SETTLED:
                rr, net_r = float(row["fill_rr"]), float(row["net_r"])
                if not isfinite(net_r) or not isfinite(rr) or rr < 2 or decision >= exit_at:
                    raise ValueError("invalid resolved fill economics")
                actions.append((decision.year, row["event"], decision, exit_at, net_r,
                                row["min_cap_proxy"] == "True"))
        elif marker == "TERMINAL":
            terminals[row["family"], row["reason"]] += 1
        else:
            funnel[tuple(payload[:2])] += int(row["count"])
    if ends != 1 or end["capital"] != "false" or int(end["hypotheses"]) != len(hypotheses):
        raise ValueError("missing or inconsistent FNEAR seal")
    event_families = defaultdict(set)
    primary = {}
    for row, _, _ in hypotheses.values():
        event_families[row["event"]].add(row["family"])
        prior = primary.setdefault(row["event"], row["primary"])
        if prior != row["primary"]:
            raise ValueError("inconsistent FNEAR primary")
    if int(end["events"]) != len(event_families):
        raise ValueError("inconsistent FNEAR event count")
    return actions, {
        "events": len(event_families),
        "parent_events": sum(bool(families - {"ABCD"}) for families in event_families.values()),
        "primary": dict(Counter(primary.values())),
        "hypotheses": dict(Counter(row["family"] for row, _, _ in hypotheses.values())),
        "funnel": {"|".join(key): count for key, count in funnel.items()},
        "terminal": {"|".join(key): count for key, count in terminals.items()},
    }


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


def evaluate_log(path):
    with open(path, encoding="utf-8") as stream:
        actions, supply = read_fnear(stream)
    years = {}
    for year in sorted({a[0] for a in actions}):
        rows = [a for a in actions if a[0] == year]
        years[year] = {
            "resolved_executable_actions": len(rows),
            "resolved_min_cap_proxy_actions": sum(a[5] for a in rows),
            "unique_winning_events": len({a[1] for a in rows if a[4] > 0}),
            "A_event_unique": necessary_joint(rows, single_basket=False),
            "B_event_unique_and_nonoverlapping": necessary_joint(rows, single_basket=True),
            "C_causal_selection": "NOT VERIFIED",
        }
    return {"scope": "OBSERVED_RESOLVED_ACTIONS_ONLY", "supply": supply, "years": years,
            "avg_rr_lcb95_joint_sufficiency": "NOT VERIFIED", "promotion_gate": False}
