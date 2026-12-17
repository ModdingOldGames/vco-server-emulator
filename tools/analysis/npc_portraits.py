"""NPC dialogue portraits seen in the BBO-Wiki survey -> data/game/research-070/bbo/npc_portraits_bbo.csv.

The game shows the portrait of the model it draws (TEXTURES/interface/icon/<model>.tga), so a portrait seen in a dialogue
names the NPC's model (docs/research/bbo-wiki-crossref-npc-models.md). This script crops the 50x50 portrait out of every
survey dialogue screenshot, matches it pixel for pixel against the inner 50x50 of the 0.70 people icons (32xxxxx) and writes
one row per zone and NPC. Only ids, names and paths are written; no pictures leave the BBO-Wiki folder.

    python -I tools/analysis/npc_portraits.py --bbo-wiki <BBO-Wiki> --client "<0.70>/voyage" [--out <csv>]

Needs Pillow and numpy, and the built OpenVCO.Dump (tx2png-batch) to decode the icons.
"""
import argparse, collections, csv, difflib, glob, json, os, subprocess, tempfile
import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
# BBO zone names that are not a 0.70 scene name (0.70 has no Amsterdam/Bordeaux Port scene: the city is the port)
ZONE_SCENES = {'Amsterdam Port': 1008001, 'Bordeaux Port': 1010001, 'Bordeaus Port': 1010001, 'Madeira Port': 1036002}
MAX_RMSE = 5.0     # exact matches are below 1 (R5G6B5 rounding); everything else is another panel or no portrait


def icons(client, work):
    folder = os.path.join(client, 'resource', 'TEXTURES', 'interface', 'icon')
    names = [f for f in os.listdir(folder) if f.startswith('32') and f.lower().endswith('.tga.tx')]
    tsv = os.path.join(work, 'icons.tsv')
    with open(tsv, 'w', encoding='utf-8') as out:
        for f in names:
            out.write(os.path.join(folder, f) + '\t' + os.path.join(work, f.split('.')[0]) + '\n')
    dump = os.path.join(ROOT, 'tools', 'OpenVCO.Dump', 'bin', 'Release', 'net9.0', 'OpenVCO.Dump.exe')
    subprocess.run([dump, 'tx2png-batch', tsv], check=True, capture_output=True)
    ids, vecs = [], []
    for f in sorted(os.listdir(work)):
        if f.endswith('.png') and '.alpha' not in f:
            im = Image.open(os.path.join(work, f)).convert('RGB').crop((7, 7, 57, 57)).resize((25, 25), Image.BOX)
            ids.append(f[:-4]); vecs.append(np.asarray(im, dtype=np.float32).ravel())
    return ids, np.stack(vecs)


def dialogues(bbo):
    rows, seen = [], set()
    for f in glob.glob(os.path.join(bbo, 'data', 'assistant', '2026-*', 'survey.csv')):
        for r in csv.DictReader(open(f, encoding='utf-8-sig')):
            if r.get('kind') == 'dialogue' and r.get('panel'):
                rows.append((r['run'], r['area'], r['target'] or r['stop'], r['panel']))
    for f in glob.glob(os.path.join(bbo, 'data', 'assistant', '2026-*', 'dialogue.csv')):
        for r in csv.DictReader(open(f, encoding='utf-8-sig')):
            for k in ('source_image', 'response_image'):
                if r.get(k): rows.append((r['run'], '', r['npc'], r[k]))
    out = []
    for run, area, npc, img in rows:
        if (npc, img) in seen or not os.path.exists(os.path.join(bbo, 'data', img)): continue
        seen.add((npc, img)); out.append((run, area, npc, img))
    return out


