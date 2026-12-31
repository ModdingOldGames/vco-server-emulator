using System.Buffers.Binary;
using System.Text.Json;
using OpenVCO.Protocol;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Protocol;

/// <summary>
/// Our own item, ship and prop models have ids no 0.70 install knows (docs/models.md section 10). A session whose client did
/// not say at login that it draws them (<see cref="ClientPackets.DrawsItemModels"/>) is sent the 0.70 model each one stands
/// in for instead. This is the last step before a message goes out, so server data and saves hold the real id and nobody
/// else has to think about it. data/game/item-models.json maps id to 0.70 id, the same table as the client's
/// StreamingAssets/ItemModels/fallbacks.json; an id of ours it lacks gets a plain model of its kind.
/// </summary>
public sealed class ItemModelFallbacks
{
    public const string File = "item-models.json";

    private readonly IReadOnlyDictionary<int, int> _table;

    public ItemModelFallbacks(IReadOnlyDictionary<int, int> table) => _table = table;

    public static ItemModelFallbacks Load(string path)
    {
        var table = new Dictionary<int, int>();
        if (System.IO.File.Exists(path))
            foreach (var (key, value) in JsonSerializer.Deserialize<Dictionary<string, int>>(System.IO.File.ReadAllText(path)) ?? [])
            {
                if (int.TryParse(key, out int id) && Default(id) != 0 && value > 0 && Default(value) == 0 && !IsCarried(value)) table[id] = value;
                else Log.Warn("Content", $"{File}: \"{key}\": {value} is not one of our model ids with a 0.70 model; ignored");
            }
        return new ItemModelFallbacks(table);
    }

    /// <summary>The 0.70 model for an id of ours, 0 (an empty hand) for a carried thing; any other id is returned as it is.</summary>
    public int For(int id) => IsCarried(id) ? 0 : Default(id) is var plain && plain == 0 ? id : _table.GetValueOrDefault(ModelOf(id), plain);

    /// <summary>A weapon's colour is part of its number (4920010 = model 4900010 in colour 2, <see cref="WeaponColour"/>); the
    /// last hundred is the test models'.</summary>
    public static int ModelOf(int id) => id is >= 4900001 and < 4949900 ? 4900000 + (id - 4900000) % 10000 : id;

    /// <summary>Colours 0-4 of a weapon model of ours (client ItemModelIds.Model).</summary>
    public static int WeaponColour(int model, int colour) => model is >= 4900001 and <= 4909999 && colour is > 0 and <= 4 ? model + colour * 10000 : model;

    /// <summary>What NPCs hold for looks only (a parasol): RightHand values 4995001-4995999 and their colours 1 and 2 after
    /// them. 0.70 has nothing like it, so other clients are sent none.</summary>
    public static bool IsCarried(int id) => id is >= 4995001 and <= 4997999;

    /// <summary>The RightHand value of a carried model of ours in colour 0-2 (client ItemModelIds.Model).</summary>
    public static int CarriedColour(int model, int colour) => model is >= 4995001 and <= 4995999 && colour is > 0 and <= 2 ? model + colour * 1000 : model;

    /// <summary>0.70 has hull textures for S/Color 0-3 (TEXTURES\object\ship\0..3); its hull 2011032 has nothing to fall back on
    /// for any other number.</summary>
    private const int LastHullColour070 = 3;

    private static bool IsShip(int id) => id is >= 2019001 and <= 2019999;

    /// <summary>The plain 0.70 model of an own id's kind, or 0 for an id outside our ranges (the ranges of the client's
    /// ItemModelIds: weapons, hats, props, bodies with odd male and even female ids, ships, sail cloths, animals).</summary>
    private static int Default(int id) => id switch
    {
        >= 4900001 and <= 4949999 => 4000039,
        >= 4950001 and <= 4989999 => 4000192,
        >= 4990001 and <= 4994999 => 4000254,
        >= 3490001 and <= 3499999 => id % 2 == 0 ? 3401002 : 3401001,
        >= 2019001 and <= 2019999 => 2011001,
        >= 2990001 and <= 2990999 => 2900000, // a sail cloth: the plain one
        4998903 or 4998904 or 4998905 => 3205098, // our apes: the gorilla
        >= Data.OwnAnimals.FirstWild and <= Data.OwnAnimals.LastWild => 3300028, // a wild animal: the wolf
        >= Data.OwnAnimals.First and <= Data.OwnAnimals.Last => 3205096, // a tame one: the zebra
        _ => 0,
    };

