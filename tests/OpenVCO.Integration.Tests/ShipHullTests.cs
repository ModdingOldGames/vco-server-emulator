using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Ships have a size (ship-sizes.json, SeaWorld.Hulls.cs): hulls touch where they are drawn, and NPC ships do not
/// lie in each other.</summary>
[Collection("server")]
public sealed class ShipHullTests
{
    private const int Scene = 1024003;
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public ShipHullTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private static readonly ShipHulls Two = new(new() { [1] = new ShipHull(40f, 10f, 0f), [2] = new ShipHull(100f, 30f, -20f) });

    [Theory]
    [InlineData(1, 0, 1, 0, 1f, 0f, 10f)] // side by side: two half beams
    [InlineData(1, 0, 1, 0, 0f, 1f, 40f)] // in line: two half lengths
    [InlineData(1, 900, 1, 0, 1f, 0f, 25f)] // bow on to her side
    [InlineData(2, 0, 2, 1800, 0f, 1f, 60f)] // bow to bow, both hulls lie 20 behind the track point
    [InlineData(2, 0, 2, 0, 1f, 0f, 30f)]
    [InlineData(1, 0, 9, 0, 1f, 0f, 0f)] // no size known
    public void Hulls_touch_where_they_are_drawn(int a, int headingA, int b, int headingB, float ux, float uz, float expected)
        => Assert.InRange(Two.Contact(a, headingA, b, headingB, ux, uz), expected - 0.2f, expected + 0.2f);

    [ClientInstallFact]
    public void Every_hull_in_the_game_has_a_size()
    {
        ServerContext context = _fixture.Server!.Context;
        SeaWorld sea = SeaWorld.Of(context);
        var models = ShipCatalog.Load(context.Settings).Ships.Select(s => s.Model)
            .Concat(sea.Data.Ships.Where(s => s.Sails).Select(s => s.Model))
            .Concat(sea.Looks.Rules.SelectMany(r => r.Hulls)).Distinct().Where(m => sea.Hulls.Of(m) == null).ToList();
        Assert.True(models.Count == 0, "no size in ship-sizes.json: " + string.Join(", ", models));
    }

    [ClientInstallFact]
    public async Task Npc_ships_put_down_in_one_place_lie_apart_and_stay_apart()
    {
        ServerContext context = _fixture.Server!.Context;
        SeaWorld sea = SeaWorld.Of(context);
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "ithulls", Password = "secret" });
        await client.JoinAsync("Ithulls");
        client.Say("/ship " + Scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Scene && client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not at sea");
        var ships = new List<SeaNpcState>();
        lock (context.World.Sync)
        {
            (float x, float z) = context.World.FindPlayer("Ithulls")!.Mover!.Now();
            foreach (int model in new[] { 2019009, 2011069, 2019006 })
            {
                SeaNpcDefinition definition = SeaContent.Pirate(sea.Combat, 7_900_000 + model % 100, Scene, "", 3, "Armed", x + 60f, z);
                definition.Model = model;
                definition.Ai = "Patrol";
                ships.Add(sea.Spawn(definition));
            }
        }
        float Water()
        {
            float least = float.MaxValue;
            lock (context.World.Sync)
                foreach (SeaNpcState a in ships)
                    foreach (SeaNpcState b in ships)
                        if (a.Definition.Id < b.Definition.Id)
                            least = Math.Min(least, ShipHulls.Clearance(sea.Hulls.Of(a.Definition.Model)!.Value, a.Position.X, a.Position.Z, a.Mover.HeadingNow(),
                                sea.Hulls.Of(b.Definition.Model)!.Value, b.Position.X, b.Position.Z, b.Mover.HeadingNow()));
            return least;
        }
        float atStart = Water(), least = atStart;
        await client.PumpUntilAsync(() => { least = Math.Min(least, Water()); return false; }, TimeSpan.FromSeconds(12));
        // one is sailed right across another: she clears off by herself
        lock (context.World.Sync)
        {
            (float x, float z) = ships[0].Position;
            ships[2].Mover.MoveTo(x, z);
            ships[2].PlaceAt(x + 5f, z, ships[0].Mover.HeadingNow());
        }
        float across = Water();
        bool clear = await client.PumpUntilAsync(() => Water() > 0f, TimeSpan.FromSeconds(30));
        _output.WriteLine($"water at the start {atStart:F1}, least {least:F1}, across {across:F1}, then {Water():F1}");
        lock (context.World.Sync) foreach (SeaNpcState ship in ships) sea.Despawn(ship.Definition.Id);
        Assert.True(atStart >= 0f, "put down in each other");
        // three hulls of 46 to 90 units turning in one spot may brush each other, not lie in each other
        Assert.True(least > -6f, "sailed into each other");
        Assert.True(across < 0f && clear, "did not clear off");
    }
}
