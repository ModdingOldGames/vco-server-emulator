# BBO deep research: quests, guild tasks, standing, NPCs and doors

Source: the research character's BBO live log (BBO-DeepResearch, read-only). Session ids are rows of the checkpoint file.
The rule of the other files here holds: 0.70 and 2005-2009 sources win, BBO fills gaps, inflated BBO rewards are only written
down. Dialogue is described in our own words. No game code or data was changed with this file.

## Checkpoint 20261225T0655Z

Data: `checkpoints/research-20261225T0655Z.sqlite`, sessions 255-805 (the checkpoint before ended at 254). Where an older
session is the only sample it is named. The second character's checkpoint (BBO-Gatherer) visited only Seville and Athens, so
it adds no places. Its quests, NPCs and standing were not read.

Tables in `data/game/research-070/bbo/`:
`ares_objectives_070_vs_ours.csv`, `bbo_quest_waits_20261225.csv`, `bbo_arrivals_20261225.csv`, `bbo_npcs_doors_20261225.csv`.
Payments per hand-in: `docs/research/bbo-measured/live-2026-12-24/guild_payments.csv` and `xp_quests.csv`.

BBO's counters rise by twice the amount its reward notice states. The stated amount is the one compared below.

**State on 2026-12-25 (branch quest-fixes-1225): the plain faults named below are repaired; the tables keep the values of before
as "ours".** What was done, and what stays open, is in "Repairs" at the end of this file.

### Guild tasks: rewards

Each task was completed once. For 39 tasks BBO's silver, stated EXP, reputation and amity equal ours, and ours come from the
2005-2007 17173 table: 60102, 61101-61103, 61203, 61601-61603, 61801, 62201, 62203, 62404, 62406, 62407, 63301, 63303, 63401,
70701, 70801, 71201, 72201, 72202, 72204, 72402, 72403, 72405-72407, 73301-73303, 73401, 92401-92406, 92408. So that table is
a good source for the rest too. Articles are not part of that count (see below).

| Task | Ours | 17173 (2005-2007) | BBO (n=1 each) | Confidence |
|---|---|---|---|---|
| 61002 Purchase Goods, Bordeaux | 3,000,000 silver, 3,000,000 Eloquence, rep 130, amity 1 | 60,000 silver, 250,000 Sea Battle, rep 280, France +6, Sea Battle 31 | same as 17173 (session 641) | high: ours is a reward of an Aden merchant task, matched by id |
| 62405 Find Pilose Antler, Athens (hand-made) | 300 silver, 500 EXP, rep 50 | 10,000, rep 80, 1 Low-level Healing Potion | same as 17173 | high |
| 62409 Kill Depressed Poet, Athens (hand-made) | 800 silver, 2,000 EXP, rep 50 | 50,000, rep 100, Greece +4, a gun drawing | 50,000, rep 100, Greece +4, a sword drawing | high; which drawing is open |
| 62401 Crab Pincers, Athens (hand-made) | 8,000 silver, 500 EXP, rep 50 | 8,000 and a novice battle suit | silver equal | medium |
| 62404 / 62406 / 62407 | no article | 4 cast-iron cannons / 1 Low-level Medic Kit / 1 Low-level Repair Kit | same as 17173 | high |
| 62408 Explorer's Difficult | 8,000, no article | 8,000 and a random level 21 weapon drawing | 10,000 and a Knight Cutlass drawing | medium |
| 62403 Task of Hides | 15,000 and a drawing | 15,000 and a random level 2 drawing | 2,000 and a drawing | 17173 wins |
| 73403 Pitiful Recruits, Algiers | rep 0, amity 0 | none listed | rep 250, Ottoman +6 | medium |
| 72404 Purchase Bananas (hand-made) | 1,400, 2,000 EXP, rep 100, amity 5 | - | 1,400, 3,000 EXP, rep 10, amity 1 | medium |
| 72408 / 72409 | amity 1 | 1 | 6 | 17173 wins |

### Guild tasks: what the player must do

