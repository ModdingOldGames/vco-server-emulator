using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>SHOP-01 (tools on the Equipment tab), AUDIO-04 (coins at a purchase) and the healing sound (once a potion).</summary>
[Collection("server")]
public sealed class ShopToolsAndSoundsTests(ServerFixture fixture)
{
    private const string Shell = "IDName00004657", Coins = "PlaySound SE3006";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(8);
    private World World => fixture.Server!.Context.World;

    private async Task<(GameClient Client, List<string> Scripts)> Join(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        var scripts = new List<string>();
        client.ScriptReceived += m => scripts.Add(m.Text.Trim());
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.BagItems) != null, Wait));
        return (client, scripts);
    }

    private ClientSession Session(GameClient c) => World.Sessions.Single(s => s.Name.Equals(c.Options.Account, StringComparison.OrdinalIgnoreCase));

    /// <summary>Everything the server sent before this call has arrived afterwards.</summary>
    private async Task Settle(GameClient c, List<string> scripts, string mark)
    {
        lock (World.Sync) Session(c).Send(VoyageCentury.Core.Protocol.Packets.UiPackets.PlaySound(mark), "(test mark)");
        Assert.True(await c.PumpUntilAsync(() => scripts.Contains("PlaySound " + mark), Wait));
    }

    [Client070InstallFact]
    public void Every_shop_keeps_its_tools_on_the_equipment_tab()
    {
        int sold = 0;
        foreach (NpcDefinition npc in fixture.Server!.Context.Data.Npcs.Values)
            foreach ((int view, List<string> goods) in npc.Shop ?? [])
                foreach (string name in goods.Where(n => ItemCatalog.Text(n, "GoodsType") == "Tool"))
                {
                    if (view is not (ViewId.ShopEquip or ViewId.ShopMaterial or ViewId.ShopItem)) continue;
                    sold++;
                    Assert.True(view == ViewId.ShopEquip, $"{npc.Name} {npc.Id} (scene {npc.Scene}) sells {fixture.Server.Context.Data.NameOf(name)} on tab {view}");
                }
        Assert.True(sold > 100, $"only {sold} tools on sale");
    }

    [Client070InstallFact]
    public async Task A_purchase_sounds_once_however_many_pieces_and_a_refusal_never()
    {
        (GameClient c, List<string> scripts) = await Join("coinbuyer");
        using var _ = c;
        lock (World.Sync)
        {
            ClientSession s = Session(c);
            s.OpenShop(new() { [ViewId.ShopMaterial] = [Shell] });
            s.SetMoney(0);
            s.BuyFromShop(ViewId.ShopMaterial, 1, 1);   // no silver
            s.SetMoney(1_000_000);
            s.BuyFromShop(ViewId.ShopMaterial, 1, 0);   // nothing chosen
        }
        await Settle(c, scripts, "TEST1");
        Assert.DoesNotContain(Coins, scripts);
        lock (World.Sync)
        {
            ClientSession s = Session(c);
            Assert.True(s.BuyFromShop(ViewId.ShopMaterial, 1, 20));
            Assert.Equal(20, s.Owned(Shell));
        }
        await Settle(c, scripts, "TEST2");
        Assert.Single(scripts, Coins);
    }

    [Client070InstallFact]
    public async Task A_stall_purchase_sounds_for_the_buyer()
    {
        (GameClient seller, List<string> sellerScripts) = await Join("coinseller");
        (GameClient buyer, List<string> buyerScripts) = await Join("coinguest");
        using var _ = seller;
        using var __ = buyer;
        lock (World.Sync)
        {
            ClientSession owner = Session(seller), guest = Session(buyer);
            Assert.True(owner.GiveItem(Shell, 5));
            owner.StallSell(ViewId.BagArticle, owner.Bags[ViewId.BagArticle].First(p => p.Value.Name == Shell).Key, 5, 61);
            owner.SetMoney(10_000);
            owner.StartStall(0, "coin test");
            Assert.True(owner.StallOpen);
            guest.OnPlayerClicked(owner, 0);
            int slot = owner.StallOffers.Single().Slot;
            guest.SetMoney(0);
            guest.BuyFromStall(slot, 3);
            Assert.Equal(0, guest.Owned(Shell));
            guest.SetMoney(10_000);
            guest.BuyFromStall(slot, 3);
            Assert.Equal(3, guest.Owned(Shell));
        }
        await Settle(buyer, buyerScripts, "TEST1");
        await Settle(seller, sellerScripts, "TEST1");
        Assert.Single(buyerScripts, Coins);
        Assert.DoesNotContain(Coins, sellerScripts);   // his own sale notice (SaleGain) sounds
    }

    [Client070InstallFact]
    public async Task Another_potion_changes_the_healing_state()
    {
        (GameClient c, List<string> _) = await Join("coindrinker");
        using var __ = c;
        GameData data = fixture.Server!.Context.Data;
        const string potion = "IDName00003637";   // Low-level Healing Potion: heals little by little
        Assert.True(data.HealOf(potion) > 0 && !data.InstantOf(potion));
        lock (World.Sync)
        {
            ClientSession s = Session(c);
            s.SetHp(1);
            Assert.True(s.GiveItem(potion, 3));
            int had = s.Owned(potion);
            var seen = new List<int>();
            for (int i = 0; i < 3; i++)
            {
                Assert.True(s.UseItem(s.Items.First(p => p.Value.Name == potion).Key));
                seen.Add(Convert.ToInt32(s.Properties["HealCondition"]));
            }
            Assert.Equal(had - 3, s.Owned(potion));
            Assert.Equal([1, 2, 1], seen);
        }
    }

    [Fact]
    public void A_healing_state_is_heard_once_a_potion()
    {
        var cues = new ConditionCues();
        int sounds = 0, bursts = 0;
        // 10 s without, 20 s with one potion, a second one at 20 s, over at 40 s
        for (double t = 0; t < 50; t += 0.05)
        {
            int value = t < 10 ? 0 : t < 20 ? 1 : t < 40 ? 2 : 0;
            var hp = cues.Step(1, true, "HealCondition", "heal", value, t);
            var sp = cues.Step(1, true, "FreshCondition", "heal", value, t);
            cues.EndFrame();
            sounds += (hp.Sound ? 1 : 0) + (sp.Sound ? 1 : 0);
            bursts += (hp.Particles ? 1 : 0) + (sp.Particles ? 1 : 0);
        }
        Assert.Equal(2, sounds);
        Assert.InRange(bursts, 6, 9);
    }

    [Fact]
    public void A_state_that_was_there_already_is_silent()
    {
        var cues = new ConditionCues();
        // a login or a scene change: a new view (2 after 1); the state comes with it or a moment later, and then stays for an hour
        foreach ((long view, double from) in new[] { (1L, 0.0), (2L, 4000.0) })
            for (double t = from; t < from + 3600; t += 0.5)
            {
                Assert.False(cues.Step(view, true, "ToxicCondition", "toxic", t < from + 0.5 ? 0 : 1, t).Sound);
                cues.EndFrame();
            }
    }

    [Fact]
    public void A_buff_that_ends_and_comes_again_is_heard_again()
    {
        var cues = new ConditionCues();
        int sounds = 0;
        for (double t = 0; t < 30; t += 0.1)
        {
            cues.See(1, t);   // rows exist only while the buff lasts
            if (t is > 5 and < 10 or > 20 and < 25) sounds += cues.Step(1, true, "ZhongDu1", "toxic", 1, t).Sound ? 1 : 0;
            cues.EndFrame();
        }
        Assert.Equal(2, sounds);
    }

    [Fact]
    public void A_crowd_that_drinks_is_no_chorus()
    {
        var cues = new ConditionCues();
        int others = 0, own = 0;
        for (double t = 0; t < 12; t += 0.1)
        {
            for (int id = 2; id < 22; id++) others += cues.Step(id, false, "HealCondition", "heal", t > 5 + id * 0.1 ? 1 : 0, t).Sound ? 1 : 0;
            own += cues.Step(1, true, "HealCondition", "heal", t > 6 ? 1 : 0, t).Sound ? 1 : 0;
            cues.EndFrame();
        }
        Assert.Equal(1, others);
        Assert.Equal(1, own);
    }
}
