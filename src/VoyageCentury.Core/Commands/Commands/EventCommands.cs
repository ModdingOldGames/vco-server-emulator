using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>
/// "Events [all]": the 2008-2009 events of the 0.70 research (research070.json Events; research secH [high]) running this month,
/// or all of them, with where they took place and what they paid, and which of them run on this server now (EventDirectory:
/// their NPCs, turn-ins and monsters; GM /event force &lt;key&gt; runs one out of season).
/// </summary>
public sealed class EventCommands : ITextCommand
{
    public IEnumerable<string> Names => ["Events"];

    /// <summary>Events of the month (1-12), or all of them.</summary>
    public static IEnumerable<EventRule070> Running(Research070Rules research, int month)
        => research.Events.Where(e => month == 0 || e.Months.Contains(month));

    public bool Execute(ClientSession session, string[] words)
    {
        bool all = words.Length > 1 && words[1].Equals("all", StringComparison.OrdinalIgnoreCase);
        List<EventRule070> events = Running(session.Context.Data.Research070, all ? 0 : GameClock.Now.Month).ToList();
        if (events.Count == 0)
        {
            session.SystemMessage(all ? "No events are known." : "No event runs this month (\"Events all\" lists them all).");
            return true;
        }
        foreach (EventRule070 e in events)
            session.SystemMessage($"{e.Name}: {e.When}. {e.Where}. Rewards: {e.Rewards}");
        session.SystemMessage("On this server " + EventDirectory.Of(session.Context).Describe());
        return true;
    }
}
