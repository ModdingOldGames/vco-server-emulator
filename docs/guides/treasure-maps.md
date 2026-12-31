---
id: treasure-maps
title: Treasure maps
category: World
order: 120
related: [guide:exploration, guide:land-combat, guide:sea-combat, guide:trading, item:cbtsp1, npc:28189]
summary: Collect map pieces, have the Treasure Hunter in Barcelona join them into a map, read it, dig at the cross and cash in the treasure.
---

# Treasure maps

Treasure hunting is a long chain: you gather **map pieces** from monsters, ships and the sea, have them put together into
a **treasure map** in Barcelona, find the place the map shows, **Explore** there until you stand on the cross, deal with
any guardians and dig up the treasure. Art treasures are then sold to an identifier for silver and reputation; the rest
are weapons, suits and curiosities you keep. It is expensive and slow, and the best maps are a gamble.

The rules follow the 2008 player guide "Treasures Guide" *(guide)*; every drop rate and most chances are estimates chosen
for this server *(est.)*.

## 1. Map pieces

There are four kinds of piece, and only pieces of the **same kind** go into one map:
[[item:cbtsp1|Metal Board Treasure Map Pieces]], [[item:cbtsp2|Slate Treasure Map Pieces]],
[[item:cbtsp3|Old scroll Treasure Map Pieces]] and [[item:cbtsp4|Parchment Treasure Map Pieces]]. Each piece you get is a
random kind.

<!-- gen:treasure-sources -->
| Source | Chance | Pieces |
|---|---|---|
| Land monsters below level 60 | 1 % a kill | 4 of one kind |
| Land monsters of level 60 and up | 4.4 % a kill | 4 of one kind |
| Bewitched Mummy, Giant Arm Mummy, Dry Mummy, Stinky Mummy | 2 % a kill | 4 of one kind |
| Black Spider, Skeletal Knight, Minotaur | 4.4 % a kill | 4 of one kind |
| NPC ships sunk or boarded | 3 % | 1 |
| Flashing places at sea (87) | always, then the place rests 24 h for you | 1-3 |
| Drifters (break them up) | 40 % | 1 |
| Wreckage Drifters (break them up) | 100 % | 1-3 |
<!-- /gen -->

- **Land monsters** drop four pieces of one kind into the spoils window with the rest of the loot, the strong ones more
  often (as measured on the live BBO server). Treasure guardians, summoned adds and chests never do.
  The autopilot takes the pieces whatever its two weight settings say. Treasure map pieces that would go to a bot go to the team's
  captain instead, whatever the loot rule, as long as he is in the same area.
- **Flashing places** are spots on the sea that flash twice in quick succession (a discovery sparkle flashes once). Stop
  near one and send out your sailors as you would for a discovery (Discovery on the world map; in an offshore area, where
  most flashing places are, type `/explore`): they bring back 1-3 pieces and that place then rests for 24 hours for you.
- **Drifters and Wreckage Drifters** are floating wreckage. They hold still and never fire back. Break them up with your
  guns or a boarding party offshore, or click one on the world map: your ship sails alongside, and if the wreck holds anything its cargo floats around you in
  crates; click each crate to fish it out.
  Breaking one up gives no sea battle experience or reputation. Now and then the wreck also holds a telescope.

<!-- gen:treasure-drifters -->
| Drifter | Hull | Per offshore area | Per world map | Map pieces | Telescope | Floats back after |
|---|---|---|---|---|---|---|
| Drifters | 120 | 3 | 16 | 40 % for 1 | 5 % (level 1-2) | 20-40 min |
| Wreckage Drifters | 300 | 1 | 5 | 100 % for 1-3 | 10 % (level 1-9) | 40-80 min |
<!-- /gen -->

Pieces and maps can change hands between players, so you can buy the kind you are short of.

## 2. Putting pieces together

Bring at least 6 pieces of one kind to the [[npc:28189|Treasure Hunter]] in [[scene:1016001|Barcelona City]] and choose
"Put together treasure map pieces". He uses **all** your pieces of that kind, up to 60, and charges for every one:

Cost = 1,500 x pieces^2 silver

More pieces give a chance of a higher-level map. From the highest level down, each level whose threshold you reach
(12 pieces for level 2, 24 for level 3, 50 for level 4) is rolled once; if every roll fails you get a level 1 map.

Chance for a level = 26 % + 23 % x (pieces - threshold) x 12 / threshold, at most 95 % *(est.)*

So 15 pieces make a level 2 map 95 % of the time *(guide)*, 30 pieces a level 3 map, while 60 pieces give a level 4
map only 81 % of the time.

