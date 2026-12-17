# BBO-Wiki cross-reference: quests

Date: 2026-12-17. Evidence: the BBO-Wiki research notebook (local, read-only; not in git): `data/csv/quests.csv` (6,201
rows: BBO and VCO070 editions of `Tasks.ini` and `NewTask.idres`), `quest_xp.csv`, `quest_items.csv`, `quest_places.csv` /
`quest_targets.csv` (go-to links resolved to map marks and map2 world pins), `links.csv`, `BBO-quest-scan.csv` and
`BBO-quest-item-previews.csv`. Compared with the generated quest book (`data/game/generated/quests.json`, 1,279 quests, plus
7 hand-made) and the 0.70 client files themselves.

Rules applied: 0.70 client > 2007-2009 sources > BBO. BBO rewards are not imported (see 3). No quest content invented.

## 1. 0.70 rewards the journal parser misread (fixed)

`Generator.Journal070.ApplyRewards` matched "Skill Exp N" and "N Skill Exp" in one regex, so the leftmost number won: in
"Profession Exp 50000 Money 2000 Eloquence Exp 20000" the Eloquence reward became 2,000 (the money). The money regex had the
same flaw ("Professon Exp 400000 Silver Coin 100000" paid 400,000 silver and no EXP; the 0.70 text's own typo "Professon"
was not read). Now the "Skill Exp N" / "Money N" forms are tried first, and "Professon" counts. Every change below matches
the 0.70 client's `NewTask.idres` "-B" line (checked against the raw file and BBO-Wiki's VCO070 rows):

| Quest | Field | Was | Now (0.70 text) |
|---|---|---:|---:|
| 750 Businessman's First Try | Eloquence EXP | 2,000 | 20,000 |
| 752 The First Order | Eloquence EXP | 2,000 | 50,000 |
| 753 Hunger Threat | Eloquence EXP | 5,000 | 100,000 |
| 828 Popular Goods | Eloquence EXP | 500,000 | 100,000 |
| 829 Carnival's Preparation I | Eloquence EXP | 600,000 | 100,000 |
| 830 Carnival's Preparation II | Eloquence EXP | 500,000 | 100,000 |
| 824 Ares Warrior Alliance Prizes: The Intrepidress | silver / Profession EXP | 400,000 / 0 | 100,000 / 400,000 |
| 808 | silver | 250,000 | 30,000 |
| 812 | silver | 300,000 | 40,000 |
| 819 | silver | 700,000 | 1,000,000 |
| 825, 836, 837, 838, 839 | silver | 500,000 | 100,000 |
| 826 | silver | 600,000 | 500,000 |
| 840 | silver | 600,000 | 150,000 |
| 849 Special Event: Pirates' Nightmare | silver | 0 | 80,000 |
| 850 Super Bounty Hunting | silver | 0 | 2,000,000 |
| 851 Captain's Test | silver | 0 | 1,000,000 |
| 869 Explore Santa Maria Island | silver | 0 | 100,000 |

21 quests; net effect mostly lower rewards (the slow-journey direction). Source: 0.70 client `NewTask.idres` [high].

## 2. Quest givers standing at a guess instead of their 0.70 world pin (fixed)

BBO-Wiki's VCO070 `quest_places` rows put twelve quest givers and turn-in NPCs 11-147 m from where we had them (Tross in
Stockholm Suburb 147 m, Hussein in Alexander City 73 m, Alk in Athens City 58 m, Kuhne in Amsterdam 51 m, Lima in Lisbon
45 m, Ellery 43 m, Maihiwa in London 38 m, Sandy on Mallorca Beach 34 m, Cyrus in Bordeaux 32 m, the Crete Dock Docker 32 m,
Gisippus in Venice 13 m, Arrigo in Tripoli 11 m). All of them were generated "near the scene spawn [low]". The 0.70 client
names them in `ini/window/map2/<scene>.ini` (world X/Z).

New pass `Generator.QuestGivers070.cs` (`PlaceQuestNpcsAtWorldPins070`, before `KeepNpcsOnOpenGround`): every generated
NPC whose position was a spawn guess and whose name the scene's map2 chart has (exactly one NPC of that name in the scene)
stands at that pin, with the ground height of the walk patch. **112 NPCs** moved (generation of 2026-12-17): the twelve above,
15 Colonial Ministers, 17 Traveling Explorers, the 12 Dakar / Madeira / Las Palmas instructors, the instance guides (Samaris, Paul,
Larry, Juice), the five virtue Guardians, the Warlocks, the prologue deck crew and story NPCs of Bordeaux, Venice, Lisbon,
Istanbul, Alexander and others. Source per NPC: "moved from a spawn guess (x, z) to the 0.70 world pin map2/<scene>.ini
'<name>' [high]". Hand-made NPCs and positions from map marks or research are untouched. About 220 NPC positions remain
estimates (no pin of that name).

## 3. BBO rewards: inflated, not imported

* BBO-Wiki's BBO `NewTask.idres` is a later build than the BBO 1.9 client behind `research-070/bbo/bbo_quest_rewards.csv`:
  for the same 925 quest ids, 165 silver rewards differ, mostly much higher (Sailor Uniform 50,000 -> 4,000,000, To make
  Kukri 50,000 -> 4,000,000, Purchase Thymus 50,000 -> 1,500,000, Trade Caravan 20,000 -> 250,000). Quest EXP in BBO is
  about 6x 0.70 (AGENTS.md). Decision: no BBO-Wiki reward is applied. The existing calibrated BBO 1.9 pass
  (`Generator.Bbo070`) is unchanged.
