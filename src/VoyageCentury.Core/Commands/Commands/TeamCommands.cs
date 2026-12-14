using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

public sealed class TeamCommands : ITextCommand
{
    public IEnumerable<string> Names => ["TeamLoot", "TeamRole", "TeamTarget", "TeamAid", "TeamInvite", "TeamObj", "KickOut", "FallOut", "ChangeTeamOceanMode", TeamDirectory.RequestKind];

    public bool Execute(ClientSession session, string[] words)
    {
        switch (words[0])
        {
            case "TeamInvite" or "TeamObj" when words.Length == 2:
                TeamDirectory.Invite(session, words[1]);
                return true;
            case "TeamLoot" when words.Length is 2 or 3 && int.TryParse(words[1], out int rule):
                TeamDirectory.SetLoot(session, rule, words.Length == 3 ? words[2] : "");
                return true;
            case "TeamRole" when words.Length == 3:
                TeamDirectory.SetRole(session, words[1], words[2]);
                return true;
            case "TeamTarget" when words.Length == 2 && int.TryParse(words[1], out int id):
                session.SelectTeammate(id);
                return true;
            case "TeamAid" when words.Length == 2 && int.TryParse(words[1], out int patient):
                session.PartyAid(patient);
                return true;
            case "KickOut" when words.Length == 2:
                TeamDirectory.Kick(session, words[1]);
                return true;
            case "FallOut":
                TeamDirectory.Leave(session);
                return true;
            case "ChangeTeamOceanMode" when words.Length == 2 && int.TryParse(words[1], out int mode):
                TeamDirectory.SetOceanMode(session, mode);
                return true;
            case TeamDirectory.RequestKind when words.Length == 2 && words[1] is "0" or "1":
                TeamDirectory.Answer(session, words[1] == "1");
                return true;
            case TeamDirectory.RequestKind when words.Length == 1:
                // the 0.70 Command window's Make Team icon (fun.ini fun0 "Team", enabled by 3DCO function 9) sends the bare
                // word with the selected player at 0x16
                if (session.CommandTargetPlayer() is { } target) TeamDirectory.Invite(session, target.Name);
                else session.SystemMessage("Select the player you want to team up with first.");
                return true;
            default:
                return false;
        }
    }
}

public sealed class TeamChatCommand : ITextCommand
{
    public IEnumerable<string> Names => ["c1"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length < 2) return true;
        string text = string.Join(' ', words.Skip(1));
        if (session.ChatAllowed("team", ref text)) TeamDirectory.Chat(session, text);
        return true;
    }
}
