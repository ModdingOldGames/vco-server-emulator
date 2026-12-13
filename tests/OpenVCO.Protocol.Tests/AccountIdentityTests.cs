using System.Text;
using OpenVCO.Protocol;
using Xunit;

namespace OpenVCO.Protocol.Tests;

/// <summary>Account keys by decoded name (docs/protocol.md section 4 "Account identity").</summary>
public sealed class AccountIdentityTests
{
    // Captured from the 0.70 client (account "tester70"); stack bytes follow the name's NUL inside the first block.
    private const string Captured070 = "0000efbc960c2b38f2d5866fafa1c4b4b3165131c4dd6186aac8380cc27828c14974e3a87664e85456c470aa178ec0cf01ef66383463313865643663303737393562740000000000ed3c44047c000000fa3c44043009";

    [Fact]
    public void The_captured_070_login_keys_by_its_name_although_its_encrypted_bytes_differ_from_a_clean_field()
    {
        byte[] login = Hex(Captured070);
        byte[] field = login.AsSpan(2, BetaCredentials.FieldSize).ToArray();
        Assert.Equal("tester70", AccountIdentity.KeyFromIdentityField(field));
        // The old key (hex of the encrypted bytes) differed from a clean zero-padded login of the same name.
        Assert.NotEqual(AccountIdentity.LegacyKey("tester70"), Convert.ToHexString(field, 0, 16).ToLowerInvariant());
    }

    [Fact]
    public void Server_labels_or_stack_bytes_after_the_name_and_letter_case_do_not_change_the_key()
    {
        string[] keys =
        {
            AccountIdentity.KeyFromIdentityField(BetaCredentials.EncodeIdentity("Captain7", Encoding.ASCII.GetBytes("Telecommunication > NA_HH"))),
            AccountIdentity.KeyFromIdentityField(BetaCredentials.EncodeIdentity("captain7", Encoding.ASCII.GetBytes("Localhost"))),
            AccountIdentity.KeyFromIdentityField(BetaCredentials.EncodeIdentity("CAPTAIN7")),
            AccountIdentity.Key(" Captain7 "),
        };
        Assert.All(keys, key => Assert.Equal("captain7", key));
    }

    [Fact]
    public void Legacy_keys_decode_to_names_when_the_name_ends_in_the_first_block()
    {
        byte[] noisy = BetaCredentials.EncodeIdentity("finala1", new byte[] { 0x94, 0xd3, 0x1a, 0x00, 0x5e, 0x5c, 0x01 });
        Assert.True(AccountIdentity.TryNameFromLegacyKey(Convert.ToHexString(noisy, 0, 16).ToLowerInvariant(), out string name));
        Assert.Equal("finala1", name);
        Assert.True(AccountIdentity.TryNameFromLegacyKey(AccountIdentity.LegacyKey("Player"), out name));
        Assert.Equal("player", name);
        // 16+ characters: no NUL in the first block, the name cannot be recovered from the key (moved at login instead).
        Assert.False(AccountIdentity.TryNameFromLegacyKey(AccountIdentity.LegacyKey("averylongaccount1"), out _));
        Assert.False(AccountIdentity.TryNameFromLegacyKey("player", out _));
        Assert.True(AccountIdentity.IsLegacyKey(AccountIdentity.LegacyKey("x")));
    }

    private static byte[] Hex(string hex)
    {
        var bytes = new byte[hex.Length / 2];
        for (int i = 0; i < bytes.Length; i++) bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
        return bytes;
    }
}
