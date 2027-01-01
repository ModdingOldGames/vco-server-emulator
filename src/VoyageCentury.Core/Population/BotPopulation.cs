using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Personas;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>
/// The living population (docs/bots.md): Size persistent characters, each a real CharacterRecord in the account store (so
/// they appear in /who, rankings, the auction house, guilds and mail like players) plus a <see cref="PopulationBot"/> state.
/// Two tiers of detail: ABSTRACT bots run <see cref="ActivitySimulator"/> timelines on a 1 s server tick; bots in a scene with
/// a real player (or invited by one, or in a real player's team) are promoted to FULL headless-client bots
/// (<see cref="FullBotHost"/>) and demoted again when nobody has watched them for DemoteGraceSeconds. The handover goes through
/// the character record: the abstract tier writes the spot (scene, position on its activity, at sea: the leg's point),
/// HP, money, items and skills before the login; the session's save is what the abstract tier resumes from after the logout.
/// </summary>
public sealed class BotPopulation : IAsyncDisposable
{
    private const string Tag = "Population";

    private static readonly ConditionalWeakTable<ServerContext, BotPopulation> Instances = new();

    public static readonly string[] FirstNames =
    [
        "Marco", "Helena", "Diego", "Ines", "Hendrik", "Sofia", "Tomas", "Ingrid", "Rafael", "Lucia", "Anders", "Beatriz", "Willem",
        "Chiara", "Nuno", "Astrid", "Lorenzo", "Mariana", "Pieter", "Elena", "Joao", "Freya", "Matteo", "Carmen", "Bruno", "Isabel",
        "Felipe", "Greta", "Henri", "Leonor", "Jakob", "Rosa", "Luis", "Margit", "Pablo", "Teresa", "Sven", "Alma", "Dario", "Cecilia",
        "Erik", "Juana", "Gaspar", "Olga", "Iker", "Nadia", "Rui", "Selma", "Vasco", "Yara", "Aurel", "Bianca", "Cosimo", "Dora",
    ];

    private static readonly string[] LastNames =
    [
        "Dias", "Costa", "Moreau", "Silva", "Vries", "Rossi", "Nunes", "Berg", "Lopez", "Weber", "Ferro", "Brandt", "Cabral", "Lund",
        "Marin", "Vidal", "Haas", "Pires", "Russo", "Dahl", "Soler", "Klein", "Barros", "Lind", "Ortiz", "Mayer", "Neves", "Falk",
        "Rocha", "Holm", "Prado", "Vogel", "Teles", "Ekman", "Duarte", "Roth", "Leal", "Sund", "Bravo", "Kahn",
    ];

    private static readonly string[] GatherSkills = ["SKILL_MINING", "SKILL_LUMBER", "SKILL_PLANTING", "SKILL_HALIEUTICS"];

    private readonly ServerContext _context;
    private readonly PopulationSettings _settings;
    private readonly string _path;
    private readonly PopulationStore _store;
    private readonly Dictionary<string, PopulationBot> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Random _random;
    private readonly CancellationTokenSource _stopping = new();
    private readonly List<Task> _loops = [];
    private Task<FullBotHost?>? _hostLoading;
    private long _offset;
    private Action<Action>? _synchronizeBefore;

