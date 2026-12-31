# Market prices (OpenVCO addition)

Not in 0.70. Voyage Century Online 0.70 had stalls, buy stalls and an auction house, but no price history: players asked
around in chat. OpenVCO records every completed trade, keeps a market price per article that follows supply and demand,
lets the bots price their wares from it, and shows it in the **Market Prices** window and at the bottom of every item tip.
Numbers marked **[estimate]** are OpenVCO choices with no 0.70 source; **[server rule]** values come from the server's
own rules files.

Code: `src/VoyageCentury.Core/Economy/MarketLedger.cs` (trades, prices, chart), `MarketPricing.cs` (NPC prices, the hard
rules per article), `src/OpenVCO.Bots/Knowledge/MarketPriceRules.cs` (the rules and bot personalities, shared with the
headless bots), `src/VoyageCentury.Core/Population/MarketParticipants.cs` (what the bots want),
`ActivitySimulator.Market.cs` (market drive), `Commands/Commands/MarketCommands.cs` (protocol). Client:
`Assets/OpenVCO/Runtime/UI/Panels/MarketPricesPanel.cs`, `UI/MarketQuotes.cs`. Tests:
`tests/OpenVCO.Integration.Tests/MarketPricesTests.cs`.

## 1. What is recorded

Every completed trade, by players and bots alike:

| Kind | Where | Recorded in |
|---|---|---|
| `Stall` | a buyer takes wares from a player's (or full bot's) stall / booth | `ClientSession.BuyFromStall`, `SellFromStallTo` |
| `BuyStall` | a seller fills a buy stall's want | `ClientSession.SellToStall` |
| `Auction` | an auction lot is bought (players, abstract bots) | `Systems070Directory.Sell` |

Each trade keeps time, article, amount, unit price, scene (0 = auction house), seller, buyer and whether each side is a bot.
At most 3000 raw trades are kept (the "latest trades" list). The chart history is aggregated per article: hourly buckets for
48 hours, then 6-hour buckets, kept 31 days [server]. A bucket holds trades, pieces, silver, low, high and the sell / buy
offer samples taken in it. Everything is saved to `market.json` next to `systems070.json` with the systems save
(`Systems070Directory.Save` / `Flush`): the text is made under the world lock with the characters', the file written after the
lock is free, in the same save list.

Trade goods (item type 14, the cargo bought from and sold to port traders) are left out everywhere: they cannot change
hands between players, so `MarketLedger.Record` ignores them, the update tick skips them, the window's search does not
suggest them, bots do not plan gathering or crafting around their market price, and the client's item tips show no market
price line for them (`MarketQuotes.KeyOf`). A ledger saved before this rule loses its trade-goods entries on load.

The market's clock is the population's simulation clock when a population runs (so a sped-up population fills the
chart), otherwise real time.

## 2. Market price: supply and demand

Every 10 minutes [server] the market updates each article that is offered, traded in the last 24 hours, wanted by the bots,
or still off its reference value:

- **reference R** = the article's base price (the server's price table; default 10).
- **supply S** = pieces on offer: auction lots plus open stalls' wares.
- **demand D** = pieces the online abstract bots want (sampled, scaled to all online bots, `MarketParticipants`) + pieces
  wanted by open buy stalls + half the pieces sold in the last 24 hours.
- **target** = R x ((D + K) / (S + K)) ^ 0.4, K = 20 pieces, bounded to 0.35 R .. 3 R **[estimate]**; with 3 or more trades
  in 24 hours it is blended 75 / 25 with their average price.
- the target is made lawful (section 4), then the market price moves toward it with a 6-hour smoothing time **[estimate]**
  (it closes about 63 % of the gap in 6 hours, so it does not jump).

