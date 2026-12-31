#!/usr/bin/env python3
"""BBO live measurements on merchants, wear, repair and crafting -> data/game/research-070/bbo/bbo_*_1229.csv.

  python tools/research/bbo_econ_1229.py <checkpoint.sqlite>

Reads a finished checkpoint copy (read only, immutable) of the BBO research log; no BBO text, name of a player or file
is written, only article keys, numbers and how often each was seen. docs/research/bbo-deep/econ.md has the conclusions.
"""
import csv, collections, json, os, sqlite3, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
GAME = os.path.join(ROOT, 'data', 'game')
OUT = os.path.join(GAME, 'research-070', 'bbo')
db = sqlite3.connect('file:' + sys.argv[1].replace(os.sep, '/') + '?mode=ro&immutable=1', uri=True)


def load(name):
    with open(os.path.join(GAME, name), encoding='utf-8-sig') as f:
        return json.load(f)


items, hand = load('generated/items.json'), load('items.json')
names = load('generated/strings.json')['Strings']
goods = {**items['Goods'], **hand.get('Goods', {})}
props = {}
for part in (items['ItemProps'], load('itemprops.json'), items['ItemPropsResearch']):
    for key, values in part.items():
        if isinstance(values, dict):
            props.setdefault(key, {}).update(values)
own = lambda key: names.get(key, '').strip()
price = lambda key: (goods.get(key) or {}).get('Price')
trade = lambda key: props.get(key, {}).get('ItemType') == 14


def write(name, header, rows):
    with open(os.path.join(OUT, name), 'w', encoding='utf-8', newline='') as f:
        w = csv.writer(f, lineterminator='\n')
        w.writerow(header)
        w.writerows(rows)
    print(name, len(rows))


# what merchants ask (trade goods have their own table: bbo_trade_sales, bbo_trader_stock)
rows = []
for key, low, high, places, seen, bought in db.execute('''select item_key,min(unit_price),max(unit_price),count(distinct scene),
        count(*),sum(status like 'conf%') from merchant_ledger where side='buy' and unit_price>0 group by 1 order by 1'''):
    if key in goods and own(key) and not trade(key):
        ours = price(key)
        rows.append([key, own(key), low, high, ours, 'yes' if low == high == ours else 'no', places, seen, bought])
write('bbo_merchant_prices_1229.csv', ['item_key', 'name', 'bbo_low', 'bbo_high', 'our_base_price', 'same', 'bbo_scenes', 'readings', 'bought'], rows)

# what merchants pay for a whole piece, and that a worn one is paid by its share of durability
full, worn = {}, collections.defaultdict(lambda: [0, 0, 1.0])
piece = db.execute('''select item_key,unit_price,durability,maximum,count(*),sum(status like 'conf%') from condition_prices
    where side='sell' and unit_price>0 group by 1,2,3,4''').fetchall()
conditioned = {r[0] for r in piece}
for key, unit, now, most, seen, sold in piece:
    if now == most:
        full.setdefault(key, [unit, 0, 0])
        full[key][1] += seen
        full[key][2] += sold
for key, unit, now, most, seen, sold in piece:
    if key in full and now < most:
        entry = worn[key]
        entry[0] += seen
        entry[1] += seen if abs(full[key][0] * now / most - unit) <= 1 else 0
        entry[2] = min(entry[2], now / most)
for key, low, high, seen, sold in db.execute('''select item_key,min(unit_price),max(unit_price),count(*),sum(status like 'conf%')
        from merchant_ledger where side='sell' and unit_price>0 group by 1''').fetchall():
    if key not in conditioned and low == high:
        full[key] = [low, seen, sold]
rows = []
for key, (unit, seen, sold) in sorted(full.items()):
    if key in goods and own(key) and not trade(key):
        w = worn.get(key)
        rows.append([key, own(key), unit, price(key), (price(key) or 0) // 2, seen, sold,
                     w[0] if w else 0, w[1] if w else 0, round(w[2], 3) if w else ''])
write('bbo_buyback_1229.csv', ['item_key', 'name', 'bbo_pays_whole', 'our_base_price', 'half_our_base_price', 'offers', 'sold', 'worn_offers',
                               'worn_offers_paid_by_share', 'lowest_share_seen'], rows)

# repairs at a merchant: durability before and after, the maximum lost, the silver
rows = []
for key, silver, event in db.execute('''select item_key,-money_delta,item_event from merchant_ledger where side='repair'
        and status like 'conf%' and item_event is not null order by event''').fetchall():
    body, scene = db.execute('select d.body,e.scene from events e join facts d on d.id=e.detail where e.id=?', (event,)).fetchone()
    data = json.loads(body)
    before = data.get('before') or {}
    after = json.loads(db.execute('select body from facts where id=?', (data['item'],)).fetchone()[0])
    if 'DFG' not in before:
        continue
    top = before.get('DFGMax', after['DFGMax'])
    rows.append([key, own(key), before['DFG'], top, after['DFGMax'], top - before['DFG'], top - after['DFGMax'], silver])
write('bbo_repairs_1229.csv', ['item_key', 'name', 'durability_before', 'maximum_before', 'maximum_after', 'points_missing', 'maximum_lost', 'silver'], rows)

# success of making things, by craft skill
rows = [[key, own(key), *rest] for key, *rest in db.execute('''select subject,skill,skill_level,sum(successes),sum(failures),
    sum(durability_used),sum(wear_observations) from craft_rates group by 1,2,3 having sum(successes)+sum(failures)>0 order by 2,1,3''')]
write('bbo_craft_success_1229.csv', ['item_key', 'name', 'craft', 'skill_level', 'success', 'failed', 'tool_wear', 'tool_wear_readings'], rows)

# wear of the gathering tools per stroke
rows = [[key, own(key), wear, seen] for key, wear, seen in db.execute('select key,observed_wear,count(*) from gathering_wear group by 1,2 order by 1,2')]
write('bbo_tool_wear_1229.csv', ['item_key', 'name', 'points_per_stroke', 'strokes'], rows)
