# Achievements

Status: decided by the owner on 2026-12-27 (section 14); being built for the version after 0.3.0. Written 2026-12-27, server `bundle-5-next` 5cfc2e20, client `bundle-5`.
Owner's order: "Achievement system - bbo has one, attaining them rewards xp and gives gold - it is given as soon as the achievement
is complete. figure out where in the ui it suits best."

**In short:** 205 achievements in 15 categories (92 subjects, many with several steps). Each pays vocation experience and silver at once, without a
click. All of them together are 1.7 % of the way to level 120. They get a page of their own in the Voyage Log. Old saves are credited once, in one
message. Bots earn them too.

Words used here: a **subject** is one line of the list ("sink ships"), a **step** is one goal of it (10 ships, 60 ships). Each step is one
achievement. **[fact]** was read in a file or a measured source. **[guess]** is a conclusion. Every number of the design is **ours** unless marked.

## 1. What BBO has

| Question | Answer | How sure |
|---|---|---|
| Is there a window? | Yes. `AcheivementWnd`, 870 x 481, texture `interface/dlgAchievement.tga` (BBO-client, voyage/RESOURCE/UI/draw/draw.ini, lines 12226-12431) | fact |
| What is in it? | 11 category buttons, a wide progress bar, a list with three column headings, a "complete" stamp, two scroll bars, a smaller inner window | fact |
| How is the reward given? | The window has a button `btnAchieve_Get` with normal, hover and disabled pictures | fact |
| So is it collected by hand? | Probably. This differs from "given as soon as it is complete". We follow the owner's words | guess |
| How does one open it? | One way is a button in the "Daily" window (`btnDaily_Achieve`, ini/window/draw.ini 9718-9726). Small icons of it are in the chat faces (FACE.INI 119-123) | fact |
| Names of the 11 categories | They are drawn in the texture, and the texture is in none of the three installs here | not found |
| The list, conditions, number of achievements | No table, text, script or recorded request | not found |
| Amounts of experience and money | | not found |
| What was written about it | f2p.com, 2010-09-22, on the Atlantis update: a system for explorers with biological, industrial and cultural finds, paid in game money or items | one source |

So BBO gives us the idea and the shape: categories, bars, a stamp. The list and all amounts have to be our own.
Not checked: BBO's live servers. That is not allowed.

## 2. What 0.70 had, and what we have today

**0.70 has no achievement system** (none found in the client's windows, tables or texts). It has relatives:

| Relative | Today with us | Where |
|---|---|---|
| Titles | 12 noble ranks, 85 skill titles, all cosmetic | docs/titles-reputation.md, ClientSession.Skills.cs:1214 GrantTitle |
| Exploration Log | 8 regions; points for hunting, wood, ore, fish and finds; pays 500 and 2,000 silver, then 3, 8 and 20 Rare Gold | ClientSession.ExplorationLog.cs:37 |
| Voyage Log (Ctrl+F) | Tasks, Discoveries, Finished stories, Companies, Archive | client UI/Panels/VoyageLog.cs:455-468 |
| Quest kinds | talk, kill, bring, visit, deliver, earn and others | Data/Quests.cs:9 |
| Notice box | 297 x 56 above the bottom edge, 3 s, up to 5 stacked, never catches the mouse | client UI/GainNotices.cs |

The Exploration Log stays as it is. Achievements never repeat its goals (points per region), so nothing is paid twice.

### Counters that exist [fact]

| What | Field | File in src/VoyageCentury.Core/Persistence |
|---|---|---|
| Ships sunk | ShipsSunk | CharacterRecord.Ship.cs:19 |
| Arena wins | ArenaWins | CharacterRecord.Content070.cs:9 |
| Bounty sheets done | Bounties.Done | CharacterRecord.Bounties.cs:102 |
| Discoveries, authenticated ones | Discoveries, AuthenticatedDiscoveries | CharacterRecord.Pvp.cs:24-25 |
| Different tasks finished (a repeat replaces its row) | CompletedQuests | CharacterRecord.Progress.cs:121 |
| Hunting, wood, ore, fish by region, each stops at 2,500 | ExplorationCounts | CharacterRecord.Progress.cs:123 |
| Vocation, skills, titles, noble rank, nation, amity | VocationExp, Skills, LearnedSkills, Titles, Rank, Nation, NationAmity | several |
| Companies: rank and standing | Companies | CharacterRecord.Companies.cs:15 |
| Ships owned, their levels and company grade | Fleet | CharacterRecord.Fleet.cs:37 |
| Drawings, pets, friends, quiz answers, money | Drawings, PetRoster, Friends, QuizCorrect, Money, Bank | several |

### What is missing

- Enemies beaten (total, kinds, level), instances **finished**. `InstanceRuns` only proves that one was entered.
- Pieces made, crops harvested, profit, goods and ports sold in, lots sold.
- Boardings won, flagships, ramming, wrecks, storms, voyages, rebuilds.
- Treasures dug, pets ever tamed, places seen, races, guild tasks, letters, fights in a team.
- The odd moments.

## 3. The rules

1. **Paid at once.** The server books experience and silver in the moment the last piece is done. There is nothing to collect.
2. **No clock.** Nothing runs out, nothing is daily, nothing needs a date in the calendar.
3. **Alone is enough.** No achievement needs another real player. Where a partner is needed, bots do.
4. **Nothing can be missed.** No answer in a talk, no nation and no company closes one. "In any company" is always meant that way.
   Refusing the companies has no achievement (coordinator, 2026-12-27).
5. **No profession is asked for.** Crafts and gathering are categories like others. Nobody needs a full list for anything.
6. **Only silver and vocation experience.** No items, no stat bonuses, no speed, no Rare Gold.
7. **Counting never slows anything down,** and gathering keeps its pace.

## 4. Rewards

"Gold" is the game's own money, silver coins. The experience is **vocation experience** (the quests' "Profession Exp",
ClientSession.Vocation.cs:64). Skill experience would be wrong: it also adds a share to the vocation, so it would pay twice, and it would
push a skill the player may not use.

