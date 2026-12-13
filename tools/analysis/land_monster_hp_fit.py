#!/usr/bin/env python3
"""Land monster HP fit (docs/content-sources.md "Land monster HP fit").

Reproducible, stdlib only:  python tools/analysis/land_monster_hp_fit.py [--write]

Fits ln HP = f(level, attack, defence) to every land-combat HP line the research documents with its stats:
  * 2007 boarding captains (lured / privateer pirate bosses) and battlefield flagship captains
    (data/game/research/gaps2_land_monster_hp.csv, 52pk 2007-03-26 + 17173 2007-04-12),
  * 2007 patrol world-boss captains (data/game/research/sec2_sea_npcs_and_bosses.csv boss_char_stats) -> boss factor,
  * 0.70 instance monsters with a documented HP (Hurricane 1F miners, floor bosses; already kept exactly by ContentGen;
    read from data/game/generated/monsters.json, whose Level/Attack/Defence the HP fit does not change) -> 0.70 factors.
Identical stat lines (two captains of one ship rank) count once. Candidates are compared by leave-one-out error.
--write stores the chosen coefficients in data/game/research/land_monster_hp_fit.json (read by ContentGen).
"""
import csv, json, math, os, re, sys, statistics

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
RESEARCH = os.path.join(ROOT, "data", "game", "research")
OUT = os.path.join(RESEARCH, "land_monster_hp_fit.json")


def rows(path):
    with open(path, encoding="utf-8") as f:
        return list(csv.DictReader(f))


def num(pattern, text):
    m = re.search(pattern, text or "")
    return int(m.group(1).replace(",", "")) if m else None


# ------------------------------------------------------------------ documented points
def documented():
    pts, seen = [], set()
    for r in rows(os.path.join(RESEARCH, "gaps2_land_monster_hp.csv")):
        cat = r["category"]
        if cat.startswith("boarding captain"):
            kind = "captain"
        elif cat.startswith("battlefield flagship captain"):
            kind = "battlefield"
        else:
            continue
        a, d = num(r"Atk (\d+)", r["notes"]), num(r"Def (\d+)", r["notes"])
        # Level equivalent: the land table's dodge equals the level for most rows; battlefield captains print "--" except rank 10.
        dodge = num(r"Dodge (\d+)", r["notes"]) or (num(r"rank 10: \d+/(\d+)", r["notes"]) if r["level"].strip() == "rank 10" else None)
        hp = int(r["hp"])
        key = (kind, a, d, hp)
        if key in seen:
            continue
        seen.add(key)
        pts.append(dict(name=r["monster_en"], kind=kind, A=a, D=d, L=dodge, hp=hp, src="gaps2_land_monster_hp (" + r["source_date_or_version"] + ")"))
    for r in rows(os.path.join(RESEARCH, "sec2_sea_npcs_and_bosses.csv")):
        s = r["boss_char_stats"]
        if "World Boss" not in r["category"] or not s.strip():
            continue
        a, d, hp = num(r"Atk (\d+)", s), num(r"Def (\d+)", s), num(r"HP (\d+)", s)
        key = ("worldboss", a, d, hp)
        if key in seen:
            continue
        seen.add(key)
        pts.append(dict(name=r["name_en"], kind="worldboss", A=a, D=d, L=num(r"Dodge (\d+)", s), hp=hp, src="sec2_sea_npcs_and_bosses (" + r["source_date_or_version"] + ")"))
    # Patrol world-boss captains: dodge from the gaps2 lines (sec2 omits it for some).
    for r in rows(os.path.join(RESEARCH, "gaps2_land_monster_hp.csv")):
        if r["category"].startswith("patrol world boss captain"):
            hp, dodge = int(r["hp"]), num(r"Dodge (\d+)", r["notes"])
            for p in pts:
                if p["kind"] == "worldboss" and p["hp"] == hp and p["L"] is None:
                    p["L"] = dodge
    gen = os.path.join(ROOT, "data", "game", "generated", "monsters.json")
    with open(gen, encoding="utf-8") as f:
        spawns = json.load(f)["Spawns"]
    for m in spawns:
        s = m["Source"]
        if m.get("SummonedBy") or not (re.search(r"; HP \d+ \(was", s) or (m.get("Boss") and re.search(r"; HP \d+ research", s))):
            continue
        tier = "boss070" if "floor boss" in s else "elite070" if "elite" in s else "normal070"
        key = (tier, m["Name"])
        if key in seen:
            continue
        seen.add(key)
        pts.append(dict(name=m["Name"], kind=tier, A=m["Attack"], D=m["Defence"], L=m["Level"], hp=m["Hp"], src="generated monsters.json (documented, kept)"))
    return pts


