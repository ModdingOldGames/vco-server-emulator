# Gear stat progression

How equipment stats, durability, weight and prices scale with level, type and grade, worked out from the 0.70 data, the
2009 Japanese wiki and the BBO-Wiki research notebook (BBO live client; quest reward previews in
`stat-probes/equipment.csv`, shop tooltips in `wiki.sqlite`). Applied by ContentGen `Generator.GearBboWiki070` from
`data/game/research-070/items/gear_bbo_wiki_070.csv` (built by `tools/research/bbo_wiki_gear.py`). The value-by-value
comparison and every decision: [research/bbo-wiki-crossref-items.md](research/bbo-wiki-crossref-items.md).

Every applied value carries its source in `items.json` "Sources" with a confidence tag: **period source** (2009 wiki),
**BBO tooltip** (`[medium]`), or **class model** (`[estimate]`, the rules below). The handbook shows the tag.

## 1. What BBO kept from 0.70

| Check (shop gear) | Values compared | Equal |
|---|---:|---:|
| Attack, BBO tooltip vs our 0.70 itemprops | 44 | 35 (the 9 others are two articles sharing a name) |
| Defence | 108 | 104 |
| Load bonus | 16 | 16 |
| Shop price | 167 | 155 (telescopes differ) |
| BBO tooltip vs 2009 wiki (attack, level, durability, weight) | 72 | 72 |

So for **shop gear** BBO is a faithful copy of the 0.70 numbers, and BBO durability and weight can stand in where the 0.70
files lack them (0.70 itemprops carry no real durability; the server used a placeholder DFGMax 100 and weights 3 / 2 / 1).

**Quest gear** is different: BBO raised early quest rewards (a Lv 1 quest weapon has attack 26 there, the 0.70 Lv 1 shop
weapons 2-8), and the boost tapers off with level. Our quest-gear stats stay the 0.70-scale estimates
(`Generator.ItemResearch070`), with BBO as an **upper bound** only.

## 2. Durability and weight by class

| Class | Durability (DFGMax) | Weight | Evidence |
|---|---:|---:|---|
| Sword (shop) | 750 | 20 | 2009 wiki + BBO tooltips agree |
| Sword, Broad/Light variant | 1100-1125 | 20 | 2009 wiki 1100 (model x1.5 where unseen) |
| Sword, High-Level variant | 1500 | 20 | 2009 wiki (x2) |
| Falchion (shop) | 1260 | 20 | 2009 wiki + BBO; variants 1890 / 2520 |
| Axe, Gun (shop) | 630 | 20 | 2009 wiki + BBO; variants 945 / 1260 |
| Command weapons (Flame ... Black Dragon) | 2520 | 15-25 | 2009 wiki |
| Dresses, uniforms | 1260 | 10 | BBO tooltips |
| Leather, armour, battle, warrior outfits | 1890 | 10 | BBO tooltips |
| Hats, helmets (shop) | 1260 | 2 | BBO tooltips |
| Quest weapons (ZZB005) | 5000 | 20 (1 up to Lv 11) | BBO, all 104 rows agree |
| Quest outfits | 1500 | 15 | BBO |
| Quest hats | 1500 (2500 from Lv 115) | 5 | BBO |
| Quest jewellery (EspRes) | 5000 | 1 | BBO |

Variant rule: the plain article has the base value, a **Broad / Light** variant about 1.5x, a **High-Level** variant 2x,
the command weapons about 3.4x (sword) / 2x (falchion) / 4x (axe, gun). Tools (pickaxes, axes for timber) are not touched.

What it means in play: wear is 1 point per hit at a 25 % chance (`FleetRules.WearChance`), so a sword lasts about
3000 blows between repairs instead of 400; repair cost per point and the 5 % permanent loss per repair are unchanged.
Weight 20 per weapon and 10 per outfit now count properly against the 100 base load.

```mermaid
xychart-beta
    title "Durability by class (DFGMax)"
    x-axis ["Axe/Gun", "Sword", "Dress", "Hat", "Falchion", "Armour", "Quest outfit", "Command", "Quest weapon", "Jewellery"]
    y-axis "DFGMax" 0 --> 5200
    bar [630, 750, 1260, 1260, 1260, 1890, 1500, 2520, 5000, 5000]
```

## 3. Shop weapons: attack and price by level (0.70)

The four weapon types share one price ladder; attack is a plain / best-variant pair per tier.

