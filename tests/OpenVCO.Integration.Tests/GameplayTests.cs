using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>Milestone 6 part 2: quests, loot, gathering and crafting, skill tutors and the port market, played headlessly.</summary>
[Collection("server")]
public sealed class GameplayTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const string ImpureMineral = "IDName00004591";
    private const string PigIron = "IDName00003823";
    private const string InferiorPickaxe = "IDName00003397";

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public GameplayTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1",
            ListPort = _fixture.Server!.ListPort,
            GamePort = 0,
            Account = account,
            Password = "secret",
        });
        var messages = new List<string>();
        client.SystemMessageReceived += message => { lock (messages) messages.Add(message.Text); };
        await client.JoinAsync(account[..1].ToUpperInvariant() + account[1..]);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        _messages[client] = messages;
        return client;
    }

    private readonly Dictionary<GameClient, List<string>> _messages = new();

    private bool Heard(GameClient client, string fragment)
    {
        List<string> list = _messages[client];
        lock (list) return list.Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task GoAsync(GameClient client, int scene)
    {
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
    }

    private static async Task TeleportAsync(GameClient client, float x, float z)
    {
        client.Say(FormattableString.Invariant($"/tp {x} {z}"));
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(400));
    }

    private static async Task<NpcDialogueMessage> TalkAsync(GameClient client, int npc, int option = -1)
    {
        NpcDialogueMessage? dialogue = null;
        void Opened(NpcDialogueMessage message)
        {
            if (message.ObjectId == npc) dialogue = message;
        }
        client.DialogueOpened += Opened;
        try
        {
            if (option < 0) client.Interact(npc);
            else client.ChooseOption(npc, option);
            Assert.True(await client.PumpUntilAsync(() => dialogue != null, Wait), $"NPC {npc} did not answer (option {option})");
            return dialogue!;
        }
        finally
        {
            client.DialogueOpened -= Opened;
        }
    }

    private static int Carried(GameClient client, string item)
        => new[] { ViewId.BagItems, ViewId.BagEquip, ViewId.BagArticle, ViewId.Cargo }.Select(client.World.View).Where(v => v != null)
            .SelectMany(v => v!.Items.Values).Where(i => i.TryGetValue("Name", out object? n) && Equals(n, item))
            .Sum(i => i.TryGetValue("Amount", out object? a) ? Convert.ToInt32(a) : 1);

    private static bool QuestListed(GameClient client, string table, int id)
        => client.World.Table(table)?.Rows.Any(row => Convert.ToInt32(row[0]) == id) == true;

    [ClientInstallFact]
    public async Task New_captain_completes_the_first_Athens_newbie_quest_and_the_novice_line_opens()
    {
        using GameClient client = await JoinAsync("itnovice");
        int start = client.World.Self.Int("Money");

        // The Docker on the Athens dock offers "Report to the Ares Warrior Alliance".
        await GoAsync(client, 1024002);
        await TalkAsync(client, 120);
        NpcDialogueMessage quests = await TalkAsync(client, 120, (int)DialogueAction.Quests);
        DialogueLine offer = quests.Entries.Single(e => e.Text == "Report to the Ares Warrior Alliance");
        NpcDialogueMessage details = await TalkAsync(client, 120, offer.Number);
        Assert.False(QuestListed(client, "Task_Accepted", 44), "a pick only shows the task; Accept takes it");
        await TalkAsync(client, 120, details.Entries.Single(e => e.Text == "Accept").Number);
        Assert.True(await client.PumpUntilAsync(() => QuestListed(client, "Task_Accepted", 44), Wait), "quest 44 not in the journal");

        // Report to the alliance master in the city.
        await GoAsync(client, 1024001);
        await TalkAsync(client, 110);
        Assert.True(await client.PumpUntilAsync(() => QuestListed(client, "Task_Completed", 44), Wait), "quest 44 not completed");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("Money") >= start + 50, Wait), "no silver reward");
        Assert.True(Heard(client, "Task completed"), "no completion message");

        // Langer's novice line (client task 1000) is open now, and its first step leads to the Trader.
        int langer = _fixture.Server!.Context.Data.Npcs.Values.Single(n => n.Scene == 1024002 && n.Name == "Langer").Id;
        await GoAsync(client, 1024002);
        await TalkAsync(client, langer);
        NpcDialogueMessage line = await TalkAsync(client, langer, (int)DialogueAction.Quests);
        DialogueLine novice = line.Entries.Single(e => e.Text.StartsWith("Novice Task", StringComparison.Ordinal));
        NpcDialogueMessage noviceDetails = await TalkAsync(client, langer, novice.Number);
        NpcDialogueMessage briefing = await TalkAsync(client, langer, noviceDetails.Entries.Single(e => e.Text == "Accept").Number);
        _output.WriteLine("Langer: " + string.Join(" | ", briefing.Entries.Select(e => e.Text)));
        Assert.True(await client.PumpUntilAsync(() => QuestListed(client, "Task_Accepted", 1000), Wait));
        await GoAsync(client, 1024001);
        await TalkAsync(client, 107);
        Assert.True(await client.PumpUntilAsync(() => QuestListed(client, "Task_Completed", 1000) && QuestListed(client, "Task_Accepted", 1001), Wait), "Trader step did not chain on");
    }

    [ClientInstallFact]
    public async Task The_profession_mentor_lists_ten_tasks_a_page_and_a_task_shows_its_goal_gate_and_reward_before_it_is_taken()
    {
        using GameClient client = await JoinAsync("itboard");
        QuestBook book = QuestBook.For(_fixture.Server!.Context.Settings);
        NpcDefinition? mentor = _fixture.Server.Context.Data.Npcs.Values.FirstOrDefault(n => n.Scene == 1024001 && n.Name.Contains("Profession Mentor", StringComparison.Ordinal));
        if (mentor == null) return;   // beta 1.21 data has no mentor board

        // Board audit: no step offered in the book pays out for a bare "report back" to its own giver, and none is the old
        // flat placeholder (10,000 silver / 400,000 EXP with no level gate).
        Assert.DoesNotContain(book.Quests, q => q.Giver == mentor.Id && q.Kind == QuestKind.Talk && q.Target == q.Giver && q.Prerequisites.Count == 0 && q.Next == 0 && q.Source.Contains("giver [server]", StringComparison.Ordinal));
        Assert.DoesNotContain(book.Quests, q => q.Giver == mentor.Id && q.Gold == 10_000 && q.Experience == 400_000 && q.MinLevel == 0 && q.RewardItems.Count == 0 && q.Source.Contains("rewards [low]", StringComparison.Ordinal));

        await GoAsync(client, 1024001);
        await TalkAsync(client, mentor.Id);
        NpcDialogueMessage list = await TalkAsync(client, mentor.Id, (int)DialogueAction.Quests);
        _output.WriteLine(string.Join(" | ", list.Entries.Select(e => $"{e.Number}:{e.Text}")));
        var tasks = list.Entries.Where(e => e.Type == DialogueEntry.Option && e.Number >= VoyageCentury.Core.Sessions.ClientSession.FirstQuestOption && e.Number < VoyageCentury.Core.Sessions.ClientSession.FirstAcceptOption).ToList();
        Assert.InRange(tasks.Count, 1, 10);
        if (list.Entries.Any(e => e.Text.StartsWith("More tasks", StringComparison.Ordinal)))
        {
            DialogueLine more = list.Entries.First(e => e.Text.StartsWith("More tasks", StringComparison.Ordinal));
            NpcDialogueMessage page2 = await TalkAsync(client, mentor.Id, more.Number);
            Assert.Contains(page2.Entries, e => e.Text.Contains("page 2", StringComparison.Ordinal) || e.Text.Contains("page 1", StringComparison.Ordinal));
            Assert.DoesNotContain(page2.Entries, e => tasks.Any(t => t.Number == e.Number));
        }

        DialogueLine pick = tasks[0];
        NpcDialogueMessage details = await TalkAsync(client, mentor.Id, pick.Number);
        string text = details.Entries.First(e => e.Type == DialogueEntry.Text).Text;
        _output.WriteLine(text);
        Assert.Contains("Task: ", text);
        Assert.Contains(details.Entries, e => e.Text == "Accept");
        Assert.Contains(details.Entries, e => e.Text == "Decline");
        QuestDefinition quest = book.Quests[pick.Number - VoyageCentury.Core.Sessions.ClientSession.FirstQuestOption];
        Assert.False(QuestListed(client, "Task_Accepted", quest.Id), "picking a task must not take it");
        await TalkAsync(client, mentor.Id, details.Entries.Single(e => e.Text == "Accept").Number);
        Assert.True(await client.PumpUntilAsync(() => QuestListed(client, "Task_Accepted", quest.Id), Wait), "Accept did not take the task");
    }

    [ClientInstallFact]
    public async Task Walk_in_exits_on_land_are_marked_with_the_gate_object()
    {
        using GameClient client = await JoinAsync("itgates");
        SceneLinkData links = SceneLinks.Load(_fixture.Server!.Context.Settings);
        await GoAsync(client, 1024002);
        List<SceneLink> walkIns = links.InScene(1024002).Where(l => !l.HasObject && !l.Sail && l.Radius > 0f && l.TargetScene > 0).ToList();
        Assert.NotEmpty(walkIns);
        Assert.True(await client.PumpUntilAsync(() => walkIns.All(l => client.World.Find(l.Id) is { } gate && gate.Model == links.GateModel), Wait),
            "Athens Port exits not marked: " + string.Join(", ", walkIns.Select(l => $"{l.Id} {l.Name}: {client.World.Find(l.Id)}")));
        Entity gate = client.World.Find(walkIns[0].Id)!;
        Assert.Equal(5, gate.Int("SelectState"));   // the door cursor
    }

    private const int SpoilsView = 25;

    /// <summary>Kills Athens dock crabs until <paramref name="done"/> holds (or 90 s pass); returns the kills.</summary>
    private static async Task<int> KillCrabsUntilAsync(GameClient client, Func<bool> done)
    {
        int kills = 0;
        DateTime deadline = GameClock.UtcNow.AddSeconds(90);
        while (GameClock.UtcNow < deadline && !done())
        {
            // A killed crab stays a while as a corpse (Dead = 1, research gaps3_respawn) before it is removed.
            bool Gone(int id) => client.World.Find(id) is not { } e || e.Int("Dead") != 0;
            Entity? crab = client.World.Monsters.Where(m => m.Name == "Crab" && m.Int("Dead") == 0).OrderBy(m => m.Id).FirstOrDefault();
            if (crab == null)
            {
                await client.PumpUntilAsync(() => client.World.Monsters.Any(m => m.Name == "Crab" && m.Int("Dead") == 0), TimeSpan.FromSeconds(5));
                continue;
            }
            await TeleportAsync(client, crab.X + 1f, crab.Z);
            for (int swing = 0; swing < 20 && !Gone(crab.Id); swing++)
            {
                client.Attack(crab.Id);
                await client.PumpUntilAsync(() => Gone(crab.Id), TimeSpan.FromMilliseconds(800));
            }
            if (Gone(crab.Id)) kills++;
            await client.PumpUntilAsync(done, TimeSpan.FromMilliseconds(300));
        }
        return kills;
    }

    private static bool SpoilsShown(GameClient client) => client.World.View(SpoilsView) is { } view && view.Items.Count > 0;

    private async Task<(GameClient Client, HashSet<string> Loot)> CrabHunterAsync(string account)
    {
        GameClient client = await JoinAsync(account);
        client.Say("/exp SKILL_HAND 3000000");
        await GoAsync(client, 1024002);
        GameplayData gameplay = GameplayData.For(_fixture.Server!.Settings);
        var crabs = _fixture.Server.Context.Data.Monsters.Values.Where(m => m.Scene == 1024002 && m.Name == "Crab").ToList();
        Assert.NotEmpty(crabs);
        HashSet<string> loot = gameplay.LootFor(crabs[0]).Select(d => d.Item).ToHashSet();
        Assert.NotEmpty(loot);
        return (client, loot);
    }

    [ClientInstallFact]
    public async Task Killing_crabs_opens_the_spoils_window_and_each_click_takes_one_item_into_the_bag()
    {
        (GameClient client, HashSet<string> loot) = await CrabHunterAsync("itlooter");
        using GameClient _ = client;
        var before = loot.ToDictionary(item => item, item => Carried(client, item));
        int kills = await KillCrabsUntilAsync(client, () => SpoilsShown(client));
        Assert.True(kills > 0, "no crab killed");
        Assert.True(SpoilsShown(client), $"no spoils window (item view {SpoilsView}) after {kills} kill(s)");

        // dlgCollect: the spoils wait in view 25, nothing is in the bag yet
        var spoils = client.World.View(SpoilsView)!.Items.ToDictionary(pair => pair.Key, pair => (string)pair.Value["Name"]);
        _output.WriteLine($"{kills} kill(s), spoils: {string.Join(", ", spoils.Select(s => $"{s.Key}={s.Value}"))}");
        Assert.All(spoils.Values, item => Assert.Contains(item, loot));
        Assert.All(loot, item => Assert.Equal(before[item], Carried(client, item)));
        // No gain notice for the crab's loot yet (the bag counts above say the same). Other notices may come: a land kill can
        // put a treasure map piece straight into the bag (ClientSession.Treasure, 2008 treasure guide).
        lock (_messages[client]) _output.WriteLine("messages: " + string.Join(" | ", _messages[client]));
        Assert.All(loot, item => Assert.False(Heard(client, $"[{_fixture.Server!.Context.Data.Strings.GetValueOrDefault(item, item)}]"), $"loot ({item}) went into the bag without the window"));

        // a click on a cell ("Select 25 0 <slot>", UILogic_Main dlgCollect) takes that item; the last one closes the window
        foreach ((int slot, string item) in spoils)
        {
            int had = Carried(client, item);
            client.ClickItem(SpoilsView, slot);
            Assert.True(await client.PumpUntilAsync(() => Carried(client, item) > had, Wait), $"slot {slot} ({item}) not taken");
        }
        Assert.True(await client.PumpUntilAsync(() => client.World.View(SpoilsView) == null, Wait), "the spoils view stayed after the last item");
        Assert.True(Heard(client, "You receive"), "no loot message");
    }

    [ClientInstallFact]
    public async Task Spoils_go_with_the_corpse_and_are_left_behind_on_a_scene_change()
    {
        (GameClient client, HashSet<string> loot) = await CrabHunterAsync("itleaver");
        using GameClient _ = client;
        var crabs = _fixture.Server!.Context.Data.Monsters.Values.Where(m => m.Scene == 1024002 && m.Name == "Crab").ToList();
        var corpse = crabs.ToDictionary(m => m.Id, m => m.CorpseSeconds);
        try
        {
            // the corpse goes after 2 s: its spoils go with it
            foreach (var crab in crabs) crab.CorpseSeconds = 2;
            var before = loot.ToDictionary(item => item, item => Carried(client, item));
            Assert.True(await KillCrabsUntilAsync(client, () => SpoilsShown(client)) > 0, "no crab killed");
            Assert.True(SpoilsShown(client), "no spoils window");
            Assert.True(await client.PumpUntilAsync(() => client.World.View(SpoilsView) == null, TimeSpan.FromSeconds(8)), "the spoils outlived the corpse");
            Assert.All(loot, item => Assert.Equal(before[item], Carried(client, item)));
        }
        finally
        {
            foreach (var crab in crabs) crab.CorpseSeconds = corpse[crab.Id];
        }

        // leaving the scene leaves them behind
        Assert.True(await KillCrabsUntilAsync(client, () => SpoilsShown(client)) > 0, "no crab killed");
        Assert.True(SpoilsShown(client), "no spoils window");
        await GoAsync(client, 1024001);
        Assert.True(await client.PumpUntilAsync(() => client.World.View(SpoilsView) == null, Wait), "the spoils followed the player");
    }

    [ClientInstallFact]
    public async Task Playerbots_still_get_their_spoils_straight_into_the_bag()
    {
        using var client = new GameClient(new GameClientOptions
        {
            Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, GamePort = 0, Account = "ovbotlooter", Password = "secret",
        });
        var messages = new List<string>();
        client.SystemMessageReceived += message => { lock (messages) messages.Add(message.Text); };
        await client.JoinAsync();
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        _messages[client] = messages;
        client.Say("/exp SKILL_HAND 3000000");
        await GoAsync(client, 1024002);
        HashSet<string> loot = GameplayData.For(_fixture.Server.Settings)
            .LootFor(_fixture.Server.Context.Data.Monsters.Values.First(m => m.Scene == 1024002 && m.Name == "Crab")).Select(d => d.Item).ToHashSet();
        var before = loot.ToDictionary(item => item, item => Carried(client, item));
        bool Looted() => loot.Any(item => Carried(client, item) > before[item]);
        int kills = await KillCrabsUntilAsync(client, Looted);
        Assert.True(kills > 0, "no crab killed");
        Assert.True(Looted(), $"no loot after {kills} kill(s)");
        Assert.Null(client.World.View(SpoilsView));
        Assert.True(Heard(client, "You receive"), "no loot message");
    }

    [Client070InstallFact]
    public async Task Tutor_lessons_send_one_upgrade_sound_per_success_and_none_on_refusal()
    {
        using GameClient client = await JoinAsync("itswordlesson");
        client.Say("/money 100000");
        await GoAsync(client, 1024001);
        var tutor = _fixture.Server!.Context.Data.Npcs[100];
        await TeleportAsync(client, tutor.X + 2f, tutor.Z);
        await TalkAsync(client, tutor.Id);
        client.ChooseOption(tutor.Id, (int)DialogueAction.SkillTutor);
        var upgrades = new System.Collections.Concurrent.ConcurrentQueue<string>();
        client.SystemMessageReceived += m => { if (m.Kind == SystemMessageKind.Upgrade) upgrades.Enqueue(m.Text); };
        client.Command("Skill 1 SKILL_AXE");
        Assert.True(await client.PumpUntilAsync(() => upgrades.Count >= 1, Wait));
        Assert.Contains("Axe", Assert.Single(upgrades));
        // New characters already know Sword-playing but have yet to learn Stab.
        client.Command("Skill 3 US_SWORD1");
        Assert.True(await client.PumpUntilAsync(() => upgrades.Count >= 2, Wait));
        client.Command("Skill 1 SKILL_AXE");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "cannot learn that skill"), Wait));
        Assert.Equal(2, upgrades.Count);
        Assert.Contains("Stab", upgrades.Last());
    }

    [ClientInstallFact]
    public async Task Captain_learns_mining_at_the_tutor_mines_ore_and_smelts_pig_iron()
    {
        using GameClient client = await JoinAsync("itminer");
        client.Say("/money 100000");
        await GoAsync(client, 1024001);
        var tutor = _fixture.Server!.Context.Data.Npcs[100];
        await TeleportAsync(client, tutor.X + 2f, tutor.Z);
        await TalkAsync(client, tutor.Id);
        client.ChooseOption(tutor.Id, (int)DialogueAction.SkillTutor);
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
        int before = client.World.Self.Int("Money");
        client.Command("Skill 1 SKILL_MINING");
        Assert.True(await client.PumpUntilAsync(() => Carried(client, InferiorPickaxe) > 0 && client.World.Self.Int("Money") < before, Wait),
            "learning Mining gave no tool or cost nothing");
        _output.WriteLine($"Mining learned for {before - client.World.Self.Int("Money")} silver");

        // The pickaxe is gear: it arrives in the equipment tab and is worn in the weapon hand (right-click) before it works.
        int pick = client.World.View(ViewId.BagEquip)!.Items.First(p => p.Value.TryGetValue("Name", out object? n) && Equals(n, InferiorPickaxe)).Key;
        client.UseItem(ViewId.BagEquip, pick);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("ActionSet") == 3, Wait), "the pickaxe was not worn");

        // Level 10: the best chance, still only level-1 ore.
        client.Say("/exp SKILL_MINING 60000");
        ResourceNode node = GameplayData.For(_fixture.Server.Settings).Nodes.First(n => n.Scene == 1024999 && n.Skill == "SKILL_MINING");
        await GoAsync(client, 1024999);
        await TeleportAsync(client, node.X + 2f, node.Z);
        // one search per gathering interval (12 s for ore, docs/gathering-070.md): an early search is refused
        int interval = GameplayData.For(_fixture.Server.Settings).Gathering.Interval("SKILL_MINING");
        // A search may find nothing: eight searches gave fewer than three now and then. The loop ends with the third find.
        DateTime deadline = GameClock.UtcNow.AddMilliseconds(interval * 30);
        while (Carried(client, ImpureMineral) < 3 && GameClock.UtcNow < deadline)
        {
            client.Command("Search");
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(interval + 300));
            if (client.World.Self.Int("SP") < 5) client.Say("/heal");
        }
        _output.WriteLine($"{Carried(client, ImpureMineral)} impure mineral gathered");
        Assert.True(Carried(client, ImpureMineral) >= 3, "not enough ore gathered");

        client.Command("MakingItem " + PigIron);
        Assert.True(await client.PumpUntilAsync(() => Carried(client, PigIron) > 0, TimeSpan.FromSeconds(15)), "no pig iron made");
        Assert.True(Carried(client, ImpureMineral) < 3 || Carried(client, PigIron) > 0);
    }

    [ClientInstallFact]
    public async Task Goods_bought_in_Athens_sell_at_a_profit_in_a_distant_port()
    {
        var server = _fixture.Server!;
        GameplayData gameplay = GameplayData.For(server.Settings);
        MarketPort athens = gameplay.Ports.Single(p => p.Place == "Athens");
        string good = athens.Produces.Keys.First();
        // The farthest port on the same world map whose trader does not deal in the good.
        var trader = server.Context.Data.Npcs.Values.Where(n => n.Shop?.ContainsKey(ViewId.TradeGoods) == true).ToList();
        MarketPort far = gameplay.Ports.Where(p => p.Map == athens.Map && !p.Produces.ContainsKey(good) && trader.Any(t => p.Groups.Contains(t.Scene / 1000)))
            .OrderByDescending(p => (p.X - athens.X) * (p.X - athens.X) + (p.Z - athens.Z) * (p.Z - athens.Z)).First();
        var farTrader = trader.First(t => far.Groups.Contains(t.Scene / 1000));

        using GameClient client = await JoinAsync("ittrader");
        client.Say("/money 50000");
        await GoAsync(client, 1024001);
        await TalkAsync(client, 107);
        await TalkAsync(client, 107, (int)DialogueAction.Trade);
        Assert.True(await client.PumpUntilAsync(() => client.World.View(ViewId.TradeGoods)?.Items.Count > 0, Wait), "no trade goods shelf");
        int slot = client.World.View(ViewId.TradeGoods)!.Items.First(pair => Equals(pair.Value["Name"], good)).Key;
        int money = client.World.Self.Int("Money");
        client.Command($"Buy {ViewId.TradeGoods} {slot} 10");
        Assert.True(await client.PumpUntilAsync(() => Carried(client, good) >= 10, Wait), "goods not bought");
        int spent = money - client.World.Self.Int("Money");
        client.ChooseOption(107, DialogueAction.Bye);

        await GoAsync(client, farTrader.Scene);
        await TalkAsync(client, farTrader.Id);
        await TalkAsync(client, farTrader.Id, (int)DialogueAction.Trade);
        await client.PumpUntilAsync(() => client.World.View(ViewId.TradeGoods) != null, Wait);
        int cargo = client.World.View(ViewId.Cargo)!.Items.First(pair => Equals(pair.Value["Name"], good)).Key;
        money = client.World.Self.Int("Money");
        client.Command($"Sell {ViewId.TradeGoods} {ViewId.Cargo} {cargo} 10");
        Assert.True(await client.PumpUntilAsync(() => Carried(client, good) == 0, Wait), "goods not sold");
        int earned = client.World.Self.Int("Money") - money;
        _output.WriteLine($"{good}: bought 10 in Athens for {spent}, sold in {far.Place} for {earned} ({100 * (earned - spent) / Math.Max(1, spent)}% profit)");
        Assert.True(earned > spent, $"no profit: bought for {spent}, sold for {earned}");
    }

    [ClientInstallFact]
    public async Task Prologue_runs_from_the_practice_deck_to_the_letter_for_Langer_in_Athens()
    {
        using GameClient client = await JoinAsync("itprologue");
        var npcs = _fixture.Server!.Context.Data.Npcs.Values;
        int captain = npcs.Single(n => n.Scene == 1900002 && n.Name == "Mystic Captain").Id;
        int crew = npcs.Single(n => n.Scene == 1900002 && n.Name != "Mystic Captain" && n.Model == npcs.First(m => m.Id == 120).Model).Id;
        int boss = npcs.Single(n => n.Scene == 1900002 && n.Shop != null).Id;
        int langer = npcs.Single(n => n.Scene == 1024002 && n.Name == "Langer").Id;

        client.Say("/prologue");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1900002 && QuestListed(client, "Task_Accepted", 24100), Wait), "prologue did not start");
        // Captain -> crew -> crew -> captain -> shipyard boss -> boss -> captain: each talk completes a step and starts the next.
        foreach ((int npc, int done) in new[] { (captain, 24100), (crew, 1101), (crew, 1104), (captain, 1105), (boss, 1107), (boss, 1108), (captain, 1109) })
        {
            await TalkAsync(client, npc);
            Assert.True(await client.PumpUntilAsync(() => QuestListed(client, "Task_Completed", done), Wait), $"step {done} not completed by talking to {npc}");
        }
        // The last step hands over the captain's letter and sails to Athens.
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024002 && QuestListed(client, "Task_Accepted", 24101), Wait), "no voyage to Athens");
        Assert.True(Carried(client, "IDName00004511") == 1, "no letter in the bag");
        await TalkAsync(client, langer);
        Assert.True(await client.PumpUntilAsync(() => QuestListed(client, "Task_Completed", 24101) && QuestListed(client, "Task_Accepted", 1000), Wait), "letter not delivered");
        Assert.Equal(0, Carried(client, "IDName00004511"));
    }

    [ClientInstallFact]
    public void Gameplay_content_is_loaded_with_sources()
    {
        var server = _fixture.Server!;
        GameplayData gameplay = GameplayData.For(server.Settings);
        QuestBook quests = QuestBook.For(server.Settings);
        RecipeBook recipes = RecipeBook.For(server.Settings);
        Assert.True(quests.Quests.Count > 300, $"{quests.Quests.Count} quests");
        Assert.True(recipes.All.Count > 200, $"{recipes.All.Count} recipes");
        Assert.True(gameplay.Nodes.Count > 20, $"{gameplay.Nodes.Count} gathering nodes");
        Assert.True(gameplay.Ports.Count > 30, $"{gameplay.Ports.Count} market ports");
        Assert.True(gameplay.LootTables.Count > 10, $"{gameplay.LootTables.Count} loot tables");
        // Every generated quest names a giver or target the server has, and every Bring/reward item has goods data.
        var data = server.Context.Data;
        var broken = quests.Quests.Where(q => q.Source.Length > 0)
            .Where(q => (q.Giver != 0 && !data.Npcs.ContainsKey(q.Giver)) || (q.Target != 0 && !data.Npcs.ContainsKey(q.Target))
                        || (q.Kind == QuestKind.Bring && data.PhotoOf(q.Item) == 0 && data.PriceOf(q.Item) == 10)
                        || (q.Kind == QuestKind.Visit && !data.Scenes.Exists(q.Scene)))
            .Select(q => $"{q.Id} {q.Name}").ToList();
        Assert.True(broken.Count == 0, "quests with unknown NPCs, items or scenes: " + string.Join(", ", broken.Take(20)));
        var missing = recipes.All.Where(r => r.Source.Length > 0).SelectMany(r => r.Ingredients.Select(i => i.Name).Append(r.Name)).Distinct().Where(n => !data.Items.Goods.ContainsKey(n)).ToList();
        Assert.True(missing.Count == 0, "recipe items without goods data: " + string.Join(", ", missing.Take(20)));
    }
}
