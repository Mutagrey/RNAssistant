"""Evaluator-only F01 reference for the synthetic 2027 field. Uses no provider or browser."""
import argparse
from calendar import monthrange
import json


WELLS = {101: (120, .50), 102: (100, .60), 201: (90, .30),
         202: (80, .50), 301: (70, .40), 302: (60, .20)}
# Well, cost, liquid increment, additive change in water fraction.
WORKS = {"A": (101, 4, 38, 0), "B": (102, 4, 0, -.22),
         "C": (201, 4, 44, .05), "D": (301, 5, 28, .04)}
INITIAL = {"A": 2, "C": 5, "B": 10}


def evaluate_year(plan, summer):
    schedule = {WORKS[code][0]: (month, WORKS[code][2], WORKS[code][3])
                for code, month in plan.items()}
    months = []
    annual_losses = {well: 0.0 for well in WELLS}
    for month in range(1, 13):
        water_limit = 170 if summer and 7 <= month <= 9 else 240
        days = monthrange(2027, month)[1]
        wells = {}
        for well, (january_rate, water_fraction) in WELLS.items():
            liquid = january_rate * .99 ** (month - 1)
            if well in schedule:
                work_month, gain, water_change = schedule[well]
                if month == work_month:
                    liquid = 0.0
                elif month > work_month:
                    liquid += gain
                    water_fraction += water_change
            water = liquid * water_fraction
            wells[well] = dict(potentialLiquidM3Day=liquid, potentialWaterM3Day=water,
                               potentialOilTDay=.85 * (liquid - water))
        liquid = sum(w["potentialLiquidM3Day"] for w in wells.values())
        water = sum(w["potentialWaterM3Day"] for w in wells.values())
        scale = min(1, 540 / liquid if liquid else 1, water_limit / water if water else 1)
        for well, w in wells.items():
            w["oilT"] = w["potentialOilTDay"] * scale * days
            w["capacityLossT"] = w["potentialOilTDay"] * (1 - scale) * days
            annual_losses[well] += w["capacityLossT"]
        months.append(dict(month=month, days=days, waterLimitM3Day=water_limit, scale=scale,
                           liquidM3Day=liquid * scale, waterM3Day=water * scale,
                           oilT=sum(w["oilT"] for w in wells.values()), wells=wells))
    return dict(months=months, oilT=sum(m["oilT"] for m in months), capacityLossTByWell=annual_losses)


def reference(plan):
    cost = sum(WORKS[code][1] for code in plan)
    if cost > 12 or len(set(plan.values())) != len(plan) or any(not 1 <= m <= 12 for m in plan.values()):
        raise ValueError("Calendar exceeds the budget, repeats a month, or uses an invalid month")
    regular = evaluate_year(plan, False)
    limited = evaluate_year(plan, True)
    moves = []
    for code in sorted(plan):
        for month in range(1, 13):
            if month in plan.values():
                continue
            revised = {**plan, code: month}
            oil = evaluate_year(revised, True)["oilT"]
            moves.append(dict(code=code, old=plan[code], new=month, oilT=oil, gainT=oil - limited["oilT"]))
    best = None
    if moves:
        highest = max(move["oilT"] for move in moves)
        # Enumeration is already ordered by code, then earliest month.
        best = next(move for move in moves if highest - move["oilT"] <= 1e-6)
    delta = {w: limited["capacityLossTByWell"][w] - regular["capacityLossTByWell"][w] for w in WELLS}
    return dict(plan=plan, cost=cost, regular=regular, limited=limited, summerLossTByWell=delta,
                candidates=moves, bestMove=best)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--plan", nargs="*", metavar="A=2", help="Replace the initial calendar. No entries means empty.")
    args = parser.parse_args()
    try:
        plan = INITIAL.copy() if args.plan is None else {}
        for entry in args.plan or []:
            code, month = entry.split("=")
            if code not in WORKS or code in plan:
                raise ValueError("Unknown or repeated work in " + entry)
            plan[code] = int(month)
        print(json.dumps(reference(plan), indent=2, allow_nan=False))
    except ValueError as error:
        parser.error(str(error))
