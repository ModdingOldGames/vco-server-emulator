"""BBO Atlas + BBO FieldClient world observations -> compact spawn, guard, NPC, plant and ship tables for Reborn.

Both sources are later-version (Bounty Bay Online 203, English live server, 2026-12-19..20) observations of server
messages: object kind, model, name key, placements (x, y, z, heading) and property bags (MaxHP, AT, DF, ...). They are
untrusted data: this script only reads the two SQLite databases (opened read-only) and writes derived numbers. No position
list is copied: mobs are reduced to spawn regions (centre + radius per species cluster), concurrent counts and stats.

The coordinate frame is the 0.70 scene frame unchanged: 592 of 702 BBO NPC sightings that share a name with one of our
map-mark NPCs stand within 5 m of it (Generator.BboSpawns070 / docs/research/bbo-atlas-spawns.md).

Reads (read-only):
  --atlas  BBO-Atlas data/atlas.sqlite (a copy is fine; WAL is read when beside it)
  --field  BBO-FieldClient observations/field.sqlite (optional; used for the Pyramid floors and the sea battle scenes)
Writes (data/game/research-070/bbo/):
  bbo_atlas_spawn_regions_070.csv  scene, species, region centre / radius, concurrent count, BBO stats (HP not halved)
  bbo_atlas_guards_070.csv         guard posts: scene, rank, model, post x/y/z, facing, patrol radius
  bbo_atlas_npcs_070.csv           non-hostile NPCs: scene, key, name, model, x/y/z, facing
  bbo_atlas_plants_070.csv         wild plant spots (kind 8 objects of a 0.70 crop key with a model)
  bbo_atlas_ships_070.csv          NPC ship hull / sail / crew readings (sea scenes)
Run: python -I -X utf8 tools/research/bbo_atlas_spawns.py --atlas <atlas.sqlite> --field <field.sqlite> --repo .
"""
import argparse, csv, json, math, os, sqlite3, statistics
from collections import Counter, defaultdict

ap = argparse.ArgumentParser()
ap.add_argument('--atlas', required=True)
ap.add_argument('--field')
ap.add_argument('--repo', default='.')
a = ap.parse_args()
OUT = os.path.join(a.repo, 'data/game/research-070/bbo')

def ro(path):
    return sqlite3.connect('file:' + path.replace('\\', '/') + '?mode=ro', uri=True)

GUARD_KEYS = {'IDName00004994': 'Guard', 'IDName00004995': 'Detective', 'IDName00004996': 'Soldier',
              'IDName00004997': 'Imperial Guard', 'IDName00004998': 'Guard', 'jinwei20091': 'Possedonia Guard'}
EPS = 30.0          # m: spawn points of one species closer than this (single linkage) form one region
MERGE = 60.0        # m: a lone point within this of a region joins it (a mob that had wandered)
MIN_RADIUS = 6.0    # m

atlas = ro(a.atlas)
names = {r[0]: r[1] for r in atlas.execute("select scene_id, name from scenes")}
status = {}
for sid, note in atlas.execute("select scene_id, note from survey_progress"):
    status[sid] = 'complete' if note and 'complete' in note else (note or '')

def props(js):
    try:
        return json.loads(js) if js else {}
    except ValueError:
        return {}

# ---------------------------------------------------------------- objects (one row per server object per visit)
objs = []  # dict(src, scene, visit, inst, kind, key, name, model, x, y, z, heading, p)
for row in atlas.execute("""select visit_id, instance, object_id, scene_id, kind, model, name_key, display_name, x, y, z, heading, props_json, first_utc
                            from sightings where kind in (3,6,16,17,18,19,20,22) order by first_utc"""):
    visit, inst, oid, scene, kind, model, key, name, x, y, z, heading, pj, first = row
    if x is None:
        continue
    objs.append(dict(src='atlas', scene=scene, visit=visit, inst=inst, oid=oid, kind=kind, key=key or '', name=name or '', model=model or 0,
                     x=x, y=y, z=z, heading=heading, p=props(pj)))
