using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>
/// What Rare Gold (DJ007069) is for: the 0.70 tooltip "Can be used to redeem good jewelries with the Seville Gold Exchange
/// Staff and Mayan Jeweler at the Rain Forest Relic." The Gold Exchange Staff (Seville Port) sets Rare Gold, Pearls and silver
/// into the Superior jewels of levels 63-93, the Mayan Jeweler (Rain Forest Relic, Salinas) Rare Gold, Black Pearls and silver
/// into those of levels 103-120 (IGG forum jewelry guide; vc.woniu.com 2008 for the level 120 price). Pearls and Black Pearls
/// come up in the nets of offshore fishing (BBO tooltip; rates [estimate]). Hand-made data/game/jewel-exchange.json;
/// docs/research/rare-gold.md.
/// </summary>
public sealed class JewelExchangeCatalog
{
    public string Source { get; set; } = "";
    public List<JewelExchangeNpc> Npcs { get; set; } = [];
    public List<JewelFishingFind> Fishing { get; set; } = [];
    public List<JewelExchangeOffer> Offers { get; set; } = [];

    /// <summary>Raw option numbers 760-899 (events take 700-733): the price list of a group (760 + group), an offer (780 +
    /// offer) and its confirmation (840 + offer).</summary>
    public const int FirstGroupOption = 760, FirstOfferOption = 780, FirstConfirmOption = 840, LastOption = 899;

    /// <summary>The groups ("Level 63 land jewels") in the order of the offers, each with its NPC key.</summary>
    public List<(string Npc, string Group)> Groups { get; private set; } = [];

    public static JewelExchangeCatalog Load(EmulatorSettings settings)
    {
        string path = settings.Resolve(Path.Combine("data", "game", "jewel-exchange.json"));
        JewelExchangeCatalog catalog = new();
        if (File.Exists(path))
        {
            try
            {
                catalog = JsonSerializer.Deserialize<JewelExchangeCatalog>(File.ReadAllText(path), EmulatorSettings.Json) ?? new JewelExchangeCatalog();
            }
            catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
            {
                Log.Warn("Content", $"Could not read {path}: {exception.Message}");
                catalog = new JewelExchangeCatalog();
            }
        }
        catalog.Groups = catalog.Offers.Select(o => (o.Npc, o.Group)).Distinct().ToList();
        if (catalog.Groups.Count > FirstOfferOption - FirstGroupOption || catalog.Offers.Count > FirstConfirmOption - FirstOfferOption
            || FirstConfirmOption + catalog.Offers.Count - 1 > LastOption)
            throw new InvalidDataException($"{path}: too many exchange groups or offers for the option range {FirstGroupOption}-{LastOption}");
        return catalog;
    }

    public JewelExchangeNpc? NpcById(int id) => Npcs.FirstOrDefault(n => n.Id == id);

    public JewelExchangeNpc? NpcByKey(string key) => Npcs.FirstOrDefault(n => n.Key == key);

    /// <summary>The offers that hand out this article.</summary>
    public IEnumerable<JewelExchangeOffer> OffersFor(string item) => Offers.Where(o => o.Item == item);

    /// <summary>The offers that take this article.</summary>
    public IEnumerable<JewelExchangeOffer> OffersTaking(string item) => Offers.Where(o => o.Needs.ContainsKey(item));

    /// <summary>
    /// Stands the exchange NPCs at their 0.70 places (on open ground, facing the street: GameEventCatalog.OpenGround) with
    /// their menu option, and makes sure the exchange articles have goods rows (the jewels and pearls are in the hand-made
    /// items.json; this only guards against a missing row).
    /// </summary>
    public void Install(EmulatorSettings settings, Dictionary<int, NpcDefinition> npcs, ItemData items)
    {
        int placed = 0;
        foreach (JewelExchangeNpc npc in Npcs)
        {
            if (npcs.ContainsKey(npc.Id)) continue;
            (float x, float y, float z) = GameEventCatalog.OpenGround(settings, npc.Scene, npc.X, npc.Z, 0f);
            var made = new NpcDefinition
            {
                Id = npc.Id, Scene = npc.Scene, Model = npc.Model, Name = npc.Name, X = x, Y = y, Z = z,
                Facing = GameEventCatalog.Facing(settings, npc.Scene, x, z, y), Greeting = npc.Greeting,
                Options = [new DialogueOption { Action = DialogueAction.Bye, Text = "Goodbye" }],
            };
            for (int g = 0; g < Groups.Count; g++)
                if (Groups[g].Npc == npc.Key) made.Extra.Add(new NpcOption { Option = FirstGroupOption + g, Text = Groups[g].Group });
            npcs[npc.Id] = made;
            placed++;
        }
        foreach (string item in Offers.SelectMany(o => o.Needs.Keys.Append(o.Item)).Concat(Fishing.Select(f => f.Item)).Distinct())
            if (!items.Goods.ContainsKey(item))
            {
                Log.Warn("Content", $"jewel exchange: {item} has no goods row (data/game/items.json)");
                items.Goods[item] = new GoodsDefinition { Photo = 140817, Price = 1000 };
            }
        if (placed > 0) Log.Info("Content", $"jewel exchange: {placed} NPCs, {Offers.Count} offers");
    }
}

public sealed class JewelExchangeNpc
{
    public string Key { get; set; } = "";
    public int Id { get; set; }
    public string NameKey { get; set; } = "";
    public string Name { get; set; } = "";
    public int Scene { get; set; }
    public float X { get; set; }
    public float Z { get; set; }
    public int Model { get; set; }
    public string Greeting { get; set; } = "";
    /// <summary>The 0.70 menu line (namelist rule_1006 / rule_1007).</summary>
    public string Menu { get; set; } = "";
    public string Source { get; set; } = "";
}

public sealed class JewelExchangeOffer
{
    public string Npc { get; set; } = "";
    public string Item { get; set; } = "";
    public string Group { get; set; } = "";
    /// <summary>Articles taken (Rare Gold, Pearl, Black Pearl) and their counts.</summary>
    public Dictionary<string, int> Needs { get; set; } = [];
    public long Silver { get; set; }
}

/// <summary>An article that comes up in the net now and then on a successful offshore catch (per mille of catches).</summary>
public sealed class JewelFishingFind
{
    public string Item { get; set; } = "";
    public int Permille { get; set; }
    public string Source { get; set; } = "";
}
