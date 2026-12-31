using System;
using OpenVCO.Bots.Navigation;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// Has time for the player it was just talking to: leaves its own business, comes up to him where the answer needs it (a
    /// trade, a duel), stands and waits until <see cref="BotOrders.WaitUntil"/>, and stays while a trade window is open. Then
    /// the errand it left goes on. The social reflex only answers; whatever ran beside it (a quest) walked on with the next
    /// tick, so "Come closer and I'll trade with you" came from a bot on its way out of town.
    /// Gives way at once to a fight, a duel, an arena match, a team and "follow".
    /// </summary>
    public sealed class WaitForPlayerBehaviour : Behaviour
    {
        /// <summary>Seconds a bot waits after "come closer" and an offered trade / after an invitation or a challenge / after a word.</summary>
        public const double TradeSeconds = 30, AnswerSeconds = 20, TalkSeconds = 8;
        /// <summary>Metres: how near it comes for a trade and a duel; a player farther away than TalkRange stops nobody with a word.</summary>
        public const float TradeReach = 6f, DuelReach = 15f, TalkRange = 15f;

        /// <summary>Above every errand of its own; what matters more is asked for in <see cref="Wanted"/>.</summary>
        private const double Desire = 2.0;

        private bool _faced;

        /// <summary>Asks the bot to wait for a player. A shorter wait never cuts a longer one short.</summary>
        /// <param name="reach">come up to him as near as this (m); 0 = stand where it is</param>
        /// <param name="then">to do once it is that near</param>
        public static void Wait(BotContext c, string player, double seconds, float reach = 0, Action? then = null)
        {
            BotOrders orders = c.Orders;
            bool same = c.Time < orders.WaitUntil && string.Equals(orders.WaitFor, player, StringComparison.OrdinalIgnoreCase);
            orders.WaitUntil = same ? Math.Max(orders.WaitUntil, c.Time + seconds) : c.Time + seconds;
            orders.WaitFor = player;
            if (same && reach <= 0) return; // a word on the way does not stop it from coming
            orders.WaitReach = reach;
            orders.WaitThen = then;
        }

        /// <summary>A word from a player close by: it stops to talk.</summary>
        public static void Talk(BotContext c, string player)
        {
            // somebody else it has just asked to come is not left standing for a "hi" in passing
            if (c.Time < c.Orders.WaitUntil && !string.Equals(c.Orders.WaitFor, player, StringComparison.OrdinalIgnoreCase)) return;
            if (c.See.FindPlayer(player) is { } near && c.See.DistanceTo(near) <= TalkRange) Wait(c, player, TalkSeconds);
        }

        public static bool Trading(BotContext c) => c.World.View(ViewId.TradeMine) != null || c.World.View(ViewId.TradeTheirs) != null;

        private static bool Wanted(BotContext c)
        {
            if (c.Time >= c.Orders.WaitUntil && !Trading(c)) return false;
            if (!c.See.OnLand || c.See.UnderAttack || c.See.DuelOpponent != null || c.See.InArenaMatch) return false;
            if (c.See.PlayerAttacker != null && c.Time - c.See.PlayerAttackedAt <= 25) return false;
            if (c.Orders.PartyLeader != null || c.Orders.Follow != null) return false;
            if (c.Self.Int("Dead") != 0 || c.See.HpRatio < 0.5) return false;
            if (c.Memory.ContainsKey(GuardBehaviour.FoesKey)) return false; // a siege defender keeps its post
            return c.Self.Int("SelectState") != BrowseStallsBehaviour.StallState;
        }

        private static Entity? Far(BotContext c)
            => c.Orders.WaitReach > 0 && c.See.FindPlayer(c.Orders.WaitFor) is { } player && c.See.DistanceTo(player) > c.Orders.WaitReach ? player : null;

        public override double Score(BotContext c)
        {
            if (!Wanted(c)) return 0;
            // one that sits or stands about anyway stays as it is
            if (LoiterBehaviour.Calm.Contains(c.Stats.Behaviour) && !c.See.IsMoving && Far(c) == null) return 0;
            return Desire;
        }

        public override void Start(BotContext c)
        {
            c.Nav.Stop();
            _faced = false;
            c.Log($"waits for {c.Orders.WaitFor}");
        }

        public override BehaviourResult Tick(BotContext c)
        {
            BotOrders orders = c.Orders;
            if (Trading(c)) orders.WaitUntil = Math.Max(orders.WaitUntil, c.Time + 2);
            if (!Wanted(c))
            {
                if (c.Nav.Status == NavStatus.Moving) c.Nav.Stop();
                return BehaviourResult.Running; // scores 0: the next decision takes something else (Done would rest it for 3 s)
            }
            if (Far(c) is { } player)
            {
                (float x, float z) = player.PositionAt(GameClient.Now);
                c.Nav.GoTo(x, z, orders.WaitReach - 1f);
                c.Nav.Update();
                return BehaviourResult.Running;
            }
            if (orders.WaitReach > 0 && c.See.FindPlayer(orders.WaitFor) != null)
            {
                // there: from here on it stands, and he has the whole time again
                Action? then = orders.WaitThen;
                orders.WaitReach = 0;
                orders.WaitThen = null;
                orders.WaitUntil = Math.Max(orders.WaitUntil, c.Time + AnswerSeconds);
                c.Nav.Stop();
                then?.Invoke();
                return BehaviourResult.Running;
            }
            if (!_faced && !c.See.IsMoving && c.See.FindPlayer(orders.WaitFor) is { } near)
            {
                _faced = true;
                (float px, float pz) = near.PositionAt(GameClient.Now);
                (float x, float z) = c.See.Position;
                IdleSpots.Face(c, IdleSpots.HeadingTo(x, z, px, pz), 0.25f);
            }
            return BehaviourResult.Running;
        }

        public override void Stop(BotContext c) => c.Nav.Stop();
    }
}
