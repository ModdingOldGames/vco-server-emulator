using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenVCO.Client;
using VoyageCentury.Core.Commands;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Network;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The client's "Enable cheats (local game only)" switch (docs/gm-commands.md "Local game"): the local server, started
/// with --local-cheats-file, follows EnableCheats in the client's openvco.json for players on this machine only; the client's
/// build keeps the player's emulator.json and adds new settings (--merge-config).</summary>
[Collection("gm rights")] // one test server at a time with AdminCommandTests
public sealed class LocalCheatsTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private static string TempFolder()
    {
        string work = TestFolders.New("cheats");
        Directory.CreateDirectory(work);
        return work;
    }

    /// <summary>Rewrites the switch file with a new time stamp (the server reads it again when time or size change).</summary>
    private static void Switch(string file, bool on, int step)
    {
        File.WriteAllText(file, "{\n  \"Account\": \"player\",\n  \"EnableCheats\": " + (on ? "true" : "false") + "\n}\n");
        File.SetLastWriteTimeUtc(file, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(step));
    }

    [Fact]
    public void Local_cheats_follow_the_switch_file_and_only_for_local_players()
    {
        string work = TempFolder();
        string file = Path.Combine(work, "openvco.json");
        var admin = new AdminSettings { LocalCheatsFile = file };
        Assert.False(admin.LocalCheatsOn); // no file yet
        Switch(file, false, 1);
        Assert.False(admin.IsAdmin("player", localPlayer: true));
        Switch(file, true, 2);
        Assert.True(admin.LocalCheatsOn);
        Assert.True(admin.IsAdmin("player", localPlayer: true));
        Assert.False(admin.IsAdmin("player", localPlayer: false)); // a remote player or a bot: never
        Assert.False(admin.IsAdmin("player"));
        Switch(file, false, 3); // switched off while the server runs
        Assert.False(admin.IsAdmin("player", localPlayer: true));
        File.WriteAllText(file, "{ \"EnableCheats\": tru"); // half written: off, read again next time
        File.SetLastWriteTimeUtc(file, new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        Assert.False(admin.LocalCheatsOn);
        Switch(file, true, 5);
        Assert.True(admin.LocalCheatsOn);
        File.Delete(file);
        Assert.False(admin.LocalCheatsOn);

        Assert.True(new AdminSettings { LocalCheats = true }.IsAdmin("anyone", localPlayer: true));
        Assert.False(new AdminSettings { LocalCheats = true }.IsAdmin("anyone", localPlayer: false));
        Assert.True(new AdminSettings { Accounts = ["skipper"] }.IsAdmin("skipper", localPlayer: false)); // dedicated-server admins unchanged
    }

    [Fact]
    public void The_config_file_cannot_switch_local_cheats_on()
    {
        const string json = """{ "Admin": { "Accounts": [], "LocalCheats": true, "LocalCheatsFile": "C:/x.json" } }""";
        var settings = JsonSerializer.Deserialize<EmulatorSettings>(json, EmulatorSettings.Json)!;
        Assert.False(settings.Admin.LocalCheats);
        Assert.Null(settings.Admin.LocalCheatsFile);
        Assert.DoesNotContain("LocalCheats", JsonSerializer.Serialize(settings, EmulatorSettings.Json));
    }

    [Fact]
    public void Only_loopback_addresses_are_this_machine()
    {
        Assert.True(GameConnection.IsLocal(IPAddress.Loopback));
        Assert.True(GameConnection.IsLocal(IPAddress.Parse("127.0.0.2")));
        Assert.True(GameConnection.IsLocal(IPAddress.IPv6Loopback));
        Assert.True(GameConnection.IsLocal(IPAddress.Parse("::ffff:127.0.0.1")));
        Assert.False(GameConnection.IsLocal(IPAddress.Parse("192.168.1.20")));
        Assert.False(GameConnection.IsLocal(IPAddress.Parse("::ffff:10.0.0.5")));
        Assert.False(GameConnection.IsLocal(IPAddress.Parse("203.0.113.7")));
        Assert.False(GameConnection.IsLocal(null));
    }

    [Fact]
    public void Merging_a_new_default_config_keeps_the_players_settings_and_adds_new_keys()
    {
        string work = TempFolder();
        string defaults = Path.Combine(work, "defaults.json"), config = Path.Combine(work, "emulator.json");
        File.WriteAllText(defaults, """
            {
              "ClientPath": "../voyage",
              "ListPort": 3000,
              "Admin": { "Accounts": [], "AllAccountsAreAdmins": false },
              "World": { "StartScene": 1024002, "Hour": 12 },
              "Logging": { "File": "logs/emulator.log", "MaxFileMB": 50 }
            }
            """);
        File.WriteAllText(config, """
            {
              // the player's own settings
              "ClientPath": "D:/Games/voyage",
              "ListPort": 4000,
              "Admin": { "Accounts": [ "skipper" ], "AllAccountsAreAdmins": true },
              "World": { "StartScene": 1001001 },
            }
            """);
        string summary = ConfigMerge.MergeFiles(defaults, config);
        Assert.Contains("World.Hour", summary);
        Assert.Contains("Logging", summary);
        var merged = JsonNode.Parse(File.ReadAllText(config))!.AsObject();
        Assert.Equal("D:/Games/voyage", (string?)merged["ClientPath"]);
        Assert.Equal(4000, (int)merged["ListPort"]!);
        Assert.Equal("skipper", (string?)merged["Admin"]!["Accounts"]![0]);
        Assert.True((bool)merged["Admin"]!["AllAccountsAreAdmins"]!);
        Assert.Equal(1001001, (int)merged["World"]!["StartScene"]!);
        Assert.Equal(12, (int)merged["World"]!["Hour"]!);
        Assert.Equal(50, (int)merged["Logging"]!["MaxFileMB"]!);
        var settings = EmulatorSettings.Load(work, config); // still a valid config
        Assert.True(settings.Admin.IsAdmin("IVO"));

        string again = File.ReadAllText(config);
        Assert.Contains("up to date", ConfigMerge.MergeFiles(defaults, config));
        Assert.Equal(again, File.ReadAllText(config));

        string fresh = Path.Combine(work, "sub", "emulator.json");
        Assert.Contains("created", ConfigMerge.MergeFiles(defaults, fresh));
        Assert.Equal(File.ReadAllText(defaults), File.ReadAllText(fresh));
    }

    [Fact]
    public void The_shipped_config_has_no_admins_and_no_local_cheats()
    {
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        Assert.Empty(settings.Admin.Accounts);
        Assert.False(settings.Admin.AllAccountsAreAdmins);
        Assert.False(settings.Admin.LocalCheatsOn);
    }

    [ClientInstallFact]
    public async Task The_local_player_gets_gm_commands_while_the_client_switch_is_on()
    {
        string work = TempFolder();
        string root = TestEnvironment.RepositoryRoot;
        string switchFile = Path.Combine(work, "openvco.json");
        Switch(switchFile, false, 1);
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
        settings.Admin.Accounts = [];
        settings.Admin.AllAccountsAreAdmins = false;
        settings.Admin.LocalCheatsFile = switchFile; // what --local-cheats-file sets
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
        int Count(GameClient client, string fragment)
        {
            lock (heard[client]) return heard[client].Count(text => text.Contains(fragment, StringComparison.Ordinal));
        }
        int Money(string account)
        {
            lock (server.Context.World.Sync)
                return server.Context.World.Sessions.First(s => s.Account.Equals(account, StringComparison.OrdinalIgnoreCase) && s.InWorld).Character.Money;
        }

        using GameClient player = await Join("localplayer");
        int silver = Money("localplayer");
        player.Say("/money 424242");
        Assert.True(await player.PumpUntilAsync(() => Count(player, CommandRouter.NotAllowed) >= 1, Wait), "switch off: not refused");
        Assert.Equal(silver, Money("localplayer"));

        Switch(switchFile, true, 2); // the player turns cheats on in Options: live, no restart
        player.Say("/money 424242");
        Assert.True(await player.PumpUntilAsync(() => Count(player, "Silver set to 424242") >= 1, Wait), "switch on: refused");
        Assert.Equal(424242, Money("localplayer"));

        using GameClient bot = await Join(server.Context.Settings.Bots.AccountPrefix + "cheats1"); // a bot account on the same machine: never
        bot.Say("/money 1");
        Assert.True(await bot.PumpUntilAsync(() => Count(bot, CommandRouter.NotAllowed) >= 1, Wait), "bot not refused");

        Switch(switchFile, false, 3); // and off again
        player.Say("/money 5");
        Assert.True(await player.PumpUntilAsync(() => Count(player, CommandRouter.NotAllowed) >= 2, Wait), "switch off again: not refused");
        Assert.True(Money("localplayer") >= 424242, "the refused command changed the silver"); // the achievement for a full purse may pay meanwhile
    }
}
