using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The rule classes' code defaults equal the data files that set them (rules.json, generated economy.json and resources.json
/// "Rules"), so nobody reading the code meets a second, stale number (the value ledger, docs/values, records the one in the
/// data file). A default may differ only where the data file leaves the setting out.
/// </summary>
public sealed class RuleDefaultsTests
{
    private static string Root => TestEnvironment.RepositoryRoot;

    public static TheoryData<string, string, string> Files => new()
    {
        { "data/game/rules.json", "", typeof(GameRules).AssemblyQualifiedName! },
        { "data/game/generated/economy.json", "Rules", typeof(MarketRules).AssemblyQualifiedName! },
        { "data/game/generated/resources.json", "Rules", typeof(GatheringRules).AssemblyQualifiedName! },
    };

    [Theory]
    [MemberData(nameof(Files))]
    public void Code_defaults_equal_the_data_file(string file, string section, string type)
    {
        JsonNode node = JsonNode.Parse(File.ReadAllText(Path.Combine(Root, file)))!;
        if (section.Length > 0) node = node[section]!;
        object defaults = Activator.CreateInstance(Type.GetType(type, throwOnError: true)!)!;
        var differences = new List<string>();
        Compare(node, defaults, section.Length > 0 ? section : "", differences);
        Assert.True(differences.Count == 0, $"{file}: code defaults differ from the data file (set the default to the file's value):\n" + string.Join("\n", differences));
    }

    private static void Compare(JsonNode json, object value, string path, List<string> differences)
    {
        if (json is not JsonObject obj) return;
        foreach ((string name, JsonNode? child) in obj)
        {
            PropertyInfo? property = value.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (property == null || child == null || property.GetIndexParameters().Length > 0) continue;
            object? current = property.GetValue(value);
            string here = path.Length > 0 ? path + "." + name : name;
            if (current == null) continue;
            Type t = current.GetType();
            if (t.IsPrimitive || current is string or decimal || t.IsEnum)
            {
                string code = Scalar(current), data = Scalar(child);
                if (!Same(code, data)) differences.Add($"{here}: code {code}, data {data}");
            }
            else if (current is IList list && child is JsonArray array)
            {
                if (list.Count == 0) continue;   // filled by the data file only
                string code = JsonSerializer.Serialize(current, EmulatorSettings.Json), data = array.ToJsonString();
                if (!JsonNode.DeepEquals(JsonNode.Parse(code), JsonNode.Parse(data))) differences.Add($"{here}: code {code}, data {data}");
            }
            else if (current is IDictionary dict)
            {
                if (dict.Count == 0) continue;
                string code = JsonSerializer.Serialize(current, EmulatorSettings.Json), data = child.ToJsonString();
                if (!JsonNode.DeepEquals(JsonNode.Parse(code), JsonNode.Parse(data))) differences.Add($"{here}: code {code}, data {data}");
            }
            else if (child is JsonObject) Compare(child, current, here, differences);
        }
    }

    private static string Scalar(object value) => value switch
    {
        bool b => b ? "true" : "false",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    private static string Scalar(JsonNode node) => node is JsonValue v && v.TryGetValue(out string? s) ? s : node.ToJsonString();

    private static bool Same(string a, string b)
        => a == b || string.Equals(a, b, StringComparison.OrdinalIgnoreCase)
           || decimal.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal x) && decimal.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal y) && x == y;
}
