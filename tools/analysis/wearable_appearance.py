"""Exact 3D model and icon of every wearable article: evidence table and generator input.

    python tools/analysis/wearable_appearance.py --client <0.70 voyage folder> --bbo-wiki <BBO-Wiki folder> \
        --dump <OpenVCO.Dump.exe> --work <scratch folder>

writes data/game/research-070/items/wearable_appearance_070.csv (ContentGen applies it, Generator.WearableAppearance070.cs)
and, with --apply-hand, the icon of hand-made articles in data/game/items.json. See docs/research/bbo-wiki-crossref-appearance.md.

Evidence, strongest first:
  icon  fandom   the IGG-era Voyage Century wiki's icon picture of the article (research-070/items/fandom_icon_matches.csv,
                 matched pixel for pixel against the 0.70 icon set);
        bbo-shop BBO live shop slots (BBO-Wiki field_stock: title + 32x32 slot crop), matched against the icon set; every
                 matched id exists, pixel-identical, in the 0.70 install;
        family   quality variants (High-level/Light/Broad/Accurate/Rapid-fire/Refined: Chinese prefixes) wear their base
                 article's icon, as every wiki/shop sample of a variant does.
  model label    a 0.70 weapon ini names its weapon in a GBK comment (;[短剑]); the article's Chinese base name must match;
        render   the article's (verified) icon is a picture of a body model: our render of every 0.70 body model and colour
                 (TexColor) is compared with it; a model is accepted only when the male and the female article's icons,
                 matched independently, land on a male/female sibling pair (ids one apart, odd = male).
Anything else keeps the current value and is listed as ambiguous or unverified.
"""
import argparse, csv, json, os, re, sqlite3, subprocess, sys, collections
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
OUT = os.path.join(ROOT, 'data', 'game', 'research-070', 'items', 'wearable_appearance_070.csv')
FANDOM = os.path.join(ROOT, 'data', 'game', 'research-070', 'items', 'fandom_icon_matches.csv')
VARIANT_CN = ('高级', '轻巧', '宽刃', '精准', '速射', '真', '破旧')
PROPS = ('RightHand', 'LeftHand', 'BodyType', 'Hat')


def load_catalog():
    hand = json.load(open(os.path.join(ROOT, 'data/game/itemprops.json'), encoding='utf-8'))
    handg = json.load(open(os.path.join(ROOT, 'data/game/items.json'), encoding='utf-8'))['Goods']
    gen = json.load(open(os.path.join(ROOT, 'data/game/generated/items.json'), encoding='utf-8'))
    props = {k: dict(v) for k, v in hand.items()}
    for k, v in gen['ItemProps'].items():
        props.setdefault(k, dict(v))
    # the previous run's own research values must not count as the current state
    mine = set()
    if os.path.exists(OUT):
        mine = {r['item_key'] for r in csv.DictReader(open(OUT, encoding='utf-8'))}
    for k, v in gen.get('ItemPropsResearch', {}).items():
        if k in props:
            props[k].update({p: x for p, x in v.items() if not (k in mine and p in ('WearModel', 'WearModelF', 'WearColor'))})
    goods = dict(gen['Goods']); goods.update(handg)
    return props, goods, set(hand), set(handg)


def gbk_names(client):
    t = open(os.path.join(client, 'resource/ini/window/MAPPED/mapped.ini'), 'rb').read().decode('gbk', 'replace')
    return {m.group(1): m.group(2).strip() for m in re.finditer(r'\[([^\]\r\n]+)\]\s*\r?\nname=([^\r\n]*)', t)}


def weapon_labels(client):
    out = {}
    for sub in ('weapon/0', 'weapon/1'):
        d = os.path.join(client, 'resource/ini/objects', sub)
        for f in os.listdir(d):
            if f.endswith('.ini') and f[:-4].isdigit():
                t = open(os.path.join(d, f), 'rb').read().decode('gbk', 'replace')
                m = re.findall(r';\s*\[([^\]\r\n]+)\]', t)
                if m: out.setdefault(int(f[:-4]), m[0].strip())
    return out


