using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Perception;
using OpenVCO.Bots.Personas;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// Rebuilds the flagship one level at a shipwright, as a player does in the rebuild window (the server applies the same
    /// rules to everyone, ClientSession.RebuildShip): in a port with a shipyard, now and then, it opens "Rebuild my ship",
    /// picks the offer of its class (<see cref="ShipClasses"/>: traders merchant ships, sea fighters battle ships, explorers
    /// adventure ships; Memory[<see cref="ClassKey"/>] when the population chose it), reads the requirement lines
    /// (RebuildShipNeed) and, when only materials are missing and its silver covers them and the fee, buys what the yard sells
    /// (level 1 timber and metal from the supply list at the smith's BBO price; anything else the yard's item tab sells) and rebuilds.
    /// The yard's timber and metal are dear (Pig Iron 2,000 against a 90 base): materials in the bag (gathered, or bought
    /// from players) count, and until then the bot saves. Anything else missing
    /// (Voyage or the class's ship attribute too low, silver short, materials no yard sells, another port's yard) waits for
    /// the next look: the bot saves, sails and fights on.
    /// </summary>
    public sealed class ShipRebuildBehaviour : ErrandBehaviour
    {
        /// <summary>Memory key of the ship class (int, ShipClasses) the bot rebuilds towards.</summary>
        public const string ClassKey = "Ship.Class";

        /// <summary>Memory key of the next rebuild's timber and metal the bot makes itself (Dictionary item key -> count still
        /// missing): set when the yard does not sell them or the silver does not cover them; GatherBehaviour learns and trains
        /// the gathering skill and gathers the raw ore and logs, CraftBehaviour smelts and saws them.</summary>
        public const string NeedsKey = "Ship.Needs";

        // ClientSession FleetOption: the fleet menu's "Rebuild my ship", "Buy dyes and shipbuilding materials", first supply
        private const int RebuildOption = 243, SuppliesOption = 245;
        // the page "Rebuild and refit" with the lines "Fit a Level N Mast (+3 % ...)" and "... Helm", open to who carries the part
        private const int RefitOption = 240, FitMastOption = 248, FitHelmOption = 249;
        // ClientSession ShipyardOption.Buy: the shipyard window (cannons, the item tab with mines and nets, ammunition, ships)
        private const int YardShopOption = 120;
        /// <summary>The rebuild offers (SeaPackets.RebuildView).</summary>
        public const int RebuildView = 28;

        private enum Stage { Open, Query, Needs, Supplies, Parts, Rebuild, Result, Refit }

        private readonly string _persona;
        private Stage _stage;
        private int _offer;
        private double _sentAt, _nextLook = double.NegativeInfinity;
        private int _rounds, _fitted;
        private readonly List<(string Name, string Key, int Count)> _shopping = new List<(string, string, int)>();

        public ShipRebuildBehaviour(string persona = "") => _persona = persona;

        /// <summary>Seconds between two looks at the rebuild window (a player checks now and then, not at every visit).</summary>
        public double LookEvery { get; set; } = 1800;

        /// <summary>Silver below which it does not bother (the first rebuild costs 500 plus its materials).</summary>
        public int MinSilver { get; set; } = 500;

        public override double Score(BotContext c)
        {
            if (!c.See.OnLand) return 0;
            // a look under way keeps its score (Start already set the next look): otherwise anything else the bot wants
            // interrupts the walk to the shipwright, and the yard is never reached unless the bot stands beside it
            if (ErrandNpc != null) return 0.35;
            if (c.Time < _nextLook || c.See.Money < MinSilver) return 0;
            return Yard(c) != null ? 0.35 : 0;
        }

        public override void Start(BotContext c)
        {
            _nextLook = c.Time + LookEvery;
            _stage = Stage.Open;
            _rounds = _fitted = 0;
            _shopping.Clear();
            AtlasNpc? yard = Yard(c);
            if (yard != null) BeginErrand(yard);
        }

        /// <summary>The ship class this bot rebuilds towards.</summary>
        public int ShipClass(BotContext c)
            => c.Memory.TryGetValue(ClassKey, out object? value) && value is int kind ? kind : ShipClasses.ForPersona(_persona, StableSeed(c.Name));

        private static int StableSeed(string name)
        {
            unchecked
            {
                int hash = (int)2166136261;
                foreach (char ch in name) hash = (hash ^ ch) * 16777619;
                return hash;
            }
        }

        /// <summary>A shipwright in this port (the town and its dock).</summary>
        private static AtlasNpc? Yard(BotContext c)
        {
            int port = WorldAtlas.PortOf(c.See.SceneId);
            return NearestNpc(c, npc => npc.Shop.ContainsKey(ViewId.Shipyard) && WorldAtlas.PortOf(npc.Scene) == port);
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (ErrandNpc == null) return BehaviourResult.Failed;
            switch (_stage)
            {
                case Stage.Open:
                {
                    BehaviourResult open = Errand(c, visit => RebuildOption, () => c.See.Items(RebuildView).Any());
                    if (open != BehaviourResult.Done) return open == BehaviourResult.Failed ? Finish(c, "the yard has no rebuild for this ship here") : open;
                    int kind = ShipClass(c);
                    // the yard lists every level it rebuilds; only the flagship's next one can be done
                    int next = (c.See.Items(ViewId.Ship).FirstOrDefault(slot => slot.Index == 1)?.Number("Level", 0) ?? 0) + 1;
                    ItemSlot? offer = c.See.Items(RebuildView).FirstOrDefault(slot => slot.Number("ShipKind", -1) == kind && slot.Number("Level", 0) == next);
                    if (offer == null) return Finish(c, $"no {ShipClasses.Name(kind)} ship offered");
                    _offer = offer.Index;
                    _stage = Stage.Query;
                    return BehaviourResult.Running;
                }
                case Stage.Query:
                    _sentAt = c.Time;
                    c.Client.Command("QueryRebuildShip 0 " + _offer.ToString(CultureInfo.InvariantCulture));
                    _stage = Stage.Needs;
                    return BehaviourResult.Running;
                case Stage.Needs:
                    if (c.See.RebuildNeedsAt < _sentAt) return c.Time - _sentAt > 6 ? Finish(c, "no answer from the shipwright") : BehaviourResult.Running;
                    return Weigh(c);
                case Stage.Supplies:
                    return BuySupplies(c);
                case Stage.Parts:
                    return BuyParts(c);
                case Stage.Rebuild:
                    _sentAt = c.Time;
                    c.Client.Command("RebuildShip 0 " + _offer.ToString(CultureInfo.InvariantCulture));
                    _stage = Stage.Result;
                    return BehaviourResult.Running;
                case Stage.Refit:
                    return Refit(c);
                default:
                {
                    if (c.See.RebuildResultAt < _sentAt) return c.Time - _sentAt > 6 ? Finish(c, "no rebuild answer") : BehaviourResult.Running;
                    bool rebuilt = c.See.RebuildResult.IndexOf(" is done. Her new type: ", StringComparison.Ordinal) >= 0;
                    if (rebuilt) c.Stats.ShipsRebuilt++;
                    return Finish(c, c.See.RebuildResult);
                }
            }
        }

        /// <summary>
        /// Reads the requirement lines: all met -> rebuild; only materials missing, the yard sells them and the silver covers
        /// them and the fee -> buy them, then look again; anything else -> wait.
        /// </summary>
        private BehaviourResult Weigh(BotContext c)
        {
            List<string> missing = c.See.RebuildNeeds.Where(line => line.StartsWith("-", StringComparison.Ordinal)).Select(line => line.Substring(1)).ToList();
            if (missing.Count == 0)
            {
                c.Memory.Remove(NeedsKey);
                _stage = Stage.Rebuild;
                return BehaviourResult.Running;
            }
            if (_rounds >= 2) return Finish(c, "still missing " + string.Join(", ", missing));
            int fee = c.See.RebuildNeeds.Select(line => line.Substring(1)).Where(text => text.EndsWith(" silver coins", StringComparison.Ordinal))
                .Select(text => int.TryParse(text.Split(' ')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int silver) ? silver : 0).FirstOrDefault();
            _shopping.Clear();
            long cost = 0;
            foreach (string text in missing)
            {
                // "2 x Level 1 Timber (0)": a material; anything else (skills, attribute, silver, port) is not for sale
                int x = text.IndexOf(" x ", StringComparison.Ordinal);
                int open = text.LastIndexOf(" (", StringComparison.Ordinal);
                if (x <= 0 || open <= x
                    || !int.TryParse(text.Substring(0, x), NumberStyles.Integer, CultureInfo.InvariantCulture, out int count)
                    || !int.TryParse(text.Substring(open + 2).TrimEnd(')'), NumberStyles.Integer, CultureInfo.InvariantCulture, out int have))
                    return Finish(c, "waiting: " + text);
                string name = text.Substring(x + 3, open - x - 3);
                string key = c.Atlas.ItemKey(name);
                // what the yard charges (timber and metal at the smith's BBO price, far over the gatherers' auction lots: a
                // player-like bot that gathered or bought them cheaper has them in the bag already); unknown: the shelf tells
                int price = Math.Max(0, c.Atlas.ShopPriceOf(key));
                _shopping.Add((name, key, count - have));
                cost += (long)price * (count - have);
            }
            if (c.See.Money < fee + cost)
            {
                // short of silver: what the gathering skills make, the bot gathers and processes itself meanwhile
                return Finish(c, NoteNeeds(c) ? $"gathering for the rebuild ({fee} + about {cost} for materials at the yard)"
                    : $"saving for the rebuild ({fee} + about {cost} for materials)");
            }
            _rounds++;
            _stage = Stage.Supplies;
            _sentAt = 0;
            return BehaviourResult.Running;
        }

        /// <summary>The supply list (timber and metal of level 1): one article a click, the list comes back after each.</summary>
        private BehaviourResult BuySupplies(BotContext c)
        {
            NpcDialogueMessage? dialogue = c.World.Dialogue;
            if (_sentAt <= 0)
            {
                c.Client.ChooseOption(ErrandNpc!.Id, SuppliesOption);
                _sentAt = c.Time;
                return BehaviourResult.Running;
            }
            if (c.Time - _sentAt < 0.6) return BehaviourResult.Running;
            for (int i = 0; i < _shopping.Count; i++)
            {
                (string name, string key, int count) = _shopping[i];
                if (count <= 0) continue;
                if (dialogue == null || dialogue.ObjectId != ErrandNpc!.Id) break;
                int option = 0;
                foreach (DialogueLine line in dialogue.Entries)
                    if (line.Type == DialogueEntry.Option && line.Text.StartsWith(name + " (", StringComparison.OrdinalIgnoreCase)) option = line.Number;
                if (option <= 0) continue;
                c.Client.ChooseOption(ErrandNpc.Id, option);
                c.Stats.ShipMaterialsBought++;
                _shopping[i] = (name, key, count - 1);
                _sentAt = c.Time;
                return BehaviourResult.Running;
            }
            _stage = Stage.Parts;
            _sentAt = 0;
            return BehaviourResult.Running;
        }

        /// <summary>What is left from the yard's item tab (since rc10 no rebuild asks for a mast or helm, which no yard sells).</summary>
        private BehaviourResult BuyParts(BotContext c)
        {
            if (_shopping.All(item => item.Count <= 0)) return Reopen(c);
            if (_sentAt <= 0)
            {
                c.Client.ChooseOption(ErrandNpc!.Id, YardShopOption);
                _sentAt = c.Time;
                return BehaviourResult.Running;
            }
            // the item tab is view 17, sent after the equipment shelf
            if (!c.See.Items(ViewId.ShopItem).Any()) return c.Time - _sentAt > 6 ? Finish(c, "the shipyard's item tab did not open") : BehaviourResult.Running;
            for (int i = 0; i < _shopping.Count; i++)
            {
                (string name, string key, int count) = _shopping[i];
                if (count <= 0) continue;
                // the shelf's article of that name (the namelist gives some names to several keys)
                IReadOnlyList<string> keys = c.Atlas.KeysNamed(name);
                ItemSlot? slot = Shopping.Shelves(c).FirstOrDefault(s => s.Name == key || keys.Contains(s.Name));
                int bought = slot != null ? Shopping.Buy(c, slot.Name, count) : 0;
                if (bought <= 0)
                    return NoteNeeds(c) ? Finish(c, $"the yard does not sell {name}: gathering it") : Finish(c, $"the yard does not sell {name} ({string.Join(", ", Shopping.ShelfViews.Where(v => c.World.View(v) != null).Select(v => $"view {v}: {c.See.Items(v).Count()}"))})");
                c.Stats.ShipMaterialsBought += bought;
                _shopping[i] = (name, key, count - bought);
            }
            return Reopen(c);
        }

        /// <summary>
        /// Notes the missing timber and metal a gathering skill makes (WorldAtlas.ProcessOf) as the bot's own work
        /// (<see cref="NeedsKey"/>) and reserves them and their raw ore and logs against selling. True when there is any.
        /// </summary>
        private bool NoteNeeds(BotContext c)
        {
            var needs = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach ((string name, string key, int count) in _shopping)
                if (count > 0 && c.Atlas.ProcessOf(key) != null) needs[key] = count + c.See.CountOf(key); // the total the rebuild takes
            if (needs.Count == 0) return false;
            c.Memory[NeedsKey] = needs;
            if (!(c.Memory.TryGetValue(SellLootBehaviour.ReservedKey, out object? value) && value is HashSet<string> reserved))
                c.Memory[SellLootBehaviour.ReservedKey] = reserved = new HashSet<string>();
            foreach (string key in needs.Keys)
            {
                reserved.Add(key);
                foreach ((string input, int _) in c.Atlas.ProcessOf(key)!.Inputs) reserved.Add(input);
            }
            return true;
        }

        /// <summary>The noted ship materials (<see cref="NeedsKey"/>) the bag does not hold enough of yet: item key -> total.</summary>
        public static Dictionary<string, int> OpenNeeds(BotContext c)
            => c.Memory.TryGetValue(NeedsKey, out object? value) && value is Dictionary<string, int> needs
                ? needs.Where(pair => c.See.CountOf(pair.Key) < pair.Value).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal)
                : new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>The gathering skills that make the open ship needs (Lumber, Mining).</summary>
        public static HashSet<string> NeedSkills(BotContext c)
            => new HashSet<string>(OpenNeeds(c).Keys.Select(key => c.Atlas.ProcessOf(key)?.Skill ?? "").Where(skill => skill.Length > 0));

        /// <summary>Materials bought: open the rebuild window again and read the requirements anew.</summary>
        private BehaviourResult Reopen(BotContext c)
        {
            c.Client.ChooseOption(ErrandNpc!.Id, RebuildOption);
            _stage = Stage.Query;
            return BehaviourResult.Running;
        }

        /// <summary>The look at the rebuild is over: before leaving, a carried mast and helm of the ship's level are fitted, free
        /// of charge, as a player has them fitted.</summary>
        private BehaviourResult Finish(BotContext c, string why)
        {
            c.Log("rebuild: " + why);
            _stage = Stage.Refit;
            _sentAt = 0;
            return CarriesPart(c) ? BehaviourResult.Running : Leave(c);
        }

        private static bool CarriesPart(BotContext c) => c.See.Bag.Any(slot => slot.Amount > 0 && slot.Text("GoodsType") == "Ship Part");

        private BehaviourResult Refit(BotContext c)
        {
            if (ErrandNpc == null) return BehaviourResult.Done;
            if (_sentAt <= 0)
            {
                c.Client.ChooseOption(ErrandNpc.Id, RefitOption);
                _sentAt = c.Time;
                return BehaviourResult.Running;
            }
            if (c.Time - _sentAt < 1) return BehaviourResult.Running;
            NpcDialogueMessage? page = c.World.Dialogue;
            int option = 0;
            // a line that says why not ends with the reason, not with the gain in brackets
            if (_fitted < 2 && page != null && page.ObjectId == ErrandNpc.Id)
                foreach (DialogueLine line in page.Entries)
                    if (option == 0 && line.Type == DialogueEntry.Option && (line.Number == FitMastOption || line.Number == FitHelmOption)
                        && line.Text.EndsWith(")", StringComparison.Ordinal)) option = line.Number;
            if (option == 0) return Leave(c);
            c.Client.ChooseOption(ErrandNpc.Id, option);
            c.Log(option == FitMastOption ? "has a mast fitted" : "has a helm fitted");
            _fitted++;
            _sentAt = c.Time;
            return BehaviourResult.Running;
        }

        /// <summary>Ends the visit (a look that finds nothing to do is not a failure: the next one comes after LookEvery).</summary>
        private BehaviourResult Leave(BotContext c)
        {
            if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
            EndErrand();
            return BehaviourResult.Done;
        }
    }
}
