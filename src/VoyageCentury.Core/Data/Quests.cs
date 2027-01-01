using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Data;

/// <summary>What a quest asks for. The journal record type of each kind is <see cref="QuestDefinition.RecordType"/>.</summary>
public enum QuestKind
{
    /// <summary>Talk to <see cref="QuestDefinition.Target"/>.</summary>
    Talk = 0,
    /// <summary>Defeat <see cref="QuestDefinition.Count"/> monsters or sea NPCs named <see cref="QuestDefinition.TargetName"/>, then return to the giver.</summary>
    Kill = 1,
    /// <summary>Carry <see cref="QuestDefinition.Count"/> x <see cref="QuestDefinition.Item"/> to the target (bought, looted, gathered or crafted).</summary>
    Bring = 2,
    /// <summary>Enter scene <see cref="QuestDefinition.Scene"/>, then return to the giver.</summary>
    Visit = 3,
    /// <summary>Carry the items the giver hands over (<see cref="QuestDefinition.GiveItems"/>) to the target.</summary>
    Deliver = 4,
    /// <summary>Hold at least <see cref="QuestDefinition.Count"/> silver coins when talking to the giver.</summary>
    Earn = 5,
    /// <summary>Raise <see cref="QuestDefinition.Skill"/> to level <see cref="QuestDefinition.Count"/>.</summary>
    Skill = 6,
    /// <summary>Hold the noble rank <see cref="QuestDefinition.Count"/> (1 = the first title).</summary>
    Rank = 7,
    /// <summary>Reach level &lt;see cref="QuestDefinition.Count"/&gt;: &lt;see cref="QuestDefinition.Skill"/&gt; "PROFESSION" (or empty) is the
    /// profession level (the highest skill, as &lt;see cref="QuestDefinition.MinLevel"/&gt; reads it), "TOTAL" the sum of all skill
    /// levels (0.70 "Character skill points shall reach 300"). Done as soon as the level is reached, also on acceptance.</summary>
    Level = 8,
    /// <summary>Find and authenticate the catalogue entry named by <see cref="QuestDefinition.DiscoveryId"/>.</summary>
    Discovery = 9,
    /// <summary>Take &lt;see cref="QuestDefinition.Count"/&gt; lessons at a Skill Tutor after accepting: &lt;see cref="QuestDefinition.TargetName"/&gt;
    /// names the skill or stunt to learn, empty for any (0.70 NewTask-1-741 "Learn a skill from the Skill Tutor").</summary>
    Learn = 10,
    /// <summary>Keep at least &lt;see cref="QuestDefinition.Count"/&gt; silver coins in the bank (0.70 NewTask-1-755 "deposit at least 1
    /// Silver Coin" at the Bank Clerk).</summary>
    Deposit = 11,
    /// <summary>Board and take &lt;see cref="QuestDefinition.Count"/&gt; NPC ships named &lt;see cref="QuestDefinition.TargetName"/&gt; (a
    /// region's pirates: "Crete Peg Leg Raiding Ship"; QuestNames rules): the deck fight won (its captain beaten or its wheel
    /// smashed, BoardingDirectory.End), not a sinking (owner 2026-12-23).</summary>
    Board = 12,
    /// <summary>Dig at treasure spot &lt;see cref="QuestDefinition.Spot"/&gt; (treasures.json; the land Explore skill at its cross, its
    /// guardians first when it is guarded) and bring the find, &lt;see cref="QuestDefinition.Item"/&gt; when one is named, back
    /// (owner 2026-12-23).</summary>
    Dig = 13,
    /// <summary>Sell <see cref="QuestDefinition.Count"/> x <see cref="QuestDefinition.Item"/>, bought goods, to the Trader
    /// <see cref="QuestDefinition.Target"/> for more than they cost; done with the last sale (companies, 2026-12-26).</summary>
    Sell = 14,
    /// <summary>Win the sea battle <see cref="QuestDefinition.TargetName"/> beside allied ships (docs/design/organisations.md section 5).
    /// Not built yet: QuestCompletability holds such a quest back.</summary>
    Battle = 15,
    /// <summary>Hold the first rank in any company; done with the moment the name is in the book (docs/design/tutorial-companies.md).</summary>
    Join = 16,
    /// <summary>End a run of <see cref="QuestDefinition.Expedition"/> that began after the step was taken, whatever its
    /// ending (docs/design/tutorial-companies.md, "The first expedition").</summary>
    Expedition = 17,
    /// <summary>Hear the people of <see cref="QuestDefinition.Hear"/> out, each in his own conversation (CompanyPerson.Talk). Who has
    /// heard only some of them may report back all the same (<see cref="QuestDefinition.TalkAt"/>).</summary>
    Hear = 18,
}

