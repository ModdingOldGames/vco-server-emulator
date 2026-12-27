using VoyageCentury.Core.Data;
using VoyageCentury.Core.Data.Codex;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using OpenVCO.Protocol;
using OpenVCO.Client;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// People whose name the 0.70 map spells differently from the 0.70 texts stand at their pin (Generator.StoryJournal070
/// PinSpellings), "Malouda" of story 517 is Maroondah at the port, and the Pyramid and the Taj Mahal are found where they are
/// in view, out of the raiders' reach.
/// </summary>
[Collection("server")]
public sealed class NamePinTests
{
    private const int Najibu = 29209, Ohitte = 29500, Maroondah = 29202, RetiredMalouda = 29210;

    private readonly ServerFixture _fixture;

    public NamePinTests(ServerFixture fixture) => _fixture = fixture;

    private ServerContext Context => _fixture.Server!.Context;

    [Client070InstallFact]
    public void Najibu_and_Ohitte_stand_at_their_pins_in_the_suburb()
    {
        foreach ((int id, string name, float x, float z) in new[] { (Najibu, "Najibu", -235.57f, -316.43f), (Ohitte, "Ohitte", -194.38f, -339.28f) })
        {
            NpcDefinition npc = Context.Data.Npcs[id];
            Assert.Equal(name, npc.Name);
            Assert.Equal(1032999, npc.Scene);
            Assert.InRange(MathF.Abs(npc.X - x) + MathF.Abs(npc.Z - z), 0f, 1f);
            OutOfReach(npc.Scene, npc.X, npc.Z, 3f);
            // the way in from the port gate
            Assert.NotNull(MonsterGround.Of(_fixture.Server!.Settings, 1032999)!.WalkDistance(-241.91f, -320.73f, npc.X, npc.Z, 200f));
        }
    }

    // id, scene, 0.70 pin; the last number is how far he may step aside for his neighbours
    private static readonly (int Id, int Scene, float X, float Z, float Aside)[] Moved =
    [
        (29129, 1024001, 10.15f, -64.32f, 1f), // Albert, "Albertus" on the map
        (29248, 1008001, 45.31f, -59.62f, 1.5f), // Coceres
        (29503, 1012002, 12.41f, 0.97f, 1.5f), (28111, 1012002, 53.29f, -37.53f, 1.5f),
        (28153, 1012002, 116.43f, -6.31f, 1.5f), (28154, 1012002, 110.14f, -6.37f, 1.5f), (28155, 1012002, 111.13f, -19.79f, 1.5f), (28156, 1012002, 90f, -24.3f, 3f),
        (28116, 1007002, -55.33f, -48.91f, 1.5f),
        (28157, 1007002, -61.8f, -101.1f, 1.5f), (28158, 1007002, -57.47f, -98.76f, 1.5f), (28159, 1007002, -57.17f, -113.87f, 1.5f), (28160, 1007002, -64.15f, -110.73f, 1.5f),
        (28125, 1011002, -27.43f, -9.02f, 1.5f), (28124, 1505002, 35.65f, 18.2f, 3f),
    ];

