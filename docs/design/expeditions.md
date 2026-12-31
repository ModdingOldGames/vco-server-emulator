# Overland expeditions

Status: approved by the owner on 2026-12-27, being built on branch `expeditions-design` (server, from `5cfc2e20`) and `land-expeditions` (client, from
`3d9f66a8`).

**The owner's answers, 2026-12-27** (they stand above everything below):

1. "I want all cities": all 50 cities belong to this version. A city still opens only when its own pack is complete.
2. At most a quarter of a run is shared: yes.
3. "If you lose the expedition ends": for all three lengths, no second try at camps. What was earned stays.
4. The captain's pack animal comes along, and its bag is open everywhere, below ground as well.
5. The samples in section 14 are the standard for all cities, Philto (A1) and the ice carriers (I1) above all.

**In one paragraph.** A person in each city, the Waymaster, sends a captain and his party inland. A run has 5, 10 or 15 stops.
Each stop is a small map with one encounter. Between stops the captain chooses his way. At every stop the Packmaster waits: go
on, rest, or go home with what one has. The last stop is a mini boss and a chest. The level belongs to the city, never to the
player. Every city has its own encounters, its own people, its own two bosses and its own finds. Athens is built first.

How to read the marks: **[fact]** was read in code or data, or measured. **[ours]** is a new number of this design.
**[estimate]** is a guess that a simulation or a play test must confirm. No number here is from 0.70 or from BBO: neither had
such a system in the files we have. In the value ledger all of them are `reborn-addition`.

Contents: 1 Names. 2 What exists. 3 The run. 4 Checks. 5 Fights. 6 Rewards. 7 Cities. 8 How many encounters. 9 The map kit.
10 Windows. 11 Data, save, protocol. 12 Bots. 13 The first expedition from Athens (a full run). 14 Six sample encounters.
15 Models and textures. 16 Risks. 17 Building order and effort. 18 Tests. 19 Decided.

## 1. Names

| Thing | Proposals | Recommended |
|---|---|---|
| The system | Overland Expedition; Inland Journey; The Long Road | **Overland Expedition** |
| The expedition master | **Waymaster** (plain, works in every culture); Harbinger (in the old sense: the man who rode ahead to find lodgings; today it sounds like doom); Caravan-bashi (the Ottoman and Persian title; wrong in Oslo or Edo) | **Waymaster** |
| The caravan master | **Packmaster** (the one who answers for the loads, whatever animal carries them); Muleteer (right in Spain, wrong for camels and sledges); Sumpter (the old word for a driver of pack horses; few know it) | **Packmaster** |

"Expedition" alone is taken **[fact]**: `Data/ExpeditionRules.cs` and `Sessions/ClientSession.DiscoveryExpedition.cs` are the search
parties at sea, and there is a quest line "World Expedition". So the player always reads "Overland Expedition", and the code says
`Overland`, never `Expedition`.

## 2. What exists already

All of this is **[fact]**. Server paths are below `src/`, client paths below `Runtime/`.

| What | Where | Use here |
|---|---|---|
| Own rooms, scene ids 1990001 to 1998999; 1997001 to 1997999 are camps, tests from 1998900 never ship | `OpenVCO.Formats/Scenes/RoomFile.cs` (`First`, `Last`) | every stop is a room |
| Room text file: places, triggers, enemies, walk triangles, solids, states | `data/game/rooms/*.room`, docs/models.md 11 and 12 | gets one new kind and one new ground line |
| Walk grid of a room: 0.5 m cells, shoulder 0.3 m, step 0.35 m, head room 1.9 m, drops over 0.65 m are closed | `OpenVCO.Formats/Navigation/NavGrid.cs:70` | walkability of the new terrain, unchanged |
| Private copies of a scene for a party, owner is the leader | `VoyageCentury.Core/Sessions/InstanceDirectory.cs` | one copy per stop |
| Triggers: use, enter, beaten; chest, lever, dig, look, climb, door | `Sessions/RoomDirectory.cs`, `ClientSession.Rooms.cs` | finds, doors, ambushes |
| A login inside a private room puts one outside its door | `ClientSession.Rooms.cs`, `OutsideOf` | must become "same stop again" for a run |
| Conversation pages; an answer has a Note and a Why | `Sessions/ClientSession.TalkPage.cs` | the Note shows the chance, the Why shows what is missing |
| Written talks with pages and answers; words that are remembered | `Data/Quests.cs:57` (`TalkReply`, `TalkNode`), `ClientSession.Companies.cs:59` (`Remembered`), `StoryChoices` | same format for encounter talks |
| Ordinary monster of any level, medians of the wild | `Sessions/BountyDirectory.cs:462` `WildAt` | strength of enemies |
| Experience and silver per hour of ordinary hunting | `Sessions/BountyDirectory.cs:489` `LandRate` | the budget for rewards |
| Mini boss numbers that a lone captain can beat, by level | `data/game/bounties.json` `LandHpPercent`, `LandAttackPercent` | mini bosses |
| Enemies made at run time that only some may see | bounty targets, `MonsterDefinition.Bounty`, `Witnesses` | enemies of a run |
| A fall by a monster costs 3 % of the reputation | `ClientSession.Bosses.cs:101` | stays |
| Party of up to five with bots; roles medic, guard, attack; they follow into copies | docs/bots.md, `PartyBehaviour` | bots come along |
| No bot enters an instance by itself today | docs/bots.md | a gap; see 12 |
| Climate of 44 cities | `data/game/city-weather.json` | weather of the stops |
| Own weapons, hats and outfits with colour variants | `data/game/item-looks.json`, docs/models.md 10 | the finds |

### How the client loads a place

- A 0.70 land scene is a text file `resource/ini/scenes/<id>.ini`. It names model files (GM), a walk patch, baked light and a map
  picture. Terrain is an ordinary mesh; there is no height map. `World/SceneBuilder.cs` builds it. **[fact]**
- Our rooms come from `Rooms/RoomModel.cs`. A shell file has the parts `shell`, `walk`, `solid` and `camera`. Its materials may
  name a 0.70 texture, which is read from the player's own install. So geometry of ours with 0.70 textures already works. **[fact]**
- Pieces in a room are cut by a box out of a 0.70 scene model (`Rooms/GamePieces.cs`), or are our own models. **[fact]**
- `Rooms/RoomLibrary.cs` treats every room as an indoor place: camera distance 3.4, no weather, no sun shadow, no grass, no water.
  `look.sky` only shows the sky. **[fact]** This is the main gap in the client.
- Light in a room is worked out per corner of the mesh. Every corner sends five rays against all camera triangles
  (`Rooms/RoomLighting.cs`). **[fact]** That is too slow for a whole terrain; section 9 has a short cut.
- `RoomPlan` draws the map of a room from its ground. **[fact]** It serves as the minimap.

## 3. The run

### 3.1 Lengths

| Length | Encounters | Camps | Last stop | Time, alone **[estimate]** |
|---|---:|---|---|---|
| 5 stops, "a day out" | 4 | none | boss and chest | 20 to 25 min |
| 10 stops, "a week inland" | 8 | stop 5 | boss and chest | 45 min |
| 15 stops, "the long road" | 12 | stops 5 and 10 | boss and chest | 70 min |

No daily limit, no waiting time, no time limit inside. One run at a time. Anyone may start one; more than ten levels below the city
the Waymaster says plainly that it will probably go badly, and lets him go. A normal run costs supplies: 10 % of the silver the run
can pay **[ours]**. The first expedition from Athens is free.

### 3.2 Choosing the way

At the end of each stop two ways are offered. One picture of what lies there, one line of hearsay, one mark for the kind.

- **The marks are true.** A way marked "danger" is a fight. A way marked "voices" is people. One in six ways is marked
  "unknown", and that is true as well.
- The way not taken goes back into the pack. It may turn up later in the same run.
- About one way in five has a price or a need, shown before choosing: a rope, 20 silver, Mining 3. The other way never has one.

### 3.3 How the stops are drawn

Every encounter has a kind: **fight, people, find, riddle, rest**. The server draws from the city's own pack.

1. No encounter twice in a run.
2. What was met in the last two runs from this city goes to the bottom of the pack.
3. Never two fights in a row, never three stops in a row without a fight or an ambush.
4. Per four encounters: one or two fights, one or two with people, at most one riddle, at most one rest.
5. The first stop is never a fight. The stop before the last is people, find or rest, so that one can heal.
6. At most one encounter in four is a shared one of the region: 1 of 4, 2 of 8, 3 of 12. At most one of the two ways offered is shared.
7. Never the same landform twice in a row (section 9).
8. An encounter may ask for an earlier one: who spared the toll-taker can meet him again. At most two such threads per city.

All draws come from one number stored with the run. So closing the game changes nothing, and a fault can be played again exactly.

### 3.4 The Packmaster

The Packmaster stands at every stop near the way in, with the loads. When the encounter is settled one can ask for:

- **Go on**: the two ways.
- **Rest**: gives 40 % of the hit points, once per stop, not in a fight. A camp gives all. **[ours]**
- **Open the packs**: food and bandages at the city's shop price; sell finds at the shop's price.
- **Go home**: ends the run. It is asked once more, with a list of what one takes and what one leaves.

"Go home" works before the encounter is settled too, but not within 10 seconds of a fight. That is today's rule for leaving a copy.

### 3.5 What one keeps

Each settled stop pays at once: experience, silver, finds. That is his, whatever comes later. Only the last chest needs the last
stop. So going home early never costs anything already earned, and no window has to threaten.

### 3.6 Falling

- With a party, a fallen captain is picked up by the Packmaster when the others win. He stands with 30 % of his hit points.
- If everybody falls, the run ends, on 5, 10 and 15 stops alike. There is no second try (the owner, 2026-12-27). What was earned stays.
- The usual loss of 3 % reputation counts. Nothing else is lost.
- He wakes at the Waymaster, not in his home port.

### 3.7 Closing the game

- The run is saved at every change: stop reached, answer given, fight won, chest opened.
- At the next login he stands at the beginning of the same stop. What is settled stays settled and is not paid again. A fight that
  was under way starts afresh. An answer already given stays given: the check is not rolled again.
- A run never runs out, not after a year.
- If the bots of the party are gone after the login, the next fight counts who is there then.

## 4. Skill checks

### 4.1 The chance

The chance is shown on the answer, and the server rolls exactly that number.

```
chance = 60 + step x (skill - needed) + help        never under 10, never over 95
step   = 5 for trade and people skills, 2 for fighting skills
needed = normal 1 + 0.3 x city level, at most 30     (fighting skills: the city level)
         easy: 3 less, never under 1.  hard: 4 more.
```

All **[ours]**. The two steps differ because most trade skills stop at 31, while seven skills can be promoted past 100 **[fact]**.

Example, Athens, level 10, normal: needed is 4. Eloquence 1 gives 45 %, Eloquence 4 gives 60 %, Eloquence 9 gives 85 %.

**Help** is always something the captain found out or brought: a thing seen at the stop +10, the right article +15 (it is used up),
a word from an earlier encounter +10. The answer lists each part: "Eloquence 4 against 4: 60 %. You saw the notches: +10."

### 4.2 Which skills

