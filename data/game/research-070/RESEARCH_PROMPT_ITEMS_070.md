# Research prompt: missing item and equipment data for Voyage Century Online 0.70

## Copy everything below this line into the research agent. Attach `missing_items_070.csv` (same folder).

---

You are researching the MMORPG **Voyage Century Online** (IGG, English release, client **0.70, September 2009**).
Its Chinese original is 航海世纪 (Snail Games / 蜗牛). We are rebuilding a faithful server.
The game client ships item names and some tooltips. Item stats, icons for quest-only items and many rules lived only on the original server, so they must come from period sources.

### What is already known (do not re-research; confirm only if you find a contradiction)
- **Weapons:** four types: sword, falchion (= "coutel"/"cutely"), axe and gun ("spear" and "rifle" in quest names are guns: 枪).
- **Shop weapon tiers:** 10 tiers needing skill level 1, 11, …, 91, e.g. Cutlass Atk 4 … Paladin Sword 175; Short Gun 7 … Detonator Gun 243.
- **Quality grades:** Old 破旧 < Ordinary 普通 < Superior 优良.
- **Quest-weapon material ladder:** Novice 1, Pig Iron 11, Bronze 21, Silver 31, Tungsten Steel 41, Gold 51, Purple (Gold) 61, Black Gold 71, Glazed 81, Crystal 91, then Sea-Soul and Dark Gold (100/108). It is unresolved whether "Dark" means Black Gold 71 or Dark Gold 100+.
- **"The Birth of New Hero"** (50 EXP, 8000 silver) offers a CHOICE of Newbie Cutlass / Newbie Coutel / Newbie Gun from the NPC Langer. "Collect Production Tools" offers Pig Iron Cutlass / Pig Iron Coutel / Model Gun (Ordinary).
- **Pirate captain uniform/hat line levels:** Peg Leg 5, Iron Hand 15, Steel Tooth 25, Golden Eye 35, Jackal 45, Falcon 55, Flying Tiger 65, Skeleton 75, Devil 85, Hades 95, up to 120. Plate, hide and gown lines exist for other professions. Male and female versions have equal stats.
- **Jewellery existed:** 1 necklace slot, 2 "assistance" slots (badge, amulet, signet) and 2 ring slots. The item's "Gear position" decides the slot.
- **Ships** have no mast, helm or sail equipment; masts and helms are shipbuilding components. Ship equipment slots are armour, left and right cannon, 3 assistant slots (grapple, mine, kit), figurehead and ram.
- **Gathering tools:** Inferior / normal / High-level (600 / 17000 / 70000 silver; resource levels 1-3 / 4-7 / 8-10). A tool must be equipped to gather, cannot be repaired, and can be used as a weapon (trains Axe).
- **Good starting sources:**
  - Wayback copies of vc.igg.com: Quests Guide, equipment tables, Newbie FAQ, ship and battle pages.
  - vc.woniu.com/jjzl/zbdj*.html (Snail's official equipment tables, ~2013, rebalanced).
  - 52pk.com (international-version data).
  - Fandom wiki through its api.php (later versions).
  - A RageZone thread about a v0.5 emulator.

### What we need (for every item in the attached CSV; ~1550 rows)
For each **item_key** (the 0.70 client's internal key, e.g. `ZZB005085`, `EspRes001001`, `DJ007033`, `IDName00001046`) find as much of the following as exists:

1. **Equipment** (families quest_weapon, quest_armour_hat, named_weapon, armour_hat, jewellery_or_relic, ship_equipment):
   - type and slot
   - required skill and level (or profession level)
   - sex
   - attack / defence / hit / dodge / HP / SP / load and other bonuses
   - durability, and whether it can be repaired
   - special skill or effect, especially for Superior and named weapons
   - price or sell value
   - appearance: which shop item it looks like
   - where it came from (quest name, monster drop, shop, craft)
2. **Quest tokens, boxes, keys, maps and manuals** (family quest_token_box_or_key):
   - what it is used for
   - whether right-click opens or uses it, and the contents of boxes, sacks and gift packs
   - which quest or event gives and takes it
3. **Materials and misc** (family material_or_misc): what they are (ore, cloth, leather, fish, herb, gem, mould, ship part…), their level, which recipes use them, where they drop or are gathered, and price.
4. **Discovery logbooks** (family discovery_logbook): confirm that each logbook's icon is the discovery's own picture; no stats needed. Lowest priority.
5. **Icons:** any screenshot, item-database page or wiki infobox that shows an item's inventory icon. Describe the icon or give the image URL so we can match it to the client's icon files.

### Also needed: equipment system rules
- **Combat:** how attack and defence bonuses enter the damage formula. Gun range in metres or units, gun hit rate versus melee, and whether bullets or ammunition were items.
- **Durability:** loss per hit dealt or taken, per gather, and on death; repair prices; whether worn-out gear stops working.
- **Inventory:** does right-clicking gear in the bag equip it? Can equipment stack? What happens with no free slot?
- **Quest rewards:** confirm the full list of "choose one of the following" reward quests and their options.
- **Ships:**
  - full level 1-10 tables for rams, grapples, ship armour, cannons, mines, kits and figureheads (stats, required sea-battle stunt, durability)
  - how masts and helms are used in shipbuilding: which hulls, how many, which shipyard actions
- **Jewellery:** level tables for the metal-named jewellery (Iron/Bronze/Silver/Gold/Dark Ring, Pig Iron/Bronze/Silver/Gold Pendant, Purple/Dark/Agate/Sapphire/Green-Diamond/Yellow-Diamond Necklace, Pig Iron/Bronze/Tungsten/Glazed/Dark Gold Badge; plus Thorned, Defensive, Fighting, Magical Defense, Cursed, Starring, Favored and Attractive sets; Rwan's amulet, Lens's eye, Inhumanity ring and their Purified versions).

### Rules
- Prefer sources dated 2008-2009 and the English IGG release. Label every fact with the version or date of its source. Mark later-version (post-2010, Chinese rebalanced) numbers as such; still include them when nothing older exists.
- Never invent numbers. If only a range or a related item is known, say so in `notes`.
- Give exact URLs, preferring Wayback snapshot URLs for dead sites.

### Output format
CSV files (UTF-8, header row). Every row ends with the columns `source_url,source_date_or_version,confidence(high|medium|low),notes`.
- `items_found.csv`: `item_key,english_name,chinese_name,family,goods_type,slot,level,need_skill,need_skill_level,sex,attack,defence,hit,dodge,hp,sp,load,other_bonuses,durability,repairable,special_effect,price,appearance_like,obtained_from,use_or_contents,icon_description_or_url,…` One row per item key; leave unknown cells empty.
- `equipment_rules.csv`: `topic,rule,value,…`
- `ship_equipment_tables.csv`: `kind,level,name,stats,need_stunt,need_stunt_level,durability,price,…`
- `jewellery_tables.csv`: `name,slot,level,bonuses,price,obtained_from,…`
- A short `REPORT.md` with coverage counts per family, the sources used, and what could not be found.
