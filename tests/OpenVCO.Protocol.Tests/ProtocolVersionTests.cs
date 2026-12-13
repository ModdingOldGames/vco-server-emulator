using OpenVCO.Protocol;
using Xunit;

namespace OpenVCO.Protocol.Tests;

/// <summary>Wire facts shared by beta 1.21 and 0.70 (docs/protocol.md "0.70 differences").</summary>
public sealed class ProtocolVersionTests
{
    [Fact]
    public void Both_generations_send_login_version_word_116_in_an_86_byte_login()
    {
        // 0.70's VoyCli.dll builds the login exactly like beta 1.21's VoyClient.dll: version 0x74 at 0x42.
        byte[] login = ClientPackets.Login("captain", "secret");
        Assert.Equal(86, login.Length);
        Assert.Equal(0x74u, System.BitConverter.ToUInt32(login, 0x42));
        Assert.Equal(116u, ClientPackets.BetaClientVersion);
    }

    [Fact]
    public void A_real_070_login_decodes_like_a_beta_login()
    {
        // Captured from the 0.70 client (account "tester70"); bytes after the 16-byte string field at 0x46 are stack garbage.
        byte[] login = Hex("0000efbc960c2b38f2d5866fafa1c4b4b3165131c4dd6186aac8380cc27828c14974e3a87664e85456c470aa178ec0cf01ef66383463313865643663303737393562740000000000ed3c44047c000000fa3c44043009");
        Assert.Equal(86, login.Length);
        Assert.Equal("tester70", BetaCredentials.DecodeIdentity(login.AsSpan(2, BetaCredentials.FieldSize)));
        Assert.Equal(0x74u, System.BitConverter.ToUInt32(login, 0x42));
    }

    [Fact]
    public void The_beta_is_the_default_generation()
    {
        Assert.Equal(ProtocolVersion.Beta121, default(ProtocolVersion));
        Assert.Equal(1, (int)ProtocolVersion.V070);
    }

    private static byte[] Hex(string hex)
    {
        var bytes = new byte[hex.Length / 2];
        for (int i = 0; i < bytes.Length; i++) bytes[i] = System.Convert.ToByte(hex.Substring(i * 2, 2), 16);
        return bytes;
    }
}
