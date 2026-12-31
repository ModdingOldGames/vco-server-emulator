using OpenVCO.Client;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The Reborn quest chains (data/game/research-070/reborn-chains.json, docs/design/quest-gaps.md): every chain is completable
/// by the server's check, its rewards stay on the gear curve, its quest EXP stays inside the band budget, and a population bot
/// plays every step of it on the fast simulated clock (talks, deliveries, sea and land kills, quest-drop evidence, the named
/// captains). 0.70 data (VCO_CLIENT_PATH = the 0.70 install).
/// </summary>
[Collection("server")]
public sealed class RebornChainTests
{
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public RebornChainTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private void Say(string line)
    {
        try { _output.WriteLine(line); } catch (InvalidOperationException) { }
    }

    /// <summary>First step of each chain, the vocation level the bot plays it at, and the chain's quest EXP budget
    /// (PROFESSION + skill rewards, docs/design/quest-gaps.md "Budgets").</summary>
    public static TheoryData<int, int, long> Chains => new()
    {
        { 990101, 18, 1_000_000 },     // The Agia Eleni: sea-battle ladder before main quest 1051 (vocation 8-18)
        { 990501, 34, 3_200_000 },     // The Pillars of Hercules: Gibraltar, tier 3 -> 4 (25-35)
        { 990201, 85, 11_000_000 },    // The Assayer: jewellery 43-83
        { 990301, 101, 30_000_000 },   // The Wokou Ledger: 101-110 gear
        { 990401, 115, 40_000_000 },   // The Treasure Fleet's Chart: 111-120 gear
        { 990601, 100, 20_000_000 },
        { 990701, 118, 8_000_000 },   // The Storm Coast: the level-120 set's patterns   // The Order of the Dragon: the Dragon set's patterns, 96-100
    };

    private static List<QuestDefinition> Chain(QuestBook book, int first)
    {
        var chain = new List<QuestDefinition> { book.Find(first)! };
        while (chain[^1].Next is var next and > 0 && next < 1_000_000 && book.Find(next) is { Category: "Reborn" } q) chain.Add(q);
        return chain;
    }

