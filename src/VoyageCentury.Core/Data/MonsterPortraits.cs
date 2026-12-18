namespace VoyageCentury.Core.Data;

/// <summary>
/// The portrait a monster's target frame shows (its Photo property): TEXTURES/interface/icon/&lt;model&gt;.tga like a person's, so
/// the model id. Ten 0.70 monster models have no icon of their own and showed an empty frame (NPC-01: Sealed Firewolf Leader,
/// Black Widow). Two reuse another model's mesh, so that model's icon is theirs; for the others the closest-looking monster
/// with an icon stands in [estimate]. Mayan Grave Robber (3324246, black and gold armour) has no fitting picture and stays
/// empty (docs/backlog.md).
/// </summary>
public static class MonsterPortraits
{
    private static readonly Dictionary<int, int> Substitute = new()
    {
        [3300034] = 3300033,   // Jackal ("diyuquan"): its ini draws the Wolf Lord's mesh object\3300033 [client, high]
        [3300035] = 3205099,   // Spotted / White Tiger ("gosttiger"): its ini draws object\3205099, the tiger with an icon [client, high]
        [3324144] = 3324109,   // Grave skeleton guardian: its texture is the red-masked grey-haired man of icon 3324109 [client, high]
        [3300039] = 3300033,   // Guardian / Sealed Firewolf: a wolf; the Wolf Lord's portrait [estimate]
        [3300040] = 3205099,   // Guardian Elf Tiger: a tiger; the tiger portrait [estimate]
        [3322001] = 3322004,   // Black Widow / Poisonous Tarantula: the Giant Tarantula of the same spider family 33220xx [estimate]
        [3324011] = 3324013,   // Mausoleum Guard Captain (black-haired woman in a red Chinese dress): the War Dancer's face [estimate]
        [3324010] = 3324245,   // Mausoleum Phoenix / Tiger Guard (fair-haired woman): the fair-haired portrait 3324245 [estimate]
    };

    /// <summary>The icon id of the monster model's portrait.</summary>
    public static int Of(int model) => Substitute.TryGetValue(model, out int photo) ? photo : model;

    /// <summary>Models whose portrait is borrowed from another model.</summary>
    public static IReadOnlyDictionary<int, int> Borrowed => Substitute;
}
