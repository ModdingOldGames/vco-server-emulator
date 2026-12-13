using System;
using System.Collections.Generic;
using System.Globalization;
using System.Buffers.Binary;

namespace OpenVCO.Protocol
{
    /// <summary>One character slot of <see cref="ServerMsg.CharacterList"/>.</summary>
    public sealed class CharacterSlotInfo
    {
        public string Name { get; set; } = "";
        public int Role { get; set; }
        public int Face { get; set; }
        public int Body { get; set; }
        public int TexColor { get; set; }
        public int Hat { get; set; }
        public int CapColor { get; set; }
        public int Look6 { get; set; }
        public int Look7 { get; set; }
        public int HairColor { get; set; }
        public int Hair { get; set; }
    }

    public readonly struct IdSex
    {
        public IdSex(int id, int sex)
        {
            Id = id;
            Sex = sex;
        }

        public int Id { get; }
        public int Sex { get; }
    }

    public readonly struct DialogueLine
    {
        public DialogueLine(DialogueEntry type, int number, string text)
        {
            Type = type;
            Number = number;
            Text = text;
        }

        public DialogueEntry Type { get; }
        /// <summary>Option number (sent back in <see cref="ClientMsg.DialogueOption"/>) or 0 for text.</summary>
        public int Number { get; }
        public string Text { get; }
    }

    /// <summary>
    /// Builders for server to client messages with primitive arguments. The emulator's packet classes delegate here so the
    /// bytes on the wire have a single definition; test servers and tools can use them directly.
    /// </summary>
    public static class ServerPackets
    {
        public static byte[] Handshake()
        {
            var writer = new PacketWriter(ServerMsg.Handshake)
                .WriteUInt32(ProtocolConstants.SessionValue)
                .WriteUInt32(ProtocolConstants.NoObfuscation)
                .WriteUInt32(ProtocolConstants.HandshakeEcho);
            for (int i = 0; i < 32; i++) writer.WriteByte((byte)i);
            return writer.WriteZeros(20).ToArray();
        }

        public static byte[] ServerList(string name, string address, int port)
            => new PacketWriter(ServerMsg.ServerList)
                .WriteUInt32(1)
                .WriteFixedString(name, 32)
                .WriteUInt32(1)
                .WriteFixedString(address, 16)
                .WriteUInt32((uint)port)
                .ToArray();

        public static byte[] VerifyPicture(int width = 64, int height = 20)
        {
            var writer = new PacketWriter(ServerMsg.VerifyPicture).WriteUInt32((uint)width).WriteUInt32((uint)height);
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                    writer.WriteUInt32((x / 4 + y / 4) % 2 == 1 ? 0x00FFD060u : 0x00203040u);
            }
            return writer.ToArray();
        }

        public static byte[] Result(byte code) => new PacketWriter(ServerMsg.Result).WriteByte(code).ToArray();

        public const int CharacterListSize = 0x43 + 40 + ProtocolConstants.CharacterSlotSize;
        public const int CharacterNameOffset = 0x0f;
        public const int CharacterLookOffset = 0x43;

        /// <summary>
        /// Bounty Bay Online 1.9 layout of &lt;see cref="ServerMsg.CharacterList"/&gt;: the same header, a 300-byte "role valid
        /// string" at 0x0f (logged by the client, empty here), then 4 slots of 0x60 bytes from 0x13b: the 0.70 slot
        /// (name[32], 16 bytes, u32, look u32[10]) plus a state u32 at +0x5c (0x65 and 0x67 divert the client, 0 = normal).
        /// </summary>
        public const int Bbo19CharacterSlotsOffset = 0x13b;
        public const int Bbo19CharacterSlotSize = 0x60;
        public const int Bbo19CharacterSlots = 4;
        public const int Bbo19CharacterListSize = Bbo19CharacterSlotsOffset + Bbo19CharacterSlots * Bbo19CharacterSlotSize;

