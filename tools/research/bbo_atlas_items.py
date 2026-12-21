"""BBO Atlas item catalogue (2026-12-20 export) checked against Reborn's item data.

The Atlas is a later-version (Bounty Bay Online) catalogue: 10,945 item records joined on item_key (case-insensitive),
629 of them observed from the live BBO server with their properties (Photo, Model, Level, Weight, ShowPrice, stats).
It is untrusted data: this script only reads its items.json as JSON, and nothing from it is run or copied into the repo
except the derived numbers below.

Reads (read-only):
  --atlas   the Atlas export's items.json
  --client  the 0.70 install (voyage folder): every icon taken must exist there, byte-identical to BBO's when --bbo is given
  --bbo     optional, the BBO install (voyage folder) for the icon byte check
  --repo    this repository (data/game/items.json, itemprops.json, pets.json, generated items.json / strings.json)
Writes:
  data/game/research-070/bbo/bbo_atlas_items_070.csv  every compared value of a server-observed article we have:
      key, name, property, ours, bbo, decision (apply / match / conflict / skip), confidence, reason.
      Generator.BboAtlas070 applies the "apply" rows; docs/research/bbo-atlas-items.md explains them.

Rules (0.70 and earlier sources win; BBO only fills a real gap, and only where it cannot add power or money):
  * Photo: the BBO server's Photo replaces an icon of ours that is an estimate (family/tier mapping, "photo of", a
    placeholder) on a generated article, when the icon file exists in 0.70 (and is byte-identical in BBO). Hand-made
    icons (data/game/items.json, pets.json) and audited ones (client stuff.ini, shop / model audits) are reported only.
  * Gathering and craft tools: BBO's tool ladder (level 1 / 4 / 7, skill 1 / 31 / 61, weight) equals the 2007 Hoe
    tooltip of the planting video on every value, so it fills the tiers whose level, skill requirement or weight is still
    the hand-made default (level 1, weight 1, no requirement). Durability is reported, not applied.
  * Telescopes: DFG / DFGMax 30 (our first telescope's value) where ours has none.
  * Never applied: prices (BBO's scale is many times 0.70's), stats (AddAT, AddDF, HP, ...: BBO raised them), zeros
    (BBO leaves quest articles at level / weight / price 0), and anything hand-made or sourced: those are conflicts.
Run: python -I tools/research/bbo_atlas_items.py --atlas <export>/items.json --client <0.70 voyage> [--bbo <BBO voyage>] --repo .
"""
import argparse, csv, hashlib, json, os, re

ap = argparse.ArgumentParser()
ap.add_argument('--atlas', required=True)
ap.add_argument('--client', required=True)
ap.add_argument('--bbo')
ap.add_argument('--repo', default='.')
a = ap.parse_args()
R = a.repo
OUT = os.path.join(R, 'data/game/research-070/bbo/bbo_atlas_items_070.csv')

def jload(*p): return json.load(open(os.path.join(R, *p), encoding='utf-8'))
gen = jload('data/game/generated/items.json')
hand_props = jload('data/game/itemprops.json')
hand_goods = jload('data/game/items.json')['Goods']
pets = {p['Key']: p for p in jload('data/game/pets.json')['Items']}
names = jload('data/game/generated/strings.json')['Strings']
sources = gen.get('Sources', {})
props = {k: dict(v) for k, v in gen['ItemProps'].items()}
for k, v in hand_props.items(): props[k] = dict(v)
for k, v in gen.get('ItemPropsResearch', {}).items():
    if k in props: props[k].update(v)
goods = {k: dict(v) for k, v in gen['Goods'].items()}
goods.update({k: dict(v) for k, v in hand_goods.items()})
for k, p in pets.items(): goods.setdefault(k, {'Photo': p.get('Photo'), 'Price': p.get('Price')})
ours_keys = {k.lower(): k for k in set(props) | set(goods)}

atlas = json.load(open(a.atlas, encoding='utf-8'))
baseline = {}
if os.path.exists(OUT):
    for r in csv.DictReader(open(OUT, encoding='utf-8')): baseline[(r['key'], r['property'])] = r

def icon_hash(root, icon):
    for sub in ('resource/TEXTURES/prop', 'RESOURCE/TEXTURES/prop'):
        p = os.path.join(root, sub, f'{icon}.tga.tx')
        if os.path.exists(p): return hashlib.sha256(open(p, 'rb').read()).hexdigest()
    return None

