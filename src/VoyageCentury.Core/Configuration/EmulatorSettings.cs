using System.Text.Json;
using System.Text.Json.Serialization;
using OpenVCO.Protocol;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Configuration;

/// <summary>Console and log file output (docs/hosting-and-bots.md "Log file").</summary>
public sealed class LoggingSettings
{
    public LogLevel ConsoleLevel { get; set; } = LogLevel.Info;
    public bool PacketsToConsole { get; set; }

    /// <summary>The log file (relative to the server folder unless absolute). Empty, null or "NUL" = no file.</summary>
    public string? File { get; set; } = "logs\\emulator.log";

    /// <summary>Lines below this level are not written to the file (Debug adds the bots' and systems' detail lines).</summary>
    public LogLevel FileLevel { get; set; } = LogLevel.Info;

    /// <summary>Packet hex dumps in the file (troubleshooting only: they are most of the volume).</summary>
    public bool PacketsToFile { get; set; }

    /// <summary>At this size the file is renamed to "&lt;File&gt;.1" (one old file kept) and a new one started. 0 = no limit.</summary>
    public int MaxFileMB { get; set; } = 50;

    /// <summary>Older switch from when the file was opt-in: false still turns the file off; leave it out otherwise.</summary>
    public bool? FileEnabled { get; set; }

    /// <summary>Whether a log file is wanted at all.</summary>
    [JsonIgnore]
    public bool FileOn => FileEnabled != false && !LogFile.IsNullDevice(File);
}

/// <summary>
/// Who may use the GM / QA chat commands (/money, /go, /skill, ...; the list is CommandRouter.PlayerSlashCommands'
/// complement, docs/gm-commands.md). Nobody by default; the server console stays available to whoever runs the server.
/// </summary>
public sealed class AdminSettings
{
    /// <summary>Login names (case-insensitive) allowed to use GM commands.</summary>
    public List<string> Accounts { get; set; } = [];

    /// <summary>Every account is a GM: for a private single-player or test server only.</summary>
    public bool AllAccountsAreAdmins { get; set; }

    public bool IsAdmin(string? account)
        => AllAccountsAreAdmins || (!string.IsNullOrEmpty(account) && Accounts.Any(a => string.Equals(a?.Trim(), account, StringComparison.OrdinalIgnoreCase)));

    /// <summary>GM rights of a session: an Admin account, or, with local cheats on, a player (not a bot) connected from this
    /// machine.</summary>
    public bool IsAdmin(string? account, bool localPlayer) => IsAdmin(account) || (localPlayer && LocalCheatsOn);

    /// <summary>Local cheats (docs/gm-commands.md "Local game"): GM commands for the players connected from this machine
    /// (loopback), whatever their account. Set by the command line only (--local-cheats), never by the config file, so a
    /// server other people join is not switched on by accident; the client never sends it.</summary>
    [JsonIgnore]
    public bool LocalCheats { get; set; }

    /// <summary>A JSON file whose top-level "EnableCheats" switches local cheats on and off while the server runs (the OpenVCO
    /// client's openvco.json: Options, GAME FUNCTIONS, "Enable cheats (local game only)"); --local-cheats-file. Read again when
    /// it changes; missing or unreadable = off.</summary>
    [JsonIgnore]
    public string? LocalCheatsFile { get; set; }

    /// <summary>Whether local cheats are on now (<see cref="LocalCheats"/> or the switch in <see cref="LocalCheatsFile"/>).</summary>
    [JsonIgnore]
    public bool LocalCheatsOn => LocalCheats || ReadCheatSwitch();

    private readonly object _switchGate = new();
    private string? _switchPath;
    private DateTime _switchStamp;
    private long _switchLength = -1;
    private bool _switchValue;

