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
    public void Monsters_wear_the_model_of_their_species()
    {
        // client evidence: the model's icon, its ANIMATION name or its client name (see Generator.Research.cs / Content070.cs)
        var expected = new Dictionary<string, int>
        {
            ["Minotaur"] = 3204007,           // ANIMATION minuo
            ["Anubis"] = 3204002,             // ANIMATION ANBS
            ["Skeletal Archer"] = 3205137,    // ANIMATION bonearcher
            ["Yellow Stone Golem"] = 3205073, // ANIMATION rockguai1 (was an ostrich)
            ["Green Stone Golem"] = 3205074,  // ANIMATION rockguai3 (was an ostrich)
            ["Jungle Goblin"] = 3205118,      // ANIMATION conglin = 丛林 (was a white lion)
            ["Rhinoceros"] = 3205095,
            ["Zebra"] = 3205096,
            ["Gorilla"] = 3205098,            // client name 黑猩猩
            ["Siren"] = 3205084,              // ANIMATION syren
            ["Phantom"] = 3205101,            // client name 幽灵
            ["Lizard man Lens"] = 3324091,    // lizard-man icon (was a lion)
            ["Forest Cobra"] = 3324229,       // cobra icon
            ["Mammoth"] = 3321501,            // elephant
        };
        var spawns = Spawns();
        foreach ((string name, int model) in expected)
        {
            var found = spawns.Where(s => s.Name == name).ToList();
            Assert.True(found.Count > 0, $"no spawn named {name}");
            Assert.All(found, s => Assert.True(s.Model == model, $"{s.Id} {name}: model {s.Model}, expected {model}"));
        }
    }

    /// <summary>Each creature of the Voyage Log has the model of its picture (Soldier96, 2026-12-26: every bear was brown). The
    /// ANIMATION names of a family are numbered in the order of the log, which is what tells its models apart.</summary>
    [Client070InstallFact]
    public void Creatures_wear_the_model_of_their_log_picture()
    {
        var locator = new ResourceLocator(TestEnvironment.ClientPath!);
        (string Animation, string[] Names)[] families =
        [
            ("feng", ["Killer Bee", "", "Poison Stinger", "Queen Bee"]),
            ("toad", ["Bull Frog", "Toad", "Poisonous Frog", "Gobbling Frog", "Mutant Frog"]),
            ("bear", ["Grizzly Bear", "Brown Bear", "Black Bear", "Frenzied Bear"]),
            ("spearman", ["Cannibal Warrior", "Cannibal Champion", "Cannibal Javeliner", "Cannibal Hero"]),
            ("bat", ["Ghost Bat", "Black Bat", "Fox Bat", "Vampire Bat"]),
            ("lizard", ["Lizard", "", "Cave Lizard", "Poisonous Lizard", "Giant Lizard", "Dragon Lizard"]),
            ("spider", ["Dead Skin Spider", "Giant Tarantula", "Poisonous Tarantula", "Black Spider"]),
            ("fishman", ["Herculean Sea Serpent", "Armoured Sea Serpent", "Swift Sea Serpent", "Great Sea Serpent", "King Sea Serpent"]),
            ("tiger", ["Striped Tiger", "White Tiger", "Spotted Tiger", "White-eyed Tiger"]),
        ];
        var spawns = Spawns();
        var wrong = new List<string>();
        foreach ((string animation, string[] names) in families)
            for (int i = 0; i < names.Length; i++)
            {
                if (names[i].Length == 0) continue;
                List<int> models = spawns.Where(s => s.Name == names[i]).Select(s => s.Model).Distinct().ToList();
                if (models.Count != 1) { wrong.Add($"{names[i]}: models {string.Join(", ", models)}"); continue; }
                string? found = IniFile.Load(locator.Find($"ini/objects/{models[0]}.ini")!).Global.Get("ANIMATION")?.Trim();
                string expected = i == 0 ? animation : animation + i;
                if (!expected.Equals(found, StringComparison.OrdinalIgnoreCase)) wrong.Add($"{names[i]}: {models[0]} has {found}, expected {expected}");
            }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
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
