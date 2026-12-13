using System;

namespace OpenVCO.Protocol
{
    /// <summary>
    /// Account store keys. An account is identified by its decoded account name, lower-cased (docs/protocol.md section 4
    /// "Account identity"): the beta 1.21 and 0.70 clients leave stack bytes after the name's NUL in the identity field (the
    /// 0.70 client's bytes change with the server entry chosen in its account box), so the encrypted bytes are not a
    /// stable key. Before 2026-12-06 the emulator keyed accounts by the hex of the first 16 encrypted identity bytes;
    /// <see cref="TryNameFromLegacyKey"/> and <see cref="LegacyKey"/> map those keys to names for the migration.
    /// </summary>
    public static class AccountIdentity
    {
        /// <summary>The store key of an account name: trimmed and lower-cased (names are ASCII).</summary>
        public static string Key(string accountName) => (accountName ?? "").Trim().ToLowerInvariant();

        /// <summary>
        /// The store key of a login's 32-byte identity field: the decoded name, or (an undecodable field) the legacy hex
        /// key of its first 16 bytes so such a login still gets a stable account of its own.
        /// </summary>
        public static string KeyFromIdentityField(ReadOnlySpan<byte> field)
        {
            string name = BetaCredentials.DecodeIdentity(field);
            if (name.Length > 0) return Key(name);
            return field.Length >= 16 ? Hex(field.Slice(0, 16)) : "";
        }

        /// <summary>The pre-2026-12-06 key a zero-padded login of this name produced (headless clients, bots).</summary>
        public static string LegacyKey(string accountName)
        {
            if (!BetaCredentials.IsValidAccountName(accountName)) return "";
            return Hex(BetaCredentials.EncodeIdentity(accountName).AsSpan(0, 16));
        }

        /// <summary>True for a 32-character lower-case hex key (the pre-2026-12-06 form).</summary>
        public static bool IsLegacyKey(string key)
        {
            if (key == null || key.Length != 32) return false;
            foreach (char c in key)
            {
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            }
            return true;
        }

        /// <summary>
        /// Decodes a legacy key (the first encrypted 16-byte block of the identity field; the cipher works block by
        /// block) to the account key, when the name ends inside that block. Names of 16+ characters cannot be recovered
        /// (no NUL in the block) and are matched at login through <see cref="LegacyKey"/> instead.
        /// </summary>
        public static bool TryNameFromLegacyKey(string key, out string name)
        {
            name = "";
            if (!IsLegacyKey(key)) return false;
            byte[] block = new byte[16];
            for (int i = 0; i < 16; i++) block[i] = Convert.ToByte(key.Substring(2 * i, 2), 16);
            string decoded = BetaCredentials.DecodeIdentityBlock(block);
            if (decoded.Length == 0) return false;
            name = Key(decoded);
            return true;
        }

        private static string Hex(ReadOnlySpan<byte> bytes)
        {
            const string digits = "0123456789abcdef";
            char[] text = new char[bytes.Length * 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                text[2 * i] = digits[bytes[i] >> 4];
                text[2 * i + 1] = digits[bytes[i] & 15];
            }
            return new string(text);
        }
    }
}
