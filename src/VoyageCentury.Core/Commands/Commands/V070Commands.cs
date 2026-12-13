using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>
/// Queries only the 0.70 client sends (docs/protocol.md "0.70 differences"), answered by silence:
/// AskUnionInfo / AskUnionQueryBulletin - the server has no unions (guild alliances), and the client shows none;
/// CalcArmSex &lt;view&gt; - sent for item views 1, 2, 3, 4 and 14 after every scene load (UILogic_Main looks the view up
/// in DGameMan first). The reply format, if any, is not established; without one the 0.70 client plays on.
/// </summary>
/// <summary>"csBuffTable": the 0.70 client selected an object and asks for its buff rows (wn_3dwnd, RE; docs/buffs.md).</summary>
public sealed class BuffTableCommand : ITextCommand
{
    public IEnumerable<string> Names => ["csBuffTable"];

    public bool Execute(ClientSession session, string[] words)
    {
        session.AnswerBuffTable();
        return true;
    }
}

public sealed class V070QueryCommands : ITextCommand
{
    public IEnumerable<string> Names => ["AskUnionInfo", "AskUnionQueryBulletin", "CalcArmSex"];

    public bool Execute(ClientSession session, string[] words)
    {
        Log.Debug(session.Tag, $"0.70 query '{string.Join(' ', words)}': no answer needed");
        return true;
    }
}
