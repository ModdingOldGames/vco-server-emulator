using System.Text;
using OpenVCO.Client;
using OpenVCO.Formats.I18n;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Localization;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Per-session language (docs/i18n.md): the OpenVCO client names its language at login, the server sends that session
/// its tables' text (English where a table has none), switches with "Language xx", and the original 0.70 client stays
/// English byte for byte.
/// </summary>
public sealed class LanguageSessionTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Unknown = "Zzq: no table knows this line 42.";

    /// <summary>A text and its translation from the language's system table: an exact entry and a one-hole template.</summary>
    private static (string English, string Text, string Template, string Filled) Sample(string language)
    {
        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string folder in new[] { Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "generated", "i18n", language), Path.Combine(TestEnvironment.RepositoryRoot, "data", "i18n", language), Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "generated", "i18n-own", language) })
        {
            string file = Path.Combine(folder, "system.json");
            if (File.Exists(file))
                foreach (var (k, v) in FlatJson.Parse(File.ReadAllText(file, Encoding.UTF8)))
                    if (!HiddenKey.Is(k)) table[k] = v;
        }
        string english = new[] { "Not enough money.", "Not enough silver coins.", "You have no ship." }.FirstOrDefault(table.ContainsKey)
            ?? table.Keys.First(k => !Translator.IsTemplate(k) && k.Length > 12 && k.Contains(' ') && k.EndsWith('.'));
        string template = new[] { "{0} is not online." }.FirstOrDefault(table.ContainsKey)
            ?? table.Keys.Where(k => Translator.IsTemplate(k) && k.Contains("{0}") && !k.Contains("{1}") && k.Length > 15 && k.EndsWith('.')).OrderBy(k => k, StringComparer.Ordinal).First();
        return (english, table[english], template, table[template].Replace("{0}", "Quintus"));
    }

    [ClientInstallFact]
    public async Task Each_session_hears_its_own_language_with_english_fallback()
    {
        string work = TestFolders.New("i18n");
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
        await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });

        var heard = new Dictionary<GameClient, List<string>>();
        async Task<GameClient> Join(string account, string language, ProtocolVersion version = ProtocolVersion.Beta121)
        {
            var client = new GameClient(new GameClientOptions
            {
                Host = "127.0.0.1", ListPort = server.ListPort, Account = account, Password = "secret", Language = language, ClientVersion = version,
            });
            var log = new List<string>();
            // the OpenVCO client reads packet text as UTF-8 where it is (WireText.DecodeUtf8); this process also hosts the server, so decode here
            client.SystemMessageReceived += message => { lock (log) log.Add(WireText.Decode(message.Text)); };
            heard[client] = log;
            await client.JoinAsync(account);
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), account + " not in the world");
            return client;
        }
        ClientSession Session(string account)
        {
            lock (server.Context.World.Sync) return server.Context.World.Sessions.First(s => s.Account.Equals(account, StringComparison.OrdinalIgnoreCase) && s.InWorld);
        }
        void Tell(string account, string text)
        {
            lock (server.Context.World.Sync) Session(account).SystemMessage(text);
        }
        async Task Hears(GameClient client, string text, string why)
            => Assert.True(await client.PumpUntilAsync(() => { lock (heard[client]) return heard[client].Contains(text); }, Wait),
                $"{why}: expected \"{text}\", heard: {string.Join(" | ", heard[client].TakeLast(5))}");

        var de = Sample("de");
        var fr = Sample("fr");
        using GameClient german = await Join("i18nde", "de");
        using GameClient english = await Join("i18nen", "en");
        using GameClient chinese = await Join("i18nzh", "zh");
        using GameClient original = await Join("i18nold", "", ProtocolVersion.V070);
        Assert.Equal("de", Session("i18nde").Language);
        Assert.Equal("en", Session("i18nen").Language);
        Assert.Equal("zh", Session("i18nzh").Language);
        Assert.Equal("en", Session("i18nold").Language);

        foreach (string account in new[] { "i18nde", "i18nen", "i18nzh", "i18nold" })
        {
            Tell(account, de.English);
            Tell(account, Unknown);
        }
        await Hears(german, de.Text, "German table");
        await Hears(german, Unknown, "English fallback");
        await Hears(english, de.English, "English session");
        await Hears(original, de.English, "0.70 client");
        // the Chinese session's own tables give the expected text; it must arrive intact as UTF-8
        string chineseText;
        lock (server.Context.World.Sync) chineseText = Session("i18nzh").Tr(de.English);
        Assert.NotEqual(de.English, chineseText);
        await Hears(chinese, chineseText, "Chinese table (UTF-8 on the wire)");
        Assert.Contains(heard[chinese], t => t.Any(c => c >= 0x3400 && c <= 0x9fff));
        await Hears(chinese, Unknown, "English fallback (Chinese)");

        // a template: the hole's text is kept, the sentence translated
        Tell("i18nde", de.Template.Replace("{0}", "Quintus"));
        await Hears(german, de.Filled, "German template");

        // an effect's title and description come out of the hover table, its number in the right place
        lock (server.Context.World.Sync)
        {
            ClientSession s = Session("i18nde");
            BuffDefinition order = server.Context.Data.Buffs.ForItem("DJ003667")!;
            Assert.True(s.GiveItem("DJ003667", 1));
            Assert.True(s.UseItem(s.Items.Single(p => p.Value.Name == "DJ003667").Key));
            Assert.True(s.HasBuff(order.Key));
        }
        Assert.True(await german.PumpUntilAsync(() => { lock (heard[german]) return heard[german].Any(t => t.Contains("Trefferchance der Kanonen um 30%")); }, Wait),
            "German effect text, heard: " + string.Join(" | ", heard[german].TakeLast(5)));
        Assert.DoesNotContain(heard[german], t => t.Contains("Increases cannon"));

        // a name that is in the player's language already stays whole inside a sentence translated on the way out
        string gingerbread;
        lock (server.Context.World.Sync) gingerbread = Session("i18nzh").Tr("Gingerbread");
        Assert.Contains(gingerbread, c => c > 0xFF);
        Tell("i18nzh", gingerbread + " has worn off.");
        Assert.True(await chinese.PumpUntilAsync(() => { lock (heard[chinese]) return heard[chinese].Any(t => t.Contains(gingerbread) && !t.Contains("worn off")); }, Wait),
            "Chinese name in a Chinese sentence, heard: " + string.Join(" | ", heard[chinese].TakeLast(3)));

        // switching while playing: the next text is French
        german.SetLanguage("fr");
        Assert.True(await german.PumpUntilAsync(() => Session("i18nde").Language == "fr", Wait), "language switch not applied");
        Tell("i18nde", fr.English);
        await Hears(german, fr.Text, "French after the switch");
    }

    [Fact]
    public void Dialogue_boxes_and_floating_text_are_translated_per_receiver()
    {
        var de = new Translator("de");
        de.AddTable(new Dictionary<string, string>
        {
            ["Set sail"] = "Segel setzen",
            ["Captains who sail under one banner register their guild with me."] = "Kapitäne unter einem Banner melden ihre Gilde bei mir an.",
            ["Do you want to sail?"] = "Wollt Ihr segeln?",
            ["+{0} Voyage experience"] = "+{0} Seefahrtserfahrung",
            ["hello captain"] = "hallo Kapitän",
        });
        var none = new Translator("de");
        var bots = new Translator("de");
        bots.AddTable(new Dictionary<string, string> { ["hello captain"] = "hallo Kapitän" });

        byte[] dialogue = ChatPackets.NpcDialogue(20000, new[] { (DialogueEntry.Text, 0, "Captains who sail under one banner register their guild with me."), (DialogueEntry.Option, 5, "Set sail"), (DialogueEntry.Option, 6, "Unknown option") });
        var lines = ServerMessages.NpcDialogue(LocalizedPackets.Rewrite(dialogue, de, bots)).Entries;
        Assert.Equal("Kapitäne unter einem Banner melden ihre Gilde bei mir an.", lines[0].Text);
        Assert.Equal("Segel setzen", lines[1].Text);
        Assert.Equal("Unknown option", lines[2].Text);
        Assert.Equal(5, lines[1].Number);
        Assert.Same(dialogue, LocalizedPackets.Rewrite(dialogue, none, none));

        Assert.Equal("QBox Wollt\u0003Ihr\u0003segeln? SailYes", LocalizedPackets.TranslateScript("QBox Do\u0003you\u0003want\u0003to\u0003sail? SailYes", de, bots));
        Assert.Equal("MBox Wollt Ihr segeln?", LocalizedPackets.TranslateScript("MBox Do you want to sail?", de, bots));
        Assert.Equal("3DA\ninfo +25 Seefahrtserfahrung\ncolo 00ff00\n", LocalizedPackets.TranslateScript("3DA\ninfo +25 Voyage experience\ncolo 00ff00\n", de, bots));
        Assert.Null(LocalizedPackets.TranslateScript("Codex Page 0 4 abcd", de, bots));
        // a bot's channel line is translated, a player's own words are not
        Assert.Equal("c 4 Bob - hallo Kapitän", LocalizedPackets.TranslateScript("c 4 Bob - hello captain", de, bots));
        Assert.Null(LocalizedPackets.TranslateScript("c 4 Bob - see you at the docks", de, bots));

        byte[] message = ChatPackets.SystemMessage("Set sail");
        Assert.Equal("Segel setzen", ServerMessages.SystemMessage(LocalizedPackets.Rewrite(message, de, bots)).Text);
    }
}
