# BBO deep research: land combat, experience and drops

Source: the research character's BBO live log (BBO-DeepResearch, read-only). **All findings outside the section "Checkpoint 20261225T0655Z" cover data up to research checkpoint
20261221T1420Z** (`checkpoints/research-20261221T1420Z.sqlite`, commit 1aecf4a of that folder). Session and event ids
below are rows of that file (views `hits`, `weapon_trials`, `combat_xp`, `combat_revisions`, `land_misses`,
`hp_recovery_ticks`, `sp_recovery_ticks`, `rest_intervals`, `hunting_drops`, `xp_caps`).

Rule: where BBO's numbers are inflated over 0.70 (monster HP x2, monster AT x2, kill EXP x2-3, quest rewards) Reborn keeps
the documented 0.70 values; where a mechanic, formula or rate is observed, Reborn matches BBO.

The research character: WorkType 5 (Armed Businessman), weapon skills 1-11, Bare-handed 1-24, levels of monsters met 1-25.

## Changed

| Finding | Evidence | Old | New | Confidence |
|---|---|---|---|---|
| Lowest hit chance | dodge-240 robe vs level 20-25 monsters (hit ~125): 36 of 721 swings landed (`land_misses` + `hits`, incoming) | 33 % | **5 %** (`Combat.HitFloorPercent`) | medium (one dodge level) |
| Hit rating per weapon | character sheet (`player_stats` facts) at skills 1-11: bare hands / axe 80 + skill, sword 96 + skill, gun 63 + skill. Measured hit rate = rating - dodge: gun 0.636 vs 0.668 predicted (n=978), sword 0.960 vs 0.964 (n=250), axe 0.818 vs 0.774 (n=527) | sword +10, gun -10 | **sword +16, gun -17** (`Combat.HitBonus`) | high (sheet) |
| Dodge comes from the fighting skill | sheet dodge = gear + level of the skill in hand (dress 5 + sword 4 = 9 with Bare-handed at 6-7) | Bare-handed level | **level of the fighting skill used** (`ClientSession.ComputeStats`) | high |
| Fast monsters | swing intervals: Red Fox 1.03 s (n=836), Bellwether 1.03 s (307), Coyote 1.03 s (70); every other land monster 2.06 s | 2.0 s for all | **1.0 s for those three** (`Combat.MonsterAttackMillisecondsByName`) | high |
| Bare-handed share | 98 fights: Bare-handed EXP = 0.78-0.80 of the weapon skill's EXP on every hit and kill | 160 % | **80 %** (`Skills.BareHandedSharePercent`) | high |
| Killing blow | the lethal blow paid exactly the kill EXP, no damage share on top (`combat_xp`, all 9 Turtle updates 756/601/119 and every other kill) | kill EXP + damage share of the last HP | **kill EXP only** (`ClientSession.BlowExperience`) | high |
| Per-hit EXP | floor(damage x KillExp / HP) with BBO's doubled HP and KillExp (2x at level 1, 3x at level 15): the same EXP per damage point in 0.70 units | unchanged | unchanged | high |
| Skill curve | 179 skill caps up to level 24 = 50(L+1)^3 (`xp_caps`) | 50(L+1)^3 | unchanged (confirmed) | high |
| Vocation curve | WorkExpMax at 20 levels (4-29): round(L^3 x 389/13), 17 exact, 3 off by one | 50(L-1)^3 [estimate] | **round(L^3 x 389/13)** (`Vocation.ExperienceToNext`) | high for 4-29, formula beyond |
| Favoured-skill vocation bonus | gun (favoured by Armed Businessman) fights paid 56-62 % of the 0.70 KillExp in vocation EXP, other weapons 20-42 %; the user's own non-favoured gun 40 %; kill-blow ratio favoured / other 3.0 | 0 % | **+50 %** (`Vocation.FavouredSkillBonusPercent`; kills 30 % -> 45 % here, BBO 40 % -> 60 %) | medium (one profession) |
| HP recovery | 407 ticks of +1 HP every 3.0 s standing (311 at max HP 320-612: mean 3.005 s, harmonic mean max HP 396.6), flat even at 5,752-5,772 HP (96 ticks, an HP robe); 188 ticks every 2.0 s seated | 5 % of max HP / 6 s, x3 seated | **the larger of 1 HP / 1.5 s and 0.1678 % of max HP a second** (owner decisions 2026-12-21: twice BBO at the research character's levels, a share of the maximum so high levels stay playable, BBO's doubled flat rate as the floor) (`Character.HpRegenerationMilliseconds` 1500, `HpRegenerationPercentPerSecond` 0.1678) | high (rate), derived (share) |
| SP recovery | 928 ticks of +1 SP every 4.998 s standing, 1,007 ticks every 3.32 s seated; max SP 198-305 (harmonic mean 210.9) | 5 % of max SP / 6 s, x3 seated | **the larger of 1 SP / 2.5 s and 0.1897 % of max SP a second** (`SpRegenerationMilliseconds` 2500, `SpRegenerationPercentPerSecond` 0.1897) | high (rate), derived (share) |
| Sitting | seated = 1.5x standing for both HP and SP (true only for small maxima, see "Checkpoint 20261225T0655Z"); Recovery skill (restore_rank 0-2) made no measurable difference | x 3 | **150 %** of the above (`Character.RestRegenerationPercent`) | high |
| Player swing speed | intervals between two plain swings: gun 2.06 s (n=731), sword 1.38 s (215), axe 1.72 s (523), falchion 1.38 s (1,223); no bare-hand fights | 1.5 / 0.7 / 1.0 / 0.7 s, bare hands 0.7 s | **2.1 / 1.4 / 1.7 / 1.4 s, bare hands 1.4 s** (the light blades) (owner decision) (`Combat.AttackMilliseconds`) | high (bare hands: estimate) |
| Attack | sheet AT = 5 + weapon AddAT at every weapon skill 1-11 (gun AT 12 at skills 1-6) | 1 + skill + AddAT | **2 + AddAT, + 1.1 a skill level above 11** (2 + 109 x 1.1 = 121 = the old value at 120) (`Combat.BaseAttack` 2, `WeaponSkillAttackFromLevel` 11, `WeaponSkillAttackPercent` 110) | high (1-11), fitted (above) |
| Hurricane / Mayan monster HP | consequence of the swing speed (level-120 party damage a second x ~0.56) and the slower recovery (longer rests) | documented 0.70 HP | **50 % of the documented HP on those floors** (`instances.json MonsterHpPercent`; monsters.json keeps the 0.70 numbers). 55 % still overran the copy lifetimes (182 / 124 min) | balance fit |

