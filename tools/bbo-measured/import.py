#!/usr/bin/env python3
"""Import measured BBO numbers from a BBO-DeepResearch research.sqlite into CSV tables.

Usage:
    python tools/bbo-measured/import.py --db <research.sqlite> --out docs/research/bbo-measured [--label <text>]

The source folder is never modified. The script copies the .sqlite file and its
-wal and -shm files (when present) into a temporary directory, opens the copy,
and deletes the copy at the end.

Only numbers and key ids are written. No BBO texts, display names, account or
character names, session ids, timestamps or positions of players.
The same db always gives byte-identical CSV files.
"""
import argparse
import csv
import datetime
import json
import os
import re
import shutil
import sqlite3
import sys
import tempfile
import time
from collections import defaultdict

VERSION = "1.0.0"

# ---------------------------------------------------------------- helpers


def fmt(v):
    """Fixed number formatting: ints as is, floats with at most 6 decimals."""
    if v is None:
        return ""
    if isinstance(v, bool):
        return "1" if v else "0"
    if isinstance(v, int):
        return str(v)
    if isinstance(v, float):
        if v != v:
            return ""
        s = format(round(v, 6), ".6f").rstrip("0").rstrip(".")
        return "0" if s in ("-0", "") else s
    return str(v)


def sort_key(row):
    out = []
    for v in row:
        if v is None:
            out.append((0, 0, ""))
        elif isinstance(v, (int, float)):
            out.append((1, v, ""))
        else:
            out.append((2, 0, str(v)))
    return out


def stats(values):
    vals = sorted(v for v in values if v is not None)
    n = len(vals)
    if not n:
        return 0, None, None, None, None
    mean = sum(vals) / n
    mid = n // 2
    med = vals[mid] if n % 2 else (vals[mid - 1] + vals[mid]) / 2
    return n, mean, vals[0], vals[-1], med


KEY_RE = re.compile(r"^[A-Za-z0-9_\-]+$")


def keyish(s):
    """Return s when it is a key-like token (no spaces, no brackets), else None."""
    if s is None:
        return None
    s = str(s)
    return s if KEY_RE.match(s) else None


def strict_key(s):
    """A key-like token that is clearly an id (has a digit, is an UPPER_CASE token or an
    IDName key), not a single display word."""
    s = keyish(s)
    if s is None:
        return None
    if re.search(r"\d", s) or re.fullmatch(r"[A-Z0-9_]+", s) or s.startswith("IDName"):
        return s
    return None


def base_key(name_key):
    """Composite ship keys are region key + base key; return the last IDName part."""
    parts = re.findall(r"IDName[0-9A-Za-z_]+?(?=IDName|$)", name_key or "")
    return parts[-1] if parts else None


class Source:
    def __init__(self, conn):
        self.conn = conn
        self.used = {}

    def rows(self, name, sql, args=()):
        cur = self.conn.execute(sql, args)
        cols = [d[0] for d in cur.description]
        data = [dict(zip(cols, r)) for r in cur.fetchall()]
        self.used[name] = max(self.used.get(name, 0), len(data))
        return data

    def table(self, name):
        return self.rows(name, 'SELECT * FROM "%s"' % name)


# ---------------------------------------------------------------- name maps


class Maps:
    """Display names in the source are only used to find keys; they are never written."""

    def __init__(self, src):
        self.src = src
        self._ship = None
        self._item = None

    def ship(self, name):
        if self._ship is None:
            exact, ends = {}, defaultdict(set)
            for r in self.src.rows("ship_observations",
                                   "SELECT DISTINCT name, name_key FROM ship_observations"):
                if r["name"] and r["name_key"]:
                    exact.setdefault(r["name"], set()).add(r["name_key"])
            self._ship = (exact, ends)
        exact, _ = self._ship
        if not name:
            return None
        m = re.fullmatch(r"Wreckage of \[(.*)\]", name)
        if m:
            name = m.group(1)
        if name in exact and len(exact[name]) == 1:
            k = next(iter(exact[name]))
            return base_key(k) if re.match(r"^\d+IDName", k) else k
        bases = set()
        for n, keys in exact.items():
            if n.endswith(" " + name):
                for k in keys:
                    bases.add(base_key(k))
        bases.discard(None)
        if len(bases) == 1:
            return next(iter(bases))
        return "unmapped"

    def item(self, display):
        if self._item is None:
            m = defaultdict(set)
            for r in self.src.rows("items", "SELECT item_key, display_name FROM items"):
                if r["display_name"]:
                    m[r["display_name"]].add(r["item_key"])
            self._item = m
        if display is None:
            return None
        keys = self._item.get(display)
        if keys and len(keys) == 1:
            return next(iter(keys))
        return "unmapped"


# ---------------------------------------------------------------- tables
# Each builder returns (columns, rows). Rows are sorted by the writer.