/// <summary>Somebody to be heard out, and the word that remembers it (CharacterRecord.StoryChoices).</summary>
public sealed class QuestHearing
{
    public int Npc { get; set; }
    public string Word { get; set; } = "";
}

/// <summary>Something the player can say to a <see cref="TalkNode"/>. To: the page it leads to, or "accept" (takes the quest),
/// "done" (hands it in), "leave" (ends the talk).</summary>
public sealed class TalkReply
{
    /// <summary>Offered only when this holds (<see cref="TalkVariant.When"/>); "" = always.</summary>
    public string When { get; set; } = "";
    public string Text { get; set; } = "";
    public string To { get; set; } = "";
    /// <summary>A word the character keeps (CharacterRecord.StoryChoices), for later quests to come back to; "" = nothing.</summary>
    public string Remember { get; set; } = "";
}

/// <summary>What the NPC says instead when something is remembered. When: a word of CharacterRecord.StoryChoices ("letter-opened"), or
/// a finished quest ("q9611604"); "!" in front turns it round.</summary>
public sealed class TalkVariant
{
    public string When { get; set; } = "";
    public string Says { get; set; } = "";
}

/// <summary>One page of a quest's conversation: what the NPC says and what can be answered. The first page is "start".</summary>
public sealed class TalkNode
{
    public string Id { get; set; } = "";
    public string Says { get; set; } = "";
    /// <summary>So many of the first answers change places from captain to captain, so that none of them is always the first.</summary>
    public int Turning { get; set; }
    /// <summary>Other words for the same page: the first that fits is said, none fitting <see cref="Says"/>.</summary>
    public List<TalkVariant> Instead { get; set; } = [];
    public List<TalkReply> Answers { get; set; } = [];
}

/// <summary>A quest article that drops while its Bring step is open (0.70 journal articles nobody sells or crafts).</summary>
public sealed class QuestDrop
{
    public string Item { get; set; } = "";
    /// <summary>Scenes whose monsters drop it; empty: any land monster.</summary>
    public List<int> Scenes { get; set; } = [];
    /// <summary>Only this monster drops it (60701: Anubis); empty: every one of the scenes.</summary>
    public string Monster { get; set; } = "";
    public int ChancePercent { get; set; }
}

public sealed class QuestItem
{
    public string Name { get; set; } = "";
    public int Amount { get; set; } = 1;
    /// <summary>One of the choice set of a <see cref="QuestDefinition.RewardChoice"/> quest (the rewards without it are always
    /// given). When no reward of such a quest has it, every reward is an option.</summary>
    public bool Choice { get; set; }
}

