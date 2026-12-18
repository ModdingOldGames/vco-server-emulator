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

All animations are clips from the models' own .ani files (man, woman, child, fatman, businessman...), mostly ActGroup.ini
set 0. No clip is borrowed between rigs. A clip a rig lacks falls back to `standing0`.

| Use | Clips |
|---|---|
| walking, running (children) | walking0, running0. The clip speed follows the pace: 1.4 m/s walk, 3.2 m/s run. |
| talking in a circle | talking0, talking0_1 to talking0_6 for the speaker. Listeners: nod0, shrug0, hehe0, think0, shakehead0. |
| pauses | lookaround0, overlook, akimbo0, search0 (browsing a stall), jump (children) |
| porters | pickup0 (lift and set down) at the scene's goods piles; walking0 to and from the city exit |
| shipwrights | gathering0 or gather0 (hammering) and search0 near the Shipyard Boss |
| stall keepers | akimbo0, comeon, indicate0_f, wave0 |
| guards | patrol between two points, lookaround0, overlook, akimbo0, salute0 |
| tavern | wipe0 (drinking), hehe0, sitdown0, sitting0 and standup0 for seats, sway0_1/sway0_2/stretch/comeon (dancers), talking + comeon/wave0 (singer), pickup0/clean0_1 (barmaid) |

### Sitting

A scan of all 1,021 files in `resource/animation` (hips height of every clip against `standing0`) found one upright
seated clip on the player skeletons: **`sitting7`** of `man.an` / `woman.an`, frames 10472-10579 / 8358-8478. ActionSet 7
of `mainman.ani`, `mainwoman.ani` and every NPC .ani on those rigs is seated throughout (hips 0.67 m, thighs level, knees
bent, feet on the floor, back upright, a slow idle). `sitting0`, the AskSit pose, is a floor pose on every rig: hips
0.12 m, one leg out, one knee up. No other 0.70 clip sits on a chair.

- Benches, chairs and stools: `sitting7`. Townsfolk play it as their clip, cross-fading into it and out of it
  (`SitBlendTime` 0.45 s; set 7 has no stand-to-sit clip). For players and bots the server still holds AskSit's
  `sitting0`, and the client lays `sitting7` over it after their animation (`ActorAnimator.Overlay`, run from
  `TownLifeLate` at execution order 100). The overlay blends in as they sit and out as they stand, while the body rises
  from the seat to the stand point.
- Floor places (Edo): `sitdown0` into `sitting0`, the 0.70 floor pose.
- **Hips onto the seat.** The rig's hips (bone 0) are measured in the sitting pose, and the model is placed so they land at
  the seat point plus `SeatFit[kind]` (forward, up). The defaults are bench and chair (-0.04, 0.10), stool (0, 0.10) and
  floor (0.04, 0.08). On a 0.45 m bench the feet reach about 0.1 m below the floor line; the clip is made for a 0.57 m seat.

Screenshots: `audit-shots/city-life/sit-pose/`. `before-male-bench-floor-emote.png` is the old AskSit pose on a bench.
`after-male-bench-front.png` and `after-male-bench-side.png` show `sitting7`. Women use the same clip of `woman.an` (the
seated drinkers in the Istanbul shots).

### Props

Two original object models, loaded at runtime:

| Model | 0.70 label | Use |
|---|---|---|
| `objects/4000219` | 酒瓶 "wine bottle" | Drinkers and bar patrons hold it in the right hand: the s_weapon label of the rig, mounted like a carried weapon. |
| `objects/4000299` | 货物 "goods", a roped bale; in 0.70 it floats tumbling in the sea as a cargo drop | Porters carry it in front of the body in both hands (see Porters below). The model is squared up from its own face normals and scaled to `CrateSize` (0.38 m). |

The search covered every `objects/*.ini` label (GBK names): 木桶, 酒桶, 箱, 杯, 瓶, 袋, 货, 罐, 坛 and others. It also covered
the strings of every object model name. Nothing else is a barrel, mug, tankard or sack: 宝箱 is a treasure chest, and
"Goods in Wreck" (4000198) is a 6 x 8 m floating wreck. Barrels in the scenes are baked into the scene meshes.

### Porters

Porters (dock scenes) carry the 0.70 goods bale (`objects/4000299`) in front of the body with both hands. Before rc8
they wore it on the head. `TownLife.Carry` runs after the animator (`TownLifeLate`, execution order 100):

- The arms are reset to the standing0 pose, so they don't swing with the walk. Then a two-bone IK (with an elbow pole)
  brings each hand to the side of the load.
- The fingers are aimed along the load and the palm is turned to face it. The palm axis is found per hand from the
  standing pose (palms face the thighs). Over the first three carried frames the skinned hand is baked and its distance
  to the load box measured; the palm depth is then adjusted to 2 mm contact. Measured on male 3201081, female 3201004
  and Edo 3205009: 0.002 m on both hands over the whole walk cycle and at idle (QA `gap`).
- The load hangs from the shoulders bone, so it bobs with the walk. The spine leans 6 degrees and the porter walks at
  0.8 of its pace.

Goods come from the scene. The scene meshes are searched for submeshes drawn with the 0.70 goods sheets (`CargoWords`):
018s.bmp in most ports, plus each port's own sheets (Istanbul n03W012/ngw004/ngw005, London sd055/ld028, Venice
zawu, Algiers br009/br012/ssa0001, Alexandria mahs009, Las Palmas MAHSTHONIE, 1053002 119003w/tj015). Connected
pieces of goods size are merged into piles, and walkable stand spots are found around each pile. A port whose models
have no goods (Barcelona) gets a small stack of bales near the Docker.

