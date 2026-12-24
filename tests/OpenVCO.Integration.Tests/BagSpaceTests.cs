using System.Reflection;
using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// More bag slots and ship chests (BagSpace, ClientSession.BagSpace): every way to earn them, the 36-slot limit, the live
/// view resize (delete, create, articles again: the 0.70 client ignores a second create), and that loot, mail and trades use
/// the new slots.
/// </summary>
[Collection("server")]
public sealed class BagSpaceTests
{
    private const string SmallBag = "OVR301", MediumBag = "OVR302", LargeBag = "OVR303", SmallChest = "OVR311", MediumChest = "OVR312", LargeChest = "OVR313";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private static readonly int[] Tabs = [ViewId.BagEquip, ViewId.BagArticle, ViewId.BagItems];

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public BagSpaceTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private T On<T>(string name, Func<ClientSession, T> action)
    {
        lock (Context.World.Sync) return action(Context.World.Sessions.First(s => s.Name == name));
    }

    private async Task<(GameClient Client, List<string> Notices, List<string> Scripts)> JoinAsync(string account, bool openVco = true)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", DrawsItemModels = openVco });
        var notices = new List<string>();
        var scripts = new List<string>();
        client.SystemMessageReceived += m => { lock (notices) notices.Add(m.Text); };
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagItems) != null, Wait), "not in the world");
        return (client, notices, scripts);
    }

    private static int CapacityOf(GameClient client, int view) => client.World.View(view)?.Capacity ?? -1;

    private static Task<bool> TabsAre(GameClient client, int capacity) => client.PumpUntilAsync(() => Tabs.All(view => CapacityOf(client, view) == capacity), Wait);

    private static async Task Heard(GameClient client, List<string> notices, string text)
        => Assert.True(await client.PumpUntilAsync(() => { lock (notices) return notices.Any(n => n.Contains(text, StringComparison.OrdinalIgnoreCase)); }, Wait),
            $"no '{text}' in: {string.Join(" | ", notices)}");

    private static int SlotOf(ClientSession s, int view, string item) => (view == ViewId.BagItems ? s.Items : s.Bags[view]).First(p => p.Value.Name == item).Key;

    private static object? Private(ClientSession s, string method, params object?[] arguments)
        => typeof(ClientSession).GetMethods(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance)
            .Single(m => m.Name == method && m.GetParameters().Length == arguments.Length).Invoke(s, arguments);

    /// <summary>Fills every slot of the Items tab but <paramref name="free"/> with articles that never merge.</summary>
    private static void FillItems(ClientSession s, int free = 0)
    {
        for (int slot = 1; slot <= s.BagCapacity - free; slot++) s.Items.TryAdd(slot, new ItemStack { Name = "IDName00000276", Amount = 1, Wear = slot });
    }

    [Fact]
    public async Task An_article_stored_without_its_picture_number_is_sent_with_it()
    {
        // the clients draw a plain disc for picture 0 (seen in the warehouse window)
        var (client, _, _) = await JoinAsync("bagpicture");
        using var _c = client;
        int bag = On("bagpicture", s => s.Context.Data.PhotoOf(SmallBag)), potion = On("bagpicture", s => s.Context.Data.PhotoOf("DJ007069"));
        Assert.NotEqual(0, bag);
        Assert.NotEqual(0, potion);
        On("bagpicture", s =>
        {
            s.WarehouseStore(new ItemStack { Name = SmallBag, Amount = 1 });
            s.WarehouseStore(new ItemStack { Name = "DJ007069", Amount = 1 });
            s.OpenWarehouse(0);
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.Warehouse)?.Items.Count >= 2, Wait), "no warehouse view");
        var photos = client.World.View(ViewId.Warehouse)!.Items.Values.Select(i => Convert.ToInt32(i["Photo"])).ToList();
        Assert.Contains(bag, photos);
        Assert.Contains(potion, photos);
        Assert.DoesNotContain(0, photos);
    }

    [Fact]
    public void Capacity_adds_levels_bags_and_quests_and_stops_at_36()
    {
        var record = new CharacterRecord();
        Assert.Equal(18, BagSpace.Capacity(record));
        Assert.Equal(18, BagSpace.ShipCapacity(record));
        Assert.False(BagSpace.NoteLevel(record, 29));
        Assert.True(BagSpace.NoteLevel(record, 30));
        Assert.Equal(20, BagSpace.Capacity(record));
        Assert.True(BagSpace.NoteLevel(record, 95));
        Assert.Equal(24, BagSpace.Capacity(record));
        // a lost level takes nothing back
        Assert.False(BagSpace.NoteLevel(record, 1));
        Assert.Equal(24, BagSpace.Capacity(record));
        BagSpace.NoteLevel(record, 120);
        foreach (SlotUnlock unlock in BagSpace.Unlocks)
        {
            Assert.True(BagSpace.Use(record, unlock));
            Assert.False(BagSpace.Use(record, unlock));
        }
        Assert.Equal(32, BagSpace.Capacity(record));
        Assert.Equal(36, BagSpace.ShipCapacity(record));
        Assert.True(BagSpace.GrantQuest(record, 1, 2));
        Assert.False(BagSpace.GrantQuest(record, 1, 2));
        Assert.True(BagSpace.GrantQuest(record, 2, 2));
        Assert.Equal(36, BagSpace.Capacity(record));
        Assert.False(BagSpace.GrantQuest(record, 3, 2));
        Assert.Equal(36, BagSpace.Capacity(record));
        Assert.Equal(ViewId.CargoSlots, BagSpace.Capacity(record, ViewId.Cargo));
        Assert.Equal(ViewId.ShipEquipSlots, BagSpace.Capacity(record, ViewId.ShipEquip));

        // the record survives its JSON, and one from before the feature reads as 18 slots
        CharacterRecord loaded = JsonSerializer.Deserialize<CharacterRecord>(JsonSerializer.Serialize(record))!;
        Assert.Equal(36, BagSpace.Capacity(loaded));
        Assert.Equal(36, BagSpace.ShipCapacity(loaded));
        Assert.Equal(18, BagSpace.Capacity(JsonSerializer.Deserialize<CharacterRecord>("{\"Name\":\"Old\"}")!));
    }

    [ClientInstallFact]
    public async Task Levels_open_slots_live_and_an_old_character_gets_them_at_login()
    {
        const string account = "bagslevel";
        var (client, notices, _) = await JoinAsync(account);
        using (client)
        {
            Assert.True(await TabsAre(client, 18));
            On(account, s => { s.SetVocationLevel(29); return 0; });
            Assert.Equal(18, On(account, s => s.BagCapacity));
            On(account, s => { s.SetVocationLevel(60); return 0; });
            Assert.True(await TabsAre(client, 22), "the tabs did not grow live");
            await Heard(client, notices, "Your bag has grown: 22 slots in every tab now (+4).");
            Assert.Equal(18, CapacityOf(client, ViewId.ShipArticle));
            Assert.Equal(On(account, s => s.Items.Count), client.World.View(ViewId.BagItems)!.Items.Count);
            // the lost level keeps its slots
            On(account, s => { s.SetVocationLevel(5); return 0; });
            Assert.Equal(22, On(account, s => s.BagCapacity));
            // neither does the free reset of every skill
            On(account, s =>
            {
                s.GrantSkill("SKILL_SWORD", 30);
                int level = s.VocationLevel;
                s.TutorCommand(6, ClientSession.ResetAll);
                Assert.Equal(level, s.VocationLevel);
                Assert.Equal(22, s.BagCapacity);
                return 0;
            });
            // a save from before the feature: level 90, nothing counted yet
            On(account, s =>
            {
                s.SetVocationLevel(90);
                s.Character.BagLevel = 0;
                s.Save();
                return 0;
            });
        }
        Assert.True(await Until(() => { lock (Context.World.Sync) return Context.World.Sessions.All(s => s.Name != account); }), "still online");
        var (again, said, _) = await JoinAsync(account);
        using (again)
        {
            Assert.True(await TabsAre(again, 24));
            await Heard(again, said, "Your bag has grown: 24 slots in every tab now (+6).");
        }
    }

    [ClientInstallFact]
    public async Task A_bag_works_once_and_two_requests_at_once_use_one()
    {
        const string account = "bagsuse";
        var (client, notices, scripts) = await JoinAsync(account);
        using (client)
        {
            int slot = On(account, s => { Assert.True(s.GiveItem(SmallBag, 3)); return SlotOf(s, ViewId.BagItems, SmallBag); });
            client.UseItem(ViewId.BagItems, slot);
            client.UseItem(ViewId.BagItems, slot);
            Assert.True(await TabsAre(client, 20));
            await Heard(client, notices, "has already used a Small Bag");
            Assert.Equal(2, On(account, s => s.Items[slot].Amount));
            Assert.Equal(20, On(account, s => s.BagCapacity));
            lock (scripts) Assert.Contains(scripts, line => line.StartsWith("SlotUnlocks 20 36 18 36 ", StringComparison.Ordinal) && line.Contains($"{SmallBag},bag,1,2,used") && line.Contains($"{MediumBag},bag,2,2,ok"));

            foreach (string bag in new[] { LargeBag, MediumBag })
            {
                int at = On(account, s => { Assert.True(s.GiveItem(bag, 1)); return SlotOf(s, ViewId.BagItems, bag); });
                client.UseItem(ViewId.BagItems, at);
            }
            Assert.True(await TabsAre(client, 24));
            Assert.Equal(0, On(account, s => s.Items.Values.Count(i => i.Name is LargeBag or MediumBag)));
        }
    }

    [ClientInstallFact]
    public async Task Ship_chests_grow_the_Article_page_in_port_and_from_that_page()
    {
        const string account = "bagschest";
        var (client, notices, scripts) = await JoinAsync(account);
        using (client)
        {
            bool port = On(account, s => s.ShipInPort());
            _output.WriteLine($"start scene {On(account, s => s.Scene)} in port {port}");
            int harbour = Context.Data.Npcs.Values.First(n => n.Options.Any(o => o.Action == DialogueAction.Sail) && !Context.Data.Scenes.IsSea(n.Scene)).Scene;
            int inland = Context.Data.Npcs.Values.Select(n => n.Scene).Distinct().Order().First(scene => scene > 0 && !Context.Data.Scenes.IsSea(scene)
                && !Context.Data.Npcs.Values.Any(n => n.Scene == scene && n.Options.Any(o => o.Action == DialogueAction.Sail)));
            int slot = On(account, s =>
            {
                s.EnterScene(inland);
                Assert.False(s.ShipInPort());
                Assert.True(s.GiveItem(SmallChest, 2));
                return SlotOf(s, ViewId.BagItems, SmallChest);
            });
            client.UseItem(ViewId.BagItems, slot);
            await Heard(client, notices, "use the chest in a port or at sea");
            Assert.Equal(2, On(account, s => s.Items[slot].Amount));
            lock (scripts) Assert.Contains(scripts, line => line.Contains($"{SmallChest},chest,1,6,away"));

            On(account, s => { s.EnterScene(harbour); return 0; });
            client.UseItem(ViewId.BagItems, slot);
            Assert.True(await client.PumpUntilAsync(() => CapacityOf(client, ViewId.ShipArticle) == 24, Wait), "the ship page did not grow");
            Assert.Equal(18, CapacityOf(client, ViewId.BagItems));
            Assert.Equal(1, On(account, s => s.Items[slot].Amount));

            // one stowed on the ship's Article page is used there; the used size stays
            On(account, s =>
            {
                s.Bags[ViewId.ShipArticle][17] = new ItemStack { Name = MediumChest, Amount = 1 };
                s.Bags[ViewId.ShipArticle][16] = new ItemStack { Name = SmallChest, Amount = 1 };
                return 0;
            });
            client.UseItem(ViewId.ShipArticle, 17);
            client.UseItem(ViewId.ShipArticle, 16);
            Assert.True(await client.PumpUntilAsync(() => CapacityOf(client, ViewId.ShipArticle) == 30, Wait), "the stowed chest was not used");
            await Heard(client, notices, "has already used a Small Ship Chest");
            Assert.False(On(account, s => s.Bags[ViewId.ShipArticle].ContainsKey(17)));
            Assert.True(On(account, s => s.Bags[ViewId.ShipArticle].ContainsKey(16)));
            Assert.Equal(ViewId.ShipEquipSlots, CapacityOf(client, ViewId.ShipEquip));
            Assert.Equal(ViewId.CargoSlots, CapacityOf(client, ViewId.Cargo));
        }
    }

    [ClientInstallFact]
    public async Task Loot_mail_and_trade_fill_the_new_slots_and_36_is_full()
    {
        var (a, _, _) = await JoinAsync("bagsfulla");
        var (b, _, _) = await JoinAsync("bagsfullb");
        using (a)
        using (b)
        {
            // full at 18
            On("bagsfulla", s =>
            {
                FillItems(s);
                Assert.False(s.GiveItem(SmallBag, 1), "went into a full bag");
                s.Items.Remove(18);
                Assert.True(s.GiveItem(SmallBag, 1));
                Assert.True(s.TryUseSlotUnlock(ViewId.BagItems, 18));
                Assert.Equal(20, s.BagCapacity);
                FillItems(s);
                Assert.Equal(20, s.Items.Count);
                Assert.False(s.GiveItem(MediumBag, 1));
                // everything: 36
                s.SetVocationLevel(120);
                foreach (SlotUnlock unlock in BagSpace.Unlocks) BagSpace.Use(s.Character, unlock);
                BagSpace.GrantQuest(s.Character, 1, 2);
                BagSpace.GrantQuest(s.Character, 2, 2);
                Assert.Equal(36, s.BagCapacity);
                FillItems(s, free: 2);
                // mail and loot
                Assert.True((bool)Private(s, "MailStore", ViewId.BagItems, new ItemStack { Name = LargeBag, Amount = 1 }, "(test mail)")!);
                Assert.Equal(LargeBag, s.Items[35].Name);
                Assert.True(s.GiveItem(MediumBag, 1));
                Assert.Equal(MediumBag, s.Items[36].Name);
                Assert.False(s.GiveItem(SmallBag, 1), "a 37th slot");
                // gear on the Equipment page, up to 36
                for (int slot = 1; slot <= 35; slot++) s.Bags[ViewId.BagEquip].TryAdd(slot, new ItemStack { Name = "IDName00000342", Amount = 1 });
                Assert.True(s.GiveItem("IDName00000342", 1));
                Assert.True(s.Bags[ViewId.BagEquip].ContainsKey(36));
                Assert.False(s.GiveItem("IDName00000342", 1));
                return 0;
            });
            // a trade is judged by the receiver's bag: 18 of 18 refuses, 18 of 20 takes it in slot 19
            foreach (bool grown in new[] { false, true })
            {
                On("bagsfullb", s =>
                {
                    FillItems(s);
                    if (grown) { s.SetVocationLevel(30); Assert.Equal(20, s.BagCapacity); }
                    ClientSession giver = Context.World.Sessions.First(o => o.Name == "bagsfulla");
                    if (giver.Trading) giver.CancelTradeAndStall();
                    giver.RequestTrade(s);
                    s.RequestTrade(giver);
                    Assert.True(giver.Trading, "no trade");
                    giver.OfferTradeItem(ViewId.BagItems, 36, 1);
                    giver.SetTradeReady(true);
                    s.SetTradeReady(true);
                    giver.ConfirmTrade();
                    s.ConfirmTrade();
                    Assert.Equal(grown, s.Items.Values.Any(i => i.Name == MediumBag));
                    if (grown) Assert.Equal(MediumBag, s.Items[19].Name);
                    return 0;
                });
            }
        }
    }

    [ClientInstallFact]
    public async Task The_original_client_gets_the_view_deleted_and_created_again_and_no_new_command()
    {
        const string account = "bagsorig";
        var (client, notices, scripts) = await JoinAsync(account, openVco: false);
        using (client)
        {
            Assert.True(await TabsAre(client, 18));
            int gone = 0;
            client.ItemsChanged += view => { if (view.Id == ViewId.BagItems && client.World.View(ViewId.BagItems) == null) gone++; };
            int slot = On(account, s => { Assert.True(s.GiveItem(SmallBag, 2)); return SlotOf(s, ViewId.BagItems, SmallBag); });
            client.UseItem(ViewId.BagItems, slot);
            Assert.True(await TabsAre(client, 20));
            Assert.Equal(1, gone);
            client.UseItem(ViewId.BagItems, slot);
            await Heard(client, notices, "has already used a Small Bag");
            lock (scripts) Assert.DoesNotContain(scripts, line => line.StartsWith("SlotUnlocks", StringComparison.Ordinal));
        }
    }

    [ClientInstallFact]
    public async Task A_quest_gives_its_slots_once()
    {
        const string account = "bagsquest";
        var (client, notices, _) = await JoinAsync(account);
        using (client)
        {
            var quest = new QuestDefinition { Id = 999901, Name = "Bag test", Kind = QuestKind.Talk, BagSlots = 2, Repeatable = true };
            string reward = On(account, s => s.QuestReward(quest));
            Assert.Contains("2 more slots in every bag tab", reward);
            for (int i = 0; i < 2; i++)
                On(account, s =>
                {
                    var progress = new QuestProgress { Id = quest.Id };
                    s.Character.Quests.Add(progress);
                    Private(s, "CompleteQuest", quest, progress);
                    return 0;
                });
            Assert.True(await TabsAre(client, 20));
            Assert.Equal(20, On(account, s => s.BagCapacity));
            await Heard(client, notices, "Your bag has grown: 20 slots");
        }
    }

    [ClientInstallFact]
    public void Simulated_bots_use_one_of_each_and_fill_the_new_slots()
    {
        var progress = new RecordProgress(Context.Data, v070: true);
        var record = new CharacterRecord { Name = "bagsbot" };
        progress.EnsureBags(record);
        Assert.True(progress.AddItem(record, SmallBag, 3));
        Assert.True(progress.AddItem(record, LargeChest, 1));
        Assert.Equal([SmallBag, LargeChest], progress.UseSlotItems(record));
        Assert.Equal(2, progress.Count(record, SmallBag));
        Assert.Empty(progress.UseSlotItems(record));
        Assert.Equal(20, BagSpace.Capacity(record));
        Assert.Equal(24, BagSpace.ShipCapacity(record));
        progress.GainVocation(record, Context.Data.Rules.Vocation.TotalAt(31));
        Assert.Equal(22, BagSpace.Capacity(record));
        for (int slot = 1; slot <= 21; slot++) record.Items!.TryAdd(slot, new ItemStack { Name = "IDName00000276", Amount = 1, Wear = slot });
        Assert.Equal(1, progress.FreeSlots(record));
        Assert.True(progress.AddItem(record, MediumBag, 1));
        Assert.Equal(MediumBag, record.Items![22].Name);
        Assert.False(progress.AddItem(record, LargeBag, 1));
    }

    [ClientInstallFact]
    public void Bags_and_chests_are_crafted_goods_no_shop_sells_or_overpays()
    {
        RecipeBook book = RecipeBook.For(_fixture.Server!.Settings);
        MarketPricing pricing = MarketPricing.Of(Context);
        int lastLevel = 0;
        foreach (SlotUnlock unlock in BagSpace.Unlocks)
        {
            RecipeDefinition recipe = book.ByName[unlock.Key];
            Assert.Equal(unlock.Kind == SlotUnlockKind.Bag ? "SKILL_SEWING" : "SKILL_SHIPBUILDING", recipe.Category);
            Assert.Equal("", recipe.Drawing);
            if (unlock.Size > 1) Assert.True(recipe.SkillLevel > lastLevel);
            lastLevel = recipe.SkillLevel;
            Assert.False(pricing.ShopSells(unlock.Key), $"{unlock.Key} is on a shelf");
            Assert.False(ClientSession.Unstackable(unlock.Key));
            Assert.False(Context.Data.CashShop.IsBlocked(unlock.Key));
            long cost = recipe.Ingredients.Sum(i => (long)i.Amount * Context.Data.PriceOf(i.Name));
            _output.WriteLine($"{Context.Data.NameOf(unlock.Key)}: {recipe.Category} {recipe.SkillLevel}, materials {cost}, price {Context.Data.PriceOf(unlock.Key)}: "
                + string.Join(", ", recipe.Ingredients.Select(i => $"{i.Amount} {Context.Data.NameOf(i.Name)}")));
            Assert.True(Context.Data.PriceOf(unlock.Key) / 2 < cost, "a shop pays more than the materials cost");
            Assert.NotEqual(0, Context.Data.PhotoOf(unlock.Key));
        }
    }

    private static async Task<bool> Until(Func<bool> done)
    {
        for (int i = 0; i < 100 && !done(); i++) await Task.Delay(100);
        return done();
    }
}
