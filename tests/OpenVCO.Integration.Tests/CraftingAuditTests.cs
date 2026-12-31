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
/// The crafting audit (docs/audit-crafting.md): the craft tool in hand, the learned drawing, the SP a compose costs, the
/// Compose window's "replace with high level materials" flag, ship building's total loss on failure, crafted bonuses, the
/// drawings on sale, and the production stunts that had no effect (Harvesting, Split, Poison).
/// </summary>
[Collection("server")]
public sealed class CraftingAuditTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _notices = new();
    private readonly Dictionary<GameClient, List<ScriptMessage>> _scripts = new();

    public CraftingAuditTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private GameData Data => _fixture.Server!.Context.Data;

    private World World => _fixture.Server!.Context.World;

    private RecipeBook Book => RecipeBook.For(_fixture.Server!.Settings);

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var notices = new List<string>();
        var scripts = new List<ScriptMessage>();
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        client.ScriptReceived += message => { lock (scripts) scripts.Add(message); };
        _notices[client] = notices;
        _scripts[client] = scripts;
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private ClientSession Session(GameClient client) => World.Sessions.First(s => s.Name == Name(client.Options.Account));

    private bool Heard(GameClient client, string fragment)
    {
        lock (_notices[client]) return _notices[client].Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private void Forget(GameClient client)
    {
        lock (_notices[client]) _notices[client].Clear();
        lock (_scripts[client]) _scripts[client].Clear();
    }

    private List<ScriptMessage> Scripts(GameClient client)
    {
        lock (_scripts[client]) return _scripts[client].ToList();
    }

    // The compose window's "Need 12 Level 7 Pure White Lotus": the article's own level, not its place among all crops (323).
    [ClientInstallFact]
    public void A_recipe_names_its_materials_with_their_own_level()
    {
        var wrong = new List<string>();
        foreach (RecipeIngredient ingredient in Book.ByName.Values.SelectMany(r => r.Ingredients))
        {
            int shown = ClientSession.NeedLevel(ingredient, Data.NameOf), own = ItemCatalog.Number(ingredient.Name, "Level");
            if (shown > 0 && own > 0 && shown != own) wrong.Add($"{Data.NameOf(ingredient.Name)}: {shown}, not {own}");
            if (shown > 20) wrong.Add($"{Data.NameOf(ingredient.Name)}: level {shown}");
        }
        Assert.True(wrong.Count == 0, string.Join("; ", wrong.Distinct()));
        RecipeIngredient lotus = Book.ByName["IDName00003659"].Ingredients.Single();
        Assert.Equal(7, ClientSession.NeedLevel(lotus, Data.NameOf));
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task GoAsync(GameClient client, int scene)
    {
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 300);
    }

    private static async Task TeleportAsync(GameClient client, float x, float z)
    {
        client.Say(FormattableString.Invariant($"/tp {x} {z}"));
        await Pump(client, 400);
    }

    /// <summary>Standing recovery of SP stands still while this lives (a fight did that before, but nobody crafts in a fight).</summary>
    private sealed class NoRecovery : IDisposable
    {
        private readonly CharacterRules _rules;
        private readonly int _milliseconds;
        private readonly double _percent;

        public NoRecovery(CharacterRules rules)
        {
            (_rules, _milliseconds, _percent) = (rules, rules.SpRegenerationMilliseconds, rules.SpRegenerationPercentPerSecond);
            (rules.SpRegenerationMilliseconds, rules.SpRegenerationPercentPerSecond) = (int.MaxValue, 0);
        }

        public void Dispose() => (_rules.SpRegenerationMilliseconds, _rules.SpRegenerationPercentPerSecond) = (_milliseconds, _percent);
    }

    private int Carried(ClientSession s, string item)
        => s.Items.Values.Concat(s.Bags[ViewId.BagArticle].Values).Concat(s.Bags[ViewId.BagEquip].Values).Where(stack => stack.Name == item).Sum(stack => stack.Amount);

    private static int SlotOf(GameClient client, int view, string item)
        => client.World.View(view)?.Items.FirstOrDefault(p => p.Value.TryGetValue("Name", out object? n) && Equals(n, item)).Key ?? 0;

    [Client070InstallFact] // the 0.70 recipe families (Metal) and drawings; beta 1.21 has neither
    public async Task Forging_needs_the_hammer_in_hand_the_drawing_learned_and_SP_and_takes_higher_metal_when_asked()
    {
        using GameClient client = await JoinAsync("itcraftforge");
        await GoAsync(client, 1024001);
        List<string> metals = Book.Families["Metal"];
        RecipeDefinition recipe;
        string drawing;
        lock (World.Sync)
        {
            ClientSession s = Session(client);
            s.GrantSkill("SKILL_FOUNDRY", 40);
            // learning the craft hands over the Inferior Hammer and the drawing of its first recipe (ru-forum 2007-07)
            Assert.True(Carried(s, "IDName00003406") > 0, "no hammer from the tutor");
            recipe = Book.All.Where(r => r.Category == "SKILL_FOUNDRY" && r.Drawing.Length > 0).OrderBy(r => r.SkillLevel).ThenBy(r => r.Name, StringComparer.Ordinal).First();
            drawing = recipe.Drawing;
            Assert.True(Carried(s, drawing) > 0, "no drawing from the tutor");
            Assert.True(Book.NeedsTool(recipe));
            // every ingredient given at the next level up of its family (metal -> the next metal), so only the flag lets it work
            foreach (RecipeIngredient ingredient in recipe.Ingredients)
            {
                string higher = Book.HigherMaterials(ingredient.Name).FirstOrDefault() ?? ingredient.Name;
                Assert.True(s.GiveItem(higher, ingredient.Amount * 4));
            }
            s.SetSp(s.MaxSp);
        }
        _output.WriteLine($"recipe {recipe.Name} ({Data.NameOf(recipe.Name)}), drawing {drawing} ({Data.NameOf(drawing)})");
        await Pump(client);
        Assert.DoesNotContain(client.World.Table("MakingItem")!.Rows, row => Equals(row[0], recipe.Name));

        client.Command("MakingItem " + recipe.Name);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "have not learned"), Wait), "crafted without the drawing");
        Assert.True(Heard(client, "shows where to find it"), "the message does not say where to look for the drawing");

        int slot = SlotOf(client, ViewId.BagItems, drawing);
        Assert.NotEqual(0, slot);
        client.UseItem(ViewId.BagItems, slot);
        Assert.True(await client.PumpUntilAsync(() => client.World.Table("MakingItem")!.Rows.Any(row => Equals(row[0], recipe.Name)), Wait),
            "the learned drawing did not add its recipe to the Compose window");
        lock (World.Sync) Assert.Contains(drawing, Session(client).Character.Drawings);

        Forget(client);
        client.Command("MakingItem " + recipe.Name);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "craft tool"), Wait), "crafted without the hammer in hand");

        int hammer = SlotOf(client, ViewId.BagEquip, "IDName00003406");
        Assert.NotEqual(0, hammer);
        client.UseItem(ViewId.BagEquip, hammer);
        await Pump(client, 600);

        Forget(client);
        client.Command("MakingItem " + recipe.Name);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "not enough resources"), Wait), "the exact materials were not asked for");

        // "MakingItem <item> 1": the Compose window's cbxRecover box; the higher metal stands in
        int sp, attempts = 0;
        // no natural recovery between the readings: what the bar loses is what the composes cost
        using var still = new NoRecovery(Data.Rules.Character);
        lock (World.Sync) sp = Session(client).Sp;
        bool made = false;
        for (; attempts < 4 && !made; attempts++)
        {
            Forget(client);
            client.Command("MakingItem " + recipe.Name + " 1");
            Assert.True(await client.PumpUntilAsync(() => Scripts(client).Any(m => m.Text.StartsWith("MakingItemOK", StringComparison.Ordinal) || m.Text.StartsWith("MakingItemFailed", StringComparison.Ordinal)),
                TimeSpan.FromSeconds(recipe.Seconds + 5)), "no compose result");
            made = Scripts(client).Any(m => m.Text.StartsWith("MakingItemOK", StringComparison.Ordinal));
        }
        Assert.True(made, "four composes at 95 % all failed");
        lock (World.Sync)
        {
            ClientSession s = Session(client);
            Assert.Equal(attempts * Book.Rules.SpCost, sp - s.Sp);
            ItemStack product = s.Bags[ViewId.BagEquip].Values.First(stack => stack.Name == recipe.Name);
            _output.WriteLine($"made {Data.NameOf(recipe.Name)}, bonus {(product.Bonus == null ? "none" : string.Join(",", product.Bonus))}, SP {sp} -> {s.Sp}");
            ItemStack worn = s.Bags[ViewId.Equipped].Values.First(stack => stack.Name == "IDName00003406");
            Assert.True(worn.Wear > 0, "the hammer did not wear");
        }
        Assert.True(Heard(client, "You receive"), "no [Gain] line for the product");
    }

    // Cod 2026-12-24 SHIP-13: ship building takes the smith's hammers (Almanac 1.09, 2008: "Foundry or Ship-building").
    [ClientInstallFact]
    public void Every_craft_that_needs_a_tool_can_buy_one_its_worker_may_hold()
    {
        var sold = Data.Npcs.Values.Where(n => n.Shop != null && n.Event.Length == 0).SelectMany(n => n.Shop!.Values.SelectMany(v => v)).ToHashSet();
        var stuck = Book.All.Where(r => Book.NeedsTool(r) && !RecipeBook.ToolsOf(r.Category)
            .Any(t => sold.Contains(t) && Book.ToolFits(t, r) && RecipeBook.ToolSkillLevel(t) <= Math.Max(1, r.SkillLevel))).Select(r => r.Name).ToList();
        Assert.True(stuck.Count == 0, "no tool for " + string.Join(", ", stuck));
        Assert.All(Book.All.Where(r => r.Category == "SKILL_SHIPBUILDING"), r => Assert.True(Book.NeedsTool(r)));
        // the full bots carry the same list
        foreach (string skill in Book.Rules.ToolSkills)
            Assert.Equal(RecipeBook.ToolsOf(skill).ToArray(), OpenVCO.Bots.Behaviours.CraftBehaviour.CraftTools[skill]);
    }

    [ClientInstallFact]
    public void Every_city_with_a_shipyard_sells_a_first_hammer()
    {
        var inUse = Data.Npcs.Values.Where(n => n.Event.Length == 0).ToList();
        var sells = inUse.Where(n => n.Shop != null && n.Shop.Values.Any(v => v.Contains("IDName00003406"))).Select(n => n.Scene / 1000).ToHashSet();
        var yards = inUse.Where(n => n.Name == "Shipyard Boss").Select(n => n.Scene / 1000).Distinct().Where(c => c != 1900).ToList(); // 1900: the prologue
        Assert.True(yards.Count > 40, yards.Count + " cities with a shipyard");
        Assert.Equal([], yards.Where(c => !sells.Contains(c)));
    }

    [ClientInstallFact]
    public async Task Ship_building_needs_the_hammer_in_hand_and_wears_it()
    {
        using GameClient client = await JoinAsync("itcrafthammer");
        await GoAsync(client, 1024001);
        RecipeDefinition recipe = Book.ByName["IDName00003992"]; // Fire Swordfish Figurehead, the first ship-building task
        const string hammer = "IDName00003406";
        lock (World.Sync)
        {
            ClientSession s = Session(client);
            s.GrantSkill("SKILL_SHIPBUILDING", 90); // well above the recipe: at most a few failures
            Assert.Equal(1, s.Bags[ViewId.BagEquip].Values.Concat(s.Items.Values).Count(i => i.Name == hammer)); // the tutor's gift
            if (recipe.Drawing.Length > 0) s.Character.Drawings.Add(recipe.Drawing);
            foreach (RecipeIngredient ingredient in recipe.Ingredients) Assert.True(s.GiveItem(ingredient.Name, ingredient.Amount));
            s.SetSp(s.MaxSp);
        }
        Forget(client);
        client.Command("MakingItem " + recipe.Name);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "in your hand to compose this"), Wait), "built without the hammer in hand");
        lock (World.Sync)
        {
            ClientSession s = Session(client);
            foreach (RecipeIngredient ingredient in recipe.Ingredients) Assert.True(Carried(s, ingredient.Name) >= ingredient.Amount, "materials taken");
            s.MoveGear(ViewId.BagEquip, s.Bags[ViewId.BagEquip].First(p => p.Value.Name == hammer).Key);
        }
        Forget(client);
        client.Command("MakingItem " + recipe.Name);
        Assert.True(await client.PumpUntilAsync(() => Scripts(client).Any(m => m.Text.StartsWith("MakingItemOK", StringComparison.Ordinal) || m.Text.StartsWith("MakingItemFailed", StringComparison.Ordinal)),
            TimeSpan.FromSeconds(recipe.Seconds + 8)), "no compose result");
        lock (World.Sync) Assert.Equal(1, Session(client).Bags[ViewId.Equipped].Values.Single(i => i.Name == hammer).Wear);
    }

    // Cod 2026-12-24 GATHER-01: ore and trees carry the 0.70 names of the objects, not the district's.
    [ClientInstallFact]
    public async Task Ore_heaps_and_trees_are_called_what_they_are()
    {
        using GameClient client = await JoinAsync("itcraftnames");
        await GoAsync(client, 1024999);
        var names = new HashSet<string>();
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        foreach (Entity e in client.World.Entities.Values.Where(e => e.Id >= ClientSession.FirstGatherSpotId && e.Id < FarmDirectory.FirstCropId)) names.Add(e.Name);
        Assert.Contains("Ore stack", names);
        Assert.Contains("Tree", names);
        Assert.DoesNotContain("Mining District", names);
        Assert.DoesNotContain("Timber Felling District", names);
    }

    [ClientInstallFact]
    public async Task Failed_ship_building_loses_every_material_and_out_of_SP_refuses()
    {
        using GameClient client = await JoinAsync("itcraftship");
        await GoAsync(client, 1024001);
        RecipeDefinition recipe = Book.All.Where(r => r.Category == "SKILL_SHIPBUILDING" && r.SuccessPercent > 0).OrderBy(r => r.SkillLevel).ThenBy(r => r.Name, StringComparer.Ordinal).First();
        int saved = recipe.SuccessPercent;
        try
        {
            lock (World.Sync)
            {
                ClientSession s = Session(client);
                s.GrantSkill("SKILL_SHIPBUILDING", Math.Max(1, recipe.SkillLevel));
                if (recipe.Drawing.Length > 0) s.Character.Drawings.Add(recipe.Drawing);
                s.MoveGear(ViewId.BagEquip, s.Bags[ViewId.BagEquip].First(p => RecipeBook.Serves(p.Value.Name, recipe.Category)).Key); // the tutor's hammer
                foreach (RecipeIngredient ingredient in recipe.Ingredients) Assert.True(s.GiveItem(ingredient.Name, ingredient.Amount));
                s.SetSp(Book.Rules.SpCost - 1);
            }
            // no natural recovery before the command arrives (about once in 300 runs it gave the missing SP)
            using (new NoRecovery(Data.Rules.Character))
            {
                client.Command("MakingItem " + recipe.Name);
                Assert.True(await client.PumpUntilAsync(() => Heard(client, "enough SP"), Wait), "composed without SP");
            }

            recipe.SuccessPercent = 1; // 1 % at the recipe's own level: the compose fails
            lock (World.Sync) Session(client).SetSp(100);
            Forget(client);
            client.Command("MakingItem " + recipe.Name);
            Assert.True(await client.PumpUntilAsync(() => Scripts(client).Any(m => m.Text.StartsWith("MakingItem", StringComparison.Ordinal) && !m.Text.StartsWith("MakingItemTimer", StringComparison.Ordinal)),
                TimeSpan.FromSeconds(recipe.Seconds + 5)), "no compose result");
            if (Scripts(client).Any(m => m.Text.StartsWith("MakingItemOK", StringComparison.Ordinal))) return; // the 1 % came up
            lock (World.Sync)
            {
                ClientSession s = Session(client);
                foreach (RecipeIngredient ingredient in recipe.Ingredients)
                    Assert.Equal(0, Carried(s, ingredient.Name));
            }
            Assert.True(Heard(client, "materials are lost"));
        }
        finally
        {
            recipe.SuccessPercent = saved;
        }
    }

    [Client070InstallFact] // 0.70 drawings (beta 1.21 gates no recipe)
    public void Drawings_are_sold_beside_their_articles_and_every_gated_recipe_can_be_learned()
    {
        var sold = Data.Npcs.Values.Where(npc => npc.Shop != null).SelectMany(npc => npc.Shop!.Values).SelectMany(page => page).ToHashSet();
        List<RecipeDefinition> gated = Book.All.Where(r => r.Drawing.Length > 0).ToList();
        _output.WriteLine($"{gated.Count} recipe(s) need one of {gated.Select(r => r.Drawing).Distinct().Count()} drawing(s)");
        Assert.NotEmpty(gated);
        // sold beside its articles, or (high drawings) a quest reward, loot or a pirate's drop (RecipeBook.PlaceDrawings)
        var elsewhere = RecipeBook.ObtainableElsewhere(_fixture.Server!.Settings);
        elsewhere.UnionWith(Book.DrawingDrops.SelectMany(d => d.Drawings));
        Assert.All(gated, recipe => Assert.True(sold.Contains(recipe.Drawing) || elsewhere.Contains(recipe.Drawing), $"{recipe.Drawing} can be had nowhere"));
        _output.WriteLine($"{gated.Select(r => r.Drawing).Distinct().Count(d => !sold.Contains(d))} drawing(s) only from quests, loot or pirates");
        // the craft tools are on sale too (fan shop lists: "Hammer", "Sewing Kit", "Vessel" and their tiers)
        foreach (string tool in new[] { "IDName00003408", "IDName00003409", "IDName00003705", "IDName00003707", "IDName00003687", "IDName00003689" })
            Assert.Contains(tool, sold);
    }

    [Client070InstallFact]
    public void No_shop_sells_a_drawing_or_recipe_that_teaches_nothing()
    {
        bool Paper(string key) => Data.NameOf(key) is var name && (name.Contains("Drawing", StringComparison.Ordinal) || name.EndsWith("Recipe", StringComparison.Ordinal));
        List<(NpcDefinition Npc, string Key)> papers = Data.Npcs.Values.Where(npc => npc.Shop != null)
            .SelectMany(npc => npc.Shop!.Values.SelectMany(page => page).Where(key => Book.IsDrawing(key) || Paper(key)).Select(key => (npc, key))).ToList();
        Assert.True(papers.Count > 100, $"only {papers.Count} drawings on the shelves");
        var useless = papers.Where(p => !Book.IsDrawing(p.Key) || !Book.TaughtBy(p.Key).Any()).Select(p => $"{p.Npc.Id} {p.Npc.Name} in {p.Npc.Scene}: {Data.NameOf(p.Key)} {p.Key}").ToList();
        Assert.True(useless.Count == 0, string.Join("\n", useless));
        // off the shelves since 2026-12-26; players may own some, so names and prices stay
        foreach (string key in new[] { "IDName00003658", "IDName00003664", "IDName00003758", "IDName00003761" })
            Assert.True(Data.NameOf(key) != key && Data.ShopPriceOf(key) > 0 && Data.SellBackOf(key) > 0, key);
        // what the four belong to is still made with the skill alone
        foreach (string made in new[] { "IDName00003659", "IDName00003665", "IDName00000655", "IDName00000667" })
            Assert.Equal("", Book.ByName[made].Drawing);
    }

    [Client070InstallFact]
    public void No_shop_shows_a_drawing_under_two_tabs_or_twice_and_every_family_has_its_drawing()
    {
        List<NpcDefinition> shops = Data.Npcs.Values.Where(npc => npc.Shop != null).ToList();
        Assert.True(shops.Count > 100, $"only {shops.Count} shops");
        var twice = shops.SelectMany(npc => npc.Shop!.Values.SelectMany(page => page)
            .Where(key => Book.IsDrawing(key) || Data.NameOf(key).EndsWith("Drawing", StringComparison.Ordinal) || Data.NameOf(key).EndsWith("Recipe", StringComparison.Ordinal))
            .GroupBy(key => key).Where(same => same.Count() > 1).Select(same => $"{npc.Id} {npc.Name} in {npc.Scene}: {Data.NameOf(same.Key)}")).ToList();
        Assert.True(twice.Count == 0, string.Join("\n", twice));
        // no shop lost one over it: whoever sells an article of the family still sells the drawing
        foreach ((string drawing, string baseItem) in Book.DrawingBases)
        {
            var family = Book.TaughtBy(drawing).Select(recipe => recipe.Name).Append(baseItem).ToHashSet();
            Assert.All(shops.Where(npc => npc.Shop!.Values.Any(page => page.Any(family.Contains))), npc =>
                Assert.True(npc.Shop!.Values.Any(page => page.Contains(drawing)), $"{npc.Id} {npc.Name} in {npc.Scene}: no {Data.NameOf(drawing)}"));
        }
    }

    [ClientInstallFact]
    public async Task Harvesting_takes_several_ripe_plants_and_Split_takes_an_outfit_apart()
    {
        using GameClient client = await JoinAsync("itcraftstunt");
        ResourceNode field = GameplayData.For(_fixture.Server!.Settings).Nodes.First(n => n.Skill == "SKILL_PLANTING" && Data.Scenes.IsSea(n.Scene) == false);
        await GoAsync(client, field.Scene);
        await TeleportAsync(client, field.X, field.Z);
        FarmDirectory farm = FarmDirectory.Of(_fixture.Server!.Context);
        CropKind kind = Crops070.All.First(k => k.Level == 1);
        lock (World.Sync)
        {
            ClientSession s = Session(client);
            for (int i = 0; i < 4; i++)
            {
                PlantedCrop? crop = farm.Sow(kind, field, field.Scene, field.X + i * 2f, 0f, field.Z + 1f, s.Name);
                Assert.NotNull(crop);
                crop!.SownAt = FarmDirectory.Now - (FarmDirectory.GrowSeconds + 5) * 1000L;
            }
            s.GrantSkill("SKILL_PLANTING", 40);
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_PLANTING3", Level = 2 });
            s.SetSp(s.MaxSp);
            s.UseUniqueSkill(s.Character.UniqueSkills.FindIndex(e => e.Key == "US_PLANTING3"));
            Assert.Equal(3, s.LastHarvestingPlants); // 1 + the stunt level
        }

        lock (World.Sync)
        {
            ClientSession s = Session(client);
            s.GrantSkill("SKILL_SEWING", 40);
            RecipeDefinition outfit = Book.All.First(r => r.Category == "SKILL_SEWING" && ClientSession.Unstackable(r.Name) && ItemCatalog.Number(r.Name, "Kind") == 3);
            Assert.True(s.GiveItem(outfit.Name, 1));
            int outfitSlot = s.Bags[ViewId.BagEquip].First(pair => pair.Value.Name == outfit.Name).Key;
            List<(string Item, int Amount)> parts = s.SplitParts(outfit.Name);
            Assert.NotEmpty(parts);
            var before = parts.ToDictionary(p => p.Item, p => Carried(s, p.Item));
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_SEWING4", Level = 1 });
            s.SetSp(s.MaxSp);
            s.UseUniqueSkill(s.Character.UniqueSkills.FindIndex(e => e.Key == "US_SEWING4"), ViewId.BagEquip, outfitSlot);
            Assert.Equal(0, Carried(s, outfit.Name));
            foreach ((string item, int amount) in parts) Assert.Equal(before[item] + amount, Carried(s, item));
            _output.WriteLine($"split {Data.NameOf(outfit.Name)} into {string.Join(", ", parts.Select(p => p.Amount + " " + Data.NameOf(p.Item)))}");
        }
        await Pump(client);
    }

    [ClientInstallFact]
    public async Task Poison_needs_an_alchemy_poison_and_reaches_the_enemies_around_the_target()
    {
        using GameClient client = await JoinAsync("itcraftpoison");
        MonsterDefinition monster = Data.Monsters.Values.Where(m => m.Scene == 1024999 && !m.Aggressive).OrderBy(m => m.Level).First();
        await GoAsync(client, monster.Scene);
        await TeleportAsync(client, monster.X + 1.5f, monster.Z);
        lock (World.Sync)
        {
            ClientSession s = Session(client);
            s.GrantSkill("SKILL_ALCHEMY", 30);
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_ALCHEMY4", Level = 1 });
            s.SetSp(s.MaxSp);
            s.UseUniqueSkill(s.Character.UniqueSkills.FindIndex(e => e.Key == "US_ALCHEMY4"));
        }
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "special poison"), Wait), "Poison worked without a poison");
        lock (World.Sync)
        {
            ClientSession s = Session(client);
            Assert.True(s.GiveItem("IDName00003643", 1));
            s.SetSp(s.MaxSp);
            s.UseUniqueSkill(s.Character.UniqueSkills.FindIndex(e => e.Key == "US_ALCHEMY4"));
            Assert.Equal(0, Carried(s, "IDName00003643"));
            Assert.True(s.LastPoisonTargets >= 1);
            Assert.Equal(5 + 30 / 2, s.PoisonTickDamage(1));
        }
        await Pump(client, ClientSession.PoisonTickMilliseconds + 500);
    }

    /// <summary>Rapid Repair of Foundry and of Sewing: each mends its own kind only, all of it at every level, and every level
    /// above the first takes 20 s off the wait (300 s to 120 s) for the same 200 SP.</summary>
    [ClientInstallTheory]
    [InlineData("US_FOUNDRY3", "SKILL_FOUNDRY", "itrepairarms")]
    [InlineData("US_SEWING3", "SKILL_SEWING", "itrepairwear")]
    public async Task Rapid_repair_mends_its_own_kind_and_waits_less_with_each_level(string key, string skill, string account)
    {
        using GameClient client = await JoinAsync(account);
        Dictionary<string, DateTime> ready;
        lock (World.Sync) // the server lists a captain only after it has sent him the scene; without the lock he may be missing
            ready = (Dictionary<string, DateTime>)typeof(ClientSession)
                .GetField("_skillReady", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(Session(client))!;
        bool weapons = key == "US_FOUNDRY3";
        string Piece(Func<int, bool> kind) => Data.Items.Goods.Keys.First(name => kind(ItemCatalog.Number(name, "Kind"))
            && ItemCatalog.Number(name, "DFGMax") > 20 && ItemCatalog.Number(name, "Unrepairable") == 0);
        string clothes = Piece(kind => kind == 3), hat = Piece(kind => kind == 4);
        string[] arms = [Piece(kind => kind == 5), Piece(kind => kind == 7)];
        for (int level = 1; level <= 10; level++)
            lock (World.Sync)
            {
                ClientSession s = Session(client);
                s.GrantSkill(skill, 60);
                s.Character.UniqueSkills.RemoveAll(e => e.Key == key);
                s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = level });
                var worn = new Dictionary<int, ItemStack> { [1] = new() { Name = clothes, Amount = 1, Wear = 20 }, [2] = new() { Name = hat, Amount = 1, Wear = 20 }, [5] = new() { Name = arms[0], Amount = 1, Wear = 20 }, [6] = new() { Name = arms[1], Amount = 1, Wear = 20 } };
                s.Bags[ViewId.Equipped] = worn;
                ready.Remove(key);
                typeof(ClientSession).GetProperty("MaxSp")!.SetValue(s, Math.Max(s.MaxSp, 250));
                s.SetSp(s.MaxSp);
                int sp = s.Sp;
                Assert.True(sp >= 200, "SP " + sp);
                s.UseUniqueSkill(s.Character.UniqueSkills.FindIndex(e => e.Key == key));
                Assert.Equal(weapons ? 20 : 0, worn[1].Wear);
                Assert.Equal(weapons ? 20 : 0, worn[2].Wear); // the hat goes with the clothes
                Assert.Equal(weapons ? 0 : 20, worn[5].Wear);
                Assert.Equal(weapons ? 0 : 20, worn[6].Wear);
                Assert.Equal(200, sp - s.Sp);
                int wait = 300 - 20 * (level - 1);
                Assert.InRange((ready[key] - GameClock.UtcNow).TotalSeconds, wait - 3, wait + 1); // game time: other tests jump the clock
                // not again before that
                worn[1].Wear = worn[5].Wear = 20;
                s.SetSp(s.MaxSp);
                s.UseUniqueSkill(s.Character.UniqueSkills.FindIndex(e => e.Key == key));
                Assert.Equal(40, worn[1].Wear + worn[5].Wear);
            }
        await Pump(client);
        Assert.Contains(Scripts(client), m => m.Text.Contains($"UniqueSkillReload {key} 300000"));
        Assert.Contains(Scripts(client), m => m.Text.Contains($"UniqueSkillReload {key} 120000"));
    }

    /// <summary>Armor Maintenance (US_SEWING2) spares clothes and hats 5 % of the wear a level, and no weapon.</summary>
    [ClientInstallFact]
    public async Task Armor_maintenance_spares_clothes_and_hats()
    {
        using GameClient client = await JoinAsync("ithatcare");
        var wearDown = typeof(ClientSession).GetMethod("WearDown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        lock (World.Sync)
        {
            ClientSession s = Session(client);
            s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = "US_SEWING2", Level = 10 });
            foreach (int kind in new[] { 3, 4, 5 })
            {
                string name = Data.Items.Goods.Keys.First(n => ItemCatalog.Number(n, "Kind") == kind && ItemCatalog.Number(n, "DFGMax") > 20 && ItemCatalog.Number(n, "Unrepairable") == 0);
                var piece = new ItemStack { Name = name, Amount = 1 };
                s.Bags[ViewId.Equipped] = new Dictionary<int, ItemStack> { [1] = piece };
                int lost = 0;
                for (int i = 0; i < 600; i++)
                {
                    piece.Wear = 0;
                    wearDown.Invoke(s, [1, piece, 1, ViewId.Equipped]);
                    lost += piece.Wear;
                }
                if (kind == 5) Assert.Equal(600, lost);
                else Assert.InRange(lost, 210, 390);
            }
        }
    }
}
