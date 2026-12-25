using System.Text;
using OpenVCO.Client;
using VoyageCentury.Core.Commands;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Hosting;
using OpenVCO.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>What a player types into the market, stall and auction search, over the wire (docs/i18n.md "On the wire").</summary>
[Collection("server")]
public sealed class SearchLettersTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const string Net = "S/Fishnet", Potion = "IDName00003639", Paw = "IDName00004634", Iron = "IDName00003823";
    private static readonly string[] Articles = [Net, Potion, Paw, Iron]; // a new captain's stall has room for four
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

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

    [ClientInstallFact]
    public async Task Market_stalls_and_auction_are_searched_with_every_letter_a_player_can_type()
    {
        using GameClient seller = await JoinAsync("Letterseller");
        using GameClient asker = await JoinAsync("Letterasker");
        Systems070Directory house = Systems070Directory.Of(Context);
        var lots = new List<AuctionLot>();
        On("Letterseller", s =>
        {
            foreach (string item in Articles)
            {
                Assert.True(s.GiveItem(item, 1), item);
                (int view, int slot) = new[] { ViewId.BagItems, ViewId.BagEquip, ViewId.BagArticle }
                    .SelectMany(v => (v == ViewId.BagItems ? s.Items : s.Bags[v]).Where(p => p.Value.Name == item).Select(p => (v, p.Key))).First();
                s.StallSell(view, slot, 1, 55);
                lots.Add(house.List("Letterseller", item, 0, 1, 70));
            }
            s.StartStall(0, "letters");
            Assert.True(s.StallOpen);
            return 0;
        });
        var scripts = new List<string>();
        asker.ScriptReceived += m => scripts.Add(m.Text);
        asker.Command("AskPostSellOpen");
        asker.Command("AskPostSellPageSearch");

        // the answers come in the order of the questions: once the quote is there, the search before it is done
        async Task Ask(string command, string what)
        {
            scripts.Clear();
            asker.Command(command);
            asker.Command("MarketPrices Quote " + Iron);
            Assert.True(await asker.PumpUntilAsync(() => scripts.Any(s => s.StartsWith("MarketQuote ", StringComparison.Ordinal)), Wait), "no answer to " + what);
        }
        IEnumerable<Dictionary<string, object>> Rows(int view) => asker.World.View(view)?.Items.Values.ToList() ?? [];
        string NameOf(object? key) => Context.Data.NameOf(key?.ToString() ?? "");
        async Task<Dictionary<string, HashSet<string>>> Find(string typed)
        {
            string joined = typed.Replace(' ', '\u0003');
            var found = new Dictionary<string, HashSet<string>>();
            await Ask("MarketPrices Search " + typed, "market " + typed);
            string[] items = scripts.First(s => s.StartsWith("MarketItems ", StringComparison.Ordinal)).Split(' ');
            found["market"] = Enumerable.Range(0, int.Parse(items[1])).Select(i => NameOf(items[2 + 2 * i])).ToHashSet();
            await Ask("FindSellItem " + joined, "stalls " + typed);
            found["stalls"] = Rows(ClientSession.FindBoothView).Where(r => r["StallPlayerName"]?.ToString() == "Letterseller").Select(r => NameOf(r["Name"])).ToHashSet();
            foreach ((string mode, string head) in new[] { ("auction", "0 "), ("auction, advanced", "1 0 0 0 ") })
            {
                await Ask("AskPostSellSearch " + head + joined, mode + " " + typed);
                found[mode] = Rows(ClientSession.AuctionResultsView).Select(r => NameOf(r["Name"])).ToHashSet();
            }
            return found;
        }

        try
        {
            foreach ((string language, string typed, string item) in new[]
            {
                ("tr", "Balık Ağı", Net), ("tr", "BALIK AĞI", Net), ("tr", "balik agi", Net), ("tr", "lık Ağ", Net),
                ("tr", "İkincil Şifa İksiri", Potion), ("tr", "ikincil şifa", Potion), ("tr", "ŞİFA İKSİRİ", Potion), ("tr", "Ayı Pençesi", Paw), ("tr", "PENÇESİ", Paw),
                ("zh", "生铁", Iron), ("zh", "熊掌", Paw), ("zh", "熊", Paw),
                ("de", "Bärentatze", Paw), ("de", "BÄRENT", Paw), ("de", "barentatze", Paw), ("de", "Roheisen", Iron),
                ("en", "Bear's Paw", Paw), ("en", "pig iron", Iron), ("tr", "Pig Iron", Iron), ("zh", "Bear's Paw", Paw),
            })
            {
                On("Letterasker", s => s.Language = language);
                foreach ((string where, HashSet<string> names) in await Find(typed))
                    Assert.True(names.Contains(Context.Data.NameOf(item)), $"{language} '{typed}' finds in {where}: {string.Join(", ", names)}");
            }

            // no word: the market has no suggestion, stalls and auction list everything
            Dictionary<string, HashSet<string>> all = await Find("");
            Assert.Empty(all["market"]);
            Assert.Equal(Articles.Length, all["stalls"].Count);
            Assert.NotEmpty(all["auction"]);

            // bytes that are no text: a lone lead byte, a cut Chinese letter, a lone follow byte, 0xFF, an overlong form
            foreach (string broken in new[] { "\u00C3", "\u00E7\u0094", "\u0085", "\u00A0", "\u00FF\u00FE", "\u00C0\u00AF", "Bal\u00C4", new string('\u00E7', 300) })
            {
                Dictionary<string, HashSet<string>> found = await Find(broken);
                output.WriteLine(string.Join(" ", broken.Take(4).Select(c => ((int)c).ToString("X2"))) + " -> " + string.Join(", ", found.Select(f => f.Key + " " + f.Value.Count)));
            }
            Assert.Contains(Context.Data.NameOf(Iron), (await Find("Pig Iron"))["auction"]);
        }
        finally
        {
            On("Letterseller", s => { s.StopStall(); foreach (AuctionLot lot in lots) house.Remove(lot); return 0; });
        }
    }

    [Fact]
    public void A_letter_whose_last_byte_looks_like_a_space_stays_whole()
    {
        // 堅 ends in 0x85, 栠 in 0xA0: both are white space to Trim before the bytes are read as UTF-8
        foreach (string typed in new[] { "堅", "栠", "ğı" })
            Assert.Equal(typed, TypedText.Of([.. Encoding.Latin1.GetString(Encoding.UTF8.GetBytes(typed)).Split(' ')]));
        Assert.Equal("Öl im Faß", TypedText.Of(["Öl\u0003im", "Faß "]));
        Assert.Equal("", TypedText.Of([]));
    }
}
