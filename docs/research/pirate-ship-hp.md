# Pirate and NPC ship hull and sails: the ladder follows BBO

Owner decision (2026-12-21): the pirate ladder's hull and sails lean toward what BBO's pirate ships show; the Sea Battle
experience per minute of fighting stays where it was (second decision, same day: first the experience per fight was kept,
which made the shorter fights pay up to 2.4x per minute; see "Decision: experience per minute of fighting").
Data: `data/game/seacombat.json` `Ranks` (Hull, Sail, new ExperiencePercent).
Code: `PirateRank.ExperiencePercent` -> `SeaNpcDefinition.HitExperiencePercent` (`Data/SeaContent.cs`, `Data/SeaNpcs.cs`),
used by every hit (`ClientSession.ApplySeaNpcDamage`, rams), the sinking (`GrantSeaSpoils`) and the bots' quest sinkings
(`ActivitySimulator.SinkOne`). Test: `SeaBalanceTests.Experience_per_minute_of_fighting_stays_where_it_was_when_the_ladder_follows_BBO`.

## Sources

| Source | What | Use |
|---|---|---|
| `data/game/research-070/bbo/bbo_atlas_ships_070.csv` (BBO-Atlas / BBO-FieldClient, read-only, 2026-12-19..20; docs/research/bbo-atlas-spawns.md "Enemy ships") | S/MaxHP and sails of seven BBO "Armed Ship" ranks, Peg Leg .. Tiger, in Crete, Sicily, Sardinia, Corsica, Faial and Santa Maria offshore | ranks 1-7 [bbo-live, high] |
| docs/research-battlefields-070.md (BBO 1.9 battlefield screenshots) | Caraoelle Sailboat 400/400 and a 650/650 ship in the Crete battlefield | agrees with BBO's Peg Leg 400 and Iron Fist 650 |
| seacombat.json `WorldSpawns` lured and world bosses (Fandom List of Pirate Bosses, 17173, RU forum 2007) | their own hull / sail / crew (Barbarossa II 4,615 / 14,957 / 417 ... Charlie Will 299,250) | documented: **kept**, not scaled; their experience stays at 100 % |

No 0.70 source gives a hull for the Peg Leg .. Nightmare ladder: the old values were [server] choices (docs/sea-combat.md 6c).

## Method

* BBO shows only **Armed** ships, and our Armed kind has 130 % hull (sails are not scaled by kind): rank hull = BBO hull / 1.3,
  rank sails = BBO sails, rounded to 10.
