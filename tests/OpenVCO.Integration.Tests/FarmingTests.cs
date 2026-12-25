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
/// Planting (ClientSession.Farming, FarmDirectory, Bots.Knowledge.Crops070) end to end: learn the skill, wear the hoe, pick
/// wild plants in the Athens fields for seeds, sow one with a right-click (5 SP and the experience, the original's "[Lose]"
/// line), watch it grow ("[Owner]'s foliage" with the ripe model all along, the growth in RatioHP), another player is kept
/// off it during the owner's protection, the owner harvests 1-2 crops and 1 seed (no SP, no experience); an unharvested
/// plant withers. Then the Harvest script farms a district on its own. Growth times are shortened. The rules follow the
/// video reference in docs/systems-070.md (Planting).
/// </summary>
[Collection("server")]
public sealed class FarmingTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Planting = "SKILL_PLANTING";
    private const string InferiorHoe = "IDName00003403";
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public FarmingTests(ServerFixture fixture, ITestOutputHelper output)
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

    private int BagIndex(string name, Func<ItemStack, bool> what)
        => OnServer(name, s => s.Items.Where(pair => what(pair.Value)).Select(pair => pair.Key).DefaultIfEmpty(0).First());

    private int Count(string name, Func<string, bool> what) => OnServer(name, s => s.Items.Values.Concat(s.Bags[ViewId.BagArticle].Values).Where(i => what(i.Name)).Sum(i => i.Amount));

    private async Task<GameClient> Join(string name, string account, List<string> messages)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        client.SystemMessageReceived += m => { Say($"[{name}] " + m.Text); lock (messages) messages.Add(m.Text); };
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    /// <summary>Learn Planting at the Athens tutor (the hoe goes into the bag), raise it, wear the hoe, stand in the fields.</summary>
    private async Task BecomePlanter(GameClient client, string name, ResourceNode field)
    {
        client.Say("/money 100000");
        client.Say("/go 1024001");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024001 && client.World.Self.MoveCount > 0, Wait), "not in the city");
        var tutor = _fixture.Server!.Context.Data.Npcs[100];
        client.Say(FormattableString.Invariant($"/tp {tutor.X + 2f} {tutor.Z}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
        client.Interact(tutor.Id);
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        client.ChooseOption(tutor.Id, (int)DialogueAction.SkillTutor);
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        client.Command("Skill 1 " + Planting);
        Assert.True(await client.PumpUntilAsync(() => OnServer(name, s => s.SkillLevel(Planting) > 0 && FindHoe(s).View != 0), Wait), "Planting not learned");
        // Planting 13, then Botany Study 1 (granted with the skill) -> 3 at the tutor: the Athens wild seeds go up to level 3
        client.Say("/exp " + Planting + " 450000");
        client.Say("/heal");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        for (int i = 0; i < 2; i++)
        {
            client.Command("Skill 3 " + Crops070.BotanyStudy);
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
        }
        Assert.True(await client.PumpUntilAsync(() => OnServer(name, s => s.UniqueSkillLevel(Crops070.BotanyStudy)) == 3, Wait), "Botany Study not raised to 3");
        client.ChooseOption(tutor.Id, DialogueAction.Bye);
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        // right-click the hoe: it goes into the weapon hand
        (int view, int slot) = OnServer(name, FindHoe);
        client.Command(TextCommands.Select(view, 2, slot));
        Assert.True(await client.PumpUntilAsync(() => OnServer(name, s => s.WornTool(field) != null), Wait), "the hoe is not worn");
        client.Say("/go " + field.Scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == field.Scene && client.World.Self.MoveCount > 0, Wait), "not in the suburb");
        client.Say(FormattableString.Invariant($"/tp {field.X} {field.Z}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(800));
        Assert.True(OnServer(name, s => s.FieldInReach()?.Id == field.Id), "not in the fields");
    }

    /// <summary>The hoe in the bag (item or equipment tab): its view and slot.</summary>
    private static (int View, int Slot) FindHoe(ClientSession s)
    {
        foreach ((int view, Dictionary<int, ItemStack> items) in s.Character.Bags ?? [])
        {
            if (view == ViewId.Equipped) continue;
            foreach ((int slot, ItemStack item) in items) if (item.Name == InferiorHoe) return (view, slot);
        }
        foreach ((int slot, ItemStack item) in s.Items) if (item.Name == InferiorHoe) return (ViewId.BagItems, slot);
        return (0, 0);
    }

    /// <summary>The plants this player sowed that the client shows.</summary>
    private IEnumerable<Entity> Mine(GameClient client, string owner)
        => client.World.Entities.Values.Where(e => FarmDirectory.IsCropId(e.Id) && FarmDirectory.Of(_fixture.Server!.Context).Find(e.Id)?.Owner == owner).ToList();

    /// <summary>Click the nearest wild plant (gathering spot) until the bag holds this many seeds, then stop. A picked plant is
    /// gone and grows again elsewhere later (WildPlants): each pick takes the nearest one still standing; when every plant is
    /// picked the regrowth comes at once.</summary>
    private async Task GatherSeeds(GameClient client, string name, int seeds)
    {
        var plants = Crops070.WildIn(1024999).Select(k => k.Model).ToHashSet();
        // a plant of the fields (the wild plants out in the country, BBO's spots, are picked too, but one sows in the fields)
        ResourceNode field = GameplayData.For(_fixture.Server!.Settings).Nodes.First(n => n.Scene == 1024999 && n.Skill == Planting);
        Entity? Nearest() => client.World.Entities.Values
            .Where(e => e.Id >= ClientSession.FirstGatherSpotId && e.Id < FarmDirectory.FirstCropId && plants.Contains(e.Model) && ClientSession.InDistrict(field, e.X, e.Z))
            .OrderBy(e => (e.X - client.World.Self.X) * (e.X - client.World.Self.X) + (e.Z - client.World.Self.Z) * (e.Z - client.World.Self.Z)).FirstOrDefault();
        Entity? plant = Nearest();
        Assert.NotNull(plant);
        Assert.Contains(plant!.Model, Crops070.WildIn(1024999).Select(k => k.Model));
        client.Interact(plant.Id);
        DateTime until = GameClock.UtcNow.AddSeconds(90);
        while (Count(name, Crops070.IsSeed) < seeds && GameClock.UtcNow < until)
        {
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
            if (OnServer(name, s => s.Sp) < 10) client.Say("/heal");
            if (OnServer(name, s => s.Gathering)) continue;
            if (Nearest() is not { } next)
            {
                lock (World.Sync) WildPlants.Of(_fixture.Server!.Context).RegrowAll();
                continue;
            }
            client.Interact(next.Id);
        }
        client.Stop();
        OnServer(name, s => { s.StopAutoGather(); return 0; });
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(2600));   // the work cooldown
        Assert.True(Count(name, Crops070.IsSeed) >= seeds, "no seeds from the wild plants");
    }

    /// <summary>The original's lines and the crop label as the video reference shows them.</summary>
    [Fact]
    public void Planting_lines_follow_the_video_reference()
    {
        Assert.Equal("Succesfully planting [Sisal Seed],please harvest the crops in 20 minutes,or you cannot harvest overdue.",
            ClientSession.SowMessage("Sisal Seed", 20 * 60));
        Assert.Equal("This type of plant needs another 1minutes to become ripe.", ClientSession.NotRipeMessage(45));
        Assert.Equal("This type of plant needs another 2minutes to become ripe.", ClientSession.NotRipeMessage(61));
        Assert.Equal("[Nederland]'s foliage", Crops070.CropLabel("Nederland"));
        Assert.True(Crops070.IsOwnCropName("[Nederland]'s foliage", "Nederland"));
        Assert.False(Crops070.IsOwnCropName("[Nederlander]'s foliage", "Nederland"));
        Assert.True(Crops070.IsRipe(100, 4000552));
        Assert.False(Crops070.IsRipe(33, 4000552));
        Assert.Equal(5, ClientSession.SowSpCost);
        // seeds need Botany Study at the seed level ("Special Skill requirement: Botany Study 5" on the level-5 Sisal Seed)
        Assert.Equal("US_PLANTING2", Crops070.BotanyStudy);
        Assert.Equal(5, Crops070.StuntFor(5));
        Assert.Equal(25, Crops070.SkillFor(5));
        Assert.Contains(Crops070.Sowable(5, 0), k => k.Seed == "IDName00004416");
        Assert.DoesNotContain(Crops070.Sowable(5, 0), k => k.Level > 5);
        Assert.DoesNotContain(Crops070.Sowable(5, 3), k => k.Level > 3);
        Assert.Equal((1, 2, 1, 1), (ClientSession.HarvestCropsMin, ClientSession.HarvestCropsMax, ClientSession.HarvestSeedsMin, ClientSession.HarvestSeedsMax));
    }

    /// <summary>The item data the video's tooltips show (content generator, items.json ItemPropsResearch over itemprops.json).</summary>
    [Fact]
    public void Hoe_seed_and_crop_data_follow_the_video_reference()
    {
        Assert.NotNull(_fixture.Server);
        const string hoe = "IDName00003404", sisalSeed = "IDName00004416", sisalHemp = "IDName00000249";
        Assert.Equal(5f, ItemCatalog.Weight(hoe));
        Assert.Equal(4, ItemCatalog.Number(hoe, "Level"));
        Assert.Equal(5000, ItemCatalog.Number(hoe, "DFGMax"));
        Assert.Equal("SKILL_PLANTING", ItemCatalog.Text(hoe, "NeedSkill"));
        Assert.Equal(31, ItemCatalog.Number(hoe, "NeedSkillLevel"));
        Assert.Equal(7, ItemCatalog.Number(hoe, "GatherLevelMax"));   // the hand-made rest stays
        Assert.Equal(1, ItemCatalog.Number(InferiorHoe, "NeedSkillLevel"));
        Assert.Equal(71, ItemCatalog.Number("IDName00003405", "NeedSkillLevel"));
        Assert.Equal(0.1f, ItemCatalog.Weight(sisalSeed), 3);
        Assert.Equal(0.5f, ItemCatalog.Weight(sisalHemp), 3);
        Assert.Equal(5, ItemCatalog.Number(sisalHemp, "Level"));
        // ten seeds weigh one load
        Assert.Equal(1f, VoyageCentury.Core.Population.RecordProgress.Weight(new ItemStack { Name = sisalSeed, Amount = 10 }), 3);
    }

    [ClientInstallFact]
    public async Task Planting_gathers_seeds_sows_grows_protects_harvests_and_withers()
    {
        const string name = "Itfarmer", other = "Itfarmhand";
        ResourceNode field = GameplayData.For(_fixture.Server!.Settings).Nodes.First(n => n.Scene == 1024999 && n.Skill == Planting);
        (int grow, int protect, int wither) = (FarmDirectory.GrowSeconds, FarmDirectory.ProtectSeconds, FarmDirectory.WitherSeconds);
        var messages = new List<string>();
        var otherMessages = new List<string>();
        using GameClient client = await Join(name, "itfarmer", messages);
        using GameClient hand = await Join(other, "itfarmhand", otherMessages);
        try
        {
            FarmDirectory.GrowSeconds = 25; // the second player learns and walks up while it grows: 9 s was too short on a busy PC
            FarmDirectory.ProtectSeconds = 60;
            FarmDirectory.WitherSeconds = 600;
            // a seed cannot be sown in town
            await BecomePlanter(client, name, field);

            // a click on a wild plant of the Athens fields: the player walks over and picks Linen, Catnip or Jute seeds
            string[] wild = Crops070.WildIn(field.Scene).Select(k => k.Seed).ToArray();
            await GatherSeeds(client, name, 3);
            Assert.True(OnServer(name, s => s.Items.Values.Where(i => Crops070.IsSeed(i.Name)).All(i => wild.Contains(i.Name))), "a seed that does not grow wild in Athens");

            // right-click a seed: it is sown where the player stands (the sowing chance can fail: sow until one takes); the
            // sowing costs 5 SP and gives the experience
            (int level, int exp) sowBefore = OnServer(name, s => (s.SkillLevel(Planting), s.Character.SkillExperience.GetValueOrDefault(Planting)));
            Entity? crop = null;
            DateTime until = GameClock.UtcNow.AddSeconds(60);
            while (crop == null && GameClock.UtcNow < until)
            {
                if (Count(name, Crops070.IsSeed) == 0) await GatherSeeds(client, name, 1);
                int seeds = Count(name, Crops070.IsSeed);
                client.Command(TextCommands.Select(ViewId.BagItems, 2, BagIndex(name, i => Crops070.IsSeed(i.Name))));
                await client.PumpUntilAsync(() => Mine(client, name).Any(), TimeSpan.FromMilliseconds(2700));
                Assert.Equal(seeds - 1, Count(name, Crops070.IsSeed));
                crop = Mine(client, name).FirstOrDefault();
            }
            Assert.NotNull(crop);
            Say($"sown: {crop}");
            PlantedCrop planted = FarmDirectory.Of(_fixture.Server.Context).Find(crop!.Id)!;
            Assert.Equal(name, planted.Owner);
            Assert.Equal(planted.Kind.Model, crop.Model);
            Assert.Equal(Crops070.CropLabel(name), crop.Name);
            Assert.Equal(0, crop.Int("RatioHP", -1));
            Assert.True(await client.PumpUntilAsync(() => { lock (messages) return messages.Any(m => m.Contains("Succesfully planting [") && m.Contains("or you cannot harvest overdue.")); }, Wait), "no sowing line");
            (int level, int exp) sowAfter = OnServer(name, s => (s.SkillLevel(Planting), s.Character.SkillExperience.GetValueOrDefault(Planting)));
            Assert.True(sowAfter.level > sowBefore.level || sowAfter.exp > sowBefore.exp, "no Planting experience for sowing");

            // a seed goes in at the feet only: where the plant stands, "This place is planted." and the seed stays
            if (Count(name, Crops070.IsSeed) == 0) await GatherSeeds(client, name, 1);
            client.Say(FormattableString.Invariant($"/tp {planted.X} {planted.Z}"));
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(2700));
            int seedsHere = Count(name, Crops070.IsSeed);
            client.Command(TextCommands.Select(ViewId.BagItems, 2, BagIndex(name, i => Crops070.IsSeed(i.Name))));
            Assert.True(await client.PumpUntilAsync(() => { lock (messages) return messages.Any(m => m.Contains("This place is planted.")); }, Wait), "sown where a plant stands");
            Assert.Equal(seedsHere, Count(name, Crops070.IsSeed));
            Assert.Single(FarmDirectory.Of(_fixture.Server.Context).OwnedBy(name));

            // the other player sees it and cannot take it while it grows
            await BecomePlanter(hand, other, field);
            Assert.True(await hand.PumpUntilAsync(() => hand.World.Find(crop.Id) != null, Wait), "the other player does not see the plant");
            hand.Interact(crop.Id);
            Assert.True(await hand.PumpUntilAsync(() => { lock (otherMessages) return otherMessages.Any(m => m.Contains("This type of plant needs another ") && m.Contains("minutes to become ripe.")); }, Wait), "no growing message");

            // ripe after the growing time: the same model and name, the growth at 100; no "ripe" notice
            Assert.True(await client.PumpUntilAsync(() => client.World.Find(crop.Id)?.Int("RatioHP", -1) == Crops070.GrowthRipe, TimeSpan.FromSeconds(45)), "not ripe");
            Assert.Equal(planted.Kind.Model, client.World.Find(crop.Id)!.Model);
            Assert.Equal(Crops070.CropLabel(name), client.World.Find(crop.Id)!.Name);
            lock (messages) Assert.DoesNotContain(messages, m => m.Contains("is ripe"));

            // ripe, but still the owner's
            hand.Interact(crop.Id);
            Assert.True(await hand.PumpUntilAsync(() => { lock (otherMessages) return otherMessages.Any(m => m.Contains("belongs to " + name)); }, Wait), "no protection message");
            Assert.True(FarmDirectory.Of(_fixture.Server.Context).Find(crop.Id) != null, "the other player took the plant");

            // the owner harvests: 1-2 crops and 1 seed wait in the Pick Up window (spoils view 25), no SP and no experience;
            // each one taken gives its "[Gain]" line
            (int level, int exp) before = OnServer(name, s => (s.SkillLevel(Planting), s.Character.SkillExperience.GetValueOrDefault(Planting)));
            int crops = Count(name, i => i == planted.Kind.Crop);
            int seedsBefore = Count(name, i => i == planted.Kind.Seed);
            int spBefore = OnServer(name, s => s.Sp);
            client.Interact(crop.Id);
            Assert.True(await client.PumpUntilAsync(() => client.World.Find(crop.Id) == null && client.World.View(ClientSession.SpoilsView)?.Items.Count == 2, Wait), "no Pick Up window");
            Assert.Equal(crops, Count(name, i => i == planted.Kind.Crop));
            Assert.Equal(seedsBefore, Count(name, i => i == planted.Kind.Seed));
            int gains;
            lock (messages) gains = messages.Count(m => m.StartsWith("You receive ", StringComparison.Ordinal));
            foreach (int slot in client.World.View(ClientSession.SpoilsView)!.Items.Keys.ToList()) client.ClickItem(ClientSession.SpoilsView, slot);
            Assert.True(await client.PumpUntilAsync(() => client.World.View(ClientSession.SpoilsView) == null && Count(name, i => i == planted.Kind.Crop) > crops, Wait), "the harvest was not taken");
            Assert.True(await client.PumpUntilAsync(() => { lock (messages) return messages.Count(m => m.StartsWith("You receive ", StringComparison.Ordinal)) >= gains + 2; }, Wait), "no [Gain] line per item taken");
            int got = Count(name, i => i == planted.Kind.Crop) - crops;
            Assert.InRange(got, ClientSession.HarvestCropsMin, ClientSession.HarvestCropsMax);
            Assert.Equal(seedsBefore + 1, Count(name, i => i == planted.Kind.Seed));
            Assert.True(OnServer(name, s => s.Sp) >= spBefore, "the harvest cost SP");
            (int level, int exp) after = OnServer(name, s => (s.SkillLevel(Planting), s.Character.SkillExperience.GetValueOrDefault(Planting)));
            Assert.Equal(before, after);
            Assert.True(await hand.PumpUntilAsync(() => hand.World.Find(crop.Id) == null, Wait), "the other player still sees the harvested plant");

            // a plant nobody harvests withers
            FarmDirectory.GrowSeconds = 2;
            FarmDirectory.ProtectSeconds = 1;
            FarmDirectory.WitherSeconds = 2;
            Entity? second = null;
            until = GameClock.UtcNow.AddSeconds(60);
            while (second == null && GameClock.UtcNow < until)
            {
                if (Count(name, Crops070.IsSeed) == 0) await GatherSeeds(client, name, 1);
                client.Command(TextCommands.Select(ViewId.BagItems, 2, BagIndex(name, i => Crops070.IsSeed(i.Name))));
                await client.PumpUntilAsync(() => Mine(client, name).Any(), TimeSpan.FromMilliseconds(2700));
                second = Mine(client, name).FirstOrDefault();
                if (OnServer(name, s => s.Sp) < 10) client.Say("/heal");
            }
            Assert.NotNull(second);
            Assert.True(await client.PumpUntilAsync(() => client.World.Find(second!.Id) == null, TimeSpan.FromSeconds(12)), "the plant did not wither");
            Assert.True(await client.PumpUntilAsync(() => { lock (messages) return messages.Any(m => m.Contains("withered")); }, Wait), "no withering message");
        }
        finally
        {
            (FarmDirectory.GrowSeconds, FarmDirectory.ProtectSeconds, FarmDirectory.WitherSeconds) = (grow, protect, wither);
        }
    }

    [ClientInstallFact]
    public async Task Harvest_script_farms_a_district_gathers_seeds_sows_and_harvests()
    {
        const string name = "Itfarmbot";
        ResourceNode field = GameplayData.For(_fixture.Server!.Settings).Nodes.First(n => n.Scene == 1024999 && n.Skill == Planting);
        int grow = FarmDirectory.GrowSeconds;
        var messages = new List<string>();
        using GameClient client = await Join(name, "itfarmbot", messages);
        try
        {
            FarmDirectory.GrowSeconds = 15;
            await BecomePlanter(client, name, field);
            var pilot = new PlayerAutopilot(client, Atlas, TestEnvironment.ClientPath, Say, seed: 5);
            Assert.Contains(Atlas.Nodes.First(n => n.Id == field.Id).Yields, y => Crops070.IsCrop(y.Item));
            // a seed that does not grow wild here (bought, or a task's) must not be sown unasked (FARM-01)
            string foreign = Crops070.All.First(k => k.Level == 1 && Crops070.WildIn(field.Scene).All(w => w.Seed != k.Seed)).Seed;
            var own = Crops070.WildIn(field.Scene).OrderBy(k => k.Level).First();
            OnServer(name, s =>
            {
                Assert.True(s.GiveItem(foreign, 3));
                Assert.True(s.GiveItem(own.Seed, 6));
                return 0;
            });
            // "Gather" / "Search" of a player sows nothing where he happens to stand
            client.Command("Gather");
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
            Assert.Empty(FarmDirectory.Of(_fixture.Server.Context).OwnedBy(name));
            var places = new HashSet<(float, float)>();
            Assert.True(pilot.StartHarvest(field.Id), pilot.LastEnd);
            DateTime deadline = GameClock.UtcNow.AddSeconds(180);
            bool sowed = false, harvested = false;
            using ClockGear gear = ClockGear.WhileMoving(client, also: () => pilot.Status.StartsWith("Farming: waiting", StringComparison.Ordinal));
            while (GameClock.UtcNow < deadline && !(harvested && places.Count >= 3))
            {
                gear.Shift();
                client.Pump();
                pilot.Tick();
                if (OnServer(name, s => s.Sp) < 10) client.Say("/heal");
                foreach (PlantedCrop crop in FarmDirectory.Of(_fixture.Server.Context).OwnedBy(name)) places.Add((crop.X, crop.Z));
                sowed |= places.Count > 0;
                harvested |= Count(name, Crops070.IsCrop) > 0;
                if (pilot.Mode != AutopilotMode.Harvest) break;
                await GameClock.Delay(100);
            }
            gear.Dispose();
            Say($"farm: {pilot.Status} / {pilot.LastEnd}; gathered {pilot.Harvest.Gathered}");
            pilot.Stop();
            Assert.True(sowed, "the script sowed nothing");
            Assert.True(harvested, "the script harvested no crop");
            // several plants, in the field's rows and not on one spot; the foreign seeds are still there
            Assert.True(places.Count >= 3, $"only {places.Count} place(s) sown");
            Assert.All(places, p => Assert.All(places.Where(o => o != p), o => Assert.True(MathF.Sqrt((o.Item1 - p.Item1) * (o.Item1 - p.Item1) + (o.Item2 - p.Item2) * (o.Item2 - p.Item2)) >= Crops070.ClearRadius)));
            Assert.Equal(3, Count(name, i => i == foreign));
            pilot.Stop();
        }
        finally
        {
            FarmDirectory.GrowSeconds = grow;
            foreach (PlantedCrop left in FarmDirectory.Of(_fixture.Server.Context).OwnedBy(name)) FarmDirectory.Of(_fixture.Server.Context).Remove(left);
        }
    }

    /// <summary>Runs the Harvest script for Planting with seeds kept only in the warehouse or only in the ship's cabin.</summary>
    private async Task FarmFromStore(string name, string account, bool cabin)
    {
        ResourceNode field = GameplayData.For(_fixture.Server!.Settings).Nodes.First(n => n.Scene == 1024999 && n.Skill == Planting);
        const string linenSeed = "IDName00004413";
        int grow = FarmDirectory.GrowSeconds;
        var messages = new List<string>();
        using GameClient client = await Join(name, account, messages);
        try
        {
            FarmDirectory.GrowSeconds = 12;
            await BecomePlanter(client, name, field);
            // no seed in the bag: ten Linen seeds in the warehouse, or in the ship's cabin
            OnServer(name, s =>
            {
                foreach (int slot in s.Items.Where(pair => Crops070.IsSeed(pair.Value.Name) || Crops070.IsCrop(pair.Value.Name)).Select(pair => pair.Key).ToList())
                {
                    s.Items.Remove(slot);
                    s.Send(VoyageCentury.Core.Protocol.Packets.ViewPackets.RemoveItem(ViewId.BagItems, slot));
                }
                var seeds = new ItemStack { Name = linenSeed, Photo = _fixture.Server.Context.Data.PhotoOf(linenSeed), Amount = 10 };
                if (cabin)
                {
                    int slot = Enumerable.Range(1, ViewId.CargoSlots).First(i => !s.Cargo.ContainsKey(i));
                    s.Cargo[slot] = seeds;
                    s.Send(VoyageCentury.Core.Protocol.Packets.ViewPackets.AddItem(ViewId.Cargo, slot, ClientSession.ItemProperties(seeds, slot)));
                }
                else
                {
                    s.Character.Warehouse.Clear();
                    s.Character.Warehouse[1] = seeds;
                }
                return 0;
            });
            Assert.True(await client.PumpUntilAsync(() => !client.World.View(ViewId.BagItems)!.Items.Values.Any(p => Crops070.IsSeed(Convert.ToString(p.GetValueOrDefault("Name")) ?? "")), Wait), "seeds left in the bag");
            // The script plans on what the client sees: let the cabin's seeds arrive first, or it may start for the warehouse.
            if (cabin)
                Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.Cargo)?.Items.Values.Any(p => Equals(p.GetValueOrDefault("Name"), linenSeed)) == true, Wait),
                    "the cabin's seeds are not shown");

            var pilot = new PlayerAutopilot(client, Atlas, TestEnvironment.ClientPath, Say, seed: 7);
            pilot.Profile.Harvest.MostPlants = 2;
            pilot.Profile.Harvest.PickWildPlants = false;
            Assert.True(pilot.StartPlanting(linenSeed, field.Id), pilot.LastEnd);
            var statuses = new List<string>();
            DateTime deadline = GameClock.UtcNow.AddSeconds(720);   // walking to the city's warehouse / docker and back takes minutes
            int fetched = 0, harvests = 0, sownAfterHarvest = 0, lastOwned = 0;
            // the walks and the wait for the crops run on a fast game clock
            using ClockGear gear = ClockGear.WhileMoving(client, also: () => pilot.Status.StartsWith("Farming: waiting", StringComparison.Ordinal));
            while (GameClock.UtcNow < deadline && sownAfterHarvest == 0)
            {
                gear.Shift();
                client.Pump();
                pilot.Tick();
                if (statuses.Count == 0 || statuses[^1] != pilot.Status) { statuses.Add(pilot.Status); Say("status: " + pilot.Status); }
                if (OnServer(name, s => s.Sp) < 10) client.Say("/heal");
                fetched = Math.Max(fetched, Count(name, i => i == linenSeed));
                int owned = FarmDirectory.Of(_fixture.Server.Context).OwnedBy(name).Count;
                if (Count(name, Crops070.IsCrop) > 0 && harvests == 0) harvests = 1;
                if (harvests > 0 && owned > lastOwned && pilot.Planting.Sown > 2) sownAfterHarvest = 1;
                lastOwned = owned;
                if (pilot.Mode != AutopilotMode.Harvest) break;
                await GameClock.Delay(100);
            }
            gear.Dispose();
            Say($"farm: {pilot.Status} / {pilot.LastEnd}; sown {pilot.Planting.Sown}, harvested {pilot.Planting.Harvested}");
            pilot.Stop();
            Assert.True(fetched > 0, "the seeds were not fetched");
            Assert.Contains(statuses, st => st.Contains(cabin ? "from the ship's cabin" : "from the warehouse"));
            Assert.Contains(statuses, st => st.StartsWith("Farming: sowing", StringComparison.Ordinal));
            Assert.Contains(statuses, st => st.StartsWith("Farming: waiting for crops", StringComparison.Ordinal));
            Assert.True(harvests > 0, "nothing harvested");
            Assert.True(sownAfterHarvest > 0, "not sown again after the harvest");
            if (cabin) Assert.Equal(0, OnServer(name, s => s.Cargo.Values.Where(i => i.Name == linenSeed).Sum(i => i.Amount)));
            else Assert.DoesNotContain(OnServer(name, s => s.Character.Warehouse.Values.ToList()), i => i.Name == linenSeed);
        }
        finally
        {
            FarmDirectory.GrowSeconds = grow;
            foreach (PlantedCrop left in FarmDirectory.Of(_fixture.Server.Context).OwnedBy(name)) FarmDirectory.Of(_fixture.Server.Context).Remove(left);
        }
    }

    /// <summary>Upper bound of one store run: the walks field -> city -> field take about 5 minutes; the script's own deadline
    /// is 12. A stuck run fails here instead of holding the test host.</summary>
    private static readonly TimeSpan StoreRunLimit = TimeSpan.FromMinutes(15);

    [ClientInstallFact]
    public Task Planting_script_fetches_seeds_from_the_warehouse_sows_harvests_and_sows_again()
        => FarmFromStore("Itfarmbank", "itfarmbank", cabin: false).WaitAsync(StoreRunLimit);

    [ClientInstallFact]
    public Task Planting_script_fetches_seeds_from_the_ship_cabin_sows_harvests_and_sows_again()
        => FarmFromStore("Itfarmship", "itfarmship", cabin: true).WaitAsync(StoreRunLimit);
}