TABLES = []


def table(name, topic):
    def deco(fn):
        TABLES.append((name, topic, fn))
        return fn
    return deco


def pick(rows, cols):
    return [[r.get(c) for c in cols] for r in rows]


# --- gathering

@table("gathering_rates", "gathering")
def t_gathering_rates(src, maps):
    cols = ["skill", "level_before", "attempts", "successes", "restricted",
            "mean_seconds", "mean_cost", "success_fraction"]
    return cols, pick(src.table("gathering_rates"), cols)


@table("gathering_yields", "gathering")
def t_gathering_yields(src, maps):
    out = []
    for r in src.table("resource_yields"):
        out.append([r["scene"], r["skill"], r["level_before"], r["study_rank"], r["tool"],
                    r["outcome"], maps.item(r["item"]), r["attempts"], r["results"], r["runs"],
                    r["quantity"], r["result_fraction"], r["min_seconds"], r["mean_seconds"],
                    r["max_seconds"], r["measured_debits"], r["observed_sp"], r["recovered_sp"],
                    r["skill_xp"], r["profession_xp"]])
    cols = ["scene", "skill", "level_before", "study_rank", "tool", "outcome", "item_key",
            "attempts", "results", "runs", "quantity", "result_fraction", "min_seconds",
            "mean_seconds", "max_seconds", "measured_debits", "sp_spent", "sp_recovered",
            "skill_xp", "vocation_xp"]
    return cols, out


@table("gathering_xp", "xp")
def t_gathering_xp(src, maps):
    groups = defaultdict(list)
    for r in src.table("gathering_xp"):
        if r["delta"] is None:
            continue
        groups[(r["skill"], r["level_before"], r["outcome"], r["track"])].append(r["delta"])
    out = []
    for k, v in groups.items():
        n, mean, lo, hi, med = stats(v)
        out.append(list(k) + [n, mean, lo, hi, med])
    return ["skill", "level_before", "outcome", "track", "awards", "mean_xp", "min_xp",
            "max_xp", "median_xp"], out


# --- crafting

@table("craft_rates", "crafting")
def t_craft_rates(src, maps):
    out = []
    for r in src.table("craft_rates"):
        consumed = ""
        if r["consumed_items"]:
            try:
                d = json.loads(r["consumed_items"])
                consumed = ";".join("%s:%s" % (k, d[k]) for k in sorted(d) if strict_key(k))
            except ValueError:
                consumed = ""
        out.append([r["subject"], r["skill"], r["skill_level"], r["profession_rank"],
                    r["refining_rank"], r["tool"], r["material_setting"], r["timer_value"],
                    consumed, r["requests"], r["refusals"], r["successes"], r["failures"],
                    r["unresolved"], r["success_fraction"], r["measured_debits"], r["spent_sp"],
                    r["mean_debit"], r["mean_result_seconds"], r["durability_used"],
                    r["skill_xp"], r["profession_xp"]])
    return ["product_key", "skill", "skill_level", "vocation_rank", "refining_rank", "tool_key",
            "material_setting", "timer_value", "consumed_keys", "requests", "refusals",
            "successes", "failures", "unresolved", "success_fraction", "measured_debits",
            "sp_spent", "mean_sp_debit", "mean_result_seconds", "durability_used", "skill_xp",
            "vocation_xp"], out


# Our own plain category names for the recipe material types (the client's type words are not copied).
MATERIAL_CATEGORY = {
    "log": "wood", "timber": "lumber", "ore": "ore", "metal": "metal",
    "cloth": "fibre", "textiles": "fabric", "normalcrop": "crop",
}


def material_category(token):
    if not token:
        return ""
    return MATERIAL_CATEGORY.get(str(token).lower(), "other")


@table("recipe_materials", "crafting")
def t_recipe_materials(src, maps):
    seen = {}
    for r in src.table("recipe_book"):
        try:
            reqs = json.loads(r["requirements"] or "[]")
            mats = json.loads(r["materials"] or "[]")
        except ValueError:
            continue
        req = ";".join("%s:%s" % (q.get("key"), q.get("suffix")) for q in reqs
                       if keyish(q.get("key")))
        for m in mats:
            mtype = material_category(keyish(m.get("level")))
            row = (r["product"], req, mtype, m.get("key"), m.get("required"))
            seen[row] = seen.get(row, 0) + 1
    out = [list(k) + [v] for k, v in seen.items()]
    return ["product_key", "requirements", "material_category", "material_grade", "required",
            "observations"], out


# --- crops