public sealed class QuestDefinition
{
    /// <summary>The client's task id: task.ini (titles, 6/7/8/9xxyy city tasks, novice and prologue tasks) or Tasks.ini [-id] (journal).</summary>
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public QuestKind Kind { get; set; }
    /// <summary>Novice, Prologue, Ares, Merchant, Labour, Adventurer, Story, Event (informational; shown nowhere).</summary>
    public string Category { get; set; } = "";
    public int Giver { get; set; }
    public int Target { get; set; }
    public string TargetName { get; set; } = "";
    public string Item { get; set; } = "";
    /// <summary>Visit quests: the scene to reach.</summary>
    public int Scene { get; set; }
    public int DiscoveryId { get; set; }
    /// <summary>Dig quests: the treasure spot (TreasureSpot.Id) whose cross the quest's own map marks.</summary>
    public int Spot { get; set; }
    public List<int> Findings { get; set; } = [];
    public List<int> Ports { get; set; } = [];
    public int MoveRequired { get; set; }
    public int RaiderTier { get; set; }
    public string AllianceGroup { get; set; } = "";
    public string RewardTitle { get; set; } = "";
    public int Count { get; set; } = 1;
    public int Gold { get; set; }
    public int Experience { get; set; }
    /// <summary>The skill that earns <see cref="Experience"/> (Skill quests: the skill to raise).</summary>
    public string Skill { get; set; } = "";
    public int Reputation { get; set; }
    /// <summary>Slots the reward adds to every bag tab for good, once per character (BagSpace.GrantQuest).</summary>
    public int BagSlots { get; set; }
    public int Amity { get; set; }
    public List<QuestItem> RewardItems { get; set; } = [];
    /// <summary>0.70 "Choose one of the following weapons" / "one of them" / "1 pig iron weapon for the corresponding
    /// profession": the player gets one option, not every one (see <see cref="QuestRewards"/>).</summary>
    public bool RewardChoice { get; set; }
    /// <summary>An effect that lasts one hour of play after the hand-in (buffs.json key); "" = none.</summary>
    public string RewardBuff { get; set; } = "";
    /// <summary>A repeatable task whose articles are handed out the first time a character finishes it only; later hand-ins
    /// pay the same silver and EXP (owner 2026-12-23: no daily gear from a daily task).</summary>
    public bool ItemsOnce { get; set; }
    /// <summary>Half a sentence of advice the task page adds after the reward ("Tip: ..."), e.g. that guns, not hooks, win at
    /// this level.</summary>
    public string Tip { get; set; } = "";
    /// <summary>Items handed over on acceptance (letters, parcels): Deliver quests take them back at the target.</summary>
    public List<QuestItem> GiveItems { get; set; } = [];
    /// <summary>All of these must be completed first.</summary>
    public List<int> Prerequisites { get; set; } = [];
    /// <summary>At least one of these must be completed first (empty: no condition).</summary>
    public List<int> PrerequisiteAny { get; set; } = [];
    /// <summary>Skill levels needed to accept, e.g. the merchant tasks' Purchasing (US_TRADE) level.</summary>
    public Dictionary<string, int> MinSkills { get; set; } = [];
    /// <summary>At least one of these skills at its level: "Sewing, Forging or Ship Building above 89" of the 2008 guide (85802).</summary>
    public Dictionary<string, int> MinAnySkill { get; set; } = [];
    /// <summary>Any one weapon skill (<see cref="QuestRewards.WeaponSkills"/>) at this level: the Ares tasks of the 17173 table
    /// (ares-gates-17173.csv). 0 = none asked.</summary>
    public int MinWeapon { get; set; }
    /// <summary>Game days (24 real minutes each) before the step can be handed in, counted from taking it, online or not: the
    /// "come back in two days" of the 0.70 journal (story-journal-070.json). 0 = none.</summary>
    public int WaitDays { get; set; }
    /// <summary>Quest received automatically when this one is completed (questlines).</summary>
    public int Next { get; set; }
    public bool Repeatable { get; set; }
    /// <summary>Bring quests with several articles (event tasks): every one must be carried; progress counts the satisfied lines.
    /// On a Kill quest: articles to bring along besides the kills (0.70 742 "kill 1 Turtle ... collect 5 Crab Pincers").</summary>
    public List<QuestItem> Requires { get; set; } = [];
    /// <summary>Sailors aboard the active ship at hand-in (0.70 751 "recruit 50 sailors"), at most what the ship holds.</summary>
    public int Sailors { get; set; }
    /// <summary>Event window "MM-DD..MM-DD" (e.g. May 1st tasks "05-01..05-07"); empty = always (see PvpRules.EventsEnabled).</summary>
    public string Event { get; set; } = "";
    /// <summary>Kill quests with several kinds ("kill the Dry Mummy, the Giant Arm Mummy and the Bewitch Mummy, 20 for each"):
    /// each name with its amount; &lt;see cref="Count"/&gt; is their sum. Empty: the single &lt;see cref="TargetName"/&gt;.</summary>
    public List<QuestItem> Targets { get; set; } = [];
    /// <summary>Silver taken on completion ("Pay 25,000,000 silver coins"); Earn quests check it is carried.</summary>
    public int Fee { get; set; }
    /// <summary>The silver carried must be exactly this at hand-in; it is judged, not taken (74403 "Wise man's Test": 8,128, the
    /// number after 6, 28 and 496 that is the sum of its divisors). 0 = no such test.</summary>
    public int ExactSilver { get; set; }
    /// <summary>An Earn quest that counts what the captain has gained since taking it, purse and bank together (72203 "Test of
    /// Merchants": 250,000 more than now), against QuestProgress.Wealth.</summary>
    public bool Gain { get; set; }
    /// <summary>Repeatable again this many hours after completion (0.70 daily quests 24, "once every 8 hours" 8); 0 = never
    /// (unless &lt;see cref="Repeatable"/&gt;).</summary>
    public int CooldownHours { get; set; }
    /// <summary>Profession level window (0.70 "Requirements: Level 25-120 Profession"): the player's highest skill level
    /// [server reading of "profession level"]; 0 = no bound.</summary>
    public int MinLevel { get; set; }
    public int MaxLevel { get; set; }
    /// <summary>Experience in further skills beside &lt;see cref="Experience"/&gt; (0.70 "Profession Exp 3,000,000 Navigation EXP
    /// 3,000,000"). The skill "PROFESSION" means the character's profession: its highest skill [server reading].</summary>
    public Dictionary<string, int> SkillRewards { get; set; } = [];
    /// <summary>Articles that drop while this Bring step is open (see &lt;see cref="QuestDrop"/&gt;).</summary>
    public List<QuestDrop> Drops { get; set; } = [];
    /// <summary>Scene the player is taken to on acceptance (the prologue's last step sails to Athens).</summary>
    public int TravelTo { get; set; }
    public string Offer { get; set; } = "Will you help me?";
    public string Done { get; set; } = "Thank you.";
    /// <summary>Client text read at run time instead of <see cref="Offer"/>/<see cref="Done"/> when the install has it:
    /// "NpcTxt00000015" (NpcMenuStr.ini), "task:1104" (task.ini), "tutorial:3" (newplayertask.ini). Several keys joined by '|' form one text.</summary>
    public string OfferKey { get; set; } = "";
    /// <summary>[OpenVCO] Numbers in the 0.70 words of the offer that changed with the amounts: was, is.</summary>
    public Dictionary<string, string> Numbers { get; set; } = [];
    public string DoneKey { get; set; } = "";
    /// <summary>
    /// The 0.70 quest-log line of the step (task.ini "task:5160150"), shown in the Voyage Log instead of the NPC's offer;
    /// <see cref="Journal"/> is the same text, cleaned, for installs without the client files. Empty: the log shows the offer.
    /// </summary>
    public string JournalKey { get; set; } = "";
    public string Journal { get; set; } = "";
    /// <summary>The story's ending summary (task.ini "task:5169000"), a system message after the last step's Done line.</summary>
    public string EndingKey { get; set; } = "";
    public string Ending { get; set; } = "";
    /// <summary>Where the facts come from, with a confidence mark (see docs/content-sources.md).</summary>
    public string Source { get; set; } = "";

