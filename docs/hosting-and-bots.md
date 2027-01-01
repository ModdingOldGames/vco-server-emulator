# Hosting the server and running bots

## Projects

| Project | Target | Role |
|---|---|---|
| `src/OpenVCO.Protocol` | netstandard2.1, C# 9 | Wire protocol: framing, credential fields, reader/writer, ids, property schema, packet builders and parsers for both directions. Shared by everything below. See [protocol.md](protocol.md). |
| `src/OpenVCO.Client` | netstandard2.1, C# 9 | Headless game client (Unity client and bots). |
| `src/OpenVCO.Bots` | netstandard2.1, C# 9 | `IBotBrain`, `BotRunner`, `WanderBrain`, and the playerbot framework: perception, navigation, world atlas, utility-AI behaviours and personas (see [bots.md](bots.md)). |
| `src/VoyageCentury.Core` | net9.0 | The emulator (world, sessions, handlers, data). `Hosting/EmbeddedServer` is its library entry point. |
| `src/VoyageCentury.Server` | net9.0 exe | Console host around `EmbeddedServer`. |
| `tests/OpenVCO.Protocol.Tests` | net9.0 xunit | Protocol unit tests incl. the C++ reference packet fixtures. |
| `tests/OpenVCO.Integration.Tests` | net9.0 xunit | Embedded server + headless client + bots against the real client install. |

The netstandard2.1 libraries have no UnityEngine references and use only APIs available in Unity's .NET Standard 2.1
profile, so their DLLs can be copied into a Unity project's `Assets/Plugins`.

## Running the server

### Console exe (development)

    start-server.bat                          (dotnet run, config/emulator.json)
    dotnet run --project src/VoyageCentury.Server -- --client-path "C:\Games\Voyage Century Online\voyage"

Options (all optional): `--root <dir>` (folder with config/ and data/), `--config <file>`, `--client-path <dir>`,
`--bind <ip>`, `--list-port <n>`, `--game-port <n>` (0 = ephemeral), `--bots <n>` / `--no-bots` (BotDirector),
`--playerbots <n>` / `--no-playerbots` and `--personas <a,b,..>` (in-process playerbots, see [bots.md](bots.md)),
`--population <n>` / `--no-population` / `--full-bots <n>` (the living population of persistent bot characters, abstract + full tiers,
see [bots.md](bots.md) "Population"),
`--no-console`, `-v` (packets on the console). The environment variable `VCO_CLIENT_PATH` overrides `ClientPath`,
`VCO_CONFIG` the config file. When ready the server prints `Ready list=<port> game=<port>`.

### Self-contained exe (offline play, no .NET install)

    dotnet publish src/VoyageCentury.Server -p:PublishProfile=win-x64

produces `publish/win-x64/VoyageCentury.Server.exe` (single file, ~70 MB) with `config/emulator.json` and `data/game/`
next to it. Accounts and logs are written next to the exe. Run it with `--client-path`.

