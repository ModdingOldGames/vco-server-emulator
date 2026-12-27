using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OpenVCO.Client;
using OpenVCO.Formats.I18n;
using VoyageCentury.Core.Commands;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Localization;
using VoyageCentury.Core.Persistence;
using OpenVCO.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Turkish and Chinese in what players write: a limit counts letters, and no letter is cut (docs/i18n.md "Wire encoding").</summary>
[Collection("server")]
public sealed class TypedLettersTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Paw = "IDName00004634";

    private ServerContext Context => fixture.Server!.Context;

    private async Task<GameClient> JoinAsync(string name)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret" });
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }

    private T On<T>(string name, Func<ClientSession, T> action)
    {
        lock (Context.World.Sync) return action(Context.World.FindPlayer(name)!);
    }

    private static string Bytes(string text) => Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(text));

    [ClientInstallFact]
    public async Task Names_signs_letters_and_chat_are_measured_in_letters()
    {
        const string me = "Itletters";
        using GameClient client = await JoinAsync(me);
        var heard = new List<string>();
        client.MessageReceived += (_, body) => heard.Add(Encoding.UTF8.GetString(body));

        string line = string.Concat(Enumerable.Repeat("海", ClientSession.ChatLength));
        client.Say(line + "风");
        Assert.True(await client.PumpUntilAsync(() => heard.Any(h => h.Contains(line) && !h.Contains(line + "风")), Wait), "a line of Chinese is not cut at its limit");
        Assert.DoesNotContain(heard, h => h.Contains(line[1..]) && h.Contains('\uFFFD') && !h.Contains(line));

        const string guild = "Şahin海上商会";
        var rules = Context.Data.Rules.Guild;
        (int skill, bool supporters) = (rules.FounderSkillLevel, rules.RequireSupporters);
        (rules.FounderSkillLevel, rules.RequireSupporters) = (1, false);
        try
        {
            Assert.True(On(me, s => { s.SetMoney(5_000_000); GuildDirectory.OfferCreation(s, 0); return s.GuildFounding; }), "no founding");
            client.Command($"CreateCons {guild} 3 Yiğit denizciler");
            Assert.True(await client.PumpUntilAsync(() => On(me, _ => GuildDirectory.Find(Context, guild) != null), Wait), "guild not founded");
        }
        finally
        {
            (rules.FounderSkillLevel, rules.RequireSupporters) = (skill, supporters);
        }
        Assert.Equal("Yiğit denizciler", On(me, _ => GuildDirectory.Find(Context, guild)!.Tenet));

        On(me, s =>
        {
            Assert.True(s.RenameShip("Işıklı Yıldız"));
            Assert.Equal("Işıklı Yıldız", s.ShipName);
            s.RenameShip(new string('船', 17));
            Assert.Equal("Işıklı Yıldız", s.ShipName);
            Assert.True(s.GiveItem(LetterPaper.Name, 1));
            int paper = s.Items.First(p => p.Value.Name == LetterPaper.Name).Key;
            s.SendLetter(ViewId.BagItems, paper, me, new string('信', LetterPaper.MaxLength + 5));
            Assert.Equal(new string('信', LetterPaper.MaxLength), s.Character.Letters[^1].Content);
            return 0;
        });

        client.Command("CheckStallBuy 1 " + Context.Data.NameOf(Paw));
        client.Command("StartStall 0 " + new string('市', ClientSession.StallInfoLength + 3));
        Assert.True(await client.PumpUntilAsync(() => On(me, s => s.StallOpen), Wait), "no stall");
        Assert.Equal(new string('市', ClientSession.StallInfoLength), On(me, s => s.Properties["StallInfo"]?.ToString()));
        On(me, s => { s.StopStall(); return 0; });
    }

    [ClientInstallFact]
    public async Task A_stall_asks_for_an_article_by_the_name_the_player_reads()
    {
        const string me = "Itstallasks";
        using GameClient client = await JoinAsync(me);
        string english = Context.Data.NameOf(Paw);
        int slot = 0;
        foreach ((string language, string typed) in new[] { ("tr", "Ayı\u0003Pençesi"), ("tr", "AYI PENÇESİ"), ("zh", "熊掌"), ("de", "Bärentatze"), ("de", "barentatze"), ("zh", "Bear's Paw"), ("en", "bear's paw") })
        {
            slot = slot % 3 + 1;
            On(me, s => { s.Language = language; return 0; });
            client.Command($"CheckStallBuy {slot} {typed}");
            Assert.True(await client.PumpUntilAsync(() => client.World.View(ClientSession.StallView)?.Items.TryGetValue(slot, out var row) == true
                && Context.Data.NameOf(row["Name"]?.ToString() ?? "") == english, Wait), language + " " + typed);
            client.Command($"CancelStallItem {slot}");
            Assert.True(await client.PumpUntilAsync(() => client.World.View(ClientSession.StallView)?.Items.ContainsKey(slot) != true, Wait), "not taken back");
        }
    }

    [Fact]
    public void No_letter_is_cut_and_an_old_save_is_read_as_letters()
    {
        Assert.Equal("ab", TypedText.Cut("ab", 2));
        Assert.Equal("海上", TypedText.Cut("海上风", 2));
        Assert.Equal("a", TypedText.Cut("a\U0001F600b", 2)); // a letter of two characters
        Assert.Equal("a", TypedText.Cut("ae\u0301b", 2)); // an e with its mark
        Assert.Equal("", TypedText.Cut("\U0001F600", 1));

        // as 0.2.0 kept it: the UTF-8 bytes, one per character
        string old = JsonSerializer.Serialize(new Dictionary<string, string> { [Bytes("Şahin")] = Bytes("海上商会"), ["Müller"] = "Größe", ["plain"] = "text" });
        Dictionary<string, string> read = JsonSerializer.Deserialize<Dictionary<string, string>>(old, SavedText.Json)!;
        Assert.Equal("海上商会", read["Şahin"]);
        Assert.Equal("Größe", read["Müller"]);
        Assert.Equal("text", read["plain"]);
        Assert.Equal(read, JsonSerializer.Deserialize<Dictionary<string, string>>(JsonSerializer.Serialize(read, SavedText.Json), SavedText.Json));
    }

    /// <summary>The chapter names of the player's own guide book (dlgEbook), as the client's window reads them.</summary>
    [ClientInstallFact]
    public void Every_chapter_of_the_guide_book_is_translated()
    {
        string resource = Path.Combine(TestEnvironment.ClientPath!, "resource");
        var titles = new HashSet<string>();
        bool chapter = false;
        foreach (string raw in File.ReadLines(Path.Combine(resource, "ini", "window", "ebooktask.ini"), Encoding.Latin1))
        {
            if (raw.StartsWith('[')) chapter = Regex.IsMatch(raw, @"^\[D\d+\]");
            else if (chapter && raw.StartsWith("info", StringComparison.OrdinalIgnoreCase))
                titles.Add(Regex.Replace(raw[(raw.IndexOf('=') + 1)..].Replace('\u0003', ' ').Replace('>', ' '), " +", " ").Trim().TrimStart([.. "0123456789. "]));
        }
        Assert.True(titles.Count > 200, titles.Count + " chapters");
        using JsonDocument strings = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "generated", "strings.json")));
        var names = strings.RootElement.GetProperty("Strings").EnumerateObject().ToDictionary(e => e.Name, e => e.Value.GetString() ?? "");
        foreach (string language in new[] { "de", "fr", "es", "tr", "zh" })
        {
            Translator t = Localizer.ForRoot(TestEnvironment.RepositoryRoot, resource, names).Of(language);
            string[] left = titles.Where(title => !t.TryTranslate(title, out _)).ToArray();
            Assert.True(left.Length == 0, language + ": " + string.Join(" / ", left));
        }
    }
}
