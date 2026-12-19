# BBO "Instance Description" screenshots (rc10)

Source: 252 screenshots the owner took of the in-game **Instance Description** window of the Bounty Bay Online English
client (ScreenShot_0282-0533; 0282-0289 scroll the list, 0290-0533 select each instance and scroll its loot). Every shot
was read and transcribed; the window's description and loot come from the client file `ini/CopyInfos.ini`, so every
visible item name and description was checked against it (all match; long names are cut on screen). The list rows
(requirement, difficulty stars, "Chances Left") are **not** in the client files: the shots are the only source for them.
The table is `data/game/research-070/bbo/instances_bbo_screens.csv` (one row per instance: requirement, stars, chances,
recommended Land Battle Points, entrance links with scene and coordinates, the full loot list, loot seen on screen,
non-zero "For Levels", 0.70 / ours, the shots).

**Era.** BBO is the post-0.70 continuation. These are BBO-era facts [bbo-1.9 screens, low]: 0.70 client data and period
sources (the 0.70 e-book `ebooktask.ini`, the VCO Almanac 1.09, 2008-09 guides) win wherever they say something.

## The list

| Instance (BBO) | CopyInfos key | Kind | Entrance requirement shown | Stars | Chances Left | Land Battle Points | In 0.70 / ours |
|---|---|---|---|---|---|---|---|
| Mallorca copy | `oldcopy0001` | land | No Restrictions | 1 | 3 | 80000 | yes (mallorca) |
| Crete Maze copy | `oldcopy0002` | land | No Restrictions | 1 | 3 | 80000 | yes (crete) |
| Madagascar copy | `oldcopy0004` | land | Profession Level 50 | 2 | 3 | 200000 | yes (madagascar) |
| Taj Mahal Instance | `oldcopy0005` | land | Profession Level 50 | 2 | 3 | 180000 | yes (tajmahal) |
| Parlo Valley | `CJ001029` | land | No Restrictions | 3 | 1 | - | no |
| Imperial Tomb copy | `oldcopy0006` | land | Profession Level 80 | 3 | 3 | 240000 | yes (mausoleum) |
| Hurricane Island mine cave | `CJ601020` | land | Bare-Hand Fighting Ability Lv 91 | 3 | 5 | 230000 | yes (hurricane) |
| Deep Forest | `CJ602102` | land | Profession Level 120 | 4 | 3 | 250000 | yes (maya) |
| Polar Tundra(Ordinary) | `CJ602311` | land | Profession Level 125 | 3 | 2 | 280000 | no |
| Polar Tundra(Elite) | `CJ602312` | land | Profession Level 130 | 4 | 2 | 310000 | no |
| Desolate Valley(Ordinary) | `CJ001019` | land | Profession Level 140 | 4 | 2 | 350000 | no |
| Desolate Valley(Elite) | `CJ001022` | land | Profession Level 145 | 5 | 2 | 380000 | no |
| Poseidon Temple | `men5060100` | land | Profession Level 140 | 5 | 1 | 360000 | no |
| Portobello City | `men0010330` | land | Profession Level 140 | 6 | 1 | 450000 | no |
| Cretan Pirates Instance | `door607001a` | sea | Profession Level 15 | 1 | 3 | 50000 | no |
| Gibraltar Straits | `men0010310` | sea | Profession Level 40 | 1 | 3 | 80000 | no |
| North Sea Pirates Instance | `door608001a` | sea | Profession Level 50 | 2 | 5 | - | no |
| Maltese Island | `door605001` | sea | No Restrictions | 4 | 3 | 120000/250000/400000 | no |
| English Channel | `men001025` | sea | Profession Level 90 Sea Battle Level 90 Voyage Level 90 | 5 | 3 | 400000 | no |
| Portobello Bay | `men0090011` | sea | Profession Level 150 Sea Battle Level 120 Voyage Level 120 | 5 | 1 | - | no |
| Battled Forest | `CJ001043` | land | Profession Level 150 | 5 | 1 | - | no |
| Seville Golden Tower | `mentower` | land (tower) | Profession Level 140 | 5 | 1 | - | no |
| yizhou Bay Instance | `men001053` | sea | Profession Level 150 | 5 | 1 | - | no |
| Yizhou Boardwalk | `CJ001056` | land | Profession Level 160 | 5 | 1 | - | no |
| JiaWu Bay Instance | `men001064` | sea | Profession Level 160 | 5 | 1 | - | no |
| Higurashi | `men0010601` | land | Profession Level 150 | 5 | 1 | - | no |
| Tauantinsuyu | `men001071` | land | (blank) | 6 | 1 | - | no |

