using System;
using System.Collections.Generic;

namespace OpenVCO.Protocol
{
    public sealed record HandshakeMessage(uint Session, uint Mode, uint Echo, byte[] Key, byte[] Tail)
    {
        public bool Scrambled => Mode != ProtocolConstants.NoObfuscation;
    }

    public sealed record ServerEntry(string Name, uint Status, string Address, int Port);

    public sealed record ServerListMessage(IReadOnlyList<ServerEntry> Servers);

    public sealed record VerifyPictureMessage(int Width, int Height, uint[] Pixels);

    public sealed record ResultMessage(LoginResult Code);

    public sealed record CharacterListMessage(int GamePoints, uint PlayDeadline, IReadOnlyList<CharacterSlotInfo?> Slots)
    {
        public int Count
        {
            get
            {
                int count = 0;
                foreach (CharacterSlotInfo? slot in Slots) if (slot != null) count++;
                return count;
            }
        }
    }

    public sealed record CreateInfoMessage(IReadOnlyList<IdSex> Roles, IReadOnlyList<IdSex> Faces, IReadOnlyList<IdSex> Bodies, int SkillCount,
        IReadOnlyList<IdSex> Cities);

    public sealed record EnterSceneMessage(int PlayerId, uint Unknown1, uint Unknown2, int SceneId);

    public sealed record CreateObjectMessage(int ObjectId, int Serial, ObjectKind Kind, int Model);

    public sealed record RemoveObjectMessage(int ObjectId, int Serial);

    public sealed record PropertiesMessage(int ObjectId, Dictionary<string, object> Values);

    public sealed record ShowObjectMessage(int ObjectId, bool Visible);

    public sealed record ActionMessage(ServerMsg Kind, int ObjectId, int Action, uint Milliseconds);

    public sealed record SailStateMessage(int ObjectId, int State);

    /// <summary>0x2a place (full state), 0x2b move (destination only), 0x2c set position (teleport).</summary>
    public sealed record PlacementMessage(ServerMsg Kind, int ObjectId, float X, float Y, float Z, int Orient, float DestX, float DestZ,
        float Speed, int DestOrient, int Turn, int Action, bool HasPosition, bool HasDestination);

    public sealed record ChatMessage(int SpeakerId, string Text);

    public sealed record SystemTextMessage(SystemMessageKind Kind, string Text);

    public sealed record ScriptMessage(int ObjectId, int SecondObjectId, string Text)
    {
        public string Command => ScriptText.CommandOf(Text);
    }

    public sealed record ServiceChatMessage(uint Unknown, string Sender, string Text);

    public sealed record NpcDialogueMessage(int ObjectId, IReadOnlyList<DialogueLine> Entries);

    public sealed record ViewCreateMessage(int View, int Flags, int Capacity);

    public sealed record ViewItemMessage(ServerMsg Kind, int View, int Index, Dictionary<string, object> Values);

    public sealed record ViewRemoveItemMessage(int View, int Index);

    public sealed record TableCreateMessage(TableDefinition Table);

    public sealed record TableRowsMessage(int TableId, IReadOnlyList<object[]> Rows);

    public sealed record TableCellsMessage(int TableId, IReadOnlyList<(int Row, int Column, object Value)> Cells);

    public sealed record TableDeleteRowMessage(int TableId, int Row);

    /// <summary>
    /// Parsers for server to client messages. Messages that carry properties need the <see cref="PropertySchema"/> announced
    /// earlier by 0x09; table rows need the table definitions announced by 0x22. Parse methods take the whole body (id included).
    /// </summary>
    public static class ServerMessages
    {
        public static ServerMsg IdOf(byte[] body) => (ServerMsg)(body.Length >= 2 ? body[0] | body[1] << 8 : 0xffff);

        private static PacketReader Body(byte[] body) => new PacketReader(body, 2);

        public static HandshakeMessage Handshake(byte[] body)
        {
            PacketReader r = Body(body);
            uint session = r.ReadUInt32();
            uint mode = r.ReadUInt32();
            uint echo = r.ReadUInt32();
            byte[] key = r.ReadBytes(32);
            byte[] tail = r.ReadBytes(Math.Max(0, r.Remaining));
            return new HandshakeMessage(session, mode, echo, key, tail);
        }

