using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Data;

/// <summary>
/// A bot's own face, hair colour and sex (Soldier96, 2026-12-26: "nearly all bots wear the default face"). All keep by the
/// name, so the simulated captain, his live session and his portrait everywhere show the same man, on every server and for
/// ever. The hair itself (0 / 1 / 2 are the cuts under a hat, chosen by the client) is left alone.
/// </summary>
public static class BotLooks
{
    /// <summary>Version of the look in a bot's record (<see cref="CharacterRecord.BotLook"/>): 1 = face and hair colour by name,
    /// 2 = the sex fits the name and white hair is rare.</summary>
    public const int Version = 2;

    /// <summary>The hair colours the character creation offers (TEXTURES/object/actor/head/0..4); the last one is white on
    /// every head, and one bot in ten has it.</summary>
    public const int HairColors = 5, White = 4;

    /// <summary>The simple level 1 clothes of a hosted bot, men's and women's cut; one in six wears what a new character does.
    /// The Arabian Battle Uniform is not among them: its hood hides face and hair.</summary>
    private static readonly (string Man, string Woman)[] Clothes =
    [
        ("IDName00000643", "IDName00000644"), // European Casual Dress
        ("IDName00000651", "IDName00000652"), // European Battle Uniform
        ("IDName00000657", "IDName00000658"), // Peddler Dress
        ("IDName00000659", "IDName00000660"), // European Sailor Uniform
        ("IDName00000661", "IDName00000662"), // Arabian Sailor Uniform
    ];

    /// <summary>Once per bot: the sex of his name, a face of that sex and the people he already has, and a hair colour. An
    /// operator who set the share of women (CharacterModels.BalancedFemalePercent) keeps it: then the sex stays. True when the
    /// record changed.</summary>
    public static bool Settle(CharacterRecord record, GameData data, CharacterModelSettings models)
    {
        if (record.BotLook >= Version) return false;
        record.BotLook = Version;
        CreationData creation = data.Creation;
        uint hash = Hash(record.Name);
        bool woman = CharacterSex.IsFemale(record);
        bool wanted = models.BalancedFemalePercent == null && BotNames.IsWoman(record.Name) is { } fits ? fits : woman;
        int group = creation.Faces.FirstOrDefault(face => face.Id == record.Face)?.Group ?? creation.Groups.FirstOrDefault();
        List<CreationChoice> faces = creation.Faces.Where(face => face.Sex == (wanted ? 1 : 0) && face.Group == group).ToList();
        if (faces.Count > 0)
        {
            record.Face = faces[(int)(hash % (uint)faces.Count)].Id;
            hash /= (uint)faces.Count;
        }
        record.HairColor = (int)(hash % HairColors);
        hash /= HairColors;
        if (record.HairColor == White && hash % 2 == 0) record.HairColor = (int)(hash / 2 % White);
        if (faces.Count == 0 || wanted == woman) return true;
        CharacterSex.Repair(record, creation);
        // the character packs are women; a new woman may draw one as any other does
        record.CharModel = CharacterModels.ForBot(models, wanted, new Random((int)(Hash(record.Name) & int.MaxValue)));
        foreach (int view in new[] { ViewId.Equipped, ViewId.BagEquip })
            foreach (ItemStack item in record.Bags?.GetValueOrDefault(view)?.Values.ToList() ?? [])
                if (ItemSex.OtherCut(item.Name, wanted, data.NameOf) is { } cut) (item.Name, item.Photo) = (cut, data.PhotoOf(cut));
        return true;
    }

    /// <summary>A hosted "bot..." character: sex by name, one of the two peoples and simple clothes, all by the name.
    /// <paramref name="look"/> is the operator's own share of women and packs, if he set one.</summary>
    public static CharacterRecord Hosted(string name, GameData data, CharacterModelSettings models, (CreationChoice Role, string Model)? look)
    {
        CreationData creation = data.Creation;
        uint hash = Hash(name);
        bool woman = BotNames.IsWoman(name) ?? hash % 2 == 0;
        List<CreationChoice> roles = creation.Roles.Where(choice => choice.Sex == (woman ? 1 : 0)).ToList();
        CreationChoice role = look?.Role ?? (roles.Count > 0 ? roles[(int)(hash / 2 % (uint)roles.Count)] : creation.Roles[0]);
        var record = new CharacterRecord
        {
            Name = name, Role = role.Id, Face = creation.FaceFor(role).Id, Body = creation.BodyFor(role).Id, CharModel = look?.Model ?? "",
        };
        Settle(record, data, models);
        int choice = (int)(hash / 7 % (uint)(Clothes.Length + 1));
        if (choice == Clothes.Length || record.CharModel.Length > 0) return record;
        string garment = role.Sex == 1 ? Clothes[choice].Woman : Clothes[choice].Man;
        record.Bags = new() { [ViewId.Equipped] = new() { [ClothesSlot] = new ItemStack { Name = garment, Photo = data.PhotoOf(garment), Amount = 1 } } };
        return record;
    }

    /// <summary>The cell of the worn clothes (gear class 2, ClientSession.MoveGear).</summary>
    private const int ClothesSlot = 2;

    private static uint Hash(string name)
    {
        uint hash = 2166136261;
        foreach (char letter in name) hash = (hash ^ char.ToLowerInvariant(letter)) * 16777619;
        return hash ^ hash >> 15;
    }
}
