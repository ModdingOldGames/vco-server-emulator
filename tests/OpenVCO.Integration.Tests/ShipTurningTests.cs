using OpenVCO.Client.World;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The permanent numbers of ship turning (owner, 2026-12-29: "sometimes ship turns much faster than it should and animation
/// seems a bit chopy"): for every class of ship, own and NPC, the largest rate of turn, the largest change of it, the
/// largest step of the bow from one picture to the next and the largest distance between the drawn ship and the server's.
/// The server's planner (ShipManeuver) sails, its chords arrive with a server timer's jitter, and the client's own motion
/// (ShipTrack, ShipHelm) draws them at 30, 60 and 144 pictures a second.
/// </summary>
public sealed class ShipTurningTests(ITestOutputHelper output)
{
    /// <summary>The bounds: drawn rate over the ship's own, change of rate per second in rates, units and degrees off the server.</summary>
    private const float MostOverRate = 1.27f, MostChange = 4f, MostOff = ShipHelm.MaxDeviation + 0.02f, MostDegreesOff = 8f;

    private static readonly string Root = TestEnvironment.RepositoryRoot;
    private static readonly EmulatorSettings Settings = EmulatorSettings.Load(Root, Path.Combine(Root, "config", "emulator.json"));

    private static float Wind(int tenths)
    {
        float off = MathF.Abs(ShipTrack.Wrap(tenths / 10f - 60f));
        return 1f + 0.23f * (1f - off / 90f);
    }

    private sealed record Result(float Rate, float Change, float Step, float Off, float DegreesOff, List<float> Course);

    /// <summary>Water beside a coast: only her slowest turns fit.</summary>
    private static bool Harbour(float fromX, float fromZ, float toX, float toZ) => toZ < 15f;

    private static Result Sail(int rate, float cruise, float length, bool battle, int fps, float harbour = 1f)
    {
        var random = new Random(7);
        var orders = new List<(double At, float X, float Z)> { (0, 0f, 400f) };
        if (battle) for (int i = 1; i < 12; i++) orders.Add((4 + i * 1.5, 300f * MathF.Sin(i * 0.4f), 300f * MathF.Cos(i * 0.4f)));
        else orders.Add((5, 260f, -160f));
        if (harbour > 1f) orders = [(0, -90f, -40f)];

        // the server
        var sent = new List<(double At, ManeuverLeg Leg)>();
        var track = new List<(double Start, double End, ManeuverLeg Leg)>();
        for (int o = 0; o < orders.Count; o++)
        {
            (double at, float gx, float gz) = orders[o];
            double until = o + 1 < orders.Count ? orders[o + 1].At : at + 60;
            float x = 0, z = 0, speed = 0;
            int heading = 0, turn = 0;
            if (track.Count > 0)
            {
                (double start, double end, ManeuverLeg leg) = track[^1];
                float share = (float)Math.Clamp((at - start) / (end - start), 0, 1);
                (x, z) = (leg.FromX + (leg.ToX - leg.FromX) * share, leg.FromZ + (leg.ToZ - leg.FromZ) * share);
                heading = (int)MathF.Round((leg.StartHeading + ShipTrack.Wrap((leg.EndHeading - leg.StartHeading) / 10f) * 10f * share + 3600) % 3600);
                (speed, turn) = (leg.Speed, leg.Turn);
            }
            var settings = new ManeuverSettings { CruiseSpeed = cruise, TurnRate = rate, StartSpeed = speed, StartTurn = turn, Wind = Wind, HarbourTurn = harbour };
            List<ManeuverLeg> plan = ShipManeuver.PlanInside(x, z, heading, [(gx, gz)], settings, harbour > 1f ? Harbour : null)!;
            double t = at;
            for (int i = 0; i < plan.Count && t < until; i++)
            {
                // sent a tenth of a second before the last chord ends, late by up to a timer tick of 16 ms
                sent.Add((i == 0 ? at : Math.Max(at + 0.001, t - 0.1 + random.NextDouble() * 0.016), plan[i]));
                track.Add((t, t + plan[i].Seconds, plan[i]));
                t += plan[i].Seconds;
            }
        }

        // the client
        var line = new ShipTrack();
        var helm = new ShipHelm();
        helm.SetLength(length);
        double dt = 1.0 / fps, finish = Math.Min(track[^1].End, orders[^1].At + 50);
        int next = 0, now = 0;
        float lastYaw = 0, lastRate = 0, rateMost = 0, change = 0, step = 0, off = 0, degrees = 0;
        var course = new List<float>();
        double sample = 1;
        for (double t = 0.01; t < finish; t += dt)
        {
            while (next < sent.Count && sent[next].At <= t)
            {
                ManeuverLeg leg = sent[next++].Leg;
                line.Append(t, leg.FromX, leg.FromZ, leg.ToX, leg.ToZ, leg.Speed, leg.StartHeading, leg.EndHeading, leg.Turn);
            }
            helm.Advance(line, t);
            while (now + 1 < track.Count && track[now + 1].Start <= t) now++;
            (double start, double end, ManeuverLeg on) = track[now];
            float share = (float)Math.Clamp((t - start) / (end - start), 0, 1);
            float sx = on.FromX + (on.ToX - on.FromX) * share, sz = on.FromZ + (on.ToZ - on.FromZ) * share;
            float bow = on.StartHeading / 10f + ShipTrack.Wrap((on.EndHeading - on.StartHeading) / 10f) * share;
            float turned = helm.Yaw - lastYaw, rateNow = turned / (float)dt;
            if (t > 0.5)
            {
                step = MathF.Max(step, MathF.Abs(turned));
                rateMost = MathF.Max(rateMost, MathF.Abs(rateNow));
                change = MathF.Max(change, MathF.Abs(rateNow - lastRate) / (float)dt);
                off = MathF.Max(off, MathF.Sqrt((helm.X - sx) * (helm.X - sx) + (helm.Z - sz) * (helm.Z - sz)));
                degrees = MathF.Max(degrees, MathF.Abs(ShipTrack.Wrap(helm.Yaw - bow)));
            }
            (lastYaw, lastRate) = (helm.Yaw, rateNow);
            if (t >= sample) { course.Add(helm.Yaw); sample += 1; }
        }
        return new Result(rateMost, change, step, off, degrees, course);
    }

    private void Check(string name, int rate, float cruise, float length)
    {
        foreach (bool battle in new[] { false, true })
        {
            Result[] runs = [Sail(rate, cruise, length, battle, 30), Sail(rate, cruise, length, battle, 60), Sail(rate, cruise, length, battle, 144)];
            int[] pictures = [30, 60, 144];
            float own = rate / 10f;
            for (int i = 0; i < runs.Length; i++)
            {
                Result r = runs[i];
                string what = $"{name}, {(battle ? "battle" : "one turn")}, {pictures[i]} pictures: rate {r.Rate:F2} of {own:F1} deg/s, change {r.Change:F1} deg/s2, step {r.Step:F3} deg, off {r.Off:F2} units and {r.DegreesOff:F1} deg";
                output.WriteLine(what);
                Assert.True(r.Rate <= own * MostOverRate, what);
                Assert.True(r.Rate >= own * 0.9f, what);
                Assert.True(r.Change <= own * MostChange, what);
                Assert.True(r.Step <= own * MostOverRate / pictures[i] + 0.002f, what);
                Assert.True(r.Off <= MostOff, what);
                Assert.True(r.DegreesOff <= MostDegreesOff, what);
                // the same course at every picture rate
                for (int k = 0; k < Math.Min(r.Course.Count, runs[0].Course.Count); k++)
                    Assert.True(MathF.Abs(r.Course[k] - runs[0].Course[k]) < 0.6f, $"{what}: second {k}: {r.Course[k]:F2} against {runs[0].Course[k]:F2}");
            }
        }
    }

    [Fact]
    public void Every_own_ship_turns_at_her_rate_and_without_a_jerk()
    {
        ShipRules rules = SeaNpcs.Load(Settings).Rules;
        foreach (int points in ShipCatalog.Load(Settings).Classes.Select(c => c.Turning).Distinct().Order())
        {
            int rate = CombatRules.TurnRate(rules, points, 100, 100);
            Assert.Equal(points * 10, rate);
            Check($"own ship of {points} points", rate, 9f, 8f + points * 2.5f);
            // a wreck keeps 70 %
            Assert.InRange(CombatRules.TurnRate(rules, points, 0, 100), points * 7 - 1, points * 7);
        }
    }

    /// <summary>Beside land and outside a fight she comes round at up to twice her rate and at most 15 degrees a second, at walking
    /// pace, as softly as ever.</summary>
    [Fact]
    public void Beside_land_she_is_brought_round_faster_and_without_a_jerk()
    {
        Assert.Equal(2f, Settings.World.ShipHarbourTurn);
        var wrong = new List<string>();
        void Hold(bool right, string what) { if (!right) wrong.Add(what); }
        foreach (int points in ShipCatalog.Load(Settings).Classes.Select(c => c.Turning).Distinct().Order())
        {
            float own = points, length = 8f + points * 2.5f, factor = ShipManeuver.HarbourFactor(points * 10, Settings.World.ShipHarbourTurn), top = own * factor;
            Hold(top <= Math.Max(own, 15.01f) && (points > 7 || factor == 2f), $"{points} points: factor {factor}");
            var courses = new List<List<float>>();
            foreach (int fps in new[] { 30, 60, 144 })
            {
                Result r = Sail(points * 10, 9f, length, false, fps, Settings.World.ShipHarbourTurn);
                string what = $"{points} points beside land, {fps} pictures: rate {r.Rate:F2}, own {own:F1}, allowed {top:F1} deg/s, change {r.Change:F1} deg/s2, step {r.Step:F3} deg, off {r.Off:F2} units and {r.DegreesOff:F1} deg";
                output.WriteLine(what);
                Hold(r.Rate >= top * 0.9f && r.Rate <= top * MostOverRate, "rate: " + what);
                Hold(r.Change <= top * MostChange, "change: " + what);
                Hold(r.Step <= top * MostOverRate / fps + 0.002f, "step: " + what);
                Hold(r.Off <= MostOff, "place: " + what);
                Hold(r.DegreesOff <= MostDegreesOff, "bow: " + what);
                courses.Add(r.Course);
            }
            Hold(courses[2].Zip(courses[0]).All(pair => MathF.Abs(pair.First - pair.Second) < 0.6f), $"{points} points: 30 and 144 pictures differ");

            // only slowly sailed chords turn faster than her own rate, and without the leave (in a fight) none does
            ManeuverSettings Orders(float harbour) => new() { CruiseSpeed = 9f, TurnRate = points * 10, HarbourTurn = harbour };
            List<ManeuverLeg> plan = ShipManeuver.PlanInside(0, 0, 0, [(-90f, -40f)], Orders(2f), Harbour)!, fight = ShipManeuver.PlanInside(0, 0, 0, [(-90f, -40f)], Orders(1f), Harbour)!;
            Hold(plan.All(l => Math.Abs(l.Turn) <= points * 10 + 1 || l.Speed <= 9f * 0.5f), $"{points} points: turns fast at speed");
            Hold(fight.All(l => Math.Abs(l.Turn) <= points * 10), $"{points} points: turns fast in a fight");
            // a slow hull saves her share of the time she needs to come round to the goal (less a fifth for the soft start and end);
            // a nimble one may be as quick by her ordinary plan, which is then kept: never slower
            float angle = MathF.Abs(MathF.Atan2(-90f, -40f)) * 180f / MathF.PI, saves = factor < 1.5f ? 0f : angle / own * (1f - 1f / factor) * 0.8f;
            float with = plan.Sum(l => l.Seconds), without = fight.Sum(l => l.Seconds);
            output.WriteLine($"{points} points: {with:F1} s against {without:F1} s, to save {saves:F1} s");
            Hold(with <= without - saves + 0.01f, $"{points} points: {with:F1} s against {without:F1} s, to save {saves:F1} s");
            // open water: nothing changes
            Hold(ShipManeuver.PlanInside(0, 0, 0, [(-90f, -40f)], Orders(2f), null)!.All(l => Math.Abs(l.Turn) <= points * 10), $"{points} points: turns fast on open water");
        }
        Assert.Empty(wrong);
    }

    [Fact]
    public void Npc_ships_turn_at_the_rates_measured_on_BBO()
    {
        SeaAiRules ai = SeaContent.Load(Settings).Ai;
        Assert.Equal([60, 60, 60, 70, 70, 70], ai.ArmedTurnRates.Take(6));
        Assert.Equal([60, 70, 80, 90, 100], ai.RaidingTurnRates.Take(5));
        foreach (int rate in ai.ArmedTurnRates.Concat(ai.RaidingTurnRates).Concat(ai.BossTurnRates).Append(ai.TurnRate).Distinct().Order())
            Check($"NPC ship of {rate / 10f} deg/s", rate, 8f, 20f);
    }

    [Theory]
    [InlineData(8f)]
    [InlineData(45f)]
    public void The_bow_goes_through_north_the_short_way(float length)
    {
        var track = new ShipTrack();
        var helm = new ShipHelm();
        helm.SetLength(length);
        track.Append(0, 0, 0, 0, 5, 10, 3550, 3550, 0);
        helm.Advance(track, 0.01);
        track.Append(0.4, 0, 5, 0, 10, 10, 3590, 10, 60);
        float most = 0, last = helm.Yaw;
        for (double t = 0.4; t < 6; t += 1 / 60.0)
        {
            helm.Advance(track, t);
            most = MathF.Max(most, MathF.Abs(helm.Yaw - last));
            last = helm.Yaw;
        }
        Assert.True(most < 0.3f, $"{most:F2} degrees in one picture");
        Assert.InRange(ShipTrack.Wrap(helm.Yaw - 1f), -1f, 1f);
    }

    /// <summary>Beside a coast the arc gets tighter by less speed; the rate of turn stays hers (it was doubled and quadrupled).</summary>
    [Fact]
    public void Near_land_she_slows_down_instead_of_spinning_round()
    {
        var settings = new ManeuverSettings { CruiseSpeed = 9f, TurnRate = 60, StartSpeed = 9f };
        bool Sea(float fromX, float fromZ, float toX, float toZ) => toZ < 35f;
        Assert.Null(ShipManeuver.Plan(0, 0, 0, [(-90f, -10f)], settings, Sea));
        List<ManeuverLeg>? plan = ShipManeuver.PlanInside(0, 0, 0, [(-90f, -10f)], settings, Sea);
        Assert.NotNull(plan);
        Assert.All(plan!, l => Assert.InRange(Math.Abs(l.Turn), 0, 60));
        Assert.True(plan!.Min(l => l.Speed) < 5f);
    }

    [Fact]
    public void A_toy_ship_on_the_chart_brings_her_bow_round_in_about_half_a_second()
    {
        foreach (int fps in new[] { 30, 144 })
        {
            var bow = new ChartHelm();
            bow.Snap(0, 0);
            float most = 0, last = 0, at = 0;
            for (double t = 1.0 / fps; t < 2; t += 1.0 / fps)
            {
                bow.Advance(90f, t);
                most = MathF.Max(most, MathF.Abs(bow.Yaw - last));
                last = bow.Yaw;
                if (at == 0 && bow.Yaw > 81f) at = (float)t;
            }
            Assert.InRange(at, 0.3f, 0.7f);
            Assert.True(most <= 241f / fps, $"{most:F1} degrees in one picture at {fps}");
            Assert.InRange(bow.Yaw, 89f, 90.5f);
        }
    }
}