The 0.70 client's own journal (`task.ini`) names the errand of every Ares task. For 25 tasks our objective is not that errand,
mostly a guessed parcel to another master. (A 26th, 64402, was changed on purpose: Reborn has no escort quests. 61602, 62407,
63002, 63006 and 63207 were renamed under the same rule, but their journal steps are plain letter or goods errands.) `docs/research/bbo-wiki-crossref-quests.md` section 9 already says that 56 Ares
tasks keep the title rule; the CSV now lists which of them are wrong and what the journal asks. BBO confirms eight:
60102, 61002, 61203, 61602, 61603 (three swordsmen, counter 1/3 to 3/3; ours one), 62402, 62403 (one hide, handed to Mahmoud
in Alexandria; ours five to the Athens master) and 62407.

Most people named stand in our world already: Mahmoud, Simbara, Jone, Ilene (0.70 journal: Irahnan), Grace, Helen, Arrigo,
Kadeer, Maroondah, Abba Bakery. Not found among our NPCs: Dysseus (name key IDName00005442, no position known), Leo the tailor
in Lisbon, Mudahsa.

A task is handed in where it was accepted. Only the repeatable pirate hunt (three smuggling ships of the local rank) can be
handed in at any Ares master. Ours is quest 16, which is hidden because it has no giver.

### Guild tasks: who gets them

17173 gives each Ares task a Sea Battle level (10, 15, 21, 31, 41, 71) and for the early ones a weapon skill of 1, 8 or 15.
Our Ares tasks had no gate then (since 2026-12-25 they have, see "Decisions"). `docs/design/quest-gaps.md` lists what this does: 61802 is worth 175
levels to a level 1 captain. BBO agrees with gates: at Sea Battle 31-32 the masters of Reykjavik, Amsterdam, Madeira, Las
Palmas and Dakar offered no task of their own, and Bordeaux offered nothing at 16 and 61002 at 32. The exact thresholds were not
measured in BBO.

### Storylines: waiting times

One BBO game hour is 60.0 real seconds (112 intervals, 1,487 game hours), so a game day is 24 minutes, as ours. Twelve story
steps refuse the player until a number of game days has passed. Seven of these are written in the 0.70 journal too: 5200300 (12
days), 5050200, 5100600 and 5150600 (2), 5440500 (3), 5130500 and 5430300 (1). The tightest trials: 5440500 refused at 71 and accepted at 72 game hours,
5150300 and 5430300 refused at 23 and accepted at 24. The wait runs from the step's start; passing midnight is not enough.
Our texts name most of these waits. Until 2026-12-25 the next step opened at once; now the seven of the journal wait ("Decisions").

### Storylines: rewards

One completion per chain, sum of the stated amounts. "Ours" is the sum over all steps of the chain, so chains with branches are
not directly comparable (504, 505, 510, 513, 515, 521 hold several stories).

| Chain | Ours: silver / EXP / rep / amity | BBO: silver / EXP / rep / amity |
|---|---|---|
| 506 | 160,000 / 400,000 / 600 / 0 | 80,000 / 200,000 / 300 / Merchant 5 |
| 507 | 50,000 / 200,000 / 200 / 5 | the same |
| 511 | 1,600 / 3,800 / 20 / 0 | 100,000 / 150,000 / 200 / Ottoman 5 |
| 512 | 900 / 121,000 / 20 / 0 | 200,000 / 120,000 / 120 / Ottoman 5 |
| 516 | 5,800 / 102,000 / 125 / 8 | 50,000 / 100,000 / 125 / Greece 5 |
| 518 | 8,200 / 5,500 / 200 / 5 | 80,000 / 150,000 / 200 / Greece 5 |
| 519 | 50,000 / 30,000 / 80 / 5 | the same |
| 520 | 800 / 5,303,000 / 150 / 10 | 0 / 5,300,000 / - / Portugal 10 |
| 526 | 101,400 / 306,000 / 800 / 0 | 100,000 / 300,000 / 800 / Portugal -5 |
| 529 | 31,200 / 165,000 / 500 / 0 | 50,000 / 100,000 / 200 / - |
| 537 | 11,600 / 8,700 / 20 / 0 | 2,500,000 / 7,500,000 / 450 / Ottoman 15 (two stories) |
| 543 | 300,000 / 1,150,000 / 200 / 0 | 900,000 / 1,150,000 / 800 / Merchant 10, England 5 (two stories) |
| 544 | 501,600 / 525,592 / 200 / 0 | 500,000 / 5,500,000 / 300 / England 3 (two stories) |