The chart samples the mean of the 3 cheapest sell offers and the best buy offer (else the bots' average bid) every update.

## 3. Bot pricing: personalities

Each bot has a trader kind from its seed (a quarter each) and its own roll 0..1:

| Kind | Fresh ask (x market) | Undercut per 6 h unsold | Bid (x market) | Market drive |
|---|---|---|---|---|
| Greedy | 1.10 - 1.25 | 2 % | 0.95 | 1.0 |
| Cautious | 1.00 - 1.08 | 3 % | 0.90 | 0 (never chases) |
| Quick seller | 0.88 - 0.96 | 6 % | 1.15 | 0.6 |
| Balanced | 0.95 - 1.10 | 4 % | 1.05 | 0.4 |

All **[estimate]**. A bot short of silver (under 2,000) asks 6 % less. An unsold lot is undercut for every 6 hours it waits,
at most 40 % in all; the market update re-prices the bots' lots (only ever down). So the asks spread around the market price
and drift down while nobody buys.

## 4. Hard rules

1. **No provisions.** Bots never sell voyage provisions at stalls or the auction house: GoodsType `Provision` (the
   Provisions article IDName00004590) and `Ammunition` (cannon balls). Applies to the abstract bots (auction, materials),
   the full bots' stalls and unloading, and GM-opened bot stalls.
2. **NPC floor.** A bot never sells below what an NPC shop pays for the article (base price x `SellBackPercent` 50 %
   [server rule]): it would rather sell to the merchant. However long a lot waits and however low the market goes.
3. **Convenience premium cap.** For an article an NPC shop sells, a bot asks at most the shop's price + **20 %
   [estimate]** (the premium a buyer pays for not walking to the merchant; asked for 15-25 %). Bots buying from stalls or
   the auction never pay more than that for a shop article either. The market price itself is held under the cap.
4. Articles no NPC shop sells (crafted gear, rare materials, treasure) have no cap: they are priced purely by supply and
   demand around their reference value. A bot still does not pay more than twice the market price (or 1.25 R) for one
   **[estimate]**, so an absurd lot does not sell to bots.

If the cap and the floor ever cross, the floor wins.

5. **Drawings no shop sells** (spoils of captains and bosses, quest rewards). A bot pays no more for one than a shop does, or
   1,950 silver when that is more, at booths or the auction. For the 40 command weapon drawings a shop pays 975 whatever
   the level (`EconomyRules.CommandDrawingSellBack`), so bots pay 1,950 at most; for the others it is half the base price. A
   bot that has one to sell asks the full price, so nobody can buy one cheaply from a bot. Players trade them with each
   other at any price.
6. **Articles made cheaply of shop goods** (`GameData.ShopMadeCaps`, `ShopMadePrices`: a merchant pays the materials and a
   wage for one). A bot pays at most what a merchant pays for a self-made piece, at booths and at the auction, also when a
   shop sells the article; a crafted bonus adds nothing to that. A bot that has one to sell asks at least the full list
   price. So bots get these articles from shops, not from each other. Craft orders on the bounty boards go by the list price
   for the amount and pay what a merchant pays.

## 5. Market drive (prices feed back into what bots do)

Profit-driven bots (by market drive above) estimate silver per hour of what they can produce: gathering at the nodes their
skills and tools work (attempts per hour x success chance x the price of the best yields, a fifth less away from home) and
crafting the recipes they know or can buy the drawing of (successes per hour x product price, less materials at shop or
market prices, failures losing their share), at market prices (less the 5 % auction cut) and at reference prices. A bot looks
at 8 random candidates, expects 15 % less for every bot already producing an article, adds +-20 % noise, and commits to
the best one when it pays at least 1.3 x its usual profit and 60 silver per hour **[estimates]**. The commitment lasts 2-6
hours; it switches early only for 1.5 x more. While committed, the Gather / Craft weight in its choice of work rises
(drive x 0.5..3 by how much better than usual), the gathering planner and the crafting planner aim at the article, and with
10 or more pieces in its bag it goes to the auction house and lists them first. Cautious bots never chase. `Population.MarketDrive`
(default on) switches it off.

## 6. Window, tooltips and protocol

- **Button:** the minimap frame's auto-path slot (0.70 hud.xml dlgMap 138,27, whose `autopath_*` art is not in the 0.70
  install) holds a market button drawn in code: a brass rim, a dark face and a rising gold chart; normal, mouse-in and
  pressed pictures. Tooltip "Market Prices".
- **Window:** search box with suggestions; market price, sales in 24 h, pieces on offer / wanted, lowest sell offer,
  highest buy offer, NPC shop selling and buy-back prices, the bots' price cap; a chart for 24 hours / 7 days / 30 days
  (average traded price line, low-high band, sell and buy offer lines, NPC prices dashed, volume bars; the point under the
  mouse is read out); open offers and latest trades. Refreshes every 30 s.
- **Tooltips:** every item cell's tip (bag, warehouse / bank, ship cabin, booth / stall, auction lots, shop, trade, loot,
  equipment, outfits, recipes; the hook is `ItemSlot`, so new item cells get it too) ends with "Market price: 1,234" or "(no recent trades)". The client caches quotes for 60 s, asks for the
  missing ones in one batch shortly after the hover and redraws the open tip when the answer comes. Control Panel, GAME
  FUNCTIONS, "Market price in tooltips" (openvco.json `MarketPriceInTooltips`, default Yes) hides the line.
