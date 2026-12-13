using System;
using System.Text;

namespace OpenVCO.Protocol
{
    /// <summary>The beta client is single-byte (Latin-1 / Windows code page); strings map byte-for-char.</summary>
    public static class Latin1
    {
        public static byte[] GetBytes(string value)
        {
            byte[] bytes = new byte[value.Length];
            for (int i = 0; i < value.Length; i++)
                bytes[i] = value[i] < 256 ? (byte)value[i] : (byte)'?';
            return bytes;
        }

        public static string GetString(ReadOnlySpan<byte> bytes)
        {
            var text = new StringBuilder(bytes.Length);
            foreach (byte value in bytes) text.Append((char)value);
            return text.ToString();
        }
    }
}