        public static byte[] CharacterList(IReadOnlyList<CharacterSlotInfo> characters, bool bbo19 = false)
        {
            byte[] body = new byte[bbo19 ? Bbo19CharacterListSize : CharacterListSize];
            body[0] = (byte)ServerMsg.CharacterList;
            BinaryPrimitives.WriteInt32LittleEndian(body.AsSpan(0x02, 4), ProtocolConstants.FreeGamePoints);
            BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(0x06, 4), ProtocolConstants.FreePlayDeadline);
            int slots = bbo19 ? Bbo19CharacterSlots : ProtocolConstants.CharacterSlots;
            for (int i = 0; i < Math.Min(characters.Count, slots); i++)
            {
                CharacterSlotInfo character = characters[i];
                // slot + CharacterNameOffset is where the slot's name starts
                int slot = bbo19 ? Bbo19CharacterSlotsOffset + Bbo19CharacterSlotSize * i - CharacterNameOffset : ProtocolConstants.CharacterSlotSize * i;
                byte[] name = Latin1.GetBytes(character.Name);
                Array.Copy(name, 0, body, slot + CharacterNameOffset, Math.Min(name.Length, 31));
                uint[] look =
                {
                    (uint)character.Role, (uint)character.Face, (uint)character.Body, (uint)character.TexColor, (uint)character.Hat,
                    (uint)character.CapColor, (uint)character.Look6, (uint)character.Look7, (uint)character.HairColor, (uint)character.Hair,
                };
                for (int k = 0; k < look.Length; k++)
                    BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(slot + CharacterLookOffset + 4 * k, 4), look[k]);
            }
            return body;
        }

        /// <summary>Character creation tables. Cities carry (scene id, description key).</summary>
        public static byte[] CreateInfo(IReadOnlyList<IdSex> roles, IReadOnlyList<IdSex> faces, IReadOnlyList<IdSex> bodies, int skillCount,
            IReadOnlyList<IdSex> cities)
        {
            var writer = new PacketWriter(ServerMsg.CreateInfo)
                .WriteUInt32((uint)skillCount)
                .WriteUInt32((uint)roles.Count)
                .WriteUInt32((uint)faces.Count)
                .WriteUInt32((uint)bodies.Count)
                .WriteUInt32((uint)skillCount)
                .WriteUInt32((uint)cities.Count);
            foreach (IdSex role in roles) writer.WriteUInt32((uint)role.Id).WriteUInt32((uint)role.Sex);
            foreach (IdSex face in faces) writer.WriteUInt32((uint)face.Id).WriteUInt32((uint)face.Sex);
            foreach (IdSex body in bodies) writer.WriteUInt32((uint)body.Id).WriteUInt32((uint)body.Sex);
            for (int i = 0; i < skillCount; i++) writer.WriteUInt32((uint)i).WriteUInt32(0);
            foreach (IdSex city in cities) writer.WriteUInt32((uint)city.Id).WriteUInt32((uint)city.Sex);
            return writer.ToArray();
        }

        public static byte[] PropertyTable(IReadOnlyList<PropertyDefinition> definitions)
        {
            var writer = new PacketWriter(ServerMsg.PropertyTable).WriteUInt16((ushort)definitions.Count);
            foreach (PropertyDefinition definition in definitions)
                writer.WriteFixedString(definition.Name, 16).WriteByte((byte)definition.Type);
            return writer.ToArray();
        }

        public static byte[] OwnProperties(PropertySchema schema, IReadOnlyDictionary<string, object> values)
            => schema.WriteValues(new PacketWriter(ServerMsg.OwnProperties), values).ToArray();

        public static byte[] ObjectProperties(PropertySchema schema, int objectId, IReadOnlyDictionary<string, object> values)
            => schema.WriteValues(new PacketWriter(ServerMsg.ObjectProperties).WriteUInt32((uint)objectId), values).ToArray();

        public static byte[] SceneState(PropertySchema schema, IReadOnlyDictionary<string, object> values)
            => schema.WriteValues(new PacketWriter(ServerMsg.SceneState), values).ToArray();

        public static byte[] TableCreate(TableDefinition table)
        {
            var writer = new PacketWriter(ServerMsg.TableCreate)
                .WriteFixedString(table.Name, 16)
                .WriteByte(table.Id)
                .WriteByte((byte)table.Columns.Length);
            foreach (TableColumn column in table.Columns)
                writer.WriteFixedString(column.Name, 16).WriteByte((byte)column.Type);
            return writer.ToArray();
        }

        public static byte[] TableRows(TableDefinition table, IReadOnlyList<object[]> rows)
        {
            var writer = new PacketWriter(ServerMsg.TableRows).WriteByte(table.Id).WriteUInt16((ushort)rows.Count);
            foreach (object[] row in rows)
            {
                for (int i = 0; i < table.Columns.Length; i++)
                    PropertySchema.WriteValue(writer, table.Columns[i].Type, row[i]);
            }
            return writer.ToArray();
        }

        public static byte[] TableUpdateCell(TableDefinition table, int row, int column, object value)
        {
            var writer = new PacketWriter(ServerMsg.TableUpdateRow).WriteByte(table.Id).WriteUInt16(1)
                .WriteInt16((short)row).WriteByte((byte)column);
            return PropertySchema.WriteValue(writer, table.Columns[column].Type, value).ToArray();
        }

        public static byte[] TableDeleteRow(TableDefinition table, int row)
            => new PacketWriter(ServerMsg.TableDeleteRow).WriteByte(table.Id).WriteUInt16((ushort)row).ToArray();

        public static byte[] TableClear(TableDefinition table) => new PacketWriter(ServerMsg.TableClear).WriteByte(table.Id).ToArray();

        public static byte[] ViewCreate(int view, int capacity)
            => new PacketWriter(ServerMsg.ViewCreate).WriteByte((byte)view).WriteByte(0).WriteUInt16((ushort)capacity).ToArray();

        public static byte[] ViewDelete(int view) => new PacketWriter(ServerMsg.ViewDelete).WriteByte((byte)view).ToArray();

        public static byte[] ViewAddItem(PropertySchema schema, int view, int index, IReadOnlyDictionary<string, object> values)
            => schema.WriteValues(new PacketWriter(ServerMsg.ViewAddItem).WriteByte((byte)view).WriteUInt32(0).WriteUInt32((uint)index), values).ToArray();

        public static byte[] ViewUpdateItem(PropertySchema schema, int view, int index, IReadOnlyDictionary<string, object> values)
            => schema.WriteValues(new PacketWriter(ServerMsg.ViewUpdateItem).WriteByte((byte)view).WriteUInt32((uint)index), values).ToArray();

        public static byte[] ViewProperties(PropertySchema schema, int view, IReadOnlyDictionary<string, object> values)
            => schema.WriteValues(new PacketWriter(ServerMsg.ViewProperties).WriteByte((byte)view), values).ToArray();

        public static byte[] ViewRemoveItem(int view, int index)
            => new PacketWriter(ServerMsg.ViewRemoveItem).WriteByte((byte)view).WriteUInt32((uint)index).ToArray();

        public static byte[] EnterScene(int scene, int playerId = ProtocolConstants.SelfObjectId)
            => new PacketWriter(ServerMsg.EnterScene)
                .WriteUInt32((uint)playerId).WriteUInt32(0).WriteUInt32(0).WriteUInt32((uint)scene)
                .ToArray();

        public static byte[] LeaveScene() => new PacketWriter(ServerMsg.LeaveScene).ToArray();

        public static byte[] CreateObject(int objectId, ObjectKind kind, int model, int serial = 0)
            => new PacketWriter(ServerMsg.CreateObject)
                .WriteUInt32((uint)objectId).WriteUInt32((uint)serial).WriteByte((byte)kind).WriteUInt32((uint)model)
                .ToArray();

        public static byte[] RemoveObject(int objectId, int serial = 0)
            => new PacketWriter(ServerMsg.RemoveObject).WriteUInt32((uint)objectId).WriteUInt32((uint)serial).ToArray();

        public static byte[] ShowObject(int objectId, bool visible = true)
            => new PacketWriter(ServerMsg.ShowObject).WriteUInt32((uint)objectId).WriteByte(visible ? (byte)1 : (byte)0).ToArray();

        public static byte[] PlayAction(int objectId, int action, bool attack = false)
            => new PacketWriter(attack ? ServerMsg.AttackAction : ServerMsg.PlayAction)
                .WriteUInt32((uint)objectId).WriteUInt16((ushort)action).WriteZeros(8)
                .ToArray();

        public static byte[] TimedAction(int objectId, int action, int milliseconds)
            => new PacketWriter(ServerMsg.TimedAction)
                .WriteUInt32((uint)objectId).WriteUInt16((ushort)action).WriteUInt32(0).WriteUInt32((uint)milliseconds)
                .ToArray();

        /// <summary>state is the emulator's sail state; the wire byte is state + 2.</summary>
        public static byte[] SailState(int objectId, int state)
            => new PacketWriter(ServerMsg.SailState).WriteUInt32((uint)objectId).WriteByte((byte)(state + 2)).ToArray();

        public static byte[] SetObjectPosition(int objectId, float x, float y, float z, int heading)
            => new PacketWriter(ServerMsg.SetObjectPosition)
                .WriteByte(1)
                .WriteUInt32((uint)objectId)
                .WriteSingle(x).WriteSingle(y).WriteSingle(z)
                .WriteUInt16((ushort)heading)
                .ToArray();

        public static byte[] MoveObject(int objectId, float destX, float destZ, float speed, int heading, int action = 0, int turn = 0)
            => new PacketWriter(ServerMsg.MoveObject)
                .WriteByte(1)
                .WriteUInt32((uint)objectId)
                .WriteSingle(destX).WriteSingle(destZ)
                .WriteUInt16((ushort)Math.Clamp((int)(speed * 100), 0, 65535))
                .WriteUInt16((ushort)heading)
                .WriteInt16((short)Math.Clamp(turn, short.MinValue, short.MaxValue))
                .WriteUInt16((ushort)action)
                .ToArray();

        public static byte[] PlaceObject(int objectId, float x, float y, float z, float? destX = null, float? destZ = null,
            float speed = 0f, int action = 0, int orient = 0, int? destOrient = null, int turn = 0)
            => new PacketWriter(ServerMsg.PlaceObject)
                .WriteUInt32((uint)objectId)
                .WriteSingle(x).WriteSingle(y).WriteSingle(z)
                .WriteUInt16((ushort)orient)
                .WriteSingle(destX ?? x).WriteSingle(destZ ?? z)
                .WriteUInt16((ushort)Math.Clamp((int)(speed * 100), 0, 65535))
                .WriteUInt16((ushort)(destOrient ?? orient))
                .WriteInt16((short)Math.Clamp(turn, short.MinValue, short.MaxValue))
                .WriteUInt16((ushort)action)
                .ToArray();

        public static byte[] Chat(int speakerId, string text)
            => new PacketWriter(ServerMsg.Chat).WriteUInt32((uint)speakerId).WriteCString(text).ToArray();

        public static byte[] SystemMessage(string text, SystemMessageKind kind = SystemMessageKind.Information)
            => new PacketWriter(ServerMsg.SystemMessage).WriteByte((byte)kind).WriteCString(text).ToArray();

        public static byte[] Script(int objectId, string text, int secondObjectId = 0)
            => new PacketWriter(ServerMsg.Script).WriteUInt32((uint)objectId).WriteUInt32((uint)secondObjectId).WriteCString(text).ToArray();

        public static byte[] FloatingText(int objectId, string text, uint colour, string? effect = null, float x = 0, float y = 0, float z = 0)
        {
            string script = "3DA\ninfo " + text + "\ncolo " + (colour & 0xffffff).ToString("x6", CultureInfo.InvariantCulture) + "\n";
            if (effect != null)
            {
                script += string.Format(CultureInfo.InvariantCulture, "weff {0}\nx {1:F2}\ny {2:F2}\nz {3:F2}\n", effect, x, y, z);
            }
            return Script(objectId, script);
        }

        /// <summary>The "3DA" effect without a number (SpecialEffect.ini section, e.g. "wound", "uplevel0"): what bystanders
        /// see of a hit that is not theirs; the 0.70 client draws every number it is sent (wn_3dwnd 0x3fd), so who sees the
        /// number is the server's choice.</summary>
        public static byte[] Effect(int objectId, string effect, float x = 0, float y = 0, float z = 0)
            => Script(objectId, string.Format(CultureInfo.InvariantCulture, "3DA\nweff {0}\nx {1:F2}\ny {2:F2}\nz {3:F2}\n", effect, x, y, z));

        public static byte[] ServiceChat(string sender, string text)
            => new PacketWriter(ServerMsg.ServiceChat).WriteUInt32(0).WriteFixedString(sender, 32).WriteCString(text).ToArray();

        public static byte[] NpcDialogue(int objectId, IReadOnlyList<DialogueLine> entries)
        {
            var writer = new PacketWriter(ServerMsg.NpcDialogue).WriteUInt32((uint)objectId).WriteUInt32(0).WriteByte((byte)Math.Min(entries.Count, 255));
            foreach (DialogueLine entry in entries)
            {
                byte[] bytes = Latin1.GetBytes(entry.Text);
                writer.WriteByte((byte)entry.Type).WriteInt16((short)entry.Number).WriteInt16((short)bytes.Length).WriteBytes(bytes);
            }
            return writer.WriteByte(0).WriteInt16(0).WriteInt16(0).WriteByte(0).ToArray();
        }

        public static byte[] MailAcknowledge() => new PacketWriter(ServerMsg.MailAcknowledge).ToArray();
    }
}
