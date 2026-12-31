# BBO-Wiki cross-reference: merchants, prices, NPCs, world (2026-12-17)

Domain: NPC shop stock and prices, gatherables at the merchants, trade-goods panels, NPC positions and models, cities / map
data / monster spawns, ship rebuild and figurehead previews. Evidence: the BBO-Wiki notebook
(sibling folder `../BBO-Wiki`, read-only), its live world survey of the Bounty Bay Online English server (2026-12-15..17: 88 city
and port zones, 11,530 shop slot readings, 344 trade-goods slots, 549 rebuild previews, 90 figurehead previews, 417 NPC
positions with photos) and its 0.70-client tables (places, comparison).

Era rule: 0.70 client data > 2007-09 English sources > BBO. BBO is used where 0.70 has nothing, or where BBO visibly kept
the 0.70 value. Every changed value names its source in the generated data (`ShopSources`, `Source`, summary.json notes).

## Condensed evidence (committed)

`tools/analysis/bbo_wiki_survey.py` reads the notebook database read-only and writes, under
`data/game/research-070/bbo-live/` (names, numbers and OCR text only; no screenshots or game assets):

| Table | Rows | What |
|---|---:|---|
| shop_survey.csv | 9,545 | zone, NPC, tab, item, unit price, readings, runs (every page of every tab) |
| market_survey.csv | 270 | port trader goods: item, Buy Price, Price (OCR got prices for only some slots) |
| rebuild_survey.csv | 471 | Shipyard Boss rebuild previews: branch, ship, silver, ship tooltip |
| figurehead_survey.csv | 43 | figurehead upgrade previews: figurehead, silver, tooltip |

## 1. Merchant stock

Method (`Generator.BboSurvey070`): each surveyed shop is matched to our NPC (zone + role; BBO "Item Seller" = our Items
Store, "Weaponsmith" = Weapon Store; BBO "Amsterdam/Bordeaux Port" = our Amsterdam/Bordeaux City, where 0.70 keeps those
NPCs). Item names are matched OCR-tolerantly ("Pig lron", "Level1Timber", "Yessel") to the 0.70 namelist, and only 0.70
server articles are taken. The survey only **adds**: nothing from the 0.70 / period lists is removed; articles the survey
did not see are listed per NPC in `research070.json` `BboSurvey.Shops[].NotSeen`.

Result: 82 generated shops compared, **1,153 shelf entries added** (202 distinct articles), plus the three hand-made Athens
shops (`data/game/npcs.json`: Blacksmith +37, Alchemist +13, Tailor +16). Typical additions:

| Role | Added (0.70 articles BBO shows at every such NPC) |
|---|---|
| Blacksmith / Weapon Store (32) | Pig Iron .. Pure Silver (7 smelted metals), Level 1-7 Timber, Level 1-10 Mould, the four Inferior gathering tools; regional High-level tools and weapon drawings |
| Tailor / Items Store (37-40) | Level 1-7 Cloth, Inferior and High-Level Sewing Kit, the city's regional outfit set and its drawings (Tycoon in Oslo, Magnate in Lisbon, ...) |
| Alchemist / Items Store | Inferior and High-level Vessel; at Athens and Seville the twelve alchemy recipes |