Each step has a **level**: about where a captain is when he does it. The reward hangs on that, not on the captain's own level.

- Normal step: 1 % of what the next vocation level costs there (0.5 % up to level 10). Big step (*): 2.5 times as much, silver too.
- The cost of a level is 29.923 x L^3 [BBO live, Data/VocationRules.cs].
- **Brake:** one step never pays more than 10 % of what the captain's own next level costs. This only matters when somebody does a high deed
  very early, for example buys a big ship at level 20.
- At level 120 no experience is paid, only the silver.
- Silver for a normal step is about what 6 to 25 land enemies of that level drop, fewer at the start (median 132 at level 10-19, 784 at 50-59, 4,725 at
  100-109, from generated/monsters.json).

| Level of the step | Normal: XP | Normal: silver | Big: XP | Big: silver |
|---|---|---|---|---|
| 5 | 19 | 200 | 47 | 500 |
| 10 | 150 | 800 | 370 | 2,000 |
| 20 | 2,400 | 3,000 | 6,000 | 7,500 |
| 30 | 8,100 | 6,000 | 20,000 | 15,000 |
| 40 | 19,000 | 12,000 | 48,000 | 30,000 |
| 50 | 37,000 | 20,000 | 94,000 | 50,000 |
| 60 | 65,000 | 28,000 | 160,000 | 70,000 |
| 70 | 100,000 | 40,000 | 260,000 | 100,000 |
| 80 | 150,000 | 60,000 | 380,000 | 150,000 |
| 90 | 220,000 | 90,000 | 550,000 | 225,000 |
| 100 | 300,000 | 110,000 | 750,000 | 275,000 |
| 110 | 400,000 | 120,000 | 1,000,000 | 300,000 |
| 120 | 500,000 | 130,000 | 1,300,000 | 325,000 |

**All together, against the normal way:**

| Up to level | Achievements | Their XP | XP from 1 to this level | Share | Their silver |
|---|---|---|---|---|---|
| 10 | 37 | 4,633 | 60,594 | 7.6 % | 25,400 |
| 20 | 64 | 69,433 | 1,080,222 | 6.4 % | 106,400 |
| 40 | 106 | 616,733 | 18,205,156 | 3.4 % | 472,400 |
| 60 | 146 | 3,232,733 | 93,745,768 | 3.4 % | 1,656,400 |
| 80 | 172 | 8,442,733 | 298,799,111 | 2.8 % | 3,716,400 |
| 100 | 193 | 21,082,733 | 733,188,309 | 2.9 % | 8,556,400 |
| 120 | 197 | 25,682,733 | 1,525,462,574 | 1.7 % | 9,806,400 |

- The first line looks large only because the first levels are tiny: 4,633 XP is less than one of the two new tutorial tasks pays (35,000, docs/design/tutorial-companies.md).
- From level 40 on it is about 2 to 3.5 %. Nobody will play for it, and nobody will find it an insult.
- All silver together (9,806,400) is about one ship of level 10 (9,000,000, generated/shipyards.json). All tasks of the game together list 851 million.
- The shares assume that a captain does **everything** up to that level. Most will do half.

## 5. The list

205 achievements: these 197 and 8 for pack animals (docs/design/packanimal.md section 11a). Of the 197, old saves: **yes** = the save proves it (96), **part** = the save proves a lower limit (25), **no** = counting starts now (76).
The names are English working titles. A subject has one name; its steps are numbered I, II, III. That keeps the translation at about
87 names and 87 conditions in each language.

### Journey (27)

| Id | Name | What to do | Steps: N @ level (* = big) | Counted by | Old saves |
|---|---|---|---|---|---|
| journey.places | Port of Call | stand in N different cities (25 city scenes) | 3 @10, 10 @20, 18 @40, 25 @60* | new: PlacesSeen | part |
| journey.suburbs | Beyond the Gate | walk in N different suburbs (32) | 5 @10, 30 @70* | new: PlacesSeen | part |
| journey.islands | Any Land at All | set foot on N islands (9 without the colonies) | 3 @30, 8 @60 | new: PlacesSeen | part |
| journey.voyages | Under Way | reach a port other than the one you left, N times | 1 @5, 25 @20, 150 @50, 500 @80* | new: tally voyage | no |
| journey.storm | Wet to the Skin | come through N storms | 1 @20, 15 @60 | new: tally storm | no |
| journey.voyageskill | Sea Legs | Voyage skill at level N | 31 @30, 60 @60, 100 @100* | skill level | yes |
| journey.vocation | A Name in the Trade | vocation level N | 10 @10, 20 @20, 40 @40, 60 @60, 80 @80, 100 @100* | VocationExp | yes |
| journey.tasks | Asked and Done | finish N different tasks | 1 @5, 25 @10, 150 @40, 250 @60* | CompletedQuests | yes |

