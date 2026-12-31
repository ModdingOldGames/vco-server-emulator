using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Perception;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// A bag past <see cref="HeavyShare"/> of the load the character runs with (the server makes it walk past 90 %), or one
    /// with <see cref="CrowdedSlots"/> free slots or fewer that holds odd finds: the bot
    /// puts its most valuable articles up at the auction house (a bank clerk's consignment window), sells what a shop buys
    /// and stores the rest at its warehouse, until the load is down to <see cref="UnloadTo"/>. Tools and healing articles
    /// stay in the bag; the crafting materials other behaviours reserved go to the warehouse, not the shop. When the bag stays
    /// heavy (only kept articles left) the bot leaves it alone for <see cref="RetrySeconds"/>.
    /// </summary>
    public sealed class UnloadBehaviour : ErrandBehaviour
    {
        public const string RestUntilKey = "unload-rest-until";
        public const int AuctionOption = 652;
        public const int AuctionConsignView = 40;

        public float HeavyShare { get; set; } = 0.75f;
        public float UnloadTo { get; set; } = 0.5f;
        /// <summary>Articles worth at least this much (atlas base price x amount) go to the auction house.</summary>
        public int AuctionValue { get; set; } = 1000;
        public int MaxLots { get; set; } = 3;
        public double RetrySeconds { get; set; } = 900;

        private enum Stage { Auction, Sell, Store }
        private Stage _stage;
        private double _next, _openedAt;
        private readonly Queue<string> _lots = new Queue<string>();
        private string _consigned = "";
        private int _listed, _sold, _stored;
        /// <summary>Set when the work is done: the final load is read after the server's updates have landed.</summary>
        private double _settleUntil;

        public string Status { get; private set; } = "";

        public static float Share(BotContext c)
        {
            int max = c.See.Self.Int("LoadMax");
            return max > 0 ? c.See.Self.Int("Load") / (float)max : 0f;
        }

        public override double Score(BotContext c)
        {
            // a party member stays with its leader (as the stall behaviours do): a summoned bot no longer walks off to unload
            if (!c.See.OnLand || c.See.UnderAttack || c.Orders.PartyLeader != null) return 0;
            if (c.Memory.TryGetValue(RestUntilKey, out object? until) && until is double u && c.Time < u) return 0;
            return Share(c) >= HeavyShare || Crowded(c) || HoldCatch(c, HeavyShare).Count > 0 ? 1.0 : 0;
        }

        /// <summary>The catch in the ship's hold (its Article page, server ClientSession.FishHold) while the hold is past
        /// &lt;paramref name="share"/&gt; of its load: sold or stored like the bag's finds, so a fishing bot still sells its fish.</summary>
        private static List<ItemSlot> HoldCatch(BotContext c, float share)
        {
            if (c.See.HoldShare < share) return new List<ItemSlot>();
            HashSet<string> reserved = Reserved(c);
            return Spare(c).Where(s => s.View == ViewId.ShipArticle && !reserved.Contains(s.Name)).ToList();
        }

        /// <summary>A bag tab with this few free slots (of 18) is unloaded however light it is; until this many are free.</summary>
        public int CrowdedSlots { get; set; } = 2;
        public int RoomySlots { get; set; } = 6;

        /// <summary>Articles that may leave a bag tab short of <paramref name="free"/> slots: spare, and not reserved (the open
        /// quests' articles, craft and ship materials). Empty when every tab has room or holds only what the bot keeps.</summary>
        private static List<ItemSlot> OddFinds(BotContext c, int free)
        {
            HashSet<string> reserved = Reserved(c);
            return Spare(c).Where(s => (s.View == ViewId.BagItems && c.See.BagFree < free || s.View == ViewId.BagArticle && c.See.ArticleFree < free)
                                       && !reserved.Contains(s.Name)).ToList();
        }

        /// <summary>Findings on their way to the identifier (AppraiseBehaviour) are not sold first.</summary>
        private bool Crowded(BotContext c) => !(c.Memory.TryGetValue(AppraiseBehaviour.PendingKey, out object? pending) && pending is true)
            && OddFinds(c, CrowdedSlots + 1).Count > 0;

        /// <summary>Nothing left to do: light enough, and room in the tabs or nothing in them to part with.</summary>
        private bool Unloaded(BotContext c) => Share(c) <= UnloadTo && OddFinds(c, RoomySlots).Count == 0 && HoldCatch(c, UnloadTo + 0.001f).Count == 0;

        private static HashSet<string> Reserved(BotContext c)
            => c.Memory.TryGetValue(SellLootBehaviour.ReservedKey, out object? value) && value is HashSet<string> set ? set : new HashSet<string>();

        private static HashSet<string> Tools(BotContext c) => new HashSet<string>(c.Atlas.Nodes.SelectMany(n => n.Tools));

        /// <summary>Bag and spare-gear stacks the bot may part with: not its tools, not what heals (potions, provisions),
        /// not a pet's whistle, not treasure maps and their pieces.</summary>
        private static List<ItemSlot> Spare(BotContext c)
        {
            HashSet<string> tools = Tools(c);
            return c.See.BagAndMaterials.Concat(c.See.GearBag).Concat(c.See.ShipArticle.Where(IsCatch))
                .Where(slot => slot.Name.Length > 0 && !tools.Contains(slot.Name) && !c.Atlas.Restores(slot.Name)
                               && !slot.Name.StartsWith("IDName_call", StringComparison.Ordinal) && !OpenVCO.Protocol.MapPieces.Any(slot.Name)
                               && Array.IndexOf(TreasureHuntBehaviour.MapItems, slot.Name) < 0
                               && !OpenVCO.Bots.Knowledge.MarketPriceRules.IsProvisionType(slot.Text("GoodsType"))).ToList();
        }

        /// <summary>A stack of the ship's Article page that is a catch: a material or trade goods (not provisions, gear or chests).</summary>
        private static bool IsCatch(ItemSlot slot) => slot.Text("GoodsType") is "Material" or "Trade Goods";

        private static int Weight(ItemSlot slot) => Math.Max(1, slot.Number("Weight", 1)) * Math.Max(1, slot.Amount);

        public override void Start(BotContext c)
        {
            _listed = _sold = _stored = 0;
            _settleUntil = 0;
            _consigned = "";
            _lots.Clear();
            HashSet<string> reserved = Reserved(c);
            foreach (ItemSlot slot in Spare(c).Where(s => (s.View == ViewId.BagItems || s.View == ViewId.BagArticle) && !reserved.Contains(s.Name))
                         .Select(s => (Slot: s, Value: (long)c.Atlas.PriceOf(s.Name) * s.Amount))
                         .Where(x => x.Value >= AuctionValue).OrderByDescending(x => x.Value).Take(MaxLots).Select(x => x.Slot))
                _lots.Enqueue(slot.Name);
            AtlasNpc? clerk = _lots.Count > 0 ? NearestNpc(c, npc => npc.Options.Contains("Bank")) : null;
            if (clerk != null) Begin(c, Stage.Auction, clerk, "Putting articles up at the auction house");
            else BeginSell(c);
        }

        private void Begin(BotContext c, Stage stage, AtlasNpc npc, string status)
        {
            _stage = stage;
            _next = 0;
            _openedAt = 0;
            Status = status;
            BeginErrand(npc);
            c.Log("unload: " + status + " (" + npc.Name + ")");
        }

        private void BeginSell(BotContext c)
        {
            HashSet<string> reserved = Reserved(c);
            AtlasNpc? shop = Spare(c).Any(s => !reserved.Contains(s.Name))
                ? NearestNpc(c, npc => npc.Shop.Keys.Any(view => view != ViewId.TradeGoods && npc.Shop[view].Count > 0)) : null;
            if (shop != null) Begin(c, Stage.Sell, shop, "Selling articles");
            else BeginStore(c);
        }

        private bool BeginStore(BotContext c)
        {
            AtlasNpc? keeper = !Unloaded(c) && Spare(c).Count > 0 ? NearestNpc(c, npc => npc.Options.Contains("Warehouse")) : null;
            if (keeper == null) return false;
            Begin(c, Stage.Store, keeper, "Storing articles at the warehouse");
            return true;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (_settleUntil > 0) return c.Time < _settleUntil ? BehaviourResult.Running : Finish(c);
            if (ErrandNpc == null) return Settle(c);
            switch (_stage)
            {
                case Stage.Auction: return TickAuction(c);
                case Stage.Sell: return TickSell(c);
                default: return TickStore(c);
            }
        }

        private BehaviourResult Next(BotContext c, Stage after)
        {
            if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
            EndErrand();
            if (Unloaded(c)) return Settle(c);
            if (after == Stage.Auction) BeginSell(c);
            else if (after == Stage.Sell) { if (!BeginStore(c)) return Settle(c); }
            else return Settle(c);
            return BehaviourResult.Running;
        }

        private BehaviourResult Settle(BotContext c)
        {
            EndErrand();
            _settleUntil = c.Time + 2.0;
            return BehaviourResult.Running;
        }

        private BehaviourResult TickAuction(BotContext c)
        {
            if (_openedAt <= 0)
            {
                BehaviourResult r = Errand(c, visit => AuctionOption, () => c.World.View(AuctionConsignView) != null);
                if (r == BehaviourResult.Failed) return Next(c, Stage.Auction);
                if (r == BehaviourResult.Done) _openedAt = c.Time;
                return BehaviourResult.Running;
            }
            if (c.Time < _next) return BehaviourResult.Running;
            _next = c.Time + 1.0;
            if (_consigned.Length > 0)
            {
                // the article sits in the consignment slot: put it up at a little over its base price (24 hours)
                string item = _consigned;
                _consigned = "";
                if (c.See.Items(AuctionConsignView).Any(s => s.Name == item))
                {
                    int price = StallBehaviour.Lawful(c, item, Math.Max(1, c.Atlas.PriceOf(item) * 6 / 5));
                    c.Client.Command("AskPostSellSell 3 " + price.ToString(CultureInfo.InvariantCulture) + " 24");
                    _listed++;
                }
                return BehaviourResult.Running;
            }
            while (_lots.Count > 0 && c.Time - _openedAt < 30)
            {
                string item = _lots.Dequeue();
                ItemSlot? slot = c.See.BagAndMaterials.FirstOrDefault(s => s.Name == item);
                if (slot == null) continue;
                c.Client.Command("AskPostSellPut " + slot.View.ToString(CultureInfo.InvariantCulture) + " " + slot.Index.ToString(CultureInfo.InvariantCulture));
                _consigned = item;
                return BehaviourResult.Running;
            }
            c.Client.Command("AskPostSellClose");
            return Next(c, Stage.Auction);
        }

        private BehaviourResult TickSell(BotContext c)
        {
            if (_openedAt <= 0)
            {
                BehaviourResult r = Errand(c, TradeOption, () => Shopping.AnyShelfOpen(c));
                if (r == BehaviourResult.Failed) return Next(c, Stage.Sell);
                if (r == BehaviourResult.Done) { _openedAt = c.Time; _next = c.Time + 0.5; }
                return BehaviourResult.Running;
            }
            if (c.Time < _next) return BehaviourResult.Running;
            HashSet<string> reserved = Reserved(c);
            foreach (ItemSlot slot in (Share(c) > UnloadTo ? Spare(c) : OddFinds(c, RoomySlots)).Concat(HoldCatch(c, UnloadTo + 0.001f)).GroupBy(s => (s.View, s.Index)).Select(g => g.First()).Where(s => !reserved.Contains(s.Name) && s.ShowPrice > 0).OrderByDescending(Weight))
                if (Shopping.Sell(c, slot)) _sold++;
            // let the sales land (load, silver) before deciding on the warehouse
            if (c.Time - _openedAt > 2.5) return Next(c, Stage.Sell);
            _next = c.Time + 3.0;
            return BehaviourResult.Running;
        }

        private BehaviourResult TickStore(BotContext c)
        {
            if (_openedAt <= 0)
            {
                BehaviourResult r = Errand(c, visit => (int)DialogueAction.Warehouse, () => c.World.View(ViewId.Warehouse) != null);
                if (r == BehaviourResult.Failed) return Next(c, Stage.Store);
                if (r == BehaviourResult.Done) _openedAt = c.Time;
                return BehaviourResult.Running;
            }
            if (c.Time < _next) return BehaviourResult.Running;
            _next = c.Time + 0.5;
            if (Unloaded(c) || c.Time - _openedAt > 30) return Next(c, Stage.Store);
            // light but short of slots: only the odd finds move, the reserved materials stay at hand
            ItemSlot? stack = (Share(c) > UnloadTo ? Spare(c).Where(s => s.View != ViewId.ShipArticle) : OddFinds(c, RoomySlots)).Concat(HoldCatch(c, UnloadTo + 0.001f))
                .Where(s => s.View == ViewId.BagItems || s.View == ViewId.BagArticle || s.View == ViewId.ShipArticle).OrderByDescending(Weight).FirstOrDefault();
            if (stack == null) return Next(c, Stage.Store);
            c.Client.Command(TextCommands.Select(stack.View, 0, stack.Index));
            _stored++;
            return BehaviourResult.Running;
        }

        private BehaviourResult Finish(BotContext c)
        {
            EndErrand();
            float share = Share(c);
            if (share >= HeavyShare || Crowded(c)) c.Memory[RestUntilKey] = c.Time + RetrySeconds;
            Status = "";
            c.Log("unload: " + _listed + " lot(s), " + _sold + " sale(s), " + _stored + " stored; load " + (share * 100).ToString("F0", CultureInfo.InvariantCulture) + " %");
            return BehaviourResult.Done;
        }
    }
}
