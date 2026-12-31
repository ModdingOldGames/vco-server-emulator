---
id: gathering
title: Gathering
category: Economy
order: 150
related: [guide:crafting, guide:trading, guide:skills, skill:SKILL_MINING, skill:SKILL_LUMBER, skill:SKILL_PLANTING, skill:SKILL_HALIEUTICS]
summary: Mine ore, fell timber, fish from your ship and grow plants in the suburbs; tools, districts, success chance, work EXP and stunts.
---

# Gathering

Four skills gather raw materials: [[skill:SKILL_MINING|Mining]] (ore), [[skill:SKILL_LUMBER|Timber-felling]] (logs),
[[skill:SKILL_HALIEUTICS|Fishing]] (fish and sea finds) and [[skill:SKILL_PLANTING|Planting]] (seeds, herbs and crops).
Their materials feed the crafts (see [[guide:crafting|Crafting]]) and sell to other players.

## Getting started

1. Learn the skill from a Skill Tutor (in Athens: [[npc:100|Skill Tutor]]) for 1,000 silver *(BBO; 0.70 charged
   5,000)*.
2. The tutor hands you the basic tool if you have none: [[item:IDName00003397|Inferior Pickaxe]],
   [[item:IDName00003400|Inferior Timber-felling Axe]], [[item:IDName00003403|Inferior Hoe]] or
   [[item:IDName00003395|Inferior Fishing Net]]. Mining, Timber-felling and Planting also give their **study stunt** at
   level 1 (Ore Study, Log Study, Botany Study).
3. Wear the pickaxe, axe or hoe in your **weapon hand**. The fishing net belongs to your ship (below).
4. Go to a district outside town (Athens Suburb, [[scene:1024999|Athens Suburb]], has timber, ore and wild plants) and
   click an ore heap, a tree or a plant. You walk over and keep working until you move, do something else, or run out
   of SP, bag room or tool.

On the minimap and the big map (**Ctrl+M**) plants and crops are round green dots; ore, stone and timber are grey diamonds. Rest the
mouse on one to read its name.

![A Mining District in the Athens Suburb](shot:gathering-mining.png)

## Rules

<!-- gen:gathering-rules -->
| Rule | Value |
|---|---|
| Time between attempts | 12 s (picking wild plants and sowing 2.5 s) |
| SP per attempt | 4 |
| Tool wear per attempt | 1 durability |
| Skill levels per material level | 10 |
| Success at the lowest skill for a material | 60% |
| Success per skill level above that | +4% |
| Least success (felling, mining) | 80% |
| Sowing and picking wild plants | 100% |
| Best success | 97% |
| Ore and log grades | opened by Ore Study / Lumber Study alone |
| A failed attempt | no work EXP |
<!-- /gen -->

Each attempt costs SP and wears the tool by 1 point. When your SP run out you must rest. Gathering tools cannot be
repaired; a tool stops working at 1 durability, so buy a new one in time.

### What you can gather

Every district gives materials of a few **levels**. Each attempt draws one of them at random (with three levels, the
lowest comes 60% of the time, the next 30%, the highest 10%). You can take a material of level L only if:

- for ore and logs, your study stunt (Ore Study, Log Study) is at least L: the study alone opens the level, as on the
  live BBO server (fishing has no study stunt: there your skill must be at least 1 + (L - 1) x 10), and
- your tool reaches that level (Inferior tools 1-3, plain tools 1-7, High-level tools all).

If the draw is a material you cannot take yet, the attempt is spent with "Your collection level is too low, and you are
not able to collect any advanced resources.": so work in districts that match your level.

**Success chance** = 60% + 4% x (skill - (1 + (L - 1) x 10)), at most 97%, but never under 80% for felling and
mining (both limits as measured on BBO) and always 100% for picking wild plants.

<!-- gen:gathering-chance -->
| Material level | Skill needed | Ore/Log Study level | Tool | Success at that skill | 5 levels higher | Skill for 97% |
|---|---|---|---|---|---|---|
| 1 | 1 | 1 | any | 80% | 80% | 11 |
| 2 | 7 | 2 | any | 80% | 80% | 21 |
| 3 | 13 | 3 | any | 80% | 80% | 31 |
| 4 | 19 | 4 | plain or High-level | 80% | 80% | 41 |
| 5 | 25 | 5 | plain or High-level | 80% | 80% | 51 |
| 6 | 31 | 6 | plain or High-level | 80% | 80% | 61 |
| 7 | 37 | 7 | plain or High-level | 80% | 80% | 71 |
| 8 | 43 | 8 | High-level | 80% | 80% | 81 |
| 9 | 49 | 9 | High-level | 80% | 80% | 91 |
| 10 | 55 | 10 | High-level | 80% | 80% | 101 |
<!-- /gen -->