* Ranks 8-13 (no BBO sighting): the old ladder x 0.76 (BBO / ours at Tiger, the last observed rank); sails = 1.333 x the
  Armed hull (BBO's sails / hull at Tiger; 1.20-1.35 over all seven). [estimate] BBO's own rank-to-rank growth (x1.4-1.6) carried on
  would give a Nightmare of about 78,000 hull, four times our old ladder and above the documented lured bosses: not used.
* Experience: hits pay 5 EXP a point of hull **and sail** damage (up to what the ship has left) and the sinking hull x 50 %.
  Lighter hulls but stronger sails left a fight's experience at 64-103 % of before and the fights 20-60 % shorter;
  `ExperiencePercent` per rank (rounded to 5) brings the experience per minute of fighting back to 97-104 % of before at
  every rank (a fight now pays 42-82 % of before).
* Kinds, elite / boss grades, armour, guns, crew, speed, silver, reputation, drops: unchanged.

## Old and new ladder

| Rank | Pirate | Old hull / sails | BBO Armed hull / sails | New hull / sails | New Armed hull / sails | Hull new / old | EXP % (per fight kept -> per minute kept) | Source |
|---|---|---|---|---|---|---|---|---|
| 1 | Peg Leg | 380 / 300 | 400 / 480 | 310 / 480 | 403 / 480 | 0.82 | 115 -> 95 | BBO (Atlas) |
| 2 | Iron Hand | 1,000 / 390 | 650 / 830 | 500 / 830 | 650 / 830 | 0.50 | 135 -> 70 | BBO (Atlas) |
| 3 | Steel Tooth | 1,840 / 610 | 1,000 / 1,300 | 770 / 1,300 | 1,001 / 1,300 | 0.42 | 155 -> 65 | BBO (Atlas) |
| 4 | Golden Eye | 2,700 / 900 | 1,600 / 2,080 | 1,230 / 2,080 | 1,599 / 2,080 | 0.46 | 140 -> 65 | BBO (Atlas) |
| 5 | Jackal | 3,660 / 1,320 | 2,250 / 3,030 | 1,730 / 3,030 | 2,249 / 3,030 | 0.47 | 140 -> 70 | BBO (Atlas) |
| 6 | Falcon | 4,600 / 1,720 | 3,450 / 4,580 | 2,650 / 4,580 | 3,445 / 4,580 | 0.58 | 115 -> 70 | BBO (Atlas) |
| 7 | Tiger | 5,720 / 2,460 | 5,650 / 7,530 | 4,350 / 7,530 | 5,655 / 7,530 | 0.76 | 95 -> 75 | BBO (Atlas) |
| 8 | Skeleton | 7,160 / 3,780 | - | 5,450 / 9,440 | 7,085 / 9,440 | 0.76 | 100 -> 80 | BBO curve [estimate] |
| 9 | Devil | 8,820 / 5,520 | - | 6,710 / 11,630 | 8,723 / 11,630 | 0.76 | 110 -> 90 | BBO curve [estimate] |
| 10 | Hades | 10,800 / 7,980 | - | 8,210 / 14,220 | 10,673 / 14,220 | 0.76 | 115 -> 95 | BBO curve [estimate] |
| 11 | Scorpion | 13,320 / 11,100 | - | 10,130 / 17,550 | 13,169 / 17,550 | 0.76 | 125 -> 100 | BBO curve [estimate] |
| 12 | Terror | 15,320 / 12,760 | - | 11,650 / 20,180 | 15,145 / 20,180 | 0.76 | 125 -> 100 | BBO curve [estimate] |
| 13 | Nightmare | 17,620 / 14,680 | - | 13,400 / 23,220 | 17,420 / 23,220 | 0.76 | 125 -> 100 | BBO curve [estimate] |

What follows from the ladder (all built by `SeaContent.Pirate`): encounters, battlefields (rings and flagships, elite x2),
sea instances (fleets, elites, bosses x5), ambient traffic (trade ships, convoys, patrols: their rank's stats scaled by
captain level), navy ships. Not changed: lured and world bosses with a documented hull, drifting wrecks, the two hand-placed
ships of seanpcs.json (901/902), siege barbettes and defenders.

## Fight length and experience (SeaBattleSim)

`SeaBattleSim` (the server's own formulas; now also tracks the pirate's sails and the experience). Captain = the warship level
that meets the rank without cargo (rank - 1, at most 9; Sea Battle level 10 x the ship level), standard guns of its grade,
round shot; 100 seeded duels per row. "Won" = sank, drove off or took her by boarding. EXP = mean Sea Battle experience of the
won fights; the last column the same captain made unsinkable (the test's measure: every fight runs to the end).

| Rank | Kind | Warship | Hull / sails | Won % | Seconds (won fights) | EXP per won fight | EXP, unsinkable captain |
|---|---|---|---|---|---|---|---|
| 1 Peg Leg | Smuggling | 0 | 304 / 300 → 248 / 480 | 100 → 100 | 74 → 62 | 2,569 → 2,460 | 2,568 → 2,465 |
| 1 Peg Leg | Raiding | 0 | 380 / 300 → 310 / 480 | 99 → 100 | 89 → 72 | 3,058 → 2,940 | 3,061 → 2,945 |
| 1 Peg Leg | Armed | 0 | 494 / 300 → 403 / 480 | 1 → 30 | 82 → 80 | 3,460 → 3,601 | 3,412 → 3,585 |
| 2 Iron Hand | Smuggling | 1 | 800 / 390 → 400 / 830 | 100 → 100 | 42 → 21 | 5,364 → 4,990 | 5,376 → 4,983 |
| 2 Iron Hand | Raiding | 1 | 1,000 / 390 → 500 / 830 | 100 → 100 | 52 → 27 | 6,162 → 6,010 | 6,183 → 6,022 |
| 2 Iron Hand | Armed | 1 | 1,300 / 390 → 650 / 830 | 100 → 100 | 69 → 34 | 7,234 → 7,527 | 7,241 → 7,490 |
| 3 Steel Tooth | Smuggling | 2 | 1,472 / 610 → 616 / 1,300 | 100 → 100 | 38 → 15 | 9,346 → 9,029 | 9,346 → 9,238 |
| 3 Steel Tooth | Raiding | 2 | 1,840 / 610 → 770 / 1,300 | 100 → 100 | 47 → 19 | 10,823 → 10,775 | 10,814 → 10,874 |
| 3 Steel Tooth | Armed | 2 | 2,392 / 610 → 1,001 / 1,300 | 100 → 100 | 60 → 25 | 13,602 → 13,413 | 13,632 → 13,557 |
| 4 Golden Eye | Smuggling | 3 | 2,160 / 900 → 984 / 2,080 | 100 → 100 | 34 → 15 | 13,813 → 13,209 | 13,737 → 13,288 |
| 4 Golden Eye | Raiding | 3 | 2,700 / 900 → 1,230 / 2,080 | 100 → 100 | 42 → 19 | 16,020 → 15,550 | 16,031 → 15,631 |
| 4 Golden Eye | Armed | 3 | 3,510 / 900 → 1,599 / 2,080 | 100 → 100 | 48 → 25 | 18,959 → 19,661 | 18,992 → 19,607 |
| 5 Jackal | Smuggling | 4 | 2,928 / 1,320 → 1,384 / 3,030 | 100 → 100 | 31 → 14 | 19,325 → 17,828 | 19,302 → 18,155 |
| 5 Jackal | Raiding | 4 | 3,660 / 1,320 → 1,730 / 3,030 | 100 → 100 | 38 → 17 | 22,005 → 21,966 | 22,154 → 21,799 |
| 5 Jackal | Armed | 4 | 4,758 / 1,320 → 2,249 / 3,030 | 100 → 100 | 44 → 23 | 26,476 → 27,154 | 26,423 → 27,268 |
| 6 Falcon | Smuggling | 5 | 3,680 / 1,720 → 2,120 / 4,580 | 100 → 100 | 27 → 17 | 24,420 → 23,903 | 24,554 → 23,968 |
| 6 Falcon | Raiding | 5 | 4,600 / 1,720 → 2,650 / 4,580 | 100 → 100 | 34 → 20 | 28,574 → 28,243 | 28,524 → 27,629 |
| 6 Falcon | Armed | 5 | 5,980 / 1,720 → 3,445 / 4,580 | 100 → 100 | 38 → 27 | 32,775 → 35,163 | 32,888 → 35,028 |
| 7 Tiger | Smuggling | 6 | 4,576 / 2,460 → 3,480 / 7,530 | 100 → 100 | 26 → 18 | 33,000 → 29,237 | 32,995 → 29,219 |
| 7 Tiger | Raiding | 6 | 5,720 / 2,460 → 4,350 / 7,530 | 100 → 100 | 32 → 23 | 37,502 → 35,843 | 37,548 → 35,759 |
| 7 Tiger | Armed | 6 | 7,436 / 2,460 → 5,655 / 7,530 | 100 → 100 | 37 → 32 | 43,928 → 46,746 | 43,693 → 47,057 |
| 8 Skeleton | Smuggling | 7 | 5,728 / 3,780 → 4,360 / 9,440 | 100 → 100 | 26 → 18 | 44,553 → 38,154 | 44,638 → 37,897 |
| 8 Skeleton | Raiding | 7 | 7,160 / 3,780 → 5,450 / 9,440 | 100 → 100 | 32 → 23 | 53,130 → 46,566 | 53,144 → 46,610 |
| 8 Skeleton | Armed | 7 | 9,308 / 3,780 → 7,085 / 9,440 | 100 → 100 | 33 → 32 | 55,537 → 65,219 | 55,482 → 65,110 |
| 9 Devil | Smuggling | 8 | 7,056 / 5,520 → 5,368 / 11,630 | 100 → 100 | 26 → 18 | 59,527 → 50,895 | 59,739 → 50,557 |
| 9 Devil | Raiding | 8 | 8,820 / 5,520 → 6,710 / 11,630 | 100 → 100 | 32 → 22 | 70,709 → 62,288 | 70,760 → 61,987 |
| 9 Devil | Armed | 8 | 11,466 / 5,520 → 8,723 / 11,630 | 100 → 100 | 32 → 32 | 71,507 → 89,242 | 71,473 → 88,674 |
| 10 Hades | Smuggling | 9 | 8,640 / 7,980 → 6,568 / 14,220 | 100 → 100 | 24 → 17 | 74,951 → 64,864 | 75,824 → 64,473 |
| 10 Hades | Raiding | 9 | 10,800 / 7,980 → 8,210 / 14,220 | 100 → 100 | 32 → 22 | 93,727 → 80,500 | 93,477 → 80,157 |
| 10 Hades | Armed | 9 | 14,040 / 7,980 → 10,673 / 14,220 | 100 → 100 | 32 → 32 | 94,998 → 116,235 | 94,703 → 116,034 |
| 11 Scorpion | Smuggling | 9 | 10,656 / 11,100 → 8,104 / 17,550 | 100 → 100 | 31 → 22 | 95,709 → 87,154 | 96,436 → 87,017 |
| 11 Scorpion | Raiding | 9 | 13,320 / 11,100 → 10,130 / 17,550 | 100 → 100 | 37 → 28 | 110,789 → 106,672 | 110,969 → 106,194 |
| 11 Scorpion | Armed | 9 | 17,316 / 11,100 → 13,169 / 17,550 | 22 → 100 | 42 → 37 | 125,438 → 137,449 | 125,850 → 137,850 |
| 12 Terror | Smuggling | 9 | 12,256 / 12,760 → 9,320 / 20,180 | 100 → 100 | 36 → 27 | 109,038 → 103,853 | 108,664 → 103,742 |
| 12 Terror | Raiding | 9 | 15,320 / 12,760 → 11,650 / 20,180 | 88 → 100 | 42 → 32 | 125,796 → 121,419 | 127,301 → 121,174 |
| 12 Terror | Armed | 9 | 19,916 / 12,760 → 15,145 / 20,180 | 0 → 0 | 0 → 0 | 0 → 0 | 144,295 → 156,401 |
| 13 Nightmare | Smuggling | 9 | 14,096 / 14,680 → 10,720 / 23,220 | 100 → 100 | 42 → 32 | 122,877 → 120,584 | 123,308 → 120,717 |
| 13 Nightmare | Raiding | 9 | 17,620 / 14,680 → 13,400 / 23,220 | 0 → 93 | 0 → 37 | 0 → 138,704 | 148,304 → 138,963 |
| 13 Nightmare | Armed | 9 | 22,906 / 14,680 → 17,420 / 23,220 | 0 → 0 | 0 → 0 | 0 → 0 | 165,886 → 184,910 |

Reading:

* **Experience per fight** was kept at first (98-102 % per rank, the "EXP per won fight" column above, with the first
  EXP % of each rank); it is now lowered so that the experience per minute of fighting is kept: see the next section.
* **Fights are shorter**: 40-60 % shorter at ranks 2-6 against the matching warship (e.g. Steel Tooth raider 47 -> 19 s),
  10-30 % shorter from Tiger up, Peg Leg 89 -> 72 s on the starter ship. With the experience per fight kept, the
  experience per minute of *fighting* rose (up to 2.4x at ranks 2-6); the per-minute decision below brings it back.
* **Difficulty** order is kept: the starter ship still wins 100 % against Peg Leg Smuggling / Raiding and 0 % against
  ranks 2-4; every warship level still wins 100 % against the rank it meets. Peg Leg Armed (battlefield rings) is now 30 %
  for the starter ship (was 1 %): **driven off, not sunk** (docs/sea-combat.md 6c; quests count sunk ships only). The top ranks are easier for a level-9 warship: Scorpion Armed 22 -> 100 %, Terror Raiding
  88 -> 100 %, Nightmare Raiding 0 -> 93 % (Terror / Nightmare Armed stay 0 %).
* Pirates deal the same damage per volley; shorter fights mean less hull lost per fight (lower repair bills).

## Decision: experience per minute of fighting (2026-12-21)

Owner decision: with the shorter fights, keeping the experience *per fight* made ranks 2-6 pay up to about 2.4x the Sea
Battle experience per minute of fighting (slow, journey-first game: no inflated XP). Each rank's `ExperiencePercent` is
lowered so that the experience per minute of fighting matches the old ladder (before 4a6e693). Ranks 1 and 7-13 were
meant to stay if already within ~15 %, but they were 122-128 % of before, so they come down too (less than ranks 2-6).

Measure (`SeaBalanceTests.Experience_per_minute_of_fighting_stays_where_it_was_when_the_ladder_follows_BBO`): the warship
level that meets the rank without cargo, made unsinkable so every fight runs to its end, 100 seeded duels per kind; per kind
the mean experience of the won fights over their mean seconds; the rank's value is the mean of Smuggling, Raiding and Armed.
The old ladder's values are in the test (`ExperiencePerMinuteBefore`, measured on seacombat.json of 4a6e693^); the test
holds every rank within 85-115 % of them. New `ExperiencePercent` = the per-fight one x before / after, rounded to 5.

| Rank | Pirate | Seconds old -> new | EXP per fight: old / per fight kept / now | EXP per minute: old / per fight kept / now | Now / old per minute | EXP % |
|---|---|---|---|---|---|---|
| 1 | Peg Leg | 92 -> 74 | 3,014 / 2,998 / 2,477 | 1,978 / 2,429 / 2,007 | 101 % (was 123 %) | 115 -> 95 |
| 2 | Iron Hand | 55 -> 28 | 6,267 / 6,165 / 3,197 | 6,906 / 13,420 / 6,959 | 101 % (was 194 %) | 135 -> 70 |
| 3 | Steel Tooth | 48 -> 20 | 11,264 / 11,223 / 4,706 | 14,057 / 33,321 / 13,971 | 99 % (was 237 %) | 155 -> 65 |
| 4 | Golden Eye | 41 -> 20 | 16,253 / 16,175 / 7,507 | 23,734 / 49,691 / 23,063 | 97 % (was 209 %) | 140 -> 65 |
| 5 | Jackal | 38 -> 18 | 22,626 / 22,407 / 11,204 | 36,096 / 74,860 / 37,430 | 104 % (was 207 %) | 140 -> 70 |
| 6 | Falcon | 33 -> 21 | 28,655 / 28,875 / 17,576 | 51,938 / 84,123 / 51,204 | 99 % (was 162 %) | 115 -> 70 |
| 7 | Tiger | 32 -> 25 | 38,079 / 37,345 / 29,483 | 72,530 / 91,931 / 72,576 | 100 % (was 127 %) | 95 -> 75 |
| 8 | Skeleton | 30 -> 24 | 51,088 / 49,872 / 39,898 | 101,614 / 123,932 / 99,145 | 98 % (was 122 %) | 100 -> 80 |
| 9 | Devil | 30 -> 24 | 67,324 / 67,073 / 54,877 | 134,603 / 168,428 / 137,804 | 102 % (was 125 %) | 110 -> 90 |
| 10 | Hades | 29 -> 24 | 88,001 / 86,888 / 71,777 | 179,878 / 220,756 / 182,362 | 101 % (was 123 %) | 115 -> 95 |
| 11 | Scorpion | 37 -> 29 | 111,085 / 110,354 / 88,285 | 180,821 / 230,993 / 184,798 | 102 % (was 128 %) | 125 -> 100 |
| 12 | Terror | 43 -> 34 | 126,753 / 127,106 / 101,687 | 176,996 / 225,258 / 180,211 | 102 % (was 127 %) | 125 -> 100 |
| 13 | Nightmare | 50 -> 40 | 145,833 / 148,197 / 118,559 | 174,813 / 222,109 / 177,689 | 102 % (was 127 %) | 125 -> 100 |

What follows:

* A won fight now pays 42-82 % of the old ladder's experience (ranks 2-6 about half), the same experience per minute of
  fighting. Per hour of play the encounter cooldown (120 s), sailing, repairs and battlefield respawns (90-180 s) are not
  shorter, so experience per hour of play at ranks 2-6 is somewhat **below** the old ladder (the fixed waits between
  fights now weigh more). Levers if that is too slow: shorter respawns or cooldowns, not the EXP %.
* `ExperiencePercent` scales every hit, ram, the sinking and the bots' quest sinkings (unchanged code); elite x3 and boss x10
  on the sinking stay on top; lured / world bosses with a documented hull stay at 100 %.
* Silver, reputation and drops per sinking: unchanged (more sinkings per minute of fighting than the old ladder).

## Boarding, silver, drops

* Boarding deck: a blow at the steering wheel is WheelMax x WheelHitPermille (BoardingRules; the wheel has the hull's points,
  BBO, since 2026-12-21: it was the mast with the sails' points), so a sturdier ship takes the same number of blows: deck
  fights are as long as before.
* Raiders still board on crew (130 % of yours) and time (45 s) or your hull below 50 %: since fights are shorter, fewer
  raiders reach the 45 s mark before they sink or flee.
* Silver, reputation, cloth / goods / drawing / treasure-map drops and the elite / boss loot tables are per sinking:
  unchanged per fight.

## Conflicts

* docs/research-battlefields-070.md says BBO numbers "must not be used raw" (BBO monster HP is 2x 0.70). For ships BBO is
  0.3-0.8x our old ladder at every rank, so no 2x inflation is seen there; owner decision: use BBO's values (not halved).
* Models: BBO's Peg Leg Armed Ship is model 2011032 (our Iron Hand's), Iron Fist 2011034 (our Steel Tooth's), Steel Tooth
  2011028 (our Golden Eye's), Golden Eye 2011029 / 2011020, Jackal 2011013 / 2011035, Falcon 2011005, Tiger 2011036.
  Our models are kept (0.70 ships; not part of this change).
* BBO's "Iron Fist" is our "Iron Hand" (0.70 name key IDName00005020).
* BBO's "Crete Island Pirate ship" (Realship9067) and "Faial Island Pirate ships" (realship003), 3,735 / 4,931 on model
  2011034, match none of our ships by name; our Crete flagship (rank 4 Armed elite) is now 3,198 / 4,160, close to it.
* Lured bosses keep their documented hull (e.g. Barbarossa II, rank 4: 4,615 / 14,957); the ladder's rank-4 Armed boss grade
  would now give 7,995 / 10,400 (sea instance bosses use the grade).

## Open

* Experience per minute of fighting: decided (see "Decision: experience per minute of fighting").
* Silver per minute of fighting at ranks 2-6 is up (more sinkings per minute, silver per sinking unchanged); not changed here.
* In-game check: see the rc10 final-pass checklist (in-game checks, own ports).
