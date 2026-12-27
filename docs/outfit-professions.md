# Profession outfits ask for their profession

Owner's decision, 2026-12-26, after a word from Lorântes: he is a pirate and could wear the armour of an Imperial Guardian. An outfit
or hat of one of the five professions can only be put on by that profession.

## Sources

- **0.70:** the tooltip has a line for it (`suspend_goods.ini`, "Profession Requirement", property `NeedWork`; the names are in
  `numtostring.ini` [NeedWork]). Which article asks for what was the server's knowledge and is lost.
- **BBO:** the tooltips print the line on most of these pieces. All sexes and grades of a family agree.
- **Names:** where BBO shows no tooltip, the 0.70 name and the place in the row of article keys decide (Captain's Garment, plate and
  loricae, Ship Captain, hide, gem and silk).

`data/game/outfit-professions.csv` holds the 90 pieces, the profession and the source (`bbo` or `name`); the value ledger has a row
for each. The generator writes `NeedWork` into `items.json`.

**Free for all:** ordinary clothes, uniforms and hats, company outfits, starter and wedding clothes. Also the **Carol Robe**: BBO's
tooltip says Armed Businessman, but in 0.70 it is the reward of Verne's first errand (quest 752), which every beginner does, long before he
has a profession. **Weapons:** no source names a profession for one, so none asks.

The levels asked for are unchanged. The women's Sapphire Headdress, of which 0.70 only kept the name, now exists with the numbers of the
men's: without it a businesswoman would have had nothing to choose in quest 848.

## In the game

- The tooltip shows the line where 0.70 has it, red when it is not the captain's profession. The server refuses to put the piece on and says why.
- A quest that lets you choose offers the piece of your profession only. Without a profession you see all of them, each with its profession.
- Finds from the dungeon bosses stay random for players. A bot finds and wears only what is its own.

## Older saves

Nobody loses anything. What is worn stays on, with its values, until it is taken off. The Profession Mentor (Verne in Athens) exchanges what
is in the bag for the captain's own profession's piece: same kind, same level, free, **once** (`ClientSession.OutfitExchange.cs`). The
piece stays as worn as it was, and a merchant pays at most what he paid for the old one (`ItemStack.SellsFor`). Whether a piece came from a
quest cannot be told, so all count. Bots change when the server starts (`ActivitySimulator.WearOwnProfession`).

Tests: `OutfitProfessionTests`, `TalkPageTests`, `OutfitDropTests`.
