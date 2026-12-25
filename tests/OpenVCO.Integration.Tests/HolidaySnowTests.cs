using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The holiday snow (ClientSession.HolidaySnow): while Christmas runs, snow (scene state SceneSnow 1) and the Snowflake state
/// (VIP003) come from Athens Port only; Athens City, Suburb, Offshore, Tavern, another port and the world map get neither;
/// with the event off Athens Port has no snow either. Logging in no longer gives the Snowflake.
/// </summary>
[Collection("server")]
public sealed class HolidaySnowTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public HolidaySnowTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private ClientSession? Find(string account)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name.Equals(account, StringComparison.OrdinalIgnoreCase));
    }

    private T OnServer<T>(GameClient client, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(Find(client.Options.Account)!);
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        Assert.True(await client.PumpUntilAsync(() => Find(account) != null, Wait), "no session");
        return client;
    }

    private static async Task GoAsync(GameClient client, int scene, bool ship = false)
    {
        client.Say((ship ? "/ship " : "/go ") + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.SceneProperties.ContainsKey("SceneSnow"), Wait), $"did not reach {scene}");
        // two buff ticks (one a second)
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(2200));
    }

    private void Event(bool on)
    {
        lock (World.Sync) EventDirectory.Of(Context).Force(ClientSession.HolidaySnowEvent, on);
    }

    [ClientInstallFact]
    public async Task Christmas_snow_and_the_snowflake_come_from_athens_port_only()
    {
        try
        {
            // a new player starts in Athens Port, in the snow while Christmas runs: log in from a scene without snow
            Event(true);
            using (GameClient first = await JoinAsync("snowfall"))
            {
                await GoAsync(first, 1024001);
                OnServer(first, s => s.RemoveBuff(ClientSession.SnowflakeBuff));
            }
            Assert.True(SpinWait.SpinUntil(() => Find("snowfall") == null, Wait), "still in the world");
            using (GameClient client = await JoinAsync("snowfall"))
            {
                Assert.Equal(1024001, OnServer(client, s => s.Scene));
                Assert.False(OnServer(client, s => s.HasBuff(ClientSession.SnowflakeBuff)), "the Snowflake came with the login");

                // Athens Port: snow and the Snowflake for its full time
                await GoAsync(client, ClientSession.HolidaySnowScene);
                Assert.Equal("1", client.World.SceneText("SceneSnow"));
                Assert.True(OnServer(client, s => s.HasBuff(ClientSession.SnowflakeBuff)), "no Snowflake in Athens Port");
                Assert.InRange(OnServer(client, s => s.BuffSecondsLeft(ClientSession.SnowflakeBuff)), ClientSession.EventBuffSeconds - 5, ClientSession.EventBuffSeconds);

                // the state runs on (not reset) after leaving, without snow there
                await GoAsync(client, 1024001);
                Assert.Equal("0", client.World.SceneText("SceneSnow"));
                Assert.True(OnServer(client, s => s.HasBuff(ClientSession.SnowflakeBuff)), "the Snowflake ended on leaving the port");

                // standing in the snow does not reset a running Snowflake
                OnServer(client, s => s.RemoveBuff(ClientSession.SnowflakeBuff) && s.ApplyBuff(ClientSession.SnowflakeBuff, 100, "test"));
                await GoAsync(client, ClientSession.HolidaySnowScene);
                Assert.InRange(OnServer(client, s => s.BuffSecondsLeft(ClientSession.SnowflakeBuff)), 1, 100);

                // every other scene: no snow, no Snowflake (city, suburb, tavern, another port, offshore, the world map)
                foreach ((int scene, bool ship) in new[] { (1024001, false), (1024999, false), (1024004, false), (1007002, false), (1024003, true), (1000001, true) })
                {
                    OnServer(client, s => s.RemoveBuff(ClientSession.SnowflakeBuff));
                    await GoAsync(client, scene, ship);
                    _output.WriteLine($"{scene}: SceneSnow {client.World.SceneText("SceneSnow")}");
                    Assert.Equal("0", client.World.SceneText("SceneSnow"));
                    Assert.False(OnServer(client, s => s.HasBuff(ClientSession.SnowflakeBuff)), $"Snowflake given in {scene}");
                }

                // event off: Athens Port has neither
                Event(false);
                OnServer(client, s => s.RemoveBuff(ClientSession.SnowflakeBuff));
                await GoAsync(client, ClientSession.HolidaySnowScene);
                Assert.Equal("0", client.World.SceneText("SceneSnow"));
                Assert.False(OnServer(client, s => s.HasBuff(ClientSession.SnowflakeBuff)), "Snowflake with the event off");

                // the event starting turns the snow on where the player stands
                Event(true);
                Assert.True(await client.PumpUntilAsync(() => client.World.SceneText("SceneSnow") == "1", Wait), "no snow when the event began");
                Assert.True(await client.PumpUntilAsync(() => OnServer(client, s => s.HasBuff(ClientSession.SnowflakeBuff)), Wait), "no Snowflake when the event began");
            }
        }
        finally
        {
            lock (World.Sync) EventDirectory.Of(Context).Calendar();
        }
    }
}
