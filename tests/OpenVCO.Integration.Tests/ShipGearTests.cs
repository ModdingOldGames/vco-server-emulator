using System.Text.Json;
using System.Text.Json.Nodes;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Every ship keeps her own figurehead, armour, ram, hook, thrower, net and mines (ClientSession.ShipGear, owner's decision 2026-12-27).</summary>
[Collection("server")]
public sealed class ShipGearTests(ServerFixture fixture)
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
        await captain.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300)); // lists still on their way
        lock (captain.Scripts) captain.Scripts.Clear();
        ask();
        string? List() { lock (captain.Scripts) return captain.Scripts.LastOrDefault(t => t.StartsWith("scFleetList ", StringComparison.Ordinal)); }
        Assert.True(await captain.Client.PumpUntilAsync(() => List() != null, Wait), "no list of the fleet");
        string[] parts = List()!["scFleetList ".Length..].Split('\b');
        string[] head = parts[0].Split(',');
        return (int.Parse(head[0]), head[1], parts.Skip(1).Select(row => row.Split(',', 23)).ToList());
    }

    private const string Swordfish = "IDName00003992", Dolphin = "IDName00004012", Water = "IDName00004032", Armour = "IDName00004052", Ram = "IDName00000922",
        Hook = "IDName00003584", Thrower = "IDName00003604", Net = "IDName00003395", Mines = "IDName00004807", Filler = "NEW_001";

    private static ItemStack One(string name, int wear = 0) => new() { Name = name, Amount = 1, Wear = wear };

    private static OwnedShip Spare(string name, string port = "Athens") => new() { Model = 2011001, Name = name, Port = port };

    /// <summary>A full set on the ship in use, each piece with its own wear, and a bare second ship in this dock.</summary>
    private static void Dress(ClientSession s)
    {
        s.EnsureFleet();
        s.EnsureShipState();
        CharacterRecord c = s.Character;
        (c.ShipFigurehead, c.ShipArmour, c.ShipNet, c.ShipMine) = (One(Swordfish), One(Armour, 11), One(Net, 3), new ItemStack { Name = Mines, Amount = 7 });
        (c.ShipRam, c.ShipRamWear, c.ShipHook, c.ShipHookWear, c.ShipThrower, c.ShipThrowerWear) = (Ram, 4, Hook, 5, Thrower, 6);
        c.AuxiliaryCells = [8, 7, 9];
        if (c.Fleet!.Count == 1) c.Fleet.Add(Spare("Second"));
    }

    private static string Worn(CharacterRecord c)
        => string.Join(" ", new[] { c.ShipFigurehead, c.ShipArmour, c.ShipNet, c.ShipMine }.Select(i => i == null ? "-" : $"{i.Name}/{i.Amount}/{i.Wear}"))
            + $" {c.ShipRam}/{c.ShipRamWear} {c.ShipHook}/{c.ShipHookWear} {c.ShipThrower}/{c.ShipThrowerWear}";

    private const string Bare = "- - - - /0 /0 /0";

    /// <summary>Pieces of an article anywhere on the captain: his ships, pages, bags and warehouse.</summary>
    private static int All(CharacterRecord c, string name)
        => c.Items!.Values.Concat(c.Bags!.Values.SelectMany(bag => bag.Values)).Concat(c.Warehouse.Values).Concat([c.ShipFigurehead, c.ShipArmour, c.ShipNet, c.ShipMine])
            .Concat(c.Fleet!.SelectMany(f => f.Gear?.Stacks ?? [])).Where(i => i?.Name == name).Sum(i => i!.Amount)
            + new[] { c.ShipRam, c.ShipHook, c.ShipThrower }.Concat(c.Fleet!.Where(f => f.Gear != null).SelectMany(f => new[] { f.Gear!.Ram, f.Gear.Hook, f.Gear.Thrower })).Count(n => n == name);

    private static void Fill(Dictionary<int, ItemStack> page, int slots)
    {
        for (int slot = 1; slot <= slots; slot++) page.TryAdd(slot, One(Filler, 1));
    }

    private static void Swap(ClientSession s, int index)
    {
        s.OpenDock();
        s.ChangeShip(index);
    }

    [ClientInstallFact]
    public async Task Each_ship_keeps_her_own_set()
    {
        Captain captain = await JoinAsync("itgearswap");
        using GameClient owner = captain.Client;
        string set = On(captain, s => { Dress(s); s.SetShipHull(s.ShipHullMax); return Worn(s.Character); });
        (int hull, int berths) = On(captain, s => (s.ShipHullMax, s.FleetSailorsMax));

        On(captain, s => { Swap(s, 2); return 0; });
        await HearAsync(captain, "is now your flagship");
        Assert.Equal(Bare, On(captain, s => Worn(s.Character)));
        Assert.Null(On(captain, s => s.Character.AuxiliaryCells));
        Assert.True(On(captain, s => s.ShipHullMax) < hull);
        Assert.True(On(captain, s => s.FleetSailorsMax) < berths);
        await captain.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
        Assert.DoesNotContain(captain.Client.World.Views[SeaPackets.ShipEquipmentView].Items.Keys, cell => cell is 1 or 2 or 3 or 6 or 7 or 8 or 9);

        // the second one gets a figurehead of her own; both keep theirs through swaps
        On(captain, s => { s.Character.ShipFigurehead = One(Dolphin); Swap(s, 2); return 0; });
        Assert.Equal(set, On(captain, s => Worn(s.Character)));
        Assert.Equal((hull, hull), On(captain, s => (s.ShipHullMax, s.ShipHull)));
        Assert.Equal([8, 7, 9], On(captain, s => s.Character.AuxiliaryCells)!);
        Assert.Equal(Dolphin, On(captain, s => s.Character.Fleet![1].Gear!.Figurehead!.Name));
        Assert.Null(On(captain, s => s.ActiveShip.Gear));
        for (int i = 0; i < 6; i++) On(captain, s => { Swap(s, 2); return 0; });
        Assert.Equal(set, On(captain, s => Worn(s.Character)));
        foreach (string name in new[] { Swordfish, Dolphin, Armour, Net, Ram, Hook, Thrower }) Assert.Equal((name, 1), (name, On(captain, s => All(s.Character, name))));
        Assert.Equal(7, On(captain, s => All(s.Character, Mines)));
    }

    /// <summary>Guns over the ports come off in a swap: with the Equip page, the bags and the warehouse full in every combination
    /// nothing is lost or doubled, neither in the game nor in any store written meanwhile (what a crash would leave).</summary>
    [ClientInstallFact]
    public async Task Swaps_with_full_pages_lose_and_double_nothing()
    {
        Captain captain = await JoinAsync("itgearpages");
        using GameClient owner = captain.Client;
        ServerContext context = fixture.Server!.Context;
        string gun = On(captain, s => s.SideCannon(0).Name);
        string[] names = [Swordfish, Dolphin, Armour, Net, Ram, Hook, Thrower, Mines, gun];
        string Count(CharacterRecord c)
        {
            int guns = (c.CannonName == gun ? c.CannonsLeft + c.CannonsRight : 0) + c.Fleet!.Where((_, i) => i != c.ActiveShip).Sum(f => f.CannonsLeft + f.CannonsRight);
            return string.Join(" ", names.Select(name => All(c, name) + (name == gun ? guns : 0)));
        }
        for (int full = 0; full < 8; full++)
        {
            string owned = On(captain, s =>
            {
                Dress(s);
                foreach (var page in new[] { s.Bags[ViewId.ShipEquip], s.Bags[ViewId.BagEquip], s.Items, s.Character.Warehouse }) page.Clear();
                if ((full & 1) != 0) Fill(s.Bags[ViewId.ShipEquip], ViewId.ShipEquipSlots);
                if ((full & 2) != 0) { Fill(s.Bags[ViewId.BagEquip], 99); Fill(s.Items, 99); }
                if ((full & 4) != 0) Fill(s.Character.Warehouse, s.WarehouseSlots);
                OwnedShip other = s.Character.Fleet!.First(f => !ReferenceEquals(f, s.ActiveShip));
                other.Gear = new ShipGear { Figurehead = One(Dolphin) };
                (other.CannonName, other.CannonNameRight, other.CannonsLeft, other.CannonsRight) = (gun, "", 60, 60); // more than she has ports for
                return Count(s.Character);
            });
            for (int swap = 0; swap < 4; swap++)
            {
                On(captain, s => { Swap(s, 2); return 0; });
                Assert.Equal((full, owned), (full, On(captain, s => Count(s.Character))));
                await captain.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(60));
                // the store as it lies on the disk now
                string text;
                lock (context.World.Sync) text = File.ReadAllText(context.Settings.Resolve(context.Settings.AccountsFile));
                CharacterRecord stored = JsonSerializer.Deserialize<Dictionary<string, AccountRecord>>(text, SavedText.Json)!.Values.SelectMany(a => a.Characters).Single(c => c.Name == captain.Name);
                if (stored.Fleet!.Any(f => f.Gear != null)) Assert.Equal((full, owned), (full, Count(stored)));
            }
        }
    }

    [ClientInstallFact]
    public async Task The_hold_counts_the_figurehead_of_the_ship_taken_out()
    {
        Captain captain = await JoinAsync("itgearhold");
        using GameClient owner = captain.Client;
        On(captain, s =>
        {
            Dress(s);
            s.Character.Fleet![1].Gear = new ShipGear { Figurehead = One(Water) };
            s.Character.ShipFigurehead = null;
            return 0;
        });
        int most = On(captain, s => s.ShipLoadMax);
        On(captain, s => { Swap(s, 2); return 0; });
        Assert.True(On(captain, s => s.ShipLoadMax) > most);
        // more sailors than the first ship has berths for: said, not silent
        On(captain, s => { s.Character.ShipFigurehead = One(Swordfish); s.Character.Sailors = s.FleetSailorsMax; Swap(s, 2); return 0; });
        await HearAsync(captain, "of your sailors left");
        Assert.Equal(On(captain, s => s.FleetSailorsMax), On(captain, s => s.Character.Sailors));
    }

    [ClientInstallFact]
    public async Task A_sold_ship_gives_her_set_back_or_is_not_sold()
    {
        Captain captain = await JoinAsync("itgearsale");
        using GameClient owner = captain.Client;
        string[] single = [Swordfish, Armour, Net, Ram, Hook, Thrower];
        On(captain, s => { Dress(s); s.Character.ShipMine = null; s.SetMoney(100); Swap(s, 2); s.Character.Fleet![0].CannonsLeft = s.Character.Fleet[0].CannonsRight = 0; Fill(s.Bags[ViewId.ShipEquip], ViewId.ShipEquipSlots); Fill(s.Character.Warehouse, s.WarehouseSlots); return 0; });

        var (serial, _, rows) = await ListAsync(captain, () => On(captain, s => { s.OpenShipSale(0); return 0; }));
        Assert.Equal("gear", rows[1][17]);
        captain.Client.Command($"SellShip {serial} 2");
        await HearAsync(captain, "There is no room for the equipment of the");
        Assert.Equal(2, On(captain, s => s.Character.Fleet!.Count));
        Assert.All(single, name => Assert.Equal((name, 1), (name, On(captain, s => All(s.Character, name)))));
        Assert.Equal(6, On(captain, s => s.Character.Fleet![0].Gear!.Stacks.Count(i => i != null) + 3));

        // two slots on the Equip page, four in the warehouse: exactly enough
        On(captain, s =>
        {
            foreach (int slot in new[] { 1, 2 }) s.Bags[ViewId.ShipEquip].Remove(slot);
            foreach (int slot in new[] { 1, 2, 3, 4 }) s.Character.Warehouse.Remove(slot);
            return 0;
        });
        (serial, _, rows) = await ListAsync(captain, () => On(captain, s => { s.OpenShipSale(0); return 0; }));
        Assert.Equal("", rows[1][17]);
        captain.Client.Command($"SellShip {serial} 2");
        captain.Client.Command($"SellShip {serial} 2");
        await HearAsync(captain, "The yard took the");
        await captain.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
        Assert.Equal(1, On(captain, s => s.Character.Fleet!.Count));
        List<ItemStack> back = On(captain, s => s.Bags[ViewId.ShipEquip].Values.Concat(s.Character.Warehouse.Values).Where(i => i.Name != Filler).ToList());
        Assert.Equal(single.Order(), back.Select(i => i.Name).Order());
        Assert.Equal([11, 4, 5, 6, 3], new[] { Armour, Ram, Hook, Thrower, Net }.Select(name => back.Single(i => i.Name == name).Wear));
        Assert.Equal(Bare, On(captain, s => Worn(s.Character)));
    }

    [ClientInstallFact]
    public async Task A_piece_is_brought_from_a_docked_ship_once()
    {
        Captain captain = await JoinAsync("itgeartake");
        using GameClient owner = captain.Client;
        On(captain, s => { Dress(s); Swap(s, 2); s.Character.Fleet!.Add(Spare("Far", "Genoa")); s.Character.Fleet[2].Gear = new ShipGear { Net = One(Net) }; return 0; });
        async Task<int> Serial() => (await ListAsync(captain, () => captain.Client.Command("FleetList"))).Serial;

        // into the empty cell; a second click on the same list brings nothing more
        int serial = await Serial();
        await ListAsync(captain, () => { captain.Client.Command($"TakeShipGear {serial} 2 8 {Net}"); captain.Client.Command($"TakeShipGear {serial} 2 8 {Net}"); });
        Assert.Equal((Net, 3), On(captain, s => (s.Character.ShipNet!.Name, s.Character.ShipNet.Wear)));
        Assert.Null(On(captain, s => s.Character.Fleet![0].Gear!.Net));
        Assert.Equal(2, On(captain, s => All(s.Character, Net))); // this one and the one in Genoa

        // the cell is taken: it waits on the Equip page
        On(captain, s => { s.Character.ShipFigurehead = One(Dolphin); return 0; });
        serial = await Serial();
        await ListAsync(captain, () => captain.Client.Command($"TakeShipGear {serial} 2 3 {Swordfish}"));
        Assert.Equal(Dolphin, On(captain, s => s.Character.ShipFigurehead!.Name));
        Assert.Contains(On(captain, s => s.Bags[ViewId.ShipEquip].Values.ToList()), i => i.Name == Swordfish);

        // from another port: refused
        serial = await Serial();
        captain.Client.Command($"TakeShipGear {serial} 3 8 {Net}");
        await HearAsync(captain, "Her equipment can only be fetched there.");
        Assert.NotNull(On(captain, s => s.Character.Fleet![2].Gear!.Net));

        // no slot on the Equip page: it stays aboard the docked ship
        On(captain, s => { Fill(s.Bags[ViewId.ShipEquip], ViewId.ShipEquipSlots); return 0; });
        captain.Client.Command($"TakeShipGear {serial} 2 1 {Armour}");
        await HearAsync(captain, "The ship's Equip page is full.");
        Assert.Equal(11, On(captain, s => s.Character.Fleet![0].Gear!.Armour!.Wear));

        // guns stand in the figurehead's ports: she keeps it
        On(captain, s =>
        {
            s.Bags[ViewId.ShipEquip].Clear();
            OwnedShip first = s.Character.Fleet![0];
            first.Gear!.Figurehead = One(Swordfish);
            first.CannonsLeft = 99;
            return 0;
        });
        serial = await Serial();
        captain.Client.Command($"TakeShipGear {serial} 2 3 {Swordfish}");
        await HearAsync(captain, "without the figurehead she has");
        Assert.NotNull(On(captain, s => s.Character.Fleet![0].Gear!.Figurehead));
    }

    /// <summary>With the Equip page and the bag full the piece a new one replaced was lost (until 2026-12-27).</summary>
    [ClientInstallFact]
    public async Task With_no_room_left_nothing_is_exchanged_and_nothing_is_lost()
    {
        Captain captain = await JoinAsync("itgearfull");
        using GameClient owner = captain.Client;
        On(captain, s =>
        {
            Dress(s);
            s.Bags[ViewId.BagArticle][1] = One(Dolphin);
            s.Bags[ViewId.BagArticle][2] = One(Net);
            Fill(s.Bags[ViewId.ShipEquip], ViewId.ShipEquipSlots);
            Fill(s.Bags[ViewId.BagEquip], 99);
            Fill(s.Items, 99);
            s.FitShipArm(ViewId.BagArticle, 1);
            s.FitShipArm(ViewId.BagArticle, 2);
            return 0;
        });
        await HearAsync(captain, "There is no room for the");
        Assert.Equal((Swordfish, 3), On(captain, s => (s.Character.ShipFigurehead!.Name, s.Character.ShipNet!.Wear)));
        Assert.Equal((1, 1, 2), On(captain, s => (All(s.Character, Swordfish), All(s.Character, Dolphin), All(s.Character, Net))));

        // the slot the new piece leaves is room enough
        On(captain, s => { s.Bags[ViewId.ShipEquip][1] = One(Dolphin); s.FitShipArm(ViewId.ShipEquip, 1); return 0; });
        Assert.Equal((Dolphin, Swordfish), On(captain, s => (s.Character.ShipFigurehead!.Name, s.Bags[ViewId.ShipEquip][1].Name)));
    }

    [ClientInstallFact]
    public async Task Captains_of_an_older_save_are_told_once()
    {
        Captain captain = await JoinAsync("itgeartold");
        using (captain.Client)
        {
            await captain.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
            Assert.DoesNotContain(captain.Said, t => t.Contains("each of your ships keeps", StringComparison.Ordinal));
            On(captain, s => { Dress(s); s.Character.ShipsKeepGearTold = false; return 0; });
        }
        ServerContext context = fixture.Server!.Context;
        async Task GoneAsync() { for (int i = 0; i < 100; i++) { lock (context.World.Sync) if (context.World.FindPlayer("Itgeartold") == null) return; await Task.Delay(100); } }
        await GoneAsync();
        Captain again = await JoinAsync("itgeartold");
        using (again.Client) await HearAsync(again, "each of your ships keeps her own figurehead");
        await GoneAsync();
        Captain third = await JoinAsync("itgeartold");
        using GameClient last = third.Client;
        await last.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Assert.DoesNotContain(third.Said, t => t.Contains("each of your ships keeps", StringComparison.Ordinal));
    }

    [Fact]
    public void An_old_save_keeps_its_set_on_the_ship_in_use_through_two_starts()
    {
        string folder = TestFolders.New("shipgear-old"), path = Path.Combine(folder, "accounts.json");
        Directory.CreateDirectory(folder);
        var record = new CharacterRecord
        {
            Name = "Oldie", ActiveShip = 1, Fleet = [Spare("First"), Spare("Used"), Spare("Third")],
            ShipFigurehead = One(Swordfish), ShipArmour = One(Armour, 11), ShipNet = One(Net, 3), ShipMine = new ItemStack { Name = Mines, Amount = 7 },
            ShipRam = Ram, ShipRamWear = 4, ShipHook = Hook, ShipThrower = Thrower,
        };
        string set = Worn(record);
        JsonNode old = JsonSerializer.SerializeToNode(new Dictionary<string, AccountRecord> { ["old"] = new() { Characters = [record] } }, SavedText.Json)!;
        old["old"]!.AsObject().Remove("SaveVersion");
        JsonObject captain = old["old"]!["Characters"]![0]!.AsObject();
        captain.Remove("ShipsKeepGearTold");
        foreach (JsonNode? ship in captain["Fleet"]!.AsArray()) ship!.AsObject().Remove("Gear");
        File.WriteAllText(path, old.ToJsonString());

        for (int start = 1; start <= 2; start++)
        {
            CharacterRecord back = new AccountRepository(new JsonAccountBackend(path)).Characters("old").Single();
            Assert.Equal((set, 1, 3), (Worn(back), back.ActiveShip, back.Fleet!.Count));
            Assert.All(back.Fleet, ship => Assert.Null(ship.Gear));
            Assert.False(back.ShipsKeepGearTold);
            Assert.Equal(old.ToJsonString(), File.ReadAllText(path + ".pre-shipgear.bak")); // for whoever goes back, never written over
        }

        // an account of an older program among them, put back by hand: the first copy stays what it was
        JsonNode mixed = JsonNode.Parse(File.ReadAllText(path))!;
        mixed["old"]!.AsObject().Remove("SaveVersion");
        mixed["old"]!["Characters"]![0]!["Money"] = 77;
        File.WriteAllText(path, mixed.ToJsonString());
        Assert.Equal(77, new AccountRepository(new JsonAccountBackend(path)).Characters("old").Single().Money);
        Assert.Equal(old.ToJsonString(), File.ReadAllText(path + ".pre-shipgear.bak"));
        Assert.Single(Directory.GetFiles(folder, "*.bak*"));
    }

    [Fact]
    public void Docked_sets_survive_the_save_and_count_as_owned()
    {
        var record = new CharacterRecord
        {
            Name = "Two", Fleet = [Spare("A"), Spare("B")],
        };
        record.Fleet[1].Gear = new ShipGear { Figurehead = One(Swordfish), Armour = One(Armour, 11), Net = One(Net), Mine = new ItemStack { Name = Mines, Amount = 7 }, Ram = Ram, RamWear = 4, Cells = [8, 7, 9] };
        CharacterRecord back = JsonSerializer.Deserialize<CharacterRecord>(JsonSerializer.Serialize(record, SavedText.Json), SavedText.Json)!;
        ShipGear gear = back.Fleet![1].Gear!;
        Assert.Equal((Swordfish, 11, 7, Ram, 4), (gear.Figurehead!.Name, gear.Armour!.Wear, gear.Mine!.Amount, gear.Ram, gear.RamWear));
        Assert.Equal([8, 7, 9], gear.Cells!);
        // the steps that go through everything a captain owns find them too
        back.FullPriceVersion = 0;
        OwnedFullPrice.Apply(new Dictionary<string, AccountRecord> { ["two"] = new() { Characters = [back] } }, _ => false);
        Assert.True(gear.Net!.FullPrice); // held in the hand, so a piece of its own
    }
}
