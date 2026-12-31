# City life: townsfolk, taverns and seats

OpenVCO addition. Nothing on this page is in 0.70. The only ambient walkers in 0.70 are the login harbour's
`1001000.ini` `[NPCn]` sections (MODELID, LOC, YANG, ACTIONS, WALKPATH). No world scene has such sections.
Cities, docks and taverns in 0.70 held only the service NPCs and the players. The original game has none of the
following: the crowd, the townsfolk's lines, seats on furniture and bots visiting taverns.

## What there is

- **Townsfolk.** Cities, working docks and taverns get a crowd. The server checks the
  generated scene kind and the tavern name before falling back to the scene number
  and Tavern Keeper marks. This covers the Pacific supply ports and the Las Palmas
  room that lacks a keeper. Patrons also gather around outdoor keepers.
  Athens City has a daytime budget of ten ambient people, including up to two
  carriers. This leaves service NPCs and connected players alone.
- **Lines.** Click a townsperson and they turn to you with a short speech bubble, styled like the NPC and player
  bubbles. There is no dialogue window. A line is one of:
  - gossip about real bots, from their histories, and about players online (ships sunk, discoveries);
  - the player's own deeds;
  - trades in this port in the last 3 days;
  - culture lines, dock or tavern talk, night talk, and what only drunks, children, the night watch or people in the rain say.

  Each townsperson has a 6 s cooldown, and lines do not repeat until all of their kind have been said. Townsfolk talking
  in a circle are overheard now and then. The tavern singer sings a line every 16-26 s.
- **Seats.** Chairs, benches and stools are read from the scene geometry. Click a free seat, marked by the game's own "use" hand:
  the player walks to it, sits down facing its way and stands up again when he moves. Players, bots and townsfolk use
  the same seats, one sitter per seat. When a player or bot takes a seat, a townsperson sitting there gets up.
- **Seats out of doors.** Most cities and ports have 4-20 places on benches, stools, stumps, crates and barrels. About one
  townsperson in six sits there for one to four minutes, more in the evening, hardly any in the rain.
- **Ledges and pier edges.** By day and in dry weather people and children also sit on the edge of a quay or terrace with the
  legs hanging, or on a low wall. Players can too.
- **Parasols.** Some well-dressed women carry one by day, another kind in each culture.
- **Beggars, monks and worshippers.** Beggars at the roadside, monks on their way or meditating, people praying in churches, a mosque,
  temple courts: other people in each culture.
- **Strays.** One to three dogs and cats in a city or port, none in some. A click makes one answer.
- **Day and night.** The streets empty in the evening: people walk home through the gates and doors or to the tavern. At
  night the watch, a drunk or two and the cats are left.
- **Porters.** City porters without a load go home at night; the quay keeps one or two.
- **Nobody pops in.** Newcomers walk in through a door or appear only where the camera does not look, merchants and
  shipwrights included; people leave through doors.
- **Rain.** People hurry under a roof and wait there. Vendors, porters and the watch stay.
- **Frame time.** Istanbul City at noon, 1600x900 in the editor (2026-12-23): 5.1-5.4 ms before this change, 4.9-5.3 ms
  with it, 4.4-4.9 ms with the crowd off. The crowd is client-side; the server sends nothing per person.
- **Children, pigeons, gulls and hens.** Two or three children at play by day, pigeons in cities, gulls at docks, hens in
  small ports.
- **Bots in taverns.** Full bots spend an evening at the tavern table. They walk there, sit next to other bots and tell
  one another what they actually did (`GroupTalk`: their diary and abstract history). The other bots answer.
  There are at most 2-5 bots per tavern.

## Client or server

The crowd is a client-side cosmetic simulation, like the login harbour. Each client draws its own, and two players need
not see the same townsfolk. The server carries no load for them: no entities, no packets per townsperson.
What must be shared or real comes from the server:

| Command | Reply | What |
|---|---|---|
| `TownLife Gossip` | `TownGossip <culture> <place> <count> (<kind> <tok line>)...` | lines (`Population/TownLife.cs`, `data/game/town-chatter.json`) |
| `TownLife Seats` | `TownSeats <scene> <count> (<x> <y> <z> <heading> <kind> <standX> <standZ> <held>)...` | seats and who holds them (`Sessions/SeatBoard.cs`) |
| `TownLife Outdoor` | `TownOutdoor <scene> <count> (<index>)...` | which of those seats a loitering bot may use: the ones seats.json lists, not the finder's guesses |
| `TownLife Props` | `TownProps <scene> <count> (<prop> <x> <y> <z> <heading>)...` | the benches, stools and crates put down out of doors, for the client to draw |
| `TownLife Devout` | `TownDevout <scene> <people> (<kind> <model> <dye> <size> <legs> <hands> <lift> <props> <speech> <x> <y> <z> <heading>)... <lines> (<speech> <plea> <tok line>)...` | beggars, monks, worshippers and their words (`Population/TownDevout.cs`, `data/game/devout.json`); `-` = none, props with commas, a walking monk has legs `-` and no place; `carpet` with the variant as model is followed by its three `smoker`s |
| `TownLife Voices` | `TownVoices <scene> <tongue or -> <count> (<npc> <tongue> <seller 0 or 1>)...`: who greets in recorded words (docs/voices.md) |
| `TownLife Sit <i>` | (placement + 401 / 105) or a system message | sit on seat i (`ClientSession.Seats.cs`). AskSit again stands up. |

Place is one of `city`, `dock`, `suburb`, `tavern`, `interior` or `sea`. Culture is the key of
`town-chatter.json` `Cities`: north, atlantic, mediterranean, ottoman, maghreb, africa, arabia, india, southeast,
china, korea or japan.

## Models (original 0.70, loaded at runtime)

The models are `objects/32xxxxx` NPC actors chosen by eye from their textures. No armour, monsters, named quest
figures or head-only meshes are used. The tables are in `Assets/OpenVCO/Runtime/World/Town/TownCultures.cs`.

| Range | Culture | Used for |
|---|---|---|
| 3201xxx | European | townsmen, women, sailors and porters (3201077-084), gentry, guards (by city, "Watch" below), children (3201009/010/057-061) |
| 3202xxx | Levant, Ottoman, Arab, Persian | turbaned men, veiled women, dancers (3202019, 3202037), guards (3202010) |
| 3203xxx | Sub-Saharan Africa | men, women, child |
| 3205xxx + 3206xxx / 3207xxx | India, South-East Asia, China, Korea, Japan | 3206 and 3207 are the 3205 meshes in other clothes (texture sets misc\1, misc\2) |

Asian groups are guesses from the costumes. Japanese: 3205035-039, 043, 044, with the woman 3205031. Korean:
3205017, 027-029. Chinese: 3205002, 018, 020, 022-025. Indian: 3205001, 005, 007, 008, 011-013. Porters in African
and Indian ports: 3205009/010/014-016.

## Animations

The base clips come from each model's own .ani files, mostly ActGroup.ini set 0.
After the base animation, the client adjusts arms, posture and hand props. A rig without
the necessary joint chain keeps its base animation.

| Use | Clips |
|---|---|
| walking, running (children) | walking0, running0. The clip speed follows the pace: 1.4 m/s walk, 3.2 m/s run. |
| talking in a circle | talking0, talking0_1 to talking0_6 for the speaker. Listeners: nod0, shrug0, hehe0, think0, shakehead0. |
| pauses | standing0, lookaround0 and short glances, yawns or snacks |
| porters | pickup0 (lift and set down) at the scene's goods piles; walking0 to and from the city exit |
| shipwrights | standing0, with arms guided to a hammer or saw at a fixed workstation |
| stall keepers | akimbo0, comeon, indicate0_f, wave0 |
| guards | patrol to distinct watch posts and stand watch |
| tavern | hand-to-mouth sip, hehe0, furniture and floor poses, regional eight-count steps (dancers), talking + comeon/wave0 (singer), pickup0/clean0_1 (barmaid) |

### Sitting

`TownDance.cs` uses each tavern's culture to select a routine. Thirteen original
figures cover the twelve named regions and the island fallback. A shared clock
keeps the steps in time. Planted feet, knee bend, hip travel, a counter-turn of
the shoulders and wrist paths vary with the figure. Talking interrupts a dancer.
On models without weapon attachments, both arm chains must match the civilian
skeleton before the pose can take over.

