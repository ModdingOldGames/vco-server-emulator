using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// What a starter character can carry for the tasks of the profession chain: 745 "Warm Cloth" (10 Wool, 5 Fine Wool) and the
/// deposit of 755 "Finance Management" (a player's report, 2026-12-24).
/// </summary>
[Collection("server")]
public sealed class QuestLoadTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private const string Wool = "IDName00000248", FineWool = "IDName00000250";
    private const int WarmCloth = 745, Finance = 755;

    private World World => fixture.Server!.Context.World;
    private QuestBook Book => QuestBook.For(fixture.Server!.Settings);

    private async Task<(GameClient Client, List<string> Said)> Join(string name)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret" });
        var said = new List<string>();
        client.SystemMessageReceived += m => { output.WriteLine($"[{name}] {m.Text}"); lock (said) said.Add(m.Text); };
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return (client, said);
    }

    private T On<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(World.Sessions.Single(s => s.Name == client.Options.Account));
    }

    /// <summary>745 says which animals carry its wool and where the nearest are (a player's report, 2026-12-25), and it is true.</summary>
    [Client070InstallFact]
    public void Warm_Cloth_names_the_animals_that_carry_its_wool()
    {
        string tip = Book.Find(WarmCloth)!.Tip;
        GameplayData gameplay = GameplayData.For(fixture.Server!.Settings);
        foreach (string animal in new[] { "Goat", "Bellwether" })
        {
            Assert.Contains(animal, tip);
            var herd = fixture.Server!.Context.Data.Monsters.Values.Where(m => m.Scene == 1024999 && m.Name == animal && m.SummonedBy.Length == 0).ToList();
            Assert.NotEmpty(herd);
            foreach (MonsterDefinition one in herd)
            {
                int Chance(string item) => gameplay.LootFor(one).Where(d => d.Item == item).Select(d => d.ChancePercent).FirstOrDefault();
                Assert.InRange(Chance(FineWool), 1, Chance(Wool) - 1);
            }
        }
    }

    /// <summary>The armour tasks name the craft level (and the drawing) their armour really needs.</summary>
    [Client070InstallFact]
    public void The_armour_tasks_name_the_tailors_level()
    {
        foreach ((int id, string armour, string drawing) in new[] { (83603, "IDName00000685", ""), (84802, "IDName00000717", "Royal Knight Armor Drawing") })
        {
            string tip = Book.Find(id)!.Tip;
            RecipeDefinition recipe = RecipeBook.For(fixture.Server!.Settings).ByName[armour];
            Assert.Contains($"Sewing level {recipe.SkillLevel}", tip);
            Assert.Equal(drawing.Length > 0, recipe.Drawing.Length > 0);
            Assert.Contains(drawing, tip);
        }
        // the drawing can be had: the Master of Alliance in Malacca gives it to an alchemist (85001 "Mystic Gift")
        QuestCompletability check = QuestCompletability.Check(fixture.Server!.Settings, fixture.Server.Context.Data, Book);
        Assert.Contains("IDName00003776", check.Obtainable);
        Assert.Contains(85001, check.Completable);
        Assert.Contains("Master of Alliance in Malacca", Book.Find(84802)!.Tip);
        Assert.Contains(84802, check.Completable);
    }

    /// <summary>A player's film (rc12, 2026-12-25): eleven Wool in the bag filled a ship of 330. What he finds weighs on him, and
    /// lightly; the ship keeps her room for what is bought.</summary>
    [Client070InstallFact]
    public async Task Eleven_wool_in_the_bag_leave_the_ship_empty()
    {
        (GameClient client, List<string> said) = await Join("Itloadwool");
        using GameClient _ = client;
        (int slot, float before) = On(client, s =>
        {
            s.StartQuest(Book.Find(WarmCloth)!);
            foreach (Dictionary<int, ItemStack> page in new[] { s.Bags[ViewId.ShipEquip], s.Bags[ViewId.ShipArticle], s.Cargo }) page.Clear();
            s.RefreshLoad();
            float load = Load(s);
            Assert.Equal(0, s.ShipLoad);
            for (int n = 1; n <= 11; n++) Find(s, Wool);
            s.RefreshLoad();
            Assert.Equal((11, 0), (s.Owned(Wool), s.ShipLoad));
            Assert.Equal(load + 11 * ItemCatalog.FoundGoodsWeight, Load(s), 2);
            Assert.Equal(30f, ItemCatalog.Weight(Wool)); // in trade it stays a bale
            // bought goods fill the ship with their full weight
            s.Cargo[1] = new ItemStack { Name = Wool, Photo = s.Context.Data.PhotoOf(Wool), Amount = s.ShipLoadMax / 30, Cost = 100 };
            Assert.Equal(s.ShipLoadMax / 30 * 30, s.ShipLoad);
            Assert.StartsWith("Your ship cannot carry 1 x Wool: its load is ", s.HoldRefusal(Wool, 1, always: true));
            Find(s, Wool); // a full ship keeps nobody from picking up the twelfth
            Assert.Equal(12, s.Items.Values.Where(i => i.Name == Wool).Sum(i => i.Amount));
            return (s.Items.First(i => i.Value.Name == Wool).Key, load);
        });
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.BagItems)?.Items.GetValueOrDefault(slot)?.GetValueOrDefault("Weight") is { } shown
            && Math.Abs(Convert.ToSingle(shown) - ItemCatalog.FoundGoodsWeight) < 0.01f, Wait), "the bag does not show the weight that counts");
        lock (said) Assert.DoesNotContain(said, l => l.StartsWith("Your ship cannot carry", StringComparison.Ordinal) || l.StartsWith("Your bag is full", StringComparison.Ordinal));
    }

    /// <summary>QUEST-07: what tasks ask for never fills the bag; the weight of trade goods and gear stays.</summary>
    [Client070InstallFact]
    public void Quest_articles_drawings_and_monster_parts_weigh_nothing()
    {
        Assert.NotNull(fixture.Server);
        Assert.All(ItemCatalog.Names.Where(i => ItemCatalog.Text(i, "GoodsType") is "Task" or "Drawing").Where(i => !ItemCatalog.MapPiece(i)), i => Assert.Equal(0f, ItemCatalog.Weight(i)));
        foreach (string item in new[] { "DJ002263", "propDJ3102", "IDName00000965", "IDName00001054" }) Assert.Equal(0f, ItemCatalog.Weight(item)); // evidence, voucher, first and last monster part
        Assert.Equal(30f, ItemCatalog.Weight(Wool));
        Assert.Equal(20f, ItemCatalog.Weight("IDName00000347")); // Cutlass
        Assert.Equal(1f, ItemCatalog.Weight("IDName00003823")); // Pig Iron
    }

    /// <summary>Owner's decision, 2026-12-29: a piece of a treasure map weighs 0.1, everywhere with its decimal.</summary>
    [Client070InstallFact]
    public async Task Map_pieces_weigh_a_tenth_in_every_place()
    {
        string[] pieces = ["cbtsp1", "cbtsp2", "cbtsp3", "cbtsp4", "cbtsp5"];
        Assert.Equal(pieces, ItemCatalog.Names.Where(ItemCatalog.MapPiece).Order());
        Assert.All(pieces, i => Assert.Equal(0.1f, ItemCatalog.Weight(i)));
        (GameClient client, List<string> _) = await Join("Itloadmap");
        using GameClient __ = client;
        (float before, int slot, int page) = On(client, s =>
        {
            s.RefreshLoad();
            float load = Load(s);
            foreach (string piece in pieces) Assert.True(s.GiveItem(piece, 3));
            s.RefreshLoad();
            Assert.Equal(load + 1.5f, Load(s), 2);
            (int view, Dictionary<int, ItemStack> bag) = new[] { (ViewId.BagItems, s.Items), (ViewId.BagArticle, s.Bags[ViewId.BagArticle]), (ViewId.BagEquip, s.Bags[ViewId.BagEquip]) }
                .First(p => p.Item2.Values.Any(i => i.Name == "cbtsp1"));
            var three = new ItemStack { Name = "cbtsp1", Amount = 3 };
            Assert.Equal(0.3f, PackAnimalCatalog.Weight(three), 3);
            // ten of them are one of load in the hold, not ten and not nothing
            int hold = s.ShipLoad;
            s.Bags[ViewId.ShipArticle][20] = new ItemStack { Name = "cbtsp1", Amount = 10 };
            Assert.Equal(hold + 1, s.ShipLoad);
            s.Bags[ViewId.ShipArticle].Remove(20);
            s.OpenWarehouse(0);
            return (load, bag.First(i => i.Value.Name == "cbtsp1").Key, view);
        });
        Assert.True(await client.PumpUntilAsync(() => client.World.View(page)?.Items.GetValueOrDefault(slot)?.GetValueOrDefault("Weight") is { } shown
            && Math.Abs(Convert.ToSingle(shown) - 0.1f) < 0.001f, Wait), "the tooltip does not get 0.1");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Properties.GetValueOrDefault("Load") is { } sent && Math.Abs(Convert.ToSingle(sent) - before - 1.5f) < 0.01f, Wait), "the load comes without its decimal");
        float box = On(client, s => Convert.ToSingle(s.Properties.GetValueOrDefault("BoxLoad", 0f)));
        client.Command($"Select {page} 0 {slot}");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Properties.GetValueOrDefault("BoxLoad") is { } sent && Math.Abs(Convert.ToSingle(sent) - box - 0.3f) < 0.01f, Wait), "the warehouse does not show 0.3");
        Assert.True(await client.PumpUntilAsync(() => On(client, s => Math.Abs(Load(s) - before - 1.2f) < 0.01f), Wait), "the bag did not get lighter by 0.3");
    }

    private static float Load(ClientSession s) => Convert.ToSingle(s.Properties["Load"]);

    /// <summary>Light goods in the bag are no second hold: what was bought stays in the cabin by every way out, salvaged goods come
    /// out in port and not at sea, and a task counts them where they lie.</summary>
    [Client070InstallFact]
    public async Task Only_salvaged_goods_come_out_of_the_cabin_and_only_in_port()
    {
        (GameClient client, List<string> said) = await Join("Itloadabuse");
        using GameClient __ = client;
        On(client, s =>
        {
            s.Cargo.Clear();
            s.Cargo[1] = new ItemStack { Name = Wool, Photo = s.Context.Data.PhotoOf(Wool), Amount = 3, Cost = 100 };
            NpcDefinition docker = s.Context.Data.Npcs.Values.First(n => n.Scene == s.Scene && n.Options.Any(o => o.Action == DialogueAction.Sail));
            s.TeleportTo(docker.X, docker.Z);
            Assert.True(s.NearOwnShip());
            Assert.True(s.TakeFromCabin(ViewId.Cargo, 1));
            s.OpenWarehouse(0);
            Assert.True(s.OnWarehouseSelect(ViewId.Cargo, 0, 1));
            return 0;
        });
        client.Command("AskPostSellOpen");
        client.Command($"AskPostSellPut {ViewId.Cargo} 1");
        client.Command("AskPostSellSell 3 500 24");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(800));
        On(client, s =>
        {
            Assert.Equal(3, s.Cargo[1].Amount);
            Assert.DoesNotContain(s.Items.Values.Concat(s.Character.Warehouse.Values), i => i.Name == Wool);
            Assert.Equal(3, s.Owned(Wool)); // a task still counts them
            // salvaged: no cost
            s.Cargo[1].Cost = 0;
            System.Reflection.PropertyInfo sea = typeof(ClientSession).GetProperty(nameof(ClientSession.AtSea))!;
            sea.SetValue(s, true);
            Assert.True(s.TakeFromCabin(ViewId.Cargo, 1));
            sea.SetValue(s, false);
            Assert.Equal(3, s.Cargo[1].Amount);
            Assert.True(s.TakeFromCabin(ViewId.Cargo, 1));
            Assert.Equal((0, 3), (s.Cargo.Count, s.Items.Values.Where(i => i.Name == Wool).Sum(i => i.Amount)));
            return 0;
        });
        lock (said) Assert.Contains(said, l => l.StartsWith("Trade goods stay in the ship's cabin", StringComparison.Ordinal));
    }

    /// <summary>200 Wool in the bag (a save from before 0.2.0, or a long hunt): he walks instead of running, and can still sell, store and
    /// throw away; and what the tasks ask to be found on foot never brings him there.</summary>
    [Client070InstallFact]
    public async Task Two_hundred_wool_slow_a_captain_and_never_stop_him()
    {
        (GameClient client, List<string> _) = await Join("Itloadtwohundred");
        using GameClient __ = client;
        int slot = On(client, s =>
        {
            s.RefreshLoad();
            float own = Load(s), most = Convert.ToSingle(s.Properties["LoadMax"]);
            output.WriteLine($"MEAS starter carries {own}/{most}; runs with {(int)((most * 0.9f - own) / 0.5f)} more goods");
            for (int n = 0; n < 200; n++) Assert.True(s.GiveItem(Wool, 1));
            s.RefreshLoad();
            Assert.True(s.Overloaded);
            output.WriteLine($"MEAS with 200 Wool {Load(s)}/{most}");
            Assert.True(s.GiveItem(FineWool, 1), "an overloaded captain cannot pick up");
            (float x, float z) = s.Mover!.Now();
            s.MoveTo(x + 3, z);
            if (s.Mover.SecondsLeft <= 0) s.MoveTo(x, z + 3);
            Assert.True(s.Mover.SecondsLeft > 0 && s.Mover.Speed > 0, "he stands still");
            output.WriteLine($"MEAS speed {s.Mover.Speed} for {s.Mover.SecondsLeft} s");
            return s.Items.First(i => i.Value.Name == Wool).Key;
        });
        client.DestroyItem(ViewId.BagItems, slot, 10, Wool);
        Assert.True(await client.PumpUntilAsync(() => On(client, s => s.Owned(Wool)) == 190, Wait), "not thrown away");
        On(client, s => { s.OpenWarehouse(0); return 0; });
        client.Command($"Select {ViewId.BagItems} 0 {slot}");
        Assert.True(await client.PumpUntilAsync(() => On(client, s => s.Owned(Wool)) == 0, Wait), "not all stored");
        slot = On(client, s =>
        {
            s.WarehouseTake(s.Character.Warehouse.Single(p => p.Value.Name == Wool).Key, 190);
            Assert.Equal(190, s.Owned(Wool));
            return s.Items.First(i => i.Value.Name == Wool).Key;
        });
        On(client, s =>
        {
            NpcDefinition trader = s.Context.Data.Npcs.Values.First(n => n.Scene / 1000 == 1024 && n.Shop?.ContainsKey(ViewId.TradeGoods) == true);
            s.OpenShop(trader.Shop!);
            return 0;
        });
        int left = On(client, s => s.Owned(Wool)), money = On(client, s => s.Money);
        client.Command($"Sell {ViewId.TradeGoods} {ViewId.BagItems} {slot} {left}");
        Assert.True(await client.PumpUntilAsync(() => On(client, s => s.Owned(Wool)) == 0, Wait), "not sold");
        On(client, s =>
        {
            Assert.True(s.Money > money);
            s.RefreshLoad();
            Assert.False(s.Overloaded);
            // everything a task wants found on foot, all of it at once
            var heaviest = Book.Quests.Where(q => q.Category != "Merchant").Select(q => (q, Load: (q.Requires.Count > 0
                    ? q.Requires.Select(i => (i.Name, Amount: Math.Max(1, i.Amount))) : [(Name: q.Item, Amount: Math.Max(1, q.Count))])
                .Where(i => ItemCatalog.Number(i.Name, "ItemType") == 14).Sum(i => i.Amount * ItemCatalog.CarriedWeight(i.Name)))).OrderByDescending(x => x.Load).Take(8).ToList();
            foreach ((QuestDefinition q, float load) in heaviest) output.WriteLine($"MEAS task {q.Id} {q.Category} {q.Name} level {q.MinLevel}: goods weigh {load} in the bag");
            foreach (QuestDefinition q in Book.Quests.Where(q => q.Requires.Any(i => i.Name is Wool or FineWool) || q.Item is Wool or FineWool))
                output.WriteLine($"MEAS wool task {q.Id} {q.Category} {q.Name} level {q.MinLevel}: {string.Join(", ", q.Requires.Where(i => i.Name is Wool or FineWool).Select(i => i.Amount + " " + i.Name))} {(q.Requires.Count == 0 ? q.Count : 0)}");
            RecipeBook recipes = RecipeBook.For(s.Context.Settings);
            foreach (var pair in recipes.ByName.Values.SelectMany(r => r.Ingredients.Where(i => ItemCatalog.Number(i.Name, "ItemType") == 14).Select(i => (r.Category, i.Name))).GroupBy(p => p.Name))
                output.WriteLine($"MEAS ingredient {s.Context.Data.NameOf(pair.Key)} level {ItemCatalog.Number(pair.Key, "Level", 1)}: {pair.Count()} recipes ({string.Join(",", pair.Select(p => p.Category).Distinct())})");
            return 0;
        });
    }

    /// <summary>He is told once why he walks: when his load passes the limit, again only after he was under it, and at world entry.</summary>
    [Client070InstallFact]
    public async Task A_captain_is_told_once_why_he_walks()
    {
        const string why = "You carry too much to run. Sell or throw away some of it.";
        (GameClient client, List<string> said) = await Join("Itloadwalks");
        int Told(List<string> lines) { lock (lines) return lines.Count(l => l == why); }
        Task Listen(GameClient c) => c.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(1500));
        await Listen(client);
        Assert.Equal(0, Told(said));
        On(client, s => { while (!s.Overloaded) { Find(s, Wool); s.RefreshLoad(); } return 0; });
        await Listen(client);
        Assert.Equal(1, Told(said));
        On(client, s => { for (int n = 0; n < 5; n++) { Find(s, Wool); s.RefreshLoad(); } (float x, float z) = s.Mover!.Now(); s.MoveTo(x + 2, z); return 0; });
        await Listen(client);
        Assert.Equal(1, Told(said));
        On(client, s => { s.TakeOwned(Wool, 20, "(test)"); s.RefreshLoad(); Assert.False(s.Overloaded); return 0; });
        On(client, s => { while (!s.Overloaded) { Find(s, Wool); s.RefreshLoad(); } s.Save(); return 0; });
        await Listen(client);
        Assert.Equal(2, Told(said));
        client.Dispose();
        await Task.Delay(500);
        (client, said) = await Join("Itloadwalks");
        using GameClient _ = client;
        await Listen(client);
        Assert.Equal(1, Told(said));
    }

    /// <summary>One article without room does not take the other spoils with it (chests, playerbots, corpses that vanish).</summary>
    [Client070InstallFact]
    public async Task An_article_without_room_leaves_the_other_spoils()
    {
        (GameClient client, List<string> said) = await Join("Itloadspoils");
        using GameClient __ = client;
        On(client, s =>
        {
            Dictionary<string, List<LootDrop>> tables = GameplayData.For(s.Context.Settings).LootTables;
            tables["load-test"] = [new() { Item = FineWool, ChancePercent = 100, Amount = 1 }, new() { Item = Wool, ChancePercent = 100, Amount = 1 }];
            try
            {
                Find(s, Wool);
                string[] odd = ItemCatalog.Names.Where(n => ItemCatalog.Number(n, "ItemType") == 14 && n != Wool && n != FineWool).Take(200).ToArray();
                for (int slot = 1, n = 0; slot <= s.BagCapacity; slot++)
                    if (!s.Items.ContainsKey(slot)) s.Items[slot] = new ItemStack { Name = odd[n++], Amount = 1 };
                var article = s.Bags[ViewId.BagArticle];
                for (int slot = 1, n = 100; slot <= 90; slot++) if (!article.ContainsKey(slot)) article[slot] = new ItemStack { Name = odd[n++ % odd.Length], Amount = 1 };
                Assert.Equal([(Wool, 1)], s.DropLoot(new MonsterDefinition { Name = "Test", Loot = "load-test", Scene = s.Scene }));
                Assert.Equal((2, 0), (s.Owned(Wool), s.Owned(FineWool)));
            }
            finally { tables.Remove("load-test"); }
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => { lock (said) return said.Contains("Your bag is full: some of the spoils are lost."); }, Wait), "nothing said");
    }

    /// <summary>Tasks that ask for one each of many goods, or for goods beside findings, go in parts and finish.</summary>
    [Client070InstallFact]
    public async Task Goods_too_heavy_for_one_trip_are_handed_in_by_parts()
    {
        foreach (int id in new[] { 31, 65102, 94403 }) await HandInByParts(id);
    }

    private async Task HandInByParts(int id)
    {
        (GameClient client, List<string> _) = await Join("Itloadpart" + id);
        using GameClient __ = client;
        QuestDefinition quest = Book.Find(id)!;
        On(client, s =>
        {
            s.StartQuest(quest);
            QuestProgress progress = s.Character.Quests.Single(q => q.Id == id);
            s.Character.AuthenticatedDiscoveries ??= [];
            foreach (int finding in quest.Findings) s.Character.AuthenticatedDiscoveries.Add(finding);
            // a full cabin says that handing in what lies there makes room
            string first = quest.Requires.Select(i => i.Name).First(n => ItemCatalog.Number(n, "ItemType") == VoyageCentury.Core.Protocol.Packets.SeaPackets.ItemTypeGoods);
            s.Cargo[1] = new ItemStack { Name = first, Amount = s.ShipLoadMax };
            Assert.EndsWith("to its quest giver, also in parts.", s.HoldRefusal(first, 1, always: true));
            s.Cargo.Remove(1);
            int trips = 0, load = s.ShipLoad;
            for (; trips < 20 && !s.QuestCompleted(id); trips++)
            {
                int left = Math.Max(1, quest.Requires.Sum(i => Math.Max(1, i.Amount)) / 2);
                foreach (QuestItem item in quest.Requires)
                    while (left > 0 && s.Owned(item.Name) + (progress.Counts?.GetValueOrDefault(item.Name) ?? 0) < Math.Max(1, item.Amount) && s.GiveItem(item.Name, 1)) left--;
                Assert.Equal(load, s.ShipLoad);
                s.OnNpcTalked(quest.ReturnTo);
            }
            Assert.True(s.QuestCompleted(id), $"{id} is still open after {trips} trips");
            Assert.True(trips > 1, "one trip was enough: the test proves nothing");
            foreach (QuestItem item in quest.Requires) Assert.Equal(0, s.Owned(item.Name));
            return 0;
        });
    }

    /// <summary>The voyage log counts what is already with the giver, and a hunting task names its articles beside its prey
    /// (a player's report, 2026-12-24: the counts of 745 fell back to 0 after a part was handed in).</summary>
    [Client070InstallFact]
    public async Task The_log_counts_articles_handed_in_by_parts()
    {
        (GameClient client, List<string> _) = await Join("Itloadlog");
        using GameClient __ = client;
        QuestDefinition quest = Book.Find(WarmCloth)!;
        On(client, s =>
        {
            s.StartQuest(quest);
            QuestProgress progress = s.Character.Quests.Single(q => q.Id == WarmCloth);
            System.Text.Json.JsonElement Log() => System.Text.Json.JsonSerializer.SerializeToElement(typeof(ClientSession)
                .GetMethod("JournalTask", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(s, [quest, progress]));
            // an article some creature carries is a link among the hunts, any other stays a plain line: each exactly once
            System.Text.Json.JsonElement[] Rows()
            {
                System.Text.Json.JsonElement log = Log();
                return [.. log.GetProperty("Hunts").EnumerateArray().Where(h => h.GetProperty("Errand").GetBoolean()), .. log.GetProperty("Articles").EnumerateArray()];
            }
            int[] Amounts() => Rows().Select(a => a.GetProperty("Amount").GetInt32()).ToArray();
            int[] goals = Rows().Select(a => a.GetProperty("Goal").GetInt32()).ToArray();
            Assert.Equal(quest.Requires.Select(i => i.Amount), goals);
            Assert.All(Amounts(), n => Assert.Equal(0, n));
            Assert.Contains(Log().GetProperty("Hunts").EnumerateArray(), h => !h.GetProperty("Errand").GetBoolean()); // else no prey: the test proves nothing
            for (int n = 0; n < 4; n++) Find(s, Wool);
            for (int n = 0; n < 2; n++) Find(s, FineWool);
            int[] before = Amounts();
            Assert.Equal(6, before.Sum());
            s.OnNpcTalked(quest.ReturnTo);
            Assert.Equal((0, 0), (s.Owned(Wool), s.Owned(FineWool)));
            Assert.Equal(before, Amounts());
            string steps = Log().GetProperty("Steps").ToString();
            Assert.Contains("4/10", steps);
            Assert.Contains("2/5", steps);
            Find(s, Wool);
            Assert.Equal(7, Amounts().Sum());
            return 0;
        });
    }

    /// <summary>One piece in the spoils window, taken with a click as after a kill.</summary>
    private static void Find(ClientSession s, string item)
    {
        s.OfferSpoils([(item, 1)], "(test)");
        s.OnSpoilsSelect(25, 0, 1);
    }

    /// <summary>
    /// No task may ask for more than its player can bring: the goods and provisions it asks for fit the hold of a ship of its
    /// level at once, or they are handed in trip by trip and no single piece is heavier than the hold.
    /// </summary>
    [Client070InstallFact]
    public async Task No_task_asks_for_more_than_its_player_can_carry()
    {
        (GameClient client, List<string> _) = await Join("Itloadall");
        using GameClient __ = client;
        ShipCatalogData yard = ShipCatalog.Load(fixture.Server!.Settings);
        On(client, s =>
        {
            var bad = new List<string>();
            foreach (QuestDefinition quest in Book.Quests)
            {
                var asked = quest.Requires.Select(i => (i.Name, Amount: Math.Max(1, i.Amount))).ToList();
                if (asked.Count == 0 && quest.Item.Length > 0 && quest.Kind == QuestKind.Bring) asked.Add((quest.Item, Math.Max(1, quest.Count)));
                asked.RemoveAll(i => ItemCatalog.Number(i.Name, "ItemType") != VoyageCentury.Core.Protocol.Packets.SeaPackets.ItemTypeGoods && i.Name != ClientSession.ProvisionItem);
                if (asked.Count == 0) continue;
                int level = Math.Max(1, quest.MinLevel);
                int tier = yard.Classes.Where(c => c.Voyage <= level).Max(c => c.Tier);
                // the smallest hold of that tier, less the provisions of the way (a starter's 300 weigh 30) [estimate for the larger ships]
                float room = yard.Classes.Where(c => c.Tier == tier).Min(c => c.Load) - Math.Min(100, 30 + 10 * tier);
                float all = asked.Sum(i => i.Amount * ItemCatalog.Weight(i.Name)), piece = asked.Max(i => ItemCatalog.Weight(i.Name));
                if (all <= room || (s.CarryingQuest(quest) || s.OversizeQuest(quest)) && piece <= room) continue;
                bad.Add($"{quest.Id} {quest.Name} (level {level}): {all} of {room}, {string.Join(", ", asked.Select(i => i.Amount + " x " + ItemCatalog.Weight(i.Name)))}");
            }
            Assert.True(bad.Count == 0, string.Join("\n", bad));
            return 0;
        });
    }

    /// <summary>Accounts written by the code of 0.1.0-rc11: one captain stands with 9 Wool and a full hold, one before the Jute.</summary>
    [Client070InstallFact]
    public async Task Characters_stuck_in_rc11_go_on()
    {
        string root = TestEnvironment.RepositoryRoot, folder = TestFolders.New("rc11");
        Directory.CreateDirectory(folder);
        EmulatorSettings settings = EmulatorSettings.Load(root, Path.Combine(root, "config", "emulator.json"));
        settings.ClientPath = TestEnvironment.ClientPath!;
        settings.BindAddress = settings.PublicAddress = "127.0.0.1";
        settings.ListPort = settings.GamePort = 0;
        settings.Bots.Enabled = false;
        settings.AccountsFile = Path.Combine(folder, "accounts.json");
        settings.GuildsFile = Path.Combine(folder, "guilds.json");
        settings.LegacyCharactersFile = Path.Combine(folder, "none.json");
        settings.Logging.File = Path.Combine(folder, "emulator.log");
        settings.Admin.AllAccountsAreAdmins = true;
        File.Copy(Path.Combine(root, "tests", "OpenVCO.Integration.Tests", "Saves", "rc11-stuck.json"), settings.AccountsFile);
        await using EmbeddedServer server = await EmbeddedServer.StartAsync(settings, default, new EmbeddedServerOptions { ConfigureLogging = false }); // the fixture keeps its log file
        foreach (string name in new[] { "Rcstuckwool", "Rcstuckflax" })
        {
            using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = name, Password = "secret" });
            client.SystemMessageReceived += m => output.WriteLine($"[{name}] {m.Text}");
            await client.JoinAsync(name);
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
            ClientSession Me() => server.Context.World.Sessions.Single(s => s.Name == name);
            if (name == "Rcstuckwool")
            {
                lock (server.Context.World.Sync)
                {
                    ClientSession s = Me();
                    Assert.Equal((9, 30), (s.Owned(Wool), s.ShipLoad)); // the wool in his bag no longer fills the ship
                    Find(s, Wool);
                    Assert.Equal(10, s.Owned(Wool));
                    QuestProgress wool = s.Character.Quests.Single(q => q.Id == WarmCloth);
                    wool.Counts ??= [];
                    foreach (var target in Book.Find(WarmCloth)!.Targets) wool.Counts[target.Name] = target.Amount;
                    wool.Count = Book.Find(WarmCloth)!.Count;
                    s.OnNpcTalked(Book.Find(WarmCloth)!.ReturnTo);
                    Assert.True(s.QuestCompleted(WarmCloth), "745 was not handed in");
                }
                continue;
            }
            lock (server.Context.World.Sync) Assert.Contains(Me().Character.Quests, q => q.Id == 746);
            foreach (string crop in new[] { "IDName00000247", "IDName00000245" })
            {
                GatherSpot spot;
                lock (server.Context.World.Sync)
                {
                    WildPlants wild = WildPlants.Of(server.Context);
                    int model = OpenVCO.Bots.Knowledge.Crops070.ByCrop(crop)!.Model;
                    spot = wild.Current(Me().GatherSpots.First(p => p.Node.Scene == 1024999 && WildPlants.IsWildPlant(p) && p.Model == model && !wild.Gone(p.Id)));
                }
                client.Say(FormattableString.Invariant($"/tp {spot.X} {spot.Z}"));
                Assert.True(await client.PumpUntilAsync(() => client.World.Find(spot.Id) != null, Wait), "the plant is not shown");
                await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(3));
                client.Interact(spot.Id);
                Assert.True(await client.PumpUntilAsync(() => { lock (server.Context.World.Sync) return Me().Owned(crop) == 1; }, Wait), crop + " was not picked");
            }
        }
    }

    [Client070InstallFact]
    public Task One_silver_in_the_bank_finishes_the_deposit_task() => Deposit(0);

    [Client070InstallFact]
    public Task Money_already_in_the_bank_finishes_the_deposit_task() => Deposit(500);

    private async Task Deposit(int before)
    {
        (GameClient client, List<string> _) = await Join("Itloadbank" + before);
        using GameClient __ = client;
        On(client, s =>
        {
            s.Character.Bank = before;
            s.StartQuest(Book.Find(Finance)!);
            s.OnNpcTalked(Book.Find(Finance)!.ReturnTo);
            // money already kept there is what the task asks for ("deposit at least 1 Silver Coin")
            Assert.Equal(before > 0, s.QuestCompleted(Finance));
            if (before > 0) return 0;
            s.Deposit(1);
            Assert.Equal(1, s.Character.Bank);
            s.OnNpcTalked(Book.Find(Finance)!.ReturnTo);
            Assert.True(s.QuestCompleted(Finance), "one silver in the bank did not finish the task");
            return 0;
        });
    }
}
