using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Server rules taken from the engine's ship and sea-AI behaviour (docs/sea-and-sky.md "Ship inertia", "Ballistics"):
/// per-axis inertia (speed and rate of turn approach their orders exponentially), the braking-distance arrival, the helm
/// centred once the predicted swing covers the angle to go, and ballistic range / time of flight for every shipped cannon.
/// </summary>
public sealed class StormRulesTests
{
    private readonly ITestOutputHelper _output;

    public StormRulesTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void Ballistic_range_aim_and_time_of_flight()
    {
        Assert.Equal(60f * 60f / Ballistics.Gravity, Ballistics.Range(60f, MathF.PI / 4, 0f), 1);     // v^2 / g at 45 degrees from the water
        Assert.True(Ballistics.Range(60f, MathF.PI / 4, 3f) > Ballistics.Range(60f, MathF.PI / 4, 0f)); // a higher gun port reaches further
        float elevation = Ballistics.Elevation(70f, 210f, 2.5f)!.Value;
        Assert.Equal(210f, Ballistics.Range(70f, elevation, 2.5f), 1);                                  // the aim lands on the target
        float steep = Ballistics.Elevation(70f, 210f, 2.5f, steep: true)!.Value;
        Assert.True(steep > elevation && Math.Abs(Ballistics.Range(70f, steep, 2.5f) - 210f) < 0.5f);   // a mortar's lob lands there too
        Assert.Equal(210f / (70f * MathF.Cos(elevation)), Ballistics.FlightTime(70f, 210f, 2.5f)!.Value, 3);
        Assert.Null(Ballistics.Elevation(30f, 500f, 2.5f));                                             // out of reach
        Assert.True(Ballistics.MaxRange(30f, 2.5f) < 500f);
    }

    [Fact]
    public void Every_shipped_cannon_reaches_its_range_with_a_flat_aim()
    {
        string root = TestEnvironment.RepositoryRoot;
        var settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.Admin.AllAccountsAreAdmins = true; // GM / QA commands drive the test
        SeaData sea = SeaNpcs.Load(settings);
        Assert.NotEmpty(sea.Cannons);
        float height = sea.Rules.CannonHeight;
        foreach (CannonDefinition cannon in sea.Cannons)
        {
            float? elevation = Ballistics.ElevationForRange(cannon.BallSpeed, cannon.Range, height);
            Assert.True(elevation != null, $"{cannon.Name}: {cannon.Range} out of reach at {cannon.BallSpeed}");
            float degrees = elevation!.Value * 180f / MathF.PI;
            float seconds = Ballistics.FlightTime(cannon.BallSpeed, cannon.Range, height)!.Value;
            _output.WriteLine($"{cannon.Name,-16} range {cannon.Range,5} v0 {cannon.BallSpeed,4} -> elevation {degrees,5:F1} deg, flight {seconds:F2} s at full range");
            Assert.InRange(degrees, 0f, 30f);
            // the time of flight is the client's d / speed within the cosine of the elevation (a few percent)
            Assert.InRange(seconds / (cannon.Range / cannon.BallSpeed), 1f, 1.16f);
        }
    }

    [Client070InstallFact]
    public void Land_stops_a_cannon_ball_and_open_water_does_not()
    {
        var collision = OpenVCO.Formats.Scenes.SceneCollisionCache.Get(TestEnvironment.ClientPath, 1024003);
        Assert.NotNull(collision);
        Assert.False(collision!.IsEmpty);
        // a hill of the island in Athens offshore, and a stretch of open water
        System.Numerics.Vector3? hill = null;
        for (int x = -1500; x <= 1500 && hill == null; x += 25)
            for (int z = -1500; z <= 1500 && hill == null; z += 25)
                if (collision.HeightAt(x, z) is float h && h > 30f) hill = new(x, h, z);
        Assert.NotNull(hill);
        var p = hill!.Value;
        List<System.Numerics.Vector3> over = Ballistics.Arc(p.X - 90f, p.Z, p.X + 90f, p.Z, 60f, 2.5f)!;
        Assert.True(over.Max(q => q.Y) < p.Y, "the arc flies over the hill");
        Assert.False(collision.PathClear(over));
        // open water: nothing under a 150 unit arc
        (float wx, float wz)? water = null;
        for (int x = -1500; x <= 1500 && water == null; x += 50)
            for (int z = -1500; z <= 1500 && water == null; z += 50)
            {
                bool clear = true;
                for (int k = 0; k <= 15 && clear; k++) clear = collision.HeightAt(x + k * 10, z, 300f, 0.2f) == null;
                if (clear) water = (x, z);
            }
        Assert.NotNull(water);
        Assert.True(collision.PathClear(Ballistics.Arc(water!.Value.wx, water.Value.wz, water.Value.wx + 150f, water.Value.wz, 60f, 2.5f)!));
    }

