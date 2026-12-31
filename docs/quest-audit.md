# Quests and routes: what the program finds

Written by `QuestAuditTests`, `RouteAuditTests` and `QuestPlayAuditTests` (set `VCO_WRITE_QUEST_AUDIT=1`); do not edit by hand. The whole lists:
[quest-audit-quests.csv](quest-audit-quests.csv), [quest-audit-routes.csv](quest-audit-routes.csv) and, for what stands at the end of each link,
on the way to it and behind its doors, [quest-audit-play.csv](quest-audit-play.csv).

"stop": cannot be done as it stands. "hard": can be done, but not in a sensible way. "note": worth knowing.
The fights, prices and times are a model (BossFightSim, SeaBattleSim, the drop and shop tables), not play.

## Quests

| Check | stop | said | hard | note | Meaning |
|---|---|---|---|---|---|
| fight | 0 | 63 | 0 | 0 | a captain of the level it is offered at, alone, in the best gear of his level with ten potions, wins fewer than half (stop) or fewer than four fifths (hard) of the simulated fights |
| ship | 0 | 35 | 0 | 264 | it needs a better ship than the chain or the level has led to (stop: the fight is lost in the ship he has) |
| sailors | 0 | 1 | 0 | 0 | it asks for more sailors than his ship holds |
| load | 0 | 0 | 0 | 0 | what he is handed at the start weighs more than his ship carries |
| skill | 0 | 30 | 0 | 0 | an article needs a gathering or craft rank above the level of the quest |
| source | 0 | 0 | 0 | 48 | an article has no source a captain of the quest's level has at once: where it comes from (stop: nowhere) |
| silver | 0 | 66 | 0 | 60 | it costs more silver than he has by then |
| time | 0 | 0 | 11 | 87 | it takes over 30 minutes (note) or over 3 hours (hard) |
| repeat | 0 | 0 | 1 | 18 | the same task with the same target twice in a row in one chain |
| text | 0 | 0 | 0 | 2 | two quests of one chain say the same |
| twin | 0 | 0 | 0 | 85 | a quest asks what another quest of the same giver or beginner's line asks too |

"said": it is so, and the offer and the Voyage Log say it.

### stop

| Quest | Name | Level | Check | What |
|---|---|---|---|---|

### said

