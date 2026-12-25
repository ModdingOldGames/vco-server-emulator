using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Consumables (Soldier96 ITEM-03, 04, 06, 07; docs/buffs.md): instant kits leave no
/// state icon, the medicine cabinets ask for their profession, socket stones are not drunk, all dyes share the Article page,
/// and a material's grade follows the monster that drops it.
/// </summary>
[Collection("server")]
public sealed class ConsumableTests(ServerFixture fixture)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string LargeKit = "DJ002089", InfantryKit = "DJ003653", Cabinet = "DJ007091";
    private const int ArmedBusinessman = 5;

    private World World => fixture.Server!.Context.World;
    private GameData Data => fixture.Server!.Context.Data;

    private async Task<GameClient> Join(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.BagItems) != null, Wait));
        return client;
    }

    private ClientSession Session(GameClient c) => World.Sessions.Single(s => s.Name.Equals(c.Options.Account, StringComparison.OrdinalIgnoreCase));

    /// <summary>The player's states, without the one the December snow of Athens Port gives everybody who stands in it.</summary>
    private static IEnumerable<string> States(ClientSession s) => s.BuffKeys.Where(k => k != ClientSession.SnowflakeBuff);

    private static void Private(ClientSession s, string method)
        => typeof(ClientSession).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(s, null);

    private static bool Use(ClientSession s, string item) => s.UseItem(s.Items.Single(p => p.Value.Name == item).Key);

    [Client070InstallFact]
    public async Task Instant_kit_heals_without_a_state_icon_and_is_kept_at_full_health()
    {
        using var c = await Join("itkit");
        lock (World.Sync)
        {
            var s = Session(c);
            s.GrantSkill("SKILL_HAND", 60);
            s.RefreshStats();
            Assert.True(s.MaxHp > 600, $"max HP {s.MaxHp}");
            Assert.True(s.GiveItem(LargeKit, 2));
            s.SetHp(s.MaxHp);
            Assert.True(Use(s, LargeKit));
            Assert.Equal(2, s.Owned(LargeKit));
            s.SetHp(50);
            Assert.True(Use(s, LargeKit));
            Assert.Equal(550, s.Hp);
            Assert.Equal(1, s.Owned(LargeKit));
            Assert.Empty(States(s));
        }
    }

    [Client070InstallFact]
    public async Task Infantry_kit_restores_what_its_text_says_and_its_immunity_ends()
    {
        using var c = await Join("itinfantry");
        lock (World.Sync)
        {
            var s = Session(c);
            s.GrantSkill("SKILL_HAND", 60);
            s.RefreshStats();
            Assert.Equal(0, s.Character.WorkRoute); // 0.70 names no profession for these kits
            Assert.True(s.GiveItem(InfantryKit, 1));
            s.SetHp(50);
            s.SetSp(0);
            Assert.True(Use(s, InfantryKit));
            Assert.Equal(400, s.Hp);
            Assert.Equal(Math.Min(100, s.MaxSp), s.Sp);
            Assert.InRange(s.BuffSecondsLeft("BF0828"), 1, 10);
            Assert.Equal(0, s.Owned(InfantryKit));
        }
    }

    [Client070InstallFact]
    public async Task A_saved_cell_of_an_instant_kit_is_dropped_at_login()
    {
        using var c = await Join("itstuck");
        lock (World.Sync)
        {
            var s = Session(c);
            s.Character.Buffs = [new SavedBuff { Key = "BF0760", Left = 280, Stacks = 1 }, new SavedBuff { Key = "BF0511", Left = 280, Stacks = 1 }];
            Private(s, "LoadBuffs");
            Assert.Equal(["BF0511"], States(s));
        }
    }

    [Client070InstallFact]
    public async Task Medicine_cabinet_asks_for_an_Armed_Businessman_of_its_level()
    {
        using var c = await Join("itcabinet");
        lock (World.Sync)
        {
            var s = Session(c);
            Assert.True(s.GiveItem(Cabinet, 1));
            Assert.False(s.MeetsProfession(Cabinet));
            Assert.True(Use(s, Cabinet));
            Assert.Equal(1, s.Owned(Cabinet));
            s.Character.WorkRoute = 1;
            Assert.False(s.MeetsProfession(Cabinet));
            s.Character.WorkRoute = ArmedBusinessman;
            Assert.True(s.MeetsProfession(Cabinet));
            Assert.True(Use(s, Cabinet));
            Assert.Equal(1, s.Owned(Cabinet)); // spent by the healing stunts only
            s.SetVocationLevel(50);
            Assert.False(s.MeetsProfession("DJ007092"));
            s.SetVocationLevel(51);
            Assert.True(s.MeetsProfession("DJ007092"));
            Assert.False(s.MeetsProfession("DJ007093"));
            s.SetVocationLevel(101);
            Assert.True(s.MeetsProfession("DJ007093"));
            // "Healing amount: 250 / 500 / 1000"
            var use = typeof(ClientSession).GetMethod("UseCabinet", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            foreach (string item in new[] { "DJ007091", "DJ007092", "DJ007093" }) Assert.True(s.GiveItem(item, 1));
            Assert.Equal([250, 500, 1000], new[] { 1, 2, 3 }.Select(grade => (int)use.Invoke(s, [grade])!));
            // the client marks the cell with the same two numbers
            var sent = ClientSession.ItemProperties(new ItemStack { Name = "DJ007093", Amount = 1 }, 1);
            Assert.Equal(ArmedBusinessman, Convert.ToInt32(sent["NeedWork"]));
            Assert.Equal(101, Convert.ToInt32(sent["NeedWorkLevel"]));
        }
    }

    [Client070InstallFact]
    public async Task Socket_stones_and_namesakes_give_no_buff_and_the_Poisoning_Potion_costs_health()
    {
        string[] none = ["DJ006724", "DJ006868", "DJ006685", "DJ003194", "IDName00000578", "IDName00004545", "IDName00004994", "IDName00011046"];
        Assert.All(none, item => Assert.Null(Data.Buffs.ForItem(item)));
        List<string> shelf = Data.Npcs[GameData.ApothecaryId].Shop![17];
        Assert.DoesNotContain(shelf, none.Contains);
        Assert.Contains(InfantryKit, shelf);
        using var c = await Join("itstone");
        lock (World.Sync)
        {
            var s = Session(c);
            Assert.True(s.GiveItem("DJ006724", 1));
            Assert.True(Use(s, "DJ006724"));
            Assert.Equal(1, s.Owned("DJ006724"));
            Assert.True(s.GiveItem("DJ003161", 1));
            Assert.True(s.MaxHp <= 2000);
            int hp = s.Hp;
            Assert.True(Use(s, "DJ003161"));
            Assert.Equal((1, hp), (s.Owned("DJ003161"), s.Hp));
            Assert.Empty(States(s));
        }
    }

    /// <summary>Values the owner set on 2026-12-25 after the articles' own texts.</summary>
    [Client070InstallFact]
    public void Potions_have_the_values_of_their_article_texts()
    {
        int Of(string item, string stat) => Data.Buffs.ForItem(item)!.Effect(stat);
        Assert.Equal(30, Of("DJ003161", "AT"));
        Assert.Equal(-2000, Data.Buffs.ForItem("DJ003161")!.Instant["HP"]);
        Assert.Equal((10, 20, 30), (Of("DJ003665", "ShipHitPercent"), Of("DJ003666", "ShipHitPercent"), Of("DJ003667", "ShipHitPercent")));
        Assert.Equal((25, 50, 1), (Of("DJ003656", "MoveSpeedHundredths"), Of("DJ003657", "MoveSpeedHundredths"), Of("DJ003658", "MoveSpeed")));
        Assert.True(Data.Buffs.ForItem("DJ003163")!.Has("Party"));
        // Maltese Glory is on no shelf, but a piece in a bag still works
        Assert.DoesNotContain(Data.Npcs.Values.Where(n => n.Shop != null), n => n.Shop!.Values.Any(shelf => shelf.Contains("DJ007116")));
        Assert.True(Data.Buffs.ForItem("DJ007116")!.Instant["Exp:PROFESSION"] > 0);
    }

    [Client070InstallFact]
    public async Task The_weaker_assault_potions_run_a_little_faster()
    {
        using var c = await Join("itassault");
        lock (World.Sync)
        {
            var s = Session(c);
            float plain = s.LandRunSpeed;
            Assert.True(s.GiveItem("DJ003657", 1));
            Assert.True(Use(s, "DJ003657"));
            Assert.Equal(0.05f, s.LandRunSpeed - plain, 0.005f);
        }
    }

    [Client070InstallFact]
    public async Task Christmas_foods_heal_ward_off_or_do_nothing()
    {
        const string gingerbread = "DJ007038", pudding = "DJ007039", cake = "DJ007040", stun = "BF0553";
        // only the event gives them
        Assert.DoesNotContain(Data.Npcs.Values.Where(n => n.Shop != null), n => n.Shop!.Values.Any(shelf => shelf.Any(i => i is gingerbread or pudding or cake)));
        using var c = await Join("itxmas");
        lock (World.Sync)
        {
            var s = Session(c);
            foreach (string food in new[] { gingerbread, pudding, cake }) Assert.True(s.GiveItem(food, 1));
            Assert.True(Use(s, cake)); // kept at full health
            Assert.Equal(1, s.Owned(cake));
            s.SetHp(1);
            int hp = s.Hp;
            Assert.True(Use(s, cake));
            Assert.Equal((0, Math.Min(s.MaxHp, hp + 1500)), (s.Owned(cake), s.Hp));

            Assert.True(Use(s, pudding));
            Assert.Equal(1, s.Owned(pudding));
            Assert.False(s.KeepsItemsOnDeath);

            Assert.True(Use(s, gingerbread));
            Assert.Equal(0, s.Owned(gingerbread));
            Assert.Equal(60, Data.Buffs.ForItem(gingerbread)!.Seconds);
            Assert.False(s.ApplyBuff(stun, 3, "a monster"));
            Assert.True(s.ApplyBuff(stun, 3, "another player", byPlayer: true));
        }
    }

    [Client070InstallFact]
    public async Task Windspeed_medicine_reaches_the_team_in_the_same_scene()
    {
        using var a = await Join("itwinda");
        using var b = await Join("itwindb");
        using var far = await Join("itwindc");
        lock (World.Sync)
        {
            ClientSession sa = Session(a), sb = Session(b), sc = Session(far);
            foreach (var mate in new[] { sb, sc })
            {
                TeamDirectory.Invite(sa, mate.Name);
                TeamDirectory.Answer(mate, true);
            }
            Assert.Equal(3, sa.Team!.Members.Count);
            sc.EnterScene(1024001);
            Assert.NotEqual(sa.Scene, sc.Scene);
            Assert.True(sa.GiveItem("DJ003163", 1));
            Assert.True(Use(sa, "DJ003163"));
            Assert.Contains("BF0515", sa.BuffKeys);
            Assert.Contains("BF0515", sb.BuffKeys);
            Assert.DoesNotContain("BF0515", sc.BuffKeys);
        }
    }

    [Client070InstallFact]
    public void Potions_last_as_long_as_their_article_says()
    {
        foreach (string key in new[] { "DJ003656", "DJ003657", "DJ003658", "DJ003668", "DJ003669", "DJ003670" })
            Assert.Equal(600, Data.Buffs.ForItem(key)!.Seconds);
    }

    [Client070InstallFact]
    public async Task All_dyes_share_the_Article_page_and_old_stacks_move_there()
    {
        string[] dyes = Enumerable.Range(914, 8).Where(n => n != 915).Select(n => $"IDName{n:D8}").ToArray(); // 915 is the trade good
        Assert.All(dyes, dye => Assert.Equal("Material", ItemCatalog.Text(dye, "GoodsType")));
        Assert.All(dyes, dye => Assert.True(Data.PhotoOf(dye) > 0 && Data.PriceOf(dye) > 0, dye));
        using var c = await Join("itdyes");
        lock (World.Sync)
        {
            var s = Session(c);
            s.Items[15] = new ItemStack { Name = dyes[0], Amount = 4 }; // where the rc12 saves have it
            Assert.True(s.GiveItem(dyes[0], 1));
            Private(s, "SortMaterials"); // runs at login
            Assert.DoesNotContain(s.Items.Values, i => i.Name == dyes[0]);
            Assert.Equal(5, Assert.Single(s.Bags[ViewId.BagArticle].Values, i => i.Name == dyes[0]).Amount);
        }
    }

    /// <summary>Whatever a shop sells has a class, so it has the right page, a weight and a tooltip (the green, black, white and
    /// yellow dyes had none and fell on the Item page). Letter paper and the two Valentine gifts belong on the Item page.</summary>
    [Client070InstallFact]
    public void Everything_on_a_shelf_has_an_article_class()
    {
        var bare = Data.Npcs.Values.Where(n => n.Shop != null).SelectMany(n => n.Shop!.Values.SelectMany(v => v)).Distinct()
            .Except(["IDName00004391", "IDName00004557", "IDName00004558"])
            .Where(item => ItemCatalog.Text(item, "GoodsType").Length == 0).Order().ToList();
        Assert.True(bare.Count == 0, string.Join(", ", bare));
    }

    [Client070InstallFact]
    public void Low_monster_drops_sell_for_what_their_monster_is_worth_also_from_old_bags()
    {
        // before 2026-12-25 1,119 / 195 / 831 / 1,155 / 75 silver
        foreach ((string item, int price) in new[] { ("IDName00004662", 27), ("IDName00004626", 27), ("IDName00004666", 39), ("IDName00004669", 63), ("IDName00013263", 27) })
        {
            Assert.Equal(price, Data.PriceOf(item));
            Assert.Equal(price / 2, VoyageCentury.Core.Economy.MarketPricing.Of(fixture.Server!.Context).NpcBuyBack(item));
        }
        // the bots' market follows: an older file's price and its trades no longer count
        var ledger = VoyageCentury.Core.Economy.MarketLedger.Of(fixture.Server!.Context);
        var rebase = ledger.GetType().GetMethod("Rebase", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        VoyageCentury.Core.Economy.MarketItemState After(double price, long reference)
        {
            var state = new VoyageCentury.Core.Economy.MarketItemState { Price = price, Reference = reference, Updated = 5 };
            rebase.Invoke(ledger, ["IDName00004662", state]);
            return state;
        }
        Assert.Equal((27.0, 27L, true), (After(1119, 0).Price, After(1119, 0).Reference, After(1119, 0).RebasedAt >= 5)); // older file
        Assert.Equal(54, After(2238, 1119).Price, 0.01); // twice the old base price stays twice
        Assert.Equal((60.0, 0L), (After(60, 0).Price, After(60, 0).RebasedAt)); // within what demand can do
        Assert.Equal((90.0, 0L), (After(90, 27).Price, After(90, 27).RebasedAt));
    }

    /// <summary>
    /// The Red Fox (level 1) dropped a level 47 Worn Hide: the keyword table had taken the Fox Spirit's numbers. A drop's
    /// grade stays near the lowest monster that has it; the hunting items follow the VCO Almanac 1.09 (2008).
    /// </summary>
    [Client070InstallFact]
    public void A_drops_grade_is_not_far_above_its_monster()
    {
        var almanac = new Dictionary<string, int>
        {
            ["IDName00004662"] = 1, ["IDName00004620"] = 3, ["IDName00004618"] = 4, ["IDName00004622"] = 6, ["IDName00004623"] = 7,
            ["IDName00013026"] = 10, ["IDName00013028"] = 10, // Perfect Hide and High Class Chine (11) are quest articles here
        };
        Assert.All(almanac, p => Assert.Equal(p.Value, ItemCatalog.Number(p.Key, "Level")));
        Assert.Equal(6, ItemCatalog.Number("IDName00003480", "Level")); // Pilose Antler the trade good, not the hunting item

        var gameplay = GameplayData.For(fixture.Server!.Settings);
        var lowest = new Dictionary<string, MonsterDefinition>();
        foreach (MonsterDefinition m in Data.Monsters.Values)
            foreach (var drop in gameplay.LootFor(m))
                if (!lowest.TryGetValue(drop.Item, out var had) || m.Level < had.Level) lowest[drop.Item] = m;
        var faults = lowest.Where(p => !almanac.ContainsKey(p.Key) && ItemCatalog.Text(p.Key, "GoodsType") == "Material" && ItemCatalog.Number(p.Key, "Level", 1) > p.Value.Level / 10 + 5)
            .Select(p => $"{p.Key} {Data.NameOf(p.Key)} level {ItemCatalog.Number(p.Key, "Level")} from {p.Value.Name} level {p.Value.Level}").ToList();
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }
}
