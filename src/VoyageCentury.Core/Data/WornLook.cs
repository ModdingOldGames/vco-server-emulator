using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Data;

public readonly record struct WornLook(int Body, int TexColor, int Hat, int CapColor, int LeftHand, int RightHand)
{
    public static WornLook Of(CharacterRecord character)
    {
        var look = new WornLook(StarterClothes.BodyWithoutGarment(character), 0, 0, 0, 0, 0);
        if (character.Bags == null || !character.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)) return look;
        bool female = CharacterSex.IsFemale(character);
        foreach ((int slot, ItemStack item) in worn.OrderBy(pair => pair.Key))
        {
            int model = ItemCatalog.Number(item.Name, female ? "WearModelF" : "WearModel");
            if (model == 0) continue;
            int color = ItemCatalog.Number(item.Name, "WearColor");
            look = ItemCatalog.Text(item.Name, "WearProp") switch
            {
                "RightHand" when slot == ViewId.OffHandSlot => look with { LeftHand = model },
                "BodyType" => look with { Body = model, TexColor = color },
                "Hat" => look with { Hat = model, CapColor = color },
                "LeftHand" => look with { LeftHand = model },
                "RightHand" => look with { RightHand = model },
                _ => look,
            };
        }
        return look;
    }

    public IEnumerable<(string Name, int Value)> Properties() =>
    [
        ("BodyType", Body), ("TexColor", TexColor), ("Hat", Hat), ("CapColor", CapColor), ("LeftHand", LeftHand), ("RightHand", RightHand),
    ];
}
