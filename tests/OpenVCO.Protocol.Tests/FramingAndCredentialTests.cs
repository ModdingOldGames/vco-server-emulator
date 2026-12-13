using System.Security.Cryptography;
using System.Text;
using OpenVCO.Protocol;
using Xunit;

namespace OpenVCO.Protocol.Tests;

public sealed class FramingAndCredentialTests
{
    [Fact]
    public void Framing_escapes_marker_and_round_trips_across_split_reads()
    {
        byte[] body = [0x13, 0x00, 0xEE, 0x01, 0xEE, 0xEE, 0x00, 0x42];
        byte[] framed = MessageFramer.Frame(body);
        Assert.Equal(new byte[] { 0x13, 0x00, 0xEE, 0x00, 0x01, 0xEE, 0x00, 0xEE, 0x00, 0x00, 0x42, 0xEE, 0xEE }, framed);

        var deframer = new MessageDeframer();
        var messages = new List<byte[]>();
        byte[] stream = [.. framed, .. MessageFramer.Frame([0x06, 0x00])];
        foreach (byte value in stream) messages.AddRange(deframer.Feed([value]));
        Assert.Equal(2, messages.Count);
        Assert.Equal(body, messages[0]);
        Assert.Equal(new byte[] { 0x06, 0x00 }, messages[1]);
    }

    // Synthetic QA credentials of the C++ reference test client (tests/beta_wire.py): account "vcotest", password "111111".
    private const string QaIdentity = "2be5bda3f4edca41e22a61bc7c62ce8a1c8f93ca5cb1850231b7313e0f3a37ec";
    private const string QaPassword = "abd3565e3f4c9092e1667973e2f5fa2f39326135343964643561333330313132";

    [Fact]
    public void Identity_field_matches_reference_and_decodes()
    {
        // The captured beta field carries uninitialised bytes after the name's NUL, so only its decoding is comparable.
        Assert.Equal("vcotest", BetaCredentials.DecodeIdentity(Convert.FromHexString(QaIdentity)));
        byte[] field = BetaCredentials.EncodeIdentity("vcotest");
        Assert.Equal("vcotest", BetaCredentials.DecodeIdentity(field));
        Assert.Equal(field, BetaCredentials.EncodeIdentity("vcotest"));
        Assert.Equal("mixedcase", BetaCredentials.DecodeIdentity(BetaCredentials.EncodeIdentity("MixedCase")));
        Assert.Equal("", BetaCredentials.DecodeIdentity(new byte[32]));
    }

    [Fact]
    public void Password_field_matches_reference_and_decodes_to_md5()
    {
        byte[] field = BetaCredentials.EncodePassword("111111");
        Assert.Equal(QaPassword, Convert.ToHexString(field).ToLowerInvariant());
        Assert.Equal(MD5.HashData(Encoding.ASCII.GetBytes("111111")), BetaCredentials.DecodePassword(field));
    }

    [Fact]
    public void Login_message_is_86_bytes_and_parses_back()
    {
        byte[] login = ClientPackets.Login("vcotest", "111111");
        Assert.Equal(ProtocolConstants.LoginMessageSize, login.Length);
        LoginRequest request = ClientMessages.Login(login);
        Assert.Equal("vcotest", request.Account);
        Assert.Equal(ClientPackets.BetaClientVersion, BitConverter.ToUInt32(login, 0x42));
    }
}
