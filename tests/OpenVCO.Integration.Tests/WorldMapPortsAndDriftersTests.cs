using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The world maps' ports and drifters (ClientSession.WorldPorts, SeaWorld.Drifters, docs/sea-combat.md, docs/audit-treasure.md):
/// every port mark carries the 0.70 anchor ring 4000256 (the link: a click goes offshore) and the beacon 4000284 (anchor
/// cursor: a click puts in at the dock directly, skipping the offshore scene, and is refused right after an attack); drifters
/// float along the sea lanes of each world map as the 0.70 cargo wreck 4000276 and break up alongside for map pieces.
/// </summary>
[Collection("server")]
public sealed class WorldMapPortsAndDriftersTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int HighSeas = 1000001, AthensOffshore = 1024003, AthensPort = 1024002;

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _log = new();

    public WorldMapPortsAndDriftersTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var log = new List<string>();
        client.SystemMessageReceived += message => { lock (log) log.Add(message.Text); };
        _log[client] = log;
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private ClientSession Session(GameClient client)
    {
        lock (Context.World.Sync) return Context.World.Sessions.Last(s => s.InWorld && s.Name == Name(client.Options.Account));
    }

    private int Heard(GameClient client) { lock (_log[client]) return _log[client].Count; }

    private bool HeardSince(GameClient client, int from, string fragment)
    {
        lock (_log[client]) return _log[client].Skip(from).Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task ShipToAsync(GameClient client, int scene)
    {
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 1300);
    }

    private static async Task TeleportAsync(GameClient client, float x, float z)
    {
        client.Say(FormattableString.Invariant($"/tp {x} {z} hold"));
        await Pump(client, 600);
    }

    private NavGrid Grid(int scene) => SceneNavigation.ForMovement(Context.Settings.ResourcePath, scene, atSea: true)!;

    /// <summary>Main water about <paramref name="distance"/> from (x, z) (the first of 32 bearings that is open).</summary>
    private (float X, float Z) WaterAround(int scene, float x, float z, float distance)
    {
        NavGrid grid = Grid(scene);
        for (int i = 0; i < 32; i++)
        {
            double angle = i * Math.PI / 16;
            float px = x + (float)Math.Sin(angle) * distance, pz = z + (float)Math.Cos(angle) * distance;
            if (ClientSession.InMainWater(grid, px, pz)) return (px, pz);
        }
        throw new Xunit.Sdk.XunitException($"no main water {distance} from ({x}, {z}) in {scene}");
    }

    private SceneLink PortLink(string name) => SceneLinks.Load(Context.Settings).Links.First(link => link.Scene == HighSeas && link.Name == "To " + name);

    private int BeaconOf(GameClient client, SceneLink link)
        => client.World.Entities.Values.First(e => e.Model == ClientSession.PortBeaconModel && Math.Abs(e.Int("SelectState") - ClientSession.PortBeaconSelectState) == 0
            && e.Properties.TryGetValue("Name", out object? n) && n is string s && link.Name.EndsWith(s, StringComparison.Ordinal)).Id;

    [ClientInstallFact]
    public async Task Port_marks_show_a_ring_and_a_beacon_and_the_beacon_puts_in_at_the_dock_directly()
    {
        SceneLink athens = PortLink("Athens");
        using GameClient client = await JoinAsync("itworldport");
        await ShipToAsync(client, HighSeas);

        // the ring is the link itself (door cursor), the beacon carries the anchor cursor
        Assert.True(await client.PumpUntilAsync(() => client.World.Entities.ContainsKey(athens.Id), Wait), "no anchor ring at the Athens mark");
        Assert.Equal(ClientSession.PortRingModel, client.World.Entities[athens.Id].Model);
        Assert.Equal(ObjectKind.Door, client.World.Entities[athens.Id].Kind);
        int beacon = BeaconOf(client, athens);
        Assert.Equal(ObjectKind.Door, client.World.Entities[beacon].Kind);
        // The visual ring can sit closer to the pier than the ship's navigable approach.
        Assert.Equal(0f, client.World.Entities[athens.Id].Y);
        int beacons = client.World.Entities.Values.Count(e => e.Model == ClientSession.PortBeaconModel);
        _output.WriteLine($"{beacons} port beacons on {HighSeas}");
        Assert.True(beacons >= 20, "too few port beacons on the west world map");

        // right after an attack the beacon refuses (as every way out of a scene)
        (float wx, float wz) = WaterAround(HighSeas, athens.X, athens.Z, 45f);
        (float rx, float rz) = ClientSession.Afloat(Grid(HighSeas), client.World.Entities[athens.Id].X, client.World.Entities[athens.Id].Z) ?? throw new Xunit.Sdk.XunitException("no water at the Athens mark");
        await TeleportAsync(client, rx, rz);
        lock (Context.World.Sync) Session(client).MarkAttacked();
        int from = Heard(client);
        client.Interact(beacon);
        Assert.True(await client.PumpUntilAsync(() => HeardSince(client, from, "without being attacked"), Wait), "no refusal right after an attack");
        await Pump(client, 1500);
        Assert.Equal(HighSeas, client.World.SceneId);
        lock (Context.World.Sync) Session(client).ResetSceneState();

        // from open water: the ship sails to Athens and lands at the dock, never entering Athens Offshore
        await TeleportAsync(client, wx, wz);
        var seen = new HashSet<int>();
        client.Interact(beacon);
        await Pump(client, 650);
        Assert.Equal(HighSeas, client.World.SceneId);
        bool docked = await client.PumpUntilUnderWayAsync(() => { seen.Add(client.World.SceneId); return client.World.SceneId == AthensPort && client.World.Self.MoveCount > 0; }, TimeSpan.FromSeconds(90));
        Assert.True(docked, $"the Athens beacon did not put in at Athens Port (scenes seen: {string.Join(", ", seen)})");
        Assert.DoesNotContain(AthensOffshore, seen);
        Assert.False(Session(client).AtSea);

        // the ring still leads offshore
        await ShipToAsync(client, HighSeas);
        await TeleportAsync(client, wx, wz);
        client.Interact(athens.Id);
        await Pump(client, 650);
        Assert.Equal(HighSeas, client.World.SceneId);
        Assert.True(await client.PumpUntilUnderWayAsync(() => client.World.SceneId == AthensOffshore && client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(90)),
            "the Athens ring did not lead into Athens Offshore");

        // a second port: Lisbon's beacon puts in at Lisbon's dock
        SceneLink lisbon = PortLink("Lisbon");
        SceneLink? lisbonAshore = SceneLinks.Load(Context.Settings).InScene(lisbon.TargetScene)
            .FirstOrDefault(link => !link.Sail && link.Radius > 0f && link.TargetScene > 0 && !Context.Data.Scenes.IsSea(link.TargetScene));
        Assert.NotNull(lisbonAshore);
        await ShipToAsync(client, HighSeas);
        (float lx, float lz) = WaterAround(HighSeas, lisbon.X, lisbon.Z, 40f);
        await TeleportAsync(client, lx, lz);
        client.Interact(BeaconOf(client, lisbon));
        Assert.True(await client.PumpUntilUnderWayAsync(() => client.World.SceneId == lisbonAshore!.TargetScene && client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(90)),
            $"the Lisbon beacon did not put in at {lisbonAshore!.TargetScene}");
    }

    [Client070InstallFact]
    public async Task Every_world_map_exit_has_a_reachable_marker_and_enters_its_destination()
    {
        using GameClient client = await JoinAsync("itworldlinks");
        SceneLinkData links = SceneLinks.Load(Context.Settings);
        SceneLink[] exits = links.Links.Where(link => SeaWorld.IsOceanScene(link.Scene)
            && !link.Sail && link.Radius > 0f && link.TargetScene > 0).ToArray();
        Assert.True(exits.Length > 60);
        var failures = new List<string>();
        int docks = 0;
        int shoreMarkers = 0, returns = 0;
        int raised = 0;
        foreach (SceneLink link in exits)
        {
            if (!await ShowMarkers(link)) continue;
            var ring = client.World.Entities[link.Id];
            (float X, float Z) approach = (ring.X, ring.Z);
            if (link.WorldMapRingPosition is [float rx, float rz])
            {
                Assert.Equal((rx, rz), (ring.X, ring.Z));
                approach = ClientSession.Afloat(Grid(link.Scene), rx, rz)!.Value;
                Assert.InRange(MathF.Sqrt(MathF.Pow(approach.X - rx, 2) + MathF.Pow(approach.Z - rz, 2)), 0, 3.5f);
                shoreMarkers++;
            }
            if (SceneNavigation.ForMovement(Context.Settings.ResourcePath, link.Scene, atSea: true) is { IsWaterLevel: true } grid
                && !ClientSession.InMainWater(grid, approach.X, approach.Z))
                failures.Add($"{link.Scene} {link.Name}: approach outside main water at ({approach.X:F1}, {approach.Z:F1})");

            SceneLink? dock = SeaWorld.IsOceanScene(link.TargetScene) || !Context.Data.Scenes.IsSea(link.TargetScene)
                ? null : links.InScene(link.TargetScene).Where(exit => !exit.Sail && exit.Radius > 0f
                    && exit.TargetScene > 0 && !Context.Data.Scenes.IsSea(exit.TargetScene))
                .OrderBy(exit => exit.Id).FirstOrDefault();
            await EnterMarker(ring.Id, link.TargetScene);
            // Ulleung is a village exit with no fitted town model. Its ring uses the chart approach.
            if ((link.WorldMapRingPosition != null || link.TargetScene == 1060001) && client.World.SceneId == link.TargetScene)
            {
                var back = links.InScene(link.TargetScene).Single(r => r.TargetScene == link.Scene);
                client.Say(FormattableString.Invariant($"/tp {back.X} {back.Z} hold"));
                client.Interact(back.Id);
                Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == link.Scene && client.World.Self.MoveCount > 0, Wait),
                    $"Failed to sail back from {link.Name}");
                // the scene change can come a pump before the new position (a loaded full run read the harbour's spot)
                await client.PumpUntilAsync(() => MathF.Sqrt(MathF.Pow(client.World.Self.X - ring.X, 2) + MathF.Pow(client.World.Self.Z - ring.Z, 2)) <= 3.5f, TimeSpan.FromSeconds(5));
                var self = client.World.Self;
                float gap = MathF.Sqrt(MathF.Pow(self.X - ring.X, 2) + MathF.Pow(self.Z - ring.Z, 2));
                Assert.True(gap <= 3.5f && ClientSession.InMainWater(Grid(link.Scene), self.X, self.Z),
                    $"{link.Name} spawned {gap} from the anchor at {self.X}, {self.Z}");
                returns++;
            }
            if (dock == null || !await ShowMarkers(link)) continue;
            bool IsBeacon(OpenVCO.Client.World.Entity e) => e.Model == ClientSession.PortBeaconModel && link.Name == "To " + e.Name;
            // (placed, not only announced: under load the position can come a pump after the object)
            if (!await client.PumpUntilAsync(() => client.World.Entities.Values.Any(e => IsBeacon(e) && (e.X != 0 || e.Z != 0)), Wait))
            {
                failures.Add($"{link.Scene} {link.Name}: dock beacon missing");
                continue;
            }
            docks++;
            var beacon = client.World.Entities.Values.Single(IsBeacon);
            if (link.WorldMapBeaconPosition is [float bx, float by, float bz])
            {
                Assert.Equal((bx, by, bz), (beacon.X, beacon.Y, beacon.Z));
                Assert.True(beacon.Y > ring.Y, $"{link.Name}: the city beacon is not elevated");
                raised++;
            }
            await EnterMarker(beacon.Id, dock.TargetScene);

            async Task EnterMarker(int id, int targetScene)
            {
                // Starting at the approach isolates object identity and destination from the length of the voyage.
                client.Say(FormattableString.Invariant($"/tp {approach.X} {approach.Z} hold"));
                client.Interact(id);
                if (!await client.PumpUntilAsync(() => client.World.SceneId == targetScene && client.World.Self.MoveCount > 0, Wait))
                    failures.Add($"{link.Scene} {link.Name}: marker {id} did not enter {targetScene}");
            }
        }
        _output.WriteLine($"{exits.Length} world-map links, {returns} return trips and {docks} direct docks checked, {shoreMarkers} shoreline rings and {raised} raised city beacons");
        foreach (string failure in failures) _output.WriteLine(failure);
        Assert.True(docks >= 40);
        Assert.True(shoreMarkers >= 61);
        Assert.True(returns >= 62);
        Assert.True(raised >= 40);
        Assert.Empty(failures);

        async Task<bool> ShowMarkers(SceneLink link)
        {
            client.Say("/ship " + link.Scene);
            if (await client.PumpUntilAsync(() => client.World.SceneId == link.Scene && client.World.Entities.TryGetValue(link.Id, out var mark) && (mark.X != 0f || mark.Z != 0f), Wait)) // created first, placed by the next packet
                return true;
            failures.Add($"{link.Scene} {link.Name}: marker missing");
            return false;
        }
    }

    [ClientInstallFact]
    public async Task World_map_drifters_float_on_the_sea_lanes_and_break_up_alongside()
    {
        TreasureRules rules = TreasureBook.For(Context.Settings).Rules;
        Assert.All(rules.Drifters, kind => Assert.Equal(4000198, kind.Model));
        Assert.All(rules.Drifters, kind => Assert.Equal(4000276, kind.OceanModel));
        using GameClient client = await JoinAsync("itworlddrift");
        await ShipToAsync(client, HighSeas);
        SeaWorld sea = SeaWorld.Of(Context);
        List<SeaNpcState> drifters;
        lock (Context.World.Sync) drifters = sea.InScene(HighSeas).Where(ship => SeaWorld.IsDrifter(ship.Definition)).ToList();
        _output.WriteLine($"{drifters.Count} drifters on {HighSeas} along {sea.SeaLanes(HighSeas).Count} lanes");
        Assert.Equal(rules.Drifters.Sum(kind => kind.PerMap), drifters.Count);
        NavGrid grid = Grid(HighSeas);
        Assert.All(drifters, ship => Assert.True(ClientSession.InMainWater(grid, ship.Definition.X, ship.Definition.Z), $"{ship.Definition.Id} is not on the main water"));
        Assert.All(drifters, ship => Assert.Equal(4000276, ship.Definition.Model));
        // not all in one place: spread over the map
        Assert.True(drifters.Select(ship => ((int)(ship.Definition.X / 200), (int)(ship.Definition.Z / 200))).Distinct().Count() >= 6, "the drifters are not spread along the lanes");

        // a click sails alongside and the crew breaks it up there: pieces or nothing, no move offshore, no fight
        SeaNpcState target = drifters.First(ship => !ship.Dead && ship.Definition.Loot == "IDName00000325");
        Assert.True(await client.PumpUntilAsync(() => client.World.Entities.ContainsKey(target.Definition.Id), Wait), "the drifter is not shown");
        Assert.Equal("Wreckage Drifters", client.World.Entities[target.Definition.Id].Name);
        (float tx, float tz) = WaterAround(HighSeas, target.Definition.X, target.Definition.Z, 25f);
        await TeleportAsync(client, tx, tz);
        int from = Heard(client);
        TreasureDrifter wreckage = rules.Drifters.Single(kind => kind.Name == target.Definition.Loot);
        Assert.InRange(wreckage.TelescopeChancePercent, 1, 99);
        Assert.Equal(9, wreckage.TelescopeMaxLevel);
        int originalChance = wreckage.TelescopeChancePercent;
        try
        {
            lock (Context.World.Sync) wreckage.TelescopeChancePercent = 100;
            client.Interact(target.Definition.Id);
            // WRECK-01 (Soldier96 rc8): alongside, the ship enters a salvage scene where each find floats as a crate
            Assert.True(await client.PumpUntilAsync(() => HeardSince(client, from, "its cargo is strewn over the water"), TimeSpan.FromSeconds(60)), "no salvage scene");
            Assert.Equal(sea.OpenSeaHost, client.World.SceneId);
            List<SeaNpcState> crates;
            lock (Context.World.Sync) crates = sea.All.Where(ship => SeaWorld.IsSalvageCrate(ship.Definition) && ship.Definition.Copy == Session(client).Copy && !ship.Gone).ToList();
            Assert.True(crates.Count >= 2, $"{crates.Count} crate(s): a telescope and at least one piece were expected");
            foreach (SeaNpcState crate in crates)
            {
                await TeleportAsync(client, crate.X, crate.Z);
                client.Interact(crate.Definition.Id);
                Assert.True(await client.PumpUntilAsync(() => crate.Gone, Wait), "a crate was not fished out");
            }
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == HighSeas, TimeSpan.FromSeconds(SeaWorld.ClearSeconds + 15)), "not back on the High Seas");
        }
        finally
        {
            lock (Context.World.Sync) wreckage.TelescopeChancePercent = originalChance;
        }
        Assert.True(target.Dead);
        Assert.Equal(HighSeas, client.World.SceneId);
        lock (Context.World.Sync)
        {
            var captain = Session(client);
            Assert.Contains(captain.Character.Bags![ViewId.BagEquip].Values, item => captain.TelescopeLevel(item.Name) > 0);
            Assert.Contains(rules.PieceItems, piece => captain.Owned(piece) > 0);
        }

        // offshore drifters wear the port-scale cargo wreck
        await ShipToAsync(client, AthensOffshore);
        lock (Context.World.Sync)
            Assert.All(sea.InScene(AthensOffshore).Where(ship => SeaWorld.IsDrifter(ship.Definition)), ship => Assert.Equal(4000198, ship.Definition.Model));
    }
}