* That pass changed three quests. 624 Defeat Clan Leader and 625 Defeat Maya King went down (45,000,000 ->
  6,000,000 / 10,000,000 Profession EXP); they are single quests and stay. **5440600 Comprehensive war of Europe (3/5)** went
  up from 1,500 to 2,500,000 Voyage EXP while its four sibling steps kept our guesses. User decision (2026-12-17): drop that
  lone value and set the whole chain from the sourced story rewards (`Generator.StoryRewards070.cs`, runs after the BBO and
  refit passes). It is the only story chain with a lone BBO step (the other two BBO quests are not in chains).

  | Step | Before (Voyage EXP) | After: Voyage + Sea Battle EXP [estimate] | Silver / reputation (unchanged) |
  |---|---:|---:|---|
  | 544 (1/5) | 1,500 [low] | 50,000 + 50,000, level gate 23 | 400 / 0 [low] |
  | 5440550 (2/5) | 1,500 [low] | 50,000 + 50,000 | 400 / 0 [low] |
  | 5440600 (3/5) | 2,500,000 [BBO 1.9] | 50,000 + 50,000 | 400 / 0 [low] |
  | 5440800 (4/5) | 1,500 [low] | 50,000 + 50,000 | 400 / 0 [low] |
  | 5440900 (5/5) | 0 | 150,000 + 150,000 | 500,000 / 200 (17173 mission DB) |

  Calibration: the median of the largest EXP reward of the 17 sourced middle steps (50,000) and of the 21 sourced closing
  steps (150,000) of the multi-step task.ini storylines (17173 / IGG period tables), rounded to 5,000. Voyage and Sea Battle
  EXP are paired as the BBO texts pair them for this chain (BBO: 2,500,000 + 2,500,000 on step 3, 1,000,000 + 1,000,000 on
  step 5). Level gate: the lowest level whose 25 kills' EXP (the quest board's reward model) reaches 50,000. The chain total
  falls from 2,504,500 to 700,000 EXP, which fits the slow-journey direction. The 17173 row for step 5 lists no EXP, so
  that EXP is also an estimate.
* 367 of our quest ids carry a different task in BBO's `Tasks.ini` (529-536 are Christmas cooking tasks in BBO, storyline
  steps in 0.70). Our names come from the 0.70 files, so nothing changed. This is a warning for any id-based BBO import.

## 4. 0.70 client quests the server does not build (listed, not added)

The 0.70 `NewTask.idres` (VCO070 edition) has **160 entries with no 0.70 `Tasks.ini` journal entry and no `task.ini` title**:

* group 100 | Quest Storyline: 128
* group 66 | 2009 Valentine's Day Quest: 10
* group 70 | The Ancient Monster: 7
* group 65 | Guide Quest: 4
* group 80 | Christmas Day Quest: 4
* group 81 | (no title): 2
* group 951 | Working is the most honorable thing a man can do.: 2
* group 79 | (no title): 1
* group 82 | (no title): 1
* group 83 | (no title): 1

Group 100 "Quest Storyline" (1001-1205) is a full novice-to-Far-East storyline: Athens (Grant, Pascal, Verne, Wendora),
Hamburg/Amsterdam (Andy, Kidnapped Girl), Faial, Congo, East Africa, Malta, India and the religions line, Melaka/Linfeng. It is
localized for VCO ("Welcome to Voyage Century"), but the 0.70 journal (Tasks.ini) cannot list it and no 2007-2009 source we
hold mentions it. It looks like content shipped dormant in the 0.70 files ahead of a later patch, so it is **not added**.
The 2009 Valentine's Day (901-910), The Ancient Monster (1501-1507) and Christmas Day (1508-1511) sets are similar: guide
text only. They could be built from `NewTask.idres` alone if wanted (the Quest Guide window shows NewTask entries without a
journal entry).

**Bug fixed with this:** the server's Athens novice steps 1001-1006 and the prologue 1101-1109 use the same ids as group 100.
On 0.70 the Quest Guide therefore showed "The Birth of New Hero" or "Stranger" for them. `ClientSession.GuideGroupOf` now
gives a guide group only to quests built from the 0.70 journal or NewTask.idres (test: Audit070FixesTests).

## 5. BBO-only quests (listed, not added)

1,983 BBO entries match no 0.70 title or id, in 139 categories, for example: Quest Storyline (BBO rewrite, 185), Adventurer
Guild tasks (147), Guild's Quest Box (141), Atlantis (77), North Islands (75), Voyager's Times (73), Warrior Alliance tasks
(71), Main quest - Empire of the Clouds (46), The Knight's Vigil (40), Lee Clan's Ordeal (38), Yizhou storyline (37), World
Cup Royal Feast, Fight for the Suez, Royal Pirates, Bahamas Golden Route, Palenque, solo arena seasons, and dated events
2010-2024 (anniversaries, Christmas 2020-2023, 2012 Olympics). These are later areas and systems (Atlantis, North Islands,
Yizhou, Palenque and the anniversaries do not exist in 0.70), so none are added.

## 6. Not used here

* `quest_previews.csv` / `BBO-quest-item-previews.csv` / `BBO-quest-scan.csv`: BBO tooltips of reward items (e.g. Pig Iron
  Sword 41 attack). This is item data and belongs to the items work. The quest reward keys already match the 0.70 keys.
* `npc_positions.csv` (live BBO survey, Athens and a few ports): BBO live positions; the 0.70 map2 pins above win.
* 673 of our quests (city tasks 6/7/8/9xxyy, server ids, story steps 503-528...) have no VCO070 row in BBO-Wiki: the
  notebook only parsed Tasks.ini and NewTask.idres. Nothing to compare.

## Handbook

The Captain's Handbook quest section now shows these values with a source marker each (0.70 / BBO / Guide / Est.); see the
client checkout's Wiki/README.md.
