#!/usr/bin/env python3
"""Translation work lists (docs/i18n.md "Translating"): what is not translated yet, in batches, and merging the results.

  python tools/i18n/todo.py stats [--client <0.70 voyage>]
  python tools/i18n/todo.py export --lang tr --out <folder> [--words 12000] [--only quests,system] [--client ...]
  python tools/i18n/todo.py check --batch <folder>/quests-01.json
  python tools/i18n/todo.py merge --lang tr --dir <folder>

export writes <folder>/<catalogue>-NN.json, each {"<English>": ""}: the English still missing in that language (official
tables and data/i18n/<lang> already cover the rest). Keyed tables (strings: namelist keys; clienttext: NpcMenuStr/task
keys) are exported by English text, once per distinct text. A translator (or a translation agent) writes
<folder>/out/<same name> with the same keys and the translations as values; merge checks the placeholders (holes {0},
%d, \1c...# colour codes, \L...# links) and writes data/i18n/<lang>/<catalogue>.json.
"""
import argparse, glob, json, os, re, sys
sys.path.insert(0, os.path.dirname(__file__))
import import_official as official
import hover

ROOT = official.ROOT
LANGS = ['de', 'fr', 'es', 'tr', 'zh']
KEYED = ('strings', 'clienttext', 'hover')
TOKEN = re.compile(r'\{\d+\}|\{[A-Za-z_]+\}|%(?:\d+\$)?[-+0#]*\d*(?:\.\d+)?[sdifxXuc]|\\1c\d+#|\\L[A-Za-z]+(?: [^#\\]*)?#|\\E\\#|\\[A-Za-z]\b|\$\{\d+:\w+\}|\u0003|\u0008')

def read(path):
    return json.load(open(path, encoding='utf-8-sig')) if os.path.exists(path) else {}

def fixed(text):
    """The wordings TextFixes.cs replaces: the tables are keyed by ours."""
    if not PHRASES:
        source = open(os.path.join(ROOT, 'src', 'OpenVCO.Formats', 'I18n', 'TextFixes.cs'), encoding='utf-8').read()
        PHRASES.extend(re.findall(r'^\s*\("([^"]+)", "([^"]+)"\),', source, re.M))
    for old, ours in PHRASES: text = text.replace(old, ours)
    return text

PHRASES = []

def english(client):
    """English sources: data/i18n/en/*.json, generated/strings.json, and the install's client text."""
    cats = {f[:-5]: read(f) for f in glob.glob(os.path.join(ROOT, 'data', 'i18n', 'en', '*.json'))}
    cats = {os.path.basename(k): v for k, v in cats.items()}
    cats['strings'] = {k: official.clean(v) for k, v in read(os.path.join(ROOT, 'data', 'game', 'generated', 'strings.json')).get('Strings', {}).items()}
    if client and os.path.isdir(os.path.join(client, 'resource')):
        # the client's own UI tables share the strings keys (UiTextTable: namelist, TextList, ui)
        for name in ('TextList', 'ui'):
            for k, v in official.idres(client, f'resource/UI/lang/china/mapped/{name}.idres', 'latin-1').items():
                cats['strings'].setdefault(k, official.clean(v))
        # as the server reads them (ClientText.Read): no line with a sign beyond plain English, our wording in place of TextFixes'
        cats['clienttext'] = {k: fixed(v) for k, v in official.clienttext(client, 'resource/ini/window', 'resource/UI/lang/china/mapped', '', 'latin-1').items()
                              if all(ord(c) < 0x7f for c in v)}
        cats['hover'] = hover.texts(client)
    return cats

def referenced():
    """The client-text keys the server uses: quest Offer/Done/Journal/Ending keys, NpcTxt and task:N named anywhere in
    the data or the server code, and the Quest Guide's group names and stories (NewTask-g, NewTask-g-id-T)."""
    text = ''
    for p in glob.glob(os.path.join(ROOT, 'data', 'game', '**', '*.json'), recursive=True):
        if '/i18n/' in p.replace('\\', '/'): continue
        text += open(p, encoding='utf-8-sig', errors='replace').read()
    for p in glob.glob(os.path.join(ROOT, 'src', 'VoyageCentury.Core', '**', '*.cs'), recursive=True):
        text += open(p, encoding='utf-8-sig', errors='replace').read()
    keys = set(m.group(0) for m in re.finditer(r'NpcTxt\d+', text, re.I))
    keys |= set('task:' + m.group(1) for m in re.finditer(r'task:(\d+)', text))
    keys |= set('tutorial:' + m.group(1) for m in re.finditer(r'tutorial:(\d+)', text))
    return keys

