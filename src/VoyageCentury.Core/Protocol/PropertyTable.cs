namespace VoyageCentury.Core.Protocol;

public sealed class PropertyBag : Dictionary<string, object>
{
    public PropertyBag()
    {
    }

    public PropertyBag(IDictionary<string, object> source) : base(source)
    {
    }

    public int Int(string name, int fallback = 0) => TryGetValue(name, out object? value) ? Convert.ToInt32(value) : fallback;

    public string Text(string name, string fallback = "") => TryGetValue(name, out object? value) ? Convert.ToString(value) ?? fallback : fallback;
}

/// <summary>The server-wide property schema (data/game/properties.json), shared by every session.</summary>
public static class PropertyTable
{
    public static PropertySchema Schema { get; } = new();

    public static IReadOnlyList<PropertyDefinition> Definitions => Schema.Definitions;

    public static void Define(IReadOnlyList<PropertyDefinition> definitions) => Schema.Define(definitions);

    public static bool Has(string name) => Schema.Has(name);

    public static object? Parse(string name, string text) => Schema.Parse(name, text);

    public static PacketWriter WriteValues(PacketWriter writer, IReadOnlyDictionary<string, object> values) => Schema.WriteValues(writer, values);

    public static PacketWriter WriteValue(PacketWriter writer, PropertyType type, object value) => PropertySchema.WriteValue(writer, type, value);
}