        /// <summary>u32 count, then per server: name[32], u32 (1, assumed status/line count), address[16], u32 port.</summary>
        public static ServerListMessage ServerList(byte[] body)
        {
            PacketReader r = Body(body);
            int count = (int)r.ReadUInt32();
            var servers = new List<ServerEntry>();
            for (int i = 0; i < count && r.Remaining >= 56; i++)
            {
                string name = r.ReadFixedString(32);
                uint status = r.ReadUInt32();
                string address = r.ReadFixedString(16);
                int port = (int)r.ReadUInt32();
                servers.Add(new ServerEntry(name, status, address, port));
            }
            return new ServerListMessage(servers);
        }

        public static VerifyPictureMessage VerifyPicture(byte[] body)
        {
            PacketReader r = Body(body);
            int width = (int)r.ReadUInt32();
            int height = (int)r.ReadUInt32();
            int count = Math.Min(width * height, r.Remaining / 4);
            uint[] pixels = new uint[Math.Max(0, count)];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = r.ReadUInt32();
            return new VerifyPictureMessage(width, height, pixels);
        }

        public static ResultMessage Result(byte[] body) => new ResultMessage(body.Length > 2 ? (LoginResult)body[2] : LoginResult.None);

        public static CharacterListMessage CharacterList(byte[] body)
        {
            PacketReader r = Body(body);
            int points = r.ReadInt32();
            uint deadline = r.ReadUInt32();
            var slots = new List<CharacterSlotInfo?>();
            for (int i = 0; i < ProtocolConstants.CharacterSlots; i++)
            {
                int slot = ProtocolConstants.CharacterSlotSize * i;
                if (slot + ServerPackets.CharacterLookOffset + 40 > body.Length)
                {
                    slots.Add(null);
                    continue;
                }
                string name = r.Seek(slot + ServerPackets.CharacterNameOffset).ReadFixedString(32);
                if (name.Length == 0)
                {
                    slots.Add(null);
                    continue;
                }
                r.Seek(slot + ServerPackets.CharacterLookOffset);
                slots.Add(new CharacterSlotInfo
                {
                    Name = name,
                    Role = r.ReadInt32(),
                    Face = r.ReadInt32(),
                    Body = r.ReadInt32(),
                    TexColor = r.ReadInt32(),
                    Hat = r.ReadInt32(),
                    CapColor = r.ReadInt32(),
                    Look6 = r.ReadInt32(),
                    Look7 = r.ReadInt32(),
                    HairColor = r.ReadInt32(),
                    Hair = r.ReadInt32(),
                });
            }
            return new CharacterListMessage(points, deadline, slots);
        }

        public static CreateInfoMessage CreateInfo(byte[] body)
        {
            PacketReader r = Body(body);
            int skills = (int)r.ReadUInt32();
            int roles = (int)r.ReadUInt32();
            int faces = (int)r.ReadUInt32();
            int bodies = (int)r.ReadUInt32();
            int skills2 = (int)r.ReadUInt32();
            int cities = (int)r.ReadUInt32();
            List<IdSex> Pairs(int n)
            {
                var list = new List<IdSex>(n);
                for (int i = 0; i < n; i++) list.Add(new IdSex((int)r.ReadUInt32(), (int)r.ReadUInt32()));
                return list;
            }
            List<IdSex> roleList = Pairs(roles);
            List<IdSex> faceList = Pairs(faces);
            List<IdSex> bodyList = Pairs(bodies);
            Pairs(skills2);
            List<IdSex> cityList = Pairs(cities);
            return new CreateInfoMessage(roleList, faceList, bodyList, skills, cityList);
        }

        public static EnterSceneMessage EnterScene(byte[] body)
        {
            PacketReader r = Body(body);
            return new EnterSceneMessage((int)r.ReadUInt32(), r.ReadUInt32(), r.ReadUInt32(), (int)r.ReadUInt32());
        }

        public static CreateObjectMessage CreateObject(byte[] body)
        {
            PacketReader r = Body(body);
            return new CreateObjectMessage((int)r.ReadUInt32(), (int)r.ReadUInt32(), (ObjectKind)r.ReadByte(), (int)r.ReadUInt32());
        }

        public static RemoveObjectMessage RemoveObject(byte[] body)
        {
            PacketReader r = Body(body);
            return new RemoveObjectMessage((int)r.ReadUInt32(), r.Remaining >= 4 ? (int)r.ReadUInt32() : 0);
        }

        /// <summary>The packet has 16 letters for a property's name (0.70): a longer one arrives cut and gets its end back here, or the
        /// client finds no such property ("Needs Eloquence 1" for an article that asks for 91).</summary>
        private static string WholeName(string name) => name == "NeedAnySkillLeve" ? "NeedAnySkillLevel" : name;