- **Protocol:** client words `MarketPrices Item|Search|Quote` (0x10), replies `MarketPrices`, `MarketItems`,
  `MarketQuote` (0x1b scripts); see docs/protocol.md section 10 "Market prices". Like the other OpenVCO additions they are
  text verbs, so no new message id is used.

Mail parcels and quest rewards show no item tips in the client yet, so they have no market line either.

## 6a. Item quality: crafted bonus and wear

One copy of an article can be worth more or less than a plain new one. What 0.70 gives a copy of its own (code:
`Economy/ItemQuality.cs`, `MarketLedger.ValueOf`):

- **Crafted bonus** (`ItemStack.Bonus`): every piece made has at least one extra point, and a crafter above the recipe's level may roll more, on the product's main stat,
  attack (AddAT) on weapons, defence (AddDF) on clothes and hats; the crafting result reads "Fine work: attack +N"
  (ClientSession.Crafting, rules.json `Economy.FineWork`: chance and most possible grow with the lead over the recipe, at most 15 % of the piece's own value). Bots that craft gear roll the
  same bonus (`ItemQuality.RollCraftBonus`).
- **Wear** (`ItemStack.Wear`, `MaxLoss`): durability used up or lost for good to repairs.
- **Not in 0.70:** no workmanship grades or name prefixes on crafted copies (the result names only the bonus), no gems or
  enchantments, no per-copy refine level. Refined, "(Ordinary)" and "(Superior)" articles are separate catalogue articles,
  each with its own market price and chart, not grades of one article.

**Value of a copy** = market price of the article x bonus factor x condition factor:

| Part | Rule | Source |
|---|---|---|
| bonus factor | ((stat + bonus) / stat) ^ k, k = 1.6 for attack, 1.8 for defence (stat = the catalogue AddAT / AddDF) | **derived**: 0.70 NPC prices grow as AddAT ^ 1.61 within each weapon kind (259 weapons, kinds 5-8, novice / officer / quest copies left out) and as AddDF ^ 1.82 for clothes and hats (328 articles); e.g. Cutlass AT 4 1,300, High-level Cutlass AT 6 2,600 |
| bonus cap | the bonus adds at most +100 % | estimate |
| learning | each sale of a bonus copy moves the article's QualityRatio a fifth of the way to (observed premium / estimated premium), bounded 0.25..2; the bonus part is scaled by it | server rule |
| condition factor | 0.5 + 0.5 x durability left / catalogue DFGMax (a broken copy is worth half; 0.70 shops pay the same for any copy, so no source) | estimate |

Example (Cutlass, AT 4, market price 1,300): +1 attack +558 (1,858), +2 attack +1,187 (2,487), +3 or more +1,300 (the cap,
2,600), worn to half -325 (975).

**Bots:** a bot selling a bonus or worn copy asks its usual (lawful) ask for the plain article times the copy's value
factor: the convenience premium cap binds the base part only, the bonus has its own cap (+100 %), and the NPC buy-back
floor still holds (`MarketPriceRules.WithQuality`). A bot buying pays at most its bid for the plain article times the
factor; at a player's stall a copy is judged at its value and the premium cap is checked on price / factor; at the
auction house a lot's stat counts its bonus when a bot looks for better gear. Bots wear and list the very copy (bonus kept).

**Ledger and chart:** a trade of a bonus or worn copy is recorded against the article at its plain-copy price (price /
factor), with the price paid and the quality words beside it, so the chart shows the base price; the latest trades list
shows what it sold for and why. The ask samples count a bonus lot's ask / factor too. The window shows a quality premium
note under the chart (+1 / +2 / +3 / +5 and worn to half, and how many sales taught it).

**Tooltip:** a plain item keeps "Market price: 1,300"; a bonus or worn copy shows "Market price: 1,300 + 1,187 (Fine work,
+2 attack) = 2,487" or "Market price: 1,300 - 325 (worn 50 %) = 975". The client sends the copy as its tip shows it
(attack / defence with the bonus, its own DFG / DFGMax), the server works out the rest.

**Bonuses now survive trading:** stall sales, buy-stall fills, auction lots (listed, bought, withdrawn, expired back by
parcel), player trade, mail parcels and warehouse withdrawals of gear keep the copy's bonus and wear. Before, those paths
rebuilt a plain article.

## 7. Simulation results (MarketPricesTests, 2026-12-12)

