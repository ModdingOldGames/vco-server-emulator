using OpenVCO.Client;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Soldier96 rc8 UI-04: a plain gold circle named "ship" in the Item bag came from "/give ship". The GM command took any
/// word as an item key; it now gives only articles (by key or by name) and says so otherwise.
/// </summary>
[Collection("server")]
public sealed class GiveCommandTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public GiveCommandTests(ServerFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Give_refuses_unknown_keys_and_takes_article_names()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = "itgiveship", Password = "secret" });
        var messages = new List<string>();
        client.SystemMessageReceived += message => { lock (messages) messages.Add(message.Text); };
        await client.JoinAsync("itgiveship");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        ClientSession session;
        lock (_fixture.Server.Context.World.Sync)
            session = _fixture.Server.Context.World.Sessions.Last(s => s.InWorld && s.Name.Equals("itgiveship", StringComparison.OrdinalIgnoreCase));

        client.Say("/give ship");
        Assert.True(await client.PumpUntilAsync(() => { lock (messages) return messages.Any(m => m.Contains("No article is called 'ship'")); }, Wait), "no refusal");
        lock (_fixture.Server.Context.World.Sync) Assert.Equal(0, session.OwnedAnywhereOf("ship"));

        string key, name;
        lock (_fixture.Server.Context.World.Sync)
        {
            key = session.Context.Data.Items.StarterItems[0].Name;
            name = session.Context.Data.NameOf(key);
        }
        int before;
        lock (_fixture.Server.Context.World.Sync) before = session.OwnedAnywhereOf(key);
        client.Say($"/give {name} 2");
        Assert.True(await client.PumpUntilAsync(() => { lock (_fixture.Server.Context.World.Sync) return session.OwnedAnywhereOf(key) == before + 2; }, Wait), $"'/give {name} 2' gave nothing");
    }
}
