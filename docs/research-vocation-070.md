# Vocation (profession) level and experience in 0.70: research findings

Status: research only (2026-12-13). Nothing here is implemented yet. Implementation waits for the web research run
that answers the open questions at the end.

Labels used on every fact:

* **[client]**: read from the user's 0.70 install (`voyage/resource`, `DLL/*.dll`), strings or disassembly.
* **[BBO]**: BBO 1.9 install files, or the user's own BBO chat log (`Bounty Bay Online(ENG)/ChatRecord/ChatInfo1.txt`).
* **[research]**: earlier research tables in `data/game/research-070` (each keeps its own source and confidence).
* **[estimate]**: our own inference or fit; not confirmed by any source.
* **[server]**: what the emulator does today.

Names: 0.70 English says **Profession** (Profession Exp, Profession Level); BBO says **Vocation**; Chinese 职业等级 /
职业经验; the client's own property names are **WorkLevel**, **WorkExp**, **WorkExpMax** and **NeedWorkLevel**.

## 1. What the emulator does today [server]

* `ClientSession.ProfessionLevel` = the character's highest skill level (`ClientSession.Quests.cs`). It drives quest
  `MinLevel`/`MaxLevel`, instance entry (`InstanceDirectory.cs`), the Honor Arena gate (`ArenaDirectory.Cups.cs`),
  the sailor-bar quiz gate and the route points / profession HP-SP bonus (`ProfessionPoints070Level`, capped at 120).
* The `WorkLevel` property sent to the client is `TotalSkillLevel` (sum of all skills), and so is `Level`
  (`ClientSession.Combat.cs`). `WorkExp` and `WorkExpMax` are not in `data/game/properties.json`, so the 0.70 HUD bar
  that reads them gets nothing.
* Quest rewards "Profession Exp" (`PROFESSION=` in quests) go to the highest skill as skill experience
  (docs/instances-colonies-arenas.md).
* The Unity client's HUD level text reads `Level` (`HudScreen.cs`); nothing in the client reads `WorkLevel` or `WorkExp`.

## 2. The client side: where 0.70 shows the vocation level and experience [client]

All addresses are in `voyage/DLL/wn_3dwnd.dll` (image base 0x10000000) unless stated.

| Where | What it shows | Evidence |
|---|---|---|
| HUD portrait (top left) | the portrait icon `interface\icon\%s%d.tga` from `Photo`, and the number **WorkLevel**, padded with `"  %d"` below 9, `" %d"` below 99, `"%d"` above | function around 0x100d2b41: reads `Photo`, then `WorkLevel` (string 0x101ddfec), compares with 9 and 0x63 |
| HUD bar `track_mainskillload` | **WorkExp / WorkExpMax**, tooltip `"%s:%d/%d"` where %s = `numtostring.ini [CommonUse] 25` = **"Skill Exp"** (Chinese template: 技能经验) | property handler at 0x1015b187 (`WorkExp` -> setter 0x100e7460, value) and 0x1015b1b5 (`WorkExpMax` -> setter 0x100e7590, maximum); both act on the widget at +0xa3a4, created as `track_mainskillload` (0x100e6a3b) |
| Character sheet [Role] row 0 | caption "Level", value **WorkLevel**; tooltip `Current Level ${WorkLevel}` | `ini/window/interface_main.ini` `RoleAttrib0.attrib = WorkLevel`; `suspend/data/Suspend.ini [Other_000010470]` |
| Over the head | **WorkName** and **WorkLevel** labels (positions `[TopPos] workname.x/y`, `worklevel.x/y`), switched by the game option **TopWorkLevel** (UILogic_Main.dll, section `game`, next to TopCon / TopFleet) | 0x10103093 / 0x10103130 (label ids 0x1b, 0x1c); UILogic_Main.dll 0x100a493f |
| Item tooltips | `Profession Level:${NeedWorkLevel}` and `Profession Requirement:$5{NeedWork}` | `suspend/data/suspend_goods.ini` |
| E-book | [EB040102] "Current Profession Levels. Level improvement will bring you skill points, which can be used to learn various skills." Chapter heading [D0409] "Profession Exp and Skill points acquired" | `ini/window/ebooktask.ini` |
| Buff icons | BF3000-BF3003 use `interface\state\worklevelup.tga` | `ini/window/Buffs.ini`; texts in research secF: "Junior Skill Scroll / Manual: Increase 1000 class exp every 10 seconds", "Senior ...: 20000 class exp every 10 seconds" [research, high] |

