using System.Net;
using VoyageCentury.Core.Commands;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Network;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using VoyageCentury.Core.Sessions.Handlers;

namespace VoyageCentury.Core.Hosting;

public sealed class EmbeddedServerOptions
{
    /// <summary>Apply settings.Logging (console level, packet echo, log file). Off when the host owns logging.</summary>
    public bool ConfigureLogging { get; set; } = true;

    /// <summary>Start the BotDirector when settings.Bots.Enabled.</summary>
    public bool StartBots { get; set; } = true;

    /// <summary>Start the living population when settings.Population.Enabled (docs/bots.md).</summary>
    public bool StartPopulation { get; set; } = true;

    /// <summary>
    /// Report Ready before the population exists and load / catch up / create it in the background (bots appear over time,
    /// progress logged as "Population warming up n/N"). The console server sets it; tests that need every bot at once keep
    /// the synchronous start.
    /// </summary>
    public bool PopulationInBackground { get; set; }

    /// <summary>
    /// Refuse to start when the client install gives no scene files (a wrong ClientPath / VCO_CLIENT_PATH): such a world has
    /// no scene travel and no quest could be checked. On by default; a host that knowingly runs without the client turns it off.
    /// </summary>
    public bool RequireClientScenes { get; set; } = true;
}

/// <summary>
/// The whole emulator (list server, game server, world clock, server-side bots) as a library object, so a host can run it
/// in-process: the console exe, tests, tools, or a .NET 9 game host. Set ListPort/GamePort to 0 for ephemeral ports; the
/// bound ports are written back to <see cref="Settings"/> and exposed as <see cref="ListPort"/> / <see cref="GamePort"/>.
/// </summary>
public sealed class EmbeddedServer : IAsyncDisposable
{
    private const string Tag = "Server";

    private readonly CancellationTokenSource _stopping;
    private readonly Task _completion;
    private int _stopped;

    private EmbeddedServer(EmulatorSettings settings, ServerContext context, CommandRouter commands, BotDirector bots,
        GameServer list, GameServer game, CancellationTokenSource stopping, Task completion)
    {
        Settings = settings;
        Context = context;
        Commands = commands;
        Bots = bots;
        _stopping = stopping;
        _completion = completion;
        ListPort = list.Port;
        GamePort = game.Port;
    }

    public EmulatorSettings Settings { get; }

    public ServerContext Context { get; }

    public CommandRouter Commands { get; }

    public BotDirector Bots { get; }

    /// <summary>The living population (null when settings.Population.Enabled is off).</summary>
    public VoyageCentury.Core.Population.BotPopulation? Population { get; private set; }

    public int ListPort { get; }

    public int GamePort { get; }

    /// <summary>Cancelled when the server is asked to stop.</summary>
    public CancellationToken Stopping => _stopping.Token;

    /// <summary>Completes when both listeners have stopped.</summary>
    public Task Completion => _completion;

    public int OnlineCount
    {
        get { lock (Context.World.Sync) return Context.World.Sessions.Count; }
    }

    public static MessageRouter CreateListRouter()
        => new MessageRouter()
            .Add(new ServerListHandler())
            .Add(new SilentHandler(ClientMsg.Hello))
            .Add(new SilentHandler(ClientMsg.BboListHello));

    public static MessageRouter CreateGameRouter(CommandRouter commands)
        => new MessageRouter()
            .Add(new LoginHandshakeHandler())
            .Add(new SilentHandler(ClientMsg.Hello))
            .Add(new SceneLoadedHandler())
            .Add(new LoginHandler())
            .Add(new LoginHandler(ClientMsg.BboLogin))
            .Add(new CreateInfoHandler())
            .Add(new CreateCharacterHandler())
            .Add(new DeleteCharacterHandler())
            .Add(new LeaveCharacterScreenHandler())
            .Add(new EnterWorldHandler())
            .Add(new MoveHandler())
            .Add(new InteractHandler())
            .Add(new DialogueOptionHandler())
            .Add(new TextCommandHandler(ClientMsg.TextCommand, 0x02, commands))
            .Add(new TextCommandHandler(ClientMsg.HashedCommand, 0x1e, commands, alwaysCommand: true))
            .Add(new ServiceChatHandler())
            .Add(new SilentHandler(ClientMsg.Unknown0A));

