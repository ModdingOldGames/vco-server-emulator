# BBO live survey: spawns, guards, NPCs, wild plants (BBO-Atlas, BBO-FieldClient)

Generated data: `tools/OpenVCO.ContentGen/Generator.BboSpawns070.cs` (passes ApplyBboSpawns070, ApplyBboNpcs070,
ApplyBboMonsterHp070, ApplyBboGuardsAndPlants070). Report rows: `data/game/generated/research070.json` → `BboSpawns`.
Labels: `[bbo-live, medium]` for spawn regions and models, `[bbo-live, high]` for positions and facings seen directly.

## Sources

| Source | What | Used for |
|---|---|---|
| `BBO-Atlas/data/atlas.sqlite` (copy of 2026-12-20 21:56, 100 MB, 27k sightings) | server messages of the BBO 203 English server, read-only observation 2026-12-19..20: every object seen per scene with model, name key, position, heading and props (MaxHP, AT, DF, HitRatio, DodgeRatio, NpcLevel, ship S/MaxHP) | spawn regions, guard posts, NPCs, wild plants, ship hulls |
| `BBO-FieldClient/observations/field.sqlite` | the same kind of observation from the field client, mainly the Pyramid (1032021 Pyramid Passage, 1032022 Pyramid Top Level) and Crete Offshore | Pyramid spawns, some ship hulls, Tomb Raider points |

Nothing was taken from `creds.txt`; no BBO server was contacted for this work (the databases were copied and opened read-only).

## Method

1. `tools/research/bbo_atlas_spawns.py --atlas <copy> --field <copy> --repo .` reduces the databases to five small tables in
   `data/game/research-070/bbo/` (see the README there):

   | Table | Rows | Size |
   |---|---|---|
   | `bbo_atlas_spawn_regions_070.csv` | 579 | 74 KB |
   | `bbo_atlas_guards_070.csv` | 473 | 45 KB |
   | `bbo_atlas_npcs_070.csv` | 1,440 | 120 KB |
   | `bbo_atlas_plants_070.csv` | 542 | 42 KB |
   | `bbo_atlas_ships_070.csv` | 16 | 1.4 KB |

   Size impact: 282 KB of tables instead of the 100 MB database. No mob coordinate is stored: one row per region (centre, radius,
   concurrent count, level, BBO stats). Generated output grows by `guards.json` (141 KB, new), `resources.json` WildPlants (+60 KB),
   `monsters.json` (+626 spawns, about +1.1 MB, the same per-spawn records as before) and the `research070.json` report (+320 KB).
2. **Coordinate frame**: identity. 592 of 702 BBO NPC sightings whose name matches one of our map-mark NPCs stand within 5 m of
   ours (most under 1 m). Heading is in tenths of a degree (0-3600), as our `Facing`.
3. **Regions**: per scene and species, one point per server object id (its first placement); single-linkage clusters at 30 m,
   singletons joined to a region within 60 m; radius = 90th percentile distance + 3 m (at least 6 m). Count = the most distinct
   object ids of that species in one visit (respawns do not inflate it; Field-only species: distinct 5 m spawn points per run).
   `class = event` for 50,000+ HP event monsters (not placed).