Not finished in BBO: 5100002, 5130002, 5230001, 5240001. The amity rewards of 511, 512, 526, 537, 543 and 544 were missing on our
side until 2026-12-25; that of 506 was already there. BBO's large EXP values are recorded, not proposed.

### Standing

* **Amity fades toward 50.** Without any deed, amity above +50 falls by 1 and amity below -50 rises by 1 for every 2 game days
  (48 minutes) online. Shortest gap between two steps: 0.80 h, never less, about 140 steps. Crete Pirates went from -96 to -50 and
  then stayed there; the Merchant Guild fell from 58 to 50 twice and stopped. Values between -50 and +50 never moved
  (England 33, Spain 30, Tunisia 40, Corsica -24). Greece stopped at 55, twice; why is open (perhaps the home nation).
  Time offline does not count. Ours: amity never fades.
* **Sinking a raider pleases the nation whose waters it is** in part of the cases: +1 Peg Leg, +2 Iron Hand, +3 Steel Tooth
  (14 gains: Netherlands, England, Sweden, Norway, Roman Empire). The pirate force loses the same amount.
* BBO keeps separate pirate forces: Crete, Corsica, Gibraltar, North Sea, Cape of Good Hope.
* Reputation per sunk raider: Peg Leg 3-5, Iron Hand 2-13, Steel Tooth 4-6. Pirate captains on land 4-10. Ours pays 10 per
  pirate level (`Economy.PirateReputationPerLevel`); the two were not matched rank by rank.
* Authenticating a discovery: 35 to 4,738 reputation (n=17).

### Doors and arrivals

* **Crete maze, second floor: our two stairs are swapped.** BBO: the stair at (111.0, 160.2) leads to the first floor and the one
  at (-201.8, -227.5) to the third. Going up from the first floor you arrive at (111.0, 139.5), coming down from the third at
  (-194.7, -227.1). Ours: link 50217 at (114, 146) goes to the third floor, link 50218 at (-201, -227) to the first, although the
  0.70 map mark there reads third floor, and 50216 and 50219 arrive at the wrong ends. One passage each way, plus the door
  names; the 0.70 mark settles it.
* **Madagascar Cave:** BBO enters at (1.9, 189.1) and leaves by a door at (-6.3, 206.6) (8 sightings of the door, one entry).
  Ours, both guessed: arrival (128.1, 49.6), exit (132.4, 48.3). BBO has a second entrance on the island at (136.2, -310.2).
* **Scene 1016014** is the boarding deck in BBO too: the character is there only after a grapple (9 passages). Our links 50502
  and 50556 give it an entrance in Barcelona Suburb that does not exist.
* The other 54 fallback links lead to scenes the character never entered. Scene 1900013 is the water of the battlefields, reached from
  marks on the chart. So this checkpoint settles two of the 56.
* Taverns, Goree and the first and third maze floors: our doors lie within 8 units of BBO's.
* Chart arrivals: BBO puts the ship about 4-6 units from the port's gate, ours stands 12-23 units from that spot. From the docks BBO goes
  straight to the high seas.

### NPCs

In the towns surveyed earlier no new NPC and no move of more than 8 units was seen, so `bbo_atlas_npcs_070.csv` stands. New are the
places it did not cover: three taverns, Goree, Madagascar and its cave (CSV). Ours stand within 4 units of BBO's for Ilene, Adatol,
Hasan, Ramesses, King, Priest Spike and the tavern keepers. The Adventurer master of Madagascar matches too. Ours have facings of 0 where BBO
gives one: the tavern keeper of Seville 346 degrees, of Dakar 271. BBO's teleporter, pirate king, recruiting and VIP NPCs are later additions.

### Events

* **Fashion news** changes on a fixed 72-minute clock in BBO: 29 lists in 12 cities, all on the same phase until a server restart
  on 24 December moved it. That is our `TrendMinutes` 72. BBO names a list per city, 1 to 9 goods (Athens on average 4.25,
  n=12); ours is one good for the whole world. The price premium is unknown: a listed good was sold once, more than a day after
  its list.
