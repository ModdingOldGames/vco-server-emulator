# Monster spawns: beta 1.21 client (generated)

Generated from the server's loaded content (generated + hand-made monsters after the load-time repairs of
`ContentFixes`) by `SpawnPlacementTests`: run the Integration tests with `OPENVCO_WRITE_SPAWNS=1` and the client in
`VCO_CLIENT_PATH` (0.70 -> docs/spawns.md, beta 1.21 -> docs/spawns-121.md). Do not edit by hand.

No client file stores spawn coordinates (only which creatures live in a scene), so every position is the ContentGen
placement heuristic (Generator.Placement.cs: packs in level bands away from the arrival gate, bosses at the far end)
plus the repairs below [low], except the instance bosses the 0.70 research places (section "Documented spots").

Rules checked at load (and asserted by `SpawnPlacementTests`):
* every land monster stands on its scene's walk grid (the walk patch: rocks, cliffs, walls, buildings and water are off it),
  with room for its size (1 m, 2 m over 3 m tall, 3 m over 6 m), else it moves to the nearest such spot (*off blocked ground*);
* no pack stands within 20 m of an NPC or a map npc / person / building mark, or within 12 m of a door, exit
  or arrival point: such a pack moves as a whole to the nearest open wild ground (*out of town*);
* town scenes (cities, interiors) keep no monsters (*out of a town scene*: moved to the port's wild x999 scene);
* monsters generated onto one spot are fanned out (*spread*); empty instances are populated (*placed*).

**52 land scenes, 937 monsters, 295 packs.** Repairs: 133 off blocked ground, 19 out of town, 51 spread.

## Respawn, corpses and live counts

Each spawn carries its timer (ContentGen `Generator.Respawn.cs`): the stopwatch rows of research `gaps3_respawn`
(2010-2011 videos, 2005-2008 17173 guides [high/medium]) where they apply, else the level-band estimate. The server draws
each respawn between the two ends, takes 10 % off per player in the scene beyond the first (never
below 50 %: spawn ticks speed up with the players, 17173 2007-03-14 [high], rate [estimate]), keeps the corpse
for its corpse time (rule default 20 s) and gives a damaged monster to its attacker for 20 s after his
last hit (yellow name: experience, kill and spoils). Spots with a kill limit rest until their scene has been empty for
10 minutes. Live counts: crabs 10 and sea turtles 8 a dock beach, 2 of each level-10 suburb mini-boss
(2-3 Depressed Poets), packs of 3-5 elsewhere.

| Respawn | Corpse | Kill limit | Spawns | Monsters |
|---|---|---|---|---|
| 16-23 s | 20 s | - | 40 | Crab |
| 26-38 s | 36 s | - | 8 | Depressed Poet, Evil Alchemist, Greedy Merchant, Mad Blacksmith |
| 30 s | 20 s | - | 279 | Bewitched Mummy, Bull Frog, Coyote, Dry Mummy, Giant Arm Mummy, Jackal, Killer Bee, Poison Stinger (+8) |
| 35-60 s | 20 s | - | 128 | Bellwether, Goat, Hare, Hedgehog, Pheasant, Red Fox, Reindeer, Turtle |
| 45 s | 20 s | - | 216 | Armoured Sea Serpent, Black Bat, Black Bear, Brown Bear, Cannibal Champion, Cannibal Javeliner, Cannibal Warrior, Cave Lizard (+22) |
| 60 s | 20 s | - | 168 | Animated Bronze Buddha, Animated Stone Buddha, Animated Wood Buddha, Barbarian, Black-faced Barbarian, Caveman Champion, Caveman Hero, Caveman Warrior (+22) |
| 60-180 s | 20 s | - | 2 | King Sea Serpent, Minotaur |
| 90 s | 20 s | - | 37 | Black Fox Spirit, Fox Devil, Fox Spirit, Guardian Elf Tiger, Mausoleum Dragon Guard, Mausoleum Phoenix Guard, Mausoleum Tiger Guard, Polearm Golum (+2) |
| 300 s | 20 s | - | 19 | Anubis, Gobbling Frog, Mutant Frog, Queen Bee, Stinky Mummy, Tomb Raider Leader, Wolf Lord |
| 600 s | 20 s | - | 12 | Black Spider, Cannibal Hero, Dragon Lizard, Frenzied Bear, Giant Lizard, Giant Lord, Great Sea Serpent, Pirate King (+3) |
| 1200 s | 20 s | - | 22 | Animated Buddha Guard, Animated Golden Buddha, Barbarian Champion, Caveman Chieftain, Caveman Sorcerer, Demon Samurai, Golum Knight, Guardian Beast (+10) |

| Scene | Name | Kind | Monsters | Packs | Levels | Walk grid | Repairs |
|---|---|---|---|---|---|---|---|
| 1001999 | Oslo Suburb | suburb | Dasher the Christmas Elk, Viking Axeman x4, Viking Gunner x4, Viking Lord, Viking Swordsman x4 | 5 | 30-62 | walk patch | 1 off blocked ground |
| 1003999 | Hamburg Suburb | suburb | Prancer the Christmas Elk, Viking Axeman x4, Viking Gunner x4, Viking Lord, Viking Swordsman x4 | 5 | 35-62 | walk patch | 2 off blocked ground, 1 spread |
| 1004999 | Reykjavik Suburb | suburb | Killer Bee x4, Poison Stinger x4, Queen Bee, Wild Boar x4, Pirate King, Pirate Saberer x4, Pirate Sharp Shooter x4, Pirate Swordsman x4, Skeletal Archer x4, Skeletal Axeman x4, Skeletal Swordsman x4, Viking Axeman x4, Viking Gunner x4, Viking Lord, Viking Swordsman x4 | 15 | 20-62 | walk patch | 11 off blocked ground, 5 spread |
| 1007999 | London Suburb | suburb | Vixen the Christmas Elk, Viking Axeman x4, Viking Gunner x4, Viking Lord, Viking Swordsman x4 | 5 | 35-62 | walk patch | 3 off blocked ground, 1 spread |
| 1011999 | Lisbon Suburb | suburb | Bull Frog x4, Poisonous Frog x4, Toad x4, Tomb Raider Axeman x4, Tomb Raider Musketeer x4, Tomb Raider Swordsman x4, Black Bear x4, Brown Bear x4, Grizzly Bear x4 | 9 | 23-32 | walk patch | 8 off blocked ground, 4 spread |
| 1012999 | Seville Suburb | suburb | Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 4 | 15 | walk patch | - |
| 1016999 | Barcelona Suburb | suburb | Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 4 | 15 | walk patch | 1 off blocked ground |
| 1018999 | Genoa Suburb | suburb | Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 4 | 15 | walk patch | 3 off blocked ground, 1 spread |
| 1022999 | Venice Suburb | suburb | Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord, Comet the Christmas Elk | 5 | 15-40 | walk patch | - |
| 1024002 | Athens Port | dock | Crab x10, Turtle x3 | 3 | 0 | walk patch | 2 off blocked ground |
| 1024999 | Athens Suburb | suburb | Pheasant x4, Red Fox x4, Bellwether x3, Depressed Poet x2, Goat x3, Reindeer x3, Cupid the Christmas Elk | 18 | 1-40 | walk patch | 1 off blocked ground |
| 1026002 | Istanbul Port | dock | Crab x10, Turtle x8 | 3 | 0 | walk patch | 6 off blocked ground, 4 out of town, 2 spread |
| 1026999 | Istanbul Suburb | suburb | Hare x4, Hedgehog x4, Scarecrow x3, Pheasant x4, Red Fox x4, Bellwether x4, Goat x4, Mad Blacksmith x2, Reindeer x4 | 10 | 0-10 | walk patch | 1 off blocked ground |
| 1030002 | Beirut Port | dock | Crab x10, Turtle x8 | 4 | 0 | walk patch | 1 off blocked ground, 10 out of town, 1 spread |
| 1030999 | Beirut Suburb | suburb | Hare x4, Hedgehog x4, Scarecrow x3, Pheasant x4, Red Fox x4, Bellwether x4, Goat x4, Greedy Merchant x2, Reindeer x4 | 10 | 0-10 | walk patch | 1 off blocked ground |
| 1032002 | Alexander Port | dock | Crab x10, Turtle x8 | 3 | 0 | walk patch | 4 off blocked ground, 5 out of town, 5 spread |
| 1032021 | Pyramid Passage | instance | Bewitched Mummy x4, Dry Mummy x4, Giant Arm Mummy x4, Stinky Mummy | 4 | 29 | walk patch | 1 off blocked ground |
| 1032022 | Pyramid Top Level | instance | Anubis, Bewitched Mummy x4, Dry Mummy x4, Giant Arm Mummy x4 | 4 | 29 | walk patch | 2 off blocked ground, 1 spread |
| 1032999 | Alexander Suburb | suburb | Hare x4, Hedgehog x4, Pheasant x4, Red Fox x4, Scarecrow x3, Bellwether x4, Evil Alchemist x2, Goat x4, Reindeer x4, Tomb Raider Axeman x4, Tomb Raider Leader, Tomb Raider Musketeer x4, Tomb Raider Swordsman x4 | 14 | 0-26 | walk patch | - |
| 1033999 | Tripoli Suburb | suburb | Scarecrow x3, Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 5 | 13-15 | walk patch | - |
| 1034999 | Algiers Suburb | suburb | Scarecrow x3, Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 5 | 13-15 | walk patch | 2 off blocked ground |
| 1035999 | Stockholm Suburb | suburb | Dancer the Christmas Elk, Viking Axeman x4, Viking Gunner x4, Viking Lord, Viking Swordsman x4 | 5 | 30-62 | walk patch | - |
| 1036999 | Madeira Suburb | suburb | Killer Bee x4, Poison Stinger x4, Queen Bee, Wild Boar x4 | 4 | 20 | walk patch | 2 off blocked ground |
| 1037999 | Las Palmas Suburb | suburb | Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 4 | 15 | walk patch | 2 off blocked ground |
| 1038020 | Goree Island Dungeon | instance | Jailer x4, Portuguese Slave-monger x4, Spanish Slave-monger x4, Wardenry | 4 | 65 | walk patch | 3 off blocked ground, 1 spread |
| 1040999 | Congo Jungle | suburb | Gorilla x4, King Kong, Rhinoceros x4, Zebra x4 | 4 | 68 | walk patch | 1 off blocked ground |
| 1041999 | Cape Town Suburb | suburb | Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 4 | 15 | walk patch | 3 off blocked ground |
| 1047999 | Basra Suburb | suburb | Dart Goblin x4, Goblin Spearman x4, Jungle Goblin x4, Poison Dart Goblin | 4 | 71 | walk patch | 3 off blocked ground |
| 1048020 | Inside Taj Mahal | instance | Phantom x4, Phantom Lord, Siren x4, Siren Queen x4 | 4 | 80 | walk patch | 4 off blocked ground, 3 spread |
| 1048999 | Bombay Suburb | suburb | Tomb Raider Axeman x4, Tomb Raider Musketeer x4, Tomb Raider Swordsman x4 | 3 | 26 | walk patch | - |
| 1051999 | Semarang Suburb | suburb | Cave Lizard x4, Lizard x4, Poisonous Lizard x4, Dry Skeleton x4, Poisonous Scorpion x4, Single Arm Skeleton x4, Animated Bronze Buddha x4, Animated Buddha Guard, Animated Golden Buddha, Animated Stone Buddha x4, Animated Wood Buddha x4 | 11 | 41-83 | walk patch | 5 off blocked ground, 2 spread |
| 1056020 | Shogun's Residence | instance | Demon Samurai, Forest Samurai x4, Mountain Samurai x4, Shogun, Wind Samurai x4 | 5 | 89 | walk patch | 2 off blocked ground, 2 spread |
| 1058020 | Imperial Mausoleum Level 1 | instance | Mausoleum Dragon Guard x4, Mausoleum Guard Captain, Mausoleum Phoenix Guard x4, Mausoleum Tiger Guard x4 | 4 | 95 | walk patch | 2 off blocked ground, 2 spread |
| 1058021 | Imperial Mausoleum Level 2 | instance | Golum Knight, Guardian Elf Tiger, Guardian Firewolf, Polearm Golum x4, Scimitar Golum x4, Swordsman Golum x4, Guardian Beast | 7 | 98-100 | walk patch | 6 off blocked ground, 4 spread |
| 1058999 | Beijing Suburb | suburb | Black Fox Spirit x4, Fox Devil x4, Fox Spirit x4, Original Fox Devil | 4 | 92 | walk patch | - |
| 1501001 | Sardinia | island | Bull Frog x4, Poisonous Frog x4, Toad x4 | 3 | 23 | walk patch | 3 off blocked ground, 2 spread |
| 1502001 | Thassos Island | island | Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 4 | 15 | walk patch | 1 off blocked ground, 1 spread |
| 1503001 | Madagascar | island | Spotted Tiger x4, Striped Tiger x4, White Tiger x4, White-eyed Tiger | 4 | 74 | walk patch | 3 off blocked ground |
| 1503018 | Madagascar Cave | instance | Caveman Champion x4, Caveman Chieftain, Caveman Hero x4, Caveman Sorcerer, Caveman Warrior x4 | 5 | 77 | walk patch | 4 off blocked ground, 2 spread |
| 1505005 | First Floor of Crete Maze | instance | Dry Skeleton x4, Poisonous Scorpion x4, Single Arm Skeleton x4, Skeleton Swordsman | 4 | 47 | walk patch | 3 off blocked ground, 1 spread |
| 1505006 | Second Floor of Crete Maze | instance | Black Spider, Dead Skin Spider x4, Giant Tarantula x4, Poisonous Tarantula x4 | 4 | 50 | walk patch | 2 off blocked ground |
| 1505007 | Third Floor of Crete Maze | instance | Minotaur, Skeletal Archer x4, Skeletal Axeman x4, Skeletal Knight, Skeletal Swordsman x4 | 5 | 53 | walk patch | 3 off blocked ground, 1 spread |
| 1505999 | Crete Inland | suburb | Pirate King, Pirate Saberer x4, Pirate Sharp Shooter x4, Pirate Swordsman x4 | 4 | 44 | walk patch | 1 off blocked ground |
| 1506001 | Cyprus Island | island | Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 4 | 15 | walk patch | 3 off blocked ground, 3 spread |
| 1507001 | Lemnos Isle | island | Coyote x4, Jackal x4, Wild Wolf x4, Wolf Lord | 4 | 15 | walk patch | - |
| 1508001 | Sicily Island Inland | suburb | Killer Bee x4, Poison Stinger x4, Queen Bee, Wild Boar x4 | 4 | 20 | walk patch | - |
| 1508008 | Sicily Caves | instance | Bull Frog x4, Gobbling Frog, Mutant Frog, Poisonous Frog x4, Toad x4 | 5 | 23 | walk patch | 3 off blocked ground, 2 spread |
| 1508011 | Mallorca Inland | suburb | Black Bear x4, Brown Bear x4, Frenzied Bear, Grizzly Bear x4, Cannibal Champion x4, Cannibal Hero, Cannibal Javeliner x4, Cannibal Warrior x4 | 8 | 32-35 | walk patch | 1 off blocked ground |
| 1508018 | Mallorca Caves | instance | Black Bat x4, Fox Bat x4, Ghost Bat x4, Vampire Bat, Cave Lizard x4, Dragon Lizard, Giant Lizard, Lizard x4, Poisonous Lizard x4 | 9 | 38-41 | walk patch | 3 off blocked ground, 1 spread |
| 1509001 | Faial Inland | suburb | Cave Lizard x4, Lizard x4, Poisonous Lizard x4, Dry Skeleton x4, Poisonous Scorpion x4, Single Arm Skeleton x4, Dead Skin Spider x4, Giant Tarantula x4, Poisonous Tarantula x4 | 9 | 41-50 | walk patch | - |
| 1509011 | Santa Maria Island | island | Giant x4, Giant Lord, Green Stone Golem x4, Yellow Stone Golem x4, Armoured Sea Serpent x4, Great Sea Serpent, Herculean Sea Serpent x4, King Sea Serpent, Swift Sea Serpent x4 | 9 | 56-59 | walk patch | 13 off blocked ground, 1 spread |
| 1510001 | Taiwan Island | island | Barbarian x4, Barbarian Champion, Black-faced Barbarian x4, Helmeted Barbarian x4 | 4 | 86 | walk patch | 7 off blocked ground, 2 spread |

## Repairs applied at load

Grouped by scene, monster and repair; positions are the group's average (x, z).

| Scene | Monster | Repair | Count | From | To | Moved (m) |
|---|---|---|---|---|---|---|
| 1001999 Oslo Suburb | Viking Lord | off blocked ground | 1 | (-100.0, -281.2) | (-99.3, -280.5) | 1.0 |
| 1003999 Hamburg Suburb | Viking Swordsman | off blocked ground | 2 | (-84.4, 109.6) | (-83.5, 109.9) | 1.0 |
| 1004999 Reykjavik Suburb | Killer Bee | off blocked ground | 1 | (-132.7, -340.9) | (-131.7, -340.9) | 1.0 |
| 1004999 Reykjavik Suburb | Pirate Sharp Shooter | off blocked ground | 1 | (-157.4, -386.8) | (-158.1, -387.5) | 1.0 |
| 1004999 Reykjavik Suburb | Poison Stinger | off blocked ground | 2 | (-147.1, -354.3) | (-146.5, -354.0) | 1.5 |
| 1004999 Reykjavik Suburb | Skeletal Archer | off blocked ground | 2 | (-199.2, -390.9) | (-197.7, -390.9) | 1.5 |
| 1004999 Reykjavik Suburb | Skeletal Swordsman | off blocked ground | 1 | (-126.8, -392.1) | (-126.8, -393.1) | 1.0 |
| 1004999 Reykjavik Suburb | Viking Swordsman | off blocked ground | 2 | (-228.5, -393.3) | (-228.5, -394.3) | 1.0 |
| 1004999 Reykjavik Suburb | Wild Boar | off blocked ground | 2 | (-122.3, -317.8) | (-122.3, -318.8) | 1.0 |
| 1007999 London Suburb | Viking Gunner | off blocked ground | 1 | (-83.4, -67.2) | (-82.4, -67.2) | 1.0 |
| 1007999 London Suburb | Viking Swordsman | off blocked ground | 2 | (-32.4, -7.3) | (-31.9, -6.8) | 1.0 |
| 1011999 Lisbon Suburb | Black Bear | off blocked ground | 3 | (-219.0, 203.0) | (-217.7, 203.0) | 1.3 |
| 1011999 Lisbon Suburb | Grizzly Bear | off blocked ground | 1 | (-156.9, 143.5) | (-157.6, 144.2) | 1.0 |
| 1011999 Lisbon Suburb | Toad | off blocked ground | 2 | (-22.4, 99.2) | (-22.2, 99.6) | 1.0 |
| 1011999 Lisbon Suburb | Tomb Raider Musketeer | off blocked ground | 1 | (-138.5, 127.0) | (-139.2, 126.3) | 1.0 |
| 1011999 Lisbon Suburb | Tomb Raider Swordsman | off blocked ground | 1 | (-96.6, 117.3) | (-97.3, 116.6) | 1.0 |
| 1016999 Barcelona Suburb | Wild Wolf | off blocked ground | 1 | (-313.7, 69.2) | (-312.7, 69.2) | 1.0 |
| 1018999 Genoa Suburb | Coyote | off blocked ground | 1 | (-161.5, -14.2) | (-160.8, -13.5) | 1.0 |
| 1018999 Genoa Suburb | Jackal | off blocked ground | 2 | (-151.8, -63.0) | (-150.8, -63.5) | 1.5 |
| 1024002 Athens Port | Crab | off blocked ground | 2 | (31.0, 19.5) | (31.7, 18.8) | 1.0 |
| 1024999 Athens Suburb | Red Fox | off blocked ground | 1 | (212.0, -48.0) | (211.0, -49.7) | 2.0 |
| 1026002 Istanbul Port | Crab | off blocked ground | 3 | (-55.3, 25.5) | (-54.9, 25.2) | 1.0 |
| 1026002 Istanbul Port | Turtle | off blocked ground | 3 | (-77.1, 21.8) | (-76.4, 21.5) | 1.3 |
| 1026002 Istanbul Port | Turtle | out of town | 4 | (-42.4, 6.0) | (-42.4, 21.1) | 15.1 |
| 1026999 Istanbul Suburb | Hedgehog | off blocked ground | 1 | (18.0, -172.1) | (18.7, -171.4) | 1.0 |
| 1030002 Beirut Port | Crab | out of town | 10 | (38.5, -332.6) | (35.6, -327.1) | 11.0 |
| 1030002 Beirut Port | Turtle | off blocked ground | 1 | (16.2, -290.6) | (17.2, -290.6) | 1.0 |
| 1030999 Beirut Suburb | Hare | off blocked ground | 1 | (-118.5, -196.4) | (-118.5, -195.4) | 1.0 |
| 1032002 Alexander Port | Crab | off blocked ground | 3 | (134.0, 34.3) | (134.0, 35.5) | 1.7 |
| 1032002 Alexander Port | Crab | out of town | 5 | (134.3, 35.9) | (138.7, 18.4) | 18.1 |
| 1032002 Alexander Port | Turtle | off blocked ground | 1 | (144.7, -12.4) | (144.7, -11.4) | 1.0 |
| 1032021 Pyramid Passage | Bewitched Mummy | off blocked ground | 1 | (-37.7, -74.0) | (-38.7, -74.0) | 1.0 |
| 1032022 Pyramid Top Level | Anubis | off blocked ground | 1 | (-6.0, -96.2) | (-4.0, -96.2) | 2.0 |
| 1032022 Pyramid Top Level | Dry Mummy | off blocked ground | 1 | (-104.9, 7.3) | (-103.9, 7.3) | 1.0 |
| 1034999 Algiers Suburb | Scarecrow | off blocked ground | 2 | (-343.2, 607.1) | (-343.2, 607.8) | 1.0 |
| 1036999 Madeira Suburb | Poison Stinger | off blocked ground | 1 | (-313.3, -86.3) | (-314.0, -85.6) | 1.0 |
| 1036999 Madeira Suburb | Queen Bee | off blocked ground | 1 | (-332.9, -99.6) | (-331.9, -99.6) | 1.0 |
| 1037999 Las Palmas Suburb | Coyote | off blocked ground | 1 | (60.9, -37.7) | (61.9, -37.7) | 1.0 |
| 1037999 Las Palmas Suburb | Wild Wolf | off blocked ground | 1 | (39.4, 60.3) | (40.1, 61.1) | 1.0 |
| 1038020 Goree Island Dungeon | Jailer | off blocked ground | 1 | (-82.5, -117.4) | (-81.8, -116.7) | 1.0 |
| 1038020 Goree Island Dungeon | Portuguese Slave-monger | off blocked ground | 1 | (-56.6, -107.1) | (-57.3, -107.8) | 1.0 |
| 1038020 Goree Island Dungeon | Spanish Slave-monger | off blocked ground | 1 | (-92.6, -18.7) | (-93.3, -18.0) | 1.0 |
| 1040999 Congo Jungle | King Kong | off blocked ground | 1 | (-267.6, -56.0) | (-266.6, -57.7) | 2.0 |
| 1041999 Cape Town Suburb | Coyote | off blocked ground | 1 | (-149.5, 4.1) | (-148.8, 3.4) | 1.0 |
| 1041999 Cape Town Suburb | Wild Wolf | off blocked ground | 2 | (-163.4, -87.5) | (-162.6, -87.2) | 1.0 |
| 1047999 Basra Suburb | Dart Goblin | off blocked ground | 2 | (-477.8, -128.9) | (-478.7, -128.6) | 1.0 |
| 1047999 Basra Suburb | Jungle Goblin | off blocked ground | 1 | (-461.5, -43.2) | (-462.2, -42.4) | 1.0 |
| 1048020 Inside Taj Mahal | Phantom | off blocked ground | 2 | (-162.2, -197.4) | (-163.6, -196.9) | 1.5 |
| 1048020 Inside Taj Mahal | Phantom Lord | off blocked ground | 1 | (-197.0, -221.2) | (-198.0, -223.0) | 2.0 |
| 1048020 Inside Taj Mahal | Siren Queen | off blocked ground | 1 | (-135.1, -129.8) | (-136.1, -129.8) | 1.0 |
| 1051999 Semarang Suburb | Animated Stone Buddha | off blocked ground | 1 | (134.1, -22.3) | (134.1, -21.2) | 1.1 |
| 1051999 Semarang Suburb | Lizard | off blocked ground | 3 | (-40.8, -465.5) | (-39.7, -465.5) | 1.1 |
| 1051999 Semarang Suburb | Poisonous Lizard | off blocked ground | 1 | (21.0, -321.1) | (22.0, -321.1) | 1.1 |
| 1056020 Shogun's Residence | Demon Samurai | off blocked ground | 1 | (20.6, -23.8) | (19.9, -24.5) | 1.0 |
| 1056020 Shogun's Residence | Shogun | off blocked ground | 1 | (28.2, -46.2) | (28.2, -45.2) | 1.0 |
| 1058020 Imperial Mausoleum Level 1 | Mausoleum Phoenix Guard | off blocked ground | 2 | (-158.6, 68.1) | (-157.8, 68.5) | 1.0 |
| 1058021 Imperial Mausoleum Level 2 | Golum Knight | off blocked ground | 1 | (-120.5, -42.9) | (-119.8, -42.2) | 1.0 |
| 1058021 Imperial Mausoleum Level 2 | Polearm Golum | off blocked ground | 3 | (-128.0, -15.0) | (-127.6, -15.2) | 1.0 |
| 1058021 Imperial Mausoleum Level 2 | Scimitar Golum | off blocked ground | 1 | (-103.2, -1.2) | (-103.2, -3.2) | 2.0 |
| 1058021 Imperial Mausoleum Level 2 | Swordsman Golum | off blocked ground | 1 | (-156.3, -11.6) | (-155.3, -13.4) | 2.0 |
| 1501001 Sardinia | Poisonous Frog | off blocked ground | 2 | (-267.4, -59.0) | (-266.9, -60.4) | 1.5 |
| 1501001 Sardinia | Toad | off blocked ground | 1 | (-150.9, -196.1) | (-151.6, -195.4) | 1.0 |
| 1502001 Thassos Island | Coyote | off blocked ground | 1 | (-1094.1, -1731.1) | (-1095.1, -1731.1) | 1.0 |
| 1503001 Madagascar | Spotted Tiger | off blocked ground | 1 | (-84.2, -303.5) | (-83.5, -304.3) | 1.0 |
| 1503001 Madagascar | Striped Tiger | off blocked ground | 1 | (-6.9, -357.0) | (-7.6, -356.3) | 1.0 |
| 1503001 Madagascar | White Tiger | off blocked ground | 1 | (-0.7, -295.1) | (1.3, -295.1) | 2.0 |
| 1503018 Madagascar Cave | Caveman Hero | off blocked ground | 4 | (-139.9, 23.6) | (-138.7, 23.8) | 1.3 |
| 1505005 First Floor of Crete Maze | Dry Skeleton | off blocked ground | 2 | (-114.5, -103.4) | (-114.5, -103.4) | 1.0 |
| 1505005 First Floor of Crete Maze | Poisonous Scorpion | off blocked ground | 1 | (-47.4, -89.4) | (-48.1, -90.1) | 1.0 |
| 1505006 Second Floor of Crete Maze | Dead Skin Spider | off blocked ground | 1 | (-169.5, -233.6) | (-169.5, -232.6) | 1.0 |
| 1505006 Second Floor of Crete Maze | Giant Tarantula | off blocked ground | 1 | (-160.9, -73.4) | (-159.9, -73.4) | 1.0 |
| 1505007 Third Floor of Crete Maze | Skeletal Archer | off blocked ground | 1 | (-116.2, -77.6) | (-116.9, -76.9) | 1.0 |
| 1505007 Third Floor of Crete Maze | Skeletal Swordsman | off blocked ground | 2 | (-186.6, -15.6) | (-187.9, -16.1) | 1.5 |
| 1505999 Crete Inland | Pirate Sharp Shooter | off blocked ground | 1 | (-70.0, -111.5) | (-70.0, -110.5) | 1.0 |
| 1506001 Cyprus Island | Coyote | off blocked ground | 1 | (-351.6, -58.1) | (-352.3, -57.4) | 1.0 |
| 1506001 Cyprus Island | Wild Wolf | off blocked ground | 2 | (-377.0, -47.1) | (-376.4, -48.9) | 2.0 |
| 1508008 Sicily Caves | Poisonous Frog | off blocked ground | 1 | (0.9, -318.2) | (2.9, -318.2) | 2.0 |
| 1508008 Sicily Caves | Toad | off blocked ground | 2 | (-106.6, -245.4) | (-105.7, -245.0) | 1.0 |
| 1508011 Mallorca Inland | Grizzly Bear | off blocked ground | 1 | (-141.1, -1.3) | (-143.1, -1.3) | 2.0 |
| 1508018 Mallorca Caves | Dragon Lizard | off blocked ground | 1 | (-365.5, -46.4) | (-364.5, -46.4) | 1.0 |
| 1508018 Mallorca Caves | Giant Lizard | off blocked ground | 1 | (-369.9, -87.8) | (-368.9, -87.8) | 1.0 |
| 1508018 Mallorca Caves | Lizard | off blocked ground | 1 | (-355.6, 103.8) | (-354.6, 103.8) | 1.0 |
| 1509011 Santa Maria Island | Armoured Sea Serpent | off blocked ground | 4 | (-1046.1, -63.0) | (-1046.5, -63.8) | 1.8 |
| 1509011 Santa Maria Island | Giant | off blocked ground | 1 | (-914.0, -73.7) | (-915.0, -71.9) | 2.0 |
| 1509011 Santa Maria Island | Giant Lord | off blocked ground | 1 | (-1054.5, -91.3) | (-1056.2, -92.3) | 2.0 |
| 1509011 Santa Maria Island | Great Sea Serpent | off blocked ground | 1 | (-1074.4, -116.6) | (-1072.1, -118.5) | 3.0 |
| 1509011 Santa Maria Island | Herculean Sea Serpent | off blocked ground | 2 | (-985.2, -59.2) | (-984.4, -59.2) | 1.5 |
| 1509011 Santa Maria Island | Swift Sea Serpent | off blocked ground | 4 | (-1027.7, -106.2) | (-1027.6, -105.1) | 1.3 |
| 1510001 Taiwan Island | Barbarian | off blocked ground | 3 | (-143.3, 39.4) | (-143.9, 38.3) | 1.3 |
| 1510001 Taiwan Island | Black-faced Barbarian | off blocked ground | 1 | (-151.0, 73.4) | (-150.3, 74.1) | 1.0 |
| 1510001 Taiwan Island | Helmeted Barbarian | off blocked ground | 3 | (-97.0, -32.3) | (-98.1, -32.9) | 1.3 |

Also: 51 monsters generated onto one spot fanned out (1.6 m x sqrt(k) on a golden-angle spiral), 0 placed in empty instances ().
