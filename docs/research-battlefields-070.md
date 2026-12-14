# Sea Battlefields in 0.70: local reverse-engineering audit

Status: research only (2026-12-13). Nothing in the server or client was changed. This file collects what the local
files say about the ten Sea Battlefields, so that a web research run can fill the gaps before any implementation.

Labels: **[client]** read from the 0.70 install (`Voyage Century Online 0.70/voyage`); **[BBO]** read from the BBO 1.9
install (`Bounty Bay Online(ENG)/voyage`), the user's BBO screenshots or his exported chat logs (later era, not 0.70);
**[research]** from the existing tables in `data/game/research*` (source and confidence named there);
**[estimate]** our own reading, not proven.

## 1. Short answer

* **In 0.70 a battlefield is a point on the world map, not a scene.** Every quest link to a battlefield is
  `\LAskGoToObj CJ000001 IDName000060xx#...` (or `CJ000003` for the Asian map): the target scene is the world map
  itself (1000001 / 1000003), and the target object is the battlefield's name. The coordinates come from
  `resource/ini/window/map2/1000001.ini` and `1000003.ini` (the "go to" points), table in section 3. [client]
* **0.70 has no battlefield scene of its own, no battlefield world-map mark and no vortex effect.** It does have a "leave
  scene" button (see section 7: Other_00000546, script `CanLeaveGroup`, command `LeaveGroup`; corrected 2026-12-13).
  - The 243 scene INIs in `resource/ini/scenes` contain no battlefield scene; `IDName00006060-6110` appear only in
    namelist/mapped.ini (names), map2 (go-to points) and quest texts. [client]
  - The world-map minimap INIs `resource/ini/window/map/1000001.ini` / `1000003.ini` carry only mark types 0 and 1
    (ports and similar); no type 2 (adventure island), 3 (battlefield) or 4 (instance) mark. [client]
  - No `*xuanwo*` (vortex), `*chuansong*` (teleport) effect model or texture exists in the 0.70 install. [client]
  - No dialog with a "Leave" button for a sea area exists in 0.70 `UI/main/dlg` (only `dlgBattleQuery.xml`). [client]
    Correction (2026-12-13): the button is not a dialog but a HUD control that wn_3dwnd.dll builds from control.ini
    [Other_00000546] (section 7). [client]
* **The instanced "Crete Battlefield" scene with a Leave button is a later (BBO-era) feature.** BBO adds world-map
  battlefield marks with level tooltips, vortex NPC objects, sea-instance dialogs and dozens of new sea scenes; the
  user's screenshot and chat log show the instanced version. [BBO]
* **How a 0.70 battlefield fight was played** [research, high]: armed pirate ships spawn continuously only in the
  battlefields and Adventure Island offshores (never on the open sea); when a battle begins on the open sea "it will turn
  into the scene in offing" (IGG guide), i.e. the fight moves to the nearest offshore scene. That is what the server
  already models (docs/sea-combat.md 4b). The 0.70 files contradict nothing in that model.
* One corroboration: in every battlefield, one of the four "battle ring" points from Tristan's guide / 17173
  (research table sec2, already in seacombat.json) is the 0.70 map2 go-to point to within 1-2 units (Crete -249,-220 vs
  -249.81,-219.81; Corsica 8,-354 vs 8.46,-354.43; North Sea 9,-682 vs 9.59,-681.92; Aden -553,209 vs -552.59,210.25;
  South China Sea -1786,190 vs -1786.07,190.00; Ryukyu -1917,-125 vs -1916.35,-125.22; Black Sea -375,-377 vs
  -375.79,-377.30; Baltic -145,-685 vs -144.97,-685.64). So the research ring positions are trustworthy. [client + research]

## 2. Evidence by source

### 2.1 0.70 client [client]