    private static async Task<EmbeddedServer> StartAsync()
    {
        string work = TestFolders.New("reborn");
        Directory.CreateDirectory(work);
        string root = TestEnvironment.RepositoryRoot;
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.ListPort = 0;
        settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.PlayerBots.Count = 0;
        settings.SeaCombat.Encounters = false;
        settings.AccountsFile = Path.Combine(work, "accounts.json");
        settings.GuildsFile = Path.Combine(work, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(work, "none.json");
        settings.Logging.File = Path.Combine(work, "emulator.log");
        settings.Population.Enabled = true;
        settings.Population.FullBots = false;
        settings.Population.MinBotsAroundPlayer = 0;
        settings.Population.InitialAgeDaysMax = 0;
        settings.Population.TickMilliseconds = 600_000;
        settings.Population.Seed = 7474;
        settings.Population.Guilds = false;
        settings.Population.Size = 4;
        return await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false });
    }

    [ClientInstallTheory]
    [MemberData(nameof(Chains))]
    public void A_chain_is_offered_completable_and_inside_its_budget(int first, int level, long budget)
    {
        var settings = _fixture.Server!.Context.Settings;
        QuestBook book = QuestBook.For(settings);
        List<QuestDefinition> chain = Chain(book, first);
        Assert.True(chain.Count >= 4, $"{first}: only {chain.Count} steps");
        foreach (QuestDefinition q in chain)
        {
            Assert.False(book.IsHidden(q.Id), $"{q.Id} '{q.Name}' is hidden (QuestCompletability)");
            Assert.True(q.Offer.Length > 80 && q.Done.Length > 40 && q.Journal.Length > 20, $"{q.Id}: every step has real dialogue");
            Assert.True(q.MinLevel <= level, $"{q.Id}: gate {q.MinLevel} above the chain's level {level}");
        }
        long exp = chain.Sum(q => (long)q.Experience + q.SkillRewards.Values.Sum(v => (long)v));
        Say($"{first}: {chain.Count} steps, {exp:N0} quest EXP (budget {budget:N0})");
        Assert.True(exp <= budget, $"{first}: {exp:N0} quest EXP over the budget {budget:N0}");
        // no kill step asks for a pile of ships: varied steps replace the grind instead of adding to it
        Assert.All(chain.Where(q => q.Kind == QuestKind.Kill), q => Assert.True(q.Count <= 10, $"{q.Id}: {q.Count} kills"));
        Assert.True(chain.Select(q => q.Kind).Distinct().Count() >= 3, $"{first}: fewer than three kinds of objective");
        // owner 2026-12-23: the chains are not mostly sea fights; boardings and digs are steps of their own
        Assert.True(chain.Count(q => q.Kind == QuestKind.Kill) * 2 <= chain.Count, $"{first}: mostly kill steps");
        Assert.Contains(chain, q => q.Kind is QuestKind.Board or QuestKind.Dig);
    }

    /// <summary>Coordinator 2026-12-23: the step between the level-95 gear (about 1,000 HP from the pieces) and the Dragon armour
    /// (3,000-5,000 with its worn HP): a hat of level 95 for each armour line, unisex like the other Reborn pieces, about +1,150 HP,
    /// sewn with a pattern from mine silver that the ordinary monsters of Hurricane floor 1 drop always (tradeable, no quest).</summary>
    [Client070InstallFact]
    public void The_level_95_hats_are_sewn_from_Hurricane_mine_silver()
    {
        var settings = _fixture.Server!.Context.Settings;
        RecipeBook recipes = RecipeBook.For(settings);
        string[] hats = ["OVR511", "OVR512", "OVR513", "OVR514"];
        Assert.Equal(["SKILL_HAND", "SKILL_SEABATTLE", "SKILL_NAVIGATE", "SKILL_SPEECHCRAFT"], hats.Select(h => ItemCatalog.Text(h, "NeedSkill")).ToArray());
        foreach (string hat in hats)
        {
            Assert.Equal("Hat", ItemCatalog.Text(hat, "GoodsType"));
            Assert.Equal(95, ItemCatalog.Number(hat, "NeedSkillLevel"));
            Assert.InRange(ItemCatalog.Number(hat, "AddMaxHP"), 1000, 1200);
            Assert.InRange(ItemCatalog.Number(hat, "AddDF"), 50, 94);   // over the Admiral caps, under the Black Dragon helmet with its worn DF
            Assert.True(ItemCatalog.Number(hat, "WearModel") > 0 && ItemCatalog.Number(hat, "WearModelF") > 0, hat + ": fallback models");
            Assert.False(_fixture.Server.Context.Data.Buffs.ItemSkills.ContainsKey(hat), hat + ": no worn skill of its Like article");
            RecipeDefinition made = Assert.Single(recipes.All, r => r.Name == hat);
            Assert.Equal("OVR502", made.Drawing);
            Assert.Contains(made.Ingredients, i => i.Name == "OVR501");
        }
        Assert.Equal(hats, recipes.TaughtBy("OVR502").Select(r => r.Name).OrderBy(n => n).ToArray());
        Assert.NotEqual(13, ItemCatalog.Number("OVR501", "ItemType"));   // a material, not a quest article: it can be sold and traded
        GameplayData gameplay = GameplayData.For(settings);
        var monsters = _fixture.Server.Context.Data.Monsters.Values;
        List<LootDrop> floor = gameplay.LootFor(monsters.First(m => m.Scene == 1601020 && m.Name == "Golden pirate mineworker"));
        // floor 1 only: the deeper floors share its 0.70 table, but not the silver
        Assert.DoesNotContain(monsters.Where(m => m.Scene is 1601021 or 1601025), m => gameplay.LootFor(m).Any(d => d.Item == "OVR501"));
        Assert.All(monsters.Where(m => m.Scene == 1601020 && m.Boss.Length == 0), m => Assert.Contains(gameplay.LootFor(m), d => d.Item == "OVR501"));
        Assert.Contains(floor, d => d.Item == "OVR501" && d.ChancePercent > 0);
        Assert.Contains(floor, d => d.Item == "OVR502" && d.ChancePercent > 0);
        // the solo way: the samurai of the Shogun's Residence, rarer (InstanceBalanceTests.A_level_95_captain_alone_hunts_a_hat_in_four_to_six_hours)
        foreach (string samurai in new[] { "Mountain Samurai", "Forest Samurai", "Wind Samurai" })
        {
            List<LootDrop> loot = gameplay.LootTables["research:" + samurai];
            Assert.True(loot.Single(d => d.Item == "OVR501").ChancePercent < floor.Single(d => d.Item == "OVR501").ChancePercent, samurai);
            Assert.Contains(loot, d => d.Item == "OVR502");
        }
    }

    /// <summary>Owner option A (2026-12-23): the level-120 Storm-Coast set. Its patterns come from the solo chain 990701 (and, rarely,
    /// from floors 4-5); its materials only from the ordinary monsters of Hurricane floors 2-5 (no floor 6, no single boss drop, no
    /// limit). Tradeable, no worn skill (no +200 DF). A party of five clears floors 2-5 in about 2.3 h of the 3 h copy; one full set
    /// for each of the five asks for a few such runs, so the set is a long group goal and not a lucky drop.</summary>
    [Client070InstallFact]
    public void The_level_120_set_is_crafted_from_Hurricane_floor_materials_and_the_Storm_Coast_patterns()
    {
        var settings = _fixture.Server!.Context.Settings;
        RecipeBook recipes = RecipeBook.For(settings);
        string[] weapons = ["OVR601", "OVR602", "OVR603", "OVR604"], bodies = ["OVR621", "OVR622", "OVR623", "OVR624"], hats = ["OVR631", "OVR632", "OVR633", "OVR634"];
        Assert.Equal(["SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT"], weapons.Select(w => ItemCatalog.Text(w, "NeedSkill")).ToArray());
        string[] lines = ["SKILL_HAND", "SKILL_SEABATTLE", "SKILL_NAVIGATE", "SKILL_SPEECHCRAFT"];
        Assert.Equal(lines, bodies.Select(b => ItemCatalog.Text(b, "NeedSkill")).ToArray());
        Assert.Equal(lines, hats.Select(h => ItemCatalog.Text(h, "NeedSkill")).ToArray());
        foreach ((string[] set, string pattern) in new[] { (weapons, "OVR711"), (bodies, "OVR712"), (hats, "OVR713") })
        {
            Assert.Equal(set, recipes.TaughtBy(pattern).Select(r => r.Name).OrderBy(n => n).ToArray());
            foreach (string piece in set)
            {
                Assert.Equal(120, ItemCatalog.Number(piece, "NeedSkillLevel"));
                Assert.True(ItemCatalog.Number(piece, "WearModel") > 0 && ItemCatalog.Number(piece, "WearModelF") > 0, piece + ": fallback models");
                Assert.False(_fixture.Server.Context.Data.Buffs.ItemSkills.ContainsKey(piece), piece + ": no worn skill of its Like article");
                Assert.Contains(Assert.Single(recipes.All, r => r.Name == piece).Ingredients, i => i.Name == "OVR703");
            }
        }
        // the 120 body keeps the trade of the reborn bodies: more HP, less DF than the Superior bodies (quest 877) and their +200 DF
        Assert.All(bodies, b => Assert.True(ItemCatalog.Number(b, "AddDF") < 253 + 200 && ItemCatalog.Number(b, "AddMaxHP") > 3000, b));
        foreach (string article in new[] { "OVR701", "OVR702", "OVR703", "OVR711", "OVR712", "OVR713" })
            Assert.NotEqual(13, ItemCatalog.Number(article, "ItemType"));   // tradeable, not a quest article
        // the chain hands out all three patterns, no step of it needs the copy
        QuestBook book = QuestBook.For(settings);
        var chain = Chain(book, 990701);
        Assert.Equal(["OVR711", "OVR712", "OVR713"], chain.SelectMany(q => q.RewardItems).Select(i => i.Name).Where(n => n.StartsWith("OVR7", StringComparison.Ordinal)).OrderBy(n => n).ToArray());
        GameplayData gameplay = GameplayData.For(settings);
        var monsters = _fixture.Server.Context.Data.Monsters.Values.Where(m => m.Boss.Length == 0 && m.SummonedBy.Length == 0).ToList();
        double Expected(string item, params int[] scenes) => monsters.Where(m => scenes.Contains(m.Scene))
            .Sum(m => gameplay.LootFor(m).Where(d => d.Item == item).Sum(d => d.ChancePercent / 100.0 * Math.Max(1, d.Amount)));
        foreach (string item in new[] { "OVR701", "OVR702", "OVR703", "OVR711" })
            Assert.Equal(0, Expected(item, 1601020, 1601025));
        double hide = Expected("OVR701", 1601021), iron = Expected("OVR702", 1601022), gold = Expected("OVR703", 1601023, 1601024);
        int Need(string item) => new[] { weapons[0], bodies[0], hats[0] }.Sum(p => recipes.All.Single(r => r.Name == p).Ingredients.Where(i => i.Name == item).Sum(i => i.Amount));
        double runs = new[] { Need("OVR701") * 5 / hide, Need("OVR702") * 5 / iron, Need("OVR703") * 5 / gold }.Max();
        Say($"one Hurricane run (floors 2-5): {hide:F1} hides, {iron:F1} war-iron, {gold:F1} gold; a full set each for a party of five: {runs:F1} runs, about {runs * 2.3:F0} h");
        Assert.InRange(runs, 3, 10);
    }

    [Client070InstallFact]
    public void The_Dragon_set_is_crafted_from_quest_patterns_without_refined_inputs_and_stays_under_the_101_gear()
    {
        var settings = _fixture.Server!.Context.Settings;
        RecipeBook recipes = RecipeBook.For(settings);
        QuestBook book = QuestBook.For(settings);
        List<QuestDefinition> chain = Chain(book, 990601);
        var patterns = chain.SelectMany(q => q.RewardItems).Select(r => r.Name).Where(n => n.StartsWith("OVR2", StringComparison.Ordinal)).ToList();
        Assert.Equal(5, patterns.Distinct().Count());
        // the 101 gear (Reborn OVR, docs/design/quest-gaps.md): every Dragon piece is below the weakest of its slot
        var ovr101 = ItemCatalog.Names.Where(n => n.StartsWith("OVR0", StringComparison.Ordinal) && ItemCatalog.Number(n, "NeedSkillLevel") == 101).ToList();
        int Below(string type, string stat) => ovr101.Where(n => ItemCatalog.Text(n, "GoodsType") == type).Min(n => ItemCatalog.Number(n, stat));
        string[] weapons = [.. Enumerable.Range(11, 5).Concat(Enumerable.Range(26, 5)).Concat(Enumerable.Range(41, 5)).Concat(Enumerable.Range(56, 5)).Select(i => $"IDName_XZB0000{i:D2}")];
        string[] wear = [.. Enumerable.Range(1081, 20).Select(i => $"IDName_XZB00{i}")];
        foreach (string item in weapons.Concat(wear))
        {
            string type = ItemCatalog.Text(item, "GoodsType") ?? "";
            int need = Math.Max(ItemCatalog.Number(item, "NeedSkillLevel"), ItemCatalog.Number(item, "NeedAnySkillLevel"));
            Assert.InRange(need, 96, 100);
            if (type is "Clothes" or "Hat") Assert.True(ItemCatalog.Number(item, "AddDF") < Below(type, "AddDF"), $"{item}: defence {ItemCatalog.Number(item, "AddDF")} not under the 101 {type}");
            else Assert.True(ItemCatalog.Number(item, "AddAT") < Below(type, "AddAT"), $"{item}: attack {ItemCatalog.Number(item, "AddAT")} not under the 101 {type}");
            var made = recipes.All.Where(r => r.Name == item).ToList();
            Assert.True(made.Count == 1, $"{item}: {made.Count} recipes");
            Assert.Contains(made[0].Drawing, patterns);
            Assert.DoesNotContain(made[0].Ingredients, i => (_fixture.Server.Context.Data.Strings.GetValueOrDefault(i.Name) ?? "").StartsWith("Refined", StringComparison.Ordinal));
            Assert.Contains(made[0].Ingredients, i => i.Name == "IDName00013026");   // Horn of Palladium: the Imperial Mausoleum's guardian beasts
        }
        // the 0.70 per-weapon drawing the sea bosses drop still teaches its own weapon (no dead loot), and only that one
        var bossDrawing = recipes.TaughtBy("IDName_XDJ001050").Select(r => r.Name).ToList();
        Assert.Equal(["IDName_XZB000012"], bossDrawing);
        // the chain is a goal, not a gift: a boarding, a dig, a grade 6 discovery and the Black Sea flagship
        Assert.Contains(chain, q => q.Kind == QuestKind.Board);
        Assert.Contains(chain, q => q.Kind == QuestKind.Dig);
        Assert.Contains(chain, q => q.Kind == QuestKind.Discovery);
        Assert.Contains(chain, q => q.Kind == QuestKind.Kill && q.TargetName.Contains("Flagship", StringComparison.Ordinal));
    }

    [Client070InstallFact]
    public async Task A_dig_step_wakes_its_guardians_then_digs_up_the_find_for_the_journal()
    {
        EmbeddedServer server = _fixture.Server!;
        QuestDefinition dig = QuestBook.For(server.Context.Settings).Find(990603)!;
        Assert.Equal(QuestKind.Dig, dig.Kind);
        TreasureSpot spot = TreasureBook.For(server.Context.Settings).Spots[dig.Spot];
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, GamePort = 0, Account = "itquestdig", Password = "secret" });
        await client.JoinAsync("Itquestdig");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        client.Say("/go " + spot.Scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == spot.Scene && client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not at the dig");
        ClientSession session = Locked(server, () => server.Context.World.FindPlayer("Itquestdig")!);
        Locked(server, () => { session.Character.Quests.Add(new QuestProgress { Id = dig.Id }); return 0; });
        // the journal links the cross (the tracker line and auto-path of a hunt)
        string site = Locked(server, () => session.DigSiteName(dig));
        Assert.StartsWith("marked spot", site);
        client.Say(FormattableString.Invariant($"/tp {spot.X + 15f} {spot.Z}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        // away from the cross: a hint, no find
        Assert.True(Locked(server, () => session.TreasureExplore(true)));
        Assert.Equal(0, Locked(server, () => session.Character.Quests.First(q => q.Id == dig.Id).Count));
        client.Say(FormattableString.Invariant($"/tp {spot.X} {spot.Z}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Assert.True(Locked(server, () => session.TreasureExplore(true)));
        if (spot.Guarded)
        {
            int alive = Locked(server, () => server.Context.World.TreasureGuardiansAlive(spot, session.Copy));
            Assert.True(alive > 0, "the guardians did not wake");
            Say($"spot {spot.Id}: {alive} guardian(s) woke");
            Assert.Equal(0, Locked(server, () => session.Character.Quests.First(q => q.Id == dig.Id).Count));
            Locked(server, () =>
            {
                foreach (var guard in server.Context.Data.Monsters.Values.Where(m => m.SummonedBy == spot.GuardianKey && m.Scene == spot.Scene))
                {
                    Say($"guardian {guard.Name} L{guard.Level}");
                    server.Context.World.Monster(guard, session.Copy).Dead = true;
                }
                return 0;
            });
            Assert.True(Locked(server, () => session.TreasureExplore(true)));
        }
        Assert.Equal(1, Locked(server, () => session.Character.Quests.First(q => q.Id == dig.Id).Count));
        Assert.True(Locked(server, () => session.Owned(dig.Item)) > 0, "the find is not in the bag");
    }

    /// <summary>In-game check 2026-12-23: the Storm Coast 3/5 cross in Seville City lies in a Timber Felling District, and the
    /// magnifier (Search) answered "You need the Timber-felling skill" instead of digging. At a cross it digs first.</summary>
    [Client070InstallFact]
    public async Task The_magnifier_digs_a_quest_cross_that_lies_in_a_gathering_district()
    {
        EmbeddedServer server = _fixture.Server!;
        QuestDefinition dig = QuestBook.For(server.Context.Settings).Find(990703)!;
        TreasureSpot spot = TreasureBook.For(server.Context.Settings).Spots[dig.Spot];
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, GamePort = 0, Account = "itquestdig2", Password = "secret" });
        await client.JoinAsync("Itquestdigb");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        client.Say("/go " + spot.Scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == spot.Scene && client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not at the dig");
        ClientSession session = Locked(server, () => server.Context.World.FindPlayer("Itquestdigb")!);
        Locked(server, () => { session.Character.Quests.Add(new QuestProgress { Id = dig.Id }); return 0; });
        client.Say(FormattableString.Invariant($"/tp {spot.X} {spot.Z}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Assert.True(Locked(server, () => session.AtACross()), "not at the cross");
        client.Command("Search");
        Assert.True(await client.PumpUntilAsync(() => Locked(server, () => session.Character.Quests.First(q => q.Id == dig.Id).Count) == 1, TimeSpan.FromSeconds(5)),
            "the magnifier did not dig the cross");
    }

    [Client070InstallFact]
    public void Reborn_gear_stays_on_the_curve()
    {
        Assert.NotNull(_fixture.Server);
        // Owner rule (2026-12-23, quest-gaps.md "The curve 95-120"): each 101 and 111 piece is a small, clear step over the best
        // 0.70 piece of its kind (Golden Dragon weapons with their +35, Black Dragon helmet, Golden Dragon body with its worn HP),
        // on a smooth way to the level-120 set: at least that piece, at most a few per cent over the step before.
        // Min/Max: attack of a weapon, defence of a body or hat
        (string Type, int Req, int Min, int Max, int MinHp, int MaxHp)[] caps =
        [
            ("Sword", 101, 274, 295, 511, 560), ("Falchion", 101, 297, 320, 511, 560),
            ("Axe", 101, 325, 350, 511, 560), ("Gun", 101, 358, 385, 511, 560),
            ("Sword", 111, 289, 310, 537, 590), ("Falchion", 111, 313, 335, 537, 590),
            ("Axe", 111, 342, 365, 537, 590), ("Gun", 111, 377, 400, 537, 590),
            ("Clothes", 101, 212, 280, 3030, 3250), ("Clothes", 111, 224, 295, 3180, 3400),
            ("Hat", 101, 94, 102, 2138, 2300), ("Hat", 111, 99, 108, 2245, 2400),
            // the level-120 Storm-Coast set (Hurricane floors 2-5, quest chain 990701)
            // about x1.20 of the Golden Dragon weapons (274/297/325/358 with their worn AT), x1.09 of the 111 weapons
            ("Sword", 120, 302, 340, 562, 620), ("Falchion", 120, 328, 370, 562, 620),
            ("Axe", 120, 359, 405, 562, 620), ("Gun", 120, 395, 445, 562, 620),
            ("Clothes", 120, 234, 330, 3330, 3600), ("Hat", 120, 104, 120, 2350, 2550),
        ];
        HashSet<string> roads = [.. OverlandBook.For(_fixture.Server!.Settings).Trips.SelectMany(trip => trip.Pieces.Select(p => p.Item).Concat(trip.Gear.Select(g => g.Item)))];
        var reborn = ItemCatalog.Names.Where(n => n.StartsWith("OVR", StringComparison.Ordinal) && ItemCatalog.Number(n, "ItemType") == 10 && ItemCatalog.Number(n, "NeedSkillLevel") >= 101
            && !roads.Contains(n)).ToList(); // the pieces of the expeditions have a ceiling of their own (OverlandBalanceTests)
        Assert.Equal(36, reborn.Count);
        foreach (string item in reborn)
        {
            string type = ItemCatalog.Text(item, "GoodsType") ?? "";
            int req = ItemCatalog.Number(item, "NeedSkillLevel");
            var cap = caps.Single(c => c.Type == type && c.Req == req);
            int at = ItemCatalog.Number(item, "AddAT"), df = ItemCatalog.Number(item, "AddDF"), hp = ItemCatalog.Number(item, "AddMaxHP");
            bool armour = type is "Clothes" or "Hat";
            if (!armour) Assert.True(at >= cap.Min && at <= cap.Max, $"{item}: attack {at} outside {cap.Min}-{cap.Max}");
            if (armour) Assert.True(df >= cap.Min && df <= cap.Max, $"{item}: defence {df} outside {cap.Min}-{cap.Max}");
            Assert.True(hp >= cap.MinHp && hp <= cap.MaxHp, $"{item}: HP {hp} outside {cap.MinHp}-{cap.MaxHp}");
            Assert.True(ItemCatalog.Number(item, "WearModel") > 0, $"{item}: no fallback model");
            Assert.True(ItemCatalog.Number(item, "DFGMax") >= 1000, $"{item}: durability placeholder");
        }
    }

    [ClientInstallTheory]
    [Trait("Category", "Slow")]
    [MemberData(nameof(Chains))]
    public async Task A_population_bot_plays_the_chain_on_the_fast_clock(int first, int level, long budget)
    {
        _ = budget;
        await using EmbeddedServer server = await StartAsync();
        BotPopulation population = server.Population!;
        QuestBook book = QuestBook.For(server.Context.Settings);
        List<QuestDefinition> chain = Chain(book, first);
        PopulationBot bot;
        CharacterRecord record;
        lock (server.Context.World.Sync)
        {
            bot = population.Bots[0];
            record = population.Record(bot)!;
            bot.Persona = "adventurer";
            record.Money = 5_000_000;
            foreach (string skill in new[] { "SKILL_SWORD", "SKILL_HAND", "SKILL_SEABATTLE", "SKILL_NAVIGATE", "SKILL_LEECHCRAFT" })
                population.Progress.SetSkillLevel(record, skill, Math.Min(120, level + 20));
            record.VocationExp = server.Context.Data.Rules.Vocation.TotalAt(level);
            // the character carries the best plain sword of its band (bare hands do not beat a dig's guardians)
            string? sword = ItemCatalog.Names.Where(n => ItemCatalog.Number(n, "Kind") == 5 && ItemCatalog.Number(n, "NeedRank") == 0
                    && ItemCatalog.Number(n, "NeedSkillLevel") is var need && need > 0 && need <= level)
                .OrderByDescending(n => ItemCatalog.Number(n, "AddAT")).FirstOrDefault();
            if (sword != null)
            {
                record.Bags ??= [];
                if (!record.Bags.TryGetValue(OpenVCO.Protocol.ViewId.Equipped, out Dictionary<int, ItemStack>? worn)) record.Bags[OpenVCO.Protocol.ViewId.Equipped] = worn = [];
                worn[0] = new ItemStack { Name = sword, Amount = 1 };
            }
            // and the best plain armour of its band: the simulator fights with the worn DF, as ComputeStats does
            foreach (int kind in new[] { 3, 4 })
                if (ItemCatalog.Names.Where(n => ItemCatalog.Number(n, "Kind") == kind && ItemCatalog.Number(n, "NeedRank") == 0
                        && ItemCatalog.Number(n, "NeedSkillLevel") is var need && need > 0 && need <= level)
                    .OrderByDescending(n => ItemCatalog.Number(n, "AddDF")).FirstOrDefault() is { } armour)
                    population.Progress.Wear(record, armour);
            // a chain that follows another (990401 after 990305) starts where its prerequisites are done
            foreach (int done in chain[0].Prerequisites) record.CompletedQuests.Add(new QuestProgress { Id = done });
            foreach (PopulationBot other in population.Bots.Skip(1)) { other.Online = false; other.NextPresenceCheck = population.Now + 864_000; other.SessionEnd = 0; }
        }
        foreach (QuestDefinition step in chain)
        {
            // a discovery is the explorer's own pursuit (BotPursuitTests); the chain step hands it in once authenticated
            if (step.Kind == QuestKind.Discovery)
                lock (server.Context.World.Sync) foreach (int id in step.Findings) { record.Discoveries.Add(id); (record.AuthenticatedDiscoveries ??= []).Add(id); }
            var at = population.World.Quests.FirstOrDefault(q => q.Quest.Id == step.Id);
            Assert.True(at.Quest != null, $"{step.Id} '{step.Name}' is not on the bots' quest board");
            for (int attempt = 0; attempt < 12 && !Locked(server, () => record.CompletedQuests.Any(q => q.Id == step.Id)); attempt++)
            {
                lock (server.Context.World.Sync)
                {
                    long now = population.Now;
                    bot.Online = true; bot.Hp = 1; bot.Clock = now;
                    bot.SessionEnd = bot.NextPresenceCheck = bot.NextErrand = bot.NextUnload = now + 6 * 3600;
                    bot.Activity = new PopulationActivity { Kind = ActivitySimulator.Quest, Scene = at.Scene, X = at.X, Z = at.Z, ToX = at.X, ToZ = at.Z, Target = step.Id.ToString(), Start = now, End = now + 60 };
                }
                population.Advance(TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(1));
            }
            bool done = Locked(server, () => record.CompletedQuests.Any(q => q.Id == step.Id));
            if (!done) foreach (string line in Locked(server, () => bot.History.TakeLast(15).ToList())) Say(line);
            Assert.True(done, $"{first}: step {step.Id} '{step.Name}' not completed by the bot");
            Say($"{step.Id} done ({step.Kind})");
        }
    }

    private static T Locked<T>(EmbeddedServer server, Func<T> read)
    {
        lock (server.Context.World.Sync) return read();
    }
}
