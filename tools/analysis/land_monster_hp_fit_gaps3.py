#!/usr/bin/env python3
"""Open-world land monster HP and kill EXP fit (docs/content-sources.md "Gaps 3 import").

Reproducible, stdlib only:  python tools/analysis/land_monster_hp_fit_gaps3.py [--write]

The 2005-03-25 17173 table (data/game/research/gaps3_land_monster_hp.csv, rows from n850_766716.html: 137 land monsters,
level 0-100, with HP, kill EXP, attack, defence, accuracy, dodge, type) documents every open-world land monster of the
2007 research list. ContentGen keeps those HP and EXP values exactly; this fit only serves the land monsters the table
does not list (research-scaled spawns, 0.70 quest targets in the open world, wave adds without a documented HP, research
rows the 2005 table lacks). Candidates are compared by leave-one-out error over all 137 points.
--write stores the chosen coefficients and the kill EXP curve in data/game/research/land_monster_hp_fit_gaps3.json.
"""
import csv, json, math, os, re, statistics, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
RESEARCH = os.path.join(ROOT, "data", "game", "research")
OUT = os.path.join(RESEARCH, "land_monster_hp_fit_gaps3.json")
TABLE = "n850_766716"


def points():
    pts = []
    with open(os.path.join(RESEARCH, "gaps3_land_monster_hp.csv"), encoding="utf-8") as f:
        for r in csv.DictReader(f):
            if TABLE not in r["source_url"]:
                continue
            n = r["notes"]
            st = re.search(r"Atk=(\d+) Def=(\d+) Acc=(\d+) Dod=(\d+)", n)
            typ = re.search(r"Type=([^ |]+)", n).group(1)
            exp = int(re.search(r"KillEXP=(\d+)", n).group(1))
            rank = "big" if "大B" in typ else "mini" if "小B" in typ else "normal"
            pts.append(dict(name=r["monster"], L=int(r["level"]), hp=int(r["hp"]), exp=exp, A=int(st.group(1)), D=int(st.group(2)),
                            rank=rank, prison="Prison" in r["monster"]))
    return pts


def solve(X, y):
    # normal equations, Gauss-Jordan (stdlib only)
    n = len(X[0])
    M = [[sum(X[k][i] * X[k][j] for k in range(len(X))) for j in range(n)] + [sum(X[k][i] * y[k] for k in range(len(X)))] for i in range(n)]
    for c in range(n):
        p = max(range(c, n), key=lambda r: abs(M[r][c]))
        if abs(M[p][c]) < 1e-12:
            raise ValueError("singular")
        M[c], M[p] = M[p], M[c]
        for r in range(n):
            if r != c:
                f = M[r][c] / M[c][c]
                M[r] = [a - f * b for a, b in zip(M[r], M[c])]
    return [M[i][n] / M[i][i] for i in range(n)]


def rank_terms(p):
    return [1.0 if p["rank"] == "mini" else 0.0, 1.0 if p["rank"] == "big" else 0.0]


MODELS = {
    "log-linear atk+def": lambda p: [1.0, math.log(max(1, p["A"])), math.log(p["D"] + 1)] + rank_terms(p),
    "log-linear level": lambda p: [1.0, math.log(p["L"] + 1)] + rank_terms(p),
    "log-linear level+atk+def": lambda p: [1.0, math.log(p["L"] + 1), math.log(max(1, p["A"])), math.log(p["D"] + 1)] + rank_terms(p),
    "quadratic ln level": lambda p: [1.0, math.log(p["L"] + 1), math.log(p["L"] + 1) ** 2] + rank_terms(p),
    "atk+def+ln level squared": lambda p: [1.0, math.log(max(1, p["A"])), math.log(p["D"] + 1), math.log(p["L"] + 1) ** 2] + rank_terms(p),
    "quadratic ln level+atk+def": lambda p: [1.0, math.log(p["L"] + 1), math.log(p["L"] + 1) ** 2, math.log(max(1, p["A"])), math.log(p["D"] + 1)] + rank_terms(p),
    "cubic ln level": lambda p: [1.0, math.log(p["L"] + 1), math.log(p["L"] + 1) ** 2, math.log(p["L"] + 1) ** 3] + rank_terms(p),
}
# Named terms of each model (ContentGen LandHpFit.OpenWorld evaluates them by name).
TERMS = {
    "log-linear atk+def": ["Intercept", "LnAtk", "LnDef1"],
    "log-linear level": ["Intercept", "LnLevel1"],
    "log-linear level+atk+def": ["Intercept", "LnLevel1", "LnAtk", "LnDef1"],
    "quadratic ln level": ["Intercept", "LnLevel1", "LnLevel1Sq"],
    "atk+def+ln level squared": ["Intercept", "LnAtk", "LnDef1", "LnLevel1Sq"],
    "quadratic ln level+atk+def": ["Intercept", "LnLevel1", "LnLevel1Sq", "LnAtk", "LnDef1"],
    "cubic ln level": ["Intercept", "LnLevel1", "LnLevel1Sq", "LnLevel1Cube"],
}


def fit(model, data):
    X = [MODELS[model](p) for p in data]
    y = [math.log(p["hp"]) for p in data]
    return solve(X, y)


def predict(model, beta, p):
    return sum(b * x for b, x in zip(beta, MODELS[model](p)))


def errors(model, beta, data):
    res = [math.log(p["hp"]) - predict(model, beta, p) for p in data]
    pct = [abs(math.exp(-r) - 1) * 100 for r in res]
    return math.sqrt(sum(r * r for r in res) / len(res)), statistics.median(pct), max(pct), res