A scan of all 1,021 files in `resource/animation` (hips height of every clip against `standing0`) found one upright
seated clip on the player skeletons: **`sitting7`** of `man.an` / `woman.an`, frames 10472-10579 / 8358-8478. ActionSet 7
of `mainman.ani`, `mainwoman.ani` and every NPC .ani on those rigs is seated throughout (hips 0.67 m, thighs level, knees
bent, feet on the floor, back upright, a slow idle). `sitting0`, the AskSit pose, is a floor pose on every rig: hips
0.12 m, one leg out, one knee up. No other 0.70 clip sits on a chair.

- Players, bots and residents share the chair motion in `TownSeating.cs`. On receipt
  of 401 the actor turns from the approach and lowers the hips. The 105 hold keeps
  the pose. 402 or movement starts the rise. Seat claims and recovery stay on the
  server. The client blends `standing0` with `sitting7` after animation.
- On benches the client chooses a walkable side, favouring the end with no neighbour.
  The feet step in sequence, the hips land to one side and the person shifts weight
  to scoot into place. A bench against a table has a different approach from the
  aisle. `FitFurniture` measures projections such as the lower step
  on the stone bench near the Athens shipyard. The knee and ankle targets allow
  clearance for that edge. Sitting takes 1.76 seconds. Standing takes 1.54 seconds.
  The sitter plants both boots, braces with the hands, shifts weight forward and
  steps clear of the end. The server holds the first walking leg until that step
  finishes. A new destination replaces the old one during the wait. Changing
  scenes or sitting again invalidates the pending walk.
- Floor places (Edo): `sitdown0` into `sitting0`, the 0.70 floor pose.
- **Hips onto the seat.** The rig's hips (bone 0) are measured in the sitting pose, and the model is placed so they land at
  the seat point plus `SeatFit[kind]` (forward, up). The defaults are bench and chair (-0.04, 0.10), stool (0, 0.10) and
  floor (0.04, 0.08). The original clip assumes a 0.57 m seat.

Screenshots: `audit-shots/city-life/sit-pose/`. `before-male-bench-floor-emote.png` is the old AskSit pose on a bench.
`after-male-bench-front.png` and `after-male-bench-side.png` show `sitting7`. Women use the same clip of `woman.an` (the
seated drinkers in the Istanbul shots).

### Props

Two original object models, loaded at runtime:

| Model | 0.70 label | Use |
|---|---|---|
| `objects/4000219` | 酒瓶 "wine bottle" | The grip and neck follow a sip, with head tilt and a return to rest. |
| `objects/4000299` | 货物 "goods", a roped bale; in 0.70 it floats tumbling in the sea as a cargo drop | Porters carry it in front of the body in both hands (see Porters below). The model is squared up from its own face normals and scaled to `CrateSize` (0.38 m). |

The search covered every `objects/*.ini` label (GBK names): 木桶, 酒桶, 箱, 杯, 瓶, 袋, 货, 罐, 坛 and others. It also covered
the strings of every object model name. Nothing else is a barrel, mug, tankard or sack: 宝箱 is a treasure chest, and
"Goods in Wreck" (4000198) is a 6 x 8 m floating wreck. Barrels in the scenes are baked into the scene meshes.

### Porters

Porters in cities and on the docks carry the 0.70 goods bale (`objects/4000299`) in front of the body with both hands. Before rc8
they wore it on the head. `TownLife.Carry` runs after the animator (`TownLifeLate`, execution order 100):

- The arms are reset to the standing0 pose, so they don't swing with the walk. Then a two-bone IK (with an elbow pole)
  brings each hand to the side of the load.
- The fingers are aimed along the load and the palm is turned to face it. The palm axis is found per hand from the
  standing pose (palms face the thighs). Over the first three carried frames the skinned hand is baked and its distance
  to the load box measured; the palm depth is then adjusted to 2 mm contact. Measured on male 3201081, female 3201004
  and Edo 3205009: 0.002 m on both hands over the whole walk cycle and at idle (QA `gap`).
- The load hangs from the shoulders bone, so it bobs with the walk. A bale needs a slight lean. For a cask
  the pelvis and spine share about 22 degrees of forward lean. The head lifts
  and the legs keep the walking clip.

The client measures vertical wall and pier faces in the scene meshes. It chooses
a nearby face at floor height and runs both rows of each stack parallel to it.
The grid axis is the fallback on open ground. Each storage position and its
porter approach must clear the height and walkability checks. Individual boxes,
bales and barrels keep the same orientation as the row.

The scene meshes still identify existing cargo by their texture names. The client
looks for two separate, reachable strips near these props or the Docker. Inland,
the warehouse or trader is the first choice, to keep loads away from shop counters.
`GateRoutes.cs` floods the walk grid from the city exit on a worker thread. This also
provides a route for long journeys that exceed the normal search budget.

`TownCargo.cs` makes 16 loads once per visit. Eight wait at arrivals, two at dispatch
and six in the city warehouse. Each carrier reserves one spot. At arrivals a porter
squats, picks up the actual load, and delivers it through the gate. The original bale
is held out front. A cask goes over the shoulder and rests against the back. A porter
leaving the city carries a warehouse load and sets it down at dispatch. A return trip
starts at arrivals. To represent the next ship, exports can replenish empty import
spots after 45 seconds with both positions off camera. While visible, an exhausted
pile stays exhausted. There is no player inventory, item creation on pickup, or
collision with the player. In small ports with no town exit, workers shuttle loads
between two stacks. When all the loads have arrived and no one is carrying one,
the two stacks swap roles.

### Dock occupations

`TownTrades.cs` assigns a saw or hammer to a job. In Athens a worker strikes the
existing ship frame beside the palms. Other yards have a trestle with an upright
rib. Each hammer worker sets a fixed nail at eye height, steadies the timber below
it and swings through the elbow and wrist. The saw travels through the same kerf
in a horizontal plank while the free hand braces it. On docks with a fishing spot
the angler carries a pole on one shoulder and moves both hands onto the grip for
fishing. The angler walks home or rests ashore if the port has no gate.

### Meals, books and service NPCs

`TownHands.cs` measures grip and face positions in the bind pose, including
models with separate beard or scarf meshes. The hands follow the work or meal
motion. After solving the arms, each tool follows the actual hand.

`TownProps.cs` and `TownTableware.cs` build shared meshes for dishes, tools
and cargo. `TownMaterials.cs` reads wood, iron, cloth and other surfaces from
the local 0.70 install and combines them with an original food texture sheet
(`Resources/TavernSurfaces.png`, made with ImageGen) in a single mipmapped
atlas. The props follow the same lighting changes as actors.

`TownTables.cs` checks the
table surface under the centre and rim of each plate, including low dining tables.
It skips existing tabletop clutter and leaves some places clear. The menu repeats
for each visit to the same room. Patrons favour a served place when choosing a seat.
Tavern visitors can eat fruit, meat or stew and lift a wine bottle. Seated people
can read. Bread, cheese, meat, water, glances and yawns break up long rests.
`TownActivities.cs` also poses nearby stationary service NPCs. If dialogue begins
during a gesture, the dialogue stays responsive while the speaker finishes the
motion, turns and blends into a talking take. Combat and movement take priority.

## Settled ground

Owner decision 2026-12-21 (townsfolk were seen walking among the wolves and jackals of Lemnos Isle): city life only where
people live and no monster roams.

* **Which scenes** (`Data/SettledGround.cs`, server `TownLife.PlaceOf`): a city- or dock-numbered scene is a settled town only
  when the scene list calls it a city or dock (not an island, a suburb, a bandit camp or a beach) and at least 3 NPCs stand
  outside every monster zone. Otherwise the server answers the place "wild" and the client draws no townsfolk there (and drops
  any it drew before the answer). With the 2026-12-21 data: 116 town scenes keep their townsfolk; 27 city- or dock-numbered
  scenes are wild, among them Lemnos Isle, Sardinia, Thassos, Cyprus, Madagascar, Taiwan, the Corsica and Crete Bandit Camps
  and their docks, the Sicily, Mallorca, Faial and Santa Maria beaches, Hurricane Island Beach and the colonies' first stage.
