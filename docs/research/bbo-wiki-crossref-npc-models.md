# NPC 3D models: dialogue portraits from the BBO-Wiki survey

Domain: the 3D model of every regular NPC (service, named and quest NPCs) and the dialogue portrait our client shows. The
ambient townsfolk (client `Runtime/World/Town`) are separate and not covered. Follows up the open item "NPC models: photo
review per role" in [bbo-wiki-crossref-merchants-world.md](bbo-wiki-crossref-merchants-world.md).

- **Evidence (generator input):** `data/game/research-070/bbo/npc_portraits_bbo.csv`. It has 839 rows, one per zone and
  NPC: the portrait id the survey's dialogue screenshots show, the number of sightings and one screenshot path in BBO-Wiki.
  It holds ids and names only, no pictures.
- **Producer:** `tools/analysis/npc_portraits.py`.
- **Applied by:** `tools/OpenVCO.ContentGen/Generator.NpcModels070.cs` (`ApplyNpcPortraitModels070`, the last NPC pass).
  Each changed NPC's `Source` says which portrait set it and what the model was before.
- **Portrait table:** `src/OpenVCO.Formats/Actors/NpcPortraits.cs`, shared by the generator and the test.
- **Test:** `tests/OpenVCO.Integration.Tests/NpcModels070Tests.cs`. Every NPC's portrait (`Photo`, else the model id)
  must be a client icon that belongs to its model.
- **Hand-made:** the Athens NPCs in `data/game/npcs.json`, plus three server-made NPCs, are fixed by hand (section 5).

## 1. Why the portrait is the key

The game shows the portrait of the model it draws. The dialogue portrait is `TEXTURES/interface/icon/<id>.tga`, and the
3D model is `ini/objects/<id>.ini` with the same id. The server sends both values in the NPC's `Model` and `Photo`
properties (`ClientSession.SendNpc`). So a portrait seen in a dialogue tells us the NPC's model.

The 0.70 client has **no NPC -> model table**. The model was server data. Outside the object inis, the only place the
client names people models is the `premodel` preload lists of 64 scene inis (`ini/scenes/<id>.ini`). Those lists say
which people a scene loads, but not who is who, and most are incomplete. Every model we used before this audit was
therefore a guess:

- service NPCs took "the model of the Athens NPC with this role" from the hand-made `npcs.json`, and the Athens models
  were themselves a permutation of the 0.70 Athens preload list;
- quest and story NPCs took a rotation over eight people (`Npc070Models`, `StoryPersonModels`).

There were 17 distinct models for 1,086 NPCs. Under the era rule (0.70 > 2007-09 sources > BBO), BBO may fill the model of
every NPC, because 0.70 defines none.

## 2. The 0.70 portrait <-> model table

From the client (`NpcPortraits.Load`, ini/objects/32*.ini and interface/icon/32*):

| | count |
|---|---:|
| people objects (3201xxx-3215xxx) | 490 |
| people portraits (icons) | 514 |
| portraits whose id is an object: portrait = model | 461 |
| objects with no icon of their own | 29 (e.g. 3211005, 32010141, 3201067, 3212009) |
| icons with no object (cannot be a model) | 53 (3204003, 3206048-3206089, 3207048-3207089) |
| look-alike groups (same body GM, head GM and texture folder) | 22 (e.g. 3201005 = 3211005; 3205125 = 3206125 = 3207125 = 3208125) |
| pixel-identical portrait groups | 13 (e.g. 3205103 = 3206103 = 3207103) |

- An object without an icon shows the portrait of a look-alike. For example, 3211005 is 3201005 with the "businessman"
  action set, so it shows 3201005's portrait (`NpcPortraits.PortraitOf`).
- The generator sets `Photo` only for such models. The server sends `Photo = npc.Photo != 0 ? npc.Photo : npc.Model`.
  None of today's NPCs needs it: every model now comes from a portrait id.
- BBO and 0.70 people icons are identical: all 514 ids exist in both clients and are pixel-equal. A BBO portrait id is
  therefore a 0.70 model id.

## 3. Evidence: BBO-Wiki dialogue screenshots

The survey (2026-12-15..17, 87 zones) saved 2,109 distinct dialogue screenshots (`survey.csv` kind `dialogue` and
`dialogue.csv` source/response images).

