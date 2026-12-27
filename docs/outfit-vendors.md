# Profession outfits in shops (optional)

Reborn's own addition, owner's decision of 2026-12-26 (asked for by Soldier96). **Off by default.** In 0.70 no shop had the
profession outfits: they are quest rewards and, in Reborn, very rare finds in two dungeons.

## The setting

One setting, read once when the server starts: `World.OutfitVendors` in `config/emulator.json`. The command line
(`--outfit-vendors`) and the launcher switch it on too. The launcher's **Profession outfits in shops** writes `"OutfitVendors"`
into the player's `openvco.json`, and the server reads that key from the file it gets as `--local-cheats-file`. A missing or
damaged file means off. The game keeps the key when it saves its own settings.

With the setting off nothing of this is loaded: the shelves, prices, bots and market are the same as without the feature
(`OutfitVendorTests`). Switched off again, the outfits people own stay with them.

## Who sells what

`data/game/outfit-vendors.json`: both cuts, every level. The Carol Robe is free for all
([outfit-professions.md](outfit-professions.md)) and not sold.

| Profession | Level 25-95, hats 55 and 95 | Level 25-55, hat 55 |
|---|---|---|
| Royal Military Officer | London (Items Store), Seville (Tailor) | Lisbon (Tailor) |
| Imperial Guardian | Genoa, Venice (Blacksmiths) | Beirut (Blacksmith) |
| Caribbean Pirate | Tortue, Algiers (Tailors) | Madeira (Tailor) |
| Treasure Hunter | Alexandria, Las Palmas (Tailors) | Athens (Tailor) |
| Armed Businessman | Amsterdam (Items Store), Venice (Tailor), Quanzhou (Items Store) | |

## Prices

Three times the highest base price among the five professions at that level, the same for all professions. The base price itself
does not change.

| Skill level | Clothes | Base price | Hat | Base price |
|---|---|---|---|---|
| 25 | 154,200 | 20,000-51,400 | | |
| 35 | 393,000 | 50,000-131,000 | | |
| 45 | 900,000 | 100,000-300,000 | | |
| 55 | 2,700,000 | 375,000-900,000 | 903,000 | 301,000 |
| 65 | 4,567,500 | 675,000-1,522,500 | | |
| 75 | 6,750,000 | 1,275,000-2,250,000 | | |
| 95 | 12,150,000 | 2,700,000-4,050,000 | 6,075,000 | 2,025,000 |

BBO's shops sell the "(Old)" grade, weaker pieces that are not these, for 10,368 (level 45), 12,442 (55) and 14,930 (65).
Skills and levels to wear a piece stay. Selling back brings the usual share of the **base** price, so at most a sixth of what
was paid. The market stays as it is without the setting, and no bot pays nine tenths of a merchant's price or more, so
carrying outfits from shop to market never pays.

## Other captains

The simulated captains of the population buy the outfit of their own profession on their errands
(`ActivitySimulator.Outfits.cs`): when their skill allows it, when it is of a higher level than what they wear, and when they
have two to five times its price beside the silver set aside for their ship. The factor is fixed for each captain, so some
dress early and some late; three in ten never do. A captain in his outfit changes to other clothes only when they are of a
higher level.

The playing bots, those a player meets, follow the same rule (`OutfitBehaviour`, `BotPopulation.NextOutfit`). Every five
minutes such a bot looks whether a merchant of the city it is in sells a piece it wants and has the silver for in its pocket.
If so, and nothing more important is to be done, it walks there, buys the piece, puts it on and sells what it wore before. It
never sails anywhere for clothes, and a bot on an errand of its own (guard, stall, arena, town crowd) does not go. A simulated
captain who comes into the world as a playing bot wears what he bought. The practice bots of `PlayerBots` are no captains of
the population and buy none.
