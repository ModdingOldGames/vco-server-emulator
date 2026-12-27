using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Data;

/// <summary>
/// Trade goods that also drop from animals or come as rewards. A Trader pays half their list price for a found piece, the same
/// in every port [OpenVCO, owner's decision 2026-12-26]: hunting Goats and Reindeer paid far more than any other beginning.
/// A piece is found when it comes from nobody's hands (ItemStack.Found); the mark stays with it through trade, booth, auction,
/// mail and storage. Goods bought from a Trader, cargo salvaged at sea and everything from older saves have no mark and bring
/// the full market price.
/// High-level weapons and clothes, the better versions that bosses and strong monsters drop, follow the same mark: a shop pays a
/// tenth of what the normal piece costs, as in BBO (owner's decision 2026-12-26; one Panheaded Axe brought 585,000).
/// </summary>
public static class FoundGoods
{
    public const string Wool = "IDName00000248";

    /// <summary>Article: its list price (items.json) and what a Trader pays for a found piece, half of it.</summary>
    private static readonly Dictionary<string, int> List = new(StringComparer.Ordinal)
    {
        [Wool] = 192,
        ["IDName00003480"] = 377, // Pilose Antler
        ["IDName00003468"] = 247, // Hide
        ["IDName_Tw0129"] = 435,  // Rhinoceros Horn
        ["IDName00003443"] = 117, // Beer
    };

    /// <summary>High-level article: the price of the normal piece, and what a shop pays for a found one. That is a tenth
    /// (GearPercent), but at least a full repair (else mending a beginner's find would cost more than it brings) and never more
    /// than half the list price, which every other piece brings. FoundGearTests reckons each number again from the catalogue.</summary>
    private static readonly Dictionary<string, (int Normal, int Pays)> Gear = new(StringComparer.Ordinal)
    {
        ["IDName00000656"] = (500, 325), // Female Battle Uniform
        ["IDName00000655"] = (500, 325), // Male Battle Uniform
        ["IDName00000437"] = (1300, 1300), // Broad Axe
        ["IDName00000390"] = (1300, 1300), // Infantry Falchion
        ["IDName00000344"] = (1300, 1300), // Cutlass
        ["IDName00000668"] = (4250, 2762), // Female Warrior Uniform
        ["IDName00000667"] = (4250, 2762), // Male Warrior Uniform
        ["IDName00003543"] = (12500, 2520), // Flintlock
        ["IDName00000442"] = (12500, 2520), // Hatchet
        ["IDName00000395"] = (12500, 5040), // Kukri
        ["IDName00000348"] = (12500, 3000), // Knight Cutlass
        ["IDName00003547"] = (25000, 2520), // Shock Fire Gun
        ["IDName00000678"] = (29000, 2900), // Female Officer Uniform
        ["IDName00000677"] = (29000, 2900), // Male Officer Uniform
        ["IDName00000446"] = (51000, 5100), // Broadax
        ["IDName00000399"] = (51000, 5100), // Sailor Scimitar
        ["IDName00000352"] = (51000, 5100), // Western Sword
        ["IDName00000450"] = (127000, 12700), // Battle-axe
        ["IDName00000356"] = (127000, 12700), // Long Sword
        ["IDName00003551"] = (127000, 12700), // Long-barrel Gun
        ["IDName00000403"] = (127000, 12700), // Sabre
        ["IDName00000686"] = (85000, 8500), // Female Exploration Armor (its list price is the normal one)
        ["IDName00000685"] = (85000, 8500), // Male Exploration Armor
        ["IDName00000694"] = (200000, 20000), // Female Private Armor
        ["IDName00000693"] = (200000, 20000), // Male Private Armor
        ["IDName00000407"] = (245000, 24500), // Bayonet
        ["IDName00003555"] = (245000, 24500), // Breech-loading Gun
        ["IDName00000454"] = (245000, 24500), // Double Edge Axe
        ["IDName00000360"] = (245000, 24500), // Double-edged Sword
        ["IDName00000364"] = (400000, 40000), // Espandon Sword
        ["IDName00000411"] = (400000, 40000), // Hacking Falchion
        ["IDName00003559"] = (400000, 40000), // Musket
        ["IDName00000458"] = (400000, 40000), // Poleax
        ["IDName00000706"] = (450000, 45000), // Female Warrior Armor
        ["IDName00000705"] = (450000, 45000), // Male Warrior Armor
        ["IDName00003563"] = (585000, 58500), // Harquebus
        ["IDName00000415"] = (585000, 58500), // Katana
        ["IDName00000462"] = (585000, 58500), // Panheaded Axe
        ["IDName00000368"] = (585000, 58500), // Pliable Spirit Sword
        ["IDName00000419"] = (800000, 80000), // Damascus Scimitar
        ["IDName00003567"] = (800000, 80000), // Flintlock Gun
        ["IDName00000372"] = (800000, 80000), // Giant Sword
        ["IDName00000466"] = (800000, 80000), // Hook Stab Axe
        ["IDName00000718"] = (825000, 82500), // Female Royal Knight Armor
        ["IDName00000717"] = (825000, 82500), // Male Royal Knight Armor
        ["IDName00000424"] = (1000000, 100000), // Dragon Fang Sabre
        ["IDName00000471"] = (1000000, 100000), // Fighter Axe
        ["IDName00000377"] = (1000000, 100000), // Kryss
        ["IDName00003571"] = (1000000, 100000), // Revolver
        ["IDName00000741"] = (1800000, 180000), // Male Warrior Lord Armor
        ["IDName00003575"] = (1200000, 120000), // Detonator Gun
        ["IDName00000478"] = (1200000, 120000), // Overlord Axe
        ["IDName00000384"] = (1200000, 120000), // Paladin Sword
        ["IDName00000431"] = (1200000, 120000), // Vague-Moon Scimitars
        ["IDName00000729"] = (1300000, 130000), // Male Paladin Armor
        ["IDName00000730"] = (1300000, 130000), // Female Paladin Armor
        ["IDName00000742"] = (1800000, 180000), // Female Warrior Lord Armor
        ["IDName00000754"] = (2700000, 270000), // Female Ares Armor
        ["IDName00000753"] = (2700000, 270000), // Male Ares Armor
    };

