using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenVCO.Protocol
{
    /// <summary>Builders for client to server messages (what the beta client sends).</summary>
    public static class ClientPackets
    {
        /// <summary>Header size of 0x08 / 0x10 messages before the payload: id, 20 bytes, target u32 at 0x16, u32 at 0x1a.</summary>
        public const int TargetOffset = 0x16;
        public const int HashedTextOffset = 0x1e;

        public static byte[] Hello() => new PacketWriter(ClientMsg.Hello).ToArray();

        /// <summary>
        /// Reply to the 0x32 handshake as the beta builds it (54 bytes): id, the 32 key bytes echoed, the echo word echoed,
        /// 16-byte signature (only meaningful when the handshake selected a signing routine; zero here).
        /// </summary>
        public static byte[] HandshakeReply(HandshakeMessage handshake)
            => new PacketWriter(ClientMsg.HandshakeReply).WriteBytes(handshake.Key).WriteUInt32(handshake.Echo).WriteZeros(16).ToArray();

        /// <summary>Legacy 0x07 used by the emulator's internal bots and the C++ test client: id + 52 zero bytes. Servers ignore the content.</summary>
        public static byte[] HandshakeReply() => new PacketWriter(ClientMsg.HandshakeReply).WriteZeros(52).ToArray();

        /// <summary>Client version word the beta 1.21 VoyClient.dll writes at login offset 0x42.</summary>
        public const uint BetaClientVersion = 0x74;

        /// <summary>
        /// 86-byte login: id 0, encrypted identity[32] at 2, password field[32] at 0x22, client version u32 at 0x42,
        /// 16-byte NUL-terminated string at 0x46 (meaning unknown; the original clients send it empty). The OpenVCO client puts
        /// its language there ("OVL:de", <see cref="LanguageTag"/>); a server that does not know the tag ignores it.
        /// </summary>
        public static byte[] Login(byte[] identityField, byte[] passwordField, uint version = BetaClientVersion, string language = "", bool drawsItemModels = false, bool opensRooms = false)
        {
            if (identityField.Length != BetaCredentials.FieldSize || passwordField.Length != BetaCredentials.FieldSize)
                throw new ArgumentException("credential fields must be 32 bytes");
            return new PacketWriter(ClientMsg.Login).WriteBytes(identityField).WriteBytes(passwordField).WriteUInt32(version)
                .WriteBytes(LoginTail(language, drawsItemModels, opensRooms)).ToArray();
        }

        /// <summary>Prefix of the language tag in the login tail (docs/i18n.md "The client's language").</summary>
        public const string LanguageTag = "OVL:";

        /// <summary>Offset of the 16-byte tail in the login message body (after the id).</summary>
        public const int LoginTailOffset = 0x46;

        /// <summary>
        /// True when the client that sent this login draws the project's own item, ship and prop models (docs/models.md
        /// section 10): the last byte of the tail is 1 behind an empty string or a language tag. The original clients send 0
        /// there, or stack garbage behind a garbage string.
        /// </summary>
        public static bool DrawsItemModels(byte[] message)
        {
            if (message.Length < LoginTailOffset + 16 || message[LoginTailOffset + 15] != 1) return false;
            return message[LoginTailOffset] == 0 || LoginLanguage(message).Length > 0;
        }

        /// <summary>
        /// True when that client can also open the project's own rooms (docs/models.md section 11): the byte before the last is 1.
        /// Older servers do not look at it; a language tag never reaches it.
        /// </summary>
        public static bool OpensRooms(byte[] message) => DrawsItemModels(message) && message[LoginTailOffset + 14] == 1;

        private static byte[] LoginTail(string language, bool drawsItemModels, bool opensRooms)
        {
            byte[] tail = new byte[16];
            tail[15] = drawsItemModels ? (byte)1 : (byte)0;
            tail[14] = drawsItemModels && opensRooms ? (byte)1 : (byte)0;
            if (string.IsNullOrEmpty(language) || language == "en") return tail;
            string tag = LanguageTag + language;
            for (int i = 0; i < tag.Length && i < 14; i++) tail[i] = (byte)(tag[i] < 128 ? tag[i] : '?');
            return tail;
        }

        /// <summary>The language code in a login message's tail, or "" (original clients, or no tag).</summary>
        public static string LoginLanguage(byte[] message)
        {
            if (message.Length < LoginTailOffset + 16) return "";
            var tail = new System.Text.StringBuilder();
            for (int i = LoginTailOffset; i < LoginTailOffset + 16 && message[i] != 0; i++)
            {
                if (message[i] < 0x20 || message[i] > 0x7e) return "";
                tail.Append((char)message[i]);
            }
            string text = tail.ToString();
            return text.StartsWith(LanguageTag, StringComparison.Ordinal) ? text.Substring(LanguageTag.Length) : "";
        }

        public static byte[] Login(string account, string password)
            => Login(BetaCredentials.EncodeIdentity(account), BetaCredentials.EncodePassword(password));

        public static byte[] LeaveCharacterScreen() => new PacketWriter(ClientMsg.LeaveCharacterScreen).ToArray();

        public static byte[] RequestCreateInfo() => new PacketWriter(ClientMsg.RequestCreateInfo).ToArray();

        /// <summary>
        /// Create a character. Choice indices refer to the tables of <see cref="ServerMsg.CreateInfo"/>:
        /// choices[0] unknown (0), [1] role index, [2] face index, [3] hair, [4] hair colour, [5] city index.
        /// </summary>
        public static byte[] CreateCharacter(string name, int roleIndex, int faceIndex, int hair, int hairColor, int cityIndex,
            IReadOnlyList<(int Skill, int Level)>? skills = null, int choice0 = 0)
        {
            var writer = new PacketWriter(ClientMsg.CreateCharacter)
                .WriteFixedString(name, 32)
                .WriteByte((byte)choice0).WriteByte((byte)roleIndex).WriteByte((byte)faceIndex)
                .WriteByte((byte)hair).WriteByte((byte)hairColor).WriteByte((byte)cityIndex);
            int count = skills?.Count ?? 0;
            writer.WriteByte((byte)count);
            for (int i = 0; i < count; i++) writer.WriteByte((byte)skills![i].Skill).WriteByte((byte)skills[i].Level);
            return writer.ToArray();
        }

        public static byte[] DeleteCharacter(string name) => new PacketWriter(ClientMsg.DeleteCharacter).WriteFixedString(name, 32).ToArray();

        /// <summary>id, 16 bytes (zero), account name fixed[32] at 0x12, slot u8 at 0x32.</summary>
        public static byte[] EnterWorld(string account, int slot)
            => new PacketWriter(ClientMsg.EnterWorld).WriteZeros(16).WriteFixedString(account, 32).WriteByte((byte)slot).ToArray();

        public static byte[] SceneLoaded() => new PacketWriter(ClientMsg.SceneLoaded).ToArray();

        /// <summary>Walk/run (land) or sail (sea) to a destination on the ground plane.</summary>
        public static byte[] Move(float x, float z) => new PacketWriter(ClientMsg.Move).WriteSingle(x).WriteSingle(z).ToArray();

        /// <summary>Click an object (talk to NPC, attack monster, use door/link, click player).</summary>
        public static byte[] Interact(int objectId, byte option = 0)
            => new PacketWriter(ClientMsg.Interact).WriteZeros(20).WriteUInt32((uint)objectId).WriteUInt32(0).WriteByte(option).ToArray();

        public static byte[] DialogueOption(int objectId, int option)
            => new PacketWriter(ClientMsg.DialogueOption).WriteUInt32((uint)objectId).WriteUInt32(0).WriteUInt16((ushort)option).ToArray();

        /// <summary>Message 0x0b: chat text, or a command when the first word is a command the server knows.</summary>
        public static byte[] Text(string text) => new PacketWriter(ClientMsg.TextCommand).WriteCString(text).ToArray();

        /// <summary>Message 0x10: always a command; optional target object (exchange partner, clicked object).</summary>
        public static byte[] Command(string text, int targetObjectId = 0)
            => new PacketWriter(ClientMsg.HashedCommand).WriteZeros(20).WriteUInt32((uint)targetObjectId).WriteUInt32(0).WriteCString(text).ToArray();

        /// <summary>Native path movement: '#', point count (1-31), then x/z float pairs, sent inside a 0x0b message.</summary>
        public static byte[] NativePath(IReadOnlyList<(float X, float Z)> points)
        {
            if (points.Count < 1 || points.Count > 31) throw new ArgumentOutOfRangeException(nameof(points), "1-31 points");
            var writer = new PacketWriter(ClientMsg.TextCommand).WriteByte((byte)'#').WriteByte((byte)points.Count);
            foreach ((float x, float z) in points) writer.WriteSingle(x).WriteSingle(z);
            return writer.WriteByte(0).ToArray();
        }

        public static byte[] ServiceChat(string text) => new PacketWriter(ClientMsg.ServiceChat).WriteCString(text).ToArray();

        internal static string F(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
