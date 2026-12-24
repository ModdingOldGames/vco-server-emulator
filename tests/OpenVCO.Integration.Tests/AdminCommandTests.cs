using OpenVCO.Client;
using VoyageCentury.Core.Commands;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>GM / QA slash commands only for Admin accounts (docs/gm-commands.md); player commands stay open.</summary>
[Collection("gm rights")]
public sealed class AdminCommandTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    [Fact]
    public void Gm_rights_follow_the_account_list_or_the_all_accounts_switch()
    {
        var admin = new AdminSettings { Accounts = ["Ike", " qa1 "] };
        Assert.True(admin.IsAdmin("ike"));
        Assert.True(admin.IsAdmin("QA1"));
        Assert.False(admin.IsAdmin("player"));
        Assert.False(admin.IsAdmin(""));
        Assert.False(new AdminSettings().IsAdmin("ike"));
        Assert.True(new AdminSettings { AllAccountsAreAdmins = true }.IsAdmin("anyone"));
    }

    [Fact]
    public void Server_version_reads_the_release_stamp_or_dev()
    {
        Assert.Equal(("0.1.0-rc10", "d8b2e9d"), ServerVersion.Read("0.1.0-rc10+d8b2e9d968723ac4c2a08cae3f3dd6236d1e237f"));
        Assert.Equal(("dev", "f76408d"), ServerVersion.Read("1.0.0+f76408d6e6a2eb3eb7fe47c1cf46ad9ca65c56b3"));
        Assert.Equal(("dev", ""), ServerVersion.Read(null));
    }

    [Fact]
    public void Slash_commands_are_classified_in_one_place()
    {
        foreach (string gm in new[] { "/money", "/points", "/skill", "/stunt", "/hull", "/event", "/storm", "/devstate", "/vocation",
                     "/traffic", "/botstall", "/colonysiege", "/fleetbattle", "/roman", "/go", "/ship", "/tp", "/give", "/encounter", "/MONEY", "/nosuch" })
            Assert.True(CommandRouter.IsGmSlashCommand(gm), gm);
        foreach (string player in new[] { "/where", "/who", "/pk", "/duel", "/bounty", "/pvp", "/bribe", "/sail", "/land", "/explore", "/charmodel", "/cmd", "/version" })
            Assert.False(CommandRouter.IsGmSlashCommand(player), player);
        Assert.True(CommandRouter.IsGmWordCommand(["SiegeStart", "Athens"]));
        Assert.True(CommandRouter.IsGmWordCommand(["Arena", "cup", "start", "land"]));
        Assert.False(CommandRouter.IsGmWordCommand(["Arena", "cup", "land"]));
        Assert.False(CommandRouter.IsGmWordCommand(["SiegeInfo"]));
    }

    [ClientInstallFact]
    public async Task Gm_commands_are_refused_to_players_and_work_for_listed_admins()
    {
        string work = TestFolders.New("admin");
        Directory.CreateDirectory(work);
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.ListPort = 0;
        settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.PlayerBots.Count = 0;
        settings.Population.Enabled = false;
        settings.SeaCombat.Encounters = false;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        settings.Admin.Accounts = ["AdminBoss"];
        settings.Admin.AllAccountsAreAdmins = false;
        await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });

        var heard = new Dictionary<GameClient, List<string>>();
        async Task<GameClient> Join(string account)
        {
            var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = account, Password = "secret" });
            var log = new List<string>();
            client.SystemMessageReceived += message => { lock (log) log.Add(message.Text); };
            heard[client] = log;
            await client.JoinAsync(account);
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
            return client;
        }
        bool Heard(GameClient client, string fragment)
        {
            lock (heard[client]) return heard[client].Any(text => text.Contains(fragment, StringComparison.Ordinal));
        }
        ClientSession Session(string account)
        {
            lock (server.Context.World.Sync) return server.Context.World.Sessions.First(s => s.Account.Equals(account, StringComparison.OrdinalIgnoreCase) && s.InWorld);
        }

        using GameClient player = await Join("plainplayer");
        int silver = Session("plainplayer").Character.Money;
        player.Say("/money 987654");
        Assert.True(await player.PumpUntilAsync(() => Heard(player, CommandRouter.NotAllowed), Wait), "no refusal");
        Assert.Equal(silver, Session("plainplayer").Character.Money);
        player.Say("/cmd SiegeStart Athens");
        Assert.True(await player.PumpUntilAsync(() => heard[player].Count(t => t == CommandRouter.NotAllowed) >= 2, Wait), "SiegeStart not refused");
        player.Say("/where"); // a player command stays open
        Assert.True(await player.PumpUntilAsync(() => Heard(player, "scene "), Wait), "/where refused");

        using GameClient admin = await Join("adminboss"); // listed as AdminBoss: names are case-insensitive
        admin.Say("/money 987654");
        Assert.True(await admin.PumpUntilAsync(() => Heard(admin, "Silver set to 987654"), Wait), "admin refused");
        Assert.False(Heard(admin, CommandRouter.NotAllowed));
    }
}
