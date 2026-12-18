using VoyageCentury.Core.Population;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>GUILD-01: bot guilds get varied tenets and a symbol of the 0.70 guild emblems (TEXTURES/interface/ConFlag).</summary>
public sealed class BotGuildLookTests
{
    [Fact]
    public void Bot_guilds_differ_in_tenet_and_symbol()
    {
        var random = new Random(7);
        var looks = Enumerable.Range(0, 40).Select(_ => ActivitySimulator.BotGuildLook(random)).ToList();
        Assert.True(looks.Select(l => l.Tenet).Distinct().Count() >= 5);
        Assert.True(looks.Select(l => l.Flag).Distinct().Count() >= 10);
        Assert.All(looks, l => Assert.InRange(l.Flag, 0, ActivitySimulator.BotGuildFlags - 1));
        Assert.DoesNotContain(looks, l => l.Tenet.Contains("All sailors welcome"));
    }

    [Client070InstallFact]
    public void Every_bot_symbol_is_a_client_emblem()
    {
        string dir = Path.Combine(TestEnvironment.ClientPath!, "resource", "TEXTURES", "interface", "ConFlag");
        for (int flag = 0; flag < ActivitySimulator.BotGuildFlags; flag++)
            Assert.True(Directory.EnumerateFiles(dir, flag + ".tga*").Any(), $"no emblem {flag}");
    }
}
