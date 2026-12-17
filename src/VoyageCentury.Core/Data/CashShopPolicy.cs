using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>One article of data/game/no-cash-shop.json: an item-mall or timed article no player may obtain.</summary>
public sealed class CashShopItem
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>"item mall", "timed", "booster" or a mix (the reason it is out).</summary>
    public string Kind { get; set; } = "";
    public string Effect { get; set; } = "";
    public string Evidence { get; set; } = "";
}

/// <summary>
/// OpenVCO design rule, not 0.70 (AGENTS.md "No timed items, no cash shop, no pay-to-win"): no article that expires after a
/// set time and no item-mall / cash-shop article is obtainable. The hand-made list data/game/no-cash-shop.json names them
/// with their evidence; <see cref="Strip"/> takes them off every NPC shelf and the starter kits when the game data loads,
/// whatever pass (hand-made shops, ContentGen, BBO live lists, the Apothecary, the Pet Merchants) put them there. The
/// article definitions stay, so old saves and tooltips still resolve. Tests: NoCashShopTests.
/// </summary>
public sealed class CashShopPolicy
{
    private const string Tag = "Content";

    public Dictionary<string, CashShopItem> Blocked { get; } = new(StringComparer.Ordinal);

    public bool IsBlocked(string item) => Blocked.ContainsKey(item);

    public static CashShopPolicy Load(EmulatorSettings settings)
    {
        var policy = new CashShopPolicy();
        string path = settings.Resolve("data\\game\\no-cash-shop.json");
        if (!File.Exists(path)) return policy;
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        if (!document.RootElement.TryGetProperty("Items", out JsonElement items)) return policy;
        foreach (CashShopItem item in items.Deserialize<List<CashShopItem>>(EmulatorSettings.Json) ?? [])
        {
            if (item.Key.Length > 0) policy.Blocked[item.Key] = item;
        }
        return policy;
    }

    /// <summary>Takes every blocked article off the NPC shelves and the starter kits; returns how many entries went.</summary>
    public int Strip(IEnumerable<NpcDefinition> npcs, ItemData items)
    {
        if (Blocked.Count == 0) return 0;
        int removed = 0;
        foreach (NpcDefinition npc in npcs)
        {
            if (npc.Shop == null) continue;
            foreach (List<string> shelf in npc.Shop.Values) removed += shelf.RemoveAll(IsBlocked);
        }
        removed += items.StarterItems.RemoveAll(stack => IsBlocked(stack.Name));
        removed += items.StarterEquipment.RemoveAll(stack => IsBlocked(stack.Name));
        if (removed > 0) Log.Info(Tag, $"no cash shop: {removed} item-mall / timed article(s) taken off shelves and starter kits");
        return removed;
    }
}