@table("crop_rates", "crops")
def t_crop_rates(src, maps):
    cols = ["scene", "seed", "study_rank", "sow_level", "sown", "no_linked_harvest",
            "incomplete", "verified", "measured_debits", "mean_sow_debit",
            "measured_sow_awards", "mean_sow_xp", "observed_harvest_debits", "produce",
            "seeds_returned", "seed_only", "produce_fraction", "mean_produce", "mean_seeds",
            "latest_unripe_request", "earliest_listing", "timed_pickups", "mean_pickup_seconds"]
    names = ["scene", "seed_key"] + cols[2:19] + ["latest_unripe_seconds",
                                                 "earliest_listing_seconds"] + cols[21:]
    return names, pick(src.table("crop_rates"), cols)


# --- drops

@table("drops_land", "drops")
def t_drops_land(src, maps):
    cols = ["scene", "enemy", "key", "kills", "uncertain_fights", "resumed_fights",
            "fights_with_item", "units", "received", "observed_fraction"]
    return (["scene", "enemy_key", "item_key"] + cols[3:]), pick(src.table("hunting_drops"), cols)


@table("drops_sea", "drops")
def t_drops_sea(src, maps):
    wrecks = {}
    items = defaultdict(lambda: [set(), 0])
    for r in src.table("sea_loot"):
        enemy = maps.ship(r["name"])
        wrecks.setdefault(r["event"], (enemy, r["status"]))
        if r["key"] and r["quantity"]:
            it = items[(enemy, r["key"])]
            it[0].add(r["event"])
            it[1] += r["quantity"]
    per_enemy = defaultdict(lambda: [0, 0])
    for ev, (enemy, status) in wrecks.items():
        per_enemy[enemy][0] += 1
        if status == "all listed received":
            per_enemy[enemy][1] += 1
    out = []
    for enemy, (n, full) in per_enemy.items():
        out.append([enemy, "", n, full, "", "", ""])
    for (enemy, key), (evs, units) in items.items():
        n, full = per_enemy[enemy]
        out.append([enemy, key, n, full, len(evs), units, len(evs) / n if n else None])
    return ["enemy_key", "item_key", "wrecks", "wrecks_fully_received", "wrecks_with_item",
            "units", "observed_fraction"], out


@table("boarding_loot", "boarding")
def t_boarding_loot(src, maps):
    out = [[r["drop_event"], r["key"], r["amount"], r["observation"]]
           for r in src.table("boarding_loot")]
    return ["drop_event", "item_key", "amount", "observation"], out


# --- xp

@table("xp_skill_caps", "xp")
def t_xp_caps(src, maps):
    cols = ["track", "level", "cap", "samples"]
    return cols, pick(src.table("xp_caps"), cols)


@table("xp_vocation_caps", "xp")
def t_vocation_caps(src, maps):
    # WorkExpMax from the character's own level-change records ([old, new] pairs).
    counts = defaultdict(int)
    pairs = set()
    for r in src.rows("facts(WorkExpMax)",
                      "SELECT json_extract(body,'$.WorkLevel') l, json_extract(body,'$.WorkExpMax') m "
                      "FROM facts WHERE body LIKE '%WorkExpMax%'"):
        l, m = r["l"], r["m"]
        if isinstance(l, str) and l.startswith("["):
            try:
                ls, ms = json.loads(l), json.loads(m)
            except (ValueError, TypeError):
                continue
            for a, b in zip(ls, ms):
                if isinstance(a, int) and isinstance(b, int):
                    pairs.add((a, b))
        elif isinstance(l, int) and isinstance(m, int):
            counts[(l, m)] += 1
    out = []
    for (l, m) in sorted(pairs):
        out.append([l, m, counts.get((l, m), 0) + 1])
    return ["vocation_level", "work_exp_max", "observations"], out


@table("xp_land_kills", "xp")
def t_land_kill_xp(src, maps):
    lethal = {r["fight"]: r["lethal_hit"] for r in src.table("hunting_trials")}
    fights = defaultdict(lambda: {"sum": 0, "bad": False, "kill": None})
    enemy_of = {}
    for r in src.table("combat_xp"):
        if r["mode"] != "land":
            continue
        f = fights[(r["fight"], r["track"])]
        enemy_of[r["fight"]] = r["enemy"]
        if r["delta"] is None:
            f["bad"] = True
            continue
        f["sum"] += r["delta"]
        if lethal.get(r["fight"]) is not None and r["health_event"] == lethal[r["fight"]]:
            f["kill"] = (f["kill"] or 0) + r["delta"]
    groups = defaultdict(lambda: ([], [], [0]))
    for (fight, track), f in fights.items():
        g = groups[(enemy_of[fight], track)]
        if f["bad"]:
            g[2][0] += 1
            continue
        g[0].append(f["sum"])
        if f["kill"] is not None:
            g[1].append(f["kill"])
    out = []
    for (enemy, track), (tot, kill, bad) in groups.items():
        n, mean, lo, hi, med = stats(tot)
        kn, kmean, klo, khi, _ = stats(kill)
        out.append([enemy, track, n, bad[0], mean, lo, hi, med, kn, kmean, klo, khi])
    return ["enemy_key", "track", "fights", "fights_incomplete", "mean_fight_xp", "min_fight_xp",
            "max_fight_xp", "median_fight_xp", "kill_blows", "mean_kill_blow_xp",
            "min_kill_blow_xp", "max_kill_blow_xp"], out


