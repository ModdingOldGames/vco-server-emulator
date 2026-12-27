using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>A player's booth: the places the Eloquence outfits add, the 18 places in all, and the purchase list.</summary>
[Collection("server")]
public sealed class BoothTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Cloth = "IDName00003835"; // "Level 1 Cloth"
    private const string PeddlerMale = "IDName00000657";

    // Almanac 1.09 (2008), "Booth Slots +N"; men's and women's
    private static readonly (string Man, string Woman, int Slots)[] Outfits =
    [
        ("IDName00000657", "IDName00000658", 1), ("IDName00000669", "IDName00000670", 2), ("IDName00000679", "IDName00000680", 3),
        ("IDName00000687", "IDName00000688", 4), ("IDName00000697", "IDName00000698", 5), ("IDName00000709", "IDName00000710", 6),
        ("IDName00000721", "IDName00000722", 7), ("IDName00000733", "IDName00000734", 8), ("IDName00000745", "IDName00000746", 9),
        ("IDName00000757", "IDName00000758", 10),
    ];

    private readonly Dictionary<GameClient, List<string>> _notices = [];

    private GameData Data => fixture.Server!.Context.Data;

    private World World => fixture.Server!.Context.World;

    private static string Name(string account) => char.ToUpperInvariant(account[0]) + account[1..];

    private async Task<GameClient> JoinAsync(string account, string language = "en")
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret", Language = language });
        var notices = _notices[client] = [];
        client.SystemMessageReceived += m => { lock (notices) notices.Add(m.Text); };
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private T On<T>(string account, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(World.Sessions.First(s => s.Name == Name(account)));
    }

    private bool Heard(GameClient client, string text)
    {
        lock (_notices[client]) return _notices[client].Any(n => n.Contains(text, StringComparison.Ordinal));
    }

    private static int SlotOf(ClientSession s, int view, string item) => s.Bags[view].First(p => p.Value.Name == item).Key;

    [ClientInstallFact]
    public void The_ten_eloquence_outfits_carry_the_almanacs_slots()
    {
        foreach ((string man, string woman, int slots) in Outfits)
            foreach (string outfit in new[] { man, woman })
            {
                Assert.Equal((slots, slots), (ItemCatalog.Number(outfit, "AddStallSellMax"), ItemCatalog.Number(outfit, "AddStallBuyMax")));
                Assert.Equal(1 + 10 * (slots - 1), ItemCatalog.Number(outfit, "NeedSkillLevel"));
            }
        Assert.Equal(20, ItemCatalog.Names.Count(n => ItemCatalog.Number(n, "AddStallSellMax") != 0));
    }

    [ClientInstallFact]
    public async Task An_outfit_adds_booth_places_only_while_it_is_worn_and_after_a_new_login()
    {
        string[] five = [Cloth, "IDName00003823", "IDName00003846", "IDName00003406", "IDName00003703"];
        using (GameClient client = await JoinAsync("itboothdress"))
        {
            On("itboothdress", s =>
            {
                Assert.Equal((4, 4), (s.StallSellLimit, s.StallBuyLimit));
                s.GrantSkill("SKILL_SPEECHCRAFT", 5);
                string dress = CharacterSex.IsFemale(s.Character) ? "IDName00000658" : PeddlerMale;
                Assert.True(s.GiveItem(dress, 1));
                s.MoveGear(ViewId.BagEquip, SlotOf(s, ViewId.BagEquip, dress));
                Assert.Equal((5, 5), (s.StallSellLimit, s.StallBuyLimit));
                for (int i = 0; i < 5; i++)
                {
                    s.CheckStallBuy(i + 1, five[i]);
                    s.StallBuy(i + 1, 1, 10);
                }
                s.StartStall(0, "dress");
                Assert.True(s.StallOpen);
                int worn = s.Bags[ViewId.Equipped].First(p => p.Value.Name == dress).Key;
                s.MoveGear(ViewId.Equipped, worn);
                Assert.Equal(4, s.StallBuyLimit);
                Assert.Equal(5, s.StallWants.Count); // the open booth keeps its list
                s.StopStall();
                s.StartStall(0, "too many");
                Assert.False(s.StallOpen);
                s.CancelStallItem(5);
                s.StartStall(0, "four");
                Assert.True(s.StallOpen);
                Assert.Equal(4, s.StallWants.Count);
                s.StopStall();
                s.MoveGear(ViewId.BagEquip, SlotOf(s, ViewId.BagEquip, dress));
                s.Save();
                return 0;
            });
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "Your booth now takes 4 articles to sell and 4 to buy."), Wait), "no word about the list");
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("StallSellMax") == 5 && client.World.Self.Int("StallBuyMax") == 5, Wait), "the limits did not reach the client");
        }
        await Task.Delay(500);
        using GameClient again = await JoinAsync("itboothdress");
        Assert.True(await again.PumpUntilAsync(() => again.World.Self.Int("StallSellMax") == 5 && again.World.Self.Int("StallBuyMax") == 5, Wait), "a saved captain lost the places");
    }

    [ClientInstallFact]
    public async Task A_purchase_list_pays_checks_purse_and_bag_and_reports_at_the_end()
    {
        using GameClient owner = await JoinAsync("itboothowner");
        using GameClient seller = await JoinAsync("itboothseller");
        On("itboothowner", s =>
        {
            s.SetMoney(100);
            s.CheckStallBuy(1, Cloth);
            s.StallBuy(1, 9, 30);
            s.StartStall(0, "linen wanted");
            Assert.True(s.StallOpen);
            return 0;
        });
        void Sell(int amount) => On("itboothseller", s =>
        {
            ClientSession booth = World.Sessions.First(o => o.Name == Name("itboothowner"));
            if (!s.BrowsingStall) s.OnPlayerClicked(booth, 0);
            int view = s.Bags.First(b => b.Value.Values.Any(i => i.Name == Cloth)).Key;
            s.SellToStall(view, SlotOf(s, view, Cloth), amount);
            return 0;
        });
        On("itboothseller", s => { s.SetMoney(0); return s.GiveItem(Cloth, 9) ? 0 : throw new InvalidOperationException("no room"); });
        Sell(3); // 90 of 100
        Assert.Equal((10, 90), (On("itboothowner", s => s.Money), On("itboothseller", s => s.Money)));
        Sell(1); // 30 of 10
        Assert.True(await owner.PumpUntilAsync(() => Heard(owner, "wanted to sell you 1 x Level 1 Cloth, but you do not have the 30 silver."), Wait), "the owner was not told about his purse");
        Assert.True(await seller.PumpUntilAsync(() => Heard(seller, "does not have enough money"), Wait), "the seller was not told");
        Assert.Equal((10, 90), (On("itboothowner", s => s.Money), On("itboothseller", s => s.Money)));
        On("itboothowner", s => { s.StopStall(); return 0; });
        Assert.True(await owner.PumpUntilAsync(() => Heard(owner, "Your booth bought 3 x Level 1 Cloth for 90 silver.") && Heard(owner, "0 silver earned, 90 silver spent."), Wait), "no account of the booth");
        // nothing lost: three pieces in the bag, six still wanted
        Assert.Equal(3, On("itboothowner", s => s.Bags.Values.SelectMany(b => b.Values).Where(i => i.Name == Cloth).Sum(i => i.Amount)));
    }

    [ClientInstallFact]
    public async Task The_purchase_list_takes_only_articles_of_the_bag_within_limits_and_places()
    {
        using GameClient client = await JoinAsync("itboothlist");
        On("itboothlist", s =>
        {
            string goods = Data.Items.Goods.Keys.First(k => ItemCatalog.Text(k, "GoodsType") == "Trade Goods" && k != FoundGoods.Wool);
            s.CheckStallBuy(1, goods);
            s.CheckStallBuy(1, Cloth);
            s.StallBuy(1, 10_000, 1);
            s.StallBuy(1, 9999, 300_000);
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "That cannot be sold in a booth.") && Heard(client, "A booth buys at most 9999 of an article"), Wait), "no refusal");
        On("itboothlist", s =>
        {
            // Vendition 10 and the first outfit: 14 to buy and 14 to sell, 18 places in all
            s.GrantSkill("SKILL_SPEECHCRAFT", 100);
            s.Character.UniqueSkills.Add(new() { Key = "US_STALL", Level = 10 });
            string[] wanted = Data.Items.Goods.Keys.Where(k => ClientSession.BoothArticle(s.Context, k) && Data.NameOf(k) != k).Take(14).ToArray();
            for (int i = 0; i < 14; i++) s.CheckStallBuy(i + 1, wanted[i]);
            string[] tools = ["IDName00003397", "IDName00003400", "IDName00003403", "IDName00003406", "IDName00003703"];
            foreach (string tool in tools)
            {
                Assert.True(s.GiveItem(tool, 1));
                int view = s.Bags.First(b => b.Key != ViewId.Equipped && b.Value.Values.Any(i => i.Name == tool)).Key;
                s.StallSell(view, SlotOf(s, view, tool), 1, 50);
            }
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "The booth has 18 places in all"), Wait), "no word about the places");
    }

    [ClientInstallTheory]
    [InlineData("en", "level 1 cloth", "IDName00003835")]
    [InlineData("de", "", "IDName00003835")]
    [InlineData("fr", "", "IDName00003835")]
    [InlineData("es", "", "IDName00003835")]
    [InlineData("tr", "", "IDName00003835")]
    [InlineData("zh", "", "IDName00003835")]
    public async Task An_article_to_buy_is_found_by_its_name_in_the_players_language(string language, string words, string key)
    {
        using GameClient client = await JoinAsync("itboothfind" + language, language);
        if (words.Length == 0) words = On("itboothfind" + language, s => s.Text.Translate(Data.NameOf(key)));
        if (language != "en") Assert.NotEqual(Data.NameOf(key), words);
        string answer = "";
        client.ScriptReceived += m => { if (m.Text.StartsWith("BoothArticles ", StringComparison.Ordinal)) answer = m.Text; };
        for (int i = 0; i < 150 && (answer.Length == 0 || answer == "BoothArticles -1"); i++)
        {
            answer = "";
            client.Command("BoothFind " + words);
            await client.PumpUntilAsync(() => answer.Length > 0, TimeSpan.FromSeconds(5));
            if (answer == "BoothArticles -1") await Task.Delay(200);
        }
        Assert.Contains(key, answer.Split(' '));
    }
}