Notes:

* The bar's label is "Skill Exp" even though it shows WorkExp. Our reading [estimate]: the bar once showed skill
  experience, and when professions came in (CN chapter 4 / IGG 0.42, 2008-05/06 [research secA]) it was rebound to the
  profession experience, which is itself fed by skill experience (section 4).
* The level-up chat lines are **not** in any 0.70 client string table (searched resource, DLL, Core.exe for
  "Vocation", "Upper limit of SP", "land battle by", "been improved to"). They are server text. The BBO install has none
  of them either [BBO]. So the server must send them as chat/system text.
* `WorkExp`, `WorkExpMax`, `WorkLevel`, `NeedWorkLevel`, `WorkType`, `WorkName` are names the client looks up in the
  server's property dictionary (PropertyTable 0x09, docs/protocol.md), so adding WorkExp/WorkExpMax is a data change
  (properties.json) plus sending the values; no new packet. Types: not visible from the client (it reads them through
  the generic property getter); U32 is the obvious choice [estimate]. Profession experience reaches ~2.5 billion at
  level 120 under the fit in section 4, which still fits U32 but not I32 [estimate].

## 3. Level-up messages and effects

From the user's BBO chat log `ChatInfo1.txt` [BBO] (spaces are stripped in the export; real text restored here):

```
[Upgrade] You have gained 10000 Vocation experience.
[Upgrade] Your Vocation level has been improved to 5.
[Prompt] [maximum HP]+10
[Prompt] Upper limit of SP +5
[Upgrade] Increases land battle by 1
[Upgrade] Your Vocation level has been improved to 6.
```

* Order per level: the route-point line (if any) comes **before** "Your Vocation level has been improved to N.", then
  "[maximum HP]+10" and "Upper limit of SP +5" [BBO].
* +10 max HP and +5 max SP per level [BBO chat; research secB / RESEARCH_REPORT_070 citing vc.woniu.com/5d, high;
  research v6 IGG 2010 videos, medium]. The emulator already applies +10/+5 per profession level once a route is chosen.
* "Increases land battle by 1" = one **Land** route point (the profession skill tree pool). In the log it appears at
  levels 6, 9 and 12, matching the 0.70 e-book schedule "Land Battle Skill: +1 at level 3, 6, 9, 12 and 15" that all
  five professions share [client, ebooktask EB040901-905]. Sea and production points would show as matching lines
  (exact wording for sea / production not seen; **open question**).
* 0.70 wording for our server text [estimate]: 0.70 uses "Profession" everywhere ("Profession Exp", "Profession Level"),
  so "You have gained N Profession Exp." / "Your Profession level has been improved to N." fits the 0.70 client better
  than BBO's "Vocation". (The IGG 2010 videos show "Vocation" in the English client of that time [research v6].)
* Route point schedules per profession (full text) [client, ebooktask EB040901-905], already in research070.json:
  Royal Military Officer land 20 / sea 35 / production 5; Empery Guardian 35 / 20 / 5; Caribbean Pirate, Treasure
  Hunter, Armed Businessman 28 / 28 / 5. Production: +1 at 21, 41, 61, 81, 101.