def match(bbo, path, ids, icon_vecs, icon_norm):
    im = np.asarray(Image.open(os.path.join(bbo, 'data', path)).convert('RGB'), dtype=np.float32)
    crops = []
    for dy in range(48, 76):          # the dialogue window sits a little higher or lower with the HUD strip above it
        for dx in range(0, 10):
            c = im[dy:dy + 50, dx:dx + 50]
            if c.shape[:2] == (50, 50):
                crops.append(np.asarray(Image.fromarray(c.astype(np.uint8)).resize((25, 25), Image.BOX), dtype=np.float32).ravel())
    cm = np.stack(crops)
    d = ((cm ** 2).sum(1)[:, None] + icon_norm[None, :] - 2 * cm @ icon_vecs.T) / icon_vecs.shape[1]
    k = np.unravel_index(np.argmin(d), d.shape)
    return ids[k[1]], float(np.sqrt(max(d[k], 0)))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--bbo-wiki', required=True)
    ap.add_argument('--client', required=True)
    ap.add_argument('--out', default=os.path.join(ROOT, 'data', 'game', 'research-070', 'bbo', 'npc_portraits_bbo.csv'))
    a = ap.parse_args()
    bbo = a.bbo_wiki
    scenes = json.load(open(os.path.join(ROOT, 'data', 'game', 'generated', 'scenes.json'), encoding='utf-8'))
    scenes = scenes['Scenes'] if isinstance(scenes, dict) else scenes
    by_name = {s['Name']: s['Id'] for s in scenes}
    zones = [r['Zone'] for r in csv.DictReader(open(os.path.join(bbo, 'data', 'assistant', 'world.csv'), encoding='utf-8-sig'))]
    run_zone, run_names = {}, {}
    for f in glob.glob(os.path.join(bbo, 'data', 'assistant', '2026-*', 'zone.csv')):
        run = os.path.basename(os.path.dirname(f))
        for r in csv.DictReader(open(f, encoding='utf-8-sig')):
            run_zone.setdefault(run, collections.Counter())[r['Zone']] += 1
            run_names.setdefault(run, set()).add(r['Destination'])
    all_names = set(n for s in run_names.values() for n in s)

    def zone_of(run, area):
        if run in run_zone: return run_zone[run].most_common(1)[0][0]
        c = difflib.get_close_matches(area.strip(' -+|/.\'"'), zones, 1, 0.6)
        return c[0] if c else None

    def name_of(run, npc):    # OCR noise ("ocker", "Dockerm?") -> the name on the zone's Ctrl+P list
        n = npc.split('/')[-1].strip(' -+|/.\'"?')
        cand = run_names.get(run, all_names)
        if n in cand: return n
        c = difflib.get_close_matches(n, list(cand), 1, 0.7) or difflib.get_close_matches(n, list(all_names), 1, 0.8)
        return c[0] if c else None

    with tempfile.TemporaryDirectory() as work:
        ids, vecs = icons(a.client, work)
    norm = (vecs ** 2).sum(1)
    rows = {}
    for run, area, npc, img in dialogues(bbo):
        icon, rmse = match(bbo, img, ids, vecs, norm)
        if rmse > MAX_RMSE: continue
        z, n = zone_of(run, area), name_of(run, npc)
        if not z or not n: continue
        z = {'Athens Port i': 'Athens Port', 'Bordeaus Port': 'Bordeaux Port'}.get(z, z)
        e = rows.setdefault((z, n), dict(icons=collections.Counter(), evidence=[]))
        e['icons'][icon] += 1
        e['evidence'].append(img)
    with open(a.out, 'w', encoding='utf-8', newline='') as out:
        w = csv.writer(out, lineterminator='\n')
        w.writerow(['zone', 'scene', 'npc', 'portrait', 'sightings', 'evidence'])
        for (z, n), e in sorted(rows.items(), key=lambda kv: kv[0][0] + kv[0][1]):
            icon, count = e['icons'].most_common(1)[0]
            w.writerow([z, ZONE_SCENES.get(z, by_name.get(z, '')), n, icon, count, 'BBO-Wiki/data/' + e['evidence'][0]])
    print(len(rows), 'rows ->', a.out)


if __name__ == '__main__':
    main()
