using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Autopilot
{
    /// <summary>
    /// Sails a trade route: at each stop it hands in quest goods (carrying quests accept partial deliveries), sells, takes
    /// quests, buys (quest goods first, then the trade goods of the orders), restocks provisions and repairs, then travels to
    /// the next stop over the atlas route (walking to the docker, sailing, landing). Pirates on the way are answered by the
    /// route's bribe policy; a fight is left to the sea battle settings (escort mode) when the route's auto battle is on,
    /// else the route pauses for the player. Prices seen at the markets go to the price book.
    /// </summary>
    public sealed class TradeRouteBehaviour : ErrandBehaviour, IResumable
    {
        /// <summary>The ship's provisions (bag article eaten by the crew at sea, bought from a Docker).</summary>
        public const string ProvisionItem = "IDName00004590";

        private enum Job { Deliver, Accept, Market, Provisions, Repair }

        private sealed class Task
        {
            public Job Job;
            public int Quest;
            public Task(Job job, int quest = 0) { Job = job; Quest = quest; }
            public override string ToString() => Quest != 0 ? Job + " " + Quest : Job.ToString();
        }

        private enum Step { Arrive, Errand, Work, Leave }
        private enum Trade { Sell, NextBuy, Asking, Buying, Done }

        private readonly SeaBattleBehaviour _battle;
        private readonly SeaWatch _watch;
        private readonly PriceBook _prices;
        private TradeRoute? _route;
        private int _stop;
        private readonly Queue<Task> _tasks = new Queue<Task>();
        private Task? _task;
        private Step _step;
        private double _stepAt;
        private bool _fighting;
        private Trade _trade;
        private int _buyIndex, _cargoBefore;
        private string _buyGoods = "";
        private int _buyWant;
        private readonly List<RouteOrder> _buys = new List<RouteOrder>();
        private readonly HashSet<string> _failedGoods = new HashSet<string>();
        private int _acceptOption;
        private NpcDialogueMessage? _paged;
        private int _pages;
        private bool _acceptSent;
        private double _bribeAnsweredAt = double.NegativeInfinity;

        public TradeRouteBehaviour(SeaBattleBehaviour battle, SeaWatch watch, PriceBook prices)
        {
            _battle = battle;
            _watch = watch;
            _prices = prices;
        }

        public TradeRoute? Route => _route;
        public int StopIndex => _stop;
        public int RoundsDone { get; private set; }
        public int Profit { get; private set; }
        public string Status { get; private set; } = "";
        public string EndReason { get; private set; } = "";
        /// <summary>The route waits for the player (pirates' demand under Ask, or a fight without auto battle).</summary>
        public bool Waiting { get; private set; }
        /// <summary>Keep this many game days of full-sail provisions aboard (0 = do not buy): one covers a world-map leg of 5-8
        /// game minutes several times over and leaves a starter's hold for the goods (a provision weighs 1; 10 sailors eat 48 a
        /// game day, a starter ship loads 300).</summary>
        public int ProvisionDays { get; set; } = 1;
        /// <summary>Log of what happened at the stops (newest last, at most 40 lines).</summary>
        public List<string> Journal { get; } = new List<string>();
        private int _moneyAtStart;
        private int _sailRefusalsSeen;

        /// <summary>Why a route ends when the ship cannot leave port (player-facing, bots.json).</summary>
        public const string WreckReason = "The ship is a wreck: have her repaired, then start the route again.";
        /// <summary>A whole round without an order to carry out: the captain would count rounds in port without end.</summary>
        public const string IdleReason = "The route has nothing to do at any stop: add orders, then start it again.";
        public const string StuckReason = "The ship cannot put to sea: the route has stopped.";
        /// <summary>Rounds in which no order could be carried out are not counted; so many in a row end the route.</summary>
        public const string EmptyReason = "No order could be carried out for three rounds: the route has stopped.";
        private const int EmptyRoundsMost = 3;
        /// <summary>Every quest of the route is done and nothing else is ordered.</summary>
        public const string QuestsDoneReason = "Route done: its quests are completed and cannot be taken again now.";
        public const string NoQuestReason = "None of its quests can be taken now: the route has stopped.";
        public const string GoodsLeftReason = "Goods for a quest could not be handed in and are still aboard: the route has stopped.";
        // the last stop is behind, but goods for a quest wait to be handed in: the round ends where that happens
        private bool _roundOpen;
        private int _openPasses;
        // taken on this route, and its goods not looked for yet
        private readonly HashSet<int> _toFetch = new HashSet<int>();
        // his giver would not let him have it
        private readonly HashSet<int> _refused = new HashSet<int>();
        private bool _goOn, _finished, _traded;
        // this round: an order carried out (goods, quests), the ship looked after (repair, provisions), a task that failed
        private bool _orderDone, _shipServed, _taskFailed;
        private int _emptyRounds;

        /// <summary>The route to sail; with <paramref name="goOn"/> the one that was stopped goes on with its rounds.</summary>
        public void Load(TradeRoute route, int startStop = 0, bool goOn = false)
        {
            _goOn = goOn && _route == route && !_finished;
            _route = route;
            _stop = Math.Max(0, Math.Min(startStop, route.Stops.Count - 1));
        }

        public override double Score(BotContext c) => 1;

        public override void Start(BotContext c)
        {
            EndReason = "";
            Waiting = false;
            _fighting = false;
            _idleStops = 0;
            if (!_goOn)
            {
                _moneyAtStart = c.See.Money;
                RoundsDone = 0;
                _emptyRounds = 0;
                _orderDone = _shipServed = _taskFailed = false;
                _roundOpen = false;
                _openPasses = 0;
                _toFetch.Clear();
            }
            _refused.Clear();
            _goOn = _finished = false;
            _sailRefusalsSeen = c.Nav.SailRefusals;
            Begin(c, Step.Arrive);
            Note(c, $"route {_route?.Name} started at stop {_stop + 1}");
        }

        /// <summary>Back from a pause: the same stop with a fresh plan (Stop set the step back to Arrive), the rounds and the
        /// profit count on.</summary>
        public void Resume(BotContext c, double pausedSeconds)
        {
            EndReason = "";
            Waiting = false;
            _fighting = false;
            _sailRefusalsSeen = c.Nav.SailRefusals;
            _idleStops = 0;
            Begin(c, _step == Step.Leave ? Step.Leave : Step.Arrive);
            Note(c, $"route {_route?.Name} resumed at stop {_stop + 1}");
        }

        private void Note(BotContext c, string line)
        {
            Journal.Add(line);
            if (Journal.Count > 40) Journal.RemoveAt(0);
            c.Log("route: " + line);
        }

        private void Begin(BotContext c, Step step)
        {
            _step = step;
            _stepAt = c.Time;
        }

        /// <summary>Stops in a row that had nothing to do.</summary>
        private int _idleStops;

        private RouteStop CurrentStop => _route!.Stops[_stop];

        private BehaviourResult End(BotContext c, string why, bool done)
        {
            _finished = true;
            EndReason = why;
            Status = why;
            Note(c, why);
            base.Stop(c);
            return done ? BehaviourResult.Done : BehaviourResult.Failed;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (_route == null || _route.Stops.Count == 0) return End(c, "No route", false);
            Profit = c.See.Money - _moneyAtStart;
            NotePrices(c);

            // ---- the sea on the way
            if (c.See.AtSea)
            {
                _sailRefusalsSeen = c.Nav.SailRefusals;
                BehaviourResult? sea = Sea(c);
                if (sea != null) return sea.Value;
            }
            else if (_fighting)
            {
                _fighting = false;
                _battle.Stop(c);
            }
            Waiting = false;

            switch (_step)
            {
                case Step.Arrive:
                    if (QuestsOver(c)) return EndQuests(c);
                    PlanStop(c);
                    _idleStops = _tasks.Count > 0 ? 0 : _idleStops + 1;
                    if (_idleStops > _route.Stops.Count) return End(c, IdleReason, false);
                    Begin(c, Step.Errand);
                    return NextTask(c);
                case Step.Errand:
                case Step.Work:
                    return DoTask(c);
                case Step.Leave:
                {
                    if (_roundOpen && !QuestWaits(c))
                    {
                        CountRound(c);
                        if (RoundsOver(c) is { } over) return over;
                    }
                    if (QuestsOver(c)) return EndQuests(c);
                    _stop++;
                    if (_stop >= _route.Stops.Count)
                    {
                        _stop = 0;
                        if (QuestWaits(c))
                        {
                            // a whole way round without handing them in: once more, then it is no use
                            _openPasses = _roundOpen ? _openPasses + 1 : 0;
                            if (_openPasses >= 2) return End(c, GoodsLeftReason, false);
                            _roundOpen = true;
                        }
                        else
                        {
                            CountRound(c);
                            if (RoundsOver(c) is { } over) return over;
                        }
                    }
                    Begin(c, Step.Arrive);
                    return BehaviourResult.Running;
                }
            }
            return BehaviourResult.Running;
        }

        // ---- rounds -----------------------------------------------------------------------------------------------------

        private void CountRound(BotContext c)
        {
            bool done = _orderDone || _shipServed && !_taskFailed;
            _orderDone = _shipServed = _taskFailed = _roundOpen = false;
            _openPasses = 0;
            _emptyRounds = done ? 0 : _emptyRounds + 1;
            if (done)
            {
                RoundsDone++;
                Note(c, $"round {RoundsDone} done, money {c.See.Money} ({(Profit >= 0 ? "+" : "")}{Profit})");
            }
            else Note(c, $"no order carried out: the round does not count, money {c.See.Money} ({(Profit >= 0 ? "+" : "")}{Profit})");
        }

        private BehaviourResult? RoundsOver(BotContext c)
        {
            if (_emptyRounds >= EmptyRoundsMost) return End(c, EmptyReason, false);
            if (_route!.Rounds > 0 && RoundsDone >= _route.Rounds) return End(c, $"Route done: {RoundsDone} round(s), {(Profit >= 0 ? "+" : "")}{Profit} silver.", true);
            if (_route.StopWhenQuestsDone && _route.QuestIds.Any() && _route.QuestIds.All(id => Completed(c).Contains(id)))
                return End(c, "Route done: its quests are completed.", true);
            return null;
        }

        private IEnumerable<int> Ordered(OrderKind kind) => _route!.Stops.SelectMany(s => s.Orders).Where(o => o.Kind == kind).Select(o => o.QuestId);

        /// <summary>Goods for a quest are aboard, or it was taken after its market was passed: the round is not over. Only for quests the
        /// route hands in itself.</summary>
        private bool QuestWaits(BotContext c)
        {
            HashSet<int> accepted = Accepted(c);
            return Ordered(OrderKind.DeliverQuest).Any(id => accepted.Contains(id)
                && (_toFetch.Contains(id) || QuestGoods(c, id) is { } goods && c.See.CountOf(goods) > 0));
        }

        /// <summary>The way back at the end of the last round: only what its quests still need.</summary>
        private bool Homeward => _roundOpen && _route!.Rounds > 0 && RoundsDone + 1 >= _route.Rounds;

        private bool QuestsOnly => _route!.QuestIds.Any() && !_route.Stops.Any(s => s.Orders.Any(o => o.Kind == OrderKind.Buy || o.Kind == OrderKind.Sell));

        /// <summary>Not done yet, or offered again: the server marks every quest it would give now (repeatable ones by their waiting time).</summary>
        private static bool CanTake(BotContext c, int quest) => !Completed(c).Contains(quest)
            || QuestMarks.From(c.Client)?.Any(mark => mark.Quest == quest && mark.State == QuestMarks.Available) == true;

        /// <summary>All the route has to do are quests, and each of them is done or refused.</summary>
        private bool QuestsOver(BotContext c)
        {
            if (!QuestsOnly) return false;
            HashSet<int> accepted = Accepted(c);
            return _route!.QuestIds.All(id => !accepted.Contains(id) && (_refused.Contains(id) || !CanTake(c, id)));
        }

        private BehaviourResult EndQuests(BotContext c)
        {
            bool done = _route!.QuestIds.All(id => Completed(c).Contains(id));
            return End(c, done ? QuestsDoneReason : NoQuestReason, done);
        }

        // ---- pirates and battles ---------------------------------------------------------------------------------------

        private BehaviourResult? Sea(BotContext c)
        {
            TradeRoute r = _route!;
            if (_watch.BribeDemand > 0 || _watch.BribeBoxOpen)
            {
                c.Nav.Stop();
                int demand = _watch.BribeDemand;
                if (!_watch.AnswerBribe(c, r.Bribe, r.MaxBribe, r.AutoBattle, out bool paid))
                {
                    Waiting = true;
                    Status = demand > 0 ? $"Pirates demand {demand} silver: answer the box (the route waits)" : "Pirates: answer the box (the route waits)";
                    return BehaviourResult.Running;
                }
                if (c.Time - _bribeAnsweredAt > 30)
                {
                    _bribeAnsweredAt = c.Time;
                    Note(c, paid ? $"paid the pirates {demand} silver" : "refused the pirates: fighting");
                }
                Status = paid ? "Paying the pirates" : "Refusing the pirates";
                return BehaviourResult.Running;
            }
            if (!_fighting && c.Time < _calmUntil) return null;
            bool threat = _fighting || _watch.RecentBattle(8) || c.See.SeaNpcs.Any(s => s.Int("Dead") == 0 && c.See.DistanceTo(s) < 90f && c.Time - _battleHullAt(c) < 10);
            if (!threat) return null;
            if (!r.AutoBattle)
            {
                c.Nav.Stop();
                Waiting = true;
                Status = "Under attack: the route waits (auto battle is off)";
                if (!_watch.RecentBattle(30) && c.Time - _battleHullAt(c) > 30) { Waiting = false; return null; }
                return BehaviourResult.Running;
            }
            if (!_fighting)
            {
                _fighting = true;
                c.Nav.Stop();
                _battle.Escort = true;
                _battle.StrategyOverride = r.OwnStrategy ? r.Strategy : (SeaStrategy?)null;
                _battle.Start(c);
                Note(c, "attacked at sea: fighting");
            }
            BehaviourResult result = _battle.Tick(c);
            Status = "Sea battle: " + _battle.Status;
            if (result == BehaviourResult.Running) return BehaviourResult.Running;
            _fighting = false;
            _battle.Stop(c);
            Note(c, "battle over: " + _battle.EndReason);
            // outclassed: sail on (the voyage is the escape; encounter ships give up at a distance) and do not turn to
            // fight the same ships again at once
            if (_battle.Outclassed) _calmUntil = c.Time + 60;
            // the battle may have moved the ship offshore: travel on from where it is now
            if (ErrandNpc != null) BeginErrand(ErrandNpc);
            if (_task != null) Begin(c, Step.Errand);
            return BehaviourResult.Running;
        }

        private int _lastHull = -1;
        private double _hullAt = double.NegativeInfinity, _calmUntil = double.NegativeInfinity;

        private double _battleHullAt(BotContext c)
        {
            int hull = c.Self.Properties.ContainsKey("S/HP") ? c.Self.Int("S/HP") : c.Self.Int("RatioShipHP", 100);
            if (_lastHull >= 0 && hull < _lastHull) _hullAt = c.Time;
            _lastHull = hull;
            return _hullAt;
        }

        // ---- a stop -----------------------------------------------------------------------------------------------------

        private void PlanStop(BotContext c)
        {
            _failedGoods.Clear();
            _tasks.Clear();
            _task = null;
            RouteStop s = CurrentStop;
            HashSet<int> accepted = Accepted(c);
            foreach (RouteOrder o in s.Orders.Where(o => o.Kind == OrderKind.DeliverQuest))
                if (accepted.Contains(o.QuestId) && QuestGoods(c, o.QuestId) is { } goods && c.See.CountOf(goods) > 0) _tasks.Enqueue(new Task(Job.Deliver, o.QuestId));
            foreach (RouteOrder o in s.Orders.Where(o => !Homeward && o.Kind == OrderKind.AcceptQuest))
                if (!accepted.Contains(o.QuestId) && CanTake(c, o.QuestId)) _tasks.Enqueue(new Task(Job.Accept, o.QuestId));
            bool fetch = s.Orders.Any(o => o.Kind == OrderKind.BuyForQuest && _toFetch.Contains(o.QuestId));
            if (Homeward ? fetch || s.Orders.Any(o => o.Kind == OrderKind.Sell && c.See.CountOf(o.Goods) > 0)
                : s.Orders.Any(o => o.Kind == OrderKind.Buy || o.Kind == OrderKind.Sell || o.Kind == OrderKind.BuyForQuest)) _tasks.Enqueue(new Task(Job.Market));
            // on the way back the ship is served only where a voyage still follows
            bool sails = !Homeward || fetch || _route!.Stops.Any(other => other != s && other.Orders.Any(o => o.Kind == OrderKind.DeliverQuest
                && accepted.Contains(o.QuestId) && QuestGoods(c, o.QuestId) is { } load && c.See.CountOf(load) > 0));
            // provisions: counted from the bag against the crew's daily ration (the server's SupplyCost; SupplyDay is only
            // recomputed when the stock changes, so a fresh login read the default 10 days and never restocked)
            if (sails && ProvisionDays > 0 && ProvisionsNeeded(c) > 0) _tasks.Enqueue(new Task(Job.Provisions));
            int repairBelow = s.RepairBelow > 0 ? s.RepairBelow : _route!.RepairBelow;
            if (sails && repairBelow > 0 && (Supplies.Percent(c, SupplyKind.Hull) < repairBelow || Gear.ShipArmourWorn(c))) _tasks.Enqueue(new Task(Job.Repair));
            Note(c, $"stop {_stop + 1} {s.Name}: " + (_tasks.Count > 0 ? _tasks.Count + " to do" : "nothing to do"));
            // the last line of the journal stands in the window until the next one: so this is read on the whole way there
            if (_roundOpen) Note(c, "the round ends when the goods for its quests are handed in");
            if (_tasks.Count > 0) c.Log("route tasks: " + string.Join(", ", _tasks));
        }

        /// <summary>After the other hand-ins, before the market.</summary>
        private void TakeAgain(int quest)
        {
            List<Task> rest = _tasks.ToList();
            int at = rest.FindIndex(t => t.Job != Job.Deliver);
            rest.Insert(at < 0 ? rest.Count : at, new Task(Job.Accept, quest));
            _tasks.Clear();
            foreach (Task t in rest) _tasks.Enqueue(t);
        }

        private BehaviourResult NextTask(BotContext c, bool worked = false)
        {
            if (_task != null)
            {
                if (_task.Job == Job.Accept)
                {
                    if (worked) _refused.Remove(_task.Quest);
                    else _refused.Add(_task.Quest);
                    // nothing to buy or to sail for
                    if (QuestsOver(c)) _tasks.Clear();
                }
                // a quest route that finds nothing to buy has done nothing there
                bool idle = worked && _task.Job == Job.Market && QuestsOnly && !_traded;
                if (!worked) _taskFailed = true;
                else if (idle) { }
                else if (_task.Job == Job.Repair || _task.Job == Job.Provisions) _shipServed = true;
                else _orderDone = true;
                if (worked && _task.Job == Job.Market) _toFetch.ExceptWith(CurrentStop.Orders.Where(o => o.Kind == OrderKind.BuyForQuest).Select(o => o.QuestId));
                if (worked && _task.Job == Job.Deliver)
                {
                    // the round just ended here: the rest of this stop belongs to the next one
                    bool newRound = _roundOpen && !Homeward && !QuestWaits(c);
                    if (newRound) CountRound(c);
                    if (QuestsOver(c)) _tasks.Clear();
                    // one that can be repeated is taken again here while a round is left for it
                    else if ((newRound || _route!.Rounds == 0 || RoundsDone + 1 < _route.Rounds) && CurrentStop.Orders.Any(o => o.Kind == OrderKind.AcceptQuest && o.QuestId == _task.Quest)
                        && Completed(c).Contains(_task.Quest) && !Accepted(c).Contains(_task.Quest) && CanTake(c, _task.Quest))
                        TakeAgain(_task.Quest);
                }
            }
            EndErrand();
            if (_tasks.Count == 0)
            {
                _task = null;
                Begin(c, Step.Leave);
                return BehaviourResult.Running;
            }
            _task = _tasks.Dequeue();
            if (_task.Quest != 0) QuestName(c, _task.Quest);   // Describe names it from here on
            AtlasNpc? npc = NpcFor(c, _task);
            if (npc == null)
            {
                Note(c, $"stop {_stop + 1}: no NPC for {Describe(_task)} in port {CurrentStop.Name}");
                return NextTask(c);
            }
            BeginErrand(npc);
            Begin(c, Step.Errand);
            _trade = Trade.Sell;
            return BehaviourResult.Running;
        }

        private AtlasNpc? NpcFor(BotContext c, Task task)
        {
            int port = CurrentStop.Port;
            switch (task.Job)
            {
                case Job.Deliver:
                    return c.Atlas.Quests.TryGetValue(task.Quest, out AtlasQuest? dq) ? NpcById(c, dq.ReturnTo) : null;
                case Job.Accept:
                    return c.Atlas.Quests.TryGetValue(task.Quest, out AtlasQuest? aq) ? NpcById(c, aq.Giver) : null;
                case Job.Market:
                    return NearestNpc(c, n => WorldAtlas.PortOf(n.Scene) == port && n.Shop.TryGetValue(ViewId.TradeGoods, out List<string>? g) && g.Count > 0, allowSea: true);
                case Job.Provisions:
                    return NearestNpc(c, n => WorldAtlas.PortOf(n.Scene) == port && (n.Shop.ContainsKey(ViewId.Provision) || n.Sells(ProvisionItem)), allowSea: true);
                case Job.Repair:
                    return NearestNpc(c, n => WorldAtlas.PortOf(n.Scene) == port && n.Shop.ContainsKey(ViewId.Shipyard), allowSea: true);
            }
            return null;
        }

        private static AtlasNpc? NpcById(BotContext c, int id) => id == 0 ? null : c.Atlas.Npcs.FirstOrDefault(n => n.Id == id);

        private BehaviourResult DoTask(BotContext c)
        {
            Task task = _task!;
            Status = $"Stop {_stop + 1}/{_route!.Stops.Count} {CurrentStop.Name}: {Describe(task)}";
            if (_step == Step.Errand)
            {
                Func<NpcVisit, int> option;
                Func<bool>? ready;
                switch (task.Job)
                {
                    case Job.Deliver:
                        option = v => (int)DialogueAction.Bye;
                        ready = null;
                        break;
                    case Job.Accept:
                        option = v => v.Offers(DialogueAction.Quests) ? (int)DialogueAction.Quests : 0;
                        ready = () => QuestOption(c, task.Quest) > 0 || MoreOption(c) > 0 || c.Time - _stepAt > 20;
                        break;
                    case Job.Repair:
                        // the order itself is a command: choosing the option would ask the player for the price, and the
                        // question stayed open on his screen after the repair
                        option = v => RepairOption(v) > 0 ? JustTalk : 0;
                        ready = null;
                        break;
                    default:
                        option = TradeOption;
                        ready = () => Shopping.AnyShelfOpen(c) && Shopping.Shelves(c).Any();
                        break;
                }
                BehaviourResult r = Errand(c, option, ready);
                if (r == BehaviourResult.Failed)
                {
                    Note(c, $"stop {_stop + 1}: {Describe(task)} failed (cannot reach or talk to {ErrandNpc?.Name})");
                    // the ship does not leave port: the other stops are no nearer, and the rounds would run through without a voyage
                    if (c.See.OnLand && c.See.ShipWrecked) return End(c, WreckReason, false);
                    if (c.See.OnLand && c.Nav.SailRefusals - _sailRefusalsSeen >= 3) return End(c, StuckReason, false);
                    return NextTask(c);
                }
                if (r == BehaviourResult.Done)
                {
                    Begin(c, Step.Work);
                    _trade = Trade.Sell;
                    _acceptOption = 0;
                    _paged = null;
                    _pages = 0;
                    _acceptSent = false;
                }
                return BehaviourResult.Running;
            }
            switch (task.Job)
            {
                case Job.Deliver:
                {
                    // talking to the NPC hands the goods in (the server counts a partial delivery towards the total)
                    if (c.Time - _stepAt < 1.5) return BehaviourResult.Running;
                    string goods = QuestGoods(c, task.Quest) ?? "";
                    bool done = Completed(c).Contains(task.Quest) && !Accepted(c).Contains(task.Quest);
                    Note(c, done ? $"quest {QuestName(c, task.Quest)} completed" : $"quest {QuestName(c, task.Quest)}: delivered, {QuestProgress(c, task.Quest)}/{QuestCount(c, task.Quest)} so far ({c.See.CountOf(goods)} still aboard)");
                    CloseDialogue(c, ErrandNpc!.Id);
                    return NextTask(c, worked: true);
                }
                case Job.Accept:
                {
                    if (_acceptOption == 0)
                    {
                        _acceptOption = QuestOption(c, task.Quest);
                        if (_acceptOption <= 0 && c.World.Dialogue != _paged && MoreOption(c) is > 0 and int more && ++_pages <= 20)
                        {
                            // a long list: look on the next page
                            _paged = c.World.Dialogue;
                            c.Client.ChooseOption(ErrandNpc!.Id, more);
                            _stepAt = c.Time;
                            return BehaviourResult.Running;
                        }
                        if (_acceptOption <= 0 && c.World.Dialogue == _paged && c.Time - _stepAt < 4) return BehaviourResult.Running;
                        if (_acceptOption <= 0)
                        {
                            Note(c, $"quest {QuestName(c, task.Quest)} is not offered now");
                            CloseDialogue(c, ErrandNpc!.Id);
                            return NextTask(c);
                        }
                        c.Client.ChooseOption(ErrandNpc!.Id, _acceptOption);
                        _stepAt = c.Time;
                        return BehaviourResult.Running;
                    }
                    if (!_acceptSent && c.World.Dialogue is { } details && details.ObjectId == ErrandNpc!.Id && QuestDialogue.Accept(details) is > 0 and int accept)
                    {
                        // the task's details page
                        c.Client.ChooseOption(ErrandNpc.Id, accept);
                        _acceptSent = true;
                    }
                    if (Accepted(c).Contains(task.Quest))
                    {
                        Note(c, $"accepted quest {QuestName(c, task.Quest)}");
                        if (Ordered(OrderKind.BuyForQuest).Contains(task.Quest)) _toFetch.Add(task.Quest);
                        CloseDialogue(c, ErrandNpc!.Id);
                        return NextTask(c, worked: true);
                    }
                    if (c.Time - _stepAt > 6)
                    {
                        Note(c, $"quest {QuestName(c, task.Quest)} was not accepted");
                        CloseDialogue(c, ErrandNpc!.Id);
                        return NextTask(c);
                    }
                    return BehaviourResult.Running;
                }
                case Job.Repair:
                    if (c.Time - _stepAt < 0.5) return BehaviourResult.Running;
                    if (_trade == Trade.Sell)
                    {
                        c.Client.Command("RepairShip");
                        _trade = Trade.Done;
                        _stepAt = c.Time;
                        return BehaviourResult.Running;
                    }
                    if (c.Time - _stepAt < 2) return BehaviourResult.Running;
                    Note(c, $"repaired the ship ({Supplies.Percent(c, SupplyKind.Hull)} % hull)");
                    CloseDialogue(c, ErrandNpc!.Id);
                    return NextTask(c, worked: true);
                case Job.Provisions:
                    return Provisions(c);
                default:
                    return Market(c);
            }
        }

        private string Describe(Task t) => t.Job switch
        {
            Job.Deliver => "handing in " + QuestNameOrId(t.Quest),
            Job.Accept => "asking for the quest " + QuestNameOrId(t.Quest),
            Job.Market => _step == Step.Errand ? "going to the market" : "trading at the market",
            Job.Provisions => "buying provisions",
            _ => "repairing the ship",
        };

        private string QuestNameOrId(int id) => _questNames.TryGetValue(id, out string? n) ? n : "quest " + id;
        private readonly Dictionary<int, string> _questNames = new Dictionary<int, string>();

        private string QuestName(BotContext c, int id)
        {
            string name = c.Atlas.Quests.TryGetValue(id, out AtlasQuest? q) && q.Name.Length > 0 ? q.Name : "#" + id;
            _questNames[id] = name;
            return name;
        }

        // ---- market -----------------------------------------------------------------------------------------------------

        private BehaviourResult Market(BotContext c)
        {
            RouteStop s = CurrentStop;
            switch (_trade)
            {
                case Trade.Sell:
                {
                    foreach (RouteOrder o in s.Orders.Where(o => o.Kind == OrderKind.Sell))
                    {
                        int left = o.Amount > 0 ? o.Amount : int.MaxValue;
                        foreach (ItemSlot slot in c.See.Goods.Where(x => x.Name == o.Goods && x.ShowPrice > 0).ToList())
                        {
                            if (left <= 0) break;
                            if (o.PriceLimit > 0 && slot.ShowPrice < o.PriceLimit)
                            {
                                Note(c, $"{o.Goods}: {slot.ShowPrice} here is below the limit {o.PriceLimit}; kept aboard");
                                break;
                            }
                            int n = Math.Min(left, slot.Amount);
                            Shopping.Sell(c, slot, n);
                            Note(c, $"sold {n} x {o.Goods} at {slot.ShowPrice}");
                            left -= n;
                        }
                    }
                    _traded = false;
                    _buys.Clear();
                    // quest goods first (they have a deadline of sorts), then the trade orders
                    _buys.AddRange(s.Orders.Where(o => o.Kind == OrderKind.BuyForQuest));
                    if (!Homeward) _buys.AddRange(s.Orders.Where(o => o.Kind == OrderKind.Buy));
                    _buyIndex = 0;
                    _trade = Trade.NextBuy;
                    _stepAt = c.Time;
                    return BehaviourResult.Running;
                }
                case Trade.NextBuy:
                {
                    if (c.Time - _stepAt < 1.0) return BehaviourResult.Running; // let the sales land (hold space, silver)
                    while (_buyIndex < _buys.Count)
                    {
                        RouteOrder o = _buys[_buyIndex++];
                        string goods = o.Kind == OrderKind.BuyForQuest ? QuestGoods(c, o.QuestId) ?? "" : o.Goods;
                        if (goods.Length == 0 || _failedGoods.Contains(goods)) continue;
                        int want;
                        if (o.Kind == OrderKind.BuyForQuest)
                        {
                            if (!Accepted(c).Contains(o.QuestId)) continue;
                            want = Math.Max(0, QuestCount(c, o.QuestId) - QuestProgress(c, o.QuestId) - c.See.CountOf(goods));
                            if (o.Amount > 0) want = Math.Min(want, o.Amount);
                        }
                        else want = o.Amount > 0 ? Math.Max(0, o.Amount - c.See.CountOf(goods)) : 9999;
                        if (want <= 0) continue;
                        ItemSlot? offer = Shopping.Shelves(c).FirstOrDefault(x => x.View == ViewId.TradeGoods && x.Name == goods) ?? Shopping.Find(c, goods);
                        if (offer == null)
                        {
                            Note(c, $"{goods} is not on sale here");
                            continue;
                        }
                        if (o.Kind == OrderKind.Buy && o.PriceLimit > 0 && offer.Cost > o.PriceLimit)
                        {
                            Note(c, $"{goods} costs {offer.Cost} here, above the limit {o.PriceLimit}");
                            continue;
                        }
                        _buyGoods = goods;
                        _buyWant = want;
                        c.See.BuyOffer = null;
                        c.Client.Command(TextCommands.Select(offer.View, 0, offer.Index));
                        _trade = Trade.Asking;
                        _stepAt = c.Time;
                        return BehaviourResult.Running;
                    }
                    _trade = Trade.Done;
                    CloseDialogue(c, ErrandNpc!.Id);
                    return NextTask(c, worked: true);
                }
                case Trade.Asking:
                {
                    ItemSlot? offer = Shopping.Find(c, _buyGoods);
                    if (offer == null) { _trade = Trade.NextBuy; return BehaviourResult.Running; }
                    var answer = c.See.BuyOffer;
                    bool answered = answer != null && answer.Value.View == offer.View && answer.Value.Index == offer.Index;
                    if (!answered && c.Time - _stepAt < 4) return BehaviourResult.Running;
                    int price = Math.Max(1, offer.Cost);
                    int most = answered ? answer!.Value.Most : 99;
                    int purse = Math.Max(0, c.See.Money - _route!.SilverReserve) / price;
                    int count = Math.Min(Math.Min(_buyWant, most), Math.Min(purse, 99));
                    if (count <= 0)
                    {
                        Note(c, $"cannot buy {_buyGoods}: {(most <= 0 ? "the hold is full" : purse <= 0 ? "silver reserve reached" : "nothing offered")}");
                        _trade = Trade.NextBuy;
                        _stepAt = c.Time - 1;
                        return BehaviourResult.Running;
                    }
                    _cargoBefore = c.See.CountOf(_buyGoods);
                    int asked = Shopping.Buy(c, _buyGoods, count);
                    Note(c, $"buying {asked} x {_buyGoods} at {price}");
                    _buyWant -= asked;
                    _trade = Trade.Buying;
                    _stepAt = c.Time;
                    return BehaviourResult.Running;
                }
                case Trade.Buying:
                {
                    bool landed = c.See.CountOf(_buyGoods) > _cargoBefore;
                    if (!landed && c.Time - _stepAt < 6) return BehaviourResult.Running;
                    if (!landed)
                    {
                        Note(c, $"the purchase of {_buyGoods} did not arrive (hold or purse full)");
                        _failedGoods.Add(_buyGoods);
                    }
                    else _traded = true;
                    // more of the same in another lot (99 per purchase) while the hold and the purse allow
                    if (landed && _buyWant > 0)
                    {
                        _buyIndex--;
                    }
                    _trade = Trade.NextBuy;
                    _stepAt = c.Time - 0.5;
                    return BehaviourResult.Running;
                }
            }
            CloseDialogue(c, ErrandNpc!.Id);
            return NextTask(c, worked: true);
        }

        /// <summary>Meals of the crew in a game day: the server feeds it every 30 s (seanpcs.json SupplyMealSeconds) of a
        /// 24-minute game day (SupplyDaySeconds 1440).</summary>
        public const int MealsPerGameDay = 48;

        /// <summary>Provisions per game day at full sail: the server's SupplyCost a meal (shown in port at full sail: one per
        /// 10 sailors), else estimated from the crew, times the meals of a day.</summary>
        private static int ProvisionsPerDay(BotContext c)
        {
            int cost = c.Self.Int("SupplyCost", 0);
            return MealsPerGameDay * (cost > 0 ? cost : Math.Max(1, (c.Self.Int("NumSailor") + 9) / 10));
        }

        private int ProvisionsNeeded(BotContext c) => Math.Max(0, ProvisionDays * ProvisionsPerDay(c) - c.See.CountOf(ProvisionItem));

        private BehaviourResult Provisions(BotContext c)
        {
            if (_trade == Trade.Sell)
            {
                int need = ProvisionsNeeded(c);
                if (need > 0 && Shopping.Find(c, ProvisionItem) != null)
                {
                    // a shop sells at most 99 at a time
                    int asked = 0;
                    for (int left = need; left > 0; left -= 99) asked += Shopping.Buy(c, ProvisionItem, Math.Min(left, 99));
                    Note(c, $"bought {asked} provisions ({ProvisionDays} days for the crew)");
                }
                else if (need > 0)
                {
                    Note(c, "no provisions on sale here");
                    _taskFailed = true;
                }
                _trade = Trade.Done;
                _stepAt = c.Time;
                return BehaviourResult.Running;
            }
            if (c.Time - _stepAt < 1.5) return BehaviourResult.Running;
            CloseDialogue(c, ErrandNpc!.Id);
            return NextTask(c, worked: true);
        }

        private void NotePrices(BotContext c)
        {
            if (c.World.View(ViewId.TradeGoods) == null) return;
            int port = WorldAtlas.PortOf(c.See.SceneId);
            foreach (ItemSlot slot in c.See.Items(ViewId.TradeGoods)) if (slot.Cost > 0) _prices.NoteBuy(port, slot.Name, slot.Cost);
            foreach (ItemSlot slot in c.See.Goods) if (slot.ShowPrice > 0) _prices.NoteSell(port, slot.Name, slot.ShowPrice);
        }

        // ---- quests -----------------------------------------------------------------------------------------------------

        private static HashSet<int> Ids(BotContext c, string table)
            => new HashSet<int>(c.World.Table(table)?.Rows.Where(row => row.Length > 0).Select(row => Convert.ToInt32(row[0], CultureInfo.InvariantCulture)) ?? Enumerable.Empty<int>());

        public static HashSet<int> Accepted(BotContext c) => Ids(c, "Task_Accepted");

        public static HashSet<int> Completed(BotContext c) => Ids(c, "Task_Completed");

        /// <summary>The journal's progress of a quest (Task_Record amount column): for carrying quests, what was delivered.</summary>
        public static int QuestProgress(BotContext c, int id)
        {
            ClientTable? table = c.World.Table("Task_Record");
            if (table == null) return 0;
            foreach (object?[] row in table.Rows)
                if (row.Length > 5 && Convert.ToInt32(row[0], CultureInfo.InvariantCulture) == id) return Convert.ToInt32(row[5], CultureInfo.InvariantCulture);
            return 0;
        }

        public static int QuestCount(BotContext c, int id) => c.Atlas.Quests.TryGetValue(id, out AtlasQuest? q) ? Math.Max(1, q.Count) : 0;

        public static string? QuestGoods(BotContext c, int id) => c.Atlas.Quests.TryGetValue(id, out AtlasQuest? q) && q.Item.Length > 0 ? q.Item : null;

        private int QuestOption(BotContext c, int id)
        {
            NpcDialogueMessage? dialogue = c.World.Dialogue;
            if (dialogue == null || ErrandNpc == null || dialogue.ObjectId != ErrandNpc.Id || !c.Atlas.Quests.TryGetValue(id, out AtlasQuest? q)) return 0;
            // by the server's number for it: the titles come in the player's language. Only when this page of the list shows it
            // (the marks can be a moment older than the dialogue); an older server sends no number.
            int number = QuestMarks.From(c.Client)?.FirstOrDefault(m => m.State == QuestMarks.Available && m.Quest == id && m.Npc == dialogue.ObjectId)?.Option ?? 0;
            if (number > 0) return QuestDialogue.Offers(dialogue, number) ? number : 0;
            return QuestDialogue.Task(dialogue, text => QuestDialogue.IsTitle(text, q.Name) || (q.Name.Length == 0 && text == "Task " + id));
        }

        private int MoreOption(BotContext c)
            => c.World.Dialogue is { } dialogue && ErrandNpc != null && dialogue.ObjectId == ErrandNpc.Id ? QuestDialogue.More(dialogue) : 0;

        public override void Stop(BotContext c)
        {
            if (_fighting) _battle.Stop(c);
            _fighting = false;
            base.Stop(c);
            // resume at the same stop with a fresh plan
            if (_step != Step.Leave) _step = Step.Arrive;
        }
    }
}
