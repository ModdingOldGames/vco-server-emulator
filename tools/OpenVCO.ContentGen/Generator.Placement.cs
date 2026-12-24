using System.Numerics;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// Where monsters stand. No client stores spawn coordinates (only which creatures live in a scene), so placement is a
/// deterministic heuristic [low]: candidate points on the walk patch inside the map frame, clear of map marks, NPCs and
/// scene links/arrival points (gates); kinds are ordered by level and laid out in bands of rising distance from the gate
/// the player arrives at (weak ones near town, strong ones far out); each kind stands as a pack of 3-6 around a centre,
/// pack centres kept apart; bosses stand alone at the far end. Seeded per scene, so output is stable.
/// </summary>
public sealed partial class Generator
{
    private const float AvoidMarks = 12f;
    private const float AvoidGates = 20f;
    private const float PackRadius = 6f;
    private const float PackSpacing = 22f;

    /// <summary>
    /// Pack centres fixed by hand where the heuristic put a pack somewhere a settled port needs clear (scene, model: one
    /// centre per pack, in pack order). None now: the Istanbul Port crabs moved onto the canal walk here (7b5d8bb) and then
    /// left the port altogether (MonsterFreeScenes).
    /// </summary>
    private static readonly Dictionary<(int Scene, int Model), Vector2[]> PackAnchors = new();

    /// <summary>
    /// Land scenes that keep no monster from any source (research, FAQ shore enemies, scene premodel list, ebook monster
    /// list). Istanbul Port (owner 2026-12-22): no crabs or turtles in the port at all; Beirut and Alexander Port keep theirs.
    /// </summary>
    private static readonly HashSet<int> MonsterFreeScenes = new() { 1026002 };

    /// <summary>Positions for the plans of one scene, in plan order (one list of points per plan).</summary>
    private List<List<Vector3>> PlaceMonsters(SceneInfo scene, IReadOnlyList<(int Level, bool Boss, int Count, int Seed)> plans)
    {
        Surface surface = scene.Surface!;
        int sceneId = scene.Id;
        var marks = scene.Marks.Select(m => new Vector2(m.X, m.Z))
            .Concat(_npcs.Where(n => n.Scene == sceneId).Select(n => new Vector2(n.X, n.Z))).ToList();
        var gates = _links.Where(l => l.Scene == sceneId).Select(l => new Vector2(l.X, l.Z))
            .Concat(_links.Where(l => l.TargetScene == sceneId).Select(l => new Vector2(l.TargetX, l.TargetZ))).ToList();
        // The gate players come from: the arrival of a link from a town/dock of the same place, else any arrival, else the spawn.
        Vector2 gate = _links.Where(l => l.TargetScene == sceneId && _scenes.TryGetValue(l.Scene, out SceneInfo? from) && from.Kind is "city" or "dock")
                .Select(l => (Vector2?)new Vector2(l.TargetX, l.TargetZ)).FirstOrDefault()
            ?? _links.Where(l => l.TargetScene == sceneId).Select(l => (Vector2?)new Vector2(l.TargetX, l.TargetZ)).FirstOrDefault()
            ?? new Vector2(scene.SpawnX, scene.SpawnZ);
        // The minimap square: window/map/<scene>.ini centerx/centerz are its MINIMUM corner, not its centre (the client clamps
        // the view against them; OpenVCO2007Client HudScreen / SceneMapPanel). Read as a centre, the frame kept only the
        // quarter of the map around the corner: every pack of a scene stood in one corner (Crete Inland, WORLD-02).
        float width = scene.MapWidth ?? 200000f;
        Vector2 corner = scene.MapCenterX.HasValue && scene.MapCenterZ.HasValue
            ? new Vector2(scene.MapCenterX.Value, scene.MapCenterZ.Value)
            : new Vector2(scene.SpawnX, scene.SpawnZ) - new Vector2(width / 2f);
        bool Clear(Vector3 p, float scale)
        {
            var q = new Vector2(p.X, p.Z);
            return p.X > corner.X && p.X < corner.X + width && p.Z > corner.Y && p.Z < corner.Y + width
                && marks.All(a => Vector2.Distance(a, q) >= AvoidMarks * scale) && gates.All(a => Vector2.Distance(a, q) >= AvoidGates * scale);
        }

        var random = new Random(sceneId * 7919 + 17);
        var candidates = new List<Vector3>();
        for (int i = 0; i < 240 && candidates.Count < 160; i++)
            if (surface.Sample(random, p => Clear(p, 1f), 60) is Vector3 c) candidates.Add(c);
        if (candidates.Count < 8)
            for (int i = 0; i < 120 && candidates.Count < 80; i++)
                if (surface.Sample(random, p => Clear(p, 0.5f), 60) is Vector3 c) candidates.Add(c);
        if (candidates.Count == 0)
            for (int i = 0; i < 40; i++)
                if (surface.Sample(random, _ => true, 60) is Vector3 c) candidates.Add(c);
        var ranked = candidates.Distinct().OrderBy(p => Vector2.Distance(gate, new Vector2(p.X, p.Z))).ThenBy(p => p.X).ThenBy(p => p.Z).ToList();

        var result = plans.Select(_ => new List<Vector3>()).ToList();
        if (ranked.Count == 0) return result;
        var centres = new List<Vector2>();
        // Order: weakest first, bosses last; ties keep plan order.
        var order = Enumerable.Range(0, plans.Count).OrderBy(i => plans[i].Boss ? 1 : 0).ThenBy(i => plans[i].Level).ThenBy(i => i).ToList();
        int normal = order.Count(i => !plans[i].Boss), bosses = order.Count - normal, slot = 0, bossSlot = 0;
        foreach (int index in order)
        {
            var plan = plans[index];
            int lo, hi;
            if (plan.Boss)
            {
                // The far end: the last tenth of the ranked points, one boss after another going outward.
                lo = Math.Max(0, ranked.Count - Math.Max(1, ranked.Count / 10) * (bosses - bossSlot));
                hi = ranked.Count;
                bossSlot++;
            }
            else
            {
                // Band of rising distance; bosses keep the last tenth to themselves.
                int usable = bosses > 0 ? Math.Max(1, ranked.Count - ranked.Count / 10) : ranked.Count;
                lo = usable * slot / Math.Max(1, normal);
                hi = Math.Max(lo + 1, usable * (slot + 1) / Math.Max(1, normal));
                slot++;
            }
            var pick = new Random(sceneId * 7919 + plan.Seed);
            var band = ranked.Skip(lo).Take(hi - lo).ToList();
            int remaining = plan.Count;
            int packs = plan.Boss ? remaining : Math.Max(1, (int)Math.Ceiling(remaining / 6.0));
            for (int p = 0; p < packs && remaining > 0; p++)
            {
                Vector3 anchor = band.Where(b => centres.All(c => Vector2.Distance(c, new Vector2(b.X, b.Z)) >= PackSpacing))
                    .OrderBy(_ => pick.Next()).Cast<Vector3?>().FirstOrDefault()
                    ?? band[pick.Next(band.Count)];
                if (PackAnchors.TryGetValue((sceneId, plan.Seed), out Vector2[]? fixedCentres) && p < fixedCentres.Length
                    && surface.HeightAt(fixedCentres[p].X, fixedCentres[p].Y) is float fixedY)
                    anchor = new Vector3(fixedCentres[p].X, fixedY, fixedCentres[p].Y);
                centres.Add(new Vector2(anchor.X, anchor.Z));
                int size = plan.Boss ? 1 : Math.Min(remaining, Math.Max(3, (int)Math.Ceiling(plan.Count / (double)packs)));
                for (int m = 0; m < size; m++)
                {
                    Vector3 at = anchor;
                    for (int attempt = 0; m > 0 && attempt < 24; attempt++)
                    {
                        // Around the pack centre: ring by member, jittered; on the walk patch only.
                        double angle = (m * 2.399963 + pick.NextDouble() * 0.6) % (Math.PI * 2);
                        float r = 2.5f + (float)pick.NextDouble() * (PackRadius - 2.5f);
                        float x = anchor.X + r * (float)Math.Cos(angle), z = anchor.Z + r * (float)Math.Sin(angle);
                        if (surface.HeightAt(x, z) is float y && Clear(new Vector3(x, y, z), 0.5f)) { at = new Vector3(x, y, z); break; }
                    }
                    result[index].Add(at);
                }
                remaining -= size;
            }
        }
        return result;
    }

