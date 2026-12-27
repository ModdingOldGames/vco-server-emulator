# Checklist for the big version

State: branch `bundle-4` of both repositories, 25 December 2026. Compared were the owner's decision list of 25 December, `docs/backlog.md`, the three
player report packs of 24 December (#4 to #6), every branch that is not merged, and every line of the released rc12 (`rc12-dev`).

**In** = the commit is in bundle-4 (S server, C client). **Seen** is not claimed anywhere: this list is about code and tests, not about looks.
**Missing** = belongs in the big version and is not there. **Not proven** = no commit names it; somebody has to look. **Later** = left out on purpose.

## Found missing in this comparison

| What | State now |
|---|---|
| Sea map: no ship drawn bigger than 0.70's biggest (owner, 24 December) | was missing in both repositories; in since bundle-4 (S 513eb2a8, C 4a3971b2, `OceanShipScaleTests`) |
| Ship window: the empty mine cell shows a faint mine, "Sea mines" (released in rc12) | was missing, the big version would have gone back to the wrong picture; in since bundle-4 (S d8383d62, C 105927b2). A ledger row (MineEmptyPhoto) and `ShipWindowChecks` in the client's ClientChecks hold it there; the ledger alone does not read the client |
| Launcher: wording, windows that grow with the scaling, Browse button | **missing in the release line**: three commits on `launcher-wording` (6e209498, 5e09592b, 097069be) of the publication clone under C:/RebornRC12; being joined locally |
| HD texture maker that works on an RTX 5090 | **missing in the release line**: on `main` of the other publication clone (ModdingOldGames, 1e7fbbf7). Neither clone holds the other's commits; being joined locally |

## Not proven, somebody has to look

Being looked at since 25 December, 13:20Z. Small repairs join bundle-4 until 15:00Z, the rest goes into the next batch.

| Report | What is unclear |
|---|---|
| ICON-02 Church has no icon | only pictures from before exist, no commit |
| GATHER-01 names "Tree", "Ore Rocks" | the places are still called Mining District and Timber Felling District, as on the 0.70 map; no decision found |
| GATHER-01 ore rocks on the shore of Crete | Crete Dock (1505002) still has an ore and a wood place; no commit |
| GATHER-01 newbie gun and wedding ring do not wear | no commit |
| WORLD-04 the white block in Alexandria Suburb | the exits around it are repaired, the block is not named anywhere |
| QUEST-02 too much linen for a cloth, too much leather | leather rates stay (owner, 25 December); for the linen no decision found |
| AUDIO-03 paper sound when an article is moved | skills and functions have the 0.70 sound (C 97023858), for articles no commit |
| SHIP-13 the provisions window opens the character window; ship building without a hammer | no commit names them |
| TRADE-01 bots buy from a player's booth | the booth names the best price in town (S e6c5ae2d, b1bb53ab); whether bots buy was not checked here |
| OUTFIT-01 small bonuses for sailor and peddler clothes | a wish, no decision found |

## Decisions of 25 December

| No. | Decision | State |
|---|---|---|
| 1 | Early sea quests, free hull repair at level 1, Peg Legs do not flee | in: S ebf1860f, 96e9ccd5, 918483dc, 644c1b34 |
| 2 | Tool or telescope beside a badge | in: S c0e110d7 |
| 3-7 | Low drops, Maltese Glory, Medicine Cabinets, potion values, Christmas foods | in: S 941d2775, 9efd3885; `ConsumableTests` |
| 7 | Pudding | later: owner said no |
| 8, 8b | Repair your own work; crafted weapons repairable | in: S 2fe0fa73, 7b5d5d1e, 3c906b41, C f3f81b43 |
| 9-9c | Dyeing ships, starter hull, dyes at the alchemist | in: S ebb9ce95, 5081fa5a, acc49695, C 8f769fa2; `DyeWindowTests` |
| 11, 12, 14 | Guild orders, Kimono, Medical Liquor, 74102 | in: S 57125bf4, 02497219, 001b819d, b1f6d155, 91809e7d, 9afaff72; `GuildQuestDemandTests` |
| 13 | Crinum Lily | in, better than decided: it grows now (S 9d520b68) |
| 15 | Sea Battle and weapon skill for Ares tasks | in, was meant for later: S b121fa0d, C f95f6931 |
| 17 | Shipyards and cannons by the old lists | in: S 61c16b3e, 6d9ca47b |
| 18 | Sea mines only in certain ports | later: no source, see backlog |
| 19 | Suburb monsters walk as measured | in: S 7624bb42 |
| 20 | Dungeon outfits | in: S a1a845dd; `OutfitDropTests`. Mausoleum and Maya: no |
| 22, 26 | Storms, Leave after 30 seconds | in: S bba883b8, C 2e971369 and storm-rain |
| 23 | Supercargo's Coat with a new collar | in: C f17e9b1d |
| 24 | Voices | in: S bb6466c8, 199bb752, 034e2346, C 2b01ff85; six cities checked in the game |
| 25 | The owner's own character pack | not part of the version |
| 28, 29 | Outfit pairs | see "Outfits" |
| 30 | Patch on the cheek | in: C b2c9e904. The other attempt, `soft-self-shadow` (fe866cb7), was only for comparison and stays out |
| 31 | Battle music in the arena | in: S ed557677; the owner still wants to listen |
| - | Six ship figures at their 2005 values, Kimono at 256, 60 % for potions and ship parts | in: S a63526c4, 55564251, 931d6b4c |

10, 16, 21 and 27 need no code.

Codex: where an article comes from, on its page: in since bundle-4 (S 86b3e87e; `CodexSourceTests`).

## Outfits

The version does not wait for outfits (owner, 25 December). What is approved, delivered and packaged when the last batch closes goes in, the rest
follows in an update.

| Pair | State |
|---|---|
| Supercargo's Coat, Treasure Fleet Lamellar | in |
| Sounder's Vest 3490061/3490062 with the new heels | in since bundle-4 (branch `vest-heels`); no article wears it yet |
| The companies' outfits for ranks 1 to 6, 3490051-3490086 (18 pairs) | after bundle-5 (branch `company-outfits-1226`); no article wears them yet |
| The companies' six hats (4950021-026, 521-526), nine outside doors (4990021-029) | the same branch; no article and no door in a town uses them yet |

Halls of the companies in London and Genoa: in since bundle-4 (branch `halls-1225`), no door leads in yet.

## Player reports, pack #4

| Report | State |
|---|---|
| QUEST-02 plants, sage, partial hand-in, objectives | in: S 09350b14, 84c7c128, 11f824c2, 9a0cba0e, C b6f8f7d5; `QuestPlantsTests`. Vessel in the badge slot: S 68746462. Wild plants above a player's level still need Planting and the hoe |
| UI-06 stuck bag | in: S 799bac28, 70b44d68, C 3ae3a469; `BagMoveTests` |
| SHIP-12 hulls | in: S 44a58060, 54142dcc; `ShipTypeHullTests` |
| WORLD-04 exits, pyramid, Docker of Crete, key message | in: S c323a53b, 264d1e36, f4e5085f, 60869851, de2927e6; `ExitPlacementTests`, `SeaTransitionTests` |
| SHIP-13 ram picture, Ramming needed, 10,000 provisions | in: S 630e82d7, 0edcf33a, a555daa8, C 411ffb65 |
| UI-07, SKILL-08 bars, red functions, mines, treasures, Repair | in: S 02e98e05, dc36e956, C 0eba157e, dde3502c, a684cf95, 461e6bfe |
| TRADE-01 booth, empty means all, drag to sell, repair at the smith | in: S 5c33352e, C f692df8a, bd138bf4, 3cb91801 |
| UI-08 warehouse, command window, compose window | in: S 04918538, C 5ae09704, a4769155, cd5a20ad |
| GATHER-01 three strokes | in: S e939fba8. Better crafted gear was there before (`docs/audit-crafting.md`) |
| MAP-01 every port has its name | in: S f6ea03d6, C f0e6bfc8 |
| ICON-02 throwers, logs, meat, wool, apothecary | in: S d456d4e8, 8953f774, C 40593ca3; `ItemPictureTests` |
| TEXT-02 map pieces | in: S 141876f1, C 3190568e, 1b731403 |
| BOTS-02 | in: S 89b4ed17, 81421c54 |
| LAUNCHER-01 | missing, see above |
| Item mall, faster levels | later: no data; owner keeps the slow pace |

## Packs #5 and #6

| Report | State |
|---|---|
| ITEM-03, 04, 06, 07 kits, stuck icon, dyes on one page, audit | in: S 9efd3885, C 19dfa698, 91650f98; `ConsumableTests` |
| ITEM-05 hat over a head covering | in: C 28f66bde (the hat is hidden, its values stay) |
| SHIP-14 hook and thrower together | in: S ec9f8771, 2b9a90ad, C 7bc5919e |
| SHOP-01, AUDIO-04 | in: S 86a73b42, b533e02c |
| SHIP-15, SHOP-02 | in: S 61c16b3e, b164d147, 6d9ca47b |
| FARM-01 script and crops over a restart | in: S 064573c6, 34342bee, C 54965489 |
| SEA-07 first sea quest | in: see decision 1 |
| NPC-02 hole in the cheek | in: S bfa40865, C 366513dc, b2c9e904 |
| ARENA-01 no attack, music | in: S ed557677, bd139906, 81fda2e3. The scene is the original one (decision 16) |
| ARENA-02 back to the city you came from | in: S 2a2abfdc |

## Backlog

Both hook cells, grappling hook pictures, level 7-9 hulls, ground items and starter clothes are done. "HD texture maker" and "Launcher" are the two
missing entries above. Every other entry of `docs/backlog.md` waits for a source, a decision or a later version and stays there; none of them was
promised for this version.

## Branches that stay out

- **Designs only:** `dialogue-design`, `organisations-design`, `rapier-pistol-design`.
- **rc12 lines** (`rc12-*`, `*-rc12`, `handbook-rc12-1225`): see "Released rc12 against bundle-4".
- **Test builds and comparisons:** `shared-build-*`, `shared-client-*`, `occlusion-compare`, `soft-self-shadow`.
- **Replaced by later commits:** `bugs-1224-bag-old`, `bugs-1224-ship12`, `pictures-first-try`, `skill-bars-old1`, `openvco-content`, `ships-items-1218`.
- **In since the comparison:** `translate-1225` (S 4a7263aa, C 056ee3b1: Codex and its search in the player's language) and `missing-drawings-1225` (S 50a001f4: three command weapon drawings that could not be found before; `CraftingDrawingsTests` covers their conditions).
- **Also in, before the full run:** `exit-rings` (S 82c30004: guards and arrivals), `player-leftovers-1225` (S e284d26c, C 6616c0f3: hammer for ship-building and its shops, "Tree" and "Ore stack", provisions window), `handbook-b4-1225` (S 5aefe40e: sea roster), `codex-check-1225` (S 045de3f5: boss cannons' price and picture), `codex-tables-1225` (C 21754abe), `release-texts-1225` (S 55d3a7fc, C 2c008df8: no translation lost in a release), `town-voices` (S 66d00714, C 4973bfa5: loudness, SoundBed).
- **Next batch:** `booth-1225` (booth places of the Eloquence outfits, purchase list of one's own booth); the church icon and the white block in Alexandria Suburb are still being looked at.
- **In since the first full run** (S f580151f, C 9f3d5f5d: 1,858 tests, 1,856 passed, 2 skipped): `drawing-worth-1225` with `drawing-price-1225` (drawings: a shop pays 975 for a command weapon drawing, bots at most the shop's price or 1,950), `figurehead-prices-1225` (S 9f8f3b47), `shown-texts-1225` (S 359099f9, C 78c25f2f), `auto-server-1225` (S 99b56963, C 9db8988d: the server a game starts saves and stops with it), `deck-rain` (C b4254382), `land-skills-1225` (S bd769b80: Launch Stab at small attack values), `craft-prices-1225` with `booth-prices-1225` (S f8ac27c0: 94 clothes and arms made only of shop goods bring the materials and a wage, bots pay no more; pieces owned before, bought, found or given keep the full price), and of `system-texts-1225` only the search repair (S 95203432, C 29071f3c).
- **In since the second full run** (S 345dc0a9, C 3adf1ca9: 1,889 tests, 1,884 passed, 3 skipped, 2 failed that pass alone): `wool-load-1225` (S 0866acf5, C 7bc438b0: trade goods found on land weigh 0.5 in the bag and no longer fill the ship; bought goods stay in the cabin, salvaged ones come out in port; a captain is told why he walks; "how many" when destroying aboard; `QuestLoadTests`, `TradeGoodsStorageTests`) and `hd-switch-crash` (C fd52c6c2: HD textures switch without a crash).
- **Next batch:** the rest of `system-texts-1225`.
- **On hold, not in:** `captain-drawings-1225` (docs/backlog.md).

## Released rc12 against bundle-4

Two checks, both on 25 December:

1. **Commits:** `git cherry bundle-4 rc12-dev` in both repositories lists the commits without an identical twin. Each has its counterpart:

| rc12 | What | In bundle-4 as |
|---|---|---|
| S ab7087c4 | Jute and Linen of task 746 | S 11f824c2 |
| S 42b3a660 | Plants without a recipe are drawn | S 5af1b267 |
| S bb164ff3 | Finds of a task are not refused for the ship's load | S 4d5601f1 |
| S 0e79d4bb | Text "Sea mines" | S d8383d62 (**was missing**) |
| S 1f33cdef, C 5938db48 | Second hook cell "is not used" | left out on purpose: the cell works now, S ec9f8771, C 7bc5919e |
| C 43f88b4f | Links to wild plants, which Linen is which | C eaf9e3fb |
| C 99c62941 | 10,000 provisions in one purchase | C 411ffb65 |
| C 069659d8 | Faint mine picture | C 105927b2 (**was missing**) |

2. **Lines:** every line that `rc12-dev` has over the common ancestor (S 3f19a7bb, C bced4917) was looked up in the same file of bundle-4, comments and
   texts included. Server: 62 files, 1,963 lines, 60 not found. Client: 25 files, 213 lines, 22 not found. No file is missing. The lines not found were
   read one by one: the hook cell texts above, code and tests that were rewritten later (bag moves, plant tasks, purchase refusals), and six articles
   whose picture rows were replaced by the BBO numbers.