| Quest | Name | Level | Check | What |
|---|---|---|---|---|
| 60802 | Lizard in Mallorca Island | 1 | fight | Blood giant lizard (level 98, 22744 HP, attack 294, scene 1601021, 3 more beside it) at weapon skill 51: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); never alone |
| 63801 | Vikings | 1 | fight | Viking Lord (level 62, 6360 HP, attack 167, scene 1001999) at weapon skill 61: won 50 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %) |
| 64201 | Legend of Stone Golems | 1 | fight | Giant Lord (level 56, 3885 HP, attack 169, scene 1509011) at weapon skill 61: won 100 % in the best gear, 41 % in gear ten levels older (worst: shot 0 %) |
| 64202 | Legend of Sea Serpents | 1 | fight | Giant sea Serpent (level 69, 3645 HP, attack 349, scene 1509011) at weapon skill 61: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); never alone |
| 64701 | Research on Savage | 1 | fight | Poison Dart Goblin (level 71, 2050 HP, attack 126, scene 1047999, 3 more beside it) at weapon skill 71: won 100 % in the best gear, 29 % in gear ten levels older (worst: sword 0 %) |
| 64802 | Borobudur | 1 | fight | Animated Wood Buddha (level 83, 3490 HP, attack 152, scene 1051999, 3 more beside it) at weapon skill 71: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 93 |
| 64802 | Borobudur | 1 | fight | Animated Stone Buddha (level 83, 3215 HP, attack 187, scene 1051999, 3 more beside it) at weapon skill 71: won 4 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 80 |
| 64901 | Borobudur | 1 | fight | Animated Bronze Buddha (level 83, 2975 HP, attack 177, scene 1051999, 3 more beside it) at weapon skill 71: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 81 |
| 64901 | Borobudur | 1 | fight | Animated Buddha Guard (level 83, 12545 HP, attack 335, scene 1051999) at weapon skill 71: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 81 |
| 65002 | Borobudur | 1 | fight | Animated Golden Buddha (level 83, 25090 HP, attack 335, scene 1051999) at weapon skill 71: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 93 |
| 65801 | Tonic Wine | 1 | fight | White-eyed Tiger (level 74, 8865 HP, attack 273, scene 1503001) at weapon skill 81: won 87 % in the best gear, 29 % in gear ten levels older (worst: sword 0 %) |
| 4060050 | Practice of Exploration for treature[Cape Town] (1/2) | 1 | fight | Gorilla (level 68, 1670 HP, attack 104, scene 1040999, 3 more beside it) at weapon skill 1: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 61 |
| 4070050 | Practice of Exploration for treature[Beijing] (1/2) | 1 | fight | Mausoleum Guard Captain (level 95, 17700 HP, attack 435, scene 1058020) at weapon skill 1: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 95 |
| 5240200 | Scimitar Pirate (2/2) | 1 | fight | Viking Swordsman (level 62, 1620 HP, attack 80, scene 1007999) at weapon skill 1: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 32 |
| 5410200 | Alchemy experiments in the Hanging Gardens (2/2) | 1 | fight | Goblin Spearman (level 71, 2400 HP, attack 109, scene 1047999) at weapon skill 1: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 41 |
| 6500104 | Book Translation | 1 | fight | Black Fox Spirit (level 92, 4105 HP, attack 255, scene 1058999, 3 more beside it) at weapon skill 71: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 98 |
| 6510102 | Fox Spirit | 1 | fight | Fox Spirit (level 92, 4805 HP, attack 218, scene 1058999, 3 more beside it) at weapon skill 71: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 98 |
| 6510102 | Fox Spirit | 1 | fight | Fox Devil (level 92, 4265 HP, attack 273, scene 1058999, 2 more beside it) at weapon skill 71: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 93 |
| 6510102 | Fox Spirit | 1 | fight | Black Fox Spirit (level 92, 4105 HP, attack 255, scene 1058999, 3 more beside it) at weapon skill 71: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 98 |
| 6510102 | Fox Spirit | 1 | fight | Original Fox Devil (level 92, 16620 HP, attack 412, scene 1058999) at weapon skill 71: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 95 |
| 9631402 | The Price of a Pennant (2/3) | 1 | fight | Quint's Guard Captain (level 34, 480 HP, attack 31, scene 1990014) at weapon skill 1: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 5 |
| 5340250 | The Black Demon of Congo jungle (4/4) | 8 | fight | King Kong (level 68, 7580 HP, attack 221, scene 1040999) at weapon skill 8: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 61 |
| 810 | A member of Ares Warrior Alliance | 20 | fight | Mutant Frog (level 23, 1080 HP, attack 54, scene 1508008) at weapon skill 20: won 58 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %) |
| 630 | Ares Warrior Alliance Prizes:Pyramid Shadow | 21 | fight | Anubis (level 29, 2070 HP, attack 65, scene 1032022) at weapon skill 21: won 62 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %) |
| 618 | Slay Giant Lizard | 25 | fight | Blood giant lizard (level 98, 22744 HP, attack 294, scene 1601021, 3 more beside it) at weapon skill 25: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); never alone |
| 619 | Slay Black Widow | 25 | fight | Black Widow (level 25, 711 HP, attack 127, scene 1505001) at weapon skill 25: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 35 |
| 811 | Songs across the Ocean | 28 | fight | Herculean Sea Serpent (level 59, 1280 HP, attack 68, scene 1509011) at weapon skill 28: won 4 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 31 |
| 811 | Songs across the Ocean | 28 | fight | Armoured Sea Serpent (level 59, 1310 HP, attack 78, scene 1509011) at weapon skill 28: won 8 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 31 |
| 811 | Songs across the Ocean | 28 | fight | Swift Sea Serpent (level 59, 1090 HP, attack 78, scene 1509011) at weapon skill 28: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 31 |
| 820 | Villagers' Panic | 35 | fight | King Sea Serpent (level 59, 8580 HP, attack 180, scene 1509011) at weapon skill 35: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 61 |
| 827 | Rare Species | 40 | fight | Dragon Lizard (level 41, 4000 HP, attack 113, scene 1508018) at weapon skill 40: won 4 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 41 |
| 125 | Costume Day | 42 | fight | Pirate King (level 44, 2740 HP, attack 101, scene 1505999) at weapon skill 42: won 75 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %) |
| 135 | Costume Day | 42 | fight | Pirate King (level 44, 2740 HP, attack 101, scene 1505999) at weapon skill 42: won 75 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %) |
| 838 | Crusade against Black Spider | 44 | fight | Black Spider (level 50, 2650 HP, attack 137, scene 1505006) at weapon skill 44: won 45 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 45 |
| 840 | Skeletal Knight's Block | 48 | fight | Skeletal Knight (level 53, 4190 HP, attack 147, scene 1505007) at weapon skill 48: won 66 % in the best gear, 4 % in gear ten levels older (worst: sword 0 %) |
| 841 | Zeus' Avatar | 48 | fight | Minotaur (level 53, 8380 HP, attack 157, scene 1505007) at weapon skill 48: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 55 |
| 620 | Slay Caveman Chief | 50 | fight | Caveman Chieftain (level 77, 21380 HP, attack 289, scene 1503018) at weapon skill 50: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 81 |
| 621 | Slay Ghost | 50 | fight | Phantom (level 80, 2475 HP, attack 143, scene 1048020) at weapon skill 50: won 12 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 51 |
| 622 | Slay the Guardian Beast | 50 | fight | Guardian Beast (level 100, 185500 HP, attack 555, scene 1058021) at weapon skill 50: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); never alone |
| 4080100 | Axe in Crete Maze (1/1) | 55 | fight | Minotaur (level 53, 8380 HP, attack 157, scene 1505007) at weapon skill 55: won 70 % in the best gear, 16 % in gear ten levels older (worst: sword 0 %) |
| 849 | Special Event:Pirates' Nightmare | 59 | fight | Viking Lord (level 62, 6360 HP, attack 167, scene 1001999) at weapon skill 59: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 61 |
| 668 | Motivation Quest (Level 60) | 60 | fight | Minotaur (level 53, 8380 HP, attack 157, scene 1505007) at weapon skill 60: won 100 % in the best gear, 45 % in gear ten levels older (worst: shot 0 %) |
| 672 | Super Bounty Hunting(Level 60) | 60 | fight | Shogun (level 89, 31448 HP, attack 373, scene 1056020) at weapon skill 60: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 120 |
| 850 | Super Bounty Hunting | 60 | fight | Shogun (level 89, 31448 HP, attack 373, scene 1056020) at weapon skill 60: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 120 |
| 5461050 | Revival of Mongolia (11/11) | 60 | fight | Shogun (level 89, 31448 HP, attack 373, scene 1056020) at weapon skill 60: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 120 |
| 853 | Rewards from Adventurers Alliance: Elf-tighter | 64 | fight | Guardian Elf Tiger (level 98, 5226 HP, attack 428, scene 1058021) at weapon skill 64: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 93 |
| 122 | Costume Day | 69 | fight | Poison Dart Goblin (level 71, 2050 HP, attack 126, scene 1047999, 3 more beside it) at weapon skill 69: won 50 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %) |
| 673 | Profession Inspiring Quests(Level 70) | 70 | fight | King Sea Serpent (level 59, 8580 HP, attack 180, scene 1509011) at weapon skill 70: won 83 % in the best gear, 20 % in gear ten levels older (worst: axe 0 %) |
| 677 | Super Bounty Hunting(Level 70) | 70 | fight | Guarding Elftiger (level 64, 1562 HP, attack 192, scene 1060999, 2 more beside it) at weapon skill 70: won 4 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 71 |
| 859 | Motivational Quest | 70 | fight | Caveman Chieftain (level 77, 21380 HP, attack 289, scene 1503018) at weapon skill 70: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 81 |
| 863 | Super Bounty Hunting | 74 | fight | Guardian Beast (level 100, 185500 HP, attack 555, scene 1058021) at weapon skill 74: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); never alone |
| 679 | Profession Inspiring Quests(Level 80) | 80 | fight | Caveman Chieftain (level 77, 21380 HP, attack 289, scene 1503018) at weapon skill 80: won 8 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); alone from 81 |
| 683 | Super Bounty Hunting(Level 80) | 80 | fight | Guardian Beast (level 100, 185500 HP, attack 555, scene 1058021) at weapon skill 80: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); never alone |
| 86 | Hunter Chief Luoen | 91 | fight | Taskmaster Rowan (level 100, 150000 HP, attack 510, scene 1601020, 1 more beside it) at weapon skill 91: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); never alone |
| 119 | Kill head of grave robbers Dante | 91 | fight | Grave Robber Leader Dante (level 110, 316162 HP, attack 561, scene 1601023) at weapon skill 91: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); never alone |
| 696 | Warriors' Confrontation(Level 91) | 91 | fight | Hilton Lace (level 95, 9000 HP, attack 360, scene 1601024, 2 more beside it) at weapon skill 91: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); never alone |
| 90150 | The Hell Messenger's Trinket Map | 91 | fight | Harold VII (level 120, 284153 HP, attack 612, scene 1601025, 4 more beside it) at weapon skill 91: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); never alone |
| 878 | Transcend the fabric of space and time | 100 | fight | Lord of Pharaoh (level 100, 21401 HP, attack 510, scene 1032022, 3 more beside it) at weapon skill 100: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); never alone |
| 613 | Defeat Evil Beast Trainer | 120 | fight | Evil Beast Trainer (level 120, 75424 HP, attack 475, scene 1602101) at weapon skill 120: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); never alone |
| 623 | Defeat Evil Mage Image | 120 | fight | Evil Mage Image (level 120, 395000 HP, attack 627, scene 1602101) at weapon skill 120: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); never alone |
| 624 | Defeat Clan Leader | 120 | fight | Mayan Clan Leader (level 120, 500000 HP, attack 622, scene 1602102) at weapon skill 120: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); never alone |
| 625 | Defeat Maya King | 120 | fight | Mayan King (level 120, 298201 HP, attack 637, scene 1602103) at weapon skill 120: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); never alone |
| 880 | Great Crusade | 120 | fight | Guardian Beast (level 100, 185500 HP, attack 555, scene 1058021) at weapon skill 120: won 0 % in the best gear, 0 % in gear ten levels older (worst: sword 0 %); never alone |
| 751 | Prepare for Sailing | 13 | sailors | asks for 50 sailors; the first ship holds 30, his best by then 55; warship level 2 (55 sailors, hold 360, Voyage 11, rebuilt for 10,500 silver in all) is the first with room (a full crew counts, and the text says the number his ship holds) |
| 546 | Revival of Mongolia (1/11) | 1 | ship | 1 x Tiger Armed Ship: the first ship beats Cape of Good Hope Tiger Armed Ship 0 % of the time; warship level 5 (115 sailors, hold 510, Voyage 41, rebuilt for 555,500 silver in all) is the first with half; his: level 1 |
| 60401 | Iceland Warrior | 1 | ship | 10 x North Sea Golden Eye Armed Ship: the first ship beats North Sea Golden Eye Armed Ship 0 % of the time; warship level 2 (55 sailors, hold 360, Voyage 11, rebuilt for 10,500 silver in all) is the first with half; his: level 1 |
| 60702 | Worry of The Queen | 1 | ship | 5 x North Sea Jackal Armed Ship: the first ship beats North Sea Jackal Armed Ship 0 % of the time; warship level 3 (70 sailors, hold 400, Voyage 21, rebuilt for 55,500 silver in all) is the first with half; his: level 1 |
| 60702 | Worry of The Queen | 1 | ship | 5 x North Sea Jackal Raiding Ship: the first ship beats North Sea Jackal Raiding Ship 0 % of the time; warship level 2 (55 sailors, hold 360, Voyage 11, rebuilt for 10,500 silver in all) is the first with half; his: level 1 |
| 60801 | Task of the Port | 1 | ship | 5 x North Sea Golden Eye Armed Ship: the first ship beats North Sea Golden Eye Armed Ship 0 % of the time; warship level 2 (55 sailors, hold 360, Voyage 11, rebuilt for 10,500 silver in all) is the first with half; his: level 1 |
| 63502 | North Sea Golden Eye | 1 | ship | 5 x North Sea Golden Eye Armed Ship: the first ship beats North Sea Golden Eye Armed Ship 0 % of the time; warship level 2 (55 sailors, hold 360, Voyage 11, rebuilt for 10,500 silver in all) is the first with half; his: level 1 |
| 63601 | Gibraltar Jackal Raiding Ship | 1 | ship | 5 x Gibraltar Jackal Raiding Ship: the first ship beats Gibraltar Jackal Raiding Ship 0 % of the time; warship level 2 (55 sailors, hold 360, Voyage 11, rebuilt for 10,500 silver in all) is the first with half; his: level 1 |
| 63702 | Jackal Pirates | 1 | ship | 10 x Gibraltar Jackal Raiding Ship: the first ship beats Gibraltar Jackal Raiding Ship 0 % of the time; warship level 2 (55 sailors, hold 360, Voyage 11, rebuilt for 10,500 silver in all) is the first with half; his: level 1 |
| 63802 | Falcon Pirates | 1 | ship | 5 x Gibraltar Falcon Raiding Ship: the first ship beats Gibraltar Falcon Raiding Ship 0 % of the time; warship level 3 (70 sailors, hold 400, Voyage 21, rebuilt for 55,500 silver in all) is the first with half; his: level 1 |
| 64301 | Challenging Santa Maria Island | 1 | ship | 5 x Cape of Good Hope Scorpion Raiding Ship: the first ship beats Cape of Good Hope Scorpion Raiding Ship 0 % of the time; warship level 7 (170 sailors, hold 800, Voyage 61, rebuilt for 2,525,500 silver in all) is the first with half; his: level 1 |
| 64401 | Trouble of Aden | 1 | ship | 10 x Aden Bay Falcon Armed Ship: the first ship beats Aden Bay Falcon Armed Ship 0 % of the time; warship level 4 (95 sailors, hold 440, Voyage 31, rebuilt for 205,500 silver in all) is the first with half; his: level 1 |
| 64402 | Raiders on the Quanzhou Lane | 1 | ship | 3 x Aden Bay Falcon Raiding Ship: the first ship beats Aden Bay Falcon Raiding Ship 0 % of the time; warship level 3 (70 sailors, hold 400, Voyage 21, rebuilt for 55,500 silver in all) is the first with half; his: level 1 |
| 64402 | Raiders on the Quanzhou Lane | 1 | ship | 3 x South Sea Falcon Raiding Ship: the first ship beats South Sea Falcon Raiding Ship 0 % of the time; warship level 3 (70 sailors, hold 400, Voyage 21, rebuilt for 55,500 silver in all) is the first with half; his: level 1 |
| 64501 | Red Sea Guardian | 1 | ship | 10 x Aden Bay Jackal Armed Ship: the first ship beats Aden Bay Jackal Armed Ship 0 % of the time; warship level 3 (70 sailors, hold 400, Voyage 21, rebuilt for 55,500 silver in all) is the first with half; his: level 1 |
| 64501 | Red Sea Guardian | 1 | ship | 10 x Aden Bay Jackal Raiding Ship: the first ship beats Aden Bay Jackal Raiding Ship 0 % of the time; warship level 2 (55 sailors, hold 360, Voyage 11, rebuilt for 10,500 silver in all) is the first with half; his: level 1 |
| 64601 | Defend the Fort | 1 | ship | 5 x Aden Bay Falcon Armed Ship: the first ship beats Aden Bay Falcon Armed Ship 0 % of the time; warship level 4 (95 sailors, hold 440, Voyage 31, rebuilt for 205,500 silver in all) is the first with half; his: level 1 |
| 64601 | Defend the Fort | 1 | ship | 5 x Aden Bay Falcon Raiding Ship: the first ship beats Aden Bay Falcon Raiding Ship 0 % of the time; warship level 3 (70 sailors, hold 400, Voyage 21, rebuilt for 55,500 silver in all) is the first with half; his: level 1 |
| 64902 | Defend the Port | 1 | ship | 5 x South Sea Tiger Armed Ship: the first ship beats South Sea Tiger Armed Ship 0 % of the time; warship level 5 (115 sailors, hold 510, Voyage 41, rebuilt for 555,500 silver in all) is the first with half; his: level 1 |
| 65201 | Sink Nanyang Falcon Raiding Ships | 1 | ship | 10 x South Sea Falcon Raiding Ship: the first ship beats South Sea Falcon Raiding Ship 0 % of the time; warship level 3 (70 sailors, hold 400, Voyage 21, rebuilt for 55,500 silver in all) is the first with half; his: level 1 |
| 65301 | Help the Old Woman | 1 | ship | 5 x Ryukyu Tiger Armed Ship: the first ship beats Ryukyu Tiger Armed Ship 0 % of the time; warship level 5 (115 sailors, hold 510, Voyage 41, rebuilt for 555,500 silver in all) is the first with half; his: level 1 |
| 65302 | Fight with Japanese Pirates | 1 | ship | 5 x Ryukyu Skeleton Armed Ship: the first ship beats Ryukyu Skeleton Armed Ship 0 % of the time; warship level 7 (170 sailors, hold 800, Voyage 61, rebuilt for 2,525,500 silver in all) is the first with half; his: level 1 |
| 65302 | Fight with Japanese Pirates | 1 | ship | 5 x Ryukyu Skeleton Raiding Ship: the first ship beats Ryukyu Skeleton Raiding Ship 0 % of the time; warship level 5 (115 sailors, hold 510, Voyage 41, rebuilt for 555,500 silver in all) is the first with half; his: level 1 |
| 65401 | Unite against Japanese Pirates | 1 | ship | 10 x Ryukyu Skeleton Armed Ship: the first ship beats Ryukyu Skeleton Armed Ship 0 % of the time; warship level 7 (170 sailors, hold 800, Voyage 61, rebuilt for 2,525,500 silver in all) is the first with half; his: level 1 |
| 65401 | Unite against Japanese Pirates | 1 | ship | 10 x Ryukyu Skeleton Raiding Ship: the first ship beats Ryukyu Skeleton Raiding Ship 0 % of the time; warship level 5 (115 sailors, hold 510, Voyage 41, rebuilt for 555,500 silver in all) is the first with half; his: level 1 |
| 65402 | Devil Smuggling Ship | 1 | ship | 5 x Ryukyu Devil Smuggling Ship: the first ship beats Ryukyu Devil Smuggling Ship 0 % of the time; warship level 5 (115 sailors, hold 510, Voyage 41, rebuilt for 555,500 silver in all) is the first with half; his: level 1 |
| 65502 | Challenge the Pirates | 1 | ship | 3 x Ryukyu Devil Armed Ship: the first ship beats Ryukyu Devil Armed Ship 0 % of the time; warship level 7 (170 sailors, hold 800, Voyage 61, rebuilt for 2,525,500 silver in all) is the first with half; his: level 1 |
| 65502 | Challenge the Pirates | 1 | ship | 3 x Ryukyu Devil Raiding Ship: the first ship beats Ryukyu Devil Raiding Ship 0 % of the time; warship level 4 (95 sailors, hold 440, Voyage 31, rebuilt for 205,500 silver in all) is the first with half; his: level 1 |
| 65701 | Defend the Port | 1 | ship | 5 x Ryukyu Tiger Smuggling Ship: the first ship beats Ryukyu Tiger Smuggling Ship 0 % of the time; warship level 4 (95 sailors, hold 440, Voyage 31, rebuilt for 205,500 silver in all) is the first with half; his: level 1 |
| 65701 | Defend the Port | 1 | ship | 5 x Ryukyu Tiger Armed Ship: the first ship beats Ryukyu Tiger Armed Ship 0 % of the time; warship level 5 (115 sailors, hold 510, Voyage 41, rebuilt for 555,500 silver in all) is the first with half; his: level 1 |
| 65702 | Join the Navy | 1 | ship | 5 x Ryukyu Skeleton Raiding Ship: the first ship beats Ryukyu Skeleton Raiding Ship 0 % of the time; warship level 4 (95 sailors, hold 440, Voyage 31, rebuilt for 205,500 silver in all) is the first with half; his: level 1 |
| 65702 | Join the Navy | 1 | ship | 5 x Ryukyu Skeleton Smuggling Ship: the first ship beats Ryukyu Skeleton Smuggling Ship 0 % of the time; warship level 5 (115 sailors, hold 510, Voyage 41, rebuilt for 555,500 silver in all) is the first with half; his: level 1 |
| 65802 | Help Neighboring Country | 1 | ship | 10 x Ryukyu Nightmare Raiding Ship: the first ship beats Ryukyu Nightmare Raiding Ship 0 % of the time; warship level 9 (240 sailors, hold 1130, Voyage 81, rebuilt for 7,525,500 silver in all) is the first with half; his: level 1 |
| 4130101 | Lamp of Aladdin (1/1) | 1 | ship | 10 x South Sea Tiger Armed Ship: the first ship beats South Sea Tiger Armed Ship 0 % of the time; warship level 5 (115 sailors, hold 510, Voyage 41, rebuilt for 555,500 silver in all) is the first with half; his: level 1 |
| 6030101 | Going to Africa | 1 | ship | 5 x North Sea Golden Eye Armed Ship: the first ship beats North Sea Golden Eye Armed Ship 0 % of the time; warship level 2 (55 sailors, hold 360, Voyage 11, rebuilt for 10,500 silver in all) is the first with half; his: level 1 |
| 990402 | The Treasure Fleet's Chart (3/7): The Nightmare Squadrons | 111 | ship | 8 x Ryukyu Nightmare Armed Ship: no warship beats Ryukyu Nightmare Armed Ship (hull 17420) half the time; his: level 10 |
| 35 | Bestow of Forest | 1 | silver | costs 336,000 silver; the start and the line before it gave 1,000 |
| 87 | Marish of Hurricane Island | 1 | silver | costs 12,500,000 silver; the start and the line before it gave 1,000 |
| 93 | Male European-style star | 1 | silver | costs 3,000,000 silver; the start and the line before it gave 1,000 |
| 94 | Female European-style star | 1 | silver | costs 3,000,000 silver; the start and the line before it gave 1,000 |
| 131 | Costume Day | 1 | silver | costs 3,000,000 silver; the start and the line before it gave 1,000 |
| 144 | The Imperial's New Clothes- Secret New Clothes | 1 | silver | costs 50,000,000 silver; the start and the line before it gave 1,000 |
| 148 | The dawn of colony-Profits | 1 | silver | costs 25,000,000 silver; the start and the line before it gave 1,000 |
| 150 | The dawn of colony-colony time | 1 | silver | costs 25,000,000 silver; the start and the line before it gave -24,999,000 |
| 173 | World Expedition | 1 | silver | costs 50,000 silver; the start and the line before it gave 1,000 |
| 429 | Purified Male White Dragon Armor | 1 | silver | costs 10,000,000 silver; the start and the line before it gave 1,000 |
| 430 | Purified Female White Dragon Armor | 1 | silver | costs 10,000,000 silver; the start and the line before it gave 1,000 |
| 432 | Purified Female White Dragon Helmet | 1 | silver | costs 10,000,000 silver; the start and the line before it gave 1,000 |
| 537 | Production of Christmas Candle | 1 | silver | costs 800,000 silver; the start and the line before it gave 1,000 |
| 697 | Help the Refugees | 1 | silver | costs 35,000,000 silver; the start and the line before it gave 1,000 |
| 773 | The Silk Route to Riches 1 | 1 | silver | costs 100,000 silver; the start and the line before it gave 1,000 |
| 80101 | Enrich City Warehouse | 1 | silver | costs 1,200,000 silver; the start and the line before it gave 1,000 |
| 80102 | Ship Equipment | 1 | silver | costs 1,200,000 silver; the start and the line before it gave 1,000 |
| 80301 | Hat Making | 1 | silver | costs 500,000 silver; the start and the line before it gave 1,000 |
| 80702 | Exchange | 1 | silver | costs 57,280 silver; the start and the line before it gave 1,000 |
| 80802 | Sailing Preparation | 1 | silver | costs 1,800,000 silver; the start and the line before it gave 1,000 |
| 81001 | Raw Material Demanded | 1 | silver | costs 240,000 silver; the start and the line before it gave 1,000 |
| 81003 | Reinforcement | 1 | silver | costs 120,000 silver; the start and the line before it gave 1,000 |
| 81201 | Weapon Manufacture | 1 | silver | costs 360,000 silver; the start and the line before it gave 1,000 |
| 81203 | Sailing Preparation | 1 | silver | costs 720,000 silver; the start and the line before it gave 1,000 |
| 81602 | Request from Ares Warrior Alliance | 1 | silver | costs 170,000 silver; the start and the line before it gave 1,000 |
| 81603 | Camp Production | 1 | silver | costs 160,000 silver; the start and the line before it gave 1,000 |
| 81801 | Poor Blacksmith | 1 | silver | costs 180,000 silver; the start and the line before it gave 1,000 |
| 81802 | Tragedy Befallen | 1 | silver | costs 60,000 silver; the start and the line before it gave 1,000 |
| 82201 | Light Western Sword | 1 | silver | costs 36,000 silver; the start and the line before it gave 1,000 |
| 82202 | Level 3 Lumber | 1 | silver | costs 60,000 silver; the start and the line before it gave 1,000 |
| 83302 | Collect Sea Horse Figureheads | 1 | silver | costs 360,000 silver; the start and the line before it gave 1,000 |
| 83303 | Light Broadax | 1 | silver | costs 36,000 silver; the start and the line before it gave 1,000 |
| 83402 | Weapon Purchase | 1 | silver | costs 72,000 silver; the start and the line before it gave 1,000 |
| 83403 | Adventurer Alliance's Requests | 1 | silver | costs 21,250 silver; the start and the line before it gave 1,000 |
| 83602 | Turbulent Situation | 1 | silver | costs 360,000 silver; the start and the line before it gave 1,000 |
| 83701 | Fire Sea Horse Figurehead | 1 | silver | costs 180,000 silver; the start and the line before it gave 1,000 |
| 83801 | Friend's Entrust | 1 | silver | costs 720,000 silver; the start and the line before it gave 1,000 |
| 83803 | Lumber Collecting | 1 | silver | costs 500,000 silver; the start and the line before it gave 1,000 |
| 83901 | Defend the Port | 1 | silver | costs 1,200,000 silver; the start and the line before it gave 1,000 |
| 83902 | Birthday Gift | 1 | silver | costs 200,000 silver; the start and the line before it gave 1,000 |
| 84001 | Guard the Port | 1 | silver | costs 1,200,000 silver; the start and the line before it gave 1,000 |
| 84002 | Sea Falcons | 1 | silver | costs 1,800,000 silver; the start and the line before it gave 1,000 |
| 84301 | Level 6 Lumber | 1 | silver | costs 480,000 silver; the start and the line before it gave 1,000 |
| 84402 | Falcon Figurehead | 1 | silver | costs 900,000 silver; the start and the line before it gave 1,000 |
| 84501 | Successful Merchants | 1 | silver | costs 4,500,000 silver; the start and the line before it gave 1,000 |
| 84502 | Suez Port | 1 | silver | costs 2,520,000 silver; the start and the line before it gave 1,000 |
| 84702 | High-level Figurehead | 1 | silver | costs 1,260,000 silver; the start and the line before it gave 1,000 |
| 84802 | Royal Escort | 1 | silver | costs 342,000 silver; the start and the line before it gave 1,000 |
| 84901 | Fire Mermaid Figurehead | 1 | silver | costs 2,520,000 silver; the start and the line before it gave 1,000 |
| 84902 | War Preparation | 1 | silver | costs 2,520,000 silver; the start and the line before it gave 1,000 |
| 85001 | Mystic Gift | 1 | silver | costs 900,000 silver; the start and the line before it gave 1,000 |
| 85002 | Clothes | 1 | silver | costs 8,250,000 silver; the start and the line before it gave 1,000 |
| 85201 | Guard Homestead | 1 | silver | costs 2,520,000 silver; the start and the line before it gave 1,000 |
| 85601 | Usage of Recovery Potion | 1 | silver | costs 400,000 silver; the start and the line before it gave 1,000 |
| 85602 | Utilization of Ores | 1 | silver | costs 38,400 silver; the start and the line before it gave 1,000 |
| 85701 | Figureheads | 1 | silver | costs 2,118,400 silver; the start and the line before it gave 1,000 |
| 85702 | Capability Test | 1 | silver | costs 1,042,560 silver; the start and the line before it gave 1,000 |
| 85801 | Capability Test | 1 | silver | costs 2,600,000 silver; the start and the line before it gave 1,000 |
| 5390400 | The uproar under the Big Ben (4/8) | 1 | silver | costs 300,000 silver; the start and the line before it gave 1,300 |
| 539 | Production of Christmas Tree | 5 | silver | costs 600,000 silver; the start and the line before it gave 11,000 |
| 540 | Production of Christmas Raft | 6 | silver | costs 1,400,000 silver; the start and the line before it gave 21,000 |
| 218 | Sailor Uniform | 11 | silver | costs 51,000 silver; the start and the line before it gave 1,000 |
| 219 | To make Kukri | 11 | silver | costs 72,000 silver; the start and the line before it gave 1,000 |
| 221 | To make the Dolphin Figurehead | 11 | silver | costs 180,000 silver; the start and the line before it gave 1,000 |
| 70701 | Women and Mirrors | 19 | silver | costs 33,600 silver; the start and the line before it gave 1,000 |
| 240 | Coquilhatville Sailboat | 21 | silver | costs 180,000 silver; the start and the line before it gave 1,000 |
| 33 | Fortune of Land | 1 | skill | Black Gold (made) takes SKILL_MINING 91; nothing before the quest asks for it |
| 35 | Bestow of Forest | 1 | skill | Level 8 Timber (made) takes SKILL_LUMBER 71; nothing before the quest asks for it |
| 35 | Bestow of Forest | 1 | skill | Level 9 Timber (made) takes SKILL_LUMBER 81; nothing before the quest asks for it |
| 35 | Bestow of Forest | 1 | skill | Level 10 Timber (made) takes SKILL_LUMBER 91; nothing before the quest asks for it |
| 36 | Collection of Fish | 1 | skill | Sardine (halieutics in 1022003) takes SKILL_HALIEUTICS 11; nothing before the quest asks for it |
| 36 | Collection of Fish | 1 | skill | Salmon (halieutics in 1008003) takes SKILL_HALIEUTICS 41; nothing before the quest asks for it |
| 39 | Collection of Cloth | 1 | skill | Level 9 Cloth (made) takes SKILL_SEWING 81; nothing before the quest asks for it |
| 39 | Collection of Cloth | 1 | skill | Level 10 Cloth (made) takes SKILL_SEWING 91; nothing before the quest asks for it |
| 97 | Exchange prize (Sardine) | 1 | skill | Sardine (halieutics in 1022003) takes SKILL_HALIEUTICS 11; nothing before the quest asks for it |
| 100 | Exchange prize (Salmon) | 1 | skill | Salmon (halieutics in 1008003) takes SKILL_HALIEUTICS 41; nothing before the quest asks for it |
| 101 | Exchange prize (Ratfish) | 1 | skill | Ratfish (halieutics in 1055003) takes SKILL_HALIEUTICS 51; nothing before the quest asks for it |
| 80103 | Noble Requests | 1 | skill | Light Paladin Sword (made) takes SKILL_MINING 91; nothing before the quest asks for it |
| 80103 | Noble Requests | 1 | skill | Light Paladin Sword (made) takes SKILL_LUMBER 91; nothing before the quest asks for it |
| 80103 | Noble Requests | 1 | skill | Light Vague-Moon Scimitars (made) takes SKILL_MINING 91; nothing before the quest asks for it |
| 80103 | Noble Requests | 1 | skill | Light Vague-Moon Scimitars (made) takes SKILL_LUMBER 91; nothing before the quest asks for it |
| 80103 | Noble Requests | 1 | skill | Accurate Detonator Gun (made) takes SKILL_MINING 91; nothing before the quest asks for it |
| 80103 | Noble Requests | 1 | skill | Accurate Detonator Gun (made) takes SKILL_LUMBER 91; nothing before the quest asks for it |
| 81601 | Warrior's Tragedy | 1 | skill | Secondary Healing Potion (made) takes SKILL_ALCHEMY 32; nothing before the quest asks for it |
| 83501 | Impossible Mission | 1 | skill | Impure Silver Ore (mining in 1041999) takes SKILL_MINING 51; nothing before the quest asks for it |
| 83501 | Impossible Mission | 1 | skill | Secondary Healing Potion (made) takes SKILL_ALCHEMY 32; nothing before the quest asks for it |
| 85701 | Figureheads | 1 | skill | Fire Angel Figurehead (made) takes SKILL_LUMBER 71; nothing before the quest asks for it |
| 85702 | Capability Test | 1 | skill | Light Kryss (made) takes SKILL_MINING 81; nothing before the quest asks for it |
| 85702 | Capability Test | 1 | skill | Light Kryss (made) takes SKILL_LUMBER 81; nothing before the quest asks for it |
| 85702 | Capability Test | 1 | skill | Broad Kryss (made) takes SKILL_MINING 81; nothing before the quest asks for it |
| 85702 | Capability Test | 1 | skill | Broad Kryss (made) takes SKILL_LUMBER 81; nothing before the quest asks for it |
| 85702 | Capability Test | 1 | skill | High-Level Kryss (made) takes SKILL_MINING 81; nothing before the quest asks for it |
| 85702 | Capability Test | 1 | skill | High-Level Kryss (made) takes SKILL_LUMBER 81; nothing before the quest asks for it |
| 539 | Production of Christmas Tree | 5 | skill | Level 8 Timber (made) takes SKILL_LUMBER 71; nothing before the quest asks for it |
| 551 | More Christmas Tree | 9 | skill | Level 8 Timber (made) takes SKILL_LUMBER 71; nothing before the quest asks for it |
| 85302 | Powerful Country | 70 | skill | Light Giant Sword (made) takes SKILL_LUMBER 71; nothing before the quest asks for it |