### Work EXP

A successful attempt gives the work EXP of the material's level; a failure gives none (as on BBO).

<!-- gen:gathering-work-exp -->
| Material level | EXP on success | EXP on failure |
|---|---|---|
| 1 | 792 | 0 |
| 2 | 1,781 | 0 |
| 3 | 2,854 | 0 |
| 4 | 3,929 | 0 |
| 5 | 5,004 | 0 |
| 6 | 6,052 | 0 |
| 7 | 7,017 | 0 |
| 8 | 7,921 | 0 |
| 9 | 8,789 | 0 |
| 10 | 9,618 | 0 |
| 11 | 10,447 | 0 |
<!-- /gen -->

## Tools

<!-- gen:gathering-tools -->
| Skill | Tool | Levels | Skill to use | Durability | Price | Sold by |
|---|---|---|---|---|---|---|
| Timber-felling | [[item:IDName00003400\|Inferior Timber-felling Axe]] | 1-3 | 1 | 200 | 80 | Blacksmith, Weapon Merchant |
| Timber-felling | [[item:IDName00003401\|Timber Felling Axe]] | 1-7 | 31 | 500 | 17,000 | Blacksmith, Weapon Merchant |
| Timber-felling | [[item:IDName00003402\|High-level Timber-Felling Axe]] | all | 61 | 1,000 | 70,000 | Blacksmith, General Merchant, Weapon Merchant |
| Mining | [[item:IDName00003397\|Inferior Pickaxe]] | 1-3 | 1 | 250 | 600 | Blacksmith, Weapon Merchant |
| Mining | [[item:IDName00003398\|Pickaxe]] | 1-7 | 31 | 500 | 17,000 | Blacksmith, Weapon Merchant |
| Mining | [[item:IDName00003399\|High-level Pickaxe]] | all | 61 | 1,000 | 70,000 | Blacksmith, General Merchant, Weapon Merchant |
| Fishing | [[item:IDName00003395\|Inferior Fishing Net]] | 1-3 | 1 | 250 | 600 | Shipyard |
| Fishing | [[item:S/Fishnet\|Fishing Net]] | 1-7 | 1 | 350 | 17,000 | Shipyard |
| Fishing | [[item:IDName00003396\|High-level Fishing Net]] | all | 1 | 500 | 70,000 | Shipyard |
| Planting | [[item:IDName00003403\|Inferior Hoe]] | 1-3 | 1 | 2,000 | 80 | Blacksmith, Weapon Merchant |
| Planting | [[item:IDName00003404\|Hoe]] | 1-7 | 31 | 5,000 | 17,000 | Blacksmith, Weapon Merchant |
| Planting | [[item:IDName00003405\|High-Level Hoe]] | all | 71 | 10,000 | 70,000 | Blacksmith, General Merchant, Weapon Merchant |
<!-- /gen -->

## Mining and timber-felling

Mining and timber districts lie mostly in the suburbs, islands and wilds; a few towns have trees too. Ore heaps and
trees are marked by their district's name. Raw ore and logs can be refined by the same skills (3 ore into 1 metal, 3 logs into 1 timber; see
[[guide:crafting|Crafting]]).

