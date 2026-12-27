using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Perception;
using OpenVCO.Client.World;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>A piece of its profession's outfit the bot would buy now, and who sells it.</summary>
    public sealed class OutfitWish
    {
        public OutfitWish(string item, int price, IReadOnlyList<int> vendors)
        {
            Item = item;
            Price = price;
            Vendors = vendors;
        }

        public string Item { get; }
        public int Price { get; }
        public IReadOnlyList<int> Vendors { get; }
    }

    /// <summary>
    /// Buys the outfit of its own profession and puts it on, when the merchants sell them (the server's optional
    /// World.OutfitVendors, docs/outfit-vendors.md). What it wants and can spare is the host's answer (BotContext.NextOutfit: the rule of
    /// the simulated captains); without the option there is never one. It looks now and then, only at merchants of the city it is
    /// in anyway, and with a low score, so its work comes first.
    /// </summary>
    public sealed class OutfitBehaviour : ErrandBehaviour
    {
        private enum Stage { Shop, Bought, Worn }

        private Stage _stage;
        private OutfitWish? _wish;
        private string _replaced = "";
        private double _since, _nextLook = -1, _lookEvery = 300;

        /// <summary>Seconds between two looks.</summary>
        public double LookEvery
        {
            get => _lookEvery;
            set { _lookEvery = value; _nextLook = -1; }
        }

        public override double Score(BotContext c)
        {
            if (c.NextOutfit == null || !c.See.OnLand) return 0;
            if (ErrandNpc != null) return 0.35; // under way: keep at it unless something better comes up
            if (_nextLook < 0) _nextLook = c.Time + LookEvery * (0.1 + 0.4 * c.Random.NextDouble()); // not the moment it arrives
            if (c.Time < _nextLook) return 0;
            _nextLook = c.Time + LookEvery;
            _wish = c.NextOutfit();
            if (_wish == null || Merchant(c, _wish) == null) return 0;
            _nextLook = c.Time; // offered until something else has kept it from going
            return 0.35;
        }

        private static AtlasNpc? Merchant(BotContext c, OutfitWish wish)
        {
            int port = WorldAtlas.PortOf(c.See.SceneId);
            return NearestNpc(c, npc => WorldAtlas.PortOf(npc.Scene) == port && wish.Vendors.Contains(npc.Id));
        }

        public override void Start(BotContext c)
        {
            _nextLook = c.Time + LookEvery;
            _stage = Stage.Shop;
            if (_wish != null && Merchant(c, _wish) is { } merchant) BeginErrand(merchant);
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (ErrandNpc == null || _wish == null) return BehaviourResult.Failed;
            string item = _wish.Item;
            switch (_stage)
            {
                case Stage.Shop:
                {
                    BehaviourResult open = Errand(c, TradeOption, () => Shopping.Find(c, item) != null);
                    if (open != BehaviourResult.Done) return open;
                    // the price on the shelf counts, not the one it had in mind
                    if (Shopping.Price(c, item) > _wish.Price || Shopping.Buy(c, item, 1) == 0) return Leave(c, BehaviourResult.Failed);
                    _since = c.Time;
                    _stage = Stage.Bought;
                    return BehaviourResult.Running;
                }
                case Stage.Bought:
                {
                    if (Gear.CarriedPiece(c, item) is { } piece)
                    {
                        int kind = piece.Number("Kind");
                        string before = c.See.Worn.FirstOrDefault(slot => slot.Number("Kind") == kind)?.Name ?? "";
                        if (Gear.PutOn(c, piece))
                        {
                            _replaced = before;
                            _since = c.Time;
                            _stage = Stage.Worn;
                        }
                    }
                    return c.Time - _since > 10 ? Leave(c, BehaviourResult.Failed) : BehaviourResult.Running;
                }
                default:
                {
                    if (!c.See.Worn.Any(slot => slot.Name == item)) return c.Time - _since > 10 ? Leave(c, BehaviourResult.Failed) : BehaviourResult.Running;
                    c.Log("wears " + item);
                    // the old piece goes to the same merchant, as the simulated captains do it
                    if (_replaced.Length > 0 && Gear.CarriedPiece(c, _replaced) is { } old) Shopping.Sell(c, old, 1);
                    return Leave(c, BehaviourResult.Done);
                }
            }
        }

        private BehaviourResult Leave(BotContext c, BehaviourResult result)
        {
            CloseDialogue(c, ErrandNpc!.Id);
            EndErrand();
            return result;
        }
    }
}
