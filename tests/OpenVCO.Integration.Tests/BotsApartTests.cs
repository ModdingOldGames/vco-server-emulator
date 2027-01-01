using System.Diagnostics;
using OpenVCO.Bots;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Farming bots spread out (owner 2027-01-01: "bots on farming script all go together, add some randomness to target selection").</summary>
[Collection("server")]
public sealed class BotsApartTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const int Small = 1026999, Large = 1032999; // 68 monsters of level 0 to 10, and 116 (the level 26 ones are left alone)
    private static readonly Lazy<WorldAtlas> Atlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private World World => fixture.Server!.Context.World;

    [Fact]
    public void The_pick_is_random_but_likes_near_ones_and_leaves_others_their_prey()
    {
        var prey = new List<(float, float, bool)> { (4, 5, true), (6, 5, false), (9, 5, false), (15, 5, false), (60, 5, false) };
        List<int> Draw(int seed, List<(float, float, bool)> from)
        {
            var random = new Random(seed);
            return Enumerable.Range(0, 4000).Select(_ => HuntBoard.Choose(random, from)).ToList();
        }
        List<int> picks = Draw(5, prey);
        Assert.Equal(picks, Draw(5, prey));
        int Of(int i) => picks.Count(p => p == i);
        Assert.Equal(0, Of(0)); // another's
        Assert.Equal(0, Of(4)); // too far
        Assert.True(Of(1) > Of(2) && Of(2) > Of(3) && Of(3) > 0, $"{Of(1)}, {Of(2)}, {Of(3)}");
        // only when no free one is near by it joins another's, after looking 60 m farther
        Assert.Contains(0, Draw(5, [(4, 5, true), (90, 5, false)]));
        Assert.Equal(-1, HuntBoard.Choose(new Random(1), []));
    }

    private sealed class Figures
    {
        public double BotSeconds, Near, Inside, SameTarget, Cpu, Longest;
        public int Knots, Kills;
        public Dictionary<string, double> InsideDoing = [];
        public long Xp, Coins;
        public double Hours;
        public override string ToString() => $"{100 * Near / BotSeconds:F1} % of the time within 1.5 m of another bot, {100 * Inside / BotSeconds:F1} % inside one (0.7 m), {100 * SameTarget / BotSeconds:F1} % after another's target; "
            + $"{Knots} knots of 5 s and more, the longest {Longest:F0} s; an hour and bot: {Kills / Hours:F0} kills, {Xp / Hours:F0} XP, {Coins / Hours:F0} silver; {Cpu:F2} CPU seconds a minute of the game; inside one another: {string.Join(", ", InsideDoing.OrderByDescending(d => d.Value).Take(6).Select(d => $"{d.Key} {d.Value:F0} s"))}";
    }

    /// <summary>A dozen bots of level 12 arrive together in the suburb and farm there.</summary>
    private async Task<Figures> Farm(string prefix, bool apart, int count, int seconds, int suburb, Func<MonsterDefinition, bool>? only = null, Action? each = null)
    {
        HuntBoard.Reset();
        EmbeddedServer server = fixture.Server!;
        GameData data = server.Context.Data;
        List<MonsterDefinition> stand = data.Monsters.InScene(suburb).Where(m => m.SummonedBy.Length == 0).ToList();
        lock (World.Sync) foreach (MonsterDefinition m in stand.Where(m => only != null && !only(m))) World.Monster(m).Dead = true;
        var runner = new BotRunner(new BotRunnerOptions
        {
            ListPort = server.ListPort, AccountPrefix = prefix, Seed = 101, ClientPath = TestEnvironment.ClientPath, Atlas = Atlas.Value, StaggerDelay = TimeSpan.FromMilliseconds(300),
        }, _ =>
        {
            UtilityBrain brain = new UtilityBrain().Add(new DefendBehaviour()).Add(new RestBehaviour()).Add(new GrindBehaviour());
            return apart ? brain.Add(new KeepApartReflex()) : brain;
        });
        ClientSession? Of(BotHandle bot) => bot.Context == null ? null : World.FindPlayer(bot.Context.See.Name);
        using var stop = new CancellationTokenSource();
        Task running = runner.RunAsync(count, stop.Token, c =>
        {
            c.KeepsApart = apart;
            lock (World.Sync)
            {
                ClientSession s = World.FindPlayer(c.See.Name)!;
                InstanceBalanceTests.EquipFighter(s, 1, "SKILL_SWORD", 12, 12);
                s.SendSkillState();
                s.SetHp(s.MaxHp);
                s.Travel(suburb);
            }
        });
        var f = new Figures();
        try
        {
            using IDisposable faster = GameClock.Faster(4);
            DateTime deadline = GameClock.UtcNow.AddSeconds(120);
            int There() { lock (World.Sync) return runner.Bots.Count(b => Of(b) is { InWorld: true } s && s.Scene == suburb); }
            var arrived = new Dictionary<string, double>();
            DateTime opened = GameClock.UtcNow;
            string Whereabouts(BotHandle bot)
            {
                ClientSession? s = Of(bot);
                string came = arrived.TryGetValue(bot.Name, out double after) ? $"first there after {after:F0} s" : "never there";
                return $"{bot.Name}: {came}, {bot.Status}, {bot.Ticks} ticks, behaviour {bot.Context?.Stats.Behaviour ?? "none yet"}, "
                    + (s == null ? "no session in the world" : $"in world {s.InWorld}, scene {s.Scene}, HP {s.Hp} of {s.MaxHp}, at {(s.Mover == null ? "no place" : s.Mover.Now().ToString())}")
                    + (bot.Error == null ? "" : ", error " + bot.Error.GetType().Name + ": " + bot.Error.Message);
            }
            int Look()
            {
                lock (World.Sync) foreach (BotHandle b in runner.Bots) if (Of(b) is { InWorld: true } s && s.Scene == suburb) arrived.TryAdd(b.Name, (GameClock.UtcNow - opened).TotalSeconds);
                return There();
            }
            while (Look() < count && GameClock.UtcNow < deadline) await GameClock.Delay(500);
            int there = Look();
            string missing;
            lock (World.Sync) missing = string.Join("; ", runner.Bots.Where(b => !(Of(b) is { InWorld: true } s && s.Scene == suburb)).Select(Whereabouts));
            Assert.True(there == count, $"{there} of {count} bots in {suburb} after {(GameClock.UtcNow - opened).TotalSeconds:F0} s; missing: {missing}");
            await GameClock.Delay(10000);
            long Learnt(ClientSession s) => Enumerable.Range(1, Math.Max(0, s.SkillLevel("SKILL_SWORD") - 1)).Sum(l => (long)data.Rules.Skills.ExperienceToNext(l)) + s.Character.SkillExperience.GetValueOrDefault("SKILL_SWORD");
            (long Xp, long Coins, int Kills) Sum()
            {
                lock (World.Sync) return (runner.Bots.Sum(b => Learnt(Of(b)!)), runner.Bots.Sum(b => (long)Of(b)!.Money), stand.Sum(m => World.Monster(m).Deaths));
            }
            var before = Sum();
            TimeSpan cpu = Process.GetCurrentProcess().TotalProcessorTime;
            DateTime begun = GameClock.UtcNow, last = begun;
            var together = new Dictionary<(int, int), double>();
            void End((int, int) pair)
            {
                if (together.Remove(pair, out double held) && held >= 5) { f.Knots++; f.Longest = Math.Max(f.Longest, held); }
            }
            while ((GameClock.UtcNow - begun).TotalSeconds < seconds)
            {
                await GameClock.Delay(1000);
                DateTime now = GameClock.UtcNow;
                double passed = (now - last).TotalSeconds;
                last = now;
                var at = new (float X, float Z, int Target, bool Here)[count];
                lock (World.Sync)
                {
                    each?.Invoke();
                    for (int i = 0; i < count; i++)
                        if (Of(runner.Bots[i]) is { InWorld: true, Mover: not null, Hp: > 0 } s && s.Scene == suburb)
                        {
                            (float x, float z) = s.Mover.Now();
                            int target = runner.Bots[i].Context!.Memory.TryGetValue("engaged-monster", out object? id) && id is int engaged ? engaged : 0;
                            at[i] = (x, z, target, true);
                        }
                }
                float Apart(int i, int j) => at[i].Here && at[j].Here ? MathF.Sqrt((at[i].X - at[j].X) * (at[i].X - at[j].X) + (at[i].Z - at[j].Z) * (at[i].Z - at[j].Z)) : float.MaxValue;
                for (int i = 0; i < count; i++)
                {
                    if (!at[i].Here) continue;
                    f.BotSeconds += passed;
                    int[] others = Enumerable.Range(0, count).Where(j => j != i).ToArray();
                    if (others.Any(j => Apart(i, j) < 1.5f)) f.Near += passed;
                    if (others.Any(j => Apart(i, j) < 0.7f))
                    {
                        f.Inside += passed;
                        int with = others.First(j => Apart(i, j) < 0.7f);
                        string doing = $"{runner.Bots[i].Context!.Stats.Behaviour}+{runner.Bots[with].Context!.Stats.Behaviour}{(at[i].Target != 0 && at[i].Target == at[with].Target ? " same target" : "")}{(runner.Bots[i].Context!.See.IsMoving ? " walking" : "")}";
                        f.InsideDoing[doing] = f.InsideDoing.GetValueOrDefault(doing) + passed;
                    }
                    if (at[i].Target != 0 && others.Any(j => at[j].Here && at[j].Target == at[i].Target)) f.SameTarget += passed;
                    foreach (int j in others.Where(j => j > i))
                        if (Apart(i, j) < 1.5f) together[(i, j)] = together.GetValueOrDefault((i, j)) + passed;
                        else End((i, j));
                }
            }
            foreach ((int, int) pair in together.Keys.ToList()) End(pair);
            double minutes = (GameClock.UtcNow - begun).TotalMinutes;
            f.Cpu = (Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalSeconds / minutes;
            var after = Sum();
            (f.Xp, f.Coins, f.Kills, f.Hours) = (after.Xp - before.Xp, after.Coins - before.Coins, after.Kills - before.Kills, f.BotSeconds / 3600);
        }
        finally
        {
            stop.Cancel();
            await running;
            lock (World.Sync) foreach (MonsterDefinition m in stand.Where(m => only != null && !only(m))) World.Monster(m).Dead = false;
        }
        output.WriteLine($"APART {(only == null ? "farming" : "one target")}, {count} bots in {suburb}, {(apart ? "now" : "before")}: {f}");
        return f;
    }

    [Client070InstallFact]
    public async Task Farming_bots_no_longer_walk_in_a_knot_and_earn_as_much()
    {
        Figures before = await Farm("knotold", apart: false, 12, 720, Large);
        // what the first dozen killed comes back first
        using (GameClock.Faster(4)) await GameClock.Delay(60000);
        Figures now = await Farm("knotnew", apart: true, 12, 720, Large);
        // on 2027-01-01 one bot alone had 352,000 XP an hour in the small suburb; a dozen there, too many for its monsters, 162,000 each,
        // 0.3 % of the time inside another
        Assert.True(now.Inside < before.Inside / 8, $"inside one another: {now.Inside:F0} of {before.Inside:F0} bot seconds left");
        Assert.True(now.SameTarget < before.SameTarget / 4, $"same target: {now.SameTarget:F0} of {before.SameTarget:F0} bot seconds left");
        Assert.True(now.Xp / now.Hours > before.Xp / before.Hours * 0.93, $"experience an hour {now.Xp / now.Hours:F0}, before {before.Xp / before.Hours:F0}");
    }

    [Client070InstallFact]
    public async Task Bots_who_fight_the_same_monster_stand_at_different_sides_of_it()
    {
        MonsterDefinition one = fixture.Server!.Context.Data.Monsters.InScene(Small).First(m => m.Level == 10 && m.Hp == 35);
        // it lasts: whole again every second
        Figures now = await Farm("knotone", apart: true, 4, 90, Small, m => m == one, () => World.Monster(one).Hp = one.Hp);
        Assert.True(now.SameTarget > now.BotSeconds / 2, "they did not fight the same one: " + now);
        Assert.True(now.Inside < now.BotSeconds * 0.05, "inside one another: " + now);
    }
}
