using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Guard patrols (owner decision 2026-12-21, docs/research/town-guards.md "Patrols"): loops through the gates, quays and
/// squares of every town with town guards, on open ground and off the NPCs, walked leg by leg, with pauses at the stops; a patrol
/// that chases a marked captain gives up past its leash from the point of its loop and walks on from there.</summary>
[Collection("server")]
public sealed class GuardPatrolTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int AthensCity = 1024001;
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public GuardPatrolTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private static float Distance(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    private T OnServer<T>(Func<ServerContext, T> action)
    {
        lock (Context.World.Sync) return action(Context);
    }

    /// <summary>Points every 0.5 m along a route.</summary>
    private static IEnumerable<(float X, float Z)> Along(PatrolRoute route)
    {
        for (float s = 0; s < route.Length; s += 0.5f) yield return route.Position(s);
    }

    private static float OffRoute(PatrolRoute route, float x, float z) => Along(route).Min(p => Distance(p.X, p.Z, x, z));

    [ClientInstallFact]
    public void Every_town_with_guards_has_two_to_four_patrol_loops_on_open_ground()
    {
        CityGuards.PatrolReport report = Context.Data.PatrolReport;
        var settings = _fixture.Server!.Settings;
        HashSet<int> towns = Context.Data.TownGuardReport.PlacedByScene.Keys.ToHashSet();
        _output.WriteLine($"{report.Routes.Count} patrol loops in {report.Routes.Select(r => r.Scene).Distinct().Count()} of {towns.Count} towns, {report.Routes.Sum(r => r.Guards.Count)} guards, laid out in {report.Milliseconds:0} ms");
        foreach (string skipped in report.Skipped) _output.WriteLine("  no patrol: " + skipped);
        foreach (PatrolRoute route in report.Routes)
            _output.WriteLine(FormattableString.Invariant($"  {route.Scene} #{route.Id}: {route.Length:0} m, {route.Points.Count} corners, stops {string.Join(" ", route.Stops.OrderBy(s => s.Key).Select(s => s.Value))}, {route.Guards.Count} guard(s)"));
        // every settled town with guards (no bandit camp or wild island: SettledGround) has its patrols
        towns.RemoveWhere(scene => report.Skipped.Any(s => s.StartsWith($"{scene}: no settled town")));
        Assert.True(report.Routes.Select(r => r.Scene).Distinct().Count() >= towns.Count * 9 / 10, "too few towns patrolled");
        foreach (IGrouping<int, PatrolRoute> town in report.Routes.GroupBy(r => r.Scene))
            Assert.InRange(town.Count(), 1, Context.Data.Rules.Pvp.PatrolsMax);
        Assert.True(report.Routes.GroupBy(r => r.Scene).Count(g => g.Count() >= 2) >= towns.Count * 8 / 10, "most towns should have at least two patrols");
        Assert.Contains(report.Routes, r => r.Guards.Count == 2);
        Assert.True(report.Milliseconds < 8000, $"patrol layout took {report.Milliseconds:0} ms");
        foreach (PatrolRoute route in report.Routes)
        {
            var ground = MonsterGround.Of(settings, route.Scene)!;
            Assert.True(route.Stops.Count >= 2, $"route {route.Id} has {route.Stops.Count} stop(s)");
            Assert.InRange(route.Length, Context.Data.Rules.Pvp.PatrolLengthMin, Context.Data.Rules.Pvp.PatrolLengthMax);
            for (int k = 0; k < route.Points.Count; k++)
            {
                (float ax, float az) = route.Points[k];
                (float bx, float bz) = route.Points[(k + 1) % route.Points.Count];
                Assert.True(ground.Reachable(ax, az), $"route {route.Id} corner {k} off the reachable ground");
                Assert.True(ground.Grid.LineOfSight(ax, az, bx, bz), $"route {route.Id} leg {k} crosses closed ground");
            }
            List<(float X, float Z)> npcs = Context.Data.Npcs.Values.Where(n => n.Scene == route.Scene && n.Hidden.Length == 0).Select(n => (n.X, n.Z)).ToList();
            List<(float X, float Z)> posts = Context.Data.Monsters.Values.Where(m => m.Guard && m.Patrol == null && m.Scene == route.Scene).Select(m => (m.X, m.Z)).ToList();
            List<SceneLink> exits = SceneLinks.Load(settings).Links.Where(l => l.Scene == route.Scene && !l.Sail).ToList();
            foreach ((float x, float z) in Along(route))
            {
                Assert.True(npcs.TrueForAll(n => Distance(n.X, n.Z, x, z) >= 0.9f), $"route {route.Id} in {route.Scene} walks through " + string.Join(", ", Context.Data.Npcs.Values.Where(n => n.Scene == route.Scene && Distance(n.X, n.Z, x, z) < 0.9f).Select(n => $"{n.Name} at {n.X} {n.Z}")));
                Assert.DoesNotContain(posts, p => Distance(p.X, p.Z, x, z) < 0.9f);
                Assert.DoesNotContain(exits, e => Distance(e.X, e.Z, x, z) < Math.Max(e.Radius, 1.5f));
            }
            // the guards of the loop start on it, a pair's second man behind the first
            foreach (int id in route.Guards)
            {
                MonsterDefinition guard = Context.Data.Monsters[id];
                Assert.Same(route, guard.Patrol);
                Assert.True(guard.Guard && guard.TownGuard && guard.KillExp == 0);
                Assert.True(OffRoute(route, guard.X, guard.Z) < 0.3f);
            }
            if (route.Guards.Count == 2)
            {
                MonsterDefinition second = Context.Data.Monsters[route.Guards[1]];
                Assert.Equal(route.Guards[0], second.PatrolLeader);
                Assert.Equal(Context.Data.Rules.Pvp.PatrolPairGap, route.Ahead(second.PatrolStart, Context.Data.Monsters[route.Guards[0]].PatrolStart), 2);
            }
        }
    }

    /// <summary>Routes may share a stop (Genoa Port): their guards still start apart, not on one spot.</summary>
    [ClientInstallFact]
    public void Patrols_of_a_town_start_apart()
    {
        foreach (IGrouping<int, PatrolRoute> town in Context.Data.PatrolReport.Routes.GroupBy(r => r.Scene))
        {
            List<(int Route, MonsterDefinition Guard)> guards = town.SelectMany(r => r.Guards.Select(id => (r.Id, Context.Data.Monsters[id]))).ToList();
            foreach ((int route, MonsterDefinition guard) in guards)
                Assert.All(guards.Where(o => o.Route != route), o => Assert.True(Distance(o.Guard.X, o.Guard.Z, guard.X, guard.Z) >= CityGuards.PatrolStartGap,
                    $"{town.Key}: routes {route} and {o.Route} start {Distance(o.Guard.X, o.Guard.Z, guard.X, guard.Z):0.0} m apart"));
        }
    }

    /// <summary>The survey's facings are tenths of a degree in steps of 5 degrees, and no guard is listed twice.</summary>
    [ClientInstallFact]
    public void Guard_posts_have_a_facing_in_tenths_and_are_listed_once()
    {
        (List<CityGuards.Post> posts, _) = CityGuards.LoadPosts(_fixture.Server!.Settings);
        Assert.All(posts, p => Assert.True(p.Facing == -1 || (p.Facing is >= 0 and < 3600 && p.Facing % 50 == 0), $"{p.Scene} ({p.X}, {p.Z}): facing {p.Facing}"));
        // the BBO spot is in the source text: "... at (84.2, -62.3) facing 350 ..."
        var spots = posts.Select(p => (p.Scene, Spot: System.Text.RegularExpressions.Regex.Match(p.Source, @"at \([^)]*\)").Value)).ToList();
        Assert.All(spots, s => Assert.NotEqual("", s.Spot));
        Assert.Empty(spots.GroupBy(s => s).Where(g => g.Count() > 1).Select(g => g.Key));
    }

    [ClientInstallFact]
    public void A_patrol_loop_closes_and_passes_every_stop_in_turn()
    {
        foreach (PatrolRoute route in Context.Data.PatrolReport.Routes)
        {
            var seen = new List<int>();
            float s = 0f, walked = 0f;
            for (int guard = 0; guard < 10_000 && walked < route.Length - 0.01f; guard++)
            {
                int stop = route.StopAt(s);
                if (stop >= 0 && (seen.Count == 0 || seen[^1] != stop)) seen.Add(stop);
                (_, float next) = route.NextCorner(s);
                walked += next - route.Wrap(s);
                s = route.Wrap(next);
            }
            Assert.Equal(route.Length, walked, 1);
            Assert.Equal(route.Points[0], route.Position(route.Length));
            Assert.Equal(route.Stops.Keys.OrderBy(k => k).ToList(), seen);
        }
    }

    private PatrolRoute AthensRoute(bool pair)
    {
        List<PatrolRoute> routes = Context.Data.PatrolReport.Routes.Where(r => r.Scene == AthensCity).ToList();
        Assert.NotEmpty(routes);
        return routes.FirstOrDefault(r => (r.Guards.Count == 2) == pair) ?? routes[0];
    }

    [ClientInstallFact]
    public async Task Patrols_walk_their_loop_and_a_pair_keeps_together()
    {
        PatrolRoute route = AthensRoute(pair: true);
        var ground = MonsterGround.Of(_fixture.Server!.Settings, AthensCity)!;
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itpatrolwalk", Password = "secret" });
        await client.JoinAsync("Itpatrolwalk");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait));
        client.Say("/go " + AthensCity);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == AthensCity && client.World.Self.MoveCount > 0, Wait));
        MonsterDefinition leader = Context.Data.Monsters[route.Guards[0]];
        // the pace the client is sent for every walking patrol leg (owner rc10: patrols looked to walk at ~2 m/s)
        var legSpeeds = new List<float>();
        client.EntityMoved += e => { if (e.IsCityGuard && e.Speed > 0) lock (legSpeeds) legSpeeds.Add(e.Speed); };
        float walked = 0f, last = float.NaN;
        long moved = 0, stood = 0;
        for (int i = 0; i < 40; i++)
        {
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
            (bool on, float s, float x, float z, float fx, float fz) = OnServer(context =>
            {
                MonsterState a = context.World.Monster(leader);
                MonsterState b = route.Guards.Count == 2 ? context.World.Monster(context.Data.Monsters[route.Guards[1]]) : a;
                return (a.OnRoute, a.PatrolS, a.X, a.Z, b.X, b.Z);
            });
            if (!on) continue;
            Assert.True(OffRoute(route, x, z) < 0.3f, $"the patrol left its loop at ({x:0.0}, {z:0.0})");
            Assert.True(ground.Grid.IsWalkable(x, z), "the patrol stands off the walk grid");
            if (route.Guards.Count == 2) Assert.True(Distance(x, z, fx, fz) < 8f, "the pair fell apart");
            float step = float.IsNaN(last) ? 0f : route.Ahead(last, s);
            if (step > 0.01f) { walked += step; moved++; } else stood++;
            last = s;
        }
        _output.WriteLine($"route {route.Id}: {walked:0.0} m in 20 s ({moved} moving, {stood} standing samples)");
        Assert.True(walked > 8f, $"the patrol walked only {walked:0.0} m in 20 s");
        Assert.True(walked < 20 * Context.Data.Rules.Pvp.PatrolSpeed * 1.3f + 5f, "the patrol walks too fast");
        lock (legSpeeds)
        {
            Assert.NotEmpty(legSpeeds);
            float fastest = legSpeeds.Max(), cap = Context.Data.Rules.Pvp.PatrolSpeed * VoyageCentury.Core.Sessions.World.PatrolCatchUpPace * VoyageCentury.Core.Sessions.World.PatrolPaceSlack + 0.02f;
            _output.WriteLine($"patrol legs: {legSpeeds.Count}, mean {legSpeeds.Average():0.00} m/s, fastest {fastest:0.00} m/s");
            Assert.True(fastest <= cap, $"a patrol leg went at {fastest:0.00} m/s (cap {cap:0.00}): a march, not the townsfolk's stroll");
            Assert.True(legSpeeds.Average() <= 1.45f, "patrols walk faster on average than the townsfolk's quickest walkers");
        }
        // the client sees the guard walk
        Assert.NotNull(client.World.Find(leader.Id));
    }

    [ClientInstallFact]
    public async Task A_patrol_stops_and_faces_a_captain_who_talks_to_it()
    {
        // rc10 final pass: the guard line opened, but the patrol walked on out of the dialogue's 2.5 m and the client closed it
        PatrolRoute route = AthensRoute(pair: false);
        MonsterDefinition guard = Context.Data.Monsters[route.Guards[0]];
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itpatroltalk", Password = "secret" });
        await client.JoinAsync("Itpatroltalk");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait));
        client.Say("/go " + AthensCity);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == AthensCity && client.World.Self.MoveCount > 0, Wait));
        // wait until the patrol is under way, then stand beside it and talk
        Assert.True(await client.PumpUntilAsync(() => OnServer(context => context.World.Monster(guard) is { OnRoute: true } m && m.WalkingUntil > GameClock.TickCount64), TimeSpan.FromSeconds(30)),
            "the patrol did not set off");
        (float gx, float gz) = OnServer(context => (context.World.Monster(guard).X, context.World.Monster(guard).Z));
        client.Say(FormattableString.Invariant($"/tp {gx + 1.5f} {gz}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
        bool talked = false;
        client.DialogueOpened += m => talked |= m.ObjectId == guard.Id;
        client.Interact(guard.Id);
        Assert.True(await client.PumpUntilAsync(() => talked, Wait), "no guard line");
        (float sx, float sz, float ss) = OnServer(context => (context.World.Monster(guard).X, context.World.Monster(guard).Z, context.World.Monster(guard).PatrolS));
        long until = GameClock.TickCount64 + 6000;
        await client.PumpUntilAsync(() => GameClock.TickCount64 >= until, TimeSpan.FromSeconds(10));
        (float ex, float ez, float es) = OnServer(context => (context.World.Monster(guard).X, context.World.Monster(guard).Z, context.World.Monster(guard).PatrolS));
        Assert.True(Distance(sx, sz, ex, ez) < 0.05f && Math.Abs(es - ss) < 0.01f, $"the patrol walked on while talking: ({sx:0.0}, {sz:0.0}) -> ({ex:0.0}, {ez:0.0})");
        Assert.True(Distance(ex, ez, gx, gz) < 4f, "the patrol stopped somewhere else than where it was talked to");
        // after the talk it walks on along its loop
        Assert.True(await client.PumpUntilAsync(() => OnServer(context => Math.Abs(context.World.Monster(guard).PatrolS - es) > 0.5f),
            TimeSpan.FromSeconds(40)), "the patrol did not walk on after the talk");
    }

    [ClientInstallFact]
    public async Task A_patrol_gives_up_past_its_leash_from_its_loop_and_walks_on()
    {
        float leash = Context.Data.Rules.Pvp.GuardLeash, sight = Context.Data.Rules.Pvp.GuardSight;
        var settings = _fixture.Server!.Settings;
        // a lone patrol guard and an open spot past the leash from its start, in a straight line, out of every guard's sight
        (PatrolRoute Route, MonsterDefinition Guard, float X, float Z)? found = null;
        foreach (PatrolRoute route in Context.Data.PatrolReport.Routes.Where(r => r.Guards.Count == 1).OrderBy(r => r.Scene == AthensCity ? 0 : 1).ThenBy(r => r.Id))
        {
            MonsterDefinition candidate = Context.Data.Monsters[route.Guards[0]];
            var ground = MonsterGround.Of(settings, route.Scene)!;
            (float hx, float hz) = route.Position(candidate.PatrolStart);
            for (int i = 0; i < 72 && found == null; i++)
            {
                float a = i * MathF.PI / 36f, x = hx + (leash + 4f) * MathF.Cos(a), z = hz + (leash + 4f) * MathF.Sin(a);
                if (!ground.Reachable(x, z) || !ground.Grid.LineOfSight(hx, hz, x, z)) continue;
                if (CityGuards.In(Context.Data, route.Scene).Any(o => o.Patrol == null && Distance(o.X, o.Z, x, z) < sight + 3f)) continue;
                if (Context.Data.PatrolReport.Routes.Where(r => r.Scene == route.Scene && r != route).Any(r => OffRoute(r, x, z) < sight + 3f)) continue;
                found = (route, candidate, x, z);
            }
            if (found != null) break;
        }
        Assert.True(found != null, "no patrol with an open spot past its leash out of every guard's sight");
        (PatrolRoute patrol, MonsterDefinition guard, float fx, float fz) = found!.Value;
        float s0 = guard.PatrolStart;
        (float homeX, float homeZ) = patrol.Position(s0);
        _output.WriteLine(FormattableString.Invariant($"guard {guard.Id} of route {patrol.Id} in {patrol.Scene}, home ({homeX:0.0}, {homeZ:0.0}), captain at ({fx:0.0}, {fz:0.0})"));
        using var rogue = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itpatrolleash", Password = "secret" });
        await rogue.JoinAsync("Itpatrolleash");
        Assert.True(await rogue.PumpUntilAsync(() => rogue.World.Self.MoveCount > 0, Wait));
        rogue.Say("/go " + patrol.Scene);
        Assert.True(await rogue.PumpUntilAsync(() => rogue.World.SceneId == patrol.Scene && rogue.World.Self.MoveCount > 0, Wait));
        rogue.Say(FormattableString.Invariant($"/tp {fx} {fz}"));
        await rogue.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
        // the patrol left its loop at s0 and has chased the marked captain nearly as far as he stands
        OnServer(context =>
        {
            ClientSession s = context.World.FindPlayer("Itpatrolleash")!;
            s.Character.Notoriety = PvpRules.Default.PinkNotoriety;
            MonsterState state = context.World.Monster(guard);
            state.OnRoute = true;
            state.PatrolS = s0;
            state.PatrolPauseUntil = 0;
            state.WalkingUntil = 0;
            state.X = homeX + (fx - homeX) * 0.9f;
            state.Z = homeZ + (fz - homeZ) * 0.9f;
            state.Pursuing = true;
            state.Target = s;
            return 0;
        });
        Assert.True(await rogue.PumpUntilAsync(() => OnServer(context => context.World.Monster(guard).Target == null && context.World.Monster(guard).Leashed), Wait),
            "the patrol did not let go past its leash (measured from its loop)");
        Assert.True(await rogue.PumpUntilAsync(() => OnServer(context => !context.World.Monster(guard).Pursuing), TimeSpan.FromSeconds(40)),
            "the patrol did not walk back to its loop");
        (float bx, float bz, float bs) = OnServer(context => (context.World.Monster(guard).X, context.World.Monster(guard).Z, context.World.Monster(guard).PatrolS));
        Assert.True(Distance(bx, bz, homeX, homeZ) < 1.5f || Along(bs) < 6f, $"the patrol came back to ({bx:0.0}, {bz:0.0}), not to its loop at ({homeX:0.0}, {homeZ:0.0})");
        // back on the loop it walks on from where it left it, and leaves the captain out of its sight alone
        Assert.True(await rogue.PumpUntilAsync(() => OnServer(context => patrol.Ahead(s0, context.World.Monster(guard).PatrolS) is > 2f and < 60f), TimeSpan.FromSeconds(30)),
            "the patrol did not walk on along its loop");
        Assert.True(OnServer(context => context.World.Monster(guard).Target == null || Distance(context.World.Monster(guard).X, context.World.Monster(guard).Z, fx, fz) <= sight));
        OnServer(context => { context.World.FindPlayer("Itpatrolleash")!.Character.Notoriety = 0; return 0; });
        float Along(float s) => patrol.Ahead(s0, s);
    }
}
