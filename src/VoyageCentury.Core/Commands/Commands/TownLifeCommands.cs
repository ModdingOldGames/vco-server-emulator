using System.Globalization;
using System.Text;
using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>
/// City life (OpenVCO addition, docs/city-life.md; docs/protocol.md "City life"). Client words:
/// "TownLife Gossip" answers the script "TownGossip &lt;culture&gt; &lt;place&gt; &lt;count&gt; (&lt;kind&gt; &lt;tok line&gt;)..." (<see cref="TownLife"/>);
/// before it comes "TownWatch &lt;scene&gt; &lt;model&gt;": the look of the night watch, the soldier of this city (0 = the client's own choice);
/// "TownLife Seats" answers "TownSeats &lt;scene&gt; &lt;count&gt; (&lt;x&gt; &lt;y&gt; &lt;z&gt; &lt;heading&gt; &lt;kind&gt; &lt;standX&gt; &lt;standZ&gt; &lt;held 0|1&gt;)..."
/// (<see cref="SeatBoard"/>); "TownLife Sit &lt;index&gt;" sits the player on that seat (a system message says why not);
/// "TownLife Outdoor" answers "TownOutdoor &lt;scene&gt; &lt;count&gt; (&lt;index&gt;)...": which of those are seats out of doors a loitering bot may use;
/// "TownLife Props" answers "TownProps &lt;scene&gt; &lt;count&gt; (&lt;prop&gt; &lt;x&gt; &lt;y&gt; &lt;z&gt; &lt;heading&gt;)...": the benches, stools, stumps and crates
/// put down in a town (SeatProps), which only our own client asks for and draws;
/// "TownLife Zones" answers "TownZones &lt;scene&gt; &lt;count&gt; (&lt;x&gt; &lt;z&gt; &lt;radius&gt;)...": the monster zones of the scene
/// (MonsterZones), where townsfolk neither stand nor walk (docs/city-life.md "Settled ground");
/// "TownLife Devout" answers "TownDevout ..." with the beggars, monks and worshippers of the scene (<see cref="TownDevout"/>);
/// "TownLife Voices" answers "TownVoices &lt;scene&gt; &lt;tongue|-&gt; &lt;count&gt; (&lt;npc&gt; &lt;tongue&gt; &lt;seller 0|1&gt;)...": the language of the townsfolk and of
/// the NPCs of a scene, as far as there are recorded words for it (<see cref="TownVoices"/>); before it
/// "TownVoicePlaces &lt;scene&gt; &lt;count&gt; (&lt;npc&gt; &lt;place&gt;)...", which keeps neighbours from sharing a voice.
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
                foreach ((string kind, string text) in lines) reply.Append(' ').Append(kind).Append(' ').Append(UiPackets.Token(session.Tr(text)));
                // before the gossip, which lets the crowd in
                session.Send(ChatPackets.Script(0, FormattableString.Invariant($"TownWatch {session.Scene} {TownLife.WatchOf(session.Context, session.Scene)}")), "(night watch)");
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
            case "Outdoor":
            {
                IReadOnlyList<int> outdoor = SeatBoard.Of(session.Context).Outdoor(session.Scene);
                session.Send(ChatPackets.Script(0, FormattableString.Invariant($"TownOutdoor {session.Scene} {outdoor.Count}") + string.Concat(outdoor.Select(i => FormattableString.Invariant($" {i}")))), "(seats out of doors)");
                return true;
            }
            case "Props":
            {
                IReadOnlyList<PlacedSeat> props = SeatBoard.Of(session.Context).Props(session.Scene);
                var reply = new StringBuilder("TownProps ").Append(session.Scene.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(props.Count);
                foreach (PlacedSeat p in props)
                    reply.Append(' ').Append(p.Prop).Append(' ').Append(F(p.X)).Append(' ').Append(F(p.Y)).Append(' ').Append(F(p.Z)).Append(' ').Append(p.Heading.ToString(CultureInfo.InvariantCulture));
                session.Send(ChatPackets.Script(0, reply.ToString()), "(town props)");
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
            case "Devout":
                session.Send(ChatPackets.Script(0, Devout(session)), "(beggars, monks, worshippers)");
                return true;
            case "Voices":
            {
                List<TownVoices.Speaker> speakers = TownVoices.Speakers(session.Context, session.Scene);
                string town = TownVoices.TongueOf(session.Context, session.Scene);
                Dictionary<int, int> places = TownVoices.Places(session.Context, session.Scene);
                var where = new StringBuilder("TownVoicePlaces ").Append(session.Scene.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(places.Count);
                foreach ((int npc, int place) in places) where.Append(' ').Append(npc.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(place.ToString(CultureInfo.InvariantCulture));
                session.Send(ChatPackets.Script(0, where.ToString()), "(voices of neighbours)");
                var reply = new StringBuilder("TownVoices ").Append(session.Scene.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(town.Length > 0 ? town : "-").Append(' ').Append(speakers.Count);
                foreach (TownVoices.Speaker s in speakers) reply.Append(' ').Append(s.Npc.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(s.Tongue).Append(s.Seller ? " 1" : " 0");
                session.Send(ChatPackets.Script(0, reply.ToString()), "(tongues)");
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

    /// <summary>"TownDevout &lt;scene&gt; &lt;people&gt; (&lt;kind&gt; &lt;model&gt; &lt;dye|-&gt; &lt;size&gt; &lt;legs|-&gt; &lt;hands|-&gt; &lt;lift&gt; &lt;props,|-&gt; &lt;speech&gt; &lt;x&gt; &lt;y&gt; &lt;z&gt;
    /// &lt;heading&gt;)... &lt;lines&gt; (&lt;speech&gt; &lt;plea 0|1&gt; &lt;tok line&gt;)...": who walks has no legs and no place (0 0 0 0).
    /// "carpet &lt;variant&gt; - 1 - - 0 - - &lt;x&gt; &lt;y&gt; &lt;z&gt; &lt;heading&gt;" counts as one of them and is followed by its three smokers.</summary>
    private static string Devout(ClientSession session)
    {
        TownDevout.Book book = TownDevout.Of(session.Context);
        TownDevout.Town? town = session.AtSea ? null : book.In(session.Scene);
        List<TownDevout.Person> all = town == null ? [] : [.. town.People, .. town.Walkers.Select(w => new TownDevout.Person { Look = w })];
        all.RemoveAll(p => !book.Looks.ContainsKey(p.Look));
        List<TownDevout.Carpet> carpets = town == null ? [] : [.. town.Carpets.Where(c => c.Men.Count == CoffeeRound.Seats.Count && c.Men.All(book.Looks.ContainsKey))];
        var reply = new StringBuilder("TownDevout ").Append(session.Scene.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(all.Count + carpets.Count * (1 + CoffeeRound.Seats.Count));
        string word(string s) => s.Length > 0 ? s : "-";
        void add(TownDevout.Person p)
        {
            TownDevout.Look l = book.Looks[p.Look];
            reply.Append(' ').Append(l.Kind).Append(' ').Append(l.Model.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(word(l.Dye)).Append(' ').Append(F(l.Size))
                .Append(' ').Append(word(l.Legs)).Append(' ').Append(word(l.Hands)).Append(' ').Append(F(l.Lift)).Append(' ').Append(word(string.Join(',', l.Props))).Append(' ').Append(l.Speech)
                .Append(' ').Append(F(p.X)).Append(' ').Append(F(p.Y)).Append(' ').Append(F(p.Z)).Append(' ').Append(p.Heading.ToString(CultureInfo.InvariantCulture));
        }
        foreach (TownDevout.Person p in all) add(p);
        foreach (TownDevout.Carpet c in carpets)
        {
            reply.Append(" carpet ").Append(c.Variant.ToString(CultureInfo.InvariantCulture)).Append(" - 1 - - 0 - - ").Append(F(c.X)).Append(' ').Append(F(c.Y)).Append(' ').Append(F(c.Z)).Append(' ').Append(c.Heading.ToString(CultureInfo.InvariantCulture));
            double yaw = c.Heading * Math.PI / 1800;
            for (int i = 0; i < c.Men.Count; i++)
            {
                (System.Numerics.Vector3 seat, float turn) = CoffeeRound.Seats[i];
                add(new TownDevout.Person
                {
                    Look = c.Men[i], X = c.X + seat.X * (float)Math.Cos(yaw) + seat.Z * (float)Math.Sin(yaw), Y = c.Y, Z = c.Z - seat.X * (float)Math.Sin(yaw) + seat.Z * (float)Math.Cos(yaw),
                    Heading = (c.Heading + (int)(turn * 10) + 3600) % 3600,
                });
            }
        }
        var lines = new List<(string Speech, int Plea, string Text)>();
        foreach (string speech in all.Select(p => p.Look).Concat(carpets.SelectMany(c => c.Men)).Select(l => book.Looks[l].Speech).Distinct())
            if (book.Speech.TryGetValue(speech, out TownDevout.Words? words))
            {
                lines.AddRange(words.Pleas.Select(t => (speech, 1, t)));
                lines.AddRange(words.Lines.Select(t => (speech, 0, t)));
            }
        reply.Append(' ').Append(lines.Count);
        foreach ((string speech, int plea, string text) in lines) reply.Append(' ').Append(speech).Append(' ').Append(plea).Append(' ').Append(UiPackets.Token(session.Tr(text)));
        return reply.ToString();
    }

    private static string F(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
