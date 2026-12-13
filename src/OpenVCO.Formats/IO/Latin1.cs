using System;
using System.Text;

namespace OpenVCO.Formats.IO
{
    /// <summary>
    /// Lossless byte&lt;-&gt;char mapping (ISO-8859-1). The client's text files are GBK/Big5 or Latin-1;
    /// decoding as Latin-1 keeps every byte so callers can re-decode with the right code page later
    /// (see <see cref="Reencode"/>). netstandard2.1 has no Encoding.Latin1.
    /// </summary>
    public static class Latin1
    {
        public static string GetString(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length == 0) return string.Empty;
            var chars = new char[bytes.Length];
            for (int i = 0; i < bytes.Length; i++) chars[i] = (char)bytes[i];
            return new string(chars);
        }

        public static byte[] GetBytes(string text)
        {
            var bytes = new byte[text.Length];
            for (int i = 0; i < text.Length; i++) bytes[i] = text[i] <= 0xFF ? (byte)text[i] : (byte)'?';
            return bytes;
        }

        /// <summary>Reads a NUL-terminated string at <paramref name="offset"/> of <paramref name="blob"/>.</summary>
        public static string CString(byte[] blob, int offset)
        {
            if (offset < 0 || offset >= blob.Length) return string.Empty;
            int end = Array.IndexOf(blob, (byte)0, offset);
            if (end < 0) end = blob.Length;
            return GetString(new ReadOnlySpan<byte>(blob, offset, end - offset));
        }

        /// <summary>Re-decodes a string that was decoded as Latin-1 using another encoding (e.g. GBK, code page 936).</summary>
        public static string Reencode(string latin1Text, Encoding encoding) => encoding.GetString(GetBytes(latin1Text));
    }
}
