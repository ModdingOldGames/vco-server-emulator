# Bounty boards

Repeatable work in every city (OpenVCO design, not 0.70; owner request 2026-12-22). Two boards in each of the
25 cities, each in its own fitting place: the **Bounty Board** (three sea and three land bounties: easy, medium, hard) and the **Craft Order Board**
(one order for each craft). Everything is an estimate of this remake; the tuning is in `data/game/bounties.json` "Rules".

## Where things are

| What | Where |
|---|---|
| Places of the boards | `data/game/bounty-boards.json` (`Facing` in tenths of a degree; `Wall` = hangs on a wall, `Y` its lower edge; `Beside` = bench, barrel or crate next to it), `Data/BountyBoards.cs` |
| Tuning, proper names by culture | `data/game/bounties.json`, `Data/BountyRules.cs` |
| Writing the sheets, strength, pay, targets | `Sessions/BountyDirectory.cs` |
| Taking, claiming, handing in, quest log | `Sessions/ClientSession.Bounties.cs` |
| Epithets, stories, order texts (templates) | `Sessions/BountyTexts.cs` |
| The private ship | `Sessions/SeaWorld.Bounties.cs` |
| Saved state | `Persistence/CharacterRecord.Bounties.cs` |
| Client window | `OpenVCO2007Client/Assets/OpenVCO/Runtime/UI/Panels/BountyBoardPanel.cs`, `BountyPortraits.cs`; art by `tools/bounty-board-art/make_art.py` |
| Player's guide / Codex page | `docs/guides/bounty-boards.md` |
| Tests | `BountyBoardTests`, `BountyBalanceTests`, `BountyBoardPlacementTests` |

## The boards

- **Places.** Chosen by eye, city by city, where townsfolk would hang a notice (`Near` in the file names it): 48 of the 50 hang flat
  on a wall of a guild, warehouse, gate, market or workshop. Two stand free, because no wall fits: the London bounty board (the wall
  behind it leans) and the craft order board of Jejudo (by the shipyard's scaffold). The two boards of a city need not be neighbours.
- **Rules for a place.** Parallel to the wall and right on it, never across a window, door, arch or decorated front, the street in front
  free, the sheets at eye level (lower edge 0.45 to 0.85 m above the ground). `BountyBoardPlacementTests` checks what a rule can check: a
  wall behind the whole width and height, a reader's place in front that the arrivals reach, clear of doors, NPCs and guard loops, the
  Find NPC list (group Quest givers) and the way there. Windows and looks are checked by eye: look at a new place before you keep it.
- Models of our own (docs/models.md 10) in the style of the houses (`BountyBoards.ModelOf`): 4990003 / 4990004 in Istanbul, Beirut,
  Alexandria, Tripoli and Algiers, 4990005 / 4990006 in Beijing, Seoul, Jejudo and Ulleung, 4990001 / 4990002 in the other 16.
  The first of a pair is the bounty board; the flat wall version of each has an id 10 higher (4990011 to 4990016). An original client is sent the 0.70 training target 4000254 and the cloth rack 4001110;
  0.70 has no notice board that draws as a scene object (4002032 is MODELTYPE 9 and draws nothing).
- A click walks up to the board and opens a window of our own; there is no NPC dialogue. The original 0.70 client sees an
  ordinary object and gets the sheets read out in its message window; it can take and claim with the same commands.

## The day

- Each character has its own sheets, per city, written when he first reads that board on that day. At midnight, server time, every sheet that
  is not taken is written anew.
- A taken sheet stays valid through the reset, a relog and a server restart, until it is claimed or given up.
- A bounty of one slot (for example "sea, easy") can be held once over all cities, so at most six bounties and six orders.
- Claimed: the sheet is torn off and the slot gets a new one at once. Given up: the same sheet returns, so giving up is no way to roll for a better one.
- Claims and hand-ins happen at the board that posted the sheet, within 9 m. That keeps the way back in the time a bounty takes.

## Targets

**One rule for every way in and out.** A target stands in the world only while its holder is in its scene. It is gone when he
travels, logs out, gives up or claims, and stands again with full health when he returns. Nothing of it is saved but the sheet.
Without a holder there is no target.

**Whose it is.** Only the holder and the people of his party see it, hit it or are hit by it. Every other session is never told
that it exists: strangers, bots, pets, bot ships, guards and the simulated population. The check is one function
(`BountyTarget.Sees`), asked by the scene packets, targeting, area attacks, pets, monster aggression and `SeaWorld.FindFor` /
`Engage`. Bots that hunt a region's pirate ranks and named captains go through those two, so they cannot find a bounty ship.
- A bot in the holder's own party joins only once **the holder himself** has struck the target or been struck. (Reading of the
  request; to be confirmed by the owner.)