### Discoveries (13)

| Id | Name | What to do | Steps: N @ level (* = big) | Counted by | Old saves |
|---|---|---|---|---|---|
| discovery.finds | What Is That? | make N discoveries (1,301 have a place) | 5 @5, 25 @10, 250 @50, 500 @70, 900 @90* | Discoveries | yes |
| discovery.kinds | One of Each | find an animal, a plant, a relic, a shell and a wonder of nature | 5 @20 | Discoveries | yes |
| discovery.grade | The Rare Ones | have a discovery of grade N authenticated | 5 @40, 8 @70, 10 @90* | AuthenticatedDiscoveries | yes |
| discovery.proven | Signed and Sealed | have N discoveries authenticated | 5 @10, 50 @40, 250 @70* | AuthenticatedDiscoveries | yes |
| discovery.regions | Far Corners | make discoveries in 7 regions of the Exploration Log (the eighth has none with a place) | 7 @60* | Discoveries | yes |

### Land combat (30)

| Id | Name | What to do | Steps: N @ level (* = big) | Counted by | Old saves |
|---|---|---|---|---|---|
| land.kills | Steady Hand | beat N enemies on land | 10 @5, 150 @10, 2,500 @40, 7,000 @60, 15,000 @90* | new: tally kill | part |
| land.species | Know Your Enemy | beat N different kinds of enemy (248 names) | 10 @10, 40 @30, 90 @60, 150 @90* | new: KindsBeaten | no |
| land.strong | Bigger Than You | beat an enemy of level N | 30 @30, 60 @60, 90 @90, 120 @120* | new: best kill | no |
| land.uphill | Bad Idea, Good Ending | beat an enemy 10 levels above your weapon skill, alone | 1 @30 | new: tally uphill | no |
| land.weapon | Second Nature | a weapon skill at level N | 31 @30, 60 @60, 100 @100* | skill level | yes |
| land.mallorca | Mallorca | clear the instance to its last enemy leader | 1 @40 | new: tally clear:mallorca | no |
| land.crete | The Labyrinth | the same in Crete | 1 @50 | new: clear:crete | no |
| land.madagascar | Madagascar | the same in Madagascar | 1 @80 | new: clear:madagascar | no |
| land.tajmahal | The White Tomb | the same at the Taj Mahal | 1 @80 | new: clear:tajmahal | no |
| land.mausoleum | The Clay Army | the same in the Imperial Mausoleum | 1 @100 | new: clear:mausoleum | no |
| land.hurricane | Eye of the Hurricane | the same on Hurricane Island (six floors) | 1 @110* | new: clear:hurricane | no |
| land.maya | Four Floors Down | the same in the Mayan instance | 1 @120* | new: clear:maya | no |
| land.bounties | Off the Board | fulfil N sheets of a bounty board | 1 @10, 10 @20, 50 @50, 150 @80* | Bounties.Done | yes |
| land.arena | In the Ring | win N arena fights (bots are enough) | 1 @30, 15 @60 | ArenaWins | yes |

### Sea fights (20)

| Id | Name | What to do | Steps: N @ level (* = big) | Counted by | Old saves |
|---|---|---|---|---|---|
| sea.sunk | Down Below | sink N ships | 1 @5, 10 @10, 60 @20, 250 @40, 1,500 @80, 3,000 @100* | ShipsSunk | yes |
| sea.rank | Black Flags | sink a pirate of rank N (13 ranks) | 3 @30, 6 @50, 9 @80, 12 @110* | new: best rank | no |
| sea.boarding | Over the Rail | win N boarding fights | 1 @20, 50 @80 | new: tally boarding | no |
| sea.flagship | The Big One | sink N flagships (the sea bosses) | 1 @60, 10 @90* | new: tally seaboss | no |
| sea.ram | Mind the Bow | sink a ship by ramming | 1 @30 | new: tally ram | no |
| sea.salvage | Finders | break up N drifting wrecks or enter a salvage scene | 5 @10, 50 @40 | new: tally salvage | no |
| sea.seabattle | Gun Drill | Sea Battle skill at level N | 31 @30, 60 @60, 100 @100* | skill level | yes |

### Ships (17)

| Id | Name | What to do | Steps: N @ level (* = big) | Counted by | Old saves |
|---|---|---|---|---|---|
| ships.tier | A Better Ship | own a ship of level N | 2 @10, 4 @30, 6 @50, 8 @70, 10 @90* | Fleet | yes |
| ships.fleet | More Than One | own N ships at once (8 is the most) | 2 @20, 5 @60 | Fleet | yes |
| ships.maneuver | She Answers | a ship with Maneuverability N | 5 @10, 10 @30, 15 @60* | Fleet | yes |
| ships.rebuilt | New Timbers | have a ship rebuilt N times | 1 @20, 5 @60 | new: tally rebuild | no |
| ships.named | What Is in a Name | give your ship a name | 1 @10 | Fleet | yes |
| ships.fitted | Dressed for Sea | sail with figurehead, armour, ram and hook fitted together | 1 @40 | ShipFigurehead, ShipArmour, ShipRam, ShipHook | yes |
| ships.crew | All Hands | have 100 healthy sailors aboard | 100 @40 | Sailors | yes |
| ships.company | Company Colours | own a company ship of grade N | 1 @60, 3 @90* | Fleet | yes |

### Trade (17)

