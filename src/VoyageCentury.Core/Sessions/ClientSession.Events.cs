using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The player's side of the 2008-2009 events (EventDirectory, events.json): event NPC options (turn-ins, the regatta,
/// "about"), event monster kills, gathering drops and regatta checkpoints; the Roman Arena and Oslo Fleet Contention options.
/// </summary>
public sealed partial class ClientSession
{
    private EventDirectory Events => EventDirectory.Of(Context);

    /// <summary>Sends an NPC the player may see (event NPCs only while their event runs).</summary>
    public void ShowNpc(NpcDefinition npc)
    {
        // a doorkeeper of one of our halls is only there for those whose client cannot go in
        if (npc.Doorkeeper && OpensRooms || !RoomStates.Finds(this, npc)) return;
        if (Events.Visible(npc) && !IsHiddenVaultChest(npc)) SendNpc(npc);
    }

    /// <summary>Female look (CharacterSex: even Face, else even BodyType).</summary>
    public bool IsFemale => CharacterSex.IsFemale(Character);

    private static string PeriodKey(string once) => once switch
    {
        "day" => GameClock.Now.ToString("yyyy-MM-dd"),
        "month" => GameClock.Now.ToString("yyyy-MM"),
        "event" => GameClock.Now.ToString("yyyy"),
        _ => "",
    };

