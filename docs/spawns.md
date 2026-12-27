# Monster spawns: 0.70 client (generated)

Generated from the server's loaded content (generated + hand-made monsters after the load-time repairs of
`ContentFixes`) by `SpawnPlacementTests`: run the Integration tests with `OPENVCO_WRITE_SPAWNS=1` and the client in
`VCO_CLIENT_PATH` (0.70 -> docs/spawns.md, beta 1.21 -> docs/spawns-121.md). Do not edit by hand.

No client file stores spawn coordinates (only which creatures live in a scene), so every position is the ContentGen
placement heuristic (Generator.Placement.cs: packs in level bands away from the arrival gate, bosses at the far end)
plus the repairs below [low], except the instance bosses the 0.70 research places (section "Documented spots").

Rules checked at load (and asserted by `SpawnPlacementTests`):
* every land monster stands on its scene's walk grid (the walk patch: rocks, cliffs, walls, buildings and water are off it),
  with room for its size (1 m, 2 m over 3 m tall, 3 m over 6 m), no trunk, rock or post through its body, on ground the
  scene's entry points reach and not on another monster, else it moves to the nearest such spot (*off blocked ground*);
  one whose only fault is its height is set onto the walk surface (*set onto the ground*);
* no pack stands within 20 m of an NPC or a map npc / person / building mark, or within 12 m of a door, exit
  or arrival point: such a pack moves as a whole to the nearest open wild ground (*out of town*);