| Id | Name | What to do | Steps: N @ level (* = big) | Counted by | Old saves |
|---|---|---|---|---|---|
| trade.profit | Buy Low | earn N silver of profit on goods | 10,000 @10, 100,000 @20, 5,000,000 @60, 25,000,000 @90* | new: tally profit | no |
| trade.goods | A Bit of Everything | sell N different goods at a profit | 10 @20, 50 @50 | new: GoodsSold | no |
| trade.markets | Known on Every Quay | sell at a profit in N ports (47 market places) | 5 @20, 25 @50, 40 @80* | new: PortsSold | no |
| trade.eloquence | The Gift of the Gab | Eloquence at level N | 31 @30, 60 @60, 100 @100* | skill level | yes |
| trade.purse | Heavy Pockets | have N silver, purse and bank together | 10,000 @5, 1,000,000 @40, 10,000,000 @80 | Money + Bank | yes |
| trade.stall | Open for Business | sell N lots at a stall or the auction | 1 @20, 50 @50 | new: tally lot | no |

### Crafts (11)

| Id | Name | What to do | Steps: N @ level (* = big) | Counted by | Old saves |
|---|---|---|---|---|---|
| crafts.made | Made by Hand | make N pieces | 10 @10, 100 @30, 500 @50, 2,000 @80* | new: tally craft | no |
| crafts.drawings | Paper First | know N drawings (315 exist) | 10 @20, 50 @50, 120 @80* | Drawings | yes |
| crafts.skill | Master of Something | a crafting skill at level N | 31 @30, 60 @60, 100 @100* | skill level | yes |
| crafts.fine | Better Than New | make a piece with a crafted bonus | 1 @30 | new: tally fine | no |

### Gathering (15)

| Id | Name | What to do | Steps: N @ level (* = big) | Counted by | Old saves |
|---|---|---|---|---|---|
| gathering.wood | Timber | cut wood N times | 50 @10, 1,000 @40, 5,000 @70 | new: tally wood | part |
| gathering.ore | Down the Pit | mine N times | 50 @10, 1,000 @40, 5,000 @70 | new: tally ore | part |
| gathering.fish | Patience | fish N times | 50 @10, 1,000 @40, 5,000 @70 | new: tally fish | part |
| gathering.crops | Green Fingers | harvest N plants of your own sowing | 10 @10, 200 @40, 1,000 @70 | new: tally crop | no |
| gathering.skill | Knows the Ground | a gathering skill at level N | 31 @30, 60 @60, 100 @100* | skill level | yes |

### Companies (8)

| Id | Name | What to do | Steps: N @ level (* = big) | Counted by | Old saves |
|---|---|---|---|---|---|
| companies.heard | Three at the Market | hear all three speakers in Athens (tutorial design) | 3 @20 | StoryChoices heard-* | yes |
| companies.first | A Name in a Book | the first rank in any company | 1 @20 | Companies | yes |
| companies.rank | Up the Ladder | rank N in any company | 3 @30, 5 @50, 7 @80, 10 @100* | Companies | yes |
| companies.tasks | Good Service | finish N company tasks, all companies together | 10 @30, 30 @60 | CompletedQuests | yes |

### Nations and titles (9)

| Id | Name | What to do | Steps: N @ level (* = big) | Counted by | Old saves |
|---|---|---|---|---|---|
| nations.noble | By Your Leave | noble rank N | 1 @20, 3 @40, 6 @60, 9 @80, 12 @100* | Rank | yes |
| nations.amity | Welcome Here | amity 50 or more with N nations (a new captain starts with 20 to 30 at five) | 2 @30 | NationAmity | yes |
| nations.citizen | New Papers | become a citizen of another nation (every captain has a home nation) | 1 @20 | Nation | yes |
| nations.titles | Many Names | hold N titles | 3 @20, 40 @90 | Titles | yes |

### Guild and friends (10)

| Id | Name | What to do | Steps: N @ level (* = big) | Counted by | Old saves |
|---|---|---|---|---|---|
| friends.guild | Under One Flag | belong to a guild, your own or another | 1 @20 | Guild | yes |
| friends.guildwork | Doing Your Share | hand in N guild tasks | 5 @30, 30 @60 | new: tally guildtask | no |
| friends.team | Better Together | beat N enemies in a team (bots count) | 25 @10, 500 @40 | new: tally teamkill | no |
| friends.friends | Good Company | have N friends on the list | 1 @5 | Friends | yes |
| friends.letter | Yours Truly | write a letter | 1 @10 | new: tally letter | no |
| friends.race | A Good Eye for Boats | back the winner of N boat races (the regatta itself runs on Sundays only, rule 2) | 1 @30, 10 @60 | new: tally race | no |
| friends.quiz | Knew That | answer N quiz questions rightly | 10 @10 | QuizCorrect | yes |

### Collections (10)

| Id | Name | What to do | Steps: N @ level (* = big) | Counted by | Old saves |
|---|---|---|---|---|---|
| collections.treasure | X Marks It | dig up N treasures | 1 @20, 10 @50, 40 @80* | new: tally dig | no |
| collections.treasurekinds | Not That One Again | dig up N different treasures (110) | 15 @60 | new: TreasuresDug | no |
| collections.pets | Four Legs, Mostly | tame N kinds of pet (18) | 1 @10, 5 @40, 12 @70* | new: PetsTamed | part |
| collections.petlevel | Old Friend | a pet at level N (100 is the most) | 20 @30, 60 @70 | PetRoster | yes |
| collections.wardrobe | Nothing to Wear | have worn N different coats and hats | 10 @20 | new: ClothesWorn | no |

