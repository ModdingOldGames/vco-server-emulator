using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenVCO.Formats.Ini;

namespace OpenVCO.Formats.Actors
{
    /// <summary>
    /// The client's NPC portrait &lt;-&gt; model table (people, ini/objects/32xxxxx.ini). The dialogue portrait is
    /// TEXTURES/interface/icon/&lt;id&gt;.tga and the 3D model is ini/objects/&lt;id&gt;.ini with the same id: the game shows the portrait
    /// of the model it draws. Some object ids have no icon of their own; they reuse the body GM, head GM and texture folder of
    /// another id (3211005 = 3201005 with the "businessman" action set), so that id's icon is their portrait. Some icons are
    /// pixel-identical (3205125 = 3206125 = 3207125); the table only compares models, never pictures.
    /// docs/research/bbo-wiki-crossref-npc-models.md.
    /// </summary>
    public sealed class NpcPortraits
    {
        private readonly Dictionary<int, string> _looks = new Dictionary<int, string>();
        private readonly HashSet<int> _icons = new HashSet<int>();

        private NpcPortraits()
        {
        }

        /// <summary>Object ids of the people family (3200000-3299999) with an ini.</summary>
        public IReadOnlyCollection<int> Models => _looks.Keys;

        /// <summary>Ids that have a portrait icon.</summary>
        public IReadOnlyCollection<int> Portraits => _icons;

        public static NpcPortraits Load(ResourceLocator locator)
        {
            var table = new NpcPortraits();
            string? objects = locator.Find("ini/objects");
            if (objects != null)
                foreach (string path in Directory.EnumerateFiles(objects, "32*.ini"))
                {
                    if (!int.TryParse(Path.GetFileNameWithoutExtension(path), out int id)) continue;
                    IniFile ini = IniFile.Load(path);
                    string body = Norm(ini.Global.Get("MODEL"));
                    if (body.Length == 0) continue;
                    // the rigid head ([HeadT], MODELTYPE 8 with a people GM); hats, weapons and effects are other sections
                    string head = ini.Sections.Skip(1)
                        .Where(s => s.GetInt("MODELTYPE") == 8 && Norm(s.Get("MODEL")).StartsWith("object/32", StringComparison.Ordinal))
                        .Select(s => Norm(s.Get("MODEL"))).FirstOrDefault() ?? "";
                    table._looks[id] = body + "|" + head + "|" + Norm(ini.Global.Get("TEX1"));
                }
            string? icons = locator.Find("TEXTURES/interface/icon");
            if (icons != null)
                foreach (string path in Directory.EnumerateFiles(icons, "32*"))
                {
                    string name = Path.GetFileName(path);
                    int dot = name.IndexOf('.');
                    if (dot > 0 && int.TryParse(name.Substring(0, dot), out int id)) table._icons.Add(id);
                }
            return table;
        }

        /// <summary>True when ini/objects/&lt;id&gt;.ini is a person (body GM).</summary>
        public bool HasModel(int id) => _looks.ContainsKey(id);

        /// <summary>True when TEXTURES/interface/icon/&lt;id&gt;.tga exists.</summary>
        public bool HasPortrait(int id) => _icons.Contains(id);

        /// <summary>Body GM | head GM | texture folder of a model, or null when the id is no person.</summary>
        public string? Look(int model) => _looks.TryGetValue(model, out string? look) ? look : null;

        /// <summary>The portrait the game shows for a model: its own icon, else the lowest icon id with the same look; 0 when none.</summary>
        public int PortraitOf(int model)
        {
            if (_icons.Contains(model)) return model;
            string? look = Look(model);
            if (look == null) return 0;
            return _looks.Where(p => p.Value == look && _icons.Contains(p.Key)).Select(p => p.Key).DefaultIfEmpty(0).Min();
        }

        /// <summary>The model drawn for a portrait: the object with the portrait's id; 0 when the icon has no object.</summary>
        public int ModelOf(int portrait) => _looks.ContainsKey(portrait) ? portrait : 0;

        /// <summary>True when the portrait shown (photo, or the model id when photo is 0) belongs to the model.</summary>
        public bool Agree(int model, int photo)
        {
            int shown = photo != 0 ? photo : model;
            string? look = Look(model);
            return look != null && _icons.Contains(shown) && (shown == model || Look(shown) == look);
        }

        private static string Norm(string? path) => (path ?? "").Trim().Replace('\\', '/').ToLowerInvariant().TrimEnd('/');
    }
}