<!-- gen:gathering-districts -->
| Place | Timber (levels) | Ore (levels) | Wild plants |
|---|---|---|---|
| [[scene:1032001\|Alexander City]] | 1-3 |  |  |
| [[scene:1032999\|Alexander Suburb]] | 1-3 | 1-3 | Langdu, Catnip, Jute |
| [[scene:1034999\|Algiers Suburb]] | 2-4 | 1-3 |  |
| [[scene:1024001\|Athens City]] | 1-3 |  |  |
| [[scene:1024999\|Athens Suburb]] | 1-3 | 1-3 | Linen, Catnip, Jute |
| [[scene:1016001\|Barcelona City]] | 2-4 |  |  |
| [[scene:1016999\|Barcelona Suburb]] | 2-4 | 1-3 |  |
| [[scene:1047999\|Basra Suburb]] | 7-9 | 6-8 |  |
| [[scene:1058001\|Beijing City]] | 6-8 |  |  |
| [[scene:1058999\|Beijing Suburb]] | 6-8 | 7-9 | Ramie, Notoginseng, Reishi, Graceful Jessamine Herb |
| [[scene:1030001\|Beirut City]] | 1-3 |  |  |
| [[scene:1030002\|Beirut Port]] | 1-3 |  |  |
| [[scene:1030999\|Beirut Suburb]] | 1-3 | 1-3 |  |
| [[scene:1048999\|Bombay Suburb]] | 7-9 | 6-8 |  |
| [[scene:1041999\|Cape Town Suburb]] | 5-7 | 6-8 |  |
| [[scene:1601022\|Cliff valley]] | 10 |  |  |
| [[scene:1040999\|Congo Jungle]] | 8-10 |  |  |
| [[scene:1504999\|Corsica Inland]] | 1-3 | 2-4 |  |
| [[scene:1505002\|Crete Dock]] | 3-5 | 3-5 |  |
| [[scene:1506001\|Cyprus Island]] | 1-3 | 1-3 |  |
| [[scene:1509002\|Faial Beach]] | 5-7 |  |  |
| [[scene:1509001\|Faial Inland]] | 5-7 | 4-6 |  |
| [[scene:1018001\|Genoa City]] | 1-3 |  |  |
| [[scene:1018999\|Genoa Suburb]] | 1-3 | 2-4 |  |
| [[scene:1003001\|Hamburg City]] | 3-5 |  |  |
| [[scene:1003999\|Hamburg Suburb]] | 3-5 | 2-4 | Coffee, Chamomile |
| [[scene:1601020\|Hurricane Island Beach]] |  | 10 |  |
| [[scene:1026001\|Istanbul City]] | 1-3 |  |  |
| [[scene:1026999\|Istanbul Suburb]] | 1-3 | 1-3 | Mystic Fruit, Rosemary, Thymus vulgaris |
| [[scene:1059999\|Jejudo Suburb]] | 6-8 | 7-9 |  |
| [[scene:1059001\|Jejudo Village]] | 6-8 |  |  |
| [[scene:1037001\|Las Palmas City]] | 3-5 |  |  |
| [[scene:1037999\|Las Palmas Suburb]] | 3-5 | 4-6 |  |
| [[scene:1507001\|Lemnos Isle]] | 1-3 | 2-4 |  |
| [[scene:1011001\|Lisbon City]] | 3-5 |  |  |
| [[scene:1011999\|Lisbon Suburb]] | 3-5 | 4-6 |  |
| [[scene:1007001\|London City]] | 3-5 |  |  |
| [[scene:1007999\|London Suburb]] | 3-5 | 2-4 | Linen, Cotton |
| [[scene:1503001\|Madagascar]] | 7-9 | 8-10 |  |
| [[scene:1036001\|Madeira City]] | 4-6 |  |  |
| [[scene:1036999\|Madeira Suburb]] | 4-6 | 3-5 |  |
| [[scene:1508018\|Mallorca Caves]] |  | 3-5 |  |
| [[scene:1508011\|Mallorca Inland]] | 1-3 | 2-4 |  |
| [[scene:1043999\|Mogadishu Suburb]] | 6-8 | 7-9 | Cotton, Kendyr |
| [[scene:1001001\|Oslo City]] | 3-5 |  |  |
| [[scene:1001999\|Oslo Suburb]] | 3-5 | 2-4 | Linen, Sisal Hemp |
| [[scene:1004999\|Reykjavik Suburb]] | 3-5 | 4-6 | Pure White Lotus |
| [[scene:1509011\|Santa Maria Island]] | 5-7 | 4-7 |  |
| [[scene:1501001\|Sardinia]] | 2-4 | 3-5 |  |
| [[scene:1051999\|Semarang Suburb]] | 7-9 | 6-8 | Ginseng, Reishi, Bloodthirsty Flower, Crinum Lily |
| [[scene:1012001\|Seville City]] | 4-6 |  |  |
| [[scene:1012999\|Seville Suburb]] | 4-6 | 3-5 |  |
| [[scene:1508008\|Sicily Caves]] |  | 3-5 |  |
| [[scene:1508001\|Sicily Island Inland]] | 1-3 | 2-4 |  |
| [[scene:1035001\|Stockholm City]] | 4-6 |  |  |
| [[scene:1035999\|Stockholm Suburb]] | 4-6 | 3-5 |  |
| [[scene:1510001\|Taiwan Island]] | 6-8 | 5-7 |  |
| [[scene:1502001\|Thassos Island]] | 2-4 | 1-3 |  |
| [[scene:1033001\|Tripoli City]] | 1-3 |  |  |
| [[scene:1033999\|Tripoli Suburb]] | 1-3 | 1-3 |  |
| [[scene:1060999\|Ulleung Suburb]] | 7-9 | 6-8 |  |
| [[scene:1060001\|Ulleung Village]] | 7-9 |  |  |
| [[scene:1022999\|Venice Suburb]] | 1-3 | 1-3 |  |
<!-- /gen -->

