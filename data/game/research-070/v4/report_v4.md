# VCO 0.70 missing-data research, run v4

## New source this run
The main new source is the **Wayback copy of IGG's own English sites from 2007-2011**. I read about 1,100 archived pages in the built-in browser:
- vc.igg.com news (`content.php`, `news/newscon.php`) and the official guide pages (`getting/index.php`).
- The official forum (`forum.vc.igg.com`, read through its text-only `/archiver/` view and `viewthread.php`).

Key pages:

| Source | Date | Used for |
|---|---|---|
| forum tid 22212 "Ares Warrior Alliance - Guide" | 2007-12, edited 2008-09 | all 125 Ares tasks with rewards |
| forum tid 11280 "Storyline / Scenario Quests" | 2007-02, updated to 2011 | 73 storyline quests with rewards and choose-one options |
| vc.igg.com news 775/786/801/822 "Building Finding" | 2008 | official storyline and discovery rewards |
| forum tid 22272 "The guides of the new quests" | 2007-12 | 0.30 patch quests: Certification of Aid, Epochal ship, novice tests, Costume festival |
| forum tid 23566 / 47178 (jewellery databases) | 2008, 2010 | 1.15 jewellery exchange costs and icon URLs |
| forum tid 30173 "purify/refine Bone, Squama, White Dragon" | 2008 / 2011 | 1.14 quests 151-172 |
| forum tid 50647 "Pirate Quests @ Tortuga" | 2011 | Tortue quests 45-64 |
| forum tid 50002 "Ability Quest/Task Guide" | 2011 | 1.15 quests |
| vc.igg.com news 864 "City-Building System Rules" | 2008-04 | colony quests 145-150 |
| forum tid 43639 "Monsters Guide" | 2010-11 | drop lists, instance monster stats, spawn notes |
| forum tid 16264 "Discoveries ... Guide" | 2007-2010 | 1,096 discovery coordinates (fact table `discoveries_tid16264.csv`) |
| vc.igg.com getting ac=12 aid=317 "City" | 2008 | shop stock per port (Shipyard Boss, Blacksmith, Tailor, Item Seller) |
| vc.igg.com getting Newbie Guide / FAQ | 2008-2010 | rules: warehouse, bank, stamina, smelting, durability, logbook, PK |
| forum tid 5869 "Repairing" | 2006-2007 | repair rules |
| forum tids 35037, 37167, 22073, 43759, 49863 | various | Christmas 2008 gift exchange, profession quests, Labour quests, Silk Route, Fishing Day prices |

Confidence follows the prompt rules:
- **high**: IGG English page from 2008-2009 (news, official guide pages, GM announcements, and player guides posted on the official forum in 2008-2009).
- **medium**: IGG 2007 material.
- **low**: 2010-2011 forum guides.

## Coverage
**Quests:** 141 rows covering **136 of the 366** quests still missing after v3. A few rows are second sources for the same id.

| Category | Found | Category | Found |
|---|---|---|---|
| Ares | 7/7 | 1.15 Activities | 24/24 |
| 1.14 Quest | 22/22 | Colony | 6/6 |
| 1.9 Stunt | 5/5 | 1.15 Quests 2 | 5/5 |
| 1.15 Quests | 9/10 | Tortue | 17/22 |
| Fishing Day | 7/15 | Story | 14 ids mapped |

- **Story:** the other storyline sub-quests are in `story_chain_rewards_v4.csv`, with chain-level rewards for 15 more chains. I didn't assign them per id because the guide's sub-quest count differs from our stage ids, or the chain branches.
- **Rewards that are really costs:** for 1.14 purify/refine, 1.15 jewellery and Tortue jewellery, the "reward" is an item. The silver or vouchers in those quests are a cost the player pays, and the notes say so.
- **Not found:**
  - Adventurer Milestone and Hero's Test rows, and Task of May 1st. A 2011 forum investigation says May 1st could not even be started in the English client, and its rewards are unknown.
  - Mooncake (a 2009 forum post says the quest items were not in the game).
  - Most Christmas production quests. The 2008 Christmas event used different quests; only the gift exchanges 557-559 match.
  - Valentine letters, Dragon-suit draws, Instance dailies (except 671/694/695), 'new', 'Event' 30-39 and Newbie guide quests.

**Discoveries:** `discoveries_found_v4.csv` has **486 of 828 with coordinates**.
- 97 of them are fuzzy name matches; the source name is in the notes.
- 7 more rows are building finds with quest rewards.
- Not found: 342, mostly conch/relic treasures (189) and monster-type "animal" entries (105). For those monster entries the location is the monster's area, which v3 already has.

**Monsters and drops:**
- 282 drop rows, all **without chances**, mostly from the 2010 English monsters guide plus the 2007 jewellery guide.
- 21 monster rows: Rain Forest, Hydra and Mausoleum stats; boss behaviour from IGG's 2007 Hurricane strategy; T-Rex respawns once a week; Lv0-10 monsters are passive.
- **Still not found anywhere:** drop %, silver ranges, kill exp, and HP for most monsters.

**Items:** 27 rows (1.15 jewellery, Pure Gold Mask, and Rwan's / Lens's / Inhumanity jewels).
- Each has where it comes from, the exchange cost, and the icon URL as posted on the forum.
- Their stats only exist as screenshot links, so I couldn't read the numbers.

**NPCs:** 70 shop-stock rows for 40 ports, from the official City page. A few prices are included (for example London Royal Knight Armor 825k, dungeon licences 100k).

**Rules:** 32 rows. Highlights:
- Warehouse is 18 slots / 500 load, and extra load costs 500 silver per point.
- Bank coffer max is 120 slots / 50,000 load.
- SP regen is 5/s, +1 per Healing level.
- Right-click equips gear (since v0.30).
- Tools become unusable at durability 1.
- Self-repair restores durability equal to your craft skill level every 10 s; repairing gear you can't craft lowers its max durability.
- Notoriety gain per attack/kill.
- Smelting and lumber are 3:1 with no fail.
- How the logbook works (hand it to the connoisseur for silver and reputation).
- Fishing at level 1 has a 40% success rate.

## Blocked or not done
- Downloading from the browser to disk didn't work, so the bulk page texts stayed in the browser. Only the discovery coordinate list was kept, as the fact table `discoveries_tid16264.csv` (x, z, name, source URL).
- About 290 queued pages were not read: newscon pages from 2019+ and some 2007 content.php news.
- RageZone was not tried.
- Wayback's CDX for `vc.igg.com` was capped at 30k URLs, so some archived forum threads may be missing from the index.

## Best next steps
1. The old phpBB forum `voyagecenturyonline.com/forum/viewtopic.php` (1,632 archived pages, 2006-2009) is untouched; its thread titles are unknown.
2. The `vc.forum.igg.com/topic` guides (2016-2023, 4,689 pages) are untouched. They are later versions, but may hold quest lists.
3. Drop chances, kill exp and silver almost certainly exist only in server data.
