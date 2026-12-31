using System.Buffers.Binary;
using System.Text;
using OpenVCO.Formats.I18n;
using OpenVCO.Protocol;

namespace VoyageCentury.Core.Localization;

/// <summary>
/// Puts the text of an outgoing message into the receiver's language (docs/i18n.md "Server text"): system messages,
/// NPC dialogue, the script boxes (MBox, QBox, IBox, requests, TopText, floating "3DA" text, player info), and bots'
/// chat. One place for every path, broadcasts included: a message built once in English and sent to many sessions is
/// translated per receiver. Text that no table knows, and players' own chat, go out byte for byte.
/// </summary>
public static class LocalizedPackets
{
    public static byte[] Rewrite(byte[] body, Translator text, Translator bots)
    {
        if (body.Length < 3 || text.IsEnglish) return body;
        try
        {
            return (ServerMsg)BinaryPrimitives.ReadUInt16LittleEndian(body) switch
            {
                ServerMsg.SystemMessage => CString(body, 3, text),
                ServerMsg.Chat => CString(body, 6, bots),
                ServerMsg.Script => Script(body, text, bots),
                ServerMsg.NpcDialogue => Dialogue(body, text),
                _ => body,
            };
        }
        catch (Exception exception) when (exception is ArgumentException or IndexOutOfRangeException or FormatException)
        {
            return body;
        }
    }

    /// <summary>A message whose text is a NUL-terminated string at <paramref name="offset"/>, to the end.</summary>
    private static byte[] CString(byte[] body, int offset, Translator text)
    {
        if (body.Length <= offset) return body;
        int end = Array.IndexOf(body, (byte)0, offset);
        if (end < 0) end = body.Length;
        string english = Raw(body, offset, end - offset);
        if (!text.TryTranslate(english, out string translated)) return body;
        byte[] bytes = Latin1.GetBytes(translated);
        var result = new byte[offset + bytes.Length + 1 + Math.Max(0, body.Length - end - 1)];
        Array.Copy(body, result, offset);
        Array.Copy(bytes, 0, result, offset, bytes.Length);
        if (end + 1 < body.Length) Array.Copy(body, end + 1, result, offset + bytes.Length + 1, body.Length - end - 1);
        return result;
    }

    private static byte[] Script(byte[] body, Translator text, Translator bots)
    {
        const int start = 10;
        if (body.Length <= start) return body;
        int end = Array.IndexOf(body, (byte)0, start);
        if (end < 0) end = body.Length;
        string script = Raw(body, start, end - start);
        string? done = TranslateScript(script, text, bots);
        if (done == null || done == script) return body;
        byte[] bytes = Latin1.GetBytes(done);
        var result = new byte[start + bytes.Length + 1];
        Array.Copy(body, result, start);
        Array.Copy(bytes, 0, result, start, bytes.Length);
        return result;
    }

    /// <summary>The script with its display text translated, or null when it carries none this knows.</summary>
    public static string? TranslateScript(string script, Translator text, Translator bots)
    {
        string command = ScriptText.CommandOf(script);
        switch (command)
        {
            case "MBox":
            case "Arrested":
            case "Request" when script.IndexOf(' ', 8) < 0:
                return Rest(script, command.Length + 1, text, token: command == "Request");
            case "Request" when script.EndsWith(" No", StringComparison.Ordinal): // UiPackets.Request, noFirst
            case "QBox":
                return Tokens(script, text, 1);
            case "ShowQBox":
            {
                int sep = script.IndexOf(ScriptText.FieldSeparator);
                string body = sep < 0 ? script[9..] : script[9..sep];
                return text.TryTranslate(body, out string t) ? "ShowQBox " + ScriptText.Line(t) + (sep < 0 ? "" : script[sep..]) : null;
            }
            case "IBox":
                return Tokens(script, text, 2, 3);
            case "NIBox":
                return Tokens(script, text, 3, 4, 5);
            case "ShowRequest":
                return Tokens(script, text, 1);
            case "ShowRequestEx":
                return Tokens(script, text, 2, 3);
            case "TopText":
                return Tokens(script, text, 2, 3);
            case "UpdatePlayerInfo":
                return Tokens(script, text, 3, 5, 6);
            case "3DA":
            {
                // floating text: "3DA\ninfo <text>\ncolo ...\n"
                int info = script.IndexOf("\ninfo ", StringComparison.Ordinal);
                if (info < 0) return null;
                int from = info + 6, to = script.IndexOf('\n', from);
                if (to < 0) to = script.Length;
                return text.TryTranslate(script[from..to], out string t) ? script[..from] + t.Replace('\n', ' ') + script[to..] : null;
            }
            case "c":
            {
                // channel chat "c <channel> <sender> <title> <text>": what bots say (players' lines match nothing)
                string[] parts = script.Split(' ', 5);
                if (parts.Length < 5 || parts[1] == "0") return null;
                return bots.TryTranslate(parts[4], out string t) ? string.Join(' ', parts[..4]) + " " + ScriptText.Line(t) : null;
            }
            default:
                return null;
        }
    }

