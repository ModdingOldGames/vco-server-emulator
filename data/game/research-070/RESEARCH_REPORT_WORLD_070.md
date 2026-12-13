# Voyage Century Online 0.70 — World Content & Rules Research Report

## Coverage Summary

| Output File | Rows Collected | Target Scope | Primary Period Sources |
|---|---:|---|---|
| `quests_found.csv` | 881 | 932 quests (`missing_quests_070.csv`) | StrategyWiki (2009–2011), 17173 CN Quest DB (2005–2008), Fandom Instance pages |
| `monsters_found.csv` | 179 | 1,241 spawns / 240 unique names | StrategyWiki Monsters (2009 base), 17173 CN Monster DB, 17173 Hurricane Guide (2009-12-23), Fandom, vc.woniu.com |
| `drops_found.csv` | 151 | 172 loot tables (`current_loot_tables_070.csv`) | StrategyWiki Monsters, 17173 Hurricane Guide (2009-12-23), Fandom Instance pages |
| `recipes_found.csv` | 471 | 415 recipes (`missing_recipes_070.csv`) | StrategyWiki Sewing (2009-02-27), 17173 CN Crafting DB (`hechen/*.htm`, 7 tables) |
| `gathering_found.csv` | 158 | 63 nodes (`missing_gathering_070.csv`) | StrategyWiki Fishing (2009-11-07), Materials, Plants (2009-11-28), 17173 FAQ |
| `npcs_found.csv` | 104 | 280 NPCs (`missing_npcs_070.csv`) | StrategyWiki Authenticators, 17173 Authenticator Locations (2009-12-23), 17173 City Bourse DB, Fandom, Sir Tristan's Guide |
| `discoveries_found.csv` | 639 | 1,395 discoveries (`missing_discoveries_070.csv`) | 17173 CN Discovery DB (`faxian/faxian.htm` & `02.htm`–`08.htm`, Grades 1–9 with exact coordinates) |
| `ships_found.csv` | 66 | 23 hulls (`missing_ships_070.csv`) | 17173 CN Ship DB (`ship/ship.htm`, 31 hulls), Fandom Ship pages (Level 1–10+ stats & rebuild requirements) |
| `rules_found.csv` | 23 | 6 game-rule topics | 17173 CN Official Guides & FAQ (`guide/07,11,12,14.htm`), StrategyWiki Skills & Noble Titles, Fandom, vc.woniu.com |

**Total sourced records written:** **2,672** across 9 UTF-8 CSV files.

## Sources Used
1. **17173 Voyage Century Database (`http://hhsj.17173.com/`)** — Live period Chinese database (2005–2009):
   - Quest tables: `mission/juqing_1.htm` (Story), `shanghui_1.htm` (Merchant), `tanmeng_1.htm` (Adventurer), `gonghui_1.htm` (Labour), `zhanmeng_1.htm` (Ares).
   - Monster & Instance data: `npc/npc.htm`, `content/2009-12-23/20091223160119374.shtml` (Hurricane Island 1F–4F boss HP, adds, skills, drops).
   - Crafting tables: `hechen/hechen.htm`, `02.htm`–`07.htm` (Raw materials, Weapons, Clothes, Hats, Cannons, Figureheads, Alchemy).
   - Discoveries: `faxian/faxian.htm`, `02.htm`–`08.htm` (Grades 1–9 with coordinates).
   - Ships & Cities & NPCs: `ship/ship.htm`, `city/city.htm`, `content/2009-12-23/20091223162006497.shtml` (23 Authenticator NPC coordinates/landmarks).
   - Game rules: `guide/07.htm` (Skills), `11.htm` (Combat), `12.htm` (Trade), `14.htm` (FAQ).
2. **StrategyWiki (`https://strategywiki.org/wiki/Voyage_Century`)** — English 2007–2011 revisions:
   - `Level 1`–`Level 10 Merchant Quests`, `Level 1 Warrior Quests`, `Dagama's Wish`, `Monsters`, `Sewing`, `Fishing`, `Materials`, `Materials (Africa and Asia)`, `Plants`, `Authenticators`, `Skills`, `Noble Titles`.
3. **Voyage Century Fandom Wiki (`https://voyagecentury.fandom.com/`)** — English 0.70+ era:
   - `Hurricane Island Instance`, `Mayan Instance`, `Crete Maze Instance`, `Mallorca Instance`, `Skills`, `Ship` & Level 1–10+ ship pages.
4. **Snail Games Official CN Portal (`http://vc.woniu.com/`)** & **Sir Tristan's VCO Guide (`https://sirtristan.weebly.com/`)** — Mining/smelting/Mayan rules and Storyline walkthrough verification.

## What Could Not Be Found (Server-Side / Undocumented in Public Period Sources)
1. **Exact percentage drop chances (`drops_found.csv`)**: Period wikis and 17173/52pk guides document *which* items drop from each monster/boss, but exact server-side drop percentages were never published publicly (except guaranteed quest drops like Cliff Valley Guardian's Heart = 100%).
2. **Exact monster silver min–max ranges, kill EXP per mob, and regular mob respawn timers / density-based respawn shortening**: Public guides rarely recorded exact silver min–max or kill EXP per mob (only rare field boss 8-hour respawn and Hurricane Island boss HP: Rowan 300k, Lens 310k, Dante skeleton 650k, Supervisors 60k, Mineworkers 30k, Stormy Lizards 4k, Barbarian Champions 240k).
3. **Exact crafting success-rate table per skill level & crafting duration in seconds**: Smelting raw ore is confirmed 100% (3 ore -> 1 metal, 5 SP), and post-2010 player guides report ~60% base at recipe level scaling ~+10%/level up to a 95% cap, but no 2008–2009 official formula or per-recipe craft timer table was found.
4. **Exact gathering work EXP per tick & yield % chances**: Yield lists per city/level are well documented (StrategyWiki Fishing, Materials, Plants), and planting grow time (20 min) & non-repairable tool rules are confirmed, but per-tick work EXP and drop % per resource node were server-side.
5. **Exact port Blacksmith / Tailor / Ram / Hook shop inventories, bag/warehouse slot prices, auction/stall/mail fees, and exact trade-good price swing % / recovery timers**: General mechanics are documented in `rules_found.csv` (Amity lowers port tax; Eloquence caps stall buy level; Popular periods override supply/demand), while exact server constants were not published in period web sources.
6. **Event/seasonal & Tortue City Trade Voucher quests (`missing_quests_070.csv`)**: 1.14/1.15 Activities, Valentine/Christmas/May 1st/Mid-Autumn/Fishing Day events, and Tortue City Trade Voucher exchanges were largely absent from 17173's core alliance/story tables and StrategyWiki.
