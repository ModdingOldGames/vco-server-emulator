using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The dye window (ClientSession.OpenDye): both pages go to the client with each pattern's price, the dyes and cloth it
/// takes and how many the captain has in the bag and the ship's hold together; dyes in the bag and the hold are used; the
/// starter ship may be painted; the shipyard's old "Change the sails" menu (silver, no dye) is gone, and so are its dyes:
/// alchemists and item sellers of the Almanac's cities sell them.
/// </summary>
[Collection("server")]
public sealed class DyeWindowTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string BlackDye = "IDName00000914", Cloth1 = "IDName00003835";
    private readonly ServerFixture _fixture;

    public DyeWindowTests(ServerFixture fixture) => _fixture = fixture;

    private T OnServer<T>(Func<ServerContext, T> action)
    {
        ServerContext context = _fixture.Server!.Context;
        lock (context.World.Sync) return action(context);
    }

    [ClientInstallFact]
    public async Task The_dye_window_lists_both_pages_counts_the_hold_and_takes_the_dye_from_it()
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itdyewindow", Password = "secret" });
        using var _ = client;
        var scripts = new List<string>();
        var messages = new List<string>();
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        client.SystemMessageReceived += m => { lock (messages) messages.Add(m.Text); };
        await client.JoinAsync("Itdyewindow");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        ClientSession s = OnServer(context => context.World.FindPlayer("Itdyewindow")!);
        int dock = OnServer(context => context.Data.Npcs.Values.First(npc => npc.Name == "Shipyard Boss" && npc.Scene / 1000 == 1024).Scene);
        client.Say("/go " + dock);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == dock && client.World.Self.MoveCount > 0, Wait), "not at the shipyard");
        // the scene change is settled on the server too (the port is recorded) before the window opens
        Assert.True(await client.PumpUntilAsync(() => OnServer(_ => s.Scene == dock && s.InWorld), Wait), "the server has the captain elsewhere");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        OnServer(context =>
        {
            s.SetMoney(100_000);
            // three black dyes and the cloth in the ship's hold, a fourth dye and one more in the bag
            var hold = s.Bags[ViewId.ShipArticle];
            int slot = Enumerable.Range(1, 200).First(i => !hold.ContainsKey(i));
            hold[slot] = new ItemStack { Name = BlackDye, Photo = context.Data.PhotoOf(BlackDye), Amount = 3 };
            hold[slot + 1] = new ItemStack { Name = Cloth1, Photo = context.Data.PhotoOf(Cloth1), Amount = 4 };
            var bag = s.Bags[ViewId.BagArticle];
            bag[Enumerable.Range(1, 200).First(i => !bag.ContainsKey(i))] = new ItemStack { Name = BlackDye, Photo = context.Data.PhotoOf(BlackDye), Amount = 2 };
            s.OpenDye(context.Data.Npcs.Values.First(npc => npc.Name == "Shipyard Boss" && npc.Scene == dock).Id);
            return 0;
        });
        bool Got(string start) { lock (scripts) return scripts.Any(t => t.StartsWith(start, StringComparison.Ordinal)); }
        Assert.True(await client.PumpUntilAsync(() => Got("ShowDyeShip"), Wait), "no dye window");
        string[] black;
        lock (scripts) black = scripts.Last(t => t.StartsWith("DyeShipRow 1 2920003 ", StringComparison.Ordinal)).Split(' ');
        // DyeShipRow page key value price item need have photo label [item need have photo]: 4 black dyes, 4 cloth of the
        // starter ship's level (1)
        Assert.Equal((BlackDye, "4", "5"), (black[5], black[6], black[7]));
        Assert.Equal((Cloth1, "4", "4"), (black[10], black[11], black[12]));
        lock (scripts) Assert.Contains(scripts, t => t.StartsWith("DyeShipList 1 ", StringComparison.Ordinal));
        string hull;
        lock (scripts) hull = scripts.Last(t => t.StartsWith("DyeShipRow 0 ", StringComparison.Ordinal));
        Assert.Equal(7, (hull.Split(' ').Length - 10) / 4 + 1);

        client.Command("SailDye 2920003");
        Assert.True(await client.PumpUntilAsync(() => OnServer(_ => s.Character.SailCloth) == 2920003, Wait), "the black sails were not bent on: " + string.Join(" | ", messages.TakeLast(4)));
        Assert.Equal(1, OnServer(_ => s.Bags[ViewId.BagArticle].Values.Concat(s.Bags[ViewId.ShipArticle].Values).Where(i => i.Name == BlackDye).Sum(i => i.Amount)));
        Assert.Equal(0, OnServer(_ => s.Bags[ViewId.BagArticle].Values.Concat(s.Bags[ViewId.ShipArticle].Values).Where(i => i.Name == Cloth1).Sum(i => i.Amount)));
        Assert.True(await client.PumpUntilAsync(() => Got("DyeShipDone"), Wait), "the window was not refreshed");

        // the old sail menu (silver, no dye) is gone from the shipyard
        Assert.False(OnServer(_ => s.ChooseShipyardOption(0, ShipyardOption.FirstSail)), "the old sail cloth option still works");
    }

    [ClientInstallFact]
    public void Dyes_and_paint_are_sold_by_the_almanacs_alchemists_and_item_sellers_not_at_shipyards()
    {
        string[] dyes = ["IDName00000914", "IDName00000916", "IDName00000917", "IDName00000918", "IDName00000919", "IDName00000920", "IDName00000921"];
        OnServer(context =>
        {
            Assert.DoesNotContain(ShipCatalog.Load(context.Settings).Supplies, supply => supply.Sold && dyes.Contains(supply.Item));
            Assert.Equal(20000, context.Data.ShopPriceOf("IDName00000918"));
            Assert.All(dyes.Where(d => d != "IDName00000918"), d => Assert.Equal(5000, context.Data.ShopPriceOf(d)));
            Assert.True(context.Data.PriceOf("IDName00000919") < 200, "the buy-back base must stay low");
            var sellers = context.Data.Npcs.Values.Where(npc => npc.Shop != null && npc.Shop.Values.Any(tab => tab.Any(dyes.Contains))).ToList();
            Assert.All(sellers, npc => Assert.Contains(npc.Name, new[] { "Alchemist", "Items Store", "Black Market Merchant" }));
            // Seville (Almanac 1.09 dyes.csv: every colour and Paint), Athens (Red only)
            Assert.Contains(sellers, npc => npc.Scene / 1000 == 1012 && dyes.All(d => npc.Shop!.Values.Any(tab => tab.Contains(d))));
            Assert.Contains(sellers, npc => npc.Scene / 1000 == 1024 && npc.Shop!.Values.Any(tab => tab.Contains("IDName00000919")));
            Assert.DoesNotContain(sellers, npc => npc.Scene / 1000 == 1024 && npc.Shop!.Values.Any(tab => tab.Contains("IDName00000916")));
            return 0;
        });
    }
}