    private bool ReadCheatSwitch()
    {
        string? path = LocalCheatsFile;
        if (string.IsNullOrWhiteSpace(path)) return false;
        lock (_switchGate)
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) return _switchValue = false;
                if (path == _switchPath && info.LastWriteTimeUtc == _switchStamp && info.Length == _switchLength) return _switchValue;
                _switchPath = path;
                _switchStamp = info.LastWriteTimeUtc;
                _switchLength = info.Length;
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var document = JsonDocument.Parse(stream, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                _switchValue = document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty("EnableCheats", out JsonElement value) && value.ValueKind == JsonValueKind.True;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                // half-written by the client: read it again on the next command
                _switchLength = -1;
                _switchValue = false;
            }
            return _switchValue;
        }
    }

    /// <summary>The start-up line about who may use GM commands.</summary>
    public string Describe()
    {
        string accounts = AllAccountsAreAdmins ? "every account (Admin.AllAccountsAreAdmins)"
            : Accounts.Count > 0 ? string.Join(", ", Accounts)
            : "no account (Admin.Accounts is empty)";
        string local = LocalCheats ? "; local cheats on: players on this machine (--local-cheats)"
            : !string.IsNullOrWhiteSpace(LocalCheatsFile) ? $"; local cheats {(LocalCheatsOn ? "on" : "off")} for players on this machine, following EnableCheats in {LocalCheatsFile}"
            : "";
        return "GM commands: " + accounts + local;
    }
}

public sealed class WorldSettings
{
    public int StartScene { get; set; } = 1001001;
    public float StartX { get; set; } = -87.65f;
    public float StartY { get; set; } = 13.81f;
    public float StartZ { get; set; } = 116.74f;
    public float RunSpeed { get; set; } = 4.0f;
    public float ShipSpeed { get; set; } = 14.0f;
    public int ShipModel { get; set; } = 2011001;
    public int StartMoney { get; set; } = 1000;
    /// <summary>Respawn of land monsters without their own generated RespawnSeconds (hand-made or older data).</summary>
    public int RespawnSeconds { get; set; } = 30;
    public int Hour { get; set; } = 12;
    public int Weather { get; set; } = 3;
    /// <summary>Reference duration for a high-seas expedition; crew size and discovery grade affect the wait.</summary>
    public int SeaExpeditionBaseSeconds { get; set; } = 120;

    /// <summary>Land collision: moves are validated against the scene's walk patch (the water mesh at sea) and routed
    /// around land (see ClientSession.Navigation). Off only for debugging.</summary>
    public bool Collision { get; set; } = true;

    /// <summary>Merchants sell the profession outfits, and smiths more weapons, for silver, and the population buys them too (docs/outfit-vendors.md). Off, as
    /// in 2007, unless this, --outfit-vendors or the launcher's switch (openvco.json "OutfitVendors", <see cref="EmulatorSettings.FileSwitch"/>)
    /// says otherwise; read once at the start.</summary>
    public bool OutfitVendors { get; set; }

    /// <summary>Ships sail manoeuvres: the bow swings at the ship's rate of turn, she moves along her bow (arcs between the
    /// legs of a route), gathers and loses way (ShipManeuver, docs/protocol.md "Ship movement"). Off: straight legs.</summary>
    public bool ShipManoeuvres { get; set; } = true;

    /// <summary>Seconds a ship takes from rest to (95% of) full speed: speed approaches the ordered speed exponentially
    /// (per-axis inertia, docs/sea-and-sky.md "Ship inertia").</summary>
    public float ShipAccelerationSeconds { get; set; } = 4f;

    /// <summary>Seconds a ship's way takes to die away (to 5%) with the sails let fly; the braking distance is speed x this / 3.</summary>
    public float ShipDecelerationSeconds { get; set; } = 3f;

    /// <summary>Seconds the bow takes to reach (95% of) the rate of turn once the helm is put over.</summary>
    public float ShipTurnAccelerationSeconds { get; set; } = 1.2f;

    /// <summary>Seconds the bow's swing takes to die away once the helm is centred.</summary>
    public float ShipTurnDecelerationSeconds { get; set; } = 0.9f;

    /// <summary>How many times faster a captain's bow swings at walking pace beside land, outside a fight (1 = not): a gate
    /// behind a starter ship took 40 s (Codex, 2026-12-29, "feels long this close to port").</summary>
    public float ShipHarbourTurn { get; set; } = 2f;