# ------------------------------------------------------------------ least squares (normal equations, tiny n)
def solve(X, y):
    k = len(X[0])
    M = [[sum(r[i] * r[j] for r in X) for j in range(k)] + [sum(r[i] * t for r, t in zip(X, y))] for i in range(k)]
    for c in range(k):
        p = max(range(c, k), key=lambda i: abs(M[i][c]))
        M[c], M[p] = M[p], M[c]
        if abs(M[c][c]) < 1e-12:
            raise ValueError("singular")
        for i in range(k):
            if i != c:
                f = M[i][c] / M[c][c]
                M[i] = [a - f * b for a, b in zip(M[i], M[c])]
    return [M[i][k] / M[i][i] for i in range(k)]


def rule(p):
    return 20 + 8 * p["A"] + 4 * p["D"]


MODELS = {
    # name: (feature list, needs level)
    "rule x k (current shape, 20+8A+4D)": (lambda p: [1.0], lambda p: math.log(rule(p)), False),
    "log-linear atk+def": (lambda p: [1.0, math.log(p["A"]), math.log(p["D"] + 1)], None, False),
    "log-linear level+atk+def": (lambda p: [1.0, math.log(p["L"] + 1), math.log(p["A"]), math.log(p["D"] + 1)], None, True),
    "level only": (lambda p: [1.0, math.log(p["L"] + 1)], None, True),
    "atk only": (lambda p: [1.0, math.log(p["A"])], None, False),
    "piecewise rule (knot at median)": ("piecewise", None, False),
}


def design(name, pts, knot):
    feats, offset, _ = MODELS[name]
    if feats == "piecewise":
        f = lambda p: [1.0, math.log(rule(p)), max(0.0, math.log(rule(p)) - knot)]
        offset = None
    else:
        f = feats
    return f, offset


def fit(name, pts, factors, knot):
    f, offset = design(name, pts, knot)
    X = [f(p) + [1.0 if p["kind"] == k else 0.0 for k in factors] for p in pts]
    y = [math.log(p["hp"]) - (offset(p) if offset else 0.0) for p in pts]
    beta = solve(X, y)
    pred = lambda p: sum(b * x for b, x in zip(beta, f(p) + [1.0 if p["kind"] == k else 0.0 for k in factors])) + (offset(p) if offset else 0.0)
    return beta, pred


def errors(pts, pred):
    res = [math.log(p["hp"]) - pred(p) for p in pts]
    pct = sorted(abs(math.exp(-r) - 1) * 100 for r in res)  # |predicted/doc - 1|
    return math.sqrt(sum(r * r for r in res) / len(res)), statistics.median(pct), max(pct), res


def loo(name, pts, factors, knot):
    res = []
    for i, p in enumerate(pts):
        rest = pts[:i] + pts[i + 1:]
        fs = [k for k in factors if any(q["kind"] == k for q in rest)]
        try:
            _, pred = fit(name, rest, fs, knot)
        except ValueError:
            return None
        if p["kind"] in factors and p["kind"] not in fs:
            return None
        res.append(math.log(p["hp"]) - pred(p))
    pct = sorted(abs(math.exp(-r) - 1) * 100 for r in res)
    return math.sqrt(sum(r * r for r in res) / len(res)), statistics.median(pct), max(pct)