    /// <summary>Step of another task: its id when this is an earlier step of it (an alliance errand of several steps keeps its
    /// own id for the last one, which pays). Not offered once that task is done or open, so a captain who took or finished it
    /// while it was one errand is not sent round again.</summary>
    public int StepOf { get; set; }

    /// <summary>Not in the data: how many parts a task shown as a whole has (ClientSession.WholeTask).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public int Parts { get; set; } = 1;
    /// <summary>Who takes the report of a Kill quest when it is not the giver ("sink five, then ask King in Dakar"); 0 = the giver.</summary>
    public int ReturnNpc { get; set; }

    // ---- quests of the companies (data/game/company-quests.json, docs/design/organisations.md) ----
    /// <summary>Key of the company the quest belongs to (companies.json); "" = none.</summary>
    public string Company { get; set; } = "";
    /// <summary>The rank in that company the quest is offered from; 0 = also to those who have not joined.</summary>
    public int MinCompanyRank { get; set; }
    /// <summary>Standing with the company it earns.</summary>
    public int Standing { get; set; }
    /// <summary>The rank it gives (1 = joining). Offered only when the standing reaches that rank with this quest's own.</summary>
    public int CompanyRank { get; set; }
    /// <summary>A choice: these quests are closed once this one is taken, and this one once one of them is.</summary>
    public List<int> Excludes { get; set; } = [];
    /// <summary>The offer as a conversation; empty = the usual offer page.</summary>
    public List<TalkNode> OfferTalk { get; set; } = [];
    /// <summary>The conversation that hands the quest in; empty = handed in by the click on the NPC.</summary>
    public List<TalkNode> DoneTalk { get; set; } = [];
    /// <summary>What the giver says while the quest is open, while a skill is still too low, and what the one who takes it says
    /// when the silver (Fee) is not there.</summary>
    public string Waiting { get; set; } = "";
    public string TooSoon { get; set; } = "";
    public string TooPoor { get; set; } = "";
    /// <summary>A step that ends by itself where it is done (the last ship sunk, the find dug up) and starts <see cref="Next"/>.</summary>
    public bool OnTheSpot { get; set; }