* Names (`UI/lang/china/mapped/namelist.idres`, Chinese in `ini/window/MAPPED/namelist.idres`): IDName00006060
  Corsica Battlefield (科西嘉战场), 6069 Crete Battlefield, 6100 North Sea Battlefield, 6102 Gibraltar Battlefield,
  6103 Cape of Good Hope Battlefield, 6104 Aden Bay Battlefield, 6106 South China Sea Battlefield (南海战场),
  6108 Ryukyu Battlefield, 6109 Black Sea Battlefield, 6110 Baltic Sea Battlefield. The ids sit inside the per-island
  scene-name blocks (6058 Corsica Offshore, 6059 Corsica Tavern, 6060 Corsica Battlefield, 6061 Corsica Inland ...;
  6101 North Sea Pirates, 6105 Aden Pirates, 6107 South Seas Pirates are named next to them).
* `BattleOnOcean = Battlefield` (战场) and `BattleOnSea = Close fighting` (肉搏战) in namelist/mapped.ini. No DLL
  string references either key, so where the client shows them is unknown (open question Q6).
* Pirate flagships (namelist): IDName00005758 Crete, 5759 Corsica, 5760 Gibraltar, 5761 The North Sea, 5762 Cape of
  Good Hope, 5763 The Gulf of Aden, 5764 The South Sea, 5765 The Ryukyu Islands, 5766 The Black Sea, 5767 Baltic Sea
  Pirate Flagship; plus a "Pirate King" per region (5046-5055) and generic "Pirate Flagship" (5693).
