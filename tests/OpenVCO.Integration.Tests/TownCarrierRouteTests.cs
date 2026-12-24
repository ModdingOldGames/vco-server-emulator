using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Dock carriers (client TownLife porters, docs/city-life.md "Porters"): a carrier lifts goods at the quay (the Docker's pier,
/// in a city the warehouse or market) and carries them to the way into town (an exit named City or Town, else the inland
/// road, else the tavern door), where he goes in, or comes out with goods for the quay. Townsfolk keep out of the monster
/// zones (TownLife Zones, 2fe1919); a carrier whose only way to the gate ran through a zone (the crabs in the Istanbul Port
/// street; Istanbul Port has no monsters since 2026-12-22) stood on the pier holding his load for ever (owner screenshot 2026-12-21). Every settled port must have a drop-off
/// the carrier reaches from the quay on open ground clear of every monster zone, the same 4-neighbour walk the client's
/// GateRoutes flood takes.
/// </summary>
[Collection("server")]
public sealed class TownCarrierRouteTests
{
    private const int AthensPort = 1024002, IstanbulPort = 1026002;
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public TownCarrierRouteTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    /// <summary>The client's GateRank (TownLife.cs): City / Town 3, Inland / Suburb 2, Tavern 1; in a city a Port or Dock exit 4.</summary>
    internal static int GateRank(string name, bool city)
    {
        bool has(string w) => name.Contains(w, StringComparison.OrdinalIgnoreCase);
        if (has("sail") || has("sea") || has("dungeon")) return 0;
        if (city && (has("Port") || has("Dock"))) return 4;
        if (has("City") || has("Town")) return 3;
        if (has("Inland") || has("Suburb")) return 2;
        if (has("Tavern")) return 1;
        return 0;
    }

    /// <summary>Cells reached from the gate stand over open cells outside every zone (4 neighbours, as GateRoutes); null when the
    /// stand itself is shut or in a zone.</summary>
    internal static bool[]? Flood(NavGrid grid, float x, float z, IReadOnlyList<MonsterZones.Zone> zones)
    {
        bool clear(int cx, int cz)
        {
            if (!grid.IsOpen(cx, cz)) return false;
            (float px, float pz) = grid.Center(cx, cz);
            return !MonsterZones.Covers(zones, px, pz);
        }
        var start = grid.Cell(x, z);
        if (!clear(start.X, start.Z)) return null;
        var seen = new bool[grid.Width * grid.Height];
        var queue = new Queue<(int X, int Z)>();
        seen[start.Z * grid.Width + start.X] = true;
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            var (cx, cz) = queue.Dequeue();
            foreach ((int nx, int nz) in new[] { (cx - 1, cz), (cx + 1, cz), (cx, cz - 1), (cx, cz + 1) })
            {
                if (!clear(nx, nz) || seen[nz * grid.Width + nx]) continue;
                seen[nz * grid.Width + nx] = true;
                queue.Enqueue((nx, nz));
            }
        }
        return seen;
    }

    /// <summary>A port's carrier loop: to a gate (Clear), else a relay between two stacks on the quay (Relay: the monsters cut the
    /// quay off from every gate, as the crabs in the one street from the Istanbul Port pier did).</summary>
    private sealed record Route(int Scene, string Quay, string Gate, int Rank, bool Clear, bool Relay, string Why)
    {
        public bool Loops => Clear || Relay;
    }

    /// <summary>The client's relay (GateRoutes.Choose, QuaySpot): two stacks at least 5 m apart round the quay point, on open ground
    /// clear of the zones and joined to it by a walk that stays out of them.</summary>
    private static bool QuayRelay(NavGrid grid, float x, float z, IReadOnlyList<MonsterZones.Zone> zones)
    {
        var c = grid.Cell(x, z);
        (float X, float Z)? start = null;
        float best = float.MaxValue;
        for (int dz = -8; dz <= 8; dz++)
            for (int dx = -8; dx <= 8; dx++)
            {
                if (!grid.IsOpen(c.X + dx, c.Z + dz) || dx * dx + dz * dz >= best) continue;
                (float px, float pz) = grid.Center(c.X + dx, c.Z + dz);
                if (MonsterZones.Covers(zones, px, pz)) continue;
                start = (px, pz);
                best = dx * dx + dz * dz;
            }
        if (start == null) return false;
        bool[]? seen = Flood(grid, start.Value.X, start.Value.Z, zones);
        if (seen == null) return false;
        var spots = new List<(float X, float Z)>();
        for (int r = 5; r <= 38; r += 3)
            for (int i = 0; i < 24; i++)
            {
                float px = x + MathF.Sin(i * .2618f) * r, pz = z + MathF.Cos(i * .2618f) * r;
                if (!grid.IsWalkable(px, pz)) continue;
                var cell = grid.Cell(px, pz);
                if (seen[cell.Z * grid.Width + cell.X]) spots.Add((px, pz));
            }
        return spots.Any(a => spots.Any(b => (a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z) >= 25f));
    }

    private List<Route> Routes()
    {
        var links = SceneLinks.Load(_fixture.Server!.Settings);
        var routes = new List<Route>();
        var scenes = Context.Data.Npcs.Values.Where(n => n.Name == "Docker").Select(n => n.Scene).Distinct().OrderBy(s => s);
        foreach (int scene in scenes)
        {
            string place = TownLife.PlaceOf(Context, scene, atSea: false);
            if (place is not ("dock" or "city")) continue;
            NavGrid? grid = SceneNavigation.ForLand(TestEnvironment.ClientPath, scene);
            if (grid == null) continue;
            NpcDefinition docker = Context.Data.Npcs.Values.First(n => n.Scene == scene && n.Name == "Docker");
            IReadOnlyList<MonsterZones.Zone> zones = MonsterZones.Of(Context.Data, scene);
            var gates = links.InScene(scene).Where(l => !l.Sail).Select(l => (Link: l, Rank: GateRank(l.Name, place == "city")))
                .Where(g => g.Rank > 0).OrderByDescending(g => g.Rank).ToList();
            if (gates.Count == 0) continue; // no way into town: the client shuttles goods between two stacks on the quay
            // the berths lie on open quay near the Docker (QuaySpot): any walkable cell within 12 m of him clear of the zones
            var quay = new List<(int X, int Z)>();
            var dc = grid.Cell(docker.X, docker.Z);
            for (int dz = -12; dz <= 12; dz++)
                for (int dx = -12; dx <= 12; dx++)
                {
                    if (dx * dx + dz * dz > 144 || !grid.IsOpen(dc.X + dx, dc.Z + dz)) continue;
                    (float px, float pz) = grid.Center(dc.X + dx, dc.Z + dz);
                    if (!MonsterZones.Covers(zones, px, pz)) quay.Add((dc.X + dx, dc.Z + dz));
                }
            Route? best = null;
            foreach (var (link, rank) in gates)
            {
                var stand = grid.NearestWalkable(link.X, link.Z, 6);
                string why;
                bool clear = false;
                if (!stand.HasValue) why = "no walkable stand at the gate";
                else if (MonsterZones.Covers(zones, stand.Value.X, stand.Value.Z)) why = "the gate stands in a monster zone";
                else
                {
                    bool[]? seen = Flood(grid, stand.Value.X, stand.Value.Z, zones);
                    clear = seen != null && quay.Any(c => seen[c.Z * grid.Width + c.X]);
                    why = clear ? "" : "no way from the quay clear of the monster zones";
                }
                var route = new Route(scene, $"Docker ({docker.X:0}, {docker.Z:0})", $"{link.Name} ({link.X:0}, {link.Z:0})", rank, clear, false, why);
                if (best == null || clear && (!best.Clear || rank > best.Rank)) best = route;
            }
            if (!best!.Clear && QuayRelay(grid, docker.X, docker.Z, zones)) best = best with { Relay = true };
            routes.Add(best);
        }
        return routes;
    }

    [ClientInstallFact]
    public void Every_dock_carrier_reaches_a_drop_off_clear_of_the_monsters()
    {
        List<Route> routes = Routes();
        foreach (Route r in routes)
            _output.WriteLine($"{r.Scene}: {r.Quay} -> {r.Gate} rank {r.Rank}: {(r.Clear ? "clear" : r.Why + (r.Relay ? "; relay on the quay" : ""))}");
        Assert.True(routes.Count >= 40, $"only {routes.Count} ports with carriers");
        // every carrier finishes his loop: into town through a gate, else between two stacks on the quay; none is left holding
        Assert.All(routes, r => Assert.True(r.Loops, $"{r.Scene}: {r.Quay} -> {r.Gate}: {r.Why}, and no relay on the quay"));
        // every settled port carries into town or to its tavern (Istanbul relayed on the pier until its crabs moved, 2026-12-21; none there since 2026-12-22)
        Assert.True(routes.All(r => r.Clear), string.Join(", ", routes.Where(r => !r.Clear).Select(r => r.Scene)));
        Route athens = routes.Single(r => r.Scene == AthensPort);
        Assert.True(athens.Clear, $"Athens Port carriers: {athens.Why}");
        Assert.Equal(3, athens.Rank); // the city gate
    }

    [ClientInstallFact]
    public void Istanbul_port_has_no_monsters_and_its_carriers_carry_into_town()
    {
        // a crab pack stood in the one street from the pier into town (spawn + beat + aggro reach + 5 m) and shut every way to
        // the three "Go to Istanbul City" gates, so the carriers stood holding the load (owner screenshot 2026-12-21); the
        // packs moved to the canal walk (7b5d8bb), and since 2026-12-22 the port has no crabs or turtles at all (owner;
        // ContentGen MonsterFreeScenes): no zone, and the carriers carry into town, no relay on the pier.
        Assert.Empty(MonsterZones.Of(Context.Data, IstanbulPort));
        Assert.DoesNotContain(Context.Data.Monsters.Values, m => m.Scene == IstanbulPort && !m.Guard);
        Route istanbul = Routes().Single(r => r.Scene == IstanbulPort);
        _output.WriteLine($"{istanbul.Quay} -> {istanbul.Gate}: {(istanbul.Clear ? "clear" : istanbul.Why)}{(istanbul.Relay ? "; relay" : "")}");
        Assert.True(istanbul.Clear, istanbul.Why);
        Assert.Equal(3, istanbul.Rank); // a "Go to Istanbul City" gate
    }

}
