using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

public sealed class QuestLogCommands : ITextCommand
{
    public IEnumerable<string> Names => ["SeeRw_ListNum", "SeeMemoryNum", "SeeRw_List", "SeeMemory", "NewTaskOk"];

    public bool Execute(ClientSession session, string[] words)
    {
        switch (words[0])
        {
            case "NewTaskOk":
                // 0.70 Quest Guide OK: "NewTaskOk <mode> <group>" [RE] (ClientSession.QuestGuide070.cs).
                if (words.Length < 3 || !int.TryParse(words[1], out int mode) || !int.TryParse(words[2], out int number)) return false;
                session.GuideOk(mode, number);
                return true;
            case "SeeRw_ListNum" or "SeeMemoryNum":
                int id = 0;
                if (words.Length > 2 || (words.Length == 2 && !int.TryParse(words[1], out id))) return false;
                session.WatchTask(words[0], id);
                return true;
            default:
                return words.Length == 3;
        }
    }
}

public sealed class NoviceCommands : ITextCommand
{
    public IEnumerable<string> Names => ["NoviceToNext", "ShowRewardInfo"];

    public bool Execute(ClientSession session, string[] words)
    {
        session.SystemMessage(words[0] == "NoviceToNext"
            ? "The beginner tutorial is not available on this server."
            : "There are no rewards to collect.");
        return true;
    }
}
