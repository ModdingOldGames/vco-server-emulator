"""Condense the BBO-Wiki live world survey into research tables for the content generator.

Reads the BBO-Wiki notebook database (read-only; path as the first argument, default ../BBO-Wiki/data/wiki.sqlite next
to this repository) and writes, under data/game/research-070/bbo-live/:

  shop_survey.csv      zone, npc, tab, item, unit_price, readings, runs   (NPC shop slots: Equipment / Material / Item /
                       Ammunition / Sail tabs, every page)
  market_survey.csv    zone, slot, item, buy_price, price, readings, runs (port trader "Trade goods" panels)
  rebuild_survey.csv   zone, branch, ship, silver, tooltip                (Shipyard Boss rebuild previews)
  figurehead_survey.csv zone, item, silver, tooltip                       (Shipyard Boss figurehead upgrade previews)

Only names, numbers and OCR text go into the tables; screenshots stay in the notebook. BBO is a later version of the game:
the generator uses these rows as later-version evidence (docs/research/bbo-wiki-crossref-merchants-world.md).
Usage: python -I tools/analysis/bbo_wiki_survey.py [path/to/wiki.sqlite]
"""
import collections
import csv
import json
import os
import re
import sqlite3
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(REPO, 'data', 'game', 'research-070', 'bbo-live')
DB = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(REPO), 'BBO-Wiki', 'data', 'wiki.sqlite')


def key(title):
    """OCR-tolerant comparison key: case, spacing, 'lron' for 'Iron', glued level digits."""
    s = (title or '').lower().replace('lron', 'iron')
    s = re.sub(r'([a-z])(\d)', r'\1 \2', s)
    return re.sub(r'[^a-z0-9()]+', ' ', s).strip()


def best_title(counter):
    # prefer the spelling read most often, then one with spaces (OCR sometimes glues words)
    return sorted(counter.items(), key=lambda kv: (-kv[1], -kv[0].count(' '), kv[0]))[0][0]


def unit_price(prices):
    try:
        for p in json.loads(prices or '[]'):
            if str(p.get('label', '')).lower().startswith('unit price'):
                return p.get('value')
    except ValueError:
        pass
    return None


def main():
    con = sqlite3.connect('file:' + DB.replace('\\', '/') + '?mode=ro', uri=True)
    con.row_factory = sqlite3.Row
    rows = con.execute("""select run, stop, kind, tab, page, slot, item, prices, item_price, item_buy_price, silver, tooltip
                          from assistant_results where stop like '% / %' order by run, id""").fetchall()
    shop = collections.defaultdict(lambda: {'titles': collections.Counter(), 'prices': collections.Counter(), 'runs': set()})
    market = collections.defaultdict(lambda: {'titles': collections.Counter(), 'buy': collections.Counter(), 'price': collections.Counter(), 'runs': set()})
    rebuild = {}
    figure = {}
    for r in rows:
        zone, npc = r['stop'].split(' / ', 1)
        title = (r['item'] or '').strip()
        if not title or title.startswith('['):
            continue
        if r['kind'] == 'shop':
            e = shop[(zone, npc, r['tab'] or '', key(title))]
            e['titles'][title] += 1
            p = unit_price(r['prices'])
            if p:
                e['prices'][p] += 1
            e['runs'].add(r['run'])
        elif r['kind'] == 'market':
            e = market[(zone, key(title))]
            e['titles'][title] += 1
            if r['item_buy_price'] is not None:
                e['buy'][r['item_buy_price']] += 1
            if r['item_price'] is not None:
                e['price'][r['item_price']] += 1
            e['runs'].add(r['run'])
        elif r['kind'] == 'rebuild':
            rebuild[(zone, r['tab'] or '', key(title))] = (title, r['silver'], (r['tooltip'] or '').replace('\n', ' | '))
        elif r['kind'] == 'figurehead':
            figure[(zone, key(title))] = (title, r['silver'], (r['tooltip'] or '').replace('\n', ' | '))
    os.makedirs(OUT, exist_ok=True)

    def write(name, header, data):
        with open(os.path.join(OUT, name), 'w', encoding='utf-8', newline='') as f:
            w = csv.writer(f, lineterminator='\n')
            w.writerow(['# BBO-Wiki live world survey (BBO English live server, 2026-12-15..17; read-only notebook), condensed by tools/analysis/bbo_wiki_survey.py'])
            w.writerow(header)
            w.writerows(data)

    def top(c):
        return c.most_common(1)[0][0] if c else ''

    write('shop_survey.csv', ['zone', 'npc', 'tab', 'item', 'unit_price', 'readings', 'runs'],
          [[z, n, t, best_title(e['titles']), top(e['prices']), sum(e['titles'].values()), len(e['runs'])]
           for (z, n, t, _), e in sorted(shop.items())])
    write('market_survey.csv', ['zone', 'item', 'buy_price', 'price', 'readings', 'runs'],
          [[z, best_title(e['titles']), top(e['buy']), top(e['price']), sum(e['titles'].values()), len(e['runs'])]
           for (z, _), e in sorted(market.items())])
    write('rebuild_survey.csv', ['zone', 'branch', 'ship', 'silver', 'tooltip'],
          [[z, b, *v] for (z, b, _), v in sorted(rebuild.items())])
    write('figurehead_survey.csv', ['zone', 'item', 'silver', 'tooltip'],
          [[z, *v] for (z, _), v in sorted(figure.items())])
    print(len(shop), 'shop rows,', len(market), 'market rows,', len(rebuild), 'rebuild rows,', len(figure), 'figurehead rows')


if __name__ == '__main__':
    main()
