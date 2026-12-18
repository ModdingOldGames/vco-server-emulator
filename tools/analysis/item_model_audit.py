"""Item-to-model and item-to-icon audit of every worn article (weapons, tools, hats, clothes): generator input.

    python tools/analysis/item_model_audit.py [--bbo-wiki <BBO-Wiki folder>] [--client <0.70 voyage>] [--apply-hand]

writes data/game/research-070/items/item_model_audit_070.csv (one row per worn article: current and audited icon, male and
female model and colour, the rule that decided it, confidence, evidence, verdict). ContentGen applies it after the
wearable-appearance pass (Generator.ItemModelAudit070.cs); --apply-hand writes the audited icon of hand-made articles into
data/game/items.json. Method and decisions: docs/research/item-model-audit.md.

Neither the 0.70 nor the BBO client holds an item-to-model table (the server sends WearModel), so the audit rests on two
kinds of client data, both checked against our own renders of every 0.70 mesh next to the 0.70 icon set:
  series   the original artists drew each icon from its model and numbered both in the same order, so whole icon runs map
           onto whole model runs (quest weapons, named weapons, shop hats x CapColor, gathering tools, quest outfit lines,
           captain's garments); every run was checked picture by picture on contact sheets;
  family   the twenty one-hand melee shop families of 0.70 and its twenty sword/falchion meshes, its ten axe families and ten
           axe meshes, its ten gun families and ten gun meshes pair one to one; the pairing follows the 0.70 ini name
           labels where a label is unique (;[骑士短剑]) and the family's BBO-evidenced icon where it is not.
Quality variants (High-level, Light, Broad, Accurate, Rapid-fire, Refined) wear their family's model and icon.
"""
import argparse, collections, csv, json, os, re, sqlite3, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
ITEMS = os.path.join(ROOT, 'data', 'game', 'research-070', 'items')
OUT = os.path.join(ITEMS, 'item_model_audit_070.csv')
HOVER = os.path.join(ITEMS, 'bbo_hover_icons_070.csv')   # BBO-Wiki hover screenshots: the icon BBO shows for the article
VARIANT_CN = ('高级', '轻巧', '宽刃', '精准', '速射', '真', '破旧')
PROPS = ('RightHand', 'LeftHand', 'BodyType', 'Hat')

