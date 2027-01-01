# Content sources: generated world data

`tools/OpenVCO.ContentGen` extracts world facts from the original 2007 client install (beta 1.21) and from two fan
sources into JSON under `data/game/generated/` (client facts) and `data/game/fan/` (fan fact tables). The emulator
merges the generated files **under** the hand-made `data/game/*.json`: a hand-made entry always wins.

No client asset is copied. The generated files hold derived facts only: ids, positions, names, links, counts.
The C++ reference server (`vco-game-server`) was not used as a data source.

## Running it

```
dotnet run --project tools/OpenVCO.ContentGen -c Release -- generate --client "<install>/voyage"
# fan tables, from pages downloaded once (not committed):
dotnet run --project tools/OpenVCO.ContentGen -c Release -- fan-gamefaqs <faq.txt> data/game/fan/gamefaqs-vken85.json
dotnet run --project tools/OpenVCO.ContentGen -c Release -- fan-fandom-goods <parse.json> data/game/fan/fandom-trade-goods.json
```

`generate` defaults to `--out data/game/generated`, `--fan data/game/fan` and `--game data/game` (it reads the hand-made
files to avoid duplicates). The output is deterministic: two runs give byte-identical files. Every file starts with a
`Header` (generator, `Version`, client, sources). `summary.json` has the counts and the notes of the last run
(unresolved marks, fan names with no client match, scenes without a walk patch).

Rerun the generator after changing a hand-made file, so that the generated files drop what the hand-made data now covers.

## Client sources

| Client file | What is extracted | Output |
| --- | --- | --- |
| `resource/ini/scenes/<id>.ini` (207 scenes) | Header flags (`SEA`, `CITY`, `ISLAND`), the `premodel` list (creature models 33xxxxx preloaded in the scene: spawn hints), the `walk_patch` model and the main model | `scenes.json` |
| `resource/MODELS/scene/.../walk_patch.GM` | Walkable triangles: ground height (Y) for every NPC, link and spawn point, the scene's default spawn (median vertex, the server's own rule), random ground points for monsters | heights in all files |
| main scene GM of sea scenes | Bounds centre of the land model, which tells open sea from shore when placing offshore exits | `scenes.json` `LandCenterX/Z` |
| `resource/ini/window/map/<id>.ini` (215 maps) | Scene name key, minimap frame, and the **named map marks**: service NPCs, exits ("To Genoa Port", "go ashore", "Sail Off"), buildings (tavern, church, mosque) and gathering areas, with X/Z world positions. On the two world maps (1000001, 1000003) the marks are the ports' positions on the high seas | `scenes.json` `Marks`, `scenelinks.json`, `npcs.json` |
| `resource/UI/lang/china/mapped/namelist.idres` | English names for every `IDName...`/`NEW_...` key (9418 strings; the GBK `mapped.ini` has the Chinese ones). 0x03 is the client's space | `strings.json`, all names |
| `resource/ini/window/switchscene.ini` `[selectpic]` | Loading pictures per scene (cave, prison/coop, launch), used to name unnamed scenes | `scenes.json` |
| `resource/ini/objects/33*.ini` (152 creature models) | `MODELNAME` (name key), `ANIMATION`, `HEIGHT`, `RADIUS` | `monsters.json` `Creatures` |
| `resource/ini/window/buyview.ini` | The 114 trade goods (bales): item key and `BaleIcon`. The server's photo id is `BaleIcon - 10000` (checked on all 6 hand-made trade goods) | `items.json`, `catalog-items.json` |
| `resource/ini/window/Tasks.ini`, `task.ini` | Quest journal entries (74: category, caption, demand) and short task titles (858) | `catalog-quests.json` |
| `resource/ini/window/makingitem.ini` | 712 craftable items with their requirement lines | `catalog-recipes.json` |
| `resource/ini/window/skill.ini` | Skill window layout (42 skill keys) | `catalog-skills.json` |
| `resource/ini/shipinfo.ini` | 40 hull models: size, speeds, fishing net | `catalog-ships.json` |

The catalogues (`catalog-*.json`, `strings.json`) are reference tables; the server does not load them yet.

### How the client data becomes server data

* **Scene kinds** (`city`, `dock`, `offshore`, `suburb`, `island`, `interior`, `instance`, `ocean`) come from the id
  pattern (`xx001` city, `xx002` dock, `xx003` offshore, `xx999` suburb, `xx004/006/007` tavern/church/yard, 1000xxx
  high seas, 19xxxxx prologue) checked against the map name. The **place** of a scene (port or island) is its name
  without the kind word ("Genoa Port" -> Genoa); groups 1508/1509 hold two islands each and are split by suffix.
* **Exits**: every exit mark is resolved by its text to a scene of the named place and kind ("To Alexander Suburb",
  "Go to the City", "go ashore" -> the dock, "Sail Off" -> offshore). The traveller arrives 4.5 units from the mark in
  the target scene that leads back. Exits whose text names no scene (caves, maze floors, the Beijing mausoleum) are in
  `Curated.ExitText`/`ExitIndex`.