### Odd moments (8)

| Id | Name | What to do | Steps: N @ level (* = big) | Counted by | Old saves |
|---|---|---|---|---|---|
| odd.seats | Sit Down, Captain | sit on 20 different seats | 20 @10 | new: SeatsTried | no |
| odd.pipe | A Quiet Smoke | smoke a pipe in peace for five minutes | 1 @10 | new: tally pipe | no |
| odd.hole | A Very Good Hole | dig 10 times where no treasure is | 10 @20 | new: tally hole | no |
| odd.loss | Buy High | sell goods for less than you paid | 1 @10 | new: tally loss | no |
| odd.fumble | It Was Like That Before | fail to make 25 pieces | 25 @20 | new: tally fumble | no |
| odd.escape | It Ran Away | lose 5 animals while taming | 5 @20 | new: tally escape | no |
| odd.sunk | The Ship Was Old Anyway | be sunk | 1 @10 | new: tally wrecked | no |
| odd.taverns | One in Every Port | stand in 8 different taverns | 8 @20 | new: PlacesSeen | no |

### Expeditions (2)

| Id | Name | What to do | Steps: N @ level (* = big) | Counted by | Old saves |
|---|---|---|---|---|---|
| expeditions.honeyhome | Honey on the Sleeve | come home from the Honey Road, however it ended | 1 @10 | new: tally run:athens-honey-road | no |
| expeditions.honeychest | The Thief's Chest | open the chest at the end of the Honey Road, on any run | 1 @10 | new: tally chest:athens-honey-road | no |

Notes:

- **Instances:** "to its last enemy leader" means the leader of the last floor that has one falls (Hurricane Island ends in an empty room) while the captain is inside the copy. The levels are
  those of the enemies there: Mallorca 38-41, Crete 47-53, Madagascar 77, Taj Mahal 80, Mausoleum 95-100, Hurricane 91-120, Maya up to 126.
- **Honey Road and the three speakers** come from docs/design/tutorial-companies.md (branch tutorial-companies). The first company rank
  counts for old captains at once. The other three count when they are done.
- **For the tutorial design:** the three speakers have to remember `heard-*` also for a captain who said "no" to Verne at the first word.
  Otherwise "Three at the Market" could be missed.
- **Left out on purpose:** duels with players, notoriety, festival days, hours played, daily logins, city sieges, all 1,388 discoveries (87 have no
  place), Maneuverability above 15 (about 224 hours at sea for level 18, docs/ship-experience.md).
- A test proves for every step that it can be reached (section 12).

### Places kept free

Read on 2026-12-27, both still drafts: docs/design/expeditions.md (branch expeditions-design) and docs/design/packanimal.md (branch packanimal).

| Category | Its design gives | Proposal, up to |
|---|---|---|
| Expeditions | runs of 5, 10 and 15 stops, a city's own pieces, last stops, and a record `OverlandDone` with runs and finds per city | 12: runs finished, a run of 15, roads of several cities, all pieces of a city, last stops beaten, going home early and well |
| Pack animals (new category; its picture comes with that design) | Donkey, Mule, Horse; three places for pack items | 6: the first animal, all three kinds owned at some time, a full set of pack items, the bag full to the last slot |

- The Honey Road needs two signals from the expedition code: "run athens-honey-road ended" with its ending, and "last chest opened".
- Those future achievements get their levels and pay by the same table. The total of section 4 must still pass test 4.
- An empty category is not shown. New subjects are only new rows in the data file and new names.

## 6. The moment

1. The deed is done. The server books XP and silver **at once**.
2. The message **waits for the end of the fight**: until 8 seconds after the last blow (InCombat, ClientSession.Combat.cs:80; rules.json CombatRegenPauseSeconds),
   and until a boarding fight or arena fight is over. At sea it also waits while the guns are on automatic fire.
3. Then one notice in the existing box above the bottom edge, 5 seconds, with the category's picture. It never takes the mouse or the keyboard.
4. Several at once become **one** notice with one sound.
5. The same line goes to the chat log, so it can be read again.
6. The sound is SE3020. In 0.70 it belongs to "great events" and we don't use it anywhere yet [fact]. It must be listened to before the choice is final.

```
      +--------------------------------------------------+
      | [cup]  Achievement: Down Below III               |
      |        2,400 Vocation experience, 3,000 silver        |
      +--------------------------------------------------+
      | [cup]  3 achievements: Port of Call I, ...       |   (several at once)
      +--------------------------------------------------+
```

If the game closes before the message was shown, the step keeps its "new" mark on the page. The reward is already in the save.
A level-up caused by the reward shows as always.

## 7. The place in the interface

| | Voyage Log, new page | Character window | Own window |
|---|---|---|---|
| Fits the meaning | yes: tasks, finds, stories, companies are there | half: it shows what one **is**, not what one did | yes |
| Room | 160 px free beside "Archive" (it ends at 592 of 772); list and paper page exist | tabs are full, 349 px wide | any |
| New key to learn | no | no | yes, one more of many |
| Work | small: page list, tabs and paper are there | large: the 0.70 layout would have to change | medium |
| BBO | reached from another window too | no | own window |

**Recommendation: a sixth page in the Voyage Log.** Tab "Achievements", x 592, width 140. "Archive" stays where it is.
Two small ways in: a click on the line in the chat, and a line "Achievements: 47 of 197" in the captain's own info window.