    private BotPopulation(ServerContext context)
    {
        _context = context;
        _settings = context.Settings.Population;
        Prefix = _settings.AccountPrefix.Length > 0 ? _settings.AccountPrefix : context.Settings.Bots.AccountPrefix + "pop";
        _random = _settings.Seed != 0 ? new Random(_settings.Seed) : new Random();
        string guilds = context.Settings.Resolve(context.Settings.GuildsFile);
        _path = Path.IsPathRooted(_settings.File) ? _settings.File : Path.Combine(Path.GetDirectoryName(guilds) ?? ".", _settings.File);
        _store = Load(_path);
        foreach (PopulationBot bot in _store.Bots) _byName[bot.Name] = bot;
        // bots made before the bare-chested bodies were left out of the draw get their starter clothes back
        int dressed = _store.Bots.Count(bot => Record(bot) is { } record && context.Data.Creation.Dress(record));
        if (dressed > 0)
        {
            Log.Info(Tag, $"{dressed} bot(s) on a bare-chested body put into their starter clothes");
            context.Accounts.Save();
        }
        // bots from before captains could change their nation are not all Greek (Nations.SettleBot)
        int settled = _store.Bots.Count(bot => Record(bot) is { } record && Settle(bot, record));
        if (settled > 0)
        {
            Log.Info(Tag, $"{settled} bot(s) got a nation");
            context.Accounts.Save();
        }
        // bots from before they had a face, hair colour and sex by their name (BotLooks); the guild lists keep a copy of the portrait
        int faced = _store.Bots.Count(bot => Record(bot) is { } record && BotLooks.Settle(record, context.Data, context.Settings.CharacterModels));
        if (faced > 0)
        {
            Log.Info(Tag, $"{faced} bot(s) got a face of their own");
            context.Accounts.Save();
            GuildDirectory.SetPhotos(context, name => Bot(name) is { } bot ? Record(bot)?.Face : null);
        }
        int remembered = OpenVCO.Bots.Behaviours.Acquaintances.Import(_store.Acquaintances);
        if (remembered > 0) Log.Info(Tag, $"bots remember {remembered} player acquaintance(s)");
        World = PopulationWorld.Build(context);
        Progress = new RecordProgress(context.Data, context.Settings.EffectiveClientVersion == "0.70") { Yard = World.Yard, StarterShip = context.Settings.World.ShipModel };
        Simulator = new ActivitySimulator(context, World, _settings, Progress) { IsPopulation = name => _byName.ContainsKey(name), Peers = AbstractPeers };
        // bots from before the outfits asked for their profession
        int changed = _store.Bots.Count(bot => Record(bot) is { } record && Simulator.WearOwnProfession(record));
        if (changed > 0)
        {
            Log.Info(Tag, $"{changed} bot(s) in another profession's outfit changed clothes");
            context.Accounts.Save();
        }
        // bots from before the achievements get their marks, without the pay
        int credited = _store.Bots.Count(bot => Record(bot) is { } record && Simulator.CreditOldDeeds(bot, record));
        if (credited > 0)
        {
            Log.Info(Tag, $"the achievements of {credited} bot(s) counted from their saves");
            context.Accounts.Save();
        }
        Stalls = new StallVisits(context, World, Simulator, Progress, _settings);
        // the market model runs on the simulation clock and asks the population who is a bot and what bots want
        Economy.MarketLedger market = Economy.MarketLedger.Of(context);
        market.Clock = () => Now;
        market.Participants = new MarketParticipants(this, context);
        // Ephemeral crowd characters left in the account file by a crash or a kill: never meant to be kept.
        var kept = _store.Bots.Select(b => AccountKey(b.Account)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string ephemeralKey = AccountKey(EphemeralPrefix);
        int purged = context.Accounts.RemoveAccounts(key => key.StartsWith(ephemeralKey, StringComparison.OrdinalIgnoreCase) && !kept.Contains(key));
        if (purged > 0) Log.Info(Tag, $"removed {purged} leftover ephemeral crowd account(s)");
    }

    /// <summary>Account prefix of ephemeral crowd characters (persistent ones are Prefix + a number).</summary>
    public string EphemeralPrefix => Prefix + "x";

    public string Prefix { get; }
    public PopulationWorld World { get; }
    public RecordProgress Progress { get; }
    public ActivitySimulator Simulator { get; }
    public StallVisits Stalls { get; }
    public TickHealth Health { get; } = new();
    public FullBotHost? Host { get; private set; }
    public PopulationSettings Settings => _settings;

    /// <summary>The simulation clock (unix seconds): real time plus what tests advanced.</summary>
    public long Now => GameClock.UnixSeconds + Interlocked.Read(ref _offset);

    public IReadOnlyList<PopulationBot> Bots => _store.Bots;

    public PopulationBot? Bot(string name) => _byName.GetValueOrDefault(name);

    /// <summary>A full bot's big achievement, for its history: it tells of it later (BotStories).</summary>
    public void NoteAchievement(string name, string achievement) => Bot(name)?.Note(BotStories.AchievementNote + achievement, Now);

    public static BotPopulation? Find(ServerContext context) => Instances.TryGetValue(context, out BotPopulation? population) ? population : null;

    /// <summary>
    /// Creates (or loads) the population and starts its ticks. <paramref name="listPort"/>/<paramref name="gamePort"/> are
    /// this server's ports for the full bots' loopback clients (0 = no full bots).
    /// </summary>
    public static BotPopulation Start(ServerContext context, int listPort, int gamePort, bool startTicking = true, bool warmUpInBackground = false)
    {
        var population = new BotPopulation(context);
        Instances.AddOrUpdate(context, population);
        // Hundreds of characters make the account file large: coalesce the sessions' saves to one write every 2 s.
        context.Accounts.MinSaveInterval = TimeSpan.FromSeconds(2);
        Action<Action>? synchronize = context.Accounts.Synchronize;
        population._synchronizeBefore = synchronize;
        context.Accounts.Synchronize = synchronize ?? (write => { lock (context.World.Sync) write(); });
        var watch = Stopwatch.StartNew();
        if (warmUpInBackground)
        {
            // Server startup: the listeners are up already; the world warms up behind them (bots appear over time).
            population.StartFullBotHost(listPort, gamePort);
            population.WarmUp = population.WarmUpAsync(startTicking, population._stopping.Token);
            return population;
        }
        lock (context.World.Sync) population.Ensure(population.Now);
        population.WarmCount = population._store.Bots.Count;
        population.WarmUp = Task.CompletedTask;
        Log.Info(Tag, $"{population._store.Bots.Count} population bot(s) ready in {watch.ElapsedMilliseconds} ms (prefix {population.Prefix}); " +
                      $"{population.World.Grounds.Count} hunting grounds, {population.World.Ports.Count} trade ports, {population.World.Quests.Count} quests, " +
                      $"{population.World.Nodes.Count} gathering nodes, {population.World.Weapons.Count} shop weapons, {population.World.Ships.Count} ships");
        population.StartFullBotHost(listPort, gamePort);
        if (startTicking) population.StartLoops();
        return population;
    }

    private void StartFullBotHost(int listPort, int gamePort)
    {
        if (!_settings.FullBots || listPort <= 0) return;
        _hostLoading = Task.Run(() =>
        {
            try
            {
                return (FullBotHost?)new FullBotHost(_context.Settings, listPort, gamePort, LocatePlayer, MarketPrice, IsFriendOf, SummonToLeader,
                    LocalChatModel.Create(_context.Settings.Bots.LocalModel), _context.Data.ShopMadeCaps, _context.Data.Outfits == null ? null : NextOutfit);
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                Log.Error(Tag, $"full bots unavailable: {exception.Message}");
                return null;
            }
        });
    }

    /// <summary>Completes when the population is loaded, caught up and created (at once for a synchronous start).</summary>
    public Task WarmUp { get; private set; } = Task.CompletedTask;

    /// <summary>Population characters in the world so far (grows during a background warm-up).</summary>
    public int WarmCount { get; private set; }

    /// <summary>True once the background warm-up has finished (always true after a synchronous start).</summary>
    public bool IsWarm => WarmUp.IsCompleted;

    /// <summary>
    /// Background start: (1) catches the saved bots up on the time the server was down (abstract timelines in 30-minute steps,
    /// at most OfflineCatchUpDaysMax days, so the world moved on while the game was closed), (2) starts the ticks, (3) creates
    /// the missing characters one at a time under the world lock (each with its head start), logging
    /// "Population warming up n/N" (tag Population) so a console or a launcher can show the progress.
    /// </summary>
    private Task WarmUpAsync(bool startTicking, CancellationToken token) => Task.Run(() =>
    {
        var watch = Stopwatch.StartNew();
        int target = Math.Max(0, _settings.Size);
        try
        {
            int loaded;
            lock (_context.World.Sync) loaded = PersistentCount;
            WarmCount = Math.Min(loaded, target);
            Log.Info(Tag, $"warming up {WarmCount}/{target} ({loaded} saved, {Math.Max(0, target - loaded)} to create)");
            CatchUp(token);
            if (startTicking && !token.IsCancellationRequested) StartLoops();
            int created = 0, lastLogged = WarmCount;
            while (!token.IsCancellationRequested)
            {
                // one character at a time; its head start runs a simulated day per world-lock hold so sessions keep moving
                PopulationBot? bot;
                CharacterRecord? record;
                Random? random;
                lock (_context.World.Sync)
                {
                    if (PersistentCount >= target) break;
                    bot = Reserve(Now, out record, out random);
                }
                if (bot == null) break;
                long t = bot.Clock + 1800;
                while (!token.IsCancellationRequested)
                {
                    lock (_context.World.Sync)
                    {
                        using WorldHealth.Hold hold = _context.World.Health.Enter("population warm-up");
                        long now = Now;
                        for (int step = 0; step < 48 && t < now; step++, t += 1800) Simulator.Run(bot, record!, t, random!);
                        if (t >= now)
                        {
                            Join(bot, record!, now, random!);
                            WarmCount = PersistentCount;
                            break;
                        }
                    }
                    Thread.Sleep(1);
                }
                if (token.IsCancellationRequested) break;
                created++;
                if (WarmCount - lastLogged >= 10 || WarmCount == target)
                {
                    lastLogged = WarmCount;
                    Log.Info(Tag, $"warming up {WarmCount}/{target}");
                }
            }
            if (created > 0)
                lock (_context.World.Sync)
                {
                    _context.Accounts.Save();
                    SaveStore();
                }
            Log.Info(Tag, $"ready {WarmCount}/{target} in {watch.ElapsedMilliseconds} ms (prefix {Prefix}); " +
                          $"{World.Grounds.Count} hunting grounds, {World.Ports.Count} trade ports, {World.Quests.Count} quests");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Log.Error(Tag, exception);
        }
    });

    /// <summary>Runs the saved abstract bots from their clocks to now (capped), each step under the world lock.</summary>
    private void CatchUp(CancellationToken token)
    {
        long now = Now;
        long cap = (long)Math.Max(0, _settings.OfflineCatchUpDaysMax) * 86400;
        List<PopulationBot> stale;
        lock (_context.World.Sync) stale = _store.Bots.Where(b => b.Tier == BotTier.Abstract && b.Clock > 0 && now - b.Clock > 1800).ToList();
        if (stale.Count == 0) return;
        double hours = stale.Max(b => now - b.Clock) / 3600.0;
        var watch = Stopwatch.StartNew();
        foreach (PopulationBot bot in stale)
        {
            if (token.IsCancellationRequested) return;
            lock (_context.World.Sync)
            {
                using WorldHealth.Hold hold = _context.World.Health.Enter("population catch-up");
                CharacterRecord? record = Record(bot);
                if (record == null) continue;
                if (now - bot.Clock > cap) bot.Clock = now - cap;
                var random = new Random(bot.Seed ^ (int)bot.Clock);
                for (long t = bot.Clock + 1800; t < now; t += 1800) Simulator.Run(bot, record, t, random);
                Simulator.Run(bot, record, now, random);
            }
        }
        Log.Info(Tag, $"caught up {stale.Count} bot(s) on {Math.Min(hours, cap / 3600.0):F1} h offline in {watch.ElapsedMilliseconds} ms");
    }

    private void StartLoops()
    {
        if (_loops.Count > 0) return;
        CancellationToken token = _stopping.Token;
        _loops.Add(Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(Math.Max(100, _settings.TickMilliseconds)), VoyageCentury.Core.Hosting.GameTimeProvider.Instance);
            long lastSave = GameClock.TickCount64;
            try
            {
                while (await timer.WaitForNextTickAsync(token))
                {
                    try
                    {
                        Tick();
                        if (GameClock.TickCount64 - lastSave >= _settings.SaveSeconds * 1000L)
                        {
                            lastSave = GameClock.TickCount64;
                            Save();
                        }
                        ReportHealthIfDue();
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        Log.Error(Tag, exception);
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        }, token));
        // Tick health probe: how long the world lock keeps anyone waiting.
        _loops.Add(Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
            try
            {
                while (await timer.WaitForNextTickAsync(token))
                {
                    string holder = _context.World.Health.Holder;
                    long start = Stopwatch.GetTimestamp();
                    lock (_context.World.Sync) { }
                    double waited = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    Health.AddLockWait(waited);
                    if (waited > 100)
                    {
                        _context.World.Health.Waited(holder, waited);
                        Log.Info(Tag, $"world lock wait {waited:F0} ms ({(holder.Length > 0 ? holder : "other")})");
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        }, token));
    }

    // ------------------------------------------------------------------ creation

    /// <summary>Account store key of an account name (the decoded login name, LoginHandler).</summary>
    public static string AccountKey(string account) => OpenVCO.Protocol.AccountIdentity.Key(account);

    /// <summary>The persistent characters the abstract tier plays (arena opponents of ActivitySimulator): full bots' records
    /// belong to their sessions and are left alone.</summary>
    private IEnumerable<(PopulationBot Bot, CharacterRecord Record)> AbstractPeers()
    {
        foreach (PopulationBot bot in _store.Bots)
            if (bot.Tier == BotTier.Abstract && !bot.Ephemeral && Record(bot) is { } record) yield return (bot, record);
    }

    public CharacterRecord? Record(PopulationBot bot)
    {
        List<CharacterRecord> characters = _context.Accounts.Characters(AccountKey(bot.Account));
        return characters.FirstOrDefault(c => c.Name.Equals(bot.Name, StringComparison.OrdinalIgnoreCase)) ?? characters.FirstOrDefault();
    }

    private void Ensure(long now)
    {
        int created = 0;
        while (PersistentCount < _settings.Size)
        {
            PopulationBot? bot = Create(now);
            if (bot == null) break;
            created++;
        }
        if (created > 0)
        {
            _context.Accounts.Save();
            SaveStore();
        }
    }

    private string PickPersona()
    {
        double total = _settings.PersonaMix.Values.Sum(v => Math.Max(0, v));
        if (total <= 0) return "adventurer";
        double roll = _random.NextDouble() * total;
        foreach ((string key, double weight) in _settings.PersonaMix)
        {
            roll -= Math.Max(0, weight);
            if (roll <= 0) return key.ToLowerInvariant();
        }
        return "adventurer";
    }

    /// <summary>A free name; when an operator's share of women decides the sex of character number index (CharacterModels.BalancedLook),
    /// one that fits it.</summary>
    private string? NewName(int index)
    {
        int? sex = CharacterModels.BalancedLook(_context.Settings.CharacterModels, _context.Data.Creation, index, 0)?.Role.Sex;
        for (int attempt = 0; attempt < 400; attempt++)
        {
            string name = FirstNames[_random.Next(FirstNames.Length)] + LastNames[_random.Next(LastNames.Length)];
            if (name.Length > ProtocolConstants.CharacterNameLength || sex != null && BotNames.IsWoman(name) != (sex == 1)) continue;
            if (_byName.ContainsKey(name) || _context.Accounts.FindCharacter(name) != null) continue;
            return name;
        }
        return null;
    }

    private PopulationBot? Create(long now)
    {
        PopulationBot? bot = Reserve(now, out CharacterRecord? record, out Random? random);
        if (bot == null) return null;
        for (long t = bot.Clock + 1800; t < now; t += 1800) Simulator.Run(bot, record!, t, random!);
        Join(bot, record!, now, random!);
        return bot;
    }

    /// <summary>A new character with its record and head-start clock, not yet in the store (its timeline still to run).</summary>
    private PopulationBot? Reserve(long now, out CharacterRecord? record, out Random? random)
    {
        record = null;
        random = null;
        string? name = NewName(_store.NextIndex - 1);
        if (name == null) return null;
        int ordinal = _store.NextIndex++;
        string account = Prefix + ordinal.ToString("000", System.Globalization.CultureInfo.InvariantCulture);
        string persona = PickPersona();
        string gather = GatherSkills[_random.Next(GatherSkills.Length)];
        string craft = gather switch
        {
            "SKILL_MINING" => "SKILL_FOUNDRY",
            "SKILL_LUMBER" => "SKILL_SHIPBUILDING",
            "SKILL_PLANTING" => _random.Next(2) == 0 ? "SKILL_SEWING" : "SKILL_ALCHEMY",
            _ => "SKILL_ALCHEMY",
        };
        var bot = new PopulationBot
        {
            Name = name, Account = account, Persona = persona, Seed = _random.Next(), Created = now, Shift = _random.Next(-3, 4),
            Skill = gather, Craft = craft,
        };
        List<CharacterRecord> characters = _context.Accounts.Characters(AccountKey(account));
        if (characters.Count == 0) { characters.Add(NewRecord(name, ordinal - 1)); Simulator.Arm(bot, characters[0], now); }
        record = characters[0];
        bot.Name = record.Name;
        Settle(bot, record);
        _byName[bot.Name] = bot;
        // A head start: up to InitialAgeDaysMax days of simulated play (more young characters than old ones).
        double age = Math.Pow(_random.NextDouble(), 1.6) * Math.Max(0, _settings.InitialAgeDaysMax) * 86400;
        bot.Clock = now - (long)age;
        random = new Random(bot.Seed);
        return bot;
    }

    /// <summary>Ends a reserved character's head start at now and puts it in the store (the ticks run it from here).</summary>
    private void Join(PopulationBot bot, CharacterRecord record, long now, Random random)
    {
        Simulator.Run(bot, record, now, random);
        bot.Note($"joins the world ({bot.Persona})", now);
        _store.Bots.Add(bot);
    }

    private bool Settle(PopulationBot bot, CharacterRecord record)
        => Nations.SettleBot(record, SeaContent.Load(_context.Settings).Traffic.Nations.GetValueOrDefault(bot.HomePort, ""), _context.Data.Rules.Nobility);

    private CharacterRecord NewRecord(string name, int index)
    {
        GameData data = _context.Data;
        CreationData creation = data.Creation;
        int variant = _random.Next(creation.Roles.Count);
        var look = CharacterModels.BalancedLook(_context.Settings.CharacterModels, creation, index, variant);
        CreationChoice role = look?.Role ?? creation.Roles[variant];
        List<CreationChoice> faces = creation.Faces.Where(face => face.Matches(role)).ToList();
        // clothed bodies only: the bare-chested dock workers' shorts (3401003 / 3402003) left bot men without a bought garment naked
        List<CreationChoice> bodies = creation.DressedBodies(role);
        WorldSettings world = _context.Settings.World;
        var record = new CharacterRecord
        {
            Name = name,
            Role = role.Id,
            Face = (faces.Count > 0 ? faces[_random.Next(faces.Count)] : creation.FaceFor(role)).Id,
            Body = (bodies.Count > 0 ? bodies[_random.Next(bodies.Count)] : creation.BodyFor(role)).Id,
            City = creation.Cities.Count > 0 ? creation.Cities[_random.Next(creation.Cities.Count)] : 0,
            Money = world.StartMoney,
            Scene = world.StartScene,
            Position = [world.StartX, world.StartY, world.StartZ],
        };
        BotLooks.Settle(record, data, _context.Settings.CharacterModels);
        Nations.EnsureStart(record, data.Rules.Nobility);
        record.CharModel = look?.Model ?? CharacterModels.ForBot(_context.Settings.CharacterModels, CharacterSex.IsFemale(record), _random);
        for (int i = 0; i < creation.Skills.Count; i++)
            if (data.Rules.Skills.InitialSkills.Contains(creation.Skills[i])) record.Skills.Add(new SkillEntry { Id = i, Level = 1 });
        if (data.Rules.Skills.BornPromoted.Length > 0) record.AdvancedSkills.Add(data.Rules.Skills.BornPromoted);
        record.Items = [];
        foreach (ItemStack item in data.Items.StarterItems) record.Items[record.Items.Count + 1] = item.Clone();
        Progress.EnsureBags(record);
        foreach (ItemStack item in StarterKit.Equipment(data, CharacterSex.IsFemale(record)))
        {
            record.Bags![ViewId.BagEquip][record.Bags[ViewId.BagEquip].Count + 1] = item;
            string skill = ItemCatalog.Text(item.Name, "NeedSkill");
            if (skill is "SKILL_SWORD" or "SKILL_FALCHION" or "SKILL_AXE" or "SKILL_SHOT" && Progress.SkillLevel(record, skill) == 0)
                Progress.SetSkillLevel(record, skill, Math.Max(1, ItemCatalog.Number(item.Name, "NeedSkillLevel")));
        }
        // Wear the starter weapon (players do in the first minute).
        if (record.Bags![ViewId.BagEquip].FirstOrDefault(pair => ItemCatalog.Number(pair.Value.Name, "Kind") is >= 5 and <= 8) is { Value: not null } weapon)
        {
            record.Bags[ViewId.BagEquip].Remove(weapon.Key);
            Progress.Wear(record, weapon.Value.Name);
        }
        return record;
    }

    // ------------------------------------------------------------------ tick

    /// <summary>One population tick on the real clock: abstract timelines, then promotions and demotions.</summary>
    public void Tick()
    {
        if (Host == null && _hostLoading is { IsCompleted: true } loading)
        {
            Host = loading.Result;
            _hostLoading = null;
        }
        var actions = new List<Action>();
        long start = Stopwatch.GetTimestamp();
        long now;
        PopulationBot[] bots;
        lock (_context.World.Sync)
        {
            using WorldHealth.Hold hold = _context.World.Health.Enter("population tick");
            now = Now;
            DiscardLeftEphemerals();
            Simulator.OnlineCount = _store.Bots.Count(b => b.Online && !b.Ephemeral);
            Simulator.CapFrom = now - 600;
            UpdateFriendKept(now);
            bots = [.. _store.Bots];
        }
        RunBots(bots, now, friends: true);
        lock (_context.World.Sync)
        {
            using WorldHealth.Hold hold = _context.World.Health.Enter("population tick");
            using (_context.World.Health.Enter("population tick: stalls"))
                Stalls.Visit(_store.Bots, Record, now, Math.Max(100, _settings.TickMilliseconds) / 1000.0, _random);
            using (_context.World.Health.Enter("population tick: market"))
                Economy.MarketLedger.Of(_context).TickIfDue();
            using (_context.World.Health.Enter("population tick: promotions"))
                if (Host != null) Lod(now, actions);
            _fullNow = _store.Bots.Count(b => b.Tier is BotTier.Full or BotTier.Promoting);
            _sessionsNow = _context.World.Sessions.Count;
        }
        double tickTook = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Health.AddSimTick(tickTook);
        if (tickTook > 50) Log.Info(Tag, $"tick took {tickTook:F0} ms");
        foreach (Action action in actions)
        {
            try
            {
                action();
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException or ObjectDisposedException)
            {
                Log.Warn(Tag, exception.Message);
            }
        }
    }

    /// <summary>
    /// The abstract timelines of one tick, in slices: at most <see cref="PopulationSettings.TickSliceMilliseconds"/> under the world
    /// lock at a time, then the lock is free for commands, fights and the world tick. Every bot of the list runs once a tick, in the
    /// same order and at the same moment as in one hold, so none is left behind; a bot that left the population meanwhile is skipped.
    /// </summary>
    private void RunBots(PopulationBot[] bots, long now, bool friends)
    {
        int slice = _settings.TickSliceMilliseconds;
        int next = 0;
        while (next < bots.Length)
        {
            lock (_context.World.Sync)
            {
                using WorldHealth.Hold hold = _context.World.Health.Enter("population tick: bots");
                long started = Stopwatch.GetTimestamp();
                do
                {
                    PopulationBot bot = bots[next++];
                    if (!_byName.TryGetValue(bot.Name, out PopulationBot? same) || !ReferenceEquals(same, bot)) continue;
                    bool kept = friends && FriendKept(bot);
                    // far from its session end while kept, so it does not start a "logging off" idle spell
                    if (kept) bot.SessionEnd = Math.Max(bot.SessionEnd, now + 7200);
                    if (bot.Tier != BotTier.Abstract)
                    {
                        if (friends) bot.Clock = now;
                        continue;
                    }
                    CharacterRecord? record = Record(bot);
                    if (record == null) continue;
                    long one = Stopwatch.GetTimestamp();
                    Simulator.Run(bot, record, now, new Random(bot.Seed ^ (int)now), pinned: kept);
                    CountBot(bot, Stopwatch.GetElapsedTime(one).TotalMilliseconds, Simulator.LastSteps);
                }
                while (next < bots.Length && (slice <= 0 || Stopwatch.GetElapsedTime(started).TotalMilliseconds < slice));
            }
        }
    }

    /// <summary>Tests: runs the abstract timelines over <paramref name="span"/> of simulated time in steps (no full bots).</summary>
    public void Advance(TimeSpan span, TimeSpan? step = null)
    {
        long seconds = (long)span.TotalSeconds;
        long stride = (long)(step ?? TimeSpan.FromMinutes(10)).TotalSeconds;
        for (long done = 0; done < seconds; done += stride)
        {
            Interlocked.Add(ref _offset, Math.Min(stride, seconds - done));
            var watch = Stopwatch.StartNew();
            long now;
            PopulationBot[] bots;
            lock (_context.World.Sync)
            {
                now = Now;
                DiscardLeftEphemerals();
                Simulator.OnlineCount = _store.Bots.Count(b => b.Online && !b.Ephemeral);
                Simulator.CapFrom = now - stride - 600;
                bots = [.. _store.Bots];
            }
            RunBots(bots, now, friends: false);
            lock (_context.World.Sync)
            {
                Stalls.Visit(_store.Bots, Record, now, Math.Min(stride, seconds - done), _random);
                Economy.MarketLedger.Of(_context).TickIfDue();
            }
            Health.AddSimTick(watch.Elapsed.TotalMilliseconds);
        }
    }

    // ------------------------------------------------------------------ health line

    private int _fullNow, _sessionsNow;
    private readonly Dictionary<PopulationBot, double> _botMilliseconds = [];
    private int _gaveUp;
    private long _healthAt = GameClock.TickCount64;
    private TimeSpan _cpuAt = Process.GetCurrentProcess().TotalProcessorTime;
    private int _gc0 = GC.CollectionCount(0), _gc1 = GC.CollectionCount(1), _gc2 = GC.CollectionCount(2);
    private TimeSpan _gcPause = GC.GetTotalPauseDuration();
    private readonly MachineLoad _machine = new();

    /// <summary>Health line: one bot's share of a tick (under the world lock, called by Tick).</summary>
    private void CountBot(PopulationBot bot, double milliseconds, int steps)
    {
        _botMilliseconds[bot] = _botMilliseconds.GetValueOrDefault(bot) + milliseconds;
        if (steps >= 400) _gaveUp++;
    }

    /// <summary>
    /// Once a minute one line "Population health" in the log: what held the world lock and for how long, who waited for it,
    /// the slowest bots by kind of play (never by name), and the process: processor, garbage collection, memory. A player's log
    /// then shows a slow server, and where it is slow.
    /// </summary>
    private void ReportHealthIfDue()
    {
        long tick = GameClock.TickCount64;
        double seconds = (tick - _healthAt) / 1000.0;
        if (seconds < 60) return;
        _healthAt = tick;
        string slowest;
        int gaveUp;
        lock (_context.World.Sync)
        {
            slowest = string.Join(", ", _botMilliseconds.OrderByDescending(p => p.Value).Take(3)
                .Select(p => $"{p.Key.Persona}/{p.Key.Activity?.Kind ?? "-"} {p.Value / 1000:0.00} s"));
            _botMilliseconds.Clear();
            gaveUp = _gaveUp;
            _gaveUp = 0;
        }
        (string held, string waits, int waitCount, double waitMost, string allocated) = _context.World.Health.TakeMinute();
        (int logLines, double logMost, double logFileMost, double logTotal) = Log.TakeLockedMinute();
        TimeSpan cpu = Process.GetCurrentProcess().TotalProcessorTime;
        double cpuPercent = (cpu - _cpuAt).TotalSeconds / Math.Max(1, seconds) * 100;
        _cpuAt = cpu;
        int gc0 = GC.CollectionCount(0), gc1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2);
        TimeSpan pause = GC.GetTotalPauseDuration();
        GCMemoryInfo memory = GC.GetGCMemoryInfo();
        double free = Math.Max(0, memory.TotalAvailableMemoryBytes - memory.MemoryLoadBytes) / 1073741824.0;
        Log.Info(Tag, $"health {seconds:F0} s: held {held}; waits over 100 ms {waitCount} (most {waitMost:F0} ms) {waits}; "
            + $"slowest bots {slowest}; {gaveUp} runs at the 400-step end; {_fullNow} full bots, {_sessionsNow} sessions; "
            + $"processor {cpuPercent:F0} % of one core ({Environment.ProcessorCount} cores); "
            + $"gc {gc0 - _gc0}/{gc1 - _gc1}/{gc2 - _gc2}, pauses {(pause - _gcPause).TotalMilliseconds:F0} ms; heap {GC.GetTotalMemory(false) / 1048576.0:F0} MB; "
            // allocations per named hold only: the process-wide total (GC.GetTotalAllocatedBytes) stood still for minutes in the
            // third test build and went negative or below the holds' own sums in server speed 4, so it is left out
            + $"allocated under the lock: {(allocated.Length > 0 ? allocated : "none over 1 MB")}; "
            + $"log under the lock {logLines} lines, {logTotal:F0} ms, longest {logMost:F1} ms (file {logFileMost:F1} ms); machine processor {_machine.Percent():F0} % of all cores, free {free:F1} GB");
        (_gc0, _gc1, _gc2, _gcPause) = (gc0, gc1, gc2, pause);
    }

    private static bool IsReal(ClientSession session) => session.InWorld && !session.IsBot;

    private void Lod(long now, List<Action> actions)
    {
        long tick = GameClock.TickCount64;
        List<ClientSession> sessions = _context.World.Sessions.Where(s => s.InWorld).ToList();
        List<ClientSession> real = sessions.Where(IsReal).ToList();
        var watchedScenes = real.Select(s => s.Scene).ToHashSet();
        FullBotHost host = Host!;
        int full = 0;
        foreach (PopulationBot bot in _store.Bots)
        {
            switch (bot.Tier)
            {
                case BotTier.Promoting:
                    full++;
                    if (tick - bot.TierSince > 45_000)
                    {
                        Log.Warn(Tag, $"{bot.Name} did not enter the world: stays abstract");
                        bot.Tier = BotTier.Abstract;
                        bot.Clock = now;
                        string name = bot.Name;
                        actions.Add(() => host.Stop(name));
                    }
                    break;
                case BotTier.Demoting:
                    if (_context.World.FindPlayer(bot.Name) == null && !host.Running(bot.Name)) Resume(bot, now);
                    else if (tick - bot.TierSince > 30_000) Resume(bot, now);
                    break;
                case BotTier.Full:
                {
                    full++;
                    ClientSession? session = _context.World.FindPlayer(bot.Name);
                    if (session == null || !session.InWorld)
                    {
                        if (!host.Running(bot.Name) || tick - bot.TierSince > 20_000) Resume(bot, now);
                        break;
                    }
                    bool partyWithReal = session.Team?.Members.Any(IsReal) == true;
                    bool watched = watchedScenes.Contains(session.Scene) || partyWithReal || tick < bot.KeepFullUntil || FriendKept(bot);
                    if (watched) bot.LastWatched = tick;
                    if (bot.PendingInviter.Length > 0 && tick - bot.TierSince > 2500)
                    {
                        ClientSession? inviter = _context.World.FindPlayer(bot.PendingInviter);
                        bot.PendingInviter = "";
                        if (inviter != null && inviter.InWorld) TeamDirectory.Invite(inviter, bot.Name);
                    }
                    if (partyWithReal) Summon(bot, session, tick);
                    if (!watched && tick - bot.LastWatched > _settings.DemoteGraceSeconds * 1000L) Demote(bot, session, actions, tick);
                    break;
                }
            }
        }
        PromoteFriends(now, actions, tick);
        if (real.Count == 0) return;
        full += TopUpCrowds(real, sessions, now, actions, tick);
        int room = Math.Max(0, _settings.MaxFullBots - full);
        if (room == 0) return;
        // Promote: online abstract bots in a scene a real player is in, nearest first.
        var candidates = new List<(PopulationBot Bot, double Distance)>();
        foreach (PopulationBot bot in _store.Bots)
        {
            // ephemeral characters are promoted only by whoever made them (crowd, PvP); back in the abstract tier they are discarded
            if (bot.Tier != BotTier.Abstract || bot.Ephemeral || !bot.Online || bot.Activity == null || bot.Activity.Kind == ActivitySimulator.Offline || ActivitySimulator.IsAway(bot.Activity)) continue;
            CharacterRecord? record = Record(bot);
            if (record == null) continue;
            (int scene, float x, _, float z) = Simulator.Location(bot, record, now);
            if (!watchedScenes.Contains(scene)) continue;
            double distance = real.Where(s => s.Scene == scene && s.Mover != null).Select(s =>
            {
                (float px, float pz) = s.Mover!.Now();
                return Math.Sqrt((px - x) * (px - x) + (pz - z) * (pz - z));
            }).DefaultIfEmpty(double.MaxValue).Min();
            candidates.Add((bot, distance));
        }
        foreach ((PopulationBot bot, _) in candidates.OrderBy(c => c.Distance).Take(room)) Promote(bot, now, actions, tick);
    }

    /// <summary>The errand of crowd bots (FullBotHost: HangAroundBehaviour around <see cref="PopulationBot.HangAnchor"/>).</summary>
    public const string HangAroundErrand = "HangAround";

    private Dictionary<int, GeneratedContent.SceneSummary>? _sceneKinds;

    /// <summary>
    /// Keeps every city, dock or suburb a real player is in at <see cref="PopulationSettings.MinBotsAroundPlayer"/> bots at
    /// least. Missing ones are taken from the abstract population wherever they are (offline ones come online), placed out of
    /// sight of every real player in the scene (CrowdSpawnMin..Max away, behind cover where the walk grid finds some) and
    /// walk in to idle around a spot 8-20 m from the player. Returns how many were promoted.
    /// </summary>
    private int TopUpCrowds(List<ClientSession> real, List<ClientSession> sessions, long now, List<Action> actions, long tick)
    {
        int min = _settings.MinBotsAroundPlayer;
        if (min <= 0 || !_settings.FullBots || Host == null) return 0;
        _sceneKinds ??= GeneratedContent.SceneSummaries(_context.Settings);
        if (_settings.EphemeralCrowd)
        {
            TopUpEphemeralCrowds(real, sessions);
            return 0;
        }
        int promoted = 0;
        foreach (ClientSession player in real.Where(s => !s.AtSea && s.Mover != null).GroupBy(s => s.Scene).Select(g => g.First()))
        {
            int scene = player.Scene;
            if (!_sceneKinds.TryGetValue(scene, out GeneratedContent.SceneSummary? summary) || summary.Kind is not ("city" or "dock" or "suburb")) continue;
            int present = sessions.Count(s => s.IsBot && s.InWorld && s.Scene == scene)
                + _store.Bots.Count(b => b.Tier == BotTier.Promoting && b.HangAnchor.Scene == scene);
            int missing = min - present;
            if (missing <= 0) continue;
            OpenVCO.Formats.Navigation.NavGrid? grid = player.MovementGrid;
            if (grid == null) continue;
            List<(float X, float Z)> watchers = real.Where(s => s.Scene == scene && s.Mover != null).Select(s => s.Mover!.Now()).ToList();
            (float px, float pz) = player.Mover!.Now();
            var random = new Random(unchecked((int)tick ^ scene));
            List<PopulationBot> pool = _store.Bots
                .Where(b => b.Tier == BotTier.Abstract && !b.Ephemeral && b.Errand.Length == 0 && _context.World.FindPlayer(b.Name) == null && Record(b) != null)
                .OrderBy(b => b.Online && b.Activity is { AtSea: false } ? 0 : b.Online ? 1 : 2).ThenBy(_ => random.Next())
                .Take(missing).ToList();
            foreach (PopulationBot bot in pool)
            {
                if (CrowdArrival(scene, grid, watchers, (px, pz), player.Height, random) is not { } arrival) break;
                bot.Online = true;
                bot.SessionEnd = Math.Max(bot.SessionEnd, now + 3600);
                bot.Activity = new PopulationActivity
                {
                    Kind = ActivitySimulator.Settle, Scene = scene, X = arrival.Spot.X, Y = arrival.Spot.Y, Z = arrival.Spot.Z, ToX = arrival.Spot.X, ToZ = arrival.Spot.Z,
                };
                bot.Errand = HangAroundErrand;
                bot.HangAnchor = (scene, arrival.Anchor.X, arrival.Anchor.Z);
                bot.HangRadius = arrival.Radius;
                bot.Note($"joins the town crowd: {arrival.What}", now);
                Promote(bot, now, actions, tick);
                promoted++;
            }
        }
        return promoted;
    }

    /// <summary>A walkable spot CrowdSpawnMin..Max from every watcher, hidden from all of them if the grid finds one
    /// (40 tries), else the farthest open one in the band; null when the scene has no room.</summary>
    private (float X, float Z)? CrowdSpot(OpenVCO.Formats.Navigation.NavGrid grid, List<(float X, float Z)> watchers, Random random)
    {
        if (watchers.Count == 0) return null;
        (float cx, float cz) = watchers[0];
        (float X, float Z)? fallback = null;
        for (int i = 0; i < 40; i++)
        {
            double angle = random.NextDouble() * Math.PI * 2;
            double r = _settings.CrowdSpawnMin + random.NextDouble() * Math.Max(0, _settings.CrowdSpawnMax - _settings.CrowdSpawnMin);
            float x = cx + (float)(Math.Cos(angle) * r), z = cz + (float)(Math.Sin(angle) * r);
            if (!grid.IsWalkable(x, z) || OpenVCO.Formats.Scenes.Camps.Inside(grid.SceneId, x, z)) continue;
            if (watchers.Any(w => (w.X - x) * (w.X - x) + (w.Z - z) * (w.Z - z) < _settings.CrowdSpawnMin * _settings.CrowdSpawnMin)) continue;
            if (watchers.All(w => !grid.LineOfSightClear(w.X, w.Z, x, z))) return (x, z);
            fallback ??= (x, z);
        }
        return fallback;
    }

    /// <summary>A crowd bot's arrival: where it appears, the place it goes to and how far it strolls around it there.</summary>
    private readonly record struct CrowdPlan(System.Numerics.Vector3 Spot, (float X, float Z) Anchor, float Radius, string What);

    /// <summary>
    /// Where a crowd bot appears and what it does (TownPlacement): a spot spread over the town, CrowdSpawnMin (and at least
    /// TownPlacement.ArrivalClearance) from every real player and every arrival point into the scene, out of their sight
    /// where possible and apart from the bots already there; it then goes to a place of the town (a shop, a trainer, a
    /// marked building) other bots are not at yet, near enough to the player for the town around them to look lived in,
    /// and either stands about at it (a few metres) or strolls around it. Scenes without town data fall back to the old
    /// out-of-sight ring and a stroll where the bot appeared.
    /// </summary>
    private CrowdPlan? CrowdArrival(int scene, OpenVCO.Formats.Navigation.NavGrid grid, List<(float X, float Z)> watchers, (float X, float Z) player, float height, Random random)
    {
        TownPlacement towns = TownPlacement.Of(_context);
        List<(float X, float Z)> taken = Occupied(scene);
        float clearance = Math.Max(TownPlacement.ArrivalClearance, _settings.CrowdSpawnMin);
        System.Numerics.Vector3 spot;
        if (towns.Spot(scene, watchers, taken, random, clearance) is { } placed) spot = placed;
        else if (CrowdSpot(grid, watchers, random) is { } ring) spot = new System.Numerics.Vector3(ring.X, height, ring.Z);
        else return null;
        List<(float X, float Z)> claimed = _store.Bots.Where(b => b.Tier is BotTier.Promoting or BotTier.Full && b.HangAnchor.Scene == scene)
            .Select(b => (b.HangAnchor.X, b.HangAnchor.Z)).ToList();
        if (towns.Destination(scene, player, claimed, random) is not { } place)
            return new CrowdPlan(spot, (spot.X, spot.Z), 18f, "strolls where it arrived");
        bool stands = random.NextDouble() < 0.5;
        return new CrowdPlan(spot, (place.X, place.Z), stands ? 4f : 18f, (stands ? "stands at " : "strolls around ") + place.What);
    }

    /// <summary>Where bots are in a scene: bot sessions in it and bots on their way in (Promoting).</summary>
    private List<(float X, float Z)> Occupied(int scene)
    {
        var taken = _context.World.Sessions.Where(s => s.IsBot && s.InWorld && s.Scene == scene && s.Mover != null).Select(s => s.Mover!.Now()).ToList();
        foreach (PopulationBot other in _store.Bots.Where(b => b.Tier == BotTier.Promoting && b.Activity is { AtSea: false } a && a.Scene == scene))
            taken.Add(((float)other.Activity!.X, (float)other.Activity.Z));
        return taken;
    }

    /// <summary>
    /// A bot about to log into a town a real player is in, at a spot that would put it where players arrive (a gate, the
    /// harbour's landing, the world start: an abstract activity spot, the shared city spot) or next to the player, or on
    /// top of another bot: it appears at a spread town spot instead (TownPlacement). GM errands keep their spot.
    /// </summary>
    private (float X, float Y, float Z) SpreadArrival(PopulationBot bot, int scene, float x, float y, float z)
    {
        if (bot.Errand.Length > 0 && bot.Errand != HangAroundErrand) return (x, y, z);
        TownPlacement towns = TownPlacement.Of(_context);
        if (!towns.IsTown(scene)) return (x, y, z);
        List<(float X, float Z)> watchers = _context.World.Sessions.Where(s => IsReal(s) && s.Scene == scene && s.Mover != null).Select(s => s.Mover!.Now()).ToList();
        if (watchers.Count == 0) return (x, y, z);
        List<(float X, float Z)> taken = Occupied(scene).Where(t => Math.Abs(t.X - x) > 0.01f || Math.Abs(t.Z - z) > 0.01f).ToList();
        bool crowded = taken.Any(t => (t.X - x) * (t.X - x) + (t.Z - z) * (t.Z - z) < TownPlacement.Spacing * TownPlacement.Spacing / 4);
        if (!crowded && !towns.NearArrival(scene, x, z, watchers)) return (x, y, z);
        var random = new Random(bot.Seed ^ (int)GameClock.TickCount64);
        if (towns.Spot(scene, watchers, taken, random) is not { } spot) return (x, y, z);
        bot.Note($"arrives in town at ({spot.X:F0}, {spot.Z:F0}) rather than at ({x:F0}, {z:F0})", Now);
        return (spot.X, spot.Y, spot.Z);
    }

    /// <summary>
    /// Whether a population bot's arrival is placed by the population itself (TownPlacement.BotArrival leaves it alone):
    /// logging in (Promote chose the spot), GM errands (StallNow, Guard) and bots asked into a player's party.
    /// </summary>
    public bool PlacesItself(ClientSession session)
    {
        if (Bot(session.Name) is not { } bot) return false;
        return !session.InWorld || bot.Errand.Length > 0 && bot.Errand != HangAroundErrand || bot.PendingInviter.Length > 0;
    }

    private void Promote(PopulationBot bot, long now, List<Action> actions, long tick)
    {
        CharacterRecord? record = Record(bot);
        FullBotHost? host = Host;
        if (record == null || host == null) return;
        (int scene, float x, float y, float z) = Simulator.Location(bot, record, now);
        if (bot.Activity is { AtSea: true })
        {
            bot.SeaHandover = (scene, x, z);
            if (record.LastPort == 0 || !_context.Data.Scenes.Exists(record.LastPort)) record.LastPort = World.PortNear(scene)?.Scene ?? _context.Settings.World.StartScene;
            record.Scene = record.LastPort;
            record.Position = null;
        }
        else
        {
            bot.SeaHandover = default;
            (x, y, z) = SpreadArrival(bot, scene, x, y, z);
            record.Scene = scene;
            record.Position = [MathF.Round(x, 2), MathF.Round(y, 2), MathF.Round(z, 2)];
        }
        bot.Tier = BotTier.Promoting;
        bot.TierSince = tick;
        bot.LastWatched = tick;
        bot.Online = true;
        Persona persona = Simulator.PersonaOf(bot);
        string focus = bot.Errand.Length > 0 ? bot.Errand : bot.Activity?.Kind ?? "";
        bot.Note($"promoted (was {focus})", now);
        Log.Info(Tag, $"promote {bot.Name} ({bot.Persona}, {focus}) in scene {(bot.SeaHandover.Scene != 0 ? bot.SeaHandover.Scene : scene)}");
        HashSet<string>? foes = bot.Foes;
        (int Scene, float X, float Z)? anchor = focus == HangAroundErrand ? bot.HangAnchor : null;
        // the ship class its abstract timeline rebuilds towards (socialites draw theirs from the seed)
        var memory = new Dictionary<string, object>(bot.Memory ?? new Dictionary<string, object>())
        {
            [OpenVCO.Bots.Behaviours.ShipRebuildBehaviour.ClassKey] = Simulator.ShipClass(bot),
            [OpenVCO.Bots.Behaviours.QuestBehaviour.ProfessionKey] = Simulator.ProfessionDue(bot),
            // what it did in the abstract tier, for small talk (docs/bots.md "Interactivity")
            [OpenVCO.Bots.Behaviours.BotDiary.StoriesKey] = BotStories.From(bot),
        };
        actions.Add(() => host.Start(bot, persona, focus, foes, anchor, memory));
    }

    private void Demote(PopulationBot bot, ClientSession session, List<Action> actions, long tick)
    {
        bot.Hp = Math.Clamp(session.Hp / (double)Math.Max(1, session.MaxHp), 0.05, 1);
        (float x, float z) = session.Mover!.Now();
        bot.Activity = new PopulationActivity
        {
            Kind = ActivitySimulator.Settle, Scene = session.Scene, X = x, Y = session.Height, Z = z, ToX = x, ToZ = z, AtSea = session.AtSea,
        };
        bot.Tier = BotTier.Demoting;
        bot.TierSince = tick;
        Log.Info(Tag, $"demote {bot.Name} in scene {session.Scene}");
        string name = bot.Name;
        FullBotHost host = Host!;
        actions.Add(() => host.Stop(name));
    }

    /// <summary>Back to the abstract tier, carrying on from where the session left the character.</summary>
    private void Resume(PopulationBot bot, long now)
    {
        bot.Errand = "";
        bot.HangAnchor = default;
        bot.HangRadius = 0;
        bot.Foes = null;
        bot.OnEnter = null;
        bot.Memory = null;
        CharacterRecord? record = Record(bot);
        bot.Tier = BotTier.Abstract;
        bot.Clock = now;
        if (record == null) return;
        var random = new Random(bot.Seed ^ (int)now);
        PopulationActivity settle = Simulator.SettleHere(bot, record, now, random);
        if (bot.Activity is { Kind: ActivitySimulator.Settle, Scene: not 0 } kept)
        {
            settle.Scene = kept.Scene;
            settle.X = settle.ToX = kept.X;
            settle.Z = settle.ToZ = kept.Z;
            settle.Y = kept.Y;
            settle.AtSea = kept.AtSea;
        }
        bot.Activity = settle;
        bot.Note("back to the abstract tier", now);
    }

    /// <summary>A party bot that could not reach its leader's scene by itself within FollowSummonSeconds is brought there (PartyFetch.Late).</summary>
    private void Summon(PopulationBot bot, ClientSession session, long tick)
    {
        bot.LeaderApartSince = PartyFetch.Late(session, bot.LeaderApartSince, tick, _settings.FollowSummonSeconds);
    }

    /// <summary>
    /// The party "summon" command (docs/bots.md "Party summon"): brings the full bot to its party leader now, into the leader's
    /// scene and instance copy like the FollowSummonSeconds fallback, on walkable ground behind the leader (a slot per
    /// party member), or at sea aft of the leader's ship (PartyFormation). Returns what happened: "placed", "near" (already within 12 m of
    /// the leader in the same scene), or why not ("not in a party", "gone").
    /// </summary>
    public string SummonToLeader(string botName)
    {
        lock (_context.World.Sync)
        {
            string result = PartyFetch.Now(_context.World, botName);
            if (result == "placed" && Bot(botName) is { } bot) bot.LeaderApartSince = 0;
            return result;
        }
    }

    /// <summary>What outfit piece of its profession, or which of the smiths' additional weapons, a playing bot would buy now, by the rule of the simulated captains, and who sells it.</summary>
    public OpenVCO.Bots.Behaviours.OutfitWish? NextOutfit(string botName)
    {
        lock (_context.World.Sync)
        {
            if (_context.Data.Outfits is not { } outfits || Bot(botName) is not { } bot || Record(bot) is not { } record) return null;
            List<OpenVCO.Bots.Behaviours.OutfitWish> wishes = Simulator.OutfitsWanted(bot, record).Where(piece => piece.Price <= record.Money)
                .Select(piece => new OpenVCO.Bots.Behaviours.OutfitWish(piece.Item, piece.Price, outfits.MerchantsOf(piece.Item))).ToList();
            // what this city sells comes before what it does not: a bot never sails for its clothes or weapon
            int here = _context.World.FindPlayer(botName)?.Scene ?? record.Scene;
            return wishes.Find(wish => wish.Vendors.Any(npc => _context.Data.Npcs.TryGetValue(npc, out NpcDefinition? merchant) && merchant.Scene / 1000 == here / 1000)) ?? wishes.FirstOrDefault();
        }
    }

    /// <summary>Puts a party member next to its leader: same scene and copy, a slot of its own around the leader.</summary>
    internal static bool PlaceNear(ClientSession session, ClientSession leader)
    {
        // nobody follows a captain into prison, and an arrested bot serves its own term
        if (leader.Imprisoned || session.Imprisoned || leader.Scene == session.Context.Data.Rules.Pvp.PrisonScene) return false;
        int slot = Math.Max(1, leader.Team?.Members.IndexOf(session) ?? 1);
        if (leader.Scene != session.Scene || leader.Copy != session.Copy || leader.AtSea != session.AtSea)
        {
            var directory = InstanceDirectory.Of(session.Context);
            var sea = SeaWorld.Of(session.Context);
            if (session.Hp <= 0 || session.SeaSunk) return false;
            // SEA-03 (c31b9d9): an escort left in an open-sea battle its captain is no longer in sails back out first
            if (sea.OpenSeaBattleOf(session) is { } own && sea.OpenSeaBattleOf(leader) != own)
            {
                sea.LeaveOpenSeaBattle(session, clear: true);
                if (sea.InOpenSeaBattle(session)) return false;
            }
            if (sea.StormSceneOf(session) is { } ownStorm && sea.StormSceneOf(leader) != ownStorm)
            {
                sea.LeaveStorm(session, "You sail out of the storm. The sea calms down.");
                if (sea.InStormScene(session)) return false;
            }
            if (sea.BattlefieldOf(session) != null)
            {
                sea.LeaveBattlefield(session);
                if (sea.BattlefieldOf(session) != null) return false;
            }
            if (sea.BattlefieldOf(leader) is { } field)
            {
                if (!session.OnOcean || !sea.EnterBattlefield(session, field.Battlefield, field.Entrance)) return false;
            }
            else if (sea.OpenSeaBattleOf(leader) is { } openSea)
            {
                // SEA-03: the party's escorts sail into their captain's open-sea battle copy with him (it is a managed copy,
                // which the admission below refuses), as they followed him into the offshore scene before
                if (!session.OnOcean || !sea.EnterOpenSeaBattle(session, openSea)) return false;
            }
            else if (sea.StormSceneOf(leader) is { } storm)
            {
                if (!session.OnOcean || !sea.EnterStormScene(session, storm)) return false;
            }
            else if (session.Scene != leader.Scene || session.Copy != leader.Copy || session.AtSea != leader.AtSea)
            {
                // an expedition takes its captain's party along, on the way out and home
                if (!OverlandDirectory.Of(session.Context).Follow(session, leader))
                {
                    // Use normal admission. Manually copying an ID bypassed level, floor and arena rules.
                    if (directory.Copy(leader.Copy)?.Managed == true || directory.Copy(session.Copy)?.Managed == true) return false;
                    if (!directory.Admit(session, leader.Scene))
                    {
                        leader.SystemMessage($"{session.Name} cannot enter this floor. Check entry requirements.");
                        return false;
                    }
                    session.ForceLand = !leader.AtSea;
                    session.Travel(leader.Scene);
                }
            }
            if (session.Copy != leader.Copy || session.Scene != leader.Scene || session.AtSea != leader.AtSea) return false;
        }
        (float x, float z) = leader.Mover!.Now();
        var spot = PartyFormation.Slot(x, z, leader.Mover.Heading, slot, leader.AtSea,
            grid: leader.AtSea ? null : leader.MovementGrid, ocean: leader.OnOcean);
        session.TeleportTo(spot.X, spot.Z);
        return true;
    }

    // ------------------------------------------------------------------ friend-list bots stay online

    /// <summary>Bot name -> tick until which it is kept online (friend of an online real player, plus FriendGraceSeconds).</summary>
    private readonly Dictionary<string, long> _friendKept = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _befriendedNow = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the bot is kept online for a friend now (tests, diagnostics).</summary>
    public bool KeptForFriend(string botName)
    {
        lock (_context.World.Sync) return _friendKept.TryGetValue(botName, out long until) && GameClock.TickCount64 < until;
    }

    private bool FriendKept(PopulationBot bot) => _friendKept.TryGetValue(bot.Name, out long until) && GameClock.TickCount64 < until;

    /// <summary>Collects the bots on the friend lists of the real players online (under the world lock).</summary>
    private void UpdateFriendKept(long now)
    {
        _befriendedNow.Clear();
        if (!_settings.FriendsStayOnline)
        {
            _friendKept.Clear();
            return;
        }
        long tick = GameClock.TickCount64;
        foreach (ClientSession player in _context.World.Sessions.Where(IsReal))
            foreach (string name in player.Character.Friends)
                if (Bot(name) is { Ephemeral: false } bot && _befriendedNow.Count < Math.Max(0, _settings.MaxFriendBots) && _befriendedNow.Add(bot.Name))
                {
                    if (!FriendKept(bot)) bot.Note($"comes online for {player.Name}", now);
                    _friendKept[bot.Name] = tick + _settings.FriendGraceSeconds * 1000L;
                }
        foreach (string gone in _friendKept.Where(p => tick >= p.Value).Select(p => p.Key).ToList())
        {
            // the grace is over: back to the normal rotation (it logs off within half an hour, then the presence curve decides)
            _friendKept.Remove(gone);
            if (Bot(gone) is { } bot) bot.SessionEnd = Math.Min(bot.SessionEnd, now + _random.Next(300, 1801));
        }
    }

    /// <summary>Friend-list bots of players online that are not in the world yet log in (promoted where they are).</summary>
    private void PromoteFriends(long now, List<Action> actions, long tick)
    {
        foreach (string name in _befriendedNow)
        {
            if (Bot(name) is not { Tier: BotTier.Abstract } bot || _context.World.FindPlayer(name) != null) continue;
            if (!bot.Online)
            {
                bot.Online = true;
                Simulator.OnlineCount++;
            }
            bot.SessionEnd = Math.Max(bot.SessionEnd, now + 7200);
            if (bot.Activity == null || bot.Activity.Kind == ActivitySimulator.Offline || Record(bot) == null) continue; // next tick, once it has an activity
            Promote(bot, now, actions, tick);
        }
    }

    // ------------------------------------------------------------------ ephemeral crowd

    private int PersistentCount => _store.Bots.Count(b => !b.Ephemeral);

    /// <summary>Real player name -> ephemeral crowd bots being grown for them.</summary>
    private readonly Dictionary<string, int> _crowdPending = new(StringComparer.OrdinalIgnoreCase);
    private int _ephemeralIndex;

    /// <summary>
    /// Keeps every real player in a city, dock or suburb at &lt;see cref="PopulationSettings.MinBotsAroundPlayer"/&gt; bots of their
    /// own level band (total level within CrowdLevelRange) in the scene. Missing ones are made as ephemeral characters, grown
    /// in the background to a level in the band, then placed out of sight and walk in like the persistent crowd.
    /// </summary>
    private void TopUpEphemeralCrowds(List<ClientSession> real, List<ClientSession> sessions)
    {
        int min = _settings.MinBotsAroundPlayer;
        foreach (ClientSession player in real.Where(s => !s.AtSea && s.Mover != null && s.MovementGrid != null))
        {
            if (!_sceneKinds!.TryGetValue(player.Scene, out GeneratedContent.SceneSummary? summary) || summary.Kind is not ("city" or "dock" or "suburb")) continue;
            (int level, int range) = LevelBand(player.Character);
            int present = sessions.Count(s => s.IsBot && s.InWorld && s.Scene == player.Scene && CountsForBand(Bot(s.Name), s.Character, level, range))
                + _store.Bots.Count(b => b.Ephemeral && b.Tier == BotTier.Promoting && b.CrowdFor.Equals(player.Name, StringComparison.OrdinalIgnoreCase))
                + _crowdPending.GetValueOrDefault(player.Name);
            for (int i = present; i < min; i++)
            {
                _crowdPending[player.Name] = _crowdPending.GetValueOrDefault(player.Name) + 1;
                int target = Math.Max(1, level + _random.Next(-range, range + 1));
                string name = player.Name;
                // a crowd bot of this band that walked off from another town comes again before a new one is grown
                ReservedCrowd? kept = TakeReserved(level, range);
                _ = Task.Run(() => GrowEphemeral(name, target, _stopping.Token, kept, (level, range)));
            }
        }
    }

    /// <summary>A player's total level and the crowd's level band around it.</summary>
    public (int Level, int Range) LevelBand(CharacterRecord character) => LevelBand(Progress.TotalLevel(character));

    /// <summary>The crowd's level band around a total level.</summary>
    public (int Level, int Range) LevelBand(int level) => (level, Math.Max(3, (int)Math.Round(level * Math.Max(0, _settings.CrowdLevelRange))));

    /// <summary>
    /// Whether a bot counts for the crowd of a band: its total level is in the band, or (Crowd world, 2026-12-30) it is a crowd
    /// bot whose whole head start ran out below the level it was grown for and that aim is in the band. Such a bot is no
    /// wasted grow: it counts for the captain it was grown for and comes again from the reserve for one of the same strength,
    /// with the level it earned. Bots below the band for any other reason stay out.
    /// </summary>
    private bool CountsForBand(PopulationBot? bot, CharacterRecord character, int level, int range) =>
        Math.Abs(Progress.TotalLevel(character) - level) <= range
        || bot is { Ephemeral: true, CrowdSpent: true } && Math.Abs(bot.CrowdAim - level) <= range;

    /// <summary>Under the world lock, after a head start of a new crowd bot: what it aimed at and whether the head start ran out below it.</summary>
    private void MarkGrown(PopulationBot bot, CharacterRecord record, int target)
    {
        bot.CrowdAim = target;
        bot.CrowdSpent = Progress.TotalLevel(record) < target;
    }

    /// <summary>
    /// Makes one ephemeral character and runs a quiet, always-online head start until its total level reaches
    /// &lt;paramref name="target"/&gt; (it learns, gears up from shops and earns like any population bot, so its kit fits its
    /// level), then sends it into the player's scene for the crowd. Runs off the world lock except for each simulated day.
    /// </summary>
    private void GrowEphemeral(string playerName, int target, CancellationToken token, ReservedCrowd? kept = null, (int Level, int Range)? band = null)
    {
        PopulationBot? bot = null;
        CharacterRecord? record = null;
        bool placed = false, gated = false;
        var grown = new StrongBox<int>();
        var growWatch = Stopwatch.StartNew();
        int bornLevel = -1;
        try
        {
            Random random = new(kept != null ? kept.Bot.Seed ^ (int)Now : 0);
            if (kept != null)
            {
                (bot, record) = (kept.Bot, kept.Record);
                lock (_context.World.Sync) _byName[bot.Name] = bot;
            }
            else
            {
                // one crowd bot grows at a time, paced (CrowdGrowShare of one core): a strong captain's five kept one core
                // full for minutes in the third test build and the collector stopped the world for seconds a minute
                kept = WaitForTurn(band, token, out gated);
                if (kept != null)
                {
                    (bot, record) = (kept.Bot, kept.Record);
                    random = new Random(kept.Bot.Seed ^ (int)Now);
                    lock (_context.World.Sync) _byName[bot.Name] = bot;
                }
                else
                {
                    lock (_context.World.Sync) bot = ReserveEphemeral(out record);
                    if (bot == null || record == null) return;
                    random = new Random(bot.Seed);
                }
            }
            bot.CrowdFor = playerName;
            int startLevel;
            lock (_context.World.Sync) startLevel = Progress.TotalLevel(record);
            bornLevel = startLevel;
            if (kept == null && !GrowTo(bot, record, target, random, token, paced: true, steps: grown)) return;
            if (kept == null) lock (_context.World.Sync) MarkGrown(bot, record, target);
            if (gated)
            {
                _crowdGrowGate.Release();
                gated = false;
            }
            var actions = new List<Action>();
            lock (_context.World.Sync)
            {
                ClientSession? player = _context.World.FindPlayer(playerName);
                if (player is not { InWorld: true, AtSea: false, Mover: not null } || player.MovementGrid is not { } grid || Host == null) return;
                int scene = player.Scene;
                List<(float X, float Z)> watchers = _context.World.Sessions.Where(s => IsReal(s) && s.Scene == scene && s.Mover != null).Select(s => s.Mover!.Now()).ToList();
                if (CrowdArrival(scene, grid, watchers, player.Mover.Now(), player.Height, random) is not { } arrival) return;
                long now = Now, tick = GameClock.TickCount64;
                bot.Clock = now;
                bot.Hp = 1;
                bot.Online = true;
                bot.SessionEnd = now + 3600;
                bot.Activity = new PopulationActivity
                {
                    Kind = ActivitySimulator.Settle, Scene = scene, X = arrival.Spot.X, Y = arrival.Spot.Y, Z = arrival.Spot.Z, ToX = arrival.Spot.X, ToZ = arrival.Spot.Z,
                };
                bot.Errand = HangAroundErrand;
                bot.HangAnchor = (scene, arrival.Anchor.X, arrival.Anchor.Z);
                bot.HangRadius = arrival.Radius;
                bot.Note(kept != null
                    ? $"came again for {playerName}'s crowd (level {Progress.TotalLevel(record)}): {arrival.What}"
                    : $"made for {playerName}'s crowd (level {Progress.TotalLevel(record)}, target {target}, born {startLevel}): {arrival.What}", now);
                _store.Bots.Add(bot);
                placed = true;
                Promote(bot, now, actions, tick);
            }
            foreach (Action action in actions) action();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Log.Error(Tag, exception);
        }
        finally
        {
            if (gated) _crowdGrowGate.Release();
            lock (_context.World.Sync)
            {
                if (_crowdPending.TryGetValue(playerName, out int pending)) 
                {
                    if (pending <= 1) _crowdPending.Remove(playerName);
                    else _crowdPending[playerName] = pending - 1;
                }
                if (bot != null && !placed) Forget(bot);
                // one line per crowd grow (Crowd world): what it aimed at, what it reached, how long it took, where it came from
                if (bot != null && record != null)
                    Log.Info(Tag, $"crowd grow for {playerName}: {bot.Name} {(kept != null ? "from the reserve" : "new")}, target {target}, born {bornLevel}, reached {Progress.TotalLevel(record)}, {grown.Value} steps, {growWatch.Elapsed.TotalSeconds:F1} s, {(bot.CrowdSpent ? $"head start spent below {bot.CrowdAim}, " : "")}{(placed ? "placed" : "not placed")}");
            }
        }
    }


    /// <summary>
    /// The quiet, always-online head start of an ephemeral character until its total level reaches <paramref name="target"/>
    /// (it learns, gears up from shops and earns like any population bot, so its kit fits its level); trims an overshoot back.
    /// Runs off the world lock except for each simulated day. False when cancelled.
    /// </summary>
    private bool GrowTo(PopulationBot bot, CharacterRecord record, int target, Random random, CancellationToken token, GrowTrace? trace = null,
        bool paced = false, StrongBox<int>? steps = null)
    {
        double share = Math.Clamp(_settings.CrowdGrowShare, 0.01, 1);
        long heldMs = 0;
        long fixedNow = trace?.Until ?? 0;
        long start = (fixedNow > 0 ? fixedNow : Now) - Math.Max(1, _settings.EphemeralHeadStartDaysMax) * 86400L;
        bot.Clock = start;
        long t = start + 1800;
        // the same steps as one simulated day per hold, but at most TickSliceMilliseconds of them under the world lock at a time
        // (server speed 4: a hold of a day took up to 0.75 s while a strong player changed towns); 0 = a day per hold
        int slice = trace?.SliceMilliseconds ?? _settings.TickSliceMilliseconds;
        var watch = new Stopwatch();
        while (!token.IsCancellationRequested)
        {
            lock (_context.World.Sync)
            {
                using WorldHealth.Hold hold = _context.World.Health.Enter("population crowd");
                if (trace != null) trace.Holds++;
                long now = fixedNow > 0 ? fixedNow : Now;
                bool quiet = Simulator.Quiet;
                Simulator.Quiet = true;
                watch.Restart();
                try
                {
                    // 30-minute steps while far from the target, 5-minute ones near it (early levels come fast)
                    for (int step = 0; step < 48 && t < now && Progress.TotalLevel(record) < target && (slice <= 0 || step == 0 || watch.ElapsedMilliseconds < slice); step++)
                    {
                        Simulator.Run(bot, record, t, random, pinned: true);
                        trace?.Steps.Add(t);
                        if (steps != null) steps.Value++;
                        t += target - Progress.TotalLevel(record) > 8 ? 1800 : 300;
                    }
                }
                finally
                {
                    Simulator.Quiet = quiet;
                    heldMs = watch.ElapsedMilliseconds;
                }
                if (t >= now || Progress.TotalLevel(record) >= target) break;
            }
            // paced: rest so that the growing takes about CrowdGrowShare of one core (the steps and their order stay the same)
            Thread.Sleep(paced ? (int)Math.Max(1, heldMs * (1 / share - 1)) : 1);
        }
        if (token.IsCancellationRequested) return false;
        lock (_context.World.Sync)
        {
            // A finished hunt or a quest reward pays out at once and can overshoot: trim the highest skills back to the target.
            while (Progress.TotalLevel(record) > target
                   && Progress.SkillKeys(record).Where(k => Progress.SkillLevel(record, k) > 1).MaxBy(k => Progress.SkillLevel(record, k)) is { } highest)
            {
                Progress.SetSkillLevel(record, highest, Progress.SkillLevel(record, highest) - 1);
                record.SkillExperience.Remove(highest);
            }
        }
        return true;
    }

    /// <summary>What a grown head start did (tests): the simulated step times in order, the number of world-lock holds, and the
    /// fixed clock and slice it ran with.</summary>
    public sealed class GrowTrace
    {
        public long Until { get; init; }
        public int SliceMilliseconds { get; init; }
        public List<long> Steps { get; } = [];
        public int Holds { get; set; }
    }

    /// <summary>
    /// Tests: grows one ephemeral crowd character to &lt;paramref name="target"/&gt; like a crowd bot, on a fixed clock
    /// (&lt;paramref name="until"/&gt;) and with the given slice (0 = a simulated day per hold), then forgets it. It is never placed,
    /// so it never enters the world.
    /// </summary>
    public (CharacterRecord Record, GrowTrace Trace) GrowSample(int target, int sliceMilliseconds, long until)
    {
        PopulationBot? bot;
        CharacterRecord? record;
        lock (_context.World.Sync) bot = ReserveEphemeral(out record);
        if (bot == null || record == null) throw new InvalidOperationException("no ephemeral character could be made");
        var trace = new GrowTrace { Until = until, SliceMilliseconds = sliceMilliseconds };
        try
        {
            GrowTo(bot, record, target, new Random(bot.Seed), CancellationToken.None, trace);
            return (record, trace);
        }
        finally
        {
            lock (_context.World.Sync) Forget(bot);
        }
    }

    /// <summary>Errand of the ephemeral fighters made for instanced PvP (ArenaDirectory.Bots.cs): FullBotHost gives them only
    /// the PvP behaviours plus Defend and Rest, so they wait where they are put until their match.</summary>
    public const string ArenaErrand = "Arena";

    /// <summary>An ephemeral fighter to make for an arena, a cup, the Roman Arena or a siege (<see cref="SpawnEphemeral"/>).</summary>
    public sealed class EphemeralOrder
    {
        /// <summary>The real player it is made for (log lines).</summary>
        public string For { get; init; } = "";
        /// <summary>Total level to grow it to (the player's band, LevelBand).</summary>
        public int Level { get; init; } = 1;
        /// <summary>The player a land fighter is to match in health and weapon skill (null: as it grew).</summary>
        public FighterMark? Like { get; init; }
        /// <summary>Where it logs in; called under the world lock once it is grown (null: not wanted any more).</summary>
        public Func<(int Scene, float X, float Y, float Z)?> Place { get; init; } = () => null;
        /// <summary>Its brain's blackboard (the PvP intel).</summary>
        public Dictionary<string, object>? Memory { get; init; }
        /// <summary>Kit for the activity (under the world lock, before it logs in).</summary>
        public Action<PopulationBot, CharacterRecord>? Kit { get; init; }
        /// <summary>Under the world lock: the bot was placed and is logging in, or null when it could not be made.</summary>
        public Action<PopulationBot?>? Done { get; init; }
    }

    /// <summary>
    /// Makes an ephemeral character for instanced PvP: grown in the background to the order's level like the crowd (its own
    /// shop gear, stunts, ship), kitted, then logged in where the order places it with the <see cref="ArenaErrand"/> and kept
    /// full (no demotion) until <see cref="Dismiss"/>. Never saved; discarded once it leaves the world.
    /// </summary>
    public void SpawnEphemeral(EphemeralOrder order)
    {
        if (Host == null)
        {
            order.Done?.Invoke(null);
            return;
        }
        _ = Task.Run(() => GrowFor(order, _stopping.Token));
    }

    private void GrowFor(EphemeralOrder order, CancellationToken token)
    {
        PopulationBot? bot = null;
        CharacterRecord? record = null;
        bool placed = false;
        try
        {
            lock (_context.World.Sync) bot = ReserveEphemeral(out record);
            if (bot == null || record == null) return;
            var random = new Random(bot.Seed);
            if (!GrowTo(bot, record, Math.Max(1, order.Level), random, token)) return;
            var actions = new List<Action>();
            lock (_context.World.Sync)
            {
                if (Host == null || order.Place() is not { } at) return;
                if (order.Like is { } mark) Simulator.ShapeFighter(bot, record, mark, random);
                order.Kit?.Invoke(bot, record);
                long now = Now, tick = GameClock.TickCount64;
                bot.Clock = now;
                bot.Hp = 1;
                bot.Online = true;
                bot.SessionEnd = now + 7200;
                bot.Activity = new PopulationActivity { Kind = ActivitySimulator.Settle, Scene = at.Scene, X = at.X, Y = at.Y, Z = at.Z, ToX = at.X, ToZ = at.Z };
                bot.Errand = ArenaErrand;
                bot.Memory = order.Memory;
                bot.KeepFullUntil = tick + 4 * 3600_000L;
                bot.Note($"made for {order.For}'s PvP (level {Progress.TotalLevel(record)}, target {order.Level})", now);
                _store.Bots.Add(bot);
                placed = true;
                Promote(bot, now, actions, tick);
                order.Done?.Invoke(bot);
            }
            foreach (Action action in actions) action();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Log.Error(Tag, exception);
        }
        finally
        {
            if (!placed)
                lock (_context.World.Sync)
                {
                    if (bot != null) Forget(bot);
                    order.Done?.Invoke(null);
                }
        }
    }

    /// <summary>Logs an ephemeral PvP bot out (its session saves, then it is discarded with its account). Under the world lock.</summary>
    public void Dismiss(string name)
    {
        if (Bot(name) is not { Ephemeral: true } bot) return;
        bot.KeepFullUntil = 0;
        bot.Note("dismissed", Now);
        Log.Info(Tag, $"ephemeral {name} dismissed");
        Host?.Stop(name);
    }

    /// <summary>A new ephemeral character (account EphemeralPrefix + n), not in the store yet.</summary>
    private PopulationBot? ReserveEphemeral(out CharacterRecord? record)
    {
        record = null;
        string account;
        do account = EphemeralPrefix + (++_ephemeralIndex).ToString("0000", System.Globalization.CultureInfo.InvariantCulture);
        while (_context.Accounts.Characters(AccountKey(account)).Count > 0);
        int look = CharacterModels.CrowdStart(_context.Settings) + _ephemeralIndex - 1;
        string? name = NewName(look);
        if (name == null) return null;
        string gather = GatherSkills[_random.Next(GatherSkills.Length)];
        var bot = new PopulationBot
        {
            Name = name, Account = account, Persona = PickPersona(), Seed = _random.Next(), Created = Now, Shift = _random.Next(-3, 4),
            Skill = gather, Craft = gather switch
            {
                "SKILL_MINING" => "SKILL_FOUNDRY",
                "SKILL_LUMBER" => "SKILL_SHIPBUILDING",
                "SKILL_PLANTING" => _random.Next(2) == 0 ? "SKILL_SEWING" : "SKILL_ALCHEMY",
                _ => "SKILL_ALCHEMY",
            },
            Ephemeral = true,
        };
        List<CharacterRecord> characters = _context.Accounts.Characters(AccountKey(account));
        characters.Add(NewRecord(name, look));
        record = characters[0];
        Simulator.Arm(bot, record, Now);
        bot.CrowdFor = "";
        _byName[bot.Name] = bot;
        return bot;
    }

    /// <summary>Drops ephemeral bots that left the world (back to the abstract tier): out of the store, names and accounts.</summary>
    private void DiscardLeftEphemerals()
    {
        foreach (PopulationBot bot in _store.Bots.Where(b => b.Ephemeral && b.Tier == BotTier.Abstract).ToList())
        {
            _store.Bots.Remove(bot);
            // CrowdFor, not the errand: Resume (the demote) has cleared the errand by the time the bot is discarded
            if (bot.CrowdFor.Length > 0 && _settings.CrowdReserveMinutes > 0 && Record(bot) is { } record)
            {
                // a crowd bot that walked off waits, out of the world and not simulated, for another crowd of its band
                if (_byName.TryGetValue(bot.Name, out PopulationBot? known) && ReferenceEquals(known, bot)) _byName.Remove(bot.Name);
                _crowdReserve.Add(new ReservedCrowd(bot, record, Now));
                Log.Info(Tag, $"ephemeral {bot.Name} left and waits for another crowd");
                continue;
            }
            Forget(bot);
            Log.Info(Tag, $"ephemeral {bot.Name} left");
        }
        TrimReserve();
    }

    /// <summary>
    /// Tests: grows one crowd character, lets it walk off (as a demoted crowd bot does) and takes it back from the reserve for
    /// a crowd of its band. Gives whether the same character came back (not a copy), whether it was out of the world and of the
    /// name lookup while it waited, and the silver of all characters before it walked off and after it came back.
    /// </summary>
    public (bool Same, bool HiddenWhileWaiting, long SilverBefore, long SilverAfter) ReserveRoundTrip(int target, long until)
    {
        PopulationBot? bot;
        CharacterRecord? record;
        lock (_context.World.Sync) bot = ReserveEphemeral(out record);
        if (bot == null || record == null) throw new InvalidOperationException("no ephemeral character could be made");
        GrowTo(bot, record, target, new Random(bot.Seed), CancellationToken.None, new GrowTrace { Until = until });
        lock (_context.World.Sync)
        {
            long Silver() => _context.Accounts.AllCharacters().Sum(c => (long)c.Money + c.Bank);
            // walks off the way a demoted crowd bot does: Resume clears its errand and puts it back to the abstract tier
            bot.CrowdFor = "test";
            bot.Errand = HangAroundErrand;
            _store.Bots.Add(bot);
            Resume(bot, Now);
            long before = Silver();
            DiscardLeftEphemerals();
            bool hidden = Bot(bot.Name) == null && !_store.Bots.Contains(bot) && _context.World.FindPlayer(bot.Name) == null;
            ReservedCrowd? kept = TakeReserved(Progress.TotalLevel(record), 0);
            bool same = kept != null && ReferenceEquals(kept.Bot, bot) && ReferenceEquals(kept.Record, record) && ReferenceEquals(Record(bot), record);
            long after = Silver();
            Forget(bot);
            return (same, hidden, before, after);
        }
    }

    /// <summary>
    /// Tests (Crowd world, 2026-12-30): grows one crowd character for a captain of total level <paramref name="captain"/> like a
    /// crowd bot (on a fixed clock, unpaced) and gives the level it reached, whether its head start ran out below that, whether it
    /// counts for that captain's crowd and for one of total level <paramref name="other"/>, how many crowd bots that captain would
    /// still be missing with <paramref name="min"/> of them and with one fewer round him, and, after it walked off, whether it
    /// comes again from the reserve for the other captain (taken first) and for one of the same strength.
    /// </summary>
    public (int Reached, bool Spent, bool CountsForHim, bool CountsForOther, int MissingWithAll, int MissingWithOneFewer, bool ComesForOther, bool ComesForHim)
        SpentCrowdSample(int captain, int other, int min, long until)
    {
        PopulationBot? bot;
        CharacterRecord? record;
        lock (_context.World.Sync) bot = ReserveEphemeral(out record);
        if (bot == null || record == null) throw new InvalidOperationException("no ephemeral character could be made");
        GrowTo(bot, record, captain, new Random(bot.Seed), CancellationToken.None, new GrowTrace { Until = until });
        lock (_context.World.Sync)
        {
            MarkGrown(bot, record, captain);
            (int hl, int hr) = LevelBand(captain);
            (int ol, int orange) = LevelBand(other);
            bool forHim = CountsForBand(bot, record, hl, hr), forOther = CountsForBand(bot, record, ol, orange);
            // the same count TopUpEphemeralCrowds makes for the bots in his scene
            int Missing(int round) => Math.Max(0, min - Enumerable.Repeat(record, round).Count(c => CountsForBand(bot, c, hl, hr)));
            int all = Missing(min), fewer = Missing(min - 1);
            // walks off the way a demoted crowd bot does
            bot.CrowdFor = "test";
            bot.Errand = HangAroundErrand;
            _store.Bots.Add(bot);
            Resume(bot, Now);
            DiscardLeftEphemerals();
            ReservedCrowd? forOtherKept = TakeReserved(ol, orange);
            ReservedCrowd? forHimKept = TakeReserved(hl, hr);
            Forget(bot);
            return (Progress.TotalLevel(record), bot.CrowdSpent, forHim, forOther, all, fewer,
                forOtherKept != null && ReferenceEquals(forOtherKept.Bot, bot), forHimKept != null && ReferenceEquals(forHimKept.Bot, bot));
        }
    }

    /// <summary>A crowd bot out of the world between two crowds: the same character and record, never a copy, so whatever it
    /// owns is in the world once; forgotten (as before) after CrowdReserveMinutes or beyond CrowdReserveMax.</summary>
    private sealed record ReservedCrowd(PopulationBot Bot, CharacterRecord Record, long Since);

    private readonly List<ReservedCrowd> _crowdReserve = [];
    private readonly SemaphoreSlim _crowdGrowGate = new(1, 1);

    /// <summary>How often a crowd bot waiting for its turn to grow looks into the reserve.</summary>
    private const int ReserveLookMilliseconds = 500;

    /// <summary>
    /// Waits for the turn to grow (one at a time, <see cref="_crowdGrowGate"/>). A crowd bot of the band that walks off from
    /// another town while this one waits comes instead and needs no turn: a paced head start to a strong captain's level holds
    /// the turn for minutes (Crowd third: a reserved bot waited from 16:21:30 while the next town got a new one at 16:23:33).
    /// Gives the reserved bot, or null with <paramref name="gated"/> true once the turn is this one's.
    /// </summary>
    private ReservedCrowd? WaitForTurn((int Level, int Range)? band, CancellationToken token, out bool gated)
    {
        gated = false;
        ReservedCrowd? kept = null;
        while (true)
        {
            if (band is { } b) lock (_context.World.Sync) kept = TakeReserved(b.Level, b.Range);
            if (kept != null) return kept;
            if (_crowdGrowGate.Wait(ReserveLookMilliseconds, token)) break;
        }
        gated = true;
        // the turn came: one that walked off at the last moment still comes before a new one is grown
        if (band is { } c) lock (_context.World.Sync) kept = TakeReserved(c.Level, c.Range);
        if (kept == null) return null;
        _crowdGrowGate.Release();
        gated = false;
        return kept;
    }

    /// <summary>
    /// Tests: while another crowd bot holds the turn to grow, one of the band walks off; the waiting one takes it from the
    /// reserve without waiting for the turn. Gives whether the same character was taken, whether the turn was still held by
    /// the other then, and how long the waiting one waited.
    /// </summary>
    public (bool Same, bool TurnStillHeld, long WaitedMs) ReserveTakenWhileWaitingForTurn(int target, long until)
    {
        PopulationBot? bot;
        CharacterRecord? record;
        lock (_context.World.Sync) bot = ReserveEphemeral(out record);
        if (bot == null || record == null) throw new InvalidOperationException("no ephemeral character could be made");
        GrowTo(bot, record, target, new Random(bot.Seed), CancellationToken.None, new GrowTrace { Until = until });
        int level;
        lock (_context.World.Sync) level = Progress.TotalLevel(record);
        _crowdGrowGate.Wait(); // another crowd bot is growing
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var watch = Stopwatch.StartNew();
            bool gated = false;
            Task<ReservedCrowd?> waiting = Task.Run(() =>
            {
                ReservedCrowd? taken = WaitForTurn((level, 0), timeout.Token, out bool g);
                gated = g;
                return taken;
            });
            Thread.Sleep(3 * ReserveLookMilliseconds); // it waits for its turn
            lock (_context.World.Sync)
            {
                // walks off the way a demoted crowd bot does
                bot.CrowdFor = "test";
                bot.Errand = HangAroundErrand;
                _store.Bots.Add(bot);
                Resume(bot, Now);
                DiscardLeftEphemerals();
            }
            ReservedCrowd? kept = waiting.GetAwaiter().GetResult();
            long waited = watch.ElapsedMilliseconds;
            bool held = _crowdGrowGate.CurrentCount == 0 && !gated;
            return (kept != null && ReferenceEquals(kept.Bot, bot) && ReferenceEquals(kept.Record, record), held, waited);
        }
        finally
        {
            _crowdGrowGate.Release();
            lock (_context.World.Sync) Forget(bot);
        }
    }

