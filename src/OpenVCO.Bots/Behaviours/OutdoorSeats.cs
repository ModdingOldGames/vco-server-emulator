using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Client;
using OpenVCO.Client.World;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// The benches, stools, stumps and ledges of a town as a loitering bot sees them (OpenVCO addition, docs/bots.md "Idle life"),
    /// and which of them it may take. The seats come from the server ("TownLife Outdoor", "TownLife Seats") once per idle spell.
    /// Process-wide like <see cref="SocialBoard"/>: a bot claims its seat before it walks there, so no two set out for the same one.
    /// Players come first: a seat somebody has or walks to is left alone, of the seats near a player bots have at most half, and
    /// the last free one of a group stays free.
    /// </summary>
    public static class OutdoorSeats
    {
        /// <summary>How far a bot walks to a seat (m).</summary>
        public const float Range = 40f;
        /// <summary>The seats "near a player" lie within this of him (m).</summary>
        public const float NearPlayer = 25f;
        /// <summary>Seats within this of one another are a group: one of them stays free (m).</summary>
        public const float GroupReach = 12f;
        /// <summary>Two this close sit side by side and may talk (m).</summary>
        public const float SideBySide = 1.6f;

        public sealed class Place
        {
            public int Index { get; set; }
            public float X { get; set; }
            public float Y { get; set; }
            public float Z { get; set; }
            public int Heading { get; set; }
            public string Kind { get; set; } = "";
            public float StandX { get; set; }
            public float StandZ { get; set; }
            /// <summary>Somebody sat there when the server answered.</summary>
            public bool Held { get; set; }
            /// <summary>The edge of a quay or terrace, or a low wall: by day and in dry weather only, like the townsfolk.</summary>
            public bool Edge => Kind.StartsWith("ledge", StringComparison.Ordinal) || Kind.StartsWith("wall", StringComparison.Ordinal);
        }

        public enum Who { Player, Bot, Npc }

        /// <summary>Somebody near the seats: where he is, and where he is going.</summary>
        public readonly struct Person
        {
            public Person(string name, Who who, float x, float z, float toX, float toZ, bool moving)
            {
                Name = name; Who = who; X = x; Z = z; ToX = toX; ToZ = toZ; Moving = moving;
            }
            public string Name { get; }
            public Who Who { get; }
            public float X { get; }
            public float Z { get; }
            public float ToX { get; }
            public float ToZ { get; }
            public bool Moving { get; }
        }

        private static readonly object Sync = new object();
        private static readonly Dictionary<(int Scene, int Index), (string Bot, DateTime Until)> Claims = new Dictionary<(int, int), (string, DateTime)>();

        /// <summary>Joins "TownSeats scene count (x y z heading kind standX standZ held)..." and "TownOutdoor scene count (index)...":
        /// the seats out of doors. Empty when one of the two is for another scene.</summary>
        public static List<Place> Read(string seats, string outdoor, int scene)
        {
            var list = new List<Place>();
            string[] w = seats.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries), o = outdoor.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            string here = scene.ToString(CultureInfo.InvariantCulture);
            if (w.Length < 3 || o.Length < 3 || w[1] != here || o[1] != here) return list;
            float F(string s) => float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
            for (int i = 3; i < o.Length; i++)
            {
                int index = int.Parse(o[i], CultureInfo.InvariantCulture), k = 3 + index * 8;
                if (index < 0 || k + 7 >= w.Length) continue;
                list.Add(new Place
                {
                    Index = index, X = F(w[k]), Y = F(w[k + 1]), Z = F(w[k + 2]), Heading = int.Parse(w[k + 3], CultureInfo.InvariantCulture), Kind = w[k + 4],
                    StandX = F(w[k + 5]), StandZ = F(w[k + 6]), Held = w[k + 7] == "1",
                });
            }
            return list;
        }

        /// <summary>Players, bots and NPCs around the bot, without itself.</summary>
        public static List<Person> People(BotContext c)
        {
            double now = GameClient.Now;
            var list = new List<Person>();
            void add(Entity e, Who who)
            {
                (float x, float z) = e.PositionAt(now);
                list.Add(new Person(e.Name, who, x, z, e.DestX, e.DestZ, e.IsMoving(now)));
            }
            foreach (Entity p in c.See.Players)
                if (p.Name.Length > 0 && !p.Name.Equals(c.See.Name, StringComparison.OrdinalIgnoreCase)) add(p, GreetingEtiquette.IsBot(p.Name) ? Who.Bot : Who.Player);
            foreach (Entity n in c.See.Npcs) add(n, Who.Npc);
            return list;
        }

        /// <summary>Whether he sits on this seat.</summary>
        public static bool Sits(Person p, Place s) => !p.Moving && Apart(p.X, p.Z, s.X, s.Z) < 0.5f;

        /// <summary>Whether he walks to this seat or stands before it.</summary>
        public static bool Wants(Person p, Place s)
            => p.Moving ? Apart(p.ToX, p.ToZ, s.StandX, s.StandZ) < 1.3f || Apart(p.ToX, p.ToZ, s.X, s.Z) < 1.3f : StandsBefore(p, s);

        public static bool StandsBefore(Person p, Place s) => !p.Moving && (Apart(p.X, p.Z, s.StandX, s.StandZ) < 1.4f || Apart(p.X, p.Z, s.X, s.Z) < 1.4f);

        /// <summary>Chooses a seat for the bot within <see cref="Range"/> of (x, z) and claims it for so many seconds; null when none
        /// is to be had. <paramref name="company"/> (0..1): how gladly it sits down beside another bot. <paramref name="not"/>: tried already.</summary>
        public static Place? Take(string bot, int scene, IReadOnlyList<Place> seats, IReadOnlyList<Person> people, float x, float z, bool edges,
            double company, Random random, double seconds, ICollection<int>? not = null)
        {
            lock (Sync)
            {
                DateTime now = SocialBoard.Clock();
                foreach (var old in Claims.Where(k => now >= k.Value.Until || k.Value.Bot.Equals(bot, StringComparison.OrdinalIgnoreCase)).Select(k => k.Key).ToList()) Claims.Remove(old);
                var taken = new bool[seats.Count];
                var bots = new bool[seats.Count];
                for (int i = 0; i < seats.Count; i++)
                {
                    Place s = seats[i];
                    bots[i] = Claims.ContainsKey((scene, s.Index)) || people.Any(p => p.Who == Who.Bot && Sits(p, s));
                    taken[i] = bots[i] || s.Held || people.Any(p => Sits(p, s));
                }
                int best = -1;
                double bestScore = double.MinValue;
                for (int i = 0; i < seats.Count; i++)
                {
                    Place s = seats[i];
                    float far = Apart(s.X, s.Z, x, z);
                    if (taken[i] || far > Range || s.Edge && !edges || not != null && not.Contains(s.Index) || people.Any(p => Wants(p, s))) continue;
                    // the last free one of the group stays free (a seat all alone is no group)
                    bool group = false, free = false, mate = false;
                    for (int k = 0; k < seats.Count; k++)
                    {
                        float d = k == i ? float.MaxValue : Apart(s.X, s.Z, seats[k].X, seats[k].Z);
                        if (d > GroupReach) continue;
                        group = true;
                        free |= !taken[k];
                        mate |= bots[k] && d < SideBySide;
                    }
                    if (group && !free) continue;
                    if (people.Any(p => p.Who == Who.Player && Apart(p.X, p.Z, s.X, s.Z) <= NearPlayer && !HalfStaysFree(p, seats, bots))) continue;
                    double score = -0.08 * far + 2.5 * random.NextDouble() + (mate ? 3 * company : 0);
                    if (score <= bestScore) continue;
                    bestScore = score;
                    best = i;
                }
                if (best < 0) return null;
                Claims[(scene, seats[best].Index)] = (bot, now.AddSeconds(seconds));
                return seats[best];
            }
        }

        private static bool HalfStaysFree(Person player, IReadOnlyList<Place> seats, bool[] bots)
        {
            int near = 0, by = 0;
            for (int i = 0; i < seats.Count; i++)
            {
                if (Apart(player.X, player.Z, seats[i].X, seats[i].Z) > NearPlayer) continue;
                near++;
                if (bots[i]) by++;
            }
            return (by + 1) * 2 <= near;
        }

        public static void Release(string bot)
        {
            lock (Sync) foreach (var mine in Claims.Where(k => k.Value.Bot.Equals(bot, StringComparison.OrdinalIgnoreCase)).Select(k => k.Key).ToList()) Claims.Remove(mine);
        }

        /// <summary>The bot that claimed the seat, or null (diagnostics, tests).</summary>
        public static string? ClaimedBy(int scene, int index)
        {
            lock (Sync) return Claims.TryGetValue((scene, index), out var claim) && SocialBoard.Clock() < claim.Until ? claim.Bot : null;
        }

        public static void Reset() { lock (Sync) Claims.Clear(); }

        private static float Apart(float ax, float az, float bx, float bz) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
    }
}