    private static string? Rest(string script, int from, Translator text, bool token)
    {
        if (script.Length <= from) return null;
        string english = token ? ScriptText.Untoken(script[from..]) : script[from..];
        if (!text.TryTranslate(english, out string t)) return null;
        return script[..from] + (token ? ScriptText.Token(t) : ScriptText.Line(t));
    }

    /// <summary>Translates the space-separated tokens at the given indexes (0 = the command word).</summary>
    private static string? Tokens(string script, Translator text, params int[] indexes)
    {
        string[] parts = script.Split(' ');
        bool any = false;
        foreach (int i in indexes)
        {
            if (i >= parts.Length) continue;
            string english = ScriptText.Untoken(parts[i]);
            if (english.Length == 0 || !text.TryTranslate(english, out string t)) continue;
            parts[i] = ScriptText.Token(t);
            any = true;
        }
        return any ? string.Join(' ', parts) : null;
    }

    private static byte[] Dialogue(byte[] body, Translator text)
    {
        // id u16, npc u32, 0 u32, count u8, then (type u8, number i16, length i16, text) per entry, then a fixed tail
        int position = 2 + 4 + 4;
        int count = body[position++];
        var output = new List<byte>(body.Length + 64);
        output.AddRange(body.AsSpan(0, position).ToArray());
        bool changed = false;
        for (int n = 0; n < count; n++)
        {
            byte type = body[position];
            short number = BinaryPrimitives.ReadInt16LittleEndian(body.AsSpan(position + 1));
            int length = BinaryPrimitives.ReadInt16LittleEndian(body.AsSpan(position + 3));
            string english = Raw(body, position + 5, length);
            byte[] bytes = body.AsSpan(position + 5, length).ToArray();
            if (english.Length > 0 && english[0] == Translator.AsItIs)
            {
                bytes = bytes[1..];
                changed = true;
            }
            else if (text.TryTranslate(english, out string translated))
            {
                bytes = Latin1.GetBytes(translated);
                if (bytes.Length > short.MaxValue) bytes = bytes[..WireText.CutLength(bytes, short.MaxValue)];
                changed = true;
            }
            output.Add(type);
            var head = new byte[4];
            BinaryPrimitives.WriteInt16LittleEndian(head, number);
            BinaryPrimitives.WriteInt16LittleEndian(head.AsSpan(2), (short)bytes.Length);
            output.AddRange(head);
            output.AddRange(bytes);
            position += 5 + length;
        }
        if (!changed) return body;
        output.AddRange(body.AsSpan(position).ToArray());
        return output.ToArray();
    }

    private static readonly HashSet<string> Handled = new(StringComparer.Ordinal)
    {
        "MBox", "Arrested", "Request", "QBox", "ShowQBox", "IBox", "NIBox", "ShowRequest", "ShowRequestEx", "TopText", "UpdatePlayerInfo", "3DA", "c",
    };

    /// <summary>For the search for untranslated text (<see cref="MissingText"/>): "command | words" of a script this class does
    /// not translate, with a phrase the tables do not know either (the clients translate what they show); null for others.</summary>
    internal static string? Unhandled(byte[] body, Translator text)
    {
        if (body.Length <= 10 || (ServerMsg)BinaryPrimitives.ReadUInt16LittleEndian(body) != ServerMsg.Script) return null;
        int end = Array.IndexOf(body, (byte)0, 10);
        string script = Raw(body, 10, (end < 0 ? body.Length : end) - 10);
        string command = ScriptText.CommandOf(script);
        if (Handled.Contains(command)) return null;
        foreach (string token in script.Split(' ', '\n', ScriptText.FieldSeparator))
        {
            string words = ScriptText.Untoken(token).Trim();
            if (words.Length > 5 && words.Contains(' ') && words.Any(char.IsLower) && text.Exact(words) == null && !text.TryTranslate(words, out _)) return command + " | " + words;
        }
        return null;
    }

    // a name the sender put in the receiver's language already is UTF-8: read byte for char, it was encoded a second time
    // with the sentence around it ("姜饼的效果已消失。" came out garbled)
    private static string Raw(byte[] body, int offset, int length) => WireText.Decode(body.AsSpan(offset, length));
}