* **Monster zones** (`Data/MonsterZones.cs`): every land monster's spawn point (the BBO spawn regions of 2e75c3d/2b65560 are
  scattered into single spawn points, so each is covered) with its wander beat (`WanderRadius`, else
  `MonsterWanderRadius` 7 m; peaceful suburb animals `SuburbAnimalWanderRadius` 12 m) + `AggroRadius` (10 m) + 5 m; guards, deck actors and summoned adds are left out. In a settled
  town that has monsters (the crabs on the Athens Port beach, Beirut and Alexander Port, the colonies'
  second stage) the client asks "TownLife Zones" and gets "TownZones <scene> <count> (<x> <z> <radius>)...": no townsfolk spawn,
  stop or route inside a zone (`OpenSpot`, `Near`, `Spawn`, `Plan` in the client's TownLife).
* **Guard patrols** follow the same rule: only in settled towns, and their loops never enter a monster zone
  (docs/research/town-guards.md "Patrols").
* **Porters** (fixed 2026-12-21: on the Istanbul Port pier they lifted a load and then stood holding it, because every
  way to the gate ran through a crab zone and `Plan` refused it): `GateRoutes` floods the walk grid round the monster
  zones, and the porters' gate is the first way into town (city exit, inland road, tavern door, then any walking exit;
  nearest first within a rank) that this flood reaches from the quay. A porter whose shortest way crosses a zone takes the
  flood's way round it. When the monsters cut the quay off from every gate, the porters shuttle loads between two stacks
  on the quay instead (no port needs it now: Istanbul Port's second crab pack stood in the one street from the pier into
  town and moved to the canal walk with the turtles, ContentGen `PackAnchors`; since 2026-12-22 Istanbul Port has no
  monsters at all, owner decision, ContentGen `MonsterFreeScenes`). A porter who still
  cannot set off for the gate puts his load on the dispatch stack after a second try; one with nothing to do and no way out
  leaves when out of view. Test: `TownCarrierRouteTests` (every Docker port has a loop clear of the zones, through a gate
  or on the quay; every port carries into town; Athens and Istanbul Port to their city gates).
* Tests: `TownLifeSettledTests` (every town's monsters inside zones of the full radius, every town keeps 3 NPCs clear, Lemnos
  is wild, Athens Port a dock; the zones the client is sent cover every monster; no patrol point within a monster's radius and
  no patrol outside a settled town).

## Walking

`TownJourneys.cs` gives each resident a short itinerary. The last six stops and
the direction of travel filter new stops. A resident may watch a stall, linger
at a guard post, stay put or finish at a door. The final doorway approach takes
control of the walker for 1.24 seconds and dissolves the whole model including its
load. Exits fade in over 1.05 seconds. The client doesn't transfer the pedestrian
into another scene. Door triggers are excluded from pedestrian avoidance.


- The scene's land grid is `SceneNavigation.ForLand`, the grid the bots use, built on a worker thread. Townsfolk never
  leave it, so they do not walk into walls or water.
- **Routes** start from a grid path (`FindPath`). Every 2.5-4.5 m a control point is pushed sideways by the walker's
  own lane (±0.6 m) plus a random wobble. A point is kept only where the ground is walkable and the line to its
  neighbours is clear. A Catmull-Rom curve is then drawn through the points. Each person has their own pace
  (1.0-1.45 m/s, gentry slower, guards 0.85-1.05, children 1.8-2.6) and their own destinations: shops, the Docker, the
  Shipyard Boss, or anywhere 8-35 m away.
- **Avoidance** is predictive. Townsfolk, players, bots and NPCs are taken with their velocity. Near a collision the
  walker steps right, or left when the other passes on its right, so two people meeting head-on miss each other. Someone
  close ahead is yielded to by slowing down. Separation keeps bodies 0.74 m apart. Standing people step aside when
  someone walks into them. A walker blocked for 3 s plans again.
- **Pauses and groups.** Walkers stop now and then to look around. About one walker in five has a companion who walks at
  their side. A companion matches the leader's speed, moves into single file through a narrow
  opening and holds that formation for another 1.15 seconds. At a stop, a companion already
  within talking distance stays put. A separated pair can continue independently. Pairs and
  threes meet in open spaces to talk for 12–32 seconds.
- **No wiggling** (`Committed`, rc8). A walker picks its passing side once per conflict and keeps it for 1.2 s after
  the conflict ends. A dodge under way keeps a wider margin (min + 0.7 m) before it lets go, so the dodge does not
  switch on and off. The dodge and the slow-down ease in and out. The heading turns at most 120 deg/s (faster when
  slow). The torso eases towards that heading over 0.18 s. Sharp turns slow the walker down to avoid circling
  the next waypoint. The walker looks ahead only as far as the walkable line of sight allows. The
  lateral dodge follows the current heading and cannot pull someone back after a turn. A porter
  closes the final gap to a reserved spot at reduced speed. A blocked walker switches to a standing
  clip. The gait follows the distance actually moved.
- The QA switch `naive 1` turns all of this off and shows the "before": straight grid paths with no lanes and no
  avoidance.

### Corners, doorways and narrow places

User report, 2026-12-17: three townsfolk piled up in the door alcove at the top of the steps by the Leveling Contest
Clerk in Athens. Four changes:

- **Destinations.** `Near` takes only open ground: 7 of 8 directions walkable and in sight at `Clearance` (1.1 m), at
  least `DoorKeepOff` (3 m) from a scene door. This rules out dead-end alcoves, the doorways of shut buildings, stair
  tops and the gaps between stalls. Taverns fall back to any spot.
- **Stuck walkers.** A walker that makes less than 0.4 m progress along the route in 2 s replans up to twice.
  A cancelled route cannot trigger its arrival action.
- **Giving way.** When two walkers meet head-on within 1.2 m, the later one (higher id) nearly stops and steps to its
  right.
- **No overlap.** After every frame, of two townsfolk standing closer than two body radii, the later one steps out.

25 walkers, before (`oldwalk 1`) and after:

| Run | Stuck events | Stuck spans of 5 s or more | Of 10 s or more | Pairs under 0.55 m |
|---|---|---|---|---|
| Athens city, 3 min, round the clerk's door | 149 -> 37 | 15 (174 s) -> 9 (59 s) | 3 (97 s) -> 0 | 0 -> 0 |
| Istanbul city, 2 min | 51 -> 21 | 2 -> 1 | 0 -> 1 | 0 -> 0 |
| Istanbul tavern, 2 min | 9 -> 11 | 0 -> 0 | 0 -> 0 | 0 -> 0 |

The Istanbul 32 s span after is a companion waiting in step with its leader, not a stuck walker. The Athens door after
the fix: `athens-clerk-doorway-AFTER.png`.

## Seats (`OpenVCO.Formats/Navigation/SeatFinder.cs`)

`SeatFinder` looks for flat, up-facing patches of scene geometry:

- welded triangles with normal.y over 0.9 and a height spread of at most 6 cm;
- a rise of 0.33-0.72 m over the floor below;
- 0.22-0.7 m deep and at most 3.2 m long;
- no stair step: there is no other step in front of it, lower than the seat and at least 8 cm above the floor.

A bench gets one seat every 0.6 m. A seat faces a table within 0.75 m if there is one, else away from a backrest, else
the walkable side. It needs a walkable stand point.

Found: Istanbul tavern 50, Genoa 88, Tourane 120, Beijing 144, Edo 1, Seoul 0. Edo and Seoul sit on the floor at low
tables. Their patrons stand at the bar, which is the place for authored seats. Athens city has 0, its dock 4.

`data/game/seats.json` (optional) adds or removes seats per scene:
`{"Scenes": {"1056004": {"NoFound": true, "Add": [{"X":..,"Y":..,"Z":..,"Heading":..,"StandX":..,"StandZ":..}], "Remove": [[x, z]]}}}`.
Use `tools/OpenVCO.Dump seats <scene>... [--surfaces]` to list what the finder sees.

