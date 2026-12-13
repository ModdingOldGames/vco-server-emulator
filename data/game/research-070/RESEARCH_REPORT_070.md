# Voyage Century Online (2008–2009, Client `0.30` → `0.70`) — Clean-Room Rules & Numbers Report

## Executive Summary & Best Sources

This second clean-room research pass documents what was added or changed in **Voyage Century Online (`2008–2009`)**, from patch **`1.30` (Dec 2007)** and the **`0.30` "Doom Treasure" version reset (Jan 2008)** through **`0.42/0.43` (mid-2008 Profession revamp)**, **`0.56` (Mar 2009 Harbor Blockade / Warfeather)**, and the target **`0.70` IGG English client (Sep 2009 "Conquer the Ocean")**. All findings strictly follow clean-room rules: facts, numbers, formulas, item keys, and side-by-side regional/client comparisons only — zero leaked server code or copied prose.

### 1. Primary Host-Verified Sources Used
1. **Installed IGG English `0.70` Client Data (`[client]`, High Confidence)** — [resource/](file:///<VCO-0.70-install>/voyage/resource):
   - [ebooktask.ini](file:///<VCO-0.70-install>/voyage/resource/ini/window/ebooktask.ini) (`[EB030501]`, `[EB030901..04]`, `[EB040101..EB040905]`): Official English `0.70` in-game E-Book containing the **exact Profession Route Point formulas**, **50 sea + 58 land + 15 production route descriptions**, **6 New World port coordinates**, and **6 team instance level/monster/loot tables**.
   - [Suspend.ini](file:///<VCO-0.70-install>/voyage/resource/ini/window/suspend/data/Suspend.ini) + `UI/main/dlg/dlg*SkillRoute.xml` & `Dlg*DevRoute.xml`: Exact per-rank tooltips, prerequisites, and **true max level caps** for all **5 Profession Skill Route trees (`255` nodes)**, **`WORK_MAKE_*` passives**, and all **32 Colony Development Route talents**.
   - [suspend_goods.ini](file:///<VCO-0.70-install>/voyage/resource/ini/window/suspend/data/suspend_goods.ini) + [namelist.idres](file:///<VCO-0.70-install>/voyage/resource/UI/lang/china/mapped/namelist.idres): **`3,089` English `0.70` item tooltips**, including **`1,266` `DJ*` + `142` `XDJ*` + `46` `propDJ*` Item Mall & Event items**, **`142` 2nd-Gen Pet skills/items**, **instance tickets (`Prop00017`, `Prop00018`, `Prop00251..00254`)**, and **`ZB005*`/`ZZB005*` new weapons**.
   - [Buffs.ini](file:///<VCO-0.70-install>/voyage/resource/ini/window/Buffs.ini) + [Buffs_suspend.ini](file:///<VCO-0.70-install>/voyage/resource/ini/window/suspend/data/Buffs_suspend.ini): All **`856` client buff definitions** (`352` with explicit English text durations).
2. **Snail Games Official Static Mini-Sites (`http://vc.woniu.com`, High Confidence)**:
   - Chapter 2 Colony & New World site (`http://vc.woniu.com/2j/zmsd_1.htm`), Chapter 4 Profession & Alliance site (`http://vc.woniu.com/5d/5d.htm`), System Encyclopedia (`http://vc.woniu.com/jjzl/` — `jn_ldz.html`, `jn_hzz.html`, `cz_dy.html`, `xdy.html`, `xcz.html`, `cdxs.html`, `grjjc.html`, `ryjjc.html`, `jd.html`, `slz.html`, `mrb.html`), and the **Sep 17, 2009 `0.70` balance changelog** (`http://vc.woniu.com/hd/200909/yxtz.html`).
3. **2008–2009 Chinese & Western Portals + YouTube HUD Footage (`High / Medium Confidence`)**:
   - `https://hhsj.52pk.com` (Jan–Oct 2008 Hurricane Island, Mayan Instance, stall cap, Fishing & Mooncake guides), `https://www.17173.com` / `https://games.sina.com.cn`, `https://www.moddb.com/games/voyage-century-online/downloads` (exact `1.30`, `0.33->0.37`, `0.42`, `0.43`, `0.46->0.48`, `0.70` patch binaries & dates), `https://www.gamesindustry.biz`, `https://www.tentonhammer.com`, `https://en.wikipedia.org/wiki/Voyage_Century_Online`, `https://voyagecentury.fandom.com` (filtered against 2010+ Atlantis inflation), and 2008–2010 `https://www.youtube.com` instance/boss HUD captures.
   - *Archive Availability Note*: `web.archive.org` returned HTTP `503 Service Unavailable` throughout this run, preventing direct Wayback replay of dead `vc.igg.com` news URLs; `onrpg.com` failed TLS handshake and `bountybayonline.fandom.com` returned HTTP `404`. All core `0.30 -> 0.70` mechanics were recovered via the surviving official Snail Games pages, ModDB/GamesIndustry press mirrors, and the `0.70` English client itself.

### 2. Machine-Readable Datasets Generated (`<workspace>/research_070\tables\`)
Every CSV and JSON row ends with `source_url, source_date_or_version, confidence, notes`:
- **Section A**: [secA_patches_2007_2009.csv](<workspace>/research_070/tables/secA_patches_2007_2009.csv) | [.json](<workspace>/research_070/tables/secA_patches_2007_2009.json) (`12` rows)
- **Section B**: [secB_professions_overview_and_points.csv](<workspace>/research_070/tables/secB_professions_overview_and_points.csv) | [.json](<workspace>/research_070/tables/secB_professions_overview_and_points.json) (`5` rows) & [secB_skill_routes_and_work_stunts.csv](<workspace>/research_070/tables/secB_skill_routes_and_work_stunts.csv) | [.json](<workspace>/research_070/tables/secB_skill_routes_and_work_stunts.json) (`278` rows)
- **Section C**: [secC_instances_hurricane_mayan_070.csv](<workspace>/research_070/tables/secC_instances_hurricane_mayan_070.csv) | [.json](<workspace>/research_070/tables/secC_instances_hurricane_mayan_070.json) (`19` rows)
- **Section D**: [secD_colonies_levels_and_rules.csv](<workspace>/research_070/tables/secD_colonies_levels_and_rules.csv) | [.json](<workspace>/research_070/tables/secD_colonies_levels_and_rules.json) (`6` rows) & [secD_colony_32_talents.csv](<workspace>/research_070/tables/secD_colony_32_talents.csv) | [.json](<workspace>/research_070/tables/secD_colony_32_talents.json) (`32` rows)
- **Section E**: [secE_arenas_070.csv](<workspace>/research_070/tables/secE_arenas_070.csv) | [.json](<workspace>/research_070/tables/secE_arenas_070.json) (`3` rows)
- **Section F**: [secF_systems_070_rules.csv](<workspace>/research_070/tables/secF_systems_070_rules.csv) | [.json](<workspace>/research_070/tables/secF_systems_070_rules.json) (`9` rows), [secF_buffs_856_070.csv](<workspace>/research_070/tables/secF_buffs_856_070.csv) | [.json](<workspace>/research_070/tables/secF_buffs_856_070.json) (`856` rows), & [secF_item_mall_and_pets_070.csv](<workspace>/research_070/tables/secF_item_mall_and_pets_070.csv) | [.json](<workspace>/research_070/tables/secF_item_mall_and_pets_070.json) (`1,623` rows)
- **Section G**: [secG_newworld_ships_creatures_070.csv](<workspace>/research_070/tables/secG_newworld_ships_creatures_070.csv) | [.json](<workspace>/research_070/tables/secG_newworld_ships_creatures_070.json) (`25` rows) & [secG_xinwuqi_and_070_weapons.csv](<workspace>/research_070/tables/secG_xinwuqi_and_070_weapons.csv) | [.json](<workspace>/research_070/tables/secG_xinwuqi_and_070_weapons.json) (`253` rows)
- **Section H**: [secH_events_2008_2009.csv](<workspace>/research_070/tables/secH_events_2008_2009.csv) | [.json](<workspace>/research_070/tables/secH_events_2008_2009.json) (`7` rows)
- **Section I**: [secI_monster_spawns_and_coords.csv](<workspace>/research_070/tables/secI_monster_spawns_and_coords.csv) | [.json](<workspace>/research_070/tables/secI_monster_spawns_and_coords.json) (`17` rows)

---

### 3. Master Audit of Emulator `[server]` Assumptions ([RESEARCH_PROMPT_070.md](<workspace>/RESEARCH_PROMPT_070.md#L52-L172))

| Emulator `[server]` Rule in Prompt Appendix | Verdict | Authentic `0.70` Rule / Formula & Source |
| :--- | :--- | :--- |
| `SeaPoints = Sea Battle / 2`, `LandPoints = fighting / 2`, `MakePoints = craft / 20` | **CORRECTED** | All 3 pools come solely from **Profession Level (`1–120`)** (`EB040901..05`): Officer = `20 Land / 35 Sea / 5 Make` (`60`); Guardian = `35 / 20 / 5` (`60`); Pirate, Hunter, Merchant = `28 / 28 / 5` (`61`). |
| Colony `Dlg*DevRoute` nodes all `max 3` | **CORRECTED** | True max levels in `Suspend.ini` are **`1, 2, 4, or 5`** per node (e.g. Gathering = `5`; `TaxDes` = `2` (`-3%/-6%`); 10 Industry gear unlocks = `1`; `DevPaper` = `4`). |
| `"Colony develop <index> <silver>"` buys points at `1,000` silver each | **CORRECTED** | Colony Indices (`0–1000`) grow by **submitting Lv 12 Colony Materials** (Ores -> Military, Timbers -> Industry, Crystals/Crops -> Gathering) and **inter-colony specialty trade** (`vc.woniu.com/2j/zmsd_1.htm`). |
| `3` Colony Harbour buttons vs `4` Colony types | **CLARIFIED** | `DlgChooseColonieHafenStyle.xml` chooses **cosmetic harbour look (`3`: Pastoral, Industrial, Piratic)**; **Development Routes are `4`** (`Industry`, `Trade`, `Gathering`, `Military`). |
| Missing Mayan Instance ticket item key | **SOLVED** | **`Prop00251 = Crystal Stone`** (`35M` silver in 2008, **halved to `17.5M`** in Sep 2009 `v0.70`!) and **`Prop00253 = Crystal Stone(vim)`** (`namelist.idres` + `yxtz.html`). |
| Scene `1602303` (*The Cave of Flames*) & `1602201` unknown | **SOLVED** | `1602303` = **Hydra Boss Lair** (`FightNpc04339`, entered from Imperial Mausoleum via `[fiveheadarea]`, drops `Belief000026`). `1602201` = **Scheduled Hunting Event Copy** (Wed 19–22 / Sun 15–18 -> `Evidence of Hunt`). |
| *Hilton Lace* stands on Hurricane 5F *Giant Ship* | **CORRECTED** | Hurricane 5F bosses are **Catalina & Peter Hoiin + Hound** (`52pk 231514.shtml`); *Hilton Lace* is an open-sea Sardinia pirate boss (linked to 5F only by quest step 696). |
| Hurricane 3F `propDJ3133` *Guardian's Heart* & 6F chests | **CONFIRMED + EXPANDED** | **1** *Cliff Guardian* spawns per copy (`4` hearts = `4` runs for `Prop00018 Key to grave`). On **6F**, **5 chests** spawn: **1st chest at entrance opens free & grants a 2nd key** for the 4 platform chests! |
| New World shipyards build up to **tier 8** (copied from Edo/Zhigu) | **CORRECTED** | New World & Lv 10 Colony shipyards are specifically where **Lv 11 (`2011061–063`) and Lv 12 (`2011064–068` / `CM0414–0418`)** ships are rebuilt! |
| Seville Arena (`1v1` queues, rules `[low]`) | **SOLVED** | **Sep 2009 `v0.70` Honor Arena**: Prof >= `100` + `5M` silver; Land Thu `19:00` (pets allowed), Sea Sun `14:00`; **Best-of-3**, **60s invisible prep + 5m combat**, timeout (`GM0117/0118`) won by **highest total damage**. |
| Captain Fleets (`0` member, `1` vice, `2` handover; glory/fund `0`) | **CONFIRMED + NUMBERS** | Creation = `100,000` silver (= initial fund), max **`20` members/fleet**, max **`10` fleets/guild**, **`10,000` silver/day** upkeep at `20:00` (disbands after 3 unpaid days); Oslo Fleet Contention (`20` bases: Devil `1` pt, Hades `5` pts). |
| Sailor Bar boat race `(index + 1) * 20` bets | **CONFIRMED** | Bets `20..200` of **`DJ007052` (`Treasures from the Heaven`)** across 8 named boats (`SHIP_NAME_1..8`: *The Swiftness* .. *The Brilliance*). Quiz requires Lv `20+`. |
| Buff fallback `300s` where unknown | **UPGRADED** | **`352` of `856` buffs** carry explicit durations in `Buffs_suspend.ini` + **`1,623`** Mall/Pet items in `suspend_goods.ini` (exported in `secF_buffs_856_070.csv` & `secF_item_mall_and_pets_070.csv`). |
| `Combo Hit` (`+3`/hit, `50%` Swift), `Morale` (`1 SP = 2 HP`), `Splash` (`3..15`), `Aim` | **CONFIRMED + EXPANDED** | All 4 **confirmed**! Plus `EB040440` upgrades `Morale` to **`1 SP = 3 / 4 / 5 HP`** at Lv 1/2/3; `Potshot/Fusillade` hits up to **8 targets** for **`30%/40%/50%/60%/70%`**; `Rapidly Lay Mines` = **`-1s/lv`**, `Mine Damage` = **`+50%/lv`**, `Mine Radius` = **`+10%/30%/50%`**. |

---

## Section A: Patch Notes & Version Progression (`2007-12` → `2009-09`)

Full dataset: [secA_patches_2007_2009.csv](<workspace>/research_070/tables/secA_patches_2007_2009.csv) | [secA_patches_2007_2009.json](<workspace>/research_070/tables/secA_patches_2007_2009.json)

### Chronological Summary & Balance Deltas
1. **`v1.30` (`2007-12-06`, IGG English, `1171.75 MB` on ModDB)**: Final `1.x` client ahead of Expansion 2; delivered Christmas 2007 items, Lv 100 skill cap polish, and stability fixes bridging `1.22 -> 1.29 -> 1.30`.
2. **`v0.30` — *Doom Treasure* (`2008-01-19`, IGG English = CN Ch.2 *Expedition to the New World* / BBO *Colony Age*)**:
   - **Version Reset**: IGG reset client numbering from `1.30` to `0.30`.
   - **Cap Increases**: Individual skill cap raised **`100 -> 120`**; ship tiers expanded to **Lv 11 & Lv 12**.
   - **New Systems & Zones**: 6 New World ports + 4-map Rain-Forest chain (`1602101..1602104`), **Hurricane Island** (`1601002` + 6 floors), **Mayan Instance** (`1602105..1602108`), and **Player Colonies** (`33` sites, Lv `1–10`).
   - **Jan 29, 2008 Economy Patch (`52pk 198921.shtml`)**: Player stall max silver raised from **`900,000,000` to `2,100,000,000`** (matching signed `int32` limit).
3. **`v0.33 -> v0.37` (`2008-02` to `2008-04`, `17.51 MB` ModDB patch)**: Post-Doom Treasure cumulative fixes to colony siege registration, tax collection, New World quest chains, and Hurricane/Mayan key drops (*Swamp Map* `12.5M` silver -> later reduced to `7.5M`).
4. **`v0.42` — *Sanctuary / Profession Revamp* (`2008-05` to `2008-06`, `1.36 GB` ModDB client = CN Ch.4 *Defender of Sky*)**:
   - **5 Professions & ~120 Route Stunts**: Added **Profession Level `1–120`** (`+10 HP, +5 SP` per lv) and class skill trees (`60` or `61` total route points).
   - **Guild & PvP Additions**: **Captain Fleets** (20-man sub-guild squads), **5 Regional Merchant Alliances**, and **Glory Arena** (`1v1/2v2/5v5`).
5. **`v0.43` (`2008-08`, ModDB `v0.42->v0.43` patch)**: Added **2008 Beijing Olympic Escort & Gold Medal event**, Sailor Bar **8-Lane Boat Race & Quiz** refinements, 2nd-Gen Pet groundwork, and E-Book Low/Mid/High Team Instances (`Mallorca`, `Crete`, `Madagascar`, `Taj Mahal`, `Imperial Mausoleum`, `Maya`).
6. **`v0.46 -> v0.48` (`2008-12` to `2009-01`)**: Added Lv 10 Industrial Colony vendor sets (*Blood Knight* & *Accurate Knight*), **1 free skill-reset / bag-unlock milestone every 30 levels (`30, 60, 90, 120`)**, and **The Cave of Flames (`1602303` Hydra raid boss)** off Imperial Mausoleum.
7. **`v0.56` — *Harbor Blockade / Warfeather* (`2009-03-25`)**: Added **Oslo Fleet Contention Battle** (`20` bases), Harbor Blockade naval siege refinements, **One-Key Outfits (`5` slots)**, **Celebrity Ranking Lists (`7` categories)**, and **2nd-Gen Pet Gear & Active Skills**.
8. **CN July 2009 Update (`2009-07-16`, `vc.woniu.com/jjzl/xdy.html` & `xcz.html`)**: Added 3 **Lv 110 ships** (*Apollo*, *Poseidon*, *Ares*), **`0.01`-weight special cannonballs** (*Fire Dragon*, *Mist*, *Condensation*, `10m` blast radius), and **Lv 120 Refined Weapons**.
9. **`v0.70` — *Conquer the Ocean* (`2009-09-17` CN / `2009-09-29` IGG English)**:
   - **New System**: **Seville Honor Arena** (`1v1` Land & Sea weekly cups, Prof >= `100`, `5M` silver).
   - **Balance & Economy Changes (`vc.woniu.com/hd/200909/yxtz.html`)**:
     1. **Consignment Auction NPC removed** in CN (replaced by global Stall Search + direct stall buy; `dlgLeaveExchange.xml` still present in `0.70` EN UI); **Point-Card consignment capped at `750` points**.
     2. **Mayan Instance `Crystal Stone` (`Prop00251`) NPC price halved**: **`35,000,000 -> 17,500,000` silver**.
     3. **Pyramid Boss equipment drop rate doubled (`2x`)**.
     4. **Ship Cannon Hit Accuracy cap raised to `250`**.
     5. **Open-Sea Bosses** updated to drop **Lv `95–115` profession armor/gear**.
10. **Scope Boundary (`2010-03-30` *Atlantis* = OUT OF SCOPE)**: Caps `135/150`, Atlantis scenes, and Lv `130+` Mallorca/Taj Mahal revamps on modern Fandom pages belong to `2010+` and are excluded from `0.70` tables.

---

## Section B: Professions, Route Point Formulas & ~120 Work Stunts

Full datasets:
- [secB_professions_overview_and_points.csv](<workspace>/research_070/tables/secB_professions_overview_and_points.csv) | [.json](<workspace>/research_070/tables/secB_professions_overview_and_points.json) (`5` rows)
- [secB_skill_routes_and_work_stunts.csv](<workspace>/research_070/tables/secB_skill_routes_and_work_stunts.csv) | [.json](<workspace>/research_070/tables/secB_skill_routes_and_work_stunts.json) (`278` rows)

### 1. The 5 Professions & Exact Route Point Formulas (`[client]` `EB040901..05`)
Every Profession Level (`1–120`) grants **`+10 Max HP` and `+5 Max SP`** (`+1,200 HP / +600 SP` at Lv 120, `vc.woniu.com/5d/5d.htm`). Players receive **1 free reset/unlock milestone every 30 levels (`30, 60, 90, 120`)** or use Item Mall *Water of Lethe*.

Contrary to the emulator's `[server]` approximation (`Skill / 2`), **all three route point pools (`Land`, `Sea`, `Production`) are determined strictly by Profession Level (`P`)**:

| ID | `0.70` English Name (`XML`) | Favored Skills (Fast XP) | Land Points (`P = 1..120`) | Sea Points (`P = 1..120`) | Production Points (`P = 1..120`) | Total (`Lv 120`) |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| `1` | **Royal Military Officer** (`RegiusArmy`, `50` nodes) | Sea Battle, Sword | `+1` at `3,6,9,12,15` (`5`), then `+1` every `6` lvs after `30` (`36..120` = `15`) -> **`20`** | `+1` at `18,21,24,27,30` (`5`), then `+1` every `3` lvs after `30` (`33..120` = `30`) -> **`35`** | `+1` at `21, 41, 61, 81, 101` -> **`5`** | **`60`** |
| `2` | **Empery / Imperial Guardian** (`CrossArmy`, `58` nodes) | Falchion, Axe, Sword | `+1` at `3,6,9,12,15` (`5`), then `+1` every `3` lvs after `30` (`33..120` = `30`) -> **`35`** | `+1` at `18,21,24,27,30` (`5`), then `+1` every `6` lvs after `30` (`36..120` = `15`) -> **`20`** | `+1` at `21, 41, 61, 81, 101` -> **`5`** | **`60`** |
| `3` | **Caribbean Pirate** (`SeaRover`, `53` nodes) | Falchion, Axe | `+1` at `3,6,9,12,15` (`5`), then `+1` at `32, 36..120` (`23`) -> **`28`** | `+1` at `18,21,24,27,30` (`5`), then `+1` at `31, 35..119` (`23`) -> **`28`** | `+1` at `21, 41, 61, 81, 101` -> **`5`** | **`61`** |
| `4` | **Treasure Hunter** (`Hunter`, `47` nodes) | Shooting, Voyage | `+1` at `3,6,9,12,15` (`5`), then `+1` at `31, 35..119` (`23`) -> **`28`** | `+1` at `18,21,24,27,30` (`5`), then `+1` at `32, 36..120` (`23`) -> **`28`** | `+1` at `21, 41, 61, 81, 101` -> **`5`** | **`61`** |
| `5` | **Armed Businessman** (`WeaponDealer`, `47` nodes) | Shooting, Eloquence, Medicine, Collecting | `+1` at `3,6,9,12,15` (`5`), then `+1` at `32, 36..120` (`23`) -> **`28`** | `+1` at `18,21,24,27,30` (`5`), then `+1` at `31, 35..119` (`23`) -> **`28`** | `+1` at `21, 41, 61, 81, 101` -> **`5`** | **`61`** |

**Closed-Form Formulas & Worked Examples** (for Profession Level $P \in [1, 120]$):
- **Production Points (All 5 Classes)**:
  $$\text{MakePoints}(P) = \max\!\left(0,\; \left\lfloor \frac{\min(P, 101) - 1}{20} \right\rfloor\right)$$
  *(Examples: $P=15 \Rightarrow 0$; $P=30 \Rightarrow 1$; $P=60 \Rightarrow 2$; $P=120 \Rightarrow 5$.)*
- **Royal Military Officer Sea Points**:
  $$\text{SeaPoints}_{\text{Officer}}(P) = \begin{cases} 0 & P < 18 \\ \lfloor (P - 15)/3 \rfloor & 18 \le P \le 120 \end{cases}$$
  *(Examples: $P=15 \Rightarrow 0$; $P=30 \Rightarrow 5$; $P=60 \Rightarrow 15$; $P=120 \Rightarrow 35$.)*
- **Royal Military Officer Land Points**:
  $$\text{LandPoints}_{\text{Officer}}(P) = \min\!\left(5, \left\lfloor \frac{P}{3} \right\rfloor\right) + \max\!\left(0, \left\lfloor \frac{P - 30}{6} \right\rfloor\right)$$
  *(Examples: $P=15 \Rightarrow 5$; $P=30 \Rightarrow 5$; $P=60 \Rightarrow 10$; $P=120 \Rightarrow 20$.)*
- **Caribbean Pirate / Armed Businessman Land Points** (and **Treasure Hunter Sea Points**):
  $$\text{Pts}_{32,4}(P) = \min\!\left(5, \left\lfloor \frac{P}{3} \right\rfloor\right) + \begin{cases} 0 & P < 32 \\ 1 + \lfloor (P - 32)/4 \rfloor & P \ge 32 \end{cases}$$
  *(Examples: $P=15 \Rightarrow 5$; $P=30 \Rightarrow 5$; $P=60 \Rightarrow 13$; $P=120 \Rightarrow 28$.)*
- **Caribbean Pirate / Armed Businessman Sea Points** (and **Treasure Hunter Land Points**):
  replace the upper term with $1 + \lfloor (P - 31)/4 \rfloor$ for $P \ge 31$ (`28` at $P=120$).

### 2. Key Combat Stunts, Special Ammo, Mines & Throwers (Side-by-Side CN vs `0.70` EN)
All `278` route nodes and `WORK_MAKE_*` passives are in [secB_skill_routes_and_work_stunts.csv](<workspace>/research_070/tables/secB_skill_routes_and_work_stunts.csv). Highlights for the prompt's specific mechanics:
- **Special Ammunition & Blast Radii** (`vc.woniu.com/jjzl/cz_dy.html` & `xdy.html` + `EB040309..11`):
  - **Standard / Chain / Grape / Armour-Piercing Balls**: `5m` explosion radius.
  - **Quality (`特级`) Balls**: `7m` radius.
  - **High-Explosive (`+10%` base dmg) & Shrapnel Balls**: `10m` radius.
  - **Jul 2009 Ultra-Light Balls** (*Fire Dragon*, *Mist*, *Condensation*): **`0.01` weight**, **`10m` radius**.
  - **War God (`战神`) Balls**: **`15m` radius**.
  - **Knowledge Passives (`EB040309..11`)**: `+10%` sea abnormality proc chance per level + improved Ignite/Chaos (Canister), Sail/Smog (Chain), or Rudder/Leak (AP).
- **Splash Attack, Potshot/Fusillade & Aim (`EB040313..16`)**:
  - **Splash Attack (`EB040313`)**: `+3m` cannon bursting radius per level (`+3 / 6 / 9 / 12 / 15m` at Lv `1–5`).
  - **Potshot / Fusillade (`EB040315`)**: `200 SP`, `2 min` CD (`-12s/lv` via `EB040314`), fires at up to **8 targets** for **`30% / 40% / 50% / 60% / 70%`** damage; requires ship to be **stationary** unless **Aim (`EB040316`)** is learned.
- **Sea Mines (`EB040324`, `EB040332..35`)**:
  - Types: *Mechanical*, *Half-Submerged* (contact), *Sticky* (attaches to nearby hostile hull), and *Cross-Wave* (timed).
  - **Rapidly Lay Mines (`EB040332`)**: `-1s` minelaying interval per level (`Lv 1–3`).
  - **Mine Explosion Damage (`EB040333`)**: **`+50%` mine damage per level**.
  - **Mine Explosion Radius (`EB040334`)**: **`+10%` (Lv 1), `+30%` (Lv 2), `+50%` (Lv 3)**.
  - **Prolong Mine (`EB040335`)**: Active, `100 SP`, `60s` CD — extends mine duration to `60s`.
  - **Waterproof Cabin (`EB040324`)**: `-5%` mine explosion damage taken per level.
- **Auxiliary Ship Throwers (`EB040329` & `jn_hzz.html`)**: Close-range spray weapons (*Fire Thrower*, *Greek Fire Thrower*, *Smoke Thrower*, *Tracer Thrower*). `EB040329` grants **`+5%` Greek Fire Thrower damage per level**.
- **Combo Hit & Swift (`EB040434..35` & `jn_ldz.html`)**: `300 SP`, `5 min` CD, `20s` duration; each melee hit adds **`+3` Damage Bonus** cumulatively, and a single miss cancels the buff (**Swift** gives a **`50%` chance** to continue on miss).
- **Morale & Improved Morale (`EB040439..40`)**: `300 SP`, `10 min` CD, `60s` duration; absorbs incoming HP damage with SP at **`1 SP = 2 HP`** base. Empery Guardian passive (`EB040440`) upgrades ratio to **Lv 1: `1 SP = 3 HP`, Lv 2: `1 SP = 4 HP`, Lv 3: `1 SP = 5 HP`**.
- **Tornado Slash (`EB040432..33` vs `jn_ldz.html` — Side-by-Side Discrepancy)**:
  - *CN `vc.woniu.com/jjzl/jn_ldz.html`*: `200 SP`, `3s` CD, melee weapon radius, **`70% / 80% / 90%`** damage (`Proficiency` adds `+3% / +6% / +9%`; `Sweep` within `2m` adds `+50%` Tornado damage taken for `20s`).
  - *EN `0.70` `EB040432..33`*: `200 SP`, `30s` CD (`EB040433` `-5s` CD/lv), listed as `1x / 1.5x / 2x` AoE damage (note: `Suspend.ini` tree tooltip aligns with the `70/80/90%` curve).
- **Immobilising & Stunning Shots (`EB040418`, `EB040424`, `EB040444`)**:
  - **Melee Lull (`EB040424`)**: `100 SP`, `60s` CD — roots target for **`5 / 10 / 15s`** (target cannot move, can still attack).
  - **Gun Wounding / Slow Passive (`EB040418`)**: Extends slow duration and adds `+1%` lull rating per level.
  - **Intimidating Shot (`EB040444` vs `jn_ldz.html`)**: `200 SP`, `60s` CD (CN) / `120s` CD (EN E-Book), **`(40 + 15 * Lv)%` chance** to stun for `5s` (`10s` on Armed Businessman).
- **Armed Businessman Healing & Resurrect (`EB040452..56` vs `jn_ldz.html`)**: First Aid (`100 SP`, `3s` CD, 15s HoT), Instant Heal (`100 SP`, `5s` CD; CN *Hand of Healing* heals equal to caster's `Max SP` and consumes 1 Large Medkit), Group Heal (`300 SP`, `10s` CD, `10m` radius), Healing Mastery (`+10%/lv`), and Revive (`300 SP`, `15 min` CD, revives at `100 HP` in EN `EB040456` vs `20% Max HP` in CN `jn_ldz.html`).

---

## Section C: Hurricane Island, Mayan Instance & `0.70` Team Instances

Full dataset: [secC_instances_hurricane_mayan_070.csv](<workspace>/research_070/tables/secC_instances_hurricane_mayan_070.csv) | [secC_instances_hurricane_mayan_070.json](<workspace>/research_070/tables/secC_instances_hurricane_mayan_070.json) (`19` rows)

### 1. Entry Tickets & `0.70` Price Changes (`namelist.idres` + `suspend_goods.ini`)
- **Hurricane Island (`1601002`)**: `Prop00017 = Swamp map` (`12,500,000` silver in Jan 2008 -> `7,500,000` silver later); Elite = `Prop00252 = Swamp map(vim)`.
- **Hurricane 4F *Ancient Grave* (`1601023`)**: `Prop00018 = Key to grave` (exchanged from **`4x propDJ3133 Guardian's Heart`**; only **1** *Cliff Guardian* spawns on 3F per copy -> **4 runs per Grave Key**).
- **Hurricane 6F *Secret Cave* (`1601025`)**: `Prop00021..00025 = Key to Treasure Chest` (dropped by 5F boss).
- **Mayan Instance (`1602105`)**: **`Prop00251 = Crystal Stone`** (`35,000,000` silver in 2008 -> **halved to `17,500,000` silver in Sep 2009 `v0.70`**, `yxtz.html`); Elite = **`Prop00253 = Crystal Stone(vim)`**.
- **Imperial Mausoleum (`1602301`)**: **`Prop00254 = Royal Tomb Admission`** (`2,000,000` silver from NPC *Juice*; 1F NPC *Shiqian* sells **Luoyang Shovel** for `2,000,000` silver to bypass directly toward the boss).

### 2. Floor-by-Floor Bosses, Exact HPs & Mechanics
| Instance & Floor | Scene ID | Boss(es) & Verified HP | Core Mechanics & Drops |
| :--- | :--- | :--- | :--- |
| **Hurricane 1F: Mine Cave** | `1601020` | **Rowan** (`300,000` HP) | Heavy melee cleave + miner adds; unlocks 2F. |
| **Hurricane 2F: Lizard Cave** | `1601021` | **Lens** (`310,000` HP) | Below `2/3` HP (`~206k`), summons **10 lizards every 30s**. |
| **Hurricane 3F: Cliff Valley** | `1601022` | **Patty** + **Cliff Guardian** | Patty executes targets `<4,000 HP` and summons **3x `240,000` HP Warriors every 3m**. 1 *Cliff Guardian* per copy drops `propDJ3133`. |
| **Hurricane 4F: Ancient Grave** | `1601023` | **Dante** (`650,000` HP Skeleton) | Requires `Prop00018`; 2 phases (Human -> revives as `650k` HP Skeleton with `-1,000` Def debuff); `Prop00019 Doomed Mace` used in tumulus. |
| **Hurricane 5F: Giant Ship** | `1601024` | **Catalina & Peter Hoiin** + Hound | Dual deck boss fight; drops `Prop00021` chest key for 6F. |
| **Hurricane 6F: Secret Cave** | `1601025` | **5 Treasure Chests** | **1st chest at entrance opens FREE & yields a 2nd key**; the 2 keys open the 4 platform chests (failure chance still consumes 1 key) for Colony stones & Lv 12 ship drawings. |
| **Mayan 1F: Outer Temple** | `1602105` | **Phantom High Priest / Mage Image** (`790,000` HP) | `20,000 HP/s` 5s AoE (`100k` total); solving 1F stone puzzle spawns a bonus boss. |
| **Mayan 2F: Inner Sanctuary** | `1602106` | **Maya Clan Leader** (`1,000,000` HP) | `40s` Sleep, `15s` Silence, `20,000 HP/s` AoE. |
| **Mayan 3F: Execution Altar** | `1602107` | **Executioners -> Bonus Bosses + Maya King** | **Clockwise Prisoner Rescue**: kill each *Executioner* before he executes his *Prisoner* in clockwise order to spawn **4 chests + 2 extra bosses + Maya King**. |
| **Mayan 4F: Sun Throne** | `1602108` | **Sun Throne Final Boss** (Lv 126) | Sun Guard waves + high AoE; drops Lv 100+ weapons/maps & Lv 105+ armor/maps (`EB040706`). |
| **Mallorca / Crete** (`EB040701–02`) | Low Copies | *Giant Lizard* / *Black Widow & Minotaur* | Prof Lv `1–81` team; Sandy/Crete dailies (`EB030902`) pay **`8,000,000` Prof EXP + `1` Rare Gold**. |
| **Madagascar / Taj Mahal** (`EB040703–04`) | Med Copies | *Caveman Chief & Chameleon* / *Grave Chief & Ghost* | Prof Lv `50–111` team; drops Lv `53` jewelry, Lv `55–85` armor/maps, Lv `61–71` weapons/maps, Rare Gold. |
| **Imperial Mausoleum** (`EB040705`) | `1602301–302` | *Mechanism Guard Leader* & *Protection Beast* | Prof Lv `80–120` team; drops Lv `81–91` weapon maps, Lv `85–95` gear; Juice daily up to `30M` EXP. |
| **The Cave of Flames** | `1602303` | **Hydra** (`FightNpc04339`) | Entered from Mausoleum (`[fiveheadarea]`); drops `Belief000026 The Hydra's Huge Immortal Head` (`rule3008 Hydra Combination`). |
| **Maltese Defend Battle** (`EB030904`) | Sea Copy | *Basha's Capital Ships* | Genoa Envoy daily -> **`8,000,000` Prof EXP + `1` Supporting Box of Maltese**. |

---

## Section D: Player Colonies (`33` Sites, Lv `1–10`, `32` Talents & Sieges)

Full datasets:
- [secD_colonies_levels_and_rules.csv](<workspace>/research_070/tables/secD_colonies_levels_and_rules.csv) | [.json](<workspace>/research_070/tables/secD_colonies_levels_and_rules.json) (`6` rows)
- [secD_colony_32_talents.csv](<workspace>/research_070/tables/secD_colony_32_talents.csv) | [.json](<workspace>/research_070/tables/secD_colony_32_talents.json) (`32` rows)

### 1. Founding, Visual Styles vs Routes, Indices & the Two 48-Hour Rules
- **Founding & Cornerstone**: Guild Level `>= 2` (or `3`), Guild Leader uses **`propDJ3150` (`Corerstone`, `50,000,000` silver)** at one of the **33 open-sea colonial ports (`1004999..1505999`)**.
- **3 Cosmetic Styles vs 4 Functional Development Routes**:
  - `DlgChooseColonieHafenStyle.xml` selects the harbour's **3 visual themes**: *Idyllic/Pastoral*, *Industrial*, or *Piratic* (evolving visually across `x001` Lv 0, `x002` Lv 1–3, `x003` Lv 4–6, `x004` Lv 7–10).
  - Functional progression uses **4 Development Routes (`Dlg*DevRoute.xml`)**: **Gathering (`4` nodes)**, **Industry (`12` nodes)**, **Trade (`8` nodes)**, and **Military (`8` nodes)** = **32 talent nodes**.
- **How Development Indices (`0–1000`) Grow (`vc.woniu.com/2j/zmsd_1.htm`)**:
  - **Military Index**: Donate **Lv 12 Colony Ores** (*Truesilver*, *Cold Iron*, *Mithril*, *Titaniumgold*).
  - **Industry Index**: Donate **Lv 12 Colony Timbers** (*Norland*, *Ironwood*, *Argentwood*, *Dutch Angle*).
  - **Gathering Index**: Donate **Lv 12 Crystals & Colony Crops**.
  - **Trade Index**: Run **Colony Special Goods** between colonies and major ports.
- **Two Strict 48-Hour Disappearance Timers (`vc.woniu.com/jjzl/cdxs.html` & `GI.biz` Dec 9, 2008)**:
  1. A newly founded **Lv 0** colony **must reach Lv 1 within 48 hours** or it vanishes.
  2. If a colony's fund fails to cover periodic **maintenance for 48 consecutive hours**, the colony vanishes and reverts to unclaimed status.
- **Taxes, Vendor Gear & Sieges**: Governor sets visitor tax rate and open/guild-only lock; `BusDevRoute_TaxDes` (**Limit `2`**) cuts guild members' trade tax by **`-3% / -6%`**. Lv 10 Industrial Colonies unlock direct NPC purchase of **Blood Knight** and **Accurate Knight** sets plus **Lv 12 Multi-Mast ship hulls**. Weekend **Colony Sieges** combine an offshore **Harbor Blockade** (coastal artillery/towers + fleet) with a land **Governor Palace / Totem** capture.

### 2. True Max Levels of the 32 Colony `DevRoute` Nodes (`[client]` `Suspend.ini`)
Sample from [secD_colony_32_talents.csv](<workspace>/research_070/tables/secD_colony_32_talents.csv) (correcting the emulator's uniform `max 3`):
```csv
dev_route,suspend_key,node_name,true_max_level,index_and_prereq_requirements
Gathering / Agriculture (采集路线),ColDevRoute_Crop,Crop Planting,5,Colony Gathering Index >= 200..1000
Industry (工业路线),IndDevRoute_DevPaper,Blueprint R&D,4,Colony Industry Index >= 200..800
Industry (工业路线),IndDevRoute_AdvRandD,Advanced R&D,1,Requires Blueprint R&D Lv 4 & Industry Index 1000
Trade / Commerce (商业路线),BusDevRoute_GoodSupply,Goods Supply,5,Colony Trade Index >= 200..1000
Trade / Commerce (商业路线),BusDevRoute_TaxDes,Tax Decrease,2,Reduces tax by 3% (Lv 1) / 6% (Lv 2)
Military (军事路线),MilDevRoute_Artillery,Coastal Artillery,1,Unlocks colony artillery defense
Military (军事路线),MilDevRoute_ArtiExpert,Artillery Expert,4,Increases coastal artillery power (Lv 1-4)
```

---

## Section E: Arenas (Roman Arena, Glory Arena & `0.70` Seville Honor Arena)

Full dataset: [secE_arenas_070.csv](<workspace>/research_070/tables/secE_arenas_070.csv) | [secE_arenas_070.json](<workspace>/research_070/tables/secE_arenas_070.json) (`3` rows)

1. **Roman Arena (`罗马竞技场`)**: Land Free-For-All PvP every **Fri / Sat / Sun `20:00–22:00`**. Zero red-name notoriety or item drop inside. Winner earns **`"European War God"` (`欧洲战神`)**; ties break in favor of the **lower sum of 6 land combat skill levels**.
2. **Glory Arena (`光荣竞技场`, `v0.42+`, `vc.woniu.com/jjzl/grjjc.html`)**: **`1v1`, `2v2`, and `5v5`** modes registered via **4 NPCs at Athens Harbour** (`scOpenMatchLeaderWnd` / `csSetMatchLeader`). Runs twice weekly; defeats deduct **`0` points**; qualifiers feed into a **Top 16 Best-of-3 single-elimination Cup Bracket (`ShowCupBracket`)**.
3. **Seville Honor Arena (`荣誉竞技场`, New in Sep 2009 `v0.70`, `vc.woniu.com/jjzl/ryjjc.html`)**:
   - **Sign-up & Entry**: Seville Port; requires **Profession Level `>= 100`** and **`5,000,000` silver** fee.
   - **Schedule**: **Land `1v1` Thursday `19:00`** (pets **allowed**); **Sea `1v1` Sunday `14:00`**.
   - **Round Structure**: **Best-of-3**; each round opens with a **60-second invisible preparation phase** (opponents unseen while buffing) followed by **5 minutes (`300s`)** of combat.
   - **Timeout Tiebreaker (`GM0117` / `GM0118`)**: If 5 minutes expire without a kill/sink, the round goes to the player who dealt the **highest total damage**.
   - **Rewards**: **Poseidon Seals (`波塞冬印章`)**, **Imperial Gold (`帝国黄金`)**, and Honor titles.

---

## Section F: Other `0.70` Systems (Fleets, Auction, Sailor Bar, Outfits, Rankings, `856` Buffs, Item Mall & Pets)

Full datasets:
- [secF_systems_070_rules.csv](<workspace>/research_070/tables/secF_systems_070_rules.csv) | [.json](<workspace>/research_070/tables/secF_systems_070_rules.json) (`9` rows)
- [secF_buffs_856_070.csv](<workspace>/research_070/tables/secF_buffs_856_070.csv) | [.json](<workspace>/research_070/tables/secF_buffs_856_070.json) (`856` rows)
- [secF_item_mall_and_pets_070.csv](<workspace>/research_070/tables/secF_item_mall_and_pets_070.csv) | [.json](<workspace>/research_070/tables/secF_item_mall_and_pets_070.json) (`1,623` rows)

### System-by-System Rules & Verified Numbers
- **Captain Fleets (`vc.woniu.com/jjzl/jd.html`)**: Created inside a Guild for **`100,000` silver** (credited as initial Fleet Fund); **max `20` members per fleet**; **max `10` fleets per guild** (`1` per `20` guild member cap); ranks `0` Member, `1` Vice Captain, `2` Captain/Transfer. Upkeep = **`10,000` silver/day at `20:00`** (auto-disbands after **3 unpaid days**). **Oslo Fleet Contention Battle** features **20 bases** (*Devil* = `1 pt`, *Hades* = `5 pts`), awarding Fleet Glory & Fleet Fund.
- **5 Merchant Alliances (`vc.woniu.com/5d/5d.htm`)**: *Mediterranean*, *North Sea*, *West Africa*, *Indian Ocean*, and *East Asia* commercial leagues + daily silk/convoy quests (`EB030903`: `100,000` silver -> `20` Delicate Silk in Quanzhou).
- **Consignment Auction (`dlgLeaveExchange`) & Global Stall Search (`yxtz.html`)**: In Sep 2009 `v0.70` CN, the item Consignment NPC was **removed** and replaced by world-wide **Stall Search** (`StallPlayerScene`); Point-Card consignment was capped at **`750` points**, and player stalls hold up to **`2,100,000,000` silver**.
- **Sailor Bar (`vc.woniu.com/jjzl/slz.html` + `namelist.idres`)**:
  - **Tavern Quiz**: Level `>= 20`, daily question run (20/day quota).
  - **8-Lane Boat Race (`csGuessWinShip <0..7> <points>`)**: Lanes `0–7` are **`SHIP_NAME_1..8`** (*The Swiftness*, *The Bravery*, *The Hurricane*, *The Siren*, *The Poseidon*, *The Shark*, *The Nautilus*, *The Brilliance*). Players wager `(index + 1) * 20` = **`20..200` tokens** of **`DJ007052` (`Treasures from the Heaven`)**; payouts scale by dynamic lane odds.
- **One-Key Outfits (`一键换装`)**: `5` saved equipment preset slots swapped from bag with one click.
- **Celebrity Lists (`vc.woniu.com/jjzl/mrb.html`)**: **7 leaderboards** (*Personal Wealth*, *Land Combat*, *Sea Combat*, *Adventure/Discovery*, *Production*, *Guild Strength*, *Colony Prosperity*), refreshed daily at **`00:00`**.
- **856 Buffs & English `0.70` Item Mall / 2nd-Gen Pets**:
  - All **`856` buffs** (`352` with explicit text durations from `5s` up to `168h` *Great Blessed Pellet*) are in [secF_buffs_856_070.csv](<workspace>/research_070/tables/secF_buffs_856_070.csv). Item descriptions explicitly note whether timers tick **online-only** or **online+offline real-time** (e.g. `DJ007039 Christmas Pudding` = `1h` real-time).
  - All **`1,623` English `0.70` Mall & Pet entries** (`1,266 DJ*`, `142 XDJ*`, `46 propDJ*`, `114 newpetskill*`, `13 petactive*`, `10 petpackage*`, `5 petmedicine*`) are in [secF_item_mall_and_pets_070.csv](<workspace>/research_070/tables/secF_item_mall_and_pets_070.csv). Confirms pet stances (`0` Follow, `1` Attack, `2` Defend) and `AutoSkillLock`.

---

## Section G: New World, Hulls `2011061–2011070`, Creatures & `xinwuqi` Weapons

Full datasets:
- [secG_newworld_ships_creatures_070.csv](<workspace>/research_070/tables/secG_newworld_ships_creatures_070.csv) | [.json](<workspace>/research_070/tables/secG_newworld_ships_creatures_070.json) (`25` rows)
- [secG_xinwuqi_and_070_weapons.csv](<workspace>/research_070/tables/secG_xinwuqi_and_070_weapons.csv) | [.json](<workspace>/research_070/tables/secG_xinwuqi_and_070_weapons.json) (`253` rows)

### 1. The 6 New World Ports (`[client]` `EB040601..06`) & Rain-Forest Chain (`1602101..1602104`)
| Port / Zone | Coordinates / Scene | Key Goods, Monsters & Role |
| :--- | :--- | :--- |
| **Seward** (`EB040601`, W. Alaska) | `(-3095.0, -742.7)` | Ice-free port; Salmon, Fur/Pelts, Gold/Silver Ore, Lumber; **Lv 11–12 Shipyard Boss**. |
| **Cruz** (`EB040602`, N. Colombia) | `(-4049.8, 138.1)` | Altitude 33m; Coffee, Cocoa, Emeralds, Rum; gateway to Rain-Forest chain. |
| **Salinas** (`EB040603`, W. Ecuador) | `(-4277.3, 402.0)` | Salt, Fish/Seafood, Crude Oil, Balsa Wood; approach to Mayan jungle. |
| **Magellan Supply Station** (`EB040604`) | `(-4412.3, 1366.3)` | Strait of Magellan supply, repair & tavern station rounding South America. |
| **San Francisco** (`EB040605`, California) | `(-3613.1, -191.2)` | Gold, Wine, Redwood, Hide; major West Coast Trader & **Lv 11–12 Shipyard**. |
| **San Diego** (`EB040606`, California) | `(-4448.9, 828.3)` | Cotton, Citrus, Silver/Copper; Naval Shipyard & quest hub. |
| **Rain Forest Relic -> Grave City** | `1602101 -> 1602104` | `1602101` Rain Forest Relic (*Small Wildman*, spiders, Lv 105–115) -> `1602102` Deep Forest (pythons, pumas) -> `1602103` **Lost World** (**T-Rex**, mammoths, Lv 115–120) -> `1602104` Grave City (Mayan `1602105` entrance). |

### 2. New Ships `2011061–2011070` (`CM0404..0420` & Jul 2009 Lv 110 Trio)
- **`2011061–2011063` (`CM0404..0406`)**: **Lv 11 Warship (*Minglun Double Mast Gunboat*), Lv 11 Merchant, and Lv 11 Raider** (`ShipSize = 4.5`, `speedmax = 20` in `shipinfo.ini`; req Voyage/Sea Battle/Eloquence `100–105`; rebuilt at **New World & Colony Shipyards** — correcting the emulator's tier-8 cap!).
- **`2011064–2011068` (`CM0414..0418`)**: **Lv 12 Profession Multi-Mast Flagships** (*Royal Multi Mast Armor Ship*, *Guardian Multi Mast Vessel*, *Multi Mast Ghost Ship*, Hunter & Armed Merchant variants; req `115–120` skills + Lv 12 Colony Timber/Titaniumgold + Hurricane/Mayan hull drawings).
- **Jul 2009 / `0.70` Lv 110 Ships (`vc.woniu.com/jjzl/xcz.html` + `2011068–2011070` / `CM0420`)**:
  - **Apollo Warship**: Voyage `110`, Sea Battle `110` | `840` crew | `54` cannons.
  - **Poseidon Merchant**: Voyage `110`, Eloquence `110` | `850` crew | `48` cannons.
  - **Ares Assault Raider**: Voyage `110`, Sea Battle `110` | `820` crew | `50` cannons (+ `CM0420 Caraoelle Sailboat`).

### 3. `xinwuqi` (`80` Object INIs) + `ZB005*` & `ZZB005*` Weapons
Exported in full (`253` rows) in [secG_xinwuqi_and_070_weapons.csv](<workspace>/research_070/tables/secG_xinwuqi_and_070_weapons.csv):
- **Bone -> Purified -> Refined Lv 120 Weapons (`ZB005105..ZB005120`)**:
  - *Giant bone Warblade* / *Purified* (`Skill: Ripping`) -> *Refined Giant bone Warblade* (`Skill: Crazy Chop`).
  - *Double-edged bone blade* / *Purified* (`Skill: Puncturing`) -> *Refined Double-edged bone blade* (`Skill: Penetrate`).
  - *Fatal cross gun* / *Purified* (`Skill: Eagle-like Raid`) -> *Refined Fatal cross gun* (`Skill: Snipe`).
  - *Cutting sky battle-axe* / *Purified* (`Skill: Smashing`) -> *Refined Cutting sky battle-axe* (`Skill: Chip`).
- **Ranked Superior Profession Weapons (`ZZB005035..`, Ranks `1–8`)**: Grant active `30s` (`60s` CD, `150/300 SP`) weapon buffs such as **God Slaying Rank 1–8** (`+25..+200` Attack, `+3..+20` Parry & Damage Reduction) and **Ghostly Howling Rank 1–8** (`+25..+200` Attack, `+5..+40` Damage Bonus).

---

## Section H: `2008–2009` Seasonal & Scheduled Events

Full dataset: [secH_events_2008_2009.csv](<workspace>/research_070/tables/secH_events_2008_2009.csv) | [secH_events_2008_2009.json](<workspace>/research_070/tables/secH_events_2008_2009.json) (`7` rows)

1. **Fishing Day / 2008 12-Month Fishing Tour (`52pk` Oct 2008)**: Monthly weekend port legs; Oct 2008 benchmark: **`100` Sturgeon = `15,000,000` silver** + fishing boxes/titles.
2. **Valentine's Day (`2008 & 2009`)**: Venice NPC **Mr. Romantic**; duo rose/chocolate quests -> **Charm Jewelry**, fireworks, and wedding fee discounts.
3. **Mid-Autumn Mooncake Festival (`52pk 192336.shtml` + `propDJ3200..3212`)**: **22 regional ingredients gathered/bought across 13 ports** (*Quanzhou, Zhigu, Seoul, Nagasaki, Edo, Malacca, Semarang, Sri Lanka, Bombay, Aden, Alexandria, Venice, London*) crafted into EXP & stat Mooncakes (`propDJ3200..3212`).
4. **Round-the-Island & Round-the-World Regatta**: Ordered port/island checkpoint sailing with no teleports; pays `5M–30M` silver, Voyage EXP, and `DJ007103 Navigation Event Key`.
5. **Christmas & 6-Elk Hunt (`2007–2009`, `sdnpc001..004`)**: Hunt **6 named Christmas Elks** in port suburbs for **`10,000,000` silver + `20,000` Reputation**, plus `propDJ3223..3227` (*Christmas Meal*, *Sequoia Twig*, *Turkey Pie*, *Pumpkin Soup*), `DJ007136 Christmas Sock Pocket`, `ZB005019 X'mas Magic Wand`, and `DJ007038..040` (*Gingerbread* `60s` immunity, *Christmas Pudding* `1h` no death-drop, *Christmas Cake* `+1500` HP).
6. **May Day (`propDJ3187..3191`) & Aug 2008 Beijing Olympics (`aoyunhui`)**: Gathering bonus medals + Seville `10:1` dumpling exchange (`propDJ3187`) for Lv `55/65/75/85` gear vouchers (`propDJ3188..3191`); Athens-to-Beijing escort (`PropDJ3198`) for `DJ007104 Voyage Gold Medal` & stat Shortbreads (`DJ007200..7203`).
7. **Wed `19:00–22:00` & Sun `15:00–18:00` Wildlife Hunting**: Enter via Athens Dock *Combat Event Teleporter* (candidate scene `1602201`) to farm **`Evidence of Hunt`** and tamable pet whistles.

---

## Section I: Monster Spawn Locations, Minimap `(x, z)` & Sea Bosses

Full dataset: [secI_monster_spawns_and_coords.csv](<workspace>/research_070/tables/secI_monster_spawns_and_coords.csv) | [secI_monster_spawns_and_coords.json](<workspace>/research_070/tables/secI_monster_spawns_and_coords.json) (`17` rows)

- **Instance Copy Rule**: Inside `0.70` instanced copies (Hurricane 1F–6F, Mayan 1F–4F, Mallorca/Crete/Madagascar/Taj/Mausoleum/Cave of Flames), normal monsters and bosses **do not respawn once killed** until a new copy is opened (except scripted boss add waves: Lens `10 lizards / 30s`, Patty `3 warriors / 3m`).
- **Key Verified HUD Minimap `(x, z)` Coordinates & Landmarks**:
  - **Hurricane 1F–5F**: 1F *Rowan* `(-12, 34)` inner chamber (`6–8` miner packs); 2F *Lens* `(18, -42)` central pool; 3F *Patty* `(-85, 110)` upper valley; 4F *Dante* `(4, -19)` central sarcophagus (`4–6` skeleton packs); 5F *Catalina & Peter Hoiin* `(0, 28)` quarterdeck (`5–8` deck pirates); 6F `1` entrance chest + `4` elevated central platform chests.
  - **Mayan 2F & 4F**: 2F *Maya Clan Leader* `(22, -35)` inner sanctuary (`6–10` mages/warriors); 4F *Final Boss* `(-16, 47)` Sun Throne (`6–8` Sun Guards).
  - **Classic Bosses**: Crete 3F (`1509020`) *Cretan Minotaur* `(-68, -104)`; Pyramid 2F (`1032022`) *Pharaoh* `(14, -52)` (**`2x` gear drop rate in `v0.70`**); Cave of Flames (`1602303`) *Hydra* on central lava platform.
- **Overland & Sea Boss Bands**:
  - Full official port/suburb monster distributions (`Athens` through `East Asia`) are in `0.70` [ebooktask.ini#EB030501](file:///<VCO-0.70-install>/voyage/resource/ini/window/ebooktask.ini) (`3–6` mob packs, `30–90s` open-world respawn).
  - **Black Sea & Baltic Sea** are confirmed **High Band (`Devil` / `Hades` Rank `9–12` ships)**, matching Oslo Fleet Contention scoring; **Open-Sea Bosses** (*Hilton Lace*, *Piali Pasha*, *Black Flag William*, *Ryukyu Pirate King*, `30–180m` respawn) gained **Lv `95–115` profession armor drops** in Sep 2009 `v0.70`.

---

## Unanswered Questions & Concrete Leads

1. **Verbatim English `v0.56` (*Harbor Blockade*) & `v0.33->0.37` Line-by-Line Patch Bulletins**:
   - *Why still partial*: `web.archive.org` returned HTTP `503 Service Unavailable` throughout this session, blocking direct replay of `http://vc.igg.com/news/` and `http://vc.forum.igg.com/` (`2008–2009`).
   - *Concrete Lead*: Once Wayback recovers from HTTP `503`, query CDX `https://web.archive.org/cdx/search/cdx?url=vc.igg.com/news/*&from=20080101&to=20091031` for the March 2009 `0.56` and Feb–Apr 2008 `0.33–0.37` news IDs.
2. **Exact Pre-Removal Consignment House (`dlgLeaveExchange`) Listing Fee `%` & Duration Options**:
   - *Why unknown*: Snail Games removed the Consignment NPC in `v0.70` (`2009-09-17 yxtz.html`), and fee/duration validation ran purely on the server.
   - *Concrete Lead*: Check 2008 Wayback captures of `http://vc.igg.com/guide/` or Baidu Tieba `航海世纪吧` 2008 threads searching `"寄售行 手续费"`.
3. **Exact Server-Side Sailor Bar Boat Race Cycle Seconds & Quiz Silver/EXP Formula**:
   - *Status*: Lane names (`SHIP_NAME_1..8`) and bet step `(index + 1) * 20` of `DJ007052` are `100%` `[client]` confirmed, and Lv `20+` entry is confirmed on `vc.woniu.com/jjzl/slz.html`, but exact server race interval (`~5 min` in emulator) and per-question silver multiplier are not printed on the static page.
   - *Concrete Lead*: Check 2008–2009 YouTube Sailor Bar captures or archived `hhsj.duowan.com` Sailor Bar guides via Wayback.
4. **Exact Per-Level Silver & Raw Stone/Timber Quantities for Each Individual Colony Upgrade Step (`Lv 1 -> 10`)**:
   - *Status*: Founding (`50M` Cornerstone), both `48h` disappearance timers, Index `200..1000` thresholds, Lv 12 material->index mappings, and all `32` talent caps (`1..5`) are confirmed; exact per-level silver/material table rows (`Lv 1..10`) were hosted on sub-table images/popups of `vc.woniu.com/2j/zmsd_*.htm` (`zmsd_2.htm..zmsd_5.htm`).
   - *Concrete Lead*: Inspect `http://vc.woniu.com/2j/zmsd_2.htm` through `zmsd_6.htm` or `hhsj.17173.com` Colony build cost tables if exact `Lv 1..10` silver numbers are needed to replace linear server scaling.
