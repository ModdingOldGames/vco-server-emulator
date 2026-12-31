using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Client;
using OpenVCO.Bots.Perception;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Autopilot
{
    /// <summary>
    /// The 0.70 auto play's Pick Up page: takes the spoils of a kill from the spoils window (view 25) by the
    /// <see cref="PickUpSettings"/> filters.
    /// [RE: UILogic_Main 0.70] dlgCollect (0x1007d680) does not open the window while AUTOCOLLECT is on; for each spoil it
    /// reads ItemType, QualityLevel and Weight (a fraction counts as 1) and hands them to dlgAutoPlay (0x10110710), which
    /// leaves the item when the load is at the warning line (OTHER 6), when the bag is short of room in safe mode (OTHER 7;
    /// both: OTHER 8), when it is equipment (ItemType 10) of a filtered quality (0/1 white, 2 green, 3 purple), or when it has
    /// a weight and "Don't pick up the items that are heavy" is ticked; otherwise it sends "Select 25 0 &lt;slot&gt;".
    /// Reborn: neither of the two weight settings holds back the four kinds of treasure map pieces (owner 2026-12-29).
    /// </summary>
    public sealed class Looting
    {
        /// <summary>numtostring.ini [OTHER] 6, 7 and 8 (spaces restored).</summary>
        public const string LoadWarning = "Your load is at the limit set for auto pickup. Clear some room or raise the limit, then pick this up.";
        public const string SpaceWarning = "No room in your bag for this. Clear some space or change the auto pickup settings first.";
        public const string BothWarning = "Not enough spaces or loads available!";

        public const int EquipmentType = 10, GoodsType = 12;

        private double _next;
        private readonly HashSet<string> _left = new HashSet<string>();
        /// <summary>Spoils asked for that still lie there: how often, and when to ask again. A full bag leaves them until he leaves the area.</summary>
        private readonly Dictionary<string, (int Times, double Next)> _asked = new Dictionary<string, (int, double)>();

        /// <summary>Spoils taken / left by the filters since the start (tests, status).</summary>
        public int Taken { get; private set; }
        public int Left { get; private set; }
        /// <summary>The last warning (one of the OTHER texts) or the last filter that left an item.</summary>
        public string LastNote { get; private set; } = "";

        /// <summary>Why the spoil is left ("" = take it).</summary>
        public static string Reason(BotContext c, PickUpSettings s, ItemSlot item)
        {
            int type = item.Number("ItemType");
            bool heavyLoad = false, noRoom = false, piece = MapPieces.OfTreasureMaps(item.Name);
            if (s.LoadCheck && !piece)
            {
                int max = c.Self.Int("LoadMax");
                heavyLoad = max > 0 && c.Self.Int("Load") * 100L >= (long)max * Math.Max(1, s.LoadLine);
            }
            if (s.SafeMode)
            {
                if (type == EquipmentType) noRoom = Free(c, ViewId.BagEquip) <= 2;
                else if (item.ArticleMaterial) noRoom = Free(c, ViewId.BagArticle) <= 4;
                else if (type == GoodsType || item.Text("GoodsType") == "Material") noRoom = Free(c, ViewId.BagItems) <= 4;
            }
            if (heavyLoad && noRoom) return BothWarning;
            if (heavyLoad) return LoadWarning;
            if (noRoom) return SpaceWarning;
            if (type == EquipmentType)
            {
                int quality = item.Number("QualityLevel");
                if (s.SkipWhite && quality <= 1) return "white gear left";
                if (s.SkipGreen && quality == 2) return "green gear left";
                if (s.SkipPurple && quality == 3) return "purple gear left";
            }
            if (s.SkipHeavy && !piece && Weight(item) > 0) return "heavy item left";
            return "";
        }

        /// <summary>The item's weight as 0.70 rounds it: a fraction above 0 counts as 1.</summary>
        public static int Weight(ItemSlot item)
        {
            if (!item.Properties.TryGetValue("Weight", out object? raw)) return 0;
            double w;
            try { w = Convert.ToDouble(raw, System.Globalization.CultureInfo.InvariantCulture); }
            catch (Exception e) when (e is FormatException || e is InvalidCastException || e is OverflowException) { return 0; }
            return w <= 0 ? 0 : Math.Max(1, (int)w);
        }

        /// <summary>Free slots of a bag tab.</summary>
        public static int Free(BotContext c, int view)
        {
            ItemView? v = c.World.View(view);
            int capacity = v?.Capacity ?? ViewId.BagBaseSlots;
            return Math.Max(0, capacity - (v?.Items.Count ?? 0));
        }

        private static string Key(ItemSlot item) => item.Index + "|" + item.Name;

        /// <summary>Takes the allowed spoils (at most every 1.5 s); true when something was taken.</summary>
        public bool Tick(BotContext c, PickUpSettings s)
        {
            if (c.Time < _next) return false;
            if (!(c.World.View(FarmBehaviour.SpoilsView) is { } spoils) || spoils.Items.Count == 0)
            {
                _left.Clear();
                _asked.Clear();
                return false;
            }
            bool took = false;
            List<ItemSlot> lying = c.See.Items(FarmBehaviour.SpoilsView).ToList();
            foreach (string gone in _asked.Keys.Where(k => !lying.Any(i => Key(i) == k)).ToList()) _asked.Remove(gone);
            foreach (ItemSlot item in lying)
            {
                string why = Reason(c, s, item);
                if (why.Length > 0)
                {
                    if (_left.Add(item.Index + "|" + item.Name + "|" + why))
                    {
                        Left++;
                        LastNote = why;
                        c.Log($"pick up: {item.Name} left ({why})");
                    }
                    continue;
                }
                // the bag may be full: after two tries only now and then, so that it goes on fighting
                (int times, double next) = _asked.TryGetValue(Key(item), out var asked) ? asked : (0, 0.0);
                if (c.Time < next) continue;
                _asked[Key(item)] = (times + 1, c.Time + (times == 0 ? 0 : 10));
                c.Client.ClickItem(FarmBehaviour.SpoilsView, item.Index);
                Taken++;
                took = true;
            }
            _next = c.Time + 1.5;
            return took;
        }
    }
}