**Offline play (2026-12-05): the server is started on its own, then the player.** `Start-Server.cmd` / `Start-Server.ps1`
(source `tools/server-scripts/`, copied into the publish folder and, by the Unity build, next to `OpenVCO2007.exe`) runs
`VoyageCentury.Server.exe` (`Server\` next to the script, else beside it) in its console on 127.0.0.1 ports 3000/3001 with
`--population 200 --full-bots 20 --bots 0` (playerbots: config; `-Population`, `-FullBots`, `-PlayerBots`, `-ClientPath`
override). Client install: `-ClientPath`, else `ClientPath` of the player's openvco.json
(next to the player in an installed game, else `%USERPROFILE%\AppData\LocalLow\DefaultCompany\OpenVCO2007Client`), else
the config. The same openvco.json is passed as `--local-cheats-file`: its `EnableCheats` (the client's "Enable cheats
(local game only)") gives the players on this computer the GM commands while it is on (docs/gm-commands.md), and its `OutfitVendors` (the
launcher's "More outfits and weapons in shops", read at the start) puts profession outfits and more weapons on the shelves (docs/outfit-vendors.md). It
refuses to start a second copy
when 3000 is taken. "Ready" comes within seconds; the population warms up behind it (docs/bots.md). Stop: Ctrl+C, `quit`,
closing the window (SIGHUP/SIGTERM handlers wait up to 4.5 s for the save) or `Stop-Server.cmd`, which sets the named
event `OpenVCO.Server.Stop.<list port>` the server waits on (clean stop with saves, then waits for the exit).
The server window does not select text with the mouse (QuickEdit is off while it runs, so a click cannot stop the world; the old mode comes back when it ends): copy text by the window menu, Edit, Mark, then Enter. The log file (`logs/emulator.log`) holds the same lines.

### In-process (library call)

```csharp
EmulatorSettings settings = EmulatorSettings.Load(root, configPath);   // or new EmulatorSettings { Root = root, ... }
settings.ClientPath = clientInstall;
settings.ListPort = 0; settings.GamePort = 0;                         // ephemeral
await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings, cancellationToken);
// server.ListPort / server.GamePort / server.Context / server.Bots / server.OnlineCount
await server.StopAsync();                                             // also on DisposeAsync; saves accounts
```

`EmbeddedServerOptions.ConfigureLogging = false` leaves the static log configuration to the host. Point
`AccountsFile`, `GuildsFile` and `LegacyCharactersFile` at a scratch folder for throwaway servers.

### Log file

`Logging` in `config/emulator.json` (defaults shown):

```json
"Logging": {
  "ConsoleLevel": "Info",
  "PacketsToConsole": false,
  "File": "logs/emulator.log",
  "FileLevel": "Info",
  "PacketsToFile": false,
  "MaxFileMB": 50
}
```

- `File`: appended to, relative to the server folder unless absolute. `""`, `null` or `"NUL"` = no log file.
- `FileLevel`: lines below it stay out of the file (`Debug`, `Info`, `Warn`, `Error`).
- `PacketsToFile`: packet hex dumps in the file. Off by default: they were about 98% of a 135 MB log. Switch on (with
  `MaxFileMB` 0 or large) only to capture a protocol trace, then off again. `PacketsToConsole` / the `-v` option /
  the console's `packets on` do the same for the console.
- `MaxFileMB`: when the file reaches this size it is renamed to `emulator.log.1` (replacing the previous one) and a new
  file is started, also at start when the existing file is already larger. `0` = no limit.
- If the file cannot be opened or written (read-only folder, disk full), the server warns on the console and runs on
  without a file.
- The older `"FileEnabled": false` still turns the file off; leave the key out otherwise.

Console output is controlled separately.

### Save files

All save files go through `Persistence/AtomicFile`: the new version is written whole beside the old one and then takes its
place, one writer at a time.

- **Held by another program.** Windows refuses to replace a file that any other program has open, even only for reading (owner's
  log 2026-12-26: 26 failed saves in 40 seconds). The new version then stays beside it (`guilds.json.<number>.new`, with a
  list `<number>.save` that marks it complete) and takes its place when the file is free, tried once a second. Nothing is lost
  meanwhile: a start after a crash or a normal stop reads the newer version.
- **Going back to an older program:** don't. An older one does not know what a newer one has saved and drops it, for example the
  equipment of docked ships. Each account carries the number of the program that saved it (`AccountRecord.SaveVersion`), and a server
  that finds a higher number than its own does not start: "This world was saved by a newer version of the game." Servers from
  before 2026-12-27 do not look at the number. For them the first start of a newer one leaves a copy beside the store,
  `accounts.json.pre-shipgear.bak`; it is made once and never written over.
  0.4.1 writes the number 2, so 0.4.0 refuses its worlds (it would lose the fitted Sea Mermaid); the copy of the 0.4.0 file is
  `accounts.json.pre-save2.bak`.
- **Files of one moment.** The auction house and fleets (`systems070.json`), the guilds, the colonies and the crops join the characters'
  file (`AccountRepository.Join`) and are always written with it, under one list. After a crash of the server all of them are new or all
  are old, so an article is either in a bag or in the auction house. The write waits until the running change is finished
  (`Synchronize`, the world lock), and many changes make one write.
- **A write that fails altogether** (disk full) stays due and is tried again every second; the last one, at the stop, ten times.
- **Held by another program at the start.** Before anything is loaded, all save files are read (`SaveFiles.Prepare`). A held one is
  waited for, 60 seconds for all of them together (`AtomicFile.ReadPatience`); after 3 seconds the log and the start window of the
  game name it. If it stays held, the server does not start (exit code 4) and says which file it is and what to do: close the
  program that uses it (a backup, a virus scanner, a cloud folder, an editor) or restart the computer, and start again. The file is
  not replaced, renamed or taken for empty, and nothing else is written.
- **Damaged content** (not JSON, for example after a power cut). Without the characters (`accounts.json`) the server does not start
  (exit code 5): put the file back from a backup; an update leaves one in `Backups` of the installation. Without any other file
  it goes on, and the next save keeps the damaged one as `name.unreadable-date`.
- **Something is missing since 0.3.0?** 0.3.0 waited 5 seconds and then went on without a file that was only held: auctions, guilds,
  colonies, crops, ground goods, bots or market prices looked empty, and the next save kept the old file as `name.unreadable-date`.
  When such a copy is whole, the server says so in its log at every start; it changes nothing by itself. By hand, for the auction
  house (`SaveRetryTests.An_auction_house_that_0_3_0_took_for_empty_comes_back_by_hand`): close the game and the server. In
  `Server\data` of the installation (server only: `data`) copy the whole folder somewhere first. Rename `systems070.json` to
  `systems070.json.aside`, rename `systems070.json.unreadable-date` to `systems070.json`, start again. What was put up for auction
  in between is only in the `.aside` file. Nothing missing: move the copy elsewhere.
- **Not covered:** `population.json` is written on its own and more rarely; a crash can cost the last minutes of it. `market.json`
  (price history, no silver or articles) goes with the characters at most every ten seconds, like `ground-items.json` with every
  change. A power cut can cost what Windows had not put on the disk yet.
- To delete a world by hand, delete the `.new` and `.save` files with it.

### Which path Unity uses

`VoyageCentury.Core` targets net9.0 (it uses current BCL APIs and C# 12). Unity 6's Mono scripting runtime cannot load
net9 assemblies, so **in the Unity player the offline server is the spawned exe**:

```csharp
using var server = await ServerProcess.StartAsync(new ServerProcessOptions
{
    ServerPath = @"...\VoyageCentury.Server.exe",   // or the .dll (run through dotnet)
    ClientPath = clientInstall,                      // ports default to 0 = ephemeral
});
var client = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "me", Password = "pw" });
```

`ServerProcess.Stop()` types `quit` on the server console (accounts are saved) and kills it after 60 s.
With `StopWithParent` the server gets `--parent <pid>`: when the game is gone, however it ended (crash, Task Manager), the
server saves and stops by itself. The world goes to the disk before the bots are ended, and a stop that hangs ends after 90 s.
Only one server runs a world folder (`data/world.lock`): a second one waits up to 60 s for one that is still saving, and ends
at once when the other takes players.
`EmbeddedServer` is the in-process path for .NET 9 hosts: tests, tools, a dedicated-server wrapper, or a future
CoreCLR-based Unity. Multi-targeting Core to netstandard2.1 would allow in-process hosting inside Unity; it is not done
(see "Known gaps").

## Headless client

```csharp
var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = 3000, Account = "anna", Password = "pw" });
client.EntitySpawned += e => ...; client.ChatReceived += line => ...; client.StatsChanged += changes => ...;
await client.ConnectAsync();                // list server -> game server, handshake
var characters = await client.LoginAsync(); // throws LoginFailedException on refusal
if (characters.Count == 0) { await client.RequestCreateInfoAsync(); await client.CreateCharacterAsync(new CharacterCreation { Name = "Anna" }); }
await client.EnterWorldAsync(0);
// every frame (Unity: Update on the main thread):
client.Pump();
client.MoveTo(x, z); client.Say("hi"); client.Interact(npc); client.Attack(monsterId); client.UseSkill(row); client.Command("3DWALK");
```

`JoinAsync()` does connect + login + create-if-empty + enter in one call. The socket is read on a background task that
only queues messages; `Pump()` applies them to `World` (scene, self, players, NPCs, monsters, item views, tables,
chat, dialogue) and raises the events on the calling thread. `PumpUntilAsync(condition, timeout)` is for tools/tests.

## Bots: BotDirector and OpenVCO.Bots

There are two kinds of bots. They can run at the same time.

| | BotDirector (server side) | OpenVCO.Bots (client side) |
|---|---|---|
| Where | Inside the server process (`Sessions/BotDirector.cs`). | Any process: a tool, a test, Unity, or alongside the server. |
| How it talks | Raw packets over a loopback TCP connection to the game port; skips login. | A full `GameClient`: list server, handshake, login, character, enter world - the same path as a player. |
| Identity | Account name starting with `bot` (from data/game/bots.json); the server gives it a temporary, unsaved character. | Real accounts `<prefix>01`, `<prefix>02`, ... with saved characters. |
| Behaviour | Fixed script: wander near spawn, chat lines from bots.json, visit shops, attack monsters, emotes, answer chat. | Pluggable `IBotBrain` with the client's world state: `WanderBrain`, or persona brains that grind, trade between ports, craft, gather, fight at sea, socialise and obey whispered commands ([bots.md](bots.md)). |
| Control | `Bots.Enabled` / `Bots.Count` in config, `--bots N`, console command `bots <n>`. | In the server exe: `PlayerBots.Count` / `--playerbots N` (console `playerbots`); elsewhere `new BotRunner(options, i => PersonaBrain.Create(...)).RunAsync(count, ct)`. |
| Purpose | Populate the world cheaply; keep working without the client libraries. | The "playerbot door": bots that see and act exactly like players, testable against the real protocol. |

A third, layered on top: the **population** (`VoyageCentury.Core/Population`, `Population.Enabled` / `--population N`):
hundreds of saved characters whose far-away majority is simulated on the server (abstract tier) and whose members near a
real player are played by in-process OpenVCO.Bots clients (full tier). Console command `population [n]` lists them with
the tick health. See [bots.md](bots.md) "Population".

**Auto-provisioning** (server config `Bots.AutoProvision`, default true; `Bots.AccountPrefix`, default `ovbot`): when an
account whose decoded name starts with the prefix logs in with no character, the server creates one named after the
account, or `Bots.CharacterNames[account]` when set (sex and people by the account's name, clothes to match, first city). Client bots therefore need no registration or creation step.
(The emulator has no registration anyway - any login opens an account - so provisioning is about the character.)
Every kind of bot, simulated ones too, has a sex, face and hair colour that keep by his name (`Data/BotLooks.cs`); bots of older saves
change to theirs once, players' characters never. Which first names are women's and which men's is in `Data/BotNames.cs`, half and
half; a new built-in name must be added there. White hair is rare (one in ten). BotDirector's characters also wear one of a few simple
level 1 clothes. With `CharacterModels.BalancedFemalePercent` set, that share decides the sex, and new simulated bots and the hosted ones get a name to fit it.
Keep the prefix different from `bot`, which BotDirector's temporary characters use on EnterWorld.

```csharp
var runner = new BotRunner(new BotRunnerOptions { ListPort = 3000, AccountPrefix = "ovbot" }, i => new WanderBrain());
runner.Log += Console.WriteLine;
await runner.RunAsync(count: 3, cancellationToken);      // each bot: JoinAsync, then Pump + brain.Tick every 100 ms
// runner.Bots[i].Status / .Client.World / .MaxDistanceFromSpawn
```

A brain implements `void Tick(BotContext context)`; the context exposes `Client` (all actions and events), `World`,
`Self`, `Position`, `Spawn`, `Time`, `DeltaTime`, `Random` and a `Memory` blackboard. Ticks run on the bot's own
loop after `Pump()`, so brains need no locking.

## Tests

    dotnet test tests/OpenVCO.Protocol.Tests
    dotnet test tests/OpenVCO.Integration.Tests      (needs the client install; skipped otherwise)

**Set `VCO_CLIENT_PATH` for a full run, also when the tests find the install by themselves.** A few tests read the variable directly:
`ItemPictureTests.Discovered_articles_show_the_picture_of_their_entry_in_the_catalogue` fails without it with
"Value cannot be null. (Parameter 'paths')". That is the missing setting, not a fault in the code.

The integration tests find the client via `VCO_CLIENT_PATH`, `../Voyage Century Online 0.70/voyage`,
`../Voyage Century Online/voyage` or `../voyage`. They are written for 0.70: against beta 1.21 about 30 tests of 0.70 content
(town guards, courts, treasure maps, shop icons, settled ports) fail, because the server then loads `generated-121`.
They start `EmbeddedServer` on ephemeral ports with scratch account files, then: server list, login, character
creation (and a refused bad name), enter world, inventory/tables/NPCs/monsters present, a second player sees the
first's spawn, movement and chat, NPC dialogue; 3 WanderBrain bots for 10 s (moved, confirmed by the server, server
still accepts logins, no errors logged, bot accounts provisioned); and the spawned-exe path via `ServerProcess`.

### Game clock (fast simulation tests)

All game time goes through `OpenVCO.Protocol.GameClock`: the server's ticks, timers and `PeriodicTimer`s (via
`GameTimeProvider`), movement, cooldowns, buffs, crops, the population sim, the headless `GameClient.Now` and the bots.
In production nothing changes it, so it passes the system clock through (speed 1, no offset).

Tests that wait out game minutes (voyages, autopilot routes, farming, gathering, bot routines) run it faster:

- `ClockGear.WhileMoving(client)` / `new ClockGear(20, () => pilot.Context.See.IsMoving)`: 20x while the character is
  under way, real time whenever it stops to talk, trade or change scene (a global 20x makes a 6 s dialogue timeout
  0.3 real seconds, which JIT and latency then miss). Call `gear.Shift()` in the drive loop.
- `client.PumpUntilUnderWayAsync(cond, gameTimeout)`: a pump with a game-time deadline and that gear.
- `GameWait.UntilAsync`, `GameWait.Timeout` (a CancellationTokenSource on game time), `client.PumpForAsync(gameSpan)`.
- `GameClock.Faster(4)` for whole bot runs whose requests tolerate it (`BotRunner` ticks on `GameClock.Delay`).

Deadlines of what a test waits *for* in game time move to the game clock; upper bounds that only guard against a hang
stay real (`PumpUntilAsync`). The integration tests share one `[Collection("server")]` and run one after another, so the
static clock never has two owners; a test that changes the speed restores it (the gears are `IDisposable`).

Running with per-test timings:

    VCO_CLIENT_PATH=".../voyage" dotnet test tests/OpenVCO.Integration.Tests --logger "trx;LogFileName=it.trx" --logger "console;verbosity=normal"

Running everything in parallel shards (separate processes, so no shared statics; about 20 minutes with 4 shards on a
24-thread machine instead of over an hour serially):

    VCO_CLIENT_PATH=".../voyage" tools/test-shards.sh -n 4 [-t earlier-run.trx] [-o TestResults/shards]

`-t` balances the shards on the durations of an earlier TRX; without it the class weights in `tools/test-weights.txt`
(seconds per class from a full run) are used, longest class first onto the lightest shard. Every test has a hard limit of
15 minutes (`OPENVCO_TEST_HANG`, a `--blame-hang-timeout`), so a hung test ends its shard instead of holding the run. The
long bot simulations run on a fast game clock: the Profession Mentor chain in eight segment classes
(`BotProfessionChain7xxTests`, 30x, each from a saved character record; `OPENVCO_CHAIN_FULL=1` plays it whole), the
stories at 20x and the arena runs at 4x, none over about 5 minutes. The shards write shard<i>.log/.trx (plus protocol and
formats) to the output folder; the exit code is 0 only when every shard passed.

## Known gaps

- Core is net9.0 only; Unity hosts the server out of process.
- The emulator keys accounts by the encrypted identity bytes and ignores passwords (see protocol.md section 4).
- NPC versus monster is inferred from model ids on the client.
- The client does not predict its own movement; it follows the server's 0x2a echo (fine on localhost).
- The signed handshake modes are not implemented.

## Land collision

Every move is validated on the server (`ClientSession.Navigation.cs`), for players, playerbots and server-driven
approaches (auto-attack, gathering, broadside steering, link clicks) alike:

- **Masks** (`OpenVCO.Formats.Navigation.SceneNavigation.ForMovement`): at sea the scene's walk patch, which in sea scenes is
  a flat water mesh at y = 0 (54 of 55 sea scenes, 34 triangles in Athens Offshore, 10,481 on the open ocean 1000001),
  minus every cell that visible scene geometry above y = 0.2 (`NavGrid.LandAboveWater`) overlaps anywhere, not only at
  the cell centre (the part of each triangle above the waterline is clipped out and tested against the whole cell; cells
  are 1-12 m, and centre tests had left half-beach cells open, so a move to (330, 200) in Athens Offshore ran over the beach
  near (316, 214)). So an open cell holds no land at all. The mesh cuts the coasts only
  coarsely and leaves small islands and rocks in the water, which the original client showed ships sailing through
  (original-client-reference.md section 41); on land the walk patch. Not bounded: sea scenes without a walk patch (1000004),
  raised deck patches (prologue 1900002/1900124), walking on a sea-level patch (an island after coming ashore) and
  PATH-only land scenes. The PATH grids are not used at sea: their `[Path]` frame does not line up with the water mesh
  (at best 75 % agreement in 1024003, about 50 % on the ocean, in any orientation).
- **A move** (`0x12`, or a native path `#` from the client's findpath option) that stays on open cells goes straight
  through. "Stays on open cells" is exact: `LineOfSight`, `LineOfSightClear` and `ClipToOpen` walk every cell the
  segment touches (a supercover walk, both side cells where it passes a corner) instead of sampling it every half cell,
  which cut corners of closed cells and missed thin rocks on long legs. The manoeuvre chords (ShipManeuver) are checked
  the same way. Otherwise it is routed with A* over the mask (8-neighbour, line-of-sight smoothed); each leg is one
  `0x2a` placement and the next is sent when it ends. A click on land is snapped to the nearest open cell within 24 cells
  (the ship stops at the coast); deeper inland, or when no route exists, the ship stops where the straight course meets the
  coast. A start already off the mask (GM teleport) is not trapped.
