using System.Text;
using System.Text.Json;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The wild plants of a beginner's task (746 "Collect Special Plants", ClientSession.QuestPlants): a novice without skill, study
/// or hoe picks the 4 Jute and 4 Linen himself; nothing beyond them, nothing for the Labour tasks; the log leads to standing plants.
/// </summary>
[Collection("server")]
public sealed class QuestPlantsTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private const string Jute = "IDName00000247", Linen = "IDName00000245", LinenGoods = "IDName00003456", InferiorHoe = "IDName00003403";
    private const int Suburb = 1024999, TripoliSuburb = 1033999, PlantTask = 746;
    /// <summary>"Jute" for the Labour guild: 30 of them, no level [0.70 task].</summary>
    private const int LabourJute = 8240303;

    private World World => fixture.Server!.Context.World;
    private QuestBook Book => QuestBook.For(fixture.Server!.Settings);

    /// <summary>Most plants have a GM and no ini/objects recipe: they stood in the fields unseen until the resolver took the GM.</summary>
    [Client070InstallFact]
    public void Every_plant_of_the_fields_can_be_drawn()
    {
        var files = new OpenVCO.Formats.ResourceLocator(TestEnvironment.ClientPath!);
        var resolver = new OpenVCO.Formats.Actors.ActorResolver(files);
        foreach (int model in Crops070.All.Select(c => c.Model).Distinct())
        {
            var part = Assert.Single(resolver.Resolve(model, new Dictionary<string, int>())?.Parts ?? new());
            Assert.True(part.Visible && File.Exists(part.ModelPath), $"{model}: nothing to draw");
            foreach (string texture in OpenVCO.Formats.Models.GmModel.Load(part.ModelPath).Textures)
                Assert.True(new[] { texture, Path.GetFileNameWithoutExtension(texture) }.Any(t => files.Find("TEXTURES/object/" + t + ".tx") != null), $"{model}: no texture {texture}");
        }
        Assert.Null(resolver.Resolve(4009998, new Dictionary<string, int>()));
    }

    private async Task<(GameClient Client, List<string> Said)> Join(string name, string language = "en")
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret" });
        if (language != "en") client.SetLanguage(language);
        var said = new List<string>();
        client.SystemMessageReceived += m => { output.WriteLine($"[{name}] {m.Text}"); lock (said) said.Add(m.Text); };
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        client.Say("/go " + Suburb);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Suburb && client.World.Self.MoveCount > 0, Wait), "not in the suburb");
        return (client, said);
    }

    private T On<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(World.Sessions.Single(s => s.Name == client.Options.Account));
    }

    private void Open(GameClient client, int quest) => On(client, s => { s.StartQuest(Book.Find(quest)!); return Assert.Single(s.Character.Quests, q => q.Id == quest); });

    /// <summary>Walks up to a standing plant of the crop and clicks it; true when the plant was taken.</summary>
    private async Task<bool> Pick(GameClient client, string crop, int scene = Suburb)
    {
        int model = Crops070.ByCrop(crop)!.Model;
        GatherSpot? spot = On(client, s =>
        {
            WildPlants wild = WildPlants.Of(fixture.Server!.Context);
            GatherSpot? found = s.GatherSpots.FirstOrDefault(p => p.Node.Scene == scene && WildPlants.IsWildPlant(p) && p.Model == model && !wild.Gone(p.Id));
            if (found == null) { wild.RegrowAll(); found = s.GatherSpots.First(p => p.Node.Scene == scene && WildPlants.IsWildPlant(p) && p.Model == model); }
            return wild.Current(found);
        });
        client.Say("/heal");
        client.Say(FormattableString.Invariant($"/tp {spot!.X} {spot.Z}"));
        Assert.True(await client.PumpUntilAsync(() => client.World.Find(spot.Id) != null, Wait), "the plant is not shown");
        // the pause between two attempts
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
        client.Interact(spot.Id);
        return await client.PumpUntilAsync(() => client.World.Find(spot.Id) == null, TimeSpan.FromSeconds(4));
    }

    [Client070InstallFact]
    public async Task A_novice_picks_the_plants_of_the_task_and_no_more()
    {
        (GameClient client, List<string> said) = await Join("Itplantnovice");
        using GameClient _ = client;
        Assert.Equal(0, On(client, s => s.SkillLevel(ClientSession.PlantingSkill)));
        Assert.False(await Pick(client, Jute), "a novice without the task picked Jute");
        Assert.Equal(0, On(client, s => s.Owned(Jute)));

        Open(client, PlantTask);
        foreach (string crop in new[] { Jute, Linen })
        {
            for (int n = 1; n <= 4; n++)
            {
                Assert.True(await Pick(client, crop), $"pick {n} of {crop} failed");
                Assert.Equal(n, On(client, s => s.Owned(crop)));
            }
            // the fifth is not the task's: today's rules
            Assert.False(await Pick(client, crop), "picked more than the task asks");
            Assert.Equal(4, On(client, s => s.Owned(crop)));
        }
        // the crop alone, no seed and no work EXP to train on
        Assert.Equal(0, On(client, s => s.Owned(Crops070.ByCrop(Jute)!.Seed) + s.Owned(Crops070.ByCrop(Linen)!.Seed)));
        Assert.Equal(0, On(client, s => s.SkillLevel(ClientSession.PlantingSkill)));
        On(client, s => { s.OnNpcTalked(Book.Find(PlantTask)!.ReturnTo); return 0; });
        Assert.True(On(client, s => s.QuestCompleted(PlantTask)), "the task was not handed in");
    }

    [Client070InstallFact]
    public async Task Stored_plants_count_and_the_traders_linen_does_not()
    {
        (GameClient client, List<string> _) = await Join("Itplantstore");
        using GameClient __ = client;
        Open(client, PlantTask);
        On(client, s =>
        {
            Assert.Equal(4, s.TaskPlantsMissing(Linen));
            Assert.True(s.GiveItem(LinenGoods, 4));
            Assert.Equal(4, s.TaskPlantsMissing(Linen));
            s.Character.Warehouse[1] = new ItemStack { Name = Linen, Amount = 3 };
            Assert.Equal(1, s.TaskPlantsMissing(Linen));
            s.Character.Warehouse.Remove(1);
            return 0;
        });
    }

    [Client070InstallFact]
    public async Task The_labour_tasks_keep_the_rules_and_the_refusal_says_what_is_missing()
    {
        (GameClient client, List<string> said) = await Join("Itplantlabour");
        using GameClient _ = client;
        Assert.Contains(Book.Find(LabourJute)!.Requires.Select(r => r.Name).Append(Book.Find(LabourJute)!.Item), name => name == Jute);
        Assert.False(ClientSession.BeginnersPlantTask(Book.Find(LabourJute)!));
        // of all tasks only 746 is one: no repeatable task can feed on it
        Assert.Equal([PlantTask], Book.Quests.Where(q => ClientSession.BeginnersPlantTask(q)
            && q.Requires.Select(r => r.Name).Append(q.Item).Any(name => Crops070.ByCrop(name) != null)).Select(q => q.Id));
        Open(client, LabourJute);
        Assert.Equal(0, On(client, s => s.TaskPlantsMissing(Jute)));
        // Planting 1 from the Athens tutor, who hands over the hoe
        client.Say("/money 100000");
        client.Say("/go 1024001");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024001 && client.World.Self.MoveCount > 0, Wait), "not in the city");
        NpcDefinition tutor = fixture.Server!.Context.Data.Npcs[100];
        client.Say(FormattableString.Invariant($"/tp {tutor.X + 2f} {tutor.Z}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
        client.Interact(tutor.Id);
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        client.ChooseOption(tutor.Id, (int)DialogueAction.SkillTutor);
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        client.Command("Skill 1 " + ClientSession.PlantingSkill);
        Assert.True(await client.PumpUntilAsync(() => On(client, s => s.SkillLevel(ClientSession.PlantingSkill) == 1 && s.Owned(InferiorHoe) > 0), Wait), "Planting not learned");
        client.Say("/go " + Suburb);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == Suburb && client.World.Self.MoveCount > 0, Wait), "not back in the suburb");
        (int view, int slot) = On(client, s => (s.Character.Bags ?? []).Where(b => b.Key != ViewId.Equipped)
            .SelectMany(b => b.Value.Select(i => (View: b.Key, Slot: i.Key, i.Value.Name)))
            .Concat(s.Items.Select(i => (View: ViewId.BagItems, Slot: i.Key, i.Value.Name))).Where(i => i.Name == InferiorHoe).Select(i => (i.View, i.Slot)).First());
        client.UseItem(view, slot);
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        // the worker reaches level 1: a Jute plant gives him no Jute, only what he can pick (Linen), as before
        await Pick(client, Jute);
        Assert.Equal(0, On(client, s => s.Owned(Jute)));
        // where every plant is above him he is told what is missing
        On(client, s => { s.Character.Quests.Clear(); return 0; });
        client.Say("/go " + TripoliSuburb);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == TripoliSuburb && client.World.Self.MoveCount > 0, Wait), "not in Tripoli's suburb");
        Assert.False(await Pick(client, Jute, TripoliSuburb), "picked a plant above the worker");
        lock (said) Assert.Contains(said, m => m.StartsWith("To pick Jute you need Planting level 21; yours is ", StringComparison.Ordinal));
    }

    [ClientInstallTheory]
    [InlineData("en", "Jute (wild plant)", "Linen (wild plant)")]
    [InlineData("tr", "Jüt (yabani bitki)", "Keten (yabani bitki)")]
    public async Task The_log_links_to_standing_plants(string language, string jute, string linen)
    {
        (GameClient client, List<string> _) = await Join("Itplantlog" + language, language);
        using GameClient __ = client;
        var payload = new StringBuilder();
        JsonElement? page = null;
        client.ScriptReceived += msg =>
        {
            ScriptCommand cmd = ScriptCommand.Parse(msg.Text);
            if (cmd.Verb != "VoyageLog") return;
            if (cmd.Words[1] == "0") payload.Clear();
            payload.Append(cmd.Words[3]);
            if (payload.Length == int.Parse(cmd.Words[2])) page = JsonSerializer.Deserialize<JsonElement>(Convert.FromBase64String(payload.ToString()));
        };
        Open(client, PlantTask);
        // two of each kind are gone: the links lead to the others, where they stand now
        List<(string Crop, float X, float Z)> standing = On(client, s =>
        {
            WildPlants wild = WildPlants.Of(fixture.Server!.Context);
            wild.RegrowAll();
            var left = new List<(string, float, float)>();
            foreach (string crop in new[] { Jute, Linen })
            {
                List<GatherSpot> plants = s.GatherSpots.Where(p => p.Node.Scene == Suburb && WildPlants.IsWildPlant(p) && p.Model == Crops070.ByCrop(crop)!.Model).Select(wild.Current).ToList();
                foreach (GatherSpot picked in plants.Take(2)) wild.Picked(picked);
                left.AddRange(plants.Skip(2).Select(p => (crop, p.X, p.Z)));
            }
            return left;
        });
        client.Command("VoyageLog refresh");
        Assert.True(await client.PumpUntilAsync(() => page != null, Wait), "no log");
        JsonElement task = page!.Value.GetProperty("Tasks").EnumerateArray().Single(t => t.GetProperty("Id").GetInt32() == PlantTask);
        output.WriteLine(task.ToString()[..Math.Min(1500, task.ToString().Length)]);
        JsonElement[] hunts = task.GetProperty("Hunts").EnumerateArray().ToArray();
        Assert.Equal([jute, linen], hunts.Select(h => h.GetProperty("Name").GetString()!));
        // the client makes its links where the name stands in the text
        string steps = task.GetProperty("Steps").ToString();
        Assert.Contains(jute, JsonSerializer.Deserialize<string[]>(steps)!.First());
        Assert.Contains(linen, JsonSerializer.Deserialize<string[]>(steps)!.Last());
        foreach ((JsonElement hunt, string crop) in hunts.Zip(new[] { Jute, Linen }))
        {
            Assert.True(hunt.GetProperty("Plant").GetBoolean());
            JsonElement[] spots = hunt.GetProperty("Spots").EnumerateArray().ToArray();
            Assert.Equal(standing.Where(p => p.Crop == crop).Select(p => (p.X, p.Z)).Order(),
                spots.Where(p => p.GetProperty("Scene").GetInt32() == Suburb).Select(p => (p.GetProperty("X").GetSingle(), p.GetProperty("Z").GetSingle())).Order());
        }
        On(client, s => { WildPlants.Of(fixture.Server!.Context).RegrowAll(); return 0; });
    }

    [Client070InstallFact]
    public void The_suburbs_jute_and_linen_can_be_walked_to()
    {
        GameplayData gameplay = GameplayData.For(fixture.Server!.Settings);
        NavGrid grid = SceneNavigation.ForMovement(fixture.Server!.Settings.ResourcePath, Suburb, false)!;
        // everything a walker reaches from the city's gate
        SceneLink gate = SceneLinks.Load(fixture.Server.Settings).Links.First(l => l.TargetScene == Suburb);
        (float X, float Z) start = grid.NearestWalkable(gate.TargetX, gate.TargetZ, 20)!.Value;
        var reached = new HashSet<(int, int)>();
        var next = new Queue<(int X, int Z)>();
        next.Enqueue(grid.Cell(start.X, start.Z));
        while (next.Count > 0)
        {
            (int x, int z) = next.Dequeue();
            if (!grid.IsOpen(x, z) || !reached.Add((x, z))) continue;
            foreach ((int dx, int dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) next.Enqueue((x + dx, z + dz));
        }
        foreach (string crop in new[] { Jute, Linen })
        {
            List<WildPlantSpot> spots = gameplay.WildPlants.Where(w => w.Scene == Suburb && w.Crop == crop).ToList();
            Assert.True(spots.Count >= 8, $"{spots.Count} {crop}");
            Assert.All(spots, w => Assert.True(reached.Any(c => { var p = grid.Center(c.Item1, c.Item2); return MathF.Abs(p.X - w.X) < 2.5f && MathF.Abs(p.Z - w.Z) < 2.5f; }),
                $"{crop} at ({w.X:F1}, {w.Z:F1}) cannot be walked to"));
        }
    }
}