- Bots get no sheets: a board does not answer them.
- A kill by the party is the holder's kill. The members share the ordinary kill experience as always; the reward is the holder's.
- A target gives the experience of its kill (at sea half of an ordinary ship's), no silver, and does not count for other quests, titles or the
  exploration log.

**Land.** Ordinary monsters of wild scenes: suburbs, islands and the four first floors a lone captain enters without an entry
article (1508018, 1505005, 1503018, 1048020). No towns, docks, colonies, guards, summoned or tamable animals or bosses. The spot
is near a home of the ground's monsters, on ground players can walk to, 30 m from every way
in and 20 m from every NPC.

**Variety** (`HauntsFor`, `LandBounty`; `BountyVarietyTests`). A target has the strength of its own level, whatever its kind is
elsewhere, so a ground may be tamer than the target but no local near it is more than 6 levels above. Small game (hares, foxes, goats, bees,
frogs, bats) stays within 15 levels of its kind; people, the dead, spirits and beasts of prey may outgrow theirs. From level 8 on
`bounties.json` "Wanderers" adds kinds that hide where they have no home: pirates nearly everywhere, Vikings in the north and the
Atlantic, tomb raiders round the Mediterranean and in India, barbarians and fox spirits in East Asia, and so on. The nearest grounds
that together offer 24 choices on 4 grounds are drawn from, the nearer the likelier; a board mixes people and beasts and spreads its places.
- A board shows three different kinds. No board names a kind that a neighbouring board (the two nearest cities, both ways) shows the same day.
- A board does not name the same kind at the same place twice within seven days (`BountyLog.Posted`, saved with the character).
- Where a level has too little for all of it, the neighbours' rule gives way first. The test (all boards read every day for a week) never needed that.

| level | before: grounds and kinds a board drew from (all cities) | now: kinds / grounds in a week, all cities | one city's week: kinds |
|---|---|---|---|
| 10 | 1-3 grounds, 1-10 kinds | 31 / 10 | 15-20 on 4-7 grounds |
| 20 | 1-3 grounds, 1-13 kinds | 31 / 12 | 14-20 on 4-9 grounds |
| 30 | 1-3 grounds, 4-15 kinds | 37 / 13 | 15-21 on 4-9 grounds |
| 40 | 1-3 grounds, 3-16 kinds | 39 / 17 | 15-21 on 3-9 grounds |
| 50 | 1-3 grounds, 6-15 kinds | 49 / 16 | 16-21 on 4-7 grounds |
| 60 | 1-3 grounds, 1-16 kinds | 47 / 21 | 16-21 on 4-7 grounds |
| 70 | 1-3 grounds, 1-13 kinds | 53 / 24 | 16-21 on 4-6 grounds |
| 80 | 2-3 grounds, 6-9 kinds | 53 / 24 | 17-21 on 4-7 grounds |
| 90 | 1-3 grounds, 4-10 kinds | 55 / 24 | 16-21 on 4-7 grounds |
| 100 | 2-3 grounds, 6-9 kinds | 55 / 24 | 16-21 on 4-7 grounds |
| 110 | 2-3 grounds, 6-7 kinds | 55 / 24 | 16-21 on 4-7 grounds |
| 120 | 1 grounds, 3 kinds | 55 / 24 | 16-21 on 4-7 grounds |

**Sea.** Open water on the world map off a port whose pirates have the wanted rank, 45 units or more from every port mark. The
ship sets on the captain as any pirate does and the fight takes place on the open sea. She does not flee. If he escapes she lies in
wait again after 45 s. An easy ship never boards: a starter crew cannot hold a deck. Taking her by boarding counts as sinking her.

**Kinds.** `bounties.json` "Kinds" sorts the ordinary wild kinds into 17 natures (small animal, bird, fox, horned, brute, predator, frog, swarm,
crawler, bat, lizard, serpent, human, savage, undead, enchanted, spirit). A kind that is not listed is never a target: tamable animals, event
monsters, bosses and single named ones. Among the kinds that suit the ground and level the believable ones (bandits, savages, predators, the
dead) are drawn more often than hares and pheasants, and a kind another sheet shows less often.

**Names and stories.** One proper name of the region's culture (10 lists: men, women, beasts), without a title or epithet of its own, in one
epithet template of its nature (women have their own, as the translations inflect them); for half of the targets a speciality that shifts strength
without adding any; and a reason that suits the nature (`BountyTexts.Natures`): foxes empty hen houses, goats trample barley, the dead walk
when the lamps go out. No sheet of a board repeats a reason or proper name while others are free. Stories say "near Lisbon", not "near Lisbon
Suburb" ("StoryPlaces"). All templates, kinds and whole pirate ship names ("Black Sea Hades Smuggling Ship", also seen at sea) are in the
translation tables; proper names are kept. `BountyTextTests` fails on any English word left in a name, kind, place or story in the five languages.

**Captains' ships.** Each captain flies his own sail cloth (10 of 0.70) and one of its nine black flags, the same on the poster and at sea. The
hull keeps its colour: 0.70 ships have no recolouring the client can use.

## Strength and difficulty

- **Land strength**: 75 % best weapon skill, 25 % level of the best gear ever owned. **Sea strength**: the best hull, crew, guns, Sea Battle and
  Cannon Fight levels ever had. Both are kept peaks, measured whenever a board is read: selling or taking off gear or sailing a smaller ship brings no easier target.
- Land targets stand 0, 2 and 4 levels above that. Their hit points and attack are set per strength row (`LandAttackPercent`: `Percent`
  for the attack, `HpPercent` for the hit points, percent of the median monster of the target's level; straight lines between the rows;
  `LandHpPercent` 220 / 360 / 520 only for a row without `HpPercent`). **Refit 2026-12-28** (fight measurement, branch `fight-measure`,
  `Bounty_own_board_refit` with `FIGHT_FIT_SWORD=1`, `out/small-proof/sword-fit.tsv`; `OverlandFightSim` without recovery in a fight, with the gear skills' extra
  damage, critical hits and parry (expeditions-design 870a49ee8), checked against real server fights at 75: sword 18 % real / 16 % simulated,
  falchion 94 / 94 %). Each weapon's captain fights the sheets of his own board rating, at the
  level where that rating reaches the row:
  - the blow rises from easy to hard in every row (the earlier fit had easy hitting hardest and hard softest in every row);
  - easy keeps 220 % hit points and strikes as hard as medium: every weapon wins it plain (no gear skills, no potions) nearly always;
  - fitted on the sword: medium so that the plain sword wins about 65 %, hard so that the sword with gear skills and potions (lasting
    below 80 %, an instant 500 HP one below 40 %) wins about 60 %;
  - axe and gun at least about 35 % (medium plain) and 25 % (hard, everything used) on their own boards; where they would fall
    below, the sheet gets softer (rows 13 and 16); the falchion may win more (its original attack and +20 % stance);
  - the board rates an axe or gun captain lower than a sword captain of the same level (stance and gear in the rating), so he fights
    and is paid for lower sheets: an axe captain needs level 84, a gun captain level 108 for the sheets of strength 76. He wins them
    nearly always; by the formula he earns 2-8 % more an hour than the sword captain there; since the sword loses about a third of medium and hard fights and the axe and gun almost none, in play they earn clearly more (an owner question for the rating);
  - rows 2-8: hard at most twice today's hit points and about 2 minutes a fight;
  - the gun rows wait for the corrected gunner walking (`OverlandFightSim` on `expeditions-design` 9d78aedf1).
  The pay follows the formula below (a longer estimated fight pays more, the same share of hunting an hour).
- Sea targets: the ship rank the captain beats in 90, 70 and 45 of 100 duels of `SeaBattleSim`.
- Checked with real fights on a test server (`Real_fights_against_easy_pirates`, `OPENVCO_SEA_FIGHTS=24`; the client's sea autopilot, a starter
  ship of 400 hull and 2 guns, no retreat): level 1 with 30 sailors 24 of 24 won,
  level 1 with 10 sailors 24 of 24, level 8 24 of 24, level 16 46 of 48 (118 of 120, 98 %; 104-113 s a fight). The duel simulation counts on 90 %, so
  it errs on the safe side and stays as it is. The losses seen before came from boarding, which easy ships no longer do
- What it means: easy is won without anything, medium needs care, hard needs gear skills and potions (the refit above).

## Reward

Fixed when the sheet is written and shown on it: experience and silver only, never articles.

`reward = share x (half the time of the way out + estimated fight + 30 s) x what ordinary hunting pays in that time`

The share is 70, 80, 90 % on land and 55, 65, 75 % at sea. Half of the way, because three bounties can be done on one trip.
"Ordinary hunting" is the median monster of the level, or the plain pirate of the captain's rank, one after another.

### Measured (`Difficulty_and_pay_fit_the_level`; the way there and back included)

Land, experience an hour as a share of hunting, one bounty at a time, and all three on one trip:

| Level | Hunting XP/h | Hunting silver/h | Easy | Medium | Hard | Land trio | Sea trio | Silver/h easy / medium / hard |
|---|---|---|---|---|---|---|---|---|
| 1 | 118,800 | 7,830 | 22 % | 30 % | 39 % | 66 % | 73 % | 1,734 / 2,320 / 3,008 |
| 8 | 167,520 | 10,840 | 20 % | 28 % | 36 % | 60 % | 73 % | 2,224 / 3,005 / 3,879 |
| 16 | 405,051 | 24,236 | 21 % | 30 % | 40 % | 65 % | 80 % | 5,625 / 6,736 / 7,859 |
| 26 | 917,640 | 43,200 | 22 % | 29 % | 39 % | 61 % | 71 % | 9,666 / 11,983 / 15,056 |
| 38 | 1,675,080 | 62,820 | 22 % | 27 % | 36 % | 57 % | 67 % | 13,919 / 16,985 / 25,166 |
| 50 | 2,644,200 | 98,640 | 22 % | 27 % | 35 % | 55 % | 66 % | 23,208 / 26,596 / 38,782 |
| 70 | 5,214,240 | 265,980 | 22 % | 27 % | 33 % | 49 % | 62 % | 51,482 / 73,054 / 89,647 |
| 92 | 8,338,320 | 721,800 | 23 % | 27 % | 32 % | 48 % | 65 % | 151,392 / 196,503 / 229,427 |
| 120 | 12,421,347 | 1,075,244 | 23 % | 27 % | 30 % | 45 % | 51 % | 247,925 / 286,680 / 324,998 |

Sea hunting pays (experience / silver an hour): level 1-8 35,546 / 2,157; 16 52,754 / 7,858; 26 116,846 / 23,434; 38 256,074 / 42,811; 50 275,389 / 46,006; 70 471,129 / 57,226; 92 889,814 / 87,125; 120 1,676,032 / 135,679 (2026-12-25, raiders
with 78 % of their former hull). A single sea bounty pays about 21-39 % of that.
Experience in a sea fight comes from the hull shot away, so the hull a captain is given on top is left out of it (`ShipOf`): it makes him
harder, not richer, and the poster pays the difference up to the share above. The test fails above 100 % for any trio.

Of 1,350 sheets (every city, nine levels) all were valid; the way out takes 197 s in the median, 400 s at 90 %, 978 s at most.

## Craft orders

- **Crafts**: the six of the Compose window: Sewing, Foundry, Alchemy, Ship-building, Mining (smelting) and Timber-felling (sawing). Fishing and
  planting only gather. A craft the character has not learned hangs as a locked, faded sheet that names the skill (rather than a
  beginner's order: without the skill nothing at all can be made).
- **What is asked**: never above the character's level in the craft, with a recipe he knows (or whose drawing is for sale) and materials anybody can get. At most 20 pieces, 5 for things that are worn.
- **What counts**: any matching article in the bag: made before or after, bought or traded. They are handed in and gone. (Owner decision
  2026-12-22; it replaced "only what was made after taking the order".)
- **Silver**: the lower of the shops' buying price and nine tenths of the cheapest way to buy the articles (shop, market price, open offers), checked again at
  hand-in. Buying for orders always loses silver.
- **Experience** goes to the craft: half of what making the articles teaches, for every order, however many a player hands in and whether
  he made or bought the articles. (Owner decision 2026-12-23: "if that is what player wants we let him". It replaced an experience pool;
  old saves may still carry its two numbers, which are ignored.) Somebody who only buys and hands in pays for it: with an order every ten
  minutes on each of the six sheets for six hours he loses 124,000 silver at craft level 5, 600,000 at 45 and 1,315,000 at 110, and earns
  about 3,700, 160,000 and 421,000 experience an order.

## Quest log and navigation

Bounties are listed in the quest log in a group of their own with the place as a link. The link and "Go there" use the ordinary journey (walk, docker,
sea lane, world map, instance entrance). At sea it ends when the pirate opens the battle.

## The window

Planks, sheets, seals, stamps and emblems are drawn by `make_art.py` (our own work, no source pictures). Portraits are rendered from the player's own 0.70 models
and turned to ink; article icons come from the 0.70 install. Difficulty is a word on a wax seal with one to three
stars, not colour alone. The window shows itself when pictures and portraits are ready. Disabled buttons say why.

## Owner decisions open

1. A party bot helps only after the holder's first blow. Right?
2. The stand-in models until ours are made.