| Skill **[fact: all exist]** | Used for |
|---|---|
| Eloquence | persuade, calm, bargain, lie |
| Bare-handed | wrestle, lift, hold, force a door |
| Sword, Falchion, Axe, Marksmanship | a show of skill instead of a fight |
| Mining, Lumber | rock falls, props, sound of a wall, a bridge |
| Planting, Medicine, Alchemy | plants, wounds, poison, smoke |
| Fishing, Voyage | water, weather, stars, finding the way |
| Foundry, Sewing, Shipbuilding | mend, open, judge workmanship |

### 4.3 Rules

- Every encounter can be finished without any check. Professions stay optional.
- The best in the party tries. If a bot is better, the answer says so: "Let Marta speak: 70 %."
- A failure costs something small or changes the road: some hit points, some silver, a fight, a worse find. It never ends the run.
- One try per answer. A check gives no skill experience, so nobody repeats runs to train cheaply.

## 5. Fights

### 5.1 Ordinary enemies

Two or three enemies of the city's level minus 2 to 0. Hit points 90 % of `WildAt(level)` **[ours]**. How hard they strike is fitted
by simulated fights for each city level (rules.json `Attacks`), because the wild's attack is far too weak for a fight that counts: an
ambush costs a captain of that level, alone and without a potion, about a quarter to a third of his hit points **[measured]**. Ambushes
start with a warning one can see: birds go up, a stone rolls. Standing still for a moment and looking is worth it.

Enemies who fight the same captain stand beside each other, not in each other: 0.8 m between people and small animals, 1.0 m for our
large animals; the large animals and giants of the 0.70 client by their size, up to 2 m (`CreatureSpace`) **[ours]**. Whoever steps up to him takes the nearest free spot on the same circle round him (`World.OwnGround`), if it is
open ground and he strikes no later for it, 0.6 m from the next one when there is no more room **[ours]**; else he stands where he would have stood. Since 2026-12-30 also in the open country; the dungeons' followers have their rows (docs/monster-movement.md).

### 5.2 With a party

Counted when the stop opens, captains and bots alike **[estimate]**:

| Party | Hit points | Attack | More enemies |
|---:|---:|---:|---:|
| 1 | 100 % | 100 % | 0 |
| 2 | 160 % | 108 % | 0 |
| 3 | 220 % | 116 % | 1 |
| 4 | 280 % | 124 % | 1 |
| 5 | 340 % | 132 % | 2 |

The party is still a little quicker than one man alone. Its reward does not grow: experience follows the party rule that exists, and
the chest pays the captain once. So bots help one to win, not to get rich.

### 5.3 Mini bosses

Two per city, two levels above it; a run draws one, never the same twice in a row. Numbers start from the bounty targets, which were set by simulation so
that a lone captain of that level can win **[fact]**. The attack is then fitted by simulation for every city level
(`OverlandFightSim`, `OverlandBalanceTests`). The simulation is held against real fights in the server: 75 rows of 50 to 100 fights at levels 10 to 100, none off
by more than chance allows **[measured, 2026-12-27]**. Not held against real fights: companions.

**Where the simulation was wrong** (2026-12-28). Rows of 50 to 100 fights at 90 % and more hide an error, so enemies were made as strong as it takes to lose every second fight, 400 fights a row:
- Whoever stepped back ran 5 m/s in it and got 7.5 m away; the server gives him 4 m/s and 7 m, and there the enemy acts before the captain. Corrected.
- The skills of the gear gave attack, defence and hits, but not their damage percent, their critical hits and their parry. So it was too gloomy for whoever has such a skill, above level 66. Corrected.

| Real fights won of 100 | with the errors | corrected |
|---|---:|---:|
| axe 75: 58 to 60 | 52 | 61 |
| axe 92: 80 | 52 | 75 |
| falchion 48: 47 to 51 | 49 | 49 |
| gun 75, a step after every 4th shot: 59 | 52 | 60 |
| gun 75, harder last fight, every 2nd: 10 to 11 | 11 | 11 |
| gun 92, harder last fight, 3 of 4: 79 | 79 | 83 |
| gun 92, every 2nd: 51 | 50 | 59 |
| gun 48, every 2nd: 41 | 49 | 49 |

For the gun the first column already has the corrected steps. **Known and open:** for a gunner who steps back after every second shot the simulation is up to 8 points too kind. It counts 5 % too few blows of the
enemy; the cause isn't found. His lowest value against an enemy with a gun is 56 of 100 in the simulation (level 40), so about 48 in real fights, and the aim there is 45.
The rows of 11:00Z on 2026-12-28 (gun 48, gun 75 every 4th, gun 92, axe 92) ran beside another agent's simulation. The clock of the fights moves in steps; the trace of one fight shows 4 ms of real time in 34 s, so a busy machine hardly changes them.

The aims, for a captain alone with ordinary gear of the city's level, potions, no bad effect, who presses the skills of his gear, and with a gun steps back after every second shot:

| Run | Hit points (of `WildAt`) | Won at least | with an axe |
|---|---:|---:|---:|
| 5 stops | 220 % | 90 % | 90 % |
| 10 stops | 300 % | 75 % | 75 % |
| 15 stops | 360 % | 60 % | 50 % |

- **Skills of the gear** decide at levels 66 to 94: with a sword at level 75 and 15 stops 100 % of real fights were won with them, 10 % without. So the Waymaster explains
  them once, and the last enemies there strike up to 5 % less hard than first fitted. From level 98 on those of 10 and 15 stops strike 6 to 10 % less hard, for the axe. The old values stand in the value ledger.
- **Above level 100 one blow more or less decides**, so the chance jumps. Before the last cut an axe at level 112 won 64 % of the long roads, and none with two bad effects; from 10 m away
  it won 12 %. Now it wins nearly always from level 102 on, and at least two thirds with two bad effects **[simulated]**. There is hardly a step in between.
- **The last enemy stands within 5 m of whom one talks to** before the fight, most often he is that person himself. The check asks for it.
- **A gunner who stands still** loses the long roads from level 25 on: a gun counts only 30 % of the armour. The guide says so. One who steps back after every shot was never struck at all.
- **Enemies with a gun** (`Shoots`) end that. They shoot after whoever steps away, up to 12 m. A shot takes `Shot` percent of a blow, 40 to 72 by level, fitted at 15 stops: stepping back
  after every shot wins at least 85 %, after every second one at least 45 %. Real fights are harder than the simulation where ground cuts a step short: stepping back after 50 % of the shots goes there as after 43 to 48 % in the simulation, and the shots are fitted to that. Swords and axes do not feel it, for they stand beside him. A faster enemy was tried in the simulation and changes nothing: he
  arrives sooner, and the gunner steps back again. At most one in a fight, in a third of a city's fights, in one of its two last stops; none in Athens.

The trick is data (`Trick` of a fight): at which share of his hit points it comes (`At`), which spots of the map (`Spots`, made by the recipe word `danger`), how long the mark warns (`Warn`) and stays (`Lasts`), and what it costs who stands in it (`Hurt`, percent of hit points). Nobody is hurt by the mark itself.

Each boss has **one** trick that belongs to his place and can be seen coming: the quarryman lets a block slide, the ice thief slams
the door and it gets dark. No boss needs a party. An encounter earlier in the run can make him easier: who learned the name of the
quarryman's dog has one enemy less.

## 6. Rewards

### 6.1 Experience and silver

The owner, 27 December 2026: every completed step gives experience, and there is a big reward at the end. So the two are reckoned apart. All numbers **[ours]**,
as a share of `LandRate` (what ordinary hunting pays) for the planned time.

| | 5 stops | 10 stops | 15 stops | Honey Road |
|---|---:|---:|---:|---:|
| planned minutes, of them the last stop | 22, 5 | 45, 6 | 70, 7 | 12, 3 |
| all steps together | 60 % | 68 % | 70 % | 60 % |
| the end, once, when the chest is opened | 60 % | 52 % | 50 % | 60 % |
| the finished road | 120 % | 120 % | 120 % | 120 % |
| silver | 80 % | 80 % | 80 % | none before the end |

- **Every step pays** however it was settled: by fight, word, check, find, riddle or rest. The first pays 70 % of the mean, the last 130 % (`StepFirstPercent`, `StepLastPercent`). A camp counts half a step.
- The peaceful way pays what the fight pays. A failed check that was still settled pays about 60 %, a step walked past nothing. The share is `Pay` of the ending.
- **The end** shrinks with every step walked past: with half of them passed, half of it is left.
- **No payment is worth more than one level** (`OverlandPay.Most`). At low levels this cuts the end; what it cuts is paid by the last three steps instead (`OverlandPay.Carry`),
  for captains of the country's own level or above. So 15 stops at level 10 come to 118 % of hunting instead of 100 %, and no length is a bad choice.
- A road broken off after any step stays at or under 80 % of hunting an hour, not counting what those last three steps carry. With it the 15 stops of a country of level 10 to 14 reach
  86 to 96 % just before the end, still less than hunting. Below the country's level and on the Honey Road it may be more; the sums are small. That is why the short roads give their steps less than 70 %: their last stop takes a larger part of the time.
- Experience is reckoned at most three levels above the captain's own best fighting skill (`LearnLevelsAbove`); silver is not touched. A beginner on a high road earns its silver, not its levels.
- It goes into the best fighting skill, and into the vocation at the ratio of hunting. A check teaches its skill nothing: otherwise every trade could be trained by talking.
- Shown: after each step in the middle and in the chat; the next step's pay beside each way; the sums for each length at the Waymaster before setting out; "You keep" and "You leave" when going home; a window of its own at the end.

Silver: the budget of a run is `LandRate(city level)` x planned time x **80 %**; 60 % is spread over the stops, 40 % is in the last chest.

**Settled again** **[ours]**: every encounter pays its full experience once between two finished expeditions in that country (the last chest opened). Met again before that, it pays a
quarter (`AgainPercent`). Finishing a road, whatever its length, makes all of them new. A road given up or lost makes nothing new, so
setting out and leaving over and over pays a quarter each time, camps included. The same quarter holds for silver, and for finds: one time in four there is something at all.
The supplies cost 10 % of a road's silver, a repeated stop pays under 4 % on the short road, so two repeated stops do not pay for the supplies.
On a free trip like the Honey Road every stop pays in full once only.

### 6.2 The city's own pieces

Each city has a set of **six named pieces: two weapons, one outfit, one hat, two recipes**. Each piece belongs to two of the twelve
encounters and fits them. So every encounter can give something that exists nowhere else, as ordered.

| Chance of a piece **[ours]** | 5 stops | 10 stops | 15 stops |
|---|---:|---:|---:|
| each settled encounter | 4 % | 4 % | 4 % |
| last chest | 15 % | 35 % | 55 %, after the harder fight 80 % |
| expected pieces in a run | 0.31 | 0.67 | 1.03 |
| expected pieces in an hour | about 0.85 | about 0.89 | about 0.88 |

The three lengths are worth the same per hour. What one already has is not drawn again until the set is complete, so a set takes about
seven hours in one city. A piece also shows where it was found: "from the kiln at Eleusis".

**The harder last fight** (the owner, 2026-12-28): only on 15 stops the Packmaster offers the last stop twice, first the usual way, then "by the front and loudly". The
same enemy then strikes 170 % as hard **[ours]**, on top of the party's share; the chance of the city's own piece is 80 % instead of 55 % and that of an old article nobody sells 45 % instead of 30 % **[ours]**; silver and experience stay the same.
Beside the answer stands in words how it would go: 100 simulated fights with the captain's own weapon, gear and bag, or his party's (`OverlandDirectory.LastFightWords`), never a number.
It is written in the run (`OverlandRun.Hard`), so a new login changes nothing. A bot chooses it one time in two, if it is up to it.

