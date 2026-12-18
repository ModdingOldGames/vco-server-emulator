# VCO Almanac 1.09: cross-reference

The **VCO Almanac** is a fan reference tool for the IGG English game, written by "Cangoo" for the German community
(`IMPORTANT!.txt`: "VCO Almanac (c) by Cangoo"). We have the 1.05 full installer and the 1.09 update, unpacked from their
WinRAR SFX archives without running them. Nothing in those folders was executed or loaded; the parsers only read text.

**Era.** `Version.data` says "Version 1.09". The data files are dated 2008-07-10 to 2009-03-18: 1.05 is from 2008-11/12 and
1.09 from 2009-01/03. The tips, the Hurricane Island and Jeju monsters and the 2008 high-sea bosses match the 0.70 IGG
period. Under AGENTS.md this makes the Almanac a **2007–2009 period source**, cited as `VCO Almanac 1.09 (2008)` with
confidence `[medium]`. It ranks below the 0.70 client files and alongside the IGG tables, WikiHouse, 17173, Sina,
StrategyWiki and the 2008 treasure guide that we already use.

## Pipeline

| Step | File |
|---|---|
| Parse `Data/*.data` and `BossCalculator.xls` (1.09 replaces the 1.05 file with the same name) | `tools/research/almanac_109.py` → `data/game/research-070/almanac-109/*.csv`, `inventory.csv` |
| Compare with our content and decide | `tools/research/almanac_109_crossref.py` → `crossref_<domain>.csv` (drops: `crossref_drops.csv`, `crossref_sea_drops.csv`), `crossref_summary.json`, `almanac_apply.csv` |
| Apply | ContentGen `Generator.Almanac109` (after `ApplyGatheringDistricts`) reads `almanac_apply.csv` |
| Check | `tests/OpenVCO.Integration.Tests/Almanac109Tests.cs` |

Run both scripts with `python -I` from the repository, outside the Almanac folder:
`python -I tools/research/almanac_109.py <research_almanac_109> --pylib <dir with xlrd>`, then
`python -I tools/research/almanac_109_crossref.py` (after a ContentGen run), then regenerate. The crossref can be run
again safely: a value we already took from the Almanac is kept as `replace (applied)`.

The raw Almanac files and its `Grafik/*.tgx` pictures (377 in 1.09 and 1,763 in 1.05, named by item and city, possibly
game icons) are **not** in the repository. Only the derived CSVs are committed.

