# BBO deep research: land combat, experience and drops

Source: the tester's BBO live log (the field research log, read-only). **All findings cover data up to research checkpoint
20261221T1420Z** (`checkpoints/research-20261221T1420Z.sqlite`, commit 1aecf4a of that folder). Session and event ids
below are rows of that file (views `hits`, `weapon_trials`, `combat_xp`, `combat_revisions`, `land_misses`,
`hp_recovery_ticks`, `sp_recovery_ticks`, `rest_intervals`, `hunting_drops`, `xp_caps`).

Rule: where BBO's numbers are inflated over 0.70 (monster HP x2, monster AT x2, kill EXP x2-3, quest rewards) Reborn keeps
the documented 0.70 values; where a mechanic, formula or rate is observed, Reborn matches BBO.

The tester: WorkType 5 (Armed Businessman), weapon skills 1-11, Bare-handed 1-24, levels of monsters met 1-25.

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
| HP recovery | 407 ticks of +1 HP every 3.0 s standing (311 at max HP 320-612: mean 3.005 s, harmonic mean max HP 396.6), flat even at 5,752-5,772 HP (96 ticks, an HP robe); 188 ticks every 2.0 s seated | 5 % of max HP / 6 s, x3 seated | **the larger of 1 HP / 1.5 s and 0.1678 % of max HP a second** (owner decisions 2026-12-21: twice BBO at the tester's levels, a share of the maximum so high levels stay playable, BBO's doubled flat rate as the floor) (`Character.HpRegenerationMilliseconds` 1500, `HpRegenerationPercentPerSecond` 0.1678) | high (rate), derived (share) |
| SP recovery | 928 ticks of +1 SP every 4.998 s standing, 1,007 ticks every 3.32 s seated; max SP 198-305 (harmonic mean 210.9) | 5 % of max SP / 6 s, x3 seated | **the larger of 1 SP / 2.5 s and 0.1897 % of max SP a second** (`SpRegenerationMilliseconds` 2500, `SpRegenerationPercentPerSecond` 0.1897) | high (rate), derived (share) |
| Sitting | seated = 1.5x standing for both HP and SP; Recovery skill (restore_rank 0-2) made no measurable difference | x 3 | **150 %** of the above (`Character.RestRegenerationPercent`) | high |
| Player swing speed | intervals between two plain swings: gun 2.06 s (n=731), sword 1.38 s (215), axe 1.72 s (523), falchion 1.38 s (1,223); no bare-hand fights | 1.5 / 0.7 / 1.0 / 0.7 s, bare hands 0.7 s | **2.1 / 1.4 / 1.7 / 1.4 s, bare hands 1.4 s** (the light blades) (owner decision) (`Combat.AttackMilliseconds`) | high (bare hands: estimate) |
| Attack | sheet AT = 5 + weapon AddAT at every weapon skill 1-11 (gun AT 12 at skills 1-6) | 1 + skill + AddAT | **2 + AddAT, + 1.1 a skill level above 11** (2 + 109 x 1.1 = 121 = the old value at 120) (`Combat.BaseAttack` 2, `WeaponSkillAttackFromLevel` 11, `WeaponSkillAttackPercent` 110) | high (1-11), fitted (above) |
| Hurricane / Mayan monster HP | consequence of the swing speed (level-120 party damage a second x ~0.56) and the slower recovery (longer rests) | documented 0.70 HP | **50 % of the documented HP on those floors** (`instances.json MonsterHpPercent`; monsters.json keeps the 0.70 numbers). 55 % still overran the copy lifetimes (182 / 124 min) | balance fit |

**Regen derivation.** BBO's rate at the tester's maxima: HP 1 / (3.005 s x 396.6) = 0.0839 % of max a second, SP 1 / (4.998 s x 210.9) =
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

1. Recovery: twice BBO's rate at the tester's levels, as a share of the maximum, with twice BBO's flat rate as the floor (above).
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
- Deaths: none logged, so no death-penalty data. Aggro radius and leash not measured.
- When vocation EXP is credited inside a fight (per hit or at the kill) is not resolved; we pay at the kill.
- Monster out-of-combat recovery not measured.