A tavern is a scene named "... Tavern", or an interior with a Tavern Keeper. Istanbul 1026004 and Beijing 1058004
carry their city's name. The culture of a block the city table leaves out (Beijing 1058xxx) comes from the name of its
city scene (`10XX001`).

The server places a sitter at the seat's x, z and heading (tenths of a degree), with HP and SP recovering as with AskSit.
It holds the claim until he stands, leaves or logs off. Standing up puts him on the stand point. The client puts seated
views' hips onto the seat (see "Sitting").

- **Stand point.** A seat at a table stands up behind the bench or chair, away from the table. The test allows up to 10%
  of table seats on the table side, where nothing behind is walkable.
- **Floor places.** A low table is a flat patch at least 0.55 m on both sides, at most 1.6 m long and 0.3-0.56 m high. It
  gets places on the floor 0.42 m from each edge, one per 0.9 m of side (at most 3), facing the table. Their kind is
  `floor`. The place itself need not be walkable (tatami platforms lie off the grid), but its stand point must be.
  Places are added only when a scene has fewer than 4 other seats.
  - Edo 1056004: 11 (10 floor, 1 stool).
  - Seoul 1054004: still 0. Its walk-grid floor reads as missing under the furniture patches, and no low table was found.
- **Click-to-sit.** Clicking a seat walks the player to its stand point. Sitting starts once he has stopped within 2.2 m
  of it. The server walks in legs, so the current leg's destination is not a cancel signal; a click on the ground is. A
  seat under a scene door's wide hit area (the Istanbul tavern exit) still takes the click. Verified in play mode with a
  real Input System mouse event (town.txt `mouse`).

## Seats out of doors (`SeatProps`, `seats.json` `Props`, client `TownFurniture.cs`)

`SeatProps.All` lists 19 kinds: benches, chairs, stools, tree stumps, a log, crates, a barrel and stone blocks. Each is a
piece of a 0.70 scene model, cut out of the player's own install at runtime, so no game file is copied. The table gives the
size, the height of the seat and the places on it. The bollards of 1601024 have domed tops and are not used.

`TownSeatPlacementTests` places and checks them. `OPENVCO_WRITE_SEATS=1` writes all towns anew, a comma list of scenes only
those, `fix` only what breaks a rule (what stands well stays), `prune` takes the bad ones out and puts
nothing in their place. The pieces beside the notice boards come from
`bounty-boards.json` `Beside`, picked by hand. The test fails when a seat

- stands in or near a way: Auto Navigate from every arrival point to everybody and every exit, guard loops, carriers' ways;
- is close to people, the ground before them, doors, arrival points, gathering spots or a monster zone;
- is not level, cuts into something, leaves no room for the sitter or splits the walkable ground;
- is a stump or log on paving. The ground is judged by the texture one sees there: `SoftGround` lists the grass, earth, sand
  and snow textures of the towns, everything else counts as paving or boards;
- stands free on paving: there a seat needs a wall, fence or trunk close behind it, or a seat beside it that has one. Free
  seats on soft ground keep 2 m from every way;
- stands at a spot that a picture ruled out (`ByEye`): a door or window that is only painted on the wall, a landing.

The cursor over a seat is MOUSE.INI state 14, the reaching hand (`shiyong`, "use") of the 0.70 data that no object of the game
asks for (`VcoCursor.Use`). It shows only when a click makes the player sit: the seat is free and within 20 m, he is alive and has
no stall open. Doors keep state 5; notice boards, townsfolk and strays show state 4, the written sheet.

The seats join the scene's others in `SeatBoard`: same reservation, same click to sit, for players, bots and townsfolk. They
are no entities: they have no HP bar and the original 0.70 client does not get them.

The client draws them with the baked light of the street (`BakedPropLight`) and takes their ground out of the townsfolk's own
copy of the walk grid (`NavGrid.Without`). The player's way is unchanged. Statics: `SitDay` .17, `SitEvening` .25 (17-21 h),
`SitNight` .12, `SitRain` .05 of the crowd (the rain of docs/city-weather.md); `SitSeconds` 60-240. Guards, carriers, merchants and children do not sit. Two on
a bench turn to each other and talk. Women in hooped skirts (`Hoops`) stay standing: sitting, the skirt would rise like a tub. The feet reach in front of the piece by its depth.

### The scenes' own benches (2026-12-27)

The 0.70 scenes have few benches of their own out of doors. All 69 towns were searched for the bench, stool, chair, stump and log shapes of
`SeatProps` (same triangles, area and height), and 88 examples of the seats `SeatFinder` guesses were looked at. Kept:

| Scene | What | Places | In seats.json |
|---|---|---|---|
| 1022001 Venice City | 5 garden benches with a back | 10 | `Add` (the finder misses them) |
| 1022002 Venice Port | 3 garden benches with a back | 6 | `Add` |
| 1039002 Accra Port | the plank bench along the log house | 1 | `Real` (the finder has it) |
| 1057002 Zhigu Port | 4 benches at the tea tables | 12 | `Real` |

Left out: two more garden benches of Venice City, two of the six benches of Zhigu and the four of Beijing (no way to walk up to their
front), the stools of Accra (inside walls). Everything else the finder guesses is a railing, cart, counter, barrel, goods, a hearth
or a tree top. `Add`, `Real`, `Remove` and `NoFound` are put in by hand; the placers keep them.

Towns with the fewest places (all 69 have at least 8, from 5 to 10 pieces): Lisbon City 8, Tripoli Port 8, Algiers City 8, Muscat Port 8, Athens City 9, Madeira City 9, Dakar Dock 9, Suez Port 9, Basra Port 9, Quanzhou Port 9, Istanbul City 10, Beirut City 10, Tripoli City 10, Mogadishu Port 10, Salinas 10, Genoa City 11, Las Palmas Port 11, Nagasaki Dock 11, Colony 1 stage 2 11. No further scenery to sit on was
found in them; more seats there would be pieces of ours, written by the placer.

## Ledges and pier edges (`LedgePoses`, `seats.json` `Ledges`, client `TownLedges.cs`)

Places on the scene's own edges, nothing is added to the scene. A `PlacedLedge` is a point of the edge with the way one looks, square to it.

| Seat kind | Where | How one sits |
|---|---|---|
| `ledge-r`, `ledge-l` | quays, piers, terraces, 0.8-2.6 m above ground or up to 5 m above water | on the ground, legs over the edge; r / l is the side he turns to |
| `ledge-rc`, `ledge-lc` | the same over water, or at most 1 m above ground | children too |
| `wall-c` | walls, steps and rims 0.36-0.58 m high | feet on the ground, the movement of the stools |

**Movement.** 0.70 has no clip for it. `LedgePoses` (OpenVCO.Formats) moves the figure in its idle clip by its own limb lengths. Down,
3.7 s: two steps turning along the edge, a crouch with one hand on the knee and the other reaching back to the ground, one leg over,
the other, turn outward. Up, 3.5 s, has its own order: lean back, legs in one after the other, push off with a hand, weight over
the feet, rise, step away. Planted feet do not slide. In skirts and robes both legs go over nearly together. Each person has a tempo of his own,
children are 1.4 times as fast. Seated, children swing their legs, grown-ups seldom.
The head stays level: mostly out over the water, often to the neighbour, seldom down (`LooksAt`). Each one waits a different moment on the brink
first, so that two never sit down in step. Whoever got up walks off the edge at once. Children eat bread, never anything from a bottle.

A player gets up in at most 1.9 s; the server holds his first step that long (`LeaveSeat`). Leaving half way down goes on from the pose he is in.

**Who.** Walkers, gentry and children (`ChildSits`, at most two at a time); harbours with a place fit for them get up to two children by day. Nobody by night, in rain or with rain
half a minute away (`EdgeWeather`); who sits there gets up within 14 s.

**Placing.** `TownLedgePlacementTests` reads the edges from the visible geometry. `OPENVCO_WRITE_LEDGES=1` chooses the places of all towns
anew, a list of scenes only those; `OPENVCO_LEDGES_TO=<file>` writes elsewhere. 212 places in 57 towns, one to six per town that has fit edges, some in pairs that turn away from
each other. The test fails when a place