    /// <summary>Cannon balls fly a ballistic arc that land stops: a broadside whose arc meets the collision mesh of the
    /// scene's visible geometry (islands, piers, forts) is not fired (SeaWorld.CannonPathClear).</summary>
    public bool CannonLineOfSight { get; set; } = true;

    /// <summary>A ripe plant whose planter stays away goes after so many days of running server (0 = never): abandoned plants
    /// would take the fields of a shared server for ever. A server that is off does not count (FarmDirectory.Save.cs).</summary>
    public float AbandonedCropDays { get; set; } = 7f;

    /// <summary>High-seas display speed as a percentage of normal cruise speed for all ships. Keeps the original config key.</summary>
    public float WorldMapPlayerSpeedPercent { get; set; } = WorldMapSpeed.DefaultCruisePercent;

    /// <summary>A second folder with rooms of our own beside data/game/rooms, for trying one out (docs/models.md section 11); empty = none.</summary>
    public string RoomsFolder { get; set; } = "";

    /// <summary>Another folder than data/game/overland, for tests; empty = that one.</summary>
    public string OverlandFolder { get; set; } = "";

    /// <summary>Offers countries whose encounters are not complete yet: for building and trying only.</summary>
    public bool OverlandUnfinished { get; set; }

    public float WorldMapCoordinateSpeed(float cruiseSpeed)
        => WorldMapSpeed.ToCoordinateSpeed(cruiseSpeed * MathF.Max(1f, WorldMapPlayerSpeedPercent) / 100f);
}

/// <summary>
/// The optional local-model voice for bot chat (docs/bots.md "Local model option"). OFF by default. Only an OpenAI-compatible
/// chat endpoint on this machine is accepted (localhost, 127.0.0.1, ::1); anything else is refused at start with a log line.
/// </summary>
public sealed class LocalModelSettings
{
    public bool Enabled { get; set; }
    /// <summary>OpenAI-compatible chat completions URL (Ollama: http://127.0.0.1:11434/v1/chat/completions; LM Studio: port 1234).</summary>
    public string Endpoint { get; set; } = "http://127.0.0.1:11434/v1/chat/completions";
    /// <summary>Model name as the local server knows it (e.g. "llama3.2:3b").</summary>
    public string Model { get; set; } = "";
    /// <summary>How long a bot waits for the model before it says its template line.</summary>
    public int TimeoutMs { get; set; } = 2500;
    public int MaxTokens { get; set; } = 40;
    public double Temperature { get; set; } = 0.8;
    /// <summary>Requests in flight at once; a bot that finds them all busy says its template line.</summary>
    public int MaxConcurrent { get; set; } = 2;
}

public sealed class BotSettings
{
    /// <summary>Optional local-model voice for full bots' chat (off by default).</summary>
    public LocalModelSettings LocalModel { get; set; } = new();

    /// <summary>Server-side BotDirector bots (raw-packet bots inside the server process).</summary>
    public bool Enabled { get; set; }
    public int Count { get; set; } = 3;

    /// <summary>
    /// Headless-client bots (OpenVCO.Bots): an account whose name starts with <see cref="AccountPrefix"/> gets a ready
    /// character on its first login, so bots need no manual registration or character creation.
    /// </summary>
    public bool AutoProvision { get; set; } = true;
    public string AccountPrefix { get; set; } = "ovbot";

    /// <summary>
    /// Optional character names for provisioned bot accounts (account name -> character name, e.g. "ovbot01": "Marco").
    /// Accounts without an entry get a character named after the account. The playerbot host fills this from its personas.
    /// </summary>
    public Dictionary<string, string> CharacterNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Headless-client playerbots (OpenVCO.Bots personas) that the console host runs in-process over loopback
/// (VoyageCentury.Server, option --playerbots N). Independent of the BotDirector (<see cref="BotSettings.Enabled"/>).
/// </summary>
public sealed class PlayerBotSettings
{
    /// <summary>Number of playerbots (0 = none). Accounts are Bots.AccountPrefix + FirstIndex.., auto-provisioned.</summary>
    public int Count { get; set; }

