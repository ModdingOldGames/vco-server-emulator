"""Puts one of the two sets of defence values for the expedition clothes of levels 56 to 84 into the game data.

    python tools/expedition_clothes_set.py suits      the suits only one profession can wear count as quest prizes (the values so far)
    python tools/expedition_clothes_set.py no-suits   they don't count (the lower values)
    add --ceiling    the coats of levels 56 to 64 no stronger than the best made one ten levels higher, with either set
    add --root DIR for another checkout, --check to only look (exit code 1 when something would change)

The values come from docs/design/expedition-clothes-correction.csv beside this script. Either set also puts the copies of the Infantry
Captain Uniform and of Timur Chain Mail in, and takes the originals out of the finds. On the cities' own articles it
sets defence, hit points, attack and dodge (the two coats of Bombay and Sri Lanka differ in all of them), on the others only defence.
Touches: data/game/overland/gear.json, data/game/overland/articles/*.json, data/game/item-looks.json, docs/values/overland-gear.csv.
Running it twice changes nothing more; the other set can be put in at any time.
"""
import argparse, csv, glob, io, json, os, re, sys

HERE = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TABLE = 'docs/design/expedition-clothes-correction.csv'
COPIES = 'data/game/overland/articles/later-made.json'
GEAR, LOOKS, LEDGER = 'data/game/overland/gear.json', 'data/game/item-looks.json', 'docs/values/overland-gear.csv'
NOTES = {
    'OVR15001': "The third captain wears it now. Each one let it out a little, and nobody ever took it in again.",
    'OVR15002': "The third captain wears it now. Each one took it in a little, and nobody ever let it out again.",
    'OVR15003': "Made long after Timur, from an old pattern. The smith says so himself. It's the buyers who don't.",
}
WHY = 'a worn or later-made copy; the original stays without a source'

parser = argparse.ArgumentParser(description=__doc__.split('\n')[0])
parser.add_argument('set', choices=['suits', 'no-suits'])
parser.add_argument('--root', default=HERE)
parser.add_argument('--check', action='store_true')
parser.add_argument('--ceiling', action='store_true', help='coats of levels 56 to 64 no stronger than the best made ten levels higher')
args = parser.parse_args()
changed = []


def read(name):
    with open(os.path.join(args.root, name), encoding='utf-8', newline='') as f:
        return f.read()


def write(name, text, old):
    if '\r\n' in (old or ''):
        text = text.replace('\r\n', '\n').replace('\n', '\r\n')
    if text == old:
        return
    changed.append(name)
    if not args.check:
        with open(os.path.join(args.root, name), 'w', encoding='utf-8', newline='') as f:
            f.write(text)


def dump(value, indent, old):
    return json.dumps(value, indent=indent, ensure_ascii=False) + ('\n' if old is None or old.endswith('\n') else '')


column = "Defence suits count 5/10/15" if args.set == 'suits' else "Defence suits don't count 5/10/15"
with open(os.path.join(HERE, TABLE), encoding='utf-8', newline='') as f:
    rows = list(csv.DictReader(f))
sides = {r['Article']: dict(zip(('AddMaxHP', 'AddAT', 'AddDodgeRatio'), map(int, r["HP/attack/dodge suits count" if args.set == 'suits' else "HP/attack/dodge suits don't count"].split('/')))) for r in rows}
goal = {r['Article']: [int(x) for x in r[column].split('/')] for r in rows}
if args.ceiling:
    for r in rows:
        if r['Defence under the ceiling 5/10/15 (hit points 305)']:
            goal[r['Article']] = [int(x) for x in r['Defence under the ceiling 5/10/15 (hit points 305)'].split('/')]
            sides[r['Article']]['AddMaxHP'] = 305
copy_of = {r['Article']: r for r in rows if r['Copy of (the original stays unchanged and without a source)']}
original = {r['Copy of (the original stays unchanged and without a source)']: key for key, r in copy_of.items()}

# --- gear.json: the values of the articles that had no source left, what longer trips add, and the finds
gear_old = read(GEAR)
gear = json.loads(gear_old)
points = lambda d: {'10': {'AddDF': d[1] - d[0]}, '15': {'AddDF': d[2] - d[0]}}


def in_place(table, make):
    """The table with an original's entry replaced by its copy's, at the same place."""
    out = {}
    for key, value in table.items():
        new = original.get(key, key)
        out[new] = make(new) if new != key else value
    return out


gear['Values'] = {k: v for k, v in gear['Values'].items() if k not in original}
gear['Points'] = in_place(gear['Points'], lambda key: points(goal[key]))
absent = []
own = {}
for path in sorted(glob.glob(os.path.join(args.root, 'data/game/overland/articles/*.json'))):
    name = os.path.relpath(path, args.root).replace('\\', '/')
    if name != COPIES:
        own[name] = (read(name), json.loads(read(name)))
