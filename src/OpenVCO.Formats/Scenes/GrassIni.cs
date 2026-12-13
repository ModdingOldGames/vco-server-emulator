using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using OpenVCO.Formats.Ini;

namespace OpenVCO.Formats.Scenes
{
    /// <summary>One <c>[n]</c> section of ini/grass.ini; n is the <c>grass=</c> value of a scene MODEL section.</summary>
    public sealed class GrassType
    {
        public int Index { get; set; }
        /// <summary>texture= (TEXTURES-relative, e.g. "grass\\grass.tga"; the doubled backslash is literal in the file).</summary>
        public string Texture { get; set; } = string.Empty;
        /// <summary>technique= (absent in every shipped section; the draw call always uses the "Grass" block).</summary>
        public string? Technique { get; set; }
        /// <summary>BlockDist: cell size in world units (client default 1.0).</summary>
        public float BlockDist { get; set; } = 1f;
        /// <summary>GrassFrameWidth: atlas columns (client default 4; must be a power of two).</summary>
        public int FrameColumns { get; set; } = 4;
        /// <summary>GrassFrameHigh: atlas rows (client default 4; must be a power of two).</summary>
        public int FrameRows { get; set; } = 4;
        /// <summary>GrassMaxWidth: the largest HALF width of a quad (client default 0.4).</summary>
        public float MaxWidth { get; set; } = 0.4f;
        /// <summary>GrassMaxHigh: the largest quad height (client default 0.7).</summary>
        public float MaxHeight { get; set; } = 0.7f;

        /// <summary>Texture with the doubled backslashes collapsed and '/' separators ("grass/grass.tga").</summary>
        public string TexturePath
        {
            get
            {
                string path = Texture.Replace('\\', '/');
                while (path.Contains("//")) path = path.Replace("//", "/");
                return path.Trim('/');
            }
        }

        /// <summary>Radius in cells of the square the client walks around the camera: trunc(100 / BlockDist + 0.5) + 1.</summary>
        public int ViewRadiusCells => (int)(GrassRendering.ViewDistance / BlockDist + 0.5f) + 1;

        public override string ToString() =>
            string.Format(CultureInfo.InvariantCulture, "[{0}] {1} block {2} frames {3}x{4} max {5}x{6}", Index, Texture, BlockDist, FrameColumns, FrameRows, MaxWidth, MaxHeight);
    }

    /// <summary>resource/ini/grass.ini: grass types by section number (read by EffectAction.dll with the defaults above).</summary>
    public sealed class GrassIni
    {
        public const string RelativePath = "ini/grass.ini";

        public Dictionary<int, GrassType> Types { get; } = new Dictionary<int, GrassType>();

        /// <summary>The type for a <c>grass=</c> value, or a type with the client defaults when the section is missing.</summary>
        public GrassType Get(int index) => Types.TryGetValue(index, out var type) ? type : new GrassType { Index = index };

        public static GrassIni Load(string path) => Parse(IniFile.Load(path));

        public static GrassIni Parse(IniFile ini)
        {
            var result = new GrassIni();
            foreach (var section in ini.Sections)
            {
                if (!int.TryParse(section.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)) continue;
                var type = new GrassType
                {
                    Index = index,
                    Texture = section.Get("texture") ?? string.Empty,
                    Technique = section.Get("technique"),
                    BlockDist = section.GetFloat("BlockDist", 1f),
                    FrameColumns = section.GetInt("GrassFrameWidth", 4),
                    FrameRows = section.GetInt("GrassFrameHigh", 4),
                    MaxWidth = section.GetFloat("GrassMaxWidth", 0.4f),
                    MaxHeight = section.GetFloat("GrassMaxHigh", 0.7f),
                };
                if (type.BlockDist <= 0 || type.FrameColumns <= 0 || type.FrameRows <= 0)
                    throw new FormatException("grass.ini [" + section.Name + "] has a non-positive BlockDist or frame count.");
                if (!result.Types.ContainsKey(index)) result.Types.Add(index, type);
            }
            return result;
        }
    }

    /// <summary>
    /// The original client's grass draw constants (0.70 EffectAction.dll, AncGrass). See docs/formats.md
    /// "Grass rendering (original)" for the full vertex recipe.
    /// </summary>
    public static class GrassRendering
    {
        /// <summary>Cells whose centre is this far (XZ) from the camera or further are skipped.</summary>
        public const float ViewDistance = 100f;
        /// <summary>Below this distance every tuft is drawn at full size.</summary>
        public const float FullDetailDistance = 20f;
        /// <summary>LOD parameter t = (distance - 20) * 0.0125, so t reaches 1 at the view distance.</summary>
        public const float LodDistanceScale = 0.0125f;
        public const float LodExponent = 0.8f;
        public const float LodLevels = 3.9999f;
        /// <summary>D3D alpha reference of the Grass technique (alpha test + srcalpha/invsrcalpha blending, no culling).</summary>
        public const int AlphaReference = 80;
        /// <summary>Characters push grass away within this XZ distance (engine grass behaviour; VCO's AncGrass uses one lean
        /// point, see docs/formats.md).</summary>
        public const float CharacterPushRadius = 0.8f;
        /// <summary>... and only when the tuft root is within this height of the character.</summary>
        public const float CharacterPushMaxHeight = 0.7f;
        /// <summary>The cell box is padded by this many MaxWidth on each side in XZ before the frustum test.</summary>
        public const float CullPaddingWidths = 2f;
        /// <summary>Per-phase angular speeds of the six wind phases (radians per second per unit wind, times 3).</summary>
        public static readonly float[] WindPhaseSpeeds = { 0.8f, 0.73f, 0.04f, 0.02f, 0.033f, 0.024f };
        /// <summary>Initial values of the six wind phases.</summary>
        public static readonly float[] WindPhaseStart = { 0.1f, 0.51f, 0.01f, -0.2f, 0.03f, 0.04f };

        /// <summary>
        /// LOD level (0..3) and the shrink factor for a cell at an XZ distance from the camera, or null when culled.
        /// Tufts with IndexInCell &lt; CountAtLod(level+1) keep full height; the rest of CountAtLod(level) are drawn
        /// with height * Shrink; tufts past CountAtLod(level) are not drawn.
        /// </summary>
        public static (int Level, float Shrink)? Lod(float distance)
        {
            if (distance * distance >= ViewDistance * ViewDistance) return null;
            float t = (distance - FullDetailDistance) * LodDistanceScale;
            if (t < 0) t = 0;
            float f = (float)Math.Pow(t, LodExponent) * LodLevels;
            int level = (int)f;
            if (level < 0) level = 0;
            if (level > 3) level = 3;
            float shrink = 1f - (f - level);
            if (shrink > 1f) shrink = 1f;
            if (shrink < 0f) shrink = 0f;
            return (level, shrink);
        }
    }
}
