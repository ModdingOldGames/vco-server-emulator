using System.Globalization;
using System.Net.Sockets;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Logging;
using VoyageCentury.Server;

// Command line (all optional):
//   --root <dir>         folder with config/ and data/ (default: found by walking up from the working/program folder)
//   --config <file>      settings JSON (default: VCO_CONFIG or <root>/config/emulator.json)
//   --client-path <dir>  original client install (the folder that holds resource/)
//   --bind <ip>  --list-port <n>  --game-port <n>  (0 = ephemeral; the bound ports are printed as "Ready list=.. game=..")
//   --bots <n>           start n server-side BotDirector bots;  --no-bots
//   --playerbots <n>     host n OpenVCO.Bots playerbots in-process (loopback clients with persona brains); --no-playerbots
//   --personas <a,b,..>  persona keys for the playerbots, used in turn (grinder, trader, crafter, gatherer, socialite, pirate, adventurer)
//   --population <n>     run the living population with n characters (abstract + full LOD bots, docs/bots.md); --no-population
//   --full-bots <n>      most population bots played by in-process clients at once (Population.MaxFullBots)
//   --population-sync    build the population before "Ready" (default: Ready at once, population warms up in the background)
//   Stop: Ctrl+C, "quit" on the console, closing the window, or the named event OpenVCO.Server.Stop.<list port> (Stop-Server.cmd)
//   --parent <pid>       the game that started this server: when that process is gone, however it ended, save and stop
//   --no-console         do not read commands from stdin (for hosts that spawn the exe)
//   --local-cheats       GM commands for the players connected from this machine (not bots); docs/gm-commands.md
//   --local-cheats-file <file>  the same, switched on and off live by "EnableCheats" in that JSON file (the client's openvco.json)
//   --outfit-vendors     merchants sell profession outfits (docs/outfit-vendors.md); also "OutfitVendors": true in the --local-cheats-file
//   --merge-config <defaults> <config>  add the settings <config> lacks from <defaults>, keep the rest, and exit
//   -v                   echo packets to the console
string? Option(string name)
{
    int index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

if (Array.IndexOf(args, "--merge-config") is int merge and >= 0)
{
    if (merge + 2 >= args.Length)
    {
        Console.Error.WriteLine("usage: --merge-config <defaults.json> <emulator.json>");
        return 2;
    }
    try
    {
        Console.WriteLine(ConfigMerge.MergeFiles(args[merge + 1], args[merge + 2]));
        return 0;
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
    {
        Console.Error.WriteLine("merge-config failed: " + exception.Message);
        return 1;
    }
}

int? Number(string name) => Option(name) is { } text && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : null;

EmulatorSettings settings = EmulatorSettings.Load(Option("--root"), Option("--config"));
if (Option("--client-path") is { } clientPath) settings.ClientPath = clientPath;
// The item catalogue (data/game/itemprops.json: WearProp, WearModel, Kind ...) loads lazily from the default root found by
// walking up from the working folder; a server started with --root elsewhere had no catalogue: nothing was wearable from
// the article / item tabs and worn weapons and tools showed no RightHand model.
VoyageCentury.Core.Data.ItemCatalog.Load(settings);
if (Option("--bind") is { } bindAddress) settings.BindAddress = bindAddress;
if (args.Contains("--local-cheats")) settings.Admin.LocalCheats = true;
if (Option("--local-cheats-file") is { } cheatsFile) settings.Admin.LocalCheatsFile = Path.GetFullPath(cheatsFile);
if (args.Contains("--outfit-vendors") || settings.Admin.LocalCheatsFile is { } playerFile && EmulatorSettings.FileSwitch(playerFile, "OutfitVendors"))
    settings.World.OutfitVendors = true;
if (Number("--list-port") is { } listPort) settings.ListPort = listPort;
if (Number("--game-port") is { } gamePort) settings.GamePort = gamePort;
if (Number("--bots") is { } botCount)
{
    settings.Bots.Enabled = botCount > 0;
    settings.Bots.Count = botCount;
}
if (args.Contains("--no-bots")) settings.Bots.Enabled = false;
if (Number("--playerbots") is { } playerBotCount) settings.PlayerBots.Count = Math.Max(0, playerBotCount);
if (args.Contains("--no-playerbots")) settings.PlayerBots.Count = 0;
if (Number("--population") is { } populationSize)
{
    settings.Population.Enabled = populationSize > 0;
    settings.Population.Size = Math.Max(0, populationSize);
}
if (args.Contains("--no-population")) settings.Population.Enabled = false;
if (Number("--full-bots") is { } fullBots) settings.Population.MaxFullBots = Math.Max(0, fullBots);
if (Option("--personas") is { } personas) settings.PlayerBots.Personas = personas.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
Log.PacketsToConsole = args.Contains("-v");
// a click into the console window must not freeze the world (ConsoleQuickEdit); the old mode comes back at the end
ConsoleQuickEdit.SwitchOff();

using var stopping = new CancellationTokenSource();
using var saved = new ManualResetEventSlim();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    stopping.Cancel(); // the end below (or ProcessExit) gives the window its old console mode back
};
// Closing the console window / logoff / shutdown (SIGHUP, SIGTERM on Windows): stop and save before the process goes
// (Windows allows ~5 s after a close event).
void OnSignal(System.Runtime.InteropServices.PosixSignalContext context)
{
    context.Cancel = true;
    stopping.Cancel();
    saved.Wait(TimeSpan.FromSeconds(4.5));
}
using var hangUp = System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGHUP, OnSignal);
using var terminate = System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGTERM, OnSignal);

