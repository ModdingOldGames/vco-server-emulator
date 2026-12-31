using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Autopilot
{
    /// <summary>
    /// Uses potions, repair items and sailor items by the supply rules (the 0.70 auto play's Recovery page): when the watched
    /// value is below the rule's cordon, the selected medicine (else the first item of the rule's list the bag holds) is used,
    /// one item per rule per interval; first aid has no interval, Special State and Other have no cordon and are used once
    /// per interval. The server paces medicine with its own item cooling too.
    /// [RE: UILogic_Main 0.70 dlgAutoPlay, recovery check 0x10110c60 on the 1.2 s tick 0x10110a90] The original compares
    /// absolute values (HP points, durability points, wounded sailors) with the cordon; OpenVCO uses percentages.
    /// </summary>
    public sealed class Supplies
    {
        private readonly Dictionary<SupplyKind, double> _next = new Dictionary<SupplyKind, double>();

        /// <summary>The last item used ("Hp IDName... at 42 %"), for status lines and tests.</summary>
        public string LastUsed { get; private set; } = "";
        public int Used { get; private set; }

        public static int Percent(BotContext c, SupplyKind kind)
        {
            Entity self = c.Self;
            switch (kind)
            {
                case SupplyKind.Hp: case SupplyKind.HpFirstAid: return Pct(self.Int("HP"), self.Int("MaxHP"));
                case SupplyKind.Sp: case SupplyKind.SpFirstAid: return Pct(self.Int("SP"), self.Int("MaxSP"));
                case SupplyKind.Special: case SupplyKind.Other: return 0;
                case SupplyKind.Hull:
                {
                    // ashore the hull stands on the ship's own sheet: the ratio on the captain is told at sea only, and a captain who
                    // logged in with a worn ship passed the yard by
                    if (!c.See.AtSea && c.See.Items(ViewId.Ship).FirstOrDefault(slot => slot.Index == 1) is { } ship && ship.Number("S/MaxHP") is > 0 and int most)
                        return Math.Min(100, Pct(ship.Number("S/HP", most), most));
                    int max = self.Int("S/MaxHP");
                    return max > 0 && self.Properties.ContainsKey("S/HP") ? Pct(self.Int("S/HP"), max) : self.Int("RatioShipHP", 100);
                }
                case SupplyKind.Sailors: return Pct(self.Int("NumSailor"), self.Int("NumSailorMax"));
            }
            return 100;
        }

        private static int Pct(int value, int max) => max <= 0 ? 100 : (int)(value * 100L / max);

        private static bool Applies(BotContext c, SupplyKind kind) => kind switch
        {
            SupplyKind.Hull or SupplyKind.Sailors => c.See.AtSea,
            SupplyKind.Special or SupplyKind.Other => true,
            _ => !c.See.AtSea,
        };

        /// <summary>The character's own rows (HP, SP, their first aid, Special State, Other): what the farm drinks.</summary>
        public static bool Personal(SupplyKind kind) => kind != SupplyKind.Hull && kind != SupplyKind.Sailors;

        /// <summary>The ship's rows (Hull Durability, Wounded Sailor).</summary>
        public static bool Ship(SupplyKind kind) => kind == SupplyKind.Hull || kind == SupplyKind.Sailors;

        /// <summary>The bag slot of the rule's selected item, else of the first item of its list the bag holds; null when none.</summary>
        public static ItemSlot? Find(BotContext c, SupplyRule rule)
        {
            IEnumerable<string> keys = string.IsNullOrEmpty(rule.Selected) ? rule.Items : new[] { rule.Selected }.Concat(rule.Items);
            foreach (string key in keys)
            {
                ItemSlot? slot = c.See.Bag.FirstOrDefault(s => string.Equals(s.Name, key, StringComparison.OrdinalIgnoreCase) && s.Amount > 0);
                if (slot != null) return slot;
            }
            return null;
        }

        /// <summary>True when the bag holds any item of the kind's rule (switched on or not); HP counts its first aid too.</summary>
        public static bool Have(BotContext c, IEnumerable<SupplyRule> rules, SupplyKind kind)
            => rules.Any(r => (r.Kind == kind || (kind == SupplyKind.Hp && r.Kind == SupplyKind.HpFirstAid) || (kind == SupplyKind.Sp && r.Kind == SupplyKind.SpFirstAid))
                && Find(c, r) != null);

        /// <summary>The wait after a use: the rule's interval; first aid at least the 0.70 check period (1.2 s), the rest at
        /// least 0.5 s.</summary>
        public static double Interval(SupplyRule rule) => Math.Max(SupplyRule.IsFirstAid(rule.Kind) ? 1.2 : 0.5, rule.CooldownSeconds);

        /// <summary>Uses what the rules call for now; returns true when an item was used this tick.</summary>
        public bool Tick(BotContext c, IEnumerable<SupplyRule> rules, Func<SupplyKind, bool> allowed)
        {
            foreach (SupplyRule rule in rules)
            {
                if (!rule.On || (rule.Items.Count == 0 && string.IsNullOrEmpty(rule.Selected)) || !allowed(rule.Kind) || !Applies(c, rule.Kind)) continue;
                if (_next.TryGetValue(rule.Kind, out double at) && c.Time < at) continue;
                int percent = Percent(c, rule.Kind);
                if (SupplyRule.HasCordon(rule.Kind) && percent >= rule.BelowPercent) continue;
                ItemSlot? slot = Find(c, rule);
                if (slot == null)
                {
                    _next[rule.Kind] = c.Time + 10;
                    continue;
                }
                c.Client.UseItem(slot.View, slot.Index);
                _next[rule.Kind] = c.Time + Interval(rule);
                Used++;
                LastUsed = SupplyRule.HasCordon(rule.Kind) ? $"{rule.Kind} {slot.Name} at {percent} %" : $"{rule.Kind} {slot.Name}";
                c.Log("supply: " + LastUsed);
                return true;
            }
            return false;
        }
    }
}
