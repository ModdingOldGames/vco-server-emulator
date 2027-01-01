# 0.70 instances, quest journal, colonies, arenas, New World ports

Server gameplay for content only the 0.70 client (Sept 2009) has. Everything is clean-room: client data files
(scene INIs, `Tasks.ini`, `NewTask.idres`, `ebooktask.ini`, `namelist.idres`, `stuffmap.ini`) plus fan and official
pages. Confidence marks as elsewhere: **[client]** read from the 0.70 install, **[fan high/medium/low]**, **[server]** our
own choice where nothing is known.

Code: `src/VoyageCentury.Core/Data/Instances.cs`, `Data/Colonies.cs`, `Sessions/InstanceDirectory.cs`,
`Sessions/ArenaDirectory.cs`, `Sessions/ColonyDirectory.cs`, `Sessions/ClientSession.Content070.cs` (dialogue options),
`World.cs` (monster states per copy), `ClientSession.Quests.cs` (quest engine additions);
`tools/OpenVCO.ContentGen/Generator.Content070.cs` (populations, NPCs, New World, loot) and
`Generator.Journal070.cs` (journal -> quests). Data: `data/game/instances.json`, `data/game/colonies.json` (hand-made,
both clients; scenes a client lacks are ignored) and `data/game/generated` (0.70 only). Tests:
`tests/OpenVCO.Integration.Tests/Content070Tests.cs` (skipped unless `VCO_CLIENT_PATH` is the 0.70 install).

## 1. Instances (per-party copies)

* **Copies.** A copy is a number; `ClientSession.Copy` is 0 in the shared world. `World` keys monster states by
  (monster id, copy), `Others()`/`InScene(scene, copy)` only see the same copy, so two parties on the same floor
  never meet and each fights its own population. Monsters killed in a copy stay dead until it closes [server].
* **Entering** (`InstanceDirectory.Admit`, called by every scene link): from outside, the instance's level rule
  (`Skill` level, else the *profession level* = the vocation level, docs/systems-070.md "Vocation level"), team size, daily
  entries and entry item are checked; the party's live copy (owner = team leader, or the player) is joined, else a new
  one is opened and the entry item is used up. Floors after the first need the party's copy and a dead boss on the floor
  before (the floor's strongest monster [server]); `FloorKeys` floors need a kept key item. GM `/go` into a floor opens
  a personal copy without checks. A character saved inside a floor logs back in at the instance's entry scene.
* **A quest on the first floor** (`InstanceDefinition.FreeFor`, `InstanceCopy.Visit`; coordinator 2026-12-30,
  approved by the owner on 30 December 2026): while quest 787 is open its captain gets into the Rain Forest Relic without
  level 120 and Crystal Stone, into a copy of his own that his team does not share: only the quest's own monsters live in it, and there is no way
  deeper. From level 120 on, with a stone in the bag, the usual rule holds. The ten Small Wildmen of the quest stand as four
  within 56 m of the gate and return in the copy. The way out never asks for the quest.
* **Lifetime and reset**: a copy closes `LifetimeMinutes` after it opened (warning 5 minutes before; players are put out
  at the entry scene) or after `EmptyMinutes` with nobody inside; closing forgets its monster states. Captain Migna
  offers "Reset our party's instance" (only with nobody inside). `LifetimeMinutes` 0 = no time limit (our own dungeons,
  docs/models.md section 11).

| Instance | Entry | Floors | Rule | Sources |
|---|---|---|---|---|
| Hurricane Island | beach 1601002 | 1601020 mine cave, 1601021 lizard cave, 1601022 Cliff valley, 1601023 Ancient grave (needs Prop00018 *Key to grave*), 1601024 Giant Ship, 1601025 Secret Cave | Bare-handed Fighting 91, Prop00017 *Swamp map* (used up), party <= 5, 180 min (was 120; see "Balance check after the HP refit"), reset after 10 min empty | fandom "Hurricane Island Instance" [high]; research sec1 (91-120, party 5) [high]; CJ601020-025 names [client]; lifetime/reset [server] |
| Mayan Instance | Salinas 1603003 | 1602101 Rain Forest Relic, 1602102 Deep Forest, 1602103 Lost World, 1602104 Grave City | profession 120, team 6 | ebooktask [EB040706] (level 120, team) [client]; fandom "Mayan Instance" (35M map in Salinas suburb, three quest floors) [high]; the map item is not identified in the client, so entry is free [deviation] |

### The 0.70 "old copy" instances (Soldier96 rc8 INST-01, 2026-12-17)

The 0.70 e-book's other "new instances" ([EB040701]-[EB040705]: Mallorca, Cretan Labyrinth, Madagascar, Taj Mahal,
Imperial Mausoleum) reuse the 2007 dungeon floors. The 0.70 client calls them "old copies" (namelist oldcopy0001-0030).
Its world chart (ini/window/map2/<scene>.ini) pins a portal for each one, with the instance's daily-quest NPC on the same
spot. The old open entrance (the "Cavern" doors on Mallorca Inland, "Double-axed Labyrinth Entrance", "Enter Imperial
Mausoleum", "Madagascar Cave", "Taj Mahal") stays on the chart as well [high]. The server therefore keeps both:

* **The portal** (generator `Generator.InstancePortals070.cs`) is a door object (model 7000001, the instance gate; every other door, cave and maze floors included, is the ordinary gate 4000190: owner 2026-12-26) at the pin. Its link carries
  `Instance` = the instance key, and only through it does `Admit` open the party's copy, with the entry rules:
  profession level and "team state" per the e-book [high], party <= 5 [server, as Hurricane], 120-minute lifetime and
  10-minute empty reset [server estimate, as the Mayan instance].
* **The old entrance**, and every other way in, leads into the shared open-world floor, as before
  (`InstanceDefinition.SharedFloors`). Floor-to-floor links inside a copy stay in the copy. A playerbot following its
  leader goes into the leader's copy.
* **The quest giver** of the instance's daily "Slay ..." quest ([EB030902]) stands 3 m from the portal pin [pin high,
  offset server]. Sandy, Samaris, Paul, Larry and Juice were "near the scene spawn" [low] before. Sandy is on Mallorca
  Beach: the e-book text says "Mallorca Inland", but the map pin and NewTask.idres say "Mallorca Beach".
* The generated entrances without a map mark, "Madagascar Cave" and "Taj Mahal", moved to their own 0.70 pins
  (IDName00006055, IDName00003336). Before, they stood near the spawn, or on top of the portal.

| Instance | Portal (scene, pin) | First floor | Rule [EB0407xx] | Quest giver |
|---|---|---|---|---|
| Mallorca Instance | Mallorca Beach 1508012 (-28.0, -9.9), oldcopy0001 | 1508018 Mallorca Caves | profession 1+ (0.70: 1-81), team | Sandy (oldcopy0030) |
| Cretan Labyrinth Instance | Crete Inland 1505999 (-104.65, 29.82), oldcopy0002 | 1505005-007 Labyrinth floors | 1+ (0.70: 1-81), team | Samaris (oldcopy0017) |
| Madagascar Instance | Madagascar 1503001 (57.44, -230.78), oldcopy0004 | 1503018 Madagascar Cave | 50+ (0.70: 50-111), team | Paul (oldcopy0019) |
| Taj Mahal Instance | Bombay Suburb 1048999 (-318.49, -174.99), oldcopy0005 | 1048020 Inside Taj Mahal | 50+ (0.70: 50-111), team | Larry (NPC04855, same pin) |
| Imperial Mausoleum | Beijing Suburb 1058999 (-332.03, 189.47), oldcopy0012 | 1058020-021 Mausoleum floors | 80+ (0.70: 80-120), team | Juice (oldcopy0020) |

