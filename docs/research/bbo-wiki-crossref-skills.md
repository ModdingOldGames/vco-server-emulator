# BBO-Wiki cross-reference: Skill Tutor (skills, stunts, lesson fees)

Domain: what the Skill Tutor teaches and what it costs — the 17 skills, the 59 special skills (stunts, `US_*`), the
development-route stunts (`WORK_USKILL_*` / `WORK_MAKE_*`, the tutor's third tab in BBO) and their fees — compared between
our server, the 0.70 English client and Bounty Bay Online (BBO 1.9 client files and the live game the user scanned).
Decisions follow AGENTS.md: 0.70 first, then period sources, then BBO where it kept 0.70's values; never BBO-only content.

Date: 2026-12-17. Server: `src/VoyageCentury.Core/Sessions/ClientSession.Skills.cs` (lessons, stunt catalogue, tutor lists),
`StuntEffects.cs` (the per-level effect lines), `ClientSession.LandStunts.cs` / `RouteStunts.cs` (route mechanics).
Client: `Assets/OpenVCO/Runtime/UI/SuspendTips.cs` (tooltips), `UI/Panels/SkillTutorPanel.cs`.

## Evidence

| Source | What | Where |
|---|---|---|
| BBO live, Skill Tutor hovers | 97 tooltip crops at the Athens City Skill Tutor, 2026-12-15 10:56-11:01: 17 skill descriptions, 23 stunts (Stunt tab), 54 route / production entries (BBO's third tab), and the panel line `Learnning [Fishing] costs [1000] silvers. Do you want to learn?` | BBO-Wiki `data/wiki.sqlite` `observations` #353-#539 (target "Skill Tutor"), crops in `data/evidence/` |
| BBO live, Skill Tutor tabs | Skill / Stunt / Title tab panels saved at every surveyed city's tutor (30+ runs, 2026-12-15 to 12-17); the 2026-12-13 Title tab line `Applying for the [Merchant] title costs [3500] silvers` | `assistant_log` rows "Training tab saved", `observations` #59 |
| BBO 1.9 client text | `Suspend.ini` (2,291 sections) and `Buffs_suspend.ini` | `tooltips` table, edition BBO |
| 0.70 client text | `Suspend.ini` (915 sections), `NpcMenuStr.ini` lesson fees | `tooltips` table, edition VCO070; our `catalog-tooltips.json` |

The scans of 2026-12-16/17 are world-survey runs: at each tutor they save the three tabs as panels but hover nothing, so
the hover evidence is the 2026-12-15 Athens set. No BBO hover gives a stunt's learn or upgrade price.

## 1. Lesson fee (learning a new skill)

| Skill | 0.70 fee (NpcMenuStr.ini) | BBO live | Ours before | Ours now |
|---|---|---|---|---|
| Mining, Timber-felling, Planting, Fishing | 5,000 | Fishing **1,000** (#389) | 5,000 | **1,000** |
| Foundry (needs Mining 5) | 5,000 | - | 5,000 | **1,000** |
| Alchemy (needs Planting 3) | 1,200 | - | 1,200 | **1,000** |
| Sewing (needs Planting 5) | 18,000 | - | 18,000 | **1,000** |
| Ship-building | 8,000 | - | 8,000 | **1,000** |
| Falchion, Sword, Axe | 7,000 | - | 7,000 | **1,000** |
| Shooting | 10,000 | - | 10,000 | **1,000** |
| Medicine (needs any battle skill 4) | 10,000 | - | 10,000 | **1,000** |

**Decision: 1,000 silver for every lesson, players and bots alike** (source: BBO live tutor + user decision 2026-12-17,
"remove the barrier for players/bots to learn many skills"). It departs from the 0.70 fees on purpose; the 0.70 fee stays
in `SkillLesson.Price070` for the record. Prerequisites (Foundry after Mining 5, etc.) are unchanged. The price is one
constant, `ClientSession.LessonPrice`; the tutor's `laSkill` list, the learn question ("Learning [Sewing] costs [1000]")
and the tooltips read it from the server.

Bots: the full bots (`OpenVCO.Bots` Gather / Craft behaviours) read the price from `laSkill` and keep a reserve
(`KeepSilver`); the population simulation (`ActivitySimulator.NextLesson`) pays `lesson.Price` when it is at most 60 % of the
purse. Neither hard-codes the old fees, so both now learn sooner (a fresh bot can afford its first gathering lesson
from the 1,000 start money plus the novice quests) — no code change was needed.

The "Learning [Foundry] costs [6000]" the tester saw in rc6 does not match this code (Foundry was 5,000 here); the rc6
build may have carried another table. Either way every lesson is now 1,000.

### Other tutor prices (not changed)

| Price | 0.70 / period source | BBO evidence | Ours | Decision |
|---|---|---|---|---|
| Title (Merchant at Eloquence 11) | 3,500 (research sec3, StrategyWiki) | **3,500** (#59) | 3,500 (TitleFees) | BBO kept 0.70: unchanged |
| Promotion to phase 2 | free for 6, 5,000,000 for the 7th (EN 2007 [high]) | none | same | unchanged |
| Special skill, learn level 1 / upgrade to level n | none in 0.70 text | none (the Stunt tab shows only "Stunt Point: n") | 300 x n silver + 1 stunt point (`StuntPrice`) [server] | unchanged (no evidence either way) |
| Demote / efface a stunt | 90 item-mall points (0.70) | none | free, fees returned | owner decision 2026-12-23: docs/design/skill-reset.md |

## 2. Skills (SKILL_*)

All 17 skill descriptions in BBO's `Suspend.ini` are word-for-word the 0.70 ones, and the 17 live hovers (#353-#387)
read the same (OCR noise aside: "Falehion", "inerease"). The BBO live gun description ends "Defense will decrease when Gun
is equipped.70%", falchion "+20%", axe "-20%": the same stance numbers as our `Combat.DefencePercent` (falchion +20, axe -20,
gun -70). Nothing to change.

## 3. Special skills (US_*): text, numbers, per-level effects

BBO's `Suspend.ini` has all 59 `US_*` sections, **identical to 0.70** in every one (only US_ALCHEMY1 loses a stray
backslash). The 23 stunts hovered live (Stunt tab, #391-#430) match that text, including the SP costs ("Costs 100 SP",
Sniping "consumes 30 points of SP") and durations (Alert 30 s + 5 s a level, Pursuit and Full speed 10 s + 2 s a level,
Full speed only below 60 % durability). So BBO did not change the stunts' texts, and neither source gives the per-level
numbers ("1 level improvement will enhance the skill's effect").

Our mechanics give each level a number; until now no tooltip showed it. **The tooltips now show every level**: the server
builds the lines from the same rules the mechanics use (`StuntEffects`, sent once a session per stunt as `usEffect`), and
the Skill Tutor (Stunt tab), the skills window (Special tab), the Command window and the shortcut bar show, under the 0.70
text, "Active: SP, cooldown" or "Passive" and one line per level with the skill level it needs, the player's level in
green. Where the 0.70 tooltip itself has per-level lines (the route stunts' "Level n:" tables), those stay.

Source tags: SP costs and the sea-stance durations are 0.70 client text; "Load +5", "max SP +5", "defence +1 %", "HP
recovery +25 %", "+20 ship load", "-5 % wear", "+1 % success", "+10 % potion" are 0.70 client text per level; Urgent Repair's
5 % a second is research [high]; Blood Rage 10 s a level research [medium]; cooldowns, debuff / passive percentages,
Sniping, Hammer, Poison, Harvesting reach, Vendition step and Combat repairing are server values [server / estimate]
(docs/special-skills.md).

| Key | Name (0.70) | Family | SP | Cooldown | Top | Level 1 | Top level | BBO live hover |
|---|---|---|---|---|---|---|---|---|
| US_SWORD1 | Stab | Weapon | 100 | 30 s | 10 | one ordinary blow; the target's hit rate -2% for 20 s | one ordinary blow; the target's hit rate -20% for 20 s | #414 |
| US_SWORD3 | Launch Stab | Weapon | 100 | 30 s | 10 | attack +2% for 20 s; attacks 50% slower meanwhile | attack +20% for 20 s; attacks 50% slower meanwhile | #416 |
| US_SWORD4 | Sword Dance | Weapon | 200 | 120 s | 1 | 5 blows at once, each an ordinary attack | (one level) | - |
| US_FALCHION1 | Power Slash | Weapon | 100 | 30 s | 10 | one ordinary blow; the target's defence -2% for 20 s | one ordinary blow; the target's defence -20% for 20 s | #409 |
| US_FALCHION3 | Fury Slash | Weapon | 100 | 30 s | 10 | hit rating +2, own defence -2% for 20 s | hit rating +20, own defence -20% for 20 s | #412 |
| US_FALCHION4 | Soul of Sabre | Weapon | 200 | 120 s | 1 | for 20 s every blow taken is struck back at 50% damage (no experience) | (one level) | - |
| US_AXE1 | Thunder Hack | Weapon | 100 | 30 s | 10 | one ordinary blow; the target's dodge -2% for 20 s | one ordinary blow; the target's dodge -20% for 20 s | #417 |
| US_AXE3 | Defensive Stance | Weapon | 100 | 30 s | 10 | for 20 s the axe's defence penalty is gone; moving or attacking ends it | for 20 s the axe's defence penalty is gone and defence +18; moving or attacking ends it | #420 |
| US_AXE4 | Rage of God | Weapon | 200 | 120 s | 1 | one blow at 300% damage that ignores defence | (one level) | - |
| US_SHOT1 | Wounding Shot | Weapon | 100 | 30 s | 10 | one ordinary shot; the target cannot move for 3 s | one ordinary shot; the target cannot move for 4,8 s | #422 |
| US_SHOT3 | Sniping | Weapon | 30 | 6 s | 10 | one aimed shot at 110% damage | one aimed shot at 200% damage | #424 |
| US_SHOT4 | Kiss of Holy Gun | Weapon | 200 | 120 s | 1 | every shot hits for 30 s (no Rapid Fire meanwhile); moving ends it | (one level) | - |
| US_ATTACK | Alert | Sailing | 100 | 120 s | 10 | for 35 s: cannon damage 120%, hull damage taken 80%, slowest speed | for 80 s: cannon damage 120%, hull damage taken 80%, slowest speed | #408 |
| US_CHASE | Pursuit | Sailing | 100 | 120 s | 10 | for 12 s: speed x1,25 towards the target, hit rate -15, hull damage taken 120% | for 30 s: speed x1,25 towards the target, hit rate -15, hull damage taken 120% | #407 |
| US_SPEEDUP | Full speed | Sailing | 100 | 120 s | 10 | for 12 s: speed x1,5, no cannon fire; only while the sails are below 60% | for 30 s: speed x1,5, no cannon fire; only while the sails are below 60% | #405 |
| US_BUMP | Ramming | Sea battle | 100 | 20 s | 10 | ram damage +10%; rams up to level 1 | ram damage +100%; rams up to level 10 | - |
| US_HOOK | Grappling | Sea battle | 100 | 20 s | 10 | boarding strength +10; grappling hooks up to level 1 | boarding strength +100; grappling hooks up to level 10 | - |
| US_PLANTING3 | Harvesting | Gathering | 10 | 10 s | 10 | harvests up to 2 ripe plants within 15 m at once | harvests up to 11 ripe plants within 15 m at once | - |
| US_SEWING3 | Rapid Repair | Crafting | 200 | 300 s | 10 | restores every worn piece of clothing at once | restores every worn piece of clothing at once | - |
| US_SEWING4 | Split | Crafting | 100 | 10 s | 10 | takes a worn outfit or hat apart into half its materials | takes a worn outfit or hat apart into half its materials | - |
| US_FOUNDRY3 | Rapid Repair | Crafting | 200 | 300 s | 10 | restores every worn weapon and armour piece at once | restores every worn weapon and armour piece at once | - |
| US_SHIPBUILDING3 | Combat repairing | Crafting | 100 | 300 s | 10 | the hull mends 1% every 2 s for 20 s, under way | the hull mends 10% every 2 s for 20 s, under way | - |
| US_SHIPBUILDING4 | Rush to repair | Crafting | 100 | 900 s | 10 | in a boarding fight the hull mends 5% a second for 10 s | in a boarding fight the hull mends 9,5% a second for 10 s | - |
| US_FOUNDRY4 | hammer | Crafting | 100 | 180 s | 10 | 25% chance to stun the target for 3 s | 70% chance to stun the target for 3 s | - |
| US_ALCHEMY4 | Poison | Crafting | 100 | 300 s | 10 | uses one alchemy poison: 5 blows of (5 + Alchemy level / 2) x 1 every 2 s to every enemy within 8 m of the target | uses one alchemy poison: 5 blows of (5 + Alchemy level / 2) x 10 every 2 s to every enemy within 8 m of the target | - |
| US_SWORD2 | Critical Stab | Weapon | passive | - | 10 | 3% chance that a sword blow is a Critical Stab (200% damage) | 30% chance that a sword blow is a Critical Stab (200% damage) | #415 |
| US_FALCHION2 | Lightning Slash | Weapon | passive | - | 10 | 3% chance of a second falchion blow at 50% damage | 30% chance of a second falchion blow at 50% damage | #411 |
| US_AXE2 | Block | Weapon | passive | - | 10 | 3% chance to block a blow with an axe: it does 50% damage | 30% chance to block a blow with an axe: it does 50% damage | #419 |
| US_SHOT2 | Rapid Fire | Weapon | passive | - | 10 | 3% chance of a second shot at 50% damage | 30% chance of a second shot at 50% damage | #423 |
| US_CANNON | Cannon Fight | Sea battle | passive | - | 10 | cannon accuracy +3; cannons up to grade 1 | cannon accuracy +30; cannons up to grade 10 | - |
| US_TRADE | Purchasing | Trade | passive | - | 10 | goods up to level 1 can be bought | goods up to level 10 can be bought | #398 |
| US_NEGOTIATE | Negotiation | Trade | passive | - | 10 | pirates ask 5% less silver | pirates ask 50% less silver | #400 |
| US_STALL | Vendition | Trade | passive | - | 10 | your booth sells and buys 5 kinds of articles | your booth sells and buys 14 kinds of articles | #402 |
| US_HAND1 | Muscle Promotion | Bare hands | passive | - | 10 | load +5 | load +50 | #391 |
| US_HAND2 | Defence Promotion | Bare hands | passive | - | 10 | defence +1% | defence +10% | #393 |
| US_HAND3 | Restore concentration | Bare hands | passive | - | 10 | HP recovery +25% | HP recovery +250% | #395 |
| US_LUMBER1 | Timber Felling Practice | Gathering | passive | - | 10 | load +5 | load +50 | #428 |
| US_LUMBER2 | Lumber Study | Gathering | passive | - | 10 | logs up to level 1 can be felled | logs up to level 10 can be felled | - |
| US_LUMBER3 | Woodcutter Spirit | Gathering | passive | - | 10 | max SP +5 | max SP +50 | #430 |
| US_MINING1 | Mining practice | Gathering | passive | - | 10 | load +5 | load +50 | - |
| US_MINING2 | Ore Study | Gathering | passive | - | 10 | ores up to level 1 can be mined | ores up to level 10 can be mined | - |
| US_MINING3 | Miner Spirit | Gathering | passive | - | 10 | max SP +5 | max SP +50 | - |
| US_PLANTING1 | Planting Practice | Gathering | passive | - | 10 | load +5 | load +50 | - |
| US_PLANTING2 | Botany Study | Gathering | passive | - | 10 | crops up to level 1 can be planted | crops up to level 10 can be planted | - |
| US_HALIEUTICS1 | Fisherman Stamina | Gathering | passive | - | 10 | max SP +5 | max SP +50 | - |
| US_HALIEUTICS2 | Fishing Promotion | Gathering | passive | - | 10 | ship load +20 | ship load +200 | - |
| US_HALIEUTICS3 | Maintenance of fishing net. | Gathering | passive | - | 10 | 5% of casts do not wear the fishing net | 50% of casts do not wear the fishing net | - |
| US_ALCHEMY1 | Alchemist stamina | Crafting | passive | - | 10 | max SP +5 | max SP +50 | - |
| US_ALCHEMY2 | Optimize refine. | Crafting | passive | - | 10 | alchemy success +1% | alchemy success +10% | - |
| US_ALCHEMY3 | Intensify effect | Crafting | passive | - | 10 | lasting potions on yourself work 10% more | lasting potions on yourself work 100% more | - |
| US_SEWING1 | Tailor Stamina | Crafting | passive | - | 10 | max SP +5 | max SP +50 | - |
| US_SEWING2 | Armor maintainance | Crafting | passive | - | 10 | 5% of the wear on clothes is spared | 50% of the wear on clothes is spared | - |
| US_FOUNDRY1 | Blacksmith Stamina | Crafting | passive | - | 10 | max SP +5 | max SP +50 | - |
| US_FOUNDRY2 | Weapon maintainance | Crafting | passive | - | 10 | 5% of the wear on weapons and armour is spared | 50% of the wear on weapons and armour is spared | - |
| US_SHIPBUILDING1 | Ship craftman stamina | Crafting | passive | - | 10 | max SP +5 | max SP +50 | - |
| US_SHIPBUILDING2 | Optimized Manufacture | Crafting | passive | - | 10 | ship building success +1% | ship building success +10% | - |
| US_HEAL | Healing | Medicine | passive | - | 10 | lasting potions restore 6 HP/SP a second | lasting potions restore 15 HP/SP a second | - |
| US_TOXIC | Poisoning | Medicine | passive | - | 10 | the Poison stunt strikes 5 times; a cure wards off poison for 10 s | the Poison stunt strikes 10 times; a cure wards off poison for 100 s | - |
| US_EXCITE | Blood Rage | Medicine | passive | - | 10 | Incitantia last 10 s longer | Incitantia last 100 s longer | - |

Skill level each stunt level needs: 1, 7, 13, ... 55 (`StuntLevelStep` 6, offset 5); ultimates (Sword Dance, Soul of Sabre,
Rage of God, Kiss of Holy Gun) one level at skill 40; the late craft stunts (Split, Hammer, Poison, Urgent Repair) skill 60.

## 4. Development-route stunts (WORK_USKILL_*, WORK_MAKE_*)

288 of the 306 route / skill sections are identical in 0.70 and BBO. The 18 that differ, plus the two places where 0.70's
own hover and route-tree texts disagree, and the decisions:

| Key (route) | 0.70 text | BBO 1.9 text (and live hover) | Decision |
|---|---|---|---|
| WORK_USKILL_XFZ Tornado Slash | hover: 200 SP, **3 minutes** cooldown; route tree (XFZ3): "Cooldown:3 sec" | hover and tree **3 seconds** (live #485 "Cooldown:3 sec") | **30 s (period source).** 0.70 contradicts itself; CN woniu and BBO say 3 s. The English 0.70-era IGG e-book (EB040432, archived 2009-02, `research-070/igg-site/route_skills_found.csv` [medium-high]) gives **30 s**, and its Reform passive (-5 s a level) only makes sense with 30 s. The server ran 3 s (WorkStuntCatalog read the tree): a 3-second 70-90 % area attack was the strongest land attack by far. Now 30 s (`WorkStuntCatalog.PeriodCooldowns`); Reform is not in the 0.70 client, so not added. |
| WORK_USKILL_QTZL Group Healing | hover "15 seconds cool down"; tree (QTZL5) "Cooldown:10 seconds" | same as 0.70 | **10 s kept** (the tree, and the IGG e-book's Group Heal 10 s). |
| WORK_USKILL_FH Revival Skill | 300 SP, **15 minutes** cooldown | 300 SP, **5 minutes** | **Keep 0.70 (900 s).** Slower, harder 2007 value (AGENTS.md). |
| WORK_USKILL_TJ2 Raid | needs Level 5 Medical Room, 1 Sea Battle point | needs Level 1 Medical Room, 5 Sea Battle points | **Keep 0.70.** Different gate, same effect (10/20/30 %). |
| WORK_USKILL_LS3 Potshot (route 3 variant) | needs Level 3 Canister Ball Knowledge, 20 Sea Battle points | needs Level 5 Chain Canister Ball Knowledge, 15 points (live #444) | **Keep 0.70.** The route-1 variant (LS1) is the same in both. |
| WORK_USKILL_DSJT Falchion Skill | "when equipping a **sword**" | "when equipping a **falchion**" (live #465) | **BBO correction taken** (it already was: the stunt is the falchion route's and named for it; ClientSession.Effects applies it to SKILL_FALCHION). |
| WORK_USKILL_CZ3 Proficiency | Tornado Slash +3/6/9 % "when equipped with a **sword**" | "... with a **falchion**" (live #487) | **Changed to falchion.** Same translation slip as Falchion Skill (Chinese 刀 = falchion/sabre, 剑 = sword; the English 0.70 text renders both "sword" here), the stunt sits in the falchion route, and BBO fixed both. Was sword in ClientSession.LandStunts. |
| WORK_USKILL_NM2/NM3 Fury Curse | monsters "attack themselves" | monsters "attack you" | Text fix only; our mechanic already taunts (BBO wording is the sense). |
| WORK_USKILL_QHQS4 Speed Acceleration | "Allows the use of Pursuit ability" | "Allows the use of Full Speed" | Text fix only; our mechanic (FullSpeedSailLimit) already lifts the Full speed sail limit, as US_SPEEDUP's own text says. |
| WORK_USKILL_QLTZ2 Powerful Cast, QHSL4 Enhanced Water Mines | highest level 3 | extra "Level 4 / Level 5" lines (60 % / 75 %; 200 % / 250 %) beyond the stated highest level 3 | **Not imported.** BBO-only levels above the 0.70 cap. |
| WORK_USKILL_JD4 Maneuverability | Dodge +10 for 30 s | same plus an untranslated Chinese line "+20 cannon dodge" | Not imported (BBO-only, untranslated). |
| WORK_USKILL_XLH2 Greek Fire, KSBL4 Rapidly Lay Mines | "Level n:" lines | "n point:" lines | Wording only. |
| WORK_USKILL_CJB4 Shock Wave | "10 Sea Battle points" | "10 Sea fight Skill" | Wording only. |
| US_ALCHEMY1 Alchemist stamina | stray "\\" before the title | clean | Wording only. |

## 5. BBO-only entries not imported

Not in 0.70, so not imported (AGENTS.md: no BBO-only content): the route stunts Sea Mine Loading, Mine-Tracks Research /
Enhancement, Time Mine, Major repair, Conscription, Defend, Meditation, Armor Rend, Final Rush, Focused Vitality, Tornado
Mastery, Leap, Penetrating Shot, Cyclone Shearing, Iron Skin, Grappling Research, the extra BBO tree variants
(`WORK_USKILL_QHJB3`, `PHJX3`, `DDYJ3`, `ZTXL3`, `HYZS3`, `ZYZS1`); BBO's production knowledge (Alchemy, Falchion / Gun / Sword
/ Axe / Loricae / Helmet / Art Production — 0.70 has Cold / Hot Weapon, Light / Heavy Armor, Potion, Chemical, Medical Material
instead, which we keep); and the BBO-only buff stunts in `Buffs_suspend.ini` (Deadly Sword, Hidden Dragon and their sets).

## 6. Balance review and changes

The user left stunt balancing to this review (2026-12-17). Principles: keep the 0.70 slow-journey values, take no BBO
power creep, keep weapon families and land / sea comparable, and compare against monster HP at 0.70 levels (BBO monsters
have 2x HP, so BBO-tuned damage would be too strong here).

Weapon families at stunt level 10 (all four use the same 2 % / 3 % per level steps, so no family outgrows another):

| Family | Stance | Passive at Lv 10 | Average gain | Strike stunt (Lv 10) | Ultimate |
|---|---|---|---|---|---|
| Sword | hit +10 | Critical Stab 30 % at 200 % | about +30 % damage | Stab: target hit -20 % | Sword Dance: 5 blows |
| Falchion | defence +20 % | Lightning Slash 30 % second blow at 50 % | about +15 % damage, plus the defence | Power Slash: target defence -20 % | Soul of Sabre: 50 % counter for 20 s |
| Axe | defence -20 %, slow swing | Block 30 % at 50 % taken | about -15 % damage taken | Thunder Hack: target dodge -20 % | Rage of God: 300 %, ignores defence |
| Gun | defence -70 %, hit -10, slowest | Rapid Fire 30 % second shot at 50 % | about +15 % damage | Wounding Shot: hold 3-4.8 s | Kiss of Holy Gun: every shot hits 30 s |

Sword trades defence for damage, falchion the reverse, axe takes less, gun hits from range and pays in defence: the 0.70
stance numbers (confirmed by the BBO live skill hovers) set the balance; the per-level steps are shared. No change.

**Balance changes (release notes):**

1. **Lessons cost 1,000 silver** for every new skill (was 1,200-18,000, the 0.70 fees). Source: BBO live Skill Tutor
   (Fishing 1,000) + user decision. Players and bots can learn many skills early.
2. **Wounding Shot's level now matters**: the hold grows 0.2 s a level above 1 (3 s at level 1, 4.8 s at level 10)
   [estimate]. Before, its level changed nothing although 0.70 and BBO both say "1 level improvement will enhance the
   skill's effect"; the step is small so the gun's crowd control stays below the melee debuffs' 20 % at level 10.
3. **Combat repairing heals half as fast**: 0.5 % of the hull a level every 2 s for 20 s (50 % in all at level 10), was
   1 % a level (a full repair under way at level 10) [estimate]. It now matches the sourced Urgent Repair level 1 (5 % a
   second for 10 s) instead of beating the late boarding stunt.
4. **Proficiency** (falchion route) raises Tornado Slash with a **falchion**, not a sword (BBO's correction of a 0.70
   translation slip, as for Falchion Skill).
5. **Tornado Slash cools down in 30 s** (was 3 s): 0.70's hover (3 min) and tree (3 s) disagree; the 0.70-era IGG
   e-book's 30 s settles it [medium-high]. 3 s made it the strongest land attack by far.
6. **Kept against BBO**: Revival Skill 15 minutes (BBO 5 min), Raid and Potshot
   requirements as 0.70, Powerful Cast / Enhanced Water Mines capped at level 3 (BBO lists 4-5), no BBO-only stunts.
7. **Tooltips** show every level's effect, SP and cooldown of every special skill (Skill Tutor, skills window, Command
   window, shortcut bar) and the handbook lists them (Skills & Stunts).

## Open

- Fury Slash's "attack speed ... increased" (0.70 and BBO text): 15 % since 2026-12-25 [estimate], no source names the amount.
- Rapid Repair (clothes / weapons) is the same at every level although the text says "the higher the level, the better".
- Stunt learn / upgrade prices have no source in either client; 300 x level is our own [server].