**Regen derivation.** BBO's rate at the research character's maxima: HP 1 / (3.005 s x 396.6) = 0.0839 % of max a second, SP 1 / (4.998 s x 210.9) =
0.0949 %; doubled 0.1678 % and 0.1897 %. At those maxima the share gives exactly 1 HP / 1.50 s and 1 SP / 2.50 s, the doubled flat
rate, which stays as the floor below the break-even (397 max HP, 211 max SP). A level-120 body of 5,000 HP recovers 50 HP a 6 s
tick (was 250). The econ agent's gathering check (4 SP a stroke, one stroke per 12 s, 1 hour, max SP 100 / 200 / 500) keeps all
300 strokes an hour.

**Early damage check** (our formula A^2 / (A + D + 9), A = 2 + AddAT at skill <= 11, D = the 0.70 monster DF; BBO means, n):
Short Gun (AddAT 7) on a Crab 4.50 (BBO 4.48, n=56), on a Red Fox 4.05 (4.47, n=247); Cutlass (4) on a Pheasant 2.12 (2.02, n=64),
on a Hedgehog 2.40 (2.00, n=63); falchion (5) on a Pheasant 2.72 (2.82, n=65); bare hands 1. A free fit over 1,305 blows of 26
weapon / monster pairs (`land_fit2.py`) prefers base 3 with a defence offset of 19 (mean error 18 % against 19 % for base 2 / offset
15); base 2 with the unchanged offset 9 meets every early target above, so the offset stays.