@table("xp_sea_kills", "xp")
def t_sea_xp(src, maps):
    groups = defaultdict(lambda: defaultdict(int))
    for r in src.table("sea_xp"):
        if r["delta"] is None:
            continue
        groups[(maps.ship(r["name"]), r["track"])][r["event"]] += r["delta"]
    out = []
    for (enemy, track), evs in groups.items():
        n, mean, lo, hi, med = stats(list(evs.values()))
        out.append([enemy, track, n, mean, lo, hi, med])
    return ["enemy_key", "track", "kills", "mean_xp", "min_xp", "max_xp", "median_xp"], out


@table("xp_quests", "xp")
def t_quest_xp(src, maps):
    out = []
    for r in src.table("quest_xp"):
        measured = r["delta"] if r["delta"] is not None else r["estimated_xp"]
        out.append([r["quest"], r["track"], r["stated"], r["delta"], r["estimated_xp"],
                    measured, r["difference"], r["method"], r["estimate_basis"],
                    r["quest_popup_xp"]])
    return ["quest_id", "track", "stated_xp", "counter_xp", "estimated_xp", "measured_xp",
            "difference", "method", "estimate_basis", "popup_xp"], out


# --- combat and regeneration

def _fight_actors(src):
    """(sid, actor, serial) of the monster -> (enemy key, player skill, player defence)."""
    m = {}
    for r in src.table("hunting_trials"):
        m[(r["sid"], r["actor"], r["serial"])] = (r["enemy"], r["skill"])
    return m


@table("combat_land_hits", "formulas")
def t_land_hits(src, maps):
    actors = _fight_actors(src)
    g = defaultdict(lambda: {"hits": [], "miss": 0, "times": defaultdict(list)})
    for r in src.table("land_impacts"):
        if r["outcome"] != "hit":
            continue
        k_in = actors.get((r["sid"], r["source_actor"], r["source_serial"]))
        k_out = actors.get((r["sid"], r["victim_actor"], r["victim_serial"]))
        if k_in:
            e = g[(k_in[0], "enemy_to_player", k_in[1])]
            e["hits"].append(r["announced"])
            e["times"][(r["sid"], r["source_actor"], r["source_serial"])].append(r["us"])
        elif k_out:
            g[(k_out[0], "player_to_enemy", k_out[1])]["hits"].append(r["announced"])
    for r in src.table("land_misses"):
        k_in = actors.get((r["sid"], r["source_actor"], r["source_serial"]))
        k_out = actors.get((r["sid"], r["victim_actor"], r["victim_serial"]))
        if k_in:
            e = g[(k_in[0], "enemy_to_player", k_in[1])]
            e["miss"] += 1
            e["times"][(r["sid"], r["source_actor"], r["source_serial"])].append(r["us"])
        elif k_out:
            g[(k_out[0], "player_to_enemy", k_out[1])]["miss"] += 1
    out = []
    for (enemy, direction, skill), e in g.items():
        hits = len(e["hits"])
        n, mean, lo, hi, _ = stats(e["hits"])
        gaps = []
        for ts in e["times"].values():
            ts = sorted(t for t in ts if t is not None)
            gaps += [(b - a) / 1e6 for a, b in zip(ts, ts[1:]) if 0 < b - a < 5e6]
        gn, _, _, _, gmed = stats(gaps)
        att = hits + e["miss"]
        out.append([enemy, direction, skill, att, hits, e["miss"],
                    hits / att if att else None, mean, lo, hi,
                    gn if direction == "enemy_to_player" else None,
                    gmed if direction == "enemy_to_player" else None])
    return ["enemy_key", "direction", "player_skill", "swings", "hits", "misses",
            "hit_fraction", "mean_damage", "min_damage", "max_damage", "swing_gaps",
            "median_swing_seconds"], out


@table("combat_land_armour", "formulas")
def t_land_armour(src, maps):
    g = defaultdict(list)
    for r in src.table("armour_trials"):
        if r["outcome"] != "hit" or r["amount"] is None:
            continue
        g[(r["enemy"], r["enemy_attack"], r["defence"], r["clothing"])].append(r["amount"])
    out = []
    for k, v in g.items():
        n, mean, lo, hi, med = stats(v)
        out.append(list(k) + [n, mean, lo, hi, med])
    return ["enemy_key", "enemy_attack", "player_defence", "clothing_key", "hits",
            "mean_damage", "min_damage", "max_damage", "median_damage"], out