| Level | Price | Sword | Falchion | Axe | Gun |
|---:|---:|---|---|---|---|
| 1 | 1,300 | 2-8 | 5-8 | 3-8 | 7-15 |
| 11 | 12,500 | 7-15 | 8-15 | 9-15 | 10-20 |
| 21 | 51,000 | 14-20 | 16-25 | 18-30 | 20-35 |
| 31 | 127,000 | 26-35 | 30-45 | 33-45 | 36-50 |
| 41 | 245,000 | 41-55 | 47-70 | 51-75 | 56-100 |
| 51 | 400,000 | 60-80 | 69-95 | 76-105 | 83-135 |
| 61 | 585,000 | 83-105 | 96-125 | 105-135 | 115-160 |
| 71 | 800,000 | 109-135 | 126-165 | 138-180 | 152-195 |
| 81 | 1,000,000 | 141-175 | 162-205 | 178-230 | 196-235 |
| 91 | 1,200,000 | 175-230 | 201-255 | 221-280 | 243-315 |
| 96-100 (command) | 1.8-2.8 M | 250-375 | 275-400 | 295-415 | 325-425 |

Attack grows about linearly with level (sword ~1.9 per level, gun ~2.6); price rises fast to Lv 41 and then about
linearly (+150,000-200,000 per tier). Outfits and hats follow the same shape at lower numbers (Ares armour DF 161-185 at
Lv 91, 2.7 M; Ares helmet DF 30-50, 1.35 M).

```mermaid
xychart-beta
    title "0.70 shop weapon attack (best variant) by level"
    x-axis [1, 11, 21, 31, 41, 51, 61, 71, 81, 91]
    y-axis "Attack" 0 --> 320
    line [8, 15, 20, 35, 55, 80, 105, 135, 175, 230]
    line [8, 15, 25, 45, 70, 95, 125, 165, 205, 255]
    line [8, 15, 30, 45, 75, 105, 135, 180, 230, 280]
    line [15, 20, 35, 50, 100, 135, 160, 195, 235, 315]
```
(lines: sword, falchion, axe, gun)

## 4. Quest gear: BBO values and the taper

BBO quest reward previews (median per level and grade; `stat-probes/equipment.csv`). Levels above 95 and the Lv 100/115
rows are BBO-only content and are not used.

| Level | Weapon AT | Weapon ACC | Weapon HP | Outfit DF | Hat DF | Jewellery AT / DF / HP |
|---:|---:|---:|---:|---:|---:|---|
| 1 | 26-30 | 18-19 | 93-140 | | | |
| 3 | | | | | | 5 / 7 / 224 |
| 11 | 43 | 27 | 168 | | | |
| 15 | | | | 35 | 35 | |
| 21 | 65 | 44 | 202 | | | |
| 23 | | | | | | 8 / 10 / 323 |
| 25 | | | | 52 | 52 | |
| 31 | 86 | 46 | 242 | | | |
| 35 | | | | 70 | 70 | |
| 41 | 104 | 51 | 291 | | | |
| 43 | | | | | | 11 / 16 / 407 |
| 45 | | | | 87 | 87 | |
| 51 | 122 | 63 | 349 | | | |
| 55 (Superior) | | | | 180 | 120 | |
| 61 (Superior) | 163 | 67 | 558 | | | |
| 63 (Superior) | | | | | | 16 / 22 / 586 |
| 65 | | | | 240 | 140 | |
| 71 | 192 | 84 | 670 | | | |
| 75 | | | | 300 | 160 | |
| 81 | 231 | 94 | 804 | | | |
| 83 | | | | | | 23 / 32 / 844 |
| 93-95 | | | | 420 | | 28 / 38 / 1012 |

BBO quest weapon attack divided by the best 0.70 shop weapon of the same level:

| Level | 1 | 11 | 21 | 31 | 41 | 51 | 61 | 71 | 81 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| BBO quest / best 0.70 shop axe | ~3x (6.5x vs a plain Lv 1 sword) | 2.9x | 2.2x | 1.9x | 1.4x | 1.2x | 1.2x | 1.1x | 1.0x |

The low-level ratio is the later newbie boost AGENTS.md rules out (a weapon of Lv 20 or less with attack 25+), so
the BBO numbers are not adopted for quest weapons and outfits. Where our 0.70-scale estimate is *above* BBO it comes down
to BBO (17 values: the Lv 51-81 guns, Glazed Falchion, Superior HP bonuses). Quest jewellery has no 0.70 or period source
at all, so the 24 seen pieces take the BBO stats and level (3 / 13 / 23 ... instead of our 11 / 21 / 31 ...); the 32
unseen pieces keep the 2010 forum values.

## 5. Estimating an article with no data

1. Durability and weight: the class table (section 2).
2. Shop gear stats: interpolate the 0.70 ladder of the same type (section 3); a Broad/Light variant sits at the top of the
   tier, a High-Level variant one tier up.
3. Quest gear stats: the 2012 Woniu ratios on the 0.70 ladders (`Generator.ItemResearch070`), never above the BBO value
   of the same article or level.
4. Prices: the shop ladder of the level; quest and command gear are not sold.
5. Mark the value `[estimate]` with the rule used.
