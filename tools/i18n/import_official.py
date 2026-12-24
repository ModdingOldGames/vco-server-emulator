#!/usr/bin/env python3
"""Imports the official translations that exist for the 0.70 text (docs/i18n.md, "Provenance").

  python tools/i18n/import_official.py --client <0.70 voyage folder>

zh: the original Snail/Woniu Chinese of the 0.70 client itself (GBK files beside the English: ini/window/MAPPED/
    namelist.idres, ui_template/lang/china/mapped/*.idres, ini/window_template/*.ini), keyed like the English files.
    It has the same status as the 0.70 English. No other language has official text in OpenVCO: German, French,
    Spanish and Turkish are OpenVCO's own translations (data/i18n/<lang>).

Writes data/game/generated/i18n/<lang>/:
  strings.json     namelist/TextList/ui keys -> text (the keys of generated/strings.json and the client's idres)
  (the Chinese of NpcMenuStr / task.ini / newplayertask.ini / NewTask.idres is read at run time from the user's
   install, as the English is)
  <catalogue>.json English-keyed entries of data/i18n/en/<catalogue>.json whose English is one of the official
                   texts above (quests, dialogue, names, system, client-ui ...)
  provenance.json  counts and sources
Run tools/i18n/extract.py first.
"""
import argparse, collections, json, os, re

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))

def decode(data, encoding):
    if data.startswith(b'\xef\xbb\xbf'): return data[3:].decode('utf-8', 'replace')
    if encoding == 'auto':
        try: return data.decode('utf-8')
        except UnicodeDecodeError: return data.decode('cp1252', 'replace')
    return data.decode(encoding, 'replace')

def ini(path, encoding):
    """[section] key=value -> {(section, key lower): value}; 0x03 is a space."""
    out = {}
    if not path or not os.path.exists(path): return out
    text = decode(open(path, 'rb').read().replace(b'\x03', b' '), encoding)
    section = ''
    for raw in text.split('\n'):
        line = raw.rstrip('\r')
        if not line or line[0] == ';' or line.startswith('//'): continue
        if line[0] == '[' and line.rstrip().endswith(']'): section = line.strip()[1:-1].strip(); continue
        eq = line.find('=')
        if eq <= 0: continue
        out[(section, line[:eq].strip().lower())] = line[eq + 1:].strip()
    return out

def find(root, rel):
    """Case-insensitive path lookup."""
    if not root: return None
    path = root
    for part in rel.split('/'):
        if not os.path.isdir(path): return None
        match = next((e for e in os.listdir(path) if e.lower() == part.lower()), None)
        if match is None: return None
        path = os.path.join(path, match)
    return path

def idres(root, rel, encoding):
    return {s: v for (s, k), v in ini(find(root, rel), encoding).items() if k == 'name' and s}

def clean(s): return re.sub(r'\s+', ' ', s.replace('\u0003', ' ')).strip()

def norm(s): return re.sub(r'[\s\W_]+', '', clean(s)).lower()

