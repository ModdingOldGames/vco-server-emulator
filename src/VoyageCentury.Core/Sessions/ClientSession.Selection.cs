using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Function ids of the selection event (docs/protocol.md "3DCO"): the text after the verb is a space-separated list the
/// client's Command window turns into enabled functions for the selected object [RE: GameProj DLandRole/DSeaRole 3DCO
/// hand the rest of the script line (strtok(NULL, "")) to the 0x453 selection event; UILogic_Main sets the states from
/// it]. Without 6 the Force Attack icon stays disabled and the Ctrl crosshair never appears.
/// </summary>
public static class SelectionFunction
{
    public const int ForceAttack = 6;
    public const int Exchange = 7;
    public const int MakeFriends = 8;
    public const int MakeTeam = 9;
}

public sealed partial class ClientSession
{
    private int _selectionSent;
    private string _selectionList = "";

    /// <summary>The function list of the last 3DCO (tests).</summary>
    public string LastSelectionFunctions => _selectionList;

    /// <summary>
    /// 3DCO on the own player: names the selected / combat object (second object) and the functions the Command window may
    /// use on it. Repeated selections of the same object with the same list are not re-sent (sea auto fire re-clicks).
    /// </summary>
    public void SendSelection(int objectId, IReadOnlyCollection<int> functions, string note)
    {
        string list = string.Join(" ", functions);
        if (objectId == _selectionSent && list == _selectionList) return;
        _selectionSent = objectId;
        _selectionList = list;
        string text = list.Length > 0 ? CombatTargetVerb + " " + list : CombatTargetVerb;
        Send(ChatPackets.Script(ProtocolConstants.SelfObjectId, text, objectId), note);
    }

    /// <summary>Forget the last selection (a new scene, 3DCT) so the next one is sent again.</summary>
    public void ForgetSelection()
    {
        _selectionSent = 0;
        _selectionList = "";
    }

    /// <summary>
    /// Functions on another player, each only while it can succeed [server; the client enables an icon for each id it gets,
    /// UILogic_Main FunctionState]:
    /// 6 Force Attack while the PvP rules allow an attack (PK switch, duel partner, arena, guild war, siege, pirates);
    /// 7 Exchange unless either side keeps a stall open or is already trading with somebody else;
    /// 8 Make Friends unless he is on the friend list already;
    /// 9 Make Team unless he is in a team (ours or another), or ours is full, or we are in a team without leading it.
    /// Nothing for oneself.
    /// </summary>
    public IReadOnlyCollection<int> SelectionFunctionsFor(ClientSession player)
    {
        var list = new List<int>(4);
        if (player == this) return list;
        // during an arena's preparation too: the attack is then refused with the seconds left, not by the greyed icon (ARENA-01)
        if (MayAttackPlayer(player, out _) || ArenaDirectory.Of(Context).PrepLeft(this, player) > 0) list.Add(SelectionFunction.ForceAttack);
        bool busyTrading = (Trading && _tradePartner != player) || (player.Trading && player._tradePartner != this);
        if (!StallOpen && !player.StallOpen && !busyTrading) list.Add(SelectionFunction.Exchange);
        if (!Character.Friends.Any(name => name.Equals(player.Name, StringComparison.OrdinalIgnoreCase))) list.Add(SelectionFunction.MakeFriends);
        Team? team = Team;
        bool mayInvite = player.Team == null && (team == null || (team.Leader == this && team.Members.Count < TeamDirectory.MaxMembers));
        if (mayInvite) list.Add(SelectionFunction.MakeTeam);
        return list;
    }

    /// <summary>
    /// Re-sends the selected player's function list when it changed (team joined or left, friend added, PK switch, duel,
    /// stall opened...): the client keeps the list of the last 3DCO, so without this an icon stayed enabled or disabled until
    /// the player clicked the other again. Called every second.
    /// </summary>
    public void RefreshSelectionFunctions()
    {
        if (_selectionSent == 0 || _selectionSent != SelectedPlayerId) return;
        ClientSession? player = Context.World.Sessions.FirstOrDefault(other => other.ObjectId == _selectionSent);
        if (player == null || !player.InWorld || player.Scene != Scene) return;
        SendSelection(player.ObjectId, SelectionFunctionsFor(player), $"(select {player.Name}, functions changed)");
    }

    /// <summary>The player a Command window function aims at: the object of the command (0x16 of 0x10), else the last
    /// selected player.</summary>
    public ClientSession? CommandTargetPlayer()
    {
        int id = ExchangeTargetId != 0 ? ExchangeTargetId : SelectedPlayerId;
        return id == 0 ? null : Context.World.Sessions.FirstOrDefault(other => other.ObjectId == id && other.InWorld && other.Scene == Scene);
    }

    /// <summary>A selection with no functions (NPCs, pets): clears the Command window states the last selection left.</summary>
    public void SendPlainSelection(int objectId, string note) => SendSelection(objectId, Array.Empty<int>(), note);

    /// <summary>Functions on a monster or an NPC ship: Force Attack when it may be attacked.</summary>
    public static IReadOnlyCollection<int> HostileFunctions(bool mayAttack)
        => mayAttack ? new[] { SelectionFunction.ForceAttack } : Array.Empty<int>();
}
