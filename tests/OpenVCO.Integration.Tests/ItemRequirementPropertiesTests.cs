using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The client draws the 0.70 grid's red "cannot use" mask on an item cell when the player does not meet the item's
/// requirements (OpenVCO2007Client ItemUsability). It checks what the server checks in MayWear / FitShipFitting, so every
/// requirement must reach it with the item: NeedSkill / NeedSkillLevel and NeedShipLevel were in the property table
/// already; NeedSex, NeedRank and NeedAnySkill / NeedAnySkillLevel are appended for it.
/// </summary>
[Collection("server")]
public sealed class ItemRequirementPropertiesTests
{
    private const string FemaleCasualDress = "IDName00000644"; // "European Female Casual Dress": NeedSex 1 from the name
    private const string RankItem = "IDName_XZB000001";        // NeedRank 3
    private const string AnySkillTool = "IDName00000761";      // NeedAnySkill mining / lumber / planting / fishing, level 11

    private readonly ServerFixture _fixture;

    public ItemRequirementPropertiesTests(ServerFixture fixture) => _fixture = fixture;

    [Theory]
    [InlineData("NeedSkill")]
    [InlineData("NeedSkillLevel")]
    [InlineData("NeedShipLevel")]
    [InlineData("NeedSex")]
    [InlineData("NeedRank")]
    [InlineData("NeedAnySkill")]
    [InlineData("NeedAnySkillLevel")]
    public void Requirement_properties_are_in_the_property_table(string name)
    {
        Assert.NotNull(_fixture.Server);
        Assert.True(PropertyTable.Has(name), name);
    }

    [Fact]
    public void Item_bags_carry_sex_rank_and_any_skill_requirements()
    {
        Assert.NotNull(_fixture.Server);
        Assert.Equal(ItemSex.Female, ItemCatalog.NeedSex(FemaleCasualDress));
        var dress = ClientSession.ItemProperties(new ItemStack { Name = FemaleCasualDress, Amount = 1 }, 1);
        Assert.Equal(ItemSex.Female, Convert.ToInt32(dress["NeedSex"]));

        var ranked = ClientSession.ItemProperties(new ItemStack { Name = RankItem, Amount = 1 }, 1);
        Assert.Equal(ItemCatalog.Number(RankItem, "NeedRank"), Convert.ToInt32(ranked["NeedRank"]));
        Assert.True(Convert.ToInt32(ranked["NeedRank"]) > 0);

        var tool = ClientSession.ItemProperties(new ItemStack { Name = AnySkillTool, Amount = 1 }, 1);
        Assert.Contains("SKILL_MINING", Convert.ToString(tool["NeedAnySkill"]));
        Assert.Equal(ItemCatalog.Number(AnySkillTool, "NeedAnySkillLevel"), Convert.ToInt32(tool["NeedAnySkillLevel"]));
    }

    [Fact]
    public async Task Client_receives_the_requirements_with_a_bag_item()
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itemneeds", Password = "secret" });
        await client.JoinAsync("itemneeds");
        Assert.True(await client.PumpUntilAsync(() => client.World.Views.Count > 0, TimeSpan.FromSeconds(10)), "no views");
        var world = _fixture.Server.Context.World;
        lock (world.Sync)
        {
            ClientSession s = world.Sessions.First(x => x.Name == "itemneeds");
            int slot = Enumerable.Range(1, ViewId.BagBaseSlots).First(i => !s.Items.ContainsKey(i));
            var dress = new ItemStack { Name = FemaleCasualDress, Photo = _fixture.Server.Context.Data.PhotoOf(FemaleCasualDress), Amount = 1 };
            s.Items[slot] = dress;
            s.Send(VoyageCentury.Core.Protocol.Packets.ViewPackets.AddItem(ViewId.BagItems, slot, ClientSession.ItemProperties(dress, slot)));
        }
        bool Arrived() => client.World.View(ViewId.BagItems)?.Items.Values.Any(item =>
            item.TryGetValue("Name", out object? n) && Equals(n, FemaleCasualDress) && item.ContainsKey("NeedSex")) == true;
        Assert.True(await client.PumpUntilAsync(Arrived, TimeSpan.FromSeconds(10)), "the bag item came without NeedSex");
        client.Disconnect();
    }
}