```
+-- Voyage Log ------------------------------------------------------ [x] +
| Tasks (4) | Discoveries | Finished stories | Companies | Archive |*Achievements*|
|                                                                         |
| 47 of 197  [######------------------]   earned: 1,240,000 XP, 412,000 silver   |
| +--------------------------+  +---------------------------------------+ |
| | Close to done         5  |  |  Sea fights                   7 of 20  | |
| | Journey          9 / 27  |  |                                       | |
| | Discoveries      5 / 13  |  | [cannon] Down Below III      [stamp]  | |
| | Land combat      6 / 30  |  |   60 ships sunk.  12 Jan 2027         | |
| |*Sea fights*      7 / 20  |  |                                       | |
| | Ships            4 / 17  |  | [cannon] Down Below IV                | |
| | Trade            3 / 17  |  |   Sink 250 ships                      | |
| | Crafts           2 / 11  |  |   [#######-----------]  97 / 250      | |
| | Gathering        2 / 15  |  |   19,000 XP, 12,000 silver              | |
| | Companies        1 /  8  |  |   3 of 200 captains have this         | |
| | ...                      |  |                                       | |
| +--------------------------+  +---------------------------------------+ |
|  [ ] hide what is done                                         [Exit]   |
+-------------------------------------------------------------------------+
```

- The page opens on **Close to done**: the five open steps with the fullest bars. That is the useful question when one sits down to play.
- Of each subject one sees the steps already done and the next one, not the whole ladder.
- **Odd moments** show their name, and "?" instead of the condition, until they are done. They count in the total.
- Done steps get a stamp drawn by us. BBO's stamp is not used.
- German, French and Spanish are longer. Two-line conditions have to fit; the tab uses the short word of each language.

## 8. Old saves

On the first login with the new version the server goes through the list **once**.

- What the save proves is marked as done, with "earned earlier" instead of a date.
- Lower limits become the starting value of the new counters:
  - enemies beaten = the sum of "wildlife" in ExplorationCounts;
  - wood, ore, fish = the same for their skills;
  - places = the scenes of the discoveries, the last port and the present place;
  - tamed pets = the kinds of the pets still owned.
- Everything else starts at zero. We say so in the release notes and do not guess.
- **One** message: "Your old deeds have been entered in the Voyage Log: 49 achievements, N Vocation experience, N silver."
- The pay is in full, with one ceiling: **experience up to half of the captain's own next level**. The silver has no ceiling.

What that means for a captain who did everything his save can prove:

| Vocation level | Credited at most | XP before the ceiling | As a share of the next level | Silver |
|---|---|---|---|---|
| 20 | 27 | 30,395 | 13 % | 45,000 |
| 40 | 49 | 306,695 | 16 % | 231,000 |
| 60 | 69 | 1,751,695 | 27 % | 877,000 |
| 80 | 81 | 3,921,695 | 26 % | 1,737,000 |
| 100 | 96 | 13,841,695 | 46 % | 5,477,000 |

So there is no flood, even without the ceiling. The ceiling catches odd saves, for example a low vocation with high skills.

## 9. Data and save

**The list:** `data/game/achievements.json`, by hand, one row for each subject:

```json
{ "Id": "sea.sunk", "Category": "sea", "Name": "Down Below", "Text": "Sink {0} ships", "Measure": "ShipsSunk", "Since": 1,
  "Steps": [ { "Goal": 5, "Level": 5 }, { "Goal": 3000, "Level": 100, "Big": true } ] }
```

- `Measure` is the name of a small function in a new `Data/AchievementBook.cs`. It reads one number from the record, or a counter ("tally:boarding").
  So players, full bots and simulated bots use the same code.
- The amounts are not in the list. They come from the table in section 4, which stands in rules.json (`Achievements`).
- `Since` is the list version. Later versions credit new subjects in the same quiet way as section 8.
- An Id is never used again for something else.

**The save:** a new file `CharacterRecord.Achievements.cs`:

| Field | Type | Holds |
|---|---|---|
| AchievementsVersion | int | the list version already gone through; 0 for a save without the field (set in OnDeserializing, ShipHullMigration.cs:76) |
| Deeds | text to number | the new counters, "boarding": 12 |
| DeedSets | text to list | places, kinds beaten, goods, ports, treasures, pets tamed, clothes, seats |
| Achieved | text to entry | "sea.sunk.3": day, "old" mark, "new" mark |

About 6 to 10 KB for a full captain [estimate]. No extra saving: the fields go out with the next normal save, and silver, XP and the mark are in the
same record, so a crash can't pay twice or lose half.
A save opened by an older version of the game loses these fields. The next start with the new version would credit it a second time and pay
again. A second mark in the account would be lost the same way. Going back is not a supported way, so we accept this: it is at most half
a level and the silver of section 8. It goes into the release notes.

**Speed:** a counter knows its subjects. One kill looks at three or four numbers. Nothing runs every tick.

## 10. Protocol

All on the Voyage Log's existing channel (ClientSession.VoyageLog.cs:18 and :112).

| Direction | Message | Content |
|---|---|---|
| client to server | VoyageLog achievements | the page was opened |
| server to client | kind `Achievements` | done, total, XP and silver earned, the categories with their numbers, the five closest steps |
| client to server | VoyageLog deeds sea | one category |
| server to client | kind `Deeds` | its rows: id, step, name, condition, have, goal, XP, silver, day, mark, how many captains have it |
| server to client | kind `Achieved` | the notice: names, picture, XP, silver |

