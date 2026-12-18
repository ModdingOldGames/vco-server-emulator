"""Icon audit of every article the BBO-Wiki survey saw on sale: generator input.

    python tools/analysis/shop_icon_audit.py --bbo-wiki <BBO-Wiki folder> [--sheets <folder>] [--apply-hand]

writes data/game/research-070/items/shop_icon_audit_070.csv: one row per article we serve that a BBO merchant was seen
selling (BBO-Wiki field_stock, 2,946 shop slots in 70 shops of the 2026-12-15/16 world survey), with the icon we serve, the
0.70 icon the BBO shop slot shows, how well it matched, and the verdict. ContentGen applies the accepted rows after the item
model audit (Generator.ShopIconAudit070.cs); --apply-hand writes them into the hand-made data/game/items.json and
data/game/itemprops.json and data/game/pets.json. --sheets draws one contact sheet per merchant kind (our icon | BBO shop slot | matched 0.70 icon | name).

Why this pass exists (ICON-01, 2026-12-18): the earlier icon work (item_model_audit.py, bbo_hover_icons_070.csv) covered the
687 worn articles only. Consumables, pet goods, letter paper, medicine cabinets, drawings, ship goods and materials kept the
icon an older pass guessed "by family" ([estimate] in their Sources), e.g. every Medicine Cabinet wore the red potion 140101.

Method
  * Neither client holds an article -> icon table; the server sent Photo. The shop slot crops the survey saved
    (data/assistant/<run>/icons/<hash>.png, 32x32) are BBO's own picture of the article. BBO and 0.70 number their icons
    alike (textures/prop/<id>.tga.tx), so each crop is matched against all 3,392 0.70 icons (BBO-Wiki data/icons/VCO070).
  * The crops sit one pixel lower than the icon and BBO tints an article red when the player cannot use or afford it, so
    the score is the mean over R, G and B of the normalised cross-correlation (each channel's gain and offset drop out)
    at the best shift within 2 px. An untinted crop of the right icon scores 1.000; tinted ones 0.75-0.95.
  * The shop title is BBO's English name; the BBO and 0.70 name tables share their keys, so the title gives the key(s)
    (exact name, then a close OCR match). Every key with that name that we serve gets the row.
  * Several icons can be the same picture (quality grades); any icon within 0.01 of the best counts as a match, so an
    article that already wears one of them is left alone.
  * Worn articles that item_model_audit_070.csv rules are left to that audit (verdict "worn: model audit").
Confidence: high = an untinted crop scores >= 0.98; medium = score >= 0.85 and 0.03 ahead of the next different picture;
low = the rest (not applied unless a person accepted it after looking at the contact sheet: ACCEPTED below).
"""
import argparse, collections, csv, difflib, json, os, re, sqlite3, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
ITEMS = os.path.join(ROOT, 'data', 'game', 'research-070', 'items')
OUT = os.path.join(ITEMS, 'shop_icon_audit_070.csv')
MODEL_AUDIT = os.path.join(ITEMS, 'item_model_audit_070.csv')
FIELDS = ['item_key', 'name', 'shops', 'origin', 'cur_photo', 'photo', 'score', 'margin', 'tinted', 'same_picture', 'crops',
          'confidence', 'verdict', 'evidence']

# low-confidence rows a person checked on the contact sheet (key -> icon, reason); see docs/research/item-model-audit.md
ACCEPTED = {
    # BBO's blacksmith sells Telescope 1-9 in order; 1-6 match 190642..190647 exactly, the red-tinted 7-9 fit the run
    'IDName00004804': (190648, 'telescope run 190642.. in shop order (Dawn is the 7th)'),
    'IDName00004805': (190649, 'telescope run 190642.. in shop order (Dark Pupil is the 8th)'),
    'IDName00004806': (190650, 'telescope run 190642.. in shop order (Starry Night is the 9th; the tinted slot ties 190649/190650)'),
    # the Shipyard Boss lists it among the dartling cannons; its tinted slot is the Light Dartling Cannon's picture
    'IDName00000600': (160102, 'same tinted picture as the Light Dartling Cannon, whose Forging grade matches 160102 exactly'),
}


def norm_title(s):
    s = s.replace('lron', 'Iron').replace("'", "'")
    return re.sub(r'[^a-z0-9]+', '', s.lower())


