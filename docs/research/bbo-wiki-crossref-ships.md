# BBO-Wiki cross-reference: ship stats and ship equipment

Evidence: the BBO-Wiki notebook (read-only, BBO English live server 2026-12-15..17) condensed in
`data/game/research-070/bbo-live/rebuild_survey.csv` (471 Shipyard Boss rebuild previews, 49 distinct ships) and
`figurehead_survey.csv`, and `BBO-Wiki/data/csv/field_stock.csv` (431 Shipyard Equipment / Ammunition / Sail tab
tooltips, 55 articles; Blacksmith tabs for the Telescope). Compared with ours and with the 0.70 client and the 2007-09
sources (era rule: 0.70 client > 2007-09 sources > BBO). Tags: [high] / [medium] / [bbo-live] / [estimate]. Tests:
`tests/OpenVCO.Integration.Tests/ShipStatsCrossrefTests.cs` (needs VCO_CLIENT_PATH = the 0.70 install).

## Summary

| Area | Compared | Confirmed | Changed | Estimated / open |
|---|---:|---:|---:|---|
| Ship classes tiers 1-10 (8 stats each) | 240 values | 234 | 0 (6 differences kept: period source wins) | - |
| Ship class requirements tiers 1-10 | 27 tooltips | 27 | 0 | - |
| Oar drive (adventure 9 / 10) | 2 | - | 2 added | - |
| Tier 11-12 hulls (10 ships) | 8 BBO ships | 0 | 10 ships restated (all stats), 1 class, 2 skill levels, tier-12 attribute level | 2011069 / 2011070 partly [estimate] |
| Client display of sail drives | - | - | S/SailDrive / S/Sail1Drive swapped back, S/OarDrive sent | - |
| 0.70 shipyard cannons (36) | 36 x 5 stats | 36 (WikiHouse); 7 also BBO | 0 | - |
| Crafted cannons (namelist XZB003001-030) | 30 | - | 30 added (were missing; one had copied level-1 stats) | prices of levels 6-10 [estimate] |
| Rams (10) / hooks (10) | 20 | 20 (8 also BBO) | 0 (hooks were already fixed by the research overlay) | - |
| Fire / smoke throwers (20) | 20 | 10 smoke ranges/percent | 10 fire burns, 2 smoke durations, 20 weights | - |
| Mines (50) | 50 | 50 (7 also BBO) | 0 (doc text fixed) | - |
| Ammunition (7 + Shrapnel) | 7 | 3 quality balls (BBO tooltip numbers = ours) | 0 | weights not modelled |
| Fishing nets (3) | 3 | 3 prices | weight + durability of 3 | - |
| Telescope (level 1) | 1 | - | price, durability, ship level | levels 2-9 [estimate] |
| Ship armour / figureheads | another agent's ShipFittingTables | Ship Armour L1/2/7/8, Fire Dolphin stats | - (not this agent's data) | figurehead price factor, see below |

## 1. Ships

### 1.1 BBO tooltips are increases over the starter ship (no inflation)

BBO's rebuild tooltip prints every value as an increase ("Ship Load increase 600", "Sail Dynamic increased 53").
Adding the starter ship (hull 400, sail 300, 30 sailors, 4 cannons, load 300, square sail 60, fore-and-aft 0, turning 5;
17173 初始船) gives totals that equal our `ships.json` Classes (the 17173 CN ship DB, 2005-08 [high]):
Light Raiding Ship 10 + 400 = 410 hull, 410 + 300 = 710 sail, 15 + 300 = 315 load, 20 + 30 = 50 sailors, 14 + 4 = 18
cannons, 11 + 60 = 71 square sail, 15 fore-and-aft, 2 + 5 = 7 turning: all eight = 17173 1级冒险船. Over the 30 ships of
tiers 1-10, 234 of 240 values match exactly. **No 2x factor** (unlike BBO monster HP): BBO ship numbers are usable as
0.70-era values where no period source exists.

