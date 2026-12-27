using System.Text;
using System.Text.Json;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Data.Codex;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>The pages of the new conversation window (ClientSession.TalkPage, docs/design/conversation-window.md): first page, tasks,
/// offer, accept, the reward the player chooses and what happens to messages that are late, repeated or made up.</summary>
[Collection("server")]
public sealed class TalkPageTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private World World => fixture.Server!.Context.World;
    private QuestBook Book => QuestBook.For(fixture.Server!.Settings);

    private sealed class Player : IDisposable
    {
        public required GameClient Client { get; init; }
        public ClientSession Session { get; set; } = null!;
        /// <summary>What arrived, in order: pages and dialogue messages.</summary>
        public List<(JsonElement Page, NpcDialogueMessage? Message)> Seen { get; } = [];
        public List<string> Heard { get; } = [];
        private readonly StringBuilder _piece = new();

        public void OnScript(string text)
        {
            ScriptCommand command = ScriptCommand.Parse(text);
            if (command.Verb != "NpcPage") return;
            if (command.Words[1] == "0") _piece.Clear();
            _piece.Append(command.Words[3]);
            if (_piece.Length == int.Parse(command.Words[2]))
                Seen.Add((JsonSerializer.Deserialize<JsonElement>(Convert.FromBase64String(_piece.ToString())), null));
        }

        public void Dispose() => Client.Dispose();
    }

    private async Task<Player> JoinAsync(string account, bool pages = true)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        var player = new Player { Client = client };
        client.ScriptReceived += m => player.OnScript(m.Text);
        client.DialogueOpened += m => player.Seen.Add((default, m));
        client.SystemMessageReceived += m => player.Heard.Add(m.Text);
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        lock (World.Sync) player.Session = World.Sessions.Last(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
        if (pages)
        {
            client.Command("Talk window new");
            Assert.True(await client.PumpUntilAsync(() => player.Session.TalkPages, Wait), "the server did not take the new window");
        }
        return player;
    }

    /// <summary>Does something and returns the page and message that follow it.</summary>
    private static async Task<(JsonElement Page, NpcDialogueMessage Message)> Next(Player p, Action act)
    {
        p.Seen.Clear();
        act();
        Assert.True(await p.Client.PumpUntilAsync(() => p.Seen.Any(s => s.Message != null), Wait), "no page");
        int at = p.Seen.FindIndex(s => s.Message != null);
        Assert.True(at > 0 && p.Seen[at - 1].Message == null, "a message without its page");
        Assert.Equal(p.Seen[at].Message!.ObjectId, p.Seen[at - 1].Page.GetProperty("Npc").GetInt32());
        return (p.Seen[at - 1].Page, p.Seen[at].Message!);
    }

    private async Task Beside(Player p, NpcDefinition npc)
    {
        p.Client.Say("/go " + npc.Scene);
        Assert.True(await p.Client.PumpUntilAsync(() => p.Client.World.SceneId == npc.Scene && p.Client.World.Self.MoveCount > 0, Wait), "scene " + npc.Scene);
        p.Client.Say(FormattableString.Invariant($"/tp {npc.X + 1f} {npc.Z}"));
        Assert.True(await p.Client.PumpUntilAsync(() => { lock (World.Sync) return p.Session.InTalkReach(npc.X, npc.Z); }, Wait), "not beside " + npc.Id);
    }

    private void Click(Player p, NpcDefinition npc)
    {
        lock (World.Sync)
        {
            p.Session.OnNpcTalked(npc.Id);
            p.Session.Talk(npc);
        }
    }

    private static string Kind(JsonElement page) => page.GetProperty("Kind").GetString()!;

    [ClientInstallFact]
    public async Task Tasks_are_offered_accepted_and_looked_up_page_by_page()
    {
        using Player p = await JoinAsync("ittalkpages");
        NpcDefinition npc = null!;
        lock (World.Sync)
            npc = fixture.Server!.Context.Data.Npcs.Values.Where(n => n.Scene == 1024001 && n.Shop == null && p.Session.OffersOf(n.Id).Any())
                .OrderBy(n => n.Id).First();
        await Beside(p, npc);
        var (page, message) = await Next(p, () => Click(p, npc));
        Assert.Equal(("talk", 0), (Kind(page), page.GetProperty("Back").GetInt32()));
        JsonElement tasks = page.GetProperty("Answers").EnumerateArray().Single(a => a.GetProperty("Number").GetInt32() == ClientSession.QuestsOption);
        Assert.Equal("new", tasks.GetProperty("Mark").GetString());

        (page, message) = await Next(p, () => p.Client.ChooseOption(npc.Id, DialogueAction.Quests));
        Assert.Equal("tasks", Kind(page));
        int option = message.Entries.First(e => e.Number >= ClientSession.FirstQuestOption && e.Number < ClientSession.FirstAcceptOption).Number;
        QuestDefinition quest = Book.Quests[option - ClientSession.FirstQuestOption];
        Assert.InRange(message.Entries.Count(e => e.Number >= ClientSession.FirstQuestOption && e.Number < ClientSession.FirstAcceptOption), 1, ClientSession.TalkTasksPerPage);

        (page, message) = await Next(p, () => p.Client.ChooseOption(npc.Id, (DialogueAction)option));
        Assert.Equal(("offer", ClientSession.QuestsOption), (Kind(page), page.GetProperty("Back").GetInt32()));
        Assert.Equal(quest.Id, page.GetProperty("Quest").GetProperty("Id").GetInt32());
        Assert.True(page.GetProperty("Quest").GetProperty("Objective").GetString()!.Length > 0);
        int accept = message.Entries.Single(e => e.Number >= ClientSession.FirstAcceptOption).Number;

        (page, message) = await Next(p, () => p.Client.ChooseOption(npc.Id, (DialogueAction)accept));
        Assert.Equal("accepted", Kind(page));
        lock (World.Sync) Assert.Contains(p.Session.Character.Quests, q => q.Id == quest.Id);

        (page, _) = await Next(p, () => p.Client.ChooseOption(npc.Id, (DialogueAction)ClientSession.TalkMenuOption));
        Assert.Equal("talk", Kind(page));
        (page, message) = await Next(p, () => p.Client.ChooseOption(npc.Id, DialogueAction.Quests));
        Assert.Contains(message.Entries, e => e.Number == option);
        (page, _) = await Next(p, () => p.Client.ChooseOption(npc.Id, (DialogueAction)option));
        Assert.Equal("running", Kind(page));

        // out of reach the menu does not come back
        lock (World.Sync) { }
        p.Client.Say(FormattableString.Invariant($"/tp {npc.X + 40f} {npc.Z + 40f}"));
        await p.Client.PumpUntilAsync(() => { lock (World.Sync) return !p.Session.InTalkReach(npc.X, npc.Z); }, Wait);
        p.Seen.Clear();
        p.Client.ChooseOption(npc.Id, (DialogueAction)ClientSession.TalkMenuOption);
        await p.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Assert.DoesNotContain(p.Seen, s => s.Message == null);
    }

    [Client070InstallFact]
    public async Task Tasks_beyond_the_captain_are_listed_in_grey_with_what_is_missing()
    {
        using Player p = await JoinAsync("ittalklocked");
        NpcDefinition npc = null!;
        lock (World.Sync)
            npc = fixture.Server!.Context.Data.Npcs.Values.Where(n => n.Shop == null && n.Hidden.Length == 0 && !p.Session.OffersOf(n.Id).Any() && p.Session.LockedAt(n.Id).Any())
                .OrderBy(n => n.Id).First();
        await Beside(p, npc);
        var (page, _) = await Next(p, () => Click(p, npc));
        JsonElement tasks = page.GetProperty("Answers").EnumerateArray().Single(a => a.GetProperty("Number").GetInt32() == ClientSession.QuestsOption);
        Assert.EndsWith("for later", tasks.GetProperty("Note").GetString());
        (page, _) = await Next(p, () => p.Client.ChooseOption(npc.Id, DialogueAction.Quests));
        Assert.Equal("I have work for you once you are more experienced.", page.GetProperty("Speech").GetString());
        Assert.Contains(page.GetProperty("Answers").EnumerateArray(), a => a.GetProperty("Why").GetString() is { } why && (why.StartsWith("needs ") || why.StartsWith("learn ")));
    }

    [ClientInstallFact]
    public async Task The_chosen_article_is_given_once_and_made_up_choices_are_refused()
    {
        using Player p = await JoinAsync("ittalkreward");
        QuestDefinition quest = null!;
        NpcDefinition npc = null!;
        IReadOnlyList<QuestItem> options = [];
        lock (World.Sync)
        {
            var who = new QuestRewards.Chooser(p.Session.IsFemale, "", "", _ => 0, name => name);
            quest = Book.Quests.Where(q => q.Kind == QuestKind.Kill && q.Fee == 0 && q.Requires.Count == 0 && !q.ItemsOnce && q.RewardChoice
                    && fixture.Server!.Context.Data.Npcs.TryGetValue(q.ReturnTo, out NpcDefinition? to) && EventDirectory.Of(fixture.Server!.Context).Visible(to)
                    && QuestRewards.Options(q, who).Count > 1).OrderBy(q => q.Id).First();
            options = QuestRewards.Options(quest, who);
            npc = fixture.Server!.Context.Data.Npcs[quest.ReturnTo];
        }
        output.WriteLine($"quest {quest.Id} at {npc.Id}: {string.Join(", ", options.Select(o => o.Name))}");
        await Beside(p, npc);
        lock (World.Sync) p.Session.Character.Quests.Add(new QuestProgress { Id = quest.Id, Count = quest.Count, Date = "2026-12-24" });
        bool Open() { lock (World.Sync) return p.Session.Character.Quests.Any(q => q.Id == quest.Id); }
        int Owned(string name) { lock (World.Sync) return p.Session.Bags.Values.Sum(tab => tab.Values.Where(s => s.Name == name).Sum(s => s.Amount)); }

        var (page, _) = await Next(p, () => Click(p, npc));
        Assert.Equal("reward", Kind(page));
        Assert.True(Open(), "handed in before the choice");
        int serial = page.GetProperty("Serial").GetInt32();
        Assert.Equal(options.Count, page.GetProperty("Articles").EnumerateArray().Count(a => a.GetProperty("Choice").GetBoolean()));

        // another page, another article, another task: nothing happens
        string last = options[^1].Name;
        int before = Owned(last);
        foreach (string words in new[] { $"{serial + 1} {quest.Id} {last}", $"{serial} {quest.Id} IDName00000001", $"{serial} {quest.Id + 1} {last}" })
            p.Client.Command("Talk reward " + words);
        await p.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Assert.True(Open(), "a made up choice was taken");

        (page, _) = await Next(p, () => { for (int i = 0; i < 3; i++) p.Client.Command($"Talk reward {serial} {quest.Id} {last}"); });
        Assert.Equal("done", Kind(page));
        await p.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        Assert.False(Open());
        Assert.Equal(before + Math.Max(1, options[^1].Amount), Owned(last));
        foreach (QuestItem other in options.Take(options.Count - 1).Where(o => o.Name != last)) Assert.Equal(0, Owned(other.Name));

        (page, _) = await Next(p, () => p.Client.ChooseOption(npc.Id, (DialogueAction)ClientSession.TalkNextOption));
        Assert.Equal("talk", Kind(page));
    }

    /// <summary>The Profession Mentor exchanges outfits of other professions once, what is in the bag only, and nobody gains silver.</summary>
    [Client070InstallFact]
    public async Task The_mentor_exchanges_outfits_of_other_professions_once()
    {
        using Player p = await JoinAsync("ittalkoutfits");
        NpcDefinition verne = fixture.Server!.Context.Data.Npcs[28047];
        await Beside(p, verne);
        const string worn = "ZZB001185", cheap = "ZZB001187", dear = "ZZB001691"; // a guardian's armours, an officer's garment
        Dictionary<int, ItemStack> bag = null!, body = null!;
        int before = 0;
        lock (World.Sync)
        {
            p.Session.Character.WorkRoute = 0;
            bag = p.Session.Bags[ViewId.BagEquip];
            body = p.Session.Bags[ViewId.Equipped];
            bag.Clear();
            bag[1] = new ItemStack { Name = cheap, FullPrice = true };
            bag[2] = new ItemStack { Name = dear, FullPrice = true };
            bag[3] = new ItemStack { Name = "ZZB001846" };
            foreach (int slot in body.Where(s => ItemCatalog.Number(s.Value.Name, "Kind") == 3).Select(s => s.Key).ToList()) body.Remove(slot);
            body[2] = new ItemStack { Name = worn };
            before = p.Session.SalePrice(bag[1]);
        }
        static bool Offered(JsonElement _, NpcDialogueMessage message) => message.Entries.Any(e => e.Number == ClientSession.OutfitExchangeOption);
        var (page, message) = await Next(p, () => Click(p, verne));
        while (Kind(page) != "talk") (page, message) = await Next(p, () => p.Client.ChooseOption(verne.Id, (DialogueAction)ClientSession.TalkNextOption));
        Assert.False(Offered(page, message));   // without a profession there is nothing to exchange for

        lock (World.Sync) p.Session.Character.WorkRoute = 3;
        (page, message) = await Next(p, () => p.Client.ChooseOption(verne.Id, (DialogueAction)ClientSession.TalkMenuOption));
        Assert.True(Offered(page, message));
        (page, message) = await Next(p, () => p.Client.ChooseOption(verne.Id, (DialogueAction)ClientSession.OutfitExchangeOption));
        Assert.Equal(3, page.GetProperty("Notes").GetArrayLength());   // two pieces, and that the worn one is not taken
        (page, message) = await Next(p, () => p.Client.ChooseOption(verne.Id, (DialogueAction)ClientSession.OutfitExchangeConfirm));
        Assert.False(Offered(page, message));
        lock (World.Sync)
        {
            Assert.Equal((ProfessionOutfits.Counterpart(cheap, 3, false), ProfessionOutfits.Counterpart(dear, 3, false), "ZZB001846"), (bag[1].Name, bag[2].Name, bag[3].Name));
            Assert.Equal(worn, body[2].Name);
            Assert.Equal(before, p.Session.SalePrice(bag[1]));   // his own piece costs three times as much, but brings no more
            bag[4] = new ItemStack { Name = cheap };
        }
        p.Client.ChooseOption(verne.Id, (DialogueAction)ClientSession.OutfitExchangeConfirm);
        await p.Client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
        lock (World.Sync) Assert.Equal(cheap, bag[4].Name);
    }

    /// <summary>A captain without a profession sees whose each outfit is; one with a profession is not asked at all.</summary>
    [Client070InstallFact]
    public async Task An_outfit_to_choose_names_its_profession()
    {
        using Player p = await JoinAsync("ittalkwhose");
        QuestDefinition quest = Book.Find(810)!;
        NpcDefinition npc = fixture.Server!.Context.Data.Npcs[quest.ReturnTo];
        await Beside(p, npc);
        lock (World.Sync)
        {
            p.Session.Character.WorkRoute = 0;
            p.Session.Character.Quests.Add(new QuestProgress { Id = quest.Id, Count = quest.Count, Date = "2026-12-26" });
        }
        var (page, _) = await Next(p, () => Click(p, npc));
        Assert.Equal("reward", Kind(page));
        Assert.Equal(["Armed Businessman", "Caribbean Pirate", "Imperial Guardian", "Royal Military Officer", "Treasure Hunter"],
            page.GetProperty("Articles").EnumerateArray().Select(a => a.GetProperty("Suits").GetString()!).Order());
        Assert.Contains("one profession", Assert.Single(page.GetProperty("Notes").EnumerateArray()).GetString());

        lock (World.Sync) p.Session.Character.WorkRoute = 3;
        (page, _) = await Next(p, () => Click(p, npc));
        Assert.Equal("done", Kind(page));
        lock (World.Sync) Assert.Contains(p.Session.Bags[ViewId.BagEquip].Values, s => ProfessionOutfits.RouteOf(s.Name) == 3);
    }

    /// <summary>85802 "Mystic Drawing" takes any one of three crafts at 89 (2008 guide; owner's yes 2026-12-26), and its offer
    /// names all three in every language.</summary>
    [ClientInstallFact]
    public async Task Mystic_Drawing_takes_any_of_three_crafts_and_names_them_in_every_language()
    {
        using Player p = await JoinAsync("ittalkcrafts");
        QuestDefinition quest = Book.Find(85802)!;
        string[] crafts = ["SKILL_FOUNDRY", "SKILL_SEWING", "SKILL_SHIPBUILDING"];
        Assert.Equal(crafts, quest.MinAnySkill.Keys.Order());
        Assert.All(quest.MinAnySkill.Values, level => Assert.Equal(89, level));
        Assert.Empty(quest.MinSkills);
        ServerContext context = fixture.Server!.Context;
        lock (World.Sync)
        {
            foreach (string craft in crafts)
            {
                foreach (string other in crafts) Research070Helpers.SetSkill(context, p.Session, other, 88);
                Assert.False(p.Session.QuestAvailable(quest), "88 is not enough");
                Research070Helpers.SetSkill(context, p.Session, craft, 89);
                Assert.True(p.Session.QuestAvailable(quest), craft);
            }
            foreach (string other in crafts) Research070Helpers.SetSkill(context, p.Session, other, other == "SKILL_SEWING" ? 89 : 1);
        }
        NpcDefinition npc = context.Data.Npcs[quest.Giver];
        await Beside(p, npc);
        CodexBook codex = CodexBook.Wait(context, TimeSpan.FromSeconds(60));
        CodexBlock line = codex.Page("quest", "85802")!.Blocks.Single(b => b.Text.StartsWith("one of these skills", StringComparison.Ordinal));
        var localizer = VoyageCentury.Core.Localization.Localizer.For(context.Settings, context.Data.Strings);
        var shown = new HashSet<string>();
        foreach (string language in new[] { "en", "de", "tr", "es", "fr", "zh" })
        {
            p.Client.SetLanguage(language);
            Assert.True(await p.Client.PumpUntilAsync(() => p.Session.Language == language, Wait), language);
            string[] names;
            lock (World.Sync) names = crafts.Select(key => p.Session.Tr(context.Data.NameOf(key))).ToArray();
            await Next(p, () => Click(p, npc));
            var (page, _) = await Next(p, () => p.Client.ChooseOption(npc.Id, (DialogueAction)(ClientSession.FirstQuestOption + Book.IndexOf(quest))));
            Assert.Equal("offer", Kind(page));
            JsonElement need = page.GetProperty("Needs").EnumerateArray().Single(n => n.GetProperty("Want").GetInt64() == 89);
            Assert.Equal((89L, true), (need.GetProperty("Have").GetInt64(), need.GetProperty("Met").GetBoolean()));
            string text = need.GetProperty("Text").GetString()!, tip = page.GetProperty("Notes").EnumerateArray().Select(n => n.GetString()!).Single(n => n.Contains("89"));
            string entry = VoyageCentury.Core.Localization.CodexText.Line(line.Text, localizer.Of(language));
            output.WriteLine($"{language}: {text} | {tip} | {entry}");
            foreach (string name in names)
            {
                Assert.Contains(name, text);
                Assert.Contains(name, tip);
                Assert.Contains(name, entry);
            }
            Assert.True(shown.Add(text) && shown.Add(tip) && shown.Add(entry), language + ": not translated");
        }
    }

    [ClientInstallFact]
    public async Task The_classic_window_gets_no_pages_and_the_servers_own_pick()
    {
        using Player p = await JoinAsync("ittalkclassic", pages: false);
        NpcDefinition npc = fixture.Server!.Context.Data.Npcs.Values.Where(n => n.Scene == 1024001 && n.Shop == null).OrderBy(n => n.Id).First();
        await Beside(p, npc);
        p.Seen.Clear();
        Click(p, npc);
        Assert.True(await p.Client.PumpUntilAsync(() => p.Seen.Count > 0, Wait));
        Assert.All(p.Seen, s => Assert.NotNull(s.Message));
    }
}