* Each e-book entry also says the profession "is good at <skills> which will grant higher leveling speed" (Officer:
  Sea Battle, Sword; Guardian: Falchion, Axe, Sword; Pirate: Falchion, Axe; Hunter: Shooting, Voyage; Armed
  Businessman: Shooting, Eloquence, Medicine, Collecting) [client]. We read this as: experience in those skills counts
  more toward profession experience [estimate; **open question**: the factor].
* Level cap 120 in 0.70 [research secA, high; ebooktask instance gates go up to 120]. BBO goes to 180+
  (DJ009290 "requires worklevel 180") [BBO]; BBO's WorkLevelTips.ini (119, 140 messages) is a later feature [BBO].

## 4. The experience curve and what feeds it

### 4.1 Direct grants [client]

* **Quests**: NewTask.idres `-B` reward lines "Profession Exp N" (333 mentions). The profession line 740-766 (Profession
  Mentor, Athens) gives 50, 400, 1,350, 3,200, 6,250, 10,800, 30,000, 30,000, 80,000, 100,000, 50,000 ... 250,000;
  **identical in 0.70 and BBO** (bbo_quest_rewards.csv) [client + BBO]. The first six are exactly 50·n³ (n = 1..6), the
  same numbers as the skill curve's ExperienceToNext (section 4.3).
  Other 0.70 values: 2,000,000 (22 quests), 1,000,000 (17), 5,000,000 (11), daily instance quests 8 / 12 / 30 million
  (ebooktask), Malta daily killing 8 / 15 / 30 million [client]. The research note that BBO quest experience is about 6x
  0.70 applies to other lines (Main Quests), not to the profession line [research; client].
* **Items** [client, suspend_goods.ini / Buffs_suspend.ini]:
  * BF3061 "Maltese Glory": "Gives the user 300000 Profession Exp and 300000 Sea Battle Exp".
  * DJ007082 Treasure-finder's Drawing, DJ007083 Rare Literature, DJ007084 Lost Document: "Right click to gain
    professional experience" (amount not in the client; **open question**).
  * cameback "Voyage Logbook": "a huge amount of Profession Exp" (amount unknown; **open question**).
  * BF3000-3003 Junior / Senior Skill Scroll and Manual: 1,000 / 20,000 "class exp" every 10 seconds [research secF,
    from the 0.70 client]. Duration and whether "class exp" = profession exp: **open question** (the worklevelup icon
    suggests yes).
* **Sailor bar quiz** (numtostring.ini): correct answers give "a certain Profession Exps", different per class, bonus
  for spare time, 20 questions a day; amounts **open question** [client].
* **Gates using the level** [client]: items DJ003200 Novice Double-exp Scroll "profession level 51 and below", 7090
  "profession level 60 and below, once every 3 hours", DJ007150-152 packs 1-29 / 30-49 / 50-69; instances
  (EB040701-706) 1-81, 1-81, 50-111, 50-111, 80-120, 120; daily instance quests 25-120 / 50-120; NewTask chains "Your
  profession level has reached level 20/21/23/24", "has to reach 26/27", "Profession Level 28+ / 30+"; equipment
  `NeedWorkLevel` (profession clothes 5/15/25 ... 95) [research missing_items]; Honor Arena level 100 [research secE].
  BBO adds "Only Level 10+ players ... are permitted to go sailing" [BBO chat]; that line is not in the 0.70 client.

### 4.2 Skill experience feeds profession experience [BBO; estimate on the share]

In the chat log the vocation level also rises with **no** "Vocation experience" line, right after skill experience:

```
[Upgrade] Skill promotion: [Eloquence] has risen to level 2! ... level 10!
[Upgrade] Increases land battle by 1
[Upgrade] Your Vocation level has been improved to 12.
[Upgrade] Your Vocation level has been improved to 13.
[Upgrade] You gained 100000 experience in [Eloquence]!
```

The 100,000 Eloquence experience (a quest reward) alone took the character from 11 to 13. Same again for level 14
(50,000 vocation + 50,000 Eloquence). Together with the e-book's "good at ... higher leveling speed" and the HUD bar
labelled "Skill Exp", this says: **skill experience also counts as profession experience**.

