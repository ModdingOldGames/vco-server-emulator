using System;
using System.Security.Cryptography;

namespace OpenVCO.Protocol
{
    /// <summary>
    /// Field encryption the beta 1.21 client applies to the account name and the password digest of the
    /// login message (<see cref="ClientMsg.Login"/>). Behaviour follows the open C++ reference server
    /// (vco-game-server src/protocol/identity.cpp and password.cpp): a fixed-key DES "E-swap-D-swap-E"
    /// construction over 16-byte blocks plus a fixed XOR mask. It is obfuscation, not security.
    /// </summary>
    public static class BetaCredentials
    {
        public const int FieldSize = 32;

        private static readonly byte[] IdentityKeys =
        {
            0x66, 0xf9, 0x28, 0xe8, 0xa1, 0x00, 0x9b, 0x76, 0x29, 0xa0, 0x1f, 0x8d, 0xef, 0x45, 0x89, 0x19,
        };

        private static readonly uint[] IdentityMask =
        {
            0xf8ebd0a7, 0xc4badc9c, 0xa84fd0a2, 0x74cf24b7, 0x26e24c92, 0x38efda09, 0xc3b2d047, 0x28efd49c,
        };

        private static readonly byte[] PasswordKeys =
        {
            0x10, 0x6e, 0xba, 0x55, 0x77, 0x61, 0xc7, 0x7e, 0x1e, 0xea, 0x0d, 0xeb, 0x67, 0x62, 0x93, 0xdc,
        };

        private static readonly uint[] PasswordMask = { 0xf24d83e5, 0xab2526d8, 0x32b93688, 0xaffdfe20 };

        /// <summary>Account names the beta accepts: 1-31 of [A-Za-z0-9_.-].</summary>
        public static bool IsValidAccountName(string name)
        {
            if (name.Length < 1 || name.Length > 31) return false;
            foreach (char c in name)
            {
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.';
                if (!ok) return false;
            }
            return true;
        }

        /// <summary>32-byte encrypted identity field (login message offset 2).</summary>
        public static byte[] EncodeIdentity(string accountName)
        {
            if (!IsValidAccountName(accountName)) throw new ArgumentException("invalid account name", nameof(accountName));
            byte[] field = new byte[FieldSize];
            for (int i = 0; i < accountName.Length; i++) field[i] = (byte)accountName[i];
            Xor(field, IdentityMask);
            Cipher(field, IdentityKeys, decrypt: false);
            return field;
        }

        /// <summary>
        /// Identity field with bytes after the name's NUL, as the original clients send it (they leave stack bytes there;
        /// the 0.70 client's change with the server entry of its account box). Tests use it to imitate a real login.
        /// </summary>
        public static byte[] EncodeIdentity(string accountName, byte[]? tail)
        {
            if (!IsValidAccountName(accountName)) throw new ArgumentException("invalid account name", nameof(accountName));
            byte[] field = new byte[FieldSize];
            for (int i = 0; i < accountName.Length; i++) field[i] = (byte)accountName[i];
            if (tail != null)
            {
                for (int i = 0; i < tail.Length && accountName.Length + 1 + i < FieldSize; i++) field[accountName.Length + 1 + i] = tail[i];
            }
            Xor(field, IdentityMask);
            Cipher(field, IdentityKeys, decrypt: false);
            return field;
        }

        /// <summary>Decodes a 32-byte identity field; returns the lower-cased account name or "" when invalid.</summary>
        public static string DecodeIdentity(ReadOnlySpan<byte> field)
        {
            if (field.Length != FieldSize) return "";
            byte[] clear = field.ToArray();
            Cipher(clear, IdentityKeys, decrypt: true);
            Xor(clear, IdentityMask);
            int end = Array.IndexOf(clear, (byte)0);
            if (end < 0) return "";
            string name = Latin1.GetStringRaw(clear.AsSpan(0, end));
            return IsValidAccountName(name) ? name.ToLowerInvariant() : "";
        }

