using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The 2007 research import (data/game/research, docs/content-sources.md "2007 research import"): land monsters and the
/// open-world dungeon floors, dungeon entrance rules, skill and nobility formulas, alliance quests, trade-good weights.
/// </summary>
[Collection("server")]
public sealed class Research2007Tests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public Research2007Tests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private GameData Data => _fixture.Server!.Context.Data;

    private World World => _fixture.Server!.Context.World;

    private SceneLinkData Links => SceneLinks.Load(_fixture.Server!.Settings);

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var notices = new List<string>();
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _notices[client] = notices;
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private ClientSession Session(GameClient client) => World.Sessions.First(s => s.Name == client.Options.Account);

    private T OnServer<T>(Func<ClientSession, T> action, GameClient client)
    {
        lock (World.Sync) return action(Session(client));
    }

    private bool Heard(GameClient client, string fragment)
    {
        lock (_notices[client]) return _notices[client].Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task GoAsync(GameClient client, int scene)
    {
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 300);
    }

    private static System.Text.Json.JsonElement ResearchTable(string table)
        => System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game", "research", table + ".json"))).RootElement;

    // ---------------------------------------------------------------- skills and nobility

    [Fact]
    public void Skill_experience_follows_50_times_level_plus_one_cubed()
    {
        GameRules rules = GameRules.Load(_fixture.Server!.Settings);
        Assert.Equal(400, rules.Skills.ExperienceToNext(1));
        Assert.Equal(1_638_400, rules.Skills.ExperienceToNext(31));
        int rows = 0;
        foreach (System.Text.Json.JsonElement row in ResearchTable("sec3_skill_xp_curve").EnumerateArray())
        {
            int level = row.GetProperty("level").GetInt32();
            Assert.Equal(row.GetProperty("xp_to_next_level").GetInt64(), rules.Skills.ExperienceToNext(level));
            rows++;
        }
        Assert.True(rows >= 99, $"only {rows} research rows");
        Assert.Equal(7, rules.Skills.PromotedSkillLimit);
        Assert.Equal(3500, rules.Skills.TitleFees[11]);
    }

    [Fact]
    public void Nobility_ranks_follow_the_research_formulas_and_titles()
    {
        NobilityRules rules = GameRules.Load(_fixture.Server!.Settings).Nobility;
        foreach (System.Text.Json.JsonElement row in ResearchTable("sec3_nobility_ranks").EnumerateArray())
        {
            int rank = row.GetProperty("rank").GetInt32();
            Assert.Equal(50L * rank * rank * rank * rank, rules.Reputation(rank));
            Assert.Equal(row.GetProperty("reputation_req").GetInt64(), rules.Reputation(rank));
            Assert.Equal(row.GetProperty("amity_req").GetInt32(), rules.Amity(rank));
            Assert.Equal(row.GetProperty("silver_fee").GetInt64(), rules.Fee(rank));
            if (rank >= 1) Assert.Equal(row.GetProperty("european_title").GetString(), rules.Title(rank));
        }
        Assert.Equal("Pirate King", rules.Title(12, "Pirate"));
        Assert.Equal("Tenno", rules.Title(12, "Japanese"));
    }

    [ClientInstallFact]
    public async Task Pet_needs_follow_the_2007_timers()
    {
        using GameClient client = await JoinAsync("itrspet");
        await GoAsync(client, 1024999);
        lock (World.Sync)
        {
            ClientSession session = Session(client);
            var pet = session.GivePet("IDName_Pet0030")!;
            session.SummonPet(pet);
            pet.Level = session.PetBook.Rules.MaxLevel;   // no level-up loyalty in between
            pet.Gorge = 80;
            pet.Fealty = 50;
            pet.Health = 50;
            session.PetMinutes(10);
            Assert.Equal(70, pet.Gorge);          // -1 a minute
            Assert.Equal(50, pet.Fealty);         // no 30-minute mark yet
            session.PetMinutes(30);               // minutes 1..30: the full bonus at minute 30 while satiation >= 70? it fell below
            pet.Gorge = 10;
            int loyalty = pet.Fealty;
            session.PetMinutes(10);               // hungry: -1 loyalty every 5 minutes
            Assert.Equal(loyalty - 2, pet.Fealty);
            pet.Fealty = 1;
            session.PetMinutes(5);
            Assert.Null(session.ActivePet);       // runs away at 0 loyalty, with its whistle
            Assert.Empty(session.PetWhistles());
        }
    }

    // ---------------------------------------------------------------- quests

    [ClientInstallFact]
    public async Task An_alliance_quest_pays_its_17173_rewards()
    {
        // Athens Ares task 2 "Take the Letter" = 17173 '取信任务': 40,000 Sea Battle experience and 15,000 silver.
        QuestDefinition quest = QuestBook.For(_fixture.Server!.Settings).Find(62402)!;
        Assert.StartsWith("research sec5_17173_alliance_quests", quest.Source);
        Assert.Equal(15000, quest.Gold);
        Assert.Equal(40000, quest.Experience);
        Assert.Equal("SKILL_SEABATTLE", quest.Skill);
        // 263 since b1e842a: the 75 Labourers' Guild rows now come from research-070/labour_quests_070.csv (0.70 task.ini + IGG 2009)
        Assert.True(QuestBook.For(_fixture.Server!.Settings).Quests.Count(q => q.Source.StartsWith("research sec5", StringComparison.Ordinal)) >= 250);

        using GameClient client = await JoinAsync("itrsquest");
        (int money, int experience, bool done) = OnServer(session =>
        {
            int before = session.Money;
            long xp = session.Character.SkillExperience.GetValueOrDefault("SKILL_SEABATTLE");
            int level = session.SkillLevel("SKILL_SEABATTLE");
            session.StartQuest(quest);
            int target = quest.Kind == QuestKind.Deliver ? quest.Target : quest.Giver;
            session.OnNpcTalked(target);
            bool completed = session.QuestCompleted(quest.Id);
            long gained = session.Character.SkillExperience.GetValueOrDefault("SKILL_SEABATTLE") - xp;
            for (int l = level; l < session.SkillLevel("SKILL_SEABATTLE"); l++) gained += GameRules.Load(_fixture.Server!.Settings).Skills.ExperienceToNext(l);
            return (session.Money - before, (int)gained, completed);
        }, client);
        Assert.True(done, "the quest did not complete");
        Assert.Equal(15000, money);
        Assert.Equal(40000, experience);
    }

    // ---------------------------------------------------------------- economy

    [ClientInstallFact]
    public async Task Trade_good_weights_fill_the_hold_and_slow_the_ship_past_70_percent()
    {
        const string banana = "IDName00003419", salt = "IDName00003433";
        Assert.Equal(25, ItemCatalog.Number(banana, "Weight"));
        Assert.Equal(20, ItemCatalog.Number(salt, "Weight"));
        // Generated goods carry research weights 20-65 (Sina 2005), up to 150 for the top levels
        // The generated set of the client under test (ClientVersion: data/game/generated for 0.70, generated-121 for beta 1.21).
        using var items = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.GeneratedFolder, "items.json")));
        // ItemCatalog.Weight, not Number: Weight is a Float property, and an integer read hides a decimal weight as 0
        List<float> weights = items.RootElement.GetProperty("ItemProps").EnumerateObject()
            .Where(p => p.Value.TryGetProperty("GoodsType", out var t) && t.GetString() == "Trade Goods")
            .Select(p => ItemCatalog.Weight(p.Name)).ToList();
        // (the 0.70 client adds later goods the wiki weighs up to 160)
        Assert.True(weights.Count > 100 && weights.All(w => w >= 20 && w <= 200), string.Join(",", weights));
        Assert.True(weights.Count(w => w <= 65) > weights.Count / 2, "most goods should weigh 20-65");

        using GameClient client = await JoinAsync("itrscargo");
        (int empty, int loadMax) = OnServer(session => (session.ShipLoad, session.ShipLoadMax), client);
        OnServer(session => session.Cargo[1] = new VoyageCentury.Core.Persistence.ItemStack { Name = banana, Amount = 4 }, client);
        Assert.Equal(empty + 4 * 25, OnServer(session => session.ShipLoad, client));

        ShipRules rules = SeaNpcs.Load(_fixture.Server!.Settings).Rules;
        float Speed(int load) => CombatRules.ShipSpeed(rules, 10f, 60, 1f, 100, 100, 30, 30, load, loadMax, 1f);
        int bales70 = loadMax * 70 / 100 / 25;
        Assert.Equal(Speed(0), Speed(bales70 * 25));                         // up to 70% nothing changes
        Assert.True(Speed(loadMax) < Speed(bales70 * 25), "a full hold does not slow the ship");
    }

    // ---------------------------------------------------------------- monsters and dungeons

    [ClientInstallFact]
    public void Dungeon_floors_carry_their_2007_populations()
    {
        List<MonsterDefinition> In(int scene) => Data.Monsters.Values.Where(m => m.Scene == scene).ToList();
        // Crete Double-Axe Maze, third floor (research: Skeletal Swordsman/Axeman/Archer Lv53, Skeletal Knight, Minotaur).
        List<MonsterDefinition> maze3 = In(1505007);
        MonsterDefinition minotaur = Assert.Single(maze3, m => m.Name == "Minotaur");
        Assert.Equal(53, minotaur.Level);
        Assert.Equal(157, minotaur.Attack);
        Assert.Equal(44, minotaur.Defence);
        Assert.True(minotaur.Aggressive);
        Assert.Equal(2170, minotaur.Gold);
        Assert.Equal(2533, minotaur.GoldMax);
        Assert.Contains(maze3, m => m.Name == "Skeletal Knight");
        Assert.True(maze3.Count(m => m.Name.StartsWith("Skeletal", StringComparison.Ordinal)) >= 12);
        // Floors one and two have their own monsters.
        Assert.Contains(In(1505005), m => m.Name == "Skeleton Swordsman" && m.Level == 47);
        Assert.Contains(In(1505006), m => m.Name == "Black Spider" && m.Level == 50);
        // Pyramid: mummies on both floors, Anubis on the top level.
        Assert.Contains(In(1032021), m => m.Name == "Stinky Mummy");
        Assert.Contains(In(1032022), m => m.Name == "Anubis" && m.Level == 29);
        // Beijing Imperial Mausoleum: guards on 1F, golums and the Guardian Beast (Lv100, Atk 555, Def 777) on 2F.
        Assert.Contains(In(1058020), m => m.Name == "Mausoleum Guard Captain" && m.Level == 95);
        MonsterDefinition beast = Assert.Single(In(1058021), m => m.Name == "Guardian Beast");
        Assert.Equal((100, 555, 777), (beast.Level, beast.Attack, beast.Defence));
        // Other 2007 dungeons are populated too.
        foreach ((int scene, string boss) in new[] { (1508008, "Gobbling Frog"), (1508018, "Vampire Bat"), (1038020, "Wardenry"), (1048020, "Phantom Lord"),
                     (1056020, "Shogun"), (1503018, "Caveman Chieftain"), (1051999, "Animated Golden Buddha"), (1058999, "Original Fox Devil") })
            Assert.Contains(In(scene), m => m.Name == boss);
        // Research drops: the Tomb Raider Leader carries the Key of the Pyramid.
        MonsterDefinition leader = Data.Monsters.Values.First(m => m.Name == "Tomb Raider Leader");
        Assert.Contains(GameplayData.For(_fixture.Server!.Settings).LootFor(leader), drop => drop.Item == "IDName00004510");
    }

    [ClientInstallFact]
    public void Newbie_monsters_follow_the_research_stats()
    {
        MonsterDefinition crab = Data.Monsters.Values.First(m => m.Scene == 1024002 && m.Name == "Crab");
        Assert.Equal((0, 3, 0, 50), (crab.Level, crab.Attack, crab.Defence, crab.Hit));
        Assert.Equal((20, 22), (crab.Gold, crab.GoldMax));
        Assert.False(crab.Aggressive);
        MonsterDefinition poet = Assert.Single(Data.Monsters.Values, m => m.Scene == 1024999 && m.Name == "Depressed Poet");
        QuestDefinition hunt = QuestBook.For(_fixture.Server!.Settings).Find(62409)!;
        Assert.Equal(hunt.Target, poet.Id);
        Assert.Equal(1, hunt.Count);
        Assert.Equal(10, poet.Level);
        Assert.True(poet.Aggressive);
        // Wolves flee at low HP (research: "aggressive (flees low HP)").
        Assert.Contains(Data.Monsters.Values, m => m.Name == "Wild Wolf" && m.Flees && m.Aggressive && m.Level == 15);
    }

    [ClientInstallFact]
    public async Task The_pyramid_needs_its_key_and_goree_charges_its_fee()
    {
        SceneLink pyramid = Links.Links.Single(l => l.Scene == 1032999 && l.TargetScene == 1032021);
        Assert.Equal("IDName00004510", pyramid.RequiredItem);
        Assert.Equal(100000, Links.Links.Single(l => l.Scene == 1038002 && l.TargetScene == 1038020).Fee);

        using GameClient client = await JoinAsync("itrspyramid");
        await GoAsync(client, 1032999);
        client.Say(FormattableString.Invariant($"/tp {pyramid.X - 4f} {pyramid.Z - 4f}"));
        await Pump(client, 400);
        client.MoveTo(pyramid.X, pyramid.Z);
        await Pump(client, 2500);
        Assert.Equal(1032999, client.World.SceneId);
        Assert.True(Heard(client, "Key of the Pyramid"), "no refusal message");

        Assert.True(OnServer(session => session.GiveItem("IDName00004510", 1), client), "could not give the key");
        client.Say(FormattableString.Invariant($"/tp {pyramid.X - 4f} {pyramid.Z - 4f}"));
        await Pump(client, 400);
        client.MoveTo(pyramid.X, pyramid.Z);
        bool entered = await client.PumpUntilAsync(() => client.World.SceneId == 1032021, Wait);
        if (!entered) lock (_notices[client]) _output.WriteLine(string.Join(" | ", _notices[client]));
        Assert.True(entered, "the key did not open the pyramid");
    }
}
