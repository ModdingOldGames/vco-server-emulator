#!/usr/bin/env python3
"""Condenses what BBO-DeepResearch and BBO-Gatherer measured of ships into data/game/research-070/bbo-live/sea_*.csv
(docs/bbo-sea-1229.md): numbers, keys and ship names only, no BBO texts, no players, no places.

    python -I tools/bbo-measured/sea_1229.py --deep <checkpoint.sqlite> --gather <checkpoint.sqlite> --export <folder> --stamp <stamp> --out data/game/research-070/bbo-live

The checkpoints are finished copies and opened read only (mode=ro, immutable). --export holds the csv files that
BBO-DeepResearch/deep/*.py write from the same checkpoint (sustained_turns, npc_turn_models, npc_wind_models, npc_sail_damage,
ram_trials, ram_angle_speed). The same input gives the same files.
"""
import argparse
import csv
import os
import re
import sqlite3
import statistics as st
from collections import defaultdict


def num(v):
    try:
        return float(v)
    except (TypeError, ValueError):
        return None


def r(v, digits=2):
    if v is None:
        return ""
    s = f"{v:.{digits}f}"
    if "." in s:
        s = s.rstrip("0").rstrip(".")
    return "0" if s == "-0" else s


def pct(values, share):
    values = sorted(values)
    return values[min(len(values) - 1, int(round(share * (len(values) - 1))))]


