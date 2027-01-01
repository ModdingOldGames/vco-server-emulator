using System.Text.Json;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The companies one joins (docs/design/organisations.md): rank and standing as a gate and a reward of quests, choices that
/// close each other, goods sold at a profit, people who greet by rank, and quest conversations with answers
/// (QuestDefinition.OfferTalk / DoneTalk).
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>The answers of a conversation page. Two sets that take turns, so that a second click on the page before cannot
    /// answer the page after it.</summary>
    public const int FirstStoryOption = 670, StoryAnswers = 5;

    private CompanyBook Companies => CompanyBook.For(Context.Settings);

    public int CompanyRankOf(string company) => Character.Companies.GetValueOrDefault(company)?.Rank ?? 0;

    public int CompanyStandingOf(string company) => Character.Companies.GetValueOrDefault(company)?.Standing ?? 0;

    // ---- gates ------------------------------------------------------------------------------------------------------------

    /// <summary>The quest's company, rank, standing and choice let this captain take it. True for every other quest.</summary>
    private bool CompanyAllows(QuestDefinition quest, bool anyStanding = false)
    {
        if (quest.Excludes.Any(other => QuestActive(other) || QuestCompleted(other))) return false;
        if (quest.Company.Length == 0) return true;
        int rank = CompanyRankOf(quest.Company);
        if (rank < quest.MinCompanyRank) return false;
        // a step that nobody offers follows by itself: what its rank asks for was judged when the story began
        if (quest.Giver == 0) return true;
        if (SwornElsewhere(quest.Company)) return false;
        int earned = 0;
        for (QuestDefinition? step = quest; step != null; step = step.Next != 0 && QuestBook.Find(step.Next) is { Giver: 0 } after ? after : null)
        {
            earned += step.Standing;
            if (step.CompanyRank == 0) continue;
            return rank == step.CompanyRank - 1 && Companies.Find(quest.Company)?.Ranks.ElementAtOrDefault(step.CompanyRank - 1) is { } next
                && (anyStanding || CompanyStandingOf(quest.Company) + earned >= next.Standing);
        }
        return true;
    }

    /// <summary>
    /// From rank 7 on a captain serves one house (the oath he hears with that rank): the other two have no new tasks for him.
    /// What he has begun there he may finish, and rank, standing and gifts stay his.
    /// </summary>
    public bool SwornElsewhere(string company)
        => Companies.OathRank > 0 && CompanyRankOf(company) < Companies.OathRank && Character.Companies.Any(c => c.Key != company && c.Value.Rank >= Companies.OathRank);

    /// <summary>What a conversation remembers (TalkVariant.When): a word the captain has said, "q" and the number of a finished quest, "a" and the number of one he has now,
    /// "member" for whoever is in any company's book and "member-eic" for that company's, "short-eic" while he lacks a skill for that company's first task ({0} in the words is the level he has), "turn0" to "turn2" for a third of the captains each; with "!" the
    /// opposite, with "&amp;" all of them; nothing asked is always true.</summary>
    public bool Remembered(string when)
    {
        if (when.Length == 0) return true;
        if (when.Contains('&')) return when.Split('&').All(Remembered);
        if (when[0] == '!') return !Remembered(when[1..]);
        if (when[0] is 'q' or 'a' && int.TryParse(when.AsSpan(1), out int quest)) return when[0] == 'q' ? QuestCompleted(quest) : QuestActive(quest);
        if (when == "member") return CompanyMember;
        if (when.StartsWith("short-", StringComparison.Ordinal)) return ShortFor(when[6..]) != null;
        if (when.StartsWith("member-", StringComparison.Ordinal)) return CompanyRankOf(when[7..]) > 0;
        if (when.StartsWith("turn", StringComparison.Ordinal) && int.TryParse(when.AsSpan(4), out int turn)) return turn == TalkTurn(3);
        return Character.StoryChoices.Contains(when);
    }

    /// <summary>The skill this captain still lacks for a company's first task, with the level he has; null = he may begin.</summary>
    private (string Key, int Have, int Want)? ShortFor(string company)
        => QuestBook.Quests.Where(quest => quest.Company == company && quest.Giver != 0 && quest.MinCompanyRank == 0).MinBy(quest => quest.Id) is { } first
            && MissingSkills(first) is [var gate, ..] ? gate : null;

    /// <summary>One of the lines holds; a line may ask for several things at once: "q9631101&amp;!q9631111".</summary>
    public bool RememberedAny(IEnumerable<string> lines) => lines.Any(Remembered);

    /// <summary>His name stands in the book of at least one company.</summary>
    private bool CompanyMember => Character.Companies.Values.Any(company => company.Rank > 0);

    /// <summary>Which of so many equal things this captain hears first; the same every time he asks.</summary>
    private int TalkTurn(int among) => Name.Sum(letter => letter) % among;

    /// <summary>Keeps words of a conversation for good, and tells the open Hear steps.</summary>
    private void Remember(IEnumerable<string> words)
    {
        bool any = false;
        foreach (string word in words)
        {
            if (word.Length == 0 || Character.StoryChoices.Contains(word)) continue;
            Character.StoryChoices.Add(word);
            any = true;
        }
        if (!any) return;
        foreach ((QuestDefinition quest, QuestProgress progress) in RecordedQuests().ToList())
            if (quest.Kind == QuestKind.Hear && StandingProgress(quest, progress) is int heard && heard > progress.Count)
                SystemMessage(heard < quest.Count ? $"{QuestTitle(quest)}: {heard}/{quest.Count} heard." : StepEnd(quest, progress), SystemMessageKind.Prompt);
        SendQuestState();
        Save();
    }

    /// <summary>A Join step ends the moment a name is in a book, whichever company's it is.</summary>
    private void FinishJoining()
    {
        if (!CompanyMember) return;
        foreach (QuestProgress progress in Character.Quests.ToList())
            if (QuestBook.TaskOf(progress) is { Kind: QuestKind.Join } quest && HandInQuest(quest, progress, null))
                SystemMessage(ClosingWords(quest), SystemMessageKind.Information);
    }

    /// <summary>Steps that begin with the answer that handed this one in (QuestDefinition.Follows).</summary>
    private void StartFollowers(QuestDefinition done)
    {
        foreach (QuestDefinition next in QuestBook.Quests)
            if (next.Follows == done.Id && QuestAvailable(next))
            {
                StartQuest(next);
                // on the page that pays, beside the chain's own next task
                if (_talkDone.LastOrDefault().Page is { } page) page.Notes.Add(Tr("New task: {0}").Replace("{0}", Tr(QuestTitle(next))));
            }
    }

    /// <summary>The endings of an expedition a step remembers ("exp-first-treasure", "exp-first-early", "exp-first-beaten").</summary>
    public const string RunTreasure = "treasure", RunEarly = "early", RunBeaten = "beaten";

    /// <summary>
    /// A run of an expedition is over (docs/design/expeditions.md calls this once per run, with its key, one of the three endings and when it
    /// began, Unix seconds). An open Expedition step for it is done with any ending; the first one is remembered for the report.
    /// </summary>
    public void ExpeditionEnded(string expedition, string ending, long began)
    {
        foreach (QuestProgress progress in Character.Quests.ToList())
        {
            if (QuestBook.TaskOf(progress) is not { Kind: QuestKind.Expedition } quest || quest.Expedition != expedition || progress.Count >= quest.Count || began < progress.At) continue;
            progress.Count = quest.Count;
            if (!Character.StoryChoices.Exists(word => word.StartsWith("exp-first-", StringComparison.Ordinal))) Character.StoryChoices.Add("exp-first-" + ending);
            Save();
            SendQuestState();
            SystemMessage(StepEnd(quest, progress), SystemMessageKind.Prompt);
            Log.Info(Tag, $"{Name} ends expedition {expedition} ({ending}) for quest {quest.Id}");
        }
    }

    // ---- a step beside a chain (QuestDefinition.After) ---------------------------------------------------------------------

    /// <summary>The step whose offer follows the page of the one just handed in; 0 = none.</summary>
    private int _offerNext;

    private bool OfferNext(int npc)
    {
        int id = _offerNext;
        _offerNext = 0;
        if (id == 0 || QuestBook.Find(id) is not { } step || step.Giver != npc || !QuestAvailable(step)) return false;
        OfferStory(npc, step, chained: true);
        return true;
    }

    /// <summary>"Another time": the chain goes on without the step, which stays on offer.</summary>
    private void GoOnWithChain(QuestDefinition step)
    {
        if (QuestBook.Find(step.After) is { Next: not 0 } before && QuestCompleted(before.Id) && QuestBook.Find(before.Next) is { } next && QuestAvailable(next)) StartQuest(next);
    }

    /// <summary>Steps that end where they are done (QuestDefinition.OnTheSpot): handed in at once, which starts what follows.</summary>
    private void FinishOnTheSpot()
    {
        foreach (QuestProgress progress in Character.Quests.ToList())
            if (QuestBook.TaskOf(progress) is { OnTheSpot: true } quest && progress.Count >= quest.Count && QuestSatisfied(quest, progress)) CompleteQuest(quest, progress);
    }

    /// <summary>What the captain is told when the last piece of a step is done.</summary>
    private string StepDone(QuestDefinition quest) => quest.OnTheSpot ? $"{QuestTitle(quest)}: done." : $"{QuestTitle(quest)}: done. Return for your reward.";

    /// <summary>The same for a step that may ask for more than its kills or its visit: "done" only when nothing is missing, else what is
    /// (742 "Delicious Seafood" wants a turtle and five Crab Pincers).</summary>
    private string StepEnd(QuestDefinition quest, QuestProgress progress)
    {
        var missing = new List<(int Amount, string Name)>();
        if (quest.Kind == QuestKind.Kill)
            foreach (QuestItem item in quest.Requires)
                if (Math.Max(1, item.Amount) - ArticlesHeld(quest, progress, item) is > 0 and int left) missing.Add((left, TaskArticleName(quest, item.Name)));
        if (quest.Fee > Money) missing.Add((quest.Fee, "Silver coins"));
        if (missing.Count == 0) return StepDone(quest);
        (ObjectivePart amount, ObjectivePart names) = Listed(missing);
        ObjectivePart line = Objective("{0}: still missing: {1} {2}.", Named(QuestTitle(quest)), amount, names);
        return English ? line.English : line.Own;
    }

    /// <summary>An article came into the bag or the hold: a Kill step whose kills are done says so with its last piece.</summary>
    private void TellLastPiece(string item, int amount)
    {
        foreach (QuestProgress progress in Character.Quests)
        {
            if (QuestBook.TaskOf(progress) is not { Kind: QuestKind.Kill } quest || progress.Count < quest.Count) continue;
            if (quest.Requires.Find(asked => asked.Name == item) is not { } wanted || !QuestSatisfied(quest, progress)) continue;
            if (ArticlesHeld(quest, progress, wanted) - amount < Math.Max(1, wanted.Amount)) SystemMessage(StepDone(quest), SystemMessageKind.Prompt);
        }
    }

    // ---- rewards ----------------------------------------------------------------------------------------------------------

    private void GrantCompany(QuestDefinition quest)
    {
        if (Companies.Find(quest.Company) is not { } company || quest.Standing <= 0 && quest.CompanyRank <= 0) return;
        if (!Character.Companies.TryGetValue(company.Key, out CompanyStanding? mine)) Character.Companies[company.Key] = mine = new();
        if (quest.Standing > 0)
        {
            mine.Standing += quest.Standing;
            SystemMessage($"Your standing with the {company.Name} rises by {quest.Standing}.");
        }
        if (quest.CompanyRank <= Math.Max(mine.Rank, mine.Held) || company.Ranks.ElementAtOrDefault(quest.CompanyRank - 1) is not { } rank) return;
        if (mine.Held > 0)
        {
            mine.Held = quest.CompanyRank;
            SystemMessage($"{company.Name}: your post as {rank.Title} waits until you renew your oath.", SystemMessageKind.Information);
            return;
        }
        // a captain has one oath: the new one ends the old
        if (Sworn(quest.CompanyRank))
            foreach (CompanyDefinition other in Companies.Companies) if (other.Key != company.Key) LetGo(other);
        mine.Rank = quest.CompanyRank;
        SystemMessage($"{company.Name}: you are now {rank.Title}.", SystemMessageKind.Information);
        Log.Info(Tag, $"{Name} is {rank.Title} ({mine.Rank}) of {company.Key}, standing {mine.Standing}");
        FinishJoining();
    }

    // ---- the oath ---------------------------------------------------------------------------------------------------------

    public const int OathOption = 681;

    private bool Sworn(int rank) => Companies.OathRank > 0 && rank >= Companies.OathRank;

    /// <summary>The page this company's leader opens when asked about the oath: release, return, elsewhere; "" = nothing to ask.</summary>
    private string OathPage(CompanyDefinition company)
        => Sworn(CompanyRankOf(company.Key)) ? "release"
            : Character.Companies.GetValueOrDefault(company.Key)?.Held is not > 0 ? "" : SwornElsewhere(company.Key) ? "elsewhere" : "return";

    private CompanyDefinition? OathKeeper(int npc) => Companies.Companies.Find(company => company.Leader == npc && OathPage(company).Length > 0);

    private bool OpenOath(int npc)
    {
        if (OathKeeper(npc) is not { } company) return false;
        // a conversation like a task's, without a task behind it
        _story = new StoryTalk { Npc = npc, Quest = new QuestDefinition { Name = "Your oath", Company = company.Key, OfferTalk = company.OathTalk }, Offer = true, Node = OathPage(company) };
        ShowStory();
        return true;
    }

    /// <summary>Released: the rank below the oath, everything earned stays, and the post waits (CompanyStanding.Held).</summary>
    private void LetGo(CompanyDefinition company)
    {
        if (Character.Companies.GetValueOrDefault(company.Key) is not { } mine || !Sworn(mine.Rank)) return;
        mine.Held = mine.Rank;
        mine.Rank = Companies.OathRank - 1;
        SystemMessage($"{company.Name}: you are released from your oath.", SystemMessageKind.Information);
        Log.Info(Tag, $"{Name} is released from the oath of {company.Key}, rank {mine.Held} kept");
    }

    private void ChangeOath(string key, bool swear)
    {
        if (_story is not { } story || Companies.Find(key) is not { } company) return;
        if (OathPage(company) != (swear ? "return" : "release")) { _story = null; TalkMenu(story.Npc); return; }
        if (!swear) LetGo(company);
        else
        {
            CompanyStanding mine = Character.Companies[key];
            (mine.Rank, mine.Held) = (mine.Held, 0);
            if (company.Ranks.ElementAtOrDefault(mine.Rank - 1) is { } rank) SystemMessage($"{company.Name}: you are now {rank.Title}.", SystemMessageKind.Information);
        }
        Save();
        story.Node = swear ? "sworn" : "released";
        ShowStory();
    }

    /// <summary>
    /// A company's task in parts ("Short Weight (1/4)") pays with its last part, so its offer said nothing of a reward (owner,
    /// 2026-12-29: shown before it is taken, as with other quests). This is the task with what all parts from this one on pay together;
    /// any other quest is itself. For showing only: each part still pays its own.
    /// </summary>
    public QuestDefinition WholeTask(QuestDefinition quest)
    {
        List<QuestDefinition> parts = [quest];
        while (quest.Company.Length > 0 && parts[^1].Next != 0 && QuestBook.Find(parts[^1].Next) is { Giver: 0 } next && next.Company == quest.Company && !parts.Contains(next)) parts.Add(next);
        if (parts.Count == 1) return quest;
        return new QuestDefinition
        {
            Id = parts[^1].Id, Name = quest.Name, Giver = quest.Giver, Company = quest.Company, Skill = parts[^1].Skill, Parts = parts.Count,
            Gold = parts.Sum(p => p.Gold), Experience = parts.Sum(p => p.Experience), Standing = parts.Sum(p => p.Standing), CompanyRank = parts.Max(p => p.CompanyRank),
            Reputation = parts.Sum(p => p.Reputation), BagSlots = parts.Sum(p => p.BagSlots), RewardTitle = parts.Select(p => p.RewardTitle).LastOrDefault(t => t.Length > 0) ?? "",
            RewardItems = parts.SelectMany(p => p.RewardItems).ToList(), RewardChoice = parts.Any(p => p.RewardChoice),
        };
    }

    /// <summary>The reward in words, for a task in parts that of the whole.</summary>
    private string WholeReward(QuestDefinition quest)
    {
        QuestDefinition whole = WholeTask(quest);
        string reward = QuestReward(whole, own: true);
        return whole.Parts > 1 && reward.Length > 0 ? $"{reward} {Tr("(for the whole task)")}" : reward;
    }

    private IEnumerable<string> CompanyRewards(QuestDefinition quest)
    {
        if (Companies.Find(quest.Company) is not { } company) yield break;
        if (quest.CompanyRank > 0 && company.Ranks.ElementAtOrDefault(quest.CompanyRank - 1) is { } rank) yield return $"rank: {rank.Title}";
        if (quest.Standing > 0) yield return $"{quest.Standing} standing with the {company.Name}";
    }

    /// <summary>
    /// How many of these goods his company tasks still ask for. A trader sells him that many whatever his Purchasing level (reborn
    /// addition): the task never says it needs the skill, and a fighter of the Black Pennant has no Eloquence to learn it with.
    /// </summary>
    private int CompanyOrder(string goods)
        => RecordedQuests().Where(row => row.Quest.Company.Length > 0 && row.Quest.Item == goods && row.Quest.Kind is (QuestKind.Sell or QuestKind.Bring))
            .Sum(row => Math.Max(0, row.Quest.Count - (row.Quest.Kind == QuestKind.Sell ? row.Progress.Count : 0) - QuestHeld(goods)));

    /// <summary>Goods sold to a Trader: Sell quests count the pieces that brought more than they cost.</summary>
    private void CountSale(ItemStack item, int unit, int quantity)
    {
        DeedSale(item, unit, quantity);
        if (item.Cost <= 0 || unit <= item.Cost) return;
        var recorded = RecordedQuests().ToList();
        for (int row = 0; row < recorded.Count; row++)
        {
            (QuestDefinition quest, QuestProgress progress) = recorded[row];
            if (quest.Kind != QuestKind.Sell || quest.Item != item.Name || progress.Count >= quest.Count || TalkingTo != quest.Target) continue;
            progress.Count = Math.Min(quest.Count, progress.Count + quantity);
            ReportProgress(row, progress.Count);
            if (progress.Count < quest.Count)
                SystemMessage($"{QuestTitle(quest)}: {progress.Count}/{quest.Count} sold at a profit.", SystemMessageKind.Prompt);
            else CompleteQuest(quest, progress);
            return;
        }
    }

    // ---- people -----------------------------------------------------------------------------------------------------------

    /// <summary>What one of the companies' people says to this captain: the last of his lines that fits; null for anybody else.</summary>
    public string? CompanyGreeting(int npc)
        => ShortOfStanding(npc) ?? Companies.Greetings.LastOrDefault(line => line.Npc == npc && Remembered(line.When))?.Text ?? (Companies.Of(npc) is { } company && Companies.Person(npc) is { } person
            ? person.Lines.LastOrDefault(line => CompanyRankOf(company.Key) >= line.MinRank && (line.After == 0 || QuestCompleted(line.After)) && Remembered(line.When))?.Text
            : null);

    /// <summary>The leader's words when the next task waits for nothing but standing, and who has work meanwhile; null = not so.</summary>
    private string? ShortOfStanding(int npc)
    {
        if (Companies.Companies.Find(c => c.Leader == npc) is not { ShortOfStanding.Length: > 0 } company || CompanyRankOf(company.Key) == 0) return null;
        List<QuestDefinition> tasks = QuestBook.Quests.Where(quest => quest.Company == company.Key && quest.Giver != 0 && QuestOpen(quest) && !QuestBook.IsHidden(quest.Id)
            && QuestBook.StepReached(quest, QuestCompleted)).ToList();
        if (!tasks.Exists(quest => !CompanyAllows(quest) && CompanyAllows(quest, anyStanding: true))) return null;
        return tasks.Where(quest => quest.Giver != npc && QuestAvailable(quest, lockedToo: true)).OrderBy(quest => MissingSkills(quest).Count).FirstOrDefault() is { } other
            ? string.Format(Tr(company.ShortOfStanding), Tr(Context.Data.FindNpc(other.Giver)?.Name ?? "")) : null;
    }

    // ---- the journal's page ----------------------------------------------------------------------------------------------

    /// <summary>"VoyageLog companies": every company with this captain's rank and standing, and what the next rank asks for.</summary>
    public object CompaniesPage() => new
    {
        Companies = Companies.Companies.Select(company =>
        {
            int rank = CompanyRankOf(company.Key), standing = CompanyStandingOf(company.Key);
            CompanyRank? next = rank < company.OpenRanks ? company.Ranks.ElementAtOrDefault(rank) : null;
            var needs = new List<TalkNeed>();
            void Need(string text, int have, int want)
            {
                if (want > 0) needs.Add(new(Tr(text), have, want, have >= want));
            }
            if (next != null)
            {
                Need(QuestSkillName(company.MainSkill), SkillLevel(company.MainSkill), next.Main);
                if (company.SecondSkill == "WEAPON") Need("Weapon skill", QuestRewards.WeaponSkills.Max(SkillLevel), next.Second);
                else Need(QuestSkillName(company.SecondSkill), SkillLevel(company.SecondSkill), next.Second);
                Need("Standing", standing, next.Standing);
            }
            return new
            {
                company.Key, Name = Tr(company.Name), Rank = rank, Standing = standing,
                Title = rank > 0 && company.Ranks.ElementAtOrDefault(rank - 1) is { } mine ? Tr(mine.Title) : "",
                Next = next == null ? "" : Tr(next.Title), Needs = needs,
                Hint = (Sworn(rank) ? Tr("You have sworn to this company.") + " " : "") + ((rank > 0 || SwornElsewhere(company.Key)) && NextWork(company.Key) is { Length: > 0 } work ? work
                    : Tr(rank == 0 ? company.JoinHint : next != null ? "" : rank < company.Ranks.Count ? "The next post is not open yet." : "There is no post above yours.")),
            };
        }).ToArray(),
    };

    /// <summary>One line on what to do next for a company: the task he has, who has one for him, or whose task he is not ready for yet.</summary>
    private string NextWork(string company)
    {
        string Giver(QuestDefinition quest) => Tr(Context.Data.FindNpc(quest.Giver)?.Name ?? "");
        if (Character.Quests.Select(progress => QuestBook.TaskOf(progress)).FirstOrDefault(quest => quest?.Company == company) is { } mine)
            return string.Format(Tr("Your task now: {0}. Every task raises your standing."), Tr(mine.Name));
        if (SwornElsewhere(company))
            return string.Format(Tr("You have sworn to the {0}. This company has no new tasks for you."), Tr(Companies.Companies.First(c => Sworn(CompanyRankOf(c.Key))).Name));
        if (Character.Companies.GetValueOrDefault(company)?.Held > 0)
            return string.Format(Tr("You were released from your oath here. {0} keeps your post until you swear again."), Tr(Context.Data.FindNpc(Companies.Find(company)!.Leader)?.Name ?? ""));
        List<QuestDefinition> open = QuestBook.Quests.Where(quest => quest.Company == company && quest.Giver != 0 && QuestAvailable(quest, lockedToo: true)).ToList();
        if (open.Find(quest => MissingSkills(quest).Count == 0) is { } ready) return string.Format(Tr("{0} has a task for you. Every task raises your standing."), Giver(ready));
        return open.Count > 0 ? string.Format(Tr("Raise your skills, and {0} will have a task for you."), Giver(open[0])) : "";
    }

    // ---- conversations with answers ----------------------------------------------------------------------------------------

    private sealed class StoryTalk
    {
        public required int Npc { get; init; }
        public required QuestDefinition Quest { get; init; }
        public required bool Offer { get; init; }
        public required string Node { get; set; }
        /// <summary>Pages already read: a question that has been answered is not offered again.</summary>
        public HashSet<string> Read { get; } = [];
        public List<string> Said { get; } = [];
        public List<TalkReply> Answers { get; set; } = [];
        public int Turn { get; set; }
        /// <summary>His own conversation (CompanyPerson.Talk): there is no other page to go back to.</summary>
        public bool Own { get; init; }
        /// <summary>The offer came by itself behind a step of a chain, which waits for the answer.</summary>
        public bool Chained { get; init; }
    }

    private StoryTalk? _story;

    /// <summary>The conversation that hands in a finished step at this NPC, or what he says when its silver is missing; else his own.</summary>
    private bool OpenStory(int npc)
    {
        foreach (QuestProgress progress in Character.Quests)
        {
            if (QuestBook.TaskOf(progress) is not { DoneTalk.Count: > 0 } quest || quest.ReturnTo != npc) continue;
            if (quest.TalkAt == npc || QuestSatisfied(quest, progress))
            {
                _story = new StoryTalk { Npc = npc, Quest = quest, Offer = false, Node = "start" };
                ShowStory();
                return true;
            }
            if (quest.TooPoor.Length == 0 || Money >= quest.Fee) continue;
            SendTalk(new TalkPage { Npc = npc, Kind = "story", Heading = QuestTitle(quest), Speech = quest.TooPoor },
                [(DialogueEntry.Text, 0, quest.TooPoor), (DialogueEntry.Option, TalkMenuOption, "Back")], "(quest talk)");
            return true;
        }
        if (Companies.Person(npc) is not { Talk.Count: > 0 } person || Companies.Of(npc) is not { } company) return false;
        // like the oath: a conversation without a task behind it
        _story = new StoryTalk { Npc = npc, Quest = new QuestDefinition { Name = company.Name, OfferTalk = person.Talk }, Offer = true, Node = "start", Own = true };
        ShowStory();
        return true;
    }

    private void OfferStory(int npc, QuestDefinition quest, bool chained = false)
    {
        _story = new StoryTalk { Npc = npc, Quest = quest, Offer = true, Node = "start", Chained = chained };
        ShowStory();
    }

    /// <summary>An open step talked over with the NPC of its TalkAt.</summary>
    private void TalkOver(int npc, QuestDefinition quest)
    {
        _story = new StoryTalk { Npc = npc, Quest = quest, Offer = false, Node = "start" };
        ShowStory();
    }

    private void ShowStory()
    {
        if (_story is not { } story) return;
        List<TalkNode> talk = story.Offer ? story.Quest.OfferTalk : story.Quest.DoneTalk;
        if (talk.Find(node => node.Id == story.Node) is not { } page)
        {
            Log.Warn("Quests", $"quest {story.Quest.Id}: no page \"{story.Node}\" in its talk");
            _story = null;
            TalkMenu(story.Npc);
            return;
        }
        story.Read.Add(page.Id);
        List<TalkReply> answers = page.Answers;
        if (page.Turning > 1)
        {
            int turn = TalkTurn(page.Turning);
            answers = [.. answers.Take(page.Turning).Skip(turn), .. answers.Take(turn), .. answers.Skip(page.Turning)];
        }
        List<TalkReply> open = answers.Where(answer => Remembered(answer.When) && !story.Read.Contains(answer.To)).Take(StoryAnswers).ToList();
        story.Answers = open.Count > 0 ? open : answers.Where(answer => Remembered(answer.When)).Take(StoryAnswers).ToList();
        TalkVariant? other = page.Instead.Find(variant => Remembered(variant.When));
        string says = other?.Says ?? page.Says;
        if (other != null && other.When.StartsWith("short-", StringComparison.Ordinal) && ShortFor(other.When[6..]) is { } gate) says = Tr(says).Replace("{0}", $"{gate.Have}");
        story.Turn ^= 1;
        int first = FirstStoryOption + story.Turn * StoryAnswers;
        // what it asks for and pays, on every page where it can be taken
        bool terms = story.Offer && !story.Own && story.Answers.Any(answer => answer.To is "accept" or "done");
        QuestDefinition whole = terms ? WholeTask(story.Quest) : story.Quest;
        string plain = says;
        if (terms && !TalkPages) // the classic window has only its words
        {
            if (WholeReward(story.Quest) is { Length: > 0 } reward) plain = Tr(says) + (English ? $" Reward: {reward}." : Tr(" Reward: {0}.").Replace("{0}", reward));
            if (AdviceText(story.Quest) is { Length: > 0 } advice) plain = (plain == says ? Tr(says) : plain) + " " + advice;
        }
        var entries = new List<(DialogueEntry, int, string)> { (DialogueEntry.Text, 0, plain) };
        for (int i = 0; i < story.Answers.Count; i++) entries.Add((DialogueEntry.Option, first + i, story.Answers[i].Text));
        // his shop or service stays in reach while a conversation waits
        if (!story.Own && (!story.Offer && story.Quest.TalkAt != 0 || story.Answers.All(answer => answer.To != "leave"))) entries.Add((DialogueEntry.Option, TalkMenuOption, "Back"));
        SendTalk(new TalkPage
        {
            Npc = story.Npc, Kind = "story", Heading = QuestTitle(story.Quest), Speech = says,
            Needs = terms ? TalkNeeds(story.Quest) : [], Rewards = terms ? TalkRewards(whole) : [],
            Articles = terms ? TalkArticles(whole) : [],
            Notes = !terms ? [] : whole.Parts > 1 ? [string.Format(Tr("The reward is for the whole task, all {0} parts."), whole.Parts), .. TalkNotes(story.Quest)] : TalkNotes(story.Quest),
        }, entries, "(quest talk)");
    }

    /// <summary>An answer to the page shown last. Everything is judged again: the page, the reach, and the quest itself.</summary>
    private bool HandleStoryOption(int target, int option)
    {
        if (option == OathOption)
        {
            if (TalkingTo != target || !Context.Data.Npcs.TryGetValue(target, out NpcDefinition? keeper) || keeper.Scene != Scene || !InTalkReach(keeper.X, keeper.Z)) CloseMenu();
            else if (!OpenOath(target)) TalkMenu(target);
            return true;
        }
        if (option < FirstStoryOption || option >= FirstStoryOption + 2 * StoryAnswers) return false;
        if (_story is not { } story || story.Npc != target || TalkingTo != target) return true;
        int index = option - FirstStoryOption - story.Turn * StoryAnswers;
        if (index < 0 || index >= story.Answers.Count) return true;
        if (!Context.Data.Npcs.TryGetValue(target, out NpcDefinition? npc) || npc.Scene != Scene || !InTalkReach(npc.X, npc.Z)) { CloseMenu(); return true; }
        TalkReply answer = story.Answers[index];
        if (answer.Remember.Length > 0) story.Said.Add(answer.Remember);
        // no task waits for these words: they count from here on, however the window is closed
        if (story.Own && answer.Remember.Length > 0) Remember([answer.Remember]);
        switch (answer.To)
        {
            case "accept" when story.Offer:
                _story = null;
                AcceptQuest(target, story.Quest);
                break;
            case "done" when !story.Own:
                _story = null;
                // an offer answered in one breath: taken and handed in at once
                if (story.Offer && story.Quest.Giver == target && QuestAvailable(story.Quest))
                    Character.Quests.Add(new QuestProgress { Id = story.Quest.Id, Date = Today(), Terms = QuestProgress.CurrentTerms });
                if (Character.Quests.FirstOrDefault(p => p.Id == story.Quest.Id) is not { } progress || story.Quest.TalkAt != target && !QuestSatisfied(story.Quest, progress))
                    SystemMessage("This task is not finished yet.", SystemMessageKind.Prompt);
                else if (HandInQuest(story.Quest, progress, null))
                {
                    Remember(story.Said);
                    StartFollowers(story.Quest);
                    if (NextTalkPage(target)) break;
                }
                TalkMenu(target);
                break;
            case "let-go" or "swear" when story.Quest.OfferTalk == Companies.Find(story.Quest.Company)?.OathTalk:
                ChangeOath(story.Quest.Company, answer.To == "swear");
                break;
            case "leave":
                CloseMenu();
                if (story.Chained) GoOnWithChain(story.Quest);
                break;
            default:
                story.Node = answer.To;
                ShowStory();
                break;
        }
        return true;
    }
}
