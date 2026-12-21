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
  - culture lines, dock or tavern talk, night talk.

  Each townsperson has a 6 s cooldown, and lines do not repeat until all of their kind have been said. Townsfolk talking
  in a circle are overheard now and then. The tavern singer sings a line every 16-26 s.
- **Seats.** Chairs, benches and stools are read from the scene geometry. Click a free seat, marked by a cursor hint:
  the player walks to it, sits down facing its way and stands up again when he moves. Players, bots and townsfolk use
  the same seats, one sitter per seat. When a player or bot takes a seat, a townsperson sitting there gets up.
- **Bots in taverns.** Full bots spend an evening at the tavern table. They walk there, sit next to other bots and tell
  one another what they actually did (`GroupTalk`: their diary and abstract history). The other bots answer.
  There are at most 2-4 bots per tavern.

## Client or server

The crowd is a client-side cosmetic simulation, like the login harbour. Each client draws its own, and two players need
not see the same townsfolk. The server carries no load for them: no entities, no packets per townsperson.
What must be shared or real comes from the server:

| Command | Reply | What |
|---|---|---|
| `TownLife Gossip` | `TownGossip <culture> <place> <count> (<kind> <tok line>)...` | lines (`Population/TownLife.cs`, `data/game/town-chatter.json`) |
| `TownLife Seats` | `TownSeats <scene> <count> (<x> <y> <z> <heading> <kind> <standX> <standZ> <held>)...` | seats and who holds them (`Sessions/SeatBoard.cs`) |
| `TownLife Sit <i>` | (placement + 401 / 105) or a system message | sit on seat i (`ClientSession.Seats.cs`). AskSit again stands up. |

Place is one of `city`, `dock`, `suburb`, `tavern`, `interior` or `sea`. Culture is the key of
`town-chatter.json` `Cities`: north, atlantic, mediterranean, ottoman, maghreb, africa, arabia, india, southeast,
china, korea or japan.

## Models (original 0.70, loaded at runtime)

The models are `objects/32xxxxx` NPC actors chosen by eye from their textures. No armour, monsters, named quest
figures or head-only meshes are used. The tables are in `Assets/OpenVCO/Runtime/World/Town/TownCultures.cs`.

| Range | Culture | Used for |
|---|---|---|
| 3201xxx | European | townsmen, women, sailors and porters (3201077-084), gentry, guards (3201011, 043-046), children (3201009/010/057-061) |
| 3202xxx | Levant, Ottoman, Arab, Persian | turbaned men, veiled women, dancers (3202019, 3202037), guards (3202035/036) |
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
  `MonsterWanderRadius` 7 m) + `AggroRadius` (10 m) + 5 m; guards, deck actors and summoned adds are left out. In a settled
  town that has monsters (the crabs on the Athens Port beach, Istanbul, Beirut and Alexander Port, Madeira, the colonies'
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
  town and moved to the canal walk with the turtles, ContentGen `PackAnchors`). A porter who still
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
- 0.22-0.7 m deep and at most 3.2 m long.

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

## Bots in taverns (`OpenVCO.Bots/Behaviours/TavernBehaviour.cs`)

- **Score.** 0.25 x evening (1.0 at 18-02 h, 0.35 in the afternoon, 0.15 in the morning) x (0.5 + idleness), once per
  25 min per bot. A GM errand sets the weight `Tavern` to 0.
- **Cap.** `TavernBoard.Cap` limits the bots per tavern, process-wide: 2 by day, 3 in the evening, plus one in a busy
  port (8 or more players and bots about), at most 4.
- **Visit.** The bot travels to the tavern interior, or to the Tavern Keeper's corner of a European city. It asks for
  seats and sits next to a bot already seated if it can. It stays 150-420 s. Every 25-60 s it tells a story from
  `BotDiary` / `GroupTalk`, and only when someone sits within 4 m. Otherwise it nods or wipes (drinks). Then it
  stands up (AskSit) and goes on.

## Tuning (`TownLife` statics)

| Knob | Default | What |
|---|---|---|
| CityCount / DockCount / TavernCount / TavernCornerCount | 20 / 16 / 12 / 5 | townsfolk by day, Athens City capped at 10 |
| NightFactor | 0.4 | share left at night (21-5 h). Taverns get 3 more at night. |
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
- gossip naming another player and the place and culture over the wire;
- one sitter per seat in the Istanbul tavern: the second is refused, a seat out of reach is refused, standing up frees
  the seat and puts the sitter on the stand point;
- four bots in the Istanbul tavern in the evening: exactly three sit, on three different seats, and stories are told;
- generated docks, cities and named taverns, including rooms without a keeper mark, and the at-sea override;
- taverns named after their city (Istanbul, Beijing) are taverns of that city's culture;
- table seats stand up away from the table; Edo has at least 6 floor places, all at a table; the Athens Tavern has seats
  and is a tavern.