- is not level, not straight, lies under water or over nothing, or has the wrong height;
- has something through the legs, the sitter or the one who gets up, or a wall or hull within 6 m in front;
- has no walkable ground behind (high) or before it (low);
- is near a way, guard loop, carriers' way, docker, door, ship landing, arrival, person, board, beggar, monk or carpet;
- was ruled out by a picture (`LedgeByEye`).

## Strays (client `TownStrays.cs`)

0.70 has the later pets' models: dogs 3324128-3324139, cats 3324140-3324143. Thirteen are used, scaled to a shoulder height of
0.4-0.6 m (dogs) and 0.3 m (cats); the Chihuahuas and the poodle look too kept for the street. The rigs have a standing and a
walking clip; in the standing one many dogs and cats sit down on their haunches for a while.

An animal exists only in the client, like the townsfolk. The server has no entity for it, so no player, bot, pet, guard,
monster or area skill can target it, and there is no HP bar, loot, taming or kill credit. The original client gets nothing.

The number follows the size of the town and is the same at every visit; a third of the taverns have a cat. Cats live near
crates, seats and stalls, dogs near taverns, dockers, shops and gates, at least 12 m apart. They stroll 3-11 m, wait 9-40 s,
go round people and stay off doors, seats and monster zones. Each says something every 65-150 s when the player is within
16 m, as a bubble only. The install has no dog or cat sound, so they are silent.

## Parasols (client `TownParasols.cs`)

Our own models 4995001-4995006, three colours each, chosen by culture and dress. Without the model file the woman carries
nothing. Who: women in the fine dresses of `Ladies`, a third of them in the sun, none at night, indoors or in the rain. Only the oiled paper
umbrellas of East Asia stay up in the rain;
a town keeps at least one by day. She folds it near doors and under low
roofs and awnings (`Headroom`); folded, the canopy is furled along the shaft. In a talk with her the others stand 0.25 m further off. The right arm is posed after the clip, so it works walking, standing,
talking and sitting. Others keep 0.3 m more room.

## Day and night (client `TownDay.cs`, `TownRhythm.cs`)

One game hour is one real minute. All numbers are ours; 0.70 has no townsfolk.

| Hour | Streets (share of the day's crowd) | Taverns | Out |
|---|---|---|---|
| 9-17 | 1 | 0.6-0.95 | children 8-17:30, birds 5:45-18:45, dogs 5:30-22 |
| 19 | 0.62 | 1.2 | the watch lights its lanterns (18:45-5:30) |
| 21 | 0.34 | 1.35 | a drunk near a tavern from 20:45, two 22-3 h |
| 3 | 0.18 | 0.65 | watch, cats, drunks until 4:30 |

Every 1.5-4.5 s at most one person decides to go home. They walk to a gate or door, from 17:30 to 23 h rather a tavern's, and
go in; where none can be reached they walk out of sight. Nobody appears or disappears in view. Service NPCs, quest givers,
merchants, stalls and notice boards are not part of the crowd and stay at all hours.

**Watch.** The watchmen of the crowd wear the coat of the city's own guards: the server names the model ("TownWatch",
`TownLife.WatchOf`, docs/research/town-guards.md "Looks"). Towns without guards and without a culture (Cruz, Tortue, colonies) get the blue
coat. Seoul's pike is part of his mesh and is left out of the watchman's (`TownHandItems`). Guards of the crowd without a rifle hold a lantern in the right hand after dark (own prop, a glow, and a small point
light with the client option Lighting). A guard with a rifle has none. **Drunks** sway and weave, sing and mumble; they are
as harmless as everybody else.

**Rain** comes from `CityWeather`. A light one thins the streets to 0.6, a heavy one to 0.42. `ShelterFor` gives each person a
place of their own under a roof, arch or awning: beside a wall, off doors, seats, shops and the middle of a passage. They hurry
there, wait and go on when it ends. Strays hide, birds leave, children go under cover.

## Street lamps (`OpenVCO.Formats/Scenes/TownLamps.cs`, client `LampClock.cs`, `TownLampLights.cs`, `VcoLampGlow.shader`)

0.70 marks lamps in its scene models with labels (`group_lamp`, `group_chandelier`, `group_candle`, `group_heater`), but
`resource/ini/lights.ini` knows only `[lamp]`: every other label stayed dark. Many towns (Seville Port, Athens Port, Cruz, San
Francisco, Cape Town, Malacca ...) have lamp models without any label. `TownLamps.Find` therefore takes all four kinds of label
and adds every drawn piece with the texture, size and number of points of a known lamp body. Its table was measured on all town
scenes. In Luanda, Malacca and Zhigu the labels lie beside the lamps, so only the bodies count there.

- **When.** Each lamp has its own place in the row, from where it stands, and the row is spread evenly over dusk and dawn. They come on from 18 to 20 h, go out from 4.1 to 5.8 h,
  and burn in a thunderstorm by day, after about a minute. The times are ours.
- **What.** A glowing glass and a soft halo for every lamp (option Dynamic light effects), in one mesh and one draw call. The shader
  asks the depth buffer whether the lamp is hidden, so no halo hangs in front of a wall. Rain and mist make the halo wider and
  softer. From 140 to 260 m the glow fades out.
- **Light on ground and walls.** The ten nearest places within 55 m get a real point light without shadow. It stands a little
  below the lamp and off its wall, and fades before it moves to another lamp. Lamps on one post share one. Labelled lamps get a weaker light, because 0.70 has baked light round many of them.
- **Load.** Lamps on against off, editor, 1280x720, 23 h, means of 300 frames: Cruz (76 lamps) 5.5-5.8 against 5.1-5.3 ms, London City
  5.1-6.3 against 4.7-5.7 ms, Malacca Port 6.5-6.7 against 5.8-6.8 ms, Reykjavik City 4.8-5.4 against 5.0-5.3 ms.
- **Colours.** Glass lanterns warm yellow, Chinese red paper red-orange, Korean and Japanese paper pale gold, fire baskets orange with a
  livelier flicker, candles small.

Interiors and instances keep the lights of `lights.ini` at all hours. The chandeliers of the European and Chinese taverns have labels
that stay dark there, as in the original; only the Seoul Tavern Yard, which is out of doors, counts as a street. Ship lanterns were
not changed (they have their own night glow, `NightGlow.cs`). 0.70 has no model or scene file named as a lighthouse.

1368 lamps in 73 scenes, 181 of them lit before (2026-12-23). `TownLampTests` fails when a lamp model or label of a town has no light, or when a
count changes.

