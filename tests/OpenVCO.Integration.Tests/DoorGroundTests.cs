using System.Text.RegularExpressions;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Data.Codex;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Every door and passage of every map, ours and the original's, leads onto ground [player report 2027-01-01: one of two gates in
/// Genoa Suburb ended in the middle of the sea]. Doors that open on a click (radius 0) count too: the older checks left them out.
/// </summary>
[Collection("server")]
public sealed class DoorGroundTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private GameData Data => fixture.Server!.Context.Data;
    private SceneLinkData Links => SceneLinks.Load(fixture.Server!.Settings);

    private bool Sailed(int scene) => !RoomFile.IsRoom(scene) && Data.Scenes.IsSea(scene);

    private static float Distance(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    [Client070InstallFact]
    public void Every_door_leads_onto_ground_and_bears_a_name()
    {
        var faults = new List<string>();
        int seen = 0;
        foreach (SceneLink link in Links.Links.Where(l => l.TargetScene > 0).OrderBy(l => l.Id))
        {
            string who = FormattableString.Invariant($"{link.Id} {link.Scene} -> {link.TargetScene} '{link.Name}' ({link.TargetX}, {link.TargetY}, {link.TargetZ})");
            if (Regex.IsMatch(link.Name, @"Instance \d|^To Scene \d|Unknown")) faults.Add(who + ": the sign names no place");
            foreach (int scene in new[] { link.Scene, link.TargetScene })
                if (!Data.Scenes.Exists(scene) && !SceneStandIns.IsStandIn(scene)) faults.Add($"{who}: no scene {scene}");
            if (!Sailed(link.Scene) && MonsterGround.Of(fixture.Server!.Settings, link.Scene) == null && NoPatch(link.Scene)) faults.Add($"{who}: stands in a map without ground");
            if (Sailed(link.TargetScene)) continue;
            seen++;
            if (!RoomFile.IsRoom(link.TargetScene) && !SceneStandIns.IsStandIn(link.TargetScene) && NoPatch(link.TargetScene)) { faults.Add(who + ": the map has no ground"); continue; }
            if (MonsterGround.Of(fixture.Server!.Settings, link.TargetScene) is not { } ground)
            {
                output.WriteLine($"{who}: a walk patch at water level only");
                continue;
            }
            if (ground.Grid.NearestWalkable(link.TargetX, link.TargetZ, 2) is not { } open || Distance(open.X, open.Z, link.TargetX, link.TargetZ) > 2f) faults.Add(who + ": off the ground");
            else if (ground.FloorAt(open.X, open.Z) is { } floor && MathF.Abs(floor - link.TargetY) > 3f) output.WriteLine(FormattableString.Invariant($"{who}: floor at {floor:0.0}"));
            if (link.TargetX == 0 && link.TargetZ == 0) output.WriteLine($"{who}: arrival at the origin");
        }
        output.WriteLine($"{seen} ways onto land");
        Assert.True(seen > 350, $"only {seen} ways onto land");
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    /// <summary>No walk patch. A .path file alone is no floor: the client still has one for 1032020, but no model.</summary>
    private bool NoPatch(int scene) => NavGridCache.Get(fixture.Server!.Settings.ResourcePath, scene) is not { OpenCells: > 0, Source: not "path" };

    /// <summary>Two doors to one place stand apart, unless one opens a team's own copy (the ordinary way in and the instance's portal).</summary>
    [Client070InstallFact]
    public void No_two_doors_to_the_same_place_stand_side_by_side()
    {
        var faults = new List<string>();
        foreach (var twins in Links.Links.Where(l => !l.Sail && !Sailed(l.Scene)).GroupBy(l => (l.Scene, l.TargetScene, l.Instance)))
        {
            SceneLink[] here = twins.ToArray();
            for (int i = 0; i < here.Length; i++)
                for (int k = i + 1; k < here.Length; k++)
                    if (Distance(here[i].X, here[i].Z, here[k].X, here[k].Z) is < 15f and var gap) faults.Add(FormattableString.Invariant($"{twins.Key}: {here[i].Id} and {here[k].Id} are {gap:0.0} m apart"));
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    /// <summary>The maps nobody can enter (four without a model, the harbour of the login, a copy of a coast): no door, no page in the handbook, no way for the bots; who is saved there or sent there stands
    /// outside the old door and can walk on.</summary>
    [Client070InstallFact]
    public async Task Nobody_is_left_in_a_map_that_cannot_be_entered()
    {
        const string account = "itgroundless";
        WorldAtlas atlas = WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"), OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.V070));
        CodexBook book = CodexBook.Wait(fixture.Server!.Context, TimeSpan.FromSeconds(60));
        (await JoinAsync(account)).Dispose();
        foreach ((int scene, var outside) in SceneLinks.Closed)
        {
            Assert.Equal(scene is not (1001000 or 1058022), NoPatch(scene));
            Assert.DoesNotContain(scene.ToString(), book.Ids("scene"));
            Assert.DoesNotContain(Links.Links, l => l.Scene == scene || l.TargetScene == scene);
            Assert.Null(atlas.Route(outside.Scene, scene));
            Assert.DoesNotContain(Data.Npcs.Values, n => n.Scene == scene);
            Assert.DoesNotContain(Data.Monsters.Values, m => m.Scene == scene);
            // an old save
            Assert.True(await GoneAsync(account), "still in the world");
            var record = fixture.Server!.Context.Accounts.FindCharacter(account)!;
            lock (fixture.Server!.Context.World.Sync) (record.Scene, record.Position) = (scene, [0f, 0f, 0f]);
            using GameClient client = await JoinAsync(account);
            Stands($"saved in {scene}");
            // and by command
            client.Say("/go 1024001");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == 1024001, Wait), "not in Athens");
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
            client.Say("/go " + scene);
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == outside.Scene, Wait), $"/go {scene} ended in {client.World.SceneId}");
            await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(600));
            Stands($"/go {scene}");

            void Stands(string how)
            {
                lock (fixture.Server!.Context.World.Sync)
                {
                    var session = fixture.Server!.Context.World.FindPlayer("Itgroundless")!;
                    (float x, float z) = session.Mover!.Now();
                    Assert.True(session.Scene == outside.Scene && Distance(x, z, outside.X, outside.Z) < 2f, FormattableString.Invariant($"{how}: stands in {session.Scene} at ({x}, {z})"));
                    SpawnGround ground = MonsterGround.Of(fixture.Server!.Settings, outside.Scene)!;
                    Assert.True(ground.Grid.NearestWalkable(x, z, 1) != null && ground.Reachable(x, z), $"{how}: no open ground");
                    output.WriteLine(FormattableString.Invariant($"{how}: {session.Scene} ({x}, {z})"));
                }
            }
        }
    }

    /// <summary>Nothing asks for a place nobody can reach: no data of ours names a closed map, and the achievements that count places
    /// count no more of them than a captain can walk or sail to from Athens.</summary>
    [Client070InstallFact]
    public void Nothing_asks_for_a_place_that_cannot_be_reached()
    {
        string game = Path.Combine(TestEnvironment.RepositoryRoot, "data", "game");
        var closed = new Regex(@"(?<!\d)(" + string.Join('|', SceneLinks.Closed.Keys) + @")(?!\d)");
        var faults = Directory.EnumerateFiles(game, "*.json", SearchOption.AllDirectories)
            .Where(f => !f.Contains("generated-121") && !f.Contains("research") && Path.GetFileName(f) is not ("scenes.json" or "summary.json"))
            .Where(f => closed.IsMatch(File.ReadAllText(f))).Select(f => $"{f} names a closed map").ToList();
        var ways = Links.Links.Where(l => l.TargetScene > 0).SelectMany(l => l.Sail ? new[] { (l.Scene, l.TargetScene), (l.TargetScene, l.Scene) } : [(l.Scene, l.TargetScene)])
            .ToLookup(w => w.Item1, w => w.Item2);
        var reached = new HashSet<int> { 1024001 };
        var open = new Queue<int>(reached);
        while (open.TryDequeue(out int at)) foreach (int next in ways[at]) if (reached.Add(next)) open.Enqueue(next);
        AchievementMeasures measures = fixture.Server!.Context.Achievements;
        int asked = 0;
        foreach (Match place in Regex.Matches(File.ReadAllText(Path.Combine(game, "achievements.json")), "\"Measure\": \"places:(\\w+)\".*?\"Steps\": \\[(.*?)\\]", RegexOptions.Singleline))
        {
            string kind = place.Groups[1].Value;
            int goal = Regex.Matches(place.Groups[2].Value, "\"Goal\": (\\d+)").Max(m => int.Parse(m.Groups[1].Value));
            int there = reached.Count(s => s / 1000 is not (>= 1701 and <= 1704) && (kind == "tavern" ? s % 1000 == 4 && measures.KindOf(s) == "interior" : measures.KindOf(s) == kind));
            output.WriteLine($"{kind}: {goal} asked, {there} can be reached");
            asked++;
            if (goal > there) faults.Add($"{kind}: {goal} asked, only {there} can be reached");
        }
        Assert.Equal(4, asked);
        CodexBook book = CodexBook.Wait(fixture.Server!.Context, TimeSpan.FromSeconds(60));
        // a page without a door: only where the server takes a captain (prison, wedding, arenas, colonies, battles at sea, practice deck, storm)
        static bool Taken(int s) => s is 1024005 or 1099006 or 1602400 or 1602401 or 1900001 or 1900002 or 1900003 || s / 1000 is >= 1701 and <= 1704;
        faults.AddRange(book.Ids("scene").Where(id => int.TryParse(id, out int s) && !reached.Contains(s) && !Taken(s)).Select(id => $"handbook page of {id} {book.Hit("scene", id)!.Name}, where nobody can go"));
        Assert.All(new[] { 1024005, 1602401, 1701001, 1024001 }, s => Assert.Contains(s.ToString(), book.Ids("scene")));
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    private async Task<bool> GoneAsync(string account)
    {
        for (int i = 0; i < 100; i++)
        {
            lock (fixture.Server!.Context.World.Sync)
                if (fixture.Server!.Context.World.FindPlayer(account[..1].ToUpperInvariant() + account[1..]) == null) return true;
            await Task.Delay(100);
        }
        return false;
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account[..1].ToUpperInvariant() + account[1..]);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }
}