- **Matching:** the portrait is a 50x50 square at the top left of the dialogue window. It is the inner 50x50 of the 64x64
  icon, shown unscaled. `npc_portraits.py` searches a small window for the frame and compares the crop with every people
  icon.
  - 1,678 screenshots match one icon exactly (RMS error under 1 grey level; R5G6B5 rounding).
  - The other 431 show no portrait (shop and sub-panels), with RMS error over 29. There is nothing in between.
- **Grouping:** the run's zone (`zone.csv`) and the NPC name (OCR, snapped to the zone's Ctrl+P list) group the
  screenshots into 839 zone/NPC rows.
  - No NPC shows two different portraits.
  - The rows cover 50 0.70 places (82 survey zones; the 5 zones 0.70 lacks, such as Havana, only serve the "person" rule).
- **Spot checks:** the 3D survey photos were compared with the portrait for a few NPCs:
  - Athens Port Docker: bald man in an olive shirt = 3201016;
  - Istanbul City Warehouse Manager: white turban, dark cowl = 3202027;
  - Oslo City Guild Manager: white-bearded man in a white hood = 3202001.

## 4. How a model is chosen (generator)

For each generated NPC, in this order:

1. **scene**: a survey row with the same scene and the NPC's name. Role names are matched to the names BBO uses: Weapon
   Store = Weaponsmith/Blacksmith, Items Store = Item Seller/Alchemist, Tavern Keeper = Tavern Boss, Priest = Missionary
   [medium].
