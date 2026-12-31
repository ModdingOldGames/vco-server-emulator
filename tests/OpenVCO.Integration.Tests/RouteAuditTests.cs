using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Every route the client can be sent on (owner, round 1229: "every automatic route and marker"): the people, hunts and crosses the
/// server puts into the Voyage Log of every quest, every person of the world, every treasure's cross, the bounty targets and the
/// masters of the expeditions. For each: is there a way from Athens and from the nearest city, does the walk in the last scene
/// from each way in end near enough to do there what the route is for, and is it the right one when names repeat. The atlas is
/// the client's (WorldAtlas over data/game), the walk the client's Navigator. VCO_WRITE_QUEST_AUDIT=1 writes
/// docs/quest-audit-routes.csv.
/// </summary>
[Collection("server")]
public sealed class RouteAuditTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const int Athens = 1024001;
    private sealed record Finding(string Kind, string Id, string Name, int Scene, string Grade, string Detail);
    private readonly List<Finding> _findings = [];
    private readonly Dictionary<int, (NavGrid? Grid, List<(float X, float Z)> Starts)> _ground = [];
    private readonly Dictionary<(int, float, float), float> _walks = [];
    private WorldAtlas _atlas = null!;
    private ServerContext Context => fixture.Server!.Context;

    private static readonly Dictionary<string, int> Grades = new() { ["stop"] = 0, ["hard"] = 1, ["note"] = 2 };

    private (NavGrid? Grid, List<(float X, float Z)> Starts) Ground(int scene)
    {
        if (_ground.TryGetValue(scene, out var known)) return known;
        // a story's room is walked with its inner doors open: opening them is the task
        NavGrid? grid = Rooms.Get(scene) is { } room ? NavGrid.FromRoom(room, []) : SceneNavigation.ForMovement(TestEnvironment.ClientPath, scene, false);
        // the ways in by foot, from the harbour, the gates and the doors
        var entries = SceneLinks.Load(Context.Settings).Links.Where(l => l.TargetScene == scene && (l.TargetX != 0 || l.TargetZ != 0)).Select(l => (X: l.TargetX, Z: l.TargetZ)).ToList();
        if (entries.Count == 0 && _atlas.Scenes.TryGetValue(scene, out AtlasScene? s)) entries.Add((s.SpawnX, s.SpawnZ));
        var starts = grid == null ? [] : entries.Select(e => grid.NearestWalkable(e.X, e.Z, 40)).OfType<(float X, float Z)>().Distinct().ToList();
        return _ground[scene] = (grid, starts);
    }

    /// <summary>How near the walk to a spot ends, from the way in from which it ends farthest; null where nothing bounds the walk.</summary>
    private float? WalkEnds(int scene, float x, float z)
    {
        (NavGrid? grid, var starts) = Ground(scene);
        if (grid == null || starts.Count == 0) return null;
        (float ox, float oz) = Navigator.OutsideExits(_atlas, scene, x, z);
        if (_walks.TryGetValue((scene, x, z), out float known)) return known;
        float worst = 0;
        foreach (var start in starts)
        {
            (float gx, float gz) = Navigator.Beside(grid, start.X, start.Z, ox, oz);
            var path = grid.FindPath(start.X, start.Z, gx, gz);
            (float X, float Z) end = path is { Count: > 0 } ? path[^1] : start;
            if (path != null && QuestAudit.Far(end.X, end.Z, gx, gz) < 3f) end = (gx, gz);
            worst = Math.Max(worst, path == null ? float.MaxValue : QuestAudit.Far(end.X, end.Z, x, z));
        }
        return _walks[(scene, x, z)] = worst;
    }

    /// <summary>Checks one route; reach: how near one has to stand.</summary>
    private void Check(string kind, string id, string name, int scene, float x, float z, float reach, int from = Athens)
    {
        SceneKind there = _atlas.KindOf(scene);
        // a guild's colony is entered by its manager, a copy (a dungeon of one's own, a battlefield) by its gate
        bool colony = scene / 100_000 == 17;
        if (!colony && _atlas.Route(from, scene) == null)
        {
            string how = SceneLinks.Load(Context.Settings).Links.Any(l => l.TargetScene == scene) ? "the server has a door there that the client's atlas does not know"
                : "no door leads there" + (there == SceneKind.Instance ? " (an instance: its keeper lets one in)" : "");
            _findings.Add(new(kind, id, name, scene, how.StartsWith("the server", StringComparison.Ordinal) ? "stop" : "note", $"no way from {_atlas.NameOf(from)} to {_atlas.NameOf(scene)}: {how}"));
            return;
        }
        if (WorldAtlas.IsSeaKind(there) && !RoomFile.IsRoom(scene)) return;
        if (WalkEnds(scene, x, z) is { } gap && gap > reach)
            _findings.Add(new(kind, id, name, scene, gap == float.MaxValue || gap > reach + 3 ? "stop" : "hard", $"in {_atlas.NameOf(scene)} the walk to {x:0.0}, {z:0.0} ends {(gap == float.MaxValue ? "nowhere" : $"{gap:0.0} m from it")}; {reach:0.0} m is near enough"));
    }

    [Client070InstallFact]
    public async Task Every_automatic_route_leads_to_where_the_thing_happens()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        _atlas = WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"));
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "routeaudit", Password = "secret", ClientVersion = ProtocolVersion.V070 });
        await client.JoinAsync("routeaudit");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        int routes = 0;
        lock (Context.World.Sync)
        {
            ClientSession session = Context.World.FindPlayer("routeaudit")!;
            GameData data = Context.Data;
            float dig = TreasureBook.For(Context.Settings).Rules.DigRadius - 0.5f; // he stops within half a metre of the spot
            const float talk = ClientSession.TalkReach - 1f, hunt = 12f; // the server lets one talk from 6 m
            bool encounters = Context.Settings.SeaCombat.Encounters, levels = Context.Settings.SeaCombat.EnforceInstanceLevels;
            // as the game ships it, and for a captain who may enter every sea battle
            (Context.Settings.SeaCombat.Encounters, Context.Settings.SeaCombat.EnforceInstanceLevels) = (true, false);

            // ---- the Voyage Log: exactly what the server sends for each open quest
            QuestBook book = QuestBook.For(Context.Settings);
            MethodInfo task = typeof(ClientSession).GetMethod("JournalTask", BindingFlags.Instance | BindingFlags.NonPublic)!;
            MethodInfo journal = typeof(ClientSession).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).First(m => m.Name == "QuestJournalText" && m.GetParameters().Length == 1);
            foreach (QuestDefinition q in book.Quests.Where(q => !book.IsHidden(q.Id)).OrderBy(q => q.Id))
            {
                JsonElement sent = JsonSerializer.SerializeToElement(task.Invoke(session, [q, new QuestProgress { Id = q.Id }]));
                string prose = (string)journal.Invoke(session, [q])!;
                var contacts = sent.GetProperty("Contacts").EnumerateArray().Select(c => (Id: c.GetProperty("Id").GetInt32(), Name: c.GetProperty("Name").GetString()!, Said: c.GetProperty("Said").GetString()!, Named: c.GetProperty("Named").GetBoolean())).ToList();
                foreach (var c in contacts)
                {
                    routes++;
                    NpcDefinition npc = data.Npcs[c.Id];
                    Check("quest person", q.Id.ToString(), $"{q.Name}: {npc.Label}", npc.Scene, npc.X, npc.Z, talk);
                    if (c.Id != q.Giver && c.Id != q.ReturnTo && c.Id != q.Target && q.Hear.All(who => who.Npc != c.Id) && !(ProseNames.Searchable(npc) && ProseNames.Names(prose, npc)))
                        _findings.Add(new("quest person", q.Id.ToString(), $"{q.Name}: {npc.Label}", npc.Scene, "stop", $"\"{c.Name}\" in the text is no person; the link leads to one of that name in {_atlas.NameOf(npc.Scene)}"));
                }
                foreach (var twice in contacts.GroupBy(c => c.Said, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
                    _findings.Add(new("quest person", q.Id.ToString(), q.Name, data.Npcs[twice.First().Id].Scene, "hard", $"{twice.Count()} people are called \"{twice.Key}\": {string.Join(" and ", twice.Select(c => $"{c.Id} in {_atlas.NameOf(data.Npcs[c.Id].Scene)}"))}; the link leads to the first"));
                foreach (JsonElement h in sent.GetProperty("Hunts").EnumerateArray())
                {
                    string name = h.GetProperty("Name").GetString()!;
                    var spots = h.GetProperty("Spots").EnumerateArray().Select(s => (Scene: s.GetProperty("Scene").GetInt32(), X: s.GetProperty("X").GetSingle(), Z: s.GetProperty("Z").GetSingle())).ToList();
                    if (spots.Count == 0) _findings.Add(new("quest hunt", q.Id.ToString(), $"{q.Name}: {name}", 0, "stop", "the tracker has no place for it"));
                    // the client takes the nearest of them: each must do, one a scene and target is looked at
                    bool any = spots.Any(s => _atlas.Route(Athens, s.Scene) != null);
                    foreach (var spot in spots.Where(s => !any || _atlas.Route(Athens, s.Scene) != null).GroupBy(s => s.Scene).Select(g => g.First()))
                    {
                        routes++;
                        Check(q.Kind == QuestKind.Dig ? "quest cross" : "quest hunt", q.Id.ToString(), $"{q.Name}: {name}", spot.Scene, spot.X, spot.Z, q.Kind == QuestKind.Dig ? dig : hunt);
                    }
                }
            }

            (Context.Settings.SeaCombat.Encounters, Context.Settings.SeaCombat.EnforceInstanceLevels) = (encounters, levels);

            // ---- every person: the list of people, the book of places, the companies, the masters of the expeditions
            foreach (NpcDefinition npc in data.Npcs.Values.Where(n => n.Hidden.Length == 0 && n.Event.Length == 0 && n.Board.Length == 0).OrderBy(n => n.Id))
            {
                routes++;
                string kind = npc.Id / 1000 == 898 ? "company person" : npc.Name == "Overland Waymaster" ? "expedition master" : "person";
                Check(kind, npc.Id.ToString(), npc.Label, npc.Scene, npc.X, npc.Z, talk);
            }

            // ---- every treasure's cross
            foreach (TreasureSpot spot in TreasureBook.For(Context.Settings).Spots.Values.OrderBy(s => s.Id))
            {
                routes++;
                Check("treasure", spot.Id.ToString(), spot.Treasure, spot.Scene, spot.X, spot.Z, dig);
            }

            // ---- the bounty boards: a week's sheets of each city at four levels
            var bounties = BountyDirectory.Of(Context);
            foreach (NpcDefinition board in data.Npcs.Values.Where(n => n.Board == BountyBoards.Combat).OrderBy(n => n.Id))
            {
                routes++;
                Check("board", board.Id.ToString(), board.Label, board.Scene, board.X, board.Z, talk);
                foreach (int level in new[] { 5, 20, 50, 90 })
                    foreach (var haunt in bounties.HauntsFor(board.Scene, level).Take(24).GroupBy(h => h.Ground.Scene).Select(g => g.First()))
                    {
                        routes++;
                        MonsterDefinition home = haunt.Homes[0];
                        Check("bounty", board.Scene.ToString(), haunt.Kin.Name, home.Scene, home.X, home.Z, hunt, board.Scene);
                    }
            }
        }
        var findings = _findings.Distinct().OrderBy(f => Grades[f.Grade]).ThenBy(f => f.Kind, StringComparer.Ordinal).ThenBy(f => f.Scene).ThenBy(f => f.Id, StringComparer.Ordinal).ToList();
        output.WriteLine($"{routes} routes; " + string.Join(", ", findings.GroupBy(f => (f.Grade, f.Kind)).Select(g => $"{g.Key.Grade} {g.Key.Kind} {g.Count()}")));
        if (Environment.GetEnvironmentVariable("VCO_WRITE_QUEST_AUDIT") == "1")
        {
            static string Cell(string s) => s.IndexOfAny([',', '"', '\n']) < 0 ? s : "\"" + s.Replace("\"", "\"\"") + "\"";
            var text = new StringBuilder("kind,id,name,scene,grade,detail\n");
            foreach (Finding f in findings) text.Append($"{f.Kind},{f.Id},{Cell(f.Name)},{f.Scene},{f.Grade},{Cell(f.Detail)}\n");
            File.WriteAllText(Path.Combine(TestEnvironment.RepositoryRoot, "docs", "quest-audit-routes.csv"), text.ToString());
            QuestAudit.WriteReport(TestEnvironment.RepositoryRoot);
        }
        Assert.True(routes > 3000, $"only {routes} routes looked at");
        var broken = findings.Where(f => f.Grade != "note").Select(f => $"{f.Kind} {f.Id} {f.Name}: {f.Detail}").ToList();
        Assert.True(broken.Count == 0, $"{broken.Count} routes do not lead to where the thing happens:\n" + string.Join("\n", broken));
    }
}
