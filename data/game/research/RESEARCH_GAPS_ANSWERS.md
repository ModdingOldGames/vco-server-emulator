# Research gaps (report section 8) — answers from primary sources

Date: 2026-12-04. Covers the six "Unanswered Questions" in `RESEARCH_REPORT_2007.md` section 8.
The tables are in `research_2007/tables/gaps_q1..q6_*.csv`. Columns: question, topic, item, value, status, source_url_or_file, source_date_or_version, confidence, notes.

**Sources used**
- **1.21 client:** "Voyage Century Online/voyage" (read-only), with text files dated 2007-03-06. Paths below are relative to `voyage/`. Mapped `*.idres` and English INI text store spaces as byte 0x03 or drop them.
- **0.70 client:** installed at "Voyage Century Online 0.70/voyage" (Sept 2009). It is byte-identical to the ModDB `vc_setup_0.70.exe`, which was unpacked in the scratchpad without being run. Patch 0.30→0.56 was also unpacked. Values that come only from 0.56 or 0.70 are marked **LATER-VERSION**.
- **Archived web pages:** the Wayback Machine worked this session. About 140 requests went to Wayback, 17173, IGG, 52pk, woniu and sina.
- **Client binaries:** the existing Ghidra full-decompile dumps in WSL `~/vco/out/*.c` (UILogic_Main, GameProj, VoyClient, wn_3dwnd, Core), plus ASCII and GBK string sweeps. I only read them; no code is reproduced here.

**Main structural finding.** No client build (1.21, 0.56 or 0.70) contains monster stats, NPC-ship stats, item prices, tutor fee amounts or barbette numbers. Tooltips use `${HP}`-style placeholders that server packets fill in. The tutor dialog shows a server-supplied amount with "costs [${1}]". The client contains rules text, names, IDs and some fixed fees inside NPC dialogue. Everything numeric beyond that is server-side.

## Status per question

| # | Question | Status | Key answer |
|---|---|---|---|
| 1 | Land monster HP and respawn | **still unknown** | Not in any client or archived fan DB. 0.70 `ebooktask.ini` gives spawn lists per scene, but no HP. |
| 2 | Per-level tutor fees and stunt fees | **partially answered** | Learning fees for all 16 base skills (1.21 `NpcMenuStr.ini`). There is **no per-level fee**: the tutor charges only to learn, promote at Lv31, take a title, or learn/upgrade a stunt. Stunt silver amounts are still unknown. |
| 3 | Cannon damage formula and regular NPC hull/sail/crew | **partially answered** | Player-derived formula from 2005 (below). Ammo multipliers and the cannon table are confirmed. NPC fleet hull/sail/crew is still unknown. |
| 4 | PK newbie protection level and prison amity multiplier | **partially answered** | The level number and the amity multiplier are still unknown. The term is at least 2 h for one kill and is "squared" for more kills (official FAQ). **Correction:** LandProtect and SeaProtect are item buffs against NPCs, not the PvP newbie shield. |
| 5 | Barbette HP/attack and tax % | **partially answered** | Tax is 1% of purchases in the city, credited to the guild hourly. Bids range from 10,000 to 2,000,000,000. The full siege flow is documented. Barbette HP and attack are still unknown. |
| 6 | 2007 event item IDs and letter paper cost | **mostly answered** | The 12 May Day stones are `propDJ3001..3012` (tasks -17..-28), along with the 11 event NPCs `hdnpc5101..5111`. Christmas Elk Capturing Task is -72. The 0.70 elk IDs are `IDName_Pet0410..0460`. Letter paper is `IDName00004391`; its price is not in any client. |

## Q1 Land monster HP and respawn — still unknown
- None of these contain HP or respawn data: `ini/**`, `ini/window/suspend/data/*`, `UI/lang/china/mapped/*.idres`, the MAPPED schema files, or DLL strings. The same is true of 0.56 and 0.70.
- The 0.70 `common_table.ini` and `role_prop.ini` files are only property schemas (name and type).
- 0.70 `ini/window/ebooktask.ini` line 347 ("|Monster Distribution|") lists the mobs in each scene. It is useful for checking the scene column in `sec1_land_monsters`.
- Related fact: the "Protective card" items (`IDName_DJ001521..1526`) stop land monsters from attacking first, for 3, 6, 12, 24, 48 or 96 h.
- Next leads:
  - Baidu Tieba 航海世纪吧, which was not crawled.
  - About 1,600 unfetched 2006–07 hhsj.17173 article captures. The CDX list was saved in the scratchpad as `web/cdx_hhsj17173_content2006_2007.txt`.
  - 52pk `data/111282` (人物属性).
  - Video HP bars.

## Q2 Skill tutor and stunt fees — partially answered
- **Learning fees (Lv1),** from 1.21 `ini/window/NpcMenuStr.ini` lines 311–425. The amounts are the same in 0.70.
  - Mining, Timber-felling, Planting, Fishing and Forging: 5,000 each.
  - Alchemy: 1,200.
  - Sewing: 18,000.
  - Shipbuilding: 8,000.
  - Falchion, Sword and Axe: 7,000 each.
  - Shooting and Medical: 10,000 each.
  - Block, Dodging and Shocking Strike: 15,000 each.
  - 0.70 adds prerequisites: Forging needs Mining 5, Alchemy needs Planting 3, and Sewing needs Planting 5.