* `CM0420 Caraoelle Sailboat` already exists in the 0.70 namelist (next to late-2008 Hydra/Christmas entries).
* Quest texts naming a battlefield and its ships (`NewTask.idres`, `Tasks.ini`, `ebooktask.ini`, `task.ini`):
  - Crete: "Cretan Pirates' nest is quite near the south of Athens. Their nest is actually called Crete Battlefield"
    (Tasks.ini, King's Reward 2); "Cretan Peg Leg Armed Ships ... near the Cretan Battlefield in the south of the
    Athenian open sea" (Practice Sea Battle); 10 Crete Peg Leg + 10 Crete Iron Fist (Iron Hand) Armed Ships; grapple
    and kill 1 Crete Peg Leg Ship Captain + 1 Crete Iron Hand Ship Captain (Ares Warrior Alliance).
  - Gibraltar: 10 Steel Tooth + 10 Golden Eye Armed Ships; 7 Gibraltar Steel Tooth Armed Ships; kill the Gibraltar
    Steel ("Metal") Tooth ship's captain (Traitor); 1 Gibraltar Pirate Flagship (Profession Training, level 60);
    quest -206 "Gibraltar Battlefield".
  - North Sea: 12 North Sea Jackal Armed Ships; 10 Jackal + 10 Golden Eye Armed Ships (Andy, Hamburg); 1 North Sea
    Pirate Flagship (Captain's Test; Profession Training level 70); ebook "Jackal's Doomsday" (Madeira, **Sea Battle
    41-50**): 50 Jackal + 30 Golden Eye Armed Ships; ebook "Trouble of North European Trade Route" (Sea Battle >20):
    8 Golden Eye + 8 Jackal Armed Ships in North Sea.
  - Cape of Good Hope: 20 Falcon Armed Ships; 10 Jackal + 10 Falcon Armed Ships (Cape of Good Hope Pirates);
    1 Cape Pirate Flagship (Profession Training level 80); ebook Dakar **Sea Battle 31-40** (Cape Jackal Armed
    Ships, Jackal + 10 Falcons), Las Palmas **Sea Battle 51-60** "Falcon in War" (60 Falcon + 40 Jackal).
  - Aden Bay: "There are Tiger Rank Armed Ships on the Aden Bay Battlefield" (Taking Revenge, level 70, once every
    8 h); story quest "Gulf of Aden Golden Eye Armed Ship" (logbook); Aden Bay Jackal/Falcon Armed and Raiding Ship
    names in task.ini.
  - South China Sea: 10 Skeleton Armed Ships ("can be done once an hour", Hostilities).
  - Ryukyu: 1 Ryukyu Islands Pirate Flagship (Super Fighting Quests level 70; Ares "Cut Throat"); story quests name
    Ryukyu Tiger Armed Ships, Ryuku Islands Devil Armed/Raiding Ships and Nightmare Raiding Ships (place not named).
  - Black Sea: "Go to Black Sea Battlefield to destroy 1 Crete Pirate Flagship" (Super Fighting / Fighting with Elite,
    level 80) -- the flagship name looks like a client text error for The Black Sea Pirate Flagship [estimate].
  - Baltic: no quest names the Baltic battlefield or its ships.
  - Some quests put battlefield-type ships in offshores: "Crete Jackal Armed Ship in Crete Island Offshore" (Mayor of
    Athens), so armed ships also live in Adventure Island offshores, as the research says.
* `suspend_goods.ini` DJ007123 Fleet Call: "Can be used in Oslo Haven, and North Sea War battlefield" -- the only
  0.70 text that treats a battlefield as a place with rules of its own.

### 2.2 BBO 1.9 [BBO]

* **World-map marks** (`ini/window/map/1000001.ini`, `1000003.ini`; `;0 port, 1 ..., 2 adventure island,
  3 battlefield, 4 instance`), with tooltips from `suspend/data/Suspend.ini`:

  | Mark | Name | x, y | Tooltip |
  |---|---|---|---|
  | 38 type 3 | 6109 Black Sea Battlefield | -353.9, -370.9 | Recommended Level 90 to 120 |
  | 40 type 3 | 6110 Baltic Sea Battlefield | -134.9, -676.7 | Recommended Level 40 to 50 |
  | 41 type 3 | 6103 Cape of Good Hope Battlefield | -131.2, 946.3 | Recommended Level 40 to 60 |
  | 27 type 3 (Asia) | 6108 Ryukyu Battlefield | -1911.2, -113.9 | Recommended Level 80 to 100 |
  | 28 type 3 (Asia) | 6106 South China Sea Battlefield | -1778.9, 199.1 | Recommended Level 70 to 80 |
  | commented out | Crete Battlefield (Map069) | -243.9, -236.2 | (no level line) |
  | commented out | Aden Bay Battlefield (Map075) | -544.2, 210.4 | Recommended Level 60 to 80 |
  | commented out | Gibraltar (Map070 text) | 266.3, -266.2 | Recommended Level 10 to 30 |
  | 39 type 4 | 6941 North Sea Pirates Instance | -0.9, -671.4 | "Located here is the North Sea Battlefield, Recommended Level 30 to 50"; instance entered from its eastern waters, level 50+, team only |
  | 36 type 4 | CJ001031 Straits of Gibraltar | 292.8, -214.3 | Gibraltar instance, level 40+, team only |

  "Level" in these tooltips is the BBO character/skill level; BBO bands do not map 1:1 to 0.70 Sea Battle levels.
* **Vortex entrance object**: object models `objects/3325019.ini`, `3325020.ini`, `3325021.ini`, `3325095.ini`
  (all `MODEL object\3325019` or `3325095`, an `[effect]` sub-model `effect\MOV_sx_xuanwo` / `MOV_sx_xuanwo01` with
  motive `MOV_sx_xuanwo`, textures `effect\xuanwo01\` or `xuanwo02\`, and `effect\sx_xuanwoyan` particles).
  Files: `MODELS/object/3325019.GM`, `3325095.GM`, `MODELS/effect/MOV_sx_xuanwo.gm`, `MOV_sx_xuanwo01.gm`,
  `sx_xuanwoyan.gm`, `sx_xuanwoyan01.gm`, `motive/MOV_sx_xuanwo.tsx`, `MOV_sx_xuanwo01.tsx`,
  `TEXTURES/effect/xuanwo01|xuanwo02/sx_xuanwo01.tga.tx`, `TEXTURES/object/actor/misc/sx_xuanwo.tga.tx`,
  `animation/3325019.ani`, `3325095.ani`. None exists in 0.70. Which id the BBO server spawns at a battlefield
  entrance is not in the client files (the NPC is server-placed) -- the user's screenshot 125636 shows a glowing swirl
  with a light column, consistent with this object [estimate]. If ever used, every one of these files must go into
  the client's `docs/proprietary-assets.md`.
* **No BBO scene is named after a battlefield.** No map INI, scene INI or mapped.ini entry ties `IDName00006069` to
  a scene id; the minimap label "Crete Battlefield" in the screenshot most likely comes from the server's scene/city
  name packet (our docs: SceneState carries CityName) [estimate]. BBO adds 57+ scenes (1001014-1001083, 1002610,
  1009001, 1064xxx, 1065xxx, 1400xxx, 1704005-8, ...); the sea-battle ones use `haizhanweather.ini` (海战, "sea
  battle" weather): 1001030, 1001050, 1001064 (Jiawu), 1001075, 1001083, 1002610, 1009001, 1704005. Which one hosts
  "Crete Battlefield" could not be decided offline (Q2).
* **Sea-instance UI**: `dlgSeaCopyInfo.xml` (points, difficulty, NPC refresh count, NPC counts per quadrant
  WN/WS/EN/ES) and `dlgSeaCopyReport.xml` -- for the English Channel instance per its comment, not the battlefields.
  No dialog in BBO `UI/main` is an obvious match for the "Leave" icon next to the minimap (Q3).
* `switchscene.ini` tip 29: "While on the battlefield, ammunition and medicine cabinets will not be expended" and the
  `[CorssSrvInfolib]` "Entering/exiting battlefield server" lines belong to BBO's cross-server faction battlefields
  (Petro Fortress, Labrinton Coast, Palenque, Desire World; BattleInfo.ini), **not** to the pirate Sea Battlefields.

### 2.3 User's BBO screenshots and chat logs [BBO]

* Screenshot 125907 (inside): minimap "Crete Battlefield", position -717.9, 175.6 (not world-map coordinates: the
  world-map point is -249.8, -219.8, so this is a separate scene), "Leave" icon right of the minimap, PVP icon top
  right (the normal BBO PK switch, also shown elsewhere [estimate]), open sea without land in view, two pirate ships:
  "Caraoelle Sailboat" (CM0420) hull 400/400, sail 400/400, crew 20/20, and an unnamed ship 650/650, 650/650, 30/30;
  the Caraoelle shouts "Attack the Caraoelle Sailboat!" (speech bubble). The player's ship is a level-11 starter
  hull (10,874 HP).
* Screenshot 125636 (world map): swirl/light-column marker on the sea with a ship model inside.
* `ChatRecord/ChatInfo1.txt` (2026-12-13): "...The ship has started sailing." -> "**Here is a beachhead of [Crete
  Pirates]. Be careful of battleship ambushes.**" -> "The ship has started sailing." -> "Too far away from the
  target." The prompt comes when the battlefield is entered, before the new sea scene's "started sailing" line. The
  text is not in any BBO client file (server-sent).
* `战场日志.xlsx` ("battlefield log") and `M服公共数据925.txt`, `ChatInfo5.txt`: GM schedule dumps of BBO events
  (`wPTL` Petro Fortress 佩特罗, `wLBD` Labrinton 勒办顿, `w3v3` Bloody Arena 血腥角斗场, `wPLK` Palenque 帕伦克,
  `wDW` Desire World 欲望世界, double drop / trade profit windows) and `wKrete5/6/7` = `data\GM0248.ini` on weekdays
  5, 6, 7 at 18:00. These are the timed cross-server battlefields; nothing about pirate Sea Battlefields, except
  possibly `wKrete` (a Crete event three evenings a week; content unknown, Q8).

### 2.4 Existing research [research]

* `research/sec2_sea_npcs_and_bosses.csv`: Armed Ships (10 tiers Peg Leg..Hades) spawn only in 11 sea battlefields
  and Adventure Island offshores, never on the open ocean; 4 battle rings per battlefield + flagship (Crete 1-1.5 h,
  others 1-5 h); smuggler bosses at Faial, North Sea, Cape, Aden, Nanyang, Ryukyu (Tristan's guide; 17173 2007-03-14;
  high).
* `research-070/v6/monsters_found.csv` (52pk 2007-04-12, medium): "Battlefield Pirate Leader" captain (boarding fight)
  per battlefield with battlefield grade and HP: Crete grade 2 / 621, Corsica 3 / 1024, Gibraltar 4 / 2323, North Sea
  5 / 3162 (the post swaps the Gibraltar and North Sea labels), Cape 6 / 4598, Aden 7 / 7920, South Sea 8 / 8934,
  Ryukyu 9 / 12902, Black Sea 10 / 17322, Baltic 10 / 17322. `v6/drops_found.csv`: their drops (silver, "true" grade
  weapons and armour, armour-plate and figurehead blueprints, copper/silver safes).
* `sfvc/rules_found.csv` (2008, medium): progression Crete (ship 2-3) -> Gibraltar -> North Sea (ship level 3,
  level-4 cannons); battlefields drop only cannonballs, shields, figureheads and cannons.
* `forums-en/*` (Zephyrus 2008, low): Cape pirates drop level 5-6 figureheads and cannons; "stop the boat, hold the
  cannons and wait 30 seconds to leave the battlefield" (flagship escape).
* `v6/quests_found.csv` (52pk 2004, medium): "kill 10 red-sail pirates on the Crete battlefield", needs Sea Battle 21.
* `docs/sea-combat.md` 1.2: fan bands Crete Peg Leg-Iron Hand (Sea Battle 10-15), Corsica up to Steel Tooth (15-31),
  Gibraltar Steel Tooth-Falcon (31-61), North Sea Golden Eye-Jackal (41-51), Aden Jackal-Falcon (51-61), Cape Scorpion
  (61), South Seas Falcon-Flying Tiger (61-71), Ryukyu Flying Tiger..Nightmare (71-91) (woniu, 17173; high); Black Sea
  and Baltic Devil/Hades (high).

## 3. Per-battlefield table

Entrance = the 0.70 go-to point on the world map (map2) [client]. "Scene" for all ten in 0.70: none, the world map
itself (fights move to the nearest offshore scene) [client + research]. PvP: no 0.70 file gives a battlefield its own PvP
rule; normal open-sea rules apply [client, absence]; BBO shows the usual PK switch [BBO].

| Battlefield | 0.70 entrance (world map) | BBO mark / tooltip [BBO] | Enemy ships named in 0.70 texts [client] | Flagship / boss | Level |
|---|---|---|---|---|---|
| Crete (6069) | 1000001 -249.81, -219.81 ("south of the Athenian open sea") | mark commented out (-243.9, -236.2); instanced scene "Crete Battlefield", prompt "beachhead of [Crete Pirates]", Caraoelle Sailboat 400/400/20 and a 650/650/30 ship | Crete Peg Leg Armed, Crete Iron Hand ("Iron Fist") Armed, Peg Leg Raiding/Smuggling; captains Peg Leg / Iron Hand (grapple quest); Crete Steel Tooth / Jackal Armed only in story quests (Jackal "in Crete Island Offshore") | Crete Pirate Flagship 5758 [client]; Pirate Leader grade 2, HP 621 [research medium]; flagship every 1-1.5 h [research high] | Sea Battle ~10-15 [research high]; "Practice Sea Battle" quest; ship 2-3 [research medium] |
| Corsica (6060) | 1000001 8.46, -354.43 | no battlefield mark (Corsica is a BBO adventure island "Pirate Castle") | Corsica Iron Hand Armed / Raiding, Corsica Peg Leg Raiding, Corsica Iron Fist Armed | Corsica Pirate Flagship 5759; Leader grade 3, HP 1024 [research] | up to Steel Tooth, Sea Battle 15-31 [research high] |
| Gibraltar (6102) | 1000001 257.28, -228.38 | mark commented out (266.3, -266.2), tooltip "Level 10 to 30"; replaced by Straits of Gibraltar instance mark (292.8, -214.3) | Steel Tooth Armed, Golden Eye Armed, Golden Eye / Jackal Raiding; the Steel Tooth captain (Traitor) | Gibraltar Pirate Flagship 5760 (Profession Training L60 quest); Leader grade 4, HP 2323 [research]; smuggler boss at Faial (552, -238) [research] | Steel Tooth-Falcon, Sea Battle 31-61 [research high]; quest -206 Sea Battle 11-20 [research low] |
| North Sea (6100) | 1000001 9.59, -681.92 | North Sea Pirates instance mark (-0.9, -671.4): "North Sea Battlefield, Level 30 to 50" | Jackal Armed, Golden Eye Armed, Jackal Raiding | The North Sea Pirate Flagship 5761 (Captain's Test; L70 quest); Leader grade 5, HP 3162 [research]; smuggler (-16, -640) [research] | ebook "Jackal's Doomsday" Sea Battle 41-50 [client]; "Trouble of North European Trade Route" Sea Battle >20 [client]; fan band 41-51 [research] |
| Cape of Good Hope (6103) | 1000001 -136.83, 946.59 | mark (-131.2, 946.3), "Level 40 to 60" | Falcon Armed, Jackal Armed, Scorpion Raiding, Golden Eye Raiding | Cape of Good Hope Pirate Flagship 5762 (L80 quest); Leader grade 6, HP 4598 [research]; smuggler (-141, 945) [research] | ebook Dakar Sea Battle 31-40, Las Palmas "Falcon in War" Sea Battle 51-60 [client]; drops level 5-6 figureheads/cannons [research low] |
| Aden Bay (6104) | 1000003 -552.59, 210.25 | mark commented out (-544.2, 210.4), "Level 60 to 80"; Aden port tooltip "Located in the vicinity: Aden Bay Battlefield" | Tiger Armed ("Tiger Rank Armed Ships on the Aden Bay Battlefield"), Jackal / Falcon Armed and Raiding, Gulf of Aden Golden Eye Armed (story) | The Gulf of Aden Pirate Flagship 5763; Leader grade 7, HP 7920 [research]; smuggler (-557, 226) [research] | Taking Revenge quest level 70, once every 8 h [client]; fan band Jackal-Falcon 51-61 [research] |
| South China Sea (6106) | 1000003 -1786.07, 190.00 | mark (-1778.9, 199.1), "Level 70 to 80" | Skeleton Armed (10, "once an hour") | The South Sea Pirate Flagship 5764; Leader grade 8, HP 8934 [research]; smuggler (-1742, 149) [research] | fan band Falcon-Flying Tiger 61-71 [research] |
| Ryukyu (6108) | 1000003 -1916.35, -125.22 | mark (-1911.2, -113.9), "Level 80 to 100" | Ryukyu Tiger Armed; Ryukyu Devil Armed/Raiding and Nightmare Raiding in story quests (place not named) | The Ryukyu Islands Pirate Flagship 5765 (Super Fighting L70); Leader grade 9, HP 12902 [research]; smuggler (-1936, -73) [research] | fan band Flying Tiger..Nightmare 71-91 [research] |
| Black Sea (6109) | 1000001 -375.79, -377.30 | mark (-353.9, -370.9), "Level 90 to 120" | none by name; the L80 quest asks for "1 Crete Pirate Flagship" in the Black Sea Battlefield (text error? [estimate]) | The Black Sea Pirate Flagship 5766; Leader grade 10, HP 17322 [research] | Devil / Hades [research high] |
| Baltic Sea (6110) | 1000001 -144.97, -685.64 | mark (-134.9, -676.7), "Level 40 to 50" (conflicts with research) | none in 0.70 texts | Baltic Sea Pirate Flagship 5767; Leader grade 10, HP 17322 [research] | Devil / Hades [research high] vs BBO tooltip 40-50 [BBO] |

Numbers from BBO (the Caraoelle's 400 hull, the tooltip levels) must not be used raw: BBO monster HP is 2x 0.70
(the Caraoelle would be ~200 hull in 0.70 [estimate]); BBO level bands describe a later, faster game.

## 4. What this means for the planned feature

* A faithful 0.70 battlefield is what the server already has: a world-map zone (4 rings + flagship + smuggler) whose
  ships pull the captain into the nearest offshore scene. The 0.70 data adds exact entrance points (section 3) and the
  per-battlefield ship lists above; both can tighten seacombat.json later.
* The instanced scene with a vortex entrance, entry prompt and Leave button is BBO-era. Building it would need:
  a host scene (0.70 has none; candidates are a 0.70 offshore scene or a BBO `haizhanweather` sea scene, which would
  be a new BBO asset dependency), the vortex object (BBO only, list in 2.2), and a Leave control (0.70 has one, see
  section 7). This is
  a direction decision for the user (Q1), because it departs from the 2007 game.

## 5. Open questions for the web research run

1. **Era**: were Sea Battlefields ever separate instanced scenes in the 2007-2009 English (IGG 0.6x-0.70) or Chinese
   (2005-2009) game, or always open world-map areas? When did the BBO/VC instanced "battlefield" with a Leave button
   and vortex entrance appear (patch name/date)?
2. **BBO host scene**: which scene id does BBO use for "Crete Battlefield" (and the others)? Is it one shared scene for
   all ten, or one per battlefield? Its size (the screenshot shows -717.9, 175.6).
3. **Leave button**: in BBO, what UI element is the "Leave" icon next to the minimap (which xml/draw entry), and where
   does Leave put the ship (the vortex point on the world map, or the nearest port)?
4. **Instancing**: per player, per party, or shared by everyone who enters? Can other players be seen inside? Is PvP
   (attacking other captains) allowed inside, and does it raise notoriety?
5. **Spawns**: in 0.70 (2007-2009), how many armed ships per ring, the respawn time of ring ships, aggro range, whether
   ring ships chase across the whole battlefield, and the flagship timer per battlefield (only Crete 1-1.5 h and a
   1-5 h band are known).
6. **"Battlefield" label**: where did the 0.70 client show `BattleOnOcean = Battlefield` (minimap area name, status
   bar, chat channel)? Was there a world-map area name or border when sailing into a battlefield?
7. **Entry**: did 0.70 battlefields have any entry requirement (Sea Battle level, ship level, cargo, nation amity)?
   Was there an entry message like BBO's "Here is a beachhead of [Crete Pirates]. Be careful of battleship
   ambushes."?
8. **wKrete** (BBO GM0248, three evenings a week at 18:00): what is this Crete event, and is it related to the Crete
   Battlefield?
9. **Rosters**: 0.70-era ship lists for Black Sea and Baltic (no 0.70 text names them), the Corsica band (Peg Leg to
   Steel Tooth?), and whether "Caraoelle Sailboat" (CM0420, in the 0.70 namelist) appeared in any 2008-2009 battlefield.
10. **Baltic level**: Devil/Hades (17173 2007, research high) vs BBO tooltip "Level 40 to 50" -- which applied in
    2007-2009?
11. **Black Sea flagship**: is the Black Sea quest target really "Crete Pirate Flagship" (a Crete flagship spawning in
    the Black Sea) or a client text error for "The Black Sea Pirate Flagship"?
12. **Rewards**: 0.70-era drop tables of ring ships and flagships per battlefield (figurehead/cannon grade per
    battlefield beyond the Cape line; safes; blueprints), and any battlefield-specific reputation or Sea Battle
    experience bonus.
13. **Leaving a fight**: confirm the "stop, hold fire, wait 30 seconds" exit rule (Zephyrus 2008) and whether it was
    specific to battlefields.

## 6. Files read

0.70: `resource/ini/window/map/1000001.ini`, `1000003.ini`, `map2/1000001.ini`, `map2/1000003.ini`,
`ini/window/MAPPED/mapped.ini`, `namelist.idres`, `UI/lang/china/mapped/NewTask.idres`, `ini/window/Tasks.ini`,
`task.ini`, `ebooktask.ini`, `suspend/data/Suspend.ini`, `suspend_goods.ini`, `ini/scenes/*`, `ini/objects/*`,
`UI/main/dlg/*`. BBO: the same files plus `ini/objects/33250*.ini`, `ini/BattleInfo.ini`,
`ini/window/switchscene.ini`, `UI/main/dlg/dlgSeaCopyInfo.xml`, `ini/window/map/10010xx.ini`; `ChatRecord/*`;
the two screenshots in the private reference collection. No client file was copied into the repo.

## 7. Update 2026-12-13: web research merged, Leave button found, implementation

The web research run (data/game/research-070/RESEARCH_REPORT_VOCATION_BATTLEFIELDS.md, battlefield*.csv, not committed:
research tables stay local) answers part of section 5:

* **Separate scenes per entrance [research, medium].** A Chinese closed-test patch note (17173, "Voyage_Internal 0.15",
  "December 3", year not given) says that the four entrances of a battlefield used to lead into one shared scene and
  that the update gave each entrance its own scene. The same note says that **a ship may leave a sea scene once it
  has not been attacked for 30 seconds**. It also mentions a party bug where members ended up in different
  battlefield scenes, and other players being visible in a sea-battle scene. So battlefields were entered scenes,
  shared by several captains, one per entrance. That fits the BBO screenshot. It is not certain for IGG 0.70.
* **The wreck [research, medium].** A 2004 Chinese Crete guide (sina) says that the battlefield is a fixed area
  with a wreck, and enemies get denser near it. A Thai guide from 2007-02 says that supplies are not used up inside
  battlefields, that a captain can repair in a quiet corner before leaving, and that more enemies come after
  grappling.
* **Entrances [research + client].** There is one 0.70 map2 marker per battlefield [client]. A player guide
  (tristansguide, undated) gives these points [research, low]:
  * 4 points for eight battlefields;
  * 3 points for the Black Sea (one Y has a sign error);
  * 4 points for the Baltic (all Y signs flipped).

  The guide's points all lie within 50 units of the markers.
* **Leaders [research, later version].** Snail's official tables (vc.woniu.com npc_zcsl, npc_wzc) give a named
  leader per battlefield, with NPC level, HP and drops. The Black Sea and Baltic leaders are both level 10, the top.
* **Teams [research, low].** A VCO player (mmorpg.com, 2009-03) remembers forming random teams to go to pirate
  battlefields.
* **Still open:** spawn caps, respawn times, flagship timer, PvP inside, entry requirements, the exact entry and exit
  texts in 0.70, and which ships the Black Sea and Baltic had.

**0.70 Leave button [client, RE of wn_3dwnd.dll strings and control.ini / Suspend.ini]:**

* control.ini `[Other_00000546]` (切出场景, "leave the scene") has three draws:
  * Other_00000547: normal, part12 116,53-163,99;
  * Other_00000548: mouse over / pressed, part12 173,53-220,99;
  * Other_00000549: grey, part14 455,18-502,64.
* Tooltips in Suspend.ini:
  * `Other_00000546` "Click to return to High Sea";
  * `Other_00001057` (grey) "You can't leave this scene until you have not been under attack for 10 seconds.";
  * `CanLeaveGroup2` "Click to leave the collecting field".
* The server script `CanLeaveGroup <state>` drives it: -1 grey, 0 hidden, 1 scene, 2 collecting field. The click
  sends `LeaveGroup`.

The 0.70 tooltip says 10 seconds, but the Chinese patch note says 30 seconds. OpenVCO uses 30 seconds, which is the
user's choice and the existing `LeaveSceneLockSeconds`. Which value IGG 0.70 used is open.

**How OpenVCO builds it** (docs/sea-combat.md 4c): one shared copy of the 0.70 open-sea scene 1900001 per entrance; the
entrances are the guide points (rounded onto water) with ship ranks from the guide level bands [estimate]; the 0.70 world-map
anchor ring 4000256 (as the ports) marks them, labelled "<Pirates> Instance"; the BBO entry line; the 0.70 Leave
button with the 30-second rule.

**Entrance look [BBO, user screenshot 2026-12-13 140842].** On the BBO world map ("Atlantic area"), at about
(-269.7, -222.2) next to the 0.70 Crete marker, the entrance is a glowing blue anchor on a blue ring labelled "Cretan
Pirates Instance". It is the same art as the port entrance and walk-marker anchor (screenshot 140954), which is the 0.70
world-map anchor ring 4000256 of the ports. So the vortex objects 3325019-021 (section 2.2) are not the battlefield entrance, and none is
needed.
