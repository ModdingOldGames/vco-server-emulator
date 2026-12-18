using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>A wrong client path must stop the server loudly, not start a world with no scenes and every quest hidden.</summary>
/// <remarks>GameData.Load logs its "No scene files" error through the process-wide log, which writes into the log file of
/// whichever server fixture is running; tests that assert a clean log (HeadlessClientTests) would read it. This class
/// therefore runs on its own, after the parallel collections.</remarks>
[Collection(Name)]
public sealed class ClientPathGuardTests
{
    public const string Name = "client-path-guard";

    private static EmulatorSettings Settings(string work)
    {
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = Path.Combine(work, "no-such-voyage");
        settings.BindAddress = "127.0.0.1";
        settings.ListPort = 0;
        settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.Population.Enabled = false;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "no-legacy-characters.json");
        return settings;
    }

    [Fact]
    public async Task Server_refuses_to_start_without_client_scenes()
    {
        string work = Path.Combine(Path.GetTempPath(), "openvco-guard-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(work);
        try
        {
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                EmbeddedServer.StartAsync(Settings(work), default, new EmbeddedServerOptions { ConfigureLogging = false }));
            Assert.StartsWith("No scene files", error.Message);
        }
        finally
        {
            try { Directory.Delete(work, true); } catch (IOException) { }
        }
    }

    [Fact]
    public void Wrong_client_path_hides_no_quest()
    {
        string work = Path.Combine(Path.GetTempPath(), "openvco-guard-" + Guid.NewGuid().ToString("N")[..8]);
        EmulatorSettings settings = Settings(work);
        GameData data = GameData.Load(settings);
        Assert.Equal(0, data.Scenes.SceneCount);
        QuestBook book = QuestBook.For(settings);
        Assert.True(book.Hidden.Count < book.Quests.Count / 2, $"{book.Hidden.Count} of {book.Quests.Count} quests hidden without scenes");
    }
}

[CollectionDefinition(ClientPathGuardTests.Name, DisableParallelization = true)]
public sealed class ClientPathGuardCollection;