- **There is no per-level fee.** The `formatstring.ini` prompts are Learn / Promote to 2nd phase / Apply title / Learn / Upgrade, each "costs [${1}]". The `numtostring.ini` sections `[SkillTutor_*]` and NpcTxt00000091–95 cover the same set.
  - Skill levels come from XP.
  - The decompiled `dlgSkillTutor` in UILogic_Main hardcodes only the Lv31 gate. The cost lists arrive from the server.
- **Rules from the client:**
  - The skill cap is 31 until promotion, then 100, with at most 8 phase-2 skills (`switchscene.ini` tip 12).
  - One stunt per 10 skill levels (`NpcMenuStr.ini` line 1969).
  - Degrading a skill costs 500 points and effacing a stunt costs 300 points (`formatstring.ini`).
- **Stunt silver fees Lv1–12: still unknown.** Web sources give only rules: the cost rises with stunt level, newbie cities teach stunts up to Lv3, and you get 1 skill point per 4 levels (IGG `getting ac=10 aid=93`, 2008 capture; `vc.woniu.com/2j/faq.htm`). `hhsj.17173.com/skill/02.htm` has no capture.

## Q3 Sea combat — partially answered
- **Player-derived formula (medium confidence).** Broadside damage ≈ guns per side × gun power (Lv1 = 10 … Lv10 = 19) × 1.4 for normal shot. Armor-piercing is 1.5× normal and super armor-piercing is 2×.
  - Source: 17173 article dated 2005-10-14, `web.archive.org/web/20060323061026/http://hhsj.17173.com/content/2005-10-14/n53_969383.html`.
  - No range or armor term is given.
- **Ammo multipliers.** The 52pk international DB matches the existing sec2 multipliers exactly.
- **2004 cannon table.** 17173 `ship/05.htm`: Lv1 costs 50 with attack 10; Lv10 costs 45,000 with attack 19. Range 150, howitzer range 195, buckshot arc 160.
- **Ship durability.**
  - Lv10 warship after the 2005 rebalance: 140 guns and 21,800 hull (17173 `zt11`).
  - Per attribute level (IGG FAQ): Maneuverability +20 sail; Weapon +10 sail and +10 hull; Structure +5 load and +40 hull.
- **Client display constants** (`numtostring.ini`):
  - Fire-anchor shot: 15% or 30% chance to anchor the target, and its max sail durability drops by 10% or 25%.
  - Bombard damage items: +15% or +30% attack, and −15% or −30% damage taken.
  - Guild sea buffs: +20, +30 or +40% cannon damage from SConsCharge; −30, −40 or −50% from SConsRecovery.
  - No client-side damage prediction was found. Damage numbers come from the server.
- **Regular NPC fleet hull/sail/crew: still unknown** in every client. Next leads: 52pk `data/111398` (船只类型), and YouTube sea-grind videos.

## Q4 PK and prison — partially answered
- **Newbie protection level: unknown.**
  - The IGG FAQ says only "You can't attack the players who are below certain level" (`web.archive.org/web/20111020101018/http://vc.igg.com/support/faq.php?p=2`).
  - No number appears in 1.21, 0.56 or 0.70. The emulator's Total < 20 remains an assumption.
- **Correction for `docs/pvp.md`.** In the client, `LandProtect` is "Protective card" (land monsters won't attack) and `SeaProtect` is "Protective flag" (NPC pirates won't rob you). Both are timed item buffs (`OBJSTATE.INI`, `Suspend.ini` lines 4798–4815, `suspend_goods.ini` lines 1316–1351). They are not the PvP newbie shield. A separate post-revive state "Revived PK Protected" (`IDName00006473`) does exist.
- **Prison term (official IGG FAQ):**
  - "at least two hours in prison if merely you kill one man … If you kill several people, the imprisonment time will be squared."
  - The term "relates to your Amity Degree with the country". **The multiplier is unknown.**
  - The best lead, 17173 `zt/zt12-2.shtml` (the 2006 prison-rules change), is listed in CDX at 20060613152726 but returns 404. I retried it today.
- **Notoriety:** attacking a player with notoriety 0 gives +1, and a kill gives +2. Anyone with notoriety above 0 is attacked by guards and imprisoned. The ways out are breaking out, gambling, or serving the term (IGG `ac=157 aid=91`, 2008).
- **Nation amity (2004 beta, 17173 `zt2-1`):** killing an NPC sets amity with its country to −1, with a floor of −100. The killer gains amity with an enemy country of up to 10× the NPC's importance.
- **LATER-VERSION (0.56 and 0.70):** "Arrest warrant" (`DJ003196`) imprisons a red-name player with notoriety above 9 for 1 h. "Merchant Alliance's most Wanted" (`DJ007406`, 0.70 only) jails a member for 1 h.

