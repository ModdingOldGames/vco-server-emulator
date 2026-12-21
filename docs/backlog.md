# Backlog

Planned work that is decided but not yet scheduled into a build.

## Next release (after rc8)

- **Battlefield shipwreck props on the world map (Soldier96 2026-12-18 BATTLEFIELD-01).** Asked for: a shipwreck at each battlefield marker on the world map. Missing: a 0.70 source. ini/objects has no ship-hull wreck, only the cargo wrecks 4000198 / 4000276 (沉船货物 "Goods in Wreck", already the salvage drifters), and the 0.70 world maps 1000001/1000003 place no wreck at the battlefield name markers. Needs a period screenshot of the 0.70 world map at a battlefield, or a wreck model to make. Until then the markers keep the 0.70 anchor ring 4000256, now labelled with the 0.70 battlefield name.
- **Visible city guards (Soldier96 2026-12-18 GUARD-01; rc8 tester again).** Placed in rc10 with estimates (docs/pvp.md "City guards at the suburb gates"): two Guards beside each walk-in gate from a city or dock into its suburb and two Soldiers further out on the road, idle-walking round their posts; they set on Pink/Red captains and enemies of the nation in sight, arrest instead of killing, and attacking one turns the name pink. Evidence: the 2007 FAQ "notorious ... attacked by NPC and put into prison" and the 0.70 namelist ranks (IDName00004994 Guard, 00004995 Constable, 00004996 Soldier, 00004997 Imperial Guard, 00011055/00011057 Intern/Picked Guarder) and guard weapon (00004999); no 0.70 scene places a guard, so posts, level 80, 40,000 HP, sight 16 m, shot reach 10 m and patrols are [estimate]; the models by region (3201047 / Africa 3205009 / Asia 3205127) with the musket follow the BBO-Wiki portraits and photos [BBO]. Still open: period screenshots or videos of guards at a 0.70 city gate to replace the estimates; guards inside the cities (done 2026-12-21: the BBO town posts stand, docs/research/town-guards.md); "Praying" as a common skill that lowers notoriety has no 0.70 or 2007 source yet (0.70 has Confess / Resipiscence at the priest).
- **Profession Quest chain pace (2026-12-18, Discord "insta level 14").** The Newbie Guide placeholders are fixed (docs/research/bbo-wiki-crossref-quests.md section 10; tutorial now ends at vocation level 8 instead of 19). The Birth of New Hero / Profession Quest chain 740-766 is 0.70 data (NewTask.idres -B lines, [high]) and pays about one vocation level per step, ending at level 21 after 750-764. Slowing it further would deviate from 0.70: a design decision for the owner, not a data fix.
- **Crete Bandit Camp monsters (Soldier96 2026-12-18 WORLD-02).** The 0.70 EB030501 scene lists no monsters (it is the Crete Pirates' own camp, with Babarosa II and Mellace); only the 7 Black Widows of a quest go-to link stand there. Adding pirates needs a period source that the camp was guarded; Crete Inland was raised to 43 pirates instead.
- **Find NPC in colonies (find-npc audit 2026-12-18).** Find NPC lists and walks to NPCs of city groups. A colony's stages (1701-1704 xxx002/xxx004) have no walk route from the colony's first stage in the atlas (the stages are reached by the colony's own stage exits as its quests open them), and the Colony 2 stage 4 Guild Manager 20650 stands at 202.6, 301.0, off that stage's walk grid. Missing: how the 0.70 colony stages connect (which exit opens when) and where 20650 should stand; needs the 0.70 colony flow traced before Find NPC can route there.
- **High Seas contact radius (Soldier96 2026-12-18 SEA-05).** `SeaCombat.OceanContactRadius` = 3 world-map units is an estimate: no 0.70 file or period source gives the distance at which a world-map encounter becomes a battle. Replace it if a source turns up.
- **Shop icons left open (Soldier96 2026-12-18 ICON-01).** Grappling Hook (4 tiers) and Wood Ram: their BBO-Wiki shop crops match no 0.70 icon well (verdict "check" in `research-070/items/shop_icon_audit_070.csv`). Five worn articles have an untinted BBO shop icon that differs from the model audit's (docs/research/item-model-audit.md, "Shop icons"). Needs a clean capture of those shelves, or a decision on the worn rows.
- **Hair under hats, character packs.** Native stock faces take their 0.70 cut-down head under a hat (client ActorFactory.HatCut, 2026-12-19). Character packs have no hat-hair meshes in their manifest, only `hatOffset` (lifts the native hat onto the pack's hair; two packs have [0,0,0]); a per-pack "hair under hat" mesh regex would be needed to do the same there.
- **"Bots running naked" (Cod rc8, owner rc10 Bordeaux screenshot): fixed 2026-12-21.** The creation table (data/game/creation.json) also lists 3401003 / 3402003, the 0.70 dock workers' shorts (torso, arms and feet on the skin texture hand.bmp), and the population drew a man's body at random from it: about a third of the bot men were bare-chested under their garments, and the ones without a bought garment (new crowd and PvP bots at low level) ran around naked. Those two are now flagged `Bare` and never given (CreationData.DressedBodies / BodyFor); bots already on one are put into their starter clothes when the population loads. BotClothesTests measures bare skin on the model (chest and feet on hand*.bmp) for the whole wardrobe, every creation role and every kind of bot including the town crowd; the OpenVCO client draws a body it cannot find in the starter clothes and logs it.
- **Hand-made placeholder medicines NEW_004 to NEW_008** have neither a BBO shop crop nor a 0.70 counterpart: their icons (191117, 191122, 191121, 191214, 191221) are unverified.
- **Mayan Grave Robber portrait (Soldier96 2026-12-18 NPC-01).** Model 3324246 (black and gold armour) has no portrait in 0.70 or BBO and no look-alike monster icon; its target frame stays empty. Needs a period capture or a picture to make.
- **Crete pirate models (NPC-01).** No 0.70 table names the Crete pirates' models. They now wear the unused red-shirted 0.70 fighters 3205066/3205069/3205070 and the captain 3205180 [estimate]; replace them if a period screenshot of the Crete pirates turns up.

- **City Official investment (0.70 feature, not modelled).** The 0.70 Official menus (npc_menu gnnpc008 / npc01108; NpcTxt00000263/264/266/267/269) offer "Investment" in local businesses or local defense: raises Amity with that country and lowers the player's tax rate in that city. Build the 0.70 version (amounts, Amity per silver, tax floor, decay from period sources, else marked estimates); bots on fixed trade routes invest in their home ports. Exclude BBO's later shares/voting/dividend texts (NpcTxt00000918-925, BBO only). Decided 2026-12-17: deferred to the release after rc8.

## Open from the Soldier96 2026-12-18 report (ships & items lane)

- **ITEM-01 ground items (missing data).** Soldier96 asks that a droppable item dragged out of the bag lands at the character's feet as a pickable ground item, and that a non-droppable one is refused with a message. Today dragging out asks to destroy the item. Not built because three things are missing: (1) which 0.70 model or effect shows an item lying on the ground (no ground-item model found in the 0.70 client data); (2) which items 0.70 lets you drop (items.json has no droppable/no-trade flag; quest items and bound rewards need a rule); (3) how long a dropped item stays and whether only the dropper may pick it up at first. Needs a 0.70 source (client data, Almanac or period screenshots/video) before building.
- **Ammunition sell-back price [server estimate].** Ammunition sells back only at a shipyard, at SellBackPercent of its price (the same share as other goods). No 0.70 source for the ammunition price was found; replace it if one turns up.

## rc8 tester (Cod) world lane: what the research says

- **Bellwether "should be about twice a pheasant, goat or fox": no change.** Almanac 1.09 monsters.csv #141 Bellwether L10
  atk 9 def 2 dodge 10 exp 504 against #140 Goat L10 atk 9 def 2 exp 504: the same strength but for accuracy. Ours: Goat L10
  HP 40, Bellwether L10 HP 50 (17173 2005, RU forum), Pheasant and Red Fox L1. The data contradicts the claim.
- **Guns "a bit more range": changed how close the gunner walks, not the reach.** 0.70 gives no base range, only Longer Shot
  Range "+1 to +5 meters" (Suspend.ini WORK_USKILL_SCZY); the server reach stays 12 m (14 against players) [no source]. A
  gunner used to stop at 70 % of it (8.4 m), so shots looked short; now 1.5 m inside the reach (3 m against a moving
  player), bots at 10.5 m (ClientSession.AutoAttack ApproachStop, Fighting.ShotReach).
- **Land guns use ammunition bought at the blacksmith: no change.** The 0.70 namelist has only "Water Gun Bullets" (an event
  item) and "Ammunition" (the shipyard's cannon shot); equipment_rules.csv "personal_gun_ammo: none found";
  REPORT_ITEMS "no personal ammo (cannonballs in 6-slot ship ammo column)". A WikiHouse blacksmith list shows an
  "Ammunition / 1 Silver" row with no description: not enough against the client data.
- **Alt shows every name tab: done (BBO; no 0.70 evidence).** 0.70 hotkey.ini / Suspend.ini bind Alt only with X, T and
  1-5. A view-only aid, harmless: client WorldLabels. The plates follow the owner's BBO shots: player ribbon about 0.9 the
  old size with the name yellow and a thin bar with "now/max"; NPCs and monsters a rimmed white name over the same bar; sea
  NPCs hull / sail / sailor bars with counts (name only with Alt or the mouse). The bar art is 0.70's own target-window
  bars (part003, control.ini [Other_00000249_Other_00000453HP] and the sea set). The profession line stays on the hovered
  or selected player only (a tester request, not 0.70). BBO's nation / guild emblem left of the name is not drawn: the
  server sends no nation, and the 0.70 shields are not tied to a property.
- **Walk to the corpse before the loot: done (no 0.70 evidence; harmless).** A kill further than LootReach (3.5 m)
  [estimate] keeps its spoils back while the killer walks over; a new fight or a click elsewhere shows them at once
  (ClientSession.Spoils TickLootWalk).
- **Trade goods above the player's level in red: done.** The 0.70 market (dlgBourse) colours tax and cabin prices, not
  the goods; the item grid's DrawDisable red square is 0.70's "cannot use" marker and suspend_goods.ini [Other_00001053]
  carries "Purchasing Skill Level insufficient, cannot Purchase the Goods!", so the shelf marks goods above the Trade stunt
  (US_TRADE) level with it (client ItemUsability.GoodsAboveTrade).
