using OpenVCO.Bots;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Personas;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Population;

/// <summary>
/// The FULL tier: population bots played by in-process headless clients (OpenVCO.Client over loopback) with persona brains
/// (OpenVCO.Bots), the same code as the console's playerbots. A promoted bot logs into its own account, so the session the
/// server creates is an ordinary player session reading the CharacterRecord the abstract tier wrote; a demoted one logs out
/// and the session's save is what the abstract tier resumes from.
/// </summary>
public sealed class FullBotHost : IAsyncDisposable
{
    private const string Tag = "Population";

    private readonly BotRunner _runner;
    private readonly Dictionary<string, (BotHandle Bot, Task Loop, CancellationTokenSource Stop)> _bots = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _stopping = new();
    private readonly Func<string, int?> _locate;
    private readonly Func<string, long>? _marketPrice;
    private readonly bool _huntPeopleShaped;
    private readonly Func<string, string, bool>? _friendOf;
    private readonly Func<string, string>? _summon;
    private readonly OpenVCO.Bots.Behaviours.IChatComposer? _composer;
    private readonly Func<string, OpenVCO.Bots.Behaviours.OutfitWish?>? _nextOutfit;

    /// <param name="marketPrice">Market price of an article key lately (0 = unknown), for bots' answers (docs/bots.md "Interactivity").</param>
    /// <param name="friendOf">(player, bot): whether the player has the bot on its friend list.</param>
    /// <param name="shopMadeCaps">GameData.ShopMadeCaps: what the bots pay at most for articles made cheaply of shop goods.</param>
    /// <param name="nextOutfit">The outfit piece a bot would buy now; null while the merchants sell none (docs/outfit-vendors.md).</param>
    public FullBotHost(EmulatorSettings settings, int listPort, int gamePort, Func<string, int?> locate,
        Func<string, long>? marketPrice = null, Func<string, string, bool>? friendOf = null, Func<string, string>? summon = null, OpenVCO.Bots.Behaviours.IChatComposer? composer = null,
        IReadOnlyDictionary<string, int>? shopMadeCaps = null, Func<string, OpenVCO.Bots.Behaviours.OutfitWish?>? nextOutfit = null)
    {
        _nextOutfit = nextOutfit;
        _locate = locate;
        _composer = composer;
        _summon = summon;
        _marketPrice = marketPrice;
        _huntPeopleShaped = settings.Population.HuntPeopleShapedMonsters;
        _friendOf = friendOf;
        string? clientPath = null;
        string candidate = Path.GetFullPath(Path.Combine(settings.Root, settings.ClientPath));
        if (Directory.Exists(Path.Combine(candidate, "resource"))) clientPath = candidate;
        WorldAtlas atlas = WorldAtlas.Load(settings.Resolve(Path.Combine("data", "game")), Path.GetFileName(GeneratedContent.Folder(settings)));
        atlas.ShopMadeCaps = shopMadeCaps ?? atlas.ShopMadeCaps;
        string host = settings.BindAddress is "0.0.0.0" or "::" or "" ? "127.0.0.1" : settings.BindAddress;
        _runner = new BotRunner(new BotRunnerOptions
        {
            Host = host,
            ListPort = listPort,
            GamePort = gamePort,
            ClientPath = clientPath,
            Atlas = atlas,
        }, _ => new WanderBrain());
        // The bots' decisions are many lines a minute each: only with PlayerBots.Verbose.
        bool verbose = settings.PlayerBots.Verbose;
        _runner.Log += line =>
        {
            if (verbose) Log.Debug(Tag, line);
        };
    }

    public int Count
    {
        get { lock (_bots) return _bots.Count; }
    }

