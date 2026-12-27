using OpenVCO.Client;
using OpenVCO.Client.World;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The doors of our own houses are wall props: they must look away from the wall they stand in. The client turns an object by its
/// placement message only, so the "Orient" of rooms.json has to be in there (in tenths of a degree); it once was not, and every
/// one of them looked north.
/// </summary>
[Collection("server")]
public sealed class OwnDoorTests(ServerFixture fixture)
{
    [ClientInstallFact]
    public async Task Our_doors_are_placed_the_way_rooms_json_turns_them()
    {
        EmbeddedServer server = fixture.Server!;
        SceneLink[] doors = SceneLinks.Load(server.Settings).Links.Where(l => l.Model is >= 4990000 and < 4995000 && l.Orient != 0).ToArray();
        Assert.Contains(doors, d => d.Scene == 1018001);
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = server.ListPort, Account = "doorwatch", Password = "secret" });
        await client.JoinAsync("Doorwatch");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        foreach (SceneLink door in doors)
        {
            client.Say("/go " + door.Scene);
            Entity? seen = null;
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == door.Scene
                && client.World.Entities.TryGetValue(door.Id, out seen) && seen.X != 0, TimeSpan.FromSeconds(15)), $"{door.Name} is not there");
            Assert.True(seen!.Orient == (int)MathF.Round(door.Orient * 10f), $"{door.Name} looks to {seen.Orient}, not {door.Orient * 10f}");
        }
    }
}
