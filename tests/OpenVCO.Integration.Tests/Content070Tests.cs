using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>A test that needs the 0.70 client install (VCO_CLIENT_PATH pointing at it); skipped for beta 1.21.</summary>
public sealed class Client070InstallFactAttribute : FactAttribute
{
    public Client070InstallFactAttribute()
    {
        if (TestEnvironment.ClientPath == null)
            Skip = "Original client install not found (set VCO_CLIENT_PATH to the folder that holds resource/)";
        else if (OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath) != OpenVCO.Formats.ClientVersion.V070)
            Skip = "Needs the 0.70 client (VCO_CLIENT_PATH); this install is beta 1.21";
    }
}

/// <summary>
/// 0.70-only gameplay (docs/instances-colonies-arenas.md): Hurricane Island and the Mayan instance (per-party copies, entry
/// rules, floor gates, lifetime), the 0.70 quest journal as runnable quests (chains, dailies, multi-target kills, paid
/// quests), colonies, arenas and the New World ports.
/// </summary>
[Collection("server")]
public sealed class Content070Tests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public Content070Tests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private GameData Data => Context.Data;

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

    private ClientSession Session(GameClient client) => World.Sessions.First(s => s.Name.Equals(client.Options.Account, StringComparison.OrdinalIgnoreCase));

    private T OnServer<T>(Func<ClientSession, T> action, GameClient client)
    {
        lock (World.Sync) return action(Session(client));
    }

    private void OnServer(Action<ClientSession> action, GameClient client)
    {
        lock (World.Sync) action(Session(client));
    }

    private bool Heard(GameClient client, string fragment)
    {
        lock (_notices[client]) return _notices[client].Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<bool> HearAsync(GameClient client, string fragment, int seconds = 10)
        => await client.PumpUntilAsync(() => Heard(client, fragment), TimeSpan.FromSeconds(seconds));

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task GoAsync(GameClient client, int scene)
    {
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 300);
    }

    private SceneLinkData Links => SceneLinks.Load(_fixture.Server!.Settings);

    /// <summary>Stands on a link and uses it (server side, as a click in reach); waits for the scene change or a refusal.</summary>
    private async Task<bool> UseLinkAsync(GameClient client, int from, int to)
    {
        SceneLink link = Links.Links.First(l => l.Scene == from && l.TargetScene == to);
        OnServer(s =>
        {
            s.TeleportTo(link.X, link.Z);
            s.OnLinkClicked(link.Id);
        }, client);
        bool moved = await client.PumpUntilAsync(() => client.World.SceneId == to && client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(3));
        await Pump(client, 200);
        return moved;
    }

    private void SetSkill(ClientSession session, string key, int level)
    {
        int index = Data.Creation.Skills.IndexOf(key);
        Assert.True(index >= 0, key + " unknown");
        SkillEntry? entry = session.Character.Skills.FirstOrDefault(s => s.Id == index);
        if (entry == null) session.Character.Skills.Add(entry = new SkillEntry { Id = index });
        entry.Level = level;
    }

    private MonsterDefinition Monster(int scene, string name)
        => Data.Monsters.Values.Where(m => m.Scene == scene && m.Name == name).OrderBy(m => m.Id).First();

    // ---------------------------------------------------------------- 1. Hurricane Island and the instances

    [Client070InstallFact]
    public void Hurricane_island_floors_carry_their_0_70_populations()
    {
        InstanceData instances = InstanceDirectory.Of(Context).Data;
        InstanceDefinition hurricane = Assert.Single(instances.Instances, i => i.Key == "hurricane");
        Assert.Equal(new[] { 1601020, 1601021, 1601022, 1601023, 1601024, 1601025 }, hurricane.Floors);
        Assert.Equal((91, "SKILL_HAND", "Prop00017"), (hurricane.MinLevel, hurricane.Skill, hurricane.EntryItem));
        Assert.NotNull(instances.Find("maya"));
        foreach ((int floor, string boss) in new[] { (1601020, "Taskmaster Rowan"), (1601021, "Lizard man Lens"), (1601022, "Barbarian chieftain Patty"),
                     (1601023, "Grave Robber Leader Dante"), (1601024, "Peter. Hoiin"), (1602101, "Evil Mage Image"),
                     (1602102, "Mayan Clan Leader"), (1602103, "Mayan King"), (1602104, "Mayan Pontifex") })
        {
            List<MonsterDefinition> here = Data.Monsters.Values.Where(m => m.Scene == floor).ToList();
            // 5F: the bosses keep one Hound (research-070 secC #5), so the Giant Ship has 8.
            Assert.True(here.Count >= 8, $"{floor}: only {here.Count} monsters");
            Assert.Equal(boss, InstanceDirectory.Of(Context).BossOf(floor)!.Name);
        }
        Assert.Contains(Data.Monsters.Values, m => m.Scene == 1601002 && m.Name == "Ancient Tyrannosaurus Rex");
        Assert.All(Data.Monsters.Values.Where(m => m.Scene / 1000 == 1601 && m.Scene != 1601002), m => Assert.InRange(m.Level, 91, 120));
        Assert.Null(InstanceDirectory.Of(Context).BossOf(1601025));
        var peter = Data.Monsters.Values.Single(m => m.Boss == "hurricane-5f");
        var catalina = Data.Monsters.Values.Single(m => m.Boss == "hurricane-5f-catalina");
        Assert.True(peter.Z > 15 && catalina.Z > 35 && catalina.X - peter.X > 20);
        // The island's people.
        foreach (string name in new[] { "Captain Migna", "Tom", "Hell Messenger", "Lance" })
            Assert.Contains(Data.Npcs.Values, n => n.Scene == 1601002 && n.Name == name);
        Assert.Contains(Data.Npcs.Values, n => n.Scene == 1601022 && n.Name == "Old grave keeper");
    }

    [Client070InstallFact]
    public async Task Hurricane_island_gives_each_party_its_own_copy_behind_its_entry_rules()
    {
        using GameClient a = await JoinAsync("ithura");
        using GameClient b = await JoinAsync("ithurb");
        await GoAsync(a, 1601002);
        await GoAsync(b, 1601002);

        // Bare-handed Fighting 91 and the Swamp map.
        Assert.False(await UseLinkAsync(a, 1601002, 1601020));
        Assert.True(Heard(a, "Bare-handed Fighting level 91"), "no level refusal");
        OnServer(s => SetSkill(s, "SKILL_HAND", 95), a);
        OnServer(s => SetSkill(s, "SKILL_HAND", 95), b);
        Assert.False(await UseLinkAsync(a, 1601002, 1601020));
        Assert.True(Heard(a, "Swamp map"), "no map refusal");
        OnServer(s => Assert.True(s.GiveItem("Prop00017", 1)), a);
        OnServer(s => Assert.True(s.GiveItem("Prop00017", 1)), b);
        Assert.True(await UseLinkAsync(a, 1601002, 1601020), "A did not enter the first floor");
        Assert.True(await UseLinkAsync(b, 1601002, 1601020), "B did not enter the first floor");
        int copyA = OnServer(s => s.Copy, a), copyB = OnServer(s => s.Copy, b);
        Assert.NotEqual(0, copyA);
        Assert.NotEqual(copyA, copyB);
        Assert.Equal(0, OnServer(s => s.OwnedAnywhereOf("Prop00017"), a));   // the map is used up
        Assert.DoesNotContain(OnServer(s => s.Others().Select(o => o.Name).ToList(), a), n => n.Equals("ithurb", StringComparison.OrdinalIgnoreCase));

        // Each copy has its own monsters: the boss dies in A's copy only.
        MonsterDefinition rowan = Monster(1601020, "Taskmaster Rowan");
        lock (World.Sync) World.Monster(rowan, copyA).Dead = true;
        lock (World.Sync) Assert.False(World.Monster(rowan, copyB).Dead);

        // Deeper floors open once the floor before has lost its boss; the fourth floor needs the Key to grave.
        Assert.True(await UseLinkAsync(a, 1601020, 1601002));
        Assert.Equal(0, OnServer(s => s.Copy, a));
        Assert.False(await UseLinkAsync(b, 1601020, 1601002) && await UseLinkAsync(b, 1601002, 1601021));
        Assert.True(Heard(b, "defeat the Taskmaster Rowan first"), "B passed a living boss");
        Assert.True(await UseLinkAsync(a, 1601002, 1601021), "A could not go on to the second floor");
        Assert.Equal(copyA, OnServer(s => s.Copy, a));
        lock (World.Sync)
        {
            World.Monster(Monster(1601021, "Lizard man Lens"), copyA).Dead = true;
            World.Monster(Monster(1601022, "Barbarian chieftain Patty"), copyA).Dead = true;
        }
        Assert.True(await UseLinkAsync(a, 1601021, 1601002));
        Assert.False(await UseLinkAsync(a, 1601002, 1601023));
        Assert.True(Heard(a, "Key to grave"), "no key refusal");
        OnServer(s => Assert.True(s.GiveItem("Prop00018", 1)), a);
        Assert.True(await UseLinkAsync(a, 1601002, 1601023), "the key did not open the fourth floor");
        Assert.Equal(copyA, OnServer(s => s.Copy, a));
        Assert.Equal(1, OnServer(s => s.OwnedAnywhereOf("Prop00018"), a));   // the key is kept

        // The copy closes after its lifetime: the party is put out on the beach and the copy's monsters are forgotten.
        lock (World.Sync)
        {
            InstanceDirectory instances = InstanceDirectory.Of(Context);
            instances.Age(instances.Copy(copyA)!, 300); // past Hurricane's 240-minute lifetime (instances.json)
            instances.Tick();
        }
        Assert.True(await a.PumpUntilAsync(() => a.World.SceneId == 1601002, Wait), "not put out when the copy closed");
        Assert.True(Heard(a, "Time is up"));
        lock (World.Sync)
        {
            Assert.Null(InstanceDirectory.Of(Context).Copy(copyA));
            Assert.False(World.Monster(rowan, copyA).Dead);
        }
    }

    // ---------------------------------------------------------------- 2. sea instances

    [Client070InstallFact]
    public void The_0_70_client_has_no_scenes_for_the_later_sea_instances()
    {
        // Every 0.70 scene flagged SEA without CITY is an offshore scene, a prologue sea or the high seas; the six sea instances
        // (2010-2018) stay in the offshore scenes of docs/sea-combat.md.
        var sea = Directory.GetFiles(Path.Combine(TestEnvironment.ClientPath!, "resource", "ini", "scenes"), "*.ini")
            .Select(path => (Id: int.TryParse(Path.GetFileNameWithoutExtension(path), out int id) ? id : 0, Text: File.ReadAllText(path)))
            .Where(s => s.Id > 0 && s.Text.Split('\n').Any(l => l.Trim().Equals("SEA", StringComparison.OrdinalIgnoreCase))
                && !s.Text.Split('\n').Any(l => l.Trim().Equals("CITY", StringComparison.OrdinalIgnoreCase) || l.Trim().Equals("ISLAND", StringComparison.OrdinalIgnoreCase)))
            .Select(s => s.Id).ToList();
        Assert.All(sea, id => Assert.True(id % 1000 == 3 || id / 1000 == 1900 || id / 1000 == 1000 || id / 100000 == 19, $"{id} is a new sea scene"));
    }

    // ---------------------------------------------------------------- 3. the quest journal

    // 0.70 item research (docs/content-sources.md "0.70 item research"): no article keeps the cannonball placeholder icon,
    // quest gear and jewellery are typed gear with stats, mines show their own icons.
    [Client070InstallFact]
    public void Research_items_replace_the_placeholder_articles()
    {
        // 190101 is the cannon ball's own picture: ammunition (Canister Ball, Quality Canister Ball) keeps it
        Assert.DoesNotContain(Data.Items.Goods, pair => pair.Value.Photo == 190101 && ItemCatalog.Text(pair.Key, "GoodsType") != "Ammunition");
        Assert.Equal(("Falchion", 6, "SKILL_FALCHION"), (ItemCatalog.Text("ZZB005001", "GoodsType"), ItemCatalog.Number("ZZB005001", "Kind"), ItemCatalog.Text("ZZB005001", "NeedSkill")));
        Assert.True(ItemCatalog.Number("ZZB005001", "AddAT") > 0);
        Assert.Equal(("Badge", 40, 1000), (ItemCatalog.Text("EspRes000208", "WearProp"), ItemCatalog.Number("EspRes000208", "AddAT"), ItemCatalog.Number("EspRes000208", "AddMaxHP")));
        Assert.Equal("Clothes", ItemCatalog.Text("ZZB001017", "GoodsType"));
        Assert.Equal("Ship Part", ItemCatalog.Text("IDName00003918", "GoodsType"));
        MineDefinition mine = SeaWeapons.Mines.Values.OrderBy(m => m.Key, StringComparer.Ordinal).First();
        Assert.Equal((41, 420, 190524), (mine.Damage, mine.Price, SeaWeapons.MineIcon(mine.Key)));
    }

    // 0.70 item research part 2 (REPORT_ITEMS_PART2.md): Refined weapons from the 2007 Tortuga list with the IGG English skill
    // requirement where they conflict, treasure weapons on their Dragon-recipe tier, the Sea battle suits, jewellery requirements,
    // and treasure jewellery that never wears.
    [Client070InstallFact]
    public void Part_2_item_research_is_applied()
    {
        const string katana = "IDName00000490";
        Assert.Equal((108, 35, 54, 1500, 1), (ItemCatalog.Number(katana, "AddAT"), ItemCatalog.Number(katana, "AddHitRatio"),
            ItemCatalog.Number(katana, "NeedSkillLevel"), ItemCatalog.Number(katana, "DFGMax"), ItemCatalog.Number(katana, "Unrepairable")));
        Assert.Equal(585000, Data.Items.Goods[katana].Price);
        Assert.Equal((150, 40, 50, 3000), (ItemCatalog.Number("IDName00000373", "AddAT"), ItemCatalog.Number("IDName00000373", "AddHitRatio"),
            ItemCatalog.Number("IDName00000373", "AddMaxHP"), ItemCatalog.Number("IDName00000373", "DFGMax")));
        Assert.Equal(81, ItemCatalog.Number("IDName00000428", "NeedSkillLevel"));            // Muramasa = 妖刀村正 (81)
        Assert.Equal(("SKILL_SEABATTLE", 48, 58), (ItemCatalog.Text("IDName00000696", "NeedSkill"), ItemCatalog.Number("IDName00000696", "NeedSkillLevel"), ItemCatalog.Number("IDName00000696", "AddDF")));
        Assert.Equal(415000, Data.Items.Goods["IDName00000561"].Price);
        Assert.Equal(("SKILL_HAND", 95), (ItemCatalog.Text("EspRes000421", "NeedSkill"), ItemCatalog.Number("EspRes000421", "NeedSkillLevel")));
        Assert.Equal(1, ItemCatalog.Number("EspRes000015", "NoWear"));
    }

    [Client070InstallFact]
    public void The_0_70_journal_is_runnable()
    {
        QuestBook book = QuestBook.For(_fixture.Server!.Settings);
        int[] journal = File.ReadAllLines(Path.Combine(TestEnvironment.ClientPath!, "resource", "ini", "window", "Tasks.ini"))
            .Select(line => System.Text.RegularExpressions.Regex.Match(line.Trim(), @"^\[-(\d+)\]$")).Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].Value)).ToArray();
        Assert.Equal(597, journal.Length);
        int missing = journal.Count(id => book.Find(id) == null);
        Assert.True(missing == 0, $"{missing} journal entries are not quests");
        Assert.All(journal.Select(id => book.Find(id)!).Where(q => q.Giver != 0), q => Assert.True(Data.Npcs.ContainsKey(q.Giver), $"quest {q.Id}: giver {q.Giver} missing"));
        // every entry has a giver, or was taken off the board by the generator's audit (nothing to do, no source, no prize)
        Assert.True(journal.Count(id => book.Find(id)!.Giver != 0 || book.Find(id)!.Source.Contains("not offered", StringComparison.Ordinal)) >= 590, "quests without a giver");
        Assert.True(journal.Count(id => book.Find(id)!.Giver != 0) >= 480, "too many journal entries off the board");
        // The main storyline is a chain.
        Assert.Equal(1052, book.Find(1051)!.Next);
        Assert.Equal(QuestKind.Kill, book.Find(1074)!.Kind);
        Assert.Equal(3, book.Find(1074)!.Targets.Count);
        // Daily instance quests: giver, level window, 24 h, ebook rewards.
        QuestDefinition lizard = book.Find(618)!;
        Assert.Equal("Sandy", Data.Npcs[lizard.Giver].Name);
        Assert.Equal((25, 120, 24, 8_000_000), (lizard.MinLevel, lizard.MaxLevel, lizard.CooldownHours, lizard.Experience));
        Assert.Equal(8, book.Find(670)!.CooldownHours);
        // The colony line and Hurricane Island.
        Assert.Equal(25_000_000, book.Find(150)!.Fee);
        Assert.Equal("propDJ3150", Assert.Single(book.Find(150)!.RewardItems).Name);
        Assert.Equal("Captain Migna", Data.Npcs[book.Find(86)!.Giver].Name);
        Assert.Equal("Old grave keeper", Data.Npcs[book.Find(118)!.Giver].Name);
    }

    [Client070InstallFact]
    public async Task Journal_quests_run_kill_lists_paid_maps_and_daily_repeats()
    {
        QuestBook book = QuestBook.For(_fixture.Server!.Settings);
        using GameClient client = await JoinAsync("itjournal");

        // Several kinds, 9 each (Exploring the Maze, "once every 8 hours").
        QuestDefinition maze = book.Find(670)!;
        OnServer(s =>
        {
            SetSkill(s, "SKILL_HAND", 65);
            Research070Helpers.SetVocation(_fixture.Server!.Context, s, 65);
            Assert.True(s.QuestAvailable(maze), "maze quest not available at level 65");
            s.StartQuest(maze);
            foreach (QuestItem target in maze.Targets)
                for (int i = 0; i < target.Amount; i++) s.OnSeaNpcSunk(target.Name);
            s.OnSeaNpcSunk(maze.Targets[0].Name);      // a tenth of one kind does not count
            s.OnNpcTalked(maze.Giver);
            Assert.True(s.QuestCompleted(maze.Id), "maze quest not completed");
            Assert.False(s.QuestAvailable(maze), "repeatable at once");
            s.Character.CompletedQuests.First(q => q.Id == maze.Id).At -= 9 * 3600;
            Assert.True(s.QuestAvailable(maze), "not repeatable after 8 hours");
        }, client);

        // The swamp map: 12,500,000 silver to Tom, who asks before he takes it. The silver of achievements is not counted.
        QuestDefinition map = book.Find(87)!;
        NpcDefinition tom = Data.Npcs[map.ReturnTo];
        await GoAsync(client, tom.Scene);
        long deeds = 0;
        await client.PayAsync(() => OnServer(s =>
        {
            s.TeleportTo(tom.X + 1f, tom.Z);
            deeds = s.AchievementSilver();
            s.SetMoney(13_000_000);
            s.StartQuest(map);
            s.OnNpcTalked(map.Giver);
            Assert.False(s.QuestCompleted(map.Id), "paid without a question");
        }, client));
        Assert.True(await client.PumpUntilAsync(() => OnServer(s => s.QuestCompleted(map.Id), client), Wait), "the map is not paid after his yes");
        OnServer(s =>
        {
            Assert.Equal(500_000, s.Money - (s.AchievementSilver() - deeds));
            Assert.Equal(1, s.OwnedAnywhereOf("Prop00017"));
        }, client);

        // Hunter Chief Luoen: kill Taskmaster Rowan for Captain Migna, profession experience and the skill manual.
        QuestDefinition rowan = book.Find(86)!;
        OnServer(s =>
        {
            s.StartQuest(rowan);
            s.OnMonsterKilled(Monster(1601020, "Taskmaster Rowan").Id);
            s.OnNpcTalked(rowan.Giver);
            Assert.True(s.QuestCompleted(rowan.Id));
            Assert.Equal(1, s.OwnedAnywhereOf("DJ003508"));
        }, client);

        // A chain step starts the next one, and profession experience goes to the vocation (docs/systems-070.md).
        QuestDefinition first = book.Find(1051)!;
        OnServer(s =>
        {
            SetSkill(s, "SKILL_HAND", 20);
            long before = s.VocationExperience;
            s.StartQuest(first);
            for (int i = 0; i < first.Count; i++) s.OnSeaNpcSunk(first.TargetName);
            s.OnNpcTalked(first.Giver);
            Assert.True(s.QuestCompleted(first.Id), "1051 not completed");
            Assert.True(s.QuestActive(1052), "the next storyline step was not received");
            Assert.True(s.VocationExperience > before, "no profession experience");
        }, client);
    }

    // ---------------------------------------------------------------- 3b. monster placement

    [Client070InstallFact]
    public void Land_monsters_stand_on_open_ground_with_room_for_their_size()
    {
        var settings = _fixture.Server!.Settings;
        Dictionary<int, float> heights = GeneratedContent.CreatureHeights(settings);
        int checkedCount = 0, blocked = 0;
        var bad = new List<string>();
        foreach (MonsterDefinition monster in Data.Monsters.Values)
        {
            if (Data.Scenes.IsSea(monster.Scene)) continue;
            var grid = OpenVCO.Formats.Navigation.SceneNavigation.ForMovement(settings.ResourcePath, monster.Scene, atSea: false);
            if (grid == null) continue;
            checkedCount++;
            if (!grid.IsWalkable(monster.X, monster.Z)) { blocked++; bad.Add($"{monster.Name} {monster.Scene} ({monster.X:F1},{monster.Z:F1})"); }
        }
        _output.WriteLine($"{checkedCount} land monsters on walk grids, {blocked} off open ground: {string.Join("; ", bad.Take(20))}");
        Assert.Equal(0, blocked);
        // the Hurricane Island beach T-Rex (an 11 m model) has room around it, not a rock at its side
        MonsterDefinition rex = Data.Monsters.Values.First(m => m.Scene == 1601002 && m.Name.Contains("Tyrannosaurus"));
        var beach = OpenVCO.Formats.Navigation.SceneNavigation.ForMovement(settings.ResourcePath, 1601002, atSea: false)!;
        float clearance = ContentFixes.Clearance(heights.TryGetValue(rex.Model, out float h) ? h : 11f);
        _output.WriteLine($"T-Rex at ({rex.X:F1}, {rex.Z:F1}), clearance {clearance} m");
        Assert.True(ContentFixes.HasRoom(beach, rex.X, rex.Z, clearance), $"T-Rex at ({rex.X:F1}, {rex.Z:F1}) has no room ({clearance} m)");
    }

    /// <summary>
    /// Every NPC of a city, dock or suburb stands where a person can stand: on open ground of the walk grid the server moves
    /// players on, with no wall, stall or post of the scene through its body, its feet on the walk surface (not floating or
    /// sunk). Athens: Pamafes stood half inside the stall wall across from the blacksmith (user report 2026-12-12); the
    /// generator's last pass (Generator.NpcGround.cs) moves such NPCs to the nearest open ground. Each also faces open
    /// ground: no wall, building or counter within 1.5 m ahead where any direction has that room (the Quanzhou Port tavern
    /// keeper looked into a wall, user report 2026-12-12).
    /// </summary>
    [Client070InstallFact]
    public void Town_npcs_stand_on_open_ground_outside_walls()
    {
        var settings = _fixture.Server!.Settings;
        Dictionary<int, GeneratedContent.SceneSummary> scenes = GeneratedContent.SceneSummaries(settings);
        var grounds = new Dictionary<int, OpenVCO.Formats.Navigation.StandingGround?>();
        int checkedCount = 0;
        var bad = new List<string>();
        foreach (NpcDefinition npc in Data.Npcs.Values.OrderBy(n => n.Id))
        {
            if (!scenes.TryGetValue(npc.Scene, out GeneratedContent.SceneSummary? scene) || scene.Kind is not ("city" or "dock" or "suburb")) continue;
            if (npc.Board.Length > 0) continue; // furniture on or against a wall: BountyBoardPlacementTests has its rules
            if (!grounds.TryGetValue(npc.Scene, out var ground))
                grounds[npc.Scene] = ground = OpenVCO.Formats.Navigation.StandingGround.Get(settings.ResourcePath, npc.Scene);
            if (ground == null) continue;
            checkedCount++;
            var fault = ground.Check(npc.X, npc.Z, npc.Y);
            float? floor = ground.FloorAt(npc.X, npc.Z);
            if (fault is OpenVCO.Formats.Navigation.StandingGround.Fault.OffGrid or OpenVCO.Formats.Navigation.StandingGround.Fault.InsideGeometry)
                bad.Add($"{npc.Id} {npc.Name} {npc.Scene} ({npc.X:F1}, {npc.Z:F1}): {fault}");
            else if (floor is float y && MathF.Abs(npc.Y - y) > 0.6f)
                bad.Add($"{npc.Id} {npc.Name} {npc.Scene} ({npc.X:F1}, {npc.Z:F1}): feet at {npc.Y:F2}, ground {y:F2}");
            else if (ground.ClearAhead(npc.X, npc.Z, Math.Max(0, npc.Facing), npc.Y) is var ahead && ahead < OpenVCO.Formats.Navigation.StandingGround.FacingClear
                     && Enumerable.Range(0, 32).Any(i => ground.ClearAhead(npc.X, npc.Z, i * 3600 / 32, npc.Y) >= OpenVCO.Formats.Navigation.StandingGround.FacingClear))
                bad.Add($"{npc.Id} {npc.Name} {npc.Scene} ({npc.X:F1}, {npc.Z:F1}): faces {Math.Max(0, npc.Facing) / 10} degrees into geometry {ahead:F1} m ahead");
        }
        _output.WriteLine($"{checkedCount} town NPCs checked, {bad.Count} misplaced: {string.Join("; ", bad.Take(30))}");
        Assert.True(checkedCount > 800, $"only {checkedCount} town NPCs on walk grids");
        Assert.Empty(bad);
        // the reported one: Pamafes, the Athens treasure-map authenticator, stood half inside a street stall; he is in the
        // Athens Tavern now (his 0.70 world pin map2/1024004.ini; the room is a stand-in, SceneStandIns) on open floor
        NpcDefinition pamafes = Data.Npcs.Values.First(n => n.Name == "Pamafes");
        Assert.Equal(1024004, pamafes.Scene);
        var tavern = OpenVCO.Formats.Navigation.StandingGround.Get(settings.ResourcePath, 1024004);
        Assert.NotNull(tavern);
        Assert.Equal(OpenVCO.Formats.Navigation.StandingGround.Fault.None, tavern!.Check(pamafes.X, pamafes.Z));
        // and the Quanzhou tavern keeper (in the port until the stand-in tavern 1053004 gave him his room) looks into the
        // room, not at the wall
        NpcDefinition keeper = Data.Npcs.Values.First(n => n.Scene / 1000 == 1053 && n.Name == "Tavern Keeper");
        var keeperGround = grounds.GetValueOrDefault(keeper.Scene) ?? OpenVCO.Formats.Navigation.StandingGround.Get(settings.ResourcePath, keeper.Scene);
        // (the Beijing room 1053004 is built from has no 0.70 walk grid: nothing to check there)
        if (keeperGround != null)
            Assert.True(keeperGround.ClearAhead(keeper.X, keeper.Z, keeper.Facing, keeper.Y) >= OpenVCO.Formats.Navigation.StandingGround.FacingClear,
                $"Quanzhou tavern keeper faces {keeper.Facing / 10} degrees into a wall");
    }

    [Client070InstallFact]
    public void Athens_merchants_stand_behind_their_counters_in_reach_of_the_street()
    {
        var ground = OpenVCO.Formats.Navigation.StandingGround.Get(_fixture.Server!.Settings.ResourcePath, 1024001)!;
        // Customer positions along the front of the two counters, measured in the 0.70 scene.
        foreach (var (id, x, z) in new[] { (104, 49.97f, -70.17f), (105, 48.81f, -71.41f),
            (106, 47.29f, -73f), (GameData.ApothecaryId, 45.81f, -74.42f) })
        {
            var vendor = Data.Npcs[id];
            Assert.Equal(1024001, vendor.Scene);
            Assert.Equal(OpenVCO.Formats.Navigation.StandingGround.Fault.None, ground.Check(vendor.X, vendor.Z));
            Assert.Equal(OpenVCO.Formats.Navigation.StandingGround.Fault.None, ground.Check(x, z));
            // The counters run diagonally. Their staffed side is +X, -Z from the street.
            Assert.True(vendor.X > x + 1 && vendor.Z < z - 1, vendor.Name);
            Assert.InRange(vendor.Facing, 2850, 3450);
            float distance = MathF.Sqrt(MathF.Pow(vendor.X - x, 2) + MathF.Pow(vendor.Z - z, 2));
            Assert.True(distance <= OpenVCO.Bots.Navigation.NpcFinder.TalkDistance, vendor.Name);
        }
        // Nearby hand-placed shops must not shadow the generated tavern in the NPC merge (the keeper stands in the Athens
        // Tavern since it opened, at the 0.70 pin "Tavern Boss" of map2/1024004.ini).
        Assert.Contains(Data.Npcs.Values, n => n.Scene == 1024004 && n.Name == "Tavern Keeper");
    }

    // ---------------------------------------------------------------- 4. arenas and colonies

    [Client070InstallFact]
    public async Task Port_practice_administrators_offer_sea_matches_at_the_070_markers()
    {
        var admins = Data.Npcs.Values.Where(n => n.Name == "Practice Field Administrator").OrderBy(n => n.Scene).ToList();
        Assert.Equal(new[] { 1007002, 1024002, 1041002, 1047002, 1057002 }, admins.Select(n => n.Scene));
        Assert.All(admins, n => Assert.Contains(n.Extra, o => o.Option == ClientSession.ArenaSeaOption));
        var port = admins.Single(n => n.Scene == 1024002);
        Assert.Equal(65.90f, port.X);
        Assert.Equal(-33.18f, port.Z);
        using var player = await JoinAsync("itpractice");
        await GoAsync(player, port.Scene);
        OnServer(s => s.HandleContent070Option(port.Id, ClientSession.ArenaSeaOption), player);
        Assert.True(await player.PumpUntilAsync(() => Heard(player, "wait for an opponent"), Wait));
        OnServer(s => s.HandleContent070Option(port.Id, ClientSession.ArenaLeaveOption), player);
        Assert.True(await player.PumpUntilAsync(() =>
            player.World.Dialogue?.Entries.Any(line => line.Text.Contains("leave the arena queue")) == true, Wait));
    }

    [Client070InstallFact]
    public async Task An_arena_match_is_penalty_free_pvp_in_its_own_copy()
    {
        using GameClient a = await JoinAsync("itarena1");
        using GameClient b = await JoinAsync("itarena2");
        NpcDefinition manager = Data.Npcs.Values.First(n => n.Name == "Arena Manager");
        Assert.Contains(manager.Extra, o => o.Option == ClientSession.ArenaLandOption);
        await GoAsync(a, manager.Scene);
        await GoAsync(b, manager.Scene);
        OnServer(s => s.HandleContent070Option(manager.Id, ClientSession.ArenaLandOption), a);
        await Pump(a, 200);
        Assert.True(Heard(a, "wait for an opponent"), "not queued");
        OnServer(s => s.HandleContent070Option(manager.Id, ClientSession.ArenaLandOption), b);
        Assert.True(await a.PumpUntilAsync(() => a.World.SceneId == ArenaDirectory.LandArena, Wait), "A not in the arena");
        Assert.True(await b.PumpUntilAsync(() => b.World.SceneId == ArenaDirectory.LandArena, Wait), "B not in the arena");
        int copy = OnServer(s => s.Copy, a);
        Assert.NotEqual(0, copy);
        Assert.Equal(copy, OnServer(s => s.Copy, b));
        // one click on the opponent starts the player auto-attack: walk up and keep swinging until a hit lands
        int opponentId = OnServer(s => s.ObjectId, b);
        int hpBefore = OnServer(s => s.Hp, b);
        a.Interact(opponentId);
        Assert.True(await a.PumpUntilAsync(() => OnServer(s => s.AutoAttackTarget, a) == opponentId, Wait), "no player auto-attack");
        Assert.True(await a.PumpUntilAsync(() => OnServer(s => s.Hp, b) < hpBefore, TimeSpan.FromSeconds(20)), "no strike landed on the arena opponent");
        lock (World.Sync)
        {
            ClientSession sa = Session(a), sb = Session(b);
            Assert.False(sa.PkEnabled);
            Assert.True(sa.MayAttackPlayer(sb, out string reason), reason);
        }
        // the attack is announced once in the arena, however long the fight lasts
        int notice = ClientSession.PvpNoticeSeconds;
        int Announced() { lock (_notices[b]) return _notices[b].Count(text => text.Contains("attacks you!", StringComparison.Ordinal)); }
        void StrikeTwice() { lock (World.Sync) for (int i = 0; i < 2; i++) Session(b).TakePlayerHit(Session(a), 1); }
        try
        {
            ClientSession.PvpNoticeSeconds = 0;
            StrikeTwice();
            await Pump(b);
            Assert.Equal(1, Announced());
        }
        finally { ClientSession.PvpNoticeSeconds = notice; }
        lock (World.Sync) Session(b).TakePlayerHit(Session(a), 1_000_000);
        Assert.True(await HearAsync(a, "defeats"), "no result");
        Assert.True(await a.PumpUntilAsync(() => a.World.SceneId == manager.Scene, Wait), "A not sent back");
        Assert.True(await b.PumpUntilAsync(() => b.World.SceneId == manager.Scene, Wait), "B not sent back");
        lock (World.Sync)
        {
            ClientSession sa = Session(a), sb = Session(b);
            Assert.Equal((ArenaDirectory.WinPoints, 1), (sa.Character.ArenaPoints, sa.Character.ArenaWins));
            Assert.Equal((ArenaDirectory.LosePoints, 1), (sb.Character.ArenaPoints, sb.Character.ArenaLosses));
            Assert.Equal(sb.MaxHp, sb.Hp);
            Assert.Equal(0, sb.Character.Notoriety);
            Assert.Equal(0, sa.Copy);
            Assert.Contains(ArenaDirectory.Of(Context).Ranking(), r => r.Name.Equals("itarena1", StringComparison.OrdinalIgnoreCase));
        }
        // outside, every attack after the pause is announced as before
        try
        {
            ClientSession.PvpNoticeSeconds = 0;
            StrikeTwice();
            await Pump(b);
            Assert.Equal(3, Announced());
        }
        finally { ClientSession.PvpNoticeSeconds = notice; }
    }

    /// <summary>ARENA-01 / ARENA-02 (players' report 2026-12-24): a strike during the preparation is answered with the seconds
    /// left, the start is called, and a fighter comes out where he went in: by Return home and after a logout inside.</summary>
    [Client070InstallFact]
    public async Task An_arena_calls_the_start_and_leads_back_to_the_way_in()
    {
        int prep = ArenaDirectory.PrepSeconds;
        NpcDefinition manager = Data.Npcs.Values.First(n => n.Extra.Any(o => o.Option == ClientSession.ArenaLandOption));
        async Task<(float X, float Z)> EnterAsync(GameClient a, GameClient b)
        {
            foreach (GameClient c in new[] { a, b })
            {
                await GoAsync(c, manager.Scene);
                OnServer(s => { var at = s.OnOpenGround(manager.Scene, new System.Numerics.Vector3(manager.X, manager.Y, manager.Z + 3f)); s.TeleportTo(at.X, at.Z); return 0; }, c);
            }
            (float X, float Z) from = OnServer(s => s.Mover!.Now(), a);
            OnServer(s => ArenaDirectory.Of(Context).Join(s, false), a);
            OnServer(s => ArenaDirectory.Of(Context).Join(s, false), b);
            Assert.True(await a.PumpUntilAsync(() => a.World.SceneId == ArenaDirectory.LandArena && a.World.Self.MoveCount > 0, Wait), "A not in the arena");
            Assert.True(await b.PumpUntilAsync(() => b.World.SceneId == ArenaDirectory.LandArena && b.World.Self.MoveCount > 0, Wait), "B not in the arena");
            return from;
        }
        void AssertBack(GameClient c, (float X, float Z) from)
        {
            (float x, float z) = OnServer(s => s.Mover!.Now(), c);
            Assert.Equal(manager.Scene, OnServer(s => s.Scene, c));
            Assert.True(MathF.Abs(x - from.X) < 1f && MathF.Abs(z - from.Z) < 1f, $"came out at {x},{z}, went in at {from}");
        }
        using GameClient b = await JoinAsync("itarenaway2");
        GameClient a = await JoinAsync("itarenaway1");
        try
        {
            ArenaDirectory.PrepSeconds = 6;
            (float X, float Z) from = await EnterAsync(a, b);
            int opponent = OnServer(s => s.ObjectId, b);
            Assert.Contains(SelectionFunction.ForceAttack, OnServer(s => s.SelectionFunctionsFor(World.Sessions.First(o => o.ObjectId == opponent)).ToList(), a));
            a.Interact(opponent);
            Assert.True(await HearAsync(a, "The fight has not begun yet"), "no word about the preparation");
            for (int left = 5; left > 0; left--) Assert.True(await HearAsync(a, $"The fight begins in {left} s."), $"{left} was not called");
            Assert.True(await HearAsync(a, "Fight!"), "the start was not called");
            a.Interact(opponent);
            Assert.True(await a.PumpUntilAsync(() => OnServer(s => s.AutoAttackTarget, a) == opponent, Wait), "no attack after the start");

            OnServer(s => { s.ReturnHome(); return 0; }, a);
            Assert.True(await a.PumpUntilAsync(() => a.World.SceneId == manager.Scene, Wait), "Return home did not lead back");
            AssertBack(a, from);
            await b.PumpUntilAsync(() => b.World.SceneId == manager.Scene, Wait);

            from = await EnterAsync(a, b);
            a.Dispose();
            Assert.True(await b.PumpUntilAsync(() => b.World.SceneId == manager.Scene, TimeSpan.FromSeconds(30)), "B still in the arena");
            a = await JoinAsync("itarenaway1");
            AssertBack(a, from);
        }
        finally
        {
            ArenaDirectory.PrepSeconds = prep;
            a.Dispose();
        }
    }

    [Client070InstallFact]
    public async Task A_guild_founds_develops_and_levels_up_a_colony()
    {
        GuildRules guildRules = Data.Rules.Guild;
        (int level, int fee, bool supporters) = (guildRules.FounderSkillLevel, guildRules.CreationFee, guildRules.RequireSupporters);
        ColonyRules rules = ColonyDirectory.Of(Context).Rules;
        Dictionary<string, int> materials = rules.Levels[0].Materials;
        try
        {
            guildRules.FounderSkillLevel = 1;
            guildRules.CreationFee = 1000;
            guildRules.RequireSupporters = false;
            using GameClient client = await JoinAsync("itcolony");
            client.Say("/money 500000");
            await Pump(client, 400);
            lock (World.Sync) GuildDirectory.OfferCreation(Session(client), 0);
            await Pump(client);
            client.Command("CreateCons ItColonists 3 Test\u0003guild");
            Assert.True(await HearAsync(client, "You founded the guild ItColonists"), "guild not founded");
            ColonyDirectory colonies = ColonyDirectory.Of(Context);
            Assert.Equal(4, rules.Styles.Count);
            Assert.Equal(33, rules.Sites.Count);
            Assert.Equal(10, rules.Levels.Count);

            // A level-5 guild, the Discovery Captain's quest and the Cornerstone.
            string refusal = OnServer(s => colonies.Found(s, 3, 0, "Fort Test"), client);
            Assert.Contains("level 5", refusal);
            OnServer(s => GuildDirectory.Find(Context, "ItColonists")!.Level = 5, client);
            Assert.Contains("Discovery Captain", OnServer(s => colonies.Found(s, 3, 0, "Fort Test"), client));
            OnServer(s => s.Character.CompletedQuests.Add(new QuestProgress { Id = rules.Quest }), client);
            Assert.Contains("Cornerstone", OnServer(s => colonies.Found(s, 3, 0, "Fort Test"), client));
            OnServer(s => Assert.True(s.GiveItem(rules.Cornerstone, 1)), client);
            Assert.Contains("is founded", OnServer(s => colonies.Found(s, 3, 0, "Fort Test"), client));
            ColonyRecord colony = colonies.Find("Fort Test")!;
            Assert.Equal((3, 0, 1), (colony.Style, colony.Level, colony.Site));
            Assert.Equal(0, OnServer(s => s.OwnedAnywhereOf(rules.Cornerstone), client));

            // Visiting puts the guild into its own copy of the style's stage-0 scene.
            OnServer(s => colonies.Visit(s, colony), client);
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1703001, Wait), "not in the colony");
            Assert.NotEqual(0, OnServer(s => s.Copy, client));
            Assert.Contains(Data.Npcs.Values, n => n.Scene == 1703001 && n.Name == "Construction Minister");
            // the minimap ribbon and the city name come from the colony record (the client data names no colony scene)
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneText("Name") == "Fort Test", Wait), $"colony scene name '{client.World.SceneText("Name")}'");
            Assert.Equal("Fort Test", client.World.SceneText("CityName"));

            // Levelling: fund, indices, materials and the 30-minute cooling time.
            rules.Levels[0].Materials = new Dictionary<string, int> { ["IDName_CJ002053"] = 2 };
            OnServer(s =>
            {
                s.SetMoney(10_000_000);
                Assert.Contains("fund", colonies.Donate(s, 2_000_000));
                // Indices grow with level 12 colony materials, not silver (research-070 secD #2).
                Assert.Contains("not with silver", colonies.Develop(s, "Military", 10_000));
                Assert.True(s.GiveItem("CJ002243", 10) && s.GiveItem("CJ002248", 2) && s.GiveItem("CJ002253", 2));
                Assert.Contains("Military index", colonies.Deliver(s, "CJ002243", 10));
                Assert.Contains("Industry index", colonies.Deliver(s, "CJ002248", 2));
                Assert.Contains("Collection index", colonies.Deliver(s, "CJ002253", 2));
                colony.Indices["Commerce"] = 2;
                Assert.True(s.GiveItem("IDName_CJ002053", 2));
                Assert.Contains("deliver 2", colonies.Deliver(s, "IDName_CJ002053", 5));
                Assert.Contains("Residual", colonies.LevelUp(s));
                colonies.SkipCooling(colony, 31);
                Assert.Contains("level 1 port", colonies.LevelUp(s));
            }, client);
            Assert.Equal((1, 1, 1703002), (colony.Level, colony.DevelopmentPoints, colonies.SceneOf(colony)));
            Assert.Contains("closed to outsiders", OnServer(s => colonies.Lock(s, true), client));
            Assert.True(colony.Locked);

            // Talents spend development points; the tax takes a share of the members' purchases; a siege won by the
            // attackers plunders the fund (docs/systems-070.md).
            Assert.Contains("Military talent 1", OnServer(s => colonies.Talent(s, "Military"), client));
            Assert.Contains("No development point", OnServer(s => colonies.Talent(s, "Industry"), client));
            Assert.Contains("collects 5 %", OnServer(s => colonies.SetTax(s, 5), client));
            long fund = colony.Fund;
            OnServer(s => colonies.CollectTax(s, 100_000), client);
            Assert.Equal(fund + 5_000, colony.Fund);
            Assert.Contains("own colony", OnServer(s => colonies.DeclareSiege(s, "Fort Test"), client));
            lock (World.Sync)
            {
                fund = colony.Fund;
                colony.Besieger = "Raiders";
                colony.SiegeEnds = GameClock.UnixSeconds - 1;
                colony.SiegeAttackerKills = 3;
                colony.SiegeDefenderKills = 1;
                colonies.Tick();
            }
            Assert.True(await HearAsync(client, "wins the siege of Fort Test"), "no siege result");
            Assert.Equal(fund - fund * ColonyDirectory.SiegePlunderPercent / 100, colony.Fund);
            Assert.Equal("", colony.Besieger);
        }
        finally
        {
            guildRules.FounderSkillLevel = level;
            guildRules.CreationFee = fee;
            guildRules.RequireSupporters = supporters;
            rules.Levels[0].Materials = materials;
        }
    }

    // ---------------------------------------------------------------- 5. New World ports

    [Client070InstallFact]
    public void New_world_ports_trade_their_own_goods_at_the_top_band()
    {
        string[] places = { "Seward", "Cruz", "Salinas", "Magellan Supply Station", "San Francisco", "San Diego" };
        using var economy = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.GeneratedFolder, "economy.json")));
        using var yards = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.GeneratedFolder, "shipyards.json")));
        foreach (string place in places)
        {
            var port = economy.RootElement.GetProperty("Ports").EnumerateArray().Single(p => p.GetProperty("Place").GetString() == place);
            Assert.Equal(6, port.GetProperty("Tier").GetInt32());
            Assert.Equal(1000003, port.GetProperty("Map").GetInt32());
            Assert.True(port.GetProperty("Produces").EnumerateObject().Count() >= 4, place + " sells too few goods");
            var yard = yards.RootElement.GetProperty("Ports").EnumerateArray().Single(p => p.GetProperty("Place").GetString() == place);
            Assert.Equal(8, yard.GetProperty("MaxTier").GetInt32());
            int scene = Data.Npcs.Values.First(n => n.Name == "Shipyard Boss" && Data.Monsters.Count > 0 && n.Scene / 1000 == 1603
                && economy.RootElement.GetProperty("Ports").EnumerateArray().Any(p => p.GetProperty("Place").GetString() == place
                    && p.GetProperty("Groups").EnumerateArray().Any(g => g.GetInt32() == 1603))).Scene;
            Assert.True(scene > 0);
        }
        // The goods the wiki gives these ports (those the 0.70 client has: Picea, Reindeer Antlers and King Salmon came later).
        NpcDefinition seward = Data.Npcs.Values.Single(n => n.Scene == 1603001 && n.Name == "Trader");
        Assert.Contains(seward.Shop![21], key => Data.NameOf(key) == "Hide");
        NpcDefinition sanDiego = Data.Npcs.Values.Single(n => n.Scene == 1603012 && n.Name == "Trader");
        Assert.Contains(sanDiego.Shop![21], key => Data.NameOf(key) == "Emerald");
    }

    // ---------------------------------------------------------------- playthrough fixes

    [Client070InstallFact]
    public async Task Hurricane_doors_are_placed_arrivals_are_walkable_and_the_sea_arena_is_sailed()
    {
        using GameClient client = await JoinAsync("ithurdoor");
        await GoAsync(client, 1601002);
        foreach (SceneLink door in Links.Links.Where(l => l.Scene == 1601002 && l.TargetScene / 10 == 160102))
        {
            Assert.True(await client.PumpUntilAsync(() => client.World.Find(door.Id) is { } e && Math.Abs(e.X - door.X) < 0.5f && Math.Abs(e.Z - door.Z) < 0.5f, Wait),
                $"door {door.Name} not placed at its link");
        }
        // GM /go puts the player into a personal copy; each floor's arrival lies on the walk grid.
        OnServer(s => SetSkill(s, "SKILL_HAND", 95), client);
        OnServer(s => Assert.True(s.GiveItem("Prop00017", 1)), client);
        Assert.True(await UseLinkAsync(client, 1601002, 1601020));
        OnServer(s => Assert.True(s.MovementGrid!.IsWalkable(s.Mover!.Now().X, s.Mover.Now().Z), "arrival in 1601020 off the walk grid"), client);
        int copy = OnServer(s => s.Copy, client);
        lock (World.Sync) World.Monster(InstanceDirectory.Of(Context).BossOf(1601020)!, copy).Dead = true;
        Assert.True(await UseLinkAsync(client, 1601020, 1601002));
        Assert.True(await UseLinkAsync(client, 1601002, 1601021));
        OnServer(s => Assert.True(s.MovementGrid!.IsWalkable(s.Mover!.Now().X, s.Mover.Now().Z), "arrival in 1601021 off the walk grid"), client);
        // The Sea Battle Arena is a sea scene: /go arrives with a ship.
        await GoAsync(client, ArenaDirectory.SeaArena);
        Assert.True(OnServer(s => s.AtSea, client), "walking in the Sea Battle Arena");
    }
}