### 4.3 Curve fit [estimate, fitted to BBO chat; medium]

Skill curve in the emulator: going from skill level L to L+1 costs 50·(L+1)³ (rules.json Skills.ExperienceFactor 50,
confirmed by 2007-2009 forums [research]).

Fitting the six steps of the chat log (levels 4->6, ->8, ->10, ->11, ->13, ->14), testing 50·(L+k)³ for k = -2..+1 and
skill shares 0 to 3:

* Only **cost(L -> L+1) = 50·(L-1)³** fits, with skill experience counted at a share between **1.0 and 1.5**
  (1:1 is the simple reading; 1.0-1.5 is consistent with a "good at" bonus if that character's profession favoured
  Eloquence). The character starts the log at level 4 with 0-790 experience.
* No other k and no share without skill experience fits.
* Cross-check: IGG "March to Glory" video (2010) shows an early quest of 1,500 vocation experience leaving the
  character at level 4 [research v6, medium]: under this curve 1,500 lands in level 4 (450 needed, 1,800 for 5). The
  50·L³ curve would give level 3.
* Caveat: kill and gather experience is not printed in the chat, so hidden inflows could exist; the fit assumes none.

| Level V | cost to reach V from V-1 = 50·(V-2)³ | total from level 1 |
|---:|---:|---:|
| 2 | 0 | 0 |
| 3 | 50 | 50 |
| 4 | 400 | 450 |
| 5 | 1,350 | 1,800 |
| 6 | 3,200 | 5,000 |
| 10 | 25,600 | 64,800 |
| 14 | 86,400 | 304,200 |
| 20 | 291,600 | 1,462,050 |
| 30 | 1,097,600 | 8,241,800 |
| 50 | 5,529,600 | 69,148,800 |
| 80 | 23,727,600 | 474,628,050 |
| 100 | 47,059,600 | 1,176,610,050 |
| 120 | 82,151,600 | 2,464,722,050 |

Reading: the profession level is the skill curve shifted by two (total to reach profession level V = total to reach
skill level V-2; profession 120 = 2,464,722,050 = one skill at 118). Level 1 -> 2 costs 0 under the formula, so
either characters start at profession level 2 / get it at once, or level 2 has its own cost (**open question**).

### 4.4 What 0.70 does not tell us

The curve table, the per-skill share and the profession bonus are server-side; no 0.70 client file holds them
(searched: all ini, idres, DLL strings; technicexp.ini is a render-technique table, not experience).

## 5. Migration idea for existing characters [estimate, for the implementation phase]

Because skill experience feeds profession experience, an existing character's profession experience can be rebuilt
as the sum of its skills' total experience (share 1.0) and its level read off the curve; never lower than today's
gate value where that would lock the character out of content it already uses (decision for the implementation).
Bots: the same rule.

## 6. OPEN QUESTIONS for the web research run

1. **Experience table**: the profession experience needed per level 1-120 in 0.70 / 2007-2009 (Chinese 职业经验 /
   职业等级 升级经验 表; IGG "profession exp table"). Confirms or replaces 50·(L-1)³. What does level 1 -> 2 cost?
   Do new characters start at profession level 1?
2. **Skill experience share**: does every point of skill experience (combat, gathering, crafting, voyage, eloquence)
   also count as profession experience in 0.70? At what rate? What is the "higher leveling speed" bonus for the skills a
   profession is "good at" (EB040901-905)? Does skill experience count before a profession is chosen?
3. **Before choosing a profession**: does profession experience accumulate, and is there a level cap without a
   profession? (The quest 740 "The Birth of New Hero" asks to choose one first.)
4. **Kills**: do monster kills / sea battles give profession experience directly, apart from the skill experience?
5. **Chat text in the 0.70 IGG English client**: exact wording of "You have gained N Profession experience", "Your
   Profession level has been improved to N", and the route-point lines for Sea and Production ("Increases sea battle by
   1"?). Screenshots or videos of 2008-2009 IGG English play.
