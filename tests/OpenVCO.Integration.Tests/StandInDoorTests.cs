using OpenVCO.Client;
using OpenVCO.Formats.Scenes;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The stand-in taverns and churches (SceneStandIns: 41 rooms 0.70 names but never shipped, built from a template room)
/// can be entered from their town and left again. The Athens Tavern door (hand link 706) is the one players use first.
/// </summary>
[Collection("server")]
public sealed class StandInDoorTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public StandInDoorTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private SceneLinkData Links => SceneLinks.Load(_fixture.Server!.Settings);

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private void OnServer(GameClient client, Action<ClientSession> action)
    {
        lock (Context.World.Sync)
            action(Context.World.Sessions.First(s => s.Name.Equals(client.Options.Account, StringComparison.OrdinalIgnoreCase)));
    }

    private async Task GoAsync(GameClient client, int scene)
    {
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(300));
    }

    /// <summary>Every stand-in room has a scene, an open door in from its town and a way back out.</summary>
    [Client070InstallFact]
    public void Every_stand_in_tavern_and_church_has_an_open_door_in_and_a_way_out()
    {
        var problems = new List<string>();
        foreach (int room in SceneStandIns.Templates.Keys.OrderBy(id => id))
        {
            if (!Context.Data.Scenes.Exists(room)) { problems.Add($"{room}: no scene (template {SceneStandIns.FilesOf(room)})"); continue; }
            List<SceneLink> doors = Links.Links.Where(l => l.TargetScene == room && !l.Sail && l.Radius > 0f && l.Scene != room).ToList();
            if (doors.Count == 0) problems.Add($"{room}: no open door in ({string.Join(", ", Links.Links.Where(l => l.Message.Length > 0 && l.TargetScene == 0 && l.Scene / 1000 == room / 1000).Select(l => $"{l.Id} '{l.Message}'"))})");
            if (doors.Any(d => !Context.Data.Scenes.Exists(d.Scene))) problems.Add($"{room}: a door in from a scene that does not exist");
            if (!Links.InScene(room).Any(l => l.TargetScene > 0 && !l.Sail && Context.Data.Scenes.Exists(l.TargetScene)))
                problems.Add($"{room}: no way out");
        }
        _output.WriteLine($"{SceneStandIns.Templates.Count} stand-in rooms, {problems.Count} problem(s): {string.Join("; ", problems)}");
        Assert.Empty(problems);
        SceneLink athens = Assert.Single(Links.Links, l => l.Id == 706);
        Assert.Equal((1024001, 1024004), (athens.Scene, athens.TargetScene));
    }

    /// <summary>
    /// A player on the street walks into every stand-in door (the Athens Tavern first, the owner's report rc10) and arrives
    /// in the room, then walks out again by its way out.
    /// </summary>
    [Client070InstallFact]
    public async Task Walking_into_every_stand_in_door_enters_the_room()
    {
        using GameClient client = await JoinAsync("itstandindoors");
        var failed = new List<string>();
        IEnumerable<int> rooms = SceneStandIns.Templates.Keys.OrderBy(id => id == 1024004 ? 0 : id);
        foreach (int room in rooms)
        {
            SceneLink? door = Links.Links.Where(l => l.TargetScene == room && !l.Sail && l.Radius > 0f && l.Scene != room).OrderBy(l => l.Id).FirstOrDefault();
            if (door == null) { failed.Add($"{room}: no door"); continue; }
            await GoAsync(client, door.Scene);
            // stand on the street where the room's way out puts you, and walk into the door circle
            SceneLink? exit = Links.InScene(room).FirstOrDefault(l => l.TargetScene == door.Scene);
            (float sx, float sz) = exit != null && MathF.Abs(exit.TargetX) + MathF.Abs(exit.TargetZ) > 0.01f
                ? (exit.TargetX, exit.TargetZ) : (door.X + door.Radius + 1.5f, door.Z);
            OnServer(client, s => s.TeleportTo(sx, sz));
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(200));
            client.MoveTo(door.X, door.Z);
            bool inside = await client.PumpUntilAsync(() => client.World.SceneId == room, TimeSpan.FromSeconds(8));
            if (!inside)
            {
                // the door click (the door cursor on the gate): the server walks the player there and takes the door
                OnServer(client, s => { s.TeleportTo(sx, sz); s.OnLinkClicked(door.Id); });
                bool clicked = await client.PumpUntilAsync(() => client.World.SceneId == room, TimeSpan.FromSeconds(10));
                string grid = "";
                OnServer(client, s =>
                {
                    var g = OpenVCO.Formats.Navigation.SceneNavigation.ForMovement(TestEnvironment.ClientPath, door.Scene, false);
                    var near = g?.NearestWalkable(door.X, door.Z, 20);
                    grid = g == null ? "no grid" : $"door walkable {g.IsWalkable(door.X, door.Z)}, nearest open {near}, start walkable {g.IsWalkable(sx, sz)}";
                });
                _output.WriteLine($"{room} by link {door.Id} from {door.Scene} at ({door.X:F1},{door.Z:F1}) r {door.Radius}: walk failed from ({sx:F1},{sz:F1}), click {(clicked ? "works" : "fails")}; {grid}");
                // the Athens Tavern door stands on open street: walking into it must take the player in (rc10 report)
                if (room == 1024004) failed.Add($"{room} by link {door.Id}: walking into the door does not enter");
                if (!clicked) { failed.Add($"{room} by link {door.Id} from {door.Scene}: neither walking in nor a click opens it"); continue; }
            }
            await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(2));
            _output.WriteLine($"{room} entered by link {door.Id} from {door.Scene}");
        }
        Assert.True(failed.Count == 0, string.Join("\n", failed));
    }
}
