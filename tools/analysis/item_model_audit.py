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
An independent BBO preview pass checks the rules against direct numeric properties for shared assets.
"""
import argparse, collections, csv, json, os, re, sqlite3, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
ITEMS = os.path.join(ROOT, 'data', 'game', 'research-070', 'items')
OUT = os.path.join(ITEMS, 'item_model_audit_070.csv')
HOVER = os.path.join(ITEMS, 'bbo_hover_icons_070.csv')   # BBO-Wiki hover screenshots: the icon BBO shows for the article
OBSERVATIONS = os.path.join(ITEMS, 'bbo_model_observations_070.csv')
ALMANAC = os.path.join(ITEMS, 'almanac_apparel_070.csv')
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
    '斩铁剑': (4000047, 210009, 'high', 'the BBO server sends Model 4000047 with icon 210009 for the Espandon Sword and its High-Level kind (kind 5, sword); before 2026-12-27 a hilt-crop render had chosen 4000041'),
    '软灵剑': (4000042, 210004, 'medium', 'icon 210004 (BBO shop x2) draws 4000042 (plain cross-guard sword)'),
    '巨剑': (4000819, 210018, 'low', 'inferred: the BBO server gives 4001430 to the Bayonet, so the one blade mesh left is 4000819 (long broad blade, 1.39 m); icon 210018 per BBO shop x2'),
    '蛇型剑': (4000046, 210008, 'medium', '"snake-shaped sword" = the wavy kris blade 4000046; icon 210008 (BBO shop x3) draws its curled cross guard'),
    '圣骑士剑': (4000049, 210011, 'medium', 'icon 210011 (BBO shop x1) draws 4000049 (ornate swept cross guard)'),
    # falchions (SKILL_FALCHION)
    '步兵刀': (4000048, 210010, 'high', '0.70 ini label [步兵刀] (unique); icon 210010 (BBO shop x8) draws its gold knuckle bow'),
    '反曲刀': (4001320, 210012, 'high', '0.70 ini label [反曲刀] (unique); icon 210012 draws its gold grip'),
    '水手弯刀': (4000045, 210007, 'high', '0.70 ini label [水手弯刀] (unique); icon 210007 (BBO shop x2) draws it'),
    '军刀': (4000209, 210029, 'high', '0.70 ini label [军刀] (unique); icon 210029 (BBO shop x1) draws 4000209 (long thin curved sabre, red grip, knuckle bow)'),
    '刺刀': (4001430, 210013, 'high', 'the BBO server sends Model 4001430 with icon 210013 for the Bayonet (kind 6, falchion)'),
    '砍刀': (4001580, 210003, 'medium', 'icon 210003 (BBO shop x1) draws 4001580 (broad chopping dao, black grip with gold rings)'),
    '武士刀': (4001400, 210014, 'high', 'icon 210014 (BBO shop x2) draws 4001400 (katana)'),
    '大马士革刀': (4000041, 210015, 'low', 'inferred: the BBO server gives 4000047 to the Espandon Sword, so the curved scimitar mesh 4000041 is left for the Damascus Scimitar; icon 210015 (BBO shop x2) stays, though its hilt also fits 4000047'),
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

# ---------------------------------------------------------------- named weapons decided one by one (coordinator, 2026-12-27)
# item key -> (icon, model, confidence, evidence). They win over the icon series: the series says which model an icon draws,
# not which weapon owns it, and it had put a gun and a sword into falchion hands. The BBO server sends the bone set with a
# kind: 191461/4002538 falchion, 191462/4002539 sword, 191463/4002540 gun, 191464/4002541 axe. To change a row, change it
# here, in item_model_audit_070.csv and (icon) in data/game/item-pictures.json "Articles". docs/research/item-model-audit.md.
NAMED = {
    'IDName00000435': (191405, 4002409, 'low', 'Dragon Edge, by its Chinese name a sabre with a ring pommel; the falchion 191405 has the ring'),
    'IDName00000430': (191461, 4002538, 'low', 'Mutiple-tempered Falchion: the bone falchion instead of the bone sword; Muramasa wears it too'),
    'IDName00000373': (191408, 4002412, 'low', 'Sword of Damocles: a sword instead of the falchion 191405'),
    'IDName00000388': (191462, 4002539, 'low', 'Gigantic Sword: the 2.06 m bone sword, a sword on the BBO server'),
    'IDName00000467': (191409, 4002413, 'low', "Pharaoh's Mace: the one blunt head among the named axes; the Hammer of Thunder wears it too"),
    'IDName_XZB000011': (191406, 4002410, 'low', 'Flame Dragon Sacred Sword: the red named sword; it wore the Bayonet'),
    'IDName_XZB000012': (191408, 4002412, 'low', 'Green Dragon Sacred Sword: the green named sword; it wore the Katana'),
    'IDName_XZB000013': (191407, 4002411, 'low', "Golden Dragon Sacred Sword: the named sword with the golden glow; it wore the Damascus Scimitar's icon"),
    'IDName_XZB000015': (210011, 4000049, 'low', 'Black Dragon Sacred Sword: the Paladin Sword; it wore the Sabre'),
}

# ---------------------------------------------------------------- guns: how the server holds them
# A worn gun is held by the stance of its family (ActGroup.ini set 6 shoulders a long gun, set 5 fires a pistol from the
# right hand); the generator gives every gun a LongGun item property from the gun_hold column, and the server reads that
# (ClientSession.WornLongGun), so a gun that moves to another model keeps its family's stance. Every gun row has to land
# in one of these families, else the script stops.
LONG_GUN_FAMILIES = {'长筒枪', '后膛弹枪', '滑膛枪'}   # 4000161 / 4001350 / 4000191: 1.21-1.34 m; the seven others are 0.30-0.78 m pistols
QUEST_GUN_ROWS = {6: 'pistol', 7: 'long gun'}      # ZZB005 rows: 6 (line 5169, "Gun" and "Spear" names) 4003072..81 are
                                                   # 0.30-0.52 m pistols (icons 191837..); 7 (line 5211, Hunter's Long Spear..)
                                                   # 4003082..91 are 1.19-1.50 m rifles (icons 191847..)
NAMED_GUN_ICONS = {191412: 'long gun', 191413: 'long gun', 191414: 'long gun'}   # named guns: the 1.38-1.41 m rifles 4002416..18
                                                   # (their inis carry the copied label [短火枪]; the icons draw long rifles)

def gun_holds(table):
    """Model -> 'long gun' / 'pistol' for every gun family, quest gun row and named gun."""
    h = {}
    for name, (m, _, _, _) in FAMILIES.items():
        if name.endswith('枪'): h[m] = 'long gun' if name in LONG_GUN_FAMILIES else 'pistol'
    for row, hold in QUEST_GUN_ROWS.items():
        for t in range(10): h[4003012 + 10 * row + t] = hold
    for icon, hold in NAMED_GUN_ICONS.items(): h[table[icon]['m']] = hold
    return h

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
    # the one swap in that run (BBO Atlas item catalogue 2026-12, docs/research/bbo-atlas-items.md): the BBO server sends
    # Model 4001030 for the Vessel and 4001020 for the High-level Vessel; our renders agree, 4001030 is the dark round
    # flask icon 140520 draws and 4001020 the light faceted bottle of icon 140530
    add(140520, 'hand', 4001030, 4001030, 0, 'high', 'vessel icons 140520 / 140530 draw 4001030 (dark round flask) / 4001020 (light faceted bottle), the one swap in the tool run; BBO server Model 4001030 for the Vessel, 4001020 for the High-level Vessel (BBO Atlas item catalogue)')
    add(140530, 'hand', 4001020, 4001020, 0, 'high', 'vessel icons 140520 / 140530 draw 4001030 (dark round flask) / 4001020 (light faceted bottle), the one swap in the tool run; BBO server Model 4001030 for the Vessel, 4001020 for the High-level Vessel (BBO Atlas item catalogue)')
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
        add(190441 + k, 'BodyType', 3402069 + 2 * k, 3402070 + 2 * k, 0, 'high', "female captain's coats 190441..190450")
    for k in range(2):
        add(191033+k, 'Hat', 4000937, 4000938, 0, 'medium', 'paired white-edged admiral tricorns')
    return t

def apparel(rows, hover, table):
    """Resolve cuts separately. The two shop icons often have different dyes or even different base pairs."""
    items = {r['item_key']: r for r in rows}

    def assign(key, photo, male, female, color, rule, reason, confidence='medium'):
        r = items[key]
        if r['wear_prop'] != ('Hat' if male >= 4000000 else 'BodyType'):
            raise ValueError(f'Wrong slot for {key}')
        r.update(photo=photo, model_m=male, model_f=female, color=color, model_note='',
                 rule=rule, evidence=reason, confidence=confidence)

    def regular(n): return f'IDName{n:08d}'
    def rank(n): return f'IDName_XZB{n:06d}'

    # Each colour repeats the gaps in the original sequence. In particular 3401030 does not exist.
    # 210353/354 are in reverse sex order, unlike the regular pairs.
    bodies = {}
    for c in range(3):
        for i in [13, 14, *range(17, 30), *range(31, 35)]:
            bodies[210308 + i + 40*c] = (3401000 + i, c)
        for i in range(5, 15):
            bodies[210338 + i + 40*c] = (3402000 + i, c)
        for i in range(17, 65):
            bodies[210417 + i + 50*c] = (3402000 + i, c)
        bodies[210313 + 40*c] = (3401006, c)
        bodies[210314 + 40*c] = (3401005, c)
    for icon, model in [(191065, 3403085), (191073, 3403093), (191075, 3403095), (210584, 3402067),
                        (190845, 3403029), (210327, 3403017)]:
        for sex in (0, 1):
            bodies[icon + sex] = (model + sex, 0)

    for i in range(24):
        bodies[190851+i] = (3403035+i, 0)

    def outfit(key, icon, basis=None, rule='outfit-reconstruction', confidence='low'):
        model, c = bodies[icon]
        sex = int(bool(re.search(r'\b(Female|Lady|Princess|Mulan|Wedding)\b', items[key]['name'], re.I)))
        if model % 2 != 1 - sex:
            raise ValueError(f'Wrong cut for {key}: {icon} -> {model}')
        if basis is None:
            h = hover[key]
            basis = f"BBO shop icon {icon} ({h['votes']}/{h['of']} hovers)"
            rule = 'shop-outfit'
            confidence = 'medium' if int(h['votes'])*2 >= int(h['of']) else 'low'
        elif rule == 'outfit-reconstruction':
            basis = 'Reconstruction from ' + basis
        # 3401030 is absent. The female Royal Knight shop card instead shows 3402048.
        assign(key, icon, model-sex, 3402048 if model == 3401029 else model-sex+1, c, rule,
               f'{basis.rstrip(".")}. 0.70 front-view match {icon} to {model}, TexColor {c}.', confidence)

    for key, h in hover.items():
        if key in items and key.startswith('IDName0000') and items[key]['wear_prop'] == 'BodyType':
            outfit(key, int(h['icon']))

    # Unobserved clothes. Keep the distinction between an observed shop icon and a related cut
    # chosen from the local wardrobe. 210600..623 are regional costumes, not a progression table.
    for n, icon in [(643, 191065), (649, 210327), (3754, 210584)]:
        for i in (0, 1):
            outfit(regular(n+i), icon+i, 'the named casual, formal and wedding cuts in the 0.70 wardrobe')
    outfit('IDName_ZB003292', 190845, 'the red 0.70 Christmas suit and its existing inventory icon')
    for sex in (0, 1):
        outfit(regular(3752+sex), 191075+sex, 'the 0.70 civilian coat and dress pair, without military insignia. No named Almanac picture')
    # These are visual fits for articles with no observed picture. The 0.70
    # meshes and their sprites are real. Their association with these keys is
    # provisional. Never give these choices priority over an observed cut.
    def fit(key, sex, model, icon, reason, dye=0):
        if key in hover:
            return
        if bool(re.search(r'\bFemale\b', items[key]['name'], re.I)) != bool(sex):
            raise ValueError(f'Check wardrobe cut for {key}')
        assign(key, icon, model, model + 1, dye, 'wardrobe-fit',
               f'Visual estimate. {reason}. 0.70 model {model + sex}, dye {dye}, icon {icon}. '
               'No direct item preview.', 'low')

    for first, model, photo, look in [
            (655, 3403119, 191099, 'Battle uniform with a red coat and cross belt'),
            (667, 3403111, 191091, 'Warrior uniform with dark segmented armour and a red collar'),
            (677, 3403109, 191089, 'Officer coat with gold epaulettes, sash and white breeches'),
            (685, 3403047, 190863, 'Exploration armour with brown leather, bracers and boots'),
            (693, 3403003, 210588, 'Mercenary uniform with shoulder guards, fur trim and a belt'),
            (739, 3403083, 191063, 'Officer suit with a formal tailcoat and pale waistcoat')]:
        for sex in (0, 1):
            fit(regular(first + sex), sex, model, photo + sex, look)
    for sex in (0, 1):
        fit(regular(705 + sex), sex, 3401023, 210371 + sex, 'Brown armoured coat for the upgraded leather armour', dye=1)

    # The Chinese names pair the four 高级 bodies with the 真 helmets, even
    # where the English client calls the Templar body a Paladin. The helmet
    # keys skip 565 between the male and female blocks.
    for tier, (first, body, icon, helmet, cap, look) in enumerate([
            (717, 3403087, 191067, 4000933, 191029, 'Knight, red breastplate and red crest'),
            (729, 3403167, 191360, 4002387, 191380, 'Templar, silver plate and winged helm'),
            (741, 3403097, 191077, 4000941, 191037, 'Lord, crimson plate with gold trim and winged helm'),
            (753, 3403133, 191282, 4002366, 191280, 'Ares, gold variant of the spiked armour and helm')]):
        for sex in (0, 1):
            # The silver plate has one sprite for both cuts, then 191361 is green.
            fit(regular(first + sex), sex, body, icon if icon == 191360 else icon + sex, look)
            fit(regular(561 + tier + 5*sex), sex, helmet, cap + sex, look)

    # Named 2008 references. Use the best matching original icon, then the original
    # model series. Keep inferences from a single treasure icon distinct from named cuts.
    seen = set()
    with open(ALMANAC, encoding='utf-8-sig', newline='') as stream:
        for ref in csv.DictReader(stream):
            key = ref['item_key']
            if key in seen or items[key]['name'] != ref['name']:
                raise ValueError(f'Check Almanac identity for {key}')
            seen.add(key)
            icon, source = int(ref['photo']), int(ref['nearest'])
            reason = (f"VCO Almanac 1.09 (2008), {ref['table']} #{ref['row']}, {ref['artwork']}.tgx "
                      f"matches icon {source} (score {ref['score']}).")
            method = ref['basis']
            if method == 'adjacent':
                if not 190851 <= source <= 190874 or icon != source + (1 if source % 2 else -1):
                    raise ValueError(f'Check treasure pair for {key}')
                reason += ' Other cut inferred from adjacent 0.70 icon and body pair.'
            elif method == 'paired':
                if {icon, source, int(ref['runner_up'])} != {191033, 191034}:
                    raise ValueError(f'Check admiral hat pair for {key}')
                reason += ' Identical tricorn icons, selected by rig.'
            elif method != 'named' or icon != source:
                raise ValueError(f'Check Almanac source for {key}')
            confidence = 'low' if method == 'adjacent' or float(ref['score']) < .7 else 'medium'
            rule = 'almanac-' + method
            if items[key]['wear_prop'] == 'BodyType':
                outfit(key, icon, reason, rule, confidence)
            else:
                hat_match = table[icon]
                if hat_match['slot'] != 'Hat':
                    raise ValueError(f'Check Almanac hat for {key}')
                assign(key, icon, hat_match['m'], hat_match['f'], hat_match['c'], rule,
                       reason + ' ' + hat_match['ev'], confidence)
    if not {rank(n) for n in range(1001,1081)} <= seen:
        raise ValueError('Missing Almanac officer rank')

    def hat(key, icon, reason, confidence='low'):
        e = table[icon]
        assign(key, icon, e['m'], e['f'], e['c'], 'headgear-series', reason + '. ' + e['ev'], confidence)

    h = hover.get(regular(500))
    if h:
        hat(regular(500), 190307, f"Shop candidate 190307 ({h['votes']}/{h['of']} hovers), agrees with the role")

    # Five colours, female key first but male mesh first. 0.70 ships the last female helmet
    # as hat/40023861.ini (the unrelated root 4002386.ini cannot be mounted in the hat slot).
    for i, shade in enumerate((3, 1, 2, 0, 4)):
        m = 3403157 + 2*shade
        h = 4002377 + 2*shade
        reason = 'Dragon colour name and paired plate set, 0.70 bodies 3403157..66 and helmet series 191370..79'
        for sex in (0, 1):
            n = 1082 + 2*i - sex
            assign(rank(n), 191355+shade, m, m+1, 0, 'dragon-set', reason)
            assign(rank(n+10), 191370+2*shade+sex, h, h+1 if shade != 4 else 40023861, 0, 'dragon-set', reason)

    # The seven-look quest hats come in male and female blocks, not one legacy cap per grade.
    # Male and female Falcon headbands have their icon rows reversed relative to the shop captures.
    for n, base, mi, fi in [(1001,4003093,191879,191865), (1169,4003121,191921,191935),
                             (1505,4003135,191949,191963), (1337,4003149,191977,None)]:
        for sex, start in enumerate((mi, fi)):
            for delta, look in [(61,2), (79,4)]:
                key = f'ZZB{n+84*sex+delta:06d}'
                if key not in items: continue
                icon = start+look if start else 191981
                assign(key, icon, base+look, base+7+look, 0, 'quest-hat-series',
                       f'0.70 seven-look headgear series {base}, look {look+1}, matched by cut and colour. '
                       + ('Female silk icon missing, use the shared series icon as fallback.' if not start else 'Original counterpart in the same position of the icon row.'))
    for n, icon in [(1734,210207), (1818,210216)]:
        hat(f'ZZB{n:06d}', icon, 'Shop-observed Guardian hat')
    for key, icon in [('ZZB001752',191885), ('ZZB001836',191871)]:
        if key not in hover:
            assign(key, icon, 4003099, 4003106, 0, 'wardrobe-fit',
                   'Visual estimate. Honored captain, gold-edged feathered tricorn from the seventh '
                   'ship captain cut to match the braid on the coat. No direct item preview.', 'low')

# ZZB005 quest weapon lines (first key, icon/model row): rows of 10 tiers each, icons 191777.. and models 4003012..
WEAPON_LINES = [(5001, 0), (5043, 1), (5085, 2), (5127, 3), (5169, 6), (5211, 7), (5253, 4), (5295, 5)]
# ZZB001 body lines. Headgear has separate icon and model runs in apparel().
OUTFIT_LINES = [
    (1001, (191858, 3403189, 3403196), "ship captain's uniforms"),
    (1169, (191914, 3403217, 3403224), 'plate armour'),
    (1337, (191970, 3403245, 3403252), 'gem gowns and armour'),
    (1505, (191942, 3403231, 3403238), 'hide armour'),
    (1673, None, "captain's garments"),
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

def verify_previews(rows):
    """Only import explicit quest outfits. Leave unobserved slots and inferred shop colours alone."""
    index = {r['item_key']: r for r in rows}
    with open(OBSERVATIONS, encoding='utf-8-sig', newline='') as stream:
        observations = {}
        for v in csv.DictReader(stream):
            key = v['item_key']
            if key in observations:
                raise ValueError(f'Duplicate preview for {key}')
            observations[key] = v
    for key, v in observations.items():
        r = index[key]
        if r['name'].split() != v['bbo_name'].split() or r['wear_prop'] != v['wear_prop']:
            raise ValueError(f'Preview identity changed for {key}')
    # The male Carol Robe shown in BBO had the matching icon and grade.
    # Its title occurs twice. Use it only as the unused opposite-sex fallback.
    for key in ('ZZB001710', 'ZZB001794', 'ZZB001846'):
        v = observations[key]
        if key == 'ZZB001846':
            if v['photo'] != '191970':
                raise ValueError('Check the Carol Robe fallback')
            male, female = 3403245, int(v['model'])
            reason = 'Unused male fallback from the equipped Male Carol Robe (Ordinary), same icon and grade.'
        else:
            male, female = int(observations['ZZB001710']['model']), int(observations['ZZB001794']['model'])
            reason = 'Both cuts observed. Only texture directory 0 has the body texture.'
        index[key].update(photo=int(v['photo']), model_m=male, model_f=female, color=0, model_note='',
                          rule='quest-outfit-preview', confidence='high',
                          evidence=f"BBO {key} preview Model {v['model']}, Photo {v['photo']}. "
                                   f"Mesh and icon byte-identical in 0.70. {reason}")
    for key, v in observations.items():
        r = index[key]
        field = 'model_f' if re.search(r'\bFemale\b', r['name'], re.I) else 'model_m'
        if str(r[field]) != v['model'] or str(r['photo']) != v['photo']:
            raise ValueError(f'Audit disagrees with the observed preview for {key}')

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
        elif 1001 <= n < 1841 and wp == 'BodyType':
            first, body, label = max((l for l in OUTFIT_LINES if l[0] <= n), key=lambda l: l[0])
            t = grade_tier((n - first) % 42)
            if t:
                look = (t + 1) // 2
                if body:
                    ib, mb, fb = body
                    r.update(photo=ib + look - 1, model_m=mb + look - 1, model_f=fb + look - 1, color=0, rule='quest-outfit-line', confidence='high',
                             evidence=f'ZZB001 line {first} ({label}) tier {t} = look {look} of 7: icons {ib}.. and the 0.70 bodies {mb}..{mb + 6} (male) / {fb}..{fb + 6} (female) are the same seven outfits in order')
                elif look in GARMENT_LOOKS:
                    ic = GARMENT_LOOKS[look]; e = table[ic]
                    r.update(photo=ic, model_m=e['m'], model_f=e['f'], color=0, rule='quest-outfit-line', confidence='medium',
                             evidence=f"ZZB001 line {first} ({label}) look {look}: BBO hover icon {ic}; " + e['ev'])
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
                    if fi == 210018 and str(p.get('Kind')) == '6': fm = 4001430   # a falchion with the Giant Sword's icon keeps the Bayonet's mesh (kind 6 on the BBO server)
                    r.update(model_m=fm, model_f=fm, color=0, rule='icon-family', confidence='low' if conf == 'low' else 'medium',
                             evidence=f'no picture of its own; it wears shop icon {fi}, so it wears the model that icon draws ({fm})')
                    break
        # BBO evidence: the icon BBO itself shows for this article (hover screenshots, tint-robust match, majority of the
        # screenshots); structural quest lines and the shop families (BBO shop slots) keep theirs
        h = hover.get(k)
        if h and wp != 'BodyType' and r['rule'] != 'quest-weapon-line' and not (fam and fam[1]) and \
                (h['votes'] == h['of'] or (int(h['votes']) >= 2 and 2 * int(h['votes']) >= int(h['of']))):
            ic = int(h['icon']); e = table.get(ic)
            ev = f"BBO shows icon {ic} for {h['title']} ({h['votes']} of {h['of']} hover screenshots)"
            if str(ic) != str(r['photo']) or not r['rule']:
                r.update(photo=ic, rule=(r['rule'] + '+' if r['rule'] else '') + 'bbo-hover', confidence=r['confidence'] or 'medium',
                         evidence=(r['evidence'] + '; ' if r['evidence'] else '') + ev)
                if e and (e['slot'] == wp or (e['slot'] == 'hand' and wp in ('RightHand', 'LeftHand'))):
                    r.update(model_m=e['m'], model_f=e['f'], color=e['c'], evidence=r['evidence'] + "; icon " + str(ic) + ": " + e['ev'])
        if k in NAMED:
            ic, md, conf, ev = NAMED[k]
            r.update(photo=ic, model_m=md, model_f=md, color=0, rule='named-weapon', confidence=conf, evidence=ev)
        rows.append(r)
    apparel(rows, hover, table)
    verify_previews(rows)
    holds = gun_holds(table)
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
        r['gun_hold'] = ''
        if str(props[r['item_key']].get('Kind')) == '8':
            if r['model_m'] not in holds or holds[r['model_m']] != holds.get(r['model_f']):
                raise ValueError(f"gun {r['item_key']} wears {r['model_m']}/{r['model_f']}, a model of no gun family: decide its stance")
            r['gun_hold'] = holds[r['model_m']]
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
