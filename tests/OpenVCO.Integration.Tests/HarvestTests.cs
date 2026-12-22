using OpenVCO.Bots.Autopilot;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The harvest autopilot (OpenVCO.Bots.Autopilot.HarvestBehaviour): works a district, stores the harvest at the warehouse
/// when the bag fills, replaces a worn-out tool from the warehouse, and goes back to work. The tool is worn in the weapon
/// hand while working and loses GatheringRules.ToolWear DFG per attempt; at 0 it stops working (tools are unrepairable).
/// </summary>
[Collection("server")]
public sealed class HarvestTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string ImpureMineral = "IDName00004591";
    private const string InferiorPickaxe = "IDName00003397";
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public HarvestTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private static WorldAtlas Atlas => LazyAtlas.Value;
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private World World => _fixture.Server!.Context.World;

    private void Say(string line)
    {
        try { _output.WriteLine($"{GameClock.Now:HH:mm:ss.f} {line}"); } catch (InvalidOperationException) { }
    }

    private T OnServer<T>(string name, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(World.Sessions.Single(s => s.Name == name));
    }

    [ClientInstallFact]
    public async Task Harvest_fetches_tools_from_the_warehouse_wears_them_out_and_stores_the_ore()
    {
        const string name = "Itharvest";
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itharvest", Password = "secret" });
        client.SystemMessageReceived += m => Say("[sys] " + m.Text);
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        GatheringRules rules = GameplayData.For(_fixture.Server.Settings).Gathering;
        int wear = rules.ToolWear;
        ResourceNode node = GameplayData.For(_fixture.Server.Settings).Nodes.First(n => n.Scene == 1024999 && n.Skill == "SKILL_MINING");
        try
        {
            rules.ToolWear = 50;   // the Inferior Pickaxe (DFGMax 250) lasts 5 attempts
            // learn Mining at the Athens tutor (the tutor's pickaxe goes into the bag), then level 10
            client.Say("/money 100000");
            client.Say("/go 1024001");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024001 && client.World.Self.MoveCount > 0, Wait), "not in the city");
            var tutor = _fixture.Server.Context.Data.Npcs[100];
            client.Say(FormattableString.Invariant($"/tp {tutor.X + 2f} {tutor.Z}"));
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
            client.Interact(tutor.Id);
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
            client.ChooseOption(tutor.Id, (int)DialogueAction.SkillTutor);
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
            client.Command("Skill 1 SKILL_MINING");
            var pilot = new PlayerAutopilot(client, Atlas, TestEnvironment.ClientPath, Say, seed: 3);
            Assert.True(await client.PumpUntilAsync(() => pilot.Context.See.SkillLevel("SKILL_MINING") > 0 && pilot.Context.See.CountOf(InferiorPickaxe) > 0, Wait), "Mining not learned");
            client.Say("/exp SKILL_MINING 60000");
            client.Say("/heal");
            // one spare pickaxe in the warehouse: the worn one wears out after 5 attempts and the loop fetches the spare
            OnServer(name, s => { s.Character.Warehouse[1] = new ItemStack { Name = InferiorPickaxe, Amount = 1 }; return 0; });
            client.ChooseOption(tutor.Id, DialogueAction.Bye);
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));

            pilot.Profile.Harvest.FreeSlots = Math.Max(1, (client.World.View(ViewId.BagArticle)?.Capacity ?? 18) - client.World.View(ViewId.BagArticle)!.Items.Count - 2);
            Assert.True(pilot.StartHarvest(node.Id), pilot.LastEnd);
            DateTime deadline = GameClock.UtcNow.AddSeconds(420);
            bool done = false;
            // walks and gathering on a fast game clock
            using ClockGear gear = ClockGear.WhileMoving(client, also: () => OnServer(name, s => s.Gathering));
            while (GameClock.UtcNow < deadline)
            {
                gear.Shift();
                client.Pump();
                pilot.Tick();
                if (client.World.Self.Int("SP") < 10) client.Say("/heal");
                done = OnServer(name, s => s.Character.Warehouse.Values.Any(i => i.Name == ImpureMineral) && s.Character.Warehouse.Values.All(i => i.Name != InferiorPickaxe));
                if (done && pilot.Harvest.Gathered > 0 && client.World.SceneId == node.Scene) break;
                if (pilot.Mode != AutopilotMode.Harvest) break;
                await GameClock.Delay(100);
            }
            gear.Dispose();
            Say($"harvest: {pilot.Status} / {pilot.LastEnd}; gathered {pilot.Harvest.Gathered}, stored {pilot.Harvest.Stored}");
            Assert.Equal(AutopilotMode.Harvest, pilot.Mode);
            Assert.True(done, "the ore was not stored or the spare pickaxe not taken");
            pilot.Stop();
        }
        finally
        {
            rules.ToolWear = wear;
        }
    }

    [ClientInstallFact]
    public async Task Harvest_fishes_off_Athens_sails_in_to_store_the_catch_and_sails_out_again()
    {
        const string name = "Itfisher";
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itfisher", Password = "secret" });
        client.SystemMessageReceived += m => Say("[sys] " + m.Text);
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        ResourceNode node = GameplayData.For(_fixture.Server.Settings).Nodes.First(n => n.Scene == 1024003 && n.Skill == "SKILL_HALIEUTICS");
        // learn Fishing at the Athens tutor
        client.Say("/money 100000");
        client.Say("/go 1024001");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024001 && client.World.Self.MoveCount > 0, Wait), "not in the city");
        var tutor = _fixture.Server.Context.Data.Npcs[100];
        client.Say(FormattableString.Invariant($"/tp {tutor.X + 2f} {tutor.Z}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
        client.Interact(tutor.Id);
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        client.ChooseOption(tutor.Id, (int)DialogueAction.SkillTutor);
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        client.Command("Skill 1 SKILL_HALIEUTICS");
        var pilot = new PlayerAutopilot(client, Atlas, TestEnvironment.ClientPath, Say, seed: 5);
        Assert.True(await client.PumpUntilAsync(() => pilot.Context.See.SkillLevel("SKILL_HALIEUTICS") > 0, Wait), "Fishing not learned");
        client.Say("/exp SKILL_HALIEUTICS 60000");
        client.ChooseOption(tutor.Id, DialogueAction.Bye);
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));

        // store after a few fish (they stack in one slot): the loop sails out, fishes, sails in, stores, sails out again
        pilot.Profile.Harvest.StoreAt = 3;
        Assert.True(pilot.StartHarvest(node.Id), pilot.LastEnd);
        var fish = node.Yields.Select(y => y.Item).ToHashSet();
        bool stored = false, outAgain = false;
        DateTime deadline = GameClock.UtcNow.AddSeconds(600);
        // sailing and fishing on a fast game clock
        using ClockGear gear = ClockGear.WhileMoving(client, also: () => OnServer(name, s => s.Gathering || s.FishingNetOut));
        while (GameClock.UtcNow < deadline)
        {
            gear.Shift();
            client.Pump();
            pilot.Tick();
            if (!stored) stored = OnServer(name, s => s.Character.Warehouse.Values.Any(i => fish.Contains(i.Name)));
            else if (client.World.SceneId == node.Scene) { outAgain = true; break; }
            if (pilot.Mode != AutopilotMode.Harvest) break;
            await GameClock.Delay(100);
        }
        gear.Dispose();
        Say($"harvest: {pilot.Status} / {pilot.LastEnd}; gathered {pilot.Harvest.Gathered}, stored {pilot.Harvest.Stored}");
        Assert.Equal(AutopilotMode.Harvest, pilot.Mode);
        Assert.True(stored, "no fish in the warehouse");
        Assert.True(outAgain, "did not sail out again");
        pilot.Stop();
    }

    private static bool Heard(List<string> heard, string text) { lock (heard) return heard.Any(line => line.Contains(text, StringComparison.OrdinalIgnoreCase)); }

    /// <summary>Learns a gathering skill at the Athens Skill Tutor (who hands out the tool into the bag) and levels it.</summary>
    private async Task<GameClient> GathererAsync(string name, string skill, List<string> heard)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = name.ToLowerInvariant(), Password = "secret" });
        client.SystemMessageReceived += m => { lock (heard) heard.Add(m.Text); Say("[sys] " + m.Text); };
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        client.Say("/money 100000");
        client.Say("/go 1024001");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024001 && client.World.Self.MoveCount > 0, Wait), "not in the city");
        var tutor = _fixture.Server.Context.Data.Npcs[100];
        client.Say(FormattableString.Invariant($"/tp {tutor.X + 2f} {tutor.Z}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
        client.Interact(tutor.Id);
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        client.ChooseOption(tutor.Id, (int)DialogueAction.SkillTutor);
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        client.Command("Skill 1 " + skill);
        Assert.True(await client.PumpUntilAsync(() => OnServer(name, s => s.SkillLevel(skill)) > 0, Wait), skill + " not learned");
        // a level-1 worker: from level 7 a district's Level 2 grade comes up and, without Lumber / Ore Study 2, the stroke gives
        // nothing ("collection level is too low"; BBO gathering, docs/research/bbo-deep/econ.md), so a skill raised to 7
        // felled a log in about one stroke in four and the two-log harvest ran out of time in about one run in six
        client.Say("/heal");
        client.ChooseOption(tutor.Id, DialogueAction.Bye);
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        return client;
    }

    [Client070InstallFact]
    public async Task Athens_port_has_no_timber_targets_or_harvest_destination()
    {
        var gameplay = GameplayData.For(_fixture.Server!.Settings);
        var scenes = _fixture.Server.Context.Data.Scenes;
        var spots = ClientSession.BuildGatherSpots(gameplay, scenes);
        Assert.NotEmpty(scenes.TreeTrunks(1024002)); // scenery still exists
        Assert.DoesNotContain(spots, s => s.Node.Scene == 1024002 && s.SelectState == ClientSession.TreeSelectState);
        Assert.DoesNotContain(gameplay.Nodes, n => n.Scene == 1024002 && n.Skill == "SKILL_LUMBER");
        Assert.DoesNotContain(Atlas.Nodes, n => n.Scene == 1024002 && n.Skill == "SKILL_LUMBER");
        foreach (int scene in new[] { 1024999, 1024001, 1030002, 1505002 })
        {
            Assert.Contains(spots, s => s.Node.Scene == scene && s.SelectState == ClientSession.TreeSelectState);
            Assert.Contains(Atlas.Nodes, n => n.Scene == scene && n.Skill == "SKILL_LUMBER");
        }

        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server.ListPort, Account = "itquay", Password = "secret" });
        await client.JoinAsync("Itquay");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024002 && client.World.Self.MoveCount > 0, Wait));
        client.Say("/tp 25.3 -18.2");
        Assert.True(await client.PumpUntilAsync(() =>
        {
            var pos = client.World.Self.PositionAt(GameClient.Now);
            return Math.Abs(pos.X - 25.3f) < 0.5f && Math.Abs(pos.Z + 18.2f) < 0.5f;
        }, Wait));
        Assert.Contains(client.World.Entities.Values, e => e.Category == EntityCategory.Npc);
        Assert.DoesNotContain(client.World.Entities.Values, e => e.Int("SelectState") == ClientSession.TreeSelectState);
    }

    [Client070InstallFact]
    public void Timber_targets_follow_trunks_instead_of_market_and_dock_posts()
    {
        var scenes = _fixture.Server!.Context.Data.Scenes;
        var game = GameplayData.For(_fixture.Server.Settings);
        var trees = ClientSession.BuildGatherSpots(game, scenes)
            .Where(s => s.SelectState == ClientSession.TreeSelectState).ToArray();
        bool Target(int scene, float x, float z) => trees.Any(s => s.Node.Scene == scene &&
            Math.Abs(s.X - x) < 0.5f && Math.Abs(s.Z - z) < 0.5f);

        // All eight awning supports around the Athens stalls, including the
        // nearest one to the player at (49.7, -68.9). They share tree.gm.
        foreach (var (x, z) in new[] { (51.93f, -69.67f), (48.71f, -72.91f), (54.62f, -72.39f),
            (45.58f, -76.04f), (48.35f, -78.66f), (44.35f, -82.41f), (46.15f, -80.62f), (46.33f, -84.32f) })
            Assert.False(Target(1024001, x, z), $"Athens stall at {x},{z}");
        Assert.True(Target(1024001, 53.18f, -77.19f)); // actual tree behind the stalls
        Assert.False(Target(1007001, 68.84f, -66.05f)); // London lamp
        Assert.False(Target(1030002, 53.62f, -223.37f)); // Beirut dock supports
        Assert.True(Target(1030002, 36.34f, -212.67f)); // Beirut palm
        Assert.True(Target(1508001, -604.14f, 877.29f)); // Sicily, spread wider than the trunk
        Assert.DoesNotContain(trees, s => s.Node.Scene == 1022001);
        Assert.DoesNotContain(Atlas.Nodes, n => n.Scene == 1022001 && n.Skill == "SKILL_LUMBER");
        Assert.Contains(trees, s => s.Node.Scene == 1022999); // Venice suburb
    }

    // User report: in Athens the trees could not be clicked to fell them, even with an axe in the bag, and the harvest
    // script walked to the trees and stood there.
    [ClientInstallFact]
    public void Districts_cover_the_scene_and_roll_before_skill_checks()
    {
        var gameplay = GameplayData.For(_fixture.Server!.Settings);
        var scenes = _fixture.Server.Context.Data.Scenes;
        var spots = ClientSession.BuildGatherSpots(gameplay, scenes);
        Say($"Total objects {spots.Count}, Athens suburb {scenes.TreeTrunks(1024999).Count}, city {scenes.TreeTrunks(1024001).Count}");
        Assert.True(spots[^1].Id < 930_000);
        foreach (int scene in new[] { 1024999, 1024001, 1030002 })
        {
            var trunks = scenes.TreeTrunks(scene);
            Assert.NotEmpty(trunks);
            Assert.Equal(trunks.Count, spots.Count(s => s.Node.Scene == scene && s.SelectState == ClientSession.TreeSelectState && s.Model == ClientSession.GatherMarkerModel));
        }
        var rules = gameplay.Gathering;
        foreach (var skill in new[] { "SKILL_MINING", "SKILL_LUMBER", "SKILL_HALIEUTICS" })
        {
            Assert.Equal(12000, rules.Interval(skill));
            var yields = gameplay.Nodes.First(n => n.Skill == skill && n.Scene / 1000 == 1024).Yields;
            Assert.Equal(1, GatheringRules.Sample(yields, 0).Level);
            int advanced = GatheringRules.Sample(yields, 0.8).Level;
            Assert.Equal(2, advanced);
            Assert.Equal(yields.Max(y => y.Level), GatheringRules.Sample(yields, .95).Level);
            var shares = GatheringRules.Distribution(yields).GroupBy(x => x.Yield.Level).Select(items => items.Sum(x => x.Probability));
            Assert.Equal(new[] { .60, .30, .10 }, shares);
            Assert.False(rules.CanCollect(advanced, 1, 1, 3));
            Assert.False(rules.CanCollect(advanced, 15, 1, 3));
            Assert.True(rules.CanCollect(advanced, 15, 2, 3));
            Assert.Equal(1, GatheringRules.Distribution(yields).Sum(y => y.Probability), 8);
        }
        Assert.Contains(spots, t => t.Node.Scene == 1024999 && t.Model == ClientSession.StandingTreeModel && Math.Abs(t.X - 262.4f) < 5 && Math.Abs(t.Z + 117.8f) < 5);
    }

    [ClientInstallFact]
    public async Task Clicking_a_tree_with_the_axe_in_the_bag_says_to_equip_it_and_with_the_axe_worn_fells_it()
    {
        const string name = "Itlumberclick";
        var heard = new List<string>();
        using GameClient client = await GathererAsync(name, "SKILL_LUMBER", heard);
        string axe = _fixture.Server!.Context.Data.Rules.Skills.GrantedTools["SKILL_LUMBER"];
        client.Say("/go 1024999");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024999 && client.World.Self.MoveCount > 0, Wait), "not in the Athens wild");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(800));
        List<ResourceNode> nodes = GameplayData.For(_fixture.Server.Settings).Nodes.Where(n => n.Scene == 1024999 && n.Skill == "SKILL_LUMBER").ToList();
        List<Entity> trees = client.World.Entities.Values.Where(e => e.Properties.TryGetValue("SelectState", out object? s) && Convert.ToInt32(s) == ClientSession.TreeSelectState).ToList();
        Assert.NotEmpty(trees);
        // the tree objects stand on real trunks including those outside the original areas
        IReadOnlyList<System.Numerics.Vector3> trunks = _fixture.Server.Context.Data.Scenes.TreeTrunks(1024999);
        Assert.NotEmpty(trunks);
        Assert.All(trees, tree =>
        {
            if (Math.Abs(tree.X - 263) < 1 && Math.Abs(tree.Z + 118.6f) < 1) return;
            Assert.Contains(trunks, t => MathF.Abs(t.X - tree.X) < 0.5f && MathF.Abs(t.Z - tree.Z) < 0.5f);
        });
        Assert.True(trees.Count > 16);
        Entity target = trees.MinBy(t => Math.Abs(t.X - nodes[0].X) + Math.Abs(t.Z - nodes[0].Z))!;

        // the axe only carried: the click is answered at once, the player does not walk off to stand at the tree
        Assert.True(OnServer(name, s => s.Character.Bags.Values.Any(bag => bag.Values.Any(i => i.Name == axe))), "the tutor gave no axe");
        Assert.NotEqual(1, client.World.Self.Int("ActionSet"));
        client.Say(FormattableString.Invariant($"/tp {target.X + 8f} {target.Z}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
        client.Interact(target.Id);
        Assert.True(await client.PumpUntilAsync(() => Heard(heard, "Equip your"), TimeSpan.FromSeconds(3)), "a click with the axe in the bag was not answered");
        Assert.False(OnServer(name, s => s.Gathering));

        // worn in the weapon hand: the axe stance (ActionSet 1, the axe cursor over trees) and a click fells the tree
        (int view, int slot) = new[] { ViewId.BagItems, ViewId.BagEquip, ViewId.BagArticle }
            .SelectMany(v => client.World.View(v)?.Items.Where(p => p.Value.TryGetValue("Name", out object? n) && Equals(n, axe)).Select(p => (v, p.Key)) ?? [])
            .First();
        client.UseItem(view, slot);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("ActionSet") == 1, Wait), "a worn axe does not give the axe ActionSet");
        client.Interact(target.Id);
        Assert.True(await client.PumpUntilAsync(() => Heard(heard, "You receive 1 [") || Heard(heard, "Collection Failed") || Heard(heard, "advanced resources"), TimeSpan.FromSeconds(20)), "clicking the tree with the axe worn did nothing");
        float dx = client.World.Self.X - target.X, dz = client.World.Self.Z - target.Z;
        Assert.True(MathF.Sqrt(dx * dx + dz * dz) < 4f, "the player did not walk to the tree");
    }

    [ClientInstallFact]
    public Task Harvest_fells_wood_in_the_Athens_wild_with_the_axe_from_the_bag() => HarvestWoodAsync("Itlumberjack", 0);

    [ClientInstallFact]
    public Task Harvest_fells_wood_at_the_second_Athens_timber_district() => HarvestWoodAsync("Itlumberjack2", 1);

    private async Task HarvestWoodAsync(string name, int district)
    {
        var heard = new List<string>();
        using GameClient client = await GathererAsync(name, "SKILL_LUMBER", heard);
        ResourceNode node = GameplayData.For(_fixture.Server!.Settings).Nodes.Where(n => n.Scene == 1024999 && n.Skill == "SKILL_LUMBER").OrderBy(n => n.Id, StringComparer.Ordinal).ElementAt(district);
        var wood = node.Yields.Select(y => y.Item).ToHashSet();
        var pilot = new PlayerAutopilot(client, Atlas, TestEnvironment.ClientPath, Say, seed: 7);
        Assert.True(await client.PumpUntilAsync(() => pilot.Context.See.SkillLevel("SKILL_LUMBER") > 0, Wait), "Timber felling not seen");
        Assert.True(pilot.StartHarvest(node.Id), pilot.LastEnd);
        // about one stroke in two gives a log at level 1 (a Level 1 grade 60 % of draws, 80 % success; a Level 2 or 3 draw is
        // "too low"): two logs in 150 s (about seven strokes) failed about one run in thirteen, 300 s leaves a few in a thousand
        DateTime deadline = GameClock.UtcNow.AddSeconds(300);
        int felled = 0;
        using ClockGear gear = ClockGear.WhileMoving(client, also: () => OnServer(name, s => s.Gathering));
        while (GameClock.UtcNow < deadline)
        {
            gear.Shift();
            client.Pump();
            pilot.Tick();
            if (client.World.Self.Int("SP") < 10) client.Say("/heal");
            felled = OnServer(name, s => s.Bags[ViewId.BagArticle].Values.Where(i => wood.Contains(i.Name)).Sum(i => i.Amount));
            if (felled >= 2) break;
            if (pilot.Mode != AutopilotMode.Harvest) break;
            await GameClock.Delay(100);
        }
        gear.Dispose();
        Say($"harvest: {pilot.Status} / {pilot.LastEnd}; gathered {pilot.Harvest.Gathered}; felled {felled}");
        Assert.Equal(AutopilotMode.Harvest, pilot.Mode);
        Assert.True(felled >= 2, "no wood felled: " + pilot.Status);
        Assert.Equal(1, client.World.Self.Int("ActionSet"));
        pilot.Stop();
    }
}