@table("combat_land_weapons", "formulas")
def t_land_weapons(src, maps):
    g = defaultdict(lambda: [0, 0, 0, 0, 0, [], []])
    for r in src.table("weapon_trials"):
        e = g[(r["enemy"], r["weapon"], r["skill"], r["initial_rank"], r["attack"])]
        e[0] += 1
        e[1] += r["notices"] or 0
        e[2] += r["hits"] or 0
        e[3] += r["failed_notices"] or 0
        e[4] += r["damage"] or 0
        e[5].append(r["weapon_xp"])
        e[6].append(r["bare_hand_xp"])
    out = []
    for k, e in g.items():
        out.append(list(k) + [e[0], e[1], e[2], e[3], e[2] / e[1] if e[1] else None,
                              e[4] / e[2] if e[2] else None, stats(e[5])[1], stats(e[6])[1]])
    return ["enemy_key", "weapon_key", "skill", "skill_rank", "player_attack", "fights",
            "swings", "hits", "failed", "hit_fraction", "mean_damage_per_hit",
            "mean_weapon_xp", "mean_bare_hand_xp"], out


@table("combat_sea_hits", "formulas")
def t_sea_hits(src, maps):
    g = defaultdict(lambda: ([], [], []))
    for r in src.table("naval_damage"):
        e = g[(r["direction"], maps.ship(r["name"]))]
        e[0].append(r["hull"])
        e[1].append(r["sails"])
        e[2].append(r["crew"])
    out = []
    for (direction, enemy), (h, s, c) in g.items():
        hn, hm, hl, hh, _ = stats(h)
        _, sm, sl, sh, _ = stats(s)
        _, cm, cl, ch, _ = stats(c)
        out.append(["enemy_to_player" if direction == "in" else "player_to_enemy", enemy,
                    len(h), hm, hl, hh, sm, sl, sh, cm, cl, ch])
    return ["direction", "enemy_key", "hits", "mean_hull", "min_hull", "max_hull",
            "mean_sails", "min_sails", "max_sails", "mean_crew", "min_crew", "max_crew"], out


@table("regen_hp_ticks", "formulas")
def t_hp_ticks(src, maps):
    g = defaultdict(lambda: ([], []))
    for r in src.table("hp_recovery_ticks"):
        e = g[(r["stance"], r["restore_rank"])]
        if r["before_hp"] is not None and r["after_hp"] is not None:
            e[0].append(r["after_hp"] - r["before_hp"])
        e[1].append(r["seconds"])
    out = []
    for k, (gain, sec) in g.items():
        n, gm, gl, gh, _ = stats(gain)
        sn, sm, sl, shh, smed = stats(sec)
        out.append(list(k) + [sn, gm, gl, gh, sm, smed, sl, shh])
    return ["stance", "restore_rank", "ticks", "mean_gain", "min_gain", "max_gain",
            "mean_seconds", "median_seconds", "min_seconds", "max_seconds"], out


@table("regen_sp_ticks", "formulas")
def t_sp_ticks(src, maps):
    g = defaultdict(lambda: ([], []))
    for r in src.table("sp_recovery_ticks"):
        e = g[(r["stance"],)]
        if r["before_sp"] is not None and r["after_sp"] is not None:
            e[0].append(r["after_sp"] - r["before_sp"])
        e[1].append(r["seconds"])
    out = []
    for k, (gain, sec) in g.items():
        n, gm, gl, gh, _ = stats(gain)
        sn, sm, sl, shh, smed = stats(sec)
        out.append(list(k) + [sn, gm, gl, gh, sm, smed, sl, shh])
    return ["stance", "ticks", "mean_gain", "min_gain", "max_gain", "mean_seconds",
            "median_seconds", "min_seconds", "max_seconds"], out


@table("first_aid_pulses", "formulas")
def t_first_aid(src, maps):
    g = defaultdict(lambda: ([], [], set()))
    for r in src.table("healing_pulses"):
        e = g[(r["max_hp"], r["displayed"])]
        e[0].append(r["net_gain"])
        e[1].append(r["seconds_since_previous"])
        e[2].add(r["request"])
    out = []
    for k, (gain, sec, reqs) in g.items():
        n, gm, _, _, _ = stats(gain)
        sn, _, _, _, smed = stats(sec)
        out.append(list(k) + [len(reqs), len(gain), gm, sn, smed])
    return ["max_hp", "displayed_heal", "uses", "pulses", "mean_net_gain", "intervals",
            "median_interval_seconds"], out