# ---------------------------------------------------------------- families: Chinese base name -> (model, icon, confidence, evidence)
FAMILIES = {
    # swords (SKILL_SWORD): 10 shop families <-> 4000039..4000049, 4000208, 4001430
    '短剑': (4000039, 210001, 'high', '0.70 ini label [短剑]; icon 210001 (BBO shop x8) draws 4000039 (short broad straight blade, cross guard); 4000041, the other ini labelled [短剑], is a curved scimitar the icon does not show'),
    '骑士短剑': (4000043, 210005, 'high', '0.70 ini label [骑士短剑] (unique); icon 210005 (BBO shop x4) draws it'),
    '西洋剑': (4000208, 210028, 'high', '0.70 ini label [高级西洋剑] (unique); icon 210028 (thin swept-hilt rapier) draws it'),
    '长剑': (4000044, 210006, 'medium', 'icon 210006 (BBO shop x2) draws 4000044 (D-ring hand guard)'),
    '佩剑': (4000040, 210002, 'medium', 'icon 210002 (BBO shop x1) draws 4000040 (swept-hilt rapier, green grip)'),
    '斩铁剑': (4000047, 210009, 'high', 'icon 210009 (IGG wiki, BBO shop x2) draws 4000047 (red grip, straight cross guard)'),
    '软灵剑': (4000042, 210004, 'medium', 'icon 210004 (BBO shop x2) draws 4000042 (plain cross-guard sword)'),
    '巨剑': (4001430, 210018, 'low', 'the one wide two-hand sword mesh left (4001430) after the other nine sword families; icon 210018 per BBO shop x2'),
    '蛇型剑': (4000046, 210008, 'medium', '"snake-shaped sword" = the wavy kris blade 4000046; icon 210008 (BBO shop x3) draws its curled cross guard'),
    '圣骑士剑': (4000049, 210011, 'medium', 'icon 210011 (BBO shop x1) draws 4000049 (ornate swept cross guard)'),
    # falchions (SKILL_FALCHION)
    '步兵刀': (4000048, 210010, 'high', '0.70 ini label [步兵刀] (unique); icon 210010 (BBO shop x8) draws its gold knuckle bow'),
    '反曲刀': (4001320, 210012, 'high', '0.70 ini label [反曲刀] (unique); icon 210012 draws its gold grip'),
    '水手弯刀': (4000045, 210007, 'high', '0.70 ini label [水手弯刀] (unique); icon 210007 (BBO shop x2) draws it'),
    '军刀': (4000209, 210029, 'high', '0.70 ini label [军刀] (unique); icon 210029 (BBO shop x1) draws 4000209 (long thin curved sabre, red grip, knuckle bow)'),
    '刺刀': (4000819, 210013, 'low', 'the one long thrusting blade mesh left (4000819) after the other nine falchion families; icon 210013 is what BBO shows for Bayonet (hover screenshot)'),
    '砍刀': (4001580, 210003, 'medium', 'icon 210003 (BBO shop x1) draws 4001580 (broad chopping dao, black grip with gold rings)'),
    '武士刀': (4001400, 210014, 'high', 'icon 210014 (BBO shop x2) draws 4001400 (katana)'),
    '大马士革刀': (4000041, 210015, 'medium', 'the curved scimitar 4000041 (red grip, cross guard; its ini repeats the copied label [短剑]) is the one falchion mesh left; icon 210015 (BBO shop x2) draws its red grip and cross guard'),
    '龙牙刀': (4001321, 210016, 'high', 'icon 210016 (BBO shop x2) draws 4001321 (jagged white curve)'),
    '隐月弯刀': (4001322, 210017, 'high', 'icon 210017 (BBO shop x2) draws 4001322 (crescent blade, gold grip)'),
    # axes: 10 shop families <-> 4001220..4001310 (unchanged models), icons 210150..210159 (BBO shop for each family)
    '板斧': (4001220, 210150, 'high', '0.70 ini label [板斧]; icon 210150 (BBO shop x8)'),
    '手斧': (4001230, 210151, 'high', '0.70 ini label [手斧]; icon 210151 (BBO shop x2)'),
    '大斧': (4001240, 210152, 'high', '0.70 ini label [大斧]; icon 210152 (BBO shop x2)'),
    '战斧': (4001250, 210153, 'high', '0.70 ini label [战斧]; icon 210153 (BBO shop x9)'),
    '双面斧': (4001260, 210154, 'medium', 'axe series 4001220..4001310 in icon order 210150..210159'),
    '巨斧': (4001270, 210155, 'medium', 'axe series; icon 210155 (BBO shop x1)'),
    '锥头斧': (4001280, 210156, 'medium', 'axe series; icon 210156 (BBO shop x1)'),
    '钩刺斧': (4001290, 210157, 'medium', 'axe series; icon 210157 (BBO shop x2)'),
    '斗士斧': (4001300, 210158, 'high', 'icon 210158 (BBO shop x2) draws 4001300 (plain double bit)'),
    '霸王斧': (4001310, 210159, 'high', 'icon 210159 (BBO shop x2) draws 4001310 (ornate gold head)'),
    # guns: 10 shop families <-> 4000160, 4000161, 4000191, 4001330..4001390
    '短火枪': (4000160, 210101, 'high', '0.70 ini label [短火枪]; icon 210101 (BBO shop x8)'),
    '燧石枪': (4001330, 210104, 'high', '0.70 ini label [燧石枪] (unique); icon 210104 (BBO shop)'),
    '突火枪': (4001340, 210105, 'high', '0.70 ini label [突火枪]; icon 210105 (BBO shop x2) draws its round butt'),
    '长筒枪': (4000161, 210102, 'high', '0.70 ini label [长火枪]; icon 210102 (BBO shop x2)'),
    '后膛弹枪': (4001350, 210106, 'medium', 'icon 210106 (BBO shop x9) draws the long gun 4001350'),
    '滑膛枪': (4000191, 210103, 'medium', 'icon 210103 (IGG wiki: Musket) draws the all-wood long gun 4000191 (unused before)'),
    '火绳枪': (4001360, 210107, 'medium', 'icon 210107 (BBO shop x2) draws the ornate pistol 4001360'),
    '火石枪': (4001370, 210108, 'medium', 'the one gun family without a picture of its own and the one gun icon (210108) and pistol mesh (4001370) left; they draw each other'),
    '转轮火枪': (4001380, 210109, 'high', 'icon 210109 (BBO shop x2) draws the white-grip revolver 4001380'),
    '雷管火枪': (4001390, 210110, 'high', 'icon 210110 (BBO shop x1) draws the black-grip pepperbox 4001390'),
}

