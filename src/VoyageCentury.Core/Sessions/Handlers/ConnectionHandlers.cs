using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Network;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions.Handlers;

public sealed class ServerListHandler : IMessageHandler
{
    public ClientMsg Id => ClientMsg.HandshakeReply;

    public void Handle(ClientSession session, PacketReader reader)
    {
        var settings = session.Context.Settings;
        session.Send(LoginPackets.ServerList(settings.ServerName, settings.PublicAddress, settings.GamePort), "(server list)");
        Log.Info(session.Tag, "Sent the server list");
    }
}

public sealed class LoginHandshakeHandler : IMessageHandler
{
    public ClientMsg Id => ClientMsg.HandshakeReply;

    public void Handle(ClientSession session, PacketReader reader)
    {
        session.HandshakeReplied = true;
        // 0.70 logs in before it answers the handshake and has no verification step: a picture sent after its
        // character list leaves it on a black screen (docs/protocol.md "0.70 differences").
        if (session.Account.Length > 0)
        {
            Log.Info(session.Tag, "Handshake reply after login (0.70 order): no verification picture");
            return;
        }
        session.Send(LoginPackets.VerifyPicture(), "(verification picture)");
    }
}

public sealed class SilentHandler : IMessageHandler
{
    public SilentHandler(ClientMsg id) => Id = id;

    public ClientMsg Id { get; }

    public void Handle(ClientSession session, PacketReader reader)
    {
    }
}
