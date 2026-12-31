namespace VoyageCentury.Core.Data;

/// <summary>
/// How much room a creature of the 0.70 client takes beside others of its size who fight the same captain (World.OwnGround, World.PlaceRound,
/// World.MakeRoom). People and small animals keep OwnAnimals.FoeSpace, and so does every model that is not named here.
/// </summary>
public static class CreatureSpace
{
    /// <summary>More than this nobody asks for: four of them still find a place each within reach of him.</summary>
    public const float MostSpace = 2f;

    /// <summary>
    /// Shares of its room a large one tries, the whole circle round him each time: more than it needs first, so that four stand on all sides
    /// of him, then its room, then closer together. When not even the last is free it stands as people do.
    /// </summary>
    public static ReadOnlySpan<float> Shares => [1.3f, 1f, 0.88f, OwnAnimals.TightSpace];

    /// <summary>
    /// Metres between the middles of two of this model [reborn-addition], reckoned from the box round the client's model (MODELS/object/*.GM):
    /// all turn their heads to him from 1.5 m off, so a four-legged one needs room by the width of its body where the shoulders are, a spider
    /// or a frog three quarters of its width, a giant by its height. Halves of two kinds add up.
    /// </summary>
    public static float Of(int model) => model switch
    {
        // Poisonous Scorpion
        3323801 => 1.0f,
        // Zebra, Poisonous Tarantula, Giant vulture, Black Widow
        3205096 or 3322004 or 3324089 or 3322001 => 1.2f,
        // Animated Buddha Guard, Striped Tiger, White Tiger, Spotted Tiger, Giant
        3205057 or 3205099 or 3205100 or 3205109 or 3205073 => 1.4f,
        // Bull Frog, Toad, Poisonous Frog, Green Frog, Gobbling Frog
        3323701 or 3323702 or 3323703 or 3323706 or 3205142 => 1.6f,
        // Dead Skin Spider, Cliff valley female lion
        3205162 or 3324081 => 1.7f,
        // Blood giant lizard, Cliff valley male lion, Mayan King
        3322401 or 3324080 or 3324227 => 1.8f,
        // Grizzly Bear, Brown Bear, Black Bear, Black Spider
        3205146 or 3321301 or 3205147 or 3205163 => 1.9f,
        // Rhinoceros, Cliff Valley gorilla king, Lizard, Cave Lizard, Animated Wood Buddha, Animated Stone Buddha, Animated Bronze Buddha, Animated Golden Buddha, Guardian Beast, White-eyed Tiger, Giant Tarantula, Frenzied Bear, Giant Lizard, Dragon Lizard, Green Stone Golem, Giant Lord, Cannibal crocodile, Mature cannibal crocodile, Ancient Tyrannosaurus Rex, Deinonychus, Stegosaur, Cliff valley lion king, Cliff valley tyrannosaurus king, Python, Life Stealing Spider, Ghost Puma, Mammoth, Lost Crusader, Mayan Pontifex, Hydra
        3205095 or 3324100 or 3205155 or 3205156 or 3205169 or 3205112 or 3205113 or 3205114 or
        3205094 or 3205120 or 3322005 or 3205148 or 3205157 or 3205158 or 3205074 or 3205075 or
        3324074 or 3324075 or 3324099 or 3324094 or 3324097 or 3324082 or 3324095 or 3324231 or
        3324232 or 3324233 or 3321501 or 3324236 or 3324237 or 3300007 => MostSpace,
        _ => OwnAnimals.Space(model),
    };

    public static float Between(int one, int other) => (Of(one) + Of(other)) / 2;
}
