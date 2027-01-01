using System.Text.RegularExpressions;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    public const int SkillTutorOption = 7;
    public const int QuestsOption = 8;
    public const int PetOption = 9;
    /// <summary>Quest n of the quest book is offered as dialogue option FirstQuestOption + n (options are 16-bit).</summary>
    public const int FirstQuestOption = 1000;
    /// <summary>"More tasks..." on a quest list: page n is option FirstQuestPageOption + n.</summary>
    public const int FirstQuestPageOption = 30000;
    /// <summary>"Accept" on a quest's details page: quest n of the book is FirstAcceptOption + n.</summary>
    public const int FirstAcceptOption = 20000;
    /// <summary>Quests on one page of an NPC's list (a long list does not fit the dialogue window).</summary>
    public const int QuestsPerPage = 10;

    private const int ByeOption = 3;
    private const int RecordAmountColumn = 5;

    private QuestBook QuestBook => QuestBook.For(Context.Settings);

    private ClientText ClientText => ClientText.For(Context.Settings.ResourcePath);

    public bool HandleProgressOption(int target, int option)
    {
        if (option == AbandonAlliance) return CancelAlliance(target);
        switch (option)
        {
            case SkillTutorOption:
                OpenSkillTutor();
                return true;
            case QuestsOption:
                ShowQuests(target);
                return true;
            case PetOption:
                ShowPetHelp(target);
                return true;
        }
        if (HandleContent070Option(target, option)) return true;
        // Dialogue options travel as signed 16-bit numbers: tasks 1000.., Accept 20000.., pages 30000..
        if (option >= FirstAcceptOption && option < FirstQuestPageOption && option - FirstAcceptOption < QuestBook.Quests.Count)
        {
            AcceptQuest(target, QuestBook.Quests[option - FirstAcceptOption]);
            return true;
        }
        if (option >= FirstQuestPageOption && option < FirstQuestPageOption + 1000)
        {
            ShowQuests(target, option - FirstQuestPageOption);
            return true;
        }
        int index = option - FirstQuestOption;
        if (index < 0 || index >= QuestBook.Quests.Count || option >= FirstAcceptOption) return false;
        ShowQuestDetails(target, QuestBook.Quests[index]);
        return true;
    }

    public void SendProgress()
    {
        SendSkillState(clear: false);
        List<QuestDefinition> withdrawn = [.. Character.Quests.Select(progress => QuestBook.Find(progress.Id)).OfType<QuestDefinition>().Where(QuestBook.Withdrawn).DistinctBy(quest => quest.Id)];
        foreach (QuestDefinition quest in withdrawn) DropWithdrawn(quest);
        SendQuestState(clear: false);
        foreach (QuestDefinition quest in withdrawn) TellWithdrawn(quest);
        SendDiscoveries(clear: false);
        if (!Properties.ContainsKey("SeeRw_ListNum")) SetKnownProperty("SeeRw_ListNum", 0);
        if (!Properties.ContainsKey("SeeMemoryNum")) SetKnownProperty("SeeMemoryNum", 0);
    }

    /// <summary>An exchange that is no longer offered (QuestBook.Withdrawn) leaves the open tasks: it is not done, and nothing is taken for it.</summary>
    private void DropWithdrawn(QuestDefinition quest)
    {
        Character.Quests.RemoveAll(progress => progress.Id == quest.Id);
        if (Properties.Int("SeeRw_ListNum", 0) == quest.Id) WatchTask("SeeRw_ListNum", 0);
        Log.Info(Tag, $"{Name}: quest {quest.Id} ({quest.Name}) is withdrawn and closed, nothing taken");
    }

    private void TellWithdrawn(QuestDefinition quest)
        => SystemMessage($"{QuestTitle(quest)}: This exchange is no longer offered. You keep your silver and your articles.", SystemMessageKind.Prompt);

    public void SendQuestState(bool clear = true)
    {
        foreach (QuestProgress progress in Character.Quests)
        {
            QuestDefinition? quest = QuestBook.TaskOf(progress);
            if (quest == null) continue;
            int standing = StandingProgress(quest, progress);
            progress.Count = quest.Kind == QuestKind.Discovery ? standing : Math.Max(progress.Count, standing);
        }
        SendTable(ProgressTables.TaskAccepted, Character.Quests.Select(progress => new object[] { progress.Id, TaskAcceptedState(progress), progress.Date }), clear);
        SendTable(ProgressTables.TaskRecord, RecordedQuests().Select(pair => new object[]
        {
            pair.Quest.Id, pair.Quest.RecordType, 0, 0, pair.Quest.Count, pair.Progress.Count, 0, RecordTarget(pair.Quest),
        }), clear);
        SendTable(ProgressTables.TaskCompleted, Character.CompletedQuests.Select(progress => new object[] { progress.Id, progress.Date }), clear);
        SendQuestMarks();
    }

    /// <summary>Quests the NPC can give this player now.</summary>
    public IEnumerable<QuestDefinition> OfferedBy(int npc) => QuestBook.ByGiver[npc].Where(QuestAvailable);

    /// <summary>
    /// The NPC's task list: the tasks this player can take now, the most demanding first (level gate, then book order), ten
    /// to a page with "More tasks..." cycling through the pages. A pick opens the task's details (ShowQuestDetails).
    /// </summary>
    public void ShowQuests(int npc, int page = 0)
    {
        if (TalkPages) { ShowTasksPage(npc, page); return; }
        SendQuestState();
        var entries = new List<(DialogueEntry, int, string)>();
        List<QuestDefinition> offered = OfferedBy(npc).OrderByDescending(quest => quest.MinLevel).ThenBy(QuestBook.IndexOf).ToList();
        int pages = Math.Max(1, (offered.Count + QuestsPerPage - 1) / QuestsPerPage);
        page = Math.Clamp(page, 0, pages - 1);
        foreach (QuestDefinition quest in offered.Skip(page * QuestsPerPage).Take(QuestsPerPage))
        {
            int option = FirstQuestOption + QuestBook.IndexOf(quest);
            if (option < FirstAcceptOption) entries.Add((DialogueEntry.Option, option, QuestListTitle(quest)));
        }
        if (pages > 1) entries.Add((DialogueEntry.Option, FirstQuestPageOption + (page + 1) % pages, $"More tasks... (page {page + 1} of {pages})"));
        if (AllianceAssignment(npc) is { } current)
            entries.Add((DialogueEntry.Option, AbandonAlliance, $"Abandon {QuestTitle(current)}"));
        List<string> waiting = Character.Quests
            .Select(progress => QuestBook.TaskOf(progress))
            .Where(quest => quest != null && (quest.Giver == npc || quest.ReturnTo == npc))
            .Select(quest => QuestTitle(quest!))
            .ToList();
        string text = entries.Count > 0 ? "I could use a capable hand." : "I have no work for you right now.";
        if (waiting.Count > 0) text += $" Still open: {string.Join(", ", waiting)}.";
        foreach (QuestDefinition later in LockedAt(npc).Take(3)) text += $" For later: {QuestTitle(later)} ({MissingWords(later)}).";
        entries.Insert(0, (DialogueEntry.Text, 0, text));
        entries.Add((DialogueEntry.Option, ByeOption, "Goodbye"));
        Send(NpcMenuPacket(npc, entries), "(quest dialogue)");
    }

    /// <summary>A list entry: the title, with the level gate when there is one ("Mining Task (Lv 20+)").</summary>
    public string QuestListTitle(QuestDefinition quest)
        => quest.MinLevel > 0 ? $"{QuestTitle(quest)} (Lv {quest.MinLevel}{(quest.MaxLevel > 0 ? "-" + quest.MaxLevel : "+")})" : QuestTitle(quest);

    /// <summary>A task's page before it is taken: the giver's words, what is asked, the gate and the reward; Accept / Decline.</summary>
    public void ShowQuestDetails(int npc, QuestDefinition quest)
    {
        if (quest.TalkAt == npc && QuestActive(quest.Id)) { TalkOver(npc, quest); return; }
        if (TalkPages && QuestActive(quest.Id) && (quest.Giver == npc || quest.ReturnTo == npc)) { ShowRunningPage(npc, quest, accepted: false); return; }
        if (quest.Giver != npc || !QuestAvailable(quest))
        {
            string missing = quest.Giver == npc && LockedAt(npc).Contains(quest) ? MissingWords(quest) : "";
            SystemMessage(missing.Length > 0 ? $"For later: {QuestTitle(quest)} ({missing})." : "That task is not available.");
            return;
        }
        if (quest.OfferTalk.Count > 0) { OfferStory(npc, quest); return; }
        if (TalkPages) { ShowOfferPage(npc, quest); return; }
        // each piece in the player's language: no table can know the whole page
        string text = QuestOffer(quest).Trim();
        if (text.Length == 0) text = Tr(QuestTitle(quest)) + ".";
        text += English ? $" Task: {QuestObjective(quest)}." : Tr(" Task: {0}.").Replace("{0}", QuestObjective(quest, own: true));
        if (quest.MinLevel > 0 || quest.MaxLevel > 0)
        {
            // one template each: two holes side by side cannot be told apart again when the line is translated
            int least = quest.MinLevel > 0 ? quest.MinLevel : 1;
            text += quest.MaxLevel > 0 ? Tr($" Requires profession level {least}-{quest.MaxLevel}.") : Tr($" Requires profession level {least}+.");
        }
        if (QuestReward(quest, own: true) is { Length: > 0 } reward) text += English ? $" Reward: {reward}." : Tr(" Reward: {0}.").Replace("{0}", reward);
        if (quest.Tip.Length > 0) text += English ? $" Tip: {quest.Tip}" : Tr(" Tip: {0}").Replace("{0}", Tr(quest.Tip));
        if (AdviceText(quest) is { Length: > 0 } advice) text += " " + advice;
        if (quest.CooldownHours > 0) text += Tr($" Can be repeated every {quest.CooldownHours} hours.");
        else if (quest.Repeatable) text += Tr(" Can be repeated.");
        int accept = FirstAcceptOption + QuestBook.IndexOf(quest);
        Send(NpcMenuPacket(npc,
        [
            (DialogueEntry.Text, 0, text),
            (DialogueEntry.Option, accept, "Accept"),
            (DialogueEntry.Option, QuestsOption, "Decline"),
        ]), "(quest details)");
    }

    private string ItemName(string key) => Context.Data.NameOf(key);

    private string QuestSkillName(string key) => key switch
    {
        "" or "PROFESSION" => "profession",
        "SHIP_MOVE" => "ship Maneuverability",
        "TOTAL" => "total skill",
        _ => Context.Data.NameOf(key),
    };

    /// <summary>"1,400" whatever the server's culture (a Polish host wrote "1 400").</summary>
    private static string Silver(long amount) => amount.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    private static string Join(IEnumerable<string> parts)
    {
        var list = parts.Where(part => part.Length > 0).ToList();
        return list.Count <= 1 ? string.Concat(list) : string.Join(", ", list.Take(list.Count - 1)) + " and " + list[^1];
    }

    /// <summary>What the task asks for, in a few words; own: in the player's language, piece by piece.</summary>
    public string QuestObjective(QuestDefinition quest, bool own = false)
        => string.Concat(QuestObjectiveParts(quest).Select(part => own ? part.Own : part.English));

    /// <summary>A piece of an objective: in English, and in the player's language.</summary>
    private readonly record struct ObjectivePart(string English, string Own);

    /// <summary>A template of the system table filled with names. In the player's language: the whole piece as the quest tables
    /// have it ("Defeat 2 Giant."), else the translated template with the translated names in it.</summary>
    private ObjectivePart Objective(string template, params ObjectivePart[] holes)
    {
        string Fill(string text, Func<ObjectivePart, string> of)
            => Regex.Replace(text, @"\{(\d)\}", m => of(holes[m.Groups[1].Value[0] - '0']));
        string english = DialogueText(Fill(template, hole => hole.English));
        if (English) return new(english, english);
        string sentence = char.ToUpperInvariant(english[0]) + english[1..] + ".";
        string? whole = Text.Exact(english) ?? Text.Exact(sentence)?.TrimEnd('.', '。');
        if (whole == null && (holes.Length == 0 ? Text.Exact(template) : Text.TemplateText(template)) is { } local) whole = Fill(local, hole => hole.Own);
        return new(english, whole ?? Text.Translate(english));
    }

    /// <summary>A name, a number or a place in an objective.</summary>
    private ObjectivePart Named(string name) => new(name, Tr(name));

    /// <summary>A person in a sentence: "Verne the Profession Mentor", "Verne (Berufsmentor)".</summary>
    private ObjectivePart Person(int id)
    {
        if (!Context.Data.Npcs.TryGetValue(id, out NpcDefinition? npc)) return Named("the giver");
        if (English || npc.Called == npc.Shown) return Named(npc.Called);
        return new(npc.Called, Language == "zh" ? $"{Tr(npc.Shown)}（{Tr(npc.Title.Trim())}）" : $"{Tr(npc.Shown)} ({Tr(npc.Title.Trim())})");
    }

    /// <summary>"5 Goat, 3 Tiger and 1 Bear": the first amount apart, as the templates want it ("defeat {0} {1}").</summary>
    private (ObjectivePart Amount, ObjectivePart Names) Listed(IEnumerable<(int Amount, string Name)> items)
    {
        var list = items.Select(i => (Amount: Math.Max(1, i.Amount).ToString(System.Globalization.CultureInfo.InvariantCulture), i.Name)).ToList();
        if (list.Count == 0) return (Named(""), Named(""));
        IEnumerable<string> Of(Func<string, string> name) => list.Select((item, i) => i == 0 ? name(item.Name) : item.Amount + " " + name(item.Name));
        return (new(list[0].Amount, list[0].Amount), new(Join(Of(name => name)), OwnList(Of(Tr))));
    }

    /// <summary>The objective in pieces: what to do, then what comes with it (", then return to Verne the Profession Mentor").</summary>
    private List<ObjectivePart> QuestObjectiveParts(QuestDefinition quest)
    {
        ObjectivePart Amounts(string template, IEnumerable<(int, string)> items)
        {
            (ObjectivePart amount, ObjectivePart names) = Listed(items);
            return Objective(template, amount, names);
        }
        ObjectivePart count = Named(quest.Count.ToString()), coins = Named(Silver(quest.Count));
        IEnumerable<(int, string)> requires = quest.Requires.Select(i => (i.Amount, TaskArticleName(quest, i.Name)));
        var parts = new List<ObjectivePart>
        {
            quest.Kind switch
            {
                QuestKind.Kill when quest.Targets.Count > 0 => Amounts("defeat {0} {1}", quest.Targets.Select(t => (t.Amount, t.Name))),
                QuestKind.Kill => Objective("defeat {0} {1}", count, Named(quest.TargetName)),
                QuestKind.Board => Objective("board and take {0} {1}", count, Named(quest.TargetName)),
                QuestKind.Dig when quest.Item.Length > 0 => Objective("dig up {0} at the {1}", Named(ItemName(quest.Item)), Named(DigSiteName(quest))),
                QuestKind.Dig => Objective("dig at the {0}", Named(DigSiteName(quest))),
                QuestKind.Bring when quest.Requires.Count > 0 => Amounts("bring {0} {1}", requires),
                QuestKind.Bring => Objective("bring {0} {1}", count, Named(TaskArticleName(quest, quest.Item))),
                QuestKind.Sell => Objective("sell {0} {1} to {2} for more than you paid", count, Named(ItemName(quest.Item)), Person(quest.Target)),
                QuestKind.Battle => Objective("win the battle: {0}", Named(quest.TargetName)),
                QuestKind.Visit => Objective("travel to {0}", Named(quest.TargetName.Length > 0 ? quest.TargetName : ItemName(Context.Data.SceneNameKeyOf(quest.Scene)))),
                QuestKind.Discovery when quest.MoveRequired > 0 => Objective(AllianceObjective(quest)),
                QuestKind.Discovery => Objective("discover and authenticate {0}", Named(quest.TargetName)),
                QuestKind.Deliver => Objective("deliver {0} to {1}", NamedList(quest.GiveItems.Select(i => ItemName(i.Name))), Person(quest.Target)),
                QuestKind.Earn when quest.Gain => Objective("earn {0} silver coins more than you had when you took the task", coins),
                QuestKind.Earn => Objective("have {0} silver coins with you", coins),
                QuestKind.Deposit => Objective("keep at least {0} silver coins in the bank", coins),
                QuestKind.Skill => Objective("raise {0} to level {1}", Named(QuestSkillName(quest.Skill)), count),
                QuestKind.Hear => Objective("hear {0}", new ObjectivePart(Join(quest.Hear.Select(who => Person(who.Npc).English).ToList()), OwnList(quest.Hear.Select(who => Person(who.Npc).Own)))),
                QuestKind.Join => Objective("sign the book with {0}", Person(quest.Target)),
                QuestKind.Expedition => Objective("go on the expedition {0}", Named(quest.TargetName)),
                QuestKind.Rank => Objective("hold noble rank {0}", count),
                QuestKind.Learn when quest.TargetName.Length > 0 => Objective("learn {0} from a Skill Tutor", Named(QuestSkillName(quest.TargetName))),
                QuestKind.Learn => Objective("learn a skill from a Skill Tutor"),
                QuestKind.Level => Objective(quest.Skill == "TOTAL" ? "reach a total skill level of {0}" : "reach profession level {0}", count),
                _ when quest.Target != 0 && quest.Target != quest.Giver => Objective("speak with {0}", Person(quest.Target)),
                _ => Objective("report back"),
            },
        };
        if (quest.Kind == QuestKind.Kill && quest.Requires.Count > 0) parts.Add(Amounts(" and bring {0} {1}", requires));
        // a full crew does on a ship that holds fewer (751 asks for 50, the first ship holds 30)
        if (quest.Sailors > 0) parts.Add(Objective(" with {0} sailors aboard", Named(Math.Min(quest.Sailors, FleetSailorsMax).ToString())));
        if (quest.Fee > 0 && quest.Kind != QuestKind.Earn) parts.Add(Objective(" and pay {0} silver coins", Named(Silver(quest.Fee))));
        if (quest.ExactSilver > 0) parts.Add(Objective(", with exactly {0} silver coins in your purse", Named(Silver(quest.ExactSilver))));
        if (quest.ReturnTo != 0 && quest.ReturnTo != quest.Target && quest.Kind is not (QuestKind.Talk or QuestKind.Deliver))
            parts.Add(Objective(", then return to {0}", Person(quest.ReturnTo)));
        return parts;
    }

    private ObjectivePart NamedList(IEnumerable<string> names)
    {
        var list = names.ToList();
        return new(Join(list), OwnList(list.Select(Tr)));
    }

    /// <summary>A list in the player's language, with commas only: no table has the English "and".</summary>
    private string OwnList(IEnumerable<string> parts) => English ? Join(parts) : string.Join(Language == "zh" ? "、" : ", ", parts);

    /// <summary>The reward in words ("8,000 silver, 200,000 profession EXP, 1 Swamp map"); own: each part in the player's
    /// language (no table can know the whole list), else in English.</summary>
    public string QuestReward(QuestDefinition quest, bool own = false)
    {
        string Said(string part) => own ? Text.Translate(part) : part;
        var parts = new List<string>();
        if (quest.Gold > 0) parts.Add($"{Silver(quest.Gold)} silver");
        // the skill inside the part is a word of its own: "4,000,000 EXP in Redegewandtheit"
        string Exp(long amount, string skill) => own && !Text.IsEnglish && QuestSkillName(skill) is var name && name != "profession"
            ? $"{Silver(amount)} EXP in {Said(name)}" : $"{Silver(amount)} {QuestSkillName(skill)} EXP";
        if (quest.Experience > 0) parts.Add(Exp(quest.Experience, quest.Skill));
        foreach ((string skill, int amount) in quest.SkillRewards)
            if (amount > 0) parts.Add(Exp(amount, skill));
        // an article that asks for two skills says so before it is earned (the Voyage Log and the classic window have no tooltip)
        string Asks(string item) => ItemCatalog.RequiredSkills(item) is [var one, var two]
            ? " " + Said("(needs {0} {1} and {2} {3})").Replace("{0}", Said(QuestSkillName(one.Skill))).Replace("{1}", one.Level.ToString())
                .Replace("{2}", Said(QuestSkillName(two.Skill))).Replace("{3}", two.Level.ToString()) : "";
        bool marked = quest.RewardItems.Any(item => item.Choice);
        List<QuestItem> articles = ItemsAlreadyGiven(quest) ? [] : quest.RewardItems;
        List<QuestItem> options = quest.RewardChoice ? articles.Where(item => !marked || item.Choice).ToList() : [];
        foreach (QuestItem item in articles.Except(options)) parts.Add($"{Math.Max(1, item.Amount)} {Said(ItemName(item.Name))}{Asks(item.Name)}");
        if (options.Count > 0) parts.Add($"{Said("one of:")} {string.Join(" / ", options.Select(item => Said(ItemName(item.Name))))}");
        if (articles.Count > 0 && quest.ItemsOnce) parts[^1] += " " + Said("(the first time only)");
        foreach ((string nation, int amount) in QuestAmity(quest)) parts.Add($"{amount:+#;-#} amity with {nation}");
        if (quest.RewardTitle.Length > 0) parts.Add($"title: {ItemName(quest.RewardTitle)}");
        if (quest.Reputation > 0) parts.Add($"{quest.Reputation} reputation");
        if (quest.BagSlots > 0) parts.Add($"{quest.BagSlots} more slots in every bag tab");
        if (Context.Data.Buffs.Find(quest.RewardBuff) is { } buff) parts.Add($"{BuffName(buff)} for one hour");
        parts.AddRange(CompanyRewards(quest));
        return DialogueText(own && !Text.IsEnglish ? string.Join(", ", parts.Select(Said)) : Join(parts));
    }

    /// <summary>An ItemsOnce task this character has finished before: its articles are not handed out again.</summary>
    private bool ItemsAlreadyGiven(QuestDefinition quest) => quest.ItemsOnce && Character.CompletedQuests.Any(done => done.Id == quest.Id);

    /// <summary>The amity a quest's reward gives, by nation (quest-amity.json, else its Amity to the giver's nation).</summary>
    public IReadOnlyList<(string Nation, int Amount)> QuestAmity(QuestDefinition quest)
    {
        string giverNation = NationOfScene(Context.Data.Npcs.TryGetValue(quest.Giver, out NpcDefinition? giver) ? giver.Scene : Scene);
        if (giverNation.Length == 0) giverNation = Nation;
        return QuestAmityTable.For(Context.Settings).Credits(quest, giverNation);
    }

    public void AcceptQuest(int npc, QuestDefinition quest)
    {
        if (quest.Giver != npc || !QuestAvailable(quest))
        {
            SystemMessage("That task is not available.");
            return;
        }
        if (quest.MoveRequired > 0 && !RoomForAllianceItems(quest.GiveItems)) return;
        StartQuest(quest);
        if (TalkPages && TalkingTo == npc) { ShowRunningPage(npc, quest, accepted: true); return; }
        Send(NpcMenuPacket(npc,
        [
            (DialogueEntry.Text, 0, QuestOffer(quest)),
            (DialogueEntry.Option, ByeOption, "Goodbye"),
        ]), "(quest dialogue)");
    }

    /// <summary>Puts a quest in the journal (no giver check: questline follow-ups and the prologue use it too).</summary>
    public void StartQuest(QuestDefinition quest, bool quiet = false)
    {
        if (Character.Quests.Any(progress => progress.Id == quest.Id)) return;
        Character.DroppedStories.Remove(quest.Id);
        var progress = new QuestProgress { Id = quest.Id, Date = Today(), Terms = QuestProgress.CurrentTerms, Wealth = quest.Gain ? (long)Money + Character.Bank : 0,
            ReadyAt = quest.WaitDays > 0 ? GameClock.UnixSeconds + QuestWaitSeconds(quest) : 0 };
        Character.Quests.Add(progress);
        if (!quiet) Send(UiPackets.Custom("NewTaskFlash"), "(task accepted)");   // the Logbook button flashes for a new task
        foreach (QuestItem item in quest.GiveItems)
            if (!ReceiveUncapped(item.Name, Context.Data.PhotoOf(item.Name), Math.Max(1, item.Amount), "(task item)"))
                SystemMessage("Your bag is full: make room and ask again for the task item.");
        // only a run that begins from here on counts (ExpeditionEnded); on a finished task the field is the day it was done
        if (quest.Kind == QuestKind.Expedition) progress.At = GameClock.UnixSeconds;
        progress.Count = StandingProgress(quest, progress);
        Save();
        SendQuestState();
        if (!quiet) SystemMessage($"Task accepted: {QuestTitle(quest)}.", SystemMessageKind.Prompt);
        TellBoardNeeds(quest);
        Log.Info(Tag, $"{Name} accepts quest {quest.Id} ({quest.Name})");
        if (quest.Company.Length > 0) RoomStates.StoryPeople(this);
        if (quest.TravelTo != 0 && quest.TravelTo != Scene && Context.Data.Scenes.Exists(quest.TravelTo))
        {
            ForceLand = false;
            Travel(quest.TravelTo);
        }
    }

    /// <summary>Starts the original prologue: the practice deck (scene 1900002) and its first task.</summary>
    public void StartPrologue()
    {
        const int deck = 1900002, first = 24100;
        if (!Context.Data.Scenes.Exists(deck) || QuestBook.Find(first) is not { } quest)
        {
            SystemMessage("The prologue is not available.");
            return;
        }
        ForceLand = true;
        Travel(deck);
        ForceLand = false;
        if (QuestAvailable(quest)) StartQuest(quest);
    }

    public void OnMonsterKilled(int monsterId)
    {
        Context.Data.Monsters.TryGetValue(monsterId, out MonsterDefinition? killed);
        if (killed != null)
        {
            RecordFieldwork(killed.Scene, "wildlife");
            AllianceKill(killed.Name);
        }
        // the trophy first: the kill then says "done", not that the trophy is missing
        if (killed != null) RollQuestDrops(killed);
        CountKill(monsterId, killed?.Name ?? "");
    }

    /// <summary>The level a Level step counts: the total of all skill levels ("TOTAL") or the profession level.</summary>
    private int QuestLevel(QuestDefinition quest) => quest.Skill == "TOTAL" ? TotalSkillLevel : ProfessionLevel;

    /// <summary>
    /// Level and skill steps follow the character (called when stats are refreshed, e.g. after a level-up): progress is
    /// reported and a reached level says so once.
    /// </summary>
    public void RefreshLevelQuests()
    {
        if (!InWorld) return;
        var recorded = RecordedQuests().ToList();
        for (int row = 0; row < recorded.Count; row++)
        {
            (QuestDefinition quest, QuestProgress progress) = recorded[row];
            if (quest.Kind is not (QuestKind.Level or QuestKind.Skill)) continue;
            int standing = StandingProgress(quest, progress);
            if (standing == progress.Count) continue;
            bool reached = standing >= quest.Count && progress.Count < quest.Count;
            progress.Count = standing;
            ReportProgress(row, standing);
            if (reached) SystemMessage(StepEnd(quest, progress), SystemMessageKind.Prompt);
        }
        RefreshQuestMarks();
    }

    /// <summary>Open steps whose article drops from this monster (its scene among the drop's scenes, or any land monster; or that one
    /// monster by name): Bring steps, and the trophy a Kill step wants to see. Each of the party who needs it gets his own.</summary>
    private void RollQuestDrops(MonsterDefinition monster)
    {
        foreach (QuestProgress progress in Character.Quests.ToList())
        {
            if (QuestBook.TaskOf(progress) is not { Kind: QuestKind.Bring or QuestKind.Kill, Drops.Count: > 0 } quest) continue;
            foreach (QuestDrop drop in quest.Drops)
            {
                if (drop.Scenes.Count > 0 && !drop.Scenes.Contains(monster.Scene)) continue;
                if (drop.Monster.Length > 0 && !DroppedBy(drop, monster)) continue;
                int wanted = quest.Requires.Count > 0
                    ? quest.Requires.Where(item => item.Name == drop.Item).Select(item => Math.Max(1, item.Amount)).DefaultIfEmpty(0).Max()
                    : quest.Item == drop.Item ? quest.Count : 0;
                if (Owned(drop.Item) >= wanted || !CombatRules.Chance(Math.Clamp(drop.ChancePercent, 0, 100))) continue;
                if (!ReceiveUncapped(drop.Item, Context.Data.PhotoOf(drop.Item), 1, "(task article)"))
                {
                    // no room: a trophy one waits an hour for lies with the spoils until there is some
                    if (drop.Monster.Length > 0) AddSpoil(monster, drop.Item);
                    continue;
                }
                AnnounceGain(drop.Item, 1);
                if (quest.Kind == QuestKind.Bring) progress.Count = StandingProgress(quest, progress); // a Kill step counts its kills
            }
        }
    }

    private static bool DroppedBy(QuestDrop drop, MonsterDefinition monster)
        => drop.Monster.Length == 0 || OpenVCO.Bots.Knowledge.TargetNames.SameCreature(drop.Monster, monster.Name);

    /// <summary>This kill hands the article over as a sure trophy (RollQuestDrops), so the spoils hold no second one.</summary>
    private bool SureTrophy(MonsterDefinition monster, string item)
        => Character.Quests.Any(progress => QuestBook.TaskOf(progress) is { Kind: QuestKind.Bring or QuestKind.Kill } quest
            && quest.Drops.Any(d => d.Item == item && d.Monster.Length > 0 && d.ChancePercent >= 100 && DroppedBy(d, monster) && (d.Scenes.Count == 0 || d.Scenes.Contains(monster.Scene)))
            && quest.Requires.Any(r => r.Name == item && Owned(item) < Math.Max(1, r.Amount)));

    public void OnSeaNpcSunk(string name) => CountKill(0, name);

    /// <summary>Board quests: a deck fight won against an NPC ship (BoardingDirectory.End: its captain beaten or its wheel
    /// smashed), for the captain and his party in the sea copy, like the deck captain's kill credit.</summary>
    public void OnBoardingWon(string ship)
    {
        foreach (ClientSession mate in PartyRecipients()) mate.CountBoarding(ship);
        Log.Info(Tag, $"{Name} wins the boarding of the {ship}");
    }

    /// <summary>Battle quests: a quest battle at sea won (SeaWorld.QuestBattles: its ships that must fall are gone), for the
    /// captain and his party in the sea copy, counted like a boarding.</summary>
    public void OnBattleWon(string battle)
    {
        foreach (ClientSession mate in PartyRecipients()) mate.CountBoarding(battle, QuestKind.Battle);
        Log.Info(Tag, $"{Name} wins the battle: {battle}");
    }

    /// <summary>The names of the open Battle and Board steps (the quest battles of data/game/sea-battles.json answer them).</summary>
    public IEnumerable<string> OpenBattleTargets()
    {
        foreach ((QuestDefinition quest, QuestProgress progress) in RecordedQuests())
            if (quest.Kind is QuestKind.Battle or QuestKind.Board && progress.Count < Math.Max(1, quest.Count) && quest.TargetName.Length > 0)
                yield return quest.TargetName;
    }

    private void CountBoarding(string ship, QuestKind kind = QuestKind.Board)
    {
        var recorded = RecordedQuests().ToList();
        bool changed = false;
        for (int row = 0; row < recorded.Count; row++)
        {
            (QuestDefinition quest, QuestProgress progress) = recorded[row];
            if (quest.Kind != kind || progress.Count >= quest.Count || !NameMatches(quest.TargetName, ship)) continue;
            progress.Count++;
            ReportProgress(row, progress.Count);
            SystemMessage(progress.Count >= quest.Count ? StepEnd(quest, progress)
                : $"{progress.Count}/{quest.Count} ships taken: {QuestTitle(quest)}.", SystemMessageKind.Prompt);
            changed = true;
        }
        if (!changed) return;
        RefreshQuestMarks();
        Save();
        FinishOnTheSpot();
    }

    /// <summary>"marked spot in Lisbon Suburb": a Dig quest's place, as its objective, journal link and tracker name it.</summary>
    public string DigSiteName(QuestDefinition quest)
    {
        if (!Treasures.Spots.TryGetValue(quest.Spot, out TreasureSpot? spot)) return "marked spot";
        string key = Context.Data.SceneNameKeyOf(spot.Scene);
        string place = key.Length > 0 ? Context.Data.NameOf(key) : "";
        return place.Length > 0 && place != key ? $"marked spot in {place}" : "marked spot";
    }

    /// <summary>Dig quests open now whose cross lies in this scene (the land Explore skill digs them like a map's).</summary>
    internal IEnumerable<(QuestDefinition Quest, QuestProgress Progress, TreasureSpot Spot)> OpenDigs()
    {
        foreach ((QuestDefinition quest, QuestProgress progress) in RecordedQuests())
            if (quest.Kind == QuestKind.Dig && progress.Count < quest.Count && Treasures.Spots.TryGetValue(quest.Spot, out TreasureSpot? spot) && spot.Scene == Scene)
                yield return (quest, progress, spot);
    }

    /// <summary>The dig at a Dig quest's cross: its guardians wake first (a guarded spot, once per quest), then the find (the
    /// quest's article, if it names one) goes into the bag and the step is done.</summary>
    internal void DigForQuest(QuestDefinition quest, QuestProgress progress, TreasureSpot spot)
    {
        progress.Counts ??= [];
        if (spot.Guarded)
        {
            if (progress.Counts.GetValueOrDefault("guardians") == 0)
            {
                progress.Counts["guardians"] = 1;
                Save();
                if (Context.World.WakeTreasureGuardians(spot, Copy, this) > 0)
                {
                    SystemMessage("The ground trembles: the treasure's guardians rise to defend it!", SystemMessageKind.Battle);
                    return;
                }
            }
            if (Context.World.TreasureGuardiansAlive(spot, Copy) > 0)
            {
                SystemMessage("The guardians stand over the treasure: defeat them first.", SystemMessageKind.Prompt);
                return;
            }
        }
        if (quest.Item.Length > 0)
        {
            if (!HasRoomFor(quest.Item))
            {
                SystemMessage("You found it, but your bag is full.", SystemMessageKind.Prompt);
                return;
            }
            if (!ReceiveUncapped(quest.Item, Context.Data.PhotoOf(quest.Item), 1, "(dug up)")) return;
            AnnounceGain(quest.Item, 1);
        }
        progress.Count = quest.Count;
        int row = RecordedQuests().ToList().FindIndex(p => p.Progress == progress);
        if (row >= 0) ReportProgress(row, progress.Count);
        SystemMessage(quest.OnTheSpot ? $"{QuestTitle(quest)}: you dig it up." : $"{QuestTitle(quest)}: you dig it up. Return for your reward.", SystemMessageKind.Prompt);
        RefreshQuestMarks();
        Save();
        Log.Info(Tag, $"{Name} digs up quest {quest.Id}'s find at treasure spot {spot.Id}");
        FinishOnTheSpot();
    }

    /// <summary>Learn quests: a lesson bought from a Skill Tutor (a new skill or a stunt level) counts.</summary>
    public void OnLessonTaken(string key)
    {
        var recorded = RecordedQuests().ToList();
        bool changed = false;
        for (int row = 0; row < recorded.Count; row++)
        {
            (QuestDefinition quest, QuestProgress progress) = recorded[row];
            if (quest.Kind != QuestKind.Learn || progress.Count >= quest.Count || (quest.TargetName.Length > 0 && quest.TargetName != key)) continue;
            progress.Count++;
            ReportProgress(row, progress.Count);
            if (progress.Count >= quest.Count) SystemMessage(StepEnd(quest, progress), SystemMessageKind.Prompt);
            changed = true;
        }
        if (!changed) return;
        RefreshQuestMarks();
        Save();
    }

    /// <summary>Visit quests: entering the scene counts.</summary>
    public void OnSceneVisited(int scene)
    {
        RecordCityVisit(scene);
        DeedScene(scene);
        var recorded = RecordedQuests().ToList();
        bool changed = false;
        for (int row = 0; row < recorded.Count; row++)
        {
            (QuestDefinition quest, QuestProgress progress) = recorded[row];
            if (quest.Kind != QuestKind.Visit || progress.Count >= quest.Count || quest.Scene != scene) continue;
            progress.Count = quest.Count;
            ReportProgress(row, progress.Count);
            SystemMessage(StepEnd(quest, progress), SystemMessageKind.Prompt);
            changed = true;
        }
        if (!changed) return;
        Save();
        FinishOnTheSpot();
    }

    private bool QuestHunts(QuestDefinition quest, int monsterId, string name)
    {
        if (monsterId != 0 && quest.Target == monsterId) return true;
        if (name.Length == 0) return false;
        string wanted = Context.Data.Monsters.TryGetValue(quest.Target, out MonsterDefinition? target) ? target.Name : quest.TargetName;
        return NameMatches(wanted, name);
    }

    /// <summary>A quest's target name against a killed monster or sunk ship: equal, or the ship's full name holds it (0.70 texts
    /// say "Falcon Armed Ship" for the "Cape of Good Hope Falcon Armed Ship").</summary>
    private static bool NameMatches(string wanted, string name) => QuestNames.Matches(wanted, name);

    /// <summary>A ship a company's open task asks for, by that task's words.</summary>
    public bool CompanyShip(string wanted) => RecordedQuests().Any(row => row.Quest.Company.Length > 0
        && (row.Quest.TargetName == wanted || row.Quest.Targets.Any(target => target.Name == wanted)));

    /// <summary>The names the unfinished hunts in the captain's journal still ask for (SeaWorld.QuestShipFor looks for pirate
    /// ships among them).</summary>
    public IEnumerable<string> OpenShipTargets()
    {
        foreach ((QuestDefinition quest, QuestProgress progress) in RecordedQuests())
        {
            if (quest.Kind is not (QuestKind.Kill or QuestKind.Board) || progress.Count >= quest.Count) continue;
            if (quest.Targets.Count == 0)
            {
                if (quest.TargetName.Contains("Ship", StringComparison.OrdinalIgnoreCase)) yield return quest.TargetName;
                continue;
            }
            foreach (QuestItem target in quest.Targets)
                if (target.Name.Contains("Ship", StringComparison.OrdinalIgnoreCase)
                    && (progress.Counts?.GetValueOrDefault(target.Name) ?? 0) < Math.Max(1, target.Amount)) yield return target.Name;
        }
    }

    private void CountKill(int monsterId, string name)
    {
        var recorded = RecordedQuests().ToList();
        for (int row = 0; row < recorded.Count; row++)
        {
            (QuestDefinition quest, QuestProgress progress) = recorded[row];
            if (quest.Kind != QuestKind.Kill || progress.Count >= quest.Count) continue;
            if (monsterId != 0 && Context.Data.Monsters.TryGetValue(monsterId, out MonsterDefinition? fallen) && !fallen.CountsFor(quest.Id)) continue;
            if (quest.Targets.Count > 0)
            {
                // the target that names it best, also when that one is full: a Viking Lord is no "Viking" (quest 849)
                List<string> meant = QuestNames.Best(quest, name);
                QuestItem? hit = quest.Targets.FirstOrDefault(t => meant.Contains(t.Name)
                    && (progress.Counts?.GetValueOrDefault(t.Name) ?? 0) < Math.Max(1, t.Amount));
                if (hit == null) continue;
                progress.Counts ??= [];
                progress.Counts[hit.Name] = progress.Counts.GetValueOrDefault(hit.Name) + 1;
            }
            else if (!QuestHunts(quest, monsterId, name)) continue;
            progress.Count++;
            ReportProgress(row, progress.Count);
            if (progress.Count >= quest.Count)
                SystemMessage(StepEnd(quest, progress), SystemMessageKind.Prompt);
        }
        Save();
        FinishOnTheSpot();
    }

    public void OnNpcTalked(int npcId)
    {
        AdvanceAlliance(npcId);
        var recorded = RecordedQuests().ToList();
        for (int row = 0; row < recorded.Count; row++)
        {
            (QuestDefinition quest, QuestProgress progress) = recorded[row];
            if (quest.Kind is QuestKind.Kill or QuestKind.Visit) continue;
            int standing = StandingProgress(quest, progress);
            if (standing == progress.Count) continue;
            progress.Count = standing;
            ReportProgress(row, standing);
        }
        DeliverPart(npcId);
        foreach (QuestProgress progress in Character.Quests.ToList())
        {
            QuestDefinition? quest = QuestBook.TaskOf(progress);
            if (quest == null || quest.ReturnTo != npcId || !QuestSatisfied(quest, progress)) continue;
            // the new window asks which article it shall be (ClientSession.TalkPage)
            if (quest.DoneTalk.Count > 0 || ChoosesReward(quest) || AsksForFee(quest)) continue;
            CompleteQuest(quest, progress);
        }
        _feesDeclined.Clear();
        AskNextFee(npcId);
    }

    /// <summary>
    /// A Bring quest for trade goods or provisions that can be handed in over several trips (EconomyRules.PartialQuestDelivery).
    /// They ride in the ship's hold, which never passes Loading Capacity (SHIP-10): 0.70 asks up to 1,000 Provisions (751) or
    /// 200 x 100-weight goods (74203), more than any hold carries at once, so they are handed in trip by trip.
    /// </summary>
    public bool CarryingQuest(QuestDefinition quest)
        => Rule.Economy.PartialQuestDelivery && quest.Kind == QuestKind.Bring && quest.Requires.Count == 0 && quest.Count > 1
           && quest.Item.Length > 0 && InHold(new ItemStack { Name = quest.Item });

    /// <summary>
    /// A Bring quest that asks for more unstackable articles than the bag holds at once (0.70 85702 "Capability Test": 10 each
    /// of three Kryss, 30 weapons against an 18-slot bag). The 0.70 journal only says "make" them; how its server took them
    /// is not known (counted against the 18 slots every character has, so a grown bag loses no part handed in), so they are handed in over several visits like the carrying quests (EconomyRules.PartialQuestDelivery),
    /// counted per article in QuestProgress.Counts [server: makes the quest completable].
    /// </summary>
    public bool OversizeQuest(QuestDefinition quest)
        => Rule.Economy.PartialQuestDelivery && quest.Kind is QuestKind.Bring or QuestKind.Kill or QuestKind.Discovery && quest.Requires.Count > 0
           && (quest.Requires.Sum(item => Unstackable(item.Name) ? Math.Max(1, item.Amount) : 1) > ViewId.BagBaseSlots
               // goods and provisions ride in the hold (Loading Capacity): handed in trip by trip like the carrying quests
               // (a Kill step's goods too: 745 asks 10 Wool of weight 30, the whole hold of a novice's ship)
               // and one each of many goods: 65102 asks for nine, 335 loads together
               || quest.Requires.Where(item => InHold(new ItemStack { Name = item.Name })).Sum(item => Math.Max(1, item.Amount)) > 1);

    /// <summary>Articles of an oversize quest (OversizeQuest) already handed in.</summary>
    private static int Handed(QuestProgress? progress, string item) => progress?.Counts?.GetValueOrDefault(item) ?? 0;

    /// <summary>How many of an article the quest has: carried or aboard (QuestHeld) and, handed in by parts, already with the giver.</summary>
    private int ArticlesHeld(QuestDefinition quest, QuestProgress? progress, QuestItem item)
        // a guild order takes what lies on the pages, not the figurehead on the ship's bow (75303 asks for five)
        => (quest.Category == "Merchant" ? Owned(item.Name) : QuestHeld(item.Name)) + (OversizeQuest(quest) ? Handed(progress, item.Name) : 0);

    /// <summary>
    /// Talking to the NPC of a carrying quest without the whole amount hands in what is aboard (the rest of the quest stays
    /// open); with enough aboard the quest completes as before (CompleteQuest takes only what is still owed).
    /// </summary>
    private void DeliverPart(int npcId)
    {
        var recorded = RecordedQuests().ToList();
        bool changed = false;
        for (int row = 0; row < recorded.Count; row++)
        {
            (QuestDefinition quest, QuestProgress progress) = recorded[row];
            if (quest.ReturnTo != npcId || QuestSatisfied(quest, progress)) continue;
            // all is there but the large sum: the goods stay with him until he pays (AsksForFee)
            if (AsksForFee(quest) && Money < quest.Fee && QuestSatisfied(quest, progress, anyPurse: true))
            {
                SystemMessage(FeeShort(quest), SystemMessageKind.Prompt);
                continue;
            }
            if (OversizeQuest(quest))
            {
                var parts = new List<string>();
                foreach (QuestItem item in quest.Requires)
                {
                    int still = Math.Max(1, item.Amount) - Handed(progress, item.Name), held = Owned(item.Name);
                    if (still <= 0 || held <= 0) continue;
                    int part = Math.Min(still, held);
                    TakeOwned(item.Name, part, "(task item handed in)");
                    progress.Counts ??= [];
                    progress.Counts[item.Name] = Handed(progress, item.Name) + part;
                    parts.Add($"{part} x {ItemLabel(item.Name)} ({progress.Counts[item.Name]}/{Math.Max(1, item.Amount)})");
                }
                if (parts.Count == 0) continue;
                // a Kill step's Count is its kills: only a Bring step counts its articles there
                if (quest.Kind != QuestKind.Kill)
                {
                    progress.Count = StandingProgress(quest, progress);
                    ReportProgress(row, progress.Count);
                }
                SystemMessage($"{QuestTitle(quest)}: you hand over {string.Join(", ", parts)}.", SystemMessageKind.Prompt);
                Log.Info(Tag, $"{Name} hands in part of quest {quest.Id}: {string.Join(", ", parts)}");
                changed = true;
                continue;
            }
            if (!CarryingQuest(quest)) continue;
            int owed = quest.Count - progress.Delivered, aboard = Owned(quest.Item);
            if (owed <= 0 || aboard <= 0) continue;
            int handed = Math.Min(owed, aboard);
            TakeOwned(quest.Item, handed, "(task goods delivered)");
            progress.Delivered += handed;
            progress.Count = progress.Delivered;
            ReportProgress(row, progress.Count);
            SystemMessage($"{QuestTitle(quest)}: you hand over {handed} x {ItemLabel(quest.Item)} ({progress.Delivered}/{quest.Count} delivered).", SystemMessageKind.Prompt);
            Log.Info(Tag, $"{Name} delivers {handed} x {quest.Item} for quest {quest.Id} ({progress.Delivered}/{quest.Count})");
            changed = true;
        }
        if (changed) Save();
    }

    public void WatchTask(string property, int id)
    {
        if (property is "SeeRw_ListNum" or "SeeMemoryNum") SetKnownProperty(property, id);
    }

    public bool QuestActive(int id) => Character.Quests.Any(progress => progress.Id == id);

    public bool QuestCompleted(int id) => Character.CompletedQuests.Any(progress => progress.Id == id);

    private bool QuestOpen(QuestDefinition quest)
        => !QuestActive(quest.Id) && (quest.Repeatable || !QuestCompleted(quest.Id) || CooledDown(quest));

    /// <summary>Daily / 8-hour quests: completed long enough ago to be taken again.</summary>
    private bool CooledDown(QuestDefinition quest)
    {
        if (quest.CooldownHours <= 0) return false;
        QuestProgress? done = Character.CompletedQuests.FirstOrDefault(progress => progress.Id == quest.Id);
        return done == null || GameClock.UnixSeconds - done.At >= quest.CooldownHours * 3600L;
    }

    /// <summary>"PROFESSION" (0.70 "Profession Exp") goes to the vocation; any other key to that skill.</summary>
    private void GainQuestExperience(string skill, long amount)
    {
        if (skill == "SHIP_MOVE") GainShipExperience(ShipAttribute.Move, amount);
        else if (skill == "PROFESSION") GainVocationExperience(amount);
        else GainSkillExperience(skill, amount);
    }

    /// <summary>The 0.70 "profession level": the vocation level (ClientSession.Vocation.cs; docs/systems-070.md).</summary>
    public int ProfessionLevel => VocationLevel;

    /// <summary>
    /// Not taken, not done (unless repeatable), its place in the chain reached (QuestBook.StepReached), level and skill
    /// minimums met. The one rule for what an NPC offers (OfferedBy) and for the quest marks (ClientSession.QuestMarks).
    /// </summary>
    public bool QuestAvailable(QuestDefinition quest) => QuestAvailable(quest, lockedToo: false);

    private bool QuestAvailable(QuestDefinition quest, bool lockedToo)
    {
        if (!QuestOpen(quest) || QuestBook.IsHidden(quest.Id) || !CompanyAllows(quest) || !Remembered(quest.When)) return false;
        if (quest.After != 0 && !QuestCompleted(quest.After) && (quest.OrLevel <= 0 || ProfessionLevel < quest.OrLevel)) return false;
        if (quest.Follows != 0 && !QuestCompleted(quest.Follows)) return false;
        if (quest.StepOf != 0 && QuestActive(quest.StepOf)) return false;
        if (quest.MoveRequired > 0 && (ActiveShip.LevelMove < quest.MoveRequired ||
            Character.Quests.Any(p => QuestBook.TaskOf(p)?.MoveRequired > 0) ||
            (quest.AllianceGroup.Length > 0 && Character.CompletedQuests.Any(p =>
                QuestBook.Find(p.Id)?.AllianceGroup == quest.AllianceGroup)))) return false;
        if (quest.Event.Length > 0 && !EventActive(quest.Event)) return false;
        if (!QuestBook.LevelWindowOpen(quest, ProfessionLevel, QuestCompleted)) return false;
        if (!QuestBook.StepReached(quest, QuestCompleted)) return false;
        return lockedToo || MissingSkills(quest).Count == 0;
    }

    private int GateLevel(string key) => key.StartsWith("US_", StringComparison.Ordinal) ? Math.Max(1, UniqueSkillLevel(key)) : SkillLevel(key);

    private List<(string Key, int Have, int Want)> MissingSkills(QuestDefinition quest)
        => QuestBook.SkillGates(quest, GateLevel).Where(gate => gate.Have < gate.Want).ToList();

    /// <summary>The Ares tasks an NPC would give this captain if only his skills were higher: listed with what is missing.</summary>
    public IEnumerable<QuestDefinition> LockedAt(int npc)
        => QuestBook.ByGiver[npc].Where(quest => (quest.Category == "Ares" || quest.Company.Length > 0) && MissingSkills(quest).Count > 0 && QuestAvailable(quest, lockedToo: true));

    /// <summary>What is missing for a task, in words ("needs Sea Battle 31 and a weapon skill of 31").</summary>
    public string MissingWords(QuestDefinition quest)
    {
        var missing = MissingSkills(quest);
        if (quest.Company.Length > 0) return "needs " + string.Join(", ", missing.Select(gate => $"{(gate.Key.Length == 0 ? "Weapon skill" : QuestSkillName(gate.Key))} {gate.Want}"));
        int sea = missing.FirstOrDefault(gate => gate.Key == "SKILL_SEABATTLE").Want, weapon = missing.FirstOrDefault(gate => gate.Key.Length == 0).Want;
        if (sea > 0 && weapon > 0) return $"needs Sea Battle {sea} and a weapon skill of {weapon}";
        if (sea > 0) return $"needs Sea Battle {sea}";
        return weapon == 1 ? "learn a weapon skill first" : weapon > 0 ? $"needs a weapon skill of {weapon}" : "";
    }

    /// <summary>Real seconds a step has to wait: its game days by the server's clock (24 minutes each).</summary>
    public long QuestWaitSeconds(QuestDefinition quest) => quest.WaitDays * 24L * Rule.Clock.HourSeconds;

    /// <summary>Real seconds until the step can be handed in; 0 when it can.</summary>
    public static long QuestWaitLeft(QuestProgress progress) => Math.Max(0, progress.ReadyAt - GameClock.UnixSeconds);

    /// <summary>"Come back in 34 minutes." for a step that is still waiting.</summary>
    public static string WaitWords(long seconds)
    {
        long minutes = (seconds + 59) / 60;
        if (seconds < 60) return "Come back in less than a minute.";
        if (minutes < 60) return minutes == 1 ? "Come back in 1 minute." : $"Come back in {minutes} minutes.";
        return minutes % 60 == 0 ? $"Come back in {minutes / 60} h." : $"Come back in {minutes / 60} h {minutes % 60} min.";
    }

    /// <summary>The words of an NPC who is asked too early: the first of his steps that still waits, or "".</summary>
    private string TooEarly(int npc)
        => Character.Quests.Select(progress => (Quest: QuestBook.TaskOf(progress), Left: QuestWaitLeft(progress)))
            .Where(step => step.Left > 0 && step.Quest?.ReturnTo == npc).OrderBy(step => step.Left)
            .Select(step => WaitWords(step.Left)).FirstOrDefault() ?? "";

    private IEnumerable<(QuestDefinition Quest, QuestProgress Progress)> RecordedQuests()
    {
        foreach (QuestProgress progress in Character.Quests)
        {
            QuestDefinition? quest = QuestBook.TaskOf(progress);
            if (quest != null && quest.Recorded) yield return (quest, progress);
        }
    }

    /// <summary>Progress that follows from the character's state (items carried, silver, skill level, rank).</summary>
    private int StandingProgress(QuestDefinition quest, QuestProgress progress) => quest.Kind switch
    {
        QuestKind.Bring when CarryingQuest(quest) => Math.Min(quest.Count, progress.Delivered),
        QuestKind.Bring => Carried(quest, progress),
        QuestKind.Earn when quest.Gain => (int)Math.Clamp((long)Money + Character.Bank - progress.Wealth, 0L, quest.Count),
        QuestKind.Earn => (int)Math.Min(quest.Count, Money),
        QuestKind.Deposit => (int)Math.Min(quest.Count, Character.Bank),
        QuestKind.Skill => Math.Min(quest.Count, quest.Skill.StartsWith("US_", StringComparison.Ordinal) ? UniqueSkillLevel(quest.Skill) : SkillLevel(quest.Skill)),
        QuestKind.Level => Math.Min(quest.Count, QuestLevel(quest)),
        QuestKind.Rank => Math.Min(quest.Count, Character.Rank),
        QuestKind.Visit when Scene == quest.Scene => quest.Count,
        QuestKind.Hear => quest.Hear.Count(person => Character.StoryChoices.Contains(person.Word)),
        QuestKind.Join => CompanyMember ? quest.Count : 0,
        QuestKind.Discovery when quest.MoveRequired > 0 => AllianceProgress(quest, progress),
        QuestKind.Discovery => AuthenticatedDiscoveries.Contains(quest.DiscoveryId) ? quest.Count : 0,
        _ => progress.Count,
    };

    /// <summary>0.70 "The Birth of New Hero": choose a profession (development route) before handing it in.</summary>
    public const int ProfessionQuestId = 740;

    /// <summary>
    /// The sailors a quest asks for are aboard (no more than the active ship holds). Wounded sailors count: they are crew
    /// aboard and take a berth, so a captain back from a battle could otherwise neither hire nor hand in [server].
    /// </summary>
    private bool SailorsAboard(QuestDefinition quest)
        => quest.Sailors <= 0 || Character.Sailors + Character.SailorsWounded >= Math.Min(quest.Sailors, FleetSailorsMax);

    /// <summary>A Kill quest's articles to bring along are carried.</summary>
    private bool KillArticlesCarried(QuestDefinition quest, QuestProgress progress)
        => quest.Kind != QuestKind.Kill || quest.Requires.All(item => ArticlesHeld(quest, progress, item) >= Math.Max(1, item.Amount));

    /// <summary>
    /// An article a quest asks for, carried or aboard: the bag and the ship's pages (Owned), plus the gear the shipyard puts
    /// straight onto the ship and so never into a page (Soldier96 2026-12-18 SHIP-09): rounds in the magazine, the fitted
    /// armour or figurehead, the grappling hook or ram, the mounted guns. That gear is shown, not handed over: the hand-in (TakeOwned) only takes what
    /// lies on the pages. 756 "The King's Reward 1" asks for 400 Cannon Balls and a Ship Armour bought at the shipyard, 759
    /// "Enhance Morale 2" for a Grappling Hook.
    /// </summary>
    private int QuestHeld(string name)
    {
        int held = Owned(name) + (Character.Ammunition?.GetValueOrDefault(name) ?? 0);
        if (Character.ShipArmour?.Name == name) held++;
        if (Character.ShipFigurehead?.Name == name) held++;
        if (Character.ShipHook == name) held++;
        if (Character.ShipMermaid?.Name == name) held++;
        if (Character.ShipRam == name) held++;
        if (Character.CannonName == name) held += Character.CannonsLeft;
        if ((Character.CannonNameRight.Length > 0 ? Character.CannonNameRight : Character.CannonName) == name) held += Character.CannonsRight;
        return held;
    }

    private bool QuestSatisfied(QuestDefinition quest, QuestProgress progress, bool anyPurse = false) => QuestWaitLeft(progress) == 0 && (anyPurse || quest.Fee <= 0 || Money >= quest.Fee) && (quest.ExactSilver <= 0 || Money == quest.ExactSilver) && SailorsAboard(quest) && KillArticlesCarried(quest, progress) && quest.Kind switch
    {
        // 740 "The Birth of New Hero" ("Choose Profession", 0.70): handed in once a development route is chosen (Ctrl+S)
        QuestKind.Talk => quest.Id != ProfessionQuestId || !IsV070 || Character.WorkRoute > 0,
        QuestKind.Bring when CarryingQuest(quest) => progress.Delivered + Owned(quest.Item) >= quest.Count,
        QuestKind.Deliver => quest.GiveItems.All(item => Owned(item.Name) >= Math.Max(1, item.Amount)),
        QuestKind.Discovery => StandingProgress(quest, progress) >= quest.Count,
        QuestKind.Dig => progress.Count >= quest.Count && (quest.Item.Length == 0 || Owned(quest.Item) > 0),
        // spent again: what counts is the wealth at hand-in, not the best day
        QuestKind.Earn when quest.Gain => StandingProgress(quest, progress) >= quest.Count,
        _ => Math.Max(progress.Count, StandingProgress(quest, progress)) >= quest.Count,
    };

    private string RecordTarget(QuestDefinition quest) => quest.Kind switch
    {
        QuestKind.Bring => quest.Item,
        QuestKind.Skill => quest.Skill,
        QuestKind.Level => quest.Skill == "TOTAL" ? "TotalLevel" : "Level",
        _ => quest.TargetName,
    };

    private int Carried(QuestDefinition quest, QuestProgress? progress = null)
        => quest.Requires.Count > 0
            ? quest.Requires.Count(item => ArticlesHeld(quest, progress, item) >= Math.Max(1, item.Amount))
            : Math.Min(quest.Count, QuestHeld(quest.Item));

    /// <summary>
    /// A task that asks for a ship's ram or grappling hook (0.70 quest 759 "buy a Grappling Hook", GoodsType Hook): the hook
    /// counts fitted to the ship as well as in the bag (QuestHeld), and is checked, not taken: the next step (760) is fought with it on
    /// the boarding deck (research boarding HANDOVER 4.1, "checking acquisition without consumption").
    /// </summary>
    private static bool ShipArmQuest(QuestDefinition quest)
        => quest.Kind == QuestKind.Bring && quest.Requires.Count == 0 && ItemCatalog.Text(quest.Item, "GoodsType") is "Hook" or "Ram";

    /// <summary>True inside an event window "MM-DD..MM-DD" (wrapping the new year), when events are enabled.</summary>
    public bool EventActive(string window) => EventWindowOpen(Rule.Pvp, window, GameClock.Now);

    /// <summary>The event-window rule of &lt;see cref="EventActive"/&gt; at a given local time (the population's simulated clock).</summary>
    public static bool EventWindowOpen(PvpRules rules, string window, DateTime now)
    {
        if (!rules.EventsEnabled) return false;
        if (rules.EventsAlwaysOn) return true;
        string[] parts = window.Split("..");
        if (parts.Length != 2 || !TryDay(parts[0], out int from) || !TryDay(parts[1], out int to)) return false;
        int today = now.Month * 100 + now.Day;
        return from <= to ? today >= from && today <= to : today >= from || today <= to;
    }

    private static bool TryDay(string text, out int day)
    {
        day = 0;
        string[] md = text.Trim().Split('-');
        if (md.Length != 2 || !int.TryParse(md[0], out int month) || !int.TryParse(md[1], out int date)) return false;
        day = month * 100 + date;
        return true;
    }

    private void ReportProgress(int row, int amount)
    {
        Send(TablePackets.UpdateCell(ProgressTables.TaskRecord, row, RecordAmountColumn, amount), "(task progress)");
        Send(ChatPackets.Script(0, $"UpdateTaskState {row} {amount}"), "(task notice)");
    }

    /// <summary>The quest's name from the client's task.ini ("Athens#Collect Crab Pincers" shows as "Collect Crab Pincers"), else its own.</summary>
    public string QuestTitle(QuestDefinition quest)
    {
        if (quest.Name.Length > 0) return DialogueText(quest.Name);
        string? title = ClientText.TaskTitle(quest.Id);
        if (title == null) return $"Task {quest.Id}";
        int hash = title.IndexOf('#');
        return DialogueText(hash >= 0 ? title[(hash + 1)..] : title);
    }

    public string QuestOffer(QuestDefinition quest) => Renumbered(quest, Personal(QuestText(quest.OfferKey, ClientText.Offer(quest)), QuestNpcs(quest)));

    /// <summary>The words of a task in the player's language with today's amounts (QuestDefinition.Numbers).</summary>
    public static string Renumbered(QuestDefinition quest, string text)
        => quest.Numbers.Count == 0 ? text : Regex.Replace(text, @"(?<![\d.,])\d+(?![.,]?\d)", m => quest.Numbers.GetValueOrDefault(m.Value, m.Value));

    /// <summary>A quest text with the personal names of its NPCs (NpcNames.Personalize). The tables know the text as the quest
    /// has it, so in another language it is translated first and the names put into the translation.</summary>
    private string Personal(string text, IEnumerable<NpcDefinition> npcs)
        => English ? NpcNames.Personalize(text, npcs)
            : NpcNames.PersonalizeLocal(Text.TryTranslate(text, out string local) ? local : text, npcs, Text);

    /// <summary>The Voyage Log text of a quest: its 0.70 journal line when it has one (story steps), else the offer.</summary>
    public string QuestJournal(QuestDefinition quest)
        => Renumbered(quest, Personal(QuestJournalText(quest), QuestNpcs(quest)));

    private string QuestJournalText(QuestDefinition quest)
        => quest.JournalKey.Length > 0 || quest.Journal.Length > 0 ? QuestText(quest.JournalKey, quest.Journal) : QuestText(quest.OfferKey, ClientText.Offer(quest));

    /// <summary>The NPCs a quest's texts speak of: its giver, the NPC it sends the player to and the one it returns to (their
    /// 0.70 role names in the text become "Nico the Skill Tutor", NpcNames.Personalize).</summary>
    public IEnumerable<NpcDefinition> QuestNpcs(QuestDefinition quest)
    {
        bool npcTarget = quest.Kind is QuestKind.Talk or QuestKind.Deliver or QuestKind.Sell or QuestKind.Join || quest.Kind == QuestKind.Bring && quest.Target != 0;
        foreach (int id in new[] { quest.Giver, npcTarget ? quest.Target : 0, quest.ReturnTo }.Distinct())
            if (id > 0 && Context.Data.Npcs.TryGetValue(id, out NpcDefinition? npc)) yield return npc;
    }

    public string QuestText(string key, string fallback)
    {
        // a session in another language: the 0.70 text of the keys in that language (docs/i18n.md), its names translated too
        if (!English && ClientText.Resolve(key, Name, NameOfKey(Properties.Text("CityName", "")), ClientTextOf) is { } local)
            return DialogueText(local, localNames: true);
        string line = ClientText.Resolve(key, Name, Context.Data.NameOf(Properties.Text("CityName", ""))) ?? fallback;
        return DialogueText(English ? Localization.QuestWords.Correct(line, Name) : line); // another language looks the original line up
    }

    /// <summary>What the NPC says when the task is handed in.</summary>
    private string ClosingWords(QuestDefinition quest) => Personal(QuestText(quest.DoneKey, quest.Done), QuestNpcs(quest));

    private void CompleteQuest(QuestDefinition quest, QuestProgress progress) => HandInQuest(quest, progress, null);

    /// <summary>Hands in a finished task; chosen: the article the player picked from a "choose one" reward, null for the
    /// server's own pick; agreed: he said yes to the large sum it takes. False, with nothing taken or given, when there is no
    /// room for the reward or he is asked about the sum first.</summary>
    private bool HandInQuest(QuestDefinition quest, QuestProgress progress, QuestItem? chosen, bool agreed = false)
    {
        if (QuestBook.Withdrawn(quest))
        {
            DropWithdrawn(quest);
            SendQuestState();
            TellWithdrawn(quest);
            return false;
        }
        // ItemsOnce: the articles the first time only (a later hand-in of the daily pays its silver and EXP)
        IReadOnlyList<QuestItem> rewards = ItemsAlreadyGiven(quest) ? [] : QuestRewards.Granted(quest, RewardChooser(), chosen);
        if ((quest.MoveRequired > 0 || quest.Id == 127) && !RoomForAllianceItems(rewards)) return false;
        // gear rewards need their Equipment page slots before the task is handed in (they never spill onto the Item page)
        int gearSlots = rewards.Where(item => Unstackable(item.Name)).Sum(item => Math.Max(1, item.Amount));
        if (gearSlots > 0 && GearRoom() < gearSlots)
        {
            bool telescope = rewards.Any(item => ItemCatalog.Text(item.Name, "GoodsType") == "Telescope");
            SystemMessage(telescope ? "Free a bag slot for your telescope before turning in this task."
                : $"{PackageFull} Free a slot on your Equipment page before turning in this task.", SystemMessageKind.Prompt);
            return false;
        }
        var handed = new List<(string Name, int Count, string Note)>();
        if (quest.Kind is QuestKind.Bring or QuestKind.Discovery or QuestKind.Kill && quest.Requires.Count > 0)
            foreach (QuestItem item in quest.Requires)
                handed.Add((item.Name, Math.Max(0, Math.Max(1, item.Amount) - (OversizeQuest(quest) ? Handed(progress, item.Name) : 0)), "(task item handed in)"));
        else if (quest.Kind == QuestKind.Bring && !ShipArmQuest(quest)) handed.Add((quest.Item, Math.Max(0, quest.Count - (CarryingQuest(quest) ? progress.Delivered : 0)), "(task item handed in)"));
        if (quest.Kind == QuestKind.Deliver)
            foreach (QuestItem item in quest.GiveItems)
                handed.Add((item.Name, Math.Max(1, item.Amount), "(task item delivered)"));
        // the find of a Dig step goes to the one who sent you
        if (quest.Kind == QuestKind.Dig && quest.Item.Length > 0) handed.Add((quest.Item, 1, "(task find handed in)"));
        // a full page used to swallow the reward; whoever can come back keeps the task until there is room
        if (quest.ReturnTo != 0 && !IsBot && !RoomForReward(rewards, handed))
        {
            SystemMessage($"{QuestTitle(quest)}: your bag has no room for the reward. Make room, then come back.", SystemMessageKind.Prompt);
            return false;
        }
        if (!agreed && AsksForFee(quest))
        {
            AskForFee(quest, chosen);
            return false;
        }
        foreach ((string name, int count, string note) in handed) TakeOwned(name, count, note);
        if (quest.Fee > 0)
        {
            SetMoney(Money - quest.Fee);
            SystemMessage($"You hand over {quest.Fee:N0} silver coins.");
        }
        List<string> paid = TalkPages ? TalkRewards(quest) : [];
        Character.Quests.Remove(progress);
        Character.CompletedQuests.RemoveAll(done => done.Id == quest.Id);
        Character.CompletedQuests.Add(new QuestProgress { Id = quest.Id, Count = quest.Count, Date = Today(), At = GameClock.UnixSeconds });
        if (Properties.Int("SeeRw_ListNum") == -quest.Id) SetKnownProperty("SeeRw_ListNum", 0);
        SendQuestState();
        string words = ClosingWords(quest);
        string ending = quest.EndingKey.Length > 0 || quest.Ending.Length > 0 ? Personal(QuestText(quest.EndingKey, quest.Ending), QuestNpcs(quest)) : "";
        // the new window shows them as a page of its own (RememberDone, below)
        if (!TalkPages && quest.ReturnTo != 0) SystemMessage(words);
        // the last step of a 0.70 story: its ending summary (task.ini <story>9000)
        if (!TalkPages && ending.Length > 0) SystemMessage(ending, SystemMessageKind.Information);
        // soundlist.ini SE3011 "task completed"; the line itself goes to the notice box without the skill-up sound
        Send(UiPackets.PlaySound("SE3011"), "(task completed)");
        Send(UiPackets.Custom("NewTaskFlash"), "(task completed)");
        SystemMessage(quest.Gold > 0 ? $"Task completed: {QuestTitle(quest)}. You receive {quest.Gold:N0} silver coins." : $"Task completed: {QuestTitle(quest)}.", SystemMessageKind.Information);
        SetMoney(Money + quest.Gold);
        Log.Info(Tag, $"{Name} completes quest {quest.Id} ({quest.Name})");
        // "Profession Exp" (quest skill "PROFESSION") is vocation experience, the other skills' EXP is skill experience
        if (quest.Experience > 0 && quest.Skill.Length > 0) GainQuestExperience(quest.Skill, quest.Experience);
        foreach ((string skill, int amount) in quest.SkillRewards)
            if (amount > 0) GainQuestExperience(skill, amount);
        if (quest.RewardTitle.Length > 0) GrantTitle(quest.RewardTitle);
        if (quest.Reputation > 0) GainReputation(quest.Reputation);
        GrantQuestSlots(quest);
        GrantCompany(quest);
        RoomStates.QuestDone(this);
        if (quest.Company.Length > 0) RoomStates.StoryPeople(this);
        foreach ((string nation, int amount) in QuestAmity(quest))
        {
            ChangeNationAmity(nation, amount);
            SystemMessage($"Your amity with {nation} {(amount > 0 ? "rises" : "falls")} by {Math.Abs(amount)}.");
        }
        foreach (QuestItem reward in rewards)
        {
            // a pet comes in its whistle, and the whistle in a slot of its own: it waits there when the pet roster is full
            if (PetBook.ByWhistle.GetValueOrDefault(reward.Name) is { Sea: false } species ? ReceiveWhistle(NewPet(species), "(task reward)")
                : ReceiveUncapped(reward.Name, Context.Data.PhotoOf(reward.Name), Math.Max(1, reward.Amount), "(task reward)"))
                AnnounceGain(reward.Name, reward.Amount);
            else
                SystemMessage("Your bag is full: a task reward was lost.", SystemMessageKind.Prompt);
        }
        GrantQuestBuff(quest);
        Save();
        if (quest.Next != 0 && QuestBook.Find(quest.Next) is { } next)
        {
            // a step beside the chain is offered first, in the same talk (OfferNext); the chain goes on with the answer
            if (TalkPages && quest.ReturnTo != 0 && TalkingTo == quest.ReturnTo && QuestBook.StepAfter(quest.Id) is { } beside && beside.Giver == quest.ReturnTo && QuestAvailable(beside)) _offerNext = beside.Id;
            else if (QuestAvailable(next)) StartQuest(next);
            // a later step of a story gated higher (its sourced pay, RewardCeilings070): its giver offers it at that level
            else if (next.MinLevel > ProfessionLevel && QuestOpen(next))
                SystemMessage($"The story goes on at profession level {next.MinLevel}: {(Context.Data.Npcs.TryGetValue(next.Giver, out NpcDefinition? by) ? by.Called : "its giver")} will have the next task for you then.", SystemMessageKind.Information);
        }
        if (TalkPages && quest.ReturnTo != 0) RememberDone(quest, rewards.Select(item => Article(item, false, "")).ToList(), paid, words, ending);
        AddVerneStories();
        return true;
    }

    /// <summary>Whether the rewards that stack find a place, with the slots counted that the articles handed in leave free (in the order
    /// TakeOwned takes them). Gear is checked before, on its own page.</summary>
    private bool RoomForReward(IEnumerable<QuestItem> rewards, IEnumerable<(string Name, int Count, string Note)> handed)
    {
        var emptied = new HashSet<ItemStack>();
        foreach ((string name, int count, _) in handed)
        {
            int left = count;
            foreach (int view in CarriedViews)
                foreach (ItemStack stack in OwnSlots(view)!.Values.Where(stack => stack.Name == name)
                    .OrderBy(stack => Economy.ItemQuality.Distinct(stack)).ThenByDescending(stack => stack.Found))
                {
                    if (left <= 0) break;
                    if (stack.Amount <= left) emptied.Add(stack);
                    left -= stack.Amount;
                }
        }
        return rewards.Select(item => item.Name).Where(name => !Unstackable(name)).Distinct().GroupBy(StackView).All(page =>
        {
            Dictionary<int, ItemStack> slots = OwnSlots(page.Key)!;
            int needed = page.Count(name => PetBook.ByWhistle.ContainsKey(name) || !slots.Values.Any(stack => !emptied.Contains(stack) && Economy.ItemQuality.TakesMore(stack, name, FoundGoods.Is(name))));
            return needed <= FreeSlotsIn(page.Key) + slots.Values.Count(emptied.Contains);
        });
    }

    private const int QuestBuffSeconds = 3600;

    /// <summary>The effect a task gives for an hour of play. It never adds up with itself, nor with the lower or higher rank of the same
    /// training ("Enhanced Sea Battle 1" and "2"): the higher one runs anew.</summary>
    private void GrantQuestBuff(QuestDefinition quest)
    {
        if (Context.Data.Buffs.Find(quest.RewardBuff) is not { } buff) return;
        static string Training(BuffDefinition of) => of.Title.TrimEnd(' ', '1', '2');
        foreach (BuffDefinition other in _buffs.Values.Select(active => active.Definition).Where(d => d.Key != buff.Key && Training(d) == Training(buff)).ToList())
            if (string.CompareOrdinal(other.Title, buff.Title) > 0) buff = other;
            else RemoveBuff(other.Key);
        if (ApplyBuff(buff.Key, QuestBuffSeconds, "task reward")) SystemMessage($"{BuffName(buff)}: {EffectText(buff.Text)}", SystemMessageKind.Gain);
    }

    /// <summary>What a "choose one" reward is picked by (QuestRewards): sex, profession, worn weapon, skill levels.</summary>
    private QuestRewards.Chooser RewardChooser()
        => new(IsFemale, Context.Data.Research070.Profession(Character.WorkRoute)?.Name ?? "", FightingSkill(), SkillLevel, Context.Data.NameOf);

    private string ItemLabel(string key) => Context.Data.Strings.GetValueOrDefault(key, key);

    private static string Today()
    {
        DateTime now = GameClock.Now;
        return $"{now.Year}-{now.Month}-{now.Day}";
    }
}
