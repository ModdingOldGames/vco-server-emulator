using System;
using System.Collections.Generic;

namespace OpenVCO.Protocol
{
    /// <summary>
    /// Helpers for the text the server puts into <see cref="ServerMsg.Script"/> (0x1b) messages: a command word followed by
    /// space-separated tokens. Tokens cannot contain spaces, so the server replaces blanks with 0x03; multi-field payloads
    /// use 0x08 (backspace) as a field separator.
    /// </summary>
    public static class ScriptText
    {
        public const char Blank = '\u0003';
        public const char FieldSeparator = '\b';

        public static string Token(string text)
        {
            string cleaned = Line(text).Trim().Replace(' ', Blank).Replace('\t', Blank);
            return cleaned.Length == 0 ? "-" : cleaned;
        }

        public static string Line(string text)
            => text.Replace("\r", "").Replace('\n', ' ').Replace(FieldSeparator, ' ');

        /// <summary>Reverses <see cref="Token"/> ("-" becomes empty, 0x03 becomes a space).</summary>
        public static string Untoken(string token) => token == "-" ? "" : token.Replace(Blank, ' ');

        /// <summary>The command word of a script (text up to the first space or newline).</summary>
        public static string CommandOf(string script)
        {
            int end = script.IndexOfAny(new[] { ' ', '\n' });
            return end < 0 ? script : script.Substring(0, end);
        }

        /// <summary>
        /// Parses a channel chat line "c &lt;channel&gt; &lt;sender&gt; &lt;title&gt; &lt;text...&gt;" (or the whisper echo "c 0 &lt;receiver&gt; &lt;text&gt;").
        /// </summary>
        public static bool TryParseChannelChat(string script, out ChannelChatLine line)
        {
            line = default;
            if (!script.StartsWith("c ", StringComparison.Ordinal)) return false;
            string[] parts = script.Split(new[] { ' ' }, 5);
            if (parts.Length < 3 || !int.TryParse(parts[1], out int channel)) return false;
            if (channel == 0)
            {
                line = new ChannelChatLine(0, Untoken(parts[2]), "", parts.Length > 3 ? string.Join(" ", parts, 3, parts.Length - 3) : "");
                return true;
            }
            if (parts.Length < 4) return false;
            line = new ChannelChatLine(channel, Untoken(parts[2]), Untoken(parts[3]), parts.Length > 4 ? parts[4] : "");
            return true;
        }

        /// <summary>Parses the "3DA" floating text block (key/value lines: info, colo, weff, x, y, z...).</summary>
        public static Dictionary<string, string> ParseBlock(string script)
        {
            var values = new Dictionary<string, string>();
            string[] lines = script.Split('\n');
            for (int i = 1; i < lines.Length; i++)
            {
                string row = lines[i];
                if (row.Length == 0) continue;
                int space = row.IndexOf(' ');
                if (space < 0) values[row] = "";
                else values[row.Substring(0, space)] = row.Substring(space + 1);
            }
            return values;
        }
    }

    public readonly struct ChannelChatLine
    {
        public ChannelChatLine(int channel, string sender, string title, string text)
        {
            Channel = channel;
            Sender = sender;
            Title = title;
            Text = text;
        }

        /// <summary>0 = whisper echo, otherwise <see cref="ChatChannel"/>.</summary>
        public int Channel { get; }
        public string Sender { get; }
        public string Title { get; }
        public string Text { get; }
    }
}