paths = defaultdict(list)
for visit, inst, x, z in atlas.execute("select visit_id, instance, x, z from positions where kind='land_npc'"):
    if x is not None and z is not None:
        paths[('atlas', visit, inst)].append((x, z))

field_names = {}
if a.field:
    field = ro(a.field)
    field_names = {k.lower(): n for k, n in field.execute("select key, name from names where name<>''")}
    for row in field.execute("""select run, instance, scene, kind, category, model, name_key, first_x, first_y, first_z, stats
                                from sightings where first_x is not null"""):
        run, inst, scene, kind, cat, model, key, x, y, z, st = row
        p = props(st)
        k = 6 if cat == 'ship NPC' else 3
        objs.append(dict(src='field', scene=scene, visit=run, inst=inst, oid=None, kind=k, key=key or '', name=field_names.get((key or '').lower(), key or ''),
                         model=model or 0, x=x, y=y, z=z, heading=p.get('Heading'), p=p))
    for run, inst, x, z in field.execute("select run, instance, x, z from positions where x is not null"):
        if z is not None:
            paths[('field', run, inst)].append((x, z))

def num(p, k):
    v = p.get(k)
    return v if isinstance(v, (int, float)) else None

def cluster(points, eps):
    n = len(points)
    parent = list(range(n))
    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i
    for i in range(n):
        for j in range(i + 1, n):
            if (points[i][0] - points[j][0]) ** 2 + (points[i][1] - points[j][1]) ** 2 <= eps * eps:
                parent[find(i)] = find(j)
    groups = defaultdict(list)
    for i in range(n):
        groups[find(i)].append(points[i])
    return sorted(groups.values(), key=lambda g: -len(g))

def r1(v):
    return '' if v is None else f'{v:.1f}'

# ---------------------------------------------------------------- mobs
mobs = [o for o in objs if o['kind'] == 3 and (num(o['p'], 'MaxHP') or 0) > 0 and (num(o['p'], 'AT') or 0) > 0
        and o['key'] not in GUARD_KEYS and not o['key'].lower().startswith('idname_pet') and o['key'] != 'flag']
species = defaultdict(list)
for o in mobs:
    species[(o['scene'], o['key'], o['model'])].append(o)

def spawn_points(group):
    """One point per server object: its first placement (Atlas: per visit and object id; Field: per run and instance)."""
    first = {}
    for o in group:
        k = (o['src'], o['visit'], o['oid'] if o['oid'] is not None else ('i', o['inst']))
        first.setdefault(k, o)
    return list(first.values())

def concurrent_count(group):
    """Mobs alive together: the most distinct server object ids of one Atlas visit (an object id is a spawn slot; a respawn
    reuses it); for Field-only species the most distinct spawn points (5 m apart) of one run."""
    atlas_ids = defaultdict(set)
    for o in group:
        if o['src'] == 'atlas' and o['oid'] is not None:
            atlas_ids[o['visit']].add(o['oid'])
    if atlas_ids:
        return max(len(v) for v in atlas_ids.values())
    runs = defaultdict(list)
    for o in group:
        runs[o['visit']].append((o['x'], o['z']))
    return max(len(cluster(pts, 5.0)) for pts in runs.values())

