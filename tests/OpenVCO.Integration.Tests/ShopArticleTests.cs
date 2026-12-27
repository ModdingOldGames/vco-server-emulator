using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>A purchase or sale names its article: when another one lies in that place by then, nothing changes hands (Trader, 2026-12-26).</summary>
[Collection("server")]
public sealed class ShopArticleTests(ServerFixture fixture)
{
    private const string Low = "IDName00003655", Second = "IDName00004325", Alchemist = "IDName00003657";
    private const string Moved = "no longer in this slot";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private T On<T>(string name, Func<ClientSession, T> action)
    {
        var world = fixture.Server!.Context.World;
        lock (world.Sync) return action(world.FindPlayer(name)!);
    }

    private async Task<(GameClient Client, List<string> Said)> Join(string name)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name.ToLowerInvariant(), Password = "secret", DrawsItemModels = true });
        var said = new List<string>();
        client.SystemMessageReceived += m => said.Add(m.Text);
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagItems) != null, Wait), "not in the world");
        return (client, said);
    }

    private static int Has(ClientSession s, string item) => s.Items.Values.Where(i => i.Name == item).Sum(i => i.Amount);

    [Fact]
    public async Task A_shop_sells_only_the_article_the_question_named()
    {
        var (client, said) = await Join("Namedbuy");
        using (client)
        {
            On("Namedbuy", s => { s.Items.Clear(); s.SetMoney(100_000); s.OpenShop(new() { [ViewId.ShopItem] = [Low, Second] }); return 0; });
            client.Command(TextCommands.Buy(ViewId.ShopItem, 1, 2) + " " + Second); // the shelf changed under the question
            Assert.True(await client.PumpUntilAsync(() => said.Any(t => t.Contains(Moved)), Wait), "not refused");
            Assert.Equal((100_000, 0, 0), On("Namedbuy", s => (s.Money, Has(s, Low), Has(s, Second))));
            said.Clear();
            client.Command(TextCommands.Buy(ViewId.ShopItem, 9, 1) + " " + Low); // nothing there at all
            Assert.True(await client.PumpUntilAsync(() => said.Any(t => t.Contains(Moved)), Wait), "an empty place was not refused");
            client.Command(TextCommands.Buy(ViewId.ShopItem, 1, 2) + " " + Low);
            Assert.True(await client.PumpUntilAsync(() => On("Namedbuy", s => Has(s, Low)) == 2, Wait), "the named article was refused");
            client.Command(TextCommands.Buy(ViewId.ShopItem, 2, 1)); // the 0.70 client and the bots name nothing
            Assert.True(await client.PumpUntilAsync(() => On("Namedbuy", s => Has(s, Second)) == 1, Wait), "the plain command was refused");
        }
    }

    [Fact]
    public async Task A_shop_buys_only_the_article_the_question_named()
    {
        var (client, said) = await Join("Namedsell");
        using (client)
        {
            On("Namedsell", s =>
            {
                s.Items.Clear();
                s.Items[1] = new ItemStack { Name = Second, Amount = 3 };
                s.OpenShop(new() { [ViewId.ShopItem] = [Low] });
                return 0;
            });
            int silver = On("Namedsell", s => s.Money);
            client.Command(TextCommands.Sell(ViewId.ShopItem, ViewId.BagItems, 1, 3) + " " + Low);
            Assert.True(await client.PumpUntilAsync(() => said.Any(t => t.Contains(Moved)), Wait), "not refused");
            Assert.Equal((silver, 3), On("Namedsell", s => (s.Money, Has(s, Second))));
            client.Command(TextCommands.Sell(ViewId.ShopItem, ViewId.BagItems, 1, 3) + " " + Second);
            Assert.True(await client.PumpUntilAsync(() => On("Namedsell", s => Has(s, Second)) == 0, Wait), "the named article was refused");
            Assert.True(On("Namedsell", s => s.Money) > silver);
        }
    }

    /// <summary>A stall asks nothing first: the click itself buys.</summary>
    [Fact]
    public async Task A_stall_sells_only_the_article_that_was_clicked()
    {
        var (owner, _) = await Join("Namedstall");
        var (guest, said) = await Join("Namedguest");
        using (owner)
        using (guest)
        {
            On("Namedstall", s => { s.Items.Clear(); s.Items[2] = new ItemStack { Name = Second, Amount = 3 }; return 0; });
            owner.Command("StallSell 3 2 1 100");
            Assert.True(await owner.PumpUntilAsync(() => (owner.World.View(14)?.Items.Count ?? 0) == 1, Wait), "not on the stall");
            int slot = owner.World.View(14)!.Items.Keys.Single();
            On("Namedguest", s =>
            {
                ClientSession other = s.Context.World.FindPlayer("Namedstall")!;
                other.StartStall(0, "");
                s.SetMoney(1000);
                Assert.True(s.OnPlayerClicked(other, 0));
                return 0;
            });
            guest.Command(TextCommands.Buy(ViewId.Booth, slot, 1) + " " + Low);
            Assert.True(await guest.PumpUntilAsync(() => said.Any(t => t.Contains(Moved)), Wait), "not refused");
            Assert.Equal((1000, 0), On("Namedguest", s => (s.Money, Has(s, Second))));
            guest.Command(TextCommands.Buy(ViewId.Booth, slot, 1) + " " + Second);
            Assert.True(await guest.PumpUntilAsync(() => On("Namedguest", s => Has(s, Second)) == 1, Wait), "the clicked article was refused");
            Assert.Equal(900, On("Namedguest", s => s.Money));
        }
    }

    /// <summary>The medicine of Alchemy 44 cures like its twin, and no shop sells what it is made of or the medicine itself.</summary>
    [Fact]
    public async Task The_alchemists_Secondary_Antidote_cures_and_makes_no_trade_loop()
    {
        var (client, _) = await Join("Namedcure");
        using (client)
        {
            foreach (string medicine in new[] { Second, Alchemist })
            {
                On("Namedcure", s =>
                {
                    s.Items.Clear();
                    s.Items[1] = new ItemStack { Name = medicine, Amount = 2 };
                    Assert.True(s.ApplyBuff("ZhongDu1", 0, "test snake"));
                    s.UseItem(1);
                    Assert.False(s.HasBuff("ZhongDu1"), medicine + " did not cure");
                    Assert.Equal(1, Has(s, medicine));
                    return 0;
                });
            }
        }
        var context = fixture.Server!.Context;
        var recipe = RecipeBook.For(fixture.Server.Settings).ByName[Alchemist];
        var pricing = VoyageCentury.Core.Economy.MarketPricing.Of(context);
        Assert.False(pricing.ShopSells(Alchemist));
        Assert.All(recipe.Ingredients, i => Assert.False(pricing.ShopSells(i.Name), i.Name + " stands on a shelf"));
    }
}