# ---------------------------------------------------------------- icon series -> model (and colour)
def series():
    t = {}
    def add(icon, slot, m, f, c, conf, ev): t[icon] = dict(slot=slot, m=m, f=f, c=c, conf=conf, ev=ev)
    for i in range(12):
        add(191403 + i, 'hand', 4002407 + i, 4002407 + i, 0, 'high', 'named weapons: icons 191403..191414 draw models 4002407..4002418 in order')
    for i in range(4):
        add(191461 + i, 'hand', 4002538 + i, 4002538 + i, 0, 'medium', 'named weapons: icons 191461..191464 draw the bone set 4002538..4002541')
    for n in range(21):
        add(140510 + 10 * n, 'hand', 4001010 + 10 * n, 4001010 + 10 * n, 0, 'high', 'gathering tools: icons 140510..140710 (step 10) draw models 4001010..4001210 (step 10)')
    add(210023, 'hand', 4000050, 4000050, 0, 'low', 'hoe icon 210023 (BBO shop x51): the one long-handled hoe mesh 4000050; 4001190..4001210 are the hammers of icons 140690..140710')
    legacy = [4000192, 4000193, 4000194, 4000195, 4000196, 4000197, 4000206, 4000207]
    for j, m in enumerate(legacy):
        for c in range(3):
            add(210201 + 3 * j + c, 'Hat', m, m, c, 'high', 'hat icons 210201..210224 draw the eight hat meshes 4000192..4000207 in CapColor 0, 1, 2')
    for c in range(3):
        for k in range(28):
            add(190306 + 28 * c + k, 'Hat', 4000877 + k, 4000877 + k, c, 'high', 'hat icons 190306..190389 draw hat meshes 4000877..4000904 in CapColor 0 (190306..), 1 (190334..), 2 (190362..)')
        for k in range(24):
            add(190451 + 24 * c + k, 'Hat', 4000905 + k, 4000905 + k, c, 'high', 'hat icons 190451..190522 draw hat meshes 4000905..4000928 in CapColor 0 (190451..), 1 (190475..), 2 (190499..)')
    for k in range(10):
        add(190431 + k, 'BodyType', 3402069 + 2 * k, 3402070 + 2 * k, 0, 'high', "captain's garment icons 190431..190440 draw the long-coat pairs 3402069/70..3402087/88")
    return t

