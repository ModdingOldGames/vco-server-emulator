# Backlog

Planned work that is decided but not yet scheduled into a build.

## Next release (after rc8)

- **Battlefield shipwreck props on the world map (Soldier96 2026-12-18 BATTLEFIELD-01).** Asked for: a shipwreck at each battlefield marker on the world map. Missing: a 0.70 source. ini/objects has no ship-hull wreck, only the cargo wrecks 4000198 / 4000276 (沉船货物 "Goods in Wreck", already the salvage drifters), and the 0.70 world maps 1000001/1000003 place no wreck at the battlefield name markers. Needs a period screenshot of the 0.70 world map at a battlefield, or a wreck model to make. Until then the markers keep the 0.70 anchor ring 4000256, now labelled with the 0.70 battlefield name.
- **High Seas contact radius (Soldier96 2026-12-18 SEA-05).** `SeaCombat.OceanContactRadius` = 3 world-map units is an estimate: no 0.70 file or period source gives the distance at which a world-map encounter becomes a battle. Replace it if a source turns up.
- **Shop icons left open (Soldier96 2026-12-18 ICON-01).** Grappling Hook (4 tiers) and Wood Ram: their BBO-Wiki shop crops match no 0.70 icon well (verdict "check" in `research-070/items/shop_icon_audit_070.csv`). Five worn articles have an untinted BBO shop icon that differs from the model audit's (docs/research/item-model-audit.md, "Shop icons"). Needs a clean capture of those shelves, or a decision on the worn rows.
- **Mayan Grave Robber portrait (Soldier96 2026-12-18 NPC-01).** Model 3324246 (black and gold armour) has no portrait in 0.70 or BBO and no look-alike monster icon; its target frame stays empty. Needs a period capture or a picture to make.
- **Crete pirate models (NPC-01).** No 0.70 table names the Crete pirates' models. They now wear the unused red-shirted 0.70 fighters 3205066/3205069/3205070 and the captain 3205180 [estimate]; replace them if a period screenshot of the Crete pirates turns up.

- **City Official investment (0.70 feature, not modelled).** The 0.70 Official menus (npc_menu gnnpc008 / npc01108; NpcTxt00000263/264/266/267/269) offer "Investment" in local businesses or local defense: raises Amity with that country and lowers the player's tax rate in that city. Build the 0.70 version (amounts, Amity per silver, tax floor, decay from period sources, else marked estimates); bots on fixed trade routes invest in their home ports. Exclude BBO's later shares/voting/dividend texts (NpcTxt00000918-925, BBO only). Decided 2026-12-17: deferred to the release after rc8.

## Open from the Soldier96 2026-12-18 report (ships & items lane)

- **ITEM-01 ground items (missing data).** Soldier96 asks that a droppable item dragged out of the bag lands at the character's feet as a pickable ground item, and that a non-droppable one is refused with a message. Today dragging out asks to destroy the item. Not built because three things are missing: (1) which 0.70 model or effect shows an item lying on the ground (no ground-item model found in the 0.70 client data); (2) which items 0.70 lets you drop (items.json has no droppable/no-trade flag; quest items and bound rewards need a rule); (3) how long a dropped item stays and whether only the dropper may pick it up at first. Needs a 0.70 source (client data, Almanac or period screenshots/video) before building.
- **Ammunition sell-back price [server estimate].** Ammunition sells back only at a shipyard, at SellBackPercent of its price (the same share as other goods). No 0.70 source for the ammunition price was found; replace it if one turns up.
