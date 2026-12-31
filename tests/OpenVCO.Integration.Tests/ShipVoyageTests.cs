using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>A ship is brought from another port for BBO's fee and in her own sailing time (ClientSession.ShipVoyage, owner's decision 2026-12-28).</summary>
[Collection("server")]
public sealed class ShipVoyageTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int Athens = 1024001;

    private sealed record Captain(GameClient Client, string Name, List<string> Said, List<string> Scripts);

    private async Task<Captain> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        var captain = new Captain(client, account[..1].ToUpperInvariant() + account[1..], [], []);
        client.SystemMessageReceived += m => { lock (captain.Said) captain.Said.Add(m.Text); };
        client.ScriptReceived += m => { lock (captain.Scripts) captain.Scripts.Add(m.Text); };
        await client.JoinAsync(captain.Name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        client.Say("/go " + Athens);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Athens && client.World.Self.MoveCount > 0, Wait), "did not reach Athens");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
        return captain;
    }

    private T On<T>(Captain captain, Func<ClientSession, T> action)
    {
        ServerContext context = fixture.Server!.Context;
        lock (context.World.Sync) return action(context.World.FindPlayer(captain.Name)!);
    }

    private static async Task HearAsync(Captain captain, string words)
        => Assert.True(await captain.Client.PumpUntilAsync(() => { lock (captain.Said) return captain.Said.Any(t => t.Contains(words, StringComparison.Ordinal)); }, Wait),
            $"not said: {words}; heard: {string.Join(" | ", captain.Said)}");

    /// <summary>The serial of the last list of ships.</summary>
    private static async Task<int> SerialAsync(Captain captain, Action open)
    {
        await captain.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
        lock (captain.Scripts) captain.Scripts.Clear();
        open();
        string? List() { lock (captain.Scripts) return captain.Scripts.LastOrDefault(t => t.StartsWith("scFleetList ", StringComparison.Ordinal)); }
        Assert.True(await captain.Client.PumpUntilAsync(() => List() != null, Wait), "no list of the fleet");
        return int.Parse(List()!["scFleetList ".Length..].Split(',')[0]);
    }

    private static int Fleet(ClientSession s, int money, params OwnedShip[] others)
    {
        s.EnsureFleet();
        s.EnsureShipState();
        s.Character.Fleet!.RemoveAll(ship => !ReferenceEquals(ship, s.ActiveShip));
        s.Character.ActiveShip = 0;
        s.Character.Fleet.AddRange(others);
        s.Character.HasEveryAchievement(s.Context); // their silver would count as a payment
        s.SetMoney(money);
        return 0;
    }

    private static OwnedShip Far(string name, int model = 2011001, string port = "Genoa") => new() { Model = model, Name = name, Port = port };

    [ClientInstallFact]
    public async Task She_is_paid_once_sails_and_arrives()
    {
        Captain captain = await JoinAsync("itvoyage");
        using GameClient owner = captain.Client;
        ShipDefinition third = ShipCatalog.Load(fixture.Server!.Context.Settings).Ships.First(type => type.Tier == 3);
        On(captain, s => Fleet(s, 200_000, Far("Farway", third.Model), Far("Other", port: "London")));
        On(captain, s => { s.Character.Fleet![1].Gear = new ShipGear { Ram = "IDName00000922", RamWear = 4 }; return 0; });
        int serial = await SerialAsync(captain, () => On(captain, s => { s.OpenDock(); return 0; }));

        // a fee that is not hers, then the true one twice: a double click pays once
        captain.Client.Command($"BringShip {serial} 2 10000");
        await captain.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
        Assert.Equal((200_000, 0L), On(captain, s => (s.Character.Money, s.Character.Fleet![1].ArrivesAt)));
        serial = await SerialAsync(captain, () => On(captain, s => { s.OpenDock(); return 0; }));
        captain.Client.Command($"BringShip {serial} 2 90000");
        captain.Client.Command($"BringShip {serial} 2 90000");
        await HearAsync(captain, "Farway sails from Genoa to Athens");
        await captain.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
        Assert.Equal(110_000, On(captain, s => s.Character.Money));
        (string port, int trip, long left) = On(captain, s => (s.Character.Fleet![1].Port, s.Character.Fleet[1].TripSeconds, s.Character.Fleet[1].ArrivesAt - GameClock.UnixSeconds));
        Assert.Equal("Athens", port);
        Assert.InRange(trip, 60, 7200);
        Assert.InRange(left, trip - 30, trip);

        // closed until she is in: not taken out, not sold, not stripped, and no second ship meanwhile
        serial = await SerialAsync(captain, () => On(captain, s => { s.OpenDock(); return 0; }));
        On(captain, s => { s.ChangeShip(2); return 0; });
        await HearAsync(captain, "Farway is under way to Athens");
        Assert.Equal(0, On(captain, s => s.Character.ActiveShip));
        captain.Client.Command($"TakeShipGear {serial} 2 2 IDName00000922");
        captain.Client.Command($"BringShip {serial} 3 10000");
        await HearAsync(captain, "Only one ship can be brought at a time");
        Assert.Equal((110_000, "London", "IDName00000922"), On(captain, s => (s.Character.Money, s.Character.Fleet![2].Port, s.Character.Fleet[1].Gear!.Ram)));

        // in: a line, and she can be taken out with what she carries
        On(captain, s => s.Character.Fleet![1].ArrivesAt = GameClock.UnixSeconds - 1);
        await HearAsync(captain, "Farway has arrived in Athens");
        Assert.Equal((0L, 0), On(captain, s => (s.Character.Fleet![1].ArrivesAt, s.Character.Fleet[1].TripSeconds)));
        On(captain, s => { s.OpenDock(); s.ChangeShip(2); return 0; });
        await HearAsync(captain, "is now your flagship");
        Assert.Equal(("IDName00000922", 4), On(captain, s => (s.Character.ShipRam, s.Character.ShipRamWear)));
    }

    [ClientInstallFact]
    public async Task Refusals_cost_nothing()
    {
        Captain captain = await JoinAsync("itvoyageno");
        using GameClient owner = captain.Client;
        On(captain, s => Fleet(s, 9_999, Far("Poorway"), Far("Nearby", port: "Athens"), Far("Nowhere", port: "Atlantis"), Far("Settler", port: "Colony 1 stage 1")));
        async Task Order(int index)
        {
            int serial = await SerialAsync(captain, () => On(captain, s => { s.OpenDock(); return 0; }));
            captain.Client.Command($"BringShip {serial} {index} 10000");
        }
        await Order(2);
        await HearAsync(captain, "You need 10,000 silver coins to have her brought here. You have 9,999.");
        On(captain, s => { s.SetMoney(50_000); return 0; });
        await Order(3);
        await HearAsync(captain, "Nearby already lies in this port");
        await Order(4);
        await HearAsync(captain, "No crew knows the way from Atlantis to Athens");
        await Order(5);
        await HearAsync(captain, "Your ship lies in a colony. Nobody sails there for you; fetch her yourself.");
        await Order(1);
        await HearAsync(captain, "That ship is already your flagship");
        Assert.Equal((50_000, true), On(captain, s => (s.Character.Money, s.Character.Fleet!.All(ship => ship.ArrivesAt == 0))));
    }

    /// <summary>The other way round: the captain stands in a colony. Its scenes are entered in copies, so the dock is opened there by hand.</summary>
    [ClientInstallFact]
    public async Task Nobody_brings_a_ship_to_a_colony()
    {
        const int colony = 1701001;
        Captain captain = await JoinAsync("itvoyagecol");
        using GameClient owner = captain.Client;
        On(captain, s => Fleet(s, 50_000, Far("Homely")));
        captain.Client.Say("/go " + colony);
        Assert.True(await captain.Client.PumpUntilAsync(() => captain.Client.World.SceneId == colony && captain.Client.World.Self.MoveCount > 0, Wait), "did not reach the colony");
        int serial = await SerialAsync(captain, () => On(captain, s => { s.OpenDock(); return 0; }));
        captain.Client.Command($"BringShip {serial} 2 10000");
        await HearAsync(captain, "You are in a colony. Nobody brings a ship here for you.");
        Assert.Equal((50_000, "Genoa", 0L), On(captain, s => (s.Character.Money, s.Character.Fleet![1].Port, s.Character.Fleet[1].ArrivesAt)));
    }

    [Fact]
    public void A_clock_set_back_never_makes_the_trip_longer()
    {
        var ship = new OwnedShip { ArrivesAt = 100_600, TripSeconds = 600 };
        Assert.Equal(600, ClientSession.VoyageSeconds(ship, 100_000));
        Assert.Equal(300, ClientSession.VoyageSeconds(ship, 100_300));
        Assert.Equal(600, ClientSession.VoyageSeconds(ship, 5_000)); // a day back: the whole trip again, and it counts down
        Assert.Equal(590, ClientSession.VoyageSeconds(ship, 5_010));
        Assert.Equal(0, ClientSession.VoyageSeconds(ship, 5_600));
        Assert.Equal(0, ClientSession.VoyageSeconds(new OwnedShip(), 5_600));
    }

    [ClientInstallFact]
    public void Every_port_has_a_measured_way_to_every_other_and_only_colonies_have_none()
    {
        var settings = fixture.Server!.Context.Settings;
        SeaDistances ways = SeaDistances.For(settings);
        GameplayData gameplay = GameplayData.For(settings);
        // the place a ship is saved with; a colony has one for all its stages
        List<string> all = gameplay.Shipyards.SelectMany(yard => yard.Scenes.Concat(yard.Groups.Select(group => group * 1000 + 1)))
            .Select(scene => gameplay.ShipyardOf(scene)!.Place).Distinct().ToList();
        List<string> places = all.Where(place => !place.StartsWith("Colony ", StringComparison.Ordinal)).ToList();
        Assert.Equal(50, places.Count);
        Assert.Equal(3, all.Count - places.Count); // a colony lies on no chart: her ships are neither brought there nor from there
        Assert.Empty(from a in places from b in places where a != b && ways.Between(a, b) == null select a + "|" + b);
    }

    [Fact]
    public void The_voyage_is_saved_and_old_saves_lie_in_port()
    {
        var ship = new OwnedShip { Name = "Farway", Port = "Athens", ArrivesAt = 123, TripSeconds = 45 };
        OwnedShip back = System.Text.Json.JsonSerializer.Deserialize<OwnedShip>(System.Text.Json.JsonSerializer.Serialize(ship))!;
        Assert.Equal((123L, 45), (back.ArrivesAt, back.TripSeconds));
        Assert.Equal(0, System.Text.Json.JsonSerializer.Deserialize<OwnedShip>("{\"Name\":\"Old\",\"Port\":\"Genoa\"}")!.ArrivesAt);
    }
}
