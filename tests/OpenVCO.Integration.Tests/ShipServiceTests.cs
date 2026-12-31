using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Soldier96 rc6 ship bugs (SHIP-01..04): wreck repair and rename after a sinking, the ship's own Equipment / Article
/// containers, moving articles between the ship and the bag, and the provisions needed to leave port.
/// </summary>
[Collection("server")]
public sealed class ShipServiceTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _log = new();

    public ShipServiceTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070 });
        var log = new List<string>();
        client.SystemMessageReceived += message => { lock (log) log.Add(message.Text); };
        client.ScriptReceived += message => { lock (log) log.Add("script " + message.Text); };
        _log[client] = log;
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private ClientSession Session(GameClient client)
    {
        string name = Name(client.Options.Account);
        for (int tries = 0; ; tries++)
        {
            ClientSession? session = OnServer(() => World.Sessions.FirstOrDefault(s => s.Name == name && s.InWorld));
            if (session != null) return session;
            if (tries > 40) throw new InvalidOperationException($"no session for {name}");
            Thread.Sleep(50);
        }
    }

    private T OnServer<T>(Func<T> action)
    {
        lock (World.Sync) return action();
    }

    private List<string> Log(GameClient client)
    {
        lock (_log[client]) return _log[client].ToList();
    }

    private bool Heard(GameClient client, string fragment) => Log(client).Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    // away from Athens Offshore, whose pirate the ram and hook tests (ShipEquipmentTests) charge
    private const int CreteOffshore = 1505003;

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    [ClientInstallFact]
    public async Task A_sunk_ship_is_repaired_and_renamed_in_port()
    {
        using GameClient client = await JoinAsync("wreckyard");
        ClientSession session = Session(client);
        client.Say("/ship " + CreteOffshore);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == CreteOffshore && client.World.Self.MoveCount > 0, Wait));
        await Pump(client, 500);
        client.Say("/hull 0");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("Dead") == 1, Wait), "own object not Dead");
        client.Command("GoHome Dead");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "brought back to the last port"), Wait), "no respawn");
        await Pump(client, 800);
        Assert.Equal(SeaWorld.Of(Context).Data.Rules.SunkDurability, OnServer(() => session.ShipHull));

        var yard = Context.Data.Npcs.Values.First(n => n.Scene == client.World.SceneId && n.Name == "Shipyard Boss");
        client.Interact(yard.Id);
        Assert.True(await client.PumpUntilAsync(() => client.World.Dialogue?.Entries.Any(line => line.Number == ShipyardOption.Repair) == true, Wait), "no shipyard menu");
        client.ChooseOption(yard.Id, ShipyardOption.Repair);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "script RepairShipInfo"), Wait), "no repair offer");
        client.RepairShip();
        Assert.True(await client.PumpUntilAsync(() => OnServer(() => session.ShipHull) == OnServer(() => session.ShipHullMax), Wait),
            "not repaired: " + string.Join(" | ", Log(client).TakeLast(8)));

        client.RenameShip("Sea Horse");
        Assert.True(await client.PumpUntilAsync(() => OnServer(() => session.ShipName) == "Sea Horse", Wait),
            "not renamed: " + string.Join(" | ", Log(client).TakeLast(8)));
        foreach (string line in Log(client)) _output.WriteLine(line);
    }

    /// <summary>A new name costs nothing at the Shipyard Boss and in the ship window, and no line names a price (Soldier96).</summary>
    [ClientInstallFact]
    public async Task A_new_name_for_the_ship_is_free_at_the_shipyard_and_in_the_ship_window()
    {
        using GameClient client = await JoinAsync("shipname");
        ClientSession session = Session(client);
        client.Say("/go 1024002");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024002 && client.World.Self.MoveCount > 0, Wait), "not in Athens Port");
        await Pump(client, 500);
        (long money, long paid) = OnServer(() => { session.SetMoney(7); return (session.Money, session.AchievementSilver()); });

        // the ship window: the command alone
        client.RenameShip("Sea Horse");
        Assert.True(await client.PumpUntilAsync(() => OnServer(() => session.ShipName) == "Sea Horse", Wait), "not renamed: " + string.Join(" | ", Log(client).TakeLast(8)));
        Assert.Equal(money, OnServer(() => session.Money - (session.AchievementSilver() - paid)));

        // the Shipyard Boss: the line, the box, the same command
        var yard = Context.Data.Npcs.Values.First(n => n.Scene == 1024002 && n.Name == "Shipyard Boss");
        client.Interact(yard.Id);
        Assert.True(await client.PumpUntilAsync(() => client.World.Dialogue?.Entries.Any(line => line.Number == ShipyardOption.Rename) == true, Wait), "no shipyard menu");
        Assert.Equal("Rename the ship", client.World.Dialogue!.Entries.First(line => line.Number == ShipyardOption.Rename).Text);
        client.ChooseOption(yard.Id, ShipyardOption.Rename);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "script ShowRenameShip"), Wait), "no box for the name");
        client.RenameShip("Sea Star");
        Assert.True(await client.PumpUntilAsync(() => OnServer(() => session.ShipName) == "Sea Star", Wait), "not renamed: " + string.Join(" | ", Log(client).TakeLast(8)));
        Assert.Equal(money, OnServer(() => session.Money - (session.AchievementSilver() - paid)));
        Assert.False(Heard(client, "not enough money"));
    }

    /// <summary>SHIP-02/03: the ship has its own Equip page; gear and articles move between bag and ship within the loads.</summary>
    [ClientInstallFact]
    public async Task Articles_move_between_the_bag_and_the_ships_own_pages()
    {
        using GameClient client = await JoinAsync("shiphold");
        ClientSession session = Session(client);
        Assert.NotNull(client.World.View(ViewId.ShipEquip));
        Assert.Equal(ViewId.ShipEquipSlots, client.World.View(ViewId.ShipEquip)!.Capacity);
        Assert.Empty(OnServer(() => session.Bags[ViewId.ShipEquip]));
        await ShipAsync(client, CreteOffshore);

        // a piece of gear from the bag goes to the ship's Equip page, the same stack (wear kept)
        (int gearView, int gearSlot, string gearName) = OnServer(() =>
        {
            foreach (int view in new[] { ViewId.BagEquip, ViewId.BagItems })
                foreach ((int slot, var stack) in session.Bags.GetValueOrDefault(view) ?? (view == ViewId.BagItems ? session.Items : []))
                    if (ClientSession.Unstackable(stack.Name)) return (view, slot, stack.Name);
            return (0, 0, "");
        });
        Assert.True(gearView != 0, "the starter has no gear in the bag");
        int shipLoad = OnServer(() => session.ShipLoad);
        client.MoveShipItem(gearView, gearSlot, ViewId.ShipEquip);
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.ShipEquip)!.Items.Count == 1, Wait), string.Join(" | ", Log(client).TakeLast(4)));
        Assert.Contains(OnServer(() => session.Bags[ViewId.ShipEquip].Values.ToList()), s => s.Name == gearName);
        Assert.True(OnServer(() => session.ShipLoad) >= shipLoad);

        // ... and back into the bag
        int shipSlot = OnServer(() => session.Bags[ViewId.ShipEquip].Single().Key);
        client.MoveShipItem(ViewId.ShipEquip, shipSlot, 0);
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.ShipEquip)!.Items.Count == 0, Wait));
        Assert.Empty(OnServer(() => session.Bags[ViewId.ShipEquip]));

        // provisions stay aboard
        int provisions = OnServer(() => session.Bags[ViewId.ShipArticle].First(p => p.Value.Name == "IDName00004590").Key);
        client.MoveShipItem(ViewId.ShipArticle, provisions, 0);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "Provisions stay aboard"), Wait));

        // the ship's load limit: a full hold takes nothing more
        (int view, int slot) = OnServer(() => session.Items.Where(p => !ClientSession.Unstackable(p.Value.Name) && p.Value.Name != "IDName00004590"
            && ItemCatalog.Weight(p.Value.Name) > 0).Select(p => (ViewId.BagItems, p.Key)).FirstOrDefault());
        if (view != 0)
        {
            OnServer(() => { session.Bags[ViewId.ShipArticle][17] = new VoyageCentury.Core.Persistence.ItemStack { Name = "IDName00004590", Amount = (int)Math.Ceiling(session.ShipLoadMax / ItemCatalog.Weight("IDName00004590")) }; return 0; });
            client.MoveShipItem(view, slot, ViewId.ShipArticle);
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "Your ship cannot carry"), Wait), string.Join(" | ", Log(client).TakeLast(4)));
        }
    }

    /// <summary>SHIP-04: a ship leaves port only with six full-sail meals for her crew aboard; the Docker's provisions count toward the
    /// ship's load.</summary>
    [ClientInstallFact]
    public async Task A_ship_needs_provisions_for_its_crew_to_leave_port()
    {
        using GameClient client = await JoinAsync("provisioner");
        ClientSession session = Session(client);
        var rules = SeaWorld.Of(Context).Data.Rules;
        int need = OnServer(() => session.ProvisionsToSail);
        Assert.Equal(rules.MinProvisionMeals * OnServer(() => session.SupplyCost), need);
        Assert.True(need > 0, "no minimum");
        // a starter (300 provisions, 10 sailors, as BBO's 300 for its starter) can leave port
        Assert.True(OnServer(() => session.Bags[ViewId.ShipArticle].Values.Where(s => s.Name == "IDName00004590").Sum(s => s.Amount)) >= need,
            "a new captain cannot leave port");
        OnServer(() =>
        {
            session.Bags[ViewId.ShipArticle].Clear();
            session.Bags[ViewId.ShipArticle][1] = new VoyageCentury.Core.Persistence.ItemStack { Name = "IDName00004590", Amount = need - 1 };
            return 0;
        });
        Assert.False(OnServer(() => session.ReadyToSail()));
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "Not enough provisions to set sail"), Wait));
        OnServer(() => { session.Bags[ViewId.ShipArticle][1].Amount = need; return 0; });
        Assert.True(OnServer(() => session.ReadyToSail()));
        int load = OnServer(() => session.ShipLoad);
        OnServer(() => { session.Bags[ViewId.ShipArticle][1].Amount = need + 50; return 0; });
        // a provision weighs 0.1 (BBO BaseWeight): 50 more add 5 to the load (rounding of the hold total aside)
        Assert.InRange(OnServer(() => session.ShipLoad) - load, (int)(50 * ItemCatalog.Weight("IDName00004590")) - 1, (int)Math.Ceiling(50 * ItemCatalog.Weight("IDName00004590")) + 1);
    }

    private static async Task ShipAsync(GameClient client, int scene)
    {
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 500);
    }

    /// <summary>SEA-01: an attack click on a world-map ship sails after it; the battle moves offshore only once close.</summary>
    [ClientInstallFact]
    public async Task Attacking_a_world_map_ship_pursues_it_before_the_battle_moves_offshore()
    {
        using GameClient client = await JoinAsync("pursuer");
        ClientSession session = Session(client);
        await ShipAsync(client, 1000001);
        SeaWorld sea = SeaWorld.Of(Context);
        SeaNpcState ring = OnServer(() =>
        {
            sea.EnsureWorldSpawns(1000001);
            return sea.PlaceWorldShip("crete-rings", 0);
        });
        try
        {
            float gap = sea.Combat.OceanAggroRadius * 3f;
            client.Say(FormattableString.Invariant($"/tp {ring.HomeX + gap} {ring.HomeZ}"));
            await Pump(client, 600);
            float before = OnServer(() => { (float x, float z) = session.Mover!.Now(); return MathF.Sqrt((x - ring.X) * (x - ring.X) + (z - ring.Z) * (z - ring.Z)); });
            _output.WriteLine($"distance before the click {before:F1}");
            Assert.True(before > sea.Combat.OceanAggroRadius, "the test ship starts too close");
            client.Interact(ring.Definition.Id);
            await Pump(client, 300);
            // no teleport on the click: still on the world map, sailing after the ship
            Assert.Equal(1000001, client.World.SceneId);
            Assert.Equal(ring.Definition.Id, OnServer(() => session.OceanPursuitShip));
            Assert.True(Heard(client, "Pursuing the"), "no pursuit notice");
            // SEA-03 (Soldier96 rc8): the battle is fought in an open-sea copy of its own, not the nearest offshore scene
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == sea.OpenSeaHost, TimeSpan.FromSeconds(30)),
                $"never engaged (scene {client.World.SceneId}, pursuing {OnServer(() => session.OceanPursuitShip)})");
            Assert.True(ring.Engaged);
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "the open sea"), Wait), string.Join(" | ", Log(client)));
            Assert.True(OnServer(() => sea.InOpenSeaBattle(session)), "not in an open-sea battle copy");
        }
        finally
        {
            OnServer(() => { sea.Despawn(ring.Definition.Id); return 0; });
        }
    }

    /// <summary>SEA-01: a sailing order of the player's own ends the pursuit.</summary>
    [ClientInstallFact]
    public async Task A_sailing_order_ends_the_pursuit()
    {
        using GameClient client = await JoinAsync("pursuitstop");
        ClientSession session = Session(client);
        await ShipAsync(client, 1000001);
        SeaWorld sea = SeaWorld.Of(Context);
        SeaNpcState ring = OnServer(() =>
        {
            sea.EnsureWorldSpawns(1000001);
            return sea.PlaceWorldShip("crete-rings", 0);
        });
        try
        {
            client.Say(FormattableString.Invariant($"/tp {ring.HomeX + sea.Combat.OceanAggroRadius * 4f} {ring.HomeZ}"));
            await Pump(client, 600);
            client.Interact(ring.Definition.Id);
            Assert.True(await client.PumpUntilAsync(() => OnServer(() => session.OceanPursuing), Wait), "no pursuit");
            (float x, float z) = OnServer(() => session.Mover!.Now());
            client.MoveTo(x + 40f, z + 40f);
            Assert.True(await client.PumpUntilAsync(() => !OnServer(() => session.OceanPursuing), Wait), "the pursuit went on");
            Assert.Equal(1000001, client.World.SceneId);
        }
        finally
        {
            OnServer(() => { sea.Despawn(ring.Definition.Id); return 0; });
        }
    }

    /// <summary>SEA-01, player PvP: on the world map the attacker sails after the other captain; both are taken offshore when close.</summary>
    [ClientInstallFact]
    public async Task Attacking_a_captain_on_the_world_map_pursues_him_first()
    {
        using GameClient hunter = await JoinAsync("seahunter");
        using GameClient prey = await JoinAsync("seaprey");
        foreach (GameClient client in new[] { hunter, prey })
        {
            client.Say("/exp SKILL_HAND 6000000");
            await Pump(client, 600);
        }
        hunter.Say("/pk on");
        Assert.True(await hunter.PumpUntilAsync(() => hunter.World.Self.Int("PKEnable") == 1, Wait), "PK switch not set");
        await ShipAsync(prey, 1000001);
        await ShipAsync(hunter, 1000001);
        ClientSession preySession = Session(prey);
        ClientSession hunterSession = Session(hunter);
        (float px, float pz) = OnServer(() => preySession.Mover!.Now());
        float gap = SeaWorld.Of(Context).Combat.OceanAggroRadius * 3f;
        hunter.Say(FormattableString.Invariant($"/tp {px + gap} {pz}"));
        await Pump(hunter, 600);
        Entity? target = null;
        Assert.True(await hunter.PumpUntilAsync(() => (target = hunter.World.Entities.Values.FirstOrDefault(p => p.Name == "Seaprey")) != null, Wait),
            "prey not seen: " + string.Join(", ", hunter.World.Entities.Values.Select(e => $"{e.Id}:{e.Name}:{e.Kind}")));
        hunter.Interact(target!.Id);
        await Pump(hunter, 300);
        Assert.Equal(1000001, hunter.World.SceneId);
        Assert.Same(preySession, OnServer(() => hunterSession.OceanPursuitPlayer));
        // SEA-03: both captains go into one open-sea battle copy
        int host = SeaWorld.Of(Context).OpenSeaHost;
        Assert.True(await hunter.PumpUntilAsync(() => hunter.World.SceneId == host, TimeSpan.FromSeconds(30)),
            $"never engaged (scene {hunter.World.SceneId})");
        Assert.True(await prey.PumpUntilAsync(() => prey.World.SceneId == hunter.World.SceneId, Wait), "the prey was not taken to the same battle");
        Assert.Equal(OnServer(() => hunterSession.Copy), OnServer(() => preySession.Copy));
        Assert.True(await prey.PumpUntilAsync(() => Heard(prey, "catches up with you"), Wait), string.Join(" | ", Log(prey).TakeLast(6)));
    }
}
