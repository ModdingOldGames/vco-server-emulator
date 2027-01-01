using System.Globalization;
using System.Reflection;
using OpenVCO.Bots;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// A task that takes 100,000 silver or more names the sum and waits for a yes before it takes anything (coordinator
/// 2026-12-30; before, the talk itself paid). Below that it is handed in as ever. The auction house does the same.
/// </summary>
[Collection("server")]
public sealed class QuestPriceTests(ServerFixture fixture, ITestOutputHelper output)
{
    /// <summary>100,000 silver to the Guild Manager; 5,000 to the instructor of Seville; two of 25,000,000 to one Minister.</summary>
    private const int SilkRoute = 773, Drawing = 220, ColonyProfits = 148, ColonyTime = 150;
    private const string TrinketMap = "propDJ3151";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private ServerContext Context => fixture.Server!.Context;
    private QuestBook Book => QuestBook.For(Context.Settings);

    private sealed class Captain(GameClient client, string name) : IDisposable
    {
        public GameClient Client { get; } = client;
        public string Name { get; } = name;
        public List<(string Text, string Yes, string No)> Asked { get; } = [];
        public List<string> Heard { get; } = [];
        public int Pages { get; set; }
        /// <summary>What achievements had paid when the purse was set: their silver is not counted.</summary>
        public long Paid { get; set; }
        public void Dispose() => Client.Dispose();
    }

    private T On<T>(Captain c, Func<ClientSession, T> look)
    {
        lock (Context.World.Sync) return look(Context.World.FindPlayer(c.Name)!);
    }