## Q5 Siege and tax — partially answered
- **Tax: 1%.** IGG says "1 of the silver coins that each player spends on purchasing the articles from the city will belong to the regnant guild"; the % sign is missing. Tax is added to the guild fund hourly.
  - Source: `web.archive.org/web/20080618020606/http://vc.igg.com:80/getting/index.php?ac=157&aid=92`.
  - The 1.21 trade window's Tax 1% column agrees.
- **Bid range: 10,000 to 2,000,000,000.** The Chinese template says 20亿; the English 1.21 and 0.70 `TextList.idres` CtrlT00000306 mistranslates it as "10 hundred million".
- **Requirements:** the applicant is the leader of a level-5 guild (level 3 on the 2005 test server), who is not running a siege elsewhere. The current holder cannot bid on its own city, the two guilds must be hostile, and only the guild fund can be used.
- **Phases:** Election, Preparing, Reconnoitering, then Battling. The first default schedule was Athens, Saturday Feb 3 2007, battle 19:01–21:00.
- **Battle rules:**
  - Up to 100 invited allies.
  - The emplacement fires at attackers only, and its durability fully recovers after each battle.
  - Attackers win by destroying the emplacement or the command flag. Defenders win by destroying the depot-ship flag or by holding until time runs out.
  - Siege cities are the 11 entries in `AttackCity.ini`.
- **Holder rewards:** a statue, a title symbol, mercantile value, special NPC items, and the right to expel players and change the city's PK rules. The 2012 capture prices Athens Curfew and Enforce Martial Law at 5,000,000 each.
- **Barbette HP and attack: unknown.**
  - The client has only the labels "Military Barbette:" and "Barbette Durability:" (guild Military tab). A guild raises these with industrialization.
  - The namelist has 10 guild-barbette tiers (`IDName00011081..11090`, Challenge … Ballyhack) and a "<Port> Barbette" entry per port.

## Q6 Events and letter paper — mostly answered
- **May Day ("Task of May 1st"), in both 1.21 and 0.70:**
  - The 12 stones are Wild, Silver, Fire, Power, Bronze, Nature, Forest, Sea, Steel, Silk, Black and Sunlight Stone (`propDJ3001..3012`). Tasks `[-17]..[-28]` in `ini/window/Tasks.ini` each ask for "Stone of X".
  - Tasks -29 to -43 are the trade-in tasks: Symbol of Friendship (a team of 5 to the Beijing palace), Faraway East, Courage Proving, Fortune of Land, Research on Seeds, and others. Their full item lists are in the CSV.
  - The tasks are run by the 11 event NPCs `hdnpc5101..5111` (Rich sea magnate … Friendship ambassador). The client has only key names; the server's numeric item IDs are not in it.
- **Christmas Elk Capturing Task** (`Tasks.ini [-72]`): Santa's six sled elks are missing; catch them in city suburbs around the world.
  - 1.21 has no elk monster names.
  - 0.70 names six elk pets, Healthy, Witty, Honest, Brave, Elegant and Virtuous elk (`IDName_Pet0410..0460`, whistles `call0191..0196`). They are in the Stockholm, Oslo, London, Hamburg, Reykjavik and Beijing suburbs (LATER-VERSION).
  - The 1.21 Christmas content also includes quest chain 800 (Santa at Athens Port and the Beirut Church priest), plus presents, costumes and Christmas Flame (1)–(10). The IDs are in the CSV.
  - The Dec 2008 IGG "Santa Claus' Trouble" event (`DJ007030..7035`) is LATER.
- **Letter paper:** "Ordinary letter paper" (`IDName00004391`, 普通信纸); one sheet is used per letter.
  - The 0.70 newbie quest says to buy one from the Alchemist.
  - **The price is unknown:** no client has it, and only low-confidence web snippets say it is sold by the Algiers Alchemist and item stores.

## Needs re-checking for the 0.70 target
- Everything cited from 1.21 above is still present in the installed 0.70. I checked Tasks.ini (May Day and elk tasks), `propDJ30xx`, `IDName00004391`, the protective cards, CtrlT00000306, `IDName00006473`, the guild barbette tiers, `[FireAnchor]`, the tutor prompts, AttackCity.ini with 11 cities, and Christmas chain 800.
- The learning fees are identical in 0.70.
- 0.70-only content to import: Arrest warrant, Most Wanted, `ebooktask.ini` (skill SP costs, monster distribution, quest rewards), the 0.70 May Day quest 951 (Peter Johnson, Bombay), and the 2008 Christmas Trust items.
- If `docs/pvp.md` is reworked for 0.70, the LandProtect/SeaProtect correction above should go in.

## Dead leads (2026-12-04)
- `hhsj.17173.com/zt/zt12-2.shtml`: the capture is listed but returns 404.
- `hhsj.17173.com/skill/02.htm` and `npc/npc.htm`: no usable capture.
- `vc.igg.com`: unreachable live. The CDX `news/` 2007 query timed out after 60 s.
- `hhsj.52pk.com`: 403 live.
- `moddb.com`: 403 to curl; it works in a browser.
- Not tried: Tieba, CommonCrawl and archive.ph.
- The full URL log is in the scratchpad at `web/_url_log.txt`, which is temporary.