<!-- gen:treasure-combine -->
| Pieces | Cost (silver) | Level 1 map | Level 2 map | Level 3 map | Level 4 map |
|---|---|---|---|---|---|
| 6 | 54,000 | 100 % | - | - | - |
| 12 | 216,000 | 74 % | 26 % | - | - |
| 15 | 337,500 | 5 % | 95 % | - | - |
| 24 | 864,000 | 4 % | 70 % | 26 % | - |
| 30 | 1,350,000 | 0 % | 5 % | 95 % | - |
| 50 | 3,750,000 | 0 % | 4 % | 70 % | 26 % |
| 60 | 5,400,000 | 0 % | 1 % | 18 % | 81 % |
<!-- /gen -->

## 3. Reading the map

Right-click the map in your bag to open it.

- A **level 1 map** shows its place straight away: the area and the mark.
- A **level 2-4 map** does not tell you where it leads. A map authenticator reads it for **200,000 silver** (the
  highest-level unread map you carry first); after that the map shows its place like a level 1 map.

The level of the map is not the level of the treasure. A map leads to a treasure of its own level half of the time, and
otherwise to a lower one:

<!-- gen:treasure-map-levels -->
| Map | Reading | Level 1 treasure | Level 2 treasure | Level 3 treasure | Level 4 treasure |
|---|---|---|---|---|---|
| Level 1 | shows the place | 100 % | - | - | - |
| Level 2 | 200,000 silver to read | 50 % | 50 % | - | - |
| Level 3 | 200,000 silver to read | 20 % | 30 % | 50 % | - |
| Level 4 | 200,000 silver to read | 5 % | 15 % | 30 % | 50 % |
<!-- /gen -->

<!-- gen:treasure-npcs -->
| NPC | Where | Service |
|---|---|---|
| [[npc:28189\|Berenguer, Treasure Hunter]] | [[scene:1016001\|Barcelona City]] | puts 6-60 pieces of one kind together into a map |
| [[npc:28190\|Adatol, Treasure Map Appraiser]] | [[scene:1012004\|Seville Tavern]] | reads a level 2-4 map for 200,000 silver |
| [[npc:28191\|Philhouse, Treasure Map Appraiser]] | [[scene:1001001\|Oslo City]] | reads a level 2-4 map for 200,000 silver |
| [[npc:28192\|Cathelin, Treasure Map Appraiser]] | [[scene:1041004\|Cape Town Tavern]] | reads a level 2-4 map for 200,000 silver |
| [[npc:28193\|Li, Butcher]] | [[scene:1058004\|Beijing Tavern]] | reads a level 2-4 map for 200,000 silver |
| [[npc:28194\|Pamafes, Treasure Map Appraiser]] | [[scene:1024004\|Athens Tavern]] | reads a level 2-4 map for 200,000 silver |
<!-- /gen -->

A map you buy or receive from someone else gets its treasure and place the first time you look at it.

![An open level 1 treasure map: the area and its cross](shot:treasure-maps-map-window.png)

## 4. Searching and digging

Go to the area the map shows (cities, ports, docks, suburbs, islands, caves and dungeons all over the world) and use
**Explore** on foot (the magnifier search in the On Land actions, or type `/explore`). A click on the magnifier searches at once where you stand. Each try costs **20 SP**, so bring SP potions or rest between tries.

| Answer | Meaning |
|---|---|
| "Seems to be nothing here." | none of your maps leads to this area |
| "Right location, try again." | right area, but you are more than 25 m from the cross |
| "Something is strange in the north / south / east / west." | within 25 m: walk that way |
| (you dig) | you are within 3 m of the cross |

If you carry several maps, Explore answers for the nearest one in the area. No shovel or other tool is needed.

![Digging up a treasure at the cross (the local monsters still attack)](shot:treasure-maps-dig.png)

### Guardians

75 of the 139 dig places are **guarded** *(est.: which and how many)*. The first dig with a map wakes three guardians
(for example Bewitched Mummies in the Pyramid, Caveman Warriors in the Madagascar cave). The treasure stays in the ground until all of them are dead, then Explore at the cross again. Bring a
party for the higher levels; see [[guide:land-combat|Land combat]].

### Dig quests