    /// <summary>Options 700-733 (EventOptions); true when handled.</summary>
    public bool HandleEventOption(int target, int option)
    {
        if (option is < EventOptions.FirstTurnIn or > EventOptions.FleetStatus) return false;
        string reply;
        switch (option)
        {
            case EventOptions.RomanEnter:
                CloseMenu();
                reply = ArenaDirectory.Of(Context).EnterRoman(this);
                if (reply.Length == 0) return true;
                break;
            case EventOptions.RomanStanding:
                var ranking = ArenaDirectory.Of(Context).RomanRanking().Take(5).ToList();
                reply = ArenaDirectory.Of(Context).Roman == null ? $"The Roman Arena opens {ArenaDirectory.Of(Context).RomanSchedule()}."
                    : ranking.Count == 0 ? "Nobody fights in the Roman Arena yet."
                    : ArenaDirectory.Of(Context).RomanStandings(5);
                break;
            case EventOptions.FleetRegister:
                reply = FleetBattleDirectory.Of(Context).Register(this);
                break;
            case EventOptions.FleetStatus:
                reply = FleetBattleDirectory.Of(Context).Status();
                break;
            default:
                if (!Context.Data.Events.NpcIds.TryGetValue(target, out var entry)) return false;
                reply = EventOption(entry.Event, entry.Npc, option);
                break;
        }
        Send(NpcMenuPacket(target,
        [
            (DialogueEntry.Text, 0, reply),
            (DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"),
        ]), "(event dialogue)");
        return true;
    }

    private string EventOption(GameEventDefinition definition, EventNpc npc, int option)
    {
        if (!Events.Active(definition)) return $"The {definition.Title} is not on now.";
        switch (option)
        {
            case EventOptions.About:
                EventRule070? research = Context.Data.Research070.Events.FirstOrDefault(e => e.Name.Contains(definition.Research, StringComparison.OrdinalIgnoreCase));
                return research == null ? definition.Title : $"{definition.Title}: {research.Steps} Rewards: {research.Rewards}";
            case EventOptions.RaceStart:
                return StartRegatta(definition);
            case EventOptions.RaceFinish:
                return FinishRegatta(definition);
        }
        int index = option - EventOptions.FirstTurnIn;
        if (index < 0 || index >= definition.TurnIns.Count || definition.TurnIns[index].Npc != npc.Key) return "I cannot help you with that.";
        return TurnIn(definition, index);
    }

    /// <summary>An event turn-in: checks (once per period, party, articles, hunted monsters), then takes and rewards.</summary>
    public string TurnIn(GameEventDefinition definition, int index)
    {
        EventTurnIn turnIn = definition.TurnIns[index];
        string progressKey = $"turnin:{definition.Key}:{index}";
        string period = PeriodKey(turnIn.Once);
        if (period.Length > 0 && Character.EventProgress.GetValueOrDefault(progressKey) == period)
            return turnIn.Once switch { "day" => "Come back tomorrow.", "month" => "You have had your prize this month.", _ => "You have had your reward for this year's event." };
        if (turnIn.Party > 0 && (Team == null || Team.Members.Count != turnIn.Party || Team.Members.Any(m => m.Scene != Scene)))
            return $"Come back with your party of {turnIn.Party}.";
        foreach ((string item, int count) in turnIn.Needs)
            // counted where it is taken from (TakeOwned: the bag, then the ship's pages): fish in the hold count too
            if (Owned(item) < count) return $"Bring me {count} {Context.Data.NameOf(item)} (you have {Owned(item)}).";
        string year = GameClock.Now.ToString("yyyy");
        List<string> missing = turnIn.Kills.Where(k => Character.EventProgress.GetValueOrDefault($"kill:{definition.Key}:{k}") != year).ToList();
        if (missing.Count > 0)
        {
            var names = missing.Select(k => definition.Monsters.FirstOrDefault(m => m.Key == k)?.Name ?? k);
            return $"{turnIn.Kills.Count - missing.Count} of {turnIn.Kills.Count} found. Still out there: {string.Join(", ", names)}.";
        }
        var gifts = new Dictionary<string, int>(turnIn.Items);
        if (turnIn.ItemsBySex.TryGetValue(IsFemale ? "Female" : "Male", out Dictionary<string, int>? bySex))
            foreach ((string item, int count) in bySex) gifts[item] = gifts.GetValueOrDefault(item) + count;
        if (turnIn.RandomItem.Count > 0)
        {
            string pick = turnIn.RandomItem[Random.Shared.Next(turnIn.RandomItem.Count)];
            gifts[pick] = gifts.GetValueOrDefault(pick) + 1;
        }
        if (!RoomForStacks(gifts.Keys.Where(key => !Unstackable(key)), gifts.Where(g => Unstackable(g.Key)).Sum(g => g.Value))) return "Your bag is full.";

        foreach ((string item, int count) in turnIn.Needs) TakeOwnedAnywhere(item, count);
        var said = new List<string>();
        foreach ((string item, int count) in gifts)
            if (GiveItem(item, count)) said.Add($"{count} {Context.Data.NameOf(item)}");
        if (turnIn.Silver > 0)
        {
            SetMoney(Money + turnIn.Silver);
            said.Add($"{turnIn.Silver:N0} silver coins");
        }
        if (turnIn.Reputation > 0) GainReputation(turnIn.Reputation);
        foreach ((string skill, long amount) in turnIn.Experience) GainSkillExperience(skill, amount);
        if (period.Length > 0) Character.EventProgress[progressKey] = period;
        Save();
        Log.Info(Tag, $"{Name} turns in {definition.Key} #{index}");
        return said.Count == 0 && turnIn.Reputation == 0 ? "Thank you!" : $"Thank you! You receive {string.Join(", ", said)}{(turnIn.Reputation > 0 ? $" and {turnIn.Reputation} reputation" : "")}.";
    }

    /// <summary>An event monster fell (Wound): the hunt counts it and it drops one of the event's meals.</summary>
    private void OnEventMonsterKilled(MonsterDefinition monster)
    {
        if (!Context.Data.Events.MonsterIds.TryGetValue(monster.Id, out var entry)) return;
        Events.MonsterKilled(monster);
        Character.EventProgress[$"kill:{entry.Event.Key}:{entry.Monster.Key}"] = GameClock.Now.ToString("yyyy");
        int found = entry.Event.Monsters.Count(m => Character.EventProgress.GetValueOrDefault($"kill:{entry.Event.Key}:{m.Key}") == GameClock.Now.ToString("yyyy"));
        SystemMessage($"You found {monster.Name} ({found} of {entry.Event.Monsters.Count}).", SystemMessageKind.System);
        if (entry.Event.KillDrops.Count > 0)
        {
            (string item, int count) = entry.Event.KillDrops.ElementAt(Random.Shared.Next(entry.Event.KillDrops.Count));
            if (GiveItem(item, count)) SystemMessage($"It leaves {count} {Context.Data.NameOf(item)}.");
        }
    }

    /// <summary>A gathering success during an event with a gathering drop (May Day dumplings).</summary>
    private void OnEventGathered()
    {
        foreach (GameEventDefinition definition in Events.Running)
        {
            if (definition.GatherDrop is not { } drop || !CombatRules.Chance(drop.Percent)) continue;
            if (GiveItem(drop.Item, 1)) SystemMessage($"You also find 1 {Context.Data.NameOf(drop.Item)} ({definition.Title}).");
        }
    }

    // ---------------------------------------------------------------- regatta

    private string StartRegatta(GameEventDefinition definition)
    {
        if (definition.Race is not { } race) return "There is no race.";
        if (Events.FinishedToday(Name)) return "You have sailed today's regatta already.";
        Events.StartRace(Name);
        return $"The race is on! Sail to {string.Join(", then ", race.Checkpoints)} and come back to me. A teleport voids the run.";
    }

    private string FinishRegatta(GameEventDefinition definition)
    {
        if (definition.Race is not { } race) return "There is no race.";
        if (Events.RaceOf(Name) is not { } run) return "You are not racing. Start the regatta first.";
        if (run.Void)
        {
            Events.EndRace(Name);
            return "You took a shortcut no ship can sail: the run is void.";
        }
        if (run.Passed < race.Checkpoints.Count) return $"You still have to pass {string.Join(", ", race.Checkpoints.Skip(run.Passed))}.";
        Events.EndRace(Name);
        int place = Events.Finish(Name);
        long prize = place <= race.Prizes.Count ? race.Prizes[place - 1] : 0;
        if (prize > 0) SetMoney(Money + prize);
        bool item = race.Item.Length > 0 && GiveItem(race.Item, 1);
        Save();
        foreach (ClientSession other in Context.World.Sessions.Where(s => s.InWorld).ToList())
            other.SystemMessage($"{Name} finishes the {definition.Title} in place {place}!", SystemMessageKind.System);
        return $"You finish in place {place}!" + (prize > 0 ? $" Your prize: {prize:N0} silver coins" : " No prize this time") + (item ? $" and a {Context.Data.NameOf(race.Item)}." : ".");
    }

    /// <summary>Scene change hook: regatta checkpoints are passed by sailing into the checkpoint port; arriving at another
    /// port without sailing (GoHome, GM jumps, teleport articles) voids the run.</summary>
    private void OnEventSceneEntered(int previous)
    {
        if (Events.RaceOf(Name) is not { Void: false } run) return;
        GameEventDefinition? regatta = Context.Data.Events.Events.FirstOrDefault(e => e.Race != null);
        if (regatta?.Race is not { } race) return;
        (string place, string kind) = Events.PlaceOf(Scene);
        (string before, _) = Events.PlaceOf(previous);
        if (kind is not ("dock" or "city") || place.Length == 0 || place.Equals(before, StringComparison.OrdinalIgnoreCase)) return;
        bool sailed = previous != 0 && Context.Data.Scenes.IsSea(previous);
        if (!sailed)
        {
            run.Void = true;
            SystemMessage("You did not sail here: your regatta run is void.", SystemMessageKind.System);
            return;
        }
        if (run.Passed < race.Checkpoints.Count && place.Equals(race.Checkpoints[run.Passed], StringComparison.OrdinalIgnoreCase))
        {
            run.Passed++;
            SystemMessage(run.Passed < race.Checkpoints.Count ? $"Checkpoint {place} stamped ({run.Passed} of {race.Checkpoints.Count}). Next: {race.Checkpoints[run.Passed]}."
                : $"Checkpoint {place} stamped: all {race.Checkpoints.Count} passed. Back to the Race Starter!", SystemMessageKind.System);
        }
    }
}