Population of 60 bots (seed 4242, up to 20 days' head start), a quarter given Lumber 5 and an axe, 30 simulated days.
Reference values: Level 1 log 20, Impure Mineral 30, Sardine 40, Olive 26 (a shop article: cap 31).

| Day | Level 1 log | on offer | producers | Impure Mineral | Sardine | Olive |
|---|---|---|---|---|---|---|
| 1-3 | 10.0-10.2 | 1,141 | 0 | 15.2-15.6 | 40.0 | 30.5-30.9 |
| 4 (shock from day 3) | 18.3 | 691 | 0 | 16.1 | 36.5 | 30.8 |
| 5 | 33.8 | 91 | 3 | 15.3 | 30.1 | 30.9 |
| 6 | 48.0 | 0 | 4 | 15.7 | 29.2 | 31.0 |
| 7-12 | 59.8-60.0 | 0 | 3, then 0 | 15.6-15.9 | 29.2 | 30.7-31.0 |
| 13 (shock over) | 35.7 | 0 | 0 | 15.6 | 29.2 | 30.8 |
| 14-30 | 33.7-38.0 | 0 | 0-1 | 15.4-16.7 | 29.2 | 30.7-31.0 |

What it shows:

- **Glut.** Gatherers list everything they do not use, so common raw materials sit on the NPC floor (log 10 = half of 20,
  Impure Mineral 15 = half of 30) while more than a thousand pieces wait. No bot sells under the floor.
- **Shock.** The buyer drained 1,150 logs in under three days; the price climbed with a 6-hour lag to the 3 x reference
  bound (60). Three to four lumberjacks committed to logs within a day of the rise ("market focus").
- **Producers fade, price eases.** Chopping raises the lumberjacks past Lumber 10, where Level 2 logs become their best
  yield, so they turn to Level 2 timber (several committed to crafting it) and only a quarter of their felling still gives
  Level 1 logs, which crafters use up. After the shock the price fell from 60 to about 35 (1.75 x reference) and stays
  there: with nothing on offer and the crafters' steady want, scarcity holds it up. That is the model working as intended
  (a scarce article keeps a premium), not a return to the old glut.
- **Shop article.** Olive (shop price 26) never passes the 31 cap however much demand there is.
- In the separate demand test (stub population) 300 Violets wanted with none offered lift the price from 45 to 135 in two
  days; 400 Cloves on offer with nobody wanting them bring it from 45 to 22 (its floor) within a day.

**Full bags (2026-12-22).** A bot used to unload only a heavy bag. Single odd finds took all 18 slots of a light one and he
gathered and crafted nothing more. He now also unloads with 2 free slots or fewer, until 6 are free: odd finds are sold, stored
where no shop buys them, or thrown away; pets, tools of his trades, medicine, treasure pieces and quest articles stay. He
fetches ship materials back only as far as he can carry them, and waits an hour (six with a bag of kept articles only)
before the next trip. The 30-day price spike, 60 bots, mean of 8 runs each (lowest-highest):

| | Before | After |
|---|---|---|
| Bots with at most 2 free slots on day 30 | 27 (21-31) | 8.5 (5-13) |
| Trips to unload, most by one bot | 678 (539-1,088) | 362 (339-396) |
| Articles gathered | 65,300 (53,400-72,900) | 69,800 (62,200-76,500) |
| Articles crafted | 7,800 (6,600-8,700) | 14,800 (14,000-16,100) |
| Trades recorded | 369 (306-482) | 536 (462-622) |
| Market supply: gatherables | 4,030 (2,860-5,380) | 3,160 (2,690-3,920) |
| Market supply: everything else | 4,600 (4,000-5,240) | 5,080 (4,450-5,880) |
| Gatherables' price / reference | 0.86 (0.82-0.90) | 0.89 (0.88-0.95) |
| Level 1 log, last week | 36.6 (29.5-38.8) | 34.1 (29.9-36.8) |

Bots craft about twice as much and use up more of the raw goods themselves. (Gathered, crafted and trips count from each
bot's creation, up to 20 days before day 1.)

**Overfull bags (2026-12-24).** Bots logged off in the middle of a hunt with a bag past the run load, and kept it until their
next session: nine in ten overloaded bots were offline. A bot past the run load now makes one trip to unload before it logs off.
Articles of event quests count as quest articles only while the event is on; before, bots kept up to 48 Anchovies all year for
the July fishing contest. In 12 runs of three days with 24 bots, looked at every hour from the second day, the overloaded
share fell from 4.4 % to 0.2 % (614 and 29 of 13,824).

## 8. Gatherables: bots supply them, merchants sell them dear (OpenVCO design, revised 2026-12-17)

In 0.70 the smiths sold ore and timber (Pig Iron, Level 1 Timber; the BBO live survey shows every smith selling Pig Iron ..
Pure Silver and Level 1-7 Timber). From 2026-12-13 to 2026-12-17 OpenVCO took them off every shelf (bot economy only). The
user changed his mind: **the merchants that sold them sell them again, at the high BBO live NPC price, so the gathering
bots can still undercut the merchant profitably.** NPCs still **buy** all gatherables at the usual buy-back price.

- **Gatherable** (`MarketPricing.Gatherables`): every yield of a gathering node (`resources.json`: ore, logs, fish, plants,
  salvage) plus every product of a gathering skill's own recipe (Mining smelts Pig Iron .. Black Gold, Lumber saws Level
  1-10 Timber). Excluded: trade goods (item type 14, port cargo) and monster drops. 0.70 data: 595 articles.
- **Two prices per article.** `Price` (items.json Goods) stays the 0.70 base: the NPC buy-back (50 %) and the market's
  reference. `ShopPrice` (new, `GameData.ShopPriceOf`) is what a merchant charges when it differs: the BBO live survey's
  unit price (`Generator.BotEconomy070`, `research-070/bbo-live/shop_survey.csv`): Pig Iron 2,000 (base 90), Pure Iron
  4,000, Bronze 6,000, Brass 8,000, Copper 10,000, Green Silver 12,000, Pure Silver 14,000, Level n Timber 2,000 x n (base
  60 .. 260) [bbo-live]. Pig Iron and Level 1 Timber are hand-made goods: their ShopPrice is in `data/game/items.json`; the Shipyard
  Boss's shipbuilding-materials menu (`ships.json` Supplies) charges the same 2,000 (the first ship rebuild bought
  entirely at the yard: 8,800 silver; with gatherers' timber and metal from the auction house about 1,100-1,500). Bots
  building a ship buy auction lots cheaper than the yard first, gather and process what the rebuild lacks, and save for
  the rest (`ActivitySimulator.BuyShipMaterials`, `ShipReserve`; playing bots `WorldAtlas.ShopPriceOf`). Timber and metal
  no one sells (Level 2 Timber, Pure Iron, ...) a captain makes himself: he learns Lumber / Mining, trains them and saws
  and smelts his own logs and ore (`ActivitySimulator.ShipSkillsWanted`; playing bots `ShipRebuildBehaviour.NeedsKey`). A gatherable a merchant
  sells without a survey price would get an estimate (max(25 x base, 2,000 x level)) [estimate]; none does today. Level 4
  Cloth (a sewing product that is also a fishing salvage yield) keeps its 0.70 price like the rest of the cloth ladder.
- **Shops**: whatever the 0.70 / period lists and the BBO observations put on a shelf stays there
  (`ShopSources.Gatherables` names the gatherables an NPC sells). The hand-made Athens Blacksmith (and the Weapon Store and
  colony smiths copied from it) sells Pig Iron .. Pure Silver and Level 1-7 Timber again.
- **Price band** for the bots: floor = the NPC buy-back (50 % of the base price); cap = min(**2 x the base price**,
  merchant price - 1) (`MarketPriceRules.GatherableCap`, premium 1.0 [estimate]). Bot asks, bot bids, what a bot pays and
  the market price itself stay inside it, so the bots always undercut the merchant by a wide margin (Pig Iron: floor 45,
  cap 180, merchant 2,000) and a shortage lifts the price (the market drive pulls gatherers to it, section 5) without
  pricing a newbie smith out.
- **Abstract bots** never buy a gatherable from the merchant: `PopulationWorld.ShopItems` leaves gatherables out (at 20-50 x
  the market price no trader would), so crafting bots buy from the gatherers' auction lots as before.
- **Supply** (`ActivitySimulator`): gatherers list what they do not use themselves (`ListMaterials`); after each gathering
  run a miner smelts and a lumberjack saws about half of the raw ore / logs its skill can process (`ProcessHarvest`) so both
  the raw yield and Pig Iron / Timber reach the market; a gatherer whose skill has outgrown its tool buys the next tier a
  shop sells (`UpgradeGatherTool`).
- **Check** (`GatherableSupplyTests`): the smiths' ladders are on sale; for every gatherable a merchant sells, buy-back <
  bot cap < merchant price; every gatherable has a producer the bots can reach; a 10-day run of 48 bots lists the low tiers
  (Impure Mineral, Pig Iron, Level 1 log, Level 1 Timber, level 1 fish and plants) with no lot outside floor / cap.
- **Quests**: the Athens labour / daily quests that ask for Pig Iron and timber can again be bought from the smith (dear)
  or from the gatherers (cheap).