    /// <summary>
    /// 0.70 ebooktask.ini [EB030501] "Monster Distribution": per scene ("Athens Suburb: Hedgehog, Hares, Red Fox, ..."),
    /// the creatures players meet there [high: client text, 0.70]. Tamable pet variants are skipped. Returns (scene, model, name).
    /// </summary>
    private List<(int Scene, int Model, string Name)> EbookMonsterDistribution()
    {
        var list = new List<(int, int, string)>();
        const string file = "ini/window/ebooktask.ini";
        if (!_client.Exists(file)) return list;
        string? info = _client.Ini(file).Get("EB030501", "info");
        if (info == null) return list;
        string text = ClientData.Text(info).Replace("\\n", "\n");
        var byName = _creatures.Values.GroupBy(c => Norm(c.Name)).ToDictionary(g => g.Key, g => g.First().Model);
        var unresolved = new SortedSet<string>();
        foreach (string line in text.Split('\n'))
        {
            int colon = line.IndexOf(':');
            if (colon <= 0) continue;
            string where = Norm(line[..colon]);
            // a town scene that shares the name (0.70 calls the Madeira dock 1036002 "Madeira Suburb" too) comes last: the
            // creatures live in the suburb (1036999), never in a port or city (docs/city-life.md "Settled ground")
            SceneInfo? scene = _scenes.Values.Where(s => Norm(s.Name) == where || Norm(s.Name).Replace("alexandria", "alexander") == where)
                .OrderBy(s => s.Kind is "city" or "dock" or "interior" ? 1 : 0).ThenBy(s => s.Id).FirstOrDefault();
            if (scene == null) { if (where.Length < 40) unresolved.Add("scene " + line[..colon].Trim()); continue; }
            foreach (string raw in line[(colon + 1)..].Split(','))
            {
                string name = Norm(raw);
                if (name.Length == 0 || name.StartsWith("tamable")) continue;
                int model = byName.GetValueOrDefault(name);
                if (model == 0 && name.EndsWith("s")) model = byName.GetValueOrDefault(name[..^1]);
                if (model == 0) model = byName.FirstOrDefault(kv => kv.Key.Replace(" ", "") == name.Replace(" ", "")).Value;
                if (model == 0 && ResearchFor(raw.Trim()) is { } row && _researchCreature.TryGetValue(row, out var researched)) model = researched.Model;
                if (model == 0) { unresolved.Add(raw.Trim()); continue; }
                list.Add((scene.Id, model, raw.Trim()));
            }
        }
        _notes.Add($"ebook monster distribution: {list.Count} scene/creature pairs; unresolved: {string.Join(", ", unresolved.Take(40))}{(unresolved.Count > 40 ? " ..." : "")}");
        return list;
    }
}