region_rows = []
for (scene, key, model), group in sorted(species.items()):
    concurrent = concurrent_count(group)
    firsts = spawn_points(group)
    pts = [(o['x'], o['z'], o['y']) for o in firsts]
    stats = Counter((num(o['p'], 'MaxHP'), num(o['p'], 'AT'), num(o['p'], 'DF'), num(o['p'], 'HitRatio'), num(o['p'], 'DodgeRatio'), num(o['p'], 'NpcLevel'))
                    for o in group).most_common(1)[0][0]
    hp, at, df, hit, dodge, level = stats
    name = next((o['name'] for o in group if o['name'] and o['name'] != key), key)
    cls = 'event' if (hp or 0) >= 50000 else 'mob'
    clusters = cluster(pts, EPS)
    big = [c for c in clusters if len(c) > 1] or clusters[:1]
    for c in clusters:
        if c in big:
            continue
        p = c[0]
        near = min(big, key=lambda b: min((q[0] - p[0]) ** 2 + (q[1] - p[1]) ** 2 for q in b))
        if min(math.hypot(q[0] - p[0], q[1] - p[1]) for q in near) <= MERGE:
            near.append(p)
        else:
            big.append(c)
    clusters = sorted(big, key=lambda g: -len(g))
    total = sum(len(c) for c in clusters)
    left = concurrent
    for i, c in enumerate(clusters):
        cx = sum(p[0] for p in c) / len(c); cz = sum(p[1] for p in c) / len(c)
        ys = [p[2] for p in c if p[2] is not None]
        cy = statistics.median(ys) if ys else None
        d = sorted(math.hypot(p[0] - cx, p[1] - cz) for p in c)
        radius = max(MIN_RADIUS, d[min(len(d) - 1, int(0.9 * len(d)))] + 3.0)
        count = max(1, round(concurrent * len(c) / total)) if i < len(clusters) - 1 else max(1, left)
        if left > 0:
            count = min(count, left)
        left -= count
        region_rows.append([scene, names.get(scene, ''), status.get(scene, ''), key, name, model, i + 1, r1(cx), r1(cy), r1(cz), f'{radius:.0f}', count,
                            len(c), concurrent, cls, level if level is not None else '', hp or '', at or '', df if df is not None else '',
                            hit if hit is not None else '', dodge if dodge is not None else '', ';'.join(sorted({o['src'] for o in group}))])

# ---------------------------------------------------------------- guards
guards = [o for o in objs if o['key'] in GUARD_KEYS and o['kind'] == 3 and o['src'] == 'atlas']
guard_rows = []
per_visit = defaultdict(lambda: defaultdict(list))
for o in guards:
    per_visit[o['scene']][o['visit']].append(o)
for scene in sorted(per_visit):
    # the visit that saw the most guards of the scene (distinct server object ids) gives the posts: one per guard
    visits = per_visit[scene]
    best = max(visits, key=lambda v: (len({o['oid'] for o in visits[v]}), len(visits[v])))
    seen_visits = len(visits)
    by_oid = {}
    for o in visits[best]:
        by_oid.setdefault(o['oid'], []).append(o)
    for oid, os_ in sorted(by_oid.items(), key=lambda kv: (kv[1][0]['x'], kv[1][0]['z'])):
        o = os_[0]
        path = [(q['x'], q['z']) for q in os_]
        for q in os_:
            path += paths.get(('atlas', q['visit'], q['inst']), [])
        patrol = max(math.hypot(px - o['x'], pz - o['z']) for px, pz in path)
        facing = int(round(o['heading'] / 50.0)) * 50 % 3600 if o['heading'] is not None else ''
        guard_rows.append([scene, names.get(scene, ''), o['key'], GUARD_KEYS[o['key']], o['model'], f"{o['x']:.1f}", f"{o['y']:.2f}" if o['y'] is not None else '',
                           f"{o['z']:.1f}", facing, f'{patrol:.0f}', len(os_), seen_visits, num(o['p'], 'MaxHP') or '', num(o['p'], 'AT') or '',
                           num(o['p'], 'DF') if num(o['p'], 'DF') is not None else ''])

# ---------------------------------------------------------------- non-hostile NPCs
npc_rows = []
peace = [o for o in objs if o['src'] == 'atlas' and o['kind'] in (3, 16, 17, 18, 19, 20, 22) and o['name']
         and not (num(o['p'], 'MaxHP') or 0) > 0 and o['key'] not in GUARD_KEYS]
grouped = defaultdict(list)
for o in peace:
    grouped[(o['scene'], o['key'], o['name'], o['model'])].append(o)
