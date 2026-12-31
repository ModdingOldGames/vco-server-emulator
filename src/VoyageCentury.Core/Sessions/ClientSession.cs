using System.Net.Sockets;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Network;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    private readonly GameConnection _connection;
    private bool _closed;

    public ClientSession(GameConnection connection, ServerContext context)
    {
        _connection = connection;
        Context = context;
        ObjectId = context.World.NextObjectId();
    }

    public ServerContext Context { get; }

    public string Tag => _connection.Tag;

    public int Port => _connection.Port;

    /// <summary>Connected from this machine (loopback): the local game's own player (local cheats, docs/gm-commands.md).</summary>
    public bool FromThisMachine => GameConnection.IsLocal(_connection.RemoteAddress);

    public int ObjectId { get; }

    public string Account { get; set; } = "";

    public CharacterRecord Character { get; private set; } = new();

    public bool Persistent { get; private set; }

    /// <summary>A bot's session (BotDirector bots, provisioned playerbot accounts): bots never answer each other's chat.</summary>
    public bool IsBot { get; set; }

    public string Name => Character.Name;

    public PropertyBag Properties { get; private set; } = [];

    public Mover? Mover { get; private set; }

    public bool InWorld => Mover != null;

    public int Scene { get; private set; }

    public float Height { get; private set; }

    public bool AtSea { get; private set; }

    public bool ForceLand { get; set; }

    public float Sail { get; set; } = 1f;

    public int Hp { get; private set; } = 100;

    public int MaxHp { get; private set; } = 100;

    public int Money => Character.Money;

    public int TalkingTo { get; set; }

    public async Task RunAsync(MessageRouter router, CancellationToken cancellationToken)
    {
        Send(LoginPackets.Handshake(), "(handshake)");
        try
        {
            await foreach (byte[] message in _connection.ReadMessagesAsync(cancellationToken))
                router.Dispatch(this, message);
        }
        finally
        {
            lock (Context.World.Sync) Close();
        }
    }

    public void Send(byte[] body, string note = "")
    {
        if (_closed) return;
        body = Localize(body);
        if (!DrawsItemModels) body = Context.ItemModels.Rewrite(body, PropertyTable.Schema);
        Log.Packet(Tag, "SEND", body, note);
        try
        {
            _connection.Send(body);
        }
        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException)
        {
            _closed = true;
        }
    }

    public IEnumerable<ClientSession> Others()
        => Context.World.Sessions.Where(other => other != this && other.Scene == Scene && other.Copy == Copy && other.InWorld).ToList();

    /// <summary>Instance copy the player is in (InstanceDirectory); 0 = the shared world.</summary>
    public int Copy { get; internal set; }

    public void ToOthers(byte[] body, string note)
    {
        foreach (ClientSession other in Others()) other.Send(body, note);
    }

    /// <summary>A hit on this session as the others see it: the attacker gets the number, bystanders only the effect
    /// (damage numbers are shown to the players in the fight, not to everyone around).</summary>
    public void ToOthersHit(byte[] number, byte[] plain, ClientSession? attacker, string note)
    {
        foreach (ClientSession other in Others()) other.Send(other == attacker ? number : plain, note);
    }

    public void SystemMessage(string text, SystemMessageKind kind = SystemMessageKind.Information)
        => Send(ChatPackets.SystemMessage(WithoutArticle(text), kind), "(system message)");

    public void Save()
    {
        if (!Persistent) return;
        GiveWaitingStarterClothes();
        SnapshotPosition();
        StoreBuffs();
        Context.Accounts.Save();
    }

    private void Close()
    {
        if (InWorld)
        {
            // a captain who drops on the boarding deck: the fight is broken off, he comes back in port (SnapshotPosition)
            Boarding.Disconnecting(this);
            if (InStorm) EndStorm();
            LeaveWorldSocial();
            LeaveWorldGuild();
            SnapshotPosition();
            LeaveScene();
            Save();
            Log.Info(Tag, $"{Name} left the world");
            Mover = null;
        }
        _closed = true;
    }
}
