"""
The land part of a BBO import: what the research client and the gatherer measured on land, as small fact tables.

    python -X utf8 land_import.py --bbo <folder holding BBO-DeepResearch and BBO-Gatherer> --stamp 20261229T0550Z
        --evidence <folder with the evidence export: loot-level-kills.csv, loot-parcels.csv> --previous 805:221 --previous-stamp 20261225T0655Z
        --out ../../data/game/research-070/bbo-live --label 1229

Reads the finished checkpoint copies only, read-only and immutable, and copies nothing. Writes no text or picture of BBO:
item and monster keys, counts, times and rates. Every rate carries its sample, its sessions and a 95 % Wilson range; "small"
marks a sample below 100 (the size the owner asked for), which never overrules a value of 0.70 or of the period.
"""
import argparse, collections, csv, json, math, os, sqlite3

SMALL = 100
SKILL_STUDY = {"SKILL_LUMBER": "US_LUMBER2", "SKILL_MINING": "US_MINING2", "SKILL_PLANTING": "US_PLANTING2"}


def wilson(k, n):
    if n == 0:
        return (None, None)
    z, p = 1.959964, k / n
    d = 1 + z * z / n
    mid, half = p + z * z / (2 * n), z * math.sqrt(p * (1 - p) / n + z * z / (4 * n * n))
    return (max(0, (mid - half) / d), min(1, (mid + half) / d))


def pct(x):
    return "" if x is None else f"{100 * x:.1f}"


def rate(k, n):
    low, high = wilson(k, n)
    return [pct(k / n) if n else "", pct(low), pct(high), "small" if n < SMALL else ""]


def span(values):
    values = sorted(set(values))
    return "" if not values else str(values[0]) if len(values) == 1 else f"{values[0]}-{values[-1]} ({len(values)})"