"Land Battle Points" and the difficulty stars are BBO concepts with no 0.70 counterpart; they are recorded only.

## Cross-reference with our instances

| Ours | BBO shows | 0.70 / period source | Decision |
|---|---|---|---|
| Entry levels (Mallorca, Crete 1-81; Madagascar, Taj Mahal 50-111; Mausoleum 80-120; Hurricane Bare-handed 91; Maya 120) | "No Restrictions", "Profession Level 50/50/80/120", "Bare-Hand Fighting Ability Lv 91" | ebooktask.ini EB040701-EB040706 [high] | **Kept.** BBO agrees on every lower bound; BBO dropped the 0.70 upper bounds and the Mallorca/Crete minimum, the 0.70 e-book wins. |
| Team rule | descriptions "Recommended for team of players"; chat in every shot "Only the team-up players can enter" | EB0407xx "team state" [high] | Was kept (team required); **owner decision 2026-12-19: solo entry** for every land instance, a team still shares one copy. |
| Daily entries: 0 (unlimited, a server default) | Chances Left: old copies 3, Hurricane 5, Deep Forest (Maya) 3 | none (0.70 gives no number); fandom "Crete Maze Instance": "3 full clears, which is the daily limit" | Recorded only: first filled from BBO (`DailyEntries` 3 / 5 / 3), then **owner decision 2026-12-19: no daily limit** (`DailyEntries` 0). |
| Imperial Mausoleum: no ticket | (the window never shows tickets; Hurricane's map is not shown either) | research-070 secC #15 "Ticket: Prop00254 Royal Tomb Admission (2,000,000 silver from NPC Juice near Beijing)" [high]; 0.70 namelist Prop00254 [high]; fandom "Imperial Tomb Instance": "a map which can be bought from Juice for 2 Million Silver" | **Added**: the portal takes the Royal Tomb Admission (used up, like the Swamp map and the Crystal Stone [inference]); Juice sells it for 2,000,000. |
| Entrances (0.70 map2 world pins) | Crete Labyrinth (-106.5, 26.2) on 1505999; Bombay outskirts (-314.6, -172.9) on 1048999; Beijing outskirts (-329.9, 187.6) on 1058999; Hurricane Island Beach (-50.5, -320.3); Rain Forest Relic (28.8, -142.3) | 0.70 map2 pins [high] | **Kept.** BBO's links land within 2-5 m of our portals; Mallorca and Madagascar are linked to the world-map island marks. |
| Old-copy drops: the monsters' own sourced tables (StrategyWiki / Almanac), no rare gold | Imperial Gold, treasure map pieces, Delicate Basic Stone, steel parts, diamonds (and Blood/Amethyst Stone for Madagascar, Taj Mahal, the Tomb) | EB040701-EB040705 "Loot: rare gold, ... jewelries ..., old gems" [high]; Almanac 1.09 monster drops [medium] | **Rare Gold added** (the e-book's first loot item; BBO's "Imperial Gold" is its later name, the 0.70 daily quests give Rare Gold where BBO's give Imperial Gold): the floor boss of a team copy drops it, Mallorca/Crete 20 %, Madagascar/Taj Mahal 25 %, Mausoleum 30 % [estimate]. Steel parts, diamonds, basic stones from BBO's list: **not taken** for the old copies (BBO-only). |
| Hurricane / Mayan ordinary monsters: BBO list candidates at 5 % each, Flawless diamond (1,000,000 silver) included | the same CopyInfos lists | the Hurricane 4F quest gives 2 Flawless diamonds once | **Lowered**: candidates 1 % a kill, prizes of 100,000+ silver kept off ordinary monsters (a full Hurricane run gave several Flawless diamonds). |
| Sea battlefields (Crete, Gibraltar, North Sea: 0.70 battlefields as instanced sea areas) | Cretan Pirates Instance (Profession 15, 3/day), Gibraltar Straits (40, 3/day), North Sea Pirates Instance (50, 5/day) | the 0.70 world map has the Gibraltar / North Sea instance marks (level 40+ / 50+, team only) but no scenes for them (docs/instances-colonies-arenas.md section 2) | **Not changed**: our battlefields are the 0.70 open battlefields, not the later sea instances. Backlog: an entry level for the battlefield entrances. |

## Do the listed drops come from an end chest, or from the monsters and bosses?