| Scene | Town | Lamps | Lit before | Lit now |
|---|---|---|---|---|
| 1001001 | Oslo City | 24 glass, 6 candle | 16 | 30 |
| 1001002 | Oslo Dock | 16 glass | 0 | 16 |
| 1003001 | Hamburg City | 20 glass, 3 candle | 7 | 23 |
| 1003002 | Hamburg Dock | 16 glass | 0 | 16 |
| 1004001 | Reykjavik City | 52 glass | 0 | 52 |
| 1004002 | Reykjavik Dock | 21 glass | 0 | 21 |
| 1007001 | London City | 34 glass | 0 | 34 |
| 1007002 | London Dock | 15 glass | 0 | 15 |
| 1008001 | Amsterdam City | 9 glass | 0 | 9 |
| 1010001 | Bordeaux City | 17 glass | 0 | 17 |
| 1011001 | Lisbon City | 30 glass | 0 | 30 |
| 1011002 | Lisbon Port | 17 glass | 0 | 17 |
| 1011999 | Lisbon Suburb | 2 glass | 2 | 2 |
| 1012001 | Seville City | 57 glass | 0 | 57 |
| 1012002 | Seville Port | 14 glass | 0 | 14 |
| 1016001 | Barcelona City | 24 glass, 1 candle | 1 | 25 |
| 1016002 | Barcelona Port | 19 glass | 0 | 19 |
| 1016999 | Barcelona Suburb | 1 candle | 1 | 1 |
| 1018001 | Genoa City | 32 glass, 1 candle | 5 | 33 |
| 1018002 | Genoa Port | 10 glass | 0 | 10 |
| 1022001 | Venice City | 36 glass, 1 candle | 14 | 37 |
| 1022002 | Venice Port | 18 glass | 0 | 18 |
| 1024001 | Athens City | 30 glass | 0 | 30 |
| 1024002 | Athens Port | 10 glass | 0 | 10 |
| 1026001 | Istanbul City | 2 candle, 15 glass | 2 | 17 |
| 1026002 | Istanbul Port | 6 glass | 0 | 6 |
| 1030001 | Beirut City | 13 glass, 3 candle | 3 | 16 |
| 1030002 | Beirut Port | 6 glass, 1 candle | 1 | 7 |
| 1032001 | Alexander City | 1 candle, 12 fire basket | 13 | 13 |
| 1032002 | Alexander Port | 9 fire basket | 9 | 9 |
| 1033001 | Tripoli City | 10 glass, 3 candle | 8 | 13 |
| 1033002 | Tripoli Port | 5 glass | 0 | 5 |
| 1034001 | Algiers City | 2 candle, 21 glass | 2 | 23 |
| 1034002 | Algiers Dock | 19 glass | 0 | 19 |
| 1035001 | Stockholm City | 31 glass | 0 | 31 |
| 1035002 | Stockholm Dock | 6 glass | 0 | 6 |
| 1036001 | Madeira City | 7 glass, 3 candle | 3 | 10 |
| 1036002 | Madeira Suburb | 5 glass | 0 | 5 |
| 1037001 | Las Palmas City | 17 fire basket | 17 | 17 |
| 1038002 | Dakar Dock | 7 glass | 0 | 7 |
| 1039002 | Accra Port | 15 glass | 0 | 15 |
| 1040002 | Luanda Port | 27 glass | 0 | 27 |
| 1041002 | Cape Town Dock | 9 glass | 0 | 9 |
| 1042002 | Mozambique Port | 5 glass | 5 | 5 |
| 1043002 | Mogadishu Port | 12 glass | 0 | 12 |
| 1044002 | Aden Port | 9 fire basket | 9 | 9 |
| 1045002 | Suez Port | 10 glass | 0 | 10 |
| 1046002 | Muscat Port | 15 glass | 0 | 15 |
| 1047002 | Basra Port | 9 glass | 0 | 9 |
| 1048002 | Bombay Port | 1 glass, 12 fire basket | 0 | 13 |
| 1049002 | Sri Lanka Port | 9 fire basket, 2 glass | 0 | 11 |
| 1050002 | Malacca Port | 47 glass | 0 | 47 |
| 1051002 | Semarang Port | 5 fire basket | 5 | 5 |
| 1052002 | Tourane Port | 12 fire basket | 0 | 12 |
| 1053002 | Quanzhou Port | 9 red paper | 0 | 9 |
| 1054001 | Seoul Port | 22 pale paper, 11 glass | 33 | 33 |
| 1054007 | Seoul Tavern Yard | 10 pale paper, 4 glass | 0 | 14 |
| 1055002 | Nagasaki Dock | 28 pale paper | 0 | 28 |
| 1056002 | Edo Dock | 32 pale paper | 0 | 32 |
| 1057002 | Zhigu Port | 18 pale paper, 8 red paper | 0 | 26 |
| 1058001 | Beijing City | 25 red paper | 0 | 25 |
| 1059001 | Jejudo Village | 5 glass | 0 | 5 |
| 1060001 | Ulleung Village | 1 pale paper | 0 | 1 |
| 1503001 | Madagascar | 5 fire basket, 3 candle | 8 | 8 |
| 1509011 | Santa Maria Island | 17 fire basket | 17 | 17 |
| 1603002 | Cruz | 76 glass | 0 | 76 |
| 1603003 | Salinas | 27 glass | 0 | 27 |
| 1603011 | San Francisco | 23 glass | 0 | 23 |
| 1702004 | Colony 2 stage 4 | 47 glass | 0 | 47 |
| 1703001 | Colony 3 stage 1 | 1 fire basket | 0 | 1 |
| 1703002 | Colony 3 stage 2 | 12 fire basket | 0 | 12 |
| 1703003 | Colony 3 stage 3 | 22 glass | 0 | 22 |
| 1703004 | Colony 3 stage 4 | 23 glass | 0 | 23 |

Towns not listed have no lamp model.

## Children (client `TownChildren.cs`)

0.70 has few convincing children. The boy in the long robe (3202007) is the only one in Levantine and African towns; the two
barely dressed models are used nowhere, and `tools/ClientChecks` guards that. His robe is dyed white, blue or ochre in memory so
that two boys differ. At most two children where a town has one model, three elsewhere. They play tag, chase a stray dog or run
round a well, with rests, on open ground off doors and seats.

## Birds (client `TownBirds.cs`, `BirdMesh.cs`)

0.70 has no pigeon, gull or wing sound we could use, so both birds are our own small meshes (under 200 triangles) with painted
textures, and the wing clap is computed. Hens are 0.70's model 3300022, in the places of `TownDay.Villages` only.

- Pigeons: a flock of 5 or 8 in a city, a second one in a big city. They peck, fly up when somebody runs through, circle and settle.
- Gulls: four at a dock. They circle, sit on posts and roofs and cry.
- All are gone at night and in the rain. None is an entity: no target, HP bar or loot, and nothing for the original client.

## Things built into a hand (client `TownHandItems.cs`)

Four models have something of their own in the right hand, as part of the body mesh: 3202020 a walking stick, and 3205022 with
its variants 3206022 and 3207022 a drawn sword. Townsfolk are drawn from a copy of the mesh without it, so a saw, load, parasol
or lantern never shares the hand with it. Real NPCs keep theirs. `tools/ClientChecks` measures every model of every town list.

## Beggars, monks and worshippers (`devout.json`, client `TownDevout.cs`)

Owner's wish of 2026-12-21. Owner decision: nobody can give them anything; they talk like the other townsfolk, with lines of their own.
Client-side like the crowd: no entity, so no target, quest mark, name or reward. The original client gets nothing.

**Who.** `Looks` in devout.json: a 0.70 model by id, a pose, things, a speech. `Scenes` names who is where.

| Kind | Where | How |
|---|---|---|
| `beggar` | 0-3 per scene, against a wall at the side of the road | kneels (sitting back on the heels is the variation), a bowl, cap, cloth or basket in front; holds out a hand when somebody comes near |
| `monk` | walks the streets, 1-2 per city | `Role.Monk`: errands and pauses, no chats, no seats |
| `sitter` | Buddhist cities; a sadhu in Bombay | meditates on a mat, a bowl in front |
| `worshipper` | churches in London, Barcelona, Venice, Athens; mosques in Istanbul and Beirut; the forecourts in Genoa, Accra, Bombay, Malacca, Quanzhou, Nagasaki | kneels towards altar, niche or temple |

**Which monks** (checked against the history of the cities; `TownDevoutTests` holds it): friars in Catholic cities and the Portuguese and
Spanish ports in Africa and the islands, none in Protestant towns; an Orthodox monk in Athens (the hooded robe 3300046 dyed black);
dervishes with a felt cap in Istanbul and Beirut, sufis with a staff further south; a sadhu in Bombay; Theravada monks in Sri Lanka;
Chinese monks in China and with the Chinese communities of Malacca and Semarang; Japanese monks in Nagasaki and Edo; one on Jeju, none in
Seoul (monks were kept out of the capital). Who wears a long robe meditates on the heels, because the skirt has no bones and turns into a
box across crossed legs; only bare-legged figures (Theravada, sadhu) sit cross-legged. Friars and Orthodox monks do not sit in the road.

**Poses.** 0.70 has no kneeling, praying or begging clip that fits. `OpenVCO.Formats/Actors/FloorPoses.cs` bends legs, back and arms
after the clip by the figure's own bone lengths, with breath, a slow turn of the head, and `Down` 0-1 for getting up and down.
`Lift` raises a figure whose skirt or shoes would sink in. `ClothDye` recolours cloth in memory, from the user's own texture.

**Things.** `OpenVCO.Formats/Actors/AlmsProps.cs`: bowls, basket, cap, cloth, mats, rosary, beads, staff, felt cap. Our own shapes, built
in code; they have no model or article id. To add one: a case in `Make`, its name in `Names`.

