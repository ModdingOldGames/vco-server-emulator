"""Cross-reference of equipment stats with the BBO-Wiki research notebook and the 2009 Japanese wiki.

Reads (read-only):
  --wiki   the BBO-Wiki notebook data folder (stat-probes/equipment.csv, wiki.sqlite field_stock + observations)
  --repo   this repository (data/game/itemprops.json, data/game/generated/items.json + strings.json,
           data/game/research-070/vcwiki/items_found.csv)
Writes:
  data/game/research-070/items/gear_bbo_wiki_070.csv      what ContentGen applies (Generator.GearBboWiki070)
  data/game/research-070/items/gear_bbo_wiki_crossref.csv every compared value: ours, BBO, 2009 wiki, decision

Rules (docs/gear-progression.md, docs/research/bbo-wiki-crossref-items.md):
  * durability (DFG/DFGMax) and weight: the 2009 wiki row of the article, else the BBO tooltip of the article, else the
    class model (weapon type x quality variant, outfit / hat / jewellery family) [estimate]; only where ours is still the
    old placeholder (DFGMax 100 or none; weapon weight 3, clothes 2, hat 1);
  * quest jewellery (EspRes001xxx) seen in BBO: BBO stats and level requirement (no 0.70 or period source exists);
  * quest weapons / outfits (ZZB) seen in BBO: BBO is an upper bound (later builds raised early quest gear), so a
    stat of ours above the BBO value comes down to it; ours below stays.
Run: python -I tools/research/bbo_wiki_gear.py --wiki <BBO-Wiki>/data --repo .
"""
import argparse, collections, csv, json, os, re, sqlite3

ap = argparse.ArgumentParser()
ap.add_argument('--wiki', required=True)
ap.add_argument('--repo', default='.')
a = ap.parse_args()
R, W = a.repo, a.wiki
gen = json.load(open(os.path.join(R, 'data/game/generated/items.json'), encoding='utf-8'))
hand = json.load(open(os.path.join(R, 'data/game/itemprops.json'), encoding='utf-8'))
handGoods = json.load(open(os.path.join(R, 'data/game/items.json'), encoding='utf-8'))['Goods']
names = json.load(open(os.path.join(R, 'data/game/generated/strings.json'), encoding='utf-8'))['Strings']
props = dict(gen['ItemProps']); props.update(hand)
goods = dict(gen['Goods']); goods.update(handGoods)

WEAPONS = {'Sword', 'Falchion', 'Axe', 'Gun'}
JEWELS = {'Ring', 'Necklace', 'Badge'}
WEAR = WEAPONS | JEWELS | {'Clothes', 'Hat'}
gear = {k: p for k, p in props.items() if p.get('GoodsType') in WEAR and p.get('ItemType') == 10}
lower = {k.lower(): k for k in gear}

def norm(s):
    s = (s or '').lower().replace('lron', 'iron')
    return re.sub(r'[^a-z0-9]+', '', s)

byname = collections.defaultdict(list)
for k in gear:
    byname[norm(names.get(k, ''))].append(k)

KNOWN_DUR = sorted([250, 300, 350, 500, 630, 750, 945, 1000, 1100, 1260, 1500, 1890, 2100, 2400, 2500, 2520, 3000, 5000, 10000], key=lambda v: -len(str(v)))

def durability(text):
    """'750 / 750', OCR '7501 750', '6301630', '12607 1260' -> 750 / 630 / 1260 (the maximum, first number)."""
    digits = re.sub(r'[^0-9 /]', '', text or '').strip()
    first = re.split(r'[ /]', digits)[0] if digits else ''
    for v in KNOWN_DUR:
        if first.startswith(str(v)):
            return v
    return None

FIELDS = [('AddAT', r'^Atta[ce]k\s*:?\s*(\d+)'), ('AddDF', r'^Defen[sc]e\s*:?\s*(\d+)'), ('AddHitRatio', r'^Accuracy\s*:?\s*(\d+)'),
          ('AddDodgeRatio', r'^Dodge\s*:?\s*(\d+)'), ('NeedSkillLevel', r'Profession ?Level\s*:?\s*(\d+)'),
          ('Weight', r'^Weight\s*(\d+(?:\.\d+)?)')]

def parse_tooltip(lines):
    out = {}
    for s in lines:
        s = s.strip()
        for f, rx in FIELDS:
            m = re.search(rx, s, re.I)
            if m and f not in out:
                out[f] = float(m.group(1))
        if s.lower().startswith('durab') and 'DFGMax' not in out:
            v = durability(s[10:])
            if v: out['DFGMax'] = v
    return out