A porter walks to a free stand (one nobody stands on or walks to), squats with pickup0 and lifts the load. There is no
pop-in: the load rises from the ground over phases 0.42-0.78. The porter then carries it to the city exit and goes in
(within 2 m of the doorway). Other porters come out of the exit carrying, set their load down at a pile (pickup0 in
reverse, leaving the bale there) and leave empty-handed. The exit is the scene link named City or Town, else Inland or
Suburb, else the tavern door. "Set sail", dungeons and palaces are never used. Checked in play: 27 ports (Athens, Istanbul,
London, Venice, Algiers, Edo, Seville, Lisbon, Oslo, Hamburg, Beirut, Stockholm ...) all find a gate and piles; Barcelona
gets the bale stack.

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
- **No wiggling** (`Committed`, rc8). A walker picks its passing side once per conflict and keeps it for 1.2 s after
  the conflict ends. A dodge under way keeps a wider margin (min + 0.7 m) before it lets go, so the dodge does not
  switch on and off. The dodge and the slow-down ease in and out. The heading turns at most 120 deg/s (faster when
  slow) and the body faces at 150 deg/s. Sharp turns slow the walker down, so it turns on the spot instead of orbiting
  a point. Near the end of a route, if it is pushed off or past the point, it counts as arrived. When the way is nearly
  blocked the walker stops: standing clip, no sliding. The gait follows the distance really moved, so a blocked walker
  never walks in place. Athens Port with 16 townsfolk: back-and-forth wiggle episodes went from 1.4-2.9 to 0.9-1.2 per
  walker-minute, and walk-clip sliding from 5-20 s to 1-2 s (QA `wiggle`, `track`).
- The QA switch `naive 1` turns all of this off and shows the "before": straight grid paths with no lanes and no
  avoidance.

### Corners, doorways and narrow places

User report, 2026-12-17: three townsfolk piled up in the door alcove at the top of the steps by the Leveling Contest
Clerk in Athens. Four changes:

- **Destinations.** `Near` takes only open ground: 7 of 8 directions walkable and in sight at `Clearance` (1.1 m), at
  least `DoorKeepOff` (3 m) from a scene door. This rules out dead-end alcoves, the doorways of shut buildings, stair
  tops and the gaps between stalls. Taverns fall back to any spot.
- **Stuck walkers.** A walker that gets less than 0.4 m closer to its goal in 2 s steps aside to an open spot 1.2-3 m
  away and goes on. The second time, it gives the errand up.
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
| CityCount / DockCount / TavernCount / TavernCornerCount | 20 / 16 / 12 / 5 | townsfolk by day |
| NightFactor | 0.4 | share left at night (21-5 h). Taverns get 3 more at night. |
| HardCap | 26 | never more in a scene |
| SpawnMin / SpawnMax / DespawnRange / ShowRange | 12 / 45 / 75 / 65 m | out-of-view spawning ring. Townsfolk are drawn within ShowRange. |
| MinPace / MaxPace | 1.0 / 1.45 m/s | walking pace |
| BodyRadius | 0.32 m | avoidance and separation |
| SeatDrop | 0 | model origin below the seat surface, used only until the hips are measured. Shader global `_OpenVcoSeatDrop` overrides it live. |
| SeatFit | see Sitting | hips position per seat kind |
| FloorSitClip / ChairSitClip / SitBlendTime | sitting0 / sitting7 / 0.45 s | sitting clips and blend |
| CrateSize | 0.38 m | the porter's bale |
| CarryAt | (0, -0.38, 0.29) | the load's centre from the shoulders bone (bearer frame) |
| CarryContact | 0.002 m | palm-to-load gap the hands are calibrated to |
| CarryLean / CarryPace | 6 deg / 0.8 | spine lean and walking pace while carrying |
| LiftFrom-LiftTo / SetFrom-SetTo | 0.42-0.78 / 0.12-0.45 | pickup0 phases where the load rises / goes down |
| Committed | true | committed passing side, turn limit, stop instead of creep (false = the old steering) |
| MaxTurn / FaceTurn / DodgeEase | 120 / 150 deg/s, 2 /s | walker heading and facing turn rates, dodge easing |
| HaltBelow / HaltSpeed / ResumeAbove | 0.3 of pace / 0.18 / 0.35 m/s | when a blocked walker stops and walks on |
| Clearance / DoorKeepOff | 1.1 m / 3 m | a destination needs open ground in 7 of 8 directions at this distance, and is kept off scene doors |
| StuckTime / StuckProgress | 2 s / 0.4 m | less progress than this: step aside to an open spot; the second time, give the errand up |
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

- Props are a bottle and a bale only (see Props). No barrels or mugs exist as separate 0.70 models.
- Seoul has no seats; its patrons stand. Edo's floor places cover its small low tables only. The long tatami tables are
  not found, and can be added in `seats.json`.
- The Athens Tavern (a stand-in on the Genoa room, doors agent) is a tavern with 88 seats. In play it had 11 seated
  drinkers, a singer, dancers and a barmaid. It is recognised as a tavern once the generated set has the room; a test
  checks this, skipping when the loaded set lacks the room.
- Bots in the Athens Tavern were not seen in play, only in the Istanbul test.
- `sitting7` is made for a higher seat than most 0.70 benches. On a low bench the feet sink about 0.1 m into the floor.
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
- taverns named after their city (Istanbul, Beijing) are taverns of that city's culture;
- table seats stand up away from the table; Edo has at least 6 floor places, all at a table; the Athens Tavern has seats
  and is a tavern.
