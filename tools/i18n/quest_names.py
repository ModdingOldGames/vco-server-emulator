"""Writes the names of the quests for the client (tools/sync-unity.sh): quest_names.py <client's i18n folder>

The trade route window names quests from the client's own list, in English; everything else about quests comes translated from
the server. The names are the original game's, so no key is readable: each is the hash of the name (OpenVCO.Formats.I18n
HiddenKey.Late), which the translator compares by itself. A name with an empty text has only the original Chinese, which the
client reads from the tables setup made of the player's own files (Loc.TableFiles).
"""
import hashlib, json, os, sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

def load(path):
    with open(os.path.join(ROOT, path), encoding='utf-8-sig') as f: return json.load(f)

def digest(text): return hashlib.sha256(text.encode('utf-8')).hexdigest()[:32]

def names():
    found = set()
    def walk(o):
        if isinstance(o, dict):
            if 'Giver' in o and o.get('Name'): found.add(o['Name'])
            for v in o.values(): walk(v)
        elif isinstance(o, list):
            for v in o: walk(v)
    walk(load('data/game/generated/quests.json'))
    walk(load('data/game/quests.json'))   # the first tasks, written by hand: the client's list names them too
    return sorted(found)

def main(target):
    if not os.path.isfile(os.path.join(ROOT, 'data/game/generated/quests.json')):
        print('no generated quests: the names of the quests are not written'); return
    quests = names()
    for lang in ('de', 'fr', 'es', 'tr', 'zh'):
        table = load(f'data/i18n/{lang}/quests.json')
        # a published table has the hash for its key already; C# counts UTF-16 units
        rows = {f'_l:{len(n.encode("utf-16-le")) // 2}:{digest(n)}': table.get(n) or table.get('_h:' + digest(n)) or '' for n in quests}
        with open(os.path.join(target, lang, 'quest-names.json'), 'w', encoding='utf-8', newline='\n') as f:
            f.write('{\n' + ',\n'.join(f' {json.dumps(k)}: {json.dumps(v, ensure_ascii=False)}' for k, v in sorted(rows.items())) + '\n}\n')
        print(f'{lang}: {len(rows)} quest names, {sum(1 for v in rows.values() if not v)} without a text of ours')

if __name__ == '__main__': main(sys.argv[1])
