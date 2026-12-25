# OpenVCO XP gap analysis (part 3): time-to-level per band

2026-12-22. Read-only analysis of `vco-server-emulator` (branch openvco). Every rate below is a **model estimate** built
from the server's own rules and data; nothing was measured in play. Raw numbers: `xp-gaps.csv` next to this file.

## 1. Rules used (with sources)

| Item | Value | Source |
|---|---|---|
| Vocation curve | ExperienceToNext table = round(L^3 x 389/13); 1 -> 120 = 1525.5M | data/game/rules.json Vocation; src/VoyageCentury.Core/Data/VocationRules.cs |
| Vocation from a kill | 30 % of KillExp (45 % with the profession's favoured weapon) | VocationRules.KillShare |
| Vocation from skill EXP | 74 % of every skill point gained (124 % for favoured skills); **not** fight EXP; **nothing once the skill is capped** (31 unpromoted, 120 promoted) | ClientSession.Vocation.cs ShareSkillExperience, ClientSession.Skills.cs GainSkillExperience |
| Skill / ship-attribute curve | 50 (L+1)^3 per level (Sea Battle, Navigation, Military Equipment, Maneuverability, gathering) | GameRules.cs SkillRules.ExperienceToNext; ShipRebuildRules.GainExperience |
| Land damage | A^2/(A+D+9), A = 2 + weapon AddAT + 1.1 x (skill-11); hit = 80 + skill - dodge (floor 5 %); swing falchion 1.4 s, axe 1.7 s; 8 s overhead a kill | rules.json Combat; ActivitySimulator.Fight / KillOverheadSeconds; docs/research/bbo-deep/land.md |
| Rest | sitting regen 1.5 x max(1 HP/1.5 s, 0.1678 % max HP/s), no regen in combat | rules.json Character |
| Sea EXP | 5 a point of hull+sail damage + 50 % of hull at the sinking, x rank ExperiencePercent; per-fight EXP and seconds per rank from the SeaBattleSim table | docs/research/pirate-ship-hp.md; seacombat.json Ranks |
| Ship rebuild | tier t needs class attribute 10(t-1) (warship: Military Equipment = every Sea Battle point), Voyage 10(t-1)+1, second skill 5(t-1) | data/game/ships.json Rebuilds / Classes |
| Maneuverability | only passive sailing (5 x tier per 10 s, x2 in storms), discoveries 200 g^2 (+25 % appraisal), SHIP_MOVE quest rewards | GameRules.SailingTick, Discoveries.cs, ClientSession.Rules.cs GainVoyageExperience |
| Gathering | 300 strokes/h, ~85 % success, WorkExperience by grade 792..9,618; grade g opened by Study g (skill 6g-5) | rules.json Skills.WorkExperience; docs/research/bbo-deep/econ.md |

## 2. Assumptions (all [estimate])

- Character: one fighter, non-favoured weapon, weapon skill = 1.3 x vocation (from the EXP split: a kill pays the weapon ~2x KillExp and
  the vocation 0.3x, curves 12.5 L^4 vs 7.48 V^4 give V = 0.71 S), Bare-handed = 1.2 x vocation, best-variant 0.70 shop weapon of
  its skill tier (docs/gear-progression.md section 3), body defence 8 + 2.3 x vocation, max HP 100 + 10 x Bare-handed + 10 x vocation.
- Land prey: any monster of generated/monsters.json + data/game/monsters.json, level <= vocation (aggressive) or <= vocation + 2
  (passive), damage taken per kill <= 60 % of max HP; kills an hour capped at (spawns in its busiest scene) x 3600 / respawn
  (instance monsters without a respawn: 600 s).
- Sea: Sea Battle level ~ vocation for a sea-focused captain (0.74 x 12.5 S^4 = 7.48 V^4 gives V = 1.05 S); best rank whose level
  <= Sea Battle + 3 and whose warship tier (rank-1) the captain's Military Equipment allows; **90 s between fights** (finding the next
  target, battlefield respawns 90-180 s, encounter cooldown 120 s, repairs). With 60 s the sea rates rise ~25 %, with 150 s fall ~35 %.
