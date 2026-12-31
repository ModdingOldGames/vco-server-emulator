# Treasure hunting audit (2026-12-12)

Scope: the whole treasure chain of 0.70 as OpenVCO runs it. That covers getting map pieces, putting them together, reading maps, Explore and the dig, guardians, rewards, appraisal and treasure effects. Server `ClientSession.Treasure`, `World.Treasure` and `SeaWorld.Drifters`; data `data/game/generated/treasures.json` (ContentGen `Generator.TreasureGuide2008`); client `TreasureMapPanel` (dlgTreasureMap). The rules table is in `docs/systems-070.md` under "Treasure hunting".

Sources, by weight:
- The IGG treasure guide (EmptySun, 2008-02-17), `data/game/research-070/treasure-guide-2008/` (art tables and assembly costs as fact tables) [medium].
- RU forum t95 (2007-04-04) and the RU drop lists (2007-08), `research-070/ru-forum` [medium].
- The FR wikibook (2009-02-11), `research-070/web` [low-medium].
- The IGG site's open-sea map rules (2009), `research-070/igg-site`. These are later and are not used for numbers.
- 0.70 namelist and ebooktask.ini. The BBO 1.9 EBookInfo line 151 is only a cross-check.

## 1. Map pieces

| Way | What OpenVCO does | Source | Status |
|---|---|---|---|
| Land monsters | Monsters of level 5 and up put one random piece (cbtsp1-4) into the spoils window at 1 % (since 2026-12-29: every level, four pieces, 4.4 % from level 60 on; docs/bbo-ingest-1229.md). Examples: Goat, Bellwether, Reindeer L10; Coyote L15; Wild Boar, Killer Bee L20; Tomb Raider Swordsman L26. None comes from crabs (L0), Red Fox (L1), chests or treasure guardians. | guide line 7; RU 2007-08 names Bellwether, Reindeer, Coyote, Wild Boar, Killer Bee, Tomb Raider Swordsman, "very small chance"; RU 2007-04 "very rare"; rate and level floor [estimate] | fixed: before, a piece went straight into the bag from any kill, crabs included, and skipped the spoils window |
| NPC ships | Sunk or boarded: a piece goes into the bag at 3 %. | guide line 9; rate [estimate] | unchanged |
| Flashing places at sea | "Explore" at one of 87 places gives 1-3 pieces; the place then rests 24 h for that captain. | guide line 11, BBO "Blinking Lights" | unchanged, tested |
| Drifters / Wreckage Drifters | New. Every offshore scene (xxxx003) floats 3 Drifters (120 hull, 40 % for 1 piece, back after 20-40 min) and 1 Wreckage Drifters (300 hull, always 1-3 pieces, back after 40-80 min). Each world map also floats 16 Drifters and 5 Wreckage Drifters along the sea lanes between neighbouring ports [estimate]; a click sails alongside and the crew breaks the wreck up there (same yield). They are unarmed hulks: they hold still, never fire back and are never provoked. Cannon fire breaks them up ("You break up the Wreckage Drifters.") with no Sea Battle exp, reputation, kill count or quest credit. | 0.70 namelist IDName00000324/325 (names); guide line 13 "Drifters, especially Wreckage Drifters have TONS (Recommended)"; RU 2007-04 "most recommended"; FR 2009 lists them; numbers [estimate] | added. They float as the 0.70 sunken-cargo models (crates and barrels): 4000198 "沉船货物" offshore, its world-map twin 4000276 "货物" (preloaded by the 0.70 world-map scene inis) on the world maps (2026-12-13; before that they borrowed ship hulls) |

The rates are deliberately slow, as AGENTS.md wants. No 2007-2009 source gives a number, so every rate is an estimate at the low end. Pieces sold between players for about 35,000 silver each (FR 2009), which fits a scarce item.

## 2. Putting pieces together (Barcelona Treasure Hunter, NPC 28189)

- Menu option 660 lists one "Put together N" line per piece kind that has 6 or more pieces. Options 662-665 do the combining. The cost is 1,500 x pieces^2: 6 pieces cost 54k and 60 pieces cost 5,400k (guide lines 20-32).
- Failure cases (integration test):
  - Fewer than 6 pieces: no menu line, and the option answers "I need at least 6".
  - Too little silver: the price is named and nothing is taken.
  - More than 60 pieces: 60 are used.
- Upgrade chance (fixed). It was 25 % +15 %/piece (15 pieces gave 70 %). It is now 26 % at the threshold, +23 % a piece scaled by 12 / threshold, at most 95 %. That gives 12 pieces 26 %, 15 pieces 95 %, as the RU 2007 and FR 2009 guides say ("15 pieces ~95 %"); 24 pieces 26 %, 30 pieces 95 %; 50 pieces 26 %, 60 pieces 81 %.

## 3. Reading maps (200,000; Athens, Seville, Oslo, Cape Town, Beijing)

Option 661 at the five authenticators. A level 1 map needs no reading: it shows its place at once, and the reader says so and takes nothing. A level 2-4 map line (`TreasureMap <level> <material> <scene> <x> <z> <known>`) shows the place only after reading. This was unchanged and is tested.

## 4. Explore and the dig

- "Explore" costs 20 SP (guide line 66). The hints are "Something is strange in the <direction>" within 25 m, "Right location, try again" in the right scene and "Seems to be nothing here" elsewhere (guide lines 47-54).
- Action: the search pose (ActGroup 315 search0) for hints, and the gather pose (302 gather0) for the dig itself (new).
- Tool: no 2007-2009 source says that a shovel or any other tool is needed, so none is required.
- Guardians: 75 of the 139 spots are guarded, with 3 copies (the last one elite for level 3-4). They wake on the first dig and must be dead before the treasure comes. Unchanged, tested.
- Reward: the article, the "Found finding_conch N" discovery card and a task_finding row. An identifier's "Authenticate" pays the guide's Rep and Money for each treasure. Unchanged, tested for a level 1 town treasure and a guarded level 3 suburb treasure.

