# Research prompt: VCO 0.70 items, part 2 (finish the job)

Copy everything below this line to the research agent.

---

You are continuing an interrupted research job on **Voyage Century Online (VCO), English client 0.70 (IGG, 2008-2009)**. A first run (stopped by quota) already collected what is in the attached files; do NOT redo it. Your job is to fill the remaining gaps.

## Scope
Items and equipment ONLY: item stats, icons, prices, durability, box contents, equip/durability/repair/combat rules that concern equipment. Do not research quests, monsters, NPCs, recipes, gathering, discoveries or ships hulls (another agent did that).

## Attached
- REPORT_ITEMS.md: what was found, sources used, and the GAP LIST (section "GAP LIST"). Work through that list.
- missing_items_070_part2.csv: every item key whose server values are still an [estimate] or missing after the server applied part 1 (1,548 rows). Columns: key, family, name, missing_fields (e.g. "icon; price; stats; durability"), current_values (what the server uses now: GoodsType, Level, AddAT/AddDF/..., NeedSkill/NeedSkillLevel, DFGMax, Photo = client icon id, Price) and current_source (how each value was obtained). Most stats there are derived, not researched: quest gear uses the 2012 Chinese numbers only as ratios on the 2007 IGG ladders, other gear uses tier siblings. Any period source for a listed field beats the current value.
- item_catalog_070.csv: our per-key type/icon table (icon ids of the 0.70 client; photo_confidence says which ones are guesses). Icons: tell us the item's real icon only if a source shows it (screenshot, item database id).
- items_found.csv, equipment_rules.csv, ship_equipment_tables.csv, jewellery_tables.csv: part 1 output; same columns are required for your output.
- choice_reward_quests_070_client.csv: client-side quest reward facts (already authoritative; use for cross-checks only).

## Priority
1. Quest weapons and quest armour/hats (players see these first): real 0.70 stats (attack/defence, HP, required skill/level, durability, price, sex) for every key, especially the 27 Ordinary-grade weapons. Prefer IGG English 2008-2009 values over the Chinese 2012 numbers part 1 had to use.
2. Named weapons: the 14 Treasure and 15 Refined weapons (stats, special skills, prices, icons).
3. Jewellery: metal/gem ladders, the 8 named sets, Purified relics, Exploring Finger Ring, Far-watching Necklace, Pure Gold Mask.
4. Armour/hats: Refined Knight, Knight Templar, Ares helmets; the 14 suits.
5. Ship equipment: IDName00004301 "Armour", cannon prices/durability, ram prices, battle kits, figurehead upgrade costs above Sea Horse, what masts/helms (rudders) are used for.
6. Tokens/boxes: contents of each box/sack, what right-click does.
7. Materials (110 keys): what each is, where it comes from, price, icon.
8. Rules: 0.70 land damage, hit/dodge/crit formulas, gun range (metres) and hit rate; durability loss per hit/gather/death, repair prices and max-durability loss per repair, behaviour at 0; stack sizes, full-bag behaviour, whether right-clicking gear in the bag equips it.
9. Discovery logbooks (1,084 keys): only if time remains; one row per logbook type pattern is enough (icon, price, how used).

## Sources to try first (part 1 could not reach them)
- Wayback Machine snapshots of vc.igg.com 2008-2009 (Equipment.php, item database, patch notes). Retry if it returns 503.
- forum.vc.igg.com, thread t=14898 (figurehead list) and the item/equipment subforums.
- RageZone VCO v0.5/0.70 threads (Cloudflare: skip if blocked and say so).
- hhsj.17173.com item pages (equipment pages 03-08), hhsj.52pk.com 111292-series pages.
- voyagecentury.fandom.com (label as later version), StrategyWiki revisions from 2008-2009.

## Rules
- Never invent numbers. Every value needs a source URL and the date/version of the page. If a value comes from a later version or the Chinese server, say so in the confidence column (high = 0.70 English period source; medium = other period source or Chinese 2008-2009; low = later version).
- Keep the item key from the attached CSV on every row.
- If two sources disagree, give both rows.
- Output CSVs UTF-8 with the same columns as part 1: items_found_part2.csv, equipment_rules_part2.csv, ship_equipment_tables_part2.csv, jewellery_tables_part2.csv, plus REPORT_ITEMS_PART2.md (coverage per family, sources, remaining gaps).
