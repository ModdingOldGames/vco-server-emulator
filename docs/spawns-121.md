# Monster spawns: beta 1.21 client (generated)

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

**53 land scenes, 990 monsters, 313 packs.** Repairs: 174 off blocked ground, 19 out of town, 2 set onto the ground, 52 spread.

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
| 16-23 s | 20 s | - | 40 | Crab |
| 26-38 s | 36 s | - | 7 | Depressed Poet, Evil Alchemist, Greedy Merchant, Mad Blacksmith |
| 30 s | 20 s | - | 279 | Bewitched Mummy, Bull Frog, Coyote, Dry Mummy, Giant Arm Mummy, Jackal, Killer Bee, Poison Stinger (+8) |
| 35-60 s | 20 s | - | 128 | Bellwether, Goat, Hare, Hedgehog, Pheasant, Red Fox, Reindeer, Turtle |
| 45 s | 20 s | - | 216 | Armoured Sea Serpent, Black Bat, Black Bear, Brown Bear, Cannibal Champion, Cannibal Javeliner, Cannibal Warrior, Cave Lizard (+22) |
| 60 s | 20 s | - | 168 | Animated Bronze Buddha, Animated Stone Buddha, Animated Wood Buddha, Barbarian, Black-faced Barbarian, Caveman Champion, Caveman Hero, Caveman Warrior (+22) |
| 60-180 s | 20 s | - | 2 | King Sea Serpent, Minotaur |
| 90 s | 20 s | - | 37 | Black Fox Spirit, Fox Devil, Fox Spirit, Guardian Elf Tiger, Mausoleum Dragon Guard, Mausoleum Phoenix Guard, Mausoleum Tiger Guard, Polearm Golum (+2) |
| 300 s | 20 s | - | 19 | Anubis, Gobbling Frog, Mutant Frog, Queen Bee, Stinky Mummy, Tomb Raider Leader, Wolf Lord |
| 600 s | 20 s | - | 12 | Black Spider, Cannibal Hero, Dragon Lizard, Frenzied Bear, Giant Lizard, Giant Lord, Great Sea Serpent, Pirate King (+3) |
| 1200 s | 20 s | - | 22 | Animated Buddha Guard, Animated Golden Buddha, Barbarian Champion, Caveman Chieftain, Caveman Sorcerer, Demon Samurai, Golum Knight, Guardian Beast (+10) |
| 1800-3600 s | 20 s | - | 54 | Tamable Black Bear, Tamable Brown Bear, Tamable Darkwing Bat, Tamable Fox Bat, Tamable Giant Tarantula, Tamable Grained Tiger, Tamable Gray Wolf, Tamable Grizzly (+10) |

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
| 1001999 | Oslo Suburb | suburb | 14 | - | - | - | - | - | - | - | - |
| 1003999 | Hamburg Suburb | suburb | 14 | - | - | - | - | - | - | - | - |
| 1004999 | Reykjavik Suburb | suburb | 54 | - | - | - | - | - | - | - | - |
| 1007999 | London Suburb | suburb | 14 | - | - | - | - | - | - | - | - |
| 1011999 | Lisbon Suburb | suburb | 36 | - | - | - | - | - | - | - | 1 |
| 1012999 | Seville Suburb | suburb | 13 | - | - | - | - | - | - | - | - |
| 1016999 | Barcelona Suburb | suburb | 13 | - | - | - | - | - | - | - | - |
| 1018999 | Genoa Suburb | suburb | 13 | - | - | - | - | - | - | - | - |
| 1022999 | Venice Suburb | suburb | 14 | - | - | - | - | - | - | - | - |
| 1024002 | Athens Port | dock | 13 | - | - | - | - | - | - | - | - |
| 1024999 | Athens Suburb | suburb | 22 | - | - | - | - | - | - | - | - |
| 1026002 | Istanbul Port | dock | 18 | - | - | - | - | - | - | - | 2 |
| 1026999 | Istanbul Suburb | suburb | 33 | - | - | - | - | - | - | - | - |
| 1030002 | Beirut Port | dock | 18 | - | - | - | - | - | - | - | - |
| 1030999 | Beirut Suburb | suburb | 36 | - | - | - | - | - | - | - | - |
| 1032002 | Alexander Port | dock | 18 | - | - | - | - | - | - | - | - |
| 1032021 | Pyramid Passage | instance | 13 | - | - | - | - | - | - | - | - |
| 1032022 | Pyramid Top Level | instance | 13 | - | - | - | - | - | - | - | - |
| 1032999 | Alexander Suburb | suburb | 49 | - | - | - | - | - | - | - | - |
| 1033999 | Tripoli Suburb | suburb | 16 | - | - | - | - | - | - | - | - |
| 1034999 | Algiers Suburb | suburb | 16 | - | - | - | - | - | - | - | - |
| 1035999 | Stockholm Suburb | suburb | 14 | - | - | - | - | - | - | - | - |
| 1036999 | Madeira Suburb | suburb | 13 | - | - | - | - | - | - | - | - |
| 1037999 | Las Palmas Suburb | suburb | 13 | - | - | - | - | - | - | - | - |
| 1038020 | Goree Island Dungeon | instance | 16 | - | - | - | - | - | - | - | - |
| 1040999 | Congo Jungle | suburb | 13 | - | - | - | - | - | - | - | - |
| 1041999 | Cape Town Suburb | suburb | 13 | - | - | - | - | - | - | - | - |
| 1047999 | Basra Suburb | suburb | 13 | - | - | - | - | - | - | - | - |
| 1048020 | Inside Taj Mahal | instance | 13 | - | - | - | - | - | - | - | - |
| 1048999 | Bombay Suburb | suburb | 12 | - | - | - | - | - | - | - | - |
| 1051999 | Semarang Suburb | suburb | 41 | - | - | - | - | - | - | - | - |
| 1056020 | Shogun's Residence | instance | 14 | - | - | - | - | - | - | - | - |
| 1058020 | Imperial Mausoleum Level 1 | instance | 13 | - | - | - | - | - | - | - | - |
| 1058021 | Imperial Mausoleum Level 2 | instance | 16 | - | - | - | - | - | - | - | - |
| 1058999 | Beijing Suburb | suburb | 16 | - | - | - | - | - | - | - | - |
| 1059999 | Jejudo Suburb | suburb | 3 | - | - | - | - | - | - | - | - |
| 1501001 | Sardinia | island | 15 | - | - | - | - | - | - | - | - |
| 1502001 | Thassos Island | island | 13 | - | - | - | - | - | - | - | - |
| 1503001 | Madagascar | island | 16 | - | - | - | - | - | - | - | - |
| 1503018 | Madagascar Cave | instance | 14 | - | - | - | - | - | - | - | - |
| 1505005 | First Floor of Crete Maze | instance | 13 | - | - | - | - | - | - | - | 1 |
| 1505006 | Second Floor of Crete Maze | instance | 19 | - | - | - | - | - | - | - | - |
| 1505007 | Third Floor of Crete Maze | instance | 14 | - | - | - | - | - | - | - | - |
| 1505999 | Crete Inland | suburb | 13 | - | - | - | - | - | - | - | - |
| 1506001 | Cyprus Island | island | 16 | - | - | - | - | - | - | - | - |
| 1507001 | Lemnos Isle | island | 16 | - | - | - | - | - | - | - | - |
| 1508001 | Sicily Island Inland | suburb | 16 | - | - | - | - | - | - | - | - |
| 1508008 | Sicily Caves | instance | 17 | - | - | - | - | - | - | - | - |
| 1508011 | Mallorca Inland | suburb | 29 | - | - | - | - | - | - | - | - |
| 1508018 | Mallorca Caves | instance | 30 | - | - | - | - | - | - | - | - |
| 1509001 | Faial Inland | suburb | 36 | - | - | - | - | - | - | - | - |
| 1509011 | Santa Maria Island | island | 27 | - | - | - | - | - | - | - | - |
| 1510001 | Taiwan Island | island | 13 | - | - | - | - | - | - | - | - |
| total | 53 scenes | | 990 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 4 |

