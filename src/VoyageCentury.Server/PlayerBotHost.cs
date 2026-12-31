using OpenVCO.Bots;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Population;

namespace VoyageCentury.Server;

/// <summary>
/// Runs OpenVCO.Bots playerbots inside the server process: a BotRunner whose headless clients connect over loopback to
/// this server's own list port, each driven by a persona brain. Characters are auto-provisioned (Bots.AutoProvision)
/// under Bots.AccountPrefix + index with the persona's name, and saved like any player's, so they level over time.
/// </summary>
public sealed class PlayerBotHost : IAsyncDisposable
{
    private const string Tag = "PlayerBots";

    private readonly PlayerBotParties _parties;
    private readonly CancellationTokenSource _stopping;
    private readonly Task _running;

    private PlayerBotHost(BotRunner runner, IReadOnlyList<Persona> personas, PlayerBotParties parties, CancellationTokenSource stopping, Task running)
    {
        Runner = runner;
        Personas = personas;
        _parties = parties;
        _stopping = stopping;
        _running = running;
    }

    public BotRunner Runner { get; }
    public IReadOnlyList<Persona> Personas { get; }

    /// <summary>Starts settings.PlayerBots.Count bots against the running server (null when the count is 0).</summary>
    public static PlayerBotHost? Start(EmbeddedServer server, CancellationToken cancellationToken)
    {
        EmulatorSettings settings = server.Settings;
        PlayerBotSettings options = settings.PlayerBots;
        if (options.Count <= 0) return null;
        if (!settings.Bots.AutoProvision)
            Log.Warn(Tag, "Bots.AutoProvision is off: playerbot accounts without a character will create their own.");

        WorldAtlas atlas = WorldAtlas.Load(settings.Resolve(Path.Combine("data", "game")),
            Path.GetFileName(VoyageCentury.Core.Data.GeneratedContent.Folder(settings)));
        atlas.ShopMadeCaps = server.Context.Data.ShopMadeCaps;
        foreach (string problem in atlas.Problems) Log.Debug(Tag, "atlas: " + problem);
        string? clientPath = null;
        if (options.Navigation)
        {
            string candidate = Path.GetFullPath(Path.Combine(settings.Root, settings.ClientPath));
            if (Directory.Exists(Path.Combine(candidate, "resource"))) clientPath = candidate;
            else Log.Warn(Tag, $"client install not found at {candidate}: playerbots walk in straight lines");
        }

        var personas = new List<Persona>();
        for (int i = 0; i < options.Count; i++)
        {
            Persona persona = PersonaCatalog.ForIndex(options.FirstIndex - 1 + i, options.Personas);
            persona.AttacksPlayers = options.AttackPlayers && persona.Key == "pirate";
            personas.Add(persona);
            settings.Bots.CharacterNames.TryAdd(BotRunner.AccountName(settings.Bots.AccountPrefix, options.FirstIndex + i), persona.CharacterName);
        }

        string host = settings.BindAddress is "0.0.0.0" or "::" or "" ? "127.0.0.1" : settings.BindAddress;
        var runner = new BotRunner(new BotRunnerOptions
        {
            Host = host,
            ListPort = server.ListPort,
            GamePort = server.GamePort,
            AccountPrefix = settings.Bots.AccountPrefix,
            FirstIndex = options.FirstIndex,
            ClientPath = clientPath,
            Atlas = atlas,
            StaggerDelay = TimeSpan.FromMilliseconds(Math.Max(0, options.StaggerMilliseconds)),
        }, i => PersonaBrain.Create(personas[i]));
        bool verbose = options.Verbose;
        runner.Log += line =>
        {
            if (verbose) Log.Info(Tag, line);
            else Log.Debug(Tag, line);
        };

        var parties = new PlayerBotParties(server.Context);
        // whoever is away with a captain's party is put back at its own place before the bots log out
        var stopping = new CancellationTokenSource();
        cancellationToken.Register(() =>
        {
            try { parties.BringBack(); }
            catch (Exception exception) { Log.Error(Tag, exception); }
            try { stopping.Cancel(); }
            catch (ObjectDisposedException) { }
        });
        Task running = Task.WhenAll(Task.Run(() => runner.RunAsync(options.Count, stopping.Token, parties.Attach)), Task.Run(async () =>
        {
            while (!stopping.Token.IsCancellationRequested)
            {
                try { parties.Tick(); }
                catch (Exception exception) { Log.Error(Tag, exception); }
                await Task.Delay(1000, stopping.Token).ConfigureAwait(false);
            }
        }));
        Log.Info(Tag, $"{options.Count} playerbot(s): " + string.Join(", ", personas.Select(p => $"{p.CharacterName} ({p.Key})")) +
                      $"; atlas {atlas.Links.Count} links, {atlas.Npcs.Count} NPCs; navigation {(clientPath != null ? "on" : "off")}");
        return new PlayerBotHost(runner, personas, parties, stopping, running);
    }

    /// <summary>One line per bot: name, persona, status, current behaviour, scene and progress.</summary>
    public IEnumerable<string> Describe()
    {
        for (int i = 0; i < Runner.Bots.Count; i++)
        {
            BotHandle bot = Runner.Bots[i];
            string persona = i < Personas.Count ? $"{Personas[i].CharacterName} ({Personas[i].Key})" : "";
            BotContext? context = bot.Context;
            string where = context != null ? $"scene {context.See.SceneId}, doing {(context.Stats.Behaviour.Length > 0 ? context.Stats.Behaviour : "-")}" : "";
            yield return $"{bot.Name,-9} {persona,-24} {bot.Status,-8} {where}; {bot.Stats?.ToString() ?? bot.Error?.Message ?? ""}";
        }
    }

    /// <summary>Protocol and behaviour diagnostics of the bots: client-side problems (messages the headless client could not
    /// parse) and failed behaviour endings, aggregated over all bots, most frequent first.</summary>
    public IEnumerable<string> Diagnostics()
    {
        var problems = new Dictionary<string, int>();
        var failures = new Dictionary<string, int>();
        foreach (BotHandle bot in Runner.Bots)
        {
            List<string> list;
            lock (bot.Client.Problems) list = bot.Client.Problems.ToList();
            foreach (string problem in list)
            {
                string key = System.Text.RegularExpressions.Regex.Replace(problem, @"\d+", "N");
                problems[key] = problems.GetValueOrDefault(key) + 1;
            }
            if (bot.Brain is PersonaBrain brain)
                foreach ((string name, int count) in brain.Brain.Failures) failures[name] = failures.GetValueOrDefault(name) + count;
        }
        foreach ((string what, int count) in problems.OrderByDescending(p => p.Value)) yield return $"{count,5} x client problem: {what}";
        foreach ((string what, int count) in failures.OrderByDescending(p => p.Value)) yield return $"{count,5} x behaviour failed: {what}";
    }

    public async ValueTask DisposeAsync()
    {
        _parties.BringBack();
        _stopping.Cancel();
        try
        {
            await _running.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        _stopping.Dispose();
    }
}