def base_cn(name):
    for p in VARIANT_CN:
        if name.startswith(p) and len(name) > len(p) + 1:
            return name[len(p):]
    return name


def norm(s):
    s = s.replace('lron', 'Iron').replace('E:plorer', 'Explorer').replace('Yessel', 'Vessel').replace('Patroling', 'Patrolling')
    s = re.sub(r'\((Old|Ordinary|Superior)\)', '', s)
    return re.sub(r'[^a-z0-9]', '', s.lower())


def icon_evidence(args, wear, names_en, names_bbo):
    from wearable_icons import Lib
    lib = Lib(os.path.join(args.bbo_wiki, 'data', 'icons'))
    import difflib
    bidx, vidx = collections.defaultdict(set), collections.defaultdict(set)
    for k in wear:
        if k in names_bbo: bidx[norm(names_bbo[k])].add(k)
        if k in names_en: vidx[norm(names_en[k])].add(k)
    def find(idx, t):
        n = norm(t)
        if n in idx: return idx[n]
        m = difflib.get_close_matches(n, list(idx), n=1, cutoff=0.92)
        return idx[m[0]] if m else set()
    ev = collections.defaultdict(list)
    db = sqlite3.connect('file:' + os.path.join(args.bbo_wiki, 'data', 'wiki.sqlite') + '?mode=ro', uri=True)
    cache = {}
    for title, crop, loc, run in db.execute("select title, icon, location, run from field_stock where icon<>'' and tab='Equipment'"):
        keys = find(bidx, title)
        if not keys: continue
        if crop not in cache:
            res, tinted = lib.match(os.path.join(args.bbo_wiki, 'data', crop))
            cache[crop] = (res, tinted)
        res, tinted = cache[crop]
        for k in keys:
            ev[k].append(dict(src='bbo-shop', icon=res[0]['id'], score=res[0]['score'], margin=res[0]['score'] - res[1]['score'],
                              tinted=tinted, note=f"{loc} '{title}' ({run})"))
    for r in csv.DictReader(open(FANDOM, encoding='utf-8')):
        for k in find(vidx, r['wiki_name']):
            ev[k].append(dict(src='fandom', icon=r['matched_icon'], score=float(r['score']),
                              margin=float(r['score']) - float(r['second_score']), tinted=False, note=r['icon_url']))
    return ev


def resolve_icon(e):
    """(icon, source, confidence, note) from one article's own observations, or None."""
    fan = [x for x in e if x['src'] == 'fandom' and x['score'] >= 0.99]
    shop = [x for x in e if x['src'] == 'bbo-shop' and x['score'] >= 0.95 and (not x['tinted'] or x['margin'] >= 0.03)]
    clean = [x for x in shop if not x['tinted']] or shop
    if fan:
        icon = fan[0]['icon']
        agree = [x for x in clean if x['icon'] == icon]
        conf = 'high' if agree or not clean else 'medium'
        note = 'wiki icon ' + fan[0]['note'] + (f'; BBO shop agrees x{len(agree)}' if agree else '') + \
            (f"; BBO shop shows {collections.Counter(x['icon'] for x in clean).most_common(1)[0][0]}" if clean and not agree else '')
        return icon, 'fandom', conf, note
    if clean:
        c = collections.Counter(x['icon'] for x in clean)
        icon, n = c.most_common(1)[0]
        if n / len(clean) < 0.6: return None
        conf = 'medium' if n >= 2 else 'low'
        return icon, 'bbo-shop', conf, f"BBO live shop slot x{n}/{len(clean)} (e.g. {[x['note'] for x in clean if x['icon'] == icon][0]})"
    return None


