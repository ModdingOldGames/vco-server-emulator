# BBO import of 2026-12-29: land, gathering, crafts, prices

Source: the finished checkpoints `research-20261229T0550Z.sqlite` of BBO-DeepResearch (one fighting character, sessions up to 1,288;
the land kills from the evidence export of 05:44Z) and BBO-Gatherer (a felling and mining character, sessions 1-509). The import before
it was checkpoint 20261225T0655Z. Script: `tools/bbo-measured/land_import.py`; tables: `data/game/research-070/bbo-live/*_1229.csv`,
each row with its sample, its sessions and a 95 % range; samples below 100 are marked "small". Trust order as always: 0.70's files,
BBO, period guides, our estimate. "BBO" is a later version (1.9): its monster HP is about twice the documented one, so we never take HP from it.
Sea data (ship loot, ramming, capes, pirate yields) lies in the same checkpoint and belongs to the sea round.

## New

| What | Measured | Table |
|---|---|---|
| Drops per monster | about 100 kills each of 27 kinds (64 kinds in all), 3,180 parcels looked into | `bbo_land_drops` |
| Level difference | silver and the share of parcels with an article do not shrink when the hunter stands far above the monster (ranges overlap for every kind measured in two bands) | `bbo_land_level_gap` |
| Map pieces | 37 finds in 3,180 parcels, always 4 of one kind: 0.7 % below level 60 (20 of 2,795), 4.4 % from level 60 on (17 of 385, 2.8-7.0) | `bbo_land_map_pieces` |
| Gathering | 23,395 strokes, one every 12.4 s; failures at Athens 18 % at skill 11-20, 14 % at 21-30, 3.7 % at 31-40, 2.3 % at 41-50; Seville (levels 4-6) 14-20 % at 41-50 | `bbo_gathering` |
| Work EXP | a fixed amount per grade (1,584 / 3,712 / 6,348 / 9,508 / 13,370 with the double rate then running), nothing for a failure or a grade above the study | `bbo_gathering_xp` |
| Tool wear | 1.23 points a stroke (28,678 in 23,395); ours is 1 and stays, gathering must not get dearer | |
| Wild plants | 29 picks: always the crop (1-4) **and** a seed (1-2), at Planting 1-15, up to level 8 plants; no work EXP, no wear | `bbo_plants` |
| Sown plants | 183 harvests: always 1 seed back; 0, 1 or 2 crops in 64, 56 and 63 of them | `bbo_plants` |
| Smelting, sawing | 6,596 attempts, none failed (levels 1-5) | `bbo_crafts` |
| Alchemy (small) | Low-level Healing Potion 47 of 76, Antidote 12 of 29 | `bbo_crafts` |
| Merchants | 1,202 offers that are new or changed since 25 Dec | `bbo_npc_prices` |
| Dungeons | how near monsters stand to each other and how many are in view | `bbo_dungeon_groups` |

## Confirms us

- Documented drop rates of 2005 (17173) still hold on BBO: Fine Wool 16 % of Bellwethers (ours 15), Wool 31 % (30), Black Spider's Spun
  Gold 31 % (30, small sample), Hedgehog's Spine always.
- Silver per kill matches ours for every kind from level 1 to 54, within 10 %.
- The grades of ore and logs per place, the 12 s stroke, the 80 % floor of success, one seed back from every harvest, no EXP for failures.

## Contradicted us, corrected now

| Value | Was | Now | Why |
|---|---|---|---|
| Fine Wool of Goat and Bellwether | 15 %, and 30 % "Cashmere" with the same picture | 15 % | "Cashmere" is the namelist's name for the *seeds* of Fine Wool (羊绒种子), not an article; the Chinese drop list was read twice. Saved copies become Fine Wool |
| Level 6 Cloth | 5 Cashmere | 5 Fine Wool | the Chinese recipe says so |
| Spun Gold of the three level 50 spiders | 60 % (guess) | 7 % | 20 of 308 (4.2-9.8 %) |
| Map pieces on land | 1 piece at 1 % | 4 pieces at 1 %, 4.4 % from level 60 | above |
| Picking a wild plant | Planting 1 + 10 (L - 1); crop in half the picks; no seed for a task | any Planting level, the hoe decides; always crop and seed | above; the 17173 guide says the same. A plant above the old gate pays only the EXP of the best one within it |
| Best success of a stroke | 95 % | 97 % | 96.3 and 97.7 % |

## Contradicts us, not changed

- **Leather and trophies** (owner, 2026-12-25: stay). BBO: leather 8-16 % at every level (ours 30, some 60), trophies 11-28 % (ours 30-60).
  New since then: about 100 kills a kind instead of a few, and BBO keeps the old rates wherever 17173 documents one, so its other rates are
  probably old too. They would still make the trophy tasks three times as long. Recommendation: leave them.
- **Weapons of strong monsters**: BBO 14 finds in 298 chances, 4.7 %; ours 20-30 %. A chance is one parcel looked into times one weapon on
  our own list for that kind, so weapons that never fell there count too. Finds: Skeleton Swordsman 4 (37 parcels, two weapons), Wolf Lord 4 (35, two
  weapons, all four the Knight Cutlass), Skeletal Knight 2 (20), Viking Lord 2 (28), Black Spider 1 (32), Vampire Bat 1 (25), Pirate King 0 (42),
  Caveman Sorcerer 0 (4), Minotaur, Wardenry and Tomb Raider Leader 0 (1 each). The dungeon kinds alone: 8 of 157, 5.1 %; with two exports made
  after the checkpoint (Giant Lizard 1 of 48, Stinky Mummy 1 of 93) 10 of 298, 3.4 %. Small: no kind has 100 parcels, so only the pooled figure counts.
  Decided 2026-12-29: the strong monsters added for BBO's numbers, in dungeons and in the open country, carry each weapon at 4 %; those that
  stood there before keep their rate. Queen Bee, Giant Lord and White-eyed Tiger have no parcels, the 4 % is carried over to them.
