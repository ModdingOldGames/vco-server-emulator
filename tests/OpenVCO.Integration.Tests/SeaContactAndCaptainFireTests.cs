using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Soldier96 playtest 2026-12-18, sea lane: SEA-05 (a world-map ship engaged from too far away) and SEA-06 (in the Sea Battle
/// Arena a click on the enemy captain's ship did not keep firing at it, and the auto fire never fired on captains).
/// </summary>
[Collection("server")]
public sealed class SeaContactAndCaptainFireTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _log = new();

    public SeaContactAndCaptainFireTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret", ClientVersion = ProtocolVersion.V070 });
        var log = new List<string>();
        client.SystemMessageReceived += message => { lock (log) log.Add(message.Text); };
        _log[client] = log;
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private ClientSession Session(GameClient client)
    {
        string name = Name(client.Options.Account);
        for (int tries = 0; ; tries++)
        {
            ClientSession? session = OnServer(() => World.Sessions.FirstOrDefault(s => s.Name == name && s.InWorld));
            if (session != null) return session;
            if (tries > 40) throw new InvalidOperationException($"no session for {name}");
            Thread.Sleep(50);
        }
    }

    private T OnServer<T>(Func<T> action)
    {
        lock (World.Sync) return action();
    }

    private bool Heard(GameClient client, string fragment)
    {
        lock (_log[client]) return _log[client].Any(text => text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task ShipAsync(GameClient client, int scene)
    {
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 500);
    }

    /// <summary>SEA-05: a world-map hunter that sights a captain turns toward him but the battle starts only when the ships
    /// meet (OceanContactRadius), not at the sighting distance.</summary>
    [ClientInstallFact]
    public async Task A_world_map_hunter_sails_up_to_the_captain_before_the_battle_starts()
    {
        using GameClient client = await JoinAsync("seacontact");
        ClientSession session = Session(client);
        client.Say("/exp SKILL_HAND 6000000");
        await Pump(client, 600);
        await ShipAsync(client, 1000001);
        SeaWorld sea = SeaWorld.Of(Context);
        Assert.True(sea.Combat.OceanContactRadius < sea.Combat.OceanAggroRadius * 0.5f, "contact is not much closer than the sighting");
        SeaNpcState ring = OnServer(() =>
        {
            sea.EnsureWorldSpawns(1000001);
            return sea.PlaceWorldShip("crete-rings", 0);
        });
        try
        {
            float gap = sea.Combat.OceanAggroRadius - 1.5f;
            client.Say(FormattableString.Invariant($"/tp {ring.HomeX + gap} {ring.HomeZ}"));
            Assert.True(await client.PumpUntilAsync(() => Heard(client, "runs out her guns"), Wait), "the hunter did not sight the captain");
            float sighted = OnServer(() => { (float x, float z) = session.Mover!.Now(); return MathF.Sqrt((x - ring.X) * (x - ring.X) + (z - ring.Z) * (z - ring.Z)); });
            _output.WriteLine($"sighted at {sighted:F1}");
            Assert.Equal(1000001, client.World.SceneId);
            Assert.False(ring.Engaged, $"the battle started at {sighted:F1} world-map units");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == sea.OpenSeaHost, TimeSpan.FromSeconds(40)),
                $"the hunter never reached the captain (scene {client.World.SceneId})");
            // the captain fought is the placed one or the world spawn's own ship of the same point (EnsureWorldSpawns puts one
            // there too, at the same place): whichever sights the hunter first engages him
            Assert.True(OnServer(() => ring.Engaged || sea.EncounterShipsOf(session).Any(s => s.Definition.OriginId != 0 && s.Definition.Name == ring.Definition.Name)),
                OnServer(() => $"not engaged with the ring captain (at {ring.X:F1}, {ring.Z:F1}, dead {ring.Dead}); pending encounter {sea.PendingFor(session) != null}, encounter ships {string.Join(", ", sea.EncounterShipsOf(session).Select(s => s.Definition.Name))}"));
        }
        finally
        {
            OnServer(() => { sea.Despawn(ring.Definition.Id); return 0; });
        }
    }

    /// <summary>SEA-06: a click on an enemy captain's ship keeps firing at it (as on an NPC ship) and turns the ship to bring
    /// a battery to bear: more than one broadside reaches him without further clicks.</summary>
    [ClientInstallFact]
    public async Task Clicking_an_enemy_captain_at_sea_keeps_firing_at_him()
    {
        using GameClient hunter = await JoinAsync("capfirea");
        using GameClient prey = await JoinAsync("capfireb");
        foreach (GameClient client in new[] { hunter, prey })
        {
            client.Say("/exp SKILL_HAND 6000000");
            await Pump(client, 600);
        }
        hunter.Say("/pk on");
        Assert.True(await hunter.PumpUntilAsync(() => hunter.World.Self.Int("PKEnable") == 1, Wait), "PK switch not set");
        const int offshore = 1505003;
        await ShipAsync(prey, offshore);
        await ShipAsync(hunter, offshore);
        ClientSession hunterSession = Session(hunter);
        ClientSession preySession = Session(prey);
        // the prey dead ahead: not abeam, so a single broadside on the click could not bear
        (float hx, float hz, int heading) = OnServer(() => { (float x, float z) = hunterSession.Mover!.Now(); return (x, z, hunterSession.Mover.HeadingNow()); });
        double radians = heading * Math.PI / 180.0;
        prey.Say(FormattableString.Invariant($"/tp {hx + (float)Math.Sin(radians) * 60f} {hz + (float)Math.Cos(radians) * 60f}"));
        await Pump(prey, 800);
        Entity? target = null;
        Assert.True(await hunter.PumpUntilAsync(() => (target = hunter.World.Entities.Values.FirstOrDefault(p => p.Name == "Capfireb")) != null, Wait), "prey not seen");
        var hulls = new List<int> { OnServer(() => preySession.ShipHull) };
        hunter.Interact(target!.Id);
        await Pump(hunter, 300);
        Assert.Same(preySession, OnServer(() => hunterSession.SeaAutoFirePlayer));
        await hunter.PumpUntilAsync(() =>
        {
            int hull = OnServer(() => preySession.ShipHull);
            if (hull < hulls[^1]) hulls.Add(hull);
            return hulls.Count >= 3;
        }, TimeSpan.FromSeconds(40));
        _output.WriteLine("prey hull: " + string.Join(" > ", hulls));
        lock (_log[hunter]) _output.WriteLine("hunter heard: " + string.Join(" | ", _log[hunter].TakeLast(12)));
        Assert.True(hulls.Count >= 3, $"only {hulls.Count - 1} broadside(s) reached the enemy captain");
    }
}
