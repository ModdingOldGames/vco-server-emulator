using System.Collections.Generic;

namespace OpenVCO.Protocol
{
    public sealed record LoginRequest(byte[] IdentityField, byte[] PasswordField, string Account, byte[]? PasswordDigest);

    public sealed record CreateCharacterRequest(string Name, byte[] Choices, IReadOnlyList<(int Skill, int Level)> Skills);

    public sealed record EnterWorldRequest(string Account, int Slot);

    public sealed record TextRequest(ClientMsg Kind, int TargetObjectId, string Text, IReadOnlyList<(float X, float Z)>? Path);

    /// <summary>Parsers for client to server messages (for servers, proxies and tests). Bodies include the 2-byte id.</summary>
    public static class ClientMessages
    {
        public static ClientMsg IdOf(byte[] body) => (ClientMsg)(body.Length >= 2 ? body[0] | body[1] << 8 : 0xffff);

        public static LoginRequest Login(byte[] body)
        {
            var r = new PacketReader(body, 2);
            byte[] identity = r.ReadBytes(32);
            byte[] password = r.ReadBytes(32);
            return new LoginRequest(identity, password, BetaCredentials.DecodeIdentity(identity), BetaCredentials.DecodePassword(password));
        }

        public static CreateCharacterRequest CreateCharacter(byte[] body)
        {
            var r = new PacketReader(body, 2);
            string name = r.ReadFixedString(32);
            byte[] choices = r.ReadBytes(6);
            int count = r.ReadByte();
            var skills = new List<(int, int)>();
            for (int i = 0; i < count; i++) skills.Add((r.ReadByte(), r.ReadByte()));
            return new CreateCharacterRequest(name, choices, skills);
        }

        public static EnterWorldRequest EnterWorld(byte[] body)
        {
            var r = new PacketReader(body);
            string account = r.Seek(0x12).ReadFixedString(32);
            return new EnterWorldRequest(account, r.Seek(0x32).ReadByte());
        }

        public static (float X, float Z) Move(byte[] body)
        {
            var r = new PacketReader(body, 2);
            return (r.ReadSingle(), r.ReadSingle());
        }

        public static (int Target, int Option) Interact(byte[] body)
        {
            var r = new PacketReader(body);
            int target = (int)r.Seek(ClientPackets.TargetOffset).ReadUInt32();
            int option = body.Length > ClientPackets.HashedTextOffset ? body[ClientPackets.HashedTextOffset] : 0;
            return (target, option);
        }

        public static (int Target, int Option) DialogueOption(byte[] body)
        {
            var r = new PacketReader(body, 2);
            int target = (int)r.ReadUInt32();
            r.ReadUInt32();
            return (target, r.ReadUInt16());
        }

        /// <summary>0x0b (text at 2) and 0x10 (target at 0x16, text at 0x1e); a '#' payload is a native path.</summary>
        public static TextRequest Text(byte[] body)
        {
            ClientMsg id = IdOf(body);
            var r = new PacketReader(body);
            int target = id == ClientMsg.HashedCommand ? (int)r.Seek(ClientPackets.TargetOffset).ReadUInt32() : 0;
            int offset = id == ClientMsg.HashedCommand ? ClientPackets.HashedTextOffset : 2;
            if (body.Length > offset + 1 && body[offset] == (byte)'#')
            {
                int count = body[offset + 1];
                var points = new List<(float, float)>();
                r.Seek(offset + 2);
                for (int i = 0; i < count && r.Remaining >= 8; i++) points.Add((r.ReadSingle(), r.ReadSingle()));
                return new TextRequest(id, target, "", points);
            }
            return new TextRequest(id, target, r.Seek(offset).ReadCString(), null);
        }
    }
}
