namespace OpenVCO.Protocol
{
    /// <summary>
    /// The original client generation a connection speaks on the wire (docs/protocol.md, "0.70 differences").
    /// Both send login version word 116; the server tells them apart by the login order on the game port.
    /// (Not to be confused with OpenVCO.Formats.ClientVersion, which names the install whose data files are read.)
    /// </summary>
    public enum ProtocolVersion
    {
        /// <summary>Beta 1.21 (2007): 0x07 HandshakeReply, then 0x31 VerifyPicture from the server, then 0x00 Login.</summary>
        Beta121 = 0,

        /// <summary>0.70 (2009, built from "22_Global_v1.17"): 0x00 Login right after 0x32, then 0x07; no verification picture.</summary>
        V070 = 1,

        /// <summary>
        /// Bounty Bay Online 1.9 (Snail Games USA, same engine): logs in with 0x16 (the 0x00 layout plus 303 bytes) before
        /// its 0x07, no verification picture. Only accepted when EmulatorSettings.AcceptBbo19 is on (docs/bbo-1.9.md).
        /// </summary>
        Bbo19 = 2,
    }
}