    private static List<ManeuverLeg> Sail(ManeuverSettings settings, float gx, float gz, int heading = 0) =>
        ShipManeuver.Plan(0, 0, heading, [(gx, gz)], settings)!;

    [Fact]
    public void Way_is_gathered_exponentially_and_lost_at_the_braking_distance()
    {
        var settings = new ManeuverSettings { CruiseSpeed = 10f, TurnRate = 150, StartSpeed = 0f, AccelerationSeconds = 4f, DecelerationSeconds = 3f };
        List<ManeuverLeg> legs = Sail(settings, 0, 400);
        // speed after t seconds from rest: cruise (1 - e^(-3 t / AccelerationSeconds))
        float t = 0, covered = 0;
        foreach (ManeuverLeg leg in legs)
        {
            float expected = 10f * (1f - MathF.Exp(-0.75f * (t + leg.Seconds / 2)));
            if (t + leg.Seconds < 6f) Assert.True(MathF.Abs(leg.Speed - expected) < 0.6f, $"at {t:F1} s speed {leg.Speed:F2}, expected about {expected:F2}");
            t += leg.Seconds;
            covered += leg.Length;
        }
        Assert.Equal(400f, covered, 0);
        // she lets the sails fly when the braking distance (speed x 3 / 3 = 10 units at full speed) meets the distance to go
        // (within the half margin of 7.5 units), then glides in at the arrival share
        ManeuverLeg firstSlow = legs.First(l => l.Speed < 9.5f && l.FromZ > 100f);
        float toGo = 400f - firstSlow.FromZ;
        _output.WriteLine($"cut at {toGo:F1} units to go; last leg {legs[^1].Speed:F2} u/s; {legs.Count} legs, {t:F1} s");
        Assert.InRange(toGo, ShipManeuver.BrakingDistance(10f, settings) - 2f, ShipManeuver.BrakingDistance(10f, settings) + 10f);
        Assert.InRange(legs[^1].Speed, 1.5f, 3.5f);
    }

    [Fact]
    public void The_bow_swing_builds_up_and_the_helm_is_met_before_the_course()
    {
        var settings = new ManeuverSettings { CruiseSpeed = 12f, TurnRate = 200, StartSpeed = 12f };
        List<ManeuverLeg> legs = Sail(settings, 300f, 0f);                 // due east from a northward course
        var turning = legs.Where(l => l.Turn != 0).ToList();
        Assert.True(turning.Count >= 4);
        Assert.True(turning[0].Turn < turning[1].Turn, $"no build-up: {turning[0].Turn} then {turning[1].Turn}");
        Assert.True(turning.Max(l => l.Turn) <= settings.TurnRate);
        // the swing dies away as the bow comes onto the course: no swing past the bearing of the goal
        foreach (ManeuverLeg leg in legs.Where(l => MathF.Abs(300f - l.ToX) + MathF.Abs(l.ToZ) > 5f))
        {
            double bearing = Math.Atan2(300f - leg.ToX, 0f - leg.ToZ) * 1800.0 / Math.PI;
            int off = (int)Math.Round(((leg.EndHeading - bearing) % 3600 + 5400) % 3600 - 1800);
            Assert.True(off <= 150, $"bow {leg.EndHeading / 10f:F0} swung {off / 10f:F0} deg past the bearing");
        }
        Assert.Equal(300f, legs[^1].ToX, 3);
    }

    [Fact]
    public void A_bow_already_swinging_keeps_swinging()
    {
        var settings = new ManeuverSettings { CruiseSpeed = 12f, TurnRate = 200, StartSpeed = 12f, StartTurn = 200 };
        List<ManeuverLeg> legs = Sail(settings, 0f, 300f);                 // straight ahead, but the bow swings to starboard
        Assert.True(legs[0].Turn > 0, $"first chord TURN {legs[0].Turn}");
        Assert.True(ShipManeuver.RemainingSwing(200, settings) > 0f);
        Assert.Equal(300f, legs[^1].ToZ, 3);
    }
}