Some quests ask you to dig at a marked spot without a map: the Voyage Log names the place ("marked spot in Lisbon
Suburb") and its **Travel to** link walks you to it. Search and dig there with Explore exactly as with a map. A guarded
spot wakes its guardians at the first dig; dig again once they are dead. What you dig up goes into your bag (keep a free
slot) and is handed in when you return to the quest giver.

## 5. The treasure

Digging uses up the map and puts the treasure in your bag (make room first, or the dig waits). Art treasures also show a
discovery card and join your logbook.

### Art treasures

Take art treasures to an identifier (see [[guide:exploration|Exploration]]) and use Findings Authentication. Unlike
ordinary discoveries, **every** art treasure you hand in is paid, even a second copy of one you already sold.

<!-- gen:treasure-art -->
| Treasure level | Art treasures | Silver | Reputation | Best paid |
|---|---|---|---|---|
| 1 | 26 | 14,950-347,200 | 748-17,360 | [[item:IDName00000887\|Homer's Epics]] |
| 2 | 17 | 44,800-620,800 | 2,240-31,040 | [[item:IDName00000879\|Iron Virgin]] |
| 3 | 14 | 122,800-2,218,800 | 6,140-110,940 | [[item:IDName00000897\|Sun Tsu's Art of War]] |
| 4 | 30 | 5,000,000-7,123,456 | 10,240-20,480 | [[item:cbt_5809\|The Voyage Century]] |
<!-- /gen -->

### Gear and curiosities

<!-- gen:treasure-gear -->
| Level | Treasure | Dug up in | Guarded |
|---|---|---|---|
| 1 | [[item:IDName00000708\|Female Guardian Suit]] | Istanbul Port | no |
| 1 | [[item:IDName00000696\|Female Pilot Suit]] | Las Palmas Suburb | no |
| 1 | [[item:IDName00004404\|Golden Compasses]] | Madagascar Cave | yes |
| 1 | [[item:IDName00000707\|Male Guardian Suit]] | Istanbul Port | no |
| 1 | [[item:IDName00000695\|Male Pilot Suit]] | Las Palmas Suburb | no |
| 2 | [[item:IDName00004397\|Astrology Crystal Ball]] | Second Floor of Crete Maze | yes |
| 2 | [[item:IDName00000704\|Female Challenger Suit]] | Mallorca Inland | yes |
| 2 | [[item:IDName00000716\|Female Patroller Suit]] | Cyprus Island | yes |
| 2 | [[item:IDName00000420\|Halfmoon Scimitar]] | Pyramid Passage | yes |
| 2 | [[item:IDName00004400\|Lamp of Aladdin]] | Genoa Suburb | yes |
| 2 | [[item:IDName00000703\|Male Challenger Suit]] | Taiwan Island | yes |
| 2 | [[item:IDName00000715\|Male Patroller Suit]] | Madagascar | yes |
| 2 | [[item:IDName00000467\|Pharaoh's Mace]] | Pyramid Top Level | yes |
| 2 | [[item:IDName00000373\|Sword of Damocles]] | Goree Island Dungeon | yes |
| 3 | [[item:IDName00000475\|Hammer of Thunder]] | Beirut Suburb | yes |
| 3 | [[item:IDName00000381\|India Glass Sword]] | London Suburb | yes |
| 3 | [[item:IDName00004403\|Magical Flute]] | Hamburg Suburb | yes |
| 3 | [[item:IDName00000428\|Muramasa the Demon Sword]] | London Suburb | yes |
| 3 | [[item:EspRes000015\|Pure Gold Mask]] | Congo Jungle | no |
| 4 | [[item:IDName00004406\|Crystal Shoe]] | Algiers Suburb | yes |
| 4 | [[item:IDName00000388\|Gigantic Sword]] | Ulleung Suburb | yes |
| 4 | [[item:IDName00000479\|Longinus Spear]] | Crete Bandit Camp | yes |
| 4 | [[item:IDName00000756\|Mulan Chain Robe]] | Mallorca Inland | yes |
<!-- /gen -->

- [[item:IDName00004403|Magical Flute]]: right-click on land to call every monster within 35 m that can reach you to
  attack you; 5 seconds between uses. It does not work at sea.
- [[item:IDName00004404|Golden Compasses]]: worn, it counts as a level 9 telescope and adds 50 % to your discovery
  chance, but only on a ship with Maneuverability 91 or more.
- The special effects of the Crystal Shoe, Astrology Crystal Ball, Lamp of Aladdin and Pure Gold Mask are not in the
  game yet.

## Risks and costs

- **Silver.** 60 pieces cost 5,400,000 silver to put together, and a level 2+ map costs 200,000 more to read. A high map
  can still lead to a low treasure.
- **Guardians** wait at more than half of the places, and some places are deep in dungeons.
- **SP.** Every Explore costs 20 SP; searching blindly is slow.
- **Bag space.** A full bag stops pieces, maps and treasures from reaching you. You are told when that happens.

## Tips

- Save pieces of one kind until you have 15 (level 2) or 30 (level 3): 12 pieces make a level 2 map only 26 % of the time,
  24 pieces a level 3 map only 26 %.
- Wreckage Drifters always give pieces; plain Drifters only sometimes.
- Read a map before sailing: a level 2-4 map can send you to the other side of the world.
