# Entity models: from a server Model id to drawn, animated GMs

How the original 2007 client (beta 1.21) turns a scene object into geometry, and how OpenVCO reproduces it.
Resolver: `src/OpenVCO.Formats/Actors/ActorResolver.cs` (netstandard2.1). Unity side: `ActorFactory`, `ActorAnimator`,
`EntityView` in the client repo (`Assets/OpenVCO/Runtime/{Rendering,World}`). Tests: `tests/OpenVCO.Formats.Tests/ActorTests.cs`.
File formats (GM, BON, AN, ANI) are in [formats.md](formats.md).

Confidence: the rules below were worked out from the client's data, checked over every actor ini (survey at the end),
and confirmed by rendering in Unity: correct bind pose, heads seated on the necks, standing/walking/running clips.
They were not traced instruction by instruction in `GameProj.dll`/`Model.dll`. Rules marked *(guess)* are plausible but not proven.

## 1. Which id

* Every scene object carries the public property **`Model`** (`ObjectProperties`, see protocol.md). The headless client
  stores it in `Entity.Model` (spawn) and `Entity.Properties["Model"]`. For the own character use the property, which the
  server sets to the character's role.
* The id names `resource/ini/objects/<id>.ini`. Families, by the first digits:

| ids | what | example |
|---|---|---|
| 3001001 / 3001002 | player roles, male / female ("main" models, `MAIN = 1`) | assembled from appearance properties, below |
| 3101xxx / 3102xxx | male / female faces with hair (included by players through `Face`) | 3101001 |
| 3201xxx-3205xxx | people (NPCs): body GM + rigid head | 3201016 Docker, 3201020 Shipyard Boss |
| 3300xxx, 332xxxx, 3324xxx | creatures and monsters | 3322802 crab, 3323001 turtle |
| 3401xxx / 3402xxx | male / female clothes bodies (included through `BodyType`) | 3401001 |
| 2011xxx | ships (`SHIP = 1`, static hull + masts/sails at labels) | 2011001 |
| 4xxxxxx | props, weapons, hats (hats via `ini/objects/hat/<id>.ini`, weapons via `ini/objects/weapon/<toxic>/<id>.ini`) | |

## 2. ini/objects/<id>.ini

Some plain objects (4000001-4009999) have a GM in `MODELS/object` and no ini: the scenes place them directly. 17 of the 24
plant models are among them (Jute 4000616, Catnip 4000814). `ActorResolver` draws such an id as the plants with an ini are
drawn (4000548.ini): one rigid part, textures from `TEXTURES/object`, TECHNIC 5. Isatis Root
(4000816) is drawn the same way: its ini is a carrier for another object (hidden box 4999999 and 4001803).

The generic INI reader applies (formats.md). The global section and the named sections are processed in file order.

