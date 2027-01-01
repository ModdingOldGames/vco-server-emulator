using OpenVCO.Bots.Autopilot;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The autopilot beside an empty circle (coordinator 2026-12-31): the monsters of the dungeons stand singly, so an autopilot with the radius
/// left at 40 m stood idle although the next one was a few steps outside. It now goes up to 60 m, never past an exit and never to one that
/// is clearly too strong; whoever set a radius himself keeps exactly it.
/// </summary>
[Collection("server")]
public sealed class FarmFurtherTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly Lazy<WorldAtlas> Atlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private World World => fixture.Server!.Context.World;

    private void Say(string line)
    {
        try { output.WriteLine($"{GameClock.Now:HH:mm:ss.f} {line}"); } catch (InvalidOperationException) { }
    }

    [Fact]
    public void A_leader_or_a_boss_is_too_strong_an_ordinary_monster_is_not()
    {
        int[] caves = [2725, 2460, 2875];
        Assert.True(FarmBehaviour.TooStrong(21380, caves, 2500), "the Caveman Chieftain");
        Assert.False(FarmBehaviour.TooStrong(2875, caves, 2500), "a Caveman Warrior");
        // ordinary monsters may have more health than the captain, a leader he outlives is prey
        Assert.False(FarmBehaviour.TooStrong(5000, [5000, 5000], 2900), "a Fury Wolf");
        Assert.False(FarmBehaviour.TooStrong(760, [190, 160, 215], 900), "a Tomb Raider Leader before a captain of 900 health");
        // nobody of its level to compare with
        Assert.True(FarmBehaviour.TooStrong(9700, [], 2700), "the Phantom Lord alone");
        Assert.False(FarmBehaviour.TooStrong(2885, [], 2700), "a Siren alone");
    }

    [Fact]
    public void The_way_stays_near_the_spot_and_clear_of_an_exit()
    {
        (float X, float Z)[] way = [(0, 0), (30, 0), (30, 50)];
        Assert.True(FarmBehaviour.StaysNear(way, (0, 0), 64));
        Assert.False(FarmBehaviour.StaysNear(way, (0, 0), 50));
        Assert.True(FarmBehaviour.Passes(way, 15, 2, 3), "an exit beside the first leg");
        Assert.True(FarmBehaviour.Passes(way, 32, 25, 3), "an exit beside the second leg");
        Assert.False(FarmBehaviour.Passes(way, 0, 50, 3), "an exit off the way");
        Assert.True(FarmBehaviour.FurtherBy < FarmBehaviour.ChaseBy);
    }

    [ClientInstallFact]
    public async Task With_nothing_in_its_circle_the_farm_takes_the_next_one_outside_only_with_the_default_radius()
    {
        using GameClient client = new(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "itfurther", Password = "secret" });
        await client.JoinAsync("itfurther");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        int scene = Atlas.Value.Monsters.Where(m => !WorldAtlas.IsSeaKind(Atlas.Value.KindOf(m.Scene)) && m.Level <= 3)
            .GroupBy(m => m.Scene).Where(g => g.Count() >= 3).OrderBy(g => g.Min(m => m.Level)).Select(g => g.Key).First();
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), "did not reach the scene");
        using PlayerAutopilot pilot = new(client, Atlas.Value, TestEnvironment.ClientPath, Say, seed: 7);
        await DriveAsync(client, pilot, () => pilot.Context.Nav.Grid != null, 5);
        OpenVCO.Formats.Navigation.NavGrid grid = pilot.Context.Nav.Grid!;
        List<AtlasLink> exits = Atlas.Value.LinksFrom(scene).Where(l => l.Radius > 0f).ToList();
        // a weak monster and a spot 46 to 54 m from it by a short way that passes no exit
        (MonsterDefinition Prey, float X, float Z) found = default;
        foreach (MonsterDefinition m in fixture.Server!.Context.Data.Monsters.InScene(scene).Where(m => m.Level <= 3 && m.SummonedBy.Length == 0).OrderBy(m => m.Id))
        {
            for (int k = 0; k < 16 && found.Prey == null; k++)
            {
                (float x, float z) = ((float)(m.X + 50 * Math.Cos(k * Math.PI / 8)), (float)(m.Z + 50 * Math.Sin(k * Math.PI / 8)));
                if (!grid.IsWalkable(x, z) || !grid.LineOfSight(x, z, m.X, m.Z)) continue;
                if (exits.Any(l => FarmBehaviour.Passes([(x, z), (m.X, m.Z)], l.X, l.Z, l.Radius + 8f))) continue;
                found = (m, x, z);
            }
            if (found.Prey != null) break;
        }
        Assert.NotNull(found.Prey);
        Say($"{found.Prey.Name} at ({found.Prey.X:F0}, {found.Prey.Z:F0}), the spot at ({found.X:F0}, {found.Z:F0}) in {scene}");
        List<MonsterDefinition> others = fixture.Server!.Context.Data.Monsters.InScene(scene).Where(m => m.Id != found.Prey.Id).ToList();
        Watch watch = new(World, fixture.Server!.Context.Data.Monsters.InScene(scene).ToList(), (found.X, found.Z), Say);
        void Stand(bool dead)
        {
            lock (World.Sync)
            {
                // the one that is left may have been killed by an earlier test as well: it stands, at its place, before the captain comes
                MonsterState prey = World.Monster(found.Prey);
                if (prey.Dead)
                {
                    World.ClearCorpse(found.Prey, 0);
                    prey.Deaths++;
                    (prey.Dead, prey.Hp, prey.X, prey.Z) = (false, found.Prey.Hp, found.Prey.X, found.Prey.Z);
                }
                foreach (MonsterDefinition m in others)
                {
                    MonsterState state = World.Monster(m);
                    // one an earlier test really killed would otherwise come back in the middle of this one
                    if (dead) { World.ClearCorpse(m, 0); state.Deaths++; }
                    state.Hp = dead ? 0 : m.Hp;
                    state.Dead = dead;
                }
            }
        }
        async Task ToHisSpotAsync()
        {
            lock (World.Sync)
            {
                ClientSession s = World.Sessions.Single(x => x.Name == "itfurther");
                s.SetHp(s.MaxHp);
                s.TeleportTo(found.X, found.Z);
            }
            Assert.True(await DriveAsync(client, pilot, () => pilot.Context.See.DistanceTo(found.X, found.Z) < 3f, 10), "not at the spot");
        }
        lock (World.Sync)
        {
            ClientSession s = World.Sessions.Single(x => x.Name == "itfurther");
            s.GainSkillExperience(s.FightingSkill(), 20000);
        }
        try
        {
        // away and back: he sees only the one that still stands
        client.Say("/go 1024001");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024001, Wait), "did not leave");
        lock (World.Sync)
            Say($"really killed before and still to return: {string.Join(", ", others.Where(m => World.Monster(m) is { Dead: true, Deaths: > 0 }).Select(m => $"{m.Name} {m.Id}").DefaultIfEmpty("none"))}");
        Stand(dead: true);
        watch.Begin();
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), "did not come back");
        pilot.Profile.Farm.LevelsAbove = 99;
        pilot.Profile.Farm.Rest = false;
        pilot.Profile.Farm.Flee = false;

        // a radius of his own: he stays, waits, and after a minute the status names the way out
        pilot.Profile.Farm.Radius = 35f;
        await ToHisSpotAsync();
        Assert.True(pilot.StartFarm(), pilot.LastEnd);
        bool hint = await DriveAsync(client, pilot, () => watch.Look() && pilot.Farm.Kills > 0 || pilot.Status.Contains("You can widen the farming radius", StringComparison.Ordinal), 90);
        Say($"radius 35: {pilot.Farm.Kills} kills, status '{pilot.Status}'");
        Assert.False(watch.AnyCameBack, "the circle did not stay empty: " + watch.Story);
        Assert.True(hint && pilot.Farm.Kills == 0, $"{pilot.Farm.Kills} kills: {pilot.Status} / {pilot.LastEnd} / {watch.Story}");
        Assert.True(pilot.Context.See.DistanceTo(found.X, found.Z) < 16f, "left his spot");
        pilot.Stop();

        // the default: the same spot, and he goes and gets it
        pilot.Profile.Farm.Radius = FarmSettings.DefaultRadius;
        await ToHisSpotAsync();
        Assert.True(pilot.StartFarm(), pilot.LastEnd);
        bool killed = await DriveAsync(client, pilot, () => watch.Look() && pilot.Farm.Kills >= 1 || pilot.Mode == AutopilotMode.Off, 120);
        Say($"radius 40: {pilot.Farm.Kills} kills, status '{pilot.Status}', end '{pilot.LastEnd}'");
        Assert.True(killed && pilot.Farm.Kills >= 1, $"no kill: {pilot.Status} / {pilot.LastEnd}");
        pilot.Stop();
        }
        finally { Stand(dead: false); }
    }

    /// <summary>Writes down which monster of the scene comes back, is hit and falls, when, and how far from the captain's spot.</summary>
    private sealed class Watch(World world, List<MonsterDefinition> monsters, (float X, float Z) spot, Action<string> say)
    {
        private readonly Dictionary<int, (bool Dead, int Hp)> _last = [];
        private readonly List<string> _lines = [];

        public string Story => _lines.Count == 0 ? "no monster came back, was hit or fell" : string.Join("; ", _lines);
        public bool AnyCameBack { get; private set; }

        public void Begin()
        {
            lock (world.Sync)
                foreach (MonsterDefinition m in monsters) _last[m.Id] = (world.Monster(m).Dead, world.Monster(m).Hp);
        }

        public bool Look()
        {
            lock (world.Sync)
                foreach (MonsterDefinition m in monsters)
                {
                    MonsterState now = world.Monster(m);
                    (bool dead, int hp) = _last[m.Id];
                    if (dead && !now.Dead) { AnyCameBack = true; Note(m, now, $"came back to life (return {now.Respawns})"); }
                    else if (!dead && !now.Dead && now.Hp < hp && hp == m.Hp) Note(m, now, "was hit first");
                    else if (!dead && now.Dead) Note(m, now, $"fell, owner {now.Owner?.Name ?? "nobody"}");
                    _last[m.Id] = (now.Dead, now.Hp);
                }
            return true;
        }

        private void Note(MonsterDefinition m, MonsterState state, string what)
        {
            (float x, float z) = state.SeenAt(GameClock.TickCount64);
            string line = $"{m.Name} {m.Id} {what} at ({x:F1}, {z:F1}), {MathF.Sqrt((x - spot.X) * (x - spot.X) + (z - spot.Z) * (z - spot.Z)):F1} m from the spot";
            _lines.Add($"{GameClock.Now:HH:mm:ss.f} {line}");
            say(line);
        }
    }

    private static async Task<bool> DriveAsync(GameClient client, PlayerAutopilot pilot, Func<bool> until, int seconds)
    {
        long deadline = GameClock.TickCount64 + seconds * 1000L;
        while (GameClock.TickCount64 < deadline)
        {
            client.Pump();
            pilot.Tick();
            if (until()) return true;
            await GameClock.Delay(100);
        }
        return until();
    }
}