- One category at a time, because the whole list would be some 30 KB.
- Names and conditions come translated from the server, as with the companies page.
- A client that doesn't ask for the page (an older one) gets the notice as an ordinary "Upgrade" line. A new client on an old server hides the tab.
- Another captain's number ("Achievements: 47") needs its own small message. The 0.70 packet UpdatePlayerInfo (ClientSession.Team.cs:202) has fixed fields.

## 11. Bots

**Yes, they earn them, by the same rules and with the same pay.**

- Full bots are sessions, so they count like players. Simulated bots count through the same book in RecordProgress and ActivitySimulator
  (Pursuits.cs:286 discoveries, :735 and :764 ships, :871 arena; ActivitySimulator.cs:951 crafts).
- At the first start all bots get their old marks **without pay**. Some 200 bots with old silver would push the market prices.
  PopulationBot already counts kills, voyages, crafts, gathering and profit; these become starting values.
- Their XP grows by the same 2 to 3 %. The bots' pace has to be measured again after that.
- Bots do not run after achievements. They do what they do anyway.

**What the player sees:**

| Where | What | In the first version? |
|---|---|---|
| The page | "3 of 200 captains have this" | yes |
| Another captain's info window | "Achievements: 47" | second |
| Small talk and tavern gossip | a bot tells of a big one (Population/BotStories.cs, TownLife.cs) | second |
| Congratulation | a bot near by says a word when the player earns a **big** one: outside fights, at most once in 30 minutes | second |

No server-wide announcements. The chat would fill with other people's successes.

## 12. Pictures, sounds, risks, tests

### Used from the player's own 0.70 client

All files were checked in voyage/resource and exist. The pictures were looked at. Nothing is copied into git.

| For | Picture | File (TEXTURES, .tga.tx) |
|---|---|---|
| Journey | telescope | prop/190642 |
| Discoveries | logbook | prop/140803 |
| Land combat | cutlass | prop/210001 |
| Sea fights | cannon | prop/160105 |
| Ships | ship | prop/200132 |
| Trade | coin | prop/140832 |
| Crafts | hammer | prop/140700 |
| Gathering | pickaxe | prop/140550 |
| Companies | hat | prop/191867 |
| Nations and titles | gold badge | prop/191210 |
| Guild and friends | letter | prop/140802 |
| Collections | pearls | prop/170524 |
| Odd moments | violin | prop/170501 |
| Expeditions | map | prop/142035 |
| The notice | golden cup | prop/140834 |
| The notice's frame | box 0,451 - 297,507 | interface/part11 |

Sound: sound/3020_1.wav (SE3020). No new models, no maps. Second choice for the sound: SE3011 (task done), but that is heard all the time.

### Risks

| Risk | Answer |
|---|---|
| A goal turns out unreachable (a place without a way, too few kinds) | a test walks the data; goals stay well below the totals |
| Farming easy steps early | up to level 10 half pay; the brake of 10 % |
| Paid twice after going back to an older version and forward again | accepted, see section 9; within the ceiling of section 8 |
| Notices disturb | they wait, join up, and there is a switch in the settings |
| Places where a deed is done but not counted | one `Count` call in each place, a test for each measure, players and simulated bots compared |
| 174 short texts in six languages | written once for each subject; the checks for missing translations exist |
| It feels like a list of chores | no daily goals, no percent sign in the HUD, no reminder |

### Tests

1. Every measure exists, every Id is unique, goals and levels rise.
2. Reachable: cities, suburbs, ports, kinds, drawings, treasures and pets in the data are at least as many as the highest goal.
3. Pay: exact amounts, the brake, level 120, one payment only, also after saving and loading.
4. The sum of all XP up to each tenth level stays under 4 % from level 40 on. This guards the owner's rule when somebody adds rows.
5. Old saves: an empty one, a middle one, a level 100 one, one from 0.1; loaded twice; credited once; nothing else in the record changes.
6. The notice waits for the end of a fight, joins several, and is lost neither by a change of scene nor by a logout.
7. The same deed counts the same for a player, a full bot and a simulated bot.
8. Six languages: all texts there, tab and rows fit (client test).
9. The value ledger has every number.

### Value ledger (docs/values)

| Rows | Class |
|---|---|
| goal and level of each step; share of 0.5, 1 and 2.5 %; silver table; brake 10 %; ceiling of half a level; 5 s notice | reborn-addition (ours) |
| cost of a vocation level 29.923 x L^3 | already there (bbo) |
| "bbo" column of the new rows | unknown: BBO has a system, its numbers were not found |

Nothing here is marked original: 0.70 has no such system.

## 13. Building it

