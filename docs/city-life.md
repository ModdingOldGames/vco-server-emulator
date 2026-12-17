# City life: townsfolk, taverns and seats

OpenVCO addition. Nothing on this page is in 0.70. The only ambient walkers in 0.70 are the login harbour's
`1001000.ini` `[NPCn]` sections (MODELID, LOC, YANG, ACTIONS, WALKPATH). No world scene has such sections.
Cities, docks and taverns in 0.70 held only the service NPCs and the players. The original game has none of the
following: the crowd, the townsfolk's lines, seats on furniture and bots visiting taverns.

## What there is

- **Townsfolk.** Cities (`10XX001`), docks (`10XX002`) and tavern interiors (Genoa 1018004, Istanbul 1026004,
  Tourane 1052004, Seoul 1054004, Edo 1056004, Beijing 1058004) get a crowd. In European ports the Tavern Keeper stands
  in the city scene, so a few patrons gather round him there.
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

All animations are ActGroup.ini set 0 clips from the models' own .ani files (man, woman, child, fatman, businessman...).
No clip is borrowed between rigs. A clip a rig lacks falls back to `standing0`.

| Use | Clips |
|---|---|
| walking, running (children) | walking0, running0. The clip speed follows the pace: 1.4 m/s walk, 3.2 m/s run. |
| talking in a circle | talking0, talking0_1 to talking0_6 for the speaker. Listeners: nod0, shrug0, hehe0, think0, shakehead0. |
| pauses | lookaround0, overlook, akimbo0, search0 (browsing a stall), jump (children) |
| porters | pickup0 and load0 at the Docker's pier and at a store point 10-24 m inland |
| shipwrights | gathering0 or gather0 (hammering) and search0 near the Shipyard Boss |
| stall keepers | akimbo0, comeon, indicate0_f, wave0 |
| guards | patrol between two points, lookaround0, overlook, akimbo0, salute0 |
| tavern | wipe0 (drinking), hehe0, sitdown0, sitting0 and standup0 for seats, sway0_1/sway0_2/stretch/comeon (dancers), talking + comeon/wave0 (singer), pickup0/clean0_1 (barmaid) |

There are no prop models: nobody carries a barrel or holds a mug. The 0.70 object models are not named, and none was
identified as a barrel or a mug. Attaching one to a hand bone is possible: `ActorFactory.InstantiatePart` and the
stall display show how. Left for later.

## Walking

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
  their side. Pairs and threes meet at an open spot and stand in a circle facing it, taking turns to talk, for 12-32 s.
- The QA switch `naive 1` turns all of this off and shows the "before": straight grid paths with no lanes and no
  avoidance.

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
It holds the claim until he stands, leaves or logs off. Standing up puts him on the stand point. The client lifts seated
views onto the seat height (`SeatDrop` below the surface).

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
| CityCount / DockCount / TavernCount / TavernCornerCount | 20 / 16 / 12 / 5 | townsfolk by day |
| NightFactor | 0.4 | share left at night (21-5 h). Taverns get 3 more at night. |
| HardCap | 26 | never more in a scene |
| SpawnMin / SpawnMax / DespawnRange / ShowRange | 12 / 45 / 75 / 65 m | out-of-view spawning ring. Townsfolk are drawn within ShowRange. |
| MinPace / MaxPace | 1.0 / 1.45 m/s | walking pace |
| BodyRadius | 0.32 m | avoidance and separation |
| SeatDrop | 0 | model origin below the seat surface. Shader global `_OpenVcoSeatDrop` overrides it live. |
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
- `enable 0|1`.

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

The budget: the cap per scene, `HardCap` 26, and fewer at night. Spawning happens 12-45 m away, outside the
view. A townsperson further than 65 m is hidden (`SetActive(false)`, no skinning) and one further than 75 m is removed.
Paths are planned once per walk on the land grid, which is built on a worker thread when the scene loads.

**Walking, measured.** QA `trace` writes positions 4x a second. It was run for 25-40 s on 25 townsfolk in Athens city:

| | Samples where two bodies are closer than 0.55 m | Closest pair |
|---|---|---|
| before (`naive 1`: plain grid paths) | 34 | 0.11 m |
| after | 0 | 0.63 m |

The trajectories side by side are in `audit-shots/city-life/athens-city-paths-before-after-trace.png`. Before,
walkers follow the same straight grid lines; after, the routes are curved, each walker has their own lane, and pairs
walk side by side.

## Known limits

- No props: no barrels, crates or mugs in hands (see Animations).
- Edo and Seoul have no chair seats. Their patrons stand, until authored seats are added in `seats.json`.
- Athens and other European cities have no tavern interior in 0.70. The patrons gather round the Tavern Keeper in the
  city, standing, because the city has no benches there. When an "Athens Tavern" interior is added (named "... Tavern"
  or holding a Tavern Keeper), it is a tavern for the crowd and the bots without further work.
- The `sitting0` pose puts the body about 0.3-0.4 m behind the model origin. A player at the end of a bench can look
  as if he sits just behind it. Tune this with a forward offset per seat kind; not done.
- The stand point that `SeatFinder` picks can be on the table side of a bench.

## Tests

`tests/OpenVCO.Integration.Tests/TownLifeTests.cs` covers:

- bot histories as hearsay, with the home port first;
- the tavern cap and seat parsing;
- gossip naming another player and the place and culture over the wire;
- one sitter per seat in the Istanbul tavern: the second is refused, a seat out of reach is refused, standing up frees
  the seat and puts the sitter on the stand point;
- four bots in the Istanbul tavern in the evening: exactly three sit, on three different seats, and stories are told;
- taverns named after their city (Istanbul, Beijing) are taverns of that city's culture.
