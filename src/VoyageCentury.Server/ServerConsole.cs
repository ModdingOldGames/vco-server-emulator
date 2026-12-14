using VoyageCentury.Core.Commands;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Server;

public sealed class ServerConsole
{
    private const string Tag = "Console";

    private readonly ServerContext _context;
    private readonly BotDirector _bots;
    private readonly CommandRouter _commands;
    private readonly CancellationTokenSource _stopping;
    private readonly PlayerBotHost? _playerBots;

    public ServerConsole(ServerContext context, BotDirector bots, CommandRouter commands, CancellationTokenSource stopping, PlayerBotHost? playerBots = null)
    {
        _context = context;
        _bots = bots;
        _commands = commands;
        _stopping = stopping;
        _playerBots = playerBots;
    }

    public void Start()
    {
        var thread = new Thread(Run) { IsBackground = true, Name = "console" };
        thread.Start();
    }

    private void Run()
    {
        Log.Info(Tag, "Type 'help' for commands.");
        while (!_stopping.IsCancellationRequested)
        {
            string? line;
            try
            {
                line = Console.ReadLine();
            }
            catch (IOException)
            {
                return;
            }
            if (line == null) return;
            string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) continue;
            try
            {
                Execute(words, line);
            }
            catch (Exception exception)
            {
                Log.Error(Tag, exception);
            }
        }
    }

    private void Execute(string[] words, string line)
    {
        switch (words[0].ToLowerInvariant())
        {
            case "help":
                Log.Info(Tag, "players | bots <count> | playerbots | population [n] | say <text> | givepet <player> <species> [level] | money <player> <silver> | goto <player> <scene> <x> <z> | missing | commands | packets on|off | save | quit");
                break;
            case "players":
                lock (_context.World.Sync)
                {
                    Log.Info(Tag, $"{_context.World.Sessions.Count} in the world");
                    foreach (ClientSession session in _context.World.Sessions)
                    {
                        (float x, float z) = session.Mover!.Now();
                        Log.Info(Tag, $"  {session.Name,-16} object {session.ObjectId} scene {session.Scene} at {x:F1}, {z:F1}{(session.AtSea ? " (at sea)" : "")}");
                    }
                }
                break;
            case "bots" when words.Length == 2 && int.TryParse(words[1], out int count) && count is >= 0 and <= 200:
                _bots.SetCount(count, _stopping.Token);
                Log.Info(Tag, $"{count} bot(s)");
                break;
            case "playerbots":
                if (_playerBots == null) Log.Info(Tag, "No playerbots (start with --playerbots <n> or set PlayerBots.Count).");
                else foreach (string description in _playerBots.Describe()) Log.Info(Tag, description);
                break;
            case "population":
            {
                VoyageCentury.Core.Population.BotPopulation? population = VoyageCentury.Core.Population.BotPopulation.Find(_context);
                if (population == null) Log.Info(Tag, "No population (start with --population <n> or set Population.Enabled).");
                else foreach (string description in population.Describe(words.Length > 1 && int.TryParse(words[1], out int most) ? most : 25)) Log.Info(Tag, description);
                break;
            }
            case "givepet" when words.Length >= 3:
            case "money" when words.Length == 3:
            case "goto" when words.Length == 5:
                lock (_context.World.Sync)
                {
                    ClientSession? who = _context.World.FindPlayer(words[1]);
                    if (who == null) { Log.Info(Tag, $"No player {words[1]} in the world."); break; }
                    switch (words[0].ToLowerInvariant())
                    {
                        case "givepet":
                        {
                            // GM tool (docs/pets.md): the species by key or name (spaces as _), the whistle into the bag
                            int level = words.Length > 3 && int.TryParse(words[^1], out int l) ? l : 1;
                            string species = string.Join(' ', words[2..(words.Length > 3 && int.TryParse(words[^1], out _) ? ^1 : ^0)]).Replace('_', ' ');
                            Log.Info(Tag, who.GivePet(species, level) is { } pet ? $"{who.Name} got a {pet.Name} (level {pet.Level})" : $"No species {species} or no bag room.");
                            break;
                        }
                        case "money" when long.TryParse(words[2], out long silver):
                            who.SetMoney(silver);
                            Log.Info(Tag, $"{who.Name} has {silver} silver");
                            break;
                        case "goto" when int.TryParse(words[2], out int scene) && float.TryParse(words[3], System.Globalization.CultureInfo.InvariantCulture, out float gx) && float.TryParse(words[4], System.Globalization.CultureInfo.InvariantCulture, out float gz):
                            if (scene == who.Scene) who.TeleportTo(gx, gz);
                            else who.EnterScene(scene, new System.Numerics.Vector3(gx, 0, gz));
                            Log.Info(Tag, $"{who.Name} to {scene} {gx},{gz}");
                            break;
                    }
                }
                break;
            case "say" when words.Length > 1:
                _context.World.Broadcast(ChatPackets.SystemMessage(line[(line.IndexOf(' ') + 1)..], SystemMessageKind.System), "(broadcast)");
                break;
            case "missing":
                var missing = Log.MissingSummary();
                Log.Info(Tag, missing.Count == 0 ? "Nothing unhandled so far." : $"{missing.Count} unhandled thing(s):");
                foreach ((string what, int seen) in missing) Log.Info(Tag, $"  {seen,5} x {what}");
                if (_playerBots != null)
                {
                    List<string> diagnostics = _playerBots.Diagnostics().ToList();
                    Log.Info(Tag, diagnostics.Count == 0 ? "Playerbots: no client problems, no failed behaviours." : $"Playerbots: {diagnostics.Count} diagnostic line(s):");
                    foreach (string diagnostic in diagnostics) Log.Info(Tag, "  " + diagnostic);
                }
                break;
            case "commands":
                Log.Info(Tag, "Implemented: " + string.Join(' ', _commands.Implemented));
                Log.Info(Tag, "Not implemented: " + string.Join(' ', _commands.NotImplemented));
                break;
            case "packets" when words.Length == 2:
                Log.PacketsToConsole = words[1].Equals("on", StringComparison.OrdinalIgnoreCase);
                Log.Info(Tag, $"Packets to console: {(Log.PacketsToConsole ? "on" : "off")}");
                break;
            case "save":
                VoyageCentury.Core.Population.BotPopulation.Find(_context)?.Save();
                _context.Accounts.Save();
                Log.Info(Tag, "Saved.");
                break;
            case "quit" or "exit" or "stop":
                _stopping.Cancel();
                break;
            default:
                Log.Info(Tag, "Unknown command. Type 'help'.");
                break;
        }
    }
}
