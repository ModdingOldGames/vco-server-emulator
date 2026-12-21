# BBO deep research: land combat, experience and drops

Source: the tester's BBO live log (BBO-DeepResearch, read-only). **All findings cover data up to research checkpoint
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
| Favoured-skill vocation bonus | gun (favoured by Armed Businessman) fights paid 56-62 % of the 0.70 KillExp in vocation EXP, other weapons 20-42 %; the user's own non-favoured gun 40 %; kill-blow ratio favoured / other 3.0 | 0 % | **+50 %** (`Vocation.FavouredSkillBonusPercent`; 40 % -> 60 %) | medium (one profession) |
| HP recovery | 407 ticks of +1 HP every 3.0 s standing, max HP 130-5,772 alike; 188 ticks every 2.0 s seated | 5 % of max HP / 6 s, x3 seated | **1 HP / 1.5 s** = twice BBO (owner decision 2026-12-21) (`Character.HpRegenerationMilliseconds`) | high |
| SP recovery | 928 ticks of +1 SP every 5.0 s standing, 1,007 ticks every 3.32 s seated | 5 % of max SP / 6 s, x3 seated | **1 SP / 2.5 s** = twice BBO (owner decision) (`Character.SpRegenerationMilliseconds`) | high |
| Sitting | seated = 1.5x standing for both HP and SP; Recovery skill (restore_rank 0-2) made no measurable difference | x 3 | **150 %** (`Character.RestRegenerationPercent`) | high |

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

## Needs owner decision

1. **Player swing speed.** BBO: gun 2.06 s (n=731), sword 1.38 s (215), axe 1.72 s (523), falchion 1.38 s (1,223); ours
   0.7 / 0.7 / 1.0 / 1.5 s (bare hands 0.7 s, not measured). Matching BBO cuts land damage per second by 30-50 % and the
   geared level-120 party then fails the Hurricane / Maya floor bosses (BossBalanceTests, InstanceBalanceTests). Not
   changed. Options: adopt BBO swings and lower instance boss HP, or keep ours.
2. **Weapon skill in attack.** BBO AT = 5 + gear AddAT; the weapon skill adds nothing at skills 1-11 (gun AT 12 at skills
   1-6). BBO damage ~ 0.75 (A - 0.9 D), floor 0.2 A, spread +-6 % of A. Our A = 1 + skill + AddAT over-delivers vs BBO
   blows by 1.5-2x at skills 3-8 (Red Fox, gun skill 6: ours 7.8, BBO 4.46), exact at skill 1. Dropping the skill term
   breaks the level-120 balance. Not changed; a bigger DefenceOffset is the gentler option.
3. **Doubled regen breaks the level-120 boss sims.** The owner's 2x-BBO flat recovery (1 HP / 1.5 s, 1 SP / 2.5 s) is far
   below the old 5 %/6 s for a level-120 body (5,000 HP: 250 HP / 6 s before, 4 now). The healer of the simulated party runs
   dry and BossBalanceTests / InstanceBalanceTests fail (Lizard man Lens, Patty, Mayan Clan Leader...). Options: potions in
   the sim and in play (that is how BBO players sustain), a level-scaled recovery, or easier bosses.
4. **Item drop tables** (small samples, <= 16 kills each; not changed): Red Fox Worn Hide 1/16 (ours 100 %, quest item,
   probably quest-gated); Reindeer Rare young pilose antler 1/8 (ours 60 %); Wild Wolf fang 0/7 (ours 60 %); Goat nothing in
   7 kills but a helmet (ours 5 entries); Bellwether Sheep horn 4/4 (ours 60 %). Agree: Hedgehog Spine 12 in 10, Crab
   Pincers 8 in 6, Turtle Shell 2/2, Jackal fang 2/3, Red Fox L1 Leather 4/16.

## Open questions

- Falchion hit ~100 % on low monsters although the sheet shows 64: another hit rule for falchions? Not changed.
- Bare-handed swing speed: no bare-hand fights logged.
- Deaths: none logged, so no death-penalty data. Aggro radius and leash not measured.
- When vocation EXP is credited inside a fight (per hit or at the kill) is not resolved; we pay at the kill.
- Monster out-of-combat recovery not measured.