6. **Amounts** for items DJ007082 Treasure-finder's Drawing, DJ007083 Rare Literature, DJ007084 Lost Document, cameback
   Voyage Logbook; Junior/Senior Skill Scroll and Manual durations and whether "class exp" is profession experience.
7. **Sailor bar quiz**: profession experience per correct answer by class, the lucky-number bonus, the time bonus.
8. **HP/SP**: +10 HP and +5 SP per level from level 1 or from level 2? Only with a profession chosen?
9. **Level cap and over-cap**: 120 in 0.70; what happens to experience past 120 (kept, lost, shown full)?
10. **Death penalty**: does dying cost profession experience in 0.70?
11. **Display**: was the HUD bar label really "Skill Exp" in IGG 0.70 while it showed profession experience; did the
    character sheet show the experience anywhere else (Ctrl+S profession window)?
12. **Level gates by profession level vs skill**: 0.70 equipment `NeedWorkLevel` values per item (profession clothes,
    jewellery), and whether the sailing gate (BBO "Level 10+") existed in 0.70.

## 6b. Web research results (2026-12-13) and what the implementation took from them

Source: `data/game/research-070/RESEARCH_REPORT_VOCATION_BATTLEFIELDS.md`, `vocation_rules.csv`, `vocation_exp_sources.csv`
(`vocation_exp_table.csv` is empty: no per-level table was found).

