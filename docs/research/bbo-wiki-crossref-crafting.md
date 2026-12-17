# Crafting drawings and recipes: ours vs period sources vs BBO

Cross-reference for the crafting work of 2026-12-17 (docs/audit-crafting.md section 6). Source order: the 0.70 client
data, then period sources (data/game/research-070, 2005-2009), then the BBO-Wiki notebook (BBO is a later version:
used only as corroboration, never as the source of an article), then the gear progression model (docs/gear-progression.md),
marked [estimate]. No BBO-only, timed or cash-shop article was added.

## 1. Recipes left out by the first pass

The first pass (Generator.Gameplay BuildRecipes) builds a makingitem.ini section when its product and every material
resolve to an article. 288 sections failed: 249 had no product article, 39 had unresolved materials. Each one now has a
row in `data/game/research-070/items/crafting_products_070.csv` (decision, product key, base article, props, price,
value source, confidence, material aliases, reason); the second pass (Generator.CraftingProducts070, RetryCraftRecipes)
reads it.

| | sections | result |
|---|---|---|
| enable | 90 | 89 built (50 newly in the second pass, 44 of them with a new product article; the rest were built by the first pass once other work added their articles). IDName00003657 "Secondary Antidote recipe" is built under its own key. |
| out | 117 | reasons below |
| defer (ship fittings) | 81 | 68 now built by the ship-equipment work; 13 still out (materials) |

Recipes now: 582 (532 first pass + 50 second pass). Still out: 130 (summary.json "recipes still out").

Enabled, with sources:
- Quality gun variants (High-Level / Accurate / Rapid-fire Shocking Fire Gun and Flintlock Gun): Sina 2005-04-28 item
  table (v6/items_found.csv), fandom equipment table for the Flintlock variants (period-low); price ratios of the existing
  quality variants (High-Level x2, Accurate / Rapid x1.8) [estimate].
- High-Level outfits (13: Private, Warrior, Paladin, Lord ...): Sina High-Level clothes pattern; durability x2 per
  docs/gear-progression.md [estimate where no row].
- Casual garments (4), Full Dress, Wedding Gown: new articles copying the European casual dresses; London North European
  Full Dress price 179,000 (Sina weight 95) [medium/estimate for the model].
- 29 cannons (IDName_XZB003xxx): igg-site cannons_2008_found.csv (Remote / Dispersion / Dartling stats).
- 30 sails / hawsers / anchors: material articles; price = input cost [estimate] so crafting them is no silver source.
- Secondary Healing Potion, Low-Level Recovery Potion, one more potion; Level 5 Cloth; Light Broadaxe; Flame Dragon
  Battle-axe (materials resolve; see "dragon gear" below).

Out, by reason:
- Cold Iron of Deep Sea (IDName00013024) and Eaglewood (IDName00013025) exist in the namelist but no source gives them
  stats or a source of supply: Wildwolf..Aeneas weapons (20), armour (10) and helmets (10).
- Level-N shells (N级贝壳) have no namelist article at all: intensified suits (30), labour suits (6).
- Refined (真) gear and quest weapons as materials, missing hat flans: dragon gear (29).
- 七级衣模 = Level 7 clothing pattern (IDName_CJ002137), not in our items: 4 Infantry / Navy Captain uniforms.
- Special Effect potions (8): 0.70 siege prizes (igg-site siege_prizes_found.csv 2009-02-16), not item-mall, but their
  Crystal Vessel and crop-class materials have no article and the 15-minute buffs need buff support.
- 13 ship fittings (figureheads needing Cold Iron / Eaglewood).

Material names fixed in the generator (MaterialPhrase): "Level 6 pieces of Cloth" -> Level 6 Cloth, a trailing " of",
"lelvel", "Timeber"; number words ("One hundred and thirty") read as digits. The Chinese template (window_template
makingitem.ini) wins where the English differs; the CSV aliases follow it (衣模 = clothing pattern, 帽坯 = hat flan, not
the Foundry mould; 四级布 where the English says "Level 1 Cloth").

The hand-made data/game/recipes.json had four beta placeholders (Secondary Healing Potion from Defence / Speedup Liquid
Medicine, Low-level Poison, Level 1 Anchor from an Abrader, Level 1 Sail from a sewing kit); the client's makingitem.ini
recipe of the same article now replaces a hand recipe (RecipeBook load).

Dragon gear the first pass builds (11 recipes, e.g. Green Dragon Sacred Sword, Black Dragon Fire Gun) needs a refined weapon
and a legendary one (India Glass Sword, Muramasa, Ancient Fire Gun ...). Refining is not in the server and nothing we spawn
drops the legendaries, so these recipes are listed but cannot be made yet; the test allows exactly these.

## 2. Where drawings come from

`data/game/research-070/items/drawing_sources_070.csv`: 1568 rows, 339 drawings, one row per drawing and source.

