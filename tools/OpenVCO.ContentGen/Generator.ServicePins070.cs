using System.Numerics;

namespace OpenVCO.ContentGen;

/// <summary>
/// Service NPCs placed at a town-map mark (the building icon of ini/window/map/&lt;scene&gt;.ini) stand at their 0.70 world pin
/// instead when the scene's map2 chart names them (ini/window/map2/&lt;scene&gt;.ini: name key, wx, wz) [high]. The pin is where
/// the 0.70 client's Ctrl+P list sends the player; the BBO-Wiki live survey (npc_positions: pin and the surveyor's position
/// beside the NPC, 2026-12-15..17) found the NPC there in BBO too. 492 of 509 such NPCs were already within 3 m; this moves
/// the ones 5-40 m away (Las Palmas Port Docker 28 m, Tripoli and Genoa Guild Manager, Barcelona Alchemist, Cruz Docker,
/// Dakar Ares Warrior Alliance Master). Only generated NPCs whose name is unique in the scene and on the chart once; runs
/// before KeepNpcsOnOpenGround (which still nudges a pin inside a wall to open ground). docs/research/bbo-wiki-crossref-merchants-world.md.
/// </summary>
public sealed partial class Generator
{
    private void PlaceServiceNpcsAtWorldPins070()
    {
        var moved = new List<string>();
        foreach (IGrouping<int, NpcOut> scene in _npcs.Where(n => (n.Source ?? "").StartsWith("map mark", StringComparison.Ordinal)).GroupBy(n => n.Scene).ToList())
        {
            if (!_scenes.TryGetValue(scene.Key, out SceneInfo? info) || info.Kind is "ocean" or "offshore") continue;
            Dictionary<string, Vector3> chart = ReadWorldChart(scene.Key);
            if (chart.Count == 0) continue;
            foreach (NpcOut npc in scene)
            {
                if (!chart.TryGetValue(npc.Name, out Vector3 pin)) continue;
                if (_npcs.Count(n => n.Scene == npc.Scene && n.Name == npc.Name) != 1) continue;
                float distance = MathF.Sqrt((pin.X - npc.X) * (pin.X - npc.X) + (pin.Z - npc.Z) * (pin.Z - npc.Z));
                if (distance < 5f || distance > 40f) continue;
                Vector3 at = info.Ground(pin.X, pin.Z, npc.Y);
                string from = $"{npc.X:0.##}, {npc.Z:0.##}";
                npc.X = R2(at.X);
                npc.Y = R2(at.Y);
                npc.Z = R2(at.Z);
                npc.Source += $"; stands at its 0.70 world pin map2/{npc.Scene}.ini '{npc.Name}' [high] (map mark position {from} was {distance:0.#} m off; BBO-Wiki npc_positions agrees)";
                moved.Add($"{info.Name} {npc.Name} {distance:0.#} m");
            }
        }
        _notes.Add($"service NPCs moved from the map mark to their 0.70 world pin: {moved.Count} ({string.Join(", ", moved)})");
    }
}
