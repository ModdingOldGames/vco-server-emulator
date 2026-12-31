using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Board steps (QuestKind.Board: a ship to be taken on her deck) said plainly: what this captain still lacks for a boarding, a
/// word when a wanted ship comes up and when she sinks instead. A player sank several Crete Iron Hands for a step that wants
/// one boarded, and nothing told him (Supremus 2026-12-27).
/// </summary>
public sealed partial class ClientSession
{
    private const string GrapplingStunt = "US_HOOK";
    private const string FirstHook = "IDName00003584";
    /// <summary>Fewer healthy sailors than this share of the berths are named as missing. A boarding needs one [server].</summary>
    private const int BoardCrewPercent = 50;

    /// <summary>Something a boarding needs and this captain lacks: the sentence, and what to go for (a link in journal and tracker).</summary>
    private sealed record BoardNeed(ObjectivePart Said, string Goal = "", JournalSpot[]? Spots = null);

    private JournalSpot[]? _hookYards, _tutors;

    /// <summary>The open Board steps this ship would count for.</summary>
    private IEnumerable<QuestDefinition> BoardStepsFor(string ship)
        => RecordedQuests().Where(row => row.Quest.Kind == QuestKind.Board && row.Progress.Count < Math.Max(1, row.Quest.Count)
            && row.Quest.TargetName.Length > 0 && NameMatches(row.Quest.TargetName, ship)).Select(row => row.Quest);

    /// <summary>A ship an open Board step of this captain asks for.</summary>
    public bool WantsBoarded(string ship) => BoardStepsFor(ship).Any();

    /// <summary>What this captain lacks to board a ship (GrappleStunt's own rules, and enough hands): empty when he can throw.</summary>
    private List<BoardNeed> BoardNeeds()
    {
        var needs = new List<BoardNeed>();
        int stunt = UniqueSkillLevel(GrapplingStunt);
        if (stunt <= 0)
        {
            int wanted = StuntSkillLevelFor(GrapplingStunt, 1), have = SkillLevel(StuntSkill(GrapplingStunt));
            ObjectivePart said = have < wanted
                ? Objective("you haven't learned the stunt Grappling: it needs Sea Battle at level {0}, yours is {1}, and a Skill Tutor teaches it", Named(wanted.ToString()), Named(have.ToString()))
                : Objective("you haven't learned the stunt Grappling: a Skill Tutor teaches it");
            needs.Add(new(said, "Grappling", have < wanted && have > 0 ? null : _tutors ??= PlacesOf(npc => npc.Name == "Skill Tutor")));
        }
        string hook = Character.ShipHook;
        if (hook.Length == 0)
        {
            bool aboard = new[] { ViewId.ShipEquip, ViewId.BagItems, ViewId.BagEquip }.Any(view => OwnSlots(view)?.Values
                .Any(item => ItemCatalog.Text(item.Name, "GoodsType") == HookGoodsType) == true);
            needs.Add(aboard
                ? new(Objective("your grappling hook isn't fitted: right-click it in port"))
                : new(Objective("your ship has no grappling hook: a shipyard sells it"), "Grappling Hook",
                    _hookYards ??= PlacesOf(npc => npc.Shop?.Values.Any(shelf => shelf.Contains(FirstHook)) == true)));
        }
        else if (DurabilityMax(hook) > 0 && ArmDurability(hook, ram: false) <= 0)
            needs.Add(new(Objective("your grappling hook is worn out: a shipyard repairs it")));
        else if (stunt > 0 && ItemCatalog.Number(hook, "Level", 1) > stunt)
            needs.Add(new(Objective("your grappling hook needs the stunt Grappling at level {0}, yours is {1}", Named(ItemCatalog.Number(hook, "Level", 1).ToString()), Named(stunt.ToString()))));
        if (Character.Sailors * 100 < FleetSailorsMax * BoardCrewPercent || Character.Sailors <= 0)
            needs.Add(new(Objective("you have only {0} healthy sailors of {1}: hire more in port", Named(Character.Sailors.ToString()), Named(FleetSailorsMax.ToString()))));
        return needs;
    }

    private JournalSpot[] PlacesOf(Func<NpcDefinition, bool> who)
        => Context.Data.Npcs.Values.Where(npc => npc.Scene > 0 && who(npc)).Select(npc => new JournalSpot(npc.Scene, npc.X, npc.Z)).ToArray();

    /// <summary>A Board step in the journal: that sinking is no use, then each thing missing, in the player's language.</summary>
    private IEnumerable<string> BoardLines(QuestDefinition quest)
    {
        if (quest.Kind != QuestKind.Board) yield break;
        yield return Tr(BoardRule);
        foreach (BoardNeed need in BoardNeeds()) yield return StillMissing(need);
    }

    private const string BoardRule = "Throw the grappling hooks and win on her deck. Sinking her doesn't count.";

    private string StillMissing(BoardNeed need)
    {
        ObjectivePart whole = Objective("Still missing: {0}", need.Said);
        string line = (English ? whole.English : whole.Own).TrimEnd('.', '。');
        return char.ToUpperInvariant(line[0]) + line[1..] + (Language == "zh" ? "。" : ".");
    }

    /// <summary>The links to what is missing, before the link to the ship (the talk window leads to the first).</summary>
    private IEnumerable<JournalHunt> BoardErrands()
        => BoardNeeds().Where(need => need.Spots is { Length: > 0 }).Select(need =>
        {
            ObjectivePart goal = Named(need.Goal), line = Objective("First: {0}", goal);
            return new JournalHunt(English ? goal.English : goal.Own, 0, 1, need.Spots!, Line: English ? line.English : line.Own, Errand: true);
        });

    /// <summary>A Board step begins: what he lacks for it, in one go.</summary>
    private void TellBoardNeeds(QuestDefinition quest)
    {
        if (quest.Kind != QuestKind.Board) return;
        foreach (BoardNeed need in BoardNeeds()) SystemMessage(StillMissing(need), SystemMessageKind.Prompt);
    }

    private readonly HashSet<int> _boardTold = [];

    /// <summary>A ship comes up for a fight, or takes the first hit: told once that she is to be boarded. Quest battles say so in
    /// their own words, and their ships can't be sunk by fire.</summary>
    internal void TellToBoard(SeaNpcDefinition ship)
    {
        if (IsBot || ship.KeepAfloatPercent > 0 || _boardTold.Contains(ship.Id) || !WantsBoarded(ship.Name)) return;
        if (_boardTold.Count > 200) _boardTold.Clear();
        _boardTold.Add(ship.Id);
        SystemMessage($"{ship.Name}: this one is to be boarded, not sunk.", SystemMessageKind.Prompt);
        if (BoardNeeds().FirstOrDefault() is { } need) SystemMessage(StillMissing(need), SystemMessageKind.Prompt);
    }

    /// <summary>A ship went down that a Board step wanted taken.</summary>
    internal void TellBoardingLost(string ship)
    {
        if (!IsBot && WantsBoarded(ship))
            SystemMessage("She went down. This task needs her taken: throw the grappling hooks and win on her deck.", SystemMessageKind.Prompt);
    }
}
