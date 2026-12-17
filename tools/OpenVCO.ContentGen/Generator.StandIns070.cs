using System.Numerics;
using System.Text.RegularExpressions;
using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

/// <summary>
/// The people of the stand-in taverns and churches (OpenVCO.Formats.Scenes.SceneStandIns: the 0.70 minimap files exist,
/// the room is a template's [our addition]). Their map2 chart pins name the guests (Athens Tavern: Tavern Boss, Wendora,
/// Pamafes, Helen; Hamburg: Howie; ...) [high]; every guest no other pass placed stands at its pin. Quest givers and
/// authenticators come from their own passes (same name: reused). Greetings: the BBO live survey (BBO-Wiki
/// field_dialogue / observations, Athens Tavern 2026-12-15) where it recorded one [BBO 1.9, label], else a plain line
/// [estimate]. Runs after the quest and treasure passes, so new ids come last.
/// </summary>
public sealed partial class Generator
{
    private static readonly Regex StandInExitPin = new(@"^(To |Go to )|\b(Port|City|Dock|Town|Camp|Village)$", RegexOptions.Compiled);

    private static readonly Dictionary<(int Scene, string Name), string> StandInGreetings = new()
    {
        [(1024004, "Wendora")] = "Hey, friend! Buy me a drink, and I will talk with you!",
        [(1024004, "Helen")] = "Music makes me feel relaxed.",
    };

    /// <summary>Pins that are no guest: the keeper (placed by the tavern pass), the Corsica camp's treasure chest, the Tortuga
    /// bear (a pet, not a person) and "Reward Hunter Mina", whom the authenticator research already places as "Mna".</summary>
    private static readonly HashSet<string> StandInNotGuests = new(StringComparer.Ordinal)
        { "Tavern Boss", "Pirate barkeeper", "Pirate Treasure Chest", "Mina's bear", "Reward Hunter Mina" };

    private void PlaceStandInGuests070()
    {
        int added = 0;
        foreach ((int sceneId, int template) in OpenVCO.Formats.Scenes.SceneStandIns.Templates.OrderBy(t => t.Key))
        {
            if (!_scenes.TryGetValue(sceneId, out SceneInfo? scene)) continue;
            foreach ((string name, Vector3 pin) in ReadWorldChart(sceneId))
            {
                if (StandInExitPin.IsMatch(name) || StandInNotGuests.Contains(name)) continue;
                if (_npcs.Any(n => n.Scene == sceneId && Norm(n.Name) == Norm(name))) continue;
                bool surveyed = StandInGreetings.TryGetValue((sceneId, name), out string? greeting);
                int id = Npc070(sceneId, null, name, "tavern-guest",
                    $"0.70 map2/{sceneId}.ini pin '{name}' [high]; stand-in {scene.Name} on the {template} room [our addition]"
                    + (surveyed ? "; greeting: BBO live survey 2026-12-15 [BBO 1.9]" : "; greeting [estimate]"),
                    greeting ?? "", quests: false);
                if (_npcs.FirstOrDefault(n => n.Id == id) is not { } npc) continue;
                Vector3 at = scene.Ground(pin.X, pin.Z, scene.SpawnY);
                npc.X = R2(at.X);
                npc.Y = R2(at.Y);
                npc.Z = R2(at.Z);
                npc.Source = npc.Source!.Replace("; position near the scene spawn [low]", $"; position: the pin [high]");
                added++;
            }
        }
        _notes.Add($"stand-in taverns / churches: {added} guests placed at their 0.70 map2 pins");
    }

    /// <summary>
    /// A stand-in's own minimap ini is stale: its square and its exit mark (Athens Tavern: (-8, 0), square at -8.4, -15.8)
    /// describe a room 0.70 never shipped, while the room built is the template's. The square (and so the minimap picture)
    /// is the template's; each mark stands at the world pin of the same name (map2/&lt;id&gt;.ini, Athens: "To Athens City"
    /// -8.04, -19.68, which is Genoa's tavern door), else at the template's mark of the same index.
    /// </summary>
    private void StandInMapFromTemplate(SceneInfo scene, int id)
    {
        string templatePath = $"ini/window/map/{OpenVCO.Formats.Scenes.SceneStandIns.FilesOf(id)}.ini";
        if (!_client.Exists(templatePath)) return;
        IniSection template = _client.Ini(templatePath).Global;
        float cx = F(template, "centerx"), cz = F(template, "centerz"), w = F(template, "width");
        if (!float.IsNaN(cx)) scene.MapCenterX = cx;
        if (!float.IsNaN(cz)) scene.MapCenterZ = cz;
        if (!float.IsNaN(w)) scene.MapWidth = w;
        var pins = new Dictionary<string, (float X, float Z)>(StringComparer.OrdinalIgnoreCase);
        bool hadMarks = scene.Marks.Count > 0;
        string pinsPath = $"ini/window/map2/{id}.ini";
        if (_client.Exists(pinsPath))
            foreach (IniSection pin in _client.Ini(pinsPath).Sections)
            {
                string key = pin.Get("name")?.Trim() ?? "";
                float px = F(pin, "wx"), pz = F(pin, "wz");
                if (key.Length > 0 && !float.IsNaN(px) && !float.IsNaN(pz)) pins.TryAdd(key, (px, pz));
            }
        foreach (Mark mark in scene.Marks)
        {
            if (pins.TryGetValue(mark.Key, out var at)) { mark.X = at.X; mark.Z = at.Z; continue; }
            float tx = F(template, $"mark{mark.Index}.x"), tz = F(template, $"mark{mark.Index}.y");
            if (!float.IsNaN(tx) && !float.IsNaN(tz)) { mark.X = tx; mark.Z = tz; }
        }
        // an own minimap without marks (Hamburg, London): the exit pins of map2 are the door marks
        foreach (var (key, at) in pins)
        {
            string text = MarkText(key);
            if (scene.Marks.Any(m => string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase)) || !StandInExitPin.IsMatch(text)) continue;
            scene.Marks.Add(new Mark { Index = 100 + scene.Marks.Count, Key = key, Text = text, X = at.X, Z = at.Z });
        }
        // nor any exit pin: the template's marks
        if (!hadMarks && scene.Marks.Count == 0)
            for (int i = 0; i < template.GetInt("mark_count", 0); i++)
            {
                string key = template.Get($"mark{i}.name")?.Trim() ?? "";
                float tx = F(template, $"mark{i}.x"), tz = F(template, $"mark{i}.y");
                if (!float.IsNaN(tx) && !float.IsNaN(tz)) scene.Marks.Add(new Mark { Index = i, Key = key, Text = MarkText(key), X = tx, Z = tz });
            }
    }
}