// A stop that hangs must not leave a process nobody sees: 90 s for saving, then the end.
stopping.Token.Register(() =>
{
    var last = new Thread(() =>
    {
        Thread.Sleep(TimeSpan.FromSeconds(90));
        Log.Error("Server", "The stop took longer than 90 s; ending now.");
        ConsoleQuickEdit.Restore();
        Environment.Exit(3);
    }) { IsBackground = true, Name = "stop limit" };
    last.Start();
});

if (Number("--parent") is { } parentId) WatchParent(parentId);

// One server per world folder; an earlier one that is still saving gets its time.
string worldFolder = Path.GetDirectoryName(settings.Resolve(settings.AccountsFile)) ?? ".";
using WorldLock? world = await WorldLock.TakeAsync(worldFolder, TimeSpan.FromSeconds(60), () => Listens(settings.ListPort), stopping.Token);
if (world == null)
{
    if (stopping.IsCancellationRequested) return 0;
    Log.Error("Server", $"Another server already runs the world in {worldFolder}.");
    return 1;
}

EmbeddedServer server;
try
{
    // Ready at once; the population warms up behind it (--population-sync: create it before Ready, as before)
    server = await EmbeddedServer.StartAsync(settings, stopping.Token,
        new EmbeddedServerOptions { PopulationInBackground = !args.Contains("--population-sync") });
}
catch (SocketException exception)
{
    Log.Error("Server", $"Could not listen: {exception.Message} (is another copy of the server running?)");
    return 1;
}
catch (OperationCanceledException) when (stopping.IsCancellationRequested)
{
    return 0; // asked to stop before it had loaded: nothing has changed yet
}
catch (VoyageCentury.Core.Persistence.NewerSaveException exception)
{
    Log.Error("Server", exception.Message);
    return 2;
}
catch (InvalidOperationException exception) when (exception.Message.StartsWith("No scene files", StringComparison.Ordinal))
{
    // wrong client path (EmbeddedServerOptions.RequireClientScenes): already logged as an error; stop instead of serving a
    // world without scenes and with every quest hidden
    Console.Error.WriteLine(exception.Message);
    return 2;
}
catch (VoyageCentury.Core.Persistence.SaveFileException exception)
{
    // the game reads this line (OpenVCO.Client ServerProcess) and says it in the player's language
    Log.Error("Save", exception.Message);
    Console.Error.WriteLine($"{(exception.Damaged ? "Save file damaged" : "Save file locked")}: {exception.File}");
    return exception.Damaged ? 5 : 4;
}

PlayerBotHost? playerBots = PlayerBotHost.Start(server, stopping.Token);

// Stop-Server.cmd sets this named event (Windows): a clean stop with saves, like Ctrl+C or "quit".
EventWaitHandle? stopEvent = null;
if (OperatingSystem.IsWindows())
{
    try
    {
        stopEvent = new EventWaitHandle(false, EventResetMode.AutoReset, $"OpenVCO.Server.Stop.{server.ListPort}");
        _ = Task.Run(() =>
        {
            if (WaitHandle.WaitAny([stopEvent, stopping.Token.WaitHandle]) == 0)
            {
                Log.Info("Server", "Stop requested (Stop-Server).");
                stopping.Cancel();
            }
        });
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
    {
        Log.Warn("Server", $"stop event unavailable: {exception.Message}");
    }
}

if (!args.Contains("--no-console"))
    new ServerConsole(server.Context, server.Bots, server.Commands, stopping, playerBots).Start();

try
{
    await server.Completion;
}
finally
{
    if (playerBots != null) await playerBots.DisposeAsync();
    await server.DisposeAsync();
    stopEvent?.Dispose();
    ConsoleQuickEdit.Restore();
    saved.Set();
}
return 0;

bool Listens(int port)
{
    if (port <= 0) return false;
    try
    {
        using var probe = new TcpClient();
        return probe.ConnectAsync("127.0.0.1", port).Wait(500) && probe.Connected;
    }
    catch (Exception exception) when (exception is AggregateException or SocketException)
    {
        return false;
    }
}

void WatchParent(int id)
{
    System.Diagnostics.Process? parent = null;
    try
    {
        parent = System.Diagnostics.Process.GetProcessById(id);
        _ = parent.Handle; // held open: the number cannot go to another process meanwhile
    }
    catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
    {
        Log.Warn("Server", $"The game that started this server (process {id}) is not there: {exception.Message}");
        if (exception is not System.ComponentModel.Win32Exception) stopping.Cancel();
        return;
    }
    Log.Info("Server", $"Watching the game, process {id}: this server saves and stops when it is gone.");
    var watch = new Thread(() =>
    {
        parent.WaitForExit();
        Log.Info("Server", "The game is gone; saving and stopping.");
        stopping.Cancel();
    }) { IsBackground = true, Name = "parent watch" };
    watch.Start();
}