    /// <summary>Starts the emulator with settings loaded from config (see <see cref="EmulatorSettings.Load(string?, string?)"/>).</summary>
    public static Task<EmbeddedServer> StartAsync(CancellationToken cancellationToken = default)
        => StartAsync(EmulatorSettings.Load(), cancellationToken);

    /// <summary>
    /// Loads game data, binds both ports and starts serving. Throws <see cref="System.Net.Sockets.SocketException"/> when a
    /// port is taken. Cancelling <paramref name="cancellationToken"/> stops the server (same as <see cref="StopAsync"/>).
    /// </summary>
    public static Task<EmbeddedServer> StartAsync(EmulatorSettings settings, CancellationToken cancellationToken = default,
        EmbeddedServerOptions? options = null)
    {
        options ??= new EmbeddedServerOptions();
        cancellationToken.ThrowIfCancellationRequested();
        // numbers in sentences read 100,000 on every machine, as the client writes them: not 100.000 or 100 000 after the Windows region
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        if (options.ConfigureLogging)
        {
            Log.ConsoleLevel = settings.Logging.ConsoleLevel;
            Log.PacketsToConsole |= settings.Logging.PacketsToConsole;
            Log.FileLevel = settings.Logging.FileLevel;
            Log.PacketsToFile = settings.Logging.PacketsToFile;
            Log.MaxFileBytes = Math.Max(0, settings.Logging.MaxFileMB) * 1024L * 1024L;
            Log.Open(settings.Logging.FileOn ? settings.Resolve(settings.Logging.File!) : null);
        }

        Log.Info(Tag, "Voyage Century Online server emulator, version " + ServerVersion.Text);
        Log.Info(Tag, $"Root {settings.Root}");
        Log.Info(Tag, Log.FilePath != null
            ? $"Log file {Log.FilePath} (level {Log.FileLevel}{(Log.PacketsToFile ? ", packets" : "")}, {(Log.MaxFileBytes > 0 ? $"rotated at {Log.MaxFileBytes / (1024 * 1024)} MB" : "no size limit")})"
            : "No log file");
        Log.Info(Tag, settings.Admin.Describe());

        // every save file before anything else: one that is held stops the start instead of counting as empty
        SaveFiles.Prepare(settings, cancellationToken);

        if (!Directory.Exists(settings.ResourcePath))
            Log.Warn(Tag, $"Client files not found at {settings.ResourcePath}: scene travel and emotes are limited. Set ClientPath in config\\emulator.json.");

        GameData data = GameData.Load(settings);
        ItemCatalog.Pictures = data.PhotoOf;
        if (data.Scenes.SceneCount == 0 && options.RequireClientScenes)
        {
            string message = $"No scene files were found under {Path.Combine(settings.ResourcePath, "ini", "scenes")}. " +
                             "The client path is wrong: set ClientPath in config\\emulator.json (or --client-path) to the 0.70 \"voyage\" folder.";
            Log.Error(Tag, message);
            throw new InvalidOperationException(message);
        }
        var accounts = new AccountRepository(new JsonAccountBackend(
            settings.Resolve(settings.AccountsFile),
            settings.Resolve(settings.LegacyCharactersFile)));
        accounts.ImproveMadePieces(settings.IsBotAccount, RecipeBook.For(settings), data.Rules.Economy.FineWork.Least);
        accounts.MarkOwnedFullPrice(settings.IsBotAccount);
        accounts.SettleDrawings(settings.IsBotAccount, data.Rules.Economy.SilverCap,
            (character, craft) => data.Creation.Skills.IndexOf(craft) is >= 0 and var id ? character.Skills.FirstOrDefault(skill => skill.Id == id)?.Level ?? 0 : character.LearnedSkills.GetValueOrDefault(craft),
            RecipeBook.For(settings));
        var context = new ServerContext(settings, data, accounts);
        // counts the log lines written under the world lock for the health line (the last server started counts)
        Log.UnderWorldLock = () => Monitor.IsEntered(context.World.Sync);
        accounts.Synchronize = write =>
        {
            lock (context.World.Sync)
            {
                using Sessions.WorldHealth.Hold hold = context.World.Health.Enter("account save");
                write();
            }
        };
        // Its own steps for old lots (OwnedFullPrice, DrawingRefund), before anybody can log in; under the lock the saves wait for,
        // so that no other thread writes halfway through them.
        lock (context.World.Sync) Systems070Directory.Of(context);
        CommandRouter commands = CommandRouter.CreateDefault();

        Log.Info(Tag, $"{PropertyTable.Definitions.Count} properties, {data.Npcs.Count} NPCs, {data.Monsters.Count} monsters, " +
                      $"{data.Scenes.SeaSceneCount} sea scenes, {data.Actions.Count} actions, {accounts.AccountCount} account(s)");

        MessageRouter listRouter = CreateListRouter();
        MessageRouter gameRouter = CreateGameRouter(commands);

        IPAddress bind = IPAddress.Parse(settings.BindAddress);
        var list = new GameServer("List", new IPEndPoint(bind, settings.ListPort),
            (connection, token) => new ClientSession(connection, context).RunAsync(listRouter, token));
        var game = new GameServer("Game", new IPEndPoint(bind, settings.GamePort),
            (connection, token) => new ClientSession(connection, context).RunAsync(gameRouter, token));
        list.Start();
        game.Start();
        settings.GamePort = game.Port;
        settings.ListPort = list.Port;

        var stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task completion = Task.WhenAll(list.RunAsync(stopping.Token), game.RunAsync(stopping.Token));
        var bots = new BotDirector(context);
        if (options.StartBots && settings.Bots.Enabled) bots.SetCount(settings.Bots.Count, stopping.Token);
        context.World.StartTicking(stopping.Token);
        var server = new EmbeddedServer(settings, context, commands, bots, list, game, stopping, completion);
        if (options.StartPopulation && settings.Population.Enabled)
            server.Population = VoyageCentury.Core.Population.BotPopulation.Start(context, list.Port, game.Port,
                warmUpInBackground: options.PopulationInBackground);
        Log.Info(Tag, $"Ready list={list.Port} game={game.Port}");
        return Task.FromResult(server);
    }