    // ---- steps put into a 0.70 chain (data/game/tutorial-steps.json, docs/design/tutorial-companies.md) ----
    /// <summary>The step of a chain this one stands behind. It is offered once that step is done, or from profession level
    /// <see cref="OrLevel"/> on for those who play without the chain. The chain itself keeps its own order and never waits for it:
    /// who hands in the step before hears this offer first, and the chain goes on with his answer.</summary>
    public int After { get; set; }
    public int OrLevel { get; set; }
    /// <summary>Taken by itself when this quest is handed in and <see cref="When"/> holds.</summary>
    public int Follows { get; set; }
    /// <summary>Open only while this holds (<see cref="TalkVariant.When"/>); "" = always.</summary>
    public string When { get; set; } = "";
    /// <summary>With this NPC the step can be talked over while it is open, done or not (<see cref="DoneTalk"/>).</summary>
    public int TalkAt { get; set; }
    /// <summary>The key of the expedition an Expedition step asks for ("athens-honey-road"); TargetName is what it is called.</summary>
    public string Expedition { get; set; } = "";
    /// <summary>Whom a Hear step sends the captain to.</summary>
    public List<QuestHearing> Hear { get; set; } = [];

    /// <summary>What has to be built before the quest can be played; it is held back until this is empty (QuestCompletability).</summary>
    public string WaitsFor { get; set; } = "";

    public int ReturnTo => Kind switch
    {
        QuestKind.Sell or QuestKind.Join => 0,
        _ when OnTheSpot => 0,
        QuestKind.Battle => ReturnNpc != 0 ? ReturnNpc : Giver,
        QuestKind.Kill when ReturnNpc != 0 => ReturnNpc,
        QuestKind.Kill or QuestKind.Visit or QuestKind.Earn or QuestKind.Skill or QuestKind.Rank or QuestKind.Level or QuestKind.Learn or QuestKind.Deposit => Giver,
        _ => Target != 0 ? Target : Giver,
    };

    /// <summary>TaskRecord type: 1 counts kills and other progress, 2 counts carried items.</summary>
    public int RecordType => Kind == QuestKind.Bring ? 2 : 1;

    /// <summary>Kinds whose progress the journal records (Talk and Deliver have none).</summary>
    public bool Recorded => Kind is not (QuestKind.Talk or QuestKind.Deliver);
}

