using System.Numerics;
using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

/// <summary>
/// The 0.70 "old copy" instances (Soldier96 rc8 INST-01). The 0.70 Ebook lists five instances besides Hurricane Island and
/// the Mayan instance (ebooktask.ini [EB040701]-[EB040705]: Mallorca, the Cretan Labyrinth, Madagascar, the Taj Mahal and
/// the Imperial Mausoleum, each "Entry requirements: profession level ..., team state"). Their way in is a portal object
/// the 0.70 world chart pins beside the old open entrance, with the instance's quest NPC on the same spot
/// (ini/window/map2/&lt;scene&gt;.ini, namelist oldcopy0001-0030: "Go to the Mallorca Instance" and Sandy on Mallorca Beach,
/// Samaris on Crete Inland, Paul on Madagascar, Larry (NPC04855) in Bombay Suburb, Juice in Beijing Suburb) [high].
/// This pass adds each portal as a door object linking to the instance's first floor and carrying the instance key
/// (the server opens a team copy only through it, data/game/instances.json SharedFloors), moves invented or researched entrances
/// of the floors without a map mark to the old entrance's own pin (Madagascar Cave, Taj Mahal), and records where the five quest givers stand (used by Npc070).
/// </summary>
public sealed partial class Generator
{
    /// <summary>Portal pin key -> (instance key, first floor).</summary>
    private static readonly Dictionary<string, (string Instance, int Floor)> OldCopyPortals = new(StringComparer.OrdinalIgnoreCase)
    {
        ["oldcopy0001"] = ("mallorca", 1508018),   // Go to the Mallorca Instance (Mallorca Beach)
        ["oldcopy0002"] = ("crete", 1505005),      // Go to the Cretan Labyrinth Instance (Crete Inland)
        ["oldcopy0004"] = ("madagascar", 1503018), // Go to the Madagascar Instance (Madagascar)
        ["oldcopy0005"] = ("tajmahal", 1048020),   // Go to the Taj Mahal Instance (Bombay Suburb)
        ["oldcopy0012"] = ("mausoleum", 1058020),  // 1st floor of the Imperial Mausoleum (Beijing Suburb)
    };

    /// <summary>ini/objects/7000001.ini: the gate (object\4000190) with the effect\fuben swirl, fuben = 副本 "instance".</summary>
    private const int InstancePortalModel = 7000001;

    /// <summary>Pin keys of the instance quest givers (ebooktask [EB030902] daily "Slay ..." quests).</summary>
    private static readonly HashSet<string> OldCopyGiverKeys = new(StringComparer.OrdinalIgnoreCase)
        { "oldcopy0017", "oldcopy0019", "oldcopy0020", "oldcopy0030", "NPC04855" };

    /// <summary>Old open entrances of the floors on the same charts (their invented fallback doors move here).</summary>
    private static readonly Dictionary<string, int> OldCopyOpenEntrances = new(StringComparer.OrdinalIgnoreCase)
    {
        ["IDName00006055"] = 1503018, // Madagascar Cave
        ["IDName00003336"] = 1048020, // Taj Mahal
    };

    /// <summary>Name -> (scene, world pin) of the instance quest givers, filled by AddInstancePortals070.</summary>
    private readonly Dictionary<string, (int Scene, Vector3 Pin, string Key)> _instanceGivers = new(StringComparer.OrdinalIgnoreCase);

