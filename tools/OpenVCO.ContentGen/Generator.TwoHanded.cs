namespace OpenVCO.ContentGen;

/// <summary>
/// TwoHanded = 1 on every weapon that needs both hands (owner 2026-12-26, docs/design/dual-wielding.md "Which weapon needs two
/// hands"): the axes but those of the short models, every long gun, and the swords and falchions of the great models below. They keep the off hand empty.
/// 0.70 has no such mark; the models are its own.
/// </summary>
public sealed partial class Generator
{
    /// <summary>The Giant Sword line (4000819), Silver and Tungsten Steel Giant Sword, the smiths' four, Gigantic Sword (4002539).</summary>
    private static readonly HashSet<int> GreatSwordModels = [4000819, 4003043, 4003044, 4003045, 4003046, 4003047, 4003048, 4002539];

    /// <summary>Silver and Tungsten Steel Long Blade, the smiths' four, Muramasa and Multiple-tempered Falchion (4002538).</summary>
    private static readonly HashSet<int> GreatFalchionModels = [4003023, 4003024, 4003025, 4003026, 4003027, 4003028, 4002538];

    /// <summary>The axes held in one hand (owner 2026-12-29): Axe; Bronze, Silver and Tungsten Steel Axe; the Panheaded, Fighter and
    /// Overlord lines; Pharaoh's Mace and Hammer of Thunder; Axe of Minotor; and our own short models: Goto Island Boarding Axe (4900003),
    /// Philto's Hammer, Log-Driver's Axe, Teak Axe and Canal Hook, whichever expedition axe wears them. By the model the client shows
    /// (<see cref="ShownModel"/>): officers' and Dragon axes have a 0.70 stand-in of these numbers but are long models of our own.</summary>
    private static readonly HashSet<int> HandAxeModels = [4000050, 4003054, 4003055, 4003056, 4001280, 4001300, 4001310, 4002413, 4002414, 4900003, 4900047, 4900054, 4900060, 4900062];

    private void MarkTwoHandedWeapons()
    {
        int marked = 0;
        using System.Text.Json.JsonDocument looks = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(_gameFolder, "item-looks.json")));
        foreach (string key in _itemProps.Keys.Concat(_researchProps.Keys).Concat(_handProps.EnumerateObject().Select(p => p.Name)).Distinct().Order(StringComparer.Ordinal).ToList())
        {
            int model = FinalNumber(key, "WearModel");
            string? why = FinalNumber(key, "Kind") switch
            {
                5 when GreatSwordModels.Contains(model) => "great sword",
                6 when GreatFalchionModels.Contains(model) => "great falchion",
                7 when !HandAxeModels.Contains(ShownModel(looks.RootElement, key, model)) => "axe",
                8 when FinalNumber(key, "LongGun") == 1 => "long gun",
                _ => null,
            };
            if (why == null) continue;
            Research(key, "TwoHanded", 1, $"{why}, needs both hands [ours, owner 2026-12-26]");
            marked++;
        }
        _notes.Add($"two-handed weapons: {marked} marked");
    }

    /// <summary>The model the client draws: our own of item-looks.json, else the 0.70 model of the article.</summary>
    private static int ShownModel(System.Text.Json.JsonElement looks, string key, int worn)
    {
        foreach (System.Text.Json.JsonProperty group in looks.EnumerateObject())
            if (group.Value.ValueKind == System.Text.Json.JsonValueKind.Object && group.Value.TryGetProperty(key, out System.Text.Json.JsonElement own)
                && own.ValueKind == System.Text.Json.JsonValueKind.Object && own.TryGetProperty("Model", out System.Text.Json.JsonElement model)) return model.GetInt32();
        return worn;
    }

    /// <summary>A number property as the server will read it: research values first, then hand-made ones, then generated.</summary>
    private int FinalNumber(string key, string property)
    {
        object? value = null;
        if (_researchProps.TryGetValue(key, out SortedDictionary<string, object>? research) && research.TryGetValue(property, out value)) { }
        else if (_handProps.TryGetProperty(key, out System.Text.Json.JsonElement hand)) value = hand.TryGetProperty(property, out System.Text.Json.JsonElement own) ? own : null;
        else if (_itemProps.TryGetValue(key, out Dictionary<string, object>? props)) props.TryGetValue(property, out value);
        return value switch
        {
            null or string => 0,
            System.Text.Json.JsonElement { ValueKind: System.Text.Json.JsonValueKind.Number } number => (int)number.GetDouble(),
            System.Text.Json.JsonElement => 0,
            _ => Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture),
        };
    }
}
