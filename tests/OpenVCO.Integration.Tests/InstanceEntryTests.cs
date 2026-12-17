using System.Reflection;
using OpenVCO.Client;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Instance entry rules (BUGS.md "Context only", NichtGlurak: on an old emulator players entered team instances alone and
/// used up no daily entry). The 0.70 Ebook lists "team state" among the Mayan instance's entry requirements (ebooktask.ini
/// EB040706); entries are counted per day and refused past DailyEntries.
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
    public async Task The_Mayan_instance_needs_a_team_and_counts_daily_entries()
    {
        using GameClient a = await JoinAsync("itmayateama");
        using GameClient b = await JoinAsync("itmayateamb");
        PropertyInfo teamProperty = typeof(ClientSession).GetProperty(nameof(ClientSession.Team))!;
        var instances = InstanceDirectory.Of(Context);
        InstanceDefinition maya = instances.Data.Find("maya")!;
        Assert.True(maya.TeamRequired);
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
                // alone: refused, and neither the map nor an entry is used up
                Assert.False(instances.Admit(leader, maya.Floors[0]));
                Assert.Equal(2, leader.OwnedAnywhereOf(maya.EntryItem));
                Assert.Equal(0, leader.InstanceEntriesToday(maya.Key));
                var team = new Team(991, leader);
                team.Members.Add(mate);
                teamProperty.SetValue(leader, team);
                teamProperty.SetValue(mate, team);
                Assert.True(instances.Admit(leader, maya.Floors[0]), "a team was refused");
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
            Assert.True(definition.SharedFloors && definition.TeamRequired, key);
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
            // the portal: entry rules (team state)
            Assert.False(instances.Admit(leader, crete.Floors[0], "crete"), "a lone player entered the Crete instance");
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
                leader.SetVocationLevel(crete.MaxLevel + 1);
                Assert.False(instances.Admit(leader, crete.Floors[0], "crete"), "over the level window");
                leader.SetVocationLevel(20);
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
}