    private void AddInstancePortals070()
    {
        if (!Is070) return;
        int portals = 0, moved = 0;
        foreach (SceneInfo scene in _scenes.Values.OrderBy(s => s.Id).ToList())
        {
            string file = $"ini/window/map2/{scene.Id}.ini";
            if (scene.Kind is "ocean" or "offshore" || !_client.Exists(file)) continue;
            foreach (IniSection section in _client.Ini(file).Sections)
            {
                string key = (section.Get("name") ?? "").Trim();
                if (section.GetFloat("wx") is not float x || section.GetFloat("wz") is not float z) continue;
                string pin = $"0.70 map2/{scene.Id}.ini world pin {key} '{_client.Name(key) ?? key}' [high]";
                if (OldCopyGiverKeys.Contains(key) && _client.Name(key) is string giver)
                    _instanceGivers[giver] = (scene.Id, new Vector3(x, 0f, z), key);
                if (OldCopyOpenEntrances.TryGetValue(key, out int open))
                    foreach (LinkOut fallback in _links.Where(l => l.Scene == scene.Id && l.TargetScene == open && !l.Evidence.StartsWith("map mark", StringComparison.Ordinal)))
                    {
                        Vector3 at = scene.Ground(x, z, scene.SpawnY);
                        fallback.Evidence = $"old open entrance: {pin} (was at {fallback.X:0.##}, {fallback.Z:0.##}: {fallback.Evidence})";
                        (fallback.X, fallback.Y, fallback.Z) = (R2(at.X), R2(at.Y), R2(at.Z));
                        moved++;
                    }
                if (!OldCopyPortals.TryGetValue(key, out var portal) || !_scenes.TryGetValue(portal.Floor, out SceneInfo? floor)) continue;
                // arrive where the floor's other way in from outside arrives (the old entrance: the start of the 1st floor),
                // else at its spawn. Never where a deeper floor's way back arrives: Crete's 2F link back to 1F shares the
                // place number, and the portal put the party at the 2F stairs (Soldier96 2026-12-18 INST-02).
                LinkOut? way = _links.FirstOrDefault(l => l.TargetScene == floor.Id && l.Scene == scene.Id && string.IsNullOrEmpty(l.Instance))
                    ?? _links.FirstOrDefault(l => l.TargetScene == floor.Id && l.Scene / 1000 == scene.Id / 1000
                        && !(_scenes.TryGetValue(l.Scene, out SceneInfo? from) && from.Kind == "instance"));
                Vector3 arrive = way != null ? new Vector3(way.TargetX, way.TargetY, way.TargetZ) : floor.Spawn;
                Vector3 door = scene.Ground(x, z, scene.SpawnY);
                LinkOut? link = AddLink(scene, door, 0f, false, floor, arrive, _client.Name(key) ?? "To " + floor.Name, $"instance portal: {pin} (door object, click to enter)");
                if (link == null) continue;
                // the 0.70 instance gate: object 7000001 "大门" whose effect is effect\fuben (fuben = 副本, "instance"),
                // not the ordinary exit gate 4000190 (Soldier96 2026-12-18 INST-04) [client]
                link.Model = InstancePortalModel;
                link.Instance = portal.Instance;
                portals++;
            }
        }
        _notes.Add($"0.70 old-copy instances: {portals} portals, {moved} invented entrances moved to their pins, {_instanceGivers.Count} quest givers pinned");
    }

    /// <summary>An instance portal arrives where the open entrance beside it arrives. The server sets that when it loads the links
    /// (SceneLinks.AlignInstancePortals); Auto Navigate and the bots read the file, so it says the same. Done after the last exit
    /// has moved.</summary>
    private void AlignInstancePortals()
    {
        foreach (LinkOut portal in _links.Where(l => !string.IsNullOrEmpty(l.Instance)))
            if (_links.FirstOrDefault(l => string.IsNullOrEmpty(l.Instance) && l.Scene == portal.Scene && l.TargetScene == portal.TargetScene) is { } open)
                (portal.TargetX, portal.TargetY, portal.TargetZ) = (open.TargetX, open.TargetY, open.TargetZ);
    }

    /// <summary>Where an instance quest giver stands: three metres from his pin (the portal shares it) towards the scene's
    /// spawn, so the door and the NPC can both be clicked.</summary>
    private (int Scene, Vector3 At, string Source)? InstanceGiverSpot(string name)
    {
        if (!_instanceGivers.TryGetValue(name, out var giver) || !_scenes.TryGetValue(giver.Scene, out SceneInfo? scene)) return null;
        Vector2 toward = new(scene.SpawnX - giver.Pin.X, scene.SpawnZ - giver.Pin.Z);
        Vector2 step = toward.Length() < 0.5f ? new Vector2(3f, 0f) : Vector2.Normalize(toward) * 3f;
        Vector3 at = scene.Ground(giver.Pin.X + step.X, giver.Pin.Z + step.Y, scene.SpawnY);
        return (giver.Scene, at, $"beside the instance portal: 0.70 map2/{giver.Scene}.ini world pin {giver.Key} [high], 3 m off it [server]");
    }
}