def has_cjk(s): return re.search(r'[㐀-鿿]', s) is not None

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--client', default=os.environ.get('VCO_CLIENT_PATH', ''))
    a = ap.parse_args()
    c = a.client
    if not os.path.isdir(os.path.join(c, 'resource')): raise SystemExit('--client must be the 0.70 voyage folder')
    en_strings = {}
    for name in ('namelist', 'TextList', 'ui'):
        en_strings.update({k: clean(v) for k, v in idres(c, f'resource/UI/lang/china/mapped/{name}.idres', 'latin-1').items()})
    en_client = clienttext(c, 'resource/ini/window', 'resource/UI/lang/china/mapped', '', 'latin-1')

    official = {}   # lang -> (strings, clienttext, source note)
    zh_strings = {}
    zh_strings.update({k: clean(v) for k, v in idres(c, 'resource/ini/window/MAPPED/namelist.idres', 'gbk').items()})
    for name in ('TextList', 'ui'):
        zh_strings.update({k: clean(v) for k, v in idres(c, f'resource/ui_template/lang/china/mapped/{name}.idres', 'gbk').items()})
    zh_strings = {k: v for k, v in zh_strings.items() if k in en_strings and v and has_cjk(v)}
    zh_client = clienttext(c, 'resource/ini/window_template', 'resource/ui_template/lang/china/mapped', '', 'gbk')
    zh_client = {k: v for k, v in zh_client.items() if k in en_client and v and has_cjk(v)}
    # the quest journal (Tasks.ini) is the source of many generated quest texts: English <-> Chinese by section/field
    zh_pairs = pairs(en_strings, zh_strings) + pairs(en_client, zh_client) + tasks_pairs(c)
    official['zh'] = (zh_strings, {}, zh_pairs, '0.70 client (Snail/Woniu original Chinese, GBK): ini/window/MAPPED/namelist.idres, '
                      'ui_template/lang/china/mapped/*.idres, ini/window_template/{NpcMenuStr,task,newplayertask,Tasks}.ini')

    en_dir = os.path.join(ROOT, 'data', 'i18n', 'en')
    catalogues = {f[:-5]: json.load(open(os.path.join(en_dir, f), encoding='utf-8')) for f in os.listdir(en_dir) if f.endswith('.json')}
    for lang, (strings, client, prs, source) in official.items():
        out = os.path.join(ROOT, 'data', 'game', 'generated', 'i18n', lang)
        os.makedirs(out, exist_ok=True)
        counts = {}
        dump(os.path.join(out, 'strings.json'), strings, source); counts['strings'] = f'{len(strings)} of {len(en_strings)} keys'
        if client:
            dump(os.path.join(out, 'clienttext.json'), client, source); counts['clienttext'] = f'{len(client)} of {len(en_client)} keys'
        by_english = collections.defaultdict(collections.Counter)
        for e, t in prs: by_english[e][t] += 1
        for name, cat in catalogues.items():
            # only content catalogues: a short UI word shares its English with item names of other meanings ("Dodge")
            hit = {k: best(by_english[k], k) for k in cat if k in by_english} if name in CONTENT else {}
            hit = {k: v for k, v in hit.items() if v}
            path = os.path.join(out, name + '.json')
            if hit: dump(path, hit, source); counts[name] = f'{len(hit)} of {len(cat)} keys'
            elif os.path.exists(path): os.remove(path)
        with open(os.path.join(out, 'provenance.json'), 'w', encoding='utf-8', newline='\n') as f:
            json.dump({'Source': source, 'Counts': counts}, f, ensure_ascii=False, indent=1); f.write('\n')
        print(lang, counts)

CONTENT = ('names', 'dialogue', 'quests')

def best(counter, english):
    """The official text of an English string: the clear majority of the keys that share it; none on a tie, and none
    where the official file kept the English words untranslated."""
    ranked = counter.most_common(2)
    if len(ranked) > 1 and ranked[0][1] == ranked[1][1]: return None
    text = ranked[0][0]
    if text == english and re.search(r'[a-z]{3,} [a-z]{3,}', english): return None
    # the official quest logs add highlight colours (\1c<n>#) the 0.70 English does not have: drop them, the text keeps
    # the English look and its markup matches the English
    if '\\1c' not in english: text = re.sub(r'\\1c\d+#', '', text)
    return text

def pairs(en, other): return [(en[k], v) for k, v in other.items() if k in en and en[k]]

def clienttext(root, ini_dir, idres_dir, suffix, encoding):
    """The keys of Core/Data/ClientText: NpcTxt..., task:N, tutorial:N, NewTask-... (idres names)."""
    out = {}
    names = {'npcmenustr': 'NpcMenuStr', 'task': 'task', 'newplayertask': 'newplayertask'}
    for base in names:
        path = find(root, f'{ini_dir}/{base}{suffix}.ini') or find(root, f'{ini_dir}/{names[base]}{suffix}.ini')
        for (s, k), v in ini(path, encoding).items():
            if base == 'npcmenustr' and k == 'fmt': out[s] = clean(v)
            elif base == 'task' and s == '' and k.isdigit(): out['task:' + k] = clean(v)
            elif base == 'newplayertask' and k == 'text' and s.isdigit(): out['tutorial:' + s] = clean(v)
    guide = find(root, f'{idres_dir}/NewTask{suffix}.idres') or find(root, f'{idres_dir}/NewTask.idres')
    for k, v in idres(root, os.path.relpath(guide, root).replace('\\', '/') if guide else '', encoding).items():
        if k.startswith('NewTask-'): out[k] = clean(v)
    return out

def tasks_pairs(c):
    en = ini(find(c, 'resource/ini/window/Tasks.ini'), 'latin-1')
    zh = ini(find(c, 'resource/ini/window_template/Tasks.ini'), 'gbk')
    out = []
    for key, value in en.items():
        z = zh.get(key)
        if z and has_cjk(z) and value: out.append((clean(value), clean(z)))
    return out

def dump(path, table, source):
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        json.dump(dict(sorted(table.items())), f, ensure_ascii=False, indent=1); f.write('\n')

if __name__ == '__main__':
    main()
