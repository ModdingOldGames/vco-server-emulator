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

**75 land scenes, 1588 monsters, 488 packs.** Repairs: 43 off blocked ground, 45 out of town, 17 placed, 11 set onto the ground, 18 spread.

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
| 16-23 s | 20 s | - | 58 | Crab |
| 26-38 s | 36 s | - | 7 | Depressed Poet, Evil Alchemist, Greedy Merchant, Mad Blacksmith |
| 30 s | 20 s | - | 299 | Bewitched Mummy, Bull Frog, Coyote, Dry Mummy, Giant Arm Mummy, Green Frog, Imperial's Grave Robber, Jackal (+11) |
| 35-60 s | 20 s | - | 143 | Bellwether, Goat, Hare, Hedgehog, Pheasant, Red Fox, Reindeer, Turtle |
| 45 s | 20 s | - | 228 | Armoured Sea Serpent, Black Bat, Black Bear, Brown Bear, Cannibal Champion, Cannibal Javeliner, Cannibal Warrior, Cave Lizard (+23) |
| 60 s | 20 s | - | 186 | Animated Bronze Buddha, Animated Stone Buddha, Animated Wood Buddha, Barbarian, Black-faced Barbarian, Cannibal crocodile, Caveman Champion, Caveman Hero (+26) |
| 60-180 s | 20 s | - | 2 | King Sea Serpent, Minotaur |
| 60-600 s in the copy, until Harold VII falls | 20 s | - | 5 | Pirate Counsellor, Pirate Falchion Expert, Pirate Sword Saint, Pirate's Holy Gun, Pirate's Mysterious Axe |
| 90 s | 20 s | - | 37 | Black Fox Spirit, Fox Devil, Fox Spirit, Guardian Elf Tiger, Mausoleum Dragon Guard, Mausoleum Phoenix Guard, Mausoleum Tiger Guard, Polearm Golum (+2) |
| 300 s | 20 s | - | 18 | Black Widow, Gobbling Frog, Mutant Frog, Queen Bee, Tomb Raider Leader, Wolf Lord |
| 600 s | 20 s | - | 13 | Black Spider, Cannibal Hero, Dragon Lizard, Frenzied Bear, Giant Lizard, Giant Lord, Great Sea Serpent, Pirate King (+4) |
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
| Taskmaster Rowan | 1601020 | (-12, 34) | (-12, 34) | 0 |
| Lizard man Lens | 1601021 | (18, -42) | (6.2, -29.8) | 17 |
| Barbarian chieftain Patty | 1601022 | (-85, 110) | (-59.7, -225) | 335.9 |
| Grave Robber Leader Dante | 1601023 | (4, -19) | (1.2, -21) | 3.5 |
| Peter. Hoiin | 1601024 | (0, 28) | (-240, 23) | 240.1 |
| Catalina. Hoiin | 1601024 | (0, 28) | (-213, 44) | 213.6 |
| Mayan Clan Leader | 1602102 | (22, -35) | (-200.3, -85.2) | 227.9 |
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
| 1001999 | Oslo Suburb | suburb | 23 | - | - | - | - | - | - | - | - |
| 1003999 | Hamburg Suburb | suburb | 26 | - | - | - | - | - | - | - | - |
| 1004999 | Reykjavik Suburb | suburb | 58 | - | - | - | - | - | - | - | - |
| 1007999 | London Suburb | suburb | 23 | - | - | - | - | - | - | - | - |
| 1011999 | Lisbon Suburb | suburb | 55 | - | - | - | - | - | - | - | - |
| 1012999 | Seville Suburb | suburb | 19 | - | - | - | - | - | - | - | - |
| 1016999 | Barcelona Suburb | suburb | 19 | - | - | - | - | - | - | - | - |
| 1018999 | Genoa Suburb | suburb | 22 | - | - | - | - | - | - | - | - |
| 1022999 | Venice Suburb | suburb | 20 | - | - | - | - | - | - | - | - |
| 1024002 | Athens Port | dock | 13 | - | - | - | - | - | - | - | - |
| 1024999 | Athens Suburb | suburb | 22 | - | - | - | - | - | - | - | - |
| 1026002 | Istanbul Port | dock | 18 | - | - | - | - | - | - | - | - |
| 1026999 | Istanbul Suburb | suburb | 36 | - | - | - | - | - | - | - | - |
| 1030002 | Beirut Port | dock | 18 | - | - | - | - | - | - | - | - |
| 1030999 | Beirut Suburb | suburb | 39 | - | - | - | - | - | - | - | - |
| 1032002 | Alexander Port | dock | 18 | - | - | - | - | - | - | - | - |
| 1032021 | Pyramid Passage | instance | 19 | - | - | - | - | - | - | - | - |
| 1032022 | Pyramid Top Level | instance | 17 | - | - | - | - | - | - | - | - |
| 1032999 | Alexander Suburb | suburb | 55 | - | - | - | - | - | - | - | - |
| 1033999 | Tripoli Suburb | suburb | 22 | - | - | - | - | - | - | - | - |
| 1034999 | Algiers Suburb | suburb | 22 | - | - | - | - | - | - | - | - |
| 1035999 | Stockholm Suburb | suburb | 22 | - | - | - | - | - | - | - | - |
| 1036002 | Madeira Suburb | dock | 8 | - | - | - | - | - | - | - | - |
| 1036999 | Madeira Suburb | suburb | 19 | - | - | - | - | - | - | - | - |
| 1037999 | Las Palmas Suburb | suburb | 16 | - | - | - | - | - | - | - | - |
| 1038020 | Goree Island Dungeon | instance | 19 | - | - | - | - | - | - | - | - |
| 1040999 | Congo Jungle | suburb | 16 | - | - | - | - | - | - | - | - |
| 1041999 | Cape Town Suburb | suburb | 19 | - | - | - | - | - | - | - | - |
| 1047999 | Basra Suburb | suburb | 13 | - | - | - | - | - | - | - | - |
| 1048020 | Inside Taj Mahal | instance | 13 | - | - | - | - | - | - | - | - |
| 1048999 | Bombay Suburb | suburb | 18 | - | - | - | - | - | - | - | - |
| 1051999 | Semarang Suburb | suburb | 44 | - | - | - | - | - | - | - | - |
| 1056020 | Shogun's Residence | instance | 14 | - | - | - | - | - | - | - | - |
| 1058020 | Imperial Mausoleum Level 1 | instance | 13 | - | - | - | - | - | - | - | - |
| 1058021 | Imperial Mausoleum Level 2 | instance | 16 | - | - | - | - | - | - | - | - |
| 1058999 | Beijing Suburb | suburb | 23 | - | - | - | - | - | - | - | - |
| 1059999 | Jejudo Suburb | suburb | 3 | - | - | - | - | - | - | - | - |
| 1060999 | Ulleung Suburb | suburb | 10 | - | - | - | - | - | - | - | - |
| 1501001 | Sardinia | island | 19 | - | - | - | - | - | - | - | - |
| 1502001 | Thassos Island | island | 19 | - | - | - | - | - | - | - | - |
| 1503001 | Madagascar | island | 28 | - | - | - | - | - | - | - | - |
| 1503018 | Madagascar Cave | instance | 17 | - | - | - | - | - | - | - | - |
| 1505001 | Crete Bandit Camp | island | 7 | - | - | - | - | - | - | - | - |
| 1505005 | First Floor of Crete Maze | instance | 13 | - | - | - | - | - | - | - | - |
| 1505006 | Second Floor of Crete Maze | instance | 22 | - | - | - | - | - | - | - | - |
| 1505007 | Third Floor of Crete Maze | instance | 14 | - | - | - | - | - | - | - | - |
| 1505999 | Crete Inland | suburb | 19 | - | - | - | - | - | - | - | - |
| 1506001 | Cyprus Island | island | 22 | - | - | - | - | - | - | - | - |
| 1507001 | Lemnos Isle | island | 19 | - | - | - | - | - | - | - | - |
| 1508001 | Sicily Island Inland | suburb | 16 | - | - | - | - | - | - | - | - |
| 1508008 | Sicily Caves | instance | 17 | - | - | - | - | - | - | - | - |
| 1508011 | Mallorca Inland | suburb | 38 | - | - | - | - | - | - | - | - |
| 1508018 | Mallorca Caves | instance | 30 | - | - | - | - | - | - | - | - |
| 1509001 | Faial Inland | suburb | 39 | - | - | - | - | - | - | - | - |
| 1509011 | Santa Maria Island | island | 30 | - | - | - | - | - | - | - | - |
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
| total | 75 scenes | | 1588 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |

