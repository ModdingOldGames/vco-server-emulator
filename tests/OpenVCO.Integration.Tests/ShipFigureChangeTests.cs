using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// A saved ship keeps its fitted guns and its current sail as numbers, the maxima come from the type and its fittings: when a
/// maximum is lower than the saved number (a figure changed, a figurehead gone, an old save), a full ship must stay full and
/// not above the top, and guns over the gun ports come off into the ship's Equip page with a message, none lost.
/// </summary>
[Collection("server")]
public sealed class ShipFigureChangeTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int HeavyEscortShip = 2011005;      // 90 cannons: 45 gun ports a side
    private const int ArmedFastRaidingShip = 2011003; // sail 11200
    private const string Cannon = "IDName00000579";

    private readonly ServerFixture _fixture;
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public ShipFigureChangeTests(ServerFixture fixture) => _fixture = fixture;

    private World World => _fixture.Server!.Context.World;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var notices = new List<string>();
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _notices[client] = notices;
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private async Task LeaveAsync(GameClient client)
    {
        string name = client.Options.Account;
        client.Dispose();
        var until = GameClock.UtcNow + Wait;
        while (GameClock.UtcNow < until)
        {
            lock (World.Sync)
                if (!World.Sessions.Any(s => s.Name == name)) return;
            await Task.Delay(100);
        }
        Assert.Fail($"{name} did not leave the world");
    }

    /// <summary>A character saved with the ship the action gives it (as an rc12 save holds it), logged in again.</summary>
    private async Task<GameClient> JoinWithAsync(string account, Action<CharacterRecord> prepare)
    {
        await LeaveAsync(await JoinAsync(account));
        CharacterRecord record = _fixture.Server!.Context.Accounts.FindCharacter(account)!;
        lock (World.Sync) prepare(record);
        return await JoinAsync(account);
    }

    private T On<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(World.Sessions.First(s => s.Name == client.Options.Account));
    }

    private bool Heard(GameClient client, string fragment)
    {
        List<string> list = _notices[client];
        lock (list) return list.Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    [ClientInstallFact]
    public async Task Guns_over_the_new_gun_ports_go_to_the_equip_page_with_a_message()
    {
        using GameClient client = await JoinWithAsync("figguns", record =>
        {
            record.Fleet = [new OwnedShip { Model = HeavyEscortShip, Name = "Escort", Port = "Athens", CannonName = Cannon }];
            record.ActiveShip = 0;
            record.CannonName = Cannon;
            record.CannonNameRight = "";
            (record.CannonsLeft, record.CannonsRight) = (47, 47); // two a side more than her ports (a saved figurehead's guns)
        });
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "gun ports a side now"), Wait), "no word of the guns taken off");
        (int left, int right, int ports, int stowed) = On(client, s => (s.Character.CannonsLeft, s.Character.CannonsRight, s.FleetCannonsPerSide,
            s.Character.Bags!.Values.SelectMany(bag => bag.Values).Concat(s.Character.Items!.Values).Concat(s.Character.Warehouse.Values)
                .Where(i => i.Name == Cannon).Sum(i => i.Amount)));
        Assert.Equal(45, ports);
        Assert.Equal((45, 45), (left, right));
        Assert.Equal(4, stowed); // two a side, none lost

        // the next login finds nothing over the ports: no second message, nothing moves
        await LeaveAsync(client);
        using GameClient again = await JoinAsync("figguns");
        await again.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        Assert.False(Heard(again, "gun ports a side now"));
        Assert.Equal((45, 45), On(again, s => (s.Character.CannonsLeft, s.Character.CannonsRight)));
    }

    [ClientInstallFact]
    public async Task A_full_sail_saved_above_the_new_maximum_is_full_not_over_it()
    {
        using GameClient client = await JoinWithAsync("figsail", record =>
        {
            record.Fleet = [new OwnedShip { Model = ArmedFastRaidingShip, Name = "Raider", Port = "Athens", Sail = 12000 }];
            record.ActiveShip = 0;
            record.ShipSail = 12000; // above her maximum (saved under a higher one)
        });
        // what the Fleet window and the ship's figures read: full, at the new top
        (object? shown, int max) = On(client, s => (s.FleetShipDetails().GetValueOrDefault("S/SailHP"), s.FleetSailMax));
        Assert.Equal(11200, max);
        Assert.Equal(max, On(client, s => s.Character.ShipSail));
        Assert.Equal(max, Convert.ToInt32(shown));
    }
}
