using System.Text;
using System.Text.RegularExpressions;
using OpenVCO.Client;
using OpenVCO.Formats.I18n;
using VoyageCentury.Core.Commands;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>/help, its list of commands (CommandHelp.All) and /giveship.</summary>
[Collection("gm rights")]
public sealed class CommandHelpTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private const string Start = "<!-- commands: made from CommandHelp.All, do not edit by hand -->", End = "<!-- commands end -->";
    private static readonly string Root = TestEnvironment.RepositoryRoot;

    /// <summary>The words the code answers to: case "/x" or "/y", Equals("/x", words[0] != "/x".</summary>
    private static SortedSet<string> WordsInCode()
    {
        var words = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.GetFiles(Path.Combine(Root, "src", "VoyageCentury.Core", "Commands", "Commands"), "*.cs"))
            foreach (string line in File.ReadAllLines(file))
                if (Regex.IsMatch(line, @"^\s*case ""/|words\[0\]\.Equals\(""/|words\[0\] (!=|==|is) ""/"))
                    foreach (Match word in Regex.Matches(line.Split(" when ")[0], @"""(/[a-z]+)""")) words.Add(word.Groups[1].Value);
        return words;
    }

    [Fact]
    public void Every_slash_command_has_its_entry_and_every_entry_its_command()
    {
        SortedSet<string> code = WordsInCode();
        Assert.True(code.Count > 50, $"only {code.Count} words found in the code");
        Assert.Equal(code, new SortedSet<string>(CommandHelp.All.Select(c => c.Word), StringComparer.Ordinal));
        Assert.All(CommandRouter.PlayerSlashCommands, word => Assert.NotNull(CommandHelp.Find(word)));
        foreach (CommandInfo command in CommandHelp.All)
        {
            Assert.Contains(CommandHelp.Groups, group => group.Key == command.Group);
            Assert.Equal(command.Word, command.Example.Split(' ')[0]);
            Assert.True($"{command.Example} - {command.What}".Length <= 100, $"{command.Word}: too long for a chat line");
            // a player's group holds no cheat, a cheats' group no player command
            Assert.Equal(command.Gm, CommandHelp.All.First(c => c.Group == command.Group).Gm);
        }
    }

    [Fact]
    public void Every_explanation_is_in_the_five_languages()
    {
        foreach (var language in Languages.All.Where(l => l.Code != Languages.English))
        {
            var table = FlatJson.Parse(File.ReadAllText(Path.Combine(Root, "data", "i18n", language.Code, "system.json"), Encoding.UTF8));
            Assert.All(CommandHelp.All.Select(c => c.What).Concat(CommandHelp.Groups.Select(g => g.Title)).Concat(CommandHelp.All.SelectMany(c => c.Blanks)), text => Assert.True(table.ContainsKey(text), $"{language.Code}: {text}"));
        }
    }

    /// <summary>What the player fills in himself is translated, what he types as it stands is not.</summary>
    [Fact]
    public void Blanks_are_translated_and_words_to_type_are_not()
    {
        static string[] Uses(string word) => CommandHelp.Find(word)!.UsesIn(blank => blank.ToUpperInvariant()).ToArray();
        Assert.Equal(["/giveship <SHIP OR MODEL NUMBER>", "/giveship list"], Uses("/giveship"));
        Assert.Equal(["/pk [on|off]"], Uses("/pk"));
        Assert.Equal(["/tp <x> <z> [hold]"], Uses("/tp"));
        Assert.Equal(["/traffic", "/traffic launch <CLASS> [PORT]", "/traffic hour <0-23|off>"], Uses("/traffic"));
        Assert.All(CommandHelp.All, c => Assert.Equal(c.Uses, c.UsesIn(blank => blank)));
    }

    /// <summary>OPENVCO_WRITE_DOCS=1 writes the tables anew.</summary>
    [Fact]
    public void The_document_shows_the_same_list()
    {
        string path = Path.Combine(Root, "docs", "gm-commands.md");
        string text = File.ReadAllText(path).Replace("\r\n", "\n");
        int from = text.IndexOf(Start, StringComparison.Ordinal) + Start.Length, to = text.IndexOf(End, StringComparison.Ordinal);
        Assert.True(to > from && from > Start.Length, "docs/gm-commands.md has lost its markers");
        string wanted = "\n" + Markdown() + "\n";
        if (Environment.GetEnvironmentVariable("OPENVCO_WRITE_DOCS") == "1") File.WriteAllText(path, text[..from] + wanted + text[to..]);
        else Assert.True(text[from..to] == wanted, "docs/gm-commands.md is out of date: run this test with OPENVCO_WRITE_DOCS=1");
    }

    private static string Markdown()
    {
        var text = new StringBuilder();
        foreach (bool gm in new[] { false, true })
        {
            text.Append(gm ? "GM / QA (need `Admin` or the cheats switch):\n" : "Open to every player:\n");
            foreach ((string key, string title) in CommandHelp.Groups)
            {
                List<CommandInfo> commands = CommandHelp.All.Where(command => command.Group == key && command.Gm == gm).ToList();
                if (commands.Count == 0) continue;
                text.Append($"\n**{title}** (`/help {key}`)\n\n| Command | What | Example |\n|---|---|---|\n");
                foreach (CommandInfo command in commands)
                    text.Append($"| {string.Join("<br>", command.Uses.Select(use => $"`{use.Replace("|", "\\|")}`"))} | {command.What} | `{command.Example}` |\n");
            }
            text.Append('\n');
        }
        return text.ToString().TrimEnd('\n');
    }

    private static async Task<EmbeddedServer> Serve(Action<EmulatorSettings> rights)
    {
        string work = TestFolders.New("help");
        Directory.CreateDirectory(work);
        EmulatorSettings settings = EmulatorSettings.Load(Root, Path.Combine(Root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        (settings.BindAddress, settings.PublicAddress, settings.ListPort, settings.GamePort) = ("127.0.0.1", "127.0.0.1", 0, 0);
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
        rights(settings);
        return await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
    }

    /// <summary>A player at the chat line: types, and reads what the server answers.</summary>
    private sealed class Typist(EmbeddedServer server, GameClient client, string account) : IDisposable
    {
        private readonly List<string> _heard = [];
        private int _round;

        public static async Task<Typist> Join(EmbeddedServer server, string account)
        {
            var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = account, Password = "secret" });
            var typist = new Typist(server, client, account);
            client.SystemMessageReceived += message => typist._heard.Add(message.Text);
            await client.JoinAsync(account);
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(15)), "not in the world");
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(2)); // the greetings of the login
            return typist;
        }

        public T On<T>(Func<ClientSession, T> read)
        {
            lock (server.Context.World.Sync) return read(server.Context.World.Sessions.First(s => s.Account.Equals(account, StringComparison.OrdinalIgnoreCase) && s.InWorld));
        }

        public async Task<List<string>> Type(string line)
        {
            _heard.Clear();
            string mark = $"mark {++_round}";
            client.Say(line);
            client.Say("/version"); // every player may ask it: its answer closes the one before
            Assert.True(await client.PumpUntilAsync(() => _heard.Any(t => t.Contains(ServerVersion.Text, StringComparison.Ordinal)), TimeSpan.FromSeconds(15)), $"{line}: no answer ({mark})");
            return _heard.TakeWhile(t => !t.Contains(ServerVersion.Text, StringComparison.Ordinal)).ToList();
        }

        public void Command(string words) => client.Command(words);

        public void Dispose() => client.Dispose();
    }

    private async Task<List<string>> Show(Typist who, string line)
    {
        List<string> said = await who.Type(line);
        output.WriteLine($"> {line}\n  {string.Join("\n  ", said)}");
        return said;
    }

    [Client070InstallFact]
    public async Task Players_and_bots_see_no_cheats_and_are_told_where_to_switch_them_on()
    {
        await using EmbeddedServer server = await Serve(s => { s.Admin.LocalCheats = true; s.Bots.AutoProvision = true; });
        string bot = server.Context.Settings.Bots.AccountPrefix + "77";
        using Typist robot = await Typist.Join(server, bot);
        foreach (string line in new[] { "/help", "/cheats", "/help items", "/help give", "/giveship Cruiser" })
            Assert.DoesNotContain(await robot.Type(line), text => text.Contains("/money", StringComparison.Ordinal) || text.Contains("Old Cutlass", StringComparison.Ordinal) || text.Contains("yours", StringComparison.Ordinal));
        Assert.Single(robot.On(s => s.Character.Fleet!));

        server.Context.Settings.Admin.LocalCheats = false;
        using Typist player = await Typist.Join(server, "helpseeker");
        List<string> all = await Show(player, "/help");
        Assert.Contains(all, text => text.Contains("/duel", StringComparison.Ordinal));
        Assert.DoesNotContain(all, text => text.Contains("/money", StringComparison.Ordinal));
        Assert.Contains("Enable cheats", all[^1]);
        foreach (string line in new[] { "/help ships", "/help give", "/help /money" }) Assert.Contains("Enable cheats", Assert.Single(await Show(player, line)));
        Assert.Contains("/bounty Marco 5000", (await Show(player, "/help fights"))[3]);
        Assert.Equal(CommandRouter.NotAllowed, Assert.Single(await Show(player, "/giveship Cruiser")));
        Assert.Contains("/help", Assert.Single(await Show(player, "/nosuch")));
        Assert.Single(player.On(s => s.Character.Fleet!));
    }

    [Client070InstallFact]
    public async Task A_gm_sees_the_cheats_in_groups_and_gets_ships_by_name()
    {
        await using EmbeddedServer server = await Serve(s => s.Admin.LocalCheats = true);
        using Typist gm = await Typist.Join(server, "captainhelp");
        List<string> all = await Show(gm, "/help");
        Assert.Equal(CommandHelp.Groups.Count, all.Count(text => text.StartsWith('[')));
        Assert.All(CommandHelp.All, command => Assert.Contains(all, text => text.Split(' ').Contains(command.Word)));
        Assert.Contains(await Show(gm, "/help ship"), text => text.StartsWith("/giveship Cruiser - ", StringComparison.Ordinal));
        Assert.Equal(["/ship: Takes you to a map aboard your ship.", "/ship <map number>", "Example: /ship 1024003"], await Show(gm, "/help /ship"));
        Assert.Contains("/give <article> [number]", await Show(gm, "/help give"));
        Assert.Contains("/money <silver>", await Show(gm, "/money lots")); // typed wrong: its own line, not a wall of all
        Assert.Contains("Silver set to 4321.", await Show(gm, "/Money 4321"));

        // ships: the old one with crew, cannons and hold stays the flagship
        var before = gm.On(s => { s.Character.Sailors = 7; return Flag(s); });
        List<string> list = await Show(gm, "/giveship list");
        foreach (ShipDefinition ship in ShipCatalog.Load(server.Context.Settings).Ships) Assert.Contains(list, text => text.Contains($"{ship.Model} ", StringComparison.Ordinal));
        Assert.Contains("yours", (await Show(gm, "/giveship cruiser"))[^1]);
        Assert.Contains("yours", (await Show(gm, "/giveship 2011067"))[^1]);
        Assert.Contains((await Show(gm, "/giveship Royal Multi Mast Armor Ship")), text => text.Contains("2011064", StringComparison.Ordinal) && text.Contains("2011067", StringComparison.Ordinal));
        Assert.Contains("No ship", Assert.Single(await Show(gm, "/giveship Titanic")));
        gm.Command("Language de");
        Assert.Contains("Stufe", (await Show(gm, "/giveship list"))[0]);
        string german = gm.On(s => s.ArticleShown("IDName00004731"));
        Assert.Contains("Euch", (await Show(gm, "/giveship " + german))[^1]);
        Assert.Contains(await Show(gm, "/help ships"), text => text.Contains("Legt ein Schiff in Euer Dock", StringComparison.Ordinal));
        Assert.Contains("/giveship <Schiff oder Modellnummer>", await Show(gm, "/help giveship"));
        gm.Command("Language en");
        Assert.Equal([2011010, 2011067, 2011007], gm.On(s => s.Character.Fleet!.Skip(1).Select(ship => ship.Model).ToArray()));
        gm.On(s => { while (s.Character.Fleet!.Count < 8) s.Character.Fleet.Add(new VoyageCentury.Core.Persistence.OwnedShip { Name = "Spare", Port = "Athens" }); return 0; });
        Assert.Contains("no room", Assert.Single(await Show(gm, "/giveship Destroyer")));
        gm.On(s => { s.Character.Fleet!.RemoveRange(4, 4); return 0; });
        Assert.Equal(before, gm.On(Flag));
        Assert.All(gm.On(s => s.Character.Fleet!.Skip(1).ToList()), ship => Assert.True(ship.Port.Length > 0 && ship.Name.Length > 0 && ship.SailCloth > 0));
        gm.On(s => { s.Character.Fleet!.RemoveRange(1, 3); return 0; });

        // she comes out of the dock like a bought one
        await gm.Type("/giveship Destroyer");
        gm.On(s => { s.OpenDock(); return 0; });
        gm.On(s => { for (int i = 1; i <= 2; i++) if (s.Character.ActiveShip == 0) s.ChangeShip(i); return 0; });
        Assert.Equal((1, 2011036), gm.On(s => (s.Character.ActiveShip, s.ActiveShipModel)));
        Assert.True(gm.On(s => s.Character.ShipHull == s.FleetHullMax && s.Character.Fleet!.Count == 2));

        foreach (string arm in new[] { "Iron Ram", "iron grappling hook", "IDName00000925" })
            Assert.Contains("fitted", (await Show(gm, "/shiparm " + arm))[^1]);
        Assert.Contains("is no ram", Assert.Single(await Show(gm, "/shiparm Old Cutlass")));

        // no example is one the command itself turns down as typed wrong; the last ones move the player about
        foreach (CommandInfo command in CommandHelp.All.OrderBy(c => c.Group == "travel" || c.Word is "/ship" or "/sail" or "/land" or "/prologue" or "/talk"))
        {
            if (command.Word is "/version" or "/help" or "/cheats") continue;
            List<string> said = await Show(gm, command.Example);
            Assert.DoesNotContain(said, text => text.StartsWith(command.Word + ": " + command.What, StringComparison.Ordinal) || text.StartsWith("There is no command", StringComparison.Ordinal));
        }

        static (int, int, int, int, int, string, int, int) Flag(ClientSession s) => (s.Character.ActiveShip, s.Character.Fleet![0].Model, s.Character.Sailors, s.Character.CannonsLeft,
            s.Character.CannonsRight, s.Character.CannonName, s.Character.ShipHull, s.Cargo.Values.Sum(i => i.Amount));
    }

    [Client070InstallFact]
    public async Task No_ship_is_given_at_sea()
    {
        await using EmbeddedServer server = await Serve(s => s.Admin.LocalCheats = true);
        using Typist gm = await Typist.Join(server, "seahelp");
        await gm.Type("/ship 1024003");
        for (int i = 0; i < 40 && !gm.On(s => s.AtSea); i++) await gm.Type("/where");
        Assert.True(gm.On(s => s.AtSea), "not at sea");
        Assert.Contains("ashore", (await Show(gm, "/giveship Cruiser"))[^1]);
        Assert.Single(gm.On(s => s.Character.Fleet!));
    }
}
