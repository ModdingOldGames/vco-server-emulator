using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Population;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// Whoever arrives in a town, suburb or port stands in the open: no bush, stall or wall runs through him and none stands between
/// him and the gate he came out of. Read from the visible geometry of the scenes, which the walk patch does not know (bushes have
/// no collision). Run with OPENVCO_ARRIVALS=1 to print a better spot for every fault (Curated.ArrivalSpots).
/// </summary>
[Collection("server")]
public sealed class ArrivalViewTests(ServerFixture fixture, ITestOutputHelper output)
{
    private static float Distance(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    private static float Heading(float x, float z, float toX, float toZ) => (float)(Math.Atan2(toX - x, toZ - z) * 1800 / Math.PI);

    /// <summary>Arrivals that stand free but do not see the gate back, each with its reason.</summary>
    private static readonly Dictionary<int, string> Known = new()
    {
        [50554] = "Barcelona Suburb: rocks between him and the cave",
        [50178] = "Seoul Tavern: the door back is behind a partition",
        [50255] = "beside the Docker; goods stand between him and the way back to the berth",
    };

    [Client070InstallFact]
    public void Nobody_arrives_in_a_bush_or_behind_a_wall()
    {
        var settings = fixture.Server!.Settings;
        GameData data = fixture.Server!.Context.Data;
        SceneLinkData links = SceneLinks.Load(settings);
        bool advise = Environment.GetEnvironmentVariable("OPENVCO_ARRIVALS") is { Length: > 0 };
        bool land(int scene) => scene / 1000 is >= 1001 and < 1700 && scene % 1000 != 3 && !data.Scenes.IsSea(scene);
        var faults = new List<string>();
        foreach (var scene in links.Links.Where(l => l.TargetScene > 0 && l.Instance.Length == 0 && land(l.TargetScene) && (l.TargetX != 0 || l.TargetZ != 0)).GroupBy(l => l.TargetScene).OrderBy(g => g.Key))
        {
            var shape = new TownSeatPlacementTests.Geometry(settings.ResourcePath!, scene.Key);
            SpawnGround? ground = SpawnGround.Build(settings.ResourcePath!, scene.Key, scene.Select(l => (l.TargetX, l.TargetZ)).ToList());
            SceneLink[] gates = links.InScene(scene.Key).Where(l => !l.Sail).ToArray();
            var people = data.Npcs.Values.Where(n => n.Scene == scene.Key).ToList();
            var guards = data.Monsters.Values.Where(m => m.Guard && m.Patrol == null && m.Scene == scene.Key).ToList();
            string at(float x, float z, float y, SceneLink? gate)
            {
                if (people.Where(n => Distance(n.X, n.Z, x, z) < 1.2f).Select(n => n.Name).Concat(guards.Where(m => Distance(m.X, m.Z, x, z) < 1.2f).Select(m => m.Name)).FirstOrDefault() is { } someone) return $"{someone} stands in his face";
                if (gates.FirstOrDefault(g => Distance(g.X, g.Z, x, z) < Math.Max(g.Radius, 1.5f) + 0.5f) is { } inside) return $"he stands in the gate '{inside.Name}'";
                if (shape.Crosses(new PlacedSeat { X = x, Y = y, Z = z }, -0.3f, 0.3f, -0.3f, 0.3f, 0.5f, 1.8f)) return "something runs through him";
                if (gate != null && Distance(x, z, gate.X, gate.Z) is > 1f and < 25f and var far
                    && shape.Sight(x, y + 1.5f, z, Heading(x, z, gate.X, gate.Z), far) is var seen && seen < far - gate.Radius) return FormattableString.Invariant($"something stands {seen:0.0} m before him on the way to the gate {far:0.0} m off");
                return Enumerable.Range(0, 16).Count(i => shape.Sight(x, y + 1.5f, z, i * 225f, 6f) >= 4f) is var open && open < 5 ? $"only {open} of 16 directions are open" : "";
            }
            foreach (SceneLink link in scene.OrderBy(l => l.Id))
            {
                SceneLink? gate = gates.Where(g => g.TargetScene == link.Scene).MinBy(g => Distance(g.X, g.Z, link.TargetX, link.TargetZ));
                float floor = shape.Walk(link.TargetX, link.TargetZ, link.TargetY) ?? link.TargetY;
                if (at(link.TargetX, link.TargetZ, floor, Known.ContainsKey(link.Id) ? null : gate) is not { Length: > 0 } fault) continue;
                string better = "";
                if (advise && ground != null)
                {
                    (float px, float pz) = gate != null ? (gate.X, gate.Z) : (link.TargetX, link.TargetZ);
                    (float X, float Z)? bbo = link.Id == 50171 ? (-27.4f, -432.8f) : null; // where the BBO server set people down (docs/research/bbo-exits.csv)
                    string? near(float margin, bool loose = false) => Enumerable.Range(2, 28).SelectMany(r => Enumerable.Range(0, 36).Select(k => (X: px + r * 0.5f * MathF.Cos(k * MathF.PI / 18), Z: pz + r * 0.5f * MathF.Sin(k * MathF.PI / 18), R: r * 0.5f)))
                        .Where(p => gates.All(g => Distance(g.X, g.Z, p.X, p.Z) >= Math.Max(g.Radius, 2f) + 1.5f) && people.All(n => Distance(n.X, n.Z, p.X, p.Z) >= 1.5f))
                        .Where(p => ground.FloorAt(p.X, p.Z) is { } y && ground.Check(p.X, p.Z, y, margin > 0.5f ? 0.5f : 0.3f) == SpawnGround.Fault.None
                            && !shape.Crosses(new PlacedSeat { X = p.X, Y = y, Z = p.Z }, -margin, margin, -margin, margin, 0.5f, 1.8f) && at(p.X, p.Z, y, loose ? null : gate).Length == 0
                            && (loose || ground.WalkDistance(p.X, p.Z, px, pz, 40f) != null))
                        .OrderBy(p => bbo is { } b ? Distance(p.X, p.Z, b.X, b.Z) + (p.R > 12 ? 100 : 0) : p.R).Select(p => FormattableString.Invariant($"{p.X:0.0}, {p.Z:0.0} ({p.R:0.0} m from the gate)")).FirstOrDefault();
                    better = " -> " + (near(0.8f) ?? near(0.35f) ?? (near(0.35f, true) is { } far ? "(no view of the gate) " + far : null) ?? "nothing better within 14 m");
                }
                faults.Add(FormattableString.Invariant($"{link.Id} {link.Scene} -> {scene.Key} '{link.Name}' at ({link.TargetX}, {link.TargetZ}): {fault}{better}"));
            }
        }
        foreach (string fault in faults) output.WriteLine(fault);
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }
}
