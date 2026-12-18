"""Cross-reference the VCO Almanac 1.09 CSVs (tools/research/almanac_109.py) with the server's content.

    python -I tools/research/almanac_109_crossref.py [<server root>]

Reads data/game/research-070/almanac-109/*.csv and the generated content (data/game/generated/*.json, run ContentGen
first) plus the hand-made data (itemprops.json, items.json, seacombat.json, pets.json, rules.json). Writes into the same
almanac-109 folder:
  crossref_<domain>.csv   one row per compared value: ours, Almanac, decision, why
  almanac_apply.csv       the values ContentGen's Generator.Almanac109 writes (decision "replace" / "new")
  crossref_summary.json   counts per domain and decision (docs/research/almanac-109-crossref.md)

Era rule (AGENTS.md): 0.70 client data > 2007-09 period sources (this Almanac, 2008-09, is one) > BBO. Decisions:
  confirmed  ours equals the Almanac (positions: within 6 world-map units)
  replace    ours is an estimate, a fit, a [low] guess or BBO-derived: the Almanac's period value replaces it
  conflict   ours comes from the 0.70 client or another period source and differs: kept, documented
  new        the Almanac has something we have no value for (applied only where it fits an existing record)
  unmatched  no record of ours by that name
Idempotent: a value of ours that already cites the Almanac counts as the Almanac's ("replace (applied)").
"""
import csv
import json
import math
import os
import re
import sys
from collections import Counter, defaultdict

SRC = "VCO Almanac 1.09 (2008)"
ROOT = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
GAME = os.path.join(ROOT, "data", "game")
GEN = os.path.join(GAME, "generated")
AL = os.path.join(GAME, "research-070", "almanac-109")