**From the monsters and the bosses.** The instances have no final treasure chest; chests appear only where a mechanic
spawns them. Evidence:

1. **The window.** "Instance Loot" is one list per instance, each row only "Equipment Type / For Classes / For Levels". It
   never says chest, boss or monster; it is the union of what the instance can give (the Deep Forest list has 51 items,
   Hurricane 42). The descriptions speak of monsters ("tourists bitten by wild animals", "the Minotaur", "an evil
   shaman and his followers", "Turn the enemy's items into your treasures!").
2. **The 0.70 client.** Nothing in it gives the old-copy floors (1508018, 1505005-007, 1503018, 1048020, 1058020-021) a
   chest: the chest model 4000223 is in none of their scene model lists (it is not in the Hurricane vault's either: chests
   are server objects, known from period guides), and the namelist's "old copy" block (oldcopy0001-0030) holds the portals, the floor names and the NPCs (Sandy, Samaris,
   Paul, Juice, Shiqian, Unknown Skeleton, Rosewood, Collection Axe), no chest. The e-book lists each instance's
   "Monsters:" and "Loot:" side by side (EB040701-EB040706).
3. **Period monster lists.** The VCO Almanac 1.09 (2008) gives the drops per monster in these dungeons: boss weapons and
   armour (Minotaur High-Level Poleax, Caveman Chieftain Templar armour, Golum Knight Detonator Gun), Courage / Bravery /
   Hades / Empire Ares jewellery from the bosses, coins and map pieces from everything.
4. **BBO-era guides.** fandom "Crete Maze Instance": "If the Black Widow drops a Crete Skeletal Clothes Charm ..."; the
   later instances split their lists into "From bosses only" and "From chests only", and their chests are mechanic chests:
   Desolate Valley "a chest will appear in front of that mini-boss" if the floor boss dies first, Polar Tundra chests
   opened with keys that drop there. In 0.70 the two chest mechanics are the **Hurricane 6F vault** (five chests opened
   in order with a key) and the **Mayan 3F rescue chests** (one per saved prisoner); "Dante's Treasure Chest" is an item
   the 4F boss drops.

**Implemented accordingly:** the monsters and bosses keep their tables; the e-book's instance loot (rare gold) is a floor
boss drop in a team copy (`instances.json` `FloorBossLoot`, `ClientSession.RollFloorBossLoot`), never on the shared
open-world floor; the Hurricane vault and the Mayan rescue chests stay as they were. No end chest was added.

## BBO-only instances (recorded, not added)

Parlo Valley (`CJ001029`, entered from inside the Madagascar Cave; the earlier `bbo_instance_drops.csv` had mapped it to
our Madagascar floor 1503018 - fixed, it is not a 0.70 floor), Polar Tundra (Ordinary/Elite), Desolate Valley
(Ordinary/Elite), Poseidon Temple, Portobello City, Battled Forest, Seville Golden Tower, Yizhou Boardwalk, Higurashi,
Tauantinsuyu, and the sea instances Cretan Pirates, Gibraltar Straits, North Sea Pirates, Maltese Island, English Channel,
Portobello Bay, Yizhou Bay, JiaWu Bay. The 0.70 client has none of their scenes (1001018/1001019, 1001029, 1001032,
1001057, 1001066, 1001082, 1602301 ...). Their loot (Build Permits, Poseidon/King's gear, Essences, Tough Iron, gift bags,
Imperial Gold) is BBO content and stays out of the game.

## Left open (backlog)

* The e-book's "old gems" and the level-banded ordinary gear and jewellery of each old copy: the 0.70 items behind them are
  not identified (the jewellery sets have no 0.70 item data, see docs/research/almanac-109-crossref.md).
* An entry level for the Gibraltar / North Sea battlefield entrances (0.70 map tooltips: level 40+ / 50+, team only).

## Transcription notes

* Rows that cut off on screen ("Profession Level 90 Sea Battle Level 90 Voyage Level 90", "Sea Battle 110 Bar..") were
  completed from neighbouring shots; the ini has no requirement text.
* The window drops description lines after a line break in the ini (Deep Forest, Desolate Valley, North Sea, English
  Channel, Portobello Bay, Battled Forest, Golden Tower, Higurashi show only their first line); the CSV gives the ini text.
* Ini slips: the Desolate Valley (Elite) entrance links the Ordinary key; JiaWu Bay's link says "Seville outskirts" with the
  Afro-Asian Outer Coast coordinates; Tauantinsuyu lists two DownGood ids that have no item section.
