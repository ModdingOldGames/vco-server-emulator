# VCO 0.70: missing-data research, run v3

## Sources used
| Source | What it gave | Confidence |
|---|---|---|
| **IGG "Task Guide.xls"**, linked from vc.igg.com/Guide.php. Wayback copy of a forum attachment, captured 2007-10-13: `web.archive.org/web/20071013004448/http://www.voyagecenturyonline.com/forum/viewtopic.php?mode=attach&id=1469`. 5 sheets: Scenario, Warrior Alliance, Merchant's Alliance, Labourer Alliance, Adventurer Alliance. | Quest rewards: silver, skill exp, reputation, amity, items, choose-one options | medium (IGG 2007; the sheets credit 2004-11-13 CN authors) |
| **vc.igg.com/Guide.php?article_id=23** (Wayback, 2007-10-11): Merchant Guild table, 165 quests, with giver port | Merchant quest rewards | medium |
| **vc.igg.com/Monster.php** (Wayback, 2007-06-07): 117 monsters with icon, grade, birth place and description | Look, aggressive yes/no, icon file | medium |
| **vc.woniu.com/2j/npc_2.htm to npc_2_9.htm** (Snail CN, page footer ©2008): land monsters Lv0-100 | Level, attack, defence, hit, dodge, drop list (no %) | medium |
| **hhsj.17173.com/guide/14.htm** (CN newbie guide, undated) | 22 rules: warehouse and bank prices and caps, tool durability, smelting, skill caps, etc. | medium |

## Coverage
**Quests** (`quests_found_v3.csv`)
- **Adventurer: 146/170 found.** The 24 not found are rows that are in the sheet but have no reward cell (the Milestone, Transfer Information and Hero's Test rows of Istanbul, Venice, Tripoli, Seville, Barcelona, Algiers and Muscat), plus 93208 and 93603, which have no matching row.
  - I matched each id to a sheet row by city block and order. 90703, 90801, 90805 and 93501-93505 sit in blocks where every row has the same reward, so those values are safe even if the exact row is off.
  - The sheet calls the experience "Maneuver" exp. I mapped that to SKILL_NAVIGATE.
- **Merchant: 90/91 found.** 72415 (Anniversary Card) is not found.
  - Several "guessed" rewards from earlier runs turn out to be wrong. For example, 72401 actually pays 3500 eloquence and 10 baskets of Dates, not silver.
  - 74102 pays 80,000,000 silver in the source. This is probably a typo there, but I kept it as written.
- **Labour: 61/63 found** (24 of them are the repeating Task of Mining/Lumber/… quests, which list silver only). 84001 and 84002 are not found.
  - The 85101 mapping is ambiguous; both candidate rows are in the notes.
  - The 85202 source values are very different from our guess.
- **Ares: 12/19 found.** 63207 has three possible rows (noted, not assigned). 61001, 61003, 61602, 63204, 65601 and 65602 are not found.
- **Story: only 9 single quests have a direct match** (505, 507, 517, 519, 531, 534, 536, 538, 543).
  - For 22 chains (82 ids) the sheet has a different number of stages than our ids. I listed them as chain rows with no reward per id. All 74 stage rewards, with choose-one options, are in `story_chain_stages_v3.csv`.
- **Not found: all other categories (245 quests)**, which are event and later-patch quests (1.9–1.15, Christmas, Valentine's Day, Fishing Day, Mooncake, instance dailies, Tortue, …). The 2007 files predate them.

**Monsters** (`monsters_found_v3.csv`, `drops_found_v3.csv`): 134 of our 241 have some new data.
- The Snail rows give level, attack, defence, hit, dodge and the full drop list.
- The IGG rows give look (description), birth place, aggressiveness and icon file.
- **There are no drop chances, silver ranges, kill exp, HP, respawn times or spawn counts in any source I could reach.**
- The Hurricane Island, Cliff Valley, Maya, Ancient Grave, Rain Forest and Lost World monsters (Lv86-126) are not covered by either source.
- I translated the monster names from Chinese myself. Three pairs of identically named Snail rows (北欧海盗 = Viking variants, 蛮族战士 = Barbarian variants) were assigned to our English variants by guess; this is flagged in the notes.

**Items** (`items_found_v3.csv`): 18 rows, each saying where the item comes from (monster drops).
- Level1–10 Leather, Bee Sting, Scorpion Tail, Small Hide, Rabbit hair, Cashmere, Spun Gold.
- Fur/Horn of Palladium = guardian beast fur/horn is only a low-confidence guess.
- **No stats, prices or icons were found for the listed items.**

**Discoveries** (`discoveries_found_v3.csv`): 117 monster-type discoveries got a grade and birth-place region from the IGG page, but no coordinates.
- The 17173 coordinate pages (faxian/*.htm) were already used in earlier runs, so I didn't repeat them.

**NPCs:** nothing new; the file is header only. **Rules:** 22 rows. **Logbooks:** not found.

## Sources blocked or failed
- Wayback: the raw `id_` URLs work only with the exact capture timestamp. Otherwise there are frequent 503s, and retrying with pauses works.
- vc.igg.com Guide pages 18, 19, 24 and 25 are only shells pointing to the .xls (which is what I used).
- vc.igg.com faq.php, getting.php and skill.php: the CDX index lists them, but they would not load.
- **Not tried:** RageZone private-server dumps (Cloudflare blocked earlier runs) and vc.forum.igg.com threads.
- Baidu Tieba p/199441715 (a jewellery-drop list) would not load.
- The 17173 CDX listing has 3000+ `/content` pages; I didn't go through them.

## Leftover gaps (most valuable next)
1. **Drop chances, silver ranges, kill exp, respawn times and spawn counts.** These almost certainly exist only in client or server data (private-server dumps), not on fan sites.
2. **Event and patch quests** (245): look in IGG 2008-09 event news on Wayback (`vc.igg.com/content.php?news_id=…`). 346 news pages are indexed; I didn't go through them one by one.
3. **High-level areas (Lv86+):** Hurricane, Maya and Cliff Valley monsters.
4. **Item stats, prices and icons for the remaining items**, and NPC positions and shop stock.