Always in the chest: silver, two or three trade goods of the country, one ordinary drawing or material of that level.

### 6.3 How strong the pieces are

They beat what one can make or buy at their level, and not by much (the owner and the coordinator, 2026-12-28). All values **[ours]**.

- **Main value** (attack, or defence of clothes and hats): at 5 stops better than the best piece anybody can make or buy at that level, at 10 stops
  as good as the best quest prize, at 15 stops better than that. The margins at 5, 10 and 15 stops are 10, 15 and 20 % up to level 20 and fall to 3, 5 and 8 % from level 60.
- **Clothes and hats** beat the made ones in hit points, attack, accuracy and dodge as well. Two coats are excepted, Printed Cotton Coat (level 72) and
  Pilgrim's Night Coat (74): they give 130 and 110 hit points where an infantry uniform gives 300. With more they would be 11 to 16 % ahead as a whole.
- **The suits of one profession are not a measure for the coats.** They are quest prizes and rare finds that only one profession can wear, so the coats
  of levels 56 to 84 are held against what everybody can wear. The suits stay stronger up to level 74.
- **Weapons against quest prizes:** a prize is compared as a whole, but without its active skill. Where a copy of 15 stops was weaker, it got hit points and
  accuracy, up to 8 % over the prize where the ceiling allows it (docs/design/expedition-weapons-prizes.csv).
- **Ceiling:** no weapon, coat or hat is stronger as a whole than the best made one ten levels higher. Jewels cannot be made, so it says nothing about them.
  It cannot hold for the coats of levels 56 to 64: no better coat can be made between level 55 and 75, so a coat that beats the made one at its own level also
  beats the one ten levels higher. Beating the made and sold coats goes first; their hit points are as low as that allows (301, a uniform gives 300), and
  they are 2 to 5 % over the ceiling, measured again on 2026-12-29 (docs/design/expedition-ceiling-corrections.csv).
- **The tables make the data.** `tools/overland/pieces.sh` writes the values of all pieces from docs/design/expedition-*.csv. Whoever raises or lowers a piece
  later puts it into expedition-gear-raises.csv or expedition-ceiling-corrections.csv, never into the data alone. The script shows first what would change.
- **As a whole** means: how many times the hit points of the last enemy of a long road the captain can take on and still win every second fight, with everything
  else ordinary (OverlandPrizeTests). It is good to about 2 %.
- **Originals that were too strong** are given as a worn or later-made copy with values of our own; the original keeps its values and stays without a source.
- Durability and weight as the class in docs/gear-progression.md 2, never heavier.
- Recipes make useful things of the country: food, a dye for one's own clothes, a sail cloth, a tool. No recipe makes a better weapon
  than the shops of that level.
- Named weapons, hats and outfits cannot be traded; a double goes to the shop. Otherwise bots would sell the set at the auction
  and nobody would need the road. Recipes and goods can be traded.

### 6.4 How many are realistic

| | One city | First version (4 cities) | All 50 cities |
|---|---:|---:|---:|
| Weapons | 2 | 8, of them 2 new models | 100, of them about 18 new models |
| Outfits (two cuts each) | 1 | 4, of them 1 new model | 50, of them 9 new models |
| Hats | 1 | 4, of them 1 new model | 50, of them 9 new models |
| Recipes | 2 | 8 | 100 |

New models: per region two weapons, one outfit and one hat, made by the 3D session. The rest are the 21 weapons, 20 hats and 25 outfits
we have **[fact]** in new colours and with new trimmings. A colour of its own must keep the cloth grain and the shadows of the
original picture.

### 6.5 What the road leaves in people

The owner, 27 December 2026: some outcomes give everybody on the road a good or a bad effect. The bad one ends with the expedition, the good one lasts an hour longer.
The list is `data/game/overland/effects.json`: seven good ones and their seven opposites. All numbers **[ours]**.

| Good | | Bad | |
|---|---|---|---|
| Well fed | hit points +6 % | Hungry | hit points -2 % |
| Well rested | recovery +10 % | Chilled | recovery -8 % |
| Warm to the bones | defence +8 % | Bruised | defence -3 % |
| In good heart | damage +5 % | Shaken | damage -2 % |
| A steady hand | accuracy +8 % | Smarting hands | accuracy -4 points |
| Light feet | speed +5 %, dodge +1 point | Footsore | speed -5 %, dodge -1 point |
| A clear head | checks +5 | Short of sleep | checks -5 |

- At most three good and two bad ones at a time; the oldest goes. The same one is renewed, never added up. An effect takes the place of its opposite.
- They are ordinary buffs: saved with the character, but an effect of the road and another buff of the same kind (defence, accuracy, dodge, speed, hit points, recovery, damage) do not add up: the stronger one holds (`ClientSession.BuffEffect`, `BuffPercent`). A potion's points count by what they make of the captain's own value. None raises experience, silver or finds, so none is worth a road begun for it.
- A bad one goes by a rest at a camp, by a page with `Ease`, or by asking the Packmaster (Medicine, an easy check, one try a stop). Whoever is on no road loses it within a second, whatever took the road away.
- It is said beforehand: beside an answer that can leave something stands "It does you good for the whole expedition" or "If it fails, that stays with you to the end of the expedition" (`RoadHints`); not beside the free answers of a riddle, where it would tell which one is right. The icon names the cause and how long it lasts.
- The hour runs from coming home, however the road ended, and stands still while one is logged out, as for the other buffs of the game.
- Worst case, measured by a test at every country level: the two worst bad effects, the last stop of the long road, a swordsman alone. With potions they cost at
  most 25 points of his chance and leave at least 60 %; without potions at least 40 % where he had more than 80. The first set (5 to 6 %) broke
  that: accuracy and dodge are taken off each other in points, so a percent of them grows with the level (5 % of dodge is 9 points at level 100),
  and the last fight is long and close, so small losses add up. Hence points for accuracy and dodge, and 2 to 3 % for the rest.

  | Sword, last of 15 stops, % won | none | worst one | worst two | first set, worst two |
  |---|---|---|---|---|
  | level 10, potions / none | 100 / 100 | 100 / 100 | 100 / 100 | 100 / 95 |
  | level 25 | 100 / 84 | 100 / 78 | 100 / 75 | 97 / 56 |
  | level 48 | 100 / 85 | 100 / 68 | 100 / 47 | 100 / 1 |
  | level 75 | 100 / 98 | 100 / 96 | 100 / 92 | 99 / 68 |
  | level 100 | 88 / 76 | 84 / 72 | 80 / 66 | 27 / 14 |

  300 simulated fights each. An axe at level 100 with potions: 71, 64, 58. A gun alone loses this fight from level 48 on with or without effects (5).

## 7. The cities

### 7.1 Levels

There is no "city level" in the data **[fact]**. Some cities have wild monsters nearby, many have none. The column "Lv" is ours
**[ours]**, put between the monsters near a city, the economy tier and the order in which a captain gets there. "Ground" is one of the largest
textures on flat ground outside that city, or inside it where there is no such land, measured in the 0.70 files **[fact]**; each is looked at before use. The two
bosses are models that exist **[fact: ids checked]**; names and stories are ours. "Pieces" names two or three of the six; the rest is fixed when the city is written.

### 7.2 Region A: Aegean and Levant

| City | Lv | What only this city has | Two last stops (model) | Pieces | Ground |
|---|---:|---|---|---|---|
| Athens | 10 | marble burnt for lime, olive water, monks, honey of Hymettus | the head-seller in the quarry (3300047); the Goat of Parnes (3300030) | quarry hammer axe, shepherd's cape; honey cake | `kxj001.BMP` |
| Istanbul | 12 | ice from the mountain, cisterns under houses, wrestlers, wall gardens | the Ice Thief (3205069); the Water-Seller Below (3205066) | cistern knife, wrestler's sash coat; coffee with cardamom | `dmap.bmp` |
| Beirut | 14 | silk worms, cedar snow, Druze villages, dog river inscriptions | the Tax Farmer (3300045); the Cedar Bear (3205146) | mulberry-cutter's falchion, silk vest; raw silk dye | `br056.bmp` |
| Alexandria | 16 | catacombs, the Nile branch, papyrus, salt lake, sunk stones | the Jackal of the Stairs (3300058); the Sealed One (3205143) | boatman's gun, reed hat; papyrus chart | `br056.bmp`, darker tint |

### 7.3 Region B: Western Mediterranean and Iberia

| City | Lv | What only this city has | Two last stops (model) | Pieces | Ground |
|---|---:|---|---|---|---|
| Venice | 22 | lagoon salt, plague island, glass sand, timber rafts | the Raft King (3205070); the Glass Burner (3300048) | glassblower's rod sword; clear glass | `jwai.bmp` |
| Genoa | 24 | mule bridges, slate, chestnut woods, bandit valleys | the Bridge Count (3300045); the Slate Wolf (3205138) | slate axe; chestnut bread | `dai016.bmp` |
| Barcelona | 26 | cork, charcoal, the saw mountain, hermits | the False Hermit (3300044); the Mad Smith (3300043) | cork-cutter's falchion; cork soles | `bslndi01.bmp` |
| Seville | 28 | bulls, orange water, Roman ruins, river mud | the Herd Thief (3205180); the Boar of the Marsh (3300027) | herdsman's lance-sword; orange water | `height.bmp` |
| Lisbon | 30 | windmills, tide mills, wreckers, pilgrim road | the Lamp Man of the cliff (3205070); the Miller's Debt (3300045) | wrecker's gun; salt cod | `020.BMP` |
| Las Palmas | 32 | whistled speech, caves, dragon trees, goats | the Whistler (3205066); the Old Ram (3320801) | leaping-pole axe; dragon's blood red dye | `1037999001.bmp` |
| Madeira | 34 | water channels, sugar mills, fog forest, wine paths | the Sugar Master (3300045); the Channel Breaker (3205180) | cane falchion; wine cask staves | `K05o00009.bmp` |

### 7.4 Region C: The North Sea and Biscay

| City | Lv | What only this city has | Two last stops (model) | Pieces | Ground |
|---|---:|---|---|---|---|
| Bordeaux | 36 | cellars, shepherds on stilts, oyster beds, moving dunes | the Cellar Poisoner (3300048); the Dune Wolf (3300033) | stilt-walker's axe; barrel wine | `ms04017.bmp` |
| Amsterdam | 40 | dykes, peat, eels, bulb traders | the Dyke Cutter (3205070); the Tulip Baron (3300045) | dyke spade axe; tulip dye | `7210047o.BMP` |
| London | 46 | heath roads, hop fields, charcoal, chalk mines | the Gentleman of the Heath (3205069); the Chalk Digger (3300047) | highway pistol; small beer | `222.tga` |
| Hamburg | 50 | tide flats, heath bees, amber, giant graves | the Tide Walker (3205070); the Heath Boar (3300027) | amber sword; amber varnish | `ssaqqq112.bmp` |

### 7.5 Region D: The Norse coast