def main():
    pts = documented()
    base = [p for p in pts if p["kind"] in ("captain", "battlefield", "worldboss")]
    with_level = [p for p in base if p["L"] is not None]
    knot = statistics.median(math.log(rule(p)) for p in base)
    print("documented points (unique stat lines):")
    for p in pts:
        print(f"  {p['kind']:<11} {p['name'][:38]:<38} L={p['L']!s:>4} A={p['A']:>4} D={p['D']:>4} HP={p['hp']:>8}  {p['src']}")
    print(f"\n2007 family: {len(base)} lines ({len(with_level)} with a level equivalent = documented dodge; land table: dodge = level)")
    print("factors: wb = patrol world-boss captains (boss multiplier), bf = battlefield flagship captains (own intercept)")
    print(f"{'model':<34}{'factors':<8}{'set':<6}{'n':>3}  {'RMSE ln':>8} {'med %':>6} {'max %':>6} | {'LOO RMSE':>8} {'LOO med%':>8} {'LOO max%':>8}")
    table = []
    for factors_name, factors in (("wb", ["worldboss"]), ("wb+bf", ["worldboss", "battlefield"])):
        for name, (_, _, needs_level) in MODELS.items():
            for set_name, data in (("all", base), ("level", with_level)):
                if needs_level and set_name == "all":
                    continue
                try:
                    beta, pred = fit(name, data, factors, knot)
                except ValueError:
                    continue
                rm, med, mx, _ = errors(data, pred)
                lo = loo(name, data, factors, knot)
                table.append(dict(model=name, factors=factors, set=set_name, n=len(data), rmse=rm, med=med, max=mx, loo=lo, beta=beta))
                los = f"{lo[0]:8.3f} {lo[1]:8.1f} {lo[2]:8.1f}" if lo else "     n/a (a factor has one row)"
                print(f"{name[:33]:<34}{factors_name:<8}{set_name:<6}{len(data):>3}  {rm:8.3f} {med:6.1f} {mx:6.1f} | {los}")
    # Choice: lowest LOO RMSE on all documented lines. Level models only exist on the 12-line subset, where they lose
    # to the same subset's atk/def models (the level adds nothing once attack and defence are known).
    best = min((t for t in table if t["set"] == "all" and t["loo"]), key=lambda t: t["loo"][0])
    name, factors = best["model"], best["factors"]
    print(f"\nchosen (lowest LOO RMSE on all {len(base)} lines): {name} + {'/'.join(factors)}")
    if name != "log-linear atk+def" or factors != ["worldboss", "battlefield"]:
        raise SystemExit("the LOO winner changed: update ContentGen (LandHpFit) before writing")
    beta, pred = fit(name, base, factors, knot)
    rm, med, mx, res = errors(base, pred)
    lo = loo(name, base, factors, knot)
    a, c, d, w, bf = beta
    print(f"  ln HP = {a:.4f} + {c:.4f} ln(Atk) + {d:.4f} ln(Def+1) [+ {bf:.4f} battlefield captain] [+ {w:.4f} world boss]")
    print(f"  in-sample RMSE(ln) {rm:.3f}, median |err| {med:.1f} %, max {mx:.1f} %; LOO RMSE(ln) {lo[0]:.3f}, median {lo[1]:.1f} %, max {lo[2]:.1f} %")
    for p, r in zip(base, res):
        print(f"    {p['kind']:<11} {p['name'][:30]:<30} A={p['A']:>4} D={p['D']:>4} doc {p['hp']:>6} fit {round(math.exp(math.log(p['hp']) - r)):>6} ({(math.exp(-r) - 1) * 100:+.0f} %)")
    # Land monsters are neither boarding nor battlefield captains: their baseline is the midpoint of the two (log space).
    land = a + bf / 2
    boss = math.exp(w - bf / 2)
    print(f"  land baseline intercept {land:.4f} (captain {a:.4f}, battlefield {a + bf:.4f}); boss multiplier vs that baseline x{boss:.3f}")
    # 0.70 family: the documented 0.70 lines over the land baseline at their (server, Stats070) stats.
    base_ln = lambda p: land + c * math.log(p["A"]) + d * math.log(p["D"] + 1)
    fam = {}
    for tier in ("normal070", "boss070"):
        rs = [math.log(p["hp"]) - base_ln(p) for p in pts if p["kind"] == tier]
        fam[tier] = sum(rs) / len(rs)
        print(f"  {tier}: n={len(rs)} factor x{math.exp(fam[tier]):.2f} (lines {', '.join(f'x{math.exp(r):.1f}' for r in rs)}); "
              f"RMSE(ln) {math.sqrt(sum((r - fam[tier]) ** 2 for r in rs) / len(rs)):.3f}")
    n070, b070 = math.exp(fam["normal070"]), math.exp(fam["boss070"])
    e070 = math.sqrt(n070 * b070)
    print(f"  0.70 boss multiplier at equal stats (boss/normal) x{b070 / n070:.2f}; elite = geometric midpoint x{e070:.2f} [estimate]")
    all_a = [p["A"] for p in base]
    all_d = [p["D"] for p in base]
    out = {
        "Note": "Written by tools/analysis/land_monster_hp_fit.py --write; see docs/content-sources.md 'Land monster HP fit'. Do not edit by hand.",
        "Model": "HP = exp(Intercept + AttackExp*ln(min(Atk,AttackMax)) + DefenceExp*ln(min(Def,DefenceMax)+1)), not below 20+8Atk+4Def; bosses x BossFactor; 0.70 Stats070 monsters x Family070 instead",
        "Intercept": round(land, 4), "AttackExp": round(c, 4), "DefenceExp": round(d, 4),
        "BossFactor": round(boss, 3),
        "Family070": {"Normal": round(n070, 3), "Elite": round(e070, 3), "Boss": round(b070, 3)},
        "FitRange": {"AttackMin": min(all_a), "AttackMax": max(all_a), "DefenceMin": min(all_d), "DefenceMax": max(all_d)},
        "Terms": {"CaptainIntercept": round(a, 4), "BattlefieldOffset": round(bf, 4), "WorldBossOffset": round(w, 4)},
        "Points": len(base), "RmseLn": round(rm, 4), "MedianPercent": round(med, 1), "MaxPercent": round(mx, 1),
        "LooRmseLn": round(lo[0], 4), "LooMedianPercent": round(lo[1], 1), "LooMaxPercent": round(lo[2], 1),
    }
    if "--write" in sys.argv:
        with open(OUT, "w", encoding="utf-8", newline="\n") as f:
            json.dump(out, f, indent=2)
            f.write("\n")
        print("wrote", os.path.relpath(OUT, ROOT))
    else:
        print(json.dumps(out, indent=2))


if __name__ == "__main__":
    main()