| Scene | Name | Kind | Monsters | Packs | Levels | Walk grid | Repairs |
|---|---|---|---|---|---|---|---|
| 1001999 | Oslo Suburb | suburb | Dasher the Christmas Elk, Viking Axeman x4, Viking Gunner x4, Viking Lord, Viking Swordsman x4 | 5 | 30-62 | walk patch | 1 off blocked ground |
| 1003999 | Hamburg Suburb | suburb | Prancer the Christmas Elk, Viking Axeman x4, Viking Gunner x4, Viking Lord, Viking Swordsman x4 | 5 | 35-62 | walk patch | 2 off blocked ground, 1 spread |
| 1004999 | Reykjavik Suburb | suburb | Killer Bee x4, Poison Stinger x4, Queen Bee, Tamable Brown Bear x3, Wild Boar x4, Pirate King, Pirate Saberer x4, Pirate Sharp Shooter x4, Pirate Swordsman x4, Skeletal Archer x4, Skeletal Axeman x4, Skeletal Swordsman x4, Viking Axeman x4, Viking Gunner x4, Viking Lord, Viking Swordsman x4 | 16 | 20-62 | walk patch | 14 off blocked ground, 5 spread |
| 1007999 | London Suburb | suburb | Vixen the Christmas Elk, Viking Axeman x4, Viking Gunner x4, Viking Lord, Viking Swordsman x4 | 5 | 35-62 | walk patch | 3 off blocked ground, 1 spread |
| 1011999 | Lisbon Suburb | suburb | Bull Frog x4, Poisonous Frog x4, Toad x4, Tomb Raider Axeman x4, Tomb Raider Musketeer x4, Tomb Raider Swordsman x4, Black Bear x4, Brown Bear x4, Grizzly Bear x4 | 9 | 23-32 | walk patch | 8 off blocked ground, 4 spread |
| 1012999 | Seville Suburb | suburb | Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 4 | 15 | walk patch | - |
| 1016999 | Barcelona Suburb | suburb | Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 4 | 15 | walk patch | 1 off blocked ground |
| 1018999 | Genoa Suburb | suburb | Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 4 | 15 | walk patch | 3 off blocked ground, 1 spread |
| 1022999 | Venice Suburb | suburb | Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord, Comet the Christmas Elk | 5 | 15-40 | walk patch | - |
| 1024002 | Athens Port | dock | Crab x10, Turtle x3 | 3 | 0 | walk patch | - |
| 1024999 | Athens Suburb | suburb | Pheasant x4, Red Fox x4, Tamable Red Fox x3, Bellwether x3, Depressed Poet, Goat x3, Reindeer x3, Cupid the Christmas Elk | 19 | 1-40 | walk patch | 1 off blocked ground, 1 spread |
| 1026002 | Istanbul Port | dock | Crab x10, Turtle x8 | 3 | 0 | walk patch | 8 off blocked ground, 4 out of town, 2 set onto the ground, 2 spread |
| 1026999 | Istanbul Suburb | suburb | Hare x4, Hedgehog x4, Scarecrow x3, Pheasant x4, Red Fox x4, Bellwether x4, Goat x4, Mad Blacksmith x2, Reindeer x4 | 10 | 0-10 | walk patch | 1 off blocked ground |
| 1030002 | Beirut Port | dock | Crab x10, Turtle x8 | 4 | 0 | walk patch | 2 off blocked ground, 10 out of town, 1 spread |
| 1030999 | Beirut Suburb | suburb | Hare x4, Hedgehog x4, Scarecrow x3, Tamable Hare x3, Pheasant x4, Red Fox x4, Bellwether x4, Goat x4, Greedy Merchant x2, Reindeer x4 | 11 | 0-10 | walk patch | 3 off blocked ground |
| 1032002 | Alexander Port | dock | Crab x10, Turtle x8 | 3 | 0 | walk patch | 2 off blocked ground, 5 out of town, 5 spread |
| 1032021 | Pyramid Passage | instance | Bewitched Mummy x4, Dry Mummy x4, Giant Arm Mummy x4, Stinky Mummy | 4 | 29 | walk patch | - |
| 1032022 | Pyramid Top Level | instance | Anubis, Bewitched Mummy x4, Dry Mummy x4, Giant Arm Mummy x4 | 4 | 29 | walk patch | 2 off blocked ground, 1 spread |
| 1032999 | Alexander Suburb | suburb | Hare x4, Hedgehog x4, Pheasant x4, Red Fox x4, Tamable Pheasant x3, Scarecrow x3, Bellwether x4, Evil Alchemist x2, Goat x4, Reindeer x4, Tomb Raider Axeman x4, Tomb Raider Leader, Tomb Raider Musketeer x4, Tomb Raider Swordsman x4 | 15 | 0-26 | walk patch | 1 off blocked ground |
| 1033999 | Tripoli Suburb | suburb | Scarecrow x3, Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 5 | 13-15 | walk patch | - |
| 1034999 | Algiers Suburb | suburb | Scarecrow x3, Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 5 | 13-15 | walk patch | 2 off blocked ground |
| 1035999 | Stockholm Suburb | suburb | Dancer the Christmas Elk, Viking Axeman x4, Viking Gunner x4, Viking Lord, Viking Swordsman x4 | 5 | 30-62 | walk patch | - |
| 1036999 | Madeira Suburb | suburb | Killer Bee x4, Poison Stinger x4, Queen Bee, Wild Boar x4 | 4 | 20 | walk patch | 2 off blocked ground |
| 1037999 | Las Palmas Suburb | suburb | Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 4 | 15 | walk patch | 2 off blocked ground |
| 1038020 | Goree Island Dungeon | instance | Tamable Black Bear x3, Jailer x4, Portuguese Slave-monger x4, Spanish Slave-monger x4, Wardenry | 5 | 40-65 | walk patch | 5 off blocked ground, 1 spread |
| 1040999 | Congo Jungle | suburb | Gorilla x4, King Kong, Rhinoceros x4, Zebra x4 | 4 | 68 | walk patch | 1 off blocked ground |
| 1041999 | Cape Town Suburb | suburb | Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 4 | 15 | walk patch | 3 off blocked ground |
| 1047999 | Basra Suburb | suburb | Dart Goblin x4, Goblin Spearman x4, Jungle Goblin x4, Poison Dart Goblin | 4 | 71 | walk patch | 3 off blocked ground |
| 1048020 | Inside Taj Mahal | instance | Phantom x4, Phantom Lord, Siren x4, Siren Queen x4 | 4 | 80 | walk patch | 5 off blocked ground, 3 spread |
| 1048999 | Bombay Suburb | suburb | Tomb Raider Axeman x4, Tomb Raider Musketeer x4, Tomb Raider Swordsman x4 | 3 | 26 | walk patch | 1 off blocked ground |
| 1051999 | Semarang Suburb | suburb | Cave Lizard x4, Lizard x4, Poisonous Lizard x4, Tamable Fox Bat x3, Dry Skeleton x4, Poisonous Scorpion x4, Single Arm Skeleton x4, Animated Bronze Buddha x4, Animated Buddha Guard, Animated Golden Buddha, Animated Stone Buddha x4, Animated Wood Buddha x4 | 12 | 41-83 | walk patch | 12 off blocked ground, 2 spread |
| 1056020 | Shogun's Residence | instance | Demon Samurai, Forest Samurai x4, Mountain Samurai x4, Shogun, Wind Samurai x4 | 5 | 89 | walk patch | 2 off blocked ground, 2 spread |
| 1058020 | Imperial Mausoleum Level 1 | instance | Mausoleum Dragon Guard x4, Mausoleum Guard Captain, Mausoleum Phoenix Guard x4, Mausoleum Tiger Guard x4 | 4 | 95 | walk patch | 2 off blocked ground, 2 spread |
| 1058021 | Imperial Mausoleum Level 2 | instance | Golum Knight, Guardian Elf Tiger, Guardian Firewolf, Polearm Golum x4, Scimitar Golum x4, Swordsman Golum x4, Guardian Beast | 7 | 98-100 | walk patch | 7 off blocked ground, 4 spread |
| 1058999 | Beijing Suburb | suburb | Tamable Skewbald Tiger x3, Black Fox Spirit x4, Fox Devil x4, Fox Spirit x4, Original Fox Devil | 5 | 74-92 | walk patch | 1 off blocked ground |
| 1059999 | Jejudo Suburb | suburb | Tamable White Tiger x3 | 1 | 74 | walk patch | 3 off blocked ground |
| 1501001 | Sardinia | island | Tamable Jackal x3, Bull Frog x4, Poisonous Frog x4, Toad x4 | 4 | 15-23 | walk patch | 4 off blocked ground, 2 spread |
| 1502001 | Thassos Island | island | Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 4 | 15 | walk patch | 1 off blocked ground, 1 spread |
| 1503001 | Madagascar | island | Spotted Tiger x4, Striped Tiger x4, Tamable Grained Tiger x3, White Tiger x4, White-eyed Tiger | 5 | 74 | walk patch | 4 off blocked ground |
| 1503018 | Madagascar Cave | instance | Caveman Champion x4, Caveman Chieftain, Caveman Hero x4, Caveman Sorcerer, Caveman Warrior x4 | 5 | 77 | walk patch | 4 off blocked ground, 2 spread |
| 1505005 | First Floor of Crete Maze | instance | Dry Skeleton x4, Poisonous Scorpion x4, Single Arm Skeleton x4, Skeleton Swordsman | 4 | 47 | walk patch | 3 off blocked ground, 1 spread |
| 1505006 | Second Floor of Crete Maze | instance | Black Spider, Dead Skin Spider x4, Giant Tarantula x4, Poisonous Tarantula x4, Tamable Giant Tarantula x3, Tamable Hard-shelled Tarantula x3 | 6 | 50 | walk patch | 5 off blocked ground |
| 1505007 | Third Floor of Crete Maze | instance | Minotaur, Skeletal Archer x4, Skeletal Axeman x4, Skeletal Knight, Skeletal Swordsman x4 | 5 | 53 | walk patch | 4 off blocked ground, 1 spread |
| 1505999 | Crete Inland | suburb | Pirate King, Pirate Saberer x4, Pirate Sharp Shooter x4, Pirate Swordsman x4 | 4 | 44 | walk patch | 1 off blocked ground |
| 1506001 | Cyprus Island | island | Coyote x4, Jackal x4, Tamable Gray Wolf x3, Wild Wolf x4, Wolf Lord | 5 | 15 | walk patch | 7 off blocked ground, 3 spread |
| 1507001 | Lemnos Isle | island | Coyote x4, Jackal x4, Tamable Wild Wolf x3, Wild Wolf x4, Wolf Lord | 5 | 15 | walk patch | 1 off blocked ground |
| 1508001 | Sicily Island Inland | suburb | Killer Bee x4, Poison Stinger x4, Queen Bee, Tamable Wild Boar x3, Wild Boar x4 | 5 | 20 | walk patch | 5 off blocked ground |
| 1508008 | Sicily Caves | instance | Tamable Killer Bee x3, Bull Frog x4, Gobbling Frog, Mutant Frog, Poisonous Frog x4, Toad x4 | 6 | 20-23 | walk patch | 4 off blocked ground, 2 spread |
| 1508011 | Mallorca Inland | suburb | Black Bear x4, Brown Bear x4, Frenzied Bear, Grizzly Bear x4, Tamable Grizzly x3, Cannibal Champion x4, Cannibal Hero, Cannibal Javeliner x4, Cannibal Warrior x4 | 9 | 32-35 | walk patch | 3 off blocked ground |
| 1508018 | Mallorca Caves | instance | Black Bat x4, Fox Bat x4, Ghost Bat x4, Tamable Darkwing Bat x3, Vampire Bat, Cave Lizard x4, Dragon Lizard, Giant Lizard, Lizard x4, Poisonous Lizard x4 | 10 | 38-41 | walk patch | 4 off blocked ground, 1 spread |
| 1509001 | Faial Inland | suburb | Cave Lizard x4, Lizard x4, Poisonous Lizard x4, Dry Skeleton x4, Poisonous Scorpion x4, Single Arm Skeleton x4, Dead Skin Spider x4, Giant Tarantula x4, Poisonous Tarantula x4 | 9 | 41-50 | walk patch | 1 off blocked ground |
| 1509011 | Santa Maria Island | island | Giant x4, Giant Lord, Green Stone Golem x4, Yellow Stone Golem x4, Armoured Sea Serpent x4, Great Sea Serpent, Herculean Sea Serpent x4, King Sea Serpent, Swift Sea Serpent x4 | 9 | 56-59 | walk patch | 13 off blocked ground, 1 spread |
| 1510001 | Taiwan Island | island | Barbarian x4, Barbarian Champion, Black-faced Barbarian x4, Helmeted Barbarian x4 | 4 | 86 | walk patch | 7 off blocked ground, 2 spread |

