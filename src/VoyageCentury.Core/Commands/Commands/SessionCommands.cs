using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

public sealed class LogoutCommands : ITextCommand
{
    public IEnumerable<string> Names => ["AskLogout", "CancelLogout"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words[0] == "AskLogout") session.BeginLogout();
        else session.CancelLogout();
        return true;
    }
}

public sealed class PlayerInfoCommand : ITextCommand
{
    public IEnumerable<string> Names => ["GetPlayerInfo"];

    public bool Execute(ClientSession session, string[] words)
    {
        session.SendPlayerInfo(words.Length > 1 ? words[1] : "");
        return true;
    }
}

public sealed class FriendCommands : ITextCommand
{
    public IEnumerable<string> Names => ["AddFriend", "RemoveFriend", "AddBlacklist", "RemoveBlacklist"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length is < 2 or > 3) return false;
        bool blacklist = words[0].EndsWith("Blacklist", StringComparison.Ordinal) || (words.Length == 3 && words[2] == "1");
        session.ChangeFriend(words[1], words[0].StartsWith("Add", StringComparison.Ordinal), blacklist);
        return true;
    }
}

public sealed class ChatChannelCommand : ITextCommand
{
    public IEnumerable<string> Names => ["c2", "c4", "c5"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length < 2) return true;
        string text = string.Join(' ', words.Skip(words[0] == "c5" ? 2 : 1));
        switch (words[0])
        {
            case "c5":
                if (words.Length > 2 && session.ChatAllowed("whisper", ref text)) session.Whisper(words[1], text);
                return true;
            case "c2":
                if (session.ChatAllowed("city", ref text)) session.Broadcast(ChatChannel.City, text);
                return true;
            default:
                if (session.ChatAllowed("world", ref text)) session.Broadcast(ChatChannel.Public, text);
                return true;
        }
    }
}

public sealed class AnswerCommand : ITextCommand
{
    public IEnumerable<string> Names => ["Answer"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length != 2 || words[1] is not ("Y" or "N")) return false;
        session.Answer(words[1] == "Y");
        return true;
    }
}

/// <summary>
/// The 0.70 offshore window dlgExitOffing ("Please choose"): btnDock sends GoPort, btnHighSea sends LeaveGroup
/// (UILogic_Main dlgExitOffing.cpp [RE]). In an offshore scene they take the exit to the dock or to the high seas
/// (ClientSession.TakeShortWay); elsewhere LeaveGroup has nothing to leave (battle and coast groups are not modelled).
/// </summary>
public sealed class LeaveGroupCommand : ITextCommand
{
    public IEnumerable<string> Names => ["LeaveGroup", "GoPort"];

    public bool Execute(ClientSession session, string[] words)
    {
        // the Leave button of a sea battlefield (CanLeaveGroup 1 / -1, SeaWorld.Battlefields)
        if (words[0] == "LeaveGroup" && session.LeaveBattlefield()) return true;
        // the same button in a land instance copy: back out at the instance's portal, refused in combat (ClientSession.InstanceLeave)
        if (words[0] == "LeaveGroup" && session.LeaveInstance()) return true;
        if (session.TakeShortWay(toPort: words[0] == "GoPort")) return true;
        if (words[0] == "GoPort")
        {
            session.SystemMessage("There is no dock to put in at from here.");
            return true;
        }
        session.Send(UiPackets.CanLeaveGroup(LeaveGroupState.Hidden), "(hide leave button)");
        session.SystemMessage("There is nothing to leave here.");
        return true;
    }
}