    /// <summary>Persona keys used in turn (grinder, trader, crafter, gatherer, socialite, pirate, adventurer); empty = all.</summary>
    public List<string> Personas { get; set; } = [];

    public int FirstIndex { get; set; } = 1;

    /// <summary>Use the client install's walk patches and PATH grids for land navigation.</summary>
    public bool Navigation { get; set; } = true;

    /// <summary>Delay between bot logins in milliseconds.</summary>
    public int StaggerMilliseconds { get; set; } = 400;

    /// <summary>Write the bots' decisions to the log at Info (otherwise Debug).</summary>
    public bool Verbose { get; set; }

    /// <summary>Lets pirate-persona bots attack player ships at sea where the PK rules allow (off by default).</summary>
    public bool AttackPlayers { get; set; }
}

/// <summary>Character packs (alternative player models the OpenVCO client loads from separate downloads, docs/models.md section 9).</summary>
public sealed class CharacterModelSettings
{
    /// <summary>Pack ids female bots may wear (the ids of the packs' model.json). The server ships no pack, so the default is
    /// empty: bots keep the native look.</summary>
    public List<string> Bots { get; set; } = [];

    /// <summary>Share of new female bots that wear one of &lt;see cref="Bots"/&gt; (0..1); the rest keep the native look.</summary>
    public double BotShare { get; set; } = 0.5;

    /// <summary>Optional local roster policy, 0 to 100. Spread this percentage of female bots evenly
    /// over the native look and every enabled female pack. Null preserves normal random creation and BotShare.</summary>
    public int? BalancedFemalePercent { get; set; }
}

public sealed class EmulatorSettings
{
    public string ServerName { get; set; } = "Localhost";
    public string BindAddress { get; set; } = "127.0.0.1";
    public string PublicAddress { get; set; } = "127.0.0.1";
    public int ListPort { get; set; } = 3000;
    public int GamePort { get; set; } = 3001;
    public string ClientPath { get; set; } = "..\\voyage";

    /// <summary>
    /// Original client build the content is served for: "0.70" (Sept 2009, primary target) or "1.21" (2007 beta).
    /// Empty or "auto" = detected from <see cref="ClientPath"/> (OpenVCO.Formats.ClientVersion), else 0.70. Selects
    /// data/game/generated (0.70) or data/game/generated-121 (1.21).
    /// </summary>
    public string ClientVersion { get; set; } = "auto";

    /// <summary>
    /// Accept the Bounty Bay Online 1.9 client (Snail's commercial continuation, same engine) as a reference renderer:
    /// its 0x16 login is routed like 0x00 and the session is marked &lt;see cref="ProtocolVersion.Bbo19"/&gt;. Off by default;
    /// see docs/bbo-1.9.md for how far it gets and how to run it without it reaching Snail's servers.
    /// </summary>
    public bool AcceptBbo19 { get; set; }

    /// <summary>The configured or detected client version ("0.70" or "1.21").</summary>
    [JsonIgnore]
    public string EffectiveClientVersion =>
        OpenVCO.Formats.ClientVersion.Parse(ClientVersion)
        ?? OpenVCO.Formats.ClientVersion.Detect(Root.Length > 0 ? Path.GetFullPath(Path.Combine(Root, ClientPath)) : ClientPath)
        ?? OpenVCO.Formats.ClientVersion.Default;

    public LoggingSettings Logging { get; set; } = new();
    /// <summary>GM command rights (docs/gm-commands.md).</summary>
    public AdminSettings Admin { get; set; } = new();
    public WorldSettings World { get; set; } = new();
    public BotSettings Bots { get; set; } = new();
    public PlayerBotSettings PlayerBots { get; set; } = new();
    public SeaCombatSettings SeaCombat { get; set; } = new();
    /// <summary>The living population of persistent bot characters (docs/bots.md "Population").</summary>
    public VoyageCentury.Core.Population.PopulationSettings Population { get; set; } = new();
    /// <summary>Character packs bots may wear (docs/models.md section 9).</summary>
    public CharacterModelSettings CharacterModels { get; set; } = new();

