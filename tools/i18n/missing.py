#!/usr/bin/env python3
"""Lists the texts players saw that no translation table knows, the most frequent first (docs/i18n.md "Finding
untranslated text").

  python tools/i18n/missing.py <folder or file> ... [--top 100] [--kind text,part,...] [--json out.json]

Reads the reports of the two recorders:
  server  OPENVCO_I18N_MISSING=<folder> before the server or the tests: server-<process>.json
  client  -i18nlog <file> on the client's command line

Kinds: text (a server message), script (words in a script for a window), chat (a bot's line), shown (a text on the
client's screen, with its window), part (the untranslated part of a translated sentence, with that sentence). Numbers count
as one text. A text that got its translation since the recording is left out, so the same recording shows what remains.
"""
import argparse, collections, glob, json, os, re, sys

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
HOLE = re.compile(r'\{\d+\}')


def tables(language):
    exact, patterns = set(), []
    for folder in (os.path.join(ROOT, 'data', 'game', 'generated', 'i18n', language), os.path.join(ROOT, 'data', 'i18n', language)):
        for path in glob.glob(os.path.join(folder, '*.json')):
            if os.path.basename(path) in ('strings.json', 'clienttext.json', 'goods.json', 'provenance.json'): continue
            for key, value in json.load(open(path, encoding='utf-8')).items():
                if not isinstance(value, str) or not value: continue
                if HOLE.search(key):
                    if len(HOLE.sub('', key)) >= 6: patterns.append(re.compile('.*?'.join(re.escape(p) for p in HOLE.split(key)), re.S))
                else: exact.add(key.strip())
    return exact, patterns


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument('reports', nargs='+')
    ap.add_argument('--lang', default='de')
    ap.add_argument('--top', type=int, default=100)
    ap.add_argument('--kind', default='text,script,shown,part')
    ap.add_argument('--json')
    ap.add_argument('--all', action='store_true', help='also the texts translated since')
    a = ap.parse_args()
    files = [f for r in a.reports for f in (sorted(glob.glob(os.path.join(r, '*.json'))) if os.path.isdir(r) else [r])]
    count, sample = collections.Counter(), {}
    for path in files:
        try: report = json.load(open(path, encoding='utf-8'))
        except ValueError:
            print('not a whole report, left out:', path, file=sys.stderr)  # its process was stopped while writing
            continue
        for key, n in report.items():
            kind, text, place = (key.split('\t') + ['', ''])[:3]
            same = (kind, re.sub(r'\d+', '#', text), re.sub(r'(?<!\{)\b\d+\b(?!\})', '#', place))
            count[same] += n
            sample.setdefault(same, text)
    exact, patterns = tables(a.lang)

    def known(kind, text):
        words = text.split(' | ', 1)[1] if kind == 'script' and ' | ' in text else text
        words = words.strip()
        return words in exact or any(p.fullmatch(words) for p in patterns)

    kinds = a.kind.split(',')
    rows = [(n, *k) for k, n in count.most_common() if k[0] in kinds and (a.all or not known(k[0], sample[k]))]
    for kind in sorted({k[0] for k in count}):
        mine = [r for r in rows if r[1] == kind]
        print(f"{kind:7} {sum(1 for k in count if k[0] == kind):6} recorded, {len(mine):6} without a translation, shown {sum(r[0] for r in mine)} times")
    print()
    for n, kind, text, place in rows[:a.top]:
        print(f"{n:7} {kind:6} {text[:160]!r}" + (f"  in {place[:80]!r}" if place else ''))
    if a.json:
        with open(a.json, 'w', encoding='utf-8') as f:
            json.dump([dict(count=n, kind=kind, text=sample[(kind, text, place)], place=place) for n, kind, text, place in rows], f, ensure_ascii=False, indent=1)


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    main()