# --- evidence
bbo = collections.defaultdict(list)        # key -> [(source, {prop: value})]
for r in csv.DictReader(open(os.path.join(W, 'stat-probes/equipment.csv'), encoding='utf-8-sig')):
    k = lower.get(r['id'].lower())
    if not k:
        continue
    v = {}
    for f, c in [('AddAT', 'attack'), ('AddDF', 'defense'), ('AddHitRatio', 'accuracy'), ('AddDodgeRatio', 'dodge'), ('AddMaxHP', 'hp'),
                 ('AddMaxSP', 'sp'), ('NeedSkillLevel', 'profession_level')]:
        if r[c].strip():
            v[f] = float(r[c])
    if r['durability']:
        v['DFGMax'] = durability(r['durability'])
    if r['weight']:
        v['Weight'] = float(r['weight'])
    bbo[k].append(('BBO-Wiki stat-probes/equipment.csv ' + r['id'] + ' (BBO quest reward preview, 2026-12-16)', v))
db = sqlite3.connect(os.path.join(W, 'wiki.sqlite'))
for table, where in (('field_stock', 'location'), ('observations', 'area')):
    for title, stats, place in db.execute(f'select title, stats, {where} from {table}'):
        ks = byname.get(norm(title))
        if not ks:
            continue
        try:
            v = parse_tooltip(json.loads(stats or '[]'))
        except ValueError:
            continue
        if v:
            for k in ks:
                bbo[k].append((f'BBO-Wiki {table} "{title}" at {place} (BBO live tooltip)', v))
vc = {}
for r in csv.DictReader(open(os.path.join(R, 'data/game/research-070/vcwiki/items_found.csv'), encoding='utf-8')):
    if r['item_key']:
        vc[r['item_key']] = r

def consensus(k, prop):
    c = collections.Counter(v[prop] for _, v in bbo.get(k, []) if prop in v and v[prop] is not None)
    if not c:
        return None, None
    value = c.most_common(1)[0][0]
    src = next(s for s, v in bbo[k] if v.get(prop) == value)
    return value, src + (f' ({c[value]} of {sum(c.values())} reads)' if sum(c.values()) > 1 else '')

# --- class model (docs/gear-progression.md "Durability and weight")
BASE_DUR = {'Sword': 750, 'Falchion': 1260, 'Axe': 630, 'Gun': 630}
ARMOUR_WORDS = re.compile(r'leather|armou?r|battle|warrior|knight|templar|lord|ares|cuirass|loricae|plate', re.I)

def model(k, p):
    name = names.get(k, '')
    t = p.get('GoodsType')
    lvl = p.get('NeedSkillLevel') or 1
    if k.startswith('ZZB005'):
        return 5000, (1.0 if lvl <= 11 else 20.0), 'quest weapon class: BBO quest weapons all show 5000 / weight 20 (1 up to Lv 11)'
    if k.startswith('ZZB001') or k.startswith('ZZB002'):
        if t == 'Hat':
            return (2500 if lvl >= 115 else 1500), 5.0, 'quest hat class: BBO quest hats 1500 (2500 from Lv 115) / weight 5'
        return 1500, 15.0, 'quest outfit class: BBO quest outfits 1500 / weight 15'
    if k.startswith('EspRes001'):
        return 5000, 1.0, 'quest jewellery class: BBO metal/gem jewellery 5000 / weight 1'
    if k.startswith('IDName_XZB') and t in WEAPONS:
        return 2520, 15.0, 'command weapon class: 2009 wiki command weapons 2520 / weight 15-25'
    if t in WEAPONS:
        base = BASE_DUR[t]
        if re.match(r'high-?level', name, re.I):
            return base * 2, 20.0, f'shop {t.lower()} class: 2009 wiki base {base}, High-Level variant x2, weight 20'
        if re.match(r'(broad|light)\b', name, re.I):
            return int(round(base * 1.5)), 20.0, f'shop {t.lower()} class: 2009 wiki base {base}, Broad/Light variant x1.5, weight 20'
        return base, 20.0, f'shop {t.lower()} class: 2009 wiki / BBO {base}, weight 20'
    if t == 'Clothes':
        d = 1890 if ARMOUR_WORDS.search(name) else 1260
        return d, 10.0, f'shop clothes class: BBO {d} ({"armour / leather / battle" if d == 1890 else "dress / uniform"}), weight 10'
    if t == 'Hat':
        return 1260, 2.0, 'shop hat class: BBO 1260 / weight 2'
    return None, None, ''

PLACEHOLDER_WEIGHT = {'Sword': 3, 'Falchion': 3, 'Axe': 3, 'Gun': 3, 'Clothes': 2, 'Hat': 1, 'Ring': 1, 'Necklace': 1, 'Badge': 1}
apply_rows, cross = [], []

