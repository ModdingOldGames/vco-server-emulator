using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Athens Suburb, the rock just west of the door to Athens Port (Swift Stride clip, 2026-12-26): a player held back at the
/// door by the 30-second lock after an attack, then sent on to a point beyond the rock, stood at the rock's edge and could
/// not hurt a level 1 pheasant while it knocked him out.
/// </summary>
[Collection("server")]
public sealed class RockEdgeTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int Suburb = 1024999, PortDoor = 703, Pheasant = 210;

    private World World => fixture.Server!.Context.World;
    private GameData Data => fixture.Server!.Context.Data;

    private async Task<(GameClient Client, ClientSession Session)> InSuburb(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.BagItems) != null, Wait));
        client.Say("/go " + Suburb);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Suburb && client.World.Self.MoveCount > 0, Wait), "did not reach the suburb");
        ClientSession s;
        lock (World.Sync) s = World.Sessions.Single(x => x.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
        return (client, s);
    }

    private static float Distance((float X, float Z) a, (float X, float Z) b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    private void Arrive(ClientSession s)
    {
        for (int i = 0; i < 400 && Distance(s.Mover!.Now(), s.RouteEnd) > 0.05f; i++) GameClock.Advance(TimeSpan.FromMilliseconds(250));
    }

    [Client070InstallFact]
    public async Task A_door_held_shut_by_the_fight_lock_keeps_the_player_on_its_sill()
    {
        var (c, s) = await InSuburb("rockdoor");
        using (c)
        lock (World.Sync)
        {
            var door = (X: 239f, Z: -149f, Radius: 3f); // scenelinks.json 703 "To Athens Port"
            s.TeleportTo(door.X + 12f, door.Z); // outside the link's reach of a click (UseRange 6 m)
            s.MarkAttacked();
            Assert.True(s.OnLinkClicked(PortDoor));
            for (int i = 0; i < 40; i++) GameClock.Advance(TimeSpan.FromMilliseconds(250));
            Arrive(s);
            output.WriteLine($"after the walk to the door: {s.Mover!.Now()} scene {s.Scene}");
            Assert.Equal(Suburb, s.Scene);
            Assert.True(Distance(s.Mover!.Now(), (door.X, door.Z)) <= door.Radius + 0.5f, $"walked on past the door to {s.Mover!.Now()}");
        }
    }

    [Client070InstallFact]
    public async Task A_player_sent_into_the_rock_beside_the_door_can_still_strike_a_pheasant_next_to_him()
    {
        var (c, s) = await InSuburb("rockedge");
        using (c)
        lock (World.Sync)
        {
            var door = (X: 239f, Z: -149f, Radius: 3f); // scenelinks.json 703 "To Athens Port"
            s.TeleportTo(door.X, door.Z);
            // the order that put him there: a click far to the west-north-west (the port's coordinates, given in the suburb)
            s.MoveTo(40f, -12f);
            Arrive(s);
            (float px, float pz) = s.Mover!.Now();
            var grid = s.MovementGrid;
            output.WriteLine($"stopped at {px:F3},{pz:F3}, walkable {grid?.IsWalkable(px, pz)}");
            Assert.True(grid == null || grid.IsWalkable(px, pz), $"stopped on a closed cell at {px:F3},{pz:F3}");

            MonsterDefinition pheasant = Data.Monsters[Pheasant];
            MonsterState state = World.Monster(pheasant, s.Copy);
            state.Dead = false;
            state.Hp = pheasant.Hp;
            state.X = px + 2f; state.Z = pz - 1.4f; // where it stood in the clip, 2.4 m off
            s.SetHp(s.MaxHp);
            int before = state.Hp;
            s.StartAutoAttack(pheasant);
            for (int i = 0; i < 40 && state.Hp == before; i++)
            {
                GameClock.Advance(TimeSpan.FromMilliseconds(500));
                s.TickAutoAttack();
            }
            output.WriteLine($"player {s.Mover!.Now()}, pheasant {state.X:F2},{state.Z:F2} HP {state.Hp}/{before}, target {s.AutoAttackTarget}");
            Assert.True(state.Hp < before, $"20 s of swings from {s.Mover!.Now()} did not hurt the pheasant at {state.X:F2},{state.Z:F2} ({Distance(s.Mover!.Now(), (state.X, state.Z)):F2} m)");
        }
    }

    /// <summary>
    /// The cause found: Auto Navigate / Find NPC (OpenVCO.Bots Navigator, also in the client) walked out of the door and back
    /// into it every few seconds while the 30-second lock held it shut; every walk order stops the player's auto-attack
    /// (MoveHandler), so the pheasant struck on while he never struck back. The line is no refusal (Find NPC goes on after
    /// Resume and crosses once the lock is over): the Navigator waits it out on the sill.
    /// </summary>
    [Fact]
    public void The_fight_lock_line_is_waited_out_not_a_refusal()
    {
        const string line = "You are allowed to leave if you can keep 30 seconds without being attacked (10 to go).";
        Assert.False(OpenVCO.Bots.Navigation.Navigator.IsDoorRefusal(line));
        Assert.Equal(10, OpenVCO.Bots.Navigation.Navigator.FightLockSeconds(line));
        Assert.Null(OpenVCO.Bots.Navigation.Navigator.FightLockSeconds("The tavern is closed."));
    }

    /// <summary>
    /// Coordinator's decision 2026-12-26: at a door held shut by the fight lock Auto Navigate / Find NPC stands still on the sill
    /// with no new walk order (so the auto-attack goes on), asks the door again when the lock is over and passes.
    /// </summary>
    [Client070InstallFact]
    public async Task Auto_navigate_waits_at_a_door_held_by_the_fight_lock_without_walk_orders_and_passes_after_it()
    {
        var (c, s) = await InSuburb("rockwait");
        using (c)
        {
            var atlas = OpenVCO.Bots.Knowledge.WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
                OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath)));
            var see = new OpenVCO.Bots.Perception.BotPerception(c, atlas, () => GameClient.Now);
            var nav = new OpenVCO.Bots.Navigation.Navigator(c, see, TestEnvironment.ClientPath, line => output.WriteLine("nav: " + line));
            lock (World.Sync)
            {
                s.TeleportTo(239f + 12f, -149f);
                s.MarkAttacked();
            }
            await c.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
            nav.TravelTo(1024002);
            DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
            while (!nav.WaitingForFightLock && DateTime.UtcNow < deadline)
            {
                c.Pump();
                nav.Update();
                lock (World.Sync) s.MarkAttacked(); // the fight goes on while he walks up
                await Task.Delay(50);
            }
            Assert.True(nav.WaitingForFightLock, $"not waiting at the door: travel {nav.TravelStatus}, failure '{nav.LastFailure}', scene {c.World.SceneId}");

            // the lock holds: not one walk order, he stays in the suburb
            int moves = nav.MovesIssued;
            for (int i = 0; i < 30; i++)
            {
                c.Pump();
                nav.Update();
                await Task.Delay(50);
            }
            Assert.Equal(moves, nav.MovesIssued);
            Assert.True(nav.WaitingForFightLock);
            Assert.Equal(1024999, c.World.SceneId);

            // the lock is over: he asks the door again and passes
            GameClock.Advance(TimeSpan.FromSeconds(31));
            deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
            while (c.World.SceneId != 1024002 && DateTime.UtcNow < deadline)
            {
                c.Pump();
                nav.Update();
                await Task.Delay(50);
            }
            Assert.Equal(1024002, c.World.SceneId);
        }
    }
}