* Q1 curve: **not answered**. No 0.70 / IGG table; the Chinese 2009-05 Atlantis update reduced the 1-120 costs and raised
  the cap to 150 (later version). The 740-745 quest rewards are exactly 50·n³ (rewards, not a cost table). Implementation:
  the fitted curve with 1->2 = 50 (= quest 740's reward), labelled [estimate], kept in rules.json `Vocation`.
* Q4 kills: **answered by BBO live play (2026-12-13)**: a kill prints "+N Vocation experience", 40 % of KillExp (Pheasant
  132/330, Hedgehog 77/196, gun on a Caribbean Pirate = not a "good at" weapon). Implemented as `Vocation.KillPercent`.
* Q2/Q3 skill share, pre-profession accumulation: **not answered**. Implementation keeps the BBO-log fit (share
  100 %, favoured bonus 0, accumulates before a profession is chosen, no direct kill EXP) [estimate].
* Q5 chat wording: the 2010 IGG video shows "1500 vocation EXP", "level improved to 4", "+10 maximum HP", "+5 upper SP"
  (later IGG). Implementation uses the BBO wording; sea / production point lines [estimate].
* Q6 item amounts: **unknown**; only Maltese Glory 300,000 [client]. The three "professional experience" items are not in
  the server catalog, so nothing was invented.
* Q7 quiz: client help only ("a certain Profession Exps", differs by class, eligibility level 21 in the help text);
  implementation 200 per right answer [estimate]; the gate stays research SailorBar.QuizMinLevel.
* Q8 HP/SP: +10 / +5 per level stated by the IGG preview (2008-12-23) [high]; kept "once a profession is chosen" [server].
* Q9/Q10 cap overflow, death penalty: not answered; EXP stops at the cap total, no death penalty [server].
* Q11 display: interface_main.ini binds the sheet "Level" to WorkLevel [client]; no 0.70 screenshot of the bar.
* Q12 gates: 0.70 NewTask lists profession-level quest gates 20-59 [client]; the Imperial Tomb level 80 (wiki) is undated.
* Dating: the five professions reached IGG English with New Era of Conquest (announced 2008-12, released by 2009-03), so the
  secA row placing them in v0.42 (mid-2008) is unreliable.

Implementation: docs/systems-070.md "Vocation level".

## 6c. Profession outfits and the Athens tailor (0.70)

**Tailor stock.** A [2007 Athens shop list](https://forum.donanimhaber.com/voyage-century-ehir-bilgileri-bs-tailor-shpbss-animals-trader-plants-falan-filan--12148819)
reports starter clothes and hats plus three uniforms requiring level 11 in Sea Battle,
Eloquence or Voyage respectively. These correspond to the battle, peddler and sailor
lines in the reconstructed Athens Tailor shop (NPC 106 in `data/game/npcs.json`).
This list predates the five professions. No evidence found for selling their sets at
that shop in 0.70.

**Owner's decision, 2026-12-26: shops sell profession outfits only as an option that is off by default.** Off, they stay quest
rewards and rare finds: the 2007 Athens shop list has none. On (the launcher's "More outfits and weapons in shops", asked for by
Soldier96), merchants of a few cities sell them dearly: [outfit-vendors.md](outfit-vendors.md). BBO's Athens Blacksmith and
Tailor sell articles of this kind too (pictures of both shelves, 2026-12); its shops have only the weaker "(Old)" grade.
**The glowing (tiered) weapons stay out of the shops**, with the option too: do not propose them again without a new 0.70 source.

**Quest rewards [high].** The [2009 IGG profession guide](https://www.mmorpg.com/voyage-century-online/news/profession-guide-2000068085)
confirms gear rewards during the introductory profession chain. Separately, the
0.70 `NewTask.idres` instance quest records list outfit options for both sexes
across five lines. See the generated quest reward lists for 810, 820 and 841
(ordinary clothes), 847 and 877 (superior clothes), and 848 and 878 (headgear).
Reborn's [reward selection](../src/VoyageCentury.Core/Data/QuestRewards.cs)
offers the piece of the captain's sex and profession; which piece belongs to whom: [outfit-professions.md](outfit-professions.md).
The original server's exact selection algorithm is unknown.

| Profession | Examples of the outfit line |
| --- | --- |
| Royal Military Officer | Captain's Garment and Hat |
| Imperial Guardian | Cavalry and plate armour |
| Caribbean Pirate | Ship Captain's Uniform |
| Treasure Hunter | Hide armour |
| Armed Businessman | Gowns and gem armour |

**Instance loot [high for the handbook, unverified as Reborn drops].** The 0.70
client handbook in `resource/ini/window/ebooktask.ini` lists ordinary profession
clothes and hats at the following locations. Levels describe the loot.

| Handbook entry | Instance | Outfit levels | Other relevant drops |
| --- | --- | --- | --- |
| EB040701 | Mallorca Cave | Damaged range in source | |
| EB040704 | Taj Mahal | 55–85 | Advanced clothing and hat design maps |
| EB040705 | Imperial Mausoleum | 85–95 | |
| EB040706 | Maya | 105+ | Advanced hat design maps |

The handbook gives no drop rates or specific monster assignments. Design maps
alone do not establish which recipes players could buy from a tailor.

## 7. Sources

* 0.70 client: `voyage/resource/ini/window/{interface_main.ini, ebooktask.ini, numtostring.ini, Buffs.ini}`,
  `.../suspend/data/{Suspend.ini, suspend_goods.ini, Buffs_suspend.ini}`, `resource/UI/lang/china/mapped/NewTask.idres`,
  `ini/window_template/*` (Chinese originals), `DLL/wn_3dwnd.dll`, `DLL/UILogic_Main.dll` (disassembled with capstone;
  addresses above).
* BBO 1.9: `Bounty Bay Online(ENG)/voyage/RESOURCE/ini/{WorkLevelTips.ini, window/interface_main.ini,
  window/suspend/data/Suspend_Goods.ini}`; the user's chat log `ChatRecord/ChatInfo1.txt`.
* Research: `data/game/research-070/{secA_patches_2007_2009, secB_professions_overview_and_points, secF_buffs_856_070,
  v6/rules_found.csv, bbo/bbo_quest_rewards.csv, v7/quests_found_v4.csv}`, RESEARCH_REPORT_070.md.