* town scenes (cities, interiors) keep no monsters (*out of a town scene*: moved to the port's wild x999 scene);
* monsters generated onto one spot are fanned out (*spread*); empty instances are populated (*placed*).

**111 land scenes, 3453 monsters, 1730 packs.** Repairs: 41 off blocked ground, 29 out of town, 17 placed, 10 set onto the ground, 19 spread.

## Respawn, corpses and live counts

Each spawn carries its timer (ContentGen `Generator.Respawn.cs`): the stopwatch rows of research `gaps3_respawn`
(2010-2011 videos, 2005-2008 17173 guides [high/medium]) where they apply, else the level-band estimate. The server draws
each respawn between the two ends, takes 10 % off per player in the scene beyond the first (never
below 50 %: spawn ticks speed up with the players, 17173 2007-03-14 [high], rate [estimate]), keeps the corpse
for its corpse time (rule default 20 s) and gives a damaged monster to its attacker for 20 s after his
last hit (yellow name: experience, kill and spoils). Spots with a kill limit rest until their scene has been empty for
10 minutes. Live counts: 10 crabs and 8 sea turtles per generated dock beach,
one Depressed Poet in Athens Suburb [estimate], two of each other level-10 suburb mini-boss and packs of 3-5 elsewhere.

| Respawn | Corpse | Kill limit | Spawns | Monsters |
|---|---|---|---|---|
| none (instance copy) | 20 s | - | 261 | Axe Pirate, Baby mice, Barbarian Champion, Barbarian Witch, Barbarian beast trainer, Barbarian chieftain Patty, Barbarian gorilla guardian, Blood giant lizard (+78) |
| 16-23 s | 20 s | - | 48 | Crab |
| 26-38 s | 36 s | - | 7 | Depressed Poet, Evil Alchemist, Greedy Merchant, Mad Blacksmith |
| 30 s | 20 s | - | 314 | Abdallah, Bewitched Mummy, Bull Frog, Coyote, Dry Mummy, Giant Arm Mummy, Green Frog, Jackal (+8) |
| 35-60 s | 20 s | - | 34 | Turtle |
| 38 s | 20 s | - | 73 | Bull Frog, Coyote, Jackal, Killer Bee, Poison Stinger, Poisonous Frog, Toad, Tomb Raider Axeman (+4) |
| 45 s | 20 s | - | 301 | Armoured Sea Serpent, Black Bear, Brown Bear, Cannibal Champion, Cannibal Javeliner, Cannibal Warrior, Cave Lizard, Coyote (+19) |
| 56 s | 20 s | - | 29 | Black Bear, Brown Bear, Grizzly Bear, Tomb Raider |
| 60 s | 20 s | - | 375 | Barbarian, Black-faced Barbarian, Bull Frog, Cannibal crocodile, Caveman Champion, Caveman Hero, Caveman Warrior, Coyote (+22) |
| 60-180 s | 20 s | - | 2 | King Sea Serpent, Minotaur |
| 60-600 s in the copy, until Harold VII falls | 20 s | - | 5 | Pirate Counsellor, Pirate Falchion Expert, Pirate Sword Saint, Pirate's Holy Gun, Pirate's Mysterious Axe |
| 68 s | 20 s | - | 54 | Black Bat, Cave Lizard, Dry Skeleton, Fox Bat, Ghost Bat, Lizard, Poisonous Lizard, Poisonous Scorpion (+1) |
| 75 s | 20 s | - | 40 | Coyote, Imperial's Grave Robber, Jackal, Wild Wolf |
| 79 s | 20 s | - | 32 | Skeletal Archer, Skeletal Axeman, Skeletal Swordsman |
| 90 s | 20 s | - | 445 | Animated Bronze Buddha, Animated Stone Buddha, Animated Wood Buddha, Coyote, Dart Goblin, Forest Samurai, Fury Grey Wolf, Fury Silver Wolf (+28) |
| 105-180 s | 20 s | - | 331 | Bellwether, Goat, Hare, Hedgehog, Pheasant, Red Fox, Reindeer |
| 120 s | 20 s | - | 48 | Viking Axeman, Viking Gunner, Viking Swordsman |
| 135 s | 20 s | - | 53 | Dead Skin Spider, Dry Skeleton, Giant Tarantula, Poisonous Scorpion, Poisonous Tarantula, Single Arm Skeleton |
| 180 s | 20 s | - | 33 | Phantom, Siren, Siren Queen, Syren Queen |
| 225 s | 20 s | - | 28 | Black Fox Spirit, Fox Devil, Fox Spirit |
| 300 s | 20 s | - | 597 | Black Widow, Detective, Frenzied Bear, Gobbling Frog, Guard, Mutant Frog, Queen Bee, Soldier (+2) |
| 600 s | 20 s | - | 12 | Black Spider, Cannibal Hero, Dragon Lizard, Giant Lizard, Giant Lord, Great Sea Serpent, Pirate King, Poisonous crocodile king (+3) |
| 1200 s | 20 s | - | 26 | Animated Buddha Guard, Animated Golden Buddha, Barbarian Champion, Caveman Chieftain, Caveman Sorcerer, Demon Samurai, Golum Knight, Guardian Beast (+14) |
| 1800-3600 s | 20 s | - | 54 | Tamable Black Bear, Tamable Brown Bear, Tamable Darkwing Bat, Tamable Fox Bat, Tamable Giant Tarantula, Tamable Grained Tiger, Tamable Gray Wolf, Tamable Grizzly (+10) |
| 3600 s | 20 s | 3 | 2 | Anubis, Stinky Mummy |
| 604800 s | 20 s | - | 1 | Ancient Tyrannosaurus Rex |

## Documented spots (0.70 research, section I)

research-070 `secI_monster_spawns_and_coords` gives minimap (x, z) spots for instance bosses. ContentGen puts the boss (and the
elites of its floor, moved with it) there when the spot is on the walk patch or within 30 units of it; the load-time
open-ground check above still applies. Inside instance copies monsters do not respawn (research [high]) except the
Pirate Lair's mini-bosses (Hurricane 6F, until Harold VII falls); open-world timers: the section above.

| Boss | Scene | Documented | Placed | Off by |
|---|---|---|---|---|
| Taskmaster Rowan | 1601020 | (-12, 34) | (-10.5, 34) | 1.5 |
| Lizard man Lens | 1601021 | (18, -42) | (7.3, -28.8) | 17 |
| Barbarian chieftain Patty | 1601022 | (-85, 110) | (150.5, 169.3) | 242.8 |
| Grave Robber Leader Dante | 1601023 | (4, -19) | (1.2, -21) | 3.5 |
| Peter. Hoiin | 1601024 | (0, 28) | (-240, 23) | 240.1 |
| Catalina. Hoiin | 1601024 | (0, 28) | (-213, 44) | 213.6 |
| Mayan Clan Leader | 1602102 | (22, -35) | (-185.7, -27.8) | 207.8 |
| Mayan Pontifex | 1602104 | (-16, 47) | (6.7, 9.1) | 44.2 |

A spot far off (Patty, the Hoiins, the Mayan Clan Leader) lies more than 30 units from walkable ground of its floor:
the heuristic place stays (conflict noted in docs/content-sources.md "0.70 research import").

## Spawn ground audit

Every land spawn (dormant boss adds and treasure guardians included) checked against the 0.70 walk data
(OpenVCO.Formats `SpawnGround` / `SpawnAudit`, the server's `MonsterGround`): *OffGrid* off the walk patch (in a rock,
wall, building or water), *Unreachable* on walk patch no entry point of the scene reaches, *Floating* / *Buried* more than
1.5 m above / under the walk surface, *InsideGeometry* a trunk, rock or post through the body, *NoRoom* the creature's
clearance reaches off the walk patch, *Stacked* closer than the two bodies, *CutOffFromPack* a wall or cliff between it
and its pack (the walk round is much longer than the straight line). ContentGen's last pass (`Generator.MonsterGround.cs`)
moves generated spawns that fail; the load-time check above catches the rest. Monsters notice and strike only players
they can walk to (a straight line on the walk grid or a short way round: `World.Reaches`).

| Scene | Name | Kind | Monsters | NoRoom | InsideGeometry | Floating | Buried | Unreachable | OffGrid | Stacked | CutOffFromPack |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 1001001 | Oslo City | city | 11 | - | - | - | - | - | - | - | - |
| 1001002 | Oslo Dock | dock | 10 | - | - | - | - | - | - | - | - |
| 1001999 | Oslo Suburb | suburb | 29 | - | - | - | - | - | - | - | - |
| 1003001 | Hamburg City | city | 26 | - | - | - | - | - | - | - | - |
| 1003002 | Hamburg Dock | dock | 20 | - | - | - | - | - | - | - | - |
| 1003999 | Hamburg Suburb | suburb | 35 | - | - | - | - | - | - | - | - |
| 1004999 | Reykjavik Suburb | suburb | 76 | - | - | - | - | - | - | - | - |
| 1007001 | London City | city | 34 | - | - | - | - | - | - | - | - |
| 1007002 | London Dock | dock | 12 | - | - | - | - | - | - | - | - |
| 1007999 | London Suburb | suburb | 50 | - | - | - | - | - | - | - | - |
| 1008001 | Amsterdam City | city | 5 | - | - | - | - | - | - | - | - |
| 1010001 | Bordeaux City | city | 7 | - | - | - | - | - | - | - | - |
| 1011001 | Lisbon City | city | 14 | - | - | - | - | - | - | - | - |
| 1011002 | Lisbon Port | dock | 7 | - | - | - | - | - | - | - | - |
| 1011999 | Lisbon Suburb | suburb | 103 | - | - | - | - | - | - | - | - |
| 1012001 | Seville City | city | 15 | - | - | - | - | - | - | - | - |
| 1012002 | Seville Port | dock | 7 | - | - | - | - | - | - | - | - |
| 1012999 | Seville Suburb | suburb | 54 | - | - | - | - | - | - | - | - |
| 1016001 | Barcelona City | city | 11 | - | - | - | - | - | - | - | - |
| 1016002 | Barcelona Port | dock | 11 | - | - | - | - | - | - | - | - |
| 1016999 | Barcelona Suburb | suburb | 47 | - | - | - | - | - | - | - | - |
| 1018001 | Genoa City | city | 12 | - | - | - | - | - | - | - | - |
| 1018002 | Genoa Port | dock | 8 | - | - | - | - | - | - | - | - |
| 1018999 | Genoa Suburb | suburb | 72 | - | - | - | - | - | - | - | - |
| 1022001 | Venice City | city | 11 | - | - | - | - | - | - | - | - |
| 1022002 | Venice Port | dock | 7 | - | - | - | - | - | - | - | - |
| 1022999 | Venice Suburb | suburb | 70 | - | - | - | - | - | - | - | - |
| 1024001 | Athens City | city | 8 | - | - | - | - | - | - | - | - |
| 1024002 | Athens Port | dock | 20 | - | - | - | - | - | - | - | - |
| 1024999 | Athens Suburb | suburb | 46 | - | - | - | - | - | - | - | - |
| 1026001 | Istanbul City | city | 18 | - | - | - | - | - | - | - | - |
| 1026002 | Istanbul Port | dock | 6 | - | - | - | - | - | - | - | - |
| 1026999 | Istanbul Suburb | suburb | 104 | - | - | - | - | - | - | - | - |
| 1030001 | Beirut City | city | 11 | - | - | - | - | - | - | - | - |
| 1030002 | Beirut Port | dock | 23 | - | - | - | - | - | - | - | - |
| 1030999 | Beirut Suburb | suburb | 104 | - | - | - | - | - | - | - | - |
| 1032001 | Alexander City | city | 10 | - | - | - | - | - | - | - | - |
| 1032002 | Alexander Port | dock | 25 | - | - | - | - | - | - | - | - |
| 1032021 | Pyramid Passage | instance | 33 | - | - | - | - | - | - | - | - |
| 1032022 | Pyramid Top Level | instance | 51 | - | - | - | - | - | - | - | - |
| 1032999 | Alexander Suburb | suburb | 182 | - | - | - | - | - | - | - | - |
| 1033001 | Tripoli City | city | 20 | - | - | - | - | - | - | - | - |
| 1033002 | Tripoli Port | dock | 5 | - | - | - | - | - | - | - | - |
| 1033999 | Tripoli Suburb | suburb | 62 | - | - | - | - | - | - | - | - |
| 1034001 | Algiers City | city | 17 | - | - | - | - | - | - | - | - |
| 1034002 | Algiers Dock | dock | 7 | - | - | - | - | - | - | - | - |
| 1034999 | Algiers Suburb | suburb | 65 | - | - | - | - | - | - | - | - |
| 1035001 | Stockholm City | city | 20 | - | - | - | - | - | - | - | - |
| 1035002 | Stockholm Dock | dock | 9 | - | - | - | - | - | - | - | - |
| 1035999 | Stockholm Suburb | suburb | 40 | - | - | - | - | - | - | - | - |
| 1036001 | Madeira City | city | 8 | - | - | - | - | - | - | - | - |
| 1036002 | Madeira Suburb | dock | 4 | - | - | - | - | - | - | - | - |
| 1036999 | Madeira Suburb | suburb | 29 | - | - | - | - | - | - | - | - |
| 1037001 | Las Palmas City | city | 7 | - | - | - | - | - | - | - | - |
| 1037999 | Las Palmas Suburb | suburb | 40 | - | - | - | - | - | - | - | - |
| 1038020 | Goree Island Dungeon | instance | 41 | - | - | - | - | - | - | - | - |
| 1040999 | Congo Jungle | suburb | 36 | - | - | - | - | - | - | - | - |
| 1041999 | Cape Town Suburb | suburb | 35 | - | - | - | - | - | - | - | - |
| 1043999 | Mogadishu Suburb | suburb | 49 | - | - | - | - | - | - | - | - |
| 1047999 | Basra Suburb | suburb | 81 | - | - | - | - | - | - | - | - |
| 1048020 | Inside Taj Mahal | instance | 25 | - | - | - | - | - | - | - | - |
| 1048999 | Bombay Suburb | suburb | 58 | - | - | - | - | - | - | - | - |
| 1051999 | Semarang Suburb | suburb | 56 | - | - | - | - | - | - | - | - |
| 1053002 | Quanzhou Port | dock | 5 | - | - | - | - | - | - | - | - |
| 1054001 | Seoul Port | city | 38 | - | - | - | - | - | - | - | - |
| 1055002 | Nagasaki Dock | dock | 9 | - | - | - | - | - | - | - | - |
| 1056002 | Edo Dock | dock | 7 | - | - | - | - | - | - | - | - |
| 1056020 | Shogun's Residence | instance | 23 | - | - | - | - | - | - | - | - |
| 1058020 | Imperial Mausoleum Level 1 | instance | 13 | - | - | - | - | - | - | - | - |
| 1058021 | Imperial Mausoleum Level 2 | instance | 16 | - | - | - | - | - | - | - | - |
| 1058999 | Beijing Suburb | suburb | 43 | - | - | - | - | - | - | - | - |
| 1059999 | Jejudo Suburb | suburb | 31 | - | - | - | - | - | - | - | - |
| 1060999 | Ulleung Suburb | suburb | 26 | - | - | - | - | - | - | - | - |
| 1501001 | Sardinia | island | 58 | - | - | - | - | - | - | - | - |
| 1502001 | Thassos Island | island | 55 | - | - | - | - | - | - | - | - |
| 1503001 | Madagascar | island | 28 | - | - | - | - | - | - | - | - |
| 1503018 | Madagascar Cave | instance | 58 | - | - | - | - | - | - | - | - |
| 1504001 | Corsica Bandit Camp | island | 8 | - | - | - | - | - | - | - | - |
| 1505001 | Crete Bandit Camp | island | 14 | - | - | - | - | - | - | - | - |
| 1505005 | First Floor of Crete Maze | instance | 25 | - | - | - | - | - | - | - | - |
| 1505006 | Second Floor of Crete Maze | instance | 39 | - | - | - | - | - | - | - | - |
| 1505007 | Third Floor of Crete Maze | instance | 34 | - | - | - | - | - | - | - | - |
| 1505999 | Crete Inland | suburb | 43 | - | - | - | - | - | - | - | - |
| 1506001 | Cyprus Island | island | 44 | - | - | - | - | - | - | - | - |
| 1507001 | Lemnos Isle | island | 49 | - | - | - | - | - | - | - | - |
| 1508001 | Sicily Island Inland | suburb | 52 | - | - | - | - | - | - | - | - |
| 1508008 | Sicily Caves | instance | 26 | - | - | - | - | - | - | - | - |
| 1508011 | Mallorca Inland | suburb | 42 | - | - | - | - | - | - | - | - |
| 1508018 | Mallorca Caves | instance | 36 | - | - | - | - | - | - | - | - |
| 1509001 | Faial Inland | suburb | 52 | - | - | - | - | - | - | - | - |
| 1509011 | Santa Maria Island | island | 91 | - | - | - | - | - | - | - | - |
| 1510001 | Taiwan Island | island | 19 | - | - | - | - | - | - | - | - |
| 1601002 | Hurricane Island Beach | dock | 16 | - | - | - | - | - | - | - | - |
| 1601020 | Hurricane Island Beach | instance | 38 | - | - | - | - | - | - | - | - |
| 1601021 | Hurricane island lizard cave | instance | 34 | - | - | - | - | - | - | - | - |
| 1601022 | Cliff valley | instance | 40 | - | - | - | - | - | - | - | - |
| 1601023 | Ancient grave | instance | 26 | - | - | - | - | - | - | - | - |
| 1601024 | Giant Ship of Hurricane Island | instance | 8 | - | - | - | - | - | - | - | - |
| 1601025 | Secret Cave of Hurricane Island | instance | 26 | - | - | - | - | - | - | - | - |
| 1602101 | Rain Forest Relic | instance | 30 | - | - | - | - | - | - | - | - |
| 1602102 | Deep Forest | instance | 27 | - | - | - | - | - | - | - | - |
| 1602103 | Lost World | instance | 27 | - | - | - | - | - | - | - | - |
| 1602104 | Grave City | instance | 19 | - | - | - | - | - | - | - | - |
| 1602201 | Unknown Instance 201 | instance | 8 | - | - | - | - | - | - | - | - |
| 1602303 | The Cave of Flames | instance | 9 | - | - | - | - | - | - | - | - |
| 1701001 | Colony 1 stage 1 | island | 9 | - | - | - | - | - | - | - | - |
| 1701002 | Colony 1 stage 2 | dock | 3 | - | - | - | - | - | - | - | - |
| 1702001 | Colony 2 stage 1 | island | 12 | - | - | - | - | - | - | - | - |
| 1702002 | Colony 2 stage 2 | dock | 6 | - | - | - | - | - | - | - | - |
| 1703001 | Colony 3 stage 1 | island | 6 | - | - | - | - | - | - | - | - |
| 1703002 | Colony 3 stage 2 | dock | 6 | - | - | - | - | - | - | - | - |
| total | 111 scenes | | 3453 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |

| Scene | Name | Kind | Monsters | Packs | Levels | Walk grid | Repairs |
|---|---|---|---|---|---|---|---|
| 1001001 | Oslo City | city | Guard x10, Soldier | 9 | 80 | walk patch | - |
| 1001002 | Oslo Dock | dock | Guard x9, Soldier | 9 | 80 | walk patch | - |
| 1001999 | Oslo Suburb | suburb | Dasher the Christmas Elk, Viking Axeman x8, Viking Gunner x4, Viking Lord, Viking Swordsman x13, Guard x2 | 9 | 10-80 | walk patch | 3 spread |
| 1003001 | Hamburg City | city | Guard x25, Soldier | 16 | 80 | walk patch | - |
| 1003002 | Hamburg Dock | dock | Guard x19, Soldier | 15 | 80 | walk patch | - |
| 1003999 | Hamburg Suburb | suburb | Prancer the Christmas Elk, Viking Axeman x8, Viking Gunner x4, Viking Lord, Viking Swordsman x16, Guard x5 | 12 | 10-80 | walk patch | 1 off blocked ground |
| 1004999 | Reykjavik Suburb | suburb | Killer Bee x8, Poison Stinger x4, Queen Bee, Reykjavik Monster x5, Tamable Brown Bear x3, Wild Boar x4, Pirate King, Pirate Saberer x8, Pirate Sharp Shooter x5, Pirate Swordsman x8, Skeletal Archer x4, Skeletal Axeman x4, Skeletal Swordsman x4, Viking Axeman x4, Viking Gunner x4, Viking Lord, Viking Swordsman x4, Guard x2, Soldier x2 | 26 | 20-80 | walk patch | - |
| 1007001 | London City | city | Guard x33, Soldier | 14 | 80 | walk patch | - |
| 1007002 | London Dock | dock | Guard x11, Soldier | 11 | 80 | walk patch | 1 off blocked ground |
| 1007999 | London Suburb | suburb | Vixen the Christmas Elk, Viking Axeman x12, Viking Gunner x12, Viking Lord, Viking Swordsman x21, Guard x3 | 14 | 10-80 | walk patch | 2 off blocked ground |
| 1008001 | Amsterdam City | city | Guard x4, Soldier | 4 | 80 | walk patch | - |
| 1010001 | Bordeaux City | city | Guard x6, Soldier | 5 | 80 | walk patch | - |
| 1011001 | Lisbon City | city | Guard x13, Soldier | 6 | 80 | walk patch | - |
| 1011002 | Lisbon Port | dock | Guard x6, Soldier | 5 | 80 | walk patch | - |
| 1011999 | Lisbon Suburb | suburb | Coyote, Jackal x8, Wild Wolf x7, Bull Frog x8, Poisonous Frog x4, Toad x9, Tomb Raider Axeman x4, Tomb Raider Musketeer x4, Tomb Raider Swordsman x10, Black Bear x8, Brown Bear x8, Grizzly Bear x9, Tomb Raider x19, Guard x2, Soldier x2 | 50 | 15-80 | walk patch | 1 off blocked ground |
| 1012001 | Seville City | city | Guard x14, Soldier | 10 | 80 | walk patch | - |
| 1012002 | Seville Port | dock | Guard x6, Soldier | 6 | 80 | walk patch | - |
| 1012999 | Seville Suburb | suburb | Coyote x14, Jackal x21, Wild Wolf x14, Wolf Lord, Guard x2, Soldier x2 | 33 | 15-80 | walk patch | - |
| 1016001 | Barcelona City | city | Guard x10, Soldier | 8 | 80 | walk patch | - |
| 1016002 | Barcelona Port | dock | Guard x10, Soldier | 7 | 80 | walk patch | - |
| 1016999 | Barcelona Suburb | suburb | Coyote x12, Jackal x18, Wild Wolf x12, Wolf Lord, Guard x2, Soldier x2 | 22 | 15-80 | walk patch | - |
| 1018001 | Genoa City | city | Guard x11, Soldier | 9 | 80 | walk patch | - |
| 1018002 | Genoa Port | dock | Guard x6, Soldier x2 | 8 | 80 | walk patch | - |
| 1018999 | Genoa Suburb | suburb | Coyote x20, Jackal x29, Wild Wolf x18, Wolf Lord, Guard x2, Soldier x2 | 40 | 15-80 | walk patch | 3 spread |
| 1022001 | Venice City | city | Guard x10, Soldier | 9 | 80 | walk patch | - |
| 1022002 | Venice Port | dock | Guard x6, Soldier | 6 | 80 | walk patch | - |
| 1022999 | Venice Suburb | suburb | Comet the Christmas Elk, Coyote x21, Jackal x24, Wild Wolf x19, Wolf Lord, Guard x2, Soldier x2 | 44 | 10-80 | walk patch | 1 off blocked ground, 2 set onto the ground |
| 1024001 | Athens City | city | Guard x7, Soldier | 6 | 80 | walk patch | - |
| 1024002 | Athens Port | dock | Crab x10, Turtle x3, Guard x6, Soldier | 9 | 0-80 | walk patch | 2 out of town |
| 1024999 | Athens Suburb | suburb | Pheasant x8, Red Fox x8, Tamable Red Fox x3, Bellwether x7, Cupid the Christmas Elk, Depressed Poet, Goat x7, Reindeer x7, Guard x2, Soldier x2 | 26 | 1-80 | walk patch | 2 off blocked ground, 1 spread |
| 1026001 | Istanbul City | city | Guard x17, Soldier | 11 | 80 | walk patch | - |
| 1026002 | Istanbul Port | dock | Guard x5, Soldier | 5 | 80 | walk patch | - |
| 1026999 | Istanbul Suburb | suburb | Hare x13, Hedgehog x13, Scarecrow x3, Pheasant x14, Red Fox x14, Bellwether x14, Goat x17, Mad Blacksmith x2, Reindeer x10, Guard x2, Soldier x2 | 44 | 0-80 | walk patch | 2 off blocked ground |
| 1030001 | Beirut City | city | Guard x10, Soldier | 7 | 80 | walk patch | - |
| 1030002 | Beirut Port | dock | Crab x10, Turtle x8, Guard x5 | 7 | 0-80 | walk patch | - |
| 1030999 | Beirut Suburb | suburb | Hare x13, Hedgehog x13, Scarecrow x3, Tamable Hare x3, Pheasant x10, Red Fox x10, Bellwether x14, Goat x16, Greedy Merchant x2, Reindeer x10, Guard x10 | 40 | 0-80 | walk patch | 3 off blocked ground |
| 1032001 | Alexander City | city | Guard x9, Soldier | 8 | 80 | walk patch | - |
| 1032002 | Alexander Port | dock | Crab x10, Turtle x8, Guard x6, Soldier | 9 | 0-80 | walk patch | - |
| 1032021 | Pyramid Passage | instance | Bewitched Mummy x15, Dry Mummy x9, Giant Arm Mummy x8, Stinky Mummy | 14 | 29 | walk patch | - |
| 1032022 | Pyramid Top Level | instance | Anubis, Bewitched Mummy x7, Dry Mummy x16, Giant Arm Mummy x16, Stinky Mummy x7, Lord of Pharaoh x4 | 25 | 29-100 | walk patch | - |
| 1032999 | Alexander Suburb | suburb | Hare x17, Hedgehog x17, Pheasant x18, Red Fox x14, Tamable Pheasant x3, Scarecrow x3, Bellwether x16, Evil Alchemist x2, Goat x16, Reindeer x16, Tomb Raider Axeman x16, Tomb Raider Leader, Tomb Raider Musketeer x16, Tomb Raider Swordsman x22, Guard x5 | 108 | 0-80 | walk patch | - |
| 1033001 | Tripoli City | city | Guard x19, Soldier | 11 | 80 | walk patch | 1 off blocked ground |
| 1033002 | Tripoli Port | dock | Guard x4, Soldier | 5 | 80 | walk patch | - |
| 1033999 | Tripoli Suburb | suburb | Scarecrow x3, Coyote x18, Jackal x22, Wild Wolf x14, Wolf Lord, Guard x2, Soldier x2 | 35 | 13-80 | walk patch | 2 off blocked ground |
| 1034001 | Algiers City | city | Guard x16, Soldier | 13 | 80 | walk patch | - |
| 1034002 | Algiers Dock | dock | Guard x6, Soldier | 4 | 80 | walk patch | - |
| 1034999 | Algiers Suburb | suburb | Scarecrow x3, Coyote x18, Jackal x23, Wild Wolf x16, Wolf Lord, Guard x2, Soldier x2 | 40 | 13-80 | walk patch | 1 off blocked ground |
| 1035001 | Stockholm City | city | Guard x19, Soldier | 14 | 80 | walk patch | - |
| 1035002 | Stockholm Dock | dock | Guard x8, Soldier | 8 | 80 | walk patch | - |
| 1035999 | Stockholm Suburb | suburb | Dancer the Christmas Elk, Viking Axeman x12, Viking Gunner x8, Viking Lord, Viking Swordsman x8, Pirate, Viking x7, Guard x2 | 15 | 10-80 | walk patch | 1 off blocked ground |
| 1036001 | Madeira City | city | Guard x7, Soldier | 6 | 80 | walk patch | - |
| 1036002 | Madeira Suburb | dock | Guard x3, Soldier | 4 | 80 | walk patch | - |
| 1036999 | Madeira Suburb | suburb | Killer Bee x8, Poison Stinger x6, Queen Bee, Wild Boar x10, Guard x2, Soldier x2 | 14 | 20-80 | walk patch | 1 off blocked ground, 3 spread |
| 1037001 | Las Palmas City | city | Guard x6, Soldier | 5 | 80 | walk patch | - |
| 1037999 | Las Palmas Suburb | suburb | Coyote x9, Jackal x11, Wild Wolf x15, Wolf Lord, Guard x2, Soldier x2 | 22 | 15-80 | walk patch | - |
| 1038020 | Goree Island Dungeon | instance | Tamable Black Bear x3, Jailer x10, Portuguese Slave-monger x9, Spanish Slave-monger x18, Wardenry | 13 | 40-65 | walk patch | 1 off blocked ground |
| 1040999 | Congo Jungle | suburb | Gorilla x12, King Kong, Rhinoceros x15, Zebra x8 | 10 | 68 | walk patch | - |
| 1041999 | Cape Town Suburb | suburb | Coyote x8, Jackal x8, Wild Wolf x14, Wolf Lord, Guard x2, Soldier x2 | 9 | 15-80 | walk patch | - |
| 1043999 | Mogadishu Suburb | suburb | Coyote x16, Jackal x14, Wild Wolf x15, Guard x2, Soldier x2 | 27 | 15-80 | walk patch | - |
| 1047999 | Basra Suburb | suburb | Dart Goblin x24, Goblin Spearman x24, Jungle Goblin x24, Poison Dart Goblin x5, Guard x2, Soldier x2 | 57 | 71-80 | walk patch | - |
| 1048020 | Inside Taj Mahal | instance | Phantom x8, Phantom Lord, Siren x8, Siren Queen x8 | 7 | 80 | walk patch | - |
| 1048999 | Bombay Suburb | suburb | Hedgehog x5, Coyote, Jackal x7, Wild Boar x5, Tomb Raider Axeman x8, Tomb Raider Musketeer x8, Tomb Raider Swordsman x5, Guard x2, Phantom x8, Soldier x2, Syren Queen x7 | 29 | 0-80 | walk patch | 2 off blocked ground |
| 1051999 | Semarang Suburb | suburb | Cave Lizard x4, Lizard x4, Poisonous Lizard x4, Tamable Fox Bat x3, Dry Skeleton x4, Poisonous Scorpion x4, Single Arm Skeleton x4, Guard x2, Soldier x2, Animated Bronze Buddha x8, Animated Buddha Guard, Animated Golden Buddha, Animated Stone Buddha x8, Animated Wood Buddha x7 | 18 | 41-83 | walk patch | 1 off blocked ground |
| 1053002 | Quanzhou Port | dock | Detective x2, Guard x2, Soldier | 5 | 80 | walk patch | - |
| 1054001 | Seoul Port | city | Guard x37, Soldier | 26 | 80 | walk patch | - |
| 1055002 | Nagasaki Dock | dock | Guard x8, Soldier | 4 | 80 | walk patch | - |
| 1056002 | Edo Dock | dock | Guard x6, Soldier | 5 | 80 | walk patch | - |
| 1056020 | Shogun's Residence | instance | Demon Samurai, Forest Samurai x7, Mountain Samurai x7, Shogun, Wind Samurai x7 | 11 | 89 | walk patch | - |
| 1058020 | Imperial Mausoleum Level 1 | instance | Mausoleum Dragon Guard x4, Mausoleum Guard Captain, Mausoleum Phoenix Guard x4, Mausoleum Tiger Guard x4 | 4 | 95 | walk patch | - |
| 1058021 | Imperial Mausoleum Level 2 | instance | Golum Knight, Guardian Elf Tiger, Guardian Firewolf, Polearm Golum x4, Scimitar Golum x4, Swordsman Golum x4, Guardian Beast | 7 | 98-100 | walk patch | - |
| 1058999 | Beijing Suburb | suburb | Imperial's Grave Robber x8, Tamable Skewbald Tiger x3, Black Fox Spirit x12, Fox Devil x8, Fox Spirit x11, Original Fox Devil | 12 | 20-92 | walk patch | - |
| 1059999 | Jejudo Suburb | suburb | Tamable White Tiger x3, Guard x2, Soldier x2, Fury Grey Wolf x8, Fury Silver Wolf x8, Fury White Wolf x8 | 15 | 74-97 | walk patch | 4 off blocked ground |
| 1060999 | Ulleung Suburb | suburb | Guarding Elftiger x22, Guard x2, Soldier x2 | 6 | 64-80 | walk patch | - |
| 1501001 | Sardinia | island | Coyote x12, Jackal x11, Tamable Jackal x3, Wild Wolf x16, Green Frog x4, Bull Frog x4, Poisonous Frog x4, Toad x4 | 42 | 15-23 | walk patch | - |
| 1502001 | Thassos Island | island | Coyote x16, Jackal x16, Wild Wolf x15, Wolf Lord, Abdallah x7 | 38 | 15-20 | walk patch | - |
| 1503001 | Madagascar | island | Spotted Tiger x4, Striped Tiger x16, Tamable Grained Tiger x3, White Tiger x4, White-eyed Tiger | 7 | 74 | walk patch | - |
| 1503018 | Madagascar Cave | instance | Caveman Champion x17, Caveman Chieftain, Caveman Hero x18, Caveman Sorcerer, Caveman Warrior x21 | 18 | 77 | walk patch | - |
| 1504001 | Corsica Bandit Camp | island | Guard x8 | 6 | 80 | walk patch | - |
| 1505001 | Crete Bandit Camp | island | Black Widow x7, Guard x7 | 8 | 25-80 | walk patch | 2 off blocked ground, 3 spread |
| 1505005 | First Floor of Crete Maze | instance | Dry Skeleton x8, Poisonous Scorpion x11, Single Arm Skeleton x5, Skeleton Swordsman | 8 | 47 | walk patch | - |
| 1505006 | Second Floor of Crete Maze | instance | Black Spider, Dead Skin Spider x14, Giant Tarantula x8, Poisonous Tarantula x10, Tamable Giant Tarantula x3, Tamable Hard-shelled Tarantula x3 | 12 | 50 | walk patch | 1 off blocked ground |
| 1505007 | Third Floor of Crete Maze | instance | Minotaur, Skeletal Archer x14, Skeletal Axeman x7, Skeletal Knight, Skeletal Swordsman x11 | 11 | 53 | walk patch | - |
| 1505999 | Crete Inland | suburb | Pirate King, Pirate Saberer x12, Pirate Sharp Shooter x12, Pirate Swordsman x18 | 11 | 44 | walk patch | - |
| 1506001 | Cyprus Island | island | Coyote x11, Jackal x20, Tamable Gray Wolf x3, Wild Wolf x9, Wolf Lord | 20 | 15 | walk patch | 1 off blocked ground, 3 spread |
| 1507001 | Lemnos Isle | island | Coyote x13, Jackal x19, Tamable Wild Wolf x3, Wild Wolf x13, Wolf Lord | 43 | 15 | walk patch | - |
| 1508001 | Sicily Island Inland | suburb | Killer Bee x16, Poison Stinger x16, Queen Bee, Tamable Wild Boar x3, Wild Boar x16 | 47 | 20 | walk patch | - |
| 1508008 | Sicily Caves | instance | Tamable Killer Bee x3, Bull Frog x7, Gobbling Frog, Mutant Frog, Poisonous Frog x7, Toad x7 | 9 | 20-23 | walk patch | - |
| 1508011 | Mallorca Inland | suburb | Black Bear x4, Brown Bear x4, Frenzied Bear x5, Grizzly Bear x4, Tamable Grizzly x3, Cannibal Champion x4, Cannibal Hero, Cannibal Javeliner x4, Cannibal Warrior x13 | 15 | 32-35 | walk patch | - |
| 1508018 | Mallorca Caves | instance | Black Bat x5, Fox Bat x5, Ghost Bat x5, Tamable Darkwing Bat x3, Vampire Bat, Cave Lizard x5, Dragon Lizard, Giant Lizard, Lizard x5, Poisonous Lizard x5 | 16 | 38-41 | walk patch | - |
| 1509001 | Faial Inland | suburb | Cave Lizard x4, Lizard x7, Poisonous Lizard x4, Dry Skeleton x4, Poisonous Scorpion x6, Single Arm Skeleton x4, Dead Skin Spider x15, Giant Tarantula x4, Poisonous Tarantula x4 | 26 | 41-50 | walk patch | - |
| 1509011 | Santa Maria Island | island | Giant x16, Giant Lord, Green Stone Golem x13, Yellow Stone Golem x10, Armoured Sea Serpent x16, Great Sea Serpent, Herculean Sea Serpent x14, King Sea Serpent, Swift Sea Serpent x12, Giant sea Serpent x7 | 79 | 56-69 | walk patch | - |
| 1510001 | Taiwan Island | island | Barbarian x4, Barbarian Champion, Black-faced Barbarian x4, Helmeted Barbarian x10 | 5 | 86 | walk patch | - |
| 1601002 | Hurricane Island Beach | dock | Poisonous crocodile x5, Cannibal crocodile x5, Mature cannibal crocodile x4, Poisonous crocodile king, Ancient Tyrannosaurus Rex | 5 | 86-92 | walk patch | - |
| 1601020 | Hurricane Island Beach | instance | Baby mice x5, Bug x5, Cave manis pentadactyla x5, Golden pirate mineworker x5, Ground-escaping manis pentadactyla x4, Rapid manis pentadactyla x4, Golden pirate explorer x4, Golden pirate supervisor x4, Golden pirate supervisor chief, Taskmaster Rowan | 10 | 91-100 | walk patch | - |
| 1601021 | Hurricane island lizard cave | instance | Sharp claw cave lizard x15, Landification cave lizard x5, Steel skin cave lizard x4, Green throat poisonous lizard x4, Blood giant lizard x4, Mutant stormy lizard, Lizard man Lens | 8 | 95-105 | walk patch | 3 off blocked ground, 2 spread |
| 1601022 | Cliff valley | instance | Cliff valley female lion x4, Cliff valley male lion x4, Deinonychus x4, Grey-winged vulture x4, Barbarian Champion x7, Barbarian beast trainer x3, Giant vulture x2, Stegosaur x3, Barbarian Witch x3, Cliff Valley Guardian, Barbarian gorilla guardian, Cliff valley lion king, Barbarian chieftain Patty, Cliff Valley gorilla king, Cliff valley tyrannosaurus king | 16 | 100-105 | walk patch | - |
| 1601023 | Ancient grave | instance | Grave skeleton guardian x9, Grave zombie x5, Grave blood corpse x4, Vicious Progeny x4, Grave Robber Leader Dante's skeleton, Phantom Lord Projester, Mutant Corpse Lord, Grave Robber Leader Dante | 9 | 105-110 | walk patch | 1 off blocked ground, 1 spread |
| 1601024 | Giant Ship of Hurricane Island | instance | Hilton Lace, Manic Hound, War Dancer x4, Catalina. Hoiin, Peter. Hoiin | 5 | 95-115 | walk patch | 1 out of town, 1 placed |
| 1601025 | Secret Cave of Hurricane Island | instance | Axe Pirate x4, Sword Pirate x4, Falchion Pirate x4, Gun Pirate x4, Stealthy Pirate x4, Pirate Counsellor, Pirate Falchion Expert, Pirate Sword Saint, Pirate's Holy Gun, Pirate's Mysterious Axe, Harold VII | 11 | 115-120 | walk patch | 5 off blocked ground, 10 out of town, 1 set onto the ground |
| 1602101 | Rain Forest Relic | instance | Small Wildman x4, Evil Beast Trainer, Evil Mage Image, Flower Viper x4, Forest Cobra x4, Forest Viper x4, Poisonous Spider x4, Puma x4, Python x3, Ghost Puma | 10 | 20-122 | walk patch | - |
| 1602102 | Deep Forest | instance | Mayan Clan Leader, Life Stealing Spider x3, Mayan Spearman x4, Mayan Warrior x4, Wild Puma x3, Wolf Toothed Spider x3, Female Lion x3, Mammoth x2, Vicious Lion x3, Spider King | 10 | 120-123 | walk patch | - |
| 1602103 | Lost World | instance | Mayan King, Female Mayan Mage x4, Male Mayan Mage x4, Mayan Temple Mage x3, Mayan Sun Follower x3, Mayan Temple Warrior x3, Sun Guard x3, Executioner x4, Mayan Judge, Sun Guard Leader | 13 | 120-124 | walk patch | - |
| 1602104 | Grave City | instance | Mayan Grave Robber x4, Mayan Robber x4, Mayan Elder x3, Mayan Killer x3, Mayan Snake Hunter x3, Lost Crusader, Mayan Pontifex | 7 | 123-126 | walk patch | - |
| 1602201 | Unknown Instance 201 | instance | Cave Lizard x8 | 1 | 41 | walk patch | 8 out of town, 8 placed, 4 set onto the ground |
| 1602303 | The Cave of Flames | instance | Sealed Firewolf x7, Sealed Firewolf Leader, Hydra | 4 | 95-120 | walk patch | 1 off blocked ground, 8 out of town, 8 placed, 3 set onto the ground |
| 1701001 | Colony 1 stage 1 | island | Crab x6, Turtle x3 | 3 | 0 | walk patch | - |
| 1701002 | Colony 1 stage 2 | dock | Crab x3 | 1 | 0 | walk patch | - |
| 1702001 | Colony 2 stage 1 | island | Crab x9, Turtle x3 | 3 | 0 | walk patch | - |
| 1702002 | Colony 2 stage 2 | dock | Crab x3, Turtle x3 | 2 | 0 | walk patch | - |
| 1703001 | Colony 3 stage 1 | island | Crab x3, Turtle x3 | 2 | 0 | walk patch | - |
| 1703002 | Colony 3 stage 2 | dock | Crab x3, Turtle x3 | 2 | 0 | walk patch | - |

## Repairs applied at load

Grouped by scene, monster and repair; positions are the group's average (x, z).

| Scene | Monster | Repair | Count | From | To | Moved (m) |
|---|---|---|---|---|---|---|
| 1003999 Hamburg Suburb | Guard | off blocked ground | 1 | (63.8, 35.1) | (64.3, 35.1) | 0.5 |
| 1007002 London Dock | Guard | off blocked ground | 1 | (63.7, -92.9) | (63.4, -92.6) | 0.5 |
| 1007999 London Suburb | Guard | off blocked ground | 2 | (107.2, 153.6) | (107.7, 153.6) | 0.5 |
| 1011999 Lisbon Suburb | Soldier | off blocked ground | 1 | (88.3, -27.6) | (88.8, -26.7) | 1.0 |
| 1022999 Venice Suburb | Guard | off blocked ground | 1 | (-73.4, 225.4) | (-74.3, 224.9) | 1.0 |
| 1022999 Venice Suburb | Soldier | set onto the ground | 2 | (-74.1, 210.6) | (-74.1, 210.6) | 0.0 |
| 1024002 Athens Port | Turtle | out of town | 2 | (8.0, -17.0) | (10.0, -13.5) | 4.0 |
| 1024999 Athens Suburb | Guard | off blocked ground | 1 | (247.3, -146.3) | (246.5, -145.8) | 1.0 |
| 1024999 Athens Suburb | Tamable Red Fox | off blocked ground | 1 | (226.7, -67.8) | (227.1, -67.5) | 0.5 |
| 1026999 Istanbul Suburb | Soldier | off blocked ground | 2 | (171.3, -149.1) | (171.8, -149.5) | 0.7 |
| 1030999 Beirut Suburb | Guard | off blocked ground | 2 | (9.6, -128.6) | (9.2, -128.6) | 0.5 |
| 1030999 Beirut Suburb | Tamable Hare | off blocked ground | 1 | (-121.9, -198.2) | (-118.9, -195.4) | 4.0 |
| 1033001 Tripoli City | Guard | off blocked ground | 1 | (5.2, -65.2) | (4.9, -64.9) | 0.5 |
| 1033999 Tripoli Suburb | Guard | off blocked ground | 1 | (-15.2, -137.8) | (-15.7, -138.7) | 1.0 |
| 1033999 Tripoli Suburb | Soldier | off blocked ground | 1 | (-30.1, -136.7) | (-30.6, -137.6) | 1.0 |
| 1034999 Algiers Suburb | Soldier | off blocked ground | 1 | (-349.9, 593.0) | (-351.0, 592.0) | 1.5 |
| 1035999 Stockholm Suburb | Guard | off blocked ground | 1 | (197.5, 75.5) | (197.1, 75.2) | 0.5 |
| 1036999 Madeira Suburb | Soldier | off blocked ground | 1 | (-297.0, 62.4) | (-297.0, 62.9) | 0.5 |
| 1038020 Goree Island Dungeon | Tamable Black Bear | off blocked ground | 1 | (-95.6, -22.2) | (-94.6, -22.2) | 1.0 |
| 1048999 Bombay Suburb | Guard | off blocked ground | 1 | (-420.5, 219.8) | (-421.0, 218.9) | 1.0 |
| 1048999 Bombay Suburb | Soldier | off blocked ground | 1 | (-408.0, 219.6) | (-408.5, 218.7) | 1.0 |
| 1051999 Semarang Suburb | Tamable Fox Bat | off blocked ground | 1 | (-41.6, -470.9) | (-38.4, -467.7) | 4.5 |
| 1059999 Jejudo Suburb | Soldier | off blocked ground | 1 | (-121.7, 473.3) | (-121.2, 474.2) | 1.0 |
| 1059999 Jejudo Suburb | Tamable White Tiger | off blocked ground | 3 | (-151.2, 379.3) | (-101.4, 372.0) | 50.3 |
| 1505001 Crete Bandit Camp | Black Widow | off blocked ground | 2 | (43.9, -113.7) | (43.3, -114.6) | 1.0 |
| 1505006 Second Floor of Crete Maze | Tamable Giant Tarantula | off blocked ground | 1 | (-160.4, -80.3) | (-159.9, -80.3) | 0.5 |
| 1506001 Cyprus Island | Tamable Gray Wolf | off blocked ground | 1 | (-364.4, -85.5) | (-364.0, -85.8) | 0.5 |
| 1601021 Hurricane island lizard cave | Sharp claw cave lizard | off blocked ground | 3 | (5.5, -28.4) | (5.5, -28.5) | 0.7 |
| 1601023 Ancient grave | Grave Robber Leader Dante | off blocked ground | 1 | (1.7, -20.1) | (1.2, -21.0) | 1.0 |
| 1601024 Giant Ship of Hurricane Island | Hilton Lace | out of town | 1 | (-222.1, 30.9) | (-213.2, 41.6) | 14.0 |
| 1601025 Secret Cave of Hurricane Island | Axe Pirate | out of town | 4 | (-11.5, -21.9) | (-10.0, -12.0) | 10.0 |
| 1601025 Secret Cave of Hurricane Island | Falchion Pirate | off blocked ground | 4 | (-8.4, -12.4) | (-7.9, -12.6) | 0.8 |
| 1601025 Secret Cave of Hurricane Island | Falchion Pirate | out of town | 4 | (-11.0, -24.1) | (-8.4, -12.4) | 12.0 |
| 1601025 Secret Cave of Hurricane Island | Pirate Sword Saint | off blocked ground | 1 | (-9.5, -15.8) | (-9.9, -15.4) | 0.5 |
| 1601025 Secret Cave of Hurricane Island | Pirate Sword Saint | out of town | 1 | (-14.0, -37.3) | (-9.5, -15.8) | 22.0 |
| 1601025 Secret Cave of Hurricane Island | Pirate's Mysterious Axe | out of town | 1 | (-9.8, -38.0) | (-5.3, -16.5) | 22.0 |
| 1601025 Secret Cave of Hurricane Island | Pirate's Mysterious Axe | set onto the ground | 1 | (-5.3, -16.5) | (-5.3, -16.5) | 0.0 |
| 1602201 Unknown Instance 201 | Cave Lizard | out of town | 8 | (-7.0, 29.9) | (5.0, 48.7) | 22.2 |
| 1602201 Unknown Instance 201 | Cave Lizard | set onto the ground | 4 | (7.9, 41.4) | (7.9, 41.4) | 0.0 |
| 1602303 The Cave of Flames | Sealed Firewolf | out of town | 7 | (-97.9, 3.9) | (-106.6, 25.5) | 23.4 |
| 1602303 The Cave of Flames | Sealed Firewolf | set onto the ground | 3 | (-108.7, 21.1) | (-108.7, 21.1) | 0.0 |
| 1602303 The Cave of Flames | Sealed Firewolf Leader | off blocked ground | 1 | (-100.7, 8.3) | (-99.2, 8.3) | 1.5 |
| 1602303 The Cave of Flames | Sealed Firewolf Leader | out of town | 1 | (-92.1, 0.0) | (-100.7, 8.3) | 12.0 |

Also: 19 monsters generated onto one spot fanned out (1.6 m x sqrt(k) on a golden-angle spiral), 17 placed in empty instances (1601024, 1602201, 1602303).
