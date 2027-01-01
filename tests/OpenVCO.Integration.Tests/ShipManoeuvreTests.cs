using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Ship manoeuvres (ShipManeuver, docs/protocol.md "Ship movement", docs/original-client-reference.md "Ship movement"): the
/// original client moves every object in a straight line between 0x2a legs and only swings the bow at the TURN rate, so the
/// server sails arcs as chains of short chords: the bow turns at the ship's rate, the ship moves along her bow, gathers and
/// loses way, and the TURN sign is the side the bow swings to (the side the client heels to).
/// </summary>
[Collection("server")]
public sealed class ShipManoeuvreTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public ShipManoeuvreTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private static float Deg(int tenths) => tenths / 10f;

    private static float AngleBetween(float a, float b)
    {
        float d = ((a - b) % 360f + 360f) % 360f;
        return d > 180f ? 360f - d : d;
    }

    private static float Bearing(ManeuverLeg leg) => (float)(Math.Atan2(leg.ToX - leg.FromX, leg.ToZ - leg.FromZ) * 180.0 / Math.PI);

    /// <summary>Shared checks of a plan: continuous, never sideways, the bow swinging no faster than the rate, ends on the goal.</summary>
    private void AssertSailed(List<ManeuverLeg> legs, float x, float z, int heading, (float X, float Z) goal, ManeuverSettings settings)
    {
        Assert.NotEmpty(legs);
        Assert.Equal(x, legs[0].FromX, 3);
        Assert.Equal(z, legs[0].FromZ, 3);
        Assert.Equal(heading, legs[0].StartHeading);
        for (int i = 0; i < legs.Count; i++)
        {
            ManeuverLeg leg = legs[i];
            if (i > 0)
            {
                Assert.Equal(legs[i - 1].ToX, leg.FromX, 3);
                Assert.Equal(legs[i - 1].ToZ, leg.FromZ, 3);
                Assert.Equal(legs[i - 1].EndHeading, leg.StartHeading);
            }
            Assert.True(leg.Speed <= settings.CruiseSpeed + 0.01f, $"leg {i} faster than cruise: {leg.Speed}");
            // the chord runs between the bow's start and end headings (no strafing: velocity along the bow)
            float swing = AngleBetween(Deg(leg.StartHeading), Deg(leg.EndHeading));
            float mean = Deg(leg.StartHeading) + (float)(Math.IEEERemainder(Deg(leg.EndHeading) - Deg(leg.StartHeading), 360.0) / 2.0);
            if (leg.Length > 0.05f)
                Assert.True(AngleBetween(Bearing(leg), mean) <= 1.5f, $"leg {i} sideways: course {Bearing(leg):F1}, bow {Deg(leg.StartHeading):F1}->{Deg(leg.EndHeading):F1}");
            // the bow swings no faster than the rate of turn
            Assert.True(swing <= settings.TurnRate / 10f * leg.Seconds + 1.5f, $"leg {i} turns {swing:F1} deg in {leg.Seconds:F2} s");
            // TURN is the bow's mean rate over the chord (inertia: it builds up and dies away), never above the rate of turn
            if (swing > 0.5f)
            {
                Assert.Equal(ShipManeuver.TurnSign(leg.StartHeading, leg.EndHeading), Math.Sign(leg.Turn));
                Assert.InRange(Math.Abs(leg.Turn), 1, settings.TurnRate);
                Assert.True(MathF.Abs(Math.Abs(leg.Turn) * leg.Seconds / 10f - swing) <= 1.5f, $"leg {i}: TURN {leg.Turn} over {leg.Seconds:F2} s does not give its swing {swing:F1}");
            }
        }
        Assert.Equal(goal.X, legs[^1].ToX, 3);
        Assert.Equal(goal.Z, legs[^1].ToZ, 3);
    }

    [Fact]
    public void A_ninety_degree_course_change_is_an_arc_along_the_bow()
    {
        var settings = new ManeuverSettings { CruiseSpeed = 14f, TurnRate = 150, StartSpeed = 14f };
        // sailing north (+Z), ordered due east 200 units away: a starboard turn
        List<ManeuverLeg> legs = ShipManeuver.Plan(0, 0, 0, [(200f, 0f)], settings)!;
        AssertSailed(legs, 0, 0, 0, (200f, 0f), settings);
        Assert.True(legs.Count >= 10, $"{legs.Count} legs");
        Assert.All(legs.Where(l => l.Turn != 0), l => Assert.True(l.Turn > 0, "a starboard turn heels to starboard (+TURN)"));
        // the arc: radius about speed / rate of turn (14 / 0.262 = 53 units), so the ship runs on north before she points east
        float north = legs.Max(l => l.ToZ);
        _output.WriteLine($"{legs.Count} legs, furthest north {north:F1}, time {legs.Sum(l => l.Seconds):F1} s");
        Assert.InRange(north, 15f, 80f);
        // and she slows for the arrival
        Assert.True(legs[^1].Speed < 14f * 0.6f, $"arrival speed {legs[^1].Speed:F1}");
    }

    [Fact]
    public void A_click_behind_the_stern_turns_her_round_at_steerage_way()
    {
        var settings = new ManeuverSettings { CruiseSpeed = 14f, TurnRate = 150, StartSpeed = 14f };
        // 25 units straight astern: inside the turning circle at full speed
        List<ManeuverLeg> legs = ShipManeuver.Plan(0, 0, 0, [(3f, -25f)], settings)!;
        AssertSailed(legs, 0, 0, 0, (3f, -25f), settings);
        float slowest = legs.Min(l => l.Speed);
        Assert.True(slowest < 14f * 0.6f, $"never slowed down to turn round ({slowest:F1})");
        float turned = legs.Sum(l => (float)Math.IEEERemainder(Deg(l.EndHeading) - Deg(l.StartHeading), 360.0));
        _output.WriteLine($"{legs.Count} legs, turned {turned:F0} deg, slowest {slowest:F1}, {legs.Sum(l => l.Seconds):F1} s");
        Assert.True(Math.Abs(turned) >= 150f, $"turned only {turned:F0} deg");
        // never a backwards slide: every chord runs ahead of the bow
        Assert.All(legs, l => Assert.True(l.Length < 0.05f || AngleBetween(Bearing(l), Deg(l.StartHeading)) < 20f));
    }

    [Fact]
    public void A_ship_at_rest_gathers_way_and_a_port_turn_has_a_negative_turn()
    {
        var settings = new ManeuverSettings { CruiseSpeed = 10f, TurnRate = 180, StartSpeed = 0f, AccelerationSeconds = 4f };
        List<ManeuverLeg> legs = ShipManeuver.Plan(0, 0, 900, [(-150f, 60f)], settings)!; // bow east, goal north-west
        AssertSailed(legs, 0, 0, 900, (-150f, 60f), settings);
        Assert.True(legs[0].Speed < 3f, $"first leg {legs[0].Speed:F1} u/s: no acceleration");
        Assert.Contains(legs, l => l.Speed > 9f);
        Assert.All(legs.Where(l => l.Turn != 0), l => Assert.True(l.Turn < 0, "a port turn has a negative TURN"));
    }

    [Fact]
    public void Corners_of_a_route_are_rounded_and_a_blocked_arc_is_refused()
    {
        var settings = new ManeuverSettings { CruiseSpeed = 12f, TurnRate = 200, StartSpeed = 12f };
        var route = new List<(float X, float Z)> { (0f, 100f), (100f, 100f), (100f, 0f) };
        List<ManeuverLeg> legs = ShipManeuver.Plan(0, 0, 0, route, settings)!;
        AssertSailed(legs, 0, 0, 0, (100f, 0f), settings);
        // the corner at (0, 100) is cut by an arc: the ship never reaches the corner point itself
        float nearest = legs.Min(l => MathF.Sqrt(l.ToX * l.ToX + (l.ToZ - 100f) * (l.ToZ - 100f)));
        Assert.True(nearest > 3f, $"sailed into the corner ({nearest:F1})");
        // a clearance test that refuses any point north of z = 99 rejects the plan (the caller then tightens or sails straight)
        Assert.Null(ShipManeuver.Plan(0, 0, 0, route, settings, (ax, az, bx, bz) => az <= 99.5f && bz <= 99.5f));
    }

    [Fact]
    public void The_turn_sign_follows_the_short_way_round()
    {
        Assert.Equal(1, ShipManeuver.TurnSign(0, 900));
        Assert.Equal(-1, ShipManeuver.TurnSign(0, 2700));
        Assert.Equal(1, ShipManeuver.TurnSign(3500, 100));
        Assert.Equal(0, ShipManeuver.TurnSign(1200, 1201));
        var mover = new Mover(0, 0, 10f, 0, 150);
        mover.MoveTo(-10f, 0f);
        Assert.Equal(-150, mover.Turn);
    }

    private ServerContext Context => _fixture.Server!.Context;

    private async Task<(GameClient Client, ClientSession Session)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (Context.World.Sync) session = Context.World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
            return session != null;
        }, Wait), "no session");
        return (client, session!);
    }

    private static async Task ShipAsync(GameClient client, int scene)
    {
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
    }

    /// <summary>A point of open water at distance from (x, z), along heading + angle, with a clear straight course.</summary>
    private static (float X, float Z)? OpenWater(NavGrid? grid, float x, float z, int heading, float angle, float distance)
    {
        for (int k = 0; k < 24; k++)
        {
            double a = (heading / 10.0 + angle + (k % 2 == 0 ? 1 : -1) * (k / 2) * 7.5) * Math.PI / 180.0;
            float tx = x + (float)Math.Sin(a) * distance, tz = z + (float)Math.Cos(a) * distance;
            if (grid == null || (grid.IsWalkable(tx, tz) && grid.LineOfSightClear(x, z, tx, tz))) return (tx, tz);
        }
        return null;
    }

    [Client070InstallFact]
    public async Task A_reversal_at_sea_is_sailed_as_an_arc_of_chords_with_the_same_dead_reckoning()
    {
        (GameClient client, ClientSession s) = await JoinAsync("manoeuvre1");
        using GameClient _ = client;
        await ShipAsync(client, 1024003);
        NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, 1024003, atSea: true);
        (float x, float z, int heading) = OnServer(() => { (float px, float pz) = s.Mover!.Now(); return (px, pz, s.Mover.HeadingNow()); });
        // a first leg ahead to get under way, then the reversal
        (float X, float Z)? ahead = OpenWater(grid, x, z, heading, 0f, 60f);
        Assert.NotNull(ahead);
        client.MoveTo(ahead!.Value.X, ahead.Value.Z);
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(2.5));
        (x, z, heading) = OnServer(() => { (float px, float pz) = s.Mover!.Now(); return (px, pz, s.Mover.HeadingNow()); });
        (float X, float Z)? behind = OpenWater(grid, x, z, heading, 180f, 45f);
        Assert.NotNull(behind);

        Entity self = client.World.Self;
        var seen = new List<(float X, float Z, float DestX, float DestZ, int Orient, int Heading, int Turn, float Speed)>();
        void Moved(Entity e)
        {
            if (e == self) seen.Add((e.X, e.Z, e.DestX, e.DestZ, e.Orient, e.Heading, e.Turn, e.Speed));
        }
        client.EntityMoved += Moved;
        client.MoveTo(behind!.Value.X, behind.Value.Z);
        var started = GameClock.UtcNow;
        Assert.True(await client.PumpUntilAsync(() => OnServer(() =>
        {
            (float px, float pz) = s.Mover!.Now();
            return s.RouteLegsLeft == 0 && MathF.Abs(px - s.Mover.DestinationX) < 0.01f && MathF.Abs(pz - s.Mover.DestinationZ) < 0.01f;
        }), TimeSpan.FromSeconds(60)), "never arrived");
        double seconds = (GameClock.UtcNow - started).TotalSeconds;
        client.EntityMoved -= Moved;
        _output.WriteLine($"{seen.Count} legs in {seconds:F1} s from ({x:F1}, {z:F1}) hdg {heading / 10f:F0} to ({behind.Value.X:F1}, {behind.Value.Z:F1})");
        foreach (var leg in seen.Take(12)) _output.WriteLine($"  ({leg.X:F1}, {leg.Z:F1}) -> ({leg.DestX:F1}, {leg.DestZ:F1}) bow {leg.Orient / 10f:F0}->{leg.Heading / 10f:F0} turn {leg.Turn} speed {leg.Speed:F1}");

        // a chord of the earlier order may have gone out just before this one: start at the new order's first leg
        int first = seen.FindLastIndex(l => MathF.Abs(l.X - seen[0].X) < 0.05f && MathF.Abs(l.Z - seen[0].Z) < 0.05f);
        seen = seen.Skip(Math.Max(0, first)).ToList();
        Assert.True(seen.Count >= 8, $"only {seen.Count} legs: the reversal was not sailed as an arc");
        // the bow swings one way round, with the signed TURN of that side, and every chord starts where the last one ended
        int side = seen.First(l => l.Turn != 0).Turn;
        Assert.All(seen.Where(l => l.Turn != 0).Take(6), l => Assert.Equal(Math.Sign(side), Math.Sign(l.Turn)));
        for (int i = 1; i < seen.Count; i++)
        {
            float gap = MathF.Sqrt((seen[i].X - seen[i - 1].DestX) * (seen[i].X - seen[i - 1].DestX) + (seen[i].Z - seen[i - 1].DestZ) * (seen[i].Z - seen[i - 1].DestZ));
            Assert.True(gap < 0.5f, $"chord {i} starts {gap:F2} from the end of the last");
        }
        // a straight reversal at full speed would take 45 / speed seconds; the arc takes longer
        float speed = OnServer(() => s.ShipSpeed);
        Assert.True(seconds > 45f / speed + 1f, $"{seconds:F1} s: no turn");
        (float ex, float ez) = OnServer(() => s.Mover!.Now());
        Assert.True(MathF.Abs(ex - behind.Value.X) < 0.5f && MathF.Abs(ez - behind.Value.Z) < 0.5f, $"ended at ({ex:F1}, {ez:F1})");
        // "arrived" above is within 0.01 of the end: the last hundredth may still be sailed
        Assert.True(MathF.Abs(ex - self.DestX) < 0.02f && MathF.Abs(ez - self.DestZ) < 0.02f, $"the server is at ({ex}, {ez}), the client expects ({self.DestX}, {self.DestZ})");
    }

    [Client070InstallFact]
    public async Task Beirut_to_Athens_in_an_armoured_battleship_matches_the_measured_world_map_pace()
    {
        (GameClient client, ClientSession session) = await JoinAsync("beirutspeed");
        using GameClient _ = client;
        OnServer(() =>
        {
            session.ActiveShip.Model = 2011016; // Armoured Battleship (SHIP-12: BBO's hull for the type)
            session.SetShipHull(session.ShipHullMax);
            session.SetShipSail(session.FleetSailMax);
            session.SetSailors(170, 0);
            session.SetSail(1f);
            Assert.True(session.GiveItem(ClientSession.ProvisionItem, 100));
            return 0;
        });
        // the Athens anchor ring is the "To Athens" link of the High Seas: looked up by name, since a regenerated
        // scenelinks.json renumbers the links (3e04516's stand-in taverns moved Athens from 50260 to 50337)
        int athensRing = SceneLinks.Load(Context.Settings).Links.Single(link => link.Scene == 1000001 && link.Name == "To Athens").Id;
        await ShipAsync(client, 1030003);
        client.Command("LeaveGroup");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1000001 && client.World.Entities.ContainsKey(athensRing), Wait),
            $"not on the High Seas with the Athens ring {athensRing} (scene {client.World.SceneId})");
        var start = client.World.Self.PositionAt(GameClient.Now);

        // the measured pace is the ship's rated speed: a level-6 wind across her course (SeaWind); the wind is off for the
        // voyage so the route's turns do not move it
        WindRules wind = SeaWorld.Of(Context).Data.Rules.Wind;
        bool windWas = wind.Enabled;
        wind.Enabled = false;
        try
        {
            // the pace is measured in game time; the voyage itself runs on a fast game clock
            double started = GameClock.Seconds;
            client.Interact(athensRing);
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.IsMoving(GameClient.Now), Wait));
            float displaySpeed = WorldMapSpeed.ToDisplaySpeed(client.World.Self.Speed);
            Assert.InRange(displaySpeed, 11.9f, 12.5f);
            Assert.True(await client.PumpUntilUnderWayAsync(() => client.World.SceneId == 1024003, TimeSpan.FromSeconds(110)),
                $"still in scene {client.World.SceneId} at {client.World.Self.PositionAt(GameClient.Now)}");
            double took = GameClock.Seconds - started;
            _output.WriteLine(FormattableString.Invariant($"Beirut spawn {start}, HUD speed {displaySpeed:F1}, Athens Offshore after {took:F1} s"));
            Assert.InRange(took, 74, 94);
        }
        finally
        {
            wind.Enabled = windWas;
        }
    }

    [Client070InstallFact]
    public Task The_world_map_reverses_immediately_and_uses_its_own_speed()
        => AssertWorldMapMovement("manoeuvre2", isBot: false);

    [Client070InstallFact]
    public Task Player_bots_use_the_same_world_map_speed_and_steering()
        => AssertWorldMapMovement(Context.Settings.Bots.AccountPrefix + "seamove", isBot: true);

    private async Task AssertWorldMapMovement(string account, bool isBot)
    {
        (GameClient client, ClientSession s) = await JoinAsync(account);
        using GameClient _ = client;
        Assert.Equal(isBot, OnServer(() => s.IsBot));
        await ShipAsync(client, 1000001);
        NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, 1000001, atSea: true);
        (float x, float z, int heading) = OnServer(() => { var (px, pz) = s.Mover!.Now(); return (px, pz, s.Mover.Heading); });
        var ahead = OpenWater(grid, x, z, heading, 0f, 35f);
        Assert.NotNull(ahead);
        client.MoveTo(ahead!.Value.X, ahead.Value.Z);
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1.5));
        (x, z, heading) = OnServer(() => { var (px, pz) = s.Mover!.Now(); return (px, pz, s.Mover.Heading); });
        var behind = OpenWater(grid, x, z, heading, 180f, 25f);
        Assert.NotNull(behind);
        float speed = OnServer(() => s.ShipSpeed);
        int moves = client.World.Self.MoveCount;
        client.MoveTo(behind!.Value.X, behind.Value.Z);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > moves, Wait));
        Assert.False(OnServer(() => s.Mover!.Manoeuvring));
        Assert.Equal(0, OnServer(() => s.Mover!.Turn));
        Assert.Equal(OnServer(() => s.Mover!.Heading), OnServer(() => s.Mover!.HeadingNow()));
        // the rated speed times the wind on her new course (SeaWind)
        float windFactor = OnServer(() => SeaWind.Of(Context).SpeedFactor(1000001, s.Mover!.Heading));
        Assert.InRange(client.World.Self.Speed, speed * windFactor - 0.01f, speed * windFactor + 0.01f);

        await ShipAsync(client, 1024003);
        Assert.True(OnServer(() => s.ShipManoeuvres));
        float expectedDisplaySpeed = OnServer(() => s.ShipSpeed) * Context.Settings.World.WorldMapPlayerSpeedPercent / 100f;
        Assert.Equal(expectedDisplaySpeed, WorldMapSpeed.ToDisplaySpeed(speed), 3);
    }

    [Client070InstallFact]
    public async Task Npc_ships_sail_manoeuvres_too()
    {
        (GameClient client, ClientSession s) = await JoinAsync("manoeuvre3");
        using GameClient _ = client;
        await ShipAsync(client, 1024003);
        SeaWorld sea = SeaWorld.Of(Context);
        SeaNpcState ship = OnServer(() =>
        {
            (float x, float z) = s.Mover!.Now();
            NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, s.Scene, atSea: true);
            (float px, float pz) = OpenWater(grid, x, z, 0, 90f, 80f) ?? (x + 80f, z);
            SeaNpcDefinition definition = SeaContent.Pirate(sea.Combat, 990301, s.Scene, "Test", 1, "Smuggling", px, pz);
            definition.RespawnSeconds = 0;
            definition.Ai = "Hunter";
            definition.AggroRadius = 260f;
            definition.FleePercent = 0;
            definition.Boards = false;
            return sea.Spawn(definition);
        });
        Assert.True(await client.PumpUntilAsync(() => OnServer(() => ship.Legs > 0 && (ship.Mover.Manoeuvring || ship.Chords.Count > 0)), TimeSpan.FromSeconds(20)),
            $"the hunter never manoeuvred (legs {ship.Legs}, mode {ship.Mode})");
        OnServer(() => sea.Despawn(990301));
    }

    private T OnServer<T>(Func<T> action)
    {
        lock (Context.World.Sync) return action();
    }

    private void OnServer(Action action)
    {
        lock (Context.World.Sync) action();
    }
}
