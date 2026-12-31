using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Pack animals (Data/PackAnimals.cs, ClientSession.PackTrain): buying, packs, what may lie on an animal and what never does,
/// that no way loses or doubles goods, the tab at sea, finds, the lent donkey, and saves without an animal.
/// </summary>
[Collection("server")]
public sealed class PackAnimalTests(ServerFixture fixture)
{
    private const string Saddle1 = "OVR331", Side1 = "OVR332", Side3 = "OVR338", Cloth = "IDName00003836", Wool = "IDName00000248", Potion = "IDName00013050";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private ServerContext Context => fixture.Server!.Context;
    private PackAnimalCatalog Book => PackAnimalCatalog.For(Context.Settings);

    private T On<T>(string name, Func<ClientSession, T> action)
    {
        lock (Context.World.Sync) return action(Context.World.Sessions.First(s => s.Name == name));
    }

    private void Do(string name, Action<ClientSession> action) => On(name, s => { action(s); return 0; });

    private async Task<(GameClient Client, List<string> Notices, List<string> Scripts)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret", DrawsItemModels = true });
        List<string> notices = [], scripts = [];
        client.SystemMessageReceived += m => { lock (notices) notices.Add(m.Text); };
        client.ScriptReceived += m => { lock (scripts) scripts.Add(m.Text); };
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagItems) != null, Wait), "not in the world");
        return (client, notices, scripts);
    }

    private static async Task Heard(GameClient client, List<string> lines, string text)
        => Assert.True(await client.PumpUntilAsync(() => { lock (lines) return lines.Any(n => n.Contains(text, StringComparison.OrdinalIgnoreCase)); }, Wait), $"no '{text}' in: {string.Join(" | ", lines)}");

    private static void Give(ClientSession s, string animal, params string[] packs)
    {
        PackAnimalCatalog book = PackAnimalCatalog.For(s.Context.Settings);
        s.Character.PackTrain = new PackTrain { Owned = [animal], Active = animal };
        foreach (string key in packs) s.Character.PackTrain.Worn[book.Piece(key)!.Place] = new ItemStack { Name = key, Amount = 1 };
    }

    private static int Put(ClientSession s, int view, ItemStack item)
    {
        Dictionary<int, ItemStack> slots = view == ViewId.BagItems ? s.Items : s.Bags[view];
        int slot = Enumerable.Range(1, 36).First(i => !slots.ContainsKey(i));
        slots[slot] = item;
        return slot;
    }

    [Fact]
    public void The_file_agrees_with_the_articles_and_the_best_animal_stops_at_30_slots_and_300_load()
    {
        Assert.Equal(["donkey", "mule", "horse"], Book.Animals.Select(a => a.Key));
        Assert.Equal(12, Book.Packs.Count);
        foreach (PackPiece piece in Book.Packs)
        {
            Assert.True(Context.Data.Items.Goods.ContainsKey(piece.Key), piece.Key);
            Assert.InRange(piece.Place, 1, 3);
            Assert.True(Context.Data.PhotoOf(piece.Key) > 0, piece.Key + " has no picture");
        }
        var best = new PackTrain { Owned = ["horse"], Active = "horse" };
        foreach (int place in new[] { 1, 2, 3 })
            best.Worn[place] = new ItemStack { Name = Book.Packs.Where(p => p.Place == place).MaxBy(p => p.Slots + p.Load)!.Key };
        Assert.Equal(30, Book.Slots(best));
        Assert.Equal(300, Book.LoadMax(best));
        // the finds come from monsters that exist, and the keepers stand in the world
        foreach (PackDrop drop in Book.Drops)
        {
            Assert.Contains(Context.Data.Monsters.Values, m => m.Scene == drop.Scene && m.Name == drop.Monster);
            Assert.All(drop.Items, item => Assert.Equal(PackPiece.FoundGrade, Book.Piece(item)!.Grade));
        }
        foreach (StableKeeper keeper in Book.Keepers)
        {
            NpcDefinition npc = Context.Data.Npcs[keeper.Id];
            Assert.Equal("Stable Keeper", npc.Name);
            Assert.All(npc.Shop!.Values.SelectMany(s => s), item => Assert.Equal(1, Book.Piece(item)!.Grade));
        }
    }

    [Fact]
    public async Task A_captain_buys_packs_and_unpacks_a_donkey_and_every_piece_stays_his()
    {
        var (client, notices, scripts) = await JoinAsync("packbuyer");
        using var _c = client;
        client.Command("PackTrain call");
        await Heard(client, notices, "no pack animal");
        StableKeeper keeper = Book.Keepers[0];
        Do("packbuyer", s =>
        {
            NpcDefinition npc = Context.Data.Npcs[keeper.Id];
            s.Travel(keeper.Scene, new System.Numerics.Vector3(npc.X, npc.Y, npc.Z));
        });
        Assert.True(await client.PumpUntilAsync(() => On("packbuyer", s => s.InWorld && s.Scene == keeper.Scene && s.InTalkReach(keeper.X, keeper.Z)), Wait));
        long paid = 0; // achievements pay the moment they are done: a level or a purchase may be one
        Do("packbuyer", s => { s.Talk(Context.Data.Npcs[keeper.Id]); s.SetMoney(25_000); paid = s.AchievementSilver(); s.Character.LearnedSkills["SKILL_SEWING"] = 1; foreach (SkillEntry e in s.Character.Skills) e.Level = 1; });
        client.Command("PackTrain buy donkey");
        await Heard(client, notices, "level 15");
        Do("packbuyer", s => s.Character.LearnedSkills["SKILL_SEWING"] = 15);
        client.Command("PackTrain buy mule");
        await Heard(client, notices, "level 35");
        client.Command("PackTrain buy donkey");
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.PackGoods)?.Capacity == 6, Wait), "no tab");
        Assert.Equal(5_000, On("packbuyer", s => s.Money - (s.AchievementSilver() - paid)));
        await Heard(client, scripts, "scPackShow");

        // packs from the bag: slots and load grow, the view with them
        (int side, int cloth) = On("packbuyer", s => (Put(s, ViewId.BagItems, new ItemStack { Name = Side1, Amount = 2 }), Put(s, ViewId.BagArticle, new ItemStack { Name = Cloth, Amount = 40 })));
        client.Command($"PackTrain wear 3 {side}");
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.PackGoods)?.Capacity == 10 && client.World.View(ViewId.PackWorn)?.Items.Count == 1, Wait), "side packs not worn");
        Assert.Equal((90, 1), On("packbuyer", s => (Book.LoadMax(s.Character.PackTrain), s.Items[side].Amount)));

        client.Command($"PackTrain put 2 {cloth} 25 {Cloth}");
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.PackGoods)?.Items.Count == 1, Wait), "the cloth is not on the animal: " + string.Join(" | ", notices));
        client.Command($"PackTrain put 2 {cloth} 15 {Cloth}");
        client.Command($"PackTrain move 1 7 {Cloth}");
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.PackGoods)!.Items.ContainsKey(7), Wait));
        Assert.Equal((40, 0), On("packbuyer", s => (s.Character.PackTrain!.Goods.Values.Single().Amount, s.Bags[ViewId.BagArticle].Values.Count(i => i.Name == Cloth))));

        // taking the packs off keeps the goods: they move into the slots left
        client.Command("PackTrain unwear 2");
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.PackGoods)?.Capacity == 6 && client.World.View(ViewId.PackGoods)!.Items.Count == 1, Wait), "packs still on");
        Assert.Equal((40, 2), On("packbuyer", s => (s.Character.PackTrain!.Goods.Values.Single().Amount, s.Items.Values.Where(i => i.Name == Side1).Sum(i => i.Amount))));

        // not sold while it carries; half the price afterwards
        client.Command("PackTrain sell donkey");
        await Heard(client, notices, "before you sell it");
        client.Command($"PackTrain take {On("packbuyer", s => s.Character.PackTrain!.Goods.Keys.Single())} 40 {Cloth}");
        Assert.True(await client.PumpUntilAsync(() => On("packbuyer", s => s.Bags[ViewId.BagArticle].Values.Where(i => i.Name == Cloth).Sum(i => i.Amount) == 40 && s.Character.PackTrain!.Goods.Count == 0), Wait), string.Join(" | ", notices));
        Do("packbuyer", s => { s.Talk(Context.Data.Npcs[keeper.Id]); s.ManagePackTrain("sell", ["donkey"]); Assert.True(s.Answer(true)); });
        Assert.Equal((15_000, true), On("packbuyer", s => (s.Money - (s.AchievementSilver() - paid), s.Character.PackTrain == null)));
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.PackGoods) == null, Wait), "the tab is still there");
    }

    [Fact]
    public async Task What_belongs_to_the_ship_or_stays_with_the_captain_never_goes_on_an_animal()
    {
        var (client, _, _) = await JoinAsync("packbarred");
        using var _c = client;
        Do("packbarred", s =>
        {
            Give(s, "horse");
            var dynamite = Context.Data.Items.Goods.Keys.Where(ClientSession.IsShipEquipment).Take(20).Select(k => new ItemStack { Name = k });
            string quest = Context.Data.Items.Goods.Keys.First(k => ItemCatalog.Text(k, "GoodsType") == "Task" && ItemCatalog.Number(k, "ItemType") != 15);
            ItemStack[] barred =
            [
                new() { Name = Wool, Cost = 192 }, new() { Name = Wool }, new() { Name = ClientSession.ProvisionItem }, new() { Name = quest },
                new() { Name = "IDName_Pet0040", Pet = new PetRecord() }, new() { Name = s.Treasures.Rules.MapItems[0] }, .. dynamite,
            ];
            foreach (ItemStack item in barred)
            {
                int slot = Put(s, ViewId.BagItems, item);
                Assert.False(s.PutOnAnimal(ViewId.BagItems, slot, 1, item.Name), item.Name + " went on the animal");
                Assert.Same(item, s.Items[slot]);
                s.Items.Remove(slot);
            }
            // what he found himself goes on it ashore, not at sea
            var found = new ItemStack { Name = Wool, Found = true };
            Assert.Null(Book.Refusal(found, atSea: false));
            Assert.NotNull(Book.Refusal(found, atSea: true));
            Assert.Null(Book.Refusal(new ItemStack { Name = Potion }, atSea: true));
            // nor does any trade good of the catalogue without the mark
            Assert.All(Context.Data.Items.Goods.Keys.Where(s.TradeGoods), k => Assert.NotNull(Book.Refusal(new ItemStack { Name = k }, atSea: false)));
        });
    }

    [Fact]
    public async Task The_load_the_slots_and_the_animal_itself_set_the_limits()
    {
        var (client, notices, _) = await JoinAsync("packlimits");
        using var _c = client;
        Do("packlimits", s =>
        {
            Give(s, "donkey", Side1);
            PackTrain train = s.Character.PackTrain!;
            // a donkey is too small for the Caravan grade
            int big = Put(s, ViewId.BagItems, new ItemStack { Name = Side3 });
            s.ManagePackTrain("wear", ["3", big.ToString()]);
            Assert.Equal(Side1, train.Worn[2].Name);
            // as heavy as it carries, not one piece more
            float unit = ItemCatalog.CarriedWeight(Cloth);
            Assert.True(unit > 0);
            int most = (int)(90 / unit), slot = Put(s, ViewId.BagArticle, new ItemStack { Name = Cloth, Amount = most + 5 });
            Assert.False(s.PutOnAnimal(ViewId.BagArticle, slot, most + 1, Cloth));
            Assert.True(s.PutOnAnimal(ViewId.BagArticle, slot, most, Cloth));
            // the packs it needs for that stay on
            s.ManagePackTrain("unwear", ["2"]);
            Assert.True(train.Worn.ContainsKey(2));
            Assert.Equal(5, s.Bags[ViewId.BagArticle][slot].Amount);
            // knocked out, nothing moves
            var hp = typeof(ClientSession).GetProperty(nameof(ClientSession.Hp))!;
            int alive = s.Hp, goods = train.Goods.Keys.Single();
            hp.SetValue(s, 0);
            Assert.False(s.TakeOffAnimal(goods, 1, Cloth));
            hp.SetValue(s, alive);
            Assert.True(s.TakeOffAnimal(goods, 1, Cloth));
        });
        await Heard(client, notices, "too small");
        await Heard(client, notices, "too heavy");
        await Heard(client, notices, "too little room");
    }

    [Fact]
    public async Task Finds_go_on_the_animal_when_the_bag_is_full_and_stay_out_when_the_captain_says_so()
    {
        var (client, _, _) = await JoinAsync("packfinds");
        using var _c = client;
        Do("packfinds", s =>
        {
            Give(s, "mule");
            var herb = new MonsterDefinition { Name = "Test", Loot = "packtest", Scene = s.Scene };
            GameplayData.For(Context.Settings).LootTables["packtest"] = [new LootDrop { Item = Potion, Amount = 1, ChancePercent = 100 }];
            Assert.Single(s.DropLoot(herb));
            Assert.Empty(s.Character.PackTrain!.Goods);
            foreach ((int slot, ItemStack item) in s.Items.Where(p => p.Value.Name == Potion).ToList()) s.Items.Remove(slot);
            for (int slot = 1; slot <= s.BagCapacity; slot++) s.Items.TryAdd(slot, new ItemStack { Name = "IDName00000276", Wear = slot });
            Assert.Single(s.DropLoot(herb));
            Assert.Single(s.DropLoot(herb));
            Assert.Equal((Potion, 2), (s.Character.PackTrain.Goods[1].Name, s.Character.PackTrain.Goods[1].Amount));
            s.ManagePackTrain("finds", ["0"]);
            Assert.Empty(s.DropLoot(herb));
            Assert.Equal(2, s.Character.PackTrain.Goods[1].Amount);
        });
    }

    [Fact]
    public async Task A_shop_buys_from_the_tab_and_a_lent_donkey_leaves_its_goods_behind()
    {
        var (client, _, _) = await JoinAsync("packlent");
        using var _c = client;
        Do("packlent", s =>
        {
            Assert.True(s.LendPackAnimal());
            Assert.False(s.LendPackAnimal());
            Assert.Equal((6, 60f), (s.PackFreeSlots, s.PackFreeLoad));
            int slot = Put(s, ViewId.BagItems, new ItemStack { Name = Potion, Amount = 5 });
            Assert.True(s.PutOnAnimal(ViewId.BagItems, slot, 5, Potion));
            NpcDefinition store = Context.Data.Npcs.Values.First(n => n.Name == "Items Store" && n.Shop != null);
            s.OpenShop(store.Shop!);
            int before = s.Money, unit = s.SalePrice(Potion);
            Assert.True(unit > 0);
            Assert.True(s.SellToShop(store.Shop!.Keys.First(), ViewId.PackGoods, 1, 2));
            Assert.Equal(before + 2 * unit, s.Money);
            Assert.Equal(3, s.Character.PackTrain!.Goods[1].Amount);
            // a full bag: the rest waits in the warehouse
            for (int i = 1; i <= s.BagCapacity; i++) s.Items.TryAdd(i, new ItemStack { Name = "IDName00000276", Wear = i });
            s.ReturnPackAnimal();
            Assert.Null(s.Character.PackTrain);
            Assert.Equal(3, s.Character.Warehouse.Values.Where(i => i.Name == Potion).Sum(i => i.Amount));
        });
    }

    /// <summary>The owner, 2026-12-27: the bag of the animal is open everywhere, also at sea and in instances.</summary>
    [ClientInstallFact]
    public async Task The_tab_stays_open_at_sea_and_in_a_dungeon_but_trade_goods_stay_out_of_it_at_sea()
    {
        var (client, _, scripts) = await JoinAsync("packabroad");
        using var _c = client;
        Do("packabroad", s => { Give(s, "horse", Saddle1); s.Character.PackTrain!.Goods[1] = new ItemStack { Name = Wool, Amount = 2, Found = true }; });
        foreach (int scene in new[] { 1024003, 1601002, 1601020 })
        {
            if (scene == 1024003) client.Say("/ship " + scene); else Do("packabroad", s => { s.ForceLand = false; s.Travel(scene); });
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && On("packabroad", s => s.InWorld && s.Scene == scene), Wait), "not in " + scene);
            Do("packabroad", s =>
            {
                Assert.Equal(scene == 1024003, s.AtSea);
                int slot = Put(s, ViewId.BagItems, new ItemStack { Name = Potion, Amount = 5 });
                Assert.True(s.PutOnAnimal(ViewId.BagItems, slot, 5, Potion), "put, scene " + scene);
                int on = s.Character.PackTrain!.Goods.Single(g => g.Value.Name == Potion).Key;
                Assert.True(s.TakeOffAnimal(on, 5, Potion), "take, scene " + scene);
                int found = Put(s, ViewId.BagItems, new ItemStack { Name = Wool, Found = true });
                Assert.Equal(scene != 1024003, s.PutOnAnimal(ViewId.BagItems, found, 1, Wool));
                foreach ((int slotOf, ItemStack item) in s.Items.ToList()) if (item.Name is Potion or Wool) s.Items.Remove(slotOf);
            });
        }
        Assert.Equal(4, On("packabroad", s => s.Character.PackTrain!.Goods.Values.Where(i => i.Name == Wool).Sum(i => i.Amount)));
        // beaten in the dungeon: the goods stay, and nobody moves them while he lies there
        Do("packabroad", s =>
        {
            int slot = Put(s, ViewId.BagItems, new ItemStack { Name = Potion });
            s.TakeBossDamage(Context.Data.Monsters.Values.First(m => m.Scene == s.Scene), 1_000_000);
            Assert.True(s.Hp <= 0);
            Assert.False(s.PutOnAnimal(ViewId.BagItems, slot, 1, Potion));
            Assert.Equal(4, s.Character.PackTrain!.Goods.Values.Sum(i => i.Amount));
        });
    }

    [Fact]
    public async Task Another_captain_sees_the_animal_until_it_is_sent_away()
    {
        var (owner, _, _) = await JoinAsync("packowner");
        using var _a = owner;
        Do("packowner", s => { Give(s, "donkey", Saddle1); s.ManagePackTrain("name", ["Rosinante"]); });
        var (other, _, scripts) = await JoinAsync("packviewer");
        using var _b = other;
        int scene = On("packowner", s => s.Scene);
        if (On("packviewer", s => s.Scene) != scene) Do("packviewer", s => s.Travel(scene));
        await Heard(other, scripts, "scPackShow \bdonkey\bRosinante\b" + Saddle1);
        owner.Command("PackTrain call");
        await Heard(other, scripts, "scPackHide");
        Assert.True(On("packowner", s => s.HasPackAnimal && s.PackFreeSlots == 6), "its goods are out of reach");
    }

    [Fact]
    public void Saves_without_an_animal_load_and_one_with_goods_comes_back_whole()
    {
        Assert.Null(JsonSerializer.Deserialize<CharacterRecord>("{\"Name\":\"Old\",\"Money\":7}")!.PackTrain);
        var record = new CharacterRecord { PackTrain = new PackTrain { Owned = ["donkey", "mule"], Active = "mule", Name = "Rosinante", Out = false, LoadFinds = false } };
        record.PackTrain.Worn[2] = new ItemStack { Name = Side1 };
        record.PackTrain.Goods[9] = new ItemStack { Name = Wool, Amount = 12, Found = true };
        PackTrain back = JsonSerializer.Deserialize<CharacterRecord>(JsonSerializer.Serialize(record))!.PackTrain!;
        Assert.Equal(("mule", "Rosinante", false, false, 2), (back.Active, back.Name, back.Out, back.LoadFinds, back.Owned.Count));
        Assert.Equal((Side1, Wool, 12, true), (back.Worn[2].Name, back.Goods[9].Name, back.Goods[9].Amount, back.Goods[9].Found));
    }
}
