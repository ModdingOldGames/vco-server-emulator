using OpenVCO.Client;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Splitting of 0x1b UI scripts used by the Unity front-end (no server needed).</summary>
public sealed class ScriptCommandTests
{
    [Fact]
    public void SplitsWordsAndDecodesTokens()
    {
        ScriptCommand c = ScriptCommand.Parse("BuyInfo 18 1 50 99");
        Assert.Equal("BuyInfo", c.Verb);
        Assert.Equal(new[] { "18", "1", "50", "99" }, c.Words);
        Assert.Equal(50, c.Int(2));
        Assert.Equal(7, c.Int(9, 7));

        ScriptCommand box = ScriptCommand.Parse("IBox RenameShip Please\u0003name - ");
        Assert.Equal(new[] { "RenameShip", "Please name", "" }, box.Words);
    }

    [Fact]
    public void SplitsBackspaceFields()
    {
        ScriptCommand q = ScriptCommand.Parse("ShowQBox Join\u0003my team?\bTeam 1\bTeam 0");
        Assert.Equal("ShowQBox", q.Verb);
        Assert.Equal(new[] { "Join my team?", "Team 1", "Team 0" }, q.Fields);

        ScriptCommand reload = ScriptCommand.Parse("UniqueSkillReload US_SWORD1 3000");
        Assert.Equal("US_SWORD1", reload.Word(0));
        Assert.Equal(3000, reload.Int(1));
        Assert.Equal("", ScriptCommand.Parse("LogoutOK").Rest);
    }
}