# ZZB005 quest weapon lines (first key, icon/model row): rows of 10 tiers each, icons 191777.. and models 4003012..
WEAPON_LINES = [(5001, 0), (5043, 1), (5085, 2), (5127, 3), (5169, 6), (5211, 7), (5253, 4), (5295, 5)]
# ZZB001 quest outfit lines: first key, (body icon base, male body base, female body base), (male hat icon base, female hat icon base)
OUTFIT_LINES = [
    (1001, (191858, 3403189, 3403196), (191865, 191879), "ship captain's uniforms"),
    (1169, (191914, 3403217, 3403224), (191921, 191935), 'plate armour'),
    (1337, (191970, 3403245, 3403252), (191977, None), 'gem gowns and armour'),
    (1505, (191942, 3403231, 3403238), (191949, 191963), 'hide armour'),
    (1673, None, (None, None), "captain's garments"),
]
GARMENT_LOOKS = {2: 190434, 3: 190436, 4: 190437}   # captain's garment line: look -> icon (BBO hover: Pursuing, Patrolling, Iron-blooded)

def grade_tier(o):
    if 0 <= o <= 13: return o + 1
    if 14 <= o <= 27: return o - 13
    if 33 <= o <= 41: return o - 27
    return None

def base_cn(name):
    for p in VARIANT_CN:
        if name.startswith(p) and len(name) > len(p) + 1: return name[len(p):]
    return name

