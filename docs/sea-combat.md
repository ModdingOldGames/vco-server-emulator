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
  one pirates flew is unknown, so NPC ships keep S/Flag 0. **[client]**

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
* NPC traffic classes (short/long-range trade ships, patrol ships chasing red-name players, escort frigates) [high]: only
  the navy patrol for wanted captains is modelled (as an encounter).
* Boarding in 2007: captain + 5 sailors a side on deck, won by killing the captain, breaking rudder/mast or cutting the
  hooks [high]; still resolved as crew rounds here (no deck scene in the beta).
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
* **Ram** (Armed ships): straight at the target inside 0.6 x range; from `RamReach` (12) a charge (`SeaWorld.Ram.cs`:
  `RamChargeSpeedPercent` 160 % speed, hard helm, re-aimed every 0.15 s, at most `RamChargeSeconds` 10 s) that strikes when
  the hulls meet (`RamContactDistance` 7): `RamHullPerLevel x level x (1 + speed/10)` hull and 1/25 of it in crew, a tenth
  as recoil, `bump` effect and `Bumping` glow, then sheers off; every `RamSeconds` (20; half that after a missed charge).
  Before, the blow landed at 12 units with no contact.
* **Board** (Raiding ships): only with `BoardCrewAdvantagePercent` (130) of the target's healthy crew and only after
  `BoardAfterSeconds` (45) of fighting or with the target's hull under `BoardTargetHullPercent` (50 %), so the guns soften
  a ship first; at `BoardReach` (14) the hooks fly (`hook` effect, SeaEvent `Grapple`), both ships are hauled alongside
  over `GrapplePullSeconds` (2.5 s, to `BoardAlongsideDistance` 6), then `BoardingRounds` (3) of crew fighting (`SeaWorld.BoardingFight`), 100 + 10 x rank
  against 100 + 5 x the captain's Sea Battle; a crew beaten to its last healthy man is taken (a loss, "takes your ship");
  every `BoardSeconds` (30). Before, a raider with one sailor more grappled the moment it arrived. The 2007 deck scene and
  land duel do not exist in the beta: resolved in place [server].
* **Flee**: under `FleeHullPercent` (20 %; bosses never) the ship runs straight away; past 2 x aggro (encounter ships:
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
(boards, 115 % speed), **Armed** (130 % hull, 125 % guns, 150 % armour, rams). **Elite** x2 hull, x1.5 guns, x3 silver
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
  and could not win). Kind by weight 3/4/3; below `GroupsFromRank` (3) a single ship, from it 1-3 ships ("the X Ship",
  "the Peg Leg Pirate Flotilla", "the ... Pirate Gang").
* **Protecting Flag** (SeaProtect): while one flies no encounter rolls (navy patrols for wanted captains excepted).
* **Threaten**: pirates `ThreatenLevelMargin` (20) levels below the captain's Sea Battle turn away.
* **Bribe**: else a ShowQBox "Pirates! ... demands N silver coins to let you sail on. Pay them?" with yes/no commands
  `PirateAnswer 1` / `PirateAnswer 0`; N = `BribeSilverPerLevel` (25) x level x ships; no answer in `AnswerSeconds` (20)
  = fight; paying with too little silver = fight. The demand also ends when the captain answers from the chat line
  (`/bribe [pay|refuse]`), when shots are exchanged before an answer (attacked, or he opens fire: battle joined), when he
  gets `EscapeDistance` away from where the pirates were sighted ("You slip away before the pirates close in", no fight)
  or changes scene ("The pirates lose sight of you"). On every path but the box's own buttons the server resolves the box:
  `SeaEvent BribeClosed <reason>` and an `MBox` with the outcome, which replaces the Yes/No question in the client's one
  message box (0.70 UILogic_Main registers MBox, QBox and ShowQBox on one dlgMessageBox and resets it for each; live
  2026-12-06: "You paid 200 silver coins. The pirates sail off." / "You gave no answer: the pirates attack!" with one Yes
  button); after a scene change the MBox waits for 0x0f SceneLoaded or 2 s (`SeaWorld.CloseBribeBox`, BribeBoxTests).
* **Battle**: on the high seas the captain is moved to the offshore scene of the nearest port mark ("The battle moves
  to the waters off X", X = the port the offshore scene belongs to, `ClientSession.SeaPlaceName`; it used to print the
  link caption, "waters off To Crete") and the pirates appear `SpawnDistance` (75) away, already hunting him; in an
  offshore scene they appear around him. Encounter ships (ids 960000-989999, `Transient`) chase only their quarry, give
  up past `EscapeDistance` (320: "You have outrun the X", or "The X escapes" when it was the one running), vanish when he
  leaves or sinks or after `DespawnSeconds` (300) untouched ("loses interest and sails off"), and never respawn.
