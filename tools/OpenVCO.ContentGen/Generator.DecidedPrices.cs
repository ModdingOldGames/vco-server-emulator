namespace OpenVCO.ContentGen;

public sealed partial class Generator
{
    /// <summary>
    /// Articles whose price was a placeholder (1,000 for whatever had none, 20,000 for colony materials) although a player gathers
    /// them without end: a beginner's hour of Anchovy off Beirut paid about 51,000 silver, an hour of growing Thymus about 200,000.
    /// Fish follow the other fish, 20 + 20 a level. Where BBO's merchants were seen paying for one (24 for Thymus, 58 for Sisal Hemp,
    /// 63 for Cod) the price is twice that, as our merchants pay half. The two hawsers are the sum of their Sisal Hemp, as the other
    /// hawsers of their materials [owner's decision 2026-12-26].
    /// </summary>
    private static readonly (string Key, int Price, string Why)[] DecidedPrices =
    [
        ("CJ002235", 40, "level 1 fish"),
        ("CJ002237", 126, "BBO merchants pay 63 for Cod (IDName00003518)"),
        ("CJ002238", 100, "level 4 fish"),
        ("IDName00003520", 100, "level 4 fish"),
        ("IDName00003529", 120, "level 5 fish"),
        ("CJ002241", 160, "level 7 fish"),
        ("IDName_CJ002193", 1900, "above Rare Cold Iron, 1600"),
        ("IDName00000263", 48, "BBO merchants pay 24"),
        ("IDName00000249", 116, "BBO merchants pay 58"),
        ("IDName00000269", 100, "beside crops of its level"),
        ("IDName00000270", 100, "beside crops of its level"),
        ("IDName00003890", 116, "1 Sisal Hemp"),
        ("IDName00003892", 232, "2 Sisal Hemp"),
    ];

    /// <summary>After every pass that derives something from a price: quest rewards and drawings keep what they had.</summary>
    private void ApplyDecidedPrices()
    {
        foreach ((string key, int price, string why) in DecidedPrices)
        {
            if (!_goods.TryGetValue(key, out GoodsOut? goods)) { _notes.Add($"decided price: {key} is no article"); continue; }
            _goodsSources[key] = (_goodsSources.TryGetValue(key, out string? source) ? source + " | " : "") + $"price {price} (was {goods.Price}): {why} [owner's decision 2026-12-26]";
            goods.Price = price;
        }
    }
}
