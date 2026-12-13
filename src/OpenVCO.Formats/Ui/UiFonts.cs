using System;
using System.Collections.Generic;
using OpenVCO.Formats.Ini;

namespace OpenVCO.Formats.Ui
{
    /// <summary>
    /// A font from resource/ini/fonts.ini. Two kinds exist: system fonts rasterised by the client into a texture
    /// (window_fontname = SimSun "宋体", Height = pixel size; sections DIALOG, ST12, ST16 ...) and bitmap fonts with a
    /// glyph atlas (Texture = fonts\*.tga, char_X = x,y,w,h; sections INTERFACE, SUBHP).
    /// </summary>
    public sealed class UiFont
    {
        public UiFont(string name) { Name = name; }

        public string Name { get; }
        public int Height { get; internal set; }
        /// <summary>System font face (GBK bytes decoded as Latin-1 unless an encoding was given), null for bitmap fonts.</summary>
        public string? SystemFace { get; internal set; }
        public string? Texture { get; internal set; }
        public int TextureWidth { get; internal set; }
        public int TextureHeight { get; internal set; }
        public int ShadowOffsetX { get; internal set; }
        public int ShadowOffsetY { get; internal set; }
        public bool Shadow { get; internal set; }
        public uint FontColor { get; internal set; } = UiColor.White;
        public int SpaceWidth { get; internal set; }
        /// <summary>Bitmap glyphs: character -> (x, y, w, h) in the font texture.</summary>
        public Dictionary<char, (int X, int Y, int W, int H)> Glyphs { get; } = new Dictionary<char, (int, int, int, int)>();
        public bool IsBitmap => Texture != null;
    }

    public sealed class UiFontTable
    {
        private readonly Dictionary<string, UiFont> _fonts = new Dictionary<string, UiFont>(StringComparer.OrdinalIgnoreCase);

        public IEnumerable<UiFont> All => _fonts.Values;
        public UiFont? Get(string? name) => name != null && _fonts.TryGetValue(name, out var f) ? f : null;

        /// <summary>Pixel height of a font name, defaulting to 12 (ST12) for unknown names.</summary>
        public int HeightOf(string? name) => Get(name)?.Height is int h && h > 0 ? h : 12;

        public static UiFontTable Load(string path, System.Text.Encoding? encoding = null)
        {
            var table = new UiFontTable();
            var ini = IniFile.Load(path, encoding);
            foreach (var s in ini.Sections)
            {
                if (s.Name.Length == 0) continue;
                var font = new UiFont(s.Name)
                {
                    Height = s.GetInt("Height", 0),
                    SystemFace = s.Get("window_fontname"),
                    Texture = s.Get("Texture"),
                    TextureWidth = s.GetInt("Texture_xsize") ?? s.GetInt("tex_width", 0),
                    TextureHeight = s.GetInt("Texture_ysize") ?? s.GetInt("tex_height", 0),
                    ShadowOffsetX = s.GetInt("Shadow_offsetx", 0),
                    ShadowOffsetY = s.GetInt("Shadow_offsety", 0),
                    Shadow = s.HasFlag("Shadow"),
                    SpaceWidth = s.GetInt("Spacebar", 0),
                };
                font.FontColor = UiColor.Parse(s.Get("FontColor"), UiColor.White);
                foreach (var e in s.Entries)
                {
                    if (e.Value == null || !e.Key.StartsWith("char_", StringComparison.OrdinalIgnoreCase) || e.Key.Length < 6) continue;
                    char c = e.Key[5];
                    if (!UiColor.TryParseInts(e.Value, out var v) || v.Length < 4) continue;
                    font.Glyphs[c] = (v[0], v[1], v[2], v[3]);
                }
                table._fonts[s.Name] = font;
            }
            return table;
        }
    }
}
