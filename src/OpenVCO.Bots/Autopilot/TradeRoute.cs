using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Knowledge;

namespace OpenVCO.Bots.Autopilot
{
    public enum OrderKind
    {
        /// <summary>Buy trade goods until this many are aboard (0 = fill the hold).</summary>
        Buy,
        /// <summary>Sell this many (0 = all aboard).</summary>
        Sell,
        /// <summary>Take a quest from its giver in this port (when the server offers it).</summary>
        AcceptQuest,
        /// <summary>Hand quest goods in at the quest's NPC in this port (partial deliveries count towards the total).</summary>
        DeliverQuest,
        /// <summary>Buy the goods a carrying quest still needs (the quest's count minus what was delivered and is aboard).</summary>
        BuyForQuest,
    }

    /// <summary>One order at a stop (the Anno route station's goods slot).</summary>
    public sealed class RouteOrder
    {
        public OrderKind Kind { get; set; }
        /// <summary>Goods key (namelist id); for quest orders the quest's article (filled from the quest).</summary>
        public string Goods { get; set; } = "";
        public int Amount { get; set; }
        /// <summary>Buy: do not pay more than this per unit (0 = any). Sell: do not sell below this (0 = any).</summary>
        public int PriceLimit { get; set; }
        public int QuestId { get; set; }

        public override string ToString() => Kind switch
        {
            OrderKind.Buy => $"buy {Goods} to {(Amount > 0 ? Amount.ToString() : "full")}",
            OrderKind.Sell => $"sell {(Amount > 0 ? Amount.ToString() : "all")} {Goods}",
            OrderKind.AcceptQuest => $"accept quest {QuestId}",
            OrderKind.DeliverQuest => $"deliver quest {QuestId}",
            _ => $"buy {Goods} for quest {QuestId}",
        };
    }

    /// <summary>A port the route calls at, with its orders (done in the order: deliver, sell, accept, buy).</summary>
    public sealed class RouteStop
    {
        /// <summary>The port (WorldAtlas.PortOf) of the market.</summary>
        public int Port { get; set; }
        public string Name { get; set; } = "";
        public List<RouteOrder> Orders { get; set; } = new List<RouteOrder>();
        /// <summary>Repair the hull at the shipyard here when it is below this percentage (0 = never).</summary>
        public int RepairBelow { get; set; }

        /// <summary>Stops saved before 2026-12-27 have the scene group for all six New World ports; the name says which one was
        /// chosen, and one without a known name goes to Cruz. True when the stop changed.</summary>
        public bool Upgrade()
        {
            if (Port != WorldAtlas.NewWorldGroup) return false;
            Port = Name switch
            {
                "Seward" => 1603001,
                "Salinas" => 1603003,
                "Magellan Supply Station" => 1603004,
                "San Francisco" => 1603011,
                "San Diego" => 1603012,
                _ => 1603002,
            };
            return true;
        }
    }

    /// <summary>
    /// An automatic trade route (Anno-style): stops visited in a loop, each with buy / sell / quest orders, and how the
    /// captain deals with pirates on the way.
    /// </summary>
    public sealed class TradeRoute
    {
        public string Name { get; set; } = "New route";
        public List<RouteStop> Stops { get; set; } = new List<RouteStop>();
        /// <summary>Rounds to sail (0 = until stopped).</summary>
        public int Rounds { get; set; }
        /// <summary>Keep this much silver: buying stops at it.</summary>
        public int SilverReserve { get; set; } = 500;
        /// <summary>Fight pirates and hostile ships with the sea battle settings (off: the route pauses for the player).</summary>
        public bool AutoBattle { get; set; } = true;
        /// <summary>Fight this route's battles with <see cref="Strategy"/> instead of the Autopilot window's sea strategy.</summary>
        public bool OwnStrategy { get; set; }
        public SeaStrategy Strategy { get; set; } = SeaStrategy.Broadside;
        /// <summary>Pirates' demand answer used on this route (Ask = the player decides; the route waits).</summary>
        public BribePolicy Bribe { get; set; } = BribePolicy.Ask;
        public int MaxBribe { get; set; } = 2000;
        /// <summary>Repair the hull at any stop when it is below this percentage (0 = never).</summary>
        public int RepairBelow { get; set; } = 60;
        /// <summary>Stop the route when the quests of its orders are all completed.</summary>
        public bool StopWhenQuestsDone { get; set; }

        public IEnumerable<int> QuestIds => Stops.SelectMany(s => s.Orders).Where(o => o.QuestId != 0).Select(o => o.QuestId).Distinct();

        /// <summary>Problems that keep the route from running ("Stop 2 has no orders").</summary>
        public List<string> Check()
        {
            var problems = new List<string>();
            if (Stops.Count < 2) problems.Add("A route needs at least two stops.");
            for (int i = 0; i < Stops.Count; i++)
            {
                RouteStop s = Stops[i];
                if (s.Port == 0) problems.Add($"Stop {i + 1} has no port.");
                foreach (RouteOrder o in s.Orders)
                {
                    if ((o.Kind == OrderKind.Buy || o.Kind == OrderKind.Sell) && string.IsNullOrEmpty(o.Goods)) problems.Add($"Stop {i + 1}: an order has no goods.");
                    if ((o.Kind == OrderKind.AcceptQuest || o.Kind == OrderKind.DeliverQuest || o.Kind == OrderKind.BuyForQuest) && o.QuestId == 0) problems.Add($"Stop {i + 1}: a quest order has no quest.");
                }
            }
            return problems;
        }
    }

    /// <summary>A price seen at a market (the trade-goods shelf: buy price; the cargo sale price shown there: sell price).</summary>
    public sealed class PriceNote
    {
        public int Port { get; set; }
        public string Goods { get; set; } = "";
        public int Buy { get; set; }
        public int Sell { get; set; }
        /// <summary>Unix seconds when seen.</summary>
        public long At { get; set; }
    }

    /// <summary>Prices the player has seen, by port and goods (the route editor shows them; the route uses price limits).</summary>
    public sealed class PriceBook
    {
        private readonly List<PriceNote> _notes;

        public PriceBook(List<PriceNote> notes) => _notes = notes;

        public PriceNote? Get(int port, string goods) => _notes.FirstOrDefault(n => n.Port == port && n.Goods == goods);

        public IEnumerable<PriceNote> At(int port) => _notes.Where(n => n.Port == port);

        public void NoteBuy(int port, string goods, int price) => Note(port, goods, n => n.Buy = price);

        public void NoteSell(int port, string goods, int price) => Note(port, goods, n => n.Sell = price);

        private void Note(int port, string goods, Action<PriceNote> set)
        {
            if (port == 0 || string.IsNullOrEmpty(goods)) return;
            PriceNote? n = Get(port, goods);
            if (n == null)
            {
                n = new PriceNote { Port = port, Goods = goods };
                _notes.Add(n);
            }
            set(n);
            n.At = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }

        /// <summary>Best known profit per unit carrying goods from one port to another (sell there - buy here), null when unknown.</summary>
        public int? Margin(int from, int to, string goods)
        {
            PriceNote? a = Get(from, goods), b = Get(to, goods);
            if (a == null || b == null || a.Buy <= 0 || b.Sell <= 0) return null;
            return b.Sell - a.Buy;
        }
    }
}
