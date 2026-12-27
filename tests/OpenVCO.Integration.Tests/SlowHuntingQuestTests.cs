using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The three hunting quests that took hours of waiting (owner's decision 2026-12-26; ContentGen Generator.QuestMonsters070):
/// 63501 "Mummy", 60701 "Anubis" and 122 "Costume Day".</summary>
[Collection("server")]
public sealed class SlowHuntingQuestTests
{
    private const string Head = "IDName00000984";
    private readonly ServerFixture _fixture;

    public SlowHuntingQuestTests(ServerFixture fixture) => _fixture = fixture;

    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private ServerContext Context => _fixture.Server!.Context;
    private World World => Context.World;
    private QuestBook Book => QuestBook.For(_fixture.Server!.Settings);
    private List<MonsterDefinition> Stand(int scene, string name) => Context.Data.Monsters.InScene(scene).Where(m => m.Name == name).ToList();

    [Client070InstallFact]
    public void Ordinary_stinky_mummies_stand_on_the_top_level_and_the_rare_one_stays()
    {
        List<MonsterDefinition> plain = Stand(1032022, "Stinky Mummy");
        MonsterDefinition dry = Stand(1032022, "Dry Mummy")[0];
        Assert.Equal(7, plain.Count);
        Assert.Equal(4, plain.Count(m => m.Z > 40));   // BBO's two spots
        Assert.Equal(3, plain.Count(m => m.Z is > -50 and < -20));
        Assert.All(plain, m => Assert.Equal((dry.Hp, dry.KillExp, dry.Gold, dry.GoldMax, dry.RespawnSeconds, 0), (m.Hp, m.KillExp, m.Gold, m.GoldMax, m.RespawnSeconds, m.RespawnLimit)));
        LootDrop only = Assert.Single(GameplayData.For(Context.Settings).LootFor(plain[0]));
        Assert.Equal(("IDName00000983", 60), (only.Item, only.ChancePercent));

        MonsterDefinition rare = Assert.Single(Stand(1032021, "Stinky Mummy"));
        Assert.Equal((1035, 14210, 3600, 3), (rare.Hp, rare.KillExp, rare.RespawnSeconds, rare.RespawnLimit));
        Assert.Equal(4, GameplayData.For(Context.Settings).LootFor(rare).Count);
    }

    [Client070InstallFact]
    public void Either_stinky_mummy_counts_and_the_quest_still_asks_for_five()
    {
        QuestItem stinky = Book.Find(63501)!.Targets.Single(t => t.Name == "Stinky Mummy");
        Assert.Equal(5, stinky.Amount);
        Assert.All(Stand(1032021, "Stinky Mummy").Concat(Stand(1032022, "Stinky Mummy")), m => Assert.True(QuestNames.Matches(stinky.Name, m.Name)));
    }

    [Client070InstallFact]
    public void Several_poison_dart_goblins_stand_together_and_pay_like_dart_goblins()
    {
        List<MonsterDefinition> all = Stand(1047999, "Poison Dart Goblin");
        MonsterDefinition strong = all.MaxBy(m => m.Hp)!, dart = Stand(1047999, "Dart Goblin")[0];
        Assert.Equal((9405, 76065, 1200), (strong.Hp, strong.KillExp, strong.RespawnSeconds));
        List<MonsterDefinition> plain = all.Where(m => m != strong).ToList();
        Assert.Equal(4, plain.Count);
        Assert.All(plain, m =>
        {
            Assert.Equal((dart.Hp, dart.KillExp, dart.Gold, dart.GoldMax, dart.RespawnSeconds), (m.Hp, m.KillExp, m.Gold, m.GoldMax, m.RespawnSeconds));
            Assert.Empty(GameplayData.For(Context.Settings).LootFor(m));
            Assert.Equal(strong.PoisonLevel, m.PoisonLevel);
            Assert.InRange(MathF.Sqrt((m.X - strong.X) * (m.X - strong.X) + (m.Z - strong.Z) * (m.Z - strong.Z)), 8f, 50f);
        });
    }

    [Client070InstallFact]
    public async Task The_head_of_anubis_is_sure_for_who_still_needs_it_only()
    {
        QuestDefinition quest = Book.Find(60701)!;
        MonsterDefinition anubis = Assert.Single(Stand(1032022, "Anubis"));
        Assert.Equal((3600, 3), (anubis.RespawnSeconds, anubis.RespawnLimit));
        Assert.Equal(30, GameplayData.For(Context.Settings).LootFor(anubis).Single(d => d.Item == Head).ChancePercent);
        (GameClient client, ClientSession s) = await JoinAsync("anubishead");
        using GameClient _ = client;
        lock (Context.World.Sync)
        {
            for (int i = 0; i < 30; i++) s.OnMonsterKilled(anubis.Id);
            Assert.Equal(0, s.Owned(Head));            // no task: only his own spoils (30 %)
            s.StartQuest(quest);
            s.OnMonsterKilled(Stand(1032022, "Dry Mummy")[0].Id);
            Assert.Equal(0, s.Owned(Head));            // nobody else carries it
            for (int i = 0; i < 40; i++) Assert.DoesNotContain(s.RollLoot(anubis), l => l.Item == Head); // it comes with the task, not twice
            s.OnMonsterKilled(anubis.Id);
            Assert.Equal(1, s.Owned(Head));
            Assert.Equal(1, s.Character.Quests.First(p => p.Id == quest.Id).Count);
            s.OnMonsterKilled(anubis.Id);
            Assert.Equal(1, s.Owned(Head));            // one is enough
            Assert.Contains(Enumerable.Range(0, 200).SelectMany(_ => s.RollLoot(anubis)), l => l.Item == Head); // the usual 30 % again
            s.OnNpcTalked(quest.ReturnTo);
            Assert.True(s.QuestCompleted(quest.Id));
        }
    }

    private async Task<(GameClient Client, ClientSession Session)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        ClientSession? session = null;
        Assert.True(await client.PumpUntilAsync(() =>
        {
            lock (World.Sync) session = World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
            return session != null;
        }, Wait), "no session");
        return (client, session!);
    }
}
