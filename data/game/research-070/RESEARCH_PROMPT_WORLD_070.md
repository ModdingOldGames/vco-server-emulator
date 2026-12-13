# Research prompt: missing world content and rules data for Voyage Century Online 0.70

## Copy everything below this line into the research agent. Attach the CSV files listed under "Attached files" (same folder).

---

**Scope:** another research agent is already covering items and equipment: item stats, icons and contents; weapons, armour, jewellery, tools and ship equipment; the damage formula, gun range, durability and equip rules. **Skip all of that.** Mention an item only when it is a quest reward, a monster drop, a recipe ingredient or a gathering yield, and then only by name or key.

You are researching the MMORPG **Voyage Century Online** (IGG, English release, client **0.70, September 2009**).
Its Chinese original is 航海世纪 (Snail Games / 蜗牛). We are rebuilding a faithful server.
The client ships names, models and map layouts. Numbers that lived on the original server (rewards, drops, XP, stats, rates, positions) were partly reconstructed with formulas and guesses.
Your job is to find the **real** values from period sources. Each attached CSV lists the records whose values are guessed; `guessed_fields` says which values are guessed. The other columns hold our current values, so you can see what to confirm or replace.

### Priorities (work top-down; partial coverage of a higher priority beats complete coverage of a lower one)
1. **Quest rewards** (`missing_quests_070.csv`, 932 quests): silver, experience and its skill, reputation, items (and whether you choose one), plus kill/collect counts where marked. This includes the merchant trade tasks, the daily and instance quests, and the novice chain.
2. **Monster drops and stats** (`missing_monsters_070.csv` with `current_loot_tables_070.csv`, 1241 spawns, 172 loot tables):
   - drop lists with chances
   - silver dropped (min-max)
   - kill experience
   - HP, attack, defence, hit and dodge where marked
   - spawn count per area and respawn time
   - Hurricane and Mayan instance monsters and bosses
3. **Crafting** (`missing_recipes_070.csv`, 415 recipes): success rate per skill level, ingredient lists and amounts, crafting time, and how the success rate changed with skill level.
4. **Gathering** (`missing_gathering_070.csv`, 63 nodes):
   - what each mining, lumber, planting and fishing spot yields, per resource level and skill level
   - yield amounts and chances, and the work experience gained
   - where the fishing grounds are (whole scene or spots)
   - which tool tier each level needs
5. **NPCs** (`missing_npcs_070.csv`, 280 NPCs): where the NPC stands (port / district / landmark), what it looks like, and what its shop sells. Blacksmith, tailor and shipwright stock per port and the ram and hook dealers matter most.
6. **Discoveries** (`missing_discoveries_070.csv`, 1395 discoveries): where each relic, animal, plant, treasure or scenic spot was found (sea area, port, coordinates or landmark), its grade, and what discovering it gave.
7. **Ships** (`missing_ships_070.csv`, 23 hulls): which shipyard sells which hull, at what price, with which mast layout and hull model; also the rebuild and upgrade costs.
8. **Game rules** (no CSV, write `rules_found.csv`):
   - **Monsters:** respawn times by level band, and the respawn shortening when many players hunt.
   - **Death penalties** on land and at sea (XP, silver, items, ship damage).
   - **Skills:** experience curves per skill (XP needed per level), lesson prices per skill and level, profession promotion requirements.
   - **Bags:** sizes, warehouse sizes and prices.
   - **Taxes and fees:** auction fees, stall fees, mail postage, port taxes.
   - **Trade goods:** price swings and how fast prices recover.

### Rules
- Prefer sources dated **2008-2009** and the English IGG release. Label every fact with the version or date of its source. Mark later-version (post-2010, Chinese rebalanced) numbers as such; include them when nothing older exists.
- Never invent numbers. A range, a single observed value ("I got 3 hides from 10 kills") or a related fact is useful: give it and say what it is in `notes`.
- Give exact URLs, preferring Wayback snapshot URLs for dead sites. Good starting points:
  - Wayback copies of vc.igg.com (guides, quest guide, FAQ, forum)
  - vc.woniu.com (official Chinese data pages)
  - 52pk.com, 17173.com and duowan.com VC pages (Chinese guides with tables)
  - the Fandom wiki through its api.php
  - GameFAQs guides
  - YouTube video descriptions and comments
  - RageZone emulator threads
- Match records by the key or id in our CSVs when you can. Otherwise match by English name plus place, and give the Chinese name when you know it.

### Output format
CSV files (UTF-8, header row). Every row ends with the columns `source_url,source_date_or_version,confidence(high|medium|low),notes`.
- `quests_found.csv`: `quest_id,quest_name,giver,silver,experience,experience_skill,reputation,items(key or name x amount; mark choose-one),kill_or_collect_target,count,…`
- `monsters_found.csv`: `monster_id,monster_name,area,level,hp,attack,defence,hit,dodge,kill_exp,silver_min,silver_max,respawn_seconds,spawn_count,aggressive,…`
- `drops_found.csv`: `monster_name,item_key_or_name,amount,chance_percent,…`
- `recipes_found.csv`: `product_key_or_name,skill,skill_level,ingredients(name x amount; …),success_percent_at_level,craft_seconds,…`
- `gathering_found.csv`: `place,skill,resource_level,tool,yields(name x amount @chance),work_exp,…`
- `npcs_found.csv`: `npc_id,npc_name,port,location_description,role,shop_items,…`
- `discoveries_found.csv`: `discovery_id,name,category,grade,location_description,coordinates,reward,…`
- `ships_found.csv`: `hull_name,tier,shipyards,price,masts,rebuild_cost,…`
- `rules_found.csv`: `topic,rule,value,…`
- A short `REPORT.md` with coverage counts per file, the sources used, and what could not be found.

### Attached files
- missing_quests_070.csv
- missing_monsters_070.csv
- current_loot_tables_070.csv
- missing_recipes_070.csv
- missing_gathering_070.csv
- missing_npcs_070.csv
- missing_discoveries_070.csv
- missing_ships_070.csv

(Items, equipment, jewellery, ship equipment and tools are covered by the separate prompt RESEARCH_PROMPT_ITEMS_070.md; don't duplicate that work.)
