using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

/// <summary>
/// The look of each creature as the Voyage Log shows it (Soldier96, 2026-12-26: "all bears are brown"). 0.70 has a model of its
/// own for nearly every entry of finding_animal.ini; ours gave whole families one model. Sources, which agree with each other:
/// the pictures of the log (interface/finding), the numbering of the ANIMATION names in ini/objects, which follows the order of
/// the log (bear, bear1, bear2, bear3 = Grizzly, Brown, Black, Frenzied), and the model numbers seen in BBO
/// (data/game/research-070/bbo/creature_models_070_vs_ours.csv). Runs last and touches the look alone: places, numbers, temper and spoils are
/// already decided, and a spoils table that came from the old model is written on the monster itself.
/// </summary>
public sealed partial class Generator
{
    private static readonly (string Name, int Model)[] CreatureLooks070 =
    {
        ("Jackal", 3300058), ("Coyote", 3300028), ("Wild Wolf", 3300033), ("Wolf Lord", 3205138),
        ("Poison Stinger", 3205139), ("Queen Bee", 3205140),
        ("Bull Frog", 3323701), ("Toad", 3323702), ("Gobbling Frog", 3205142), ("Mutant Frog", 3205141),
        ("Grizzly Bear", 3205146), ("Black Bear", 3205147), ("Frenzied Bear", 3205148),
        ("Cannibal Warrior", 3300042), ("Cannibal Champion", 3205149), ("Cannibal Javeliner", 3205150), ("Cannibal Hero", 3205151),
        ("Ghost Bat", 3205152), ("Fox Bat", 3205153), ("Vampire Bat", 3205154),
        ("Lizard", 3205155), ("Cave Lizard", 3205156), ("Giant Lizard", 3205157), ("Dragon Lizard", 3205158),
        ("Giant Tarantula", 3322005), ("Poisonous Tarantula", 3322004), ("Black Spider", 3205163),
        ("Giant", 3205073), ("Giant Lord", 3205075),
        ("Herculean Sea Serpent", 3205166), ("Swift Sea Serpent", 3205056), ("King Sea Serpent", 3205062),
        ("Striped Tiger", 3205099), ("White Tiger", 3205100), ("Spotted Tiger", 3205109), ("White-eyed Tiger", 3205120),
        ("Caveman Warrior", 3205059), ("Caveman Champion", 3205071), ("Caveman Hero", 3205167), ("Caveman Sorcerer", 3205063),
        ("Caveman Chieftain", 3205168),
        ("Black Fox Spirit", 3205111), ("Original Fox Devil", 3205119),
    };

    private void ApplyCreatureLooks070()
    {
        foreach ((string name, int model) in CreatureLooks070)
        {
            if (!AddCreature070(model, name)) { _notes.Add($"creature look: no ini/objects/{model}.ini for {name}"); continue; }
            foreach (MonsterOut monster in _monsters.Where(m => m.Name == name && m.Model != model))
            {
                string? before = TableByModel(monster.Model), after = TableByModel(model);
                if (string.IsNullOrEmpty(monster.Loot) && before != after)
                    monster.Loot = before ?? "tier" + Math.Clamp(monster.Level, 0, 10) /* as GameplayData.LootFor */;
                monster.Model = model;
            }
        }
        string? TableByModel(int model) => _lootByModel.GetValueOrDefault(model);
    }

    /// <summary>The creature's row (its height is the spawn clearance on the server).</summary>
    private bool AddCreature070(int model, string name)
    {
        if (_creatures.ContainsKey(model)) return true;
        if (_client.Resources.Find($"ini/objects/{model}.ini") is not string file) return false;
        IniSection global = IniFile.Parse(ClientData.Clean(File.ReadAllBytes(file)), null, true).Global;
        _creatures[model] = new CreatureOut
        {
            Model = model, Name = name, NameSource = "monster drawn with this model (Generator.CreatureLooks070.cs)",
            Animation = global.Get("ANIMATION")?.Trim(), Height = global.GetFloat("HEIGHT"), Radius = global.GetFloat("RADIUS"),
        };
        return true;
    }
}