| Scene | Name | Kind | Monsters | Packs | Levels | Walk grid | Repairs |
|---|---|---|---|---|---|---|---|
| 1001999 | Oslo Suburb | suburb | Dasher the Christmas Elk, Viking Axeman x4, Viking Gunner x4, Viking Lord, Viking Swordsman x13 | 6 | 30-62 | walk patch | 3 spread |
| 1003999 | Hamburg Suburb | suburb | Prancer the Christmas Elk, Viking Axeman x4, Viking Gunner x4, Viking Lord, Viking Swordsman x16 | 7 | 35-62 | walk patch | - |
| 1004999 | Reykjavik Suburb | suburb | Killer Bee x4, Poison Stinger x4, Queen Bee, Reykjavik Monster x4, Tamable Brown Bear x3, Wild Boar x4, Pirate King, Pirate Saberer x4, Pirate Sharp Shooter x4, Pirate Swordsman x4, Skeletal Archer x4, Skeletal Axeman x4, Skeletal Swordsman x4, Viking Axeman x4, Viking Gunner x4, Viking Lord, Viking Swordsman x4 | 17 | 20-62 | walk patch | 2 off blocked ground |
| 1007999 | London Suburb | suburb | Vixen the Christmas Elk, Viking Axeman x4, Viking Gunner x4, Viking Lord, Viking Swordsman x13 | 7 | 35-62 | walk patch | - |
| 1011999 | Lisbon Suburb | suburb | Bull Frog x4, Poisonous Frog x4, Toad x4, Tomb Raider Axeman x4, Tomb Raider Musketeer x4, Tomb Raider Swordsman x4, Black Bear x4, Brown Bear x4, Grizzly Bear x4, Tomb Raider x19 | 15 | 23-34 | walk patch | - |
| 1012999 | Seville Suburb | suburb | Coyote x4, Jackal x10, Wild Wolf x4, Wolf Lord | 5 | 15 | walk patch | - |
| 1016999 | Barcelona Suburb | suburb | Coyote x4, Jackal x10, Wild Wolf x4, Wolf Lord | 6 | 15 | walk patch | - |
| 1018999 | Genoa Suburb | suburb | Coyote x4, Jackal x13, Wild Wolf x4, Wolf Lord | 5 | 15 | walk patch | 3 spread |
| 1022999 | Venice Suburb | suburb | Coyote x4, Jackal x10, Wild Wolf x4, Wolf Lord, Comet the Christmas Elk | 6 | 15-40 | walk patch | - |
| 1024002 | Athens Port | dock | Crab x10, Turtle x3 | 3 | 0 | walk patch | 2 out of town |
| 1024999 | Athens Suburb | suburb | Pheasant x4, Red Fox x4, Tamable Red Fox x3, Bellwether x3, Depressed Poet, Goat x3, Reindeer x3, Cupid the Christmas Elk | 19 | 1-40 | walk patch | 1 off blocked ground, 1 spread |
| 1026002 | Istanbul Port | dock | Crab x10, Turtle x8 | 2 | 0 | walk patch | - |
| 1026999 | Istanbul Suburb | suburb | Hare x4, Hedgehog x4, Scarecrow x3, Pheasant x4, Red Fox x4, Bellwether x4, Goat x7, Mad Blacksmith x2, Reindeer x4 | 11 | 0-10 | walk patch | - |
| 1030002 | Beirut Port | dock | Crab x10, Turtle x8 | 4 | 0 | walk patch | - |
| 1030999 | Beirut Suburb | suburb | Hare x4, Hedgehog x4, Scarecrow x3, Tamable Hare x3, Pheasant x4, Red Fox x4, Bellwether x4, Goat x7, Greedy Merchant x2, Reindeer x4 | 11 | 0-10 | walk patch | 2 off blocked ground |
| 1032002 | Alexander Port | dock | Crab x10, Turtle x8 | 3 | 0 | walk patch | - |
| 1032021 | Pyramid Passage | instance | Bewitched Mummy x10, Dry Mummy x4, Giant Arm Mummy x4, Stinky Mummy | 5 | 29 | walk patch | - |
| 1032022 | Pyramid Top Level | instance | Anubis, Bewitched Mummy x4, Dry Mummy x4, Giant Arm Mummy x4, Lord of Pharaoh x4 | 6 | 29-100 | walk patch | - |
| 1032999 | Alexander Suburb | suburb | Hare x4, Hedgehog x4, Pheasant x4, Red Fox x4, Tamable Pheasant x3, Scarecrow x3, Bellwether x4, Evil Alchemist x2, Goat x4, Reindeer x4, Tomb Raider Axeman x4, Tomb Raider Leader, Tomb Raider Musketeer x4, Tomb Raider Swordsman x10 | 17 | 0-26 | walk patch | 1 off blocked ground |
| 1033999 | Tripoli Suburb | suburb | Scarecrow x3, Coyote x4, Jackal x10, Wild Wolf x4, Wolf Lord | 7 | 13-15 | walk patch | - |
| 1034999 | Algiers Suburb | suburb | Scarecrow x3, Coyote x4, Jackal x10, Wild Wolf x4, Wolf Lord | 6 | 13-15 | walk patch | - |
| 1035999 | Stockholm Suburb | suburb | Dancer the Christmas Elk, Viking Axeman x4, Viking Gunner x4, Viking Lord, Viking Swordsman x4, Pirate, Viking x7 | 9 | 30-66 | walk patch | - |
| 1036002 | Madeira Suburb | dock | Killer Bee x4, Wild Boar x4 | 2 | 20 | walk patch | - |
| 1036999 | Madeira Suburb | suburb | Killer Bee x4, Poison Stinger x4, Queen Bee, Wild Boar x10 | 5 | 20 | walk patch | 3 spread |
| 1037999 | Las Palmas Suburb | suburb | Coyote x4, Jackal x4, Wild Wolf x7, Wolf Lord | 5 | 15 | walk patch | - |
| 1038020 | Goree Island Dungeon | instance | Tamable Black Bear x3, Jailer x4, Portuguese Slave-monger x4, Spanish Slave-monger x7, Wardenry | 6 | 40-65 | walk patch | 2 off blocked ground |
| 1040999 | Congo Jungle | suburb | Gorilla x4, King Kong, Rhinoceros x7, Zebra x4 | 5 | 68 | walk patch | - |
| 1041999 | Cape Town Suburb | suburb | Coyote x4, Jackal x4, Wild Wolf x10, Wolf Lord | 4 | 15 | walk patch | - |
| 1047999 | Basra Suburb | suburb | Dart Goblin x4, Goblin Spearman x4, Jungle Goblin x4, Poison Dart Goblin | 4 | 71 | walk patch | - |
| 1048020 | Inside Taj Mahal | instance | Phantom x4, Phantom Lord, Siren x4, Siren Queen x4 | 4 | 80 | walk patch | - |
| 1048999 | Bombay Suburb | suburb | Tomb Raider Axeman x4, Tomb Raider Musketeer x4, Tomb Raider Swordsman x10 | 4 | 26 | walk patch | - |
| 1051999 | Semarang Suburb | suburb | Cave Lizard x4, Lizard x4, Poisonous Lizard x4, Tamable Fox Bat x3, Dry Skeleton x4, Poisonous Scorpion x4, Single Arm Skeleton x4, Animated Bronze Buddha x4, Animated Buddha Guard, Animated Golden Buddha, Animated Stone Buddha x4, Animated Wood Buddha x7 | 13 | 41-83 | walk patch | 3 off blocked ground |
| 1056020 | Shogun's Residence | instance | Demon Samurai, Forest Samurai x4, Mountain Samurai x4, Shogun, Wind Samurai x4 | 5 | 89 | walk patch | - |
| 1058020 | Imperial Mausoleum Level 1 | instance | Mausoleum Dragon Guard x4, Mausoleum Guard Captain, Mausoleum Phoenix Guard x4, Mausoleum Tiger Guard x4 | 4 | 95 | walk patch | - |
| 1058021 | Imperial Mausoleum Level 2 | instance | Golum Knight, Guardian Elf Tiger, Guardian Firewolf, Polearm Golum x4, Scimitar Golum x4, Swordsman Golum x4, Guardian Beast | 7 | 98-100 | walk patch | - |
| 1058999 | Beijing Suburb | suburb | Imperial's Grave Robber x4, Tamable Skewbald Tiger x3, Black Fox Spirit x4, Fox Devil x4, Fox Spirit x7, Original Fox Devil | 7 | 20-92 | walk patch | 1 off blocked ground |
| 1059999 | Jejudo Suburb | suburb | Tamable White Tiger x3 | 1 | 74 | walk patch | 3 off blocked ground |
| 1060999 | Ulleung Suburb | suburb | Guarding Elftiger x10 | 1 | 64 | walk patch | - |
| 1501001 | Sardinia | island | Tamable Jackal x3, Green Frog x4, Bull Frog x4, Poisonous Frog x4, Toad x4 | 5 | 15-23 | walk patch | 1 off blocked ground |
| 1502001 | Thassos Island | island | Coyote x4, Jackal x10, Wild Wolf x4, Wolf Lord | 5 | 15 | walk patch | - |
| 1503001 | Madagascar | island | Spotted Tiger x16, Striped Tiger x4, Tamable Grained Tiger x3, White Tiger x4, White-eyed Tiger | 7 | 74 | walk patch | 1 off blocked ground |
| 1503018 | Madagascar Cave | instance | Caveman Champion x4, Caveman Chieftain, Caveman Hero x4, Caveman Sorcerer, Caveman Warrior x7 | 6 | 77 | walk patch | - |
| 1505001 | Crete Bandit Camp | island | Black Widow x7 | 1 | 25 | walk patch | 3 spread |
| 1505005 | First Floor of Crete Maze | instance | Dry Skeleton x4, Poisonous Scorpion x4, Single Arm Skeleton x4, Skeleton Swordsman | 4 | 47 | walk patch | - |
| 1505006 | Second Floor of Crete Maze | instance | Black Spider, Dead Skin Spider x7, Giant Tarantula x4, Poisonous Tarantula x4, Tamable Giant Tarantula x3, Tamable Hard-shelled Tarantula x3 | 7 | 50 | walk patch | 3 off blocked ground |
| 1505007 | Third Floor of Crete Maze | instance | Minotaur, Skeletal Archer x4, Skeletal Axeman x4, Skeletal Knight, Skeletal Swordsman x4 | 5 | 53 | walk patch | - |
| 1505999 | Crete Inland | suburb | Pirate King, Pirate Saberer x4, Pirate Sharp Shooter x4, Pirate Swordsman x10 | 5 | 44 | walk patch | - |
| 1506001 | Cyprus Island | island | Coyote x4, Jackal x10, Tamable Gray Wolf x3, Wild Wolf x4, Wolf Lord | 5 | 15 | walk patch | 2 off blocked ground, 3 spread |
| 1507001 | Lemnos Isle | island | Coyote x4, Jackal x7, Tamable Wild Wolf x3, Wild Wolf x4, Wolf Lord | 6 | 15 | walk patch | 1 off blocked ground |
| 1508001 | Sicily Island Inland | suburb | Killer Bee x4, Poison Stinger x4, Queen Bee, Tamable Wild Boar x3, Wild Boar x4 | 5 | 20 | walk patch | 1 off blocked ground |
| 1508008 | Sicily Caves | instance | Tamable Killer Bee x3, Bull Frog x4, Gobbling Frog, Mutant Frog, Poisonous Frog x4, Toad x4 | 6 | 20-23 | walk patch | 1 off blocked ground |
| 1508011 | Mallorca Inland | suburb | Black Bear x4, Brown Bear x4, Frenzied Bear, Grizzly Bear x4, Tamable Grizzly x3, Cannibal Champion x4, Cannibal Hero, Cannibal Javeliner x4, Cannibal Warrior x13 | 11 | 32-35 | walk patch | 2 off blocked ground |
| 1508018 | Mallorca Caves | instance | Black Bat x4, Fox Bat x4, Ghost Bat x4, Tamable Darkwing Bat x3, Vampire Bat, Cave Lizard x4, Dragon Lizard, Giant Lizard, Lizard x4, Poisonous Lizard x4 | 10 | 38-41 | walk patch | 1 off blocked ground |
| 1509001 | Faial Inland | suburb | Cave Lizard x4, Lizard x4, Poisonous Lizard x4, Dry Skeleton x4, Poisonous Scorpion x4, Single Arm Skeleton x4, Dead Skin Spider x7, Giant Tarantula x4, Poisonous Tarantula x4 | 10 | 41-50 | walk patch | - |
| 1509011 | Santa Maria Island | island | Giant x4, Giant Lord, Green Stone Golem x4, Yellow Stone Golem x4, Armoured Sea Serpent x4, Great Sea Serpent, Herculean Sea Serpent x7, King Sea Serpent, Swift Sea Serpent x4 | 9 | 56-59 | walk patch | - |
| 1510001 | Taiwan Island | island | Barbarian x4, Barbarian Champion, Black-faced Barbarian x4, Helmeted Barbarian x10 | 5 | 86 | walk patch | - |
| 1601002 | Hurricane Island Beach | dock | Poisonous crocodile x5, Cannibal crocodile x5, Mature cannibal crocodile x4, Poisonous crocodile king, Ancient Tyrannosaurus Rex | 5 | 86-92 | walk patch | - |
| 1601020 | Hurricane Island Beach | instance | Baby mice x5, Bug x5, Cave manis pentadactyla x5, Golden pirate mineworker x5, Ground-escaping manis pentadactyla x4, Rapid manis pentadactyla x4, Golden pirate explorer x4, Golden pirate supervisor x4, Golden pirate supervisor chief, Taskmaster Rowan | 10 | 91-100 | walk patch | - |
| 1601021 | Hurricane island lizard cave | instance | Sharp claw cave lizard x15, Landification cave lizard x5, Steel skin cave lizard x4, Green throat poisonous lizard x4, Blood giant lizard x4, Mutant stormy lizard, Lizard man Lens | 8 | 95-105 | walk patch | 2 off blocked ground, 1 spread |
| 1601022 | Cliff valley | instance | Cliff valley female lion x4, Cliff valley male lion x4, Deinonychus x4, Grey-winged vulture x4, Barbarian Champion x7, Barbarian beast trainer x3, Giant vulture x2, Stegosaur x3, Barbarian Witch x3, Cliff Valley Guardian, Barbarian gorilla guardian, Cliff valley lion king, Barbarian chieftain Patty, Cliff Valley gorilla king, Cliff valley tyrannosaurus king | 16 | 100-105 | walk patch | - |
| 1601023 | Ancient grave | instance | Grave skeleton guardian x9, Grave zombie x5, Grave blood corpse x4, Vicious Progeny x4, Grave Robber Leader Dante's skeleton, Phantom Lord Projester, Mutant Corpse Lord, Grave Robber Leader Dante | 9 | 105-110 | walk patch | 1 off blocked ground, 1 spread |
| 1601024 | Giant Ship of Hurricane Island | instance | Hilton Lace, Manic Hound, War Dancer x4, Catalina. Hoiin, Peter. Hoiin | 5 | 95-115 | walk patch | 1 out of town, 1 placed |
| 1601025 | Secret Cave of Hurricane Island | instance | Axe Pirate x4, Sword Pirate x4, Falchion Pirate x4, Gun Pirate x4, Stealthy Pirate x4, Pirate Counsellor, Pirate Falchion Expert, Pirate Sword Saint, Pirate's Holy Gun, Pirate's Mysterious Axe, Harold VII | 11 | 115-120 | walk patch | 11 off blocked ground, 26 out of town, 4 set onto the ground |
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
| 1004999 Reykjavik Suburb | Tamable Brown Bear | off blocked ground | 2 | (-220.7, -403.8) | (-219.7, -403.8) | 1.0 |
| 1024002 Athens Port | Turtle | out of town | 2 | (8.0, -17.0) | (10.0, -13.5) | 4.0 |
| 1024999 Athens Suburb | Tamable Red Fox | off blocked ground | 1 | (226.7, -67.8) | (227.1, -67.5) | 0.5 |
| 1030999 Beirut Suburb | Tamable Hare | off blocked ground | 2 | (-120.6, -196.0) | (-119.3, -194.1) | 2.8 |
| 1032999 Alexander Suburb | Tamable Pheasant | off blocked ground | 1 | (22.5, -178.8) | (24.0, -178.8) | 1.5 |
| 1038020 Goree Island Dungeon | Tamable Black Bear | off blocked ground | 2 | (-94.3, -20.0) | (-93.4, -19.3) | 1.3 |
| 1051999 Semarang Suburb | Tamable Fox Bat | off blocked ground | 3 | (-40.3, -467.2) | (-38.4, -466.2) | 2.3 |
| 1058999 Beijing Suburb | Tamable Skewbald Tiger | off blocked ground | 1 | (-316.8, -227.6) | (-315.3, -227.6) | 1.5 |
| 1059999 Jejudo Suburb | Tamable White Tiger | off blocked ground | 3 | (-151.2, 379.3) | (-101.4, 372.0) | 50.3 |
| 1501001 Sardinia | Tamable Jackal | off blocked ground | 1 | (-136.6, -139.3) | (-135.1, -139.3) | 1.5 |
| 1503001 Madagascar | Tamable Grained Tiger | off blocked ground | 1 | (-78.9, -304.9) | (-77.4, -304.9) | 1.5 |
| 1505006 Second Floor of Crete Maze | Tamable Giant Tarantula | off blocked ground | 3 | (-159.1, -76.6) | (-158.1, -76.6) | 1.0 |
| 1506001 Cyprus Island | Tamable Gray Wolf | off blocked ground | 2 | (-363.1, -83.3) | (-362.2, -83.5) | 1.0 |
| 1507001 Lemnos Isle | Tamable Wild Wolf | off blocked ground | 1 | (-82.0, -192.5) | (-80.5, -192.5) | 1.5 |
| 1508001 Sicily Island Inland | Tamable Wild Boar | off blocked ground | 1 | (-264.4, 1043.8) | (-263.0, 1044.3) | 1.5 |
| 1508008 Sicily Caves | Tamable Killer Bee | off blocked ground | 1 | (-76.6, -204.1) | (-75.1, -204.1) | 1.5 |
| 1508011 Mallorca Inland | Tamable Grizzly | off blocked ground | 2 | (-141.9, -3.0) | (-141.8, -2.5) | 1.5 |
| 1508018 Mallorca Caves | Tamable Darkwing Bat | off blocked ground | 1 | (-315.1, 7.8) | (-313.6, 7.8) | 1.5 |
| 1601021 Hurricane island lizard cave | Sharp claw cave lizard | off blocked ground | 2 | (5.4, -29.1) | (5.8, -28.6) | 1.0 |
| 1601023 Ancient grave | Grave Robber Leader Dante | off blocked ground | 1 | (1.7, -20.1) | (1.2, -21.0) | 1.0 |
| 1601024 Giant Ship of Hurricane Island | Hilton Lace | out of town | 1 | (-222.1, 30.9) | (-213.2, 41.6) | 14.0 |
| 1601025 Secret Cave of Hurricane Island | Axe Pirate | out of town | 4 | (-10.1, -23.0) | (-7.6, -11.3) | 12.0 |
| 1601025 Secret Cave of Hurricane Island | Falchion Pirate | off blocked ground | 2 | (-8.9, -13.5) | (-9.3, -13.9) | 1.0 |
| 1601025 Secret Cave of Hurricane Island | Falchion Pirate | out of town | 4 | (-11.0, -24.2) | (-9.5, -10.3) | 14.0 |
| 1601025 Secret Cave of Hurricane Island | Gun Pirate | off blocked ground | 3 | (-7.4, -12.2) | (-7.7, -12.0) | 1.0 |
| 1601025 Secret Cave of Hurricane Island | Gun Pirate | out of town | 4 | (-10.3, -23.4) | (-7.7, -11.6) | 12.0 |
| 1601025 Secret Cave of Hurricane Island | Harold VII | out of town | 1 | (-17.1, -40.2) | (-21.6, -16.7) | 24.0 |
| 1601025 Secret Cave of Hurricane Island | Harold VII | set onto the ground | 1 | (-21.6, -16.7) | (-21.6, -16.7) | 0.0 |
| 1601025 Secret Cave of Hurricane Island | Pirate Counsellor | out of town | 1 | (-9.7, -35.9) | (-4.6, -16.6) | 20.0 |
| 1601025 Secret Cave of Hurricane Island | Pirate Counsellor | set onto the ground | 1 | (-4.6, -16.6) | (-4.6, -16.6) | 0.0 |
| 1601025 Secret Cave of Hurricane Island | Pirate Falchion Expert | off blocked ground | 1 | (-9.5, -15.8) | (-9.5, -16.2) | 0.5 |
| 1601025 Secret Cave of Hurricane Island | Pirate Falchion Expert | out of town | 1 | (-14.0, -37.3) | (-9.5, -15.8) | 22.0 |
| 1601025 Secret Cave of Hurricane Island | Pirate Sword Saint | off blocked ground | 1 | (-4.2, -16.7) | (-3.2, -16.7) | 1.0 |
| 1601025 Secret Cave of Hurricane Island | Pirate Sword Saint | out of town | 1 | (-8.7, -38.3) | (-4.2, -16.7) | 22.0 |
| 1601025 Secret Cave of Hurricane Island | Pirate's Holy Gun | off blocked ground | 1 | (-4.7, -15.8) | (-3.9, -15.3) | 1.0 |
| 1601025 Secret Cave of Hurricane Island | Pirate's Holy Gun | out of town | 1 | (-13.0, -36.2) | (-4.7, -15.8) | 22.0 |
| 1601025 Secret Cave of Hurricane Island | Pirate's Mysterious Axe | out of town | 1 | (-6.9, -39.2) | (-5.4, -15.2) | 24.0 |
| 1601025 Secret Cave of Hurricane Island | Pirate's Mysterious Axe | set onto the ground | 1 | (-5.4, -15.2) | (-5.4, -15.2) | 0.0 |
| 1601025 Secret Cave of Hurricane Island | Stealthy Pirate | out of town | 4 | (-11.0, -23.9) | (-10.5, -11.9) | 12.0 |
| 1601025 Secret Cave of Hurricane Island | Stealthy Pirate | set onto the ground | 1 | (-10.9, -15.9) | (-10.9, -15.9) | 0.0 |
| 1601025 Secret Cave of Hurricane Island | Sword Pirate | off blocked ground | 3 | (-7.0, -11.6) | (-6.5, -11.3) | 0.8 |
| 1601025 Secret Cave of Hurricane Island | Sword Pirate | out of town | 4 | (-6.6, -22.7) | (-7.1, -12.7) | 10.0 |
| 1602201 Unknown Instance 201 | Cave Lizard | out of town | 8 | (-7.0, 29.9) | (5.0, 48.7) | 22.2 |
| 1602201 Unknown Instance 201 | Cave Lizard | set onto the ground | 4 | (7.9, 41.4) | (7.9, 41.4) | 0.0 |
| 1602303 The Cave of Flames | Sealed Firewolf | out of town | 7 | (-97.9, 3.9) | (-106.6, 25.5) | 23.4 |
| 1602303 The Cave of Flames | Sealed Firewolf | set onto the ground | 3 | (-108.7, 21.1) | (-108.7, 21.1) | 0.0 |
| 1602303 The Cave of Flames | Sealed Firewolf Leader | off blocked ground | 1 | (-100.7, 8.3) | (-99.2, 8.3) | 1.5 |
| 1602303 The Cave of Flames | Sealed Firewolf Leader | out of town | 1 | (-92.1, 0.0) | (-100.7, 8.3) | 12.0 |

Also: 18 monsters generated onto one spot fanned out (1.6 m x sqrt(k) on a golden-angle spiral), 17 placed in empty instances (1601024, 1602201, 1602303).
