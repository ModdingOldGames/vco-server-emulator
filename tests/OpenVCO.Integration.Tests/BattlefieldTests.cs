using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Hosting;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Sea Battlefields as instanced sea areas (SeaWorld.Battlefields, docs/sea-combat.md 4c): the ten battlefields' data,
/// entering through a world-map entrance into a shared copy of the host scene, pirates thickest at the centre that come back
/// after sinking, copies kept apart, team mates drawn into their team's copy, and the Leave button (CanLeaveGroup /
/// LeaveGroup) with its no-attack wait.
/// </summary>
[Collection("server")]
public sealed class BattlefieldTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;
    private readonly Dictionary<GameClient, List<string>> _log = new();

    public BattlefieldTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private ServerContext Context => _fixture.Server!.Context;

    private World World => Context.World;

    private SeaWorld Sea => SeaWorld.Of(Context);

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        var log = new List<string>();
        client.SystemMessageReceived += message => { lock (log) log.Add(message.Text); };
        client.ScriptReceived += message =>
        {
            if (message.Text.StartsWith("SeaEvent ", StringComparison.Ordinal) || message.Text.StartsWith("CanLeaveGroup", StringComparison.Ordinal))
                lock (log) log.Add(message.Text);
        };
        _log[client] = log;
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        Assert.True(await client.PumpUntilAsync(() => FindSession(client) != null, Wait), "no server session");
        return client;
    }

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private ClientSession? FindSession(GameClient client)
    {
        lock (World.Sync) return World.Sessions.LastOrDefault(s => s.InWorld && s.Name == Name(client.Options.Account));
    }

    private ClientSession Session(GameClient client) => FindSession(client) ?? throw new InvalidOperationException("no session for " + client.Options.Account);

    private T OnServer<T>(Func<T> action)
    {
        lock (World.Sync) return action();
    }

    private bool Heard(GameClient client, string fragment)
    {
        lock (_log[client]) return _log[client].Any(text => text.Contains(fragment, StringComparison.Ordinal));
    }

    private string? Last(GameClient client, string prefix)
    {
        lock (_log[client]) return _log[client].LastOrDefault(text => text.StartsWith(prefix, StringComparison.Ordinal));
    }

    private static async Task Pump(GameClient client, int ms = 400) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));

    private static async Task ShipAsync(GameClient client, int scene)
    {
        client.Say("/ship " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await Pump(client, 500);
    }

    /// <summary>Sails (teleports) onto an entrance of a battlefield and waits for the battlefield's host scene.</summary>
    private async Task EnterAsync(GameClient client, SeaBattlefield battlefield, int entrance)
    {
        if (client.World.SceneId != battlefield.Map) await ShipAsync(client, battlefield.Map);
        (float ax, float az) = OnServer(() => Sea.EntranceAt(battlefield, entrance));
        bool Mark(Entity e) => e.Model == Sea.BattlefieldRules.MarkerModel && e.Name == battlefield.MarkName && Math.Abs(e.X - ax) < 0.1f && Math.Abs(e.Z - az) < 0.1f;
        // the marks come with the sea objects, after the server has set the ocean up (afloat checks, world spawns, drifters):
        // on the first entry of a fresh server that took longer than the half second ShipAsync waits ("no matching element")
        Assert.True(await client.PumpUntilAsync(() => client.World.Entities.Values.Any(Mark), Wait), $"no anchor mark of {battlefield.Name} entrance {entrance + 1}");
        int marker = client.World.Entities.Values.Single(Mark).Id;
        client.Say(FormattableString.Invariant($"/tp {ax} {az}"));
        await Pump(client, 1500);
        Assert.Equal(battlefield.Map, client.World.SceneId);
        client.Interact(marker);
        int host = Sea.HostOf(battlefield);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == host && client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(15)),
            $"{battlefield.Name} entrance {entrance + 1} did not take the ship in (scene {client.World.SceneId})");
        await Pump(client, 600);
    }

    [Fact]
    public void Ten_battlefields_with_entrances_ranks_flagships_and_replaced_map_ships()
    {
        SeaCombatData combat = SeaContent.Load(Context.Settings);
        Assert.Equal(10, combat.Battlefields.Count);
        var mapNames = new[] { "IDName00006060", "IDName00006069", "IDName00006100", "IDName00006102", "IDName00006103", "IDName00006104",
            "IDName00006106", "IDName00006108", "IDName00006109", "IDName00006110" };
        Assert.Equal(mapNames.OrderBy(k => k), combat.Battlefields.Select(b => b.NameKey).OrderBy(k => k));
        foreach (SeaBattlefield battlefield in combat.Battlefields)
        {
            _output.WriteLine($"{battlefield.Name}: {battlefield.Entrances.Count} entrances, ranks {string.Join("/", battlefield.Entrances.Select(e => e.Rank))}, flagship {battlefield.Flagship?.Name} r{battlefield.Flagship?.Rank}");
            Assert.InRange(battlefield.Entrances.Count, 3, 4);
            Assert.True(battlefield.Map is 1000001 or 1000003);
            Assert.All(battlefield.Entrances, e => Assert.InRange(e.Rank, 1, 10));
            // every entrance lies near the 0.70 map2 name mark (the guide's Ryukyu points are 50 units east of it)
            Assert.All(battlefield.Entrances, e => Assert.True(MathF.Sqrt((e.X - battlefield.MarkX) * (e.X - battlefield.MarkX) + (e.Z - battlefield.MarkZ) * (e.Z - battlefield.MarkZ)) < 60f,
                $"{battlefield.Name} entrance ({e.X}, {e.Z}) far from its mark"));
            Assert.NotNull(battlefield.Flagship);
            Assert.EndsWith("Pirate Flagship", battlefield.Flagship!.Name);
            Assert.All(battlefield.Replaces, key => Assert.Contains(combat.WorldSpawns, s => s.Key == key));
            Assert.StartsWith("Here is a beachhead of [" + battlefield.Pirates + "]", string.Format(combat.BattlefieldRules.EntryText, battlefield.Pirates));
        }
        // 10 s: the 0.70 grey tooltip and BBO's LeaveState (enabled 10.1-10.5 s after entry, docs/research/bbo-deep/sea.md)
        Assert.Equal(10, combat.BattlefieldRules.LeaveQuietSeconds);
    }

    [Fact]
    public void Bots_know_the_battlefields_as_hunting_grounds_behind_a_world_map_anchor()
    {
        var atlas = OpenVCO.Bots.Knowledge.WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"));
        var grounds = atlas.SeaGrounds.Where(g => g.EntranceMap != 0).ToList();
        Assert.Equal(Sea.Combat.Battlefields.Sum(b => b.Entrances.Count), grounds.Count);
        var crete = grounds.First(g => g.Key == "crete#0");
        Assert.Equal((1000001, -249f, -220f, 1900001), (crete.EntranceMap, crete.EntranceX, crete.EntranceZ, crete.Scene));
        Assert.Equal(3, crete.MinLevel);   // rank 1 (Peg Leg, level 8) less the bots' five-level margin
        Assert.True(atlas.IsBattlefieldScene(1900001));
        Assert.False(atlas.IsBattlefieldScene(1000001));
    }

    [ClientInstallFact]
    public void Every_entrance_lies_on_water_of_its_world_map()
    {
        foreach (SeaBattlefield battlefield in Sea.Combat.Battlefields)
        {
            NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, battlefield.Map, atSea: true);
            Assert.NotNull(grid);
            foreach (BattlefieldEntrance e in battlefield.Entrances)
            {
                // the guide's points are rounded: the entrance is the open water nearest to it (SeaWorld.EntranceAt)
                (float x, float z) = OnServer(() => Sea.EntranceAt(battlefield, battlefield.Entrances.IndexOf(e)));
                float moved = MathF.Sqrt((x - e.X) * (x - e.X) + (z - e.Z) * (z - e.Z));
                bool water = grid!.IsWalkable(x, z);
                _output.WriteLine($"{battlefield.Name} ({e.X}, {e.Z}) rank {e.Rank}: {(grid.IsWalkable(e.X, e.Z) ? "water" : "land")} -> ({x:F1}, {z:F1}) moved {moved:F1}");
                Assert.True(water, $"{battlefield.Name} entrance ({x}, {z}) is not on water");
                Assert.True(moved < 15f, $"{battlefield.Name} entrance ({e.X}, {e.Z}) is {moved:F0} units from open water");
            }
        }
    }

    [ClientInstallFact]
    public async Task Entering_Crete_puts_the_ship_in_a_shared_copy_with_pirates_and_the_leave_button()
    {
        SeaBattlefield crete = Sea.Battlefield("crete")!;
        using GameClient client = await JoinAsync("bfcrete");
        await ShipAsync(client, 1000001);
        // the anchor marks of the world map's 27 entrances (seven battlefields on 1000001) are sent as door objects with the marker
        // model (ids 939000+; the port rings use the same model)
        Assert.True(await client.PumpUntilAsync(() => client.World.Entities.Values.Count(e => e.Model == 4000256 && e.Id is >= 939000 and < 940000) == 27, Wait),
            $"anchor marks: {client.World.Entities.Values.Count(e => e.Model == 4000256 && e.Id is >= 939000 and < 940000)}");
        // named as the 0.70 battlefield (IDName00006069), not BBO's later "Cretan Pirates Instance" (BATTLEFIELD-01)
        Assert.Equal(4, client.World.Entities.Values.Count(e => e.Model == 4000256 && e.Name == "Crete Battlefield"));
        Assert.Contains(client.World.Entities.Values, e => e.Model == 4000256 && e.Name == "Corsica Battlefield");
        // the ring ships and the flagship are no longer spawned on the world map (other tests place one by hand: PlaceWorldShip)
        Assert.All(Sea.Combat.WorldSpawns.Where(s => s.Key.StartsWith("crete-", StringComparison.Ordinal)), s => Assert.True(Sea.ReplacedByBattlefield(s), s.Key));

        await EnterAsync(client, crete, 0);
        ClientSession session = Session(client);
        BattlefieldCopy copy = OnServer(() => Sea.BattlefieldOf(session))!;
        Assert.NotNull(copy);
        Assert.Equal(copy.Copy.Id, OnServer(() => session.Copy));
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "Here is a beachhead of [Crete Pirates]. Be careful of battleship ambushes."), Wait), "no entry line");
        // the minimap ribbon names the battlefield (0.70 name key IDName00006069 "Crete Battlefield"), not the host scene
        Assert.Equal("IDName00006069", client.World.SceneProperties.TryGetValue("Name", out object? sceneName) ? sceneName?.ToString() : null);
        Assert.True(await client.PumpUntilAsync(() => Last(client, "CanLeaveGroup") == "CanLeaveGroup 1", Wait), $"leave button: {Last(client, "CanLeaveGroup")}");

        List<SeaNpcState> ships = OnServer(() => Sea.InScene(copy.Scene, copy.Copy.Id).ToList());
        _output.WriteLine($"copy {copy.Copy.Id} centre ({copy.X:F0}, {copy.Z:F0}): {string.Join(", ", ships.Select(s => $"{s.Definition.Name} ({s.X:F0}, {s.Z:F0})"))}");
        Assert.Equal(8, ships.Count);
        Assert.All(ships, s => Assert.StartsWith("Crete Peg Leg Armed Ship", s.Definition.Name));
        // thickest at the centre: the inner band (to 35 % of the radius) holds as many ships as the middle band on a ninth of the area
        float radius = Sea.BattlefieldRules.Radius;
        int inner = ships.Count(s => MathF.Sqrt((s.HomeX - copy.X) * (s.HomeX - copy.X) + (s.HomeZ - copy.Z) * (s.HomeZ - copy.Z)) <= radius * 0.36f);
        Assert.True(inner >= 3, $"{inner} ships near the centre");
        // all on water of the host scene
        NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, copy.Scene, atSea: true);
        if (grid != null) Assert.All(ships, s => Assert.True(grid.IsWalkable(s.HomeX, s.HomeZ), $"{s.Definition.Name} on land at ({s.HomeX:F0}, {s.HomeZ:F0})"));
        // the client sees the copy's ships
        Assert.True(await client.PumpUntilAsync(() => ships.All(s => client.World.Entities.ContainsKey(s.Definition.Id)), Wait), "the pirates are not shown");
        // the same scene outside the copy has none of them
        Assert.DoesNotContain(OnServer(() => Sea.InScene(copy.Scene, 0).ToList()), s => ships.Any(b => b.Definition.Id == s.Definition.Id));

        // endless: a sunk pirate comes back
        SeaNpcState prey = ships[0];
        OnServer(() => { prey.Definition.RespawnSeconds = 1; prey.Definition.RespawnMaxSeconds = 0; session.DamageSeaNpc(prey, prey.Hull + 1); return 0; });
        Assert.True(prey.Dead);
        Assert.True(await client.PumpUntilAsync(() => !prey.Dead && !prey.Gone, TimeSpan.FromSeconds(45)), "the pirate did not come back");

        // Leave: refused right after an attack, allowed once quiet; back on the world map at the entrance, not taken in again
        OnServer(() => { session.MarkAttacked(); return 0; });
        client.Command("LeaveGroup");
        Assert.True(await client.PumpUntilAsync(() => Heard(client, "You can leave once nobody has attacked you for 10 seconds"), Wait), "no refusal");
        Assert.Equal(copy.Scene, client.World.SceneId);
        Assert.True(await client.PumpUntilAsync(() => Last(client, "CanLeaveGroup") == "CanLeaveGroup -1", Wait), $"leave button not greyed: {Last(client, "CanLeaveGroup")}");
        OnServer(() => { session.ResetSceneState(); return 0; });
        client.Command("LeaveGroup");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1000001 && client.World.Self.MoveCount > 0, Wait), "Leave did not return to the world map");
        await Pump(client, 1500);
        Assert.Equal(1000001, client.World.SceneId);
        (float x, float z) = OnServer(() => session.Mover!.Now());
        (float ex, float ez) = OnServer(() => Sea.EntranceAt(crete, 0));
        Assert.True(MathF.Abs(x - ex) < 4f && MathF.Abs(z - ez) < 4f, $"left at ({x:F1}, {z:F1}), entrance ({ex:F1}, {ez:F1})");
        Assert.Equal(0, OnServer(() => session.Copy));
        Assert.Equal("CanLeaveGroup 0", Last(client, "CanLeaveGroup"));
    }

    [ClientInstallFact]
    public async Task Each_entrance_has_its_own_copy_and_a_team_mate_follows_his_team()
    {
        SeaBattlefield corsica = Sea.Battlefield("corsica")!;
        using GameClient first = await JoinAsync("bfcorsa");
        using GameClient second = await JoinAsync("bfcorsb");
        using GameClient mate = await JoinAsync("bfcorsc");
        await EnterAsync(first, corsica, 0);
        await EnterAsync(second, corsica, 1);
        ClientSession a = Session(first), b = Session(second), c = Session(mate);
        BattlefieldCopy copyA = OnServer(() => Sea.BattlefieldOf(a))!, copyB = OnServer(() => Sea.BattlefieldOf(b))!;
        Assert.NotEqual(copyA.Copy.Id, copyB.Copy.Id);
        Assert.Equal(1, copyA.Rank);
        Assert.Equal(2, copyB.Rank);
        Assert.Contains(OnServer(() => Sea.InScene(copyB.Scene, copyB.Copy.Id).ToList()), s => s.Definition.Name.StartsWith("Corsica Iron Hand", StringComparison.Ordinal));
        // the two captains do not see each other or each other's pirates
        await Pump(second, 800);
        Assert.False(second.World.Entities.ContainsKey(a.ObjectId), "a captain of another copy is visible");
        Assert.DoesNotContain(OnServer(() => Sea.InScene(copyA.Scene, copyA.Copy.Id).Select(s => s.Definition.Id).ToList()), id => second.World.Entities.ContainsKey(id));

        // a team mate entering by another entrance joins the copy his team is in
        OnServer(() => { TeamDirectory.Invite(a, c.Name); TeamDirectory.Answer(c, true); return 0; });
        Assert.True(OnServer(() => c.Team != null && c.Team == a.Team), "no team");
        await EnterAsync(mate, corsica, 2);
        Assert.Equal(copyA.Copy.Id, OnServer(() => c.Copy));
        Assert.True(await mate.PumpUntilAsync(() => mate.World.Entities.ContainsKey(a.ObjectId), Wait), "the team mate does not see his leader");
    }

    /// <summary>SEA-07: a player who stops on an anchor without clicking it stays on the world map and is told once what to do.</summary>
    [ClientInstallFact]
    public async Task A_ship_lying_on_an_anchor_is_told_once_to_click_it()
    {
        const string hint = "Click the blue anchor to sail into the Crete Battlefield.";
        SeaBattlefield crete = Sea.Battlefield("crete")!;
        using GameClient client = await JoinAsync("bfhint");
        await ShipAsync(client, 1000001);
        (float x, float z) = OnServer(() => Sea.EntranceAt(crete, 0));
        client.Say(FormattableString.Invariant($"/tp {x} {z}"));
        Assert.True(await client.PumpUntilAsync(() => Heard(client, hint), TimeSpan.FromSeconds(20)), "no hint at the anchor");
        await Pump(client, 8000);
        Assert.Equal(1000001, client.World.SceneId);
        lock (_log[client]) Assert.Single(_log[client], line => line.Contains(hint, StringComparison.Ordinal));
    }

    [ClientInstallFact]
    public async Task Sailing_past_an_entrance_does_not_pull_the_ship_in()
    {
        SeaBattlefield crete = Sea.Battlefield("crete")!;
        using GameClient client = await JoinAsync("bfpast");
        await ShipAsync(client, 1000001);
        (float atX, float atZ) = OnServer(() => Sea.EntranceAt(crete, 1));
        var at = new { X = atX, Z = atZ };
        // start south of the entrance and set a course straight through it to a point well north of it
        client.Say(FormattableString.Invariant($"/tp {at.X} {at.Z - 15f}"));
        await Pump(client, 600);
        ClientSession session = Session(client);
        Assert.False(OnServer(() => session.BoundInto(at.X, at.Z, Sea.BattlefieldRules.EntranceRadius) && MathF.Abs(session.Mover!.Now().Z - at.Z) < 3f));
        // at her rated pace: a level-6 wind across the northward course (SeaWind); against a level-5 wind she takes half as
        // long again and the wait below would run out
        OnServer(() => { SeaWind.Of(_fixture.Server!.Context).Set(1000001, 6, 90f); session.MoveTo(at.X, at.Z + 15f); return 0; });
        Assert.True(await client.PumpUntilAsync(() => OnServer(() => session.Mover!.Now().Z > at.Z + 10f), TimeSpan.FromSeconds(30)), "the ship did not sail past");
        await Pump(client, 600);
        Assert.Equal(1000001, client.World.SceneId);
    }
}