class Import:
    def __init__(self, a):
        self.a = a
        self.main = self.open("BBO-DeepResearch")
        self.gatherer = self.open("BBO-Gatherer")
        self.old_main, self.old_gatherer = map(int, a.previous.split(":"))
        self.names = {}
        for db in (self.main, self.gatherer):
            for key, name in db.execute("select item_key, display_name from items"):
                if name:
                    self.names.setdefault(key, name.replace("\x03", " "))
        self.keys = {}
        for key, name in self.names.items():
            self.keys.setdefault(name, key)

    def open(self, folder):
        path = os.path.join(self.a.bbo, folder, "checkpoints", f"research-{self.a.stamp}.sqlite").replace("\\", "/")
        db = sqlite3.connect(f"file:{path}?mode=ro&immutable=1", uri=True)
        db.execute("pragma query_only=on")
        return db

    def write(self, name, head, rows):
        path = os.path.join(self.a.out, f"{name}_{self.a.label}.csv")
        with open(path, "w", encoding="utf-8", newline="") as f:
            w = csv.writer(f, lineterminator="\n")
            w.writerow(head)
            w.writerows(rows)
        print(f"{os.path.basename(path)}: {len(rows)} rows")

    def evidence(self, name):
        with open(os.path.join(self.a.evidence, name), encoding="utf-8-sig", newline="") as f:
            return list(csv.DictReader(f))

    # ------------------------------------------------------------------ kills and drops

    def drops(self):
        """A drop chance is counted over the kills whose parcel was seen: a kill without a seen parcel says nothing."""
        kills = {k["fight"]: k for k in self.evidence("loot-level-kills.csv")}
        parcels = collections.defaultdict(lambda: collections.Counter())
        for p in self.evidence("loot-parcels.csv"):
            if p["fight"] in kills:
                parcels[p["fight"]][p["key"]] += int(float(p["quantity"] or 1))
        with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "data", "game", "generated", "strings.json"), encoding="utf-8") as f:
            names = {k: v for k, v in next(v for v in json.load(f).values() if isinstance(v, dict) and "IDName00000248" in v).items()}
        for key, name in self.main.execute("select distinct name_key, display_name from sightings where kind_category='monster' or name_key like 'IDName%'"):
            if name:
                names.setdefault(key, name.replace("\x03", " "))
        groups = collections.defaultdict(list)
        for fight, k in kills.items():
            groups[(k["enemy"], int(k["mob_level"] or 0), int(k["mob_hp"] or 0))].append(fight)
        rows, pieces, gaps = [], collections.defaultdict(lambda: [0, 0, 0, []]), []
        for (enemy, level, hp), fights in sorted(groups.items(), key=lambda g: (g[0][1], g[0][0], g[0][2])):
            seen = [f for f in fights if parcels.get(f)]
            sessions = [int(kills[f]["sid"]) for f in fights]
            base = [enemy, names.get(enemy, ""), level, hp, len(fights), len(seen)]
            items = collections.Counter(i for f in seen for i in parcels[f])
            for item, n in sorted(items.items(), key=lambda i: (-i[1], i[0])):
                got = sorted(parcels[f][item] for f in seen if parcels[f][item])
                rows.append(base + [item, self.names.get(item, "Silver Coin" if item == "IDName00004390" else ""), n, sum(got), got[0], got[-1]] + rate(n, len(seen)) + [span(sessions)])
            band = "1-9" if level < 10 else "10-19" if level < 20 else "20-39" if level < 40 else "40-59" if level < 60 else "60 and up"
            for f in seen:
                for key in (band, "all"):
                    pieces[key][0] += 1
                    got = sum(n for i, n in parcels[f].items() if "btsp" in i)  # the client's own word in a map piece's key
                    if got:
                        pieces[key][1] += 1
                        pieces[key][2] += got
                        pieces[key][3].append(int(kills[f]["sid"]))
            # the same monster far below and near the player's level: silver and the share of kills with any article
            parts = collections.defaultdict(list)
            for f in seen:
                parts["gap up to 9" if int(kills[f]["vocation"] or 0) - level < 10 else "gap 10-29" if int(kills[f]["vocation"] or 0) - level < 30 else "gap 30 and more"].append(f)
            for part, members in sorted(parts.items()):
                silver = [parcels[f]["IDName00004390"] for f in members if parcels[f]["IDName00004390"]]
                articles = sum(any(i != "IDName00004390" for i in parcels[f]) for f in members)
                gaps.append([enemy, names.get(enemy, ""), level, part, len(members), len(silver), f"{sum(silver) / len(silver):.1f}" if silver else "", articles] + rate(articles, len(members)) + [span([int(kills[f]["sid"]) for f in members])])
        self.write("bbo_land_drops", ["monster", "name", "level", "hp", "kills", "parcels_seen", "item", "item_name", "parcels_with_item", "units", "least", "most", "percent", "low95", "high95", "sample", "sessions"], rows)
        self.write("bbo_land_level_gap", ["monster", "name", "level", "player_level_minus_monster", "parcels_seen", "with_silver", "mean_silver", "with_article", "percent", "low95", "high95", "sample", "sessions"], gaps)
        self.write("bbo_land_map_pieces", ["monster_level", "parcels_seen", "parcels_with_pieces", "pieces", "percent", "low95", "high95", "sample", "sessions_with_a_find"],
                   [[k, v[0], v[1], v[2]] + rate(v[1], v[0]) + [" ".join(map(str, sorted(set(v[3]))))] for k, v in sorted(pieces.items())])

    # ------------------------------------------------------------------ gathering

    def study(self, context, skill, cache={}):
        key = (context, skill)
        if key not in cache:
            row = self.gatherer.execute("select s.body from facts c join facts s on s.id=json_extract(c.body,'$.skills') where c.id=?", (context,)).fetchone()
            ranks = json.loads(row[0]).get("UniqueSkill") if row else None
            ranks = ranks.values() if isinstance(ranks, dict) else ranks or []
            cache[key] = next((int(r[1]) for r in ranks if r and r[0] == SKILL_STUDY.get(skill)), 0)
        return cache[key]

    def gathering(self):
        """One cycle ends with one line: an article, "failed", or "level too low" (a material above the worker's study or skill)."""
        level, state, cycles, wear, spans = {}, None, [], collections.Counter(), collections.defaultdict(list)
        tool, last = "", None
        sql = """select e.id, e.sid, e.us, e.scene, e.topic, e.key, e.v0, e.v1, e.context, f.body from events e left join facts f on f.id=e.detail
                 where e.topic in ('begin','end','notice','xp','request') or (e.topic='inventory' and f.body like '%"page":4,"slot":1}%') order by e.id"""
        for id_, sid, us, scene, topic, key, v0, v1, context, body in self.gatherer.execute(sql):
            data = json.loads(body) if body else None
            if topic == "begin":
                state, last = (key, sid, None, context), None
                continue
            if topic == "inventory":
                before = (data.get("before") or {}).get("DFG")
                tool = key or tool
                if state and state[0] == "gather" and before is not None:
                    wear[key] += 1
                continue
            if topic == "xp":
                row = data.get("row") or []
                if row and str(row[0]).startswith("SKILL_"):
                    if cycles and cycles[-1]["skill"] == row[0] and cycles[-1]["xp"] is None and cycles[-1]["sid"] == sid and us - cycles[-1]["us"] < 2_000_000 and level.get(row[0]) == int(row[1]):
                        cycles[-1]["xp"] = (v1 or 0) - (v0 or 0)
                    level[row[0]] = int(row[1])
                continue
            if topic == "end":
                continue
            text = str(data).replace("\x03", " ") if data is not None else ""
            if topic == "request":
                if key == "harvest" and isinstance(data, dict):
                    state = (state[0] if state else "gather", sid, data, context)
                elif key == "MakingItem":
                    state = ("craft", sid, None, context)
                continue
            if "entered the Mining state" in text or "entered the Timber-felling state" in text:
                state = ("gather", sid, state[2] if state else None, state[3] if state else context, "SKILL_MINING" if "Mining" in text else "SKILL_LUMBER")
                last = us
                continue
            if "exited from collecting" in text:
                last = None
                continue
            if not state or len(state) < 5 or state[1] != sid:
                continue
            outcome = item = None
            if text.startswith("You receive 1 ["):
                item = text[text.index("[") + 1:text.rindex("]")]
                outcome = "article"
            elif text.startswith("Collection Failed"):
                outcome = "failed"
            elif text.startswith("Your collection level is too low"):
                outcome = "above study"
            if outcome is None:
                continue
            skill = state[4]
            target = state[2] or {}
            cycles.append({"sid": sid, "us": us, "scene": scene, "skill": skill, "level": level.get(skill), "study": self.study(state[3], skill), "tool": tool, "item": item,
                           "outcome": outcome, "node": target.get("key") or "", "seconds": (us - last) / 1e6 if last else None, "xp": None})
            last = us
        self.cycles = cycles
        return cycles, wear

    def write_gathering(self):
        cycles, wear = self.gathering()
        groups = collections.defaultdict(list)
        for c in cycles:
            band = "" if c["level"] is None else f"{(c['level'] - 1) // 10 * 10 + 1}-{(c['level'] - 1) // 10 * 10 + 10}"
            groups[(c["scene"], c["skill"], c["study"], band, c["tool"], c["node"])].append(c)
        rows = []
        for (scene, skill, study, band, tool, node), members in sorted(groups.items(), key=lambda g: tuple(map(str, g[0]))):
            n = len(members)
            times = sorted(c["seconds"] for c in members if c["seconds"] and 5 < c["seconds"] < 20)
            new = sum(c["sid"] > self.old_gatherer for c in members)
            base = [scene, skill, study, band, tool, node, n, new]
            tail = [f"{times[len(times) // 2]:.2f}" if times else "", span([c["sid"] for c in members])]
            for what, count in collections.Counter(c["item"] or c["outcome"] for c in members).most_common():
                rows.append(base + [self.keys.get(what, ""), what, count] + rate(count, n) + tail)
        paid = collections.defaultdict(collections.Counter)
        for c in cycles:
            if c["xp"] or c["outcome"] != "article":
                paid[(c["skill"], c["item"] or c["outcome"])][c["xp"] or 0] += 1
        self.write("bbo_gathering_xp", ["skill", "item", "result", "skill_xp", "cycles_with_this_xp", "cycles"],
                   [[s, self.keys.get(what, ""), what, n.most_common(1)[0][0], n.most_common(1)[0][1], sum(n.values())] for (s, what), n in sorted(paid.items())])
        self.write("bbo_gathering", ["scene", "skill", "study", "skill_level", "tool", "resource", "cycles", "cycles_new", "item", "result", "count", "percent", "low95", "high95", "sample", "median_seconds", "sessions"], rows)
        return wear

    # ------------------------------------------------------------------ crafts, plants, prices

    def crafts(self):
        rows = []
        for who, db, old in (("main", self.main, self.old_main), ("gatherer", self.gatherer, self.old_gatherer)):
            for item, skill_result, n, good, first, last, new in db.execute(
                    """select subject, '', count(*), sum(result='success'), min(sid), max(sid), sum(sid>?) from trials
                       where action='craft' and result in ('success','failed') group by 1 order by 1""", (old,)):
                rows.append([who, item, self.names.get(item, ""), n, new, good] + rate(good, n) + [f"{first}-{last}"])
        self.write("bbo_crafts", ["character", "item", "name", "attempts", "attempts_new", "made", "percent", "low95", "high95", "sample", "sessions"], rows)

    def plants(self):
        """What a wild plant and a sown plant give: every pick or harvest whose content was seen."""
        rows = []
        picks = self.main.execute("""select w.name, w.resource, min(w.level_before), max(w.level_before), max(w.study_rank), count(*), min(w.sid), max(w.sid), group_concat(w.request)
                                     from wild_harvests w group by 2 order by 2""").fetchall()
        for name, crop, low, high, study, n, first, last, requests in picks:
            got = self.main.execute(f"select item=?, quantity from harvest_items where request in ({requests})", (crop,)).fetchall()
            crops, seeds = [x for own, x in got if own], [x for own, x in got if not own]
            rows.append(["wild plant picked", crop, name, f"{low}-{high}", study, n, len(crops), sum(crops), len(seeds), sum(seeds), "small", f"{first}-{last}"])
        grown = collections.defaultdict(list)
        for trial, sid, key, amount in self.gatherer.execute("""select t.id, t.sid, e.key, max(e.v1) from trials t join events e on e.trial=t.id
                where t.action='harvest' and e.topic='loot' and coalesce(e.v1,0)>coalesce(e.v0,0) group by 1,3"""):
            grown[(sid, trial)].append((key, amount))
        kinds = collections.defaultdict(list)
        for (sid, trial), got in grown.items():
            seed = next((k for k, _ in got if k.startswith("IDName000044")), "")
            kinds[seed].append((sid, sum(a for k, a in got if k != seed), sum(a for k, a in got if k == seed)))
        for seed, got in sorted(kinds.items()):
            rows.append(["sown plant harvested", seed, self.names.get(seed, ""), "", "", len(got), sum(c > 0 for _, c, _ in got), sum(c for _, c, _ in got), sum(s > 0 for _, _, s in got), sum(s for _, _, s in got),
                         "small" if len(got) < SMALL else "", span([s for s, _, _ in got])])
        self.write("bbo_plants", ["what", "key", "name", "planting_level", "study", "times", "times_with_crop", "crops", "times_with_seed", "seeds", "sample", "sessions"], rows)

    def dungeons(self):
        """How thick monsters stand: most seen in one visit (an upper limit: ids are used again) and, every 30 s, how far each stands from the next."""
        import datetime
        at = lambda s: datetime.datetime.fromisoformat(s.replace("Z", "+00:00")).timestamp()
        rows = []
        for scene in (1038020, 1503018, 1505005, 1505006, 1505007, 1508008, 1508018):
            visits, sids = collections.defaultdict(list), []
            for visit, sid, x, z, first, last in self.main.execute("""select s.visit_id, v.session_id, s.x, s.z, s.first_utc, s.last_utc from sightings s join visits v on v.id=s.visit_id
                    where v.scene_id=? and s.kind=3 and s.x is not null and (s.name_key between 'IDName00002184' and 'IDName00002244' or s.name_key like 'IDName0000508%')""", (scene,)):
                visits[visit].append((at(first), at(last), x, z))
                sids.append(sid)
            near, crowd, groups, most = [], [], [], 0
            for seen in visits.values():
                for step in sorted({round(m[0] / 30) for m in seen}):
                    alive = [m for m in seen if m[0] <= step * 30 <= m[1]]
                    most = max(most, len(alive))
                    if len(alive) < 2:
                        continue
                    group = list(range(len(alive)))
                    for i, a in enumerate(alive):
                        away = [math.hypot(a[2] - b[2], a[3] - b[3]) if i != j else 1e9 for j, b in enumerate(alive)]
                        near.append(min(away))
                        crowd.append(1 + sum(d < 20 for d in away))
                        for j, d in enumerate(away):
                            if d < 8 and group[i] != group[j]:
                                old = group[j]
                                group = [group[i] if g == old else g for g in group]
                    groups += collections.Counter(group).values()
            middle = lambda v: sorted(v)[len(v) // 2]
            rows.append([scene, len(visits), len(near), most, f"{middle(near):.1f}", middle(crowd), middle(groups), sorted(groups)[len(groups) * 9 // 10], span(sids)])
        self.write("bbo_dungeon_groups", ["scene", "visits", "readings", "most_in_view_at_once", "median_metres_to_next", "median_within_20_m", "median_group_8_m", "group_90_percent", "sessions"], rows)

    def prices(self):
        path = os.path.join(self.a.bbo, "BBO-DeepResearch", "checkpoints", f"research-{self.a.previous_stamp}.sqlite").replace("\\", "/")
        old = sqlite3.connect(f"file:{path}?mode=ro&immutable=1", uri=True)
        sql = """select scene, npc_key, item_key, side, status, count(*), min(unit_price), max(unit_price), sum(observations) from npc_prices
                 where unit_price>0 group by 1,2,3,4,5 order by 1,2,3,4,5"""
        known = {tuple(r[:5]): (r[6], r[7]) for r in old.execute(sql)}
        rows = [list(r) + ["new" if tuple(r[:5]) not in known else "changed"] for r in self.main.execute(sql) if known.get(tuple(r[:5])) != (r[6], r[7])]
        self.write("bbo_npc_prices", ["scene", "npc", "item", "side", "status", "offers", "least", "most", "observations", "against_the_previous_import"], rows)


def main():
    p = argparse.ArgumentParser()
    for name in ("bbo", "stamp", "evidence", "previous", "previous-stamp", "out", "label"):
        p.add_argument("--" + name, required=True)
    i = Import(p.parse_args())
    i.drops()
    wear = i.write_gathering()
    print("tool wear readings inside gathering:", dict(wear), "cycles", len(i.cycles))
    i.plants()
    i.dungeons()
    i.crafts()
    i.prices()


if __name__ == "__main__":
    main()
