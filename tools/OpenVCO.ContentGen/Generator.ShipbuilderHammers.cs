namespace OpenVCO.ContentGen;

/// <summary>
/// Ship-building takes a hammer again (Almanac 1.09, 2008), so every city with a shipyard sells the Inferior Hammer: beside the
/// dearer hammers where a merchant has those, else at the Docker with the provisions (Jejudo, Ulleung and the Corsican camp have
/// no smith and no general merchant). Owner 2026-12-25 [written]. Runs after every shop pass, so no survey takes it off a shelf.
/// </summary>
public sealed partial class Generator
{
    private const string InferiorHammer = "IDName00003406";

    private static readonly string[] BetterHammers = { "IDName00003408", "IDName00003409" };

    /// <summary>The prologue's shipyard is no place to shop: the captain leaves it for good.</summary>
    private const int PrologueCity = 1900;

    private void SellShipbuilderHammers()
    {
        var sold = HandNpcs().Where(n => n.Shop != null && n.Shop.Values.Any(s => s.Contains(InferiorHammer))).Select(n => n.Scene / 1000)
            .Concat(_npcs.Where(n => n.Shop != null && n.Shop.Values.Any(s => s.Contains(InferiorHammer))).Select(n => n.Scene / 1000)).ToHashSet();
        int shops = 0;
        foreach (int city in _npcs.Where(n => n.Role == "Shipyard Boss").Select(n => n.Scene / 1000).Distinct().Where(c => c != PrologueCity && !sold.Contains(c)).ToList())
        {
            var here = _npcs.Where(n => n.Scene / 1000 == city && n.Shop != null).ToList();
            var sellers = here.Where(n => n.Shop!.Values.Any(s => s.Any(BetterHammers.Contains))).ToList();
            if (sellers.Count == 0) sellers = here.Where(n => n.Role == "Docker").ToList();
            foreach (NpcOut npc in sellers)
            {
                List<string> shelf = npc.Shop!.Values.FirstOrDefault(s => s.Any(BetterHammers.Contains)) ?? npc.Shop!.Values.First();
                int at = shelf.FindIndex(BetterHammers.Contains);
                shelf.Insert(at < 0 ? shelf.Count : at, InferiorHammer);
                (npc.ShopSources ??= new Dictionary<string, string>())["Hammer"] = "Inferior Hammer in every city with a shipyard (owner 2026-12-25) [written]";
                shops++;
            }
            if (sellers.Count == 0) _notes.Add($"shipbuilder's hammer: nobody to sell it in city {city}");
        }
        _notes.Add($"shipbuilder's hammer: added at {shops} shop(s)");
    }
}
