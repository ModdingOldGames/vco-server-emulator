using System.Globalization;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Navigation;
using OpenVCO.Protocol;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Exits stand where the 0.70 world chart (ini/window/map2) pins them, no two of them overlap, and a traveller arrives beside
/// the gate that leads back or beside the Docker (WORLD-04, players' report 2026-12-24: the pyramid entrance stood in a heap
/// of gates in the middle of Alexandria Suburb, 1,680 m from the pyramid).
/// </summary>
[Collection("server")]
public sealed class ExitPlacementTests
{
    private const int City = 1032001, Port = 1032002, Suburb = 1032999, Passage = 1032021, TopLevel = 1032022;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly ServerFixture _fixture;
    private readonly ITestOutputHelper _output;

    public ExitPlacementTests(ServerFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    private EmulatorSettings Settings => _fixture.Server!.Settings;
    private GameData Data => _fixture.Server!.Context.Data;
    private SceneLinkData Links => SceneLinks.Load(Settings);

    private bool IsLand(int scene) => scene / 1000 != 1000 && scene % 1000 != 3 && !Data.Scenes.IsSea(scene);

    private static float Distance(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    /// <summary>Doors that stand closer on purpose: the six hut doors of Hurricane Island (a click opens them, no circle to walk
    /// into) and the ways into the old Barcelona instances, which the 0.70 files place nowhere.</summary>
    private static readonly HashSet<int> CloseDoors = new() { 1601002, 1016999 };

    /// <summary>0.70's town map of Istanbul City leaves the southern gate out: it alone gets a ring of its own (ExitRings).</summary>
    [Client070InstallFact]
    public void Istanbuls_southern_gate_gets_the_ring_the_town_map_lacks()
    {
        const int city = 1026001, port = 1026002;
        IniSection map = IniFile.Load(Path.Combine(Settings.ResourcePath!, "ini", "window", "map", city + ".ini")).Global;
        var marks = Enumerable.Range(0, map.GetInt("mark_count", 0)).Select(i => (
            OpenVCO.Formats.Ui.ExitRings.IconOf(map.Get($"mark{i}.image") ?? "", (map.Get($"mark{i}.rect") ?? "0").Split(',').Select(v => int.Parse(v, CultureInfo.InvariantCulture)).ToArray()),
            map.GetFloat($"mark{i}.x", 0f), map.GetFloat($"mark{i}.y", 0f), "")).ToList();
        SceneLink[] gates = Links.InScene(city).Where(l => !l.Sail && l.TargetScene > 0).ToArray();
        var changes = OpenVCO.Formats.Ui.ExitRings.Arrange(marks, gates.Select(g => (g.X, g.Z, "")).ToList());
        // known by its place: the numbers of generated links move when one before them goes
        int gate = Assert.Single(gates, g => g.TargetScene == port && Math.Abs(g.X + 3.7f) < 0.1f && Math.Abs(g.Z - 20.2f) < 0.1f).Id;
        Assert.Equal(new[] { gate }, changes.Where(c => c.Mark < 0).Select(c => gates[c.Gate].Id));
    }

    [Client070InstallFact]
    public void No_two_portals_of_a_scene_overlap()
    {
        var faults = new List<string>();
        foreach (var scene in Links.Links.Where(l => !l.Sail && IsLand(l.Scene) && l.Radius > 0f && !CloseDoors.Contains(l.Scene)).GroupBy(l => l.Scene))
        {
            SceneLink[] here = scene.ToArray();
            for (int i = 0; i < here.Length; i++)
                for (int k = i + 1; k < here.Length; k++)
                {
                    float gap = Distance(here[i].X, here[i].Z, here[k].X, here[k].Z);
                    if (gap < here[i].Radius + here[k].Radius)
                        faults.Add($"{scene.Key}: {here[i].Id} '{here[i].Name}' and {here[k].Id} '{here[k].Name}' are {gap:0.0} m apart");
                }
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Client070InstallFact]
    public void Who_comes_from_the_sea_lands_beside_the_Docker()
    {
        var faults = new List<string>();
        int ports = 0;
        foreach (var port in Links.Links.Where(l => !l.Sail && l.TargetScene > 0 && IsLand(l.TargetScene) && Data.Scenes.IsSea(l.Scene)
                     // sailing in: from the high seas or the port's own offshore (not the way out of a colony or a prologue scene)
                     && (l.Scene / 1000 == 1000 || l.Scene / 1000 == l.TargetScene / 1000)).GroupBy(l => l.TargetScene).OrderBy(g => g.Key))
        {
            if (Data.Npcs.Values.FirstOrDefault(n => n.Scene == port.Key && n.Name == "Docker") is not { } docker) continue;
            ports++;
            foreach (SceneLink ashore in port)
            {
                float gap = Distance(ashore.TargetX, ashore.TargetZ, docker.X, docker.Z);
                _output.WriteLine(FormattableString.Invariant($"{port.Key} {ashore.Id}: lands ({ashore.TargetX}, {ashore.TargetZ}), Docker ({docker.X}, {docker.Z}), {gap:0.0} m"));
                if (gap is < 1f or > 10f) faults.Add($"{port.Key} {ashore.Id} '{ashore.Name}': {gap:0.0} m from the Docker");
            }
            foreach (SceneLink berth in Links.InScene(port.Key).Where(l => l.Sail))
                if (Distance(berth.X, berth.Z, docker.X, docker.Z) is > 10f and var off) faults.Add($"{port.Key} berth {berth.Id}: {off:0.0} m from the Docker");
        }
        Assert.True(ports > 35, $"only {ports} ports");
        // the Docker of Crete stands at his 0.70 pin (map2/1505002.ini), not on the cliff path 40 m further on
        Assert.Contains(Data.Npcs.Values, n => n.Scene == 1505002 && n.Name == "Docker" && Distance(n.X, n.Z, 38.3f, 18.16f) < 2f);
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Client070InstallFact]
    public void Exits_stand_at_their_pins_on_the_070_world_charts()
    {
        foreach ((int scene, int target, string pin) in new[]
                 {
                     (Suburb, Passage, "IDName00006208"), (Suburb, Port, "IDName00006205"), (Passage, Suburb, "IDName00006209"), (TopLevel, Passage, "IDName00006211"),
                     (1038020, 1038002, "IDName00006234"),
                     // pins that bear the bare name of the place; the BBO server has its doors there too (docs/research/bbo-exits.csv)
                     (1041002, 1041999, "IDName00005970"), (1056002, 1056020, "IDName00006026"), (1056020, 1056002, "IDName00006021"),
                     // town-map marks 8 to 12 m from their pin
                     (1043002, 1043999, "IDName00005977"), (1505002, 1505999, "IDName00006287"), (1505999, 1505002, "IDName00006288"),
                 })
        {
            (float x, float z) = Pin(scene, pin);
            SceneLink exit = Assert.Single(Links.InScene(scene), l => l.TargetScene == target && !l.Sail);
            Assert.True(Distance(exit.X, exit.Z, x, z) <= 10f, $"{scene} -> {target} at ({exit.X}, {exit.Z}), its 0.70 pin is ({x}, {z})");
        }
    }

    private (float X, float Z) Pin(int scene, string key)
    {
        IniFile chart = IniFile.Load(Path.Combine(Settings.ResourcePath!, "ini", "window", "map2", scene + ".ini"));
        IniSection pin = chart.Sections.First(s => s.Get("name")?.Trim() == key);
        return (pin.GetFloat("wx", float.NaN), pin.GetFloat("wz", float.NaN));
    }

    [Client070InstallFact]
    public void Who_walks_through_a_gate_arrives_beside_the_gate_back()
    {
        var faults = new List<string>();
        foreach (SceneLink link in Links.Links.Where(l => !l.Sail && l.Radius > 0f && l.Instance.Length == 0 && l.TargetScene > 0 && IsLand(l.Scene) && IsLand(l.TargetScene)))
        {
            var back = Links.InScene(link.TargetScene).Where(l => l.TargetScene == link.Scene && !l.Sail && l.Radius > 0f && l.Instance.Length == 0).ToList();
            if (back.Count == 0) continue;
            float nearest = back.Min(l => Distance(l.X, l.Z, link.TargetX, link.TargetZ));
            if (nearest > 20f) faults.Add($"{link.Id} {link.Scene} -> {link.TargetScene} '{link.Name}': arrives {nearest:0} m from the way back");
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    [Client070InstallFact]
    public void Who_walks_through_a_gate_arrives_on_walkable_ground()
    {
        var faults = new List<string>();
        foreach (var scene in Links.Links.Where(l => !l.Sail && l.Radius > 0f && l.Instance.Length == 0 && l.TargetScene > 0 && IsLand(l.Scene) && IsLand(l.TargetScene)).GroupBy(l => l.TargetScene))
        {
            if (SpawnGround.Build(Settings.ResourcePath!, scene.Key, scene.Select(l => (l.TargetX, l.TargetZ)).ToList()) is not { } ground) continue;
            foreach (SceneLink link in scene)
                if (ground.Grid.NearestWalkable(link.TargetX, link.TargetZ, 2) is not { } open || Distance(open.X, open.Z, link.TargetX, link.TargetZ) > 2f)
                    faults.Add(FormattableString.Invariant($"{link.Id} {link.Scene} -> {scene.Key} '{link.Name}' arrives at ({link.TargetX}, {link.TargetZ})"));
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    /// <summary>Two places joined by several gates: Algiers as the BBO server leads people, Beijing by the 0.70 names of its gates,
    /// Istanbul where city and port have one frame.</summary>
    private static readonly (int A, float Ax, float Az, int B, float Bx, float Bz)[] TwinGates =
    [
        (1034001, 109, 20, 1034002, -34, -62),
        (1034001, 35, 35, 1034002, -116, -19),
        (1058001, 0, 300, 1058999, -38, -298),
        (1058001, 346, -187, 1058999, 318, -813),
        (1058001, -348, 31, 1058999, -393, -593),
        (1026001, -32, 68, 1026002, -33, 69),
        (1026001, -59, 101, 1026002, -59, 78),
        (1026001, -4, 20, 1026002, -4, 25),
    ];

    [Client070InstallFact]
    public void Each_of_several_gates_leads_to_its_own_gate_and_back()
    {
        foreach ((int from, float x, float z, int to, float tx, float tz) in TwinGates.Concat(TwinGates.Select(g => (g.B, g.Bx, g.Bz, g.A, g.Ax, g.Az))))
        {
            SceneLink gate = Links.InScene(from).Where(l => l.TargetScene == to && !l.Sail).OrderBy(l => Distance(l.X, l.Z, x, z)).First();
            Assert.True(Distance(gate.X, gate.Z, x, z) <= 12f, $"{from}: no gate to {to} at ({x}, {z}), the nearest is {gate.Id} at ({gate.X}, {gate.Z})");
            SceneLink back = Links.InScene(to).Where(l => l.TargetScene == from && !l.Sail).OrderBy(l => Distance(l.X, l.Z, gate.TargetX, gate.TargetZ)).First();
            Assert.True(Distance(back.X, back.Z, tx, tz) <= 12f, $"{gate.Id} arrives at ({gate.TargetX}, {gate.TargetZ}), beside {back.Id}, not beside the gate at ({tx}, {tz})");
            Assert.True(Distance(back.X, back.Z, gate.TargetX, gate.TargetZ) <= 12f, $"{gate.Id} arrives {Distance(back.X, back.Z, gate.TargetX, gate.TargetZ):0} m from {back.Id}");
        }
    }

    [Client070InstallFact]
    public void Alexandria_city_port_and_suburb_are_joined_on_foot_as_in_070()
    {
        // 0.70: the suburb gate is "To Alexander Port"; neither chart of the city knows a way to the suburb
        Assert.DoesNotContain(Links.InScene(City), l => l.TargetScene == Suburb);
        Assert.DoesNotContain(Links.InScene(Suburb), l => l.TargetScene == City);
        foreach (int scene in new[] { City, Port, Suburb })
        {
            var arrivals = Links.Links.Where(l => l.TargetScene == scene).Select(l => (l.TargetX, l.TargetZ)).ToList();
            SpawnGround ground = SpawnGround.Build(Settings.ResourcePath!, scene, arrivals)!;
            foreach (SceneLink from in Links.Links.Where(l => l.TargetScene == scene && l.Scene / 1000 == scene / 1000))
                foreach (SceneLink to in Links.InScene(scene).Where(l => !l.Sail && l.TargetScene / 1000 == scene / 1000))
                    Assert.True(ground.WalkDistance(from.TargetX, from.TargetZ, to.X, to.Z, 4000f) != null, $"{scene}: no walk from the arrival of {from.Id} to {to.Id} '{to.Name}'");
        }
    }

    [Client070InstallFact]
    public async Task The_way_from_the_city_to_the_suburb_and_back_is_walked_through_the_port()
    {
        using GameClient client = await JoinAsync("itexitwalk");
        await GoAsync(client, City);
        foreach (int next in new[] { Port, Suburb, Port, City })
        {
            SceneLink gate = Links.InScene(client.World.SceneId).First(l => l.TargetScene == next && !l.Sail);
            await StepIntoAsync(client, gate);
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == next, Wait), $"'{gate.Name}' did not lead to {next}");
            await Pump(client, 1300);
            // the arrival lies outside every circle: nobody is sent straight back
            Assert.Equal(next, client.World.SceneId);
        }
    }

    [Client070InstallFact]
    public async Task A_shut_portal_says_why_once_a_visit()
    {
        SceneLink pyramid = Links.InScene(Suburb).Single(l => l.TargetScene == Passage);
        using GameClient client = await JoinAsync("itexitkey");
        int heard = 0;
        client.SystemMessageReceived += message => { if (message.Text.Contains("Key of the Pyramid")) Interlocked.Increment(ref heard); };
        await GoAsync(client, Suburb);
        (float X, float Z) before = await StepIntoAsync(client, pyramid);
        await Pump(client, 3500);
        for (int i = 0; i < 2; i++)
        {
            client.MoveTo(before.X, before.Z);
            await Pump(client, 3500);
            client.MoveTo(pyramid.X, pyramid.Z);
            await Pump(client, 3500);
        }
        Assert.Equal(Suburb, client.World.SceneId);
        Assert.Equal(1, heard);
        // who leaves and comes back is told again
        SceneLink port = Links.InScene(Suburb).Single(l => l.TargetScene == Port);
        client.Say(FormattableString.Invariant($"/tp {port.X + 8f} {port.Z + 8f}"));
        await Pump(client, 400);
        client.MoveTo(port.X + 9f, port.Z + 9f);
        await Pump(client, 800);
        await StepIntoAsync(client, pyramid);
        await Pump(client, 3500);
        Assert.Equal(2, heard);
    }

    [Client070InstallFact]
    public void Who_comes_back_from_the_sea_does_not_stand_in_the_Docker()
    {
        var faults = new List<string>();
        int berths = 0;
        foreach (SceneLink berth in Links.Links.Where(l => l.Sail && IsLand(l.Scene)))
        {
            if (Data.Npcs.Values.FirstOrDefault(n => n.Scene == berth.Scene && n.Name == "Docker") is not { } docker) continue;
            berths++;
            (float x, _, float z) = Links.AshoreAt(berth);
            float gap = Distance(x, z, docker.X, docker.Z);
            if (gap is < 1f or > 10f) faults.Add($"{berth.Scene} berth {berth.Id}: comes ashore {gap:0.0} m from the Docker");
        }
        Assert.True(berths > 35, $"only {berths} berths");
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    /// <summary>Every exit and arrival that moved on 2026-12-24 and 2026-12-25, where it was: somebody may be saved there.</summary>
    private static readonly (int Scene, float X, float Y, float Z)[] OldSpots =
    [
        (1016002, 86.69f, 8.33f, 16.88f),
        (1016004, -6f, 0.09f, -20f),
        (1018002, 69.28f, 6.21f, -30.76f),
        (1026001, -9.49f, 6.28f, 82.26f),
        (1030999, -195.92f, 32.98f, -164.94f),
        (1030002, 44.77f, 3.16f, -282.18f),
        (1030004, 41f, -0.39f, 8f),
        (1032999, 83f, 7.17f, 22.78f),
        (1032002, 132.82f, 5.32f, 69.53f),
        (1032004, 41f, -0.39f, 8f),
        (1032022, 4.44f, -23.34f, 21.82f),
        (1032001, 10.12f, 3.49f, 23.51f),
        (1033002, -12.24f, 7.41f, -93.45f),
        (1033004, 41f, -0.39f, 8f),
        (1037001, -43.16f, -5.2f, -30.35f),
        (1038004, -32.01f, 3.33f, 0.12f),
        (1039004, -32.01f, 3.33f, 0.12f),
        (1040004, -32.01f, 3.33f, 0.12f),
        (1504004, -32.01f, 3.33f, 0.12f),
        (1505004, -32.01f, 3.33f, 0.12f),
        (1505002, 78.97f, 8.24f, 6.75f),
        (1037002, -24f, 2.81f, -5f),
        (1037002, -22.84f, 2.81f, -8.83f),
        (1603002, -64.86f, 3f, 241.4f),
        (1501001, -103.38f, 7.44f, -78.72f),
        (1501001, -99.38f, 8.31f, -78.72f),
        (1032999, 89f, 7.04f, 22.78f),
        (1032021, 79.62f, -4.17f, 41.08f),
        (1038020, -1.22f, 20.19f, 28.38f),
        (1030999, -200.92f, 36.21f, -164.94f),
        (1030999, -195.92f, 32.09f, -169.94f),
        (1032999, 83f, 7.24f, 27.78f),
        (1032022, 9.44f, -23.34f, 21.82f),
        (1032001, 12.03f, 6.49f, 28.13f),
        (1037001, -40.24f, -5.47f, -28.41f),
        (1038004, -27.01f, 3.33f, 0.12f),
        (1039004, -27.01f, 3.33f, 0.12f),
        (1040004, -27.01f, 3.33f, 0.12f),
        (1504004, -27.01f, 3.33f, 0.12f),
        (1505004, -27.01f, 3.33f, 0.12f),
        (1032021, 79.71f, -4.28f, 45.7f),
        (1032999, 84.5f, 7.13f, 22.78f),
        (1048999, -323.47f, 31.7f, 74.13f),
        (1038020, 3.78f, 20.19f, 28.38f),
        (1503001, 23.28f, 0.7f, -228.22f),
        (1001999, 88f, 23.47f, 28f),
        (1003002, -23f, 20.72f, 50f),
        (1007002, 61.26f, 16.42f, -94.52f),
        (1011002, -53f, 5f, -29f),
        (1012999, -41f, 4.25f, 178f),
        (1018001, 22f, 3.91f, 63f),
        (1022999, -76.15f, 9.32f, 232.04f),
        (1026002, -32.87f, 4.88f, 63.58f),
        (1026001, -28.2f, 4.69f, 70.41f),
        (1026999, 193f, -2.15f, -150f),
        (1030002, 19f, 5.16f, -332f),
        (1033001, -22f, 12.94f, 7f),
        (1033002, 46.7f, 18.24f, -75.32f),
        (1033002, 51f, 19.63f, -74f),
        (1034001, 104.62f, 28.95f, 18.95f),
        (1036999, -286.8f, 7.5f, 71.5f),
        (1036999, -287f, 7.5f, 76f),
        (1041004, -32.01f, 3.33f, 0.12f),
        (1041002, -9.2f, 11.14f, -2.66f),
        (1042004, -32.01f, 3.33f, 0.12f),
        (1043004, -32.01f, 3.33f, 0.12f),
        (1043002, 0f, 5.17f, -35f),
        (1043002, 10f, 5.25f, -35f),
        (1048002, -75f, 16.68f, -13f),
        (1051002, 165f, 11.2f, -26f),
        (1051999, -41f, 6.12f, -428f),
        (1051999, -47.5f, 6.12f, -429f),
        (1058001, 346f, 0.04f, -187f),
        (1058999, -38.08f, -12.49f, -293.5f),
        (1058001, -3.35f, 0.04f, 299.32f),
        (1058001, -348f, 0.04f, 31f),
        (1058001, 341.69f, 0.04f, -185.72f),
        (1058999, 322f, -14.21f, -813f),
        (1058999, -395f, -14.21f, -593f),
        (1058999, -61f, -39.47f, 501f),
        (1059999, -145f, 4.51f, 478f),
        (1505002, -52f, 16.57f, -102f),
        (1505999, 205.85f, 14.41f, 83.26f),
        (1505999, 210f, 14.41f, 85f),
        (1505002, -48.54f, 16.51f, -99.13f),
        (1508011, -4f, -30.77f, 343f),
        (1508011, -4.15f, -31.32f, 338.5f),
        (1509011, -654f, 21.75f, 292f),
        (1509011, -657.12f, 20.49f, 288.76f),
        (1521004, -32.01f, 3.33f, 0.12f),
        (1048020, 53.79f, 2.16f, -52.79f),
        (1056002, -19.4f, 3.81f, 134.68f),
        (1056020, 60.85f, 0f, 50f),
        (1041004, -27.01f, 3.33f, 0.12f),
        (1041002, -4.73f, 11.15f, -2.13f),
        (1042004, -27.01f, 3.33f, 0.12f),
        (1043004, -27.01f, 3.33f, 0.12f),
        (1048020, 58.79f, 2.16f, -52.79f),
        (1056020, 65.85f, 0f, 50f),
        (1056002, -21.12f, 3.81f, 130.52f),
        (1521004, -27.01f, 3.33f, 0.12f),
        (1058022, 14.19f, 0f, 160.16f),
    ];

    [Client070InstallFact]
    public async Task A_character_saved_at_an_old_exit_or_arrival_loads_there_and_can_walk_on()
    {
        const string account = "itexitsaved";
        (await JoinAsync(account)).Dispose();
        var faults = new List<string>();
        foreach (var scene in OldSpots.GroupBy(s => s.Scene))
        {
            SpawnGround? ground = SpawnGround.Build(Settings.ResourcePath!, scene.Key, Links.Links.Where(l => l.TargetScene == scene.Key).Select(l => (l.TargetX, l.TargetZ)).ToList());
            SceneLink[] ways = Links.InScene(scene.Key).Where(l => !l.Sail && l.TargetScene > 0 && l.Radius > 0f).ToArray();
            foreach (var old in scene)
            {
                string who = FormattableString.Invariant($"{old.Scene} ({old.X}, {old.Z})");
                Assert.True(await GoneAsync(account), "still in the world");
                var record = _fixture.Server!.Context.Accounts.FindCharacter(account)!;
                lock (_fixture.Server!.Context.World.Sync) (record.Scene, record.Position) = (old.Scene, [old.X, old.Y, old.Z]);
                using GameClient client = await JoinAsync(account);
                (float x, float z) = OnServer(account);
                if (client.World.SceneId != old.Scene || Distance(x, z, old.X, old.Z) > 2f) faults.Add(FormattableString.Invariant($"{who}: loaded in {client.World.SceneId} at ({x}, {z})"));
                if (ground == null) continue; // a room without a walk patch: nothing bounds a move there
                if (ground.Grid.NearestWalkable(x, z, 2) is not { } open || Distance(open.X, open.Z, x, z) > 2f) { faults.Add($"{who}: no walkable ground"); continue; }
                if (ways.Length > 0 && ways.All(w => ground.WalkDistance(open.X, open.Z, w.X, w.Z, 6000f) == null)) faults.Add($"{who}: no way out can be reached");
            }
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    private (float X, float Z) OnServer(string account)
    {
        lock (_fixture.Server!.Context.World.Sync) return _fixture.Server!.Context.World.FindPlayer(account[..1].ToUpperInvariant() + account[1..])!.Mover!.Now();
    }

    private async Task<bool> GoneAsync(string account)
    {
        for (int i = 0; i < 100; i++)
        {
            lock (_fixture.Server!.Context.World.Sync)
                if (_fixture.Server!.Context.World.FindPlayer(account[..1].ToUpperInvariant() + account[1..]) == null) return true;
            await Task.Delay(100);
        }
        return false;
    }

    /// <summary>The Tomb Raiders near the pyramid wander 7 m and attack within 10 m; the nearest has his post 22 m from the arrival.</summary>
    [Client070InstallFact]
    public async Task Nobody_attacks_who_comes_out_of_the_pyramid_and_stands_there()
    {
        SceneLink outside = Links.InScene(Passage).Single(l => l.TargetScene == Suburb);
        using GameClient client = await JoinAsync("itexitraid");
        await GoAsync(client, Suburb);
        client.Say(FormattableString.Invariant($"/tp {outside.TargetX} {outside.TargetZ}"));
        await Pump(client, 1000);
        var world = _fixture.Server!.Context.World;
        int full, nearest = int.MaxValue;
        lock (world.Sync) full = world.FindPlayer("Itexitraid")!.Hp;
        for (int second = 0; second < 90; second++)
        {
            await Pump(client, 1000);
            float x, z;
            lock (world.Sync)
            {
                Assert.Equal(full, world.FindPlayer("Itexitraid")!.Hp);
                (x, z) = world.FindPlayer("Itexitraid")!.Mover!.Now();
            }
            foreach (var raider in client.World.Monsters.Where(m => m.Name.StartsWith("Tomb Raider", StringComparison.Ordinal)))
                nearest = Math.Min(nearest, (int)Distance(raider.X, raider.Z, x, z));
        }
        _output.WriteLine($"nearest Tomb Raider in 90 s: {nearest} m");
        Assert.True(nearest < 60, "no Tomb Raider seen at all");
    }

    private async Task<(float X, float Z)> StepIntoAsync(GameClient client, SceneLink gate)
    {
        SpawnGround ground = SpawnGround.Build(Settings.ResourcePath!, gate.Scene, Links.Links.Where(l => l.TargetScene == gate.Scene).Select(l => (l.TargetX, l.TargetZ)).ToList())!;
        (float X, float Z, float Y) start = ground.Nearest(gate.X, gate.Z, 0.5f, (x, z) => Distance(x, z, gate.X, gate.Z) is > 5f and < 9f && ground.Grid.LineOfSight(x, z, gate.X, gate.Z), 12f)
            ?? throw new InvalidOperationException($"no open ground before {gate.Id}");
        client.Say(string.Create(CultureInfo.InvariantCulture, $"/tp {start.X} {start.Z}"));
        await Pump(client, 400);
        client.MoveTo(gate.X, gate.Z);
        return (start.X, start.Z);
    }

    private async Task<GameClient> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = _fixture.Server!.ListPort, Account = account, Password = "secret" });
        await client.JoinAsync(account[..1].ToUpperInvariant() + account[1..]);
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait), "not in the world");
        return client;
    }

    private static async Task GoAsync(GameClient client, int scene)
    {
        client.Say("/go " + scene);
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), $"did not reach {scene}");
        await Pump(client, 1300);
    }

    private static async Task Pump(GameClient client, int ms) => await client.PumpUntilAsync(() => false, TimeSpan.FromMilliseconds(ms));
}
