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

## 7. Labourers' Guild tasks rebuilt (fixed)

The 102 Labour quests the generator made from task.ini titles alone (`LabourTask`: "The workshops need X. Make or gather them
and bring them to me.") asked for an article guessed from the title. Of the 102: 95 used that generic text, 82
asked for another article than the 0.70 journal step, 1 paid the EXP of another skill than the one that makes the
article, 10 paid other silver than the sources, and 9 paid nothing. They are replaced by
`tools/OpenVCO.ContentGen/Generator.Labour070.cs` from `data/game/research-070/labour_quests_070.csv`: one row per journal step,
177 quests (the 102 plus the 18 tasks that had none, the novice cities' second and third steps and the multi-step tasks).

* **Articles and counts:** the 0.70 journal text (task.ini `8xxyyss`) [client]. Where the IGG or sfvc tables count differently,
  the client wins and the note says so (Genoa "Tragedy Befallen" Pig Iron, not pure iron; London "Raw Material Demanded" Brass,
  not Bronze; Oslo 10 guns, not 8). The players see the client's own journal text (`OfferKey task:<step>`).
* **Rewards:** silver, EXP, reputation, amity and reward articles from the IGG Labourer table (vc.igg.com 2009-02-16), the sfvc
  "Master of Alliance - Guide" (2008) and the Japanese wiki (2009). Where they disagree, the lower value is used. Only
  Luanda's "Guard the Port" has no source for its count and reward: band median [estimate] (`Est.`).
* **Skill:** the EXP goes to the skill that makes the article, whatever the table calls it: Felling for timber (IGG calls the novice
  timber EXP "mining"), Mining for ore and smelted metal, Foundry for weapons and guns, Shipbuilding for figureheads,
  Alchemy for potions, Planting for crops, Sewing for cloth and clothes. The skill gate is the larger of the source's gate and the
  level that makes the article. The trade tasks (Las Palmas salt and sugar, Aden rice, Quanzhou tea) keep their sourced EXP.
* **Chains:** each step needs the step before it; the novice cities have 7 tasks of 3 steps; Mogadishu 4 steps (incl. the
  4-jackal hunt); Oslo "Noble Requests" needs Stockholm's "Impossible Mission" and Semarang's "Beautiful Plants" (its Exquisite
  Gift); Beijing "Return" needs the guild titles' tasks. task.ini files Turon's first task under 85101 (Semarang's key); it is 85201.
* **Obtainable:** every article can be had. The Fire figureheads, Light Broadaxe, Shock Fire Guns, High-Level Battle/Warrior
  uniforms, the Warrior Lord Armor and the Secondary Antidote now have their makingitem.ini recipes (their namelist names
  did not match a known base article). The Low-level Recovery Potion recipe reads "Mysterious Fruit" as Mystic Fruit. Three
  seeds no source places grow wild where the plant is native [estimate]: Affine Cudweed (Alexandria), Graceful Jessamine
  (Beijing), Crinum Lily (Semarang). Beijing's "Mystic Drawing" and "Return" ask for the Water Titan and Water
  Neptune figurehead drawings, which sea bosses drop; they can be done and are offered since 2026-12-26 (owner's yes) with
  the silver of the 2008 guide (sfvc "Master of Alliance - Guide", 2008-04-22): 5,000,000 and 25,000,000, once per character.
  "Mystic Drawing" takes any one of Foundry, Sewing and Ship-building at 89, as that guide says (`any_skill` in
  labour_quests_070.csv, `QuestDefinition.MinAnySkill`). Our own: the 10 % drop chance, the four quests before "Return", the hint.
* **Drawings on the wrong quests (corrected 2026-12-26, owner's yes):** the archived IGG page numbers its quests 1, 2, 3 ...,
  and drawing_sources_070.csv held those numbers as quest ids. 21 drawings and recipes sat on 19 quests that never gave them
  (20, 40, 52, 55, 66, 71 twice, 72, 83, 112, 116, 135, 146, 152, 162 twice, 165, 180, 182, 183, 185). The rows carry the 0.70
  ids now, and a row of that page counts for an id below 10000 only when the quest has the row's name. Nothing took their
  place. 75103 gives the First Mate Hat Drawing, 75303 the Captain Hat Drawing, 75401 only the Deputy Captain Hat Drawing;
  75703 (hidden) has the High-level Recovery Potion Recipe. Every one of them can still be had (`QuestDrawingRewardTests`).
* **Bots:** the population still takes Labour tasks (ActivitySimulator: Bring with MinSkills, the article held or bought).
* **Tests:** `QuestCompletabilityTests.Labour_quests_pay_the_producing_skill_within_their_band` checks the skill against the
  article's producer, the gate, and that silver stays within 1/20 to 12 times the median of its gate band (medians: 1-20 10,000;
  21-40 80,000; 41-60 300,000; 61-80 2,000,000; 81+ 5,000,000).

The large sourced rewards are kept as the sources give them: Stockholm 8,000,000, Turon "High-level Poison" 20,000,000
(reputation -200), Edo 8,000,000, Beijing 15,000,000 and 25,000,000.

| id | city | title | asks for | skill EXP | silver | rep | before (title: asks; skill EXP; silver) |
|---|---|---|---|---|---|---|---|
| 80101 | Oslo | Enrich City Warehouse | 10 Rapid-fire Breech-loading Gun | Foundry 10,000 | 150,000 | 150 | Enrich City Warehouse: 20 Bronze; Foundry 10000; 150,000 |
| 80102 | Oslo | Ship Equipment | 5 Fire Beluga Figurehead | Shipbuilding 5,000 | 180,000 | 0 | Ship Equipment: 1 Iron Ram; Shipbuilding 5000; 180,000 |
| 80103 | Oslo | Noble Requests | 1 Exquisite Gift + 5 Light Paladin Sword + 5 Light Vague-Moon Scimitars + 5 Accurate Detonator Gun | - | 500,000 | 400 | (missing) |
| 80301 | Hamburg | Hat Making | 5 Female Boatswain Hat | - | 50,000 | 150 | Hat Making: 1 Male Military Officer Hat; Sewing 0; 50,000 |
| 80302 | Hamburg | Planting Coffee | 60 Coffee | - | 100,000 | 150 | (missing) |
| 80401 | Reykjavik | Axe Manufacture | 15 Secondary Recovery Potion | - | 400,000 | 0 | Axe Manufacture: 1 Broad Western Sword; Foundry 0; 400,000 |
| 80402 | Reykjavik | Tavern's Requests | 80 Level 5 log | - | 600,000 | 100 | Tavern's Requests: 20 Level 3 Timber; Felling 0; 600,000 |
| 80701 | London | Raw Material Demanded | 20 Brass | Mining 7,000 | 100,000 | 0 | Raw Material Demanded: 20 Bronze; Mining 7000; 100,000 |
| 80702 | London | Exchange | 8 Level 5 Cloth + 7 Level 4 Timber | - | 0 | 0 | Exchange: 20 Level 3 Timber; Felling 0; 0 |
| 80703 | London | Bestow from Queen | talk | - | 20,000 | 300 | (missing) |
| 80801 | Amsterdam | Using Recovery Potion | 20 Secondary Recovery Potion | Alchemy 7,000 | 180,000 | 0 | Using Recovery Potion: 5 Low-level Incitantia; Alchemy 7000; 180,000 |
| 80802 | Amsterdam | Sailing Preparation | 3 Fire Beluga Figurehead | - | 150,000 | 100 | Sailing Preparation: 1 Iron Ram; Shipbuilding 0; 150,000 |
| 81001 | Bordeaux | Raw Material Demanded | 30 Level 4 Timber | Felling 5,000 | 120,000 | 100 | Raw Material Demanded: 20 Bronze; Felling 5000; 120,000 |
| 81002 | Bordeaux | Make Poisons | 20 Secondary Poison | Alchemy 5,000 | 150,000 | 0 | Make Poisons: 5 Low-level Incitantia; Alchemy 5000; 150,000 |
| 81003 | Bordeaux | Reinforcement | 1 Light Double-edged Sword | - | 50,000 | 100 | (missing) |
| 81101 | Lisbon | Raw Material Demanded | 30 Bronze | Mining 8,000 | 150,000 | 100 | Raw Material Demanded: 20 Pure Iron; Mining 8000; 150,000 |
| 81102 | Lisbon | Notoginseng | 40 Notoginseng | - | 60,000 | 0 | Notoginseng: 10 Notoginseng; Planting 0; 0 |
| 81103 | Lisbon | Request from Merchant Guild | 4 Merchant Prince Dress | - | 100,000 | 100 | (missing) |
| 81201 | Seville | Weapon Manufacture | 5 Accurate Long-barrel Gun | Foundry 4,000 | 80,000 | 100 | Weapon Manufacture: 5 Accurate Long-barrel Gun; Foundry 4000; 80,000 |
| 81202 | Seville | Thymes | 40 Thymus vulgaris | - | 30,000 | 0 | (missing) |
| 81203 | Seville | Sailing Preparation | 2 Fire Lion Figurehead | Shipbuilding 5,000 | 100,000 | 0 | Sailing Preparation: 1 Wood Ram; Shipbuilding 5000; 100,000 |
| 81204 | Seville | High-level Incitantia | 200 High-Level Incitantia | - | 5,000,000 | 0 | High-level Incitantia: 10 High-Level Incitantia; Alchemy 0; 5,000,000 |
| 81601 | Barcelona | Warrior's Tragedy | 20 Secondary Healing Potion | Alchemy 5,000 | 400,000 | 200 | Warrior's Tragedy: 20 Secondary Healing Potion; Alchemy 5000; 400,000 |
| 81602 | Barcelona | Request from Ares Warrior Alliance | 2 Male Cannon Operator Uniform | Sewing 20,000 | 80,000 | 250 | Request from Ares Warrior Alliance: 20 Level 2 Timber; Sewing 20000; 80,000 |
| 81603 | Barcelona | Camp Production | 20 Level 4 Timber + 20 Bronze | - | 160,000 | 150 | (missing) |
| 81801 | Genoa | Poor Blacksmith | 5 Light Western Sword | Foundry 400 | 40,000 | 210 | Poor Blacksmith: 5 Light Western Sword; Foundry 400; 40,000 |
| 81802 | Genoa | Tragedy Befallen | 10 Level 3 Timber + 15 Pig Iron | - | 50,000 | 250 | Tragedy Befallen: 20 Level 2 Timber; Felling 0; 50,000 |
| 81803 | Genoa | Reward for Love | 60 Isatis Root | - | 30,000 | 350 | (missing) |
| 82201 | Venice | Light Western Sword | 1 Light Western Sword | - | 5,000 | 150 | Light Western Sword: 1 Light Western Sword; Foundry 0; 5,000 |
| 82202 | Venice | Level 3 Lumber | 10 Level 3 Timber | Felling 8,000 | 8,000 | 240 | Level 3 Lumber: 20 Level 2 Timber; Felling 8000; 8,000 |
| 82203 | Venice | Thymes | 100 Thymus vulgaris + 30 Thymus vulgaris Seed | Planting 9,000 | 8,000 | 180 | (missing) |
| 82204 | Venice | Purchase Warrior Uniform | 5 High-Level Male Warrior Uniform | - | 8,000 | 0 | Purchase Warrior Uniform: 1 Male Warrior Hat; Sewing 0; 0 |
| 82401 | Athens | Task of Mining | 60 Impure Mineral | - | 6,000 | 0 | Task of Mining: 20 Pig Iron; Mining 800; 6,000 |
| 8240102 | Athens | Smelting Function | 20 Pig Iron | Mining 5,000 | 20,000 | 0 | (new step) |
| 8240103 | Athens | Ship Rebuild | 20 Pure Iron | - | 35,000 | 80 | (new step) |
| 82402 | Athens | Task of Lumber-felling | 60 Level 1 log | - | 6,000 | 0 | Task of Lumber-felling: 20 Level 1 Timber; Felling 800; 6,000 |
| 8240202 | Athens | Timber Processing | 20 Level 1 Timber | Felling 5,000 | 20,000 | 0 | (new step) |
| 8240203 | Athens | Timber Purchasing | 15 Level 2 Timber | - | 35,000 | 80 | (new step) |
| 82403 | Athens | Task of Planting | 40 Linen | - | 10,000 | 0 | (missing) |
| 8240302 | Athens | Needing Seeds | 50 Catnip | Planting 8,000 | 15,000 | 0 | (new step) |
| 8240303 | Athens | Crops, Level 2 | 30 Jute | - | 15,000 | 80 | (new step) |
| 82404 | Athens | Task of Ship-building | 2 Fire Swordfish Figurehead | - | 4,000 | 0 | Task of Ship-building: 1 Ram; Shipbuilding 800; 4,000 |
| 8240402 | Athens | Ship Figureheads in Large Amount | 5 Fire Swordfish Figurehead | Shipbuilding 8,000 | 30,000 | 0 | (new step) |
| 8240403 | Athens | New Ship Figureheads | 1 Fire Dolphin Figurehead | Shipbuilding 8,000 | 10,000 | 80 | (new step) |
| 82405 | Athens | Task of Forging | 1 Broad Cutlass + 1 Light Cutlass + 1 High-level Cutlass | - | 10,000 | 0 | Task of Forging: 1 Broad Cutlass; Foundry 800; 10,000 |
| 8240502 | Athens | Weapons in Large Amount | 5 High-level Cutlass | - | 20,000 | 0 | (new step) |
| 8240503 | Athens | New Weapons | 1 Light Knight Cutlass | Foundry 6,000 | 10,000 | 80 | (new step) |
| 82406 | Athens | Task of Sewing | 30 Level 1 Cloth | - | 3,000 | 0 | Task of Sewing: 1 Male Battling Hat; Sewing 800; 3,000 |
| 8240602 | Athens | Sewing Clothes | 5 Male Peddler Dress + 5 Female Peddler Dress | Sewing 8,000 | 20,000 | 0 | (new step) |
| 8240603 | Athens | Weaving Cloth | 10 Level 2 Cloth | - | 20,000 | 80 | (new step) |
| 82407 | Athens | Task of Alchemy | 1 Low-level Healing Potion | - | 3,000 | 0 | Task of Alchemy: 5 Low-level Healing Potion; Alchemy 800; 3,000 |
| 8240702 | Athens | Salvage Ares Warrior Alliance | 15 Low-level Healing Potion | - | 7,000 | 0 | (new step) |
| 8240703 | Athens | New Prescription | 3 Low-Level Recovery Potion | Alchemy 6,000 | 10,000 | 80 | (new step) |
| 82601 | Istanbul | Task of Mining | 60 Impure Mineral | - | 6,000 | 0 | Task of Mining: 20 Pig Iron; Mining 800; 6,000 |
| 8260102 | Istanbul | Smelting Function | 20 Pig Iron | Mining 5,000 | 20,000 | 0 | (new step) |
| 8260103 | Istanbul | Ship Rebuild | 20 Pure Iron | - | 35,000 | 80 | (new step) |
| 82602 | Istanbul | Task of Lumber-felling | 60 Level 1 log | - | 6,000 | 0 | Task of Lumber-felling: 20 Level 1 Timber; Felling 800; 6,000 |
| 8260202 | Istanbul | Timber Processing | 20 Level 1 Timber | Felling 5,000 | 20,000 | 0 | (new step) |
| 8260203 | Istanbul | Timber Purchasing | 15 Level 2 Timber | - | 35,000 | 80 | (new step) |
| 82603 | Istanbul | Task of Planting | 40 Mystic Fruit | - | 10,000 | 0 | (missing) |
| 8260302 | Istanbul | Needing Seeds | 50 Rosemary | Planting 8,000 | 15,000 | 0 | (new step) |
| 8260303 | Istanbul | Crops, Level 2 | 40 Thymus vulgaris | - | 15,000 | 80 | (new step) |
| 82604 | Istanbul | Task of Ship-building | 2 Fire Swordfish Figurehead | - | 4,000 | 0 | Task of Ship-building: 1 Ram; Shipbuilding 800; 4,000 |
| 8260402 | Istanbul | Ship Figureheads in Large Amount | 5 Fire Swordfish Figurehead | Shipbuilding 8,000 | 30,000 | 0 | (new step) |
| 8260403 | Istanbul | New Ship Figureheads | 1 Fire Dolphin Figurehead | Shipbuilding 8,000 | 10,000 | 80 | (new step) |
| 82605 | Istanbul | Task of Forging | 1 Broad Cutlass + 1 Light Cutlass + 1 High-level Cutlass | - | 10,000 | 0 | Task of Forging: 1 Broad Cutlass; Foundry 800; 10,000 |
| 8260502 | Istanbul | Weapons in Large Amount | 5 High-level Cutlass | - | 20,000 | 0 | (new step) |
| 8260503 | Istanbul | New Weapons | 1 Light Hatchet | Foundry 6,000 | 10,000 | 80 | (new step) |
| 82606 | Istanbul | Task of Sewing | 30 Level 1 Cloth | - | 3,000 | 0 | Task of Sewing: 1 Male Battling Hat; Sewing 800; 3,000 |
| 8260602 | Istanbul | Sewing Clothes | 5 European Male Sailor Uniform + 5 European Female Sailor Uniform | Sewing 8,000 | 20,000 | 0 | (new step) |
| 8260603 | Istanbul | Weaving Cloth | 10 Level 2 Cloth | - | 20,000 | 80 | (new step) |
| 82607 | Istanbul | Task of Alchemy | 1 Low-level Healing Potion | - | 3,000 | 0 | Task of Alchemy: 5 Low-level Healing Potion; Alchemy 800; 3,000 |
| 8260702 | Istanbul | Salvage Ares Warrior Alliance | 15 Low-level Healing Potion | - | 7,000 | 0 | (new step) |
| 8260703 | Istanbul | New Prescription | 3 Low-Level Recovery Potion | Alchemy 6,000 | 10,000 | 80 | (new step) |
| 83001 | Beirut | Task of Mining | 60 Impure Mineral | - | 6,000 | 0 | Task of Mining: 20 Pig Iron; Mining 800; 6,000 |
| 8300102 | Beirut | Smelting Function | 20 Pig Iron | Mining 5,000 | 20,000 | 0 | (new step) |
| 8300103 | Beirut | Ship Rebuild | 20 Pure Iron | - | 35,000 | 80 | (new step) |
| 83002 | Beirut | Task of Lumber-felling | 60 Level 1 log | - | 6,000 | 0 | Task of Lumber-felling: 20 Level 1 Timber; Felling 800; 6,000 |
| 8300202 | Beirut | Timber Processing | 20 Level 1 Timber | Felling 5,000 | 20,000 | 0 | (new step) |
| 8300203 | Beirut | Timber Purchasing | 15 Level 2 Timber | - | 35,000 | 80 | (new step) |
| 83003 | Beirut | Task of Planting | 40 Affine Cudweed | - | 10,000 | 0 | (missing) |
| 8300302 | Beirut | Needing Seeds | 50 Catnip | Planting 8,000 | 15,000 | 0 | (new step) |
| 8300303 | Beirut | Crops, Level 2 | 30 Jute | - | 15,000 | 80 | (new step) |
| 83004 | Beirut | Task of Ship-building | 2 Fire Swordfish Figurehead | - | 4,000 | 0 | Task of Ship-building: 1 Ram; Shipbuilding 800; 4,000 |
| 8300402 | Beirut | Ship Figureheads in Large Amount | 5 Fire Swordfish Figurehead | Shipbuilding 8,000 | 30,000 | 0 | (new step) |
| 8300403 | Beirut | New Ship Figureheads | 1 Fire Dolphin Figurehead | Shipbuilding 8,000 | 10,000 | 80 | (new step) |
| 83005 | Beirut | Task of Forging | 1 Broad Cutlass + 1 Light Cutlass + 1 High-level Cutlass | - | 10,000 | 0 | Task of Forging: 1 Broad Cutlass; Foundry 800; 10,000 |
| 8300502 | Beirut | Weapons in Large Amount | 5 High-level Cutlass | - | 20,000 | 0 | (new step) |
| 8300503 | Beirut | New Weapons | 1 Light Kukri | Foundry 6,000 | 10,000 | 80 | (new step) |
| 83006 | Beirut | Task of Sewing | 30 Level 1 Cloth | - | 3,000 | 0 | Task of Sewing: 1 Male Battling Hat; Sewing 800; 3,000 |
| 8300602 | Beirut | Sewing Clothes | 5 High-Level Male Battle Uniform + 5 High-Level Female Battle Uniform | Sewing 8,000 | 20,000 | 0 | (new step) |
| 8300603 | Beirut | Weaving Cloth | 10 Level 2 Cloth | - | 20,000 | 80 | (new step) |
| 83007 | Beirut | Task of Alchemy | 1 Low-level Healing Potion | - | 3,000 | 0 | Task of Alchemy: 5 Low-level Healing Potion; Alchemy 800; 3,000 |
| 8300702 | Beirut | Salvage Ares Warrior Alliance | 15 Low-level Healing Potion | - | 7,000 | 0 | (new step) |
| 8300703 | Beirut | New Prescription | 3 Low-Level Recovery Potion | Alchemy 6,000 | 10,000 | 80 | (new step) |
| 83201 | Alexandria | Task of Mining | 60 Impure Mineral | - | 6,000 | 0 | Task of Mining: 20 Pig Iron; Mining 800; 6,000 |
| 8320102 | Alexandria | Smelting Function | 20 Pig Iron | Mining 5,000 | 20,000 | 0 | (new step) |
| 8320103 | Alexandria | Ship Rebuild | 20 Pure Iron | - | 35,000 | 80 | (new step) |
| 83202 | Alexandria | Task of Lumber-felling | 60 Level 1 log | - | 6,000 | 0 | Task of Lumber-felling: 20 Level 1 Timber; Felling 800; 6,000 |
| 8320202 | Alexandria | Timber Processing | 20 Level 1 Timber | Felling 5,000 | 20,000 | 0 | (new step) |
| 8320203 | Alexandria | Timber Purchasing | 15 Level 2 Timber | - | 35,000 | 80 | (new step) |
| 83203 | Alexandria | Task of Planting | 40 Langdu | - | 10,000 | 0 | (missing) |
| 8320302 | Alexandria | Needing Seeds | 50 Catnip | Planting 8,000 | 15,000 | 0 | (new step) |
| 8320303 | Alexandria | Crops, Level 2 | 30 Jute | - | 15,000 | 80 | (new step) |
| 83204 | Alexandria | Task of Ship-building | 2 Fire Swordfish Figurehead | - | 4,000 | 0 | Task of Ship-building: 1 Ram; Shipbuilding 800; 4,000 |
| 8320402 | Alexandria | Ship Figureheads in Large Amount | 5 Fire Swordfish Figurehead | Shipbuilding 8,000 | 30,000 | 0 | (new step) |
| 8320403 | Alexandria | New Ship Figureheads | 1 Fire Dolphin Figurehead | Shipbuilding 8,000 | 10,000 | 80 | (new step) |
| 83205 | Alexandria | Task of Forging | 1 Broad Cutlass + 1 Light Cutlass + 1 High-level Cutlass | - | 10,000 | 0 | Task of Forging: 1 Broad Cutlass; Foundry 800; 10,000 |
| 8320502 | Alexandria | Weapons in Large Amount | 5 High-level Cutlass | - | 20,000 | 0 | (new step) |
| 8320503 | Alexandria | New Weapons | 1 Accurate Flintlock | Foundry 6,000 | 10,000 | 80 | (new step) |
| 83206 | Alexandria | Task of Sewing | 30 Level 1 Cloth | - | 3,000 | 0 | Task of Sewing: 1 Male Battling Hat; Sewing 800; 3,000 |
| 8320602 | Alexandria | Sewing Clothes | 5 European Male Sailor Uniform + 5 European Female Sailor Uniform | Sewing 8,000 | 20,000 | 0 | (new step) |
| 8320603 | Alexandria | Weaving Cloth | 10 Level 2 Cloth | - | 20,000 | 80 | (new step) |
| 83207 | Alexandria | Task of Alchemy | 1 Low-level Healing Potion | - | 3,000 | 0 | Task of Alchemy: 5 Low-level Healing Potion; Alchemy 800; 3,000 |
| 8320702 | Alexandria | Salvage Ares Warrior Alliance | 15 Low-level Healing Potion | - | 7,000 | 0 | (new step) |
| 8320703 | Alexandria | New Prescription | 3 Low-Level Recovery Potion | Alchemy 6,000 | 10,000 | 80 | (new step) |
| 83301 | Tripoli | Collect Mixed Brass Ores | 10 Bronze | Mining 400 | 40,000 | 210 | Collect Mixed Brass Ores: 20 Pig Iron; Mining 400; 40,000 |
| 83302 | Tripoli | Collect Sea Horse Figureheads | 2 Fire Sea Horse Figurehead | Shipbuilding 2,000 | 25,000 | 240 | Collect Sea Horse Figureheads: 1 Ram; Shipbuilding 2000; 25,000 |
| 83303 | Tripoli | Light Broadax | 1 Light Broadaxe | - | 20,000 | 150 | Light Broadax: 1 Broad Cutlass; Foundry 0; 20,000 |
| 83304 | Tripoli | Purchase Female Vendor Dress | 5 Female Peddler Dress | - | 80,000 | 150 | Purchase Female Vendor Dress: 1 Male Battling Hat; Sewing 0; 80,000 |
| 83401 | Algiers | Low-level Potion | 1 Low-level Healing Potion + 1 Low-level Poison + 1 Low-level Antidote + 1 Low-level Incitantia + 1 Low-Level Recovery Potion | Alchemy 2,000 | 60,000 | 210 | Low-level Potion: 5 Low-level Antidote; Alchemy 2000; 60,000 |
| 83402 | Algiers | Weapon Purchase | 1 Light Sailor Scimitar + 1 Accurate Shock Fire Gun | - | 30,000 | 150 | Weapon Purchase: 1 Broad Knight Cutlass; Foundry 0; 30,000 |
| 83403 | Algiers | Adventurer Alliance's Requests | 5 European Male Sail-controller Uniform | - | 50,000 | 0 | (missing) |
| 83501 | Stockholm | Impossible Mission | 200 Level 6 log + 200 Impure Silver Ore + 200 Secondary Healing Potion + 50 Wood Carving | - | 8,000,000 | 300 | Impossible Mission: 20 Bronze; Mining 0; 8,000,000 |
| 83502 | Stockholm | Secondary Antidote | 20 Secondary Antidote recipe | Alchemy 5,000,000 | 0 | 300 | Secondary Antidote: 10 Secondary Antidote; Alchemy 5000000; 0 |
| 83601 | Madeira | Healing Potion | 50 Thymus vulgaris | Planting 50,000 | 300,000 | 100 | Healing Potion: 5 Low-level Antidote; Planting 50000; 300,000 |
| 83602 | Madeira | Turbulent Situation | 5 Light Long Sword | Foundry 5,000 | 0 | 200 | Turbulent Situation: 5 Light Long Sword; Foundry 5000; 0 |
| 83603 | Madeira | Uneasy People | 5 High-Level Male Exploration Armor | Sewing 100,000 | 800,000 | 200 | (missing) |
| 83701 | Las Palmas | Fire Sea Horse Figurehead | 5 Fire Sea Horse Figurehead | Shipbuilding 5,000 | 200,000 | 0 | Fire Sea Horse Figurehead: 1 Wood Ram; Shipbuilding 5000; 200,000 |
| 83702 | Las Palmas | Desperate Life | 10 Salt + 10 Granulated Sugar | Sewing 300,000 | 0 | 0 | Desperate Life: 20 Level 2 Timber; Sewing 300000; 0 |
| 83801 | Dakar | Friend's Entrust | 2 Fire Lion Figurehead | Shipbuilding 10,000 | 200,000 | 100 | Friend's Entrust: 20 Bronze; Shipbuilding 10000; 200,000 |
| 83802 | Dakar | Suburban Hunting | 30 Bewitching Weed | Planting 150,000 | 0 | 0 | Suburban Hunting: 20 Level 3 Timber; Planting 150000; 0 |
| 83803 | Dakar | Lumber Collecting | 50 Level 5 Timber | Felling 150,000 | 400,000 | 0 | Lumber Collecting: 20 Level 3 Timber; Felling 0; 0 |
| 83901 | Accra | Defend the Port | 10 Accurate Breech-loading Gun | Foundry 20,000 | 800,000 | 200 | Defend the Port: 20 Bronze; Foundry 20000; 800,000 |
| 83902 | Accra | Birthday Gift | 1 Female Magnate Dress | Sewing 20,000 | 180,000 | 0 | Birthday Gift: 20 Level 3 Timber; Sewing 20000; 180,000 |
| 84001 | Luanda | Guard the Port | 10 Rapid-fire Breech-loading Gun | Foundry 100,000 | 400,000 Est. | 200 | Guard the Port: 20 Brass; Foundry 20000; 800,000 |
| 84002 | Luanda | Sea Falcons | 2 Fire Falcon Figurehead | - | 300,000 | 200 | Sea Falcons: 20 Level 4 Timber; Felling 5000; 1,750 |
| 84101 | Cape Town | The Importance of Lumber | 100 Level 5 log | Felling 50,000 | 300,000 | 150 | The Importance of Lumber: 20 Level 2 Timber; Felling 50000; 300,000 |
| 84102 | Cape Town | Ore Exploitation | 100 Impure Silver Ore | Mining 50,000 | 300,000 | 200 | Ore Exploitation: 20 Pure Iron; Mining 50000; 300,000 |
| 84201 | Mozambique | Antidote's Effect | 40 Secondary Antidote recipe | - | 800,000 | 0 | Antidote's Effect: 5 Low-level Incitantia; Alchemy 0; 0 |
| 84202 | Mozambique | Chamomile | 100 Chamomile | Planting 50,000 | 200,000 | 200 | (missing) |
| 84301 | Mogadishu | Level 6 Lumber | 40 Level 6 Timber | Felling 50,000 | 400,000 | 0 | Level 6 Lumber: 20 Level 3 Timber; Felling 50000; 400,000 |
| 84302 | Mogadishu | Level 6 Ore | 40 Green Silver | Mining 50,000 | 400,000 | 0 | Level 6 Ore: 20 Bronze; Mining 50000; 400,000 |
| 84303 | Mogadishu | Body Building | kill 4 Jackal | - | 1,000,000 | 300 | (missing) |
| 84304 | Mogadishu | Guild Leader's Confusion | 200 Purple Gold | - | 1,000,000 | 300 | Guild Leader's Confusion: 1 Iron Ram; Shipbuilding 0; 1,000,000 |
| 84401 | Aden | Guild Entrust | 30 Rice | - | 150,000 | 200 | Guild Entrust: 20 Bronze; Mining 0; 150,000 |
| 84402 | Aden | Falcon Figurehead | 5 Fire Falcon Figurehead | Shipbuilding 100,000 | 500,000 | 200 | Falcon Figurehead: 1 Iron Ram; Shipbuilding 100000; 500,000 |
| 84501 | Suez | Successful Merchants | 5 Male Tycoon Dress + 5 Female Tycoon Dress | Sewing 100,000 | 1,000,000 | 0 | Successful Merchants: 20 Bronze; Sewing 100000; 1,000,000 |
| 84502 | Suez | Suez Port | 10 Light Pliable Spirit Sword | - | 200,000 | 200 | Port: 10 Light Pliable Spirit Sword; Felling 0; 2,000,000 |
| 84601 | Muscat | The Importance of Lumber | 100 Level 6 log | Felling 100,000 | 250,000 | 100 | The Importance of Lumber: 20 Level 3 Timber; Felling 100000; 250,000 |
| 84602 | Muscat | High-level Healing Potion | 40 Ginseng | - | 200,000 | 200 | High-level Healing Potion: 10 High-Level Healing Potion; Alchemy 0; 200,000 |
| 84701 | Basra | The Importance of Ores | 100 Impure Silver Ore | Mining 100,000 | 300,000 | 100 | The Importance of Ores: 20 Bronze; Mining 100000; 300,000 |
| 84702 | Basra | High-level Figurehead | 5 Fire Mermaid Figurehead | Shipbuilding 200,000 | 800,000 | 200 | High-level Figurehead: 1 Iron Ram; Shipbuilding 200000; 800,000 |
| 84801 | Bombay | The Importance of Ore | 100 Impure Silver Ore | Mining 100,000 | 300,000 | 100 | The Importance of Ore: 20 Pure Iron; Mining 100000; 300,000 |
| 84802 | Bombay | Royal Escort | 10 High-Level Male Royal Knight Armor | Sewing 200,000 | 2,000,000 | 300 | Royal Escort: 20 Level 2 Timber; Sewing 200000; 2,000,000 |
| 84901 | Sri Lanka | Fire Mermaid Figurehead | 10 Fire Mermaid Figurehead | Shipbuilding 500,000 | 2,000,000 | 300 | Fire Mermaid Figurehead: 1 Iron Ram; Shipbuilding 500000; 2,000,000 |
| 84902 | Sri Lanka | War Preparation | 15 Accurate Harquebus | - | 3,000,000 | 300 | War Preparation: 15 Accurate Harquebus; Felling 0; 3,000,000 |
| 85001 | Malacca | Mystic Gift | 50 High-Level Healing Potion | - | 5,000,000 | 100 | Mystic Gift: 20 Bronze; Mining 0; 5,000,000 |
| 85002 | Malacca | Clothes | 10 Female Deputy Captain Uniform | - | 2,000,000 | 0 | Clothes: 20 Level 3 Timber; Felling 0; 0 |
| 85101 | Semarang | Boring Life | 100 Silver Ore | Mining 100,000 | 1,200,000 | 200 | Guard Homestead: 20 Bronze; Mining 100000; 1,200,000 |
| 85102 | Semarang | Beautiful Plants | 60 Crinum Lily | - | 500,000 | 200 | Beautiful Plants: 60 Crinum Lily; Felling 0; 500,000 |
| 85201 | Turon | Guard Homestead | 10 Light Pliable Spirit Sword | - | 2,500,000 | 300 | (missing) |
| 85202 | Turon | High-level Poison | 60 High-Level Poison | Alchemy 200,000 | 20,000,000 | -200 | High-level Poison: 10 High-Level Poison; Alchemy 200000; 20,000,000 |
| 85301 | Quanzhou | Entering Quanzhou Port | 50 Tea | - | 500,000 | 100 | Entering Quanzhou Port: 20 Bronze; Mining 0; 500,000 |
| 85302 | Quanzhou | Powerful Country | 15 Light Giant Sword | - | 2,000,000 | 200 | Powerful Country: 20 Level 3 Timber; Felling 0; 2,000,000 |
| 85303 | Quanzhou | Merchant Dresses | 5 Male Trader Dress + 5 Female Trader Dress | Sewing 5,000,000 | 0 | 0 | Merchant Dresses: 1 Male Military Officer Hat; Sewing 0; 0 |
| 85401 | Seoul | Reishi's Mystery | 50 Reishi | - | 500,000 | 0 | Reishi's Mystery: 20 Bronze; Mining 0; 0 |
| 85402 | Seoul | Sewing Skill | 60 Level 8 Cloth | - | 1,000,000 | 150 | Sewing Skill: 1 Male Military Officer Hat; Sewing 0; 1,000,000 |
| 85501 | Nagasaki | Raw Materials | 50 Reishi | - | 500,000 | 0 | Raw Materials: 20 Bronze; Mining 0; 0 |
| 85502 | Nagasaki | Lumber Utilizing | 80 Level 8 Timber | - | 1,500,000 | 145 | Lumber Utilizing: 20 Level 3 Timber; Felling 0; 1,500,000 |
| 85601 | Edo | Usage of Recovery Potion | 50 High-level Recovery Potion | - | 8,000,000 | 300 | Usage of Recovery Potion: 5 Secondary Poison; Alchemy 0; 8,000,000 |
| 85602 | Edo | Utilization of Ores | 80 Gold | - | 2,000,000 | 145 | Utilization of Ores: 20 Brass; Mining 0; 2,000,000 |
| 85701 | Zhigu | Figureheads | 20 Fire Angel Figurehead | - | 2,000,000 | 0 | Figureheads: 1 Alloy Ram; Shipbuilding 0; 2,000,000 |
| 85702 | Zhigu | Capability Test | 10 Light Kryss + 10 Broad Kryss + 10 High-Level Kryss | - | 10,000,000 | 400 | Capability Test: 20 Level 4 Timber; Felling 0; 10,000,000 |
| 85801 | Beijing | Capability Test | 1 High-Level Male Warrior Lord Armor + 1 Female Trader Dress + 1 Male Captain Uniform | - | 15,000,000 | 0 | Capability Test: 20 Brass; Mining 0; 15,000,000 |
| 85802 | Beijing | Mystic Drawing | 1 Water Titan Figurehead Drawing + 1 Kryss Drawing + 1 Naval Captain Hat Drawing | - | 5,000,000 | 0 | Mystic Drawing: 20 Level 4 Timber; Felling 0; 5,000,000 |
| 85803 | Beijing | Return | 1 Water Neptune Figurehead Drawing | - | 25,000,000 | 0 | (missing) |

## 8. Completability (all quests)

`src/VoyageCentury.Core/Data/QuestCompletability.cs` checks every quest against the loaded world:
* **NPCs:** the giver and the turn-in NPC exist. A quest without a giver must be started by a quest's `Next`, the prologue or the
  0.70 quest guide.
* **Requirements:** skill and level gates stay under the cap. Prerequisites exist, are completable and form no cycle. An event
  quest's window is a real event or an `MM-DD..MM-DD` window.
* **Targets:** kill targets are spawned somewhere: land monsters (summoned ones too) or sea ships. The sea ships are the
  region pirates "prefix rank kind Ship", plus named fleets, flagships and bosses (seacombat.json). Visit scenes exist.
* **Articles:** every article asked for can be had: shops, gathering nodes, wild seeds and planting, loot, drops of ships that
  sail, wrecks, dungeon bosses and chests (DropSources), crafting
  from obtainable materials (with an obtainable or lifted drawing), the quest's own drops, or another completable quest's
  reward. This is a fixpoint over quests and articles.
* **Rewards:** reward articles are items.

A quest that fails is not offered: `QuestBook.Hidden` is checked by `ClientSession.QuestAvailable` and the population's
`Eligible`. `data/game/quest-hidden.csv` lists the hidden ones with their reasons, and
`QuestCompletabilityTests.Every_quest_is_completable_or_listed_as_hidden` fails on any new failure or stale line.
The current count is 1,361 quests: 1,250 completable and 111 hidden. Of the hidden ones, 68 have no giver and nothing starts
them (1.10-1.15 patch sets, Instance Daily, May 1st), 23 fail only because a prerequisite fails, and 20 have broken data:
* World Expedition NPC 28150 is missing.
* Eight Tortue rewards (EspRes) are not items.
* Some articles have no source: Conchostraca incense, Kimono, Shrimp, Magical Flute, Ship Armour, Chinese Medical Liquor and
  the Beijing drawings.
* Two kill targets are never spawned: "Slave ship" and "Nanyang Skeleton Armed Ship".

### NPC reachability and the scripted playthrough

* `QuestNpcReachabilityTests` (trait `Category=Slow`) checks every quest giver and turn-in NPC on the scene's walk grid
  (NavGridCache). Each one must stand on an open cell, or within 3 cells of one, and be reachable by path from the scene's
  spawn point. Result: 405 NPCs checked, 0 unreachable.
* `QuestPlaythroughTests` (trait `Category=Slow`) plays every offered quest through a logged-in player's own quest code.
  It marks prerequisites done and meets the gates, takes the quest from its giver, and does the objective the way
  ClientSession counts it: kills and sinkings, articles in the bag, the scene entered, money, skill, level or rank. It then
  hands the quest in at the return NPC and checks that the quest completes and pays its silver.
* Result: 1252 played, 960 pass, 0 fail, 292 skipped. The skipped ones:
  * 196 Adventurer alliance escorts (MoveRequired);
  * 90 event quests whose window is closed today;
  * 5 "total level" steps;
  * 85702 "Capability Test", which asks for 10 each of three Kryss, 30 unstackable weapons against an 18-slot bag. That is
    still rough: the hand-in is all at once.
* The handbook (client checkout `Wiki/Export/Program.cs`) leaves the hidden quests out. The seven hand-made server quests
  without a category now carry one (44, 15, 62401, 62405, 62409: Ares; 13: Labour; 72404: Merchant), so they no longer
  fall into the patch-set section.

## 9. Ares and Merchant city tasks: objectives from the 0.70 journal

The Ares Warrior Alliance (6xxyy) and Merchant Guild (7xxyy) city tasks whose objective the generator's title rule guessed
("objective kept from the title rule": 87 Ares, 147 Merchant) were read against their own 0.70 journal step (task.ini
`<id>01`). Where the step names every target or good with a count, the objective now comes from it
(`data/game/research-070/city_task_objectives_070.csv`, pass `Generator.CityTaskObjectives070.cs`, run after the Labour pass):

* Ares: the pirate ships to sink, in the sea-combat naming `{region} {rank} {kind} Ship`. The journal misspells some regions:
  Gribratal = Gibraltar, Ryuku Islands = Ryukyu, Nanyang = South Sea, and Corsica "Iron Fist" = the Iron Hand rank. Also land
  kills with "N for each" (61201 Sicilian Bee: 5 Queen Bees, 5 Killer Bees, 5 Poison Stingers).
* Merchant: every good and count of the order. Goods sold on the way are left out ("sell 20 baskets of Wheat ... then buy 12
  baskets of Olives" asks for the Olives).
* Only steps whose every number the parse accounted for are used. Rewards are unchanged: the research passes set them.
* Five tasks keep their title-rule objective because the journal asks for something the 0.70 data cannot supply: 73703
  (Painting), 73704 (Tuna), 73803 (Secondary Antidote), 74501 (Painting) and 75602 (Tuna, Cod).
* 74702 and 74703 are offered again. Their journal step asks for Ambergris, Cinnamon, Catnip and Recovery Leaf, not the
  unsourced "Conchostraca incense".

Still rough: 56 Ares and 61 Merchant tasks keep the title rule. Their step is a Deliver or Visit errand, names no count, or
names goods that are not 0.70 items (Cordial, Fell, Sweat-proof Cotton Cloth, Chinaware). (2026-12-25: 25 of the Ares
tasks now follow their journal, `docs/research/bbo-deep/quests.md`, "Repairs".)

A multi-article Bring quest counts one per article carried (`ClientSession.Carried`), so its Count is the number of
articles. The Labour pass had set it to the sum of the amounts, which made its multi-article tasks impossible to hand in.
That is fixed, and QuestCompletability now flags any Count above the articles or kills.

| Id | Category | Title | Before (title rule) | After (journal) |
|---|---|---|---|---|
| 60301 | Ares | Going to Africa | Deliver  x1 | Kill: 5 North Sea Golden Eye Armed Ship |
| 60401 | Ares | Iceland Warrior | Kill Viking Swordsman x6 | Kill: 10 North Sea Golden Eye Armed Ship |
| 60702 | Ares | Worry of The Queen | Visit London Suburb x1 | Kill: 5 North Sea Jackal Armed Ship, 5 North Sea Jackal Raiding Ship |
| 60801 | Ares | Task of the Port | Visit Amsterdam Offshore x1 | Kill: 5 North Sea Golden Eye Armed Ship |
| 61102 | Ares | Allure Pirates | Kill Pirate Ship x3 | Kill: 1 Gibraltar Steel Tooth Armed Ship |
| 61201 | Ares | Sicilian Bee | Visit Seville Suburb x1 | Kill: 5 Queen Bee, 5 Killer Bee, 5 Poison Stinger |
| 61601 | Ares | Iron Hand Pirates | Kill Pirate Ship x3 | Kill: 5 Corsica Iron Hand Armed Ship |
| 61803 | Ares | Corsica Steel Tooth Armored Ship | Kill Pirate Ship x4 | Kill: 1 Corsica Steel Tooth Armed Ship |
| 62202 | Ares | Crete Peg Leg Raiding Ship | Kill Pirate Ship x3 | Kill: 10 Crete Peg Leg Raiding Ship |
| 62406 | Ares | Sea Battle Training | Kill Light Pirate Ship x5 | Kill: 1 Crete Peg Leg Armed Ship |
| 62605 | Ares | Eliminate Pirates | Kill Light Pirate Ship x4 | Kill: 1 Crete Peg Leg Raiding Ship |
| 62607 | Ares | Show Strength | Kill Reindeer x6 | Kill: 5 Crete Peg Leg Armed Ship |
| 63202 | Ares | Crete Peg Leg Smuggling Ship | Kill Light Pirate Ship x3 | Kill: 5 Crete Peg Leg Smuggling Ship |
| 63205 | Ares | About Pirate | Kill Light Pirate Ship x4 | Kill: 1 Crete Peg Leg Raiding Ship |
| 63206 | Ares | Help Alliance | Deliver  x1 | Kill: 5 Crete Peg Leg Armed Ship |
| 63302 | Ares | Corsica Peg Leg Raiding Ship | Kill Light Pirate Ship x3 | Kill: 10 Corsica Peg Leg Raiding Ship |
| 63303 | Ares | Iron Hand Armed Ship | Kill Light Pirate Ship x4 | Kill: 5 Corsica Iron Hand Raiding Ship |
| 63402 | Ares | Corsica Peg Leg Raiding Ship | Kill Pirate Ship x3 | Kill: 10 Corsica Peg Leg Raiding Ship |
| 63403 | Ares | Iron Hand Armed Ship | Kill Pirate Ship x4 | Kill: 5 Corsica Iron Hand Armed Ship |
| 63502 | Ares | North Sea Golden Eye | Kill Pirate Ship x3 | Kill: 5 North Sea Golden Eye Armed Ship |
| 63601 | Ares | Gibraltar Jackal Raiding Ship | Kill Pirate Ship x3 | Kill: 5 Gibraltar Jackal Raiding Ship |
| 63702 | Ares | Jackal Pirates | Kill Jackal x6 | Kill: 10 Gibraltar Jackal Raiding Ship |
| 63802 | Ares | Falcon Pirates | Kill Pirate Ship x3 | Kill: 5 Gibraltar Falcon Raiding Ship |
| 64401 | Ares | Trouble of Aden | Visit Aden Port x1 | Kill: 10 Aden Bay Falcon Armed Ship |
| 64501 | Ares | Red Sea Guardian | Visit Suez Port x1 | Kill: 10 Aden Bay Jackal Armed Ship, 10 Aden Bay Jackal Raiding Ship |
| 65201 | Ares | Sink Nanyang Falcon Raiding Ships | Kill Pirate Ship x3 | Kill: 10 South Sea Falcon Raiding Ship |
| 65302 | Ares | Fight with Japanese Pirates | Kill Pirate Ship x3 | Kill: 5 Ryukyu Skeleton Armed Ship, 5 Ryukyu Skeleton Raiding Ship |
| 65401 | Ares | Unite against Japanese Pirates | Kill Pirate Ship x3 | Kill: 10 Ryukyu Skeleton Armed Ship, 10 Ryukyu Skeleton Raiding Ship |
| 65701 | Ares | Defend the Port | Visit Zhigu Port x1 | Kill: 5 Ryukyu Tiger Smuggling Ship, 5 Ryukyu Tiger Armed Ship |
| 65702 | Ares | Join the Navy | Kill Pirate Ship x3 | Kill: 5 Ryukyu Skeleton Raiding Ship, 5 Ryukyu Skeleton Smuggling Ship |
| 65802 | Ares | Help Neighboring Country | Visit Imperial Mausoleum Level 2 x1 | Kill: 10 Ryukyu Nightmare Raiding Ship |
| 70101 | Merchant | Wool Fabric | Bring Wool Fabric x250 | Bring: 250 Wool Fabric |
| 70102 | Merchant | Sales of Clock and Watches | Bring Watch x200 | Bring: 200 Watch |
| 70103 | Merchant | Savages Fond of Music | Bring Violin x400 | Bring: 400 Violin |
| 70104 | Merchant | Best Seller Pendent Lamp | Bring Pendant Lamp x400 | Bring: 400 Pendant Lamp |
| 70301 | Merchant | Sandwich Breakfast | Bring Fruit Jam x200 | Bring: 200 Fruit Jam |
| 70302 | Merchant | Vodka against Cold | Bring Vodka x250 | Bring: 250 Vodka |
| 70304 | Merchant | Pilose Antlers on the Fireplace | Bring Antler Decoration x500 | Bring: 500 Pilose Antler |
| 70403 | Merchant | Carpet in Ancient Castle | Bring Carpet x250 | Bring: 250 Carpet |
| 70404 | Merchant | Ancient Fort Renovation | Bring Sculpture x150 | Bring: 150 Sculpture, 80 Wood Carving, 60 Antiques, 125 Bronze |
| 70701 | Merchant | Women and Mirrors | Bring Mirror x150 | Bring: 150 Mirror |
| 70702 | Merchant | Court Purchase | Bring Beer x150 | Bring: 150 Beer, 150 Vodka, 150 Jewelry, 150 Leather |
| 70703 | Merchant | Drama Items | Bring Velvet x250 | Bring: 250 Velvet, 250 Leather, 250 Wool |
| 70704 | Merchant | War Preparations | Bring Ivory Carving x250 | Bring: 250 Level 3 Timber, 250 Bronze, 250 Ivory, 250 Spices |
| 70801 | Merchant | Fruit Salad | Bring Apple x25 | Bring: 25 Apple, 25 Grape |
| 70802 | Merchant | Amazing Kaleidoscopes | Bring Mirror x250 | Bring: 250 Mirror |
| 70804 | Merchant | Purses and Jewelries | Bring Leather x200 | Bring: 200 Leather, 200 Jewelry |
| 70805 | Merchant | Fighting Drug Trafficking | Bring Marijuana x300 | Bring: 300 Marijuana, 200 Tobacco |
| 71002 | Merchant | Refreshing Hot Drinks | Bring Coffee x350 | Bring: 350 Coffee, 150 Granulated Sugar |
| 71101 | Merchant | Preparing for War | Bring Ironware x150 | Bring: 150 Ironware |
| 71102 | Merchant | Reserving Goods | Bring Canvas x200 | Bring: 200 Canvas |
| 71103 | Merchant | Oriental Brush Pens | Bring Wool x400 | Bring: 400 Wool |
| 71104 | Merchant | Diplomatic Present | Bring Antiques x150 | Bring: 150 Antiques, 350 Carvings |
| 71203 | Merchant | Warm Sweaters | Bring Wool x250 | Bring: 250 Wool |
| 71204 | Merchant | Popular Handicrafts | Bring Carvings x200 | Bring: 200 Carvings |
| 71205 | Merchant | Fragrant Tulips | Bring Tulip x150 | Bring: 150 Tulip, 25 Spices |
| 71601 | Merchant | Ladies' Salt-bath | Bring Salt x50 | Bring: 50 Salt |
| 71602 | Merchant | Mixed Wine of Special Taste | Bring Brandy x100 | Bring: 100 Brandy |
| 71603 | Merchant | Splendid Wineglass | Bring Glassware x100 | Bring: 100 Glassware |
| 71604 | Merchant | Strengthening Recipe | Bring Pilose Antler x200 | Bring: 200 Pilose Antler |
| 71802 | Merchant | Purchased Glassware | Bring Glassware x75 | Bring: 75 Glassware |
| 71803 | Merchant | Olive Oil and Watches | Bring Olive Oil x50 | Bring: 50 Olive Oil, 50 Watch |
| 71804 | Merchant | The Order from the Tavern | Bring Vodka x60 | Bring: 60 Vodka, 60 Rum, 60 Brandy, 60 Beer |
| 72201 | Merchant | Beautifying Apples | Bring Apple x20 | Bring: 20 Apple |
| 72202 | Merchant | Noble Beef Steaks | Bring Beef x20 | Bring: 20 Beef |
| 72204 | Merchant | Trading to Algiers | Bring Tableware x55 | Bring: 60 Grape |
| 72205 | Merchant | Ball of the Nicolas | Bring Antiques x35 | Bring: 55 Tableware, 25 Mirror, 30 Brandy, 50 Champagne |
| 72602 | Merchant | Purchase Fish | Bring Fish x20 | Bring: 20 Fish |
| 72603 | Merchant | Buying and Selling | Bring Mutton x25 | Bring: 12 Olive |
| 72605 | Merchant | Exchanging and Bartering | Bring Date x35 | Bring: 20 Olive, 10 Tomato |
| 72606 | Merchant | Purchase Wheat | Bring Wheat x40 | Bring: 12 Wheat |
| 72607 | Merchant | Transact in Venice | Bring Banana x45 | Bring: 12 Pork |
| 72608 | Merchant | The Sympathetic Doctor | Bring Porcelain x50 | Bring: 75 Wheat, 50 Soybean |
| 72609 | Merchant | The Sacrifices | Bring Mutton x55 | Bring: 40 Mutton, 40 Beef, 40 Grape |
| 72610 | Merchant | Transact in Venice | Bring Linen x60 | Bring: 12 Orange |
| 73004 | Merchant | Help Delivering | Bring Marble x30 | Bring: 10 Wheat |
| 73005 | Merchant | Purchase Dates | Bring Date x35 | Bring: 20 Date |
| 73007 | Merchant | Purchase Bananas | Bring Banana x45 | Bring: 12 Banana |
| 73009 | Merchant | Purchase Foods | Bring Salt x55 | Bring: 35 Fish, 35 Mutton, 30 Beef |
| 73302 | Merchant | Salted Beef Making | Bring Salt x100 | Bring: 100 Salt |
| 73303 | Merchant | Ironware Sells Well | Bring Ironware x50 | Bring: 50 Ironware |
| 73304 | Merchant | Mediterranean Golden Lines | Bring Wool x8 | Bring: 8 Wool, 5 Carvings |
| 73402 | Merchant | Order from Shipyard | Bring Canvas x100 | Bring: 100 Canvas |
| 73403 | Merchant | Pitiful Recruits | Bring Saffron x150 | Bring: 150 Saffron |
| 73501 | Merchant | Tavern Centennial | Bring Champagne x75 | Bring: 75 Champagne, 75 Brandy |
| 73502 | Merchant | Short-demanded Goods | Bring Watch x90 | Bring: 90 Watch, 90 Glassware |
| 73503 | Merchant | Alcoholic's Advice | Bring Vodka x200 | Bring: 200 Vodka |
| 73504 | Merchant | Tulip in Graveyard | Bring Tulip x300 | Bring: 300 Tulip |
| 73601 | Merchant | Better Dishes | Bring Beef x30 | Bring: 30 Beef, 30 Grape |
| 73602 | Merchant | Spice Purchase | Bring Spices x150 | Bring: 150 Spices |
| 73603 | Merchant | Popular Drinks | Bring Coffee x150 | Bring: 150 Coffee |
| 73604 | Merchant | Addicting Tobacco | Bring Tobacco x300 | Bring: 300 Tobacco |
| 73701 | Merchant | Sun Bath | Bring Olive Oil x150 | Bring: 150 Olive Oil |
| 73702 | Merchant | Amorous Maidens | Bring Rose Oil x100 | Bring: 100 Rose Oil, 100 Jewelry |
| 73802 | Merchant | Homesick Sailors | Bring Rum x300 | Bring: 300 Rum |
| 73902 | Merchant | Mr. Ether's Cigarette Factory | Bring Ironware x150 | Bring: 150 Ironware, 200 Tobacco, 20 Secondary Recovery Potion |
| 73903 | Merchant | The Wrestling Match | Bring Sword Ornaments x100 | Bring: 100 Sword Ornaments, 200 Datura, 40 Secondary Incitantia, 4 Broad Poleax |
| 74201 | Merchant | Master's Assignment | Bring Lemon x15 | Bring: 200 Tea |
| 74203 | Merchant | Aboriginals' Handicraft | Bring Handicraft x25 | Bring: 200 Amber, 200 Ivory, 200 Leather |
| 74301 | Merchant | Drunkard's Bet | Bring Coffee x15 | Bring: 150 Yellow Wine, 150 Rice Wine |
| 74401 | Merchant | Purchasing Goods | Bring Lemon x15 | Bring: 180 Lichee, 180 Tea |
| 74503 | Merchant | Performance Art?! | Bring Datura x25 | Bring: 20 Dry Skeleton Head, 20 Scorpion Tail, 20 Pure Silver, 200 Ivory |
| 74601 | Merchant | Consignment Bill from Semarang | Bring Isatis Root x15 | Bring: 80 Rice, 80 Cabinet, 80 Chest |
| 74602 | Merchant | Tea and Coffee | Bring Coffee x20 | Bring: 100 Coffee, 100 Tea |
| 74603 | Merchant | Delicate Veils | Bring Spices x25 | Bring: 400 Silk Fabric |
| 74702 | Merchant | Exorcism Incense | Bring Conchostraca incense x20 | Bring: 120 Ambergris, 100 Cinnamon, 40 Catnip, 20 Recovery Leaf |
| 74703 | Merchant | Love Ordeal | Bring Cinnamon x25 | Bring: 2 Diamond |
| 74801 | Merchant | Fast Days | Bring Isatis Root x15 | Bring: 150 Vegetables, 100 Apple |
| 74901 | Merchant | Treasure Hunter | Bring Olive Oil x15 | Bring: 200 Ironware |
| 75002 | Merchant | Trading Exchange | Bring Pearl x130 | Bring: 130 Pearl, 100 Level 5 Cloth, 120 Crystal, 35 Secondary Recovery Potion |
| 75101 | Merchant | Transporting | Bring Tomato x15 | Bring: 100 Vegetables, 150 Yellow Wine, 30 Level 4 Cloth |
| 75201 | Merchant | Cinnamon | Bring Cinnamon x15 | Bring: 250 Cinnamon |
| 75202 | Merchant | Exotic Cuisine | Bring Pepper x300 | Bring: 300 Pepper, 120 Spices |
| 75301 | Merchant | Gaojia Opera | Bring Carpet x150 | Bring: 150 Carpet, 100 Dye, 50 Level 4 Timber, 50 Copper |
| 75401 | Merchant | Industry Revival | Bring Gold x125 | Bring: 100 Gold, 100 Pearl, 60 Level 7 Timber, 100 Pure White Lotus |
| 75502 | Merchant | Ornament Production | Bring Gold x80 | Bring: 80 Gold, 90 Ivory, 70 Pearl, 50 Diamond |
| 75801 | Merchant | Tea Ceremony | Bring Tea x40 | Bring: 40 Tea |

## 10. Early-game pace: the Newbie Guide placeholders and The Birth of New Hero (fixed / kept)

Report 2026-12-18 (Discord): "completing the first quests makes you insta level 14" and "Birth of a hero quest".

* **Cause.** Tasks.ini 614-617 ("Newbie Guide Quest", Verne the Profession Mentor in Athens) have no NewTask.idres reward
  line. `Generator.Journal070` then pays its placeholder (500 silver and 20,000 Profession EXP per level of the quest's level
  gate, level 20 when it has none): 614-616 paid 10,000 silver and 400,000 Profession EXP each. The placeholder dates from the
  0.70 journal pass (cf75f32, 2026-12-04); it is not from the BBO-Wiki processing (section 3: no BBO reward imported). 617 is
  sourced (StrategyWiki "Level 1 Warrior Quests": 10,000 silver, 9,600 EXP).
* **Fix.** `Generator.NoviceRewards070.cs` pays each guessed step what the 0.70 Profession Quest step asking the same thing
  pays, capped to the sourced 617 (prefer the slower value) [estimate]: 614 = 741 "Skill Master" (400 EXP, 1,000 silver), 615 =
  745 "Short of Wool" (10,800, capped 9,600; 1,000 silver), 616 = 750 "Businessman's First Try" (50,000, capped 9,600; 2,000
  silver).
* **The Birth of New Hero (740-766) is 0.70 data and stays.** NewTask.idres [1-740..766] gives every step's Profession EXP
  and silver [high]; the first steps pay exactly the next level of our vocation curve (50, 400, 1,350, 3,200, 6,250, 10,800 =
  50·(L-1)³), and the chain is gated to levels 1-20 ("Profession Quests will help players to quickly upgrade their profession
  level", NewTask-1-T). So the 0.70 tutorial does lift a new captain about one vocation level a step: about level 13 after
  its first ten steps. Soldier's memory of a slower start does not match the 0.70 client; it may be the 2007 game, which had no
  vocation level at all. Slowing it further would be a deviation from 0.70, a design decision (docs/backlog.md).
* **Newbie weapons.** 740 offers one of Newbie Cutlass / Coutel / Gun (choose one, by profession). Ours: attack 7 / 7 / 14,
  hit 5, HP 45, the IGG 2007 shop's Officer Command Sword / Falchion (8) and Officer Gun (15) of skill level 1; the 747 Pig Iron
  set (15 / 15 / 20) matches the 2007 Ensign line of level 11. BBO's Lv 1 quest sword (attack 26) is not used
  (`Generator.GearBboWiki070` treats BBO as an upper bound only). No change.
* **Measured** (`NovicePaceTests`, a fresh captain through the session's quest code, quest rewards only):

  | After | Before | After the fix |
  |---|---:|---:|
  | prologue (8 quests) | 4 | 4 |
  | Novice Task 1000-1006 | 6 | 6 |
  | Newbie Guide 614-617 | **19** | 8 |
  | The Birth of New Hero 740-749 | 20 | 13 |
  | Profession Quest 750-764 | 24 | 21 |

  Guards: those caps; 614-616 at most the sourced 617; the 740-766 total stays the 0.70 sum (2,162,050 EXP); no quest weapon
  of the first twenty levels, and no weapon of the catalog a skill level below 21 may wear, above the 2007 shop ladder.

## Handbook

The Captain's Handbook quest section now shows these values with a source marker each (0.70 / BBO / Guide / Est.); see the
client checkout's Wiki/README.md.