ledger = {}   # (location, key) -> value
for key, d in goal.items():
    home = next((n for n, (_, data) in own.items() if key in data['Articles']), None)
    if key in copy_of:
        gear['Points'][key] = points(d)
    elif home:
        for stat, value in {'AddDF': d[0], **sides[key]}.items():
            own[home][1]['Articles'][key]['Set'][stat] = value
            ledger[(home, f'Articles.{key}.Set.{stat}')] = value
    elif key in gear['Values']:
        for stat, value in {'AddDF': d[0], 'AddMaxHP': sides[key]['AddMaxHP']}.items():
            if stat == 'AddDF' or stat in gear['Values'][key]:
                gear['Values'][key][stat] = value
                ledger[(GEAR, f'Values.{key}.{stat}')] = value
    else:
        absent.append(key)
        continue
    gear['Points'].setdefault(key, {'10': {}, '15': {}})
    for n, more in points(d).items():
        gear['Points'][key].setdefault(n, {})['AddDF'] = more['AddDF']
        ledger[(GEAR, f'Points.{key}.{n}.AddDF')] = more['AddDF']
for finds in gear['Found'].values():
    for find in finds:
        if find['Item'] in original:
            find['Item'], find['Why'] = original[find['Item']], WHY
write(GEAR, dump(gear, 1, gear_old), gear_old)
for name, (old, data) in own.items():
    write(name, dump(data, 2, old), old)

# --- the copies
copies = {'Note': "Copies of two articles whose original values are too strong for what a road may give. The originals keep their values and have no source.",
          'Articles': {}}
for key, r in copy_of.items():
    like = r['Copy of (the original stays unchanged and without a source)']
    copies['Articles'][key] = {'Name': r['Name'], 'Like': like, 'Note': NOTES[key], 'Set': {
        'Binding': 1, 'AddDF': goal[key][0], **sides[key]}}
old = read(COPIES) if os.path.exists(os.path.join(args.root, COPIES)) else None
write(COPIES, dump(copies, 2, old), old)

# --- the look: a row of its own where the original has one (else the generator's copy of WearModel does it)
looks_old = looks = read(LOOKS)
for like, key in original.items():
    row = re.search(r'^( *)"%s": (\{[^\n]*?\}),?\r?$' % like, looks, re.M)
    if row and f'"{key}"' not in looks:
        last = [m for m in re.finditer(r'^ *"(OVR\d+)": \{[^\n]*?\}(,?)(\r?\n)', looks, re.M) if int(m[1][3:]) < int(key[3:])][-1]
        line = last[0].rstrip('\r\n').rstrip(',') + ',' + last[3] + f'{row[1]}"{key}": {row[2]}{last[2]}' + last[3]
        looks = looks[:last.start()] + line + looks[last.end():]
json.loads(looks)
write(LOOKS, looks, looks_old)

# --- the value ledger
ledger_old = read(LEDGER)
table = list(csv.reader(io.StringIO(ledger_old)))
out, date = [], '2026-12-28'
for row in table:
    location, key = row[1], row[2]
    if (location, key) in ledger:
        row[3] = str(ledger.pop((location, key)))
    like = next((o for o in original if o in key), None)
    if like and location == GEAR:
        if key.startswith('Values.'):
            continue
        key = row[2] = key.replace(like, original[like])
        if key.startswith('Found.'):
            row[9] = WHY
        if (location, key) in ledger:
            row[3] = str(ledger.pop((location, key)))
    if location != COPIES:
        out.append(row)
for (location, key), value in ledger.items():
    out.append(['overland', location, key, str(value), '-', '-', '-', 'reborn-addition', TABLE, 'a value of clothes of the roads, from the set in use', date])
for key, article in copies['Articles'].items():
    r = copy_of[key]
    for stat, value in article['Set'].items():
        out.append(['overland', COPIES, f'Articles.{key}.Set.{stat}', str(value), '-', '-', '-', 'reborn-addition', TABLE,
                    f"{article['Name']}: a copy of {article['Like']}, whose original values stay (defence {r['Original defence']})" if stat != 'Binding' else f"{article['Name']}: bound like every find of a road, so that none is sold for silver", date])
text = io.StringIO()
csv.writer(text, lineterminator='\n').writerows(out)
write(LEDGER, text.getvalue(), ledger_old)

print(f"set '{args.set}':", ('would change ' if args.check else 'changed ') + (', '.join(changed) or 'nothing'))
if absent:
    print('not in the data yet (their city comes later), so not set:', ', '.join(absent))
sys.exit(1 if args.check and changed else 0)
