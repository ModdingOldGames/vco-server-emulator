using System.Numerics;
using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

[Collection("server")]
/// <summary>
/// Crete Maze team isolation (docs/research/bbo-combat-instances-rea.md; adapted from the REA package's loopback test
/// BBO-REA-Stats/combat-instances/CreteIsolationTests.cs): two teams entering by the instance portal 50571 get one copy
/// each of 1505005, an unaffiliated player entering by the ordinary Double-axed Labyrinth Entrance 50221 stays in the
/// shared floor, every entrant receives the same EnterScene body, nobody sees the other populations, and a floor boss
/// killed in one team's copy opens the stairs to 1505006 for that team only.
/// </summary>
public sealed class CreteIsolationTests(ServerFixture fixture)
{
    [Client070InstallFact]
    public async Task Two_teams_and_an_ordinary_entrance_use_one_scene_and_three_populations()
    {
        var context = fixture.Server!.Context;
        var world = context.World;
        var directory = InstanceDirectory.Of(context);
        var def = directory.Data.Find("crete")!;
        int floor = def.Floors[0];
        Assert.Equal(1505005, floor);
        var links = SceneLinks.Load(context.Settings).InScene(def.Entry);
        var portal = links.Single(link => link.Instance == "crete");
        var open = links.Single(link => link.TargetScene == floor && link.Instance == "");
        var clients = new List<GameClient>();
        var sessions = new List<ClientSession>();
        var trace = new List<object>();
        var teamProperty = typeof(ClientSession).GetProperty(nameof(ClientSession.Team))!;
        var timeout = TimeSpan.FromSeconds(18);
        // copies of Crete other tests of the shared server left open (still waiting out their empty timer) are not this test's
        HashSet<InstanceCopy> earlier;
        lock (world.Sync) earlier = directory.Copies.Where(c => c.Definition == def).ToHashSet();
        var relevant = new HashSet<ServerMsg> { ServerMsg.EnterScene, ServerMsg.LeaveScene, ServerMsg.CreateObject,
            ServerMsg.ObjectProperties, ServerMsg.PlaceObject, ServerMsg.ShowObject, ServerMsg.SceneState };
        try
        {
            for (int i = 0; i < 5; i++)
            {
                var name = new[] { "cretestone", "creteoak", "cretesun", "cretefern", "cretemoon" }[i];
                var client = new GameClient(new GameClientOptions { Host = "127.0.0.1",
                    ListPort = fixture.Server.ListPort, Account = name, Password = Guid.NewGuid().ToString("N")[..10] });
                clients.Add(client);
                await client.JoinAsync(name);
                Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, timeout));
                var door = i == 4 ? open : portal;
                lock (world.Sync)
                {
                    var s = world.Sessions.Single(x => x.InWorld && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                    sessions.Add(s);
                    s.SetVocationLevel(20);
                    // Set up proximity only. The actual transition below goes through a client click.
                    s.Travel(def.Entry, new Vector3(door.X, door.Y, door.Z));
                }
                Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == def.Entry &&
                    client.World.Entities.ContainsKey(door.Id), timeout), "entrance object missing");
            }
            lock (world.Sync)
            {
                foreach (int i in new[] { 0, 2 })
                {
                    var team = new Team(710+i, sessions[i]);
                    team.Members.Add(sessions[i+1]);
                    teamProperty.SetValue(sessions[i], team);
                    teamProperty.SetValue(sessions[i+1], team);
                }
            }
            // B enters between the leader and follower of A.
            foreach (int i in new[] { 0, 2, 1, 3, 4 })
            {
                var client = clients[i];
                var events = new List<ServerMsg>();
                byte[]? enter = null;
                void Observe(ServerMsg id, byte[] body)
                {
                    if (id == ServerMsg.LeaveScene) events.Clear();
                    if (id == ServerMsg.EnterScene) enter = body.ToArray();
                    if (relevant.Contains(id)) events.Add(id);
                }
                client.MessageReceived += Observe;
                client.Interact(i == 4 ? open.Id : portal.Id);
                Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == floor &&
                    events.Contains(ServerMsg.SceneState) && client.World.Self.MoveCount > 0, timeout), "floor missing");
                client.MessageReceived -= Observe;
                Assert.NotNull(enter);
                Assert.Equal(ServerPackets.EnterScene(floor), enter);
                var expected = new[] { ServerMsg.LeaveScene, ServerMsg.EnterScene, ServerMsg.CreateObject,
                    ServerMsg.ObjectProperties, ServerMsg.PlaceObject, ServerMsg.ShowObject, ServerMsg.SceneState };
                Assert.Equal(expected, events.Take(expected.Length).ToArray());
                client.Send(ClientPackets.SceneLoaded());
                lock (world.Sync)
                {
                    Assert.Equal(floor, sessions[i].Scene);
                    trace.Add(new { participant = new[] {"A1","A2","B1","B2","shared"}[i],
                        scene = floor, copy = sessions[i].Copy, enterBytes = enter.Length,
                        transition = events.Take(expected.Length).Select(x => $"0x{(int)x:X2}").ToArray() });
                }
            }
            Assert.Equal(5, trace.Count);
            // End-of-queue marker from the same server session, after all five have entered.
            int[] visiblePeers = new int[clients.Count];
            for (int i = 0; i < clients.Count; i++)
            {
                var client = clients[i];
                bool ready = false;
                client.SystemMessageReceived += msg => { if (msg.Text.Contains("roster-ready")) ready = true; };
                lock (world.Sync) sessions[i].SystemMessage("roster-ready");
                Assert.True(await client.PumpUntilAsync(() => ready, timeout), "missing roster marker");
                var expected = i == 4 ? Array.Empty<int>() : new[] { sessions[i ^ 1].ObjectId };
                var actual = client.World.Players.Where(p => p.Visible).Select(p => p.Id).ToArray();
                Assert.Equal(expected, actual);
                visiblePeers[i] = actual.Length;
            }
            var stairs = SceneLinks.Load(context.Settings).InScene(floor).Single(l => l.TargetScene == def.Floors[1]);
            int a, b;
            lock (world.Sync)
            {
                a = sessions[0].Copy;
                b = sessions[2].Copy;
                Assert.True(a > 0 && b > 0 && a != b);
                Assert.Equal(a, sessions[1].Copy);
                Assert.Equal(b, sessions[3].Copy);
                Assert.Equal(0, sessions[4].Copy);
                Assert.Equal(2, world.InScene(floor, a).Count());
                Assert.Equal(2, world.InScene(floor, b).Count());
                Assert.Single(world.InScene(floor, 0));
                Assert.Equal(2, directory.Copies.Count(c => c.Definition == def && !earlier.Contains(c)));
                var boss = directory.BossOf(floor)!;
                Assert.NotNull(boss);
                Assert.False(world.Monster(boss, a).Dead);
                Assert.False(directory.Admit(sessions[0], def.Floors[1]));
                // A fixture change isolates the scope of the death flag from combat randomness.
                world.Monster(boss, a).Dead = true;
                Assert.True(world.Monster(boss, sessions[1].Copy).Dead);
                Assert.False(world.Monster(boss, b).Dead);
                Assert.False(world.Monster(boss, 0).Dead);
                foreach (int i in new[] { 0, 1, 2 }) sessions[i].TeleportTo(stairs.X, stairs.Z);
            }
            bool refused = false;
            clients[2].SystemMessageReceived += msg => { if (msg.Text.Contains("way on is barred")) refused = true; };
            clients[2].Interact(stairs.Id);
            Assert.True(await clients[2].PumpUntilAsync(() => refused, timeout), "B1 was not refused at the stairs");
            Assert.Equal(floor, clients[2].World.SceneId);
            foreach (int i in new[] { 0, 1 })
            {
                clients[i].Interact(stairs.Id);
                Assert.True(await clients[i].PumpUntilAsync(() => clients[i].World.SceneId == def.Floors[1] &&
                    clients[i].World.Self.MoveCount > 0, timeout), "floor two missing");
                clients[i].Send(ClientPackets.SceneLoaded());
            }
            lock (world.Sync)
            {
                Assert.Equal(a, sessions[0].Copy);
                Assert.Equal(a, sessions[1].Copy);
                Assert.Equal(b, sessions[2].Copy);
                Assert.Equal(2, world.InScene(def.Floors[1], a).Count());
                Assert.Equal(2, world.InScene(floor, b).Count());
                Assert.Single(world.InScene(floor, 0));
            }
        }
        finally
        {
            lock (world.Sync) foreach (var s in sessions) teamProperty.SetValue(s, null);
            foreach (var c in clients) c.Dispose();
        }
    }
}