* **Exits at their world pins** (`Generator.ExitPins070.cs`): the town map leaves out part of the exits; the world chart
  (`ini/window/map2/<scene>.ini`: `wx`, `wz`) pins them exactly (the pyramid entrance, the gates of Beirut Suburb, the exit of
  Goree). An exit with neither a mark nor a pin must be named in `Curated.ExitsWithoutPlace`, or the generator stops. Who comes
  through a gate arrives beside the gate back, who comes from the sea beside the Docker [our rule: the client files hold no
  arrival points]. A town-map mark is a whole number read off a small picture: more than 3 m from the pin of the same exit, the
  pin counts. Where several gates join two places, each has its own gate back (`Curated.GatePairs`; Beijing's by their names).
* **Arrivals in the open** (`Curated.ArrivalSpots`, 37 ways): the visible geometry shows bushes, stalls and walls the walk patch
  does not know. Nobody arrives inside one, in the light of a door or face to face with someone, and the gate he came out of is
  in sight (`ArrivalViewTests`; three arrivals stand free but do not see it). Town guards keep 1.8 m off every arrival
  (`CityGuards.ArrivalClearance`) [estimated]. Semarang Suburb: 12 m from the gate, toward BBO's spot [estimated].
* **Rings on the minimap and the town map** (`src/OpenVCO.Formats/Ui/ExitRings.cs`, client `UI/MapGates.cs`): 0.70 draws the exits
  from the marks of `ini/window/map`. The client compares them with the gates the server sends: a gate without a mark gets a
  ring (Istanbul City's southern gate, the pyramid, Beirut Suburb), a mark more than 3 m off moves to its gate (Semarang
  Suburb 96 m, Mogadishu Port 376 m). A tavern or church icon or the Docker beside the door is its sign. The original client
  shows its own marks unchanged.
* **Checked against BBO** (2026-12-25, `docs/research/bbo-exits.csv`): the BBO server sends the position of every door, and the
  first position after a scene change is the arrival. Of our 239 exits from town-map marks 153 have a BBO door: 128 within 3 m,
  144 within 6 m. In 38 of 55 ports people come ashore within 10 m of where we land them; where BBO lands them elsewhere (Genoa,
  Alexandria, Tripoli, Crete, Bordeaux, Semarang, Quanzhou, Zhigu) we keep the Docker, as the 0.70 player asked who reported it.
  BBO is another edition: 0.70's own marks and pins come first.
* **Buildings**: a city's "Tavern" mark leads into its `xx004` interior, "Church"/"Mosque" into `xx006`.
* **Sea**: the docker sails off to the offshore scene (a `Sail` link; sailing back comes ashore at the docker). The
  offshore berth is the "go ashore" mark, else the origin where the server already puts ships; 150 units out to sea
  (away from the land model) is the exit to the high seas, which lands next to the port's world-map mark. That mark
  leads back to the offshore berth. Ports without an offshore scene sail from their "Sail Off" mark or next to the docker.
* **Both ways**: when the client marks no exit back, a reverse link is placed 5 units from the arrival point (sea: 25)
  ("Evidence": "reverse of link N"). Links are kept clear of each other and of NPC marks.
* **Offshore landing**: an offshore scene without a "go ashore" mark (34 of 42, Istanbul included) gets a "Go ashore"
  link (radius 15) 30 units from the berth toward the land model, so it can be sailed into; it lands beside the docker.
* **Scenes entered by the server** (`Curated.EnteredByServer` + prologue instances 19xxxxx + the test copy 1999001): the
  prologue moves players into its instances, the guards take murderers to Athens Prison 1024005. No entrance is
  generated into them (they used to get 19 invisible walk-in teleports ringing the Athens Port spawn, and the prison a
  synthesized "To Athens Prison" next to the King in Athens City); they keep a way out (the prison its Iron Door, the
  instances a fallback exit to Athens Port).
* **Reachability**: other scenes no mark leads to get a fallback entrance from their place's suburb/city/dock. On land
  these are **door objects** (model 4000190, radius 0: clicked, never fired by walking past the spawn they ring); at sea
  walk-in circles. They carry `"Evidence": "fallback: ..."`.
* **Exit markers stand on the ground** (`Generator.MarkerGround.cs`, the last pass): a land exit whose mark lies in a wall
  or beside the walk patch (40 of 358; the Quanzhou Port tavern) moves to the nearest place where a person can stand and
  that the scene's arrivals reach, with a metre of room for the ring of light when there is some within 3 m; its height is the walk patch
  under it. Marks already on open ground stay. The client sets a marker on the walk patch too; with none under it, it kept
  the height of the scene the player had just left (client `WorldController.Leave`). Triggers are circles on the map and
  have no height. `ZoneMarkerGroundTests` checks every land exit.
* **NPCs**: every service mark becomes an NPC with the services of its role (bank, warehouse and mail, skill tutor,
  guild, smithy/weapon store, alchemist/items store, tailor, trader, official/nobility, the four alliances, docker,
  shipyard, priest). Model and option texts are those of the hand-made Athens NPC of the same role. Tavern keepers stand
  in the tavern interior (or next to the tavern mark). Skill tutors of the five newbie ports stop sub-skills at level 3
  (FAQ). Each NPC has a `Source`; each shop a `ShopSources.Stock`.
* **Monsters**: see the fan sources below; positions are random ground points (seeded per scene and model) at least
  12 units from every mark, link and NPC.

## Fan sources (server-only gaps)

| Table | Source | Used for | Confidence |
| --- | --- | --- | --- |
| `data/game/fan/gamefaqs-vken85.json` | VKen85, *Voyage Century FAQ v0.20*, Jan-Feb 2007, https://gamefaqs.gamespot.com/pc/936963-voyage-century/faqs/46352 (fetched through the Wayback Machine: https://web.archive.org/web/2010id_/http://www.gamefaqs.com/pc/936963-voyage-century/faqs/46352; GameFAQs and Neoseeker refuse automated requests) | Per-port **trade goods with observed buy prices**, **smithy/alchemist/item store/tailor/shipyard stock**, **enemies in ascending strength**, for 42 ports | medium: same era and region as the 1.21 client; prices are what one player saw |
| `data/game/fan/fandom-trade-goods.json` | Voyage Century Wiki, *List of trade goods*, https://voyagecentury.fandom.com/wiki/List_of_trade_goods (MediaWiki `api.php?action=parse`; the HTML pages answer 402 to bots), CC BY-SA | Trade-good **levels**, and trader stock for ports the FAQ does not cover | low-medium: the wiki documents later versions (2009-2023); only cities present in the 1.21 client are used |

Only facts (names, numbers, lists) are kept; the page texts are not committed. Rows carry their source in the generated
files:

* `items.json` `Sources[key]`: bale icon, price source (`median of N FAQ buy price(s)` or `estimated from level L`).
* `npcs.json` `ShopSources.Stock`: the FAQ list used (with matched/unmatched counts) or `fallback: copy of hand-made
  Athens ... stock [low]` when the fan list names no item the server catalogue knows.
* `monsters.json` `Source`: FAQ enemy rank, model evidence (client name or curated), level band and stats formula.

### Server-only rules chosen here (all low confidence)

* **Goods prices**: median of the FAQ prices of that good over all ports; goods the FAQ never prices get the median FAQ
  price of their level, else `30 + 45 * level`. Weight is 1 like the hand-made goods.
* **Monster levels**: a band per region (`Curated.Tier`: newbie ports 0, Mediterranean/Atlantic 2, north and pirate
  isles 4, Far East 6, instances band + 2), plus 0-2 along the FAQ's strength order. The last enemy of a list of four or
  more is a boss (1 spawn, x3 HP). Stats: `HP = 25 + 20L + 6L^2`, `Attack = 4 + 5L`, `Defence = L`, `Hit = 85 + 4L`,
  `Dodge = 5 + 4L`, `Gold = 10 + 15L + 5L^2` (anchored on the hand-made Athens monsters).
* **Spawn counts**: 4 per enemy type (premodel hints 3, bosses 1). Dungeons and suburbs have more since 2026-12-26: "Fuller dungeons and
  suburbs" at the end.
* **Aggression**: creatures in `Curated.Passive` (small animals) never attack first; others do from level 2.
* **Where enemies live**: the port's suburb; crabs and turtles on the dock; ports without suburb in `Curated.EnemyScene`.

### Determinism

Two runs of `generate` over the same install write byte-identical files (checked with `diff -r` of two output folders).
Randomness is seeded from content ids (monster spawns, discovery spots, story NPC spots); story NPC models were picked with
`string.GetHashCode()`, which .NET randomises per process, so `npcs.json` changed on every run: they now use a stable
FNV-1a hash of the person's name (`Generator.Story.cs` `StableHash`).

## Curated tables (`tools/OpenVCO.ContentGen/Curated.cs`)

Facts read from the client whose meaning cannot be derived mechanically; each table states its evidence:
scene names the map files get wrong (1521001 is Tortue, not Athens), place aliases (Alexandria = "Alexander",
Limnos = Lemnos), exits without a scene name, instance entrances without a mark, the two ocean passages (no
boundary data in the client: Cape of Good Hope, Birthplace/practice seas), the Korean islands (no world-map mark),
the mark-text -> NPC role table, creature names for models whose name key only has a GBK comment (translated) or that
the hand-made monsters already name, fan enemy name -> model (humanoid enemies such as Vikings, pirates, samurai,
goblins and fox spirits have no client name: their models are a **guess**), and instance populations.

## How the server merges it

`src/VoyageCentury.Core/Data/GeneratedContent.cs`, called from `GameData.Load`, `SceneLinks.Load` and `ItemCatalog`:

| Data | Hand-made wins when |
| --- | --- |
| NPCs | same id, or same scene and (same name or within 6 units) |
| Monsters | same id, or the same model already placed by hand in that scene |
| Scene links | same id, same (scene, target) pair, or a hand-made link within 4 units in the same scene (e.g. the Athens tavern door that the hand-made data keeps closed) |
| Goods, item properties | same item key |

Object ids: hand-made content < 1000, generated NPCs 20000+, scene links 50000+, monsters 100000+. Player sessions now
get ids from 1,000,000 (`World.FirstSessionObjectId`) so they never collide with content.

## Counts (2026-12-04)

| | Before (hand-made) | After (hand-made + generated) |
| --- | ---: | ---: |
| Scenes known / reachable by links | 207 / 5 (Athens only) | 207 / 207 from Athens Port |
| Scene links | 9 | 403 |
| NPCs | 16 | 622 |
| NPCs with a shop | 6 | 271 |
| Monster spawns | 25 (2 scenes) | 477 (40 scenes) |
| Goods (items.json) / item properties | 382 / 425 | 490 / 533 |
| Runnable quests | 7 | 705 (7 hand-made + 698 generated: 593 city/novice/prologue, 99 story steps, 6 May Day tasks) |
| Crafting recipes | 8 | 421 (8 + 413 generated) |
| Discovery spots | 0 | 1395 (558 with a logbook item) |
| Gathering nodes / loot tables / market ports / shipyards | 0 | 59 / 42 / 41 / 44 |

## Known gaps

* Positions of NPCs in scenes whose map marks no services (islands such as Sardinia, Cyprus) and the service list of
  Venice (no skill tutor mark) follow the client exactly, so those places have fewer services.
* Humanoid enemy models and every server-only number above are guesses until better evidence appears (later clients,
  archived IGG guides).
* The ocean passages and offshore exits are inferred; the real client asks the server where the sea edges are.
* Quests: objectives and rewards of city tasks are inferred from their titles (see "Gameplay content"); story quests
  are talk-only chains (see docs/pvp.md "Story quests and events").
* Four maps exist by name only: Pyramid 1032020, Genoa 1018009, Barcelona 1016008 and 1016013. Their scene files point at model
  folders that neither 1.21, 0.70 nor BBO has, and BBO shows no door to them. Until 2027-01-01 invented doors led there, onto
  bare sea. Nothing leads there now (`DropInventedDoors`); who was saved there stands outside the old door
  (`SceneLinks.Closed`). The same holds for two maps with ground that were never meant to be entered: 1001000, the harbour of
  the login screen, and 1058022, an empty copy of a coast. The generator invents no door any more: it reports a map without an
  entrance, unless `Curated.OurEntrances` names it.

# Gameplay content (Milestone 6 part 2)

The same generator also writes the gameplay tables. The server loads them through `Data/Quests.cs` (`QuestBook`),
`Data/Recipes.cs` (`RecipeBook`) and `Data/Gameplay.cs` (`GameplayData`); hand-made files still win. Every quest, recipe,
node, port and shipyard carries a `Source` string with a confidence mark: **[high]** read from the client, **[medium]**
a fan source of the same era or a match between client and fan data, **[low]** a rule chosen here.

## Sources

| Output | Client files | Fan sources | Notes |
| --- | --- | --- | --- |
| `quests.json` (593) | `ini/window/task.ini` (ids, titles; 6/7/8/9xxyy = Ares Warrior Alliance / Merchant Guild / Master of Alliance / Adventurer Alliance tasks of city 10xx), `npc_menu/*.ini` + `NpcMenuStr.ini` (dialogue keys), `newplayertask.ini` and `task_npc.ini` (prologue steps and actors) | `fan/fandom-merchant-tasks.json` (wiki *Merchant Tasks*: goods, quantities, purchasing level, rewards; 99 tasks matched by city and order, the names agree with task.ini) | Dialogue text is **not** copied: quests store keys (`NpcTxt00001115`, `task:1104`, `tutorial:3`) that `Data/ClientText.cs` resolves from the user's install at run time, with a short fallback sentence written here |
| `recipes.json` (413) | `ini/window/makingitem.ini` (skill, level, materials; English requirement lines parsed, number words up to "hundred"), `stuff.ini` / `stuffmap.ini` (metal, timber, cloth materials and photos) | - | 299 of 712 client recipes are skipped: 252 unknown products (guns, later uniforms) or skills, 47 with materials the server has no item for (armour pieces used as materials, a few herbs). makingitem.ini's "Middling/High Grade/Classy Cold Iron\|Eaglewood" are the namelist's Secondary/High-level/Superior grades and "Level N/Superfine Cloth\|Hat Model" its "Level N/Superfine Mould" [low]; cold iron and eaglewood are mining/timber yields (levels 3-10), moulds are sold by tailors [low]. Quality variants (Light/Broad/High-level/Accurate/Rapid-fire X) copy the base item's photo and props [low] |
| `discoveries.json` (1395) | `ini/window/finding_*.ini` (id, name, grade), namelist "… Discovery Logbook" items | GameFAQs VKen85 (exploration rules) | Spots placed near ports by grade band [low]; see docs/pvp.md |
| story/event quests in `quests.json` | `task.ini` 401-546 step texts (highlighted names), `Tasks.ini` May 1st tasks, namelist hdnpc51xx | - | see docs/pvp.md |
| rams and hooks in `items.json` | namelist names | fandom *List of rams* (levels, force, prices, ports) | see docs/pvp.md |
| `resources.json` loot (42 tables) | namelist drop items (`IDName00004617-4669`, fangs/stings/teeth), creature names | - | Signature drops by creature-name keyword (`LootByKeyword`, curated [low]); level tiers `tier0..10` give meat, hides and a healing potion. Drops go straight into the killer's bag (the FAQ: land drops were owner-protected) |
| `resources.json` nodes (59) | map marks *Mining District*, *Timber Felling District*, *Agricultural District* (17 marks), offshore scenes (42 fishing grounds), `finding_plant.ini` (crop grades) | GameFAQs VKen85 (what each gathering skill does) | Yields: the 11 ores and 10 logs of the namelist by key order, crops by grade, fish [low]. A yield of level L needs skill level 1 + 10(L-1) |
| `economy.json` (41 ports) | trader stock (npcs), world-map port marks of 1000001/1000003 (positions) | GameFAQs VKen85 observed buy prices per port | Price model below |
| `shipyards.json` (44 ports, 30 ship types) | Shipyard Boss NPCs, `ini/shipinfo.ini` (hull models, sizes), namelist ship names (IDName00004715-4745), hull folders `MODELS/object/ship/<model>/` (mast parts 22111NN/22112NN, 22114NN, 22117NN) | `fan/fandom-ships.json` (wiki *Ship* class table + one page per ship: class, level 1-10, rebuild ports, rebuild silver; MediaWiki API, 2026-12-04) | Rebuild/parts tier = 2 + region band [low]. **Ship catalogue per port** (`Ports[].Ships`, `Ships[]`): the starter plus every ship whose rebuild ports include the port. Ports and rebuild silver come from the 2007 research table `data/game/research/sec4_ships_and_rebuilding.json` (RESEARCH_REPORT_2007.md 4.2: VKen85, Tristan's guide, 17173; high) where it has the class and level, else from the wiki (ships whose page has no list take the same-level battle ship's ports [low]); level 10 silver conflicts (Tristan 4.5M vs VKen85/wiki 45M; the research row's 4.5M is used); levels 10.5 have no 1.21 namelist name; ports no list names (Genoa, Corsica, Jejudo, Ulleung, Tortue) sell the three level-1 ships [low]. Hulls: the 7 hand-made ships keep theirs, the other 23 take unused shipinfo.ini hulls in size order [low]. Price = 2 x wiki rebuild silver, min 3000 [server]. The 2007 GameFAQs FAQ saw only the starter for sale everywhere (ships were rebuilt): selling the others is a server choice. "Fast armed Raiding Ship" (IDName00004733) has no wiki page and is not sold |
| `skills.json` | `skill.ini` / namelist (17 skills) | fandom *Character skill* (categories), GameFAQs (caps 31/100, 7 promotable skills, newbie tutors stop sub-skills at level 3) | Catalogue only: lessons, prices and stunts stay in `Sessions/ClientSession.Skills.cs` (unchanged) |

## Quests

* **Prologue** (task.ini 24100, 1101-1109, 24101; `/prologue` starts it): Mystic Captain, Crew and Shipyard Boss on the
  practice deck 1900002 (names from `task_npc.ini`, models reused from the hand-made Docker/Shipyard Boss, positions near
  the scene spawn [low]); talk steps in the order of `newplayertask.ini`; 24101 hands over *Letter from the Mystic Captain*,
  sails to Athens and is delivered to Langer at the dock. Cannonballs (1108) are ship ammunition, so that step completes on
  talking [deviation]. New characters still start in Athens; the prologue is opt-in.
* **Athens novice line** (1000-1006, giver Langer): the order and texts of `npc_menu/npc02421.ini` (see the Trader, repair at
  the Shipyard Boss, 500 silver, earn 10,000 silver, Voyage 11, sink 10 pirate ships, apply for a Social Status). Only 1000
  has a client task id; 1001-1006 are server ids, so the journal shows no title for them [gap]. 1000 opens after the
  prologue or after the hand-made Docker quest 44.
* **City tasks** (6/7/8/9xxyy: 578 of the client's 602; 4 are hand-made, 20 have no giver NPC or objective): each city's tasks form a chain (each needs the
  previous one). Objectives from the title [low]: a local monster's drop named in the title -> bring 5; a local monster or a
  hunting word -> kill 6 (1 for a boss); pirate/smuggler/sea words -> sink 3+ pirate ships; letter/escort/goods words ->
  deliver a parcel to the same alliance in the nearest port; legends/expeditions/discoveries -> visit a suburb, island or
  instance; merchant tasks -> bring goods (wiki facts, else a good of a near port); labour tasks -> the 0.70 journal step's
  articles and counts with the IGG/sfvc/vcwiki rewards and the producing skill's EXP (research-070/labour_quests_070.csv,
  Generator.Labour070.cs; docs/research/bbo-wiki-crossref-quests.md section 7). Rewards scale with the region band [low]; the wiki's merchant rewards (later versions, up to millions) are capped
  to twice the goods' value.
* Kinds: Talk, Kill (monsters and sea NPCs by name), Bring (bag + cargo), Visit, Deliver, Earn, Skill, Rank; prerequisites,
  skill minimums (merchant tasks: Purchasing), reward items, follow-ups (`Next`), `TravelTo`. Quest options are
  `1000 + index` in NPC dialogue (opens the task's details: the giver's words, "Task: ...", the level gate, the reward,
  Accept = `20000 + index`, Decline); a list shows ten tasks a page, "More tasks..." = `30000 + page`, the most demanding
  the player qualifies for first and the gate in the title ("(Lv 20+)"). Options are signed 16-bit on the wire.
* **0.70 board audit** (`Generator.QuestBoard070.cs`, 2026-12-09) [server]: the journal entries whose giver the client does
  not name used to pile onto the Athens Profession Mentor (Verne, 427 tasks, 231 open to a new character) with a flat
  10,000 silver / 400,000 EXP. Now: steps nobody can finish are taken off the board (an article with no source, a monster
  no scene has, an exchange whose prize is not in the catalogue, a bare "report back" that paid out at once: 98); the rest
  go to the Athens NPC of their trade (fights: Ares Warrior Alliance Master, trade goods and silver: Merchant Guild Master,
  levels and travel: Adventurer Alliance Master, crafted and gathered articles: the Mentor), are gated by the level of what
  they ask for (the monsters' level - 2, the recipe level, the gathering level, the dropping monster's or instance's level)
  and paid by it (25 kills' EXP of that level, 1,000 + 400 silver a level). Festival tasks (New Year, Spring Festival,
  Valentine's, Women's Day, Easter, Children's Day, Dragon Boat, Halloween / Costume Day, Thanksgiving, Christmas) are
  offered only in their season, whoever gives them. 92 summary-only offers ("Demand: Stone of Wind.") got a written text.
  Researched givers win over the trade guess: `data/game/fan/quest-givers-070.json` (from RESEARCH_REPORT_QUEST_GIVERS.md:
  0.70 ebooktask.ini EB030403-07 and namelist.idres NPC blocks, 2007-2008 guides; 177 high, 36 medium) puts the 1.9-1.15
  sets and the World Expedition on their own NPCs in their own cities (the four ability instructors of Seville, London,
  Dakar, Madeira and Las Palmas, the Costume Day and Imperial's New Clothes NPCs, the Lisbon warlocks, the Traveling
  Explorer of every stop...), placed at the scene's map mark or near its spawn [position low]. The report's scene ids were
  re-resolved by city name where they named another port (e.g. "Dakar 1039002" is Accra). A researched "report" step whose
  chain moves on to another NPC becomes "find that NPC". The gates and rewards of the unnamed entries stay [server].

## Gathering, crafting, skills

* `Search` (and `Gather`) next to a node: needs the skill and one of its tools (the tutor's *Inferior* tool or better),
  costs 2 SP. Mining, timber felling and fishing roll every 12 s. Planting stays at 2.5 s.
  See [collection mechanics, sources and location grades](gathering-070.md). Without a node `Search` keeps its old message.
* Crafting: recipe skill and level from makingitem.ini; success 70% at the required level +5% per level above [low]; a
  failure spoils half of each material. Mining and Timber Felling refine ore -> metal and logs -> timber (makingitem.ini).
* Skill tutors: every city's tutor (generated from map marks) teaches the existing lesson list; the five newbie ports stop
  sub-skills at level 3 (FAQ). Learning costs, caps (31, 100 after promotion, 7 promotions) and noble titles (12 ranks,
  reputation/amity/fee) are the server's existing rules.

## Port market

Trade goods have a base price (median FAQ price). At each port:

* **Buying** from the trader costs the local price (the FAQ's observation at that port, else the base), raised by recent
  purchases there and lowered 1% per 10 amity (max 10%), then the Eloquence discount: 10% (EconomyRules.TradeDiscountPercent;
  TradeDiscountByGood can set another size per good, empty by default) when 10 x the goods' Level < Eloquence + 5. Rule and
  size are the 0.70 client's: UILogic_Main.dll dlgBourse.c (0x1003ab60) makes that test and writes numtostring.ini
  [DlgBuyBale] 7 "10% Discount" in green on the goods cell (and [DlgBuyBale] 8 on a cabin cell of such goods, whose sale
  gets the Eloquence bonus). After each purchase or sale the shelf, GoodsInfo / GoodsDiscount and the cabin prices are re-sent.
* **Selling** where the good is produced pays 80% of the local price. Elsewhere the base price plus a premium of
  10% + 80% per 1000 world-map units from the nearest producing port (cross-map 1500 units, max 120%), lowered by recent
  sales there (2 permille per unit, max 40%, recovering 20 units per minute), +1% per 10 amity, then the Eloquence bonus and
  the 1% tax. Market pressure is shared by all players and kept in memory.
* Plausibility: Athens bananas (26) sell for 29 in Istanbul (99 units), 31-32 in Alexander/Beirut/Genoa (~200 units, +20%),
  37 in London (+40%) and 56 in Tortue (+115%, the integration test's route). The FAQ notes trade near the birthplace is
  easy money; long routes pay more but cost provisions and risk pirates.

## PvP, sea battle, exploration, events

Enforced by the server since this pass: see [pvp.md](pvp.md) (official 2007 FAQ rules for PK, prison, pirates; sea PvP,
ramming and grappling; telescope exploration; story quests; May Day tasks; pets). Guild wars stay a TODO.

## Gameplay gaps

* Story quests are talk-only; 25 of 58 stories have no highlighted people and stay catalogued; the Tortue and stunt tasks
  of Tasks.ini, the May Day stone tasks and the Christmas elk hunt are not runnable (no data for their items).
* Objectives and rewards of city tasks, loot tables, node yields, raw-material photos (ores and logs use the photo of their
  refined metal/timber, ship parts a generic one) and the market constants are server rules [low].
* Cooking does not exist in the 1.21 client (no skill, no recipes).

## Playthrough fixes (2026-12-04): early economy and starter kit

The Unity playthrough found a new captain could neither wear the starter Old Cutlass (破旧短剑, a sword: NeedSkill
SKILL_SWORD) nor afford a lesson (5,000-18,000 silver against 1,000). Fan sources (web search 2026-12-04; the pages
themselves refused automated fetches):

* IGG community guide "Lesson 7: Novice Task": sinking the pirate on the way out pays 1,000 silver; the Messenger Task
  (the Mystic Captain's letter to the dock NPC) ends with **3,000 silver** -> quest 24101 "Letter for Langer" pays 3000
  (Generator.Quests.cs) [medium].
* StrategyWiki "Level 1 Warrior Quests" and an IGG forum guide: Athens Battle Alliance "Crab Pincers", 8 pincers for
  **8,000 silver** -> hand-made quest 62401 pays 8000 (was 160) [medium].
* Starter weapon: a character with no weapon skill gets the starter weapon's skill at level 1 (SKILL_SWORD for the
  cutlass; ClientSession.Skills.cs `GrantStarterWeaponSkill`) [deviation: no source says how 2007 handled it].

* Tutor tools: learning mining, timber-felling or planting hands over the basic tool only to a pupil who owns none (a
  bought Timber-felling Axe got the free one stacked onto it, Amount 2, which the client showed as one until relog).

Start 1,000 + Messenger 3,000 + Langer 500 + Crab Pincers 8,000 = 12,500 silver: the first weapon (7,000) or gathering
(5,000) lesson is affordable from the newbie quests. Lesson prices are unchanged. (Since 2026-12-17 every lesson costs 1,000,
the BBO live tutor's fee, by the user's decision: docs/research/bbo-wiki-crossref-skills.md.)

## NPC sea combat (`data/game/seacombat.json`, 2026-12-04)

Hand-made; details, rules and confidence per fact in docs/sea-combat.md.

* **Client** (beta 1.21): pirate rank names (ship captains IDName00005019-5031), ship-name pattern *region + rank +
  Smuggling/Raiding/Armed Ship* and "goods level picks the pirates" from task.ini, the ten "... Battlefield" names
  (IDName00006060-6110), pirate kings/flagships and named gangs (namelist.idres), "BOSS Class One/Two/Three Cannons"
  (IDName00000580-582); no sea instance scene exists (scene INI flags).
* **Fan/official**: IGG Newbie and support FAQs (bribe/threaten/fight, pirate level = average goods level, battle moved
  offshore), woniu/17173 alliance quests (rank bands per region), woniu instance list + mmohuts (later sea instances).
* **External research report** (research_2007/tables/sec2_sea_npcs_and_bosses.csv): battlefield ring coordinates and
  bands, 14 lured pirate bosses with hull/sail/crew, 6 sea world bosses with routes and respawn timers, Armed ships only
  in battlefields, the Negotiation stunt. Two coordinate sign conflicts noted in docs/sea-combat.md 1.3.
* **[server]**: every ship number of the 13-rank ladder, encounter chances and bribe price, AI radii and timers, instance
  placement in offshore scenes, boss cannon stats, loot tables.

# 2007 research import

`data/game/research/` holds the research tables of `research_2007/tables` (17 tables as CSV + JSON, every row with
`source_url`, `source_date_or_version`, `confidence`, `notes`) and the gap answers (`gaps_q1..q6`,
`RESEARCH_GAPS_ANSWERS.md`). They are fact tables with source URLs (public 2005-2007 portals, 2007 guides, wiki pages);
no page text is copied. `tools/OpenVCO.ContentGen/Research.cs` reads them; `Generator.Research.cs` applies them and writes
the row it used into each `Source` (`research <table> #<row> (<url>, <version>) [confidence]`). The import runs for both
client sets (`data/game/generated` = 0.70, `data/game/generated-121` = beta 1.21).

## What changed

| Area | Before (server rule, low) | Now | Confidence |
| --- | --- | --- | --- |
| Land monsters | level band 0-8, stats by formula | 136 research monsters: level (0-100 scale), attack, defence, accuracy (Hit), dodge, aggression (passive / aggressive / flees at low HP, bosses of the newbie suburbs aggressive), silver range (Gold..GoldMax, Sina 2005 per level, a few named bosses) | medium-high; HP: land HP fit of the documented 2007 captain lines, bosses x2.19 [estimate] (see "Land monster HP fit"; was 20 + 8 Atk + 4 Def, x2.5 boss). Documented HP overrides: `gaps2_land_monster_hp` rows with apply_to_server "yes" (Hurricane 1F mineworker 30,000, supervisor 60,000; `Generator.Gaps2.cs`). Respawn of lured pirate bosses and battlefield flagships: `gaps2_respawn` -> `seacombat.json` (research_2007/RESEARCH_GAPS2.md) |
| Monsters not in the research | band formula | level of the research monsters in the same scene/place, stats averaged from research monsters of that level [low] | low |
| Hand-made Athens monsters (data/game/monsters.json) | ad-hoc | research stats and silver ranges, research loot tables | medium |
| Loot | keyword tables | `research:<name>` tables from the research drops (body parts become items, equipment only if the server knows it; chances [low]); the Tomb Raider Leader drops the Key of the Pyramid | medium (chances low) |
| Dungeons | curated guesses per instance | 2007 open-world floors (no instancing before 2008): Pyramid 1F/2F (1032021/1032022), Sicily Caves 1508008, Mallorca Caves 1508018, Crete maze 1F-3F (1505005-7), Goree 1038020, Taj Mahal 1048020, Borobudur -> Semarang Suburb 1051999 (no scene), Shogun's Residence 1056020, Tomb of the Living Dead -> Beijing Suburb 1058999 (no scene), Imperial Mausoleum 1F 1058020 and 2F 1058021 with the boss floor's Guardian Beast (the client has two floor scenes), plus Madagascar cave, Congo Jungle, Santa Maria, Taiwan, Mallorca inland | medium (spawn counts low) |
| Dungeon entrances | Pyramid via 1032020 (no walk patch) | Alexander Suburb -> Pyramid Passage directly, needs the Key of the Pyramid (`SceneLink.RequiredItem`); 1032020 has no map in any client and no door since 2027-01-01; Goree charges 100,000 silver (`SceneLink.Fee`, StrategyWiki [medium]; the guard's question before he takes them is ours: no source says whether the game asked, the VCO Almanac 1.09 of 2008 says only "Entry through Dakar NPC"); Taj Mahal entrance at the research spot (-314.6, -172.9) of Bombay Suburb | high / medium |
| Models of humanoid monsters | guesses | still guesses: client-named models where they exist, else unnamed 33240xx families grouped by animation/height (`ResearchCreatures` says which) | low |
| Skills | 8 phase-2 skills (7 free) | 7 incl. Voyage, the 7th costs 5,000,000; XP 50(L+1)^3 checked against all research rows | high |
| Skill titles | 500 silver | first milestone Lv 11: 3,500 silver, +35 reputation; the Lv 31/51/71/91 fees (60,000 / 280,000 / 840,000 / 1,800,500, +600/2,800/8,400/18,000 rep) are in rules.json `TitleFees` | high |
| Stunts | Voyage stunts 30 SP | 100 SP, 120 s (EN 2007) | high |
| Tutor stunt caps | newbie ports 3, others 10 | 3 newbie ports, 5 Tripoli/Venice/Genoa/Barcelona/Algiers, 7 Seville/London/Hamburg/Oslo/Stockholm/Reykjavik/Madeira/Las Palmas, 8 Aden/Quanzhou, 9 Nagasaki/Edo, 10 Seoul/Zhigu/Beijing (others 10 [low]) | high |
| Lesson fees | - | confirmed by the client's NpcMenuStr.ini (gaps_q2); since 2026-12-17 every lesson costs 1,000 (BBO live tutor + user decision, docs/research/bbo-wiki-crossref-skills.md) | high (0.70 fees) / bbo live (1,000) |
| Nobility | European titles | formulas confirmed (50R^4, 4+8R, 200R^4); each nation's ruler grants its ladder (Japanese, Chinese, Korean, pirate, else European) against the amity with that nation: 0.70 npc_menu title option on ten rulers [client, high], the other nations' rulers from Almanac 1.09 rulers.csv at their 0.70 pins [medium] (`Nobility.Courts`; docs/titles-reputation.md) | high |
| Death | -1% reputation | -3% (17173 zt2-1) | high |
| Pets | hunger -1/min, starving loses loyalty | satiation -1/min out and -1 on dismissal; 70-100: +1 health/loyalty per 30 min; 0-49: -1 per 5 min; loyalty 0: runs away; summoned pet +50% land combat XP | high |
| Trade goods | weight 1 | Sina 2005 weights 20-65 (matched by Chinese name via mapped.ini or English name), else the wiki weight, else the level median; the ship slows past 70% load (sea rules, unchanged) | high / low-medium |
| Fashion trends | none | a fashionable good every 72 real minutes (3 game days), announced in port; non-producing traders pay +50% and oversupply does not lower it (premium [low]) | medium |
| Alliance quests | rewards from the title rule | 395 of the client's city tasks take the 17173 rewards (silver, experience and its skill, reputation, amity; per-unit formulas) in the 126 (alliance, city) groups where research and client list the same number of tasks (matched by order: Athens #1 Crab Pincers ... #9 Kill the Blue Poet agree with StrategyWiki); 36 also take the research objective (kill a named monster, bring a known item) | medium |

## Remaining conflicts and gaps

* Monster HP and respawn times: not published (gaps_q1); HP is fitted on the documented captain lines and respawn is by tier
  (see "Land monster HP fit") [estimate]. Monster models of most humanoids are guesses.
* Phase-2 cap 100 (17173, Neoseeker) vs 99 (VKen85, Feb 2007): 100 kept.
* The three ships between level 10 and 11 ("10.5", `ships.json` `Half`, built 2027-01-01): values, silver 50,000,000, attribute 95, Voyage 95 and "Tortue
  only" agree in 17173, Tristan, VKen85 and Fandom; the 2007 guides ask for 300 Cold Iron of Deep Sea and 300 Eaglewood, Fandom for 100 each. Neither
  article can be had here, so 100 Rare Cold Iron and 100 Rare Eaglewood stand for them. The gems are sold by the Jeweler of Tortue City [server].
  0.70 has three reinforced hulls without a name (2011047-2011049); which is whose is matched by class and form [medium].
* Lv 10 ship rebuild: 4,500,000 (Tristan) vs 45,000,000 (VKen85/Fandom) - shipyards are the completion agent's.
* Ramming/grappling SP: 100 (EN) vs 10 (CN 2005) - sea stunts belong to the sea-combat data, left unchanged.
* Bare-handed experience "about 1.6x" alongside a weapon (Tristan) vs the server's 80% share: unclear wording, unchanged.
* Alliance quests: 21 (alliance, city) groups differ in count (Artisan pages list 21 sub-tasks for each newbie city, the client
  6-7; some adventurer pages are merged/shifted) and keep the title rules; ship "maneuverability" experience is given as
  Voyage experience; most item rewards (drawings, passes) have no server item yet.
* Nation amity per country (Ottoman 30, Spain/Greece/Tunisia 20, Crete pirates -100 at creation): applied
  (`Nobility.StartingAmity`, per-nation amity everywhere; docs/titles-reputation.md). Quest amity by nation from the IGG
  2009 quest guide: `data/game/quest-amity.json` (25 quests).
* Banking: the bank safe and investments (06 Mar 2007 patch) and warehouse transfer fees are not modelled; warehouse base 18
  slots / 500 weight already matched.
* Prologue/novice/Tortuga/main story: the research's 11-step prologue matches the existing prologue (3,000 silver messenger
  reward already in); the 16-quest main storyline and the Beijing 12 Stone Seals stay talk-only/catalogued (items and bosses
  partly missing).
* Chat limits, time and weather: already matching (1 game hour = 1 real minute); storms, World chat SP cost not modelled.
* 0.70 re-check: the research describes 2005-2007; the 0.70 client (2009) adds later goods (weights up to 160 from the wiki),
  colonies and professions; tooltips of 0.70 (Suspend.ini) carry per-level stunt costs that should replace the research
  stunt numbers where they differ.

# Land monster HP fit (2026-12-06)

Open-world land monster HP is printed by no 2004-2010 source (gaps_q1, gaps2), so the old rule HP = 20 + 8 Atk + 4 Def
(x2.5 boss) was a guess. The research does document the HP **with** attack and defence of 22 distinct land-combat stat lines
(identical lines of two captains of one ship rank count once): 7 boarding captains of the lured / privateer pirate bosses,
9 battlefield flagship captains (`gaps2_land_monster_hp`, 52pk 2007-03-26, 17173 2007-04-12) and 6 patrol world-boss
captains (`sec2_sea_npcs_and_bosses` boss_char_stats, 17173 2007-11-27). The fit uses them; the 0.70 lines with a documented
HP (Hurricane 1F miners, four floor bosses) calibrate the 0.70 population separately.

* Script: `python tools/analysis/land_monster_hp_fit.py [--write]` (stdlib only; prints every point, the model table, the
  residuals). `--write` stores the result in `data/game/research/land_monster_hp_fit.json`, which ContentGen reads
  (`tools/OpenVCO.ContentGen/LandHpFit.cs`). Re-run ContentGen for both clients after a refit.
* Level equivalent for the level models: the documented dodge (the 136-row land table has dodge = level for most rows);
  only 12 of the 22 lines print it (battlefield captains show "--" below rank 10).

## Model

ln HP = a + c ln(Atk) + d ln(Def + 1) + category terms (battlefield captain, world-boss captain), least squares in log space.

| Term | Value |
| --- | --- |
| c (attack exponent) | 0.5429 |
| d (defence exponent) | 0.6916 |
| a, boarding captains | 1.9992 |
| battlefield captain offset | +0.8457 |
| world-boss offset | +1.2079 |
| **land baseline a** (midpoint of the two non-boss captain families: land monsters are neither) | **2.4221** |
| **boss multiplier** (world boss vs the land baseline at equal stats) | **x2.192** (was x2.5) |
| 0.70 normal / elite / boss factor over the land baseline (Stats070 stats) | x8.61 / x15.94 / x29.49 |

Applied: HP = exp(2.4221 + 0.5429 ln(min(Atk, 873)) + 0.6916 ln(min(Def, 369) + 1)), never below the old 20 + 8 Atk + 4 Def,
then x2.192 for bosses (x sqrt(2.192) for an open-world elite). Attack and defence are clamped to the fit's upper bounds
(the Guardian Beast's Def 777 is outside the data). Below the data (Atk < 45) the power law falls under the old rule from
about Atk 24 down, so the newbie band keeps its old HP exactly (every monster of levels 0-15, part of levels 20-26). The 0.70 Hurricane / Mayan population
(`Stats070`: Hurricane beach and swamp, Hurricane 1F-6F, Maya 1F-4F, Mayan 3F executioners, the Hydra) takes the land
baseline at its server stats x the 0.70 factor of its rank instead: normal = geometric mean of the miner lines (mineworker
30,000 x6.1, supervisor 60,000 x12.1), boss = geometric mean of Rowan 300,000, Lens 310,000, Mage Image 790,000, Clan Leader
1,000,000 (x19.5-x51.1), elite = geometric midpoint of the two [estimate] (the old x3 elite / x8 boss had the same shape).
The 0.70 boss multiplier at equal stats is x3.42. 0.70 quest targets in the open world use the land fit; undocumented wave adds
(Lens' lizards) use the land fit at their template's stats, not the floor factor [estimate].

## Fit error (all in ln HP; % = |fit / documented - 1|)

| Model (+ world-boss factor) | Lines | RMSE | median % | max % | LOO RMSE | LOO median % | LOO max % |
| --- | --- | --- | --- | --- | --- | --- | --- |
| old rule shape x k (20+8A+4D) | 22 | 0.279 | 17.9 | 82.1 | 0.309 | 19.1 | 105.2 |
| attack only | 22 | 0.223 | 9.9 | 123.2 | 0.267 | 11.2 | 165.4 |
| piecewise rule (knot at the median) | 22 | 0.223 | 17.3 | 84.2 | 0.281 | 20.7 | 117.7 |
| log-linear atk + def | 22 | 0.215 | 11.2 | 97.6 | 0.296 | 13.3 | 192.2 |
| old rule shape x k, + battlefield term | 22 | 0.222 | 11.4 | 82.1 | 0.259 | 13.0 | 105.2 |
| piecewise rule, + battlefield term | 22 | 0.168 | 7.8 | 74.6 | 0.228 | 10.7 | 104.4 |
| **log-linear atk + def, + battlefield term (chosen)** | 22 | **0.113** | **7.1** | **27.0** | **0.176** | **9.5** | **67.7** |
| level only (level = dodge) | 12 | 0.374 | 23.3 | 150.4 | 0.584 | 37.1 | 359.5 |
| log-linear level + atk + def | 12 | 0.147 | 13.8 | 25.3 | 0.587 | 20.0 | 325.6 |
| log-linear atk + def (same 12 lines) | 12 | 0.167 | 8.8 | 35.1 | 0.425 | 12.1 | 182.0 |

Chosen by leave-one-out RMSE over all 22 lines. Level does not help once attack and defence are known (the level models
lose on their own 12-line subset); level-only is the worst. Worst residuals of the chosen fit: General Charlie Will -27 %,
Tom Estanbar Katharina -19 %, South Sea leader +19 %. The 0.70 factors have a spread of RMSE 0.34 (normal, 2 lines) and
0.44 (boss, 4 lines) in ln.

## Documented vs fitted (spawns in the generated sets)

| | 0.70 (generated) | 1.21 (generated-121) |
| --- | --- | --- |
| Documented HP kept exactly | 17 spawns: Golden pirate mineworker 30,000 (5), supervisor 60,000 (4), Taskmaster Rowan 300,000, Lizard man Lens 310,000, Evil Mage Image 790,000, Mayan Clan Leader 1,000,000, Dante's skeleton 650,000, Patty's Barbarian Champions 240,000 (3) | 0 |
| Fitted, open-world land (2007 research rows, research-scaled, quest targets) | 883 normal + 62 bosses | 808 normal + 58 bosses |
| Fitted, 0.70 population (factor) | 227 normal, 25 elite, 8 bosses | - |
| Hand-made Athens monsters (data/game/monsters.json) | 25: 24 normal (old HP: all below Atk 24), Depressed Poet boss 540 -> 473 | same |

Examples: level-62 Viking Axeman 860 -> 1,282; level-98 Golum Knight (boss) 10,150 -> 21,686; Guardian Beast 18,920 ->
45,582; Hurricane cave lizard (L95) 2,620 -> 43,617; Barbarian chieftain Patty 42,944 -> 480,918; Mayan Pontifex 51,520 ->
602,829; Golden pirate explorer (undocumented, 1F) 2,568 -> 42,747. A geared level-120 party still clears every floor boss
(BossBalanceTests). Not changed: ContentFixes' Sealed Firewolves (12,000 / 3,600) and Hilton Lace (9,000) [server]; the
ContentFixes Cave Lizard follows the fit (428 -> 525).

## Respawn [estimate]

(Superseded where the stopwatch rows apply: "Gaps 3 import" below. The open-world HP fit of this section now serves only the
0.70 Hurricane / Mayan population; the open-world land monsters take the 2005 17173 table or its refit.)

No source prints an open-world land timer (gaps2_respawn "NOT FOUND"). Documented neighbours anchor the estimate: lured
pirate bosses 20-55 min by rank (already in seacombat.json), Pirate Nest elite-instance small bosses 1-10 min (usually 5),
Pyramid elite-instance small bosses about 1 h, tameable animals on the full hour, Hurricane 1F "seems not to refresh".
ContentGen writes `RespawnSeconds` per spawn (`Generator.Respawn.cs`); the server uses it (`World.RespawnSeconds`), else the
configured `World.RespawnSeconds` (30).

| Category | Level < 30 | 30-59 | 60-89 | 90+ |
| --- | --- | --- | --- | --- |
| Normal | 30 s | 45 s | 60 s | 90 s |
| Elite (0.70 open world: Hurricane beach) | 600 s | 600 s | 600 s | 600 s |
| Boss (research bosses, single quest targets, Hurricane T-Rex, Hydra, Lord of Pharaoh) | 300 s | 600 s | 1200 s | 1200 s |
| Instance floors (instances.json) and summoned adds | never (copy reset / boss summons) | | | |
| Event monsters (EventDirectory) | 300 s, unchanged | | | |

`tests/OpenVCO.Integration.Tests/MonsterHpFitTests.cs` checks the documented HP, the fitted HP of every spawn of both sets,
monotony, the boss factor, the 0.70 factors and the respawn table.

## Calibration after the balance check (2026-12-06)

The refit was checked with seeded party / solo simulations (docs/instances-colonies-arenas.md "Balance check after the HP
refit", `InstanceBalanceTests`). The HP model, its coefficients and the 0.70 factors are **unchanged**; what made the new HP
unplayable was the server's own 0.70 stat rule, which held level-120 players at the 33 % hit floor:

| Change | Before | Now | Why |
| --- | --- | --- | --- |
| 0.70 population / quest target dodge (`Stats070`) | 20 + 2 x level (260 at 120) | level x 1.1 (132 at 120) | research land rows 80-100: dodge = level .. level + 16 [estimate]; HP does not depend on it |
| Mayan 3F executioner HP | elite factor x15.94 = 154,571 | normal factor x8.61 at elite stats = 83,537 | timed target (90 s a prisoner), like the wave adds [estimate] |
| Hurricane copy lifetime | 120 min | 180 min | [server]; full clear measured at 127 min |

Measured (geared level-120 party of 5, no crits/stunts/potions): normal instance mob 15-24 s, floor bosses 1-9 min, full
clear Hurricane 127 min / Maya 100 min, 0 deaths, 4 of 4 Mayan prisoners saved (36 s a kill); before: 33 % hits, normal
Mayan mob ~75 s, executioner ~190 s (no rescue possible), bosses up to 35 min. Open world, solo on-level character with its
best gear, median TTK of normal research monsters: 2 s (levels 5-19), 3 s (20-39), 4 s (40-59), 6 s (60-79), 8 s (80-100).
Documented HP points are untouched (`MonsterHpFitTests`).

# Gaps 3 import (2026-12-06)

Third research pass (`data/game/research/RESEARCH_GAPS3.md`, tables `gaps3_land_monster_hp`, `gaps3_respawn`,
`gaps3_leveling`, copied from research_gaps3/tables; every row carries source_url, date/version, confidence, notes).
ContentGen: `Generator.Gaps3.cs`, `Generator.Respawn.cs`, `LandHpFit.cs`; fit script
`tools/analysis/land_monster_hp_fit_gaps3.py` -> `data/game/research/land_monster_hp_fit_gaps3.json`. Tests:
`Gaps3Tests`, `MonsterHpFitTests`, `InstanceBalanceTests`.

## Q1: open-world land monster HP, kill EXP, AI, poison, drops [high]

The 2005-03-25 17173 table 《航海全怪物生命详细资料》 (hhsj.17173.com n850_766716.html) has 137 rows, level 0-100; its
attack/defence/accuracy/dodge equal the StrategyWiki columns of `sec1_land_monsters`. ContentGen matches a row to the research
monster by level + the four stats (else the name; "Great Sea Demon"/"Sea Demon King" = Great/King Sea Serpent): **134 of 137**
match (Abdul of Thasos and the two prison mobs have no server spawn); 133 rows stand on spawns in each set (0.70: 923 spawns,
1.21: 882). Every placed copy takes, exactly:

* **HP** (replaces the 2007 captain fit; median new/old x1.08: levels 0-19 x0.45, 20-39 x0.80, 40-59 x1.20, 60-79 x1.28,
  80-100 x1.18; e.g. Goat 100 -> 40, Wild Wolf 144 -> 70, Minotaur 5,349 -> 8,380, Shogun 17,248 -> 31,448, Guardian Beast
  45,582 -> 185,500);
* **kill EXP** (`KillExp`), **AI target priority** 最近 nearest / 血少 lowest HP (`TargetLowestHp`: the monster turns on the
  lowest-HP player in its aggro radius, World.TickMonsters), **poison level** 施毒等级 (`PoisonLevel`, 0 = never poisons; the old
  name rule stays for monsters without a row);
* **stats of the 17173 row** where StrategyWiki differs (5 rows: Queen Bee def 110 -> 10, Dart Goblin atk, Demon Samurai dodge,
  Original Fox Devil atk/def/acc/dodge, Mausoleum Phoenix Guard acc; the StrategyWiki values stay in the Source);
* **drop rates and amounts** (`ChancePercent`, `Amount`..`AmountMax`, 110 research loot tables): items the client namelist
  knows by their Chinese name; 男/女 articles split their chance over the male and female article [estimate]; generic finds
  (发现物 5 %, 高级武器) and quest items without a chance are skipped (listed in the Source); StrategyWiki drops the 17173 row does
  not list keep their [low] chances.

Later cross-checks are notes only, the 2005 value applies: JP WikiHouse 2007 Reindeer 36 HP (vs 35), BBO 2011 videos Goat ~40
HP / Exp+504 (agrees), Bellwether >= 77 (est. 150-210) and Depressed Poet ~190-290 (vs 50 / 175: post-Atlantis rebalance).
Hurricane 2F (0.70 instance): Lens' wave adds are the Mutated Storm Lizards, **4,000 HP** each (17173 2009-12-23 [high]; was the
land fit 5,065). Harold's lair guards (video bound ~40-50k, medium) stay at the calibrated 0.70 factor (note only).

### HP of the land monsters the table does not list (refit)

The open-world fit is refitted on the table's 136 points (Guardian Beast's stated x10 left out); compared by leave-one-out:

| Model (ln HP, + mini-boss / area-boss terms) | RMSE | LOO RMSE | LOO median % | LOO max % |
| --- | --- | --- | --- | --- |
| log-linear atk + def (the 2007 captain-fit shape) | 0.247 | 0.266 | 19.9 | 149.7 |
| log-linear level | 0.651 | 0.682 | 45.2 | 268.7 |
| log-linear level + atk + def | 0.246 | 0.268 | 20.3 | 147.6 |
| **quadratic in ln(level + 1) (chosen)** | **0.177** | **0.190** | **9.5** | **158.6** |
| atk + def + ln(level + 1)^2 | 0.224 | 0.249 | 13.8 | 119.4 |
| quadratic ln level + atk + def | 0.171 | 0.207 | 11.3 | 210.9 |
| cubic in ln(level + 1) | 0.174 | 0.193 | 9.9 | 147.7 |

ln HP = 3.1159 - 0.6705 ln(L+1) + 0.4038 ln(L+1)^2, bosses x3.85 (mini-boss term), elites x1.96 (half the term) [estimate];
rises from level 2, extrapolated to 120. Worst residuals: Red Fox / Pheasant (level 1, fit 17 vs 45 / 35), the prison rat,
Cannibal Champion +55 %. It applies to: research-scaled spawns (scarecrows, Green Frog), 0.70 quest targets in the open world,
research monsters only StrategyWiki lists (Guardian Firewolf, Guardian Elf Tiger), undocumented wave adds. The 0.70 Hurricane /
Mayan population keeps the 2007 captain fit x its Family070 factors (`land_monster_hp_fit.json`, unchanged): instances are
calibrated separately.

## Q3: combat experience [high]

* **Per hit** floor(min(damage, HP left) / max HP x kill EXP) and **the kill EXP on the kill** (`ClientSession.HitExperience`,
  `CreditKill`). The rule reproduces the video popups to the integer (crab 4 dmg -> 39, 3 -> 29; red fox 24 -> 176; the goat's
  22 -> 264 is 5 % below the rule's 277). A whole solo kill pays 2 x kill EXP. Monsters without a kill EXP (event elks, siege
  guards, hand-made specials) keep the old damage x (level + 1) x CombatExperiencePerDamage; PvP too.
* Kill EXP of the spawns the table does not list: the table's normal kill EXP of the level (linear between its levels, the last
  slope past 98), bosses x5 (the table's mini-boss rule, median exactly x5.00), elites x sqrt 5, 0.70 floor bosses x7.5 (area-boss
  rule) [estimate]; 0.70: 332 spawns, 1.21: 17. Old vs new XP a kill: Goat 11,000 -> 1,008; Wild Wolf 23,040 -> 2,212.
* **Bare-handed Fighting** gains 80 % of the weapon's combat XP (BBO live 2026-12-21, 98 fights, docs/research/bbo-deep/land.md; the earlier 160 % came from tristansguide ~1.6x). **Party**: each teammate in the
  scene gets 30 % of the kill EXP (17173 2005-07-23 "+30 %"; was +10 % on every hit of the killer). **Soul of Sabre** counter
  blows and kills give no XP (17173 2007-03-31).
* The combat instructors' repeatable kill loops (0.70 Tasks.ini "1.15 Quests", ebook EB030403-05): Seville wolves 5+5+5 ->
  400,000 weapon + 80,000 bare-handed EXP; Sicily frogs 8+8+8 -> 2,000,000 + 400,000; Dakar bears 10+10+10 -> 3,000,000 + 600,000;
  in the weapon the variant names, repeatable (were "rewards [low]" 400,000 Profession EXP).
* Checks (`Gaps3Tests`): through their bands the loops take 5.7 / 4.6 / 7.7 repeats (research 5 / 5 / 7-8).

## Q2: respawn, corpses, live counts, claim

| Spawns | Respawn | Corpse | Source |
| --- | --- | --- | --- |
| Crabs (dock beaches, Athens hand-made) | 16-23 s | 20 s | stopwatch nLVeZp9bP74 / hNf2IAMKqfU [high] |
| Sea turtles, goats, bellwethers, reindeer, red foxes, pheasants, hares, hedgehogs | 35-60 s | rule 20 s | no return in 30-36 s windows [high/medium] |
| Depressed Poet (Mad Blacksmith, Greedy Merchant, Evil Alchemist by analogy) | 26-38 s | 36 s | stopwatch nLVeZp9bP74 [high] |
| Minotaur, King Sea Serpent (Sea Demon King) | 60-180 s | rule | 17173 2005-07-23 "fast, sustains a 5-man party" [medium] |
| Pirate Lair (Hurricane 6F) five mini-bosses | 60-600 s **in the copy**, until Harold VII dies | rule | 17173 2008-09-21 [high] |
| 0.70 Pyramid mini-bosses (Stinky Mummy, Anubis) | 3,600 s, at most 3 kills a run | rule | 17173 2008-09-21 [high] |
| everything else | the band estimate (normal 30-90 s, elite 600 s, boss 300-1,200 s) | rule | [estimate] |

* The server draws each respawn in the range (`RespawnSeconds`..`RespawnMaxSeconds`) and shortens it by 10 % per player in the
  scene beyond the first, never below 50 % (spawn ticks accelerate with players, 17173 2007-03-14 [high]; the rate [estimate]).
* **Corpse**: on death the monster keeps HP 0 / `Dead = 1`, plays the death clip (ActGroup 101) and holds the lying pose (403) via
  PlaceObject, and is removed after its corpse time (`CorpseSeconds`, rule `Combat.CorpseSeconds` 20 s) or when it returns.
* **Kill limit**: a spot whose limit is used up rests until its scene has been empty for 10 minutes (a new run) [server].
* **Yellow name**: the first attacker claims a damaged monster until 20 s after his last hit (17173 2007-03-14 [high]); his team
  shares the claim. Others may hit it but earn nothing, and the kill (kill EXP, silver, spoils, quest and event credit) goes to the
  claim holder. The yellow name colour itself is not sent (no known property).
* **Live counts** (ContentGen research plans): 10 crabs and 8 sea turtles on a generated dock beach (Athens hand-made: 10 crabs),
  2 of each generated level-10 suburb mini-boss, packs of 3-5 elsewhere (4). The shared Athens Suburb data keeps one
  Depressed Poet (quest 62409 targets spawn 260) based on player recollection [estimate]. The later 2011 footage
  (gaps3_respawn #4) shows multiple Poets. The quest requires one kill but does not establish a live count.

## Balance check (InstanceBalanceTests, 0.70)

Kill speed per Q3 band, a character at the band's level with the best gear it may wear / gear 10 levels behind (seeded
BossFightSim), compared in **swings** (research seconds over the researched 1.5-2.0 s swing; server seconds over its 0.7 s sword
swing) with a factor-2 band, and grind XP an hour (2 x kill EXP x the population sim's kills an hour):

| Band (prey) | Research s (swings) | Server s best / behind (swings) | Kills/h | XP/h server (research) |
| --- | --- | --- | --- | --- |
| Lv 5-11 (goats, foxes) | 3-8 (1.5-5.3) | 0.8 / 1.5 (2.1 / 3.1) | 379 | 0.33 M (0.25-0.45 M) |
| Lv 11-21 (wolves) | 5-10 (2.5-6.7) | 1.5 / 1.5 (3.1 / 3.1) | 379 | 0.84 M (0.40-0.70 M) |
| Lv 21-31 (frogs) | 6-12 (3-8) | 1.8 / 2.3 (3.5 / 4.2) | 351 | 1.58 M (0.70-1.20 M) |
| Lv 36-40 (boars, bare-handed) | 6-10 (3-6.7) | 1.5 / 1.5 (3.1 / 3.1) | 379 | 1.12 M (2.06 M, see below) |
| Lv 31-41 (bears, bats) | 8-15 (4-10) | 3.8 / 4.5 (6.4 / 7.4) | 288 | 2.47 M (1.5-2.5 M) |
| Lv 41-60 (Crete / Santa Maria, party of 5 roles) | 10-18 (5-12) | 1.5 / 2.1 (3.1 / 4.0) | - | - |
| Lv 60-100 (samurai, mausoleum, golums) | 15-30 (7.5-20) | 11.5 / 14.3 (17.4 / 21.4) | 162 | 7.4 M (2 M solo 2005 - 12-15 M boarding 2007) |
| Lv 100-120 Hurricane / Maya (instance party) | 12-25 | normal mob 16-24 s | | full clear 127 / 101 min, unchanged |

* In seconds the open world dies 2-4x faster than the 2005-2009 players' times because the server swings every 0.7 s (sword)
  instead of the researched 1.5-2.0 s; at that pace the Hurricane copy (Q3: 12-25 s a mob) would take 32-51 s a mob. The swing
  pace stays; in swings every band is inside the research.
* The population sim's per-kill overhead is 8 s (was 18 s; `ActivitySimulator.KillOverheadSeconds`), so its kills an hour sit in
  the Q3 bands (150-450).
* **Conflict kept**: the 2005 boar benchmark (Unarmed 36 -> 40 in ~6 h = 2.06 M an hour on 1,472-EXP boars) needs ~4.7x the
  kill EXP a kill; the per-hit + kill rule pays 2x (1.12 M an hour). The report reads it as "per-hit XP adds 3-4x"; the video
  popups say per-hit XP sums to the kill EXP. Not reconciled.
* Pure grind to level 41 (37.07 M) at the measured rates: ~20 h (research 14-18 h pure pre-quest grind; 8-11 h with the loops).

# 0.70 content (2026-12-04)

`Generator.Content070.cs` and `Generator.Journal070.cs` run only for a 0.70 install (`ebooktask.ini` and
`NewTask.idres` present); details, rules and confidence in docs/instances-colonies-arenas.md.

| Source | Used for | Confidence |
| --- | --- | --- |
| `UI/lang/china/mapped/NewTask.idres` (task navigation: `-N` requirement with `\LAskGoToObj` scene/NPC links, `-B` rewards) | turn-in NPCs, objectives, rewards of 175 journal quests; NPCs created at person marks | high (objective parsing medium) |
| `ini/window/Tasks.ini` journal (597) | ids, titles, texts, categories of every quest; objectives of the rest | high / medium |
| `ini/window/ebooktask.ini` [EB030501] [EB030902] [EB040601-606] [EB040701-706] | Hurricane Island monsters, daily instance quests (giver, levels, rewards), New World ports, instance levels | high |
| namelist `IDNAME_FightNpc04xxx`, `FightNpc04xxx`, `npc5100x`, `NPC0ccnn`, `Prop000xx`, `propDJ31xx` | instance monster, NPC and item names | high (floor placement medium, models low) |
| `ini/window/stuffmap.ini` ConsRes* | colony construction materials | high |
| fandom "Hurricane Island Instance", "Mayan Instance", "Instance", "Quests" (MediaWiki API) | entry rules, floor quests, drops, copies per team, chains | high |
| IGG "To Build the Port", "Leveling Rules", "City-Building System Rules" (Apr 2008, Wayback) | colony quests, sites, styles, levels, funds, materials, cooling times, indices | high |
| fandom "List of trade goods" (data/game/fan) | New World trader goods | medium |
| Baidu baike, GameFAQs VKen85 heading "Arena in Seville" | arena: penalty-free PvP, place | medium / low |

## 0.70 round 3 (2026-12-05)

* **Journal** (`Generator.Journal070.cs`): report-style summaries ("Hand up 10 Low-level Antidote", "Bartered 300 'Trade
  Vouchers' for ...", "Collect 100 each of ...", "Exterminate 60 Falcon Armed Ships and 40 Jackal Raiding Ships") give Bring /
  Kill / Earn objectives against articles and monsters the content knows; talk-only steps 335 -> 281 (details:
  instances-colonies-arenas.md section 3). Debug: `OPENVCO_JOURNAL_DUMP=<file>` lists the remaining talk steps (id, category,
  caption, requirement text, story). The summary note "0.70 kill targets with no monster of exactly that name" lists names the
  server resolves by spelling/alias or as sea classes. Round 4: story instruction sentences behind gate requirements, report
  and bare article lists, silver sums and skill levels; talk-only 281 -> 219 (instances-colonies-arenas.md section 3). Buff
  articles a journal step registers keep their buff consumable properties (buffs.json is written before items.json).
  **Round 5** (Dec 2026, `Generator.Journal070Objectives.cs`): talk-only 217 -> 115 (counted as `Journal070Tests` counts:
  quests whose Source starts with Tasks.ini; 219 parser talk steps before curation). Level gates become `Level` objectives
  (32), 39 steps get a curated objective with its client source (caption, story sentence, translation variant), parser
  fixes (counts written "N of them" / "Name. N.", names starting with "A"/"One" no longer lose that letter, "Green Silver"
  is an ore, "trade for", exchange rewards, NPC titles are no articles), 17 spawns of 5 journal monsters nobody placed,
  25 % quest-article drops for 161 Bring steps whose articles nobody sells/crafts/gathers/loots/hands out, one server-only
  article (OVQ070001 "Golden Trophy", name in strings.json). Breakdown and rules: instances-colonies-arenas.md section 3.
  `OPENVCO_JOURNAL_DUMP` now lists the final talk steps (after curation). The generator compiles the server's
  `Data/QuestNames.cs` (linked), so it accepts exactly the kill targets the server counts.
* **namelist.idres** (`ClientData`): 66 section headers of the 0.70 namelist (3 of the beta's) end in a tab
  (`[DJ002263]\t`); they were read as text, so their names were lost and the section before took their text ("Evidence of
  Hunt" read as "senior labor toolbox", NPC02474 had no name). Fixed; strings.json of both sets regenerated (0.70: the
  Profession Mentor is "Verne (Profession Mentor)").
* **Buffs** (`Generator.Buffs.cs`): more stat forms, procs (`Procs`), shields, drop and experience effects, curated phase-3
  articles (docs/buffs.md section 2); 0.70: 586 buffs with parsed effects, 36 with procs, 71 from articles.
* **Boat race stake article**: DJ007052 "Treasures from the Heaven" registered as an item (`Generator.Content070.cs`) because
  dlgSailorBar counts it as the player's support points [RE].

# Client versions (0.70 primary, 1.21 kept)

- `ContentGen generate --client <install>` detects the build (`OpenVCO.Formats.ClientVersion`) and writes 0.70 to
  `data/game/generated` and beta 1.21 to `data/game/generated-121`. `--version` and `--out` override this.
  The server's `ClientVersion` setting (`"auto"`) picks the set that matches `ClientPath`. Hand-made
  `data/game/*.json` serves both, because every 1.21 scene id exists in 0.70.
- 0.70 rules (`Generator.Client070.cs`):
  - Group 1603 is six separate New World ports, each its own place (world map 1000003).
  - 1602101-104 run between Salinas and Cruz.
  - Colonies 1701-1704, the arenas 1602400/401, the church 1099006 and the instances 1602201/1602303 are entered by
    the server only, with a way out to Athens Port.
  - Map marks drawn with `part34.tga` are named NPCs (`person`), not exits.
- **Monster placement** (`Generator.Placement.cs`, both versions) [low]. No client stores spawn points.
  - Candidate points lie on the walk patch, at least 12 from marks and NPCs and at least 20 from links and arrival
    points.
  - Kinds are sorted by level into bands of rising distance from the gate players arrive at.
  - Each kind is a pack of 3-6 within 6 units of a centre, and pack centres are at least 22 apart. Bosses stand alone in
    the farthest tenth.
  - Everything is seeded per scene.
- **Load-time placement repairs** (server, `Data/ContentFixes.cs`): stacked spawns fanned out, empty instances filled,
  monsters off the walk grid moved to open ground with room for their size, and packs on a town's clear ground (20 m
  around NPCs and npc/person/building marks, 12 m around doors, exits and arrival points) or in a town scene moved out to
  open wild ground. Every repair is recorded; the per-scene report is [spawns.md](spawns.md) (0.70) /
  [spawns-121.md](spawns-121.md) (1.21), regenerated by `SpawnPlacementTests` with `OPENVCO_WRITE_SPAWNS=1`.
- **0.70 monster distribution**: `ebooktask.ini [EB030501]` lists the creatures of each scene. ContentGen adds the
  resolvable ones as plans (203 pairs), skipping tamable pet variants.
- **Tooltips**: `catalog-tooltips.json` holds the stunts (US_*, with SP cost and requirement), buffs and other hover
  texts from `suspend/data`.
- Differences between the clients, with counts: [client-070-diff.md](client-070-diff.md).

# 0.70 research import

`data/game/research-070/` holds the 2008-2009 research tables of `research_070/tables` (14 tables as CSV + JSON, every
row with `source_url`, `source_date_or_version`, `confidence`, `notes`) and `RESEARCH_REPORT_070.md`. They are fact
tables (numbers, keys, names, rules); no page text is copied. `tools/OpenVCO.ContentGen/Research070.cs` reads them;
`Generator.Research070.cs` writes **`generated/research070.json`** (the rules the server reads, each block with the row's
`Source`: `research <table> #<row> (<url>, <version>) [confidence]`) and applies the rows that change other generated
files (instance bosses, spawn spots, ticket prices, colony materials, buff durations). The server reads the file through
`Data/Research070.cs` (`GameData.Research070`); its defaults are the same research values, so the beta 1.21 set (no
research070.json of its own) falls back to `data/game/generated/research070.json` and plays by the same rules. Tests:
`Research070Tests` (14, sections A-I).

## What changed

| Section | Before ([server]) | Now (research row, confidence) |
| --- | --- | --- |
| A patches | skill cap 100; ticket prices unknown | 0.70 clients cap advanced skills at **120** (0.30 Doom Treasure, secA #2 [high]); Swamp map Prop00017 **7,500,000** (12,500,000 in Jan 2008), Crystal Stone Prop00251 **17,500,000** (halved in Sep 2009), Royal Tomb Admission Prop00254 2,000,000, Cornerstone propDJ3150 50,000,000 (secC/secD [high]); Pyramid 2F bosses drop at **2x** (0.70 changelog secA #10 [high]: their loot tables are doubled copies); stall cap 2,100,000,000 confirmed (was already the server's SilverCap) |
| B professions | route points = skill level / 2 per pool | points from the **profession level** (highest skill, max 120) by the EB040901-905 schedules: Royal Military Officer 20 land / 35 sea / 5 make at 120, Imperial Guardian 35 / 20 / 5, Pirate, Hunter, Armed Businessman 28 / 28 / 5; no route = no points; **+10 HP / +5 SP per profession level** once a route is chosen (secB [high]); 132 stunt trees exported for a cross-check against the client tooltips (`Research070Tests`) |
| B stunts | Combo Hit +3, Swift 50 %, Morale 1 SP = 2 HP (+Courage 3/4/5), Tornado 70/80/90 %, mines -1 s, +50 %, radius 10/30/50 % | **confirmed** by secB [high] (already the client tooltip numbers); not changed |
| C instances | Mayan entry free, team 6; Maya ticket unknown | Mayan entry consumes **Prop00251 Crystal Stone**, team **5** (instances.json); Tom (beach) sells the Swamp map, a Mayan Guide in Salinas sells the Crystal Stone [server: who in Salinas] |
| C bosses | HP = formula x8 | **Rowan 300,000, Lens 310,000, Evil Mage Image 790,000, Mayan Clan Leader 1,000,000**; Dante's skeleton 650,000; levels 100 / 105 / 122 / 126 from secI; mechanics run by the boss tick (`World.Bosses.cs`): Lens **10 lizards every 30 s below 2/3 HP**, Patty **3 warriors of 240,000 HP every 3 min** and **execute below 4,000 HP**, Dante rises as his **skeleton (second phase) and takes 1,000 defence** from the party, Maya 1F/2F **20,000 HP/s area damage for 5 s**, Clan Leader **40 s sleep / 15 s silence**; adds are dormant monsters of the floor (`SummonedBy`), woken by the boss |
| C keys/chests | Guardian's Heart from every Cliff Valley Guardian (6 a copy) | **one Guardian a copy**, **4 hearts -> Key to grave** (option 606 at the floor-3 NPC); 6F: **5 chests**, the entrance one free and holding a second Key to Treasure Chest, the 4 platform chests take a key each and may fail (25 % [server]); one Hound beside Catalina and Peter Hoiin |
| C Cave of Flames | 8 Sealed Firewolves | + the **Hydra** (FightNpc04339) on the walk patch centre, dropping Belief000026 [high: who/what; model and stats server] |
| D colonies | every route item max 3, all enabled | true limits **1/2/4/5** of the 32 Suspend.ini items and their **prerequisites** (ShowDLMap sends enabled 0 for a locked item); Commerce share of purchases = **Commercial Financing 1 % / 3 %** (was 1 % per Commerce level) |
| D indices | "Colony develop" buys 1 point per 1,000 silver | indices grow by **delivering level 12 colony materials** (Truesilver/Titaniumgold Ore, Cold Iron -> Military; Norland/Dutch Angle Timber, Argentwood -> Industry; Phosphor Crystal, Purple Lotus Flower -> Collection), 1 point each [server rate], max 1,000; `Colony develop` now names the materials |
| D 48 h rules | none | a colony still at **level 0 48 h after founding vanishes**; a fund that has not paid the hourly upkeep (**5,000 x level** [server amount]) for **48 h** in a row loses the colony |
| D sieges | 30 minutes | **120 minutes** in the **weekend window** (Sat/Sun 20:00-22:00; "typically 2 hours", secD #5 [high]; hour [server]): a declaration outside it waits for the next window |
| E arenas (Roman, Glory) | - | **Roman Arena** free-for-all Fri-Sun 20:00-22:00, title European War God (tie: lower land skill sum); **Glory Arena** team cups twice a week (Wed/Sat 20:00 [server]) (docs/instances-colonies-arenas.md section 5) |
| E arenas | 1-v-1 single round, 5 min, time-out = draw, loser +1 point; cups start 10 min after the first sign-up | solo matches **best of 3**, each round **60 s preparation** (no blows) + **300 s**; a time-out round goes to the **higher total damage**; losers get **0** points; team time-outs by damage too; team matches **2v2 or 5v5** only; the solo cups are the **Seville Honor Arena**: profession level **100**, fee **5,000,000** (refunded on withdrawal), land cup **Thursday 19:00**, sea cup **Sunday 14:00** (team cups keep the 10-minute window) |
| F fleets | 10 captains, free, no upkeep, no guild | founded **inside a guild** for **100,000** (the first fund), **20** members, **10 fleets a guild**, **10,000 a day at 20:00** from the fund, **disbands after 3 unpaid days** |
| F sailor bar | random boat names, stakes up to 1,000 per bet; quiz for everybody | the eight lanes carry the client's SHIP_NAME_1..8 names; one support **20..200** (the window combo) within the 1,000 a race; quiz from **level 20** |
| F rankings | live lists | ranks 1-10 are a **daily snapshot** (taken at the first ask after 00:00); the asker's own line stays live |
| F buffs | same buff: longer duration + stacks; any other buff stacks | **same line** (title without its rank) - a stronger or equal rank replaces the active one, a weaker one fails; 33 buffs whose client text says "Lasts 30 sec." / "in 25 second" get that duration instead of the 300 s default |
| G New World | - | 6 port coordinates, creatures and 253 xinwuqi/ZB005 weapons in research070.json; **ships 2011061-2011070 are buildable** (below) |
| G ships | tiers 1-10 | **tiers 11 and 12**: 2011061-063 (tier 11: gunboat, raiding ship, trade ship) and 2011064-070 (tier 12: the four profession flagships - Royal Military Officer, Empery Guardian, Caribbean Pirate, Treasure Hunter - and the Lv 110 Apollo / Poseidon / Ares with the researched crew 840/850/820 and cannons 54/48/50); names from the 0.70 namelist (client wins: CM0405 is a raiding ship, CM0406 a trade ship); other stats continue the class table [server]; sold and rebuilt at Seward, San Francisco, San Diego (+ Tortue for the ghost ship); rebuild 60,000,000 / 90,000,000 silver + level 12 colony timber and ore [server]; profession flagships need their profession (`ShipDefinition.Profession`) |
| H events | - | 7 events of 2008-2009 **run** (hand-made `data/game/events.json`, `EventDirectory`): NPCs shown only while the event's calendar window is on, turn-ins, the Christmas elks, the May Day gathering drop, the regatta checkpoints; GM `/event force <key>` (below) |
| I spawns | heuristic packs | documented minimap spots: Rowan (-12, 34), Lens (18, -42), Dante (4, -19), the Mayan Pontifex (-16, 47) and Pyramid 2F (14, -52) place the boss (its elites move with it) when the spot is on the walk patch or within 30 units of it; the server's open-ground check still applies at load |

## Remaining conflicts

* **Mayan floors**: the research names 1602101-1602104 the overland Rain Forest chain and 1602105-1602108 the instance; the
  0.70 install has no 1602105-1602108 scene. The server keeps 1602101-1602104 as the four Mayan floors [client].
* **Hilton Lace**: an open-sea Sardinia boss (secC #5 [high]); the server still places him on the Giant Ship for journal
  696 (ContentFixes).
* **Boat names**: the research lists The Swiftness, The Bravery, The Hurricane, The Siren, ...; the 0.70 namelist reads
  The Swiftness, The Lightning, The Storm, The Thunderbolt, The Hurricane, The Shadow, The Impasse, The Brilliance [client wins].
* **One-key outfits**: research 5 presets vs three buttons in the 0.70 dlgChangeArm.xml [client wins: 3].
* **Colony founding guild level**: research 2 (some regions 3) vs IGG's 2008 rules page 5 [kept 5].
* **Spots off the walk patch**: Patty (-85, 110), Peter / Catalina Hoiin (0, 28) and the Mayan Clan Leader (22, -35) are
  more than 30 units from walkable ground of their floors: the heuristic spots stay (summary.json notes).
* **Tornado Slash / Intimidating Shot / Revive**: CN and EN numbers differ (70/80/90 % vs 1x/1.5x/2x; 60 vs 120 s
  cooldown; revive at 20 % vs 100 HP); the server keeps the EN client tooltip numbers.
* **Area damage scale**: 20,000 HP a second (research [high]) is kept; the storm is avoided (12 m circle after a 3 s warning)
  or interrupted (a stun), never tanked, and character power was raised through the 0.70 armour item skills
  (docs/instances-colonies-arenas.md "Fighting the floor bosses").

## Gaps (not applied)

* Open-sea boss armour drops (Lv 95-115), the 6F chest model, Lv 10 colony vendor sets, merchant alliances, colony
  shipyards for tiers 11-12 (no colony shipyard NPC): recorded in research070.json, not run by the server.
* Closed on 2026-12-05 (evening): ship tiers 11-12, cannon hit cap 250, Oslo Fleet Contention, Roman Arena, Glory Arena
  slots, Mayan 3F prisoner rescue, weekend siege window, the seven events, boss counters + character power (section
  "Gaps closed" below).
* Colony upkeep amount, index points per material, the area attack interval (60 s), Dante's defence loss length (30 s),
  chest failure chance: [server].

## Gaps closed (2026-12-05 evening)

| Gap | Now | Where | Source |
| --- | --- | --- | --- |
| Ship tiers 11-12 | 10 hulls buildable / rebuildable with stats, ports and prices; rebuild at a port the step names (was: only tier 1 anywhere) | `Generator.Ships070.cs` -> shipyards.json Ships + Rebuilds; `ShipCatalog`, `ClientSession.Fleet.cs` (YardRebuilds, profession offers, item materials) | secG #10-19 [high]; stats/prices [server] |
| Cannon hit cap 250 | the cannon accuracy rating (base + 3 x Cannon Fighting level - stance penalty + buffs/route) stops at 250; hit chance = rating - target dodge, 0-100 % | `CombatRules.CannonAccuracy/CannonHitPercent`, sea PvE and PvP volleys | secA #10 [high] |
| Oslo Fleet Contention | 20 bases, Devil 1 / Hades 5 points a tick, Glory + Fund | `FleetBattleDirectory`; docs/systems-070.md | secF #1 [high]; slot, layout, prize [server] |
| Roman / Glory Arena | FFA Fri-Sun 20-22 with title; team cups Wed/Sat 20:00 | `ArenaDirectory.Roman.cs` | secE #0/#1 [high] |
| Mayan 3F prisoner rescue | 4 executioners clockwise, 90 s each, chests, 2 bonus bosses + the King | `World.MayanRescue.cs`; `Generator.Content070` Add070RescuePrisoners | secC #9 [high]; timing [server] |
| Weekend siege window | Sat/Sun 20:00-22:00 | `ColonyDirectory.SiegeWindow` | secD #5 [high] |
| Events | NPCs, turn-ins, elks, drops, regatta; `/event force|off <key>`, `/event clear`, `/event list`; `Events` says which run | `data/game/events.json`, `GameEvents.cs`, `EventDirectory`, `ClientSession.Events.cs` | secH #0-#6 [high]; windows, amounts [server] |
| Boss balance | storm circle + warning + stun interrupt, sleep after the storm (wake on damage, Immune / Willpower resist), Physique vs the defence curse; armour item skills applied | `World.Bosses.cs`, `ClientSession.Bosses.cs`, `ClientSession.ItemSkillEffect`, `Generator.Buffs` ItemSkills; `BossFightSim` | numbers secC [high]; counters [server]; item skills [client] |

### The events (`data/game/events.json`)

| Event | When | NPCs (place) | Turn-ins / rewards |
| --- | --- | --- | --- |
| Fishing Day | weekends, every month | Fishing Contest Envoy: Athens (Jan/Jun/Nov), Venice (Feb/Jul/Dec), London (Mar/Aug), Edo (Apr/Sep), Semarang (May/Oct) | 100 of the month's fish (tuna, cod, salmon, sturgeon in October as in Oct 2008) -> 15,000,000 silver, once a month |
| Valentine's Day | Feb 7-21 | Mr. Romantic (Venice; sells roses 500 and chocolate hearts 1,000) | 9 Valentine's Roses + 1 Heart-shaped Chocolate in a party of two -> lover's dress (by sex) + 5 fireworks + 500 reputation, once a year |
| Mid-Autumn | Sep-Oct | Mooncake Chef (Quanzhou), Festival Envoys in 13 ports | 1 Mooncake ingredients per envoy a day; 10 ingredients -> Mooncakes; 5 Mooncakes -> Rare Gold + 1,000,000 |
| Regatta | Sundays | Race Starter (Athens dock) | sail Istanbul, Alexander, Tripoli, Venice in order and back; a port reached without sailing voids the run; places 1-3: 30M / 15M / 5M + Navigation Event Key |
| Christmas | December | Anna (Oslo), Colin (Stockholm), Priest (Athens), Cles Mance (Venice) | six named Christmas Elks in the suburbs of Oslo, Stockholm, Hamburg, London, Venice, Athens (each drops a Christmas meal); Anna: all six -> 10,000,000 + 20,000 reputation + Christmas Sock Pocket + X'mas Magic Wand; 2 meals -> Cake / Pudding / Gingerbread |
| May Day | May 1-7 | Labour Envoy (Seville, Athens) | gathering finds a Small Dumpling 10 % of the time; 10/20/30/40 dumplings -> the Lv 55/65/75/85 Redeeming Vouchers |
| Olympics | Aug 1-24 | Athens Olympic Backup, Olympic Volunteer (Athens), Beijing Olympic Receptionist | one escort a day (Olympic Audience) -> in Beijing: Voyage Gold Medal + a Shortbread + 500,000; the medal -> 50,000 Voyage exp + 200,000 |

Event NPCs are ids 960000+ (Fleet Contention Envoy 959999), placed beside an NPC of their scene; the elks are monsters
960000+ (`SummonedBy event:<key>`: out only while the event runs, back 5 minutes after a kill). Event articles the
catalogue lacked get a generic goods entry (photo 190101). Test `Gaps070Tests.The_2008_2009_events_run_...`.
While Christmas runs it snows in Athens Port only, and only there does a player get the Snowflake state
(docs/sea-and-sky.md "Holiday snow", test `HolidaySnowTests`).

# 0.70 world research import (2026-12-10)

`data/game/research-070/` holds the world research answers: `quests_found.csv`, `monsters_found.csv`, `drops_found.csv`,
`recipes_found.csv`, `gathering_found.csv`, `npcs_found.csv`, `discoveries_found.csv`, `ships_found.csv` and `rules_found.csv`
(each row has source_url, version and confidence), the report `RESEARCH_REPORT_WORLD_070.md`, the prompt
`RESEARCH_PROMPT_WORLD_070.md` and the `missing_*_070.csv` lists it answered. `Generator.ResearchWorld070.cs` loads them
(`ResearchWorld070Tables`, rows cite as `research <table> #<row> (<url>, <version>) [<confidence>]`) and applies them where they
beat a guess. Matching is by key/id first, then name plus place; a value the client gives [high] is never replaced.

| Domain | Applied | Not applied |
|---|---|---|
| Quests | rewards of quests whose Source said `rewards [low]` (id, the 17173 title the 2007 import matched, or StrategyWiki city + goods); skill names mapped (ELOQUENCE = Speechcraft, BATTLE = Sea battle) | rows whose 17173 cells are shifted (silver = reputation, stray digits), quests two rows claim, sourced rewards (listed as conflicts) |
| Monsters | named-row stats (Mayan bosses level 120, Mutant stormy lizard HP 4000) with an area check and a 5x sanity check | the 17173 npc.htm "level" (a region band), Queen Bee defence 110 (parse slip), Barbarian Champion (another scene) |
| Drops | listed drops added to research/boss tables; monsters on guessed keyword/tier tables get the research list (chances [low], the BuildResearchLoot rule); coin-only monsters get an empty table | items not in the namelist or unknown equipment; unlisted items from other sources stay (conflict note) |
| Recipes | success rule: 60% at the recipe level, +10% a level, cap 95% [medium] (recipes.json `Rules`, read by `RecipeBook.Chance`); ore smelting always succeeds [high] | per-recipe rows: makingitem.ini [high] keeps ingredients and levels; level differences noted |
| Gathering | per-offshore fishing catches (StrategyWiki Fishing [high]); generic catches below the lowest listed level stay; mining/lumber level bands of Athens, Istanbul, Alexander, Barcelona (a material no other node has stays) | planting (depends on the seed), suburbs without a district mark |
| NPCs | authenticator spots on the walk surface (Pascal, Shakespeare) | NPCs in another port or scene kind; 17173 exchange lists differ from the GameFAQs [medium] lists (kept, noted) |
| Discoveries | 17173 coordinates (world-map system; scene = the nearest port's world map) | names not in mapped.ini, spots over 600 from any port; grade bands differ for some (client grade kept) |
| Ships | fandom tier-band shipyard ports added to the hulls (T3-10) | the T1-2 row (birth ports and T2 yards together); 17173 class rows; rebuild rows (skill requirements only) |
| Rules | crafting rule (above); rules.json Sources cites the confirmations | rare boss respawn, loot protection, planting time etc.: no server setting |

Counts, unmatched rows and conflicts: `summary.json` notes "0.70 world research ..." and `research070.json` `World`.
Regenerating also picked up the hand-made gathering tool props (items/npcs drift that was already there before this import).

catalogue lacked get a generic goods entry (photo 140817, the client's medal/token icon [estimate]). Test `Gaps070Tests.The_2008_2009_events_run_...`.

# 0.70 research v3 (2026-12-10)

`data/game/research-070/v3/` holds the answers to `RESEARCH_PROMPT_ALL_REMAINING_070.md`: `report_v3.md` (sources and
mapping caveats: read it first), `quests_found_v3.csv`, `story_chain_stages_v3.csv`, `monsters_found_v3.csv`,
`drops_found_v3.csv`, `items_found_v3.csv`, `discoveries_found_v3.csv`, `rules_found_v3.csv` and an empty
`npcs_found_v3.csv`. Sources: IGG "Task Guide.xls" (Wayback 2007-10-13), the IGG Merchant Guild table and Monster.php page
(Wayback 2007), the Snail vc.woniu.com/2j land-monster pages (c)2008 and the 17173 newbie guide, all [medium].
`tools/OpenVCO.ContentGen/Generator.ResearchV3070.cs` loads them (`ResearchV3Tables`, rows cite as
`research <table>_v3 #<row> (<url>, <version>) [<confidence>]`) and runs right after the world pass, with its rules: a value
tagged [low]/[estimate] is replaced, a sourced value ([high]/[medium] research or the client) is kept and a differing v3 value
becomes a conflict; a sourced record only gets what it lacks (items, skill experience, amity).

| Domain | Applied | Confirmed | Conflicts | Notes / not applied |
|---|---|---|---|---|
| Quests | 170 | 141 | 6 | rewards by id: silver, EXP + skill ("Maneuver" = SKILL_NAVIGATE, eloquence = SKILL_SPEECHCRAFT), reputation, amity (from the notes: "AM+n", "no amity" = 0), items with counts, "Drawing of level N (a, b, c)" as a RewardChoice set; a row that lists EXP or items but no silver pays none (72401, 73203, 534). Not applied: 245 event/patch quests not in the 2007 sheets, 85101 and 63207 (ambiguous rows), 74102 silver 80,000,000 (typo guard at 50,000,000; ours was already that value from 17173, kept), 85202 reputation -200 (a loss is not modelled; its silver 20,000,000 and EXP were applied as written), titles, amity with another nation, and about 50 distinct reward items the server has no record of (hat/dress drawings, dungeon passports, charts, Telescope, Pilot, Islam koran, ...) |
| Story chains | 24 ids | - | - | 22 chains whose sheet stage count differs from our ids. Stages map in order and proportionally: stage i of k pays on id ceil(i*n/k) of n (the last stage on the last id; stages landing on one id add up); a stage lists the whole reward (no "S+" = no silver; E = Speechcraft, V = Voyage, SB = Sea battle: the largest is the EXP, the others SkillRewards). Choose-one stages between currency bundles are skipped (RewardChoice picks items only). Notes only: 503 (choice, already [high]), Ambition to Venice and Comprehensive war of Europe (alternative endings, not consecutive stages), Revival of Mongolia, Combat violence, Crete, bullfighter (all choices), Jarolim (the sheet's 516 is "Caroline" with a conditional second reward). research070.json `WorldV3.Chains` lists each mapping |
| Monsters | 0 | 232 | 13 | every Snail stat equals ours except 13 monsters whose stats come from StrategyWiki/17173 [medium] (mostly swapped pairs: Dry/Bewitched Mummy, Viking Axeman/Gunner, Spotted/Striped Tiger, the three Barbarians, Scimitar/Polearm Golum, Queen Bee defence 110) and are kept (the Vikings, tigers and mummies were put right on 2026-12-25, `Generator.MonsterNames070.cs`, docs/research/bbo-deep/land.md); the Viking/Barbarian variant guesses are tagged [low]. IGG aggressive flags all match; IGG looks are notes only (models stay) |
| Drops | 36 | 92 | 41 | Snail lists (no chances): guessed keyword/tier tables become own tables (chances [low], the world-pass rule); sourced tables get the listed items they lack ([low] chances); items of other sources stay (conflict note). Not applied: medals/rings/pendants and "special" recipe books with no namelist item, unknown equipment, Viking/Barbarian variant rows |
| Items | 16 | 16 | 0 | where-obtained text added to the goods Source of 16 materials; every named monster drops them after the drop pass. Fur/Horn of Palladium (= guardian beast, [low] guess): note only |
| Discoveries | 50 | 3 | 23 | the client grade (finding_*.ini [high]) stays (23 IGG grades differ); a spot still guessed ("spot near X ... [low]") moves near the IGG birth-place port with the BuildDiscoveries rule, still [low] (no coordinates); dungeons/islands use the nearest port (Pyramid = Alexander, Crete = Athens, Mallorca = Barcelona, ...). Sicily, Santa Maria Island, Congo Jungle, Emperor Mausoleum: no port, spot kept |
| Rules | 1 | 14 | 1 | log -> timber processing never fails (recipes.json, as smelting); 14 confirm rules.json/seanpcs.json/code settings (rules.json Sources "Research v3 0.70"); bank 120 slots / 50,000 weight vs SharedStorageSlots 240: kept; 6 have no server setting (extra warehouses, crop time, grapple retry, melee exit, prison rank loss, figurehead upgrade) |

Counts, conflicts and notes: `summary.json` notes "0.70 research v3 ..." and `research070.json` `WorldV3`.

# 0.70 research v4 (2026-12-10)

`data/game/research-070/v4/` holds the fourth research pass: `report_v4.md` (sources and confidence rules: read it first),
`quests_found_v4.csv` (141 rows / 136 quests), `story_chain_rewards_v4.csv` (15 chains), `discoveries_found_v4.csv` (486
with coordinates, 97 fuzzy name matches, 7 building finds), `discoveries_tid16264.csv` (x, z, name + source URL), `drops_found_v4.csv` (282 rows,
no chances), `monsters_found_v4.csv` (21), `items_found_v4.csv` (27), `npcs_found_v4.csv` (70 shop rows, 40 ports) and
`rules_found_v4.csv` (32). Sources are mostly IGG English pages of 2008-2009 (official site, news, forum guides), which the
report rates [high] and lets beat earlier [medium] Chinese/2007 values. `tools/OpenVCO.ContentGen/Generator.ResearchV4070.cs`
loads them (`ResearchV4Tables`, rows cite as `research <table>_v4 #<row> (<url>, <version>) [<confidence>]`) and runs right
after the v3 pass (items: after the part-2 item research). Rules as in v3: a [low]/[estimate]/guessed value is replaced; a v4
[high] row replaces an earlier [medium]/[low] one and the old value goes to a note (and the record's Source, "was ..."); a
difference with an equal or higher source is a conflict and ours is kept. Counts are in generated `summary.json`, every
conflict and note in `research070.json` `WorldV4` (with `Chains`, `Shops`, `Rules` and `DiscoveryTransform`).

| Domain | Applied | Confirmed | Conflicts | Notes / not applied |
|---|---|---|---|---|
| Quests | 31 | 43 | 3 | rewards by id (silver, EXP + skill, SkillRewards, reputation, amity, items, item choices as RewardChoice). A guessed quest gets the row's full reward (unlisted currencies 0); [high] IGG beats [medium]: 5180250 Valuable Artwork 80,000 / 150,000 -> 8,000 silver / 5,000 Eloquence, 536 Koran (building find) 300,000 / 500,000 -> 10,000 / 5,000 + 200 reputation + amity 10, 5280700 Book of Death; 5160350 Jarolim was guessed (now 5,000 silver, 125 reputation, amity 8). Conflicts: 5260200 and 5270250 (another skill than v3, same confidence). Notes (155): rewards that are no server items (Tortue jewellery and pirate gear, Certifications of Aid, Purified/Refined products, gift packages, toolboxes, drawings, passports, relics), titles, buffs, random prizes, choices between currency bundles (532, 5030200, 5160350, 5290400, 5350600, 694), whole-chain rewards already paid on the first step (506, 517, 538) |
| Costs | 4 | 51 | 15 | what a "reward" really costs: silver -> the quest's Fee (paid at the hand-in), items -> the Bring objective (Item/Count or Requires). Confirmed: the Tortue Trade Voucher exchanges 46-57, Fishing Day 96-102, colony 148/150 (25,000,000), Christmas 557-559, most jewellery exchanges. Conflicts: seven 1.15 jewellery exchanges whose Evidence of Hunt count differs from the 0.70 client task text (441, 459, 462, 465, 468, 471, 474: client kept, the rates changed between versions) and the 1.14 refine quests 162-172 whose extra prop (Amur Grape, Glave, Lucky Cat, ...) is no server item. Notes: cost items the server lacks |
| Story chains | 0 | 19 | 3 | story_chain_rewards_v4 [medium] compared with the v3 stage of the same name (equal confidence): 19 equal; Comprehensive war of Europe Prepare for war / Alliance (the two branch rewards are swapped between the sources) and Bordeaux grapes Villain's trick (2,000 vs 3,000 silver) are conflicts, v3 kept; 13 choose-one or unmatched stages are notes |
| Discoveries | 488 | 5 | 2 | coordinates of 486 rows (incl. fuzzy matches with similarity >= 0.75) and the building-find rewards. **Transform: identity.** The 307 raw tid16264 names that match a discovery already placed from 17173 coordinates by the world pass agree within 20 units for 273 (mean offset 0.20, 0.27), so research (x, z) = our world-map (X, Z); the scene is the nearest port's world map (at most 600 away), as in the world pass. A guessed spot ("region band", "IGG birth place") is replaced; a world-pass spot more than 30 away stays (conflict: Pterophyllum Scalare, 78 away); 7 grades that differ from finding_*.ini keep the client grade. Notes: Ramayana (no quest named 'The Phantom of the Old Grave'), the Bullfighter's Cloak and Chalice of Parthenon (relics, not articles), titles |
| Drops | 38 | 64 | 14 | IGG Monsters Guide lists (2010), handled as the v3 Snail lists: guessed tables become own tables ([low] chances, the world-pass rule), sourced tables get missing items, items of other sources stay (conflicts). Notes: medals/rings/badges and named parts the server has no record of |
| Monsters | 3 | 7 | 16 | Ancient Tyrannosaurus Rex respawns weekly (RespawnSeconds 1200 -> 604800); Imperial's Grave Robber and Reykjavik Monster drop no coin. Rain Forest / crocodile / Elftiger / grave robber stats are for other levels than our client-floor levels (conflicts, stats not applied); Hydra lists the pre-raise stats (note); Guardian Beast and Firewolf equal ours. Boss behaviour: Lizard man Lens summons confirmed; Rowan's enraged state listed. **Lv0-10 passive:** 180 of 186 land spawns of level 0-10 were already passive (Aggressive is data-driven, World.cs); the 6 aggressive ones are level-10 quest bosses (Mad Blacksmith, Greedy Merchant, Evil Alchemist, StrategyWiki "bosses aggressive" [medium]) and stay aggressive (conflicts); the hand-made Depressed Poet (data/game/monsters.json) is listed |
| Items | 27 | 13 | 7 | origin, exchange cost and the icon URL as posted (text only; no image is fetched) appended to the goods Source of the 27 jewels/treasures; the exchange cost is compared with the part-2 item research: 7 differ (Defensive Necklace/Signet/Finger Ring, Magical Defense, Cursed, Starring, Favored Finger Ring: text kept, the quest objective is the client's). Pure Gold Mask NoWear already set (confirmed). Stats exist only as screenshots (not applied) |
| NPC shops | 3 | 1 | 0 | IGG City page (2008 [high]) per port: named articles that are server items go to the NPC's shop where its stock is copied or from the GameFAQs lists (Bordeaux Blacksmith + Espandon Sword); shipyards get the ram/hook levels the page names over the fandom list [low] (Seville + level 7, Zhigu + level 10; Istanbul confirmed). Notes (142): classes of articles ("tools and weapons Lvl 1-11"), drawings (no server articles), clothes the server lacks, mines/paint/shot types/cannons/armour (no shop articles), dungeon licences (namelist passports, no goods record), London Item Seller prices of articles the server lacks, ports with no generated NPC of that role (Athens, several tailors) |
| Rules | 3 | 13 | 1 | see below |

Rules implemented in code/data:
- **Bank coffer = shared storage, 120 slots / 50,000 load** (IGG Newbie Guide, vc.igg.com/getting aid=112, 2008 [high]). This settles the v3 conflict: our 240-slot, unlimited box was a server choice ([server]), and the v3 row (120 / 50,000, 17173 [medium]) now has a [high] English source behind it. `Economy.SharedStorageSlots` 240 -> 120 and new `Economy.SharedStorageLoad` 50000 (rules.json and `GameRules` defaults). Nothing is deleted. Stacks already kept in slots above 120 still show and can be taken out, or topped up in place. A box already over 50,000 loads keeps its contents. New stacks need a free slot within 120 and room within the load (`ClientSession.WarehouseDeposit`, `OpenStoreLoadMax`).
- **Stall repair by someone who cannot make the article lowers its max durability** (IGG forum Repairing guide, tid 5869 [medium]). In `ClientSession.RepairAtStall`, a stall owner with the recipe and the skill level restores the lost maximum too (MaxLoss 0). Otherwise the stall repair costs maximum durability, as an NPC repair does (`FleetRules.RepairMaxLossPercent`).
- **Purified/Refined gear cannot be repaired by normal means** [medium]. Eleven generated Purified/Refined articles with durability are marked `Unrepairable` (items.json ItemProps); the server already refuses repairs of such articles. The mark belongs to them, to the 40 plain shop weapons and to the tools (0.70 suspend_goods.ini), not to what a craftsman makes of a shop weapon: `DropShopWeaponMark` takes it off the copied data (120 weapons, 2026-12-25).

Rules confirmed: warehouse 18 slots / 500 loads / 500 silver a load; SP regen 5/s +1 per Healing level; right-click equips gear; gathering tools stop at durability 1; smelting and timber 3:1 with no failure; notoriety +1 for an attack, +2 for a kill; logbook hand-in at an identifier for silver and reputation; ship repair at the Shipyard Boss; the bank pays no interest; skill stages and stunt points.

Conflict: skill cap 120 (v0.30 patch list [high]) against `Skills.PhaseTwoCap` 100 [high]. Ours is kept, because the cap moves every skill curve and item requirement.

Built 2026-12-24: timed self-repair (durability equal to the craft skill level every 10 s), the Repair function on articles the captain can make himself (ClientSession.RepairMyself), not on the move, in a fight or beside an NPC (the guide's zone exits are left out).

Listed only (no close mechanism): fishing success of 40 % at level 1 (gathering never fails in the server, and the source gives no curve); extra warehouses in other cities; booth models; amity-dependent trade tax; storms; the equipment-loss rate with notoriety; jewellery self-repair; the refined White Dragon skill 119; holy water; black-market amity for Trade Vouchers; client-side SP/load warnings; gear stopping at durability 1 instead of 0.

# 0.70 research v5 (2026-12-11)

`data/game/research-070/v5/` holds the fifth research pass: `report.md` (read it first), several overlapping runs of the
same tables (`monsters_found_a..d`, `rules_found_a..d`, `quests_found_a/b`, `drops_found_a/b`) plus `discoveries_found`,
`items_found`, `npcs_found` and two raw discovery dumps (`discoveries_woniu_raw_393.csv`, `discoveries_52pk_raw_576.csv`,
counted only). Every row carries `game_version`. Much of it re-runs the v3 sources (17173, 52pk, Snail/woniu) with that
column added; the new material is 2014-2016 video readings (Hurricane Island runs, open-world mobs), the Snail
refine/fishing/special quests, 52pk drop lists without chances, Snail shop stock (Chinese names) and 35 appraisers, 43 later-era
wiki item tooltips and about 64 rules. `tools/OpenVCO.ContentGen/Generator.ResearchV5070.cs` loads it right after the v4 pass.

**Merge.** `ResearchV5Tables` joins `<stem>.csv` and `<stem>_<a-z>.csv` into one table `<stem>_v5` and dedupes rows on their
value cells (everything but game_version, source date, confidence, notes). Of duplicates the best-sourced copy is kept:
confidence rank first, then a file that has game_version (the d files only have source_date_or_version, which is copied into
it), then the number of filled cells. Rows read/kept: monsters 748/363, rules 147/64, quests 490/488, drops 669/667,
discoveries 473/472, npcs 155/155, items 43/43. Rows cite as `research <table>_v5 #<row> (<url>, <version>) [<confidence>]`.

**Era rules** (AGENTS.md). Each row is read as `igg` (0.70 / IGG 2007-09), `cn` (Chinese 2005-09: 17173, 52pk, woniu, sina)
or `later` (Atlantis, March to Glory, Cretan/New Era, live IGG build, 2010+ wiki/fandom, BBO, any 201x/202x video, "not in
0.70"). Trusted rows (igg, cn) go through the v3/v4 rules: a [low]/[estimate]/guessed value is replaced, a better source beats
a worse one (old value to the Source, "was ..."), a difference with an equal or better source is a conflict and ours is kept.
Later rows never replace a value directly: monster HP readings feed the refit below, everything else is a note. Items: the 43
tooltips are all later-era (2017 wiki); none is applied, and strong early weapons (attack 25+ at level 20 or less, the later
"newbie weapon" that trivialised the early game) are listed as rejected. Starting gear stays at the 0.70 values (Short Gun 7,
Cutlass 4). BBO HP is 2x 0.70 and BBO quest EXP about 6x; neither is used here.

| Domain | Applied | Confirmed | Conflicts | Notes / not applied |
|---|---|---|---|---|
| Quests | 46 | 326 | 65 | rewards by id, best row first (trusted, then woniu > 17173 mission DB > other, then confidence). Chinese skill words are mapped (机动 navigation, 口才/经验 Eloquence, 海战 sea battle), bundles in the EXP cell split, friendship +N read as amity, "reward: <中文> xN" items resolved through the namelist, "no silver or exp reward" read as 0/0. Choice rewards (A)/(B) are notes. E.g. the 1.14/1.15 Purified/Refined quests 151-169 and 431-436 pay nothing (they were 10,000 / 400,000 guesses); 112-117 navigation challenges 15,000-100,000 + reputation; the Adventurer 933xx/934xx milestones 1,500-3,000 silver (17173 2005 [medium]; the 30,000-150,000 BBO calibrations go). Conflicts: the 2005 CN guide against IGG English values (IGG kept) |
| Monsters | 0 | 242 | 12 | trusted stats compared as in v4 (kill EXP applied only where ours is still the 17173 curve). 75 later rows: HP readings go to the refit; sea captains/raiders (hand-made seanpcs.json) and unknown names are one note each |
| Drops | 13 | 42 | 34 | 52pk/Snail lists as v4 (guessed tables become own tables with [low] chances, sourced tables get missing items, other sources' items stay). Five drop materials the server had no record of are created (EspRes000456/459, IDName00001045/2139/13263: photo of Hide, price 15+12*L [low]) |
| Discoveries | 48 | 377 | 10 | coordinates; transform identity again (141/147 52pk and 214/221 17173 pairs within 20). Guessed spots move, world-pass spots more than 30 away stay (conflicts) |
| NPC shops | 12 | 55 | 0 | Snail city stock per role (Blacksmith, Tailor, Item Seller, Alchemist, Shipyard), Chinese names resolved through the namelist, added only to replaceable shops; the 35 appraisers are a note |
| Items | 0 | 0 | 0 | 43 later-era tooltips listed (research070.json WorldV5.Items) |
| Rules | 0 | 0 | 0 | 64 rules listed with their era (WorldV5.Rules); none needs a code change beyond the v3/v4 ones |

Counts are in generated `summary.json`; every conflict, note, era count and HP reading in `research070.json` `WorldV5`.

# 0.70 research v7 (2026-12-11)

`data/game/research-070/v7/` holds the seventh research pass (a new run of 2026-12-11 evening; the researcher named the files
`*_found_v4.csv` and `report_v4.md`): the IGG English vc.igg.com 2008 task guides (Wayback), the 52pk 2007 pirate-boss ship
compilation and 2007-04-03 treasure-map post, the official Snail tables of smuggler/armed/trade/patrol ships, colony and
Costume Festival pages, 17173 discovery coordinates, and the archived IGG English forum and news pages (2007-2009).
`tools/OpenVCO.ContentGen/Generator.ResearchV7070.cs` (`ApplyResearchV7070`) runs after the v6, sfvc, igg-site and woniu
passes, just before the BBO pass and the refit.

**Only what is new.** `ResearchV5Tables` with suffix `v7` (the file pattern now also takes `_v<n>` names) drops a row when its
value cells equal a row of `research-070/*_found.csv`, `v3`-`v6`, `ru-forum`, `forums-en`, `web`, `sfvc`, `igg-site`, `igg-forum` or `woniu`, or
when it restates a fact one of them holds under another schema (same quest id with the same silver and EXP, same monster
with the same HP and attack, same monster/item drop pair, same NPC in the same port, same discovery at the same spot, same
item stats, same rule text). Read/known/kept: quests 644/321/323, drops 584/29/555, items 178/16/162, npcs 180/66/114,
discoveries 382/1/381, monsters 66/1/65, rules 73/0/73. Rows cite as `research <table>_v7 #<row> ...`.

**Rules.** The v5/v6 appliers and era reading are reused with the v7 counters swapped in (`_v5Run` = "v7"): igg/cn rows may
replace a guessed value only; IGG "A New Era of Conquest" 2009 rows are later era (notes). Additions for v7:
- Sea ships (65 stat rows and 533 drop rows: 14 pirate bosses, smuggler/armed/trade/patrol ships) are listed in
  `WorldV7.SeaShips`; sea NPCs are hand-made (`seacombat.json`).
- Items: stats an earlier pass already took from a source ("... (were the estimate)": v6, woniu) count as sourced, so the
  52pk 2007 treasure-map post does not overwrite the official Snail figures (Gigantic Sword stays 215 attack, not 245).
- 74102 Plantation Expansion keeps 80,000,000 silver (official IGG task tables 2007-10, 2008-12 and 2009, and the 17173
  table); the 8,000,000 of fr.wikibooks, the sfvc forum, 52pk 2007-03-11 and BBO 1.9 is a listed conflict. 63003 is left as the
  igg-site pass set it.

| Domain | Applied | Confirmed | Conflicts | Notes / not applied |
|---|---|---|---|---|
| Quests | 0 | 6 | 1 | Colony quests 145-150 confirmed by the Snail colony table (no silver/EXP); 74102 conflict above. 323 notes: 280 rows with no quest of ours (93 Snail instructor quests, 81 IGG 2009 New Era quests, 25 Costume Festival quests, 59 IGG story sub-quests finer than our chain steps), 35 item/title-only rewards, 6 EXP of skills the server lacks |
| Monsters | 0 | 0 | 0 | all rows are sea ships (listed) |
| Drops | 1 | 0 | 1 | Ancient Tyrannosaurus Rex: Windstorm Stone, Hide, Perfect hide, High class chine added [low] (IGG forum kill report, Dec 2007); 13 jewellery-series articles unknown to the server listed |
| Discoveries | 0 | 0 | 0 | coordinate check 30 of 100 pairs within 20: not the identity, nothing placed; 70 appraisal rewards listed |
| NPCs | 0 | 38 | 0 | 76 Costume Festival / Chinese-version NPCs not in that port: listed |
| Items | 0 | 5 | 7 | 52pk 2007 treasure-map stats differ from the sourced Snail ones (Gigantic Sword 245 vs 215, Dragon Edge 261/HP 400 vs 245/300, Axe of Minotor 314 vs 319): kept; 12 treasure articles name no server article |
| Rules | 0 | 0 | 0 | 73 listed with their era (`WorldV7.Rules`) |

No v7 row brings Sina-style silver per kill, so the silver refit is not re-run. Counts: generated `summary.json` ("0.70 research
v7 ..."); every conflict, note and sea ship: `research070.json` `WorldV7`.

# 0.70 research v6 (2026-12-11)

`data/game/research-070/v6/` holds the sixth research pass: `report.md` (titled "v3 report", with the Update 1-3 sections
added) and one file per table (`monsters`, `drops`, `quests`, `items`, `npcs`, `discoveries`, `rules_found.csv`). The
tables are cumulative: they repeat v5 (and some v3 rows) and add the 52pk 2004-2008 guides, the Sina 2005-04-28 item and
monster tables, the 17173 item tables and monster atlas, and the official Snail task encyclopedia (vc.woniu.com/rwxj: explorer,
story and event quests). `tools/OpenVCO.ContentGen/Generator.ResearchV6070.cs` (`ApplyResearchV6070`) runs after the
forums-en pass and the item research, before the BBO pass and the refit, so the refit sees the new sourced points. The
treasure-guide and planting steps run after the refit, as before.

**Only what is new.** `ResearchV5Tables` with suffix `v6` drops every row whose value cells (all columns but game_version,
source date, confidence, notes) equal a row of `research-070/*_found.csv`, `v3`, `v4`, `v5`, `ru-forum` or `forums-en`.
Read/known/kept: monsters 669/363/306, drops 1590/667/923, quests 1017/488/529, items 592/43/549, npcs 304/155/149,
discoveries 746/473/273, rules 128/64/64. Rows from voyagecenturyonline.ru restate the RU forum pass with other columns and
are counted as duplicates (21 monsters, 47 drops, 1 quest). Rows cite as `research <table>_v6 #<row> (<url>, <version>) [<confidence>]`.

**Rules.** The v5 era reading and rules (AGENTS.md): igg/cn rows may replace a guessed value, a sourced value is kept and a
difference is a conflict, later rows (7 rules) are notes. The v5 appliers are reused with the v6 counters swapped in
(`_v5Run` = "v6"). Additions for v6:
- Quests: a reward offered as a choice ("Choice: ...", "A: ... or B: ...", "option 2") is a note. A story-chain step counts
  only when a second source agrees (another page with the same silver, or the row says another guide matches): the 52pk
  2004-2005 chain tables map steps to our ids by the researcher's own guess and their early-CN numbers differ widely from the
  official table. A row that lists only part of a reward (no silver cell, "exp only") fills a sourced quest's empty fields but
  is compared only on a guessed quest (applying it would zero what it does not list).
- Monsters: Sina 2005 rows (level, boss flag, silver per kill) compare the level and replace a still-interpolated silver
  range [low]; their levels become anchors of a second silver refit (below). 17173 atlas and 52pk spawn-area rows (display
  tier / area only) are name checks. Rounded guide HP ("about 300000") is compared within 10 %, never applied.
- Drops: the list rule of v4/v5; sea-battlefield captains and royal fleets (hand-made sea loot), silver and discovery-item
  cells are notes, and an article the server has no record of is not created (this pass runs after the item research).
- Items: resolved by key, Chinese name (mapped.ini) or English name. Hand-made props (data/game/itemprops.json, the 0.70
  values) are compared only; a generated article whose stats are still an estimate (a quality variant's copy of its base
  [low], a catalogue guess) takes the row's attack/defence/hit/dodge/HP/SP (best row first: 17173, 52pk, Sina 2005). Skill
  requirements, prices and durability are compared or listed only. A weapon of level 20 or less with attack 25+ is rejected.
- NPCs: story and event NPCs are checked by name and port; positions are never moved.

| Domain | Applied | Confirmed | Conflicts | Notes / not applied |
|---|---|---|---|---|
| Quests | 13 | 232 | 18 | Official Snail explorer rewards replace guessed ones (e.g. 91601 30,000 -> 3,000 silver, 94601-94603 300,000 -> 60,000 silver + 74,800 navigation EXP: the guesses were above the 2008 table); story 515 (two 52pk guides agree: 10,000 silver, 1,000 sea-battle EXP, 250 reputation) and 5461000 Revival of Mongolia (9,999,999 silver, 100,000 navigation EXP, 999 reputation; 2005 table and 2005-06-06 guide). Conflicts are mostly the 2004-2005 chain tables against sourced story values (kept). 283 notes: ids we do not have, choice rewards, single-source story steps, item-only event rows |
| Monsters | 50 | 86 | 0 | Sina 2005 per-monster silver replaces interpolated ranges (e.g. Grizzly/Brown/Black Bear 268-341 -> 283-330, King Kong 2573-3002 -> 2216-2585); levels agree. 118 atlas/spawn-area names checked; battlefield captains and named sea bosses have no land spawn |
| Drops | 0 | 46 | 33 | Sina 2005 lists confirm 46 tables; 33 tables hold items the Sina list does not name (kept: other sources). 18 listed articles unknown to the server are listed, not created |
| Discoveries | 0 | 8 | 1 | coordinates of the explorer-quest targets (identity transform, 8/9 pairs within 20); 87 antique appraisal rewards and 35 inshore-fishing shells listed (no model for them) |
| NPCs | 0 | 67 | 0 | 84 guide NPCs not in that port (Chinese-version event placements, translated names): listed |
| Items | 32 | 217 | 17 | 217 17173/Sina stats equal our 0.70 props. Applied: the Sina 2005 quality variants (高级/轻巧/宽刃, 精准/速射) get their own attack/hit/defence instead of their base article's copy (e.g. 高级短剑 4 -> 6 attack + 5 hit, 高级西洋剑 14 -> 21 + 15 hit). Conflicts: treasure suits and relics (52pk 2005 values below our sourced ones) and two Sina 2005 leather armours (hand-made kept) |
| Rules | 0 | 0 | 0 | 64 listed with their era (WorldV6.Rules) |

**Silver refit (v6).** `RefitSilverV6070` re-interpolates the spawns still on an interpolated range [low] over the Sina 2005
levels, the RU forum 2007 anchors and the 24 level anchors the Sina monster table adds (levels 32-86, normal and boss): 32
spawns re-estimated, still [low]. The monster HP fit, kill EXP and the quest-reward refit then run as before (v5 section below)
with the new sourced points; no HP formula changed (v6 brings no new documented 0.70 HP point).

Counts are in generated `summary.json` ("0.70 research v6 ..."); every conflict, note, item comparison and NPC check in
`research070.json` `WorldV6`.

# Refit of the remaining estimates (v5, 2026-12-11)

`tools/OpenVCO.ContentGen/Generator.Refit070.cs` (`RefitEstimates070`, last step before WriteAll, after the BBO pass) refits
what is still a guess on every sourced point, v5 included. Sourced values are never touched; a refitted value says so in its
Source ("HP refit", "rewards refit", "was ...") and stays [estimate]/[low]. Report: `research070.json` `Refit`.

**Monster HP (Hurricane Island).** The later-era video HP is converted to 0.70 only where the era ratio is known to be stable:
- Ratio: the four Hurricane spawns with documented 0.70 HP that also have a clear later reading (Taskmaster Rowan 300,000 /
  321,418, Lizard man Lens 310,000 / 331,800, Golden pirate mineworker 30,000 / 30,352, Mutant stormy lizard 4,000 / 4,036)
  give later/0.70 = **1.04** (geometric mean, all within 15 %: stable). Open-world low-level video HP is exactly 2x ours
  (BBO-era doubling), so it is not converted.
- 18 still-estimated Hurricane monsters get HP = median clear reading / 1.04 [low] (readings marked uncertain/partly hidden
  are skipped; a result above 8x or below 1/4 of ours is rejected). Since 2026-12-30 (owner) seven kinds of the Cliff valley keep our estimate (`CliffValleyEstimates`: both lions, Grey-winged vulture, Deinonychus, Stegosaur, Barbarian beast trainer, Barbarian Witch), because with the videos' HP a lone captain could not beat them; the readings below were the values before. E.g. cliff valley lions 46,745 -> 145,924, Deinonychus and
  Stegosaur ~47,000 -> 324,084, Barbarian chieftain Patty 480,918 -> 717,477, Dante 508,647 -> 628,838, Cave manis 41,512 ->
  72,020, crocodiles about equal. Seven monsters with only unclear readings keep theirs (lion king, Giant vulture, the two
  Hoiins, War Dancer, Grave zombie, Grave blood corpse).
- Family070 factor (HP = factor x attack/defence base, `LandHpFit.Family070Base`): refitted per rank as exp(median ln(HP/base))
  over the **documented 0.70** Hurricane population lines, used only with 5+ such lines. The converted later-era lines are
  reported beside it but do not move the factor:

| Rank | Lines (documented + converted) | Factor in use | with the converted lines | RMSE ln (in use) |
|---|---|---|---|---|
| normal | 2 + 14 | 8.61 (kept: 2 documented lines, x6.1 and x12.1) | 18.52 | 1.047 (0.660 at x18.5) |
| elite | 1 + 2 | 15.94 (kept) | - | 1.96 |
| boss | 2 + 2 | 29.49 (kept) | - | 0.377 |

  Tried and rejected: applying x18.5 to the 81 remaining fitted Hurricane spawns (median change 2.15x) pushed the full Hurricane
  clear of the geared level-120 party to 196 min (> 180 min copy lifetime) and left floors 1601021/1601024 with no normal
  mob in the researched Lv 100-120 kill-speed band (gaps3 Q3, 12-25 s; InstanceBalanceTests). The two documented 0.70 normals sit
  at x6.1 and x12.1, around the old x8.6, so the later-era trash readings are not taken as the 0.70 curve. With the 18
  conversions alone the balance tests pass (Hurricane clear within the lifetime, no deaths). Mayan floors and the open-world
  fit are untouched (no stable-era points there).

**Kill EXP.** Documented kill EXP against the 17173 level curve: normal x1.00 (93 lines), mini-boss x5.00 (31), area boss x7.5
(9). All within 15 % of the multipliers in use: kept (332 fitted spawns unchanged).

**Quest rewards.** 214 guessed rewards, 832 sourced quests as peers:
- kept: 43 cost quests (Fee, Requires, Exchange), 43 steps of chains that have a sourced step, 87 without enough peers;
- story steps of unsourced chains: the per-step reward of the 31 sourced chains (chain total / steps: silver median 40,000,
  lower quartile 10,000, reputation; 10 steps);
- others: 4 neighbouring sourced ids of the same list (same category, same id/100, |id diff| <= 3), else 5+ peers of the same
  category and kind, else of the category;
- slow rule: the median where it is at or below the guess; where it is above, the lower quartile (never below the guess), and
  only on four neighbours or the story set. A whole category only lowers a guess.
- result: 36 rewards changed; silver total 599,987 -> 205,667, EXP total 70,660,750 -> 61,753,960 (no inflation). E.g.
  instance daily Kill quests 30,000-40,000 / 1.2-1.6 M -> 0 / 500,000, Bring 10,000 / 400,000 -> 2,000 / 250,000, the
  "new" redeem quests 871-882 -> 0, Adventurer 93603 720 -> 48,000 silver (its four neighbours).

**Unchanged** (no 0.70-era point in v5): mob silver (316 interpolated spawns, Sina table; since re-fitted with the RU forum 2007 anchors, see "RU forum 2007"), respawn (123 estimated, gaps3 bands),
drop chances (914 guessed spawns, BuildResearchLoot), item prices (195 estimated articles, price ladders). v5's silver rows
are 2010 footage equal to ours and its item rows are 2017 tooltips.

**Gap lists.** `RESEARCH_PROMPT_ALL_REMAINING_070.md` and the `missing_*.csv` lists were written by hand (commit 763b7ad); the
generator does not produce them, so they are not regenerated here.

# RU forum 2007 (voyagecenturyonline.ru, 2026-12-11)

Research: `data/game/research-070/ru-forum/` (CSVs with game_version, source_url and post_date per row; the topic texts
themselves are not in the repository, only the extracted facts). Applied by `tools/OpenVCO.ContentGen/Generator.ResearchRu070.cs` right after the v5 pass, same rules
as v3-v5. Report: `research070.json` `RuForum`; counts in summary.json "RU forum 2007 ...".

**Era.** The Russian players of 2007 played on IGG's English servers (Columbus, Magellan, Da Gama, James Cook; poll topic 76,
Apr-Aug 2007); there was no Russian server in 2007 (Netville is named as Russia/CIS publisher in the site news of early 2008).
So every row is IGG English 2007 (AGENTS.md tier 1). The client version is not stated in the posts.

**Sources.** Topic 986 "Всё про МОБОВ" (Aug-Sep 2007: 21 land mobs with HP, attack, defence, silver, drops; Lemnos, Thassos,
Cyprus, Sicily; the Thassos bee quest; Barbarossa II), topic 1027 (Merchant Guild Master lists of Athens, Istanbul, Beirut,
Alexandria, 24.8.2007), topic 95 (identifier list, 12.4.2007), topics 862/968/1510 (quest walkthroughs), topics 963, 1005, 564,
644, 836 and others (gathering, treasure maps, rules), and the site's monster band list (`/?act=about_game&what=32`).

**Rules and results.**
- HP was counted by players [medium]; attack/defence come from the author's method (max damage dealt vs own attack) [low] and
  are only listed (`RuForum.Stats`). Every forum mob with a spawn already has HP from the 17173 2005 table [high]: no HP
  changed, so the HP refit is unchanged. 15 differences are conflicts (Stinky Mummy 780 vs 1035, Bewitched Mummy 170 vs 225,
  Tomb Raider Leader 650 vs 760, Wolf Lord 320 vs 360, Queen Bee 310 vs 335, Evil Alchemist 300 vs 205, smaller ones 3-12 %).
  Goat, Bellwether, Wild Wolf, Jackal, Killer Bee match. Abdallah (Thassos, HP 450) has no spawn: listed.
- Silver: an observed range replaces a range interpolated by level [low] (tomb raiders 220-260, mummies 210-280, Stinky Mummy
  500-550); a sourced range that overlaps confirms (Goat, wolves, Wolf Lord, Queen Bee, Tomb Raider Leader).
- Silver by level: the spawns still on the Sina interpolation are interpolated again over the Sina 2005 levels plus the forum
  anchors (level 26 normal 220-260, level 29 normal 210-280, level 29 boss 500-550); 89 spawns between levels 29 and 45 moved
  down (e.g. bears 332-388 -> 268-341, cannibals 375-437 -> 327-402). Still [low]. `RuForum.SilverFit`.
- Barbarossa II (seacombat.json, hand-made): sailors 417, hull 4615, sail 14957, respawn 1200 s and spot match the forum; the
  captain's boarding stats (HP 602, attack 45, defence 30, hit 121, dodge 41) are listed only.
- Drops: the v4/v5 list rule. Treasure map pieces ("very rare", no rate) are not added.
- Quests: matched to task.ini ids by the city list order and meaning. The forum shows that the earlier order match had shifted
  the 17173/StrategyWiki lines of Istanbul 72605, 72606, 72608, 72609 and Alexandria 73201 by one quest: where our reward equals
  the forum line of another quest of the same giver, the forum's own line replaces it (5 quests). Conflicts kept: Beer
  Festival/Viscount's Mansion amity 6 vs 1, Purchase Olives 600/800 vs 900/1200, Purchase Tomatoes 500/1000 vs 1000/2000, Help
  the Old Woman 100,000 vs 200,000 silver. Not in quests.json (listed): 72404, 72604, 73204, the bee quest 950201 (task.ini has it;
  reward 1,000,000 silver, 1,200,000 Maneuver, rep 250, Cannoneer Hat drawing, title Brave Explorer: three independent 2007
  posts, plausible for 2007), the Great Footprints logbook and the pearl chain of topic 1510.
- NPCs and the site's band list: name checks only.

# 0.70 item research (2026-12-10)

Research: `data/game/research-070/items/` (REPORT_ITEMS.md; CSVs with a source URL and confidence per row). Applied by
`tools/OpenVCO.ContentGen/Generator.ItemResearch070.cs` (last pass before WriteAll) to the 1,548 generated articles that
were placeholders (photo 190101 = cannonball, GoodsType guessed, listed in `research-070/missing_items_070.csv`).

- `item_catalog_070.csv` (one row per key): family, GoodsType / ItemType / Kind / level, base shop article and client icon
  id. Icons: 10 from `resource/ini/window/stuff.ini` [high], 63 from numbered client icon sets / Refined copies of a shop
  article [medium], the rest chosen by family, material tier and look [estimate]. Logbooks get the book icon 140803
  [estimate] and keep the client's discovery picture as `FindingPhoto` (TEXTURES/interface/finding; a client needs a fallback
  to show it). Icon ids only: no image is in the repo.
- Stats, in order: the article's own research row; else the ladder of researched siblings; else the catalogue estimate.
  Quest weapons (ZZB005, 8 lines) and outfits (ZZB001, 5 professions): vc.woniu.com 2012 tables are on a later, inflated
  scale (a Novice weapon has Attack 42, the 2007 IGG Lv1 weapons 4-8), so they are used as ratios (line, grade, level) on
  the 2007 IGG English ladders (Officer weapon line; shop clothes/hats of the same skill). Tier ladder Novice 1, Pig Iron
  11, Bronze 21 ... Crystal 91 (guns: Dark Spear 61, Death Spear 71). Jewellery: Rwan's amulet / Lens's eye / Inhumanity
  ring from 52pk/Tieba [medium] (extras such as paralysis, damage cap are not modelled); metal/gem ladders from the colony
  jewellery Lv1-12 table x grade (Old 0.85, Superior 1.2) [estimate]; jewellery is Kind 9 Ring / 10 Necklace / 11 Badge with
  a WearProp, worn in the free gear slots 4-8. Ship armour / figureheads: ship_equipment_tables.csv (stats stored, not yet
  applied by the server). Hooks: durability 300 a level and prices 50-45,000 (WikiHouse [high]); rams/hooks get the
  numbered client icons 1302xx / 1905xx [estimate]. Mines (server, `Data/SeaWeapons.cs`): damage/radius/price per level
  from WikiHouse [high], icons 190524-190573 by key order [estimate].
- Every article's Source names the rows used (file, row, URL, confidence). After the pass the generated catalogue has no
  article on photo 190101, and neither has the hand-made data or the server's mines.
- `missing_items_070_part2.csv` (written by the generator): every key still carrying an [estimate] or a missing value,
  with the values used now and how they were obtained. It is the attachment of `RESEARCH_PROMPT_ITEMS_070_PART2.md`.
- Choice rewards: 24 of the 28 choose-one reward lines in `choice_reward_quests_070_client.csv` match flagged server
  quests; 4 (The Birth of New Hero, Grant's Supplies, The Officer's Appreciation, Eos lost her voice) have no server quest.
  747 and 842 stay choose-one although the CSV calls them fixed: their text gives one weapon per class.
- Rules (equipment_rules.csv): `Combat.DamageFormula` "Classic" (default; plus `DefenceOffset`, see "Land damage calibration") or "Woniu2012"
  (0.9 A^2/(A+2D), floor `DamageFloorPercent` 30 %); weapon-vs-defence (falchion +20 %, axe -20 %, gun -70 % of the
  wielder's defence) was already `Combat.DefencePercent`; guns do not wear (`FleetRules.GunsWear` false, 0.70 is
  pre-Atlantis); charms, beliefs and figureheads never wear; gathering tools stop working at 1 DFG and stay unrepairable;
  an NPC repair takes `FleetRules.RepairMaxLossPercent` (5 % of the points mended, at least 1 [estimate]) off the copy's
  DFGMax for good (`ItemStack.MaxLoss`), stall repairs do not. The figurehead upgrade rule (destroyed on the 6th failure)
  is not applied: the server has no figurehead upgrades.
- `extra_world_facts.csv` and `extra_item_facts_from_world_agents.csv` are stored as data only (world research domain).

## Part 2 (REPORT_ITEMS_PART2.md, 2026-12-10)

Research: `data/game/research-070/items/REPORT_ITEMS_PART2.md`; tables extracted to `items_found_part2.csv` (60 rows),
`equipment_rules_part2.csv`, `ship_equipment_tables_part2.csv` (multi-level rows split per level; 万/W prices converted, the
page text kept in notes) and `jewellery_tables_part2.csv` (same columns as the part 1 files). Applied by
`tools/OpenVCO.ContentGen/Generator.ItemResearch070Part2.cs` after the part 1 pass of each article, only where it beats the
current value (a part 2 [medium]/[low] row beats our [estimate]). No row is [high]: every IGG English page refused fetching.

- Refined weapons (13 of 15 with stats): Attack, Hit, durability 1500 and price (58.5万 = 585,000 ... 120万) from the 52pk
  2007-10-28 Tortuga shop list (Chinese server) [medium; Refined Barbed Axe low: matched by tier only]. Required skill: the
  IGG English value where the two disagree, because the 0.70 client is the IGG English one - Refined Katana needs Falchion 54
  (IGG forum [low]), not the Chinese 65 (its item level stays the 65 tier, 7). Tortuga's 61-91 shop weapons are "不可维修"
  (equipment_rules_part2.csv) -> `Unrepairable` = 1 on those 13. The three 51-tier Refined weapons (Hacking falchion, Poleax,
  Smoothbore: Flame Dragon ingredients "真砍刀 (51)") are the same ladder extrapolated to 51 [estimate].
- Treasure weapons: Sword of Damocles from its own row (Sword 75, Attack 150, Hit 40, HP +50, durability 3000; the HP drain
  is not modelled). Dragon-recipe level tags (India Glass 81, Moxie 95, Halfmoon 75, Dragon God 85, Muramasa 81,
  Mutiple-tempered 99, Dragon Edge 95?, Hammer of Thunder 81) re-derive Attack/Hit/price: Refined ladder of the type at that
  level x 1.195 (Damocles / Refined Sword ladder at 75), durability 3000 [estimate]. Gigantic Sword, Axe of Minotor,
  Longinus Spear, Heaven's Halberd, Ancient / Lost Fire Gun have no level: derived values kept, Chinese names noted.
- The 14 named suits are the Sea battle line: Female Pilot 48 (Def 58, Dodge 30) and Male Guardian 58 (Def 77, Dodge 30,
  durability 2520) [medium], Female Executer 93 (Def 191, Dodge 45, durability 1890) [low: 仲裁者 mapping]; the other sex of
  the same suit copies them [low]; Challenger / Patroller / Punisher / Officer / Timur / Mulan are interpolated by item level
  on those rows [estimate].
- Refined helmets: Knight 61 / Templar 71 / Lord 81 / Ares 91, prices 415,000 / 650,000 / 900,000 / 1,350,000 (Tortuga
  61-91 sea-battle hats; inferred from the Lord Helmet's IGG 900,000 [low], Lord [medium], agrees with part 1). Defence of
  Knight / Templar / Ares stays [estimate].
- Jewellery: Thorned / Defensive need Bare-hand 95, Cursed 115 [low]. Evidence-of-Hunt costs (Thorned 700, Cursed 2000/1500,
  Favored 200/150, Starring 300/200, Far-watching 100, Exploring 50 ...) are written into the Source only: the server has no
  token exchange, silver prices stay [estimate]. Defensive conflict: 700/700/500 (current guide) vs 300/300/200 (older
  cached guide, which gives 700/700/500 to Magical Defense). Rwan's amulet / Lens's eye / Inhumanity ring agree with part 1.
- Treasure jewellery never loses durability: `NoWear` = 1 on Pure Gold Mask, Mask of Prince Lanting and Crown of Thorns;
  `ClientSession.NeverWears` honours the flag (charms, beliefs and figureheads were already exempt).
- Quest weapons: Silver Long Blade / Giant Sword / Broad Axe (Ordinary) = level 31 [low] confirms the key-offset tier; no
  stats exist in any source. Quest tokens, treasures and materials (Trade Voucher, Storm Chart, Devil's Flask, Superfine
  Mould, Horn/Fur of Palladium ...) get what they are and where they come from in their Source.
- Ship gear Lv7-10 (Tortuga 2007 [medium]): cannon prices 18,000-45,000 and stats, ram force/durability/price, grappling
  hook prices all equal the values in use (seanpcs.json cannons, Generator.ShipArms.cs rams, WikiHouse hooks); rams and hooks
  cite the row. Ship armour Lv7-10 prices equal ship_equipment_tables.csv (the page's Lv10 "120000" is a typo for
  1,200,000), but the server has no Lv7-10 ship armour articles. Medic / repair / first-aid kit prices and the Lv61 fishing net
  (70,000) are stored only: the kits and the net are not server articles (first-aid kit amounts conflict on the page).
- equipment_rules_part2.csv: applied - Tortuga shop weapons unrepairable (`Unrepairable`), treasure jewellery no wear
  (`NoWear`), NPC repair lowers max durability (already `FleetRules.RepairMaxLossPercent`). Not applied (no server
  mechanism): equip-binding of Refined gear, Black Skeleton jewellery always dropped on death / cannot be stored, one Demon
  Skull or Iron Mask at a time, figurehead upgrades and EXP, treasure digging at 20 SP, the Refined body-armour ladder (no
  keys in the catalogue), Almighty Repair Kit cost (10 Common Treasure vouchers).
- Still [estimate] after part 2 (stats basis per family, `summary.json`): named_weapon 6 (13 researched, 12 derived),
  armour_hat 6 (4 researched, 14 derived), jewellery_or_relic 30, quest_token_box_or_key 43, material_or_misc 103,
  discovery_logbook 1,084; quest weapons 27 and the 2 ZZB001841-850 outfits stay derived. `missing_items_070_part2.csv`
  lists every key with an open field (icons are still open on all 1,548).

# Land damage calibration (BBO 1.9 readings, 2026-12-11)

Hand readings in Bounty Bay Online 1.9 (the user, live, level 1 character, weapon skills presumably level 1, starter
clothes) against a **Crab** (BBO HP 40 = 2 x the 0.70 20; 2005 data: Attack 3, Defence 0, Hit 50, Dodge 0). BBO weapon AddAT
equals ours. Per hit: bare hands 1; Short Gun (AddAT 7) 4-5, some misses; Broad Axe (6) 4-5, some misses; Infantry Falchion
(5) 2-3; Cutlass (4) 2, faster. The old rule (A = BaseAttack 1 + skill 1 + AddAT, A^2 / (A + D)) gave 2 / 9 / 8 / 7 / 6.

Fit (10 % spread unless noted; "outside" = share of predicted hits outside the read range, "MAE" = mean |predicted mean -
read midpoint|):

| Model | hand | gun | axe | falchion | cutlass | outside | MAE |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Classic, BaseAttack 1, D 0 (old) | 2 | 8-10 | 7-9 | 6-8 | 5-7 | 100 % | 3.5 |
| Classic, BaseAttack 0, D 0 | 1 | 7-9 | 6-8 | 5-7 | 5 | 80 % | 2.5 |
| Woniu2012, BaseAttack 1 / 0, D 0 | 2 / 1 | 7-9 / 7-8 | 7-8 / 6-7 | 6-7 / 5-6 | 5-6 / 4-5 | 100 / 80 % | 2.9 / 2.0 |
| Classic x 50 %, BaseAttack 1, D 0 | 1 | 4-5 | 4 | 3-4 | 3 | 30 % | 0.50 |
| Classic, crab D 3.5 (BBO change), BaseAttack 0, 20 % spread | 1 | 4-7 | 4-6 | 3-5 | 2-4 | 43 % | 0.67 |
| Woniu2012, crab D 3, BaseAttack 1 | 1 | 4-5 | 4 | 3-4 | 2-3 | 24 % | 0.51 |
| **Classic, DefenceOffset 9, BaseAttack 1 (chosen)** | 1 | 4-5 | 3-4 | 3 | 2-3 | 9 % | 0.29 |

* Per-skill defence ignore cannot explain the readings: with the documented crab Defence 0 there is nothing to ignore.
  The 0.70 client's skill texts only say "Gun/Axe Skill affects the Hit Rate and Attack Power" and "Defense will decrease
  when Gun (70 %) / Axe (20 %) is equipped, increase with Falchion (20 %)", i.e. the wielder's own defence
  (`Combat.DefencePercent`, unchanged). No formula is printed in the 0.70 ini files; the research has only the 2012
  calculator (Woniu2012) and qualitative guides.
* **0.70 rule: the BBO blow is the 0.70 blow.** BBO doubled the monster HP and kept the weapons; one formula then serves both
  games and a 0.70 kill takes half as many blows as a BBO kill (Crab, Short Gun: ~4-5 vs ~9). The alternative (0.70 blows half
  of BBO's, same blows per kill) needs a second BBO change that cancels the HP change, and contradicts the research: the
  2010-2011 crab footage shows Exp+29 / Exp+39 popups = 3 / 4 damage on a 20 HP crab at skill 1-2 (RESEARCH_GAPS3 Q3,
  exact to the integer), the researched beach rate is 29-50 EXP a hit (3-5 damage) and 2-6 s a crab.
* **Offset, not a flat 50 %.** Both are one invented constant and both fit the crab. x 50 % halves every blow at every level:
  the open-world bands stay inside the research, but the level-120 party then needs 32-49 s a Hurricane / Mayan mob
  (research 12-25 s), clears Hurricane in 213 min (lifetime 180) and Maya in 161 (120), and cannot kill a Mayan executioner
  within its 90 s clock (72 s + walk). DefenceOffset 9 only matters while attack and defence are small (A 20 vs D 0: -31 %;
  A 100 vs D 100: -4 %), so the HP fits and the instance balance stay as they were. Kept as switches:
  `Combat.DefenceOffset` (0 = old rule), `Combat.DamagePercent` (100; 50 with offset 0 = the flat alternative),
  `Combat.DamageFormula`.
* The offset is in the shared formula (`CombatRules.Raw`), so it also applies to monster blows on players, PvP, pets, the
  boss simulation (`BossFightSim` now calls Raw) and the population simulation (`ActivitySimulator.Fight` now uses Raw for
  both directions instead of its own A - D/2 approximation).
* Readings that would confirm or refute it: the attack shown on the BBO character window with each weapon (expected
  BaseAttack + skill + AddAT = 9 / 8 / 7 / 6 with the gun / axe / falchion / cutlass, 2 bare-handed; a value near 4-5 would
  instead mean a different attack rule); the crab's blows on the character (attack 3 vs the clothes' defence + 9: always 1);
  blows on a monster with known nonzero defence at the same character (Red Fox / Pheasant D 2: gun 81/20 = 4, i.e. 4-5 ->
  ~4; a flat 50 % would give 81/11/2 = 3.7, so the two models only separate with more attack: a later reading with A ~ 30
  on a crab should be ~23 with the offset, 15 with x 50 %); the Wild Wolf / Jackal at the same weapon and skill.

## The formula players have, and where each part comes from (2026-12-24)

What the server uses for every land blow (`CombatRules.Raw`, `rules.json` Combat; monsters on players, PvP, pets and the
simulations as well):

  damage = A^2 / (A + D + 9) x 100 %, then a 10 % spread, at least 1

- **The form A^2 / (A + D)** ("Classic"): [estimate]. It is an older server rule. No 0.70 ini file prints a formula, and no
  2005-2009 source gives one.
- **D + 9** (`DefenceOffset` 9): a fit to the BBO 1.9 hand readings on a Crab above [fit, low].
- **A = 2 + the weapon's AddAT up to weapon skill 11, then + 1.1 a skill level** (`BaseAttack` 2,
  `WeaponSkillAttackFromLevel` 11, `WeaponSkillAttackPercent` 110). In BBO, weapon skill adds no attack at levels 1-11
  [bbo]. The term above 11 is ours and keeps level 120 where the old rule had it (owner decision 2026-12-21,
  docs/research/bbo-deep/land.md).
- **100 %** (`DamagePercent`) and the 10 % spread (`DamageSpreadPercent`): [estimate].
- The wielder's defence while holding a gun -70 %, an axe -20 % or a falchion +20 % (`DefencePercent`): from the 0.70 skill
  texts [client].

**The "Woniu2012" option**, 0.9 A^2 / (A + 2D) with a floor of 30 % of 0.9 A, is the vc.woniu.com 2012 damage calculator
(equipment_rules.csv `combat_damage_formula` [medium]). That is a later rebalance. It is in the code
(`Combat.DamageFormula`), but no data file switches it on.

**BBO as measured** (research checkpoint 20261221T1420Z, docs/research/bbo-deep/land.md "Early damage check";
`docs/research/bbo-measured/combat_land_weapons.csv`, `combat_land_hits.csv`):
- A free fit over 1,305 blows of 26 weapon and monster pairs prefers A = 3 + AddAT with D + 19 (mean error 18 %), against
  19 % for A = 2 + AddAT with D + 15. With D + 9 our A = 2 + AddAT still meets every early target, so the offset stays.
- BBO's monsters have their own, higher defence (6 at level 1, 10 at 10-15, 20-24 at 20-25) and twice the 0.70 attack and HP.
  We keep the 0.70 monsters, so we keep our constants: they meet every early BBO blow within the spread (Short Gun on a Crab:
  ours 4.50, BBO 4.48 over 56 blows; on a Red Fox: 4.05 against 4.47 over 247).

# BBO 1.9 client facts (2026-12-10)

`data/game/research-070/bbo/` holds facts taken from the **Bounty Bay Online 1.9 English client** (Snail Games USA), the
game's later continuation: quest reward texts, discovery coordinates, 25 icon ids, 34 item texts and the instance drop
lists. See the README there for what each CSV holds. No BBO file is in the repository. **BBO values were rebalanced against
0.70.** In the shared quests, profession EXP is often about 6x higher in BBO, and some items and tooltip numbers changed. So
`tools/OpenVCO.ContentGen/Generator.Bbo070.cs` runs last, after every research pass and the item research, and replaces
only our own guesses:

- It never replaces a value from the 0.70 client, from [high]/[medium] research, or from [low] research that cites a period
  source.
- Counts are in `summary.json` notes ("BBO 1.9 ..."). Everything else is in `research070.json` `Bbo`: the calibration
  table, the per-category reward check, the discovery frame check, Applied/Skipped/Rejected and every note.

| Domain | Applied | Skipped | Rejected | Rule |
|---|---|---|---|---|
| Quest rewards | 19 quests | 252 | 0 | See below. 17 Adventurer quests (silver, Navigation EXP, reputation, amity), and Instance Daily 624/625, whose profession EXP was a server guess (45,000,000 -> 6,000,000 / 10,000,000) and which also get Rare Gold x5 / x7. Tag `[bbo-1.9 client, low]`. |
| Discoveries | 55 | 984 | 0 | BBO EBookInfo.ini coordinates replace a spot that is still "near port by grade band [low]". Tag `[bbo-1.9 client, medium]`. Frame check first: 950 of the 984 [medium]+ spots are in the same world scene, with a median distance of 0.98 (841 within 5). 52 sourced spots that differ by more than 30 (mostly a lost minus sign in the 17173 rows) are notes and keep ours. |
| Icons | 25 | 0 | 0 | ArmPurifyGoodsTips/CharmUpdate photo ids. They are the same icon set as 0.70. 15 correct our estimate (e.g. Pure Steel 192306 -> 191417, Medal of Lion Heart 140818 -> 190921) and 10 confirm it. `item_catalog_070.csv` photo_confidence is `bbo` -> "(BBO 1.9 client, icon ids identical to 0.70) [bbo-1.9 client, medium]". |
| Item texts | 34 | 0 | 0 | BBO Suspend_Goods/ArmPurifyGoodsTips/CharmUpdate sentences for keys with no 0.70 text, added as "what it is" to the goods Source. Tag [bbo-1.9 client, medium]. Sentences with numbers were dropped. Nature Stone had only numeric sentences, so it was not taken. |
| Instance drops | 2 instances | 6 | 0 | CopyInfos.ini lists, filtered to 0.70 items, for the monsters whose table is still guessed (model keyword or level tier). Each monster gets its own table `bbo:<instance>:<table>`: the guessed table plus the candidates at `min(5, 20 / n)` % each [estimate]. Tag [bbo-1.9 client, low]. Hurricane Island (157 monsters: Blood Stone, Amethyst Stone, Holy Spirit Stone, Flawless diamond at 5 %) and Rain Forest Relic (96 monsters: Holy Spirit Stone 5 %). Items that a sourced table of the instance already drops (Rare Gold, the boss jewels) are left out. Mallorca, Crete, Madagascar, Taj Mahal and the Mausoleum have only sourced tables, so they are unchanged. |

**Quest calibration.** For every quest whose rewards are sourced (0.70 client NewTask or research) and that has a BBO "-B"
text, the BBO/ours ratio is taken per category and reward type.

| Decision | Rule | What happens |
|---|---|---|
| match | at least 8 pairs, and 80 % of them within 5 % of 1 | The BBO value is applied as is. |
| scaled | 80 % within 10 % of one median factor other than 1 | The BBO value is divided by that factor and tagged [bbo-1.9 scaled, low]. No category qualified. |
| noisy / insufficient | anything else | The value is skipped and a note is written. |

The guessed experience is replaced only by a calibrated value. Raw BBO EXP is never applied. A calibrated value is rejected
if it is more than 3x both our guess and the category median, and also above the category's largest sourced value. No value
hit that guard. The Adventurer silver values are 6,000-300,000 against our 320-1,440 guesses, but they are inside the
sourced range of 6,000-2,160,000.

Items are applied only in a calibrated category, only for 0.70 items, and only up to the largest amount any sourced quest
pays.

Quests whose BBO title shares no word stem with ours are skipped. That is 34 quests, most of them the "Costume Day" steps
that BBO turned into "Fashion show task" variants. The quests skipped by hand are 213 Plant the Rosemary (BBO: Plant
Linen), 214 and 127. Eight rewordings with no shared stem were reviewed and kept, for example 92403 Seduction of Fragrance
-> Bouquet Attraction.

| Category | Type | Pairs | Median | q1-q3 | Within 5 % of 1 | Decision |
|---|---|---|---|---|---|---|
| Adventurer | silver | 168 | 1 | 1-1 | 98 % | match |
| Adventurer | Navigation EXP | 168 | 1 | 1-1 | 100 % | match |
| Adventurer | reputation | 166 | 1 | 1-1 | 97 % | match |
| Adventurer | amity | 99 | 1 | 1-1 | 97 % | match |
| Merchant | silver / Eloquence EXP / reputation / amity | 132 / 135 / 102 / 71 | 1 | 1-1 | 91-95 % | match |
| Ares | silver / Sea Battle EXP / Bare-hand EXP / reputation / amity | 73 / 52 / 14 / 73 / 22 | 1 | 1-1 | 91-100 % | match |
| Instance Daily Quest | profession EXP | 88 | 1 | 1-1 | 97 % | match |
| Instance Daily Quest | silver | 48 | 1 | 0.4-1 | 69 % | noisy |
| Main Quests | profession EXP | 49 | 5.75 | 5.33-6.29 | 0 % | noisy (BBO about 6x, not one factor) |
| Story | silver / Eloquence EXP / reputation | 9 / 8 / 8 | 1 | 0.33-1 / 1-1 / 1-1 | 44-75 % | noisy |
| 1.15, Fleet, Guild, Tortue, new, other Story types | various | 1-6 | | | | insufficient |

Every Merchant and Ares quest with a BBO text was already sourced by v3/v4, so nothing there was guessed. No quest in the
categories that are left (Story 39, 1.15 Quests 73, Task 1.13 25, Tortue 18, Round-the-island 18, 1.14 16, 1.10 14, Fishing
Day 8, ...) has a calibration, so all of them keep our guess.

**Reward check** (`Bbo.RewardCheck`, touched categories only):
- Adventurer silver median of the 17 quests: 600 -> 50,000. The sourced median is 24,000 and the sourced maximum 2,160,000.
- Adventurer Navigation EXP median: 2,700 -> 3,740. The sourced median is 7,480.
- Adventurer reputation median: 45 -> 70.
- Instance Daily: EXP went down.
- Every other category is unchanged, so there is no inflation.

## Treasure guide 2008-02-17 (`Generator.TreasureGuide2008`, 2026-12-11)

Source: "TREASURES GUIDE", IGG English forum, EmptySun, 2008-02-17; the data is credited to "thalia". The copy is
`data/game/research-070/treasure-guide-2008/treasures_guide_2008-02-17_art.csv` (the guide's art tables as facts, with the guide's line numbers) and `treasures_guide_2008-02-17_costs.csv` (assembly costs); the guide text itself is not in the repository. Every value cites
"treasure guide 2008-02-17 [medium] line N". Rules and flow: docs/systems-070.md "Treasure hunting".

**Meaning of Rep and Money.** The tables sit under "Art Type Treasures (Need authentication)". They are read as the
reputation and silver an identifier pays for the dug-up treasure. The old rule paid 5·g² reputation and 50·g² silver, and
it still covers the other finding catalogues. Most rows follow Money = 20 x Rep; level 4 is a flat 10,240 / 5,000,000,
except The Voyage Century at 20,480 / 7,123,456.

**Corrections and conflicts** (kept in `treasures.json` Notes/Conflicts):

- Pocket Watch "4,900" is read as 34,900 (20 x Rep) [estimate].
- Leonardo's Anatomical Studies Rep "14,200" is read as 14,120 (Money / 20) [estimate].
- "Iron Maiden" 1,040 and "Iron Virgin" 31,040 are one 0.70 article; 31,040 / 620,800 is kept.
- The "Unknown" table:
  - Jiaoweiqin (1,101,400), Ouxue Pu and Xuanyi tie are the pinyin names of the Chared End Chinese Zither, Classical Scenario of Weiqi and Writing Model by ZhangXu; those rows are kept [low].
  - Sphinx, Silk Shawl and Silver Brooch are set to level 3 [estimate].
  - "Da Vinci notebook" has no 0.70 article.

**Name matches** to the 0.70 client: Hello Kitty = Lucky Cat, Bigfoot = Huge Footprint, Silver Shield = Mithril shield,
Sun Rock = SunStone, Armor of Mulan = Mulan Chain Robe [low: identity]. The conch treasures that the guide leaves out
(Characters on the Teapot, and 16 grade-10 entries) get the level 2 median, or the uniform level 4 value [estimate].

**Equipment.** Guide stats replaced our estimates:

| Item | Change |
|---|---|
| Halfmoon Scimitar | Attack 171 -> 175, HP +50 |
| Challenger suits | 58/77/30 -> 53, def 66, dodge 25 |
| Patroller suits | 67/106/34 -> 63, def 89, dodge 30 |
| Mulan Chain Robe | 93/191/45 -> 98, def 210, dodge 60, HP 500 |
| Gigantic Sword | skill 95 -> 91 |

- Sword of Damocles, the Pilot and Guardian suits, Indian Glass Sword, Murasama and the Spear of Longinus are confirmed.
- Pharaoh's Mace (IDName00000467: Axe 75, Attack 192, Hit 40, HP 50) is registered; its model and durability come from a level-75 axe [estimate].
- Golden Compasses, Astrology Crystal Ball, Lamp of Aladdin, Crystal Shoe, Magical Flute and Pure Gold Mask are treasures, but their effects are not modelled.
- Female Chain Helmet, Original Type of Musket, Raiden, King's mask, Potion of devils, Excalibur (0.70 has only the Excalibur Falchion) and Axe of Minotaur have no 0.70 article and are left out.

**Places.** The guide's places become dig spots: 139 for 110 treasures. A suburb, port or city is resolved by the words
of the place. Caves, dungeons, the pyramid and the church map to their instance or interior scenes. A treasure without a
place gets one suburb or island chosen by its name [estimate]. The dig point is a monster spawn of the scene [estimate].

**Data generation.** The generated set was not regenerated wholesale, because other rounds have uncommitted generator
work. Only this step's entries were merged into the committed items, npcs, monsters and discoveries files. Rerunning
the generator reproduces them.

## English forums 2007-2009 (`Generator.ResearchForumsEn070`, 2026-12-11)

`data/game/research-070/forums-en/*.csv`: the Zephyrus guild forum (zephyrus.forumotion.com, guide posts Feb-Jul 2008 by
mark03 / vizoere, several copied from the removed IGG forum) and the mmorpg.com Voyage Century category (pages 1-10, 54 of 200
threads opened). Every row keeps post date and author (`pages_read.csv` lists every page). Rows of posts dated 2010+ never
change data. The step runs after the v5 and Russian-forum passes and before the refit. It replaces only guessed values and
compares the rest: hand-made data (ships.json, itemprops.json, items.json) and sourced values are kept, and a difference is
listed as a conflict in research070.json `ForumsEn`.

- Applied:
  - Emerald level 12 -> 8 and weight 150 -> 100 (the 2008 list over the later wiki). Its price was estimated from the level,
    so it is re-estimated by the same formula: 570 -> 390 [low].
  - Lisbon skill tutor stunt cap 10 (a default) -> 3.
  - The Athens market positions are estimates from the two counters and awning posts in the 0.70 city scene
    (1024001). The Blacksmith and Alchemist share one counter, the Tailor and server-added Apothecary the other.
    All four face the street and can be approached within talking distance from the customer side.
  - Aiolia, King of Athens, stands at (66.4, -60.1) on the steps facing the square. The coordinates come from the
    [Zephyrus city leaders guide](https://zephyrus.forumotion.com/t31-e-m-p-i-r-e-s-c-i-t-i-e-s-l-e-a-d-e-r-s-g-u-i-d-e)
    (2008-02-17, archived in `forums-en/npcs_found.csv`). The 0.70 walk surface supplies the height. Facing and model are estimates.
    The [Athens NPC guide](https://www.online-station.net/pc-console-game/90700/) lists the ruler and Official separately.
    The 2009 VCWiki Athens roster (NPC 4) ties Aiolia to Valuable Artwork, matching `IDName00005391` and the king in
    `task.ini` step 5180250. The Official retains noble titles. No extra governor or quest actor is needed.
  - Token guessed rewards of Venice's spices 2/4 and 3/4 and Genghis Khan 1/4 -> 0. The 2008 walkthrough pays each stage at
    its last talk.
- Confirmed:
  - 113 trade-good weights and levels, 235 good@city trader pairs and 12 tutor caps.
  - Battleship rebuild levels 1-6 and the level-10 hull stats of all three kinds.
  - The skill curve 50*L^3, stunt points 1 + L/4, stunt levels 6n-5 and the 60 s game hour.
  - Three story rewards.
  - The treasure-guide-2008 facts come from the Zephyrus post t32 (mark03, 2008-02-17).
- Conflicts (kept):
  - Tutor caps of 7 ports (2008 vs Feb 2007) and 10 city trader lists.
  - Crete 3/3, Genghis Khan 4/4 and Carnival 543, where the v5 pass merged stage rewards.
  - Venice's spices pays its whole reward on both 1/4 and 4/4.

## Fan web sites 2006-2009 (`Generator.ResearchWeb070`, 2026-12-11)

`data/game/research-070/web/*.csv` (`pages_read.csv` lists every page with its date and era). Sources:

- fr.wikibooks "Voyage Century Online" (DJ K-Jtan, Jul 2008 - Mar 2009; the 2009 revisions are used, later edits are not):
  Ares and merchant quest tables, wild plants, timber/mining bands, fishing table, authenticators, noble table, treasures.
- The Commons PDF "Où trouver des plantes" (2008-12-19): the same plant table plus Crinum Lily level 8.
- swichblade.timewarp.free.fr/voyagecentury (Games@déclic, 2006-07): 117 creatures (0-10 band, area), 39 city sheets
  (trader goods, rebuild levels, resources, plants), 68 story quests, skills and pets. Its MySQL pages are broken.
- rpgloft (2007 overview: weapon defence modifiers) and Wikipedia (open beta Dec 2006, release 2007-04-08).
- Later era, listed only: the DonanimHaber post (2014-07-02) and the IGG "2014 Start and Quest Line Guide" (2013-2014) it links.
- cheatbook.de is VKen85's FAQ v0.20 (2007-02-08), identical to `data/game/fan/gamefaqs-vken85.json`: nothing new.

The step runs after the forums-en pass and before the refit. It replaces only guessed values; sourced values are kept and
differences are listed in research070.json `Web`. Hand-made data (rules.json, Crops070) is only compared.

- Applied:
  - The wild plants of the five planting districts the 2008 wiki documents (Athens, Alexander, Istanbul, Reykjavik,
    Semarang) replace their "yields by level [low]" list. The other five districts keep theirs. Downstream, the quest board
    audit now offers a few 1.15 tasks whose plants have a source (Catnip, Rosemary).
  - Zhigu fishing catches (Ratfish 6, Sea horse 8, White fin dolphin 9).
  - No quest reward: every matched quest already had a 17173 / StrategyWiki / IGG source.
- Confirmed: 145 quest rewards, 14 timber/mining bands, 36 fishing grounds, 27 trader lists, 109 creature names, 8 rebuild
  ports, the noble table (50 L^4 / 200 L^4 / 4 + 8 L) and the treasure costs (1,500 x pieces^2, 200,000 look, 20 SP dig).
- Conflicts (kept):
  - 38 quest rewards. Two look like errors on our side: 74102 'Plantation Expansion' pays 80,000,000 silver (17173 text) vs
    8,000,000 on the wiki, and 63003 'Attack Smuggling Ships' pays 420 silver (the 17173 "机动经验420" EXP figure) vs 15,000.
  - 10 trader lists of 2006-07.
  - 3 fishing grounds (Nagasaki sea horse, Quanzhou/Seoul white fin dolphin).
  - Crop growing time: 15 minutes on the 2006-07 site vs Crops070's 20 minutes.
  - Crops070 estimates Crinum Lily at level 7; the PDF gives 8.

## Brazilian forum sfvc 2008-2010 (`Generator.ResearchSfvc070`, 2026-12-11)

Source: the archived Portuguese community forum sfvc.forumbrasil.net (web.archive.org captures 2010-05/07). The CDX API
listed 207 URLs (178 HTML). 114 pages were fetched (index, boards, guide/news/discussion threads); profile, login and
reply-form pages were skipped. Posts date from April 2008 to June 2010. Most guides are Portuguese posts of the English IGG
lists (Gezor, Robert_Padron, 2008-04), so they are trusted at medium. Posts from 2010 on are labelled "later (2010+)" and
only noted. Text tables (no HTML, no images) are in data/game/research-070/sfvc/: quests 446, discoveries 1,027,
treasures 75, trade goods 114, gathering 33, npcs/shops 502, items 21, recipes 4, ships 14, rules 39, drops 10,
monsters 79, plus pages_read.csv.

The step runs after the v6 pass and before the BBO step and the refit. It replaces only guessed values. Sourced values are
kept and differences are listed in research070.json `Sfvc`.

- Applied: the skill gate of the Epochal Renovation quests 74-78 (the 1.10 level-11 ship task, post 2009-04-04): Voyage,
  Sea battle and Eloquence 105, where the board audit had "level gate none". The forum's rewards for these steps
  (Argentwood Helm, Alloy Armor, Sailcloth, Cold Iron Mast, Light stone: propDJ3111-3115; quest 73 the Minglun Double Mast
  Gunboat) are not in the 0.70 item catalogue, so the placeholder pay stays and a note is written.
- Confirmed: 208 alliance/story quest rewards, 659 discovery spots (same coordinates within 25 units), 114 trade-good
  weights and levels, 17 tutor caps, 266 article/port pairs of the 2008 city shop lists, 9 seed levels, 177 creature
  names, 12 rebuild steps of the 2008 battleship guide (IGG tid=6142).
- Conflicts (kept):
  - 30 quest rewards. Two agree with the fan web sites' finding: 74102 'Plantation Expansion' 8,000,000 silver (ours
    80,000,000) and 63003 'Attack Smuggling Ships' 15,000 silver (ours 420).
  - 51 discovery spots, mostly forum typos (a dropped minus sign: Olympia, Dolphin, Giant rosebush) or another spot of
    the same name.
  - Tutor caps of Alexandria, Beirut and Istanbul: 4 on the forum vs the curated 3 (VKen85 Feb 2007 + Tristan).
  - 4 seed levels (Holy Fruit 3, Recovery Leaf 4, Bewitching Weed 4, Coffee 5 on the forum vs our planting tiers).
  - 352 shop-list article/port pairs that the 0.70 shops do not stock (the 0.70 NPC lists are kept).
- Notes only: the treasure list (a copy of the treasure guide 2008-02-17, with the same Pocket Watch / Leonardo typos;
  5 treasures we lack: Iron Maiden, Da Vinci notebook, Jiaoweiqin, Ouxue Pu, Xuanyi tie), the starting jewel sets and
  their droppers (Mutant Frog, Anubis, Minotaur, King Sea Serpent, Caveman Chieftain: not creatures of the 0.70 client),
  the Phoenix weapon recipes, the 2009 advanced quests 877-880, the Costume Festival and Phexin tasks, the 2009
  anniversary events, and the 2010 Dante door and fishing posts (later era).

## Official IGG site game guide 2008-2009 (`Generator.ResearchIggSite070`, 2026-12-11)

Source: the official English site's "Getting started / game guide" (vc.igg.com/getting/*, plus the linked cannontypes.php,
skill.php, content.php?news_id=317 and the Fame Hall news pages), read through web.archive.org. The CDX API listed 189
getting/* URL keys; for each the snapshot nearest 2009-01-05 was used, 2008-2009 preferred (26 from 2008, 115 from 2009,
4 from 2010, 5 from 2011, 39 from 2012, where no earlier copy exists). 200 pages were read (one 404). Pages v4 had already
used (ac=8 monsters, ac=10 aids 93/108/111/112/2012, ac=12 aid 317, ac=142 aid 115, ac=157 aid 91) are flagged in
pages_read.csv and were not re-extracted. Official publisher text is the top web tier: it replaces guessed and fan-sourced
values and loses only to the 0.70 client's own data. Rows from 2010+ snapshots are labelled "later (2010+)" and never
applied. Text tables in data/game/research-070/igg-site/: quests 686 (Ares/Merchant/Labourer/Adventurer/story task
tables, Feb 2009), recipes 717 (412 of 2009), ship equipment 231 and 2008 cannon types 72, ships 33 and rebuild steps 20
(Apr 2009), items 288 (17 of 2009), city goods/plants/resources 54 (2009) and the 2007-03-29 city NPC sheet 36, route
skills 108 (the 2009 expansion page), colony levels 10, indices 44 and port offers 124 (Jun 2009), material recipes 30,
sea bosses 9 (Feb 2009), siege prizes 697 (54 of 2009, Cape Town) and domains 59 (2012), rules 128, plus pages_read.csv.

The step runs after the sfvc pass and before the BBO step and the refit; details in research070.json `IggSite`.

- Applied: 12 alliance/story quest rewards, matched by English name + giver city + alliance, whose values were guessed or
  fan-sourced ([medium] 17173 order matches). Among them the Beirut Ares pair the 17173 order match had swapped:
  63002 'Escort Present' now pays 23,000 silver + 42,000 Voyage EXP (was 15,000 + 42,000 sea battle) and 63003 'Attack
  Smuggling Ships' 15,000 silver + 40,000 sea battle EXP (was 420 silver, the maneuver EXP misread, + 42,000 Voyage).
  The refit then re-fits some guessed reputations (62 -> 50 on two quests). Ship EXP (maneuver, armour), item rewards,
  choice rewards, formula rewards ("eloquence = amount x 80") and paid quests are notes.
- Confirmed: 184 quest rewards, 103 recipes, 13 equipment prices, 31 ship classes (ships.json), 10 colony levels
  (colonies.json: funds, cooling, indices), 71 route skills (client tooltips), 54 trader lists. The IGG table also
  confirms 74102 'Plantation Expansion' at 80,000,000 silver (the fan web sites and sfvc read 8,000,000).
- Conflicts (kept): 4 quest rewards whose values come from the client ([high]: 509, 72408/72409 amity 6 vs 1; 61002 was wrongly in this list, see docs/research/bbo-deep/quests.md, "Repairs"),
  33 recipes (Ensign weapons 1 pig iron vs the client's 2, warrior hats level 51 vs 11, ...), 12 route skills (cooldowns,
  e.g. Tornado Slash 30 s vs the tooltip's 3 s), 20 trader lists, 6 later-era (2012) tool prices.
- Notes only: the rules (load above 70% slows the ship, recruit half the max sailors, 1700 total skill levels, 7
  promotion skills, team exp share 10%, grapple retry 20 s, guild/siege/colony rules, open-sea treasure map prices),
  the 2009 sea bosses, siege prizes and colony offers.

## Snail's Chinese site vc.woniu.com 2007-2009 (`Generator.ResearchWoniu070`, 2026-12-11)

Source: Snail's official 航海世纪 site vc.woniu.com, read through web.archive.org. The CDX API (2005-2010, status 200)
listed 1,403 captures: 1,077 HTML pages, of which 1,005 were not already used by v3-v6. hhsj.woniu.com has no captures.
260 pages were fetched one at a time (2007: 58, 2008: 139, 2009: 61, 2010: 2). Most are the /2j/ guide: equipment, crafting,
ship parts, NPC captains, alliance quests, discoveries, skills and rules. The rest are 2008-09 feature pages (Americas,
instances, professions, Malta, fleets, sockets, pets). 2007-08 pages are GBK and 2009 pages are UTF-8. Chinese names are
resolved through the client's mapped.ini and task.ini. Trust is medium: this is the Chinese server, but its numbers often
match the 0.70 English client. The 2026 live site was read only for its version drop-down, labelled later era. Text tables
are in data/game/research-070/woniu/: items 697, ship gear 139, recipes 387, discoveries 191, ships 35, sea captains 58,
quests 315, npcs 5, rules 26, versions 29, plus pages_read.csv (261 rows).

The step runs after the v6, sfvc and IGG-site passes and before the BBO step and the refit. It replaces only guessed values. Sourced
values and the hand-made 0.70 client values (itemprops.json, makingitem.ini, ships.json) are only compared. Differences are
listed in research070.json `Woniu`.

- Applied:
  - Stats of 31 equipment articles whose stats were ladder estimates. Examples: Timur/Mulan Chain Mail defence 210, dodge
    60, HP 500; Refined Poleax attack 95; Refined Smoothbore attack 105; the Challenger..Officer suits; the refined knight
    helmets.
  - Hook range 10 for the 10 grappling hooks. Ours was the guess "20+2L"; the server still uses at least Pvp.GrappleReach.
  - The early-weapon rule (attack 25 or more at level 20 or less) rejects nothing here.
- Confirmed: 179 item stat lines, 20 ship-gear lines (the cannons match the hand-made Cannon AT 10 / Flight 150 /
  FireAngle 90 / ShotTime 5000; rams 20..40), 56 recipes, 134 discovery spots (Snail x, y = our world X, Z within 20),
  and 253 alliance quest rewards (matched to task.ini ids by Chinese title and city).
- Conflicts (kept):
  - 48 item lines (mostly skill-level requirements, compared only).
  - 30 ship classes. The 2008 Chinese ships carry +5 load, +50 hull and +30 sail over ships.json at every tier.
  - 40 discoveries: grade or position. Several have x mirrored, e.g. (-168.7, -308.9) vs ours (168.7, -308.9).
  - 16 recipes (the Chinese ingredient names map to other keys).
  - 30 quest rewards, compared only. Several of ours pay more than Snail's 2007 table: 73903 10,000,000 vs 2,000,000;
    74303 18,000,000 vs 3,000,000. 74102 keeps 80,000,000 silver, which the official IGG 2009 task table confirms;
    Snail's 8,000,000 is listed as a conflict.
- Notes only:
  - The 58 boarding-fight captain lines (smuggler, armed-ship, trader, navy, pirate boss). Their HP over the 2007 captain
    fit has a median of 0.98. They are candidate points for tools/analysis; the fit is not changed.
  - 3 identifiers missing on our side: Axiom (Istanbul tavern), Bostany (Beirut tavern), Artes (Alexandria).
  - The rules: 3 ores -> 1 metal for 5 SP; sail below 66% slows the ship; hull damage costs up to 30% of turning; load
    above 70% slows the ship; storms take about 2 minutes to escape; grapple retry 20 s; mines go off on a 20 s timer;
    guild founding needs skill 11 + 100k + 4 supporters, cap 20; prison; siege bids of 10k-2e9 by level-5 guilds; the
    noble table; planting takes 20 real minutes.
  - The 2008-03 rank weapons (新兵配剑 attack 25 at skill 1). This is later Chinese content and is not applied.
  - The dated versions: guild cities 2007-12, rank gear 2008-03, Americas and instances 2008-05, five professions
    2008-06, Malta and merchant leagues 2008-09, sockets 2009-01, pets 2009-02, fleets and War of Kings 2009-03, plus the
    2026 drop-down (2008-08 .. 2012).

## Japanese fan wiki voyagecenturywiki.com 2008-09 (`Generator.ResearchVcWiki070`, 2026-12-11)

Source: the archived Japanese community wiki voyagecenturywiki.com (PukiWiki 1.4.7; web.archive.org captures 2008-10 to
2010-01, listed with the CDX API for the bare host and www.). Page "Last-modified" dates run 2008-10 .. 2009-09, i.e. the
Snail Japanese service from its October 2008 closed beta: a trusted 2008-09 era. It is not the older form of
voyagecentury.fandom.com (no shared page or text), so no fandom value is replaced by it. 148 captures fetched (147 pages
read, 1 not archived); raw HTML stayed in the session scratchpad, only fact tables are in data/game/research-070/vcwiki/:
pages_read 148, quests_found 553 (62 instructor rows mapped by hand to our ids 201-258/401-428, 491 alliance rows of
the four alliance pages), items_found 106 (88 weapons, 9 gathering tools, 6 rams, 24 grappling hooks and throwers),
discoveries_found 403 (land/sea, level, proof, appraisal silver/reputation, sea coordinates) (a raw copy of
the remaining wiki tables, tables_raw, was dropped for publication: it was only counted, never applied).

The step runs after the other research passes and before the refit. Applied (estimates only):
- 41 instructor quests whose reward was the board-audit guess or the 2011 IGG guide [low] take the wiki's silver and
  skill EXP (e.g. 403-406 Madeira bats 4,000,000 weapon EXP, 417-420 5,000,000; trade 208/209/229/247/248/402/416;
  fishing 212 (150,000: a 2009 comment and the Labour page, the Skill/Fishing table says 500,000), 232, 251, 410, 424;
  lumbering, mining, planting, foundry, sewing, shipbuilding, alchemy rows). Item-only rewards (seeds, pets, boxes,
  drawings), the doubtful "reputation 7,000" combat rows 226/227/245 and the sea-battle rows are listed.
- 25 crafted weapon quality variants (Broad/Light/High-Level) that were copies of the base weapon take the wiki's
  attack, skill level and hit; durability is listed on the same scale as our DFG (Sword 750, Falchion 1260; used by `Generator.GearBboWiki070`).
- 6 gathering tools' [low] price 400 -> 17,000 (skill 31) / 70,000 (skill 61); inferior tools hand-made 80 vs wiki 600 kept.
Confirmed: the grappling-hook range 10 (L1-8, already set by the woniu step), 253 alliance quests (city, silver and EXP equal; a [low] reward is tagged as confirmed), 8 combat
instructor quests, 54 weapons, 14 rams/hooks. Conflicts kept: High-Level Knight Cutlass attack 10 vs 11, Lieutenant
Command Falchion 40 vs 45, quest 254. Never applied: the 35-attack starter gun 新兵の銃 and the dragon battle falchions
(later-era gear). Details: research070.json VcWiki; counts: summary.json "0.70 research vcwiki ...".

## BBO live shop observations (`Generator.BboLive070`, 2026-12-13)

`data/game/research-070/bbo-live/shops_observed.csv` holds what the user saw at NPC shops on the live Bounty Bay Online
English server (city, npc role, tab, `;`-separated names). BBO is a later version, so a list is applied only to the NPC it
was seen at, never copied to other cities. The pass runs last (after `BuildDrawings`): all rows of one city + role become
that NPC's whole shop (Equipment 15, Material 23, Item 17; unlisted tabs empty). Names go through the 0.70 namelist
(case-insensitive; BBO "Axe" = the timber-felling axe tiers); "Ore N tiers" = Pig Iron, Pure Iron, Bronze, Brass, Copper,
Green Silver, Pure Silver (, Purple Gold, Black Gold), "Wood (timber) N tiers" = Level 1..N Timber, "Moulds Lv a-b" =
Level a..b Mould, "Telescopes all tiers" = IDName00004798-4806. Only server articles (a goods record) are sold; 0.70 names
without one and BBO-only names are listed in the NPC's `ShopSources.Stock` ("BBO live 2026-12-13 (user observation) ...
[bbo-live, medium] (was: ...)") and in `research070.json` `BboLive` (per shop: tabs, not sold, added, removed).

Applied so far: Beirut Blacksmith (17 equipment, 24 materials: 7 metals, 7 timbers at the BBO live price (see "Gatherables at the merchants" below) and 10 moulds; 4 drawings) and Beirut Alchemist (adds the High-level
Vessel). Not sold: Sax Drawing (no Sax in 0.70), Crystal Vessel, Melting
Activator, Timber Agglutinant (0.70 names, no server article), Small/Medium/Big Medicine Kit (BBO names; 0.70 has
Low-level/Secondary/High-level Medic Kit, not server articles), No-weight Potion (0.70 item-mall pack DJ007129).

A shop shelf with more than 18 articles is sent with a larger view (`ClientSession.OpenShop`); the client's grid pages it.

Item stats from the BBO tooltip: Inferior Pickaxe Attack 1, Durability 250, Weight 5, Unit price 600, the same as the 2009
Japanese wiki row (`vcwiki/items_found.csv` #90, until now a kept conflict). The hand-made `items.json` / `itemprops.json`
entry (was price 80, durability 200, weight 1, no attack) now carries those values [bbo-live + vcwiki, medium]. The wiki
gives the same numbers for the Inferior Timber-felling Axe and Inferior Hoe; they stay at 80 / 200 / 1 until a tooltip is
seen.

## Gatherables at the merchants (`Generator.BotEconomy070`, OpenVCO design revised 2026-12-17, not 0.70)

From 2026-12-13 to 2026-12-17 this pass stripped every gatherable from every NPC shop. Now (user decision) it no longer
removes anything: the merchants that sold gatherables (0.70 / period lists, the BBO observations: every smith's Pig Iron ..
Pure Silver and Level 1-7 Timber) sell them, at the BBO live NPC price written to the article's `ShopPrice` in
generated items.json (hand-made Pig Iron and Level 1 Timber: data/game/items.json). The base `Price` stays the 0.70 value
(buy-back and market reference). Each NPC that sells gatherables gets `ShopSources.Gatherables`; `summary.json`
"gatherables:" lists every priced article and its source. Bot pricing: docs/market-prices.md section 8.

## BBO-Wiki live world survey (`Generator.BboSurvey070`, `Generator.ServicePins070`, 2026-12-17)

`tools/analysis/bbo_wiki_survey.py` condenses the read-only BBO-Wiki notebook's world survey (BBO English live server,
2026-12-15..17) into `research-070/bbo-live/` shop_survey.csv, market_survey.csv, rebuild_survey.csv and
figurehead_survey.csv. `Generator.BboSurvey070` (after `Generator.BboLive070`) adds to each surveyed NPC shop the 0.70
server articles the survey shows there and that NPC lacks, and never removes anything; source `ShopSources.BboSurvey`,
details (added, not seen, not taken) in research070.json `BboSurvey`. The hand-made Athens Blacksmith, Alchemist and
Tailor (data/game/npcs.json) got the same additions by hand. The nine telescopes were left out at first (they had no item
records then); since the owner's decision of 2026-12-25 every Blacksmith and Weapon Store where BBO shows them sells all
nine at the BBO prices: the 33 of the survey, Beirut (the user's observation), London and Dakar (the server's price lists
in docs/research/bbo-measured). BBO's smiths in the New World sell none, and a shop that only copies the Athens stock
(Reykjavik, the colonies) does not get them. The same day the Athens Tailor got the Sewing Kit (17,000 silver). Not the
Sailor Uniform, Vendor Dress and Sail-controler Dress Drawings (no item record) nor the Battle and Warrior Uniform
Drawings: they teach nothing, because everybody with the Sewing level can make those clothes without a drawing
(`RecipeBook.PlaceDrawings`); making them work would take that right away.
The Battle and Warrior Uniform, Peddler Dress and Battle, Sailor, Peddler and Warrior Hat Drawings cost 10 silver at every
tailor, as in BBO; other drawings keep their prices. `Generator.ServicePins070` moves service NPCs placed at a
town-map building icon to their 0.70 map2 world pin when 5-40 m off (five NPCs). Rebuild silver of ship tiers 11 and 12 is
the survey's 50,000,000 (`Generator.Ships070` Silver070; was a server guess). Full cross-reference and decisions:
docs/research/bbo-wiki-crossref-merchants-world.md.

## Gear durability, weight and quest-gear stats from BBO-Wiki (`Generator.GearBboWiki070`, 2026-12-17)

`data/game/research-070/items/gear_bbo_wiki_070.csv` (built by `tools/research/bbo_wiki_gear.py` from the BBO-Wiki
notebook and the 2009 wiki rows) sets DFG/DFGMax and Weight of 727 worn articles that still had the placeholders
(DFGMax 100, weight 3 / 2 / 1): 2009 wiki 79, BBO tooltip 249 / 245, class model [estimate] 327 / 364. Quest jewellery seen
in BBO takes the BBO stats and level (24 articles, no 0.70 source); quest weapons/outfits are only capped at BBO (17
values). Since 2026-12-29 the same step reads `made_weapon_variants_070.csv`: attack and needed skill of the 76 better kinds of the
plain weapons (Broad, Light, High-Level, Rapid-fire, Accurate), which had been copies of the plain ones. Five are BBO's own
(checkpoint 20261229T0550Z), 71 come from the later Fandom tables (low trust; their ratio to the plain weapon agrees with the
five); ledger: docs/values/made-weapons.csv. Model and tables: [gear-progression.md](gear-progression.md); decisions: [research/bbo-wiki-crossref-items.md](research/bbo-wiki-crossref-items.md).

## No timed items, no cash shop (`data/game/no-cash-shop.json`, `CashShopPolicy`, 2026-12-17)

OpenVCO design rule, not 0.70: 31 item-mall / timed articles (double-EXP pellets and rollers, guardian spells, automatic
practice scrolls, socket gems, the pet enlargement bag) are taken off every shelf and starter kit at load; each has its
evidence in the file. `NoCashShopTests` checks no expiry and no grant path.

# Stand-in taverns and churches (our addition, 2026-12-17)

0.70 ships the minimap files of 41 tavern and church interiors (`ini/window/map/<id>.ini`, `map2/<id>.ini`) and the town
doors that lead to them, but not their scene, models or walk grid (`ini/scenes/<id>.ini`, `MODELS/scene`, `PATH`). BBO 1.9
lacks them too, yet the BBO live survey (BBO-Wiki, 2026-12-15) walked into the Athens Tavern: its room is the Genoa tavern,
and the exit pin of `map2/1024004.ini` ("To Athens City" -8.04, -19.68) is Genoa's door. Each missing room is built from a
0.70 interior whose exit pins it shares or which fits the culture (`src/OpenVCO.Formats/Scenes/SceneStandIns.cs`); it keeps
its own scene id, name, minimap pins and NPCs. No BBO assets are used.

| Template (0.70) | Stand-ins |
| --- | --- |
| Genoa Tavern 1018004 | Oslo 1001004, Hamburg 1003004, Reykjavik 1004004, London 1007004, Amsterdam 1008004, Bordeaux 1010004, Lisbon 1011004, Seville 1012004, Barcelona 1016004, Venice 1022004, **Athens 1024004**, Stockholm 1035004, Madeira 1036004, Las Palmas 1037004 |
| Istanbul Tavern 1026004 | Beirut 1030004, Alexandria 1032004, Tripoli 1033004, Algiers 1034004, Aden 1044004, Suez 1045004, Muscat 1046004, Basra 1047004 |
| Crete Tavern 1505004 | Dakar 1038004, Accra 1039004, Luanda 1040004, Cape Town 1041004, Mozambique 1042004, Mogadishu 1043004, Corsica 1504004, Tortue 1521004 |
| Tourane Tavern 1052004 | Bombay 1048004, Sri Lanka 1049004, Malacca 1050004, Semarang 1051004 |
| Beijing Tavern 1058004 | Quanzhou 1053004, Zhigu 1057004 |
| Edo Tavern 1056004 | Nagasaki 1055004 |
| Athens Church 1024006 | London 1007006, Barcelona 1016006, Venice 1022006 (the last two have no 0.70 map data at all) |
| Istanbul Church 1026006 | Beirut Mosque 1030006 |

- **Generator** (`Generator.cs` ReadScenes, `Generator.StandIns070.cs`): a stand-in takes the template's scene file; its
  own minimap square is stale (Athens: a 20 m room at -8.4, -15.8), so the square is the template's and each mark stands at the
  map2 pin of the same name, else at the template's mark; minimaps without marks (Hamburg, London) get their exit pins as
  doors. Every map2 pin that is not an exit becomes a guest at its pin [high: place] (Athens: Wendora, Helen; greetings from
  the BBO survey where recorded, else [estimate]); the Tavern Keeper stands at "Tavern Boss" / "Pirate barkeeper" [high].
  The treasure authenticators Adatol, Cathelin and Pamafes moved into the Seville, Cape Town and Athens taverns (their 0.70
  pins). Regenerating shifts generated NPC ids from 28059 by one (Mila, a Lisbon tavern quest NPC, now has a room).
- **Server**: `ResourceLocator.FindScene`, `NavGrid.LoadPath` and `SceneFiles.IniPath` fall back to the template, so walk
  grids, seats (`SeatFinder`), town life and bots treat the room as any tavern. The hand-made Athens door (link 706) opens;
  a hand-made door into a stand-in that the loaded generated set lacks (the beta 1.21 set) stays closed with a message
  (`SceneLinks.CloseUnbuiltStandIns`).
- **Client**: the scene builder loads the room through the same `FindScene`; the minimap shows the template's picture and
  square (`VcoUiSprites.MapSceneOf`).

## Quest reward ceilings and newbie weapons (rc10, 2026-12-19)

The rc8 tester report said quests pay too much silver and EXP, and that Verne's newbie weapon is too strong. Each claim was checked
against the research before anything changed:

| Claim | Verdict | Change |
|---|---|---|
| The Birth of New Hero pays too much | Contradicted by 0.70 NewTask-1-740-B (Profession Exp 50, Money 8000; the whole 740-766 chain pays 192,000 silver). The inflation came from the Newbie Guide placeholders. | None. 614-616 were fixed in c5a4c59 (rc9). |
| Learning Ordinary Skills pays too much | Confirmed: 614-616 paid the journal placeholder (10,000 silver, 400,000 EXP). | Already fixed in c5a4c59. |
| Quests in general pay too much | Confirmed for guessed rewards: 98 offered quests still paid the journal placeholder, 33 more were BBO 1.9 or refit guesses above the level band. The talk-only story chains paid 2007 endgame rewards (up to 17.4 million EXP, 10 million silver) to level 1 captains. | See below. |
| Verne's newbie weapon is too strong | Confirmed against the Blacksmith. The 0.70 client has no stats for it. Ours were 7/7/14 attack with +5 hit and +45 HP, from the IGG Officer ladder; the Athens Blacksmith sells Cutlass 4, Infantry Falchion 5 and Short Gun 7 at level 1. | Fitted to the Blacksmith. |
| Only Pascal authenticates | Partly confirmed. In the 0.70 client only the authenticators' menus have "I want to authenticate findings" (npc_menu npc01625, npc01825, npc02425 for Pascal). Tavern keepers and Adventurer Alliance masters never did. StrategyWiki 2007 lists one authenticator per port (`research/sec5_authenticators.csv`), so "only Pascal" is contradicted. | Tavern keepers and AA masters no longer authenticate. |

### What the generator does (`Generator.RewardCeilings070`, `Generator.NoviceWeapons070`)

* A reward named by a source is kept as it is. This covers the 0.70 NewTask/ebooktask values, the 17173 alliance tables, the IGG, vcwiki, sfvc and StrategyWiki values, and the Almanac.
* A guessed reward ("rewards [low]", "rewards refit", "rewards bbo-1.9") pays at most the quest reward model of its level band: 25 kills' EXP of a monster of that level, and 1,000 + 400 silver a level [estimate].
  * The journal placeholder (500 silver and 20,000 EXP per hinted level) is replaced by the model.
  * A delivery may still pay 1.5x the value of the goods.
  * From level 50 a guess may pay what the largest sourced quest of its category pays.
* A story step whose 2007 objective the server shortened to a talk keeps its sourced pay but waits for the vocation level where that pay is no more than one level's EXP (50 (L-1)^3), silver counted the same. Later steps of the chain are gated at least as high. Examples: Treasure of Genghis Khan 4/4 at 72, Revival of Mongolia 2/2 at 60, Dagama's wish 3/3 at 49.
* The Maltese wars (NewTask-61-778..780) are a report here but a sea battle in 0.70. They take the level 60 of the Maltese Coast instance.
* A NewTask step whose "-N" line names another step as done ("Pirates'BuddiesComplete", "Complete the Testing Seeds quest", "Finished Captain's Test quest") follows that step: it gets it as a prerequisite, a level gate no lower, and no daily repeat (the 24 h came from the "Instance Daily Quest" category name) [high: NewTask]. Before rc10 these were vocation-20 daily reports: 819 "Catch the Lord First" paid its 1,000,000 silver bounty every day from level 20, before the level-34 "Pirates' Buddies". Now: 806 after 805 (24), 809 after 808 (27), 816 after 815 (32), 819 after 818 (34), 827 after 826 (40), 829 after 828 (41), 838 after 837 (44), 852 after 851 (61). Guard: `NovicePaceTests.NewTask_steps_follow_the_step_their_070_line_names`. Found by the player-bot chain run (rc10), where a vocation-20 bot collected 1.4 million silver from these reports in a few minutes.
* The 1.15 trade deliveries (vcwiki 2008-09) and the Silk Route guild task (IGG forum 2010) are real deliveries, but one turn-in paid 1.5 to 8 million skill EXP with no gate. That was vocation 35 or more from a handful of them. By owner decision (rc10) they keep the sourced pay and get the same gate: one turn-in pays about one vocation level's EXP at most (`TradeDeliveriesGated`).

  | Quest | Pay per turn-in | Gate |
  |---|---|---|
  | 229 Popular Goods | 1,500,000 EXP, 80,000 silver | 33 |
  | 248 Oceanic Trade | 1,500,000 EXP, 30,000 silver | 33 |
  | 253 Purchase Holy Light Weed | 1,500,000 EXP, 80,000 silver | 33 |
  | 247 Compressing Provision | 1,800,000 EXP | 35 |
  | 402 The Scar of War | 4,000,000 EXP | 45 |
  | 416 Commercial Overlord's Dream | 5,000,000 EXP | 48 |
  | 774 The Silk Route to Riches 2 | 8,000,000 EXP, 1,000,000 silver | 56 |

  The bots and the activity simulator read the same gate: `QuestAvailable` and `ActivitySimulator.Eligible` check MinLevel against the vocation level, and bot clients take only what the server offers.
* Tutorial reward weapons (quests up to level 20, Novice, Newbie, Prologue) are capped at the best Blacksmith article of the same skill at or below their skill level:

  | Weapon | Attack before | Attack now | Other changes |
  |---|---|---|---|
  | Novice Cutlass | 7 | 4 | no hit or HP bonus |
  | Novice Cutely | 7 | 5 | no hit or HP bonus |
  | Newbie's Gun | 14 | 7 | no hit or HP bonus |
  | Pig Iron Sword | 15 | 7 | no hit or HP bonus |
  | Pig Iron Falchion | 15 | 8 | no hit or HP bonus |
  | Basic Gun | 20 | 10 | no hit or HP bonus |

### Pace

* After the tutorial: 211,500 silver and vocation 21, the same as rc9.
  * In rc8 it was 237,500 silver and vocation 24.
  * The 2007 baseline before the profession chain was 12,500 silver.
* Most profitable early quests for a level 1-10 captain:

  | | rc9 | rc10 |
  |---|---|---|
  | Top 10 quests | 13 million silver, 86.6 million EXP (vocation 53) | the band's guessed-reward ceiling, 18,900 EXP and 5,000 silver per quest |
  | Placeholder festival tasks | 400,000 EXP each | at most 4,900 EXP each |

### Tutorial steps that were a plain talk (rc10)

The Profession Mentor's chain (740-766) follows the 0.70 NewTask "-N" lines where the parser had left a talk:

| Quest | 0.70 text | Now |
|---|---|---|
| 741 Skill Master | "Learn a skill from the Skill Tutor" | `QuestKind.Learn`: one lesson at a Skill Tutor (a new skill or a stunt level) after accepting |
| 748 Dangerous Freak | "learn Bare-handed Fighting" | a Skill step on SKILL_HAND 1; it is a starting skill here, so it is met at once |
| 759 Enhance Morale 2 | "buy 1 Grappling Hook" | Bring 1 Grappling Hook |
| 764 Star Ocean | "buy 1 Ordinary letter paper" | Bring 1 Ordinary letter paper |

* 740 already waits for the profession choice.
* The population simulator treats a lesson like a talk.
* Player bots walk to the port's Skill Tutor and take a gathering lesson (`QuestBehaviour.Learn`).
* Side effect: the refit peers of the "Instance Daily Quest" talks changed. 694 (not offered) moved from 5,000 silver / 190,000 EXP to 4,000 / 500,000.

Guards: `QuestRewardCeilingTests` (including `Trade_deliveries_paying_millions_wait_for_their_level`), `NovicePaceTests.Newbie_quest_weapons_are_no_better_than_the_blacksmiths`.

### The Profession Mentor chain to its end (rc10)

Until rc10, 756 "The King's Reward 1" asked for Ship Armour, and no shop sold it. So 756-766 were hidden for every player. Now the whole chain 740-766 is offered, and each step asks for what its 0.70 NewTask "-N" text names:

| Quest | 0.70 text | Was | Now |
|---|---|---|---|
| 742 Delicious Seafood | "kill 1 Turtle, and then kill Crabs to collect 5 Crab Pincers" | the turtle | Kill 1 Turtle and bring 5 Crab Pincers (a crab drop: 17173 100% x1-2 [high]) |
| 745 Warm Cloth | "kill the Goat, Bellwether and collect 5 Fine Wool and 10 Wool" | the kills | the kills plus 5 Fine Wool and 10 Wool (goat and bellwether drops, 15% / 30%) |
| 747 Collect Production Tools | "... hand in 1 Inferior Sewing Kit, which can be bought from the Tailor" | pickaxe and mould | plus 1 Inferior Sewing Kit |
| 751 Prepare for Sailing | "buy 1000 Provisions and recruit 50 sailors" | the provisions | plus 50 sailors aboard at hand-in, capped at what the ship holds (`QuestDefinition.Sailors`) |
| 753 Hunger Threat | "buy 5 boxes of Wheat and 5 boxes of mutton" | the mutton | 5 Wheat and 5 Mutton (Alexandria Trader) |
| 755 Finance Management | "Find the Bank Clerk to deposit at least 1 Silver Coin" | 1 silver carried and paid | `QuestKind.Deposit`: 1 silver kept in the bank; nothing is paid |
| 756 The King's Reward 1 | "buy 400 Cannon Balls, 1 Ship Armour and 70 cannons" | armour and cannons, no armour on sale | 400 Cannon Balls and 1 Ship Armour, counted aboard (see below); the Shipyard Boss sells Level 1 Ship Armour again. The 70 cannons are left out: no ship a novice sails has 70 gun ports (the starter has 2 a side), and NewTask-1-756-B lists 400 Cannon Balls and 70 Cannons among the rewards [medium] |
| 759 Enhance Morale 2 | "buy 1 Grappling Hook" | (rc10 earlier) | 1 Grappling Hook, counted when fitted |
| 761 Genoa is seeking help 1 | "kill 10 Coyotes, 10? Jackals and 10 Wild wolves" | 10 / **1** / 10 (the "10?" read as 1) | 10 / 10 / 10, as the offer says ("slay 10 wolves of each kind") |

What the shipyard sells goes onto the ship, never into a bag page (Soldier96 SHIP-09): balls into the magazine, armour fitted, a hook or ram fitted, guns mounted. A quest article therefore also counts aboard (`ClientSession.QuestHeld`: the magazine, the fitted armour or figurehead, the hook or ram, the mounted guns). That gear is shown, not handed over: the hand-in takes only what lies on the bag and ship pages. Before this, 756 and 759 could not be handed in with what the shipyard had sold.

Goods of a Kill step go in trip by trip like a Bring step's (`ClientSession.OversizeQuest`): 745 asks 10 Wool of weight 30, the whole hold of a novice's ship, so what is aboard is handed in and the rest counted (`QuestProgress.Counts`) [server].

Trade goods a player finds himself (spoils, a harvest, a gathered piece) never fill the ship: they lie in his bag at the
weight of a single find (docs/systems-070.md "Trade goods: bag, cabin and travel"; `QuestLoadTests`). Wool is one article: a
bale of weight 30 at the traders and a single find of a Goat, so ten of them never fitted a starter ship. This replaces the
300 of overload task goods had until 0.2.0. Bought goods keep their weight and the limit; the refusal names the load, what
is too much and, for a task that takes parts, the hand-in (`HoldRefusal`).
One each of many goods (31, 65102) and the goods beside the findings of an Adventurer task (94403: 1,100 loads) go in parts
too; `QuestLoadTests.No_task_asks_for_more_than_its_player_can_carry` checks every task against a ship of its level.

Sailors a step asks for (751) count the wounded: they are crew aboard and take a berth, so a captain back from a fight could otherwise neither hire nor hand in [server].

Level window: 740-766 say profession level 1-20 (Tasks.ini). The next step of a chain is still offered (and auto-started) once its own previous step is done, whatever the level, so a captain who has grown past 20 on the way reaches 766. A repeat of 766 stops past 20 [server].

Ship Armour sources:

* **The item.** Level 1 Ship Armour (IDName00004052) costs 1,300 silver, per WikiHouse ShipItem/Armour 2007-05-16 [high] (`research-070/items/ship_equipment_tables.csv`).
* **The shipyards.** The IGG "Practical Information - City" page (Wayback 2008-06) lists armour among the level 1-11 equipment of the Athens, Alexandria and Beirut Shipyard Bosses [high]. The BBO shop scan matches Ship Armour on the "Shipyard Boss (Equipment)" shelf.
* **Where it is stocked.** The hand-made Athens Port Shipyard Boss (`data/game/npcs.json`) has it on shelf 18. The generated shipyards copy that stock (the FAQ says every shipyard sells the level-1 ship) [medium].
* **What was wrong before.** The committed `quests.json` had a stale 25% land-monster drop of Ship Armour on 756. The pipeline did not produce it, and it was removed.

Code:

* **Session:** `ClientSession.Quests` checks a Kill step's articles and its sailors, and takes the articles at hand-in. A deposit refreshes the quest marks (`ClientSession.Dialogue.BankChanged`).
* **Population simulator:** it hunts the monsters that drop a Kill step's articles (`DropPrey` falls back on the monsters' own loot) and counts a deposit as done when the silver is there.
* **Player bots:** after the kills, they hunt the droppers of the articles and take them from the spoils window (`WorldAtlas.DroppersOf`, `QuestBehaviour.Prey`).
* **Completability check:** `QuestCompletability` counts a Kill step's articles and fails a Deposit step if no Bank Clerk can be reached.

Pace: quest rewards only, the vocation level after the chain is 21 at 764 and still 21 after 765-766 (`NovicePaceTests`). 756 costs 2,500 silver at the shipyard (400 balls at 3, the armour at 1,300), and the chain pays 42,000 through 755.

Guards: `NovicePaceTests.The_profession_mentor_chain_is_offered_to_its_end_and_asks_its_070_articles`, the chain playthrough to 766 in `A_fresh_captain_doing_every_tutorial_quest_levels_slowly`, `QuestPlaythroughTests` and `QuestCompletabilityTests` (`quest-hidden.csv` no longer lists 756-766).

Player bots play the chain (`BotProfessionChainTests`, category Slow): `QuestBehaviour` chooses the route (740), takes lessons and stunts at the Skill Tutor (Skill steps), buys what a step asks for at the nearest shop that sells it (another port by sea; the shipyard window for ship articles, ammunition by the lot of 10), hires sailors at the shipyard, pays a deposit at the Bank Clerk, hands goods in trip by trip, and hunts ships through an embedded `PirateBehaviour` limited to the wanted names (it clicks the battlefield anchor mark, restocks cannon balls when the magazine runs dry, makes up lost crew at the yard, repairs before a hunt whose ships need a sound hull, and leaves by the Leave button). It keeps a step's articles out of its sales (`SellLootBehaviour.ReservedKey`), hands in what the hold carries when the hold is full, and treats a failure while the scene is locked by an attack, or with a wrecked ship, as passing. A wrecked ship goes to the yard for repair before the next step; other goods in the hold are sold at the shop before buying; after a partial hand-in the bot chooses again, so a chain step that opened meanwhile goes before a side delivery, and what it handed in stays counted per step. A full run (2026-12-19) takes 41 to 65 minutes and ends at vocation 22, total level 41, 608,220 silver (about 420,000 of it from side stories and kill tasks taken on the way, 513 "Helpless Love" alone 250,000). 746's Jute and Linen the bot picks itself in the Athens Suburb (docs/systems-070.md, Planting: a beginner's task for plants). Shortcuts in the test, all logged: a sea-battle step is credited once the bot has sunk one of its ships, since twenty with a starter ship (2 guns a side, Sea Battle 1, about one sinking per 20-40 game minutes) takes hours. 760's captains and 763's Steel Tooth / Golden Eye ships (level 25 / 35) are beyond a novice and are credited after 24 game minutes of trying. 761's level-15 wolf packs in Genoa's suburb out-class a novice's gear: the bot (vocation 19, newbie weapon) kills about one in fifteen game minutes between rests and flights, so the test credits the rest once it has killed three of them or tried for 36 game minutes; 762's Wolf Hide (a drop of the same packs, 30%) is handed over after 24 game minutes of trying. Since 2026-12-21 the chain plays in eight segments, one test class each (`BotProfessionChain740Tests` ... `BotProfessionChain764Tests`, 740-744, 745, 746-751, 752, 753-756, 757-760, 761-763, 764-766) on a game clock 30 times real time: a segment after the first starts from the record the bot itself had at that point of a whole run (`tests/OpenVCO.Integration.Tests/Fixtures/profession-chain/before-N.json`), so the shards play them side by side in at most about 5 minutes each; a step that is not done in 150 game minutes fails its segment. `OPENVCO_CHAIN_FULL=1` plays the whole chain in one go (13 minutes) and writes those records anew. Open for the owner: 757 / 763 / 766 are a long grind for the ship a novice has (the 0.70 NewTask-1-756-B may have armed the ship with 70 cannons and 400 balls as a reward).

### Shipyard cannon and cannon-ball prices (rc10)

The 36 shipyard cannons (IDName00000579-00000619) and the seven cannon balls (IDName00000333-00000339) had stats in `data/game/itemprops.json` but no Goods entry, so `GameData.PriceOf` fell back to 10 silver for every one of them. A Dictator Cannon cost as much as a Cannon Ball. They now have hand-made Goods entries in `data/game/items.json`:

| Article | Price | Source |
|---|---|---|
| Cannons, Howitzers, Buckshot Cannons, Quick Firers, by level 1-10 | 50 / 400 / 1,500 / 3,500 / 6,800 / 12,000 / 18,000 / 25,000 / 35,000 / 45,000 | VCO Almanac 1.09 (2008) Werkzeuge list (`research-070/almanac-109/tools.csv`) [high] for the names it lists. It gives the same price to every type of one level (levels 2 and 7), so the other names of a level take that price [medium]. |
| Cannon Balls | 3 | WikiHouse ShipItem 2007-01-31 "3 buy / 1 sell" [high] |
| Armor Piercing / Canister / Chain Canister Ball | 10 | IGG "ship equipment" page (Wayback 2009-04) [medium-high] |
| Quality Armor Piercing / Canister / Chain Canister Ball | 20 | same IGG page [medium-high] |

The BBO survey charges far more from level 2 up: 1,000 for a Light Cannon and 400,000 for a Hurricane Cannon. Those prices are only recorded in `research070.json` BboSurvey and are not used. The cannon drawings follow their article (1.5 times its price). The 2008 forum guide's 25,000 for a Hurricane Cannon is now confirmed.

Quest 756 (400 Cannon Balls, 1 Ship Armour, 70 Cannons) costs 1,200 + 1,300 + 3,500 = 6,000 silver; the chain pays 42,000 through 755. Bots buy no cannons for their ship upgrades (ShipRebuildBehaviour buys timber, metal, masts and helms), so their upgrade budget is unchanged.

Guard: `NovicePaceTests.Shipyard_cannons_and_balls_carry_their_2007_prices` (no cannon or ball without a price).

## Society and work fixes (rc10, 2026-12-19)

Problems found while writing the player guides, each checked against the 0.70 client and the research first.

* **Guild levels and the fund.** Guilds now rise in level. Commercialization points come from commercialization tasks
  (TaskBase - n metals or timbers of level n, stuffmap.ini ConsResMetal/ConsResWood [client]; n points and 50 n
  contribution) handed in at the Guild Manager (option 206, `/guildtask`, client verb ReferConsTaskItem); levels 2-5 need
  500 / 2,000 / 4,500 / 9,000 points (Zephyrus forum 2008 [medium], rules.json Sources). Members give silver to the fund
  at the Guild Manager (option 203: 10,000 / 100,000 / 1,000,000) or with `/guilddonate`: 1 contribution per 500 silver
  (Zephyrus 2008 [medium]). `/guild` shows the level. Bot guilds use the same rules (ActivitySimulator GuildErrand: gifts at
  500 silver a point, mining and timber bots hand in tasks). `GuildProgress`, guide table `guilds-levels`.
* **Pirate amity.** See titles-reputation.md "Pirate ladder (resolved)": `Traffic.PirateForces` and the Tortuga quests.
* **Knowledge stunts (WORK_MAKE_*).** The 0.70 tooltips only say "Enables you to ..." with "Highest Level:1". Reborn
  [server]: a gathering knowledge opens one material level above Ore/Lumber Study, so with Metal Mine Knowledge
  Ore Study 9 opens Black Gold Ore (level 10; until 2026-12-25 it counted as level 11 and needed the knowledge); a crafting knowledge adds
  `RecipeRules.KnowledgeSuccessPercent` (5 %) to its craft. Planting and fishing have no material above their ladder, so
  their knowledge has no effect yet.
* **Profession choice.** `SelectWork` (window or chat word) refuses a second route once one is chosen.
* **Skill cap.** 0.70 promoted skills cap at 120 (IGG news v0.30 "Open the skill limit of lvl 120" [high]; Research070
  Patches.SkillCap); rules.json `Skills.PhaseTwoCap` 100 is the 1.21 cap and applies only to that client. The skill-exp
  guide table now runs to the 0.70 cap like the basics table.
* **Ships.** 0.70 shipyards sold only the Light Double Mast Lateen Sail Ship for 1,000 silver (client UITEXT40 hard-codes
  it; shipyard menu gnnpc002.ini has no buy option; alliance quests and IGG Lesson 7 send players to rebuild; all 42 BBO
  yards list only that ship; the Almanac has only the rebuild table). Kept: `SoldTiers [0]`, the rest by rebuild.
  `missing_ships_070.csv` sale prices are generated guesses, not a source. The level-10 rebuild price stays 45,000,000.
* **Revival.** 20 % of maximum HP kept (skill tooltip); the handbook page is patched in the client (docs/pvp.md).
* **Arena.** A loss gives no points (`LosePoints` 0), and the loss message no longer mentions points.
* **Guild war fee.** One figure: `SiegeRules.WarDeclareFee` 50,000 from the fund; the unused `PvpRules.GuildWarDeclarationFee`
  (1,000,000) is gone.
* **Sea battlefields.** No gap: the battlefields are copies in the 1900 host group, which `PvpRules.SafeGroups` keeps safe;
  only the open-sea copy a fight on the High Seas moves into is PK-open (`SeaWorld.InOpenSeaBattle`), as the PvP guide says.
* **Pets.** New pets start with the client's auto recovery warning lines (pets.json AutoFeedBelow 12, AutoHealthBelow 64),
  which the pet tick already reads. The pet bag stays locked: its only key is the item-mall Pet Enlargement Bag.
* **Party loot.** The loot shortcuts are a server rule (TeamDirectory), now with `loot <name>` for a quartermaster; party
  bots name them as such instead of claiming to handle them.
* **Parcel notice.** Mail has no hotkey (Ctrl+N is Auto Navigate): the notice says to choose Mail in the command menu.
* **Names.** US_ALCHEMY4 is "Poison" (Suspend.ini title), US_TOXIC stays "Poisoning". The instant healing potions
  IDName00013050-13052 (治疗药水) are "... (instant)", the lasting ones 3637/3639/3641 (治愈药水) keep their names.
* **Taming in the Athens Suburb.** The tamable Red Foxes stand 1.6-5 m from a wild Red Fox spawn of the same model, whose
  pick volume took the click, so capture food went to an animal that cannot be tamed ("Only a specially marked tamable
  animal ..."). A capture food used on a wild animal (or on nothing) now goes to the nearest living tamable animal that
  wants that food within 3 m of the clicked one (or the catch range of the player) (`ClientSession.TamableNear`).
* **Boss cannons** priced (sea-combat.md). **Protecting Flags** blocked as timed articles (sea-combat.md, no-cash-shop.json).

## Merchant Guild tasks back to their 0.70 text (2026-12-24)

- Goods and amounts of 56 tasks (7xxyy) come from the task's own journal text in the client (city_task_objectives_070.csv); before, the server asked for the first known good or a guess. GuildQuestDemandTests compares every offered task with its text. Where the text and IGG's forum guide (2007-02-21) differ, the text counts: 70405 Pilose Antler (IGG: Velvet), 74102 five Level 5 Timber (IGG and Snail: 50).
- Purchasing levels of 42 tasks: IGG's forum guide (guild-quests-070.csv).
- 74102 pays 8,000,000 silver: Snail's own site (vc.woniu.com, 2007-12-31), IGG's forum (2007-02-21), 52pk (2007-03-11), sfvc, the Almanac and BBO; IGG's official task table and 17173 print 80,000,000. This replaces the decision of the earlier passes above.
- Pay: 154 of 164 tasks have the silver of at least one list. 72610 pays 17173's 15,000 since 2026-12-25 (before: 200,000, the pay of 72609), the retired 72415 has none; 72601 and 73002 pay 900 and 1,000 for "more than 10 baskets"; the other six pay no silver.
- Not offered, and why: data/game/quest-hidden.csv; the games and journeys are in docs/backlog.md. A captain who took a task before the change keeps its old demand (quest-former-demands.json, QuestBook.TaskOf).

## Fuller dungeons and suburbs (`Generator.MonsterDensity070`, 2026-12-26)

**Owner's decision 2026-12-26**, after a player's report that the Crete Maze "used to be completely full" (it replaces the decision of
2026-12-25 to leave the mazes at four of each kind). `data/game/monster-density.json` holds, for eleven dungeon floors and 26 suburbs, how many
ordinary monsters of each kind stand there in the end. The numbers are ours [estimate]; BBO has 11 to 28 of each kind in the maze.

* **Places.** `MonsterGroups` puts groups of three or four on the emptiest ground: away from gates (60 m in the open, 26 m in a dungeon),
  people, the ways between the gates, seats, plants, finds and planned camps, and off walls and the edge of the map. Where a scene has kinds of
  different levels, a new group stands in the part its kind already lives in.
* **What stays.** Elites, bosses, treasure guardians and every monster that stood there before keep their place and values. Only the respawn
  of the ordinary ones grows. (The Crete Maze, Goree, Sicily and Mallorca are the exception for places, next points.)
* **Crete Maze: singly** (owner's decision 2026-12-29, `Singly` in the file, `MonsterGroups.Scatter`). BBO's stand 10.0, 7.2 and 6.3 m from the
  next (median, floors 1-3), nine of ten groups no larger than 2 or 3. All ordinary ones of the three floors, also the twelve that stood there
  before, now stand in loose pairs at that distance, spread evenly: the farthest walkable spot is 52, 62 and 52 m from a monster (was 94, 113 and
  85). They keep 26 m from gates and arrivals, 20 m from bosses, 24 m from people, the treasure guardians and the place of the tamable spiders on
  floor 2, and stand on reachable ground off the walls. Numbers, values and return times are as before. Two notice a captain at one place, no longer four (three at the treasure, when its
  guardians are out). Truly even spacing would put the same number about 40 m apart, so 6-10 m and no empty ground together only work as pairs.
* **Goree Island Dungeon, Sicily Caves, Mallorca Caves: singly too** (owner's second decision 2026-12-29, the same rule). BBO 5.8, 6.5 and 5.5 m to
  the next, ours 5.8, 6.5 and 5.9 (was 3.0, 3.5 and 4.0); Sicily rests on only 5 visits. The farthest walkable spot is 61, 50 and 55 m from a monster
  (was 86, 84 and 74). They also keep 24 m from the people of the companies' stories (`story-monsters.json`: Goree's wardens, level 38 among level
  65). Wherever they roam, at most two can notice a captain at one place; one of the lowest level there, in gear ten levels behind, wins 20 of 20
  simulated fights against two of any kind (`MonsterDensityTests`). Every other dungeon keeps its groups.
* **Respawn.** Three times as long is the rule. Where a lone captain or a party of five would earn more than about 5 % less an hour, the
  factor is smaller (decided by the coordinator within the owner's yes). Calculated, not played: skill and shop gear at the monster's level, 8 s between fights,
  rest when a fight could be lost, the real walking ways.
* **BBO's numbers at BBO's spots** (owner's decision 2026-12-29: "the amount of monsters close to what is being scanned in bbo"; `Spots`, `Strong`
  and `AtOnce` in the file, `MonsterGroups.AtSpots`). The three floors of the Crete Maze, Goree, Madagascar Cave and Sicily Caves have as many
  ordinary and strong monsters as BBO shows at one time, each as near to its spot there as the rules allow; the open country got BBO's
  strong ones (Tomb Raider Leaders, Queen Bees, Giant Lords, White-eyed Tigers, Wolf Lords). This replaces the "singly" places above for these six.
  BBO's figure is the most proven to be alive together at one moment of a walk (scene serial numbers). On these six floors that walk came within
  sight of every place where a monster was ever seen, so it holds for the whole floor and nothing is added beyond it; figure, ours, share walked and
  visits: `docs/values/world.csv` and `docs/bbo-density-1229.csv`. The most of each kind may not be added up (74, 75, 83 and 131 for 51, 66, 70 and 121 on the
  maze floors and in the Madagascar Cave): they come from different moments, and about four in ten places are filled again by another kind. Return
  times stay, and nothing was lowered to make up for the quicker levelling.
* **No limit on how many come at once** (owner 2026-12-30: "I think there should be no limit", "its ok if they are harder, players can always take
  bots"). From 2026-12-29 on at most two could come at one place, which had moved many away from BBO's spots and left 21 out of the Madagascar Cave;
  they stand at the spots now. A monster still keeps off walls, gates, arrivals, people, story and quest places, treasure guardians and tamable
  animals, and no two of a kind stand on two sides of one wall. `MonsterDensityTests` and `LoneWalkTests` write down how many come.
* **Sicily Island Inland, Crete Inland, Athens Suburb and Port** (2026-12-30, same decision). As many ordinary monsters as BBO shows alive together
  at the fullest moment of a walk, the added ones at its spots: 132 for 48, 63 for 36, 65 for 38 and 34 crabs for 10. All of Sicily's and Crete's
  attack by themselves, Athens' only the poets. Athens' hand-made animals stay where they are and count; the five hares and five hedgehogs there are
  copied from Alexandria. Not taken over: twenty "Henry's Golem" by Athens and a "WUXU Beast" in the port (BBO's own, we have neither monster nor
  look). The 34 crabs were all seen at one point (85 % walked, one minute: fair, not good), so ours stand close around it.
* **Beginners first** (coordinator 2026-12-30): what a quest below level 20 asks for in these four places is no harder than before, because such a
  captain has no companions yet. The three Depressed Poets stand at least 26 m apart, away from animals and plants (`Lone`; on BBO two stand together), so one at a time notices him. In
  Sicily Inland all 132 stay near BBO's spots, but at most two come at once (`AtOnce`; quests 226 and 227; the owner 2026-12-30: small deviations like this are ok). In Crete Inland no more pirates stand
  by the ways to Samaris than before, whom captains of level 10 visit. Athens' other animals and the crabs attack nobody. `BeginnerGroundTests` holds all this.
* **Walls and finds outdoors:** a monster at a scanned spot (`SpotEdge`, `SpotFinds`; the older groups of the same place keep their own margins) keeps 2.4 m from walls and 6 m from plants, ores and treasures, as in the
  dungeons. The 10 and 14 m of the other open land had moved ten strong ones off their spots.
* **Taj Mahal and Mallorca Caves: our estimate** (approved by the owner 2026-12-30, `Estimate` in the file). BBO has no scan of the Taj Mahal, and of the
  Mallorca Caves only the entry was walked (12 %). Both have about twice as many ordinary monsters as before: 48 for 24 and 60 for 30, bosses and
  the six Vampire Bats unchanged. The numbers and places are ours, spread evenly over the whole floor, each kind near where it lived before, so
  that at most two can come at once (`AtOnce`; not a rule any more, but with no scanned spots to go to they stay there). The Taj Mahal stood in groups of four before. The Mausoleum waits.
* **Found weapons of the added strong ones: 4 % each** (coordinator 2026-12-29, `StrongWeapons` in the file). BBO: 14 weapons in 298 chances, a
  chance being one opened parcel times one weapon line of our table, so 4.7 % (95 % range 2.8-7.7) over eleven strong kinds. No kind has 100
  parcels; Queen Bee, Giant Lord and White-eyed Tiger have none, 4 % is carried over to them. The strong ones that stood there before keep our 30 %.
  Both are one kind with the same values: the added ones have the loot table `research:<kind>:further`, in which only the weapon lines differ.
  Trophies, silver, experience and map pieces are the same.
* **Not counted elsewhere.** The added monsters carry `Further`: bounties and deck pirates take the usual strength of a level from the
  monsters that were there before, or a fuller field would change every bounty. Athens' animals are hand-made (`data/game/monsters.json`,
  respawn written there); the further ones stand beside them.
* **Oslo and Hamburg** get one group each. With three, a captain far above their level would earn over a third more an hour; a longer respawn
  hardly changes that and costs a party a quarter.
* **Fewer around fourteen cities** (step c, 2026-12-31, same decision): Reykjavik, Lisbon, Seville, Genoa, Venice, Istanbul, Beirut, Tripoli, Algiers,
  Stockholm, Madeira, Las Palmas, Mogadishu and Bombay go from 804 monsters to 564; BBO shows at least 484. Only further ones of 2026-12-26 go, and only
  where BBO shows fewer of the kind. What stood there before stays, so no kind and no quest foe is gone. Return times, values and drops stay.
  Reykjavik (57 for 28) and Lisbon (66 for 37) stay fuller than BBO: quests ask for kinds BBO did not show there, and Reykjavik rests on one visit of
  eight minutes. In Seville and Mogadishu the ordinary ones now stand at BBO's spots, so that a party has shorter ways between them.
  BBO has seven of Seville's ten wolves at one spot; ours stand up to about 32 m around it, so that three, at the edges four, come at once (`AtOnce`): the
  suburb is for lower levels, as in Sicily.
* **Left for later:** other open land and Taiwan. Jejudo has its own section below.

| Scene | Place | Ordinary monsters | Respawn times |
|---|---|---|---|
| 1505005 | First Floor of Crete Maze | 46 | 3 |
| 1505006 | Second Floor of Crete Maze | 64 | 3 |
| 1505007 | Third Floor of Crete Maze | 55 | 1.75 |
| 1503018 | Madagascar Cave | 107 | 1 |
| 1038020 | Goree Island Dungeon | 77 | 1.5 |
| 1508008 | Sicily Caves | 41 | 2 |
| 1508018 | Mallorca Caves | 60 | 1.5 |
| 1048020 | Inside Taj Mahal | 48 | 3 |
| 1056020 | Shogun's Residence | 21 | 1.5 |
| 1032021 | Pyramid Passage | 26 | 1 |
| 1032022 | Pyramid Top Level | 39 | 1 |
| 1001999 | Oslo Suburb | 16 | 1 |
| 1003999 | Hamburg Suburb | 16 | 1 |
| 1004999 | Reykjavik Suburb | 54 | 2 |
| 1007999 | London Suburb | 36 | 2 |
| 1011999 | Lisbon Suburb | 64 | 1.25 |
| 1012999 | Seville Suburb | 27 | 2 |
| 1016999 | Barcelona Suburb | 36 | 2 |
| 1018999 | Genoa Suburb | 38 | 1.5 |
| 1022999 | Venice Suburb | 38 | 3 |
| 1024002 | Athens Port | 34 | 1 |
| 1024999 | Athens Suburb | 63 | 3 |
| 1026999 | Istanbul Suburb | 60 | 3 |
| 1030999 | Beirut Suburb | 55 | 3 |
| 1032999 | Alexander Suburb | 162 | 3 |
| 1033999 | Tripoli Suburb | 33 | 3 |
| 1034999 | Algiers Suburb | 37 | 2 |
| 1035999 | Stockholm Suburb | 18 | 1 |
| 1036999 | Madeira Suburb | 12 | 1.25 |
| 1037999 | Las Palmas Suburb | 20 | 2.5 |
| 1040999 | Congo Jungle | 32 | 1 |
| 1041999 | Cape Town Suburb | 24 | 3 |
| 1043999 | Mogadishu Suburb | 26 | 1.5 |
| 1047999 | Basra Suburb | 72 | 1.5 |
| 1048999 | Bombay Suburb | 32 | 3 |
| 1051999 | Semarang Suburb | 44 | 1.5 |
| 1058999 | Beijing Suburb | 36 | 2.5 |
| 1060999 | Ulleung Suburb | 16 | 1 |
| 1505999 | Crete Inland | 63 | 1 |
| 1508001 | Sicily Island Inland | 132 | 1 |

## Slow hunting quests (`Generator.QuestMonsters070`, 2026-12-26)

**Owner's decision 2026-12-26.** Three tasks were mostly waiting. Their texts, numbers and rewards are unchanged.

* **63501 "Mummy"** asks for five Stinky Mummies, and the only one came back once an hour. Seven ordinary ones now stand on the Pyramid's Top
  Level in BBO's two spots (four and three), with the values, silver and respawn of the other mummies there and the 60 % trophy. The rare one in the
  Passage keeps its 1,035 HP, weapons, hour and limit. Either counts.
* **60701 "Anubis"**: his head is sure for everybody of the party who has the task and still needs it (`QuestDrop.Monster`). Otherwise 30 % as before;
  his hour and his limit of three stay.
* **122 "Costume Day"** asks for ten Poison Dart Goblins, and one came back every 20 minutes. Four ordinary ones stand beside the strong one,
  with the values and pay of the Dart Goblin (level 71) and the strong one's poison. BBO has seven at once.

## Fury Wolves of Jejudo (`Generator.JejudoWolves070`, 2026-12-26)

**Owner's decision 2026-12-26.** The suburb had only its three tamable White Tigers. Now 24 wolves stand there, eight of each kind, in pairs.

* **Kinds and fighting values**: VCO Almanac 1.09 (2008) #130-132, Fury Grey, White and Silver Wolf, level 97 [medium]. The names are in the 0.70 client.
* **Places**: the 17173 guide of 2007-01-25 [medium]: at the entrance (4), most at 11 o'clock on the map (10), around the centre (8), few at 7 o'clock (2),
  "scattered, two at a time". The gate stays clear by 60 m.
* **Ours** [estimate]: number, 5,000 health, 3,900 to 4,500 silver, 90 seconds. Experience follows our curve by level (about 24,200); the Almanac's 45,165
  would make Jejudo the best ground of that level by far.
* **Look and spoils**: the Wild Wolf's (model 3300028), as no own model is known. The client brightens the fur of the white and the silver one (`FurTint`).