* A section with **`MODEL`** is one GM part:
  * `MODEL` = path under `resource/MODELS` without extension (`object\3201001` -> `MODELS/object/3201001.GM`).
  * `MODELTYPE`: **7** = skinned to the actor's skeleton; **8** = rigid, attached at the label named by `POINT`;
    9 = placeholder with no geometry (`objects/0.ini`); 2 = ship mast/sail part (not handled yet).
  * `MODVISIBLE = 0`: the part is loaded but not drawn. Main models use this to carry the skeleton and the socket labels
    (`man.GM`, the player's skeleton carrier, has `s_cap`, `s_weapon`, `s_weapon2`, `s_head`, `s_body`, foot labels).
  * `TEX1..TEX3`: texture folders under `resource/TEXTURES`, searched in order, then the GM's own folder.
  * `ANIMATION` = .ani name in `resource/animation`, whose `animation = x.an` line names the keyframe file; `BONE` = .BON
    name. The first part with a real `ANIMATION` defines the actor's skeleton. `ANIMATION = GLOBAL` (or empty) means "use the
    actor's skeleton": every included face, body and creature sub-part does this.
  * `TECHNIC` = render technique number (alpha test/blend; not mapped yet).
* **`%d` substitution**. `MDADJUST` names an entity property whose value replaces `%d` in `MODEL`; `TPnADJUST` does the same
  for `TEXn`. Several names are comma-separated and fill the `%d`s in order.
  * `Hair` picks the head folder: `object\actor\head\%d\3101001` -> `head\0\3101001.GM`.
  * `HairColor` picks the head texture folder, `TexColor` the clothes texture folder (`object\actor\body\%d\`), `CapColor` the hat's.
  * A zero id in the file-name position (`[Cap] MODEL = object\%d`, `Hat = 0`) selects `object/0.gm`, a 0.4 m placeholder
    plane, so it means "nothing worn"; OpenVCO skips it. *(guess: the client hides it the same way)*
* A section with **`INCLUDE`** pulls in another object ini, formatted with the values of the `INCLUDEADJ` properties, e.g.
  `[head] INCLUDEADJ = Face, INCLUDE = resource\ini\objects\%d.ini` or
  `[RightWeapon] INCLUDEADJ = ArmToxicLevel,RightHand, INCLUDE = resource\ini\objects\weapon\%d\%d.ini, POINT = s_weapon`.
  * When the last value (the item id) is 0, or a property is not set on the entity, the slot is empty.
  * The include's `POINT` is inherited by included parts that have no `POINT` of their own (weapons and hats attach at
    `s_weapon`, `s_weapon2`, `s_cap`).
  * Includes under `ini\objects\effect\` (HealCondition, ToxicCondition, FightStrategy ...) and `SubModel = zt.ini` are status
    effect sprites, not body geometry. OpenVCO skips them for now.

## 3. Players: assembled from appearance properties

The server sends these public properties for every player (and the character list carries the same values per slot,
`CharacterSlotInfo`): `Model` (role), `Face`, `BodyType`, `Hair`, `HairColor`, `TexColor`, `Hat`, `CapColor`,
`LeftHand`, `RightHand` (and `ArmToxicLevel`). Equipment changes them: a worn coat replaces `BodyType`/`TexColor`, a hat sets
`Hat`/`CapColor`, and weapons set `LeftHand`/`RightHand` (server: `WornLook`).

`3001001.ini` (male; 3001002 uses `woman`) resolves to:

| part | from | GM | kind | textures |
|---|---|---|---|---|
| skeleton carrier | global, `ANIMATION = mainman`, `BONE = man` | `object/actor/main/man.GM` | skinned, hidden | |
| face + hair | `[head]` -> `<Face>.ini` global, `MDADJUST = Hair` | `object/actor/head/<Hair>/<Face>.GM` | skinned (neck/head bones) | `head/<HairColor>/` |
| head | `<Face>.ini [HeadT]` | `object/actor/head/<Hair>/<Face>15.GM` | rigid at `POINT = <Face>15` | `head/<HairColor>/` |
| clothes body (with hands, legs, feet) | `[body]` -> `<BodyType>.ini` | `object/actor/body/<BodyType>.GM` | skinned | `body/<TexColor>/`, `hand/` |
| hat | `[cap]` -> `hat/<Hat>.ini` | per hat | rigid at `s_cap` | |
| weapons | `[LeftWeapon]`/`[RightWeapon]` -> `weapon/<ArmToxicLevel>/<id>.ini` | per weapon | rigid at `s_weapon2`/`s_weapon` | |

The skeleton is `man.AN` (26 bones, 18,760 frames at 15 fps) with `man.BON`, clips from `mainman.ani`.
NPC people use the same `man.AN` (or `fatman`, `poet` ... .ani over it) with their own per-model .BON.

## 4. Attaching parts

* **Skinned (7)**: vertex buffer type 4/5; bone A (byte 0) with `weight`, bone B (byte 1) with `1 - weight`, indices into
  the actor skeleton. Vertices are in the bind pose (frame 0 of the .an, root at its BON offset), so
  `skin = inverse(bindWorld[b]) * world(b, t)` (formats.md). In Unity: `mesh.bindposes[b]` = transpose of
  `Skeleton.InverseBind[b]` (row-vector D3D -> column-vector Unity; same handedness, no mirroring).
* **Rigid (8)**: `POINT` names a label on another part of the same actor:
  * heads: the face GM carries a label `RigidBone/<Face>15` (bone 15 = Bip01 Head, identity matrix). NPC bodies carry
    `RigidBone/<id>15` for their head, creatures `RigidBone/<id>12` and similar.
  * sockets: `s_cap`, `s_weapon`, `s_weapon2`, `s_body`, ... on the hidden carrier / body GM.
  The label matrix is in bind-pose model space and its bone index says which bone the part follows. The part's vertices are
  moved by the label matrix and then follow that bone like a skinned vertex with weight 1:
  `v * label.Matrix * inverse(bindWorld[bone]) * world(bone, t)`. For `RigidBone` labels the matrix is identity and the head
  GM is already authored in model space (its bounding box sits at head height).
* When a label is missing, OpenVCO attaches the part to the root bone (3 data bugs over all actors, below).

## 5. Animation

* Clip names in the .ani files: `standing0` (idle), `walking0`, `running0`, `bwalking0`, `turning0_l/_r`, `attacking0`,
  `attack0_1..`, `wound0`, `death0`, `die0`, `talking0_n`, emotes (`wave0_1`, `salute0` ...), and character-select clips in
  mainman/mainwoman.ani (`beginning0_1`, `beselect0_1`, `beingselect0_1`, `unselect0_1`). Creatures share the core names
  (crab.ani: walking0, running0, standing0, injured0, wound0, dodge0, ward0, die0, death0, attacking0, attack0_1, turning0_l/r).
* Movement clips are in place: the root track does not travel (walking0: root x/z constant over the clip), so position comes
  from the server's movement and needs no root-motion removal.
* The placement message's `Action` is 14 for running and 12 for walking (0 when idle or sailing). OpenVCO plays running0 /
  walking0 while the entity is moving and standing0 otherwise, cross-fading over 0.2 s.
* Heading on the wire is in tenths of a degree, 0 = +Z, clockwise towards +X (`atan2(dx, dz)`). Unity yaw = heading / 10.
  Models face +Z in model space (toe and face labels have positive z).

## 6. Survey (ActorTests.EveryActorResolvesConsistently, 2026-12-04)

Over every `ini/objects/3xxxxxx.ini` with a skeleton, resolved with a default player appearance:
645 actors, 711 drawn skinned parts, 539 drawn rigid parts. Every skeleton loads, and every skinned part's bone indices fit
its skeleton. 3 rigid parts name a label that no part has (data bugs): 3205096 (`320509633`), 3205168 (`320516812`),
3324109 (`324109_t01`).

## 7. Client 0.70

- 0.70 has 3,943 object INIs (1.21: 3,192). By family, creatures (33xxxxx) grow 149 -> 217, bodies/garments (34) 267 ->
  403, heads (31) 28 -> 36 and ships (20) 52 -> 62. There are also new families 35xxxxx (10), 10xxxxx (5) and
  70xxxxx (3). `EveryActorResolvesConsistently` passes on 0.70 too (`Client070Tests`).
- Object INIs whose BON is missing: 4. Object INIs whose .ani is missing: 758 (`object skeleton pairs` in the survey).
  These are the same kinds of gaps as in 1.21.
- **Second action set**: `resource/animation_new/{man.an, woman.an, mainman.ani, mainwoman.ani}` (2009). It has the
  same bones as `animation/man.AN` and is shorter (293 clips vs 768 in `mainman.ani`). `Animation.dll` uses it when
  `system_set.ini [game] OldAction = 0` (the shipped value is 1). `ActorResolver` resolves .ani/.an through
  `ResourceLocator.FindAnimation`. With `NewActions = true` the player skeleton comes from animation_new, while the
  BON stays in `animation/`.
- See [client-070-diff.md](client-070-diff.md) for the new creatures and ships.

## 8. Who is female

The player main models 3001001 (man rig) and 3001002 (woman rig) are used in both skin groups (creation.json, scenes/Login.ini
Role0-3). The sex is in the appearance:

* `Face` even = female head (3101002, 3102002, ...), odd = male head;
* without a Face, `BodyType` even = female garment (items carry `WearModel` odd / `WearModelF` even, e.g. 3402033 /
  3402034 officer uniform, 3402057 / 3402058 Royal Knight armour, 3402063 / 3402064 Ares armour).

The European Casual Dress items IDName00000643 and IDName00000644 use the matched 0.70 vest and tunic
models 3401017 and 3401018 [visual estimate]. The original inventory names and body meshes survive,
but the original server assignment is unverified. Removing either garment restores the creation outfit.

`CharacterSex` (VoyageCentury.Core/Data) applies these rules on the server and repairs rig / base body to match the head.
(A bust-size mesh morph existed until 2026-12-08 and was removed: alternative female models are to be separate drop-in packs.)

## 9. Character packs (alternative player models)

Alternative player models are separate downloads, never part of the game or of this repo: a pack is a folder
`<game>/Models/<pack>/` (or under the client's `CharacterPacksPath` in openvco.json) with `model.json`, a rigged
glTF-Binary model and fits of the stock outfits. Nothing about a particular pack is in code; the client lists what is installed.

- **Server**: `CharacterRecord.CharModel` holds the pack id ("" = the native look), sent as the public String property
  `CharModel` (appended to properties.json; clients without the pack ignore it). `/charmodel <id>|original` sets it; the
  OpenVCO client sends it on entering the world for the pack chosen at character creation. Bots: emulator.json
  `CharacterModels.Bots` (allow-list of pack ids, default empty) and `CharacterModels.BotShare` (share of new female bots that
  wear one, default 0.5), drawn once at bot creation (CharacterModels.ForBot).
- **Client** (OpenVCO2007Client `CharacterPacks`, `PackAvatar`): the native actor is built as usual (skeleton, animation,
  hat, weapons); the pack model replaces head, hair and body and follows the native skeleton (PlayerRigRetarget); the worn garment
  is the pack's FIT1 fit of the stock part (sha256 of the stock model file in the header: fits are valid only for the game data
  they were made from), the body under the cloth is cut by the outfit's EXP1 exposure data. No fit for the worn garment, a rig of
  the other sex, a missing pack or the avatar cap (`MaxPackAvatars`) = the native look.
- **model.json**: `format`, `id` (1-32 of a-z 0-9 - _), `name`, `sex`, `model`, `scale`, `outfitSkinGain` [r,g,b],
  `slotJoints` (the 26 joints FIT1 bone indices 0..25 bind to), `costumeJoints` (extra joints file), `bodyMeshes` /
  `exposureMeshes` (renderer name regexes), `locks` (creation rows the model brings: face, hairColor, hair), `dressedSkin`.
  Folders: `Outfits/<outfit>/<part>.bytes` + `Exposed.bytes`, `SkinMasks/<outfit>-<texture>.png`, `SkinTones/<texture>.png`.

## 10. Our own item, ship and prop models

Models made for OpenVCO have ids no 0.70 file uses: weapons 4900001-4949999, hats 4950001-4989999, props
4990001-4994999, bodies 3490001-3499999 (odd male, even female), ships 2019001-2019999, sail cloths (`S/SailTex`) 2990001-2990999. The format, the folders and the
check tool are described in the client repo, docs/item-models.md. For the server:

- **Data and saves hold the real id**, in the same fields as a 0.70 id (`WearModel`, `WearModelF`, `Model` ...).
- **Who gets it.** The OpenVCO client sets the last byte of the login tail to 1 (docs/protocol.md, offset 0x46;
  `ClientPackets.DrawsItemModels`). Every other session (the original 0.70 and 1.21 clients, OpenVCO clients from before
  this) is sent the 0.70 model each one stands in for. `ClientSession.Send` does it for each receiver as the last step
  (`ItemModelFallbacks`): object creation, the property messages (own, object, scene, view) and the character list. A
  replaced body or hat goes out undyed, since the dye numbers count our own variants.
- **The table** is data/game/item-models.json, `{"4900001": 4000209}`. It is the client's
  StreamingAssets/ItemModels/fallbacks.json, written by `ItemModelCheck package` from each model's
  `fallback_070_model`: copy it here whenever models are added. An id that is missing gets a plain model of its kind (sword
  4000039, hat 4000192, starter clothes 3401001 / 3401002, training post 4000254, starter ship 2011001), so an old client
  never receives an id it cannot open.
- **Colours of a weapon.** Weapons have no colour property on the wire, so the variant is part of the id: 4900009 is colour 0,
  4910009 colour 1 (textures/4900009_c1.png) up to 4940009. A model itself takes an id of 4900001-4909999.
  `ItemModelFallbacks.ModelOf` / `WeaponColour` convert; the table and the client look up the plain id.
- **Carried things** (parasols, 4995001-4995999): `RightHand` of an NPC, `ActionSet` 0, colours 1 and 2 as 4996001 and 4997001
  (`ItemModelFallbacks.CarriedColour`). 0.70 has nothing like them, so other clients are sent 0, an empty hand.
- **Pack animals** (4998001-4998999) belong to the client alone: the server sends the animal and its packs by key, never a model.
  Packs are 4998FPG (F 1 donkey and mule, 2 horse; P place 1-3; G grade 1-4), coats 4998191 donkey, 4998192 mule and
  4998193 pack horse.
- **Which article wears which model** is data/game/item-looks.json: article key -> `Model` (`ModelF` for a female cut),
  `Color`. It is read last, over the generated data and the audit table, and changes nothing but the look
  (`ItemLooks`, `OwnModelLookTests`). The 21 weapons, the 20 hats (a man's cut, a woman's: id + 500)
  and the 25 outfits (woman's: id + 1) are there. To add one: `ItemModelCheck package`, copy fallbacks.json here, add its line. Ships are placed by ship-looks.json (docs/sea-combat.md 4e), notice boards by `BountyBoards.ModelOf`.
- **Icons.** The server keeps sending the 0.70 `Photo`. The OpenVCO client shows a picture of our model instead when it has one
  (client docs/item-models.md, "Icons"): run its tools/item-icons after a change here.
- A client that draws them but lacks one model (or has a damaged file) falls back by itself.
- Known limit: a dye number sent in a message of its own, without the garment, is passed on as it is.

## 11. Our own rooms

Halls and dungeons made for OpenVCO: scene ids 1990001-1998999, no 0.70 scene has one. The 3D artist's folder (shell, pieces,
places.json) is only for the client (its docs/item-models.md, "Rooms"). The server reads one small text file for each room,
`data/game/rooms/<name>.room`, which the client's check tool makes (`ItemModelCheck room <folder> --out <name>.room`):
walk triangles, solid parts, blocking boxes, places, states, triggers, enemies (`OpenVCO.Formats/Scenes/RoomFile.cs`; the
format is our own, so nothing of the GPL client is needed here). `World.RoomsFolder` in emulator.json adds a second folder for
rooms being tested. In the game data: `eic-london` (1990001, the East India House in London), `astrolabe-lisbon` (1990002, the Astrolabe
Society's house in Lisbon), `blackpennant-genoa` (1990003, the House of the Black Pennant in Genoa) and `hulk` (1990011, the
powder hulk Two Sisters off Genoa). Their doors lead in from their cities. The grey test rooms are in
tests/OpenVCO.Integration.Tests/TestRooms.

- **rooms.json** beside them hangs the rooms in the world: `Room`, `Name` (English), `Door` (a scene link: `Scene`, `X`, `Y`,
  `Z`, `Model`; without it the room is reached from a story only), `Outside` (where one comes out, else the door), `Exits` (by
  place name, `exit_back`), `MinLevel`, `TeamMax` (5), `EmptyMinutes` (10), `Monsters` (enemy id -> the name of a monster that
  stands elsewhere in the world, or "" when nobody is to stand there; "?" in the .room file is no monster), `Finds` (trigger id -> `Silver`, `Items`, `Text`; each player once).
- **What follows a story** (rooms.json): `Follows` ties a `story` state to a captain's quests: `"names": ["q9620102"]` shows value 1 once
  that quest is done, and a list shows the furthest condition that holds. It is looked at on entering and at each hand-in, so nothing
  is saved for it. `Kinds` are a room's own monsters, looked up before the world's. A find with `When` is given only while all its
  conditions hold, and again to a captain who no longer has the article.
- **Walking.** NavGrid makes 0.5 m cells from the walk triangles, one grid for each set of standing blocks: opening a gate
  changes the grid and everybody under way is routed again. Ways must be 1.3 m wide or more.
- **Kinds.** A `hall` is one shared place. A `dungeon` and a `scene` are private copies for a party or a single player, without
  a time limit, forgotten ten minutes after the last one left. Enemies in them do not come back while the copy lives; one with a `sight` notices players only that far, within its `view`
  and with nothing in between, and starts no fight while its `calm` holds. Who logs
  in again stands outside the door of a dungeon, but where he was in a hall.
- **States** (`RoomDirectory`) belong to the copy or to a player (`CharacterRecord.RoomStates`, saved). They change by triggers
  (used, entered, enemies beaten) and by the server's own code (`Set`, `SetStory`). The client gets the values that hold for
  this player as table 44 `Room_States` (docs/protocol.md) and shows pieces and lights by them.
- **Clicks.** The client sends `/room use <trigger>`. The server decides: it checks the state, walks him there and only then acts.
- **Who may enter.** The login byte "opens rooms" (docs/protocol.md, offset 0x46). For every other client the door stays shut,
  it says so, and the doorkeeper NPC (`NpcDefinition.Doorkeeper`) is sent to those clients only. A character saved in a room
  who comes back with such a client stands outside the door. A client that can open rooms but finds its files missing or
  damaged sends `/room out` within a minute of coming in and is treated the same until its next login.

## 12. Our own camps on 0.70 maps

Tents, a fire, a banner, people and things to click at a spot of an existing map. A camp is a `.room` file like a room, kind `camp`,
number 1997001-1997999 (tests from 1997900), with a line `map <scene> <x> <z> <radius>` and everything in that map's coordinates;
`ItemModelCheck room <folder> --out <name>.room` makes it. rooms.json holds its `Room`, `Name`, `Finds` and `People`. In the
game are 1997001 (outside Istanbul), 1997002 (Alexandria) and 1997003 (Corsica), for the companies' stories; three grey ones are in tests/OpenVCO.Integration.Tests/TestRooms (`CampTests`).

- **Ground.** What of a camp stands in the way never comes or goes, so `NavGridCache.Get` cuts it out of the map's walk grid once
  (`Camps.Close`, `NavGrid.WithSmallThings`). Players, bots and monsters all go by that grid. The grid keeps its cells (1 m, 2.3 m in
  Alexandria's suburb); round the camp they are cut into cells of half a metre or less, which walking, lines of sight and way finding
  use. `camps: false` gives the map as it was, for clients that do not show camps.
- **Bots** do not choose places to stand inside a camp's circle (`Camps.Inside`). **Monsters** walk round it; the server warns in the
  log when one that wanders or attacks reaches the circle, since a camp should be out of their way.
- **People** (`People` in rooms.json, for rooms too): `Place`, `Model`, `Name`, `Greeting`, and `When` ("loads=1|2"): the states in which
  a player finds him there. They are ordinary NPCs with numbers from 897000, or give `Id` when quests name him.
- **States.** The client gets, in the same table `Room_States`, a row `<camp>` = "here" and rows `<camp>/<state>`; it shows only camps
  so named. Clicks come as `/room use <camp>/<trigger>`. A story is each player's own, other states are the map's.
- A client that says nothing of rooms at login (an older version) sees the people and walks through the rest. One whose files are
  damaged sends `/room nocamps` and is treated the same until its next login.
- `/roomstate <name> <value>` (GM) sets a state of the room or camp one is at; without words it lists them.

## 13. Discovery pictures as item pictures

The bag shows a discovered animal, plant, shell, treasure, relic or sight with the 64 x 64 picture the 0.70 discovery catalogue
names for it (`image` in ini/window/finding_*.ini, TEXTURES/interface/finding/<number>.bmp.tx; 1,035 articles). The content
generator only stores the number (231000 to 235999) as the article's Photo (Generator.DiscoveryPictures070.cs); the client
reads the picture from the player's own install when a window first shows it (`FindingCatalog.Thumbnail`). No picture is in git.

- An article with a picture of its own keeps it; only the shared book (140803) and basket (170116) are replaced. Olives keep the basket.
- A picture the install lacks: the entry's large picture or stand-in, else the shared book or basket again, with one line in the log.
- Each picture is loaded once and takes 16 KB; all of them together would take about 17 MB.
- Articles saved with the shared number show the new one (`ClientSession.PictureOf`).

## Open points

* The exact client code path for INCLUDE/MDADJUST was not traced in Ghidra; the rules are data-derived.
* Ships: `MODELTYPE 2` mast/sail parts with `S/...` adjust properties (`S/Level`, `S/MastFront`) are not resolved yet (milestone 5).
* `TECHNIC` -> render state mapping (transparency, additive effects), and the status-effect includes.
* Character-select clips (`beselect0_1` ...) and per-action clips (attack, death, talk) are not driven yet.
