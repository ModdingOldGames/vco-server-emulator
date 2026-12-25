using OpenVCO.Protocol;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The clothes a new character stands in, as an article (player wish of ghost35, approved by the owner on 2026-12-24). In 0.70
/// they are the character's body itself (scenes/Login.ini [RoleN] BodyType 3401001 / 3401002, 3402001 / 3402002), so they
/// never came off. Here every real player gets them once (<see cref="CharacterRecord.HasStarterClothes"/>) and can take them
/// off, store, trade and lose them; a tailor sells them again (data/game/research-070/reborn-clothes.json). Who wears no
/// garment after that is drawn on 0.70's own undressed bodies: the men's bare chest and shorts 3401003 / 3402003, the women's
/// strap top and short skirt 3401004 / 3402004. Bots never get the article and stay in their base body, which is dressed.
/// </summary>
public static class StarterClothes
{
    public const string European = "OVR321", Arabian = "OVR322";
    private const int EuropeanBodies = 3401, ArabianBodies = 3402, ArabianFaces = 3102;

    public static bool Is(string article) => article is European or Arabian;

    /// <summary>The starter clothes of the character's body group.</summary>
    public static string For(CharacterRecord character) => Group(character) == ArabianBodies ? Arabian : European;

    /// <summary>What the character is drawn on without a garment: its base body (the starter clothes) until it has received them
    /// as an article, the undressed body of its group and sex from then on.</summary>
    public static int BodyWithoutGarment(CharacterRecord character)
        => character.HasStarterClothes ? Group(character) * 1000 + (CharacterSex.IsFemale(character) ? 4 : 3) : character.Body;

    /// <summary>True when the character wears a garment (the starter clothes are one).</summary>
    public static bool Dressed(CharacterRecord character)
        => character.Bags?.GetValueOrDefault(ViewId.Equipped)?.Values.Any(item => ItemCatalog.Text(item.Name, "WearProp") == "BodyType") == true;

    private static int Group(CharacterRecord character)
        => character.Body / 1000 is EuropeanBodies or ArabianBodies ? character.Body / 1000
            : character.Face / 1000 == ArabianFaces ? ArabianBodies : EuropeanBodies;
}