        /// <summary>
        /// Decodes the first 16-byte block of an identity field; returns the lower-cased name when it ends (NUL) inside the
        /// block and is valid, else "". Used to read legacy account keys (<see cref="AccountIdentity"/>).
        /// </summary>
        public static string DecodeIdentityBlock(ReadOnlySpan<byte> block)
        {
            if (block.Length != 16) return "";
            byte[] clear = block.ToArray();
            Cipher(clear, IdentityKeys, decrypt: true);
            Xor(clear, IdentityMask);
            int end = Array.IndexOf(clear, (byte)0);
            if (end <= 0) return "";
            string name = Latin1.GetStringRaw(clear.AsSpan(0, end));
            return IsValidAccountName(name) ? name.ToLowerInvariant() : "";
        }

        /// <summary>MD5 of the password bytes (the beta hashes the typed password with MD5).</summary>
        public static byte[] PasswordDigest(string password)
        {
            using MD5 md5 = MD5.Create();
            return md5.ComputeHash(Latin1.GetBytesStrict(password));
        }

        /// <summary>32-byte password field (login message offset 34): lower-case hex MD5, first 16 characters encrypted.</summary>
        public static byte[] EncodePassword(byte[] digest)
        {
            if (digest.Length != 16) throw new ArgumentException("MD5 digest must be 16 bytes", nameof(digest));
            const string hex = "0123456789abcdef";
            byte[] field = new byte[FieldSize];
            for (int i = 0; i < 16; i++)
            {
                field[2 * i] = (byte)hex[digest[i] >> 4];
                field[2 * i + 1] = (byte)hex[digest[i] & 15];
            }
            byte[] head = field.AsSpan(0, 16).ToArray();
            Xor(head, PasswordMask);
            Cipher(head, PasswordKeys, decrypt: false);
            Array.Copy(head, field, 16);
            return field;
        }

        public static byte[] EncodePassword(string password) => EncodePassword(PasswordDigest(password));

        /// <summary>Recovers the MD5 digest from a password field, or null when the field is not valid hex after decryption.</summary>
        public static byte[]? DecodePassword(ReadOnlySpan<byte> field)
        {
            if (field.Length != FieldSize) return null;
            byte[] clear = field.ToArray();
            byte[] head = clear.AsSpan(0, 16).ToArray();
            Cipher(head, PasswordKeys, decrypt: true);
            Xor(head, PasswordMask);
            Array.Copy(head, clear, 16);
            byte[] digest = new byte[16];
            for (int i = 0; i < 16; i++)
            {
                int high = HexDigit(clear[2 * i]);
                int low = HexDigit(clear[2 * i + 1]);
                if (high < 0 || low < 0) return null;
                digest[i] = (byte)((high << 4) | low);
            }
            return digest;
        }

        private static int HexDigit(byte value)
        {
            if (value >= '0' && value <= '9') return value - '0';
            if (value >= 'a' && value <= 'f') return value - 'a' + 10;
            if (value >= 'A' && value <= 'F') return value - 'A' + 10;
            return -1;
        }

        private static void Xor(byte[] data, uint[] mask)
        {
            for (int i = 0; i < data.Length; i++)
                data[i] ^= (byte)(mask[i / 4] >> (8 * (i % 4)));
        }

        private static void Cipher(byte[] field, byte[] keys, bool decrypt)
        {
            if (field.Length == 0 || field.Length % 16 != 0) throw new ArgumentException("field must be whole 16-byte blocks");
            Des(field, keys, 0, encrypt: !decrypt);
            SwapMiddle(field);
            Des(field, keys, 8, encrypt: decrypt);
            SwapMiddle(field);
            Des(field, keys, 0, encrypt: !decrypt);
        }

        private static void SwapMiddle(byte[] data)
        {
            for (int block = 0; block < data.Length; block += 16)
            {
                for (int i = 0; i < 4; i++)
                {
                    byte a = data[block + 4 + i];
                    data[block + 4 + i] = data[block + 8 + i];
                    data[block + 8 + i] = a;
                }
            }
        }

        private static void Des(byte[] data, byte[] keys, int keyOffset, bool encrypt)
        {
            byte[] key = new byte[8];
            Array.Copy(keys, keyOffset, key, 0, 8);
            using DES des = DES.Create();
            des.Mode = CipherMode.ECB;
            des.Padding = PaddingMode.None;
            using ICryptoTransform transform = encrypt ? des.CreateEncryptor(key, null) : des.CreateDecryptor(key, null);
            byte[] output = new byte[data.Length];
            transform.TransformBlock(data, 0, data.Length, output, 0);
            Array.Copy(output, data, data.Length);
        }
    }
}
