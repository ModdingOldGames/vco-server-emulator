using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// "Find NPC" (Unity client feature, logic in OpenVCO.Bots NpcFinder / NpcDirectory): the NPCs of the city group by
/// service, a walk across scenes to the chosen NPC that ends with his dialogue open, and a hard stop when the player is
/// attacked that stays until the player resumes.
/// </summary>
[Collection("server")]
public sealed class FindNpcTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public FindNpcTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private static WorldAtlas Atlas => LazyAtlas.Value;
    private static readonly Lazy<WorldAtlas> LazyAtlas = new(() => WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"),
        OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(TestEnvironment.ClientPath))));

    private World World => _fixture.Server!.Context.World;

    private void Say(string line)
    {
        try { _output.WriteLine($"{GameClock.Now:HH:mm:ss.f} {line}"); } catch (InvalidOperationException) { }
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        client.SystemMessageReceived += message => Say("[sys] " + message.Text);
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.Views.Count > 0, Wait), "not in the world");
        return client;
    }

    private static async Task GoAsync(GameClient client, int scene)
    {
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach scene {scene}");
        await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(500));
    }

    private static async Task<bool> DriveAsync(GameClient client, Action tick, Func<bool> until, TimeSpan timeout)
    {
        DateTime deadline = GameClock.UtcNow + timeout;
        while (GameClock.UtcNow < deadline)
        {
            client.Pump();
            tick();
            if (until()) return true;
            await Task.Delay(100);
        }
        return until();
    }

    private (NpcFinder Finder, Navigator Nav, BotPerception See) Finder(GameClient client)
    {
        var see = new BotPerception(client, Atlas, () => GameClient.Now);
        var nav = new Navigator(client, see, TestEnvironment.ClientPath, line => Say("nav: " + line));
        return (new NpcFinder(client, see, nav, line => Say("find: " + line)), nav, see);
    }

    private static NpcListing Listing(int scene, string name, float x = 0f, float z = 0f)
        => NpcDirectory.Build(Atlas, scene, x, z).First(n => n.Name == name);

    [ClientInstallFact]
    public void Directory_lists_the_Athens_group_by_service_with_scenes_and_distances()
    {
        List<NpcListing> list = NpcDirectory.Build(Atlas, 1024002, -17f, -40f);
        foreach (NpcListing n in list) _output.WriteLine($"{NpcDirectory.Title(n.Group),-28} {n}");
        Assert.All(list, n => Assert.Equal(1024, WorldAtlas.PortOf(n.Scene)));
        Assert.DoesNotContain(list, n => WorldAtlas.IsSeaKind(Atlas.KindOf(n.Scene)));
        NpcListing tutor = list.Single(n => n.Name == "Skill Tutor");
        Assert.Equal(NpcGroup.SkillTutors, tutor.Group);
        Assert.Equal(1024001, tutor.Scene);
        Assert.True(tutor.Reachable);
        Assert.InRange(tutor.Distance, 20f, 600f);
        Assert.Equal(NpcGroup.BankWarehouse, list.Single(n => n.Name == "Bank Clerk").Group);
        Assert.Equal(NpcGroup.ShipyardDocker, list.Single(n => n.Name == "Docker").Group);
        Assert.Equal("Shipyard", list.Single(n => n.Name == "Shipyard Boss").Service);
        Assert.Equal("Smithy", list.Single(n => n.Name == "Blacksmith").Service);
        Assert.Equal(NpcGroup.Tavern, list.Single(n => n.Name == "Tavern Keeper").Group);
        Assert.Equal(NpcGroup.GuildOfficials, list.Single(n => n.Name == "Guild Manager").Group);
        Assert.Contains(list, n => n.Group == NpcGroup.QuestGivers);
        // the port's own NPCs first in their group (Docker before any other docker-ish NPC elsewhere)
        Assert.Equal(0f, list.Single(n => n.Name == "Docker").Distance, 0);
        // suburbs and interiors belong to the group (the 1.21 set has no NPCs in the Athens suburb)
        if (Atlas.Npcs.Any(n => n.Scene == 1024999)) Assert.Contains(list, n => n.Scene == 1024999);
        Assert.Contains(list, n => Atlas.KindOf(n.Scene) == SceneKind.Interior);
        // without the server's quest marks nothing is marked (QuestMarkerTests: the marks come from the server)
        Assert.DoesNotContain(list, n => n.QuestAvailable);
    }

    [ClientInstallFact]
    public async Task Find_NPC_from_Athens_Port_walks_to_the_Skill_Tutor_in_Athens_City_and_opens_his_dialogue()
    {
        using GameClient client = await JoinAsync("itfindtutor");
        (NpcFinder finder, Navigator nav, BotPerception see) = Finder(client);
        using (finder)
        {
            await GoAsync(client, 1024002);
            (float x, float z) = see.Position;
            NpcListing tutor = Listing(1024002, "Skill Tutor", x, z);
            var visited = new List<int>();
            client.SceneEntered += scene => visited.Add(scene);
            Assert.True(finder.Start(tutor, talk: true), finder.Reason);
            Assert.Equal(FindNpcState.Walking, finder.State);
            Assert.True(await DriveAsync(client, finder.Update, () => !finder.Busy, TimeSpan.FromSeconds(180)),
                $"still walking after 180 s in scene {client.World.SceneId}: {finder.Reason}");
            Say("scenes entered: " + string.Join(" > ", visited));
            Assert.True(finder.State == FindNpcState.Arrived, $"{finder.State} {finder.StopKind}: {finder.Reason}");
            Assert.Equal(1024001, client.World.SceneId);
            Assert.True(finder.DialogueOpened, finder.Reason);
            Assert.NotNull(client.World.Dialogue);
            Assert.Equal(tutor.Id, client.World.Dialogue!.ObjectId);
            float near = see.DistanceTo(tutor.X, tutor.Z);
            Say($"arrived {near:F1} m from the Skill Tutor; links {nav.LinksTaken}, moves {nav.MovesIssued}; reason '{finder.Reason}'");
            Assert.True(near <= 6f, $"{near:F1} m from the tutor");
        }
    }

    [ClientInstallFact]
    public async Task An_attack_stops_Find_NPC_at_once_and_it_stays_stopped_until_resume()
    {
        using GameClient client = await JoinAsync("itfindattack");
        client.Say("/heal");
        (NpcFinder finder, Navigator nav, BotPerception see) = Finder(client);
        using (finder)
        {
            await GoAsync(client, 1024002);
            (float x, float z) = see.Position;
            NpcListing tutor = Listing(1024002, "Skill Tutor", x, z);
            Assert.True(finder.Start(tutor), finder.Reason);
            Assert.True(await DriveAsync(client, finder.Update, () => see.IsMoving, TimeSpan.FromSeconds(10)), "did not get going");
            await DriveAsync(client, finder.Update, () => false, TimeSpan.FromSeconds(1.5));
            Assert.Equal(FindNpcState.Walking, finder.State);

            // a monster (test stand-in) strikes until a blow lands
            ClientSession session;
            lock (World.Sync) session = World.Sessions.First(s => s.Name == "itfindattack");
            var bandit = new MonsterDefinition { Id = 990001, Name = "Test Bandit", Level = 1, Hp = 100, Attack = 30, Hit = 5000 };
            for (int blow = 0; blow < 12 && finder.State == FindNpcState.Walking; blow++)
            {
                lock (World.Sync)
                {
                    bandit.Scene = session.Scene;
                    var state = new MonsterState { Hp = 100, X = see.Position.X + 1f, Z = see.Position.Z };
                    session.TakeMonsterHit(bandit, state);
                }
                await DriveAsync(client, finder.Update, () => finder.State != FindNpcState.Walking, TimeSpan.FromMilliseconds(400));
            }
            Assert.Equal(FindNpcState.Stopped, finder.State);
            Assert.Equal(FindNpcStop.Attacked, finder.StopKind);
            Say("stop reason: " + finder.Reason);
            int moves = nav.MovesIssued;
            // stays stopped: no new walk orders, still stopped after a while
            await DriveAsync(client, finder.Update, () => false, TimeSpan.FromSeconds(3));
            Assert.Equal(FindNpcState.Stopped, finder.State);
            Assert.Equal(moves, nav.MovesIssued);
            Assert.True(finder.CanResume);

            // Resume (the player's choice) walks on and ends with the dialogue
            Assert.True(finder.Resume(), finder.Reason);
            Assert.True(await DriveAsync(client, finder.Update, () => !finder.Busy, TimeSpan.FromSeconds(180)), finder.Reason);
            Assert.True(finder.State == FindNpcState.Arrived && finder.DialogueOpened, $"{finder.State} {finder.StopKind}: {finder.Reason}");

            // a manual order stops it too, just-walk mode arrives without a dialogue
            NpcListing bank = Listing(client.World.SceneId, "Bank Clerk", see.Position.X, see.Position.Z);
            Assert.True(finder.Start(bank, talk: false));
            finder.Interrupt(FindNpcStop.Manual, "You moved: Find NPC stopped.");
            Assert.Equal(FindNpcStop.Manual, finder.StopKind);
            Assert.True(finder.Resume());
            Assert.True(await DriveAsync(client, finder.Update, () => !finder.Busy, TimeSpan.FromSeconds(60)), finder.Reason);
            Assert.Equal(FindNpcState.Arrived, finder.State);
            Assert.False(finder.DialogueOpened);
            Assert.True(see.DistanceTo(bank.X, bank.Z) <= 4f);
        }
    }
    /// <summary>The NPC as the server shows him (in sight in this scene), by id and name.</summary>
    private static OpenVCO.Client.World.Entity? Live(GameClient client, NpcListing target)
        => client.World.Npcs.FirstOrDefault(n => n.Id == target.Id && n.Name == target.Name)
           ?? client.World.Npcs.Where(n => n.Name == target.Name).OrderBy(n => n.Id).FirstOrDefault();

    private static float DistanceTo(GameClient client, OpenVCO.Client.World.Entity npc)
    {
        var (x, z) = client.World.Self.PositionAt(GameClient.Now);
        var (nx, nz) = npc.PositionAt(GameClient.Now);
        return MathF.Sqrt((nx - x) * (nx - x) + (nz - z) * (nz - z));
    }

    private static Task<bool> PlacesAsync(GameClient client)
        => client.PumpUntilAsync(() => NpcPlaces.From(client) is { Count: > 0 } places && places.All(p => WorldAtlas.PortOf(p.Scene) == WorldAtlas.PortOf(client.World.SceneId)), Wait);

    /// <summary>Who lives on a beach that only a ship reaches: the list says so instead of "no route".</summary>
    [Fact]
    public void Someone_only_a_ship_reaches_is_listed_by_ship()
    {
        foreach ((int from, int id) in new[] { (1508001, 28062), (1509001, 29504) }) // company people like Battista Renzi come with the server's table, the same way
        {
            NpcListing listing = NpcDirectory.Build(Atlas, from, 0f, 0f).First(n => n.Id == id);
            Assert.False(listing.Reachable, listing.Label);
            Assert.Equal("by ship", NpcDirectory.Way(listing, listing.Distance));
        }
        NpcListing tutor = Listing(1024001, "Skill Tutor");
        Assert.False(tutor.BySea);
        Assert.EndsWith(" m", NpcDirectory.Way(tutor, tutor.Distance));
    }

    /// <summary>
    /// Soldier96 2026-12-18: Find NPC led to a spot up to 39 m from Saint and the Athens novice trainer and their menus did
    /// not open. The server now sends where it shows every NPC of the city group (Npc_Places): the same NPCs at the same
    /// spots as it spawns them, the NPCs only the server makes (the Apothecary, event envoys) included, and Find NPC lists
    /// those.
    /// </summary>
    [ClientInstallFact]
    public async Task Npc_Places_tells_the_client_where_the_server_shows_each_NPC_of_the_city_group()
    {
        using GameClient client = await JoinAsync("itfindplaces");
        await GoAsync(client, 1024001);
        Assert.True(await PlacesAsync(client), "no Npc_Places for Athens");
        List<NpcPlace> places = NpcPlaces.From(client)!;
        var data = _fixture.Server!.Context.Data.Npcs;
        // every NPC the server spawns in Athens City is in the table at his spawn
        foreach (var e in client.World.Npcs.Where(n => data.ContainsKey(n.Id)))
        {
            NpcPlace place = Assert.Single(places, p => p.Id == e.Id);
            var (ex, ez) = e.PositionAt(GameClient.Now);
            Assert.True(MathF.Abs(place.X - ex) < 0.05f && MathF.Abs(place.Z - ez) < 0.05f, $"{e.Name} #{e.Id}: table {place.X},{place.Z}, spawned at {ex},{ez}");
            Assert.Equal(e.Name, place.Name);
            // the personal name and title (docs/npc-names.md) come in both the spawn and the table
            Assert.Equal(data[e.Id].PersonalName, e.PersonalName);
            Assert.Equal(data[e.Id].Title, e.NpcTitle);
            Assert.Equal(data[e.Id].PersonalName, place.PersonalName);
            Assert.Equal(data[e.Id].Title, place.Title);
        }
        Assert.All(places, p => Assert.Equal(1024, p.Scene / 1000));
        Assert.Contains(places, p => p.Scene == 1024004 && p.Name == "Tavern Keeper");
        // the list is the server's: the Apothecary (made by the server, not in the client's data) is in it, by service
        var (x, z) = client.World.Self.PositionAt(GameClient.Now);
        List<NpcListing> list = NpcDirectory.Build(Atlas, client.World.SceneId, x, z, places: places);
        NpcListing apothecary = Assert.Single(list, n => n.Name == "Apothecary");
        Assert.Equal(1024001, apothecary.Scene);
        Assert.Equal(NpcGroup.Shops, apothecary.Group);
        foreach (NpcListing n in list)
        {
            Assert.True(data.TryGetValue(n.Id, out var npc), $"{n} is not a server NPC");
            Assert.Equal(npc!.Scene, n.Scene);
            Assert.True(MathF.Abs(npc.X - n.X) < 0.05f && MathF.Abs(npc.Z - n.Z) < 0.05f, $"{n}: listed at {n.X},{n.Z}, server {npc.X},{npc.Z}");
        }
    }

    /// <summary>
    /// The walk ends within talking distance of the NPC as the server shows him (the Unity client opens an NPC menu only
    /// within NpcFinder.TalkDistance, NpcDialogPanel.InRange) and the menu opens: Saint and the novice trainer in Athens
    /// City (Soldier96 2026-12-18), the Tavern Keeper from Athens Port through the tavern door ("gave up on Tavern
    /// (1024001 -> 1024004)"), and the tavern keepers of Istanbul and of London (a stand-in tavern).
    /// </summary>
    [ClientInstallTheory]
    [InlineData(1024001, 1024001, "Saint")]
    [InlineData(1024001, 1024001, "Athens novice trainer")]
    [InlineData(1024002, 1024004, "Tavern Keeper")]
    [InlineData(1026002, 1026004, "Tavern Keeper")]
    [InlineData(1007002, 1007004, "Tavern Keeper")]
    public async Task Find_NPC_ends_beside_the_NPC_with_his_menu_open(int from, int scene, string name)
    {
        using GameClient client = await JoinAsync("itfind" + from % 100000 + name.Length);
        (NpcFinder finder, Navigator nav, BotPerception see) = Finder(client);
        using (finder)
        {
            await GoAsync(client, from);
            Assert.True(await PlacesAsync(client), "no Npc_Places");
            (float x, float z) = see.Position;
            NpcListing target = NpcDirectory.Build(Atlas, from, x, z, places: NpcPlaces.From(client)).First(n => n.Scene == scene && n.Name == name);
            Assert.True(finder.Start(target, talk: true), finder.Reason);
            Assert.True(await DriveAsync(client, finder.Update, () => !finder.Busy, TimeSpan.FromSeconds(180)),
                $"still walking after 180 s in scene {client.World.SceneId}: {finder.Reason}");
            Assert.True(finder.State == FindNpcState.Arrived, $"{finder.State} {finder.StopKind}: {finder.Reason}");
            Assert.Equal(scene, client.World.SceneId);
            var npc = Live(client, target);
            Assert.NotNull(npc);
            float near = DistanceTo(client, npc!);
            Say($"{name}: arrived {near:F2} m from him, links {nav.LinksTaken}; '{finder.Reason}'");
            Assert.True(near <= NpcFinder.TalkDistance, $"{near:F1} m from {name}: his menu does not open beyond {NpcFinder.TalkDistance} m");
            Assert.True(finder.DialogueOpened, finder.Reason);
            Assert.Equal(npc!.Id, client.World.Dialogue!.ObjectId);
        }
    }

    /// <summary>
    /// The client's data can be older than the server's (a regenerated content set moves NPCs and shifts their ids): the
    /// walk goes to the NPC the server shows, not to the stale spot, and ends with his menu open.
    /// </summary>
    [ClientInstallFact]
    public async Task Find_NPC_walks_to_the_NPC_the_server_shows_when_the_clients_data_is_stale()
    {
        using GameClient client = await JoinAsync("itfindstale");
        (NpcFinder finder, Navigator nav, BotPerception see) = Finder(client);
        using (finder)
        {
            await GoAsync(client, 1024001);
            (float x, float z) = see.Position;
            NpcListing saint = NpcDirectory.Build(Atlas, 1024001, x, z).First(n => n.Name == "Saint");
            // the client's data puts him 25 m off (the Skill Tutor's side of the square) under another id
            var stale = new NpcListing
            {
                Npc = new AtlasNpc { Id = saint.Id + 1, Scene = saint.Scene, Name = saint.Name, X = saint.X - 20f, Z = saint.Z + 15f },
                Group = saint.Group, Service = saint.Service, SceneName = saint.SceneName,
            };
            Assert.True(finder.Start(stale, talk: true), finder.Reason);
            Assert.True(await DriveAsync(client, finder.Update, () => !finder.Busy, TimeSpan.FromSeconds(120)), finder.Reason);
            var npc = Live(client, saint);
            Assert.NotNull(npc);
            float near = DistanceTo(client, npc!);
            Say($"arrived {near:F2} m from Saint; '{finder.Reason}'");
            Assert.True(finder.State == FindNpcState.Arrived && finder.DialogueOpened, $"{finder.State} {finder.StopKind}: {finder.Reason}");
            Assert.True(near <= NpcFinder.TalkDistance, $"{near:F1} m from Saint");
        }
    }

    /// <summary>A door the server keeps closed stops Find NPC at once with the server's reason, not after 240 s of trying.</summary>
    [ClientInstallFact]
    public async Task A_closed_door_stops_Find_NPC_with_the_servers_reason()
    {
        using GameClient client = await JoinAsync("itfindclosed");
        (NpcFinder finder, Navigator nav, BotPerception see) = Finder(client);
        var door = VoyageCentury.Core.Data.SceneLinks.Load(_fixture.Server!.Settings).Links.First(l => l.Scene == 1024001 && l.TargetScene == 1024004);
        (int target, string message) = (door.TargetScene, door.Message);
        try
        {
            door.TargetScene = 0;
            door.Message = "The tavern is closed.";
            using (finder)
            {
                await GoAsync(client, 1024001);
                (float x, float z) = see.Position;
                NpcListing keeper = NpcDirectory.Build(Atlas, 1024001, x, z).First(n => n.Scene == 1024004 && n.Name == "Tavern Keeper");
                Assert.True(finder.Start(keeper, talk: true), finder.Reason);
                DateTime started = GameClock.UtcNow;
                Assert.True(await DriveAsync(client, finder.Update, () => !finder.Busy, TimeSpan.FromSeconds(90)), finder.Reason);
                Say($"stopped after {(GameClock.UtcNow - started).TotalSeconds:F0} s: '{finder.Reason}'");
                Assert.Equal(FindNpcStop.Failed, finder.StopKind);
                Assert.Contains("The tavern is closed.", finder.Reason);
            }
        }
        finally
        {
            door.TargetScene = target;
            door.Message = message;
        }
    }

    /// <summary>
    /// Every NPC of a city group (city, port, suburbs, taverns and other interiors) stands where a walk from the scene's
    /// arrival point ends within talking distance of him, on the walk grid the server bounds movement with, and every door
    /// on the way to him from the group's main scene is open on the server.
    /// </summary>
    [ClientInstallFact]
    public void Every_city_NPC_can_be_walked_up_to_and_every_door_to_him_is_open()
    {
        var links = VoyageCentury.Core.Data.SceneLinks.Load(_fixture.Server!.Settings);
        var scenes = _fixture.Server!.Context.Data.Scenes;
        var problems = new List<string>();
        int checkedNpcs = 0;
        foreach (var group in Atlas.Npcs.Where(n => NpcDirectory.IsLandScene(Atlas, n.Scene)).GroupBy(n => n.Scene).OrderBy(g => g.Key))
        {
            int scene = group.Key;
            // the group's main scene: its city, else its port (islands, colonies and the New World stations are no city group)
            int home = WorldAtlas.PortOf(scene) * 1000 + 1;
            if (!Atlas.Scenes.ContainsKey(home)) home = WorldAtlas.PortOf(scene) * 1000 + 2;
            if (WorldAtlas.PortOf(scene) == scene) home = scene; // a New World port
            if (!Atlas.Scenes.ContainsKey(home) || Atlas.KindOf(home) == SceneKind.Instance) continue;
            // a colony's stages are reached by its own stage exits, opened as the colony's quests go (no city group)
            if (WorldAtlas.PortOf(scene) / 100 == 17) continue;
            List<RouteStep>? route = scene == home ? new List<RouteStep>() : Atlas.Route(home, scene, allowSea: false);
            if (route == null)
            {
                // a scene reached only by sea (an island beach) is no part of the walk
                if (Atlas.Route(home, scene) != null) continue;
                problems.Add($"{Atlas.NameOf(scene)} ({scene}): no way from {home}");
                continue;
            }
            foreach (RouteStep step in route.Where(s => s.Link != null))
            {
                var server = links.Links.FirstOrDefault(l => l.Id == step.Link!.Id);
                if (server == null || server.TargetScene <= 0 || !scenes.Exists(server.TargetScene))
                    problems.Add($"{Atlas.NameOf(scene)} ({scene}): {step.Link} is closed on the server ('{server?.Message}')");
            }
            var grid = OpenVCO.Formats.Navigation.SceneNavigation.ForMovement(TestEnvironment.ClientPath, scene, false);
            if (grid == null) continue; // movement is not bounded there
            // where the walk starts: the arrival of a way in, else the scene's spawn, on open ground
            var entries = Atlas.Links.Where(l => l.TargetScene == scene && !l.Sail && (MathF.Abs(l.TargetX) > 0.01f || MathF.Abs(l.TargetZ) > 0.01f))
                .Select(l => (X: l.TargetX, Z: l.TargetZ)).ToList();
            if (Atlas.Scenes.TryGetValue(scene, out AtlasScene? s)) entries.Add((s.SpawnX, s.SpawnZ));
            var start = entries.Select(e => grid.NearestWalkable(e.X, e.Z, 40)).FirstOrDefault(e => e != null);
            foreach (AtlasNpc npc in group)
            {
                checkedNpcs++;
                var open = grid.NearestWalkable(npc.X, npc.Z, 16);
                float ground = open == null ? float.MaxValue : MathF.Sqrt((open.Value.X - npc.X) * (open.Value.X - npc.X) + (open.Value.Z - npc.Z) * (open.Value.Z - npc.Z));
                // a notice board hangs on its wall, behind the ground before it; Find NPC still has to end within talking distance
                float slack = npc.Name.EndsWith("Board", StringComparison.Ordinal) ? 0.05f : 0.5f;
                if (ground > NpcFinder.TalkReach - slack) { problems.Add($"{Atlas.NameOf(scene)} ({scene}): {npc} at {npc.X:F1},{npc.Z:F1}: open ground {ground:F1} m away"); continue; }
                if (start == null) { problems.Add($"{Atlas.NameOf(scene)} ({scene}): no open arrival point"); break; }
                var path = grid.FindPath(start.Value.X, start.Value.Z, npc.X, npc.Z);
                var end = path == null ? ((float X, float Z)?)null : path.Count > 0 ? path[^1] : start.Value;
                float gap = end == null ? float.MaxValue : MathF.Sqrt((end.Value.X - npc.X) * (end.Value.X - npc.X) + (end.Value.Z - npc.Z) * (end.Value.Z - npc.Z));
                if (gap > NpcFinder.TalkReach - slack) problems.Add($"{Atlas.NameOf(scene)} ({scene}): {npc} at {npc.X:F1},{npc.Z:F1}: the walk ends {(end == null ? "nowhere" : gap.ToString("F1") + " m away")}");
            }
        }
        foreach (string p in problems) _output.WriteLine(p);
        _output.WriteLine($"{checkedNpcs} NPCs checked, {problems.Count} problem(s)");
        Assert.True(checkedNpcs > 500, $"only {checkedNpcs} NPCs checked");
        Assert.Empty(problems);
    }

    /// <summary>
    /// Every land map at the NPC positions the server gives (the client draws them there; the test above reads the client's
    /// own atlas pins and leaves out island beaches reached only by sea, instance maps and colony stages). In-game check 2026-12-23: no menu
    /// opened for Captain Migna or Lance on Hurricane Island Beach when talked to from 2.8 m without the walk-up. From every way in
    /// (a landing, a link, the scene's spawn) the walk to each talking NPC at the position the server gives it (the client
    /// draws it there) must end within NpcFinder.TalkReach; else the client's click stops short, the server still answers
    /// (ClientSession.TalkReach 6 m) and NpcDialogPanel.InRange drops the menu without a word.
    /// </summary>
    [ClientInstallFact]
    public void Every_talking_npc_off_the_town_walks_can_be_walked_up_to()
    {
        var data = _fixture.Server!.Context.Data;
        var problems = new List<string>();
        int checkedNpcs = 0;
        // land scenes, instance maps, and every colony stage (the atlas reads stage x003 as an offshore scene by its number)
        foreach (var group in data.Npcs.Values.Where(n => n.Hidden.Length == 0 && (NpcDirectory.IsLandScene(Atlas, n.Scene)
                     || Atlas.KindOf(n.Scene) == SceneKind.Instance || WorldAtlas.PortOf(n.Scene) / 100 == 17)).GroupBy(n => n.Scene).OrderBy(g => g.Key))
        {
            int scene = group.Key;
            var grid = OpenVCO.Formats.Navigation.SceneNavigation.ForMovement(TestEnvironment.ClientPath, scene, false);
            if (grid == null) continue;
            var entries = Atlas.Links.Where(l => l.TargetScene == scene && (MathF.Abs(l.TargetX) > 0.01f || MathF.Abs(l.TargetZ) > 0.01f))
                .Select(l => (X: l.TargetX, Z: l.TargetZ)).ToList();
            if (WorldAtlas.PortOf(scene) / 100 == 17)
            {
                // a colony stage has no link in: ColonyDirectory.Visit puts the guild member on the stage of the colony's level
                // (x004: levels 7-10) at ClientSession.OpenArrival, the open ground nearest the scene's spawn
                System.Numerics.Vector3 spawn = data.Scenes.SpawnPoint(scene);
                var open = OpenVCO.Formats.Navigation.OpenGroundCache.Get(_fixture.Server!.Context.Settings.ResourcePath, scene)
                    ?.Find(spawn.X, spawn.Z, walkable: (x, z) => grid.IsWalkable(x, z));
                entries = [(open?.X ?? spawn.X, open?.Z ?? spawn.Z)];
            }
            else if (OpenVCO.Formats.Scenes.Rooms.Get(scene) is { } room)
            {
                // a room of our own has no link in the atlas either: its door leads to the place "entrance"
                if (room.Place("entrance") is { } door) entries.Add((door.X, door.Z));
            }
            else if (Atlas.Scenes.TryGetValue(scene, out AtlasScene? s)) entries.Add((s.SpawnX, s.SpawnZ));
            var starts = entries.Select(e => grid.NearestWalkable(e.X, e.Z, 40)).Where(e => e != null).Select(e => e!.Value).Distinct().ToList();
            float Nearest(OpenVCO.Formats.Navigation.NavGrid ground, NpcDefinition npc)
            {
                float best = float.MaxValue;
                foreach (var start in starts)
                {
                    var path = ground.FindPath(start.X, start.Z, npc.X, npc.Z);
                    if (path == null) continue;
                    var end = path.Count > 0 ? path[^1] : start;
                    best = MathF.Min(best, MathF.Sqrt((end.X - npc.X) * (end.X - npc.X) + (end.Z - npc.Z) * (end.Z - npc.Z)));
                }
                return best;
            }
            foreach (NpcDefinition npc in group)
            {
                checkedNpcs++;
                if (starts.Count == 0) { problems.Add($"{Atlas.NameOf(scene)} ({scene}): no open arrival point"); break; }
                float best = Nearest(grid, npc);
                if (best == float.MaxValue && OpenVCO.Formats.Scenes.Rooms.Get(scene) is { } own)
                {
                    // behind a door or a wall that the story opens: one of the room's own states must let him through
                    foreach (Dictionary<string, string> states in StatesOf(own))
                        if ((best = Nearest(own.Grid(states.GetValueOrDefault), npc)) != float.MaxValue)
                        {
                            _output.WriteLine($"{Atlas.NameOf(scene)} ({scene}): {npc.Name} can be reached with {string.Join(", ", states.Select(s => s.Key + "=" + s.Value))}");
                            break;
                        }
                }
                // a notice board hangs on its wall, behind the ground before it (as the test above)
                float slack = npc.Name.EndsWith("Board", StringComparison.Ordinal) ? 0.05f : 0.5f;
                if (best > NpcFinder.TalkReach - slack)
                    problems.Add($"{Atlas.NameOf(scene)} ({scene}): {npc.Id} {npc.Name} at {npc.X:F1},{npc.Z:F1}: the walk ends {(best == float.MaxValue ? "nowhere" : best.ToString("F1") + " m away")}");
            }
        }
        foreach (string p in problems) _output.WriteLine(p);
        _output.WriteLine($"{checkedNpcs} NPCs checked, {problems.Count} problem(s)");
        Assert.True(checkedNpcs > 20, $"only {checkedNpcs} NPCs checked");
        Assert.Empty(problems);
        // the one that failed: the Industrial Town stage-4 Guild Manager stood at a 0.70 map mark with a lost minus sign,
        // 245 m off the walk patch (ContentGen Generator.MarkTypos)
        NpcDefinition joost = data.Npcs.Values.Single(n => n.Scene == 1702004 && n.Name == "Guild Manager");
        Assert.True(joost.Z < 0, $"Guild Manager 1702004 at {joost.X},{joost.Z}");
    }

    /// <summary>Every combination of a room's states, as it begins first.</summary>
    private static IEnumerable<Dictionary<string, string>> StatesOf(OpenVCO.Formats.Scenes.RoomFile room)
    {
        IEnumerable<Dictionary<string, string>> all = [[]];
        foreach (OpenVCO.Formats.Scenes.RoomState state in room.States)
            all = all.SelectMany(so => state.Values.Select(value => new Dictionary<string, string>(so) { [state.Name] = value }));
        return all;
    }
}

/// <summary>A theory that needs the original client install (as <see cref="ClientInstallFactAttribute"/>).</summary>
public sealed class ClientInstallTheoryAttribute : TheoryAttribute
{
    public ClientInstallTheoryAttribute()
    {
        if (TestEnvironment.ClientPath == null)
            Skip = "Original client install not found (set VCO_CLIENT_PATH to the folder that holds resource/)";
    }
}