* **Venice carnival** is the storyline 543, not a calendar event.

### Open questions

* The premium of fashionable goods, the BBO level gates of the Ares tasks, and why Greece stops at 55.
* Which level 21 drawings the Athens tasks can give.
* Whether (1.9, 189.1) in the Madagascar Cave is open ground on the 0.70 map: check before moving the door.

## Repairs of 2026-12-25

* **61002** pays 60,000 silver, 250,000 Sea Battle EXP, reputation 280 and France +6. 17173, the IGG quest table of 2009 and BBO
  agree. Before, the research pass matched a row by the bare number and took an Aden merchant task; a match by number is now
  refused when the row names another city or guild.
* **25 Ares tasks** follow their 0.70 journal step (`data/game/research-070/ares-journal-070.json`, `KeepId`). A task keeps its
  number for its last step, which pays; the 18 steps before it have numbers of their own (`StepOf`). A captain who has one of
  them open from before keeps the old demand and is paid today's reward (`data/game/quest-former-demands.json`, `Until` 1); one
  who finished it is not offered the steps. The five tasks renamed under the "no escort" rule are plain letter or goods errands.
* **People added at their 0.70 pins:** Leo (Lisbon), Dysseus (Alexandria), Scholar Li (Beijing tavern), Grandma Li and the Emperor
  (Beijing). The Emperor is also the ruler who grants the Ming titles. Models of Leo and Dysseus from the BBO atlas, the others
  are guesses. Mudahsa of 60302 is the English journal's
  spelling of Mutassar, who already stood in the Congo Jungle.
* **Athens:** 62405, 62409, 62404 and 62406 pay what 17173 lists. 62409 gives the Lieutenant Junior Grade gun drawing (foundry
  21). The Low-level Repair Kit of 62407 and 62606 is not given: the article does nothing on our server.
* **Crete maze** stairs swapped back; **boarding deck** no longer has doors to Barcelona Suburb; **Madagascar Cave** entered and
  left at BBO's door, which is walkable on our map. One steps in beside the way back, 14 units from BBO's spot.

### The same fault elsewhere (put right 2026-12-25)

Every Ares reward was compared with its 17173 row, the Istanbul and Beirut merchant rows by hand. "Row" is the 0-based data row of
`sec5_17173_alliance_quests_2005_2007.csv`. The corrections are the `Reward` entries of `ares-journal-070.json`. BBO's pay for these
tasks was not seen.

| Task | Before | Now | Source |
|---|---|---|---|
| 72610 Transact in Venice, Istanbul | 200,000 silver, 220,000 Eloquence, rep 150, amity 5 | 15,000, 15,000, rep 10, amity 3 | row 239; it had the pay of 72609 |
| 258 Strike Smugglers, Dakar | 20,000 silver, rep 80, Greece +4 | 10,000 silver, 400,000 vocation EXP | Tasks.ini 258 (0.70); it had the pay of Athens 62404 |
| 63004 Goat Hunting, Beirut | 20,000, 200 Cannon Balls | 15,000, 500 bare hand EXP | row 537; it had the pay of 63009 |
| 63006 Goods for Istanbul, Beirut | 10,000, 3,000 Sea Battle | 10,000, 1 Low-level Medic Kit | row 539; the EXP is 63005's |
| 63007 Help Merchants, Beirut | 10,000 | rep 80, 30,000 Sea Battle, one weapon drawing | row 540; it had the pay of 63006 |
| 63008 Punish Profiteers, Beirut | 40,000, rep 100, 30,000 Sea Battle | 40,000, rep 100, 5 Low-level Healing Potions | row 541; the EXP is 63007's |
| 63009 Reconstruct Battle Ships, Beirut | 20,000, 5 Low-level Healing Potions | 20,000, 200 Cannon Balls | row 536; the potions are 63008's |
| 62202, Venice | no EXP | + 50,000 Sea Battle, 3 Low-level Medic Kits | row 568 |
| 62602, Istanbul | no EXP | + 4,000 Sea Battle | row 552 |
| 63202, Alexandria | no EXP | + 30,000 Sea Battle | row 560 |
| 63302, Tripoli | no EXP | + 100,000 Sea Battle | row 572 |