def load(client, wiki):
    hand = json.load(open(os.path.join(ROOT, 'data/game/itemprops.json'), encoding='utf-8'))
    handg = json.load(open(os.path.join(ROOT, 'data/game/items.json'), encoding='utf-8'))['Goods']
    gen = json.load(open(os.path.join(ROOT, 'data/game/generated/items.json'), encoding='utf-8'))
    props = {k: dict(v) for k, v in hand.items()}
    for k, v in gen['ItemProps'].items(): props.setdefault(k, dict(v))
    for k, v in gen.get('ItemPropsResearch', {}).items():
        if k in props: props[k].update(v)
    goods = dict(gen['Goods']); goods.update(handg)
    cn = {}
    if client:
        t = open(os.path.join(client, 'resource/ini/window/MAPPED/mapped.ini'), 'rb').read().decode('gbk', 'replace')
        cn = {m.group(1): m.group(2).strip() for m in re.finditer(r'\[([^\]\r\n]+)\]\s*\r?\nname=([^\r\n]*)', t)}
    names = {}
    if wiki:
        db = sqlite3.connect('file:' + os.path.join(wiki, 'data', 'wiki.sqlite') + '?mode=ro', uri=True)
        names = {k: n for k, n in db.execute("select key,name from names where edition='VCO070'")}
    return props, goods, set(handg), cn, names

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--client'); ap.add_argument('--bbo-wiki'); ap.add_argument('--apply-hand', action='store_true')
    a = ap.parse_args()
    props, goods, handg, cn, names = load(a.client, a.bbo_wiki)
    baseline = {r['item_key']: r for r in csv.DictReader(open(OUT, encoding='utf-8'))} if os.path.exists(OUT) else {}
    if not cn and baseline: cn = {k: r['name_cn'] for k, r in baseline.items()}
    if not names and baseline: names = {k: r['name'] for k, r in baseline.items()}
    table = series()
    hover = {r['item_key']: r for r in csv.DictReader(open(HOVER, encoding='utf-8'))} if os.path.exists(HOVER) else {}
    rows = []
    for k in sorted(k for k, v in props.items() if v.get('WearProp') in PROPS and v.get('WearModel')):
        p = props[k]; wp = p['WearProp']
        cp = goods.get(k, {}).get('Photo', '')
        cm, cf, cc = int(p['WearModel']), int(p.get('WearModelF') or p['WearModel']), int(p.get('WearColor') or 0)
        if k in baseline:   # the served state before this table was first applied
            b = baseline[k]; cp = int(b['cur_photo']) if b['cur_photo'] else cp
            cm, cf, cc = int(b['cur_model_m']), int(b['cur_model_f']), int(b['cur_color'])
        r = dict(item_key=k, name=names.get(k, ''), name_cn=cn.get(k, ''), wear_prop=wp, category='', cur_photo=cp, photo=cp,
                 cur_model_m=cm, cur_model_f=cf, cur_color=cc, model_m=cm, model_f=cf, color=cc, rule='', confidence='', evidence='')
        n = int(m.group(1)) if (m := re.fullmatch(r'ZZB00(\d{4})', k)) else 0
        fam = FAMILIES.get(base_cn(r['name_cn'])) if wp in ('RightHand', 'LeftHand') else None
        if wp == 'RightHand' and 5001 <= n < 5337:
            first, row = max(l for l in WEAPON_LINES if l[0] <= n)
            t = grade_tier(n - first)
            if t and t <= 10:
                r.update(photo=191777 + 10 * row + t - 1, model_m=4003012 + 10 * row + t - 1, model_f=4003012 + 10 * row + t - 1, color=0,
                         rule='quest-weapon-line', confidence='high',
                         evidence=f'ZZB005 line {first} tier {t}: icon row 1917/1918xx and the 0.70 "new weapon" row object/xinwuqi/{4003012 + 10 * row}.. are the same ten weapons in the same order (BBO shop and hover icons agree for every tier seen)')
        elif 1001 <= n < 1841 and wp in ('BodyType', 'Hat'):
            first, body, hats, label = max((l for l in OUTFIT_LINES if l[0] <= n), key=lambda l: l[0])
            block, t = (n - first) // 42, grade_tier((n - first) % 42)
            if t:
                look = (t + 1) // 2
                female = block >= 2
                if wp == 'BodyType' and body:
                    ib, mb, fb = body
                    r.update(photo=ib + look - 1, model_m=mb + look - 1, model_f=fb + look - 1, color=0, rule='quest-outfit-line', confidence='high',
                             evidence=f'ZZB001 line {first} ({label}) tier {t} = look {look} of 7: icons {ib}.. and the 0.70 bodies {mb}..{mb + 6} (male) / {fb}..{fb + 6} (female) are the same seven outfits in order')
                elif wp == 'BodyType' and look in GARMENT_LOOKS:
                    ic = GARMENT_LOOKS[look]; e = table[ic]
                    r.update(photo=ic, model_m=e['m'], model_f=e['f'], color=0, rule='quest-outfit-line', confidence='medium',
                             evidence=f"ZZB001 line {first} ({label}) look {look}: BBO hover icon {ic}; " + e['ev'])
                elif wp == 'Hat' and (hb := hats[1 if female else 0]):
                    r.update(photo=hb + look - 1, rule='quest-hat-line', confidence='high',
                             evidence=f'ZZB001 line {first} ({label}) tier {t} = look {look}: hat icons {hb}..{hb + 6} (BBO hover agrees on every tier seen); no 0.70 hat mesh draws these, the model stays')
        elif fam:
            fm, fi, conf, ev = fam
            r.update(model_m=fm, model_f=fm, color=0, rule='shop-family', confidence=conf, evidence=f'family {base_cn(r["name_cn"])}: ' + ev)
            if fi and not (isinstance(cp, int) and 191400 <= cp < 191470): r['photo'] = fi
        if not r['rule'] and isinstance(r['photo'], int) and r['photo'] in table:
            e = table[r['photo']]
            if (e['slot'] == 'hand') == (wp in ('RightHand', 'LeftHand')) and (e['slot'] == 'hand' or e['slot'] == wp):
                r.update(model_m=e['m'], model_f=e['f'], color=e['c'], rule='icon-series', confidence=e['conf'], evidence=f"icon {r['photo']}: " + e['ev'])
        if not r['rule'] and wp in ('RightHand', 'LeftHand') and isinstance(r['photo'], int):
            # command and dragon weapons wear a shop icon: the model the icon draws
            for fm, fi, conf, ev in FAMILIES.values():
                if fi == r['photo']:
                    r.update(model_m=fm, model_f=fm, color=0, rule='icon-family', confidence='low' if conf == 'low' else 'medium',
                             evidence=f'no picture of its own; it wears shop icon {fi}, so it wears the model that icon draws ({fm})')
                    break
        # BBO evidence: the icon BBO itself shows for this article (hover screenshots, tint-robust match, majority of the
        # screenshots); structural quest lines and the shop families (BBO shop slots) keep theirs
        h = hover.get(k)
        if h and r['rule'] not in ('quest-weapon-line', 'quest-outfit-line', 'quest-hat-line') and not (fam and fam[1]) and \
                (h['votes'] == h['of'] or (int(h['votes']) >= 2 and 2 * int(h['votes']) >= int(h['of']))):
            ic = int(h['icon']); e = table.get(ic)
            ev = f"BBO shows icon {ic} for {h['title']} ({h['votes']} of {h['of']} hover screenshots)"
            if str(ic) != str(r['photo']) or not r['rule']:
                r.update(photo=ic, rule=(r['rule'] + '+' if r['rule'] else '') + 'bbo-hover', confidence=r['confidence'] or 'medium',
                         evidence=(r['evidence'] + '; ' if r['evidence'] else '') + ev)
                if e and (e['slot'] == wp or (e['slot'] == 'hand' and wp in ('RightHand', 'LeftHand'))):
                    r.update(model_m=e['m'], model_f=e['f'], color=e['c'], evidence=r['evidence'] + "; icon " + str(ic) + ": " + e['ev'])
            if wp == 'BodyType' and h['body_m'] and r['rule'] in ('bbo-hover', 'icon-series+bbo-hover'):
                r.update(model_m=int(h['body_m']), model_f=int(h['body_f']), color=int(h['body_color']), confidence='medium',
                         evidence=r['evidence'] + f"; render match: the male and female icons both draw body pair {h['body_m']}/{h['body_f']} TexColor {h['body_color']} (joint score {h['body_score']}, margin {h['body_margin']} over the next pair)")
            elif wp == 'BodyType':
                r['model_note'] = 'icon from BBO; no 0.70 body render matches it with confidence, model kept'
        rows.append(r)
    for r in rows:
        mesh = (r['model_m'], r['model_f']) != (r['cur_model_m'], r['cur_model_f'])
        col = r['color'] != r['cur_color']
        pic = str(r['photo']) != str(r['cur_photo'])
        r['category'] = {'RightHand': 'weapon', 'LeftHand': 'tool', 'BodyType': 'clothes', 'Hat': 'hat'}[r['wear_prop']]
        if not r['rule'] or r.get('model_note'): v = 'unresolved' if not pic else 'wrong icon (model unresolved)'
        elif mesh and pic: v = 'wrong model+icon'
        elif mesh: v = 'wrong model'
        elif col and pic: v = 'wrong texture+icon'
        elif col: v = 'wrong texture variant'
        elif pic: v = 'wrong icon'
        else: v = 'correct'
        r['verdict'] = v
        r.setdefault('model_note', '')
    with open(OUT, 'w', newline='', encoding='utf-8') as s:
        w = csv.DictWriter(s, fieldnames=list(rows[0].keys())); w.writeheader(); w.writerows(rows)
    print(collections.Counter((r['category'], r['verdict']) for r in rows))
    if a.apply_hand:
        path = os.path.join(ROOT, 'data/game/items.json')
        text = open(path, encoding='utf-8').read(); n = 0
        for r in rows:
            if r['item_key'] in handg and str(r['photo']) != str(r['cur_photo']):
                pat = re.compile(r'("' + re.escape(r['item_key']) + r'"\s*:\s*\{\s*"Photo"\s*:\s*)\d+\b')
                text, c = pat.subn(lambda m: m.group(1) + str(r['photo']), text, count=1); n += c
        open(path, 'w', encoding='utf-8', newline='').write(text)
        print('hand-made icons rewritten:', n)

if __name__ == '__main__':
    main()