## Repairs applied at load

Grouped by scene, monster and repair; positions are the group's average (x, z).

| Scene | Monster | Repair | Count | From | To | Moved (m) |
|---|---|---|---|---|---|---|
| 1001999 Oslo Suburb | Viking Lord | off blocked ground | 1 | (-100.0, -281.2) | (-100.0, -280.7) | 0.5 |
| 1003999 Hamburg Suburb | Viking Swordsman | off blocked ground | 2 | (-84.4, 109.6) | (-84.0, 109.8) | 0.5 |
| 1004999 Reykjavik Suburb | Killer Bee | off blocked ground | 3 | (-129.4, -340.5) | (-129.2, -340.4) | 0.5 |
| 1004999 Reykjavik Suburb | Pirate Sharp Shooter | off blocked ground | 1 | (-157.4, -386.8) | (-157.7, -387.1) | 0.5 |
| 1004999 Reykjavik Suburb | Poison Stinger | off blocked ground | 3 | (-146.4, -356.2) | (-146.3, -355.7) | 0.8 |
| 1004999 Reykjavik Suburb | Skeletal Archer | off blocked ground | 2 | (-199.2, -390.9) | (-198.0, -390.7) | 1.3 |
| 1004999 Reykjavik Suburb | Skeletal Swordsman | off blocked ground | 1 | (-126.8, -392.1) | (-127.3, -392.9) | 1.0 |
| 1004999 Reykjavik Suburb | Viking Swordsman | off blocked ground | 2 | (-228.5, -393.3) | (-228.7, -394.0) | 0.7 |
| 1004999 Reykjavik Suburb | Wild Boar | off blocked ground | 2 | (-122.3, -317.8) | (-122.7, -318.4) | 0.7 |
| 1007999 London Suburb | Viking Gunner | off blocked ground | 1 | (-83.4, -67.2) | (-82.4, -67.2) | 1.0 |
| 1007999 London Suburb | Viking Swordsman | off blocked ground | 2 | (-32.4, -7.3) | (-32.0, -6.6) | 1.0 |
| 1011999 Lisbon Suburb | Black Bear | off blocked ground | 3 | (-219.0, 203.0) | (-218.1, 203.2) | 1.0 |
| 1011999 Lisbon Suburb | Grizzly Bear | off blocked ground | 1 | (-156.9, 143.5) | (-157.2, 143.9) | 0.5 |
| 1011999 Lisbon Suburb | Toad | off blocked ground | 2 | (-22.4, 99.2) | (-22.3, 99.4) | 0.5 |
| 1011999 Lisbon Suburb | Tomb Raider Musketeer | off blocked ground | 1 | (-138.5, 127.0) | (-139.4, 126.5) | 1.0 |
| 1011999 Lisbon Suburb | Tomb Raider Swordsman | off blocked ground | 1 | (-96.6, 117.3) | (-96.6, 116.8) | 0.5 |
| 1016999 Barcelona Suburb | Wild Wolf | off blocked ground | 1 | (-313.7, 69.2) | (-313.2, 69.2) | 0.5 |
| 1018999 Genoa Suburb | Coyote | off blocked ground | 1 | (-161.5, -14.2) | (-161.1, -13.9) | 0.5 |
| 1018999 Genoa Suburb | Jackal | off blocked ground | 2 | (-151.8, -63.0) | (-149.9, -63.0) | 2.0 |
| 1024999 Athens Suburb | Tamable Red Fox | off blocked ground | 1 | (226.7, -67.8) | (227.1, -67.5) | 0.5 |
| 1026002 Istanbul Port | Crab | off blocked ground | 4 | (-54.7, 25.4) | (-54.5, 25.4) | 0.8 |
| 1026002 Istanbul Port | Turtle | off blocked ground | 4 | (-68.2, 21.9) | (-67.7, 22.2) | 1.0 |
| 1026002 Istanbul Port | Turtle | out of town | 4 | (-42.4, 6.0) | (-42.4, 21.1) | 15.1 |
| 1026002 Istanbul Port | Turtle | set onto the ground | 2 | (-41.1, 19.8) | (-41.1, 19.8) | 0.0 |
| 1026999 Istanbul Suburb | Hedgehog | off blocked ground | 1 | (18.0, -172.1) | (18.9, -171.6) | 1.0 |
| 1030002 Beirut Port | Crab | off blocked ground | 1 | (31.2, -354.6) | (30.8, -354.3) | 0.5 |
| 1030002 Beirut Port | Crab | out of town | 10 | (38.5, -332.6) | (35.6, -327.1) | 11.0 |
| 1030002 Beirut Port | Turtle | off blocked ground | 1 | (16.2, -290.6) | (16.7, -290.6) | 0.5 |
| 1030999 Beirut Suburb | Hare | off blocked ground | 1 | (-118.5, -196.4) | (-118.0, -195.6) | 1.0 |
| 1030999 Beirut Suburb | Tamable Hare | off blocked ground | 2 | (-120.6, -196.0) | (-119.3, -194.1) | 2.8 |
| 1032002 Alexander Port | Crab | out of town | 5 | (134.4, 35.2) | (138.8, 17.6) | 18.1 |
| 1032002 Alexander Port | Turtle | off blocked ground | 2 | (144.1, -11.9) | (144.1, -11.1) | 0.7 |
| 1032022 Pyramid Top Level | Anubis | off blocked ground | 1 | (-6.0, -96.2) | (-4.5, -96.2) | 1.5 |
| 1032022 Pyramid Top Level | Dry Mummy | off blocked ground | 1 | (-104.9, 7.3) | (-103.9, 7.3) | 1.0 |
| 1032999 Alexander Suburb | Tamable Pheasant | off blocked ground | 1 | (22.5, -178.8) | (24.0, -178.8) | 1.5 |
| 1034999 Algiers Suburb | Scarecrow | off blocked ground | 2 | (-343.2, 607.1) | (-343.5, 607.8) | 0.8 |
| 1036999 Madeira Suburb | Poison Stinger | off blocked ground | 1 | (-313.3, -86.3) | (-313.8, -85.5) | 1.0 |
| 1036999 Madeira Suburb | Queen Bee | off blocked ground | 1 | (-332.9, -99.6) | (-331.9, -99.6) | 1.0 |
| 1037999 Las Palmas Suburb | Coyote | off blocked ground | 1 | (60.9, -37.7) | (61.4, -37.7) | 0.5 |
| 1037999 Las Palmas Suburb | Wild Wolf | off blocked ground | 1 | (39.4, 60.3) | (39.7, 60.7) | 0.5 |
| 1038020 Goree Island Dungeon | Jailer | off blocked ground | 1 | (-82.5, -117.4) | (-82.1, -117.1) | 0.5 |
| 1038020 Goree Island Dungeon | Portuguese Slave-monger | off blocked ground | 1 | (-56.6, -107.1) | (-57.0, -107.4) | 0.5 |
| 1038020 Goree Island Dungeon | Spanish Slave-monger | off blocked ground | 1 | (-92.6, -18.7) | (-93.1, -17.8) | 1.0 |
| 1038020 Goree Island Dungeon | Tamable Black Bear | off blocked ground | 2 | (-94.3, -20.0) | (-93.4, -19.3) | 1.3 |
| 1040999 Congo Jungle | King Kong | off blocked ground | 1 | (-267.6, -56.0) | (-267.4, -57.5) | 1.5 |
| 1041999 Cape Town Suburb | Coyote | off blocked ground | 1 | (-149.5, 4.1) | (-148.7, 3.6) | 1.0 |
| 1041999 Cape Town Suburb | Wild Wolf | off blocked ground | 2 | (-163.4, -87.5) | (-162.9, -87.3) | 0.8 |
| 1047999 Basra Suburb | Dart Goblin | off blocked ground | 2 | (-477.8, -128.9) | (-478.7, -128.7) | 1.0 |
| 1047999 Basra Suburb | Jungle Goblin | off blocked ground | 1 | (-461.5, -43.2) | (-461.9, -42.8) | 0.5 |
| 1048020 Inside Taj Mahal | Phantom | off blocked ground | 3 | (-162.6, -196.7) | (-163.4, -196.4) | 1.0 |
| 1048020 Inside Taj Mahal | Phantom Lord | off blocked ground | 1 | (-197.0, -221.2) | (-197.8, -222.5) | 1.5 |
| 1048020 Inside Taj Mahal | Siren Queen | off blocked ground | 1 | (-135.1, -129.8) | (-136.1, -129.8) | 1.0 |
| 1048999 Bombay Suburb | Tomb Raider Musketeer | off blocked ground | 1 | (-384.5, -161.7) | (-385.0, -161.7) | 0.5 |
| 1051999 Semarang Suburb | Animated Stone Buddha | off blocked ground | 2 | (133.6, -21.8) | (133.6, -21.0) | 0.7 |
| 1051999 Semarang Suburb | Lizard | off blocked ground | 3 | (-40.8, -465.5) | (-40.0, -465.3) | 0.8 |
| 1051999 Semarang Suburb | Poisonous Lizard | off blocked ground | 1 | (21.0, -321.1) | (21.5, -321.1) | 0.5 |
| 1051999 Semarang Suburb | Poisonous Scorpion | off blocked ground | 3 | (75.0, -346.3) | (74.9, -346.4) | 0.5 |
| 1051999 Semarang Suburb | Tamable Fox Bat | off blocked ground | 3 | (-40.3, -467.2) | (-38.6, -465.9) | 2.3 |
| 1056020 Shogun's Residence | Demon Samurai | off blocked ground | 1 | (20.6, -23.8) | (20.6, -24.3) | 0.5 |
| 1056020 Shogun's Residence | Shogun | off blocked ground | 1 | (28.2, -46.2) | (28.2, -45.2) | 1.0 |
| 1058020 Imperial Mausoleum Level 1 | Mausoleum Phoenix Guard | off blocked ground | 2 | (-158.6, 68.1) | (-158.0, 68.5) | 0.7 |
| 1058021 Imperial Mausoleum Level 2 | Golum Knight | off blocked ground | 1 | (-120.5, -42.9) | (-120.0, -42.0) | 1.0 |
| 1058021 Imperial Mausoleum Level 2 | Polearm Golum | off blocked ground | 3 | (-128.0, -15.0) | (-127.8, -15.2) | 0.7 |
| 1058021 Imperial Mausoleum Level 2 | Scimitar Golum | off blocked ground | 1 | (-103.2, -1.2) | (-103.5, -3.2) | 2.0 |
| 1058021 Imperial Mausoleum Level 2 | Swordsman Golum | off blocked ground | 2 | (-155.6, -13.3) | (-154.6, -14.7) | 2.0 |
| 1058999 Beijing Suburb | Tamable Skewbald Tiger | off blocked ground | 1 | (-316.8, -227.6) | (-315.3, -227.6) | 1.5 |
| 1059999 Jejudo Suburb | Tamable White Tiger | off blocked ground | 3 | (-151.2, 379.3) | (-101.4, 372.0) | 50.3 |
| 1501001 Sardinia | Poisonous Frog | off blocked ground | 3 | (-267.2, -60.0) | (-266.5, -60.8) | 1.7 |
| 1501001 Sardinia | Toad | off blocked ground | 1 | (-150.9, -196.1) | (-151.4, -195.3) | 1.0 |
| 1502001 Thassos Island | Coyote | off blocked ground | 1 | (-1094.1, -1731.1) | (-1095.1, -1731.1) | 1.0 |
| 1503001 Madagascar | Spotted Tiger | off blocked ground | 1 | (-84.2, -303.5) | (-83.9, -305.0) | 1.5 |
| 1503001 Madagascar | Striped Tiger | off blocked ground | 1 | (-6.9, -357.0) | (-7.4, -357.0) | 0.5 |
| 1503001 Madagascar | Tamable Grained Tiger | off blocked ground | 1 | (-78.9, -304.9) | (-77.4, -304.9) | 1.5 |
| 1503001 Madagascar | White Tiger | off blocked ground | 1 | (-0.7, -295.1) | (1.3, -295.1) | 2.0 |
| 1503018 Madagascar Cave | Caveman Hero | off blocked ground | 4 | (-139.9, 23.6) | (-139.0, 23.9) | 1.0 |
| 1505005 First Floor of Crete Maze | Dry Skeleton | off blocked ground | 2 | (-114.5, -103.4) | (-114.6, -103.7) | 0.7 |
| 1505005 First Floor of Crete Maze | Poisonous Scorpion | off blocked ground | 1 | (-47.4, -89.4) | (-47.7, -90.9) | 1.5 |
| 1505006 Second Floor of Crete Maze | Dead Skin Spider | off blocked ground | 1 | (-169.5, -233.6) | (-169.5, -232.6) | 1.0 |
| 1505006 Second Floor of Crete Maze | Giant Tarantula | off blocked ground | 1 | (-160.9, -73.4) | (-159.9, -73.4) | 1.0 |
| 1505006 Second Floor of Crete Maze | Tamable Giant Tarantula | off blocked ground | 3 | (-159.1, -76.6) | (-158.1, -76.6) | 1.0 |
| 1505007 Third Floor of Crete Maze | Skeletal Archer | off blocked ground | 1 | (-116.2, -77.6) | (-116.5, -77.2) | 0.5 |
| 1505007 Third Floor of Crete Maze | Skeletal Swordsman | off blocked ground | 3 | (-187.3, -14.3) | (-187.8, -14.2) | 1.2 |
| 1505999 Crete Inland | Pirate Sharp Shooter | off blocked ground | 1 | (-70.0, -111.5) | (-69.5, -110.7) | 1.0 |
| 1506001 Cyprus Island | Coyote | off blocked ground | 2 | (-352.2, -57.6) | (-352.4, -57.1) | 0.5 |
| 1506001 Cyprus Island | Tamable Gray Wolf | off blocked ground | 2 | (-363.1, -83.3) | (-362.2, -83.5) | 1.0 |
| 1506001 Cyprus Island | Wild Wolf | off blocked ground | 3 | (-376.7, -48.0) | (-376.4, -49.5) | 1.5 |
| 1507001 Lemnos Isle | Tamable Wild Wolf | off blocked ground | 1 | (-82.0, -192.5) | (-80.5, -192.5) | 1.5 |
| 1508001 Sicily Island Inland | Tamable Wild Boar | off blocked ground | 1 | (-264.4, 1043.8) | (-263.0, 1044.3) | 1.5 |
| 1508001 Sicily Island Inland | Wild Boar | off blocked ground | 4 | (-265.1, 1043.2) | (-265.2, 1043.6) | 0.6 |
| 1508008 Sicily Caves | Poisonous Frog | off blocked ground | 1 | (0.9, -318.2) | (2.3, -317.7) | 1.5 |
| 1508008 Sicily Caves | Tamable Killer Bee | off blocked ground | 1 | (-76.6, -204.1) | (-75.1, -204.1) | 1.5 |
| 1508008 Sicily Caves | Toad | off blocked ground | 2 | (-106.6, -245.4) | (-106.6, -244.9) | 0.5 |
| 1508011 Mallorca Inland | Grizzly Bear | off blocked ground | 1 | (-141.1, -1.3) | (-142.3, -2.2) | 1.5 |
| 1508011 Mallorca Inland | Tamable Grizzly | off blocked ground | 2 | (-141.9, -3.0) | (-141.8, -2.5) | 1.5 |
| 1508018 Mallorca Caves | Dragon Lizard | off blocked ground | 1 | (-365.5, -46.4) | (-365.1, -46.0) | 0.5 |
| 1508018 Mallorca Caves | Giant Lizard | off blocked ground | 1 | (-369.9, -87.8) | (-369.4, -87.8) | 0.5 |
| 1508018 Mallorca Caves | Lizard | off blocked ground | 1 | (-355.6, 103.8) | (-355.2, 104.2) | 0.5 |
| 1508018 Mallorca Caves | Tamable Darkwing Bat | off blocked ground | 1 | (-315.1, 7.8) | (-313.6, 7.8) | 1.5 |
| 1509001 Faial Inland | Cave Lizard | off blocked ground | 1 | (-69.2, -18.7) | (-69.5, -19.1) | 0.5 |
| 1509011 Santa Maria Island | Armoured Sea Serpent | off blocked ground | 4 | (-1046.1, -63.0) | (-1045.9, -63.4) | 1.5 |
| 1509011 Santa Maria Island | Giant | off blocked ground | 1 | (-914.0, -73.7) | (-915.9, -72.9) | 2.0 |
| 1509011 Santa Maria Island | Giant Lord | off blocked ground | 1 | (-1054.5, -91.3) | (-1054.7, -92.8) | 1.5 |
| 1509011 Santa Maria Island | Great Sea Serpent | off blocked ground | 1 | (-1074.4, -116.6) | (-1072.9, -118.0) | 2.0 |
| 1509011 Santa Maria Island | Herculean Sea Serpent | off blocked ground | 2 | (-985.2, -59.2) | (-984.1, -59.1) | 1.2 |
| 1509011 Santa Maria Island | Swift Sea Serpent | off blocked ground | 4 | (-1027.7, -106.2) | (-1027.5, -105.3) | 1.2 |
| 1510001 Taiwan Island | Barbarian | off blocked ground | 3 | (-143.3, 39.4) | (-143.2, 38.1) | 1.5 |
| 1510001 Taiwan Island | Black-faced Barbarian | off blocked ground | 1 | (-151.0, 73.4) | (-151.0, 73.9) | 0.5 |
| 1510001 Taiwan Island | Helmeted Barbarian | off blocked ground | 3 | (-97.0, -32.3) | (-97.4, -33.1) | 1.0 |

Also: 52 monsters generated onto one spot fanned out (1.6 m x sqrt(k) on a golden-angle spiral), 0 placed in empty instances ().