EST = re.compile(r'\[estimate|estimate\]|\[low\]|placeholder|guess|family/tier|by type|photo of |by family', re.I)
PLACEHOLDER_ICONS = {140802, 140817, 140101, 190101}
TOOL_SKILLS = {'SKILL_MINING', 'SKILL_LUMBER', 'SKILL_PLANTING', 'SKILL_FOUNDRY', 'SKILL_ALCHEMY', 'SKILL_SHIPBUILDING'}
STATS = ['AddAT', 'AddDF', 'AddMaxHP', 'AddMaxSP', 'AddHitRatio', 'AddDodgeRatio', 'AddMaxLoad']

def segments(key, word):
    return [s for s in sources.get(key, '').split(' | ') if re.search(word, s, re.I)]

def num(v):
    try: return float(v)
    except (TypeError, ValueError): return None

def same(o, b):
    return (num(o) or 0) == (num(b) or 0)

def fmt(v):
    if v is None: return ''
    f = num(v)
    if f is None: return str(v)
    return str(int(f)) if f == int(f) else f'{f:.2f}'

rows = []
def row(key, prop, ours, bbo, decision, conf, reason):
    old = baseline.get((key, prop))
    if old and old['decision'] == 'apply' and fmt(bbo) == old['bbo']:
        rows.append(old); return   # applied before: keep the value it replaced
    rows.append(dict(key=key, name=names.get(key, ''), property=prop, ours=fmt(ours), bbo=fmt(bbo), decision=decision,
                     confidence=conf, reason=reason))

