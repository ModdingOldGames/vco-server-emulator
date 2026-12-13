using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Leaving an offshore scene as in 0.70: sailing into one of its exits ("Go ashore" by the harbour, "To the high seas" out
/// at sea) opens the "Please choose" window (dlgExitOffing, server script ShowShortWay); "Go to the Dock" sends GoPort,
/// "Go to the Open Sea" sends LeaveGroup (UILogic_Main [RE]). The exits carry the gate marker on the water, and every
/// offshore exit lies on the scene's main water, where ships can sail (the bounds clamp keeps ships on it).
/// </summary>
[Collection("server")]
public sealed class SeaTransitionTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private const int AthensPort = 1024002, AthensOffshore = 1024003, HighSeas = 1000001;

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _scripts = new();

    public SeaTransitionTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var scripts = new List<string>();
        client.ScriptReceived += message => { lock (scripts) scripts.Add(message.Text); };
        _scripts[client] = scripts;
        await client.JoinAsync(account[..1].ToUpperInvariant() + account[1..]);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task ShipToAsync(GameClient client, int scene)
    {
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 1300);
    }

    private static async Task TeleportAsync(GameClient client, float x, float z)
    {
        client.Say(FormattableString.Invariant($"/tp {x} {z} hold"));
        await Pump(client, 400);
    }

    private int Count(GameClient client, string script)
    {
        lock (_scripts[client]) return _scripts[client].Count(text => text.Trim() == script);
    }

    private NavGrid Grid(int scene) => SceneNavigation.ForMovement(Context.Settings.ResourcePath, scene, atSea: true)!;

    /// <summary>The main-water point nearest to the exit's centre that lies inside its reach (null: none).</summary>
    private (float X, float Z)? WaterInside(SceneLink link)
    {
        NavGrid grid = Grid(link.Scene);
        float reach = ClientSession.SeaExitReach(Context, link);
        (float X, float Z)? best = null;
        float bestD = float.MaxValue;
        for (float dx = -reach; dx <= reach; dx += grid.CellSize / 2)
            for (float dz = -reach; dz <= reach; dz += grid.CellSize / 2)
            {
                float d = MathF.Sqrt(dx * dx + dz * dz);
                // a little inside the edge, so a ship stopping there is clearly in
                if (d > reach - 2f || d >= bestD || !ClientSession.InMainWater(grid, link.X + dx, link.Z + dz)) continue;
                best = (link.X + dx, link.Z + dz);
                bestD = d;
            }
        return best;
    }

    private static IEnumerable<int> OffshoreScenes(ServerContext context)
        => SceneLinks.Load(context.Settings).Links.Select(link => link.Scene).Distinct()
            .Where(scene => context.Data.Scenes.IsSea(scene) && !SeaWorld.IsOceanScene(scene) && scene / 100000 != 19).Order();

    [ClientInstallFact]
    public void Every_offshore_exit_can_be_sailed_into_on_the_main_water()
    {
        var failures = new List<string>();
        int exits = 0;
        foreach (int scene in OffshoreScenes(Context))
        {
            if (SceneNavigation.ForMovement(Context.Settings.ResourcePath, scene, atSea: true) is not { IsWaterLevel: true }) continue;
            foreach (SceneLink link in SceneLinks.Load(Context.Settings).InScene(scene).Where(link => !link.Sail && link.Radius > 0f && link.TargetScene > 0))
            {
                exits++;
                if (WaterInside(link) is null) failures.Add($"{scene} '{link.Name}' ({link.Id}) at ({link.X}, {link.Z}) r {link.Radius}: no main water inside its reach");
            }
        }
        _output.WriteLine($"{exits} offshore exits checked");
        foreach (string failure in failures) _output.WriteLine(failure);
        Assert.True(exits > 40, "too few offshore exits found");
        Assert.Empty(failures);
    }

    [ClientInstallFact]
    public async Task Athens_offshore_asks_go_to_the_dock_or_the_open_sea_and_takes_the_choice()
    {
        SceneLink ashore = SceneLinks.Load(Context.Settings).InScene(AthensOffshore).First(link => !link.Sail && link.TargetScene == AthensPort);
        SceneLink open = SceneLinks.Load(Context.Settings).InScene(AthensOffshore).First(link => !link.Sail && link.TargetScene == HighSeas);
        (float X, float Z) inAshore = WaterInside(ashore) ?? throw new Xunit.Sdk.XunitException("no water in Go ashore");
        (float X, float Z) inOpen = WaterInside(open) ?? throw new Xunit.Sdk.XunitException("no water in To the high seas");
        _output.WriteLine($"Go ashore water ({inAshore.X:F1}, {inAshore.Z:F1}); high seas water ({inOpen.X:F1}, {inOpen.Z:F1})");

        using GameClient client = await JoinAsync("itseatrans");
        await ShipToAsync(client, AthensOffshore);
        // the exits carry the gate marker on the water
        Assert.True(await client.PumpUntilAsync(() => client.World.Entities.ContainsKey(ashore.Id) && client.World.Entities.ContainsKey(open.Id), Wait),
            "the offshore exits are not marked in the scene");
        Assert.Equal(ObjectKind.Door, client.World.Entities[ashore.Id].Kind);

        // open water between the two exits: no window
        await TeleportAsync(client, 310f, 320f);
        await Pump(client, 1500);
        Assert.Equal(0, Count(client, "ShowShortWay"));
        // GoPort out here is refused
        client.Command("GoPort");
        await Pump(client, 800);
        Assert.Equal(AthensOffshore, client.World.SceneId);

        // sailing into "Go ashore" asks, and the ship stays offshore until the player chooses
        client.MoveTo(inAshore.X, inAshore.Z);
        Assert.True(await client.PumpUntilAsync(() => Count(client, "ShowShortWay") > 0, TimeSpan.FromSeconds(60)), "no ShowShortWay at the harbour mouth");
        await Pump(client, 2500);
        Assert.Equal(AthensOffshore, client.World.SceneId);
        client.Command("GoPort");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == AthensPort && client.World.Self.MoveCount > 0, Wait), "Go to the Dock did not land at Athens Port");

        // back out to sea; the high-seas exit asks too, "Go to the Open Sea" leaves for the world map
        await ShipToAsync(client, AthensOffshore);
        int shown = Count(client, "ShowShortWay");
        await TeleportAsync(client, 310f, 320f);
        await Pump(client, 1300);
        client.MoveTo(inOpen.X, inOpen.Z);
        Assert.True(await client.PumpUntilAsync(() => Count(client, "ShowShortWay") > shown, TimeSpan.FromSeconds(90)), "no ShowShortWay at the open-sea exit");
        await Pump(client, 2500);
        Assert.Equal(AthensOffshore, client.World.SceneId);
        client.Command("LeaveGroup");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == HighSeas && client.World.Self.MoveCount > 0, Wait), "Go to the Open Sea did not reach the high seas");

        // the world map's Athens mark brings the ship back into Athens Offshore
        SceneLink mark = SceneLinks.Load(Context.Settings).InScene(HighSeas).First(link => link.TargetScene == AthensOffshore);
        await Pump(client, 1300);
        client.MoveTo(mark.X, mark.Z);
        bool back = await client.PumpUntilAsync(() => client.World.SceneId == AthensOffshore && client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(60));
        if (!back)
            lock (Context.World.Sync)
            {
                ClientSession s = Context.World.Sessions.First(x => x.Name == "Itseatrans");
                (float px, float pz) = s.Mover!.Now();
                _output.WriteLine($"scene {s.Scene} at ({px:F1}, {pz:F1}), mark ({mark.X}, {mark.Z}) r {mark.Radius}, distance {mark.DistanceTo(px, pz):F1}, reach {ClientSession.SeaExitReach(Context, mark):F1}");
            }
        Assert.True(back, "the Athens mark on the high seas did not lead into Athens Offshore");
    }

    [ClientInstallFact]
    public async Task Leaving_the_exit_closes_the_window_and_a_click_on_the_gate_still_goes_ashore()
    {
        SceneLink ashore = SceneLinks.Load(Context.Settings).InScene(AthensOffshore).First(link => !link.Sail && link.TargetScene == AthensPort);
        (float X, float Z) inAshore = WaterInside(ashore) ?? throw new Xunit.Sdk.XunitException("no water in Go ashore");
        using GameClient client = await JoinAsync("itseatrans2");
        await ShipToAsync(client, AthensOffshore);
        await TeleportAsync(client, 310f, 320f);
        await Pump(client, 1300);
        // without "hold": a ship put down inside the exit is in it at once
        client.Say(FormattableString.Invariant($"/tp {inAshore.X} {inAshore.Z}"));
        Assert.True(await client.PumpUntilAsync(() => Count(client, "ShowShortWay") > 0, TimeSpan.FromSeconds(5)), "no ShowShortWay inside Go ashore");
        await TeleportAsync(client, 310f, 320f);
        Assert.True(await client.PumpUntilAsync(() => Count(client, "HideShortWay") > 0, TimeSpan.FromSeconds(5)), "no HideShortWay after leaving the exit");
        // a click on the gate marker sails there and takes the exit (the deliberate way, as on land)
        client.Interact(ashore.Id);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == AthensPort && client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(90)),
            "a click on the Go ashore gate did not land at Athens Port");
    }
}