public sealed class QuestBook
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, QuestBook> Loaded = [];

    private readonly Dictionary<int, QuestDefinition> _byId;

    /// <summary>A book of these quests alone, beside the server's own (for checks of a quest that is not in the data).</summary>
    public static QuestBook Of(IEnumerable<QuestDefinition> quests) => new(quests.ToList(), []);

    private QuestBook(List<QuestDefinition> quests, Dictionary<int, FormerDemand> former)
    {
        Quests = quests;
        _byId = quests.ToDictionary(quest => quest.Id);
        ByGiver = quests.Where(quest => quest.Giver != 0).ToLookup(quest => quest.Giver);
        // a choice closes both ways, whichever of the two names the other
        foreach (QuestDefinition quest in quests)
            foreach (int other in quest.Excludes)
                if (_byId.TryGetValue(other, out QuestDefinition? closed) && !closed.Excludes.Contains(quest.Id)) closed.Excludes.Add(quest.Id);
        Predecessors = ChainPredecessors(quests, _byId);
        foreach ((int id, FormerDemand demand) in former)
            if (_byId.TryGetValue(id, out QuestDefinition? quest)) _former[id] = (demand.Until, demand.Of(quest));
    }

    /// <summary>
    /// The steps a quest follows in its chain: the quests whose Next it is (CompleteQuest starts Next on completion), for a
    /// quest without prerequisites of its own. A loop back to an earlier step (a repeatable round) is not a predecessor.
    /// </summary>
    public ILookup<int, int> Predecessors { get; }

    private static ILookup<int, int> ChainPredecessors(List<QuestDefinition> quests, Dictionary<int, QuestDefinition> byId)
    {
        var links = new List<(int Step, int Before)>();
        foreach (QuestDefinition quest in quests)
        {
            if (quest.Next == 0 || quest.Next == quest.Id || !byId.TryGetValue(quest.Next, out QuestDefinition? next)) continue;
            if (next.Prerequisites.Count > 0 || next.PrerequisiteAny.Count > 0) continue;
            // the chain from the follow-up must not lead back to this quest
            bool loop = false;
            var seen = new HashSet<int>();
            for (QuestDefinition? step = next; step != null && step.Next != 0 && seen.Add(step.Id); step = byId.GetValueOrDefault(step.Next))
                if (step.Next == quest.Id) { loop = true; break; }
            if (!loop) links.Add((next.Id, quest.Id));
        }
        return links.ToLookup(link => link.Step, link => link.Before);
    }

    /// <summary>
    /// Where the character stands in the quest's chain allows it: its prerequisites done (all of them, and one of the
    /// alternatives), and a chain follow-up only after the step before it (one of them, when several lead to it). The one
    /// position rule for the dialogue offer, the quest marks and the population bots (ClientSession.QuestAvailable,
    /// ActivitySimulator.Eligible).
    /// </summary>
    /// <summary>
    /// The quest's level window for a captain of this (profession) level: the minimum always, the maximum keeps a beginner's
    /// task from a veteran but does not cut off a chain begun inside it (the next step of a chain whose previous step is done
    /// comes whatever the level: the Profession Mentor's 740-766 all say 1-20 in Tasks.ini, and a captain who has grown past 20
    /// on the way still reaches 766) [server]. The one rule for ClientSession.QuestAvailable and the population simulator.
    /// </summary>
    public bool LevelWindowOpen(QuestDefinition quest, int level, Func<int, bool> done)
    {
        if (quest.MinLevel > 0 && level < quest.MinLevel) return false;
        return quest.MaxLevel <= 0 || level <= quest.MaxLevel
               || !done(quest.Id) && quest.Prerequisites.Concat(Predecessors[quest.Id]).Any(id => done(id) && Find(id)?.Next == quest.Id);
    }

    /// <summary>The skills a quest asks for: each of MinSkills, of MinAnySkill the one nearest to its level, and the best weapon
    /// skill for MinWeapon (Key "").</summary>
    public static IEnumerable<(string Key, int Have, int Want)> SkillGates(QuestDefinition quest, Func<string, int> level)
    {
        foreach ((string key, int want) in quest.MinSkills) yield return (key, level(key), want);
        if (quest.MinAnySkill.Count > 0)
            yield return quest.MinAnySkill.Select(any => (any.Key, Have: level(any.Key), Want: any.Value)).MaxBy(gate => gate.Have - gate.Want);
        if (quest.MinWeapon > 0) yield return ("", QuestRewards.WeaponSkills.Max(level), quest.MinWeapon);
    }

    public bool StepReached(QuestDefinition quest, Func<int, bool> done)
    {
        // 93208 (the alliance's first expedition) also counts as done once its 0.70 alias 93605 is
        if (quest.StepOf != 0 && done(quest.StepOf)) return false;
        if (quest.Prerequisites.Any(id => !done(id) && !(id == 93208 && done(93605)))) return false;
        if (quest.PrerequisiteAny.Count > 0 && !quest.PrerequisiteAny.Any(done)) return false;
        return !Predecessors.Contains(quest.Id) || Predecessors[quest.Id].Any(done);
    }

    public IReadOnlyList<QuestDefinition> Quests { get; }

    public ILookup<int, QuestDefinition> ByGiver { get; }

    public QuestDefinition? Find(int id) => _byId.GetValueOrDefault(id);

    /// <summary>The step that stands behind this one in a chain without being part of it (QuestDefinition.After), or null.</summary>
    public QuestDefinition? StepAfter(int id) => Quests.FirstOrDefault(quest => quest.After != 0 && quest.After == id);

    private readonly Dictionary<int, (int Until, QuestDefinition Quest)> _former = [];

    /// <summary>
    /// The task as this captain took it: today's definition, or for one taken before its demand went back to the 0.70 text
    /// (QuestProgress.Terms not above FormerDemand.Until) the same task with its former demand (data/game/quest-former-demands.json).
    /// Use it for every open task; <see cref="Find"/> is for offers and finished ones.
    /// </summary>
    public QuestDefinition? TaskOf(QuestProgress progress)
        => _former.TryGetValue(progress.Id, out (int Until, QuestDefinition Quest) former) && progress.Terms <= former.Until ? former.Quest : Find(progress.Id);

    /// <summary>What a task asked for before its demand changed (data/game/quest-former-demands.json); the pay is today's.</summary>
    private sealed class FormerDemand
    {
        /// <summary>The last QuestProgress.Terms with this demand: 0 the Merchant Guild's (2026-12-24), 1 the Ares errands' (2026-12-25).</summary>
        public int Until { get; set; }
        public string Name { get; set; } = "";
        /// <summary>Giver and target of then, where they are not today's giver.</summary>
        public int Giver { get; set; }
        public int Target { get; set; }
        public string TargetName { get; set; } = "";
        public List<QuestItem> GiveItems { get; set; } = [];
        public string Done { get; set; } = "";
        public QuestKind Kind { get; set; } = QuestKind.Bring;
        public string Item { get; set; } = "";
        public int Count { get; set; } = 1;
        public List<QuestItem> Requires { get; set; } = [];
        public int Fee { get; set; }
        public string Offer { get; set; } = "";

        public QuestDefinition Of(QuestDefinition quest)
        {
            QuestDefinition former = JsonSerializer.Deserialize<QuestDefinition>(JsonSerializer.Serialize(quest, EmulatorSettings.Json), EmulatorSettings.Json)!;
            former.Kind = Kind;
            if (Name.Length > 0) former.Name = Name;
            if (Giver != 0) former.Giver = Giver;
            former.Target = Target != 0 ? Target : former.Giver;
            former.ReturnNpc = 0;
            former.Item = Item;
            former.TargetName = TargetName.Length > 0 ? TargetName : Item;
            former.Targets = [];
            former.GiveItems = GiveItems;
            if (Done.Length > 0) (former.Done, former.DoneKey) = (Done, "");
            former.Count = Count;
            former.Requires = Requires;
            former.Fee = Fee;
            former.ExactSilver = 0;
            former.Gain = false;
            former.Offer = Offer;
            // the client's text names today's goods
            former.OfferKey = "";
            former.JournalKey = "";
            former.Journal = "";
            return former;
        }
    }

    private sealed class FormerFile
    {
        public Dictionary<int, FormerDemand> Quests { get; set; } = [];
    }

    private static Dictionary<int, FormerDemand> FormerDemands(EmulatorSettings settings)
    {
        string path = Path.Combine(settings.Root, "data", "game", "quest-former-demands.json");
        if (!File.Exists(path)) return [];
        try
        {
            return JsonSerializer.Deserialize<FormerFile>(File.ReadAllText(path), EmulatorSettings.Json)?.Quests ?? [];
        }
        catch (Exception exception) when (exception is JsonException or IOException or NotSupportedException)
        {
            Log.Warn("Quests", $"Could not read {path}: {exception.Message}");
            return [];
        }
    }

    /// <summary>Quests that cannot be completed in the loaded world (QuestCompletability), with the reasons: never offered.</summary>
    public IReadOnlyDictionary<int, string> Hidden => _hidden;

    private readonly Dictionary<int, string> _hidden = [];

    public bool IsHidden(int id) => _hidden.ContainsKey(id);

    /// <summary>An exchange nobody is offered any more that takes silver and has no article to give (the Purified and Refined gear of
    /// 151-158, 162-172 and 429-432, the festival clothes of 93, 94, 131 and 144, whose prize is no article of the game, and the
    /// lobster specimen of 107): whoever still has it open keeps what he carries. WithdrawnExchangeTests holds the list.</summary>
    public bool Withdrawn(QuestDefinition quest) => quest.Fee > 0 && quest.RewardItems.Count == 0 && IsHidden(quest.Id);

    public void Hide(IEnumerable<QuestProblem> problems)
    {
        lock (_hidden)
        {
            _hidden.Clear();
            foreach (IGrouping<int, QuestProblem> quest in problems.GroupBy(p => p.Quest))
                _hidden[quest.Key] = string.Join("; ", quest.Select(p => p.Reason));
        }
    }

    public int IndexOf(QuestDefinition quest)
    {
        for (int i = 0; i < Quests.Count; i++)
            if (Quests[i].Id == quest.Id) return i;
        return -1;
    }

    private sealed class GeneratedFile
    {
        public List<QuestDefinition> Quests { get; set; } = [];
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Paths = new();

    public static QuestBook For(EmulatorSettings settings)
    {
        // asked for on every quest look-up: the full path of the root's quests.json is worked out once
        string path = Paths.GetOrAdd(settings.Root, root => Path.GetFullPath(Path.Combine(root, "data\\game\\quests.json")));
        lock (Gate)
        {
            if (Loaded.TryGetValue(path, out QuestBook? book)) return book;
            List<QuestDefinition> quests = File.Exists(path)
                ? JsonSerializer.Deserialize<List<QuestDefinition>>(File.ReadAllText(path), EmulatorSettings.Json) ?? []
                : [];
            quests = quests.Where(quest => quest.Id > 0).DistinctBy(quest => quest.Id).ToList();
            int hand = quests.Count;
            var ids = quests.Select(quest => quest.Id).ToHashSet();
            string generated = Path.Combine(GeneratedContent.Folder(settings), "quests.json");
            if (File.Exists(generated))
            {
                try
                {
                    foreach (QuestDefinition quest in JsonSerializer.Deserialize<GeneratedFile>(File.ReadAllText(generated), EmulatorSettings.Json)?.Quests ?? [])
                        if (quest.Id > 0 && ids.Add(quest.Id)) quests.Add(quest);
                }
                catch (Exception exception) when (exception is JsonException or IOException or NotSupportedException)
                {
                    Log.Warn("Quests", $"Could not read {generated}: {exception.Message}");
                }
            }
            int generatedOnes = quests.Count - hand;
            foreach (string companies in new[] { "company-quests.json", "tutorial-steps.json" }.Select(name => Path.Combine(Path.GetDirectoryName(path)!, name)).Where(File.Exists))
            {
                try
                {
                    foreach (QuestDefinition quest in JsonSerializer.Deserialize<List<QuestDefinition>>(File.ReadAllText(companies), EmulatorSettings.Json) ?? [])
                        if (quest.Id > 0 && ids.Add(quest.Id)) quests.Add(quest);
                }
                catch (Exception exception) when (exception is JsonException or IOException or NotSupportedException)
                {
                    Log.Warn("Quests", $"Could not read {companies}: {exception.Message}");
                }
            }
            Log.Info("Quests", $"{hand} hand-made + {generatedOnes} generated + {quests.Count - hand - generatedOnes} company and tutorial quest(s)");
            return Loaded[path] = new QuestBook(quests, FormerDemands(settings));
        }
    }
}
