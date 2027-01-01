using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Equipment audit (2026-12-10) S3, S5, S6 and the P3 equip messages: "choose one" quest rewards hand out one option, gear
/// never stacks (rewards, gifts, shop, saves), male / female cuts are refused to the other sex, a full doll or bag says why,
/// and "HandTo a" wears the very copy picked up.
/// </summary>
[Collection("server")]
public sealed class EquipRulesTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string Pickaxe = "IDName00003397";          // Inferior Pickaxe: a gathering tool, worn in the weapon hand, no requirement (the Pickaxe asks for Mining 31)
    private const string Clothes = "IDName_ZB003292";          // clothes (gear class 2), no requirement
    private const string FemaleCasualDress = "IDName00000644"; // "European Female Casual Dress", no requirement

    private readonly ServerFixture _fixture;
    private readonly Dictionary<GameClient, List<string>> _notices = new();

    public EquipRulesTests(ServerFixture fixture) => _fixture = fixture;

    private GameData Data => _fixture.Server!.Context.Data;

    private World World => _fixture.Server!.Context.World;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var notices = new List<string>();
        client.SystemMessageReceived += message => { lock (notices) notices.Add(message.Text); };
        _notices[client] = notices;
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private ClientSession Session(GameClient client) => World.Sessions.First(s => s.Name == client.Options.Account);

    private T OnServer<T>(Func<ClientSession, T> action, GameClient client)
    {
        lock (World.Sync) return action(Session(client));
    }

    private bool Heard(GameClient client, string fragment)
    {
        lock (_notices[client]) return _notices[client].Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private async Task LeaveAsync(GameClient client)
    {
        string name = client.Options.Account;
        client.Dispose();
        var until = GameClock.UtcNow + Wait;
        while (GameClock.UtcNow < until)
        {
            lock (World.Sync)
                if (!World.Sessions.Any(s => s.Name == name)) return;
            await Task.Delay(100);
        }
        Assert.Fail($"{name} did not leave the world");
    }

    private static IEnumerable<ItemStack> Carried(ClientSession session, string item)
        => session.Items.Values.Concat(session.Bags[ViewId.BagEquip].Values).Concat(session.Bags[ViewId.BagArticle].Values).Where(stack => stack.Name == item);

    private static void Complete(ClientSession session, QuestDefinition quest)
    {
        var progress = new QuestProgress { Id = quest.Id, Count = quest.Count };
        session.Character.Quests.Add(progress);
        typeof(ClientSession).GetMethod("CompleteQuest", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(session, [quest, progress]);
    }

    private string Key(string englishName) => Data.Strings.First(pair => pair.Value == englishName && ItemCatalog.Find(pair.Key) != null).Key;

    // S3: ContentGen marks the 0.70 "choose one" rewards; fixed articles beside the options stay fixed (877's Rare Gold).
    // 0.70 quest data (data/game/generated): the 1.21 set has none of these quests.
    [Client070InstallFact]
    public void Choose_one_rewards_are_flagged_in_the_quest_data()
    {
        QuestBook book = QuestBook.For(_fixture.Server!.Settings);
        foreach (int id in new[] { 630, 740, 747, 814, 827, 842, 850, 860, 868 })
            Assert.True(book.Find(id)!.RewardChoice, $"quest {id} is not a choice");
        Assert.False(book.Find(778)!.RewardChoice);   // Supporting Box + Rare Gold: both are given
        Assert.False(book.Find(880)!.RewardChoice);   // counted bundle
        QuestDefinition hades = book.Find(877)!;
        Assert.True(hades.RewardChoice);
        Assert.False(hades.RewardItems.First(item => Data.NameOf(item.Name) == "Rare Gold").Choice);
        Assert.Equal(10, hades.RewardItems.Count(item => item.Choice));
    }

    // S3: 740 "Choose one of the following weapons" gives one weapon: the profession's (Cutlass for the Royal Military
    // Officer), else the class of the highest weapon skill (a gunner gets the Newbie's Gun). 0.70 quest data and professions.
    [Client070InstallFact]
    public async Task Choose_one_reward_gives_one_weapon_by_profession_or_weapon_skill()
    {
        QuestDefinition quest = QuestBook.For(_fixture.Server!.Settings).Find(740)!;
        string[] options = quest.RewardItems.Select(item => item.Name).ToArray();
        Assert.Equal(["ZZB005085", "ZZB005001", "ZZB005169"], options);

        using GameClient gunner = await JoinAsync("iteqgun");
        await Pump(gunner);
        gunner.Say("/skill shot 30");
        Assert.True(await gunner.PumpUntilAsync(() => Heard(gunner, "Shooting is now level 30"), Wait), "no /skill answer");
        string[] got = OnServer(session =>
        {
            Complete(session, quest);
            return options.Where(option => Carried(session, option).Any()).ToArray();
        }, gunner);
        Assert.Equal(["ZZB005169"], got);

        using GameClient officer = await JoinAsync("iteqofficer");
        await Pump(officer);
        got = OnServer(session =>
        {
            session.Character.WorkRoute = Data.Research070.Professions.First(p => p.Name == "Royal Military Officer").Id;
            Complete(session, quest);
            return options.Where(option => Carried(session, option).Any()).ToArray();
        }, officer);
        Assert.Equal(["ZZB005085"], got);
        Assert.Contains("one of:", OnServer(session => session.QuestReward(quest), officer), StringComparison.Ordinal);
    }

    // S3 + S6: an outfit list (one Male and one Female cut per profession) gives the cut of the character's sex and line.
    // 0.70 quest data.
    [Client070InstallFact]
    public void Outfit_choice_follows_sex_and_profession()
    {
        QuestDefinition quest = QuestBook.For(_fixture.Server!.Settings).Find(810)!;
        Assert.True(quest.RewardChoice);
        var guardian = new QuestRewards.Chooser(true, "Empery Guardian / Imperial Guardian", "", _ => 0, Data.NameOf);
        QuestItem pick = Assert.Single(QuestRewards.Granted(quest, guardian));
        Assert.Equal("Female Armored Cavalry's Armor (Ordinary)", Data.NameOf(pick.Name));
        var pirate = new QuestRewards.Chooser(false, "Caribbean Pirate", "", _ => 0, Data.NameOf);
        Assert.StartsWith("Male Steel Tooth Ship Captain", Data.NameOf(Assert.Single(QuestRewards.Granted(quest, pirate)).Name));
    }

    /// <summary>Quest 752 names only the woman's Carol Robe in the client: a man gets the man's cut, the same in every number.</summary>
    [Client070InstallFact]
    public void A_single_outfit_reward_has_a_cut_for_each_sex()
    {
        QuestDefinition quest = QuestBook.For(_fixture.Server!.Settings).Find(752)!;
        string Given(bool female) => Data.NameOf(Assert.Single(QuestRewards.Granted(quest, new QuestRewards.Chooser(female, "", "", _ => 0, Data.NameOf))).Name);
        Assert.Equal(("Male Carol Robe (Ordinary)", "Female Carol Robe (Ordinary)"), (Given(false), Given(true)));
        foreach (string stat in new[] { "AddDF", "AddDodgeRatio", "AddMaxHP", "AddMaxSP", "NeedSkillLevel", "DFG", "Weight", "WearModel" })
            Assert.Equal(ItemCatalog.Number("ZZB001846", stat), ItemCatalog.Number("ZZB001352", stat));
        Assert.Equal(ItemCatalog.Text("ZZB001846", "NeedSkill"), ItemCatalog.Text("ZZB001352", "NeedSkill"));
    }

    /// <summary>Quest 80702 (London, "Exchange") gave everyone the women's armour: a man gets the men's cut, the same in every number.</summary>
    [Client070InstallFact]
    public void The_London_exchange_gives_the_armour_in_the_cut_of_the_captain()
    {
        const string mens = "IDName00000705", womens = "IDName00000706";
        QuestDefinition quest = QuestBook.For(_fixture.Server!.Settings).Find(80702)!;
        string Given(bool female) => Assert.Single(QuestRewards.Granted(quest, new QuestRewards.Chooser(female, "", "", _ => 0, Data.NameOf))).Name;
        Assert.Equal((mens, womens), (Given(false), Given(true)));
        foreach (string stat in new[] { "Kind", "Level", "AddDF", "AddDodgeRatio", "NeedSkillLevel", "DFGMax", "Weight", "WearModel", "WearModelF" })
            Assert.Equal(ItemCatalog.Number(womens, stat), ItemCatalog.Number(mens, stat));
        Assert.Equal(ItemCatalog.Text(womens, "NeedSkill"), ItemCatalog.Text(mens, "NeedSkill"));
        Assert.Equal(Data.PriceOf(womens), Data.PriceOf(mens));
        Assert.True(Data.PhotoOf(mens) > 0);
    }

    // S5: gear never stacks: two gifts, a gift of three and a shop purchase of two all land one per slot in the equipment tab.
    [ClientInstallFact]
    public async Task Gear_never_stacks_and_goes_to_the_equipment_tab()
    {
        using GameClient client = await JoinAsync("iteqnostack");
        await Pump(client);
        string sword = Data.Items.StarterEquipment[0].Name;
        Assert.True(ClientSession.Unstackable(sword));
        OnServer(session =>
        {
            session.Bags[ViewId.BagEquip].Clear();
            Assert.True(session.GiveItem(sword, 1));
            Assert.True(session.GiveItem(sword, 1));
            Assert.True(session.GiveItem(Pickaxe, 3));
            return 0;
        }, client);
        ItemStack[] swords = OnServer(session => Carried(session, sword).ToArray(), client);
        Assert.Equal(2, swords.Length);
        Assert.All(swords, stack => Assert.Equal(1, stack.Amount));
        Assert.Equal(3, OnServer(session => session.Bags[ViewId.BagEquip].Values.Count(stack => stack.Name == Pickaxe && stack.Amount == 1), client));
        Assert.Empty(OnServer(session => session.Items.Values.Where(stack => stack.Name == sword || stack.Name == Pickaxe).ToArray(), client));

        // shop: two copies bought at once are two articles
        OnServer(session =>
        {
            session.SetMoney(1_000_000);
            session.OpenShop(new Dictionary<int, List<string>> { [ViewId.ShopEquip] = [sword] });
            Assert.True(session.BuyFromShop(ViewId.ShopEquip, 1, 2));
            session.CloseShop();
            return 0;
        }, client);
        swords = OnServer(session => Carried(session, sword).ToArray(), client);
        Assert.Equal(4, swords.Length);
        Assert.All(swords, stack => Assert.Equal(1, stack.Amount));
    }

    // S5: a save from before (one slot "3 x" a sword) is split into single articles on the next login.
    [ClientInstallFact]
    public async Task Stacked_gear_in_a_save_is_split_on_load()
    {
        GameClient client = await JoinAsync("iteqsplit");
        await Pump(client);
        string sword = Data.Items.StarterEquipment[0].Name;
        OnServer(session =>
        {
            session.Bags[ViewId.BagEquip].Clear();
            session.Items[17] = new ItemStack { Name = sword, Photo = Data.PhotoOf(sword), Amount = 3 };
            session.Save();
            return 0;
        }, client);
        await LeaveAsync(client);
        using GameClient again = await JoinAsync("iteqsplit");
        await Pump(again);
        ItemStack[] swords = OnServer(session => Carried(session, sword).ToArray(), again);
        Assert.Equal(3, swords.Length);
        Assert.All(swords, stack => Assert.Equal(1, stack.Amount));
    }

    // S6: NeedSex comes from the English name; a man cannot wear the female cut (with a message), a woman can.
    [ClientInstallFact]
    public async Task Female_cut_is_refused_to_a_man_and_worn_by_a_woman()
    {
        Assert.Equal(ItemSex.Male, ItemCatalog.NeedSex("IDName00000504"));   // Male Sail-controller Hat
        Assert.Equal(ItemSex.Female, ItemCatalog.NeedSex("IDName00000534"));
        Assert.Equal(ItemSex.Female, ItemCatalog.NeedSex("IDName00000678")); // High-Level Female Officer Uniform
        Assert.Null(ItemCatalog.NeedSex(Data.Items.StarterEquipment[0].Name));
        Assert.Equal(ItemSex.Female, ItemCatalog.NeedSex(FemaleCasualDress));

        using GameClient client = await JoinAsync("iteqsex");
        await Pump(client);
        bool worn = OnServer(session =>
        {
            Assert.False(session.IsFemale);
            Assert.True(session.GiveItem(FemaleCasualDress, 1));
            int slot = session.Bags[ViewId.BagEquip].First(pair => pair.Value.Name == FemaleCasualDress).Key;
            session.MoveGear(ViewId.BagEquip, slot);
            return session.Bags[ViewId.Equipped].Values.Any(item => item.Name == FemaleCasualDress);
        }, client);
        Assert.False(worn);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "for female characters only"), Wait), "no refusal message");

        worn = OnServer(session =>
        {
            session.Character.Face = 3101002;   // an even Face: a woman (CharacterSex)
            int slot = session.Bags[ViewId.BagEquip].First(pair => pair.Value.Name == FemaleCasualDress).Key;
            session.MoveGear(ViewId.BagEquip, slot);
            return session.Bags[ViewId.Equipped].Values.Any(item => item.Name == FemaleCasualDress);
        }, client);
        Assert.True(worn, "a woman could not wear the female cut");
    }

    private const string FemaleWarriorArmor = "IDName00000706", MaleWarriorArmor = "IDName00000705";

    /// <summary>The two cuts of an article are the same thing: same page, cell, requirement, values and price. The High-Level Female Warrior
    /// Armor was a task article nobody could wear (2026-12-26).</summary>
    [Client070InstallFact]
    public void Male_and_female_cuts_are_the_same_kind_of_article()
    {
        string[] same = ["Kind", "ItemType", "GoodsType", "WearProp", "NeedSkill", "NeedSkillLevel", "NeedAnySkill", "NeedAnySkillLevel", "NeedRank", "Level",
            "AddDF", "AddDodgeRatio", "AddAT", "DFGMax", "Weight", "Price"];
        string Of(string key, string property) => property == "Price" ? Data.PriceOf(key).ToString() : ItemCatalog.Text(key, property) is { Length: > 0 } text ? text : ItemCatalog.Number(key, property).ToString();
        var byName = ItemCatalog.Names.Where(Data.Strings.ContainsKey).ToLookup(key => Data.Strings[key], StringComparer.OrdinalIgnoreCase);
        int pairs = 0;
        var wrong = new List<string>();
        foreach (IGrouping<string, string> male in byName.Where(g => ItemSex.Of(g.Key) == ItemSex.Male))
        {
            string name = System.Text.RegularExpressions.Regex.Replace(male.Key, @"\bmale\b", "Female", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            foreach (string key in male)
            {
                if (!byName.Contains(name)) continue;
                pairs++;
                // a name used twice (Male Warrior Hat) needs one twin like it
                if (!byName[name].Any(twin => same.All(p => Of(key, p) == Of(twin, p))))
                    wrong.Add($"{male.Key} {key}: " + string.Join(" | ", byName[name].Select(twin => twin + " " + string.Join(", ", same.Where(p => Of(key, p) != Of(twin, p)).Select(p => $"{p} {Of(key, p)}/{Of(twin, p)}")))));
            }
        }
        Assert.True(pairs > 150, $"only {pairs} pairs");
        Assert.Empty(wrong);
        // raised to the stronger cut (owner's side, 2026-12-26)
        foreach ((string key, int defence, int dodge, int price) in new[] { ("IDName00000730", 125, 40, 2_600_000), ("IDName00000741", 160, 45, 3_600_000) })
            Assert.Equal((defence, dodge, 2520, price), (ItemCatalog.Number(key, "AddDF"), ItemCatalog.Number(key, "AddDodgeRatio"), ItemCatalog.Number(key, "DFGMax"), Data.PriceOf(key)));
        // its own values (crafting_products_070.csv), picture and model of its cut
        foreach ((string property, int value) in new[] { ("AddDF", 70), ("AddDodgeRatio", 30), ("DFGMax", 2520), ("NeedSkillLevel", 51), ("Weight", 10), ("Photo", 210372), ("WearModelF", 3401024) })
            Assert.Equal(value, ItemCatalog.Number(FemaleWarriorArmor, property));
        Assert.Equal(ItemCatalog.Number(MaleWarriorArmor, "WearModelF"), ItemCatalog.Number(FemaleWarriorArmor, "WearModelF"));
    }

    /// <summary>Pieces owned from the time it was a task article lie as a pile on the Item page or in the warehouse: none is lost, each
    /// becomes a piece of its own, and a woman puts one on.</summary>
    [Client070InstallFact]
    public async Task Owned_female_warrior_armours_become_wearable_and_none_is_lost()
    {
        await LeaveAsync(await JoinAsync("iteqarmour"));
        CharacterRecord record = _fixture.Server!.Context.Accounts.FindCharacter("iteqarmour")!;
        lock (World.Sync)
        {
            record.Face = 3101002; // a woman (CharacterSex)
            (record.Items ??= [])[20] = new ItemStack { Name = FemaleWarriorArmor, Photo = 210600, Amount = 3 };
            (record.Warehouse ??= [])[1] = new ItemStack { Name = FemaleWarriorArmor, Photo = 210600, Amount = 2 };
        }
        using GameClient client = await JoinAsync("iteqarmour");
        client.Say("/skill seabattle 51");
        await Pump(client);
        OnServer(session =>
        {
            Assert.Equal(51, session.SkillLevel("SKILL_SEABATTLE"));
            Assert.Equal(3, Carried(session, FemaleWarriorArmor).Count());
            session.OpenWarehouse(0);
            session.WarehouseTake(1, int.MaxValue);
            Assert.Empty(session.Character.Warehouse);
            Assert.Equal(5, Carried(session, FemaleWarriorArmor).Count());
            Assert.All(Carried(session, FemaleWarriorArmor), piece => Assert.Equal((1, 2520), (piece.Amount, ClientSession.Durability(piece))));
            int slot = session.Items.First(pair => pair.Value.Name == FemaleWarriorArmor).Key; // where the pile lay
            Assert.True(session.MoveGear(ViewId.BagItems, slot));
            Assert.Contains(session.Bags[ViewId.Equipped].Values, piece => piece.Name == FemaleWarriorArmor);
            Assert.Equal(4, Carried(session, FemaleWarriorArmor).Count());
            return 0;
        }, client);
    }

    // P3: wearing with no cell left for the article, and taking off into a full bag, say why instead of doing nothing. A tool
    // goes to the weapon hand (EquipmentWearTests), so every cell, the hand included, holds an article of another class.
    [ClientInstallFact]
    public async Task Full_doll_or_full_bag_says_why()
    {
        using GameClient client = await JoinAsync("iteqfull");
        await Pump(client);
        bool stillInBag = OnServer(session =>
        {
            Dictionary<int, ItemStack> worn = session.Bags[ViewId.Equipped];
            worn.Clear();
            for (int slot = 1; slot <= ViewId.EquippedSlots; slot++) worn[slot] = new ItemStack { Name = Clothes, Amount = 1 };
            session.Bags[ViewId.BagEquip].Clear();
            session.Bags[ViewId.BagEquip][1] = new ItemStack { Name = Pickaxe, Amount = 1 };
            session.MoveGear(ViewId.BagEquip, 1);
            return session.Bags[ViewId.BagEquip].ContainsKey(1);
        }, client);
        Assert.True(stillInBag);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "no free equipment slot"), Wait), "no message for a full doll");

        bool stillWorn = OnServer(session =>
        {
            for (int slot = 1; slot <= ViewId.BagBaseSlots; slot++)
            {
                session.Bags[ViewId.BagEquip][slot] = new ItemStack { Name = Pickaxe, Amount = 1 };
                session.Items[slot] = new ItemStack { Name = "IDName00004591", Amount = 1 };
            }
            session.MoveGear(ViewId.Equipped, 4);
            return session.Bags[ViewId.Equipped].ContainsKey(4);
        }, client);
        Assert.True(stillWorn);
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "Your bag is full"), Wait), "no message for a full bag");
    }

    // P3 / S18: "HandTo a" wears the copy picked up with the cursor, not the first copy with that name.
    [ClientInstallFact]
    public async Task Wearing_from_the_cursor_equips_the_copy_picked_up()
    {
        using GameClient client = await JoinAsync("iteqhand");
        await Pump(client);
        string sword = Data.Items.StarterEquipment[0].Name;
        OnServer(session =>
        {
            session.Bags[ViewId.Equipped].Clear();
            session.Items.Remove(3);
            session.Items.Remove(7);
            session.Items[3] = new ItemStack { Name = sword, Photo = Data.PhotoOf(sword), Amount = 1, Cost = 3 };
            session.Items[7] = new ItemStack { Name = sword, Photo = Data.PhotoOf(sword), Amount = 1, Cost = 7 };
            return 0;
        }, client);
        client.Command($"Select {ViewId.BagItems} 0 7");
        await Pump(client);
        client.Command("HandTo a");
        Assert.True(await client.PumpUntilAsync(() => OnServer(session => session.Bags[ViewId.Equipped].Values.Any(item => item.Name == sword), client), Wait), "nothing worn");
        Assert.True(OnServer(session => session.Items.ContainsKey(3), client), "the first copy was worn instead");
        Assert.False(OnServer(session => session.Items.ContainsKey(7), client));
        Assert.Equal(7, OnServer(session => session.Bags[ViewId.Equipped].Values.First(item => item.Name == sword).Cost, client));
    }
}