    [Client070InstallFact]
    public void People_whose_pin_is_in_another_quarter_stand_there()
    {
        var wrong = new List<string>();
        foreach (var at in Moved)
        {
            NpcDefinition npc = Context.Data.Npcs[at.Id];
            float off = MathF.Sqrt((npc.X - at.X) * (npc.X - at.X) + (npc.Z - at.Z) * (npc.Z - at.Z));
            if (npc.Scene != at.Scene || off > at.Aside) wrong.Add($"{at.Id} {npc.Name}: {npc.Scene} ({npc.X}, {npc.Z}), {off:0.0} m off");
            if (Context.Data.Npcs.Values.FirstOrDefault(n => n.Id != npc.Id && n.Scene == npc.Scene && n.Hidden.Length == 0
                && MathF.Sqrt((n.X - npc.X) * (n.X - npc.X) + (n.Z - npc.Z) * (n.Z - npc.Z)) < 1.5f) is { } near) wrong.Add($"{at.Id} {npc.Name} stands in {near.Id} {near.Name}");
            if (Context.Data.Monsters.Values.Any(m => m.Scene == npc.Scene && m.Aggressive && !m.Guard)) wrong.Add($"{npc.Scene} has raiders");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Client070InstallFact]
    public void Coceres_of_Amsterdam_is_one_man_and_his_old_id_leads_to_him()
    {
        Assert.False(Context.Data.Npcs.ContainsKey(28202));
        NpcDefinition npc = Context.Data.Npcs[29248];
        Assert.Same(npc, Context.Data.FindNpc(28202));
        Assert.Contains(npc.Extra, o => o.Option == ClientSession.AuthenticateDiscoveriesOption);
        Assert.Contains(npc.Options, o => o.Action == DialogueAction.Quests);
        Assert.Equal("Authenticator", npc.Title);
        CodexBook codex = CodexBook.Wait(Context, TimeSpan.FromSeconds(60));
        Assert.Equal("29248", codex.Hit("npc", "28202")?.Id);
    }

    [Client070InstallFact]
    public async Task Running_quests_of_the_moved_people_can_be_handed_in()
    {
        QuestBook book = QuestBook.For(_fixture.Server!.Settings);
        using var client = new GameClient(new GameClientOptions { ListPort = _fixture.Server!.ListPort, Account = "namepins2", Password = "pw" });
        await client.JoinAsync("Namepinstwo");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        lock (Context.World.Sync)
        {
            ClientSession s = Context.World.FindPlayer("Namepinstwo")!;
            Research070Helpers.SetVocation(Context, s, 95);
            s.SetMoney(50_000);
            var open = new List<string>();
            // one or more running quests for each of them, as a save from before the change holds them: the id and the count
            foreach (int id in new[] { 5160250, 5450750, 126, 135, 201, 208, 213, 220, 222, 229, 233, 236, 990501, 127, 121, 136 })
            {
                QuestDefinition quest = book.Find(id)!;
                s.Character.Quests.Clear();
                s.Character.Quests.Add(new QuestProgress { Id = id, Count = quest.Kind == QuestKind.Kill ? quest.Count : 0,
                    Delivered = s.CarryingQuest(quest) ? quest.Count : 0, Terms = QuestProgress.CurrentTerms });
                if (quest.Kind == QuestKind.Bring && !s.CarryingQuest(quest))
                    foreach ((string item, int amount) in quest.Requires.Count > 0 ? quest.Requires.Select(r => (r.Name, r.Amount)) : [(quest.Item, quest.Count)])
                        s.GiveItem(item, amount);
                s.OnNpcTalked(quest.ReturnTo);
                if (!s.QuestCompleted(id)) open.Add($"{id} {quest.Kind} at {quest.ReturnTo}");
            }
            // the Alliance's contact in Seville
            s.Character.Quests.Clear();
            var alliance = new QuestProgress { Id = 950901, Terms = QuestProgress.CurrentTerms };
            s.Character.Quests.Add(alliance);
            s.OnNpcTalked(29503);
            if (alliance.AllianceStep != 1) open.Add("950901 Tomeu");
            Assert.True(open.Count == 0, string.Join("\n", open));
        }
    }

    [Client070InstallFact]
    public void Landmarks_are_found_in_front_of_their_buildings()
    {
        Landmark(5000903, 1032999, 1286.45f, 1199f, 60f); // the Pyramid's gate
        Landmark(5000911, 1048999, -316.49f, -194.99f, 150f); // the Taj Mahal's
    }

    private void Landmark(int id, int scene, float gateX, float gateZ, float within)
    {
        DiscoveryDefinition site = DiscoveryBook.For(_fixture.Server!.Settings).ById[id];
        Assert.Equal(scene, site.Scene);
        Assert.InRange(MathF.Sqrt((site.X - gateX) * (site.X - gateX) + (site.Z - gateZ) * (site.Z - gateZ)), 10f, within);
        // the sighting itself reaches 6 m
        OutOfReach(scene, site.X, site.Z, 6f);
        Assert.True(MonsterGround.Of(_fixture.Server!.Settings, scene)!.Reachable(site.X, site.Z));
    }

    private void OutOfReach(int scene, float x, float z, float margin)
    {
        CombatRuleSet rules = Context.Data.Rules.Combat;
        foreach (MonsterDefinition m in Context.Data.Monsters.Values.Where(m => m.Scene == scene && m.Aggressive && !m.Guard))
            Assert.True(MathF.Sqrt((m.X - x) * (m.X - x) + (m.Z - z) * (m.Z - z)) >= rules.RoamOf(m) + rules.AggroRadius + margin, $"{m.Name} ({m.X}, {m.Z}) reaches ({x}, {z})");
    }

    [Client070InstallFact]
    public async Task A_running_story_517_goes_on_with_Maroondah()
    {
        QuestBook book = QuestBook.For(_fixture.Server!.Settings);
        Assert.False(Context.Data.Npcs.ContainsKey(RetiredMalouda));
        Assert.Equal(1032002, Context.Data.Npcs[Maroondah].Scene);
        using var client = new GameClient(new GameClientOptions { ListPort = _fixture.Server!.ListPort, Account = "namepins", Password = "pw" });
        await client.JoinAsync("Namepins");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        lock (Context.World.Sync)
        {
            ClientSession s = Context.World.FindPlayer("Namepins")!;
            Research070Helpers.SetVocation(Context, s, 20);
            s.SetMoney(5_000);
            // a save from before the change holds only the step's id
            s.Character.Quests.Add(new QuestProgress { Id = 517, Terms = QuestProgress.CurrentTerms });
            s.OnNpcTalked(Maroondah);
            Assert.True(s.QuestCompleted(517));
            QuestDefinition second = book.Find(5170200)!;
            Assert.Equal(Maroondah, second.Giver);
            if (!s.QuestActive(second.Id)) s.AcceptQuest(second.Giver, second);
            s.OnNpcTalked(second.ReturnTo);
            Assert.True(s.QuestCompleted(second.Id));
            QuestDefinition third = book.Find(5170250)!;
            if (!s.QuestActive(third.Id)) s.AcceptQuest(third.Giver, third);
            s.OnNpcTalked(Najibu);
            Assert.True(s.QuestCompleted(third.Id));
        }
    }
}