Not taken over (listed in `NotTaken`): 575 names with no 0.70 server article (BBO-era stock: Level 1-9 clothing patterns
and hat plans, Crystal Vessel, Melting Activator, Timber Agglutinant, Black/Green/White/Yellow Dye, Paint, Fresh
Meat/Fruit/Vegetable, Weaving Tool, Rebirth Book, No-weight Potion (item mall), Water Gun Bullets, gem drawings); all
"(Old)" armour sets (BBO renamed its older sets; the one 0.70 namesake, Female Silver Helmet ZZB001314, is a different item:
0.70 price 301,000 vs BBO 12,442); the nine telescopes (added since, owner 2026-12-25); Level 10 clothing
pattern (only the top tier of BBO's ladder is a 0.70 article); Pet Merchant stock (no 0.70 shop NPC of that role);
shipyard tabs (ship arms: BBO sells Forging/Light/Medium/Heavy/Thunder (buckshot, dartling) cannons, our 0.70 yards sell
Cannon, Rams, Hooks: left to `Generator.ShipArms`, see section 5).

Shops the survey saw that we could not match (no 0.70 NPC of that role there): Blacksmiths at Cruz, Seward, Salinas, San
Diego, San Francisco, Magellan Supply Station; Alchemists at San Diego, San Francisco; Muscat Item Seller; Tortue Item
Seller (we have two Items Stores there); BBO-only towns Jamestown and New Amsterdam.

Extras we sell that BBO does not show (kept: period / 0.70 sources): Low-level / Secondary / High-level Medic Kit
(BBO "Small/Medium/Big Medicine Kit" are not 0.70 names), Vessel at the Items Stores, Moulds at Tailors (0.70 makingitem.ini
sewing recipes use the moulds), Cannon / Ram / Hook ladders at the yards.

### Prices

0.70 base prices stay for everything except the gatherables (section 2). BBO's NPC prices for crafting materials are a later
inflation: Level n Mould 2,500 x 2^(n-1) (0.70: 100 .. 460), Level n Cloth 2,000 x n (0.70: 12 .. 220), drawings 10 silver
(0.70: 100 .. 675,000). Equipment prices BBO shows for 0.70 articles match 0.70 where checked (tools 17,000 / 70,000).

## 2. Gatherables at the merchants again (user decision 2026-12-17)

Undone: the 2026-12-13 rule "no NPC shop sells a gatherable" (`8329954`). The removal had taken the Beirut smith's 7
metals + 7 timbers and Pig Iron / Level 1 Timber at the Athens smith and its copies (a Weapon Store and 9 colony smiths).

Now: every smith sells the 7 smelted metals and 7 timbers BBO shows (hand Athens Blacksmith and its copies via
data/game/npcs.json; the surveyed generated smiths via the survey pass). Their NPC price is the **BBO live price**, kept
apart from the 0.70 base price (new `ShopPrice` in items.json Goods; server `GameData.ShopPriceOf`):

| Article | 0.70 base (buy-back 50 %) | Bot cap (2 x base) | Merchant (BBO live) |
|---|---:|---:|---:|
| Pig Iron | 90 (45) | 180 | 2,000 |
| Pure Iron | 100 (50) | 200 | 4,000 |
| Bronze | 140 (70) | 280 | 6,000 |
| Brass | 180 (90) | 360 | 8,000 |
| Copper | 220 (110) | 440 | 10,000 |
| Green Silver | 260 (130) | 520 | 12,000 |
| Pure Silver | 300 (150) | 600 | 14,000 |
| Level 1-7 Timber | 60 .. 260 | 120 .. 520 | 2,000 .. 14,000 |

Source of the merchant prices: shop_survey.csv, every surveyed smith (18-23 readings each, all identical). Pig Iron and
Level 1 Timber are hand-made goods: their ShopPrice is in data/game/items.json. The Shipyard Boss's "shipbuilding materials"
menu (data/game/ships.json Supplies) charges the same 2,000 (user decision 2026-12-17: the yard matches the smith). The
first rebuild bought entirely at the yard now costs 500 + 2 x 2,000 + 2 x 2,000 = 8,500 silver (the Level 1 Mast and Helm
it also asked for then are no longer part of a rebuild, and since rc10 no yard sells them); with the timber and metal bought from gatherers at the auction house (about 100-180 each) it stays
about 1,100-1,500. Bots buy auction lots cheaper than the yard first (`ActivitySimulator.BuyShipMaterials`), gather and
process what the next rebuild lacks, and save the rest (`ShipReserve`); playing bots weigh the yard's real price
(`WorldAtlas.ShopPriceOf`). Pace (PopulationTests.Long_run_progression_report, 96 bots, 30 simulated days): 98 rebuilds,
94 bots on a level 1 ship and 2 on level 2, against 97 (95 / 1) with the old 60 / 90 yard prices: the first rebuild
comes as before, since the bots' silver (median about 15,000-33,000 on day 1) covers it and gatherers supply cheaper
timber and metal. Level 2 waited in both runs for 10 Level 2 Timber + 10 Pure Iron (no shop sells them, few lots).

Self-made ship materials (user decision 2026-12-17: "they can all learn the skill and gather the materials themselves"):
a captain whose next rebuild is in reach except for timber and metal he cannot buy now (no shop, no lots, or more silver
than he has) learns Lumber and/or Mining, trains them at the districts, saws and smelts the logs and ore himself and
rebuilds (`ActivitySimulator.ShipSkillsWanted`, gather weight +1.5 [server choice]; gatherers and crafters always, two in
three of the others by seed; buying wins whenever the silver covers it). Materials stored in the warehouse count and are
taken at the yard. Level 2 takes Lumber 11 (level 2 logs) and Mining 11 (Pure Iron; its Iron Ore was grade 3 until 2026-12-25, now grade 2): about two to four
weeks of play for a trader who has neither skill (BotShipRebuildTests: rebuilt on day 16 in one run). Playing bots do the
same: `ShipRebuildBehaviour` notes the missing timber / metal (`Ship.Needs`), `GatherBehaviour` learns the skill and
works the districts, `CraftBehaviour` smelts / saws from the bag and keeps the product.

30-day run (96 bots), ship levels at day 30: before 94 x level 1, 2 x level 2; after 92 x level 1, 4 x level 2, with 7
more ready to rebuild in Genoa and 25 lacking only Pure Iron (its ore was the long pole then: counted one grade too high until 2026-12-25). No bot reached level 3 in 30
days in either run (level 3 also needs Structure / Military 20 and Level 3 Timber + Bronze). Level 4 Cloth is a sewing product that is also a fishing
salvage yield: it keeps its 0.70 price like the rest of the cloth ladder.

Bot pricing checked: `MarketPricing.Cap` for a gatherable is min(2 x base, merchant price - 1), so bots ask, bid and the
market price stays between the NPC buy-back (50 % of base) and the cap, always under the merchant. The abstract bots do not
count the merchant's gatherables as cheap shop articles (`PopulationWorld.ShopItems` leaves gatherables out), so their
crafting still buys from the gatherers at the auction house; the market drive and gatherer supply are unchanged
(`GatherableSupplyTests`).

## 3. Trade-goods panels (port traders)

The surveyed trader panels (about 45 ports) list the same goods as our gamefaqs-vken85 (2007) lists, OCR noise aside, except:

| Port | Ours (GameFAQs 2007) | BBO | Decision |
|---|---|---|---|
| Amsterdam | Canvas, Mirror, Carvings, Velvet, Pilose Antler, Pure White Lotus | Cabinet, Olive Oil, Rose Oil, Vegetables, Wood Carving, Pilose Antler | kept (period source, user decision 2026-12-17); BBO shows Amsterdam and Stockholm **swapped** |
| Stockholm | Vegetables, Olive Oil, Cabinet, Rose Oil, Wood Carving, Pilose Antler | Canvas, Carvings, Mirror, Pure White Lotus, Velvet, Pilose Antler | same |
| Beirut | Date, Granulated Sugar, Beer, Porcelain | + Jewelry, Tomato | **added 2026-12-25**: the 2007 list has both ("Jewellery", "Tomatoes"); we had missed them because of the spelling |
| Genoa | Pear, Dye, Cotton Fabric, Leather, Tulip | + Jewelry | **added 2026-12-25**: in the 2007 list ("Jewellery") |
| Edo / Nagasaki | ... | + Kimono (Edo + Lichee) | kept |
| Malacca / Sri Lanka | ... | + Lichee, Marijuana / + Lichee | Marijuana **added 2026-12-25** in Malacca: in the 2007 list ("Mariuana") |
| Seoul | ... | + Kimchi | **added 2026-12-25**: in the 2007 list ("Kimichi", 142) |

Prices: where the OCR read a slot, BBO's Buy Price equals our local price (Banana 26, Salt 93-98, Date 28) or is within
the market drift (Beef 122-133 vs 162 in London). No changes. Tax: the survey did not read the tax column (all blank).

## 4. NPC positions and models

`npc_positions.csv` (417 visits: Ctrl+P pin and the surveyor's spot beside the NPC) matched 215 of our NPCs: 166 within
2 m of the pin, 24 within 5 m. The 25 further off were NPCs whose position was a guess near the scene spawn (quest
givers, Colonial Ministers: moved to their 0.70 world pins by the quests agent's `Generator.QuestGivers070`) and five
service NPCs placed at the building icon of the town map: they now stand at their 0.70 map2 world pin
(`Generator.ServicePins070`): Las Palmas Port Docker (28 m), Tripoli City Guild Manager (12 m), Genoa City Guild Manager
(7.5 m), Cruz Docker (5.5 m), Dakar Dock Ares Warrior Alliance Master (5.4 m). 492 of the 509 such NPCs were already within
3 m. The 201 unmatched visits are BBO-only NPCs (event and exchange NPCs, Point Card / voucher NPCs: cash-shop, not
imported) or zones 0.70 does not have (Bordeaux/Amsterdam Port, taverns the survey named differently).

Models: the survey's dialogue screenshots show each NPC's portrait, which is its model id. Done in
[bbo-wiki-crossref-npc-models.md](bbo-wiki-crossref-npc-models.md).

## 5. Ship rebuilds and figureheads

Rebuild silver per tier (rebuild_survey.csv, all ports agree):

| Tier | Ours | BBO live | Decision |
|---:|---:|---:|---|
| 1-9 | 500, 10,000, 45,000, 150,000, 350,000, 720,000, 1,250,000, 2,000,000, 3,000,000 | same | unchanged (2007 guides = BBO) |
| 10 | 45,000,000 | 4,500,000 | **kept** (user decision 2026-12-17): the 2007 sources disagree (Tristan 4,500,000; VKen85 / Fandom 45,000,000) and AGENTS.md says take the harder value; BBO supports 4,500,000 (pattern 3M -> 4.5M -> 50M).  |
| 11 | 60,000,000 [server guess] | 50,000,000 | **changed to 50,000,000** [bbo-live] |
| 12 | 90,000,000 [server guess] | 50,000,000 | **changed to 50,000,000** [bbo-live] |

Levels per port (compared 2026-12-27 with ships.json / shipyards.json Rebuilds.Cities; a few level 7 ships have no level in the
survey and were read by name). All surveyed ports agree but for these known differences, **kept** as they are (coordinator
2026-12-27):

| Port | Ours | BBO live |
|---|---|---|
| Ulleung | 10 | 7-10 |
| Cruz, New Amsterdam | none (New Amsterdam has no shipyard here) | 11-13 |
| Genoa | 2-5 | only level 13 ships in the survey |
| Havana, Lisbon, San Francisco, Zhigu | up to our level 12 at most | also levels 13, 14, 15, 16 (BBO-only ships) |

Algiers, Seville, Tortue, Beijing, Jejudo, Seward and San Diego are not in the survey.

BBO-only ships (Poseidon Interceptor, Apollo Escort Ship, Ares' Battleship 75,000,000; 7-Seas Cruiser, Changyuan, Weiyuan,
Robert Lee, Grant, Raging Boreas) are not 0.70 and not imported. The rebuild tooltips (hull, sail, sailors, cannons, load
per ship) are in rebuild_survey.csv for a later stat check against ships.json Classes. Figurehead previews show the same
Navigation Star figurehead and upgrade cost 0 at every yard (the character had no figurehead to upgrade): no data to compare.

## 6. Cities, map data, monster spawns

`comparison.csv` pairs 1,501 BBO and 0.70 world pins: 1,444 are identical, 57 differ (BBO rebuilt Quanzhou Port and moved
some exits and sea marks by a few units). The generator reads the 0.70 pins, so BBO's moves are not taken over. `enemy_stats.csv` has 3 creatures (Hedgehog, Pheasant, ...) with hit counts only:
too little to check spawns or HP (BBO HP is 2 x 0.70 anyway). No changes.

## Open items

- NPC models: done in bbo-wiki-crossref-npc-models.md (portraits as model keys).
- Ship stats per tier from the rebuild tooltips vs ships.json Classes: done in bbo-wiki-crossref-ships.md.
- Pet Merchant (BBO: 222 articles, mostly pets and pet food not in 0.70 as server articles).
