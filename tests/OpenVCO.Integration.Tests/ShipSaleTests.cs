using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Eight ships for every captain and the sale of a docked one (ClientSession.ShipSale.cs, owner's decision 2026-12-26).</summary>
[Collection("server")]
public sealed class ShipSaleTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int Athens = 1024001, Genoa = 1018001;

    private sealed record Captain(GameClient Client, string Name, List<string> Said, List<string> Scripts);

    private async Task<Captain> JoinAsync(string account, int scene = Athens)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        var captain = new Captain(client, account[..1].ToUpperInvariant() + account[1..], [], []);
        client.SystemMessageReceived += m => { lock (captain.Said) captain.Said.Add(m.Text); };
        client.ScriptReceived += m => { lock (captain.Scripts) captain.Scripts.Add(m.Text); };
        await client.JoinAsync(captain.Name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        await GoAsync(captain, scene);
        return captain;
    }

    private static async Task GoAsync(Captain captain, int scene)
    {
        captain.Client.Say("/go " + scene);
        Assert.True(await captain.Client.PumpUntilAsync(() => captain.Client.World.SceneId == scene && captain.Client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await captain.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
    }

    private T On<T>(Captain captain, Func<ClientSession, T> action)
    {
        ServerContext context = fixture.Server!.Context;
        lock (context.World.Sync) return action(context.World.FindPlayer(captain.Name)!);
    }

    private static async Task HearAsync(Captain captain, string words)
        => Assert.True(await captain.Client.PumpUntilAsync(() => { lock (captain.Said) return captain.Said.Any(t => t.Contains(words, StringComparison.Ordinal)); }, Wait),
            $"not said: {words}; heard: {string.Join(" | ", captain.Said)}");

    /// <summary>The rows of the last list of the fleet; the first cells of the header are its serial and mode.</summary>
    private static async Task<(int Serial, string Mode, List<string[]> Rows)> ListAsync(Captain captain, Action ask)
    {
        lock (captain.Scripts) captain.Scripts.Clear();
        ask();
        string? List() { lock (captain.Scripts) return captain.Scripts.LastOrDefault(t => t.StartsWith("scFleetList ", StringComparison.Ordinal)); }
        Assert.True(await captain.Client.PumpUntilAsync(() => List() != null, Wait), "no list of the fleet");
        string[] parts = List()!["scFleetList ".Length..].Split('\b');
        string[] head = parts[0].Split(',');
        return (int.Parse(head[0]), head[1], parts.Skip(1).Select(row => row.Split(',', 23)).ToList());
    }

    private static OwnedShip Spare(string name, string port = "Athens", int model = 2011001) => new() { Model = model, Name = name, Port = port };

    [Fact]
    public void A_yard_pays_a_fifth_of_the_silver_and_never_more_than_was_spent()
    {
        ShipCatalogData yard = ShipCatalog.Load(fixture.Server!.Settings);
        Assert.Equal((8, 4, 20), (yard.Rules.FleetMax, yard.Rules.BotFleetMax, yard.Rules.ShipSalePercent));
        Assert.Equal(200, ShipSale.Price(yard, new OwnedShip(), 0));
        Assert.Equal(300, ShipSale.Price(yard, new OwnedShip(), 1));
        Assert.Equal((1000 + 500 + 10000) / 5, ShipSale.Price(yard, new OwnedShip(), 2));
        Assert.Equal(0, ShipSale.Price(yard, new OwnedShip { GiftTier = 0 }, 0));
        Assert.Equal(100, ShipSale.Price(yard, new OwnedShip { GiftTier = 0 }, 1));
        // no loop makes silver: what a captain pays for her, step by step, is five times what she brings, at every level
        long paid = yard.Ships.Where(ship => ship.Tier == 0 && ship.Sold).Min(ship => ship.Price);
        for (int tier = 0; tier <= yard.Ships.Max(ship => ship.Tier); tier++)
        {
            if (tier > 0) paid += yard.FindRebuild(tier)!.Silver;
            Assert.True(ShipSale.Price(yard, new OwnedShip(), tier) * 5L <= paid, $"level {tier}");
            Assert.Equal(0, ShipSale.Price(yard, new OwnedShip { GiftTier = tier }, tier));
        }
    }

    [Fact]
    public void A_simulated_captain_keeps_four_ships()
    {
        ShipCatalogData yard = ShipCatalog.Load(fixture.Server!.Settings);
        var record = new CharacterRecord { Name = "Bot", Fleet = [new OwnedShip { Name = "0" }] };
        for (int i = 1; i <= 9; i++)
        {
            RecordProgress.AddFlagship(record, new OwnedShip { Name = i.ToString() }, yard.Rules.BotFleetMax);
            Assert.Equal(Math.Min(i + 1, 4), record.Fleet.Count);
            Assert.Equal(i.ToString(), record.Fleet[record.ActiveShip].Name);
        }
        Assert.Equal(["6", "7", "8", "9"], record.Fleet.Select(ship => ship.Name));
    }

    [Fact]
    public void A_fleet_of_eight_survives_the_save_and_an_old_one_loads()
    {
        var record = new CharacterRecord { Name = "Admiral", ActiveShip = 5, Fleet = [] };
        for (int i = 0; i < 8; i++) record.Fleet.Add(new OwnedShip { Name = "Ship " + i, Port = "Genoa", CannonsLeft = i, GiftTier = i - 1 });
        CharacterRecord back = JsonSerializer.Deserialize<CharacterRecord>(JsonSerializer.Serialize(record, SavedText.Json), SavedText.Json)!;
        Assert.Equal(5, back.ActiveShip);
        Assert.Equal(record.Fleet.Select(s => (s.Name, s.Port, s.CannonsLeft, s.GiftTier)), back.Fleet!.Select(s => (s.Name, s.Port, s.CannonsLeft, s.GiftTier)));

        string old = JsonSerializer.Serialize(record, SavedText.Json).Replace("\"GiftTier\"", "\"Unknown\"", StringComparison.OrdinalIgnoreCase);
        Assert.All(JsonSerializer.Deserialize<CharacterRecord>(old, SavedText.Json)!.Fleet!, ship => Assert.Equal(-1, ship.GiftTier));
    }

    [ClientInstallFact]
    public async Task Eight_ships_fit_and_all_of_them_are_shown()
    {
        Captain captain = await JoinAsync("itfleeteight");
        using GameClient owner = captain.Client;
        On(captain, s =>
        {
            s.EnsureFleet();
            s.SetMoney(20000);
            s.OpenShipyard();
            s.ShowShipMarket();
            for (int i = 2; i <= 9; i++) s.BuyShip(1, false, "Number " + i);
            return 0;
        });
        await HearAsync(captain, "The dock has no room: you already own 8 ships.");
        Assert.Equal(8, On(captain, s => s.Character.Fleet!.Count));
        Assert.Equal(0, On(captain, s => s.Character.Fleet![0].GiftTier)); // the first ship was never paid for

        var (_, mode, rows) = await ListAsync(captain, () => captain.Client.Command("FleetList"));
        Assert.Equal(("own", 8), (mode, rows.Count));
        Assert.Equal("1", rows[0][4]);
        Assert.Equal(Enumerable.Range(2, 7).Select(i => "Number " + i), rows.Skip(1).Select(row => row[22]));
        (_, mode, rows) = await ListAsync(captain, () => On(captain, s => { s.OpenDock(); return 0; }));
        Assert.Equal(("dock", 8), (mode, rows.Count));
        On(captain, s => { s.ChangeShip(8); return 0; });
        await HearAsync(captain, "The Number 8");
        Assert.Equal(7, On(captain, s => s.Character.ActiveShip));
    }

    [ClientInstallFact]
    public async Task A_docked_ship_is_sold_once_and_her_cannons_stay()
    {
        Captain captain = await JoinAsync("itshipsale");
        using GameClient owner = captain.Client;
        string gun = On(captain, s =>
        {
            s.EnsureFleet();
            s.Character.HasEveryAchievement(s.Context); // their silver would count as a payment
            s.SetMoney(1000);
            string cannon = s.SideCannon(0).Name;
            OwnedShip sold = Spare("Old Friend");
            (sold.CannonsLeft, sold.CannonsRight, sold.CannonName) = (2, 1, cannon);
            s.Character.Fleet!.AddRange([sold, Spare("Second"), Spare("Third")]);
            s.Character.Fleet.Insert(0, Spare("Zero"));
            s.Character.ActiveShip = 1;
            return cannon;
        });
        var (serial, mode, rows) = await ListAsync(captain, () => On(captain, s => { s.OpenShipSale(0); return 0; }));
        Assert.Equal(("sell", 5), (mode, rows.Count));
        Assert.Equal("active", rows[0][17]);
        int row = rows.FindIndex(r => r[22] == "Old Friend");
        Assert.Equal(("200", ""), (rows[row][16], rows[row][17]));

        int Guns() => On(captain, s => (s.Character.Bags?.GetValueOrDefault(ViewId.ShipEquip)?.Values.Where(i => i.Name == gun).Sum(i => i.Amount)) ?? 0);
        int before = Guns();
        // two clicks on the same list: the second one sells nothing, though another ship has moved up into the row
        (_, _, rows) = await ListAsync(captain, () => { captain.Client.Command($"SellShip {serial} {row + 1}"); captain.Client.Command($"SellShip {serial} {row + 1}"); });
        await HearAsync(captain, "The Old Friend was sold for 200 silver coins.");
        await captain.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
        Assert.Equal(1200, On(captain, s => s.Money));
        Assert.Equal(["Second", "Third", "Zero"], On(captain, s => s.Character.Fleet!.Where((ship, i) => i != s.Character.ActiveShip).Select(ship => ship.Name).Order().ToArray()));
        Assert.Equal(before + 3, Guns());

        // one that stands before the flagship in the fleet: the flagship stays the same ship
        OwnedShip flagship = On(captain, s => s.ActiveShip);
        (serial, _, rows) = await ListAsync(captain, () => On(captain, s => { s.OpenShipSale(0); return 0; }));
        captain.Client.Command($"SellShip {serial} {rows.FindIndex(r => r[22] == "Zero") + 1}");
        await HearAsync(captain, "The Zero was sold");
        Assert.Same(flagship, On(captain, s => s.ActiveShip));
    }

    [ClientInstallFact]
    public async Task What_cannot_be_sold_stays()
    {
        Captain captain = await JoinAsync("itshipstays");
        using GameClient owner = captain.Client;
        async Task Refused(string name, string code, string words)
        {
            var (serial, _, rows) = await ListAsync(captain, () => On(captain, s => { s.OpenShipSale(0); return 0; }));
            int row = name.Length == 0 ? 0 : rows.FindIndex(r => r[22] == name);
            Assert.Equal(code, rows[row][17]);
            (int, int) before = On(captain, s => (s.Money, s.Character.Fleet!.Count));
            captain.Client.Command($"SellShip {serial} {row + 1}");
            await HearAsync(captain, words);
            Assert.Equal(before, On(captain, s => (s.Money, s.Character.Fleet!.Count)));
        }

        captain.Client.Command("SellShip 1 1");
        await HearAsync(captain, "Ask a Shipyard Boss to sell a ship.");
        On(captain, s => { s.EnsureFleet(); s.SetMoney(100); return 0; });
        await Refused("", "last", "You can't sell your last ship.");
        On(captain, s => { s.Character.Fleet!.AddRange([Spare("Far", "Genoa"), Spare("Near")]); return 0; });
        await Refused("", "active", "You can't sell your flagship.");
        await Refused("Far", "port", "Far is located at Genoa. She can only be sold there.");

        // no slot left for her cannons on the flagship's Equip page
        On(captain, s =>
        {
            OwnedShip near = s.Character.Fleet!.First(ship => ship.Name == "Near");
            (near.CannonsLeft, near.CannonName) = (2, s.SideCannon(0).Name);
            s.Character.Bags ??= [];
            var page = new Dictionary<int, ItemStack>();
            for (int slot = 1; slot <= ViewId.ShipEquipSlots; slot++) page[slot] = new ItemStack { Name = "IDName00000925", Amount = 1 };
            s.Character.Bags[ViewId.ShipEquip] = page;
            return 0;
        });
        await Refused("Near", "guns", "Her cannons have to come off first.");
        On(captain, s => { s.Character.Bags![ViewId.ShipEquip].Clear(); return 0; });

        On(captain, s => { s.SetMoney(int.MaxValue); return 0; });
        await Refused("Near", "purse", "You can hold at most");
        On(captain, s => { s.SetMoney(100); return 0; });

        // in the port where she lies, the far one can go
        await GoAsync(captain, Genoa);
        var (serial, _, rows) = await ListAsync(captain, () => On(captain, s => { s.OpenShipSale(0); return 0; }));
        Assert.Equal("port", rows.Single(r => r[22] == "Near")[17]);
        captain.Client.Command($"SellShip {serial} {rows.FindIndex(r => r[22] == "Far") + 1}");
        await HearAsync(captain, "The Far was sold for 200 silver coins.");
    }

    /// <summary>The port tables say "Alexander" (0.70's scene names); a captain reads Alexandria, as on the maps.</summary>
    [ClientInstallFact]
    public async Task A_ship_in_Alexander_is_shown_in_Alexandria()
    {
        Captain captain = await JoinAsync("itshipalex");
        using GameClient owner = captain.Client;
        On(captain, s => { s.EnsureFleet(); s.Character.Fleet!.Add(Spare("Swift", "Alexander")); return 0; });
        var (serial, _, rows) = await ListAsync(captain, () => On(captain, s => { s.OpenShipSale(0); return 0; }));
        int row = rows.FindIndex(r => r[22] == "Swift");
        Assert.Equal(("port", "Alexandria"), (rows[row][17], rows[row][18]));
        captain.Client.Command($"SellShip {serial} {row + 1}");
        await HearAsync(captain, "Swift is located at Alexandria. She can only be sold there.");
        // the save keeps the key the port rules know, so she is at home in that port
        Assert.Equal("Alexander", On(captain, s => s.Character.Fleet!.Single(ship => ship.Name == "Swift").Port));
        await GoAsync(captain, 1032001);
        (_, _, rows) = await ListAsync(captain, () => On(captain, s => { s.OpenShipSale(0); return 0; }));
        Assert.Equal(("1", "Alexandria"), (rows.Single(r => r[22] == "Swift")[5], rows.Single(r => r[22] == "Swift")[18]));
    }
}
