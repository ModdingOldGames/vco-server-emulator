# 0.70 dialog systems: routes, work stunts, auto skills, fleets, auction, sailor bar, colony talents/taxes/sieges, arena teams

Server side of the 0.70 client's newer dialogs. The **command words are the client's own** (format strings of
`UILogic_Main.dll` 0.70 [RE], listed in protocol.md 12.5); what each dialog *reads back* was decoded later [RE of the
0.70 UILogic_Main / wn_3dwnd by other agents] and is fed by the server (section "Window feeds (decoded)"); system
messages stay as replies for bots and the text twins. Every word also works as a text command (`/cmd <line>`) for players and bots. Numbers are
**[server]** unless marked. Code: `Sessions/ClientSession.Systems070.cs`, `Sessions/Systems070Directories.cs`
(fleets and auction lots, persisted next to the guilds file as `systems070.json`), `Data/WorkStunts.cs`,
`Commands/Commands/Systems070Commands.cs`, `Sessions/ColonyDirectory.cs`, `Sessions/ArenaDirectory.cs`.
Tests: `Systems070Tests.cs`, `Content070Tests` (colony), `BuffTests`.

## Skill development routes and work stunts

* `SelectWork 1-5` [RE: the route dialog's five btnSelect buttons send "SelectWork n"] stores the route (property
  **WorkType**): 1 Regius (royal) Army, 2 Cross Army, 3 Sea Rover, 4 Hunter, 5 Weapon Dealer [RE: the route windows
  dlgRegiusArmy/CrossArmy/SeaRover/Hunter/WeaponDealerSkillRoute].
* The **work stunt tree** comes from the client's hover texts (`Suspend.ini` WORK_USKILL_*, via catalog-tooltips.json):
  `WORK_USKILL_X` gives cost, cooldown and effect ("Cost 100 SP, Cooldown 3 minutes. Increases cannon hit rate by 10 % over
  30 seconds"), `WORK_USKILL_X1` the tree data ("Requirement: Level 5 Powder Knowledge", "Highest level:5", "Skill
  type:active skill", "effect duration:30 seconds") [client text, parsed]. 0.70: about 120 stunts.
* Learning costs **route points**: one point of the stunt's pool per level. The points come from the **profession level**
  (the vocation level, section "Vocation level", at most 120) by the profession's schedule (0.70 ebooktask [EB040901-905], research-070 secB
  [high]; research070.json Professions): Royal Military Officer (1) 20 land / 35 sea / 5 make at level 120, Imperial
  Guardian (2) 35 / 20 / 5, Sea Rover (3), Hunter (4), Weapon Dealer (5) 28 / 28 / 5; e.g. land +1 at levels 3, 6, 9, 12,
  15, sea +1 at 18, 21, 24, 27, 30, make +1 at 21, 41, 61, 81, 101. No route chosen: no points. A chosen route also adds
  +10 max HP / +5 max SP per profession level. Each pool minus the levels already spent in it. (Before the import:
  skill level / 2 [server].) The five 0.70 dlg*SkillRoute.xml windows determine each pool. Across all professions
  SeaWnd contains 50 distinct skills, LandWnd 59 and ProduceWnd 15 (WORK_MAKE_*). The route window's btnSure sends `WorkUSKill <KEY> <n> ...`;
  the text twin `WorkSkill <key>` raises one level through the same rule (silver is no longer taken). Keys have no
  trailing digit: the windows name tooltip variants (suspend="WORK_USKILL_PJGL3"), the server strips the digit. Learned stunts are UniqueSkill rows: active ones get a Command-window icon (land or sea grid by
  their text) and `UseUniqueSkill <row>` uses them: SP, cooldown (`UniqueSkillReload`), and the **buff of the same title**
  (e.g. Fusillade -> BF0030, First Aid -> BF0311) for the stunt's duration. Stunts without a buff of their title only cost SP.
