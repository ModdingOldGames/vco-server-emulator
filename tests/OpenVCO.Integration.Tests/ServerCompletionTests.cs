using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Server completion round: the Command window's special-skill grid (UniqueSkill Value column), per-port ship catalogues,
/// guild wars and port sieges, and sea exits that use the same widened reach as moves (every ocean port mark).
/// </summary>
[Collection("server")]
public sealed class ServerCompletionTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public ServerCompletionTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var notices = new List<string>();
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _notices[client] = notices;
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private ClientSession Session(GameClient client) => World.Sessions.First(s => s.Name == Name(client.Options.Account));

    private T OnServer<T>(Func<ServerContext, T> action)
    {
        lock (World.Sync) return action(Context);
    }

    private bool Heard(GameClient client, string fragment)
    {
        lock (_notices[client]) return _notices[client].Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<bool> HearAsync(GameClient client, string fragment, int seconds = 10)
        => await client.PumpUntilAsync(() => Heard(client, fragment), TimeSpan.FromSeconds(seconds));

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task GoAsync(GameClient client, int scene, bool ship = false)
    {
        client.Say((ship ? "/ship " : "/go ") + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 300);
    }

    private static async Task TeleportAsync(GameClient client, float x, float z)
    {
        client.Say(FormattableString.Invariant($"/tp {x} {z}"));
        await Pump(client, 400);
    }

    // ---------------------------------------------------------------- 1. special-skill grid

    [ClientInstallFact]
    public async Task Learned_special_skills_are_flagged_for_the_command_window_grids()
    {
        using GameClient client = await JoinAsync("itgrid");
        string[] keys = ["US_SWORD1", "US_BUMP", "US_CANNON", "US_HOOK", "US_SPEEDUP"];
        OnServer(_ =>
        {
            ClientSession session = Session(client);
            session.Character.UniqueSkills.Clear();
            foreach (string key in keys) session.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = 1 });
            session.SendSkillState();
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => client.World.Tables.TryGetValue(ProgressTables.UniqueSkill.Id, out ClientTable? table)
            && table.Rows.Count == keys.Length, Wait), "UniqueSkill table not received");
        List<object[]> rows = client.World.Tables[ProgressTables.UniqueSkill.Id].Rows;
        int Grid(string key) => Convert.ToInt32(rows.First(row => (string)row[0] == key)[2]);
        Assert.Equal(ClientSession.GridOnLand, Grid("US_SWORD1"));
        Assert.Equal(ClientSession.GridAtSea, Grid("US_BUMP"));
        Assert.Equal(ClientSession.GridAtSea, Grid("US_HOOK"));
        Assert.Equal(ClientSession.GridAtSea, Grid("US_SPEEDUP"));
        Assert.Equal(ClientSession.GridHidden, Grid("US_CANNON")); // passive: no icon
        // The grid icon sends "UseUniqueSkill <row>": the row index is the server's index into the learnt stunts.
        Assert.Equal(Array.IndexOf(keys, "US_BUMP"), rows.FindIndex(row => (string)row[0] == "US_BUMP"));
        Assert.Equal(1, OnServer(_ => Session(client).Character.UniqueSkills.FindIndex(entry => entry.Key == "US_BUMP")));
    }

    // ---------------------------------------------------------------- 2. per-port ship catalogues

    [ClientInstallFact]
    public async Task Shipyards_sell_the_ships_of_their_port()
    {
        ShipCatalogData catalog = ShipCatalog.Load(Context.Settings);
        Assert.True(catalog.Ships.Count(ship => ship.Sold) >= 25, "the generated ship types were not merged");
        GameplayData gameplay = GameplayData.For(Context.Settings);
        ShipyardPort athens = gameplay.Shipyards.First(yard => yard.Place == "Athens");
        ShipyardPort amsterdam = gameplay.Shipyards.First(yard => yard.Place == "Algiers");
        // rebuild ports by the Almanac's bands (SHIP-15): the starter and levels 1-4 at Athens, 3-6 at Algiers, 7-10 at Tortue
        int[] Levels(ShipyardPort yard) => yard.Ships.Select(model => catalog.Find(model)!.Tier).Distinct().Order().ToArray();
        Assert.Equal([0, 1, 2, 3, 4], Levels(athens));
        Assert.Equal([0, 3, 4, 5, 6], Levels(amsterdam));
        Assert.Contains(2011001, athens.Ships);
        Assert.All(catalog.Ships.Where(ship => ship.Tier == 1), ship => Assert.Contains(ship.Model, athens.Ships));
        Assert.All(athens.Ships, model => Assert.InRange(catalog.Find(model)!.Tier, 0, 4));
        Assert.True(amsterdam.Ships.Count >= 7, $"Algiers sells {amsterdam.Ships.Count} ships");
        Assert.True(gameplay.Shipyards.First(yard => yard.Place == "Tortue").Ships.Count >= 10);
        Assert.NotEqual(athens.Ships.OrderBy(m => m).ToList(), amsterdam.Ships.OrderBy(m => m).ToList());
        Assert.All(gameplay.Shipyards, yard => Assert.True(yard.Ships.Count >= 2, $"{yard.Place} sells one ship type"));

        using GameClient client = await JoinAsync("itshipyard");
        foreach (ShipyardPort yard in new[] { athens, amsterdam })
        {
            int dock = Context.Data.Npcs.Values.First(npc => npc.Name == "Shipyard Boss" && yard.Groups.Contains(npc.Scene / 1000)).Scene;
            await GoAsync(client, dock);
            OnServer(_ =>
            {
                Session(client).OpenShipyard();
                return 0;
            });
            // 0.70 (4126bb3): the shelf offers only the port's ships of FleetRules.SoldTiers (the beginner ship); the rest
            // of the port's list is reached by rebuilding there
            int sold = OnServer(_ => Session(client).ShipsSoldHere().Count());
            Assert.True(sold >= 1, $"{yard.Place} sells no ship");
            Assert.True(await client.PumpUntilAsync(() => client.World.View(22)?.Items.Count >= 1, Wait), $"no ship shelf at {yard.Place}");
            await Pump(client, 300);
            List<string> names = client.World.View(22)!.Items.Values.Select(item => item["Name"].ToString()!).ToList();
            _output.WriteLine($"{yard.Place}: {names.Count} ships: {string.Join(", ", names.Select(name => Context.Data.NameOf(name)))}");
            Assert.Equal(Math.Min(sold, ViewId.ShopSlots), names.Count);
            OnServer(_ =>
            {
                Session(client).CloseShipyard();
                return 0;
            });
            await Pump(client, 300);
        }
    }

    // ---------------------------------------------------------------- 3. guild wars and sieges

    private async Task<Guild> FoundGuildAsync(GameClient client, string name)
    {
        client.Say("/exp SKILL_HAND 6000000");
        client.Say("/money 500000");
        await Pump(client, 600);
        lock (World.Sync) GuildDirectory.OfferCreation(Session(client), 0);
        await Pump(client);
        client.Command($"CreateCons {name} 3 Test\u0003guild");
        Assert.True(await HearAsync(client, $"You founded the guild {name}"), $"guild {name} not founded");
        return OnServer(context => GuildDirectory.Find(context, name)!);
    }

    [ClientInstallFact]
    public async Task Guild_war_allows_pk_between_members_and_a_siege_takes_the_port()
    {
        GuildRules rules = Context.Data.Rules.Guild;
        (int level, int fee, bool supporters) = (rules.FounderSkillLevel, rules.CreationFee, rules.RequireSupporters);
        try
        {
            rules.FounderSkillLevel = 1;
            rules.CreationFee = 1000;
            rules.RequireSupporters = false;
            using GameClient a = await JoinAsync("itwara");
            using GameClient b = await JoinAsync("itwarb");
            Guild red = await FoundGuildAsync(a, "ItRed");
            Guild blue = await FoundGuildAsync(b, "ItBlue");

            // Both at sea off Athens (an open PvP scene), PK switches off.
            await GoAsync(a, 1024003, ship: true);
            await GoAsync(b, 1024003, ship: true);
            // Open water away from the "Go ashore" (370, 280, radius 45) and "To the high seas" circles.
            await TeleportAsync(a, 310f, 320f);
            await TeleportAsync(b, 320f, 320f);
            Assert.False(OnServer(context => Session(a).MayAttackPlayer(Session(b), out string _)), "PK allowed before the war");

            // War costs the fund.
            a.Command("GuildWar ItBlue");
            Assert.True(await HearAsync(a, "Declaring war costs"), "war declared on an empty fund");
            OnServer(_ => red.Fund = 2_000_000);
            a.Command("GuildWar ItBlue");
            Assert.True(await HearAsync(a, "are now at war"), "no war");
            Assert.True(await HearAsync(b, "are now at war"), "the enemy was not told");
            Assert.True(OnServer(context => GuildDirectory.AtWar(context, "Itwara", "Itwarb")));
            string refusal = OnServer(_ =>
            {
                ClientSession sa = Session(a), sb = Session(b);
                return $"scenes {sa.Scene}/{sb.Scene}, inworld {sb.InWorld}, hp {sb.Hp}, sunk {sb.SeaSunk}, atsea {sa.AtSea}/{sb.AtSea}; ";
            });
            Assert.True(OnServer(context => Session(a).MayAttackPlayer(Session(b), out string why)), "no PK between warring guilds: " + refusal);
            DateTime deadline = GameClock.UtcNow.AddSeconds(40);
            while (GameClock.UtcNow < deadline && !Heard(b, "attacks your ship"))
            {
                // Bring a battery to bear: sail across the enemy's bow and click his ship.
                a.MoveTo(a.World.Self.X, a.World.Self.Z + 40f);
                await Pump(a, 800);
                Entity? enemy = a.World.Entities.Values.FirstOrDefault(e => e.Kind is ObjectKind.SeaPlayer or ObjectKind.OceanPlayer);
                if (enemy != null) a.Interact(enemy.Id);
                await Pump(a, 600);
                await Pump(b, 100);
                if (!Heard(b, "attacks your ship")) await TeleportAsync(b, a.World.Self.X + 25f, a.World.Self.Z);
            }
            Assert.True(Heard(b, "Itwara attacks your ship"), "no broadside between warring guilds (PK switches off)");
            Assert.Equal(0, OnServer(_ => Session(a).Notoriety));

            // Siege of Athens: declared, started (GM), barbette sunk by the besiegers -> the port changes hands.
            a.Command("SiegeDeclare Athens");
            Assert.True(await HearAsync(a, "must reach level 5"), "a level-1 guild bid for a siege");
            OnServer(_ =>
            {
                red.Level = 5;
                blue.Level = 5;
                return 0;
            });
            a.Command("SiegeDeclare Athens 300000");
            Assert.True(await HearAsync(a, "declares a siege of Athens"), "siege not declared");
            Assert.True(await HearAsync(b, "declares a siege of Athens"), "siege not announced");
            a.Say("/siegestart Athens");
            Assert.True(await HearAsync(a, "The siege of Athens has begun"), "siege did not begin");
            PortSiege siege = OnServer(context => SiegeDirectory.Of(context).SiegeOf("Athens")!);
            Assert.True(siege.Active);
            Assert.Equal(1 + Context.Data.Rules.Siege.DefenderShips, siege.Ships.Count);
            SeaNpcState barbette = OnServer(context => SeaWorld.Of(context).Find(siege.BarbetteId, 1024003)!);
            Assert.NotNull(barbette);
            Assert.True(await a.PumpUntilAsync(() => a.World.Find(siege.BarbetteId) != null, Wait), "the barbette is not shown");

            // A captain of another guild cannot touch the defences.
            await TeleportAsync(b, barbette.Definition.X + 12f, barbette.Definition.Z);
            b.Interact(siege.BarbetteId);
            Assert.True(await HearAsync(b, "Only the besieging guild"), "a non-besieger fired at the barbette");

            OnServer(context =>
            {
                barbette.Hull = 1;
                // The defenders are tested by their fire elsewhere; here they would sink the besieger before he gets a shot in.
                foreach (int id in siege.Ships.Where(id => id != siege.BarbetteId))
                    if (SeaWorld.Of(context).Find(id, 1024003) is { } guard) SeaWorld.Of(context).Sink(guard);
                return 0;
            });
            DateTime until = GameClock.UtcNow.AddSeconds(60);
            while (GameClock.UtcNow < until && !Heard(a, "Athens has fallen"))
            {
                if (a.World.SceneId != 1024003) await GoAsync(a, 1024003, ship: true);
                // The barbette and its defenders fire back: keep the besieger afloat and alongside, bring a battery to bear.
                OnServer(_ =>
                {
                    ClientSession captain = Session(a);
                    captain.SetShipHull(captain.ShipHullMax);
                    // and his crew on its feet: with every sailor wounded the guns fall silent for good
                    captain.SetSailors(captain.Character.Sailors + captain.Character.SailorsWounded, 0);
                    return 0;
                });
                await TeleportAsync(a, barbette.Definition.X + 12f, barbette.Definition.Z);
                a.Interact(siege.BarbetteId);
                await a.PumpUntilAsync(() => Heard(a, "Athens has fallen"), TimeSpan.FromSeconds(4));
                if (!Heard(a, "Athens has fallen")) await TeleportAsync(a, barbette.Definition.X, barbette.Definition.Z + 12f);
                a.Interact(siege.BarbetteId);
                await a.PumpUntilAsync(() => Heard(a, "Athens has fallen"), TimeSpan.FromSeconds(4));
            }
            if (!Heard(a, "Athens has fallen"))
                lock (_notices[a]) _output.WriteLine("besieger heard: " + string.Join(" | ", _notices[a].TakeLast(15)));
            _output.WriteLine(OnServer(context =>
            {
                ClientSession captain = Session(a);
                (float x, float z) = captain.Mover!.Now();
                return $"besieger scene {captain.Scene} at ({x:F1}, {z:F1}) sunk {captain.SeaSunk}; barbette at ({barbette.Definition.X:F1}, {barbette.Definition.Z:F1}) "
                    + $"hull {barbette.Hull} dead {barbette.Dead} gone {barbette.Gone}; siege {SiegeDirectory.Of(context).SiegeOf("Athens")?.Active}";
            }));
            Assert.True(Heard(a, "Athens has fallen"), "the barbette did not fall");
            Assert.Equal("ItRed", OnServer(context => GuildDirectory.HolderOf(context, "Athens")?.Name));
            Assert.Null(OnServer(context => SiegeDirectory.Of(context).SiegeOf("Athens")));

            // Tax: a share of every purchase in Athens goes to the holder's fund.
            await GoAsync(b, 1024001);
            int before = OnServer(_ => red.Fund);
            OnServer(context =>
            {
                SiegeDirectory.Of(context).CollectTax(Session(b), 10000);
                return 0;
            });
            Assert.Equal(before, OnServer(_ => red.Fund)); // credited hourly, not at once
            OnServer(context =>
            {
                SiegeDirectory.Of(context).PayTaxes();
                return 0;
            });
            Assert.Equal(before + 10000 * Context.Data.Rules.Siege.TaxPercent / 100, OnServer(_ => red.Fund));
            a.Command("SiegeInfo");
            Assert.True(await HearAsync(a, "Athens: held by ItRed"), "siege info does not show the holder");

            // A second siege, won by ItBlue: half of ItRed's treasury is plundered, ItRed loses 30 % commerce (research 6.2).
            SiegeRules siegeRules = Context.Data.Rules.Siege;
            int cooldown = siegeRules.SiegeCooldownMinutes;
            try
            {
                siegeRules.SiegeCooldownMinutes = 0;
                OnServer(_ =>
                {
                    blue.Fund = 1_000_000;
                    red.Fund = 400_000;
                    red.Commerce = 1000;
                    return 0;
                });
                b.Command("SiegeDeclare Athens");
                Assert.True(await HearAsync(b, "ItBlue declares a siege of Athens"), "second siege not declared");
                b.Say("/siegestart Athens");
                Assert.True(await HearAsync(b, "ItBlue attacks the Athens Barbette"), "second siege did not begin");
                OnServer(context =>
                {
                    PortSiege second = SiegeDirectory.Of(context).SiegeOf("Athens")!;
                    SeaNpcState fort = SeaWorld.Of(context).Find(second.BarbetteId, 1024003)!;
                    SeaWorld.Of(context).Sink(fort);
                    SiegeDirectory.Of(context).OnShipSunk(Session(b), fort);
                    return 0;
                });
                Assert.Equal("ItBlue", OnServer(context => GuildDirectory.HolderOf(context, "Athens")?.Name));
                Assert.Equal(200_000, OnServer(_ => red.Fund));
                Assert.Equal(1_000_000 - siegeRules.SiegeFee + 200_000, OnServer(_ => blue.Fund)); // default bid
                Assert.Equal(700, OnServer(_ => red.Commerce));
            }
            finally
            {
                siegeRules.SiegeCooldownMinutes = cooldown;
            }
        }
        finally
        {
            (rules.FounderSkillLevel, rules.CreationFee, rules.RequireSupporters) = (level, fee, supporters);
        }
    }

    // ---------------------------------------------------------------- 5. sea exits at ocean port marks

    private List<SceneLink> OceanPortMarks()
        => SceneLinks.Load(Context.Settings).Links
            .Where(link => link.Scene / 1000 == 1000 && !link.Sail && link.Radius > 0f && link.TargetScene > 0 && link.TargetScene / 1000 != 1000
                && Context.Data.Scenes.Exists(link.TargetScene))
            .OrderBy(link => link.Scene).ThenBy(link => link.Id).ToList();

    /// <summary>Where a ship sailing at the mark from 40 units out to sea stops (straight, routed or at the coast).</summary>
    private static (float X, float Z)? CoastStop(NavGrid grid, SceneLink link)
    {
        // Ships come from the open sea: start 40-120 units away, in the scene's main body of water.
        for (float distance = 40f; distance <= 120f; distance += 40f)
            for (int degrees = 0; degrees < 360; degrees += 15)
            {
                double angle = degrees * Math.PI / 180.0;
                float sx = link.X + (float)Math.Sin(angle) * distance, sz = link.Z + (float)Math.Cos(angle) * distance;
                if (!ClientSession.InMainWater(grid, sx, sz)) continue;
                return ClientSession.MoveEnd(grid, sx, sz, link.X, link.Z);
            }
        return null;
    }

    [ClientInstallFact]
    public void Every_ocean_port_mark_takes_a_ship_stopped_at_the_coast()
    {
        List<SceneLink> marks = OceanPortMarks();
        Assert.True(marks.Count >= 30, $"only {marks.Count} ocean port marks");
        var failures = new List<string>();
        int onLand = 0;
        foreach (SceneLink link in marks)
        {
            NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, link.Scene, atSea: true);
            if (grid == null) continue;
            if (!grid.IsWalkable(link.X, link.Z)) onLand++;
            (float X, float Z)? stop = CoastStop(grid, link);
            float reach = ClientSession.SeaExitReach(Context, link);
            if (stop == null || link.DistanceTo(stop.Value.X, stop.Value.Z) > reach)
            {
                List<(float X, float Z)>? path = stop == null ? null : grid.FindPath(stop.Value.X, stop.Value.Z, link.X, link.Z, 2_000_000, 24);
                _output.WriteLine($"  {link.Name}: centre main water {ClientSession.InMainWater(grid, link.X, link.Z)}, walkable {grid.IsWalkable(link.X, link.Z)}, "
                    + $"cell {grid.CellSize}, path from the stop with a big budget: {(path == null ? "none" : path.Count + " legs, ends " + path[^1])}");
            }
            if (stop == null || link.DistanceTo(stop.Value.X, stop.Value.Z) > reach)
                failures.Add($"{link.Name} ({link.Id}, scene {link.Scene}): stop {(stop == null ? "none" : $"{link.DistanceTo(stop.Value.X, stop.Value.Z):F1}")} > reach {reach:F1} (radius {link.Radius})");
        }
        _output.WriteLine($"{marks.Count} ocean port marks, {onLand} with the centre on land");
        foreach (string failure in failures) _output.WriteLine(failure);
        Assert.Empty(failures);
    }

    /// <summary>A click on a port mark must bring the captain into the port: no hostile ship is stationed where her watch covers
    /// the way in. (A Ryukyu Terror's station of 2026-12-29 lay on land, was put afloat at Nagasaki's mark, and every captain
    /// who clicked it was drawn into a level 110 battle.) Ships that sail a lane pass by and are not meant.</summary>
    [ClientInstallFact]
    public void No_hostile_ship_is_stationed_at_a_port_mark()
    {
        var failures = new List<string>();
        int compared = 0;
        SeaWorld sea = SeaWorld.Of(Context);
        List<(SeaNpcDefinition Ship, float HomeX, float HomeZ)> stations;
        lock (Context.World.Sync)
        {
            foreach (int map in OceanPortMarks().Select(link => link.Scene).Distinct()) sea.EnsureWorldSpawns(map);
            stations = sea.All.Where(s => s.Definition is { Aggressive: true, Transient: false } d && d.Route.Count < 2 && !SeaWorld.IsTraffic(d))
                .Select(s => (s.Definition, s.HomeX, s.HomeZ)).ToList();
        }
        foreach (SceneLink link in OceanPortMarks())
        {
            NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, link.Scene, atSea: true);
            if (grid == null || CoastStop(grid, link) is not { } stop) continue;
            foreach ((SeaNpcDefinition ship, float homeX, float homeZ) in stations.Where(s => s.Ship.Scene == link.Scene))
            {
                compared++;
                float distance = MathF.Sqrt((homeX - stop.X) * (homeX - stop.X) + (homeZ - stop.Z) * (homeZ - stop.Z));
                float watch = ship.AggroRadius + (ship.WanderRadius > 0 ? ship.WanderRadius : sea.Combat.Ai.WanderRadius);
                if (distance <= watch) failures.Add($"{ship.Name} ({ship.Id}) lies {distance:F1} from the stop at '{link.Name}', watch {ship.AggroRadius:F1} + {watch - ship.AggroRadius:F1}");
            }
        }
        _output.WriteLine($"{compared} pairs compared, {stations.Count} stations");
        foreach (string failure in failures) _output.WriteLine(failure);
        Assert.True(compared > 0);
        Assert.Empty(failures);
    }

    /// <summary>
    /// World-map exits require a click on their marker (d71d216, 2026-12-13, ClientSession.SeaExits: the once-a-second sea
    /// exit check skips the world maps). So a ship stopped at the coast in front of a port mark stays on the map until the
    /// mark is clicked, and the click from that stop enters the port.
    /// </summary>
    [ClientInstallFact]
    public async Task Ocean_port_mark_is_entered_by_its_click_from_the_coast_stop_not_by_the_sea_exit_tick()
    {
        using GameClient client = await JoinAsync("itseaexits");
        var failures = new List<string>();
        int tried = 0;
        foreach (SceneLink link in OceanPortMarks())
        {
            NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, link.Scene, atSea: true);
            if (grid == null || CoastStop(grid, link) is not { } stop) continue;
            tried++;
            if (client.World.SceneId != link.Scene) await GoAsync(client, link.Scene, ship: true);
            // game time, run fast: nothing is asked of the server meanwhile
            using (GameClock.Faster(5)) await client.PumpForAsync(TimeSpan.FromMilliseconds(1300));
            // The once-a-second check (not a move) must not take the mark: teleport to where the ship stops and let a tick pass.
            await TeleportAsync(client, stop.X, stop.Z);
            bool taken;
            using (GameClock.Faster(5)) taken = await client.PumpUntilAsync(() => client.World.SceneId != link.Scene, GameClock.ToReal(TimeSpan.FromSeconds(1.5)));
            if (taken)
            {
                failures.Add($"{link.Name} ({link.Id}) in {link.Scene}: the sea exit tick took the mark without a click (now in {client.World.SceneId})");
                await GoAsync(client, link.Scene, ship: true);
                continue;
            }
            // A click on the mark (its anchor ring has the link's id) sails to the approach and enters the port.
            client.Interact(link.Id);
            // (scene 0 is the moment between leaving the sea and the port's enter: wait for the port itself)
            if (!await client.PumpUntilUnderWayAsync(() => client.World.SceneId != link.Scene && client.World.SceneId != 0, TimeSpan.FromSeconds(30)))
            {
                failures.Add($"{link.Name} ({link.Id}) in {link.Scene}: the click from ({stop.X:F1}, {stop.Z:F1}), {link.DistanceTo(stop.X, stop.Z):F1} from the mark, did not enter the port");
                continue;
            }
            if (client.World.SceneId != link.TargetScene)
                failures.Add($"{link.Name} ({link.Id}): entered {client.World.SceneId}, expected {link.TargetScene}");
            await GoAsync(client, link.Scene, ship: true);
        }
        _output.WriteLine($"{tried} marks tried");
        foreach (string failure in failures) _output.WriteLine(failure);
        Assert.Empty(failures);
    }

    // ---------------------------------------------------------------- playthrough: Lisbon route and arrival

    private async Task<List<(float X, float Z)>> TrackAsync(GameClient client, TimeSpan limit)
    {
        var samples = new List<(float X, float Z)>();
        // game time: the ship's minute of sailing on a faster clock, sampled every 150 game ms as before
        using var gear = ClockGear.WhileMoving(client);
        DateTime end = GameClock.UtcNow + limit;
        int still = 0;
        while (GameClock.UtcNow < end && still < 6)
        {
            gear.Shift();
            await client.PumpForAsync(TimeSpan.FromMilliseconds(150));
            lock (World.Sync)
            {
                if (client.World.SceneId != 1000001) break;
                ClientSession session = Session(client);
                (float x, float z) = session.Mover!.Now();
                if (samples.Count > 0 && MathF.Abs(samples[^1].X - x) < 0.01f && MathF.Abs(samples[^1].Z - z) < 0.01f && session.RouteLegsLeft == 0) still++;
                else still = 0;
                samples.Add((x, z));
            }
        }
        return samples;
    }

    [ClientInstallFact]
    public async Task World_map_route_towards_lisbon_never_gets_stuck()
    {
        using GameClient client = await JoinAsync("itlisbonroute");
        await GoAsync(client, 1000001, ship: true);
        NavGrid grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, 1000001, atSea: true)!;
        await TeleportAsync(client, 300f, -290f);
        (float sx, float sz) = OnServer(_ => Session(client).Mover!.Now());
        _output.WriteLine($"start ({sx:F1}, {sz:F1}) open {grid.IsWalkable(sx, sz)} main {ClientSession.InMainWater(grid, sx, sz)}; "
            + $"target open {grid.IsWalkable(240f, -300f)} main {ClientSession.InMainWater(grid, 240f, -300f)}");
        client.MoveTo(240f, -300f);
        List<(float X, float Z)> track = await TrackAsync(client, TimeSpan.FromSeconds(60));
        (float ex, float ez) = track.Count > 0 ? track[^1] : (sx, sz);
        _output.WriteLine($"first order: {track.Count} samples, ended ({ex:F1}, {ez:F1}), scene {client.World.SceneId}");
        // The old dead end (190.4, -248.7): an order from there now leads out (first leg into the main water).
        (float ox, float oz) = ClientSession.MoveEnd(grid, 190.4f, -248.7f, 328f, -277f);
        Assert.True(MathF.Sqrt((ox - 190.4f) * (ox - 190.4f) + (oz + 248.7f) * (oz + 248.7f)) > 20f, $"still stuck at the old dead end, ends ({ox:F1}, {oz:F1})");
        if (client.World.SceneId != 1000001) return; // the route took the ship into a port: not stuck
        Assert.True(ClientSession.InMainWater(grid, ex, ez), $"the ship stopped in a pocket at ({ex:F1}, {ez:F1})");
        // From wherever it stopped, every further order must start a leg (or be refused in words).
        foreach ((float tx, float tz) in new[] { (328f, -277f), (300f, -290f), (ex + 30f, ez - 30f) })
        {
            int moves = client.World.Self.MoveCount;
            client.MoveTo(tx, tz);
            await Pump(client, 600);
            if (client.World.SceneId != 1000001) return;
            (float nx, float nz) = OnServer(_ => Session(client).Mover!.Now());
            (float dx, float dz) = OnServer(_ => (Session(client).Mover!.DestinationX, Session(client).Mover!.DestinationZ));
            bool moved = client.World.Self.MoveCount > moves;
            _output.WriteLine($"order ({tx}, {tz}) from ({ex:F1}, {ez:F1}): placements {client.World.Self.MoveCount - moves}, dest ({dx:F1}, {dz:F1}), now ({nx:F1}, {nz:F1})");
            Assert.True(moved, $"order to ({tx}, {tz}) from ({ex:F1}, {ez:F1}) started no leg");
            List<(float X, float Z)> more = await TrackAsync(client, TimeSpan.FromSeconds(40));
            if (client.World.SceneId != 1000001) return;
            if (more.Count > 0) (ex, ez) = more[^1];
        }
    }

    [ClientInstallFact]
    public async Task Go_to_a_land_scene_arrives_on_the_walk_patch_at_an_arrival_point()
    {
        using GameClient client = await JoinAsync("itlisbonarrive");
        await GoAsync(client, 1011002);
        (float x, float z) = OnServer(_ => Session(client).Mover!.Now());
        _output.WriteLine($"arrived at ({x:F1}, {z:F1})");
        Assert.False(MathF.Abs(x + 24.4f) < 3f && MathF.Abs(z + 12.3f) < 3f, "placed under the tree canopy at the walk patch centre");
        NavGrid? walk = SceneNavigation.ForMovement(Context.Settings.ResourcePath, 1011002, atSea: false);
        if (walk != null) Assert.True(walk.IsWalkable(x, z), "arrival off the walk patch");
        // Go ashore -> Lisbon Port (generated link ids differ between the 0.70 and 1.21 sets)
        SceneLink arrival = SceneLinks.Load(Context.Settings).Links.First(link => link.Scene == 1011003 && link.TargetScene == 1011002 && link.Name == "Go ashore");
        Assert.True(MathF.Abs(x - arrival.TargetX) < 6f && MathF.Abs(z - arrival.TargetZ) < 6f, "not at the dock arrival point");
    }
}