for (scene, key, name, model), group in sorted(grouped.items(), key=lambda kv: (kv[0][0], kv[0][2], kv[0][1], kv[0][3])):
    for c in cluster([(o['x'], o['z'], o) for o in group], 4.0):
        os_ = [p[2] for p in c]
        x = statistics.median(o['x'] for o in os_); z = statistics.median(o['z'] for o in os_)
        ys = [o['y'] for o in os_ if o['y'] is not None]
        hs = [o['heading'] for o in os_ if o['heading'] is not None]
        facing = Counter(int(round(h / 50.0)) * 50 % 3600 for h in hs).most_common(1)[0][0] if hs else ''
        npc_rows.append([scene, names.get(scene, ''), key, name, model, os_[0]['kind'], f'{x:.1f}', f'{statistics.median(ys):.2f}' if ys else '', f'{z:.1f}', facing, len(os_)])

# ---------------------------------------------------------------- wild plants
plant_rows = []
for scene, sname, name, key, model, x, y, z, seen in atlas.execute(
        "select scene_id, scene_name, display_name, name_key, model_id, x, y, z, sightings from v_world_resources order by scene_id, name_key, x, z"):
    if not model:
        continue
    plant_rows.append([scene, sname, key, name, model, f'{x:.1f}', f'{y:.2f}' if y is not None else '', f'{z:.1f}', seen])

# ---------------------------------------------------------------- ships
ship_rows = []
ships = defaultdict(list)
for o in objs:
    if o['kind'] not in (6,):
        continue
    hull = num(o['p'], 'S/MaxHP'); sails = num(o['p'], 'S/MaxSailHP')
    if not hull:
        continue
    ships[(o['scene'], o['key'], o['model'])].append((hull, sails, num(o['p'], 'S/MaxNumSailor'), num(o['p'], 'Level') or num(o['p'], 'ShipLevel'), o['src']))
for (scene, key, model), rs in sorted(ships.items()):
    hull, sails, crew, level, src = Counter(rs).most_common(1)[0][0]
    ship_rows.append([scene, names.get(scene, ''), key, field_names.get(key.lower(), ''), model, hull, sails or '', crew or '', level or '', len(rs), src])

def write(name, header, rows):
    path = os.path.join(OUT, name)
    with open(path, 'w', newline='', encoding='utf-8') as f:
        w = csv.writer(f, lineterminator='\n')
        w.writerow(header)
        w.writerows(rows)
    print(f'{name}: {len(rows)} rows, {os.path.getsize(path):,} bytes')

write('bbo_atlas_spawn_regions_070.csv',
      ['scene', 'scene_name', 'survey', 'key', 'bbo_name', 'model', 'region', 'x', 'y', 'z', 'radius', 'count', 'points', 'concurrent', 'class',
       'bbo_level', 'bbo_max_hp', 'bbo_attack', 'bbo_defence', 'bbo_hit', 'bbo_dodge', 'source'], region_rows)
write('bbo_atlas_guards_070.csv',
      ['scene', 'scene_name', 'key', 'rank', 'model', 'x', 'y', 'z', 'facing', 'patrol', 'sightings', 'visits', 'bbo_max_hp', 'bbo_attack', 'bbo_defence'], guard_rows)
write('bbo_atlas_npcs_070.csv', ['scene', 'scene_name', 'key', 'name', 'model', 'kind', 'x', 'y', 'z', 'facing', 'sightings'], npc_rows)
write('bbo_atlas_plants_070.csv', ['scene', 'scene_name', 'key', 'name', 'model', 'x', 'y', 'z', 'sightings'], plant_rows)
write('bbo_atlas_ships_070.csv', ['scene', 'scene_name', 'key', 'name', 'model', 'hull_max', 'sails_max', 'crew_max', 'level', 'sightings', 'source'], ship_rows)
print('objects', len(objs), 'mobs', len(mobs), 'species', len(species))
