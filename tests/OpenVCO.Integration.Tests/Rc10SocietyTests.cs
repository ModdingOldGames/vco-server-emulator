using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>rc10 society and work fixes: guild levels and the guild fund, the pirate forces' amity, the knowledge stunts
/// (WORK_MAKE_*) and the pet auto recovery defaults.</summary>
[Collection("server")]
public sealed class Rc10SocietyTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public Rc10SocietyTests(ServerFixture fixture) => _fixture = fixture;

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070,
        });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        Assert.True(await client.PumpUntilAsync(() => Find(account) != null, Wait), "no session");
        return client;
    }

    private ClientSession? Find(string account)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private T OnServer<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(Find(client.Options.Account)!);
    }

    [Fact]
    public async Task Guild_fund_gifts_and_commercialization_tasks_raise_the_guild_level()
    {
        string me = "Rc10Guild" + Random.Shared.Next(10000, 99999);
        using var client = await JoinAsync(me);
        GuildRules rules = Context.Data.Rules.Guild;
        OnServer(client, s =>
        {
            Guild guild = GuildDirectory.Found(Context, "Rc" + Random.Shared.Next(100000, 999999), new GuildMember { Name = s.Name, Duty = GuildDuty.Leader }, "", 0)!;
            Assert.Equal(1, guild.Level);
            s.SetMoney(200_000);
            Assert.Contains("contribution", GuildProgress.Donate(s, 100_000));
            Assert.Equal(100_000, guild.Fund);
            Assert.Equal(100_000 / rules.SilverPerContribution, guild.Member(s.Name)!.Contribution);
            Assert.Equal(100_000, s.Money);

            // a level 1 task: TaskBase - 1 Pig Iron
            int need = rules.TaskBase - 1;
            Assert.True(s.GiveItem(rules.TaskMetals[0], need));
            Assert.Contains("commercialization", GuildProgress.HandInTask(s));
            Assert.Equal(0, s.Owned(rules.TaskMetals[0]));
            Assert.Equal(1, guild.Commerce);

            GuildProgress.AddCommerce(Context, guild, rules.LevelCommerce[2]);
            Assert.Equal(2, guild.Level);
            Assert.Equal(2 * rules.MemberLimit, guild.MemberLimit);
            GuildProgress.AddCommerce(Context, guild, int.MaxValue / 2);
            Assert.Equal(GuildProgress.TopLevel(rules), guild.Level);
            return 0;
        });
    }

    [Fact]
    public void Nation_ships_credit_their_own_pirate_force()
    {
        SeaWorld sea = SeaWorld.Of(Context);
        Assert.Equal("Crete Pirates", sea.TrafficEnemyOf(new SeaNpcDefinition { Nation = "Greece" }));
        Assert.Equal(sea.TrafficRules.PirateNation, sea.TrafficEnemyOf(new SeaNpcDefinition { Nation = "Spain" }));
    }

    [Fact]
    public async Task Knowledge_stunts_open_the_top_ore_and_help_crafts()
    {
        string me = "Rc10Know" + Random.Shared.Next(10000, 99999);
        using var client = await JoinAsync(me);
        OnServer(client, s =>
        {
            s.Character.UniqueSkills.RemoveAll(e => e.Key is "US_MINING2" or "WORK_MAKE_METAL");
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_MINING2", Level = 10 });
            Assert.Equal(10, s.GatherStudyLevel("SKILL_MINING"));
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "WORK_MAKE_METAL", Level = 1 });
            Assert.Equal(11, s.GatherStudyLevel("SKILL_MINING"));
            Assert.True(s.KnowsGathering("SKILL_MINING"));
            Assert.False(s.KnowsGathering("SKILL_LUMBER"));
            return 0;
        });
    }

    [Fact]
    public async Task Capture_food_on_the_wild_fox_beside_the_tamable_ones_goes_to_a_tamable_fox()
    {
        PetCatalog pets = PetCatalog.For(_fixture.Server!.Settings);
        if (!pets.Present) return;
        string me = "Rc10Fox" + Random.Shared.Next(10000, 99999);
        using var client = await JoinAsync(me);
        client.Say("/go 1024999");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024999, Wait), "not in the Athens Suburb");
        (int wild, int tame, string bait) = OnServer(client, s =>
        {
            var tamable = pets.ByTamable.Where(p => Context.Data.Monsters.TryGetValue(p.Key, out var m) && m.Scene == 1024999).ToList();
            Assert.NotEmpty(tamable);
            var t = Context.Data.Monsters[tamable[0].Key];
            // the wild animal nearest to that tamable one (the Red Fox spawn among the tamable foxes)
            var w = Context.Data.Monsters.Values.Where(m => m.Scene == 1024999 && !pets.ByTamable.ContainsKey(m.Id))
                .MinBy(m => (m.X - t.X) * (m.X - t.X) + (m.Z - t.Z) * (m.Z - t.Z))!;
            Assert.True((w.X - t.X) * (w.X - t.X) + (w.Z - t.Z) * (w.Z - t.Z) < 9f, "no wild animal stands among the tamable ones");
            return (w.Id, t.Id, tamable[0].Value.Bait);
        });
        var wildDef = Context.Data.Monsters[wild];
        client.Say(FormattableString.Invariant($"/tp {wildDef.X} {wildDef.Z}"));
        Assert.True(await client.PumpUntilAsync(() => Math.Abs(client.World.Self.X - wildDef.X) < 2f, Wait), "teleport failed");
        OnServer(client, s =>
        {
            Assert.True(s.GiveItem(bait, 1));
            int slot = s.Items.First(p => p.Value.Name == bait).Key;
            // the animals wander (World.Wander) as long as any player is in the scene: put them where the case needs them, under
            // the world's lock, so neither an earlier test nor the clock has a say
            foreach (int id in pets.ByTamable.Keys.Append(wild))
                if (Context.Data.Monsters.TryGetValue(id, out var m) && m.Scene == 1024999) Stand(id, m.X, m.Z);
            long now = GameClock.TickCount64;

            // the wild one has wandered off from the tamable ones: its click is refused and the food kept
            Stand(wild, wildDef.X + 60f, wildDef.Z);
            Assert.False(s.UseItemOn(ViewId.BagItems, slot, wild));
            Assert.False(s.Capturing);
            Assert.Equal(1, s.Items[slot].Amount);

            // both on their way, seen side by side now but bound for different places: what the player sees counts
            Stand(wild, wildDef.X, wildDef.Z);
            foreach (int id in new[] { wild, tame })
            {
                MonsterState walking = World.Monster(Context.Data.Monsters[id]);
                walking.StartLeg(walking.X + (id == wild ? 40f : -40f), walking.Z, now, now + 600_000);
            }
            s.UseItemOn(ViewId.BagItems, slot, wild);
            Assert.True(s.Capturing, "the capture food did not reach a tamable fox on its way");
            s.InterruptCapture("test");

            // and standing
            Stand(wild, wildDef.X, wildDef.Z);
            Stand(tame, Context.Data.Monsters[tame].X, Context.Data.Monsters[tame].Z);
            Assert.True(s.GiveItem(bait, 1));
            s.UseItemOn(ViewId.BagItems, s.Items.First(p => p.Value.Name == bait).Key, wild);
            Assert.True(s.Capturing, "the capture food did not reach a tamable fox");
            s.InterruptCapture("test");
            return 0;
        });

        void Stand(int id, float x, float z)
        {
            MonsterState state = World.Monster(Context.Data.Monsters[id]);
            (state.X, state.Z, state.WalkingUntil, state.Dead, state.Target) = (x, z, 0, false, null);
        }
    }

    [Fact]
    public void New_pets_start_with_the_client_warning_lines_as_auto_recovery()
    {
        PetCatalog pets = PetCatalog.For(_fixture.Server!.Settings);
        if (!pets.Present) return;
        PetRecord pet = pets.Create(pets.Species[0]);
        Assert.Equal(pets.Rules.AutoFeedBelow, pet.AutoFeedBelow);
        Assert.Equal(pets.Rules.AutoHealthBelow, pet.AutoHealthBelow);
    }
}
