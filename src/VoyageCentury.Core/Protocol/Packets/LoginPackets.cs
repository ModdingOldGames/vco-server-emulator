using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Protocol.Packets;

/// <summary>Login-phase packets. Wire layouts are defined once in <see cref="ServerPackets"/> (OpenVCO.Protocol).</summary>
public static class LoginPackets
{
    public static byte[] Handshake() => ServerPackets.Handshake();

    public static byte[] ServerList(string name, string address, int port) => ServerPackets.ServerList(name, address, port);

    public static byte[] VerifyPicture(int width = 64, int height = 20) => ServerPackets.VerifyPicture(width, height);

    public static byte[] Result(byte code) => ServerPackets.Result(code);

    public static byte[] CharacterList(IReadOnlyList<CharacterRecord> characters, ProtocolVersion version = ProtocolVersion.Beta121)
        => ServerPackets.CharacterList(characters.Select(Slot).ToList(), bbo19: version == ProtocolVersion.Bbo19);

    public static CharacterSlotInfo Slot(CharacterRecord character)
    {
        WornLook worn = WornLook.Of(character);
        return new CharacterSlotInfo
        {
            Name = character.Name,
            Role = character.Role,
            Face = character.Face,
            Body = worn.Body,
            TexColor = worn.TexColor,
            Hat = worn.Hat,
            CapColor = worn.CapColor,
            HairColor = character.HairColor,
            Hair = character.Hair,
        };
    }

    public static byte[] CreateInfo(CreationData creation)
        => ServerPackets.CreateInfo(
            creation.Roles.Select(role => new IdSex(role.Id, role.Key)).ToList(),
            creation.Faces.Select(face => new IdSex(face.Id, face.Key)).ToList(),
            creation.Bodies.Select(body => new IdSex(body.Id, body.Key)).ToList(),
            creation.Skills.Count,
            creation.WireCities().Select(city => new IdSex(city.City, city.Key)).ToList());

    public static byte[] PropertyTableDefinition() => ServerPackets.PropertyTable(PropertyTable.Definitions);

    public static byte[] OwnProperties(IReadOnlyDictionary<string, object> values) => ServerPackets.OwnProperties(PropertyTable.Schema, values);

    public static byte[] TableCreate(TableDefinition table) => ServerPackets.TableCreate(table);
}