    /// <summary>Under the world lock: a reserved crowd bot whose total level is in the band, taken out of the reserve.</summary>
    private ReservedCrowd? TakeReserved(int level, int range)
    {
        TrimReserve();
        int index = _crowdReserve.FindIndex(r => CountsForBand(r.Bot, r.Record, level, range));
        if (index < 0) return null;
        ReservedCrowd kept = _crowdReserve[index];
        _crowdReserve.RemoveAt(index);
        return kept;
    }

    private void TrimReserve()
    {
        long now = Now, keep = Math.Max(0, _settings.CrowdReserveMinutes) * 60L;
        while (_crowdReserve.Count > 0 && (_crowdReserve.Count > Math.Max(0, _settings.CrowdReserveMax) || now - _crowdReserve[0].Since > keep))
        {
            Forget(_crowdReserve[0].Bot);
            _crowdReserve.RemoveAt(0);
        }
    }

    private void Forget(PopulationBot bot)
    {
        if (_byName.TryGetValue(bot.Name, out PopulationBot? known) && ReferenceEquals(known, bot)) _byName.Remove(bot.Name);
        string key = AccountKey(bot.Account);
        _context.Accounts.RemoveAccounts(k => k.Equals(key, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// A real player added &lt;paramref name="name"/&gt; to their friend list: an ephemeral crowd bot becomes a persistent
    /// population character (saved with the others, logs in and out and progresses from here on). True when it was one.
    /// </summary>
    public bool Befriend(string name) => Bot(name) is { Ephemeral: true } && Keep(name, "befriended: stays in the world");

    /// <summary>Notes what ties a bot to a player; a crowd bot becomes a persistent character by it. True when it was one.</summary>
    public bool Keep(string name, string why)
    {
        if (Bot(name) is not { } bot) return false;
        bot.Note(why, Now);
        if (!bot.Ephemeral) return false;
        bot.Ephemeral = false;
        bot.CrowdFor = "";
        Log.Info(Tag, $"ephemeral {bot.Name} ({why}): now persistent");
        SaveStore();
        return true;
    }

    // ------------------------------------------------------------------ hooks

    /// <summary>A session entered the world (ClientSession.EnterWorldSocial): a promoted bot takes over its abstract body.</summary>
    public void OnSessionEntered(ClientSession session)
    {
        PopulationBot? bot = Bot(session.Name);
        if (bot == null) return;
        session.IsBot = true;
        bot.Tier = BotTier.Full;
        bot.TierSince = GameClock.TickCount64;
        bot.LastWatched = bot.TierSince;
        bot.Promotions++;
        if (bot.Hp < 0.999) session.SetHp(Math.Max(1, (int)Math.Round(bot.Hp * session.MaxHp)));
        if (bot.SeaHandover.Scene != 0 && _context.Data.Scenes.Exists(bot.SeaHandover.Scene))
        {
            (int scene, float x, float z) = bot.SeaHandover;
            bot.SeaHandover = default;
            session.ForceLand = false;
            session.Travel(scene);
            session.TeleportTo(x, z);
        }
        if (bot.OnEnter is { } errand)
        {
            bot.OnEnter = null;
            errand(session);
        }
    }

    /// <summary>
    /// GM / QA ("/botstall", "/colonysiege defend"): brings up to <paramref name="count"/> abstract bots chosen by
    /// <paramref name="pick"/> into the world now for an errand ("StallNow", "Guard"; PopulationBot.Errand), each arriving
    /// where <paramref name="place"/> says (scene, x, y, z by index) and kept full for <paramref name="minutes"/>;
    /// <paramref name="onEnter"/> runs on the bot's session once it is in the world (under the world lock). Offline bots
    /// are brought online. Returns the names. Call under the world lock.
    /// </summary>
    public List<string> SummonForErrand(int count, Func<PopulationBot, bool> pick, string errand, int minutes,
        Func<int, (int Scene, float X, float Y, float Z)> place, Action<PopulationBot, ClientSession>? onEnter = null, HashSet<string>? foes = null)
    {
        var names = new List<string>();
        if (Host == null) return names;
        long tick = GameClock.TickCount64, now = Now;
        var actions = new List<Action>();
        foreach (PopulationBot bot in _store.Bots.Where(b => b.Tier == BotTier.Abstract && pick(b) && Record(b) != null).Take(Math.Max(0, count)).ToList())
        {
            (int scene, float x, float y, float z) = place(names.Count);
            bot.Online = true;
            bot.SessionEnd = Math.Max(bot.SessionEnd, now + minutes * 60L + 600);
            bot.Activity = new PopulationActivity { Kind = ActivitySimulator.Settle, Scene = scene, X = x, Y = y, Z = z, ToX = x, ToZ = z };
            bot.Errand = errand;
            bot.ErrandMinutes = minutes;
            bot.Foes = foes;
            bot.KeepFullUntil = tick + minutes * 60_000L;
            PopulationBot summoned = bot;
            bot.OnEnter = onEnter == null ? null : session => onEnter(summoned, session);
            Promote(bot, now, actions, tick);
            names.Add(bot.Name);
        }
        foreach (Action action in actions) Task.Run(action);
        return names;
    }

    /// <summary>
    /// A real player invited an abstract bot (TeamDirectory.Invite found nobody online by that name): an online bot is
    /// promoted and the invitation follows once it is in the world. False when the name is no online population bot.
    /// </summary>
    public bool RequestPromotion(string name, string inviter)
    {
        PopulationBot? bot = Bot(name);
        if (bot == null || !bot.Online || Host == null) return false;
        long tick = GameClock.TickCount64;
        bot.KeepFullUntil = tick + 180_000;
        bot.PendingInviter = inviter;
        if (bot.Tier is BotTier.Full or BotTier.Promoting) return true;
        if (bot.Tier == BotTier.Demoting) return false;
        var actions = new List<Action>();
        Promote(bot, Now, actions, tick);
        foreach (Action action in actions) Task.Run(action);
        return true;
    }

    /// <summary>The scene a player is in (party bots follow with it), read under the world lock.</summary>
    public int? LocatePlayer(string name)
    {
        lock (_context.World.Sync) return _context.World.FindPlayer(name) is { InWorld: true } session ? session.Scene : null;
    }

    /// <summary>What an article sold for lately on the market (the ledger's smoothed price; 0 when nobody traded it), for
    /// full bots' answers to "how much is X" (docs/bots.md "Interactivity").</summary>
    public long MarketPrice(string item)
    {
        lock (_context.World.Sync)
            return Economy.MarketLedger.Of(_context).Items.TryGetValue(item, out Economy.MarketItemState? state) && state.Price > 0 ? (long)Math.Round(state.Price) : 0;
    }

    /// <summary>Whether the player (online) has the bot on its friend list: friends are remembered longer by full bots.</summary>
    public bool IsFriendOf(string player, string bot)
    {
        lock (_context.World.Sync) return _context.World.FindPlayer(player) is { } session && session.Character.Friends.Contains(bot);
    }

    /// <summary>Population characters online but not in a session (for /who).</summary>
    public IEnumerable<string> OnlineAbstractNames()
        => _store.Bots.Where(bot => bot.Online && bot.Tier != BotTier.Full && _context.World.FindPlayer(bot.Name) == null).Select(bot => bot.Name);

    public int OnlineCount
    {
        get { lock (_context.World.Sync) return _store.Bots.Count(bot => bot.Online && !bot.Ephemeral); }
    }

    // ------------------------------------------------------------------ persistence and reports

    private static PopulationStore Load(string path) => SaveFiles.Load<PopulationStore>(path, EmulatorSettings.Json, Tag) ?? new PopulationStore();

    /// <summary>The population as the text of its file, under the world lock (a consistent copy of this moment).</summary>
    private (long Number, string Text) PopulationText()
    {
        // auction lots listed, sold and paid by the simulation (saved here, not on each change)
        Systems070Directory.Of(_context).Flush();
        var persistent = new PopulationStore
        {
            Bots = _store.Bots.Where(b => !b.Ephemeral).ToList(),
            NextIndex = _store.NextIndex,
            // pruned: expired memories and those of bots no longer in the population are dropped
            Acquaintances = OpenVCO.Bots.Behaviours.Acquaintances.Export(name => _byName.TryGetValue(name, out PopulationBot? b) && !b.Ephemeral),
        };
        return (++_populationCaptured, JsonSerializer.Serialize(persistent, EmulatorSettings.Json));
    }

    /// <summary>Writes a text of <see cref="PopulationText"/>, never an older one over a newer.</summary>
    private void WritePopulation((long Number, string Text) text)
    {
        lock (_populationWriteGate)
        {
            if (text.Number <= _populationWritten) return;
            try
            {
                AtomicFile.WriteAllText(_path, text.Text);
                _populationWritten = text.Number;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Log.Error(Tag, $"Save failed: {exception.Message}");
            }
        }
    }

    private readonly object _populationWriteGate = new();
    private long _populationCaptured, _populationWritten;

    private void SaveStore() => WritePopulation(PopulationText());

    /// <summary>Saves the population state and the account store (the bots' characters live there).</summary>
    public void Save()
    {
        long start = Stopwatch.GetTimestamp();
        (long, string) population;
        AccountRepository.Snapshot accounts;
        // the copy of this moment under the lock; the disk afterwards, while the world goes on
        long locked;
        lock (_context.World.Sync)
        {
            locked = Stopwatch.GetTimestamp();
            using WorldHealth.Hold hold = _context.World.Health.Enter("population save");
            population = PopulationText();
            accounts = _context.Accounts.Capture();
        }
        // the wait for the lock apart from the copy under it: in the third test build the wait (another hold) was all of it
        double waited = Stopwatch.GetElapsedTime(start, locked).TotalMilliseconds, copied = Stopwatch.GetElapsedTime(locked).TotalMilliseconds;
        WritePopulation(population);
        _context.Accounts.Write(accounts);
        double took = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (took > 50) Log.Info(Tag, $"save took {took:F0} ms (waited {waited:F0} ms for the world lock, {copied:F0} ms under it, then the disk)");
    }

    public IEnumerable<string> Describe(int most = 40)
    {
        int online, full, promoting, count, ephemeral;
        lock (_context.World.Sync)
        {
            count = PersistentCount;
            online = _store.Bots.Count(b => b.Online && !b.Ephemeral);
            ephemeral = _store.Bots.Count(b => b.Ephemeral);
            full = _store.Bots.Count(b => b.Tier == BotTier.Full);
            promoting = _store.Bots.Count(b => b.Tier == BotTier.Promoting);
        }
        string warm = IsWarm ? "" : $" (warming up {WarmCount}/{_settings.Size})";
        string cap = _settings.MaxOnline > 0 ? $" (cap {_settings.MaxOnline})" : "";
        yield return $"population {count}{warm}: {online} online{cap} ({full} full, {promoting} promoting), {ephemeral} ephemeral crowd; {Health.Describe()}";
        lock (_context.World.Sync)
        {
            foreach (PopulationBot bot in _store.Bots.OrderByDescending(b => b.Tier).ThenByDescending(b => b.Online).Take(most))
            {
                CharacterRecord? record = Record(bot);
                int level = record != null ? Progress.TotalLevel(record) : 0;
                string doing = bot.Activity is { } a ? $"{a.Kind} in {a.Scene}" : "-";
                yield return $"{bot.Name,-16} {bot.Persona,-10} {bot.Tier,-9} {(bot.Online ? "online " : "offline")} lv {level,4} silver {record?.Money ?? 0,9} {doing}; kills {bot.Kills} quests {bot.QuestsDone} voyages {bot.Voyages} profit {bot.TradeProfit}";
            }
        }
        if (Host != null) foreach (string line in Host.Describe()) yield return line;
    }

    public async ValueTask DisposeAsync()
    {
        _stopping.Cancel();
        try
        {
            await WarmUp.ConfigureAwait(false);
            await Task.WhenAll(_loops).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        if (Host != null) await Host.DisposeAsync().ConfigureAwait(false);
        else if (_hostLoading != null && await _hostLoading.ConfigureAwait(false) is { } late) await late.DisposeAsync().ConfigureAwait(false);
        foreach (PopulationBot bot in _store.Bots.Where(b => b.Tier != BotTier.Abstract)) bot.Tier = BotTier.Abstract;
        lock (_context.World.Sync) DiscardLeftEphemerals();
        Save();
        _context.Accounts.MinSaveInterval = TimeSpan.Zero;
        _context.Accounts.Synchronize = _synchronizeBefore;
        Instances.Remove(_context);
        _stopping.Dispose();
    }
}
