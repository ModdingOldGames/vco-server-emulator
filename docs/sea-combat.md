# NPC sea combat: AI, encounters, sea instances

Server side of NPC fighting at sea (Unity reads this to render it; nothing Unity-specific is sent). Code:
`src/VoyageCentury.Core/Sessions/SeaWorld*.cs` (AI, encounters, instances), `ClientSession.SeaEncounters.cs` (the
captain's side: blows, spoils, salvaged cannons), `Data/SeaContent.cs` + **`data/game/seacombat.json`** (all numbers),
`Commands/Commands/SeaCommands.cs`; bots `src/OpenVCO.Bots/Behaviours/SeaBehaviours.cs`, `SeaEvadeBehaviour.cs`.
Tests: `tests/OpenVCO.Integration.Tests/SeaCombatTests.cs`, `SeaCombatFixTests.cs`, `SeaBalanceTests.cs`.

Confidence marks: **[client]** read from the beta 1.21 client files; **[fan, high/medium/low]** fan or official guide
(sources in 1.2); **[server]** our own choice where nothing is known.

## 1. What the 2007 game had (research)

### 1.1 From the client (beta 1.21)

* **No sea instance scenes.** Every scene INI flagged `SEA` without `CITY` is an offshore scene (xx003, 42), a prologue
  sea (19000xx) or the login sea. The seven "instance" scenes (Barcelona Instance 8/13/14, Genoa Cave, Genoa Instance 9,
  Beirut Cave, Tripoli Instance 8) are `SEA CITY` scenes with `caveweather.ini`/`dockweather.ini` and 31-107 unit
  maps: walked caves with water, not sailed waters. **[client]**
* **Pirate ladder** (namelist.idres): ship captains IDName00005019-5031 *Peg Leg, Iron Hand, Steel Tooth, Golden Eye,
  Jackal, Falcon, Tiger, Skeleton, Devil, Hades, Scorpion, Terror, Nightmare*; pirate ships IDName00004901-4907 ("Light
  Pirate Ship", "Peg Leg Pirate Ship", ...); groups "... Pirate Flotilla / Gang / Fleet / Crack Fleet" (4887-4900);
  named gangs "Red Sail Jack / Black Flag Billy / Grey Shadow Robert Pirate Gang" (4908-4919, 5742-5753) and their
  flagships (5768-5776); a "Pirate King" (5046-5055) and "Pirate Flagship" (5758-5767) for each of Crete, Corsica,
  Gibraltar, North Sea, Cape of Good Hope, Gulf of Aden, South Sea, Ryukyu, Black Sea, Baltic; "Patrol Warship",
  "Medium Pirate Ship", "Pirate Flagship" (5693-5710); "BOSS Class One/Two/Three Cannons" (IDName00000580-582). **[client]**
* **Battlefields** IDName00006060-6110: Corsica, Crete, North Sea, Gibraltar, Cape of Good Hope, Aden Bay, South China
  Sea, Ryukyu, Black Sea, Baltic Sea Battlefield; UI string `BattleOnOcean = Battlefield`. No world-map mark uses them
  (the ocean maps carry only the 54 port marks). **[client]**
* **Task texts** (task.ini): ship names are *region + rank + type*: "Crete Peg Leg Raiding/Armed/Smuggling Ship",
  "Corsica Steel Tooth Armed Ship", "North Sea Jackal Raiding Ship", "Aden Bay Falcon Armed Ship", "Cape of Good Hope
  Scorpion Raiding Ship", "Ryukyu Tiger Armed Ship", and a Smuggling Ship of every rank Peg Leg..Hades for 8 regions.
  Encounters need cargo: "Take a piece of goods to sail off, or pirates won't appear" (6220201), "disguise your ship as a
  merchant ship to attract pirates" (6260501), "patrol around North Sea Battlefield with Level 5 Goods on board ... sink
  North Sea Jackal [rank 5] Armed Ships" (6070201), "Take 1 case of Level 1 Goods ... sink Corsica Peg Leg [rank 1]
  Raiding Ships" (6180201): **the level of the goods picks the rank of the pirates**. "If you are grappled by the pirates,
  you will have to challenge them to a land battle" (6300501). **[client]**
* No ambush line ("You are attacked by pirates", 遭遇, 海盗 as a message) exists in namelist/TextList/ui_template.
  "Line Passenger Ship Encounter" (IDName00005850 ..., 航线客船遭遇战斗) names passenger-ferry battle scenes that the 1.21
  client does not ship. **[client]**
* `rigging.ini [FLAGS] PirateFlagTex = 5` (flagall.tga), but S/Flag picks a folder object\flags\<n>\ (0-25); which
  one pirates flew is unknown. **[client]** Ours are chosen by data/game/ship-looks.json (4e). **[design]**

### 1.2 From fan and official sources (web, 2026-12-04)

| Fact | Source | Conf. |
|---|---|---|
| "It is possible to encounter the pirate's ship when sailing on the public sea. You can choose to bribe, or you can choose to attack. If the pirate ship's level is low, you can threaten it or escape to avoid a battle. However, if you fail, the battle is inevitable." | IGG Newbie FAQ, web.archive.org/web/2010/http://vc.igg.com/getting/index.php?ac=10&aid=2012 | high |
| "The level of pirates that the party will encounter is influenced by the average level of the goods that the party carrying with"; the ransom is split over the party, unpaid -> battle | IGG support FAQ (Wayback 2012), vc.igg.com/support/faq.php | high |
| "When the battle begins, it will turn into the scene in offing"; a successful grapple switches to a boarding scene | IGG "Fight in a Sea Battle" (getting/index.php?ac=157&aid=101); vc.woniu.com/2j/xszd_7.htm "如果在公海中遭遇海战，也会切换到近海进行作战" | high |
| NPC ships start battles themselves; the high seas carry merchant ships, patrol warships and pirates; black-sailed smugglers at night | vc.woniu.com/2j/xszd_8.htm, IGG guides | high |
| Area bands: Crete Peg Leg-Iron Hand (sea battle 10-15), Corsica up to Steel Tooth (15-31), Gibraltar Steel Tooth-Falcon (31-61), North Sea Golden Eye-Jackal (41-51), Gulf of Aden Jackal-Falcon (51-61), Cape Scorpion (61), South Seas Falcon-Flying Tiger (61-71), Ryukyu Flying Tiger..Nightmare (71-91) | vc.woniu.com/rwxj/zmrw.html, hhsj.17173.com/mission/zhanmeng_1.htm | high |
| Sinking: salvage figurehead, cargo, silver; boarding: blueprints, cargo, silver; higher blueprints and sail-dye canvas from pirates; reputation for pirates | vc.woniu.com/xsrm/cjwt.html, hhsj.17173.com/guide/14.htm, IGG Newbie FAQ | high |
| Ramming and boarding need sea battle 4, the stunt and shipyard gear; boarding is won by killing the captain or cutting the backstay | woniu/IGG guides | high |
| Sea instances came **after** 2007: Hurricane Island (30 Nov 2007, mostly land), Maltese Coast 2010, English Channel 2011, Cretan Pirates / Gibraltar Strait / North Sea 2011-12, Portobello 2014, Jiawu Bay 2018 ("6 sea and 16 land instances") | en.wikipedia.org/wiki/Voyage_Century_Online, mmohuts.com | high |
| Crete Pirate instance: east of Crete, class 15, team, boss Iron Hand Edward's flagship, quest "sink 3 Golden Eye-class ships of Edward's fleet"; Gibraltar: class 40, two camps with shore cannons, 10 Ottoman ships, 3 flagships, 3 pirate groups, boss General Bali Pasha's "Allah"; North Sea: Skagerrak, class 50, boss Karl Emmanuel's "Zeus"; Malta: Hassan's and Piali Pasha's flagships | vc.woniu.com/rwxj/fbrw.html, mmohuts.com/news/voyage-century-adds-new-instance | high (names), medium (layout) |
| Open-sea bosses (late 2007/2008): LASH ship, Carvel, Gunboat; cannot be grappled; drop chests | IGG "New Bosses Coming Soon" guide (ac=157) | medium (date) |

### 1.3 External research report (RESEARCH_REPORT_2007.md, research_2007/tables/sec2_*.csv, 2026-12-04)

Rows with high/medium confidence replace the earlier guesses (each WorldSpawns entry in seacombat.json carries the row's
source URL and confidence):

* **Sea Battlefields are world-map zones**: 4 "battle rings" each (coordinates on the world map: Crete (-249,-220)..,
  Corsica (21,-336).., Gibraltar (276,-223).. + smuggler at Faial (552,-238), North Sea (23,-653).., Baltic, Black Sea,
  Cape, Aden, Nanyang, Ryukyu) with continuous Armed Ship spawns and a flagship every 1-5 h (Tristan's guide, 17173
  2007-03-14) [high]. **Armed ships spawn only in the battlefields and Adventure Island offshores, never on the high seas**
  [high] -> encounters bring only Smuggling and Raiding ships.
* **Bands corrected**: Black Sea and Baltic are high (Devil / Hades), not low/mid as guessed [high]; Crete Peg Leg / Iron
  Hand / Jackal [high].
* **14 Group-1 pirate bosses lured by trade goods** at world-map points (Barbarossa II left of Crete, Emanuel Wynne,
  Klaus Stortebeker, Francis Drake, ... William Kidd), hull/sail/crew per boss, respawn 20-60 min (2005 roster + Fandom
  stats) [medium]. Privateers needing negative nation amity are treated as lured bosses (amity not modelled).
* **6 Group-2 sea world bosses** patrolling between ports with post-maintenance timers (Ganj-i-Sawai Suez-Aden-Bombay,
  Gothenburg Stockholm-Oslo-London-Bordeaux (anchor, first ~10h30m, respawn 6h54m30s), John Hawkins, Bartholomew Roberts,
  General Charlie Will, General Cruz; 17173 2007-11-27) [high]; first spawn counted from server start.
* **Raider bribe** is reduced by the Eloquence stunt Negotiation (交涉术, US_NEGOTIATE; highest in fleet, 4:3:3 split in a
  3-ship fleet) [high]; the per-level percentage is ours [server]; the fleet split is not modelled.
* NPC traffic classes (short/long-range trade ships, patrol ships chasing red-name players, escort frigates) [high]: modelled as ambient world-map traffic, see 4d; the navy patrol
  for wanted captains is also modelled as an encounter.
* Boarding in 2007: captain + 5 sailors a side on deck, won by killing the captain, breaking rudder/mast or cutting the
  hooks [high]; built here as the deck fight (docs/research/boarding.md).
* Conflicts noted: the table's Baltic z values (+670..+689) and one Black Sea z (+377) contradict the port positions
  (Stockholm z -730, Istanbul z -325) and are read as negative.

So 2007 PvE at sea was **encounters with ranked NPC ships** (bribe, threaten, flee or fight; the battle moved offshore)
plus quest kills; the **sea instances** remembered from the game are later content. They are built anyway (user memory
and the later sources), hosted in 1.21 offshore scenes.

## 2. NPC ship AI (`SeaWorld.Ai.cs`, seacombat.json `Ai`)

A seanpcs.json ship without `"Ai"` holds its station and only fires back (siege barbettes and defenders). `"Patrol"`
ships sail and fight when attacked (the Athens Offshore training pirates 901/902, wander 25); `"Hunter"` ships also
attack. The clock runs every `TickMilliseconds` (500) under the world lock, only for scenes with a captain at sea.

* **Position**: each ship has a `Mover` (the dead reckoning of players' ships). Every new leg is broadcast as a 0x27
  PlaceObject with destination, speed, previous and new heading and turn rate (`SeaNpcState.PlacePacket`), exactly like
  a player ship move, so the original client and Unity show it sailing; a ship coming into view gets its current leg.
* **Patrol**: random water points within `WanderRadius` (80) of home at `PatrolSpeedPercent` (55 %), pausing 3-10 s;
  points must be open water in line of sight on the sea mask (`SceneNavigation.ForMovement(atSea)`).
* **Aggro**: hunters take the nearest captain within `AggroRadiusBase + AggroRadiusPerRank x rank` (70 + 6/rank;
  instance ships at most 0.9 x the instance radius). Pirates spare wanted players (`PiratesSpareWanted`; the VKen85 FAQ:
  Crete Cove pirates leave notorious players alone), navy ships attack only them. Message "The X (level N) turns toward
  you and runs out her guns!". A patrol ship hit by a player hunts him for `AggroSeconds` (30).
* **Pursuit and manoeuvre**: beyond 0.85 x cannon range the ship closes to `StandOffPercent` (60 %) of its range;
  inside it sails across the line of sight keeping the side the target is on (opening the distance inside half the
  stand-off). Legs go around land with A* (first waypoint). Orders are re-sent at most every `SteerSeconds` (1.5).
* **Firing**: reloaded, in range and the target within the battery's arc (FireAngle/2 + `FireArcSlackDegrees` (3) off
  the beam, the same rule as the players' guns, section 10): a broadside of `Cannons` balls at `HitPercent`
  (`ClientSession.TakeSeaVolley`, packets unchanged).
* **Ram** (Armed ships): straight at the target inside 0.6 x range; from `RamReach` (12) a charge (`SeaWorld.Ram.cs`, at her
  sailing speed and her own rate of turn, re-aimed every 0.15 s, at most `RamChargeSeconds` 10 s) that strikes when
  the hulls meet ("Hull sizes" below; `RamContactDistance` 7 at least): **speed x the rammer's largest hull / 75**
  (`CombatRules.RamHull`, measured on BBO, docs/bbo-sea-1229.md), nothing to sails or crew; the pirate's own hull loses a
  tenth of the blow as before. Our limits [server]: at most 13.3 of speed count (`RamSpeedMost`, BBO's fastest ship), a pirate's
  ram does at most 3 a level x (1 + speed / 10) (`NpcRamHull`; felt from rank 6 up, where the plain rule struck up to four times
  as hard as before and turned fights of the captain's own level from won to lost), and no ram takes more than half of a
  captain's whole hull (`RamOnCaptain`), so one blow never sinks a whole ship; `bump` effect
  and `Bumping` glow, then sheers off; every `RamSeconds` (20; half that after a missed charge). A captain's own ram
  (`ClientSession.SeaRam.cs`) follows the same rule from up to 500 units; after 3 s a click on the sea breaks it off.
  Before 2026-12-29 a charge ran at 160 % speed with twice the turn rate, and cost recoil and crew.
* **Turn rate** (`SeaContent.TurnTenths`, tenths of a degree a second): 60 for the lowest ranks up to 140 for the great
  captains, by the ship's kind and rank as on BBO. Before: 180 for all.
* **Board** (Raiding ships): only with `BoardCrewAdvantagePercent` (130) of the target's healthy crew and only after
  `BoardAfterSeconds` (45) of fighting or with the target's hull under `BoardTargetHullPercent` (50 %), so the guns soften
  a ship first; at `BoardReach` (14) the hooks fly (`hook` effect, SeaEvent `Grapple`), both ships are hauled alongside
  over `GrapplePullSeconds` (2.5 s, until the hulls touch, `BoardAlongsideDistance` 6 at least), then `BoardingRounds` (3) of crew fighting (`SeaWorld.BoardingFight`), 100 + 10 x rank
  against 100 + 5 x the captain's Sea Battle; a crew beaten to its last healthy man loses the boarding, which counts as the ship sunk (the normal sinking, then back to port by itself after 4 s; owner decision 2026-12-21, before "takes your ship");
  every `BoardSeconds` (30). Before, a raider with one sailor more grappled the moment it arrived. The 2007 deck scene and
  land duel do not exist in the beta: resolved in place [server].
* **Hull sizes** (`SeaWorld.Hulls.cs`, `Data/ShipHulls.cs`, data/game/ship-sizes.json): length, beam and place of the middle
  of every hull at the water, measured from the models, 0.70 and our own alike **[client]**. A hull is a rounded bar along
  the heading. Rams strike and boarders lie alongside where the two hulls touch as they lie, players' and NPC ships'
  alike; the reach of the ram (12 / 18) and of the hooks (14 / 25) grows by what the hulls are larger than the old contact
  distance (7 / 6), so the open water it spans stays the same. Before, every ship struck at 7 units between the middles,
  and large hulls lay in each other. Damage, crew and timings are unchanged. Ships that lie across each other when the
  hooks fly are fended off to alongside. A rammer backs off astern before she turns, and no ship charges or throws hooks
  through another NPC ship. NPC ships keep `KeepClearDistance` (4) **[estimate]** of open water: the ship with
  the higher number gives way early, the other only when it gets close; a captain may sail as close as he likes. A ship
  that appears where another lies is put down beside it. Nothing of this applies on the world map, and a player's ship is
  never stopped by a hull. A new ship model needs a line in ship-sizes.json (test `Every_hull_in_the_game_has_a_size`).
* **Flee**: under `FleeHullPercent` (20 %; bosses and rank 1 pirates, `Ranks[].FleePercent` 0, never [server, SEA-07: a sunk
  ship is what the first sea tasks count]) the ship runs straight away; past 2 x aggro (encounter ships:
  past `EscapeDistance`) it is gone: "The X escapes." A ship still chasing when the captain gets `EscapeDistance` away
  reads "You have outrun the X." (the outrun line used to follow a pirate's own flight too).
* **Leash / return**: a chase ends past `LeashRadius` (240; instance ships 1.6 x radius) from home; the ship sails home
  and is repaired after `RepairAtHomeSeconds` (20).
* **Sinking / respawn**: sink packets as before; respawn puts the ship back at home, full, patrolling.

## 3. Pirate ladder (`Ranks`, `Kinds`)

13 ranks with the client names; Level = sea battle level from the fan bands (8, 15, 25, 35, 45, 55, 65, 75, 85, 95, 100,
110, 120) [fan anchors, server interpolation]. Numbers [server]: hull/sail 60 % and crew 80 % of the warship class of
tier rank-1 (ships.json Classes), cannons per side 60 % of that class's half battery, cannon by grade (Cannon ..
Dictator Cannon), round / armour-piercing / quality AP shot, hit 55 % + 2/rank, armour 4 (hull) / 3 (sail) per rank,
speed 9-15, silver 150 x rank^1.6, models the warship line 2011001..2011016.

Kinds [client names, server numbers]: **Smuggling** (80 % hull, 75 % guns, faster, 130 % silver, cargo), **Raiding**
(78 % hull, boards, 115 % speed), **Armed** (130 % hull, 125 % guns, 150 % armour, rams). **Elite** x2 hull, x1.5 guns, x3 silver
and experience; **Boss** x5 hull, x1.5 guns, x2.5 crew, x10 silver and experience, never flees.

## 4. Random encounters (`SeaWorld.Encounters.cs`, `Encounters`)

* Where: the high seas 1000001/1000003 and offshore scenes (not instance scenes, not prologue seas). Off with
  `config/emulator.json` `SeaCombat.Encounters: false` or seacombat.json `Encounters.Enabled`.
* Dice: every 100 units sailed `ChancePercentPer100Units` (2.5 %) x region danger (open sea 40 %, battlefields
  100-150 %) x cargo (no trade goods aboard: 20 %). Cooldown 120 s; none while one is pending or afloat. `Seed` fixes
  the dice (tests replace `SeaWorld.Random`).
* Region: on the high seas the battlefield of the nearest anchor port within 120 world-map units (economy.json port
  positions); in an offshore scene its port's region (Crete/Corsica islands by scene group). The ten regions are the
  client's ten Battlefields, rank ranges from the fan bands (Baltic, Black Sea [server]).
* Rank: the **average level of the trade goods aboard** (IGG FAQ), clamped to the region. Without goods the pirates are
  opportunists sized to the captain: min(1 + Sea Battle / 12, ship level + `NoCargoRankAboveShipTier` (1)), capped by the
  region's top rank but not raised to its bottom [server] (before, a Sea Battle 12+ captain on a starter ship met rank 2+
  and could not win). Either way the rank is **never above the ship's level** (`RankCappedByShip`; a starter ship counts as
  1), below the region's lowest rank too, and a **single Raiding ship** comes (`GroupsFromRank` 0 = no groups, before 1-3
  ships from rank 3; before, 3 of 7 were smugglers). Owner's decision 2026-12-25 after BBO; what was left out of BBO's rules
  (ramming raiders, no attack on an empty hold, sturdier smugglers) and the figures stand in
  docs/research/bbo-deep/sea.md section 15. The passages of the offline captains (ActivitySimulator) follow the same rules.
* **Ships for tasks** (`SeaWorld.QuestShipFor`, [server]): when an unfinished hunt in the journal names a Raiding or Smuggling ship
  that belongs to the region's ranks and the ship that would attack here does not count for it (too high a rank for the
  captain's ship, a smuggler, or so weak that she turns away), every 100 units also roll `QuestShipChancePercentPer100Units` (3 %) x
  region danger, with any hold, on a quiet time of their own, and she comes at the latest after `QuestShipSureSeconds` (600) under way in her
  waters (the dice go by distance, and the world map is sailed far more slowly than an offshore scene). The ship **does not attack**: SeaEvent `Quarry` and a ShowQBox "... Give
  chase and fight?" whose yes is `PirateAnswer 0` and whose no is `PirateAnswer 1` (0 = fight, 1 = let sail, as with a demand).
  No answer, a fight with somebody else, sailing away or another scene let her go. An open task therefore neither adds
  attacks nor wards them off. The open journal is read each time, so tasks taken before this rule are served too.
  She has the **name and look of the task's rank but the strength of a pirate of at most the captain's ship level**
  (`QuestShipRankCappedByShip`, `TradeRules.QuestShipRank`; a starter ship counts as 1, and she is never stronger than her
  name): level, hull, guns, crew, silver, experience, drawings and goods all follow the rank that comes [server, 2026-12-25].
  Win shares per ship: docs/research/bbo-deep/sea.md section 15. The autopilot
  leaves the box to the player; a playerbot gives chase on a sound hull. The sea chart's "where" marks count these waters.
* **Protecting Flag** (SeaProtect): while one flies no encounter rolls (navy patrols for wanted captains excepted).
  Reborn hands out none (rc10): every flag is a timed article, so `no-cash-shop.json` takes them off all sources.
* **Threaten**: pirates `ThreatenLevelMargin` (20) levels below the captain's Sea Battle turn away.
* **Bribe**: else a ShowQBox "Pirates! ... demands N silver coins to let you sail on. Pay them?" with yes/no commands
  `PirateAnswer 1` / `PirateAnswer 0`; N = `BribeSilverPerLevel` (25) x level x ships; no answer in `AnswerSeconds` (20)
  = fight; paying with too little silver = fight. The demand also ends when the captain answers from the chat line
  (`/bribe [pay|refuse]`), when shots are exchanged before an answer (attacked, or he opens fire: battle joined), when he
  gets `SlipDistance` (320) away from where the pirates were sighted ("You slip away before the pirates close in", no fight)
  or changes scene ("The pirates lose sight of you"). On every path but the box's own buttons the server resolves the box:
  `SeaEvent BribeClosed <reason>` and an `MBox` with the outcome, which replaces the Yes/No question in the client's one
  message box (0.70 UILogic_Main registers MBox, QBox and ShowQBox on one dlgMessageBox and resets it for each; live
  2026-12-06: "You paid 200 silver coins. The pirates sail off." / "You gave no answer: the pirates attack!" with one Yes
  button); after a scene change the MBox waits for 0x0f SceneLoaded or 2 s (`SeaWorld.CloseBribeBox`, BribeBoxTests).
* **Battle**: on the high seas the captain is moved to the offshore scene of the nearest port mark ("The battle moves
  to the waters off X", X = the port the offshore scene belongs to, `ClientSession.SeaPlaceName`; it used to print the
  link caption, "waters off To Crete") and the pirates appear `SpawnDistance` (220) away, already hunting him; in an
  offshore scene the same. The first ship comes ahead of him or abeam (within 100 degrees of his course), never behind his
  back; the others of a group are fanned out behind it, 30 further and about 25 aside each. 220 lies outside every ordinary
  gun (Cannon 150, Howitzer 195), so both sides sail a few seconds before the first shot (it was 75, which started a
  fight in the middle of the fire; Soldier96 2026-12-26). Two captains meeting in an open-sea battle start 220 apart.
  Encounter ships (ids 960000-989999, `Transient`) chase only their quarry, give
  up past `EscapeDistance` (465, the start distance plus the old way to flee of 245: "You have outrun the X", or "The X escapes" when it was the one running), vanish when he
  leaves or sinks or after `DespawnSeconds` (300) untouched ("loses interest and sails off"), and never respawn.
* **Wanted** captains meet navy Patrol Warships (rank 2 + notoriety, no bribe).
* Kinds: Raiding only (`EncounterKinds`); the bribe is cut by `NegotiationPercentPerLevel` (5 %) per level
  of the Negotiation stunt (US_NEGOTIATE), at most 50 %.
* GM / QA **`/encounter`** (SeaCommands.Slash): an encounter for the captain now, through `BeginEncounter` (bribe box,
  fight, navy for wanted captains), whatever the dice, cooldown or newcomer protection say; refused when not afloat at
  sea or while one is pending or afloat. Used by the "Auto Navigate" tests (AutoNavigateTests).
* **Auto Navigate** (OpenVCO client feature; logic in OpenVCO.Bots `Navigation/VoyagePilot.cs`, `PortDirectory`): the
  player picks a port on the high seas; the playerbot Navigator sails to the port's berth beside the Docker. Any SeaEvent
  Ambush / Fight / Aggro / Engaged / Rammed / Boarded / BattleMoved, a ShowQBox (the bribe), the English alert lines, a
  hull loss, a world order of the player's own, provisions running low, hull under 30 % or a failed scene change stop it
  at once; it stays stopped until the player resumes (never by itself). The Navigator keeps its intermediate waypoints
  out of other walk-in exits' reach (the server's widened sea-exit reach), so the Athens - Istanbul route no longer
  sails into the Thassos mark on the way.

GM / QA: `/encounter` starts an encounter for the captain at once through the same path as the dice; kind words force one
ship each (`/encounter armed raiding`: an Armed ship that rams and a Raiding ship that boards; such forced pirates never turn
away from a strong captain). Checked live in the original 0.70: one ram ("rams your ship!", hull -43, sailors wounded), then
the raider boarded the undefended deck and took the ship (AUDIT 102).

## 4b. World-map NPC ships (`SeaWorld.Ocean.cs`, `WorldSpawns`)

* Built the first time a world map is sailed: 10 battlefields (37 ring/smuggler ships + 10 flagships), 14 lured bosses,
  6 world bosses = 67 ships on the two world maps (ids 940000+), kind 0x6a toy ships, speed x0.4, aggro 8 and wander 4 world-map units.
* Ring ships hunt; lured bosses hunt only captains with trade goods aboard; world bosses sail their port route back and
  forth (A* on the world map's sea mask) and fight only when attacked; smugglers are passive.
* **Engagement**: when a hunter reaches a captain, or a captain clicks a world-map ship within 3 x aggro, the captain is
  moved to the nearest port's offshore scene and a battle copy of the ship (same name, hull, crew, loot; transient,
  `OriginId`) comes for him; the map ship disappears meanwhile. Copy sunk -> the map ship returns after its respawn
  (drawn between RespawnSeconds and RespawnMaxSeconds); captain escaped -> after `OceanReturnSeconds` (60).
* Loot tables: `flagship`, `lured-low/mid/high`, `world-boss` (treasure goods, drawings, boss cannons).

## 4b2. World-map ports and drifters (`ClientSession.WorldPorts.cs`, `SeaWorld.Drifters.cs`)

What 0.70 has: both world-map scene inis (1000001-1000004) preload `object\4000284` ("公海城市", high-seas city: a hidden
main model and a TECHNIC 11 MotiveFactor80 column, textures glooow / goool, motive 4000284) and `object\4000256`
("锚特效", anchor effect: tagbig, a blue anchor over a glowing ring, TECHNIC 11); 1000001 and 1000003 also preload
`object\4000276` ("货物", cargo: the crates-and-barrels wreck of 4000198 "沉船货物" at 1/22 scale, TECHNIC 10 Motive).
* **Port marks.** ContentGen reads the 0.70 `ini/window/map2` world coordinates. They include Athens
  `(-229, -267.80)`, Jejudo `(-1854.92, -180.36)`, Ulleung `(-1901.41, -258.48)`, and both ends of the Cape
  of Good Hope and Magellan Strait passages. The chart and the [player guide](https://tristansguide.weebly.com/cities-info.html)
  put Faial around (552, -226) and Santa Maria around (546, -251). The terrain label names are reversed.
  The Birthplace and Practice waters passages were removed (Soldier96 rc8 WORLD-01): 1000002 "Birthplace Sea" and
  1000004 are the 0.70 newbie tutorial seas (newplayertask.ini [11], map/1000002.ini mark IDName00006144 "Birthplace"),
  reached only from the prologue, never from the main world map; the generator had invented passages off Athens.
  * The anchor ring 4000256 is the world-map link itself and shows the door cursor. It sits off the pier or beach
    [visual estimate from the 0.70 scene meshes]. Links without a fitted shoreline marker use the navigable approach.
  * Ports with an offshore dock also have the beacon 4000284. It floats directly above the rendered town with clearance
    from the buildings [visual estimate from the 0.70 scene meshes]. Where there is no town model it uses the chart
    coordinate. Its anchor cursor identifies the option to sail to the navigable approach and dock directly.
    Both orders require the hull to get within 0.85 chart units of the reachable water nearest the anchor.
    They respect the scene lock and can be cancelled by steering elsewhere or stopping. Sailing across a marker
    or stopping there leaves the player at sea.
* **Departure.** A Docker's Set sail menu offers High Sea for the world-map departure and Offshore for local waters,
  where those links exist. Both choices go through the ship readiness and scene lock checks. Departures from
  the Docker or the offshore exit use the same harbour approach. The ship starts 1.65 chart units from the
  ring toward open water when possible. Both distances are estimates. The 61 fitted rings have a reachable
  approach within 3.5 units on the 0.70 navigation grid.
* **Helm.** Player ships use straight legs with an immediate heading change on the world map. Routes still follow
  navigable water. The [VCO footage at 2:41–2:51](https://www.youtube.com/watch?v=6pdUY3WLc24&t=161s) shows a
  HUD speed of 13.2 and about 28.1 map units covered in ten seconds. The position rate is therefore approximately
  0.2125 map units per second per HUD speed point. The footage shows a tier-9 Colossal Mediterranean Oar Sailboat with 136 square, 1 fore-and-aft
  and 25 oar power at 48:41, and Voyage 110 at 49:38. `World.WorldMapPlayerSpeedPercent` defaults to 53.4 percent
  of the ship's normal speed before that conversion. This fits the supplied BBO Beirut–Athens reference
  (Armoured Battleship, 170 crew, Voyage 16, HUD 11.9–12.5, 82 seconds). The percent is a calibration estimate,
  and the existing propulsion, sail setting, condition, crew and cargo rules still determine each ship's speed.
* **Drifters on the world map.** Each world map floats `PerMap` of each drifter kind (16 Drifters, 5 Wreckage Drifters
  [estimate]) along its sea lanes: each port to its two nearest neighbours on the same map, lanes over 700 units left
  out (29 lanes on the west map, 25 on the east), at 20-80 % of the run and up to 20 units aside, on the main water with
  open water around. They do not sail or fight and are not taken offshore like the NPC ships: a click (or Force Attack)
  sails the ship alongside (4 world-map units). Since Soldier96 rc8 WRECK-01 a wreck that holds anything takes the ship
  into a salvage scene (`ClientSession.Salvage`): her own copy of the open-sea scene 1900001 (as the open-sea battles,
  4b3), where each find floats as its own 0.70 "Goods in Wreck" crate (objects/4000198.ini [IDName00004942]); a click sails
  to a crate and the crew fishes it out within 18 units [estimate], one at a time (0.70 fun18 Pick Up "retrieves ... the
  Articles surrounding the Ships"). When the last crate is in, the ship sails on from the world-map spot after
  `ClearSeconds`; Leave does it at once. No 0.70 sound ini has a salvage cue: the scene change starts 1900001's own
  SOUNDPEACE track 1042_1 [estimate that this is the music the tester remembers]. An empty wreck still breaks up where it
  floats ("Your sailors find nothing of use in the wreckage."). They come back on the same spot after 20-40 / 40-80 minutes. Model 4000276 on the world maps,
  4000198 offshore (treasures.json `Rules.Drifters` `OceanModel` / `Model`).
* Seen in game 2026-12-13 (Unity client, own server): the Athens and Lisbon beacons put the ship in at the pier of
  Athens Port / Lisbon Port directly; a world-map Drifters wreck broke up alongside; the offshore drifters float as
  4000198 (audit-shots/worldmap-drifters-dock/01-09).
* Tests: `WorldMapPortsAndDriftersTests` (rings and beacons on the west map, the beacon refused right after an attack,
  Athens and Lisbon beacons dock directly without entering the offshore scene, the ring still goes offshore; drifter
  count, models, spread and a Wreckage Drifter broken up alongside on the world map).

## 4b3. Open-sea battles (`SeaWorld.OpenSea.cs`, seacombat.json `Encounters.OpenSeaBattles` / `OpenSeaScene`)

Soldier96 rc8 SEA-03: a fight begun on the High Seas (an encounter, a world-map NPC ship engaged, or two captains at
war) used to move into the offshore scene of the nearest port, with its coast and every other ship there. Now each such
fight gets its own managed copy (InstanceDirectory) of the 0.70 open-sea scene 1900001 (the battlefields' host scene),
holding only the engaged ships. Ships meet at the scene's open-water centre (`BattlefieldCentre`); two captains start on
opposite sides. The return spot is kept (also in the save, `CharacterRecord.SeaBattleReturn`, so a relog inside comes
back to it). Leave (CanLeaveGroup / LeaveGroup) works once the ship has not been attacked for `LeaveQuietSeconds`; when no
enemy ship is left the ship sails on by herself after `ClearSeconds` (5 s [estimate]) with "The waters are clear: you
sail on.". Empty copies close after 10 s. Fights begun offshore stay offshore (IGG "it will turn into the scene in
offing"). [server: 0.70's own choice of battle scene is not in the client files; tester's report and user decision]

**Battle music** (AUDIO-02): the server sends the script `BattleMusic 1` when the captain's ship is in a fight
(attacked within `LeaveSceneLockSeconds`, or an NPC ship of the same scene/copy has her as target) and `BattleMusic 0`
when that ends or the scene changes (`ClientSession.BattleMusic`). The client plays the scene ini's SOUNDATTACK track
(world maps 1040_1, most offshore scenes 1024_1, others 1012_1, 1900001 1042_1) while it is on, SOUNDPEACE otherwise.


## 4b4. Sea toggles on the shortcut bar: Auto fire and Pick Up (`ClientSession.SeaToggles.cs`)

Both are 0.70 Command window functions (resource/ini/window/fun.ini), so their icons and names are the 0.70 ones, loaded
from the user's client at runtime; no BBO asset is used.

- **Auto fire** = fun21 `AutoCannon`, Sea only, two icons: `interface\function\AutoCannon.tga` (off) and
  `AutoCannonClose.tga` (on), tooltips Suspend `AutoCannon` / `AutoCannonClose`. "AutoCannon 1|0" (or bare "AutoCannon",
  which flips it) switches it; no selection is needed any more. While on, every combat tick each battery fires by itself when
  it is reloaded and an enemy ship is inside that side's arc and range with clear water between: the port guns may fire at one
  ship and the starboard guns at another. Enemies are every hostile ship in the scene, whether or not it has noticed the
  captain: pirates (battlefield, instance, offshore), sea monsters, siege defences he may attack, his own or his team's
  encounter ships. A nation's ship or a peaceful one (all traffic of the world map, and the navy after a wanted pirate) is
  chosen only when the captain attacked her by hand or she has struck him first: her first volley, ram or boarding at him, hit
  or miss, not her turning towards him (ClientSession.HoldsFire; 2027-01-01). Hostile amity or notoriety alone is not enough.
  The first broadside back is announced once a battle; so is the first one at a ship he attacks himself, with its cost. The sign for the client and the autopilot is
  the ship's property GunsHold (1 = no automatic fire). Drifters, salvage crates and other captains' encounters are never chosen. No manual target is ever needed: the ship under fire and the selected ship are
  preferred, then ships hunting him, then the nearest, each battery choosing among the ships in its own arc; when one sinks
  the battery takes the next by itself. (Until 2026-12-18 only ships already hunting him counted, so in a battlefield
  nothing fired until the player targeted a ship by hand: pirates whose aggro radius is below gun range, or that spare a
  protected or wanted captain, never "noticed" him.) Ashore the toggle
  switches itself off. The auto battle script's client auto fire (`WorldController.SetAutoFire`) still works as before and
  goes through the same per-side reload clock, so a battery never fires twice; turning the toggle off stops both.
  [server: how the 0.70 server chose targets is not in the client files]
- **Pick Up** = fun18 `PickUp` (name `Other_00000957`, `interface\function\collect.tga`, "retrieves the lost Characters or
  the Articles surrounding the Ships"). Made a toggle [OpenVCO]: while on, the ship sails to the nearest floating
  "Goods in Wreck" crate of a salvage scene (4a WRECK-01) and fishes it out, crate after crate; switching it on also fishes out
  every crate within reach. 0.70 has one icon only, so the "on" state is drawn tinted green. Sunk enemy ships still put their
  spoils straight into the bag / hold (nothing floats), and the land "Auto loot" option is not touched.
- The server tells the client the state with the script `SeaToggles <autofire> <pickup>` (0/1) for the bar and Command window
  icons, on every change and again after every scene load (0x0f SceneLoaded at sea), so the icons stay in step with the
  server across battlefields, offshore battles, instances and logins.
- **Default placement:** both go on the sea shortcut bar once per character (`CharacterRecord.SeaTogglesOnBar`): F11 / F12 of
  page 1, or the first free cell. A player who removes them keeps them removed. Since the land/sea bar split they are two of
  the sea bar's defaults (with the sea attack on F1): `ClientSession.Hotbar`, docs/protocol.md "Shortcut bar".

### 4b5. Reference video check (2008 sea battle)

Reference only: YouTube "Voyage Century - Sea Battle" (uploaded 2008-03-19, 100 s; a starter smuggling ship fighting the
"Crete Peg Leg Smuggling Ship" off Crete, English client of the 0.70 era). Nothing from it is in git; side-by-side shots are
in the local QA folder.

- **Reload, starter ship:** measured at 4 frames/s (resolution +-0.25 s) from the hit floaters: the enemy's volleys at
  about 20.0 / 25.0 / 30.25 / 35.25 s and the player's hits at about 22.0 / 27.25 / 37.5 s (one miss between) give
  **about 5.0-5.25 s per battery**. Ours: the grade-1 cannon IDName00000579 reloads in **5.0 s** (seanpcs.json, the
  2008 Chinese data ShotTime 5000, "confirmed" in content-sources.md). They agree: kept at 5.0 s. The chat also shows the
  0.70 refusal "[Prompt] Left cannons are reloading and can not fire yet!" when a reloading side is ordered to fire.
- **Target marker:** the selected ship carries the gold fleur-de-lis over its mast (control.ini top.tga marker, which the
  client already draws). The video also shows a thin pale double ellipse on the water around the selected enemy. No 0.70
  file was found that names it (searched objects, specialeffect*.ini, the DLL strings; the nearest art is
  TEXTURES/quan1.tga, used by effect/DefenceCondition.gm). Not added: it may be the 0.70 engine's own selection ring
  drawn from a texture we have not identified [open].
- **Name and bars:** hovering shows the ship name with three bars under it (hull red, sail grey, crew teal) like our
  NpcShip plate; the selected target also shows in the top-centre target frame (portrait, name, three bars).
- **Damage floaters:** three numbers side by side over the hit ship, "-15 -15 -0" (hull, sail, crew), pale tan serif
  digits; "Exp+26" in yellow over the own ship. Ours uses the same bitmap digits and order (WorldLabels floaters).

## 4c. Sea battlefields (`SeaWorld.Battlefields.cs`, seacombat.json `Battlefields`, `BattlefieldRules`)

Research and evidence: docs/research-battlefields-070.md (section 7 has the 2026-12-13 update). The design is BBO-style:
an entered sea area, decided by the user (2026-12-13), backed by the Chinese closed-test patch note "one scene per
entrance".

The table below lists each battlefield's entrances and ship ranks (rank 1 Peg Leg ... 10 Hades). Coordinates are
world-map units [guide, low]; ranks are from the guide level bands [estimate].

| Battlefield | Map | Entrances (x, z): rank | Flagship (rank) | Pirates (entry line) |
|---|---|---|---|---|
| Crete | 1000001 | (-249,-220):1, (-262,-220):1, (-246,-202):2, (-263,-202):5 | Crete Pirate Flagship (4) | Crete Pirates |
| Corsica | 1000001 | (21,-336):1, (22,-350):2, (8,-354):3, (9,-336):3 | Corsica Pirate Flagship (4) | Corsica Pirates |
| Gibraltar | 1000001 | (276,-223):3, (272,-231):4, (261,-219):5, (256,-228):6 | Gibraltar Pirate Flagship (6) | Gibraltar Pirates |
| North Sea | 1000001 | (23,-653):4, (7,-665):5, (23,-678):5, (9,-682):6 | The North Sea Pirate Flagship (7) | North Sea Pirates |
| Cape of Good Hope | 1000001 | (-138,956):6, (-127,953):6, (-136,946):7, (-128,937):7 | Cape of Good Hope Pirate Flagship (8) | Cape of Good Hope Pirates |
| Aden Bay | 1000003 | (-553,209):5, (-550,221):5, (-540,201):6, (-533,210):6 | The Gulf of Aden Pirate Flagship (7) | Aden Pirates |
| South China Sea | 1000003 | (-1765,194):6, (-1772,210):6, (-1788,202):7, (-1786,190):7 | The South Sea Pirate Flagship (8) | South Seas Pirates |
| Ryukyu | 1000003 | (-1902,-102):8, (-1871,-102):8, (-1866,-137):9, (-1917,-125):9 | The Ryukyu Islands Pirate Flagship (9) | Ryukyu Pirates |
| Black Sea | 1000001 | (-355,-351):9, (-375,-377):10, (-336,-377):10 | The Black Sea Pirate Flagship (10) | Black Sea Pirates |
| Baltic Sea | 1000001 | (-128,-670):9, (-128,-683):9, (-145,-685):10, (-143,-689):10 | Baltic Sea Pirate Flagship (10) | Baltic Sea Pirates |

The rules:

* **Entrance.** Each entrance is a door object on its world map (ids 939000 + battlefield x 10 + entrance) with model
  `MarkerModel` 4000256: the 0.70 world-map anchor ring (锚特效) of the ports, a glowing blue anchor on a blue ring.
  BBO marks its battlefield entrances
  the same way (user's BBO screenshot, 2026-12-13: "Cretan Pirates Instance" over the anchor at the Crete marker).
  The label is the battlefield's 0.70 name (`Name`, e.g. IDName00006069 "Crete Battlefield"), unless `InstanceName`
  overrides it. BBO's later "Cretan Pirates Instance" label was used until Soldier96's 2026-12-18 report (BATTLEFIELD-01):
  0.70 has no sea instances, its strings name these places "... Battlefield". No BBO file is needed.
  * No 0.70 shipwreck prop exists for the markers: ini/objects holds only the cargo wrecks 4000198 / 4000276 (沉船货物,
    "Goods in Wreck", already the salvage drifters), so the markers keep the anchor ring (docs/backlog.md).
  * Guide points that fall on land move onto the nearest water (`EntranceAt`, up to 4 units).
  * A player goes in by **clicking the anchor**: the ship sails there and enters within 3 units of it. Stopping on the anchor
    by any other course, or sailing past it, does not take him in. After 6 s of lying there he is told once a visit to click it
    (`EntranceHintSeconds`; no more once he has gone in since his login) [server].
  * A bot goes in when its ship stops at the anchor or its course ends in it.
  * After leaving, the entrance is held until the ship has sailed out of it.
* **Scene.** Every battlefield uses the 0.70 open-sea scene 1900001 (`HostScene`): a round open sea of about 50,000
  units with one island in the middle. The scene state's `Name` (the minimap ribbon) is the battlefield's 0.70 name key
  (`NameKey`, e.g. IDName00006069 "Crete Battlefield"), since 1900001 has no map name of its own. The fight lies around the fixed centre (2600, 1800), radius 220. Ships arrive 320
  units south of the centre.
  * There is one managed instance copy per entrance (`InstanceDirectory`, "battlefield-<key>-<n>"), shared by every
    captain who comes through that entrance.
  * A captain whose team mate is already inside goes into the team mate's copy.
  * Sea NPCs, mines, AI, PvP and hits are separate per copy: `SeaNpcDefinition.Copy`, `Sailors(scene, copy)`,
    `InScene(scene, copy)`.
* **Pirates [estimate].** The battlefield's prefix plus the entrance rank: e.g. "Crete Peg Leg Armed Ship", the ships
  that 0.70 quests send captains to sink there.
  * Bands: 3 ships in the inner ring (0.12-0.35 R) and 3 in the middle ring (0.35-0.7 R) at the entrance's rank, and
    2 in the outer ring (0.7-1.0 R) one rank lower. Enemies get denser toward the centre (the 2004 guide's wreck).
  * A sunk ship comes back at its place after 90-180 s (`RespawnSeconds` / `RespawnMaxSeconds`), after the sink time.
  * The flagship sails only in the copy of the battlefield's hardest entrance, with its own world-spawn respawn
    (1-1.5 h).
  * AI, aggro and loot are those of the world-map ships (`WorldShip`).
  * While battlefields are on, the old world-map ring ships and flagships of the ten battlefields are not spawned
    (`Replaces`). The smugglers stay on the map.
* **Entry.** The chat line "Here is a beachhead of [Crete Pirates]. Be careful of battleship ambushes." [BBO chat log]
  and `SeaEvent BattlefieldEnter`. With `SeaCombat.EnforceInstanceLevels`, a battlefield's `MinSeaBattleLevel`
  (0 for all today) is checked.
* **PvP.** The offshore rules apply (PK switch, protection); nothing battlefield-specific is known [client, absence].
* **Leave.** The 0.70 HUD button Other_00000546 is driven by `CanLeaveGroup`:
  * it shows with 1 inside a battlefield;
  * it greys out with -1 while the ship has been attacked within `LeaveQuietSeconds` (10: the 0.70 grey tooltip and BBO's
    LeaveState; was 30 per the Chinese patch note);
  * `LeaveGroup` takes the ship back to the world map where she entered.

  A refused click says "You can't leave this scene until you have not been under attack for 10 seconds (N to go)." (the number is LeaveQuietSeconds)
  Logging out inside a battlefield brings the captain back at his last port. The offshore Leave
  (`ClientSession.OffshoreDock`) stays off in instance copies.
* **Bots (OpenVCO.Bots).** `WorldAtlas` turns each entrance into a sea hunting ground, at the level of its rank less
  five.
  * `PirateBehaviour` sails to the anchor on the world map and stops there, hunts inside the battlefield, and asks
    `LeaveGroup` every 5 s when it breaks off for repairs.
* **Settings.** `SeaCombat.Battlefields` (on) and `BattlefieldRules.Enabled`. Off: the world-map rings of 4b come
  back.
* **Tests.** `BattlefieldTests`: data, entrances on water, the Crete copy with ships and respawn, the Leave rule, one
  copy per entrance plus team pull-in, sailing past, bot atlas.

## 4d. Ambient sea traffic (`SeaWorld.Traffic.cs`, `ClientSession.SeaTraffic.cs`, seacombat.json `Traffic`)

Researched on 2026-12-13 for the user's BBO screenshot of a white-sailed lateen and a three-master sailing off a port, both
attackable. Snail designed the high seas' NPCs as **traffic**, not as fixed spawns. The open-beta design notes (17173
"航海世纪公测海盗揭密", hhsj.17173.com/zt/zt2.htm and zt2-1.htm, 2004, Wayback; Sina 2004-11-19 has the same text) say:

* "By day large numbers of trade ships, patrol ships and escort frigates leave the national ports for the neighbouring
  ports" and "at night large numbers of smugglers leave the pirate bases for the neighbouring ports".
* The open-sea NPCs are the patrol ship, escort ship, short- and long-range trade ship, raider, smuggler and pirate boss,
  "each with its own AI".

The 0.70 client confirms the same picture:

* **Names**: namelist 5632-5639, 5653-5662, 5754-5757 and 10004780-10004786.
* **Notoriety and fleets**: Suspend.ini Other_000010503 says "When Notoriety is greater than 0, you will be attacked by
  Guards NPC or Fleets of Maritime Cities; when Notoriety is 0, you will be attacked by Pirates NPC. Notoriety is gained by
  PK-ing players, attacking Guard NPCs or City Fleets". Applied (rc9): NPC pirate ships, the Crete pirates included,
  leave a captain with any notoriety alone (SeaWorld.Acquire, SeaAiRules.PiratesSpareWanted); the navy hunts the wanted.
* **Night smugglers in quests**: NewTask-13-814 ("they usually appear at night near the Strait of Gibraltar") and
  NewTask-32-846.
* **Pirates robbing merchants**: switchscene.ini infolib 6 ("Crete pirates rob the merchant ships passing Crete and attack
  the national fleets").

Woniu and IGG 2007-2009 repeat it: xszd_8 lists "passing merchant ships, patrolling warships and pirate ships", and hhcs_3,
hhcs_9, hhcs_10, xszd_7 and IGG ac=157 aid=89/91/101 add the night smugglers, the Pearl/Diamond convoys, the prison and the
forts.

### Rules per class

| Class | Names (rank = level of its captain) | Where and when | Count / map [estimate] | Attacks first? | Hold and drops |
|---|---|---|---|---|---|
| Short-range trade ship 短程贸易船 | Coral / Jade / Agate Trading Ship (5635-5637), ranks 3/4/5: the chief mates of level 3/4/5 [woniu npc_0_3, medium-high]. Models 2011001 (the starter's hull) / 2011017 (Light Freighter) / 2011019 [estimate] | Leaves a national port by day for one of its two nearest ports and vanishes there; 3 tiers [zt2 high]. Agate ships outside Las Palmas [Tristan medium] | 8 day / 3 night | Only captains with notoriety or negative amity with its nation, inside firing range ("all national NPCs attack red names and negative amity", zt2 [high]) | Goods of its origin port, up to rank x1; silver by rank; the captain's command-weapon drawing of its level (15 % [estimate]) |
| Long-range trade ship 远程贸易船 (armed merchant convoy) | Pearl (rank 6) / Diamond (rank 10) Armed Merchant Ship (5638/5639); mates level 6-12 [woniu npc_0_4]. Models 2011006 / 2011013 [estimate] | Shuttles between a trade centre and its nation's capital; 2 tiers [zt2 high]. Every nation's convoys pass the Cape and Malacca, Pearl easy, Diamond hard [woniu hhcs_9, IGG aid=89 high]. Lanes Lisbon / London / Amsterdam / Seville - Cape Town, Quanzhou / Edo - Malacca [estimate] | 3 / 2 | As above ("escorts and armed merchantmen attack hostile ships", zt2) | Goods of its home port, up to rank x2; silver; drawing |
| Patrol ship 巡逻船 | Freedom Patroling Ship (5632, rank 6), Glory Cruiser (5755, rank 10); Merchant Alliance ports: Chasten Patrolling Ship of 7-Sea Merchant Guild (5634, rank 10). Patrol captains level 6 and 10 [woniu npc_0_5]. Model Armed Patrol Ship 2011034 (SHIP-12: the hull BBO's server sends for that type; 2011002 in rc12) | National port to neighbouring port, carries nothing, fast [zt2 high]; "much less active at night" [zt2-1 high] | 5 / 2 | Chases (24 world-map units, 3x the firing reach [estimate]) captains with notoriety or negative amity with its nation | Silver; drawing (patrol captains drop navy uniform drawings [woniu]; no such items exist, so a command-weapon drawing of the level) |
| Escort frigate 护卫舰 | Glory Frigate (5633, rank 10; frigate captain level 10 [woniu]). Model 2011014 [estimate] | National port to neighbouring port, no cargo [zt2 high] | 3 / 1 | Hostile captains inside its firing range [zt2 high] | Silver; drawing |
| Smuggler 走私船 (black sails) | "<Faction> <Rank> Smuggling Ship" (task.ini names, Peg Leg..Hades), black sail dye 2920003 [client] | From the 8 pirate bases (Crete, Corsica, Gibraltar at Faial, North Sea, Cape, Aden, South Sea, Ryukyu; Tristan's smuggler coordinates) to a neighbouring port, **only at night**: 18:00-05:00 game time [Zephyrus forum medium; "not out in the day time", IGG aid=101 high]; those still at sea at dawn are gone | 0 / 6 | No (they replace the old static world-map smugglers of 4b) | Goods of the nearby ports, up to rank x1; silver; drawing (smuggler captains drop rank drawings [woniu npc_0_1]) |
| Caribbean armed merchants | Pearl, Ruby, Sapphire, Gold, Diamond, Darkdiamond (ranks 6, 7, 8, 9, 10, 12) [names client; Gold = "L9 captains" Tristan] | Cruise near Tortuga (radius 90 [estimate]); Spanish ships [Tasks.ini -61] | 4 / 4 | As convoys | Goods; silver; drawing. The chief mate's Trade Voucher [client Tasks.ini -46] is not an item in the data yet |
| Caribbean patrol | Arbitral Cruiser (10004786, rank 10) | Near Tortuga | 1 / 1 | As patrols | Silver |

Not found anywhere: counts or density ("large numbers"), speeds (patrols "fast"), launch timers, exact lanes, the
"importance" of each NPC, and ship models per class. These are `[estimate]` in seacombat.json. Importance is the rank,
which gives Tristan's Agate +5.

### What attacking them does

| Act | Effect | Source |
|---|---|---|
| Clicking a ship to start the battle | Not an attack: nothing changes. The battle moves offshore as with every world-map ship (4b). A trade ship fights back and runs at 20 % hull | zt2-1 [high] |
| Each attack that lands (broadside, ram, boarding round) on a nation's ship | Amity with its nation falls by the ship's importance, down to at most -100 | zt2-1 [high] |
| Attacking a patrol or frigate (a city fleet) | Notoriety rises to Pink 1 | 0.70 Suspend.ini [client]; amount as attacking a player [estimate] |
| Sinking a nation's ship | Amity with that nation is set to -1 if it was higher. Reputation rises by the importance. Amity with its enemy rises by the importance, up to 10x the importance. The enemy is the Caribbean Pirates (Tortuga) for a nation's ship, and the destination port's nation for a smuggler | zt2-1 [high]; BBO EBookInfo "Destroy White trading ships and navy ships to gain amity with pirates"; Tristan "Agate +5 Tortuga amity up to 50" [medium] |
| Sinking a patrol or frigate | Notoriety +1, so attacking and sinking one makes a Red name, as a murder does | [estimate: the PvP kill increment] |
| Attacking a smuggler | Amity with its pirate faction falls (Crete Pirates and so on) | zt2-1 [high] |
| Notoriety above 0, or negative amity with the nation | That nation's patrols, frigates and armed merchants (and its trade ships, inside firing range) attack the captain | Suspend.ini [client]; zt2 [high] |
| Entering a guarded city or dock of a nation the captain has negative amity with (never on the high seas) | Arrested: prison for the base term, 120 min. After the term the nation is friendly again (amity 0) | woniu xszd_7 / hhcs_10 [high]; term [server] |
| She strikes first (her first volley, ram or boarding at him or his team, hit or miss) | Fighting her off and sinking her costs no amity and no notoriety, by hand or by auto fire, for captain, party and bots (`Traffic.SelfDefenceFree`, ClientSession.SelfDefence). Whoever began counts per battle: a click on her, any hostile act, or an attack on another ship of her nation in the same battle keeps all the costs above, for the whole team. Her enemy's amity still rises. Older notoriety or negative amity stays | owner, 2027-01-01 |
| Bounty | None for NPC ships: crime evidence and bounties exist only between players | zt2-1 [high, absence] |

Not modelled:

* the forts of cities firing on negative-amity captains (forts rest at night);
* bribing the guards, and the docker refusing a wanted captain;
* NPC-against-NPC battles (patrols against smugglers);
* the figurehead salvage of a sinking;
* the boarding-only drawing rule;
* the Tortuga amity brackets as a rule on which tiers a pirate may raid (they are listed here only);

Amity is kept per nation in `CharacterRecord.NationAmity`, which titles, trade discounts and quests use too
(docs/titles-reputation.md); a new captain starts with Ottoman 30, Greece/Spain/Tunisia/Merchant Alliance 20, Crete pirates -100. `Amity` (text command) and `/amity` list it.

### Implementation

* **Spawning.** Every `TickSeconds` (5) for each world map with a captain, each class is topped up to its day or night
  count, at most one launch per class per `LaunchSeconds` (20), at most `MaxPerMap` (30) in all. Origins within
  `NearCaptainsRadius` (260) of a captain are preferred, so the traffic sails where someone sees it [server]. Ship ids are
  942000-945999. A ship's lane is an A* path on the world map's sea mask from its afloat origin to its afloat destination,
  cached per lane. Ships sail straight legs at the pirate rank and kind's speed, adjusted by the class's `SpeedPercent`
  and the shared world-map speed conversion, then vanish at the end. The Caribbean ships pick new water points inside
  their area instead.
* **Sails.** Merchants, patrols and other non-pirate NPC ships use pearl-white sailcloth. Pirates and pirate smugglers
  use black sailcloth. An NPC ship keeps its colour if it moves to an offshore fight.
* **Strength.** A tier's rank is its captain's level (woniu: trading chief mates Lv 3-5, patrol captains Lv 6 / 10,
  the frigate captain Lv 10), not a rung of the pirate ladder. The ship takes the stats of the highest rung at or below
  that level (rank 1, sea battle 8, for every tier up to level 14), scaled down by level / 8 below it, at least 40 %
  [server]. Smugglers keep their pirate rung. A new captain on the starter ship wins 100 % of the seeded duels against an
  Agate trading ship (SeaTrafficTests). Before this fix, a Coral trading ship had Golden Eye (rank 3) stats and sank a
  level-5 starter ship in the 2026-12-13 in-game check.
* **Hostility.** `TrafficHostileTo` is checked in `Acquire`. A hostile ship that reaches its captain engages: the fight
  moves offshore against a copy, as in 4b. A copy sunk removes the map ship for good, and the flow sends others. If the
  captain escaped, the ship sails on from where it was after `OceanReturnSeconds`.
* **Night.** The game clock's hour, 1 game hour = 1 real minute. Tests and GMs use `/traffic hour <h|off>`.
* **Bots** (`OpenVCO.Bots Knowledge/TrafficShips`). Bots tell the classes apart by name:
  * navy ships are never prey;
  * merchants are prey only for the pirate persona;
  * `SeaEvadeBehaviour` runs from navy ships while the bot has notoriety.
* **GM / QA.** `/traffic` lists the map's traffic. `/traffic launch <class> [port]` sends one ship now.
* **Tests.** `SeaTrafficTests` covers:
  * classes and client names;
  * day traffic near Athens on water, with every lane leg sampled on the sea mask;
  * night smugglers and their dawn sweep;
  * patrols hunting only notorious captains or enemies of their nation;
  * amity, notoriety, the pirates' amity and cargo from attacking and sinking a trade ship and a patrol;
  * the guards' arrest for negative amity.

## 4e. What NPC ships look like (`SeaWorld.Looks.cs`, `Data/SeaShipLooks.cs`, ship-looks.json)

Hull, hull colour, sail cloth and flag of every NPC ship come from data/game/ship-looks.json **[design]**. Only the look:
hull points, crew, guns, speed, experience and loot stay with seacombat.json, and no rule reads the model
(`OwnModelLookTests` compares each dressed ship with the plain one).

- **Rules, first match wins.** A rule names what it needs: `Role` (Pirate, Trade, Convoy, Patrol, Escort, Navy), `Names`,
  `Nations`, `At` (the ship prefix of a pirate region, or one of `Waters`), `Ranks` and `Kinds`. It gives `Hulls` (one is
  picked), `Colors` (S/Color; default: colours 0-4 for our own hulls; an original client is sent 0 for 4, which 0.70 lacks), `Sails` and `Flag`.
- **Waters** are boxes on the two world maps for ships without a region of their own: Caribbean, Levant, North Atlantic,
  Indian Ocean, East Asia. An offshore scene counts as the place of its port on the world map.
- **Nations** give the flag, and the sails of patrols and frigates. Merchants keep plain sails.
- The pick follows the ship's id or name, so a ship on the world map and its copy in the battle look the same. Ships with a
  fixed place get the same id at every server start, so their colour stays too; a new encounter or trader is a new ship.
- **All 13 hulls of our own** (docs/models.md 10) are in use, each in its own waters: galiot and xebec (Mediterranean, Black Sea,
  Aden), kalyon (Ottoman navy, Black Sea, Aden), cog and fluyt (North Sea, Baltic, Channel trade), sloop and brigantine
  (Caribbean, Gibraltar, the Cape), wokou raider, patrol junk and war junk (East Asia), patrol frigate (European navies), the two
  ghost galleons (the Cape, Kidd, Roberts, the two generals). The rest is variety from 0.70 hulls that nothing used before.
  2011025 is left out: it has no texture in the install.
- A hull stands at the ranks its `level_band` in the model's .json allows, or in waters where it is the only native one.
- **Bounty captains** are dressed like the pirates of their waters, then get their own sail and flag. No rule may use a cloth or
  flag of bounties.json (tested), so a captain never looks like a common pirate.
- Not dressed on purpose: the ships of a siege.
- The original client is sent the 0.70 stand-in of each hull (data/game/item-models.json). Players' ships keep their 0.70 hulls.

## 5. Sea instances (`SeaWorld.Instances.cs`, `Instances`)

Later content (2010-2018, see 1.2), kept because the 2007 players' memory of "sea instances" maps onto it; the 2007
equivalent are the battlefields of 4b. Hosted in client 1.21 offshore scenes (no instance scene exists) [server]. Centres are in seacombat.json; they were
found with the `AutoCenter` rule (used when X/Z are left out): open main water with room for the radius, 80-300 units
beyond the radius from the scene's links and as far as possible from the routes between them, so traders passing
between berth and high seas are not caught.

| Instance | Scene | Sea Battle | Fleets (rank kind x n) | Elite | Boss (rank) | Source |
|---|---|---|---|---|---|---|
| Cretan Pirates | Crete Offshore 1505003 | 15 | 1 Raiding x3, 2 Armed x3, Edward's Fleet Golden Eye (4) x3 | Iron Hand Pirate Crack Fleet Flagship (3) | Iron Hand Edward's Flagship (3) | woniu fbrw [fan high] |
| Gibraltar Strait | Seville Offshore 1012003 | 40 | Ottoman 4 Armed x3, Ottoman Turkish Jackal (5) x3 | Ottoman Flagship x2 (6) | Allah, Flagship of Bali Pasha (6) | mmohuts 2011, woniu [fan high] |
| North Sea Pirates | Oslo Offshore 1001003 (Skagerrak) | 50 | 5 Armed x3, 5 Raiding x3 | The North Sea Pirate Flagship (6) | Zeus, Flagship of Karl Emmanuel (7) | woniu [fan high] |
| Maltese Coast | Tripoli Offshore 1033003 | 60 | Maltese 6 Raiding x3, 6 Armed x3 | Hassan's Flagship (7) | Flagship of Piali Pasha (8) | woniu [fan high]; scene [server] |
| English Channel | London Offshore 1007003 | 70 | Channel 7 Raiding x3, 8 Armed x3 | Red Sail Roger Flagship (8) | Black Flag William Flagship (9) | names [client]; roles [server] |
| Jiawu Bay | Seoul Port 1054003 | 85 | Ryukyu 9 Raiding x3, 10 Armed x3 | The Ryukyu Islands Pirate Flagship (11) | The Ryukyu Islands Pirate King (12) | names [client]; roles [server] |

* Ship ids 950000+, hunters leashed to 1.6 x radius (boss 1.4 x); respawn 120-300 s (fleets), 600-1200 s (elites),
  1200-3600 s (bosses). Ships are put on water when their scene is first sailed (`EnsureAfloat`).
* **Entry**: sailing in prints "You enter X: pirate waters (Sea Battle N+, a team of M recommended). The boss is here.";
  a captain below the level is turned back 60 units outside (`SeaCombat.EnforceInstanceLevels`). Teams are only
  recommended [server]. The entry check runs every AI tick before the ships act, and instance ships only go for captains
  who have entered (told and level-checked), so the entry line always comes before the first shot (it used to run every
  5 s after the AI and could arrive after the sinking). A sunk captain is not "entered".
* **Reset**: every `ResetMinutes` (60-120), once nobody is within 2 x radius, every ship is restored at home.
* `SeaInstances` (text command) lists them with the boss's state.

## 6. Rewards (`ClientSession.GrantSeaSpoils`)

* Silver (`Gold`), reputation and Sea Battle experience per damage as before, **plus** hull x 50 % Sea Battle experience
  for the sinking (x3 elite, x10 boss).
* Smugglers: 1-3 trade goods of their rank's level into the hold (cost 0). Raiders/armed: 30 % chance of 1-2 "Level N
  Cloth" (the IGG "canvas from pirates").
* **Finds** (`Finds`, `SeaSpoils.FindsOf`, DROP-03): every raiding or armed pirate of a rank leaves round shot (straight into the
  magazine; amounts as on BBO), now and then a second kind of shot (35 / 15 / 5 %), a gun of her rank (12 % down to 5 %), a
  figurehead (3 % to 0.25 %), a plate of ship armour (1.5 % to 0.1 %), a hook or thrower (3 % to 1 %) or, at ranks 1-3, sailors'
  treatment kits. BBO's 202 wrecks hold more guns (up to half of the wrecks) and the merchants' cannons, which a shop would
  pay 5-10 times the ship's silver for: ours are rarer so that all finds together stay below 60 % of the silver a wreck pays
  (test `The_finds_of_a_wreck_are_worth_less_than_its_silver`). The Codex and the item pages read the same table. Map pieces stay at
  `SeaPieceDropPercent` 3 %: BBO's wrecks held none, a 2008 guide says pirates drop them.
* **Provisions** (`ProvisionPercent` 25, `ProvisionCrewPercent` 50): only **Raiding** ships, for half the crew of the rank (13 / 38 /
  96 at ranks 1 / 5 / 10), into the ship's stores; as many as Loading Capacity allows, the rest is said and lost. BBO: 7 of 30
  raiders (24 to 63 each), no armed ship.
* **The list of spoils**: after every sinking or won boarding the script `SeaSpoils <ships> <silver> [<item> <photo> <amount> <lost>]...`
  tells the client what came aboard (`lost` 0) and what found no room (1). A treasure map piece, a traffic ship's goods and her
  captain's drawing come in a line of their own with `ships` 0. The client shows it (`UI/SeaFinds.cs`), nothing is taken by it;
  the chat lines stay.
* Elites and bosses roll their named table: treasure goods (Chest, Goldware, Gold: 100 %), **drawings** (the client's
  Captain/Admiral Gun, Command Sword and Navy uniform Drawing names, icon 190101; no 1.21 recipe uses them yet) and
  **BOSS Class One/Two/Three Cannons** (35-50 %). A boss sinking is announced to everyone online.
* Cannons as articles (`ClientSession.ShipCannons.cs`; salvaged, crafted or taken off): each side of the Ship Property
  window holds one stack of one type (0.70 S/NumCannonL/R, S/ModelCannonL/R; the sides may differ, each side fires its
  own type). Right-click a stack in a bag or on the ship's pages **in port**: it fills larboard up to the gun ports,
  then starboard (100 on 75 a side = 75 + 25), the rest stays; a side of another type is skipped ("each side holds one
  type of cannon"). The shipyard's checks apply (Cannon Fight level = grade, ship tier). Right-click (or drag off) a
  side's cell in port: its whole stack goes to the bag, or the ship's hold when the bag has no slot or cannot carry the
  weight; refused when neither can. Buying another type at the shipyard takes the old guns off into the bag / hold
  (they used to vanish). Boss cannons [server]: grade 5/7/9, attack 16/19/22, range 195/195/210, reload 4 s; price (what a merchant pays a
  share of) 50,000 / 132,000 / 257,000, the shipyard price of the same-grade cannon (Thunder, Victory, Annihilator)
  [server estimate, rc10: was 0].

## 6b. Crew, arcs, losses and protection (`ClientSession.SeaCrew.cs`, seanpcs.json `Rules`)

From the Unity playthrough (wounded sailors never healed, a ship with no healthy crew was "sunk" by the next hit, raiders
boarded at once, the respawn went to the start port). Numbers are [server]: no 2007 source gives crew recovery rates.

* **Wounded sailors recover** every `CrewRecoverySeconds` (30, half a game hour): `CrewRecoveryPercentInPort` (25 %) of
  the crew limit ashore (any land scene, offline time included), `CrewRecoveryPercentAtSea` (5 %) at sea when not hit for
  `CrewRecoveryCalmSeconds` (20), plus `CrewRecoveryPercentPerDoctorLevel` (1 %) per level of the captain's Medicine skill
  (SKILL_LEECHCRAFT, 医术: the "doctor"); at least one sailor a step. Settled lazily (`RecoverCrew`: every 5 s from the sea
  clock, at every scene change, on login), stored as `CrewRestAt`. The shipyard's paid "Tend the wounded" still heals at
  once. Message "All your wounded sailors are fit for duty again."
* **Crew zero**: a ship whose healthy sailors are all down is slow (`NoCrewSpeedFactor`) and her guns are silent
  (`GunsNeedHealthyCrew`: "no healthy sailors to man the guns"), but she is lost only when her hull is gone or boarders beat
  her last man (`HarmShip`). After a loss the captain comes back with at least `SurvivorPercent` (25 %) of the crew limit
  healthy (wounded first), so no sink loop.
* **Respawn**: the last port is remembered whenever a land scene with a berth is left (`RememberPort` in
  `LeaveSeaCombat`; the dock link, the Docker or a walk-in exit alike) and a loss brings the captain there beside the
  Docker (`PortLanding`, which now accepts walked dock scenes). Before, only the Docker's sail-off set it, so a captain who
  left by the dock link woke up in `rules.PortScene` after a world-map fight.
* **Firing arcs** (`CombatRules.InFiringArc`): a cannon's `FireAngle` is its whole arc centred on the beam, per type
  from research sec2 (17173 ship/05): standard and rapid-fire 90, howitzer 60, buckshot 160 degrees (crafted long cannons
  45, not in the 1.21 lists); a target bears within FireAngle / 2 + `FireArcSlackDegrees` (3, the heading the client
  shows while turning) of the beam. Players, PvP and NPC ships use the same rule (NPCs had 10 deg slack). A 90-degree gun
  bears from 45 to 135 degrees off the bow, the window the Unity auto fire assumes; the server tells the client the arc of
  the guns actually fitted (`SeaEvent Arc`) so the auto fire can use 60 or 160 degrees too.
* **Protecting Flag** (`SeaProtect`): client items IDName00013241 (5 h), IDName00013242 (216 h), IDName_DJ001531-1536
  (6/12/24/48/96/5 h) (Suspend.ini [SeaProtect] "Preotective flag", suspend_goods.ini "will not be robbed by NPC pirates
  within N hours"; seacombat.json `ProtectingFlags`). Using one sets `SeaProtectUntil` and the SeaProtect property
  (visible to others: the ship model's [SeaProtect] INCLUDEADJ); while it flies no encounter rolls and no pirate hunter
  (battlefield rings, lured bosses, patrols) picks the captain; navy ships still chase wanted captains and sea-instance
  ships still fight those who sail in; attacking a pirate yourself still starts a fight. Lowered with a message on expiry.
  **Not obtainable in Reborn (rc10):** all eight run on a real-time clock (offline too), the DJ tiers carry the "Cooling"
  line of the mall Protection Cards, and no 0.70 shop, quest, loot or treasure gives one; they are blocked in
  `no-cash-shop.json` (Kind "timed"). The code stays for GM tests (`/give`).
* **Structured events**: every line above also goes out as `SeaEvent <kind> ...` (docs/protocol.md section 10) unless
  `SeaCombat.Events` is false; the English lines stay for the original client.

## 6c. Balance (`SeaBattleSim`, tests `SeaBalanceTests`)

`SeaBattleSim.Duel` runs the server's formulas (SeaHits, Volley, flee threshold, boarding rule and crew fight, rams) for a
captain on a ships.json warship class against one NPC ship, both firing at their reload times (positions and arcs left out:
the even case of a real fight), seeded. Peg Leg (rank 1) is hull 310, sail 480, 26 sailors, 2 guns a side, hit 50 %
(was 450/320/30/55, then 380/300 [server]). Since 2026-12-21 the ladder's hull and sails follow BBO's pirate ships and each
rank's ExperiencePercent (65-100 %) keeps the Sea Battle experience per minute of fighting where it was (the fights are
shorter, so a fight pays 42-82 % of before): docs/research/pirate-ship-hp.md (old and new ladder, fight length before /
after; the duel also counts the pirate's sails and the experience). Results (100-200 seeded duels each):

| Captain | Pirate | Won (sank or drove off) |
|---|---|---|
| starter ship, Sea Battle 1 | Peg Leg Smuggling / Raiding | 100 % / 99 % |
| starter ship | Iron Hand (rank 2) and up | 0 % (out of reach; no-cargo encounters never give it) |
| warship level t (t = 1..9) | rank t + 1 (the no-cargo cap) | 100 % |

"Won" in this table and in `SeaBattleSim` means sunk **or driven off**. A quest counts sunk ships only, so read the outcomes
apart for quests. With pirates running under 20 % hull (2,000 seeded duels each, 30 sailors, SEA-07, 2026-12-24):

| Captain | Pirate | Sunk | Driven off | Lost | Sunk if nobody runs |
|---|---|---|---|---|---|
| starter ship | Peg Leg Smuggling | 0 % | 100 % | 0 % | 100 % |
| starter ship | Peg Leg Raiding | 0 % | 100 % | 0 % | 99 % |
| starter ship | Peg Leg Armed | 0 % | 33 % | 67 % | 2 % |
| starter ship | Light Pirate Ship | 0 % | 92 % | 8 % | 54 % |
| Light Armed Ship | Peg Leg Smuggling / Raiding / Armed | 45 / 14 / 6 % | 55 / 86 / 94 % | 0 % | 100 % |

A duel ends when the pirate runs; in the game a captain can chase it, so the "sunk" shares of the faster, stronger ship are too
low (a Light Armed Ship sank five Armed ships in one visit to the Crete Battlefield).

The pirate ladder is lenient against warships from level 1 up (their broadsides are far larger than the ladder's guns);
with cargo the region's ranks apply and a starter ship carrying level-3 goods into the Gibraltar band still meets rank 3.
A captain who would rather not fight pays the bribe (25 x level silver: 200 for a Peg Leg) or outsails it: rank-1 raiders
make 10.4 units/s against the starter ship's base 14 (`World.ShipSpeed`) at full sail.

## 6d. Mines, throwers, special ammunition (`SeaWorld.Weapons.cs`, `ClientSession.SeaWeapons.cs`, `Data/SeaWeapons.cs`)

Sources: research_2007 sec2 (17173 ship/06-08, fandom List of cannonballs / grapples), the 0.70 buff texts (BF2051-2056)
and the route passive tree texts (Suspend.ini). [server] marks numbers no source gives.

* **Special ammunition** (seanpcs.json `Ammunition`, sold at every shipyard: the seven balls IDName00000333-339; Shrapnel
  IDName00013259 is defined but not sold - the original's shell table resource/ini/shelleffect.ini has types 1 bomb, 2 armour
  piercing, 3 canister (霰弹, "shrapnel"), 4 chain, 5 incendiary, 6 smoke, 7 tracer (thrower effects), 8 hook, and 13259 sits in a
  later namelist run "Cannon / Mortar / Shrapnel / High-explosive projectile", so it is no ball of its own): Armour Piercing / Quality AP -> Leak (BF2053, hull -100 a second a stack) + Smoke (BF2056, hit -2 a
  stack); Canister -> Ignite (BF2052, hull and sail -50, 2 sailors a second); Quality Canister -> Ignite + Chaos (BF2051, 3
  sailors a second); Chain Canister / Quality -> Damage Square Sail (BF2054, -3 sail power, on NPCs -3 % speed a stack) +
  Damage Rudder (BF2055, on NPCs -2 % speed a stack [server: no turning model]). A hitting volley causes them with 10 %
  [server] + the ball's knowledge passive (+10..50 %), stacks = the passive level (1 without), 10 s [server], at most 5
  stacks on a ship. NPC ships: per-second amounts x stacks x (hull / 5000, at least 5 %) [server: the texts' numbers are for
  big player ships]; the attacker earns the damage and the sinking. Players (PvP broadsides): the client buffs themselves
  (icons, Smoke and Damage Square Sail through their effects, Ignite / Chaos / Leak hurt every second, scaled to the ship).
  NPC ships firing special balls (seacombat.json ranks with Armour Piercing / Quality AP) cause that ball's accidents on the
  player's ship as client buffs: the ball's base 10 %, one stack, 10 s [server]; Damage Control (sea debuff resistance) may
  shrug it off (`ClientSession.SeaNpcAccidents`).
* **Splash Attack**: no explosion radius without it [server]; with it a landing volley also hits the NPC ships within
  3/6/9/12/15 units of its target for 50 % [server].
* **Potshot** (work stunt LS, 20 s): every broadside also hits up to 7 more ships in cannon range for 30-70 % (its level
  line). "The ship must not move during use": refused while under way and ended by a course change, unless **Aim**.
* **Mines** (Data/SeaWeapons.cs): the five namelist series x 10 levels (IDName00004807-4856) - Time (timed, 20 s),
  Mechanical and Half-submerge (contact: go off when a hostile ship comes within the trigger radius, half the blast
  radius [server: BBO 203 shows a separate TriggerRange, 0.70 gives none], float 180 s [server]; a Half-submerge mine is
  shown only to its layer and his team, and to other players within its blast radius [server]), Sticky
  (fastens to the nearest hostile ship within twice its radius, 10 s), Cross Wave (timed, radius x 1.25 [server]). Damage
  41..1286, radius 92..168 read as 23..42 scene units [server: 1/4], price 420/720/990/1260/1500/1830/2130/2430/2880/3300
  (WikiHouse; the BBO-Wiki live yards quote the same), weight 10, Sea Battle level
  = mine level. Sold on the shipyard item tab (view 17), the yard's two top tiers. A mine
  of level N needs a merchant ship of level N (WikiHouse 2007 "Level N Merchant ship"; the starter ship lays level 1
  [server]): `MineRefusal` holds for laying and, since 2026-12-26, for buying and fitting too, with the reason. Fitted in port into the ship window's
  mine cell (view 10 cell 9, the 0.70 S/Torpedo cell) or used from the bag, in offshore waters only. **Aimed placement**
  (BBO 203 RE, docs/research/bbo-sea-combat-rea.md; 0.70 has the `SetupTorpedo` word): the sea bar's **Lay mine** action
  (BBO-derived, `ClientSession.LayMineFunction`, F10 by default, sea bar only, offered once when mines are loaded), a right-click on the mine cell, a
  mine used from the bag or `SetupTorpedo` answers `scShowBombArea <reach>`; the client shows the mine cursor and a green
  disc (radius 8 x ShipSize) under the cursor while (dx² + dz²) < reach², and a left-click sends `csPutDownBomb <x> <z>`;
  a right-click cancels. The server checks again: reach `Rules.MineReach` (100 units [server]) with the boundary itself
  refused, the point offshore with no land between, the lay interval; then one charge goes and the mine lies at X/Z.
  `csPutDownBomb` without a prior aim lays from the mine cell. Armed after 2 s, one every 5 s [server] (Rapidly Lay
  Mines -1/2/3 s). Damage x (100 + TorpedoAT)/100 and taken x (100 - Waterproof Cabin - TorpedoDF)/100: the TorpedoAT/DF
  buff values (BBO) are 0 in 0.70, so only the hooks exist. Enhanced Water Mines +50 /
  100 / 150 % damage, Shock Wave +10 / 30 / 50 % radius. A player's mine hits NPC ships and players he may attack (PvP
  rules, kill credit); hull damage, 1 sailor per 50. **Fleeing raiders** of rank 3+ (not bosses) drop a contact mine of
  their level every 15 s [server], so mine defence matters: Waterproof Cabin -5..25 %, Iron Wall (work stunt TB) -15 % a
  level while its buff runs. Explosion Delay (work stunt SLYS, buff BF2016 "Mine Delay", 60 s): the layer's timed mines
  wait 60 s more, once.
* **Throwers** (in the grappling hook's cell 6, one of the two, ShipArmType 5, weight 50; saves of 0.3.3 to 0.4.0 with both keep the hook
  fitted and get the thrower back, ClientSession.RehomeThrowers): Greek Fire Thrower series IDName00003604-3613 (range 25 + 5 a
  level, burn 35..1002 a second over 25 s, WikiHouse) and Smoke Thrower series IDName00003614-3623 (range 10 + 3 a level,
  -13..-40 % accuracy for 20..40 s); prices / durability as the hook of the level; sold beside the hooks of the same level. The Grappling stunt (US_HOOK)
  with a thrower fitted throws instead of boarding: fire burns the hull every second (**Greek Fire** +5..25 %); smoke
  takes its percent off an NPC ship's hit chance (players: 3 stacks of Smoke). Pictures: the 0.70 set has a row of ten for
  each kind (190581-190620: Mechanical Hook, Greek Fire, Smoke, Tracer), `data/game/item-pictures.json`. The Tracer Thrower series is not served.
* **Tooltips**: the mine articles carry the 0.70 / BBO tooltip fields BlastRadius, BlastHarm, DetonateTime (timed),
  TriggerRange (contact), AdhereRange (sticky) and ShowRange (half-submerge).
* **Bots** (OpenVCO.Bots BotCombatSkills.LayMine): a bot ship with a mine in its cell drops a contact mine across the path
  of a pursuer within 120 units (half way, at most 45 units off), throws a sticky one at a foe within 55, and lays a
  timed one only under a foe that has kept still for 5 s within 45; one every 8 s at most, none from merchant-ship /
  offshore refusals for 10 min. The player's autopilot lays none.
* **SeaEvent** kinds for clients (docs/protocol.md): `MineLaid`, `MineBlast`, `MineGone`, `Accident`, `Splash`,
  `Thrower`; Unity draws mines, blasts, fires, smoke, leaks and splash rings from them (World/Sea/SeaBattleFx.cs).

### Sea Mermaid (`ClientSession.SeaMermaid.cs`)

0.70's tooltip: storms and pirates leave the ship alone on the open sea; in a group every captain needs one. Quests 751 and 817
give her. A right-click, or dropping her on any cell of the ship window, puts her into one of the three auxiliary cells, in port
and at sea; a right-click there takes her down. She belongs to the captain (ShipMermaid), stays with him when he changes ships and is never used up. A save of 0.4.0 that had her up in the bag has one moved into the cell. Up, no
pirate stops the ship on the world map (the navy still hunts wanted captains, each member of a group is looked at by himself)
and a storm does no harm. The original's 24 hours are left out: nothing in Reborn expires. In exchange (owner 2026-12-29) a storm
she keeps off gives nothing for its danger: no doubled Voyage and Maneuverability EXP, no training without provisions, no
storm for the achievement "Wet to the Skin". She counts for the whole storm if she was up at any time in it: what the storm
teaches beyond the ordinary is collected and paid when the ship is out of it (`EndStorm`: left, sunk or logged out), and
putting her up in the storm forfeits it.

### Set sail and Cast anchor (`ClientSession.SetSail.cs`, SEA-13)

`AutoDrive 1` ("Set sail") now sails the ship along her bow, and on beyond the end of a clicked course, until `AutoDrive 0` ("Cast
anchor") or land ahead; before, it only set the property. Every click on the water gives a new course with the sails still up. In the
Unity client the held move button keeps the bow on the cursor (a new course every 0.4 s).

## 6e. Quest battles (`SeaWorld.QuestBattles.cs`, `data/game/sea-battles.json`, tests `SeaQuestBattleTests`)

The Battle steps of the company quests and the named ships of their Board steps. A captain with such a step open who sails within `Radius` (30 world-map units) of the spot is asked by a question box. If he says yes, he and the party members sailing with him (within 120 units) go into a private open-sea copy (section 4c). Other captains are never drawn in.

- **Waves.** The ships of a battle come in waves. A wave comes when the fighting ships of the wave before it are gone, or on its own trigger: `AfterSeconds`, or `OnFirstHit` (the first shot that lands on an enemy). `Protect` makes the boats that do not fight untouchable, and they sail off. `AllyOut` takes an ally out of the fight (hit hard, not sunk). When a wave is beaten, the next one is announced at once and arrives after a breath of `BreathSeconds` (8 s). Its fighting ships appear 240 ahead of the captain, beyond the reach of the ranks' guns (range 150), and sail in, so no wave opens fire the moment it appears. A ship with `KeepAfloat` (the seven named ships to board) is never taken below 10 % hull and crew by cannon, ram, mine or fire: there she lies still, sails shot away, the captain is told she can be boarded now, and only the boarding finishes her. The grappling hook needs no target: with none chosen it takes the nearest ship alongside that may be boarded, a ship of an open Board step first. A ship's `Captain` gives her deck captain his own name (Belle Marguerite: Armand Dufresne, Merry Widow: Old Crane, Halcyon: Crowe).
- **Win.** The battle is won when every ship marked `MustFall` is gone, or, when none is marked, every fighting enemy. A ship taken on deck counts as gone. `ClientSession.OnBattleWon` counts the win for the captain and his party, as a boarding is counted.
- **Allies.** Black Pennant ships stay by the captain and fight enemies near him by themselves (`FightShip` / `ShipVolley`: the same broadside stand-off and cannon formulas, at `AllyDamagePercent` 50). They can be sunk and are never needed for the win. He cannot fire on them, board them or hit them with auto fire (`SiegeDirectory.MayAttack`, `BoardingDirectory.Refusal`). A ship an ally sinks is the captain's sinking, with his loot. An ally's own sinking pays nothing.
- **Loss.** If the captain is sunk, logs out or sails away, the battle ends without a win. The step stays, and the spot asks again after `ReturnSeconds`: 60 for a battle, 180 for a named ship that was sunk instead of taken. There is no time limit and nothing is lost beyond a lost sea fight.
- **Ship stats.** Ships are `SeaContent.Pirate` of their rank and kind, so loot and experience are as for the same ships elsewhere. Any overrides are in `docs/values/sea.csv`.

**Winnable alone.** The fleet simulation in `SeaQuestBattleTests` puts the captain alone, with no allies, against every wave. Every enemy of a wave fires at him at once, and he fires at one target at a time. He sails the best warship his Navigate allows, with guns of its grade. Results from 400 seeded fights each (2026-12-26):

| Battle | Ship | Won alone | Time | Hull left |
|---|---|---|---|---|
| Salt fleet off Corsica (SB 40, Nav 20) | tier 2 | 399/400 | 84 s | 20 % |
| Blockade of Gibraltar (SB 50, Nav 25) | tier 3 | 400/400 | 91 s | 35 % |
| Line in the North Sea (SB 72, Nav 36) | tier 4 | 400/400 | 30 s | 16 % |
| Fleet without friends off Sicily (SB 82, Nav 41) | tier 5 | 400/400 | 43 s | 34 % |
| Quint's fleet (SB 100, Nav 50) | tier 5 | 389/400 | 86 s | 12 % |

**Headless fights.** These were real fights on the test server:

- **Salt fleet.** The captain had a tier-2 warship, auto fire on and the clock at 8x. He won in 105 s with 2,703 of 3,090 hull left; his allies fired 21 broadsides.
- **Named ships.** Each was taken on deck by a captain with bare hands at an ordinary fighting level:

| Ship | Captain's fighting level | Taken in |
|---|---|---|
| Halcyon (deck level 8, crew 12) | 20 | 78 s |
| Belle Marguerite (L28, 45) | 40 | 82 s |
| Kornblume (L20, 30) | 35 | 63 s |
| Merry Widow (L25, 7) | 50 | 29 s |

Grappling needs Sea Battle 2 and a hook, so the EIC and Astrolabe captains need that much Sea Battle.

## 7. Playerbots

* The atlas reads seacombat.json `Instances` as `SeaGrounds`. The pirate behaviour hunts in the highest instance its Sea
  Battle level admits, else the nearest scene with NPC ships within 12 levels; targets up to 12 levels above it
  (bosses only on a sound hull), lowest level first.
* `SeaEvadeBehaviour` (every persona): at sea, runs from an NPC ship more than 15 levels above it, or from any within
  160 units when its hull is under 45 %, until 260 units clear.
* The bribe box: traders and weak ships pay, a pirate persona on a sound hull fights.

## 8. For the Unity pass

* NPC ships are 0x07 kind 6 (offshore) / 0x6a (ocean) with the ship properties as before; they now **move**: render
  their 0x27 legs (destination, speed, turn rate in tenths of a degree per second) like other ships.
* Encounter ships appear and disappear (0x0b) at any time; the bribe is a standard ShowQBox script.
* Ram hits arrive as an orange volley number (0xff8000) on the own ship; boarding as system text plus sailor updates.
* Every sea line has a `SeaEvent` twin (docs/protocol.md section 10): read those instead of the English text; `SeaEvent Arc`
  gives the fitted guns' arc for the auto fire (it hard-codes 45..135 degrees today).
* Battle music still has no server flag (open).

## 9. Gaps

* Boarding is fought on the deck: captain and sailors of both ships, decided by the captains, the steering
  wheel or the hooks (`BoardingDirectory`, `BoardingRules`, docs/research/boarding.md); built since this list was written.
* Ambient traffic (4d): the smugglers' black sail (SailCloth 2920003) does not show on the world map. The Unity client
  draws the ocean ship with white sails (in-game check 2026-12-13, audit-shots/sea-traffic/06).
* Ambient traffic (4d): forts, guard bribes, NPC-against-NPC battles, figurehead salvage and the Tortuga raiding brackets are not modelled.
* World bosses only appear 10-35 h after server start (2007 post-maintenance timers kept as data).
* Privateer bosses' amity condition, the fleet bribe split 4:3:3 and Caribbean/Tortuga convoys are not modelled.
* Party encounters (ransom split) and team checks at instance entry: per captain only.
* Which S/Flag pirates flew in 2007 is unknown; drawings have no use in the 1.21 recipes.
* All ladder numbers, the bribe price, chances and instance placements are [server].

## 0.70 research import (2026-12-05)

research-070 secB [high] confirms the route numbers the server already took from the 0.70 tooltips: Splash Attack radius
3..15, Rapidly Lay Mines -1 s a level, mine damage +50 % a level, mine radius +10 / 30 / 50 %, Waterproof Cabin -5 % a
level, Greek Fire +5 % a level, Prolong Mine (100 SP, 60 s cooldown). New facts recorded in research070.json but not
applied: Potshot / Fusillade hit up to 8 targets for 30-70 % (the server's volley splash stays 50 % [server]), the 0.70
cannon hit accuracy cap of 250, the open-sea bosses' Lv 95-115 profession armour drops, Black Sea and Baltic as the high
(Devil / Hades) band (already corrected here), Oslo Fleet Contention (20 bases: Devil 1 point, Hades 5).


### Boarding distance (2026-12-06)
A raider closes in to board once MayBoard allows it (crew advantage, then 45 s of fighting or the target's hull under
50 %) from anywhere inside 120 % of its gun range. The earlier test (inside 60 % of the range) clashed with the broadside
stand-off at 60 % of the range, so raiders usually shelled their target to the bottom instead of boarding (Unity raider
runs, AUDIT 104/108). SeaCombatFixTests.A_raider_at_broadside_stand_off_closes_in_and_boards_instead_of_shelling_the_ship_to_the_bottom.
