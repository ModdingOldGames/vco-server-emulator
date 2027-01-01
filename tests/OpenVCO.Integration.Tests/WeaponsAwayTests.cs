using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Putting the weapons away with Z (docs/design/sheathing.md): what others see, what draws, what stays saved, the tool that
/// comes out for the work only, and the bots' rule.</summary>
[Collection("server")]
public sealed class WeaponsAwayTests(ServerFixture fixture)
{
    private const string Sword = "IDName00000347";   // Cutlass
    private const int InHand = 0, Away = 1, TwoHanded = 2;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private ServerContext Context => fixture.Server!.Context;

    private World World => Context.World;

    [ClientInstallFact]
    public async Task Another_player_sees_the_change_and_nothing_is_sent_without_one()
    {
        using GameClient one = await JoinAsync("awayone"), two = await JoinAsync("awaytwo");
        int id;
        lock (World.Sync)
        {
            ClientSession s = Session("awayone");
            Assert.True(s.WeaponsAway, "a new captain starts with his weapons put away");
            Hold(s, Sword);
            (float x, float z) = s.Mover!.Now();
            Session("awaytwo").TeleportTo(x + 2f, z);
            id = s.ObjectId;
        }
        Assert.True(await two.PumpUntilAsync(() => two.World.Find(id)?.Int("WeaponsAway") == Away, Wait), "not shown put away");
        one.Command("WeaponsAway 0");
        Assert.True(await two.PumpUntilAsync(() => two.World.Find(id)!.Int("WeaponsAway") == InHand, Wait), "not shown in hand");
        Assert.True(await one.PumpUntilAsync(() => one.World.Self.Int("WeaponsAway") == InHand, Wait));
        one.Command("WeaponsAway");
        Assert.True(await two.PumpUntilAsync(() => two.World.Find(id)!.Int("WeaponsAway") == Away, Wait), "the key does not switch");
        lock (World.Sync) Hold(Session("awayone"), Axe());
        Assert.True(await two.PumpUntilAsync(() => two.World.Find(id)!.Int("WeaponsAway") == Away + TwoHanded, Wait), "another weapon changed the state");
    }

    [ClientInstallFact]
    public async Task An_own_attack_draws_and_the_weapons_stay_in_hand()
    {
        using GameClient client = await JoinAsync("awayfight");
        MonsterDefinition? beast = null;
        try
        {
            lock (World.Sync)
            {
                ClientSession s = Session("awayfight");
                Hold(s, Sword);
                s.PutWeaponsAway(true);
                s.MarkInCombat(); // being hit draws nothing
                Assert.True(s.WeaponsAway);
                beast = LandSkillTests.MonsterBeside(Context, s, 899_300_001);
                s.StartAutoAttack(beast);
                Assert.False(s.WeaponsAway);
                // put away in the middle of the fight: the next blow draws again
                s.PutWeaponsAway(true);
                Assert.True(s.WeaponsAway);
                s.PlayAction(1, "(test blow)", attack: true);
                Assert.False(s.WeaponsAway);
                s.StopAutoAttack();
                s.TickSecond(0);
                Assert.False(s.WeaponsAway);
                Assert.False(s.Character.WeaponsAway);
            }
        }
        finally { lock (World.Sync) if (beast != null) Context.Data.Monsters.Remove(beast.Id); }
    }

    [ClientInstallFact]
    public async Task A_duel_starts_with_the_weapons_in_hand()
    {
        using GameClient one = await JoinAsync("awayduela"), two = await JoinAsync("awayduelb");
        lock (World.Sync)
        {
            (float x, float z) = Session("awayduela").Mover!.Now();
            Session("awayduelb").TeleportTo(x + 1f, z);
        }
        one.Command("Duel awayduelb");
        await one.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        lock (World.Sync)
        {
            ClientSession a = Session("awayduela"), b = Session("awayduelb");
            Assert.True(a.WeaponsAway && b.WeaponsAway);
            b.AnswerDuel(true);
            Assert.NotNull(a.DuelPartner);
            Assert.False(a.WeaponsAway || b.WeaponsAway);
        }
    }

