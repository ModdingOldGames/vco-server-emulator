using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// Base for errands at a known NPC: travel to its scene (atlas route), walk up, open the dialogue, pick an option, then
    /// let the subclass work the open window. Subclasses drive <see cref="Errand"/> from Tick.
    /// </summary>
    public abstract class ErrandBehaviour : Behaviour
    {
        private NpcVisit? _visit;
        private double _optionAt, _missingAt, _shownAt;

        protected AtlasNpc? ErrandNpc { get; private set; }

        protected void BeginErrand(AtlasNpc npc)
        {
            ErrandNpc = npc;
            _visit = null;
            _optionAt = 0;
            _missingAt = _shownAt = 0;
        }

        protected void EndErrand()
        {
            ErrandNpc = null;
            _visit = null;
        }

        /// <summary>
        /// A lesson asked for at <paramref name="askedAt"/> (game time) has had its answer: the tutor's reply (a refusal, or the
        /// skill table followed by "You learn ...") came, or half a minute passed without one. The caller checks the skill first.
        /// (A flat 4 s was one real second on the 4x test clock: on a loaded machine the skill table came later, the bot took
        /// a lesson it had paid for as refused and never tried the craft again, BotShipMaterialsTests' "could not learn".)
        /// </summary>
        protected static bool LessonAnswered(BotContext c, double askedAt)
            => c.Time - askedAt >= 4 && c.See.LastSystemTextAt >= askedAt || c.Time - askedAt > 30;

        /// <summary>
        /// Advances the errand. Returns Done once the option was chosen and <paramref name="ready"/> holds (or 1.5 s passed
        /// when ready is null), Failed when the NPC cannot be reached, Running otherwise.
        /// </summary>
        protected BehaviourResult Errand(BotContext c, Func<NpcVisit, int> option, Func<bool>? ready = null)
        {
            AtlasNpc npc = ErrandNpc ?? throw new InvalidOperationException("no errand");
            if (c.See.SceneId != npc.Scene)
            {
                _missingAt = _shownAt = 0;
                c.Nav.TravelTo(npc.Scene, npc.X, npc.Z);
                c.Nav.Update();
                if (c.Nav.TravelStatus == NavStatus.Failed) return BehaviourResult.Failed;
                return BehaviourResult.Running;
            }
            if (c.World.Find(npc.Id) == null)
            {
                // Not in sight yet (or the scene just loaded): walk to where it stands. Nobody there after ten seconds at the place: he
                // is out of season or hidden, and waiting for him never ended (a route to Kratos of Athens, who gives a festival's task).
                // The seconds count only while he stands at the place and the scene shows its other people; people of a scene stand still.
                // A scene that shows nobody at all is still loading, or has no one else: a minute then.
                if (c.See.DistanceTo(npc.X, npc.Z) > 8f) _missingAt = 0;
                else if (_missingAt <= 0) _missingAt = c.Time;
                else if (c.See.Npcs.Any())
                {
                    if (_shownAt <= 0) _shownAt = c.Time;
                    if (c.Time - Math.Max(_missingAt, _shownAt) > 10) return BehaviourResult.Failed;
                }
                else if (c.Time - _missingAt > 60) return BehaviourResult.Failed;
                else _shownAt = 0;
                c.Nav.TravelTo(npc.Scene, npc.X, npc.Z);
                c.Nav.Update();
                return c.Nav.TravelStatus == NavStatus.Failed ? BehaviourResult.Failed : BehaviourResult.Running;
            }
            if (_visit == null) _visit = new NpcVisit(npc.Id);
            if (_optionAt <= 0)
            {
                BehaviourResult visit = _visit.Tick(c);
                if (visit != BehaviourResult.Done) return visit;
                int number = option(_visit);
                if (number <= 0) return _visit.ToMenu(c) ? BehaviourResult.Running : BehaviourResult.Failed;
                if (number != JustTalk) _visit.Choose(c, number);
                _optionAt = c.Time;
                return BehaviourResult.Running;
            }
            if (ready != null ? ready() : c.Time - _optionAt > 1.5) return BehaviourResult.Done;
            return c.Time - _optionAt > 8 ? BehaviourResult.Failed : BehaviourResult.Running;
        }

        /// <summary>For an errand that needs the NPC's page but none of its options.</summary>
        protected const int JustTalk = int.MaxValue;

        protected static int TradeOption(NpcVisit visit) => visit.Offers(DialogueAction.Trade) ? (int)DialogueAction.Trade
            : visit.Offers((DialogueAction)ToolShops.YardShopOption) ? ToolShops.YardShopOption : visit.OptionContaining("buy");

        protected static void CloseDialogue(BotContext c, int npcId) => c.Client.ChooseOption(npcId, DialogueAction.Bye);

        public override void Stop(BotContext c)
        {
            if (ErrandNpc != null && Shopping.AnyShelfOpen(c)) CloseDialogue(c, ErrandNpc.Id);
            EndErrand();
            c.Nav.Stop();
        }

        /// <summary>
        /// Who mends the ship of a captain ashore: the nearest shipyard of the port he is in, and where a port has none its
        /// Docker, who offers a wreck's repair himself (ClientSession.Dialogue "Repair wreck before sailing"). Both patch the hull
        /// for whatever silver he has when he cannot pay (EmergencyRepair), as for any player.
        /// </summary>
        protected static AtlasNpc? ShipRepairer(BotContext c)
        {
            int port = WorldAtlas.PortOf(c.See.SceneId);
            return NearestNpc(c, npc => ToolShops.IsYard(npc) && WorldAtlas.PortOf(npc.Scene) == port)
                ?? (c.See.ShipWrecked ? NearestNpc(c, npc => npc.Options.Contains("Sail") && WorldAtlas.PortOf(npc.Scene) == port) : null)
                ?? NearestNpc(c, ToolShops.IsYard);
        }

        /// <summary>The repair of the yard's menu, or the Docker's for a wreck: one number for both (the server's ShipyardOption.Repair).</summary>
        protected static int RepairOption(NpcVisit visit) => visit.Offers((DialogueAction)RepairHullOption) ? RepairHullOption : 0;
        private const int RepairHullOption = 121;

        /// <summary>Nearest (fewest links, on foot) atlas NPC of this port that matches.</summary>
        protected static AtlasNpc? NearestNpc(BotContext c, Func<AtlasNpc, bool> match, bool allowSea = false)
        {
            int scene = c.See.SceneId;
            return c.Atlas.Npcs.Where(match)
                .Select(npc => (npc, route: c.Atlas.Route(scene, npc.Scene, allowSea)))
                .Where(x => x.route != null)
                .OrderBy(x => x.route!.Count)
                .ThenBy(x => x.npc.Scene == scene ? c.See.DistanceTo(x.npc.X, x.npc.Z) : 0)
                .Select(x => x.npc).FirstOrDefault();
        }
    }

    /// <summary>
    /// Buys trade goods from this port's trader, sails to the nearest other port whose trader does not stock them, sells
    /// them there. Uses the server's trade-goods shelves (view 21), cargo (view 8) and sailing (docker, sea links, landing).
    /// </summary>
    public sealed class TradeBehaviour : ErrandBehaviour
    {
        private enum Stage { Plan, ToBuyer, Asking, Buying, ToSeller, Selling }

        private Stage _stage;
        private AtlasNpc? _buyer, _seller;
        private string _goods = "";
        private double _stageAt;
        private int _cargoBefore;
        private int _sailOffsBefore;
        private int _homePort;

        public int MinimumMoney { get; set; } = 150;

        /// <summary>Last plan, for logs and tests: "goods from scene to scene".</summary>
        public string Plan { get; private set; } = "";

        public override double Score(BotContext c)
        {
            if (_stage == Stage.ToSeller || _stage == Stage.Selling) return 0.85;
            if (c.See.Cargo.Any(slot => slot.Amount > 0) && c.See.OnLand) return 0.7;
            return c.See.Money >= MinimumMoney && c.See.OnLand ? 0.55 : 0;
        }

        public override void Start(BotContext c)
        {
            if (_stage == Stage.ToSeller || _stage == Stage.Selling)
            {
                if (_seller != null) BeginErrand(_seller);
                return;
            }
            _stage = Stage.Plan;
        }

        private bool MakePlan(BotContext c)
        {
            WorldAtlas atlas = c.Atlas;
            int port = WorldAtlas.PortOf(c.See.SceneId);
            _homePort = port;
            _buyer = NearestNpc(c, npc => WorldAtlas.PortOf(npc.Scene) == port && npc.Shop.TryGetValue(ViewId.TradeGoods, out List<string>? s) && s.Count > 0);
            if (_buyer == null) return false;
            List<string> stock = _buyer.Shop[ViewId.TradeGoods];
            AtlasLink? home = atlas.OceanEntryTo(port);
            var candidates = atlas.Shops(ViewId.TradeGoods)
                .Where(npc => WorldAtlas.PortOf(npc.Scene) != port && atlas.KindOf(npc.Scene) != SceneKind.Unknown)
                .Select(npc => (npc, entry: atlas.OceanEntryTo(WorldAtlas.PortOf(npc.Scene))))
                .Where(x => x.entry != null && home != null && x.entry.Scene == home.Scene)
                .OrderBy(x => Distance(x.entry!.X, x.entry.Z, home!.X, home.Z))
                .Take(6)
                .Where(x => atlas.Route(_buyer.Scene, x.npc.Scene) != null)
                .Select(x => x.npc)
                .ToList();
            _seller = candidates.FirstOrDefault(npc => stock.Any(item => !npc.Shop[ViewId.TradeGoods].Contains(item))) ?? candidates.FirstOrDefault();
            if (_seller == null) return false;
            List<string> wanted = stock.Where(item => !_seller.Shop[ViewId.TradeGoods].Contains(item)).ToList();
            if (wanted.Count == 0) wanted = stock;
            _goods = wanted[c.Random.Next(wanted.Count)];
            Plan = $"{_goods} from {atlas.NameOf(_buyer.Scene)} to {atlas.NameOf(_seller.Scene)}";
            c.Log("trade plan: " + Plan);
            return true;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            switch (_stage)
            {
                case Stage.Plan:
                    if (!MakePlan(c)) return BehaviourResult.Failed;
                    // Goods already aboard (an interrupted run): go and sell them.
                    if (c.See.Cargo.Any(slot => slot.Amount > 0))
                    {
                        _stage = Stage.ToSeller;
                        _sailOffsBefore = c.Nav.SailOffs;
                        BeginErrand(_seller!);
                        return BehaviourResult.Running;
                    }
                    _stage = Stage.ToBuyer;
                    BeginErrand(_buyer!);
                    return BehaviourResult.Running;

                case Stage.ToBuyer:
                {
                    BehaviourResult result = Errand(c, TradeOption, () => Shopping.Find(c, _goods) != null || c.World.View(ViewId.TradeGoods)?.Items.Count > 0);
                    if (result == BehaviourResult.Failed) return result;
                    if (result == BehaviourResult.Done)
                    {
                        ItemSlot? offer = ChooseGoods(c);
                        if (offer == null)
                        {
                            c.Log("nothing on this shelf that my trading skill allows");
                            _stage = Stage.Plan;
                            return BehaviourResult.Failed;
                        }
                        if (offer.Name != _goods) Plan = $"{offer.Name} from {c.Atlas.NameOf(_buyer!.Scene)} to {c.Atlas.NameOf(_seller!.Scene)}";
                        _goods = offer.Name;
                        // Click the goods like a player: the shop answers how many fit the hold and the purse (BuyInfo).
                        c.See.BuyOffer = null;
                        c.Client.Command(TextCommands.Select(offer.View, 0, offer.Index));
                        _stage = Stage.Asking;
                        _stageAt = c.Time;
                    }
                    return BehaviourResult.Running;
                }

                case Stage.Asking:
                {
                    ItemSlot? offer = Shopping.Find(c, _goods);
                    if (offer == null) return BehaviourResult.Failed;
                    var answer = c.See.BuyOffer;
                    bool answered = answer != null && answer.Value.View == offer.View && answer.Value.Index == offer.Index;
                    if (!answered && c.Time - _stageAt < 4) return BehaviourResult.Running;
                    int price = Math.Max(1, offer.Cost);
                    int most = answered ? answer!.Value.Most : 30;
                    int count = Math.Min(Math.Min(30, most), (int)(c.See.Money * 0.7) / price);
                    if (count <= 0)
                    {
                        c.Log($"cannot buy {_goods} at {price} (shop allows {most})");
                        _stage = Stage.Plan;
                        return BehaviourResult.Failed;
                    }
                    _cargoBefore = c.See.CountOf(_goods);
                    int asked = Shopping.Buy(c, _goods, count);
                    c.Log($"buying {asked} x {_goods} at {price}");
                    _stage = Stage.Buying;
                    _stageAt = c.Time;
                    return BehaviourResult.Running;
                }

                case Stage.Buying:
                    if (c.See.CountOf(_goods) > _cargoBefore)
                    {
                        c.Log($"bought {c.See.CountOf(_goods) - _cargoBefore} x {_goods}; sailing to sell");
                        CloseDialogue(c, _buyer!.Id);
                        _stage = Stage.ToSeller;
                        _sailOffsBefore = c.Nav.SailOffs;
                        BeginErrand(_seller!);
                        return BehaviourResult.Running;
                    }
                    if (c.Time - _stageAt > 8)
                    {
                        c.Log($"the purchase of {_goods} did not arrive");
                        _stage = Stage.Plan;
                        return BehaviourResult.Failed;
                    }
                    return BehaviourResult.Running;

                case Stage.ToSeller:
                {
                    BehaviourResult result = Errand(c, TradeOption, () => c.World.View(ViewId.TradeGoods) != null && c.See.Goods.Any(slot => slot.ShowPrice > 0));
                    if (c.Nav.SailOffs > _sailOffsBefore)
                    {
                        c.Stats.Voyages += c.Nav.SailOffs - _sailOffsBefore;
                        _sailOffsBefore = c.Nav.SailOffs;
                    }
                    if (result == BehaviourResult.Failed)
                    {
                        _stage = Stage.Plan;
                        return result;
                    }
                    if (result == BehaviourResult.Done)
                    {
                        if (WorldAtlas.PortOf(c.See.SceneId) != _homePort) c.Stats.PortsVisited++;
                        foreach (ItemSlot slot in c.See.Goods.Where(slot => slot.ShowPrice > 0).ToList())
                        {
                            c.Log($"selling {slot.Amount} x {slot.Name} at {slot.ShowPrice} (bought at {slot.Cost})");
                            Shopping.Sell(c, slot);
                        }
                        _stage = Stage.Selling;
                        _stageAt = c.Time;
                    }
                    return BehaviourResult.Running;
                }

                case Stage.Selling:
                    if (!c.See.Goods.Any(slot => slot.ShowPrice > 0))
                    {
                        c.Stats.TradeLoops++;
                        c.Stats.Note($"trade loop {c.Stats.TradeLoops}: {Plan}, money {c.See.Money}");
                        c.Log($"trade loop done: {Plan}; money now {c.See.Money}");
                        CloseDialogue(c, _seller!.Id);
                        _stage = Stage.Plan;
                        EndErrand();
                        return BehaviourResult.Done;
                    }
                    if (c.Time - _stageAt > 8)
                    {
                        _stage = Stage.Plan;
                        return BehaviourResult.Failed;
                    }
                    return BehaviourResult.Running;
            }
            return BehaviourResult.Failed;
        }

        /// <summary>
        /// Goods the bot may buy (a 0 GoodsInfo mark, or else an item level above 1, needs trading skill the bot lacks), preferring the planned ones, then those the seller's
        /// port does not stock (they fetch the best price there).
        /// </summary>
        private ItemSlot? ChooseGoods(BotContext c)
        {
            List<ItemSlot> shelf = c.See.Items(ViewId.TradeGoods).ToList();
            bool marked = c.See.GoodsInfoAt >= c.Time - 10 && c.See.GoodsInfoAt > double.NegativeInfinity;
            // The server marks every slot with its price now (the beta shows 0 as a blank price), so the level decides.
            List<ItemSlot> allowed = shelf.Where(slot => slot.Number("Level", 1) <= 1 && (!marked || c.See.TradeableSlots.Contains(slot.Index))).ToList();
            if (allowed.Count == 0) return null;
            ItemSlot? planned = allowed.FirstOrDefault(slot => slot.Name == _goods);
            if (planned != null) return planned;
            List<string> sellerStock = _seller != null && _seller.Shop.TryGetValue(ViewId.TradeGoods, out List<string>? s) ? s : new List<string>();
            List<ItemSlot> fresh = allowed.Where(slot => !sellerStock.Contains(slot.Name)).ToList();
            List<ItemSlot> pool = fresh.Count > 0 ? fresh : allowed;
            return pool[c.Random.Next(pool.Count)];
        }

        public override void Stop(BotContext c)
        {
            base.Stop(c);
            if (_stage == Stage.ToBuyer || _stage == Stage.Asking || _stage == Stage.Buying) _stage = Stage.Plan;
        }

        private static float Distance(float ax, float az, float bx, float bz) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
    }

    /// <summary>
    /// Crafts per the server's recipes: reads the MakingItem table, asks for each recipe's materials (QMI), buys the
    /// materials from a shop of this port that stocks them, makes the item (MakingItem) a few times, sells the products.
    /// </summary>
    public sealed class CraftBehaviour : ErrandBehaviour
    {
        private enum Stage { Learn, Tutor, Procure, Buying, Craft, Waiting, Sell, Selling }

        private sealed class Recipe
        {
            public string Name = "";
            public string Category = "";
            public List<(string Item, int Amount)> Needs = new List<(string, int)>();
            public bool Unusable;
        }

        private readonly Dictionary<string, Recipe> _recipes = new Dictionary<string, Recipe>();
        private readonly Queue<string> _toQuery = new Queue<string>();
        private Stage _stage;
        private Recipe? _recipe;
        private string _querying = "";
        private double _stageAt;
        private int _batch;
        private int _made;
        private int _craftedBefore;
        private int _failedSeen;
        private int _handsFull; // refusals in a row because he still walks or fights
        private int _craftFailuresBefore;
        private readonly HashSet<string> _unlearnable = new HashSet<string>();
        private double _lessonAt;

        public int MinimumMoney { get; set; } = 40;

        /// <summary>The craft tools a craft needs worn, Inferior first (mirrors data/game/itemprops.json CraftSkill:
        /// hammers, sewing kits, vessels; ship building takes the hammers too, smelting and timber processing need none).</summary>
        public static readonly Dictionary<string, string[]> CraftTools = new Dictionary<string, string[]>
        {
            ["SKILL_FOUNDRY"] = new[] { "IDName00003406", "IDName00003408", "IDName00003409" },
            ["SKILL_SHIPBUILDING"] = new[] { "IDName00003406", "IDName00003408", "IDName00003409" },
            ["SKILL_SEWING"] = new[] { "IDName00003703", "IDName00003705", "IDName00003707" },
            ["SKILL_ALCHEMY"] = new[] { "IDName00003685", "IDName00003687", "IDName00003689" },
        };

        private static string[]? ToolsFor(Recipe recipe) => CraftTools.TryGetValue(recipe.Category, out string[]? tools) ? tools : null;

        private int _tableRows = -1;

        /// <summary>Recipes queried per crafting skill when choosing what to make.</summary>
        public int RecipesPerSkill { get; set; } = 6;

        private readonly HashSet<string> _studied = new(StringComparer.Ordinal);
        public int BatchSize { get; set; } = 2;

        public override double Score(BotContext c)
        {
            if (!c.See.OnLand) return 0;
            if (_stage != Stage.Learn && _recipe != null) return 0.7;
            // the ship's own timber and metal: smelt / saw as soon as the raw ore or logs are in the bag
            if (ShipRebuildBehaviour.OpenNeeds(c).Keys.Any(key => c.Atlas.ProcessOf(key) is { } p && c.See.SkillLevel(p.Skill) >= p.Level
                                                              && p.Inputs.All(i => c.See.CountOf(i.Item) >= i.Amount))) return 0.75;
            return c.See.Money >= MinimumMoney ? 0.55 : 0;
        }

        public override void Start(BotContext c)
        {
            _stage = Stage.Learn;
            _recipe = null;
            _made = 0;
            // Drawings in the bag (the tutor's, bought ones, quest rewards, pirate spoils) are studied first: their recipes join the
            // MakingItem table. Each name once: a known drawing is refused and stays in the bag (it can be sold or given away).
            // (the client types a few quest drawings "Task": the poison and incitantia recipes, the Ares and merchant hat drawings)
            foreach (ItemSlot drawing in c.See.Bag.Where(slot => slot.Text("GoodsType") == "Drawing"
                         || slot.Text("GoodsType") == "Task" && c.Atlas.DisplayName(slot.Text("Name")) is var label
                         && (label.EndsWith(" Drawing", StringComparison.Ordinal) || label.EndsWith(" Recipe", StringComparison.Ordinal))).ToList())
                if (_studied.Add(drawing.Text("Name"))) c.Client.UseItem(drawing.View, drawing.Index);
            // a bag or ship chest: one try per size, the server refuses (and keeps) one this character used before
            foreach (ItemSlot more in c.See.Bag.Where(slot => slot.Text("GoodsType") is "Bag" or "Ship Chest").ToList())
                if (_studied.Add(more.Text("Name"))) c.Client.UseItem(more.View, more.Index);
            int rows = c.World.Table("MakingItem")?.Rows.Count ?? 0;
            if (rows != _tableRows && _toQuery.Count == 0) _recipes.Clear(); // the table grew (a drawing learned): read it again
            _tableRows = rows;
            if (_toQuery.Count == 0 && _recipes.Count == 0)
            {
                ClientTable? table = c.World.Table("MakingItem");
                int name = table?.ColumnIndex("Name") ?? -1, kind = table?.ColumnIndex("Kind") ?? -1;
                var skills = c.See.Skills().ToDictionary(s => s.Name, s => s.Level);
                var perSkill = new Dictionary<string, int>();
                var known = new List<Recipe>();
                foreach (object[] row in table?.Rows ?? new List<object[]>())
                {
                    string recipe = name >= 0 ? Convert.ToString(row[name]) ?? "" : "";
                    string category = kind >= 0 ? Convert.ToString(row[kind]) ?? "" : "";
                    if (recipe.Length == 0 || _recipes.ContainsKey(recipe)) continue;
                    _recipes[recipe] = new Recipe { Name = recipe, Category = category };
                    known.Add(_recipes[recipe]);
                }
                // The ship's own timber and metal first (ShipRebuildBehaviour.NeedsKey), then the skills the bot has, then a few
                // recipes of every other craft (it can learn one at a tutor).
                foreach (string need in ShipRebuildBehaviour.OpenNeeds(c).Keys.Where(_recipes.ContainsKey)) _toQuery.Enqueue(need);
                foreach (Recipe recipe in known.OrderBy(r => skills.TryGetValue(r.Category, out int level) && level > 0 ? 0 : 1))
                {
                    perSkill.TryGetValue(recipe.Category, out int queued);
                    if (queued >= RecipesPerSkill) continue;
                    perSkill[recipe.Category] = queued + 1;
                    _toQuery.Enqueue(recipe.Name);
                }
                c.Log($"knows {_recipes.Count} recipes; asking about {_toQuery.Count}");
            }
        }

        private AtlasNpc? ShopFor(BotContext c, string item)
        {
            int port = WorldAtlas.PortOf(c.See.SceneId);
            return NearestNpc(c, npc => WorldAtlas.PortOf(npc.Scene) == port && npc.Shop.Any(s => s.Key != ViewId.TradeGoods && s.Value.Contains(item)));
        }

        private bool Feasible(BotContext c, Recipe recipe)
            => !recipe.Unusable && recipe.Needs.Count > 0 && recipe.Needs.All(need => ShopFor(c, need.Item) != null || c.See.CountOf(need.Item) >= need.Amount)
               && (ToolsFor(recipe) is not { } tools || Gear.HasTool(c, tools) || tools.Any(tool => ShopFor(c, tool) != null));

        public override BehaviourResult Tick(BotContext c)
        {
            switch (_stage)
            {
                case Stage.Learn:
                {
                    List<Recipe> feasible = _recipes.Values.Where(r => Feasible(c, r) && !_unlearnable.Contains(r.Category)).ToList();
                    List<Recipe> skilled = feasible.Where(r => r.Category.Length == 0 || c.See.SkillLevel(r.Category) > 0).ToList();
                    bool enough = _toQuery.Count == 0 || skilled.Count > 0 || feasible.Count >= 2;
                    Dictionary<string, int> ship = ShipRebuildBehaviour.OpenNeeds(c);
                    Recipe? forShip = skilled.FirstOrDefault(r => ship.ContainsKey(r.Name) && c.See.SkillLevel(r.Category) >= (c.Atlas.ProcessOf(r.Name)?.Level ?? 1));
                    _recipe = forShip ?? (!enough ? null : skilled.Count > 0 ? skilled[c.Random.Next(skilled.Count)] : feasible.FirstOrDefault());
                    if (_recipe != null)
                    {
                        c.Log($"crafting {_recipe.Name} ({_recipe.Category}) from {string.Join(", ", _recipe.Needs.Select(n => n.Amount + " " + n.Item))}");
                        Reserve(c, _recipe);
                        _stage = _recipe.Category.Length > 0 && c.See.SkillLevel(_recipe.Category) <= 0 ? Stage.Tutor : Stage.Procure;
                        _lessonAt = 0;
                        return BehaviourResult.Running;
                    }
                    if (_querying.Length > 0)
                    {
                        if (c.See.RecipeNeedsAt >= _stageAt)
                        {
                            Recipe recipe = _recipes[_querying];
                            recipe.Needs = c.See.RecipeNeeds.Select(n => (c.Atlas.ItemKey(n.Item), n.Amount)).ToList();
                            _querying = "";
                        }
                        else if (c.Time - _stageAt > 3)
                        {
                            _recipes[_querying].Unusable = true;
                            _querying = "";
                        }
                        return BehaviourResult.Running;
                    }
                    if (_toQuery.Count == 0) return BehaviourResult.Failed;
                    _querying = _toQuery.Dequeue();
                    _stageAt = c.Time;
                    c.Client.Command("QMI " + _querying);
                    return BehaviourResult.Running;
                }

                case Stage.Tutor:
                {
                    // Learn the craft first: a skill tutor of this port teaches it ("Skill 1 <key>").
                    Recipe recipe = _recipe!;
                    if (c.See.SkillLevel(recipe.Category) > 0)
                    {
                        c.Log($"learned {recipe.Category}");
                        if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
                        EndErrand();
                        _stage = Stage.Procure;
                        return BehaviourResult.Running;
                    }
                    if (_lessonAt > 0)
                    {
                        if (!LessonAnswered(c, _lessonAt)) return BehaviourResult.Running;
                        _unlearnable.Add(recipe.Category);
                        c.Log($"could not learn {recipe.Category}: {c.See.RecentSystemText.LastOrDefault() ?? "no answer"}");
                        EndErrand();
                        _stage = Stage.Learn;
                        _recipe = null;
                        return BehaviourResult.Running;
                    }
                    if (ErrandNpc == null)
                    {
                        int port = WorldAtlas.PortOf(c.See.SceneId);
                        AtlasNpc? tutor = NearestNpc(c, npc => npc.Options.Contains("SkillTutor") && WorldAtlas.PortOf(npc.Scene) == port);
                        if (tutor == null) { _unlearnable.Add(recipe.Category); _stage = Stage.Learn; _recipe = null; return BehaviourResult.Running; }
                        BeginErrand(tutor);
                    }
                    BehaviourResult result = Errand(c, visit => visit.Offers(DialogueAction.SkillTutor) ? (int)DialogueAction.SkillTutor : visit.OptionContaining("skill"));
                    if (result == BehaviourResult.Failed) { _unlearnable.Add(recipe.Category); _stage = Stage.Learn; _recipe = null; return BehaviourResult.Running; }
                    if (result == BehaviourResult.Done)
                    {
                        c.Client.Command(TextCommands.Skill(1, recipe.Category));
                        _lessonAt = c.Time;
                    }
                    return BehaviourResult.Running;
                }

                case Stage.Procure:
                {
                    Recipe recipe = _recipe!;
                    (string Item, int Amount)? missing = recipe.Needs.Where(n => c.See.CountOf(n.Item) < n.Amount).Select(n => ((string, int)?)n).FirstOrDefault();
                    // the craft's tool first (one, the cheapest this port sells)
                    string[]? tools = ToolsFor(recipe);
                    bool toolMissing = tools != null && !Gear.HasTool(c, tools);
                    if (toolMissing) missing = (tools!.FirstOrDefault(tool => ShopFor(c, tool) != null) ?? tools![0], 1);
                    if (missing == null)
                    {
                        _stage = Stage.Craft;
                        _batch = 0;
                        return BehaviourResult.Running;
                    }
                    if (ErrandNpc == null || !ErrandNpc.Sells(missing.Value.Item))
                    {
                        AtlasNpc? shop = ShopFor(c, missing.Value.Item);
                        // the ship's timber and metal come from the bot's own ore and logs: out of them is not unusable
                        if (shop == null && c.Atlas.ProcessOf(recipe.Name) != null) return _made > 0 ? BehaviourResult.Done : BehaviourResult.Failed;
                        if (shop == null) { recipe.Unusable = true; return BehaviourResult.Failed; }
                        BeginErrand(shop);
                    }
                    BehaviourResult result = Errand(c, TradeOption, () => Shopping.Find(c, missing.Value.Item) != null);
                    if (result == BehaviourResult.Failed) { recipe.Unusable = true; return result; }
                    if (result == BehaviourResult.Done)
                    {
                        int want = toolMissing ? 1 : missing.Value.Amount * BatchSize - c.See.CountOf(missing.Value.Item);
                        int count = Math.Max(missing.Value.Amount, want);
                        // a material the bot makes itself from its own ore or logs (Pig Iron, Timber: 2,000 at the smith) is not
                        // bought with half its purse: the Level 1 Anchor's pig iron took a short trader's last 4,000 silver
                        if (!toolMissing && c.Atlas.ProcessOf(missing.Value.Item) != null && Shopping.Price(c, missing.Value.Item) * (long)count > c.See.Money / 2)
                        {
                            c.Log($"makes {missing.Value.Item} itself rather than buying it for {recipe.Name}");
                            recipe.Unusable = true;
                            EndErrand();
                            return BehaviourResult.Failed;
                        }
                        int asked = Shopping.Buy(c, missing.Value.Item, count);
                        if (asked == 0)
                        {
                            // too dear for the purse (the smith's Pig Iron and Timber cost 2,000 since ef44d6b): another recipe
                            c.Log($"cannot afford {missing.Value.Item} for {recipe.Name}");
                            recipe.Unusable = true;
                            return BehaviourResult.Failed;
                        }
                        _stage = Stage.Buying;
                        _stageAt = c.Time;
                    }
                    return BehaviourResult.Running;
                }

                case Stage.Buying:
                    if (_recipe!.Needs.All(n => c.See.CountOf(n.Item) >= n.Amount) || c.Time - _stageAt > 3)
                    {
                        if (_recipe.Needs.Any(n => c.See.CountOf(n.Item) < n.Amount))
                        {
                            // Something still missing: another shop, or the same one again.
                            if (c.Time - _stageAt > 10) return BehaviourResult.Failed;
                            if (Shopping.AnyShelfOpen(c) && _recipe.Needs.Where(n => c.See.CountOf(n.Item) < n.Amount).All(n => Shopping.Find(c, n.Item) == null))
                            {
                                EndErrand();
                                _stage = Stage.Procure;
                            }
                            else if (c.Time - _stageAt > 3 && !Shopping.AnyShelfOpen(c)) _stage = Stage.Procure;
                            else if (c.Time - _stageAt > 3)
                            {
                                int asked = 0;
                                foreach ((string item, int amount) in _recipe.Needs.Where(n => c.See.CountOf(n.Item) < n.Amount))
                                    asked += Shopping.Buy(c, item, amount - c.See.CountOf(item));
                                if (asked == 0)
                                {
                                    // nothing affordable on the shelf: asking again every 2 s kept the bot at the counter for good
                                    // (the timer below was reset by each retry)
                                    c.Log($"cannot afford the materials of {_recipe.Name}");
                                    _recipe.Unusable = true;
                                    EndErrand();
                                    return BehaviourResult.Failed;
                                }
                                _stageAt = c.Time - 1;
                            }
                            return BehaviourResult.Running;
                        }
                        _stage = Stage.Craft;
                        _batch = 0;
                    }
                    return BehaviourResult.Running;

                case Stage.Craft:
                {
                    Recipe recipe = _recipe!;
                    if (_batch >= BatchSize + 2 || (_made >= BatchSize) || recipe.Needs.Any(n => c.See.CountOf(n.Item) < n.Amount))
                    {
                        _stage = _made > 0 ? Stage.Sell : Stage.Procure;
                        if (_made == 0 && _batch >= BatchSize + 2) return BehaviourResult.Failed;
                        return BehaviourResult.Running;
                    }
                    // the tool worn: the hammer in the weapon hand, the sewing kit and the vessel in the badge slot
                    if (ToolsFor(recipe) is { } needed)
                    {
                        if (!Gear.HasTool(c, needed)) { _stage = Stage.Procure; return BehaviourResult.Running; }
                        if (!Gear.WearTool(c, needed)) return BehaviourResult.Running;
                    }
                    _craftedBefore = c.See.CraftedCount;
                    _craftFailuresBefore = c.See.CraftFailures;
                    _failedSeen = c.See.RecentSystemText.Count;
                    c.Client.Command("MakingItem " + recipe.Name);
                    _batch++;
                    _stage = Stage.Waiting;
                    _stageAt = c.Time;
                    return BehaviourResult.Running;
                }

                case Stage.Waiting:
                {
                    if (c.See.CraftedCount > _craftedBefore)
                    {
                        _made++;
                        c.Stats.Crafted++;
                        c.Log($"made {c.See.LastCrafted} ({c.Stats.Crafted} so far)");
                        _stage = Stage.Craft;
                        return BehaviourResult.Running;
                    }
                    if (c.See.CraftFailures > _craftFailuresBefore)
                    {
                        // The work failed (the server spoils part of the materials); try again while materials last.
                        c.Log($"failed to make {_recipe!.Name}, trying again");
                        _stage = Stage.Craft;
                        return BehaviourResult.Running;
                    }
                    bool refused = c.See.RecentSystemText.Skip(Math.Max(0, Math.Min(_failedSeen, c.See.RecentSystemText.Count - 3)))
                        .Any(t => t.StartsWith("Composition requires", StringComparison.Ordinal) || t.StartsWith("Nobody here knows", StringComparison.Ordinal)
                                  || t.StartsWith("You need a", StringComparison.Ordinal) || t.Contains("is not good enough") || t.StartsWith("You have not learned", StringComparison.Ordinal));
                    // still walking up or just hit: the same recipe again in a moment. That is no try of the batch.
                    if (c.Time - _stageAt > 3 && c.See.RecentSystemText.Skip(Math.Max(0, Math.Min(_failedSeen, c.See.RecentSystemText.Count - 3)))
                        .Any(t => t.StartsWith("Stand still to make", StringComparison.Ordinal) || t.StartsWith("You cannot make anything", StringComparison.Ordinal)))
                    {
                        if (++_handsFull <= 12) _batch--;
                        return Next(Stage.Craft);
                    }
                    if (c.Time - _stageAt > 3) _handsFull = 0;
                    bool tired = c.See.RecentSystemText.Skip(Math.Max(0, Math.Min(_failedSeen, c.See.RecentSystemText.Count - 3)))
                        .Any(t => t.StartsWith("You do not have enough SP", StringComparison.Ordinal));
                    if (tired)
                    {
                        // out of SP: stop for now (sell what was made), the recipe stays usable
                        c.Log($"too tired to make {_recipe!.Name}");
                        return _made > 0 ? Next(Stage.Sell) : BehaviourResult.Failed;
                    }
                    if (refused || c.Time - _stageAt > 15)
                    {
                        _recipe!.Unusable = true;
                        c.Log($"cannot make {_recipe.Name}");
                        return _made > 0 ? Next(Stage.Sell) : BehaviourResult.Failed;
                    }
                    return BehaviourResult.Running;
                }

                case Stage.Sell:
                {
                    string product = _recipe!.Name;
                    if (!c.See.BagAndMaterials.Any(slot => slot.Name == product)) return BehaviourResult.Done;
                    if (c.Memory.TryGetValue(ShipRebuildBehaviour.NeedsKey, out object? kept) && kept is Dictionary<string, int> forTheShip && forTheShip.ContainsKey(product))
                        return BehaviourResult.Done; // kept for the ship rebuild
                    if (ErrandNpc == null || c.See.SceneId != ErrandNpc.Scene || !Shopping.AnyShelfOpen(c))
                    {
                        if (ErrandNpc == null)
                        {
                            AtlasNpc? shop = NearestNpc(c, npc => npc.Shop.Keys.Any(view => view != ViewId.TradeGoods && npc.Shop[view].Count > 0));
                            if (shop == null) return BehaviourResult.Done;
                            BeginErrand(shop);
                        }
                        BehaviourResult result = Errand(c, TradeOption, () => c.See.BagAndMaterials.Any(slot => slot.Name == product && slot.ShowPrice > 0));
                        if (result != BehaviourResult.Done) return result == BehaviourResult.Failed ? BehaviourResult.Done : BehaviourResult.Running;
                    }
                    foreach (ItemSlot slot in c.See.BagAndMaterials.Where(slot => slot.Name == product && slot.ShowPrice > 0).ToList())
                    {
                        Shopping.Sell(c, slot);
                        c.Log($"selling {slot.Amount} x {product} at {slot.ShowPrice}");
                    }
                    _stage = Stage.Selling;
                    _stageAt = c.Time;
                    return BehaviourResult.Running;
                }

                case Stage.Selling:
                    if (!c.See.BagAndMaterials.Any(slot => slot.Name == _recipe!.Name) || c.Time - _stageAt > 5)
                    {
                        if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
                        EndErrand();
                        _stage = Stage.Learn;
                        _recipe = null;
                        return BehaviourResult.Done;
                    }
                    return BehaviourResult.Running;
            }
            return BehaviourResult.Failed;
        }

        private BehaviourResult Next(Stage stage)
        {
            _stage = stage;
            return BehaviourResult.Running;
        }

        private static void Reserve(BotContext c, Recipe recipe)
        {
            if (!(c.Memory.TryGetValue(SellLootBehaviour.ReservedKey, out object? value) && value is HashSet<string> reserved))
                c.Memory[SellLootBehaviour.ReservedKey] = reserved = new HashSet<string>();
            foreach ((string item, int _) in recipe.Needs) reserved.Add(item);
        }

        public override void Stop(BotContext c)
        {
            base.Stop(c);
            if (_stage == Stage.Waiting) _stage = Stage.Craft;
            if (_stage == Stage.Buying) _stage = Stage.Procure;
            if (_stage == Stage.Selling) _stage = Stage.Sell;
            if (_stage == Stage.Learn) _querying = "";
            if (_stage == Stage.Tutor) _lessonAt = 0;
        }
    }

    /// <summary>
    /// Gathers resources in a district of this port (mining, timber felling, agriculture; content from
    /// data/game/generated/resources.json): learns the gathering skill at a skill tutor when it can afford the lesson, buys
    /// the tool, walks into the district and works it ("Gather") a number of times. Without a usable district it searches
    /// the suburb's ground instead ("Search").
    /// </summary>
    public sealed class GatherBehaviour : ErrandBehaviour
    {
        private enum Stage { Pick, Learn, Tool, ToNode, Work, Search }

        private Stage _stage;
        private AtlasNode? _node;
        private (AtlasNode Node, float X, float Z)? _place;
        private int _attempts;
        private double _next;
        private int _bagBefore;
        private double _lessonAt;
        private double _toolAt;
        private int _suburb;
        private readonly HashSet<string> _unlearnable = new HashSet<string>();

        public int AttemptsPerTrip { get; set; } = 8;

        /// <summary>Keep this much silver after paying for a lesson.</summary>
        public int KeepSilver { get; set; } = 150;

        public override double Score(BotContext c)
            => !c.See.OnLand || c.See.ArticleFree <= 2 ? 0 : ShipRebuildBehaviour.NeedSkills(c).Count > 0 ? 0.6 : 0.4;

        public override void Start(BotContext c)
        {
            _stage = Stage.Pick;
            _attempts = 0;
            _node = null;
            _place = null;
            EndErrand();
        }

        private IEnumerable<AtlasNode> Districts(BotContext c)
        {
            int port = WorldAtlas.PortOf(c.See.SceneId);
            return c.Atlas.Nodes.Where(n => WorldAtlas.PortOf(n.Scene) == port && !WorldAtlas.IsSeaKind(c.Atlas.KindOf(n.Scene))
                && c.Atlas.Route(c.See.SceneId, n.Scene, allowSea: false) != null);
        }

        private bool HasTool(BotContext c, AtlasNode node) => Gear.HasTool(c, node.Tools);

        public override BehaviourResult Tick(BotContext c)
        {
            switch (_stage)
            {
                case Stage.Pick:
                {
                    List<AtlasNode> districts = Districts(c).ToList();
                    // the ship's own timber and metal (ShipRebuildBehaviour.NeedsKey): the districts of the skill that makes them,
                    // the ones yielding the raw ore / logs first; the skill learned first if need be (it trains with the work)
                    HashSet<string> shipSkills = ShipRebuildBehaviour.NeedSkills(c);
                    if (shipSkills.Count > 0)
                    {
                        HashSet<string> inputs = new HashSet<string>(ShipRebuildBehaviour.OpenNeeds(c).Keys
                            .SelectMany(key => c.Atlas.ProcessOf(key)?.Inputs.Select(i => i.Item) ?? Enumerable.Empty<string>()));
                        List<AtlasNode> forShip = districts.Where(n => shipSkills.Contains(n.Skill)).ToList();
                        AtlasNode? known = forShip.Where(n => c.See.SkillLevel(n.Skill) > 0)
                            .OrderBy(n => n.Yields.Any(y => inputs.Contains(y.Item)) ? 0 : 1).ThenBy(n => HasTool(c, n) ? 0 : 1).FirstOrDefault();
                        if (known != null)
                        {
                            _node = known;
                            _stage = HasTool(c, known) ? Stage.ToNode : Stage.Tool;
                            c.Log($"gathering for the ship at the {known.Name} of {c.Atlas.NameOf(known.Scene)}");
                            return BehaviourResult.Running;
                        }
                        AtlasNode? learn = forShip.Where(n => !_unlearnable.Contains(n.Skill))
                            .FirstOrDefault(n => !c.See.LessonPrices.TryGetValue(n.Skill, out int price) || c.See.Money >= price + KeepSilver);
                        if (learn != null)
                        {
                            _node = learn;
                            _stage = Stage.Learn;
                            _lessonAt = 0;
                            return BehaviourResult.Running;
                        }
                    }
                    _node = districts.Where(n => c.See.SkillLevel(n.Skill) > 0).OrderBy(n => HasTool(c, n) ? 0 : 1).FirstOrDefault();
                    if (_node != null)
                    {
                        _stage = HasTool(c, _node) ? Stage.ToNode : Stage.Tool;
                        c.Log($"gathering at the {_node.Name} of {c.Atlas.NameOf(_node.Scene)}");
                        return BehaviourResult.Running;
                    }
                    // Learn a gathering skill if a lesson is affordable (prices come from the tutor; unknown = go and ask).
                    _node = districts.Where(n => !_unlearnable.Contains(n.Skill))
                        .Where(n => !c.See.LessonPrices.TryGetValue(n.Skill, out int price) || c.See.Money >= price + KeepSilver)
                        .OrderBy(n => c.See.LessonPrices.TryGetValue(n.Skill, out int price) ? price : int.MaxValue).FirstOrDefault();
                    if (_node != null && c.See.Money >= 1000)
                    {
                        _stage = Stage.Learn;
                        _lessonAt = 0;
                        return BehaviourResult.Running;
                    }
                    // Districts exist but no skill is learned or affordable yet: searching the ground would find nothing
                    // (the server only yields at districts), so give up for now (the brain backs off) and earn money first.
                    if (districts.Count > 0) return BehaviourResult.Failed;
                    _stage = Stage.Search;
                    _suburb = c.Atlas.KindOf(c.See.SceneId) == SceneKind.Suburb ? c.See.SceneId
                        : c.Atlas.Scenes.Values.Where(s => s.Kind == SceneKind.Suburb && WorldAtlas.PortOf(s.Id) == WorldAtlas.PortOf(c.See.SceneId)).Select(s => s.Id).FirstOrDefault();
                    _bagBefore = c.See.BagAndMaterials.Sum(slot => slot.Amount);
                    return BehaviourResult.Running;
                }

                case Stage.Learn:
                {
                    AtlasNode node = _node!;
                    if (c.See.SkillLevel(node.Skill) > 0)
                    {
                        c.Log($"learned {node.Skill}");
                        if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
                        EndErrand();
                        _stage = HasTool(c, node) ? Stage.ToNode : Stage.Tool;
                        return BehaviourResult.Running;
                    }
                    if (_lessonAt > 0)
                    {
                        if (!LessonAnswered(c, _lessonAt)) return BehaviourResult.Running;
                        _unlearnable.Add(node.Skill);
                        EndErrand();
                        _stage = Stage.Pick;
                        return BehaviourResult.Running;
                    }
                    if (ErrandNpc == null)
                    {
                        int port = WorldAtlas.PortOf(c.See.SceneId);
                        AtlasNpc? tutor = NearestNpc(c, npc => npc.Options.Contains("SkillTutor") && WorldAtlas.PortOf(npc.Scene) == port);
                        if (tutor == null) return BehaviourResult.Failed;
                        BeginErrand(tutor);
                    }
                    BehaviourResult result = Errand(c, visit => visit.Offers(DialogueAction.SkillTutor) ? (int)DialogueAction.SkillTutor : visit.OptionContaining("skill"),
                        () => c.See.LessonPrices.Count > 0);
                    if (result == BehaviourResult.Failed) return result;
                    if (result == BehaviourResult.Done)
                    {
                        if (c.See.LessonPrices.TryGetValue(node.Skill, out int price) && c.See.Money < price + KeepSilver)
                        {
                            c.Log($"the {node.Skill} lesson costs {price}; saving up");
                            CloseDialogue(c, ErrandNpc!.Id);
                            EndErrand();
                            _stage = Stage.Pick;
                            return BehaviourResult.Running;
                        }
                        c.Client.Command(TextCommands.Skill(1, node.Skill));
                        _lessonAt = c.Time;
                    }
                    return BehaviourResult.Running;
                }

                case Stage.Tool:
                {
                    AtlasNode node = _node!;
                    if (HasTool(c, node))
                    {
                        if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
                        EndErrand();
                        _stage = Stage.ToNode;
                        return BehaviourResult.Running;
                    }
                    if (_toolAt > 0)
                    {
                        if (c.Time - _toolAt < 3) return BehaviourResult.Running;
                        _toolAt = 0;
                        EndErrand();
                        return BehaviourResult.Failed;
                    }
                    if (ErrandNpc == null)
                    {
                        // a shop that lists the tool, or (fishing nets) the shipyard's item tab
                        AtlasNpc? shop = ToolShops.Find(c, node.Tools);
                        if (shop == null) return BehaviourResult.Failed;
                        BeginErrand(shop);
                    }
                    AtlasNpc seller = ErrandNpc!;
                    BehaviourResult result = Errand(c, visit => ToolShops.Option(seller, visit, node.Tools), () => node.Tools.Any(tool => Shopping.Find(c, tool) != null));
                    if (result == BehaviourResult.Failed) return result;
                    if (result == BehaviourResult.Done)
                    {
                        string tool = node.Tools.First(t => Shopping.Find(c, t) != null);
                        ReserveItem(c, tool);
                        if (Shopping.Buy(c, tool, 1) == 0) return BehaviourResult.Failed;
                        c.Log($"bought a {tool} for the {node.Name}");
                        _toolAt = c.Time;
                    }
                    return BehaviourResult.Running;
                }

                case Stage.ToNode:
                {
                    AtlasNode node = _node!;
                    float reach = Math.Max(2f, Math.Min(node.Reach * 0.5f, 10f));
                    if (c.See.SceneId == node.Scene && c.See.DistanceTo(node.X, node.Z) <= node.Reach * 0.8f && !c.See.IsMoving)
                    {
                        c.Nav.Stop();
                        _stage = Stage.Work;
                        _bagBefore = c.See.BagAndMaterials.Sum(slot => slot.Amount);
                        return BehaviourResult.Running;
                    }
                    // every bot to its own place in the district, its middle only when that one cannot be reached
                    if (_place is not { } place || place.Node != node)
                    {
                        double angle = c.Random.NextDouble() * Math.PI * 2, off = c.KeepsApart ? reach * Math.Sqrt(c.Random.NextDouble()) : 0;
                        _place = place = (node, node.X + (float)(Math.Cos(angle) * off), node.Z + (float)(Math.Sin(angle) * off));
                    }
                    if (c.See.SceneId == node.Scene && c.Nav.Grid is { } grid && !grid.IsWalkable(place.X, place.Z)) _place = place = (node, node.X, node.Z);
                    c.Nav.TravelTo(node.Scene, place.X, place.Z);
                    c.Nav.Update();
                    if (c.Nav.TravelStatus == NavStatus.Failed)
                    {
                        if (place.X == node.X && place.Z == node.Z) return BehaviourResult.Failed;
                        _place = (node, node.X, node.Z);
                    }
                    return BehaviourResult.Running;
                }

                case Stage.Work:
                {
                    if (c.Time < _next) return BehaviourResult.Running;
                    int bag = c.See.BagAndMaterials.Sum(slot => slot.Amount);
                    if (bag > _bagBefore)
                    {
                        c.Stats.Gathered += bag - _bagBefore;
                        c.Log($"gathered {bag - _bagBefore} item(s) at the {_node!.Name}");
                    }
                    _bagBefore = bag;
                    if (_attempts >= AttemptsPerTrip || c.See.ArticleFree <= 1) return BehaviourResult.Done;
                    if (!HasTool(c, _node!)) { _stage = Stage.Tool; return BehaviourResult.Running; }
                    // gathering needs the tool in the weapon hand (it swaps the weapon out; Fighting takes it back)
                    if (!Gear.WearTool(c, _node!.Tools)) { _next = c.Time + 0.5; return BehaviourResult.Running; }
                    if (!GatherSpots.Work(c, _node)) { _next = c.Time + 0.8; return BehaviourResult.Running; }
                    _attempts++;
                    c.Stats.Searches++;
                    _next = c.Time + 2.8;
                    return BehaviourResult.Running;
                }

                case Stage.Search:
                {
                    if (_suburb == 0) return BehaviourResult.Failed;
                    if (c.See.SceneId != _suburb)
                    {
                        c.Nav.TravelTo(_suburb);
                        c.Nav.Update();
                        return c.Nav.TravelStatus == NavStatus.Failed ? BehaviourResult.Failed : BehaviourResult.Running;
                    }
                    if (c.Nav.Update() == NavStatus.Moving || c.Time < _next) return BehaviourResult.Running;
                    c.Client.Command("Search");
                    _attempts++;
                    c.Stats.Searches++;
                    _next = c.Time + 3;
                    int bag = c.See.BagAndMaterials.Sum(slot => slot.Amount);
                    if (bag > _bagBefore) c.Stats.Gathered += bag - _bagBefore;
                    _bagBefore = bag;
                    if (_attempts >= 4) return BehaviourResult.Done;
                    (float x, float z) = c.See.Position;
                    double angle = c.Random.NextDouble() * Math.PI * 2;
                    float tx = x + (float)Math.Cos(angle) * 8f, tz = z + (float)Math.Sin(angle) * 8f;
                    (float X, float Z)? open = c.Nav.Grid?.NearestWalkable(tx, tz, 6);
                    if (open != null) (tx, tz) = (open.Value.X, open.Value.Z);
                    c.Nav.GoTo(tx, tz, 1f);
                    return BehaviourResult.Running;
                }
            }
            return BehaviourResult.Failed;
        }

        private static void ReserveItem(BotContext c, string item)
        {
            if (!(c.Memory.TryGetValue(SellLootBehaviour.ReservedKey, out object? value) && value is HashSet<string> reserved))
                c.Memory[SellLootBehaviour.ReservedKey] = reserved = new HashSet<string>();
            reserved.Add(item);
        }

        public override void Stop(BotContext c)
        {
            base.Stop(c);
            if (_stage == Stage.Learn) _lessonAt = 0;
            if (_stage == Stage.Tool) _toolAt = 0;
        }
    }

    /// <summary>Sells what the bot picked up or made (never its starting kit or reserved crafting materials) at a shop.</summary>
    public sealed class SellLootBehaviour : ErrandBehaviour
    {
        public const string ReservedKey = "reserved-items";
        private const string StarterKey = "starter-items";
        private double _soldAt;

        public int MinimumStacks { get; set; } = 2;

        private static HashSet<string> Set(BotContext c, string key)
        {
            if (!(c.Memory.TryGetValue(key, out object? value) && value is HashSet<string> set)) c.Memory[key] = set = new HashSet<string>();
            return set;
        }

        private List<ItemSlot> Sellable(BotContext c)
        {
            HashSet<string> starter = Set(c, StarterKey);
            if (!c.Memory.ContainsKey(StarterKey + "-taken"))
            {
                // The kit the bot owned when it first looked in its bag is never for sale.
                if (c.World.View(ViewId.BagItems) == null) return new List<ItemSlot>();
                foreach (ItemSlot slot in c.See.BagAndMaterials) starter.Add(slot.Name);
                c.Memory[StarterKey + "-taken"] = true;
            }
            HashSet<string> reserved = Set(c, ReservedKey);
            return c.See.BagAndMaterials.Where(slot => !starter.Contains(slot.Name) && !reserved.Contains(slot.Name)).ToList();
        }

        public override double Score(BotContext c)
        {
            if (!c.See.OnLand) return 0;
            List<ItemSlot> sellable = Sellable(c);
            return sellable.Count >= MinimumStacks || (sellable.Count > 0 && Math.Min(c.See.BagFree, c.See.ArticleFree) <= 2) ? 0.5 : 0;
        }

        public override void Start(BotContext c)
        {
            _soldAt = 0;
            AtlasNpc? shop = NearestNpc(c, npc => npc.Shop.Keys.Any(view => view != ViewId.TradeGoods && npc.Shop[view].Count > 0));
            if (shop != null) BeginErrand(shop);
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (ErrandNpc == null) return BehaviourResult.Failed;
            if (_soldAt > 0)
            {
                if (c.Time - _soldAt < 2) return BehaviourResult.Running;
                CloseDialogue(c, ErrandNpc.Id);
                EndErrand();
                return BehaviourResult.Done;
            }
            BehaviourResult result = Errand(c, TradeOption, () => Sellable(c).Any(slot => slot.ShowPrice > 0));
            if (result != BehaviourResult.Done) return result;
            foreach (ItemSlot slot in Sellable(c).Where(slot => slot.ShowPrice > 0)) Shopping.Sell(c, slot);
            _soldAt = c.Time;
            return BehaviourResult.Running;
        }
    }

    /// <summary>
    /// Has worn equipment repaired at a merchant when the server warns that it is worn, and a wrecked ship repaired at the
    /// shipyard (Repair hull and sail, then RepairShip) when the server refuses to sail because the ship is a wreck.
    /// </summary>
    public sealed class RepairBehaviour : ErrandBehaviour
    {
        private double _repairedAt;
        private bool _ship;

        /// <summary>Only the wreck, not worn gear: the personas that do not care for repairs would otherwise never sail again.</summary>
        public bool WreckOnly { get; set; }

        public override double Score(BotContext c)
        {
            if (!c.See.OnLand) return 0;
            if (c.See.ShipWrecked) return 0.9;
            return !WreckOnly && c.See.EquipmentWorn && c.See.Money >= 20 ? 0.75 : 0;
        }

        public override void Start(BotContext c)
        {
            _repairedAt = 0;
            _ship = c.See.ShipWrecked;
            AtlasNpc? shop = _ship
                ? ShipRepairer(c)
                : NearestNpc(c, npc => npc.Shop.Keys.Any(view => view == ViewId.ShopEquip || view == ViewId.ShopItem || view == ViewId.ShopMaterial));
            if (shop != null) BeginErrand(shop);
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (ErrandNpc == null) return BehaviourResult.Failed;
            if (_ship) return RepairShip(c);
            if (_repairedAt > 0)
            {
                if (c.Time - _repairedAt < 2) return BehaviourResult.Running;
                c.See.EquipmentWorn = false;
                c.Stats.Repairs++;
                CloseDialogue(c, ErrandNpc.Id);
                EndErrand();
                return BehaviourResult.Done;
            }
            BehaviourResult result = Errand(c, TradeOption, () => Shopping.AnyShelfOpen(c));
            if (result != BehaviourResult.Done) return result;
            foreach (ItemSlot worn in c.See.Worn) c.Client.Command($"Repair 0 {ViewId.Equipped} {worn.Index}");
            _repairedAt = c.Time;
            return BehaviourResult.Running;
        }

        private BehaviourResult RepairShip(BotContext c)
        {
            if (_repairedAt > 0)
            {
                if (c.See.ShipWrecked && c.Time - _repairedAt < 4) return BehaviourResult.Running;
                bool repaired = !c.See.ShipWrecked;
                // Whatever the answer, the next sail-off attempt finds out again; never loop on a stale flag.
                c.See.ShipWrecked = false;
                if (repaired) c.Stats.Repairs++;
                CloseDialogue(c, ErrandNpc!.Id);
                EndErrand();
                return repaired ? BehaviourResult.Done : BehaviourResult.Failed;
            }
            BehaviourResult result = Errand(c, RepairOption);
            if (result != BehaviourResult.Done) return result;
            c.Client.Command("RepairShip");
            _repairedAt = c.Time;
            return BehaviourResult.Running;
        }
    }

    /// <summary>
    /// Shops at other players' stalls (booths): in a city or on a dock, walks up to an open stall it has not looked at for a
    /// while, opens the booth and buys what it values at a fair price - potions (anyone who fights), crafting materials
    /// (gatherers, crafters), trade goods (traders, to sell on) - and anything going well under its base price as a bargain.
    /// Fair = at most <see cref="FairFactor"/> times the article's base price (atlas, items.json); never more than a quarter of
    /// its silver on one article. Without a need it browses now and then (persona weight "Browse").
    /// </summary>
    public sealed class BrowseStallsBehaviour : Behaviour
    {
        /// <summary>The server's stall state on a player (SelectState 21).</summary>
        public const int StallState = 21;
        public const int BoothView = 16;

        private readonly Dictionary<string, double> _visited = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private string? _owner;
        private double _openedAt = double.NaN;
        private double _since;
        private int _bought;
        private bool _active;

        public double FairFactor { get; set; } = 1.25;
        public double BargainFactor { get; set; } = 0.8;
        public double RevisitSeconds { get; set; } = 600;

        private IEnumerable<Entity> Stalls(BotContext c)
            => c.See.Players.Where(p => p.Int("SelectState") == StallState && !string.Equals(p.Name, c.See.Name, StringComparison.OrdinalIgnoreCase)
                                        && (!_visited.TryGetValue(p.Name, out double at) || c.Time - at > RevisitSeconds));

        public override double Score(BotContext c)
        {
            if (!c.See.OnLand || c.Orders.PartyLeader != null || c.Self.Int("SelectState") == StallState) return 0;
            if (_active) return 0.8; // the stall being visited is marked visited already
            if (c.See.SceneKind != SceneKind.City && c.See.SceneKind != SceneKind.Dock) return 0;
            // A stall in passing (within 25 m) is hard to walk by; one across the town is worth a look now and then.
            Entity? nearest = Stalls(c).OrderBy(c.See.DistanceTo).FirstOrDefault();
            if (nearest == null) return 0;
            return c.See.DistanceTo(nearest) <= 25f ? 0.8 : 0.3;
        }

        public override void Start(BotContext c)
        {
            Entity? stall = Stalls(c).OrderBy(c.See.DistanceTo).FirstOrDefault();
            _owner = stall?.Name;
            _openedAt = double.NaN;
            _since = c.Time;
            _bought = 0;
            _active = stall != null;
            if (stall == null) return;
            _visited[stall.Name] = c.Time;
            (float x, float z) = stall.PositionAt(OpenVCO.Client.GameClient.Now);
            c.Nav.GoTo(x, z, 2.5f);
        }

        /// <summary>Whether this bot wants an article at all (beyond a bargain).</summary>
        public static bool Wants(BotContext c, string item)
        {
            string persona = c.Persona?.Key ?? "";
            if (c.Atlas.HealOf(item) > 0) return persona != "trader" || c.Random.NextDouble() < 0.3;
            if (c.Atlas.IsMaterial(item)) return persona == "crafter" || persona == "gatherer" || persona == "adventurer";
            if (c.Atlas.IsTradeGood(item)) return persona == "trader";
            return false;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (_owner == null) return BehaviourResult.Failed;
            Entity? owner = c.See.FindPlayer(_owner);
            if (owner == null || owner.Int("SelectState") != StallState || c.Time - _since > 60) return BehaviourResult.Done;
            if (double.IsNaN(_openedAt))
            {
                NavStatus status = c.Nav.Update();
                if (status == NavStatus.Moving && c.See.DistanceTo(owner) > 3f) return BehaviourResult.Running;
                c.Nav.Stop();
                c.Client.Interact(owner.Id);
                _openedAt = c.Time;
                return BehaviourResult.Running;
            }
            ItemView? booth = c.World.View(BoothView);
            if (booth == null || booth.Items.Count == 0) return c.Time - _openedAt > 6 ? BehaviourResult.Done : BehaviourResult.Running;
            if (c.Time - _openedAt < 1.5) return BehaviourResult.Running; // look before buying
            foreach (KeyValuePair<int, Dictionary<string, object>> pair in booth.Items.OrderBy(p => p.Key))
            {
                var slot = new ItemSlot(BoothView, pair.Key, pair.Value);
                int price = slot.Cost;
                int value = c.Atlas.PriceOf(slot.Name);
                int left = slot.Amount - slot.Number("AmountStall");
                if (price <= 0 || value <= 0 || left <= 0 || price > c.See.Money / 4) continue;
                if (c.Atlas.ShopMadeCaps.TryGetValue(slot.Name, out int most) && price > most) continue;
                // found goods and found high-level gear: never over what a shop pays for them (the server's CostIn; IsOk 1 = full price)
                if (slot.Number("CostIn") > 0 && slot.Number("IsOk") != 1 && price > slot.Number("CostIn")) continue;
                bool fair = price <= value * FairFactor && Wants(c, slot.Name);
                bool bargain = price <= value * BargainFactor;
                if (!fair && !bargain) continue;
                if (!c.Atlas.Npcs.Any(npc => npc.Sells(slot.Name))
                    && !OpenVCO.Bots.Knowledge.MarketPriceRules.MayPayForDrawing(slot.Name, slot.Text("GoodsType"), value, price)) continue;
                // the hard rule: never over an NPC shop's price + the convenience premium for what a shop sells
                if (c.Atlas.Npcs.Any(npc => npc.Sells(slot.Name)) && !OpenVCO.Bots.Knowledge.MarketPriceRules.MayPay(price, value)) continue;
                c.Client.Command(OpenVCO.Protocol.TextCommands.Select(BoothView, 0, pair.Key));
                c.Stats.ItemsBought++;
                c.Stats.StallBuys++;
                _bought++;
                c.Log($"buys {slot.Name} for {price} at {_owner}'s stall (base {value})");
                _openedAt = c.Time - 0.5; // one article per second: the booth updates in between
                return _bought >= 5 ? BehaviourResult.Done : BehaviourResult.Running;
            }
            return BehaviourResult.Done;
        }

        public override void Stop(BotContext c)
        {
            _active = false;
            c.Nav.Stop();
        }
    }

    /// <summary>
    /// Opens a player stall in a city or on a dock now and then (0.70 booth finder needs stalls to find): puts up to
    /// <see cref="Articles"/> bag articles on sale ("StallSell 2 &lt;slot&gt; &lt;amount&gt; &lt;price&gt;") at a market-aware price, opens the
    /// stall ("StartStall 0 &lt;title&gt;") and stays for up to <see cref="Minutes"/>. When everything listed has sold it restocks
    /// from the bag (close, list, reopen) and closes when the bag has nothing left to offer. Prices learn: an article that sold
    /// out goes up 10 % next time, one that did not sell comes down 10 % (between 0.9 and 1.6 times its shop price). The first
    /// stall opens about a minute after the bot entered the world, the next ones every <see cref="IntervalMinutes"/>.
    /// </summary>
    public sealed class StallBehaviour : Behaviour
    {
        /// <summary>The stall window's own view (server ClientSession.StallView): listed articles with Amount and AmountStall (sold).</summary>
        public const int StallViewId = 14;

        private double _openedAt = double.NaN;
        private double _nextStall = double.NaN;
        private double _nextCheck;
        private bool _open;
        private bool _seenListing;
        private readonly Dictionary<string, double> _markup = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly HashSet<string> _listed = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _soldOut = new HashSet<string>(StringComparer.Ordinal);

        public double Minutes { get; set; } = 6;
        public double IntervalMinutes { get; set; } = 15;
        public int Articles { get; set; } = 2;
        /// <summary>Seconds before the first stall (tests shorten it).</summary>
        public double FirstDelay { get; set; } = 60;

        /// <summary>Price factor over the shop price per article (what the bot learned from its sales).</summary>
        public IReadOnlyDictionary<string, double> Markups => _markup;

        public override double Score(BotContext c)
        {
            if (_open) return 0.9;
            if (double.IsNaN(_nextStall)) _nextStall = c.Time + FirstDelay;
            if (c.Time < _nextStall || !c.See.OnLand || c.See.IsMoving || c.Orders.PartyLeader != null) return 0;
            if (c.See.SceneKind != SceneKind.City && c.See.SceneKind != SceneKind.Dock) return 0;
            return Wares(c).Any() ? 0.9 : 0;
        }

        /// <summary>What it may sell at a stall: never voyage provisions (MarketPriceRules, docs/market-prices.md).</summary>
        private static IEnumerable<ItemSlot> Wares(BotContext c)
            => c.See.BagAndMaterials.Where(i => i.Amount > 0 && i.Name.Length > 0 && !OpenVCO.Bots.Knowledge.MarketPriceRules.IsProvisionType(i.Text("GoodsType")));

        /// <summary>
        /// The asking price made lawful (MarketPriceRules.ClampAsk): never under what an NPC shop pays (half the base price),
        /// never over an NPC shop's price + the convenience premium when a shop sells the article.
        /// </summary>
        public static int Lawful(BotContext c, string item, int price)
        {
            int basePrice = c.Atlas.PriceOf(item);
            if (basePrice <= 0) return price;
            long npcSell = c.Atlas.Npcs.Any(npc => npc.Sells(item)) ? basePrice : 0;
            return (int)OpenVCO.Bots.Knowledge.MarketPriceRules.ClampAsk(price, OpenVCO.Bots.Knowledge.MarketPriceRules.NpcBuyBack(basePrice), npcSell);
        }

        public double Markup(string item) => _markup.TryGetValue(item, out double factor) ? factor : 1.25;

        /// <summary>Asking price: the shop's price (sell price shown, else the article's cost) times what the bot learned.</summary>
        public int PriceOf(ItemSlot item) => PriceOf(item, 0);

        /// <summary>Asking price: the article's base price (atlas, else what a shop showed or its cost) times the learned markup.</summary>
        public int PriceOf(ItemSlot item, int basePrice)
            => Math.Max(10, (int)(Math.Max(10, basePrice > 0 ? basePrice : Math.Max(item.ShowPrice, item.Cost)) * Markup(item.Name)));

        public override void Start(BotContext c)
        {
            if (_open) return;
            Open(c);
        }

        private int List(BotContext c)
        {
            int listed = 0;
            _listed.Clear();
            foreach (ItemSlot item in Wares(c).Take(Articles))
            {
                c.Client.Command($"StallSell {item.View} {item.Index} {item.Amount} {Lawful(c, item.Name, PriceOf(item, c.Atlas.PriceOf(item.Name)))}");
                _listed.Add(item.Name);
                listed++;
            }
            return listed;
        }

        private void Open(BotContext c)
        {
            int listed = List(c);
            c.Client.Command("StartStall 0 " + (c.See.Name + "'s wares").Replace(' ', '\u0003'));
            _open = listed > 0;
            _seenListing = false;
            _openedAt = c.Time;
            _nextCheck = c.Time + 3;
            if (_open) c.Stats.StallsOpened++;
            c.Log($"opens a stall with {listed} article(s): {string.Join(", ", _listed)}");
        }

        /// <summary>Articles in the stall view and how many of each sold.</summary>
        private static List<(string Name, int Amount, int Sold)> Listing(BotContext c)
        {
            var list = new List<(string, int, int)>();
            ItemView? view = c.World.View(StallViewId);
            if (view == null) return list;
            foreach (Dictionary<string, object> item in view.Items.Values)
            {
                int Number(string key) => item.TryGetValue(key, out object? value) ? Convert.ToInt32(value, CultureInfo.InvariantCulture) : 0;
                string name = item.TryGetValue("Name", out object? n) ? Convert.ToString(n, CultureInfo.InvariantCulture) ?? "" : "";
                list.Add((name, Number("Amount"), Number("AmountStall")));
            }
            return list;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (!_open) return BehaviourResult.Failed;
            if (!c.See.OnLand) { Close(c); return BehaviourResult.Done; }
            if (c.Time >= _nextCheck)
            {
                _nextCheck = c.Time + 3;
                List<(string Name, int Amount, int Sold)> listing = Listing(c);
                foreach ((string name, int amount, int sold) in listing)
                    if (sold > 0 && sold >= amount && _soldOut.Add(name)) c.Stats.StallSales++;
                if (listing.Count > 0) _seenListing = true;
                // Sold out: the stall view showed articles and now every one is sold (or gone). A view that has not arrived yet
                // is not an empty stall.
                bool allSold = _seenListing && (listing.Count == 0 || listing.All(l => l.Sold >= l.Amount));
                if (allSold)
                {
                    Close(c);
                    if (Wares(c).Any() && c.Time - _openedAt < Minutes * 60)
                    {
                        c.Log("sold out: restocking");
                        Open(c);
                        return BehaviourResult.Running;
                    }
                    return BehaviourResult.Done;
                }
            }
            if (c.Time - _openedAt < Minutes * 60) return BehaviourResult.Running;
            Close(c);
            return BehaviourResult.Done;
        }

        public override void Stop(BotContext c)
        {
            if (_open) Close(c);
        }

        private void Close(BotContext c)
        {
            foreach (string name in _listed)
            {
                double factor = Markup(name);
                _markup[name] = _soldOut.Contains(name) ? Math.Min(1.6, factor + 0.1) : Math.Max(0.9, factor - 0.1);
            }
            _soldOut.Clear();
            c.Client.Command("StopStall");
            _open = false;
            _nextStall = c.Time + IntervalMinutes * 60;
            c.Log("closes the stall");
        }
    }
}
