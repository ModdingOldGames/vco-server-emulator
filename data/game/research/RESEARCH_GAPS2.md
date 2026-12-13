# Research gaps, second pass: land monster HP, respawn times, spawn locations

Date: 2026-12-06. Scope: the three numbers no client build stores (RESEARCH_REPORT_2007.md section 8 item 1,
research_2007/RESEARCH_GAPS_ANSWERS.md Q1, RESEARCH_REPORT_070.md section I). Web research only; no client or server
files were used as a source (the 0.70 `ebooktask.ini` monster list was only used to cross-check scene names).

Tables (columns include monster, level, HP, respawn_s, scene/region, landmark, minimap x/z, pack size, source_url,
date/version, confidence, notes):
- `tables/gaps2_land_monster_hp.csv` (35 rows)
- `tables/gaps2_respawn.csv` (31 rows)
- `tables/gaps2_spawn_locations.csv` (55 rows)

JSON copies sit next to them. Server copies are in `vco-server-emulator/data/game/research/gaps2_*`.

## Answer in one line per question

| Question | Result |
|---|---|
| HP of open-world land monsters (the 136 sec1 mobs, Lv 0-100) | **Not found.** No 2004-2010 portal, guide or wiki prints it. The sources give Lv/Atk/Def/Acc/Dodge only. |
| HP of land-combat bosses and instance mobs | **Found, 35 rows.** Hurricane 1F escorts: miner about 30,000, overseer about 60,000. The guides also confirm Rowan 300k, Patty's warriors 240k and Dante's skeleton 650k. There are 28 boarding-captain stat lines with HP: 14 pirate bosses, 10 battlefield leaders and 4 patrol fleets. |
| Respawn of open-world land monsters | **Not found** (no number; qualitative only). |
| Respawn of bosses, tameables and instances | **Found.** The 14 lured pirate bosses have fixed 20-55 min timers. Battlefield flagships come back in about 2 h. Tameable animals spawn every full hour. Elite-instance small bosses come back in about 1 h (Pyramid) or 1-10 min (Pirate Nest), and big bosses never. Hurricane floors do not respawn. IGG 2008 refreshed bosses: 3, 6 or 9 h. |
| Spawn locations | **Found, region level.** Tameable spawn points (2006), the regions of 17 bosses and elites (2007 "official" list), the levelling ladder 2004-2007 with spawn-point notes, and the 2005 per-city list. All agree with the 0.70 e-book list. Minimap x/z exists only for sea bosses and the 2007 CN Hurricane floors. |

## What was found

### HP
- **Hurricane Island 1F**, from 52pk 2007-05-22 (`shtml/20070522/142451`, CN 暴风岛, the instance that became 0.70 Hurricane 1F):
  - Rowan has about 300,000 HP.
  - Golden Pirate Miner (黄金海贼矿工): about 30,000.
  - Golden Pirate Overseer (黄金海贼监工): about 60,000.
  - Neither escort has skills. Rowan comes with 2 overseers and 2 miners.
  - The server's band formula had given the escorts 2,540 and 2,568.
- **Agreement with the 0.70 research:**
  - 17173 2007-05-27 gives Patty's Barbarian warriors about 240,000 and Dante's skeleton form about 650,000. Both match the values already in the server.
  - A 2007-02-11 guide says Rowan has about twice the HP of the Crocodile King on the beach. That puts the King at about 150k; this is derived, low confidence and not applied.
- **Boarding captains** fight with land-combat stats.
  - The 14 lured pirate bosses run from Barbarossa II (602 HP, Atk 45, Def 30) to Lv10 (4,683 HP, Atk 297, Def 141). Two independent 2007 copies agree (52pk 2007-03-26 and 17173 2007-04-12).
  - The 10 battlefield pirate leaders run from rank 2 (Crete, 621 HP) to rank 10 (Black Sea and Baltic, 17,322 HP) (17173 2007-04-12). Of this set, only these HP values are new.
  - The 4 patrol fleet captains have 26-43k HP.
  - These numbers bound the server's formula. The 24 pirate-boss and battlefield lines are 1.2x-3.0x (median 1.7x) of 20+8·Atk+4·Def. The 4 patrol captains are 3.5x-6.9x.
  - The server's boss multiplier of x2.5 lies inside that band, so it was kept.

### Respawn
- **Lured pirate bosses.** The 2007 player list was copied four times: 52pk 2007-02-09 and 2007-03-26, 17173 2007-09-08, and a 52pk 2010 reprint. Fixed timers by boss:
  - Barbarossa II: 20 min.
  - Emanuel Wynne: 25 min.
  - Katharina and Dampier: 30 min.
  - Ali Rajah and Stortebeker: 35 min.
  - Tew and Drake: 40 min.
  - Hilton Laces and Murayama: 50 min.
  - Teach, Kidd, Amakusa and Wang Zhi: 55 min.
  - Coordinates as displayed in game are in gaps2_respawn.
  - The 2005 version said one hour, or 48 minutes, for all bosses.
- **Patrol world bosses.** The 2007 timers confirm the existing server values, which were already correct. Gothenburg is the anchor at 6h54m30s, and the timers reset at maintenance.
- **Battlefield flagships:**
  - 2006-06, Black Sea: one spawns at odd full hours and one at even hours plus 30 min.
  - 2006-11: flagships now usually spawn every 2 h.
- **IGG English 2008** (vc.igg.com ac=157 aid=1162, Wayback): random-route bosses spawn every 3 h (low), 6 h (mid) and 9 h (high), with a server announcement and coordinates.
- **Tameable animals** (17173 2006-01-10): one spawns at each full hour of the clock at a fixed spot.
- **Instances:**
  - Hurricane 1F has no respawn; once cleared, it stays empty (2007-02-11). This confirms the server rule.
  - Pyramid elite instance (2007-12 Elite Boss Challenge): the big boss never comes back and the small bosses come back in about 1 h.
  - Pirate Nest elite instance: small bosses come back in 1-10 min (usually 5), and stop once the big boss dies.
