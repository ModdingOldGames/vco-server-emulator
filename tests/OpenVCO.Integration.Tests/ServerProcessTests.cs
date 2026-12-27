using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Client.Hosting;
using VoyageCentury.Core.Hosting;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The spawn-the-exe hosting path (what Unity's Mono runtime uses): start the built server, join with a client, stop it.</summary>
public sealed class ServerProcessTests
{
    private readonly ITestOutputHelper _output;

    public ServerProcessTests(ITestOutputHelper output) => _output = output;

#if DEBUG
    private const string Configuration = "Debug";
#else
    private const string Configuration = "Release";
#endif

    /// <summary>The server built with these tests (a build-only project reference), not whichever build happens to lie around.</summary>
    internal static readonly string ServerDll = Path.Combine(TestEnvironment.RepositoryRoot, "src", "VoyageCentury.Server", "bin", Configuration, "net9.0", "VoyageCentury.Server.dll");

    [Fact]
    public void Log_file_defaults_keep_packet_dumps_out_and_cap_the_size_in_new_and_shipped_settings()
    {
        string root = TestEnvironment.RepositoryRoot;
        var defaults = new VoyageCentury.Core.Configuration.LoggingSettings();
        var settings = VoyageCentury.Core.Configuration.EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        foreach (var logging in new[] { defaults, settings.Logging })
        {
            Assert.True(logging.FileOn);
            Assert.Equal(VoyageCentury.Core.Logging.LogLevel.Info, logging.FileLevel);
            Assert.False(logging.PacketsToFile);
            Assert.Equal(50, logging.MaxFileMB);
        }
        // GM commands are closed in the shipped configuration.
        Assert.False(settings.Admin.AllAccountsAreAdmins);
        Assert.Empty(settings.Admin.Accounts);
    }

    [Fact]
    public async Task Only_one_server_takes_a_world_folder_and_the_next_one_waits_for_it()
    {
        string folder = TestFolders.New("lock");
        using WorldLock first = Assert.IsType<WorldLock>(WorldLock.TryTake(folder));
        Assert.Null(WorldLock.TryTake(folder));
        // the other one takes players: no waiting
        Assert.Null(await WorldLock.TakeAsync(folder, TimeSpan.FromSeconds(30), () => true, CancellationToken.None));
        Task<WorldLock?> next = WorldLock.TakeAsync(folder, TimeSpan.FromSeconds(30), () => false, CancellationToken.None);
        await Task.Delay(400);
        Assert.False(next.IsCompleted);
        first.Dispose();
        using WorldLock? second = await next;
        Assert.NotNull(second);
    }

    [Fact]
    public void A_save_swaps_the_file_and_leaves_nothing_beside_it()
    {
        string path = Path.Combine(TestFolders.New("atomic"), "deep", "guilds.json");
        VoyageCentury.Core.Persistence.AtomicFile.WriteAllText(path, "one");
        VoyageCentury.Core.Persistence.AtomicFile.WriteAllText(path, "two");
        Assert.Equal("two", File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFiles(Path.GetDirectoryName(path)!));
    }

    /// <summary>The game crashed or was ended in Task Manager: nobody types "quit", the server saves and goes by itself.</summary>
    [ClientInstallFact]
    public async Task A_server_whose_game_is_gone_saves_and_stops()
    {
        string work = TestFolders.New("parent");
        Directory.CreateDirectory(work);
        string config = Path.Combine(work, "emulator.json");
        await File.WriteAllTextAsync(config, JsonSerializer.Serialize(new
        {
            AccountsFile = Path.Combine(work, "accounts.json"),
            GuildsFile = Path.Combine(work, "guilds.json"),
            LegacyCharactersFile = Path.Combine(work, "none.json"),
            Logging = new { ConsoleLevel = "Info", File = Path.Combine(work, "emulator.log") },
            Bots = new { Enabled = false },
        }));
        // stands in for the game: a process that does nothing until it is ended
        using var game = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c pause") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true })!;
        try
        {
            using ServerProcess server = await ServerProcess.StartAsync(new ServerProcessOptions
            {
                ServerPath = ServerDll,
                StartTimeout = TimeSpan.FromMinutes(3),
                Root = TestEnvironment.RepositoryRoot,
                ClientPath = TestEnvironment.ClientPath,
                ExtraArguments = "--config \"" + config + "\" --parent " + game.Id,
            });
            Assert.True(server.WatchesParent);
            using var client = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "gone", Password = "pw" });
            await client.JoinAsync("GoneCaptain");
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)));
            game.Kill();
            for (int i = 0; i < 300 && !server.HasExited; i++) await Task.Delay(100);
            Assert.True(server.HasExited, "the server outlived its game");
            Assert.Contains("GoneCaptain", await File.ReadAllTextAsync(Path.Combine(work, "accounts.json")));
            Assert.False(File.Exists(Path.Combine(work, WorldLock.FileName)));
        }
        finally
        {
            if (!game.HasExited) game.Kill();
        }
    }

    [ClientInstallFact]
    public async Task Spawned_server_reports_its_ports_serves_a_client_and_stops_gracefully()
    {
        Assert.True(File.Exists(ServerDll), ServerDll + " is not built");
        string work = TestFolders.New("proc");
        Directory.CreateDirectory(work);
        string config = Path.Combine(work, "emulator.json");
        await File.WriteAllTextAsync(config, JsonSerializer.Serialize(new
        {
            AccountsFile = Path.Combine(work, "accounts.json"),
            GuildsFile = Path.Combine(work, "guilds.json"),
            LegacyCharactersFile = Path.Combine(work, "none.json"),
            Logging = new { ConsoleLevel = "Info", File = Path.Combine(work, "emulator.log") },
            Bots = new { Enabled = false },
        }));

        using ServerProcess server = await ServerProcess.StartAsync(new ServerProcessOptions
        {
            ServerPath = ServerDll,
            // as the Unity client starts it (NetSession): loading the world is all processor work, 10 to 15 s on a free machine
            // and several times that beside the other test shards, which load theirs at the same moment
            StartTimeout = TimeSpan.FromMinutes(3),
            Root = TestEnvironment.RepositoryRoot,
            ClientPath = TestEnvironment.ClientPath,
            ExtraArguments = "--config \"" + config + "\"",
        });
        _output.WriteLine($"server pid {server.ProcessId} list {server.ListPort} game {server.GamePort}");
        Assert.NotEqual(0, server.ListPort);

        using var client = new GameClient(new GameClientOptions { ListPort = server.ListPort, Account = "procuser", Password = "pw" });
        await client.JoinAsync("ProcUser");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)));
        Assert.Equal("ProcUser", client.World.Self.Name);
        client.Disconnect();
        await Task.Delay(300);

        server.Stop();
        Assert.True(server.HasExited);
        // The file has the Info lines (Ready) but no packet dumps (PacketsToFile is off by default).
        string log = await File.ReadAllTextAsync(Path.Combine(work, "emulator.log"));
        Assert.Contains("Ready list=", log);
        Assert.DoesNotContain(" id=0x", log);
        Assert.True(File.Exists(Path.Combine(work, "accounts.json")), "accounts were not saved on stop");
        Assert.Contains("ProcUser", await File.ReadAllTextAsync(Path.Combine(work, "accounts.json")));
    }
}
