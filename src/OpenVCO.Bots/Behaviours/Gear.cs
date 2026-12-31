using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Perception;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// The weapon hand of a bot. In 0.70 a gathering tool (pickaxe, timber felling axe, hoe) is worn in the weapon hand in
    /// place of the weapon and gathering needs it worn, so a bot right-clicks its tool before it gathers (the server swaps
    /// the weapon into the tool's bag slot) and right-clicks the weapon again before it fights.
    /// </summary>
    public static class Gear
    {
        private const string SwapAtKey = "gear-swap-at";
        private const string WeaponKey = "gear-weapon";
        private const string ToolsKey = "gear-tools";
        /// <summary>Seconds between two swaps (the item views take a round trip to show the move).</summary>
        private const double SwapPause = 1.5;
        private const int RightClick = 2;

        /// <summary>Not worn out: a weapon at 0 DFG and a gathering tool at 1 DFG no longer work (articles without DFGMax never
        /// wear out).</summary>
        public static bool Usable(ItemSlot slot)
        {
            int max = slot.Number("DFGMax");
            return max <= 0 || slot.Number("DFG", max) > (IsWeapon(slot) ? 0 : 1);
        }

        public static bool IsWeapon(ItemSlot slot)
        {
            int kind = slot.Number("Kind");
            return kind >= 5 && kind <= 8;
        }

        /// <summary>Every gathering tool a district asks for (the atlas nodes' tool lists).</summary>
        public static bool IsTool(BotContext c, ItemSlot slot)
        {
            if (!(c.Memory.TryGetValue(ToolsKey, out object? value) && value is HashSet<string> tools))
                c.Memory[ToolsKey] = tools = new HashSet<string>(c.Atlas.Nodes.SelectMany(node => node.Tools));
            return tools.Contains(slot.Name);
        }

        /// <summary>The bag tabs gear can lie in: equipment, articles, items.</summary>
        private static IEnumerable<ItemSlot> Carried(BotContext c)
            => c.See.GearBag.Concat(c.See.Items(ViewId.BagArticle)).Concat(c.See.Bag);

        /// <summary>One of these tools is worn or carried and not worn out (no tools needed: true).</summary>
        public static bool HasTool(BotContext c, IList<string> tools)
            => tools.Count == 0 || c.See.Worn.Concat(Carried(c)).Concat(ShipGear(c)).Any(slot => tools.Contains(slot.Name) && Usable(slot));

        /// <summary>The ship's equipment cells (view 10: a fishing net bought at the shipyard is fitted at once, SHIP-09) and the
        /// ship's Equip page (gear taken off).</summary>
        private static IEnumerable<ItemSlot> ShipGear(BotContext c)
            => c.See.Items(ShipEquipmentView).Concat(c.See.Items(ViewId.ShipEquip));

        private const int ShipEquipmentView = 10;

        /// <summary>The ship armour fitted in cell 1 of view 10 is down to <paramref name="share"/> of its durability or less: it
        /// breaks apart and is lost at 0, so the bot has it mended at the yard with the hull first.</summary>
        public static bool ShipArmourWorn(BotContext c, double share = 0.3)
        {
            ItemSlot? armour = c.See.Items(ShipEquipmentView).FirstOrDefault(slot => slot.Index == 1);
            int max = armour?.Number("DFGMax", 0) ?? 0;
            return max > 0 && armour!.Number("DFG", max) <= max * share;
        }

        /// <summary>
        /// True when one of the tools is worn and usable. Otherwise right-clicks the best one carried (the later in the node's
        /// list, Inferior first) so the server puts it in the weapon hand, remembers the weapon it replaces, and returns false.
        /// </summary>
        public static bool WearTool(BotContext c, IList<string> tools)
        {
            if (tools.Count == 0 || c.See.Worn.Any(slot => tools.Contains(slot.Name) && Usable(slot))) return true;
            ItemSlot? best = Carried(c).Where(slot => tools.Contains(slot.Name) && Usable(slot)).OrderByDescending(slot => tools.IndexOf(slot.Name)).FirstOrDefault();
            if (best == null || !MaySwap(c)) return false;
            if (IsBadgeTool(best.Name))
            {
                // a vessel or sewing kit goes into the second badge cell: the badge and the weapon stay on
                Swap(c, best);
                return false;
            }
            ItemSlot? weapon = MainWeapon(c);
            if (weapon != null) c.Memory[WeaponKey] = weapon.Name;
            Swap(c, best);
            return false;
        }

        /// <summary>The vessels and the sewing kits, which are worn in a badge cell; the hammers go in the weapon hand.</summary>
        private static bool IsBadgeTool(string name)
            => CraftBehaviour.CraftTools["SKILL_ALCHEMY"].Contains(name) || CraftBehaviour.CraftTools["SKILL_SEWING"].Contains(name);

        /// <summary>
        /// Before a fight: when a gathering tool is in the weapon hand, takes the weapon back (the one the tool replaced, else
        /// the strongest carried). True when the hand already holds a weapon or nothing needs changing; the fight goes on
        /// either way (a tool swings as an axe).
        /// </summary>
        public static bool WearWeapon(BotContext c)
        {
            // a weapon already in hand; with the hand empty the strongest carried one is taken up (a novice whose quest reward
            // lay in the bag fought 749's Depressed Poet bare-handed, 1 point a blow)
            if (!c.See.Worn.Any(slot => IsTool(c, slot)) && MainWeapon(c) != null) return WearSecond(c);
            string remembered = c.Memory.TryGetValue(WeaponKey, out object? name) ? name as string ?? "" : "";
            ItemSlot? weapon = Carried(c).Where(slot => IsWeapon(slot) && Usable(slot) && MayWield(c, slot.Name))
                .OrderByDescending(slot => slot.Name == remembered ? 1 : 0).ThenByDescending(slot => slot.Number("AddAT")).FirstOrDefault();
            if (weapon == null) return true;
            if (MaySwap(c))
            {
                // one the server will not put in the hand (its skill too low: 747's Basic Gun asks for gun 11) is tried three
                // times, then left in the bag
                if (!(c.Memory.TryGetValue(TriesKey, out object? t) && t is Dictionary<string, int> tries)) c.Memory[TriesKey] = tries = new Dictionary<string, int>();
                int tried = tries[weapon.Name] = tries.GetValueOrDefault(weapon.Name) + 1;
                if (tried > 3) Refused(c).Add(weapon.Name);
                else
                {
                    c.Log($"taking up {weapon.Name}");
                    Swap(c, weapon);
                }
            }
            return false;
        }

        /// <summary>The weapon in the weapon hand (the off hand's is not it).</summary>
        private static ItemSlot? MainWeapon(BotContext c) => c.See.Worn.FirstOrDefault(slot => slot.Index != ViewId.OffHandSlot && IsWeapon(slot));

        /// <summary>The usable pistol in the off hand, null when there is none.</summary>
        public static ItemSlot? OffHandPistol(BotContext c)
            => MainWeapon(c) != null ? c.See.Worn.FirstOrDefault(slot => slot.Index == ViewId.OffHandSlot && slot.Number("Kind") == 8 && Usable(slot)) : null;

        private static bool OneHanded(ItemSlot slot) => IsWeapon(slot) && slot.Number("TwoHanded") == 0;

        /// <summary>The weapon skill of the usable blade in the off hand, "" when there is none.</summary>
        public static string OffHandBladeSkill(BotContext c)
            => MainWeapon(c) != null && c.See.Worn.FirstOrDefault(slot => slot.Index == ViewId.OffHandSlot && slot.Number("Kind") is >= 5 and <= 7 && Usable(slot)) is { } blade
                ? WeaponSkill(blade) : "";

        private static string WeaponSkill(ItemSlot slot) => slot.Number("Kind") switch { 5 => "SKILL_SWORD", 6 => "SKILL_FALCHION", 7 => "SKILL_AXE", 8 => "SKILL_SHOT", _ => "" };

        /// <summary>The second weapon back into the off hand (a gathering tool had sent it to the bag): the server is asked for that hand, so it never
        /// takes the main weapon's place. False while it changes hands.</summary>
        private static bool WearSecond(BotContext c)
        {
            if (c.See.Worn.FirstOrDefault(slot => slot.Index == ViewId.OffHandSlot) is { } held) Refused(c).Remove(OffHandTry + held.Name);
            if (c.See.Worn.Any(slot => slot.Index == ViewId.OffHandSlot) || !(MainWeapon(c) is { } main)) return true;
            if (!OneHanded(main) || c.See.SkillLevel(WeaponSkill(main)) < c.SecondWeaponFrom) return true;
            ItemSlot? second = Carried(c).Where(slot => OneHanded(slot) && c.See.SkillLevel(WeaponSkill(slot)) >= c.SecondWeaponFrom && Usable(slot) && MayWield(c, slot.Name))
                .OrderByDescending(slot => slot.Number("AddAT")).FirstOrDefault();
            if (second == null || !MaySwap(c)) return true;
            if (!Refused(c).Add(OffHandTry + second.Name)) return true; // not twice in vain
            c.Log($"taking up {second.Name} in the off hand");
            c.Memory[SwapAtKey] = c.Time;
            c.Client.Command($"WearHand {second.View} {second.Index} {ViewId.OffHandSlot} {second.Name}");
            return false;
        }

        private const string OffHandTry = "off hand ";
        private const string TriesKey = "gear-weapon-tries";
        private const string RefusedKey = "gear-weapon-refused";

        private static HashSet<string> Refused(BotContext c)
        {
            if (!(c.Memory.TryGetValue(RefusedKey, out object? value) && value is HashSet<string> refused)) c.Memory[RefusedKey] = refused = new HashSet<string>();
            return refused;
        }

        /// <summary>Not refused by the server, and its skill (itemprops.json, when known) learned to the level it asks.</summary>
        public static bool MayWield(BotContext c, string weapon)
        {
            if (Refused(c).Contains(weapon)) return false;
            if (!(c.Atlas.WeaponOf(weapon) is { } need)) return true;
            int level = c.See.SkillLevel(need.Skill);
            return level > 0 && level >= need.Level;
        }

        /// <summary>The article in one of the bag tabs, null when it is not carried.</summary>
        public static ItemSlot? CarriedPiece(BotContext c, string item) => Carried(c).FirstOrDefault(slot => slot.Name == item);

        /// <summary>Right-clicks a carried garment so the server puts it on; false while another swap is under way.</summary>
        public static bool PutOn(BotContext c, ItemSlot slot)
        {
            if (!MaySwap(c)) return false;
            Swap(c, slot);
            return true;
        }

        private static bool MaySwap(BotContext c)
            => !(c.Memory.TryGetValue(SwapAtKey, out object? at) && at is double last && c.Time - last < SwapPause);

        private static void Swap(BotContext c, ItemSlot slot)
        {
            c.Memory[SwapAtKey] = c.Time;
            c.Client.Command(TextCommands.Select(slot.View, RightClick, slot.Index));
        }
    }
}
