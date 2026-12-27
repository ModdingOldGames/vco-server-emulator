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
    /// with "!" the opposite; nothing asked is always true.</summary>
    public bool Remembered(string when)
    {
        if (when.Length == 0) return true;
        if (when[0] == '!') return !Remembered(when[1..]);
        if (when[0] is 'q' or 'a' && int.TryParse(when.AsSpan(1), out int quest)) return when[0] == 'q' ? QuestCompleted(quest) : QuestActive(quest);
        return Character.StoryChoices.Contains(when);
    }

    /// <summary>One of the lines holds; a line may ask for several things at once: "q9631101&amp;!q9631111".</summary>
    public bool RememberedAny(IEnumerable<string> lines) => lines.Any(line => line.Split('&').All(Remembered));

    /// <summary>Steps that end where they are done (QuestDefinition.OnTheSpot): handed in at once, which starts what follows.</summary>
    private void FinishOnTheSpot()
    {
        foreach (QuestProgress progress in Character.Quests.ToList())
            if (QuestBook.TaskOf(progress) is { OnTheSpot: true } quest && progress.Count >= quest.Count && QuestSatisfied(quest, progress)) CompleteQuest(quest, progress);
    }

    /// <summary>What the captain is told when the last piece of a step is done.</summary>
    private string StepDone(QuestDefinition quest) => quest.OnTheSpot ? $"{QuestTitle(quest)}: done." : $"{QuestTitle(quest)}: done. Return for your reward.";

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
        => ShortOfStanding(npc) ?? (Companies.Of(npc) is { } company && Companies.Person(npc) is { } person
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
    }

    private StoryTalk? _story;

    /// <summary>The conversation that hands in a finished step at this NPC, or what he says when its silver is missing.</summary>
    private bool OpenStory(int npc)
    {
        foreach (QuestProgress progress in Character.Quests)
        {
            if (QuestBook.TaskOf(progress) is not { DoneTalk.Count: > 0 } quest || quest.ReturnTo != npc) continue;
            if (QuestSatisfied(quest, progress))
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
        return false;
    }

    private void OfferStory(int npc, QuestDefinition quest)
    {
        _story = new StoryTalk { Npc = npc, Quest = quest, Offer = true, Node = "start" };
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
        List<TalkReply> open = page.Answers.Where(answer => Remembered(answer.When) && !story.Read.Contains(answer.To)).Take(StoryAnswers).ToList();
        story.Answers = open.Count > 0 ? open : page.Answers.Where(answer => Remembered(answer.When)).Take(StoryAnswers).ToList();
        string says = page.Instead.Find(other => Remembered(other.When))?.Says ?? page.Says;
        story.Turn ^= 1;
        int first = FirstStoryOption + story.Turn * StoryAnswers;
        var entries = new List<(DialogueEntry, int, string)> { (DialogueEntry.Text, 0, says) };
        for (int i = 0; i < story.Answers.Count; i++) entries.Add((DialogueEntry.Option, first + i, story.Answers[i].Text));
        // his shop or service stays in reach while a conversation waits
        if (story.Answers.All(answer => answer.To != "leave")) entries.Add((DialogueEntry.Option, TalkMenuOption, "Back"));
        // what it asks for and pays, on every page where it can be taken
        bool terms = story.Offer && story.Answers.Any(answer => answer.To == "accept");
        SendTalk(new TalkPage
        {
            Npc = story.Npc, Kind = "story", Heading = QuestTitle(story.Quest), Speech = says,
            Needs = terms ? TalkNeeds(story.Quest) : [], Rewards = terms ? TalkRewards(story.Quest) : [],
            Articles = terms ? TalkArticles(story.Quest) : [], Notes = terms ? TalkNotes(story.Quest) : [],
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
        switch (answer.To)
        {
            case "accept" when story.Offer:
                _story = null;
                AcceptQuest(target, story.Quest);
                break;
            case "done" when !story.Offer:
                _story = null;
                if (Character.Quests.FirstOrDefault(p => p.Id == story.Quest.Id) is not { } progress || !QuestSatisfied(story.Quest, progress))
                    SystemMessage("This task is not finished yet.", SystemMessageKind.Prompt);
                else if (HandInQuest(story.Quest, progress, null))
                {
                    foreach (string word in story.Said) if (!Character.StoryChoices.Contains(word)) Character.StoryChoices.Add(word);
                    Save();
                    if (NextTalkPage(target)) break;
                }
                TalkMenu(target);
                break;
            case "let-go" or "swear" when story.Quest.OfferTalk == Companies.Find(story.Quest.Company)?.OathTalk:
                ChangeOath(story.Quest.Company, answer.To == "swear");
                break;
            case "leave":
                CloseMenu();
                break;
            default:
                story.Node = answer.To;
                ShowStory();
                break;
        }
        return true;
    }
}