| Step | What | Where to count |
|---|---|---|
| 1 | The book, the record, pay, the old saves. Only subjects marked "yes" (96 steps): no new counters needed (the three speakers wait for the tutorial) | after the change of a field: SetMoney (Inventory.cs:157), Discover (Discovery.cs:249), HandInQuest (Quests.cs:1026), ShipsSunk (SeaCombat.cs:645), Bounties.cs:197, ArenaDirectory.cs:412, level-ups |
| 2 | The page in the Voyage Log, the notice, the sound, six languages | client VoyageLog.cs, GainNotices.cs |
| 3 | The most played counters: enemies, kinds, crafts, gathering, profit, voyages, places, treasures, pets, boardings, instances | CreditKill (Combat.cs:519), FinishCraft (Crafting.cs:162), Gameplay.cs:208, HarvestCrop (Farming.cs:222), CountSale (Companies.cs:170), Scene.cs:467, DigTreasure (Treasure.cs:274), EndCapture (PetTaming.cs:222), Settle (BoardingDirectory.cs:946) |
| 4 | Simulated bots, "how many captains have it" | RecordProgress, ActivitySimulator |
| **Smallest version worth releasing: 1 to 4** | 169 of 197 achievements | |
| 5 | The rest: odd moments, storms, wrecks, races, letters, stalls | their own files |
| 6 | Bots talk about them, the number in the info window | BotStories.cs, TownLife.cs, Team.cs:202 |
| 7 | Honey Road, the three speakers, more expeditions, pack animals | when those designs are built |
| 8 | Guide page, handbook, release notes, value ledger | docs/guides |

The new counters of step 3 should come in the **first** release, also where their achievements come later: what isn't counted from the start is lost.

## 14. The owner's answers (2026-12-27)

1. **Size of the rewards:** yes, as in section 4.
2. **Old captains:** paid once for what the save proves, with the ceiling of half a level of XP. Bots only get the marks.
3. **Odd moments:** the condition stays hidden until they are done.
4. **Titles:** not in the first version.
5. **Place:** the sixth page of the Voyage Log.
6. **Scope:** building steps 1 to 5 with all new counters in this version, then step 6 (bots). Places stay ready for expeditions, pack
   animals and the tutorial, which are built at the same time. SE3020 and SE3011 are laid out for the owner to listen to.

## 15. As built (2026-12-27)

What differs from the sections above:

- **Counting and paying:** a deed only raises its number where it happens. Once a second the server compares the numbers with the list and pays
  (full bots every 30 seconds, simulated bots every simulated hour). So one place in the code books everything.
- **The save** also keeps `OldDeedsExp` and `OldDeedsSilver` (what the one credit paid), `SailedFrom` (for "reach another port") and, for each step,
  the experience and silver it paid. The page shows the amounts really paid.
- **The notice:** a step reached during a fight, or just before the game closes, is told when the captain has his hands free, also after the next login.
- **The login's notice** is kept until the client first asks for the Voyage Log, which it does when its HUD stands: sent earlier, nobody saw it.
- **A new captain starts with nothing done:** he already has one discovery (his port of arrival) and an amity of 20 to 30 with five nations, so the first
  step of "What Is That?" asks for 5 discoveries and "Welcome Here" for an amity of 50. The first game with the page had paid him 6,200 silver for these.
- **The switch for the notice** is on the page itself ("Show notices"), next to "Hide what is done". The chat line always comes.
- **Goals changed because of the world's data:** 40 markets (there are 47), 7 regions (the eighth has no find with a place).
- **"A Good Eye for Boats"** replaced the race: the regatta runs on Sundays only. **"New Papers"** asks for another nation: every captain has a home nation.
- **Bots:** a bot's own big achievement goes into its history and its small talk. When a player gets a big one, the bots within 30 m hear of it (script
  `BigDeed`, sent to bots only) and one of them says a word, at most once in 30 minutes for one player.
- **Another captain's number** is an eighth field of `UpdatePlayerInfo`. Older clients ignore it.
- **"The Rare Ones" asks for authenticated discoveries.** "Make a discovery" was too easy on land: a beast is sighted from 6 metres, at any level.
  Before some city gates stand Phantoms (grade 8, level 80), so one walk paid a new captain 52,000 silver (steps I and II), and the
  Original Fox Devil (grade 10) 225,000 more. Its proof has to be hunted; at sea a telescope, ship level and Maneuverability are needed as before.
- **Silver has no brake** by the captain's own level, only the experience has one. The reward follows the level of the step.
- **A best is no count:** for the nine lines with `Best` in achievements.json the page says "Best grade 1 of 5" instead of "1 / 5".
- **The seal:** a step done has a wax seal with an anchor, dark red, dark blue when it was paid from earlier voyages. Our own drawing
  (client `tools/WaxSeal/make_seals.py`), turned a few degrees by the step's id, always the same way for the same step. The blue one has a
  tooltip. A step done in this session gets its seal pressed on when its row is first seen, with the knock SE5122 of 0.70 (a fist on a table).
- **Not built:** the click on the chat line.

### For the release notes

> Achievements are kept in your save. If you go back to an older version and play there, that version does not know them and drops them; when you
> come back to this one, your old deeds are counted and paid once more. We left it that way: nothing is lost.

### For the other designs

| Who | What to call | Fills |
|---|---|---|
| Expeditions | `Deed("run:" + road)` when a captain comes home, `Deed("chest:" + road)` for the last chest; the road is `athens-honey-road` | expeditions.honeyhome, expeditions.honeychest |
| Tutorial | `StoryChoices` with `heard-eic`, `heard-astrolabe`, `heard-blackpennant`, also after a "no" to Verne | companies.heard |
| Pack animals | a new category `pack` with its picture, and one measure for each number in `Data/AchievementMeasures.cs` | - |

A new subject is a row in `data/game/achievements.json` with `"Since": 2`, `CurrentVersion` 2 in `AchievementBook.cs`, its rows in
`docs/values/achievements.csv` and its texts (`python tools/i18n/extract.py --only achievements`). As long as this version is not released, `Since` 1 is right.
