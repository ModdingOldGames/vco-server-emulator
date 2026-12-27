namespace OpenVCO.ContentGen;

/// <summary>
/// TwoHanded = 1 on every weapon that needs both hands (owner 2026-12-26, docs/design/dual-wielding.md "Which weapon needs two
/// hands"): all axes, every long gun, and the swords and falchions of the great models below. They keep the off hand empty.
/// 0.70 has no such mark; the models are its own.
/// </summary>
public sealed partial class Generator
{
    /// <summary>The Giant Sword line, Silver and Tungsten Steel Giant Sword, Gigantic Sword.</summary>
    private static readonly HashSet<int> GreatSwordModels = [4001430, 4003045, 4003046, 4002412];

    /// <summary>Silver and Tungsten Steel Long Blade, Muramasa, Multiple-tempered Falchion, Dragon Edge.</summary>
    private static readonly HashSet<int> GreatFalchionModels = [4003025, 4003026, 4002538, 4002539, 4002540];

    private void MarkTwoHandedWeapons()
    {
        int marked = 0;
        foreach (string key in _itemProps.Keys.Concat(_researchProps.Keys).Concat(_handProps.EnumerateObject().Select(p => p.Name)).Distinct().Order(StringComparer.Ordinal).ToList())
        {
            int model = FinalNumber(key, "WearModel");
            string? why = FinalNumber(key, "Kind") switch
            {
                5 when GreatSwordModels.Contains(model) => "great sword",
                6 when GreatFalchionModels.Contains(model) => "great falchion",
                7 => "axe",
                8 when FinalNumber(key, "LongGun") == 1 => "long gun",
                _ => null,
            };
            if (why == null) continue;
            Research(key, "TwoHanded", 1, $"{why}, needs both hands [ours, owner 2026-12-26]");
            marked++;
        }
        _notes.Add($"two-handed weapons: {marked} marked");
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
