using System.Text;
using OpenVCO.Protocol;
using Xunit;

namespace OpenVCO.Protocol.Tests;

/// <summary>Text of other languages on the wire (docs/i18n.md "On the wire"): English and Latin-1 unchanged, the rest UTF-8.</summary>
public sealed class WireTextTests
{
    [Fact]
    public void Latin1_text_keeps_one_byte_per_character()
    {
        Assert.Equal(new byte[] { (byte)'K', 0xE4, (byte)'s', (byte)'e' }, Latin1.GetBytes("Käse"));
        Assert.Equal("Käse", WireText.Decode(Latin1.GetBytes("Käse")));
        Assert.Equal("Athens", WireText.Decode(Encoding.ASCII.GetBytes("Athens")));
    }

    [Theory]
    [InlineData("Ğemi şehirde, İstanbul")]
    [InlineData("雅典城市码头")]
    public void Text_beyond_latin1_goes_as_utf8_and_reads_back(string text)
    {
        byte[] bytes = Latin1.GetBytes(text);
        Assert.Equal(Encoding.UTF8.GetBytes(text), bytes);
        Assert.Equal(text, WireText.Decode(bytes));
        // the server reads it byte for byte and relays the same bytes
        Assert.Equal(bytes, Latin1.GetBytes(Latin1.GetStringRaw(bytes)));
        Assert.Equal(text, WireText.Decode(Latin1.GetStringRaw(bytes)));
    }

    [Fact]
    public void Cut_strings_never_split_a_utf8_letter()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("雅典城");
        Assert.Equal(6, WireText.CutLength(bytes, 7));
        byte[] fixedField = new PacketWriter().WriteFixedString("雅典城", 7).ToArray();
        Assert.Equal("雅典", WireText.Decode(new PacketReader(fixedField).ReadFixedString(7) is var s ? Latin1.GetBytesStrict(s) : null!));
        Assert.Equal(5, WireText.CutLength(Latin1.GetBytes("Käse!!"), 5));
    }

    [Fact]
    public void The_login_tail_names_the_language_and_original_logins_name_none()
    {
        byte[] identity = BetaCredentials.EncodeIdentity("captain");
        byte[] password = BetaCredentials.EncodePassword("secret");
        Assert.Equal("de", ClientPackets.LoginLanguage(ClientPackets.Login(identity, password, language: "de")));
        Assert.Equal("zh", ClientPackets.LoginLanguage(ClientPackets.Login(identity, password, language: "zh")));
        byte[] original = ClientPackets.Login(identity, password);
        Assert.Equal("", ClientPackets.LoginLanguage(original));
        Assert.Equal(ProtocolConstants.LoginMessageSize, original.Length);
        Assert.Equal(ProtocolConstants.LoginMessageSize, ClientPackets.Login(identity, password, language: "tr").Length);
        Assert.Equal(new byte[16], original[ClientPackets.LoginTailOffset..]);
        // stack garbage in the tail of an original client is not a language
        byte[] garbage = (byte[])original.Clone();
        garbage[ClientPackets.LoginTailOffset] = 0xCC;
        Assert.Equal("", ClientPackets.LoginLanguage(garbage));
        Assert.Equal("Language fr", TextCommands.Language("fr"));
    }

    [Fact]
    public void The_login_tail_says_whether_the_client_draws_our_own_models()
    {
        byte[] identity = BetaCredentials.EncodeIdentity("captain");
        byte[] password = BetaCredentials.EncodePassword("secret");
        byte[] original = ClientPackets.Login(identity, password);
        Assert.False(ClientPackets.DrawsItemModels(original));
        foreach (string language in new[] { "", "en", "de" })
        {
            byte[] login = ClientPackets.Login(identity, password, language: language, drawsItemModels: true);
            Assert.True(ClientPackets.DrawsItemModels(login));
            Assert.Equal(language == "de" ? "de" : "", ClientPackets.LoginLanguage(login));
            Assert.Equal(original.Length, login.Length);
        }
        Assert.False(ClientPackets.DrawsItemModels(ClientPackets.Login(identity, password, language: "de")));
        byte[] garbage = (byte[])original.Clone();
        garbage.AsSpan(ClientPackets.LoginTailOffset).Fill(0xCC);
        garbage[^1] = 1;
        Assert.False(ClientPackets.DrawsItemModels(garbage));
    }
}
