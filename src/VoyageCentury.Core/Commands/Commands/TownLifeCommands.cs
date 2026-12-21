using System.Globalization;
using System.Text;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>
/// City life (OpenVCO addition, docs/city-life.md; docs/protocol.md "City life"). Client words:
/// "TownLife Gossip" answers the script "TownGossip &lt;culture&gt; &lt;place&gt; &lt;count&gt; (&lt;kind&gt; &lt;tok line&gt;)..." (<see cref="TownLife"/>);
/// "TownLife Seats" answers "TownSeats &lt;scene&gt; &lt;count&gt; (&lt;x&gt; &lt;y&gt; &lt;z&gt; &lt;heading&gt; &lt;kind&gt; &lt;standX&gt; &lt;standZ&gt; &lt;held 0|1&gt;)..."
/// (<see cref="SeatBoard"/>); "TownLife Sit &lt;index&gt;" sits the player on that seat (a system message says why not);
/// "TownLife Zones" answers "TownZones &lt;scene&gt; &lt;count&gt; (&lt;x&gt; &lt;z&gt; &lt;radius&gt;)...": the monster zones of the scene
/// (MonsterZones), where townsfolk neither stand nor walk (docs/city-life.md "Settled ground").
/// </summary>
public sealed class TownLifeCommands : ITextCommand
{
    public IEnumerable<string> Names => ["TownLife"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length < 2) return false;
        switch (words[1])
        {
            case "Gossip":
            {
                List<(string Kind, string Text)> lines = TownLife.Lines(session);
                string culture = TownLife.CultureOf(session.Context, session.Scene);
                string place = TownLife.PlaceOf(session.Context, session.Scene, session.AtSea);
                var reply = new StringBuilder("TownGossip ").Append(UiPackets.Token(culture.Length > 0 ? culture : "-")).Append(' ').Append(place).Append(' ').Append(lines.Count);
                foreach ((string kind, string text) in lines) reply.Append(' ').Append(kind).Append(' ').Append(UiPackets.Token(text));
                session.Send(ChatPackets.Script(0, reply.ToString()), "(town gossip)");
                return true;
            }
            case "Seats":
            {
                SeatBoard board = SeatBoard.Of(session.Context);
                IReadOnlyList<SeatPlace> seats = board.Seats(session.Scene);
                HashSet<int> held = [.. board.Held(session.Scene)];
                var reply = new StringBuilder("TownSeats ").Append(session.Scene.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(seats.Count);
                foreach (SeatPlace s in seats)
                    reply.Append(' ').Append(F(s.X)).Append(' ').Append(F(s.Y)).Append(' ').Append(F(s.Z)).Append(' ').Append(s.Heading.ToString(CultureInfo.InvariantCulture))
                        .Append(' ').Append(s.Kind).Append(' ').Append(F(s.StandX)).Append(' ').Append(F(s.StandZ)).Append(held.Contains(s.Index) ? " 1" : " 0");
                session.Send(ChatPackets.Script(0, reply.ToString()), "(seats)");
                return true;
            }
            case "Zones":
            {
                IReadOnlyList<VoyageCentury.Core.Data.MonsterZones.Zone> zones = VoyageCentury.Core.Data.MonsterZones.Of(session.Context.Data, session.Scene);
                var reply = new StringBuilder("TownZones ").Append(session.Scene.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(zones.Count);
                foreach (var zone in zones) reply.Append(' ').Append(F(zone.X)).Append(' ').Append(F(zone.Z)).Append(' ').Append(F(zone.Radius));
                session.Send(ChatPackets.Script(0, reply.ToString()), "(town zones)");
                return true;
            }
            case "Sit" when words.Length >= 3 && int.TryParse(words[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int index):
            {
                string? why = session.SitOnSeat(index);
                if (why != null) session.SystemMessage(why);
                return true;
            }
            default:
                return false;
        }
    }

    private static string F(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
