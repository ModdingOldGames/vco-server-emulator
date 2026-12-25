using VoyageCentury.Core.Data.Codex;
using VoyageCentury.Core.Protocol.Packets;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Commands.Commands;

/// <summary>
/// The in-game Codex (OpenVCO addition, docs/codex.md, docs/protocol.md "Codex"). Client words:
/// "Codex Search &lt;text&gt;" answers "Found" (CodexFound: the best hits per kind);
/// "Codex Page &lt;kind&gt; &lt;id&gt;" answers "Page" (CodexPage; kind "home" is the start page);
/// "Codex List &lt;kind&gt; [group]" answers "List" (CodexList: the kind's groups and one group's entries).
/// Replies are JSON, base64 in 3000-character pieces: "Codex &lt;Found|Page|List&gt; &lt;offset&gt; &lt;length&gt; &lt;piece&gt;". While the
/// book is still being built (the first request after a start) the answer is "CodexBusy"; the client asks again.
/// </summary>
public sealed class CodexCommands : ITextCommand
{
    public const int Piece = 3000;

    public IEnumerable<string> Names => ["Codex"];

    public bool Execute(ClientSession session, string[] words)
    {
        if (words.Length < 2) return false;
        CodexBook? book = CodexBook.Of(session.Context);
        if (book == null)
        {
            session.Send(UiPackets.Custom("CodexBusy"), "(codex busy)");
            return true;
        }
        // the names in the reader's language are made beside the game from the first page on; a search waits for them
        bool ready = book.ReadyFor(session.Text);
        string Rest(int from) => TypedText.Of(words.Skip(from));
        switch (words[1])
        {
            case "Search":
                if (!ready)
                {
                    session.Send(UiPackets.Custom("CodexBusy"), "(codex busy)");
                    return true;
                }
                string query = Rest(2);
                if (query.Length > 60) query = query[..60];
                Send(session, "Found", Localization.LocalizedText.Codex(System.Text.Json.JsonSerializer.Serialize(book.Search(query, text: session.Text), CodexBook.Wire), session.Text));
                return true;
            case "Page" when words.Length >= 4:
                Send(session, "Page", book.PageJson(words[2], words[3], session.Text));
                return true;
            case "Home":
                Send(session, "Page", book.PageJson("home", "home", session.Text));
                return true;
            case "List" when words.Length >= 3:
                Send(session, "List", Localization.LocalizedText.Codex(System.Text.Json.JsonSerializer.Serialize(book.List(words[2], Rest(3)), CodexBook.Wire), session.Text));
                return true;
            default:
                return false;
        }
    }

    /// <summary>Sends one reply in pieces (the script channel keeps each frame short).</summary>
    public static void Send(ClientSession session, string kind, string json)
    {
        string payload = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json));
        for (int i = 0; i < payload.Length; i += Piece)
        {
            int length = Math.Min(Piece, payload.Length - i);
            session.Send(UiPackets.Custom($"Codex {kind} {i} {payload.Length} {payload.Substring(i, length)}"), "(codex)");
        }
    }
}
