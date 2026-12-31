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
    [InlineData("NeedShipMove")]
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

    /// <summary>The names of the property table have 16 letters in the packet: every property of the server reaches the client under its whole name.</summary>
    [Fact]
    public void Every_property_arrives_under_its_whole_name()
    {
        Assert.NotNull(_fixture.Server);
        Assert.Equal(PropertyTable.Definitions.Select(d => (d.Name, d.Type)), Client().Definitions.Select(d => (d.Name, d.Type)));
    }

    /// <summary>A second proof of a discovery that is authenticated already gets the yellow line in the bag; the client knew only
    /// articles with the catalogue's own picture, not the Athens Amphitheatre's (Codex, live tests 2, U8). Art is taken again and again.</summary>
    [Fact]
    public void Every_proof_names_its_discovery()
    {
        Assert.NotNull(_fixture.Server);
        string Finding(string item) => Convert.ToString(ClientSession.ItemProperties(new ItemStack { Name = item, Amount = 1 }, 1).GetValueOrDefault("Finding")) ?? "";
        DiscoveryBook book = DiscoveryBook.For(_fixture.Server.Context.Settings);
        TreasureBook treasures = TreasureBook.For(_fixture.Server.Context.Settings);
        Assert.Contains("IDName00003347", Finding("IDName00002131").Split('|'));
        Assert.All(book.Spots.Where(d => d.Item.Length > 0 && treasures.Art(d.Item) == null), d => Assert.Contains(d.Key, Finding(d.Item).Split('|')));
        Assert.All(book.Spots.Where(d => treasures.Art(d.Item) != null), d => Assert.Equal("", Finding(d.Item)));
        Assert.Equal("", Finding(FemaleCasualDress));
    }

    /// <summary>The Attractive Finger Ring asks for Voyage 91 and Eloquence 91; its tooltip said "Needs Eloquence 1" (Codex, live tests 2).
    /// Every demand of every article reaches the client with its level.</summary>
    [Fact]
    public void Every_demand_of_every_article_reaches_the_client()
    {
        Assert.NotNull(_fixture.Server);
        PropertySchema schema = Client();
        var ring = Arrived(schema, "EspRes000453");
        Assert.Equal("91", Convert.ToString(ring["NeedAnySkillLevel"]));
        var wrong = new List<string>();
        int two = 0;
        foreach (string name in ItemCatalog.Names)
        {
            var sent = ClientSession.ItemProperties(new ItemStack { Name = name, Amount = 1 }, 1).Where(p => p.Key.StartsWith("Need", StringComparison.Ordinal)).ToList();
            if (sent.Count == 0) continue;
            if (sent.Count(p => p.Key.EndsWith("Level", StringComparison.Ordinal) && Convert.ToInt32(p.Value) > 0) > 1) two++;
            var got = Arrived(schema, name);
            wrong.AddRange(sent.Where(p => !got.TryGetValue(p.Key, out object? value) || Convert.ToString(value) != Convert.ToString(p.Value)).Select(p => $"{name} {p.Key}"));
        }
        Assert.Empty(wrong);
        Assert.True(two > 0, "no article with two demands");
    }

    /// <summary>The window of a cannon and of a seed names what the server asks when it is fitted or sown (cannons named the ship only, thirty of
    /// them neither; seeds nothing).</summary>
    [Fact]
    public void Cannons_and_seeds_name_the_stunt_the_server_asks_for()
    {
        Assert.NotNull(_fixture.Server);
        var wrong = new List<string>();
        int cannons = 0;
        foreach (var cannon in SeaWorld.Of(_fixture.Server!.Context).Data.Cannons.Where(c => ItemCatalog.Text(c.Name, "GoodsType") == "Cannon"))
        {
            cannons++;
            if (ItemCatalog.Number(cannon.Name, "NeedShipLevel") != cannon.Grade) wrong.Add($"{cannon.Name} ship {ItemCatalog.Number(cannon.Name, "NeedShipLevel")}, grade {cannon.Grade}");
            int stunt = ItemCatalog.Text(cannon.Name, "NeedSkill") == "US_CANNON" ? ItemCatalog.Number(cannon.Name, "NeedSkillLevel") : 1;
            if (stunt != cannon.Grade) wrong.Add($"{cannon.Name} stunt {stunt}, grade {cannon.Grade}");
        }
        foreach (var kind in OpenVCO.Bots.Knowledge.Crops070.All.Where(k => ItemCatalog.Find(k.Seed) != null))
            if (ItemCatalog.Text(kind.Seed, "NeedSkill") != ClientSession.BotanyStudy || ItemCatalog.Number(kind.Seed, "NeedSkillLevel") != ClientSession.BotanyStudyFor(kind.Level))
                wrong.Add($"{kind.Seed} seed level {kind.Level}");
        Assert.Empty(wrong);
        Assert.True(cannons >= 30, $"{cannons} cannons");
    }

    private static PropertySchema Client()
    {
        var schema = new PropertySchema();
        schema.Define(ServerMessages.PropertyTable(ServerPackets.PropertyTable(PropertyTable.Definitions)));
        return schema;
    }

    private static IReadOnlyDictionary<string, object> Arrived(PropertySchema schema, string name)
    {
        var server = new PropertySchema();
        server.Define(PropertyTable.Definitions);
        var values = ClientSession.ItemProperties(new ItemStack { Name = name, Amount = 1 }, 1).ToDictionary(p => p.Key, p => p.Value);
        return new Dictionary<string, object>(ServerMessages.Properties(ServerPackets.ObjectProperties(server, 1234, values), schema).Values);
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