## Fishing

Fishing is done from your ship in the offshore waters around the ports.

- Buy a net from a **Shipyard Boss** (in Athens: [[npc:121|Shipyard Boss]]). Every shipyard sells the Inferior
  net; the Fishing Net is sold where the yard builds level 4 ships and up, the High-level net where it builds level 8
  and up *(est.)*.
- Fit the net in port: right-click it in your bag (or drop it on the ship window's net cell). A net carried in the
  bag also works.
- Sail into offshore waters, stop and use **Fish** in the Command window (Ctrl+A) under At Sea, or drag it onto your
  sea bar; the Harvest script (the script menu on the minimap frame) fishes too. The net goes over the side and the
  casts repeat on their own while the ship lies still; moving, leaving the waters or running out of SP or room hauls
  it in.
- Your catch goes into your **ship's hold**, on the Article page of Ship Property, not into your bag. It weighs on the
  ship's load: 1 a piece, caught Fish and Salmon 0.5. When the load or the page is full, the net comes in with a line that
  says which, before a cast spends SP; sell the catch or unload it in port to fish on.
- Shops and Traders buy the catch straight from the Article page (a Trader's window shows only your cabin: click the catch
  in Ship Property). In a port town, crafting, colony deliveries and the warehouse take it from the hold too, your bag
  first; tasks and the fishing contest count it wherever you are. Fish already in your bag stay usable. Pearls, shells
  and logbooks still go into your bag.
- Each cast wears the net by 1 point. **Fishing Practice** adds 20 ship load per level, so your hold carries more fish.
- Now and then a successful catch also brings up a [[item:CJ002333|Pearl]] (about 2%) or a [[item:CJ002334|Black Pearl]]
  (about 0.5%) *(est.)*. Together with Rare Gold they buy jewels at the jewel exchange (see [[guide:instances|Instances]]).

<!-- gen:gathering-fishing -->
| Waters | Catch levels | Catches (level) |
|---|---|---|
| [[scene:1039003\|Accra Offshore]] | 1-10 | Fish (1), Sardine (1), Swordfish (2), Electric Ray (5), Shark (10), Rare Cold Iron (10), Rare Eaglewood (10) |
| [[scene:1044003\|Aden Offshore]] | 1-8 | Fish (1), Sardine (2), Salmon (5), Seaweed (8) |
| [[scene:1032003\|Alexander Offshore]] | 1-5 | Anchovy (1), Pig Iron (1), Sardine (2), Sea Urchin (5) |
| [[scene:1034003\|Algiers Offshore]] | 1-5 | Bronze (1), Swordfish (2), Cod (3), Sea Urchin (5) |
| [[scene:1008003\|Amsterdam Offshore]] | 1-8 | Bronze (1), Mackerel (4), Salmon (5), Seaweed (8) |
| [[scene:1024003\|Athens Offshore]] | 1-5 | Tunny (1), Sardine (2), Sea Urchin (5) |
| [[scene:1016003\|Barcelona Offshore]] | 1-5 | Fish (1), Sardine (2), Cod (3), Sea Urchin (5) |
| [[scene:1047003\|Basra Offshore]] | 1-7 | Green Silver (1), Sardine (2), Salmon (5), Amphipod (7) |
| [[scene:1030003\|Beirut Offshore]] | 1-5 | Anchovy (1), Sardine (2), Sea Urchin (5) |
| [[scene:1048003\|Bombay Offshore]] | 1-7 | Fish (1), Sardine (2), Eel (6), Amphipod (7) |
| [[scene:1010003\|Bordeaux Offshore]] | 1-8 | Brass (1), Mackerel (4), Salmon (5), Seaweed (8) |
| [[scene:1041003\|Cape Town Offshore]] | 1-7 | Copper (1), Swordfish (2), Electric Ray (5), Sea Snake (7), Secondary Cold Iron (7), Secondary Eaglewood (7) |
| [[scene:1504003\|Corsica Offshore]] | 1-5 | Fish (1), Sardine (1), Tunny (2), Ratfish (3), Sea Snake (4), Sea horse (5) |
| [[scene:1505003\|Crete Offshore]] | 1-5 | Fish (1), Sardine (1), Tunny (2), Ratfish (3), Sea Snake (4), Sea horse (5) |
| [[scene:1038003\|Dakar Offshore]] | 1-10 | Brass (1), Swordfish (2), Electric Ray (5), Shark (10), Rare Cold Iron (10), Rare Eaglewood (10) |
| [[scene:1056003\|Edo Offshore]] | 1-9 | Fish (1), Sardine (1), Tunny (2), Sea Snake (4), Ratfish (6), Squid (7), Sea horse (8), Superior Cold Iron (9), Superior Eaglewood (9) |
| [[scene:1018003\|Genoa Offshore]] | 1-5 | Fish (1), Sardine (2), Cod (3), Sea Urchin (5) |
| [[scene:1003003\|Hamburg Offshore]] | 1-8 | Fish (1), Sardine (1), Tunny (2), Cod (3), Sturgeon (7), Seaweed (8), Cold Iron (8) |
| [[scene:1026003\|Istanbul Offshore]] | 1-5 | Mullet (1), Swordfish (2), Sea Urchin (5) |
| [[scene:1037003\|Las Palmas Offshore]] | 1-6 | Fish (1), Sardine (1), Tunny (2), Cod (3), Mackerel (4), Sea Cucumber (6), Cold Iron (6) |
| [[scene:1011003\|Lisbon Offshore]] | 1-6 | Level 4 Cloth (1), Cod (3), Mackerel (4), Sea Cucumber (6), Cold Iron (6) |
| [[scene:1007003\|London Offshore]] | 1-8 | Fish (1), Sardine (1), Tunny (2), Cod (3), Sturgeon (7), Seaweed (8), Cold Iron (8) |
| [[scene:1040003\|Luanda Offshore]] | 1-10 | Fish (1), Sardine (1), Swordfish (2), Electric Ray (5), Shark (10), Rare Cold Iron (10), Rare Eaglewood (10) |
| [[scene:1036003\|Madeira Offshore]] | 1-5 | Tunny (1), Bronze (1), Sardine (2), Sea Urchin (5) |
| [[scene:1050003\|Malacca Offshore]] | 1-7 | Fish (1), Sardine (1), Tunny (2), Cod (3), Eel (6), Amphipod (7) |
| [[scene:1043003\|Mogadishu Offshore]] | 1-7 | Fish (1), Sardine (1), Tunny (2), Cod (3), Salmon (5), Sea Snake (7), Secondary Cold Iron (7), Secondary Eaglewood (7) |
| [[scene:1042003\|Mozambique Offshore]] | 1-7 | Fish (1), Sardine (1), Tunny (2), Cod (3), Salmon (5), Sea Snake (7), Secondary Cold Iron (7), Secondary Eaglewood (7) |
| [[scene:1046003\|Muscat Offshore]] | 1-8 | Fish (1), Sardine (2), Salmon (5), Seaweed (8) |
| [[scene:1055003\|Nagasaki Offshore]] | 1-7 | Pure Silver (1), Ratfish (6), Squid (7) |
| [[scene:1001003\|Oslo Offshore]] | 1-8 | Brass (1), Mackerel (4), Sturgeon (7), Seaweed (8), High-level Cold Iron (8), High-level Eaglewood (8) |
| [[scene:1053003\|Quanzhou Offshore]] | 1-9 | Fish (1), Sardine (1), Tunny (2), Sea Snake (4), Ratfish (6), Sea horse (8), Superior Cold Iron (9), Superior Eaglewood (9) |
| [[scene:1004003\|Reykjavik Offshore]] | 1-8 | Fish (1), Sardine (1), Tunny (2), Ratfish (3), Herring (4), Sturgeon (7), Seaweed (8), High-level Cold Iron (8), High-level Eaglewood (8) |
| [[scene:1051003\|Semarang Offshore]] | 1-7 | Green Silver (1), Cod (3), Eel (6), Amphipod (7) |
| [[scene:1054003\|Seoul Port]] | 1-9 | Fish (1), Sardine (1), Tunny (2), Sea Snake (4), Ratfish (6), Sea horse (8), Superior Cold Iron (9), Superior Eaglewood (9) |
| [[scene:1012003\|Seville Offshore]] | 1-6 | Fish (1), Sardine (1), Tunny (2), Cod (3), Mackerel (4), Sea Cucumber (6), Cold Iron (6) |
| [[scene:1049003\|Sri Lanka Offshore]] | 1-7 | Fish (1), Sardine (2), Eel (6), Amphipod (7) |
| [[scene:1035003\|Stockholm Offshore]] | 1-8 | Fish (1), Sardine (1), Tunny (2), Ratfish (3), Herring (4), Salmon (5), Seaweed (8) |
| [[scene:1045003\|Suez Offshore]] | 1-8 | Copper (1), Sardine (2), Salmon (5), Seaweed (8) |
| [[scene:1052003\|Tourane Offshore]] | 1-7 | Fish (1), Sardine (1), Tunny (2), Cod (3), Eel (6), Amphipod (7) |
| [[scene:1033003\|Tripoli Offshore]] | 1-5 | Mullet (1), Swordfish (2), Sea Urchin (5) |
| [[scene:1022003\|Venice Offshore]] | 1-5 | Tunny (1), Pure Iron (1), Sardine (2), Sea Urchin (5) |
| [[scene:1057003\|Zhigu Offshore]] | 1-9 | Fish (1), Sardine (1), Tunny (2), Sea Snake (4), Ratfish (6), Sea horse (8), White fin dolphin (9) |
<!-- /gen -->

## Wild plants and farming

### Picking wild plants

Agricultural districts in some suburbs grow **wild plants**. With a hoe in hand, click one: you always get
one of its **crop** and one **seed** of its own kind. Any Planting level will do, but the hoe must reach the plant's level (Inferior Hoe 1-3,
Hoe 1-7, High-level Hoe all); a plant above your hoe is refused at no cost, and you are told which plant of the district you can pick. Sowing the seed
does ask for its level (below). A picked plant is gone for 3 to 6 minutes *(est.)*, then a new one grows somewhere else in the
district. Picking costs SP like any gathering attempt.