4. **Placement** (generator): a species BBO shows in a scene is spread over BBO's regions (seeded random point within 80 % of the
   radius, nearest open ground with the creature's clearance), count = max(ours, min(BBO, 16)). A region whose centre has no open
   ground within 25 m is dropped (BBO's map differs there). Our species keep their stats; a species we have in another scene is copied
   from there; a 0.70-named species new to us gets the level formula and BBO HP / 2 (only when that is within 3x the formula).
   Bosses, elites, pack leaders, summoned adds, treasure guardians and the hand-made scenes (Athens Suburb, Athens Port: data/game/monsters.json)
   are never moved or copied. Then the usual walk-grid pass (KeepMonstersOnGround: off grid, inside geometry, no room, stacked,
   cut off from the pack) and the server's load-time checks run as for every spawn: after the pass no problem is left.
5. **HP**: BBO MaxHP = 2x the documented 0.70 HP holds for 32 of 59 documented anchors (within ±0.3); only an *estimated* HP would
   take BBO / 2, and only when that lies within 3x of the estimate. Documented 0.70 HP is never overwritten; every other ratio is a
   conflict below.
6. **Guards**: per scene the Atlas visit that saw the most distinct guard objects; one post per guard object (first placement,
   heading rounded to 5 degrees, patrol = how far it walked). Posts with no open ground within 6 m are dropped.
7. **NPCs**: an NPC of ours with a guessed position (no map mark / [high] position) moves to the same-named BBO NPC in that scene when
   it is more than 5 m off; a sourced NPC within 5 m takes BBO's facing unless that faces our geometry within 1.5 m. A model is taken
   only where ours is unsourced, the BBO model is in the 0.70 install and has a 0.70 dialogue portrait (own or look-alike).
   KeepNpcsOnOpenGround then checks every NPC on the walk grid as before.
8. **Wild plants**: every BBO spot of a 0.70 crop key (IDName00000245..279) with a plant model; shells and BBO-era herbs are left out.

## What changed

| Area | Change | Count |
|---|---|---|
| Spawns | monsters placed in BBO's regions (generated scenes only) | 1,008 spawns, 626 of them new (2,130 spawns, was 1,504); 0 removed |
| Spawns | scenes with BBO regions applied | 29 land scenes (suburbs, islands, Pyramid floors 1032021/1032022, Alexander Port, Shogun's Residence) |
| Spawns | species copied into scenes where BBO shows them and we had none (stats of our own spawn elsewhere) | Jackal, Coyote, Wild Wolf (Lisbon, Mogadishu, Bombay suburbs, Sardinia), Wild Boar, Phantom, Hedgehog (Bombay Suburb) |
| Spawns | 0.70-named species new to us (level formula, BBO HP / 2) | Syren Queen (Bombay Suburb, 1), Abdallah (Thassos, 1), Giant sea Serpent (Santa Maria, 4) |
| HP | estimated HPs replaced by BBO / 2 | 0 (the one candidate, Reykjavik Monster 124, would become 1,250: more than 3x, kept and listed) |
| Guards | suburb guard posts from BBO with facing (15 walk a beat of 3-20 m, 12 hold their post) | 27 posts in 6 suburbs: Oslo 2, Hamburg 5, London 3, Beirut 10, Alexandria 5, Stockholm 2; the gate guess stays for the other suburbs |
| Guards | city and dock posts recorded in generated/guards.json, not spawned | 370 posts in 42 town scenes (see Still open) |
| NPCs | guessed positions replaced by BBO's (more than 5 m off) | 14 |
| NPCs | facing from BBO (NPCs without one; 16 BBO facings into our geometry not taken) | 573 |
| NPCs | model from BBO (unsourced model, in 0.70, with a 0.70 portrait) | 101 |
| Wild plants | spots of 0.70 crops, served as pickable plants (resources.json WildPlants) | 493 spots of 23 crops in 22 scenes |
| Wild plants | Crops70 plant models corrected to the BBO-seen plant per crop | 18 crops; wild lists for 17 scenes added from BBO (OpenVCO.Bots Crops070.Wild) |
| Ships | none (see Enemy ships) | 0 |

Server changes: `MonsterDefinition.Facing` / `WanderRadius` (a spawn's heading and its own beat; a negative beat holds the post),
`CityGuards.LoadPosts` + Install (BBO suburb posts first, gate guess only for suburbs BBO shows no guards in), `GameplayData.WildPlants`,
`ClientSession.WildPlantSpots` (spots inside a district's fields belong to the district, the rest to a pick-only "Wild Plants" node;
sowing stays in the fields), `WildPlants.Regrow` (a picked BBO plant grows again at another seen spot of its kind, same district or
country), `QuestCompletability` (the wild seeds of the BBO spots count), `MonsterGround.Spawns` (a guard is no pack).

## Pyramid (BBO-FieldClient)

* **1032021 Pyramid Passage**: Dry Mummy (3205144, BBO MaxHP 2450, AT 146), Giant Arm Mummy (3205145, 2410, AT 180), Bewitch Mummy
  (3204001, 2380, AT 154). Points x -93..146, z -131..85. Our Dry Mummy and Giant Arm Mummy now spread over BBO's 4 + 4 regions
  (9 and 8 at once, was 4 and 4).
* **1032022 Pyramid Top Level**: Dry Mummy (22 at once in BBO, ours capped at 16), Giant Arm Mummy (18 → 16), Bewitch Mummy, Stinky
  Mummy (3204001, 3070, AT 178), Anubis (3204002, 6140, AT 290) at x -87..-56, z -40..26 (the west end of the top level).
* NPCs: none seen on either floor. Layout: the passage is entered from Alexandria Suburb; the mummies stand in 4 clusters along it;
  the top level holds the mummy packs east and the bosses west.
* Not placed: Bewitch Mummy (no level in the record, no spawn of ours to copy), Stinky Mummy and Anubis (ours are bosses).
* HP: BBO's mummies are 9-13x our documented 0.70 HP (Dry Mummy 190, Giant Arm Mummy 255), the bosses 3x (Stinky Mummy 1035,
  Anubis 2070). Ours stay (conflicts below).

## Enemy ships

BBO hulls by ship name (Atlas kind-6 S/MaxHP, Field for Crete Offshore), against our pirate ladder (seacombat.json Ranks x Kinds,
hull [server], balanced by SeaBalanceTests):

| BBO ship | Model | BBO hull / sails | Seen in | Ours (rank hull x Armed 130 %) |
|---|---|---|---|---|
| Peg Leg Armed Ship | 2011032 | 400 / 480 | Crete, Sicily offshore | Peg Leg 380 x 1.3 = 494 |
| Iron Fist Armed Ship | 2011034 | 650 / 830 | Sicily offshore | Iron Hand 1,000 x 1.3 = 1,300 |
| Steel Tooth Armed Ship | 2011028 | 1,000 / 1,300 | Sardinia, Crete offshore | 1,840 x 1.3 = 2,392 |
| Golden Eye Armed Ship | 2011029 / 2011020 | 1,600 / 2,080 | Sardinia, Corsica, Crete offshore | 2,700 x 1.3 = 3,510 |
| Jackal Armed Ship | 2011013 / 2011035 | 2,250 / 3,030 | Corsica, Crete offshore | 3,660 x 1.3 = 4,758 |
| Falcon Armed Ship | 2011005 | 3,450 / 4,580 | Corsica, Faial offshore | 4,600 x 1.3 = 5,980 |
| Tiger Armed Ship | 2011036 | 5,650 / 7,530 | Faial, Santa Maria offshore | 5,720 x 1.3 = 7,436 |
| Crete / Faial Island Pirate ship (Realship9067, realship003) | 2011034 | 3,735 / 4,931 | Crete, Faial offshore | - |

Not halved: BBO's ship hulls are *below* ours at every rank (0.3-0.8x), so there is no sign of the 2x mob inflation; the 2x rule is
established for land monsters only. Not applied either: our ladder is a balanced [server] choice and there is no 0.70 ship hull to
anchor on. Owner decision: lower the pirate ladder toward BBO's. Done 2026-12-21: docs/research/pirate-ship-hp.md (ranks 1-7 =
BBO Armed / 1.3, sails = BBO's; ranks 8-13 along BBO's curve; experience per fight kept by a per-rank ExperiencePercent).

## Conflicts

HP (BBO / ours where ours is documented 0.70 and the ratio is not 2 ± 0.3): Wild Boar, Killer Bee, Poison Stinger, Queen Bee, Toad,
Poisonous Frog (level 20-23: BBO 17-35x), Tomb Raider Swordsman / Axeman / Musketeer (11-15x), Tomb Raider Leader (6x), Mad
Blacksmith, Greedy Merchant, Evil Alchemist (8-11x), Dry Mummy, Giant Arm Mummy (9-13x), Stinky Mummy, Anubis (3x), Yellow / Green
Stone Golem, Giant (3.6-4x), King Sea Serpent, Dart Goblin (1.5x), Poison Dart Goblin, Mountain / Forest / Demon Samurai (1x: our
"documented" values are BBO readings already). BBO raised whole zones after 0.70 (the level-20 suburbs and the Alexandria tombs);
only the low open-world animals keep the 2x. Full table below.

Models, since 2026-12-26 (Soldier96: "every bear is brown"): 43 creatures have the model of their Voyage Log picture
(`Generator.CreatureLooks070.cs`, table `data/game/research-070/bbo/creature_models_070_vs_ours.csv`). Three sources agree: the 0.70
pictures (interface/finding), the 0.70 ANIMATION names, numbered in the order of the log within a family (bear, bear1, bear2, bear3 =
Grizzly, Brown, Black, Frenzied), and BBO's numbers for every one of them seen there. The MODELNAMEs do not
decide: 3300033 and 3205138 both say Wolf Lord; the log shows the first, white, as the Wild Wolf, as BBO does. Only the look changed: places,
numbers, temper and spoils are the same. Still different from BBO, without a log picture to decide by: Bewitched Mummy (BBO 3204001,
ours 3205143, which fits the picture), the goblins (BBO spearman 3205118, jungle 3205058, dart 3205097; ours 3205149, 3205118, 3205058)
and the samurai (BBO 3205086 / 3205087 / 3205090; ours 3205090 / 3205090 / 3205091).
Armed skeletons, in BBO and now ours: Skeleton Swordsman 4000039 (stance 10), Skeletal Swordsman 4000819 (11), Skeletal Axeman 4001270
in the left hand (1), Skeletal Knight 4000041 (9) (`MonsterArms`).

Before that (BBO model differs from ours; 61 species/scene rows in research070.json BboSpawns.Notes): Jackal (BBO 3300058,
ours 3300034), Coyote (BBO 3300028, ours 3300058), Wild Wolf (BBO 3300033, ours 3300028), Wolf Lord (BBO 3205138, ours 3300033:
the 0.70 ini MODELNAME says Wolf Lord), the Crete pirates (BBO 3201017/3201101/3201018 human models, ours the red European
3205066/3205069/3205070 by design), Poison Stinger (BBO 3205139), Black Bear (BBO 3205147).

Positions: 62 sourced NPCs (map marks) stand 5-185 m from BBO's same-named NPC; ours kept. Quanzhou Port (1053002) and Zhigu Port
(1057002) are laid out differently in BBO (60-185 m off, 12 guard posts with no ground on our map).

## Still guessed / open

* City and dock guards: done 2026-12-21 (owner decision: town guards fight PvP-marked captains): 347 of the 370 posts stand,
  talked to by honest captains; see docs/research/town-guards.md.
* Athens Suburb, Athens Port: hand-made monsters (data/game/monsters.json), not changed; BBO's Athens Suburb regions are in the CSV.
* Crete Inland: our pirates keep their island-wide spread (WorldDensityTests); BBO's regions unused.
* Bosses, elites, pack leaders: placed by their own rules; BBO shows e.g. 7 Wolf Lords in Tripoli Suburb, 16+ on Thassos, 24 Tomb
  Raider Leaders in Alexandria Suburb.
* Species without a 0.70 key or level: Viking Pirate Axeman (FightNpc00771), Vicious Wolf (NS_Mcanbyl), Big mouse, Bewitch Mummy,
  pets (NewPet*), Tortue's Pirate Teddy boy / girl.
* 674 BBO NPCs are not in our data (418 with a 0.70 name but no service we know, 256 BBO-only) and 100 stand in another scene of ours:
  listed below, not added.
* Respawn times: the Atlas has no reliable respawn timing; our timers stay.

## In-game check (Unity pass)

* Guards in Oslo, Hamburg, London, Beirut, Alexandria and Stockholm suburbs: posts, facing, the beat of the walking ones.
* Wild plants: the 18 corrected plant models render (several are not in the scene premodel lists); picking a country plant outside
  the district (e.g. Beirut, Thassos, Lemnos) gives the seed; a picked plant reappears at another spot.
* Denser suburbs and islands (Alexandria Suburb 132 spawns, Santa Maria 97, Sardinia 52, Thassos 55, Sicily 55): frame rate and pace.
* The 14 moved NPCs and 101 NPC models (table below), e.g. Colonial Ministers (3324045), Skill Tutors in Seoul / Edo.
* Bot DLL sync to the client is pending (OpenVCO.Bots Crops070 changed): tools/sync-unity.sh after the editor is back.

## Tables

### Spawns per scene and species

| Scene | BBO name | Ours | Action | Before | Now | BBO concurrent | Regions |
|---|---|---|---|---|---|---|---|
| 1004999 Reykjavik Suburb | Wild Boar | Wild Boar | re-placed | 4 | 4 | 3 | 1 |
| 1004999 Reykjavik Suburb | Skeletal Archer | Skeletal Archer | re-placed | 4 | 4 | 3 | 1 |
| 1004999 Reykjavik Suburb | Pirate Swordsman | Pirate Swordsman | re-placed | 4 | 4 | 2 | 2 |
| 1004999 Reykjavik Suburb | Pirate Saberer | Pirate Saberer | re-placed | 4 | 4 | 2 | 1 |
| 1004999 Reykjavik Suburb | Pirate Sharp Shooter | Pirate Sharp Shooter | re-placed | 4 | 5 | 5 | 2 |
| 1004999 Reykjavik Suburb | Reykjavik Monster | Reykjavik Monster | re-placed | 4 | 5 | 5 | 1 |
| 1011999 Lisbon Suburb | Jackal | Jackal | copied from 100126 (1012999) | 0 | 4 | 4 | 1 |
| 1011999 Lisbon Suburb | Coyote | Coyote | copied from 100130 (1012999) | 0 | 1 | 1 | 1 |
| 1011999 Lisbon Suburb | Wild wolf | Wild Wolf | copied from 100134 (1012999) | 0 | 3 | 3 | 2 |
| 1011999 Lisbon Suburb | Toad | Toad | re-placed | 4 | 9 | 9 | 3 |
| 1011999 Lisbon Suburb | Grizzly Bear | Grizzly Bear | re-placed | 4 | 9 | 9 | 3 |
| 1011999 Lisbon Suburb | Tomb Raider (Swordsman) | Tomb Raider Swordsman | re-placed | 4 | 10 | 10 | 3 |
| 1012999 Seville Suburb | Jackal | Jackal | re-placed | 4 | 11 | 11 | 5 |
| 1012999 Seville Suburb | Coyote | Coyote | re-placed | 4 | 6 | 6 | 4 |
| 1012999 Seville Suburb | Wild wolf | Wild Wolf | re-placed | 4 | 10 | 10 | 2 |
| 1016999 Barcelona Suburb | Jackal | Jackal | re-placed | 4 | 4 | 4 | 2 |
| 1016999 Barcelona Suburb | Coyote | Coyote | re-placed | 4 | 4 | 3 | 2 |
| 1016999 Barcelona Suburb | Wild wolf | Wild Wolf | re-placed | 4 | 4 | 3 | 2 |
| 1018999 Genoa Suburb | Jackal | Jackal | re-placed | 4 | 16 | 16 | 3 |
| 1018999 Genoa Suburb | Coyote | Coyote | re-placed | 4 | 8 | 8 | 4 |
| 1018999 Genoa Suburb | Wild wolf | Wild Wolf | re-placed | 4 | 14 | 14 | 5 |
| 1022999 Venice Suburb | Jackal | Jackal | re-placed | 4 | 14 | 14 | 5 |
| 1022999 Venice Suburb | Coyote | Coyote | re-placed | 4 | 13 | 13 | 5 |
| 1022999 Venice Suburb | Wild wolf | Wild Wolf | re-placed | 4 | 11 | 11 | 3 |
| 1026999 Istanbul Suburb | Bellwether | Bellwether | re-placed | 4 | 10 | 10 | 1 |
| 1026999 Istanbul Suburb | Reindeer | Reindeer | re-placed | 4 | 10 | 10 | 2 |
| 1026999 Istanbul Suburb | Hedgehog | Hedgehog | re-placed | 4 | 5 | 5 | 1 |
| 1026999 Istanbul Suburb | Hares | Hare | re-placed | 4 | 5 | 5 | 1 |
| 1026999 Istanbul Suburb | Pheasant | Pheasant | re-placed | 4 | 10 | 10 | 1 |
| 1026999 Istanbul Suburb | Red Fox | Red Fox | re-placed | 4 | 10 | 10 | 1 |
| 1026999 Istanbul Suburb | Goat | Goat | re-placed | 4 | 10 | 10 | 1 |
| 1030999 Beirut Suburb | Bellwether | Bellwether | re-placed | 4 | 6 | 6 | 1 |
| 1030999 Beirut Suburb | Reindeer | Reindeer | re-placed | 4 | 10 | 10 | 1 |
| 1030999 Beirut Suburb | Hedgehog | Hedgehog | re-placed | 4 | 5 | 5 | 1 |
| 1030999 Beirut Suburb | Hares | Hare | re-placed | 4 | 5 | 5 | 1 |
| 1030999 Beirut Suburb | Pheasant | Pheasant | re-placed | 4 | 10 | 10 | 1 |
| 1030999 Beirut Suburb | Red Fox | Red Fox | re-placed | 4 | 10 | 10 | 1 |
| 1030999 Beirut Suburb | Goat | Goat | re-placed | 4 | 9 | 9 | 2 |
| 1032002 Alexander Port | Crab | Crab | re-placed | 10 | 10 | 8 | 1 |
| 1032021 Pyramid Passage | Dry Mummy | Dry Mummy | re-placed | 4 | 9 | 9 | 4 |
| 1032021 Pyramid Passage | Giant Arm Mummy | Giant Arm Mummy | re-placed | 4 | 8 | 8 | 4 |
| 1032022 Pyramid Top Level | Dry Mummy | Dry Mummy | re-placed | 4 | 16 | 22 | 3 |
| 1032022 Pyramid Top Level | Giant Arm Mummy | Giant Arm Mummy | re-placed | 4 | 16 | 18 | 4 |
| 1032999 Alexander Suburb | Bellwether | Bellwether | re-placed | 4 | 16 | 20 | 3 |
| 1032999 Alexander Suburb | Reindeer | Reindeer | re-placed | 4 | 8 | 8 | 1 |
| 1032999 Alexander Suburb | Hedgehog | Hedgehog | re-placed | 4 | 5 | 5 | 1 |
| 1032999 Alexander Suburb | Hares | Hare | re-placed | 4 | 5 | 5 | 1 |
| 1032999 Alexander Suburb | Pheasant | Pheasant | re-placed | 4 | 10 | 10 | 1 |
| 1032999 Alexander Suburb | Red Fox | Red Fox | re-placed | 4 | 6 | 6 | 1 |
| 1032999 Alexander Suburb | Goat | Goat | re-placed | 4 | 16 | 17 | 2 |
| 1032999 Alexander Suburb | Tomb Raider (Swordsman) | Tomb Raider Swordsman | re-placed | 4 | 16 | 26 | 19 |
| 1032999 Alexander Suburb | Tomb Raider (Axeman) | Tomb Raider Axeman | re-placed | 4 | 16 | 16 | 9 |
| 1032999 Alexander Suburb | Tomb Raider (Musketeer) | Tomb Raider Musketeer | re-placed | 4 | 16 | 22 | 14 |
| 1033999 Tripoli Suburb | Jackal | Jackal | re-placed | 4 | 8 | 8 | 2 |
| 1033999 Tripoli Suburb | Coyote | Coyote | re-placed | 4 | 14 | 14 | 4 |
| 1033999 Tripoli Suburb | Wild wolf | Wild Wolf | re-placed | 4 | 10 | 10 | 4 |
| 1034999 Algiers Suburb | Jackal | Jackal | re-placed | 4 | 13 | 13 | 1 |
| 1034999 Algiers Suburb | Coyote | Coyote | re-placed | 4 | 10 | 10 | 3 |
| 1034999 Algiers Suburb | Wild wolf | Wild Wolf | re-placed | 4 | 12 | 12 | 1 |
| 1036999 Madeira Suburb | Wild Boar | Wild Boar | re-placed | 4 | 4 | 3 | 2 |
| 1036999 Madeira Suburb | Killer bee | Killer Bee | re-placed | 4 | 4 | 3 | 1 |
| 1037999 Las Palmas Suburb | Jackal | Jackal | re-placed | 4 | 7 | 7 | 3 |
| 1037999 Las Palmas Suburb | Coyote | Coyote | re-placed | 4 | 5 | 5 | 3 |
| 1037999 Las Palmas Suburb | Wild wolf | Wild Wolf | re-placed | 4 | 8 | 8 | 2 |
| 1043999 Mogadishu Suburb | Jackal | Jackal | copied from 100126 (1012999) | 0 | 10 | 10 | 5 |
| 1043999 Mogadishu Suburb | Coyote | Coyote | copied from 100130 (1012999) | 0 | 4 | 4 | 3 |
| 1043999 Mogadishu Suburb | Wild wolf | Wild Wolf | copied from 100134 (1012999) | 0 | 7 | 7 | 5 |
| 1047999 Basra Suburb | Spearman Goblin | Goblin Spearman | re-placed | 4 | 16 | 18 | 8 |
| 1047999 Basra Suburb | Jungle Goblin | Jungle Goblin | re-placed | 4 | 16 | 16 | 9 |
| 1047999 Basra Suburb | Dart Goblin | Dart Goblin | re-placed | 4 | 16 | 18 | 8 |
| 1048999 Bombay Suburb | Jackal | Jackal | copied from 100126 (1012999) | 0 | 3 | 3 | 1 |
| 1048999 Bombay Suburb | Coyote | Coyote | copied from 100130 (1012999) | 0 | 1 | 1 | 1 |
| 1048999 Bombay Suburb | Wild Boar | Wild Boar | copied from 100026 (1004999) | 0 | 5 | 5 | 1 |
| 1048999 Bombay Suburb | Syren Queen | Syren Queen | new species | 0 | 1 | 1 | 1 |
| 1048999 Bombay Suburb | Phantom | Phantom | copied from 100509 (1048020) | 0 | 4 | 4 | 2 |
| 1048999 Bombay Suburb | Hedgehog | Hedgehog | copied from 100208 (1026999) | 0 | 5 | 5 | 1 |
| 1048999 Bombay Suburb | Tomb Raider (Swordsman) | Tomb Raider Swordsman | re-placed | 4 | 5 | 5 | 1 |
| 1051999 Semarang Suburb | Poisonous scorpion | Poisonous Scorpion | re-placed | 4 | 4 | 2 | 2 |
| 1056020 Shogun's Residence | Mountain Samurai | Mountain Samurai | re-placed | 4 | 6 | 6 | 1 |
| 1056020 Shogun's Residence | Forest Samurai | Forest Samurai | re-placed | 4 | 4 | 1 | 1 |
| 1501001 Sardinia | Jackal | Jackal | copied from 100126 (1012999) | 0 | 11 | 11 | 6 |
| 1501001 Sardinia | Coyote | Coyote | copied from 100130 (1012999) | 0 | 12 | 12 | 5 |
| 1501001 Sardinia | Wild wolf | Wild Wolf | copied from 100134 (1012999) | 0 | 16 | 16 | 5 |
| 1501001 Sardinia | Bullfrog | Bull Frog | re-placed | 4 | 4 | 4 | 1 |
| 1501001 Sardinia | Toad | Toad | re-placed | 4 | 4 | 1 | 1 |
| 1501001 Sardinia | Poisonous Frog | Poisonous Frog | re-placed | 4 | 4 | 4 | 1 |
| 1502001 Thassos Island | Jackal | Jackal | re-placed | 4 | 16 | 23 | 3 |
| 1502001 Thassos Island | Coyote | Coyote | re-placed | 4 | 16 | 19 | 2 |
| 1502001 Thassos Island | Wild wolf | Wild Wolf | re-placed | 4 | 15 | 15 | 3 |
| 1502001 Thassos Island | Abdallah | Abdallah | new species | 0 | 1 | 1 | 1 |
| 1506001 Cyprus Island | Jackal | Jackal | re-placed | 4 | 14 | 14 | 2 |
| 1506001 Cyprus Island | Coyote | Coyote | re-placed | 4 | 11 | 11 | 3 |
| 1506001 Cyprus Island | Wild wolf | Wild Wolf | re-placed | 4 | 9 | 9 | 3 |
| 1507001 Lemnos Isle | Jackal | Jackal | re-placed | 4 | 16 | 17 | 7 |
| 1507001 Lemnos Isle | Coyote | Coyote | re-placed | 4 | 13 | 13 | 6 |
| 1507001 Lemnos Isle | Wild wolf | Wild Wolf | re-placed | 4 | 13 | 13 | 8 |
| 1508001 Sicily Island Inland | Wild Boar | Wild Boar | re-placed | 4 | 16 | 52 | 15 |
| 1508001 Sicily Island Inland | Killer bee | Killer Bee | re-placed | 4 | 16 | 37 | 10 |
| 1508001 Sicily Island Inland | Poison stinger | Poison Stinger | re-placed | 4 | 16 | 44 | 9 |
| 1508011 Mallorca Inland | Grizzly Bear | Grizzly Bear | re-placed | 4 | 4 | 1 | 1 |
| 1508011 Mallorca Inland | Black Bear | Black Bear | re-placed | 4 | 4 | 1 | 1 |
| 1509001 Faial Inland | Lizard | Lizard | re-placed | 4 | 7 | 7 | 4 |
| 1509001 Faial Inland | Poisonous scorpion | Poisonous Scorpion | re-placed | 4 | 6 | 6 | 2 |
| 1509001 Faial Inland | Dead skin Spider | Dead Skin Spider | re-placed | 4 | 12 | 12 | 2 |
| 1509011 Santa Maria Island | Yellow Stone Golem | Yellow Stone Golem | re-placed | 4 | 10 | 10 | 6 |
| 1509011 Santa Maria Island | Green Stone Golem | Green Stone Golem | re-placed | 4 | 13 | 13 | 6 |
| 1509011 Santa Maria Island | Giant | Giant | re-placed | 4 | 16 | 32 | 4 |
| 1509011 Santa Maria Island | Herculean Sea Serpent | Herculean Sea Serpent | re-placed | 4 | 14 | 14 | 2 |
| 1509011 Santa Maria Island | Armored Sea Serpent | Armoured Sea Serpent | re-placed | 4 | 16 | 19 | 5 |
| 1509011 Santa Maria Island | Swift Sea Serpent | Swift Sea Serpent | re-placed | 4 | 12 | 12 | 6 |
| 1509011 Santa Maria Island | Giant sea Serpent | Giant sea Serpent | new species | 0 | 4 | 4 | 3 |
| 1001999 Oslo Suburb |  | Viking Swordsman | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1001999 Oslo Suburb |  | Viking Gunner | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1001999 Oslo Suburb |  | Viking Axeman | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1003999 Hamburg Suburb |  | Viking Swordsman | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1003999 Hamburg Suburb |  | Viking Gunner | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1003999 Hamburg Suburb |  | Viking Axeman | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1004999 Reykjavik Suburb |  | Killer Bee | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1004999 Reykjavik Suburb |  | Poison Stinger | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1004999 Reykjavik Suburb |  | Skeletal Swordsman | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1004999 Reykjavik Suburb |  | Skeletal Axeman | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1004999 Reykjavik Suburb |  | Viking Swordsman | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1004999 Reykjavik Suburb |  | Viking Gunner | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1004999 Reykjavik Suburb |  | Viking Axeman | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1007999 London Suburb |  | Viking Swordsman | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1007999 London Suburb |  | Viking Gunner | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1007999 London Suburb |  | Viking Axeman | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1011999 Lisbon Suburb |  | Bull Frog | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1011999 Lisbon Suburb |  | Poisonous Frog | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1011999 Lisbon Suburb |  | Tomb Raider Axeman | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1011999 Lisbon Suburb |  | Tomb Raider Musketeer | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1011999 Lisbon Suburb |  | Brown Bear | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1011999 Lisbon Suburb |  | Black Bear | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1026999 Istanbul Suburb |  | Scarecrow | kept: not seen by BBO | 3 | 3 | 0 | 0 |
| 1030999 Beirut Suburb |  | Scarecrow | kept: not seen by BBO | 3 | 3 | 0 | 0 |
| 1032002 Alexander Port |  | Turtle | kept: not seen by BBO | 8 | 8 | 0 | 0 |
| 1032999 Alexander Suburb |  | Scarecrow | kept: not seen by BBO | 3 | 3 | 0 | 0 |
| 1033999 Tripoli Suburb |  | Scarecrow | kept: not seen by BBO | 3 | 3 | 0 | 0 |
| 1035999 Stockholm Suburb |  | Viking Swordsman | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1035999 Stockholm Suburb |  | Viking Gunner | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1035999 Stockholm Suburb |  | Viking Axeman | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1036999 Madeira Suburb |  | Poison Stinger | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1056020 Shogun's Residence |  | Wind Samurai | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1501001 Sardinia |  | Green Frog | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1509001 Faial Inland |  | Cave Lizard | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1509001 Faial Inland |  | Poisonous Lizard | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1509001 Faial Inland |  | Single Arm Skeleton | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1509001 Faial Inland |  | Dry Skeleton | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1509001 Faial Inland |  | Giant Tarantula | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1509001 Faial Inland |  | Poisonous Tarantula | kept: not seen by BBO | 4 | 4 | 0 | 0 |
| 1011999 Lisbon Suburb |  | Tomb Raider | kept: not seen by BBO | 4 | 4 | 0 | 0 |

### BBO species not placed

| Scene | BBO name | Key | Why |
|---|---|---|---|
| 1001014 Possedonia | Possedonia Guard | jinwei2009 | no 0.70 land scene |
| 1001075 Havana | Turtle | IDName00005012 | no 0.70 land scene |
| 1001075 Havana | Crab | IDName00005066 | no 0.70 land scene |
| 1001081 Lima Port | Crab | IDName00005066 | no 0.70 land scene |
| 1001999 Oslo Suburb | Viking Pirate Axeman | FightNpc00771 | BBO-only name (no 0.70 namelist key FightNpc00771) |
| 1001999 Oslo Suburb | Viking | IDName00005084 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1001999 Oslo Suburb | Viking Lord | IDName00005085 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1003999 Hamburg Suburb | Viking Pirate Axeman | FightNpc00771 | BBO-only name (no 0.70 namelist key FightNpc00771) |
| 1003999 Hamburg Suburb | Viking | IDName00005084 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1003999 Hamburg Suburb | Viking Lord | IDName00005085 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1003999 Hamburg Suburb | Big mouse | IDName00005115 | no level in the BBO record |
| 1004999 Reykjavik Suburb | Skeletal Knight | IDName00002222 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1004999 Reykjavik Suburb | Pirate King | IDName00005083 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1004999 Reykjavik Suburb | Viking | IDName00005084 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1007999 London Suburb | Viking Pirate Axeman | FightNpc00771 | BBO-only name (no 0.70 namelist key FightNpc00771) |
| 1007999 London Suburb | Viking | IDName00005084 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1007999 London Suburb | Viking Lord | IDName00005085 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1011999 Lisbon Suburb | Wolf Lord | IDName00002179 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1011999 Lisbon Suburb | Tomb Raider Leader | IDName00005079 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1012001 Seville City | Immortal Phoenix | NewPet045 | BBO-only name (no 0.70 namelist key NewPet045) |
| 1012999 Seville Suburb | Wolf Lord | IDName00002179 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1018002 Genoa Port | Spirit Tiger | NewPet026 | BBO-only name (no 0.70 namelist key NewPet026) |
| 1018999 Genoa Suburb | Wolf Lord | IDName00002179 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1022999 Venice Suburb | Wolf Lord | IDName00002179 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1024002 Athens Port | Turtle | IDName00005012 | hand-made scene (data/game/monsters.json) |
| 1024002 Athens Port | Crab | IDName00005066 | hand-made scene (data/game/monsters.json) |
| 1024002 Athens Port | WUXU Beast | NewPet049 | hand-made scene (data/game/monsters.json) |
| 1024999 Athens Suburb | Bellwether | IDName00002174 | hand-made scene (data/game/monsters.json) |
| 1024999 Athens Suburb | Reindeer | IDName00002175 | hand-made scene (data/game/monsters.json) |
| 1024999 Athens Suburb | Hedgehog | IDName00002392 | hand-made scene (data/game/monsters.json) |
| 1024999 Athens Suburb | Hares | IDName00005067 | hand-made scene (data/game/monsters.json) |
| 1024999 Athens Suburb | Pheasant | IDName00005068 | hand-made scene (data/game/monsters.json) |
| 1024999 Athens Suburb | Red Fox | IDName00005069 | hand-made scene (data/game/monsters.json) |
| 1024999 Athens Suburb | Goat | IDName00005071 | hand-made scene (data/game/monsters.json) |
| 1024999 Athens Suburb | Depressed Poet | IDName00005073 | hand-made scene (data/game/monsters.json) |
| 1026999 Istanbul Suburb | Mad Blacksmith | IDName00005072 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1030999 Beirut Suburb | Greedy Merchant | IDName00005074 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1032021 Pyramid Passage | Bewitch Mummy | IDName00002191 | no level in the BBO record |
| 1032022 Pyramid Top Level | Bewitch Mummy | IDName00002191 | no level in the BBO record |
| 1032022 Pyramid Top Level | Stinky Mummy | IDName00002192 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1032022 Pyramid Top Level | Anubis | IDName00002193 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1032999 Alexander Suburb | Evil Alchemist | IDName00005075 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1032999 Alexander Suburb | Tomb Raider Leader | IDName00005079 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1033999 Tripoli Suburb | Wolf Lord | IDName00002179 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1034999 Algiers Suburb | Wolf Lord | IDName00002179 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1035999 Stockholm Suburb | Viking Pirate Axeman | FightNpc00771 | BBO-only name (no 0.70 namelist key FightNpc00771) |
| 1035999 Stockholm Suburb | Pirate | FightNpc05001 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1035999 Stockholm Suburb | Viking | IDName00005084 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1035999 Stockholm Suburb | Viking Lord | IDName00005085 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1037999 Las Palmas Suburb | Wolf Lord | IDName00002179 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1043999 Mogadishu Suburb | Wolf Lord | IDName00002179 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1047999 Basra Suburb | Poison Dart Goblin | IDName00005093 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1051999 Semarang Suburb | Dragon Lizard | IDName00002210 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1056020 Shogun's Residence | Demon Samurai | IDName00005099 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1501001 Sardinia | Wolf Lord | IDName00002179 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1502001 Thassos Island | Wolf Lord | IDName00002179 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1505002 Crete Dock | Pirate | FightNpc05001 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1505999 Crete Inland | Pirate Swordsman | IDName00005080 | Crete Inland: our pirate packs cover the whole island on purpose (WorldDensityTests); BBO's sit in a 257 x 128 m band |
| 1505999 Crete Inland | Pirate Saberer | IDName00005081 | Crete Inland: our pirate packs cover the whole island on purpose (WorldDensityTests); BBO's sit in a 257 x 128 m band |
| 1505999 Crete Inland | Pirate Sharp Shooter | IDName00005082 | Crete Inland: our pirate packs cover the whole island on purpose (WorldDensityTests); BBO's sit in a 257 x 128 m band |
| 1505999 Crete Inland | Pirate King | IDName00005083 | Crete Inland: our pirate packs cover the whole island on purpose (WorldDensityTests); BBO's sit in a 257 x 128 m band |
| 1506001 Cyprus Island | Wolf Lord | IDName00002179 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1506001 Cyprus Island | Vicious Wolf | NS_Mcanbyl | BBO-only name (no 0.70 namelist key NS_Mcanbyl) |
| 1507001 Lemnos Isle | Wolf Lord | IDName00002179 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1508001 Sicily Island Inland | Queen bee | IDName00002183 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1509011 Santa Maria Island | Giant Lord | IDName00002227 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1509011 Santa Maria Island | King Sea Serpent | IDName00002232 | ours is a boss, elite or pack leader (placed by its own rule; kept) |
| 1521001 Tortue City | Pirate Teddy boy | npc52127 | no level in the BBO record |
| 1521001 Tortue City | Pirate Teddy girl | npc52128 | no level in the BBO record |

### HP: BBO against ours

| Monster | Level | Ours | Kind | BBO MaxHP | BBO / 2 | BBO / ours |
|---|---|---|---|---|---|---|
| Crab | 0 | 20 | documented 0.70 (kept) | 40 | 20 | 2 |
| Turtle | 0 | 20 | documented 0.70 (kept) | 40 | 20 | 2 |
| Hare | 0 | 20 | documented 0.70 (kept) | 40 | 20 | 2 |
| Hedgehog | 0 | 20 | documented 0.70 (kept) | 40 | 20 | 2 |
| Pheasant | 1 | 35 | documented 0.70 (kept) | 70 | 35 | 2 |
| Red Fox | 1 | 45 | documented 0.70 (kept) | 90 | 45 | 2 |
| Bellwether | 10 | 50 | documented 0.70 (kept) | 100 | 50 | 2 |
| Reindeer | 10 | 35 | documented 0.70 (kept) | 70 | 35 | 2 |
| Mad Blacksmith | 10 | 145 | documented 0.70 (kept) | 1600 | 800 | 11.03 |
| Greedy Merchant | 10 | 145 | documented 0.70 (kept) | 1600 | 800 | 11.03 |
| Evil Alchemist | 10 | 205 | documented 0.70 (kept) | 1600 | 800 | 7.8 |
| Jackal | 15 | 90 | documented 0.70 (kept) | 180 | 90 | 2 |
| Coyote | 15 | 100 | documented 0.70 (kept) | 200 | 100 | 2 |
| Wild Wolf | 15 | 70 | documented 0.70 (kept) | 140 | 70 | 2 |
| Wolf Lord | 15 | 360 | documented 0.70 (kept) | 720 | 360 | 2 |
| Wild Boar | 20 | 100 | documented 0.70 (kept) | 2000 | 1000 | 20 |
| Killer Bee | 20 | 115 | documented 0.70 (kept) | 2600 | 1300 | 22.61 |
| Poison Stinger | 20 | 85 | documented 0.70 (kept) | 2970 | 1485 | 34.94 |
| Queen Bee | 20 | 335 | documented 0.70 (kept) | 6670 | 3335 | 19.91 |
| Bull Frog | 23 | 160 | documented 0.70 (kept) | 2900 | 1450 | 18.12 |
| Toad | 23 | 180 | documented 0.70 (kept) | 3060 | 1530 | 17 |
| Poisonous Frog | 23 | 135 | documented 0.70 (kept) | 3170 | 1585 | 23.48 |
| Tomb Raider Swordsman | 26 | 190 | documented 0.70 (kept) | 2880 | 1440 | 15.16 |
| Tomb Raider Axeman | 26 | 215 | documented 0.70 (kept) | 2430 | 1215 | 11.3 |
| Tomb Raider Musketeer | 26 | 160 | documented 0.70 (kept) | 2320 | 1160 | 14.5 |
| Tomb Raider Leader | 26 | 760 | documented 0.70 (kept) | 4520 | 2260 | 5.95 |
| Giant Arm Mummy | 29 | 255 | documented 0.70 (kept) | 2410 | 1205 | 9.45 |
| Dry Mummy | 29 | 190 | documented 0.70 (kept) | 2450 | 1225 | 12.89 |
| Stinky Mummy | 29 | 1035 | documented 0.70 (kept) | 3070 | 1535 | 2.97 |
| Anubis | 29 | 2070 | documented 0.70 (kept) | 6140 | 3070 | 2.97 |
| Grizzly Bear | 32 | 335 | documented 0.70 (kept) | 670 | 335 | 2 |
| Black Bear | 32 | 280 | documented 0.70 (kept) | 560 | 280 | 2 |
| Lizard | 41 | 610 | documented 0.70 (kept) | 1220 | 610 | 2 |
| Dragon Lizard | 41 | 4000 | documented 0.70 (kept) | 8000 | 4000 | 2 |
| Pirate Swordsman | 44 | 695 | documented 0.70 (kept) | 1390 | 695 | 2 |
| Pirate Saberer | 44 | 740 | documented 0.70 (kept) | 1480 | 740 | 2 |
| Pirate Sharp Shooter | 44 | 580 | documented 0.70 (kept) | 1160 | 580 | 2 |
| Pirate King | 44 | 2740 | documented 0.70 (kept) | 5480 | 2740 | 2 |
| Poisonous Scorpion | 47 | 790 | documented 0.70 (kept) | 1580 | 790 | 2 |
| Dead Skin Spider | 50 | 795 | documented 0.70 (kept) | 1590 | 795 | 2 |
| Skeletal Archer | 53 | 875 | documented 0.70 (kept) | 1750 | 875 | 2 |
| Skeletal Knight | 53 | 4190 | documented 0.70 (kept) | 8380 | 4190 | 2 |
| Yellow Stone Golem | 56 | 1160 | documented 0.70 (kept) | 4160 | 2080 | 3.59 |
| Green Stone Golem | 56 | 1185 | documented 0.70 (kept) | 4690 | 2345 | 3.96 |
| Giant | 56 | 985 | documented 0.70 (kept) | 3970 | 1985 | 4.03 |
| Giant Lord | 56 | 3885 | documented 0.70 (kept) | 7336 | 3668 | 1.89 |
| Herculean Sea Serpent | 59 | 1280 | documented 0.70 (kept) | 2360 | 1180 | 1.84 |
| Armoured Sea Serpent | 59 | 1310 | documented 0.70 (kept) | 2620 | 1310 | 2 |
| Swift Sea Serpent | 59 | 1090 | documented 0.70 (kept) | 2180 | 1090 | 2 |
| King Sea Serpent | 59 | 8580 | documented 0.70 (kept) | 13380 | 6690 | 1.56 |
| Viking Lord | 62 | 6360 | documented 0.70 (kept) | 11360 | 5680 | 1.79 |
| Goblin Spearman | 71 | 2400 | documented 0.70 (kept) | 4800 | 2400 | 2 |
| Jungle Goblin | 71 | 2335 | documented 0.70 (kept) | 4670 | 2335 | 2 |
| Dart Goblin | 71 | 2050 | documented 0.70 (kept) | 3050 | 1525 | 1.49 |
| Poison Dart Goblin | 71 | 9405 | documented 0.70 (kept) | 9405 | 4703 | 1 |
| Phantom | 80 | 2475 | documented 0.70 (kept) | 4950 | 2475 | 2 |
| Mountain Samurai | 89 | 4030 | documented 0.70 (kept) | 4030 | 2015 | 1 |
| Forest Samurai | 89 | 3645 | documented 0.70 (kept) | 3645 | 1823 | 1 |
| Demon Samurai | 89 | 15724 | documented 0.70 (kept) | 15724 | 7862 | 1 |
| Reykjavik Monster | 20 | 124 | estimate kept: BBO / 2 more than 3x off | 2500 | 1250 | 20.16 |

### NPCs changed or checked (npc, zone, pos, model, action)

| NPC | Key | Zone | BBO pos (x, z) | Model | Action |
|---|---|---|---|---|---|
| Ahepdo | IDName00005215 | 1001001 Oslo City | -89.4, 59 | 3201011 | kept: ours is sourced, BBO 20.2 m off, model (29217) |
| Colonial Minister | NPC00141 | 1001001 Oslo City | -216, 121.1 | 3201014 | facing, model 3324045 not taken (no 0.70 portrait) (28009) |
| Harold | IDName00005222 | 1001001 Oslo City | -212.2, 113.4 | 3201001 | facing, model (29249) |
| Philhouse | IDName00005224 | 1001001 Oslo City | -27.1, 98.5 | 3201012 | facing kept: BBO's faces our geometry (28191) |
| Clark | IDName00005237 | 1003001 Hamburg City | 48.2, 37.5 | 3201050 | facing, model (29187) |
| Colonial Minister | NPC00340 | 1003001 Hamburg City | 56.3, -197.8 | 3201017 | facing, model 3324045 not taken (no 0.70 portrait) (28010) |
| Voller | IDName00005233 | 1003001 Hamburg City | 9.7, 10.1 | 3201016 | facing, model (29212) |
| Wiltnam | IDName00005232 | 1003001 Hamburg City | -13, -110.2 | 3201100 | facing, model (29199) |
| Orwell | IDName00005249 | 1003999 Hamburg Suburb | -168.8, 158.2 | 3201005 | facing, model (29189) |
| Colonial Minister | NPC00740 | 1007001 London City | 16.1, -135 | 3201043 | facing, model 3324045 not taken (no 0.70 portrait) (28011) |
| Drake | IDName00005168 | 1007001 London City | 27.1, -69.2 | 3201033 | kept: ours is sourced, BBO 6.7 m off, model (29207) |
| Edward | IDName00005264 | 1007001 London City | 26.8, -134 | 3201036 | facing, model (29201) |
| Elizabeth | IDName00005272 | 1007001 London City | 21.3, -136.8 | 3205008 | facing, model (29239) |
| Jone | IDName00005265 | 1007001 London City | 15.1, -131.1 | 3201040 | facing, model (29200) |
| Shakespeare | IDName00005266 | 1007001 London City | 20.8, -4.7 | 3201035 | facing, model (29170) |
| Smith | IDName00005268 | 1007001 London City | 67.8, -126.1 | 3201045 | kept: ours is sourced, BBO 9.8 m off, model (29218) |
| White | IDName00005267 | 1007001 London City | -1.1, -96.4 | 3201025 | kept: ours is sourced, BBO 6.5 m off, model (29169) |
| Ares Warrior Alliance Master | IDName00005228 | 1007002 London Dock | 71.5, -78.9 | 3206125 | facing kept: BBO's faces our geometry (20057) |
| Gira | IDName00005276 | 1007999 London Suburb | 97.7, 119.7 | 3201008 | kept: ours is sourced, BBO 25.9 m off, model (29238) |
| Coceres | IDName00005282 | 1008001 Amsterdam City | 45.3, -59.6 | 3201073 | moved 53.0 m, model (29248) |
| Colonial Minister | NPC00828 | 1008001 Amsterdam City | 64.8, -48.6 | 3201046 | facing, model 3324045 not taken (no 0.70 portrait) (28012) |
| Kuhne | IDName00005284 | 1008001 Amsterdam City | 69.7, -25.6 | 3201013 | kept: ours is sourced, BBO 7.7 m off, model (28067) |
| Abel | IDName00005287 | 1010001 Bordeaux City | 65.3, 68.8 | 3201033 | kept: ours is sourced, BBO 9.0 m off, model (29213) |
| Colonial Minister | NPC01038 | 1010001 Bordeaux City | 38.6, 40.1 | 3201071 | facing, model 3324045 not taken (no 0.70 portrait) (28013) |
| Cyrus | IDName00005291 | 1010001 Bordeaux City | 24, 30.5 | 3201073 | kept: ours is sourced, BBO 14.4 m off, model (29141) |
| Griux | IDName00005294 | 1010001 Bordeaux City | 23.8, 103.6 | 3201007 | kept: ours is sourced, BBO 10.9 m off, model (29144) |
| Legoff | IDName00005286 | 1010001 Bordeaux City | 58.5, 17.3 | 3201006 | kept: ours is sourced, BBO 17.3 m off, model (29139) |
| Lescaut | IDName00005297 | 1010001 Bordeaux City | 76.5, 103.9 | 3201057 | facing, model (29215) |
| Marengo | IDName00005288 | 1010001 Bordeaux City | 21.1, 70.5 | 3201012 | kept: ours is sourced, BBO 36.8 m off, model (29214) |
| Mary | IDName00005292 | 1010001 Bordeaux City | 12.9, 69.9 | 3201008 | kept: ours is sourced, BBO 16.9 m off, model (29145) |
| Morris | IDName00005289 | 1010001 Bordeaux City | 198.7, 2.6 | 3201016 | kept: ours is sourced, BBO 17.1 m off, model (29138) |
| Remond | IDName00005290 | 1010001 Bordeaux City | 154.5, 21.6 | 3201017 | kept: ours is sourced, BBO 21.8 m off, model (29143) |
| Colonial Minister | NPC01145 | 1011001 Lisbon City | -0.5, -16.7 | 3201022 | facing, model 3324045 not taken (no 0.70 portrait) (28014) |
| Icarus | IDName00005313 | 1011002 Lisbon Port | 32.2, -13.7 | 3201013 | facing, model (29231) |
| Lobo | IDName00005302 | 1011002 Lisbon Port | -22.9, -52.2 | 3201029 | facing, model (29227) |
| Arena Administrator | IDName00004989 | 1012001 Seville City | 41, -39.3 | 3202044 | facing, model (28008) |
| Colonial Minister | NPC01245 | 1012001 Seville City | 74.2, 53.8 | 3201002 | facing, model 3324045 not taken (no 0.70 portrait) (28015) |
| Gonzalezi | IDName00005319 | 1012001 Seville City | 3.7, 5.7 | 3201029 | facing, model (29220) |
| Priest | IDName00004948 | 1012001 Seville City | 48, 51.4 | 3201048 | facing kept: BBO's faces our geometry (20108) |
| Sarasti | IDName00005324 | 1012001 Seville City | 8.4, 119 | 3201076 | facing, model (29234) |
| Seville novice trainer | npc01241 | 1012001 Seville City | 90, 89.3 | 3201032 | facing, model (28101) |
| Docker | IDName00004936 | 1012002 Seville Port | 148.4, -20.1 | 3201016 | facing kept: BBO's faces our geometry (20111) |
| Alchemist | IDName00004963 | 1016001 Barcelona City | 106.8, 61.1 | 3201110 | facing kept: BBO's faces our geometry (20122) |
| Bank Clerk | IDName00004945 | 1016001 Barcelona City | 124.9, 81.6 | 3201063 | facing kept: BBO's faces our geometry (20118) |
| Blacksmith | IDName00004961 | 1016001 Barcelona City | 119.6, 75.1 | 3201005 | facing, model (20121) |
| Boucheron | IDName00005348 | 1016001 Barcelona City | 152.5, -34.4 | 3201047 | kept: ours is sourced, BBO 13.9 m off, model (29244) |
| Fayard | IDName00005353 | 1016001 Barcelona City | 18, 44.1 | 3201065 | kept: ours is sourced, BBO 27.1 m off, model (29245) |
| De Silva | IDName00005352 | 1016999 Barcelona Suburb | 41.5, 564.3 | 3201028 | kept: ours is sourced, BBO 26.7 m off, model (29233) |
| Alchemist | IDName00004963 | 1018001 Genoa City | 14.2, -15.7 | 3201110 | facing, model (20137) |
| Andrews | ZXTASKNPC002 | 1018001 Genoa City | -29, -13.8 | 3201046 | moved 83.6 m, model 3324246 not taken (no 0.70 portrait) (28060) |
| Festa | IDName00005363 | 1018001 Genoa City | 27, 8.2 | 3202001 | facing, model (29102) |
| Hayley | IDName00005367 | 1018001 Genoa City | -9.9, -19.4 | 3201018 | kept: ours is sourced, BBO 13.7 m off, model (29191) |
| Iberlain | IDName00005366 | 1018001 Genoa City | -27.3, -12.2 | 3201063 | facing, model (29228) |
| Jespo | IDName00005359 | 1018001 Genoa City | 80.8, 4.7 | 3201065 | kept: ours is sourced, BBO 5.4 m off, model (29211) |
| Robert | IDName00005167 | 1018001 Genoa City | -33.9, -0.7 | 3201023 | facing, model (29192) |
| Tyrano Bishop | IDName00005368 | 1018001 Genoa City | 48.7, 25.6 | 3201051 | kept: ours is sourced, BBO 10.1 m off, model (29171) |
| Maltese Defend Battle Envoy of Mobilization | haizhan2008 | 1018002 Genoa Port | 87.4, -48.7 | 3201011 | facing, model (28184) |
| Yacchini | IDName00005358 | 1018004 Genoa Tavern | 32.5, -12 | 3201012 | kept: ours is sourced, BBO 24.1 m off, model (28198) |
| Colonial Minister | NPC02233 | 1022001 Venice City | 52.9, -27.8 | 3201013 | facing, model 3324045 not taken (no 0.70 portrait) (28016) |
| Marshall | IDName00004978 | 1022001 Venice City | 32.3, -14.4 | 3201028 | kept: ours is sourced, BBO 14.9 m off, model (29203) |
| Massetto | IDName00005372 | 1022001 Venice City | -21.8, -24.7 | 3201017 | kept: ours is sourced, BBO 5.5 m off (29111) |
| The Western Mediterranean Merchant Alliance's Principal | xdzhNPC001 | 1022001 Venice City | 43.1, -24.8 | 3201014 | facing, model 3324045 not taken (no 0.70 portrait) (28185) |
| Alberto | IDName00005379 | 1022002 Venice Port | -25, 51.8 | 3201006 | facing, model (29204) |
| Aiolia | IDName00005391 | 1024001 Athens City | 66.8, -60.9 | 3201022 | facing 3150 kept (BBO 3050) (29133) |
| Colonial Minister | NPC02456 | 1024001 Athens City | 60.1, -60.9 | 3201014 | facing, model 3324045 not taken (no 0.70 portrait) (28017) |
| Pascal | pasika | 1024001 Athens City | 81.9, -55.3 | 3201032 | kept: ours is sourced, BBO 10.5 m off (29108) |
| Ursula | IDName00005394 | 1024001 Athens City | 31.4, -68.3 | 3201002 | moved 17.2 m, model (29197) |
| Adis | IDName00005386 | 1024002 Athens Port | 21.4, -38.7 | 3201017 | facing, model (29198) |
| Langer | IDName00005382 | 1024002 Athens Port | 5.4, -38.9 | 3201013 | moved 14.7 m (29004) |
| Points Exchanger | hdnpc018 | 1024002 Athens Port | 42.1, -59.6 | 3201071 | moved 26.9 m (28173) |
| Alexandria | IDName00000309 | 1024999 Athens Suburb | -102.4, 122.9 | 3201071 | facing, model (29208) |
| Grant | IDName00005383 | 1024999 Athens Suburb | 288.8, -128.7 | 3201012 | facing, model (29221) |
| Ambo | IDName00005410 | 1026001 Istanbul City | -48.7, 114.1 | 3202044 | facing, model (29190) |
| Betty | IDName00005409 | 1026001 Istanbul City | -8.2, 55.8 | 3202041 | facing, model (29236) |
| Colonial Minister | NPC02638 | 1026001 Istanbul City | 31.5, 51.7 | 3201017 | facing, model 3324045 not taken (no 0.70 portrait) (28018) |
| Maulvi | IDName00005406 | 1026001 Istanbul City | -14.1, 122 | 3202039 | kept: ours is sourced, BBO 12.3 m off, model (29168) |
| Mayeroff | IDName00005399 | 1026001 Istanbul City | -11, 170.8 | 3201014 | facing, model (29224) |
| Official | IDName00004947 | 1026001 Istanbul City | 30.2, 73.6 | 3202017 | facing kept: BBO's faces our geometry (20167) |
| Tailor | IDName00004962 | 1026001 Istanbul City | 17.3, 58.4 | 3201012 | facing, model (20160) |
| Toulson | IDName00004977 | 1026001 Istanbul City | 32.8, 46 | 3202017 | facing, model (29206) |
| Warehouse Manager | IDName00004946 | 1026001 Istanbul City | 14.3, 61.5 | 3202027 | facing kept: BBO's faces our geometry (20161) |
| Abba Bakery | IDName00005412 | 1026002 Istanbul Port | -76.2, 21.8 | 3202031 | facing, model (29195) |
| Mill | IDName00005411 | 1026002 Istanbul Port | -47.3, 32.3 | 3202003 | kept: ours is sourced, BBO 14.7 m off, model (29196) |
| Nathan | IDName00005408 | 1026999 Istanbul Suburb | 122.7, -124.6 | 3202038 | facing, model (29237) |
| Abdul | IDName00005425 | 1030001 Beirut City | 90.2, -31.3 | 3202001 | kept: ours is sourced, BBO 6.0 m off, model (29226) |
| Alkan | IDName00005419 | 1030001 Beirut City | 71.9, -37.8 | 3202038 | facing, model (29235) |
| Bera | IDName00004976 | 1030001 Beirut City | 71.9, 27.6 | 3202037 | kept: ours is sourced, BBO 20.1 m off, model (29205) |
| Blacksmith | IDName00004961 | 1030001 Beirut City | 47.3, 24 | 3202014 | facing kept: BBO's faces our geometry (20176) |
| Rustam | IDName00005422 | 1030001 Beirut City | 21.2, -2.9 | 3202042 | kept: ours is sourced, BBO 10.9 m off, model (29126) |
| Mahmoud | IDName00005440 | 1032001 Alexander City | 59.4, 49.6 | 3202003 | kept: ours is sourced, BBO 18.2 m off, model (29222) |
| Sabrina | IDName00005436 | 1032001 Alexander City | -24, -13.9 | 3202040 | facing, model (29223) |
| Blacksmith | IDName00004961 | 1033001 Tripoli City | -16.3, 41.8 | 3202014 | facing kept: BBO's faces our geometry, model (20207) |
| Colonial Minister | NPC03333 | 1033001 Tripoli City | 10.3, 48.4 | 3201043 | facing, model 3324045 not taken (no 0.70 portrait) (28019) |
| Mandin | IDName00005453 | 1033001 Tripoli City | 17.6, 45.4 | 3202042 | facing, model (29193) |
| Simbara | IDName00005446 | 1033001 Tripoli City | -18.6, 28 | 3201056 | facing, model (29194) |
| Trader | IDName00004953 | 1033001 Tripoli City | -0.9, 69.9 | 3212009 | facing, model (20208) |
| Blacksmith | IDName00004961 | 1034001 Algiers City | 47, 25.5 | 3201005 | facing kept: BBO's faces our geometry (20221) |
| Adventurer Alliance Master | IDName00005231 | 1034002 Algiers Dock | -32.8, -172.6 | 3206127 | facing, model (20235) |
| Fernandez | IDName00005332 | 1034004 Algiers Tavern | 29.1, -7.4 | 3202021 | facing, model (28251) |
| Colonial Minister | NPC03535 | 1035001 Stockholm City | 75.9, -71.9 | 3201046 | facing, model 3324045 not taken (no 0.70 portrait) (28020) |
| Goodall | IDName00005467 | 1035001 Stockholm City | -41.8, 9.6 | 3201002 | kept: ours is sourced, BBO 21.2 m off, model (29216) |
| Gustav | IDName00005468 | 1035001 Stockholm City | 76.3, -64.7 | 3201022 | facing, model (29246) |
| Stan | ZXTASKNPC001 | 1035001 Stockholm City | -37.7, -25.4 | 3201005 | moved 41.2 m, model (28058) |
| Tross | IDName00005466 | 1035999 Stockholm Suburb | 158.7, 53.1 | 3201016 | kept: ours is sourced, BBO 14.3 m off, model (28057) |
| Bukao | IDName00005477 | 1038002 Dakar Dock | 21.3, 70 | 3203009 | facing, model (29219) |
| Official | IDName00004947 | 1039002 Accra Port | 17, -52 | 3205011 | facing kept: BBO's faces our geometry (20295) |
| Skill Tutor | IDName00004944 | 1044002 Aden Port | -30.7, 24.8 | 3202005 | facing, model (20360) |
| Nalin | IDName00005506 | 1045002 Suez Port | 10.1, -27.9 | 3201003 | kept: ours is sourced, BBO 6.2 m off, model (29254) |
| Trader | IDName00004953 | 1046002 Muscat Port | 11.9, 21.2 | 3202009 | facing kept: BBO's faces our geometry (20382) |
| Hardy | NPC04724 | 1047002 Basra Port | 27.5, -255.6 | 3201013 | facing, model 3300047 not taken (no 0.70 portrait) (28112) |
| Hasan | IDName00005438 | 1047002 Basra Port | 81.4, -268.5 | 3202009 | kept: ours is sourced, BBO 6.6 m off, model (29241) |
| Meng Zhang | IDName00005511 | 1047002 Basra Port | 22.3, -267 | 3205034 | facing, model (29242) |
| Trader | IDName00004953 | 1047002 Basra Port | 19.1, -253.1 | 3202009 | facing kept: BBO's faces our geometry (20394) |
| Official | IDName00004947 | 1048002 Bombay Port | -27.9, -12.6 | 3205003 | kept: ours is sourced, BBO 10.0 m off (20405) |
| Randhawa | IDName00005513 | 1048002 Bombay Port | 20.1, 78.7 | 3203011 | kept: ours is sourced, BBO 7.9 m off, model (29240) |
| Trader | IDName00004953 | 1048002 Bombay Port | -104.5, 21.7 | 3205003 | kept: ours is sourced, BBO 5.7 m off (20406) |
| Larry | NPC04855 | 1048999 Bombay Suburb | -317.9, -173.1 | 3202030 | facing, model (28073) |
| Xuan Zhi | IDName00005515 | 1049002 Sri Lanka Port | 88.4, -385.3 | 3205023 | kept: ours is sourced, BBO 22.6 m off, model (29255) |
| Chen Wen Ting | IDName00005521 | 1050002 Malacca Port | -32, -17.9 | 3205018 | facing, model (29250) |
| Wang Er' ge | IDName00005523 | 1051002 Semarang Port | 59.5, -29.8 | 3205017 | facing, model (29243) |
| Shipyard Boss | IDName00004952 | 1052002 Tourane Port | -91.4, 153.6 | 3205002 | facing kept: BBO's faces our geometry (20451) |
| Adventurer Alliance Master | IDName00005231 | 1053002 Quanzhou Port | 109.7, 66.3 | 3205135 | kept: ours is sourced, BBO 135.3 m off (20470) |
| Ares Warrior Alliance Master | IDName00005228 | 1053002 Quanzhou Port | 97.3, 27.4 | 3205133 | kept: ours is sourced, BBO 70.8 m off (20469) |
| Docker | IDName00004936 | 1053002 Quanzhou Port | 129.5, 59.1 | 3205017 | kept: ours is sourced, BBO 153.2 m off (20461) |
| Guild Manager | IDName00004950 | 1053002 Quanzhou Port | 35.6, 58.1 | 3205028 | kept: ours is sourced, BBO 62.6 m off (20468) |
| Leeyee | NPC05332 | 1053002 Quanzhou Port | 39.8, 72.1 | 3205018 | kept: ours is sourced, BBO 85.2 m off (28219) |
| Master of Alliance | IDName00005230 | 1053002 Quanzhou Port | 65.1, -54.7 | 3205134 | kept: ours is sourced, BBO 109.5 m off (20471) |
| Merchant Guild Master | IDName00005229 | 1053002 Quanzhou Port | 37.8, 16 | 3205132 | kept: ours is sourced, BBO 35.7 m off (20472) |
| Shipyard Boss | IDName00004965 | 1053002 Quanzhou Port | 83.8, 27.8 | 3205016 | kept: ours is sourced, BBO 57.8 m off (20463) |
| Trader | IDName00004953 | 1053002 Quanzhou Port | 55.1, -12.2 | 3205018 | kept: ours is sourced, BBO 84.3 m off (20466) |
| Dan Wall | IDName00005535 | 1054001 Seoul Port | 397.4, -386.7 | 3206107 | facing, model (29188) |
| Skill Tutor | IDName00004944 | 1054001 Seoul Port | 354, -383.7 | 3207105 | facing, model (20475) |
| Warehouse Manager | IDName00004946 | 1054001 Seoul Port | 242.6, -380.4 | 3206105 | facing, model (20485) |
| Kouetu Hattori | IDName00005548 | 1055002 Nagasaki Dock | 18.3, -17.3 | 3205040 | kept: ours is sourced, BBO 12.0 m off, model (29252) |
| Skill Tutor | IDName00004944 | 1055002 Nagasaki Dock | 19.5, -5.7 | 3205043 | facing, model (20495) |
| Colonial Minister | NPC05630 | 1056002 Edo Dock | 14.7, 77.4 | 3201022 | facing, model 3324045 not taken (no 0.70 portrait) (28022) |
| Skill Tutor | IDName00004944 | 1056002 Edo Dock | -4.2, 148.8 | 3205043 | facing, model (20509) |
| Takahisa Tokugawa | IDName00005560 | 1056002 Edo Dock | 17.5, 70.3 | 3205038 | facing, model (29251) |
| William Adams | IDName00005558 | 1056002 Edo Dock | 0.3, 166.3 | 3201033 | kept: ours is sourced, BBO 9.0 m off, model (29180) |
| Adventurer Alliance Master | IDName00005231 | 1057002 Zhigu Port | -6, 43.1 | 3205135 | kept: ours is sourced, BBO 181.7 m off (20527) |
| Ares Warrior Alliance Master | IDName00005228 | 1057002 Zhigu Port | -17.5, 29.8 | 3205133 | kept: ours is sourced, BBO 184.5 m off (20526) |
| Docker | IDName00004936 | 1057002 Zhigu Port | 2.6, 120 | 3205017 | kept: ours is sourced, BBO 123.8 m off (20514) |
| Guild Manager | IDName00004950 | 1057002 Zhigu Port | 27.9, 9.5 | 3205028 | kept: ours is sourced, BBO 150.0 m off (20522) |
| Master of Alliance | IDName00005230 | 1057002 Zhigu Port | 18.7, -3.7 | 3205134 | kept: ours is sourced, BBO 149.8 m off (20524) |
| Merchant Guild Master | IDName00005229 | 1057002 Zhigu Port | 18.6, -1.5 | 3205132 | kept: ours is sourced, BBO 98.6 m off (20525) |
| Practice Field Administrator | IDName00005001 | 1057002 Zhigu Port | 19.4, -22.7 | 3205135 | kept: ours is sourced, BBO 147.0 m off (28228) |
| Shipyard Boss | npc53009 | 1057002 Zhigu Port | -44, 38.7 | 3205016 | kept: ours is sourced, BBO 130.4 m off (20516) |
| Skill Tutor | IDName00004944 | 1057002 Zhigu Port | 24.2, 66.9 | 3205026 | kept: ours is sourced, BBO 160.4 m off, model (20523) |
| Trader | IDName00004953 | 1057002 Zhigu Port | 22.2, 27.7 | 3205018 | kept: ours is sourced, BBO 168.3 m off (20519) |
| Warehouse Manager | IDName00004946 | 1057002 Zhigu Port | 11.9, 80.9 | 3205019 | kept: ours is sourced, BBO 29.7 m off (20521) |
| Docker | IDName00004936 | 1059001 Jejudo Village | 13.6, 84.9 | 3201016 | facing, model 3324015 not taken (no 0.70 portrait) (20537) |
| Docker | IDName00004936 | 1060001 Ulleung Village | 198.1, 46 | 3201016 | facing, model 3324015 not taken (no 0.70 portrait) (20541) |
| Adventurer Alliance Master | IDName00005231 | 1502001 Thassos Island | -1016.9, -1660.6 | 3206127 | facing, model (20545) |
| Crete Prophet | IDName00005592 | 1505001 Crete Bandit Camp | 28.1, -57.8 | 3202001 | facing kept: BBO's faces our geometry, model (29225) |
| Docker | IDName00004936 | 1505002 Crete Dock | 38.3, 17.7 | 3201016 | facing, model (28056) |
| Adventurer Alliance Master | IDName00005231 | 1506001 Cyprus Island | -335, 13.7 | 3207127 | facing, model (20550) |
| Adventurer Alliance Master | IDName00005231 | 1507001 Lemnos Isle | 33.2, -3.4 | 3207127 | facing, model (20551) |
| Adventurer Alliance Master | IDName00005231 | 1508002 Sicily Beach | 447.9, -433.5 | 3207127 | facing, model (20552) |
| Adventurer Alliance Master | IDName00005231 | 1509002 Faial Beach | -25, -7 | 3206127 | facing, model (20553) |
| Colonial Minister | NPC52112 | 1521001 Tortue City | 73.5, -8.6 | 3201013 | moved 122.8 m, model 3324045 not taken (no 0.70 portrait) (28024) |
| Pirate Leader Haman | npc52124 | 1521001 Tortue City | 57.7, -14.1 | 3201013 | moved 126.7 m, model 3324036 not taken (no 0.70 portrait) (28048) |
| Shipyard Boss | npc52102 | 1521001 Tortue City | -159.8, 7.5 | 3201020 | kept: ours is sourced, BBO 6.3 m off, model 3324023 not taken (no 0.70 portrait) (20555) |
| Trader | IDName00004953 | 1603001 Seward | -34.3, -47.6 | 3201064 | moved 35.3 m (28025) |
| Docker | IDName00004936 | 1603002 Cruz | -64.8, 246.7 | 3201016 | kept: ours is sourced, BBO 5.6 m off (20568) |
| Trader | IDName00004953 | 1603002 Cruz | -41.1, 132.2 | 3201064 | moved 112.1 m (28026) |
| Trader | IDName00004953 | 1603003 Salinas | -55, -86.6 | 3201064 | moved 20.5 m (28027) |
| Trader | IDName00004953 | 1603004 Magellan Supply Station | 38.4, 2.9 | 3201064 | moved 27.5 m (28028) |
| Trader | IDName00004953 | 1603011 San Francisco | 22.9, 25.9 | 3201064 | moved 47.5 m (28029) |
| Trader | IDName00004953 | 1603012 San Diego | 55.7, -49.1 | 3201064 | moved 45.3 m (28030) |

### NPCs BBO shows that we do not place there (listed, not added)

| NPC | Key | Zone (BBO pos x, z) | Model | Action |
|---|---|---|---|---|
| Abel | IDName00005287 | 1010001 (56.6, 66.3); 1010001 (48.6, 59.2) | 3201033 | listed: 0.70 name, no NPC of ours |
| Administrator of Master & Prentice System | IDName00013012 | 1012002 (124.8, -14.7); 1024002 (6.5, -46.6) | 3201006 | listed: 0.70 name, no NPC of ours |
| Administrator of Master & Prentice System | IDName00013012 | 1024001 (64.2, -22.0) | 3201071 | listed: 0.70 name, no NPC of ours |
| Adventurer Karkou | hdnpc019 | 1016001 (72.9, 65.8) | 3201023 | listed: 0.70 name, no NPC of ours |
| Ahepdo | IDName00005215 | 1001001 (-88.0, 76.5); 1001001 (-91.9, 64.6) | 3201011 | listed: 0.70 name, no NPC of ours |
| Akbar | ZXTASKNPC006 | 1048002 (-32.8, -3.0) | 3324290 | listed: 0.70 name, no NPC of ours |
| Albertus | IDName00005393 | 1024001 (10.0, -64.8) | 3201013 | listed: 0.70 name, no NPC of ours |
| Alibech | IDName00005373 | 1022001 (-16.4, 1.3) | 3201010 | listed: 0.70 name, no NPC of ours |
| Alliance Exchange Staff | Unionin001 | 1008001 (47.6, -3.1); 1010001 (59.3, 55.9); 1011001 (2.2, 13.1) +2 more | 3201021 | listed: 0.70 name, no NPC of ours |
| Andy | IDName00005248 | 1003001 (66.2, -172.7); 1003001 (53.7, -169.6); 1003001 (61.9, -169.1) | 3201063 | listed: 0.70 name, no NPC of ours |
| Anniversary Weapon and Clothes Charm Exchanger | zhouniannpc | 1012001 (63.0, 89.7) | 3201021 | listed: 0.70 name, no NPC of ours |
| Antique Collector | chuanzhinpc001 | 1016001 (69.4, 62.5) | 3206127 | listed: 0.70 name, no NPC of ours |
| Arm peddlery | npc52105 | 1521001 (-53.8, 53.0) | 3201056 | listed: 0.70 name, no NPC of ours |
| Babarosa II | IDName00005032 | 1505001 (78.2, -132.4) | 3205171 | listed: 0.70 name, no NPC of ours |
| Barbera | IDName00005362 | 1018999 (-153.9, -4.7) | 3201038 | listed: 0.70 name, no NPC of ours |
| Baruchel | IDName00005350 | 1016001 (73.4, 153.5) | 3201043 | listed: 0.70 name, no NPC of ours |
| Bera | IDName00004976 | 1030001 (76.8, 27.9) | 3202037 | listed: 0.70 name, no NPC of ours |
| Berriedora | IDName00005375 | 1022001 (55.6, -24.6) | 3201002 | listed: 0.70 name, no NPC of ours |
| Bill Fuller | IDName00005396 | 1026002 (-69.1, 2.0) | 3202022 | listed: 0.70 name, no NPC of ours |
| Black Market Dealer | IDName00004973 | 1504001 (-7.1, -54.9); 1505001 (132.8, -65.8) | 3201005 | listed: 0.70 name, no NPC of ours |
| Blackmarket merchant | npc52103 | 1521001 (-59.2, -2.8) | 3203007 | listed: 0.70 name, no NPC of ours |
| Boatman | IDName00005489 | 1040002 (8.5, -1.2) | 3205010 | listed: 0.70 name, no NPC of ours |
| Bogarde | IDName00005244 | 1003002 (-75.4, -47.6) | 3201044 | listed: 0.70 name, no NPC of ours |
| Booth | IDName00005277 | 1007999 (-157.2, -81.4) | 3201015 | listed: 0.70 name, no NPC of ours |
| Boupha | IDName00005361 | 1018004 (24.2, -17.5) | 3201023 | listed: 0.70 name, no NPC of ours |
| Bukao | IDName00005477 | 1038002 (24.8, 67.3) | 3203009 | listed: 0.70 name, no NPC of ours |
| Bull | IDName00005219 | 1001001 (-218.9, 126.1) | 3201022 | listed: 0.70 name, no NPC of ours |
| Captious Refiner | ZXTASKNPC005 | 1018002 (70.8, -140.3) | 3201018 | listed: 0.70 name, no NPC of ours |
| Cashbox consevator | npc52108 | 1521001 (-19.6, -20.8) | 3205083 | listed: 0.70 name, no NPC of ours |
| Celta | IDName00005472 | 1037002 (-49.5, -24.5); 1037002 (-30.1, -37.7) | 3202011 | listed: 0.70 name, no NPC of ours |
| Charm Exchanger | NAchangecoat | 1022001 (41.7, 0.1) | 3206125 | listed: 0.70 name, no NPC of ours |
| Cherun | IDName00005349 | 1016002 (97.2, 41.7) | 3201010 | listed: 0.70 name, no NPC of ours |
| Choitis | IDName00005471 | 1037999 (92.2, 256.1); 1037999 (79.2, 259.3); 1037999 (75.9, 248.5) | 3202012 | listed: 0.70 name, no NPC of ours |
| Church Manager | marry_scene_npc | 1007001 (53.4, -100.7) | 3324245 | listed: 0.70 name, no NPC of ours |
| Clooney | IDName00005400 | 1026001 (-39.7, 158.7) | 3202012 | listed: 0.70 name, no NPC of ours |
| Collecting field conservator | IDName_gnnpc022 | 1012002 (-42.4, 22.2); 1024002 (81.2, -46.7); 1041002 (29.7, -71.4) +1 more | 3201013 | listed: 0.70 name, no NPC of ours |
| Combat Event Teleporter | IDName_liesha001 | 1007002 (-63.9, -85.4); 1011002 (4.1, -5.0); 1024002 (-3.7, -36.7) +6 more | 3201043 | listed: 0.70 name, no NPC of ours |
| Combat Event Teleporter | IDName_liesha001 | 1057002 (-5.8, 22.7) | 3205124 | listed: 0.70 name, no NPC of ours |
| Conant | IDName00005473 | 1037001 (20.2, -22.5); 1037001 (23.3, -42.3) | 3202008 | listed: 0.70 name, no NPC of ours |
| Cuesmes | IDName00005470 | 1036001 (25.4, -25.8) | 3202043 | listed: 0.70 name, no NPC of ours |
| Cyrus | IDName00005291 | 1010001 (15.0, 35.1) | 3201073 | listed: 0.70 name, no NPC of ours |
| Daaztro | IDName00005357 | 1018001 (-1.8, 38.1) | 3201012 | listed: 0.70 name, no NPC of ours |
| Darter | IDName00005414 | 1030999 (-32.8, -142.4) | 3201055 | listed: 0.70 name, no NPC of ours |
| De Silva | IDName00005352 | 1016999 (53.6, 564.1) | 3201028 | listed: 0.70 name, no NPC of ours |
| Delacro | IDName00005429 | 1032002 (134.2, 63.5) | 3201013 | listed: 0.70 name, no NPC of ours |
| Dole | IDName00005336 | 1012999 (-31.6, -64.2) | 3201069 | listed: 0.70 name, no NPC of ours |
| Dong Dong | IDName00005563 | 1057002 (16.2, 20.7) | 3205033 | listed: 0.70 name, no NPC of ours |
| Drake | IDName00005168 | 1007001 (20.5, -69.3) | 3201033 | listed: 0.70 name, no NPC of ours |
| Drich | IDName00005242 | 1003001 (48.7, -194.9) | 3201022 | listed: 0.70 name, no NPC of ours |
| Dungeon Guards | IDName00005482 | 1038002 (-32.8, 90.6) | 3205009 | listed: 0.70 name, no NPC of ours |
| Dungeon Teleporter | jiheshi004 | 1048999 (-311.4, -173.4) | 3201064 | listed: 0.70 name, no NPC of ours |
| Dusio | IDName00005334 | 1012999 (-30.8, 122.0); 1012999 (-28.2, 114.9) | 3201006 | listed: 0.70 name, no NPC of ours |
| Dysseus | IDName00005442 | 1032001 (17.8, 53.2) | 3202043 | listed: 0.70 name, no NPC of ours |
| Elovskin | IDName00005341 | 1016001 (166.7, 68.3) | 3201012 | listed: 0.70 name, no NPC of ours |
| Eos | TASKFORLOVER2 | 1024001 (8.7, -63.5) | 3201004 | listed: 0.70 name, no NPC of ours |
| Eraldo | IDName00005312 | 1011002 (-9.2, -33.3) | 3201017 | listed: 0.70 name, no NPC of ours |
| Escalate | IDName00005369 | 1018999 (-123.9, -104.8) | 3201072 | listed: 0.70 name, no NPC of ours |
| Farhad | IDName00005449 | 1033001 (16.1, 5.6); 1033001 (25.6, -4.0); 1033001 (22.6, -8.3) | 3202031 | listed: 0.70 name, no NPC of ours |
| Farho | IDName00005335 | 1012999 (93.8, -37.1); 1012999 (79.8, -39.9) | 3201005 | listed: 0.70 name, no NPC of ours |
| Farmer | npc02477 | 1024999 (84.9, 224.8) | 3202023 | listed: 0.70 name, no NPC of ours |
| Fayard | IDName00005353 | 1016001 (4.1, 38.8); 1016001 (1.1, 35.9) | 3201065 | listed: 0.70 name, no NPC of ours |
| Feng'er | IDName00005565 | 1057002 (26.2, -13.9) | 3205032 | listed: 0.70 name, no NPC of ours |
| Fergus | IDName00005285 | 1008001 (69.9, -49.7) | 3201022 | listed: 0.70 name, no NPC of ours |
| Fernand | IDName00005476 | 1037001 (-101.8, -58.8) | 3202042 | listed: 0.70 name, no NPC of ours |
| Franco | IDName00005347 | 1016001 (102.0, 14.3); 1016001 (122.8, 12.7); 1016001 (112.2, 13.5) | 3201074 | listed: 0.70 name, no NPC of ours |
| Fransa | IDName00005311 | 1036001 (-27.5, -29.3) | 3202023 | listed: 0.70 name, no NPC of ours |
| Free Gear Giver | renewman001 | 1012001 (21.1, 24.5) | 3201071 | listed: 0.70 name, no NPC of ours |
| GMPractice area Administrator | IDName00005002 | 1012001 (33.8, -46.8) | 3205125 | listed: 0.70 name, no NPC of ours |
| General Li | IDName00005533 | 1054001 (363.2, -397.0); 1054001 (370.7, -394.9) | 3324042 | listed: 0.70 name, no NPC of ours |
| Gira | IDName00005276 | 1007999 (104.4, 120.9); 1007999 (81.7, 117.0); 1007999 (86.8, 117.8) | 3201008 | listed: 0.70 name, no NPC of ours |
| Glassanos | IDName00005370 | 1018002 (136.4, -79.7); 1018002 (137.7, -84.3) | 3201013 | listed: 0.70 name, no NPC of ours |
| Governer General | IDName00005295 | 1010001 (43.5, 35.7) | 3201036 | listed: 0.70 name, no NPC of ours |
| Greg | IDName00005211 | 1001002 (12.7, -173.7) | 3201058 | listed: 0.70 name, no NPC of ours |
| Guild Master | tasknpc2 | 1008001 (46.1, -6.8); 1010001 (39.2, 50.3); 1011001 (5.9, 11.0) +2 more | 3201043 | listed: 0.70 name, no NPC of ours |
| Hagar(Evaluation Master) | IDName00005236 | 1003001 (4.3, -151.9) | 3201072 | listed: 0.70 name, no NPC of ours |
| Hayley | IDName00005367 | 1018001 (-5.8, -23.2) | 3201018 | listed: 0.70 name, no NPC of ours |
| Henela | IDName00005499 | 1043002 (32.2, -24.0) | 3205014 | listed: 0.70 name, no NPC of ours |
| Henry Kim | goldnpc | 1603011 (24.8, -10.4) | 3201048 | listed: 0.70 name, no NPC of ours |
| Hideto Satou | IDName00005537 | 1054001 (303.1, -349.4) | 3205042 | listed: 0.70 name, no NPC of ours |
| Honey | IDName00005239 | 1003002 (-21.3, 21.3); 1003002 (-18.2, 15.7) | 3201002 | listed: 0.70 name, no NPC of ours |
| Ibn | IDName00005455 | 1034002 (-50.2, -179.4); 1034002 (-32.4, -173.6); 1034002 (-38.6, -184.0) | 3202008 | listed: 0.70 name, no NPC of ours |
| Identifiers | IDName00005322 | 1001014 (-8.4, -454.3); 1012001 (-6.2, 29.7) | 3201071 | listed: 0.70 name, no NPC of ours |
| Illien | IDName00005337 | 1016001 (77.5, 2.2) | 3201013 | listed: 0.70 name, no NPC of ours |
| Isol | IDName00005456 | 1034001 (79.9, -7.6); 1034001 (64.0, -37.0); 1034001 (68.1, -33.4) +2 more | 3202017 | listed: 0.70 name, no NPC of ours |
| Item Seller | IDName00004959 | 1001001 (-75.6, 17.0); 1003001 (22.9, -144.6); 1004001 (-54.7, -1.8) +4 more | 3201012 | listed: 0.70 name, no NPC of ours |
| Item Seller | IDName00004959 | 1038002 (-6.2, 81.1); 1039002 (-24.6, -55.2); 1040002 (-118.3, 2.3) +3 more | 3205012 | listed: 0.70 name, no NPC of ours |
| Item Seller | IDName00004959 | 1044002 (-36.6, 8.5); 1045002 (21.5, 19.9); 1046002 (-14.4, -1.7) +1 more | 3202008 | listed: 0.70 name, no NPC of ours |
| Item Seller | IDName00004959 | 1048002 (-29.7, 52.5); 1049002 (-94.2, -456.7); 1050002 (6.1, 8.3) +2 more | 3205001 | listed: 0.70 name, no NPC of ours |
| Item Seller | IDName00004959 | 1053002 (53.7, 19.0); 1057002 (-25.0, 23.0) | 3205020 | listed: 0.70 name, no NPC of ours |
| Item Seller | IDName00004959 | 1054001 (320.0, -385.9) | 3206102 | listed: 0.70 name, no NPC of ours |
| Item Seller | IDName00004959 | 1055002 (38.2, -25.2); 1056002 (10.5, 123.5) | 3205038 | listed: 0.70 name, no NPC of ours |
| Item Seller | npc52104 | 1521001 (-112.8, 17.3) | 3202015 | listed: 0.70 name, no NPC of ours |
| Item Seller | IDName00004959 | 1603001 (27.1, 4.7); 1603002 (-58.0, 84.0); 1603003 (1.8, -154.0) +1 more | 3205003 | listed: 0.70 name, no NPC of ours |
| Iza Katsura | IDName00005530 | 1053002 (76.4, -58.7) | 3205038 | listed: 0.70 name, no NPC of ours |
| Jalad | IDName00005450 | 1033001 (-0.7, 13.2); 1033001 (7.4, 15.1) | 3202008 | listed: 0.70 name, no NPC of ours |
| Jarolim | IDName00005384 | 1024999 (95.9, -37.2) | 3201003 | listed: 0.70 name, no NPC of ours |
| Jespo | IDName00005359 | 1018001 (85.6, 15.7) | 3201065 | listed: 0.70 name, no NPC of ours |
| Joseph | IDName00005395 | 1024001 (76.7, -31.6) | 3201014 | listed: 0.70 name, no NPC of ours |
| Kabulari | IDName00005531 | 1053002 (99.8, -8.1) | 3201062 | listed: 0.70 name, no NPC of ours |
| Kamino | IDName00005316 | 1011001 (-11.3, -25.2) | 3201005 | listed: 0.70 name, no NPC of ours |
| Kamino | IDName00005316 | 1036001 (11.0, -93.3) | 3202044 | listed: 0.70 name, no NPC of ours |
| Karin Kose | IDName00005463 | 1035001 (39.5, -63.6) | 3201032 | listed: 0.70 name, no NPC of ours |
| Kasem | IDName00005451 | 1033001 (-0.6, 64.3) | 3201053 | listed: 0.70 name, no NPC of ours |
| Kim Kwang Soo | IDName00005534 | 1054001 (308.5, -397.2) | 3205107 | listed: 0.70 name, no NPC of ours |
| Kmitt | NPC03924 | 1039002 (-49.1, -40.9) | 3205127 | listed: 0.70 name, no NPC of ours |
| Kouetu Hattori | IDName00005548 | 1055002 (13.0, -19.1) | 3205040 | listed: 0.70 name, no NPC of ours |
| Kovin | IDName00005301 | 1011001 (6.1, 3.7) | 3201031 | listed: 0.70 name, no NPC of ours |
| Kucci | IDName00005365 | 1018001 (40.4, -2.0); 1018001 (38.4, 3.0) | 3201003 | listed: 0.70 name, no NPC of ours |
| Land Battle (Single) Master | king_match_npc2 | 1011002 (-19.1, 2.3); 1024002 (-11.9, -53.9); 1041002 (-36.9, 65.1) +1 more | 3205127 | listed: 0.70 name, no NPC of ours |
| Leo | IDName00005314 | 1011001 (-15.5, 5.6) | 3201069 | listed: 0.70 name, no NPC of ours |
| Leo | IDName00005314 | 1036002 (-64.1, -38.7); 1036002 (-56.3, -28.1); 1036002 (-39.1, -33.0) +2 more | 3202003 | listed: 0.70 name, no NPC of ours |
| Li He | IDName00005542 | 1054001 (-7.4, -31.9) | 3324043 | listed: 0.70 name, no NPC of ours |
| Li Hu | IDName00005562 | 1057002 (13.6, 8.7) | 3205034 | listed: 0.70 name, no NPC of ours |
| Li Shi | IDName00005526 | 1053002 (51.5, 39.1) | 3205030 | listed: 0.70 name, no NPC of ours |
| Liquid medicine peddlery | npc52107 | 1521001 (3.3, -35.6) | 3202013 | listed: 0.70 name, no NPC of ours |
| Litter | IDName00005218 | 1001001 (-190.5, 90.7) | 3201023 | listed: 0.70 name, no NPC of ours |
| Loantini | IDName00005378 | 1022002 (-26.6, 99.8) | 3201016 | listed: 0.70 name, no NPC of ours |
| Logger | npc02476 | 1024999 (137.6, 1.7) | 3201014 | listed: 0.70 name, no NPC of ours |
| Lopez | IDName00005564 | 1057002 (14.6, 15.4) | 3201064 | listed: 0.70 name, no NPC of ours |
| Loricae peddlery | npc52106 | 1521001 (-120.5, 98.4) | 3203009 | listed: 0.70 name, no NPC of ours |
| Maltese Knightage Award Giver | mltnpc01 | 1018002 (97.6, -166.2) | 3201021 | listed: 0.70 name, no NPC of ours |
| Maroondah | IDName00005432 | 1032002 (118.7, 99.7) | 3201014 | listed: 0.70 name, no NPC of ours |
| Marshall | IDName00004978 | 1022001 (24.5, -14.0) | 3201028 | listed: 0.70 name, no NPC of ours |
| Mary | IDName00005292 | 1010001 (5.4, 70.1) | 3201008 | listed: 0.70 name, no NPC of ours |
| Maryanne | IDName00005240 | 1011999 (83.2, -17.8) | 3201061 | listed: 0.70 name, no NPC of ours |
| Massetto | IDName00005372 | 1022001 (-24.3, -19.7) | 3201017 | listed: 0.70 name, no NPC of ours |
| Material Exchange Staff | dhnpc1002 | 1012002 (-45.5, 28.8); 1057002 (17.4, -29.1) | 3201021 | listed: 0.70 name, no NPC of ours |
| Maulvi | IDName00005406 | 1026001 (-16.2, 116.5) | 3202039 | listed: 0.70 name, no NPC of ours |
| Maxime(Evaluation Master) | IDName00005254 | 1004001 (-11.3, -16.9) | 3201032 | listed: 0.70 name, no NPC of ours |
| Meng Zhang | IDName00005511 | 1047002 (27.5, -269.4) | 3205034 | listed: 0.70 name, no NPC of ours |
| Merchant's Alliance Flag | flag | 1008001 (-40.4, -18.9) | 3403999 | listed: 0.70 name, no NPC of ours |
| Merchant's Alliance Master | tasknpc1 | 1008001 (45.7, -8.2); 1010001 (41.3, 49.7); 1011001 (7.2, 12.1) +2 more | 3201043 | listed: 0.70 name, no NPC of ours |
| Merchant's Alliance Messenger | UnionInsNpc | 1001014 (14.8, -426.0); 1024001 (48.6, -52.6) | 3324045 | listed: 0.70 name, no NPC of ours |
| Merchant's Alliance Officer | War_UnionNpc | 1008001 (44.6, -15.2); 1010001 (56.0, 72.6); 1011001 (14.1, 23.7) +2 more | 3201012 | listed: 0.70 name, no NPC of ours |
| Miner | npc02475 | 1024999 (297.4, -65.2) | 3207126 | listed: 0.70 name, no NPC of ours |
| Moneylender | IDName00004967 | 1053002 (37.1, 2.9); 1057002 (1.3, 32.6) | 3205018 | listed: 0.70 name, no NPC of ours |
| Moneylender | IDName00004967 | 1054001 (289.7, -353.2); 1059001 (-13.5, -37.4); 1060001 (77.1, -232.6) | 3207102 | listed: 0.70 name, no NPC of ours |
| Moneylender | IDName00004967 | 1055002 (-21.8, -37.1); 1056002 (-15.3, 130.4) | 3205037 | listed: 0.70 name, no NPC of ours |
| Monk | IDName00004969 | 1055002 (30.2, -15.2); 1056002 (-9.7, 74.9) | 3205041 | listed: 0.70 name, no NPC of ours |
| Morioka Murakami | IDName00005553 | 1056002 (3.3, 50.8) | 3205037 | listed: 0.70 name, no NPC of ours |
| Muhammad | IDName00005405 | 1026001 (33.6, 86.0) | 3202007 | listed: 0.70 name, no NPC of ours |
| Municipal minister | IDName_Civicism | 1001001 (-218.3, 132.6); 1007001 (38.1, -133.3); 1016001 (122.7, 48.0) +8 more | 3201012 | listed: 0.70 name, no NPC of ours |
| Musa | IDName00005420 | 1030001 (64.6, -23.8); 1030001 (53.6, -23.6) | 3202023 | listed: 0.70 name, no NPC of ours |
| Mysterious Augur | ZXTASKNPC004 | 1039002 (-49.7, -17.6) | 3205012 | listed: 0.70 name, no NPC of ours |
| Najipu | IDName00005430 | 1032999 (-235.5, -316.9) | 3202021 | listed: 0.70 name, no NPC of ours |
| Nasia | IDName00005360 | 1018001 (-1.2, -7.0) | 3201026 | listed: 0.70 name, no NPC of ours |
| Nathea | IDName00005306 | 1011001 (-16.9, 24.4) | 3201039 | listed: 0.70 name, no NPC of ours |
| Nicholas | IDName00005273 | 1007002 (62.0, -57.4) | 3202009 | listed: 0.70 name, no NPC of ours |
| On You | IDName00005540 | 1054001 (342.0, -381.1) | 3205103 | listed: 0.70 name, no NPC of ours |
| Osite | IDName00005441 | 1032999 (-194.2, -339.7) | 3201005 | listed: 0.70 name, no NPC of ours |
| Paulino | IDName00005328 | 1012001 (69.1, 48.4) | 3201047 | listed: 0.70 name, no NPC of ours |
| Pet Merchant | petnpc01 | 1001014 (-55.0, -488.2); 1012001 (15.2, -76.2); 1024001 (39.8, -14.9) +2 more | 3201110 | listed: 0.70 name, no NPC of ours |
| Pirate Castellan Levassor | npc52125 | 1521001 (72.6, -3.6) | 3201093 | listed: 0.70 name, no NPC of ours |
| Pirate Treasure Chest | npc52109 | 1521001 (-20.2, -23.3) | 4000223 | listed: 0.70 name, no NPC of ours |
| Placeman | IDName00004968 | 1053002 (55.8, -39.4); 1057002 (0.2, 24.3) | 3205027 | listed: 0.70 name, no NPC of ours |
| Placeman | IDName00004968 | 1054001 (194.7, -376.8) | 3205104 | listed: 0.70 name, no NPC of ours |
| Placeman | IDName00004968 | 1055002 (-10.7, -34.2); 1056002 (-26.8, 161.4) | 3205037 | listed: 0.70 name, no NPC of ours |
| Point Card Conductor | IDName00013023 | 1012002 (113.3, -50.9); 1024002 (37.9, -32.3); 1041002 (-16.2, 47.2) +1 more | 3201071 | listed: 0.70 name, no NPC of ours |
| Ralphalie | IDName00005355 | 1018002 (76.5, -60.0) | 3201003 | listed: 0.70 name, no NPC of ours |
| Rank Reward Staff | luckyboy | 1012002 (-33.5, 33.5) | 3201043 | listed: 0.70 name, no NPC of ours |
| Remond | IDName00005290 | 1010001 (165.0, 23.5) | 3201017 | listed: 0.70 name, no NPC of ours |
| Rodetzky | IDName00005474 | 1037001 (54.3, -48.4) | 3202020 | listed: 0.70 name, no NPC of ours |
| Rosas | IDName00005346 | 1016999 (-33.6, 623.2) | 3201014 | listed: 0.70 name, no NPC of ours |
| Rosman | IDName00005210 | 1001002 (-26.5, -65.0); 1001002 (-15.0, -69.7); 1001002 (2.8, -67.9) | 3201043 | listed: 0.70 name, no NPC of ours |
| Rossi | IDName00005356 | 1018001 (33.7, 23.5) | 3201025 | listed: 0.70 name, no NPC of ours |
| Ruan Zhen Hao | IDName00005525 | 1052002 (-4.6, 90.0) | 3205028 | listed: 0.70 name, no NPC of ours |
| Rustam | IDName00005422 | 1030001 (21.6, -7.0); 1030001 (22.3, 6.1) | 3202042 | listed: 0.70 name, no NPC of ours |
| Rustico | IDName00005374 | 1022001 (11.0, -52.0) | 3201017 | listed: 0.70 name, no NPC of ours |
| Said | IDName00005457 | 1034001 (78.5, 22.5); 1034001 (63.0, 37.5); 1034001 (88.3, 16.3) +1 more | 3202022 | listed: 0.70 name, no NPC of ours |
| Salary Payer | fgznpc001 | 1012002 (74.8, -50.4) | 3201071 | listed: 0.70 name, no NPC of ours |
| Sale | IDName00005413 | 1030002 (56.7, -236.0) | 3201013 | listed: 0.70 name, no NPC of ours |
| Sanuya | IDName00005458 | 1034001 (77.7, 19.7) | 3202038 | listed: 0.70 name, no NPC of ours |
| Saodaine | IDName00005404 | 1026001 (-43.2, 119.3); 1026001 (-43.5, 127.9) | 3202024 | listed: 0.70 name, no NPC of ours |
| Sarah | IDName00005398 | 1026001 (-40.5, 87.3) | 3202025 | listed: 0.70 name, no NPC of ours |
| Scarecrow | IDName00004951 | 1003999 (175.0, 130.0); 1004999 (-65.0, -155.0); 1007999 (135.0, 125.0) +14 more | 3300049 | listed: 0.70 name, no NPC of ours |
| Schemius | IDName00005424 | 1030001 (33.0, 30.0) | 3201061 | listed: 0.70 name, no NPC of ours |
| Sea Battle (Single) Master | king_match_npc1 | 1011002 (-19.6, 9.6); 1024002 (-23.2, -45.0); 1041002 (-30.9, 70.1) +1 more | 3206127 | listed: 0.70 name, no NPC of ours |
| Sekisou Nakano | IDName00005545 | 1055002 (5.2, 2.9); 1055002 (1.3, 9.8) | 3205046 | listed: 0.70 name, no NPC of ours |
| Senior Exchange Staff | dhnpc1001 | 1012002 (140.7, -46.3); 1012002 (50.2, -17.1) | 3201021 | listed: 0.70 name, no NPC of ours |
| Shefoo | NPC05732 | 1057002 (-11.4, 22.2) | 3205018 | listed: 0.70 name, no NPC of ours |
| Shun Sheng of Tsi Ming Temple | IDName00005557 | 1056002 (-46.9, 125.0); 1056002 (-41.7, 120.8) | 3205041 | listed: 0.70 name, no NPC of ours |
| Slida | NPC04025 | 1040002 (-91.8, -4.3) | 3205127 | listed: 0.70 name, no NPC of ours |
| Smoochy | IDName00005443 | 1032001 (-6.0, 30.5) | 3202031 | listed: 0.70 name, no NPC of ours |
| Sparta | IDName19860507 | 1024001 (98.6, -57.2) | 3201014 | listed: 0.70 name, no NPC of ours |
| Special Offer Voucher Exchanger | chuandaoju | 1012002 (143.7, -35.3) | 3206126 | listed: 0.70 name, no NPC of ours |
| Sumi Kurokawa | IDName00005546 | 1055002 (-5.5, -19.3) | 3205044 | listed: 0.70 name, no NPC of ours |
| Tania | IDName00005448 | 1033001 (-4.3, 28.9) | 3202013 | listed: 0.70 name, no NPC of ours |
| Tavern Boss | IDName00004882 | 1001014 (32.9, -356.3); 1016004 (-3.4, -29.6); 1018004 (-3.4, -29.6) | 3201065 | listed: 0.70 name, no NPC of ours |
| Tavern Boss | IDName00004882 | 1034004 (26.6, -10.6) | 3202004 | listed: 0.70 name, no NPC of ours |
| Teodulo | IDName00005300 | 1011001 (31.3, -19.5) | 3201028 | listed: 0.70 name, no NPC of ours |
| The English Channel Merchant's Alliance Flag | bldflag | 1010001 (202.5, -8.3) | 3403999 | listed: 0.70 name, no NPC of ours |
| The Iberian Merchant's Alliance Flag | yblyflag | 1011999 (87.1, 24.4) | 3403999 | listed: 0.70 name, no NPC of ours |
| The Islandi Merchant's Alliance Flag | yslflag | 1032999 (-207.0, -263.4) | 3403999 | listed: 0.70 name, no NPC of ours |
| The Ottoman Empire | IDName00005415 | 1030001 (62.5, 8.5) | 3202018 | listed: 0.70 name, no NPC of ours |
| The Western Mediterranean Merchant's Alliance Flag | xdzhflag | 1022999 (-78.9, 189.2) | 3403999 | listed: 0.70 name, no NPC of ours |
| Training Target | IDName00004412 | 1504001 (68.0, -32.0); 1504001 (63.6, -58.7); 1505001 (98.7, 17.5) +21 more | 4000254 | listed: 0.70 name, no NPC of ours |
| Tross | IDName00005466 | 1035999 (140.4, 43.5) | 3201016 | listed: 0.70 name, no NPC of ours |
| Tyrano Bishop | IDName00005368 | 1018001 (52.1, 21.9) | 3201051 | listed: 0.70 name, no NPC of ours |
| Ume Takeda | IDName00005551 | 1056002 (-24.5, 100.9); 1056002 (-24.2, 108.5) | 3205045 | listed: 0.70 name, no NPC of ours |
| Ursula | IDName00005394 | 1024001 (36.7, -73.5) | 3201002 | listed: 0.70 name, no NPC of ours |
| Vairava | IDName00005371 | 1018001 (25.5, -7.7) | 3201064 | listed: 0.70 name, no NPC of ours |
| Voucher Exchanger | gznpc001 | 1012002 (78.4, -44.6) | 3201021 | listed: 0.70 name, no NPC of ours |
| Voyage Tutor | IDName_NPC53001 | 1024002 (32.6, -18.9); 1032002 (142.6, 65.6); 1041002 (-30.5, 76.0) +1 more | 3201001 | listed: 0.70 name, no NPC of ours |
| Weaponsmith | IDName00004958 | 1001001 (-124.3, 48.3); 1003001 (25.8, -93.7); 1004001 (-17.9, -39.1) +4 more | 3201005 | listed: 0.70 name, no NPC of ours |
| Weaponsmith | IDName00004958 | 1038002 (-17.5, 102.9); 1039002 (28.7, -12.5); 1040002 (-81.1, 61.3) +3 more | 3203015 | listed: 0.70 name, no NPC of ours |
| Weaponsmith | IDName00004958 | 1044002 (-12.1, 3.5); 1045002 (1.0, -14.6); 1046002 (19.8, 3.6) +1 more | 3202028 | listed: 0.70 name, no NPC of ours |
| Weaponsmith | IDName00004958 | 1048002 (-91.9, 9.0); 1049002 (30.2, -382.3); 1050002 (20.7, 9.8) +2 more | 3207001 | listed: 0.70 name, no NPC of ours |
| Weaponsmith | IDName00004958 | 1053002 (52.0, 63.8); 1057002 (9.2, -24.3) | 3215021 | listed: 0.70 name, no NPC of ours |
| Weaponsmith | IDName00004958 | 1054001 (276.7, -412.1) | 3205102 | listed: 0.70 name, no NPC of ours |
| Weaponsmith | IDName00004958 | 1055002 (27.7, -42.6); 1056002 (-75.6, 128.1) | 3215039 | listed: 0.70 name, no NPC of ours |
| Wedding Favors Shop | marry_sell_npc | 1007001 (53.4, -90.7) | 3324245 | listed: 0.70 name, no NPC of ours |
| White | IDName00005267 | 1007001 (-2.7, -88.0) | 3201025 | listed: 0.70 name, no NPC of ours |
| Willy | IDName00005216 | 1001001 (-184.4, 120.1) | 3201060 | listed: 0.70 name, no NPC of ours |
| Wizard Hodor | npc52123 | 1521001 (-9.4, -6.4) | 3324037 | listed: 0.70 name, no NPC of ours |
| Xiadiyana | IDName00005418 | 1030001 (6.9, 14.4) | 3202002 | listed: 0.70 name, no NPC of ours |
| Yafo | IDName00005417 | 1030001 (53.9, 14.7); 1030001 (62.6, 15.8) | 3202004 | listed: 0.70 name, no NPC of ours |
| Zhang Yuan Qi | IDName00005527 | 1053002 (106.5, -64.0) | 3205034 | listed: 0.70 name, no NPC of ours |
| Zhu Jing | IDName00005567 | 1057002 (17.4, 70.9); 1057002 (-10.1, 69.1); 1057002 (27.0, 69.0) | 3205028 | listed: 0.70 name, no NPC of ours |
| pirate resident | npc52126 | 1521001 (18.3, -33.6); 1521001 (-91.6, 98.2); 1521001 (-72.1, -47.3) +1 more | 3324024 | listed: 0.70 name, no NPC of ours |
| 2020 Christmas Exchanger | dhnpc30671 | 1012002 (101.4, -31.0) | 3201006 | listed: BBO-only NPC |
| 2024 Halloween Exchange Clerk | hdnpc60204 | 1012002 (130.1, -41.6) | 3201006 | listed: BBO-only NPC |
| 2026 Easter Exchange Clerk | hdnpc60205 | 1012002 (126.5, -42.2) | 3201006 | listed: BBO-only NPC |
| Ability book exchange Master | dhnpc1014 | 1024002 (52.0, -49.0) | 3201006 | listed: BBO-only NPC |
| Aden Port's External Lead | suyishiNpc04 | 1044002 (14.8, 89.0) | 3201071 | listed: BBO-only NPC |
| Agosou | AtlanNpc0008 | 1001014 (23.3, -454.0) | 3205127 | listed: BBO-only NPC |
| Ailoty | NorthNpc0014 | 1012001 (112.9, 101.5) | 3201004 | listed: BBO-only NPC |
| Alchemist Grimm DeVoe | npc02439 | 1024001 (42.8, -45.6) | 3201110 | listed: BBO-only NPC |
| Alexander Route Officer | suyishiNpc08 | 1032001 (-18.6, 41.5) | 3201029 | listed: BBO-only NPC |
| Anderson | hsdhnpc | 1012002 (107.9, -6.2) | 3201021 | listed: BBO-only NPC |
| Anniversary Check-in Ambassador | checkednpc | 1012002 (103.8, -41.0) | 3201006 | listed: BBO-only NPC |
| Apostle | fglx0001 | 1012002 (130.3, -18.9) | 3206126 | listed: BBO-only NPC |
| Apothecary Donodi | NS_Ndant | 1024001 (32.2, -58.0) | 3201050 | listed: BBO-only NPC |
| Apparatus Charm and Faith Enhance Master | dhnpc1019 | 1033002 (-53.1, -131.3) | 3202043 | listed: BBO-only NPC |
| Arms Merchant Brownman | NorthNpc0006 | 1003001 (19.2, -143.0) | 3201105 | listed: BBO-only NPC |
| Arms Merchant George Locke | npc06516 | 1065001 (-119.9, -166.2) | 3201064 | listed: BBO-only NPC |
| Artus | dhnpc1012 | 1011002 (-17.5, -5.7) | 3201021 | listed: BBO-only NPC |
| Athenian Diplomat | hdnpc1811 | 1024001 (23.7, 16.5) | 3201047 | listed: BBO-only NPC |
| Atlantis Exchange Envoy | dhnpc2013 | 1033001 (2.6, 21.7) | 3201006 | listed: BBO-only NPC |
| Atos.Willtay | AtlanNpc0005 | 1024001 (11.5, 1.6) | 3201064 | listed: BBO-only NPC |
| Aurora Exchanger | XinFuExchageNpc | 1024002 (-22.1, -59.0) | 3201006 | listed: BBO-only NPC |
| BBO_Coin Exchanger | dhnpc11003 | 1012002 (122.7, -13.0) | 3201021 | listed: BBO-only NPC |
| Bahamas Daily Task Specialist | haizhanfuben | 1001075 (-199.1, 157.7) | 3205083 | listed: BBO-only NPC |
| Bart | jcgz0001 | 1012002 (123.4, -34.8) | 3202008 | listed: BBO-only NPC |
| Basra's External Lead | suyishiNpc07 | 1047002 (63.0, -247.2) | 3201071 | listed: BBO-only NPC |
| Batti.Tobuta | AtlCardMan01 | 1018002 (69.5, -124.7) | 3201003 | listed: BBO-only NPC |
| Big Craftsman Safall | npc012412 | 1001014 (-13.8, -378.0) | 3201032 | listed: BBO-only NPC |
| Big Craftsman Warren | npc012411 | 1048002 (-108.1, 32.5) | 3201032 | listed: BBO-only NPC |
| Bloody Arena Certificate exchanger | hdnpc60201 | 1007002 (30.9, -65.6) | 3201006 | listed: BBO-only NPC |
| Bomule | AtlanNpc0010 | 1001014 (-34.7, -264.6) | 3325006 (not in 0.70) | listed: BBO-only NPC |
| Capt. Tangent | NS_Ntangjddz | 1505002 (99.2, 26.8) | 3206125 | listed: BBO-only NPC |
| Captain Blair | npc06413 | 1064001 (-65.3, -123.1) | 3205125 | listed: BBO-only NPC |
| Captain Gondara | AtlanNpc0007 | 1001016 (-13.9, -21.9) | 3201011 | listed: BBO-only NPC |
| Captain Iver Wood | IverWood | 1018002 (115.4, -184.9) | 3201033 | listed: BBO-only NPC |
| Captain Plerdy | AtlanNpc0006 | 1001015 (-84.9, 90.9) | 3201013 | listed: BBO-only NPC |
| Captured Bosela Long-lance Soldier | AtlanNpc0022 | 1001015 (-81.4, 90.1) | 3325006 (not in 0.70) | listed: BBO-only NPC |
| Censor Bruce | gnnpc015 | 1007002 (12.6, -67.1) | 3205127 | listed: BBO-only NPC |
| Charm Exchanger | XZ125031 | 1012002 (119.3, -34.1) | 3325110 (not in 0.70) | listed: BBO-only NPC |
| Christine | npc06517 | 1065001 (-161.6, -87.2) | 3324109 | listed: BBO-only NPC |
| Christmas Exchanger | hdnpc6020 | 1012002 (126.3, -38.5) | 3201006 | listed: BBO-only NPC |
| Cleric | npc06419 | 1064001 (-18.3, -31.2); 1064001 (-61.5, -154.1) | 3201051 | listed: BBO-only NPC |
| Cleric | npc06519 | 1065001 (-28.4, -97.6); 1065001 (-17.9, -106.8) | 3201051 | listed: BBO-only NPC |
| Coaching Quest Guide | IDNamebaishi0001 | 1024002 (24.5, -37.1) | 3205125 | listed: BBO-only NPC |
| Colonel Merdi | fglx0011 | 1007002 (57.5, -81.6) | 3201036 | listed: BBO-only NPC |
| Compound Grandmaster | gnnpc0087 | 1001014 (-31.1, -458.3); 1012002 (56.6, -16.1) | 3325001 (not in 0.70) | listed: BBO-only NPC |
| Conqueror Culture Exploration Collector | ZFtsCardMan02 | 1001081 (156.0, -196.4) | 3205083 | listed: BBO-only NPC |
| Conqueror Industrial Exploration Collector | ZFtsCardMan01 | 1001081 (161.7, -199.2) | 3205083 | listed: BBO-only NPC |
| Conqueror Prestige Converter | campnpc02_zfzzy | 1001081 (217.7, -180.4) | 3324045 | listed: BBO-only NPC |
| Conqueror camp Taskmaster | zhengfuzhe | 1001081 (190.0, -156.7) | 3205083 | listed: BBO-only NPC |
| Conqueror camp props changer | zhengfuzhe01 | 1001081 (174.7, -193.6) | 3201047 | listed: BBO-only NPC |
| Consul | hdnpc178 | 1012001 (81.7, 83.2) | 3201071 | listed: BBO-only NPC |
| Copan | FightSoulNpc02 | 1036002 (-141.0, -29.6) | 4005079 (not in 0.70) | listed: BBO-only NPC |
| Cupid | marry_buff_npc | 1007006 (23.5, -4.6) | 3324245 | listed: BBO-only NPC |
| Custom Charm Tailor Merchant | show_change_npc | 1012002 (68.0, -63.4) | 3201064 | listed: BBO-only NPC |
| Daily quests giver | hdnpc159 | 1024002 (16.1, -46.0); 1053002 (91.5, -27.0) | 3201040 | listed: BBO-only NPC |
| Desire World Ambassador | GlobalLocalM | 1011002 (-8.6, 19.3) | 3201032 | listed: BBO-only NPC |
| Desire World Exchange Agent | GlobalNpc002 | 1011002 (-12.6, 18.7) | 3201064 | listed: BBO-only NPC |
| Desire World Reservation Ambassador | checkednpc2025DLC | 1024002 (-27.7, -52.1) | 3201006 | listed: BBO-only NPC |
| Desire World Teleportation Officer | globalnpc1 | 1011002 (-12.9, 15.4) | 3205127 | listed: BBO-only NPC |
| Discovery Logbook Collector | npc059003 | 1012002 (56.6, -14.1) | 3201006 | listed: BBO-only NPC |
| Dollivey | AtlanNpc0003 | 1012001 (69.9, 68.3) | 3201082 | listed: BBO-only NPC |
| Donia | AtlanNpc0012 | 1001014 (-12.2, -410.7) | 3201110 | listed: BBO-only NPC |
| Doreh | fglx0004 | 1016999 (-0.4, 597.2) | 3202008 | listed: BBO-only NPC |
| Dragonhunter Master | xunlongdashi | 1016001 (60.0, 68.8) | 3206125 | listed: BBO-only NPC |
| Dubis | AtlantisCardMan01 | 1012002 (93.6, -63.5) | 3201064 | listed: BBO-only NPC |
| Edo Inspector | IDName_npc05655 | 1056002 (1.1, 114.9) | 3205037 | listed: BBO-only NPC |
| Equipment Upgrade Great Master | gnnpc0139 | 1001081 (77.8, -255.2) | 3325002 (not in 0.70) | listed: BBO-only NPC |
| Equipment Upgrade Master | gnnpc0133 | 1521001 (-141.2, -5.5) | 3324023 | listed: BBO-only NPC |
| Everton | hdnpc1809 | 1007001 (3.9, -102.5) | 3201047 | listed: BBO-only NPC |
| Exotic Pets Trader | cwrc | 1012001 (24.5, -75.3) | 3201011 | listed: BBO-only NPC |
| Faith Fusion Master | belieffuse_npc | 1033002 (-48.8, -127.3) | 3201043 | listed: BBO-only NPC |
| Fandmont | NorthNpc0012 | 1007001 (-38.8, -15.8) | 3201071 | listed: BBO-only NPC |
| Forger | armrebuild | 1012002 (40.9, 9.7); 1064001 (38.0, -144.4); 1065001 (-150.1, -81.8) | 3325002 (not in 0.70) | listed: BBO-only NPC |
| Fortunechanging Master | shiyundashi | 1016001 (58.6, 70.0) | 3206125 | listed: BBO-only NPC |
| Francis | hdnpc1803 | 1001075 (-195.4, -11.4) | 3201045 | listed: BBO-only NPC |
| Francisco | npc06511 | 1065001 (-19.6, -82.1) | 3201065 | listed: BBO-only NPC |
| Francisco Pizarro | campnpc03_zfzzy | 1001081 (208.0, -164.8) | 3201013 | listed: BBO-only NPC |
| Friendship Credit Exchanger | dhnpc3064 | 1033002 (-31.4, -123.1) | 3205127 | listed: BBO-only NPC |
| Garcia Mueller | npc06509 | 1065001 (-3.7, -75.5) | 3201003 | listed: BBO-only NPC |
| General Chevay | GeneralChevay | 1024001 (58.2, -69.7) | 3324006 | listed: BBO-only NPC |
| General Equipment Enhancement Master | gnnpc063013 | 1012002 (63.0, -14.1) | 3206126 | listed: BBO-only NPC |
| General Equipment and Material Exchange Officer | dhnpc3106 | 1012002 (65.4, -13.7) | 3201006 | listed: BBO-only NPC |
| General Zheng | npc05355 | 1053002 (42.9, -67.1) | 3205028 | listed: BBO-only NPC |
| Gerani Sabo | hdnpc1800 | 1001075 (-222.6, -18.2) | 3201047 | listed: BBO-only NPC |
| Gift Envoy | hdnpc068 | 1024002 (36.8, -40.3) | 3205127 | listed: BBO-only NPC |
| Glaucus | hdnpc071 | 1016001 (32.0, 129.5) | 3201063 | listed: BBO-only NPC |
| Gold Credit Exchanger | hdnpc5112 | 1012001 (60.4, 92.2) | 3201006 | listed: BBO-only NPC |
| Gonzales | IDName00006870 | 1016001 (66.1, 93.0) | 3201047 | listed: BBO-only NPC |
| Governor Bob Adams | npc06513 | 1065001 (-49.9, -124.2) | 3206136 | listed: BBO-only NPC |
| Governor John Smith | npc06411 | 1064001 (1.3, -145.4) | 4005080 (not in 0.70) | listed: BBO-only NPC |
| Hadorei | hdnpc1801 | 1001075 (-229.0, 15.0) | 3201043 | listed: BBO-only NPC |
| Halloween Event Planner | wanshengjie01 | 1012002 (78.1, 2.8) | 3201048 | listed: BBO-only NPC |
| Halloween ambassador | dhnpc3112 | 1012001 (103.0, 62.1) | 3324304 (not in 0.70) | listed: BBO-only NPC |
| Hammil | npc06415 | 1064001 (-46.9, -28.0) | 3201012 | listed: BBO-only NPC |
| Hassad | NorthNpc0019 | 1026001 (1.1, 52.2) | 3201013 | listed: BBO-only NPC |
| Higurashi Cultural Exploration Officer | RMCCardMan02 | 1055002 (-19.4, -14.9) | 3205027 | listed: BBO-only NPC |
| Higurashi Industrial Exploration Officer | RMCCardMan01 | 1055002 (-21.4, -15.0) | 3205027 | listed: BBO-only NPC |
| Howard Knight | fglx0005 | 1007002 (59.1, -87.3) | 3201071 | listed: BBO-only NPC |
| Hurricane Island Explorer | gnnpc0118 | 1064001 (-7.2, -91.0); 1065001 (-104.5, -133.2) | 3325002 (not in 0.70) | listed: BBO-only NPC |
| Imprint Growth Commissioner | TotemManageNpc | 1011002 (-19.9, -39.8) | 3201006 | listed: BBO-only NPC |
| Imprint Redeemer | dhnpc3120 | 1011002 (-25.8, -38.1) | 3201006 | listed: BBO-only NPC |
| Industrial Exploration Collector | npc06510 | 1065001 (-103.7, -116.5) | 3201045 | listed: BBO-only NPC |
| Industrial Explore Collect Merchant | AtlanNpc0020 | 1001014 (-20.1, -438.1) | 3201045 | listed: BBO-only NPC |
| Industrial Explore Collect Merchant | AtlanNpc0021 | 1012002 (95.2, -63.7) | 3201045 | listed: BBO-only NPC |
| Instance Teleporter | jiheshi009 | 1001032 (20.8, -19.2) | 3201064 | listed: BBO-only NPC |
| Instance Teleporter (Captains, Fleet Captains only) | hydtnpc010 | 1012002 (108.6, -5.6) | 3201013 | listed: BBO-only NPC |
| Instrument Fusion Master | apparatusfuse_npc | 1033002 (-51.1, -129.0) | 3201043 | listed: BBO-only NPC |
| Jack | NorthNpc0015 | 1030002 (44.6, -245.5) | 3201032 | listed: BBO-only NPC |
| James.Tiago | NorthNpc0001 | 1007002 (-58.9, -90.5) | 3206125 | listed: BBO-only NPC |
| JiaWu Cultural Exploration Officer | JWCardMan02 | 1057002 (22.6, 73.4) | 3205027 | listed: BBO-only NPC |
| JiaWu Industrial Exploration Officer | JWCardMan01 | 1057002 (18.6, 73.4) | 3205027 | listed: BBO-only NPC |
| JiaWu Munitions Officer | hdnpc176 | 1057002 (20.6, 73.4) | 3201021 | listed: BBO-only NPC |
| Kara | hdnpc0627 | 1603003 (-24.1, -137.0) | 3324219 | listed: BBO-only NPC |
| Karmonge | CardMan01 | 1007002 (-57.8, -81.6) | 3201064 | listed: BBO-only NPC |
| Kennon | NorthNpc0018 | 1508002 (449.4, -435.3) | 3201017 | listed: BBO-only NPC |
| King(Bodisis) | AtlanNpc0009 | 1001014 (-37.4, -408.2) | 3325002 (not in 0.70) | listed: BBO-only NPC |
| Knights of Malta reinforcements | gnnpc0080 | 1018002 (86.3, -54.7) | 3202008 | listed: BBO-only NPC |
| Labrinton Coast Prize Exchanger | lepantowards | 1018002 (113.0, -182.6) | 3201036 | listed: BBO-only NPC |
| Lani | NS_Nlangn | 1011002 (-9.2, -8.6) | 3201014 | listed: BBO-only NPC |
| Level 2 Refining Exchanger | dhnpc3065 | 1012002 (-36.9, 32.1) | 3201006 | listed: BBO-only NPC |
| Lieutenant Jake | OfficerJack | 1024001 (62.3, -75.2) | 3201024 | listed: BBO-only NPC |
| Lieutenant Snyderman | fglx0010 | 1007002 (58.2, -85.8) | 3205127 | listed: BBO-only NPC |
| Lord John Cabot | NorthCardMan03 | 1008001 (-22.4, -13.4) | 3201064 | listed: BBO-only NPC |
| Lori | npc06518 | 1065001 (-52.2, -90.9); 1065001 (-37.6, -98.2); 1065001 (-56.1, -102.3) | 3201010 | listed: BBO-only NPC |
| Lurtas | AtlanNpc0004 | 1038002 (1.2, 88.6) | 3201017 | listed: BBO-only NPC |
| Made.Christ | AtlCardMan02 | 1037002 (-12.7, -61.5) | 3202008 | listed: BBO-only NPC |
| Magnetic Ore Artizan | csdh | 1001014 (-30.1, -438.2) | 3201005 | listed: BBO-only NPC |
| Mall Items Exchanger | hdnpc6012 | 1011002 (-22.5, -15.6) | 3206126 | listed: BBO-only NPC |
| Marta Haylee | npc06514 | 1065001 (-159.6, -130.4) | 3202019 | listed: BBO-only NPC |
| Material Supplier | dhnpc1022 | 1012002 (-40.0, 31.0) | 3201006 | listed: BBO-only NPC |
| Mid Summer Representative Samansa | IDName00006927 | 1007002 (-10.0, -49.3) | 3325110 (not in 0.70) | listed: BBO-only NPC |
| Minister of the Interior | NorthNpc0007 | 1003001 (51.3, -201.5) | 3201035 | listed: BBO-only NPC |
| Mogadishu's External Lead | suyishiNpc05 | 1043002 (27.2, 26.8) | 3201071 | listed: BBO-only NPC |
| Mona | NS_Nmons | 1030001 (64.4, 16.7) | 3202027 | listed: BBO-only NPC |
| Mond.Raphael | AtlanNpc0002 | 1008001 (-26.7, -25.9) | 3201064 | listed: BBO-only NPC |
| Morientes | hdnpc6042 | 1012002 (109.7, -37.2) | 3201063 | listed: BBO-only NPC |
| Muhammed Husni | hdnpc137 | 1032999 (1314.5, 1166.8) | 3202003 | listed: BBO-only NPC |
| Municipal Minister (Redeem Guild Battle Mothership) | npc03355 | 1008001 (-24.7, -9.0); 1010001 (200.8, 59.7); 1011001 (-24.9, -22.1) | 3205125 | listed: BBO-only NPC |
| Muscat's External Lead | suyishiNpc06 | 1046002 (-49.8, -20.2) | 3201071 | listed: BBO-only NPC |
| Nagasaki Inspector | IDName_npc05555 | 1055002 (-17.2, -15.1) | 3205027 | listed: BBO-only NPC |
| Nancy | npc03726 | 1037001 (69.7, -37.3) | 3201018 | listed: BBO-only NPC |
| Naval Equipment Enhancement Master | gnnpc0129 | 1057002 (-5.7, 39.8) | 3325002 (not in 0.70) | listed: BBO-only NPC |
| Naval Equipment Enhancer | gnnpc00801 | 1018002 (93.7, -36.4) | 3201110 | listed: BBO-only NPC |
| Naval Equipment Grandmaster | gnnpc0135 | 1045002 (-28.6, -21.0) | 3325002 (not in 0.70) | listed: BBO-only NPC |
| Naval Industrial Explorer | SeaWarNPC01 | 1011002 (-3.5, -30.6) | 3201045 | listed: BBO-only NPC |
| Naval Intelligence Officer | SeaWarNPC02 | 1011002 (-3.4, -28.2) | 3201064 | listed: BBO-only NPC |
| Nelson | npc60301 | 1001075 (-231.0, 3.4) | 3201047 | listed: BBO-only NPC |
| New Faith Exchanger | dhnpc1216 | 1001032 (41.9, 8.8) | 3205133 | listed: BBO-only NPC |
| Nobility Equipment Exchange Clerk | JWZBNpc01 | 1007002 (32.9, -65.6) | 3206136 | listed: BBO-only NPC |
| North Expedition event steward | NorthNpc0002 | 1007001 (25.3, -129.2) | 3207126 | listed: BBO-only NPC |
| Novalis | NFBwhts | 1036002 (-70.3, -35.0) | 3201064 | listed: BBO-only NPC |
| Officer Herter | SD0002 | 1001014 (-20.2, -214.3) | 3206127 | listed: BBO-only NPC |
| Old Jack | hdnpc140 | 1012001 (54.3, 97.6) | 3205083 | listed: BBO-only NPC |
| Olympic Ambassador | AoYun | 1010001 (198.6, 35.6) | 3201071 | listed: BBO-only NPC |
| Outfit Exchange Officer | hzdhNPC002 | 1033002 (-19.4, -110.7) | 3201006 | listed: BBO-only NPC |
| Parker | FightSoulNpc01 | 1036002 (-60.8, -19.2) | 3324219 | listed: BBO-only NPC |
| Paul.Deloach | NorthNpc0013 | 1024001 (49.9, -50.9) | 3201013 | listed: BBO-only NPC |
| Pet Merchant(special) | petnpc02 | 1012001 (12.1, -76.9) | 3201110 | listed: BBO-only NPC |
| Pet Skill Manual Vendor | dhnpc3025 | 1012001 (19.8, -77.0) | 3201006 | listed: BBO-only NPC |
| Petrel Member | npc06515 | 1065001 (-156.1, -132.0) | 3202013 | listed: BBO-only NPC |
| Petro Fortress Executive Officer | hdnpc082 | 1053002 (90.4, -22.5) | 3205127 | listed: BBO-only NPC |
| Portobello Industrial Exploration Merchant | NFBgyts | 1001032 (18.7, -4.2) | 3201045 | listed: BBO-only NPC |
| Postal Administration | AtlanNpc0017 | 1001014 (-52.4, -436.1) | 3206125 | listed: BBO-only NPC |
| Preferential Equipment Enhancement Master | gnnpc0999 | 1012002 (51.9, -19.0) | 3205134 | listed: BBO-only NPC |
| Proof of Battle Exchanger | hdnpc6021 | 1012999 (109.9, 137.3) | 3205127 | listed: BBO-only NPC |
| Queen's Confidant | hdnpc1810 | 1521001 (-132.4, 24.2) | 3201047 | listed: BBO-only NPC |
| Quintana | hdnpc072 | 1001032 (28.8, -0.4) | 3201063 | listed: BBO-only NPC |
| Raymond | wanshengjie03 | 1001002 (32.4, -134.3) | 3201025 | listed: BBO-only NPC |
| Recaster (Captains only) | armrebuild02 | 1012002 (44.6, 10.7) | 3325002 (not in 0.70) | listed: BBO-only NPC |
| Recaster (Fleet Captains only) | armrebuild03 | 1012002 (42.9, 5.4) | 3325002 (not in 0.70) | listed: BBO-only NPC |
| Recruitment Envoy | hdnpc6049 | 1016004 (7.4, -23.4) | 3206127 | listed: BBO-only NPC |
| Rem the Explorer | yjnpc001 | 1051002 (32.9, -89.7) | 3205083 | listed: BBO-only NPC |
| Reservation Redemption Specialist | 2025DLCExchageNpc | 1024002 (-25.7, -55.4) | 3201006 | listed: BBO-only NPC |
| Rich Merchant | HWhdnpc005 | 1012001 (98.4, 57.4) | 3201036 | listed: BBO-only NPC |
| Roderick the Explorer | yjnpc002 | 1001081 (68.6, -261.0) | 3205127 | listed: BBO-only NPC |
| Rogers's letter | AtlanNpc0001 | 1011002 (4.4, -12.2) | 3206125 | listed: BBO-only NPC |
| Route Cleanup Master | suyishiNpc12 | 1033002 (-3.0, -125.0) | 3201071 | listed: BBO-only NPC |
| Route Officer | suyishiNpc11 | 1045002 (17.0, -6.0) | 3201071 | listed: BBO-only NPC |
| Royal Navy Staff | hdnpc6037 | 1012001 (112.8, 68.3) | 3201063 | listed: BBO-only NPC |
| Sanctum of Memories Teleporter | hydtnpc009 | 1012002 (120.6, 3.6) | 3201013 | listed: BBO-only NPC |
| Santa Claus | shengoldman | 1012002 (102.3, -23.6) | 3205185 | listed: BBO-only NPC |
| Ser | NS_Nseer | 1032002 (122.3, 59.9) | 3201014 | listed: BBO-only NPC |
| Sherim patriarch | AtlanNpc0011 | 1001014 (95.9, -178.1) | 3205149 | listed: BBO-only NPC |
| Ship Master Engineer | shipbuildnpc2 | 1001014 (-18.9, -362.5); 1064001 (-40.6, 42.2); 1065001 (-62.9, 20.9) | 3325001 (not in 0.70) | listed: BBO-only NPC |
| Ship Upgrade Voucher Exchange | dhnpc3067 | 1012001 (109.8, 66.0) | 3201006 | listed: BBO-only NPC |
| Siege War Flag Merchant | dhnpc3058 | 1024001 (65.9, -53.0) | 3201006 | listed: BBO-only NPC |
| Skilled Master | qiaoshoudashi | 1016001 (61.2, 67.6) | 3206125 | listed: BBO-only NPC |
| Slave Owner | hdnpc064 | 1521001 (-193.4, 19.2) | 3206136 | listed: BBO-only NPC |
| Slave Trader | hdnpc063 | 1038002 (53.2, 69.9) | 3201056 | listed: BBO-only NPC |
| Snag Me Booties Event Exchanger | dhnpc1618 | 1024001 (57.0, -70.9) | 3205125 | listed: BBO-only NPC |
| Sober Worker | suyishiNpc01 | 1032999 (-217.9, -327.6) | 3205021 | listed: BBO-only NPC |
| Spanish Drinker | yjnpc010 | 1001081 (170.7, -128.0) | 3201024 | listed: BBO-only NPC |
| Spanish Guard Member | hdnpc1812 | 1001081 (206.1, -196.6); 1001081 (151.8, -146.2); 1001081 (198.6, -199.3) +1 more | 3201043 | listed: BBO-only NPC |
| Spanish Military Officer | hdnpc065 | 1012002 (116.4, -24.8) | 3201047 | listed: BBO-only NPC |
| Spanish Patrol Guard | yjnpc009 | 1001081 (145.3, -130.4) | 3201011 | listed: BBO-only NPC |
| Spinoza | dhnpc1201018 | 1008001 (-24.7, -18.8) | 3201021 | listed: BBO-only NPC |
| Suez Canal Explorer | SYSCardMan01 | 1032002 (162.7, 67.0) | 3201045 | listed: BBO-only NPC |
| Suez Canal Researcher | SYSCardMan02 | 1032002 (166.3, 66.5) | 3201064 | listed: BBO-only NPC |
| Suez Route Officer | suyishiNpc09 | 1045002 (-16.8, 42.1) | 3201029 | listed: BBO-only NPC |
| Suit Compound Master | gnnpc0078 | 1001014 (-31.2, -452.5); 1001032 (16.5, 10.5); 1012002 (53.8, -17.5) | 3325002 (not in 0.70) | listed: BBO-only NPC |
| Suit Conversion Master | gnnpc0112 | 1064001 (-7.2, -94.0); 1065001 (-104.9, -124.3) | 3325002 (not in 0.70) | listed: BBO-only NPC |
| Suit Material Enhancer | dhnpc2015 | 1033002 (-50.7, -134.1) | 3201006 | listed: BBO-only NPC |
| Suit Material Exchanger | dhnpc2012 | 1001014 (-31.3, -455.6); 1012002 (55.4, -16.6) | 3201006 | listed: BBO-only NPC |
| Supply Officer | HWhdnpc004 | 1007002 (-16.3, -54.1) | 3201006 | listed: BBO-only NPC |
| Temple Guard Leader | jiangjun01 | 1001014 (-30.2, -214.2) | 3325006 (not in 0.70) | listed: BBO-only NPC |
| The Great Artisan | gnnpc0131 | 1057002 (12.5, 88.5) | 3205134 | listed: BBO-only NPC |
| The Veteran | npc02478 | 1024002 (29.6, -31.7) | 3201013 | listed: BBO-only NPC |
| The envoy of fusing the Ship Model | hdnpc6077 | 1033002 (-36.0, -117.4) | 3205018 | listed: BBO-only NPC |
| The gifted sailors | NorthNpc0024 | 1007001 (-19.5, -2.5) | 3201071 | listed: BBO-only NPC |
| The righteous sailors | npc03037 | 1030001 (15.9, -3.5); 1030001 (20.7, -2.9); 1030001 (23.0, -7.6) | 3202042 | listed: BBO-only NPC |
| Top Scholar | hdnpc124 | 1057002 (18.4, -10.9) | 3205018 | listed: BBO-only NPC |
| Tower Keeper | tttmanager | 1012999 (103.6, 144.0) | 3205125 | listed: BBO-only NPC |
| Trading Points Exchanger | psjfdhy | 1016001 (153.9, 94.2) | 3201006 | listed: BBO-only NPC |
| Treasure Exchange Commissioner | HWhdnpc003 | 1012002 (85.4, 1.0) | 3201006 | listed: BBO-only NPC |
| Treasure Exchanger | hdnpc150 | 1012001 (65.8, 86.8); 1033002 (-23.8, -133.3) | 3201014 | listed: BBO-only NPC |
| Treasure map Fragment Conversion Master | treasureNPC9 | 1016001 (74.5, 67.3) | 3201021 | listed: BBO-only NPC |
| Trials Medal Exchanger | hdnpc7098 | 1045002 (-23.8, -32.3) | 3205127 | listed: BBO-only NPC |
| Unbinding Tool Exchanger | XZ125032 | 1037002 (-27.2, -31.0) | 3201040 | listed: BBO-only NPC |
| Unscrupulous Foreman | suyishiNpc10 | 1505001 (74.5, -127.8) | 3206136 | listed: BBO-only NPC |
| VIP Manager | VipManager | 1012001 (26.7, 60.8) | 3201071 | listed: BBO-only NPC |
| Valentine's Day Envoy | hdnpc6030 | 1012002 (101.6, -21.5) | 3205180 | listed: BBO-only NPC |
| Viktor | NorthCardMan02 | 1001002 (-9.0, -67.0) | 3201033 | listed: BBO-only NPC |
| Vitoria | fglx0003 | 1016002 (49.4, 51.1) | 3202008 | listed: BBO-only NPC |
| Voyage Inspector | hdnpc060 | 1024002 (8.9, -37.1) | 3205127 | listed: BBO-only NPC |
| Winal | hdnpc0626 | 1036002 (-130.3, -61.5) | 3324219 | listed: BBO-only NPC |
| Worker Representative | suyishiNpc02 | 1032001 (31.3, 64.6) | 3324023 | listed: BBO-only NPC |
| World Ocean Culture Researcher | SeaWorldNPC02 | 1011002 (-3.3, -23.5) | 3201064 | listed: BBO-only NPC |
| World Ocean Industrial Explorer | SeaWorldNPC01 | 1011002 (-3.4, -25.8) | 3201045 | listed: BBO-only NPC |
| Zheng Village Girl | hdnpc6061 | 1053002 (49.3, 3.6) | 3205031 | listed: BBO-only NPC |
| Zhigu Inspector | IDName_npc05737 | 1057002 (9.2, -11.8) | 3205027 | listed: BBO-only NPC |
| dhnpc3109 | dhnpc3109 | 1012001 (81.1, -27.1) | 3201021 | listed: BBO-only NPC |
| hdnpc205 | hdnpc205 | 1057002 (18.6, -8.8) | 3201001 | listed: BBO-only NPC |
| pijiuNPC | pijiuNPC | 1012001 (85.4, -21.5) | 3201071 | listed: BBO-only NPC |
| Adatol | IDName00005333 | 1016001 (68.5, 94.3) | 3201099 | listed: ours stands in another scene |
| Adventurer Alliance Master | IDName00005231 | 1024001 (69.6, -49.4) | 3205127 | listed: ours stands in another scene |
| Alchemist | IDName00004963 | 1001014 (-104.5, -354.4); 1024001 (49.5, -73.7); 1064001 (60.5, -131.9) +3 more | 3201110 | listed: ours stands in another scene |
| Ares Warrior Alliance Master | IDName00005228 | 1024001 (37.1, -76.8) | 3205125 | listed: ours stands in another scene |
| Bank Clerk | IDName00004945 | 1001014 (54.9, -425.7); 1024001 (20.6, -13.9); 1064001 (-35.9, -71.4) +2 more | 3201063 | listed: ours stands in another scene |
| Bank Clerk | IDName00004945 | 1044002 (-0.3, -40.5) | 3202042 | listed: ours stands in another scene |
| Blacksmith | IDName00004961 | 1001014 (-104.6, -386.6); 1024001 (50.6, -72.3); 1603001 (-2.5, -52.4) +5 more | 3201005 | listed: ours stands in another scene |
| Blacksmith | IDName00004961 | 1064001 (82.3, -130.9); 1065001 (-58.1, -81.6) | 33000431 | listed: ours stands in another scene |
| Docker | IDName00004936 | 1001032 (24.2, 57.3); 1001075 (-206.8, 179.4); 1001081 (115.4, -299.9) +3 more | 3201016 | listed: ours stands in another scene |
| Guild Manager | IDName00004950 | 1001014 (14.7, -428.8); 1024001 (47.0, -51.2); 1064001 (9.4, -94.9) +2 more | 3201071 | listed: ours stands in another scene |
| Hasan | IDName00005438 | 1047002 (70.6, -263.4) | 3202009 | listed: ours stands in another scene |
| Jim | npc01263 | 1012001 (84.2, -20.7) | 3201057 | listed: ours stands in another scene |
| Kratos | hdnpc070 | 1024001 (18.8, 0.6) | 3201063 | listed: ours stands in another scene |
| Master of Alliance | IDName00005230 | 1024001 (39.5, -57.4) | 3205126 | listed: ours stands in another scene |
| Merchant Guild Master | IDName00005229 | 1024001 (34.7, -45.5) | 3205136 | listed: ours stands in another scene |
| Official | IDName00004947 | 1001014 (-71.5, -418.6) | 3325002 (not in 0.70) | listed: ours stands in another scene |
| Official | IDName00004947 | 1024001 (47.4, -19.8) | 3201071 | listed: ours stands in another scene |
| Points Exchanger | hdnpc018 | 1032002 (86.9, 88.9) | 3201071 | listed: ours stands in another scene |
| Priest | IDName00004948 | 1001075 (-237.1, 31.3); 1008001 (30.6, -48.3); 1016001 (143.9, 23.1) +7 more | 3201048 | listed: ours stands in another scene |
| Priest | IDName00004948 | 1003001 (47.4, 48.4); 1004001 (18.1, 42.9); 1007006 (39.3, -0.1) +1 more | 3201021 | listed: ours stands in another scene |
| Russell | NPC01140 | 1011002 (-26.9, -8.9) | 3201006 | listed: ours stands in another scene |
| Shipyard Boss | IDName00004952 | 1001032 (30.9, 10.8); 1024002 (25.8, -59.1); 1064001 (-37.4, 55.9) +2 more | 3201020 | listed: ours stands in another scene |
| Shipyard Boss | IDName00004952 | 1001075 (-188.4, 152.2); 1001081 (100.8, -299.7) | 33000431 | listed: ours stands in another scene |
| Skill Tutor | IDName00004944 | 1001014 (-13.4, -510.0); 1022001 (2.5, 72.2); 1024001 (7.1, 16.2) +3 more | 3201074 | listed: ours stands in another scene |
| Skill Tutor | IDName00004944 | 1053002 (26.0, -4.3) | 3205026 | listed: ours stands in another scene |
| Special person appointed by the Appraisal Organization | jiandingnpc001 | 1016001 (67.7, 60.7) | 3206127 | listed: ours stands in another scene |
| Tailor | IDName00004962 | 1001014 (-149.8, -404.9); 1024001 (48.1, -74.8); 1064001 (73.1, -156.1) +1 more | 3201012 | listed: ours stands in another scene |
| The English Channel Merchant's Alliance Principal | bldNPC001 | 1010001 (52.4, 54.8) | 3324045 | listed: ours stands in another scene |
| The Iberian Merchant's Alliance Principal | yblyNPC001 | 1011001 (8.0, 13.4) | 3324045 | listed: ours stands in another scene |
| The Islandi Merchant's Alliance Principal | yslNPC001 | 1032001 (63.4, 64.9) | 3324045 | listed: ours stands in another scene |
| The Nederland's Merchant's Alliance Principal | ndlNPC001 | 1008001 (45.5, -10.1) | 3324045 | listed: ours stands in another scene |
| Thomas | NS_Ntums | 1024002 (28.2, -59.1) | 3201014 | listed: ours stands in another scene |
| Tomeu | IDName00005329 | 1012002 (19.4, 1.8); 1012002 (33.8, 2.9); 1012002 (30.6, 5.6) | 3201048 | listed: ours stands in another scene |
| Trader | IDName00004953 | 1024001 (1.2, -49.7) | 3201064 | listed: ours stands in another scene |
| Traveling Explorer | hdnpc021 | 1012002 (15.0, -17.1); 1038002 (-20.1, 68.0); 1039002 (9.6, -53.4) +4 more | 3205127 | listed: ours stands in another scene |
| Warehouse Manager | IDName00004946 | 1001014 (54.9, -392.7); 1024001 (31.9, -38.3); 1064001 (-56.5, -54.5) +1 more | 3201013 | listed: ours stands in another scene |
| Warehouse Manager | IDName00004946 | 1032001 (12.3, 27.3) | 3202027 | listed: ours stands in another scene |
| Warehouse Manager | IDName00004946 | 1053002 (0.6, -8.3) | 3205019 | listed: ours stands in another scene |