* **Wanted** captains meet navy Patrol Warships (rank 2 + notoriety, no bribe).
* Kinds: Smuggling and Raiding only (`EncounterKinds`); the bribe is cut by `NegotiationPercentPerLevel` (5 %) per level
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
* Elites and bosses roll their named table: treasure goods (Chest, Goldware, Gold: 100 %), **drawings** (the client's
  Captain/Admiral Gun, Command Sword and Navy uniform Drawing names, icon 190101; no 1.21 recipe uses them yet) and
  **BOSS Class One/Two/Three Cannons** (35-50 %). A boss sinking is announced to everyone online.
* Salvaged cannons: right-click in a bag **in port** re-casts the ship's guns to that type (gun ports keep their
  number) with the shipyard's checks (Cannon Fight level = grade, ship tier). Boss cannons [server]: grade 5/7/9,
  attack 16/19/22, range 195/195/210, reload 4 s.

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
* **Structured events**: every line above also goes out as `SeaEvent <kind> ...` (docs/protocol.md section 10) unless
  `SeaCombat.Events` is false; the English lines stay for the original client.

## 6c. Balance (`SeaBattleSim`, tests `SeaBalanceTests`)

`SeaBattleSim.Duel` runs the server's formulas (SeaHits, Volley, flee threshold, boarding rule and crew fight, rams) for a
captain on a ships.json warship class against one NPC ship, both firing at their reload times (positions and arcs left out:
the even case of a real fight), seeded. Peg Leg (rank 1) is now hull 380, sail 300, 26 sailors, 2 guns a side, hit 50 %
(was 450/320/30/55, above the starter ship's 400 hull) [server]. Results (100-200 seeded duels each):

| Captain | Pirate | Won (sank or drove off) |
|---|---|---|
| starter ship, Sea Battle 1 | Peg Leg Smuggling / Raiding | 100 % / 99 % |
| starter ship | Iron Hand (rank 2) and up | 0 % (out of reach; no-cargo encounters never give it) |
| warship level t (t = 1..9) | rank t + 1 (the no-cargo cap) | 100 % |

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
  Mechanical and Half-submerge (contact: go off when a hostile ship comes within the radius, float 180 s [server]), Sticky
  (fastens to the nearest hostile ship within twice its radius, 10 s), Cross Wave (timed, radius x 1.25 [server]). Damage
  41..1286, radius 92..168 read as 23..42 scene units [server: 1/4], price 420 + 320 a level, weight 10, Sea Battle level
  = mine level. Sold on the shipyard item tab (view 17), the yard's two top tiers. Used from the bag in offshore waters:
  laid 6 units astern, armed after 2 s, one every 5 s [server] (Rapidly Lay Mines -1/2/3 s); Enhanced Water Mines +50 /
  100 / 150 % damage, Shock Wave +10 / 30 / 50 % radius. A player's mine hits NPC ships and players he may attack (PvP
  rules, kill credit); hull damage, 1 sailor per 50. **Fleeing raiders** of rank 3+ (not bosses) drop a contact mine of
  their level every 15 s [server], so mine defence matters: Waterproof Cabin -5..25 %, Iron Wall (work stunt TB) -15 % a
  level while its buff runs. Explosion Delay (work stunt SLYS, buff BF2016 "Mine Delay", 60 s): the layer's timed mines
  wait 60 s more, once.
* **Throwers** (grappling slot, ShipArmType 5): Greek Fire Thrower series IDName00003604-3613 (range 25 + 5 a level, burn
  33..1002 over 25 s) and Smoke Thrower series IDName00003614-3623 (range 10 + 3 a level, -13..-40 % accuracy for 20..38
  s); prices / durability as the hook of the level; sold beside the hooks of the same level. The Grappling stunt (US_HOOK)
  with a thrower fitted throws instead of boarding: fire burns the hull every second (**Greek Fire** +5..25 %); smoke
  takes its percent off an NPC ship's hit chance (players: 3 stacks of Smoke). The Tracer Thrower series is not served.
* **SeaEvent** kinds for clients (docs/protocol.md): `MineLaid`, `MineBlast`, `MineGone`, `Accident`, `Splash`,
  `Thrower`; Unity draws mines, blasts, fires, smoke, leaks and splash rings from them (World/Sea/SeaBattleFx.cs).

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

* Boarding as a deck scene / land duel with the enemy captain (2007) is not built; resolved as crew rounds.
* Night-only smugglers, merchant/escort traffic and roaming patrol ships on the world map are not built.
* World bosses only appear 10-35 h after server start (2007 post-maintenance timers kept as data).
* Privateer bosses' amity condition, the fleet bribe split 4:3:3 and Caribbean/Tortuga convoys are not modelled.
* Party encounters (ransom split) and team checks at instance entry: per captain only.
* Pirate S/Flag unknown; drawings have no use in the 1.21 recipes.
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