The Profession Mentor's task [[quest:746|Collect Special Plants]] is an exception for beginners: while it is open, you can pick the Jute and Linen it still needs by hand, without the skill and without a hoe.

### Sowing and harvesting

1. Stand inside an agricultural district with your hoe worn and **right-click a seed** in your bag. Sowing costs 5 SP
   and needs Botany Study at the seed's level and a hoe that reaches it.
2. Sowing always takes (BBO never failed one in 113 sowings) and gives the full work EXP of the seed's level.
3. The plant is ripe after **20 minutes** of real time. For 5 minutes after that only you can harvest it *(est.)*; 30
   minutes later (35 minutes after ripening) it withers *(est.)*. The 35 minutes run only while you are in the game:
   plants that ripen while you are away wait for you, and nobody else can harvest them.
4. Click a ripe plant to harvest: 1-2 crops and 1 seed for the next sowing, taken from the Pick Up window. Harvesting
   costs no SP and gives no EXP.

You can have up to 150 plants growing at once, at least 1.2 m apart. The **Harvesting** stunt gathers 1 + its level
ripe plants within 15 m in one go (your own, or others' once their protection is over).

<!-- gen:gathering-crops -->
| Crop | Seed | Level | Botany Study | Planting for 60% | Grows wild in |
|---|---|---|---|---|---|
| Langdu | [[item:IDName00004423\|Langdu seeds]] | 1 | 1 | 1 | [[scene:1032999\|Alexander Suburb]] |
| Linen | [[item:IDName00004413\|Linen seed]] | 1 | 1 | 1 | [[scene:1024999\|Athens Suburb]], [[scene:1001999\|Oslo Suburb]], [[scene:1007999\|London Suburb]] |
| Mystic Fruit | [[item:IDName00004424\|Seed of Mystic Fruit]] | 1 | 1 | 1 | [[scene:1026999\|Istanbul Suburb]] |
| Poisonous mushroom | [[item:IDName00004427\|Seed of Poisonous Mushroom]] | 1 | 1 | 1 |  |
| Sage (Affine Cudweed) | [[item:IDName00004422\|Affine Cudweed seed]] | 1 | 1 | 1 | [[scene:1030999\|Beirut Suburb]] |
| Catnip | [[item:IDName00004425\|Catnip Seed]] | 2 | 2 | 7 | [[scene:1024999\|Athens Suburb]], [[scene:1032999\|Alexander Suburb]], [[scene:1502001\|Thassos Island]] |
| Rosemary | [[item:IDName00004426\|Rosemary Seed]] | 2 | 2 | 7 | [[scene:1026999\|Istanbul Suburb]], [[scene:1030999\|Beirut Suburb]], [[scene:1506001\|Cyprus Island]], [[scene:1508001\|Sicily Island Inland]] |
| Holy Fruit | [[item:IDName00004428\|Seed of Holy Fruit]] | 3 | 3 | 13 | [[scene:1022999\|Venice Suburb]] |
| Isatis Root | [[item:IDName00004429\|Seed of Isatis Root]] | 3 | 3 | 13 | [[scene:1033999\|Tripoli Suburb]] |
| Jute | [[item:IDName00004414\|Jute Seed]] | 3 | 3 | 13 | [[scene:1024999\|Athens Suburb]], [[scene:1032999\|Alexander Suburb]], [[scene:1033999\|Tripoli Suburb]], [[scene:1502001\|Thassos Island]], [[scene:1507001\|Lemnos Isle]] |
| Thymus vulgaris | [[item:IDName00004430\|Thymus vulgaris Seed]] | 3 | 3 | 13 | [[scene:1026999\|Istanbul Suburb]], [[scene:1022999\|Venice Suburb]], [[scene:1030999\|Beirut Suburb]], [[scene:1506001\|Cyprus Island]], [[scene:1508001\|Sicily Island Inland]] |
| Graceful Jessamine Herb | [[item:IDName00004431\|Seed of Graceful Jessamine Herb]] | 4 | 4 | 19 | [[scene:1058999\|Beijing Suburb]], [[scene:1018999\|Genoa Suburb]], [[scene:1502001\|Thassos Island]], [[scene:1507001\|Lemnos Isle]] |
| Notoginseng | [[item:IDName00004432\|Notoginseng Seed]] | 4 | 4 | 19 | [[scene:1058999\|Beijing Suburb]], [[scene:1016999\|Barcelona Suburb]], [[scene:1501001\|Sardinia]], [[scene:1508001\|Sicily Island Inland]] |
| Recovery Leaf | [[item:IDName00004434\|Seed of Recovery Leaf]] | 4 | 4 | 19 | [[scene:1034999\|Algiers Suburb]], [[scene:1506001\|Cyprus Island]] |
| Bewitching Weed | [[item:IDName00004435\|Seed of Bewitching Weed]] | 5 | 5 | 25 | [[scene:1037999\|Las Palmas Suburb]] |
| Coffee | [[item:IDName00004433\|Coffee Seed]] | 5 | 5 | 25 | [[scene:1003999\|Hamburg Suburb]], [[scene:1012999\|Seville Suburb]], [[scene:1501001\|Sardinia]], [[scene:1509011\|Santa Maria Island]] |
| Sisal Hemp | [[item:IDName00004416\|Sisal Seed]] | 5 | 5 | 25 | [[scene:1001999\|Oslo Suburb]], [[scene:1011999\|Lisbon Suburb]], [[scene:1036999\|Madeira Suburb]], [[scene:1507001\|Lemnos Isle]], [[scene:1509001\|Faial Inland]] |
| Chamomile | [[item:IDName00004437\|Chamomile Seed]] | 6 | 6 | 31 | [[scene:1003999\|Hamburg Suburb]], [[scene:1509001\|Faial Inland]] |
| Holy light leaves | [[item:IDName00004436\|Seed of Holy Light Weed]] | 6 | 6 | 31 | [[scene:1501001\|Sardinia]], [[scene:1509011\|Santa Maria Island]] |
| Cotton | [[item:IDName00004418\|Cotton Seed]] | 7 | 7 | 37 | [[scene:1007999\|London Suburb]], [[scene:1043999\|Mogadishu Suburb]], [[scene:1509001\|Faial Inland]] |
| Ginseng | [[item:IDName00004438\|American Ginseng Seed]] | 7 | 7 | 37 | [[scene:1051999\|Semarang Suburb]], [[scene:1509011\|Santa Maria Island]] |
| Crinum Lily | [[item:IDName00004439\|Seed of Crinum Lily]] | 8 | 8 | 43 | [[scene:1051999\|Semarang Suburb]] |
| Pure White Lotus | [[item:IDName00004441\|Seed of Saussurea Involucrate]] | 8 | 8 | 43 | [[scene:1004999\|Reykjavik Suburb]] |
| Reishi | [[item:IDName00004440\|Seed of Reishin]] | 8 | 8 | 43 | [[scene:1051999\|Semarang Suburb]], [[scene:1058999\|Beijing Suburb]] |
| Spun Gold | [[item:IDName00004419\|Spun Gold Seed]] | 8 | 8 | 43 |  |
| Bewitching Flower | [[item:IDName00004443\|Seed of Bewitching Flower]] | 9 | 9 | 49 |  |
| Bloodthirsty Flower | [[item:IDName00004442\|Bloodthirsty Flower Seed]] | 9 | 9 | 49 | [[scene:1051999\|Semarang Suburb]] |
| Kendyr | [[item:IDName00004420\|Bluish Dogbane Seed]] | 9 | 9 | 49 | [[scene:1043999\|Mogadishu Suburb]] |
| Dendrobium | [[item:IDName00004445\|Dendrobium Seed]] | 10 | 10 | 55 |  |
| Holy Leaf | [[item:IDName00004444\|Seed of Holy Leaf]] | 10 | 10 | 55 |  |
| Ramie | [[item:IDName00004421\|Ramie Seed]] | 10 | 10 | 55 | [[scene:1058999\|Beijing Suburb]] |
<!-- /gen -->

## Gathering stunts

<!-- gen:gathering-stunts -->
| Stunt | Skill | Max level | Use | Level 1 | Top level |
|---|---|---|---|---|---|
| Timber Felling Practice | Timber-felling | 10 | passive | load +5 | load +50 |
| Log Study | Timber-felling | 10 | passive | logs up to level 1 can be felled | logs up to level 10 can be felled |
| Logger Spirit | Timber-felling | 10 | passive | max SP +5 | max SP +50 |
| Mining practice | Mining | 10 | passive | load +5 | load +50 |
| Ore Study | Mining | 10 | passive | ores up to level 1 can be mined | ores up to level 10 can be mined |
| Miner Spirit | Mining | 10 | passive | max SP +5 | max SP +50 |
| Fisherman Spirit | Fishing | 10 | passive | max SP +5 | max SP +50 |
| Fishing Practice | Fishing | 10 | passive | ship load +20 | ship load +200 |
| Fishing Net Maintenance | Fishing | 10 | passive | 5% of casts do not wear the fishing net | 50% of casts do not wear the fishing net |
| Harvesting | Planting | 10 | active, 10 SP, 10 s | harvests up to 2 ripe plants within 15 m at once | harvests up to 11 ripe plants within 15 m at once |
| Planting Practice | Planting | 10 | passive | load +5 | load +50 |
| Botany Study | Planting | 10 | passive | crops up to level 1 can be planted | crops up to level 10 can be planted |
<!-- /gen -->

- **Practice** stunts raise your carrying load, the **Spirit** stunts your maximum SP.
- The **study** stunts open higher levels: Ore Study and Log Study for gathering, Botany Study for sowing. Like all stunts, level L needs the skill at 6 x L - 5.
- The profession **Knowledge** special skills of mining and timber-felling open one material level above your study
  stunt: with Metal Mine Knowledge, Ore Study 9 is enough for Black Gold Ore (level 10). The planting and fishing knowledge
  skills have no effect yet.

## Tips

- Raise the study stunt as soon as the skill allows it: Ore Study 2 (Mining 7) opens Iron Ore, Ore Study 3 (Mining 13) level 3 ore.
- Gather where the top material is at your level: higher-level draws you cannot take only waste SP.
- Fishing and farming go well with trading: fish in the offshore waters of the ports you visit, and sow before a short
  run so the plants are ripe when you come back (20 minutes, plus 5 minutes when only you may harvest them).