for x in atlas:
    key = ours_keys.get(str(x.get('item_key', '')).lower())
    if not key or not x.get('server_observed') or not isinstance(x.get('stats'), dict): continue
    st = x['stats']; p = props.get(key, {}); g = goods.get(key, {})
    hand = key in hand_goods or key in pets
    # ---- icon
    icon = x.get('icon_number')
    if icon:
        cur = g.get('Photo')
        if same(cur, icon): row(key, 'Photo', cur, icon, 'match', '', 'BBO server Photo equals ours')
        else:
            h70 = icon_hash(a.client, icon)
            hb = icon_hash(a.bbo, icon) if a.bbo else h70
            seg = segments(key, r'photo')
            est = any(EST.search(s) for s in seg) or (not seg and int(cur or 0) in PLACEHOLDER_ICONS)
            audited = any(re.search(r'audit|stuff\.ini|BBO 1\.9 client|wearable appearance', s) and not EST.search(s) for s in seg)
            if not h70: row(key, 'Photo', cur, icon, 'skip', '', 'icon not in the 0.70 install')
            elif h70 != hb: row(key, 'Photo', cur, icon, 'skip', '', 'icon differs between 0.70 and BBO')
            elif hand: row(key, 'Photo', cur, icon, 'conflict', '', 'hand-made icon (data/game/items.json or pets.json) kept')
            elif audited or not est: row(key, 'Photo', cur, icon, 'conflict', '', 'our icon is sourced: ' + '; '.join(seg)[:160])
            else: row(key, 'Photo', cur, icon, 'apply', 'medium', 'our icon was an estimate (' + ('; '.join(seg)[:120] or 'placeholder ' + str(cur)) + '); BBO server Photo, icon byte-identical in 0.70')
    # ---- models (worn articles): reported; fixes go through tools/analysis/item_model_audit.py
    wear = p.get('WearProp')
    if wear in ('RightHand', 'LeftHand', 'BodyType', 'Hat') and x.get('model_number'):
        field = 'WearModelF' if re.search(r'\bFemale\b', names.get(key, ''), re.I) else 'WearModel'
        m = x['model_number']
        row(key, field, p.get(field), m, 'match' if same(p.get(field), m) else 'conflict', '',
            'BBO server Model equals ours' if same(p.get(field), m) else 'worn model: decided in item_model_audit.py (see docs/research/bbo-atlas-items.md)')
    # ---- tools
    tool = p.get('GoodsType') == 'Tool' and (p.get('GatherSkill') in TOOL_SKILLS or p.get('CraftSkill') in TOOL_SKILLS)
    lvl = st.get('Level')
    if lvl is not None:
        cur = p.get('Level')
        seg = segments(key, r'(^|\s)Level \d+:')   # a research pass set the level
        if same(cur, lvl): row(key, 'Level', cur, lvl, 'match', '', 'equal')
        elif not lvl: row(key, 'Level', cur, lvl, 'skip', '', 'BBO level 0 (no requirement shown)')
        elif tool and int(num(cur) or 1) == 1 and not seg:
            row(key, 'Level', cur, lvl, 'apply', 'medium', 'tool tier level, hand-made default 1; BBO tool ladder 1/4/7 equals the 2007 Hoe tooltip (level 4)')
        else: row(key, 'Level', cur, lvl, 'conflict', '', 'ours kept' + (': ' + '; '.join(seg)[:140] if seg else ''))
    need, needl = st.get('NeedSkill'), st.get('NeedSkillLevel')
    if needl is not None:
        cur = p.get('NeedSkillLevel')
        if same(cur, needl): row(key, 'NeedSkillLevel', cur, needl, 'match', '', 'equal')
        elif tool and cur is None and needl <= 1:
            row(key, 'NeedSkillLevel', cur, needl, 'skip', '', 'first-tier tool: a level-1 requirement would ask for a learned skill before the first gathering; ours has none (gameplay unchanged)')
        elif tool and cur is None and need in TOOL_SKILLS and need == (p.get('GatherSkill') or p.get('CraftSkill')) and needl:
            row(key, 'NeedSkill', p.get('NeedSkill'), need, 'apply', 'medium', 'tool tier skill requirement missing; BBO ladder 1/31/61 equals the 2007 Hoe tooltip (Planting 31) and our hammers and vessels')
            row(key, 'NeedSkillLevel', cur, needl, 'apply', 'medium', 'tool tier skill requirement missing; BBO ladder 1/31/61 equals the 2007 Hoe tooltip (Planting 31) and our hammers and vessels')
        elif not needl: row(key, 'NeedSkillLevel', cur, needl, 'skip', '', 'BBO requirement 0')
        else: row(key, 'NeedSkillLevel', cur, needl, 'conflict', '', 'ours kept (drawings and recipes take their requirement from the recipe tables)' if cur is None else 'ours kept')
    w = st.get('Weight')
    if w is not None:
        cur = p.get('Weight')
        if same(round(num(cur) or 0, 2), round(w, 2)): row(key, 'Weight', cur, w, 'match', '', 'equal')
        elif not w: row(key, 'Weight', cur, w, 'skip', '', 'BBO weight 0 (quest article); our engine needs a weight above 0')
        elif tool and same(cur, 1) and not segments(key, r'weight'):
            row(key, 'Weight', cur, round(w, 2), 'apply', 'medium', 'tool weight was the placeholder 1; BBO tool weights (hoes 5.00) equal the 2007 Hoe tooltip')
        else: row(key, 'Weight', cur, round(w, 2), 'conflict', '', 'ours kept')
    d = st.get('DFGMax')
    if d is not None:
        cur = p.get('DFGMax')
        if same(cur, d): row(key, 'DFGMax', cur, d, 'match', '', 'equal')
        elif cur is None and p.get('GoodsType') == 'Telescope' and d == 30 and props.get('IDName00004798', {}).get('DFGMax') == 30:
            row(key, 'DFGMax', cur, d, 'apply', 'medium', 'telescope without durability; BBO 30 for every telescope, as our first telescope (IDName00004798)')
        elif cur is None: row(key, 'DFGMax', cur, d, 'conflict', '', 'none in ours; BBO durability on an article without one is not taken')
        else: row(key, 'DFGMax', cur, d, 'conflict', '', 'ours kept')
    price = x.get('show_price')
    if price is not None:
        cur = g.get('Price')
        if same(cur, price): row(key, 'Price', cur, price, 'match', '', 'equal')
        elif not price: row(key, 'Price', cur, price, 'skip', '', 'BBO price 0 (not sold)')
        else: row(key, 'Price', cur, price, 'conflict', '', 'prices are never taken from BBO (its scale is many times 0.70\'s)')
    for s in STATS:
        v = st.get(s)
        if v is None: continue
        cur = p.get(s)
        if same(cur, v): continue
        row(key, s, cur, v, 'conflict', '', 'stats are never taken from BBO (raised against 0.70)')

rows.sort(key=lambda r: (r['key'], r['property']))
with open(OUT, 'w', newline='', encoding='utf-8') as f:
    wr = csv.DictWriter(f, fieldnames=['key', 'name', 'property', 'ours', 'bbo', 'decision', 'confidence', 'reason'])
    wr.writeheader(); wr.writerows(rows)
import collections
print(sorted(collections.Counter((r['property'], r['decision']) for r in rows).items()))
