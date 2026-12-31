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
/// A lone captain in the dungeons: how many come at him at one time, and whether he lives. Monsters and places come from
/// the data. The careful captain: of the floor's middle level, sword, gear five levels below his own, the usual potions, no area stunt; walks at
/// 4 m/s from the entrance to five far places, stops as soon as one is after him, fights them one by one, and goes on only when none is after him
/// and he has rested 30 s to full health. The running one never stops; he is printed and decides nothing.
/// How many come at once is only written down: there is no limit (owner 2026-12-30). Strong ones (bosses, guards, those who keep their post) are
/// counted apart. No variables are read.
/// </summary>
[Collection("server")]
public sealed class LoneWalkTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private const int Rounds = 10, RestSeconds = 30;

    private World World => fixture.Server!.Context.World;
    private GameData Data => fixture.Server!.Context.Data;

    /// <summary>Taj Mahal, Mallorca Caves, Crete Maze 1-3, Madagascar Cave, Goree Island Dungeon, Sicily Caves.</summary>
    [Client070InstallFact]
    public Task How_many_come_at_a_captain_alone() => AllAsync([1048020, 1508018, 1505005, 1505006, 1505007, 1503018, 1038020, 1508008, 1508001, 1505999]);

    private async Task AllAsync(int[] scenes)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (int scene in scenes)
            await OneAsync(scene);
        output.WriteLine($"{scenes.Length} floors in {clock.Elapsed.TotalSeconds:F0} s");
    }

    private async Task OneAsync(int scene)
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "alone" + scene, Password = "secret" });
        await client.JoinAsync("alone" + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(15)), "not in the world");
        ClientSession s;
        lock (World.Sync)
        {
            s = World.Sessions.Last(x => x.InWorld && x.Name.Equals("alone" + scene, StringComparison.OrdinalIgnoreCase));
            s.Travel(scene);
        }
        Assert.True(await client.PumpUntilAsync(() => { lock (World.Sync) return s.InWorld && s.Scene == scene && client.World.SceneId == scene; }, TimeSpan.FromSeconds(20)), "not on the floor");
        lock (World.Sync)
        {
            List<MonsterDefinition> floor = Data.Monsters.InScene(scene).Where(m => m.SummonedBy.Length == 0).ToList();
            List<int> levels = floor.Select(m => m.Level).Order().ToList();
            int level = Math.Clamp(levels[levels.Count / 2], 11, 120);
            HashSet<int> ordinary = floor.Where(Ordinary).Select(m => m.Id).ToHashSet();
            InstanceBalanceTests.EquipFighter(s, 0, "SKILL_SWORD", level, level - 5);
            SimFighter one = Research070Helpers.Fighter(fixture.Server!.Context, s, "melee");
            Dictionary<string, int> takes = floor.DistinctBy(m => m.Name).ToDictionary(m => m.Name, m => Math.Max(1, (int)Enumerable.Range(1, 8).Average(seed =>
                Harmless(m, () => new BossFightSim(Data.Rules.Combat, Data.Rules.Character, seed).Run(m, null, [], [one.Fresh("fighter")], 3600).Seconds))));
            (float X, float Z) entrance = s.Mover!.Now();
            NavGrid grid = ((SpawnGround)typeof(World).GetMethod("GroundOf", Hidden)!.Invoke(World, [scene, s.Copy])!).Grid;
            List<List<(float X, float Z)>> ways = Ways(grid, entrance, floor);
            Assert.True(ways.Count >= 1, $"{scene}: no way from the entrance");
            Assert.True(floor.Count > 0, $"{scene}: no monsters on this floor");
            try
            {
                {
                    List<int> each = [], strong = [], running = [];
                    int killed = 0, fell = 0, seconds = 0;
                    for (int round = 0; round < Rounds; round++)
                    {
                        Walk walk = Go(s, floor, ordinary, takes, ways[round % ways.Count], one, stops: true);
                        running.Add(Go(s, floor, ordinary, takes, ways[round % ways.Count], one, stops: false).Most);
                        each.Add(walk.Most);
                        strong.Add(walk.Strong);
                        killed += walk.Killed;
                        fell += walk.Fell;
                        seconds += walk.Seconds;
                    }
                    output.WriteLine($"{scene}, captain {level}, {floor.Count(Ordinary)} ordinary monsters: careful: at most at once {string.Join(" ", each)}, strong ones {string.Join(" ", strong)}; {killed} killed, fell {fell} times; running on: {string.Join(" ", running)}; {seconds / 60} min on {Rounds} ways of {ways.Min(w => w.Count) * 4} to {ways.Max(w => w.Count) * 4} m");
                    Assert.True(killed + fell > 0, $"{scene}: not one fight, nothing measured");
                }
            }
            finally
            {
                Fresh(s, floor);
            }
        }
    }

    /// <summary>The time a kill takes, also of one that would kill him first: it does not strike meanwhile.</summary>
    private static int Harmless(MonsterDefinition monster, Func<int> seconds)
    {
        int attack = monster.Attack;
        monster.Attack = 0;
        try { return seconds(); }
        finally { monster.Attack = attack; }
    }

    /// <summary>Not the strong ones: they are counted apart.</summary>
    private static readonly HashSet<string> Strong = new(StringComparer.OrdinalIgnoreCase) { "Phantom Lord", "Giant Lizard", "Skeleton Swordsman", "Black Spider", "Skeletal Knight", "Minotaur", "Caveman Sorcerer", "Caveman Chieftain", "Wardenry", "Gobbling Frog", "Mutant Frog", "Queen Bee", "Pirate King" };

    private static bool Ordinary(MonsterDefinition m)
        => m is { Guard: false, Bounty: null, RoomEnemy: null, OnlyCopy: 0 } && m.Boss.Length == 0 && m.SummonedBy.Length == 0 && !Strong.Contains(m.Name);

    private sealed record Walk(int Most, int Strong, int Killed, int Fell, int Seconds);

    /// <summary>One way, step by step at a player's 4 m/s. The blows are the server's own; his health is kept here, so that a fall ends the fight and not the walk.</summary>
    private Walk Go(ClientSession s, List<MonsterDefinition> floor, HashSet<int> ordinary, Dictionary<string, int> takes, List<(float X, float Z)> way, SimFighter one, bool stops)
    {
        Fresh(s, floor);
        s.TeleportTo(way[0].X, way[0].Z);
        int most = 0, strong = 0, killed = 0, fell = 0, seconds = 0, health = s.MaxHp, pool = 0, struck = 0;
        long instantAt = 0, lastingAt = 0;
        SimPotion? instant = one.Potions.Where(p => p.Instant && p.Heal > 0).MaxBy(p => p.Heal), lasting = one.Potions.Where(p => !p.Instant && p.Heal > 0).MaxBy(p => p.Heal);

        List<(MonsterDefinition Monster, MonsterState State)> After() => floor.Select(m => (m, World.Monster(m, s.Copy))).Where(p => !p.Item2.Dead && p.Item2.Target == s).ToList();
        float From(MonsterState m) => Far((m.X, m.Z), s.Mover!.Now());
        void Second()
        {
            s.SetHp(s.MaxHp);
            GameClock.Advance(TimeSpan.FromSeconds(1));
            typeof(World).GetMethod("TickMonsters", Hidden)!.Invoke(World, null);
            typeof(World).GetMethod("RememberLooks", Hidden)!.Invoke(World, null);
            seconds++;
            health -= s.MaxHp - Math.Max(0, s.Hp);
            var after = After();
            most = Math.Max(most, after.Count(p => ordinary.Contains(p.Monster.Id)));
            strong = Math.Max(strong, after.Count(p => !ordinary.Contains(p.Monster.Id)));
            // he drinks as in the fight simulation: a lasting potion below 80 %, an instant one below 40 %
            long now = GameClock.TickCount64;
            if (instant != null && health < s.MaxHp * 0.4 && now >= instantAt) { health += instant.Heal; instantAt = now + Math.Max(1000, instant.CoolMilliseconds); }
            if (lasting != null && pool <= 0 && health < s.MaxHp * 0.8 && now >= lastingAt) { pool = lasting.Heal; lastingAt = now + Math.Max(1000, lasting.CoolMilliseconds); }
            int pulse = Math.Min(pool, one.PotionPulse);
            pool -= pulse;
            health = Math.Min(s.MaxHp, health + pulse);
        }

        foreach ((float x, float z) in way)
        {
            s.TeleportTo(x, z);
            Second();
            bool fought = false;
            for (int quiet = 0; stops && seconds < 40000;)
            {
                var after = After();
                if (after.Count == 0)
                {
                    if (!fought || quiet++ >= RestSeconds) break;
                    Second();
                    continue;
                }
                (fought, quiet) = (true, 0);
                var foe = after.MinBy(p => From(p.State));
                if (From(foe.State) <= 4f && ++struck >= takes[foe.Monster.Name])
                {
                    (foe.State.Dead, foe.State.Target, struck) = (true, null, 0);
                    killed++;
                }
                Second();
                if (health > 0) continue;
                // he fell: those who had him are done with, he goes on from here in full health
                fell++;
                foreach (var p in After()) (p.State.Dead, p.State.Target) = (true, null);
                (health, pool, struck) = (s.MaxHp, 0, 0);
            }
            if (fought) (health, pool) = (s.MaxHp, 0);
        }
        return new Walk(most, strong, killed, fell, seconds);
    }

    /// <summary>Ways from the entrance in steps of 4 m to five monsters' places, each the farthest from those before.</summary>
    private static List<List<(float X, float Z)>> Ways(NavGrid grid, (float X, float Z) entrance, List<MonsterDefinition> floor)
    {
        var ways = new List<List<(float X, float Z)>>();
        List<(float X, float Z)> ends = [entrance], left = floor.Select(m => (m.X, m.Z)).ToList();
        while (ways.Count < 5 && left.Count > 0)
        {
            (float X, float Z) end = left.MaxBy(p => ends.Min(e => Far(e, p)));
            left.Remove(end);
            if (grid.FindPath(entrance.X, entrance.Z, end.X, end.Z) is not { } corners) continue;
            ends.Add(end);
            List<(float X, float Z)> way = [entrance];
            foreach ((float X, float Z) corner in corners)
                for (float d = Far(way[^1], corner); d > 0.01f; d = Far(way[^1], corner))
                    way.Add(d <= 4f ? corner : (way[^1].X + (corner.X - way[^1].X) * 4f / d, way[^1].Z + (corner.Z - way[^1].Z) * 4f / d));
            ways.Add(way);
        }
        return ways;
    }

    private void Fresh(ClientSession s, List<MonsterDefinition> floor)
    {
        foreach (MonsterDefinition m in floor)
        {
            MonsterState state = World.Monster(m, s.Copy);
            (state.Target, state.Pursuing, state.WalkingUntil, state.X, state.Z, state.Hp, state.Dead) = (null, false, 0, m.X, m.Z, m.Hp, false);
            typeof(MonsterState).GetProperty("Way")?.SetValue(state, null); // the way of a monster that follows, where there is one
        }
    }

    private static float Far((float X, float Z) a, (float X, float Z) b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
}
