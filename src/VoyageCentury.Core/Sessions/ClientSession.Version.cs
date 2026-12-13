namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    /// <summary>The client generation of this connection, decided at login (docs/protocol.md "0.70 differences").</summary>
    public ProtocolVersion ClientVersion { get; set; } = ProtocolVersion.Beta121;

    /// <summary>The client has answered the 0x32 handshake (0x07).</summary>
    public bool HandshakeReplied { get; set; }

    public bool IsV070 => ClientVersion == ProtocolVersion.V070;
}