## 5. Gaps from the earlier report

- Wreckage Drifters: added (section 1).
- Treasure effects:
  - Magical Flute (IDName00004403): right-click lures every live monster within 35 m to the player; 5 s cooling; refused at sea (guide line 213). Added.
  - Devil's Flask (IDName00004405, read as the guide's "Potion of devils" [low]): heals 100 HP, 5 s cooling, not used up [estimate]. Added. It is not on any dig spot yet; see "Remains".
- The seven guide items with no 0.70 treasure entry:
  - Female Chain helmet, Original Type of Musket, Raiden and Excalibur: 0.70 has no goods for them. The Excalibur Falchion name IDName00000378 exists but has no goods entry. Left out.
  - King's mask: possibly the Mask of Prince Lanting (IDName00004394) [low]. Not mapped.
  - Potion of devils: the Devil's Flask (IDName00004405) [low]. The effect is done; it is not mapped to a spot.
  - Axe of Minotaur: 0.70 has the Axe of Minotor (IDName00000477, in items.json). The ContentGen note was corrected; the axe is not mapped to a spot.
  - The art treasure "Da Vinci notebook" has no 0.70 entry either.
  The gear remaps would add guarded spots and change monsters.json, which other sessions are editing, so they were left for later.

## In game (Unity editor, server on 3800/3801)

Run on 2026-12-12 with the server from this branch on 3800/3801 and account `audittreasure`. Screenshots are not committed, because they show original 0.70 art; they are kept in the session scratchpad `treasure-shots/`.

1. Istanbul Offshore (1026003): 3 Drifters and 1 Wreckage Drifters are afloat. "Turn on fire automatically" on the Wreckage Drifters broke it up after a few volleys. The messages were "[System] You break up the Wreckage Drifters." and "[Gain] You receive 1 [Parchment Treasure Map Pieces]". This was the natural drop path, at its real rate, with no GM help.
2. Barcelona Treasure Hunter:
   - With 1 piece: "You carry no kind of piece six times over."
   - With 6 pieces and 50,000 silver: "Putting 6 pieces together costs 54 000 silver coins; you have 50 000."
   - With 300,000 silver: "Here is your treasure map: level 1", and 54,000 was taken. (5 of the 6 pieces were given by GM.)
3. Right-click on the map: dlgTreasureMap opened, showing Quanzhou Port with the skull mark and "1 Level Treasure Map".
4. Pamafes (Athens tavern) read a GM-given level 2 map for 200,000. The answer was "leads to Second Floor of Crete Maze (-113, -88)", and the window showed the maze with the mark.
5. Quanzhou Port:
   - Explore 15 m west of the cross: "Something is strange in the east." (20 SP).
   - Explore at the cross: "[Gain] You receive 1 [Dream Pool Essays]" and "[Upgrade] Treasure! You dig up the Dream Pool Essays (level 1 treasure)", with the discovery card.
6. The Quanzhou tavern keeper's "Authenticate" paid +1,413 reputation and +28,250 silver, which are the guide's values.
7. Istanbul Suburb: the Magical Flute (GM-given) gave "You play the Magical Flute: 13 creature(s) come to the tune." The goats and bellwethers within 35 m came and attacked; the ones at 37-38 m stayed.

Seen only in tests, not in game: a land piece in a spoils window (1 % is too slow to wait for), the level 1 reader refusal, the guardians (the earlier test covers them) and the Devil's Flask.
Look: the drifters used ordinary ship hulls with sails set, so they read as idle ships rather than wrecks. Fixed 2026-12-13: they float as the 0.70 cargo wreck (4000198 offshore, 4000276 on the world maps), see docs/sea-combat.md section 4b2.

## Tests

`tests/OpenVCO.Integration.Tests/TreasureHuntTests.cs` (run: `dotnet test --filter FullyQualifiedName~TreasureHuntTests` with VCO_CLIENT_PATH):
- `Pieces_make_a_map_that_is_authenticated_explored_dug_up_guarded_and_paid_for` (existing): 15 slate, level 2-3 maps, reading, hints, guardians, reward, flashing place.
- `Kill_and_drifter_pieces_make_a_level_one_map_that_is_dug_up_and_paid_for` (new): the upgrade curve; a goat killed by hand leaves a piece in its spoils window (the rate is lifted to 100 % for the test), while a fox under the level floor gives none; a Wreckage Drifter in 1026003 holds still and breaks up into 1-3 pieces; the hunter refuses too few pieces and too little silver; 6 pieces give a level 1 map for 54,000; the reader refuses it; Explore digs it up; the identifier pays; the Magical Flute brings a monster 20 m away and cools down.

## Remains

- Gear treasures that are not mapped: Devil's Flask, Axe of Minotor and Mask of Prince Lanting are not on dig spots, so the flask is GM-only for now. Excalibur, Raiden, Female Chain helmet, Original Musket and the Da Vinci notebook do not exist in 0.70.
- Not modelled: the effects of the Crystal Shoe, Golden Compass, Crystal Ball, Lamp and Pure Gold Mask; telescopes salvaged from drifters (0.70 ebooktask.ini EB030210 says telescopes "can be recovered from drifters", but 0.70 has only the telescope names IDName00004798-4806 and no item records, so there is nothing to drop); a count of Devil's Flask uses.
