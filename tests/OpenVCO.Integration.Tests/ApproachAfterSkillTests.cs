using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>A special skill used on the walk up to a target stops the walk for its clip; the attack then goes on, unless the player called it off.</summary>
[Collection("server")]
public sealed class ApproachAfterSkillTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const float Away = 12f;

    private World World => fixture.Server!.Context.World;

    [ClientInstallTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_walk_to_a_monster_goes_on_after_a_special_skill(bool bot)
    {
        string account = bot ? "approachbot" : "approachone";
        using GameClient client = await JoinAsync(account);
        await WithMonsterAsync(client, account, (s, beast, state) =>
        {
            s.IsBot = bot;
            CastOnTheWay(s, beast, state);
            Run(s, 15, () => state.Hp < 1000);
            Assert.True(Distance(s, state) <= s.AttackReach, $"he stands {Distance(s, state):F1} from the monster");
            Assert.True(state.Hp < 1000, "he struck no blow");
            Assert.Equal(beast.Id, s.AutoAttackTarget);
        });
    }

    [ClientInstallFact]
    public async Task He_stays_where_he_is_when_the_attack_was_called_off()
    {
        using GameClient client = await JoinAsync("approachtwo");
        await WithMonsterAsync(client, "approachtwo", (s, beast, state) =>
        {
            CastOnTheWay(s, beast, state);
            s.StopAutoAttack();
            (float x, float z) = s.Mover!.Now();
            Run(s, 5, () => false);
            Assert.Equal((x, z), s.Mover.Now());
            Assert.Equal(1000, state.Hp);
        });
    }

    [ClientInstallTheory]
    [InlineData(false)] // the skill, then the click elsewhere
    [InlineData(true)] // the click elsewhere, then the skill on that way
    public async Task After_a_click_elsewhere_he_does_not_turn_back_to_the_target(bool skillAfterwards)
    {
        string account = skillAfterwards ? "approachfour" : "approachthree";
        using GameClient client = await JoinAsync(account);
        ClientSession? walker = null;
        MonsterDefinition? prey = null;
        MonsterState? target = null;
        (float X, float Z) home = default;
        try
        {
            lock (World.Sync)
            {
                walker = SessionOf(account);
                (prey, target) = Prepare(walker);
                home = walker.Mover!.Now();
                if (skillAfterwards) Approach(walker, prey, target);
                else CastOnTheWay(walker, prey, target);
            }
            // the client's own message for a click on the ground
            client.MoveTo(home.X, home.Z);
            Assert.True(await client.PumpUntilAsync(() => { lock (World.Sync) return walker.AutoAttackTarget == 0; }, Wait), "the click did not end the attack");
            lock (World.Sync)
            {
                if (skillAfterwards) Cast(walker);
                Run(walker, 8, () => false);
                Assert.True(Distance(walker, target) > walker.AttackReach + 2f, $"he went back to {Distance(walker, target):F1} from the monster");
                Assert.Equal(1000, target.Hp);
                if (!skillAfterwards) Assert.Equal(home.X, walker.Mover!.Now().X, 0.5f);
            }
        }
        finally { lock (World.Sync) if (prey != null) fixture.Server!.Context.Data.Monsters.Remove(prey.Id); }
    }

    [ClientInstallFact]
    public async Task The_walk_to_a_player_in_a_duel_goes_on_after_a_special_skill()
    {
        using GameClient one = await JoinAsync("approachfive"), two = await JoinAsync("approachsix");
        ClientSession s = SessionOf("approachfive"), foe = SessionOf("approachsix");
        lock (World.Sync) { Ready(s); (float x, float z) = s.Mover!.Now(); foe.TeleportTo(x + 1f, z); }
        one.Command("Duel approachsix");
        await one.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        lock (World.Sync) foe.AnswerDuel(true);
        Assert.True(await one.PumpUntilAsync(() => { lock (World.Sync) return s.MayAttackPlayer(foe, out _); }, Wait), "no duel");
        lock (World.Sync)
        {
            (float x, float z) = OpenPlace(s);
            foe.TeleportTo(x, z);
            foe.SetHp(foe.MaxHp);
            int whole = foe.Hp;
            s.StartPlayerAutoAttack(foe);
            GameClock.Advance(TimeSpan.FromSeconds(1));
            s.TickAutoAttack();
            Cast(s);
            Run(s, 15, () => foe.Hp < whole);
            Assert.True(foe.Hp < whole, $"he struck no blow and stands at {s.Mover!.Now()}, the other at {foe.Mover!.Now()}");
        }
    }

    // ---- helpers -------------------------------------------------------------------------------------------------------

    private Task WithMonsterAsync(GameClient client, string account, Action<ClientSession, MonsterDefinition, MonsterState> act)
    {
        lock (World.Sync)
        {
            ClientSession s = SessionOf(account);
            (MonsterDefinition beast, MonsterState state) = Prepare(s);
            try { act(s, beast, state); }
            finally { s.StopAutoAttack(); s.IsBot = false; fixture.Server!.Context.Data.Monsters.Remove(beast.Id); }
        }
        return Task.CompletedTask;
    }

    private void Ready(ClientSession s)
    {
        Research070Helpers.SetSkill(fixture.Server!.Context, s, "SKILL_SWORD", 40);
        LandSkillTests.Arm(s, "US_SWORD3"); // Launch Stab: a stance, used at any distance
        s.SetSp(s.MaxSp);
    }

    private (MonsterDefinition, MonsterState) Prepare(ClientSession s)
    {
        Ready(s);
        MonsterDefinition beast = LandSkillTests.MonsterBeside(fixture.Server!.Context, s, 899_100_011);
        MonsterState state = World.Monster(beast, s.Copy);
        (beast.X, beast.Z) = OpenPlace(s);
        (state.X, state.Z) = (beast.X, beast.Z);
        beast.Dodge = 0;
        state.Hp = 1000;
        return (beast, state);
    }

    /// <summary>A place Away from the player with a straight free way to it; he stays where he was.</summary>
    private static (float X, float Z) OpenPlace(ClientSession s)
    {
        (float x, float z) = s.Mover!.Now();
        for (int i = 0; i < 16; i++)
        {
            float tx = x + Away * MathF.Cos(i * MathF.PI / 8), tz = z + Away * MathF.Sin(i * MathF.PI / 8);
            s.MoveTo(tx, tz);
            bool open = s.RouteLegsLeft == 0 && MathF.Abs(s.RouteEnd.X - tx) < 0.5f && MathF.Abs(s.RouteEnd.Z - tz) < 0.5f;
            s.TeleportTo(x, z);
            if (open) return (tx, tz);
        }
        throw new InvalidOperationException("no free way beside the player");
    }

    private static void Approach(ClientSession s, MonsterDefinition beast, MonsterState state)
    {
        s.StartAutoAttack(beast);
        Assert.True(s.Mover!.SecondsLeft > 0f, "he did not set out");
        GameClock.Advance(TimeSpan.FromSeconds(1));
        s.TickAutoAttack();
        Assert.True(Distance(s, state) > s.AttackReach + 2f, "he is there already");
    }

    private static void CastOnTheWay(ClientSession s, MonsterDefinition beast, MonsterState state)
    {
        Approach(s, beast, state);
        Cast(s);
        Assert.Equal(0f, s.Mover!.SecondsLeft);
    }

    private static void Cast(ClientSession s)
    {
        int sp = s.Sp;
        s.UseUniqueSkill(0);
        Assert.True(s.Sp < sp, "the skill was not used");
    }

    private static void Run(ClientSession s, int seconds, Func<bool> done)
    {
        for (int i = 0; i < seconds * 10 && !done(); i++)
        {
            GameClock.Advance(TimeSpan.FromMilliseconds(100));
            s.TickAutoAttack();
        }
    }

    private static float Distance(ClientSession s, MonsterState state)
    {
        (float x, float z) = s.Mover!.Now();
        return MathF.Sqrt((state.X - x) * (state.X - x) + (state.Z - z) * (state.Z - z));
    }

    private ClientSession SessionOf(string name) { lock (World.Sync) return World.Sessions.Single(x => x.Name == name); }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }
}
