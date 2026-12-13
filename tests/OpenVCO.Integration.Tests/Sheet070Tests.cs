using OpenVCO.Client;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>The 0.70 character sheet ([Role] RoleAttrib0-15) reads ten properties the beta never had (properties.json tail).</summary>
[Collection("server")]
public sealed class Sheet070Tests
{
    private readonly ServerFixture _fixture;

    public Sheet070Tests(ServerFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Own_properties_carry_the_070_sheet_rows()
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "sheet070", Password = "secret" });
        await client.JoinAsync("sheet070");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Properties.ContainsKey("WorkLevel"), TimeSpan.FromSeconds(10)), "no WorkLevel");
        foreach (string name in new[] { "DoubleDamage", "DoubleDamage0_", "AddDamageScope", "AddDamageSco0_", "Ward", "SkillHap", "Physique", "Response", "Backbone" })
            Assert.True(client.World.Self.Properties.ContainsKey(name), name);
        Assert.True(client.World.Self.Int("WorkLevel") > 0);
        client.Disconnect();
    }
}