        public static List<PropertyDefinition> PropertyTable(byte[] body)
        {
            PacketReader r = Body(body);
            int count = r.ReadUInt16();
            var list = new List<PropertyDefinition>(count);
            for (int i = 0; i < count; i++)
                list.Add(new PropertyDefinition { Name = WholeName(r.ReadFixedString(16)), Type = (PropertyType)r.ReadByte() });
            return list;
        }

        /// <summary>0x0b own properties (object id reported as <see cref="ProtocolConstants.SelfObjectId"/>), 0x0d object properties, 0x0c scene state (object id 0).</summary>
        public static PropertiesMessage Properties(byte[] body, PropertySchema schema)
        {
            PacketReader r = Body(body);
            ServerMsg id = IdOf(body);
            int objectId = id == ServerMsg.ObjectProperties ? (int)r.ReadUInt32()
                : id == ServerMsg.OwnProperties ? ProtocolConstants.SelfObjectId
                : 0;
            return new PropertiesMessage(objectId, schema.ReadValues(r));
        }

        public static ShowObjectMessage ShowObject(byte[] body)
        {
            PacketReader r = Body(body);
            return new ShowObjectMessage((int)r.ReadUInt32(), r.Remaining < 1 || r.ReadByte() != 0);
        }

        /// <summary>0x11 / 0x12: object u32, action u16, 8 bytes; 0x26 / 0x30: object u32, action u16, u32, milliseconds u32.</summary>
        public static ActionMessage Action(byte[] body)
        {
            PacketReader r = Body(body);
            ServerMsg id = IdOf(body);
            int objectId = (int)r.ReadUInt32();
            int action = r.ReadUInt16();
            uint ms = 0;
            if ((id == ServerMsg.TimedAction || id == ServerMsg.TimedAttackAction) && r.Remaining >= 8)
            {
                r.ReadUInt32();
                ms = r.ReadUInt32();
            }
            return new ActionMessage(id, objectId, action, ms);
        }

        public static SailStateMessage SailState(byte[] body)
        {
            PacketReader r = Body(body);
            return new SailStateMessage((int)r.ReadUInt32(), r.ReadByte() - 2);
        }

        public static PlacementMessage Placement(byte[] body)
        {
            PacketReader r = Body(body);
            ServerMsg id = IdOf(body);
            switch (id)
            {
                case ServerMsg.PlaceObject:
                {
                    int objectId = (int)r.ReadUInt32();
                    float x = r.ReadSingle(), y = r.ReadSingle(), z = r.ReadSingle();
                    int orient = r.ReadUInt16();
                    float dx = r.ReadSingle(), dz = r.ReadSingle();
                    float speed = r.ReadUInt16() / 100f;
                    int destOrient = r.ReadUInt16();
                    int turn = r.ReadInt16();
                    int action = r.ReadUInt16();
                    return new PlacementMessage(id, objectId, x, y, z, orient, dx, dz, speed, destOrient, turn, action, true, true);
                }
                case ServerMsg.MoveObject:
                {
                    r.ReadByte();
                    int objectId = (int)r.ReadUInt32();
                    float dx = r.ReadSingle(), dz = r.ReadSingle();
                    float speed = r.ReadUInt16() / 100f;
                    int heading = r.ReadUInt16();
                    int turn = r.ReadInt16();
                    int action = r.ReadUInt16();
                    return new PlacementMessage(id, objectId, 0, 0, 0, heading, dx, dz, speed, heading, turn, action, false, true);
                }
                case ServerMsg.SetObjectPosition:
                {
                    r.ReadByte();
                    int objectId = (int)r.ReadUInt32();
                    float x = r.ReadSingle(), y = r.ReadSingle(), z = r.ReadSingle();
                    int heading = r.ReadUInt16();
                    return new PlacementMessage(id, objectId, x, y, z, heading, x, z, 0, heading, 0, 0, true, false);
                }
                default:
                    throw new ArgumentException($"message 0x{(int)id:x2} is not a placement");
            }
        }

        public static ChatMessage Chat(byte[] body)
        {
            PacketReader r = Body(body);
            return new ChatMessage((int)r.ReadUInt32(), r.ReadCString());
        }

        public static SystemTextMessage SystemMessage(byte[] body)
        {
            PacketReader r = Body(body);
            return new SystemTextMessage((SystemMessageKind)r.ReadByte(), r.ReadCString());
        }

