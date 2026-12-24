using System;
using System.Security.Cryptography;
using System.Text;

namespace OpenVCO.Formats.I18n
{
    /// <summary>
    /// The published translation tables hold no sentence of the original game (docs/i18n.md, "Published tables"): where the
    /// English key is the game's own text, the key is this hash of it. A player's setup reads his own 0.70 files, finds the
    /// sentence with the same hash and writes the readable table on his computer. Tables skip keys that begin with '_', so a
    /// key nobody could find leaves the English text, never an empty one.
    /// </summary>
    public static class HiddenKey
    {
        public const string Prefix = "_h:";

        /// <summary>The first 128 bits of the SHA-256 of the key's UTF-8 text.</summary>
        public static string Of(string english)
        {
            using var sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(english));
            var text = new StringBuilder(Prefix, Prefix.Length + 32);
            for (int i = 0; i < 16; i++) text.Append(hash[i].ToString("x2"));
            return text.ToString();
        }

        public static bool Is(string key) => key.StartsWith(Prefix, StringComparison.Ordinal);
    }
}
