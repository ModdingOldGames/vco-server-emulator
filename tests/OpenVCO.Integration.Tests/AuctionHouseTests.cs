using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The auction house end to end with a 0.70 headless client sending the words dlgLeaveExchange sends (rc10 player report: "I
/// see items there for sale but I can't sell or buy"): buying a bot's lot from the Buy page, consigning a bag article through
/// the sale slot, taking a lot back, the lot expiring, and the [Prompt] refusals that say why something fails.
/// </summary>
[Collection("server")]
public sealed class AuctionHouseTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<SystemTextMessage>> _notices = new();

    public AuctionHouseTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private Systems070Directory House => Systems070Directory.Of(Context);

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070,
        });
        var notices = new List<SystemTextMessage>();
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message); };
        _notices[client] = notices;
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        Assert.True(await client.PumpUntilAsync(() => Find(account) != null, Wait), "no session");
        return client;
    }

    private ClientSession? Find(string account)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private T OnServer<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(Find(client.Options.Account)!);
    }

    private void Forget(GameClient client)
    {
        lock (_notices[client]) _notices[client].Clear();
    }

    private Task<bool> HearAsync(GameClient client, string fragment, SystemMessageKind? kind = null) =>
        client.PumpUntilAsync(() =>
        {
            lock (_notices[client]) return _notices[client].Any(m => (kind == null || m.Kind == kind) && m.Text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
        }, Wait);

    private void Dump(GameClient client)
    {
        lock (_notices[client]) _output.WriteLine(string.Join(" | ", _notices[client].Select(m => $"{m.Kind}: {m.Text}")));
    }

    private static TextRow? Row(GameClient client, int table, Func<TextRow, bool> match) =>
        client.World.TextTables.Owners(table).SelectMany(owner => client.World.TextTables.Rows(table, owner)).FirstOrDefault(match);

    private static async Task Pump(GameClient client, int ms = 500) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private void Clear(string seller)
    {
        lock (World.Sync)
            foreach (AuctionLot lot in House.Lots.Where(l => l.Seller.Equals(seller, StringComparison.OrdinalIgnoreCase)).ToList()) House.Remove(lot);
    }

    [Client070InstallFact]
    public async Task A_player_buys_part_of_a_bot_lot_from_the_buy_page_and_is_told_when_silver_is_short()
    {
        using GameClient buyer = await JoinAsync("ahbuyer");
        const string bot = "ahbotseller";
        string item = "NEW_004";
        // as ActivitySimulator.ListAtAuction lists a bot's articles: unsaved, the bot's own asking price
        AuctionLot lot = OnServer(buyer, _ => House.List(bot, item, Context.Data.PhotoOf(item), 5, 1_200, 24, listedAt: GameClock.UnixSeconds, save: false));
        try
        {
            buyer.Command("AskPostSellOpen");
            buyer.Command("AskPostSellPageSearch");
            string word = Context.Data.NameOf(item).Split(' ')[0];
            buyer.Command("AskPostSellSearch 0 " + word);
            TextRow? Mine() => Row(buyer, 40, r => r.Cell(6) == bot);
            Assert.True(await buyer.PumpUntilAsync(() => Mine() != null, Wait), "the bot's lot is not on the Buy page");
            int index = Mine()!.IntCell(0);
            Assert.Equal(item, buyer.World.View(ClientSession.AuctionResultsView)!.Items[index]["Name"]);

            // no row chosen: the window's Buy button sends no index the page knows
            Forget(buyer);
            buyer.Command("AskPostSellBuy 0 1");
            Assert.True(await HearAsync(buyer, "Choose a lot", SystemMessageKind.Prompt), "no prompt for a missing choice");

            // short of silver: a [Prompt] that says how much it costs and what the player has
            OnServer(buyer, s => { s.SetMoney(1_000); return 0; });
            Forget(buyer);
            buyer.Command($"AskPostSellBuy {index} 2");
            Assert.True(await HearAsync(buyer, "Not enough silver", SystemMessageKind.Prompt), "no prompt for short silver");
            Dump(buyer);
            lock (_notices[buyer]) Assert.Contains(_notices[buyer], m => m.Text.Contains("2,400") && m.Text.Contains("1,000"));
            Assert.Equal(5, lot.Amount);

            OnServer(buyer, s => { s.SetMoney(10_000); return 0; });
            buyer.Command($"AskPostSellBuy {index} 2");
            Assert.True(await HearAsync(buyer, "You buy 2"), "not bought");
            Assert.Equal(7_600, OnServer(buyer, s => s.Money));
            Assert.Equal(2, OnServer(buyer, s => s.OwnedAnywhereOf(item)));
            Assert.Equal(3, lot.Amount);
            Assert.True(await buyer.PumpUntilAsync(() => Mine()?.Cell(4) == "3", Wait), "the row does not show 3 left");

            // the rest of the lot sells out and leaves the page; buying it again is refused with a reason
            OnServer(buyer, s => { s.SetMoney(10_000); return 0; });
            buyer.Command($"AskPostSellBuy {index} 9");
            Assert.True(await HearAsync(buyer, "You buy 3"), "the rest not bought");
            Assert.DoesNotContain(lot, House.Lots);
            Forget(buyer);
            buyer.Command($"AskPostSellBuy {index} 1");
            Assert.True(await buyer.PumpUntilAsync(() =>
            {
                lock (_notices[buyer]) return _notices[buyer].Any(m => m.Kind == SystemMessageKind.Prompt && (m.Text.Contains("gone") || m.Text.Contains("Choose a lot")));
            }, Wait), "no prompt for a sold lot");
        }
        finally
        {
            Clear(bot);
        }
    }

    [Client070InstallFact]
    public async Task A_player_consigns_a_bag_article_takes_it_back_and_a_listed_lot_expires_by_parcel()
    {
        using GameClient seller = await JoinAsync("ahseller");
        Clear("ahseller");
        try
        {
            int slot = OnServer(seller, s =>
            {
                Assert.True(s.GiveItem("NEW_004", 4));
                return s.Items.First(p => p.Value.Name == "NEW_004").Key;
            });
            seller.Command("AskPostSellOpen");
            seller.Command("AskPostSellPageSell");
            Assert.True(await seller.PumpUntilAsync(() => seller.World.View(40) != null && seller.World.View(41) != null, Wait), "no auction views");

            // Sell with an empty sale slot: the reason, not silence
            Forget(seller);
            seller.Command("AskPostSellSell 3 500 24");
            Assert.True(await HearAsync(seller, "sale slot first", SystemMessageKind.Prompt), "no prompt for an empty sale slot");

            // the client's drop on the sale slot: "AskPostSellPut view index"
            seller.Command($"AskPostSellPut {ViewId.BagItems} {slot}");
            Assert.True(await seller.PumpUntilAsync(() => Equals(seller.World.View(40)?.Items.GetValueOrDefault(1)?.GetValueOrDefault("Name"), "NEW_004"), Wait), "not in the sale slot");

            // a price typed with a thousands separator, and one that is not a number
            Forget(seller);
            seller.Command("AskPostSellSell 3 abc 24");
            Assert.True(await HearAsync(seller, "whole number", SystemMessageKind.Prompt), "no prompt for a bad price");
            Assert.Equal(4, OnServer(seller, s => s.OwnedAnywhereOf("NEW_004")));
            seller.Command("AskPostSellSell 3 12,000 24");
            Assert.True(await seller.PumpUntilAsync(() => Row(seller, 41, r => r.Key == "1") != null, Wait), "no own lot row");
            Assert.Equal("12000", Row(seller, 41, r => r.Key == "1")!.Cell(3));
            Assert.Equal(0, OnServer(seller, s => s.OwnedAnywhereOf("NEW_004")));

            // take it back: right-click on the lot's icon sends AskPostSellUnSell Index
            seller.Command("AskPostSellUnSell 1");
            Assert.True(await HearAsync(seller, "take your"), "not taken back");
            Assert.Equal(4, OnServer(seller, s => s.OwnedAnywhereOf("NEW_004")));
            Assert.DoesNotContain(House.Lots, l => l.Seller.Equals("ahseller", StringComparison.OrdinalIgnoreCase));
            Assert.True(await seller.PumpUntilAsync(() => Row(seller, 41, r => r.Key == "1") == null, Wait), "the own lot row stays");
            Forget(seller);
            seller.Command("AskPostSellUnSell 1");
            Assert.True(await HearAsync(seller, "own lots", SystemMessageKind.Prompt), "no prompt for a missing lot");

            // list again through the cursor path (pick up in the bag, click the sale slot), then let it expire
            slot = OnServer(seller, s => s.Items.First(p => p.Value.Name == "NEW_004").Key);
            seller.Command($"Select {ViewId.BagItems} 0 {slot}");
            await Pump(seller);
            seller.Command("Select 40 0 1");
            Assert.True(await seller.PumpUntilAsync(() => Equals(seller.World.View(40)?.Items.GetValueOrDefault(1)?.GetValueOrDefault("Name"), "NEW_004"), Wait), "not in the sale slot (cursor)");
            seller.Command("AskPostSellSell 3 900 24");
            Assert.True(await HearAsync(seller, "Lot "), "not listed");
            lock (World.Sync)
            {
                House.Lots.First(l => l.Seller.Equals("ahseller", StringComparison.OrdinalIgnoreCase)).ExpiresAt = 1;
                Assert.Equal(1, House.ExpireLots());
            }
            Assert.Contains(OnServer(seller, s => s.Character.Parcels), p => p.Item.Name == "NEW_004" && p.Item.Amount == 4 && p.Sender == "Auction House");
            Assert.True(await HearAsync(seller, "did not sell"), "no expiry notice");
        }
        finally
        {
            seller.Command("AskPostSellClose");
            Clear("ahseller");
        }
    }

    [Client070InstallFact]
    public async Task A_quest_article_is_refused_at_the_sale_slot_with_a_reason()
    {
        using GameClient seller = await JoinAsync("ahquest");
        string? quest = ItemCatalog.Names.FirstOrDefault(n => ItemCatalog.Text(n, "GoodsType") == "Task" && Context.Data.NameOf(n) != n);
        Assert.NotNull(quest);
        int slot = OnServer(seller, s =>
        {
            Assert.True(s.GiveItem(quest!, 1));
            return s.Items.First(p => p.Value.Name == quest).Key;
        });
        seller.Command("AskPostSellOpen");
        Assert.True(await seller.PumpUntilAsync(() => seller.World.View(40) != null, Wait), "no auction views");
        Forget(seller);
        seller.Command($"AskPostSellPut {ViewId.BagItems} {slot}");
        Assert.True(await HearAsync(seller, "quest article", SystemMessageKind.Prompt), "no prompt for a quest article");
        await Pump(seller, 300);
        Assert.Null(seller.World.View(40)?.Items.GetValueOrDefault(1));
        Forget(seller);
        seller.Command("AskPostSellSell 3 100 24");
        Assert.True(await HearAsync(seller, "sale slot first", SystemMessageKind.Prompt), "listed anyway");
        Assert.DoesNotContain(House.Lots, l => l.Seller.Equals("ahquest", StringComparison.OrdinalIgnoreCase));
        seller.Command("AskPostSellClose");
    }
}