def load(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def rows(name):
    with open(os.path.join(AL, name), encoding="utf-8") as f:
        return list(csv.DictReader(f))


def norm(s):
    s = (s or "").lower().replace("'s", "s").replace("&", " and ")
    return re.sub(r"[^a-z0-9]+", " ", s).strip()


def num(s):
    if s is None or s == "":
        return None
    try:
        v = float(s)
        return int(v) if v == int(v) else v
    except ValueError:
        return None


apply_rows, summary = [], defaultdict(Counter)
cross = defaultdict(list)


def record(domain, key, name, prop, ours, almanac, decision, why, target=None, value=None, cite="", field=None):
    cross[domain].append({"key": key, "name": name, "property": prop, "ours": "" if ours is None else ours,
                          "almanac": "" if almanac is None else almanac, "decision": decision, "why": why, "cite": cite})
    summary[domain][decision.split(" ")[0]] += 1
    if decision.startswith(("replace", "new")) and target:
        apply_rows.append({"target": target, "key": key, "name": name, "property": prop, "field": field or prop, "value": almanac if value is None else value,
                           "old": "" if ours is None else ours, "decision": decision.split(" ")[0], "cite": cite, "why": why})


ALMANAC_CITED = re.compile(r"VCO Almanac 1\.09", re.I)


def applied(src, *words):
    """A segment of ours written by Generator.Almanac109 about this field (so a re-run keeps applying it)."""
    return any(ALMANAC_CITED.search(s) and any(re.search(re.escape(w), s, re.I) for w in words) for s in re.split(r"\s*[|;]\s*", src or "")
               if not s.startswith("drops by the "))  # the drops section's own segment names articles ("High-Level ...")
WEAK = re.compile(r"\[(low|estimate|estimated)[^\]]*\]|estimate|average stats|\bfit\b|curve|guess|\bBBO\b|bbo-1\.9", re.I)

# ------------------------------------------------------------------ discoveries
discs = load(os.path.join(GEN, "discoveries.json"))["Discoveries"]
by_name = defaultdict(list)
for d in discs:
    by_name[norm(d["Name"])].append(d)
ALIAS = {"artic": "arctic"}


import difflib
_disc_names = list(by_name.keys())


def disc_lookup(name):
    n = norm(name)
    hit = difflib.get_close_matches(n, _disc_names, n=1, cutoff=0.88)
    if hit and not by_name.get(n):
        return by_name[hit[0]]
    cands = by_name.get(n) or by_name.get(" ".join(ALIAS.get(w, w) for w in n.split()))
    if not cands:
        n2 = re.sub(r"\b(the|of)\b", " ", n)
        n2 = re.sub(" +", " ", n2).strip()
        cands = [d for k, v in by_name.items() for d in v if re.sub(" +", " ", re.sub(r"\b(the|of)\b", " ", k)).strip() == n2]
    return cands or []


def spot_segment(src):
    """The segment of a discovery Source that is about its position."""
    segs = [s for s in re.split(r";\s*", src) if re.search(r"spot|coordinat|\(-?\d+(\.\d+)?, -?\d+", s, re.I)]
    return segs[-1] if segs else ""


sea_points = [(d["X"], d["Z"], d["Scene"]) for d in discs if d.get("Route") == "sea" and 1000000 <= d["Scene"] < 1001000]
for r in rows("discoveries.csv"):
    ax, ay = num(r["x_coord_n"] or r["x_coord"]), num(r["y_coord_n"] or r["y_coord"])
    level = num(r["level_n"] or r["level"])
    cite = f"{SRC} Entdeckungen.data #{r['row']} '{r['name']}' near {r['find_near']}: ({r['x_coord']}, {r['y_coord']})"
    cands = disc_lookup(r["name"])
    if not cands:
        record("discoveries", "", r["name"], "position", None, f"{ax}, {ay}", "unmatched", f"no 0.70 catalogue discovery by this name (type {r['type']}, level {r['level']})", cite=cite)
        continue
    # several of ours by one name: the nearest
    d = min(cands, key=lambda c: math.hypot(c["X"] - (ax or 0), c["Z"] - (ay or 0)))
    if level is not None and level != d["Grade"]:
        record("discoveries", d["Id"], d["Name"], "grade", d["Grade"], level, "conflict", "0.70 catalogue grade (finding_*.ini) kept", cite=cite)
    elif level is not None:
        record("discoveries", d["Id"], d["Name"], "grade", d["Grade"], level, "confirmed", "", cite=cite)
    if ax is None or ay is None:
        continue
    if d.get("Route") != "sea" or not (1000000 <= d["Scene"] < 1001000):
        record("discoveries", d["Id"], d["Name"], "position", f"{d['Scene']} ({d['X']}, {d['Z']})", f"{ax}, {ay}", "conflict",
               f"ours is a {d.get('Route')} spot inside a scene; the Almanac gives world-map coordinates: kept", cite=cite)
        continue
    dist = math.hypot(d["X"] - ax, d["Z"] - ay)
    seg = spot_segment(d["Source"])
    ours = f"{d['X']}, {d['Z']}"
    if applied(d["Source"], "spot"):
        record("discoveries", d["Id"], d["Name"], "position", ours, f"{ax}, {ay}", "replace (applied)", "already the Almanac's", "discovery",
               value=f"{d['Scene']}|{ax}|{ay}", cite=cite)
    elif dist <= 6:
        record("discoveries", d["Id"], d["Name"], "position", ours, f"{ax}, {ay}", "confirmed", f"{dist:.1f} apart", cite=cite)
    elif ALMANAC_CITED.search(seg):
        record("discoveries", d["Id"], d["Name"], "position", ours, f"{ax}, {ay}", "replace (applied)", "already the Almanac's", "discovery", cite=cite)
    elif not seg or re.search(r"\[(low|estimate)", seg) or "no coordinates" in seg:
        # the sea scene of our nearest sea discovery to the Almanac spot (High Seas West / East)
        scene = min(sea_points, key=lambda p: math.hypot(p[0] - ax, p[1] - ay))[2]
        record("discoveries", d["Id"], d["Name"], "position", ours, f"{ax}, {ay}", "replace",
               f"ours was placed by rule ({(seg or 'no source')[:90]}); {dist:.0f} apart", "discovery", value=f"{scene}|{ax}|{ay}", cite=cite)
    elif d["X"] == -ax and abs(d["Z"] - ay) <= 6 or abs(d["X"] - ax) <= 6 and d["Z"] == -ay:
        record("discoveries", d["Id"], d["Name"], "position", ours, f"{ax}, {ay}", "conflict",
               "same spot with one sign flipped: a sign slip in one of the two period sources; kept ours (17173/IGG) pending a third source", cite=cite)
    else:
        record("discoveries", d["Id"], d["Name"], "position", ours, f"{ax}, {ay}", "conflict",
               f"ours from a period source ({seg[:120]}); {dist:.0f} apart: kept", cite=cite)

# ------------------------------------------------------------------ land monsters
spawns = load(os.path.join(GEN, "monsters.json"))["Spawns"]
mon_by_name = defaultdict(list)
for s in spawns:
    mon_by_name[norm(s["Name"])].append(s)
by_lvexp = defaultdict(set)
for s in spawns:
    if not ALMANAC_CITED.search(s.get("Source", "")):  # an EXP we took from the Almanac would match its own row
        by_lvexp[(s["Level"], s.get("KillExp"))].add(norm(s["Name"]))
MON_FIELDS = [("level", "Level", "level_n"), ("kill_exp", "KillExp", "exp_for_kill_n"), ("attack", "Attack", "attack_n"),
              ("defence", "Defence", "defense_n"), ("accuracy", "Hit", "accuracy_n"), ("dodge", "Dodge", "dodge_n")]
KIND = {"0": "normal", "1": "boss", "2": "quest animal", "3": "ultra boss"}
alm_groups = {}  # Almanac row -> our spawns (the drops section below)
for r in rows("monsters.csv"):
    cite = f"{SRC} Gegner.data #{r['row']} '{r['name']}' ({KIND.get(r['kind'], r['kind'])}, {r['finding']})"
    group = mon_by_name.get(norm(r["name"]))
    how = "name"
    if not group:
        names = by_lvexp.get((num(r["level_n"]), num(r["exp_for_kill_n"])))
        if names and len(names) == 1:
            group = mon_by_name[next(iter(names))]
            how = "level and kill EXP"
    if not group:
        record("monsters", "", r["name"], "monster", None, f"level {r['level']}, EXP {r['exp_for_kill']}", "unmatched",
               "no spawn of ours by this name (or by a unique level + kill EXP)", cite=cite)
        continue
    alm_groups[r["row"]] = group
    name = group[0]["Name"]
    level_agrees = Counter(s["Level"] for s in group).most_common(1)[0][0] == num(r.get("level_n"))
    for label, prop, col in MON_FIELDS:
        a = num(r.get(col))
        if a is None:
            continue
        values = Counter(s.get(prop) for s in group)
        ours = values.most_common(1)[0][0]
        src = group[0]["Source"]
        if prop == "KillExp":
            seg = next((x for x in re.split(r";\s*", src) if re.search(r"kill EXP|EXP", x)), "")
        else:
            seg = re.split(r";\s*", src)[0]
        if applied(src, label.replace("_", " "), prop):
            record("monsters", name, name, label, ours, a, "replace (applied)", "already the Almanac's", "monster", cite=cite, field=prop)
        elif ours == a:
            record("monsters", name, name, label, ours, a, "confirmed", f"matched by {how}", cite=cite)
        elif False:
            record("monsters", name, name, label, ours, a, "replace (applied)", "already the Almanac's", "monster", cite=cite, field=prop)
        elif prop == "KillExp" and not level_agrees:
            record("monsters", name, name, label, ours, a, "conflict", "the Almanac's kill EXP belongs to its other level: not applied", cite=cite)
        elif ours is None or WEAK.search(seg) and not re.search(r"documented|\[high\]", seg):
            record("monsters", name, name, label, ours, a, "replace", f"ours: {seg[:110]}", "monster", cite=cite, field=prop)
        else:
            record("monsters", name, name, label, ours, a, "conflict", f"ours from a period source: {seg[:140]}", cite=cite)
    if r.get("x_coord") and r.get("name_of_map"):
        record("monsters", name, name, "position", "", f"{r['name_of_map']} ({r['x_coord']}, {r['y_coord']})", "noted",
               "a spot inside a map: documented, our spawns keep their scenes", cite=cite)

# ------------------------------------------------------------------ pirate bosses at sea
sea = load(os.path.join(GAME, "seacombat.json"))
world = {norm(w["Name"]): w for w in sea.get("WorldSpawns", []) if w.get("Name")}
for r in rows("pirate_bosses.csv"):
    cite = f"{SRC} Piratenbosse.data #{r['row']} '{r['name']}' {r['city']}"
    w = world.get(norm(r["name"]))
    if not w:
        record("sea_bosses", "", r["name"], "boss", None, f"level {r['level']} hull {r['hull']}", "unmatched", "no world spawn of ours by this name", cite=cite)
        continue
    for label, prop, col in [("hull", "Hull", "hull_n"), ("sail", "Sail", "sail_n"), ("sailors", "Sailors", "sailors_n")]:
        a, o = num(r.get(col)), w.get(prop)
        if a is None:
            continue
        dec = "confirmed" if a == o else ("replace" if WEAK.search(w.get("Source", "") + w.get("Confidence", "")) and "medium" not in w.get("Confidence", "") else "conflict")
        record("sea_bosses", w["Key"], w["Name"], label, o, a, dec, w.get("Confidence", ""), "seaspawn" if dec == "replace" else None, cite=cite)
    if r.get("x_coord_n") or r.get("x_coord"):
        ax, ay = num(r["x_coord"]), num(r["y_coord"])
        pts = w.get("Points") or []
        if pts and ax is not None:
            dist = min(math.hypot(p[0] - ax, p[1] - ay) for p in pts)
            record("sea_bosses", w["Key"], w["Name"], "position", "; ".join(f"{p[0]}, {p[1]}" for p in pts), f"{ax}, {ay}",
                   "confirmed" if dist <= 10 else "conflict", f"{dist:.0f} apart", cite=cite)
    m = re.match(r"(\d+)\s*Minutes", r.get("respawn_time", "") or "", re.I)
    if m and w.get("RespawnSeconds"):
        a = int(m.group(1)) * 60
        if applied(w.get("Source", ""), "respawn"):
            dec, why = "replace (applied)", "data/game/seacombat.json carries the Almanac's value"
        elif a == w["RespawnSeconds"]:
            dec, why = "confirmed", ""
        elif a > w["RespawnSeconds"]:
            dec, why = "conflict", ("ours: three agreeing 2007 boss lists (52pk 2007-02 and 2007-03, 17173 2007-09; gaps2_respawn, "
                                    "Gaps2Tests) [medium]; the Almanac is a constant 5 min longer for the lower bosses (a later patch or "
                                    "counted from the lure, not the kill): kept ours, one source against three")
        else:
            dec, why = "conflict", "ours: 2007 boss lists (52pk/17173) [medium]; the Almanac's is faster: kept ours (AGENTS.md)"
        record("sea_bosses", w["Key"], w["Name"], "respawn_seconds", w["RespawnSeconds"], a, dec, why, "seaspawn" if dec.startswith("replace") else None, cite=cite, field="RespawnSeconds")
    for label, col in [("HP", "hp"), ("attack", "attack"), ("defence", "defense"), ("accuracy", "accuracy"), ("dodge", "dodge")]:
        if r.get(col):
            record("sea_bosses", w["Key"], w["Name"], label, "", r[col], "noted", "captain stats: the server's sea boss has no captain fighter", cite=cite)

# world bosses: BossCalculator.xls (2008-10) spawn cycle vs ours
wb = {norm(w["Name"]): w for w in sea.get("WorldSpawns", []) if w.get("Group") == "WorldBoss"}
WB_ALIAS = {"gotheborg frigate": "gothenburg", "bartho roberts": "bartholomew roberts", "gen charly will": "charlie will"}
for r in rows("boss_respawn.csv"):
    n = norm(r["boss"])
    w = next((v for k, v in wb.items() if WB_ALIAS.get(n, n) in k or k in WB_ALIAS.get(n, n)), None)
    cite = f"{SRC} BossCalculator.xls 'Total Week' {r['boss']} cycle {r['respawn_hhmm']}"
    a = round(float(r["respawn_days"]) * 86400)
    if not w:
        record("sea_bosses", "", r["boss"], "respawn_seconds", None, a, "unmatched", "no world boss of ours by this name", cite=cite)
        continue
    o = w.get("RespawnSeconds")
    record("sea_bosses", w["Key"], w["Name"], "respawn_seconds", o, a, "confirmed" if abs(o - a) <= max(60, a * 0.005) else "conflict",
           "within a minute" if abs(o - a) <= max(60, a * 0.005) else w.get("Source", "")[:120], cite=cite)

# colonies: the Almanac's world coordinates of the 33 colony sites (ours: area names only)
col = load(os.path.join(GAME, "colonies.json"))
sites = col.get("Sites", [])
for r in rows("colonies.csv"):
    i = num(re.sub(r"\D", "", r["name"]))
    s = next((x for x in sites if x.get("Id") == i), None)
    record("colonies", i or "", r["name"], "world position", s.get("Name") if s else None, f"{r['vco_coord_x']}, {r['vco_coord_y']} ({r['region']}; {r['colony_goods']})",
           "new" if s else "unmatched", "our site has no coordinates; recorded for the colony map (not used by the server yet)", cite=f"{SRC} Kolonien.data #{r['row']}")

# ------------------------------------------------------------------ items (gear, ship parts, tools)
names = load(os.path.join(GEN, "strings.json"))["Strings"]
gen_items = load(os.path.join(GEN, "items.json"))
hand_props = load(os.path.join(GAME, "itemprops.json"))
props = {k: dict(v) for k, v in gen_items["ItemProps"].items()}
for k, v in hand_props.items():
    props.setdefault(k, {}).update(v)
for k, v in gen_items["ItemPropsResearch"].items():
    props.setdefault(k, {}).update(v)
hand_goods = load(os.path.join(GAME, "items.json")).get("Goods", {})
price = {k: v.get("Price") for k, v in hand_goods.items()}
price.update({k: v.get("Price") for k, v in gen_items["Goods"].items()})
sources = gen_items["Sources"]
GENDER = re.compile(r"\b(male|female)\b")
ITEM_WORDS = [(r"\bcap\b", "hat"), (r"\bsailcontroller\b", "sail controller"), (r"\blieutenenant\b", "lieutenant"),
              (r"\boperators\b", "operator"), (r"\bdouble edge\b", "double edged"), (r"\bfinger ring\b", "ring")]


def item_norm(s):
    """Gender-free article name: the Almanac lists 'Infantry Officer Uniform' once, the 0.70 namelist a Male and a Female one."""
    n = GENDER.sub(" ", norm(s))
    for a, b in ITEM_WORDS:
        n = re.sub(a, b, n)
    return re.sub(" +", " ", n).strip()


item_keys = defaultdict(list)
for k, v in names.items():
    if isinstance(v, str) and k in props:
        item_keys[item_norm(v)].append(k)
STATS_ESTIMATED = re.compile(r"stats? estimate|stats: no research row|catalogue guess|class model|\bBBO\b", re.I)
STATS_PERIOD = re.compile(r"stats?[^|;]*(wikihouse|woniu|sina|17173|strategywiki|igg|wiki)[^|;]*\[(high|medium)", re.I)


def lvl(text):
    m = re.search(r"(\d+)", text or "")
    return int(m.group(1)) if m else None


ITEM_FILES = {
    "weapons.csv": ("Schmied.data", [("attack", "AddAT", "attack_n"), ("accuracy", "AddHitRatio", "accuracy_n"), ("HP", "AddMaxHP", "hp_n"),
                                     ("SP", "AddMaxSP", "sp_n"), ("level", "Level", "level_n"), ("skill level", "NeedSkillLevel", "requirements"),
                                     ("price", "Price", "price_item_n")]),
    "outfits.csv": ("Schneider.data", [("defence", "AddDF", "defense_n"), ("dodge", "AddDodgeRatio", "dodge_n"), ("HP", "AddMaxHP", "hp_n"),
                                       ("SP", "AddMaxSP", "sp_n"), ("level", "Level", "level_n"), ("skill level", "NeedSkillLevel", "requirements"),
                                       ("price", "Price", "price_item_n")]),
    "jewellery.csv": ("Schmuck.data", [("attack", "AddAT", "attack_n"), ("defence", "AddDF", "defense_n"), ("dodge", "AddDodgeRatio", "dodge_n"),
                                       ("accuracy", "AddHitRatio", "accuracy_n"), ("HP", "AddMaxHP", "hp_n"), ("SP", "AddMaxSP", "sp_n"),
                                       ("durability", "DFGMax", "durability_n"), ("level", "Level", "level_n")]),
    "hooks.csv": ("Enterhaken.data", [("level", "Level", "level_n"), ("price", "Price", "price_n"), ("durability", "DFGMax", "ability1_durability_n"),
                                      ("grappling distance", "GrappleRange", "grappling_distance_n")]),
    "rams.csv": ("Rammsporn.data", [("level", "Level", "level_n"), ("price", "Price", "price_n"), ("force", "S/BumpPower", "force_n"),
                                    ("durability", "DFGMax", "durability_n")]),
    "cannons.csv": ("Kanonen.data", [("level", "Level", "level_n"), ("attack", "AT", "attack_n"), ("range", "Flight", "range_n"),
                                     ("angle", "FireAngle", "angle_n"), ("load time ms", "ShotTime", "load_time_n")]),
    "figureheads.csv": ("Galionsfiguren.data", [("level", "Level", "level_n"), ("hull", "AddShipMaxHP", "hull_n"), ("sail", "AddSailHP", "sail_n"),
                                                ("load", "AddShipLoad", "load_n"), ("sailors", "AddMaxSailor", "sailors_n"), ("cannons", "AddMaxCannon", "cannon_n"),
                                                ("fire resistance", "BurntResist", "withstand_fire_n"), ("smoke resistance", "FogEffectResist", "withstand_smoke_n"),
                                                ("storm resistance", "Stormproof", "withstand_storm_n")]),
    "ship_armour.csv": ("Schiffspanzer.data", [("level", "Level", "level_n"), ("durability", "DFGMax", "durability_n"), ("hull damage reduction", "DDShip", "hull_damage_red_n"),
                                               ("sail damage reduction", "DDSail", "sail_damage_red_n"), ("ram reduction", "DDBump", "ram_red_n")]),
    "tools.csv": ("Items.data", [("level", "Level", "level_n"), ("price", "Price", "silver_n")]),
}
NOT_GEAR = {"Trade Goods", "Logbook", "Material", "Task", "Drawing"}
ITEM_PERIOD = re.compile(r"itemprops|namelist|makingitem|wikihouse|woniu|sina|17173|igg|strategywiki|fandom|2007|2008|2009 wiki|\[high", re.I)
for csvname, (dfile, fields) in ITEM_FILES.items():
    domain = "items"
    for r in rows(csvname):
        cite = f"{SRC} {dfile} #{r['row']} '{r['name']}'"
        keys = [k for k in item_keys.get(item_norm(r["name"]), []) if props.get(k, {}).get("GoodsType") not in NOT_GEAR]
        stat_cols = [c for _, p, c in fields if p not in ("Level", "Price", "NeedSkillLevel", "DFGMax")]
        unknown_stats = all(num(r.get(c)) in (None, 0) for c in stat_cols)
        if not keys:
            record(domain, "", r["name"], dfile, None, r.get("level", ""), "unmatched", "no article of ours by this name", cite=cite)
            continue

        def value(k, prop):
            return price.get(k) if prop == "Price" else props.get(k, {}).get(prop)

        def almanac(col, prop):
            return lvl(r.get(col)) if prop == "NeedSkillLevel" else num(r.get(col))
        # the namesake that agrees most (crafted vs shop cannons share names)
        best = max(sum(1 for _, p, c in fields if almanac(c, p) is not None and value(k, p) == almanac(c, p)) for k in keys)
        # gendered pairs share the values: compare (and apply to) every namesake as good as the best
        chosen = [k for k in keys if sum(1 for _, p, c in fields if almanac(c, p) is not None and value(k, p) == almanac(c, p)) == best]
        for k, label, prop, col in [(k, *f) for k in chosen for f in fields]:
            src = sources.get(k, "")
            a = almanac(col, prop)
            if a is None or (a == 0 and prop not in ("Level",) and value(k, prop) in (None, 0)):
                continue
            if unknown_stats and col in stat_cols:
                continue
            o = value(k, prop)
            if isinstance(o, float) and o == int(o):
                o = int(o)
            if applied(src, prop + " "):
                record(domain, k, r["name"], label, o, a, "replace (applied)", "already the Almanac's", "item", value=a, cite=cite, field=prop)
                continue
            if o == a:
                record(domain, k, r["name"], label, o, a, "confirmed", dfile, cite=cite)
                continue
            if prop == "Price" and not a:
                continue  # 0 = not sold (drawing only)
            seg = next((s for s in reversed(re.split(r"\s*[|;]\s*", src)) if re.search(re.escape(prop) + r"|" + label.split()[0], s, re.I)), "" if prop == "Price" else src[:200])
            if ALMANAC_CITED.search(seg):
                record(domain, k, r["name"], label, o, a, "replace (applied)", "already the Almanac's", "item", value=a, cite=cite, field=prop)
            elif k not in hand_props and prop not in ("Price", "Level") and (o is None or STATS_ESTIMATED.search(src) and not STATS_PERIOD.search(src)) \
                    or prop == "Price" and re.search(r"\[(estimate|low)", seg) and not ITEM_PERIOD.search(seg) and props.get(k, {}).get("GoodsType") != "Trade Goods":
                record(domain, k, r["name"], label, o, a, "replace" if o is not None else "new", f"ours: {seg[:120] or 'no source'}", "item", value=a, cite=cite, field=prop)
            else:
                why = "0.70 client itemprops kept" if k in hand_props and prop != "Price" else f"ours: {seg[:140]}"
                record(domain, k, r["name"], label, o, a, "conflict", why, cite=cite)

# ------------------------------------------------------------------ treasures
tre = load(os.path.join(GEN, "treasures.json"))["Treasures"]
tre_by = defaultdict(list)
for t in tre:
    tre_by[norm(t["Name"])].append(t)
    tre_by[norm(t.get("GuideName", ""))].append(t)
for r in rows("treasures.csv"):
    cite = f"{SRC} Schaetze.data #{r['row']} '{r['treasure']}'"
    ts = tre_by.get(norm(r["treasure"]))
    if not ts:
        record("treasures", "", r["treasure"], "treasure", None, f"level {r['level']}", "unmatched", "no treasure of ours by this name", cite=cite)
        continue
    t = ts[0]
    for label, prop, col in [("level", "Level", "level_n"), ("silver", "Silver", "silver_n"), ("reputation", "Reputation", "reputation_n")]:
        a, o = num(r.get(col)), t.get(prop)
        if a is None:
            continue
        if o == a:
            dec, why = "confirmed", ""
        elif ALMANAC_CITED.search(t.get("Source", "")):
            dec, why = "replace (applied)", ""
        elif not o:
            dec, why = "new", "ours has none"
        else:
            dec, why = "conflict", f"ours: {t.get('Source', '')[:120]}"
        record("treasures", t["Key"], t["Name"], label, o, a, dec, why, "treasure" if dec.startswith(("new", "replace")) else None, cite=cite)

# ------------------------------------------------------------------ quests (rewards by title)
quests = load(os.path.join(GEN, "quests.json"))["Quests"]
q_by = defaultdict(list)
for q in quests:
    q_by[norm(q["Name"])].append(q)
QFILES = {"quests_adventure.csv": ("Abenteuerbundquests.data", "questname", "silver_n", "reputation_n"),
          "quests_ares.csv": ("Kriegsbundquests.data", "questname", "silver_n", "reputation_n"),
          "quests_merchant.csv": ("Handelsquests.data", "questname", "silver_n", "reputation_n"),
          "quests_labour.csv": ("Handwerksquests.data", "questname", "silver_n", "reputation_n"),
          "quests_general.csv": ("AllgemeinQuests.data", "questname", "silver_n", "reputation_n"),
          "quests_special.csv": ("Spezialquests.data", "questname", None, None),
          "quests_ability.csv": ("Abilityquest.data", "questname", None, None)}
# Adventure Alliance titles differ (the Almanac names them by city, the 0.70 client "The finding of X"): match by the
# discovery its task names ("Find Bonito Bird at ...") against our Adventurer quests' discovery
adv_by_target = defaultdict(list)
for q in quests:
    if q.get("Category") == "Adventurer":
        for t in (q.get("TargetName"), q["Name"]):
            m = re.search(r"finding of (.+)$", t or "", re.I)
            adv_by_target[norm(m.group(1) if m else (t or ""))].append(q)
for csvname, (dfile, ncol, scol, rcol) in QFILES.items():
    for r in rows(csvname):
        cite = f"{SRC} {dfile} #{r['row']} '{r[ncol]}' ({r.get('city', '')})"
        qs = q_by.get(norm(r[ncol]))
        by_target = False
        if not qs and csvname == "quests_adventure.csv":
            m = re.match(r"\s*Find (.+?)(?: at| \(| and|$)", r.get("empty", "") or r.get("description", "") or "", re.I)
            if m:
                qs = adv_by_target.get(norm(m.group(1)))
                by_target = bool(qs)
        if not qs:
            record("quests", "", r[ncol], dfile, None, r.get("city", ""), "unmatched", "no quest of ours by this title", cite=cite)
            continue
        q = qs[0]
        record("quests", q["Id"], q["Name"], "title", q["Name"], r[ncol], "confirmed", f"{len(qs)} of ours by this title", cite=cite)
        for label, prop, col in [("silver", "Gold", scol), ("reputation", "Reputation", rcol)]:
            if not col:
                continue
            a = num(r.get(col))
            if a is None:
                continue
            o = q.get(prop)
            seg = next((s for s in reversed(re.split(r";\s*", q.get("Source", ""))) if re.search(r"reward|silver|reputation", s, re.I)), "")
            if applied(q.get("Source", ""), label):
                dec, why = "replace (applied)", "already the Almanac's"
            elif o == a:
                dec, why = "confirmed", ""
            elif by_target:
                dec, why = "conflict", "matched by the discovery only (titles differ): not applied"
            elif re.search(r"\[(estimate|low)|no source lists", seg) or not seg:
                dec, why = "replace", f"ours: {seg[:110] or 'no reward source'}"
            else:
                dec, why = "conflict", f"ours: {seg[:140]}"
            record("quests", q["Id"], q["Name"], label, o, a, dec, why, "quest" if dec.startswith("replace") else None, cite=cite, field=prop)

# ------------------------------------------------------------------ tables and rules
rules = load(os.path.join(GAME, "rules.json"))
factor = (rules.get("Skills") or {}).get("ExperienceFactor", 50)
for r in rows("skill_exp.csv"):
    L, a = int(r["level"]), num(r["exp_to_next"])
    o = factor * (L + 1) ** 3
    record("tables", f"skill {L}", "skill EXP to next level", "exp", o, a, "confirmed" if o == a else "conflict",
           f"server: ExperienceFactor {factor} x (L+1)^3", cite=f"{SRC} Exp.data level {L}")
pets = load(os.path.join(GAME, "pets.json"))
pr = pets.get("Rules", {})
for r in rows("exp2.csv"):
    L, a = int(r["level"]), num(r["exp_to_next"])
    o = pr.get("ExperienceMultiplier", 12) * L + pr.get("ExperienceAdd", 6)
    record("tables", f"pet {L}", "pet EXP to next level", "exp", o, a, "confirmed" if o == a else "conflict",
           "pets.json Rules ExperienceMultiplier x L + ExperienceAdd", cite=f"{SRC} Exp2.data level {L}")
for r in rows("tame_food.csv") + rows("pets.csv"):
    name = r.get("animal") or r.get("name")
    a = num(r.get("catch_time_n") or r.get("catch_time"))
    if a is not None:
        record("pets", name, name, "catch seconds", pr.get("CatchSeconds"), a, "confirmed" if a == pr.get("CatchSeconds") else "conflict",
               "pets.json Rules.CatchSeconds [Snail 2006] (one value for all)", cite=f"{SRC} {'Tamefood' if 'animal' in r else 'Haustiere'}.data #{r['row']}")
    d = num(r.get("use_distance_n") or r.get("use_distance"))
    if d is not None:
        record("pets", name, name, "tame food use distance", pr.get("CatchRange"), d, "noted",
               "the tame food's use distance (30 m); our CatchRange 10 [estimate] is the catching distance; see the crossref doc",
               cite=f"{SRC} {'Tamefood' if 'animal' in r else 'Haustiere'}.data #{r['row']}")

# goods: weight and level
goods_keys = {norm(names[k]): k for k, v in props.items() if v.get("GoodsType") == "Trade Goods" and isinstance(names.get(k), str)}
for r in rows("goods.csv"):
    k = goods_keys.get(norm(r["good"]))
    cite = f"{SRC} Waren.data #{r['row']} '{r['good']}'"
    if not k:
        record("goods", "", r["good"], "good", None, r["weight"], "unmatched", "no trade good of ours by this name", cite=cite)
        continue
    for label, prop, col in [("level", "Level", "level_n"), ("weight", "Weight", "weight_n")]:
        a, o = num(r.get(col)), props[k].get(prop)
        if a is None:
            continue
        record("goods", k, r["good"], label, o, a, "confirmed" if o == a else "conflict", "0.70 client itemprops kept" if o != a else "", cite=cite)

# NPCs: names
npcs = load(os.path.join(GEN, "npcs.json"))["Npcs"]
npc_names = Counter(norm(n["Name"]) for n in npcs)
for r in rows("npcs.csv"):
    record("npcs", "", r["npc"], "name", npc_names.get(norm(r["npc"]), 0), r["city"], "confirmed" if npc_names.get(norm(r["npc"])) else "unmatched",
           "NPC of that name present" if npc_names.get(norm(r["npc"])) else "no NPC of ours by this name", cite=f"{SRC} Personen.data #{r['row']}")
for r in rows("rulers.csv"):
    record("npcs", "", r["npc"], "ruler of " + r["city"], npc_names.get(norm(r["npc"]), 0), r["coords"],
           "confirmed" if npc_names.get(norm(r["npc"])) else "unmatched", f"{r['kingdom']}; Almanac coordinates are the in-game minimap read-out", cite=f"{SRC} Herrscher.data #{r['row']}")

# ------------------------------------------------------------------ monster drops (Gegner 'drop' and 'auth_object')
# The Almanac names drops without rates. Each name is matched to a 0.70 article (namelist + item data) and compared with
# the monster's loot table in resources.json (its own table, else its model's, else its level tier: the server's LootFor).
#   confirmed  the table has it ("Coins": the monster drops silver; "Map Pieces": the treasure rule gives this monster pieces)
#   added      missing: added at a rate like the same article's elsewhere in our tables, else the BuildResearchLoot model [estimate]
#   changed    ours was a keyword guess (model / tier table [low]): the Almanac's list replaces it (the guess's other items go)
#   conflict   a period source disagrees: decided and documented in 'why'
#   unmatched  no 0.70 article by that name, or the article has no item data
res = load(os.path.join(GEN, "resources.json"))
loot_tables = res["LootTables"]
loot_by_model = {int(k): v for k, v in (res.get("LootByModel") or {}).items()}
treasure_rules = load(os.path.join(GEN, "treasures.json")).get("Rules", {})
OLD_PIECE_FLOOR = 5  # the treasure guide import's floor [estimate]
ALMANAC_PIECE_FLOOR = 0  # Crab, Turtle, Hares, Red Fox, Hedgehog (Almanac level 1, ours 0) list Map Pieces: every land monster
known_items = set(props) | {k for k, v in price.items() if v is not None}
drop_index = defaultdict(list)
for k, v in names.items():
    # discovery logbooks ("Ghost shape bat teeth", "Cannibal Warrior") are no drops
    if isinstance(v, str) and k in known_items and props.get(k, {}).get("GoodsType") != "Logbook":
        drop_index[norm(v)].append(k)
# a material or gear article before a discovery logbook of the same name ("Poison stinger")
for k in drop_index:
    drop_index[k].sort(key=lambda x: (props.get(x, {}).get("GoodsType") == "Logbook", x))
DROP_ALIAS = {"pyramid key": "key of the pyramid", "spines": "spine", "tiger ring": "ring of tiger", "grey bear paw": "gray bear paw",
              "frenzied bear paw": "frenzy bear paw", "black fox spirit hide": "block fox spirit hide", "dry skeleton head": "dry skeleton head",
              "ghost bat teeth": "ghost shape bat teeth", "black bat teeth": "black wing bat teeth",
              "young rare pilose antler": "rare young pilose antler",
              # the 0.70 names of the Almanac's shortened gear names (the research tables already use them)
              "high level male lord armor": "high level male warrior lord armor", "high level female lord armor": "high level female warrior lord armor",
              "high level male templar armor": "high level male paladin armor", "high level female templar armor": "high level female paladin armor",
              "high level hidden moon sabre": "high level vague moon scimitars", "high level short gun": "high quality short gun",
              # Jagdobjekte.data: Hide is the level 5 hunting object (Frenzied Bear), the namelist's Level5 Leather
              "hide": "level5 leather"}
# Almanac monster names that are spelled differently in ours (drops only; the stats crossref above keeps its own matching)
DROP_MONSTER_ALIAS = {"hares": "hare", "rhynoceros": "rhinoceros", "syren": "siren", "syren queen": "siren queen",
                      "helmet barbarian": "helmeted barbarian", "black face barbarian": "black faced barbarian",
                      "guardian elftiger": "guardian elf tiger", "animated buddhism guard": "animated buddha guard",
                      "pirate sharpshooter": "pirate sharp shooter"}
hand_spawns = load(os.path.join(GAME, "monsters.json"))
hand_by_name = defaultdict(list)
for s in hand_spawns if isinstance(hand_spawns, list) else []:
    hand_by_name[norm(s.get("Name", ""))].append(s)
JEWEL = re.compile(r"\b(badge|medal|ring|pendant)\b", re.I)
GEAR = re.compile(r"\b(high level|armor|armour|uniform|sword|sabre|saber|axe|ax|gun|cutlass|kukri|katana|musket|harquebus|revolver|"
                  r"flintlock|kryss|falchion|scimitar|poleax|bayonet|hatchet|broadax)\b", re.I)


def drop_keys(name):
    n = norm(re.sub(r"\(auth\)", "", name, flags=re.I))
    m = re.match(r"leather level (\d+)$", n)
    if m:
        n = f"level{m.group(1)} leather"
    n = DROP_ALIAS.get(n, n)
    for c in (n, n[:-1] if n.endswith("s") else "", n + "s", re.sub(r"\bhigh level\b", "high level", n)):
        if c and drop_index.get(c):
            return drop_index[c][:1], "name"
    hit = difflib.get_close_matches(n, list(drop_index), n=1, cutoff=0.9)
    return (drop_index[hit[0]][:1], f"close name '{names[drop_index[hit[0]][0]]}'") if hit else ([], "")


def table_of(s):
    t = s.get("Loot")
    if t and t in loot_tables:
        return t
    t = loot_by_model.get(s["Model"])
    if t and t in loot_tables:
        return t
    for tier in range(max(0, s["Level"]), -1, -1):
        if f"tier{tier}" in loot_tables:
            return f"tier{tier}"
    return None


GUESSED = re.compile(r"^(model\d+|tier\d+)$")
ADDED_SEG = re.compile(r"added [^,;]*?\((\S+?)\) (\d+)%")
REPLACED_SEG = re.compile(r"replaces the keyword guess '([^']+)'")
# what an earlier run added (so a re-run reports it as applied and keeps the rate)
earlier = {}
for s in spawns:
    for seg in re.split(r";\s*", s.get("Source", "")):
        if seg.startswith("drops by the " + SRC):
            earlier[s["Name"]] = ({k: int(c) for k, c in ADDED_SEG.findall(seg)}, (REPLACED_SEG.search(seg) or [None, None])[1])
added_pairs = {(s.get("Loot"), k) for s in spawns if s["Name"] in earlier for k in earlier[s["Name"]][0]}


def similar_chance(key):
    """Median chance of the article in our other tables (what an earlier run added does not count)."""
    seen = sorted(d["ChancePercent"] for t, ds in loot_tables.items() if not t.startswith("almanac:") for d in ds
                  if d["Item"] == key and (t, key) not in added_pairs)
    return seen[len(seen) // 2] if seen else None


def model_chance(name, boss, part=False):
    """BuildResearchLoot's model [low]: the Pyramid Key 50%, badges/medals/rings/pendants 3%, recipes 3%, equipment 8% (bosses 20%), parts 30%."""
    if norm(name) == "pyramid key":
        return 50, "the Pyramid Key rule"
    if part:
        return 30, "a part 30%"
    if JEWEL.search(name):
        return 3, "jewellery 3%"
    if re.search(r"recipe|potion", name, re.I):
        return 3, "a recipe 3% (as jewellery)"
    if GEAR.search(norm(name)):
        return (20, "boss equipment 20%") if boss else (8, "equipment 8%")
    return 30, "a part 30%"


drop_apply = []
pieces_missing = []
for r in rows("monsters.csv"):
    group = alm_groups.get(r["row"]) or mon_by_name.get(DROP_MONSTER_ALIAS.get(norm(r["name"]), "")) \
        or hand_by_name.get(norm(r["name"])) or hand_by_name.get(DROP_MONSTER_ALIAS.get(norm(r["name"]), ""))
    cite = f"{SRC} Gegner.data #{r['row']} '{r['name']}' ({KIND.get(r['kind'], r['kind'])}, {r['finding']})"
    listed = [t.strip(" ;") for t in r["drop"].split(",") if t.strip(" ;")]
    auth = (r.get("auth_object") or "").strip()
    if not group:
        for t in listed:
            record("drops", "", r["name"], "drop", None, t, "unmatched", "no spawn of ours for this Almanac monster", cite=cite)
        continue
    name = group[0]["Name"]
    boss = r["kind"] in ("1", "3")
    tables = Counter(table_of(s) for s in group if not s.get("SummonedBy"))
    table = tables.most_common(1)[0][0] if tables else None
    done, replaced = earlier.get(name, ({}, None))
    if replaced:
        old_table, guessed = replaced, True
    else:
        old_table, guessed = table, bool(table and GUESSED.match(table))
    have = {d["Item"]: d for d in loot_tables.get(table) or []}
    old = {d["Item"]: d for d in loot_tables.get(old_table) or []}
    # Male + Female articles of one piece share the chance (as the 17173 tables split 男/女)
    pairs = Counter(re.sub(r"\b(male|female)\b", "", norm(t)) for t in listed if re.search(r"\b(male|female)\b", t, re.I))
    wanted = []
    for t in listed + ([auth + " (auth)"] if auth and auth.lower() != "none" else []):
        is_auth = t.endswith(" (auth)") and t not in listed
        label = "auth object" if is_auth else "drop"
        a_name = t[:-7] if is_auth else t
        if norm(a_name) == "coins":
            lo, hi = Counter(s.get("Gold", 0) for s in group).most_common(1)[0][0], max(s.get("GoldMax") or s.get("Gold", 0) for s in group)
            record("drops", name, name, "silver", f"{lo}-{hi}", "Coins", "confirmed" if lo > 0 else "conflict",
                   "the kill drops silver (Gold..GoldMax)" if lo > 0 else "ours drops no silver: kept", cite=cite)
            continue
        if norm(a_name) == "map pieces":
            lvl_ = Counter(s["Level"] for s in group).most_common(1)[0][0]
            floor = treasure_rules.get("LandPieceMinLevel", 5)
            if lvl_ >= OLD_PIECE_FLOOR:
                dec, why = "confirmed", f"treasure rule: land monsters of level {floor}+ give a piece {treasure_rules.get('LandPieceDropPercent', 1)}% a kill"
            else:
                dec = "changed (applied)" if floor <= lvl_ else "changed"
                why = f"below the old level floor {OLD_PIECE_FLOOR} [estimate]: the floor drops to {ALMANAC_PIECE_FLOOR} (Generator.TreasureGuide2008)"
            record("drops", name, name, "map pieces", f"level {lvl_}, rule floor {floor}", "Map Pieces", dec, why, cite=cite)
            continue
        if a_name == "?":
            record("drops", name, name, label, None, a_name, "unmatched", "the Almanac row has no name ('?')", cite=cite)
            continue
        keys, how = drop_keys(a_name)
        if is_auth:
            # a generic part name ("Spider Web", "Mummy Bandage"): the monster's own article of that kind in its table
            head = {"web": "cobweb"}.get(norm(a_name).split()[-1], norm(a_name).split()[-1])
            own = [k for k in have if re.search(r"\b" + head + r"\b", norm(names.get(k, "")))]
            if own and keys and keys[0] not in have and how == "name":
                # the Almanac names another monster's article (Fox Devil: 'Fox Syren Nail', ours its own 'Fox Fairy Nail')
                record("drops", name, name, label, names.get(own[0]), a_name, "conflict",
                       f"{keys[0]} is another article; ours drops its own {own[0]} (StrategyWiki/17173 table): kept, not doubled", cite=cite)
                continue
            if own and (not keys or keys[0] not in have):
                keys, how = own[:1], f"the monster's own '{names.get(own[0])}'"
        if not keys:
            word = re.sub(r"\b(badge|medal|ring|pendant|of)\b", " ", norm(a_name)).split()
            series = [names.get(k) for k in have if JEWEL.search(a_name) and word and re.search(r"necklace|badge|medal|ring|pendant", names.get(k, ""), re.I)
                      and word[-1] in norm(names.get(k, "")).split()]
            if series:
                record("drops", name, name, label, ", ".join(series), a_name, "unmatched",
                       f"the 0.70 article has no item data (namelist only); the table has its sibling {series[0]}", cite=cite)
                continue
            logbook = [k for k, v in names.items() if isinstance(v, str) and props.get(k, {}).get("GoodsType") == "Logbook"
                       and (norm(v) == DROP_ALIAS.get(norm(a_name[:-7] if a_name.endswith(" (auth)") else a_name), norm(a_name.replace(" (auth)", ""))))]
            record("drops", name, name, label, None, a_name, "unmatched",
                   f"{logbook[0]} of that name is a discovery logbook in our item data, not a drop: not added" if logbook
                   else "no 0.70 article with item data by this name (the jewellery and recipes are in the namelist only)", cite=cite)
            continue
        k = keys[0]
        if any(w == k for w, *_ in wanted):
            record("drops", name, name, label, names.get(k), a_name, "confirmed", f"same article as an earlier entry of the row ({how})", cite=cite)
            continue
        if k in done:
            wanted.append((k, done[k], a_name, label, "added (applied)", f"already added ({how})"))
        elif k in have and not (guessed and not replaced):
            wanted.append((k, have[k]["ChancePercent"], a_name, label, "confirmed", f"{table} {have[k]['ChancePercent']}% ({how})"))
        elif k in old:
            wanted.append((k, old[k]["ChancePercent"], a_name, label, "confirmed", f"{old_table} {old[k]['ChancePercent']}%, kept in the Almanac's table ({how})"))
        else:
            sim = similar_chance(k)
            base, why = model_chance(a_name, boss, is_auth)
            chance = min(sim, base) if sim is not None and (JEWEL.search(a_name) or GEAR.search(norm(a_name))) else (sim if sim is not None else base)
            why = f"median of the article in our tables {sim}%" + (f", at most {why}" if sim is not None and sim > chance else "") if sim is not None else f"BuildResearchLoot model: {why}"
            if re.sub(r"\b(male|female)\b", "", norm(a_name)) in pairs and pairs[re.sub(r"\b(male|female)\b", "", norm(a_name))] > 1:
                chance, why = max(1, chance // 2), why + "; halved: Male and Female share it"
            wanted.append((k, chance, a_name, label, "added", f"{why} [estimate] ({how})"))
    for k, chance, a_name, label, dec, why in wanted:
        record("drops", name, name, label, names.get(k), a_name, dec, f"{k}: {why}", cite=cite)
        if dec != "confirmed" or guessed:
            drop_apply.append({"target": "drop", "key": name, "name": (names.get(k) or a_name).replace(",", " "), "property": label, "field": k,
                               "value": chance, "old": old_table if guessed else "", "decision": "added" if dec.startswith("added") else "kept",
                               "cite": cite, "why": why})
    if guessed:
        listed_keys = {w[0] for w in wanted}
        for k, d in old.items():
            if k not in listed_keys:
                record("drops", name, name, "drop", f"{names.get(k)} {d['ChancePercent']}%", "", "changed",
                       f"{k} came from the keyword guess '{old_table}' [low]; the Almanac does not list it: dropped", cite=cite)
        if not wanted:
            # the Almanac lists coins and map pieces only: an empty table of the monster's own replaces the guess
            drop_apply.append({"target": "drop", "key": name, "name": "", "property": "drop", "field": "", "value": 0, "old": old_table,
                               "decision": "kept", "cite": cite, "why": "the Almanac lists no article: the guess goes"})
    if not any(norm(t) == "map pieces" for t in listed):
        pieces_missing.append(name)
        record("drops", name, name, "map pieces", "treasure rule", "(not listed)", "conflict",
               "the Almanac lists no Map Pieces; kept: the treasure rule gives every land monster pieces (the RU forum 2007 lists "
               "them for Tomb Raider Swordsman, one of these), and a missing entry in one guide is no evidence", cite=cite)
record("drops", "treasures.json Rules", "land map pieces", "LandPieceMinLevel", treasure_rules.get("LandPieceMinLevel", 5), ALMANAC_PIECE_FLOOR,
       "changed" + (" (applied)" if treasure_rules.get("LandPieceMinLevel") == ALMANAC_PIECE_FLOOR else ""),
       "ours: level floor 5 [estimate]; the Almanac lists Map Pieces for the level 1 Crab, Turtle, Hares, Red Fox and Hedgehog; "
       "the 1% rate stays (no rate in the Almanac)", cite=f"{SRC} Gegner.data #74 'Crab', #75 'Turtle', #47 'Hares', #104 'Red Fox', #55 'Hedgehog'")
apply_rows.extend(drop_apply)

# ------------------------------------------------------------------ sea boss drops (Piratenbosse 'drop', Hochseebosse 'reward')
# Ours: the boss's loot table (seacombat.json Loot, hand-made) and its drawing drop (recipes.json DrawingDrops "ship:<name>",
# from the IGG forum 2009 / 52pk 2007 / Snail lists). An article the Almanac names that ours lacks goes into a loot table of
# the boss's own in seacombat.json (edited by hand, as the respawns were: target "seadrop").
import unicodedata


def snorm(s):
    return norm(unicodedata.normalize("NFKD", s or "").encode("ascii", "ignore").decode())


SEA_ALIAS = {"don esteba caterina": "tom estanbar katharina", "edward teach": "edward teach blackbeard", "gotheborg": "gothenburg",
             "kanyi shanwa": "ganj i sawai"}
recipes_gen = load(os.path.join(GEN, "recipes.json"))
ship_drawings = {snorm(d["Target"][5:]): d for d in recipes_gen.get("DrawingDrops", []) if d["Target"].startswith("ship:")}
world_s = {snorm(w["Name"]): w for w in sea.get("WorldSpawns", []) if w.get("Name")}
SEA_CATS = [("sewing", r"uniform|armou?r"), ("weapons", r"sword|falchion|axe|gun|sabre|scimitar"), ("ship building", r"figurehead|sail shield"),
            ("cannons", r"cannon"), ("special shield drawings", r"sail shield"), ("special figurehead drawings", r"figurehead"),
            ("figurehead drawings", r"figurehead")]
SAFES = {"copper safe": "IDName_DJ002161", "silver safe": "IDName_DJ002162", "gold safe": "IDName_DJ002163", "diamant safe": "IDName_DJ002164"}
SEA_ITEM_ALIAS = {"ordinary sabre": "sabre"}


def sea_drop_parts(text):
    """'Level 4 Drawings (Sewing, Weapons, ...), Copper Safe, ...' -> [('drawings', 'Level 4', [cats]), ('item', name), ...]"""
    parts = []
    for m in re.finditer(r"(Level \d+ )?(?:Figurehead )?Drawings \(([^)]*)\)", text):
        parts.append(("drawings", (m.group(1) or "").strip(), [c.strip().lower() for c in m.group(2).split(",")]))
    text = re.sub(r"(Level \d+ )?Drawings \([^)]*\)", "", text)
    if re.search(r"Level 10 Figurehead Drawings", text):
        parts.append(("drawings", "Level 10", ["figurehead drawings"]))
        text = text.replace("Level 10 Figurehead Drawings", "")
    m = re.search(r"Flame, Green, Gold, White and Black Weapon and Armor Drawings", text)
    if m:
        parts.append(("drawings", "dragon", ["weapons", "sewing"]))
        text = text.replace(m.group(0), "")
    parts += [("item", t.strip()) for t in text.split(",") if t.strip()]
    return parts


def sea_rows(fname, dfile, col):
    for r in rows(fname):
        cite = f"{SRC} {dfile} #{r['row']} '{r['name']}'"
        w = world_s.get(SEA_ALIAS.get(snorm(r["name"]), snorm(r["name"])))
        parts = sea_drop_parts(r.get(col) or "")
        if not w:
            for p in parts:
                record("sea_drops", "", r["name"], "drop", None, p[1] if p[0] == "item" else f"{p[1]} drawings ({', '.join(p[2])})", "unmatched",
                       "no sea boss of ours by this name", cite=cite)
            continue
        table = sea.get("Loot", {}).get(w.get("Loot") or "", [])
        drawings = [names.get(k, "") for k in (ship_drawings.get(snorm(w["Name"])) or {}).get("Drawings", [])] + \
                   [names.get(d["Item"], "") for d in table if re.search(r"drawing", names.get(d["Item"], ""), re.I)]
        for p in parts:
            if p[0] == "drawings":
                for cat in p[2]:
                    rx = dict(SEA_CATS).get(cat)
                    if p[1] == "dragon":
                        rx = r"dragon.*" + ("(sword|axe|gun)" if cat == "weapons" else "(armou?r|uniform)")
                    have_ = [d for d in drawings if rx and re.search(rx, d, re.I)]
                    record("sea_drops", w["Key"], w["Name"], f"drawings: {cat}", "; ".join(have_[:3]) or None, f"{p[1]} drawings: {cat}",
                           "confirmed" if have_ else "conflict",
                           f"{len(have_)} drawing(s) of ours" if have_ else
                           "ours lists none of this kind; kept: our boss-by-boss list (IGG forum 2009 / 52pk 2007 / Snail) against the Almanac's "
                           "list repeated for every boss", cite=cite)
                continue
            n = snorm(p[1])
            if n in SAFES:
                record("sea_drops", w["Key"], w["Name"], "drop", None, p[1], "unmatched",
                       f"{SAFES[n]} is in the 0.70 namelist only (no item data, nothing says what it holds or what opens it); the 52pk 2007 "
                       "drop list agrees the bosses drop safes (v7 drops_found_v4.csv): not added", cite=cite)
                continue
            keys, how = drop_keys(SEA_ITEM_ALIAS.get(n, p[1]))
            if not keys:
                record("sea_drops", w["Key"], w["Name"], "drop", None, p[1], "unmatched", "no 0.70 article with item data by this name", cite=cite)
                continue
            k = keys[0]
            if any(d["Item"] == k for d in table):
                applied_ = ALMANAC_CITED.search(w.get("Source", "")) and names.get(k, "") in w.get("Source", "")
                chance = next(d["ChancePercent"] for d in table if d["Item"] == k)
                record("sea_drops", w["Key"], w["Name"], "drop", f"{names.get(k)} {chance}%", p[1], "added (applied)" if applied_ else "confirmed",
                       f"{k} in loot table '{w.get('Loot')}'", cite=cite)
                if applied_:
                    apply_rows.append({"target": "seadrop", "key": w["Key"], "name": names.get(k), "property": "drop", "field": k, "value": chance, "old": "",
                                       "decision": "added", "cite": cite, "why": "data/game/seacombat.json carries it"})
                continue
            gear = [d["ChancePercent"] for d in table if not re.search(r"drawing", names.get(d["Item"], ""), re.I) and d["ChancePercent"] < 100]
            chance = min(gear) if gear else 25
            record("sea_drops", w["Key"], w["Name"], "drop", None, p[1], "added",
                   f"{k} ({how}) at {chance}%, the boss table's other gear (its BOSS cannon) [estimate]", cite=cite)
            apply_rows.append({"target": "seadrop", "key": w["Key"], "name": names.get(k), "property": "drop", "field": k, "value": chance, "old": "",
                               "decision": "added", "cite": cite, "why": "add to a loot table of the boss's own in data/game/seacombat.json"})


sea_rows("pirate_bosses.csv", "Piratenbosse.data", "drop")
sea_rows("high_sea_bosses.csv", "Hochseebosse.data", "reward")

# ------------------------------------------------------------------ write
FIELDS = ["key", "name", "property", "ours", "almanac", "decision", "why", "cite"]
for domain, items in cross.items():
    with open(os.path.join(AL, f"crossref_{domain}.csv"), "w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, FIELDS, lineterminator="\n")
        w.writeheader()
        w.writerows(items)
with open(os.path.join(AL, "almanac_apply.csv"), "w", newline="", encoding="utf-8") as f:
    w = csv.DictWriter(f, ["target", "key", "name", "property", "field", "value", "old", "decision", "cite", "why"], lineterminator="\n")
    w.writeheader()
    w.writerows(apply_rows)
with open(os.path.join(AL, "crossref_summary.json"), "w", encoding="utf-8") as f:
    json.dump({k: dict(v) for k, v in sorted(summary.items())}, f, indent=1)
for k, v in sorted(summary.items()):
    print(k, dict(v))
print(len(apply_rows), "values to apply")
