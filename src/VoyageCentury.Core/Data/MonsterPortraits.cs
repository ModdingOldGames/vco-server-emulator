namespace VoyageCentury.Core.Data;

/// <summary>
/// The portrait a monster's target frame shows (its Photo property): TEXTURES/interface/icon/&lt;model&gt;.tga like a person's, so
/// the model id. Nine 0.70 monster models that spawn have no icon of their own and showed an empty frame (NPC-01). Where 0.70 has
/// a picture of the same creature, it stands in; the other models keep their own number, and the client draws the portrait from
/// the model itself (CreaturePortraits), as it does for any later model without an icon. Until 2026-12-26 the Guardian Firewolf
/// (a ghoul in a robe) borrowed a wolf, the Guardian Elf Tiger (a stooped sorcerer) a tiger, and the Mausoleum Guards other
/// people's faces; the Mayan Grave Robber had none; the Black Widow borrowed the icon the Poisonous Tarantula has.
/// </summary>
public static class MonsterPortraits
{
    private static readonly Dictionary<int, int> Substitute = new()
    {
        [3300035] = 3205099,   // Spotted / White Tiger ("gosttiger"): its ini draws object\3205099, the tiger with an icon [client, high]
        [3324144] = 3324109,   // Grave skeleton guardian: its texture is the red-masked grey-haired man of icon 3324109 [client, high]
    };

    /// <summary>The icon id of the monster model's portrait.</summary>
    public static int Of(int model) => Substitute.TryGetValue(model, out int photo) ? photo : model;

    /// <summary>Models whose portrait is borrowed from another model.</summary>
    public static IReadOnlyDictionary<int, int> Borrowed => Substitute;
}