| City | Lv | What only this city has | Two last stops (model) | Pieces | Ground |
|---|---:|---|---|---|---|
| Oslo | 54 | stave church, timber slides, silver mines, elk snow | the Silver Hoarder (3205048); the Winter Bear (3205147) | log-driver's axe; tar | `sd.bmp` |
| Stockholm | 58 | iron works, lakes on ice, rune stones, copper red | the Forge Widow's Son (3300043); the Lake Wolf (3205138) | forge sword; copper red paint | `dirtys0001.bmp` |
| Reykjavik | 62 | hot springs, lava fields, sheep round-up, law rock | the Outlaw of the Lava (3205050); the Mound Dweller (3205137) | outlaw's axe; sulphur matches | `lkjw005.bmp` |

### 7.6 Region E: Barbary and Arabia

| City | Lv | What only this city has | Two last stops (model) | Pieces | Ground |
|---|---:|---|---|---|---|
| Tripoli | 18 | Roman arches, salt caravans, wells in the sand | the Well Keeper (3205053); the Arch Hyena (3300058) | caravan falchion; date bread | `br056.bmp`, red tint |
| Algiers | 20 | mountain villages, figs, ransom houses, hill forts | the Ransom Clerk (3300045); the Ape of the Gorge (3205098) | mountain gun; fig cake | `Photostogo-402970.tga` |
| Suez | 38 | pilgrim road, turquoise, the dry canal | the Dry Canal Digger (3300047); the Scorpion Nest (3205139) | turquoise dagger sword; pilgrim's water skin | `1045002.bmp` |
| Aden | 60 | the coffee road from Mocha, tower houses, frankincense | the Tower Lord (3205054); the Coffee Smuggler (3205070) | curved falchion; roasted coffee | `mjddi.bmp` |
| Muscat | 64 | water tunnels, pearl camps, watch towers | the Tunnel Ghost (3205101); the Pearl Creditor (3300045) | tower gun; pearl lime | `1046002.bmp` |
| Basra | 68 | marsh houses of reed, date gardens, ruined brick towers | the Marsh King (3205065); the Brick Golem (3205073) | reed-cutter's sword; date syrup | `dmap02.bmp` |

### 7.7 Region F: Africa

| City | Lv | What only this city has | Two last stops (model) | Pieces | Ground |
|---|---:|---|---|---|---|
| Dakar | 44 | story singers, baobabs, salt lake, river traders | the Slaver of the Lake (3205052); the Old Lion Trap (3300028) | singer's staff axe; indigo | `di.bmp` |
| Accra | 48 | gold weights, weavers, forest shrines | the False Weigher (3300045); the Ape of the Shrine (3205098) | gold-weight falchion; woven cloth | `asapy.bmp` |
| Cape Town | 52 | herders, table mountain, wrecks, wild flowers | the Deserter Sergeant (3205070); the Rhino (3205095) | deserter's gun; dried meat | `di001.bmp` |
| Mogadishu | 56 | camel wells, incense, coral houses | the Well Taker (3205053); the Burnt Tower (3205121) | camel stick sword; incense | `1043999.bmp` |
| Luanda | 66 | river court, shell money, raffia, copper road | the Slave Factor (3205054); the River Serpent (3205166) | copper sword; raffia cloth | `groud.bmp` |
| Mozambique | 70 | gold river, stone enclosures, dhow builders | the Stone Lord (3205074); the Night Ape (3324100) | gold-washer's axe; dhow rope | `Sand_L_256.tga` |

### 7.8 Region G: India and the islands

| City | Lv | What only this city has | Two last stops (model) | Pieces | Ground |
|---|---:|---|---|---|---|
| Bombay | 72 | cave temples, hill forts, step wells, monsoon fords | the Fort Robber (3205180); the Tiger of the Ford (3205099) | hill-fort sword; cotton print | `mmai999002.bmp` |
| Sri Lanka | 74 | elephant tanks, gem pits, cinnamon peelers | the Gem Pit Boss (3205054); the Tank Serpent (3205061) | peeler's falchion; cinnamon oil | `xlg00001.bmp` |
| Malacca | 76 | tin streams, river toll, spice gardens | the Toll Raja's Man (3205070); the Fog Tiger (3205100) | wavy sword; pepper sauce | `edwf.bmp` |
| Semarang | 78 | shadow theatre, volcano road, teak | the Puppet Without a Master (3205121); the Ash Golem (3205075) | teak axe; batik wax | `ssaqqq112.bmp`, warm tint |
| Tourane | 80 | marble hills, old towers, lacquer, river fog | the Tower Phantom (3205101); the Fog Serpent (3205056) | lacquer sword; lacquer | `ays001.BMP` |

### 7.9 Region H: East Asia

| City | Lv | What only this city has | Two last stops (model) | Pieces | Ground |
|---|---:|---|---|---|---|
| Quanzhou | 84 | round earth houses, tea hills, old foreign graves | the Clan Enemy (3205180); the Tea Tiger (3205109) | tea-knife falchion; smoked tea | `dim.bmp` |
| Nagasaki | 86 | hidden chapels, potters, sulphur baths | the Kiln Spy (3300048); the Masterless Man (3205090) | potter's sword; blue glaze | `ays023.bmp` |
| Seoul | 88 | ginseng hills, exam travellers, tiger hunters | the Ginseng Thief (3205180); the White Tiger (3205120) | hunter's gun; ginseng tonic | `ssz1054001men1.bmp` |
| Ulleung | 89 | pumpkin fields, storm cliffs, sea lions | the Storm Hermit (3300044); the Cliff Fox (3205110) | cliff axe; pumpkin sweet | `22221.bmp` |
| Jejudo | 90 | diving women, stone old men, lava tubes, horses | the Stone Grandfather (3205115); the Horse Thief (3205180) | diver's knife sword; tangerine peel | `dim099.bmp` |
| Edo | 92 | post towns, fire towers, mountain monks | the Gatekeeper of the Pass (3205091); the Post Town Fox (3205119) | pass sword; persimmon dye | `aw019.bmp` |
| Zhigu | 94 | grand canal, salt pans, new year prints | the Canal Boss (3205180); the Salt Fox (3205111) | canal hook axe; print colours | `tj006.bmp` |
| Beijing | 98 | great wall, coal caravans, crickets, court gardens | the Wall Captain (3205076); the Cricket Magistrate (3300045) | wall gun; cloud brocade | `bjinjw001.bmp` |

### 7.10 Region I: The New World

| City | Lv | What only this city has | Two last stops (model) | Pieces | Ground |
|---|---:|---|---|---|---|
| Tortue | 100 | boucan smokers, hidden stills, wreck beaches | the Smoke Captain (3205070); the Still Keeper (3300048) | boucan falchion; smoked pork | `hill001.bmp` |
| Cruz | 102 | cochineal, silver road, a free town, bees without a sting | the Silver Road Colonel (3205069); the Fever Doctor (3201036) | silver-road pistol; red almonds | `lspms00005.bmp` |
| Salinas | 104 | salt pans, straw hats, cacao, balsa rafts | the Salt Overseer (3205054); the Swamp Serpent (3205062) | salt pick axe; cacao | `qingma004.bmp` |
| Magellan Supply Station | 108 | wind steppe, whale bones, signal fires | the Mutineer (3205180); the Bone Golem (3205080) | whalebone sword; seal oil | `dimianmzl.bmp` |
| San Diego | 112 | dry rivers, oak villages, tule boats, a landing place left behind | the Horse Raider (3205077); the Canyon Coyote (3300028) | oak gun; acorn flour | `wl042.bmp` |
| San Francisco | 114 | redwoods, fog, bear flats, tule houses | the Great Bear (3205148); the Fog Hermit (3300044) | redwood axe; bark dye | `qingao052.bmp` |
| Seward | 118 | glaciers, houses half in the ground, skin boats, whale ice | the Fur Company Man (3205078); the Ice Golem (3205081) | glacier sword; fur lining | `qingice003.bmp` |

Peoples of the New World, of Africa and of Arabia are shown as people with trades and quarrels of their own, never as the danger
itself. The slave trade is shown as the wrong it is; slavers are always enemies, and there is no way to profit from them.

### 7.11 Cities that share a ground

Beirut, Alexandria and Tripoli use the same sand and the same second texture `mahsd8.bmp` in 0.70 **[fact]**. So texture alone does
not make a city. Section 9.4 lists what else is changed.

## 8. How many encounters

**Per city: 12 own encounters and 2 own last stops.** With 3 shared ones that gives:

| Case | Needs | Result |
|---|---|---|
| one run of 15 | 12 encounters | none twice; 9 to 12 are the city's own |
| three runs of 5 | 12 encounters | no repeat, if the captain wishes |
| 12 own of these kinds | 4 fights, 4 people, 2 finds, 1 riddle, 1 rest | the rhythm in 3.3 always works |

For all 50 cities: **600 own encounters, 100 last stops, 36 shared (4 per region), 5 stops of the first expedition: 741 in all.**

What that means honestly:

- An encounter like those in section 14 has about 350 to 450 words. All of them are about 300,000 words of English: three novels.
  And five translations of it.
- Nobody writes 600 good encounters in one go. After about fifty the same three jokes come back. So: in waves of four to seven
  cities, each wave read and played before the next.
- A city gets its Waymaster only when its pack is complete. No city offers a run made of shared encounters.
- To keep the quality: before writing, each city gets a page of facts from history (work, food, law, weather, quarrels). Each encounter must
  pass one question: could it happen in the next city as well? Then it goes out, or into the shared pack.

## 9. The map kit

The kit is a script that makes small outdoor maps from a short recipe. The recipes and the finished geometry are ours and go into git.
Pictures and props stay in the player's 0.70 folder and are named by id.

### 9.1 The way from recipe to game

```
recipe (text, about 60 lines)
   -> maker (own tool, no Unity, runs on the processor)
        1 landform -> height grid, 1 m
        2 path and clearing are cut in, slopes checked
        3 props are set by rules and by hand
        4 walk grid, checks, minimap, preview picture
   -> data/game/rooms/<id>.room        server: ground, props that block, places, enemies
   -> client package <id>.trail        height grid, ground layers, prop list, light
```

Made beforehand, not while playing. So each map can be looked at, checked and put right by hand.

### 9.2 Ground

- Size: 48 x 48 m for talks and finds, 64 x 64 m for fights, 80 x 80 m for a last stop. For comparison: 0.70 interiors are 42 to 91 m
  wide, Athens City 113 m **[fact]**. Walking across takes 12 to 20 seconds at 4 m a second.
- One height per metre, in centimetres. Rocks and walls are props, not terrain. So there is never an overhang in the ground.
- Around the walkable part the ground rises or falls too steeply to walk, and goes on for another 30 m in a coarse grid. So one never
  sees an edge, only a hill, a wood, a river or fog.
- Steepest walkable slope 0.77 (38 degrees). In a trial of mine with that limit the walk grid of 64 m worked **[measured]**.

| Trial, terrain with 40 props **[measured]** | Triangles | Walk grid made in | Size as room text |
|---|---:|---:|---:|
| 48 m, 1 m grid | 2,548 | 98 ms | 105 KB |
| 64 m, 1 m grid | 4,537 | 285 ms | 187 KB |
| 64 m, 2 m grid | 1,120 | 101 ms | 47 KB |
| 80 m, 1 m grid | 7,000 (about) | 732 ms | 293 KB |

So today's server code can already carry such maps. But 741 maps as triangles would be about 130 MB. Hence one new line in the room file:
`ground <x> <z> <step> <columns> <rows> <packed heights>`. A 64 m map is then about 10 to 20 KB **[estimate]**, and a height is read directly
instead of by a search over all triangles (0.03 ms today **[measured]**).

