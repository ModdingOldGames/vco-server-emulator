using System.Numerics;
using System.Text.RegularExpressions;

namespace OpenVCO.ContentGen;

/// <summary>
/// Quest NPCs whose position was a guess near the scene spawn [low] stand at their 0.70 world pin when the scene's map2 chart
/// names them (ini/window/map2/&lt;scene&gt;.ini: name key, wx, wz) [high]. The BBO-Wiki crossref (VCO070 quest_places "world pin"
/// rows, docs/research/bbo-wiki-crossref-quests.md) found twelve quest givers and turn-in NPCs 11-147 m from their pin
/// (Tross in Stockholm Suburb, Alk in Athens City, Sandy on Mallorca Beach, Hussein in Alexander City, ...). Only generated
/// NPCs with a spawn-guessed position move, and only when exactly one NPC of the scene has the pin's name; hand-made NPCs and
/// map-mark or researched positions keep theirs. Runs after the quest passes and before KeepNpcsOnOpenGround.
/// </summary>
public sealed partial class Generator
{
    private static readonly Regex SpawnGuess = new(@"near (?:the|its) [\w' ]*spawn \[(?:position )?low\]", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Quest NPCs the sources only place in a city, put into its first scene by our own passes, whose one 0.70 pin lies in
    /// another scene of that city: the instructors of Seville and London stand at the docks, Mellace at the dock of Crete.
    /// They keep their ids; quests name them by id only.
    /// </summary>
    private static readonly Dictionary<(int Scene, string Name), int> PinQuarters = new()
    {
        [(1012001, "Ross Schwimmer")] = 1012002,
        [(1012001, "Seville Combat Instructor")] = 1012002,
        [(1012001, "Seville Trade Instructor")] = 1012002,
        [(1012001, "Seville Logistics Instructor")] = 1012002,
        [(1012001, "Seville Production Instructor")] = 1012002,
        [(1007001, "Joseph Book")] = 1007002,
        [(1007001, "London Combat Instructor")] = 1007002,
        [(1007001, "London Trade Instructor")] = 1007002,
        [(1007001, "London Logistics Instructor")] = 1007002,
        [(1007001, "London Production Instructor")] = 1007002,
        [(1011001, "Russell")] = 1011002,
        [(1505001, "Mellace")] = 1505002,
    };

    private void PlaceQuestNpcsAtWorldPins070()
    {
        int moved = 0, quarters = 0;
        foreach (NpcOut npc in _npcs)
            if (PinQuarters.TryGetValue((npc.Scene, npc.Name), out int quarter) && SpawnGuess.IsMatch(npc.Source ?? "") && ReadWorldChart(quarter).ContainsKey(npc.Name))
            {
                npc.Source += $"; scene {quarter}: his only pin is there (was {npc.Scene})";
                npc.Scene = quarter;
                quarters++;
            }
        foreach (IGrouping<int, NpcOut> scene in _npcs.Where(n => SpawnGuess.IsMatch(n.Source ?? "")).GroupBy(n => n.Scene).ToList())
        {
            if (!_scenes.TryGetValue(scene.Key, out SceneInfo? info) || info.Kind is "ocean" or "offshore") continue;
            Dictionary<string, Vector3> chart = ReadWorldChart(scene.Key);
            if (chart.Count == 0) continue;
            foreach (NpcOut npc in scene)
            {
                if (!PersonPin(npc.Scene, npc.Name, out Vector3 pin, out string label)) continue;
                if (_npcs.Count(n => n.Scene == npc.Scene && Norm(n.Name) == Norm(npc.Name)) != 1) continue;
                if (MathF.Abs(pin.X - npc.X) < 3f && MathF.Abs(pin.Z - npc.Z) < 3f) continue;
                Vector3 at = info.Ground(pin.X, pin.Z, npc.Y);
                string from = $"{npc.X:0.##}, {npc.Z:0.##}";
                npc.X = R2(at.X);
                npc.Y = R2(at.Y);
                npc.Z = R2(at.Z);
                npc.Source = SpawnGuess.Replace(npc.Source!, $"moved from a spawn guess ({from}) to the 0.70 world pin map2/{npc.Scene}.ini {label} [high]", 1);
                moved++;
            }
        }
        _notes.Add($"0.70 quest NPCs moved from a spawn guess to their map2 world pin: {moved}, {quarters} of them in another scene of their city");
    }
}