    private long Silver(Captain c) => On(c, s => s.Money - (s.AchievementSilver() - c.Paid));
    private void Purse(Captain c, long silver) => On(c, s => { c.Paid = s.AchievementSilver(); s.SetMoney(silver); return 0; });
    private bool Open(Captain c, int quest) => On(c, s => s.QuestActive(quest) && !s.QuestCompleted(quest));
    private bool Done(Captain c, int quest) => On(c, s => s.QuestCompleted(quest) && !s.QuestActive(quest));
    private static Task Pump(Captain c, int ms) => c.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private async Task<Captain> JoinAsync(string name)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = name, Password = "secret" });
        var captain = new Captain(client, name);
        client.ScriptReceived += m => { if (PriceQuestion.Of(m) is { } asked) { captain.Asked.Add(asked); output.WriteLine("? " + asked.Text); } };
        client.SystemMessageReceived += m => { captain.Heard.Add(m.Text); output.WriteLine(m.Text); };
        client.DialogueOpened += _ => captain.Pages++;
        await client.JoinAsync(name);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return captain;
    }

    private NpcDefinition Person(int quest) => Context.Data.Npcs[Book.Find(quest)!.ReturnTo];

    private async Task BesideAsync(Captain c, NpcDefinition npc, float away = 1f)
    {
        if (c.Client.World.SceneId != npc.Scene)
        {
            c.Client.Say("/go " + npc.Scene);
            Assert.True(await c.Client.PumpUntilAsync(() => c.Client.World.SceneId == npc.Scene && c.Client.World.Self.MoveCount > 0, Wait), "scene " + npc.Scene);
        }
        c.Client.Say(string.Create(CultureInfo.InvariantCulture, $"/tp {npc.X + away} {npc.Z}"));
        Assert.True(await c.Client.PumpUntilAsync(() => On(c, s => s.InTalkReach(npc.X, npc.Z)) == away < ClientSession.TalkReach, Wait), "not moved");
    }

    private void Take(Captain c, params int[] quests) => On(c, s =>
    {
        foreach (int id in quests) s.Character.Quests.Add(new QuestProgress { Id = id, Date = "2026-12-30", Terms = QuestProgress.CurrentTerms });
        return 0;
    });

    private async Task AskAsync(Captain c, Action act)
    {
        int before = c.Asked.Count;
        act();
        Assert.True(await c.Client.PumpUntilAsync(() => c.Asked.Count > before, Wait), "not asked");
        await Pump(c, 300);
        Assert.Equal(before + 1, c.Asked.Count);
    }

    [ClientInstallFact]
    public async Task A_small_sum_is_taken_as_ever_and_a_large_one_after_a_yes()
    {
        using Captain c = await JoinAsync("questprice");
        Take(c, Drawing, SilkRoute);
        await BesideAsync(c, Person(Drawing));
        Purse(c, 250_000);
        c.Client.Interact(Person(Drawing).Id);
        Assert.True(await c.Client.PumpUntilAsync(() => Done(c, Drawing), Wait), "the cheap task is not handed in");
        Assert.True(await c.Client.PumpUntilAsync(() => c.Heard.Contains("You hand over 5,000 silver coins."), Wait), "no line about the silver");
        await Pump(c, 300);
        Assert.Empty(c.Asked);

        NpcDefinition manager = Person(SilkRoute);
        await BesideAsync(c, manager);
        c.Client.Command("Talk window new");
        Assert.True(await c.Client.PumpUntilAsync(() => On(c, s => s.TalkPages), Wait), "no new window");
        Purse(c, 250_000);
        await AskAsync(c, () => c.Client.Interact(manager.Id));
        string gets = On(c, s => s.QuestReward(Book.Find(SilkRoute)!, own: true));
        Assert.NotEmpty(gets);
        Assert.EndsWith($": pay 100,000 silver? You get: {gets}.", c.Asked[0].Text);
        Assert.Contains(On(c, s => s.QuestTitle(Book.Find(SilkRoute)!)), c.Asked[0].Text);
        Assert.Equal((true, 250_000L), (Open(c, SilkRoute), Silver(c)));

        c.Client.Command(c.Asked[0].No);
        await Pump(c, 500);
        Assert.Equal((true, 250_000L, 1), (Open(c, SilkRoute), Silver(c), c.Asked.Count));

        await AskAsync(c, () => c.Client.Interact(manager.Id));
        c.Client.Command(c.Asked[0].Yes); // the answer to the question of before
        await Pump(c, 500);
        Assert.Equal((true, 250_000L), (Open(c, SilkRoute), Silver(c)));

        int pages = c.Pages;
        c.Client.Command(c.Asked[1].Yes);
        c.Client.Command(c.Asked[1].Yes);
        Assert.True(await c.Client.PumpUntilAsync(() => Done(c, SilkRoute) && c.Pages > pages, Wait), "not handed in, or no page after it");
        c.Client.Command(c.Asked[1].Yes);
        await Pump(c, 500);
        Assert.Equal((150_000L + Book.Find(SilkRoute)!.Gold, 2), (Silver(c), c.Asked.Count));
        Assert.Single(c.Heard, t => t == "You hand over 100,000 silver coins.");
    }

    /// <summary>One question at a time; a no to the first task does not hide the second, and the goods wait for the yes too.</summary>
    [ClientInstallFact]
    public async Task Two_tasks_of_one_person_are_asked_about_one_after_the_other()
    {
        using Captain c = await JoinAsync("questpricetwo");
        NpcDefinition minister = Person(ColonyProfits);
        Assert.Equal(minister.Id, Person(ColonyTime).Id);
        Take(c, ColonyProfits, ColonyTime);
        Assert.True(On(c, s => s.GiveItem(TrinketMap, 1)));
        await BesideAsync(c, minister);
        Purse(c, 60_000_000);
        int Maps() => On(c, s => s.Owned(TrinketMap));

        await AskAsync(c, () => c.Client.Interact(minister.Id));
        await AskAsync(c, () => c.Client.Command(c.Asked[0].No));
        Assert.NotEqual(c.Asked[0].Text, c.Asked[1].Text);
        c.Client.Command(c.Asked[1].No);
        await Pump(c, 500);
        Assert.Equal((2, 60_000_000L, 1), (c.Asked.Count, Silver(c), Maps()));
        Assert.True(Open(c, ColonyProfits) && Open(c, ColonyTime));

        await AskAsync(c, () => c.Client.Interact(minister.Id));
        await AskAsync(c, () => c.Client.Command(c.Asked[2].Yes));
        Assert.Equal((true, 1), (Done(c, ColonyProfits), Maps()));
        c.Client.Command(c.Asked[3].Yes);
        Assert.True(await c.Client.PumpUntilAsync(() => Done(c, ColonyTime), Wait), "the second is not handed in");
        await Pump(c, 300);
        Assert.Equal((4, 10_000_000L + Book.Find(ColonyProfits)!.Gold + Book.Find(ColonyTime)!.Gold, 0), (c.Asked.Count, Silver(c), Maps()));
        Assert.Equal(1, On(c, s => s.Owned(Book.Find(ColonyTime)!.RewardItems[0].Name)));
    }

    [ClientInstallFact]
    public async Task A_yes_from_afar_with_an_empty_purse_or_after_a_new_login_costs_nothing()
    {
        string late;
        NpcDefinition manager = Person(SilkRoute);
        using (Captain c = await JoinAsync("questpricefar"))
        {
            Take(c, SilkRoute);
            await BesideAsync(c, manager);
            Purse(c, 100_000);
            await AskAsync(c, () => c.Client.Interact(manager.Id));
            await BesideAsync(c, manager, 30f);
            c.Client.Command(c.Asked[0].Yes);
            Assert.True(await c.Client.PumpUntilAsync(() => c.Heard.Any(t => t.StartsWith("You have walked away", StringComparison.Ordinal)), Wait), "no word");
            Assert.Equal((true, 100_000L), (Open(c, SilkRoute), Silver(c)));

            await BesideAsync(c, manager);
            await AskAsync(c, () => c.Client.Interact(manager.Id));
            Purse(c, 99_999);
            c.Client.Command(c.Asked[1].Yes);
            Assert.True(await c.Client.PumpUntilAsync(() => c.Heard.Any(t => t.EndsWith("this task takes 100,000 silver coins and you carry 99,999.", StringComparison.Ordinal)), Wait), "the sum was not named");
            Assert.Equal((true, 99_999L), (Open(c, SilkRoute), Silver(c)));
            c.Client.Interact(manager.Id); // too little from the start: no question
            await Pump(c, 600);
            Assert.Equal(2, c.Asked.Count);

            Purse(c, 100_000);
            await AskAsync(c, () => c.Client.Interact(manager.Id));
            late = c.Asked[2].Yes;
        }
        await GameClock.Delay(1500);
        using Captain back = await JoinAsync("questpricefar");
        On(back, s => { back.Paid = s.AchievementSilver(); return 0; });
        long before = Silver(back);
        await BesideAsync(back, manager);
        back.Client.Command(late);
        await Pump(back, 600);
        Assert.Equal((true, before), (Open(back, SilkRoute), Silver(back)));
        // and he can hand it in as before
        await AskAsync(back, () => back.Client.Interact(manager.Id));
        back.Client.Command(back.Asked[0].Yes);
        Assert.True(await back.Client.PumpUntilAsync(() => Done(back, SilkRoute), Wait), "stuck after the new login");
    }

    /// <summary>The walk of a quest link and of Find NPC opens the talk, and leaves the answer to the player.</summary>
    [ClientInstallFact]
    public async Task The_walk_to_the_person_stops_at_the_question()
    {
        using Captain c = await JoinAsync("questpricewalk");
        NpcDefinition manager = Person(SilkRoute);
        Take(c, SilkRoute);
        await BesideAsync(c, manager, 12f);
        Purse(c, 250_000);
        WorldAtlas atlas = Atlas();
        var see = new BotPerception(c.Client, atlas, () => GameClient.Now);
        var nav = new Navigator(c.Client, see, TestEnvironment.ClientPath, output.WriteLine);
        using var finder = new NpcFinder(c.Client, see, nav, output.WriteLine);
        (float x, float z) = see.Position;
        Assert.True(finder.Start(NpcDirectory.Build(atlas, manager.Scene, x, z).First(n => n.Id == manager.Id), talk: true), finder.Reason);
        long end = GameClock.TickCount64 + 60_000;
        while (finder.Busy && GameClock.TickCount64 < end)
        {
            c.Client.Pump();
            finder.Update();
            await GameClock.Delay(100);
        }
        for (int i = 0; i < 20; i++) { c.Client.Pump(); finder.Update(); await GameClock.Delay(100); }
        Assert.True(finder.DialogueOpened, finder.Reason);
        Assert.Equal((1, true, 250_000L), (c.Asked.Count, Open(c, SilkRoute), Silver(c)));
    }

    /// <summary>Every question before a large sum says what the captain gets; the first payment for a colony has no reward of its own and
    /// says where it leads.</summary>
    [ClientInstallFact]
    public async Task Every_question_names_what_is_paid_for()
    {
        using Captain c = await JoinAsync("questpriceask");
        foreach (QuestDefinition quest in Book.Quests.Where(q => q.Fee >= ClientSession.AskSilverFrom && !Book.IsHidden(q.Id)))
        {
            string asked = On(c, s => s.FeeQuestion(quest));
            output.WriteLine($"{quest.Id} {asked}");
            Assert.Contains($"{quest.Fee:N0} silver", asked);
            Assert.DoesNotContain("nothing back", asked);
        }
        // no longer than the longest question seen whole in this window, a ship's name in it (90 letters)
        Assert.All(new[] { 148, 150 }, id => Assert.InRange(On(c, s => s.FeeQuestion(Book.Find(id)!)).Length, 1, 90));
        Assert.Contains("A step towards your own colony", On(c, s => s.FeeQuestion(Book.Find(148)!)));
        Assert.Contains("1 Cornerstone", On(c, s => s.FeeQuestion(Book.Find(150)!)));
    }

    /// <summary>A bot is not asked and never hands over such a sum; its talk goes on.</summary>
    [ClientInstallFact]
    public async Task A_bot_never_pays_a_large_sum()
    {
        using Captain c = await JoinAsync("questpricebot");
        NpcDefinition manager = Person(SilkRoute);
        Take(c, SilkRoute);
        await BesideAsync(c, manager);
        Purse(c, 250_000);
        var bot = (BotContext)Activator.CreateInstance(typeof(BotContext), BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
            ["payer", c.Client, new Random(1), (Action<string>)output.WriteLine, Atlas(), null], null)!;
        var reflex = new SocialReflex();
        On(c, s => s.IsBot = true);
        try
        {
            for (int i = 0; i < 2; i++)
            {
                int pages = c.Pages;
                c.Client.Interact(manager.Id);
                Assert.True(await c.Client.PumpUntilAsync(() => { reflex.Tick(bot); return c.Pages > pages; }, Wait), "no talk");
                await c.Client.PumpUntilAsync(() => { reflex.Tick(bot); return false; }, TimeSpan.FromMilliseconds(500));
            }
            Assert.Equal((0, true, 250_000L), (c.Asked.Count, Open(c, SilkRoute), Silver(c)));
        }
        finally { On(c, s => s.IsBot = false); }
    }

    private static WorldAtlas Atlas() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath)));

    /// <summary>The question comes in a talk with the person a task returns to. A task that ends elsewhere, or in a conversation of
    /// its own, would ask at the wrong moment or lose what follows its answer: none of these takes such a sum.</summary>
    [ClientInstallFact]
    public void Every_task_that_takes_a_large_sum_is_handed_in_by_a_plain_talk()
    {
        List<QuestDefinition> dear = Book.Quests.Where(q => q.Fee >= ClientSession.AskSilverFrom).ToList();
        output.WriteLine(string.Join(", ", dear.Select(q => $"{q.Id}: {q.Fee:N0}")));
        Assert.Contains(dear, q => q.Id == SilkRoute);
        Assert.DoesNotContain(dear, q => q.Id == Drawing);
        Assert.All(dear, q => Assert.True(q.ReturnTo != 0 && !q.OnTheSpot && q.DoneTalk.Count == 0 && q.MoveRequired == 0
            && q.Kind is QuestKind.Earn or QuestKind.Bring && Context.Data.Npcs.ContainsKey(q.ReturnTo), $"{q.Id} {q.Name} ({q.Kind})"));
    }

    [ClientInstallFact]
    public async Task The_auction_house_asks_about_a_large_total_once()
    {
        const string item = "NEW_004", seller = "questpricelot";
        using Captain c = await JoinAsync("questpricebuy");
        Systems070Directory house = Systems070Directory.Of(Context);
        AuctionLot lot = On(c, _ => house.List(seller, item, Context.Data.PhotoOf(item), 9, 30_000, 24, listedAt: GameClock.UnixSeconds, save: false));
        try
        {
            int row = On(c, s =>
            {
                s.AuctionCommand("AskPostSellOpen", []);
                s.AuctionCommand("AskPostSellSearch", ["0", Context.Data.NameOf(item).Split(' ')[0]]);
                var rows = (Dictionary<int, int>)typeof(ClientSession).GetField("_auctionResults", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(s)!;
                return rows.First(p => p.Value == lot.Id).Key;
            });
            Purse(c, 1_000_000);
            int Held() => On(c, s => s.OwnedAnywhereOf(item));
            int had = Held();
            void Buy(int amount) => c.Client.Command($"AskPostSellBuy {row} {amount}");

            Buy(3); // 90,000: as ever
            Assert.True(await c.Client.PumpUntilAsync(() => c.Heard.Any(t => t.StartsWith("You buy 3", StringComparison.Ordinal)), Wait), "not bought");
            Assert.Equal((0, 910_000L, had + 3, 6), (c.Asked.Count, Silver(c), Held(), lot.Amount));

            await AskAsync(c, () => Buy(4));
            Assert.Contains("120,000 silver coins in all. Do you pay?", c.Asked[0].Text);
            c.Client.Command(c.Asked[0].No);
            await Pump(c, 400);
            Assert.Equal((910_000L, had + 3, 6), (Silver(c), Held(), lot.Amount));

            // dearer since he was asked: nothing is bought
            await AskAsync(c, () => Buy(4));
            On(c, _ => lot.Price = 40_000);
            c.Client.Command(c.Asked[1].Yes);
            Assert.True(await c.Client.PumpUntilAsync(() => c.Heard.Contains("That lot has changed: look at it again."), Wait), "no word about the change");
            Assert.Equal((910_000L, had + 3, 6), (Silver(c), Held(), lot.Amount));
            On(c, _ => lot.Price = 30_000);

            await AskAsync(c, () => Buy(4));
            c.Client.Command(c.Asked[2].Yes);
            c.Client.Command(c.Asked[2].Yes);
            Assert.True(await c.Client.PumpUntilAsync(() => c.Heard.Any(t => t.StartsWith("You buy 4", StringComparison.Ordinal)), Wait), "not bought after the yes");
            await Pump(c, 400);
            Assert.Equal((3, 790_000L, had + 7, 2), (c.Asked.Count, Silver(c), Held(), lot.Amount));

            // the window closed, or the lot gone: a late yes buys nothing
            On(c, _ => lot.Price = 60_000);
            await AskAsync(c, () => Buy(2));
            c.Client.Command("AskPostSellClose");
            c.Client.Command(c.Asked[3].Yes);
            Assert.True(await c.Client.PumpUntilAsync(() => c.Heard.Any(t => t.StartsWith("You have left the auction house", StringComparison.Ordinal)), Wait), "no word");
            Assert.Equal((790_000L, had + 7, 2), (Silver(c), Held(), lot.Amount));
        }
        finally
        {
            lock (Context.World.Sync) foreach (AuctionLot left in house.Lots.Where(l => l.Seller == seller).ToList()) house.Remove(left);
        }
    }
}
