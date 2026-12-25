using System;
using OpenVCO.Protocol;

namespace OpenVCO.Client
{
    public sealed class GameClientOptions
    {
        public string Host { get; set; } = "127.0.0.1";

        /// <summary>List server port (3000 in the original deployment).</summary>
        public int ListPort { get; set; } = 3000;

        /// <summary>Game server port; 0 = ask the list server.</summary>
        public int GamePort { get; set; }

        /// <summary>Account name (1-31 of A-Z a-z 0-9 _ . -).</summary>
        public string Account { get; set; } = "";

        /// <summary>Password; the client sends its MD5 inside the beta's encrypted password field.</summary>
        public string Password { get; set; } = "";

        /// <summary>
        /// Bytes written after the account name's NUL in the encrypted identity field (null = zeros). The original clients
        /// leave stack bytes there; set it to imitate them (tests of the server's account keying, docs/protocol.md section 4).
        /// </summary>
        public byte[]? IdentityTail { get; set; }

        /// <summary>How long request/response steps (handshake, login, create, enter world) may take.</summary>
        public TimeSpan ResponseTimeout { get; set; } = TimeSpan.FromSeconds(15);

        /// <summary>Send the beta-accurate 54-byte 0x07 handshake reply instead of the 52-byte one older tools send.</summary>
        public bool BetaHandshakeReply { get; set; } = true;

        /// <summary>
        /// Which original client to imitate on the wire. <see cref="ProtocolVersion.V070"/> logs in right after the 0x32 handshake,
        /// answers 0x07 afterwards and expects no verification picture (docs/protocol.md "0.70 differences").
        /// </summary>
        public ProtocolVersion ClientVersion { get; set; } = ProtocolVersion.Beta121;

        /// <summary>
        /// The player's language ("en", "de", "zh"...: docs/i18n.md). Sent in the login message's unused tail so the server
        /// picks the session's text tables; "en" (or empty) sends no tag, as the original clients do.
        /// </summary>
        public string Language { get; set; } = "en";

        /// <summary>
        /// Tells the server that this client draws the project's own item, ship and prop models; otherwise it sends their
        /// 0.70 fallbacks (docs/models.md section 10). Off when standing in for an original client.
        /// </summary>
        public bool DrawsItemModels { get; set; } = true;

        /// <summary>
        /// Tells the server that this client can open the project's own rooms (docs/models.md section 11). Without it the hall
        /// doors stay shut and a doorkeeper outside offers the same.
        /// </summary>
        public bool OpensRooms { get; set; }
    }

    public sealed class CharacterCreation
    {
        public string Name { get; set; } = "";
        public int RoleIndex { get; set; }
        public int FaceIndex { get; set; }
        public int Hair { get; set; }
        public int HairColor { get; set; }
        public int CityIndex { get; set; }
    }

    public enum ClientState
    {
        Disconnected,
        Connected,
        LoggedIn,
        EnteringWorld,
        InWorld,
    }

    public sealed class LoginFailedException : Exception
    {
        public LoginFailedException(OpenVCO.Protocol.LoginResult code, string what)
            : base($"{what} refused by the server: {code} ({(int)code})") => Code = code;

        public OpenVCO.Protocol.LoginResult Code { get; }
    }
}
