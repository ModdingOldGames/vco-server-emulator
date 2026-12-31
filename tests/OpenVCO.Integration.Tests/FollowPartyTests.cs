using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>A measurement of about 25 minutes without a pass mark: shown as skipped unless it is asked for.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class CompanionsMeasuredAttribute : FactAttribute
{
    public CompanionsMeasuredAttribute()
        => Skip = Environment.GetEnvironmentVariable("OPENVCO_COMPANIONS") != "1" ? "NOT MEASURED: runs only with OPENVCO_COMPANIONS=1" : new Client070InstallFactAttribute().Skip;
}

public sealed partial class PartySummonTests
{
    /// <summary>
    /// A captain with a Medic and a Guard, in real time with live bots (coordinator, 2026-12-30). A measurement without a pass mark, about 25
    /// minutes: it runs only with OPENVCO_COMPANIONS=1.
    /// 1. Crete Maze: he gathers about ten monsters and fights them, three rounds with the followers and three with the old rule (14 m), by turns.
    /// He is 16 levels above the floor, at which he survives it alone, and nobody is healed by the test inside a round. Printed: how often and how
    /// long a bot is left alone with a group (two or more after it, the captain farther off than 15 m), who falls, how long the fight takes.
    /// 2. The Maze's third floor, all three at the floor's level: kills a minute over four minutes, to compare with the yield table's formula.
    /// Red only when nothing was measured.
    /// </summary>
    [CompanionsMeasured]
    public async Task Two_companions_while_their_captain_gathers_ten_in_the_Crete_Maze()
    {
        const int maze = 1505005, third = 1505007, rounds = 6;
        var (server, client, leader, bots) = await InviteCrew(account: "gatherer");
        await using var lifetime = server;
        using var player = client;
        World world = server.Context.World;
        GameData data = server.Context.Data;
        FollowRules rules = data.Rules.Combat.Follow;
        HashSet<int> scenes = [.. rules.Scenes];
        ClientSession[] party = [leader, .. bots];
        int floor = maze, everAfter = 0;
        List<MonsterDefinition> all = [], crowd = [];
        (float X, float Z) entrance = default;
        NavGrid grid = null!;

        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        // the first bot is an Armed Businessman, whom the party makes its Medic, the second an Imperial Guardian
        async Task Enter(int scene, int above)
        {
            floor = scene;
            all = data.Monsters.InScene(scene).Where(m => m.SummonedBy.Length == 0).ToList();
            crowd = all.Where(m => m.Aggressive && !m.Guard && m.Boss.Length == 0).ToList();
            int level = crowd.Select(m => m.Level).Order().ElementAt(crowd.Count / 2) + above;
            Locked(server, () =>
            {
                leader.Travel(scene);
                entrance = leader.Mover!.Now();
                for (int i = 0; i < party.Length; i++)
                {
                    InstanceBalanceTests.EquipFighter(party[i], i == 1 ? 5 : i == 2 ? 2 : 0, "SKILL_SWORD", level, level - 5);
                    typeof(ClientSession).GetMethod("UpdatePartyRole", hidden)!.Invoke(party[i], null);
                    party[i].SetHp(party[i].MaxHp);
                }
                typeof(ClientSession).GetMethod("ReceiveIntoBag", hidden)!.Invoke(bots[0], ["DJ007091", data.PhotoOf("DJ007091"), 50, "(test)", null]);
                return 0;
            });
            Assert.True(await WaitAsync(() => player.World.SceneId == scene && Locked(server, () => bots.All(b => b.Scene == scene && b.Copy == leader.Copy)), PartyWait, player),
                "bots not on the floor: " + Locked(server, () => string.Join(", ", party.Select(b => $"{b.Name} {b.Scene}/{b.Copy}"))));
            grid = Locked(server, () => ((SpawnGround)typeof(World).GetMethod("GroundOf", hidden)!.Invoke(world, [scene, leader.Copy])!).Grid);
            Say($"{scene}, all three at level {level}: " + Locked(server, () => string.Join(", ", party.Select(m => $"{m.Name} {leader.Team!.Role(m)}, profession {m.Character.WorkRoute}, {m.MaxHp} HP"))));
        }

        async Task Fresh(string round)
        {
            Locked(server, () =>
            {
                foreach (ClientSession m in party.Where(m => m.Hp <= 0)) typeof(ClientSession).GetMethod("StandUp", hidden)!.Invoke(m, [m.MaxHp]);
                return 0;
            });
            if (Locked(server, () => leader.Scene) != floor)
            {
                Locked(server, () => { leader.Travel(floor); return 0; });
                await WaitAsync(() => player.World.SceneId == floor && Locked(server, () => leader.InWorld && leader.Scene == floor), PartyWait, player);
            }
            player.SayOn(ChatChannel.Team, "all summon");
            if (!await WaitAsync(() => Locked(server, () => bots.All(b => b.Hp > 0 && b.Scene == floor && b.Copy == leader.Copy)), TimeSpan.FromSeconds(40), player))
                Say($"{round}: a bot did not come back: " + Locked(server, () => string.Join(", ", bots.Select(b => $"{b.Name} {b.Scene}/{b.Copy}, HP {b.Hp}"))));
            Locked(server, () =>
            {
                leader.StopAutoAttack();
                foreach (MonsterDefinition m in all)
                {
                    // as when it comes back by itself: whole, at its spot, and shown to the clients (the bots see by theirs)
                    MonsterState state = world.Monster(m, leader.Copy);
                    foreach (ClientSession s in party.Where(s => s.Scene == floor)) s.Send(ScenePackets.RemoveObject(m.Id), "(test: a new round)");
                    state.Way = null;
                    typeof(World).GetMethod("Respawn", hidden)!.Invoke(world, [m, state, leader.Copy]);
                }
                foreach (ClientSession m in party.Where(m => m.Scene == floor)) { m.SetHp(m.MaxHp); m.TeleportTo(entrance.X, entrance.Z); }
                return 0;
            });
        }

        int n = party.Length;
        bool[] alone = [], dead = [];
        int[] times = [], falls = [], fallsAlone = [], most = [];
        double[] seconds = [], farthest = [], gone = [], lowest = [];
        int together = 0;
        DateTime last = default;
        void Begin()
        {
            (alone, dead, times, falls, fallsAlone, most) = (new bool[n], new bool[n], new int[n], new int[n], new int[n], new int[n]);
            (seconds, farthest, gone, lowest) = (new double[n], new double[n], new double[n], Enumerable.Repeat(1.0, n).ToArray());
            together = 0;
            last = GameClock.UtcNow;
        }
        int After() => all.Count(m => world.Monster(m, leader.Copy) is { Dead: false, Target: { } t } && party.Contains(t));
        void Look() => Locked(server, () =>
        {
            DateTime now = GameClock.UtcNow;
            double passed = (now - last).TotalSeconds;
            last = now;
            List<ClientSession> targets = all.Select(m => world.Monster(m, leader.Copy)).Where(s => !s.Dead && s.Target != null).Select(s => s.Target!).ToList();
            together = Math.Max(together, targets.Count);
            everAfter = Math.Max(everAfter, targets.Count);
            for (int i = 0; i < n; i++)
            {
                if (party[i].Scene != floor || party[i].Copy != leader.Copy || party[i].Mover == null || leader.Mover == null)
                {
                    gone[i] += passed;
                    alone[i] = false;
                    continue;
                }
                int after = targets.Count(t => t == party[i]);
                double away = Dist(party[i].Mover!.Now(), leader.Mover.Now());
                bool fell = party[i].Hp <= 0;
                if (fell && !dead[i]) { falls[i]++; if (alone[i]) fallsAlone[i]++; }
                dead[i] = fell;
                bool left = i > 0 && !fell && after >= 2 && away > 15;
                if (left && !alone[i]) times[i]++;
                if (left) seconds[i] += passed;
                alone[i] = left;
                most[i] = Math.Max(most[i], after);
                lowest[i] = Math.Min(lowest[i], (double)party[i].Hp / party[i].MaxHp);
                if (!fell) farthest[i] = Math.Max(farthest[i], away);
            }
            return 0;
        });
        async Task Watch(Func<bool> until, double limit)
        {
            DateTime end = GameClock.UtcNow.AddSeconds(limit);
            while (GameClock.UtcNow < end && !until())
            {
                player.Pump();
                Look();
                await Task.Delay(200);
            }
        }
        bool Up() => Locked(server, () => leader.Hp > 0 && leader.Scene == floor && leader.Mover != null);
        async Task WalkTo(float x, float z)
        {
            (float X, float Z) at = Locked(server, () => leader.Mover!.Now());
            if (grid.FindPath(at.X, at.Z, x, z) is not { } way) return;
            foreach ((float cx, float cz) in way)
            {
                if (!Up()) return;
                double length = Dist(Locked(server, () => leader.Mover!.Now()), (cx, cz));
                player.MoveTo(cx, cz);
                await Watch(() => !Up() || Dist(Locked(server, () => leader.Mover!.Now()), (cx, cz)) < 0.6f, length / 4 + 3);
            }
        }
        // the captain takes the nearest one that is after the party
        void Strike() => Locked(server, () =>
        {
            if (leader.AutoAttackTarget != 0 || leader.Hp <= 0 || leader.Mover == null) return 0;
            (float X, float Z) at = leader.Mover.Now();
            MonsterDefinition? foe = all.Where(m => world.Monster(m, leader.Copy) is { Dead: false, Target: not null }).MinBy(m => Dist((world.Monster(m, leader.Copy).X, world.Monster(m, leader.Copy).Z), at));
            if (foe != null) leader.StartAutoAttack(foe);
            return 0;
        });
        int Deaths() => Locked(server, () => all.Sum(m => world.Monster(m, leader.Copy).Deaths));

        try
        {
            await Enter(maze, 16);
            for (int round = 1; round <= rounds; round++)
            {
                bool follows = round % 2 == 1;
                string name = $"round {round}, {(follows ? "they follow" : "14 m as before")}";
                Locked(server, () => { rules.Scenes.Clear(); if (follows) rules.Scenes.UnionWith(scenes); return 0; });
                await Fresh(name);
                Begin();
                DateTime began = GameClock.UtcNow;
                var spots = crowd.ToList();
                while (Up() && Locked(server, After) < 10 && spots.Count > 0 && (GameClock.UtcNow - began).TotalSeconds < 90)
                {
                    (float X, float Z) at = Locked(server, () => leader.Mover!.Now());
                    MonsterDefinition next = spots.MinBy(m => Dist((m.X, m.Z), at))!;
                    spots.Remove(next);
                    await WalkTo(next.X, next.Z);
                    Locked(server, () => { if (leader.Hp > 0 && !world.Monster(next, leader.Copy).Dead) world.Provoke(next, leader); return 0; });
                    await Watch(() => !Up(), 1);
                }
                double gathered = (GameClock.UtcNow - began).TotalSeconds;
                int before = Deaths(), brought = Locked(server, After);
                DateTime fight = GameClock.UtcNow;
                while (Up() && Locked(server, After) > 0 && (GameClock.UtcNow - fight).TotalSeconds < 90)
                {
                    Strike();
                    await Watch(() => !Up(), 1);
                }
                Say($"{name}: gathered for {gathered:F0} s, at most {together} at once after the party, {brought} when he stopped; fight {(GameClock.UtcNow - fight).TotalSeconds:F0} s, {Deaths() - before} killed, {Locked(server, After)} left");
                for (int i = 0; i < n; i++)
                    Say($"  {(i == 0 ? "captain" : Locked(server, () => leader.Team!.Role(party[i])))}: at most {most[i]} after him, lowest health {100 * lowest[i]:F0} %, fell {falls[i]} times"
                        + (i == 0 ? "" : $" ({fallsAlone[i]} alone with a group); left alone with a group {times[i]} times, {seconds[i]:F0} s in all, at most {farthest[i]:F0} m from the captain; {gone[i]:F0} s not on the floor"));
            }

            Locked(server, () => { rules.Scenes.Clear(); rules.Scenes.UnionWith(scenes); return 0; });
            await Enter(third, 0);
            await Fresh("third floor");
            Begin();
            int start = Deaths();
            DateTime hunt = GameClock.UtcNow;
            while ((GameClock.UtcNow - hunt).TotalSeconds < 240)
            {
                if (!Up()) { await Fresh("the captain fell on the third floor"); continue; }
                if (Locked(server, After) == 0)
                {
                    // nobody after them: on to the nearest living one
                    (float X, float Z) at = Locked(server, () => leader.Mover!.Now());
                    MonsterDefinition? next = Locked(server, () => crowd.Where(m => !world.Monster(m, leader.Copy).Dead).MinBy(m => Dist((m.X, m.Z), at)));
                    if (next == null) { await Watch(() => false, 1); continue; }
                    await WalkTo(next.X, next.Z);
                    Locked(server, () => { if (leader.Hp > 0 && !world.Monster(next, leader.Copy).Dead) world.Provoke(next, leader); return 0; });
                }
                Strike();
                await Watch(() => !Up(), 1);
            }
            double minutes = (GameClock.UtcNow - hunt).TotalMinutes;
            Say($"third floor: {Deaths() - start} killed in {minutes:F1} min, {(Deaths() - start) / minutes:F1} a minute; at most {together} at once; "
                + string.Join(", ", Enumerable.Range(0, n).Select(i => $"{(i == 0 ? "captain" : Locked(server, () => leader.Team!.Role(party[i])))} fell {falls[i]} times, lowest health {100 * lowest[i]:F0} %")));
        }
        finally
        {
            Locked(server, () => { rules.Scenes.Clear(); rules.Scenes.UnionWith(scenes); return 0; });
        }
        Assert.True(everAfter > 0, "nobody came after the party: nothing measured");
    }
}