def body_matches(args, models, icons_needed):
    """{icon: ranked [(score, 'model' or 'modelcN')]} for garment icons; renders every 0.70 body model once."""
    import numpy as np
    from PIL import Image
    from wearable_render import Bodies, render
    work = args.work; glb = os.path.join(work, 'glb'); png = os.path.join(work, 'bodies')
    os.makedirs(glb, exist_ok=True); os.makedirs(png, exist_ok=True)
    tex = os.path.join(args.client, 'resource/TEXTURES/object/actor/body')
    variants = [(m, 0) for m in models]
    for c in (1, 2):
        d = os.path.join(tex, str(c))
        have = {f[:7] for f in os.listdir(d)} if os.path.isdir(d) else set()
        variants += [(m, c) for m in models if str(m) in have]
    for m, c in variants:
        name = f'{m}' + (f'c{c}' if c else '')
        g = os.path.join(glb, 'a' + name + '.glb'); p = os.path.join(png, name + '.png')
        if not os.path.exists(g):
            rig, face = (3001001, 3101001) if m % 2 else (3001002, 3101002)
            subprocess.run([args.dump, 'actor2gltf', str(rig), g, '--client', args.client, '--set',
                            f'Face={face},BodyType={m},TexColor={c},Hat=0,Hair=0'], capture_output=True)
        if os.path.exists(g) and not os.path.exists(p):
            img, mask = render(g, 96, 'back', skip=('310', 'HeadT', 'Hair', '320'))
            Image.fromarray(np.dstack([img, (mask * 255).astype(np.uint8)]), 'RGBA').save(p)
    B = Bodies(png)
    lib = os.path.join(args.bbo_wiki, 'data', 'icons', 'VCO070')
    out = {}
    for icon, parity in icons_needed:
        path = os.path.join(lib, f'{icon}.png')
        if os.path.exists(path):
            out[(icon, parity)] = B.rank(path, parity=parity, k=40)
    return out


