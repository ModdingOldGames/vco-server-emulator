using System.Collections.Generic;

namespace OpenVCO.Formats.Scenes
{
    /// <summary>
    /// Taverns and churches the 0.70 client names but ships no scene for. Their minimap files exist
    /// (ini/window/map/&lt;id&gt;.ini, map2/&lt;id&gt;.ini with the tavern keeper and the guests), and so does the door object
    /// (ini/objects/&lt;id&gt;.ini), but there is no ini/scenes/&lt;id&gt;.ini, no MODELS/scene/&lt;nnn&gt;/&lt;nnn&gt; and no PATH/&lt;id&gt;.path,
    /// in 0.70 or in either BBO 1.9 copy. The map2 pins show which interior each one was drawn for: the
    /// exit pin of every European tavern sits at (-8.04, -19.68), the Genoa Tavern's; the Arab ones at (43.18, 8.36), the
    /// Istanbul Tavern's; Africa's at (-28.63, 12.48), the Crete Tavern's; India's and the Indies' at (-28.46, 12.65), the
    /// Tourane Tavern's; Quanzhou and Zhigu at (39.92, -4.85), Beijing's; Nagasaki at (24.48, -0.89), Edo's; the London
    /// church at (-1.80, 0.07) beside the Athens Church's (-1.21, 0.13), the Beirut mosque at the Istanbul church's
    /// (-27, 0). BBO's live Athens Tavern (survey 2026-12-15) is the Genoa Tavern room with its own scene id.
    /// OpenVCO builds each from its template's scene files and keeps its own id, name, minimap and NPCs [our addition:
    /// the original's mechanism for this is not traced]. Barcelona and Venice have a church door in the city but no 0.70
    /// church data at all: they take the Athens Church as well [our addition].
    /// </summary>
    public static class SceneStandIns
    {
        public static readonly IReadOnlyDictionary<int, int> Templates = new Dictionary<int, int>
        {
            // European taverns: the Genoa Tavern (1018004)
            [1001004] = 1018004, [1003004] = 1018004, [1004004] = 1018004, [1007004] = 1018004, [1008004] = 1018004,
            [1010004] = 1018004, [1011004] = 1018004, [1012004] = 1018004, [1016004] = 1018004, [1022004] = 1018004,
            [1024004] = 1018004, [1035004] = 1018004, [1036004] = 1018004, [1037004] = 1018004,
            // North Africa, the Levant and Arabia: the Istanbul Tavern (1026004)
            [1030004] = 1026004, [1032004] = 1026004, [1033004] = 1026004, [1034004] = 1026004,
            [1044004] = 1026004, [1045004] = 1026004, [1046004] = 1026004, [1047004] = 1026004,
            // West and East Africa, Corsica, Tortuga: the Crete Tavern (1505004)
            [1038004] = 1505004, [1039004] = 1505004, [1040004] = 1505004, [1041004] = 1505004, [1042004] = 1505004,
            [1043004] = 1505004, [1504004] = 1505004, [1521004] = 1505004,
            // India and the Indies: the Tourane Tavern (1052004)
            [1048004] = 1052004, [1049004] = 1052004, [1050004] = 1052004, [1051004] = 1052004,
            // China and Japan
            [1053004] = 1058004, [1057004] = 1058004, [1055004] = 1056004,
            // churches and the mosque
            [1007006] = 1024006, [1016006] = 1024006, [1022006] = 1024006, [1030006] = 1026006,
        };

        /// <summary>The scene whose files build &lt;paramref name="sceneId"/&gt;: its template, or the scene itself.</summary>
        public static int FilesOf(int sceneId) => Templates.TryGetValue(sceneId, out int template) ? template : sceneId;

        public static bool IsStandIn(int sceneId) => Templates.ContainsKey(sceneId);
    }
}