def put(k, prop, old, value, source, conf, decision):
    apply_rows.append(dict(key=k, name=names.get(k, ''), property=prop, old=old, value=value, source=source, confidence=conf, decision=decision))

for k in sorted(gear):
    p = gear[k]
    t = p.get('GoodsType')
    name = names.get(k, '')
    # comparison rows (everything seen)
    for prop in ('NeedSkillLevel', 'AddAT', 'AddDF', 'AddHitRatio', 'AddDodgeRatio', 'AddMaxHP', 'AddMaxSP', 'DFGMax', 'Weight'):
        b, bsrc = consensus(k, prop)
        w = vc.get(k)
        wv = None
        if w:
            wv = {'AddAT': w['attack'], 'NeedSkillLevel': w['need_skill_level'], 'DFGMax': w['durability'], 'Weight': w['weight'], 'AddHitRatio': w['hit']}.get(prop) or None
        if b is None and wv is None:
            continue
        cross.append(dict(key=k, name=name, goods_type=t, property=prop, ours=p.get(prop, ''), bbo=b if b is not None else '', wiki2009=wv or '', bbo_source=bsrc or ''))
    # durability + weight
    mdur, mw, mwhy = model(k, p)
    w = vc.get(k)
    old_dur = p.get('DFGMax')
    if old_dur in (None, 100) and mdur:
        if w and w['durability']:
            put(k, 'DFGMax', old_dur, int(w['durability']), f"vcwiki 2009 items_found {w['name_en'] or w['name_jp']} ({w['last_modified']})", 'medium', 'period source')
        elif consensus(k, 'DFGMax')[0]:
            v, s = consensus(k, 'DFGMax')
            put(k, 'DFGMax', old_dur, int(v), s, 'medium', 'BBO tooltip (BBO and the 2009 wiki agree on every shared shop value)')
        else:
            put(k, 'DFGMax', old_dur, mdur, mwhy + ' [estimate]', 'estimate', 'class model')
    old_w = p.get('Weight')
    if mw and old_w == PLACEHOLDER_WEIGHT.get(t):
        if w and w['weight']:
            put(k, 'Weight', old_w, float(w['weight']), f"vcwiki 2009 items_found {w['name_en'] or w['name_jp']} ({w['last_modified']})", 'medium', 'period source')
        elif consensus(k, 'Weight')[0]:
            v, s = consensus(k, 'Weight')
            put(k, 'Weight', old_w, float(v), s, 'medium', 'BBO tooltip (BBO and the 2009 wiki agree on every shared shop value)')
        elif mw != old_w:
            put(k, 'Weight', old_w, mw, mwhy + ' [estimate]', 'estimate', 'class model')
    # stats
    if k.startswith('EspRes001') and k in bbo:
        for prop in ('NeedSkillLevel', 'AddAT', 'AddDF', 'AddHitRatio', 'AddDodgeRatio', 'AddMaxHP', 'AddMaxSP'):
            v, s = consensus(k, prop)
            if v is not None and v != p.get(prop):
                put(k, prop, p.get(prop, ''), int(v), s, 'medium', 'BBO value: no 0.70 or period source gives this jewellery ladder')
    elif k.startswith('ZZB') and k in bbo:
        for prop in ('AddAT', 'AddDF', 'AddHitRatio', 'AddDodgeRatio', 'AddMaxHP', 'AddMaxSP'):
            v, s = consensus(k, prop)
            # BBO Bronze Falchion 558 / Carol Robe 635 are read or event outliers; a cap only ever lowers
            if v is not None and p.get(prop) is not None and p[prop] > v:
                put(k, prop, p[prop], int(v), s + ' as upper bound', 'medium', 'cap: ours above BBO, which raised quest gear')

out = os.path.join(R, 'data/game/research-070/items')
with open(os.path.join(out, 'gear_bbo_wiki_070.csv'), 'w', newline='', encoding='utf-8') as f:
    wr = csv.DictWriter(f, fieldnames=['key', 'name', 'property', 'old', 'value', 'source', 'confidence', 'decision'])
    wr.writeheader(); wr.writerows(apply_rows)
with open(os.path.join(out, 'gear_bbo_wiki_crossref.csv'), 'w', newline='', encoding='utf-8') as f:
    wr = csv.DictWriter(f, fieldnames=['key', 'name', 'goods_type', 'property', 'ours', 'bbo', 'wiki2009', 'bbo_source'])
    wr.writeheader(); wr.writerows(cross)
c = collections.Counter((r['property'], r['decision']) for r in apply_rows)
print(len(gear), 'gear;', len(bbo), 'with BBO evidence;', sum(1 for k in gear if k in vc), 'with 2009 wiki rows')
for (prop, dec), n in sorted(c.items()):
    print(f'{n:5} {prop:15} {dec}')