def load_served():
    base = json.load(open(os.path.join(ROOT, 'data/game/items.json'), encoding='utf-8'))['Goods']
    gen = json.load(open(os.path.join(ROOT, 'data/game/generated/items.json'), encoding='utf-8'))['Goods']
    pets = json.load(open(os.path.join(ROOT, 'data/game/pets.json'), encoding='utf-8'))
    served, origin = {}, {}
    for k, v in base.items(): served[k] = v.get('Photo'); origin[k] = 'items.json'
    for k, v in gen.items():
        if k not in served: served[k] = v.get('Photo'); origin[k] = 'generated'
    for v in pets.get('Items', []):
        if v.get('Key') and v['Key'] not in served: served[v['Key']] = v.get('Photo'); origin[v['Key']] = 'pets.json'
    # articles without goods (ship fittings, costumes): the inventory exports their ItemProps Photo
    hand = json.load(open(os.path.join(ROOT, 'data/game/itemprops.json'), encoding='utf-8'))
    for src, props in (('itemprops.json', hand), ('generated', gen_props())):
        for k, v in props.items():
            if k not in served and v.get('Photo'): served[k] = v['Photo']; origin[k] = src
    return served, origin


def gen_props():
    return json.load(open(os.path.join(ROOT, 'data/game/generated/items.json'), encoding='utf-8'))['ItemProps']