    [ClientInstallFact]
    public async Task The_choice_survives_a_change_of_scene_and_a_new_login()
    {
        using (GameClient client = await JoinAsync("awaysave"))
        {
            client.Command("WeaponsAway 0");
            Assert.True(await client.PumpUntilAsync(() => On("awaysave", s => !s.WeaponsAway), Wait));
            client.Command("WeaponsAway 1");
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("WeaponsAway") == Away, Wait));
            client.Say("/go 1024999");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024999 && client.World.Self.MoveCount > 0, Wait), "not in the suburb");
            Assert.True(On("awaysave", s => s.WeaponsAway));
            client.Command("WeaponsAway 0");
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("WeaponsAway") == InHand, Wait));
        }
        DateTime until = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < until && Sessions("awaysave") > 0) await Task.Delay(100);
        using GameClient again = await JoinAsync("awaysave");
        Assert.False(On("awaysave", s => s.WeaponsAway));
    }

    /// <summary>The 0.70 client and one of ours from before the Z key never send the command: all that asks for a weapon goes on as ever.</summary>
    [ClientInstallFact]
    public async Task A_client_that_does_not_know_the_key_fights_changes_scene_and_logs_in_as_ever()
    {
        MonsterDefinition? beast = null;
        try
        {
            using (GameClient client = await JoinAsync("awayold"))
            {
                MonsterState state;
                lock (World.Sync)
                {
                    ClientSession s = Session("awayold");
                    Assert.True(s.WeaponsAway); // a new captain's choice, which this client cannot change
                    Hold(s, Sword);
                    Assert.NotEqual(3, s.Properties.Int("ActionSet", 3)); // the sword's own stance, or this client would show bare hands
                    beast = LandSkillTests.MonsterBeside(Context, s, 899_300_002);
                    beast.Dodge = 0;
                    state = World.Monster(beast, s.Copy);
                    state.Hp = 1000;
                    s.SendMonster(beast, "(test monster)");
                }
                Assert.True(await client.PumpUntilAsync(() => client.World.Find(beast.Id) != null, Wait), "the monster is not shown");
                client.Attack(beast.Id);
                Assert.True(await client.PumpUntilAsync(() => { lock (World.Sync) return state.Hp < 1000; }, Wait), "no blow lands");
                Assert.False(On("awayold", s => s.WeaponsAway));
                lock (World.Sync) Session("awayold").StopAutoAttack();
                client.Say("/go 1024999");
                Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024999 && client.World.Self.MoveCount > 0, Wait), "not in the suburb");
                Assert.False(On("awayold", s => s.WeaponsAway));
            }
            DateTime until = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < until && Sessions("awayold") > 0) await Task.Delay(100);
            using GameClient again = await JoinAsync("awayold");
            Assert.False(On("awayold", s => s.WeaponsAway));
        }
        finally { lock (World.Sync) if (beast != null) Context.Data.Monsters.Remove(beast.Id); }
    }

    [Fact]
    public void A_save_from_before_keeps_them_in_hand()
        => Assert.False(System.Text.Json.JsonSerializer.Deserialize<CharacterRecord>("{\"Name\":\"Old\"}")!.WeaponsAway);

    [ClientInstallFact]
    public async Task A_tool_comes_out_for_the_work_and_goes_back_a_few_seconds_later()
    {
        using GameClient client = await JoinAsync("awaywork");
        GatherSpot tree;
        lock (World.Sync)
        {
            ClientSession s = Session("awaywork");
            s.GrantSkill("SKILL_LUMBER", 60);
            tree = s.GatherSpots.First(p => p.Node.Scene == 1024999 && p.Node.Skill == "SKILL_LUMBER");
            Hold(s, tree.Node.Tools[0]);
            s.PutWeaponsAway(true);
        }
        client.Say("/go 1024999");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024999 && client.World.Self.MoveCount > 0, Wait), "not in the suburb");
        client.Say(FormattableString.Invariant($"/tp {tree.X + 1.5f} {tree.Z}"));
        Assert.True(await client.PumpUntilAsync(() => client.World.Find(tree.Id) != null, Wait), "the tree is not shown");
        client.Interact(tree.Id);
        Assert.True(await client.PumpUntilAsync(() => On("awaywork", s => s.Gathering && !s.WeaponsAway), Wait), "the axe stays put away");
        Assert.True(On("awaywork", s => s.Character.WeaponsAway), "work changed the choice");
        lock (World.Sync) Session("awaywork").StopAutoGather();
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        Assert.False(On("awaywork", s => s.WeaponsAway));
        Assert.True(await client.PumpUntilAsync(() => (client.World.Self.Int("WeaponsAway") & Away) != 0, TimeSpan.FromSeconds(ClientSession.WorkSeconds + 2)), "the axe stays in hand");
    }

    [ClientInstallFact]
    public async Task Bots_put_them_away_in_a_town_and_carry_them_in_hand_outside()
    {
        using GameClient client = await JoinAsync("awaybot");
        lock (World.Sync)
        {
            ClientSession s = Session("awaybot");
            Assert.True(TownLife.Settled(Context, s.Scene), "the start is no town");
            s.Character.WeaponsAway = false;
            s.IsBot = true;
            Assert.True(s.WeaponsAway);
            s.DrawWeapons();
            Assert.False(s.WeaponsAway);
        }
        client.Say("/go 1024999");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024999 && client.World.Self.MoveCount > 0, Wait), "not in the suburb");
        lock (World.Sync)
        {
            ClientSession s = Session("awaybot");
            Assert.False(TownLife.Settled(Context, s.Scene));
            Assert.False(s.WeaponsAway);
            s.IsBot = false;
        }
    }

    [ClientInstallFact]
    public async Task Another_weapon_at_sea_changes_the_stance_there_as_on_land()
    {
        using GameClient client = await JoinAsync("awaysea");
        foreach (bool sea in new[] { false, true })
        {
            if (sea) lock (World.Sync) { ClientSession s = Session("awaysea"); s.ForceLand = false; s.EnterScene(1000001); }
            Assert.True(await client.PumpUntilAsync(() => On("awaysea", s => s.AtSea) == sea, Wait));
            lock (World.Sync) Hold(Session("awaysea"), Sword);
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("ActionSet") == 4, Wait), $"sword, at sea {sea}");
            lock (World.Sync) Hold(Session("awaysea"), Axe());
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("ActionSet") == 1 && (client.World.Self.Int("WeaponsAway") & TwoHanded) != 0, Wait), $"axe, at sea {sea}");
        }
        lock (World.Sync) Session("awaysea").EnterScene(1024001);
        Assert.True(await client.PumpUntilAsync(() => !On("awaysea", s => s.AtSea) && client.World.Self.Int("ActionSet") == 1, Wait), "the axe is lost at the landfall");
    }

    private static string Axe()
        => ItemCatalog.Names.Where(n => ItemCatalog.Number(n, "Kind") == 7 && ClientSession.TwoHanded(n)).OrderBy(n => n, StringComparer.Ordinal).First();

    private static void Hold(ClientSession s, string weapon)
    {
        s.Bags.TryAdd(ViewId.Equipped, []);
        s.Bags[ViewId.Equipped].Clear();
        s.Bags[ViewId.Equipped][1] = new ItemStack { Name = weapon, Amount = 1 };
        s.RefreshAppearance();
        s.RefreshActionSet();
    }

    private T On<T>(string name, Func<ClientSession, T> ask) { lock (World.Sync) return ask(Session(name)); }

    private int Sessions(string name) { lock (World.Sync) return World.Sessions.Count(x => x.Name == name); }

    private ClientSession Session(string name) => World.Sessions.Single(x => x.Name == name);

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }
}