- **Open world:** only qualitative notes.
  - Jeju frenzied wolves spawn two at a time, scattered. The busiest hours are 02-08 and 12-13.
  - A suburb spawn point holds 3-4 players.

### Spawn locations
- **Tameable points** (17173 2006-01-11):
  - Hare: Beirut. Pheasant: Alexandria. Red fox: Athens. Wild wolf: Lemnos. Jackal: Sardinia.
  - Bears: Mallorca, Lisbon (grizzly), Goree dungeon (black) and Reykjavik (brown).
  - Bats: Mallorca caves, Semarang and Jeju. Spiders: Crete Maze 2F.
  - Tigers: Madagascar and Ulleung. Boar: left side of Sicily inland.
  - The 0.70 e-book list agrees, except that it puts the white tiger in Cheju.
- **Boss and elite regions** (52pk and 17173, 2007-04-24): Anubis, Skeletal Knight and Minotaur (Crete 3F), Gobbling and Mutant Frogs, Dragon Lizard, Viking Lord, King Sea Serpent, Caveman Chieftain, Poison Dart Goblin, Phantom Lord, Golden Buddha, Barbarian Champion, the Mausoleum captain, golem knight and guardian, and the Shogun.
- **Levelling ladder:**
  - 2004: Athens suburb, pheasant → fox (7-8) → goat (12) → bellwether (15) → reindeer (18-24); then Thassos wolves (27); then boar and bees (36-40); then Tripoli or Venice bandits (42); then mummies (def 90).
  - 2005: Pyramid ground-floor spawn points for 24-34, then Mallorca bears from 34-37.
  - 2006: Thassos/Aegean wolves and Abdallah; Crete Maze skeletons for AFK camping.
  - 2007: Jeju spawn points (entrance, map 11 o'clock, centre, 7 o'clock), and a weapon-tier to location table running Goree, Vikings, St Maria → Madagascar, Congo → Taj Mahal, Basra → Semarang, Mausoleum 1F, Tianjin, Taiwan, Shogun → Mausoleum 2F.
- **Hurricane coordinates** (17173 2007-02-11, as displayed in game):
  - Rowan (-112.6, 242.8). 1F→2F passage (-123.7, 62.1). Lens (359.0, -41.5). Chest (31.3, -74.5). 2F→1F passage (-245.7, 124.0). 1F→beach (68.4, -41.6). 3F entrance (213.6, -148.9).
  - No single axis/sign convention puts all of them inside the 0.70 `window/map` rectangles, so they were not imported.
  - They do contradict the secI "minimap" spots (-12, 34) and (18, -42), which cite only a YouTube search URL. Treat secI coordinates as unverified.

## Not found (searched)
- **HP and respawn of the 136 open-world land monsters.** Sources checked:
  - 52pk: 26 pages of the strategy list (1,013 titles; 241 relevant articles fetched) and the data pages: monster atlas 1/2, combat NPC, attributes.
  - 17173: hhsj, 1,624 of 1,640 archived 2006-07 articles, fetched live from 17173 or from Wayback, plus the live zhandou list.
  - vc.woniu.com `2j/npc_2.htm` (Lv/Atk/Def/Acc/Dodge only).
  - IGG `getting/index.php`: 180 CDX entries. Wayback dropped most of the fetches (curl 000).
  - voyagecentury.fandom.com (API; HTML pages are behind Cloudflare). Baidu Zhidao. doyo.cn.
  - About 20 web searches in Chinese and English.
- **Blocked:**
  - Baidu Tieba search and threads return 403 to curl.
  - vc.forum.igg.com CDX failed repeatedly.
  - tristansguide.weebly.com returns 403. guidescroll.com returns 522. onrpg timed out.
  - archive.ph and CommonCrawl were not reached within this pass.
- **Conclusion.** Chinese and English players of 2004-2010 published boss and instance HP and boss timers, but never ordinary mob HP or respawn timers. The client tooltip shows HP from server packets, so the remaining source would be video HUDs, which were not checked.

## Imported into the server (vco-server-emulator)
- `data/game/research/gaps2_*.csv/.json`: the table copies.
- **ContentGen:**
  - `Research.cs` reads `gaps2_land_monster_hp` (DocumentedHp).
  - `Generator.Gaps2.cs` (ApplyDocumentedHp, run after ApplyResearch070Monsters) sets the documented HP on every placed copy where apply_to_server is "yes".
  - Result: the Hurricane 1F Golden pirate mineworker (5 spawns) goes from 2,540 to 30,000 HP and the Golden pirate supervisor (4 spawns) from 2,568 to 60,000. `data/game/generated/monsters.json` was regenerated; the 0.70 output is deterministic.
- **`data/game/seacombat.json` WorldSpawns:**
  - The 14 lured bosses had 1200-3600 s random. They now have fixed 1200-3300 s timers (RespawnMaxSeconds 0).
  - Eight battlefield flagships of rank 6 and above (Gibraltar, North Sea, Baltic, Black Sea, Cape, Aden, Nanyang, Ryukyu) had 7200-18000 s, or 3600-10800 s for Gibraltar. They now have 5400-7200 s.
- **Kept as before:**
  - Normal-mob HP formula and the boss multiplier of x2.5 (inside the documented captain band).
  - World.RespawnSeconds = 30 for open-world land mobs.
  - Instance copies never respawn (confirmed).
  - Patrol world-boss timers (confirmed).
- **Tests:** `tests/OpenVCO.Integration.Tests/Gaps2Tests.cs`.
