using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// The 0.70 emotes a bot may play: the names of window/Action.ini (the client's Command window, sent as
    /// <c>DoAction &lt;name&gt;</c>; the server maps them through ActGroup.ini set 0, e.g. wave_1 -&gt; wave0_1, code 216). The
    /// 0.70 list has 18 (labels from the GBK captions): wave_1 wave, salute bow, kiss_1 blown kiss, nod, shakehead, shrug,
    /// wipe wipe the brow, think, pray, pray_1 make a wish, defy_1 taunt, wait hands on hips, overlook_1 gaze into the
    /// distance, lookaround look about, gape_1 yawn, stretch_1 stretch, clean_1 dust the sleeves, tease tidy the hair.
    /// There is no dance, cheer, laugh or lie-down emote in 0.70; sitting is the separate AskSit action (fun.ini fun12).
    /// </summary>
    public static class Emotes070
    {
        public const string Wave = "wave_1", Bow = "salute", Nod = "nod", ShakeHead = "shakehead", Shrug = "shrug", Think = "think",
            Wait = "wait", Overlook = "overlook_1", LookAround = "lookaround", Yawn = "gape_1", Stretch = "stretch_1", Wipe = "wipe",
            DustSleeves = "clean_1", TidyHair = "tease", Kiss = "kiss_1", Pray = "pray", Wish = "pray_1", Taunt = "defy_1";

        /// <summary>Every emote of the 0.70 Action.ini, in its order.</summary>
        public static readonly string[] All = { Wave, Bow, Kiss, Nod, ShakeHead, Shrug, Wipe, Think, Pray, Wish, Taunt, Wait, Overlook, LookAround, Yawn, Stretch, DustSleeves, TidyHair };

        /// <summary>OpenVCO's own emote: takes out a pipe and smokes until the bot moves, talks or plays another one. Not in 0.70.</summary>
        public const string Smoke = "smoke";

        /// <summary>Hello / goodbye to someone.</summary>
        public static readonly string[] Greeting = { Wave, Wave, Bow, Nod };

        /// <summary>Body language in a conversation.</summary>
        public static readonly string[] Conversation = { Nod, Nod, ShakeHead, Shrug, Think, Wait, Wave, TidyHair };

        /// <summary>Someone standing alone and idle.</summary>
        public static readonly string[] Alone = { LookAround, Yawn, Stretch, Wipe, DustSleeves, Think, Wait, TidyHair };
    }

    /// <summary>
    /// How much of its online time a bot spends idle (AFK in town, sitting, browsing shops, chatting in a group) and when the
    /// next idle spell is due. The share is the persona's <see cref="Persona.Idleness"/> times a factor for the hour of the
    /// day (more in the evening). After a spell of <c>d</c> seconds the next one is due after an exponential gap of mean
    /// <c>d (1 - share) / share</c>, so over a session the idle time is about the share.
    /// </summary>
    public static class IdleBudget
    {
        /// <summary>Local clock for the hour of the day (tests replace it).</summary>
        public static Func<DateTime> Clock { get; set; } = () => OpenVCO.Protocol.GameClock.Now;

        /// <summary>Default of <see cref="LoiterBehaviour.Enabled"/> and <see cref="AcknowledgeReflex.Enabled"/> for brains made
        /// from now on (a test assembly whose bots must work without pause turns it off and opts single brains back in).</summary>
        public static bool Enabled { get; set; } = true;

        /// <summary>Idle share multiplier by local hour [estimate]: evening (18-24 h) 1.3, night 0.8, morning 0.7, afternoon 0.9
        /// (about 1 over the population's presence curve, which peaks in the evening).</summary>
        public static double DaypartFactor(int hour)
            => hour >= 18 ? 1.3 : hour < 6 ? 0.8 : hour < 12 ? 0.7 : 0.9;

        /// <summary>Share of online time this persona idles at this hour (0..0.8).</summary>
        public static double Share(Persona? persona, int hour)
            => Math.Max(0, Math.Min(0.8, (persona?.Idleness ?? 0) * DaypartFactor(hour)));

        public static double ShareNow(Persona? persona) => Share(persona, Clock().Hour);

        /// <summary>Seconds of other activity before the next idle spell, after one of <paramref name="idleSeconds"/>.</summary>
        public static double WorkGap(Random random, double idleSeconds, double share)
        {
            if (share <= 0) return double.PositiveInfinity;
            double mean = Math.Max(30, idleSeconds) * (1 - share) / share;
            return -Math.Log(1 - random.NextDouble() * 0.999) * mean;
        }
    }

    /// <summary>
    /// Process-wide manners for idle bots (all bots of a runner share it): spots claimed by idle bots (so they spread out
    /// instead of stacking), small gatherings (2-4 bots facing each other), and emote rate limits: per scene
    /// (<see cref="SceneEmotesPerMinute"/>), per bot (<see cref="BotEmoteSeconds"/>), per bot and player
    /// (<see cref="PlayerCooldownMinutes"/>) and per player from any bot (<see cref="PlayerAnyBotSeconds"/>).
    /// </summary>
    public static class SocialBoard
    {
        public static Func<DateTime> Clock { get; set; } = () => OpenVCO.Protocol.GameClock.UtcNow;

        public static int SceneEmotesPerMinute { get; set; } = 8;
        public static double BotEmoteSeconds { get; set; } = 12;
        public static double PlayerCooldownMinutes { get; set; } = 15;
        public static double PlayerAnyBotSeconds { get; set; } = 45;
        /// <summary>Closest two idle bots stand or sit to each other (m), gatherings aside.</summary>
        public static float SpotSpacing { get; set; } = 2.5f;
        public const int MaxGathering = 4;

        private static readonly object Sync = new object();
        private static readonly Dictionary<int, Queue<DateTime>> SceneEmotes = new Dictionary<int, Queue<DateTime>>();
        private static readonly Dictionary<string, DateTime> BotLast = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> PairLast = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> PlayerLast = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, (int Scene, float X, float Z)> Spots = new Dictionary<string, (int, float, float)>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<Gathering> Gatherings = new List<Gathering>();
        private static int _nextGathering;

        /// <summary>Emotes allowed so far (diagnostics, tests).</summary>
        public static int EmotesAllowed { get; private set; }
        /// <summary>Emotes refused by a limit (diagnostics, tests).</summary>
        public static int EmotesRefused { get; private set; }

        /// <summary>Claims an emote for this bot in this scene (false: a limit says not now).</summary>
        public static bool TryEmote(string bot, int scene)
        {
            DateTime now = Clock();
            lock (Sync)
            {
                if (BotLast.TryGetValue(bot, out DateTime last) && (now - last).TotalSeconds < BotEmoteSeconds) { EmotesRefused++; return false; }
                if (!SceneEmotes.TryGetValue(scene, out Queue<DateTime>? queue)) SceneEmotes[scene] = queue = new Queue<DateTime>();
                while (queue.Count > 0 && (now - queue.Peek()).TotalSeconds >= 60) queue.Dequeue();
                if (queue.Count >= SceneEmotesPerMinute) { EmotesRefused++; return false; }
                queue.Enqueue(now);
                BotLast[bot] = now;
                EmotesAllowed++;
                return true;
            }
        }

        /// <summary>Whether this bot may greet this player with an emote now (no state change).</summary>
        public static bool MayAcknowledge(string bot, string player)
        {
            DateTime now = Clock();
            lock (Sync)
            {
                if (PairLast.TryGetValue(bot + "\u0001" + player, out DateTime pair) && (now - pair).TotalMinutes < PlayerCooldownMinutes) return false;
                return !(PlayerLast.TryGetValue(player, out DateTime any) && (now - any).TotalSeconds < PlayerAnyBotSeconds);
            }
        }

        /// <summary>Claims a greeting emote for the player (true: play it; the emote limits still apply).</summary>
        public static bool TryAcknowledge(string bot, string player, int scene)
        {
            if (!MayAcknowledge(bot, player) || !TryEmote(bot, scene)) return false;
            DateTime now = Clock();
            lock (Sync)
            {
                PairLast[bot + "\u0001" + player] = now;
                PlayerLast[player] = now;
                if (PairLast.Count > 20000)
                    foreach (string old in PairLast.Where(p => (now - p.Value).TotalMinutes >= PlayerCooldownMinutes).Select(p => p.Key).ToList()) PairLast.Remove(old);
            }
            return true;
        }

        // ---- spots ---------------------------------------------------------------------------------------------------

        /// <summary>Whether a spot is at least <see cref="SpotSpacing"/> from every spot other bots claimed.</summary>
        public static bool SpotFree(string bot, int scene, float x, float z, float spacing = -1)
        {
            float min = spacing >= 0 ? spacing : SpotSpacing;
            lock (Sync)
                return Spots.All(s => string.Equals(s.Key, bot, StringComparison.OrdinalIgnoreCase) || s.Value.Scene != scene
                                      || (s.Value.X - x) * (s.Value.X - x) + (s.Value.Z - z) * (s.Value.Z - z) >= min * min);
        }

        public static void ClaimSpot(string bot, int scene, float x, float z)
        {
            lock (Sync) Spots[bot] = (scene, x, z);
        }

        public static void ReleaseSpot(string bot)
        {
            lock (Sync) Spots.Remove(bot);
        }

        public static (int Scene, float X, float Z)? SpotOf(string bot)
        {
            lock (Sync) return Spots.TryGetValue(bot, out var spot) ? spot : ((int, float, float)?)null;
        }

        // ---- gatherings ----------------------------------------------------------------------------------------------

        /// <summary>A small group of idle bots chatting: members stand on a circle around (X, Z) facing the middle.</summary>
        public sealed class Gathering
        {
            public int Id { get; internal set; }
            public int Scene { get; internal set; }
            public float X { get; internal set; }
            public float Z { get; internal set; }
            public float Radius { get; internal set; } = 1.4f;
            public DateTime Until { get; internal set; }
            /// <summary>Member names by slot (null = free slot).</summary>
            public string?[] Slots { get; } = new string?[MaxGathering];
            public int Count => Slots.Count(s => s != null);
            public double Phase { get; internal set; }

            /// <summary>Where slot i stands.</summary>
            public (float X, float Z) SlotAt(int slot)
            {
                double a = Phase + slot * Math.PI * 2 / MaxGathering;
                return (X + Radius * (float)Math.Cos(a), Z + Radius * (float)Math.Sin(a));
            }
        }

        /// <summary>Open gatherings of a scene with room, nearest first (a bot may join one).</summary>
        public static Gathering? OpenGathering(int scene, float x, float z, float within)
        {
            DateTime now = Clock();
            lock (Sync)
            {
                Gatherings.RemoveAll(g => g.Count == 0 || now >= g.Until);
                return Gatherings.Where(g => g.Scene == scene && g.Count < MaxGathering && (g.Until - now).TotalSeconds > 60
                                             && (g.X - x) * (g.X - x) + (g.Z - z) * (g.Z - z) <= within * within)
                    .OrderBy(g => (g.X - x) * (g.X - x) + (g.Z - z) * (g.Z - z)).FirstOrDefault();
            }
        }

        /// <summary>Starts a gathering at (x, z) with this bot in slot 0, or joins one with room that another bot started
        /// within 8 m in the meantime (two bots deciding at once end up in one group, not in two of one).</summary>
        public static Gathering Found(string bot, int scene, float x, float z, double seconds, double phase)
        {
            lock (Sync)
            {
                DateTime now = Clock();
                Gathering? near = Gatherings.FirstOrDefault(o => o.Scene == scene && o.Count > 0 && o.Count < MaxGathering && now < o.Until
                                                                 && (o.X - x) * (o.X - x) + (o.Z - z) * (o.Z - z) < 64);
                if (near != null && Join(near, bot) >= 0) return near;
                var g = new Gathering { Id = ++_nextGathering, Scene = scene, X = x, Z = z, Until = Clock().AddSeconds(seconds), Phase = phase };
                g.Slots[0] = bot;
                Gatherings.Add(g);
                return g;
            }
        }

        /// <summary>Takes a free slot (-1: full or over).</summary>
        public static int Join(Gathering g, string bot)
        {
            lock (Sync)
            {
                if (Clock() >= g.Until) return -1;
                for (int i = 0; i < g.Slots.Length; i++)
                    if (string.Equals(g.Slots[i], bot, StringComparison.OrdinalIgnoreCase)) return i;
                for (int i = 0; i < g.Slots.Length; i++)
                    if (g.Slots[i] == null)
                    {
                        g.Slots[i] = bot;
                        return i;
                    }
                return -1;
            }
        }

        public static void Leave(Gathering g, string bot)
        {
            lock (Sync)
            {
                for (int i = 0; i < g.Slots.Length; i++)
                    if (string.Equals(g.Slots[i], bot, StringComparison.OrdinalIgnoreCase)) g.Slots[i] = null;
                if (g.Count == 0) Gatherings.Remove(g);
            }
        }

        public static IReadOnlyList<string> Members(Gathering g)
        {
            lock (Sync) return g.Slots.Where(s => s != null).Select(s => s!).ToList();
        }

        /// <summary>Forgets everything (tests).</summary>
        public static void Reset()
        {
            lock (Sync)
            {
                SceneEmotes.Clear();
                BotLast.Clear();
                PairLast.Clear();
                PlayerLast.Clear();
                Spots.Clear();
                Gatherings.Clear();
                EmotesAllowed = 0;
                EmotesRefused = 0;
            }
        }
    }

    /// <summary>
    /// Where an idle bot stands or sits: a point of the scene's standing ground (<see cref="StandingGround"/>: on the walk
    /// grid, no wall, post or stall crossing the body, room around the feet), at least <see cref="SocialBoard.SpotSpacing"/>
    /// from other players and other bots' claimed spots. A seat prefers "furniture": a low ledge 0.3-1.1 m high within
    /// 1.6 m (a bench, a step, a fountain rim, a low wall, read from the scene's highest geometry per metre,
    /// <see cref="OpenGroundMap"/>), then a wall at the back, then open ground; it faces the most open direction.
    /// </summary>
    public static class IdleSpots
    {
        public static StandingGround? Ground(BotContext c) => StandingGround.Get(c.ClientPath, c.See.SceneId);

        /// <summary>Whether a point is clear of other players (not the bot) and of other bots' claimed spots.</summary>
        public static bool Clear(BotContext c, float x, float z, float spacing = -1)
        {
            float min = spacing >= 0 ? spacing : SocialBoard.SpotSpacing;
            foreach (Entity p in c.See.Players)
            {
                if (string.Equals(p.Name, c.See.Name, StringComparison.OrdinalIgnoreCase)) continue;
                (float px, float pz) = p.PositionAt(GameClient.Now);
                if ((px - x) * (px - x) + (pz - z) * (pz - z) < min * min) return false;
            }
            return !OpenVCO.Formats.Scenes.Camps.Inside(c.See.SceneId, x, z) && SocialBoard.SpotFree(c.See.Name, c.See.SceneId, x, z, spacing);
        }

        /// <summary>A standing spot near (x, z) (within <paramref name="radius"/>), or null.</summary>
        public static (float X, float Z)? Stand(BotContext c, float x, float z, float radius)
        {
            StandingGround? ground = Ground(c);
            if (ground == null)
            {
                NavGrid? grid = c.Nav.Grid;
                (float X, float Z)? open = grid?.NearestWalkable(x, z, 6);
                return open != null && Clear(c, open.Value.X, open.Value.Z) ? open : null;
            }
            return ground.Nearest(x, z, (px, pz) => Clear(c, px, pz), radius);
        }

        /// <summary>Height of the tallest geometry within 1.6 m of a cell above its ground, in the ledge band, or 0.</summary>
        public static int SeatQuality(StandingGround ground, float x, float z)
        {
            OpenGroundMap? map = ground.Ground;
            if (map == null) return 0;
            (int cx, int cz) = map.Cell(x, z);
            float floor = map.Ground(cx, cz);
            if (float.IsNaN(floor)) return 0;
            // no roof or awning right overhead: sitting under a stall roof reads as sitting in the stall
            float over = map.Top(cx, cz);
            if (!float.IsNaN(over) && over - floor > 1.2f) return 0;
            bool ledge = false, wall = false;
            for (int dz = -2; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
            {
                if (dx == 0 && dz == 0 || dx * dx + dz * dz > 3) continue;
                float top = map.Top(cx + dx, cz + dz);
                if (float.IsNaN(top)) continue;
                float rise = top - floor;
                if (rise >= 0.3f && rise <= 1.1f) ledge = true;
                else if (rise > 1.8f && (dx * dx + dz * dz) <= 2) wall = true;
            }
            return ledge ? 2 : wall ? 1 : 0;
        }

        /// <summary>A seat near (x, z): the best of <paramref name="samples"/> random valid points within
        /// <paramref name="radius"/>, nearer first among equals. Null when no valid point is found.</summary>
        public static (float X, float Z, int Quality)? Seat(BotContext c, float x, float z, float radius, int samples = 120)
        {
            StandingGround? ground = Ground(c);
            if (ground == null)
            {
                (float X, float Z)? stand = Stand(c, x, z, radius);
                return stand == null ? ((float, float, int)?)null : (stand.Value.X, stand.Value.Z, 0);
            }
            (float X, float Z, int Quality)? best = null;
            double bestScore = double.MinValue;
            for (int i = 0; i < samples; i++)
            {
                double a = c.Random.NextDouble() * Math.PI * 2, r = radius * Math.Sqrt(c.Random.NextDouble());
                float px = (float)Math.Round(x + r * Math.Cos(a), 2), pz = (float)Math.Round(z + r * Math.Sin(a), 2);
                if (ground.Check(px, pz) != StandingGround.Fault.None || !Clear(c, px, pz, SocialBoard.SpotSpacing + 0.5f)) continue;
                int quality = SeatQuality(ground, px, pz);
                double score = quality * 10 - r * 0.2 + c.Random.NextDouble();
                if (score > bestScore)
                {
                    bestScore = score;
                    best = (px, pz, quality);
                }
            }
            return best;
        }

        /// <summary>Heading (tenths of a degree, 0 = +Z, clockwise) into the most open space from the point.</summary>
        public static int OpenFacing(BotContext c, float x, float z)
            => Ground(c)?.OpenFacing(x, z) ?? c.Random.Next(3600);

        /// <summary>
        /// On a dock or a shore: the heading towards the water, the direction where the walk grid ends soonest and nothing
        /// is drawn above the ground beyond it (no building, no wall: the sea) [heuristic]; null when none is found in 30 m.
        /// </summary>
        public static int? SeaFacing(BotContext c, float x, float z)
        {
            StandingGround? ground = Ground(c);
            OpenGroundMap? map = ground?.Ground;
            if (ground == null || map == null) return null;
            float floor = ground.FloorAt(x, z) ?? 0;
            int? best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < 24; i++)
            {
                int tenths = i * 150;
                double angle = tenths * Math.PI / 1800.0;
                float sin = (float)Math.Sin(angle), cos = (float)Math.Cos(angle);
                for (float d = 1; d <= 30; d += 1)
                {
                    float px = x + d * sin, pz = z + d * cos;
                    if (ground.Grid.IsWalkable(px, pz)) continue;
                    // past the edge: open (nothing drawn higher than the quay) for 6 m
                    bool open = true;
                    for (float e = 0; e <= 6 && open; e += 1)
                    {
                        (int cx, int cz) = map.Cell(x + (d + e) * sin, z + (d + e) * cos);
                        float top = map.Top(cx, cz);
                        if (!float.IsNaN(top) && top > floor + 0.5f) open = false;
                    }
                    if (open && d < bestDistance)
                    {
                        bestDistance = d;
                        best = tenths;
                    }
                    break;
                }
            }
            return best;
        }

        /// <summary>Heading (tenths of a degree) from one point to another (the protocol's orient: atan2(dx, dz)).</summary>
        public static int HeadingTo(float fromX, float fromZ, float toX, float toZ)
        {
            double deg = Math.Atan2(toX - fromX, toZ - fromZ) * 180 / Math.PI;
            return ((int)Math.Round(deg * 10) % 3600 + 3600) % 3600;
        }

        /// <summary>
        /// Turns the bot to a heading the way a player does it: a short step that way (the server turns the body along a
        /// move; an emote is then played facing that way).
        /// </summary>
        public static void Face(BotContext c, int tenths, float step = 0.3f)
        {
            (float x, float z) = c.See.Position;
            double angle = tenths * Math.PI / 1800.0;
            float tx = x + step * (float)Math.Sin(angle), tz = z + step * (float)Math.Cos(angle);
            NavGrid? grid = c.Nav.Grid;
            if (grid != null && !grid.IsWalkable(tx, tz)) return;
            c.Client.MoveTo(tx, tz);
        }
    }

    /// <summary>
    /// Idle time in town, like a player who is not efficient all the time: stands AFK for minutes (facing a shop, the sea
    /// or down the street), sits down (AskSit: the 0.70 sit, ActGroup 401 sitdown then the 105 seated loop the server holds
    /// for everyone around) on a bench, step or ledge, browses the shops (walks to a merchant, stands a while, walks on), or
    /// gathers with 2-4 other idle bots to chat (facing each other, trading emotes and now and then a line). Runs only on
    /// land in a city, dock or suburb, between other activities (never interrupts work), when the bot's
    /// <see cref="IdleBudget"/> says a spell is due; also, by chance, right after logging in. Every emote goes through the
    /// <see cref="SocialBoard"/> limits.
    /// </summary>
    public sealed class LoiterBehaviour : Behaviour
    {
        /// <summary>Memory key: bot time (s) when the next idle spell is due (0 = now). Hosts may set it.</summary>
        public const string DueKey = "Loiter.Due";
        /// <summary>Memory key: true while the bot sits (other behaviours stand it up by moving).</summary>
        public const string SeatedKey = "Loiter.Seated";
        /// <summary>Memory key: the mode of the current spell (diagnostics, tests).</summary>
        public const string ModeKey = "Loiter.Mode";

        public enum Mode { Afk, Sit, Browse, Chat }

        /// <summary>Behaviours an idle spell may follow without waiting for them to end (they are idling already).</summary>
        public static readonly HashSet<string> Calm = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "", "Wander", "HangAround", "Socialize", "VisitInterior", "BrowseStalls", "Loiter" };

        /// <summary>Off: never scores (see <see cref="IdleBudget.Enabled"/>).</summary>
        public bool Enabled { get; set; } = IdleBudget.Enabled;

        /// <summary>Forces one mode (tests); null = persona-weighted choice.</summary>
        public Mode? ForceMode { get; set; }
        /// <summary>Spell length multiplier (tests shorten spells).</summary>
        public double DurationScale { get; set; } = 1.0;
        /// <summary>Fixed spell length in seconds (tests; 0 = drawn by mode).</summary>
        public double FixedSeconds { get; set; }

        private Mode _mode;
        private double _until, _started, _nextFidget, _nextStep;
        private double _smokeAt = double.PositiveInfinity;
        private int _stage;
        private float _spotX, _spotZ;
        private int _facing;
        private bool _firstSpell = true;
        private readonly List<Entity> _shops = new List<Entity>();
        private SocialBoard.Gathering? _gathering;
        private int _slot;
        private int _joinedGathering;

        // ---- a real seat (OutdoorSeats): Ask the server for the seats, Walk there, Confirm that it let the bot sit, Seated, Risen
        private enum Bench { None, Ask, Walk, Confirm, Seated, Risen }
        private Bench _bench;
        private OutdoorSeats.Place? _seat;
        private List<OutdoorSeats.Place> _seats = new List<OutdoorSeats.Place>();
        private readonly HashSet<int> _refused = new HashSet<int>();
        private GameClient? _hooked;
        private string _seatText = "", _outdoorText = "";
        private double _benchAt, _nextLook, _nextLine, _riseAt, _waitedFor;
        private bool _yielded;

        /// <summary>Memory key: bot time (s) when a player last said something to the bot from close by.</summary>
        public const string SpokenToKey = "Loiter.SpokenTo";
        /// <summary>How often a bot sits down on the ground though there may be a seat.</summary>
        public static double GroundShare { get; set; } = 0.17;
        /// <summary>The seat out of doors the bot sits on, or -1 (diagnostics, tests).</summary>
        public int Seat => _bench == Bench.Seated && _seat != null ? _seat.Index : -1;

        public Mode Current => _mode;
        public int Spells { get; private set; }
        public double IdleSeconds { get; private set; }

        public static bool InTown(BotContext c)
            => c.See.OnLand && c.See.SceneKind is SceneKind.City or SceneKind.Dock or SceneKind.Suburb;

        private static bool Busy(BotContext c)
            => c.See.UnderAttack || c.Time - c.See.LastAttackedAt < 30 || c.See.HpRatio < 0.5 || c.Orders.Follow != null || c.Orders.PartyLeader != null
               || c.Self.Int("SelectState") == BrowseStallsBehaviour.StallState || c.Time < c.Orders.HoldUntil;

        public override double Score(BotContext c)
        {
            if (!Enabled || !InTown(c) || Busy(c)) return 0;
            if (!c.Memory.TryGetValue(DueKey, out object? value) || !(value is double due))
            {
                // logging in: some players stand about for a moment first
                double share = IdleBudget.ShareNow(c.Persona);
                due = c.Random.NextDouble() < Math.Min(0.6, share * 1.5) ? 0 : IdleBudget.WorkGap(c.Random, 300, share);
                c.Memory[DueKey] = due;
            }
            if (!Calm.Contains(c.Stats.Behaviour)) return 0;
            // a gathering nearby with room draws sociable bots over (once each)
            if (_gathering == null && (c.Persona?.Chattiness ?? 0) >= 0.3 && SocialBoard.OpenGathering(c.See.SceneId, c.See.Position.X, c.See.Position.Z, 35f) is { } open
                && open.Id != _joinedGathering && c.Time >= due - 120)
                return 1.0;
            if (c.Time < due) return 0;
            return 0.8 + 0.4 * Math.Min(1, (c.Time - due) / 600);
        }

        public override void Start(BotContext c)
        {
            _started = c.Time;
            _stage = 0;
            _nextStep = c.Time;
            _shops.Clear();
            _bench = Bench.None;
            _seat = null;
            _yielded = false;
            (float x, float z) = c.See.Position;
            SocialBoard.Gathering? open = (c.Persona?.Chattiness ?? 0) >= 0.3 ? SocialBoard.OpenGathering(c.See.SceneId, x, z, 35f) : null;
            if (ForceMode != null) _mode = ForceMode.Value;
            else if (open != null && open.Id != _joinedGathering) _mode = Mode.Chat;
            else _mode = Pick(c);
            double scale = DurationScale;
            double minutes;
            switch (_mode)
            {
                case Mode.Afk:
                    // log-uniform 2-25 min (0.5-4 just after logging in)
                    minutes = _firstSpell && c.Time < 180 ? 0.5 + c.Random.NextDouble() * 3.5 : 2 * Math.Pow(12.5, c.Random.NextDouble());
                    break;
                case Mode.Sit: minutes = 1.5 * Math.Pow(8, c.Random.NextDouble()); break;
                case Mode.Chat: minutes = 1 + c.Random.NextDouble() * 4; break;
                default: minutes = 4; break; // browse: ends when the shops are seen
            }
            if (FixedSeconds > 0) (minutes, scale) = (FixedSeconds / 60, 1.0);
            _until = c.Time + minutes * 60 * scale;
            _firstSpell = false;
            c.Memory[ModeKey] = _mode.ToString();
            Spells++;
            c.Log($"idle: {_mode} for {minutes * scale:F1} min");
            if (_mode == Mode.Chat && !StartChat(c, open)) _mode = Mode.Afk;
            if (_mode == Mode.Browse && !StartBrowse(c)) _mode = Mode.Afk;
            if (_mode == Mode.Sit && !StartSit(c)) _mode = Mode.Afk;
            if (_mode == Mode.Afk) StartAfk(c);
            c.Memory[ModeKey] = _mode.ToString();
        }

        /// <summary>Persona-weighted mode: chatty bots gather, traders and crafters browse, evenings sit more.</summary>
        private Mode Pick(BotContext c)
        {
            Persona? p = c.Persona;
            string key = p?.Key ?? "";
            // the town's own evening, when its people sit outside more as well (docs/city-life.md "Seats out of doors")
            int hour = TavernBehaviour.HourOf(c.Client);
            double evening = hour >= 17 && hour < 21 ? 1.5 : 1.0;
            var options = new List<(Mode, double)>
            {
                (Mode.Afk, key == "grinder" || key == "pirate" ? 1.3 : 1.0),
                (Mode.Sit, 0.8 * evening),
                (Mode.Browse, key == "trader" || key == "crafter" || key == "gatherer" ? 1.1 : 0.6),
                (Mode.Chat, 1.5 * (p?.Chattiness ?? 0.3)),
            };
            double roll = c.Random.NextDouble() * options.Sum(o => o.Item2);
            foreach ((Mode mode, double weight) in options)
            {
                roll -= weight;
                if (roll <= 0) return mode;
            }
            return Mode.Afk;
        }

        private (float X, float Z) Centre(BotContext c, out float radius)
        {
            // a crowd bot stays around its anchor (HangAroundBehaviour); others where they are
            if (c.Memory.TryGetValue(HangAroundBehaviour.AnchorKey, out object? value) && value is ValueTuple<int, float, float> anchor && anchor.Item1 == c.See.SceneId)
            {
                radius = c.Memory.TryGetValue(HangAroundBehaviour.RadiusKey, out object? r) && r is float f && f > 0 ? f + 6 : 20;
                return (anchor.Item2, anchor.Item3);
            }
            radius = 15;
            return c.See.Position;
        }

        private void StartAfk(BotContext c)
        {
            (float cx, float cz) = Centre(c, out float radius);
            (float X, float Z)? spot = IdleSpots.Stand(c, cx, cz, radius) ?? (IdleSpots.Clear(c, c.See.Position.X, c.See.Position.Z) ? c.See.Position : ((float, float)?)null);
            (_spotX, _spotZ) = spot ?? c.See.Position;
            SocialBoard.ClaimSpot(c.See.Name, c.See.SceneId, _spotX, _spotZ);
            // what it looks at: a shop nearby, the water on a dock, else down the street
            Entity? shop = c.See.Npcs.Where(n => c.See.Known(n)?.Shop.Count > 0 && Dist(n, _spotX, _spotZ) < 20).OrderBy(n => Dist(n, _spotX, _spotZ)).FirstOrDefault();
            double roll = c.Random.NextDouble();
            int? sea = c.See.SceneKind == SceneKind.Dock || roll < 0.3 ? IdleSpots.SeaFacing(c, _spotX, _spotZ) : null;
            if (shop != null && roll < 0.45) _facing = IdleSpots.HeadingTo(_spotX, _spotZ, shop.X, shop.Z);
            else if (sea != null) _facing = sea.Value;
            else _facing = IdleSpots.OpenFacing(c, _spotX, _spotZ);
            c.Nav.GoTo(_spotX, _spotZ, 0.6f);
            _nextFidget = c.Time + 60 + c.Random.NextDouble() * 180;
        }

        private static bool Raining(BotContext c) => c.World.WeatherNow.Rain > OpenVCO.Protocol.WeatherSpells.RainsFrom;

        /// <summary>By day and in dry weather, and not when rain is near: the townsfolk's rule for quays and low walls.</summary>
        private static bool EdgeWeather(BotContext c)
        {
            int hour = TavernBehaviour.HourOf(c.Client);
            float rainIn = c.World.WeatherNow.RainIn;
            return hour >= 5 && hour < 21 && !Raining(c) && (rainIn < 0 || rainIn > 30);
        }

        private bool StartSit(BotContext c)
        {
            if (Raining(c)) return false;
            if (c.Random.NextDouble() < GroundShare) return StartGround(c);
            _refused.Clear();
            AskSeats(c);
            return true;
        }

        /// <summary>Asks the server once which seats there are and who has them.</summary>
        private void AskSeats(BotContext c)
        {
            if (_hooked != c.Client)
            {
                _hooked = c.Client;
                c.Client.ScriptReceived += m =>
                {
                    if (m.Text == null) return;
                    if (m.Command == "TownOutdoor") _outdoorText = m.Text;
                    else if (m.Command == "TownSeats") _seatText = m.Text;
                };
            }
            _seatText = _outdoorText = "";
            _bench = Bench.Ask;
            _benchAt = c.Time;
            c.Client.Command("TownLife Outdoor");
            c.Client.Command("TownLife Seats");
        }

        private BehaviourResult TickBench(BotContext c)
        {
            switch (_bench)
            {
                case Bench.Ask:
                {
                    bool here = _seatText.Length > 0 && _outdoorText.Length > 0;
                    if (!here && c.Time - _benchAt < 5) return BehaviourResult.Running;
                    _seats = here ? OutdoorSeats.Read(_seatText, _outdoorText, c.See.SceneId) : new List<OutdoorSeats.Place>();
                    (float x, float z) = Centre(c, out _);
                    _seat = _refused.Count > 2 ? null : OutdoorSeats.Take(c.See.Name, c.See.SceneId, _seats, OutdoorSeats.People(c), x, z, EdgeWeather(c), c.Persona?.Chattiness ?? 0.3,
                        c.Random, Math.Max(0, _until - c.Time) + 150, _refused);
                    if (_seat == null) return Fallback(c);
                    (_spotX, _spotZ, _facing) = (_seat.StandX, _seat.StandZ, _seat.Heading);
                    SocialBoard.ClaimSpot(c.See.Name, c.See.SceneId, _seat.X, _seat.Z);
                    c.Nav.GoTo(_spotX, _spotZ, 0.6f);
                    c.Log($"idle: to seat {_seat.Index} ({_seat.Kind}) at ({_seat.X:F1}, {_seat.Z:F1})");
                    _bench = Bench.Walk;
                    _benchAt = c.Time;
                    return BehaviourResult.Running;
                }
                case Bench.Walk:
                {
                    NavStatus status = c.Nav.Update();
                    if (status == NavStatus.Moving && c.Time - _benchAt < 90) return BehaviourResult.Running;
                    // somebody was quicker, or stands there about to sit down
                    if (c.See.DistanceTo(_spotX, _spotZ) > 2.2f || Raining(c) || OutdoorSeats.People(c).Any(p => OutdoorSeats.Sits(p, _seat!) || p.Who == OutdoorSeats.Who.Player && OutdoorSeats.Wants(p, _seat!)))
                        return Refused(c);
                    c.Nav.Stop();
                    c.Client.Command("TownLife Sit " + _seat!.Index.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    _bench = Bench.Confirm;
                    _benchAt = c.Time;
                    return BehaviourResult.Running;
                }
                case Bench.Confirm:
                    if (!OnSeat(c)) return c.Time - _benchAt < 3 ? BehaviourResult.Running : Refused(c);
                    c.Memory[SeatedKey] = true;
                    c.Stats.Note("sat down");
                    _smokeAt = c.Random.NextDouble() < 1 / 12.0 ? c.Time + 8 + c.Random.NextDouble() * 25 : double.PositiveInfinity;
                    _nextLine = c.Time + 8 + c.Random.NextDouble() * 15;
                    _nextLook = _waitedFor = 0;
                    _riseAt = double.PositiveInfinity;
                    _bench = Bench.Seated;
                    return BehaviourResult.Running;
                case Bench.Seated:
                    return TickSeated(c);
                case Bench.Risen:
                    // on his feet and out of the way: a nod to the one who waited
                    if (c.Time - _benchAt < 2.5) return BehaviourResult.Running;
                    if (_yielded) Emote(c, c.Random.NextDouble() < 0.5 ? Emotes070.Bow : Emotes070.Nod);
                    return BehaviourResult.Done;
                default:
                    return BehaviourResult.Done;
            }
        }

        private BehaviourResult TickSeated(BotContext c)
        {
            // something else moved it off the seat (a summons, an attack)
            if (!OnSeat(c)) return BehaviourResult.Done;
            if (c.Time >= _until || c.Time >= _riseAt)
            {
                Rise(c);
                _bench = Bench.Risen;
                _benchAt = c.Time;
                return BehaviourResult.Running;
            }
            if (c.Time < _nextLook) return BehaviourResult.Running;
            _nextLook = c.Time + 1;
            // rain: up within a quarter of a minute, not all at once
            if (double.IsPositiveInfinity(_riseAt) && (Raining(c) || _seat!.Edge && !EdgeWeather(c))) _riseAt = c.Time + 2 + c.Random.NextDouble() * 11;
            List<OutdoorSeats.Person> people = OutdoorSeats.People(c);
            // a player stands before the bench for some seconds, and it is not to talk: it is his
            bool spoken = c.Memory.TryGetValue(SpokenToKey, out object? value) && value is double at && c.Time - at < 25;
            if (spoken || !people.Any(p => p.Who == OutdoorSeats.Who.Player && OutdoorSeats.StandsBefore(p, _seat!) && !_seats.Any(s => OutdoorSeats.Sits(p, s)))) _waitedFor = 0;
            else if (_waitedFor == 0) _waitedFor = c.Time + 5 + c.Random.NextDouble() * 4;
            else if (c.Time >= _waitedFor)
            {
                _yielded = true;
                _riseAt = c.Time;
                c.Log("idle: leaves the seat to a player");
                return BehaviourResult.Running;
            }
            if (c.Time >= _smokeAt)
            {
                _smokeAt = double.PositiveInfinity;
                if (SocialBoard.TryEmote(c.See.Name, c.See.SceneId))
                {
                    c.Client.DoAction(Emotes070.Smoke);
                    c.Stats.Emotes++;
                    _nextLine = Math.Max(_nextLine, c.Time + 90 + c.Random.NextDouble() * 120);
                }
                return BehaviourResult.Running;
            }
            // two bots side by side: the talk of the gatherings and tavern tables
            OutdoorSeats.Place? beside = _seats.Where(s => s != _seat && Math.Abs(s.X - _seat!.X) + Math.Abs(s.Z - _seat.Z) < 2 * OutdoorSeats.SideBySide
                    && (s.X - _seat.X) * (s.X - _seat.X) + (s.Z - _seat.Z) * (s.Z - _seat.Z) < OutdoorSeats.SideBySide * OutdoorSeats.SideBySide)
                .FirstOrDefault(s => people.Any(p => p.Who == OutdoorSeats.Who.Bot && OutdoorSeats.Sits(p, s)));
            if (beside == null) return BehaviourResult.Running;
            int bench = HashCode.Combine(c.See.SceneId, Math.Min(_seat!.Index, beside.Index), Math.Max(_seat.Index, beside.Index));
            if (GroupTalk.Answer(c, bench) is string answer) { c.Say(Voice.Style(c, answer)); return BehaviourResult.Running; }
            if (c.Time < _nextLine) return BehaviourResult.Running;
            _nextLine = c.Time + 25 + c.Random.NextDouble() * 35;
            if (c.Random.NextDouble() < 0.6 && GreetingEtiquette.MayChatter(c.See.SceneId)) c.Say(Voice.Style(c, GroupTalk.Tell(c, bench)));
            else if (SocialBoard.TryEmote(c.See.Name, c.See.SceneId))
            {
                c.Client.DoAction(Emotes070.Nod);
                c.Stats.Emotes++;
            }
            return BehaviourResult.Running;
        }

        private bool OnSeat(BotContext c) => _seat != null && c.See.DistanceTo(_seat.X, _seat.Z) < 0.4f;

        /// <summary>The seat was not to be had: another one, after three the ground.</summary>
        private BehaviourResult Refused(BotContext c)
        {
            c.Nav.Stop();
            if (_seat != null) _refused.Add(_seat.Index);
            _seat = null;
            OutdoorSeats.Release(c.See.Name);
            if (_refused.Count > 2 || Raining(c)) return Fallback(c);
            AskSeats(c);
            return BehaviourResult.Running;
        }

        private BehaviourResult Fallback(BotContext c)
        {
            _bench = Bench.None;
            _stage = 0;
            if (Raining(c) || !StartGround(c))
            {
                _mode = Mode.Afk;
                c.Memory[ModeKey] = _mode.ToString();
                StartAfk(c);
            }
            return BehaviourResult.Running;
        }

        /// <summary>Gets up: a move, on which the server frees the seat and puts the bot on the ground before it. (Not AskSit, which
        /// would sit down one who stands already.)</summary>
        private void Rise(BotContext c)
        {
            if (OnSeat(c)) c.Client.MoveTo(_seat!.StandX, _seat.StandZ);
            c.Memory.Remove(SeatedKey);
            OutdoorSeats.Release(c.See.Name);
        }

        /// <summary>On the ground, beside a wall or step when there is one.</summary>
        private bool StartGround(BotContext c)
        {
            (float cx, float cz) = Centre(c, out float radius);
            if (!(IdleSpots.Seat(c, cx, cz, radius) is { } seat)) return false;
            (_spotX, _spotZ) = (seat.X, seat.Z);
            _facing = IdleSpots.OpenFacing(c, _spotX, _spotZ);
            SocialBoard.ClaimSpot(c.See.Name, c.See.SceneId, _spotX, _spotZ);
            c.Nav.GoTo(_spotX, _spotZ, 0.5f);
            c.Log($"idle: seat at ({_spotX:F1}, {_spotZ:F1}) quality {seat.Quality}");
            return true;
        }

        private bool StartBrowse(BotContext c)
        {
            (float x, float z) = c.See.Position;
            _shops.AddRange(c.See.Npcs.Where(n => c.See.Known(n) is { } k && (k.Shop.Count > 0 || k.Options.Contains("Trade")) && Dist(n, x, z) < 70)
                .OrderBy(_ => c.Random.Next()).Take(2 + c.Random.Next(2)));
            return _shops.Count > 0 && NextShop(c);
        }

        private bool NextShop(BotContext c)
        {
            while (_shops.Count > 0)
            {
                Entity shop = _shops[0];
                _shops.RemoveAt(0);
                double a = c.Random.NextDouble() * Math.PI * 2;
                (float X, float Z)? spot = IdleSpots.Stand(c, shop.X + 2.2f * (float)Math.Cos(a), shop.Z + 2.2f * (float)Math.Sin(a), 4f);
                if (spot == null) continue;
                (_spotX, _spotZ) = spot.Value;
                _facing = IdleSpots.HeadingTo(_spotX, _spotZ, shop.X, shop.Z);
                SocialBoard.ClaimSpot(c.See.Name, c.See.SceneId, _spotX, _spotZ);
                c.Nav.GoTo(_spotX, _spotZ, 0.6f);
                _stage = 0;
                return true;
            }
            return false;
        }

        private bool StartChat(BotContext c, SocialBoard.Gathering? open)
        {
            string me = c.See.Name;
            if (open != null && (_slot = SocialBoard.Join(open, me)) >= 0)
            {
                _gathering = open;
                _joinedGathering = open.Id;
            }
            else
            {
                (float cx, float cz) = Centre(c, out float radius);
                // the middle of the circle: a point with room for the whole ring
                StandingGround? ground = IdleSpots.Ground(c);
                (float X, float Z)? middle = ground != null
                    ? ground.Nearest(cx, cz, (px, pz) => IdleSpots.Clear(c, px, pz, 4.5f) && Enumerable.Range(0, SocialBoard.MaxGathering)
                        .All(i => ground.Check(px + 1.4f * (float)Math.Cos(i * Math.PI / 2), pz + 1.4f * (float)Math.Sin(i * Math.PI / 2)) == StandingGround.Fault.None), radius)
                    : IdleSpots.Stand(c, cx, cz, radius);
                if (middle == null) return false;
                _gathering = SocialBoard.Found(me, c.See.SceneId, middle.Value.X, middle.Value.Z, (_until - c.Time) + 60, c.Random.NextDouble() * Math.PI);
                _joinedGathering = _gathering.Id;
                _slot = SocialBoard.Join(_gathering, me);
            }
            (_spotX, _spotZ) = _gathering.SlotAt(_slot);
            _facing = IdleSpots.HeadingTo(_spotX, _spotZ, _gathering.X, _gathering.Z);
            c.Nav.GoTo(_spotX, _spotZ, 0.4f);
            _nextFidget = c.Time + 4 + c.Random.NextDouble() * 6;
            return true;
        }

        private static float Dist(Entity e, float x, float z) => (float)Math.Sqrt((e.X - x) * (e.X - x) + (e.Z - z) * (e.Z - z));

        public override BehaviourResult Tick(BotContext c)
        {
            if (!InTown(c) || Busy(c)) return BehaviourResult.Done;
            IdleSeconds += c.DeltaTime;
            if (_bench != Bench.None) return TickBench(c);
            // stage 0: walk to the spot; 1: turn to face; 2: settle (sit); 3: idle
            if (_stage == 0)
            {
                NavStatus status = c.Nav.Update();
                if (status == NavStatus.Moving && c.Time - _started < 120) return BehaviourResult.Running;
                if (status == NavStatus.Failed && c.See.DistanceTo(_spotX, _spotZ) > 3f) (_spotX, _spotZ) = c.See.Position;
                IdleSpots.Face(c, _facing);
                _stage = 1;
                _nextStep = c.Time + 0.8;
                return BehaviourResult.Running;
            }
            if (c.Time < _nextStep) return BehaviourResult.Running;
            if (_stage == 1)
            {
                if (_mode == Mode.Sit)
                {
                    c.Client.Command("AskSit");
                    c.Memory[SeatedKey] = true;
                    c.Stats.Note("sat down");
                }
                // now and then one of those who stand or sit about lights a pipe [estimate: 1 in 12]
                _smokeAt = _mode is Mode.Afk or Mode.Sit && c.Random.NextDouble() < 1 / 12.0 ? c.Time + 8 + c.Random.NextDouble() * 25 : double.PositiveInfinity;
                _stage = 3;
                _nextStep = c.Time + (_mode == Mode.Browse ? 15 + c.Random.NextDouble() * 35 : 0);
                return BehaviourResult.Running;
            }
            if (c.Time >= _smokeAt)
            {
                _smokeAt = double.PositiveInfinity;
                if (SocialBoard.TryEmote(c.See.Name, c.See.SceneId))
                {
                    c.Client.DoAction(Emotes070.Smoke);
                    c.Stats.Emotes++;
                    // left alone with his pipe for a while: the next emote would put it away
                    _nextFidget = Math.Max(_nextFidget, c.Time + 90 + c.Random.NextDouble() * 120);
                }
            }
            switch (_mode)
            {
                case Mode.Afk:
                    if (c.Time >= _nextFidget)
                    {
                        _nextFidget = c.Time + 120 + c.Random.NextDouble() * 240;
                        if (c.Random.NextDouble() < 0.5) Emote(c, c.See.SceneKind == SceneKind.Dock && c.Random.NextDouble() < 0.4 ? Emotes070.Overlook : Chatter.Pick(c, Emotes070.Alone));
                    }
                    break;
                case Mode.Browse:
                    if (c.Random.NextDouble() < 0.4) Emote(c, Chatter.Pick(c, Emotes070.Think, Emotes070.LookAround, Emotes070.Nod, Emotes070.ShakeHead));
                    if (!NextShop(c)) return BehaviourResult.Done;
                    return BehaviourResult.Running;
                case Mode.Chat:
                    return TickChat(c);
            }
            return c.Time >= _until ? BehaviourResult.Done : BehaviourResult.Running;
        }

        private BehaviourResult TickChat(BotContext c)
        {
            SocialBoard.Gathering? g = _gathering;
            if (g == null) return BehaviourResult.Done;
            IReadOnlyList<string> members = SocialBoard.Members(g);
            bool alone = members.Count < 2;
            // nobody came after a while: stand about alone a little longer, then go
            if (alone && c.Time - _started > 90) return BehaviourResult.Done;
            if (c.Time >= _until) return BehaviourResult.Done;
            if (c.Time < _nextFidget || alone)
            {
                // another member told a story: one of the others answers it a few seconds later (GroupTalk)
                if (!alone && GroupTalk.Answer(c, g.Id) is string answer) c.Say(Voice.Style(c, answer));
                return BehaviourResult.Running;
            }
            _nextFidget = c.Time + 6 + c.Random.NextDouble() * 12;
            double roll = c.Random.NextDouble();
            double chatty = c.Persona?.Chattiness ?? 0.3;
            if (roll < 0.55) Emote(c, Chatter.Pick(c, Emotes070.Conversation));
            // a line about something the bot really did (its diary) or small talk
            else if (roll < 0.55 + 0.35 * chatty && GreetingEtiquette.MayChatter(c.See.SceneId)) c.Say(Voice.Style(c, GroupTalk.Tell(c, g.Id)));
            return BehaviourResult.Running;
        }

        private static void Emote(BotContext c, string emote)
        {
            if (c.Memory.TryGetValue(SeatedKey, out object? seated) && seated is true) return;
            if (!SocialBoard.TryEmote(c.See.Name, c.See.SceneId)) return;
            c.Client.DoAction(emote);
            c.Stats.Emotes++;
        }

        public override void Stop(BotContext c)
        {
            if (_mode == Mode.Chat && _gathering != null)
            {
                if (SocialBoard.Members(_gathering).Count > 1 && c.Random.NextDouble() < 0.7) Emote(c, Chatter.Pick(c, Emotes070.Wave, Emotes070.Bow));
                SocialBoard.Leave(_gathering, c.See.Name);
                _gathering = null;
            }
            SocialBoard.ReleaseSpot(c.See.Name);
            if (_bench != Bench.None)
            {
                c.Nav.Stop();
                Rise(c);
                _bench = Bench.None;
            }
            else if (c.Memory.TryGetValue(SeatedKey, out object? seated) && seated is true)
            {
                c.Memory.Remove(SeatedKey);
                // stand up: a step (the server stands a resting player up on a move, ActGroup 402 standup)
                IdleSpots.Face(c, _facing, 0.4f);
            }
            else c.Nav.Stop();
            double spell = Math.Max(30, c.Time - _started);
            c.Memory[DueKey] = c.Time + IdleBudget.WorkGap(c.Random, spell, IdleBudget.ShareNow(c.Persona));
            c.Memory.Remove(ModeKey);
        }
    }

    /// <summary>
    /// Acknowledges real players: an idle bot (standing, not walking, not seated, between activities or loitering) turns to a
    /// player who walks up to it (from over 9 m to within 6 m) or stops within 7 m for 3 s, and waves, bows or nods. By
    /// persona (chance 0.2 + 0.6 x chattiness), once per player per <see cref="SocialBoard.PlayerCooldownMinutes"/>, and a
    /// player gets one such greeting from all bots per <see cref="SocialBoard.PlayerAnyBotSeconds"/>; other bots
    /// (GreetingEtiquette.IsBot) are left to the gatherings.
    /// </summary>
    public sealed class AcknowledgeReflex : IReflex
    {
        private readonly Dictionary<string, (float Distance, double StillSince)> _seen = new Dictionary<string, (float, double)>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, bool> _rolled = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private double _nextLook;
        private string? _pending;
        private string _pendingEmote = "";
        private double _pendingAt;

        /// <summary>Off: does nothing (see <see cref="IdleBudget.Enabled"/>).</summary>
        public bool Enabled { get; set; } = IdleBudget.Enabled;

        public void Tick(BotContext c)
        {
            if (!Enabled) return;
            if (_pending != null && c.Time >= _pendingAt)
            {
                string player = _pending;
                _pending = null;
                if (c.See.FindPlayer(player) != null && !c.See.IsMoving)
                {
                    c.Client.DoAction(_pendingEmote);
                    c.Stats.Emotes++;
                    c.Stats.Acknowledged++;
                    c.Log($"{_pendingEmote} to {player}");
                }
                return;
            }
            if (c.Time < _nextLook) return;
            _nextLook = c.Time + 0.5;
            if (!LoiterBehaviour.InTown(c) || c.See.IsMoving || c.See.UnderAttack || !LoiterBehaviour.Calm.Contains(c.Stats.Behaviour)) return;
            if (c.Memory.TryGetValue(LoiterBehaviour.SeatedKey, out object? seated) && seated is true) return;
            string me = c.See.Name;
            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Entity p in c.See.Players)
            {
                if (string.Equals(p.Name, me, StringComparison.OrdinalIgnoreCase) || p.Name.Length == 0 || GreetingEtiquette.IsBot(p.Name)) continue;
                present.Add(p.Name);
                float d = c.See.DistanceTo(p);
                bool moving = p.IsMoving(GameClient.Now);
                (float before, double stillSince) = _seen.TryGetValue(p.Name, out var s) ? s : (float.MaxValue, double.NaN);
                double still = moving || d > 7 ? double.NaN : double.IsNaN(stillSince) ? c.Time : stillSince;
                _seen[p.Name] = (d, still);
                bool approached = before > 9 && before < float.MaxValue && d <= 6;
                bool stopped = !double.IsNaN(still) && c.Time - still >= 3;
                if (!approached && !stopped) continue;
                if (!SocialBoard.MayAcknowledge(me, p.Name)) continue;
                // one roll per player per meeting: the persona decides whether it is the waving kind today
                if (!_rolled.TryGetValue(p.Name, out bool waves))
                    _rolled[p.Name] = waves = c.Random.NextDouble() < 0.2 + 0.6 * (c.Persona?.Chattiness ?? 0.3);
                if (!waves) continue;
                // the emote limits (this bot emoted in its conversation a moment ago, the scene is busy) only put the greeting
                // off: it comes once the player has stood near for 3 s (the roll used to be spent on the refusal, so a player
                // who walked up just after a nod got nothing: BotSocialTests flaked on it)
                if (!SocialBoard.TryAcknowledge(me, p.Name, c.See.SceneId)) continue;
                (float px, float pz) = p.PositionAt(GameClient.Now);
                (float x, float z) = c.See.Position;
                IdleSpots.Face(c, IdleSpots.HeadingTo(x, z, px, pz), 0.25f);
                _pending = p.Name;
                _pendingEmote = Chatter.Pick(c, Emotes070.Greeting);
                _pendingAt = c.Time + 0.7;
                return;
            }
            // forget players who left, so a new meeting is a new roll
            foreach (string gone in _seen.Keys.Where(n => !present.Contains(n)).ToList())
            {
                _seen.Remove(gone);
                _rolled.Remove(gone);
            }
        }
    }
}