def match_crops(wiki, crops):
    import numpy as np
    from PIL import Image
    def prep(p): return np.asarray(Image.open(p).convert('RGB').resize((32, 32)), dtype=np.float32)
    d = os.path.join(wiki, 'data', 'icons', 'VCO070')
    ids = sorted(int(f[:-4]) for f in os.listdir(d) if f.endswith('.png') and f[:-4].isdigit())
    A = np.stack([prep(os.path.join(d, f'{i}.png')) for i in ids]); ids = np.array(ids)
    names = sorted(crops); C = np.stack([prep(crops[h]) for h in names])
    def nrm(x):
        x = x.transpose(0, 3, 1, 2).reshape(x.shape[0], 3, -1)
        x = x - x.mean(-1, keepdims=True)
        return x / np.maximum(np.sqrt((x * x).sum(-1, keepdims=True)), 1e-3)
    best = np.full((len(C), len(A)), -9.0, dtype=np.float32)
    for dy in range(-2, 3):
        for dx in range(-2, 3):
            cn = nrm(C[:, max(0, dy):32 + min(0, dy), max(0, dx):32 + min(0, dx)])
            an = nrm(A[:, max(0, -dy):32 + min(0, -dy), max(0, -dx):32 + min(0, -dx)])
            s = sum(cn[:, ch, :] @ an[:, ch, :].T for ch in range(3)) / 3
            np.maximum(best, s, out=best)
    # identical pictures among the candidates (quality grades share art): pairwise exact distance
    out = {}
    for i, h in enumerate(names):
        o = np.argsort(-best[i])[:8]
        top = [(int(ids[j]), float(best[i, j])) for j in o]
        b = top[0][1]
        same = [t[0] for t in top if b - t[1] <= 0.01]
        sa = A[np.searchsorted(ids, same[0])]
        same = [s for s in same if np.abs(A[np.searchsorted(ids, s)] - sa).mean() < 2.0]
        other = next((t[1] for t in top if t[0] not in same), -1.0)
        c = C[i]
        tinted = bool(c[..., 0].mean() > 1.5 * max(c[..., 1].mean(), c[..., 2].mean()))
        out[h] = dict(icon=top[0][0], score=b, margin=b - other, same=same, tinted=tinted, top=top)
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--bbo-wiki', required=True); ap.add_argument('--sheets'); ap.add_argument('--apply-hand', action='store_true')
    a = ap.parse_args()
    db = sqlite3.connect('file:' + os.path.join(a.bbo_wiki, 'data', 'wiki.sqlite') + '?mode=ro', uri=True)
    served, origin = load_served()
    names70 = {k: n for k, n in db.execute("select key,name from names where edition='VCO070'")}
    by_title = collections.defaultdict(set)
    for ed in ('BBO', 'VCO070'):
        for k, n in db.execute("select key,name from names where edition=?", (ed,)):
            if k in served: by_title[norm_title(n)].add(k)
    ruled = {}
    if os.path.exists(MODEL_AUDIT):
        ruled = {r['item_key']: r for r in csv.DictReader(open(MODEL_AUDIT, encoding='utf-8')) if r['rule']}

    stock = list(db.execute("select location,tab,title,icon from field_stock where icon!='' and title!=''"))
    crops = {}
    for _, _, _, icon in stock:
        p = os.path.join(a.bbo_wiki, 'data', icon)
        if os.path.exists(p): crops.setdefault(os.path.basename(icon), p)
    m = match_crops(a.bbo_wiki, crops)

    obs = collections.defaultdict(list)   # key -> [(shop, tab, crop hash)]
    titles = list(by_title)
    unmatched = collections.Counter()
    for loc, tab, title, icon in stock:
        h = os.path.basename(icon)
        if h not in m: continue
        t = norm_title(title)
        keys = by_title.get(t)
        if not keys:
            close = difflib.get_close_matches(t, titles, n=1, cutoff=0.92)
            keys = by_title.get(close[0]) if close else None
        if not keys:
            unmatched[title] += 1
            continue
        shop = loc.split('/')[-1].strip()
        for k in keys: obs[k].append((shop, tab, h, title))

    rows = []
    for k in sorted(obs):
        o = obs[k]
        cands = [m[h] for _, _, h, _ in o]
        # the best evidence: untinted crops first, then the highest score
        best = max(cands, key=lambda c: (not c['tinted'], c['score']))
        votes = collections.Counter(c['icon'] for c in cands)
        cur = served.get(k)
        same = best['same']
        conf = 'high' if (not best['tinted'] and best['score'] >= 0.98) else \
               'medium' if (best['score'] >= 0.85 and best['margin'] >= 0.03) else 'low'
        shops = sorted({f'{s} ({t})' for s, t, _, _ in o})
        r = dict(item_key=k, name=names70.get(k, o[0][3]), shops='; '.join(shops), cur_photo=cur, photo=best['icon'],
                 score=f"{best['score']:.3f}", margin=f"{best['margin']:.3f}", tinted=int(best['tinted']),
                 same_picture=' '.join(map(str, same)), crops=len(o), confidence=conf, verdict='', evidence='')
        r['origin'] = origin.get(k, '')
        crop_votes = ', '.join(f'{i} x{n}' for i, n in votes.most_common(3))
        r['evidence'] = (f"BBO shop slot {o[0][2]} '{o[0][3]}' ({len(o)} slot(s): {crop_votes}) matches 0.70 icon {best['icon']}"
                         f" at {best['score']:.3f}{' (red-tinted slot)' if best['tinted'] else ''}")
        if k in ruled:
            r['verdict'] = 'worn: model audit' + ('' if str(ruled[k]['photo']) in map(str, same) else f" (audit {ruled[k]['photo']})")
        elif cur in same:
            r['verdict'] = 'ok'
        elif best['score'] < 0.6:
            r['verdict'] = 'no 0.70 icon'
        elif k in ACCEPTED:
            icon, why = ACCEPTED[k]
            r.update(photo=icon, verdict='ok' if cur == icon else 'wrong icon', confidence='medium (checked on the contact sheet)')
            r['evidence'] += f'; checked on the contact sheet: {why}'
        elif conf == 'low':
            r['verdict'] = 'check'
        else:
            r['verdict'] = 'wrong icon'
        rows.append(r)
    # a red-tinted slot of a weapon family whose untinted member matched exactly: "Light Buckshot Cannon" wears the
    # picture of "Forging Buckshot Cannon" (the family is the name without its grade word)
    family = collections.defaultdict(set)
    for r in rows:
        if r['confidence'] == 'high': family[' '.join(r['name'].split()[-2:])].add(int(r['photo']))
    for r in rows:
        if r['verdict'] != 'check': continue
        fam = ' '.join(r['name'].split()[-2:])
        if family.get(fam) == {int(r['photo'])}:
            r.update(verdict='wrong icon', confidence='medium (family)')
            r['evidence'] += f"; the untinted slot of another '{fam}' matched {r['photo']} exactly"

    with open(OUT, 'w', encoding='utf-8', newline='') as f:
        w = csv.DictWriter(f, FIELDS); w.writeheader(); w.writerows(rows)
    v = collections.Counter(r['verdict'].split(' (')[0] for r in rows)
    print(f'{len(rows)} served articles seen on sale; ' + ', '.join(f'{n} {k}' for k, n in v.most_common()))
    print(f'{sum(unmatched.values())} slots ({len(unmatched)} titles) name no article we serve, e.g. ' + ', '.join(list(unmatched)[:8]))

    if a.apply_hand:
        apply_hand(rows, origin)
    if a.sheets:
        sheets(a.bbo_wiki, rows, obs, served, a.sheets)


