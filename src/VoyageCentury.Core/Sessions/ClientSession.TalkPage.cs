using System.Text.Json;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The pages of OpenVCO's conversation window (docs/design/conversation-window.md). A client that draws it says so with the
/// text command "Talk window new"; from then on the pages below go out as JSON ("NpcPage Page ...") just before the ordinary
/// dialogue message, which carries the same page as lines and numbered answers. A page without JSON is drawn from that
/// message alone, so the classic window, the bots and pages nobody has converted need nothing. The client answers every
/// page with the ordinary answer number; only the choice of a reward has a command of its own.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Back to the NPC's first page (nothing is handed in on the way, unlike a click on him).</summary>
    public const int TalkMenuOption = 694;
    /// <summary>"Go on" after a finished task: the next one, or the first page.</summary>
    public const int TalkNextOption = 695;
    /// <summary>Tasks on one page of the new window: with the answers under them they must all be in sight.</summary>
    public const int TalkTasksPerPage = 6;

    /// <summary>The client draws the new conversation window.</summary>
    public bool TalkPages { get; private set; }

    /// <summary>What the page says about one of its answers: a mark ("new", "ready", "running"), what to expect ("50 silver") and
    /// why it cannot be chosen now ("" when it can). The answer's words are in the dialogue message; Text replaces them.</summary>
    public sealed record TalkAnswer(int Number, string Mark = "", string Note = "", string Why = "", string Text = "");

    /// <summary>A line of values ("Hull", "400 / 400").</summary>
    public sealed record TalkFact(string Label, string Value);

    /// <summary>Something asked for: what the captain has, what is wanted.</summary>
    public sealed record TalkNeed(string Text, long Have, long Want, bool Met);

    /// <summary>An article of a reward with the properties its tooltip reads. Suits: why it is the one for this captain, "" when it is not.</summary>
    public sealed record TalkArticle(string Item, int Amount, bool Choice, string Suits, TalkProperty[] Props);

    /// <summary>One property of an article: a number in N, or a text in S.</summary>
    public sealed record TalkProperty(string K, string? S, double N);

    public sealed class TalkPage
    {
        public int Serial { get; set; }
        public int Npc { get; init; }
        /// <summary>talk, tasks, offer, accepted, running, done, reward, services.</summary>
        public string Kind { get; init; } = "talk";
        /// <summary>The answer number that leads one page back; 0 on the first page, where leaving is saying goodbye.</summary>
        public int Back { get; init; } = TalkMenuOption;
        /// <summary>The page belongs to the place the captain stands at, not to the NPC beside him: the client lets it stay until he walks away.</summary>
        public bool Here { get; init; }
        public string Heading { get; init; } = "";
        public string Speech { get; init; } = "";
        /// <summary>The task as the Voyage Log knows it (objective, steps, places and people to go to).</summary>
        public object? Quest { get; init; }
        public string FactsTitle { get; init; } = "";
        public List<TalkFact> Facts { get; init; } = [];
        public List<TalkNeed> Needs { get; init; } = [];
        /// <summary>Rewards in words: silver, experience, reputation ...</summary>
        public List<string> Rewards { get; init; } = [];
        public List<TalkArticle> Articles { get; init; } = [];
        public List<string> Notes { get; init; } = [];
        public string Warning { get; init; } = "";
        public List<TalkAnswer> Answers { get; init; } = [];
    }

    private int _talkSerial;
    /// <summary>Tasks handed in with the click on this NPC, to be read one after another before his first page.</summary>
    private readonly Queue<(TalkPage Page, string Words)> _talkDone = new();
    /// <summary>The reward page the client has: only an article of this page, for this task and at this NPC, is given.</summary>
    private (int Serial, int Npc, int Quest, string[] Articles)? _rewardPage;
    /// <summary>Finished tasks whose reward the player left for later in this conversation.</summary>
    private readonly HashSet<int> _rewardLater = [];

    /// <summary>"Talk window new|classic", "Talk reward &lt;page&gt; &lt;task&gt; &lt;article&gt;" (OpenVCO client only).</summary>
    public void TalkCommand(string[] words)
    {
        if (words.Length < 3) return;
        switch (words[1])
        {
            case "window":
                TalkPages = words[2] == "new";
                if (!TalkPages) ForgetTalk();
                break;
            case "reward" when words.Length >= 5 && int.TryParse(words[2], out int serial) && int.TryParse(words[3], out int quest):
                TakeReward(serial, quest, words[4]);
                break;
        }
    }

    private void ForgetTalk()
    {
        // words nobody has read yet are not lost: they go to the chat, where the classic window has them
        while (_talkDone.TryDequeue(out var done))
            if (done.Words.Length > 0) SystemMessage(done.Words);
        _rewardPage = null;
        _rewardLater.Clear();
    }

    /// <summary>Sends a page: its structure for the new window, then the message every client reads.</summary>
    private void SendTalk(TalkPage page, IReadOnlyList<(DialogueEntry, int, string)> entries, string label)
    {
        if (TalkPages)
        {
            page.Serial = ++_talkSerial;
            SendJson("NpcPage", "Page", JsonSerializer.Serialize(page));
        }
        Send(NpcMenuPacket(page.Npc, entries), label);
    }

    // ---- the first page -------------------------------------------------------------------------------------------------

    private void SendFirstPage(NpcDefinition npc, IReadOnlyList<(DialogueEntry Type, int Number, string Text)> entries, string greeting)
    {
        var page = new TalkPage { Npc = npc.Id, Back = 0, Speech = greeting };
        if (TalkPages)
            foreach (var entry in entries)
            {
                if (entry.Type != DialogueEntry.Option) continue;
                if (entry.Number == QuestsOption) page.Answers.Add(TasksAnswer(npc.Id));
                else if (entry.Number == (int)DialogueAction.Trade) page.Answers.Add(new(entry.Number, Note: "shop"));
            }
        SendTalk(page, entries, "(npc dialogue)");
    }

    /// <summary>The "Quests" answer: how many tasks he has, or that there is nothing now.</summary>
    private TalkAnswer TasksAnswer(int npc)
    {
        int offered = OfferedBy(npc).Count(), running = RunningAt(npc).Count();
        if (offered > 0) return new(QuestsOption, "new", offered == 1 ? "1 new task" : $"{offered} new tasks");
        int later = running > 0 ? 0 : LockedAt(npc).Count();
        return running > 0 ? new(QuestsOption, "running", running == 1 ? "1 open task" : $"{running} open tasks")
            : later > 0 ? new(QuestsOption, "", later == 1 ? "1 task for later" : $"{later} tasks for later")
            : new(QuestsOption, Why: "nothing at the moment");
    }

    private IEnumerable<(QuestDefinition Quest, QuestProgress Progress)> RunningAt(int npc)
    {
        foreach (QuestProgress progress in Character.Quests)
            if (QuestBook.TaskOf(progress) is { } quest && (quest.Giver == npc || quest.ReturnTo == npc || quest.TalkAt == npc)) yield return (quest, progress);
    }

    /// <summary>Back to the first page from a service, a task or a shop. The shelves of the shop go first.</summary>
    private void TalkMenu(int target)
    {
        if (!Context.Data.Npcs.TryGetValue(target, out NpcDefinition? npc) || npc.Scene != Scene || TalkingTo != target || !InTalkReach(npc.X, npc.Z))
        {
            CloseMenu();
            return;
        }
        if (ShopOpen) CloseShop();
        if (WarehouseOpen) CloseWarehouse();
        if (ShipyardOpen) CloseShipyard();
        FirstPage(npc);
    }

    private bool HandleTalkOption(int target, int option)
    {
        switch (option)
        {
            case TalkMenuOption:
                TalkMenu(target);
                return true;
            case TalkNextOption:
                if (_rewardPage is { } left && left.Npc == target) _rewardLater.Add(left.Quest);
                _rewardPage = null;
                if (TalkingTo != target || !NextTalkPage(target) && !OfferNext(target)) TalkMenu(target);
                return true;
            default:
                return false;
        }
    }

    // ---- tasks ------------------------------------------------------------------------------------------------------------

    /// <summary>What a task pays, in the words of its page.</summary>
    private List<string> TalkRewards(QuestDefinition quest)
    {
        var said = new List<string>();
        if (quest.Gold > 0) said.Add($"{Silver(quest.Gold)} silver");
        if (quest.Experience > 0) said.Add($"{Silver(quest.Experience)} {QuestSkillName(quest.Skill)} EXP");
        foreach ((string skill, int amount) in quest.SkillRewards)
            if (amount > 0) said.Add($"{Silver(amount)} {QuestSkillName(skill)} EXP");
        foreach ((string nation, int amount) in QuestAmity(quest)) said.Add($"{amount:+#;-#} amity with {nation}");
        if (quest.RewardTitle.Length > 0) said.Add($"title: {ItemName(quest.RewardTitle)}");
        if (quest.Reputation > 0) said.Add($"{quest.Reputation} reputation");
        if (quest.BagSlots > 0) said.Add($"{quest.BagSlots} more slots in every bag tab");
        if (Context.Data.Buffs.Find(quest.RewardBuff) is { } buff) said.Add($"{BuffName(buff)} for one hour");
        said.AddRange(CompanyRewards(quest));
        return said.ConvertAll(line => DialogueText(line));
    }

    /// <summary>The articles of a task's reward; those to choose from are the ones this captain can choose (QuestRewards.Options).</summary>
    private List<TalkArticle> TalkArticles(QuestDefinition quest)
    {
        if (ItemsAlreadyGiven(quest)) return [];
        QuestRewards.Chooser who = RewardChooser();
        IReadOnlyList<QuestItem> options = QuestRewards.Options(quest, who);
        string reason = "";
        QuestItem? suits = options.Count > 1 ? QuestRewards.Choose(options, who, out reason) : null;
        string why = reason switch { "profession" => "suits your profession", "skill" => "suits your weapon skill", _ => "" };
        return QuestRewards.Fixed(quest).Select(item => Article(item, false, Belongs(item, "")))
            .Concat(options.Select(item => Article(item, options.Count > 1, Belongs(item, item == suits ? why : "")))).ToList();
    }

    /// <summary>An outfit piece the captain cannot wear says whose it is.</summary>
    private string Belongs(QuestItem item, string why)
        => ProfessionOutfits.Fits(item.Name, Character.WorkRoute) ? why : ProfessionOutfits.NameOf(ProfessionOutfits.RouteOf(item.Name));

    private static bool AsksProfession(IEnumerable<TalkArticle> articles, int route) => articles.Any(article => !ProfessionOutfits.Fits(article.Item, route));

    private const string OutfitNote = "Each outfit belongs to one profession and can only be worn with it.";

    /// <summary>What an article that asks for two skills wants, to be read before the task is handed in: the tooltip alone is easily missed.</summary>
    private IEnumerable<string> SkillNotes(IEnumerable<TalkArticle> articles)
    {
        foreach (string item in articles.Select(article => article.Item).Distinct())
            if (ItemCatalog.RequiredSkills(item) is [var one, var two])
                yield return Tr("To wear {0} you need {1} Level {2} and {3} Level {4}.").Replace("{0}", Tr(ItemName(item)))
                    .Replace("{1}", Tr(QuestSkillName(one.Skill))).Replace("{2}", one.Level.ToString())
                    .Replace("{3}", Tr(QuestSkillName(two.Skill))).Replace("{4}", two.Level.ToString());
    }

    private static TalkArticle Article(QuestItem item, bool choice, string suits)
    {
        int amount = Math.Max(1, item.Amount);
        PropertyBag bag = ItemProperties(new ItemStack { Name = item.Name, Amount = amount, Found = FoundGoods.Is(item.Name) }, 0);
        return new(item.Name, amount, choice, suits, bag.Where(pair => pair.Value is not string { Length: 0 }).Select(pair => pair.Value is string text
            ? new TalkProperty(pair.Key, text, 0)
            : new TalkProperty(pair.Key, null, Convert.ToDouble(pair.Value, System.Globalization.CultureInfo.InvariantCulture))).ToArray());
    }

    private List<TalkNeed> TalkNeeds(QuestDefinition quest)
    {
        var needs = new List<TalkNeed>();
        if (quest.MinLevel > 0 || quest.MaxLevel > 0)
        {
            int least = Math.Max(1, quest.MinLevel);
            needs.Add(new($"Profession level {least}{(quest.MaxLevel > 0 ? "-" + quest.MaxLevel : "+")}", ProfessionLevel, least, ProfessionLevel >= least));
        }
        foreach ((string key, int level) in quest.MinSkills)
        {
            int have = key.StartsWith("US_", StringComparison.Ordinal) ? Math.Max(1, UniqueSkillLevel(key)) : SkillLevel(key);
            needs.Add(new($"{QuestSkillName(key)} {level}", have, level, have >= level));
        }
        if (quest.MinAnySkill.Count > 0)
        {
            var best = quest.MinAnySkill.MaxBy(any => SkillLevel(any.Key) - any.Value);
            int have = SkillLevel(best.Key);
            string names = string.Join(Language == "zh" ? "、" : ", ", quest.MinAnySkill.Keys.Select(key => Tr(QuestSkillName(key))));
            needs.Add(new(Tr("One of these skills at level {0}: {1}").Replace("{0}", best.Value.ToString()).Replace("{1}", names), have, best.Value, have >= best.Value));
        }
        if (quest.MoveRequired > 0)
            needs.Add(new($"{QuestSkillName("SHIP_MOVE")} {quest.MoveRequired}", ActiveShip.LevelMove, quest.MoveRequired, ActiveShip.LevelMove >= quest.MoveRequired));
        if (quest.MinWeapon > 0)
        {
            int best = QuestRewards.WeaponSkills.Max(SkillLevel);
            needs.Add(new($"One weapon skill {quest.MinWeapon}", best, quest.MinWeapon, best >= quest.MinWeapon));
        }
        return needs;
    }

    private List<string> TalkNotes(QuestDefinition quest)
    {
        var notes = new List<string>();
        if (quest.Tip.Length > 0) notes.Add(Tr(quest.Tip));
        notes.AddRange(AdviceFor(quest).Select(line => English ? line.English : line.Own));
        foreach (int other in quest.Excludes)
            if (QuestBook.Find(other) is { } closed) notes.Add(Tr("A choice: taking this closes \"{0}\" for good.").Replace("{0}", Tr(QuestTitle(closed))));
        if (quest.WaitDays > 0) notes.Add($"You can report back after {QuestWaitSeconds(quest) / 60} minutes.");
        if (quest.CooldownHours > 0) notes.Add($"Can be repeated every {quest.CooldownHours} hours.");
        else if (quest.Repeatable) notes.Add("Can be repeated.");
        if (AsksProfession(TalkArticles(quest), Character.WorkRoute)) notes.Add(OutfitNote);
        if (quest.ItemsOnce && quest.RewardItems.Count > 0 && !ItemsAlreadyGiven(quest)) notes.Add("The articles are given the first time only.");
        notes.AddRange(SkillNotes(TalkArticles(quest)));
        return notes;
    }

    /// <summary>The tasks of an NPC: the ones he gave or waits for first, then the ones he offers.</summary>
    private void ShowTasksPage(int npc, int page)
    {
        SendQuestState();
        var rows = new List<(int Option, string Title, TalkAnswer Answer)>();
        foreach ((QuestDefinition quest, QuestProgress progress) in RunningAt(npc))
        {
            bool ready = QuestSatisfied(quest, progress);
            int option = FirstQuestOption + QuestBook.IndexOf(quest);
            rows.Add((option, QuestTitle(quest), new(option, ready ? "ready" : "running", ready ? "done" : QuestWaitLeft(progress) > 0 ? "not yet" : "open")));
        }
        foreach (QuestDefinition quest in OffersOf(npc))
        {
            int option = FirstQuestOption + QuestBook.IndexOf(quest);
            rows.Add((option, QuestTitle(quest), new(option, "new", quest.MinLevel > 0 ? $"level {quest.MinLevel}{(quest.MaxLevel > 0 ? "-" + quest.MaxLevel : "+")}" : "")));
        }
        bool work = rows.Count > 0;
        // what he keeps for a more experienced captain, with what is missing: shown, not offered
        foreach (QuestDefinition quest in LockedAt(npc))
        {
            int option = FirstQuestOption + QuestBook.IndexOf(quest);
            rows.Add((option, QuestTitle(quest), new(option, Why: MissingWords(quest))));
        }
        rows.RemoveAll(row => row.Option >= FirstAcceptOption);
        int pages = Math.Max(1, (rows.Count + TalkTasksPerPage - 1) / TalkTasksPerPage);
        page = Math.Clamp(page, 0, pages - 1);
        string speech = work ? "I could use a capable hand." : rows.Count > 0 ? LockedAt(npc).Select(quest => quest.TooSoon).FirstOrDefault(words => words.Length > 0) ?? "I have work for you once you are more experienced." : "I have no work for you right now.";
        var talk = new TalkPage { Npc = npc, Kind = "tasks", Speech = speech };
        var entries = new List<(DialogueEntry, int, string)> { (DialogueEntry.Text, 0, speech) };
        foreach ((int option, string title, TalkAnswer answer) in rows.Skip(page * TalkTasksPerPage).Take(TalkTasksPerPage))
        {
            entries.Add((DialogueEntry.Option, option, title));
            talk.Answers.Add(answer);
        }
        if (pages > 1)
        {
            int next = FirstQuestPageOption + (page + 1) % pages;
            entries.Add((DialogueEntry.Option, next, "More tasks"));
            talk.Answers.Add(new(next, Note: $"page {page + 1} of {pages}"));
        }
        if (AllianceAssignment(npc) is { } current) entries.Add((DialogueEntry.Option, AbandonAlliance, $"Abandon {QuestTitle(current)}"));
        entries.Add((DialogueEntry.Option, TalkMenuOption, "Back"));
        SendTalk(talk, entries, "(quest dialogue)");
    }

    private void ShowOfferPage(int npc, QuestDefinition quest)
    {
        string speech = QuestOffer(quest).Trim();
        int accept = FirstAcceptOption + QuestBook.IndexOf(quest);
        SendTalk(new TalkPage
        {
            Npc = npc, Kind = "offer", Back = QuestsOption, Heading = QuestTitle(quest), Speech = speech,
            Quest = JournalTask(quest, new QuestProgress { Id = quest.Id, Date = Today(), Terms = QuestProgress.CurrentTerms, Wealth = quest.Gain ? (long)Money + Character.Bank : 0 }),
            Needs = TalkNeeds(quest), Rewards = TalkRewards(quest), Articles = TalkArticles(quest), Notes = TalkNotes(quest),
        },
        [
            (DialogueEntry.Text, 0, speech.Length > 0 ? speech : QuestTitle(quest)),
            (DialogueEntry.Option, accept, "Accept"),
            (DialogueEntry.Option, QuestsOption, "Not now"),
        ], "(quest details)");
    }

    /// <summary>A task in the journal: just accepted, or looked up again at its giver.</summary>
    private void ShowRunningPage(int npc, QuestDefinition quest, bool accepted)
    {
        QuestProgress? progress = Character.Quests.FirstOrDefault(p => p.Id == quest.Id);
        if (progress == null) { TalkMenu(npc); return; }
        string speech = accepted ? "" : quest.Waiting.Length > 0 && quest.Giver == npc ? quest.Waiting : QuestJournal(quest).Trim();
        if (!accepted && quest.Kind == QuestKind.Board && progress.Count < Math.Max(1, quest.Count))
            speech = $"{Tr(speech)} {Tr("I need her taken, not sunk: throw your grappling hooks and win on her deck.")}".Trim();
        var entries = new List<(DialogueEntry, int, string)> { (DialogueEntry.Text, 0, accepted ? $"Task accepted: {QuestTitle(quest)}." : speech.Length > 0 ? speech : QuestTitle(quest)) };
        var talk = new TalkPage
        {
            Npc = npc, Kind = accepted ? "accepted" : "running", Back = accepted ? TalkMenuOption : QuestsOption,
            Heading = QuestTitle(quest), Speech = speech, Quest = JournalTask(quest, progress),
            Rewards = accepted ? [] : TalkRewards(quest), Articles = accepted ? [] : TalkArticles(quest),
            Notes = [.. QuestWaitLeft(progress) is > 0 and var left ? new[] { WaitWords(left) } : [], .. accepted ? [] : SkillNotes(TalkArticles(quest))],
        };
        if (accepted)
        {
            int more = OfferedBy(npc).Count();
            if (more > 0)
            {
                entries.Add((DialogueEntry.Option, QuestsOption, "More tasks"));
                talk.Answers.Add(new(QuestsOption, "new", more == 1 ? "1 new task" : $"{more} new tasks"));
            }
            entries.Add((DialogueEntry.Option, TalkMenuOption, "Back"));
            entries.Add((DialogueEntry.Option, ByeOption, "Goodbye"));
        }
        else entries.Add((DialogueEntry.Option, QuestsOption, "Back"));
        SendTalk(talk, entries, "(quest dialogue)");
    }

    // ---- finished tasks ------------------------------------------------------------------------------------------------------

    /// <summary>Keeps the page of a task that has just been handed in: the closing words, and what was paid.</summary>
    private void RememberDone(QuestDefinition quest, List<TalkArticle> articles, List<string> rewards, string words, string ending)
    {
        string speech = ending.Length > 0 ? words + "\n" + ending : words;
        var notes = new List<string>();
        if (quest.Next != 0 && QuestBook.Find(quest.Next) is { } next && QuestActive(next.Id)) notes.Add(Tr("New task: {0}").Replace("{0}", Tr(QuestTitle(next))));
        _talkDone.Enqueue((new TalkPage
        {
            Npc = quest.ReturnTo, Kind = "done", Back = TalkNextOption, Heading = QuestTitle(quest), Speech = speech,
            Rewards = rewards, Articles = articles, Notes = notes,
        }, speech));
    }

    /// <summary>The next page to read before the NPC's own: a finished task, or a reward to choose; false when there is none.</summary>
    private bool NextTalkPage(int npc)
    {
        if (!TalkPages) return false;
        while (_talkDone.TryDequeue(out var done))
        {
            if (done.Page.Npc != npc) continue;
            SendTalk(done.Page, [(DialogueEntry.Text, 0, done.Words), (DialogueEntry.Option, TalkNextOption, "Go on")], "(task finished)");
            return true;
        }
        foreach (QuestProgress progress in Character.Quests)
        {
            if (QuestBook.TaskOf(progress) is not { } quest || quest.ReturnTo != npc || _rewardLater.Contains(quest.Id)
                || quest.DoneTalk.Count > 0 || !ChoosesReward(quest) || !QuestSatisfied(quest, progress)) continue;
            ShowRewardPage(npc, quest, "");
            return true;
        }
        return false;
    }

    /// <summary>The player picks this task's reward himself: in the new window, when there is more than one article to choose from.</summary>
    private bool ChoosesReward(QuestDefinition quest)
        => TalkPages && !ItemsAlreadyGiven(quest) && QuestRewards.Options(quest, RewardChooser()).Count > 1;

    private void ShowRewardPage(int npc, QuestDefinition quest, string warning)
    {
        string words = ClosingWords(quest);
        List<TalkArticle> articles = TalkArticles(quest);
        SendTalk(new TalkPage
        {
            Npc = npc, Kind = "reward", Back = TalkNextOption, Heading = QuestTitle(quest), Speech = words, Warning = warning,
            Quest = new { quest.Id }, Rewards = TalkRewards(quest), Articles = articles,
            Notes = [.. AsksProfession(articles, Character.WorkRoute) ? new[] { OutfitNote } : [], .. SkillNotes(articles)],
        }, [(DialogueEntry.Text, 0, words), (DialogueEntry.Option, TalkNextOption, "Later")], "(reward choice)");
        _rewardPage = (_talkSerial, npc, quest.Id, articles.Where(article => article.Choice).Select(article => article.Item).ToArray());
    }

    /// <summary>
    /// The article the player chose. Nothing in the message is trusted: page, task and article must be those of the page sent
    /// last, the NPC within reach and the task finished now. The page is forgotten before anything is given, so a repeated or
    /// late message finds nothing; the task leaves the journal in HandInQuest before the reward is handed out.
    /// </summary>
    private void TakeReward(int serial, int questId, string article)
    {
        if (!InWorld || _rewardPage is not { } page || page.Serial != serial || page.Quest != questId || !page.Articles.Contains(article, StringComparer.Ordinal)) return;
        if (TalkingTo != page.Npc || !Context.Data.Npcs.TryGetValue(page.Npc, out NpcDefinition? npc) || npc.Scene != Scene || !InTalkReach(npc.X, npc.Z)) return;
        if (Character.Quests.FirstOrDefault(p => p.Id == questId) is not { } progress
            || QuestBook.TaskOf(progress) is not { } quest || quest.ReturnTo != page.Npc) return;
        _rewardPage = null;
        if (!QuestSatisfied(quest, progress))
        {
            SystemMessage("This task is not finished yet.", SystemMessageKind.Prompt);
            TalkMenu(page.Npc);
            return;
        }
        QuestItem? chosen = QuestRewards.Options(quest, RewardChooser()).FirstOrDefault(option => option.Name == article);
        _feeAsked = 0;
        if (chosen == null || !HandInQuest(quest, progress, chosen))
        {
            // asked about its silver first: the choice stays open behind the question
            ShowRewardPage(page.Npc, quest, _feeAsked == quest.Id ? "" : "Make room in your bag, then choose again.");
            return;
        }
        Log.Info(Tag, $"{Name} chooses {article} as the reward of quest {quest.Id}");
        if (!NextTalkPage(page.Npc)) TalkMenu(page.Npc);
    }
}
