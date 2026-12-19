# Data integrity audit after the BBO-Wiki / BBO live imports (rc10)

Player feedback on rc10 (Discord): "i think bbo just added redundant non existing data and screwed some things up (do we
need an integrity test after bbo wiki export)". This page records the audit that answers it.

## The test

`tests/OpenVCO.Integration.Tests/BboIntegrityAuditTests.cs` (needs the 0.70 install: `VCO_CLIENT_PATH` = its `voyage`
folder). It collects every article a player can be offered:

- NPC shelves (hand-made, generated, BBO live; hidden NPCs marked);
- the shipyard item tab of every yard tier (`ClientSession.YardItemShelf`);
- land loot tables (`GameplayData.LootTables`) and sea loot (`seacombat.json` Loot);
- rewards, gifts and hand-ins of every quest that is not hidden;
- recipe products and materials (`RecipeBook`, hand-made and generated).

Each article is checked against the 0.70 client and the server data:

| Check | Meaning |
|---|---|
| unknown article | no goods row, no item properties, not a ship cannon, not a namelist article only a recipe makes |
| not in the 0.70 namelist | key missing from `resource/UI/lang/china/mapped/namelist.idres` |
| no picture | its photo is not in `TEXTURES/prop` or `TEXTURES/interface/icon` (own photo, else the cannon's, else the recipe's) |
| gear without a model / stats | worn articles with no WearModel, or with no stat at all |
| sold without a price | on a shelf with shop price 0 |
| sold but nothing uses it | a Material or Ship Part on a shelf that no recipe, quest or rebuild consumes |
| shop price over the 0.70 base | a goods row with a ShopPrice override |
| duplicate name on sale | two keys with one display name on the shelves |

`Integrity_report_of_every_offered_article` writes the whole list to `artifacts/bbo-integrity-audit.tsv` (not in git).
The other tests fail when a cleaned class comes back:

- an unknown article that is not on the backlog below, or an article on sale without a price or a picture;
- a shop that sells the masts and helms nothing uses;
- a shop that sells the item-mall Sewing Kit `NEW_010`.

## Fixed in rc10

| Finding | Cause | Fix |
|---|---|---|
| Masts and helms (`IDName00003918`-`3956`, GoodsType "Ship Part") on every shipyard's item tab | Added when rebuilds asked for "Level 1 Mast and Helm" (Soldier96 SHIP-11). Rebuilds now take silver, timber and metal only (`FleetRules.RebuildShipParts` 0). In 0.70 they are Ship Building products (makingitem.ini), and no 0.70 shipyard list sells them. | Off the item tab (`ClientSession.YardItemShelf`); the bots' price lookup no longer offers them. Articles and recipes stay. |
| `NEW_010` "Sewing Kit" on 54 Items Store / Tailor shelves | A hand-made level-1 placeholder from the 0.70 namelist's item-mall `NEW_` series (like the Abrader `NEW_009`, removed in rc8). The generator copies the Athens Tailor's hand stock to every Tailor. It has the same name as the real Sewing Kit tool `IDName00003705` (sewing level 31), which those shelves also sell. | Off the hand Athens Tailor shelf and the generated shelves. The article stays in the data. |
| Sea-loot drawings and articles shown with the cannonball picture | The sea loot rows give Photo 190101, and `ReceiveSeaSpoils` preferred it over the article's own picture. | The article's own picture first, then the cannon's, and the row's Photo only for an article that has none. |
| BOSS Class One/Two/Three Cannons (`IDName00000580`-`582`) reported unknown | Defined in `seacombat.json` Cannons (Photo 160101), not as goods. | The test counts ship cannons as known (not a data error). |

## Kept on purpose

- **Gatherables in NPC shops at high BBO prices** (Pig Iron 2,000 against a base of 90, Level 1 Timber 2,000 against 60,
  and the rest of the ore and timber ladder): an owner decision (2026-12-17), reported as "shop price over the 0.70 base".
- **Ship Armour L1 at the shipyard**: restored from 2007 sources.
- **Sea pets** (`PetRosterSlot`, `Seawhistle001`/`002` at Pet Merchants 160-163): a designed feature from BBO
  (docs/pets.md), reported as "not in the 0.70 namelist".
- **`OVQ070001` Golden Trophy**: a server quest article (quest 141), reported as "not in the 0.70 namelist".

## Backlog (listed, not changed)

| Finding | Detail | Suggested follow-up |
|---|---|---|
| Unknown sea-loot articles | Navy Captain / Rear Admiral / Vice Admiral / Admiral Uniform Drawing (`IDName_XDJ001085`-`1088`) and the Vice Admiral Command Sword (`IDName_XDJ001017`). Sea captains drop them. They are 0.70 namelist keys with no goods row, no item properties and no recipe, so a dropped one is a picture with no use. | Give them goods rows and props from the 0.70 files if they exist there, else take them off the sea loot tables. |
| Flintlock `IDName00003546` (level 2) and `IDName00003570` (level 8) | Both are named "Flintlock" in the 0.70 namelist (a real 0.70 duplicate), but the vcwiki import gave both the same DFGMax 630 and Weight 20 through a name match. | Re-check the level 2 gun's durability and weight against the 0.70 item data. |
| Blue Dye `IDName00000916`, Red Dye `IDName00000919` | Sold by Alchemists and Items Stores; no recipe, quest or rebuild uses them. | Decide whether ship or cloth dyeing is planned; else take them off the shelves. |
| Fishing nets (`IDName00003395`, `IDName00003396`, `S/Fishnet`) | Worn on LeftHand with no WearModel. They go into the ship's fishnet cell, so no model is needed while that stays their only use. | None while nets are ship equipment only. |
| Level 1 Sail / Level 1 Anchor hand recipes (data/game/recipes.json) | Placeholders that use `NEW_010` / `NEW_009` as materials. The generated makingitem.ini recipes replace them once the regenerated recipes are in. | Drop the two hand placeholders after the regenerated recipes.json lands. |

## Running it

```
VCO_CLIENT_PATH="<0.70 install>/voyage" dotnet test tests/OpenVCO.Integration.Tests --filter FullyQualifiedName~BboIntegrityAuditTests
```

Then read `artifacts/bbo-integrity-audit.tsv` (check, key, name, where, detail).