- **Silver and map pieces in the dungeons** (owner, 2026-12-30). Skeleton Swordsman: BBO about 3,620 silver on average in 37 kills, ours was
  1,058-1,235 (table of 2005), now 3,300-4,100. Anubis: BBO about 3,960 in only 7 kills, ours was 964-1,124, now 3,660-4,260. Map pieces, always
  4 in a find: the Pyramid's four mummies 1 % -> 2 % (BBO 8 finds in 357 parcels, 2.2 %); Black Spider, Skeletal Knight and Minotaur
  1 % -> 4.4 %, the chance of BBO's monsters of level 60 and up (17 of 385), because the three are of that level there.
- Rabbit hair (12 %) and Worn Hide (10 %) fall rarely on BBO; 17173 documents 100 %. The older source counts.
- Goats gave no wool in 84 parcels; 17173 documents it. Kept. Sheep horn from Goats (ours 30 %, a guess) never fell; only Bellwethers have it.
- Sown plants give 0-2 crops there, 1-2 here (video of 2007). Kept.
- Potions, old hats and totems fall there from everything: articles of the later version, not taken.

## The reports

- **Fine Wool twice as often as Wool**: true, see Cashmere above. 100,000 simulated kills now: Goat 30.0 % Wool, 14.9 % Fine Wool; Bellwether
  29.8 and 15.1. Task 745 always counted the real Fine Wool only.
- **Level 1 leather against level 2, 1:6**: both fall at 30 % a kill (100,000 simulated kills each: Hare 29.8, Red Fox 30.1, Goat 29.8,
  Bellwether 30.2, Reindeer 30.2). The ratio is what was hunted: level 2 leather comes from three kinds at Athens, level 1 from the Red Fox alone.
- **Jute gives no jute seeds**: true, corrected.
- **Map pieces nearly never**: true, corrected. What a land kill pays in silver (BBO beside it) and in articles at shop price, on average:
  Red Fox 44 (43) + 42; Goat 65 (63) + 85; Reindeer 65 (64) + 144; Jackal 132 (123) + 31; Toad 222 (222) + 38; Grizzly Bear 306 (301) + 45;
  Pirate Swordsman 544 (540); Dry Skeleton 573 (575) + 38; the level 50 spiders 548 (549) + 26. A map piece is worth 1,000 at shop price, so the pieces
  add 40 a kill below level 60 and 176 above.
- **Depressed Poet**: 175 HP is the documented value (17173, 2005); 1,750 has no source (BBO's later version: 1,600 at level 20, one kill). He
  stands at one place in the Athens suburb, (-112, 170), 216 m from the nearest Red Fox, and is back 26-38 s after his death (stopwatch
  on a video of 2011). Nothing spawns him among the foxes. Kept.
- **Auto-hunt takes only the Bellwether**: that is the tick "Auto-Attack", which keeps the farm to the kind it attacks first. Players took it
  for the hunt itself. It is now called "Keep to one kind of monster" and the status names the kind waited for.
- **Monsters too thin**: true, and more so than first written here. In view at once on BBO: Crete Maze 31, 20 and 24 (floors 1-3); but in view is
  not the whole floor. The whole floors hold at least 51, 66 and 70, ours 25, 30 and 34 (`docs/bbo-density-1229.csv`: every land place, counted by
  what was proven alive at one moment: the serial number shows a monster was there before that moment, a later sighting that it still lived).
  They also stand differently. BBO: singly, 6-10 m to the next (median), nine of ten groups
  no larger than 2-3. Ours: groups of four, 3 m apart, with empty ground between. The return times first given here (85 s and 16-27 s) were wrong: BBO refills on
  a clock of the place (every 20 s in the Maze, 30 s in the Mallorca Caves), a few at a time, and a killed one is replaced after some minutes; ours
  come back in 135 s and 79 s. Owner's decision of 29 December: the same number stands singly.
  Done: median 9.8, 7.0 and 6.2 m to the next, no group over 2, the farthest walkable spot 52, 62 and 52 m from a monster (was 94, 113 and 85);
  rule and distances in `docs/content-sources.md` "Fuller dungeons and suburbs". The suburbs are not in this data.
- **Other dungeons with the same fault** (metres to the next, median, before the change; groups counted within 8 m, nine of ten no larger than):
  Goree Island Dungeon ours 3.0 m in fours, BBO 5.8 m (809 readings); Sicily Caves ours 3.5 m in fours, BBO 6.5 m (205 readings, 5 visits: small);
  Mallorca Caves ours 4.0 m in fours, BBO 5.5 m (1,368 readings). All three have a typical group of 1 on BBO and nine of ten up to 4 or 5.
  Owner's second decision of 29 December: these three stand singly too; now 5.8, 6.5 and 5.9 m, the rest below stays.
  Madagascar Cave: groups of four against BBO's typical 1, but BBO's stand closer there (0.9 m against our 3.4 m), so spacing is no fault.
  Taj Mahal, Shogun's Residence and the Pyramid also have our groups of four; BBO was not measured there.
- **Grey-white striped creatures (L08)**: the Dead Skin Spider. The stripes are painted in 0.70's own texture; no picture is missing.