@table("sailor_treatment", "formulas")
def t_sailor_treatment(src, maps):
    per = defaultdict(list)
    for r in src.table("sailor_treatment"):
        per[(r["subject"], r["id"])].append((r["elapsed_seconds"], r["recovered"]))
    g = defaultdict(lambda: [0, [], []])
    for (subject, _), pulses in per.items():
        e = g[subject]
        e[0] += 1
        pulses.sort(key=lambda p: (p[0] is None, p[0]))
        e[1] += [p[1] for p in pulses]
        ts = [p[0] for p in pulses if p[0] is not None]
        e[2] += [b - a for a, b in zip(ts, ts[1:])]
    out = []
    for subject, (uses, rec, gaps) in g.items():
        n, rm, _, _, _ = stats(rec)
        gn, _, _, _, gmed = stats(gaps)
        out.append([subject, uses, n, sum(v for v in rec if v), rm, gmed])
    return ["item_key", "uses", "pulses", "recovered_total", "mean_recovered_per_pulse",
            "median_pulse_seconds"], out


@table("provision_use", "formulas")
def t_provisions(src, maps):
    g = defaultdict(lambda: ([], []))
    for r in src.table("provision_usage"):
        e = g[(r["item_key"], r["crew"], r["injured"])]
        e[0].append(r["units"])
        e[1].append(r["seconds_since_change"])
    out = []
    for k, (units, sec) in g.items():
        n, um, ul, uh, _ = stats(units)
        sn, _, _, _, smed = stats(sec)
        out.append(list(k) + [n, um, ul, uh, sn, smed])
    return ["item_key", "crew", "injured", "pulses", "mean_units", "min_units", "max_units",
            "timed_pulses", "median_pulse_seconds"], out


@table("outcomes", "formulas")
def t_outcomes(src, maps):
    out = []
    for r in src.table("outcomes"):
        subject = strict_key(r["subject"])
        if subject is None:
            continue
        out.append([r["action"], subject, r["attempts"], r["successes"], r["failures"],
                    r["success_fraction"]])
    return ["action", "subject_key", "attempts", "successes", "failures",
            "success_fraction"], out


# --- sea movement

@table("wind_pairs", "wind")
def t_wind_pairs(src, maps):
    cols = ["width", "wind_level", "wind_radians", "current_level", "current_radians",
            "weather_type", "waves", "aligned_speed", "opposed_speed"]
    return (["window_degrees"] + cols[1:]), pick(src.table("wind_pairs"), cols)