* Ways to the route window: Ctrl+S (0.70 HOTKEY_SKILL; the client's keys are fixed), since 2026-12-26 a "Profession skills"
  button in the Skills window (the wheel's Skills) with the key in its tooltip, and one chat line at a level-up that brings a
  point (Soldier96 UI-12) [server / OpenVCO].

### What the trees ask for (SKILL-11, 2026-12-26)

Each profession has its **own** variant of a skill's text (`WORK_USKILL_X1`-`X5` = WorkType 1-5), and they differ in the
requirement and the highest level (Damage Control goes to 5, 5, 3, 3, 2; Mind's Eye asks for 10, 10, 15, 5 points).
`Data/WorkStuntTree.cs` reads all 180 variants [0.70 client text, parsed]; the route windows show exactly those skills.

* "10 points Land Battle skill", "10 Sea Battle points", "Sea fight Skill 15" are **points**, not the level of the Sea Battle
  skill: the Chinese texts say 陆战技能点 / 海战技能点 throughout [0.70]. They must be **spent on that page** before the level being
  bought; points merely earned do not count [server reading: that is how such a tree works, 0.70 does not say it outright].
* A confirmation is checked as a whole, a level at a time in whatever order the tree allows, so the order of the clicks does not
  matter. If anything in it stays locked, nothing is learned and the message says what is missing.
* Learned levels stay, also those above the profession's highest level or below a requirement; only the next level asks.
* Two texts of the Armed Businessman (Improved Fortification CTQH, Strengthen Sailor SSQH) name the skill itself; the Chinese ones
  name the one before it (FQH 5, CTQH 5), which is used.
* The production page asks for nothing.
* `usRoute` tells our client the tree, which fades locked skills and names the reason. The 0.70 client ignores it; the server refuses.
* Party bots with the Medic or Guard part learn by the same rule.

Points to be spent on the page first, per skill:

| Profession | Skills |
|---|---|
| Royal Military Officer | SJJQ 15, XLPJ 30, PJGL 10, JS 15, MZJ 30, YJCL 10, SGZS 15, ZHG 30, SJZW 10, XY 10, ZZ 10, DBJ 5, CX 10, XZ 10, LD 15 |
| Imperial Guardian | TJ 1, JIANSHOU 10, YJCL 5, SGZS 10, TB 15, SJZW 10, DHZJ 10, TFZL 10, XY 10, ZZ 10, DBJ 10, CX 10, CJ 10, NM 10, NUMANG 20, LD 30, QD 20, DZ 30 |
| Caribbean Pirate | PJGL 5, SJJQ 10, LS 20, QHZJ 20, YJCL 10, SGZS 15, DHZJ 10, TFZL 10, JZ 10, XY 15, ZZ 15, NUMANG 10, XFZ 20, CZ 25, CJ 15, NM 15, BJ 20, ZH 25 |
| Treasure Hunter | SJJQ 10, QHSL 5, CJB 10, SLYS 15, QHQS 20, YJCL 10, SGZS 15, XY 5, ZZ 5, SQZW 10, SCZY 15, WXSJ 20, SP 10, KB 15, MH 20 |
| Armed Businessman | YJCL 5, SGZS 10, SQZW 10, WXSJ 15, QTZL 15, XZ 5, SP 10, WW 20, SH 20, NJ 25, YY 10 |

Tests: `SkillPointGateTests`.

## Vocation level (profession level with its own experience) (2026-12-13)

The 0.70 "profession level" (BBO "Vocation", Chinese 职业等级 / 职业经验) is its own counter, not a skill. Code:
`Sessions/ClientSession.Vocation.cs`, `Data/VocationRules.cs` (rules.json `Vocation`), `Population/RecordProgress.cs` (bots).
Tests: `VocationTests`. Research: `docs/research-vocation-070.md`, `data/game/research-070/vocation_*.csv`.

| Rule | Value | Label |
|---|---|---|
| Counter | `CharacterRecord.VocationExp` (all experience; -1 = not migrated); level read off the curve | [server] |
| Client display | `WorkLevel` = HUD portrait number, character sheet "Level", the level over the head; `WorkExp` / `WorkExpMax` = HUD bar `track_mainskillload` (tooltip "Skill Exp:n/m", numtostring [CommonUse] 25) | [client RE: interface_main.ini, wn_3dwnd] |
| "Level" property | stays the total skill level (other windows read it) | [server] |
| Max level | 120 (Chinese Atlantis 2009-05 raised it to 150: later version) | [research: sina 2009-05-27, high] |
| Curve | rules.json `Vocation.ExperienceToNext` (119 steps): 1->2 = 50, then cost(L->L+1) = 50·(L-1)³; total to 120 = 2,464,722,100 | **[estimate]**, see below |
| Quest "Profession Exp" | quest key `PROFESSION` -> vocation EXP (before: the highest skill) | [client: NewTask.idres reward strings list Profession EXP next to Eloquence EXP] |
| Monster kills | the killer gets `KillPercent` 40 % of the monster's KillExp (rounded down) with the gain line and floater; teammates in the scene get PartyExperiencePercent of that, as of kill EXP; `FavouredSkillBonusPercent` on top when the killing weapon's skill is one the profession is good at | [BBO live 2026-12-13: Caribbean Pirate with a gun (base rate), Pheasant 132/330, Hedgehog 77/196; 40 % gives 78 for the Hedgehog, the 1 off is unexplained]; party share [server]; favoured rate **[not measured yet]** |
| Hunting far below one's level | **Reborn's own addition, not 0.70**: no 0.70, period or BBO source has it (BBO paid a level 41-43 captain a level 1 Hare in full). Owner's decision 2026-12-26. From weapon skill 30, a monster more than 8 levels below the skill of the weapon in use pays 5 points less of its skill and vocation EXP a level, never under 10 % (rules.json `Skills.LevelGap*`). Each party member by his own weapon; bots the same. Silver, spoils, quest kills and a pet's own battle EXP stay whole. Left out: bounty targets (the sheet is written for the captain) and boarding decks (the crew fights with his own strength). Told once in chat per place and visit | **[server, owner]** |
| Skill EXP share | every point a skill takes (not when capped, not fighting EXP: kills pay directly) also counts, `SkillSharePercent` 100; `FavouredSkillBonusPercent` 0 ("good at" skills listed per profession, bonus unknown) | **[estimate: BBO chat fit]**: ChatInfo1.txt lines 58-72, a 100,000 Eloquence quest reward alone took Vocation 11 -> 13 with no Vocation line; 40-80 % gives only 12, so the coordinator's 40 % suggestion was not taken for non-kill skill EXP |
| Items | `Exp:PROFESSION` buff instants (Maltese Glory BF3061 "300000 Profession Exp") | [client Buffs_suspend.ini] |
| Sailor bar quiz | `Vocation.QuizExperience` 200 per right answer (was Navigation EXP) | [client: RiddleQuizHelp "a certain Profession Exps"]; amount **[estimate]** |
| HP / SP | +10 max HP / +5 max SP per level, once a profession is chosen | [IGG preview 2008-12-23 high; 2010 video] |
| Route points | research070 Professions schedules by vocation level (see "Skill development routes") | [client ebooktask EB040901-905] |
| Gates | quest MinLevel/MaxLevel and Level steps, instances, Honor Arena (100), quiz, route points: `ProfessionLevel` = vocation level | [client NewTask "Your profession level has reached level N"] |
| Chat | direct grant: "[Upgrade] You have gained N Vocation experience." + floater "+N Vocation EXP"; per level: "Increases land battle by 1" (when the land pool rises), "Your Vocation level has been improved to N.", "[maximum HP]+10", "Upper limit of SP +5" (the last two with a profession) | BBO wording [BBO chat ChatInfo1.txt]; sea / production lines "Increases sea battle by 1" / "Increases production by 1" **[estimate wording]**; 0.70 itself says "Profession" |
| Skill share | no chat line, no floater (the BBO log prints none for skill EXP) | [BBO chat] |
| GM | `/vocation`, `/vocation <level>`, `/vocation exp <n>` | [server] |

**Curve reasoning [estimate].** No source gives a per-level table (vocation_exp_table.csv is empty). The BBO chat log
(six level-ups with known grants, ChatInfo1.txt) fits only cost(L->L+1) = 50·(L-1)³ with skill EXP counted at 1.0-1.5;
taken literally that makes 1->2 free, so 1->2 is set to 50, which is also what the first profession quest 740 "The Birth of
New Hero" pays (the 740-745 rewards are 50·n³: 50, 400, 1,350, 3,200, 6,250, 10,800 [client NewTask]). With it the 2010
IGG video still fits (1,500 vocation EXP from level 1 -> level 4: level 4 starts at 500, level 5 at 1,850) and the BBO log
still fits (start level 4). 50·L³ was rejected: it puts 1,500 EXP at level 3. BBO numbers were not raised or cut: the fit
uses the log's own amounts, which match the 0.70 quest rewards (740-766 identical in 0.70 and BBO).

**Level 30 conflict (route points).** EB040901 / 902 list an extra award "at level 30" on top of the every-3 list; counted
literally the totals overshoot the stated 20/35/5 and 35/20/5. research070.json gives no extra award at 30, which matches
the stated totals at 120 (tests: `Research070Tests`).

**Migration [server rule].** A record from before this system (VocationExp -1) gets, once at login or when a bot record is
first read: VocationExp = max(sum of its skills' total EXP × share, total to reach its highest skill level). So nobody's
vocation level is below the old "profession level" (= highest skill) and no unlocked content gets locked.

**Not reachable yet.** Treasure-finder's Drawing / Rare Literature / Lost Document (DJ007082-84, "Right click to gain
professional experience", amounts unknown) and the Voyage Logbook are not in the server's item catalog; no amount was
invented. Gathering, crafting, trading and voyage EXP reach the vocation only through the skill share; kills pay directly (above) and their skill EXP is not shared again.

**Bots** follow the same rules (`RecordProgress.GainQuestExperience` / `GainExperience` share, kills `KillShare` without the share, `VocationLevel` gates).

## Pet bar auto skills

`csAddAutoSkill <key> <slot>` / `csRemoveAutoSkill <slot>` [RE: "%s %d" / "%d"] belong to **dlgPetShortCut** (4 slots
0-3), not to player auto-play. The server keeps the four slots (a learned special skill each), confirms with
`scSkillSet 1` and `scSkillUpdate a,b,c,d`, and still uses the first ready one while the player auto-attacks [server]. Automatic skill practice came from
item-mall practice scrolls only, so the server gives no practice experience (docs/buffs.md).

## Captain fleets

A fleet is a named group of up to **20** captains under one captain, founded **inside a guild** for **100,000** silver (the
fleet's first fund), at most **10 fleets a guild**; every day at **20:00** the fund pays **10,000** upkeep, and a fleet that
could not pay **3 days** in a row disbands (research-070 secF #0, vc.woniu.com/jjzl/jd.html [high];
`Systems070Directory.TickFleets`). Separate from the own-ships fleet window. Words [RE formats]: `AskFleetOpen <fleet>` (captain: toggles recruiting; without a fleet the text twin founds one, after a yes to the price),
`JoinFleet <name>` (apply; no name = the fleet list window), `AskFleetJoin <fleet> <player> 1|0` (captain or vice admits/
refuses), `AskFleetKick <fleet> <player>`, `AskFleetQuit <fleet>`, `AskFleetDismiss <fleet>`, `AskFleetInstate <fleet>
<player> <job>` (0 member, 1 vice captain; 2 = hand the fleet over [server]), `AskFleetModifyBulletin <fleet> <text>`,
`AskFleetInfo/MemberList/MemberInfo/QueryBulletin/ApplyerList`, `AskFleetState` (fleet list). Members carry **FleetName**
(visible to others); **FleetOpen** = 1 while the own fleet recruits. `ChangeCaptain <name>` is the *team* page's
promote button and hands the party lead over (TeamDirectory.ChangeLeader). Persisted.


## Oslo Fleet Contention (research secF #1 [high])

`Sessions/FleetBattleDirectory.cs`. Captains' fleets fight over **20 bases** on the water off Oslo (Oslo Offshore 1001003):
a **Devil base scores 1 point** a tick, a **Hades base 5**. The captain or vice captain registers the fleet with the **Fleet
Contention Envoy** in Oslo City (server NPC 959999, options 732 register / 733 standings; text `Arena fleet join` /
`Arena fleet`). The battle opens on its weekly slot when at least two fleets are registered (Sunday 21:00 for 60 minutes
[server]; `Research070.Fleets.ContentionDays/Hour/Minutes`); the bases lie on open water in two rings round the offshore
spawn, spread so 4 of the 20 are Hades bases [server]. A base belongs to the only registered fleet with a ship within 30 m
of it (contested or empty bases keep their holder); each held base scores every 60 s [server]. At the end every fleet adds
its points to its **Fleet Glory** and the winner's **Fleet Fund** gets 1,000,000 silver [server]. GM `/fleetbattle
start|stop|status`. Test `Gaps070Tests.The_Oslo_Fleet_Contention_scores_Devil_and_Hades_bases_and_pays_glory_and_fund`.

## Auction house

Window dlgLeaveExchange (feeds below). Fixed price **per piece**, the buyer chooses how many; 10 lots per seller, 7 per
search page (the window's 7 rows); 24 or 48 hours, then the article comes back as a parcel from "Auction House" (mail
window, online or not; checked on every auction word and at world entry); the seller is paid into his bank (online or
not) minus a 5 % cut; silver only (pay type 4, points, is refused). Trade goods in the cabin are refused: a lot taken back or
bought in another city would carry them there without the ship (`TradeGoodsStorageTests`). A purchase of 100,000 silver or
more in all names the total and asks once [server]; the lot must still have the price and the pieces he was asked about. Persisted. Text twins: `AskPostSellPut <view>
<index>` consigns a bag slot (instead of the cursor drop), `AskPostSellModify <Index> <price>` reprices at once.

## Trade goods: bag, cabin and travel

- A stack that was **bought** from a Trader has a cost (`ItemStack.Cost` > 0, `ClientSession.Bought`); gathered, looted,
  crafted and quest goods have none. Merging never makes a bought stack free (`MixedCost`).
- Bought goods lie in the cabin and leave it only by sale or a hand-in. Salvaged ones have no cost: they may be sold and handed
  in from the cabin, or taken into the bag beside the Docker (for crafting, the storage, the mail, a trade), but not at sea
  [server, 2026-12-25]. Goods found on land stay in the bag, where the Trader buys them too, without Eloquence experience.
- **Found goods at half price** (owner's decision 2026-12-26, `FoundGoods`): Wool, Pilose Antler, Hide, Rhinoceros Horn and
  Beer that dropped or came as a reward carry a mark (`ItemStack.Found`). A Trader pays half the list price for them (96, 188,
  123, 217, 58), without distance premium, fashion, amity, Eloquence bonus or tax. The mark goes along through trade, booth,
  auction, mail, warehouse, account storage, pet bag, ground and cabin, and marked and unmarked pieces never share a slot. No
  mark and so the full price: goods from a Trader (they never leave the cabin), cargo salvaged at sea, and everything in saves
  from before the mark. Buying at a booth does not remove it: a purchase list beside the Trader would turn found Wool into
  bought Wool. The tooltip names the price (`CostIn`, with `IsOk` 1 for a piece without the mark). Bots pay at most that price.
  Wool may stand on a booth's purchase list; the other trade goods may not.
  Exception: the original 0.70 client sells from the cabin cells of its Trader window only, so there the goods in the bag
  move into the cabin when the window opens, as many as the ship can still load.
- **Found high-level gear at a tenth** (owner's decision 2026-12-26, `FoundGoods`): the 59 high-level weapons and clothes (49 drop from
  monsters) follow the same mark. A shop pays a tenth of the normal piece's price for a found one (Panheaded Axe 58,500, before
  585,000), but at least what a full repair costs and never more than before. The floor counts for finds of skill level 17 and
  below; Cutlass, Infantry Falchion and Broad Axe stay at 1,300, which never covered a repair. Drop rates and monsters are
  unchanged. Pieces bought, made by players or from saves before the mark keep their price. The tooltip names the price of a find
  (`CostIn`, `IsOk` 2), also at a booth, in the auction house and in a trade. Bots pay no more than a shop, at a booth and in the
  auction house (`FoundGoods.BotMayPay`). BBO paid 10 % of the normal price for High-Level Espandon Sword, Accurate Breech-loading
  Gun and Light Western Sword. `FoundGearTests` reckons every number again from the catalogue.
- **What weighs on whom** (0.2.0): the ship's load is what lies in the ship: Equip, Article (with the provisions) and cabin
  (`ClientSession.ShipLoad`). Whatever is in the bag weighs on the captain; a trade good there at most 0.5 a piece
  (`ItemCatalog.FoundGoodsWeight`), in the cabin its full weight (Wool 30). Up to rc12 goods in the bag filled the ship:
  a player's 11 Wool made 330/330 and stopped his spoils. 0.70 left no source for the rule. BBO has both forms of the same
  article: Wool from an animal is a material in the bag of weight 0.5 (one piece picked up raised the captain's load
  from 141.7 to 142.2), Wool from a trader is cargo in the cabin of weight 30 (31 records). Reishi weighs 0.5 there,
  Pilose Antler 1.0, Sisal Hemp 2.
- Both storages and a pet's bag count a trade good at its bag weight too (next version after 0.2.0; until then at the full weight, so the
  basic warehouse was full with 4 pieces of Gold). Nothing gets heavier, so what is stored stays. Gold (weight 125) is both a
  Trader's bale and the level 8 metal a player smelts; the rebuilds to tiers 8, 9 and 10 take 150, 170 and 200 pieces from
  the bag. Bought Gold stays in the cabin at 125 and cannot become light Gold
  (`FoundGoodsTests.Bought_gold_never_becomes_light_gold`). In recipes as well: Wool, Hide, Ginseng, Reishi, Coffee and
  Pure White Lotus.
- Because goods in the bag are light, bought ones may not come out of the cabin, and salvaged ones not at sea: the bag would be
  a second hold. Crafting takes materials from the bag alone (Gold is in 90 recipes), so salvage must reach it in port.
- A captain above 90 % of his load walks, is told why once per crossing and at world entry (`SayTooHeavy`, not bots, not at
  sea), and never stands still; no weight keeps him from picking up, selling, storing or
  throwing away. A starter carries 40 of 100 himself and runs with 100 trade goods in the bag; 200 make 140
  (`QuestLoadTests.Two_hundred_wool_slow_a_captain_and_never_stop_him`).
- A bot's finds lie in its bag at the same weight (`RecordProgress`); its cargo counts against the hold as a player's.
- *Return home* and the pet's Sense are refused with bought goods aboard, except inside the same city
  (`ClientSession.GoodsTravel.cs`). Nobody is trapped by it: from an instance or the Roman Arena the captain comes out
  where he went in, and where no way on foot leads to a Docker or a berth he goes home with his goods.

## Sailor bar quiz

Questions are built from the world's data (which port's trader sells a trade good, four ports to choose from); a right
answer pays 1,000 silver and 200 Navigation experience. The 0.70 window runs 20 questions per `csQuizSubject` (feeds
below); the text twin (`csQuizSubject` from a beta client, or `csShowSailorBarWnd` without arguments) asks one question
as a system message, answered with `csQuizAnswer <id> <1-4>`. The boat race (game type 0) runs on its own schedule:
section "Boat race" below.

## Unions

`AskUnionInfo`, `AskUnionQueryBulletin`: still answered with silence (no guild unions on the server).

## Colony development talents, taxes, sieges (extends docs/instances-colonies-arenas.md section 4)

* Development routes: a leader/vice leader spends a development point (one per level-up) on an **item** of a direction's
  route (0.70 dlg*DevRoute windows, feeds below) up to the item's **true highest level** (1, 2, 4 or 5) once its
  **prerequisite** is met (e.g. Advanced R&D needs Blueprint R&D 1, Reduced Tax needs Professional Supply of Goods 3;
  research-070 secD, Suspend.ini [high]); a direction's talent level is the sum of its route's item levels (effects:
  Commercial Financing adds 1 % / 3 % of the members' purchases to the fund [research high]; Military counts each defender
  kill 1 + level/2 times in a siege [server]). `Colony talent [Industry|Commerce|Collection|Military]` (text twin) develops the first item of the
  route that is not at its highest level; older colonies' talent levels are spread over the items once.
* `Colony tax <0-10>` (leader): the colony collects that share (+ Commerce) of its guild members' shop purchases into its
  fund; the buyer pays the shop price as before (the share is the NPC's).
* `Colony siege <colony>`: a guild leader pays 1,000,000 (asked first [server]) and besieges another guild's colony for 120 minutes (research-070
  secD #5 "typically 2 hours" [high]; was 30 [server]): the two
  guilds may fight in its scenes (locked or not, without PK switch or notoriety), kills are counted; attackers with more
  kills plunder 20 % of the fund into their guild fund; then 24 h of peace. World-wide announcements at the declaration
  (the start day in English whatever the host culture), when a declared siege's window begins ("The siege of X begins: A
  attacks, D defends. It lasts until hh:mm; the side with more kills wins.", ColonyDirectory.Tick, SiegeAnnounced) and at the
  end. GM for live checks: `/colonysiege guild <name>` (a level-5 guild led by the GM, no supporters or fee), `/colonysiege rival [guild]` (another guild gets a level-1 colony with a 2,000,000 fund),
  `/colonysiege start <colony> [minutes]`, `/colonysiege defend <colony> [n]` (Guard bots of the owner), `/colonysiege end
  <colony>`; checked live in the original 0.70 (AUDIT 102: 3:2, 400,000 plundered).

## Arena team matches (extends section 5)

`Arena team land|sea` by a party leader (2-5 members, all in the open world) queues the party; the next queued party of the
same size is the opponent; only 2v2 and 5v5 parties (Glory Arena modes 1v1/2v2/5v5, research-070 secE #1 [high]). Both parties enter one arena copy (each side in a row); team mates cannot hurt each other; a
knocked-out fighter is healed and sent home; the side with nobody left loses. Winners get 15 arena points and 10,000
silver each, losers 0 (Glory Arena: a defeat deducts nothing); at the time-out after 5 minutes the side that dealt more damage
wins, even damage is a draw (research-070 secE #2 [high]). Solo matches are best of three rounds, each with 60 s of
preparation (no blows count) and 5 minutes of fighting; a knock-out or the higher damage at the time-out wins a round
(`ArenaDirectory.SoloRounds` / `PrepSeconds`). Finished matches (solo and team) are kept (500 newest,
systems070.json) for the arena windows (feeds below).

## AUDIT 60 fixes in this round

* `/go 1602401` (and any land arrival off the walk patch, e.g. scenes with no link in) lands on the nearest walkable cell;
  arena fighters are placed on open ground.
* Scene links from outside into colony scenes 1701-1704 are refused ("reached through a Colonial Minister"); GM `/go` stays.
* Monsters generated onto the very same spot (62 groups) are fanned out at load (golden-angle ring, 1.6 units).
* 1602303 The Cave of Flames gets 8 Sealed Firewolves (namelist FightNpc03001; leader level 100), the unnamed 1602201 8
  Cave Lizards, the Giant Ship floor (1601024) Hilton Lace for journal 696 [server, low: nobody is placed there by the data].
* `/exp <amount>` gives the weapon skill experience and confirms; `/exp <skill> <amount>` too; `/money` confirms.
* Hulls 2011061-063: every ship object of the client (old and new) has `MODELNAME = Other_00000021` ("Hull"); ship names
  come from the server's ship types, and no ship type uses the three new hulls yet. Not changed.

## Window feeds (decoded)

What the server sends so the original 0.70 client shows the data in its own windows. **Evidence**: RE of the 0.70
UILogic_Main.dll / wn_3dwnd.dll (format strings, verb handlers, table registrations; done by other agents, confidence as
given there) and the install's `resource/UI/main/dlg/*.xml` (button names, grid rows). General rules: a 0x1b script line
`ChatPackets.Script(objectId, text)`; a dialog's verb handler gets the verb and everything after the first space and splits
that itself, so `sc*` verbs carry no 0x08 (except `scMatchLayUnit`) and space-split fields carry no spaces (words joined
by 0x03). wn_3dwnd text tables: `ut <table>\b<cell0>\b...` add/update (a second ut of a key raises a counter, so rows are
cleared with `ct` before a list is re-sent), `dt <table>\b<key>`, `ct <table>`; key = column 0; object id 0 (only table 10
is per object). New watched properties are appended to `data/game/properties.json`: WorkType, SeaPoints, LandPoints,
MakePoints, dictate, AutoSkillLock (U32), ADD_US_YLZS/YHCS/QD/JJ/XFZ/SSLK (U8), AutoSkillList (String) [RE: read lazily,
a missing name reads false]. Code: `ClientSession.Systems070.cs`, `ClientSession.Feeds070.cs`, `ClientSession.Outfits070.cs`,
`ClientSession.Arena070.cs`, `ColonyDirectory.cs`, `Systems070Directories.cs`. Tests: `Feeds070Tests.cs` (0.70 headless
client, asserts the exact lines, table rows and views).

### Skill routes (dlgSkillInterfaceMan, dlgSelectWork, dlg*SkillRoute)

| sent | when | layout |
|---|---|---|
| `PopSelectWorkWnd` | `SelectWork` (no number), `WorkSkill` (no key), NPC option **650** "Development routes and special skills" (skill tutors, Apothecary), after `SelectWork n` | no args; WorkType 0 opens dlgSelectWork, else the route window of that type |
| property WorkType | route chosen | 1 Regius Army, 2 Cross Army, 3 Sea Rover, 4 Hunter, 5 Weapon Dealer |
| properties SeaPoints / LandPoints / MakePoints | world entry, window open, after learning | free points of the page (rule above) |
| properties ADD_US_<YLZS,YHCS,QD,JJ,XFZ,SSLK> | same | bonus levels shown as "level+bonus": 0 [server] |
| `usRoute` / `usRoute+` | before `PopSelectWorkWnd` once a profession is chosen (ours; the 0.70 client ignores it) | four words a skill of the profession: key, highest level, points to spend on its page first, `key=level,...` or `-` |
| client table UniqueSkill (18) | after learning (SendSkillState) | col 0 Name = WORK_USKILL_*/WORK_MAKE_* key, col 1 Level (no row = 0) |

Client words: `SelectWork 1..5` (sets WorkType, answers PopSelectWorkWnd), `WorkUSKill <KEY> <levels> <KEY> <levels> ...`
(btnSure: all checked first, then spent together).

### Pet bar (dlgPetShortCut)

| sent | layout |
|---|---|
| `scPetShow` | object id = the pet's object id (100000 + owner object id); sent with the pet's spawn (summon, scene entry) |
| `scPetHide` | object id = the pet; on rest and when the pet runs away |
| buttons | btnPetAttack / btnPetDefend / btnPetFollow send `PetCmd Pet_Attack` / `Pet_Defend` / `Pet_Follow`; a click on the photo sends `PetWindow` (dlgPet, docs/pets.md) |
| pet properties | Photo (the pet model number [server, low]), HP, MaxHP, dictate (0 follow, 1 attack, 2 defend; set by PetCmd Pet_Follow / Pet_Attack / Pet_Defend), AutoSkillLock 15 (all four slots open [server]), AutoSkillList `a,b,c,d` |
| `scSkillSet 1` / `scSkillSet 0` | confirms / cancels a csAddAutoSkill or csRemoveAutoSkill |
| `scSkillUpdate a,b,c,d` | the four slot keys, empty = empty slot |

### Colony founding (DlgChooseColonieHafenStyle, DlgChooseCityName) and development routes (dlg*DevRoute)

* NPC option **625** "Found a colony (choose style and name)" (Colonial Ministers) sends `ShowCSCBox`; the client answers
  `ChooseCityStyle <i>`: 0 Idyllic -> Village (1), 1 Industrial -> Industrial Town (2), 2 Piratic -> Pirate City (4)
  [RE, medium]; the server sends `InputCityName`; the client answers `SetCityName <name>` (1-16 letters) and the colony is
  founded (Found rules unchanged; Military Port 3 stays reachable by `Colony found 3`). For a 0.70 client options
  621-624 skip the style window (style already chosen) and send `InputCityName`; beta clients keep the text flow. The
  founding checks run before the window opens; a refusal comes as NPC text.
* `ShowDLMap <routeId> <points> <item0> <item1> ...` opens a route window, `UpdataDLMap` (same format) refreshes it.
  routeId 0 Industry, 1 Trade, 2 Gathering, 3 Military; points = the colony's free development points; each item
  `enabled,level,max` (enabled = the item's prerequisite is met, max = its true highest level 1/2/4/5; research-070 secD [high]). Items [RE: button names of resource/UI/main/dlg/Dlg*DevRoute.xml]:
  Industry 0 DevPaper, 1 AdvRandD, 2 Pistol, 3 Axe, 4 Sword, 5 Glaive, 6 Helmet, 7 Leder, 8 Armor, 9 LederHut,
  10 Garment, 11 Chapeau; Trade 0 TradeOpen, 1 GoodSupply, 2 TaxDes, 3 Profit, 4 CommIncorp; Gathering 0 Ore,
  1 Timber, 2 Fishing, 3 Crop; Military 0 Artillery, 1 ArtiExpert, 2 FlagShip, 3 GunShip, 4 MerchantShip, 5 YachtShip,
  6 Navy, 7 ShipHorn, 8 ShipHook, 9 ShipSymbol, 10 ShipArmor.
* Sent by `Colony talent` (no direction, 0.70 client: the style's main direction), `Colony route <0-3>` and option 611
  (0.70 client). The client's `SetDLMap <i>` spends a point on item i of the route last shown to that session and is
  answered by `UpdataDLMap`. Persisted per colony (`DevRoutes`).

### One-key outfits (dlgChangeArm)

Client table **OneKeySuit** (0x22 id 31 [server id], created at world entry with the other tables, sent at entry): rows =
suits 0-2, 11 String cells = the item key (the server's item Name; no ItemID property exists) of equipment slots 0-10
(RoleEquip0-10). Words: `Suit <suit>` wears every article of the suit found in the bag tabs (normal wear rules),
`SuitOne <suit> <slot> <item>` sets a cell, `_SuitOne <suit> <slot>` clears it (both answered with a 0x24 cell update);
the client's follow-up `Select <a> <b> 0` falls through the normal Select handling harmlessly. Persisted per character.

### Auction house (dlgLeaveExchange; not dlgExchange)

| sent | when | layout |
|---|---|---|
| views 39 (7), 40 (1), 41 (10) | `AskPostSellOpen` | 39 search results, 40 the article being consigned (slot 1), 41 own lots; rows match items by item property Index = grid position + 1 |
| `POSTSELL_PAYTYPE 3` | open | 3 = silver input (4 = points, not served) |
| PsSearchPage | open (0), every search page (1-based; 0 = nothing found) | U8 |
| table 41 (own lots) | `AskPostSellPageSell`, after sell/modify/withdraw | `ut 41\b<Index>\b<name>\b\b<price>\b<time left e.g. 47h / 30m>\b<password or empty>` + view 41 items |
| table 40 (search) | `AskPostSellPageSearch` (all lots), `AskPostSellSearch`, `AskPostSellPrev/Next`, after a purchase | `ut 40\b<Index>\b<name>\b\b<price each>\b<amount left>\b<password>\b<seller>` + view 39 items |
| `IBox AskPostSellPrice ...` | `AskPostSellModify <Index>` | the client sends only the row, so the server asks the new price; the box answers `AskPostSellPrice <price>` |

Buy page bindings [RE: UILogic_Main dlgLeaveExchange create 0x1012a261 / fill 0x1012e033, string at 0x1023d5fc]: per row
the client matches cell 0 (Index) to the view-39 item, then lblBuyName <- cell 1, lblBuyPrice <- cell 3, lblBuyAmountLeft <-
cell 4 and lblBuyConsigner <- the constant "--"; a non-empty cell 5 shows the lock (LeaveExchange_bkEncrypt); cells 2 and 6
are not read. The amount sits under the "Remaining Time" heading because dlgLeaveExchange.xml draws imgBKTitleAmountLeft
with the LeaveExchange_titleTimeLeft picture. So the row "Provision 250 / 30 / --" of audit 82 is the original's own
look; the server's column order is right and stays (Unity draws the same).

Client words: `Select 40 0 1` with an article on the cursor puts it into view 40 (it stays in the bag until it is sold;
`Select 40` with an empty cursor takes it out; closing the window just empties the slot); `AskPostSellSell <payType>
<price> <24|48> [<password>]` lists the article in view 40; `AskPostSellUnSell <Index>` (own row) takes a lot back;
`AskPostSellBuy <Index> <amount>` (search row); `AskPostSellSearch 0 <name>` / `AskPostSellSearch 1 <quality 0-4>
<levelFrom> <levelTo> <name>` (item Quality at least, Level in range, 0 = any); `AskPostSellPrev/Next <same criteria>`;
`AskPostSellClose`. The client checks a typed buy password against column 5 itself.

Views 39 and 41 are created once (at `AskPostSellOpen`) and emptied item by item (ViewRemoveItem) before a new page. A
ViewDelete + ViewCreate of view 39 re-showed dlgLeaveExchange, whose show handler selects the Sell tab and sends
`AskPostSellPageSell` [RE: UILogic_Main 0x1012b100 / click handler 0x1012ac20]: the Buy tab flipped back to Sell 37 ms after
each search (audit 73.4). 0.70 sessions get no text listing of pages or own lots (the window shows them).

### Captain fleets (dlgMarineList, DlgConsortia fleet pages)

| sent | when | layout |
|---|---|---|
| `ShowFleetList` + `ct 16` + table 16 | `AskFleetState`, `JoinFleet` without a name, NPC option **651** "Captain fleets" (Colonial Ministers) | `ut 16\b<fleet>\b<open 1/0>\b<members>\b<max 20>\b<glory>\b<fund>\b<captain>\b<vice>\b<bulletin>`; OK sends `JoinFleet <fleet>` |
| `FleetInfo <captain>,<vice>,<fund>,<glory>,<members>,<max>` | `AskFleetInfo <fleet>` | commas |
| `Bulletin <text>` | `AskFleetQueryBulletin <fleet> <ownName>`, after a bulletin change | free text |
| `ct 11` + table 11 | `AskFleetMemberList <fleet>`, after admit/kick/appoint | `ut 11\b<name>\b<position text>\b<job 0 member/1 vice/2 captain>\b<online 0/1>` |
| `FleetMemberInfo <profession>,<level>,<nation>,<title>,<total skill>,<photo>,<name>` | `AskFleetMemberInfo <fleet> <member>` | profession = the member's work route (1-5; 1 when none), level = highest skill level [server] |
| `ct 12` + table 12 | `AskFleetApplyerList <fleet>`, after admit/refuse | 8 cells: name, total skill, nation, time asked, -, -, -, **name** (the key is column 7 [RE]; columns 0-6 not decoded) |

Glory and fund are kept per fleet (0 until something pays into them [server]).

### Arena windows (dlgBattleQuery, dlgHeroQuery, dlgConfrontQuery, dlgMatchActorQuery, dlgAppointCaptain)

Type 0 solo land, 1 solo sea, 2 team land, 3 team sea. Tokens carry no spaces; match tokens are `MMdd-HHmm#<id>`.

| sent | trigger | layout |
|---|---|---|
| `scOpenMatchHistry <type>` + `ct 31+type` + rows | `Arena history [type]`, option 604 (0.70 client: type 0), `csMatchHistryPrevPage/NextPage <type>` (10 rows a page) | `ut 31+type\b<name>\b<wins>\b<losses>\b<knock-outs>\b<arena points>` |
| side list `ct 35+type` + rows; team label table 43 | `scQueryMatchPlayerHonor <type> <name>` (client word) | `ut 35+type\b<match token>\b<won/lost/draw against ...>`; team types: table 43 rows = the player's last party (row 0 first = the side's first fighter) |
| `scOpenMatchLay <type> 0 <ownName>` + `scMatchLayUnit` lines | `csQueryMatchLay <type> <token> <player>`, `Arena cup [type]` | a cup match (or a player of the type's latest cup): the whole bracket (section "Arena cups"); a queue match: unit 1 = the fight (`scMatchLayUnit 1\b<A>\b<koA>\b<B>\b<koB>`, 0x08 fields [RE]) and unit 0 = result (`0\b<champion>\b \b<runner-up>`) |
| `scOpenMatchTop <type>` + `ct 39` + rows | `ASkTable39` (client, exact case), `Arena heroes` | `ut 39\b<match token>\b<winner>` (20 newest decided matches, all types) |
| `scOpenMatchPlayers <type>` + `ct 25+type` + rows | `Arena players [type]`, `csMatchPlayersPrevPage/NextPage <type>` | `ut 25+type\b<name>\b<total skill>\b<wins>\b<losses>\b<team>` (fighting now or queued; team = match side number, 0 = solo) |
| `scOpenMatchLeaderWnd`, `scMatchLeader <row> <team> <leader>`, `scSetMatchLeader 1/0` | `Arena leaders`; client `csSetMatchLeader <team> <leader>` / `<oldTeam> <leader> <newTeam>` | a guild leader names up to 4 team leaders from the guild's members [server]; persisted in systems070.json; a named leader enters his party in the team queue and in team cups under the team's name (section "Arena cups"); the combo boxes read wn table 1 (guild members) which the guild window fills |

`scMatchStart` (meaning unknown) is not sent.

### Sailor bar (dlgSailorBar)

| client | server |
|---|---|
| `csShowSailorBarWnd <new> <old>` | type 1: `scOpenQuizMatch 0` (difficulty screen), `scQuizExp 0` while today's quota is not spent, + ranking table 42 (`ut 42\b<name>\b<right answers>`); type 0: the boat race page (section "Boat race") |
| `csQuizSubject` | `scOpenQuizMatch 2` and `scQuizText <qno> <question> <A> <B> <C> <D> 15` (words joined by 0x03); qno runs through the day (1-20, 20 questions a day); a spent quota answers `scQuizOver 0` |
| `csQuizAnswer <qno> <1-4 / -1> [seconds]` | `scQuizResult <right> <yours or -1>`, then the next scQuizText, after 20 `scQuizOver <silver earned>` + table 42 |
| `csHideSailorBarWnd 1 <qno> <choice/-1>` | ends a run: `scQuizOver` |
| `csGuessWinShip <lane> <points>` | a bet on the boat race (section "Boat race") |

`scQuizExp [n]` [RE: riddle page of dlgSailorBar]: sets the page's "may answer" flag and question number 0, so the welcome
scroll shows "the number of questions you can answer" = 20 - the last `scQuizText` number (`scQuizOver` clears the flag:
0). Without it the scroll said 0 (audit 73.5). The number is the experience bonus step another quiz panel reads (0 sent).
Quota [server]: 20 questions a day per character (CharacterRecord QuizDay / QuizToday), counted in window runs. The quiz is
for captains of level 20 and above (research-070 secF #4, vc.woniu.com/jjzl/slz.html [high]).

### Arena cups (single-elimination tournaments)

Code: `Sessions/ArenaDirectory.Cups.cs` (cups), `ArenaDirectory.cs` (matches, team queue), `ClientSession.Arena070.cs`
(`ShowCupBracket`). Tests: `Tournament070Tests.cs`. Everything below is **[server]** except the bracket layout [RE].

* **Bracket layout [RE: UILogic_Main 0.70 dlgConfrontQuery, its creation function and the scMatchLayUnit handler]**: the
  window has slots btnGroup0-30 (16 / 8 / 4 / 2 / champion columns), score digits btnImage1-30 (CONFRONTNUM, 1-6 drawn,
  other values hidden) and four place labels btnForth0-3. `scMatchLayUnit <u>\b<A>\b<scoreA>\b<B>\b<scoreB>` with u = 1-15
  fills slots btnGroup(2u-1) and btnGroup(2u): unit 1 = the final, 2-3 the semi-finals, 4-7 the quarter-finals, 8-15 the
  first round of 16; the winner of unit u plays in unit u/2 (even u: first slot). Unit 0 = `<champion>\b \b<runner-up>`
  (btnGroup0, btnForth0/1), unit 16 = `<third>\b \b<fourth>` (btnForth2/3). Slots are coloured by the client (own name red).
* **Honor Arena** (research-070 secE #2 [high]): the solo cups are Seville's Honor Arena: profession level 100 and a
  5,000,000 silver fee (asked first [server]; refunded on withdrawal before the start); the land cup starts on **Thursday 19:00**, the sea cup on
  **Sunday 14:00** (server local time; `ArenaDirectory.NextHonorCup`), or at 16 entrants, or by `Arena cup start`.
* **Sign-up**: `Arena cup land|sea` (solo, types 0/1), `Arena cup team land|sea` (types 2/3; a named team leader or a party
  leader with a party of 2-5, entered under the team's name or "<leader>'s party"), `Arena cup leave [type]`,
  `Arena cup [type]` (status + the bracket window), `Arena cup start <type>` (starts the open sign-up now). One open cup per
  type; it starts 10 minutes after the first sign-up (`CupSignupSeconds`) or at 16 entrants, with at least 2.
* **Seeding**: players still waiting in the queue of the same type join the cup at the start; entrants are seeded by arena
  points (sum of nothing else: the leader's points for teams), then sign-up order; the bracket is the next power of two
  (2-16) in the standard order (1 v 16, 8 v 9, ...; seeds 1 and 2 meet only in the final); empty slots are byes (decided at
  once, no score).
* **Rounds**: every pairing whose two sides are known starts as an ordinary arena match (own copy, 5 minutes, team rules
  as in team matches) as soon as both sides are online, in the open world and not fighting; a side that is not ready after
  2 minutes (`CupForfeitSeconds`) loses by walkover (both absent: the better seed goes through). The score is the
  knock-outs; a draw goes to the side with more knock-outs, then to the better seed. Each match is recorded like any other
  (history tables 31-34, side lists 35-38, heroes table 39) with its cup and unit (`ArenaResult.Cup/Unit`).
* **Places and prizes**: champion 50 arena points + 100,000 silver, runner-up 25 + 50,000, third (lost the semi-final to the
  champion) and fourth 10 points (no third-place match); team prizes go to the leader's party; offline winners get the
  silver in the bank. World-wide announcements at the start, after each round's match and for the champion.
* **Persistence**: cups (entrants, bracket, places; the 50 newest finished) and the named team leaders are kept in
  systems070.json; a match running at a restart is lost and replayed when the cup ticks again.

**Team leaders and the team queue**: `Arena team land|sea` may now be sent by a team leader his guild leader named
(dlgAppointCaptain / `csSetMatchLeader`), even when he is not the party leader; the party enters under the team's name
(`ArenaResult.LabelA/LabelB`, the match title). The queue pairs parties of the same size, a named team with a named team
first, then any party of that size.

### Boat race (dlgSailorBar game type 0)

Code: `Sessions/BoatRaceDirectory.cs`. Test: `Tournament070Tests`. Layouts [RE: UILogic_Main 0.70 dlgSailorBar verb handler
and table callbacks; column headers from the window art SailorBar03.tga: Sea-route, Ship, Maneuverability, Oar Power,
Return Rate, Individual Funds, Total Funds; texts "Support quantity", "Current Quantity", "20 Treasures from the Heaven",
"Please don't log off after the support is offered" from SailorBar01.tga]. All tables are object 0, key = column 0.

| sent | layout | meaning |
|---|---|---|
| `scShipMatchInfo <state> <seconds>` | space-split [RE: the handler resets the 8 boats, then reads "state seconds"] | 0 closed, 1 support (betting) page with a countdown (min/sec labels, counted down by the client), 2 race page |
| table 19 | `ut 19\b<lane 0-7>\b<picture 1-3>\b<ship>\b<maneuverability>\b<oar power>\b<return rate>\b<speed>` | the 8 boats (gridChipIn columns 0-3; picture = LongBoat_0n_ff animation set; speed float, 0 = moved by table 24 only) |
| table 20 | `ut 20\b<lane>\b<total funds>` | gridChipIn column 5 |
| table 21 | `ut 21\b<lane>\b<own funds>` | column 4; the window sums it and allows 1000 minus that sum [RE] |
| `scShipMatchStart` | no args | switches to the race page |
| table 24 | `ut 24\b<lane>\b<place>\b<position 0-300, -1 = arrived>\b<speed>` | boat positions [RE: course 300, -1 = arrived], re-sent every second (`ct 24` first) |
| `scShipMatchArrive <lane>` | | the winner (LongBoat_Winner) |
| tables 22 / 23 | `ut 22\b<name>\b<silver>` / `ut 23\b<name>\b<silver>` | "Rank for each round" (the last race's winning supporters) / "Total rank" (silver won in all, `CharacterRecord.BoatRaceWinnings`) |

Client word `csGuessWinShip <lane 0-7> <points>` [RE "csGuessWinShip %d %d": the boat combo and (index + 1) x 20].
Server rules [server]: a race every ~5 minutes (support 240 s, race until all eight arrive or 120 s, result 30 s); the eight
lanes carry the client's own names SHIP_NAME_1..8 (The Swiftness ... The Brilliance, research-070 secF #4 [high: keys;
the namelist's names win over the report's list]); one support is 20..200 points (the window's combo), boats get a
random picture set, maneuverability and oar power (1-10); pace per second = strength x luck (maneuverability lowers
the chance to lose way); return rate = 0.9 / (strength^4 share), 1.2-20. Stakes in multiples of 20 points, at most 1000
points a race [RE]; a point is one "Treasures from the Heaven" article (DJ007052, the article the window counts as "Current
Quantity" [RE]) if the player carries any, else 1,000 silver. A winning stake pays points x return rate x 1,000 silver
(offline: into the bank); bets are not persisted over a restart (gap). Text twin: `csGuessWinShip` without arguments
answers the race status.

### Booth finder (dlgFindBooth)

Code: `ClientSession.FindBooth.cs`. Test: `Tournament070Tests`. Client words [RE: UILogic_Main 0.70 string table and the
btnSellFind / btnBuyFind handlers]: `FindSellItem <goods name>` (Sale enquiry: stalls that sell it), `FindBuyItem <goods
name>` (Purchase enquiry: stalls that buy it), `FindSellItemPrev/Next`, `FindBuyItemPrev/Next` (pages of 7).
The window's gridGoods binds **item view 33** [RE: the grid is bound with 0x21; medium]. Each search: `ViewDelete 33`,
`ViewCreate 33 (7)`, then rows 1-7 with the item properties (Name = item key, Photo, Amount = listed amount, ShowPrice = price
each) plus AmountStall (sold / bought so far), StallPlayerName, StallPlayerPosX, StallPlayerPosZ [RE: the row handler reads
these names]; the three new properties are appended to properties.json. Search [server]: every open stall of the world, the
asker's scene first, partial case-insensitive match on the article's name or key; nothing found: "No open stall sells|buys
<name>." (system message).

### Celebrity lists (dlgCelebrityList / dlgCelebrities)

`AskConsList, AskLandList, AskSeaList, AskRichList, AskTreasureList, AskFishingList, AskLuckDayList, AskLuckWeekList,
AskLuckMonthList` are answered with the verb `_<word>` (e.g. `_AskSeaList`) and then the client table **Top10List**
(0x22 id 32 [server id]; columns Rank U32, Name String, Low U32, High U32; value = High * 0x7FFFFFFF + Low): ranks 1-10 and
the asker's own row as rank 0. Order matters [RE: dlgCelebrities, UILogic_Main 0x10114d30 / 0x10115c60]: `_<word>` opens
the window and empties gridCelebrities; the window's table listener (name compared with "Top10List") rebuilds the grid on
every table change - rank, name, value "%u" per row (rank, Low and High read as 8/16/32-bit integers; other cell types
skip the row), rank 0 fills lblNameRole / lblPowerRole. Rows sent before the verb were wiped (audit 73.3). Values [server]: guilds by level (then fund), land = the five fighting skills' levels,
sea = Sea Battle, rich = silver + bank, treasure = discoveries, fishing = Halieutics; the three luck lists are empty.
Ranks 1-10 are refreshed once a day at 00:00 (research-070 secF #6 [high]): the first ask of the day takes the snapshot,
the asker's own line (rank 0) stays live.

### Quest Guide (DlgTaskNavigation, the scroll above the wheel)

[RE: UILogic_Main 0x1015c330-0x101616e0] The guide lists the Task_Accepted rows whose task the client's
resource/UI/lang/china/mapped/NewTask.idres knows (`[NewTask-<g>-<task>]`, 347 tasks in 74 groups; the server reads the
section headers at run time, ClientText.GuideGroup). Column 2 (State) is read as a decimal code `D KK xx G...` (at least
6 digits): D 1 = open, 2 = objective done (marked completed); KK = tab: 11 radioTaskType_0 (Main), 12 or 0 _1 (Branch), 13
_2 (Daily), 14 _3 (Events); xx unused; G = group (nonzero; the header row reads `NewTask-<G>`, task rows
`NewTask-<G>-<task>` with the -T / -N / -B texts in the details pane). The old constant 1 made every row fail the check:
the empty guide of audit 73.8. 0.70 sessions now send `<D><KK>00<G>` for guide tasks (others keep 1); tabs [server] by
group title: Daily -> 13, Christmas / Valentine / event -> 14, group 1 (Profession) and storyline / guide / main -> 11,
else 12. Task_Completed rows mark guide rows done.

| sent / received | meaning |
|---|---|
| `ShowNewTask 1 <task> <group>` | opens the guide on one offered task (header UITEXT229). Since rc10 sent only to playerbots: a 0.70 player character that has no task of group 1 yet gets 740 "The Birth of New Hero" started once, on its first entry into the world, so the Voyage Log tracks it without the guide popping up (owner choice). The profession is optional: the one chat hint says so, the task can be abandoned in the Voyage Log and is not started again (CharacterRecord.ProfessionLineStarted), and nothing opens the profession window; the first profession choice (SelectWork) then sends an [Information] notice pointing to Verne (Profession Mentor) |
| `ShowNewTask 0` | opens the guide's list (UITEXT230); not sent |
| `NewTaskFlash <n>` | flashes the scroll button (n > 0); not sent since rc10 |
| `NewTaskOk 1 <group>` (client) | OK on the offer: the server starts the offered task (a task id is accepted too) |
| `NewTaskOk 0 <group>` (client) | OK on a list row: the server tracks the group's open task in the logbook (SeeRw_ListNum = -id) |

The 11-digit State codes of the original server also drive a "big face" popup (`NewTask_<x>_<task>_S/_E` texts on accept /
complete) [RE: 0x10160eb0]; the server's 6-8 digit codes do not trigger it (no such texts in the English install).

### dlgWar

No feed: it shows channel-42 messages [RE, unconfirmed]; the server does not send siege news on channel 42 (gap).

### Gaps

dlgWar channel 42, fleet glory/fund income, the pet picture index (Photo), the 0.70 ItemID property (outfit cells
hold item keys); boat race bets lost at a restart; no third-place match in arena cups; none of the new feeds (cups,
boat race, booth finder) was checked on the original 0.70 client (headless tests only).

## Booth finder: stall scene (2026-12-05)
Rows of item view 33 also carry `StallPlayerScene` (U32, appended to properties.json [server]: the original's row click only
walks the current scene; this server searches every open stall of the world), so the client's row click travels to the stall.

## Booth finder: what the 0.70 window does (2026-12-12)
[RE: UILogic_Main 0.70, dlgFindBooth 0x100e9000-0x100eb4ff] The map-frame button btnFindBooth opens dlgFindBooth: a name box
(inGoodsName, 30 characters), "Purchase enquiry" (btnBuyFind) and "Sale enquiry" (btnSellFind), seven rows (gridGoods bound
to item view 0x21 = 33, with lblPrice / lblAmount / lblName per row), Previous / Next and the tip CTEXT_002 "Click on an item
to autotrack a stall". Confirmed from the code:
- Sale / Purchase enquiry send `FindSellItem <text>` / `FindBuyItem <text>` with the box as it is: there is no empty check.
  The server lists every article of every open stall for an empty name [server; the original server's answer is unknown].
- Find, Previous and Next share a 3 s interval (field 0x188 = 3000 ms); a click inside it is refused with the chat
  interval text (formatstring "chatsend").
- A row is kept only when the item has StallPlayerName, Amount, AmountStall, ShowPrice, StallPlayerPosX and StallPlayerPosZ;
  it shows **Amount - AmountStall** (still for sale / still wanted), ShowPrice and the owner's name; the grid cell gets the
  same "n sold" / buying caption as the booth.
- A click on a row posts event 0x463 ("lff": row, x, z) to DSceneMan: the autotrack walks to StallPlayerPosX/Z in the
  current scene. Alt+click on an equipment row (ArmType 1-2, 4-5, 10) sends a command of its own (not decoded; not done).
- Nothing in the window touches the minimap: the original drew no stall markers.

## Planting (farming) loop (2026-12-11)

The 0.70 trade skill for growing plants is **Planting** (SKILL_PLANTING, "Planter"; skill_info.ini / Suspend.ini
[SKILL_PLANTING]: "affects the type of crops planted and the success ratio of planting"). Server: ClientSession.Farming.cs,
FarmDirectory.cs; data: OpenVCO.Bots/Knowledge/Crops070.cs (seed, crop, level, model, wild seeds by suburb, with sources).

What the original says [high unless marked]:
- Learn it at a Skill Tutor (5000 silver in 0.70; 1,000 on this server, the BBO fee: docs/research/bbo-wiki-crossref-skills.md). The tutor hands over an Inferior Hoe (IDName00003403, "Necessity for planting,
  unrepairable"; tiers 3403/3404/3405 cap the crop level like the other tools).
- task.ini 8240301 / 8320301: wear the hoe, collect seeds from the wild plants in the suburb, open the item bag "in the
  region where you find jackstraws" and right-click a seed to sow it. "You won't be able to grow crops if your skill level
  is below the level of the seeds." 8240302: "You can do something else during the growing period but don't forget to harvest."
- Growth takes 20 real minutes (17173 guide 14, IGG guide). After ripening the planter has some protection time, then anyone
  may harvest (the length is not given). Ripe crops also give seeds for replanting. Planting costs SP.
- MouseShape.ini: SelectState 12 (pick-up cursor) for wild plants and crops; 10 = own rented field with a hoe (the rented
  field is not in 0.70 data, so OpenVCO sows anywhere inside an agricultural district).
- ActGroup.ini: 303 plantN (plant3 with the hoe's ActionSet 3), 301 pickupN.
- Seeds IDName00004413-4445 (no 4415 Wool, 4417 Cashmere); crop = seed - 4167 (Linen 4413 -> 245). Levels: StrategyWiki
  Plants (2009) via research-070/gathering_found.csv; the rest [estimate] (listed in Crops070).
- There are no growth-stage models in 0.70: the districts preload only ripe plants (scenes/1024999.ini premodel
  4000548-4000553, 4000803 mushrooms, 4000807, 4000814, 4000816 banlan = Isatis, 4000818 langducao = Langdu).

What OpenVCO does:
- Wild plants: the gathering spots of a planting node use the district's plant models and give that district's seeds
  (Crops070.WildIn: Athens Linen/Catnip/Jute, Alexandria Langdu/Catnip/Jute, Istanbul Mystic Fruit/Rosemary/Thyme,
  Reykjavik Pure White Lotus, Semarang Ginseng/Reishi/Bloodthirsty [high]; the other suburbs [estimate]). Action 303.
  Each wild plant carries its plant's name (Jute, Linen, Catnip...) on its name tab. One pick gives the seed of its own kind
  and no other (until 2026-12-24 a plant could give a lower seed of the district) and one of its crops,
  at any Planting level (BBO live: 29 picks of 29 gave both, level 8 Reishi at Planting 15; docs/bbo-ingest-1229.md; until
  2026-12-29 half the crops and a gate at Planting 1 + 10 (L - 1), both [estimate]). A plant above the hoe is refused before it
  costs SP or time, with a plant he can pick here. One above that old gate pays the work EXP of the best plant within it. A picked plant is gone for everyone; 3-6 minutes later [estimate] it grows again at
  another spot of the same fields (Sessions/WildPlants.cs). Source: 17173 guide 14 [high] "野生植物会在城市郊外随机产生，
  时间和具体地点不固定，需要时常的收集" (wild plants appear at random in the suburbs, at no fixed time or place) and "左键点击
  后，可以摘得种子和农作物" (a click picks seeds and crops). The quest go-to links of Tasks.ini -746 "Collect Special Plants"
  (Jute and Linen in Athens Suburb) are these plants, not NPCs: data/game/npc-hidden.csv keeps them out of the world
  (tester rc8 "Jute and Linen NPCs in suburbs").
- A beginner's task for plants (746; ClientSession.QuestPlants, tests QuestPlantsTests) [Reborn addition]: while it is open the
  plants it still lacks are picked by hand, without Planting or hoe, and every pick gives the crop and a seed but no
  work EXP, up to the 4 + 4 (stored ones count). Original: the task, its plants, its levels 1-20, and a level limit on *growing*
  (task.ini 8240301). Ours: this exception from the skill and the hoe. It holds for tasks with a top level up to Crops070.BeginnerTopLevel that are
  done once, today 746 alone; the Labour tasks (30 Jute, 40 Linen) keep the ordinary rules.
- Sowing: right-click a seed (UseItem -> TryPlantSeed) inside a planting node's reach with the hoe worn: the Planting
  stunt Botany Study (US_PLANTING2) >= the seed level L [video: "Special Skill requirement: Botany Study 5"], hoe tier >= L,
  5 SP [video], the gathering chance counted from the Planting level that opens Botany Study L (6L - 5) [estimate]. Success: the crop's work experience and the
  "[Lose] Succesfully planting [Seed],please harvest the crops in 20 minutes,or you cannot harvest overdue." line [video];
  failure loses the seed ("did not take root") and gives a quarter of the experience. The plant goes at the player's feet
  only; a plant within 1.2 m there: "[Prompt] This place is planted." and the seed stays [video].
- Growth (FarmDirectory, ticked each second): 20 minutes [high]. The plant shows the ripe species model from the moment it is
  sown and is named "[Owner]'s foliage" at every stage [video]; the growth goes in RatioHP (0, 33, 100 = ripe) for the
  Harvest script [server], sent as a property update (no re-creation). No "ripe" notice [video].
- Harvest: click the ripe plant: walk over, action 301, 1-2 crops and 1 seed [video, Sisal] wait in the Pick Up window
  (dlgCollect, spoils view 25, ClientSession.OfferSpoils) like kill loot; each one taken gives its gain line; Auto loot
  (client option) takes them at once; playerbots get them straight into the bag. No SP and no experience [video]. A click on an unripe plant (anyone's): "[Prompt] This type of plant needs another Nminutes to become
  ripe." [video text]; others get "belongs to X" during the protection. Owner protection 5 minutes [estimate]; a ripe plant
  nobody harvests withers 30 minutes after that [estimate]; at most 150 plants a character [estimate; the video shows a field
  of some 120 plants of one owner].
- "Gather" at a planting node: harvest an own ripe plant, else (playerbots only) sow a seed at the feet, else pick wild
  plants. For a player it never sows: until 2026-12-24 the Harvest script without a chosen seed stood in the middle of the
  field and "Gather" put whatever seed came first in the bag into the ground there (FARM-01). Without a chosen seed the
  script now farms as with one (below), with the seeds of the field's own wild plants; other seeds in the bag stay there.
- The players' crops are saved (crops.json beside the guilds file, FarmDirectory.Save.cs: seed, owner, district, place, seconds
  grown), always together with the characters (docs/hosting-and-bots.md "Save files"), so a crash neither costs a seed nor gives
  a harvest twice. A crop ripens "in real time twenty minutes later" (17173 guide 14), also while the server is off. Once ripe
  it waits for its owner: protection and withering run only while he is in the game, on any server, and nobody else may
  harvest it meanwhile [owner's decision 2026-12-26, ours; the original's servers always ran]. Leaving and coming back does not
  start the clock again. After 7 days of running server without its owner a ripe plant goes and he is told at his next login
  (World.AbandonedCropDays, 0 = never), so abandoned plants do not take a shared server's fields for ever. Playerbots' crops are not saved and never wait [server]. No progress bar: 0.70 shows none for gathering.
- Items: data/game/items.json + itemprops.json give all seeds (photo 110402, the seed basket; price 20 x level [estimate]) and
  the crops the generated catalogue lacked (245, 253, 255, 256, 265, 272, 276, 277, 278; photos by look [estimate]).
- Test: tests/OpenVCO.Integration.Tests/FarmingTests.cs. GM "/growcrops [seconds]" moves the own plants on (default one stage).
- Harvest script with a chosen seed (OpenVCO feature; OpenVCO.Bots/Autopilot/PlantingBehaviour.cs, HarvestSettings.Seed;
  client HarvestPanel "Seed:" button). The seed list holds what the Botany Study level and the best hoe can grow, with the counts in
  the bag, the bank (as last seen open; "?" before that) and the ship's cabin. Seeds missing from the bag are fetched from the
  warehouse (or the shared storage: TakeUp 26), or from the ship's cabin: a right-click on a cabin slot aboard or within 8 m
  of the port's Docker moves the stack into the bag (ClientSession.Cabin.cs; bought trade goods stay; the 0.70 cabin rules for other
  articles are not known [server]). Then it wears the hoe, walks to the chosen district (else the nearest where the seed grows
  wild) and loops: harvest own ripe plants (the object's ripe model, the "[Owner]'s foliage" name) and take the harvest out
  of the Pick Up window, walk onto a free point of the rows (3 m x 2 m around the district's middle, as the video's field)
  and sow there at the feet, up to the limit, pick wild plants
  while waiting, store crops when the bag fills (seeds stay), rest for SP. It stops with a reason (no seeds anywhere, skill or
  hoe too low, no way). Banner lines: "Farming: sowing Linen seed 5/32", "Farming: waiting for crops 12:40 (...)",
  "Farming: fetching Linen seed from the warehouse / from the ship's cabin". The wait clock counts from when the bot first saw
  the plant. Tests: FarmingTests.Planting_script_fetches_seeds_from_the_warehouse... / ..._ship_cabin...

### Video reference (2026-12-11)

Source: YouTube "Voyage Century Plant guide HD 2007" (https://www.youtube.com/watch?v=OHStNHwXFY8, channel AndromedaDiablo,
uploaded 2014-09-17, 11:00; description: "plant job that gets boring after a while but is needed to make clothing ... slow
game"). Era: the title says 2007; the upload is 2014. The IGG English 0.70-style HUD, the Item Mall "Western Union" event line
and the skill numbers fit 2007-2009: the skill page shows Planting 46 with 3227335/5191150 experience, and 5191150 =
50 x 47^3, our 2007 skill curve (17173, [high]); stunt points 2 left = 1 + 46/4 - (Botany Study 7 + Planting Practice 3), our
stunt rules. So [medium-high]: treat as 0.70 era. The video is edited (cave mining/combat clips of another character are cut
in at about 0:20-0:26, 1:02-1:12, 3:56 and 10:00-10:36). Frames: the author's scratchpad (not in git).

Scene: Las Palmas Suburb (minimap), field around (104..146, 257..273), a planter "[Nederland]" (guild emblem shown) sowing
Sisal Seed (level 5) with a Hoe (IDName00003404) in rows about 3 m apart, plants ~2 m apart.

| Time | What the video shows | OpenVCO before | Now |
|---|---|---|---|
| 0:13-0:24 | Clicking an unripe plant: "[Prompt] This type of plant needs another 1minutes to become ripe." (white [Prompt] line; no space before "minutes") | "Your X is still growing: about N minutes to go." | the video's line, for anyone's plant |
| 0:18-0:19 | Unripe and ripe plants look the same: a knee-high (~0.5 m) agave rosette, long dark sword leaves with pale yellow tips; label "[Nederland]'s foliage" (white on the dark name box) on the hovered plant only; all labels when names are shown | sprout 4000584 -> young 4000586 -> ripe model; name "Sisal Hemp sprout (Owner)" | ripe model 4000552 (pale green sword-leaf texture, fits) from sowing; "[Owner]'s foliage"; client: no HP bar on pick-up objects |
| 0:19 | Cursor over a plant: the yellow pick-up hand (MouseShape SelectState 12), ripe or not | SelectState 12 | same |
| 0:35 | Hoe tooltip: "Hoe / Weight 5.00 / Level 4 / Durability 3411 / 5000 / Attack 1 / Skill requirement: Planting Level 31 / Necessity for planting, unrepairable." Paperdoll holds it diagonally across the body | itemprops 3404: weight 1, level 1, DFG 500, no skill need | weight 5.00, level 4, 5000, Planting 31 (items.json ItemPropsResearch); paperdoll grip: see "Hoe grip" below |
| 0:38 | Skill page: Planting 46, two Planting stunts 7 and 3, "Stunt point: 2" | - | (confirms the XP and stunt rules) |
| 1:20-1:25, 1:34, 1:46 | Cycle: click a ripe plant -> "Pick Up" window (dlgCollect) with [Sisal Hemp] x2 and [Sisal Seed] x1 -> each item taken gives "[Gain] [Sisal Hemp],amount:2" / "[Gain] [Sisal Seed],amount:1" (yellow, plus the HUD notice box) -> the seed (hotkey) is sown at once: "[Lose] Succesfully planting [Sisal Seed],please harvest the crops in 20 minutes,or you cannot harvest overdue." (yellow-green, the original's spelling) -> repeated seed presses: "[Prompt] This place is planted." | crops straight into the bag; "You sow the X. It ripens in about 20 minutes ..." | sowing line and "This place is planted." as shown; the harvest waits in the Pick Up window, one gain line per item taken |
| 1:22.1, 1:24.6 | Exp+21599 (yellow floater) comes with each "[Lose]" sowing line, not with the Pick Up window; the level-up at 10:06 ("[Upgrade] Skill promotion : [Planting] rise to 47", "level up" over the head, a yellow-green light column) comes between the [Gain] lines and the [Lose] line | harvest: the crop's work experience; sowing: a quarter | sowing: the work experience (5004 at level 5); harvest: none. The amount is not changed: one data point, 21599 = 4.3x ours [open] |
| 1:16-2:15 | SP 232/232 drops by exactly 5 with each sowing (232 -> 227 -> 222, 226 -> 221 -> 216); no drop at the Pick Up; regenerates ~2 SP per 6 s while working; Low-Level Recovery Potions used (Exp+1260 then is another skill's) | 2 SP for sowing and for harvesting | 5 SP sowing, 0 harvesting |
| whole video | Harvests: Sisal Hemp amount 1 or 2, Sisal Seed always 1; no sowing ever failed (Planting 46, level-5 seed); no wither, no watering, no fertiliser, no progress bar, no "ripe" notice | 2-4 crops, 0-2 seeds; "is ripe" notice | 1-2 crops, 1 seed; no notice |
| 1:21.7-1:24.8 | Sowing animation: the hoe raised over the head with both hands, then struck down in front, body bent, ~0.6 s (ActGroup 303 plant3). Standing/walking: the hoe upright in the right hand at the side. No separate harvest animation is visible | 303 / 301 | unchanged: the 0.70 data already gives this (see "Hoe grip" below) |
| 1:34, 10:06 | Tooltips: "Sisal Seed / Weight 0.10 / Single Unit Weight 0.10 / Level 5 / Special Skill requirement: Botany Study 5 / Amount 1"; "Sisal Hemp / Weight 1.00 (2) / Single Unit Weight 0.50 / Level 5 / Textiles" | seed weight 1 | seed 0.10, Sisal Hemp 0.50 and level 5; seeds need Botany Study L; Weight is a float property now |
| 0:00-10:59 | One planter keeps some 6 rows x ~20 plants; at 10:50 back at the first row the plants "need another 1minutes" | at most 32 plants | at most 150 [estimate] |

Growth time: the sowing line says 20 minutes and the first row needs one more minute after one lap of the field; the video
is cut, so it only shows that growth is well over 10 minutes. 20 minutes stays [high] (17173 guide 14). "or you cannot harvest
overdue" says an overdue crop is lost: our wither time stays [estimate].

Follow-ups (2026-12-11, second pass):
- Seeds need Botany Study (US_PLANTING2) at the seed level, not Planting 1 + (L-1)*10: server CannotSow, Crops070.StuntFor /
  Sowable(botany, hoe cap), the Planting script (PlantingBehaviour.BotanyLevel from the UniqueSkill table; it stops with
  "Botany Study N is needed ... (a Skill Tutor raises it from Planting 6N-5)"), the client Harvest window's seed list, and the
  population simulation raises Botany Study for planters (ActivitySimulator.LearnStunts). Learning Planting grants Botany
  Study 1, so level-1 seeds stay open at once. Stunt level N costs Planting 6N - 5 (our stunt rule): a level-5 seed now needs
  Planting 25, where it needed 41; that is what the video's tooltip and Suspend.ini say, so it is kept although it is faster.
  task.ini's "skill level below the level of the seeds" is read as the Botany Study level.
- The harvest goes through the Pick Up window (ClientSession.OfferSpoils: view 25, no corpse removes it, a scene change
  does); "You receive N [item]." per item taken. The client's Auto loot takes it at once (LootPanel, as kill loot); the
  Planting and Harvest scripts click the spoils themselves (as FarmBehaviour does); playerbots get it straight into the bag.
- Sowing only at the feet: FreeSowingSpot checks the player's own spot; the Planting script picks the nearest free point of
  3 m x 2 m rows (Crops070.RowSpacing / PlantSpacing [video estimate]) within 80 % of the district's reach, walks onto it
  (Navigator, 0.35 m) and sows there; a point not reached in 25 s or just tried is skipped for a minute.
- Item data: ContentGen Generator.PlantingVideo2007 writes items.json "ItemPropsResearch" (with "Sources" lines, tag
  "planting video 2007 [medium]"), which ItemCatalog lays over the hand-made itemprops.json property by property. Hoe
  (3404): Weight 5.00, Level 4, DFG/DFGMax 5000, NeedSkill SKILL_PLANTING 31 [video]. Inferior Hoe (3403): level 1, Planting
  1, 2000; High-level Hoe (3405): level 8, Planting 71, 10000; both weight 5 [estimate: tier level = first seed level it adds
  after the GatherLevelMax caps 3 / 7, Planting 1 + (L-1)*10 as the Hoe's 31 at level 4, durability by the old 2 : 5 : 10
  ratio]. Seeds 0.10 and crops 0.50 a unit (Sisal [video], the others [estimate]); Sisal Hemp level 5 [video]. Weight is a
  Float property now (data/game/properties.json; the tooltip prints "Weight 5.00"); loads are summed as floats.
- Experience: not changed. The video's one number (Exp+21599 per sowing at Planting 46, level-5 seed) is 4.3x our
  WorkExperience 5004; with Planting 46 -> 47 at 50 x 47^3 = 5,191,150 that is 240 sowings a level in the video against 1,037
  with ours. One data point cannot tell whether 0.70 scales the sowing experience with the planter's level (ours does not)
  or with the seed level, and the slower value is the project's direction, so it stays [open].
- Hoe grip and model: the player rigs (ini/objects/3001001.ini, 3001002.ini) include weapon\<ArmToxicLevel>\<LeftHand>.ini at
  [LeftWeapon] s_weapon2 (Bip01 L Hand) and <RightHand> at [RightWeapon] s_weapon; the hand comes from the item's WearProp
  (the server's data), the clips from the ActionSet: MouseShape.ini gives the hoe and the pick ActionSet 3 ("锄头、铁搞"), the
  axe 1, and set 3 shares its stand clip with set 1 (frames 7965-7995 in mainman.ani): a two-handed carry across the body,
  the left fist on the end of the shaft at the hip, the right fist on the shaft at the chest, the head by the right
  shoulder. The hoes wore object\4000120, the hoe a farmer NPC carries (objects\4000120.ini [IDName00003404] on the hidden
  carrier 4999999): its longer, flatter shaft passes ~9-10 cm under the right fist, so the right hand hung open beside it
  (user screenshot 2026-12-11). weapon\0 has the three player hoes next to the other tool tiers (picks 4001040/050/060,
  felling axes 4001070/080/090, nets 4001100-120, sacks 4001130-150, purses 4001160-180, hoes 4001190/200/210).
  itemprops.json: Inferior Hoe 4001190, Hoe 4001200, High-level Hoe 4001210 (tier order as the picks and axes [medium:
  model look and numbering]). Measured against the true shaft axis (butt centre to the top of the shaft, not the blade),
  the right fist's centre was still 14-15 cm off the shaft for every left-hand tool, the felling axe included; the weapon
  inis carry no offset (POINT empty, no MDADJUST) and the tool models have no grip label. Turned half round their length
  (model Z) on s_weapon2, the shaft runs through both fists of the stand/walk/gather/plant clips (right fist centre 0.5-4.9
  cm from the axis, male and female, hoes, picks and felling axes) and the hoe blade strikes edge down in plant3; the
  client applies that turn to tools mounted directly on s_weapon2 [medium: fitted to the clips, no ini states it]. Seen from the video's camera (behind, above) the carry
  shows the hoe upright with its head by the right shoulder; the right-hand mount (s_weapon) instead points the shaft out
  sideways in stand3 and swings it behind in plant3, and no 0.70 clip holds a tool upright in one hand at the side, so
  WearProp LeftHand stays. The sowing clip plant3 is overhead-then-strike for the woman (5791-5815) and a bent forward chop
  for the man (8706-8721) [data]. 0.70 has no hand-held fishing rod or collecting tool (fishing is from the ship).
- Hoe hold, rc10 (2026-12-19): the hoes now wear the long-handled hoe object\4000050 (on carrier object\4999999, label
  "02"; 4001190-4001210 are hammers). BBO has the same files (model, carrier, weapon\0\4000050.ini, man.AN / woman.AN,
  ActGroup [3]); the owner's BBO screenshots of a planter (ScreenShot_0102-0108, BBO set to OldAction = 0, the
  animation_new clips) show the hoe carried across the body in both hands, blade hanging down, and the two-handed plant3
  swing. The client gives a tool carried on s_weapon2 the same half turn as the tools mounted there directly, so the
  0.70 clips show that hold in both action sets (old set: head by the right shoulder; animation_new: low at the right
  hand). The earlier by-eye re-pose (client World/HoeGrip: hoe planted upright between the feet) is removed.
  Screenshots: audit-shots/rc10-hoe.
- Still open: the seed tooltip's "Special Skill requirement" line (suspend_goods.ini [common] "Requirement ${NeedUSkill}"
  needs a NeedUSkill property the server does not send), and "Weight" as the stack's total with "Single Unit Weight"
  (BaseWeight) as in the video's "Weight 1.00 (2)" (the server sends the unit weight as Weight).

## Treasure hunting (2026-12-11)

Source: the player guide "TREASURES GUIDE" (IGG English forum, EmptySun, 2008-02-17; the treasure tables credited to
"thalia"), `data/game/research-070/treasure-guide-2008/treasures_guide_2008-02-17_art.csv` (facts extracted from the guide). It is a 2008 English source, so it
is the right era; confidence [medium]. ContentGen step `Generator.TreasureGuide2008` writes
`data/game/generated/treasures.json`; the server reads it through `TreasureBook` and runs it in
`ClientSession.Treasure` and `World.Treasure`. The client window is `TreasureMapPanel` (OpenVCO2007Client).

| Step | Rule | Source |
|---|---|---|
| Pieces | Four kinds: cbtsp1 Metal Board, cbtsp2 Slate, cbtsp3 Old scroll, cbtsp4 Parchment. Land monsters of every level (not chests or treasure guardians) put four pieces of one random kind into the spoils window at 1 %, from level 60 on at 4.4 % (BBO live, docs/bbo-ingest-1229.md; until 2026-12-29 one piece at 1 %); sunk or boarded NPC ships 3 % into the bag. Explore at a flashing place at sea gives 1-3 pieces; the place then rests 24 h for that captain. Every offshore scene (xxxx003) floats 3 Drifters (IDName00000324; 120 hull, 40 % for one piece, back after 20-40 min) and 1 Wreckage Drifters (IDName00000325; 300 hull, always 1-3 pieces, back after 40-80 min): unarmed hulks that hold still and never fire; cannon fire breaks them up ("You break up the ..."), with no Sea Battle exp, reputation or kill count (`SeaWorld.Drifters`, ids 946000-949999). | ways 1-4: guide lines 7-15 ("Drifters, especially Wreckage Drifters have TONS"); RU forum t95 2007-04-04 and drops_found 2007-08 (Bellwether, Reindeer, Coyote, Wild Boar, Killer Bee, Tomb Raider Swordsman; land drops "very rare"); FR wikibook 2009-02-11; sea rates, drifter numbers and yields [estimate, low on purpose]; 0.70 has the drifter names but no drifter model, so they borrow ship hulls 2011001 / 2011032 [estimate] |
| Combine | At the Barcelona Treasure Hunter (map mark IDName00000637), option 660 opens the menu and 662-665 put together all pieces of one kind (at most 60). The cost is 1,500 x pieces^2, so 6 = 54k, 12 = 216k, 24 = 864k, 50 = 3,750k, 60 = 5,400k. 6+ pieces make a level 1 map. At 12+, 24+ and 50+ the next level comes with a chance of 26 % at the threshold plus 23 % per extra piece scaled by 12 / threshold, at most 95 % (12 pieces 26 %, 15 pieces 95 %; 24 pieces 26 %, 30 pieces 95 %; 50 pieces 26 %, 60 pieces 81 %). Fewer than 6 pieces: "I need at least 6"; too little silver: the price is named and nothing is taken. | guide lines 20-32; 15 pieces ~95 %: RU forum 2007-04-04, FR wikibook 2009-02-11; the rest of the curve [estimate] |
| Map | TreasureMap1-4 articles. Each one owned has a record: level, material (the piece kind), treasure, dig spot, read or not. Right-click sends `TreasureMap <level> <material> <scene> <x> <z> <known>` (dlgTreasureMap). Level 1 maps name the place; level 2+ maps name it only after reading. A map's treasure is of its own level 50 %, one level lower 30 %, two lower 15 %, three lower 5 % (never below level 1). | guide lines 36-38 and 68; split [estimate] |
| Map for a task | While a task asks for a treasure, the first new map of that treasure's level or higher leads to it, once for each task (`TreasureRules.WantedTreasurePercent`, `ClientSession.QuestFinds`); the offer and the Voyage Log say so. Captains whose drawing a task asks for give it up on 30 of 100 (`seacombat.json` QuestDrawingPercent). | owner 2026-12-29 [OpenVCO] |
| Read | Option 661 at the authenticators, 200,000 a map: Adatol (Seville), Philhouse (Oslo, 0.70 mark -26.8, 98.9; the guide gives -27.7, 98.8), Cathelin (Cape Town), Butcher Li (Beijing tavern) and "Palma (Athens tavern)", read as Pamafes of the 0.70 Athens tavern [low]. The Seville, Cape Town and Athens taverns are not scenes of this server, so those NPCs stand 7 m from the city's tavern keeper. | guide lines 41-44, 71-75, 80 |
| Explore | On land, "Explore" (or the magnifier "scan" when the player carries a map) costs 20 SP. Within 3 m of the cross it digs. Within 25 m it answers "Something is strange in the <east/west/north/south>". Elsewhere in the map's scene it answers "Right location, try again", and in any other scene "Seems to be nothing here". | guide lines 47-54, 66; radii [estimate] |
| Guardians | 75 of the 139 dig spots are guarded: every level 2+ spot outside towns, plus spots where the guide names guardians. Each has 3 dormant copies of the scene's strongest monster or of the named one (Caveman, Spider/Witch, Mummy ...). For level 3-4 treasures the last copy has elite stats. The first dig with a map wakes them (`SummonedBy "treasure:<spot>"`). They do not respawn, and the treasure can be dug only once they are dead. Town spots and the Congo jungle mask are not guarded. | guide lines 67, 190-213; which and how many [estimate] |
| Reward | Art treasures are the finding_conch entries 101-187. Digging one gives the article, the "Found finding_conch N" card and a task_finding row. An identifier ("Authenticate") pays the guide's Rep and Money. Equipment treasures go straight into the bag. | guide line 83 "Art Type Treasures (Need authentication)", tables lines 85-182 |
| Effects | Magical Flute (IDName00004403, right-click): every live monster within 35 m walks up to the player and attacks; 5 s cooling; not at sea. Devil's Flask (IDName00004405, read as the guide's "Potion of devils" [low]): heals 100 HP, 5 s cooling, not used up [estimate]. The other treasure effects (Crystal Shoe, Golden Compass, Crystal Ball, Lamp, Pure Gold Mask) are not modelled. | guide line 213 (flute: "lure mobs up to 35 meters away to you; cooling time 5 seconds"); flask amounts [estimate] |

The treasure conch spots that `Generator.Discovery` used to place at sea were removed (Scene 0). Treasures come only from
digging; their old sea positions became the 87 flashing piece places.