- Gathering rate uses 60 % efficiency for unloading / walking between nodes.
- "Grind rate" = the better of land kills and sea combat at each level (gathering shown separately: see finding F3).
- Quests: offered = hand-made data/game/quests.json over generated/quests.json, minus quest-hidden.csv (94 ids) and the retired list
  of the brief (30 ids), reachable by a giver or a Next chain: **1422** quests. Effective gate = max(MinLevel, MinSkills
  (US_TRADE n -> skill 6n-5), kill target level (land monster level / pirate rank level), the chain's earlier steps); Ares and
  Merchant chain heads with no gate take their chain's highest gate. QuestCompletability's item / shop checks were **not** re-run, so
  a few offered quests may still be hidden at run time.
- "One-time quest EXP" = a realistic single fighter path: Profession EXP + 74 % of Sea Battle, Navigation, Bare-handed and **one**
  weapon (sword) rewards; production-skill and Eloquence rewards excluded (merchant / crafter paths, see F2). Event-window and
  repeatable / cooldown quests listed separately, not in the one-time sum. Surplus quest EXP carries into the next band.

## 3. Vocation (profession) level per band

Hours columns: land / sea / gathering (each path alone), then **best combat grind**.

| Band | EXP needed | Best combat rate | Grind used (mid-band) | Hours land / sea / gather | Grind-only hours | One-time quest EXP (n) | Repeatable EXP a round (n) | Hours with all quests | Quest share | Flags |
|---|---|---|---|---|---|---|---|---|---|---|
| 1-10 | 0.09M | 0.04M/h | sea: Peg Leg rank 1 (22 sinkings/h x 2477 SB EXP x 0.74) | 4 / 2 / 1 | **2** | 1.20M (171) | 0.00M (0) | 0 | 100 % | quest overflow: 1.2M one-time vs 0.09M needed; Merchant Eloquence chains 158M vocation-equivalent ungated by level |
| 11-20 | 1.23M | 0.08M/h | land: Wild Wolf L15 (222 kills/h x 332) | 18 / 17 / 4 | **16** | 11.2M (44) | 3.03M (10) | 0 | 100 % | quest overflow: 11.2M one-time vs 1.23M needed; Merchant Eloquence chains 64M vocation-equivalent ungated by level |
| 21-30 | 5.15M | 0.16M/h | land: Poisonous Frog L23 (255 kills/h x 677) | 32 / 47 / 10 | **32** | 5.25M (30) | 16.1M (10) | 0 | 100 % | Merchant Eloquence chains 52M vocation-equivalent ungated by level |
| 31-40 | 13.7M | 0.26M/h | land: Cannibal Champion L35 (209 kills/h x 1286) | 52 / 78 / 19 | **52** | 9.61M (35) | 6.60M (12) | 0 | 100 % | Merchant Eloquence chains 89M vocation-equivalent ungated by level |
| 41-50 | 28.5M | 0.39M/h | land: Poisonous Lizard L41 (206 kills/h x 1807) | 74 / 107 / 32 | **74** | 15.1M (21) | 11.6M (10) | 16 | 78 % | Merchant Eloquence chains 115M vocation-equivalent ungated by level |
| 51-60 | 51.6M | 0.48M/h | land: Poisonous Lizard L41 (276 kills/h x 1807) | 107 / 127 / 49 | **107** | 25.2M (16) | 6.10M (10) | 55 | 49 % | - |
| 61-70 | 84.6M | 0.67M/h | sea: Tiger rank 7 (31 sinkings/h x 29483 SB EXP x 0.74) | 152 / 130 / 78 | **127** | 39.6M (59) | 20.6M (14) | 68 | 47 % | no on-level land prey: sea combat is the grind |
| 71-80 | 129.3M | 0.90M/h | sea: Skeleton rank 8 (32 sinkings/h x 39898 SB EXP x 0.74) | 202 / 143 / 119 | **143** | 39.1M (10) | 52.0M (14) | 100 | 30 % | no on-level land prey: sea combat is the grind |
| 81-90 | 187.7M | 1.24M/h | sea: Devil rank 9 (32 sinkings/h x 54877 SB EXP x 0.74) | 267 / 151 / 172 | **151** | 30.1M (8) | 1.80M (2) | 127 | 16 % | no on-level land prey: sea combat is the grind |
| 91-100 | 261.3M | 1.75M/h | sea: Hades rank 10 (32 sinkings/h x 71777 SB EXP x 0.74) | 354 / 150 / 240 | **150** | 17.2M (6) | 34.4M (3) | 140 | 7 % | GRIND-ONLY: one-time quests <15% of band; no on-level land prey: sea combat is the grind |
| 101-110 | 352.2M | 2.06M/h | sea: Scorpion rank 11 (30 sinkings/h x 88285 SB EXP x 0.74) | 464 / 171 / 323 | **171** | 0.59M (3) | 0.00M (0) | 171 | 0 % | GRIND-ONLY: one-time quests <15% of band; no on-level land prey: sea combat is the grind |
| 111-120 | 410.2M | 2.27M/h | sea: Terror rank 12 (29 sinkings/h x 101687 SB EXP x 0.74) | 530 / 181 / 377 | **181** | 8.88M (1) | 106.0M (4) | 177 | 2 % | GRIND-ONLY: one-time quests <15% of band; no on-level land prey: sea combat is the grind |

Totals: grind-only (best combat) **1205 h** for 1 -> 120; with every one-time quest
**852 h** of grind left (plus the quests' own play time).

## 4. Findings

- **F1. 81-120 is grind-only.** One-time quests cover 16 %, 7 %, 0 % and 2 % of bands 81-90 .. 111-120 (30.1M, 17.2M,
  0.59M, 8.88M); 101-110 has only the Epochal Renovation Ship IV-VI steps (76-78, gated by Navigation / Sea
  Battle / Eloquence **105**). Bands 81-120 need 1211.3M of the 1525.5M total (80 %).
- **F2. Ungated Merchant Eloquence chains.** 7xxyy Merchant city tasks pay 6-100 M Eloquence (75803 "World's Top Merchant" 99,999,999;
  74303 28 M, 74903 / 75103 25 M); as vocation that is 74 % (124 % for the Armed Businessman). Their only gate is US_TRADE on some steps;
  chain heads 74303, 74903, 75103, 74203, 74501 have none, so 158.3M of vocation-equivalent EXP sits in band 1-10. One 28 M
  reward takes a level-1 captain to vocation ~41 (note: a capped skill shares nothing, but the share is computed on the whole amount of the
  award that crosses the cap). Recommend gating them by MinLevel and scaling them to the band (or paying Eloquence only up to the cap).
- **F3. Gathering out-levels combat for vocation at every band.** 74 % of gathering EXP counts; at 300 strokes/h grade 10 (opened at
  skill 55 by Study 10) gives ~1.47M/h skill = 1.09M/h vocation. Gather-only hours to 120:
  1422 h vs combat 1205 h; at 21-60 it is 2-3x faster than any fight.
  (Weight / unloading and the tool cap are only roughly modelled.) If the owner wants fighters and gatherers on one pace, the
  gathering share (or grade-10 WorkExperience) is the lever, not the quests.
- **F4. Overflow in 11-50.** The Fleet Quests 787 "The New World", 794 "Reykjavik monster", 795 "Trade expansion" (gate 20, still offered:
  not in the retired list) pay 3,000,000 Profession EXP each = 9 M against 1.23 M for the whole of 11-20 (vocation 20 -> ~34 from three
  quests). The 1.15 "Anneal / Peak of Advancement" weapon quests (403-406, 417-420: 4-5 M weapon EXP each) do the same at 31-50.
  Those bands already exceed the slow-journey budget before any new chain.
- **F5. No on-level land prey above ~55.** The best land target from vocation 50 to 120 stays a level 41-53 monster (Poisonous Lizard,
  Poisonous Tarantula, Skeletal Archer): open-world monsters above level 60 are few per scene (Striped Tiger L74: 16 spawns), and the
  level 85-124 instance monsters have 20,000-190,000 HP for 20,000-30,000 KillExp (1-2 EXP a HP point against 7-10 below level 60).
  From 61 up, sea combat (Tiger .. Terror) is 1.5-3x the land rate, so the land-only player is the slowest (land column).
- **F6. Repeatables.** Daily (24 h cooldown) instance quests pay 0.3-6 M Profession EXP (812/817 300 k; 848 1.2 M; 858 3.5 M; 868 6 M;
  869/870 0.9-1.5 M) and the 111-120 repeatables 106 M a round (sum of 4): those, not one-time chains, are the late game's quest EXP today.

## 5. Sea Battle skill (sea level) per band

| Band | Sea Battle EXP needed | Rank grinded | Rate | Hours | Pirate sinkings | One-time quest Sea Battle EXP | Share | Flag | Budget (to 30 %) |
|---|---|---|---|---|---|---|---|---|---|
| 1-10 | 0.22M | Peg Leg (r1) | 0.05M/h | 4 | 88 | 10.6M | 100 % | - | 0.00M |
| 11-20 | 2.45M | Iron Hand (r2) | 0.09M/h | 26 | 774 | 1.52M | 62 % | ~774 pirate sinkings | 0.00M |
| 21-30 | 9.63M | Steel Tooth (r3) | 0.15M/h | 65 | 2100 | 3.62M | 38 % | ~2100 pirate sinkings | 0.00M |
| 31-40 | 24.8M | Golden Eye (r4) | 0.24M/h | 105 | 3429 | 3.90M | 16 % | ~3429 pirate sinkings | 3.53M |
| 41-50 | 50.8M | Jackal (r5) | 0.36M/h | 141 | 4701 | 5.26M | 10 % | ~4701 pirate sinkings; grind-only | 9.99M |
| 51-60 | 90.9M | Falcon (r6) | 0.55M/h | 166 | 5398 | 20.4M | 22 % | ~5398 pirate sinkings | 6.86M |
| 61-70 | 147.9M | Tiger (r7) | 0.88M/h | 168 | 5289 | 10.9M | 7 % | ~5289 pirate sinkings; grind-only | 33.4M |
| 71-80 | 224.8M | Skeleton (r8) | 1.22M/h | 184 | 5799 | 40.3M | 18 % | ~5799 pirate sinkings | 27.1M |
| 81-90 | 324.7M | Devil (r9) | 1.68M/h | 193 | 6105 | 21.0M | 7 % | ~6105 pirate sinkings; grind-only | 76.4M |
| 91-100 | 450.5M | Hades (r10) | 2.36M/h | 191 | 5930 | 9.00M | 2 % | ~5930 pirate sinkings; grind-only | 126.2M |
| 101-110 | 605.3M | Scorpion (r11) | 2.79M/h | 217 | 6464 | 0.00M | 0 % | ~6464 pirate sinkings; grind-only | 181.6M |
| 111-120 | 703.4M | Terror (r12) | 3.06M/h | 230 | 6564 | 12.0M | 2 % | ~6564 pirate sinkings; grind-only | 199.0M |

Sea Battle 1 -> 120 takes ~1689 h and ~52 642 sinkings; every band from 11 up needs **hundreds to thousands** of pirate ships.
Military Equipment receives the same points (while below the hull's cap 10 x tier + 1), so the warship ladder below follows Sea Battle.

## 6. Gates reachable only by mass grind

**G1. Warship rebuild ladder (Military Equipment).** Every Sea Battle point also goes to the flagship's Military Equipment.

| Tier | ME needed | Sea Battle | Voyage | ME from the previous tier | Rank grinded | Sinkings | Hours |
|---|---|---|---|---|---|---|---|
| 2 | 10 | 5 | 11 | 0.15M | Iron Hand | 47 | 2 |
| 3 | 20 | 10 | 21 | 2.05M | Steel Tooth | 436 | 13 |
| 4 | 30 | 15 | 31 | 8.61M | Golden Eye | 1146 | 35 |
| 5 | 40 | 20 | 41 | 22.8M | Jackal | 2036 | 61 |
| 6 | 50 | 25 | 51 | 47.7M | Falcon | 2712 | 84 |
| 7 | 60 | 30 | 61 | 86.2M | Tiger | 2922 | 93 |
| 8 | 70 | 35 | 71 | 141.3M | Skeleton | 3542 | 112 |
| 9 | 80 | 40 | 81 | 216.1M | Devil | 3938 | 125 |
| 10 | 90 | 45 | 91 | 313.6M | Hades | 4369 | 138 |

**G2. Maneuverability (adventure ships, discovery grades, Discovery quests): the hardest wall.** Maneuverability comes only from passive
sailing (5 x tier per 10 s) plus discoveries. All 1388 discoveries together pay ~13.8M Move (200 g^2 + 25 %), and every SHIP_MOVE
quest reward together ~14.7M. Discovery grade g needs Move 0/0/11/24/31/41/51/61/71/81/91 (Discoveries.cs); 117 Discovery quests
need Move 31-88; the adventure rebuild needs Move 10(t-1).

| Move level | Total Move EXP | From previous gate | Ship tier at that point | Move/h sailing | Hours sailing |
|---|---|---|---|---|---|
| 11 | 0.22M | 0.22M | 1 | 1800 | **121** |
| 24 | 4.50M | 4.28M | 1 | 1800 | **2379** |
| 31 | 12.3M | 7.80M | 3 | 5400 | **1445** |
| 41 | 37.1M | 24.8M | 3 | 5400 | **4586** |
| 51 | 87.9M | 50.8M | 4 | 7200 | **7062** |
| 61 | 178.8M | 90.9M | 5 | 9000 | **10 098** |
| 71 | 326.7M | 147.9M | 6 | 10 800 | **13 691** |
| 81 | 551.5M | 224.8M | 7 | 12 600 | **17 841** |
| 91 | 876.1M | 324.7M | 8 | 14 400 | **22 547** |

Move 31 (grade-4 discoveries, the first Discovery quest gate) takes ~3945 h of provisioned sailing; Move 91 is ~80k h. Even
doubled by storms this is out of reach: **flag**. Suggest a Move rate tied to the ship's tier like Voyage (VoyageByTier is 20-50x
larger) or a large Move share of discovery / appraisal / Discovery-quest rewards; that is a rule change, not a quest budget.

**G3. Skill 105 gates.** 76-78 Epochal Renovation Ship IV-VI need Navigation, Sea Battle and Eloquence 105 each: Sea Battle 1 -> 105 alone
is ~1351 h of pirate grinding; they pay 0.58 M + 2 x 4,900 Profession EXP. Gate reachable only by grind; reward far below its cost.

**G4. Reputation / titles.** Titles need 50 x R^4 reputation (rules.json Nobility; docs/audit-ships-reputation.md): rank 5 = 31,250, rank 10 =
500,000. Pirate sinkings pay 10-130 reputation (seacombat.json Ranks) and discoveries 35-ish each, so rank 10 is ~5,000-10,000 sinkings;
titles are cosmetic (no reward found), so this is a pace observation, not a content gate.

**G5. Production MinSkills.** The 80xxx-85xxx guild tasks need production skills 21-94 (e.g. 80103 Foundry 94, 81204 Alchemy 85, 84304
Mining 81) and pay 0-5 M skill EXP: reachable by gathering / crafting grind only (gathering is fast, F3; crafting not modelled).

## 7. Sea-battle difficulty spike (Wandering Soul)

Owner data point (BBO, the research character, vocation ~41, level-2 Armed Patrol Ship, 68 sailors, hull 8,720): quest 1026 -> 1032
"sink Crete Wandering Soul" (BBO: npc level 30, ship level 2, hull 3,735 / sail 4,931, **crew 303**, Leak debuff BF2053 100-200 hull/s)
right after a Crete Peg Leg (hull 400, crew 20). Grappling fails (303 vs 68) and the research character must now grind Military Equipment / Sea Battle.
Source: BBO-DeepResearch JOURNAL.md S275-S291, research.sqlite (not opened here; numbers as reported). **Our 0.70 data has no 1026 /
1032 and no Wandering Soul** (only the name Realship9067), so the check is on our own ladder.

Our ships (ships.json Classes, battle kind): tier 0 hull 400 / crew 30 / 4 guns; tier 1 1,660 / 40 / 18; tier 2 3,060 / 55 / 32;
tier 3 4,500 / 70 / 46; tier 4 6,100 / 95 / 60; tier 5 7,660 / 115 / 74. Pirates (seacombat.json, Raiding = 100 % hull, Armed 130 %,
elite x2 hull x1.5 crew): Peg Leg 310 / 26, Iron Hand 500 / 32, Steel Tooth 770 / 44, Golden Eye 1,230 / 56, Jackal 1,730 / 76, Falcon
2,650 / 92. Raiders board at 130 % of the player's crew. SeaBattleSim (pirate-ship-hp.md): starter ship 100 % vs Peg Leg, **0 % vs
ranks 2-4**; each warship tier t wins 100 % vs rank t+1.

| Sea step (vocation 1-45) | Gate | Target (hull / crew) | Ship a player has if he only did the quests | Ship needed | ME / Sea Battle to get it | Grind |
|---|---|---|---|---|---|---|
| 617 Practice Sea Battle (Newbie Guide), 62406, 63005 | 1 | Peg Leg Armed 403 / 26 x1-8 | starter (400 / 30) | starter (Armed 30 % win) | - | - |
| 757 / 766 King's Reward / Slay Pirates (instance daily), 760 | 1 | Peg Leg + Iron Fist Armed x20 | starter / tier 1 | tier 1 (beats rank 2) | ME 1 | rebuild only |
| 61601 / 63303 / 63403 Iron Hand (Corsica) | 0 | Iron Hand 500-650 / 32 x5 | tier 1 | tier 1 | - | - |
| 61803 Corsica Steel Tooth Armored, 61102 Allure Pirates | 0 | Steel Tooth Armed 1,001 / 44 | tier 1 | **tier 2** | ME 10, SB 5, Voy 11 | ~0.15 M, ~47 sinkings, ~2 h |
| **1051 The Threshold of Destiny** (Main Quest, **no gate**), 763 Take the First Action, 60301 / 63502 North Sea Golden Eye, 5040800, 5090200 | 0-19 | Golden Eye 1,230-1,599 / 56 | tier 1-2 | **tier 3** | ME 20, SB 10, Voy 21 | +2.05 M ME, ~440 sinkings, ~13 h after tier 2 (~15 h from zero) |
| 63601 / 63702 Gibraltar Jackal, 60702 North Sea Jackal, 64501 Red Sea Guardian (x20) | 0 | Jackal 1,730-2,249 / 76 | tier 2-3 | **tier 4** | ME 30, SB 15, Voy 31 | +8.6 M, ~1,150 sinkings, ~35 h |
| 1054 Lend a hand (Main Quest) | - | land: 10 Jackal, 10 Coyote, 10 Wild Wolf, Wolf Lord | - | - | - | land, not a sea step |

Reading: the 0.70 ladder has its own Wandering-Soul-type cliff at **1051 "The Threshold of Destiny"**: a main-story step with no level
gate asks for a rank-4 Golden Eye (crew 56: it out-crews a starter 30 / tier-1 40 and boards), which needs a tier-3 warship, i.e.
Military Equipment 20 = ~2.2 M Sea Battle points from zero, ~480 pirate sinkings / ~15 h of pure sea grinding, while the whole offered
one-time sea-quest EXP of ranks 1-3 is only ~0.57M. The next cliff is the Jackal tasks (tier 4: ~35 h more). Sea quests between are
almost all "kill N Peg Leg / Iron Hand", paying 3-105 k each.

**Proposal (intermediate sea quests).** Named pirate-captain chains (no escort) between the cliffs, paying Sea Battle EXP at the sea
grind rate (no inflation), so they replace sinkings rather than add EXP:
- Crete / Corsica, vocation 8-20, tier 1 -> 2 -> 3: 4-6 steps (e.g. a named Iron Hand captain, a Steel Tooth smuggler with cargo, a
  Crete flagship hunt), **0.7 M Sea Battle EXP total** (~35 % of the 2.2 M to tier 3, replaces ~5 h / ~170 sinkings of the ~15 h), and gate
  1051 at vocation 20 (MinLevel) or make its target a Steel Tooth.
- Gibraltar / North Sea, vocation 25-35, tier 3 -> 4: 4-5 steps, **3 M** (35 % of 8.6 M, ~12 h of the ~35 h).
- Aden / Cape, vocation 35-50, tier 4 -> 5: **8 M** (35 % of 22.8 M, ~21 h of ~61 h).
- Keep the boarding rule (130 % crew) but give each cliff boss a crew no more than 1.2x the ship the quest expects.

## 8. Target hours per band and quest EXP budgets

Principle: total play time stays at today's ~1205 h (today's grind-only pace, which is also what a
player who plays quests at the grind's EXP-per-hour spends). New chains **replace** grind: a chain may pay at most what the grind pays in
the chain's own play time, and the band's quest share should reach ~35 %. Overflow bands (1-50) get no new budget; trim 787 / 794 / 795,
the Merchant chains and the 1.15 weapon quests first.

| Band | Target hours | Grind-only today | Quest share today (fighter path, with carry) | New quest chains |
|---|---|---|---|---|
| 1-10 | 2 | 2 | 100 % | no new budget: trim existing overflow first |
| 11-20 | 16 | 16 | 100 % | no new budget: trim existing overflow first |
| 21-30 | 32 | 32 | 100 % | no new budget (already >= 35 %) |
| 31-40 | 52 | 52 | 100 % | no new budget (already >= 35 %) |
| 41-50 | 74 | 74 | 78 % | no new budget (already >= 35 %) |
| 51-60 | 100 | 107 | 49 % | no new budget (already >= 35 %) |
| 61-70 | 120 | 127 | 47 % | no new budget (already >= 35 %) |
| 71-80 | 135 | 143 | 30 % | chains may pay up to **6.18M** total, replacing ~7 h of grind out of 143 h (chain should take ~7 h to play) |
| 81-90 | 150 | 151 | 16 % | chains may pay up to **35.6M** total, replacing ~29 h of grind out of 151 h (chain should take ~29 h to play) |
| 91-100 | 160 | 150 | 7 % | chains may pay up to **74.3M** total, replacing ~43 h of grind out of 150 h (chain should take ~43 h to play) |
| 101-110 | 170 | 171 | 0 % | chains may pay up to **122.7M** total, replacing ~59 h of grind out of 171 h (chain should take ~59 h to play) |
| 111-120 | 180 | 181 | 2 % | chains may pay up to **134.7M** total, replacing ~59 h of grind out of 181 h (chain should take ~59 h to play) |

Sea Battle bands: budgets to a 30 % quest share are in the sea table (section 5); the vocation budget of a sea chain is 74 % of its Sea
Battle EXP, so a chain counted there must not be counted twice.

## 9. Caveats

- Combat model is the server's bot formula with player stats estimated; real kill times vary with gear, stunts, potions and crowding.
- Sea per-fight EXP and seconds come from 100-duel SeaBattleSim means with the matching warship; overhead between fights (90 s) dominates the result.
- QuestCompletability (items, loot, crafting) was not re-run; quests whose articles are unobtainable may still be hidden at run time.
- Favoured weapon (+50 % kill share) and favoured skills (124 %) make a matching profession 1.5x faster; not included.
- Party play: teammates get 30 % of kill EXP; not included.