def main():
    ap = argparse.ArgumentParser()
    for name in ("deep", "gather", "export", "stamp", "out"):
        ap.add_argument("--" + name, required=True)
    a = ap.parse_args()
    note = f"# BBO live server, measured; checkpoint {a.stamp}; made by tools/bbo-measured/sea_1229.py, see docs/bbo-sea-1229.md"

    def export(name):
        with open(os.path.join(a.export, name + ".csv"), encoding="utf-8", newline="") as f:
            return list(csv.DictReader(f))

    def out(name, header, rows):
        with open(os.path.join(a.out, name + ".csv"), "w", encoding="utf-8", newline="\n") as f:
            f.write(note + "\n")
            w = csv.writer(f, lineterminator="\n")
            w.writerow(header)
            w.writerows(rows)
        print(name, len(rows))

    # 1. turns held for a while: rate and circle
    groups = defaultdict(list)
    for x in export("sustained_turns"):
        if x["bumping"] not in ("", "0") or num(x["course_deg_s"]) is None or (num(x["seconds"]) or 0) < 2:
            continue
        hull = None
        if num(x["start_hull"]) is not None and num(x["start_max_hull"]):
            hull = num(x["start_hull"]) / num(x["start_max_hull"])
        band = "unknown" if hull is None else "whole" if hull > 0.99 else "50-99 %" if hull >= 0.5 else "under 50 %"
        # the player's own ship by its type, never by the name on it
        own_ship = x["side"] == "player"
        ship = x["player_ship_type"] if own_ship else x["name_key"]
        if ship:
            groups[(x["side"], ship, r(num(x["start_player_rot_speed"])) if own_ship else "", band)].append(x)
    rows = []
    for (side, ship, points, band), xs in sorted(groups.items()):
        rate = [abs(num(x["course_deg_s"])) for x in xs]
        rad = [num(x["track_radius_units"]) for x in xs if num(x["track_radius_units"]) and 0.9 <= (num(x["steering_ratio"]) or 0) <= 1.1
               and num(x["track_abs_deg_s"]) and 0.8 <= num(x["track_abs_deg_s"]) / abs(num(x["course_deg_s"])) <= 1.25]
        speed = [num(x["start_speed"]) for x in xs if num(x["start_speed"])]
        rows.append([side, ship, points, band, len(xs), len({x["sid"] for x in xs}), r(st.median(rate)), r(pct(rate, .1)), r(pct(rate, .9)),
                     r(st.median(speed)) if speed else "", r(st.median(rad), 0) if rad else ""])
    out("sea_turns", ["side", "ship", "turning_points", "hull", "turns", "sessions", "median_deg_s", "p10_deg_s", "p90_deg_s", "median_speed", "median_radius_units"], rows)

    # 2. turn figure by kind of ship (tenths of a degree a second), whole hull
    out("sea_turn_figures", ["ship", "tenths_per_s", "full_hull_reports", "damaged_reports", "damaged_exact"],
        [[x["name_key"], x["base"], x["full_reports"], x["damaged_reports"], x["exact"]] for x in export("npc_turn_models")])

    # 3. wind: speed = base + slope x angle off the wind (degrees)
    rows = [["npc", x["name_key"], x["wind"], r(num(x["base"]), 3), r(num(x["slope"]), 5), x["reports"], x["within_002"], r(num(x["mae"]), 3)] for x in export("npc_wind_models")]
    own = defaultdict(list)
    for x in export("ram_angle_speed"):
        own[(x["wind"], r(num(x["intercept"]), 3), r(num(x["slope"]), 5))].append(x)
    for (wind, base, slope), xs in sorted(own.items()):
        err = [abs(num(x["error"])) for x in xs]
        rows.append(["player", "own", wind, base, slope, len(xs), sum(e <= 0.02 for e in err), r(st.mean(err), 3)])
    out("sea_wind", ["side", "ship", "wind_level", "speed_before_the_wind", "change_per_degree", "reports", "within_0.02", "mean_error"], rows)

    # 4. sails shot away
    bins = defaultdict(list)
    for x in export("npc_sail_damage"):
        bins[min(9, int(num(x["sail_fraction"]) * 10))].append(x)
    out("sea_sail_damage", ["sail_share_from", "sail_share_to", "reports", "sessions", "median_speed_share", "model_min_1_or_1.5_x_share"],
        [[r(b / 10, 1), r((b + 1) / 10, 1), len(xs), len({x["sid"] for x in xs}), r(st.median(num(x["ratio"]) for x in xs), 3),
          r(st.median(min(1, 1.5 * num(x["sail_fraction"])) for x in xs), 3)] for b, xs in sorted(bins.items())])

    # 5. ramming, one row a try
    rows = []
    sessions = {}
    for x in export("ram_trials"):
        s = sessions.setdefault(x["sid"], len(sessions) + 1)
        hull, damage = num(x["max_hull"]), num(x["hull"])
        rows.append([s, x["victim_actor"] and "hit" or "no hit", r(num(x["estimated_range"]), 0), r(num(x["heading_error"]), 0), r(num(x["power"])), r(num(x["military_level"])),
                     r(hull, 0), r(damage, 0), r(num(x["sails"]), 0), r(num(x["crew"]), 0), r(num(x["hull_model_residual"]), 2),
                     r((num(x["contact_ms"]) or 0) / 1000, 1) if num(x["contact_ms"]) else "", x["sp_delta"]])
    out("sea_ram_trials", ["session", "result", "range_at_start", "degrees_off_the_bow", "ram_power", "military_level", "own_max_hull", "hull_damage", "sail_damage", "crew_damage",
                           "damage_minus_speed_x_hull_over_75", "seconds_to_contact", "sp_change"], rows)

    # 6. loot and hits, from both databases
    loot, hits = [], []
    for source, path in (("BBO-DeepResearch", a.deep), ("BBO-Gatherer", a.gather)):
        db = sqlite3.connect(f"file:{path}?mode=ro&immutable=1", uri=True)
        wrecks, items, seen = defaultdict(set), defaultdict(lambda: defaultdict(lambda: defaultdict(int))), defaultdict(set)
        has = {t for (t,) in db.execute("select name from sqlite_master where type in ('table','view')")}
        if "sea_loot" in has:
            for event, name, sid, key, amount in db.execute("select l.event,l.name,w.sid,l.key,l.quantity from sea_loot l join wrecks w on w.event=l.event where w.observation_of is null"):
                if not key:
                    continue
                name = re.sub(r"^Wreckage of \[(?:\d+ )?(.*)\]$", r"\1", str(name))
                wrecks[name].add(event)
                seen[name].add(sid)
                items[name][key][event] += amount or 0
        for name in sorted(wrecks, key=str):
            for key, got in sorted(items[name].items(), key=lambda kv: (-len(kv[1]), kv[0])):
                v = list(got.values())
                loot.append([source, name, len(wrecks[name]), len(seen[name]), key, len(v), min(v), r(st.median(v), 1), max(v)])
        if "naval_damage" in has:
            g = defaultdict(list)
            for direction, name, hull, sails, crew, sid in db.execute("select direction,name,hull,sails,crew,sid from naval_damage"):
                g[(str(direction), str(name))].append((hull, sails, crew, sid))
            for (direction, name), v in sorted(g.items()):
                if len(v) < 5:
                    continue
                col = lambda i: [x[i] for x in v if x[i] is not None]
                hits.append([source, direction, name, len(v), len({x[3] for x in v})] + [r(st.median(col(i)), 1) if col(i) else "" for i in range(3)]
                            + [max(col(0) or [0]), sum(1 for x in v if x[2])])
        db.close()
    out("sea_loot", ["source", "ship", "wrecks", "sessions", "item", "wrecks_with_it", "least", "median", "most"], loot)
    out("sea_hits", ["source", "direction", "ship", "hits", "sessions", "median_hull", "median_sails", "median_crew", "most_hull", "hits_with_crew_loss"], hits)


main()