        public static ScriptMessage Script(byte[] body)
        {
            PacketReader r = Body(body);
            return new ScriptMessage((int)r.ReadUInt32(), (int)r.ReadUInt32(), r.ReadCString());
        }

        public static ServiceChatMessage ServiceChat(byte[] body)
        {
            PacketReader r = Body(body);
            return new ServiceChatMessage(r.ReadUInt32(), r.ReadFixedString(32), r.ReadCString());
        }

        public static NpcDialogueMessage NpcDialogue(byte[] body)
        {
            PacketReader r = Body(body);
            int objectId = (int)r.ReadUInt32();
            r.ReadUInt32();
            int count = r.ReadByte();
            var entries = new List<DialogueLine>(count);
            for (int i = 0; i < count; i++)
            {
                var type = (DialogueEntry)r.ReadByte();
                if (type == DialogueEntry.PlainOption || type == DialogueEntry.ResourceOption) type = DialogueEntry.Option;
                else if (type == DialogueEntry.ResourceText) type = DialogueEntry.Text;
                int number = r.ReadInt16();
                int length = r.ReadInt16();
                entries.Add(new DialogueLine(type, number, Latin1.GetString(r.ReadBytes(length))));
            }
            return new NpcDialogueMessage(objectId, entries);
        }

        public static ViewCreateMessage ViewCreate(byte[] body)
        {
            PacketReader r = Body(body);
            return new ViewCreateMessage(r.ReadByte(), r.ReadByte(), r.ReadUInt16());
        }

        public static int ViewDelete(byte[] body) => Body(body).ReadByte();

        /// <summary>0x1f add (view u8, u32, index u32, values), 0x21 update (view u8, index u32, values), 0x1e view properties (view u8, values; index -1).</summary>
        public static ViewItemMessage ViewItem(byte[] body, PropertySchema schema)
        {
            PacketReader r = Body(body);
            ServerMsg id = IdOf(body);
            int view = r.ReadByte();
            int index = -1;
            if (id == ServerMsg.ViewAddItem)
            {
                r.ReadUInt32();
                index = (int)r.ReadUInt32();
            }
            else if (id == ServerMsg.ViewUpdateItem)
            {
                index = (int)r.ReadUInt32();
            }
            return new ViewItemMessage(id, view, index, schema.ReadValues(r));
        }

        public static ViewRemoveItemMessage ViewRemoveItem(byte[] body)
        {
            PacketReader r = Body(body);
            return new ViewRemoveItemMessage(r.ReadByte(), (int)r.ReadUInt32());
        }

        public static TableCreateMessage TableCreate(byte[] body)
        {
            PacketReader r = Body(body);
            string name = r.ReadFixedString(16);
            byte id = r.ReadByte();
            int count = r.ReadByte();
            var columns = new TableColumn[count];
            for (int i = 0; i < count; i++) columns[i] = new TableColumn(r.ReadFixedString(16), (PropertyType)r.ReadByte());
            return new TableCreateMessage(new TableDefinition(id, name, columns));
        }

        public static int TableIdOf(byte[] body) => body.Length > 2 ? body[2] : -1;

        public static TableRowsMessage TableRows(byte[] body, TableDefinition table)
        {
            PacketReader r = Body(body);
            int id = r.ReadByte();
            int count = r.ReadUInt16();
            var rows = new List<object[]>(count);
            for (int i = 0; i < count; i++)
            {
                object[] row = new object[table.Columns.Length];
                for (int c = 0; c < row.Length; c++) row[c] = PropertySchema.ReadValue(r, table.Columns[c].Type);
                rows.Add(row);
            }
            return new TableRowsMessage(id, rows);
        }

        /// <summary>0x25: table u8, count u16, then count x (row u16, column u8, value).</summary>
        public static TableCellsMessage TableCells(byte[] body, TableDefinition table)
        {
            PacketReader r = Body(body);
            int id = r.ReadByte();
            int count = r.ReadUInt16();
            var cells = new List<(int, int, object)>(count);
            for (int i = 0; i < count; i++)
            {
                int row = r.ReadUInt16();
                int column = r.ReadByte();
                if (column >= table.Columns.Length) break;
                cells.Add((row, column, PropertySchema.ReadValue(r, table.Columns[column].Type)));
            }
            return new TableCellsMessage(id, cells);
        }

        public static TableDeleteRowMessage TableDeleteRow(byte[] body)
        {
            PacketReader r = Body(body);
            return new TableDeleteRowMessage(r.ReadByte(), r.ReadUInt16());
        }
    }
}