`WovenArt.cs` draws the woven ones knot by knot: five prayer rugs with a niche that points where their owner looks (stepped arch and lamp,
tree of life, columns and carnations, hooked lozenges, blossom boughs), two straw mats, the beggars' rag. Our own drawing, nothing copied,
no writing. devout.json only says `rug` or `mat`; `AlmsProps.Which` deals them out in the order of the scene's list, so no two rugs in a
mosque are alike. The client makes each picture once, with mipmaps, and `BakedPropLight` gives it the light of its place.

**In the hand.** `HandHolds.cs`: `Upright` closes a fist round any upright shaft and says where the shaft runs;
`Staff` and `StaffStep` are the walking staff, set down with each second step opposite the foot, at rest on the ground until its owner has
passed it; `Bowl` carries a bowl in both hands. The figures have one bone for all fingers, so `FistOf` holds how far a model's hand has to
close (measured; the bare workers 3205009 have flat hands). Some 0.70 figures have a sword or stick in their mesh:
`TownDevoutTests.Hands_are_empty` keeps them out of the cast.

**Hours and rain** (client `DevoutHours`, `DevoutRain`). Beggars 6-21, walking monks 5-20, meditating monks 5-19, people in church or
mosque 5-22, in a forecourt 6-19. In rain those outdoors get up and sit down again under the nearest free roof within 25 m (`ShelterFor`),
or go when there is none; walking monks take cover like the other townsfolk.

**Words.** Pleas only from beggars, with the player within 13 m, 75-170 s apart and never two in a town within 28 s. A click brings one
line without repeats. No prayers and no scripture. Texts are in `Speech`, translated in `chatter.json`.

**Places.** Written by the placement test: `OPENVCO_WRITE_DEVOUT=1` (or a list of scenes) with
`dotnet test --filter Beggars_monks_and_worshippers` puts everybody anew; without it the test checks what is there: a wall behind, walkable
road in front, clear of doors, NPCs, guard posts, seats, boards, tall grass, Auto Navigate's ways and monster zones. Ruled out by eye: `DevoutByEye`; chosen by
hand: `Given` (the church steps in Genoa).
**Run it again whenever seats.json changes.** Left without anybody for want of a place: the docks of Reykjavik, Genoa, Hamburg, Tripoli,
Las Palmas, Lisbon and Madeira.

QA (`town.txt`): `devout` lists them, `devout up` sends them off, `devout say N`, `devout plea N`.

## Pipes and water pipes (client `TownSmoking.cs`)

Owner's wish of 2026-12-23: townsfolk with wooden pipes, and water pipes on carpets in the Ottoman and Arab towns. Adults only, no item,
no buff; pipes are drawn by the client only and never leave the hand of their owner.

**Who smokes a pipe.** Men of `Faces.Known` (71 models, each looked at; everybody else has no measured lips), with free hands: at most
`PipesInStreet` 4 and `PipesInTavern` 2. They smoke seated, chatting, or standing with a wall or the water behind them; never walking,
never with a load, tool, parasol or lantern. Rain: only under a roof. `SmokeProps.For` gives the pipe: short bent or straight in
Europe, chibouk in Ottoman and Arab towns, kiseru in China, Korea and Japan, a carved one elsewhere. Their lines are in
`town-chatter.json` `Smoke`, by region.

**Hand and mouth.** `OpenVCO.Formats/Actors`: `Smoking.At` is the turn (raise, draw, lower, breathe out; then a pause), `Smoking.Hold`
bends the arm so that the fist closes on the stem and the tip ends between the lips. `TownSmokingTests` holds it for every model with
every pipe. To let another model smoke: measure it with `Faces.Lips`, look at it, add it to `Known`.

**Carpets.** `Carpets` in devout.json, one per town: Istanbul, Beirut and Algiers (city and port), Alexandria and Tripoli (city), Aden, Suez,
Muscat and Basra (port). None in the port of Alexandria for want of a place. `CoffeeRound` holds the scene: two men with a hose each by
turns, the third with coffee. The carpets (`carpet-1`, `carpet-2` in `WovenArt`) have a medallion or an all-over pattern and are never the
prayer rugs. `Hose` is a line of points that hangs, lies on the carpet and goes round knees; its ends are always at the pipe and in the
hand. Turbans whose cap is painted dark (`Faces.PaintedCap`) are not used here, since one looks down on seated men.

**Hours and rain** (`CarpetHours`): the host 11-0:24, coffee from 13, the second smoker from 16, so evenings are fullest. In rain they leave
unless there is a roof; carpet and pipe are put out or away only while the player does not see them.

**Places.** `OPENVCO_WRITE_CARPETS=1` (or a list of scenes) with `dotnet test --filter Carpets_with_water_pipes` places them again; without it
the test checks them: level within 4.5 cm, a wall behind, 14 m from a mosque, clear of ways, doors, people, boards, seats and beggars.
Ruled out by eye: `CarpetByEye`. **Run it again whenever seats.json changes, after the beggars.**

**Smoke.** One particle system for all, at most 160 particles, within 20 m, drifting with the wind; the effects setting thins it out.
The bowl glows at night and while drawing.

QA (`town.txt`): `smoke` lists them, `smoke all` lets everybody who may smoke, `smoke now` starts a draw.

**The players' "Smoke" emote** (owner's wish of 2026-12-23; server `ClientSession.Smoking.cs`, client `World/PlayerSmoke.cs`). Last place of
the gestures in the Command window, free for all. The server holds the public property `Smoking` (protocol.md) and ends it (chatting does not); the client lays the
townsfolk's movement over the standing or seated clip, empties the hands and measures the lips of the face he wears. Men get the bent pipe,
women the straight one: nations are not modelled and every player face is European. A character pack's hand goes on to the lips of its own head
(`PackAvatar.Posed`). Looked at offline with all faces, all 92 hats and all 94 / 92 outfits of the item tables: the stem goes through the veil
of the dresses 3402006, 3402008, 3402010, 3402012 and 3402014.

## Bots in taverns (`OpenVCO.Bots/Behaviours/TavernBehaviour.cs`)

- **Score.** 0.25 x evening (1.0 at 18-02 h, 0.35 in the afternoon, 0.15 in the morning) x (0.5 + idleness), once per
  25 min per bot. A GM errand sets the weight `Tavern` to 0.
- **Hour.** The town's own (`TavernBehaviour.HourOf`, scene property Hour; one hour is a real minute), so bots and
  townsfolk fill a tavern at the same time.
- **Cap.** `TavernBoard.Cap` limits the bots per tavern, process-wide: 2 by day, 4 in the evening, plus one in a busy
  port (8 or more players and bots about), at most 5.
- **Visit.** The bot travels to the tavern interior, or to the Tavern Keeper's corner of a European city. It asks for
  seats and sits next to a bot already seated if it can. It stays 150-420 s. Every 25-60 s it tells a story from
  `BotDiary` / `GroupTalk`, and only when someone sits within 4 m. Otherwise it nods or wipes (drinks). Then it
  stands up (AskSit) and goes on.

## Tuning (`TownLife` statics)

| Knob | Default | What |
|---|---|---|
| CityCount / DockCount / TavernCount / TavernCornerCount | 20 / 16 / 12 / 5 | townsfolk by day, Athens City capped at 10 |
| `TownDay` curves | see Day and night | share of the streets and taverns by the hour |
| HardCap | 26 | never more in a scene |
| SpawnMin / SpawnMax / DespawnRange / ShowRange | 12 / 45 / 75 / 65 m | out-of-view spawning ring. Models fade over the last 6 m. On-duty workers use at least 105 m. |
| MinPace / MaxPace | 1.0 / 1.45 m/s | walking pace |
| BodyRadius | 0.32 m | avoidance and separation |
| SeatDrop | 0 | model origin below the seat surface, used only until the hips are measured. Shader global `_OpenVcoSeatDrop` overrides it live. |
| SeatFit | see Sitting | hips position per seat kind |
| FloorSitClip / ChairSitClip / SitBlendTime | sitting0 / sitting7 / 0.92 s | sitting clips and blend |
| CrateSize | 0.38 m | the porter's bale |
| CarryAt | (0, -0.38, 0.29) | the load's centre from the shoulders bone (bearer frame) |
| CarryContact | 0.002 m | palm-to-load gap the hands are calibrated to |
| CarryLean / CarryPace | 6 deg / 0.8 | spine lean and walking pace while carrying |
| LiftFrom-LiftTo / SetFrom-SetTo | 0.42-0.78 / 0.12-0.45 | pickup0 phases where the load rises / goes down |
| Committed | true | committed passing side, turn limit, stop instead of creep (false = the old steering) |
| MaxTurn / FaceTurn / DodgeEase | 120 / 150 deg/s, 2 /s | walker heading and facing turn rates, dodge easing |
| HaltBelow / HaltSpeed / ResumeAbove | 0.3 of pace / 0.18 / 0.35 m/s | when a blocked walker stops and walks on |
| Clearance / DoorKeepOff | 1.1 m / 3 m | a destination needs open ground in 7 of 8 directions at this distance, and is kept off scene doors |
| StuckTime / StuckProgress | 2 s / 0.4 m | route progress check and replanning |
| TalkCooldown | 6 s | between lines of one townsperson |
| Enabled / Naive | true / false | everything off; QA "before" mode |

