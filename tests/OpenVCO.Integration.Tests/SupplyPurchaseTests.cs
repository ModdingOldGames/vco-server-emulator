using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Player report on rc11: provisions came at most 99 to a purchase. Provisions and ammunition now go up to 10,000 at once,
/// as far as the purse and the hold reach; everything else stays at 99.
/// </summary>
[Collection("server")]
public sealed class SupplyPurchaseTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Provisions = ClientSession.ProvisionItem;
    private const string Potion = "NEW_004";

    private readonly ServerFixture _fixture;
    public SupplyPurchaseTests(ServerFixture fixture) => _fixture = fixture;

    private sealed record Buyer(GameClient Client, ClientSession Session, List<string> Scripts, List<string> Messages);

    private async Task<Buyer> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        List<string> scripts = [], messages = [];
        client.ScriptReceived += message => scripts.Add(message.Text);
        client.SystemMessageReceived += message => messages.Add(message.Text);
        string name = account[..1].ToUpperInvariant() + account[1..];
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return new Buyer(client, OnServer(() => _fixture.Server!.Context.World.FindPlayer(name)!), scripts, messages);
    }

    private T OnServer<T>(Func<T> action)
    {
        lock (_fixture.Server!.Context.World.Sync) return action();
    }

    private static int Aboard(ClientSession s) => s.Bags[ViewId.ShipArticle].Values.Where(i => i.Name == Provisions).Sum(i => i.Amount);

    private async Task<int> OfferedAsync(Buyer buyer, int view, int index)
    {
        buyer.Scripts.Clear();
        OnServer(() => view is SeaPackets.YardAmmunitionView ? buyer.Session.AskShipyard(view, index) : buyer.Session.AskToBuy(view, index));
        Assert.True(await buyer.Client.PumpUntilAsync(() => buyer.Scripts.Any(s => s.StartsWith("BuyInfo ")), Wait), "no offer");
        return int.Parse(buyer.Scripts.Last(s => s.StartsWith("BuyInfo ")).Split(' ')[4]);
    }

    [ClientInstallFact]
    public async Task Provisions_are_sold_as_far_as_the_hold_and_the_purse_reach()
    {
        Buyer buyer = await JoinAsync("itsupplya");
        using GameClient client = buyer.Client;
        ClientSession s = buyer.Session;
        OnServer(() =>
        {
            s.OpenShop(new Dictionary<int, List<string>> { [ViewId.ShopItem] = [Provisions, Potion] });
            s.SetMoney(5_000_000);
            return 0;
        });

        // the purse is full: the hold ends the amount
        int free = OnServer(() => (int)((s.ShipLoadMax - s.ShipLoad) / 0.1f));
        Assert.True(free > 1000, $"the starter ship has room for {free} only");
        int most = await OfferedAsync(buyer, ViewId.ShopItem, 1);
        Assert.Equal(Math.Min(free, 10_000), most);
        // other articles stay at 99
        Assert.Equal(99, await OfferedAsync(buyer, ViewId.ShopItem, 2));

        // nothing for amounts that are no amounts, and none beyond the offer
        int aboard = OnServer(() => Aboard(s)), money = OnServer(() => s.Money);
        foreach (int amount in new[] { 0, -5, int.MinValue, most + 1, int.MaxValue })
        {
            OnServer(() => s.BuyFromShop(ViewId.ShopItem, 1, amount));
            Assert.Equal(aboard, OnServer(() => Aboard(s)));
            Assert.Equal(money, OnServer(() => s.Money));
        }

        // the purse ends it
        await OfferedAsync(buyer, ViewId.ShopItem, 1);
        int price = int.Parse(buyer.Scripts.Last(t => t.StartsWith("BuyInfo ")).Split(' ')[3]);
        OnServer(() => { s.SetMoney(price * 500 + price - 1); return 0; });
        Assert.Equal(500, await OfferedAsync(buyer, ViewId.ShopItem, 1));

        // all the hold takes, in one purchase, for exactly the price
        OnServer(() => { s.SetMoney(5_000_000); return 0; });
        OnServer(() => s.BuyFromShop(ViewId.ShopItem, 1, most));
        Assert.Equal(aboard + most, OnServer(() => Aboard(s)));
        Assert.Equal(5_000_000 - (long)price * most, OnServer(() => (long)s.Money));
        Assert.True(OnServer(() => s.ShipLoad <= s.ShipLoadMax), "the hold is over its limit");
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.ShipArticle)?.Items.Values
            .Any(i => Equals(i["Name"], Provisions) && Convert.ToInt32(i["Amount"]) == aboard + most) == true, Wait), "the client does not show them");

        // a full hold says so
        OnServer(() => s.AskToBuy(ViewId.ShopItem, 1));
        Assert.True(await client.PumpUntilAsync(() => buyer.Messages.Any(t => t.StartsWith("Your ship cannot carry 1 x ")), Wait), "nothing about the full hold");

        // selling them back gains nothing
        int slot = OnServer(() => s.Bags[ViewId.ShipArticle].First(p => p.Value.Name == Provisions).Key);
        OnServer(() => s.SellToShop(ViewId.ShopItem, ViewId.ShipArticle, slot, most));
        Assert.True(OnServer(() => s.Money) <= 5_000_000, "buying and selling provisions made money");
    }

    [ClientInstallFact]
    public async Task Ammunition_goes_up_to_ten_thousand_rounds()
    {
        Buyer buyer = await JoinAsync("itsupplyb");
        using GameClient client = buyer.Client;
        ClientSession s = buyer.Session;
        int dock = OnServer(() => _fixture.Server!.Context.Data.Npcs.Values.First(n => n.Name == "Shipyard Boss" && n.Scene / 1000 == 1024).Scene);
        client.Say("/go " + dock);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == dock && client.World.Self.MoveCount > 0, Wait), "not at the shipyard");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300)); // the scene settles, as in the other shipyard tests
        OnServer(() =>
        {
            s.TalkingTo = _fixture.Server!.Context.Data.Npcs.Values.First(n => n.Name == "Shipyard Boss" && n.Scene == s.Scene).Id;
            s.SetMoney(50_000_000);
            s.OpenShipyard();
            return 0;
        });
        const int View = SeaPackets.YardAmmunitionView;
        Assert.True(await client.PumpUntilAsync(() => client.World.View(View)?.Items.Count > 0, Wait), "no ammunition shelf");
        int index = client.World.View(View)!.Items.Keys.Min();
        string name = client.World.View(View)!.Items[index]["Name"].ToString()!;
        var kind = OnServer(() => SeaWorld.Of(_fixture.Server!.Context).Data.FindAmmunition(name)!);
        int lot = Math.Max(1, kind.Lot), had = OnServer(() => s.Character.Ammunition!.GetValueOrDefault(name));

        Assert.Equal(10_000 / lot, await OfferedAsync(buyer, View, index));
        OnServer(() => s.ShipyardBuy(View, index, int.MaxValue));
        int rounds = 10_000 / lot * lot;
        Assert.Equal(had + rounds, OnServer(() => s.Character.Ammunition!.GetValueOrDefault(name)));
        Assert.Equal(50_000_000L - (long)kind.Price * rounds, OnServer(() => (long)s.Money));

        // a purse that is too small buys nothing
        OnServer(() => { s.SetMoney(kind.Price * lot - 1); return 0; });
        OnServer(() => s.ShipyardBuy(View, index, 500));
        Assert.Equal(had + rounds, OnServer(() => s.Character.Ammunition!.GetValueOrDefault(name)));
        Assert.Equal(kind.Price * lot - 1, OnServer(() => s.Money));

        // OpenVCO names the kind behind the numbers: another one on that place is refused, the right one bought by the lot
        OnServer(() => { s.SetMoney(kind.Price * lot * 2); return 0; });
        buyer.Messages.Clear();
        client.Command(TextCommands.Buy(View, index, 2) + " " + Potion);
        Assert.True(await client.PumpUntilAsync(() => buyer.Messages.Any(m => m.Contains("no longer in this slot")), Wait), "another article was not refused");
        Assert.Equal(kind.Price * lot * 2, OnServer(() => s.Money));
        client.Command(TextCommands.Buy(View, index, 2) + " " + name);
        Assert.True(await client.PumpUntilAsync(() => OnServer(() => s.Money) == 0, Wait), "the named kind was refused");
        Assert.Equal(had + rounds + 2 * lot, OnServer(() => s.Character.Ammunition!.GetValueOrDefault(name)));
    }
}
