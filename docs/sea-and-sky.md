# Sea, sky, ships and combat visuals (milestone 5)

How the 2007 client's data describes weather, the sea, ships and combat effects, and how the Unity client
(OpenVCO2007Client, `Assets/OpenVCO/Runtime/World/{Sky,Sea}`, `Rendering/ShipFactory.cs`) uses it.
Marked **[RE]** = traced in a client binary (Ghidra via rea, behaviour only, no code copied); **[data]** = worked out from the
files and confirmed by rendering; **(guess)** = plausible, not proven.

## Scene properties (0x0c SceneState)

The server sends `Hour`, `WeatherType`, `WindLevel`, `WindOrient`, `StreamOrient` (+ date) after EnterScene, and again
when the game clock moves (the emulator's clock runs one game hour per real minute).

* **WeatherType** **[RE]** (Login.dll scene-weather loader): 3 = `sunny`, 4 = `cloudy`, 5 = `hcloudy`; other values pick no
  weather folder. The emulator default `World.Weather = 3` is therefore "sunny". OpenVCO treats anything outside 3..5 as sunny.
* **Hour** selects the section `[HH:00]` of the weather file and the baked light set (below).

The weather of the cities (rain, thunderstorms, mist; property `CityWeather`) is an OpenVCO addition: docs/city-weather.md. There
`WeatherType` only repeats it for the original client.

## Holiday snow [server]

Neither the 2007 Weather.dll nor any WeatherType has snow. In 0.70 snow was the Snowflake state: the article DJ003007
("White snowflakes are made keep flying in local scene for 60 minutes") gives the buff VIP003 (Buffs.ini: no effect rows,
so cosmetic, no slow), drawn through zt.ini `[SnowflakeID]` -> `effect/3/5000032.ini` -> `object\wySnow` particles round
the player.

OpenVCO makes it a place: **while the Christmas event runs (EventDirectory: the December calendar, or GM
`/event force christmas` / `/event off christmas`), it snows in Athens Port (1024002) and nowhere else**
(`ClientSession.HolidaySnow`).

* The scene state carries `SceneSnow` (U8, appended to `properties.json`): 1 in Athens Port while the event runs, else 0.
  It is sent with every scene state, so leaving the port turns the snow off. When the event starts or ends, the players
  in Athens Port get a new scene state at once. Instance copies of the scene get no snow.
* A player in the snow who lacks the Snowflake (VIP003) gets it for 3600 s, once a second if it is missing. It is never
  reset while it runs: the 0.70 data names no refresh rule. It runs its full time after the player leaves. It is no
  longer given at login. GM `/buff VIP003` still works.
* The Unity client draws the wySnow particles round the player only while `SceneSnow` is 1 and the scene is not indoors
  (`BuffFx` in BuffBar.cs). The Snowflake buff row shows its icon and time and draws no snow of its own. Rose rain
  (VIP001) and cherry blossom (VIP004) still draw their petals round the player.
* Bots: no bot behaviour chases the Christmas event or the Snowflake, so none is redirected.
* Test: `HolidaySnowTests`. It covers Athens Port, City, Suburb, Tavern and Offshore, London Dock and the world map,
  with the event on and off.

## Weather files **[data]**

* Scene header: `WEATHER`, `SEA`, `CITY`, `ISLAND` flags, `FOGTYPE=city|land|sea`, optional `WEATHERDIR=resource\ini\weather\<region>\`
  and `WEATHERINI=...` (a Storm-engine style preset file such as `dockweather.ini`).
* Region folders `ini/weather/<city|sea|ocean|waihai|field|island|cave|login>/<0|1>/<sunny|cloudy|hcloudy>.ini`, 24 sections
  `[00:00]`..`[23:00]` with `iSkyNumber`, `SkyColor`, `WaterColor`, `SunColor`, `FogColor`, `PenaColor` (foam), `SceneSunColor`,
  `fSceneAmbient`, `fSunAzimuthAngle`/`fSunHeightAngle` (radians), `fBumpTile`, `fBumpAnimSpeed`, `fWaterTransparency`,
  `fFrenelCoefficient`, `fWaterReflection`. Colours are "r,g,b" 0..255. The `0`/`1` sub-folder meaning is unknown; OpenVCO uses `0`.
  Without WEATHERDIR OpenVCO picks the region from the flags: CITY -> city, scene group 1000 -> ocean, SEA+ISLAND -> waihai,
  SEA -> sea, cave weatherini -> cave, else field **(guess)**.
* `ini/weather/fog.ini` sections `[sea] [land] [city] [default]`: `FogStartN`, `FogEndN`, `ViewDistN` for N = 0..12 (0 = no fog).
  Cities are hazy by design (`[city]` level 1 = 30..400, view 500). OpenVCO uses level 1 + 2 x (sunny 0, cloudy 1, hcloudy 2) **(guess)**.
* `ini/weather.ini` (and the WEATHERINI presets) keep the Storm-engine sections `[0]`..`[5]`, `[10]` (morning/day/evening/night/
  storm/night rain): sea harmonics `iNumHarmonics`, `hN = angle(rad), wavelength, amplitude, ?, ?`, SeaGF2MX/GF3 colours, sun glow
  and flares. OpenVCO reads the harmonics (section 0, 4 for hcloudy) and sums them as Gerstner waves; the last two numbers are unused.
* Sky boxes **[data]**: `TEXTURES/WEATHER/SKIES/<iSkyNumber>/sky_side.tga.tx` (512x1024, four 512x256 side panels stacked, horizon at
  the bottom of each; the right edge of panel i continues into panel i+1, checked by edge matching), `sky_up` (zenith), `sky_down`.
  Sets present: 10607 (dawn), 10815 (day), 11617 (dusk), 12005 (night), 30619 (storm), 32005 (stormy night).
* Note for every .tx consumer in Unity: VcoAssets uploads all textures with the image top at v = 1 (DXT blocks as-is, uncompressed
  formats row-flipped), so generated UVs use v = 1 - image row fraction.

## Baked light (COL) by hour

* `Core.INI [colmap] col0..col5` **[RE]** is read by GameProj.dll at start-up into six slots (values 0,1,2,3,4,3): six day phases mapped
  onto the five `<model>_<n>.COL` files. The hour -> phase split was not traced. From COL brightness (Athens: 1 brightest, 2 red,
  3 dark blue, 4 pre-dawn blue, 0 morning) and the hourly sky changes OpenVCO uses phase 0 = 06-08, 1 = 09-16, 2 = 17-20, 3 = 21-00,
  4 = 04-05, 5 = 01-03 **(guess)**.

## Sea **[data]**

* Sea level is y = 0 in every scene: the walk patches of sea scenes (1000001, 1024003, 1030003, ...) are flat at exactly 0 and the
  server places ships at y 0. Ports flagged SEA show the sea at 0 against their beaches (Athens sand 0.1..1.3 m).
* `TEXTURES/WEATHER/SEA/BUMP_G2MX/seabump0000..0031` (128x128 R5G6B5) are 32 animated bump frames; `SEA/PENA/pena` is the foam
  texture (PenaColor). OpenVCO: Texture2DArray of the frames (detail normals, mean removed), shore foam where the scene depth behind the
  water is under ~1.5 m, alpha towards the shore, fog.
* **World map (open ocean 1000xxx) has no Sea.dll surface.** The audit-3 file trace of scene 1000001 opens no `WEATHER/SEA` bump
  or foam texture (audit 2 opens them in port seas). Its water is two scene models:
  * `[MODEL23] seabed` (Technic island_nlnf, no LIGHTPATH): a painted seabed, `SEABLACK01/02/03/06/10` (deep blues, darker in deep
    water, lighter cyan towards the coasts), y -104.6 .. -2.55, covering x -1104..1906, z -1515..2139, baked light `seabed_N.COL`
    (blue-tinted, B .38 G .29 R .22).
  * `[MODEL29] wave` (Technic **sea_map**, `Motive=wave`): one plane at y 0.05, 10326 x 17351, UVs repeating the texture every
    7 x 10 units; `wave_N.COL` 0x9A8E8E. island.sha `block sea_map`: CullMode none, AlphaBlend SrcBlend srcalpha / DestBlend one
    (additive), ZWrite and ZTest on, no fog, colour = texture x diffuse, alpha = texture alpha x TextureFactor 0x60.
    `motive/wave.tsx` ("00.1d", float 30.0 at 0x08 = rate, "wave.ifl" at 0x88) -> `textures/wave.ifl` -> `WAVE_0000..0031`
    (256x256 DXT1 grey ripple frames, 16 distinct, ping-pong).
  * The sea colour is therefore seabed x COL plus ~+22 grey of ripples: measured (24, 77, 136) next to Athens Port (180-ocean-59).
  * Sections without LIGHTPATH (islands 1000001_A*, seabed, wave) still get baked light: the trace shows the client reading
    `models\scene\000\001\<name>_N.col` from the model folder.
  * Brightness: the D3D8 client modulates in gamma space; its island models come out at texture x 2 x COL (stage modulate2x) - the
    1000001 rocks and the seabed only match the audit with that rule. technicexp.ini [2] (ship TECHNIC 2) = island_obj (lit).
  * OpenVCO: `SeaMap` + shader `OpenVCO/SeaMap` (motive frames as a texture array; the additive blend is done in gamma space
    against the URP opaque texture, since a linear-space add lifts the dark seabed by +25 red), SceneUnlit `_Gamma2x` for world-map
    scene models, the Sea.dll-style Ocean hidden on the world map (it keeps the 1/22 wave state for ship motion).
    The world-map shader uses the rendered depth for the shoreline fade and refraction. On the eastern chart it blends
    deeper water into chart-colour estimates to soften seams between seabed meshes and keeps the painted shallows visible.
* World-map ships (`objects/6011NNN.ini`): hull 6011NNN.gm (sails = Plane17 with `object\sails\<S/SailTex>\ship.bmp`, flag
  `object\flags\<S/Flag>\5.tga`) at label `s`, reflection 6011NNNa.gm at label `x` (matrix rotates 180 deg about Z: an upside-down
  copy under the water, textures `object\sails\reflection\<S/SailTex>\` pre-darkened teal). Without S/SailTex the sails fall back to
  the white `sails\0`. Camera: at the default distance 20 the audit view fits a 61 deg pitch, zoomed in (~12.5) ~40-45 deg.
* Tilted view (client setting "Free camera", 3..85 deg; the original view is the default): it shows sky the original never drew
  on the world map, so OpenVCO chooses it **(estimate)**: `weather/1000001.ini` has one noon sky for 06:00-20:00, therefore the
  evening (17-21) comes from `weather/ocean/0` and the dawn from the map's own region set; near a storm the sky, clouds and light
  follow the storm. The map's evening COL sets are its noon set again (ratio 1, 1, 1; night 0.41, 0.62, 0.91), so the coasts
  darken with the hour towards the night set and take a warm tint at sunset.

## Ships **[data]**

`ini/objects/<20xxxxx>.ini` (`SHIP = 1`, `VIDICON = <id>` camera, `RADIUS`, `HEIGHT`):

| part | ini | geometry |
|---|---|---|
| hull | first MODEL section, `MODELTYPE 8`, no POINT | `MODELS/object/ship/<id>/<id>.GM`, textures `object\ship\<S/Level>\` |
| masts | `[ProwMast]/[MainMast]/[SternMast]`, `MODELTYPE 2`, `MDADJUST` = S/MastFront, S/MastMiddle, S/MastBack, `POINT mast1..3` | `<id>/221{1,4,7}xxx.GM` at the hull label |
| yards | mast labels `geometry/reyNN_MM` | `<mast>_reyNN_MM.gm` at that label (label matrix = placement) |
| sails | yard labels `saileNN/sfXXX_1..4` (square: 1 TL, 2 TR, 3 BR, 4 BL) or `stXXX_1..3` (lateen: 1 head, 2 tack, 3 clew) | generated |
| ropes | `rbX` (start) and `reX` (end) labels with the same suffix on any part; shrouds `vant/vNNb`, `vNNf`, `vNNu` | generated |
| other labels | `cannonl*/uNN`, `cannonr*/uNN` gun ports, `langhua/small` bow spray, `afoul1..5` waterline hull points, `fishnet01`, `bumping`, `halo`, `particles/fort_fire` | |

* The server sends one mast set (2211101/2211401/2211101) for every hull; each hull folder has its own `221[1|4|7]xxx` masts, so
  OpenVCO falls back to the folder's mast of the same kind when the requested file is missing. Missing mast labels (two-masted hulls
  have no `mast3`) skip the part.
* Sail atlas `TEXTURES/object/sails/<S/SailTex>.tga.tx` (2900000 default): top half = square sails, bottom half = triangles
  (right angle at bottom-right), 3 x 2 cells each = six damage states with growing holes. OpenVCO picks the state from `RatioSailHP`.
* `ini/rigging.ini` holds the Storm-engine Rigging.dll parameters (sail wind response, rope/vant/flag widths); OpenVCO uses fixed
  billow and 1-pixel rope lines.
* `shipinfo.ini [<id>] ShipSize, speed1..3, speedmax, offsetN_min/max` is not used yet.
* `vidicon.ini`: scene classes `[little] [big] [huge]` (MaxDistance, Max/MinAngle in milliradians) and per-ship
  `MinDistance, DefaultDistance, DefaultAngle, CameraH`.

## Combat effects

* Broadside script `3Dfd side shell balls x 0 z scatter speed seed` (object = firing ship, second = target) and impact script `3DA`
  (`info/colo` floating text, `weff cannon` with `type, ammonum, chance, x, z`, or `weff wound`) are described in protocol.md.
  OpenVCO: cannonballs fly a ballistic arc for distance / speed (the server lands the volley after the same time, capped at 4 s);
  hits = floor(chance x ammonum) explosions on the hull, the rest are water splashes.
* Effect chain **[data]**: `ShellEffect.ini [type] shiphited1` -> `SpecialEffect.ini [name] effect = N` -> the section of
  `specialeffectres.ini` numbered N + 1 (`partNN name = <particles.ini systems>`, `specNN MODEL = *.drm`, `geomNN` model + motive).
  Round shot: zdbz -> effect 33 -> part34 "wy expYello". Muzzle: `CannonEffect.ini [<cannon model>] particle=PuTongPao1,...` plus
  part22 `can_fire1,cancloud1`. Sinking: `sink`, `largesmoke1`; bow spray `seafoam`; misses `watersplash`, `ball_splash_old`.
* `particles.ini` systems: technique (`particles_fire` additive, `particles` alpha, `particles_inv` inverse colour), texture,
  particles_num, lifetime and emissiontime (ms), emit_radius, speed, ddeviation, weight, `key_alpha`/`key_psize` = (value, ms).
  OpenVCO's interpretation of speed/weight units is approximate. Textures without alpha take alpha from brightness.
* NPC ship sinking: `Dead = 1` (0x0d) starts it; RemoveObject follows after the server's SinkSeconds.

## Land actions **[data]**

`ActGroup.ini`: the wire action id indexes `[prior]` (e.g. 14 -> 111, 12 -> 109) and the code names a clip in the section of the
entity's `ActionSet` (`[0] 111 = running0`, `103 = attacking0`, `307 = attack0_1`, `304 = wound0`, `101 = death0`, `403 = die0`).
OpenVCO plays 0x11/0x12 actions as one-shot clips (attack fallbacks attack0_1/attacking0), `3DA weff wound` as wound0, and keeps a
creature that was wounded in the last 3 s for its death clip when the server removes it (the emulator kills monsters with RemoveObject).

## Ship inertia (server, ShipManeuver) [Storm behaviour]

VCO is built on the Storm engine (GameProj.dll still has `SHIP::Move`), whose ship rules are described in
STORM_ENGINE_ANALYSIS.md 2.16. The server's planner (`ShipManeuver.Plan`, used for players and NPC ships) follows them,
written from that description, and stays authoritative: the client only draws the chords.
- **Two axes with inertia.** Speed and rate of turn each approach their ordered value exponentially. Storm advances an axis by
  dt x mass x (order - value) x accel while something is ordered and by dt x mass x (-value) x brake when nothing is. The
  server expresses the rates as times: 95 % of the way in `World.ShipAccelerationSeconds` (4 s, speed) and
  `World.ShipTurnAccelerationSeconds` (1.2 s, swing); 5 % left after `World.ShipDecelerationSeconds` (3 s) and
  `World.ShipTurnDecelerationSeconds` (0.9 s). VCO's data carries none of Storm's ship script parameters, so these stay
  server tuning.
- **Prediction.** Storm iterates the decay to predict the braking distance and the remaining rotation. With the
  exponential model these are speed x DecelerationSeconds / 3 and rate x TurnDecelerationSeconds / 3
  (`ShipManeuver.BrakingDistance`, `RemainingSwing`).
- **Helm.** Hard over until about 1.5 x `ShipTurnDecelerationSeconds` of swing before the course, then eased to a tenth: the rate is
  constant between a soft start and a soft end (Storm scales it from 90 degrees off, which made every turn drag). It is centred as soon as the predicted remaining swing covers the angle still to turn,
  so the bow meets the course instead of overshooting. Server addition: never less helm than the circle through the goal
  needs. Storm's AI only stops near a point and re-routes every 2 s; the server must end each order exactly on the goal.
- **Beside land.** Where the arc at full speed does not fit the water, a captain's order outside a fight is sailed at walking
  pace with a bow that swings up to `World.ShipHarbourTurn` (2) times faster: all of it at a quarter of her speed, nothing at
  half, and never above 15 degrees a second (`ShipManeuver.HarbourRateMost`), so nimble hulls gain little. In a fight, on open water and for NPC ships the rate stays the ship's own.
- **Speed.** She keeps her way in a turn (measured on BBO; until 2026-12-28 half speed). Storm's AI
  shortens sail from braking distance + 20 m, lets fly within 10 m and stops somewhere near the point. The server must end
  on the goal, so it lets fly when the braking distance reaches the distance to go. She coasts in on the decay and glides
  the last metres at `ArrivalShare` (20 %). A stop 15 units ahead from 12 u/s takes about 3 s. Server addition, as
  before: a goal inside the turning circle is taken at steerage way.
- **On the screen** (`OpenVCO.Client.World.ShipTrack` and `ShipHelm`, used by the client's `ShipMotion`). The chords are joined to one track
  of arcs; the drawn hull follows it with a rudder lag of 0.25 s (small) to 0.6 s (largest hulls), a rate of turn that
  builds up and dies away, and a heel that goes with the rate. Fixed steps of 1/120 s: the same path at 30 and 144 pictures a
  second. She is never more than 2.5 units and 8 degrees off the server's ship, whose place and bow alone count for guns, rams
  and boarding. On the world map she stands on the server's place and only the bow comes round softly (`ChartHelm`).
- **Permanent check** (`ShipTurningTests`): for 5 to 17 turning points at 30, 60 and 144 pictures a second: rate at most 1.27 x
  the ship's own, change of rate at most 4 x of it per second, no picture turns her further than that rate allows.
- **Bots.** `Navigator.Stop` always sends the stop at sea. Between two short chords the ship can look at rest for a moment,
  and a skipped stop let the chord chain sail on (AutoNavigateTests).
- **Wire.** Each chord's TURN is the bow's mean swing rate over the chord (signed), so the original client's constant-rate
  swing ends with the chord. A swing already under way when a new order comes in is carried over (`StartTurn` from the
  current chord).
- Not taken: Storm's sail-power speed model (sail area x wind-angle triples, rigging.ini).
- **Wind** (since 2026-12-21, WindRules in seanpcs.json `Rules.Wind`, Sessions/SeaWind.cs): BBO's server moves ships by the
  wind (docs/research/bbo-deep/sea.md section 4): high seas speed x min(level, 8) / 6 x (1 + 0.23 x (1 - angle / 90 deg)),
  the level walking 5-9 (a step every 60-140 s), the direction turning every 5-15 h; offshore maps a fixed level 7 and
  direction, the heading factor only. The scene state carries WindLevel (0.70 scale 0-12: land 3, storm 12) and
  WindOrient (radians, the direction it blows towards), sent again on every change.

## Ballistics (server, Ballistics) [Storm behaviour]

These are Storm's sea-AI cannon rules (STORM_ENGINE_ANALYSIS.md 2.16), written from their description.
- **Flight.** A ball leaves the gun port at height h (`Rules.CannonHeight`, 2.5 m) with speed v0 (the cannon's `BallSpeed`)
  and elevation a. It flies x = v0 t cos a, y = h + v0 t sin a - g t^2 / 2, with g = 9.81.
- **Range.** The range is where the ball comes down to the water.
- **Aim.** To hit a point at distance d the gun takes the flatter of the two elevations, the smaller root of the quadratic in
  tan a. A mortar would take the steeper one. The ball lands after d / (v0 cos a).
- **Landing time.** The server lands every volley (player -> NPC, NPC -> player, player -> player) after that flight time
  (`SeaWorld.FlightSeconds`). It used to wait d / v0, capped at 4 s. The Unity client still flies balls for d / speed
  (clamped 0.3..4 s), which is within the cosine of the elevation (about 2-4 % at these elevations).
- **Cannon range.** It stays the designed `Range` unless a cannon gets an `Elevation` (degrees); then the range is the
  ballistic range of BallSpeed at that elevation (`SeaWorld.CannonReach`, used by the range checks, the NPC stand-off and
  the item's Flight value). Every cannon of seanpcs.json reaches its designed range with a flat aim: range 150 at 60 m/s needs
  11.1 degrees (2.55 s of flight at full range) and range 195 at 60 m/s needs 15.2 degrees (3.37 s). See StormRulesTests.
- **Line of sight over land** (`World.CannonLineOfSight`, on). Before a broadside, the server traces the flat-aim arc
  (`Ballistics.Arc`, 8 chords from the gun port to the water at the target) through the scene's collision trees
  (`SceneCollision`, the decoded GM collision blocks; at sea the islands' hidden `small` hulls). This is the engine's
  trace over the island's tree, written from its description. A player whose arc meets land is told "Land is in the way
  of your guns." and keeps the ammunition. An NPC holds its fire and looks again a second later. The ball flies above the
  straight line (apex about 14 m at 180 m), so low reefs do not stop it and hills do.

## Server-side gaps seen while testing

* The open ocean scenes (group 1000) are not flagged SEA in the client INIs, so the emulator spawns the player there as a walking
  character (object kind 1) instead of a ship; sailing on works because moves still go through, but the player is drawn as a person.
* A sunk ship keeps her mounted cannons (`seanpcs.json` Rules `LoseCannonsOnSinking` false since commit 5ccec330); ships can only be repaired at a shipyard.

## Playthrough fixes (2026-12-04)

* **Sea exits fire while the ship is inside** (ClientSession.SeaExits.cs): once a second the ship's position is checked
  against the scene's walk-in links. Before, only a move from outside to inside took a link, so a ship that stopped in
  the "To the high seas" circle stayed. Links the ship is in when it enters a scene are held until it leaves them.
* **Leaving an offshore scene asks, as in 0.70** (2026-12-12): a player's ship that sails into one of an offshore scene's
  exits ("Go ashore" by the harbour, "To the high seas" out at sea) is not moved at once; the server opens the 0.70
  window dlgExitOffing ("Please choose": **Go to the Dock** / **Go to the Open Sea**) with the script `ShowShortWay` and
  closes it (`HideShortWay`) when the ship sails out again. The buttons send `GoPort` / `LeaveGroup` [RE: UILogic_Main
  dlgExitOffing.cpp]; either works from either exit. Both exits carry the gate marker (4000190, the blue anchor and ring
  of light) on the water, and a click on it still sails there and takes that exit. Playerbots keep the walk-in rule; the
  prologue and instance seas (19xxxxx) are not asked. A course set into an exit the ship arrived inside (the world-map
  arrival after "Go to the Open Sea" lies within the Athens mark's reach) now ends the hold, so sailing back onto the
  mark returns to the port. Sources: the window, its texture (interface/exitOffing.tga) and handlers are in 0.70 and BBO
  1.9; when the original server sent ShowShortWay is not recorded, so "inside an exit" is an estimate. Tests:
  SeaTransitionTests.
* **Offshore Leave button and pier** (2026-12-13, ClientSession.OffshoreDock.cs): in every offshore scene the server
  shows the 0.70 HUD "Leave" button (control Other_00000546, script `CanLeaveGroup 1`; greyed with `-1` while leaving is
  refused: attacked within 30 s, a boarding fight, prison; `0` elsewhere). Its `LeaveGroup` takes the high-seas exit
  from anywhere in the scene; a refused click says why in the chat. The scene's pier is an invisible pick object
  (model 4000065) at its dock door, the label "MEN..." of group "npc" in the scene's main GM (Athens 1024003: MEN02403 at
  (399.8, 257.7); 40 of the 42 offshore scenes with a way ashore have one; 1504003 and 1505003 fall back to their "Go ashore" exit), with the anchor
  cursor (SelectState 6, MOUSE.INI m1/m2). A click sails the ship to the water in front of it and puts in at the port
  (the "Go ashore" link). The 0.70 offshore GMs carry no jetty mesh; the original server placed pier objects (4000082
  Athens, 4000329 Algiers, 4000396-4000491 named piers) whose placement is not recorded, so none is drawn [server
  estimate]. Tests: SeaTransitionTests.
* **Provisions** (seanpcs.json `SupplyMealSeconds` 30, `SailorsPerProvision` 1, `SupplyDayMeals` 2, `LowSailSupplyPercent` 9,
  `MinProvisionMeals` 6, `SupplyDaySeconds` 1440): the crew eats a meal every 30 s on the high seas only, not offshore or
  in battles (BBO, docs/research/bbo-deep/sea.md; hhsj.17173.com 2007-11-17: "per minute = each time x 2"). A meal at full
  sail is one provision a sailor (17173 2007 and BBO; was one per 10 sailors), wounded
  ones included; with the sails lowered it shrinks in proportion down to 9 % with the sails all the way down or at anchor
  (17173 2007 "x 0.09"; IGG 2009 "lower the sail ... decrease the provision consumption"); fractions are carried to the
  next meal. The 2007 article has a whole provision per sailor at full sail; that would eat IGG's "several hundreds" for
  a beginner in minutes and keep the 0.70 "less than two days" warning and the HUD icon (SupplyDay below 3) lit for good,
  so the per-sailor figure is an estimate calibrated on those three [estimate]. The ship sheet's "Each Time Decrease",
  "Total Provisions" and "Last for N days at sea" (Suspend.ini SupplyCost / SupplySum / SupplyDay) follow every meal, at
  the current sail at sea and at full sail in port; the meal comes off the ship's Article page at once. Leaving port
  needs six full-sail meals aboard (17173 2007 "sailors x 6"); a server bot sets sail with two game days (BotProvisionDays).
  Earlier versions served one meal a game hour, then a game day, then six a game day (rc8, SHIP-08); the last two ate one
  or two provisions over a crossing (Soldier96 rc10 "provisions still dont consume when u sail in highseas"). The meal clock is
  kept in the save (`SupplyClock`). The provisions icon stands from 10 minutes before the end at the present sail (ours,
  `LowProvision*`, ProvisionWatch), from a third of the food for a ship whose full hold lasts under 30 minutes, and always below 0.70's
  three days; property SupplyMinutes carries the time for the hover text; the hungry-crew message comes once a game day. Sailing on without provisions is
  allowed at the slowest speed, with no Voyage EXP and scurvy.
* **Logging out at sea**: the character is saved at its last port (`LastPort`, else the port the sea belongs to), beside
  the Docker; older records saved at sea are moved there at login. No original source documents this; the C++ reference
  brings sunk ships back to the last port the same way.
* **Auto fire is idempotent**: a click on the ship already under auto fire changes nothing (the client's own auto fire
  clicks it repeatedly; each click used to fire at once and hand the helm back to the server).