    /// <summary>Account store (relative to <see cref="Root"/> unless absolute).</summary>
    public string AccountsFile { get; set; } = "data\\accounts.json";

    /// <summary>Old tools/characters.json imported into the first account that logs in.</summary>
    public string LegacyCharactersFile { get; set; } = "..\\tools\\characters.json";

    public string GuildsFile { get; set; } = "data\\guilds.json";

    [JsonIgnore]
    public string Root { get; set; } = "";

    [JsonIgnore]
    public string ResourcePath => Path.GetFullPath(Path.Combine(Root, ClientPath, "resource"));

    public string Resolve(string relative) => Path.GetFullPath(Path.Combine(Root, relative));

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>An account of the bots: named with Bots.AccountPrefix or the population's own prefix.</summary>
    public bool IsBotAccount(string account)
        => new[] { Bots.AccountPrefix, Population.AccountPrefix }.Any(prefix => prefix.Length > 0 && account.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>A top-level switch of a JSON file that another program writes (the client's openvco.json). Missing or unreadable = off.
    /// Nothing else of the file is kept.</summary>
    public static bool FileSwitch(string path, string key)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var document = JsonDocument.Parse(stream, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.True;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    public static EmulatorSettings Load() => Load(null, null);

    /// <summary>
    /// Loads settings. root: folder holding config/ and data/ (default: searched upwards from the working and program
    /// folders). configPath: JSON file (default: VCO_CONFIG, else root/config/emulator.json). VCO_CLIENT_PATH overrides ClientPath.
    /// </summary>
    public static EmulatorSettings Load(string? root, string? configPath)
    {
        root ??= FindRoot();
        string path = configPath ?? Environment.GetEnvironmentVariable("VCO_CONFIG") ?? Path.Combine(root, "config", "emulator.json");
        EmulatorSettings settings = File.Exists(path)
            ? JsonSerializer.Deserialize<EmulatorSettings>(File.ReadAllText(path), Json) ?? new EmulatorSettings()
            : new EmulatorSettings();
        settings.Root = root;
        string? clientPath = Environment.GetEnvironmentVariable("VCO_CLIENT_PATH");
        if (!string.IsNullOrWhiteSpace(clientPath)) settings.ClientPath = clientPath;
        return settings;
    }

    private static string FindRoot()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (DirectoryInfo? dir = new(start); dir != null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "config", "emulator.json")))
                    return dir.FullName;
            }
        }
        return Directory.GetCurrentDirectory();
    }
}

/// <summary>NPC sea combat switches (tuning lives in data/game/seacombat.json; docs/sea-combat.md).</summary>
public sealed class SeaCombatSettings
{
    /// <summary>NPC ships with an "Ai" sail: patrol, hunt, chase, manoeuvre, ram, board, flee, return home.</summary>
    public bool Ai { get; set; } = true;

    /// <summary>Random pirate encounters on the high seas and in offshore scenes.</summary>
    public bool Encounters { get; set; } = true;

    /// <summary>Sea instances (pirate waters with fleets, elites and a boss).</summary>
    public bool Instances { get; set; } = true;

    /// <summary>Captains below an instance's Sea Battle level are turned back at its edge.</summary>
    public bool EnforceInstanceLevels { get; set; } = true;

    /// <summary>Sea Battlefields as instanced sea areas (seacombat.json Battlefields, SeaWorld.Battlefields).</summary>
    public bool Battlefields { get; set; } = true;

    /// <summary>Structured "SeaEvent" script lines (docs/protocol.md section 10) next to the English text lines, so a client
    /// need not parse the text. The beta is assumed to drop script verbs it does not know (not verified by RE): switch off
    /// if an original client misbehaves.</summary>
    public bool Events { get; set; } = true;
}