def loo(model, data):
    res = []
    for i in range(len(data)):
        rest = data[:i] + data[i + 1:]
        beta = fit(model, rest)
        res.append(math.log(data[i]["hp"]) - predict(model, beta, data[i]))
    pct = [abs(math.exp(-r) - 1) * 100 for r in res]
    return math.sqrt(sum(r * r for r in res) / len(res)), statistics.median(pct), max(pct)


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    pts = points()
    # The level-100 Guardian Beast is a stated x10 special (report Q1.2); it would drag the big-boss term, so it is left out.
    data = [p for p in pts if not p["name"].startswith("Guardian Beast")]
    print(f"{len(pts)} documented 17173 rows; fitted on {len(data)} (Guardian Beast x10 special left out)")
    print(f"{'model':<28}{'RMSE':>8}{'med %':>8}{'max %':>8} | {'LOO':>8}{'med %':>8}{'max %':>8}")
    table = []
    for model in MODELS:
        beta = fit(model, data)
        rm, med, mx, _ = errors(model, beta, data)
        lo = loo(model, data)
        table.append((model, beta, rm, med, mx, lo))
        print(f"{model:<28}{rm:8.3f}{med:8.1f}{mx:8.1f} | {lo[0]:8.3f}{lo[1]:8.1f}{lo[2]:8.1f}")
    model, beta, rm, med, mx, lo = min(table, key=lambda t: t[5][0])
    print(f"\nchosen (lowest LOO RMSE): {model}")
    names = TERMS[model]
    terms = dict(zip(names, beta[:len(names)]))
    mini, big = beta[len(names)], beta[len(names) + 1]
    print("  ln HP = " + " + ".join(f"{v:.4f} {k}" for k, v in terms.items()) + f" [+ {mini:.4f} mini-boss] [+ {big:.4f} area boss]")
    levels = [p["L"] for p in data]
    curve_hp = [round(math.exp(predict(model, beta, dict(L=l, A=1, D=0, rank="normal")))) for l in range(0, 121, 10)]
    print("  normal HP at levels 0,10,..,120 (levels past the fit range are clamped by ContentGen):", curve_hp)
    _, _, _, res = errors(model, beta, data)
    worst = sorted(zip(data, res), key=lambda t: -abs(t[1]))[:6]
    for p, r in worst:
        print(f"    worst: {p['name'][:40]:<40} L{p['L']:>3} A={p['A']:>4} D={p['D']:>4} doc {p['hp']:>6} fit {round(math.exp(math.log(p['hp']) - r)):>6} ({(math.exp(-r) - 1) * 100:+.0f} %)")
    # Kill EXP: the table's normal-mob EXP by level (one value per level), mini-boss x5, area boss x7.5 (report Q1.2).
    normal = {}
    for p in pts:
        if p["rank"] == "normal" and not p["prison"]:
            normal.setdefault(p["L"], set()).add(p["exp"])
    curve = {str(level): sorted(values)[len(values) // 2] for level, values in sorted(normal.items())}
    ratios = {"mini": [], "big": []}
    for p in pts:
        if p["rank"] in ratios and p["L"] in normal and not p["name"].startswith("Guardian Beast"):
            ratios[p["rank"]].append(p["exp"] / sorted(normal[p["L"]])[0])
    for k, v in ratios.items():
        print(f"  kill EXP {k} / normal of its level: n={len(v)} median x{statistics.median(v):.2f} (min x{min(v):.2f}, max x{max(v):.2f})")
    all_a = [p["A"] for p in data]
    all_d = [p["D"] for p in data]
    candidates = {t[0]: {"RmseLn": round(t[2], 4), "LooRmseLn": round(t[5][0], 4), "LooMedianPercent": round(t[5][1], 1), "LooMaxPercent": round(t[5][2], 1)} for t in table}
    out = {
        "Note": "Written by tools/analysis/land_monster_hp_fit_gaps3.py --write; see docs/content-sources.md 'Gaps 3 import'. Do not edit by hand.",
        "Model": "ln HP = sum of Terms (LnLevel1 = ln(level+1) with the level clamped to LevelMax, LnLevel1Sq/Cube its powers, LnAtk = ln Atk, LnDef1 = ln(Def+1)); bosses + MiniBoss; open-world land monsters the 2005 17173 table does not list",
        "Chosen": model,
        "Terms": {k: round(v, 5) for k, v in terms.items()},
        "MiniBoss": round(mini, 4), "AreaBoss": round(big, 4), "LevelMax": 120,
        "LevelMaxNote": f"fitted on levels {min(levels)}-{max(levels)}; the curve rises monotonically from level 2 and is extrapolated to the 0.70 cap 120",
        "BossFactor": round(math.exp(mini), 3), "AreaBossFactor": round(math.exp(big), 3),
        "FitRange": {"AttackMin": min(all_a), "AttackMax": max(all_a), "DefenceMin": min(all_d), "DefenceMax": max(all_d)},
        "Points": len(data), "RmseLn": round(rm, 4), "MedianPercent": round(med, 1), "MaxPercent": round(mx, 1),
        "LooRmseLn": round(lo[0], 4), "LooMedianPercent": round(lo[1], 1), "LooMaxPercent": round(lo[2], 1),
        "Candidates": candidates,
        "KillExp": {"Normal": curve, "MiniBossFactor": 5.0, "AreaBossFactor": 7.5,
                    "Note": "normal-mob kill EXP per level of the 2005 17173 table; unlisted levels interpolate linearly, past the last level the last slope continues"},
    }
    if "--write" in sys.argv:
        with open(OUT, "w", encoding="utf-8", newline="\n") as f:
            json.dump(out, f, indent=2, ensure_ascii=False)
            f.write("\n")
        print("wrote", os.path.relpath(OUT, ROOT))
    else:
        print(json.dumps(out, indent=2, ensure_ascii=False))


if __name__ == "__main__":
    main()
