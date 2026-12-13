using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Formats.Ini;

namespace OpenVCO.Formats.Effects
{
    /// <summary>
    /// One weapon-trail style of <c>resource/ini/blade.ini</c> (SaberArc.dll), section <c>[bladeN_M]</c>: N the style and M
    /// 0..9 (an alpha ramp, probably the refine level). <c>alpha1/red1/green1/blue1</c> are the head colour,
    /// <c>alpha2/red2/green2/blue2</c> the tail colour (0..255), <c>life time</c> (note the space; the engine keeps inner
    /// spaces of INI keys) the trail life, <c>texture</c> a TEXTURES-relative image. The engine's own default life is
    /// 0.15 s (docs/formats.md "blade.ini").
    /// </summary>
    public sealed class BladeStyle
    {
        /// <summary>The engine default trail life when the section has none (seconds).</summary>
        public const float DefaultLifeSeconds = 0.15f;
        /// <summary>Trail samples kept per blade.</summary>
        public const int Samples = 64;

        public string Name { get; set; } = string.Empty;
        /// <summary>N of <c>bladeN_M</c> (0 when the name has another form, e.g. <c>seafoam_0</c>).</summary>
        public int Style { get; set; }
        /// <summary>M of <c>bladeN_M</c>.</summary>
        public int Level { get; set; }
        /// <summary>Head colour as 0xAARRGGBB.</summary>
        public uint HeadColor { get; set; } = 0xFFFFFFFF;
        /// <summary>Tail colour as 0xAARRGGBB.</summary>
        public uint TailColor { get; set; } = 0xFFFFFFFF;
        /// <summary><c>life time</c> as written (null when absent; 10000 in blade1_0, unit probably milliseconds).</summary>
        public float? LifeTime { get; set; }
        public string? Texture { get; set; }

        /// <summary>Colour at a trail age share 0 (head) .. 1 (tail), each channel interpolated.</summary>
        public uint ColorAt(float share)
        {
            share = Math.Max(0f, Math.Min(1f, share));
            uint result = 0;
            for (int shift = 0; shift < 32; shift += 8)
            {
                float a = (HeadColor >> shift) & 0xFF, b = (TailColor >> shift) & 0xFF;
                result |= (uint)Math.Round(a + (b - a) * share) << shift;
            }
            return result;
        }

        public static BladeStyle FromSection(IniSection section)
        {
            var s = new BladeStyle
            {
                Name = section.Name,
                HeadColor = Argb(section, "1"),
                TailColor = Argb(section, "2"),
                LifeTime = section.GetFloat("life time"),
                Texture = section.Get("texture"),
            };
            string name = section.Name;
            int underscore = name.LastIndexOf('_');
            if (underscore > 0)
            {
                int.TryParse(name.Substring(underscore + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int level);
                s.Level = level;
                string head = name.Substring(0, underscore);
                if (head.StartsWith("blade", StringComparison.OrdinalIgnoreCase))
                {
                    int.TryParse(head.Substring(5), NumberStyles.Integer, CultureInfo.InvariantCulture, out int style);
                    s.Style = style;
                }
            }
            return s;
        }

        private static uint Argb(IniSection section, string suffix)
        {
            uint Channel(string key) => (uint)Math.Max(0, Math.Min(255, section.GetInt(key + suffix, 255)));
            return (Channel("alpha") << 24) | (Channel("red") << 16) | (Channel("green") << 8) | Channel("blue");
        }
    }

    /// <summary><c>resource/ini/blade.ini</c>.</summary>
    public sealed class BladeIni
    {
        public Dictionary<string, BladeStyle> Styles { get; } = new Dictionary<string, BladeStyle>(StringComparer.OrdinalIgnoreCase);

        public BladeStyle? Find(string name) => Styles.TryGetValue(name, out var s) ? s : null;
        public BladeStyle? Find(int style, int level) => Find("blade" + style.ToString(CultureInfo.InvariantCulture) + "_" + level.ToString(CultureInfo.InvariantCulture));

        public static BladeIni Load(string path) => Parse(IniFile.Load(path));

        public static BladeIni Parse(IniFile ini)
        {
            var result = new BladeIni();
            for (int i = 1; i < ini.Sections.Count; i++)
                if (!result.Styles.ContainsKey(ini.Sections[i].Name)) result.Styles[ini.Sections[i].Name] = BladeStyle.FromSection(ini.Sections[i]);
            return result;
        }
    }
}