    /// <summary>Logs a bot in. <paramref name="focus"/> (the abstract activity it was doing) is favoured by its brain at first.</summary>
    /// <remarks>GM errands (PopulationBot.Errand): "StallNow" stands by the stall the server opened for it; "Guard" only
    /// guards (attacks <paramref name="foes"/> in reach), defends and rests.</remarks>
    public void Start(PopulationBot bot, Persona persona, string focus, HashSet<string>? foes = null, (int Scene, float X, float Z)? anchor = null,
        IReadOnlyDictionary<string, object>? memory = null)
    {
        lock (_bots)
        {
            if (_bots.ContainsKey(bot.Name)) return;
            Persona played = persona.Clone(bot.Name);
            string? behaviour = focus switch
            {
                ActivitySimulator.Grind => "Grind",
                ActivitySimulator.Gather => "Gather",
                ActivitySimulator.Craft => "Craft",
                ActivitySimulator.TradeBuy or ActivitySimulator.TradeSell or ActivitySimulator.Voyage => "Trade",
                ActivitySimulator.SeaHunt => "Pirate",
                ActivitySimulator.Quest => "Quest",
                ActivitySimulator.Auction => "Stall",
                ActivitySimulator.Idle => "Loiter",
                ActivitySimulator.Dig => "Treasure",
                ActivitySimulator.Appraise => "Appraise",
                ActivitySimulator.Explore => "Pirate",
                _ => null,
            };
            if (behaviour != null) played.Weights[behaviour] = Math.Max(played.Weight(behaviour), 1.0) * 1.3;
            // GM errands: the bot holds its post. "StallNow": the server opened its stall (GmErrandCommands), the brain only
            // stands by it; "Guard": it attacks the besiegers in reach.
            if (focus is "StallNow" or "Guard")
            {
                foreach (string key in played.Weights.Keys.ToList()) played.Weights[key] = 0;
                if (focus == "Guard") played.Weights["Guard"] = 1.5;
                played.Weights["Defend"] = 1.0;
                played.Weights["Rest"] = 0.5;
                played.Weights["Browse"] = 0.0001;
                played.Weights["Unload"] = 0;
                played.Weights["Loiter"] = 0;
                played.Weights["Outfit"] = 0;
            }
            // "HangAround": the bot keeps a town scene a player is in from looking empty: it walks to its anchor (a shop, an
            // NPC or a spot of the town, BotPopulation.CrowdArrival) and idles around it (stands at the shop or strolls,
            // chats, browses stalls, rests); no errands that take it away.
            if (focus == "HangAround")
            {
                foreach (string key in played.Weights.Keys.ToList()) played.Weights[key] = 0;
                played.Weights["HangAround"] = 1.0;
                played.Weights["Outfit"] = 0; // it keeps to its place; what it wears it bought before it came
                played.Weights["Socialize"] = 0.4;
                played.Weights["Browse"] = 0.3;
                played.Weights["Rest"] = 0.5;
                played.Weights["Defend"] = 1.0;
                played.Weights["Unload"] = 1.0;
                // the crowd is there to make the place feel alive: it idles more than the persona would (sits, stands
                // about, gathers to chat, waves at the player)
                played.Weights["Loiter"] = 1.0;
                played.Idleness = Math.Max(played.Idleness, 0.45);
            }
            // "Arena": an ephemeral fighter for instanced PvP (ArenaDirectory.Bots.cs). Only the PvP behaviours (always in the
            // brain), Defend and Rest: it waits where it was put until the server sends it into its match, cup or siege.
            if (focus == BotPopulation.ArenaErrand)
            {
                foreach (string key in played.Weights.Keys.ToList()) played.Weights[key] = 0;
                played.Weights["Defend"] = 1.0;
                played.Weights["Rest"] = 0.4;
                played.Weights["Browse"] = 0.0001;
                played.Weights["Unload"] = 0;
                played.Weights["Loiter"] = 0;
                played.Weights["Outfit"] = 0;
            }
            PersonaBrain brain = PersonaBrain.Create(played);
            if (brain.Brain.Find<OpenVCO.Bots.Behaviours.StallBehaviour>() is { } stall)
            {
                stall.FirstDelay = behaviour == "Stall" ? 5 : 120;
            }
            var stop = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
            (BotHandle handle, Task loop) = _runner.StartBot(bot.Account, brain, stop.Token, bot.Seed, context =>
            {
                context.Persona = played;
                context.HuntsPeopleShaped = _huntPeopleShaped;
                context.LocatePlayer = _locate;
                context.MarketPrice = _marketPrice;
                string self = played.CharacterName.Length > 0 ? played.CharacterName : bot.Name;
                if (_friendOf != null) context.FriendOf = player => _friendOf(player, self);
                if (_summon != null) context.SummonToLeader = () => _summon(self);
                context.ChatComposer = _composer;
                if (_nextOutfit != null) context.NextOutfit = () => _nextOutfit(self);
                if (foes != null) context.Memory[OpenVCO.Bots.Behaviours.GuardBehaviour.FoesKey] = new HashSet<string>(foes, StringComparer.OrdinalIgnoreCase);
                if (anchor is { } a) context.Memory[OpenVCO.Bots.Behaviours.HangAroundBehaviour.AnchorKey] = (a.Scene, a.X, a.Z);
                if (anchor != null && bot.HangRadius > 0) context.Memory[OpenVCO.Bots.Behaviours.HangAroundBehaviour.RadiusKey] = bot.HangRadius;
                // an idle spell that was running in the abstract tier goes on at once; a crowd bot starts one soon after it
                // walked in
                if (behaviour == "Loiter") context.Memory[OpenVCO.Bots.Behaviours.LoiterBehaviour.DueKey] = 0.0;
                else if (focus == "HangAround") context.Memory[OpenVCO.Bots.Behaviours.LoiterBehaviour.DueKey] = 20 + context.Random.NextDouble() * 70;
                if (memory != null)
                    foreach ((string key, object value) in memory) context.Memory[key] = value;
            });
            _bots[bot.Name] = (handle, loop, stop);
            string name = bot.Name;
            _ = loop.ContinueWith(_ =>
            {
                lock (_bots)
                {
                    if (_bots.TryGetValue(name, out var entry) && entry.Bot == handle) _bots.Remove(name);
                }
                _runner.Forget(handle);
                stop.Dispose();
            }, TaskScheduler.Default);
        }
    }

    /// <summary>Logs a bot out (its loop ends and disconnects; the server saves the character).</summary>
    public void Stop(string name)
    {
        lock (_bots)
        {
            if (_bots.TryGetValue(name, out var entry)) entry.Stop.Cancel();
        }
    }

    public bool Running(string name)
    {
        lock (_bots) return _bots.ContainsKey(name);
    }

    public BotHandle? Handle(string name)
    {
        lock (_bots) return _bots.TryGetValue(name, out var entry) ? entry.Bot : null;
    }

    public IEnumerable<string> Describe()
    {
        List<(string Name, BotHandle Bot)> bots;
        lock (_bots) bots = _bots.Select(pair => (pair.Key, pair.Value.Bot)).ToList();
        foreach ((string name, BotHandle bot) in bots)
        {
            string doing = bot.Context?.Stats.Behaviour is { Length: > 0 } b ? b : "-";
            yield return $"{name,-16} FULL {bot.Status,-8} scene {bot.Context?.See.SceneId ?? 0} doing {doing}; {bot.Stats?.ToString() ?? bot.Error?.Message ?? ""}";
        }
    }

    public async ValueTask DisposeAsync()
    {
        _stopping.Cancel();
        List<Task> loops;
        lock (_bots) loops = _bots.Values.Select(entry => entry.Loop).ToList();
        try
        {
            await Task.WhenAll(loops).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or TimeoutException)
        {
        }
        _stopping.Dispose();
    }
}
