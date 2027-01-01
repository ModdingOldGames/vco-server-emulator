using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Autopilot
{
    /// <summary>
    /// Resource harvesting loop (OpenVCO feature): walks to the chosen district (or sails out to the offshore scene of a
    /// fishing ground) and works it ("Gather" at the gathering pace), and when the bag is nearly full goes (sailing back,
    /// landing and walking for a fishing ground) to the nearest warehouse keeper / banker of that place,
    /// stores what the node yields (own warehouse or the account's shared storage), takes a spare tool from the storage
    /// when the bag has none (the server wears tools out), else buys one, then walks back and works on until stopped. The
    /// tool is worn in the weapon hand while working (Gear.WearTool).
    /// Waits for SP between attempts. Ends with a reason when the skill is missing, no tool can be had, the storage is full
    /// or the way cannot be found.
    /// </summary>
    public sealed class HarvestBehaviour : ErrandBehaviour, IResumable
    {
        private enum Stage { ToNode, Work, Rest, ToStore, Store, ToShop, Buy }

        private readonly HarvestSettings _s;
        private Stage _stage;
        private AtlasNode? _node;
        private double _next, _stageAt, _startedAt, _storeOpenedAt;
        private int _bagBefore, _stored0, _attempts;
        private bool _wantTool;

        public HarvestBehaviour(HarvestSettings settings) => _s = settings;

        public string Status { get; private set; } = "";
        public string EndReason { get; private set; } = "";
        public int Gathered { get; private set; }
        public int Stored { get; private set; }
        public AtlasNode? Node => _node;

        public override double Score(BotContext c) => 1;

        public override void Start(BotContext c)
        {
            EndReason = "";
            Gathered = Stored = 0;
            _attempts = 0;
            _startedAt = c.Time;
            _node = c.Atlas.Nodes.FirstOrDefault(n => n.Id == _s.Node);
            EndErrand();
            Set(c, Stage.ToNode, _node == null ? "" : "Walking to the " + Label(c, _node));
        }

        /// <summary>Back from a pause: the counts and the time limit (less the pause) stay; the work starts over from the
        /// walk to the resource, which stores a full bag or fetches a tool first when needed.</summary>
        public void Resume(BotContext c, double pausedSeconds)
        {
            _startedAt += pausedSeconds;
            EndErrand();
            _storeOpenedAt = 0;
            _next = 0;
            Set(c, Stage.ToNode, _node == null ? "" : "Walking back to the " + Label(c, _node));
        }

        private static string Label(BotContext c, AtlasNode node) => node.Name + " (" + c.Atlas.NameOf(node.Scene) + ")";

        /// <summary>The gathering skill's name for messages.</summary>
        public static string SkillLabel(string skill) => skill switch
        {
            "SKILL_MINING" => "Mining",
            "SKILL_LUMBER" => "Timber felling",
            "SKILL_PLANTING" or "SKILL_FARMING" => "Planting",
            "SKILL_HALIEUTICS" => "Fishing",
            "SKILL_HUNTING" => "Hunting",
            _ => skill.StartsWith("SKILL_", StringComparison.Ordinal) ? skill.Substring(6).ToLowerInvariant() : skill,
        };

        private void Set(BotContext c, Stage stage, string status)
        {
            if (_stage != stage) _stageAt = c.Time;
            _stage = stage;
            if (status.Length > 0) Status = status;
        }

        private BehaviourResult End(BotContext c, string why, bool done = false)
        {
            EndReason = why;
            Status = why;
            c.Log("harvest: " + why);
            if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
            EndErrand();
            c.Nav.Stop();
            return done ? BehaviourResult.Done : BehaviourResult.Failed;
        }

        /// <summary>A fishing ground: it covers its whole offshore scene (reach 100,000), worked from the ship.</summary>
        private static bool SeaNode(BotContext c, AtlasNode node) => node.Reach >= 1000f || WorldAtlas.IsSeaKind(c.Atlas.KindOf(node.Scene));

        /// <summary>At the node: in its scene (anywhere, at sea) or within its reach on land.</summary>
        private static bool AtNode(BotContext c, AtlasNode node, float within)
            => c.See.SceneId == node.Scene && (SeaNode(c, node) ? c.See.AtSea : c.See.DistanceTo(node.X, node.Z) <= within);

        /// <summary>A tool for the node that is not worn out, worn or carried (Gear.HasTool).</summary>
        private bool HasTool(BotContext c, AtlasNode node) => Gear.HasTool(c, node.Tools);

        /// <summary>An article this work yields to store or sell: the node's yields; at an agricultural district every crop
        /// (seeds stay in the bag for the next sowing).</summary>
        private bool IsHarvest(string item) => _node != null && (_node.Yields.Any(y => y.Item == item) || _node.Skill == "SKILL_PLANTING" && Crops070.IsCrop(item));

        /// <summary>The harvest carried: in the bag, and the catch in the ship's hold (its Article page; fish already in the bag of an
        /// older save count too).</summary>
        private IEnumerable<ItemSlot> HarvestStacks(BotContext c) => c.See.BagAndMaterials.Concat(c.See.ShipArticle).Where(slot => IsHarvest(slot.Name));

        private int HarvestInBag(BotContext c) => HarvestStacks(c).Sum(slot => slot.Amount);

        /// <summary>Time to store: the bag is nearly full, the harvest carried reached StoreAt, or the load nears the run limit
        /// (the server makes a character past 90 % of its load walk, so the way to the warehouse would crawl).</summary>
        private bool Full(BotContext c, int harvest)
            => c.See.ArticleFree <= _s.FreeSlots || _s.StoreAt > 0 && harvest >= _s.StoreAt
               || harvest > 0 && _s.LoadPercent > 0 && UnloadBehaviour.Share(c) * 100f >= _s.LoadPercent
               // a fishing ground: the catch fills the ship's hold, by load or by the slots of its Article page
               || harvest > 0 && _node != null && SeaNode(c, _node)
                  && (c.See.ShipArticleFree <= 0 || c.See.HoldShare * 100f >= (_s.LoadPercent > 0 ? _s.LoadPercent : 95));

        private double _waterAt = double.NegativeInfinity;

        /// <summary>A bot fishes in a water of its own, 15 to 45 m from where the ships come in: they lay one inside another there. True
        /// while it sails there, 40 s at most.</summary>
        private bool ToOwnWater(BotContext c)
        {
            if (_waterAt < c.See.SceneEnteredAt || double.IsNegativeInfinity(_waterAt))
            {
                _waterAt = Math.Max(c.Time, c.See.SceneEnteredAt);
                (float x, float z) = c.See.Position;
                double angle = c.Random.NextDouble() * Math.PI * 2, way = 15 + 30 * c.Random.NextDouble();
                (float tx, float tz) = Navigator.OutsideExits(c.Atlas, c.See.SceneId, x + (float)(Math.Cos(angle) * way), z + (float)(Math.Sin(angle) * way));
                if (c.Nav.Grid?.NearestWalkable(tx, tz, 8) is not { } open) return false;
                c.Nav.Stop();
                c.Nav.GoTo(open.X, open.Z, 3f);
            }
            return c.Time - _waterAt < 40 && c.Nav.Update() == NavStatus.Moving;
        }

        private bool StorageOpen(BotContext c) => c.World.View(ViewId.Warehouse) != null;

        public override BehaviourResult Tick(BotContext c)
        {
            if (_node == null) return End(c, "Choose a resource to harvest first");
            AtlasNode node = _node;
            if (c.See.SkillLevel(node.Skill) <= 0) return End(c, "You need the " + SkillLabel(node.Skill) + " skill (a Skill Tutor teaches it)");
            if (_s.StopAfterMinutes > 0 && c.Time - _startedAt >= _s.StopAfterMinutes * 60) return End(c, $"Done: {_s.StopAfterMinutes} minutes, {Gathered} gathered", done: true);
            if (!c.See.AtSea && c.See.OnLand && c.See.Hp <= 0) return End(c, "Knocked out");
            int harvest = HarvestInBag(c);
            switch (_stage)
            {
                case Stage.ToNode:
                {
                    if (Full(c, harvest) && harvest > 0) { BeginStore(c); return BehaviourResult.Running; }
                    if (!HasTool(c, node)) { _wantTool = true; BeginStore(c); return BehaviourResult.Running; }
                    if (AtNode(c, node, Math.Min(node.Reach * 0.7f, 12f)) && (SeaNode(c, node) || !c.See.IsMoving))
                    {
                        if (c.KeepsApart && SeaNode(c, node) && ToOwnWater(c)) return BehaviourResult.Running;
                        c.Nav.Stop();
                        _bagBefore = harvest;
                        Set(c, Stage.Work, "Harvesting at the " + Label(c, node));
                        return BehaviourResult.Running;
                    }
                    // a fishing ground: sail out to its offshore scene (any water there will do); a district: walk to its middle
                    if (SeaNode(c, node)) c.Nav.TravelTo(node.Scene);
                    else c.Nav.TravelTo(node.Scene, node.X, node.Z);
                    c.Nav.Update();
                    if (c.Nav.TravelStatus == NavStatus.Failed) return End(c, "Cannot find the way to the " + Label(c, node) + (c.Nav.LastFailure.Length > 0 ? ": " + c.Nav.LastFailure : ""));
                    return BehaviourResult.Running;
                }

                case Stage.Work:
                {
                    if (harvest > _bagBefore) Gathered += harvest - _bagBefore;
                    _bagBefore = harvest;
                    if (Full(c, harvest)) { BeginStore(c); return BehaviourResult.Running; }
                    // a harvested plant's crops and seeds wait in the Pick Up window (spoils view 25): take them
                    var ready = c.See.Items(FarmBehaviour.SpoilsView).Where(c.See.CanStackHarvest).ToList();
                    if (ready.Count > 0)
                    {
                        if (c.Time >= _next)
                        {
                            foreach (var drop in ready) c.Client.ClickItem(drop.View, drop.Index);
                            _next = c.Time + 1.5;
                        }
                        return BehaviourResult.Running;
                    }
                    if (!HasTool(c, node)) { c.Log("harvest: the tool wore out"); _wantTool = true; BeginStore(c); return BehaviourResult.Running; }
                    if (!AtNode(c, node, node.Reach)) { Set(c, Stage.ToNode, "Walking back to the " + Label(c, node)); return BehaviourResult.Running; }
                    if (c.Time < _next) return BehaviourResult.Running;
                    int sp = c.See.Self.Int("SP", 100);
                    if (sp < 2) { Set(c, Stage.Rest, "Resting (SP)"); return BehaviourResult.Running; }
                    if (SeaNode(c, node) && c.See.IsMoving) c.Client.Stop();   // fish from a ship lying still
                    // the tool has to be in the weapon hand (it swaps the weapon out; Fighting takes the weapon back);
                    // a fishing net works from the bag (the server's WornTools)
                    if (!SeaNode(c, node) && !Gear.WearTool(c, node.Tools)) { Status = "Taking the tool in hand"; return BehaviourResult.Running; }
                    if (SeaNode(c, node)) c.Client.Command("Gather");
                    else GatherSpots.Work(c, node);
                    _attempts++;
                    _next = c.Time + 2.8;
                    Status = $"Harvesting at the {Label(c, node)}: {Gathered} gathered, {Stored} stored";
                    return BehaviourResult.Running;
                }

                case Stage.Rest:
                {
                    int sp = c.See.Self.Int("SP"), spMax = Math.Max(1, c.See.Self.Int("MaxSP", 1));
                    if (sp * 100 >= spMax * 60 || c.Time - _stageAt > 120) Set(c, Stage.Work, "Harvesting at the " + Label(c, node));
                    return BehaviourResult.Running;
                }

                case Stage.ToStore:
                case Stage.Store:
                    return Store(c, node);

                case Stage.ToShop:
                case Stage.Buy:
                    return BuyTool(c, node);
            }
            return BehaviourResult.Running;
        }

        // ---- storing and spare tools ----------------------------------------------------------------------------------

        private void BeginStore(BotContext c)
        {
            AtlasNode node = _node!;
            int port = WorldAtlas.PortOf(node.Scene);
            AtlasNpc? keeper = NearestNpc(c, npc => WorldAtlas.PortOf(npc.Scene) == port && (npc.Options.Contains("Warehouse") || _s.SharedStorage && npc.Options.Contains("Bank")))
                ?? NearestNpc(c, npc => npc.Options.Contains("Warehouse") || _s.SharedStorage && npc.Options.Contains("Bank"));
            if (keeper == null) { EndReason = "No warehouse keeper"; Status = EndReason; _stage = Stage.ToStore; return; }
            BeginErrand(keeper);
            _storeOpenedAt = 0;
            _stored0 = HarvestInBag(c);
            Set(c, Stage.ToStore, (_wantTool ? "Fetching a tool from " : "Storing the harvest at ") + (_s.SharedStorage ? "the shared storage" : "the warehouse"));
        }

        private BehaviourResult Store(BotContext c, AtlasNode node)
        {
            if (ErrandNpc == null) return End(c, EndReason.Length > 0 ? EndReason : "No warehouse keeper");
            if (_stage == Stage.ToStore)
            {
                int option = _s.SharedStorage ? (int)DialogueAction.SharedStorage : (int)DialogueAction.Warehouse;
                BehaviourResult r = Errand(c, visit => option, () => StorageOpen(c));
                if (r == BehaviourResult.Failed) return End(c, "Cannot reach the " + ErrandNpc.Name);
                if (r == BehaviourResult.Done) { Set(c, Stage.Store, ""); _storeOpenedAt = c.Time; _next = 0; }
                return BehaviourResult.Running;
            }
            // the box is open: hand in the harvest one stack at a time, then take a tool if needed
            if (!StorageOpen(c)) { Set(c, Stage.ToStore, ""); _storeOpenedAt = 0; return BehaviourResult.Running; }
            if (c.Time < _next) return BehaviourResult.Running;
            _next = c.Time + 0.4;
            var stack = HarvestStacks(c).FirstOrDefault();
            if (stack != null)
            {
                if (c.Time - _storeOpenedAt > 30) return End(c, (_s.SharedStorage ? "The shared storage" : "The warehouse") + " is full");
                c.Client.Command(TextCommands.Select(stack.View, 0, stack.Index));
                return BehaviourResult.Running;
            }
            Stored += _stored0;
            _stored0 = 0;
            if (!HasTool(c, node))
            {
                var spare = c.See.Items(ViewId.Warehouse).FirstOrDefault(slot => node.Tools.Contains(slot.Name));
                if (spare != null && c.Time - _storeOpenedAt < 20)
                {
                    c.Client.Command("TakeUp " + ViewId.Warehouse.ToString(CultureInfo.InvariantCulture) + " " + spare.Index.ToString(CultureInfo.InvariantCulture) + " 1");
                    _next = c.Time + 1.2;
                    return BehaviourResult.Running;
                }
                CloseDialogue(c, ErrandNpc.Id);
                EndErrand();
                if (!_s.BuyTools) return End(c, "No tool for the " + Label(c, node) + " in the bag or the storage");
                Set(c, Stage.ToShop, "Buying a tool");
                return BehaviourResult.Running;
            }
            _wantTool = false;
            CloseDialogue(c, ErrandNpc.Id);
            EndErrand();
            Set(c, Stage.ToNode, $"Walking back to the {Label(c, node)} ({Stored} stored)");
            return BehaviourResult.Running;
        }

        private BehaviourResult BuyTool(BotContext c, AtlasNode node)
        {
            if (HasTool(c, node))
            {
                if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
                EndErrand();
                _wantTool = false;
                Set(c, Stage.ToNode, "Walking back to the " + Label(c, node));
                return BehaviourResult.Running;
            }
            if (_stage == Stage.ToShop)
            {
                if (ErrandNpc == null)
                {
                    // a shop that lists the tool, or (fishing nets) the shipyard's item tab
                    AtlasNpc? shop = ToolShops.Find(c, node.Tools);
                    if (shop == null) return End(c, "No shop sells a tool for the " + Label(c, node));
                    BeginErrand(shop);
                }
                AtlasNpc seller = ErrandNpc!;
                BehaviourResult r = Errand(c, visit => ToolShops.Option(seller, visit, node.Tools), () => node.Tools.Any(tool => Shopping.Find(c, tool) != null));
                if (r == BehaviourResult.Failed) return End(c, "Cannot reach a tool shop");
                if (r == BehaviourResult.Done)
                {
                    string tool = node.Tools.First(t => Shopping.Find(c, t) != null);
                    if (Shopping.Buy(c, tool, 1) == 0) return End(c, "Cannot afford a tool for the " + Label(c, node));
                    Set(c, Stage.Buy, "Buying a tool");
                }
                return BehaviourResult.Running;
            }
            return c.Time - _stageAt > 5 ? End(c, "Could not buy a tool") : BehaviourResult.Running;
        }

        public override void Stop(BotContext c)
        {
            if (ErrandNpc != null && StorageOpen(c)) CloseDialogue(c, ErrandNpc.Id);
            base.Stop(c);
        }
    }
}