    public const int Percent = 50, GearPercent = 10;

    public static IReadOnlyCollection<string> GearNames => Gear.Keys;

    public static bool IsGear(string name) => Gear.ContainsKey(name);

    public static int NormalPriceOf(string name) => Gear.TryGetValue(name, out var gear) ? gear.Normal : 0;

    public static IReadOnlyCollection<string> Names => List.Keys;

    public static bool Is(string name) => List.ContainsKey(name) || Gear.ContainsKey(name);

    /// <summary>What a Trader pays for found goods and a shop for a found high-level piece; 0 for any other article.</summary>
    public static int PriceOf(string name) => List.TryGetValue(name, out int price) ? price * Percent / 100 : Gear.TryGetValue(name, out var gear) ? gear.Pays : 0;

    /// <summary>The hard limit of bots, at a booth and in the auction house: what was found is worth no more to them than a shop pays.</summary>
    public static bool BotMayPay(string name, bool found, long price) => !found || price <= PriceOf(name);

    public static int ListPriceOf(string name) => List.GetValueOrDefault(name);

    /// <summary>
    /// What a Trader pays, for the tooltip: CostIn (a property items do not use otherwise), with IsOk = 1 for a piece without
    /// the mark, whose price is only about that much (it follows the port market), and 2 for a found high-level piece, which any
    /// shop buys. High-level pieces without the mark say nothing: they bring what they always did.
    /// </summary>
    public static void Show(PropertyBag bag, ItemStack item)
    {
        if (!Is(item.Name) || !PropertyTable.Has("CostIn") || !PropertyTable.Has("IsOk")) return;
        if (IsGear(item.Name))
        {
            if (item.Found) (bag["CostIn"], bag["IsOk"]) = (PriceOf(item.Name), 2);
            return;
        }
        bag["CostIn"] = item.Found ? PriceOf(item.Name) : ListPriceOf(item.Name);
        bag["IsOk"] = item.Found ? 0 : 1;
    }
}
