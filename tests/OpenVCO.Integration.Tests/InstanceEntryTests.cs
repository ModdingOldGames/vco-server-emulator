using System.Reflection;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Instance entry rules. The 0.70 Ebook lists "team state" among the entry requirements (ebooktask.ini EB040701-EB040706), but
/// the owner decided (rc10, 2026-12-19) that every land instance can be entered alone and with no daily limit; entries are
/// still counted per day, and an instance given a DailyEntries limit refuses past it (InstanceSoloLeaveTests).
/// </summary>
[Collection("server")]
public sealed class InstanceEntryTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;

    public InstanceEntryTests(ServerFixture fixture) => _fixture = fixture;

    private ServerContext Context => _fixture.Server!.Context;

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }

    private ClientSession Session(GameClient client)
        => Context.World.Sessions.Last(s => s.InWorld && s.Name.Equals(client.Options.Account, StringComparison.OrdinalIgnoreCase));

    [Client070InstallFact]
    public async Task The_Mayan_instance_opens_alone_and_a_set_daily_limit_still_holds()
    {
        using GameClient a = await JoinAsync("itmayateama");
        using GameClient b = await JoinAsync("itmayateamb");
        PropertyInfo teamProperty = typeof(ClientSession).GetProperty(nameof(ClientSession.Team))!;
        var instances = InstanceDirectory.Of(Context);
        InstanceDefinition maya = instances.Data.Find("maya")!;
        Assert.False(maya.TeamRequired);
        int daily = maya.DailyEntries;
        ClientSession leader, mate;
        lock (Context.World.Sync)
        {
            leader = Session(a);
            mate = Session(b);
            leader.SetVocationLevel(120);
            Assert.True(leader.GiveItem(maya.EntryItem, 2));
        }
        try
        {
            lock (Context.World.Sync)
            {
                // alone: admitted (rc10 owner decision), the map is used up and the entry counted
                Assert.Equal(0, leader.InstanceEntriesToday(maya.Key));
                Assert.True(instances.Admit(leader, maya.Floors[0]), "a lone player was refused");
                Assert.Equal(1, leader.OwnedAnywhereOf(maya.EntryItem));
                Assert.Equal(1, leader.InstanceEntriesToday(maya.Key));
                leader.Travel(maya.Floors[0]);
            }
            Assert.True(await a.PumpUntilAsync(() => { lock (Context.World.Sync) return leader.Copy != 0; }, Wait), "not in a copy");
            lock (Context.World.Sync)
            {
                // the copy closes; with one entry a day the next one is refused
                instances.Age(instances.Copy(leader.Copy)!, maya.LifetimeMinutes + 10);
                instances.Tick();
                maya.DailyEntries = 1;
                Assert.False(instances.Admit(leader, maya.Floors[0]), "a second entry the same day");
                Assert.Equal(1, leader.OwnedAnywhereOf(maya.EntryItem));
                // a team still shares one copy: the mate who follows is drawn into the leader's copy
                var team = new Team(991, leader);
                team.Members.Add(mate);
                teamProperty.SetValue(leader, team);
                teamProperty.SetValue(mate, team);
                maya.DailyEntries = daily;
                Assert.True(instances.Admit(leader, maya.Floors[0]), "a team was refused");
                int teamCopy = instances.CopyFor(leader, maya.Floors[0]);
                mate.SetVocationLevel(120);
                Assert.True(instances.Admit(mate, maya.Floors[0]), "the mate was refused");
                Assert.Equal(teamCopy, instances.CopyFor(mate, maya.Floors[0]));
            }
        }
        finally
        {
            lock (Context.World.Sync)
            {
                maya.DailyEntries = daily;
                teamProperty.SetValue(leader, null);
                teamProperty.SetValue(mate, null);
            }
        }
    }

    /// <summary>Soldier96 rc8 INST-01: the 0.70 "old copy" instances (ebooktask [EB040701]-[EB040705]) are entered through the
    /// portal beside their quest NPC (map2 world pins oldcopy*), with the entry rules; the old open entrance still leads into
    /// the shared dungeon.</summary>
    [Client070InstallFact]
    public async Task Old_copy_instances_open_through_their_portal_with_the_entry_rules()
    {
        using GameClient a = await JoinAsync("itcreteportala");
        using GameClient b = await JoinAsync("itcreteportalb");
        PropertyInfo teamProperty = typeof(ClientSession).GetProperty(nameof(ClientSession.Team))!;
        var instances = InstanceDirectory.Of(Context);
        SceneLinkData links = SceneLinks.Load(Context.Settings);
        foreach ((string key, string giver) in new[] { ("mallorca", "Sandy"), ("crete", "Samaris"), ("madagascar", "Paul"), ("tajmahal", "Larry"), ("mausoleum", "Juice") })
        {
            InstanceDefinition definition = instances.Data.Find(key)!;
            Assert.True(definition.SharedFloors && !definition.TeamRequired, key);
            SceneLink portal = Assert.Single(links.Links, l => l.Instance == key);
            Assert.Equal(definition.Floors[0], portal.TargetScene);
            Assert.True(portal.HasObject, key + " portal has no door object");
            NpcDefinition npc = Assert.Single(Context.Data.Npcs.Values, n => n.Name == giver && n.Scene == portal.Scene);
            Assert.True(portal.DistanceTo(npc.X, npc.Z) < 8f, $"{giver} stands {portal.DistanceTo(npc.X, npc.Z):0} m from the {key} portal");
        }
        InstanceDefinition crete = instances.Data.Find("crete")!;
        ClientSession leader, mate;
        lock (Context.World.Sync)
        {
            leader = Session(a);
            mate = Session(b);
            leader.SetVocationLevel(20);
            // the old open entrance (no portal): the shared dungeon, no team needed
            Assert.True(instances.Admit(leader, crete.Floors[0]));
            Assert.Equal(0, instances.CopyFor(leader, crete.Floors[0]));
            // the portal: entry rules (the level window; a team is not needed since rc10)
            Assert.Equal(0, leader.InstanceEntriesToday(crete.Key));
        }
        try
        {
            lock (Context.World.Sync)
            {
                var team = new Team(992, leader);
                team.Members.Add(mate);
                teamProperty.SetValue(leader, team);
                teamProperty.SetValue(mate, team);
                // no upper level: high captains may come back (owner 2026-12-29)
                leader.SetVocationLevel(120);
                Assert.Equal("", instances.Data.Instances.Where(i => i.MaxLevel > 0).Select(i => i.Key).FirstOrDefault() ?? "");
                Assert.True(instances.Admit(leader, crete.Floors[0], "crete"), "a team was refused");
                Assert.Equal(1, leader.InstanceEntriesToday(crete.Key));
                leader.Travel(crete.Floors[0]);
            }
            Assert.True(await a.PumpUntilAsync(() => { lock (Context.World.Sync) return leader.Copy != 0; }, Wait), "not in a copy");
        }
        finally
        {
            lock (Context.World.Sync)
            {
                if (leader.Copy != 0) instances.Age(instances.Copy(leader.Copy)!, crete.LifetimeMinutes + 10);
                instances.Tick();
                teamProperty.SetValue(leader, null);
                teamProperty.SetValue(mate, null);
            }
        }
    }

    /// <summary>Soldier96 2026-12-18 INST-02: an instance portal puts the party at the start of the first floor (where the
    /// open entrance beside it arrives), never at the stairs to the next floor (Crete Maze and the Imperial Mausoleum arrived
    /// where the 2nd floor's way back arrives).</summary>
    [Client070InstallFact]
    public void Instance_portals_arrive_at_the_start_of_the_first_floor()
    {
        // a server with a rooms folder of its own in the same process keeps its doors to itself (RoomTests ran first: failed here)
        EmulatorSettings other = EmulatorSettings.Load(TestEnvironment.RepositoryRoot, Path.Combine(TestEnvironment.RepositoryRoot, "config", "emulator.json"));
        other.World.RoomsFolder = Path.Combine("tests", "no-such-rooms");
        Assert.NotSame(SceneLinks.Load(Context.Settings), SceneLinks.Load(other));
        Assert.Same(SceneLinks.Load(Context.Settings), SceneLinks.Load(Context.Settings));
        // and its dungeons (RoomTests before GuideTests: the grey test dungeon stood in the guide's table of instances)
        Assert.NotSame(InstanceData.Load(Context.Settings, Context.Data.Scenes), InstanceData.Load(other, Context.Data.Scenes));
        Assert.Same(InstanceData.Load(Context.Settings, Context.Data.Scenes), InstanceData.Load(Context.Settings, Context.Data.Scenes));
        var instances = InstanceDirectory.Of(Context);
        SceneLinkData links = SceneLinks.Load(Context.Settings);
        int checkedPortals = 0;
        foreach (SceneLink portal in links.Links.Where(l => l.Instance.Length > 0))
        {
            InstanceDefinition definition = instances.Data.Find(portal.Instance)!;
            Assert.Equal(definition.Floors[0], portal.TargetScene);
            // INST-04: the 0.70 instance gate (effect\fuben), not the ordinary exit pillar
            // (the Pay House and the Star Well have a door of our own to be seen and clicked instead)
            if (portal.Model is not (4990028 or 4990029)) Assert.Equal(SceneLinks.InstancePortalModel, portal.Model);
            SceneLink? open = links.Links.FirstOrDefault(l => l.Instance.Length == 0 && l.Scene == portal.Scene && l.TargetScene == portal.TargetScene);
            if (open != null)
                Assert.True(MathF.Abs(open.TargetX - portal.TargetX) < 1f && MathF.Abs(open.TargetZ - portal.TargetZ) < 1f,
                    $"{portal.Name} arrives at ({portal.TargetX:0}, {portal.TargetZ:0}), the open entrance at ({open.TargetX:0}, {open.TargetZ:0})");
            if (definition.Floors.Count < 2) continue;
            foreach (SceneLink deeper in links.Links.Where(l => l.Scene == definition.Floors[0] && l.TargetScene == definition.Floors[1]))
            {
                float far = MathF.Sqrt((deeper.X - portal.TargetX) * (deeper.X - portal.TargetX) + (deeper.Z - portal.TargetZ) * (deeper.Z - portal.TargetZ));
                Assert.True(far > 30f, $"{portal.Name} arrives {far:0} m from the way to {definition.Floors[1]}");
            }
            checkedPortals++;
        }
        Assert.True(checkedPortals >= 2, "the Crete and Mausoleum portals were not checked");
    }

    /// <summary>Soldier96 2026-12-18 INST-03: leaving the team inside an instance copy puts the player out at the instance's
    /// way in (its portal); the team breaking up does the same for the one left.</summary>
    [Client070InstallFact]
    public async Task Leaving_the_team_inside_an_instance_puts_the_player_out_at_its_portal()
    {
        using GameClient a = await JoinAsync("itleaveteama");
        using GameClient b = await JoinAsync("itleaveteamb");
        PropertyInfo teamProperty = typeof(ClientSession).GetProperty(nameof(ClientSession.Team))!;
        var instances = InstanceDirectory.Of(Context);
        InstanceDefinition crete = instances.Data.Find("crete")!;
        SceneLink portal = SceneLinks.Load(Context.Settings).Links.Single(l => l.Instance == "crete");
        ClientSession leader, mate;
        lock (Context.World.Sync)
        {
            leader = Session(a);
            mate = Session(b);
            leader.SetVocationLevel(20);
            mate.SetVocationLevel(20);
            var team = new Team(993, leader);
            team.Members.Add(mate);
            teamProperty.SetValue(leader, team);
            teamProperty.SetValue(mate, team);
            Assert.True(instances.Admit(leader, crete.Floors[0], "crete"));
            leader.Travel(crete.Floors[0], new System.Numerics.Vector3(portal.TargetX, portal.TargetY, portal.TargetZ));
            Assert.True(instances.Admit(mate, crete.Floors[0], "crete"));
            mate.Travel(crete.Floors[0], new System.Numerics.Vector3(portal.TargetX, portal.TargetY, portal.TargetZ));
        }
        int copy = 0;
        try
        {
            Assert.True(await a.PumpUntilAsync(() => { lock (Context.World.Sync) return leader.Copy != 0 && mate.Copy == leader.Copy; }, Wait), "not in a copy");
            lock (Context.World.Sync)
            {
                copy = leader.Copy;
                TeamDirectory.Leave(mate);
            }
            Assert.True(await b.PumpUntilAsync(() => { lock (Context.World.Sync) return mate.Scene == crete.Entry && mate.InWorld; }, Wait), "the one who left stayed inside");
            Assert.True(await a.PumpUntilAsync(() => { lock (Context.World.Sync) return leader.Scene == crete.Entry && leader.InWorld; }, Wait), "the one left alone stayed inside");
            lock (Context.World.Sync)
            {
                Assert.Equal(0, mate.Copy);
                Assert.Equal(0, leader.Copy);
            }
            Assert.True(await b.PumpUntilAsync(() => b.World.SceneId == crete.Entry && portal.DistanceTo(b.World.Self.X, b.World.Self.Z) < 6f, Wait),
                $"put out {portal.DistanceTo(b.World.Self.X, b.World.Self.Z):0} m from the portal");
        }
        finally
        {
            lock (Context.World.Sync)
            {
                if (instances.Copy(copy) is { } open) instances.Age(open, crete.LifetimeMinutes + 10);
                instances.Tick();
                teamProperty.SetValue(leader, null);
                teamProperty.SetValue(mate, null);
            }
        }
    }

    /// <summary>Owner 2026-12-26, as in 0.70 and BBO: the doors of a maze's floors and the open entrance are ordinary gates 4000190;
    /// only the portal to a copy of its own is the instance gate 7000001 (effect\fuben).</summary>
    [Client070InstallFact]
    public async Task Only_the_portal_to_a_copy_is_drawn_as_the_instance_gate()
    {
        using GameClient a = await JoinAsync("itfubendoors");
        var instances = InstanceDirectory.Of(Context);
        InstanceDefinition crete = instances.Data.Find("crete")!;
        SceneLinkData links = SceneLinks.Load(Context.Settings);
        ClientSession player;
        lock (Context.World.Sync)
        {
            player = Session(a);
            Assert.True(instances.Admit(player, crete.Floors[0]));
            player.Travel(crete.Floors[0]);
        }
        var floorDoors = links.InScene(crete.Floors[0]).Where(l => !l.HasObject && l.TargetScene > 0 && !l.Sail).Select(l => l.Id).ToHashSet();
        Assert.True(floorDoors.Count >= 2, "the 1st floor of the Crete Maze has no exits");
        Assert.True(await a.PumpUntilAsync(() => a.World.SceneId == crete.Floors[0]
            && floorDoors.All(id => a.World.Entities.TryGetValue(id, out var door) && door.Kind == ObjectKind.Door), Wait), "the floor's doors did not arrive");
        Assert.All(floorDoors, id => Assert.Equal(links.GateModel, a.World.Entities[id].Model));
        lock (Context.World.Sync) player.Travel(crete.Entry);
        int open = links.InScene(crete.Entry).First(l => !l.HasObject && l.TargetScene > 0 && !l.Sail && l.Instance.Length == 0 && instances.Data.Of(l.TargetScene) != null).Id;
        int portal = links.InScene(crete.Entry).First(l => l.Instance == "crete").Id;
        Assert.True(await a.PumpUntilAsync(() => a.World.SceneId == crete.Entry && a.World.Entities.ContainsKey(open) && a.World.Entities.ContainsKey(portal), Wait), "the doors of the maze did not arrive");
        Assert.Equal(links.GateModel, a.World.Entities[open].Model);
        Assert.Equal(SceneLinks.InstancePortalModel, a.World.Entities[portal].Model);
    }
}