def apply_hand(rows, origin):
    fix = {r['item_key']: int(r['photo']) for r in rows if r['verdict'] == 'wrong icon'}
    path = os.path.join(ROOT, 'data/game/items.json')
    text = open(path, encoding='utf-8').read()
    n = 0
    for k, p in fix.items():
        if origin.get(k) != 'items.json': continue
        pat = re.compile(r'("' + re.escape(k) + r'"\s*:\s*\{[^{}]*?"Photo"\s*:\s*)(\d+)')
        text, c = pat.subn(lambda mm: mm.group(1) + str(p), text, count=1); n += c
    open(path, 'w', encoding='utf-8', newline='').write(text)
    path = os.path.join(ROOT, 'data/game/itemprops.json')
    text = open(path, encoding='utf-8').read()
    for k, p in fix.items():
        if origin.get(k) != 'itemprops.json': continue
        pat = re.compile(r'("' + re.escape(k) + r'"\s*:\s*\{[^{}]*?"Photo"\s*:\s*)(\d+)')
        text, c = pat.subn(lambda mm: mm.group(1) + str(p), text, count=1); n += c
    open(path, 'w', encoding='utf-8', newline='').write(text)
    path = os.path.join(ROOT, 'data/game/pets.json')
    text = open(path, encoding='utf-8').read()
    for k, p in fix.items():
        if origin.get(k) != 'pets.json': continue
        pat = re.compile(r'("Key"\s*:\s*"' + re.escape(k) + r'"[^{}]*?"Photo"\s*:\s*)(\d+)')
        text, c = pat.subn(lambda mm: mm.group(1) + str(p), text, count=1); n += c
    open(path, 'w', encoding='utf-8', newline='').write(text)
    print(f'{n} hand-made icons written (items.json, itemprops.json, pets.json)')


def sheets(wiki, rows, obs, served, folder):
    from PIL import Image, ImageDraw
    os.makedirs(folder, exist_ok=True)
    icon = lambda i: os.path.join(wiki, 'data', 'icons', 'VCO070', f'{i}.png')
    crop_path = {}
    for k, o in obs.items():
        for _, _, h, _ in o: crop_path[h] = None
    for (p,) in sqlite3.connect('file:' + os.path.join(wiki, 'data', 'wiki.sqlite') + '?mode=ro', uri=True).execute(
            "select distinct icon from field_stock where icon!=''"):
        crop_path.setdefault(os.path.basename(p), None)
        if crop_path[os.path.basename(p)] is None: crop_path[os.path.basename(p)] = os.path.join(wiki, 'data', p)
    by_shop = collections.defaultdict(list)
    for r in rows:
        for s in {x.split(' (')[0] for x in r['shops'].split('; ')}: by_shop[s].append(r)
    S, H, per = 40, 44, 30
    colour = {'ok': (120, 200, 120), 'wrong icon': (255, 90, 90), 'check': (255, 200, 60)}
    for shop, rs in by_shop.items():
        rs.sort(key=lambda r: (r['verdict'] == 'ok', r['name']))
        for page in range(0, len(rs), per * 2):
            chunk = rs[page:page + per * 2]
            img = Image.new('RGB', (2 * 560, H * min(per, len(chunk)) + 24), (16, 16, 24)); dr = ImageDraw.Draw(img)
            dr.text((6, 4), f'{shop}: our icon | BBO shop slot | matched 0.70 icon | name, verdict', fill=(255, 255, 255))
            for n, r in enumerate(chunk):
                x, y = (n // per) * 560, 24 + (n % per) * H
                h = obs[r['item_key']][0][2]
                for j, p in enumerate([icon(r['cur_photo']) if r['cur_photo'] else None, crop_path.get(h), icon(r['photo'])]):
                    if p and os.path.exists(p): img.paste(Image.open(p).convert('RGB').resize((S, S)), (x + 4 + j * (S + 4), y))
                v = r['verdict'].split(' (')[0]
                dr.text((x + 3 * (S + 4) + 8, y + 4), f"{r['name'][:52]}", fill=(255, 255, 255))
                dr.text((x + 3 * (S + 4) + 8, y + 20), f"{r['item_key']}  {r['cur_photo']} -> {r['photo']} ({r['score']}) {v}",
                        fill=colour.get(v, (170, 170, 170)))
            img.save(os.path.join(folder, f"shop_{re.sub('[^A-Za-z]+', '_', shop)}_{page // (per * 2) + 1:02d}.png"))


if __name__ == '__main__':
    main()
