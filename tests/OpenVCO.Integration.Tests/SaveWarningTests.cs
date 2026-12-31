using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The players hear when the game cannot be saved for a while (a full disk), again every five minutes, and when it
/// works again; a single failed try says nothing.</summary>
[Collection("server")]
public sealed class SaveWarningTests
{
    [Fact]
    public void Ten_seconds_of_failing_warn_once_then_every_five_minutes_and_the_end_is_told_once()
    {
        var warning = new SaveWarning();
        Assert.Null(warning.Step(5_000, 0));
        Assert.Equal(SaveWarning.Failing, warning.Step(10_000, 0));
        Assert.Null(warning.Step(11_000, 0));
        Assert.Null(warning.Step(309_999, 0));
        Assert.Equal(SaveWarning.Failing, warning.Step(310_000, 0));
        Assert.Equal(SaveWarning.SavedAgain, warning.Step(311_000, null));
        Assert.Null(warning.Step(312_000, null));
        // a new spell of failing starts its own ten seconds
        Assert.Null(warning.Step(320_000, 315_000));
        Assert.Equal(SaveWarning.Failing, warning.Step(325_000, 315_000));
    }

    [Fact]
    public void A_single_failed_try_that_the_next_one_mends_says_nothing()
    {
        var warning = new SaveWarning();
        Assert.Null(warning.Step(1_000, 0));
        Assert.Null(warning.Step(2_000, null));
        Assert.Null(warning.Step(60_000, null));
    }

    [Fact]
    public void The_store_knows_since_when_saving_fails_and_forgets_it_after_a_good_write()
    {
        string work = TestFolders.New("save-fails");
        Directory.CreateDirectory(work);
        var accounts = new AccountRepository(new JsonAccountBackend(Path.Combine(work, "accounts.json"), Path.Combine(work, "none.json")));
        accounts.Characters("savefails").Add(new CharacterRecord { Name = "Savefails" });
        Assert.Null(accounts.FailingSince);
        accounts.FailWritesForTest = new IOException("There is not enough space on the disk.");
        Assert.False(accounts.Flush());
        long? since = accounts.FailingSince;
        Assert.NotNull(since);
        Assert.False(accounts.Flush());
        Assert.Equal(since, accounts.FailingSince); // the first failure counts, not the last
        accounts.FailWritesForTest = null;
        Assert.True(accounts.Flush());
        Assert.Null(accounts.FailingSince);
    }

    [ClientInstallFact]
    public async Task Players_hear_in_their_language_that_the_game_cannot_be_saved_and_when_it_can_again()
    {
        string work = TestFolders.New("save-warning");
        Directory.CreateDirectory(work);
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.BindAddress = settings.PublicAddress = "127.0.0.1";
        settings.ListPort = settings.GamePort = 0;
        settings.Bots.Enabled = settings.Population.Enabled = settings.SeaCombat.Encounters = false;
        settings.PlayerBots.Count = 0;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
        var heard = new Dictionary<GameClient, List<(string Text, SystemMessageKind Kind)>>();
        async Task<GameClient> Join(string account, string language)
        {
            var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = account, Password = "secret", Language = language });
            var log = new List<(string, SystemMessageKind)>();
            client.SystemMessageReceived += m => { lock (log) log.Add((WireText.Decode(m.Text), m.Kind)); };
            heard[client] = log;
            await client.JoinAsync(account);
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(12)), account + " not in the world");
            return client;
        }
        int Count(GameClient client, string part)
        {
            lock (heard[client]) return heard[client].Count(m => m.Text.Contains(part, StringComparison.Ordinal) && m.Kind == SystemMessageKind.Prompt);
        }
        using GameClient english = await Join("savewarnen", "en");
        using GameClient german = await Join("savewarnde", "de");
        const string EnglishFails = "The game cannot be saved", GermanFails = "kann gerade nicht gespeichert werden", EnglishBack = "saved again", GermanBack = "wieder gespeichert";

        // one failed try, mended at once: nothing
        server.Context.Accounts.FailWritesForTest = new IOException("There is not enough space on the disk.");
        lock (server.Context.World.Sync) Assert.False(server.Context.Accounts.Flush());
        server.Context.Accounts.FailWritesForTest = null;
        lock (server.Context.World.Sync) Assert.True(server.Context.Accounts.Flush());
        await english.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
        Assert.Equal(0, Count(english, EnglishFails) + Count(english, EnglishBack));

        // a full disk for longer: one warning after ten seconds, in each player's language, and no technical text
        server.Context.Accounts.FailWritesForTest = new IOException("There is not enough space on the disk.");
        lock (server.Context.World.Sync) server.Context.Accounts.Save();
        Assert.True(await german.PumpUntilAsync(() => Count(german, GermanFails) > 0, TimeSpan.FromSeconds(20)), "no warning in German");
        Assert.True(await english.PumpUntilAsync(() => Count(english, EnglishFails) > 0, TimeSpan.FromSeconds(5)), "no warning in English");
        await english.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
        Assert.Equal(1, Count(english, EnglishFails));
        lock (heard[english]) Assert.DoesNotContain(heard[english], m => m.Text.Contains("space on the disk", StringComparison.Ordinal));

        // the disk has room again: the retry works, one message
        server.Context.Accounts.FailWritesForTest = null;
        Assert.True(await german.PumpUntilAsync(() => Count(german, GermanBack) > 0, TimeSpan.FromSeconds(10)), "no all-clear in German");
        Assert.True(await english.PumpUntilAsync(() => Count(english, EnglishBack) > 0, TimeSpan.FromSeconds(5)), "no all-clear in English");
        await english.PumpUntilAsync(() => false, TimeSpan.FromSeconds(2));
        Assert.Equal((1, 1), (Count(english, EnglishBack), Count(german, GermanBack)));
    }
}
