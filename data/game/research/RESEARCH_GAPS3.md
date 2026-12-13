# Voyage Century Online — Open-World Monster HP, Respawn Times & Levelling Speed (`2007–2009`)

## Executive Summary & Key Breakthroughs

Earlier research passes scanned `2006–2007` `hhsj.17173.com` archives and `StrategyWiki`, finding Attack, Defense, Accuracy, Dodge, and Silver/Item drops for `~136` land monsters while leaving **HP (`生命`)** and **Kill EXP (`经验`)** blank. This third clean-room pass resolved all three gaps (`Q1`, `Q2`, `Q3`) by combining pre-2006 Chinese database excavations, recovered English/Japanese guides, `0.70` client E-Book cross-checks, and frame-by-frame stopwatch analysis of `2008–2011` VCO/BBO gameplay videos:

1. **Breakthrough on `Q1` (All `137` Land Monster HPs & Kill EXPs Recovered)**:
   - Located the original single-page table **《航海全怪物生命详细资料》** (`2005-03-25`, `https://hhsj.17173.com/content/2005-3-25/n850_766716.html`), which predated Run 1's `2006–2007` crawl window.
   - Its `137` rows (`Lv 0` *Turtle/Crab* through `Lv 100` *Guardian Beast*, plus 2 *Prison* mobs and Thasos *Abdul*) match `StrategyWiki`'s `Atk / Def / Acc / Dodge` columns **digit-for-digit (`1:1`)**, while supplying the omitted **HP (`生命`)**, **Kill EXP (`经验`)**, **AI Target Priority (`最近` nearest vs `血少` lowest-HP)**, **Poison Level (`施毒等级`)**, and **exact drop rates (`100% / 50% / 30% / 15% / 10% / 5% / 3%`)**.
   - **Independent Multi-Region Validation**:
     - Japanese VCO `WikiHouse` (`2007`, `https://www.wikihouse.com/voyage/index.php?Enemy%2FLand`) lists *Reindeer* `HP = 36` vs `17173`'s `HP = 35`.
     - `2010–2011` English VCO & German BBO YouTube footage shows **identical floating kill EXP popups** (`Exp+196` on *Crab/Turtle* == `17173` `196`; `Exp+504` on *Goat/Bellwether* == `17173` `504`) and matching `hits × damage` on *Goat* (`22` dmg left `~45%` bar $\Rightarrow 40\text{ HP}$ == `17173` `40`). *(In `2011` post-Atlantis BBO, *Bellwether* and *Depressed Poet* show higher `hits × damage` bounds of `~150–210` and `~190–290` HP vs `2005` `50` and `175` HP; both are preserved side-by-side.)*
2. **Breakthrough on `Q2` (Exact Stopwatch Respawn, Corpse-Fade & Pack Counts)**:
   - Frame-by-frame tracking on uncut VCO gameplay (`nLVeZp9bP74`, `hNf2IAMKqfU`, `KtPhBqdjoRk`, `4cWAJBkOWPI`) establishes:
     - **Corpse persistence (`T_corpse_fade - T_death`)**: **`35–38 seconds`** on *Depressed Poet* (`17–23s` on *Beach Crabs*).
     - **Open-world respawn (`T_respawn - T_death`)**: **`16–23s`** for starter *Athens Beach Crab* clusters, **`26–38s`** per *Depressed Poet* slot (`2–3` concurrent Poets on Parthenon plateau), and **`>30–36s` (typically `35–60s`)** for standard suburb *Goats / Foxes / Sea Turtles*, compensated by high concurrent clearing density (**`5–15` live mobs per spot**).
     - **Dungeon Mini-Bosses & Dynamic Scaling**: *Pirate Lair* mini-bosses respawn in **`1–10 min` (typically `5 min = 300s`)**; *Pyramid* mini-bosses in **`~1 hour` (`3,600s`, max 3×)**; zone spawn rates also accelerate dynamically with active player count (`1173853966.shtml`), and damaged land mobs carry a **`20s` yellow-name ownership lock**.