- **Sea clearance** (`NavGrid.SeaClearance`, 3 m; sea grids except the 1/22-scale world map): a ship is not a point, and
  hulls of 4-12 m beam were drawn through low rocks that the cell-centre test leaves open (Unity report, 2026-12-05). Cells
  within the clearance of land are kept open for moves (port marks and exits on the coast still work) but route planning
  avoids them: a straight course is only taken when it stays clear (`LineOfSightClear`, the clearance waived near either
  end), A* charges 6x for near-land cells and smooths with the clearance check, NPC wander goals and steering use it too.
  Raised vertices of small rocks also close their own cells. Unity keeps the drawn hull within 2.5 m of the server track.
  Test: SeaClearanceTests (Athens Offshore rocks: routes keep at least the clearance off each rock).
- **Coast stand-off**: a goal moved off the land (a click on a beach or inland, snapped or clipped to the coast) is moved to the nearest point with open water all round within 4 m that the last leg still sees (`ClientSession.StandOff`, CoastStandOff [server]), so the drawn hull does not lie on the sand; unchanged in narrow channels.
- **Sweep test** (SeaLandSweepTests): every sea scene with land, 40 seeded moves each (`VCO_SEA_SWEEP_MOVES` for more),
  from the main water to water and to clicks anywhere, planned as the server plans them (`ClientSession.PlanRoute`) and
  sailed as its manoeuvre (`ClientSession.PlanManoeuvre`); every leg and chord is sampled at <= 0.5 m against the land
  triangles themselves (`NavGrid.LandTriangles`), not the grid. With 600 moves a scene: before the fix 326 of 35,400
  moves on land (0.70, 59 scenes) and 304 of 30,600 (1.21, 51 scenes); after it 0 and 0.
