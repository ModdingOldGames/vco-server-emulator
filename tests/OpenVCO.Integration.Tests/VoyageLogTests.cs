using System.Text;
using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

[Collection("server")]
public sealed class VoyageLogTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    private async Task<GameClient> Join(string name)
    {
        var c = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret" });
        await c.JoinAsync(name);
        Assert.True(await c.PumpUntilAsync(() => c.World.Self.MoveCount > 0 && c.World.Views.Count > 0, Wait));
        return c;
    }

    private void Run(GameClient c, Action<ClientSession> action)
    {
        var world = fixture.Server!.Context.World;
        lock (world.Sync) action(world.Sessions.Single(s => s.Name == c.Options.Account));
    }

    [Client070InstallFact]
    public async Task All_sea_discoveries_have_a_course_on_reachable_water()
    {
        using var c = await Join("Itlogcourses");
        var settings = fixture.Server!.Settings;
        var atlas = OpenVCO.Bots.Knowledge.WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"), "generated");
        var book = DiscoveryBook.For(settings);
        var sites = new List<int>();
        Run(c, s =>
        {
            for (int region = 0; region < 8; region++)
                sites.AddRange(s.FieldJournal(region).Where(row => row.Site > 0).Select(row => row.Site));
        });
        Assert.Equal(book.Spots.Where(d => d.AtSea).Select(d => d.Id).Order(), sites.Order());
        foreach (var group in sites.Select(id => book.ById[id]).GroupBy(d => d.Scene))
        {
            Assert.True(atlas.Route(1024001, group.Key) != null, $"No course from Athens to {group.Key}");
            var grid = OpenVCO.Formats.Navigation.SceneNavigation.ForMovement(settings.ResourcePath, group.Key, true);
            Assert.NotNull(grid);
            foreach (var d in group)
            {
                var point = ClientSession.Afloat(grid, d.X, d.Z);
                Assert.True(point.HasValue && ClientSession.InMainWater(grid, point.Value.X, point.Value.Z),
                    $"No sailing destination for {d.Id} {d.Name}");
            }
        }
    }

    [ClientInstallFact]
    public async Task Journal_transmits_contacts_and_awards_only_earned_milestones_once()
    {
        using var c = await Join("Itvoyagelog");
        var payload = new StringBuilder();
        var pages = new List<JsonElement>();
        c.ScriptReceived += msg =>
        {
            var cmd = ScriptCommand.Parse(msg.Text);
            if (cmd.Verb != "VoyageLog") return;
            if (cmd.Words[1] == "0") payload.Clear();
            payload.Append(cmd.Words[3]);
            if (payload.Length == int.Parse(cmd.Words[2]))
                pages.Add(JsonSerializer.Deserialize<JsonElement>(Convert.FromBase64String(payload.ToString())));
        };
        int before = 0;
        Run(c, s =>
        {
            before = s.Money;
            s.Character.Discoveries.Clear();
            s.Character.AuthenticatedDiscoveries = [];
            s.Character.ExplorationCounts.Clear();
            s.Character.ExplorationClaims.Clear();
            s.Character.Quests.Add(new QuestProgress { Id = 515 });
            s.Character.Quests.Add(new QuestProgress { Id = 741 });
            s.Character.Quests.Add(new QuestProgress { Id = 618 });
            s.Character.Quests.Add(new QuestProgress { Id = 615, Count = 2 });
            s.Character.Quests.Add(new QuestProgress { Id = 122, Counts = new() { ["Spearman Goblins"] = 3 } });
            s.Character.Quests.Add(new QuestProgress { Id = 851 });
            s.Character.Quests.Add(new QuestProgress { Id = 691 });
            s.Character.Quests.Add(new QuestProgress { Id = 617 });
            s.Character.Quests.Add(new QuestProgress { Id = 625 });
            s.Character.Quests.Add(new QuestProgress { Id = 415 });
            s.Character.Quests.Add(new QuestProgress { Id = 201 });
            // The shared fixture switches random encounters off. Only enable
            // them for snapshot construction, while holding the world lock.
            var settings = fixture.Server!.Settings.SeaCombat;
            bool old = settings.Encounters;
            try
            {
                settings.Encounters = true;
                s.VoyageLog(["VoyageLog", "refresh"]);
            }
            finally { settings.Encounters = old; }
        });
        c.Command("VoyageLog claim 0");
        Assert.True(await c.PumpUntilAsync(() => pages.Count >= 2, Wait));
        var tasks = pages[0].GetProperty("Tasks").EnumerateArray().ToArray();
        JsonElement TaskRow(int id) => tasks.Single(t => t.GetProperty("Id").GetInt32() == id);
        Assert.Equal(0, TaskRow(741).GetProperty("Tab").GetInt32());
        Assert.Contains(TaskRow(741).GetProperty("Contacts").EnumerateArray(), n => n.GetProperty("Name").GetString() == "Skill Tutor");
        Assert.Equal(2, TaskRow(618).GetProperty("Tab").GetInt32());
        Assert.Contains(TaskRow(515).GetProperty("Contacts").EnumerateArray(), n => n.GetProperty("Scene").GetInt32() == 1030001 && n.GetProperty("Name").GetString() == "Bera");
        Assert.Empty(TaskRow(515).GetProperty("Hunts").EnumerateArray());
        var herd = Assert.Single(TaskRow(615).GetProperty("Hunts").EnumerateArray());
        Assert.Equal("Bellwether", herd.GetProperty("Name").GetString());
        Assert.Equal(2, herd.GetProperty("Amount").GetInt32());
        Assert.Equal(5, herd.GetProperty("Goal").GetInt32());
        var homes = herd.GetProperty("Spots").EnumerateArray().ToArray();
        Assert.True(homes.Count(s => s.GetProperty("Scene").GetInt32() == 1024999) > 1);
        var goblins = TaskRow(122).GetProperty("Hunts");
        Assert.Equal(4, goblins.GetArrayLength());
        Assert.Equal("Spearman Goblins", goblins[1].GetProperty("Name").GetString());
        Assert.Equal(3, goblins[1].GetProperty("Amount").GetInt32());
        Assert.NotEmpty(goblins[1].GetProperty("Spots").EnumerateArray());
        JsonElement[] Spots(int id) => TaskRow(id).GetProperty("Hunts")[0].GetProperty("Spots").EnumerateArray().ToArray();
        Assert.Single(Spots(851), s => s.GetProperty("Scene").GetInt32() == 1000001);
        var raiders = TaskRow(415).GetProperty("Hunts")[1].GetProperty("Spots").EnumerateArray().ToArray();
        Assert.Contains(raiders, s => s.GetProperty("Encounter").GetBoolean());
        var jackals = TaskRow(201).GetProperty("Hunts")[1].GetProperty("Spots").EnumerateArray();
        Assert.DoesNotContain(jackals, s => s.GetProperty("Scene").GetInt32() == 1000001);
        Assert.NotEmpty(Spots(691)); // Night traffic bases
        Assert.NotEmpty(Spots(617)); // Cretan = Crete
        Assert.Contains(Spots(625), s => s.GetProperty("Scene").GetInt32() == 1602103);
        Assert.Equal(0, pages[1].GetProperty("Points").GetInt32());
        Run(c, s =>
        {
            Assert.Equal(before, s.Money);
            s.Character.Discoveries.Add(1000001);
            Assert.Contains(s.FieldJournal(0), r => r.Label == "Bellwether" && r.Amount == 1);
        });
        var pascal = pages[1].GetProperty("Agents").EnumerateArray().Single(n => n.GetProperty("Name").GetString() == "Pascal");
        int agent = pascal.GetProperty("Id").GetInt32();
        var rows = pages[1].GetProperty("Entries").EnumerateArray().ToArray();
        int apollo = rows.Single(r => r.GetProperty("Label").GetString() == "Apollo Temple").GetProperty("Site").GetInt32();
        Assert.True(apollo > 0);
        Assert.Equal(0, rows.Single(r => r.GetProperty("Label").GetString() == "Bellwether").GetProperty("Site").GetInt32());
        c.Command("VoyageLog course 1000001"); // A land creature cannot be sailed to.
        c.Command("VoyageLog course " + apollo);
        c.Command("VoyageLog claim 0"); // No remote payouts, even with enough points.
        Assert.True(await c.PumpUntilAsync(() => pages.Count >= 4, Wait));
        Assert.Equal(apollo, pages[2].GetProperty("Id").GetInt32());
        Assert.Equal(1000001, pages[2].GetProperty("Scene").GetInt32());
        Assert.False(pages[3].GetProperty("Rewards")[0].GetProperty("Claimed").GetBoolean());
        Run(c, s =>
        {
            s.Talk(s.Context.Data.Npcs[agent]);
            s.ChooseOption(agent, (DialogueAction)18000); // Wrong scene.
            Assert.Equal(before, s.Money);
            Assert.Empty(s.Character.ExplorationClaims);
        });
        c.Say("/go 1024001");
        Assert.True(await c.PumpUntilAsync(() => c.World.SceneId == 1024001 && c.World.Self.MoveCount > 0, Wait));
        c.Say("/tp 90.2 -48.9");
        c.Interact(agent);
        Assert.True(await c.PumpUntilAsync(() => c.World.Dialogue?.Entries.Any(e => e.Number == 692) == true, Wait));
        c.ChooseOption(agent, 692);
        Assert.True(await c.PumpUntilAsync(() => c.World.Dialogue?.Entries.Any(e => e.Number == 18000) == true, Wait));
        c.ChooseOption(agent, 18000);
        c.ChooseOption(agent, 18000); // A second click must not pay twice.
        c.Command("VoyageLog claim 0");
        Assert.True(await c.PumpUntilAsync(() => pages.Count >= 5, Wait));
        Run(c, s =>
        {
            Assert.Equal(before + 500, s.Money);
            Assert.Single(s.Character.ExplorationClaims);
            Assert.True(pages[4].GetProperty("Rewards")[0].GetProperty("Claimed").GetBoolean());
            s.Character.ExplorationCounts["0:SKILL_LUMBER"] = 50;
            Assert.Contains(s.FieldJournal(0), r => r.Group == 1 && r.Amount == 50 && r.Points == 100);
            s.Character.ExplorationCounts["0:SKILL_MINING"] = 50;
            s.Character.ExplorationCounts["0:SKILL_HALIEUTICS"] = 50;
            s.Character.ExplorationCounts["0:wildlife"] = 2500;
            Assert.Equal(0, s.Owned("DJ007069"));
        });
        // Three item milestones and one more silver reward. A further request cannot duplicate any.
        c.ChooseOption(agent, 18004); // Cannot skip earlier milestones.
        c.Command("VoyageLog claim 0");
        Assert.True(await c.PumpUntilAsync(() => pages.Count >= 6, Wait));
        Run(c, s => Assert.Single(s.Character.ExplorationClaims));
        for (int i = 1; i < 5; i++) c.ChooseOption(agent, 18000 + i);
        c.ChooseOption(agent, 18004);
        c.Command("VoyageLog claim 0");
        Assert.True(await c.PumpUntilAsync(() => pages.Count >= 7, Wait));
        Run(c, s =>
        {
            Assert.Equal(before + 2500, s.Money);
            Assert.Equal(31, s.Owned("DJ007069"));
            Assert.Equal(5, s.Character.ExplorationClaims.Count);
            Assert.DoesNotContain(s.Character.ExplorationClaims, key => !key.StartsWith("0:"));
            // 515 hands Toulson's letter over on acceptance (a Deliver step since the journal rebuild): it cannot be dropped
            s.VoyageLog(["VoyageLog", "abandon", "515"]);
            Assert.True(s.QuestActive(515));
            s.VoyageLog(["VoyageLog", "abandon", "618"]);
            Assert.False(s.QuestActive(618));
        });
    }

    [ClientInstallFact]
    public async Task Collection_keeps_failed_rolls_on_the_same_twelve_second_clock()
    {
        using var c = await Join("Itgathertime");
        var heard = new List<string>();
        c.SystemMessageReceived += m => heard.Add(m.Text);
        var game = GameplayData.For(fixture.Server!.Settings);
        var source = game.Nodes.First(n => n.Scene == 1024999 && n.Skill == "SKILL_LUMBER");
        var node = new ResourceNode { Skill = source.Skill, Tools = source.Tools, Scene = source.Scene, Yields = [source.Yields.First(y => y.Level == 3)] };
        Run(c, s =>
        {
            s.GrantSkill(source.Skill, 1);
            s.Character.Bags![ViewId.Equipped][1] = new ItemStack { Name = source.Tools.First(), Amount = 1 };
            s.TryGatherAt(node);
            s.TryGatherAt(node);
            Assert.Equal(1, s.WornTool(node)!.Wear);
        });
        Assert.True(await c.PumpUntilAsync(() => heard.Any(m => m.Contains("advanced resources")), Wait));
        await c.PumpUntilAsync(() => false, TimeSpan.FromSeconds(11));
        Run(c, s =>
        {
            s.TryGatherAt(node);
            Assert.Equal(1, s.WornTool(node)!.Wear);
        });
        await c.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(1150));
        Run(c, s =>
        {
            node.Yields = [source.Yields.First(y => y.Level == 1)];
            // a sure failure: no chance at all, and no BBO floor (GatheringRules.MinChancePercent) under it
            int max = game.Gathering.MaxChancePercent, min = game.Gathering.MinChancePercent;
            try
            {
                game.Gathering.MaxChancePercent = 0;
                game.Gathering.MinChancePercent = 0;
                s.TryGatherAt(node);
                Assert.Equal(2, s.WornTool(node)!.Wear);
            }
            finally { game.Gathering.MaxChancePercent = max; game.Gathering.MinChancePercent = min; }
        });
        Assert.True(await c.PumpUntilAsync(() => heard.Any(m => m.Contains("Collection Failed")), Wait));
    }
}
