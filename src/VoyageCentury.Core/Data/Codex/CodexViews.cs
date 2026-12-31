using System.Globalization;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data.Codex;

/// <summary>
/// The 3D pictures of a Codex page (docs/codex.md, "Models"): what the client builds for the page's model preview, with
/// the properties the server would send for it in the world. An item on a stock new character of the sex it is cut for
/// (both when it has a separate female model), as the handbook's worn pictures (Wiki/Export Items.Looks); a monster
/// with its weapon (MonsterArms); an NPC; a pet; a ship of the type as the fleet window shows it.
/// </summary>
public sealed partial class CodexBook
{
    private static readonly HashSet<string> Worn = ["BodyType", "Hat", "LeftHand", "RightHand"];

    private CodexView[] Views(string kind, string id)
    {
        try
        {
            return kind switch
            {
                "item" => ItemViews(id).ToArray(),
                "monster" => _monsterGroups[id] is { Count: > 0 } spawns && spawns[0].Model > 0 ? [MonsterView(spawns[0])] : [],
                "npc" => int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out int npc) && _data.Npcs.TryGetValue(npc, out NpcDefinition? n) && n.Model > 0
                    ? [new CodexView { Kind = "actor", Model = n.Model }] : [],
                "pet" => _pets.ByKey.TryGetValue(id, out PetSpecies? p) && p.Model > 0 ? [new CodexView { Kind = "actor", Model = p.Model }] : [],
                "ship" => int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out int model) && _ships.Find(model) is { } s ? [ShipView(s)] : [],
                _ => [],
            };
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException)
        {
            return [];
        }
    }

    private static CodexView MonsterView(MonsterDefinition m)
    {
        var view = new CodexView { Kind = "actor", Model = m.Model };
        if (MonsterArms.Of(m.Name) is { } arms) view.Props = [.. arms.Properties().Select(p => Prop(p.Key, p.Value))];
        return view;
    }

    /// <summary>A player's ship of this type: its tier's hull, no dye, the plain sail cloth, sails whole (as HandbookModels.Ship).</summary>
    private CodexView ShipView(ShipDefinition type) => new()
    {
        Kind = "ship", Model = type.Model,
        Props =
        [
            Prop("Model", type.Model), Prop("ShipModel", type.Model), Prop("S/Level", type.Tier), Prop("S/Color", 0),
            Prop("S/MastFront", type.MastFront), Prop("S/MastMiddle", type.MastMiddle), Prop("S/MastBack", type.MastBack),
            Prop("S/SailTex", _ships.Rules.SailClothOf(type)), Prop("S/Flag", 0), Prop("RatioSailHP", 100), Prop("HaveConsTask", 0),
        ],
    };

    /// <summary>
    /// The article on a new character of the first role group (first face and body, hair 1, nothing else worn): the sex it
    /// is cut for (NeedSex); one for each sex when it has a separate female model (WearModelF); else the man. Every slot the
    /// role ini's includes name is set (an unset one, e.g. ArmToxicLevel next to RightHand, leaves the hand empty). The stance is
    /// the one ClientSession.CurrentActionSet gives a character holding only this article.
    /// </summary>
    private IEnumerable<CodexView> ItemViews(string key)
    {
        string slot = ItemCatalog.Text(key, "WearProp");
        if (!Worn.Contains(slot)) yield break;
        int m = ItemCatalog.Number(key, "WearModel"), f = ItemCatalog.Number(key, "WearModelF");
        int? need = ItemCatalog.NeedSex(key);
        int[] sexes = need == ItemSex.Male ? [0] : need == ItemSex.Female ? [1] : f != 0 && f != m ? [0, 1] : [0];
        int color = ItemCatalog.Number(key, "WearColor");
        foreach (int sex in sexes)
        {
            int model = sex == 1 ? (f != 0 ? f : m) : (m != 0 ? m : f);
            if (model == 0) continue;
            int First(List<CreationChoice> list, int fallback) => list.FirstOrDefault(c => c.Sex == sex)?.Id ?? fallback;
            var look = new Dictionary<string, int>
            {
                ["Face"] = First(_data.Creation.Faces, 0), ["BodyType"] = First(_data.Creation.Bodies, 0),
                ["Hair"] = 1, ["HairColor"] = 1, ["TexColor"] = 0, ["Hat"] = 0, ["CapColor"] = 0,
                ["LeftHand"] = 0, ["RightHand"] = 0, ["ArmToxicLevel"] = 0, ["ActionSet"] = Stance(key),
            };
            look[slot] = model;
            if (slot == "BodyType") look["TexColor"] = color;
            else if (slot == "Hat") look["CapColor"] = color;
            yield return new CodexView
            {
                Label = sex == 1 ? "Women" : "Men", Kind = "actor", Model = First(_data.Creation.Roles, sex == 0 ? 3001001 : 3001002),
                Slot = slot, Props = look.Select(p => Prop(p.Key, p.Value)).ToArray(),
            };
        }
    }

    /// <summary>ClientSession.CurrentActionSet for a character holding only this article (Wiki/Export Items.Stance).</summary>
    private static int Stance(string key)
    {
        if (ClientSession.GatheringTool(key))
            return ClientSession.FishingNet(key) ? 0 : ItemCatalog.Text(key, "GatherSkill") == "SKILL_LUMBER" ? 1 : 3;
        if (ClientSession.HandCraftTool(key)) return ClientSession.HammerStance;
        return ItemCatalog.Number(key, "Kind") switch
        {
            5 => 4,
            6 => 2,
            7 => ClientSession.OneHanded(key) ? ClientSession.HandAxeStance : 1,
            8 => ClientSession.LongGun(key) ? 6 : 5,
            _ => 0,
        };
    }

    private static CodexProp Prop(string name, int value) => new() { N = name, V = value };
}
