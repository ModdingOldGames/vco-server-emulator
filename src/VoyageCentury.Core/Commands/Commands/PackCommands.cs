using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>
/// The pack animal (docs/design/packanimal.md, docs/protocol.md "Pack animals") [server]: PackTrain stable | buy, choose,
/// sell &lt;animal&gt; | call | name &lt;text&gt; | finds &lt;0/1&gt; | wear &lt;view&gt; &lt;slot&gt; | unwear &lt;place&gt; |
/// put &lt;view&gt; &lt;slot&gt; &lt;amount&gt; &lt;article&gt; | take, throw &lt;slot&gt; &lt;amount&gt; &lt;article&gt; |
/// move &lt;from&gt; &lt;to&gt; &lt;article&gt;.
/// </summary>
public sealed class PackCommands : ITextCommand
{
    public IEnumerable<string> Names => ["PackTrain"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length < 2) return false;
        session.ManagePackTrain(words[1], words.Skip(2).ToArray());
        return true;
    }
}
