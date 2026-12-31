using System.Diagnostics;
using System.Reflection;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Enemies of an expedition who fight one captain stand beside each other, not in each other (World.OwnGround).</summary>
public sealed partial class OverlandTests
{
    private const int Man = 3205066;

    [ClientInstallFact]
    public async Task Enemies_of_an_expedition_do_not_stand_in_each_other()
    {
        await using EmbeddedServer server = await StartAsync(TestFolders.New("overland"));
        using Player p = await JoinAsync(server, "overlandcrowd");
        await Begin(p, 5, "fight1");
        World world = server.Context.World;
        MethodInfo tick = typeof(World).GetMethod("TickMonsters", BindingFlags.Instance | BindingFlags.NonPublic)!;
        float melee = server.Context.Data.Rules.Combat.MeleeReach;
        int id = 899_600_000;
        var cost = new List<double>();

        // what each of them has done after so many seconds; the captain runs that far a second to +z
        List<(float X, float Z, int Struck)> Fight((float X, float Z) captain, (float X, float Z)[] from, int[] models, int seconds, float runs = 0, float apart = 0) => p.On(() =>
        {
            ClientSession s = p.Session;
            var foes = new List<(MonsterDefinition Who, MonsterState State)>();
            var struck = new int[from.Length];
            for (int i = 0; i < from.Length; i++)
            {
                var foe = new MonsterDefinition { Id = ++id, Scene = s.Scene, OnlyCopy = s.Copy, Model = models[i % models.Length], Name = "Foe", Level = 1, Hp = 1000, Attack = 0, X = from[i].X, Z = from[i].Z };
                server.Context.Data.Monsters[foe.Id] = foe;
                foes.Add((foe, world.Monster(foe, s.Copy)));
            }
            try
            {
                for (int second = 0; second < seconds; second++)
                {
                    s.TeleportTo(captain.X, captain.Z + second * runs);
                    s.SetHp(s.MaxHp);
                    foreach ((_, MonsterState state) in foes) (state.WalkingUntil, state.Target, state.NextAttackAt) = (0, s, 0);
                    long began = Stopwatch.GetTimestamp();
                    tick.Invoke(world, null);
                    cost.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
                    for (int i = 0; i < foes.Count; i++) if (struck[i] == 0 && foes[i].State.NextAttackAt > 0) struck[i] = second + 1;
                    if (apart > 0 && second >= 2) Apart(foes.Select(f => (f.State.X, f.State.Z, 0)), apart, $"second {second}");
                }
                return foes.Select((f, i) => (f.State.X, f.State.Z, struck[i])).ToList();
            }
            finally
            {
                foreach ((MonsterDefinition who, _) in foes)
                {
                    world.ForgetMonster(who.Id);
                    server.Context.Data.Monsters.Remove(who.Id);
                }
            }
        });

        static void Apart(IEnumerable<(float X, float Z, int Struck)> all, float least, string where)
        {
            var at = all.ToList();
            for (int i = 0; i < at.Count; i++)
                for (int j = 0; j < i; j++)
                {
                    float off = MathF.Sqrt((at[i].X - at[j].X) * (at[i].X - at[j].X) + (at[i].Z - at[j].Z) * (at[i].Z - at[j].Z));
                    Assert.True(off >= least, $"{where}: {j} and {i} stand {off:0.00} m apart; {string.Join(" ", at)}");
                }
        }

        // they come in a heap, from one side
        (float X, float Z)[] heap = [(0, -9), (0.4f, -9.3f), (-0.3f, -9.8f), (0.2f, -10.4f)];
        foreach ((string where, float x, float z, int[] models) in new[]
        {
            ("open ground", 0f, 0f, new[] { Man }), ("a wall behind him", 0f, 19.4f, [Man]), ("a corner", 19.4f, 19.4f, [Man]), ("a wall on the way", 0f, -19.4f, [Man]),
            ("a bull among men", 0f, 0f, [4998196, Man, Man, Man]),
        })
        {
            (float X, float Z)[] from = [.. heap.Select(h => (Math.Clamp(x + h.X, -19.5f, 19.5f), z < -10 ? z - h.Z : z + h.Z))];
            List<(float X, float Z, int Struck)> stand = Fight((x, z), from, models, 6);
            Apart(stand, 0.6f, where);
            Assert.All(stand, f => Assert.True(MathF.Sqrt((f.X - x) * (f.X - x) + (f.Z - z) * (f.Z - z)) <= melee, $"{where}: out of reach at {f}"));
            Assert.All(stand, f => Assert.True(Math.Abs(f.X) <= 20 && Math.Abs(f.Z) <= 20, $"{where}: {f} is off the ground"));
            // nobody strikes later than if he had come alone
            for (int i = 0; i < from.Length; i++)
                Assert.Equal(Fight((x, z), [from[i]], [models[i % models.Length]], 6)[0].Struck, stand[i].Struck);
        }

        // one who runs has them behind him side by side
        Fight((0, -8), [.. heap.Select(h => (h.X, h.Z - 3))], [Man], 6, runs: 3, apart: 0.6f);
        // two dozen find room or stand as before; nobody is lost
        Assert.All(Fight((0, 0), [.. Enumerable.Range(0, 24).Select(i => (-3f + i % 6, -8f - i / 6))], [Man], 8), f => Assert.True(f.Struck > 0));

        // OPENVCO_CROWD_COST=file writes what a tick of the world costs with them
        if (Environment.GetEnvironmentVariable("OPENVCO_CROWD_COST") is { Length: > 0 } file)
            File.WriteAllText(file, FormattableString.Invariant($"ticks {cost.Count}, middle {cost.Order().ElementAt(cost.Count / 2):0.000} ms, worst {cost.Max():0.000} ms, last (24 enemies) {string.Join(" ", cost.TakeLast(8).Select(c => c.ToString("0.000")))}"));
    }
}