QA in editor play mode: write a line to `Temp/openvco-agent/town.txt` and read `town-reply.txt`. Commands:

- `describe`: folk, roles, states, clips and screen points;
- `seats`;
- `talk <id>`;
- `sit <index>`;
- `naive 0|1`;
- `drop <m>`;
- `counts <city> <dock> <tavern>`;
- `enable 0|1`;
- `stats` (with the stuck count) and `stuckreset`;
- `trace <s>`;
- `oldwalk 0|1` (the first commit's walking, for before/after);
- `pose` (measured hips, props, own sitting clip);
- `posescan`;
- `mouse x y [down]` (a real pointer event);
- `carry`, `crate <m>`, `bottle ex ey ez [ox oy oz]`, `fit <kind> <fwd> <up>`.
- Porters: `carryat x y z [ex ey ez]`, `carryhand`, `carryk`; `stage <model> <x> <z> <yaw> [clip] [w]` / `unstage` (a frozen
  porter for stills), `phase <id|all> <p|-1>`, `hold`, `lift <id> <+-1>`, `gap <id>` (palm-to-load gaps), `bones <id>`,
  `cargo [rescan|tex|pieces|words]` (piles and gate).
- `harbour` checks the current port. Wait for the scene, Docker and stock to load.
  `OK` requires two strips at least 5 m apart, eight reachable stands on each, 16 unique
  cargo props across the two zones, carriers and warehouse, and zero cargo colliders.
  Run again during a pickup, at the gate and after a drop. The totals must stay at 16.
- Day and rain: `rhythm [hour <h>] [rain <0..1>]` (-1 = the real one); the answer lists crowd, games and birds.
- Seats, strays, parasols: `seatfolk <folk> <seat>`, `rise <folk>`, `sitmodel <model> <seat> [w]`, `strays [n]`, `strayrow <x> <z> [yaw] [cats]`,
  `call <i>`, `gait <f>`, `lady <model> <x> <z> <yaw> [clip]`, `parasol [hx hy hz back out]`; `unstage` removes staged people.
- Walking: `committed 0|1`, `steer <ease> <turn> <face>`, `wiggle [reset]`, `track 1|dump`, `wigglelog 1`,
  `put <id> <x> <z>` / `walk <id> <x> <z>`.

## Performance

Measured in editor play mode, Athens city 1024001, 15:00, 1024x768, view of the plaza
(`fps` from the AgentBridge, 300 frames each):

| | Frame time | fps |
|---|---|---|
| townsfolk off (`enable 0`) | 3.6 ms | 279 |
| 25 townsfolk (city day cap) | 4.1-4.2 ms | 238-244 |

In that view 10 townsfolk were on screen: 10 skinned renderers and 4,353 triangles, from QA `stats`. Each visible
townsperson is one skinned mesh, so one draw call, or a few for multi-material models. They are not batched. The
editor did not expose the render counters (`ProfilerRecorder` "Draw Calls Count") outside the profiler, so draw calls
are counted as renderers.

The crowd has a per-scene cap and an overall `HardCap` of 26. Ordinary pedestrians can
enter through a doorway or spawn out of view. They fade over 6 m, become inactive at 65 m
and can be removed at 75 m. Dock jobs keep running across the full route, with the
models hidden beyond 105 m. The grid and port connectivity tree are built on worker threads.

**Walking, measured.** QA `trace` writes positions 4x a second. It was run for 25-40 s on 25 townsfolk in Athens city:

| | Samples where two bodies are closer than 0.55 m | Closest pair |
|---|---|---|
| before (`naive 1`: plain grid paths) | 34 | 0.11 m |
| after | 0 | 0.63 m |

The trajectories side by side are in `audit-shots/city-life/athens-city-paths-before-after-trace.png`. Before,
walkers follow the same straight grid lines; after, the routes are curved, each walker has their own lane, and pairs
walk side by side.

### December harbour and seating checks

A separate local Unity player and test server exercised the client code with the 0.70
install. In a daytime Athens Port sample with 16 residents, `wiggle` recorded no chains
of rapid direction reversals in 1,377 combined walking seconds. `stats` counted no
stalls in that interval. A separate Athens City stress run with extra companions
recorded three rapid corrections and one stall in 651 walking seconds. These are
sample measurements. Crowd avoidance can still trigger corrections in a tight spot.
Check an active gate in both directions. Watch for sudden turns or a load remaining
after its carrier has faded.

In a local player, the survey found two connected cargo areas and 16 distinct
loads without colliders in all 25 city maps and 48 working dock maps. The repeat
check included every city after moving cargo closer to warehouses and reserving
space for porters. The survey confirmed a porter in each scene across the runs.
It checks setup and reachability. It does not time every possible crossing.
All 45 tavern maps, including Seoul Tavern Yard, loaded patrons, service and
performers. This covers population, not every seating position or costume.

The RC8 rerun covered 45 tavern scenes including Seoul Tavern Yard. All had a
working dancer rig, including Quanzhou model 3207107. All 73 surveyed city and
port scenes created two rows of four spaces at each of two accessible stacks.
The bench movement integration test checks the hold and a second destination.

The Athens bench check captured a seated player turning, lowering onto the seat, planting
both feet and rising on a move command. The Athens tavern check covered eating, reading
and drinking. Start dialogue with a service NPC mid-gesture to check the handoff to talking.
Local comparison frames live under `audit-shots/city-life/harbour/` outside the repositories.

## Known limits

- Stock and workstations are local scenery. Only the Athens frame has an authored hammer contact. Other docks use a timber stand where there is room.
- Seoul has no seats; its patrons stand. Edo's floor places cover its small low tables only. The long tatami tables are
  not found, and can be added in `seats.json`.
- The Athens Tavern (a stand-in on the Genoa room, doors agent) is a tavern with 88 seats. In play it had 11 seated
  drinkers, a singer, dancers and a barmaid. It is recognised as a tavern once the generated set has the room; a test
  checks this, skipping when the loaded set lacks the room.
- Bots in the Athens Tavern were not seen in play, only in the Istanbul test.
- Foot placement assumes the standard 0.70 Biped leg chains. Different rig proportions and uneven steps may still leave small gaps.
- Some "stools" are ledges, for example the edge of the Istanbul tavern's raised walkway. Sitting there looks like
  sitting on the edge.
- A female player was not checked in play, because there was no female QA character. Women townsfolk use the same
  `woman.an` clip.

## Tests

`tests/OpenVCO.Integration.Tests/TownLifeTests.cs` covers:

- bot histories as hearsay, with the home port first;
- the tavern cap and seat parsing;
- gossip naming another player and the place and culture over the wire, with the lines for drunks, children, watch and rain;
- one sitter per seat in the Istanbul tavern: the second is refused, a seat out of reach is refused, standing up frees
  the seat and puts the sitter on the stand point;
- five bots in the Istanbul tavern in the evening: exactly four sit, on four different seats, and stories are told;
- generated docks, cities and named taverns, including rooms without a keeper mark, and the at-sea override;
- taverns named after their city (Istanbul, Beijing) are taverns of that city's culture;
- table seats stand up away from the table; Edo has at least 6 floor places, all at a table; the Athens Tavern has seats
  and is a tavern.
