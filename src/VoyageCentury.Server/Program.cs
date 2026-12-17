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
//   --no-console         do not read commands from stdin (for hosts that spawn the exe)
//   --local-cheats       GM commands for the players connected from this machine (not bots); docs/gm-commands.md
//   --local-cheats-file <file>  the same, switched on and off live by "EnableCheats" in that JSON file (the client's openvco.json)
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

using var stopping = new CancellationTokenSource();
using var saved = new ManualResetEventSlim();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    stopping.Cancel();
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
catch (InvalidOperationException exception) when (exception.Message.StartsWith("No scene files", StringComparison.Ordinal))
{
    // wrong client path (EmbeddedServerOptions.RequireClientScenes): already logged as an error; stop instead of serving a
    // world without scenes and with every quest hidden
    Console.Error.WriteLine(exception.Message);
    return 2;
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
    saved.Set();
}
return 0;
