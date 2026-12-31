using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Protocol;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Our own models on the wire (docs/models.md section 10): a client that says it draws them gets their ids, any other one
/// (the original clients, older OpenVCO clients) the 0.70 model each stands in for.
/// </summary>
[Collection("server")]
public sealed class ItemModelFallbackTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public ItemModelFallbackTests(ServerFixture fixture) => _fixture = fixture;

    private static readonly ItemModelFallbacks Table = new(new Dictionary<int, int> { [4900001] = 4000209, [3490001] = 3403093 });

    private static PropertySchema Schema()
    {
        var schema = new PropertySchema();
        schema.Define([
            new() { Name = "Name", Type = PropertyType.String }, new() { Name = "Money", Type = PropertyType.U32 },
            new() { Name = "BodyType", Type = PropertyType.U32 }, new() { Name = "TexColor", Type = PropertyType.U8 },
            new() { Name = "Hat", Type = PropertyType.U32 }, new() { Name = "CapColor", Type = PropertyType.U8 },
            new() { Name = "RightHand", Type = PropertyType.U32 }, new() { Name = "Desc", Type = PropertyType.LongString },
            new() { Name = "ShipModel", Type = PropertyType.U32 }, new() { Name = "S/Color", Type = PropertyType.U32 },
            new() { Name = "S/SailTex", Type = PropertyType.U32 },
        ]);
        return schema;
    }

    [Fact]
    public void Ids_outside_our_ranges_are_never_touched()
    {
        foreach (int id in new[] { 0, 3401001, 3404564, 3490000, 4000209, 4100008, 4900000, 4995000, 4999999, 2011001, 2019000, 2020000 })
            Assert.Equal(id, Table.For(id));
        Assert.Equal(4000209, Table.For(4900001));
        Assert.Equal(4000039, Table.For(4900002)); // not in the table: a plain model of its kind
        Assert.Equal(3401001, Table.For(3490003));
        Assert.Equal(3401002, Table.For(3490004));
        Assert.Equal(2011001, Table.For(2019001));
        // a carried thing (parasol) has no 0.70 stand-in in any colour: the hand is sent empty
        foreach (int colour in new[] { 0, 1, 2 }) Assert.Equal(0, Table.For(ItemModelFallbacks.CarriedColour(4995003, colour)));
        Assert.Equal(4997003, ItemModelFallbacks.CarriedColour(4995003, 2));
    }

    [Theory]
    [InlineData(4998194, 3205096)] // a tame animal of ours: the zebra
    [InlineData(4998901, 3300028)] // a wild one: the wolf
    [InlineData(4998121, 4998121)] // a pack is never sent
    public void An_animal_of_ours_is_sent_as_a_070_animal(int model, int expected) => Assert.Equal(expected, Table.For(model));

    [Fact]
    public void Looks_are_rewritten_with_their_dyes_and_nothing_else()
    {
        PropertySchema schema = Schema();
        var look = new Dictionary<string, object>
        {
            ["Name"] = "Käpt'n", ["TexColor"] = 2, ["BodyType"] = 3490001, ["Money"] = 4900001, ["Hat"] = 4000192, ["CapColor"] = 1,
            ["Desc"] = "text", ["RightHand"] = 4900001,
        };
        byte[] sent = ServerPackets.ObjectProperties(schema, 4900001, look), copy = (byte[])sent.Clone();
        byte[] got = Table.Rewrite(sent, schema);
        Assert.Equal(copy, sent); // a broadcast shares the array
        look["BodyType"] = 3403093;
        look["TexColor"] = 0;
        look["RightHand"] = 4000209;
        Assert.Equal(ServerPackets.ObjectProperties(schema, 4900001, look), got); // the object id and the money stay

        look["RightHand"] = 4996003;
        byte[] parasol = Table.Rewrite(ServerPackets.ObjectProperties(schema, 7, look), schema);
        look["RightHand"] = 0;
        Assert.Equal(ServerPackets.ObjectProperties(schema, 7, look), parasol);
        look["RightHand"] = 4000209;

        look["Hat"] = 4950001;
        look["CapColor"] = 2;
        byte[] item = Table.Rewrite(ServerPackets.ViewAddItem(schema, 3, 7, look), schema);
        look["Hat"] = 4000192;
        look["CapColor"] = 0;
        Assert.Equal(ServerPackets.ViewAddItem(schema, 3, 7, look), item);
        byte[] plain = ServerPackets.OwnProperties(schema, look);
        Assert.Same(plain, Table.Rewrite(plain, schema));
        Assert.Equal(ServerPackets.CreateObject(5, ObjectKind.Npc, 4000254), Table.Rewrite(ServerPackets.CreateObject(5, ObjectKind.Npc, 4990001), schema));
        Assert.Equal(plain[..9], Table.Rewrite(plain[..9], schema)); // cut off: left alone
    }

    [Theory]
    [InlineData(2019001, 3, 3)]
    [InlineData(2019001, 4, 0)] // no 0.70 hull texture has this number
    [InlineData(2011032, 4, 4)] // not one of our hulls: left alone
    public void A_hull_colour_070_lacks_is_sent_as_the_plain_one(int model, int colour, int expected)
    {
        PropertySchema schema = Schema();
        byte[] got = Table.Rewrite(ServerPackets.ObjectProperties(schema, 7, new Dictionary<string, object> { ["ShipModel"] = model, ["S/Color"] = colour }), schema);
        Assert.Equal(ServerPackets.ObjectProperties(schema, 7, new Dictionary<string, object> { ["ShipModel"] = Table.For(model), ["S/Color"] = expected }), got);
    }

    [Theory]
    [InlineData(2990003, 2910004)] // the Black Pennant's cloth: 0.70's red one
    [InlineData(2990888, 2900000)] // not in the table: plain cloth
    [InlineData(2920003, 2920003)]
    public void A_sail_cloth_of_ours_is_sent_as_a_070_cloth(int cloth, int expected)
    {
        PropertySchema schema = Schema();
        var table = new ItemModelFallbacks(new Dictionary<int, int> { [2990003] = 2910004 });
        byte[] got = table.Rewrite(ServerPackets.ObjectProperties(schema, 7, new Dictionary<string, object> { ["ShipModel"] = 2011032, ["S/Color"] = 2, ["S/SailTex"] = cloth }), schema);
        Assert.Equal(ServerPackets.ObjectProperties(schema, 7, new Dictionary<string, object> { ["ShipModel"] = 2011032, ["S/Color"] = 2, ["S/SailTex"] = expected }), got);
    }

    [Fact]
    public void The_character_list_is_rewritten()
    {
        CharacterSlotInfo Slot(int body, int dye, int hat, int cap) => new() { Name = "A", Role = 3001001, Face = 3101001, Body = body, TexColor = dye, Hat = hat, CapColor = cap };
        byte[] sent = ServerPackets.CharacterList([Slot(3490001, 1, 4950001, 2), Slot(3401001, 1, 4000192, 2)]);
        Assert.Equal(ServerPackets.CharacterList([Slot(3403093, 0, 4000192, 0), Slot(3401001, 1, 4000192, 2)]), Table.Rewrite(sent, Schema()));
    }

    /// <summary>The outfits of the three companies for ranks 1 to 9, a man's and a woman's cut each.</summary>
    [Fact]
    public void Every_company_outfit_has_its_stand_in()
    {
        ItemModelFallbacks shipped = ItemModelFallbacks.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", ItemModelFallbacks.File));
        for (int id = 3490051; id <= 3490104; id++) Assert.Equal(id % 2 == 1 ? 3403093 : 3403094, shipped.For(id));
    }

    /// <summary>The companies' six hats, a man's and a woman's cut each, and the nine outside doors of their halls and places.</summary>
    [Fact]
    public void Every_company_hat_and_door_has_its_stand_in()
    {
        ItemModelFallbacks shipped = ItemModelFallbacks.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", ItemModelFallbacks.File));
        for (int id = 4950021; id <= 4950029; id++) Assert.Equal((4000896, 4000896), (shipped.For(id), shipped.For(id + 500)));
        for (int id = 4990021; id <= 4990031; id++) Assert.Equal(4000254, shipped.For(id));
    }

    [ClientInstallFact]
    public async Task Each_client_is_sent_what_it_can_draw()
    {
        async Task<GameClient> Join(string account, bool draws, ProtocolVersion version = ProtocolVersion.Beta121)
        {
            var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", DrawsItemModels = draws, ClientVersion = version });
            await client.JoinAsync(account);
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), account + " not in the world");
            return client;
        }
        using GameClient ours = await Join("modelnew", draws: true);
        using GameClient original = await Join("modelold", draws: false, ProtocolVersion.V070);
        ours.Say("/prop BodyType 3490001");
        ours.Say("/prop Hat 4950001");
        ItemModelFallbacks shipped = _fixture.Server.Context.ItemModels;
        (int body, int hat) = (shipped.For(3490001), shipped.For(4950001));
        Assert.True(body is > 3400000 and < 3490000 && hat is > 4000000 and < 4100000, $"stand-ins {body} / {hat}");
        Entity? Seen() => original.World.Entities.Values.FirstOrDefault(e => e.Name == "modelnew");
        Assert.True(await ours.PumpUntilAsync(() => ours.World.Self.Int("Hat") == 4950001 && ours.World.Self.Int("BodyType") == 3490001, Wait), "own look");
        Assert.True(await original.PumpUntilAsync(() => Seen() is { } e && e.Int("Hat") == hat && e.Int("BodyType") == body, Wait),
            $"the 0.70 client saw {Seen()?.Int("BodyType")} / {Seen()?.Int("Hat")}");
    }
}