2. **port**: the same name anywhere in the same 0.70 place (a city NPC surveyed on the dock map, Seoul's two maps) [medium].
3. **person**: a named person seen in another port. Story people visit several ports (Edward, Ali, Hussein, Traveling
   Explorer). This applies only when every sighting of the name shows the same portrait [medium].
4. **family**: a service role not surveyed in this place takes the portrait that role has in the surveyed place whose set
   of portraits overlaps most with this place's set (Jaccard >= 0.2) [low]. Examples: the Hamburg Weapon Store takes the
   European 3201005, the Mozambique Bank Clerk the African 3203007, and taverns the 3201065 (Europe) or 3202004 (Arab
   ports) keeper.
5. Otherwise the model stays as it was: unresolved.

The model is the portrait's own object (`ModelOf`). The role defaults in `Generator.Npcs.cs` (`Roles`) now hold the
surveyed Athens faces, so an unresolved service NPC at least has the right Athens look.

## 5. Results

NPCs checked: 1,107 = 1,086 generated + 16 hand-made Athens NPCs + 5 server-made NPCs (Apothecary, 4 Pet Merchants). Event
NPCs from `events.json` are listed under unresolved.

| outcome | generated | hand-made / server | total |
|---|---:|---:|---:|
| **confirmed** by the NPC's own portrait (model was already right) | 38 | 2 (Athens Docker 3201016, Shipyard Boss 3201020) | 40 |
| confirmed by a look-alike port (family) | 5 (New World / Seville Shipyard Bosses 3201020) | - | 5 |
| **changed** by the NPC's own portrait (scene, port, person) | 590 (535 + 16 + 39) | 12 Athens + 2 Pet Merchants | 604 |
| changed by a look-alike port (family) [low] | 67 | Athens Master of Alliance, 2 Pet Merchants, Apothecary | 71 |
| **unresolved** (no portrait anywhere) | 386 | Athens Skill Tutor, event NPCs | 387 + events |

Distinct NPC models: 17 before, 112 after.

The 386 unresolved generated NPCs are:

- 20 Skill Tutors: 3201074 is in the 0.70 preload list of every city with a tutor that has a list (Athens, Seville,
  Barcelona, Genoa, Istanbul, Beirut, Alexandria, Tripoli, Madeira, Las Palmas). BBO has no Skill Tutor, so it was kept.
  This is the strongest 0.70 signal of the audit.
- 121 service NPCs in places the survey never reached, or reached with too little overlap for the family rule. These are
  the East Asian bank clerks and officials, the Asian and African tavern keepers, and the island and New World dockers and
  shipyard bosses. 91 of them changed model only because the role default moved to the Athens portrait (e.g. Bank Clerk
  3201005 -> 3201063).
- 245 quest, story, colony, event, Hurricane/Maya, tavern-guest and identifier NPCs whose names BBO never showed in a
  dialogue. They keep the rotation models.

0.70 preload cross-check: 195 of the 462 NPCs that stand in a scene with a preload list use a model from that list. The
lists are old and short (Lisbon lists 7 people), so a model missing from the list is not a contradiction.

### Examples

| NPC | before | after | evidence |
|---|---|---|---|
| Athens Tailor | 3201002 (a woman) | 3201012 | portrait in 4 Athens dialogues; the 3201002 woman is the BBO "Ursula" |
| Athens Bank Clerk / Blacksmith / Alchemist / Trader | 3201005 / 3201063 / 3201064 / 3201022 | 3201063 / 3201005 / 3201110 / 3201064 | Athens dialogues (all four are in the 0.70 Athens preload) |
| Athens Ares / Adventurer / Merchant Guild masters | 3201043 / 3201014 / 3201046 | 3205125 / 3205127 / 3205136 | Athens dialogues; 0.70 preloads 3205125-3205136 in Athens and Istanbul |
| Istanbul City Warehouse Manager, Guild Manager, Official | 3201013, 3201071, 3201071 | 3202027, 3202038, 3202017 | Istanbul dialogues (Ottoman faces) |
| Beijing Weaponsmith, Warehouse Manager, alliance masters | European faces | 3205021, 3205019, 3205132-3205135 | Beijing dialogues |
| Oslo / London / Amsterdam Bank Clerk | 3201005 | 3202042 | BBO puts the turbaned clerk in every European bank |
| Edward (story, Lisbon/Beirut/Bordeaux) | rotation | 3201036 | London City dialogue (same person) |
| Langer (Athens Port, novice line) | Docker model | 3201013 | Athens Port dialogue |
| Mozambique Bank Clerk | 3201005 | 3203007 | family: Accra/Cape Town/Dakar clerks [low] |

## 6. Hand-made and server-made NPCs

- `data/game/npcs.json` (Athens, ids 101-130): Bank Clerk 3201063, Warehouse Manager 3201013, Guild Manager 3201071,
  Blacksmith 3201005, Alchemist 3201110, Tailor 3201012, Trader 3201064, Official 3201071, Adventurer 3205127, Ares
  3205125, Merchant Guild Master 3205136, Priest 3201048 (Athens Church). The Master of Alliance takes 3205126: the Athens
  one answers with overhead speech and has no portrait; 3205126 is the 0.70 Athens preload and every surveyed city's. The
  Skill Tutor (3201074), Docker and Shipyard Boss are unchanged.
- Pet Merchants (`PetMerchant.Model` default): 3201013 -> 3201110, the Athens and Cape Town Pet Merchant portrait.
- Apothecary (server-made, Athens): 3201064 -> 3201110, the Alchemist's look.
- Event NPCs (`GameEvents.NpcModel` 3201046): unchanged, no evidence.

## 7. Client side

`NpcDialogPanel` loads `interface/icon/<Photo>.tga` at run time, falling back to the model id. The server now sends
`Photo` from `NpcDefinition.Photo` when it is set. No client change was needed: every portrait the server sends is the
model's own icon. Editor check: section 8.

## 8. Editor check

Editor play mode on our own server (regenerated data), 2026-12-17. I talked to 11 NPCs in Athens, Istanbul and Beijing,
and each time the dialogue portrait, the target-frame portrait and the 3D model on screen were the same person:

- Athens: Tailor 3201012, Bank Clerk 3201063, Blacksmith 3201005, Ares Warrior Alliance Master 3205125.
- Istanbul: Warehouse Manager 3202027, Guild Manager 3202038, Official 3202017, Blacksmith 3202014.
- Beijing: Weapon Store 3205021, Warehouse Manager 3205019, Ares Warrior Alliance Master 3205133.

Screenshots are in `<workspace>\audit-shots\npc-models\` (not in git). One thing showed up that is not
a model problem: the Istanbul Warehouse Manager stands on a balcony above the street (Y 7.5), which is where the
standing-ground pass put it.

## Open items

- 121 service NPCs and 245 named NPCs have no portrait evidence. A survey of the East Asian ports (bank, official,
  tavern), the islands and the New World yards would settle most of the service NPCs.
- Event NPCs (`events.json`) and the colony ministers share one model; BBO shows none of them.
- `premodel` lists: a later pass could use them to rule out models in the 64 scenes that have one.