using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Crafting drawings (docs/audit-crafting.md section 7): a drawing is used up when it is learned (one from a stack, the bag
/// view told at once, the record saved so a relog agrees), a known drawing is refused and kept.
/// </summary>
[Collection("server")]
public sealed class CraftingDrawingsTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public CraftingDrawingsTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private GameData Data => _fixture.Server!.Context.Data;

    private World World => _fixture.Server!.Context.World;

    private RecipeBook Book => RecipeBook.For(_fixture.Server!.Settings);

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var notices = new List<string>();
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _notices[client] = notices;
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private ClientSession? Find(string account) => World.Sessions.FirstOrDefault(s => s.Name == Name(account));

    private bool Heard(GameClient client, string fragment)
    {
        lock (_notices[client]) return _notices[client].Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static int SlotOf(GameClient client, int view, string item)
        => client.World.View(view)?.Items.FirstOrDefault(p => p.Value.TryGetValue("Name", out object? n) && Equals(n, item)).Key ?? 0;

    private static long AmountIn(GameClient client, int view, int slot)
        => client.World.View(view)?.Items.TryGetValue(slot, out var props) == true && props.TryGetValue("Amount", out object? a) ? Convert.ToInt64(a) : 0;

    private static int ServerAmount(ClientSession s, string item) => s.Items.Values.Where(stack => stack.Name == item).Sum(stack => stack.Amount);

    [Client070InstallFact] // 0.70 drawings
    public async Task Learning_a_drawing_uses_one_up_survives_a_relog_and_a_known_drawing_is_refused_and_kept()
    {
        const string account = "itdrawlearn";
        // a gated Foundry recipe whose drawing is not the tutor's first one
        RecipeDefinition recipe = Book.All.Where(r => r.Category == "SKILL_FOUNDRY" && r.Drawing.Length > 0)
            .OrderBy(r => r.SkillLevel).ThenBy(r => r.Name, StringComparer.Ordinal).Skip(1).First(r => Book.TaughtBy(r.Drawing).All(t => t.SkillLevel > 1));
        string drawing = recipe.Drawing;
        _output.WriteLine($"drawing {drawing} ({Data.NameOf(drawing)}) teaches {string.Join(", ", Book.TaughtBy(drawing).Select(r => Data.NameOf(r.Name)))}");

        GameClient client = await JoinAsync(account);
        lock (World.Sync)
        {
            ClientSession s = Find(account)!;
            s.GrantSkill("SKILL_FOUNDRY", 40);
            s.Character.Drawings.Remove(drawing);
            Assert.True(s.GiveItem(drawing, 2));
            Assert.Equal(2, ServerAmount(s, drawing));
        }
        Assert.True(await client.PumpUntilAsync(() => SlotOf(client, ViewId.BagItems, drawing) != 0, Wait), "the drawings did not reach the bag");
        int slot = SlotOf(client, ViewId.BagItems, drawing);
        Assert.Equal(2, AmountIn(client, ViewId.BagItems, slot));

        // right-click: learned, one of the two used up, the bag view updated at once
        client.UseItem(ViewId.BagItems, slot);
        Assert.True(await client.PumpUntilAsync(() => AmountIn(client, ViewId.BagItems, slot) == 1, Wait), "the bag still shows two drawings");
        Assert.True(await client.PumpUntilAsync(() => client.World.Table("MakingItem")?.Rows.Any(row => Equals(row[0], recipe.Name)) == true, Wait), "the recipe did not join the Compose window");
        Assert.True(Heard(client, "You have learned"));
        // the Compose window names the skill level the recipe needs (Cod 2026-12-24, UI-08)
        object[] shown = client.World.Table("MakingItem")!.Rows.First(row => Equals(row[0], recipe.Name));
        Assert.Equal(Math.Max(1, recipe.SkillLevel), Convert.ToInt32(shown[client.World.Table("MakingItem")!.ColumnIndex("Level")]));
        lock (World.Sync)
        {
            ClientSession s = Find(account)!;
            Assert.Contains(drawing, s.Character.Drawings);
            Assert.Equal(1, ServerAmount(s, drawing));
        }

        // the same drawing again: refused, nothing taken
        client.UseItem(ViewId.BagItems, slot);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "You already know"), Wait), "a known drawing was not refused");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Assert.Equal(1, AmountIn(client, ViewId.BagItems, slot));
        lock (World.Sync) Assert.Equal(1, ServerAmount(Find(account)!, drawing));

        // relog: the saved character agrees with what the server showed
        client.Dispose();
        for (int i = 0; i < 50 && Find(account) != null; i++) await Task.Delay(100);
        Assert.Null(Find(account));
        GameClient again = await JoinAsync(account);
        lock (World.Sync)
        {
            ClientSession s = Find(account)!;
            Assert.Contains(drawing, s.Character.Drawings);
            Assert.Equal(1, ServerAmount(s, drawing));
        }
        Assert.True(await again.PumpUntilAsync(() => SlotOf(again, ViewId.BagItems, drawing) is var at && at != 0 && AmountIn(again, ViewId.BagItems, at) == 1, Wait),
            "after the relog the bag does not show the one drawing left");
        Assert.True(await again.PumpUntilAsync(() => again.World.Table("MakingItem")?.Rows.Any(row => Equals(row[0], recipe.Name)) == true, Wait),
            "after the relog the learned recipe is missing from the Compose window");

        // the last copy is used up only by a character that does not know it yet: still refused here
        again.UseItem(ViewId.BagItems, SlotOf(again, ViewId.BagItems, drawing));
        Assert.True(await again.PumpUntilAsync(() => Heard(again, "You already know"), Wait));
        lock (World.Sync) Assert.Equal(1, ServerAmount(Find(account)!, drawing));
        again.Dispose();
    }

    /// <summary>What a player can get without crafting: shops, gathering nodes, starter kit, quest rewards, land and sea loot, the
    /// trade captains' drawings and the sea drawing drops; then whatever a recipe makes from those (its drawing had too).</summary>
    private HashSet<string> Obtainable()
    {
        var have = RecipeBook.ObtainableElsewhere(_fixture.Server!.Settings);
        foreach (ItemStack stack in Data.Items.StarterItems.Concat(Data.Items.StarterEquipment)) have.Add(stack.Name);
        foreach (NpcDefinition npc in Data.Npcs.Values.Where(n => n.Shop != null))
            foreach (List<string> page in npc.Shop!.Values) have.UnionWith(page);
        foreach (ResourceNode node in GameplayData.For(_fixture.Server!.Settings).Nodes)
            foreach (NodeYield y in node.Yields) have.Add(y.Item);
        foreach (DrawingDrop drop in Book.DrawingDrops) have.UnionWith(drop.Drawings);
        // planting: wild plants of the agricultural districts give seeds, a sown seed gives its crop
        foreach (CropKind kind in Crops070.All)
            if (have.Contains(kind.Seed) || Crops070.WildScenesOf(kind.Seed).Any()) have.UnionWith([kind.Seed, kind.Crop]);
        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (RecipeDefinition r in Book.All)
                if (!have.Contains(r.Name) && r.Ingredients.All(i => have.Contains(i.Name)) && (r.Drawing.Length == 0 || have.Contains(r.Drawing)))
                    changed |= have.Add(r.Name);
        }
        return have;
    }

    [Client070InstallFact] // generated 0.70 recipes
    public void Every_recipe_makes_an_article_with_item_data_from_materials_a_player_can_get()
    {
        var have = Obtainable();
        var noData = Book.All.Where(r => ItemCatalog.Find(r.Name) == null && !Data.Items.Goods.ContainsKey(r.Name)
                                         || Data.PriceOf(r.Name) <= 0 && ItemCatalog.Text(r.Name, "GoodsType").Length == 0).Select(r => r.Name).ToList();
        Assert.True(noData.Count == 0, "recipe products without item data: " + string.Join(", ", noData.Take(20)));
        // The 0.70 dragon gear upgrades a refined weapon and a legendary one: refining is not in the server yet and the legendaries
        // drop from nothing we spawn, so those few recipes show in the Compose window but cannot be made (docs/audit-crafting.md).
        bool Dragon(RecipeDefinition r) => Data.NameOf(r.Name).Contains(" Dragon ", StringComparison.Ordinal);
        var waiting = Book.All.Where(r => Dragon(r) && r.Ingredients.Any(i => !have.Contains(i.Name))).ToList();
        Assert.True(waiting.Count <= 11, $"{waiting.Count} dragon gear recipes wait for refined or legendary weapons");
        var stuck = Book.All.Where(r => !Dragon(r)).SelectMany(r => r.Ingredients.Where(i => !have.Contains(i.Name)).Select(i => $"{Data.NameOf(r.Name)} <- {i.Name} ({Data.NameOf(i.Name)})")).ToList();
        _output.WriteLine($"{Book.All.Count} recipes, {have.Count} obtainable articles, {stuck.Count} unobtainable material(s), {waiting.Count} dragon recipe(s) waiting");
        Assert.True(stuck.Count == 0, "materials nobody can get: " + string.Join("; ", stuck.Take(30)));
        var unlearnable = Book.All.Where(r => r.Drawing.Length > 0 && Book.IsDrawing(r.Drawing) && !have.Contains(r.Drawing)).Select(r => $"{Data.NameOf(r.Name)} needs {Data.NameOf(r.Drawing)}").ToList();
        Assert.True(unlearnable.Count == 0, "gated recipes whose drawing nobody can get: " + string.Join("; ", unlearnable.Take(30)));
        // the second pass (data/game/research-070/items/crafting_products_070.csv) enabled the products it had numbers for
        foreach (string product in new[] { "IDName00003639", "IDName00003753", "IDName00000694", "IDName_XZB003003" })
            Assert.Contains(Book.All, r => r.Name == product);
    }

    [Client070InstallFact] // generated 0.70 quests and recipes
    public async Task Quest_drawing_rewards_are_drawing_articles_that_are_granted_on_completion()
    {
        var chooser = new QuestRewards.Chooser(false, "", "", _ => 0, Data.NameOf);
        QuestBook quests = QuestBook.For(_fixture.Server!.Settings);
        var rewarding = quests.Quests.Where(q => q.RewardItems.Any(i => Book.IsDrawing(i.Name))).ToList();
        _output.WriteLine($"{rewarding.Count} quests give a drawing");
        Assert.True(rewarding.Count >= 60, $"only {rewarding.Count} quests give a drawing");
        foreach (QuestDefinition q in rewarding)
            foreach (QuestItem item in q.RewardItems.Where(i => Book.IsDrawing(i.Name)))
            {
                // "Drawing", or "Task" for a few quest drawings of the client (Ares Helmet Drawing, Low-level Poison Recipe)
                Assert.Contains(ItemCatalog.Text(item.Name, "GoodsType"), new[] { "Drawing", "Task" });
                Assert.True(QuestRewards.Granted(q, chooser, q.RewardChoice ? item : null).Any(g => g.Name == item.Name), $"quest {q.Id} lists {item.Name} but does not grant it");
            }
        // one in play: a hunt quest done and reported, the drawing reaches the bag
        QuestDefinition quest = rewarding.Where(q => q.Kind == QuestKind.Kill && q.ReturnTo != 0 && !q.RewardChoice && q.Fee == 0 && q.Requires.Count == 0)
            .OrderBy(q => q.Id).First();
        string drawing = quest.RewardItems.First(i => Book.IsDrawing(i.Name)).Name;
        _output.WriteLine($"quest {quest.Id} {quest.Name}: {drawing} ({Data.NameOf(drawing)})");
        const string account = "itdrawquest";
        GameClient client = await JoinAsync(account);
        lock (World.Sync)
        {
            ClientSession s = Find(account)!;
            s.Character.Quests.Add(new QuestProgress { Id = quest.Id, Count = Math.Max(1, quest.Count) });
            s.OnNpcTalked(quest.ReturnTo);
            Assert.Contains(s.Character.CompletedQuests, p => p.Id == quest.Id);
            Assert.Equal(1, ServerAmount(s, drawing));
        }
        Assert.True(await client.PumpUntilAsync(() => SlotOf(client, ViewId.BagItems, drawing) != 0, Wait), "the reward drawing did not reach the bag");
        client.Dispose();
    }

    private sealed class Always(int value) : Random
    {
        public override int Next(int maxValue) => Math.Min(value, maxValue - 1);
    }

    [Client070InstallFact] // generated 0.70 recipes
    public void Every_command_weapon_drawing_of_a_captain_is_an_article_that_teaches_its_weapon()
    {
        var taught = new HashSet<string>(StringComparer.Ordinal);
        for (int level = 1; level <= 10; level++)
        {
            string[] drawings = SeaWorld.CaptainDrawings(level);
            Assert.Equal(4, drawings.Length);
            foreach (string drawing in drawings)
            {
                Assert.True(ItemCatalog.Find(drawing) != null && Data.Items.Goods.ContainsKey(drawing), $"level {level}: {drawing} is no article");
                Assert.Contains("Drawing", Data.NameOf(drawing));
                RecipeDefinition weapon = Assert.Single(Book.TaughtBy(drawing));
                Assert.True(taught.Add(weapon.Name), $"{weapon.Name} is taught twice");
                Assert.Equal(Math.Max(1, (level - 1) * 10 + 1), weapon.SkillLevel); // the level is asked when the weapon is made
            }
            // the four drawings of a level cost the same
            Assert.Single(drawings.Select(Data.PriceOf).Distinct());
        }
    }

    [Client070InstallFact] // generated 0.70 recipes and quests
    public async Task The_three_weapons_whose_drawings_were_missing_are_asked_of_nobody_without_a_way_to_make_them_and_old_ones_stay_usable()
    {
        string[] weapons = ["IDName_XZB000009", "IDName_XZB000016", "IDName_XZB000024"];
        var have = Obtainable();
        QuestBook quests = QuestBook.For(_fixture.Server!.Settings);
        foreach (string weapon in weapons)
        {
            RecipeDefinition recipe = Assert.Single(Book.All, r => r.Name == weapon);
            Assert.True(recipe.Drawing.Length > 0 && have.Contains(recipe.Drawing), $"nobody can get the drawing of {Data.NameOf(weapon)}");
            // a quest that asks for the weapon must leave a way to it
            foreach (QuestDefinition q in quests.Quests.Where(q => !quests.IsHidden(q.Id) && (q.Item == weapon || q.Requires.Concat(q.Targets).Any(i => i.Name == weapon))))
                Assert.True(have.Contains(weapon), $"quest {q.Id} asks for {Data.NameOf(weapon)}");
        }

        const string account = "itdrawowner";
        GameClient client = await JoinAsync(account);
        lock (World.Sync)
        {
            ClientSession s = Find(account)!;
            s.GrantSkill("SKILL_FOUNDRY", 120);
            MarketPricing pricing = MarketPricing.Of(_fixture.Server!.Context);
            foreach (string weapon in weapons)
            {
                RecipeDefinition recipe = Book.ByName[weapon];
                Assert.DoesNotContain(recipe.Drawing, s.Character.Drawings);
                Assert.False(s.KnowsRecipe(recipe));
                // a craft order asks for it only with the drawing known, or on sale
                if (!pricing.ShopSells(recipe.Drawing)) Assert.DoesNotContain(BountyDirectory.Of(_fixture.Server!.Context).RecipesFor(s, "SKILL_FOUNDRY"), r => r.Name == weapon);

                // one made before the drawing existed is still worn
                string skill = ItemCatalog.Text(weapon, "NeedSkill");
                if (skill.Length > 0) s.GrantSkill(skill, Math.Max(1, ItemCatalog.Number(weapon, "NeedSkillLevel")));
                foreach (string any in ItemCatalog.Text(weapon, "NeedAnySkill").Split(',', StringSplitOptions.RemoveEmptyEntries))
                    s.GrantSkill(any, Math.Max(1, ItemCatalog.Number(weapon, "NeedAnySkillLevel")));
                s.Character.Rank = Math.Max(s.Character.Rank, ItemCatalog.Number(weapon, "NeedRank")); // the title it always asked for
                Assert.True(s.GiveItem(weapon, 1));
                (int view, int index) = s.Bags.Where(b => b.Key != ViewId.Equipped).SelectMany(b => b.Value.Where(i => i.Value.Name == weapon).Select(i => (b.Key, i.Key))).Single();
                s.MoveGear(view, index);
                Assert.True(s.Bags[ViewId.Equipped].Values.Any(i => i.Name == weapon), $"{Data.NameOf(weapon)} made earlier cannot be worn");
            }
        }
        client.Dispose();
    }

    [Client070InstallFact] // generated 0.70 recipes
    public void Pirate_captains_and_sea_bosses_drop_their_sourced_drawings()
    {
        SeaCombatData sea = SeaContent.Load(_fixture.Server!.Settings);
        var spawnNames = sea.WorldSpawns.Select(s => s.Name).Where(n => n.Length > 0).ToHashSet();
        Assert.True(Book.DrawingDrops.Count >= 20, $"only {Book.DrawingDrops.Count} sea drawing drops");
        foreach (DrawingDrop drop in Book.DrawingDrops)
        {
            Assert.InRange(drop.ChancePercent, 1, 10); // no source gives a rate: estimates on the slow side
            Assert.Contains("[estimate]", drop.Source);
            Assert.All(drop.Drawings, d => Assert.True(Book.IsDrawing(d), $"{drop.Target}: {d} is no drawing article"));
            if (drop.Target.StartsWith("ship:", StringComparison.Ordinal))
            {
                string ship = drop.Target[5..];
                Assert.True(spawnNames.Contains(ship) || SeaNpcs.Load(_fixture.Server!.Settings).Ships.Any(s => s.Name == ship), $"no sea ship named {ship}");
                Assert.NotNull(Book.RollSeaDrawing(ship, 0, false, new Always(0)));
                Assert.Null(Book.RollSeaDrawing(ship, 0, false, new Always(99)));
            }
            else
            {
                int rank = int.Parse(drop.Target[5..]);
                Assert.InRange(rank, 1, 13);
                Assert.NotNull(Book.RollSeaDrawing("Pirate", rank, false, new Always(0)));
                Assert.Null(Book.RollSeaDrawing("Merchant", rank, true, new Always(0))); // traffic keeps its own command-weapon drawing
            }
        }
        // sourced: woniu captain pages give the low captains' drawings, the 52pk table Barbarossa's
        Assert.Contains(Book.DrawingDrops, d => d.Target == "rank:1");
        Assert.Contains(Book.DrawingDrops, d => d.Target == "ship:Barbarossa II");
    }
}
