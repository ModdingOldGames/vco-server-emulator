using OpenVCO.Formats.I18n;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>"Language &lt;code&gt;" (OpenVCO client, docs/i18n.md): the session's text tables switch at once; no answer.</summary>
public sealed class LanguageCommand : ITextCommand
{
    public IEnumerable<string> Names => ["Language"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length < 2) return false;
        session.Language = Languages.Normalize(words[1]);
        return true;
    }
}