    /// <summary>Stops listening, stops bots and the world clock, and saves accounts.</summary>
    public async Task StopAsync()
    {
        if (Interlocked.Exchange(ref _stopped, 1) == 1)
        {
            await _completion.ConfigureAwait(false);
            return;
        }
        // The world goes to the disk before anything is tidied up: ending the bots' clients can take seconds, and a host
        // that loses patience in them must not cost a minute of play. The save at the end adds what changes meanwhile.
        if (Population != null)
        {
            Population.Save();
            Log.Info(Tag, "World saved; stopping.");
        }
        if (Population != null) await Population.DisposeAsync().ConfigureAwait(false);
        _stopping.Cancel();
        try
        {
            await _completion.ConfigureAwait(false);
        }
        finally
        {
            lock (Context.World.Sync)
            {
                FarmDirectory.Of(Context).Touch();
                // the ground and the market are written with the characters: due first, then the last write
                GroundDirectory.Of(Context).Flush();
                Economy.MarketLedger.Of(Context).TouchIfDirty();
                if (!Context.Accounts.FlushLast())
                    Log.Error(Tag, "The last save before the stop failed: what changed since the last good save is not on the disk (the reason is above).");
            }
            if (!AtomicFile.Settle(TimeSpan.FromSeconds(2)))
                Log.Warn(Tag, "A save file is held by another program. Its new version lies beside it and is read at the next start.");
            Log.Info(Tag, "Stopped.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _stopping.Dispose();
    }
}
