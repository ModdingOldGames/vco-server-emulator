using System.Text.Json;
using OpenVCO.Formats;
using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Ini;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Monster models of the generated 0.70 set against the client: the animated Buddhas of Borobudur wear the client's multi-armed
/// statue models (ini/objects ANIMATION siva..siva4), not the ostrich (3324067-3324069) or kangaroo (3324070-3324072) models
/// they were first given, and every spawn's model is one the client can build.
/// </summary>
public sealed class MonsterModels070Tests
{
    private readonly ITestOutputHelper _output;

    public MonsterModels070Tests(ITestOutputHelper output) => _output = output;

    private static List<(int Id, string Name, int Model)> Spawns()
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestEnvironment.GeneratedFolder, "monsters.json")));
        return doc.RootElement.GetProperty("Spawns").EnumerateArray()
            .Select(s => (s.GetProperty("Id").GetInt32(), s.GetProperty("Name").GetString() ?? "", s.GetProperty("Model").GetInt32())).ToList();
    }

    [Client070InstallFact]
    public void The_animated_buddhas_wear_the_statue_models()
    {
        var locator = new ResourceLocator(TestEnvironment.ClientPath!);
        var expected = new Dictionary<string, int>
        {
            ["Animated Wood Buddha"] = 3205169,   // wood-grain skin
            ["Animated Stone Buddha"] = 3205112,  // grey stone skin
            ["Animated Bronze Buddha"] = 3205113, // copper skin
            ["Animated Buddha Guard"] = 3205057,
            ["Animated Golden Buddha"] = 3205114, // bright gold, the tallest
        };
        var buddhas = Spawns().Where(s => expected.ContainsKey(s.Name)).ToList();
        Assert.Equal(expected.Keys.OrderBy(k => k), buddhas.Select(s => s.Name).Distinct().OrderBy(k => k));
        foreach (var (id, name, model) in buddhas)
        {
            Assert.True(expected[name] == model, $"{id} {name}: model {model}, expected {expected[name]}");
            string ini = locator.Find($"ini/objects/{model}.ini") ?? throw new Xunit.Sdk.XunitException($"no ini/objects/{model}.ini");
            string? animation = IniFile.Load(ini).Global.Get("ANIMATION")?.Trim();
            Assert.StartsWith("siva", animation, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Client070InstallFact]
    public void Every_spawn_model_resolves_to_drawable_parts()
    {
        var resolver = new ActorResolver(new ResourceLocator(TestEnvironment.ClientPath!));
        var models = Spawns().GroupBy(s => s.Model).ToList();
        var bad = new List<string>();
        foreach (var group in models)
        {
            var recipe = resolver.Resolve(group.Key, new Dictionary<string, int>());
            if (recipe == null || !recipe.Parts.Any(p => p.Visible))
                bad.Add($"{group.Key} ({string.Join(", ", group.Select(s => s.Name).Distinct())}): {(recipe == null ? "no ini" : "no visible part; " + string.Join("; ", recipe.Notes))}");
        }
        _output.WriteLine($"{models.Count} spawn models");
        Assert.Empty(bad);
    }
}