    /// <summary>The message with every model id of ours replaced, or the same array when it has none. A replaced body or hat
    /// loses its dye number, which counts our variants and not the 0.70 model's; a hull keeps 0-3, which 0.70 has too.</summary>
    public byte[] Rewrite(byte[] body, PropertySchema schema)
    {
        if (body.Length < 2) return body;
        switch ((ServerMsg)BinaryPrimitives.ReadUInt16LittleEndian(body))
        {
            case ServerMsg.CreateObject: return Replace(body, 11);
            case ServerMsg.CharacterList when body.Length == ServerPackets.CharacterListSize: return Characters(body);
            case ServerMsg.OwnProperties:
            case ServerMsg.SceneState: return Properties(body, 2, schema);
            case ServerMsg.ViewProperties: return Properties(body, 3, schema);
            case ServerMsg.ObjectProperties: return Properties(body, 6, schema);
            case ServerMsg.ViewUpdateItem: return Properties(body, 7, schema);
            case ServerMsg.ViewAddItem: return Properties(body, 11, schema);
            default: return body;
        }
    }

    private byte[] Characters(byte[] body)
    {
        byte[] result = body;
        for (int slot = 0; slot < ProtocolConstants.CharacterSlots; slot++)
        {
            int look = ServerPackets.CharacterLookOffset + slot * ProtocolConstants.CharacterSlotSize;
            foreach (int part in new[] { 2, 4 }) // body, dye, hat, dye
            {
                if (look + 4 * part + 8 > body.Length) return result;
                byte[] changed = Replace(result, look + 4 * part);
                if (changed == result) continue;
                changed.AsSpan(look + 4 * part + 4, 4).Clear();
                result = changed;
            }
        }
        return result;
    }

    private byte[] Properties(byte[] body, int start, PropertySchema schema)
    {
        byte[] result = body;
        int at = start + 2, texColor = -1, capColor = -1, hullColor = -1;
        bool clothes = false, hat = false, hull = false;
        for (int n = body.Length >= at ? BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(start)) : 0; n > 0 && at + 2 <= body.Length; n--)
        {
            if (schema.At(BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(at))) is not { } property) break;
            at += 2;
            int size = property.Type switch
            {
                PropertyType.U8 => 1,
                PropertyType.U16 => 2,
                PropertyType.U32 or PropertyType.Float => 4,
                PropertyType.String => at < body.Length ? 1 + body[at] : 1,
                _ => at + 2 <= body.Length ? 2 + BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(at)) : 2,
            };
            if (at + size > body.Length) break;
            switch (property.Name)
            {
                case "TexColor": texColor = at; break;
                case "CapColor": capColor = at; break;
                case "S/Color" when property.Type == PropertyType.U32: hullColor = at; break;
                case "Model" or "ModelID" or "LandModel" or "ShipModel" or "BodyType" or "Hat" or "LeftHand" or "RightHand" or "S/SailTex" when property.Type == PropertyType.U32:
                    byte[] changed = Replace(result, at);
                    if (changed == result) break;
                    hull |= IsShip(BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(at)));
                    result = changed;
                    clothes |= property.Name == "BodyType";
                    hat |= property.Name == "Hat";
                    break;
            }
            at += size;
        }
        // little endian: clearing the low byte is enough for a dye number, whatever its width
        if (clothes && texColor >= 0) result[texColor] = 0;
        if (hat && capColor >= 0) result[capColor] = 0;
        if (hull && hullColor >= 0 && BinaryPrimitives.ReadUInt32LittleEndian(result.AsSpan(hullColor)) > LastHullColour070) result.AsSpan(hullColor, 4).Clear();
        return result;
    }

    private byte[] Replace(byte[] body, int at)
    {
        if (at + 4 > body.Length) return body;
        int id = BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(at)), stock = For(id);
        if (stock == id) return body;
        // a broadcast shares one array between its receivers
        var copy = (byte[])body.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(copy.AsSpan(at), stock);
        return copy;
    }
}