def wanted(key, refs):
    if key.startswith('NewTask-'):
        parts = key.split('-')
        return len(parts) == 2 or (len(parts) == 4 and parts[3] == 'T')
    return key in refs or key.startswith('tutorial:')

def used(en):
    if 'clienttext' in en:
        refs = referenced()
        en['clienttext'] = {k: v for k, v in en['clienttext'].items() if wanted(k, refs)}
    return en

def done(lang, client):
    """What the language has: official generated tables, the install's Chinese (zh), data/i18n/<lang>."""
    have = {}
    for folder in (os.path.join(ROOT, 'data', 'game', 'generated', 'i18n', lang), os.path.join(ROOT, 'data', 'i18n', lang)):
        for f in glob.glob(os.path.join(folder, '*.json')):
            name = os.path.basename(f)[:-5]
            if name == 'provenance': continue
            have.setdefault(name, {}).update({k: v for k, v in read(f).items() if v})
    if lang == 'zh' and client and os.path.isdir(os.path.join(client, 'resource')):
        zh = official.clienttext(client, 'resource/ini/window_template', 'resource/ui_template/lang/china/mapped', '', 'gbk')
        have.setdefault('clienttext', {}).update({k: v for k, v in zh.items() if official.has_cjk(v)})
    return have

# The client reads these of ours (tools/sync-unity.sh, Loc.TableFiles); the server reads every table.
CLIENT = ('client-ui', 'names', 'system', 'strings-by-english', 'company-quests', 'overland-names', 'achievements')

def missing(lang, client):
    en, have = used(english(client)), done(lang, client)
    out = {}
    # a text is looked up by its English in every table that is loaded: what another table has is not missing (the 604 names of
    # the expeditions' articles are in overland-names and company-quests, and were counted as untranslated 'strings')
    # (overland-english is the list of what stays English on purpose, no translation)
    flat = {n: set(t) for n, t in have.items() if n not in KEYED and n != 'overland-english'}
    client_has, server_has = set().union(*(flat.get(n, set()) for n in CLIENT)), set().union(*flat.values()) if flat else set()
    for name, cat in en.items():
        got = have.get(name, {})
        if name in KEYED:
            # by English text: a text translated for one key serves the others (the hand table is English-keyed for these)
            by_text = {}
            for k, v in cat.items():
                if not v or not re.search('[A-Za-z]', v) or k in got: continue
                by_text.setdefault(v, []).append(k)
            hand = have.get(name + '-by-english', {})
            out[name] = {t: '' for t in by_text if t not in hand and not (name == 'strings' and t in client_has)}
        else:
            elsewhere = client_has if name == 'client-ui' else server_has
            out[name] = {k: '' for k in cat if k not in got and k not in elsewhere}
    return en, have, out

def words(s): return len(re.findall(r"\w+", s))

def cmd_stats(a):
    en = used(english(a.client))
    print('catalogue'.ljust(12), 'keys'.rjust(7), ''.join(l.rjust(16) for l in LANGS))
    totals = {l: [0, 0] for l in LANGS}
    rows = {}
    for lang in LANGS:
        _, have, miss = missing(lang, a.client)
        for name, cat in en.items():
            if name in KEYED:
                hand = have.get(name + '-by-english', {})
                n = sum(1 for k, v in cat.items() if k in have.get(name, {}) or v in hand or name == 'strings' and v and v not in miss[name])
            else:
                n = len(cat) - len(miss[name])
            rows.setdefault(name, {})[lang] = (n, len(cat))
            totals[lang][0] += n; totals[lang][1] += len(cat)
    for name in sorted(rows):
        total = rows[name][LANGS[0]][1]
        print(name.ljust(12), str(total).rjust(7), ''.join(f'{rows[name][l][0]:>7} {100 * rows[name][l][0] / max(1, total):5.1f}%  ' for l in LANGS))
    print('total'.ljust(12), str(totals[LANGS[0]][1]).rjust(7), ''.join(f'{totals[l][0]:>7} {100 * totals[l][0] / max(1, totals[l][1]):5.1f}%  ' for l in LANGS))

