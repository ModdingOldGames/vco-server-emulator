using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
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
        try { _output.WriteLine($"{DateTime.Now:HH:mm:ss.f} {line}"); } catch (InvalidOperationException) { }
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
        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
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
}
