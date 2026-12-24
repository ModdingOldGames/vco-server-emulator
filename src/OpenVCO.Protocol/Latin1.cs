using System;
using System.Text;

namespace OpenVCO.Protocol
{
    /// <summary>
    /// The beta client is single-byte (Latin-1 / Windows code page); strings map byte-for-char. Text with characters the
    /// single-byte form cannot hold (Turkish, Chinese: docs/i18n.md "On the wire") is sent as UTF-8 instead; only the
    /// OpenVCO client is sent such text (a session in another language than English), and it reads it back with
    /// <see cref="WireText"/>. The original clients only ever see English, so their bytes do not change.
    /// </summary>
    public static class Latin1
    {
        public static byte[] GetBytes(string value)
        {
            for (int i = 0; i < value.Length; i++)
                if (value[i] > 0xFF) return Encoding.UTF8.GetBytes(value);
            byte[] bytes = new byte[value.Length];
            for (int i = 0; i < value.Length; i++) bytes[i] = (byte)value[i];
            return bytes;
        }

        /// <summary>Strictly one byte per character, '?' for the rest (account names, passwords).</summary>
        public static byte[] GetBytesStrict(string value)
        {
            byte[] bytes = new byte[value.Length];
            for (int i = 0; i < value.Length; i++)
                bytes[i] = value[i] < 256 ? (byte)value[i] : (byte)'?';
            return bytes;
        }

        public static string GetString(ReadOnlySpan<byte> bytes)
        {
            if (WireText.DecodeUtf8) return WireText.Decode(bytes);
            var text = new StringBuilder(bytes.Length);
            foreach (byte value in bytes) text.Append((char)value);
            return text.ToString();
        }

        /// <summary>Byte-for-char, whatever <see cref="WireText.DecodeUtf8"/> says (the server's own reading of a client's bytes).</summary>
        public static string GetStringRaw(ReadOnlySpan<byte> bytes)
        {
            var text = new StringBuilder(bytes.Length);
            foreach (byte value in bytes) text.Append((char)value);
            return text.ToString();
        }
    }

    /// <summary>
    /// Text in the packets of a session that is not English (docs/i18n.md "On the wire"): a string is UTF-8 when its bytes
    /// are valid UTF-8 with at least one multi-byte sequence, otherwise Latin-1 byte-for-char (all English text, and
    /// German/French/Spanish text, whose letters fit Latin-1). A lone Latin-1 letter such as 0xE9 is never valid UTF-8,
    /// so older Latin-1 text reads as before.
    /// </summary>
    public static class WireText
    {
        /// <summary>
        /// Read packet strings as <see cref="Decode"/> does. The OpenVCO client turns it on; the server leaves it off and
        /// keeps a client's bytes as they came (relayed chat goes out byte for byte).
        /// </summary>
        public static bool DecodeUtf8 { get; set; }

        private static readonly UTF8Encoding Strict = new UTF8Encoding(false, true);

        public static string Decode(ReadOnlySpan<byte> bytes)
        {
            bool high = false;
            foreach (byte b in bytes)
                if (b >= 0x80) { high = true; break; }
            if (high && IsUtf8(bytes))
            {
                try { return Strict.GetString(bytes.ToArray()); }
                catch (ArgumentException) { }
            }
            var text = new StringBuilder(bytes.Length);
            foreach (byte value in bytes) text.Append((char)value);
            return text.ToString();
        }

        /// <summary>Re-reads a string that was decoded byte-for-char (each char below 256) as <see cref="Decode"/> would.</summary>
        public static string Decode(string latin1Text)
        {
            if (string.IsNullOrEmpty(latin1Text)) return latin1Text ?? "";
            var bytes = new byte[latin1Text.Length];
            for (int i = 0; i < latin1Text.Length; i++)
            {
                if (latin1Text[i] > 0xFF) return latin1Text;
                bytes[i] = (byte)latin1Text[i];
            }
            return Decode(bytes);
        }

        /// <summary>Strict UTF-8 shape check (no overlongs, no surrogates), with at least one multi-byte sequence.</summary>
        public static bool IsUtf8(ReadOnlySpan<byte> bytes)
        {
            bool multi = false;
            for (int i = 0; i < bytes.Length;)
            {
                byte b = bytes[i];
                if (b < 0x80) { i++; continue; }
                int extra = b >= 0xC2 && b <= 0xDF ? 1 : b >= 0xE0 && b <= 0xEF ? 2 : b >= 0xF0 && b <= 0xF4 ? 3 : -1;
                if (extra < 0 || i + extra >= bytes.Length) return false;
                for (int k = 1; k <= extra; k++)
                    if ((bytes[i + k] & 0xC0) != 0x80) return false;
                if (b == 0xE0 && bytes[i + 1] < 0xA0) return false;
                if (b == 0xED && bytes[i + 1] >= 0xA0) return false;
                if (b == 0xF0 && bytes[i + 1] < 0x90) return false;
                if (b == 0xF4 && bytes[i + 1] >= 0x90) return false;
                multi = true;
                i += extra + 1;
            }
            return multi;
        }

        /// <summary>The bytes of a text cut to at most <paramref name="max"/> bytes without splitting a UTF-8 sequence.</summary>
        public static int CutLength(byte[] bytes, int max)
        {
            if (bytes.Length <= max) return bytes.Length;
            int end = max;
            // step back over continuation bytes when the text is UTF-8 (Latin-1 text is cut anywhere)
            if (IsUtf8(bytes))
                while (end > 0 && (bytes[end] & 0xC0) == 0x80) end--;
            return end;
        }
    }
}