**Decisions** (`decision` column):
- **confirmed**: equal to ours. World-map positions count as equal within 6 units, sea-boss respawns within 1 minute.
- **replace**: ours was an estimate, a fit, a `[low]` guess or derived from BBO, and the Almanac has a period value.
- **conflict**: ours comes from the 0.70 client or another period source. We keep ours, and the `why` column says why.
- **new**: we have no value for this.
- **noted**: recorded only.
- **unmatched**: we have no record by that name.
- Drops only: **added** (an article the Almanac lists that our table lacks) and **changed** (ours was a keyword guess or an
  `[estimate]` rule, and the Almanac's list replaces it). See "Gegner.data drops" below.

Items in `hand-made itemprops.json` are read from the 0.70 client, so the Almanac never overrides them.

## Summary

| Domain (Almanac file) | Confirmed | Applied | Conflict (kept ours) | New / noted | Unmatched |
|---|---:|---:|---:|---:|---:|
| Discoveries (Entdeckungen, 1,101) | 1,672 | 1 | 145 | – | 192 |
| Land monsters (Gegner, 146) | 644 | 1 | 120 | 8 noted | 15 |
| Gear and ship parts (Schmied, Schneider, Schmuck, Kanonen, Enterhaken, Rammsporn, Schiffspanzer, Items) | 1,618 | 103 | 123 | – | 441 |
| Sea bosses (Piratenbosse 20, BossCalculator 5) | 49 | 0 | 17 | 70 noted | 6 |
| Art treasures (Schaetze, 90) | 205 | 0 | 35 | – | 10 |
| Quests (7 files, 890) | 483 | 1 | 17 | – | 681 |
| Trade goods (Waren, 143) | 234 | 0 | 18 | – | 17 |
| NPC names (Personen 491, Herrscher 56) | 193 | 0 | – | – | 354 |
| Pets (Haustiere 32, Tamefood 26) | 46 | 0 | 11 | 57 noted | – |
| Skill EXP (Exp, 119 levels) and pet EXP (Exp2, 99 levels) | 218 | 0 | 0 | – | – |
| Colonies (Kolonien, 33) | – | – | – | 32 new (not applied) | 1 |
| Monster and sea-boss drops (Gegner `drop`/`auth_object`, Piratenbosse, Hochseebosse) | 524 | 16 added, 18 changed | 34 | – | 154 |

Counts are compared values, not rows: one monster row yields up to six values. **106 values are applied**: 103 item
stats, 1 kill EXP, 1 discovery spot and 1 quest reward. The drop pass adds 16 drops (13 land, 3 sea), replaces 6
keyword-guess loot tables and lowers the map-piece level floor. The Almanac's main result is that it **confirms** what we have.
Every skill and pet EXP level matches. So do the discovery grades and positions, the land monster stats, the weapon,
outfit, cannon, hook, ram and ship-armour values, the world-boss cycles, the sea-boss hull, sail and crew, and the
treasure prices.

## Per file

### Entdeckungen.data: 1,101 discoveries (nearest port, name, type, grade, X/Y)

The Almanac uses the same world-map system as ours (17173/IGG). Surtsey is (477, -848) in the Almanac and (479, -848) in
ours. 909 rows matched our 0.70 catalogue by name, some through a fuzzy match on a cutoff of 0.88 for Latin spellings.

**1,672 values are confirmed:** 900 grades and 772 positions within 6 units.

Only 23 of our sea discoveries had a `[low]` or estimated spot. The Almanac names one of them:
- *Melichthys vidua*: ours was placed from a BBO-client rule at (-2003, 417). It **moves to the Almanac's (-1894, -178)**
  near Nagasaki, on High Seas (East).

The 136 position conflicts are period-against-period, so ours is kept. Examples:
- Strokkur Geyser: 17173 gives (460, -840), the Almanac (466, -812).
- Maelstrom whirlpool: ours (33.2, -698.2), Almanac (-33, -698). A sign slip in one of the two sources; we keep ours
  until a third source decides.

9 grades differ from `finding_*.ini`; the 0.70 grade is kept.

192 Almanac names are not in the 0.70 catalogue. Examples: "Tower of Babel", "Vesuvius", "Kashban of Algiers", and German
names such as "Bojanische Kirche". These cannot become discoveries without a client entry, so they are listed only.

### Gegner.data: 146 land monsters (kind, place, level, kill EXP, drops, attack/defence/accuracy/dodge, map X/Y)

Matching was by name (132 rows), or by a unique level and kill EXP pair where names differ (Pirate Sharpshooter,
Giant sea Serpent). **644 values are confirmed.** For example, Black Bear: level 32 and kill EXP 3,920, as in our 2005
17173 table.

The Almanac has **no HP column**, so our HP stays as it is.

Applied:
- **Guardian Firewolf** (Jeju, level 98): kill EXP 122,005 → **237,909**. Ours was the level curve ×5 `[estimate]`. The
  Almanac's level, attack, defence, accuracy and dodge all equal ours, so the row is reliable.

Conflicts (kept):
- Our StrategyWiki/17173 `[medium]`/`[high]` values are kept.
- Some Almanac rows are shifted by one column. For example, Barbarian gives attack 86, defence 198 and accuracy 45, which
  are our level, attack and defence. Barbarian Champion is also shifted.
- The four Hurricane Island crocodiles have Almanac kill EXP of 256,863 to 513,272 at Almanac level 100–103. Ours are
  level 86–90, so the EXP belongs to a different level and is **not applied**.
- Anubis: kill EXP 21,315 in the documented 17173 table, 104,860 in the Almanac. Kept, being the slower value.

Only 9 rows have map coordinates, and those are inside scenes (for example Guardian Firewolf, Jeju Suburb (493, 193)).
They are noted only.

### Schmied / Schneider / Schmuck / Kanonen / Enterhaken / Rammsporn / Schiffspanzer / Items.data: gear and ship parts

Names are matched without gender: one Almanac "Infantry Officer Uniform" maps to the Male and the Female 0.70 article,
and Cap and Hat count as the same word. Where two articles share a name, the comparison uses the one that agrees most.
For example, Heavy Buckshot Cannon is both the shop cannon IDName00000586 and the crafted one IDName_XZB003014. The
Almanac's 14 / 205 / 160 / 6,000 ms equals the crafted one.

**Confirmed:**
- 351 values for weapons: attack, accuracy, HP, SP, level, skill level and price. Broad Axe: attack 6, Axe Playing 1,
  1,300.
- 861 values for outfits and hats.
- 105 for cannons, 40 for hooks, 39 for rams, 107 for ship armour and 100 for tools.

**Applied: 103 stats on 23 quest and exchange jewellery articles.** Our values were the "catalogue guess
`[estimate]`" of `Generator.ItemResearch070`. Examples:
- Cursed Necklace: HP 300 → 500, plus attack 40, defence 70, dodge 15, accuracy 30 and durability 5,000.
- Defensive Necklace: HP 300 → 850.
- Cursed Signet: defence 20 → 70.

The values go to `ItemPropsResearch` with the source `VCO Almanac 1.09 (2008) Schmuck.data #<row> '<name>' (was <old>)
[medium]`. Almanac jewellery rows whose stats are all 0 (unknown) are skipped, for example the Starring and Exploring
sets.

**Conflicts, kept as 0.70 client itemprops:**
- Lieutenant Command Falchion: attack 45 in ours, 40 in the Almanac.
- Infantry Admiral Uniform: dodge 55 in ours, 50 in the Almanac.
- 69 outfit values in total.
- 42 tool prices from other period sources.
- Monstrous Ram: durability 25,500 from the Tortuga 2007 table, 15,500 in the Almanac.

A price of 0 in Schneider means drawing only, not sold, and is ignored.

**Unmatched:** BBO-era or community names, for example "Sea-Soul" and "Dictator" weapons, "Fire Gun" rank guns, and all
55 Galionsfiguren names (Fire Swordfish and others), which have no 0.70 namesake.

### Piratenbosse.data (20), Hochseebosse.data (9), NamedPiraten.data (2), BossCalculator.xls

**Pirate bosses:**
- Hull, sail and crew are confirmed for all matched bosses. Barbarossa II is 4,615 / 14,957 / 417.
- Positions are mostly confirmed. Barbarossa II is (-224, -218) in ours and (-229, -213) in the Almanac.
- Captain HP, attack, defence, accuracy and dodge are noted only, because our sea boss has no captain fighter.

**Respawn:**
- The Almanac's lured-boss respawns are a constant **5 minutes longer** than ours for the lower bosses. Barbarossa II is
  20 minutes in ours and 25 in the Almanac.
- Ours comes from three agreeing 2007 boss lists (52pk 2007-02 and 2007-03, 17173 2007-09; pinned by `Gaps2Tests`).
  We keep ours: one source against three. The constant offset suggests a later patch, or that the Almanac counted from
  the lure rather than from the kill.
- **BossCalculator** "Total Week": the five world-boss cycles are confirmed within a minute. Gothenburg is 6:55, Hawkins
  9:04, Roberts 10:04 and Will 13:50. Our `worldboss-*` respawns match.
- Its English and German guide sheets (by Melquito, Flauschi and GameSpy) were read but not copied.

Hochseebosse holds the nine 2008 high-sea bosses: route, look, a 3 h spawn, 2 reinforcements every 15 s, Copper Safe,
Seabattle < 80. None is in our world. Their rewards and the pirate bosses' drop lists are compared in "Gegner.data drops"
below.

### Gegner.data drops (146 monsters) and Piratenbosse.data / Hochseebosse.data loot

The Almanac lists each land monster's drops (`drop`, for example "Coins, Map Pieces, Leather level 5") and the article
that authenticates it (`auth_object`, for example "Black Bear Paw"). It gives **no rates**. The crossref matches every name
to a 0.70 article and compares it with the monster's loot table in `resources.json`: its own table, else its model's,
else its level tier (the server's `LootFor`). Rows are in `crossref_drops.csv` and `crossref_sea_drops.csv`.

**Matching:**
- **Coins** is silver. All 141 matched monsters drop silver (`Gold`..`GoldMax`), so all are confirmed.
- **Map Pieces** come from the treasure rule (`treasures.json` `LandPieceDropPercent` 1 %), not from loot tables.
- **Leather level N** is the namelist's "LevelN Leather" (`IDName_CJ002171`..`180`). Jagdobjekte.data calls the level 5
  object "Hide", so the Almanac's "Hide" (Frenzied Bear) is the Level5 Leather too.
- **Pyramid Key** is the 0.70 "Key of the Pyramid" (`IDName00004510`).
- Shortened gear names are matched to the 0.70 names the research tables already use. For example, "High-Level Male Lord
  Armor" is the High-Level Male Warrior Lord Armor, "Templar Armor" is Paladin Armor, "Hidden moon Sabre" is the Vague-Moon
  Scimitars, and "Ordinary Sabre" is the plain Sabre.
- A generic part name ("Spider Web", "Mummy Bandage", "Cannibal Ear") counts as the monster's own article of that kind.
  For example, the Stinky Mummy drops the Stinky Mummy Bandage.
- Monster names spelled differently are matched for drops only: Hares and Hare, Rhynoceros and Rhinoceros, Syren and
  Siren, Helmet Barbarian and Helmeted Barbarian. The Depressed Poet is placed only by hand-made data; its
  `research:Depressed Poet` table is compared.

**Counts** (one row per Almanac entry):

| | Confirmed | Added | Changed | Conflict (kept ours) | Unmatched |
|---|---:|---:|---:|---:|---:|
| Silver ("Coins") | 141 | – | – | – | – |
| Map pieces | 129 | – | 6 | 7 | – |
| Articles (`drop`) | 124 | 6 | 12 | – | 60 |
| Authentication objects | 58 | 7 | – | 15 | 10 |
| Sea-boss loot and drawings | 72 | 3 | – | 12 | 84 |
| **Total** | **524** | **16** | **18** | **34** | **154** |

Five Almanac monsters have no spawn of ours: Asian Wild Tiger, Phantom Bat, and the Fury Grey, White and Silver Wolf.
Their 10 rows are in the unmatched count.

**Added** (`almanac_apply.csv` target `drop`, applied by `Generator.Almanac109`). The rates are `[estimate]`. A new article
gets the median chance it already has in our other tables. Otherwise it gets the `BuildResearchLoot` model: parts 30 %,
equipment 8 %, boss equipment 20 %, and jewellery and recipes 3 %. Gear and jewellery never get more than the model. A
Male and Female pair splits one chance, as the 17173 tables do. No rate is raised.
- Gear: the Phantom Lord's High-Level Flintlock Gun (20 %), the Animated Golden Buddha's High-Level Female Warrior Lord
  Armor (10 %; its Male one was already in), and the Caveman Chieftain's High-Level Male Paladin Armor (10 %; its Female
  one was already in).
- Authentication objects: the Giant Fragment for the Giant Lord and the Yellow and Green Stone Golem, the King Kong Ear
  for the Gorilla, and the Stone Bell for the Animated Buddha Guard (60 %, their median). Also the Dry Skeleton Head for the
  Skeleton Swordsman (60 %) and the Black Fox Spirit Hide (30 %).
- The Adream Flask for the Viking Swordsman, Gunner and Axeman (30 %, as the Viking Lord already drops it).
- At sea, in a loot table of the boss's own in `seacombat.json` (hand-made, edited directly; `seadrop` rows): the Musket
  for Emanuel Wynne and the Sabre for Ali Rajah and Klaus Störtebeker. Each is 25 %, the BOSS cannon rate of their group
  table.

**Changed:**
- **The map-piece level floor drops from 5 to 0.** The floor 5 was an `[estimate]` of the 2008 treasure guide import. The
  Almanac lists Map Pieces for the level 1 Crab, Turtle, Hares, Red Fox and Hedgehog (ours are level 0–1). The rate stays
  at 1 % a kill (`Generator.TreasureGuide2008`; `TreasureHuntTests` now rolls a piece from a level 0–1 monster).
- The Barbarian, Helmeted Barbarian, Black-faced Barbarian and the three Viking soldiers had no table of their own. They
  fell back to the keyword guess `tier10` `[low]` (Advanced Hide 20 %, Low-level Healing Potion 15 %). The Almanac's list
  replaces it with an `almanac:<name>` table: empty for the Barbarians (coins and map pieces only), and the Adream Flask
  for the Vikings. That removes 12 guessed drops.

**Conflicts, kept ours:**
- 15 authentication objects where the Almanac names another monster's article and our StrategyWiki/17173 table has the
  monster's own. For example, Fox Devil is "Fox Syren Nail" in the Almanac and its own Fox Fairy Nail in ours; the frogs
  are "Toad Leg" in the Almanac and each frog's own leg in ours. Adding both would double the part.
- 7 monsters without "Map Pieces" in the Almanac: Pheasant, the three Tomb Raider soldiers, Mausoleum Phoenix Guard,
  Portuguese Slave-monger and Wind Samurai. The treasure rule gives them pieces anyway. One guide leaving it out is no
  evidence, and the RU forum 2007 list gives the Tomb Raider Swordsman map pieces.
- 12 sea drawing kinds: Barbarossa II and Emanuel Wynne have no uniform drawing in ours. The world bosses have no
  figurehead or Dragon armour drawings. Ours is a boss-by-boss list (IGG forum 2009, 52pk 2007, Snail), and the Almanac
  repeats one list for every boss of a level.

**Unmatched (not added):**
- The courage, valiancy, bravery, warrior, tiger, skeleton, devil, Hades and Empire Ares **badges, medals, rings and
  pendants**, and the **Special Effect potion recipes**. They are in the 0.70 namelist (for example `IDName_EspRes000116`
  "Courage Badge" and `DJ000469`) but have no item data.
- The **Copper, Silver, Gold and Diamant Safes** (`IDName_DJ002161`..`164`) are in the namelist only. Nothing says what
  they hold or what opens them, although the 52pk 2007 list agrees that the bosses drop them.
- The Magical Chest, Pet Skills, Level 11 Jewelry, the Mercenary Leather Uniform, the Original Fox Devil Hide and the
  Tyrannosaurus Rex's "?" have no article.
- 7 authentication objects are typed as discovery logbooks in our item data (Syren Ear, Bronze Bell, the sea serpents).
  They are not drops.
- The nine Hochseebosse (high-sea bosses with Copper, Silver or Gold Safe) and Oji are not in our world.
- NamedPiraten.data repeats the first two Piratenbosse rows in German.

### Schaetze.data (90 of 92), Schatzsachen.data (60), Schatzfundorte.data (1)

Art treasure level, silver and reputation: 205 values are confirmed against the 2008-02-17 treasure guide.

The 35 conflicts are small differences, kept as the guide's, for example:
- Ten Commandments of Moses: 66,400 / 3,320 in ours, 66,500 / 3,325 in the Almanac.
- Waist-Drum for Chesa: 44,800 in ours, 74,000 in the Almanac.

The declared count of 92 includes 2 empty records.

### Quests: Abenteuerbund (181), Kriegsbund (122), Handels (165), Handwerks (173), Allgemein (81), Spezial (56), Ability (113)

**Matching.** The Almanac uses community titles, mostly city-suffixed, such as "Collect Trumpet Shells (Athens)" and
"Mining (Athens)". These rarely equal the 0.70 titles. Adventure Alliance quests are also matched by the discovery their
task names.

**Results:**
- 483 values are confirmed: titles, silver and reputation.
- **Applied:** *Guard the Port* (84001, Accra Labour): silver 400,000 → 800,000. Ours had "no source lists the reward".
- Matches made only by discovery, with differing titles, are **not applied**. For example, "Warthog Found" against
  "Discover European Boar".
- Conflicts are kept against IGG and 17173 `[high]` tables, for example *Unite against Japanese Pirates*: 5,000,000 in
  ours, 3,000,000 in the Almanac.

The 681 unmatched rows remain in the CSVs (`quests_*.csv`) for a later title-mapping pass. Their reward text, such as
"1.870 Exp Manuverbility", is kept raw.

### Exp.data, Exp2.data

- **Skill EXP:** 50·(L+1)³ for levels 1–119. All 119 match the server's `ExperienceFactor` rule. The table also
  records which levels give a stunt point and unlock a sub-skill.
- **Exp2** is the **pet** EXP table, 12·L+6 per level for 99 levels, with cumulative values. All 99 match
  `pets.json` (`ExperienceMultiplier` 12, `ExperienceAdd` 6).

### Haustiere.data (32), Tamefood.data (26), Jagdobjekte.data (10)

- **Catch time:** the Almanac gives 60 s for most animals, which confirms our single `CatchSeconds` 60 (Snail 2006). It
  gives 90 s for elks and 120 s for the dinosaurs. These are kept as conflicts: we use one rule for all animals.
- **Tame food:** use distance 30 is noted (our `CatchRange` 10 is an estimate of a different distance). Catch chance is
  100%.
- The item-mall prices (30 pts) are **not** used (no cash shop).

### Waren.data (143)

Level and weight: 234 values are confirmed. The 18 conflicts are Almanac placeholders (level 1, weight 25) for later
goods such as Sausage and Draft Beer, and the 0.70 itemprops are kept.

### Personen.data (491), Herrscher.data (56), Gutachter.data (35)

- 186 of the 491 NPC names exist in our world, and 7 of the 56 rulers do (by name). Ruler coordinates such as
  "56.5 / 70.7" are the in-game minimap read-out, not world units, so they are not applied.
- The appraisers are listed only.

### Kolonien.data (33), Kolonieanforderungen (117), Colonyindex (10), Colonyupgrade (10)

- Kolonien gives the VCO world coordinates, colony goods and region of the 33 colony sites. Our `colonies.json` sites
  have names only, so these are recorded as **new** in `crossref_colonies.csv`. They are not applied: the server
  places no colony entrances on the world map yet.
- Colonyupgrade matches the shape of our `Levels` table: level 1 costs 2,000,000 funds, 30 min, index 10 / 2.

### Files kept as CSV only (reference, not cross-referenced)

| File | CSV | Holds |
|---|---|---|
| Staedte.data (61) | cities.csv | kingdom, 6 goods, plants, mobs, specials, world-map X/Y, identifier, black-market dealer, tutor, guild manager, fishing, planting |
| CityItems.data (99) | city_items.csv | guild city shop: commerce requirement, amount, price, guild rank |
| Alchemie (28), Refining (24), Pimpsteine (50), Formen (22), Kalt-ParaBretter (14), Anstrichfarben (7) | alchemy, refining, gems, moulds, ingots, dyes | recipes, purified weapons, refining gems (item-mall prices ignored), moulds, ingots, dyes |
| Galionsfiguren (55), Schiffumbau (36) | figureheads, ship_rebuild | figurehead bonuses and materials (no 0.70 names), rebuild costs and hull/sail/load |
| SkizzenKleidung (32), SkizzenWaffen (40) | drawings_* | drawing shops and prices |
| Fische (22), Angelliste (7, German), Hochseefischerei (13), Schnecken (35), Pflanzen (30), ErzHolz (24) | fish, fishing_rods, deep_sea_fishing, snails, plants, ores_timber | fishing, rod recipes (German snail names translated, `[low]`), shoal map spots, gathering |
| Titel (13), TitelFertigkeiten (17), Spezialfaehigkeiten (17) | titles, skill_titles, special_skills | noble titles, skill titles at 11/31/51/71/91, production stunts |
| Shorttips (29), Guides (4) | tips, guides | game tips (for example, skill EXP fatigue resets after a 12 h pause); guides: headline and source only |
| Staedtekarten (121) | city_maps | the Almanac's own map index |

**Not copied:**
- Gilden.data: 110 player guilds, with player names.
- DlgChat.xml and vidicon.ini: Almanac configuration.
- Install*.dat, MimInstall, Updatevco, Updatevorschau, Version, Database: installer and updater state.
- Skizzen.data: empty.
- Trading-Counter, Trend-Watch (with WinPcap) and Voyage Calculator: executables only, not opened.

## Handbook

Applied values cite `VCO Almanac 1.09 (2008) <file> #<row> '<name>' ... [medium]`. The handbook export
(`voyage-century-reborn-client` `Wiki/Export/Provenance.cs`) now counts "almanac" as a guide word, so these values show
the **Guide** marker with that citation.

Drops: a monster whose drops the Almanac changed carries a Source segment `drops by the VCO Almanac 1.09 (2008)
Gegner.data #<row> '<name>' ...: added <article> (<key>) <n>% ... [estimate: rates]`. A replaced guess table is renamed
`almanac:<name>`, so the Bestiary's "Loot table" column shows it. The handbook's creature pages do **not** list the drops
of a table or their sources yet. They show only the table's name. Only drawing drops are listed, on the drawing pages,
as "server loot table [estimate]". Listing drops per creature with the Source citation is a client handbook task.