**BBO "Instance Description" screenshots (rc10).** The owner's 252 shots of BBO's instance window are transcribed in
`data/game/research-070/bbo/instances_bbo_screens.csv`; comparison and sources in docs/research/instances-bbo-screens.md.
They confirm every 0.70 lower entry level (the e-book's levels stay) and fill these gaps:

* **Daily entries**: BBO's "Chances Left" (3 a day for the five old copies and the Mayan instance, 5 for Hurricane Island)
  are recorded only. Owner decision 2026-12-19: no daily limit (`DailyEntries` 0; the mechanism stays for a later limit).
* **Imperial Mausoleum ticket**: the portal takes a Royal Tomb Admission (Prop00254, used up); Juice beside the portal sells
  it for 2,000,000 (research-070 secC #15 [high], fandom [BBO era]).
* **Instance loot**: no instance has an end chest; the loot comes from the monsters and the bosses (the Hurricane vault
  and the Mayan rescue chests are the only chests). The e-book's first loot item, rare gold, was missing from the old
  copies: the floor boss (`InstanceDirectory.BossOf`) of a **team copy** (a team of 2 or more) now drops Rare Gold
  (`FloorBossLoot`: Mallorca and Crete 20 %, Madagascar and Taj Mahal 25 %, Mausoleum 30 % [estimate]); the shared
  open-world floors do not. A **lone captain** gets it too since 2026-12-30 (owner), but only one roll for each instance in a copy's
  lifetime (120 min), at the first floor boss he defeats, whether or not gold falls. The time stands in his save
  (`CharacterRecord.FloorBossLootAt`), so leaving, logging out, resetting or a new copy bring no second roll; a team's roll starts it
  too. A team is two or more on the boss's floor who were in the copy for at least half as long as the longest of them
  (`InstanceDirectory.Companions`); a companion fetched for the last blow does not make one. BBO's instance lists are no longer applied to the old copies, and on
  Hurricane / Mayan ordinary monsters their candidates drop 1 % (was 5 %) and never a prize of 100,000+ silver.
* **Profession outfits** (data/game/outfit-drops.json, 2026-12-24): the handbook lists them for Mallorca, Taj Mahal, the
  Mausoleum and Maya without rates or monsters. Only pieces with a look and stats drop: Mallorca's Vampire Bat 2 % (ordinary
  clothes 25), Giant Lizard 2 % (35), Dragon Lizard 5 % (45), Taj Mahal's Phantom Lord 5 % (ordinary hats 55) [estimate].
  One roll a kill, on the shared floor and in every copy, solo or team; the piece fits the finder's sex, its line is random,
  and it can be traded like the quest ones. Not built, because the articles have no stats or do not exist: ordinary clothes
  55-95, other ordinary hats, the female Sapphire Headdress, everything of 85 and 105+, the outfit designs. The superior
  pieces of the Mausoleum's level stay Verne's rewards (coordinator 2026-12-24).

**Solo entry and the Leave button (rc10, owner decision 2026-12-19).** Every land instance can be entered alone: the
e-book's "team state" (EB040701-EB040706) is not enforced (`TeamRequired` false); a team still shares one copy (owner key =
team leader) and the lowest levels, the tickets and the floor keys stay. The highest levels of 0.70 (81, 81, 111, 111, 120) are not
enforced since 2026-12-29 (owner decision: high captains may come back). On every floor of a land instance copy the HUD
Leave button (the sea battlefield's: `CanLeaveGroup` / `LeaveGroup`, ClientSession.InstanceLeave.cs) takes the player back
outside to the instance's portal (`InstanceDirectory.Leave`), which leaves the copy like leaving the team does; it is greyed
and refused with "You cannot leave during combat." while he was hit within 10 s, auto-attacks or a monster of the floor is
after him [server]. Playerbots that finish grinding on an instance floor take the same button (GrindBehaviour).

**One monster a lone captain cannot beat (2026-12-30).** In every dungeon a captain ten levels above the floor, or at level 120, must win one by
one against its ordinary monsters (`MonsterFollowTests.How_many_at_once_a_captain_can_take_in_every_dungeon`, simulated fights). The one exception
is the Barbarian Champion on Hurricane Island's third floor (1601022): the owner said yes to lowering the HP of seven other kinds there, while the
Champion keeps his for now (240,000 from a guide of 2009, 120,000 in the copy). He may stay because Hurricane Island is a dungeon for teams, and
companions count (owner, 30 December 2026). Whoever goes alone has to go round him. The test prints his
result each time and turns red once he can be beaten alone, so that the exception is taken out again.

Four strong ones of the same floor, one of each, are excepted in the same way (coordinator, 2026-12-30): Cliff valley lion king (101057), Barbarian
gorilla guardian (101058), Cliff Valley gorilla king (101059) and Cliff valley tyrannosaurus king (101060), 62,000 to 63,000 HP in the copy. They
were not among the seven kinds the owner lowered, and the floor is for teams. Every other monster there must still be beaten alone, and a party
of level 120 must beat each of the four (`CliffValleyTests`).

Tests: `InstanceBboScreensTests`, `InstanceSoloLeaveTests`.

**Genoa and the later instances.** The 0.70 client has two Genoa scenes, "Genoa Cave" 1018008 and "Genoa Instance 9"
1018009. No 0.70 portal, e-book page or quest leads into either of them. The cave has a map: our own door in Genoa Suburb and our
company quests use it. Instance 9 has no model in any client, so nothing leads there (since 2027-01-01). The Genoa *naval*
instances and the Seoul and Hurricane runs in Soldier's reference videos are later content (see section 2): the 0.70
client has no scenes for the sea instances. Mallorca is a 0.70 instance (see the table).

### Populations

From the 0.70 namelist [client]: `IDNAME_FightNpc04001-04089` (Hurricane Island) and `FightNpc04269-04335` (Maya). The
floor of each name block follows the CJ601020-025 order and the fan bosses: Rwan's Amulet (Taskmaster Rowan, mine),
Lens' Eye (Lizard man Lens, lizard cave), the Cliff Valley Guardians whose hearts open the grave (3F), Dante (4F, "Dante's
Treasure Chest") [medium]. The ebook's "Hurricane Island" monsters (crocodiles, Ancient Tyrannosaurus Rex) live on the
beach outside the instance [client]. 279 monsters on 11 scenes; floor bosses: Taskmaster Rowan, Lizard man Lens,
Barbarian chieftain Patty, Grave Robber Leader Dante, Peter and Catalina Hoiin, Evil Mage Image, Mayan Clan Leader,
Mayan King, Mayan Pontifex. Models: no 0.70 file links these names to models, so the unnamed 0.70 creature models were
matched by size and id family (crocodiles 3324074/075 are long and low, the T-Rex 3324099 is 21 units long, lions
3324096-098 grow in size) [low]. Levels inside the band (Hurricane 91-120, Maya 120-126), stats (anchored on the
research Minotaur and Guardian Beast; x3 elites, x8 floor bosses), counts [server]. Drops (`resources.json`
`hurricane-*`, `maya-*`): the fan drop list per floor (Rwan's/Lens's/Inhumanity jewellery, Pure Steel, Steel Plate,
Blood/Windstorm/Huge Power/Blaze Stones, Dante's Treasure Chest, Holy Judgment/Sea Spirit/Sea Witch Ore, Rare Gold, the
Puma Whistle) [high: what], chances [server]; Guardian's Heart (propDJ3133) from every Cliff Valley Guardian [server].

NPCs: Captain Migna, Tom, Hell Messenger and Lance on the beach, the Old grave keeper on 3F [client names]; Mayan
Priest/Villager/Soldier inside the Mayan floors (the fan's random quest NPCs; names [server]).

### Floor bosses (0.70 research import, 2026-12-05)

research070.json `Bosses` (research-070 secC/secI; numbers [high] unless marked), applied by `World.TickBosses` /
`World.Summon` / `World.BossDied` and `ClientSession.Bosses.cs`; the monsters carry `Boss` (rule key) and the adds
`SummonedBy` (dormant until summoned, never respawn; instance copies keep their dead anyway):

| Floor | Boss | HP | Mechanics |
| --- | --- | --- | --- |
| 1F 1601020 | Taskmaster Rowan (L100) | 300,000 | - (spot (-12, 34) [medium]) |
| 2F 1601021 | Lizard man Lens (L105) | 310,000 | below 2/3 HP: 10 Sharp claw cave lizards every 30 s (pool of 10 beside him) |
| 3F 1601022 | Barbarian chieftain Patty | formula | a blow on a target below 4,000 HP kills; 3 Barbarian Champions of 240,000 HP every 3 min; one Cliff Valley Guardian a copy |
| 4F 1601023 | Grave Robber Leader Dante | formula | when he falls his skeleton rises (650,000 HP) and the party loses 1,000 defence for 30 s [duration server] |
| 5F 1601024 | Peter / Catalina Hoiin + one Manic Hound | formula | Defeat both captains on the ship to enter the vault. |
| 6F 1601025 | five Treasure Chests | - | The free entrance chest starts a chain of four locked chests on the gold platform (option 607). |
| Maya 1F 1602101 | Evil Mage Image | 790,000 | storm: 20,000 HP/s for 5 s within 12 m of where it began, every 60 s, after a 3 s announced warning; a stun in the warning breaks it [radius, warning, interval, interrupt: server] |
| Maya 2F 1602102 | Mayan Clan Leader (L122) | 1,000,000 | the same storm (silences those it catches for 15 s) + a 40 s sleep on his target when each storm ends; he turns on the next player; damage wakes, Immune and Willpower resist [timing, retarget, resist: server] |
| Maya 3F 1602103 | Mayan King + 2 bonus bosses | formula | dormant until the prisoner rescue ends (below) |
| Maya 4F 1602104 | Mayan Pontifex (L126) | formula | spot (-16, 47) [high] |
| 1602303 | Hydra (FightNpc04339) | formula | on the central platform, drops Belief000026 |

The [Hurricane Island walkthrough](https://pedalada-rs.blogspot.com/2010/08/) describes a five-chest sequence.
The entrance grants the key to chest 1. Opening the correct chest advances the key until chest 4 consumes it.
Using it out of order loses the key. This follows the walkthrough where accounts differ on key loss.
Chest model 4000223 comes from the 0.70 client. Positions are reconstructed from the visible decks and walkable cave floor.

The [2008 Pirate Lair guide](https://hhsj.17173.com/content/2008-09-21/1221990735.shtml) places Harold VII
and his five lieutenants in a separate encounter. Speak to the Hell Messenger on the beach at Bare-handed Fighting 98.
The client names Pirate's Base Camp but lacks playable geometry for it, so a separate copy of the cave hosts this fight.
Hurricane parties see only the vault and Pirate Lair parties cannot open its chests.

Keys and tickets: the Swamp map (Prop00017, 7,500,000, sold by Tom on the beach) opens Hurricane Island; four Guardian's
Hearts (one Guardian a copy) become the Key to grave at the floor-3 NPC (option 606); the Mayan instance takes a Crystal
Stone (Prop00251, 17,500,000 after the Sep 2009 halving, sold by the Mayan Guide in Salinas) and 5 players. Not modelled:
the Elite tickets (Prop00252/253), Imperial Mausoleum copies (no 1602301/302 scene).

### Fighting the floor bosses (balance, 2026-12-05)

The research numbers stay as documented (no boss was weakened); what the research does not give is how a party lives
through them, so the server adds the counters its own fan text implies ([server] where marked):

* **Storm (Maya 1F/2F, 20,000 HP/s for 5 s)**: the boss "gathers power" for 3 s (announced with the radius), then the storm
  breaks round the spot where it began, radius 12 m. Players outside take nothing; a stun landing on the boss during the
  warning (stunning shots, stun procs: `MonsterState.StunnedUntil`) breaks it up. Bosses do not chase (they hit within
  14 m), so the tank can hold one from the 12-14 m ring. 100,000 HP in a storm is more than any character has: standing in
  it is never the answer.
* **Sleep (Clan Leader, 40 s)**: cast on his target when a storm ends, so it runs out before the next warning (60 s
  cycle); he turns on the nearest other player (a second tank holds him). Damage wakes a sleeper; Immune buffs (first-aid
  kits, Holy Defense, cleansing potions) and **Willpower** resist it (Suspend.ini: Willpower "increases the chances of
  resisting skills like coma, dizziness"; chance Willpower / 4 %, max 50 % [server]). Silence: Immune and Willpower too.
* **Dante's curse (-1,000 defence for 30 s)**: **Physique** resists it ("the chance to resist ... attribute reduction"; same
  rule).
* **Execute (Patty, below 4,000 HP)** and the adds stay as documented.

**Character power (progression fix)**: a level-120 character of the server had 100 + 10 x Bare-handed + 10 x profession level
(research [high]) + the gear's AddMaxHP = **5,350 HP** with the best catalogue armour: Patty's 4,000 HP execute covered 75 %
of it. The 0.70 client itself shows the intended scale: its armour carries **item skills** (suspend_goods.ini
"Skill:<title>" -> the Buffs.ini buff of that title: Power/Soul of Black Dragon +2,000 HP each, dragon squama Flying /
Soaraway Dragon +3,000 / +4,000 HP and +200 / +300 defence, Holy armour +300 defence...), which the server never applied.
ContentGen now writes `buffs.json ItemSkills` (506 articles, titles matched exactly or within 2 edits - the client spells
"Drangon") and `ClientSession.ItemSkillEffect` adds the skill's stats while the article is worn. The benchmark party
(`BossBalanceTests`: skills 120, a profession route, the catalogue's best weapon / armour / helmet, no route passives) has
**9,350 HP** (route passives Haleness/Revenge would add 5,500 more), 520-760 defence, hit 275-295.

(Withdrawn 2026-12-28: these figures came from `BossFightSim` while it still let fighters recover hit points during a fight (the server pauses recovery for `CombatRegenPauseSeconds` after every blow) and at the set monster pace of 2,000 ms instead of the live 2,500 ms. Do not use them; the corrected simulation (`RecoverInFight` off) and real server fights of 28 Dec replace them (fight measurement, branch `fight-measure`, `out/small-proof`).)

**Simulation** (`Sessions/BossFightSim.cs`, seeded; numbers of 2026-12-05, before the HP refit - see "Balance check after the HP refit" for the current ones): the server's hit/damage formulas, the floor's boss and adds and the
mechanics above; tank (Empery Guardian, axe), two melee (sword, sabre), a gunner who stuns storms (60 s cooldown, hit roll),
a healer (Instant Heal = Max SP every 5 s, Group Heal a quarter of Max SP every 10 s [amount server]); no potions. Seeds 1-3:
every Hurricane / Mayan floor boss falls with **0 deaths** (Rowan 3:45, Lens 7:15 with ~110 lizards killed, Patty 0:38,
Dante 9:35, Catalina 0:12, Peter 1:05, Evil Mage Image 23:20 (7-12 of 23 storms stunned, 0 storm damage), Clan Leader 35:30
(34 storms, 33 sleeps), Mayan King 1:25, Pontifex 1:25). The long Mayan fights come from the 33 % hit floor against level
120+ dodge ratings [server formula of the 0.70 monster stats].

### Hurricane 2F and 3F bosses, proposal 2026-12-28 (merge after the owner's word)

`instances.json` Hurricane: `BossSummonCount` `hurricane-2f` 6 (Lizard man Lens calls 6 lizards every 30 s below 2/3, was 10 from the
0.70 research text) and `BossHp` Barbarian chieftain Patty 206,000 (owner 2026-12-29; 200,000 from 2026-12-28, raised because axes strike 15 % harder since then, the table below is the measurement with 200,000; before that 360,727: 721,455 later-era reading x `MonsterHpPercent` 50).
Both values are ours. Measured with the corrected `BossFightSim` (no recovery in a fight, live monster pace), 50 seeds a cell, a captain
with 2 or 4 bots of the same level in that level's gear (fight measurement `Hurricane_bosses_mended`, `out/small-proof/bosses50.tsv`):

| Level | Party | Lens today | Lens 6 lizards | Patty today | Patty 200,000 |
|---|---|---|---|---|---|
| 105 | 5 | 0 won | 50 won, 1.2 deaths a fight | 0 | 0 |
| 111 | 5 | 0 | 50 won, 1.0 deaths | 0 | 50 won, 1.4 deaths |
| 120 | 5 | 50 clean | 50 clean | 8 won, 4.6 deaths | 50 clean |
| any | 3 | 0 below 120 | 0 below 120 (120: 0) | 0 | 0 below 120 (120: 50 clean) |

So 111 gear wins with losses and 120 wins cleanly (the owner's rule); a party of three never wins below 120.
`BossBalanceTests.Lens_and_Patty_are_very_hard_in_the_111_gear` turns red with these values: its level-120 characters in 111 gear win
cleanly. Proposed limit, after the owner's word only: the party of a level-111 captain and four level-111 bots in 111 gear clears each
boss in at least 8 of 10 seeds with at least one death in at least 6 of them; the 120 set clears cleanly in at least 8 of 10. The alternatives were
today's values and 4 lizards / 155,000 HP (both bosses clean already at 105 for five).

### Balance check after the HP refit (2026-12-06)

**Withdrawn 2026-12-28:** these figures came from `BossFightSim` while it still let fighters recover hit points during a fight (the server pauses recovery for `CombatRegenPauseSeconds` after every blow) and at the set monster pace of 2,000 ms instead of the live 2,500 ms. Do not use them; the corrected simulation (`RecoverInFight` off) and real server fights of 28 Dec replace them (fight measurement, branch `fight-measure`, `out/small-proof`).

The land monster HP fit (docs/content-sources.md "Land monster HP fit") lifted the Hurricane / Mayan population to the
documented scale (normal ~42-60k, elites ~105-156k, undocumented floor bosses 480-600k; Mayan 3F executioners 13k -> 154k).
Measured with seeded `BossFightSim` runs (`tests/OpenVCO.Integration.Tests/InstanceBalanceTests.cs`, the benchmark party of
`BossBalanceTests`: skills 120, profession routes, best catalogue gear, 9,350 HP, AT 496-546, hit 275-295; no crits, combos,
stunts or potions, so every number is an upper bound):

* **Before the calibration** the party hit the population only 33 % of the time: `Stats070` gave the 0.70 monsters dodge
  20 + 2 x level (260 at level 120) against hit 275-295, i.e. the hit floor. Party DPS ~800: a normal Mayan mob took ~75 s,
  an executioner ~190 s against his 90 s clock (0 of 4 prisoners savable), Dante 18 min, Mayan King / Pontifex 16-17 min,
  Clan Leader 35 min, a full Hurricane clear ~4 h.
* **Calibration** ([estimate], ContentGen `Generator.Content070.cs`):
  1. **Dodge = level x 1.1** for the 0.70 population and the 0.70 quest targets (research land rows of levels 80-100: dodge =
     level .. level + 16, e.g. Golum Knight 98 at level 98). Hit (100 + 3 level), attack, defence and therefore **HP are
     unchanged**: every documented HP stays exact (mineworker 30,000, supervisor 60,000, Rowan, Lens, Mage Image, Clan
     Leader, Dante's skeleton, Barbarian Champions) and the fitted factors (normal x8.61, elite x15.94, boss x29.49) stay.
  2. **Executioners: normal-rank factor at elite stats** (154,571 -> 83,537 HP): they are timed targets (90 s per prisoner,
     the first clock running from the floor's arrival ~150-200 m away), treated like the wave adds, not as floor elites.
  3. **Hurricane copy lifetime 180 min** (`instances.json`, [server]; was 120): 30 minutes a floor like the Mayan 120 for 4.
* **After** (seeds 1-3, every monster of a floor pulled one at a time, 10 s walk per pull, rest to full HP by regeneration
  between pulls, the floor bosses with their mechanics, 0 deaths in all 1,000+ fights):

| Floor | Pulls | Full clear | of which fighting / resting / walking | Normal TTK (party) | Boss |
| --- | --- | --- | --- | --- | --- |
| Hurricane 1F | 38 | 23.0 min | 12.7 / 4.0 / 6.3 | 15 s | Rowan 2:33 |
| Hurricane 2F | 24 | 17.5 min | 11.3 / 2.2 / 4.0 | 17 s | Lens 4:14 (44 lizards) |
| Hurricane 3F | 37 | 25.7 min | 18.2 / 1.3 / 6.2 | 18 s | Patty 5:11 (0 executions) |
| Hurricane 4F | 25 | 23.7 min | 17.9 / 1.6 / 4.2 | 19 s | Dante + skeleton 9:03 |
| Hurricane 5F | 8 | 10.3 min | 7.5 / 1.4 / 1.3 | 21 s | Peter 4:48, Catalina 0:58 |
| Hurricane 6F | 26 | 26.8 min | 17.6 / 4.8 / 4.3 | 22 s | (historical run before separating the Pirate Lair, now a treasure room) |
| **Hurricane** | | **127 min of 180** | | | |
| Maya 1F | 30 | 26.7 min | 18.4 / 3.3 / 5.0 | 24 s | Evil Mage Image 7:15 (7/7 storms stunned) |
| Maya 2F | 27 | 27.7 min | 20.2 / 3.0 / 4.5 | 24 s | Clan Leader 9:08 (9/9 storms stunned, 0 sleeps) |
| Maya 3F | 27 | 27.0 min | 18.1 / 4.4 / 4.5 | 24 s | Mayan King 5:30 |
| Maya 4F | 19 | 18.9 min | 13.5 / 2.3 / 3.2 | 24 s | Pontifex 5:35 |
| **Maya** | | **100 min of 120** | | | |

* **Mayan 3F rescue**: walk from the arrival (13, 188) to the north executioner 40 s + kill 36 s, then clockwise 11 + 36,
  13 + 36, 8 + 36 s: **4 of 4 prisoners saved** on every seed (clock 90 s each).
* **Open world** (solo on-level sword character, skills = the monster's level, the best gear it may wear / gear 10 levels
  behind; median of the band's normal research monsters): levels 5-19 2 / 3 s, 20-39 3 / 3 s, 40-59 4 / 5.7 s, 60-79 6 / 7 s,
  80-100 8 / 10 s (max 22 s); 3 deaths in 660 fights (level 80-100, gear behind). The refit raised the 60-100 bands into
  the 5-20 s guide; below level 40 the pre-fit rule stays (the fit's floor) and a geared character kills in 2-3 s.
* Consequences: with every swing landing, the gunner's stun (60 s cooldown) breaks every storm (60 s cycle), so the Clan
  Leader's sleep (cast when a storm ends) no longer fires against a party with a stunner; a party without one still has to
  leave the 12 m circle. Patty's 240,000 HP champions (first wave at 3:00) rarely matter: she falls at ~5 min.
* Tests: `InstanceBalanceTests` (solo TTK per band in 1.5-25 s with < 10 % deaths; every Hurricane / Mayan floor fully
  cleared within the copy lifetime with 0 deaths; all four prisoners saved), `BossBalanceTests`, `MonsterHpFitTests`.

### Mayan 3F prisoner rescue (research secC #9 [high])

Four Executioners (namelist IDName00006744) stand north, east, south and west of the floor's centre, a Prisoner (qiutu)
beside each. When a party first enters its copy of 1602103 the clock starts: "The executioners raise their axes!"; the
executioners strike clockwise, each giving his prisoner 90 s [server]. An executioner dead by then saves his prisoner and
every player of the copy gets a rescue chest (loot table maya-3f-chest); otherwise the prisoner dies. When all four turns are
over the bonus bosses rise - the Mayan Judge with 2 rescues, the Sun Guard Leader as well with all 4 (which elites, and the
thresholds, are [server]) - and the Mayan King leaves his tomb (dormant until then: `SummonedBy maya-3f-rescue`).
`World.MayanRescue.cs`; test `Gaps070Tests.The_Mayan_3F_rescue_runs_clockwise_and_frees_the_king_and_the_bonus_bosses`.

## 2. Sea instances (re-check)

The 0.70 install has **no scenes for the six sea instances** either: every scene flagged SEA without CITY or ISLAND is an
offshore scene, a prologue sea or the high seas (test `The_0_70_client_has_no_scenes_for_the_later_sea_instances`). The
new SEA scenes are walked places (Hurricane beach and Giant Ship/Secret Cave floors are SEA CITY, the colonies SEA CITY or
SEA ISLAND) and the Sea Battle Arena 1602400. The sea instances therefore stay in their offshore scenes
(docs/sea-combat.md section 5).

## 3. The 0.70 quest journal

`Generator.Journal070.cs` turns every Tasks.ini entry the server could not run into a quest (574 new; with the 23 that
existed, all **597** run; journal id = quest id, so the client shows its own journal text).

* **NewTask.idres** ("task navigation", 347 entries, 175 of them journal quests) [client]: `-N` holds the requirement
  with go-to links `\LAskGoToObj CJsssppp <key>#label\E\#` (scene 1sssppp + NPC or monster key), `-B` the rewards
  ("Profession Exp 400000 Money 100000", `\LShowItem key.ini#name\E\# n`). The last NPC link is the turn-in NPC; NPCs
  that do not exist yet are created at the map's person mark for the key (0.70 `part34` marks) or near the spawn.
* **Objectives** parsed from the text [medium]: kill lists ("10 jackals, 10 Coyotes ... and 1 Wolf Lord", "9 for each")
  -> `Targets`; collect/hand in/buy/exchange lists -> `Requires` (unknown articles registered from the namelist);
  "pay N silver" -> `Fee` (taken on completion); "go to" -> Visit; else a talk/report step. Report-style summaries are read
  too (Dec 2026): "Hand up / hand over / Hnad up 10 Low-level Antidote", "Demand: Stone of Wind", "Bartered 300 'Trade
  Vouchers' for 'Skull Necklace'" (Bring + the named article as reward), "Gained two 'Trade Vouchers' and gave them to",
  "Collect 100 each of A, B and C", "Sent 'a passel of Rum'", "To sell 50 Rosemary", "Gave 100 Silver Coins" (Earn), counts
  written as words; "Exterminate 60 Falcon Armed Ships and 40 Jackal Raiding Ships", "Killed / Capturing ..." become kill
  steps only when the target is a monster, creature or namelist ship class the content knows; a "Requirement: Take ..."
  inventory of which less than half the articles are known stays a talk step (no wrong partial requirement); when the
  first verb of a text yields no known article the next one is tried [medium]. Generator: Kill 92, Bring 189, Earn 11,
  Visit 1, **Talk 281** (was Kill 91, Bring 137, Earn 10, Talk 335; the 281 left are level/profession gates such as
  "Reached Level 63", "Your profession level has to reach 36", "... Complete" chain markers, NPC talks and story steps whose
  articles the client does not name). Test: `Tournament070Tests.The_journal_has_few_talk_only_steps...`. Kill targets the namelist knows but nobody spawned (Black Widow, Syren, ...) get a small pack in the
  quest's go-to scene [low]. Land kill targets of the journal with no monster the server's matcher accepts
  (`QuestNames.Matches` over every placed monster; ship classes are sea encounters): **0** before and after this round
  (ContentGen's own note lists 16 names without an exact namesake, all covered by spellings/aliases or sea classes).
  **Round 4** (Dec 2026, talk-only 281 -> 219; Kill 121, Bring 217, Earn 14, Skill 1): a gate requirement ("Your professon
  level has to reach 40", "Reached Level 60", "... Complete", "Can only be done once a day") or a step with no NPC to talk to
  takes the objective from the story's last instruction sentence ("Go to Sicily Caves to kill ...", "Kill Lizard 15, Cave
  Lizard 15", "... the Pirate Sharp Shooter 15. The Pirate Swordsman 15. ...", "buy 8 Beef the Boss in Oslo Exchange Buy 8
  Amber ...") while the gate stays MinLevel; kill targets must all be known monsters, creatures or sea ship classes
  (Flagships too), articles must resolve (30 kill and 12 bring steps). Also: report lists ("Pure iron, 20."), bare article lists
  ("A Medal of Lion Heart for Nina", "1 Blazingflame Crystal, 1 High Wind Spell, 5 Golds and 1 Turtle Shell"), bare silver
  sums ("3,000,000 Silver Coins." -> Earn), "make ... with 40 shrimp shells and 10,000,000 silver coins" (Bring + Fee),
  "at the cost of 25 Trade Vouchers", "Go to buy: 2 Bananas from Athens, ...", herb/nail namelist articles (IDName00000-2xxx
  that no monster or scene shares), and "increase ... Eloquence to at least level 2" (Skill kind; the experience reward moves
  to SkillRewards). Left as talks: level gates alone, story and NPC talks, unnamed articles ("Evidence of Hunt", "Stone of
  Wind"), named pirate captains (William Dampier, Hilton Lace), unknown monsters (Bullfrogs, Bewitch Mummies), "Get one pound
  of sugar" (handed out). Test: `Journal070Tests`.
  **Round 5** (Dec 2026, talk-only **217 -> 115**, counted over the quests whose Source starts with Tasks.ini; Bring 279,
  Kill 139, Level 32, Earn 14, Skill 2, Visit 1; `Generator.Journal070Objectives.cs`):
  * **Level objectives** (`QuestKind.Level`, 32 steps): a requirement that is only a level - "Reached Level 40", "Your
    class level reached level 55", "Your profession level has reached level 20", "Required Profession Level 28+" (the
    profession level = the vocation level, as MinLevel reads it; MinLevel stays) or "Character skill poins shall reach 300" /
    "the number of your character's abilities should reach 1100" (`Skill` "TOTAL": all skill levels added, no acceptance
    gate) - is done as soon as the level is reached, also when it already is on acceptance; `RefreshStats` reports the
    progress ("...: done. Return for your reward."), the giver hands in. "Reached Level 63 and under Level 70" -> MaxLevel
    69. A gate whose story names a real objective takes that objective instead (round 4 rule, now also for journal
    texts without NewTask navigation). Named skill steps: `Skill` objectives also take stunts ("improve grappling of Sea
    Battle to at least level 1" -> US_HOOK 1).
  * **Articles** the client names under other words [curated, each with its source in the quest's Source]: the May 1st
    "Demand: Stone of Wind" steps take the caption's stone (Wild Stone ... Sunlight Stone, propDJ3001-3012), "Neptune
    Figurehead" = namelist "Poseidon Image", "Stramonium" = the story's Datura, "algae" = Helical algae, "Impure mine" =
    Impure Mineral, treasure map pieces (cbtsp1-5, OceanTreasureMap1), cloth sets, Oil Painting, Silk [low]; "Evidence of
    Hunt" (24 exchange steps) resolved once the namelist reader kept the sections whose header ends in a tab. One article
    no client key names, "Golden Trophy" (141), is a server key OVQ070001 with its name in strings.json and the generic
    quest-article photo 190101.
  * **Obtaining** [server]: quest articles nobody sells, crafts, gathers, loots or hands out (type "Task") drop 25 % per kill
    while their Bring step is open, from the monsters of the step's place (its go-to link's or the giver's place; any land
    monster when that place has none), never more than the step needs (`QuestDefinition.Drops`; 161 steps).
  * **Monsters nobody placed** (17 spawns; models are stand-ins [low]): Small Wildman (787, Rain Forest Relic 1602101,
    caveman body), Reykjavik Monster (794, Reykjavik Suburb, bear body), Imperial's Grave Robber (795, Beijing Suburb, Mayan
    Grave Robber body), Guarding Elftiger (853, Ulleung Suburb, as the text says; the mausoleum's Guardian Elf Tiger counts
    too), Lord of Pharaoh (878, Pyramid Top Level, boss). Names come from the namelist (IDName00006832/6835/6836, 13249,
    5119); the journal's spelling counts the placed monster (`QuestNames`, also "Armored" = "Armoured Sea Serpent", "Guard
    Beast" = Guardian Beast). Earlier rounds' spawns keep their ids (placed in a first pass). All land spawns pass the
    load-time placement rules (docs/spawns.md).
  * **Quest 837** counts all three spiders: "Dead skin Spider 25. Giant Tarantula 5. Poisonous Tarantula. 25." (the stray
    period after the last name dropped it): 25 + 5 + 25 = 55.
  * Parser fixes: "Ghost Bats, 10 of them. and Black Bats 10 of them" counts; a name starting with "A" or "One" kept whole
    ("Armoured Sea Serpents" read as "rmored ..."); "Green Silver" and "Silver bills" are articles (only silver coins are
    fees); "trade for"; exchange rewards with a count or silver ("Exchange 100 Anchovies for 1,000,000 silver coins" ->
    Gold); NPC titles ("Skill Tutor", "Trader") are no articles (3 steps that wanted one are talks again); a "Hand up" list
    of which under half the articles are known stays a talk (433/434).
  * **Left as talks (115)**, why: 35 Main Quests story conversations (1052-1099) and 17 World Expedition stops (talk to the
    expedition NPC of the next port), 10 NPC talks and redemptions (Skill Tutor, Shipyard Boss, Alchemist, Lance, Fortune
    Guard, vouchers by level) - talks in the original too; 12 Mooncake / Mid-Autumn steps ("Collect material to make
    mooncake", letters to Antie Annie: the materials are not named); 18 unnamed or ambiguous article lists (1.9 stunt
    "following materials", May 1st inventories of deft weapons / medicines / armours / monster parts, Purified White
    Dragon armour, "Beluga Figurehead" (three kinds), Favonian Cap voucher, forging/hat modules); 11 sea fights the sea
    content does not model (pirate captains fought on deck: William Dampier, Francis Drake; Spanish armed merchant ships
    and their chief mates; Maltese admirals; "gammy pirate"; the Metal Tooth captain); 12 system acts (team of five,
    escorts, choosing a profession, learning any skill, elk capture, ship level 6, the sugar handed out, novice items
    from another trainer, "... Complete" markers). Tests: `JournalObjectivesTests` (6), `Journal070Tests`.
* **Givers**: the turn-in NPC; chains (Main Quests 1051-1099, the profession line 740-766, Lance, Valentine, Christmas,
  Hydra, Tortue, newbie and costume lines) give the next step automatically (fandom "Quests") [high] and start where
  the last step ended; quests with no NPC go to the **Profession Mentor** of Athens (NewTask's turn-in NPC NPC02474) or
  a category NPC (Mid-Autumn Envoy, Fishing contest judge, Points Exchanger, Leveling Contest Clerk, Guild Manager,
  Tortue's pirate leader) [server].
* **Rules**: "(Level 60)"/"Reached Level 110" -> `MinLevel`, "more than level 21, you can't accept" -> `MaxLevel`
  (profession level); "once every 8 hours" -> `CooldownHours` 8, daily categories 24 [medium]; event categories get
  windows (Christmas 12-15..01-15, Valentine 02-07..02-21, Mid-Autumn 09-01..10-15, Fishing Day 07-01..07-14, April Fool
  04-01..04-03) [server]. Rewards: NewTask `-B` [high], ebook dailies [high], else 500 x level silver and 20000 x level
  profession experience [low]. "Profession Exp" is vocation experience (docs/systems-070.md "Vocation level").
* **Curated** [fan/client]: Hurricane Island -86 kill Taskmaster Rowan for Captain Migna (Lv2 Kiss of the Holy Gun
  manual), -87 Tom's Swamp map for 12,500,000 silver (Tasks.ini; the fandom's 7.5M is later), -118 four Guardian's
  Hearts for the Key to grave, -119 kill Dante (2 flawless diamonds), 90150 (server id) the Hell Messenger's Trinket Map
  for Harold VII [server]; ebook dailies 618-622 (Sandy, Samaris, Paul, Larry, Juice; level window, 8-30M experience,
  1-3 Rare Gold); Mayan dailies 623-625 and 613 (Puma Whistle); the colony line 145-150 (below).

Quest engine additions (`QuestDefinition`): `Targets`, `Fee`, `CooldownHours`, `MinLevel`/`MaxLevel`, `SkillRewards`,
skill "PROFESSION"; ship names match by containment ("Falcon Armed Ship" counts any "... Falcon Armed Ship"); kind `Level`
(Skill "PROFESSION" or "TOTAL"), stunt keys (US_*) in `Skill` steps, `Drops` (articles dropping while a Bring step is open).

## 4. Colonies (guild cities 1701-1704)

Sources: IGG "To Build the Port", "Leveling Rules", "City-Building System Rules" (vc.igg.com, April 2008, via the
Wayback Machine) [high]; `stuffmap.ini` ConsRes* (colony construction materials) [client].

* **Right to found**: the colony line 145-147 (minister: collect Ossesian Skull / Adream Flask / Flawless Jade Staff),
  148 (pay 25,000,000), 149, 150 (pay 25,000,000 + the Trinket Map -> **Cornerstone** propDJ3150, title Discovery
  Captain); 20+ navigation [high]. Colonial Ministers stand in the 15 cities IGG lists (0.70 namelist NPC0ccnn keys, city
  by the key's group digits [medium]); in the server they also give the quests (IGG: "Emperor" for 148-150) [server].
* **Founding** (`ColonyDirectory.Found`): leader of a level-5 guild, quest 150 done, the Cornerstone (used up); one
  colony per guild, one per site; 33 sites by area (Black Sea 6, North Sea 3, North Atlantic 6, South Atlantic 6, East
  Atlantic 2, Asia Pacific 4, India Pacific 4, Australia Pacific 2) [high: counts; names server]. Styles: Village,
  Industrial Town, Military Port, Pirate City [high] -> scene groups 1701-1704 and main index Collection / Industry /
  Military / Commerce [server]. Minister options: "Found a ... colony", "Go to our colony", "Our colony's development".
* **Levels 1-10** (`colonies.json` Levels, all [high]): guild funds 2M x 2^(L-1); timber and refined metal of levels L..L+2
  (100 x L each), Sapphire/Olivine/Obsidian (10 x L), special ores (Truesilver 10 ... Titaniumgold 50), level L+2 cold
  ingots and eaglewood complexes from level 4; cooling times 30 min ... 180 h; development index table (main index 10 ...
  77,186, others 2 ... 19,296). Members pay the fund and deliver materials; leader or vice leader levels up (Construction
  Minister in every colony scene, IGG) and the colony gains a development point. How indices grow is not documented:
  "Colony develop <index> <silver>" buys points at 1,000 silver each [server].
* **Scenes**: a colony is its guild's own copy of its style's scenes; stage scene x001 for level 0 ("Ruined Colonial
  Isle"), x002 levels 1-3, x003 4-6, x004 7-10 [server]. Locked colonies admit guild members only [high].
* Development talents, taxes and sieges: docs/systems-070.md. Not modelled: foreign policy beyond the lock, the client's
  DlgChooseColonieHafenStyle / DlgChooseCityName dialogs (the server uses NPC options).

### Arrival (2026-12-06)
A colony visit (`ColonyDirectory.Visit`) arrives on open ground with headroom (`ClientSession.OpenArrival`,
OpenVCO.Formats `OpenGroundMap`): the colony scenes have no link arrival, and the walk patch's middle vertex (the old
spawn) lies under a hut roof in 1701001 (geometry 11 m above the feet within 6 m), 1702002, 1702004, 1703001/2 ... where the
follow camera sat in the roof (Unity) or in a wall (original 0.70, AUDIT 108). The map samples the walk surface and the
highest visible geometry (all drawn models and camera patches, water / helpers left out) on a 1 m grid; the arrival is
the walkable cell nearest the old spawn with 2 m of level walkable ground around it and nothing within 6 m (down to 3 m
when no cell qualifies) higher than 2.5 m above the feet. All 16 colony scenes have one, 0.6-26 m from the old spawn
(ColonyArrivalTests). Live 2026-12-06: original 0.70 and Unity both arrive in 1701002 at (5.3, 14.4) on open grass with the
camera clear; Unity also gives colony scenes its camera collision (IsCamPatch models, as island landings).
Every NPC of every colony stage can be walked to from that arrival (FindNpcTests walk-up test, 2026-12-23). The Industrial
Town stage 4 (1702004, levels 7-10) Guild Manager stood at its 0.70 map mark (202.6, 301), 245 m off the walk patch and
the map: the mark's y lost its minus sign, and at (202.6, -301) he stands on open ground before a hall's door
(ContentGen `MarkTypos`).

### 0.70 research import (2026-12-05)

* **Talents**: the 32 route items have their true highest levels (Industry: Blueprint R&D 4, the other 11 items 1;
  Trade: Open of Trade 1, Professional Supply of Goods 5, Reduced Tax 2, Inflatable Profits 2, Commercial Financing 2;
  Gathering: the four markets 5; Military: Military Development 4, Cannon Ball Expert 4, the rest 1) and prerequisites
  (research-070 secD_colony_32_talents [high]).
* **Indices**: no silver purchase; deliveries of level 12 colony materials raise them (`ColonyDirectory.IndexOfMaterial`).
* **Two 48-hour rules**: level 0 for 48 h after founding -> the colony vanishes; 48 h of unpaid hourly upkeep
  (5,000 x level [server]) -> it vanishes (`ColonyDirectory.TickUpkeep`, checked every minute).
* **Sieges** last 120 minutes and are fought in the **weekend window** only (research secD #5 [high]: "scheduled weekend
  siege window, typically 2 hours"): a siege declared during Saturday or Sunday 20:00-22:00 runs until 22:00, any other
  declaration waits for the next window (`ColonyDirectory.SiegeWindow`; days `Colony.SiegeDays` [6, 0], the hour 20
  [server: the port sieges' hour]); before it starts the colony is not at war. Founding keeps guild level 5 (IGG) against
  the research's 2-3 (conflict noted).

## 5. Arenas

Land Battle Arena 1602401 and Sea Battle Arena 1602400 [client]. The arena is "a penalty-free PvP area" with daily
matches and rewards (Baidu baike "Voyage Century") [fan medium]; the Arena Manager stands at the Arena Administrator mark in Seville
(0.70 ini/window/map2/1012001.ini, IDName00004989). The Practice Field Administrators use the five port
map2 marks for IDName00005001. Their models are estimates. Their sea practice dialogue uses the shared sea arena
queue [server]. Separate port practice instances are unverified. Server rules [server]: 1-v-1 queues (land, sea); a match is its own copy of the arena
scene, 5 minutes; opponents attack each other without the PK switch, notoriety or safe-scene rules; the blow that would
kill (land) or sink (sea) wins instead; the winner gets 10 arena points and 10,000 silver, the loser 1 point; both are
healed/repaired and come out at the spot they went in from (`ClientSession.ArenaReturn.cs`; kept with the character, so also after
"Return home", a logout or a crash inside; unknown = beside the Arena Manager in Seville). During a match the way out that is
generated for visitors ("To Athens Port") is shut in both arenas: at sea it lay 10 units from the start, asked every ship that
crossed it and took a playerbot that stopped there out of the match. At sea the sides start 140 units apart, bow to bow, the
ships of a side abreast with 35 between them (`SeaStart`); before, 12 and 2 as on land, so hulls lay in each other.
0.70 built a round bay for 1602400, about 1,400 by 1,700 units, with fortress walls all round and temple ruins in the east,
but gives it `FOGTYPE=city`; the ships in its middle are 600 and more from the shore, so only water was seen. The client takes the
fog of the offshore scenes there (`SeaArenaFog`, WeatherProfile.cs) [server/OpenVCO, 2026-12-26]. During the preparation a strike is answered with the
seconds left; 30, 10 and 5 to 1 seconds are called, then "Fight!" [server]. From then to the end of the round
the scene's battle track plays (1012_1 on land, 0.70 scenes/1602401.ini SOUNDATTACK), else its calm one (1002_1); when to switch is our
choice (the audit never saw the original do it). "Arena heroes" lists the ranking. Team matches, named team leaders, the arena windows and **arena cups** (single-elimination
brackets of 2-16 entrants with byes, rounds, a champion; solo and team, land and sea): docs/systems-070.md. Not modelled:
the "European War God" title, a third-place match.

**Owner's decision, 2026-12-25: both of these stay as they are, do not raise them again.** Reason: the game is meant to be
played single player, so two players helping each other to them is no concern ("thats fine, its meant to be single player").

- A player who leaves a match, in the preparation too, hands the other one the win with its 10 arena points and 10,000 silver;
  there is no daily limit.
- Blows on other players in arenas (land, sea, team, Roman) and in duels give fight experience like any other blow on a player.

### 0.70 research import (2026-12-05)

Seville **Honor Arena** = the solo cups: profession level 100, 5,000,000 fee, land Thursday 19:00, sea Sunday 14:00;
matches best of three, 60 s preparation + 300 s a round, time-out to the higher damage. **Glory Arena** modes 1v1, 2v2,
5v5; a defeat gives 0 points; the **team cups are the Glory Arena cups, twice a week** (research: midweek and weekend
evening windows; Wednesday and Saturday 20:00 [server], `ArenaDirectory.NextGloryCup`; was 10 minutes after the first
sign-up). docs/systems-070.md has the details.

**Roman Arena** (research secE #0 [high]; `ArenaDirectory.Roman.cs`): every Friday, Saturday and Sunday 20:00-22:00 the
server opens one shared copy of the Land Battle Arena as a free-for-all: enter with the Arena Manager's option 730 ("Enter
the Roman Arena") or `Arena roman`; everybody inside may attack everybody, without the PK switch, notoriety or item drop; a
knocked-out fighter gets up at a random spot of the arena and keeps fighting; knock-outs are counted (option 731 / `Arena
roman top`). At 22:00 the fighter with most knock-outs becomes **European War God** (a title in `Character.Titles`) and gets
1,000,000 silver [server]; a tie goes to the **lower** sum of the six land combat skills (Bare-handed, Sword, Sabre, Axe, Gun
and Medicine [server: the sixth]). GM `/roman open|close`.

## 6. New World ports

Seward, Cruz, Salinas, Magellan Supply Station (supply stations) and San Francisco, San Diego (cities) [client: ebook
EB040601-606, world map 1000003 marks]. Each gets a **Trader** with the goods the fandom trade-goods list gives it
(4-6 per port; Picea, Reindeer Antlers and King Salmon are not in the 0.70 client) [medium] and so a market entry;
band 6 like Edo/Zhigu/Tortue (their goods are levels 2-12) [server], so shipyards build up to tier 8; stores whose stock
was a copy of Athens' take the stock of the same store in Edo/Zhigu/Tortue [low].

## 7. Gaps

* The elite "Swamp map (vim)", the Mayan 1F stone puzzle, the Imperial Mausoleum's Luoyang Shovel. (The 6th-floor chests
  and the Mayan 3F prisoner rescue are in.)
* Journal kill names now match their monsters by normalised words and a small alias table (Bullfrogs = Bull Frog, Spearman
  Goblins = Goblin Spearman, Bewitch Mummies = Bewitched Mummy, Ghost Shape Bats = Ghost Bat, Syren = Siren, ...;
  `Data/QuestNames.cs`); Hilton Lace stands on the Giant Ship floor [server]. 115 journal steps are still talk/report steps
  (was 335, 281, 217; story conversations, unnamed article lists, sea fights on deck and system acts, section 3).
* 1602201 and The Cave of Flames (1602303) are populated at load [server, low] (docs/systems-070.md).
* Monster models of the 0.70 instances are guesses; all instance numbers are server numbers.

## Playthrough fixes (2026-12-05)
- Colony scenes carry no map name in the client data; the scene state now names them after the colony record (Name and
  CityName = the colony's name, "<guild> Colony" when it has none), so the minimap ribbon reads e.g. "New Argos"
  (`ColonyDirectory.ColonyAt`, `ClientSession.SceneStatePacket`).
- Land monsters placed off the scene's walk grid (rocks, cliffs, walls) are moved at load to the nearest open ground with room
  for their size (clearance 1 m, 2 m over 3 m tall, 3 m over 6 m; creature heights from monsters.json Creatures):
  `ContentFixes.SnapToOpenGround`. The Hurricane Island beach T-Rex (11 m) moved from (-46.9, -315.2) to (-43.2, -296.6).
  Fleeing monsters stop at the last open ground. Test: Content070Tests.Land_monsters_stand_on_open_ground_with_room_for_their_size.
- Monster placement audit (Dec 2026): packs on a town's clear ground (20 m around NPCs and npc / person / building marks,
  12 m around doors, exits and arrival points) or in a town scene move as a whole to open wild ground at load
  (`ContentFixes.KeepOutOfTowns`; 0.70: 45 monsters, e.g. port crabs and turtles, Hurricane beach crocodiles, Cliff valley
  lions, the filled 1602201 / 1602303 packs that stood on the arrival point). Every load-time repair is listed per scene in
  [spawns.md](spawns.md) / [spawns-121.md](spawns-121.md). Test: `SpawnPlacementTests`.
