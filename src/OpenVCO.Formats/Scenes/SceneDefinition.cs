using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats.Ini;

namespace OpenVCO.Formats.Scenes
{
    /// <summary>One <c>[MODELn]</c> section of a scene INI.</summary>
    public sealed class SceneModelEntry
    {
        public string SectionName { get; set; } = string.Empty;
        /// <summary>Base file name without extension (FILENAME=), e.g. "1001001", "walk_patch", "locator".</summary>
        public string FileName { get; set; } = string.Empty;
        /// <summary>Folder under resource/MODELS (MODELPATH=), backslash separated, e.g. "SCENE\001\001\".</summary>
        public string ModelPath { get; set; } = string.Empty;
        /// <summary>Folders under resource/TEXTURES searched for this model's textures (TEXPATH1..n=).</summary>
        public List<string> TexturePaths { get; } = new List<string>();
        /// <summary>Folder under resource/MODELS holding the baked-light .col files (LIGHTPATH=), or null.</summary>
        public string? LightPath { get; set; }
        /// <summary>Shader/technique name (Technic=): island, alpha5, grass, water, ...</summary>
        public string? Technique { get; set; }
        public bool IsMainModel { get; set; }
        /// <summary>False for helper geometry (walk_patch, locator, sound) marked <c>Unvisible</c>.</summary>
        public bool Visible { get; set; } = true;
        public bool IsCameraPatch { get; set; }
        /// <summary>UV scrolling (<c>UVSlide</c> flag with U0/V0 speeds).</summary>
        public bool UVSlide { get; set; }
        public float U0 { get; set; }
        public float V0 { get; set; }
        /// <summary>LayerAdd= list (e.g. "sun_trace:12;shadow:12").</summary>
        public string? LayerAdd { get; set; }
        /// <summary>All keys of the section, for anything not mapped above (grass, MOTIVE, AREA, MAST#, ...).</summary>
        public IniSection Section { get; set; } = null!;

        /// <summary>Relative model file path under resource/MODELS ("SCENE/001/001/1001001.GM").</summary>
        public string ModelFile => ScenePaths.Combine(ModelPath, FileName + ".GM");

        public override string ToString() => SectionName + ": " + ModelFile;
    }

    /// <summary>
    /// Scene definition from resource/ini/scenes/&lt;sceneId&gt;.ini: header flags (CITY, SEA, ISLAND, LOCATION, WEATHER),
    /// header keys (VIDICON, FOGTYPE, WEATHERINI, SCENEPIC, SOUNDPEACE, AMBIENT, premodelN...) and the list of models.
    /// Scene models carry no transform: their vertices are already in scene (world) coordinates.
    /// </summary>
    public sealed class SceneDefinition
    {
        public int SceneId { get; set; }
        public IniFile Ini { get; set; } = null!;
        public List<SceneModelEntry> Models { get; } = new List<SceneModelEntry>();
        /// <summary>premodelN = "object\4002031;object\" pairs (model, texture folder) the client preloads.</summary>
        public List<(string Model, string TexturePath)> PreloadModels { get; } = new List<(string, string)>();

        public IniSection Header => Ini.Global;
        public bool IsCity => Header.HasFlag("CITY");
        public bool IsSea => Header.HasFlag("SEA");
        public bool IsIsland => Header.HasFlag("ISLAND");
        public bool HasWeather => Header.HasFlag("WEATHER");
        public bool IsLocation => Header.HasFlag("LOCATION");
        public string? FogType => Header.Get("FOGTYPE");
        public string? WeatherIni => Header.Get("WEATHERINI");
        public string? Camera => Header.Get("VIDICON");
        public string? ScenePicture => Header.Get("SCENEPIC");
        public string? PeaceMusic => Header.Get("SOUNDPEACE");
        public string? BattleMusic => Header.Get("SOUNDATTACK");

        /// <summary>The walkable surface model ("walk_patch", "walkpatch" or "walk"), if any.</summary>
        public SceneModelEntry? WalkPatch
        {
            get
            {
                foreach (string name in new[] { "walk_patch", "walkpatch", "walk" })
                    foreach (var model in Models)
                        if (string.Equals(model.FileName, name, StringComparison.OrdinalIgnoreCase)) return model;
                return null;
            }
        }

        public static SceneDefinition Load(string path)
        {
            int.TryParse(Path.GetFileNameWithoutExtension(path), out int id);
            return Parse(IniFile.Load(path), id);
        }

        public static SceneDefinition Parse(IniFile ini, int sceneId = 0)
        {
            var scene = new SceneDefinition { Ini = ini, SceneId = sceneId };
            foreach (var entry in ini.Global.Entries)
            {
                if (entry.Value == null || !entry.Key.StartsWith("premodel", StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(entry.Key, "premodelnum", StringComparison.OrdinalIgnoreCase)) continue;
                var parts = entry.Value.Split(';');
                scene.PreloadModels.Add((parts[0].Trim(), parts.Length > 1 ? parts[1].Trim() : string.Empty));
            }
            foreach (var section in ini.Sections)
            {
                if (!section.Name.StartsWith("MODEL", StringComparison.OrdinalIgnoreCase)) continue;
                string? fileName = section.Get("FILENAME");
                if (string.IsNullOrEmpty(fileName)) continue;
                var model = new SceneModelEntry
                {
                    SectionName = section.Name,
                    FileName = fileName!,
                    ModelPath = section.Get("MODELPATH") ?? string.Empty,
                    LightPath = section.Get("LIGHTPATH"),
                    Technique = section.Get("Technic"),
                    IsMainModel = section.HasFlag("MainModel"),
                    Visible = !section.HasFlag("Unvisible"),
                    IsCameraPatch = section.GetInt("IsCamPatch", 0) != 0,
                    UVSlide = section.HasFlag("UVSlide"),
                    U0 = section.GetFloat("U0", 0),
                    V0 = section.GetFloat("V0", 0),
                    LayerAdd = section.Get("LayerAdd"),
                    Section = section,
                };
                for (int i = 1; i <= 8; i++)
                {
                    string? texturePath = section.Get("TEXPATH" + i);
                    if (!string.IsNullOrEmpty(texturePath)) model.TexturePaths.Add(texturePath!);
                }
                scene.Models.Add(model);
            }
            return scene;
        }
    }

    public static class ScenePaths
    {
        /// <summary>Joins client-style (backslash) path pieces with '/' separators.</summary>
        public static string Combine(params string[] parts)
        {
            var result = new System.Text.StringBuilder();
            foreach (string raw in parts)
            {
                if (string.IsNullOrEmpty(raw)) continue;
                string part = raw.Replace('\\', '/').Trim('/');
                if (part.Length == 0) continue;
                if (result.Length > 0) result.Append('/');
                result.Append(part);
            }
            return result.ToString();
        }
    }
}