| source | ours | period | BBO |
|---|---|---|---|
| Shops | drawings sold beside their family's articles (RecipeBook.PlaceDrawings; wikihouse: Athens Blacksmith sells Cutlass / Infantry Falchion / Sax / Short Gun Drawing) | same (sfvc / IGG city pages 2007) | Tailors, Blacksmiths, Alchemists sell plain drawings (field_stock: 128 drawing rows; Explorer / Hero / Warrior / Battle / Merchant / Plutocrat suits and hats at Athens, Alexandria, Beirut Tailors); Pet Merchant foot ring / collar drawings (BBO-only, not added) |
| Quests | 97 quests give a drawing (68 added now, from 17173 2005-07 alliance tables and 0.70 task text, [medium]/[high] rows only) | 17173 alliance tables, woniu, 0.70 task.ini | 16 of the unsold sewing drawings are BBO quest rewards (corroboration only) |
| Pirates | captain ranks 1-13 (woniu captain pages (c)2008: each rank drops its rank's command sword / falchion / axe / gun drawings), 30 named bosses, battlefield flagships, navy and royal fleet leaders (52pk 2007-06-28 boss table; IGG forum tid 6824 2007-01-05) | same | not surveyed |
| Trade captains | command-weapon drawing of their rank, 15 % (seacombat.json Traffic.DrawingPercent, earlier work) | woniu | - |
| Land monsters | none added: no period source names a drawing a recipe needs for a land monster we spawn (the 0.70 instance pages list only generic "new weapon / clothes drawings (fine)") | 17173 2009-12-23 Hurricane instance bosses (later) | - |

Rates: no source gives a drawing drop rate. Estimates, on the slow side: one drawing of the list at 2 % a sunk captain ship
of that rank (not traffic), 10 % a named boss or flagship (Generator.DrawingSources070 CaptainDrawingPercent /
BossDrawingPercent; every DrawingDrops entry carries "[estimate]" in its Source).

Not wired, kept as text: 110 low-confidence quest rows; the "random level-21 Foundry weapon drawing" rewards (62403,
62408, 62608, 63008, 63203: no fixed article); Labour quests (left to the Labour quest rebuild).

## 3. Gating: which drawings must be found

Rule (RecipeBook.PlaceDrawings): a drawing sold in a shop gates its recipes; a drawing no shop sells still gates them when
a quest, a loot table or a pirate gives it ("plain drawings are sold by NPCs, high ones come from quests and pirates",
vc.woniu.com cjwt as quoted, [medium]); a drawing with no source at all gates nothing (its recipes come with the skill),
so nothing becomes uncraftable.

The unsold clothes / hat drawings (the audit counted 113; 103 by the source agent's filter):
- from 0.70 quests (9) and period quests (7): gated, the drawing is a quest reward;
- from period pirate drops (47: Infantry / Navy rank uniforms and hats, dragon armour and helmet drawings, labour suits):
  gated where the recipe is built, dropped by the captain ranks and bosses;
- period shop only (6) and BBO only (5): left as they are (sold where our 0.70 shops carry the family, else ungated);
- no evidence (29: Intensified suits, Wildwolf..Aeneas, Casual Garment ...): ungated; most of their recipes are out anyway.

After the change, at load: Alchemy 15 drawings (all sold), Foundry 114 (24 sold, 65 quest / drop, the rest ungated or
traffic), Sewing 66 (28 sold, 15 quest / drop, 23 ungated: mostly Level 1-10 Sail and Hawser drawings), Shipbuilding 75
(37 quest / drop, 38 ungated: Level 1-10 Mast / Helm, rams; client text says the craft tutor hands these out).

## 4. Bots

- Playerbots (network, OpenVCO.Bots CraftBehaviour) study every drawing in the bag once (a known one is refused and kept),
  including the client's "Task"-typed quest drawings (Ares Helmet Drawing, Low-level Poison Recipe ...). Drawings reach
  them as quest rewards and sea spoils like any player.
- Abstract bots (ActivitySimulator) buy shop drawings; a drawing only quests and pirates give turns up for 3 % of their
  looks for work [estimate], standing in for the quests and sea fights the simulation does not play.

## 5. Tests

tests/OpenVCO.Integration.Tests/CraftingDrawingsTests.cs:
- every recipe's product has item data, every material can be had (shops, nodes, crops, starter kit, quest rewards, land
  and sea loot, drawing drops, then recipes), every gated recipe's drawing can be had;
- quest drawing rewards are granted (QuestRewards.Granted for all 97; one hunt quest completed in play: the drawing reaches
  the bag);
- sea drawing drops: every target is a spawned ship or a ladder rank, every drawing a drawing article, rates are marked
  estimates, traffic is not rolled;
- learning a drawing uses one up, survives a relog, a known one is refused and kept.
CraftingAuditTests.Drawings_are_sold_beside_their_articles... accepts quest / loot / pirate drawings.
