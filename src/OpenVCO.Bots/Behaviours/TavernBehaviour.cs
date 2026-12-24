using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Navigation;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// How many bots may sit in one tavern at once (OpenVCO addition, docs/city-life.md "Bots in taverns"): process-wide, like
    /// <see cref="SocialBoard"/>. A tavern is a tavern interior scene, or (European ports, whose tavern is part of the city
    /// scene) the city scene around its Tavern Keeper; the cap is <see cref="Cap"/> (2 by day, 4 in the
    /// evening by the town's own clock, plus one in a busy port, where 8 or more players and bots are about).
    /// </summary>
    public static class TavernBoard
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<int, HashSet<string>> Visitors = new Dictionary<int, HashSet<string>>();

        public static int Cap(int hour, int peopleAround) => Math.Min(5, (Evening(hour) ? 4 : 2) + (peopleAround >= 8 ? 1 : 0));

        /// <summary>From six in the evening until two at night, when the townsfolk fill the taverns as well.</summary>
        public static bool Evening(int hour) => hour >= 18 || hour < 2;

        public static bool TryEnter(int tavern, string bot, int cap)
        {
            lock (Sync)
            {
                if (!Visitors.TryGetValue(tavern, out HashSet<string>? set)) Visitors[tavern] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (set.Contains(bot)) return true;
                if (set.Count >= cap) return false;
                set.Add(bot);
                return true;
            }
        }

        public static void Leave(int tavern, string bot)
        {
            lock (Sync) if (Visitors.TryGetValue(tavern, out HashSet<string>? set)) set.Remove(bot);
        }

        public static int Count(int tavern) { lock (Sync) return Visitors.TryGetValue(tavern, out HashSet<string>? set) ? set.Count : 0; }

        public static void Reset() { lock (Sync) Visitors.Clear(); }
    }

    /// <summary>
    /// A bot spends an evening in the tavern (OpenVCO addition, docs/city-life.md): walks there (through the door of a tavern
    /// interior, or to the Tavern Keeper's corner of a European city), asks the server for the seats ("TownLife Seats"),
    /// sits down at a free seat by a table - next to bots already there when it can - with "TownLife Sit", and talks with the
    /// bots at its table about what it actually did (<see cref="GroupTalk"/>: its diary and abstract history), a line every
    /// half minute or so, nodding and shrugging between. After a few minutes it gets up and goes on with its day. At most
    /// <see cref="TavernBoard.Cap"/> bots per tavern; evenings weigh more. Extends the bots' idle life (LoiterBehaviour sits
    /// on ledges and benches outside; this is the tavern table).
    /// </summary>
    public sealed class TavernBehaviour : Behaviour
    {
        /// <summary>Off: no tavern visits by any bot of the process.</summary>
        public static bool Allowed { get; set; } = true;
        /// <summary>This brain's switch; off by default where idle spells are off (IdleBudget.Enabled, test assemblies).</summary>
        public bool Enabled { get; set; } = IdleBudget.Enabled;
        /// <summary>A clock of its own for the hour of the day (tests); null: the hour of the town.</summary>
        public static Func<DateTime>? Clock { get; set; }

        /// <summary>The town's hour (scene property "Hour"; one game hour is a real minute), the server's real one while none has come.</summary>
        public static int HourOf(GameClient client)
        {
            if (Clock != null) return Clock().Hour;
            return client.World.SceneProperties.TryGetValue("Hour", out object? h) && h != null && int.TryParse(Convert.ToString(h, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out int hour)
                ? hour : OpenVCO.Protocol.GameClock.Now.Hour;
        }
        /// <summary>Earliest gap (s) between two visits of one bot.</summary>
        public double Interval { get; set; } = 1500;
        /// <summary>How long a visit lasts (s), drawn between these.</summary>
        public double MinStay { get; set; } = 150;
        public double MaxStay { get; set; } = 420;

        private enum Stage { Travel, AskSeats, ToSeat, Sitting, Leaving }

        private Stage _stage;
        private int _tavern, _tavernScene;
        private float _tavernX, _tavernZ;
        private double _lastVisit = double.NegativeInfinity, _stageAt, _leaveAt, _nextLine;
        private int _seat = -1;
        private List<(int Index, float X, float Y, float Z, int Heading, float StandX, float StandZ, bool Held)>? _seats;
        private GameClient? _hooked;
        private bool _seated;

        public const string SeatKey = "Tavern.Seat";

        public override double Score(BotContext c)
        {
            if (!Allowed || !Enabled) return 0;
            if (_tavern != 0) return 0.7;
            if (!c.See.OnLand || c.Time - _lastVisit < Interval) return 0;
            if (Find(c) == null) return 0;
            int hour = HourOf(c.Client);
            double evening = TavernBoard.Evening(hour) ? 1.0 : hour >= 12 ? 0.35 : 0.15;
            return 0.25 * evening * (0.5 + (c.Persona?.Idleness ?? 0.3));
        }

        /// <summary>The port's tavern: an interior scene called "... Tavern", else the Tavern Keeper of this scene.</summary>
        private (int Key, int Scene, float X, float Z)? Find(BotContext c)
        {
            int scene = c.See.SceneId;
            if (c.Atlas.NameOf(scene).IndexOf("Tavern", StringComparison.OrdinalIgnoreCase) >= 0 && c.Atlas.KindOf(scene) == SceneKind.Interior)
                return (scene, scene, float.NaN, float.NaN);
            foreach (AtlasLink link in c.Atlas.LinksFrom(scene))
                if (c.Atlas.KindOf(link.TargetScene) == SceneKind.Interior && c.Atlas.NameOf(link.TargetScene).IndexOf("Tavern", StringComparison.OrdinalIgnoreCase) >= 0)
                    return (link.TargetScene, link.TargetScene, float.NaN, float.NaN);
            AtlasNpc? keeper = c.Atlas.NpcsIn(scene).FirstOrDefault(n => n.Name.Equals("Tavern Keeper", StringComparison.OrdinalIgnoreCase));
            return keeper != null ? (scene, scene, keeper.X, keeper.Z) : ((int, int, float, float)?)null;
        }

        public override void Start(BotContext c)
        {
            _lastVisit = c.Time;
            if (_tavern != 0) return;
            var found = Find(c);
            if (found == null) return;
            int hour = HourOf(c.Client);
            int around = c.See.Players.Count(p => !p.Name.Equals(c.See.Name, StringComparison.OrdinalIgnoreCase));
            if (!TavernBoard.TryEnter(found.Value.Key, c.See.Name, TavernBoard.Cap(hour, around))) return;
            (_tavern, _tavernScene, _tavernX, _tavernZ) = found.Value;
            _stage = Stage.Travel;
            _stageAt = c.Time;
            _seat = -1;
            _seats = null;
            _seated = false;
            c.Log($"tavern: off to {c.Atlas.NameOf(_tavernScene)}");
        }

        private void Hook(BotContext c)
        {
            if (_hooked == c.Client) return;
            _hooked = c.Client;
            c.Client.ScriptReceived += m =>
            {
                if (m.Text == null || !m.Text.StartsWith("TownSeats ", StringComparison.Ordinal)) return;
                _seats = ParseSeats(m.Text);
            };
        }

        /// <summary>Reads "TownSeats scene count (x y z heading kind standX standZ held)...".</summary>
        public static List<(int Index, float X, float Y, float Z, int Heading, float StandX, float StandZ, bool Held)> ParseSeats(string text)
        {
            var list = new List<(int, float, float, float, int, float, float, bool)>();
            string[] w = text.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length < 3) return list;
            float F(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
            for (int i = 3, n = 0; i + 7 < w.Length; i += 8, n++)
                if (!w[i + 4].StartsWith("ledge", StringComparison.Ordinal)) // no quay edges for a tavern guest
                    list.Add((n, F(w[i]), F(w[i + 1]), F(w[i + 2]), int.Parse(w[i + 3], CultureInfo.InvariantCulture), F(w[i + 5]), F(w[i + 6]), w[i + 7] == "1"));
            return list;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (_tavern == 0) return BehaviourResult.Failed;
            Hook(c);
            switch (_stage)
            {
                case Stage.Travel:
                {
                    if (c.See.SceneId != _tavernScene)
                    {
                        c.Nav.TravelTo(_tavernScene);
                        c.Nav.Update();
                        if (c.Nav.TravelStatus == NavStatus.Failed || c.Time - _stageAt > 600) return End(c, BehaviourResult.Failed);
                        return BehaviourResult.Running;
                    }
                    _seats = null;
                    c.Client.Command("TownLife Seats");
                    _stage = Stage.AskSeats;
                    _stageAt = c.Time;
                    return BehaviourResult.Running;
                }
                case Stage.AskSeats:
                {
                    if (_seats == null) return c.Time - _stageAt > 10 ? End(c, BehaviourResult.Failed) : BehaviourResult.Running;
                    var pick = PickSeat(c);
                    if (pick == null) { c.Log("tavern: no free seat"); return End(c, BehaviourResult.Failed); }
                    _seat = pick.Value.Index;
                    c.Nav.GoTo(pick.Value.StandX, pick.Value.StandZ, 0.6f);
                    _stage = Stage.ToSeat;
                    _stageAt = c.Time;
                    return BehaviourResult.Running;
                }
                case Stage.ToSeat:
                {
                    NavStatus status = c.Nav.Update();
                    if (status == NavStatus.Moving && c.Time - _stageAt < 90) return BehaviourResult.Running;
                    if (status == NavStatus.Failed || c.Time - _stageAt >= 90) return End(c, BehaviourResult.Failed);
                    c.Client.Command("TownLife Sit " + _seat.ToString(CultureInfo.InvariantCulture));
                    c.Memory[LoiterBehaviour.SeatedKey] = true;
                    c.Memory[SeatKey] = _seat;
                    _seated = true;
                    _stage = Stage.Sitting;
                    _stageAt = c.Time;
                    _leaveAt = c.Time + MinStay + c.Random.NextDouble() * (MaxStay - MinStay);
                    _nextLine = c.Time + 6 + c.Random.NextDouble() * 10;
                    c.Stats.InteriorsVisited++;
                    c.Log($"tavern: sits at seat {_seat}");
                    return BehaviourResult.Running;
                }
                case Stage.Sitting:
                {
                    if (c.Time >= _leaveAt) { Stand(c); return End(c, BehaviourResult.Done); }
                    int table = Table(c);
                    string? answer = GroupTalk.Answer(c, table);
                    if (answer != null) { c.Say(answer); return BehaviourResult.Running; }
                    if (c.Time < _nextLine) return BehaviourResult.Running;
                    _nextLine = c.Time + 25 + c.Random.NextDouble() * 35;
                    bool company = c.See.Players.Any(p => !p.Name.Equals(c.See.Name, StringComparison.OrdinalIgnoreCase) && c.See.DistanceTo(p) < 4f);
                    (float x, float z) = c.See.Position;
                    if (company && ChatBoard.TrySpeak(c.See.Name, c.See.SceneId, x, z)) c.Say(GroupTalk.Tell(c, table));
                    else if (SocialBoard.TryEmote(c.See.Name, c.See.SceneId)) c.Client.Command(OpenVCO.Protocol.TextCommands.DoAction(c.Random.NextDouble() < 0.5 ? Emotes070.Nod : Emotes070.Wipe));
                    return BehaviourResult.Running;
                }
                default:
                    return End(c, BehaviourResult.Done);
            }
        }

        /// <summary>The table the bot sits at: seats within 2.5 m share an id (bots at one table talk to one another).</summary>
        private int Table(BotContext c)
        {
            (float x, float z) = c.See.Position;
            return HashCode.Combine(c.See.SceneId, (int)Math.Floor(x / 2.5f), (int)Math.Floor(z / 2.5f));
        }

        /// <summary>A free seat: near the tavern keeper in a city scene; next to a seated bot when there is one (a table to
        /// join), else a quiet one.</summary>
        private (int Index, float X, float Y, float Z, int Heading, float StandX, float StandZ, bool Held)? PickSeat(BotContext c)
        {
            if (_seats == null || _seats.Count == 0) return null;
            var seated = c.See.Players.Where(p => !p.Name.Equals(c.See.Name, StringComparison.OrdinalIgnoreCase))
                .Select(p => p.PositionAt(GameClient.Now)).ToList();
            var free = _seats.Where(s => !s.Held && !seated.Any(p => (p.Item1 - s.X) * (p.Item1 - s.X) + (p.Item2 - s.Z) * (p.Item2 - s.Z) < 0.5f));
            if (!float.IsNaN(_tavernX)) free = free.Where(s => (s.X - _tavernX) * (s.X - _tavernX) + (s.Z - _tavernZ) * (s.Z - _tavernZ) < 22f * 22f);
            var list = free.ToList();
            if (list.Count == 0) return null;
            var held = _seats.Where(s => s.Held).ToList();
            if (held.Count > 0)
            {
                var near = list.Where(s => held.Any(h => (h.X - s.X) * (h.X - s.X) + (h.Z - s.Z) * (h.Z - s.Z) < 2.5f * 2.5f)).ToList();
                if (near.Count > 0) return near[c.Random.Next(near.Count)];
            }
            return list[c.Random.Next(list.Count)];
        }

        private void Stand(BotContext c)
        {
            if (!_seated) return;
            _seated = false;
            c.Memory.Remove(LoiterBehaviour.SeatedKey);
            c.Memory.Remove(SeatKey);
            // AskSit again stands up (the server releases the seat and puts the bot on the seat's floor point)
            c.Client.Command("AskSit");
        }

        private BehaviourResult End(BotContext c, BehaviourResult result)
        {
            if (_tavern != 0) TavernBoard.Leave(_tavern, c.See.Name);
            _tavern = 0;
            return result;
        }

        public override void Stop(BotContext c)
        {
            c.Nav.Stop();
            if (_seated && c.Memory.ContainsKey(SeatKey)) Stand(c);
            if (_tavern != 0) End(c, BehaviourResult.Done);
        }
    }
}