The six differences (17173 kept, [high]; the BBO shipyard offer previews of sessions 812-819, BBO-DeepResearch
export/shipyard-models, show BBO's totals again; 2005 source kept, the owner left the choice to the main session, 2026-12-25):

| Ship (class, tier) | Field | Ours = 17173 | BBO total |
|---|---|---:|---:|
| Medium Raiding Ship (A5) | sail | 3280 | 3180 |
| Armed Fast Raiding Ship (A8) | sail | 11200 (17173 prints "1120 0") | 10200 |
| Colossal Mediterranean Oar Sailboat (A9) | cannons | 44 | 46 |
| Armoured Battleship (B10) | turning | 10 | 9 |
| Light Armed Galleon (M3) | sail | 1100 | 1000 |
| Heavy Escort Ship (B6) | cannons | 90 | 88 |

Requirements:
"Need Sea Battle / Eloquence N, Voyage M" and the fitting attribute (10 x (tier - 1)) match ours on all 27 tooltips that
show them (tier 1: BBO also prints Sea Battle 1, ours 0 = 17173, harmless).

### 1.2 Oar drive

17173 浆推进力 and BBO "Propeller Dynamic" give the oar-sail ships an oar drive: Colossal Mediterranean Oar Sailboat (A9)
25, Colossal Korean Turtle Shaped Ship (A10) 26, Minglun 15, the adventure Guardian 31. We had no oar field, so the
tier-9/10 adventure ships (fore-and-aft 0) were slower than tier 8. **Added** `Oar` to ShipClass / ShipDefinition /
ShipOut, to ships.json (A9 25, A10 26), sent as the client's S/OarDrive ("OarPower" in interface_main.ini) and added to
the drive sum of ClientSession.ShipSpeed and the population's offscreen cruise.

### 1.3 Sail drive naming (client display bug)

17173 横帆 (square sail, 60..125) is stored in ships.json `Triangular`, 纵帆 (fore-and-aft / lateen, 0..23) in `Square`
(the research passes already noted this). The client's interface_main.ini labels S/SailDrive "SquareSailPropulsion" and
S/Sail1Drive "Fore-and-AftSailPropulsion"; the server sent Square into S/SailDrive, so the ship sheet showed 13 square-sail
and 120 fore-and-aft on a tier-10 battleship. **Fixed** in ClientSession.FleetShipDetails; the JSON names stay (documented
on ShipClass).

### 1.4 Tiers 11-12 (Generator.Ships070.cs)

Before: every stat except the researched crew/cannons was tier 10 + n x the tier 9->10 step [server] (Minglun hull 26,400).
No 0.70 or period source has tier 11-12 numbers; BBO has all eight 0.70-named ships and, per 1.1, BBO = 0.70 era. Taken:

| Model | 0.70 name (key) | Class | Hull | Sail | Crew | Cannons | Load | Sq / FA / Oar | Turn | Skill | Was (hull / sail / crew / cannons) |
|---|---|---|---:|---:|---:|---:|---:|---|---:|---|---|
| 2011061 | Minglun double mast gunboat (CM0404) | battle | 70000 | 20000 | 530 | 154 | 1800 | 110/0/15 | 10 | 105 | 26400 / 23700 / 420 / 158 |
| 2011062 | Armored Multi Mast Raiding Ship (CM0405) | adventure | 48200 | 48100 | 780 | 94 | 1800 | 145/30/0 | 10 | 100 | 10920 / 26570 / 590 / 72 |
| 2011063 | Ocean Multi Mast Trade Ship (CM0406) | merchant | 48200 | 17300 | 280 | 64 | 3300 | 125/0/0 | 5 | 105 | 21600 / 16000 / 220 / 28 |
| 2011064 | Royal Multi Mast Armor Ship (CM0414) | battle, prof 1 | 119030 | 42100 | 490 | 190 | 1650 | 110/15/0 | 10 | 115 | 30600 / 28900 / 510 / 172 |
| 2011065 | Guardian Multi Mast Vessel (CM0415) | **adventure** (was battle), prof 2 | 75920 | 75820 | 880 | 104 | 1800 | 146/0/31 | 11 | 115 | 30600 / 28900 / 510 / 172 |
| 2011066 | Multi Mast Ghost Ship (CM0416) | adventure, prof 3 | 86030 | 69050 | 830 | 134 | 1800 | 145/30/0 | 11 | 115 | 13340 / 32510 / 690 / 86 |
| 2011067 | Royal Multi Mast Armor Ship (CM0417) | adventure, prof 4 | 61050 | 96060 | 580 | 74 | 1900 | 147/32/0 | 12 | 115 | 13340 / 32510 / 690 / 86 |
| 2011068 | Guardian Multi Mast Vessel (CM0418) | merchant, prof 5 | 100900 | 34000 | 300 | 54 | 3600 | 110/0/0 | 7 | 115 | 26100 / 19600 / 840 / 54 |
| 2011069 | (no 0.70 name) "Poseidon Merchant Ship" | merchant | 100900 | 34000 | 850 | 48 | 3600 | 110/0/0 | 7 | 110 | 26100 / 19600 / 850 / 48 |
| 2011070 | Caraoelle Sailboat (CM0420) | adventure | 74330 | 80310 | 820 | 50 | 1830 | 146/21/10 | 11 | 110 | 13340 / 32510 / 820 / 50 |

- Name pairs: the 0.70 namelist has two "Royal Multi Mast Armor Ship" (CM0414/0417) and two "Guardian Multi Mast Vessel"
  (CM0415/0418); BBO has the same pairs and tells them apart by the fitting requirement (Military Equipment 100 = battle,
  Maneuverability 100 = adventure, Structure 100 = merchant). CM0414 battle, CM0417 adventure, CM0418 merchant (our class
  already said so). CM0415 then is the adventure Guardian: **class changed** battle -> adventure (sailor cap 880 fits the
  research's "boarding vessel, max sailor cap").
- 2011068: the research gave it the July 2009 CN "Apollo" crew 840 / 54 cannons, but the 0.70 namelist calls CM0418 a
  Guardian: the BBO merchant Guardian's values replace them (cannons 54 happen to agree); skill 110 -> 115 like the other
  flagships. 2011069 / 2011070 keep the research crew and cannons [high]; their other values are the BBO tier-12 merchant
  Guardian (2011069) and the mean of the three BBO tier-12 adventure ships (2011070) [estimate].
- Skill levels: research bands (tier 11 100-105, tier 12 115-120). BBO's Minglun (Sea Battle / Voyage / Eloquence 105)
  and Ocean (Eloquence / Voyage 105) are inside the band: taken. Not taken (outside the band): Armored Raiding Ship Sea
  Battle 60 / Voyage 60, tier-12 pairs (SB 120 / V 100, 110/110, 105/115, 100/120, Eloquence 120 / Voyage 100).
- Tier-12 rebuild attribute level 110 [server] -> **100** (BBO: main attribute 100, the other two 61). The "other two 61"
  is not modelled (mechanics note below).
- BBO-only ships (Apollo Escort Ship, Poseidon Interceptor, Ares' Battleship, 7-Seas Cruiser, Raging Boreas, Robert Lee,
  Grant, Changyuan, Weiyuan; levels 13-16) stay out.
- Ocean Multi Mast Trade Ship prints no turning line (increase 0): turning 5 [bbo-live].

Monotonic checks (test): tiers 1-10 never fall in any stat within a class; tier 11 is above tier 10 in hull, sail, crew,
cannons and load; every tier-12 ship is above the tier-11 ship of its class in hull and sail. (Tier 11-12 turning, crew and
load are not monotonic in BBO and are not asserted.)

## 2. Ship equipment

### 2.1 Cannons

The 36 shipyard cannons (seanpcs.json Cannons: Cannon, Light..Dictator Cannon / Howitzer / Quick Firer / Buckshot) equal
WikiHouse ShipItem/Cannon (IGG English, 2007) [high] in attack, range, arc, reload and weight: all confirmed. Prices are
the 0.70 ladder 50..45,000 (2007 Tortuga page for levels 7-10 [medium]); BBO yards quote the same for Cannon 50, Light
Howitzer / Light Quick Firer 400, Victory Cannon 18,000, Hurricane Cannon 25,000, and their tooltips (attack, loading time,
weight 3) agree.

**Crafted cannon series (added, 30)**: the 0.70 namelist has three crafted series with drawings (IDName_XZB003001-030 /
IDName_XDJ001119-148): Forging/Light/.../Dictator **Cannon**, **Buckshot Cannon** and **Dartling Cannon**. WikiHouse lists them
as Remote Cannon / Dispersion shots / Dartling Cannon; BBO sells them under the 0.70 names and its tooltips (Forging Cannon
attack 11 load 9,000 ms weight 5; Light..Thunder Buckshot 12..15 load 6,000; Dartling 5..9 load 3,000; usage requirement
Cannon Fight = level) match WikiHouse level for level. Only IDName_XZB003002 existed, as a "quality variant of Cannon"
copy (attack 10, range 150, arc 90, 5 s, weight 3, level 1 [low]): wrong. Now (seanpcs.json + itemprops.json + items.json):
The long Cannon series fires a faster ball (BallSpeed 64..91, 60 x sqrt(range / 195) [server]): at the yards' 60 a range of
350-450 lies beyond the ballistic reach (about 369 from the gun port) and 325 needs a 30 degree lob, so each level keeps the
15-16 degree flat aim of the 195-range yard guns (Ballistics, StormRulesTests).

| Series | Attack | Range | Arc | Reload | Weight | Model [estimate] |
|---|---|---|---:|---:|---:|---|
| Cannon (XZB003001-010) | 11..19, 21 | 225 + 25 a level (450) | 45 | 9 s | 5 | 2500004 (the client's unused 4th cannon model) |
| Buckshot Cannon (011-020) | 11..19, 21 | 175 + 10 a level (265) | 160 | 6 s | 5 | 2500003 |
| Dartling Cannon (021-030) | 5..13, 15 | 175 | 90 | 3 s | 5 | 2500006 (the client's unused 6th model) |

Prices: BBO 200 / 1,000 / 5,000 / 10,000 / 50,000 for levels 1-5 of each series [bbo-live]; levels 6-10 88,000 /
132,000 / 184,000 / 257,000 / 331,000 = the level-5 price scaled by the shipyard ladder [estimate]. Not sold at yards
(crafted; Sold false). Not added (no stats in any source): Huge Neptune / Huge Ares Cannon, Handtailor Howitzer /
Canister / Quick Firer (XZB003031-035), the later Neptune / Ares series (XZB003036-041), Mortar, Nereus Cannon.

### 2.2 Rams and grappling hooks

Rams: power 20..40, durability 650..32,500, weight 50 (WikiHouse [high]); BBO Ram, Wood Ram, Titan Ram, Thunder Ram
identical including prices 50 / 400 / 18,000 / 25,000. Hooks: durability 300 a level, weight 50, distance 10 (WikiHouse +
woniu overlay already in the generated items); BBO Grappling Hook 300, Iron 600, Ballista 2,100, Lightning Spike 2,400 and
prices identical. Confirmed. (Generator.ShipArms' own fallback text still says "range 20+2L [low]"; the research overlay
replaces it.)

### 2.3 Throwers and mines (Data/SeaWeapons.cs)

- Greek Fire Thrower burn per second: was 33/68/120/195/290/405/535/680/835/1002 [research medium]; **now** WikiHouse
  35/51/75/108/153/219/339/495/714/1002 [high] (52pk prints 33 for level 1).
- Smoke Thrower duration: WikiHouse 20..34 s in 2 s steps, then **37 and 40** at levels 9-10 (was 36 / 38).
- Thrower weight 20 -> **50** (WikiHouse, like the hooks).
- Mines: damage 41..1286 and prices 420/720/990/1260/1500/1830/2130/2430/2880/3300 (WikiHouse) — BBO Mechanical mines Medium
  720, Heavy 990, Bilow 1260 (damage 148), Thunder 1500, Shaken 1830, Yasha 2130, Neptune 3300 identical. Confirmed; the
  docs/sea-combat.md "420 + 320 a level" text was wrong and is fixed. Weight: WikiHouse 10 (kept), BBO 1.
- BBO also sells a level-11 "Thunder" mine (2,500 damage, 20,000): no 0.70 article.

### 2.4 Ammunition

Quality Armor Piercing / Canister / Chain Canister Ball: BBO tooltip hull / sailor / sail factors 2.8/0.01/0.4,
0.4/0.1/0.4, 0.4/0.01/2.8 = ours; prices 3 / 10 / 20 = ours. Confirmed. Weights: WikiHouse 0.05 (quality 0.10), BBO 0.02
(0.01): the server has no ammunition weight; not changed.

### 2.5 Fishing nets, telescope, compass

- Nets (itemprops.json): Inferior / Fishing Net / High-level: prices 600 / 17,000 / 70,000 = 17173 tool tiers = BBO
  (confirmed). Weight 1 -> **5**, durability 200 / 500 / 1,000 [no source] -> **250 / 350 / 500** [bbo-live]. BBO levels 1 / 4 / 7
  and "Fishing 1": our GatherLevelMax 3 / 7 / 0 already gates them; Level fields left at 1.
- Telescope (IDName00004798): BBO blacksmiths: 300 silver, durability 30, ship level 2, Maneuverability 11, "Gear
  Position: Assistance" (the captain's own auxiliary cell, as for vessels and sewing kits; this note said the ship's until
  2026-12-27, wrongly). Price 1,000 [estimate] -> **300**, durability **30**, NeedShipLevel **2** [bbo-live]. The other eight telescopes
  had 4,000..81,000 (1,000 x n^2) [estimate]; 0.70 has no price for them, so they take the BBO blacksmith prices
  (shop_survey.csv, 33 smiths each): Pilot **1,000**, Guerrilla **2,900**, Look Over **6,900**, Nightingale **21,800**,
  Dawn **34,500**, Dark Pupil **51,400**, Starry Night **73,100** [bbo-live]; High Wind (level 5)
  **12,700** [bbo-live] (the survey writes it "High wind"; it stood at 13,000 [estimate] until 2026-12-25).
- Golden Compasses (IDName00004404): 0.70 suspend text "+50 % odds to succeed in exploring" (no numbers to set).

### 2.6 Ship armour and figureheads (another agent's ShipFittingTables)

Checked only: BBO Ship Armour L1 (6/5, 1,385, 1,300), Light L2 (10/8, 1,980, 12,500), Alloy L7 (65/52, 10,600, 585,000),
Heavy L8 (95/76, 15,300, 800,000) = the table. Fire Dolphin Figurehead stats (hull 80, sail 90, sailors 7, cannons 2,
burn 8, smoke 12, storm 10, weight 40, ship level 2) = the table; but BBO sells it for 3,784 (4,204 with tax) where the table
has 37,836: exactly one tenth. The Swordfish row (4,042) is close to BBO's Dolphin price; the table's price column may be
shifted or x10 — for the figurehead agent to check. Navigation Star (IDName00004771, in the 0.70 namelist; BBO: bound
figurehead, level 4, hull/sail 500, load 300, sails +1/+1, sailors 10, cannons 10, turning 5, resist 16/16/50) has no
article in our data.

## 3. Mechanics the item-mechanics agent may need (data is in place; not implemented here)

- Cannon usage requirement "Cannon Fight N" (BBO tooltips; WikiHouse need_stunt) on every cannon; rams "Ramming N" and
  hooks "Grappling N" are already enforced (ShipEquipmentTests).
- Mechanical Hook series (IDName00003594-3603: slows the target about 4-6 s, distance 10 + 3 a level) and Tracer Thrower
  series (IDName00003624-3633: own cannon hit +10..20 % for 20..40 s): not served.
- Quality balls: BBO tooltip "Damage Radius 10M" (splash around the hit ship).
- Mines are merchant-ship equipment ("Level N Merchant ship", WikiHouse); attach / trigger distance per level (Mechanical
  10..19, Sticky 20..40). We use a Sea Battle level and twice the radius [server].
- Tier-12 ships: the two secondary attributes at 61 (fitting requirement), not only the main attribute 100.
- Telescopes: done 2026-12-27, ship level and Maneuverability of all nine (itemprops.json NeedShipLevel / NeedShipMove).
  High Wind 6 / 51 was read 10 times itself, it is not derived from the row.

## 4. Files

data/game/ships.json (Oar), data/game/seanpcs.json (30 crafted cannons), data/game/itemprops.json (crafted cannons, nets,
telescope), data/game/items.json (prices), tools/OpenVCO.ContentGen/Generator.Ships070.cs (tier 11-12), Generator.Ships.cs
(ShipOut.Oar), src/VoyageCentury.Core/Data/ShipCatalog.cs (Oar, field docs), Data/SeaWeapons.cs (throwers),
Sessions/ClientSession.Fleet.cs (S/SailDrive / S/Sail1Drive / S/OarDrive), ClientSession.Scene.cs and
Population/ActivitySimulator.cs (oar in the drive sum), docs/sea-combat.md, tests ShipStatsCrossrefTests (new),
Gaps070Tests (2011068), SeaBalanceTests (crafted 45-degree arc).