@table("ship_speed", "wind")
def t_ship_speed(src, maps):
    g = defaultdict(list)
    for r in src.table("speed"):
        if not r["speed"] or r["relative_wind_degrees"] is None:
            continue
        rel = abs(((r["relative_wind_degrees"] + 180.0) % 360.0) - 180.0)
        bucket = min(int(rel // 15) * 15, 165)
        g[(r["ship_type"], r["sail_state"], r["wind_level"], bucket)].append(r["speed"])
    out = []
    for k, v in g.items():
        n, mean, lo, hi, med = stats(v)
        out.append(list(k) + [n, mean, med, lo, hi])
    return ["ship_key", "sail_state", "wind_level", "relative_wind_from_degrees", "samples",
            "mean_speed", "median_speed", "min_speed", "max_speed"], out


# --- ships

@table("shipyard_offers", "ships")
def t_shipyard(src, maps):
    cols = ["ship", "slot", "level", "quoted", "requirement", "driving_skills", "materials",
            "crew_bonus", "cannon_bonus", "load_bonus", "hull_bonus", "sail_bonus"]
    seen = defaultdict(int)
    for r in src.table("shipyard_offers"):
        seen[tuple(r[c] for c in cols)] += 1
    out = [list(k) + [v] for k, v in seen.items()]
    return (["ship_key", "slot", "level", "quoted_silver", "requirement", "driving_skills",
             "materials", "crew_bonus", "cannon_bonus", "load_bonus", "hull_bonus",
             "sail_bonus", "observations"]), out


@table("ship_rebuilds", "ships")
def t_rebuilds(src, maps):
    out = []
    for r in src.table("ship_rebuilds"):
        mats = ""
        try:
            ms = json.loads(r["materials"] or "[]")
            mats = ";".join("%s:%s:%s" % (m.get("name_key"), m.get("key"), m.get("amount"))
                            for m in ms if keyish(m.get("name_key")))
        except ValueError:
            pass
        out.append([r["trial"], r["scene"], r["result"], r["old_ship"], r["new_ship"],
                    r["quoted"], r["debit"], mats, r["crew_before"], r["crew_after"]])
    return ["trial", "scene", "result", "old_ship_key", "new_ship_key", "quoted_silver",
            "silver_debit", "materials_key_grade_amount", "crew_before", "crew_after"], out


# --- boarding

@table("boarding_sides", "boarding")
def t_boarding_sides(src, maps):
    cols = ["hook", "ship_key", "crew", "enemy_crew", "side", "max_hp", "attack", "defence",
            "hit_ratio", "dodge_ratio", "visible_members", "deck_crew", "player_attack",
            "player_defence", "player_hit_ratio", "player_dodge_ratio"]
    return cols, pick(src.table("boarding_comparison"), cols)


@table("boarding_sailors", "boarding")
def t_boarding_sailors(src, maps):
    g = defaultdict(int)
    for r in src.table("boarding_sailors"):
        raw = r["side"] or ""
        # Older views call the enemy captain "other", newer ones "enemy captain".
        role = "captain" if raw == "other" or "captain" in raw else "sailor"
        side = "friendly" if raw.startswith("friendly") else "enemy"
        g[(r["hook"], r["ship_key"], r["crew"], r["enemy_crew"], side, role, r["model"],
           r["max_hp"], r["attack"], r["defence"], r["hit_ratio"], r["dodge_ratio"],
           r["npc_level"])] += 1
    out = [list(k) + [v] for k, v in g.items()]
    return ["hook", "enemy_ship_key", "crew", "enemy_crew", "side", "role", "model",
            "max_hp", "attack", "defence", "hit_ratio", "dodge_ratio", "npc_level",
            "members"], out


@table("boarding_hooks", "boarding")
def t_boarding_hooks(src, maps):
    out = []
    for r in src.table("boarding_attempts"):
        out.append([r["attempt"], r["estimated_distance"], r["hook_range"], r["crew"],
                    r["enemy_crew"], r["initial_sp"], 1 if r["range_refusal"] else 0,
                    1 if r["hook_failure"] else 0, 1 if r["deck_entry"] else 0,
                    r["seconds_to_entry"], r["observation"]])
    return ["attempt", "estimated_distance", "hook_range", "crew", "enemy_crew", "sp_before",
            "range_refused", "hook_failed", "deck_entered", "seconds_to_entry",
            "observation"], out


# --- trade

@table("npc_prices", "trade")
def t_npc_prices(src, maps):
    g = defaultdict(lambda: defaultdict(int))
    for r in src.table("npc_prices"):
        if strict_key(r["item_key"]) is None:
            continue
        g[(r["scene"], r["npc_key"], r["item_key"], r["side"], r["status"])][r["unit_price"]] += \
            r["observations"] or 0
    out = []
    for k, prices in g.items():
        ps = sorted(p for p in prices if p is not None)
        if not ps:
            continue
        mode = sorted(ps, key=lambda p: (-prices[p], p))[0]
        out.append(list(k) + [sum(prices.values()), len(ps), ps[0], ps[-1], mode])
    return ["scene", "npc_key", "item_key", "side", "status", "observations",
            "distinct_prices", "min_price", "max_price", "most_seen_price"], out


@table("guild_payments", "guild")
def t_guild(src, maps):
    out = []
    for r in src.table("guild_payments"):
        out.append([r["quest"], r["npc_key"], r["item_key"], r["quantity"], r["stacks"],
                    r["types"], r["bought"], r["cost"], r["payment"], r["reward_per_unit"]])
    return ["quest_id", "npc_key", "item_key", "quantity", "stacks", "item_types", "bought",
            "purchase_cost", "payment", "payment_per_unit"], out


# --- piracy

@table("pirate_demands", "piracy")
def t_pirate_demands(src, maps):
    cargo = {}
    for r in src.table("pirate_demands"):
        units = types = None
        try:
            d = json.loads(r["cargo"]) if r["cargo"] else {}
            units, types = sum(v for v in d.values() if isinstance(v, (int, float))), len(d)
        except (ValueError, AttributeError):
            pass
        cargo[r["event"]] = (r["scene"], units, types, r["observed_debit"])
    out = []
    for r in src.table("demand_ships"):
        scene, units, types, debit = cargo.get(r["event"], (None, None, None, None))
        out.append([r["event"], scene, maps.ship(r["enemy"]), r["npc_level"], r["ship_level"],
                    r["quoted_silver"], units, types, keyish(r["choice"]), debit,
                    1 if r["battle_entry"] else 0])
    return ["demand", "scene", "enemy_key", "npc_level", "ship_level", "quoted_silver",
            "cargo_units", "cargo_types", "choice", "observed_debit", "battle_followed"], out


@table("piracy_rates", "piracy")
def t_piracy(src, maps):
    cols = ["scene", "cargo_status", "watch", "chart_visits", "prompts", "candidates",
            "chart_seconds", "moving_seconds", "anchor_distance", "per_hour",
            "per_moving_hour", "per_100_units"]
    return cols, pick(src.table("piracy_rates"), cols)


# --- expeditions

@table("expeditions", "expeditions")
def t_expeditions(src, maps):
    res = {}
    for r in src.table("search_results"):
        res.setdefault(r["search"], r)
    out = []
    for r in src.table("expeditions"):
        s = res.get(r["trial"], {})
        try:
            tele = len(json.loads(r["telescopes"] or "[]"))
        except ValueError:
            tele = None
        out.append([r["trial"], r["scene"], r["assigned"], r["ship"], r["movement_level"],
                    r["navigation"], tele, r["seconds"], r["active_before"], r["active_after"],
                    r["injured_before"], r["injured_after"], r["supplies_before"],
                    r["supplies_after"], s.get("observed_seconds"), s.get("pulses"),
                    s.get("consumed"), s.get("navigation_xp"), s.get("movement_xp"),
                    s.get("ending"), s.get("result")])
    return ["trial", "scene", "assigned", "ship_key", "movement_level", "navigation",
            "telescopes", "start_seconds", "crew_before", "crew_after", "injured_before",
            "injured_after", "supplies_before", "supplies_after", "search_seconds",
            "search_pulses", "supplies_consumed", "navigation_xp", "movement_xp", "ending",
            "result"], out


@table("search_pulses", "expeditions")
def t_search_pulses(src, maps):
    g = defaultdict(list)
    for r in src.table("search_pulses"):
        g[(r["assigned"],)].append(r["interval_seconds"])
    out = []
    for k, v in g.items():
        n, mean, lo, hi, med = stats(v)
        out.append(list(k) + [n, mean, med, lo, hi])
    return ["assigned", "intervals", "mean_seconds", "median_seconds", "min_seconds",
            "max_seconds"], out


# ---------------------------------------------------------------- copy + run


def copy_db(db, tmp, attempts=5):
    names = [db] + [db + s for s in ("-wal", "-shm") if os.path.exists(db + s)]

    def snap():
        return [(os.path.getsize(n), os.stat(n).st_mtime_ns) if os.path.exists(n) else None
                for n in names]
    dest = os.path.join(tmp, os.path.basename(db))
    stable = False
    for i in range(attempts):
        try:
            before = snap()
            for n in names:
                shutil.copyfile(n, os.path.join(tmp, os.path.basename(n)))
        except OSError:
            # A writer can hold the file for a moment (for example a WAL checkpoint).
            if i == attempts - 1:
                raise
            time.sleep(3)
            continue
        if snap() == before:
            stable = True
            break
        time.sleep(2)
    return dest, stable, [os.path.basename(n) for n in names]


def write_csv(path, cols, rows):
    rows = [[fmt(v) for v in r] for r in sorted(rows, key=sort_key)]
    with open(path, "w", encoding="utf-8", newline="") as f:
        w = csv.writer(f, lineterminator="\r\n", quoting=csv.QUOTE_MINIMAL)
        w.writerow(cols)
        w.writerows(rows)
    return len(rows)


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[1])
    ap.add_argument("--db", required=True, help="path to research.sqlite (read-only)")
    ap.add_argument("--out", required=True, help="output folder for the CSV tables")
    ap.add_argument("--label", default=None, help="checkpoint name or date of the data")
    a = ap.parse_args(argv)

    db = os.path.abspath(a.db)
    out = os.path.abspath(a.out)
    if not os.path.isfile(db):
        sys.exit("no such db: %s" % a.db)
    if os.path.commonpath([out, os.path.dirname(db)]) == os.path.dirname(db):
        sys.exit("--out must not be inside the source folder")
    os.makedirs(out, exist_ok=True)

    tmp = tempfile.mkdtemp(prefix="bbo-measured-")
    written, skipped = {}, {}
    try:
        try:
            copy, stable, copied = copy_db(db, tmp)
        except OSError as e:
            sys.exit("could not copy the db (locked?): %s" % e)
        conn = sqlite3.connect(copy)
        try:
            conn.execute("SELECT count(*) FROM sqlite_master").fetchone()
            src = Source(conn)
            maps = Maps(src)
            for name, topic, fn in TABLES:
                try:
                    cols, rows = fn(src, maps)
                except (sqlite3.Error, KeyError, TypeError) as e:
                    skipped[name] = "%s: %s" % (type(e).__name__, e)
                    continue
                if not rows:
                    skipped[name] = "no rows"
                    continue
                written[name] = {"topic": topic,
                                 "rows": write_csv(os.path.join(out, name + ".csv"), cols, rows)}
            used = dict(sorted(src.used.items()))
        finally:
            conn.close()
    finally:
        shutil.rmtree(tmp, ignore_errors=True)

    meta = {
        "label": a.label,
        "imported_utc": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "script_version": VERSION,
        "source_file": os.path.basename(db),
        "copied_files": copied,
        "copy_stable": stable,
        "source_rows_read": used,
        "tables": dict(sorted(written.items())),
        "skipped": dict(sorted(skipped.items())),
    }
    with open(os.path.join(out, "_import.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(meta, f, indent=2, sort_keys=False)
        f.write("\n")
    for n, t in sorted(written.items()):
        print("%-22s %6d rows" % (n, t["rows"]))
    for n, why in sorted(skipped.items()):
        print("skipped %-14s %s" % (n, why))
    if not stable:
        print("warning: the source changed while copying; the copy may mix two states")


if __name__ == "__main__":
    main()
