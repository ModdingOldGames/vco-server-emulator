# More outfits and weapons in shops (optional)

Reborn's own addition, owner's decisions of 2026-12-26 (outfits) and 2026-12-27 (weapons), asked for by Soldier96. **Off by default.** In 0.70 no shop had the
profession outfits: they are quest rewards and, in Reborn, very rare finds in two dungeons.

## The setting

One setting, read once when the server starts: `World.OutfitVendors` in `config/emulator.json`. The command line
(`--outfit-vendors`) and the launcher switch it on too. The launcher's **More outfits and weapons in shops** writes `"OutfitVendors"`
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

The tailor in Athens also sells level 25 and 35 of the four other professions (owner, 2026-12-27): everybody passes there,
and a player who saw only Treasure Hunter outfits took the option for broken.

## Who tells the player

All of it is made from the table (`OutfitVendors`, `ClientSession.OutfitShops.cs`), nothing is typed by hand.

- A merchant with such a shelf says at every opening, in the chat, whose outfits he has and of which levels. If he lacks some of the
  captain's own profession, a second line names the other merchants who dress it. A captain without a profession gets all
  professions in one list.
- Verne, the Profession Mentor, has "Where are profession outfits sold?" on his first page while the setting is on, the own
  profession first.
- The Codex page of a piece lists city, merchant and price under "Sold by".

## The smiths' weapons

One switch for both (owner, 2026-12-27: also the weapons BBO's merchants sold, with stats that stay balanced here).
The table is `data/game/weapon-vendors.json`; what each BBO smith sells stands in
`data/game/research-070/bbo/bbo_smith_weapons_1225.csv`.

- **33 named weapons** on BBO's shelves are ours already. Two of them are sold more widely there: with the switch on, the
  Battle-axe and the Breech-loading Gun are also in Seward, Cruz, Salinas, Magellan Supply Station, San Francisco and San
  Diego, unchanged. BBO has them in Jamestown and New Amsterdam too; we have no smith there and add none.
- **48 "(Old)" weapons** are the second set. We sell the **17 with a look of their own**. The other 31 share the model of a
  quest weapon and would look like a bought reward (the owner left the choice to the coordinator, 2026-12-27). They would only
  be more rows of the table.
- The names lose the "(Old)" (`NameFixes` of the generator), and the client draws these 17 models without the 0.70 glow
  (`PlainWeapons`). **The shelf goes to players only together with a client that has that change.**
- Level 11 and 21: Athens, Istanbul, Alexandria, as in BBO. Level 51 and 61: BBO sells all of them in thirty cities; here each
  of the thirty has one kind, so that travelling has a point.

All 17 are two-handed, as the quest weapons of the same lines. No hit, health or skill; durability, weight and base price are
those of the plain shop weapon. Quest = the weakest quest weapon of exactly that level.

| Kind | Level | Plain shop | New | Crafted, no bonus | Quest | BBO |
|---|---|---|---|---|---|---|
| Giant Sword | 11 | 7 | 8 | 9 (skill 14) | 7 | 37 |
| Giant Sword | 21 | 14 | 16 | 17 (skill 24) | 20 | 52 |
| Giant Sword | 51 | 60 | 62 | 60 | 80 | 105 |
| Giant Sword | 61 | 83 | 85 | 83 | 116 | 126 |
| Long Blade | 11 | 8 | 9 | 10 (skill 14) | 8 | 45 |
| Long Blade | 21 | 16 | 18 | 20 (skill 24) | 25 | 63 |
| Long Blade | 51 | 69 | 74 | 78 (skill 54) | 95 | 128 |
| Long Blade | 61 | 96 | 98 | 96 | 138 | 153 |
| Long Gun | 11 | 10 | 11 | 12 | 10 | 49 |
| Long Gun | 21 | 20 | 21 | none | 35 | 69 |
| Long Gun | 51 | 83 | 85 | 83 | 128 | 140 |
| Long Gun | 61 | 115 | 118 | 115 | 167 | 167 |
| Axe, Broad Axe | 11 | 9 | 10 | 11 | none | 44, 39 |
| Broad Axe | 21 | 18 | 19 | 18, 22 | 30 | 54 |
| Broad Axe | 51 | 76 | 78 | 76 | 105 | 109 |
| Broad Axe | 61 | 105 | 108 | 105 | 146 | 131 |

The rule: halfway between the plain and the crafted weapon, never above the median of our weapons of that kind and level. At
level 51 and 61 plain, crafted and median are mostly the same number, and at level 11 the quest weapon is no better than the
plain one. There the limits would have left a two-handed weapon no better than a one-handed one at a higher price. So these ten
have 2.5 % more attack than the plain one, rounded, and one point more at level 11 (coordinator, 2026-12-27).

With 5 % more they dealt 3.4 to 4.1 % more damage a minute than a crafted weapon without a bonus; now it is 1.5 to 2.2 %. That is
ordinary blows at a monster of the captain's level, worked out from the combat rules, not measured in a fight. The Long
Blade of level 51 stays 25 % below its crafted weapon, which has 30 hit. The quest weapon
deals 28 to 114 % more than the new one, mostly through its hit.

| Skill level | Base price | The smith asks |
|---|---|---|
| 11 | 12,500 | 36,000 |
| 21 | 51,000 | 108,000 |
| 51 | 400,000 | 600,000 |
| 61 | 585,000 | 877,500 |

That is one and a half times the materials for a weapon of the level (24,000, 72,000, 360,000 and 504,000 silver) or one and a
half times the base price, whichever is more. A smith pays half the base price back, so at most a third of what was paid. The
market treats them as it treats the outfits. Captains who buy outfits buy one too, with the same share of their silver, when it
hits harder than what they hold and than any usual shop weapon they can pay for. While the switch is off the Codex and the
auction search leave the 17 out; a bought one stays and works.

## Prices of the outfits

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