### hard

| Quest | Name | Level | Check | What |
|---|---|---|---|---|
| 115 | Challenge of sea trade | 1 | repeat | the same task as 114 Challenge of sea trade just before it (Bring: Dye) |
| 100 | Exchange prize (Salmon) | 1 | time | about 4.2 h: 100 Salmon from halieutics in 1008003: 250 min |
| 65501 | Prevent the War | 1 | time | about 3.4 h: 1 Minotaur Head from Minotaur (60 % a kill): 2 min; 1 Anubis's Head from Anubis (30 % a kill): 200 min |
| 80103 | Noble Requests | 1 | time | about 9.9 h: 1 Light Paladin Sword from made: 198 min; 1 Light Vague-Moon Scimitars from made: 198 min; 1 Accurate Detonator Gun from made: 198 min |
| 81204 | High-level Incitantia | 1 | time | about 7.1 h: 120 High-Level Incitantia from made: 423 min |
| 83501 | Impossible Mission | 1 | time | about 7.6 h: 200 Level 6 log from lumber in 1043999: 83 min; 200 Impure Silver Ore from mining in 1041999: 83 min; 200 Secondary Healing Potion from made: 289 min |
| 84304 | Guild Leader's Confusion | 1 | time | about 3.4 h: 40 Purple Gold from made: 205 min |
| 85701 | Figureheads | 1 | time | about 3.4 h: 2 Fire Angel Figurehead from made: 203 min |
| 85702 | Capability Test | 1 | time | about 14.6 h: 2 Light Kryss from made: 292 min; 2 Broad Kryss from made: 292 min; 2 High-Level Kryss from made: 292 min |
| 43 | 20 baskets of sea horses | 41 | time | about 3.4 h: 20 Sea horse from halieutics in 1504003: 207 min |
| 75002 | Trading Exchange | 75 | time | about 4.0 h: 35 Secondary Recovery Potion from made: 238 min |
| 76 | Epochal Renovation Ship IV | 91 | time | about 3.1 h: 50 Level 9 Cloth from made: 93 min; 50 Level 10 Cloth from made: 93 min |

## Routes and marks

From Athens (bounties: from the city of the board), on the client's own atlas and walk grids, from every way into the last scene.

| Kind | stop | hard | note |
|---|---|---|---|
| person | 0 | 0 | 2748 |
| quest person | 0 | 0 | 12 |

| Kind | Id | Name | What | Grade |
|---|---|---|---|---|