def split_variant(s):
    m = re.fullmatch(r'(\d{7})(?:c(\d))?', s)
    return int(m.group(1)), int(m.group(2) or 0)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--client', required=True); ap.add_argument('--bbo-wiki', required=True)
    ap.add_argument('--dump', required=True); ap.add_argument('--work', required=True)
    ap.add_argument('--apply-hand', action='store_true')
    args = ap.parse_args()
    props, goods, hand, handg = load_catalog()
    cn = gbk_names(args.client)
    db = sqlite3.connect('file:' + os.path.join(args.bbo_wiki, 'data', 'wiki.sqlite') + '?mode=ro', uri=True)
    names_en = {k: n for k, n in db.execute("select key,name from names where edition='VCO070'")}
    names_bbo = {k: n for k, n in db.execute("select key,name from names where edition='BBO'")}
    wear = sorted(k for k, v in props.items() if v.get('WearProp') in PROPS and v.get('WearModel'))
    labels = weapon_labels(args.client)
    ev = icon_evidence(args, wear, names_en, names_bbo)

    # icons: own evidence, then the base article's (Chinese name without its quality prefix)
    by_cn = collections.defaultdict(list)
    for k in wear: by_cn[(cn.get(k, ''), props[k]['WearProp'])].append(k)
    own = {k: resolve_icon(ev[k]) for k in wear if ev.get(k)}
    own = {k: v for k, v in own.items() if v}
    icon = {}
    for k in wear:
        if k in own: icon[k] = own[k]; continue
        b = base_cn(cn.get(k, ''))
        if b != cn.get(k, '') and props[k]['WearProp'] == 'RightHand':
            bases = [x for x in by_cn.get((b, props[k]['WearProp']), []) if x in own]
            if bases:
                ic, src, conf, note = own[bases[0]]
                icon[k] = (ic, 'family', 'low' if conf == 'low' else 'medium',
                           f'quality variant of {bases[0]} ({b}), which shows {ic} [{src}]')

    # tool tiers: the 0.70 icon set draws each gathering tool three times (inferior, normal, high-level) in a row; BBO's shop
    # shows the series' members (Pickaxe 140550, Timber Felling Axe 140580, High-level Timber-Felling Axe 140590, Inferior Vessel 140510)
    for keys, series, seen in ((('IDName00003397', 'IDName00003398', 'IDName00003399'), (140540, 140550, 140560), 'Pickaxe 140550'),
                               (('IDName00003400', 'IDName00003401', 'IDName00003402'), (140570, 140580, 140590), 'Timber Felling Axe 140580, High-level 140590'),
                               (('IDName00003685', 'IDName00003687', 'IDName00003689'), (140510, 140520, 140530), 'Inferior Vessel 140510')):
        for k, ic in zip(keys, series):
            if k in wear and (k not in icon or icon[k][1] == 'family' or str(icon[k][0]) != str(ic)):
                icon[k] = (ic, 'tier-series', 'medium', f'0.70 icons {series} are the three tiers of one tool (inferior, normal, high-level); BBO live shop shows {seen}')

    # body models from the icon, confirmed by the opposite-sex article
    bodies = sorted(int(f[:7]) for f in os.listdir(os.path.join(args.client, 'resource/ini/objects')) if re.fullmatch(r'34\d{5}\.ini', f))
    need = {(icon[k][0], 0 if props[k].get('WearModelF', 0) and 'Female' in names_en.get(k, '') else 1)
            for k in wear if props[k]['WearProp'] == 'BodyType' and k in icon}
    ranks = body_matches(args, bodies, need)
    def top(k):
        fem = 'Female' in names_en.get(k, '')
        r = ranks.get((icon[k][0], 0 if fem else 1)) if k in icon else None
        if not r: return None
        best = r[0]; nxt = next((x for x in r if x[1][:7] != best[1][:7]), (0, ''))
        return best[1], best[0], best[0] - nxt[0]
    partner = {}
    for k in wear:
        n = names_en.get(k, '')
        if props[k]['WearProp'] == 'BodyType' and re.search(r'\bMale\b', n):
            for k2 in wear:
                if names_en.get(k2, '') == re.sub(r'\bMale\b', 'Female', n, count=1) and props[k2]['WearProp'] == 'BodyType':
                    partner[k] = k2; partner[k2] = k

    baseline = {r['item_key']: r for r in csv.DictReader(open(OUT, encoding='utf-8'))} if os.path.exists(OUT) else {}
    rows = []
    for k in wear:
        p = props[k]; g = goods.get(k, {})
        wp = p['WearProp']; cm, cf, cc = int(p['WearModel']), int(p.get('WearModelF') or p['WearModel']), int(p.get('WearColor') or 0)
        cur_photo = g.get('Photo')
        if k in baseline:  # the state before this table was first applied (generator and --apply-hand rewrite it)
            b0 = baseline[k]; cur_photo = int(b0['cur_photo']) if b0['cur_photo'] else cur_photo
            cm, cf, cc = int(b0['cur_model_m']), int(b0['cur_model_f']), int(b0['cur_color'])
        row = dict(item_key=k, name=names_en.get(k, ''), name_cn=cn.get(k, ''), wear_prop=wp, hand_made='yes' if k in hand else 'no',
                   cur_photo=cur_photo or '', photo=cur_photo or '', photo_source='current', photo_confidence='', photo_evidence='',
                   cur_model_m=cm, cur_model_f=cf, cur_color=cc, model_m=cm, model_f=cf, color=cc,
                   model_source='current', model_confidence='', model_evidence='')
        if k in icon:
            ic, src, conf, note = icon[k]
            row.update(photo=int(ic), photo_source=src, photo_confidence=conf, photo_evidence=note)
        # models
        if wp in ('RightHand', 'LeftHand'):
            b = base_cn(cn.get(k, ''))
            lab = labels.get(cm, '')
            if lab and (lab == b or lab == cn.get(k, '')):
                row.update(model_source='label', model_confidence='high', model_evidence=f'0.70 objects/weapon/0/{cm}.ini labels it [{lab}] = {b}')
            else:
                hits = sorted(m for m, l in labels.items() if l == b)
                if hits:
                    row.update(model_m=hits[0], model_f=hits[0], model_source='label', model_confidence='high',
                               model_evidence=f'0.70 weapon inis label {hits} [{b}]; current {cm} is [{lab or "unlabelled"}]')
                else:
                    row['model_evidence'] = f'no 0.70 label names {b or "this article"}' + (f'; current model labelled [{lab}]' if lab else '')
        elif wp == 'BodyType' and k in icon:
            t = top(k); fem = 'Female' in names_en.get(k, '')
            t2 = top(partner[k]) if k in partner and partner[k] in icon else None
            if t:
                m, c = split_variant(t[0])
                m2 = split_variant(t2[0])[0] if t2 else 0
                pair_ok = t2 is not None and (m2 == m + 1 if m % 2 else m2 == m - 1)
                ev_txt = f'icon {icon[k][0]} matches render {t[0]} (score {t[1]:.2f}, margin {t[2]:.2f})'
                if t2: ev_txt += f'; opposite-sex article {partner[k]} icon {icon[partner[k]][0]} -> {t2[0]} ({t2[1]:.2f})'
                if pair_ok and t[1] >= 0.5 and t2[1] >= 0.5 and icon[k][2] != 'low':
                    if fem: row.update(model_f=m, model_m=m if p.get('WearModel') == p.get('WearModelF') else (m - 1 if m % 2 == 0 and split_variant(t2[0])[0] == m - 1 else split_variant(t2[0])[0]))
                    else: row.update(model_m=m, model_f=split_variant(t2[0])[0])
                    row.update(color=c, model_source='render', model_confidence='medium' if min(t[1], t2[1]) >= 0.6 else 'low',
                               model_evidence=ev_txt + '; male/female sibling pair confirms')
                else:
                    row['model_evidence'] = ev_txt + ('; not confirmed by the opposite-sex article' if t2 else '; no opposite-sex article to confirm')
        rows.append(row)

    # a body article's male and female model: our items carry both; the sibling pair fixes them together
    for r in rows:
        if r['wear_prop'] == 'BodyType' and r['model_source'] == 'render':
            fem = 'Female' in r['name']
            if fem: r['model_m'] = r['model_f'] - 1 if r['model_f'] % 2 == 0 else r['model_f'] + 1
            else: r['model_f'] = r['model_m'] + 1 if r['model_m'] % 2 == 1 else r['model_m'] - 1

    # an icon still worn by articles of different families (base Chinese names) without evidence = recycled, unresolved
    fam = collections.defaultdict(set)
    for r in rows: fam[str(r['photo'])].add(base_cn(r['name_cn']) or r['item_key'])
    for r in rows:
        changed_p = str(r['photo']) != str(r['cur_photo'])
        changed_m = (r['model_m'], r['model_f'], r['color']) != (r['cur_model_m'], r['cur_model_f'], r['cur_color'])
        ver_p = r['photo_source'] != 'current'
        ver_m = r['model_source'] != 'current'
        recycled = len(fam[str(r['photo'])]) > 1
        doubt_m = r['wear_prop'] == 'BodyType' and not ver_m and 'matches render' in r['model_evidence'] and \
            not r['model_evidence'].split('matches render ')[1].startswith(str(r['cur_model_f'] if 'Female' in r['name'] else r['cur_model_m']))
        if changed_p or changed_m: v = 'changed'
        elif ver_p and (ver_m or r['wear_prop'] == 'Hat'): v = 'verified'
        elif (not ver_p and recycled) or doubt_m: v = 'ambiguous'
        elif ver_p or ver_m: v = 'partly verified'
        else: v = 'unverified'
        r['verdict'] = v
        r['icon_families'] = len(fam[str(r['photo'])])
    fields = list(rows[0].keys())
    with open(OUT, 'w', newline='', encoding='utf-8') as s:
        w = csv.DictWriter(s, fieldnames=fields); w.writeheader(); w.writerows(rows)
    print(collections.Counter(r['verdict'] for r in rows))
    if args.apply_hand:
        path = os.path.join(ROOT, 'data/game/items.json')
        text = open(path, encoding='utf-8').read(); n = 0
        for r in rows:
            if r['item_key'] in handg and str(r['photo']) != str(r['cur_photo']) and r['photo_source'] != 'current':
                pat = re.compile(r'("' + re.escape(r['item_key']) + r'"\s*:\s*\{\s*"Photo"\s*:\s*)' + str(r['cur_photo']) + r'\b')
                text, c = pat.subn(lambda m: m.group(1) + str(r['photo']), text, count=1); n += c
        open(path, 'w', encoding='utf-8', newline='').write(text)
        print('hand-made icons rewritten:', n)


if __name__ == '__main__':
    main()
