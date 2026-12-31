using System.Text.RegularExpressions;
using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The Merchant Guild's city tasks ask for what their own 0.70 text asks for (city_task_objectives_070.csv,
/// guild-quests-070.csv): the goods, the amounts and the silver; a captain in the middle of one keeps his old demand.
/// </summary>
[Collection("server")]
public sealed class GuildQuestDemandTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private const int Plantation = 74102, NavyBase = 75303, WiseMan = 74403, MerchantTest = 72203;

    private World World => fixture.Server!.Context.World;
    private QuestBook Book => QuestBook.For(fixture.Server!.Settings);

    /// <summary>Amounts the text gives in words, or not at all.</summary>
    private static readonly Dictionary<int, string> AmountInWords = new()
    {
        [72601] = "pays for 'more than 10 baskets'", [73002] = "pays for 'more than 10 baskets'", [74403] = "riddles (IGG guide)",
        [74502] = "every kind of wine, one case each (IGG guide)", [74703] = "a pair of gold, a pair of silver, both dresses including hats",
        [75802] = "one piece of Sarira",
    };

    /// <summary>Numbers of the text that are no amount of an ordered good: "price", "sold" on the way, "years", "level" ...</summary>
    private static readonly Dictionary<int, int[]> OtherNumbers = new()
    {
        [70303] = [2], [70704] = [3], [70805] = [3], [71004] = [4], [71203] = [3], [72204] = [20], [72401] = [10], [72402] = [10], [72404] = [70],
        [72408] = [1], [72601] = [60, 10], [72602] = [60], [72603] = [20], [72605] = [10], [72607] = [10], [72610] = [10], [73001] = [10],
        [73002] = [50, 10], [73005] = [65], [73202] = [10], [73203] = [10], [73205] = [10], [73304] = [100], [73501] = [100], [73504] = [10],
        [73803] = [2], [74002] = [7], [74102] = [2], [74103] = [6], [74402] = [5], [74403] = [3], [74703] = [20], [74802] = [3], [75002] = [5],
        [75101] = [4], [75203] = [2], [75301] = [4], [75303] = [7, 6], [75401] = [7],
    };

    /// <summary>What the task texts call a good, where the article list has another word for it.</summary>
    private static readonly Dictionary<string, string> InTheText = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Pendant Lamp"] = "Pendent Lamp", ["Western Medical Liquor"] = "Medical Li|Cordial", ["Scorpion Venom"] = "Scorpion Poison", ["High-Level Healing Potion"] = "Healing Potion",
        ["Level 3 Timber"] = "Level 3 Lumber", ["Level 4 Timber"] = "Level 4 Lumber", ["Level 5 Timber"] = "Level 5 Lumber", ["Level 6 Timber"] = "Level 6 Lumber",
        ["Level 7 Timber"] = "Level 7 Lumber", ["Bronze"] = "Level 3 Metal", ["Cotton Fabric"] = "Cotton Cloth", ["Granulated Sugar"] = "Sugar", ["Hide"] = "",
        ["Porcelain"] = "China", ["Oil Painting"] = "Painting", ["Tunny"] = "Tuna", ["Cabinet"] = "", ["Secondary Antidote recipe"] = "Secondary Antidote",
        ["Watch"] = "Clock", ["Whiskey"] = "Whisky", ["Ivory"] = "Ivor", ["Vegetables"] = "Vegetable", ["Wood Carving"] = "Wooden Carving", ["Spices"] = "Spice", ["Seed of Recovery Leaf"] = "Seeds of Recovery Lea",
        ["Green Silver"] = "Silver Green", ["Snake Gall"] = "Snake's Gall", ["Bear's Gallbladder"] = "Bear Gallbladder", ["Merchant Prince Hat"] = "including hats",
        ["Merchant Princess Hat"] = "including hats", ["Recovery Leaf"] = "Recovery Lea", ["Goldware"] = "Gold ware", ["Silverware"] = "Silver",
        ["Poison Bee Sting"] = "Poison Stinger", ["Holy light leaves"] = "Holy Light Weed", ["Crinum Lily"] = "Crinum Lil", ["Emerald"] = "Jadeite",
        ["Bloodthirsty Flower Seed"] = "Frezel Seed", ["Bloodthirsty Flower"] = "Frezel", ["Reishi"] = "Mystic Fungus", ["Seed of Reishin"] = "Mystic Fungus Seed",
        ["Seed of Saussurea Involucrate"] = "Pure White Lotus Seed", ["Seed of Crinum Lily"] = "Crinum Lily Seed", ["Copper"] = "Copper",
    };

    private static List<QuestItem> Asked(QuestDefinition quest)
        => quest.Requires.Count > 0 ? quest.Requires : [new QuestItem { Name = quest.Item, Amount = quest.Count }];

    [Client070InstallFact]
    public void Every_guild_task_asks_for_the_goods_and_amounts_of_its_text()
    {
        ClientText text = ClientText.For(fixture.Server!.Settings.ResourcePath);
        var data = fixture.Server!.Context.Data;
        var wrong = new List<string>();
        int compared = 0;
        foreach (QuestDefinition quest in Book.Quests.Where(q => q.Category == "Merchant" && !Book.IsHidden(q.Id) && q.Kind == QuestKind.Bring))
        {
            string key = quest.OfferKey.StartsWith("task:", StringComparison.Ordinal) ? quest.OfferKey : $"task:{quest.Id}01";
            if (text.Resolve(key) is not { Length: > 0 } said) { wrong.Add($"{quest.Id}: no text {key}"); continue; }
            said = Regex.Replace(ClientSession.Renumbered(quest, said).Replace((char)3, ' '), @"\s+", " ");   // as the player reads it, with our shorter amounts
            compared++;
            var numbers = Regex.Matches(said, @"(?<![\w.])\d[\d,]*").Select(m => int.Parse(m.Value.Replace(",", ""))).ToList();
            List<QuestItem> asked = Asked(quest);
            if (!AmountInWords.ContainsKey(quest.Id))
                foreach (QuestItem item in asked.Where(item => !numbers.Contains(item.Amount))) wrong.Add($"{quest.Id}: {item.Amount} {data.NameOf(item.Name)} is not an amount of its text");
            if (quest.Fee > 0 && !numbers.Contains(quest.Fee)) wrong.Add($"{quest.Id}: {quest.Fee} silver is not in its text");
            foreach (int number in numbers.Distinct())
                if (number != quest.Fee && asked.All(item => item.Amount != number) && !OtherNumbers.GetValueOrDefault(quest.Id, []).Contains(number))
                    wrong.Add($"{quest.Id}: its text says {number}, the task does not");
            if (quest.Id is WiseMan or 74502) continue;   // the text names no good
            foreach (QuestItem item in asked)
            {
                string name = data.NameOf(item.Name), words = InTheText.GetValueOrDefault(name, name);
                if (!words.Split('|').Any(word => said.Contains(word, StringComparison.OrdinalIgnoreCase)) && !said.Contains(name, StringComparison.OrdinalIgnoreCase))
                    wrong.Add($"{quest.Id}: its text does not name {name}");
            }
        }
        output.WriteLine($"{compared} guild tasks compared with their text");
        Assert.True(compared > 140, $"only {compared} compared");
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Client070InstallFact]
    public void No_guild_chain_breaks_at_a_task_that_is_not_offered()
    {
        foreach (QuestDefinition quest in Book.Quests.Where(q => q.Category == "Merchant" && !Book.IsHidden(q.Id)))
            Assert.DoesNotContain(quest.Prerequisites, Book.IsHidden);
    }

    private async Task<GameClient> Join(string name)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret" });
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private void On(GameClient client, Action<ClientSession> action)
    {
        lock (World.Sync) action(World.Sessions.Single(s => s.Name == client.Options.Account));
    }

    /// <summary>Loads what fits and hands it in, until nothing is owed; the trips it took.</summary>
    /// <summary>One piece as it comes for such an order: trade goods bought into the cabin, within the ship's load; the rest into the bag.</summary>
    private static bool Load(ClientSession s, string name)
    {
        if (ItemCatalog.Number(name, "ItemType") != VoyageCentury.Core.Protocol.Packets.SeaPackets.ItemTypeGoods) return s.GiveItem(name, 1);
        if (s.HoldRefusal(name, 1, always: true) != null) return false;
        if (s.Cargo.Values.FirstOrDefault(stack => stack.Name == name) is { } same) same.Amount++;
        else if (s.Cargo.Count < OpenVCO.Protocol.ViewId.CargoSlots) s.Cargo[Enumerable.Range(1, OpenVCO.Protocol.ViewId.CargoSlots).First(i => !s.Cargo.ContainsKey(i))] = new ItemStack { Name = name, Amount = 1, Cost = 1 };
        else return false;
        return true;
    }

    private static int Deliver(ClientSession s, QuestDefinition quest, int most)
    {
        int trips = 0;
        while (trips < most && !s.QuestCompleted(quest.Id))
        {
            QuestProgress progress = s.Character.Quests.Single(q => q.Id == quest.Id);
            foreach (QuestItem item in Asked(quest))
            {
                int with = quest.Requires.Count > 0 ? progress.Counts?.GetValueOrDefault(item.Name) ?? 0 : progress.Delivered;
                while (s.Owned(item.Name) + with < item.Amount && Load(s, item.Name)) { }
            }
            trips++;
            int open = s.Character.Quests.Count;
            s.OnNpcTalked(quest.ReturnTo);
            if (s.Character.Quests.Count == open && Asked(quest).All(item => (progress.Counts?.GetValueOrDefault(item.Name) ?? progress.Delivered) >= item.Amount)) break;
        }
        return trips;
    }

    [Client070InstallFact]
    public async Task A_captain_in_the_middle_of_a_task_keeps_its_old_demand()
    {
        using GameClient client = await Join("Itguildold");
        On(client, s =>
        {
            QuestDefinition today = Book.Find(Plantation)!;
            Assert.Equal(4, today.Requires.Count);
            // taken before the change and half handed in, as an old save has it (no Terms)
            s.Character.Quests.Add(new QuestProgress { Id = Plantation, Date = "2026-12-20", Delivered = 340, Count = 340 });
            QuestDefinition old = Book.TaskOf(s.Character.Quests.Single(q => q.Id == Plantation))!;
            Assert.Equal((350, 0, 0), (old.Count, old.Requires.Count, old.OfferKey.Length));
            Assert.Equal((today.Gold, today.Experience, today.ReturnTo), (old.Gold, old.Experience, old.ReturnTo));
            for (int n = 0; n < 10; n++)
            {
                Assert.True(s.GiveItem(old.Item, 1));
                s.OnNpcTalked(old.ReturnTo);
            }
            Assert.True(s.QuestCompleted(Plantation), "the old demand was not taken");
            Assert.Same(today, Book.Find(Plantation));
            // taken today: today's demand
            s.StartQuest(Book.Find(74103)!);
            Assert.Same(Book.Find(74103), Book.TaskOf(s.Character.Quests.Single(q => q.Id == 74103)));
        });
    }

    [Client070InstallFact]
    public async Task An_order_of_many_holds_goes_in_parts_and_counts_every_good()
    {
        using GameClient client = await Join("Itguildparts");
        On(client, s =>
        {
            QuestDefinition quest = Book.Find(Plantation)!;
            Assert.True(s.OversizeQuest(quest));
            s.StartQuest(quest);
            long before = s.Money;
            int trips = Deliver(s, quest, 200);
            output.WriteLine($"{quest.Id}: {trips} trips with a hold of {s.ShipLoadMax}");
            Assert.True(s.QuestCompleted(quest.Id), $"open after {trips} trips");
            Assert.True(trips > 11, $"only {trips} trips: the test proves nothing");
            Assert.Equal(before + quest.Gold, s.Money);
        });
    }

    [Client070InstallFact]
    public async Task The_navy_base_takes_its_silver_and_not_the_figurehead_on_the_bow()
    {
        using GameClient client = await Join("Itguildnavy");
        On(client, s =>
        {
            QuestDefinition quest = Book.Find(NavyBase)!;
            Assert.Equal((4, 3_000_000), (quest.Requires.Count, quest.Fee));
            const string figurehead = "IDName00004022";   // Wind Falcon Figurehead
            Assert.Contains(quest.Requires, item => item.Name == figurehead && item.Amount > 1);
            s.StartQuest(quest);
            s.Character.ShipFigurehead = new ItemStack { Name = figurehead, Amount = 1 };
            foreach (QuestItem item in quest.Requires) Assert.True(s.GiveItem(item.Name, item.Name == figurehead ? item.Amount - 1 : item.Amount), "no room for " + item.Name);
            s.SetMoney(quest.Fee + 7);
            s.OnNpcTalked(quest.ReturnTo);
            Assert.False(s.QuestCompleted(quest.Id), "the figurehead in use was counted as handed over");
            Assert.True(s.GiveItem(figurehead, 1));
            s.SetMoney(quest.Fee - 1);
            s.OnNpcTalked(quest.ReturnTo);
            Assert.False(s.QuestCompleted(quest.Id), "handed in without its silver");
            Assert.Equal((quest.Fee - 1, quest.Requires.Single(item => item.Name == figurehead).Amount), (s.Money, s.Owned(figurehead)));   // short of silver, the last goods stay his too
            s.SetMoney(quest.Fee + 7);
            s.HandInAndPay(quest);
            Assert.True(s.QuestCompleted(quest.Id));
            Assert.Equal(7 + quest.Gold, s.Money);
        });
    }

    [Client070InstallFact]
    public async Task The_wise_man_judges_the_purse_to_the_coin()
    {
        using GameClient client = await Join("Itguildwise");
        On(client, s =>
        {
            QuestDefinition quest = Book.Find(WiseMan)!;
            Assert.Equal((6, 8_128), (quest.Requires.Count, quest.ExactSilver));
            s.StartQuest(quest);
            s.SetMoney(8_129);
            Deliver(s, quest, 20);
            Assert.False(s.QuestCompleted(quest.Id), "8,129 silver passed");
            s.SetMoney(8_128);
            s.OnNpcTalked(quest.ReturnTo);
            Assert.True(s.QuestCompleted(quest.Id), "8,128 silver did not pass");
            Assert.Equal(8_128 + quest.Gold, s.Money);   // judged, not taken
        });
    }

    [Client070InstallFact]
    public async Task The_merchants_test_counts_what_was_earned_since()
    {
        using GameClient client = await Join("Itguildearn");
        On(client, s =>
        {
            QuestDefinition quest = Book.Find(MerchantTest)!;
            Assert.Equal((QuestKind.Earn, true, 250_000), (quest.Kind, quest.Gain, quest.Count));
            s.SetMoney(400_000);
            s.StartQuest(quest);
            s.OnNpcTalked(quest.ReturnTo);
            Assert.False(s.QuestCompleted(quest.Id), "the silver he had already counted");
            s.SetMoney(650_000);
            s.SendQuestState();
            s.SetMoney(649_999);
            s.OnNpcTalked(quest.ReturnTo);
            Assert.False(s.QuestCompleted(quest.Id), "spent silver counted");
            s.SetMoney(650_000);
            s.Deposit(100_000);
            s.OnNpcTalked(quest.ReturnTo);
            Assert.True(s.QuestCompleted(quest.Id), "silver at the bank did not count");
        });
    }
}
