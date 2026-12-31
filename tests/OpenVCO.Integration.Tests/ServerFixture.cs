using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Logging;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Locates the repository and the original client install: VCO_CLIENT_PATH, else beside the
/// repository "Voyage Century Online 0.70/voyage" (the target the tests are written for), "Voyage Century Online/voyage"
/// (beta 1.21: about 30 tests of 0.70 content fail against it) or "voyage".</summary>
public static class TestEnvironment
{
    public static readonly string RepositoryRoot = FindRoot();

    public static readonly string? ClientPath = FindClient();

    /// <summary>The ContentGen set the server uses for this client: data/game/generated (0.70) or generated-121 (beta 1.21).</summary>
    public static string GeneratedFolder
    {
        get
        {
            string data = Path.Combine(RepositoryRoot, "data", "game");
            string folder = Path.Combine(data, OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(ClientPath)));
            folder = Directory.Exists(folder) ? folder : Path.Combine(data, "generated");
            if (!Directory.Exists(folder))
                throw new InvalidOperationException("data/game/generated is missing: it is built from your own Voyage Century Online 0.70 "
                    + "install and is not in git. Run tools/build-content.ps1 -ClientPath <voyage folder> (or tools/build-content.sh) first.");
            return folder;
        }
    }

    private static string FindRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "VoyageCentury.sln"))) return dir.FullName;
        }
        throw new InvalidOperationException("repository root (VoyageCentury.sln) not found");
    }

    private static string? FindClient()
    {
        string parent = Path.GetDirectoryName(RepositoryRoot)!;
        string?[] candidates =
        [
            Environment.GetEnvironmentVariable("VCO_CLIENT_PATH"),
            Path.Combine(parent, "Voyage Century Online 0.70", "voyage"),
            Path.Combine(parent, "Voyage Century Online", "voyage"),
            Path.Combine(parent, "voyage"),
        ];
        return candidates.FirstOrDefault(path => !string.IsNullOrEmpty(path) && Directory.Exists(Path.Combine(path, "resource")));
    }
}

/// <summary>A test that needs the original client install; skipped when it is absent.</summary>
public sealed class ClientInstallFactAttribute : FactAttribute
{
    public ClientInstallFactAttribute()
    {
        if (TestEnvironment.ClientPath == null)
            Skip = "Original client install not found (set VCO_CLIENT_PATH to the folder that holds resource/)";
    }
}

/// <summary>One embedded emulator on ephemeral ports with throwaway account/guild/log files.</summary>
public sealed class ServerFixture : IAsyncLifetime
{
    public EmbeddedServer? Server { get; private set; }

    public string WorkDirectory { get; } = TestFolders.New("it");

    public string LogFile => Path.Combine(WorkDirectory, "emulator.log");

    public async Task InitializeAsync()
    {
        if (TestEnvironment.ClientPath == null) return;
        Directory.CreateDirectory(WorkDirectory);
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath;
        settings.BindAddress = "127.0.0.1";
        settings.PublicAddress = "127.0.0.1";
        settings.ListPort = 0;
        settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.Bots.AutoProvision = true;
        // Random pirate encounters would pull test ships into battles at random; SeaCombatTests switch them on themselves.
        settings.SeaCombat.Encounters = false;
        settings.World.SeaExpeditionBaseSeconds = 8;
        settings.AccountsFile = Path.Combine(WorkDirectory, "accounts.json");
        settings.GuildsFile = Path.Combine(WorkDirectory, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(WorkDirectory, "no-legacy-characters.json");
        // Protocol tests inspect the packet trace: everything, no rotation.
        settings.Logging.File = LogFile;
        settings.Logging.FileLevel = LogLevel.Debug;
        settings.Logging.PacketsToFile = true;
        settings.Logging.MaxFileMB = 0;
        // The tests drive the server through the GM / QA commands (/money, /go, /skill, ...).
        settings.Admin.AllAccountsAreAdmins = true;
        settings.Logging.ConsoleLevel = LogLevel.Warn;
        // Arena matches of the older tests are single rounds without the Honor Arena's 60 s preparation; the 0.70 research
        // tests (Research070Tests) switch both on themselves.
        VoyageCentury.Core.Sessions.ArenaDirectory.PrepSeconds = 0;
        VoyageCentury.Core.Sessions.ArenaDirectory.SoloRounds = 1;
        Server = await EmbeddedServer.StartAsync(settings);
        TestFolders.SharedLog = LogFile;
    }

    public async Task DisposeAsync()
    {
        if (Server != null) await Server.DisposeAsync();
    }
}