def cmd_export(a):
    _, _, miss = missing(a.lang, a.client)
    os.makedirs(a.out, exist_ok=True)
    only = set(a.only.split(',')) if a.only else None
    manifest = []
    for name, todo in sorted(miss.items()):
        if only and name not in only: continue
        batch, count, n = {}, 0, 0
        for k in sorted(todo):
            batch[k] = ''; count += max(1, words(k))
            if count >= a.words:
                n += 1; manifest.append(dump_batch(a.out, name, n, batch)); batch, count = {}, 0
        if batch:
            n += 1; manifest.append(dump_batch(a.out, name, n, batch))
    for m in manifest: print(m)

def dump_batch(folder, name, n, batch):
    # numbered: a translator returns {"1": "...", "2": "..."}, half the text of repeating every English key
    path = os.path.join(folder, f'{name}-{n:02d}.json')
    numbered = {str(i + 1): k for i, k in enumerate(batch)}
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        json.dump(numbered, f, ensure_ascii=False, indent=1); f.write('\n')
    return f'{os.path.basename(path)}\t{len(batch)} keys\t{sum(words(k) for k in batch)} words'

def check(source, text):
    a = sorted(TOKEN.findall(source)); b = sorted(TOKEN.findall(text))
    return None if a == b else f'placeholders {a} -> {b}'

def outputs(folder, batch):
    """The translations of one batch: out/<batch>.json and any out/<batch>.partN.json, {number: text}."""
    base = os.path.basename(batch)[:-5]
    result = {}
    for f in sorted(glob.glob(os.path.join(folder, 'out', base + '.json')) + glob.glob(os.path.join(folder, 'out', base + '.part*.json'))):
        try:
            result.update(read(f))
        except json.JSONDecodeError as e:
            print('unreadable', f, e)
    return result

def cmd_merge(a):
    target = os.path.join(ROOT, 'data', 'i18n', a.lang)
    os.makedirs(target, exist_ok=True)
    merged, bad, empty = {}, 0, 0
    for f in sorted(glob.glob(os.path.join(a.dir, '*.json'))):
        name = re.sub(r'-\d+$', '', os.path.basename(f)[:-5])
        source = read(f)
        done = outputs(a.dir, f)
        if not done: continue
        table = {}
        for number, english in source.items():
            v = done.get(number)
            if isinstance(v, str) and v.strip(): table[english] = v
            else: empty += 1
        for k, v in table.items():
            if not isinstance(v, str) or not v.strip(): continue
            problem = check(k, v)
            if problem:
                bad += 1
                if a.verbose: print(f'{os.path.basename(f)}: {k[:60]!r}: {problem}')
                continue
            merged.setdefault(name, {})[k] = v
    for name, table in merged.items():
        file = name + '-by-english' if name in KEYED else name
        path = os.path.join(target, file + '.json')
        current = read(path)
        current.update(table)
        with open(path, 'w', encoding='utf-8', newline='\n') as out:
            json.dump(current, out, ensure_ascii=False, indent=1); out.write('\n')
        print(f'{a.lang}/{file}.json: +{len(table)} -> {len(current)}')
    print(f'{bad} entries refused (placeholders differ), {empty} left untranslated')

def cmd_check(a):
    """Checks a translator's output for one batch: every number answered, placeholders kept, valid JSON."""
    source = read(a.batch)
    done = outputs(os.path.dirname(a.batch), a.batch)
    problems = []
    for number, english in source.items():
        v = done.get(number)
        if not isinstance(v, str) or not v.strip(): problems.append(f'{number}: missing'); continue
        p = check(english, v)
        if p: problems.append(f'{number}: {p}')
    extra = [n for n in done if n not in source]
    if extra: problems.append(f'unknown numbers: {extra[:10]}')
    print(f'{os.path.basename(a.batch)}: {len(source)} entries, {len(done)} answered, {len(problems)} problem(s)')
    for p in problems[:40]: print('  ' + p)

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('command', choices=['stats', 'export', 'merge', 'check'])
    ap.add_argument('--batch')
    ap.add_argument('--lang'); ap.add_argument('--out'); ap.add_argument('--dir'); ap.add_argument('--only')
    ap.add_argument('--words', type=int, default=12000)
    ap.add_argument('--client', default=os.environ.get('VCO_CLIENT_PATH', ''))
    ap.add_argument('--verbose', action='store_true')
    a = ap.parse_args()
    {'stats': cmd_stats, 'export': cmd_export, 'merge': cmd_merge, 'check': cmd_check}[a.command](a)

if __name__ == '__main__':
    main()
