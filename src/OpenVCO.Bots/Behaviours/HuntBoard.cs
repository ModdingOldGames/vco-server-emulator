using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Navigation;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// What the bots of this process hunt and work at, so that they spread out as polite players do (owner 2027-01-01: "bots on farming
    /// script all go together"): who goes for which monster, tree or ore heap, and round which spot each one farms. A claim nobody
    /// renews runs out by itself.
    /// </summary>
    public static class HuntBoard
    {
        /// <summary>Seconds a claim on a target holds without being renewed.</summary>
        public const double ClaimSeconds = 8;
        /// <summary>Metres between the farming spots of two bots, where the ground allows it.</summary>
        public const float SpotSpacing = 15f;
        /// <summary>Metres farther a bot walks to a free target rather than join another's.</summary>
        public const float FreeWay = 60f;
        /// <summary>A target this much farther than the nearest good one is not looked at.</summary>
        public const float ChoiceWidth = 12f;
        /// <summary>A taken target counts this much of a free one.</summary>
        public const double TakenWeight = 0.05;

        private static readonly object Sync = new object();
        private static readonly Dictionary<string, (int Scene, int Target, double Until)> Claims = new Dictionary<string, (int, int, double)>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, (int Scene, float X, float Z, double Until)> Spots = new Dictionary<string, (int, float, float, double)>(StringComparer.OrdinalIgnoreCase);

        public static void Claim(string bot, int scene, int target)
        {
            lock (Sync) Claims[bot] = (scene, target, GameClient.Now + ClaimSeconds);
        }

        public static void Release(string bot)
        {
            lock (Sync) Claims.Remove(bot);
        }

        /// <summary>Whether another bot goes for this target.</summary>
        public static bool Claimed(string bot, int scene, int target) => ClaimedIn(bot, scene).Contains(target);

        /// <summary>Everything other bots go for in this scene.</summary>
        public static HashSet<int> ClaimedIn(string bot, int scene)
        {
            double now = GameClient.Now;
            var taken = new HashSet<int>();
            lock (Sync)
                foreach (KeyValuePair<string, (int Scene, int Target, double Until)> claim in Claims)
                    if (claim.Value.Scene == scene && claim.Value.Until > now && !string.Equals(claim.Key, bot, StringComparison.OrdinalIgnoreCase)) taken.Add(claim.Value.Target);
            return taken;
        }

        public static void TakeSpot(string bot, int scene, float x, float z, double seconds)
        {
            lock (Sync) Spots[bot] = (scene, x, z, GameClient.Now + seconds);
        }

        /// <summary>Metres from here to the nearest farming spot of another bot.</summary>
        public static float SpotDistance(string bot, int scene, float x, float z)
        {
            double now = GameClient.Now;
            float best = float.MaxValue;
            lock (Sync)
                foreach (KeyValuePair<string, (int Scene, float X, float Z, double Until)> spot in Spots)
                    if (spot.Value.Scene == scene && spot.Value.Until > now && !string.Equals(spot.Key, bot, StringComparison.OrdinalIgnoreCase))
                        best = Math.Min(best, Metres(spot.Value.X - x, spot.Value.Z - z));
            return best;
        }

        internal static float Metres(float dx, float dz) => (float)Math.Sqrt(dx * dx + dz * dz);

        /// <summary>
        /// A weighted random pick, near ones likelier (-1: nothing to pick from). A free one is taken first; only when the nearest free
        /// one lies more than <see cref="FreeWay"/> farther than the nearest of all do the taken ones count too, each far less.
        /// fromSpot: metres from the bot's own farming spot.
        /// </summary>
        public static int Choose(Random random, IReadOnlyList<(float Distance, float FromSpot, bool Taken)> from)
        {
            if (from.Count == 0) return -1;
            float nearest = from.Min(f => f.Distance), free = from.Where(f => !f.Taken).Select(f => f.Distance).DefaultIfEmpty(float.MaxValue).Min();
            bool onlyFree = free <= nearest + FreeWay;
            float near = onlyFree ? free : nearest;
            var weights = new double[from.Count];
            double sum = 0;
            for (int i = 0; i < from.Count; i++)
            {
                (float distance, float fromSpot, bool taken) = from[i];
                if (onlyFree && taken || distance > near + ChoiceWidth) continue;
                // e-fold 5 m of way; round the own spot all alike, beyond 15 m less and less
                sum += weights[i] = Math.Exp(-(distance - near) / 5) * Math.Exp(-Math.Min(100f, Math.Max(0f, fromSpot - 15f)) / 20) * (taken ? TakenWeight : 1);
            }
            double roll = random.NextDouble() * sum;
            int last = -1;
            for (int i = 0; i < weights.Length; i++)
            {
                if (weights[i] <= 0) continue;
                last = i;
                if ((roll -= weights[i]) < 0) break;
            }
            return last;
        }

        /// <summary>Forgets everything (tests).</summary>
        public static void Reset()
        {
            lock (Sync)
            {
                Claims.Clear();
                Spots.Clear();
            }
        }
    }

    /// <summary>Room between people: nobody stands inside another. Of two bots one makes way, and a bot always makes way for a player.</summary>
    internal static class Elbow
    {
        /// <summary>Somebody standing nearer than this is stood in.</summary>
        public const float TooNear = 1.1f;
        /// <summary>The room a bot looks for when it picks a place to stand.</summary>
        public const float Room = 1.5f;

        private static IEnumerable<(Entity Who, float X, float Z)> Standing(BotContext c, bool walking = false)
            => c.See.Players.Where(p => p.Id != c.Self.Id && p.IsMoving(GameClient.Now) == walking).Select(p => (p, p.PositionAt(GameClient.Now).Item1, p.PositionAt(GameClient.Now).Item2));

        /// <summary>Whether this bot has to make way for somebody who stands where it stands (walking: who walks where it walks).</summary>
        public static bool Crowded(BotContext c, bool walking = false)
        {
            (float x, float z) = c.See.Position;
            return Standing(c, walking).Any(p => HuntBoard.Metres(p.X - x, p.Z - z) < TooNear
                && (!GreetingEtiquette.IsBot(p.Who.Name) || string.CompareOrdinal(c.See.Name, p.Who.Name) > 0));
        }

        /// <summary>
        /// Where to stand round a point: on the circle, the open place nearest to the bot's own side with room to everybody who stands
        /// there; with no such place the one with the most room; null when no place is open.
        /// </summary>
        public static (float X, float Z)? Side(BotContext c, float x, float z, float radius)
        {
            (float ox, float oz) = c.See.Position;
            double bearing = HuntBoard.Metres(ox - x, oz - z) < 0.1f ? c.Random.NextDouble() * Math.PI * 2 : Math.Atan2(oz - z, ox - x);
            NavGrid? grid = c.Nav.Grid;
            bool middle = grid != null && grid.IsWalkable(x, z);
            List<(float X, float Z)> others = Standing(c).Select(p => (p.X, p.Z)).Where(p => HuntBoard.Metres(p.X - x, p.Z - z) < radius + Room).ToList();
            (float X, float Z)? best = null;
            float bestRoom = -1;
            int turn = c.Random.Next(2) == 0 ? 1 : -1;
            for (int i = 0; i < 16; i++)
            {
                double angle = bearing + turn * (i % 2 == 0 ? -1 : 1) * ((i + 1) / 2) * Math.PI / 8;
                float px = x + (float)Math.Cos(angle) * radius, pz = z + (float)Math.Sin(angle) * radius;
                if (grid != null && (!grid.IsWalkable(px, pz) || middle && !grid.LineOfSight(px, pz, x, z))) continue;
                float room = others.Count == 0 ? float.MaxValue : others.Min(o => HuntBoard.Metres(o.X - px, o.Z - pz));
                if (room >= Room) return (px, pz);
                if (room > bestRoom) (best, bestRoom) = ((px, pz), room);
            }
            return best;
        }
    }

    /// <summary>
    /// A bot resting or waiting in the open country makes room when somebody already stands in its place: one step aside. Not in a
    /// party (there everybody has his own place beside the captain), a fight, at work or while it talks to somebody.
    /// </summary>
    public sealed class KeepApartReflex : IReflex
    {
        /// <summary>Memory key: when the bot last worked at a tree, an ore heap or a field.</summary>
        internal const string WorkKey = "last-work";

        private double _stillSince = -1, _nextLook, _nextStep;

        public void Tick(BotContext c)
        {
            if (c.See.IsMoving) { _stillSince = -1; return; }
            if (_stillSince < 0) _stillSince = c.Time;
            if (c.Time < _nextLook) return;
            _nextLook = c.Time + 0.5;
            if (!c.KeepsApart || c.Time < _nextStep || c.Time - _stillSince < 1 || !c.See.OnLand || c.See.Hp <= 0
                || c.See.SceneKind is not (SceneKind.Suburb or SceneKind.Island) || c.Orders.PartyLeader != null || c.Orders.PartyStay
                || c.See.UnderAttack || Fighting.Striking(c) != 0 || c.See.DuelOpponent != null || c.See.ArenaOpponent != null
                || c.Time - c.See.LastDialogueAt < 20 || c.Memory.TryGetValue(WorkKey, out object? at) && at is double worked && c.Time - worked < 15
                || c.Nav.Status == Navigation.NavStatus.Moving || !Elbow.Crowded(c)) return;
            (float x, float z) = c.See.Position;
            _nextStep = c.Time + 6;
            if (Elbow.Side(c, x, z, 2f) is { } aside) c.Client.MoveTo(aside.X, aside.Z);
        }
    }
}
