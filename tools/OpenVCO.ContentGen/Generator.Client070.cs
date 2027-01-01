using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

/// <summary>Differences of the 0.70 (2009) client data that the generator has to know about (docs/client-070-diff.md).</summary>
public sealed partial class Generator
{
    private readonly Dictionary<int, IniSection?> _mapSections = new();

    /// <summary>
    /// 0.70 scenes nobody walks into: player colonies 1701xxx-1704xxx (DlgChooseColonieHafenStyle / DlgChooseCityName;
    /// loading pictures zming01-05 = colony), the arenas 1602400/1602401, the church 1099006 (CamPos BigChurch/SmallChurch
    /// camera paths, ceremony scene) and the unnamed instances 1602201/1602303. The server moves players there by script.
    /// </summary>
    public static bool EnteredByServer070(int scene)
        => scene / 1000 is >= 1701 and <= 1704 || scene is 1602400 or 1602401 or 1099006 or 1602201 or 1602303;

    /// <summary>
    /// Scene groups whose layout breaks the 1.21 rule "one group = one port": the 0.70 New World group 1603 holds six
    /// separate ports (each a sea scene with its own Docker: Seward, Cruz, Salinas, Magellan Supply Station, San Francisco,
    /// San Diego; world map 1000003 marks each by name), the rain-forest chain 1602101-1602104 runs from Salinas to Cruz,
    /// and the colony groups 1701-1704 have no names in the client. Called before marks are classified.
    /// </summary>
    private void Curate070Scenes()
    {
        foreach (SceneInfo scene in _scenes.Values)
        {
            int group = scene.Id / 1000;
            if (group == 1603 && scene.Name.Length > 0 && !scene.Name.StartsWith("Unknown", StringComparison.Ordinal))
            {
                scene.Place = scene.Name;
                scene.Kind = "dock";
            }
            else if (scene.Id is >= 1602101 and <= 1602104)
                scene.Place = "Salinas";
            else if (group is >= 1701 and <= 1704)
            {
                scene.Name = $"Colony {group - 1700} stage {scene.Suffix}";
                scene.Place = scene.Name;                                   // one place per scene: no docks/sailing between them
            }
            else if (scene.Id == 1099006 && scene.Name.StartsWith("Unknown", StringComparison.Ordinal))
            {
                scene.Place = "Church";
                scene.Name = "Ceremony Church";
            }
            else if (EnteredByServer070(scene.Id))
                scene.Place = scene.Name;
            // two walked maps whose files hold no name: what they are, as Genoa Cave and Beirut Cave [ours]
            else if (scene.Id == 1033008) scene.Name = "Tripoli Cave";
            else if (scene.Id == 1030009) scene.Name = "Beirut Outskirts";
        }
    }

    /// <summary>
    /// 0.70 city maps add named-NPC marks (mission givers, Evaluation Masters, Merchant's Alliance principals, instance
    /// envoys) drawn with interface\part34.tga icons (rects 4,7,22,26 and 22,7,41,26); 1.21 marks all use part9.tga.
    /// They are people, not exits: Kind "person".
    /// </summary>
    private bool IsNpcIconMark(SceneInfo scene, Mark mark)
    {
        if (!_mapSections.TryGetValue(scene.Id, out IniSection? map))
        {
            string path = $"ini/window/map/{scene.Id}.ini";
            map = _client.Exists(path) ? _client.Ini(path).Global : null;
            _mapSections[scene.Id] = map;
        }
        string? image = map?.Get($"mark{mark.Index}.image");
        return image != null && image.Replace("\\\\", "\\").EndsWith("part34.tga", StringComparison.OrdinalIgnoreCase);
    }
}
