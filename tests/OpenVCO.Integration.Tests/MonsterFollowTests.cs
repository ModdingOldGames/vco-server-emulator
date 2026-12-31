using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Dungeon monsters follow a player as BBO's do (FollowRules, World.Follow.cs): round corners, until about 30 s have gone by without
/// reaching him; the crowd stands beside one another; the door ends it. The world is ticked by hand, a second at a time.
/// </summary>
[Collection("server")]
public sealed class MonsterFollowTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const int CreteFirstFloor = 1505005;
    private const int Madagascar = 1503001;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private static readonly BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private World World => fixture.Server!.Context.World;
    private GameData Data => fixture.Server!.Context.Data;
    private FollowRules Rules => Data.Rules.Combat.Follow;

    private async Task<(GameClient Client, ClientSession Session)> InAsync(string account, int scene)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        ClientSession session;
        lock (World.Sync)
        {
            session = World.Sessions.Last(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
            session.Travel(scene);
        }
        Assert.True(await client.PumpUntilAsync(() => { lock (World.Sync) return session.InWorld && session.Scene == scene && client.World.SceneId == scene; }, Wait), "not on the floor");
        return (client, session);
    }

    private NavGrid Grid(int scene, int copy) => ((SpawnGround)typeof(World).GetMethod("GroundOf", Hidden)!.Invoke(World, [scene, copy])!).Grid;

    /// <summary>One monster after him, since it last reached him.</summary>
    private sealed class Chase
    {
        public long Reached;
        public float Behind, Ran;
        public readonly List<float> Legs = [];
    }

    private readonly Dictionary<int, Chase> _chases = [];
    private (float X, float Z)? _stood;
    private float _ran;

    private static float Walk(NavGrid grid, (float X, float Z) from, (float X, float Z) to)
    {
        if (grid.FindPath(from.X, from.Z, to.X, to.Z) is not { } way) return float.MaxValue;
        float length = 0;
        foreach ((float X, float Z) corner in way)
        {
            length += MathF.Sqrt((corner.X - from.X) * (corner.X - from.X) + (corner.Z - from.Z) * (corner.Z - from.Z));
            from = corner;
        }
        return length;
    }

    /// <summary>The place so many metres on along the way to a point (the point itself when it is nearer), and the corners before it.</summary>
    private static (float X, float Z, int Corners, float Length) Along(NavGrid grid, (float X, float Z) from, (float X, float Z) to, float most)
    {
        if (grid.FindPath(from.X, from.Z, to.X, to.Z) is not { } way) return default;
        float length = 0;
        for (int i = 0; i < way.Count; i++)
        {
            (float dx, float dz) = (way[i].X - from.X, way[i].Z - from.Z);
            float leg = MathF.Sqrt(dx * dx + dz * dz);
            if (length + leg > most) return (from.X + dx * (most - length) / leg, from.Z + dz * (most - length) / leg, i, most);
            length += leg;
            from = (way[i].X, way[i].Z);
        }
        return (from.X, from.Z, Math.Max(0, way.Count - 1), length);
    }

    private int _seconds, _fallen;
    private readonly List<string> _gaveUp = [], _wrong = [];
    /// <summary>Followers that gave up in time but farther behind than their own speed explains, and by how many metres at most: a figure in the
    /// log, no pass mark (coordinator, 2026-12-30). Up to 6 m in a crowd on 2026-12-30; the cause is still being looked for.</summary>
    private int _fellBack;
    private float _fellBackMost;
    private double _longest;
    /// <summary>Per second: the milliseconds the world's step took, and the game time from the start of the step before to the start of this one
    /// (1000 and what passed in real time meanwhile, so a pause of the process shows here).</summary>
    private readonly List<(double Took, long Passed)> _took = [];
    private readonly List<string> _slow = [];
    private long _stepAt;
    /// <summary>A second thread that only looks at the clock every millisecond: when it stood still as long as a step took, the whole process got no
    /// processor time; when it went on, the step itself waited for something (the network, a file).</summary>
    private long _watchGap;
    private volatile bool _watching;

    private void Watch()
    {
        _watching = true;
        new Thread(() =>
        {
            long last = System.Diagnostics.Stopwatch.GetTimestamp();
            while (_watching)
            {
                Thread.Sleep(1);
                long now = System.Diagnostics.Stopwatch.GetTimestamp();
                if (now - last > Interlocked.Read(ref _watchGap)) Interlocked.Exchange(ref _watchGap, now - last);
                last = now;
            }
        }) { IsBackground = true }.Start();
    }

    /// <summary>A second of the world. The captain goes into it unhurt; a second that kills him all the same is counted, for everybody lets go of a dead one.</summary>
    private void Second(ClientSession? captain = null)
    {
        captain?.SetHp(captain.MaxHp);
        var after = captain == null ? [] : After(captain).Select(p => (p.Monster, p.State, p.State.ReachedAt)).ToList();
        if (captain != null)
        {
            (float X, float Z) here = At(captain);
            // on foot, not set down somewhere else by the test
            if (_stood is { } stood && MathF.Sqrt((here.X - stood.X) * (here.X - stood.X) + (here.Z - stood.Z) * (here.Z - stood.Z)) is var ran and < 20f) _ran += ran;
            _stood = here;
            foreach ((MonsterDefinition m, MonsterState state, long reached) in after)
                if (!_chases.TryGetValue(m.Id, out Chase? chase) || chase.Reached != reached)
                    _chases[m.Id] = new Chase { Reached = reached, Behind = Walk(Grid(m.Scene, captain.Copy), (state.X, state.Z), here), Ran = _ran };
        }
        var stand = after.Select(p => (p.State.X, p.State.Z)).ToList();
        GameClock.Advance(TimeSpan.FromSeconds(1));
        long at = GameClock.TickCount64, passed = _stepAt == 0 ? 1000 : at - _stepAt;
        _stepAt = at;
        (int g0, int g1, int g2) = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
        TimeSpan paused = GC.GetTotalPauseDuration(), compiled = System.Runtime.JitInfo.GetCompilationTime(currentThread: true), worked = Environment.CpuUsage.TotalTime;
        Interlocked.Exchange(ref _watchGap, 0);
        long began = System.Diagnostics.Stopwatch.GetTimestamp();
        typeof(World).GetMethod("TickMonsters", Hidden)!.Invoke(World, null);
        _seconds++;
        double took = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        _longest = Math.Max(_longest, took);
        _took.Add((took, passed));
        // a second over 20 ms is named, with what fell into it: a collection, compiling, or a process that got no processor time (a pause from outside)
        if (took > 20 || passed > 1020)
            _slow.Add($"{_seconds} s: the step took {took:F1} ms, {passed - 1000} ms of real time since the step before; {after.Count} after him, "
                + $"{(captain == null ? 0 : Data.Monsters.InScene(captain.Scene).Count(m => !World.Monster(m, captain.Copy).Dead))} on the floor; in the step: collections {GC.CollectionCount(0) - g0}/{GC.CollectionCount(1) - g1}/{GC.CollectionCount(2) - g2}, "
                + $"paused by them {(GC.GetTotalPauseDuration() - paused).TotalMilliseconds:F1} ms, compiling {(System.Runtime.JitInfo.GetCompilationTime(currentThread: true) - compiled).TotalMilliseconds:F1} ms, "
                + $"another thread stood still for at most {Interlocked.Read(ref _watchGap) * 1000.0 / System.Diagnostics.Stopwatch.Frequency:F1} ms, processor time of the whole process {(Environment.CpuUsage.TotalTime - worked).TotalMilliseconds:F0} ms"
                + (took <= 100 ? "" : $"; the world is held by this test itself; {Directory.GetFiles(fixture.WorkDirectory, "*", SearchOption.AllDirectories).Select(f => new FileInfo(f)).Where(f => f.LastWriteTimeUtc >= DateTime.UtcNow.AddMilliseconds(-took - 50)).Select(f => f.Name).DefaultIfEmpty("no file").Aggregate((a, b) => a + ", " + b)} written meanwhile"
                    + $", packet log {new FileInfo(fixture.LogFile).Length / 1024} KB"));
        typeof(World).GetMethod("RememberLooks", Hidden)!.Invoke(World, null);
        if (captain is { Hp: <= 0 }) _fallen++;
        for (int i = 0; i < after.Count; i++) _chases[after[i].Monster.Id].Legs.Add(Apart(after[i].State, stand[i]));
        // whoever lets go of him: why, from how far, how long after it last reached him; only the time may end it here
        foreach ((MonsterDefinition m, MonsterState state, long reached) in after.Where(p => p.State.Target != captain))
        {
            long since = GameClock.TickCount64 - reached;
            // it keeps coming at its own speed until its time is over: from how far behind it began, plus what he has run, less what it runs
            float behind = Walk(Grid(m.Scene, captain!.Copy), (state.X, state.Z), At(captain)), own = Data.Rules.Combat.MonsterChaseSpeed * 0.95f;
            Chase chase = _chases[m.Id];
            float farBehind = chase.Behind + (_ran - chase.Ran) - 0.9f * own * chase.Legs.Count + 4f; // and the leg he has just begun
            string legs = $"began {chase.Behind:F0} m behind, he ran {_ran - chase.Ran:F0} m, it {chase.Legs.Sum():F0} m in {chase.Legs.Count} s, {chase.Legs.Count(l => l < own * 0.5f)} short legs, {chase.Legs.Count(l => l < 0.05f)} standing";
            string why = state.Dead ? "it is dead" : captain.Hp <= 0 ? "he fell" : since <= Rules.MillisecondsOf(m) ? "NO REASON" : behind > farBehind ? $"time, FELL BACK {behind - farBehind:F1} m beyond the {farBehind:F0} m its own speed explains" : "time";
            string line = $"{_seconds} s: {m.Name} ({m.Id}) lets go: {why}, {behind:F0} m to walk to him, {since / 1000.0:F0} s after it last reached him, {Apart(state, (m.X, m.Z)):F0} m from its spot; {legs}";
            if (why.Contains("FELL BACK"))
            {
                var last = _took.TakeLast(chase.Legs.Count).ToList();
                line += $"; slowest step of these seconds {last.Max(t => t.Took):F1} ms, real time in all of them {last.Sum(t => t.Passed - 1000)} ms";
            }
            if (why.Contains("FELL BACK")) (_fellBack, _fellBackMost) = (_fellBack + 1, Math.Max(_fellBackMost, behind - farBehind));
            (why.StartsWith("time", StringComparison.Ordinal) ? _gaveUp : _wrong).Add(line);
        }
    }

    private static (float X, float Z) At(ClientSession s) => s.Mover!.Now();

    /// <summary>Runs along the walk grid at a player's 4 m/s until he is there or it is enough; false when no way leads there.</summary>
    private bool Run(ClientSession s, NavGrid grid, float x, float z, Func<bool>? enough = null)
    {
        (float px, float pz) = At(s);
        List<(float X, float Z)>? way = grid.FindPath(px, pz, x, z);
        if (way == null) return false;
        float left = 4f;
        foreach ((float wx, float wz) in way)
            while (true)
            {
                float d = MathF.Sqrt((wx - px) * (wx - px) + (wz - pz) * (wz - pz));
                if (d <= left) { left -= d; (px, pz) = (wx, wz); break; }
                (px, pz) = (px + (wx - px) * left / d, pz + (wz - pz) * left / d);
                left = 4f;
                s.TeleportTo(px, pz);
                Second(s);
                if (enough?.Invoke() == true) return true;
            }
        s.TeleportTo(px, pz);
        Second(s);
        return true;
    }

    private void Stand(ClientSession s, int seconds)
    {
        for (int i = 0; i < seconds; i++) Second(s);
    }

    private List<(MonsterDefinition Monster, MonsterState State)> After(ClientSession s)
        => Data.Monsters.InScene(s.Scene).Select(m => (m, World.Monster(m, s.Copy))).Where(p => !p.Item2.Dead && p.Item2.Target == s).ToList();

    /// <summary>From one follower's spot to the next nearest, waiting up to so many seconds at each until all are there; how many he had after him at most.</summary>
    private int Gather(ClientSession s, NavGrid grid, int wait, int enough)
    {
        var left = Data.Monsters.InScene(s.Scene).Where(Rules.Follows).ToList();
        int most = 0;
        while (After(s).Count < enough && left.Count > 0)
        {
            (float x, float z) = At(s);
            MonsterDefinition next = left.MinBy(m => (m.X - x) * (m.X - x) + (m.Z - z) * (m.Z - z))!;
            left.Remove(next);
            Run(s, grid, next.X, next.Z);
            for (int i = 0; i < wait && After(s).Any(p => Apart(p.State, At(s)) > 6f); i++) Second(s);
            most = Math.Max(most, After(s).Count);
        }
        return most;
    }

    private static float Apart(MonsterState state, (float X, float Z) at) => MathF.Sqrt((state.X - at.X) * (state.X - at.X) + (state.Z - at.Z) * (state.Z - at.Z));

    /// <summary>As if he had just come in: every monster of the floor back at its spot.</summary>
    private void Fresh(ClientSession s)
    {
        foreach (MonsterDefinition m in Data.Monsters.InScene(s.Scene))
        {
            MonsterState state = World.Monster(m, s.Copy);
            (state.Target, state.Pursuing, state.Way, state.WalkingUntil, state.X, state.Z, state.Hp, state.Dead) = (null, false, null, 0, m.X, m.Z, m.Hp, false);
        }
    }

    [Client070InstallFact]
    public async Task Ten_of_the_Crete_Maze_follow_round_corners_and_stand_side_by_side()
    {
        (GameClient client, ClientSession s) = await InAsync("followten", CreteFirstFloor);
        using GameClient _ = client;
        lock (World.Sync)
        {
            Fresh(s);
            // a high captain come back: ten at once do not kill him within a second
            InstanceBalanceTests.EquipFighter(s, 3, "SKILL_FALCHION", 120, 115);
            NavGrid grid = Grid(s.Scene, s.Copy);
            Assert.True(Data.Monsters.InScene(s.Scene).Count(Rules.Follows) >= 20, "too few followers on the floor");
            (float cx, float cz) = At(s);
            Watch();
            // running on without a stop: whoever does not catch up lets go after its time, and for no other reason
            // every finding is kept and the test goes on, so that one run shows them all
            var findings = new List<string>();
            void Check(bool good, string finding) { if (!good) { findings.Add(finding); output.WriteLine("FINDING: " + finding); } }
            int most = Gather(s, grid, 0, 1000);
            output.WriteLine($"running on: at most {most} at once, {_gaveUp.Count} let go for the time, fell {_fallen} times");
            foreach (string line in _gaveUp.Concat(_wrong)) output.WriteLine("  " + line);
            Check(_wrong.Count == 0, "running on: " + string.Join("; ", _wrong));
            Check(_fallen == 0, $"he fell {_fallen} times");
            // waiting after each until they are there: ten come together
            Fresh(s);
            _gaveUp.Clear();
            _wrong.Clear();
            s.TeleportTo(cx, cz);
            int gathered = Gather(s, grid, 15, 10);
            output.WriteLine($"waiting for them: {gathered} at once, {_gaveUp.Count} let go for the time");
            foreach (string line in _gaveUp.Concat(_wrong)) output.WriteLine("  " + line);
            Check(gathered >= 10, $"only {gathered} after him");
            Check(_wrong.Count == 0, "waiting for them: " + string.Join("; ", _wrong));
            _wrong.Clear();
            HashSet<int> crowd = After(s).Select(p => p.Monster.Id).ToHashSet();
            // on to a place at least two corners away that he reaches before the first may give up: on longer ways without a stop all let go by the
            // 30 s rule, for he is the faster one (0 of 10 came along on such a way, 2026-12-30)
            (float hx, float hz) = At(s);
            (float X, float Z, int Corners, float Length) goal = Data.Monsters.InScene(s.Scene).Select(m => Along(grid, (hx, hz), (m.X, m.Z), 80f))
                .Where(g => g.Corners >= 2 && g.Length > 50f).OrderByDescending(g => g.Length).FirstOrDefault();
            Assert.True(goal.Length > 0, "no place two corners and 50 to 85 m on");
            Stand(s, 8); // all ten are round him when he sets off
            crowd = After(s).Where(p => Apart(p.State, At(s)) <= 6f).Select(p => p.Monster.Id).ToHashSet();
            Check(crowd.Count >= 10, $"only {crowd.Count} stand round him when he sets off");
            long began = System.Diagnostics.Stopwatch.GetTimestamp();
            int seconds = _seconds;
            Assert.True(Run(s, grid, goal.X, goal.Z));
            Stand(s, 12);
            Check(_wrong.Count == 0, "two corners on: " + string.Join("; ", _wrong));
            output.WriteLine($"a second of the floor's monsters took {System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds / Math.Max(1, _seconds - seconds):F2} ms on average, {_longest:F1} ms at most");
            var here = After(s).Where(p => crowd.Contains(p.Monster.Id) && Apart(p.State, At(s)) <= 6f).ToList();
            output.WriteLine($"{here.Count} of {crowd.Count} stand round him after {goal.Corners} corners and {goal.Length:F0} m");
            Check(crowd.Count > 0 && here.Count >= crowd.Count * 8 / 10, $"{here.Count} of {crowd.Count} came along");
            // nobody stands in another
            var all = After(s).Where(p => Apart(p.State, At(s)) <= 6f).ToList();
            float nearest = all.SelectMany((a, i) => all.Skip(i + 1).Select(b => Apart(a.State, (b.State.X, b.State.Z)))).DefaultIfEmpty(-1f).Min();
            output.WriteLine($"{all.Count} within 6 m, nearest two {nearest:F2} m apart");
            string Jam() => string.Join("; ", all.SelectMany((a, i) => all.Skip(i + 1).Where(b => Apart(a.State, (b.State.X, b.State.Z)) < 0.5f).Select(b =>
                $"{a.Monster.Name} {a.Monster.Id}, {Apart(a.State, At(s)):F1} m from him, and {b.Monster.Name} {b.Monster.Id}, {Apart(b.State, At(s)):F1} m, stand {Apart(a.State, (b.State.X, b.State.Z)):F2} m apart")));
            Check(nearest >= 0.5f, nearest < 0 ? "fewer than two stand round him" : Jam());
            // he stands still: whoever has its place keeps it, nobody shuffles about
            var steps = all.ToDictionary(p => p.Monster.Id, _ => 0);
            for (int i = 0; i < 12; i++)
            {
                var stood = all.Select(p => (p.State.X, p.State.Z)).ToList();
                Second(s);
                for (int n = 0; n < all.Count; n++) if (Apart(all[n].State, stood[n]) > 0.05f) steps[all[n].Monster.Id]++;
            }
            output.WriteLine($"in the next 12 s: {steps.Values.Sum()} steps by {steps.Values.Count(n => n > 0)} of {all.Count}, at most {steps.Values.DefaultIfEmpty(0).Max()} by one");
            Check(steps.Values.All(n => n <= 1), "they shuffle about: " + string.Join(", ", steps.Where(p => p.Value > 1).Select(p => $"{p.Key} {p.Value} steps")));
            // an area skill finds them all
            var struck = (List<MonsterDefinition>)typeof(ClientSession).GetMethod("MonstersAround", Hidden)!.Invoke(s, [6f])!;
            output.WriteLine($"an area skill finds {struck.Count}");
            Check(struck.Count >= here.Count, $"an area skill finds only {struck.Count} of {here.Count}");
            // out by the door: nobody waits there
            int floor = s.Scene, copy = s.Copy;
            s.EnterScene(1505999);
            Second();
            foreach (MonsterDefinition m in Data.Monsters.InScene(floor).Where(m => crowd.Contains(m.Id)))
            {
                MonsterState state = World.Monster(m, copy);
                Check(state.Target == null, $"{m.Name} ({m.Id}) is still after him when he has left");
                Check(Apart(state, (m.X, m.Z)) <= Data.Rules.Combat.RoamOf(m) + 0.1f, $"{m.Name} ({m.Id}) waits {Apart(state, (m.X, m.Z)):F0} m from its spot");
            }
            _watching = false;
            output.WriteLine($"{_slow.Count} of {_seconds} seconds with a step over 20 ms or 20 ms of real time before it");
            foreach (string line in _slow) output.WriteLine("  " + line);
            output.WriteLine($"FIGURE: {_fellBack} fell back farther than their own speed explains, at most {_fellBackMost:F1} m");
            Assert.True(findings.Count == 0, string.Join(Environment.NewLine, findings));
        }
    }

    [Client070InstallFact]
    public async Task One_that_does_not_reach_him_gives_up_after_the_time_and_walks_home_without_recovering()
    {
        (GameClient client, ClientSession s) = await InAsync("followtime", CreteFirstFloor);
        using GameClient _ = client;
        lock (World.Sync)
        {
            Fresh(s);
            InstanceBalanceTests.EquipFighter(s, 3, "SKILL_FALCHION", 120, 115);
            NavGrid grid = Grid(s.Scene, s.Copy);
            MonsterDefinition m = Data.Monsters.InScene(s.Scene).First(Rules.Follows);
            MonsterState state = World.Monster(m, s.Copy);
            // struck from farther off than it notices anybody: it comes all the same
            s.TeleportTo(m.X, m.Z);
            state.Hp = m.Hp / 2;
            World.Provoke(m, s);
            Assert.Same(s, state.Target);
            // out of its sight and always moving on: never within its reach
            (float X, float Z) far = Data.Monsters.InScene(s.Scene).Select(o => (o.X, o.Z)).MaxBy(p => MathF.Abs(p.X - m.X) + MathF.Abs(p.Z - m.Z));
            s.TeleportTo(far.X, far.Z);
            foreach (MonsterDefinition other in Data.Monsters.InScene(s.Scene)) if (other.Id != m.Id) World.Monster(other, s.Copy).Dead = true;
            int held = 0;
            while (state.Target != null && held < 90) { s.SetHp(s.MaxHp); if (Apart(state, At(s)) < 25f) s.TeleportTo(m.X, m.Z); Second(); held++; }
            output.WriteLine($"{m.Name} gave up after {held} s, {Apart(state, (m.X, m.Z)):F0} m from its spot");
            Assert.InRange(held, 29, 33);
            // a blow starts the time anew
            World.Provoke(m, s);
            for (int i = 0; i < 20; i++) Second();
            World.Provoke(m, s);
            for (int i = 0; i < 20; i++) Second();
            Assert.Same(s, state.Target);
            // he runs faster than it does: whoever keeps running shakes it off, some way from its spot
            (state.X, state.Z, state.Way, state.WalkingUntil) = (m.X, m.Z, null, 0);
            s.TeleportTo(m.X, m.Z);
            World.Provoke(m, s);
            state.Hp = m.Hp / 2;
            int ran = _seconds;
            for (int lap = 0; lap < 6 && state.Target != null; lap++)
                Assert.True(lap % 2 == 0 ? Run(s, grid, far.X, far.Z, () => state.Target == null) : Run(s, grid, m.X, m.Z, () => state.Target == null));
            ran = _seconds - ran;
            float before = Apart(state, (m.X, m.Z));
            output.WriteLine($"shaken off after {ran} s of running, {Apart(state, At(s)):F0} m behind him, {before:F0} m from its spot");
            Assert.Null(state.Target);
            Assert.InRange(ran, 30, 60);
            Assert.True(before > 20f, "it never came after him");
            // home: at a walk, and it recovers only there
            s.TeleportTo(far.X, far.Z);
            int walked = 0;
            float longest = 0;
            while (state.Pursuing && walked < 400)
            {
                (float X, float Z) stood = (state.X, state.Z);
                Second(s);
                Assert.Null(state.Target);
                longest = Math.Max(longest, Apart(state, stood));
                walked++;
            }
            output.WriteLine($"home from {before:F0} m in {walked} s, at most {longest:F1} m in a second");
            Assert.True(walked >= 10, "nobody walked home");
            Assert.True(longest <= Rules.HomeSpeed * 1.1f, $"it jumped {longest:F1} m");
            Assert.False(state.Pursuing);
            Assert.True(Apart(state, (m.X, m.Z)) < 0.5f);
            Assert.True(walked >= before / Rules.HomeSpeed - 1, "faster than a walk");
            Assert.Equal(m.Hp / 2, state.Hp);
            Fresh(s);
        }
    }

    [ClientInstallFact]
    public async Task In_the_open_a_monster_still_lets_go_at_fourteen_metres()
    {
        (GameClient client, ClientSession s) = await InAsync("followopen", Madagascar);
        using GameClient _ = client;
        lock (World.Sync)
        {
            // one that has just set out on a walk of its own looks at nobody before the walk is over
            Fresh(s);
            MonsterDefinition m = Data.Monsters.InScene(s.Scene).First(o => o.Aggressive);
            Assert.False(Rules.Follows(m));
            MonsterState state = World.Monster(m, s.Copy);
            s.TeleportTo(m.X, m.Z);
            World.Provoke(m, s);
            s.TeleportTo(m.X + 40f, m.Z);
            Second();
            Second();
            Assert.NotSame(s, state.Target);
        }
    }

    /// <summary>Two Spotted Tigers of Madagascar stood in exactly the same place beside a party bot, and four in a heap by the captain (Codex,
    /// 2026-12-30): in the open country nobody looked for a place of its own. Here as it was there: they come after him from their spots, he goes on
    /// and they come again, then they begin on one spot within reach without a step.</summary>
    [ClientInstallTheory]
    [InlineData(2, true)]
    [InlineData(4, true)]
    [InlineData(2, false)]
    [InlineData(4, false)]
    public async Task In_the_open_monsters_round_one_target_do_not_stand_in_each_other(int count, bool bot)
    {
        (GameClient client, ClientSession s) = await InAsync($"opencrowd{count}{(bot ? "b" : "c")}", Madagascar);
        using GameClient _ = client;
        lock (World.Sync)
        {
            bool was = s.IsBot;
            try
            {
                s.IsBot = bot;
                Fresh(s);
                InstanceBalanceTests.EquipFighter(s, 3, "SKILL_SWORD", 120, 115);
                List<MonsterDefinition> all = Data.Monsters.InScene(s.Scene).ToList();
                List<MonsterDefinition> tigers = all.Where(m => m.Name == "Spotted Tiger").OrderBy(m => (m.X - 71f) * (m.X - 71f) + (m.Z + 268.8f) * (m.Z + 268.8f)).Take(count).ToList();
                Assert.Equal(count, tigers.Count);
                foreach (MonsterDefinition other in all) if (!tigers.Contains(other)) World.Monster(other, s.Copy).Dead = true;
                List<MonsterState> states = tigers.Select(m => World.Monster(m, s.Copy)).ToList();
                var findings = new List<string>();
                void Stands(string when)
                {
                    Stand(s, 8);
                    var struck = states.Select(state => state.NextAttackAt).ToList();
                    Stand(s, 5);
                    string where = string.Join(" ", states.Select(state => $"({state.X:F1} {state.Z:F1})"));
                    float nearest = states.SelectMany((a, i) => states.Skip(i + 1).Select(b => Apart(a, (b.X, b.Z)))).Min();
                    output.WriteLine($"{when}: he at {At(s).X:F1} {At(s).Z:F1}, they at {where}, nearest two {nearest:F2} m apart");
                    if (nearest < 0.55f) findings.Add($"{when}: two stand {nearest:F2} m apart, {where}");
                    for (int i = 0; i < count; i++)
                    {
                        if (states[i].Target != s) findings.Add($"{when}: {tigers[i].Id} let him go");
                        if (Apart(states[i], At(s)) > Data.Rules.Combat.MeleeReach) findings.Add($"{when}: {tigers[i].Id} is out of reach, {Apart(states[i], At(s)):F1} m");
                        if (states[i].NextAttackAt == struck[i]) findings.Add($"{when}: {tigers[i].Id} did not strike in 5 s");
                    }
                }

                s.TeleportTo(71f, -268.8f);
                foreach (MonsterDefinition tiger in tigers) World.Provoke(tiger, s);
                Stands("they come from their spots");
                Assert.True(Run(s, Grid(s.Scene, s.Copy), 63.6f, -247.3f), "no way on");
                Stands("he has gone on");
                foreach (MonsterState state in states) (state.X, state.Z, state.WalkingUntil) = (At(s).X + 1.2f, At(s).Z, 0);
                Stands("all begin on one spot");
                Assert.True(findings.Count == 0, string.Join(Environment.NewLine, findings));
            }
            finally
            {
                s.IsBot = was;
                Fresh(s);
            }
        }
    }

    /// <summary>Four Spotted Tigers stood 0.8 to 1.0 m apart on one side of the captain, body in body, over several attacks (Codex, 2026-12-31):
    /// every animal had the room of a person. Large ones keep the room of their size and stand on all sides of him before any two stand close.</summary>
    [ClientInstallTheory]
    [InlineData(Madagascar, "Spotted Tiger", 4, true)]
    [InlineData(Madagascar, "Spotted Tiger", 4, false)]
    [InlineData(1508011, "Black Bear", 4, false)]
    [InlineData(1601022, "Cliff valley male lion", 4, false)]
    public async Task Large_animals_keep_the_room_of_their_size_and_stand_on_all_sides(int scene, string name, int count, bool bot)
    {
        (GameClient client, ClientSession s) = await InAsync($"big{scene % 100000}{(bot ? "b" : "c")}", scene);
        using GameClient _ = client;
        lock (World.Sync)
        {
            bool was = s.IsBot;
            try
            {
                s.IsBot = bot;
                Fresh(s);
                InstanceBalanceTests.EquipFighter(s, 3, "SKILL_SWORD", 120, 115);
                List<MonsterDefinition> all = Data.Monsters.InScene(scene).ToList();
                MonsterDefinition first = all.First(m => m.Name == name);
                (float X, float Z) near = scene == Madagascar ? (71f, -268f) : (first.X, first.Z);
                List<MonsterDefinition> large = all.Where(m => m.Name == name).OrderBy(m => Far(near, (m.X, m.Z))).Take(count).ToList();
                Assert.Equal(count, large.Count);
                foreach (MonsterDefinition other in all) if (!large.Contains(other)) World.Monster(other, s.Copy).Dead = true;
                List<MonsterState> states = large.Select(m => World.Monster(m, s.Copy)).ToList();
                NavGrid grid = Grid(scene, s.Copy);
                (float X, float Z) open = OpenGround(grid, near);
                // the tigers' shoulders are 0.7 m wide, the bears' 0.9 m, and all heads point at him: three quarters of the room they need
                float least = 0.76f * name switch { "Spotted Tiger" => 1.4f, "Black Bear" => 1.9f, _ => 1.8f } - 0.02f;
                var findings = new List<string>();

                void Stands(string when)
                {
                    Stand(s, 8);
                    var struck = states.Select(state => state.NextAttackAt).ToList();
                    Stand(s, 5);
                    (float X, float Z) he = At(s);
                    string where = string.Join(" ", states.Select(state => $"({state.X - he.X:F1} {state.Z - he.Z:F1})"));
                    float nearest = states.SelectMany((a, i) => states.Skip(i + 1).Select(b => Apart(a, (b.X, b.Z)))).Min();
                    List<float> turns = states.Select(state => MathF.Atan2(state.Z - he.Z, state.X - he.X) * 180f / MathF.PI).Order().ToList();
                    float gap = turns.Select((turn, i) => i == 0 ? turn + 360f - turns[^1] : turn - turns[i - 1]).Max();
                    List<float> off = states.Select(state => Apart(state, he)).ToList();
                    output.WriteLine($"{name}, {when}: from him {where}, nearest two {nearest:F2} m apart, the widest side without one {gap:F0} degrees; {off.Min():F2} to {off.Max():F2} m from him (his blade and their blows reach {Data.Rules.Combat.MeleeReach:F1} m)");
                    if (nearest < least) findings.Add($"{when}: two stand {nearest:F2} m apart, {least:F2} m is the least, {where}");
                    if (gap > 220f) findings.Add($"{when}: all stand on one side of him, {gap:F0} degrees are free, {where}");
                    for (int i = 0; i < count; i++)
                    {
                        if (states[i].Target != s) findings.Add($"{when}: {large[i].Id} let him go");
                        if (Apart(states[i], he) > Data.Rules.Combat.MeleeReach) findings.Add($"{when}: {large[i].Id} is out of reach, {Apart(states[i], he):F1} m");
                        if (Apart(states[i], he) < Data.Rules.Combat.MonsterTooNear) findings.Add($"{when}: {large[i].Id} stands in him, {Apart(states[i], he):F1} m");
                        if (states[i].NextAttackAt == struck[i]) findings.Add($"{when}: {large[i].Id} did not strike in 5 s");
                    }
                    // whoever has his place keeps it
                    var steps = new int[count];
                    for (int second = 0; second < 12; second++)
                    {
                        var stood = states.Select(state => (state.X, state.Z)).ToList();
                        Second(s);
                        for (int i = 0; i < count; i++) if (Apart(states[i], stood[i]) > 0.05f) steps[i]++;
                    }
                    if (steps.Max() > 1) findings.Add($"{when}: they shuffle about, steps in 12 s: {string.Join(" ", steps)}");
                }

                // all from one side, close behind each other
                s.TeleportTo(open.X, open.Z);
                for (int i = 0; i < count; i++)
                {
                    (states[i].X, states[i].Z, states[i].WalkingUntil) = (open.X + 2.2f + 0.2f * i, open.Z + 0.3f * (i % 2), 0);
                    World.Provoke(large[i], s);
                }
                Stands("they come from one side");
                foreach (MonsterState state in states) (state.X, state.Z, state.WalkingUntil) = (open.X + 1.2f, open.Z, 0);
                Stands("all begin on one spot");
                if (scene == Madagascar)
                {
                    // where Codex stood, from their own spots
                    Fresh(s);
                    foreach (MonsterDefinition other in all) if (!large.Contains(other)) World.Monster(other, s.Copy).Dead = true;
                    s.TeleportTo(near.X, near.Z);
                    foreach (MonsterDefinition tiger in large) World.Provoke(tiger, s);
                    Stands("at 71 -268");
                }
                Assert.True(findings.Count == 0, string.Join(Environment.NewLine, findings));
            }
            finally
            {
                s.IsBot = was;
                Fresh(s);
            }
        }
    }

    /// <summary>No limit to how many attack: sixteen large ones round one captain are more than have the room of their size, and each still strikes him
    /// and stands where a blade in either hand of his reaches it (MeleeReach). What a second of the scene costs with them stands in the output.</summary>
    [ClientInstallTheory]
    [InlineData(Madagascar, "Tiger")]
    [InlineData(1505006, "Giant Tarantula")]
    public async Task Sixteen_large_ones_all_reach_the_captain_and_he_them(int scene, string kind)
    {
        (GameClient client, ClientSession s) = await InAsync("bigcrowd" + scene % 10, scene);
        using GameClient _ = client;
        lock (World.Sync)
        {
            try
            {
                Fresh(s);
                InstanceBalanceTests.EquipFighter(s, 3, "SKILL_SWORD", 120, 115);
                List<MonsterDefinition> all = Data.Monsters.InScene(scene).ToList();
                List<MonsterDefinition> tigers = all.Where(m => m.Name.EndsWith(kind, StringComparison.Ordinal)).Take(16).ToList();
                Assert.Equal(16, tigers.Count);
                foreach (MonsterDefinition other in all) if (!tigers.Contains(other)) World.Monster(other, s.Copy).Dead = true;
                (float X, float Z) open = OpenGround(Grid(scene, s.Copy), scene == Madagascar ? (71f, -268f) : (tigers[0].X, tigers[0].Z));
                s.TeleportTo(open.X, open.Z);
                List<MonsterState> states = tigers.Select(m => World.Monster(m, s.Copy)).ToList();
                for (int i = 0; i < 16; i++)
                {
                    (states[i].X, states[i].Z, states[i].WalkingUntil) = (open.X + 1f + 0.3f * (i % 4), open.Z - 0.6f + 0.4f * (i / 4), 0);
                    World.Provoke(tigers[i], s);
                }
                var cost = new List<double>();
                for (int second = 0; second < 15; second++)
                {
                    long began = System.Diagnostics.Stopwatch.GetTimestamp();
                    Second(s);
                    cost.Add(System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds);
                }
                var struck = states.Select(state => state.NextAttackAt).ToList();
                Stand(s, 6);
                float nearest = states.SelectMany((a, i) => states.Skip(i + 1).Select(b => Apart(a, (b.X, b.Z)))).Min();
                output.WriteLine($"16 of {kind}, nearest two {nearest:F2} m apart, {states.Min(state => Apart(state, At(s))):F2} to {states.Max(state => Apart(state, At(s))):F2} m from him; a second costs {cost.Order().ElementAt(7):F2} ms in the middle, {cost.Max():F2} ms at most");
                Assert.All(states, state => Assert.True(Apart(state, At(s)) <= Data.Rules.Combat.MeleeReach, $"{Apart(state, At(s)):F1} m from him"));
                Assert.All(Enumerable.Range(0, 16), i => Assert.True(states[i].NextAttackAt != struck[i], $"{tigers[i].Id} did not strike in 6 s"));
            }
            finally
            {
                Fresh(s);
            }
        }
    }

    private static float Far((float X, float Z) a, (float X, float Z) b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    /// <summary>The nearest spot with 3 m of open ground on every side, so that a rock does not decide who stands where.</summary>
    private static (float X, float Z) OpenGround(NavGrid grid, (float X, float Z) near)
    {
        for (float off = 0; off < 60f; off += 1f)
            for (int i = 0; i < 24; i++)
            {
                float turn = i * MathF.PI / 12, x = near.X + off * MathF.Cos(turn), z = near.Z + off * MathF.Sin(turn);
                if (grid.IsWalkable(x, z) && Enumerable.Range(0, 24).All(k => (X: x + 3f * MathF.Cos(k * MathF.PI / 12), Z: z + 3f * MathF.Sin(k * MathF.PI / 12)) is var edge
                        && grid.IsWalkable(edge.X, edge.Z) && grid.LineOfSight(x, z, edge.X, edge.Z)))
                    return (x, z);
            }
        throw new InvalidOperationException($"no open ground near {near}");
    }

    /// <summary>People and small animals keep their 0.8 m; every large model named exists.</summary>
    [ClientInstallFact]
    public void Only_large_creatures_take_more_room_than_people()
    {
        foreach (string person in (string[])["Pirate Swordsman", "Viking Lord", "Caveman Warrior", "Jackal", "Coyote", "Wild Wolf", "Wild Boar", "Goat", "Crab", "Hare"])
            Assert.All(Data.Monsters.Values.Where(m => m.Name == person), m => Assert.Equal(OwnAnimals.FoeSpace, CreatureSpace.Of(m.Model)));
        foreach (string large in (string[])["Spotted Tiger", "Black Bear", "Rhinoceros", "Giant Tarantula"])
            Assert.All(Data.Monsters.Values.Where(m => m.Name == large), m => Assert.InRange(CreatureSpace.Of(m.Model), 1.3f, CreatureSpace.MostSpace));
    }

    /// <summary>A captain and a Viking Lord met on the very same spot and fought there, body in body (Codex, 2026-12-30).</summary>
    [ClientInstallTheory]
    [InlineData(Madagascar)]
    [InlineData(CreteFirstFloor)]
    public async Task One_that_stands_on_a_captain_takes_one_step_back_and_strikes_on_time(int scene)
    {
        (GameClient client, ClientSession s) = await InAsync("stepback" + scene % 10, scene);
        using GameClient _ = client;
        lock (World.Sync)
        {
            Fresh(s);
            InstanceBalanceTests.EquipFighter(s, 3, "SKILL_SWORD", 120, 115);
            List<MonsterDefinition> all = Data.Monsters.InScene(scene).ToList();
            MonsterDefinition m = all.First(o => o.Aggressive && !o.Guard && !o.Flees && o.Boss.Length == 0 && (scene == Madagascar || Rules.Follows(o)));
            foreach (MonsterDefinition other in all) if (other.Id != m.Id) World.Monster(other, s.Copy).Dead = true;
            MonsterState state = World.Monster(m, s.Copy);
            s.TeleportTo(m.X, m.Z);
            int steps = 0, blows = 0;
            long latest = 0;
            void Ticks(int count)
            {
                for (int i = 0; i < count; i++)
                {
                    s.SetHp(s.MaxHp);
                    (float x, float z, long due) = (state.X, state.Z, state.NextAttackAt);
                    GameClock.Advance(TimeSpan.FromMilliseconds(World.CombatTickMilliseconds));
                    typeof(World).GetMethod("TickMonsters", Hidden)!.Invoke(World, null);
                    if (Apart(state, (x, z)) > 0.05f) steps++;
                    if (state.NextAttackAt == due) continue;
                    blows++;
                    latest = Math.Max(latest, GameClock.TickCount64 - due);
                }
            }
            World.Provoke(m, s);
            (state.X, state.Z, state.WalkingUntil) = (m.X, m.Z, 0);
            // held by a Wounding Shot it cannot step
            state.HeldUntil = GameClock.TickCount64 + 3000;
            Ticks(10);
            Assert.Equal(0, steps);
            state.HeldUntil = 0;
            Ticks(80);
            float away = Apart(state, At(s));
            output.WriteLine($"{m.Name} in {scene}: {steps} step, now {away:F2} m away; {blows} blows in 22 s, the latest {latest} ms after it was due");
            Assert.Same(s, state.Target);
            Assert.Equal(1, steps);
            Assert.InRange(away, 1.1f, Data.Rules.Combat.MeleeReach);
            Assert.True(blows >= 7, $"only {blows} blows");
            Assert.True(latest <= World.CombatTickMilliseconds + 100, $"a blow came {latest} ms late");
            // he walks into it while it stands there: again one step
            s.TeleportTo(state.X, state.Z);
            steps = 0;
            Ticks(40);
            Assert.Equal(1, steps);
            Fresh(s);
        }
    }

    [ClientInstallFact]
    public void Every_dungeon_of_the_rule_has_monsters_and_every_name_that_stays_is_one_of_theirs()
    {
        foreach (int scene in Rules.Scenes)
        {
            List<MonsterDefinition> all = Data.Monsters.InScene(scene).ToList();
            output.WriteLine($"{scene}: {all.Count(Rules.Follows)} of {all.Count} follow");
            Assert.True(all.Any(Rules.Follows), $"nobody follows in {scene}");
        }
        HashSet<string> names = Rules.Scenes.SelectMany(s => Data.Monsters.InScene(s)).Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // the Small Wildmen of quest 787 (level 20) stand in the Rain Forest Relic or outside, as the owner decides: they need only exist
        const string wildman = "Small Wildman";
        Assert.Contains(wildman, Rules.Stay);
        Assert.Contains(Data.Monsters.Values, m => m.Name == wildman);
        Assert.All(Rules.Stay.Where(name => name != wildman), name => Assert.Contains(name, names));
        // every floor of every instance: none is forgotten (1601020 was)
        Assert.Empty(InstanceData.Load(fixture.Server!.Context.Settings, Data.Scenes).Instances.SelectMany(i => i.Floors)
            .Where(f => !OpenVCO.Formats.Scenes.RoomFile.IsRoom(f)).Except(Rules.Scenes)); // our own rooms keep the 14 m: one room, no way to lead anybody
        // the open country keeps its old rule
        Assert.All(Rules.Scenes, s => Assert.False(s % 1000 == 999));
    }

    /// <summary>
    /// The one exception to "whoever fights them one by one must win": the Barbarian Champion on Hurricane Island's third floor.
    /// 2026-12-30: the owner said yes to lowering the HP of seven other kinds there, while the Champion keeps his for now (240,000 from a guide
    /// of 2009, 120,000 in the copy). A lone captain has to go round him. No other exception without the coordinator's word.
    /// Reason he may stay: Hurricane Island is a dungeon for teams, companions count (owner, 30 December 2026).
    /// </summary>
    private const int ChampionFloor = 1601022;
    private const string Champion = "Barbarian Champion";

    /// <summary>
    /// The four strong ones of the same floor, one of each, which a lone captain need not beat either (coordinator 2026-12-30). Reason: the owner
    /// decided on 30 December 2026 that Hurricane Island stays a dungeon for teams and which seven kinds are lowered; these were not among them, so
    /// their HP stays. That a party beats each of them: CliffValleyTests.A_party_of_level_120_beats_each_of_the_four_strong_ones. Every other
    /// monster of the floor must still be beaten alone (CliffValleyTests.A_lone_captain_beats_every_ordinary_monster_but_the_Champion fights every kind).
    /// </summary>
    internal static readonly Dictionary<int, string> ForTeams = new()
    {
        [101057] = "Cliff valley lion king", [101058] = "Barbarian gorilla guardian",
        [101059] = "Cliff Valley gorilla king", [101060] = "Cliff valley tyrannosaurus king",
    };

    /// <summary>How many followers at once a captain gets the better of, alone and with two companions of his level: of the floor's ordinary
    /// monsters, in gear five levels below his own, with potions. Printed; whoever fights them one by one must win.</summary>
    [Client070InstallFact]
    public async Task How_many_at_once_a_captain_can_take_in_every_dungeon()
    {
        (GameClient client, ClientSession s) = await InAsync("followcrowd", CreteFirstFloor);
        using GameClient _ = client;
        var lost = new List<string>();
        bool championStands = false;
        var teamStands = new HashSet<int>();
        // the exception is for these four in this place, not for whatever has their numbers after the next generator run
        Assert.All(ForTeams, one => Assert.Equal((ChampionFloor, one.Value), (Data.Monsters[one.Key].Scene, Data.Monsters[one.Key].Name)));
        lock (World.Sync)
        {
            CombatRuleSet combat = Data.Rules.Combat;
            foreach (int scene in Rules.Scenes.Order())
            {
                List<MonsterDefinition> crowd = Data.Monsters.InScene(scene).Where(Rules.Follows).OrderBy(m => m.Id).ToList();
                List<int> levels = crowd.Select(m => m.Level).Order().ToList();
                int middle = levels[levels.Count / 2];
                // the ordinary ones of the floor
                crowd = crowd.Where(m => Math.Abs(m.Level - middle) <= 8).ToList();
                foreach (int level in new[] { middle, middle + 10, 120 }.Select(l => Math.Clamp(l, 11, 120)).Distinct())
                {
                    bool top = level == 120;
                    InstanceBalanceTests.EquipFighter(s, top ? 3 : 0, top ? "SKILL_FALCHION" : "SKILL_SWORD", level, level - 5);
                    SimFighter one = Research070Helpers.Fighter(fixture.Server!.Context, s, "melee");
                    var line = new System.Text.StringBuilder();
                    foreach (int men in new[] { 1, 3 })
                    {
                        line.Append(men == 1 ? "alone:" : "  with two:");
                        foreach (int many in new[] { 1, 2, 3, 5, 8, 12 })
                        {
                            if (many > crowd.Count) continue;
                            int won = 0, seconds = 0;
                            const int fights = 12;
                            // alone and one by one the others are all tested; the Champion and the four strong ones have fights of their own below
                            List<MonsterDefinition> drawn = scene == ChampionFloor && men == 1 && many == 1 ? crowd.Where(m => m.Name != Champion && !ForTeams.ContainsKey(m.Id)).ToList() : crowd;
                            for (int seed = 1; seed <= fights; seed++)
                            {
                                List<MonsterDefinition> foes = Enumerable.Range(0, many).Select(i => drawn[(seed * 5 + i) % drawn.Count]).ToList();
                                var wave = new BossRule { SummonCount = many - 1, SummonBelowPercent = 100 - 1, SummonEverySeconds = 100000 };
                                SimResult r = new BossFightSim(combat, Data.Rules.Character, seed * 31 + many).Run(foes[0], many == 1 ? null : wave, foes.Skip(1).ToList(),
                                    Enumerable.Range(0, men).Select(i => one.Fresh("fighter" + i)).ToList(), 1800);
                                if (r.Cleared && r.Deaths == 0) won++;
                                seconds += r.Seconds;
                            }
                            line.Append($" {many}={100 * won / fights}%({seconds / fights}s)");
                            if (many == 1 && level >= middle + 10 && won < fights) lost.Add($"{scene} at {level}: one by one {won} of {fights}, {men} men");
                        }
                    }
                    output.WriteLine($"{scene} level {middle}, captain {level}: {line}");
                    if (scene != ChampionFloor) continue;
                    MonsterDefinition champion = crowd.First(m => m.Name == Champion);
                    int beaten = Enumerable.Range(1, 12).Count(seed =>
                        new BossFightSim(combat, Data.Rules.Character, seed * 31 + 1).Run(champion, null, [], [one.Fresh("fighter")], 1800) is { Cleared: true, Deaths: 0 });
                    output.WriteLine($"{scene} captain {level} alone against the {Champion} ({champion.Hp} HP): {beaten} of 12 (the exception, owner 2026-12-30)");
                    if (level >= middle + 10 && beaten < 12) championStands = true;
                    foreach ((int id, string name) in ForTeams)
                    {
                        MonsterDefinition strong = Data.Monsters[id];
                        int alone = Enumerable.Range(1, 12).Count(seed =>
                            new BossFightSim(combat, Data.Rules.Character, seed * 31 + 1).Run(strong, null, [], [one.Fresh("fighter")], 1800) is { Cleared: true, Deaths: 0 });
                        output.WriteLine($"{scene} captain {level} alone against the {name} ({strong.Hp} HP): {alone} of 12 (for teams, coordinator 2026-12-30)");
                        if (level >= middle + 10 && alone < 12) teamStands.Add(id);
                    }
                }
            }
        }
        if (!championStands) lost.Add($"a lone captain now beats the {Champion} on {ChampionFloor}: take the exception out of this test and of docs/instances-colonies-arenas.md");
        foreach ((int id, string name) in ForTeams.Where(t => !teamStands.Contains(t.Key)))
            lost.Add($"a lone captain now beats the {name} ({id}) on {ChampionFloor}: take the exception out of this test and of docs/instances-colonies-arenas.md");
        Assert.True(lost.Count == 0, string.Join("; ", lost));
    }

    [ClientInstallFact]
    public async Task On_its_way_home_it_leaves_one_alone_who_has_just_stood_up_and_notices_him_later()
    {
        (GameClient client, ClientSession s) = await InAsync("followcalm", CreteFirstFloor);
        using GameClient _ = client;
        lock (World.Sync)
        {
            Fresh(s);
            MonsterDefinition m = Data.Monsters.InScene(s.Scene).First(Rules.Follows);
            MonsterState state = World.Monster(m, s.Copy);
            foreach (MonsterDefinition other in Data.Monsters.InScene(s.Scene)) if (other.Id != m.Id) World.Monster(other, s.Copy).Dead = true;
            s.TeleportTo(m.X, m.Z);
            World.Provoke(m, s);
            Second();
            s.SetHp(0);
            Second();
            Assert.Null(state.Target);
            typeof(ClientSession).GetMethod("StandUp", Hidden)!.Invoke(s, [s.MaxHp]);
            state.Pursuing = true;
            (state.X, state.Z) = (m.X + 0.2f, m.Z);
            state.HeldUntil = GameClock.TickCount64 + 60000;
            for (int i = 0; i < Rules.CalmSeconds - 2; i++) { Second(); Assert.Null(state.Target); }
            for (int i = 0; i < 4; i++) { s.SetHp(s.MaxHp); Second(); }
            Assert.Same(s, state.Target);
            state.HeldUntil = 0;
            Fresh(s);
        }
    }
}