- **Links** whose centre is on land (ocean port marks lie up to 13 units inland, radius 6), or in water cut off from the
  scene's main body of water (the largest 4-connected region of the mask: the Hamburg mark sits in a river pocket), are
  widened by the distance to the nearest cell of the main water, and a click on such a point is sent to that cell, so a
  ship stopped at the coast still enters the port. The once-a-second sea-exit check (`ClientSession.SeaExits.cs`
  `InSeaExit`) uses the same widened reach (`SeaExitReach`) as moves; before, it used the plain radius and a ship that
  stopped at the coast in front of a mark stayed outside. Tested for all 55 ocean port marks (22 with the centre on land):
  `ServerCompletionTests`.
- **Stranded ships**: a ship on land or in a pocket of water cut off from the main water (an arrival point, an old
  position) is first sent to the nearest main-water cell and routed on from there; a route inside its own pocket is still
  taken. Sea arrivals are put in the main water. An order that cannot move the ship at all is answered ("Land blocks the
  way: there is no sea route to that point.") instead of being dropped silently. (Unity playthrough: from (300, -290) off
  Lisbon the route ended in a dead end at (190.4, -248.7) and later orders started no leg.)
- **Land arrivals** without a given position (`/go`, deaths, prison release) use the arrival point of a link into the
  scene (the dock's "Go ashore" arrival first), moved onto the walk patch, instead of the walk patch centre, which can lie
  under scenery (`/go 1011002` put the player under the Lisbon tree canopy at (-24.4, -12.3)).
- Sea arrival points on land (several ocean
  arrivals lie up to 25 units inland) are moved to the nearest water; NPC/pirate ship stations likewise (none are on land
  today; they hold station and do not sail).
- `World.Collision` (default true) switches it off for debugging.
- Tests: `tests/OpenVCO.Integration.Tests/LandCollisionTests.cs`.