### 9.3 New in the client

| Part | What | Why |
|---|---|---|
| room kind `trail` | outdoor camera, wind, weather by the city's climate, sun with shadow, fog | `RoomLibrary` treats all rooms as indoor |
| ground from a height grid | mesh with a base texture, path and patches as thin layers on top with soft edges | the shell file knows one texture per material |
| quick light | sky share from the height grid (8 directions) and the boxes of the props, not from all triangles | five rays per corner against everything is too slow |
| prop by id | `MODELS/object/<id>.gm` whole, with its textures from the install | today only cut pieces or our own models |
| cut piece | trees and rocks from `MODELS/scene/...` as in `GamePieces` | the best trees of a country are in its scenes |
| grass | the 0.70 grass of the scenes, sown by rule, not where one walks | none in rooms today |
| still water | flat sheet, always where one cannot walk | none in rooms today |

The words a recipe can use, with `terraces`, `gorge`, `danger` and `tint=` added while Athens was built, are listed in
[expedition-writing.md](expedition-writing.md). A thing one can look at (`thing`) has a ring on the ground; in the client the space above
the ring is clicked too, up to 2 m, unless somebody stands there.

If a texture or prop is missing in somebody's install: the client writes one line in the log and shows nothing there. The server still
blocks that spot. So props that block must be on a checked list (9.6, check 8).

### 9.4 Twelve landforms, and why cities do not look alike

Gorge; ridge path; ford; terraces; grove; dune hollow; shore under a cliff; ruin on a hill; crossroads; quarry; causeway through a marsh;
cave mouth with one inner room.

A city uses seven or eight of the twelve. What differs from city to city:

1. the landforms it has, and their measures (a Genoese gorge is 9 m wide and wooded, one near Aden 25 m and bare);
2. ground, path and rock texture, and a tint;
3. trees and shrubs from the scenes of that country;
4. **one set piece of its own per map**: the lime kiln, the ice cart, the tower house. It is built from `solid` shapes of ours with 0.70
   wall textures, and from props;
5. light: hour of the day, haze, sky, weather by the climate of the city;
6. sounds and music of the place, from what we have.

**One map per encounter: 14 per city, 4 more per region.** Region A thus has 60 maps and the Honey Road 5. That sounds like much, but the recipe is short, and a map which fits its story is worth more than a
second use. Two maps of a city may share a landform, never the seed, the size and the set piece. If time gets short, eight grounds for
fourteen stops would be the way to save; I do not recommend it for the first cities.

Interiors (cellar, hut, chapel, cistern) are ordinary rooms, as today, with one door from the outdoor map. Two or three per city.

### 9.5 A recipe

```
trail 1991003 athens-lime-kiln
size 64 64        seed 4107        landform quarry  depth 7  mouth 14
climate athens    hour 16          haze 0.25
ground base mahs027.bmp  path di01.bmp  rock JQ008.bmp
rim  hill 9 wooded
path entrance -> kiln -> exit   width 3.2
set  kiln at 12 -6              (own solids, stone texture JQ005.bmp)
prop 4000118 near kiln 3        prop 4000388 near rim 6
piece athens-olive  scatter 14  keep 2.5 from path
place packmaster 3 from entrance    place burner 2 from kiln
fight area 11 at 4 2
```

### 9.6 How a map is checked for places where one gets stuck

The maker refuses a map that fails one of these. No eye is needed for 1 to 10.

1. From the way in, everything one can stand on is reached by a flood over the walk grid. Islands that cannot be reached are closed.
2. **There and back.** From every reachable cell the way in and the way out are reached again. This finds hollows one can drop into but
   not leave.
3. Every way is at least 1.3 m wide for the body, 2.5 m on the main path, so that a party and a pack animal pass.
4. No pocket: a cell with one open neighbour deeper than 1 m is filled.
5. Every place (person, chest, dig, enemy) is reached to within 2 m, and nobody stands in a prop.
6. In the fight area at least 100 square metres are free, and nothing is thinner than what enemies can walk around.
7. 1,000 random walks and 200 walks along the slopes with the real movement code: none stays on a spot for more than a second.
8. Each prop, texture and piece is found in the install, and its blocking box fits its picture to 0.3 m.
9. The camera: from 200 spots a free view of at least 3 m.
10. The height one walks at is the height of what one sees underfoot, and nobody walks into water deeper than 0.6 m, in any state of the map
    (`OpenVCO.Trails floors <recipe> ...` lists every such spot; `make` refuses a map with deep water or with 3 square metres one sinks into by more than 35 cm).