**Balance simulation.** BossFightSim parties now carry and drink potions as players do: the strongest lasting HP potion (1,500 HP,
x20), the strongest instant one (500 HP, x5, 600 s CoolTime per cooling kind) and the strongest SP potion (600 SP, x20); an
instant below 40 % HP, a lasting HP potion below 80 % when none is working, an SP potion whenever it fits; lasting potions pay 5 a
second (PotionPerSecond). After each pull the party sits (150 %) with the healer healing until everybody has full HP and SP
(the old test added a fixed 5 %-a-tick rest). Results: every floor boss cleared with no deaths, all four Mayan prisoners saved
(33 s a kill against 90 s), Hurricane cleared in 171 of 180 min (50 of 225 potions), Maya in 117 of 120 min (22 of 225). The
margins are thin: before these changes the runs took 127 and 100 min.

Monsters keep the 5 %-of-max permille recovery (not measured). Restore concentration (US_HAND3) still adds 25 %/level on top.

## Unchanged, confirmed

- **Silver per kill** matches the 0.70 ranges exactly: level-1 mobs 20-22, 40-47, 60-70, 122-143, Wolf Lord 267-268,
  Mad Blacksmith 121.
- **Crits**: Critical Stab x2.00 (n=19) = ours (200 %). Rapid Fire x1.40 (n=35) and Lightning Slash x1.33 (n=54) replace
  a swing; ours adds a 50 % extra blow, about the same damage per second. Gun DoubleDamage crits x~2.6 (n=5, low).
