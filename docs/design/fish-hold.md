# The catch goes into the ship's hold

Reported by Soldier96 (2026-12-27): fish from fishing at sea should go into the ship's hold, not into the character's bag.
Built on the branch `fish-hold` for the version after 0.3.1. Code: `src/VoyageCentury.Core/Sessions/ClientSession.FishHold.cs`.

## Sources

- **BBO field capture** (`BBO-DeepResearch/JOURNAL.md`, 2026-12-22, Seville Offshore): a caught Cod went to the ship's cabin
  page (page 8) at 10 load each, and the Provision catch went to the ship's supply page. The Seville Trader then bought the six
  Cod. This is the only direct evidence. It comes from a later edition of the same engine.
- **0.70 tooltip of US_HALIEUTICS2** ("Fishing Promotion"): it raises the Max Ship Load by 20 points a level. That only makes
  sense when the catch loads the ship.
- **VKen85 FAQ, 17173 FAQ and Almanac 1.09** (fish, rods, deep-sea shoals, shells): they say where to fish and what is caught,
  but nothing about bag or hold.
- **Pearls** (CJ002333, CJ002334): the only source says "obtained by offshore fishing". It says nothing about bag or hold, so
  they stay in the bag.

## What we built

- At sea, everything the net brings up goes onto the ship's **Article page** (view 7) and weighs on the ship's load. That covers
  fish, sea animals, Fish and Salmon, and metal, timber and cloth. Pearls, shell discoveries and logbooks still go into the
  bag. If the bag is full for one of those, it is lost, as before.
- **Weights.** Each catch weighs its catalogue weight: 1 for every fish material. Caught Fish and Salmon (trade goods, 25 when
  bought) weigh 0.5, as a found piece of trade goods weighs in the bag (`ItemCatalog.FoundGoodsWeight`).
  *Known difference:* BBO counted 10 load for a Cod.
- **Why page 7 and not page 8.** BBO used the cabin, page 8. Ours has six cells (0.70 `dlgShipGoods` and the Trader's cabin
  rows), and bought goods need them. 25 of the 46 fishing grounds yield 7 to 9 kinds. A caught stack on page 7 can never mix
  with a bought one, and its cost stays apart.
- **A full hold** stops the casting before the cast spends SP or wears the net. There are two sentences:
  - the load: "Your hold is full: load N/M ...";
  - the slots of the Article page, for a kind not yet aboard: "... no free slot for a new kind of catch ...".
- **Selling.**
  - Shops buy the catch straight from the Article page, in Sell mode.
  - The Trader's window has no Sell button. A click on caught goods on the Article page sells them; this is the client
    change, `FleetPanel.SellFirst`, on the client branch `fish-hold`.
  - On opening, the Trader says once where the catch lies, only when caught goods lie in the hold.
  - No special path for the original 0.70 client: new features need only the Reborn client (owner's rule).
  - There is no trade profit and no Eloquence for caught goods, as before.
- **Beside the ship** (at sea, or on land in a town whose port has a Docker), these take from the hold, the bag first:
  - crafting: the recipe window's shortage counts the same pieces;
  - colony deliveries;
  - the warehouse: a click on the Article page while it is open stores the stack.
- **Tasks and the fishing contest** count the hold wherever the player is, as tasks did before.
  - *Fault fixed:* the contest's check counted only the bag but took from the bag and the ship, so Cod stowed in the hold by
    hand was refused. This fault was in 0.3.0. The colony delivery had the same mismatch.
- **Fish already in a bag** stay there and still count everywhere.
- **Sinking or a ship change:** the catch is cargo like any other.
  - Sinking (or a lost boarding) leaves the hold aboard.
  - A ship change moves the whole hold, and is refused when the new ship cannot carry it.
- **An older server reading a newer save** sees a plain article of the ship's Article page; nothing new is saved.
  - There, Salmon and Fish weigh their catalogue 25, so a hold full of them can read as overloaded. Nothing is lost: the stack
    can be taken into the bag beside the Docker, or sold.

## Bots and the Harvest script

- `HarvestBehaviour` counts the harvest in the bag and in the hold. It stores when the hold reaches its load share or the
  Article page has no free slot, as well as at `StoreAt` (100 by default). It deposits from the Article page.
- `UnloadBehaviour` sells or stores the catch from the hold once the hold is past its heavy share.
- Fishing pace is unchanged: the same interval, SP, chance and yields. Only where the catch lands changed.

## Pictures of the catch

Soldier96 asked that the goods have the right icon (2026-12-27). 0.70 `TEXTURES/prop` 170601-170621 is one row of 21
basket pictures in the order of the catch keys IDName00003517-IDName00003537: picture = 170601 + key - 3517.

- **The pictures that show something specific fit the row:** Electric Ray 170613 (a ray), Shark 170615, Sea Urchin 170616,
  Seaweed 170620. The stripes of 170617 fit Sea Snake. The fandom page shows Tunny, Sardine and Sea Urchin as baskets.
- **`buyview.ini`** gives Fish 180112 and Salmon 180605 from the matching row of large pictures. So Fish keeps 170112 and
  Salmon keeps 170605, which is also the Herring basket.
- **The net's Cod, Herring and Anchovy** use the festival keys CJ002237, CJ002238 and CJ002235. They now show the baskets of
  IDName00003518, 3521 and 3526.
- **Unchanged:** Sturgeon (CJ002241, no key in the row) keeps its single fish 110508, and Sea horse keeps 110516.
- **The earlier 110505-110516 row was an estimate.** It is the row of single fish on a blue background, and probably belongs to
  the festival's rod-caught fish.
- The rows are in `data/game/research-070/items/picture_fixes_070.csv` (class `client-row`) and in the value ledger
  (`docs/values/item-pictures.csv`).

## For the release notes

"Your catch now goes into your ship's hold, on the Article page of Ship Property, not into your bag, as the Fishing Promotion
stunt always promised. A full hold stops the net before it costs you SP. Shops and Traders buy the catch from the ship.
Crafting, colony deliveries and the warehouse take it from the hold in port. The fishing contest now counts Cod in your hold;
before, fish stowed in the hold were refused. The fish of the nets show their own baskets as in the original game. Thanks to
Soldier96 for both reports."
