using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Client.Hosting;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The spawn-the-exe hosting path (what Unity's Mono runtime uses): start the built server, join with a client, stop it.</summary>
public sealed class ServerProcessTests
{
    private readonly ITestOutputHelper _output;

    public ServerProcessTests(ITestOutputHelper output) => _output = output;

    private static string? ServerDll()
    {
        string bin = Path.Combine(TestEnvironment.RepositoryRoot, "src", "VoyageCentury.Server", "bin");
        if (!Directory.Exists(bin)) return null;
        return Directory.GetFiles(bin, "VoyageCentury.Server.dll", SearchOption.AllDirectories)
            .Where(path => !path.Contains(Path.DirectorySeparatorChar + "publish" + Path.DirectorySeparatorChar))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }

    [Fact]
    public void File_logging_is_opt_in_for_new_and_shipped_settings()
    {
        string root = TestEnvironment.RepositoryRoot;
        Assert.False(new VoyageCentury.Core.Configuration.LoggingSettings().FileEnabled);
        var settings = VoyageCentury.Core.Configuration.EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        Assert.False(settings.Logging.FileEnabled);
    }

    [ClientInstallFact]
    public async Task Spawned_server_reports_its_ports_serves_a_client_and_stops_gracefully()
    {
        string? dll = ServerDll();
        if (dll == null)
        {
            _output.WriteLine("VoyageCentury.Server.dll not built; nothing to spawn");
            return;
        }
        string work = Path.Combine(Path.GetTempPath(), "openvco-proc-" + Guid.NewGuid().ToString("N")[..8]);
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
            ServerPath = dll,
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
        // Older installations include a path but never explicitly requested a packet log.
        Assert.False(File.Exists(Path.Combine(work, "emulator.log")));
        Assert.True(File.Exists(Path.Combine(work, "accounts.json")), "accounts were not saved on stop");
        Assert.Contains("ProcUser", await File.ReadAllTextAsync(Path.Combine(work, "accounts.json")));
    }
}