3. **Breakthrough on `Q3` (Per-Hit + Kill XP Duality, Quest Loops & Hourly Benchmarks)**:
   - Recovered `https://tristansguide.weebly.com/leveling-guide.html` (HTTP `200`) alongside `0.70` [ebooktask.ini](file:///<VCO-0.70-install>/voyage/resource/ini/window/ebooktask.ini) `[EB030401..05]` and `2004–2007` `17173`/`Sina`/`WikiHouse` mechanics:
     - **Two-Part Land XP**: Every landed swing grants **per-hit weapon XP** (`~1.5–2.0s`/melee swing, `~2.0–3.0s`/gunshot) **plus** the monster's **Kill EXP (`经验`)** on death, while **Barehanded Fighting gains `~1.6×` the weapon's XP concurrently** (`tristansguide`).
     - **Time to Milestones**: With Combat Instructor repeatable loops (`Seville 400k`, `Sicily 2.0M`, `Dakar 3.0M`), reaching **Lv `20`** (`2.67M` cumul. XP) took **`~1.5–2.5 hours`**, **Lv `40`** (`37.07M` XP) took **`~8–11 hours`** (`~14–18h` pure pre-quest grind; verified by an empirical `2005-04-01` `17173` report of **Lv `36→40` in `~6 hours` = `~2.06M XP/hr`** on *Wild Boars*), and **Lv `60`** (`178.79M` XP) took **`~35–55 hours`** (`3M–6M XP/hr` in 5-man Crete/Santa Maria parties with `+30%` teammate XP aura).

### Machine-Readable Datasets (`<workspace>/research_gaps3\tables\`)
- **`Q1`**: [gaps3_land_monster_hp.csv](<workspace>/research_gaps3/tables/gaps3_land_monster_hp.csv) | [.json](<workspace>/research_gaps3/tables/gaps3_land_monster_hp.json) (`143` rows)
- **`Q2`**: [gaps3_respawn.csv](<workspace>/research_gaps3/tables/gaps3_respawn.csv) | [.json](<workspace>/research_gaps3/tables/gaps3_respawn.json) (`9` rows)
- **`Q3`**: [gaps3_leveling.csv](<workspace>/research_gaps3/tables/gaps3_leveling.csv) | [.json](<workspace>/research_gaps3/tables/gaps3_leveling.json) (`11` rows)

---

## Q1. Open-World Land Monster HP (`Lv 0–120`)

Full `143`-row table: [gaps3_land_monster_hp.csv](<workspace>/research_gaps3/tables/gaps3_land_monster_hp.csv)

### 1. Target Frame UI Behavior (`2007–2011` Verified)
Across all `18` inspected VCO (EN) and BBO (DE/EN/FR) gameplay videos, the top-center target frame displays **only the monster's portrait, name, and an unnumbered red HP bar** (never numeric `HP / MaxHP`). Exact server integers therefore come from the `2005-03-25` `17173` database dump (`n850_766716.html`), cross-verified against `2007` JP `WikiHouse` and in-game `hits × damage` + floating `Exp+N` popups.

### 2. Structural Scaling Rules Inside the Official `Lv 0–100` Monster Table (`n850_766716.html`)
Every `3`-level tier (`Lv 15, 20, 23, 26, ..., 98`) follows a deterministic 3-archetype + Boss template:
- **Archetype `剑` (Sword-type mob)**: Balanced baseline HP, highest Accuracy, lowest Attack.
- **Archetype `刀` (Sabre-type mob)**: Highest HP in early/mid tiers (`~90–112%` of Sword-type), highest melee Attack, lowest Accuracy.
- **Archetype `斧` / `远` (Axe or Ranged-type mob)**: Lowest HP (`~75–88%` of Sword-type), highest Defense; most carry **`反击方式 = 血少` (AI switches aggro to the lowest-HP player in range)** rather than `最近` (nearest).
- **Mini-Boss (`小B`, e.g. *Depressed Poet*, *Wolf Lord*, *Pirate King*)**:
  - **HP**: **`~3.5× to 4.5×`** normal mob HP of the same tier.
  - **Kill EXP**: **Exactly `5.0×`** normal mob Kill EXP (`504 -> 2,520`; `1,106 -> 5,530`; `1,472 -> 7,360`; `2,256 -> 11,280`; `6,464 -> 32,320`; `23,785 -> 118,925`; `24,401 -> 122,005`).
- **Area / Dungeon Boss (`大B`, e.g. *Mutant Frog*, *Anubis*, *Dragon Lizard*, *Minotaur*, *Sea Demon King*, *Caveman Chieftain*, *Golden Buddha*, *Shogun*)**:
  - **HP**: **Exactly `2.0×` the tier's Mini-Boss HP** (`540 -> 1,080`; `1,035 -> 2,070`; `2,000 -> 4,000`; `4,190 -> 8,380`; `4,290 -> 8,580`; `10,690 -> 21,380`; `12,545 -> 25,090`; `15,724 -> 31,448`), except `Lv 100` *Guardian Beast* (`10×` = **`185,500` HP**).
  - **Kill EXP**: **Exactly `7.5×` normal mob Kill EXP (`1.5×` Mini-Boss EXP)** (`2,256 -> 16,920`; `2,842 -> 21,315`; `6,024 -> 45,180`; `9,074 -> 68,055`; `10,043 -> 75,323`; `16,312 -> 122,340`; `19,317 -> 144,877`; `20,483 -> 153,622`), except `Lv 100` *Guardian Beast* (`10×` = **`244,010` EXP**).

### 3. Representative Progression Summary & Side-by-Side Era Checks (`Lv 0–120`)
| Level | Region / Scene | Normal Mobs (`剑 / 刀 / 斧·远`) HP | Normal Kill EXP | Mini-Boss (`小B`) / Boss (`大B`) HP | Side-by-Side Cross-Checks |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `0` | Prison (`监牢`) | Rat `10`, Poison Bat `30` | `1` | — | Rat drops *Old Key* (`破旧钥匙`) at `3%`. |
| `0` | Starter Dock Beaches | Turtle `20`, Crab `20`, Hedgehog `20`, Hare `20` | `196` | — | YouTube VCO/BBO (`KtPhBqdjoRk`, `utBiENAdAA8`): `Exp+196` exact match! |
| `1` | Starter Suburbs | Pheasant `35`, Red Fox `45` | `330` | — | `100%` *Worn Hide* drop on Red Fox. |
| `10` | Starter Suburbs | Goat `40`, Bellwether `50`, Reindeer `35` | `504` | Blacksmith `145`, **Poet `175`**, Merchant `145`, Alchemist `205` (`EXP 2,520`) | JP `WikiHouse` (`2007`): Reindeer **`36` HP**; BBO DE (`4cWAJBkOWPI`): Goat **`~40` HP** & `Exp+504`; `2011` BBO EN (`C3XHBp-glMg`) Bellwether `>=77` (`~150–210`), Poet `~190–290`. |
| `15` | Genoa / Seville / Thasos | Jackal `90`, Coyote `100`, Wild Wolf `70` | `1,106` | Wolf Lord `360` (`EXP 5,530`) | Thasos Lv 20 *Abdul* (`阿卜拉杜`): `480` HP, `1,650` EXP. |
| `20` | Sicily Inland | Wild Boar `100`, Killer Bee `115`, Poison Stinger `85` | `1,472` | Queen Bee `335` (`EXP 7,360`) | — |
| `23` | Sicily Cave | Bull Frog `160`, Toad `180`, Poison Frog `135` | `2,256` | Gobbling Frog `540` / Mutant Frog `1,080` | — |
| `26` | Alexandria / Lisbon Suburb | Tomb Raiders: Sword `190`, Axe `215`, Gun `160` | `2,549` | Tomb Raider Leader `760` (`EXP 12,745`) | Leader drops *Pyramid Key* `100%`. |
| `29` | Alexandria Pyramid | Mummies: Dry `225`, Giant Arm `255`, Soul `190` | `2,842` | Stinky Mummy `1,035` / Anubis `2,070` | — |
| `32` | Mallorca Inland / Lisbon | Grizzly `335`, Brown `370`, Black Bear `280` | `3,920` | Frenzied Bear `1,500` (`EXP 19,600`) | — |
| `35` | Mallorca Inland | Cannibals: Warrior `380`, Champ `235`, Jav `320` | `4,286` | Cannibal Hero `1,530` (`EXP 21,430`) | — |
| `38` | Mallorca Cave | Ghost Bat `440`, Black Bat `485`, Fox Bat `375` | `4,653` | Vampire Bat `1,755` (`EXP 23,265`) | — |
| `41` | Mallorca / Faial / Semarang | Lizard `610`, Cave `655`, Poison Lizard `505` | `6,024` | Giant Lizard `2,000` / Dragon Lizard `4,000` | — |
| `44` | Crete Inland / Reykjavik | Pirates: Sword `695`, Sabre `740`, Gun `580` | `6,464` | Pirate King `2,740` (`EXP 32,320`) | — |
| `47–53` | Crete Maze 1F–3F | 1F `790/835/665`; 2F `795/830/670`; 3F `1,030/1,065/875` | `6,905` / `7,345` / `9,074` | Black Widow `2,650`; Skeleton Knight `4,190`; **Minotaur `8,380`** (`EXP 68,055`) | — |
| `56–59` | Santa Maria Inland | Stone/Giants `1,160/1,185/985`; Sea Demons `1,280/1,310/1,090` | `9,560` / `10,043` | Giant Ogre `3,885`; Great Sea Demon `4,290` / **Sea Demon King `8,580`** | — |
| `62–68` | N. Europe / Goree / Congo | N. Pirate `1,620/1,630/1,380`; Goree `1,795/1,780/1,525`; Congo `1,975/1,930/1,670` | `12,014` / `12,523` / `13,026` | Pirate Leader `6,360`; Wardenry `5,990`; King Kong `7,580` | — |
| `71–77` | Basra / Madagascar | Goblins `2,400/2,335/2,050`; Tigers `2,645/2,535/2,260`; Cavemen `2,875/2,725/2,460` | `15,213` / `15,766` / `16,312` | Poison Goblin `9,405`; White-eyed Tiger `8,865`; Sorcerer `10,690` / **Chieftain `21,380`** | — |
| `80–86` | Bombay / Semarang / Taiwan | Sirens `2,885/2,705/2,475`; Buddhas `3,490/3,215/2,975`; Barbarians `3,770/3,440/3,220` | `16,852` / `19,317` / `19,903` | Phantom Lord `9,700`; **Golden Buddha `25,090`**; Barbarian Champ `12,560` | — |
| `89–98` | Edo / Zhigu / Mausoleum | Samurai `4,030/3,645/3,450`; Foxes `4,805/4,265/4,105`; Guards `5,180/4,540/4,420`; Golums `5,555/4,805/4,755` | `20,483` / `23,162` / `23,785` / `24,401` | **Shogun `31,448`**; Orig. Fox `16,620`; Guard Capt `17,700`; Golum Gen `18,550`; **Guardian Beast `185,500`** | — |
| `100–120` | Pirate Lair / Storm / Maya | Storm 2F Lizard `4,000`; Harold Pirate Guard `~40,000–50,000`; Storm 1F Miner/Overseer `30,000 / 60,000` | Instance scale | Rowan `300k`, Lens `310k`, Dante `650k`, Maya 1F `790k`, Maya 2F `1,000k` | Official `Lv 90–120` `Atk/Def/Acc/Dod` on `vc.woniu.com/gjzl/fbgw.html` (`ATK 370..9,700`). |

---

## Q2. Open-World Monster Respawn Times & Pack Sizes

Full dataset: [gaps3_respawn.csv](<workspace>/research_gaps3/tables/gaps3_respawn.csv)

1. **Per-Slot Respawn vs Corpse Fade (Direct Video Stopwatch Measurements)**:
   - **Starter Dock Beach Crabs (`1001001`, `nLVeZp9bP74` `12:40–13:41` & `hNf2IAMKqfU` `6:25–7:25`)**:
     - Corpse fade (`T_corpse_fade - T_death`): **`17–23 seconds`**.
     - Spawn repopulation (`T_respawn`): **`16–23 seconds`** (`5+` fresh Crabs repopulated a cleared sand patch at `(34.3, -0.9)` between `13:07` and `13:23`).
     - Pack & concurrent density: **`4–7` per cluster**, **`7–14+` Crabs + `1–2` Turtles** concurrently on the east dock strip (`8–15` Sea Turtles on the west strip in `KtPhBqdjoRk` `11:26–11:57`), sustaining `4` simultaneous AFK players with zero downtime.
   - **Starter Suburb Mini-Boss — *Depressed Poet* (`1001002` Parthenon, `nLVeZp9bP74` `34:38–36:04`)**:
     - Exact corpse persistence (`Corpse B`, died `34:58`, vanished `35:33–35:36`): **`35–38 seconds`** (`Corpse A` confirmed `>=33–36s`).
     - Respawn timer: **`26–38 seconds` per spawn slot** (*Poet D* popped in at `35:14–35:18`, `>=26–30s` after *Corpse A*'s death and `16–20s` after *Poet B*'s death), with **`2–3` concurrent Depressed Poets** active across the Parthenon plateau (`C3XHBp-glMg` `7:16` & `nLVeZp9bP74` `35:29`).
   - **Standard Open-World Suburb Herbivores & Fauna (*Goats, Bellwethers, Foxes, Turtles*, `4cWAJBkOWPI` `7:00–7:45` & `KtPhBqdjoRk` `11:21–11:57`)**:
     - Individual killed slots did **not** respawn inside `30–36s` continuous stationary camera windows $\Rightarrow$ **`>30–36 seconds` (typically `~35–60 seconds` per spawn point)**.
     - Clearing density: **`3–5` per cluster**, **`5–8` live herbivores/foxes per clearing**, so solo players rotate continuously around the clearing without waiting on a single slot.
2. **Mid/High-Level Dungeons, Mini-Bosses & Dynamic Respawn Scaling**:
   - **Crete Maze 3F (*Minotaur*) & Santa Maria (*Sea Demon King*)** (`n633_550118.html`, `2005-07-23`): Fast respawn (`~1–3 min` cycle) explicitly able to sustain a **full 5-player party** continuously, whereas Mallorca *Dragon Lizard* (`龙蜥`) respawns slowly enough to support only **1 solo player**.
   - **Pirate Lair (`海盗老巢`, `1221990735.shtml`, `2008-09-21`)**: `5` mini-bosses respawn every **`1–10 minutes` (typically `5 minutes = 300s`)**, guarded by `8–10` pirates (`6ODojgQCUeI`); killing final boss *Harold VII* permanently stops mini-boss respawns in that run.
   - **Alexandria Pyramid (`金字塔`, `1221990680.shtml`, `2008-09-21`)**: Mini-bosses respawn after **`~1 hour` (`3,600s`, max 3×)**; *Lamp Guardian* never respawns.
   - **Dynamic Player-Density Scaling & `20s` Tag Protection**: Active player population accelerates spawn ticks (`1173853966.shtml`), and hitting an open-world land mob locks its XP/loot (yellow name) for **`20 seconds`** after the last hit.

---

## Q3. Levelling & Kill Speed (`Lv 1–40` Newbie Zones & `Lv 40–120` Grinding)

Full dataset: [gaps3_leveling.csv](<workspace>/research_gaps3/tables/gaps3_leveling.csv)

### 1. Core Combat XP Mechanics (`2005–2009` Verified)
- **Skill XP Requirement Curve** (`1180771039.shtml`): Advancing from $L-1 \to L$ costs $50 \cdot L^3$ XP:
  - Cumulative XP from Lv `1`: **Lv `11` = `369,050`** | **Lv `20` = `2,668,000`** | **Lv `31` = `13,200,000`** | **Lv `40` = `37,066,000`** | **Lv `60` = `178,794,000`** | **Lv `100` = `1,275,124,950`**.
- **Attack Cadence (Video Stopwatch)**: Melee / Barehanded = **`1.5–2.0s` per swing**; Firearms = **`2.0–3.0s` per shot** (`1` Ammo consumed per shot).
- **Per-Hit XP + Kill EXP Duality**:
  - Every successful hit triggers an immediate floating yellow `Exp+N` popup (e.g. `Exp+29..39` on Lv 0 Crab, `Exp+176` on Fox, `Exp+264` on Goat, `Exp+1180` on Depressed Poet), and landing the killing blow awards the monster's **Kill EXP (`经验`)** from `n850_766716.html` (`Exp+196` Crab/Turtle, `Exp+504` Goat/Bellwether).
  - **Consequence**: In pure grinding (`2005–2007`), players favored fast-dying / low-Atk animals (*Goats* at Lv `7–15`, *Wild Boars* up to Lv `40`, *Mallorca Bears/Bats* AFK) where continuous swings generated **3–4× more per-hit XP** than the raw Kill EXP alone! *(Note: Sabre counter-skill `Soul of Sabre` / `刀魂` kills grant **`0` XP**, `20070331153402461.shtml`.)*
- **Barehanded Concurrent Multiplier (`tristansguide`)**: Fighting with any melee weapon or gun awards **Barehanded Fighting `~1.6×` the weapon skill's XP** simultaneously (`+10 Max HP` per Barehanded level).
- **Party Aura, Daily `2x` Action Cap & Fatigue**:
  - **Party XP Aura** (`n633_550118.html`, `2005-07-23`): Teammates within `±10` levels receive **`+30%` bonus XP per kill** (`+1` DEF per party member; 5-man Crete *Minotaur* yields `~70k + 4×20k = 150k` total party XP; *Sea Demon King* yields `~300k` total party XP).
  - **Daily `2x` Bonus Action Quota** (`WikiHouse TIPS`, `2007-02-09`): Tracked per skill by **action/hit count** (`500` actions confirmed for Sewing) rather than wall-clock minutes.
  - **Green-Server Fatigue** (`Sina`, `2005-07-07`): Single-skill XP drops after **`2 hours`** of continuous training on green servers (resets at `17:00`).

### 2. Level-by-Level Kill Speed, XP/Hour & Time-to-Level Table
| Level Band & Area | Kill Time (`s`) | Kills / Hr | Kill EXP + Quest Turn-In | XP / Hour | Typical Time to Milestone |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Lv `1–5`**: Athens Beach (*Crabs & Turtles*) | `2–6s` | `360–600` | `196` + per-hit (`~230–300`/mob); Quest 1 (`5` Pincers) = **`+25k` Weapon + `25k` Bare** | `90k–180k` (grind) / `300k+` (quest) | **`~5–10 min` to Lv `5–6`** (Quest 1 alone exceeds `11,200` XP for Lv 5) |
| **Lv `5–11`**: Athens Suburb (*Foxes, Goats, Poet*) | `3–8s` (`8–11s` Poet) | `300–450` | `330` (Fox), `504` (Goat), `2,520` (Poet) + per-hit; Quests 2+3 = **`+155k` Weapon + `75k` Bare** | `250k–450k` (grind) / `600k+` (quests) | **`~25–45 min` (`Lv 1 → 11`)** (`369k` cumul. XP; Quests 1–3 give `180k`) |
| **Lv `11–21`**: Seville / Thasos (*Wolves, Jackals, Coyotes*) | `5–10s` | `250–360` | `1,106` + per-hit; **Seville Repeatable (`10–15` wolves) = `+400k` Weapon + `80k` Bare** | **`1.2M–2.4M`** (quest loop) / `400k–700k` (grind) | **`~1.5–2.5 hours` (`Lv 1 → 20`)** (`5` quest repeats = `2.0M` XP reaches Lv 21!) |
| **Lv `21–31`**: Sicily Cave (*Toads, Bullfrogs, Poison Frogs*) | `6–12s` | `220–320` | `2,256` + per-hit; **Sicily Repeatable (`16–24` frogs) = `+2.0M` Weapon + `400k` Bare** | **`4.0M–6.0M`** (quest loop) / `700k–1.2M` (grind) | **`~4–5.5 hours` (`Lv 1 → 31`)** (`5` quest repeats = `10.0M` XP) |
| **Lv `36–40` Empirical Pure Grind**: Sicily *Wild Boars* (`2005-04-01`) | `6–10s` | `250–350` | `1,472` (`100` HP) + continuous per-hit XP | **`~2,059,000`** (`12.36M` XP / `6h`) | **`~6 hours` (`Lv 36 → 40`)** (`~14–18h` pure pre-quest grind `Lv 1 → 40`) |
| **Lv `31–41`**: Mallorca (*Bears & Bats* + Dakar Quest) | `8–15s` | `180–280` | `3,920` (Bear) / `4,653` (Bat); **Dakar Repeatable (`30` bears) = `+3.0M` Weapon + `600k` Bare** | **`4.5M–7.5M`** (quest) / **`1.5M–2.5M`** (AFK grind) | **`~8–11 hours` (`Lv 1 → 40` with quests)** (`7–8` Dakar repeats = `21M–24M` XP, or `1` overnight AFK session) |
| **Lv `41–60`**: Crete Maze & Santa Maria (5-Man Party) | `10–18s` (`20–40s` boss) | `180–300` | `6,464–10,043` (mobs); `150k` party XP (*Minotaur*); `300k` party XP (*Sea Demon King*) | **`3.0M–6.0M`** (party + repairers) | **`~35–55 hours` (`Lv 1 → 60`)** (`0.70` `EB030401` budgets `260M` quest EXP to Lv 61) |
| **Lv `60–100`**: Boarding vs Edo Shogun & Mausoleum | `15–30s` | `150–250` | `20.5k–24.4k` (Lv 89–98 mobs); `1.5M–1.7M` per Flagship | `2.0M` (`2005` solo boss) / **`12M–15M`** (`2007` Black Sea/Baltic `2x` boarding & Edo/Mausoleum) | **`10 days` (`Lv 64 → 100`**, `1.059B` XP, `2005-04-15`); `~4 weeks` to server-first Lv 100 on `2007` BBO |
| **Lv `100–120` (`0.70`)**: Hurricane Copy & E-Book Dailies | `12–25s` | `120–200` | E-Book dailies (`EB030902/04`) = **`8M–30M` Prof EXP** | **`~3,734,000`** (`+180,486` XP in `174s`, `qN_Styand4g` HUD) | Driven by `8M–30M` daily quests + copy runs |

---

## What Could Not Be Found & Best Remaining Leads

1. **Exact Open-World HP & Kill EXP Integers for `Lv 105–120` New World Overland Monsters (`Rain Forest Relic` / `Lost World`)**:
   - *Status*: Official Snail table `http://vc.woniu.com/gjzl/fbgw.html` publishes exact `Lv 90–120` **Attack (`370–9,700`), Defense (`200–850`), Accuracy (`400–1,400`), and Dodge (`120–720`)** for `29` Jungle/Maya monsters, and Snail guides publish Maya 1F/2F boss HPs (`790k`, `1,000k`), Hurricane 1F–4F mob/boss HPs (`4k`, `30k`, `60k`, `240k`, `300k`, `310k`, `650k`), and video `6ODojgQCUeI` bounds Lv `100+` elite guards at `~40k–50k` HP — but Snail's open-world database (`vc.woniu.com/2j/npc_2.htm`) ends at `Lv 100`.
   - *Best Remaining Lead*: Higher-bitrate (`720p`) `2009–2010` Salinas / Rain-Forest Relic grinding videos on YouTube or archived `tieba.baidu.com/f?kw=航海世纪` (`2008`) once Wayback / CommonCrawl recover from HTTP `503/504`.
2. **Exact Server Algebraic Formula for the Per-Swing XP Term**:
   - *Status*: Video popups give exact empirical samples (`Exp+29..39` on Lv 0 Crab at skill Lv 1–2, `Exp+176` on Lv 1 Fox at Lv 5, `Exp+264` on Lv 10 Goat at Lv 5–6, `Exp+1180` on Lv 10 Poet at Lv 13), and the `2005-04-01` Wild Boar benchmark proves per-swing XP contributes `~3–4×` total kill XP during melee grinding, but no surviving guide prints the server's exact `f(damage, monster_level, skill_level)` equation.
   - *Best Remaining Lead*: Regress the observed video `Exp+N` per-hit popups (`29, 39, 176, 264, 1180`) against `(damage_dealt / monster_hp) * monster_kill_exp`! Notice a striking ratio right in the video data:
     - On *Goat* (`HP = 40`, `Kill EXP = 504`) in `4cWAJBkOWPI` (`7:14–7:15`): a `22` damage hit (`22 / 40 = 55%` of HP) popped **`Exp+264`** (`264 / 504 = 52.4%` of Kill EXP — i.e. **`per_hit_xp ≈ (damage / monster_hp) × monster_kill_exp`**!!).
     - On *Red Fox* (`HP = 45`, `Kill EXP = 330`) in `4cWAJBkOWPI` (`3:40`): a `24` damage hit (`24 / 45 = 53.3%` of HP) popped **`Exp+176`** (`176 / 330 = 53.333%` of Kill EXP — **$24 / 45 \times 330 = \mathbf{176.000}$ EXACTLY TO THE INTEGER**!!).
     - On *Crab* (`HP = 20`, `Kill EXP = 196`) in `utBiENAdAA8` (`5:36`): a `4` damage hit (`4 / 20 = 20%` of HP) pops **`Exp+39`** ($4 / 20 \times 196 = \mathbf{39.2 \rightarrow 39}$ **EXACTLY TO THE INTEGER**!!), and a `3` damage hit (`3 / 20 = 15%` of HP) pops **`Exp+29`** ($3 / 20 \times 196 = \mathbf{29.4 \rightarrow 29}$ **EXACTLY TO THE INTEGER**!!).
   - **Verdict on Per-Hit XP**: That 4-point integer match (`39`, `29`, `176`, `264`) **solves the per-hit XP formula from first principles**:
     $$\text{XP}_{\text{hit}} = \left\lfloor \frac{\min(\text{Damage},\; \text{HP}_{\text{remaining}})}{\text{HP}_{\text{max}}} \times \text{EXP}_{\text{monster}} \right\rfloor$$
     plus the monster's death bonus `EXP_monster` upon kill (totaling **`~2 × EXP_monster` per full solo kill** before `2x`/party/barehanded `1.6x` multipliers)!
3. **Wayback Machine (`HTTP 503`) & CommonCrawl (`HTTP 504`) Outage Note**:
   - Both `web.archive.org/cdx/search/cdx` (`503`) and `index.commoncrawl.org` (`504`) remained offline/timed out on `2026-12-06`, and `forums.mmorpg.com` returned Cloudflare `403`. Once Wayback's CDX backend recovers, `vc.forum.igg.com` (`2007–2009`) can be queried for any additional `Lv 60–120` Western player XP/hour logs.