11. `reach <rooms> <stories>` plays every story through and looks at every state of its map that comes about (a tide in, a stack fallen, the last enemy's tricks): things and enemies’ places are at most 2.4 m, people one talks to at most 1.6 m from ground that hangs together with the way in (their page opens within 2.5 m, and a walk may end short). A test asks the same.
12. A person looks at four pictures and the minimap, and later walks the map once.

And for whatever slips through: the Packmaster has the line "I am stuck, bring me back to the road". It works always, except in a fight.

### 9.7 Cost of one map

Recipe about 60 lines. Making and checking: some seconds of computer time **[estimate from the trial]**. Looking and correcting
takes most of the time: about two rounds. A set piece with a new shape costs as much again. Section 17 has the effort for all.

## 10. Windows

All use the look of the existing windows. Every text in six languages.

**The Waymaster**

```
+-- Kyriakos, Waymaster of Athens ------------------------[x]+
|  "The road is dry and the monks have wine. Where to?"      |
|                                                            |
|  Country: Attica        Level 10      You: Sword 14        |
|  ( ) A day out        5 stops    about 25 min   silver  40 |
|  (o) A week inland   10 stops    about 45 min   silver  80 |
|  ( ) The long road   15 stops    about 70 min   silver 120 |
|                                                            |
|  With you: Marta (medic), Yusuf (guard)                    |
|  Enemies: hit points 220 %, attack 116 %, one more         |
|                                                            |
|  Finds of Attica        2 of 6                             |
|  [axe] [ ? ] [cape] [ ? ] [ ? ] [ ? ]                      |
|                                 [Set out]   [Not today]    |
+------------------------------------------------------------+
```

**Choosing the way** (at the Packmaster)

```
+-- Photini, Packmaster ------------- stop 3 of 10 -------[x]+
|  o--o--(3)--.--#--.--.--.--.--X      # camp   X last stop  |
|                                                            |
|  [picture]  Up through the olives      voices              |
|             "Two men shouting. About water, I think."      |
|  [picture]  The old quarry road        danger              |
|             "Nobody has come down it since noon."          |
|                                                            |
|  [Rest here: +40 %]  [Open the packs]  [Go home]           |
+------------------------------------------------------------+
```

**A talk with a check** (the existing talk window)

```
+-- Stamatis, lime burner -----------------------------------+
|  "Stone is stone. The kiln does not read."                 |
|                                                            |
|  1 Give him 30 silver for the slab.                        |
|  2 "Who told you it was only stone?"                       |
|      Eloquence 4 against 4: 60 %.  You saw the face: +10.  |
|  3 Lift it off the cart yourself.                          |
|      Bare-handed 12 against 10: 64 %.                      |
|  4 Leave him to his work.                                  |
+------------------------------------------------------------+
```

**Going home, and the end**

```
+-- Home already? -------------+  +-- The expedition is over --------+
| You keep:  1,240 silver      |  | 10 of 10 stops     Attica        |
|   3 olive oil, 1 drawing     |  | 1,240 silver    5,300 experience |
| You leave: stops 7 to 10     |  | 3 olive oil     1 drawing        |
|   and the last chest         |  | New: Shepherd's Cape   (3 of 6)  |
|  [Go home]    [Stay]         |  |                        [Good]    |
+------------------------------+  +----------------------------------+
```

Numbers in the drawings are examples. The Codex gets a page "Overland" with the finds of each city and where they can turn up.

## 11. Data, save and protocol

### 11.1 Files

| File | Holds |
|---|---|
| `data/game/overland/rules.json` | lengths, chances, scaling, shares |
| `data/game/overland/<city>.json` | level, Waymaster and Packmaster, pack of encounters, last stops, pieces, goods |
| `data/game/overland/shared-<region>.json` | the four shared encounters |
| `data/game/overland/recipes/*.trail.txt` | map recipes |
| `data/game/rooms/19910xx.room` and following | finished maps |

Scene ids: 1991000 to 1995999, one hundred per city; 1996000 to 1996999 shared ones and the first expedition. They are inside the range
of our rooms, and none is used today **[fact]**.

An encounter:

```
{ "Key": "athens-lime-kiln", "Kind": "people", "Map": 1991003, "Landform": "quarry",
  "Hearsay": "Smoke from the quarry. White smoke.",
  "Piece": "athens-quarry-axe",
  "Talk": [ { "Id": "start", "Who": "burner", "Says": "...",
      "Answers": [ { "Text": "...", "Check": { "Skill": "SKILL_SPEECHCRAFT", "Hard": 0,
                       "Help": [ { "When": "saw-face", "Add": 10 } ] },
                     "To": "sold", "Else": "angry" } ] } ],
  "Ends": { "saved": { "Pay": 100, "Goods": [...] }, "burnt": { "Pay": 60 } } }
```

The talk is the format of the company quests plus `Check` and `Else`. Three new things an answer can do: start a fight, change a state of the
map, give or take something.

### 11.2 Save

One new optional block in the character record:

```
"Overland": { "City": 1024, "Length": 10, "Seed": 77120193, "Stop": 3, "Settled": false,
  "Now": "athens-lime-kiln", "Offered": ["...","..."], "Been": ["...","..."], "Said": ["saw-face"],
  "Rolled": { "start/2": true }, "Paid": [1,2] },
"OverlandDone": { "athens": { "Pieces": [...], "Last": [["..."],["..."]], "Runs": 4, "Boss": "..." } }
```

An old save has neither: that reads as "no run, nothing found". Nothing else changes. If a later version has renamed an encounter which
a save stands in, the stop is drawn anew and is not lost. A payment and the mark `Paid` are written in the same save, so nothing is paid twice
or lost. This fits the plan in docs/design/saving.md, which changes when a save is written, not what is in it.

### 11.3 Protocol

As with the rooms: text orders from the client, tables back. No new message number.

| Order | Meaning |
|---|---|
| `/overland open` | what the Waymaster shows |
| `/overland start <city> <5, 10 or 15>` | set out |
| `/overland go <1 or 2>` | choose the way |
| `/overland rest`, `/overland packs`, `/overland stuck` | at the Packmaster |
| `/overland home` | go home; needs the confirmation number that came with the question |

Tables back: `Overland_City`, `Overland_Run`, `Overland_Ways`, `Overland_End`. Checks travel as a Note of the existing talk page. The server decides everything
again: place, reach, stop, length. Any other order in a run is refused with one plain sentence. Go in docs/protocol.md when built.

## 12. Bots

- **In the party:** they follow from stop to stop as they do into copies now. They fight by role. They lend their skills in checks (4.3). At a stop with
  people they stand about and do not talk over it.
- **On their own** (built, `ActivitySimulator.Overland.cs`): a pursuit for the abstract bots, who live by numbers and not by maps. A bot picks a country whose
  enemies it dares (at most one level above its weapon, at most ten below), pays the supplies, and is away for the planned time. The draw of the stops, the
  enemies with their numbers, the pay, the quarter for what it has settled before, the chances of pieces and goods, and the effects of the road are the
  player's. It fights with its own weapon and armour, so it can lose. Where a stop can end well or badly it does well three times in four **[ours]**.
- **One sees it:** a bot stands a few minutes at the Waymaster before it sets out and after it is back; on the road nobody can meet it; they wear pieces from their runs; they talk about it
  ("The bridge was gone. We went round."). They can be asked to come along by the party words that exist.
- **The market:** what they bring home is goods and recipes in ordinary amounts. The effect on prices is checked in the 30-day simulation.
- Not in the first version: full bots that visibly walk through a run of their own.

**Pack animals** have a design of their own (`docs/design/packanimal.md` in the worktree vco-wt-packanimal). The two fit together, and neither needs the
other. The captain's own animal comes along to every stop, and its bag is open everywhere (the owner, 2026-12-27). It is never taken, hurt or
needed. That design offers a small service (`HasAnimal`, `FreeSlots`, `FreeLoad`, `Put`, `Take`, `Lock`, `Unlock`); finds go through it when it exists, and into the bag when it
does not. The Packmaster's own beasts or carts are only scenery and carry nothing for the player.

## 13. The first expedition from Athens: "The Honey Road" (one full run)

This is the run the quest chain sends a beginner on. It is agreed with the design of the chain (docs/design/tutorial-companies.md on branch
`tutorial-companies`): Verne gives and takes the task, everything between is here.

| | |
|---|---|
| Key | `athens-honey-road` |
| Start | Kyriakos, Waymaster of Athens, in Athens City near (14, 16), six metres from the Skill Tutor and 13 m from Verne. That ground is walkable **[fact: tested in our grid]** |
| Who can | everyone; meant for level 13, alone, with the weapon from the quest before |
| Cost | nothing, no ship, no company, no pet; being beaten costs nothing, not even reputation |
| Order | fixed; the choice at the first stop changes the second map's entrance and one sentence, not the length |
| Enemies | level 6; the thief level 8 |
| Time | 10 to 15 minutes **[estimate]** |
| Endings remembered | `exp-first-treasure`, `exp-first-early`, `exp-first-beaten`; a repeat never overwrites them |
| Again | at Kyriakos, any time; the honey is in the chest each time, the keepsake only once |

**Kyriakos** looks as if he were about to leave, and has looked so for eleven years.

> "You're Verne's. He sends me the ones with clean boots. Three things, then you know what I know. Photini walks with the loads; what you've
> earned is yours, whenever you turn round. The road forks, and she tells you the truth about both ways, as far as she has it. And when an
> answer has a number beside it, that's your chance. The number doesn't lie. People do."
>
> 1 "Where does it go?" - "Up Hymettus, to the bees. Down again with honey, if there's any left. Somebody's been helping himself."
> 2 "I'm ready."
> 3 "Not today." - "The mountain was there yesterday."

**Stop 1. The fork** (find; map: crossroads, morning, thyme and stones). Photini ties a load on the hand cart.

> "Left is the stream bed. Shade, and stones that turn. Right is the ridge. Sun, and you see who's coming. Neither's wrong. Pick one, that's
> the whole trade."
>
> 1 "The stream bed." Shade: he starts the next stop with full hit points. In the gravel lies a small purse: 15 silver.
> 2 "The ridge." From above he sees a man running between the hives with a sack. At stop 5 he knows him again.

*Teaches: a choice, and that both sides give something.*

**Stop 2. The beekeeper** (people; map: terraces, wicker hives plastered with clay). Old Lambros stands before his hives with a smoking pot. The path
goes through between them.

> "Stop there. No. There. You're breathing at them."
>
> 1 "I'll breathe the other way. May I pass?" *Eloquence, needed 1.*
>    Works: "Manners. The last one had a sack instead." He lets him through and gives him a honeycomb (heals).
>    Fails: "You talk like a wasp." He passes, but gets stung: 8 hit points.
> 2 "That thyme's drying out on the south side." *Planting, needed 1.*
>    Works: "...It is. Sixty years, and a sailor tells me." Honeycomb, and a bag of thyme.
>    Fails: "That's sage." Stung: 8 hit points.
> 3 "Give me that hive. You shouldn't be lifting it." *Bare-handed Fighting, needed 1.*
>    Works: he carries it over in one go. Honeycomb.
>    Fails: it tips. Eleven bees take it personally. 8 hit points.
> 4 "What can I do for you?" *No check.* He carries three hives across the terrace, one after another. It takes a minute. "Slowly. They've had a week."
>    Honeycomb.
>
> Afterwards, always: "He comes at noon, the one with the sack. Wears my own straw mask so they won't know him. They know him."

*Teaches: a check in a talk, the number, that a failure is not the end, and that there is a way without a check.*

**Stop 3. What follows honey** (fight; map: dry gully). Broken comb lies in the path. Birds go up. Two jackals (model 3300058, level 6).

> Photini: "They won't be talked to. I'll hold the cart."
> Afterwards: "Sit a moment. It's no shame, I sit all day." *(Rest: 40 %.)*

*Teaches: the warning sign, a small fight, resting.*

**Stop 4. The spring of the monastery** (camp; map: grove with a small chapel). A monk sells bread and says nothing about it.

> Photini: "That's the last water. You've got what you've got, and it's yours. If you go home now, nobody will say a word, least of all me. Or
> there's one more hollow, and he's in it, and so is the chest. Home, or on?"
>
> 1 "Home." - "Good. Your feet know best." *(asked once more, with the list)*
> 2 "On."
> 3 "What do you think?" - "I think you have more bread than bruises. But I only push the cart."

*Teaches: going home early is allowed and costs nothing.*

**Stop 5. The hollow** (last stop; map: quarry with an overhang). A man in a beekeeper's straw mask sits on a chest and eats honey with a knife.

> **The Man in the Mask:** "Is he with you? The old man? No? Then you've seen nobody, and you can have a spoon."
>
> 1 "I'll have the chest." Fight.
> 2 *(took the ridge)* "I saw you run from bees." - "Everybody runs from bees!" He is angry and hits wide for the first ten seconds: his hit rate -20 %.
> 3 "Take off the mask." - "I can't. The strap's stuck." It is. Fight.

Model 3300047, level 8, hit points 150 % of `WildAt(8)` **[ours]**. His trick: at half his hit points he kicks over a hive. A cloud stands on one
spot for eight seconds; whoever steps out of it is not hurt. Photini calls: "Out of there!"

> Beaten, he sits down: "Take it. I don't even like honey. I like *having* honey."

**The chest:** 3 jars of Hymettus honey (food), silver from the budget of level 6, one ordinary drawing of level 10. The first time: **the Straw Mask**, a
hat with defence 1, worth nothing and good for a laugh. Lambros is at the edge of the hollow: "Keep it. I've plaited a new one. It has a better strap."

**Home.** Kyriakos: "Clean boots, I said. Look at them now. Come back when you want the real roads. Those I don't choose for you, and neither
does she."

### How a normal run of 5 from Athens could be drawn

| Stop | Offered | Taken | Kind |
|---:|---|---|---|
| 1 | The Reader of Stones / Goats on the Graves | the first | people |
| 2 | The Toll at Daphni / The Two Brothers' Water | the toll | fight |
| 3 | The Two Brothers' Water / The Cave of the Nymphs | the water | riddle |
| 4 | The Ikon Painter / The Shepherd's Fire (shared) | the painter | rest |
| 5 | The Head-Seller | - | last stop |

## 14. Six sample encounters: two cities, one region

Athens and Istanbul are both in region A. The three of each show what is meant by "its own".

### 14.1 Athens (level 10)

The pack of twelve: **fights** The Toll at Daphni, Wolves at the Fold, The Oil Press at Night, The Watch Tower; **people** The Reader of Stones,
Goats on the Graves, The Bride's Donkey, The Schoolmaster of Kephisia; **finds** The Cave of the Nymphs, The Ship on the Hill;
**riddle** The Two Brothers' Water; **rest** The Ikon Painter.

#### A1. The Reader of Stones (people; quarry map, a lime kiln smoking, 4 in the afternoon)

*Hearsay: "Smoke from the old temple. White smoke."*

A lime kiln burns. Stamatis feeds it with marble from the field behind it. On the cart lies a slab with a face. A thin man in black, Master Crusius, sits in front of
the cart so that it cannot go on.

> **Stamatis:** "Tell him to get up. He's been there since the morning. He's holding hands with it."
> **Crusius:** "I am reading. There are four lines, and he wants to make whitewash of them."

One can look at the slab first. The face is a girl's, with a hare in her arms. Under it are four lines. *(Seen: +10.)*

> 1 *(30 silver)* "What does lime for one wall cost? I'll pay for the slab."
>    **Stamatis:** "For thirty I'd sell you the kiln." **Ending: saved.**
> 2 "Who asked for the lime, Stamatis?" *Eloquence, normal.*
>    Works: "The priest. For the church wall." - "Then the priest gets a wall with a girl on it, and you go home early." He scratches his neck. "She'd look at him. All
>    through Lent." He laughs till he coughs, and turns the cart. **Ending: saved.**
>    Fails: "You're one of his." He gives the cart a push. Crusius lies in the dust, the slab lies in the kiln. **Ending: burnt.**
> 3 *(to Crusius)* "Then read, and quickly. I'll keep him busy." He helps Stamatis to break other stone. *Mining, easy.*
>    Works: Stamatis likes how he strikes. There is time for all four lines. **Ending: read.**
>    Fails: a splinter, 6 hit points, and time for two lines. **Ending: half read.**
> 4 "It's his stone. Let him work." **Ending: burnt.**

| Ending | What follows |
|---|---|
| saved | full pay. Crusius: "I can't give you anything. I can tell you what she says." He reads: *"I am Philto. I was quick. The hare was quicker, until he loved me."* The slab goes to the church wall. |
| read | full pay. The slab burns, the lines are in his book. "Now there are two of us who know her." |
| half read | 80 %. "I am Philto. I was quick." - "And then?" - "That's all we have now." |
| burnt | 60 %, and a sack of lime (goods). Crusius says nothing. At the end he takes a warm piece out of the ashes and puts it in his pocket. |

Each ending can give the city's piece: **Philto's Hammer**, a quarryman's axe. Whoever saved her finds the word `philto` remembered: in the last stop the head-seller offers him
"a girl with a hare, a copy, very old", and one more answer is open.

#### A2. The Two Brothers' Water (riddle; olive terraces, a channel, a sluice, noon)

*Hearsay: "Two men shouting. About water, I think. It's always water."*

Nikos has the upper grove, Petros the lower. Each may open the sluice until the shadow of a peg reaches a notch in the stone: Nikos in the morning, Petros in the afternoon.
Petros' trees are dying.

> **Petros:** "He steals. I don't know how. I've sat here three days and watched him not steal."
> **Nikos:** "Hear that? Three days he sat. His trees did the same."

What one can look at, in any order:

- **The stone.** Five notches. Four are grey. The one for noon is white and sharp.
- **The peg.** Olive wood, smooth. At its foot is an old hole, a hand further east, stopped with clay.
- **The channel.** Below the sluice it is dry, no leak. Frogs above, none below.
- **The mother.** Kyra Vasso sits in the shade and shells beans. "I'm not saying anything. I've two sons."

> **Who is right?**
> 1 "The peg has been moved. Noon comes later now." **Right.** The notch is new as well: one trick needs the other.
> 2 "There's a leak further down." Wrong. They search for an hour and find the frogs' opinion.
> 3 "Nobody steals. It's a dry year." Wrong. Petros sits down again. Nikos brings the stranger wine, and that is an answer too.
> 4 *(after the mother)* "You know, Kyra. You need only stop shelling." *Eloquence, hard.* Works: she gets up, takes the peg out and puts it back into the old hole.
>    Fails: "Beans don't shell themselves."

After a wrong answer one may look again and try once more, for 80 %. Nothing gets worse.

Right, and now Nikos stands there with a red face:

> 1 "Put it back. I haven't seen anything." The brothers do it together and do not speak. Full pay, a jar of oil from each: Nikos' is the better one.
> 2 "Tell your brother." - "...The boy was ill. I needed the oil for the doctor." - "You could have asked." - "I'd have had to ask *you*." Full pay. Petros carries the first bucket
>    to the upper grove. **Remembered: the brothers.** On a later run the grove is green.

#### A3. The Toll at Daphni (fight; a pass between walls, evening)

*Hearsay: "Soldiers at the monastery pass. New ones. Very friendly."*

A rope across the road. Three men in janissary hats. Their sergeant holds out a paper.

> **The Sergeant:** "Road toll. By order. Ten silver a head, and the cart counts as a head."

One can look: the paper is upside down. The hats are too big. Behind the wall somebody in a shirt is tied to an olive tree and shakes his head very hard.

> 1 *(10 silver each)* "Here." - They let him through. Behind the bend Photini says: "I've paid that toll twice this year. To different sergeants." **Ending: paid**, 50 %, and it is over.
> 2 "Which regiment?" *Eloquence, normal; the paper seen +10, the hats +10.*
>    Works: "The... second." - "Second what?" One of the three starts to run. Then one more. Only the sergeant is left, and he draws. **Fight against one.**
>    Fails: "The one with the swords." **Fight against three.**
> 3 "You're holding it upside down." **Fight against three**, but the sergeant looks at the paper once more: the first blow is the captain's.
> 4 Go round through the reeds. *Voyage, easy.* Works: he comes out behind them, at the man in the shirt. **Two enemies, one of them busy with the rope.** Fails: reeds are loud. **Three.**

Enemies: model 3205066, level 8 to 10. Who carries on his back a hat that is too big sees badly: they notice one late from the side.

> **The man in the shirt:** "Sergeant Halil, second regiment. If you ever tell anybody about the shirt, I'll deny you were here." He counts the money from the box and pushes half of it over.
> "That's evidence. It got lost."

Ending with a fight: full pay. Halil is remembered. He stands at the last stop of a later run, in his own hat, and takes one of the enemies on himself.

#### A last stop of Athens: the Head-Seller

A marble quarry on Pentelikon by lamplight. Skouras (model 3300047, level 12) saws heads off statues; whole ones are hard to ship. He talks prices while he fights. **His trick:** he knocks a wedge
out, a block slides down the ramp. One hears the wedge, sees the dust and has two seconds. If the block hits him instead, he loses 15 % of his hit points. *(Whoever read Philto's lines may ask for the girl with the hare. He
looks round for a moment: the first blow is free.)* Chest: under the sawn heads.

### 14.2 Istanbul (level 12)

The pack of twelve: **fights** The Ferry Dogs of Uskudar, The Coffee Raid, Thieves on the Aqueduct, Graveyard of the Tall Hats; **people** The Ice Must Not Wait, The Wrestler's Oil, The Kite over the
Barracks, The Letter Writer; **finds** The Cellar That Catches Carp, The Gardeners at the Wall; **riddle** The Clockmaker's Two Noons; **rest** The Birds' Hospital.

#### I1. The Ice Must Not Wait (people; mountain road, a cart with a broken wheel, already hot)

*Hearsay: "A cart that drips. They wouldn't let me look."*

Snow from the mountain, packed in felt and straw, for the palace kitchens. The wheel is broken. Water runs from the cart in a thin line down the road.

> **Bekir, ice carrier:** "Don't stand there, you're warm."
> **His boy Ilyas:** "It was twelve blocks, uncle. It's ten now."
> **Bekir:** "It's *eleven*."

While one talks, it drips. This is no clock: only the number of answers counts. Eleven blocks now, one less with every answer that does not help.

> 1 Mend the wheel. *Shipbuilding, normal; a plank in the pack +15.* Works: it holds. Fails: it holds up to the bend. One block, and then once more by hand.
> 2 "Take the straw off. It's wet, it's cooking them." *Medicine or Alchemy, easy.* Works: Bekir curses because the stranger is right. No more dripping. Fails: "Forty years," says Bekir, "and I've never been told that." One block.
> 3 "Whose ice is it, Bekir, if nobody counts it?" *Eloquence, hard.* Works: "Ten were ordered." - "And eleven loaded." - "For the dripping." - "Then let one drip here." See below. Fails: he puts his hand on the felt as if on a horse. One block.
> 4 Carry. *No check.* Everyone takes a block on his back, down to the spring, where another cart stands. It is far, wet and very cold. Two blocks lost, nobody else.

| Arrived with | What follows |
|---|---|
| 10 or more | full pay. "The Sultan's sherbet," says Bekir. "And he'll say it's too cold." |
| 7 to 9 | 85 % |
| fewer | 70 %, and Bekir gives him the last piece: "Eat. It can't be delivered any more. It has never been so good." |
| answer 3 worked | the eleventh block goes to the fever hospital by the road, and Ilyas carries it, running. Full pay. Remembered: `ilyas`. He knows where the Ice Thief's back door is (last stop: one enemy less). |

#### I2. The Cellar That Catches Carp (find, with a room below; an old house, then a cistern)

*Hearsay: "A woman who sells fresh fish. Two hours from the sea."*

Widow Zehra has a hole in her cellar floor, a line, and a carp for each customer.

> **Zehra:** "My mother fished here. Her mother fished here. I've never asked what's under it, because it's under *my* house." Pause. "Since Friday there's a light in it."
>
> 1 "I'll go down." She has a ladder. She has always had a ladder.
> 2 "What does the light do?" - "It goes back and forth. Fish don't do that." *(Knows: it is one man, not several. +10.)*
> 3 "Block the hole up." - "And live on what?" The encounter ends with 40 % and a carp.

**Below:** columns in black water, a walkway of planks, two of them rotten (one sees that they are darker). At the back is a landing of dry bricks: sacks, a mill, a small brass pot, and a man grinding coffee as quietly as one can.
Coffee has been forbidden since the great fire, and it can cost one's head.

> **Yakub:** "If you're from the watch, I drowned. If you're a customer, it's two silver."
>
> 1 "Two silver." The best coffee of the voyage: strength for the next fight (hit points +10 % at the next stop). Yakub gives him the recipe if the piece falls. **Ending: guest.**
> 2 "The woman upstairs sees your light." *Eloquence, easy.* Works: he is horrified. "She has *seen* me? What does she sell the carp for?" From now on he pays her rent, in coffee, and she stops asking. **Ending: lodger**, full pay and both are remembered.
>    Fails: he blows the lamp out. One finds the way back by feeling the columns. 80 %.
> 3 Take the sacks. A fight with Yakub's brother-in-law, who has been sitting behind the fourth column all the time (model 3205066, level 11). **Ending: robbed**: two sacks of coffee, 70 %. Zehra's line is cut the next morning.
> 4 Look at the third column. *Mining, normal.* Works: at its foot is a stone head, upside down, with snakes for hair; behind it a loose brick and somebody's old savings. Fails: a wet arm.

#### I3. The Wrestler's Oil (people; a meadow by the river, drums, many spectators)

*Hearsay: "Drums in the meadow. Come on, I'll lose ten silver, I want to."*

Two men shine with olive oil. Big Kara Mustafa has thrown everybody. Opposite him nobody is left. His old master, blind, sits at the edge and listens.

> **The crier:** "Who has a mother who'll be proud either way?"
>
> 1 Wrestle. *Three rounds, Bare-handed, normal; two won are enough.* Before each round one chooses: **wait** (+10, but if it fails 6 hit points), **the legs** (no change), **the belt** (-15, wins two rounds at once).
> 2 Sit down beside the blind man first. "He breathes through his mouth before he goes for the legs. I never got that out of him." *(+10 in each round.)*
> 3 Bet 20 silver. On Mustafa: 25 back if he wins, and he does unless one wrestles oneself. On oneself: 50 back.
> 4 Look at the oil jars. *Alchemy or Planting, easy.* Works: Mustafa's jar has resin in it. His hands stick, everybody else's slip. Fails: it smells of oil.

If one knows about the resin:

> - Tell the crier. Uproar. Mustafa is sent home. Full pay, and nobody sings.
> - Tell only Mustafa. He turns grey: "The jar's from my brother." He washes, takes the common jar and wrestles honestly: *needed 3 less.* Win or lose, he lifts the stranger on his shoulders. Full pay, remembered: `mustafa`.
> - Tell the old master. "I know. I can hear it. I was waiting to see who'd say so." He gives him his own belt cloth, if the piece falls: **the Wrestler's Sash Coat**.

Won or lost: at least 80 %. A meadow does not punish losing, only staying away.

#### A last stop of Istanbul: the Ice Thief

An ice pit in the hill, a round brick room with one door (model 3205069, level 14). **His trick:** he slams the door, and it is dark for six seconds. He can be heard on the ice, left or right. Whoever stands still by the wall does not slip. One of
his two men leaves by the back door if Ilyas has told where it is. Chest: frozen into a block; it opens when he is beaten.

### 14.3 How they differ

| | Athens | Istanbul |
|---|---|---|
| What people quarrel over | stone, water, who owns the past | time, permits, what lies under one's house |
| Landforms | quarry, terraces, pass | mountain road, cellar with cistern, meadow |
| Light | white afternoon, dry haze | morning cold, dark below, green river |
| Typical checks | Mining, Planting, Eloquence | Eloquence, Bare-handed, Shipbuilding, Alchemy |
| What one brings home | oil, lime, honey | coffee, ice sherbet, sash cloth |

History behind them: old marble was burnt for lime in Attica for centuries. Snow from the mountain near Bursa was carted to the palace. A traveller of the 16th century tells of people in Istanbul who fished through holes in
their cellars into the great cistern. Coffee houses were forbidden after the fire of 1633. The Attic beekeepers kept bees in wicker hives plastered with clay. All from general knowledge; each city's page of facts must name its sources before texts are final.

## 15. Models and textures

Checked on 2026-12-27 against the player's install, by a small drawing program of mine that runs on the processor **[fact]**. "Missing" means: my program
did not find a texture in three object folders. The client may find it elsewhere; until that is checked, the prop stays off the list.

| Use | Ids seen and in order |
|---|---|
| Crates, chests, barrels | 4000118, 4000223, 4000224, 4000225, 4002328, 4002329 |
| Trees | 400037415, 400037515, 400037715, 4000801, 4000806, 4000807, 4004007; trunk 4000374 |
| Shrubs, plants | 4000548, 4000551, 4000577, 4000759, 4000768, 4002484 (banana), 4004001, 4004002, 4004004, 4004005, 4004008 (reeds) |
| Stumps, logs, planks | 4000230 to 4000234, 4000624, 4000628, 4000790, 4000825, 4000826 |
| Stones | 4000388, 4000390, 4002361 (carved base), 4002365 (rubble), 4002482 (crystals) |
| Towers and walls | 4000002, 4000011, 4000014, 4000088, 4000310, 4000325, 4000397, 4000467, 4003179 |
| Camp and work | 4000254 (post), 4000255 (boat), 4000297 (straw stall), 4000572 (straw), 4001110 and 4001120 (nets), 4001440 (hide), 4001941 (loom), 4001943, 4001944 |
| Market | 4002031, 4002033, 4002047 (round tent), 4002049, 4002050, 4002051 |

| Not usable yet | Why |
|---|---|
| 4002043 to 4002046 (wagons) | wheels or load without texture. The hand carts 4002035 to 4002038 find all of theirs in the client **[fact, checked while building]** |
| 4002039 to 4002042 (stalls), 4000213 to 4000216 (furniture), 4000299 (camp fire), 4000381 and 4002240 (rocks), 4000498, 4002239 | textures missing |
| 4001833, 4001843, 4001853, 4001863, 4001873 | look like spiked kegs and mines, not rocks |
| 4002546, 4002547 (notice boards) | carry papers we must not use |
| 4002111, 4002114 to 4002116 | Christmas things |

- The survey of 51 scenes found every large ground texture in the install, except `water.ifl` (Madeira, Las Palmas) and one of Seoul **[fact]**. The kit names water itself.
- Rocks and trees of a country come as cut pieces from its own scenes, for Athens from `tree` and `stone` of scene 1024999. Each cut needs a box drawn by hand, about 40 per region.
- People: models of townsfolk that exist, for Kyriakos for instance 3201017, for Photini one of the women's models; chosen when building.
- What is missing as a whole: a camel as a prop, a lime kiln, wicker hives, an ice cart. They are built from our own simple shapes with 0.70 textures.

**Texture packs of new pieces, before every client build.** The game reads the pictures of our own models and rooms from `.textures`
files (BC7). Git ignores them, so a fresh worktree has none, and the Unity build stops with "ItemModels cannot be released:
... .textures is missing". This happened on 2026-12-28 with the clothes of the new cities. The release build needs these steps, in this
order, in the client folder that is built:

1. Merge all branches with new models or rooms first. A model or picture changed later needs a new pack.
2. Take over packs already made: copy the `.textures` files from a worktree in which model and pictures are the same, byte for byte.
3. `dotnet build -c Release tools/ItemModelCheck`, then
   `dotnet tools/ItemModelCheck/bin/Release/net9.0/ItemModelCheck.dll textures Assets/StreamingAssets/ItemModels` and the same with
   `Assets/StreamingAssets/Rooms`. It writes only what is missing or older than its picture, and may be stopped and started again.
   With two threads on a busy PC it needs about a minute a model: start it well before the build.
4. Run both once more: "0 pack(s) written" means the build can start.

## 16. Risks

| Risk | How bad | What we do |
|---|---|---|
| 700 texts of equal quality | the biggest | waves; page of facts per city; owner reads one city before the next is written |
| Outdoor light, shadow and grass in rooms cost frames | high | one map to the end first (step 2), measured on the owner's settings |
| Maps look poor beside 0.70 land | high | same step: a picture beside a 0.70 scene, the owner judges before 13 more are made |
| Translations into five languages lose the humour | middle | short sentences, a note for the translator on each joke |
| A run that takes 70 minutes is lost by a fault | middle | saved at every change; the same seed makes the same run again |
| Enemies too strong or too weak in some cities | middle | simulation for all 50 levels, alone and with 2 to 5, before each wave |
| Bots flood the market | low | named pieces not traded; 30-day simulation |
| Props without texture | low | check 8 |
| Name mix-up with the search parties at sea | low | "Overland" everywhere |
| History that offends or is wrong | middle | sources per city, peoples with a life of their own, a second reader |

## 17. Building order and effort

1. **Rules without pictures.** Data, draw, checks, scaling, save, orders, with stand-in maps. Tests.
2. **One map, whole.** The recipe maker, the ground line, the room kind `trail` in the client, light, weather, props by id. The lime kiln, to the end. *The owner looks at it here.*
3. **The Honey Road.** Five maps, texts, Kyriakos and Photini, the quest kind for the chain.
4. **Athens.** 12 encounters, 2 last stops, 6 pieces; the windows; the Codex page.
5. **Bots** in the party and as numbers.
6. **Istanbul, Beirut, Alexandria** and the four shared ones of region A.
7. Texts in five languages, value ledger, guide, play test. Then the waves.

**This version holds all 50 cities** (the owner, 2026-12-27): 600 own encounters, 100 last stops, 36 shared, the Honey Road. Athens is finished first and shown.
Then several writers work on the regions side by side, by the handbook docs/design/expedition-writing.md, as section 17.1 says.

A useful order, the way a captain gets there: (1) Athens, Istanbul, Beirut, Alexandria; (2) Tripoli, Algiers, Venice, Genoa, Barcelona, Seville, Lisbon; (3) Las Palmas, Madeira, Bordeaux, Suez, Amsterdam, Dakar, London;
(4) Accra, Hamburg, Cape Town, Oslo, Mogadishu, Stockholm, Aden, Reykjavik; (5) Muscat, Luanda, Basra, Mozambique, Bombay, Sri Lanka, Malacca, Semarang, Tourane; (6) East Asia; (7) the New World.

Effort. I write about 1,000 tokens in 7 seconds, so typing is the small part; reading, building, simulating and looking at pictures is the large one.
All times are my working time and **[estimate]**.

| Work | Time |
|---|---|
| steps 1 to 5 without the texts: server, client, map kit, windows, bots | 5 to 8 hours; the outdoor look is the uncertain part |
| one encounter: text, data, map recipe, five translations | about 1 minute to write, 3 to 4 with checking and a second draft |
| one city: 14 stops, page of facts, 6 pieces, simulation | a good hour |
| the system and the first four cities | 10 to 13 hours |
| the other 46 cities | 46 to 55 hours |

Not in it: the new models of the 3D session, for which I have no basis, and the owner's own time. Reading one city takes about half an hour (6,000 words);
playing its three lengths once takes about two hours and twenty minutes. **That, not the writing, sets the pace of the waves.**

### 17.1 How the other 49 cities are split (approved by the coordinator, 2026-12-27)

The order each writer gets is [expedition-order.md](expedition-order.md).

Seven writers by culture, never more than four at the same time. One editor (the author of Athens) holds what all share. One translator for each language.

| Writer | Cities, in this order | Number | Shared packs | Begins |
|---|---|---:|---|---|
| 1 Levant and Arabia | Istanbul, Beirut, Alexandria, Tripoli, Algiers, Suez, Aden, Muscat, Basra | 9 | A, E | first |
| 2 Western Mediterranean | Venice, Genoa, Barcelona, Seville, Lisbon, Las Palmas, Madeira | 7 | B | first |
| 3 The north | Bordeaux, Amsterdam, London, Hamburg, Oslo, Stockholm, Reykjavik | 7 | C, D | first |
| 4 Africa | Dakar, Accra, Cape Town, Mogadishu, Luanda, Mozambique | 6 | F | first |
| 5 India and the islands | Bombay, Sri Lanka, Malacca, Semarang, Tourane | 5 | G | when one of the first four is done |
| 6 East Asia | Quanzhou, Nagasaki, Seoul, Ulleung, Jejudo, Edo, Zhigu, Beijing | 8 | H | the next |
| 7 The New World | Tortue, Cruz, Salinas, Magellan Supply Station, San Diego, San Francisco, Seward | 7 | I | the last |

Together 49 cities: 588 encounters, 98 last stops, 36 shared, 686 maps and those of the shared ones.

**Each writer's way.** The first city is a trial: facts, fourteen titles with one sentence each, a look by the editor, texts, maps, pictures, a look by the coordinator.
Only then the second. After that two cities may be under way at once, one in texts and one in maps. The titles of all cities of a writer come early, in
one list, because repetition between cities is cheapest to find there.

**Who reads what.** The editor reads every title and every text and plays one road of 5 in each city. The coordinator sees titles and pictures of each first
city and samples of the others. The owner is offered the first cities as pictures and one page of text; he need not read them. His silence is no approval:
nothing goes public before his word.

**So that nobody writes into the same file.** A writer works in his own worktree and touches only: `data/game/overland/<city>.json`, `shared-<letter>.json`,
`data/trails/<region>/`, the maps made from them, the page of facts, and the city's own files for articles, recipes and ledger rows. Used-up jokes come as a list, and the
editor enters them. A translator owns the files of his language. The editor joins one finished city at a time.

**Before the first writer starts,** by the editor (all four stand since 2026-12-27):

1. A check without a test program: `OpenVCO.Trails check <city>` runs OverlandCheckup and the map checks. Then writers need no test slot, and no editor.
2. Articles and ledger rows of a city as files of their own, so that joining is copying.
3. `shared-a.json`, and the hundred numbers of each city written into the handbook.
4. The used-up list ordered by turn of story, not by city: with 49 cities nobody finds a joke by its city.

**Test and picture slots.** A map is made and drawn without the game in about 15 seconds. The real game is needed once a city for the pictures, by the editor, several
cities in one player start. Full tests run after each joining, by the editor alone.

**Time [estimate].** The Honey Road and Athens took about two and a half hours by the commits, with parts of the system in it. I reckon one and a half hours a city with
titles, maps and second draft: about 75 hours of agents' work, 18 to 20 hours with four side by side, if nobody waits for a look. Translation and joining are not in it.

**What can go wrong.** Sameness: hence the trial city, the titles in one list and the ordered list of used-up turns. Facts got wrong for countries one knows less: a page of facts with sources
before any title, and nothing marked general may carry a story. New pieces: no stand-ins: a city waits for its real pieces; the models come region by region after the concept art.

## 18. Tests

- **Draw:** 10,000 runs per city and length: every rule of 3.3 holds, no run gets stuck without a second way.
- **Checks:** shown number = rolled number; 100,000 rolls lie within 1 %; loading again never rolls again.
- **Money and experience:** no run pays more per hour than 90 % of `LandRate` of its level, also when only the first stop is played again and again.
- **Strength:** simulated fights at all 50 levels, party of 1 to 5; alone at the city's level with shop gear at least 80 % won on 5 stops, 65 % on 15 **[ours]**.
- **The Honey Road:** level 13, weapon from the quest before, no potions: at least 98 % won **[ours]**.
- **Save:** end the server after every single step of a run; nothing double, nothing lost. Saves of 0.1.0, 0.2.0 and 0.3.0 load.
- **Maps:** the ten checks of 9.6 for every map, in the normal test run.
- **Texts:** every answer leads somewhere, every ending can be reached, every encounter has a way without a check, six languages complete.
- **Orders:** wrong place, wrong stop, twice in a row, in a fight, while dead: each refused with a sentence.
- **Pieces:** each has a look, an icon, a source in the Codex, and is no stronger than the shop's best of its level.
- **Prices:** the 30-day market simulation with and without expeditions.
- **By hand:** the owner plays the Honey Road and one run of 5.

## 19. Decided

The owner's answers stand at the top. He raised nothing against the names, so Overland Expedition, Waymaster and Packmaster are used.

Decided here unless the owner objects: named weapons, hats and outfits cannot be traded, recipes and goods can; a normal run costs supplies of 10 % of its silver.
