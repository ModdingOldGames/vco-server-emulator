using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Swift Stride (ours; ClientSession.SwiftStride.cs, docs/design/swift-stride.md): twice the base run on land, the faster of
/// it and a speed potion, the run under way goes on at the new speed, a fight ends it and it cannot be switched on in one,
/// and the monsters' aggro look takes the stretch run since the last look.
/// </summary>
[Collection("server")]
public sealed class SwiftStrideTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private World World => fixture.Server!.Context.World;
    private GameData Data => fixture.Server!.Context.Data;

    private async Task<GameClient> Join(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.BagItems) != null, Wait));
        return client;
    }

    private ClientSession Session(GameClient c) => World.Sessions.Single(s => s.Name.Equals(c.Options.Account, StringComparison.OrdinalIgnoreCase));

    private static bool Use(ClientSession s, string item) => s.UseItem(s.Items.Single(p => p.Value.Name == item).Key);

    private static object? Private(object o, string method, params object[] args)
        => o.GetType().GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(o, args);

    [Client070InstallFact]
    public async Task It_doubles_the_run_and_a_faster_potion_does_not_add()
    {
        using var c = await Join("ssspeed");
        lock (World.Sync)
        {
            var s = Session(c);
            float plain = s.LandRunSpeed;
            Assert.False(s.SwiftStride);
            s.ToggleSwiftStride();
            Assert.True(s.SwiftStride);
            Assert.Equal(2f * plain, s.LandRunSpeed, 0.001f);
            // the strongest run potion (+1 point = +0.1 m/s) is slower than Swift Stride: no sum
            Assert.True(s.GiveItem("DJ003658", 1));
            Assert.True(Use(s, "DJ003658"));
            Assert.Equal(2f * plain, s.LandRunSpeed, 0.001f);
            s.ToggleSwiftStride(false);
            Assert.Equal(plain + 0.1f, s.LandRunSpeed, 0.005f);
        }
    }

    [Client070InstallFact]
    public async Task A_run_under_way_goes_on_at_the_new_speed()
    {
        using var c = await Join("ssleg");
        lock (World.Sync)
        {
            var s = Session(c);
            (float x, float z) = s.Mover!.Now();
            float plain = s.LandRunSpeed;
            s.MoveTo(x + 3f, z);
            Assert.Equal(plain, s.Mover!.Speed, 0.001f);
            (float ex, float ez) = s.RouteEnd;
            s.ToggleSwiftStride(true);
            Assert.Equal(2f * plain, s.Mover!.Speed, 0.001f);
            Assert.Equal((ex, ez), s.RouteEnd);
            s.ToggleSwiftStride(false);
            Assert.Equal(plain, s.Mover!.Speed, 0.001f);
        }
    }

    [Client070InstallFact]
    public async Task A_fight_ends_it_and_it_cannot_be_switched_on_in_one()
    {
        MonsterDefinition monster = Data.Monsters.Values.Where(m => m.Aggressive && m.SummonedBy.Length == 0 && m.Bounty == null && m.RoomEnemy == null
            && !Data.Scenes.IsSea(m.Scene)).OrderBy(m => m.Id).First();
        using var c = await Join("ssfight");
        c.Say("/go " + monster.Scene);
        Assert.True(await c.PumpUntilAsync(() => c.World.SceneId == monster.Scene && c.World.Self.MoveCount > 0, Wait), "did not reach the scene");
        lock (World.Sync)
        {
            var s = Session(c);
            s.TeleportTo(monster.X + 30f, monster.Z);
            s.ToggleSwiftStride(true);
            Assert.True(s.SwiftStride);
            s.StartAutoAttack(monster);
            Assert.True(s.InFight);
            Assert.False(s.SwiftStride);
            s.ToggleSwiftStride(true);
            Assert.False(s.SwiftStride);
            s.StopAutoAttack();
            MonsterState state = World.Monster(monster, s.Copy);
            if (state.Target == s) state.Target = null;
            Assert.False(s.InFight);
            s.ToggleSwiftStride(true);
            Assert.True(s.SwiftStride);
            // a monster that sets on him ends it too (World.TickMonsters calls this as it picks him)
            state.Target = s;
            Assert.True(s.InFight);
            s.SwiftStrideFightBegins();
            Assert.False(s.SwiftStride);
            state.Target = null;
        }
    }

    [Client070InstallFact]
    public async Task The_aggro_look_takes_the_stretch_run_since_the_last_look()
    {
        using var c = await Join("sslook");
        lock (World.Sync)
        {
            var s = Session(c);
            (float x, float z) = s.Mover!.Now();
            // a monster 7 m beside the middle of an 8 m stretch: 8.06 m from either end, 7 m from the stretch
            var state = new MonsterState { X = x + 4f, Z = z + 7f };
            Private(World, "RememberLooks");
            s.TeleportTo(x + 8f, z);
            var passed = ((float X, float Z, float Distance))Private(World, "Passed", state, s)!;
            Assert.Equal(7f, passed.Distance, 0.05f);
            // a jump (a teleport far off, a scene change) is no stretch run
            Private(World, "RememberLooks");
            s.TeleportTo(x + 200f, z);
            passed = ((float X, float Z, float Distance))Private(World, "Passed", state, s)!;
            Assert.True(passed.Distance > 190f);
            s.TeleportTo(x, z);
        }
    }

    [Client070InstallFact]
    public async Task It_stays_on_through_scene_changes_and_over_a_login()
    {
        MonsterDefinition elsewhere = Data.Monsters.Values.Where(m => !Data.Scenes.IsSea(m.Scene)).OrderBy(m => m.Id).First();
        int home;
        using (var c = await Join("ssstay"))
        {
            lock (World.Sync)
            {
                var s = Session(c);
                home = s.Scene;
                s.ToggleSwiftStride(true);
            }
            int target = elsewhere.Scene != home ? elsewhere.Scene : Data.Monsters.Values.First(m => !Data.Scenes.IsSea(m.Scene) && m.Scene != home).Scene;
            c.Say("/go " + target);
            Assert.True(await c.PumpUntilAsync(() => c.World.SceneId == target && c.World.Self.MoveCount > 0, Wait), "did not reach the scene");
            lock (World.Sync)
            {
                var s = Session(c);
                Assert.True(s.SwiftStride && s.SwiftStrideApplies);
                Assert.Equal(2f * fixture.Server!.Context.Settings.World.RunSpeed, s.LandRunSpeed, 0.001f);
            }
        }
        await Task.Delay(1500); // the logout saves the character
        using var again = await Join("ssstay");
        lock (World.Sync) Assert.True(Session(again).SwiftStride);
    }

    [Client070InstallFact]
    public async Task A_new_character_has_it_in_F3_of_the_land_bar_only()
    {
        using var c = await Join("ssbar");
        lock (World.Sync)
        {
            var s = Session(c);
            Assert.Equal(ClientSession.SwiftStrideFunction, s.Character.Shortcuts[ClientSession.SwiftStrideSlot].Name);
            Assert.DoesNotContain(s.Character.SeaShortcuts!.Values, e => e.Name == ClientSession.SwiftStrideFunction);
        }
    }
}
