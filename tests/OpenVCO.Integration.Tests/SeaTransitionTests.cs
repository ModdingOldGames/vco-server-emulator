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

    /// <summary>Auto path and the bots read the link file themselves (WorldAtlas): every exit and arrival must lie where the
    /// server has it. The Semarang suburb and Mogadishu port still had their map marks there, 90 and 290 m off the ground.</summary>
    [Client070InstallFact]
    public void Auto_path_knows_every_exit_where_the_server_has_it()
    {
        var atlas = OpenVCO.Bots.Knowledge.WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"))
            .Links.Where(l => l.Id > 0).ToDictionary(l => l.Id);
        var apart = SceneLinks.Load(Context.Settings).Links.Where(l => l.TargetScene > 0 && atlas.TryGetValue(l.Id, out var a)
            && (MathF.Abs(a.X - l.X) + MathF.Abs(a.Z - l.Z) > 1 || MathF.Abs(a.TargetX - l.TargetX) + MathF.Abs(a.TargetZ - l.TargetZ) > 1))
            .Select(l => $"{l.Id} {l.Scene} -> {l.TargetScene}").ToList();
        Assert.True(apart.Count == 0, string.Join(" / ", apart));
    }

    [Client070InstallFact]
    public void Escape_routes_from_every_scene()
    {
        var links = SceneLinks.Load(Context.Settings);
        var scenes = GeneratedContent.SceneSummaries(Context.Settings);
        var data = Context.Data;
        Assert.NotEmpty(scenes);
        var errors = new List<string>();
        var paths = new Dictionary<int, List<int>>();
        var instances = InstanceDirectory.Of(Context).Data;
        // The boarding deck is entered from a ship and left when the fight ends (BoardingDirectory): no door leads in or out.
        int deck = new BoardingRules().DeckScene;
        Assert.DoesNotContain(links.Links, l => l.Scene == deck || l.TargetScene == deck);
        // Check the merged links against the actual 0.70 walk patches, including every
        // incoming landing. A sail-only link needs an accessible, permanent Docker.
        foreach (var scene in scenes.Values)
        {
            int id = scene.Id;
            paths[id] = [];
            if (id is 1000001 or 1000003) continue;
            var grid = data.Scenes.IsSea(id) ? null : SceneNavigation.ForMovement(Context.Settings.ResourcePath, id, false);
            var arrivals = links.Links.Where(l => l.TargetScene == id).Select(l => (l.TargetX, l.TargetZ)).Distinct().ToList();
            var spawn = data.Scenes.SpawnPoint(id);
            arrivals.Add((spawn.X, spawn.Z));
            bool Accessible(float x, float z, float reach)
            {
                if (grid == null) return true;
                var end = grid.NearestWalkable(x, z, 16);
                if (end is not { } goal) return false;
                float dx = goal.X - x, dz = goal.Z - z;
                if (dx * dx + dz * dz > reach * reach) return false;
                return arrivals.All(at => grid.NearestWalkable(at.TargetX, at.TargetZ, 40) is { } start &&
                    grid.FindPath(start.X, start.Z, x, z) != null);
            }
            // No fee, consumable or progression through a locked floor can be required to leave.
            foreach (var l in links.InScene(id))
            {
                if (!data.Scenes.Exists(l.TargetScene) || l.Fee > 0 || l.RequiredItem.Length > 0) continue;
                if (instances.Of(l.TargetScene) is { } target && target.Floors.IndexOf(l.TargetScene) >= target.Floors.IndexOf(id)) continue;
                if (l.Sail)
                {
                    if (!data.Npcs.Values.Any(n => n.Scene == id && n.Name == "Docker" && n.Event.Length == 0 &&
                        n.Options.Any(o => o.Action == DialogueAction.Sail) && Accessible(n.X, n.Z, 2))) continue;
                }
                else if ((!l.HasObject && l.Radius <= 0) || !Accessible(l.X, l.Z, links.UseRange)) continue;
                paths[id].Add(l.TargetScene);
            }
        }
        // Only the two navigable world maps count as destinations. Practice seas,
        // disconnected loops and a walk back into the same dungeon do not.
        var safe = new HashSet<int> { 1000001, 1000003 };
        while (true)
        {
            int count = safe.Count;
            foreach (var pair in paths)
                if (pair.Value.Any(safe.Contains)) safe.Add(pair.Key);
            if (count == safe.Count) break;
        }
        // The six maps nobody may enter (SceneLinks.Closed, 2027-01-01) have no way out because they have no way in; exactly these six.
        int[] closed = [1001000, 1016008, 1016013, 1018009, 1032020, 1058022];
        Assert.Equal(closed, SceneLinks.Closed.Keys.Order());
        Assert.DoesNotContain(closed, safe.Contains);
        Assert.DoesNotContain(links.Links, l => closed.Contains(l.Scene) || closed.Contains(l.TargetScene));
        foreach (var id in scenes.Keys.Except(safe).Where(id => id != deck && !closed.Contains(id))) errors.Add($"{id} {scenes[id].Name} -> {string.Join(",",paths[id])}");
        Assert.True(errors.Count == 0, string.Join(" / ", errors));
    }

    [Client070InstallFact]
    public void Crete_pirates_are_reachable_from_the_beach_without_digging_for_treasure()
    {
        const int inland = 1505999;
        var beach = SceneLinks.Load(Context.Settings).InScene(1505002).Single(l => l.TargetScene == inland);
        var grid = SceneNavigation.ForLand(Context.Settings.ResourcePath, inland)!;
        var active = Context.Data.Monsters.Values.Where(m => m.Scene == inland && m.SummonedBy.Length == 0
            && m.Name.StartsWith("Pirate", StringComparison.Ordinal)).ToList();
        Assert.Contains(active, m => m.X > 0 && m.Z > 0);
        Assert.Contains(active, m => m.X > 0 && m.Z < 0);
        Assert.Contains(active, m => m.Name == "Pirate King");
        Assert.All(active, m => Assert.NotNull(grid.FindPath(beach.TargetX, beach.TargetZ, m.X, m.Z)));
    }

    [Client070InstallFact]
    public async Task Mayan_retreat_does_not_require_a_boss_kill_but_returning_forward_does()
    {
        using var client = await JoinAsync("itmayaback");
        client.Say("/go 1602103");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1602103 && client.World.Self.MoveCount > 0, Wait));
        lock (Context.World.Sync)
        {
            var captain = Context.World.FindPlayer("Itmayaback")!;
            var instances = InstanceDirectory.Of(Context);
            Assert.True(instances.Admit(captain, 1602102));
            int copy = captain.Copy;
            captain.Travel(1602102);
            Assert.Equal(copy, captain.Copy);
            Assert.False(instances.Admit(captain, 1602103));
        }
    }

    [Client070InstallFact]
    public async Task Escape_Crete_by_both_Docker_routes()
    {
        using var client = await JoinAsync("itcretedock");
        var docker = Context.Data.Npcs.Values.Single(n => n.Scene == 1505002 && n.Name == "Docker");
        Assert.Contains(docker.Options, o => o.Action == DialogueAction.Quests);
        Assert.Contains("IDName00004590", docker.Shop![ViewId.Provision]);
        foreach (var (choice, scene) in new[] { (DialogueAction.SailOffshore, 1505003), (DialogueAction.SailHighSea, HighSeas) })
        {
            client.Say("/go 1505002");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1505002 && client.World.Entities.ContainsKey(docker.Id), Wait));
            if (choice == DialogueAction.SailOffshore)
            {
                lock (Context.World.Sync)
                {
                    var captain = Context.World.FindPlayer("Itcretedock")!;
                    captain.EnsureShipState();
                    captain.SetShipHull(SeaWorld.Of(Context).Data.Rules.SunkDurability);
                }
                client.Interact(docker.Id);
                Assert.True(await client.PumpUntilAsync(() => client.World.Dialogue?.Entries.Any(line => line.Number == ShipyardOption.Repair) == true, Wait));
                client.ChooseOption(docker.Id, ShipyardOption.Repair);
                client.RepairShip();
            }
            client.Interact(docker.Id);
            Assert.True(await client.PumpUntilAsync(() => client.World.Dialogue?.Entries.Any(line => line.Number == (int)DialogueAction.Sail) == true, Wait));
            client.ChooseOption(docker.Id, (int)DialogueAction.Sail);
            Assert.True(await client.PumpUntilAsync(() => client.World.Dialogue?.Entries.Any(line => line.Number == (int)choice) == true, Wait));
            client.ChooseOption(docker.Id, (int)choice);
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait));
        }
    }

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
    public async Task Athens_docker_offers_high_sea_and_offshore()
    {
        using GameClient client = await JoinAsync("itdockersail");
        var docker = Context.Data.Npcs.Values.Single(npc => npc.Scene == AthensPort && npc.Name == "Docker"
            && npc.Options.Any(option => option.Action == DialogueAction.Sail));
        foreach (var (choice, scene) in new[] { (DialogueAction.SailOffshore, AthensOffshore), (DialogueAction.SailHighSea, HighSeas) })
        {
            client.Say("/go " + AthensPort);
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == AthensPort && client.World.Entities.ContainsKey(docker.Id), Wait));
            client.Interact(docker.Id);
            Assert.True(await client.PumpUntilAsync(() => client.World.Dialogue?.Entries.Any(line => line.Number == (int)DialogueAction.Sail) == true, Wait));
            client.ChooseOption(docker.Id, (int)DialogueAction.Sail);
            Assert.True(await client.PumpUntilAsync(() => client.World.Dialogue?.Entries.Any(line => line.Number == (int)DialogueAction.SailHighSea) == true, Wait));
            Assert.Contains(client.World.Dialogue!.Entries, line => line.Number == (int)DialogueAction.SailOffshore);
            Assert.Equal(AthensPort, client.World.SceneId);
            client.ChooseOption(docker.Id, (int)choice);
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait));
            if (scene == HighSeas && SceneLinks.Load(Context.Settings).InScene(scene).Single(l => l.TargetScene == AthensOffshore)
                .WorldMapRingPosition is [float rx, float rz])
            {
                var ship = client.World.Self;
                Assert.InRange(MathF.Sqrt(MathF.Pow(ship.X - rx, 2) + MathF.Pow(ship.Z - rz, 2)), 1f, 2f);
            }
        }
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
        Entity actual = client.World.Entities[mark.Id];
        client.MoveTo(actual.X, actual.Z);
        Assert.True(await client.PumpUntilAsync(() => !client.World.Self.IsMoving(GameClient.Now), TimeSpan.FromSeconds(30)));
        await Pump(client, 1700);
        Assert.Equal(HighSeas, client.World.SceneId);
        client.Interact(mark.Id);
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

    /// <summary>Codex, 2026-12-29: from rest at (330, 340), her bow to the north, the gate at (370, 280) took 40.6 s.</summary>
    [ClientInstallFact]
    public async Task A_gate_behind_the_ship_is_reached_in_half_the_time()
    {
        (GameClient client, SceneLink ashore, ClientSession session) = await AtGateAsync("itseagate");
        using GameClient _ = client;
        lock (Context.World.Sync) Assert.Equal(0, session.Mover!.HeadingNow());
        DateTime start = DateTime.UtcNow;
        client.Interact(ashore.Id);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == AthensPort, TimeSpan.FromSeconds(60)), "did not land at Athens Port");
        double took = (DateTime.UtcNow - start).TotalSeconds;
        _output.WriteLine($"ashore after {took:F1} s");
        Assert.InRange(took, 8.0, 25.0);
    }

    /// <summary>The faster turn beside land is for peace: under fire she turns at her own rate from the next chord on.</summary>
    [ClientInstallFact]
    public async Task A_fight_ends_the_fast_turn_beside_land()
    {
        (GameClient client, SceneLink ashore, ClientSession session) = await AtGateAsync("itseagate2");
        using GameClient _ = client;
        int own;
        lock (Context.World.Sync) own = session.ShipTurnRate;
        client.Interact(ashore.Id);
        int peace = await FastestTurnAsync(4);
        lock (Context.World.Sync) session.MarkAttacked();
        await Pump(client, 1000);
        int fight = await FastestTurnAsync(4);
        _output.WriteLine($"own rate {own}, in peace {peace}, under fire {fight}");
        Assert.InRange(peace, own * 3 / 2, own * 2);
        Assert.InRange(fight, 1, own);

        async Task<int> FastestTurnAsync(double seconds)
        {
            int most = 0;
            DateTime end = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < end)
            {
                await Pump(client, 100);
                lock (Context.World.Sync) most = Math.Max(most, Math.Abs(session.Mover?.Turn ?? 0));
            }
            return most;
        }
    }

    private async Task<(GameClient Client, SceneLink Ashore, ClientSession Session)> AtGateAsync(string account)
    {
        SceneLink ashore = SceneLinks.Load(Context.Settings).InScene(AthensOffshore).First(link => !link.Sail && link.TargetScene == AthensPort);
        GameClient client = await JoinAsync(account);
        await ShipToAsync(client, AthensOffshore);
        await TeleportAsync(client, 330f, 340f);
        await Pump(client, 1300);
        lock (Context.World.Sync) return (client, ashore, Context.World.Sessions.First(s => s.Name.Equals(account, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Every offshore scene with a way ashore has a pier at its "MEN" dock door label, with main water in front.</summary>
    [ClientInstallFact]
    public void Every_offshore_scene_has_a_pier_at_its_dock_door()
    {
        var missing = new List<string>();
        int piers = 0, labelled = 0;
        foreach (int scene in OffshoreScenes(Context))
        {
            SceneLink? ashore = SceneLinks.Load(Context.Settings).InScene(scene)
                .FirstOrDefault(link => !link.Sail && link.Radius > 0f && link.TargetScene > 0 && !Context.Data.Scenes.IsSea(link.TargetScene));
            if (ashore == null) continue;
            if (ClientSession.DockDoor(Context, scene) is not { } door) { missing.Add($"{scene}: no dock"); continue; }
            piers++;
            bool fromLabel = MathF.Abs(door.X - ashore.X) > 0.01f || MathF.Abs(door.Z - ashore.Z) > 0.01f;
            if (fromLabel) labelled++;
            NavGrid? grid = SceneNavigation.ForMovement(Context.Settings.ResourcePath, scene, atSea: true);
            (float X, float Z)? water = grid is { IsWaterLevel: true } ? ClientSession.Afloat(grid, door.X, door.Z) : null;
            float gap = water is { } w ? MathF.Sqrt((w.X - door.X) * (w.X - door.X) + (w.Z - door.Z) * (w.Z - door.Z)) : -1f;
            _output.WriteLine($"{scene}: pier ({door.X:F1}, {door.Z:F1}) {(fromLabel ? "MEN label" : "Go ashore")}, water {gap:F1} away");
            if (water == null || gap > 60f) missing.Add($"{scene}: no main water near the pier ({gap:F1})");
        }
        foreach (string line in missing) _output.WriteLine(line);
        Assert.True(piers > 40, "too few offshore piers");
        Assert.True(labelled > piers * 3 / 4, $"only {labelled} of {piers} piers found their MEN label");
        Assert.Empty(missing);
    }

    [ClientInstallFact]
    public async Task Athens_offshore_shows_the_leave_button_and_a_click_on_the_pier_puts_in_at_the_port()
    {
        using GameClient client = await JoinAsync("itseatrans3");
        await ShipToAsync(client, AthensOffshore);
        Assert.True(await client.PumpUntilAsync(() => Count(client, "CanLeaveGroup 1") > 0, Wait), "no Leave button offshore");
        Assert.True(await client.PumpUntilAsync(() => client.World.Entities.ContainsKey(ClientSession.DockObjectId), Wait), "no pier");
        Assert.Equal(ClientSession.DockSelectState, client.World.Entities[ClientSession.DockObjectId].Int("SelectState"));

        // attacked a moment ago: the button greys out and a click says why
        await TeleportAsync(client, 310f, 320f);
        lock (Context.World.Sync) Context.World.Sessions.First(s => s.Name == "Itseatrans3").MarkAttacked();
        Assert.True(await client.PumpUntilAsync(() => Count(client, "CanLeaveGroup -1") > 0, Wait), "the Leave button is not disabled in combat");
        client.Command("LeaveGroup");
        await Pump(client, 800);
        Assert.Equal(AthensOffshore, client.World.SceneId);
        lock (Context.World.Sync) Context.World.Sessions.First(s => s.Name == "Itseatrans3").ResetSceneState();
        Assert.True(await client.PumpUntilAsync(() => Count(client, "CanLeaveGroup 1") > 1, Wait), "the Leave button is not enabled again");

        // the pier from open water: the ship sails there and lands at Athens Port
        client.Interact(ClientSession.DockObjectId);
        bool landed = await client.PumpUntilAsync(() => client.World.SceneId == AthensPort && client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(90));
        if (!landed)
            lock (Context.World.Sync)
            {
                ClientSession s = Context.World.Sessions.First(x => x.Name == "Itseatrans3");
                (float px, float pz) = s.Mover!.Now();
                _output.WriteLine($"scene {s.Scene} at ({px:F1}, {pz:F1}), route end {s.RouteEnd}, pier {ClientSession.DockDoor(Context, AthensOffshore)}, attacked at {s.AttackedAt}");
            }
        Assert.True(landed, "a click on the pier did not land at Athens Port");
        Assert.True(await client.PumpUntilAsync(() => Count(client, "CanLeaveGroup 0") > 0, Wait), "the Leave button is not hidden ashore");

        // Leave from open water, away from every exit: straight to the high seas
        await ShipToAsync(client, AthensOffshore);
        await TeleportAsync(client, 310f, 320f);
        client.Command("LeaveGroup");
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == HighSeas && client.World.Self.MoveCount > 0, Wait), "Leave did not reach the high seas");
        Assert.True(await client.PumpUntilAsync(() => Count(client, "CanLeaveGroup 0") > 0, Wait), "the Leave button is not hidden on the world map");
    }
}