- **Incoming damage** is roughly matched by our formula (about 30 % low for level-15 mobs; BBO doubled monster AT).
- **Monster stats vs 0.70**: HP x2, AT x2, hit and dodge the same, DF level-based (6 at lvl 1, 10 at 10-15, 20-24 at 20-25
  vs 0.70's 0-7). Kept 0.70. Mad Blacksmith, Evil Alchemist and Wolf Lord are raised zones in BBO (lvl 20/25 vs our 10/15):
  excluded from fits.

## Owner decisions taken (2026-12-21)

1. Recovery: twice BBO's rate at the research character's levels, as a share of the maximum, with twice BBO's flat rate as the floor (above).
2. Player swing speed: BBO's intervals; Hurricane / Mayan monster HP lowered to 50 % so the level-120 party clears as before.
3. Weapon skill in attack: none at levels 1-11 as in BBO, a scaling term above that keeps level 120 where it was.
   - Follow-up (owner, 2026-12-21 evening): **no passive recovery in a fight.** Standing HP / SP recovery pauses for 8 s
     after the character last dealt or took damage (CharacterRules.CombatRegenPauseSeconds; PvE, PvP and arena alike);
     sitting keeps its 150 % and is still broken by a blow. Without it low-level fights stalled: a Roman Arena prey at
     20 % HP climbed back to full while two bots hit it, since fresh characters land 1-2 HP a blow. Monsters already
     recover only with no target (10 % of their HP every 6 s once they lose their foe), so they are unchanged.
     A 1-HP player now shows 1 % (RatioHP never 0 while alive; arena bots took a 1/130 fighter for knocked out).
   - **Bots carry potions**: before a kill step against a tough monster (aggressive with 100+ HP, or HP near the bot's own)
     or with fewer than 2 potions left, a quest bot buys up to 8 healing potions from the nearest Apothecary at the shop's
     price with at most 25 % of its silver, drinks them under the usual cooldowns, and walks 28 m clear of the monsters
     before it sits down to rest (BotProfessionChainTests, quest 749 Depressed Poet).
   - **Bots fight better prepared** (BotProfessionChain segments): a fleeing bot keeps running until the monster lets
     go (14 m), a bot rests to 90 % before a tough monster, takes up a weapon it can wield (it buys the strongest one its
     learned skills allow, for at most 40 % of its silver, when it has none; 749's Depressed Poet was fought bare-handed),
     sets aside a side quest after three fights in a row lost to its prey with no kill, and sinks pirates with its guns
     for half an hour after a lost deck fight instead of boarding again.
4. **Item drop tables: kept** (samples of 16 kills or fewer). BBO observations for the next research pass, which needs 100+
   kills a monster: Red Fox Worn Hide 1/16 (ours 100 %, a quest item, probably quest-gated); Reindeer Rare young pilose antler
   1/8 (ours 60 %); Wild Wolf fang 0/7 (ours 60 %); Goat nothing in 7 kills but a helmet (ours 5 entries); Bellwether Sheep horn
   4/4 (ours 60 %). Agree: Hedgehog Spine 12 in 10, Crab Pincers 8 in 6, Turtle Shell 2/2, Jackal fang 2/3, Red Fox L1 Leather 4/16.

## Vocation pace on the BBO curve

The BBO curve, round(L³ x 389/13), is steeper than the old 50(L-1)³ up to level 6 and about 0.6 of it above level 7 (reaching
level 20 takes 1,080,222 EXP against 1,462,100).

- **Tutorial quests** (owner decision 2026-12-21: same levels as before): the generator (ContentGen `RescaleTutorialVocation070`)
  walks the prologue, Novice Task, Newbie Guide and Profession Quest chains in order and pays each step's Profession EXP as the
  same share of a level on the new curve as on the old one, never above the 0.70 value. 740-766 now pay 0-76,389 a step
  instead of 50-100,000 (summary.json lists every step); the tutorial ends at vocation 3 / 6 / 8 / 13 / 21 as before.
- **Kills and skill EXP: old pace kept (owner decision 2026-12-21).** BBO pays 40 % of a kill's kill EXP (the user's own
  BBO chat log: Pheasant +132, Hedgehog +77) and the chat-log fit needs skill EXP at 100 %. On the cheaper BBO curve that
  would make levels 1-20 take 0.74 of the old effort, so Reborn pays **KillPercent 30** (was 40; Pheasant +99) and counts
  skill / gathering EXP at **SkillSharePercent 74** (was 100). Kill EXP needed to reach level 20: 3.60 M (old 3.66 M), skill
  EXP 1.46 M (old 1.46 M). The +50 % good-at bonus stays (good-at weapons 45 %, good-at skills 124 %), so a captain on his
  favoured weapon still levels 1.5x faster than on another one, as in BBO. Test:
  `VocationTests.Vocation_levels_1_to_20_by_kills_or_gathering_take_the_old_effort` (within 10 %). The tutorial rescale above
  counts the quests' skill EXP at the new 74 %, so its Profession EXP rose slightly (740 pays its 0.70 50 again).

## Open questions

- Falchion hit ~100 % on low monsters although the sheet shows 64: another hit rule for falchions? Not changed.
- Bare-handed swing speed: no bare-hand fights logged.
- Aggro radius and leash not measured. Deaths: see "Checkpoint 20261225T0655Z".
- When vocation EXP is credited inside a fight (per hit or at the kill) is not resolved; we pay at the kill.
- Monster out-of-combat recovery not measured.

## Checkpoint 20261225T0655Z

New data: sessions 255-805 of the main character (`research-20261225T0655Z.sqlite`; the previous checkpoint ended at 254). The second
character (Athens, 221 sessions) has no land fight and no hunt, so it adds nothing here. Nothing in the game was changed in this
step; the three naming errors below were fixed afterwards ("Fixes and calculations" at the end). Tables: `data/game/research-070/bbo/bbo_live_land_monsters_1225.csv`, `bbo_live_land_loot_1225.csv` (all kills of both
checkpoints), `bbo_live_dungeon_density_1225.csv`.

Read every figure with these limits: one character; its attack rose from 74 to about 500 and its dodge to about 480 through BBO-era
gear; almost all blows were struck with a gun; Crete Inland, London and Thassos have hardly any named monster sightings.

### Errors on our side

| Finding | Ours | BBO / 0.70 evidence | Certainty |
|---|---|---|---|
| Trophy of the Skeletal Swordsman (maze floor 3) | drops IDName00001005, the trophy of the **Skeleton** Swordsman (floor 1 elite). Both items have the same English name. IDName00001010 was in no drop table; its only source was the specimen roll (8 % a kill until the captain owns one, `ClientSession.Survey.DiscoverCreature`). The Skeleton Swordsman drops the Dry Skeleton's trophy (IDName00001004) and not its own | finding_animal.ini order (discoveries 1000041 and 1000046); BBO: IDName00001010 in 3 of 20 Skeletal Swordsman kills | high (Skeletal Swordsman); medium (Skeleton Swordsman: 0 trophies in 10 BBO kills) |
| Madagascar tiger names | "Spotted Tiger" has HP 2,645, AT 115, hit 225, dodge 85; "Striped Tiger" has 2,260 / 133 / 194 / 74 | BBO has them the other way round: IDName00002236 Striped 115 / 31 / 225 / 85 (53 sightings), IDName00002238 Spotted 38 / 194 / 74 (47). The 2005 Chinese table agrees (纹虎, striped, has the first row; 花斑虎, spotted, the second). Only the 2009 English wiki has our order. The hides are swapped with the names | medium-high |
| Viking names | the saber row (HP 1,630, AT 93) is "Viking Gunner", the ranged row (1,380 / 92) "Viking Axeman" | BBO: the AT 186 monster is the axeman and strikes every 1.03 s; the AT 184 one is ranged. 0.70 itself only has the name Viking | medium |

### Fight rules

| Rule | BBO | Sample | Ours |
|---|---|---|---|
| Fast monsters | **the 2005 weapon class decides.** All 8 saber-class (刀) kinds met strike every 1.03 s, and so do the three known before (Red Fox, Bellwether, Coyote). No sword, axe or ranged kind does (2.06 s). Bosses vary: Skeletal Knight, Caveman Sorcerer, Caveman Chieftain and Minotaur 1.03 s; Pirate King, Skeleton Swordsman, Black Spider and Wardenry 2.06 s | 31-6,330 intervals a kind | 1.0 s for the three only, else 2.0 s |
| Highest hit chance | rating minus dodge of about 300 still misses: 96.1 % land | 1,771 hits, 71 misses | up to 100 % |
| Lowest hit chance | far above 5 % when the monster's level is far above the player's vocation level (41-46): maze level 47-63 5-16 %, Goree 65 8-21 %, tigers 74 27-48 %, cave 77 30-33 %, Chieftain 97 11 of 15. A level term is likely; its formula is not known | `landed_on_player` / `missed_player` | 5 % |
| Parry chance | Ward rating 225: 72 %, the same against every monster level; rating 0: never | 2,262 of 3,134 landed blows | rating read as percent, at most 50 % |
| Parried blow | leaves about **69.4 %** of the damage, rounded down, at least 1 (868 to 602, 1,049 to 728, 23 to 15, 8 to 5) | 2,262 pairs | leaves 50 %, the 0.70 value (value ledger): kept |
| Axe Block | rank 1: 9.3 % | 26 of 279 | not compared |
| Rapid Fire, Lightning Slash, Critical Stab | rank 1 about 11.1 % of blows, rank 2 19.5 %; ranks 3 and up not measured | 362 of 3,247; 16 of 82 | 3 % a rank |
| Rapid Fire damage | x1.49 of a plain blow, replaces it | 170 | an extra 50 % blow: the same damage |
| Criticals | sheet rating = percent (3: 3.7 %); x2.76 | 65 of 1,768; 54 | x2.00 |
| Damage | 0.9 A^2 / (A + 2D) x (1 + damage bonus) fits with 2.5 % error at A 480-523 and about 10 % at A 9-74 (offset 10). A^2 / (A + D + 9) is 16 % and 53 % off | 3,290 blows in 82 groups | A^2 / (A + D + 9); the other form is our unused `Woniu2012` option |

Parry in total: BBO 72 % x 30.6 % = 22 % less damage at rating 225, ours at the cap 50 % x 50 % = 25 %. The difference cancels out.

**Poison.** 125 notices, all on the player. The Poisonous Tarantula poisons with almost every landed blow (111 notices, 113 landed
blows): 3 HP a second for 2 s. Minotaur (2) and Skeletal Archer (1): 6 for 4 s. Caveman Chieftain (8 of 11 landed blows), Champion (1),
Warrior (1): 8 for 6 s. Poisonous Scorpion: none in 50 landed blows. The strengths 3 / 6 / 8 are the poison levels of the 2005 table.
Ours: 15 % for every poisoner, and always the same poison, whatever the monster's level: 20 HP every 5 s for 60 s, 240 HP in all (the 0.70
text of the effect ZhongDu1; the client does not say which monsters cast it). So one poisoning costs 40 times BBO's at the tarantula.

### Monsters

* **HP is exactly 2x 0.70 at levels 44-53 too** (Crete pirates, all maze kinds, Abdallah), and within 2 % in the Madagascar Cave for
  Warrior, Champion and Hero. AT is 2x, hit and dodge are the same.
* Raised by other amounts (recorded only): Vikings x1.4-1.5, Goree x4.0-4.8, Wardenry x3.7, tigers +1,200, Sorcerer x1.47, Chieftain x1.47,
  Tomb Raider Swordsman 2,880 against 190.
* BBO elites stand 10 levels above their floor (Pirate King 54, Skeleton Swordsman 57, Black Spider 60, Skeletal Knight 63, Minotaur 73,
  Wardenry 75, Sorcerer 87, Chieftain 97). Ours keep the 2005 level.
* **Numbers** (most seen in one visit / ours): maze floor 1 28 scorpions, 20 Dry, 11 Single Arm, 5 Skeleton Swordsmen (ours 4 / 4 / 4 / 1);
  floor 2 20 / 14 / 18 and 5 Black Spiders; floor 3 26 Archers, 20 Swordsmen, 12 Axemen, 10 Knights; cave 37 Heroes, 36 Warriors,
  34 Champions, 6 Sorcerers; Goree 28 / 16 / 18 and 5 Wardenries. Object ids are used again, so respawns can be counted twice: read these as upper
  limits. Ours has about 4 of each kind and 1 elite. Madagascar's open island is the other way: BBO 2-8 of each tiger.
* **Respawn**: single observations only (Minotaur about 58 s, Abdallah about 75 s; ours 60-180 s and 30 s). A new monster of the same kind
  within 6 m of a kill came after 12-92 s in 20 cases, 478-484 s in 2; too few, and a neighbour walking up looks the same.
* **Models**: BBO draws the Crete pirates, wolves, spiders, cavemen, tigers and Goree guards with other models than ours (ids in the
  region table and in `docs/research/bbo-atlas-spawns.md`). Kept: no 0.70 source names them.

### Kill EXP and loot

* Kill EXP does not shrink with the level gap: a level-1 hare paid the full amount at vocation 41-43 (51 kills). BBO pays 2x or 3x ours
  at levels 1-54, exactly 3x for the Crete and maze elites, which confirms our table. Raised by other amounts: Vikings, Goree, tigers, cave,
  Minotaur.
* Vocation share of a hit's skill EXP: 15.0 % for the favoured gun, 5.0 % for other weapons (ratio 3.0, as measured before).
* Silver matches our ranges up to level 53. BBO pays more for elites (Skeleton Swordsman 3,347-4,116 against 1,058-1,235, Minotaur 4,314,
  Chieftain 10,926, Wardenry 13,592).
* No sign of a loot cut-off at level gaps of 28-45.
* **Item rates are far below ours.** One monster still has at most 65 kills, below the 100 the owner asked for, but the groups pass it:

| Group | BBO | Ours |
|---|---|---|
| A monster's own trophy (heads, webs, fangs, ears; 17 kinds) | 60 of 331 kills, 18 % | 30-60 % |
| Leather (9 kinds) | 22 of 182, 12 % | 30 % |
| Spun Gold (4 spiders) | 6 of 94, 6 % | 30-60 % |
| Hare: Rabbit hair | 7 of 65, 11 % | 100 % |
| Red Fox: Worn Hide | 1 of 27 | 100 % |
| Hedgehog Spine, Turtle Shell | 18 of 18, 7 of 7 | 100 % |
| Crab Pincers | 8 of 11 kills, every one of the 8 parcels seen | 100 % |

### Rest, potions, death

* **Sitting is not a fixed 1.5x of standing** (correction of the table above). Seated recovery is the larger of 1 point and 0.5 % of the maximum,
  every 2.0 s for HP and every 3.33 s for SP: 56 HP a tick at 11,308-11,348 maximum HP (about 149 ticks), 1 HP at 320-380 (198), 2 SP
  at 408 (308), 1 SP at 193-400 (1,332). Standing stays 1 HP per 3.0 s even at 11,378 maximum HP (about 2,700 ticks). So 1.5x holds
  only for small maxima. Ours seated: 0.2517 % of HP a second (BBO 0.25 %) and 0.2846 % of SP (BBO 0.15 %). A missed attack breaks the rest too.
* Low-Level Recovery Potion: 11 x 6 SP in 10.7 s.
* Death: one on land (event 856557) and two sinkings (313975, 1210504). Revived with exactly half of the maximum HP; no silver, EXP,
  reputation or land items lost. The sinkings cost cargo and fitted armour. Ours: full HP and 3 % reputation lost (17173, a period source).
* Leaving the Madagascar Cave, Crete Inland or Goree is refused until 10 s after the last blow.

### Pets (one tamed Red Fox)

| | BBO | Ours |
|---|---|---|
| Capture | 62.9 s, 1 of 1 | 60 s, 80 % |
| Start: satiation / health / loyalty | 50 / 60 / 30 | 80 / 100 / 60 |
| Level 1 | HP 53, AT 7, DF 3, hit 70, dodge 1 | HP 120, AT 8, DF 4, hit 80, dodge 10 |
| Level 2 | HP 84, AT 10, DF 5, hit 72, dodge 3 | HP +40 to 52 |
| EXP to the next level | 18, then 30 | the same (level x 12 + 6) |
| Satiation | -1 every 62-64 s | -1 a minute |
| Level up | loyalty +10, full HP | loyalty +10 |
| Bait and food for the Red Fox | 100,000 silver | 10 silver |

### Still open

Aggro range (3 usable cases), respawn times, monster recovery out of a fight, ranks 3 and up of the passive skills, the level term
of the hit chance, parry at other ratings.

### Fixes and calculations (branch land-fixes-1225)

**Fixed in the content generator** (`Generator.MonsterNames070.cs`):

* Skeleton Swordsman drops IDName00001005 (was IDName00001004), Skeletal Swordsman IDName00001010 (was IDName00001005), both still 60 %.
  IDName00001010 is a monster part like its neighbours (price 75; it was a catalogue proof of 500). The Almanac 1.09 names the Dry
  Skeleton's head for every skeleton of the maze; the other four already dropped their own.
* Striped Tiger 2,645 HP / 115 / 31 / 225 / 85, Spotted Tiger 2,260 / 133 / 38 / 194 / 74. Places and numbers stay, the names, hides and
  treasure guardians follow. Sources: 17173 2005, Snail 2008, BBO.
* Viking Axeman 1,630 HP / 93 / 24 / 149 / 62 with model 3205049, Viking Gunner 1,380 / 92 / 26 / 177 / 62 with 3205050 (the models as in BBO). Second source beside BBO: the weapon class of the
  2005 table (gaps3_land_monster_hp #82 刀, #83 远), which is right for the two Tomb Raiders whose Chinese names say axe and musket.

* Dry Mummy 225 HP / 23 / 6 / 146 / 31, Bewitched Mummy 190 / 27 / 7 / 124 / 29 (they had each other's). Sources: 17173 2005 (干枯木乃伊,
  摄魂木乃伊), Snail 2008, a player's test of 2007 (dry: 23, melee; bewitched: 27, ranged), BBO's Dry Mummy (hit 146, dodge 31). The stats
  moved, not the names: our Dry Mummies stand where BBO has them.
* Wrong trophies, by the catalogue's own order and names (finding_animal.ini): Fox Spirit 1046 and Fox Devil 1047 (were swapped),
  guardian Bewitched Mummies 0982 (had 0980), Gorilla 1026 (had King Kong's 1027), Animated Buddha Guard 1044 (had the Stone Buddha's 1042);
  Giant Lord, Yellow and Green Stone Golem only their own (also dropped the Giant's 1017).
* Trophies nobody dropped, now at the neighbours' 60 % (ours; foxes 30 %): Cannibal Champion 0990, Cannibal Hero 0992, Ghost Bat 0993, Rhinoceros
  1024, Siren 1037, Siren Queen 1038, Animated Bronze Buddha 1043, Original Fox Devil 1049, Scimitar Golum 1050. The mere catalogue proofs
  among them (320-2,000 silver) take the price of their neighbours (51-123).
* The 8 % proof roll and the spoils of one kill no longer give two of the same trophy.

Original trophy rate: 5 % for one discovery article a monster (17173 2005, all rows). An earlier report on these rates said that no period
source was known; that was wrong.

**What is left** stands in docs/backlog.md.

**Owner's decision 2026-12-25: not taken over.** These four stay as they are; propose them again only with new reasons.

* Attack speed: saber-class monsters keep 2.0 s (BBO 1.03 s). Sword XP an hour -38 % at level 20, -41 % at 44; gun wins at 44: 99 % to 21 %.
* Drop rates: trophies stay 60 / 30 % (BBO 18 %), leather 60 / 30 % (BBO 12 %). Quest 63701 17 to 56 kills, quest 123 83 to 417 kills.
* Poison: stays 15 % a blow and 240 HP (BBO's tarantula 98 % and 6 HP). Tarantula, sword: 142 HP of poison a kill, with BBO's chance 193.
* Monsters in the mazes: stayed 4 of each ordinary kind (BBO 11-28) until the owner's decision of 2026-12-26 for more of them with a longer
  respawn (docs/content-sources.md, "Fuller dungeons and suburbs"). With 8 and the old respawn a party of five gains 14-42 % an hour, a lone captain nothing.

**Calculations** with our formulas: skill, Bare-handed Fighting and shop gear at the monster's level, no profession, stunts, critical hits
or pets; 8 s between two fights; rest seated to full when a fight could be lost; potions of 150 HP below level 30, else 500 HP.
A shop-geared captain without a profession cannot hunt alone from about level 77 (gun: 62) as the game is now.

Fast monsters, sword, no potions (share of the HP lost per kill; weapon XP an hour):

| Monster (level) | now, 2.0 s | 1.0 s, blows x0.625 (+25 %) | 1.0 s, blows x0.75 (+50 %) | 1.0 s, full blows (BBO) |
|---|---|---|---|---|
| Killer Bee (20) | 12 %; 166,000 | 13 %; 151,000 | 16 %; 132,000 | 22 %; 103,000 |
| Toad (23) | 9 %; 277,000 | 11 %; 256,000 | 13 %; 223,000 | 18 %; 177,000 |
| Tomb Raider Axeman (26) | 12 %; 271,000 | 14 %; 242,000 | 17 %; 206,000 | 22 %; 170,000 |
| Brown Bear (32) | 12 %; 405,000 | 15 %; 354,000 | 17 %; 319,000 | 23 %; 253,000 |
| Pirate Saberer (44) | 23 %; 407,000 | 27 %; 357,000 | 32 %; 308,000 | 43 %; 239,000 |
| Skeletal Axeman (53) | 30 %; 455,000 | 36 %; 390,000 | 43 %; 337,000 | 57 %; 260,000 |
| Viking Axeman (62) | 48 %; 396,000 | 59 %; 335,000 | 71 %; 285,000 | 90 %, 24 % of fights lost; 202,000 |

Poison, sword captain (HP lost to poison per kill beside the blows; kills an hour):

| Monster (level) | blows | now, 15 % x 240 HP | BBO's 98 % with our poison | BBO's 98 % with BBO's poison |
|---|---|---|---|---|
| Poison Stinger (20) | 28 | 102; 24 | 173; 16 | 21; 52 |
| Poisonous Frog (23) | 30 | 88; 28 | 131; 21 | 19; 56 |
| Poisonous Tarantula (50) | 183 | 142; 19 | 193; 16 | 47; 25 |

The 98 % is measured at the tarantula only; BBO's seconds for the other two kinds are not known (2 s taken).

Drop rates, quests: kills needed on average with our rates and with BBO's (trophies 18 %, leather 12 %). A discovery trophy that a task
lists under `Requires` has a further 35 % roll; tasks with a single `Item` do not get it.

| Quest | asks for | now | BBO's rates |
|---|---|---|---|
| 123 | 50 Level 10 Leather | 83 | 417 |
| 124 | 30 Level 10 Leather | 50 | 250 |
| 74503 | 20 Dry Skeleton trophies + 20 scorpion tails | 27 + 67 | 43 + 111 |
| 63701 | 10 Wild Wolf trophies | 17 | 56 |
| 63203 | 5 wool (2 of 17 kills in BBO) | 17 | 42 |
| 74701 | 10 toad + 5 stinger trophies | 20 | 32 |
| 63304 | 5 stinger trophies | 8 | 28 |
| 62403 | 5 Worn Hides (at 18 %; BBO 1 of 27) | 5 | 28 (135) |
| 62601 | 3 rabbit hair (11 %) | 3 | 27 |

Dungeon numbers, 8 instead of 4 of each ordinary kind: a lone captain gains nothing beyond the noise (rest limits him: maze floor 1,
sword at level 47, 371,000 weapon XP and 15,400 silver an hour either way); a party of five that need not rest gains about 29 % on maze
floor 1, 14 % on floor 2 and 42 % on floor 3 (XP and silver alike). More attackers at once were not simulated.
