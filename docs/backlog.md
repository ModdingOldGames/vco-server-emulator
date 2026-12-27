# Backlog

Planned work that is decided but not yet scheduled into a build.

## The version after bundle-5

1. **City Official investment (0.70 feature, not modelled).** The 0.70 Official menus (npc_menu gnnpc008 / npc01108; NpcTxt00000263/264/266/267/269) offer "Investment" in local businesses or local defense: raises Amity with that country and lowers the player's tax rate in that city. Build the 0.70 version (amounts, Amity per silver, tax floor, decay from period sources, else marked estimates); bots on fixed trade routes invest in their home ports. Exclude BBO's later shares/voting/dividend texts (NpcTxt00000918-925, BBO only). Owner, 2026-12-26: moved up to the top of this version (on 2026-12-17 it was put off until after rc8). Decided the same day: investment raises amity up to 60. In work by a61c014ea0c25589f on a branch of its own, not for bundle-5.
2. **Prison life: rats and a dice game (idea of Soldier96 and the owner, 2026-12-26).** Something to do while a captain sits in prison. Decided by the owner the same day: the dice are played for silver only, never for prison time; teeth: yes. In work by a61c014ea0c25589f on a branch of its own, not for bundle-5.
3. **A livelier sea arena (owner, 2026-12-26).** Buoys, spectator ships, sounds, battle music, and the arena nearer to the temples. In work by a53c15766e2428d4e on `sea-arena-look`, not for bundle-5.
4. **Fish shoals one can see (2026-12-26).** In every offshore water, clickable: the ship sails there and casts by itself. Fishing must not get slower, and bots and the Harvest script keep working. With a5207a9cff634cdae, not for bundle-5.
5. **Wreck loot (owner's yes to SEA-11, 2026-12-26).** A wreck stays where the ship went down, for 3 minutes and only for the sinker and his group; one click or the Pick Up toggle sails there and takes everything, and what does not fit stays in it. Silver, reputation, experience and the quest kill come at once. Bots and auto battle pick it up by themselves, and a short warning comes before a wreck with goods goes under. A player who stays near may lose nothing compared with today. With a5207a9cff634cdae on `wreck-loot`, not for bundle-5.
6. **Saving without stopping the world (2026-12-27, first of all).** The server writes the characters while it holds the game's lock, so a slow disk stops everybody; most likely a Windows restore point did so for 13 seconds. Plan, crash rule for articles on the ground and tests: docs/design/saving.md.
7. **"Vegetables is all the rage" (seen 2026-12-27).** The fashion news puts "is" behind every ware; plural wares need "are".
8. **Quint's Guard Captain drops "Advanced Hide" (seen 2026-12-27).** He is a man; his spoils should fit.

## Founding a guild with bots (branch guild-founding)

- **Bots sign for a new guild (Soldier96 2026-12-27, done).** The four supporters had to belong to no guild, but most bots of total
  level 25 or more (nine in ten from level 50) serve a guild of bots, so a captain with four bots was turned away with a sentence that didn't say why. A bot whose
  guild has only bots in it now signs as a witness and stays there; bots without a guild join the new one at once. The refusal says how
  many supporters are missing and names who is bound to another guild. *For the release notes:* "You can found a guild with four bots in
  your team again: bots of a bots' guild sign as witnesses, bots without a guild join yours at once. Thanks to Soldier96."

## Bundle-5: ships in port

- **The own ship at anchor wears her fittings (Soldier96 2026-12-26, done).** The fleet view (ClientSession.Fleet.cs FleetShipDetails), from
  which the client builds the ship at anchor and the ship window's picture, carried neither the figurehead nor the armour; the ship at sea
  did. The ship at anchor was also built only when the place loaded. *For the release notes:* "Your ship at anchor in port and her picture
  in the ship window show her figurehead and armour, as at sea, and change as soon as you refit, paint or rebuild her. Reported by Soldier96."

## Bundle-5: people who looked like somebody else

- **Women who were men and men who were women (Soldier96 2026-12-26, done on `npc-looks-1226`).** Nina of Seville, Alse's lover, had a
  man's model, portrait and voice. 25 guessed models are replaced (data/game/npc-looks.csv, docs/npc-names.md), 8 of them by what BBO shows;
  the veiled tavern keepers of eight Ottoman and Arab towns have women's names. *For the release notes, thanks to Soldier96:* "Nina of
  Seville is a woman at last, in looks, portrait and voice, and so are Mila, Katty, Grandma Li and others; Cervantes, Priest Spike and
  a few more are men again."

## Next release (after rc8)

- **Date, Linen and Ivory in server messages.** The server writes a sentence in English with the name in it, and the translator looks the name up by the word. "Date" is also the day of a letter, Linen and Ivory are people as well, so a German captain can read "Datum" where "Dattel" is meant ("You buy 3 x Date."). The trader's window looks these names up by goods number (goods.json, "<key>.name"); the messages would need the number inside the text, at about 200 places that call NameOf or ItemLabel, taken out again for each receiver.
- **"Gold" in system lines.** About a dozen server lines speak of gold ("You sent {0} gold to {1}.", trade offers, renaming a ship) while the currency is silver everywhere else; Turkish, French, Spanish and Chinese follow them in part. One sweep over the English lines and all tables.
- **Battlefield shipwreck props on the world map (Soldier96 2026-12-18 BATTLEFIELD-01).** Asked for: a shipwreck at each battlefield marker on the world map. Missing: a 0.70 source. ini/objects has no ship-hull wreck, only the cargo wrecks 4000198 / 4000276 (沉船货物 "Goods in Wreck", already the salvage drifters), and the 0.70 world maps 1000001/1000003 place no wreck at the battlefield name markers. Needs a period screenshot of the 0.70 world map at a battlefield, or a wreck model to make. Until then the markers keep the 0.70 anchor ring 4000256, now labelled with the 0.70 battlefield name.
- **Visible city guards (Soldier96 2026-12-18 GUARD-01; rc8 tester again).** Placed in rc10 with estimates (docs/pvp.md "City guards at the suburb gates"): two Guards beside each walk-in gate from a city or dock into its suburb and two Soldiers further out on the road, idle-walking round their posts; they set on Pink/Red captains and enemies of the nation in sight, arrest instead of killing, and attacking one turns the name pink. Evidence: the 2007 FAQ "notorious ... attacked by NPC and put into prison" and the 0.70 namelist ranks (IDName00004994 Guard, 00004995 Constable, 00004996 Soldier, 00004997 Imperial Guard, 00011055/00011057 Intern/Picked Guarder) and guard weapon (00004999); no 0.70 scene places a guard, so posts, level 80, 40,000 HP, sight 16 m, shot reach 10 m and patrols are [estimate]; the models by region (3201047 / Africa 3205009 / Asia 3205127) with the musket follow the BBO-Wiki portraits and photos [BBO]. Still open: period screenshots or videos of guards at a 0.70 city gate to replace the estimates; guards inside the cities (done 2026-12-21: the BBO town posts stand, docs/research/town-guards.md); "Praying" as a common skill that lowers notoriety has no 0.70 or 2007 source yet (0.70 has Confess / Resipiscence at the priest).
- **Profession Quest chain pace (2026-12-18, Discord "insta level 14").** The Newbie Guide placeholders are fixed (docs/research/bbo-wiki-crossref-quests.md section 10; tutorial now ends at vocation level 8 instead of 19). The Birth of New Hero / Profession Quest chain 740-766 is 0.70 data (NewTask.idres -B lines, [high]) and pays about one vocation level per step, ending at level 21 after 750-764. Slowing it further would deviate from 0.70: a design decision for the owner, not a data fix.
- **Crete Bandit Camp monsters (Soldier96 2026-12-18 WORLD-02).** The 0.70 EB030501 scene lists no monsters (it is the Crete Pirates' own camp, with Babarosa II and Mellace); only the 7 Black Widows of a quest go-to link stand there. Adding pirates needs a period source that the camp was guarded; Crete Inland was raised to 43 pirates instead.
- **Find NPC in colonies (find-npc audit 2026-12-18).** Find NPC lists and walks to NPCs of city groups. A colony's stages (1701-1704 xxx002/xxx004) have no walk route from the colony's first stage in the atlas (the stages are reached by the colony's own stage exits as its quests open them), and the Colony 2 stage 4 Guild Manager 20650 stands at 202.6, 301.0, off that stage's walk grid. Missing: how the 0.70 colony stages connect (which exit opens when) and where 20650 should stand; needs the 0.70 colony flow traced before Find NPC can route there.
- **High Seas contact radius (Soldier96 2026-12-18 SEA-05).** `SeaCombat.OceanContactRadius` = 3 world-map units is an estimate: no 0.70 file or period source gives the distance at which a world-map encounter becomes a battle. Replace it if a source turns up.
- **Shop icons left open (Soldier96 2026-12-18 ICON-01).** Grappling Hook (4 tiers) and Wood Ram: their BBO-Wiki shop crops match no 0.70 icon well (verdict "check" in `research-070/items/shop_icon_audit_070.csv`). Five worn articles have an untinted BBO shop icon that differs from the model audit's (docs/research/item-model-audit.md, "Shop icons"). Needs a clean capture of those shelves, or a decision on the worn rows.
- **Hair under hats, character packs.** Native stock faces take their 0.70 cut-down head under a hat (client ActorFactory.HatCut, 2026-12-19). Character packs have no hat-hair meshes in their manifest, only `hatOffset` (lifts the native hat onto the pack's hair; two packs have [0,0,0]); a per-pack "hair under hat" mesh regex would be needed to do the same there.
- **"Bots running naked" (Cod rc8, owner rc10 Bordeaux screenshot): fixed 2026-12-21.** The creation table (data/game/creation.json) also lists 3401003 / 3402003, the 0.70 dock workers' shorts (torso, arms and feet on the skin texture hand.bmp), and the population drew a man's body at random from it: about a third of the bot men were bare-chested under their garments, and the ones without a bought garment (new crowd and PvP bots at low level) ran around naked. Those two are now flagged `Bare` and never given (CreationData.DressedBodies / BodyFor); bots already on one are put into their starter clothes when the population loads. BotClothesTests measures bare skin on the model (chest and feet on hand*.bmp) for the whole wardrobe, every creation role and every kind of bot including the town crowd; the OpenVCO client draws a body it cannot find in the starter clothes and logs it.
- **Medicines NEW_004 to NEW_008, Abrader, ten Anchors, seven ores:** not seen on the BBO server; their pictures are our choice from the 0.70 set (data/game/item-pictures.json "Articles", class `chosen`). Replace them when the server shows one.
- **Crete pirate models (NPC-01).** No 0.70 table names the Crete pirates' models. They now wear the unused red-shirted 0.70 fighters 3205066/3205069/3205070 and the captain 3205180 [estimate]; replace them if a period screenshot of the Crete pirates turns up.

- **Ultimate and Perfect storm (2026-12-24).** Only the Wild storm is built (docs/audit-discoveries-sea.md 5a). 0.70 names two stronger ones (IDName00000331 / 332), scenes 1900004 and 1900005 share the storm sea, and a 2005 player report gives their damage (52pk 2005-01-13 [low]). For later ship levels.

## Next release (after rc11)

- **Launcher changes: take the whole branch `launcher-wording` along by hand.** The launcher, docs/launcher.md and the public
  README exist only in the publication client repository; the branch is local there, on top of the public rc12 (800515d5).
  Start the next release's client from it; a sync from master does not bring it. So far: 6e209498 the new wording, 5e09592b
  windows that grow with the scaling of Windows, 097069be the second folder field no longer covers its Browse button.
- **Pictures still shared (2026-12-25).** 17 articles still show the medal 140817 (Sarira, Odd Looking Stone, Richard, Talisman, Heart-shaped Chocolate, the lovers' dresses, our own story articles OVR/OVS and a few event articles): nothing in 0.70 fits and the BBO server has not shown them. Wood Ram, Golden Compasses and the Exploration card are settled by the BBO server's numbers.

- **Proposal, not built: sea mines by port, as the cannons now are (SHOP-02 follow-up).** Every shipyard's item tab sells the mines of its two top tiers (ClientSession.Shipyard.cs ShipPartsSoldHere, by ShipyardPort.MaxTier), so the shelf follows our region tiers, not a period list. The cannons now go by the ports the sources name (CannonDefinition.Ports). For mines no 2007 or Almanac list of ports has been found yet; before building, a source per series is needed, or the owner keeps the tier rule. Open: whether the grade-1 mine should then be sold everywhere, as the grade-1 Cannon is.
- **Test order: InstanceEntryTests after RoomTests in one process, fixed.** RoomTests starts a server with a rooms folder of its own; its doors stayed in the one list of scene links of the process, so the portal test met a door to an unknown instance. `SceneLinks` keeps a list for each set of rooms now. A server alone in its process was never affected.
- **Weights of quest goods, for later.** A line "Cargo: may be delivered in several trips" for the 188 cargo orders; weight 0 for trophies and vouchers (128 tasks ask for more than 90 loads of them); light articles of their own for goods that also drop or are gathered (Wool, Hide, Lizard Tail, Coffee, Reishi ...), with a conversion of what players carry.
- **Closed 2026-12-25: hulls of the nine level 7-9 ship types (SHIP-12).** They were estimates until the BBO server's shipyard offers were recorded (page 28, sessions 812-819, BBO-DeepResearch export/shipyard-models): six were right; Destroyer 2011036, Heavy Freighter 2011021 and Armed Fast Raiding Ship 2011003 were swapped in a ring and are corrected in ShipHullMigration step 1, which was never released (no save had been through it).
- **Not in our game: BBO's level 13-16 ships (SHIP-12 follow-up, note only).** The same offers list nine later ships: Apollo Escort Ship (CM0422, 2011072), Ares' Battleship (CM0421, 2011073), Poseidon Interceptor (CM0423, 2011071), Raging Boreas Class-Battleship (CM0431, 2011079), 7-Seas Cruiser (CM0430, 2011078), Grant Battelship (CM0446, 2011084), Robert Lee Freedom Assault Ship (CM0447, 2011085), Weiyuan Armor Ship (CM0448, 2011087), Changyuan Assault Ship (CM0449, 2011086). No Merchant ship above level 12 was offered. 0.70 has neither their hulls nor levels above 12.
- **Proposal, not built: NPC traffic hulls by BBO (SHIP-12 follow-up).** BBO's trade, convoy and patrol ships (Coral, Jade, Agate, Pearl, Diamond, Ruby, Sapphire, Gold, Freedom Patroling, Glory Frigate, Arbitral Cruiser) were seen on models 20111NN (research.sqlite sightings ship_npc), which neither install has as a model folder; what they stand for (hull NN with another texture?) is open. Ours stay as data/game/ship-looks.json chose them.
- **Grappling Hook pictures: settled 2026-12-25.** The BBO server sends 130401 to 130405 for grades 1 to 5 and 190576 to 190578 for 6 to 8; grades 9 and 10 follow with 190579 and 190580. 190581 on belong to the Mechanical Hook.
- **HD texture maker: new upscaler, done for the next version** (merged locally into the publication client's `main`, not published). The 2022 upscaler hangs or fails on an RTX 5090. The generator now tries a tiny picture first (45 s at most), counts a batch as hung after 2 minutes without a report, and then uses Lanczos on the CPU. On Windows it uses our own build with ncnn 20261020 (Installer/Upscaler/build.py in that repository). Measured on 2026-12-24 on the RTX 5090: 142 real textures in 127 s, average difference to the old upscaler's pictures at most 0.31 of 255. Still open:
  - Linux and macOS still have the 2022 program. Linux needs a machine or build service with gcc and CMake, macOS one with Xcode, CMake and MoltenVK; build.py has to be extended first.
  - Not tested on older NVIDIA cards or on any AMD card.
  - The new textures have not been seen in the game yet.
  - A complete installer with the new program has not been tested yet.

- **Starter clothes as an item: built on 2026-12-24 (player ghost35, approved by the owner; not in rc12).** The look every
  character starts in (Login.ini [Role0..3]: 3401001 / 3401002, 3402001 / 3402002) is an article now (OVR321 European,
  OVR322 Arabian; `Data/StarterClothes.cs`, `research-070/reborn-clothes.json`). New characters wear it, older ones get it
  once (`CharacterRecord.HasStarterClothes`), and any tailor sells it for 100 silver; no shop pays for it. Undressed, men
  show 0.70's shorts (3401003 / 3402003) and women its strap top and short skirt (3401004 / 3402004; owner 2026-12-24).
  Bots, NPCs, town crowd and sailors never get the article and stay dressed (BotClothesTests). Known limit: a save opened
  by an older server loses the article (that server does not know it) but the character is drawn dressed there.

- **Both hook cells of the ship window: grappling hook and thrower fitted at once (player ghost35, rc11; proposal only,
  the owner decides whether it is built; not rc12).** rc12 explains the second hook cell (OTHER2, ship equipment view 10
  slot 7) with a tooltip: the server stores one hook or thrower per character (`Character.ShipHook`, `HookSlot` 6) and
  fills nothing in slot 7. Sources for what slot 7 was in 0.70:
  - 0.70 client `ini/window/interface_main.ini`: the layout comments name OTHER3 "hook (the only one)", OTHER2 "hook" and
    OTHER1 "fishing net" (in Chinese).
  - 0.70 client `ini/window/suspend/data/Suspend.ini`, the hover text of the auxiliary cells: ship auxiliaries such as a
    fishing net, a mine or a grappling hook go there, only one article of each type.
  - 17173 guide hhsj.17173.com/guide/06.htm (`research-070/items/equipment_rules.csv` equipment_slots): three auxiliary
    cells (grapple, mine, tools).
  - The 0.70 wiki files hooks and throwers together as boarding parts (`research-070/vcwiki/pages_read.csv`, "Ship
    parts/Boarding").
  - The research holds no BBO evidence either way.

  Reading: slot 6 holds the one grappling hook, and slot 7 a second article of the same family (a thrower or a mechanical
  hook) fitted at the same time. That fits the sources but none says it outright.

  What it would take:
  - **Save format:** a second fitted article and its wear (`ShipHookWear`) need new fields. Old saves load unchanged.
    Open question: does a thrower saved today in slot 6 stay there or move to slot 7 on the first login?
  - **Grappling stunt:** today a thrower in slot 6 throws instead of grappling (`GrappleStunt` / `FittedThrower`).
    With both fitted, Grappling grapples, and the thrower needs its own sea-bar action (new client UI) or a route stunt.
  - **Bots:** their sea combat rotation (`BotCombatSkills`) has to learn the second action.
  - **Wear and repair:** two articles wear and are repaired.
  - **Balance:** in sea PvP a captain can slow or burn a target and then board it in the same fight, which is a real gain
    in power. NPC ships are unaffected.
  - **Tests:** fitting, wear, repair, the stunt choice, bots, and an rc11 save with a hook and with a thrower.

## Open from the Soldier96 2026-12-18 report (ships & items lane)

- **ITEM-01 ground items: built (branch ground-items, 2026-12-24; docs/ground-items.md).** The models were in the 0.70 files after all; the times and limits are ours.
- **Ship goods overboard (idea, not built).** Goods thrown off the ship could float as a crate for 5 minutes, and anyone could fish them out. Today they are destroyed.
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
- **70803 "Sweatproof Cotton Cloth" (2026-12-25).** 300 Cotton Fabric is ours: 17173 has 300 cotton goods under a title that matches only weakly. Kept until a better source turns up.
- **Merchant Guild games and journeys (2026-12-24).** Tasks not offered because the server lacks what their 0.70 text is about (data/game/quest-hidden.csv): the guessing games 75402 "Number Guessing" (four digits in eight tries, "A" for right place, "B" for right digit) and 75702 "Guess the Number" (one digit, three tries, told higher or lower); the journeys 75701 "Princess sick" (Beijing, tavern, scholar, a choice at the end) and 75703 "Zen Practice" (three masters, the last in Japan); 75603 "Merchant's Test" (one of every trade good within two months, paid by how many come); 75803 "World's Top Merchant" (ten virtue beads, each the reward of another task). Simplified and offered: 74303 (Morioka Murakami's order without the trip to Edo), 74703 (the Love Ordeal on any day instead of the 20th and Valentine's Day), 73304 (the first of its four deliveries), 74403 (all three tests at once), 72203 (no time limit). The time limits the texts name are not kept in any guild task.

## Player reports looked at and closed (2026-12-25)

- **Rings do not wear out: stays so (owner's decision 2026-12-25).** BBO's rings carry 5000 durability and lose it; ours have none.
- **The beginner's gun does not wear: as in 0.70.** Guns lose durability only since the Atlantis expansion (fan wiki [medium]); BBO's do
  (one gun seen 5000 -> 3686).
- **Five Linen for one Cloth: as in 0.70** (makingitem.ini and the original client's window).
- **Ore on the beach of Crete: as in 2008** (IGG thread 27038, April 2008: Crete beach, ore of level 3-5).
- **Purchase list of the own booth and the Eloquence outfits' booth places (2026-12-25, owner's yes):** built. The ten outfits add
  1 to 10 places for selling and as many for buying while worn (Almanac 1.09 says only "Booth Slots"; 0.70 has a tooltip line for
  each side, so both). 18 places in all, as the 0.70 window. Only players sell to a purchase list, bots do not. A booth is not
  saved: articles stay in the bag, a restart loses only the list.
- **Bots buy at a player's booth:** built (StallVisits: up to 1.25 times the fair price, 6 purchases an hour).

## Monster names and trophies still mixed up (land, 2026-12-25)

The wrong and missing trophies and the two mummies are put right (docs/research/bbo-deep/land.md, "Fixes and calculations"). Left:

- **Polearm / Scimitar Golum.** 刀兵 (scimitar) is 303 / 60 / 192 / 98 in the 2005 table, with the weapon class 刀, and on the Snail site;
  ours calls that row Polearm Golum, as the English lists do. Not swapped: the two Chinese pages carry the developer's own table and are no
  two witnesses, and there are no BBO figures and no player's test. One measured Golum would settle it. The three Barbarians have one
  Chinese name; the order cannot be settled.
- Not open: trophy and leather rates, attack speed and poison stay as they are (owner's decision 2026-12-25, land.md). The 2005 table gives
  every monster one discovery article at 5 % (gaps3_land_monster_hp, 发现物/5%/1-1).
- **Fuller wilds, what is left** (content-sources.md "Fuller dungeons and suburbs", 2026-12-26): other open land and Taiwan.
- **Asian Tiger and Guardian Firewolf in Jejudo** (Almanac 1.09) are left out for now (owner, 2026-12-26): the tiger has no values in any
  source, and our Firewolf stands in the Beijing Mausoleum by another one.
- **Fox Spirits that guard treasures** (3, table model3205055) drop hides and no nail. The Rhinoceros drops two articles called Rhinoceros
  Horn: its trophy and the trade good IDName_Tw0129, which has no other source.
- **The Armoured and the Great Sea Serpent** (1020, 1022) drop their name article instead of the trophy, which the authenticator accepts; task
  65501 wants 1020 itself.
- **The proof roll reads only a task's list, not its single article** (`Requires`, not `Item`), so tasks for one kind of trophy
  (63701 Wolf Tooth, 63304 Sicily Island) do not get the 35 %.

## Idea for later: trade and patrol ships at their captains' real strength (2026-12-25)

Today every nation's ship (trade, convoy, patrol, frigate, Tortuga merchants) has the strength of a rank 1 pirate, so that a
beginner can take a trader, and its captain drops level 1 command weapon drawings. The Snail captain pages (2008) give the
captains levels 3 to 12, the pirate captains' hit points of the same rank and the drawings of that level. Doing only the
drawings was tried and held (branch captain-drawings-1225): a simulated captain earns far too much from ships this weak.

| Captain level | Pirate hunting, silver an hour | Drawings now | Coral trader (level 3) | Agate trader (level 5) | Level 10 patrol |
|---|---|---|---|---|---|
| 1 and 8 | 2,157 | about 1,800 | 98,000 | 437,000 | 62,000 (1 fight in 30 won) |
| 38 | 42,811 | about 2,150 | 113,000 | 545,000 | 2.6 million |
| 120 | 135,679 | about 2,170 | 113,000 | 545,000 | 2.7 million |

30 simulated duels a ship and level, 3 minutes to find each ship, shops pay 50 %; lost amity and arrests not counted. If it is
built: the ships take their captain's rank, beginners need other easy targets, and the drawings' shop price is checked first.

## Night smugglers and the shop price of command weapon drawings (2026-12-25)

A smuggler's captain drops a drawing of his rank 15 % of the time, and shops pay half its price (975 silver at level 1, 900,000 at
level 10). Measured on 2026-12-25: the next smuggler comes within 14 to 74 seconds. So shops pay 975 for every level now, and bots
value one at 1,950 at most (docs/market-prices.md, rule 5). The table shows the prices before that.

Silver an hour from the drawings, simulated (200 duels a rank, 3 minutes to find each ship, best water for the level; night is 11 of
24 minutes; hunting figures calculated as in docs/design/bounty-boards.md):

| Captain level | While it is night | Averaged over day and night | Pirate hunting | Land hunting |
|---|---|---|---|---|
| 20 | 3,100 | 1,400 | 14,200 | 24,800 |
| 40 | 44,000 | 20,000 | 42,800 | 82,700 |
| 60 | 322,000 | 148,000 | 57,200 | 169,400 |
| 80 | 502,000 | 230,000 | 71,800 | 322,700 |
| 120 | 698,000 | 320,000 | 135,700 | 1,075,000 |

With 1 minute to find a ship it is about 2.5 times as much, with 10 minutes about a third.
## The version after the big one

- **Prices of gathered goods (done on `fish-prices-1226`, owner's decision 2026-12-26).** Eleven fish, crops and Cold Iron, and the two
  hawsers of Sisal Hemp, had placeholder prices (`Generator.DecidedPrices.cs`; value ledger). *For the release notes:* "Merchants
  pay less for Anchovy, Cod, Herring, Mackerel, Electric Ray, Sturgeon, Cold Iron, Thymus, Sisal Hemp, Holy light leaves, Chamomile and
  the Level 7 and 8 Hawsers. Their old prices were placeholders, far above similar goods. Rewards of tasks stay the same."
- **Workshop window (built on `crafting-window-1226`, owner's decision 2026-12-26).** *For the release notes:* "New Workshop window for all six
  crafts: every recipe in one list with a search and a mark for what you can make now, the chance, EXP and time of each piece, where to get a
  missing material, and one, ten or as many pieces as your bag allows. The work goes on while the window is closed. The rules of crafting are
  unchanged, and the small Compose window stays under 'Classic talk and shop windows'. Thanks to Lorântes for the suggestion."
- **Pictures of crafted sails and hawsers (done).** Every level has its own numbered 0.70 picture now: Sails the canvas row 190202-190211,
  Hawsers the ropes 190212-190221, as the Anchors have had 190222-190231 already. Ours: BBO has not shown any of these articles so far, and
  its number counts as soon as it does. *For the release notes:* "Crafted sails and hawsers show the number of their level in their picture."
- **Prison term of 8 hours at most (done on `soldier-items-1226`, 2026-12-26).** 120 minutes x murders squared stays, the cap is ours
  (`PvpRules.PrisonMinutesMax`). *For the release notes:* "A prison term is never longer than 8 hours of play. Whoever sits longer
  comes down to 8 hours at the next login."
- **High-Level Female Warrior Armor (done on `warrior-armor-1226`, 2026-12-26).** *For the release notes:* "The High-Level Female Warrior
  Armor can be worn now, like the male one. Pieces you already own come along; a pile becomes single pieces." It was a bare task article
  of the Labour quests, which kept its row of crafting_products_070.csv from being read. `EquipRulesTests` compares all male and female
  cuts, their values too. *For the release notes:* "The High-Level Female Paladin Armor and the High-Level Male Warrior Lord Armor are now
  as strong as the other cut (defence, dodge, durability, price); pieces you own improve by themselves." Defence 110 to 125 and 140 to 160,
  dodge 40 and 45 (none before), durability 1890 to 2520, list price 1.3 to 2.6 and 2.34 to 3.6 million. A found one still brings a tenth of
  the normal piece. *No item data at all, not built:* IDName00000726, IDName_ZB003302, ZZB001482, ZZB001216.
- **Found high-level gear at a tenth (done on `found-gear-1226`, owner's decision 2026-12-26).** *For the release notes:* "Shops now pay about a
  tenth of the normal piece's price for high-level weapons and clothes that you find, as such finds brought far too much silver.
  For beginners' pieces it is more. The tooltip names the price. What you already own, what you buy and what players
  make keeps its price, and the pieces drop as often as before."
- **Secondary Healing Potion (open, 2026-12-26).** Four Thymus make one at 60 %, and merchants pay 1,250 for it. A grower of Thymus who
  brews it still earns about 80,000 silver an hour (calculated, not measured); its price of 2,500 was not looked at yet.
- **Secondary Antidote from Alchemy (done on `buy-by-name-1226`, 2026-12-26).** `IDName00003657` cures poison like its twin. *For the
  release notes:* "The Secondary Antidote that Alchemy makes cures poison now. It did nothing before."
- **Buying and selling by name (done on `buy-by-name-1226`, 2026-12-26).** The window asks about the article that was clicked, and the
  server refuses when another one lies in that place. *For the release notes:* "A late answer from a shop can no longer replace the
  question on your screen, and a shop or stall never sells or takes another article than the one you clicked."
- **Company ships (done on `company-ships`, owner's decision 2026-12-26).** Five grades for each company, at the shipwright of its head hall
  (`docs/design/company-ships-protocol.md`, `data/game/company-ships.json`; guide "Company ships"). Prices are a starting point. *For the
  release notes:* "Company ships: from rank 2 on, the shipwright in your company's house in London, Lisbon or Genoa builds you a ship of the
  company, with its sails and colours. Five grades grow with your rank. She is as strong as a normal ship of her level, takes one of your
  eight places and levels like any other. The Captain's Handbook has the prices."
- **Weapon poisons (decided by the owner, 2026-12-26; branch `weapon-poison`).** Low-level, Secondary and High-Level Poison on the worn
  weapon: a little damage over time on monsters. Our own values.
- **Attack, Dodge, Defense and Accuracy Shortbread, and the celebration fireworks (open, 2026-12-26).** Event articles without a use. No
  source gives a value for the shortbread; the fireworks would be for show only.
- **Home network switch (declined by the owner, 2026-12-26).** A setting that opens a game to other computers at home was offered. The
  game stays single player only.

- **More idle movement with a weapon in hand (idea, 2026-12-26).** Soldier96 finds the armed standing pose stiff (ANIM-04). 0.70 has one standing
  clip for each stance, so more movement would be our own addition. Not in work.
- **Ambience for the other places.** Owner, 2026-12-25: "I like the ideas of city ambience sounds - I think other zones need it too (open sea,
  sea battle scenes, dungeons, suburbs etc.) - I want that in the next version tho". Plan: docs/design/ambience.md; nothing is built. First the
  open sea and the ship's deck, then caves and tombs, then suburbs and islands without sounds. Open for the owner: an own slider "Surroundings", and the list of CC0 recordings.
- **Letters of players in Turkish and Chinese (in work on `system-texts-1225`, 2026-12-25).** Found while checking the searches of 0.2.0;
  the same in rc12.
  - *Limits.* Chat, stall signs, letters and the names of pets, guilds, fleets and ships were limited in bytes: Chinese got a third of
    the length, and a cut inside a letter could spoil the whole line. Now they count letters and cut between them.
  - *A stall's purchase list* knew an article only by its English name; now also by the name the player reads.
  - *The Electronic Book* did not find chapters by their translated names and showed about 100 of its 265 titles in English or half
    translated. Now it searches the names and pages as they are shown, and every title has a translation (not checked by native speakers).

- **Soldier96's pack of 26 December, night (done on `soldier-night-1226`).** *For the release notes, thanks to Soldier96:*
  - "The navy hats with Bombardment Evading protect your ship now: enemy cannons hit it less often. Until now they made your own guns miss."
  - "Articles with a skill say in their tooltip what the skill does, with numbers, and whether it works by itself or is used from the skill bar."
  - "Cave and maze doors look like ordinary gates again. The light with the turning ribbons marks only the entrance to an instance of your own."
  - "A field that withers is told in one line per crop, with the number."
  - "43 creatures look as the Voyage Log shows them: black bears are black, tigers striped, white and spotted, and each bat, lizard, frog, spider and sea serpent has its own colours. The Skeleton Swordsman and three other skeletons carry their weapons. Tamed animals follow."
  - "Bot team mates land with their captain, however far astern they sailed, and one left behind in a fight comes after you."

- **Bots' faces and pet gear (done on `soldier-faces-pets-1226`).** *For the release notes, thanks to Soldier96:*
  - "Every bot has a face and a hair colour of his own and keeps them. Bots of an existing world change once; your own characters stay as they are."
  - "Pet gear says what it gives: the tooltip names the bonus and the pet level, and the pet window shows the gear's part in green. The bonus always counted; nothing said so."
  - *Open:* pet gear for pet level 50 and higher and all Good and Worn grades are neither sold nor dropped anywhere. They need a source (drops of the matching monsters, or crafting).
  - "A bot's name fits: Anna is a woman and Henrik a man, about half and half. White hair is rare, and the hosted bots no longer all wear the same dress. Bots of an existing world change once, with their gear in the right cut."
- **Masts and helms (done on `ship-parts-1226`).** Decided by the owner on 2026-12-26 after Soldier96 asked what they are for. *For the release notes, thanks to Soldier96:*
  - "The masts and helms of Ship-building have a use: a shipwright fits a mast (+3 % sail health) and a helm (+3 % rate of turn) of your ship's level, free of charge, in port. They last until her next rebuild and are never needed for one."
  - Our own rule: no 0.70 source says what the finished parts were for. Price: twice the materials, before that a piece cost less than its timber and metal.
  - "The Level 9 Mast and Helm need Ship-building 81, between level 8 (71) and level 10 (91). The original list says 11, a typo."
- **The six ports of the New World are six ports (2026-12-27, done on `fix-newworld-ports`, for 0.3.1).** They share scene group 1603, and
  every lookup by group found Cruz. Ports are now looked up by scene first (`GameplayData.PortOf`, `ShipyardOf`, `SamePort`; `Scenes` in
  economy.json and shipyards.json). A ship left there is still saved with the port "Cruz", so that an older program finds her, and with
  her real port in `Berth`. Still by group: the bots that play as clients (OpenVCO.Bots, WorldAtlas.PortOf). *For the release notes:*
  "The six ports of the New World are six ports again. The game took them all for Cruz: no shipyard could rebuild a ship to level 11 or
  12, and all six had one dock and one market. Ships already docked there can be fetched in any of the six."
  Known fault for the same release text: "Known fault: the trade route window and its autopilot still treat the six ports of the New World
  as one, so a route can lead to the wrong one of them. Auto Navigate (Ctrl+N) finds the right port."
- **Profession outfits in shops, as an option (done on `outfit-vendors-1226`, owner's decision 2026-12-26).** Off by default; docs/outfit-vendors.md.
  *For the release notes, thanks to Soldier96:* "New option in the launcher: 'Profession outfits in shops'. It is off unless you choose
  it. Switched on, merchants in fourteen cities sell the outfits of the five professions for silver, at a high price, and other
  captains buy them too. Outfits you own stay yours when you switch it off again."
- **Profession outfits ask for their profession (done on `outfit-professions-1226`, owner's decision 2026-12-26).** docs/outfit-professions.md.
  *For the release notes, thanks to Lorântes:* "Outfits and hats of the five professions can now only be put on by their own
  profession; the tooltip says which one, in red when it is not yours. Quests offer you your own profession's piece. What you
  wear stays on until you take it off, and Verne in Athens exchanges the pieces of other professions in your bag for your own,
  free, once."