* **63007's drawing:** the source gives a random one of foundry level 12. Ours lets the captain choose between the Knight Cutlass,
  Kukri and Flintlock drawings, the plain weapons of our level 11 to 20 tier. The 1.09 almanac says level 1 instead.
* **63006's Repair Kit** is left out: it does nothing on our server.
* **Still missing against the source:** a Low-level Medic Kit in 62605 and 63205; the random level 21 weapon drawing of 62408 and 62608.

### Merchant tasks whose goal was guessed

* **Goods and amount agree with 17173 (11):** 70303, 71001, 71201, 71202, 71801, 73301, 73401, 73404, 73801, 73901, 75501.
  Amount, article, Purchasing level and pay were compared again on 2026-12-25: all equal, so nothing changed.
* **Doubtful (1), kept as ours:** 70803 (17173 has 300 cases of cotton goods, matched by a weak title).
* **Truly guessed, not offered since 2026-12-24 (quest-hidden.csv, docs/backlog.md), because the original is a game or errand we do not have (5):** 75402 (a four-digit code in eight tries), 75603
  (one of every trade good, paid by number), 75701 (look into the landlord's daughter), 75702 (a digit in three tries), 75703
  (talk with a monk in Japan).

## Decisions of the owner, 2026-12-25

**Ares gates by the 17173 table.** Table: `data/game/research-070/ares-gates-17173.csv` (124 tasks; Sea Battle and any one of blade,
sword, axe and shooting; the row of 61002 is IGG's, 17173 lacks it). `Generator.AresGates.cs` writes `MinSkills` and `MinWeapon`.

* An errand of several steps asks at its first step only. Whatever is already open can be finished at any level.
* The master lists what is out of reach in grey, with the missing levels in words; the older window names it in a sentence.
* A weapon skill of 1 means a learnt one; bare-handed fighting does not count.
* IGG 2009 asks for Sea Battle 8 instead of 10 in twelve early tasks: 17173 is older and wins.
* 17173 also names earlier tasks that ours do not ask for: 64301 after 63901, 64001, 64101 or 64201; 64302 after 63902, 64002, 64102
  or 64202; 65001 after 64502; 65401 after 65802. 63701 asks for bare-handed fighting of at most 35. Recorded only.
* BBO: gates seen (above), thresholds not measured.

**Waiting steps.** The seven steps whose 0.70 journal line names a wait can be handed in only after it (`WaitDays`, game days of 24
real minutes from taking the step): 5200300 12 days, 5440500 3, 5050200, 5100600 and 5150600 2, 5130500 1, and the porcelain test
of line 5430300 1. That last wait is a step of its own (5430350) after the porcelain is handed over, so the chain has 7 steps.

* The save keeps the moment the wait ends (`QuestProgress.ReadyAt`), so it runs on offline and across a restart. A step open in an older
  save has no such moment and does not wait.
* The Voyage Log shows the real time left and counts it down; the person asked too early says it too.
* The five waits that only BBO has (5210400, 5150300, 5150001, 5430001, 5370100) are not taken over.

**Amity at the end of the chains** (`data/game/quest-amity.json`), amity only: 511 and 512 Ottoman Empire +5, 526 Portugal -5, 537
Ottoman Empire +15, 543 Merchant Alliance +10 and England +5, 544 England +3. One BBO sample each; 537 and 543 are the sum of the two
stories BBO splits them into.

## Player reports checked against BBO (2026-12-25)

| What | 0.70 / 2008 | BBO | Ours |
|---|---|---|---|
| Tool for Ship-building | hammers serve "Foundry or Ship-building" (Almanac 1.09, 2008) | the worn hammer went 240 -> 239 with one figurehead (n = 1) | hammer needed since this change, 1 wear a craft |
| Price of the Inferior Hammer | 600 | 600 | 80, unchanged |
| Name of an ore heap | "Ore stack" (string IDName00004409) | "Ore stack", 117 sightings | "Ore stack", was the district's name |
| Name of a tree | "Tree" (string IDName00004861) | "Small Tree", 114 sightings | "Tree", was the district's name |
| Durability of a ring | not listed | 5000, wears | none (owner's decision) |
| Durability of a gun in use | no wear | wears (5000 -> 3686, n = 1) | no wear |
