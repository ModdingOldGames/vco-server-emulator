using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Formats.Ini;

namespace OpenVCO.Formats.Ui
{
    /// <summary>Integer rectangle in left/top/right/bottom form (right/bottom exclusive), as written in draw.ini.</summary>
    public readonly struct UiRect
    {
        public UiRect(int left, int top, int right, int bottom)
        {
            Left = left; Top = top; Right = right; Bottom = bottom;
        }

        public int Left { get; }
        public int Top { get; }
        public int Right { get; }
        public int Bottom { get; }
        public int Width => Right - Left;
        public int Height => Bottom - Top;
        public bool IsEmpty => Width <= 0 || Height <= 0;

        public override string ToString() => Left + "," + Top + "," + Right + "," + Bottom;

        /// <summary>Parses "l,t,r,b" (spaces allowed). Missing trailing values are 0.</summary>
        public static bool TryParse(string? text, out UiRect rect)
        {
            rect = default;
            if (!UiColor.TryParseInts(text, out var v) || v.Length < 2) return false;
            rect = new UiRect(v[0], v[1], v.Length > 2 ? v[2] : 0, v.Length > 3 ? v[3] : 0);
            return true;
        }
    }

    /// <summary>Colour helpers: the client writes colours as "A,R,G,B" decimal or "0xAARRGGBB".</summary>
    public static class UiColor
    {
        public const uint White = 0xFFFFFFFF;

        /// <summary>Parses "A,R,G,B" or "0xAARRGGBB" into 0xAARRGGBB.</summary>
        public static bool TryParse(string? text, out uint argb)
        {
            argb = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string t = text!.Trim();
            if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return uint.TryParse(t.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out argb);
            if (!TryParseInts(t, out var v)) return false;
            if (v.Length == 4) { argb = ((uint)Clamp(v[0]) << 24) | ((uint)Clamp(v[1]) << 16) | ((uint)Clamp(v[2]) << 8) | (uint)Clamp(v[3]); return true; }
            if (v.Length == 3) { argb = 0xFF000000u | ((uint)Clamp(v[0]) << 16) | ((uint)Clamp(v[1]) << 8) | (uint)Clamp(v[2]); return true; }
            if (v.Length == 1) { argb = (uint)v[0]; return true; }
            return false;
        }

        public static uint Parse(string? text, uint fallback) => TryParse(text, out uint c) ? c : fallback;

        private static int Clamp(int v) => v < 0 ? 0 : v > 255 ? 255 : v;

        /// <summary>Splits a comma list of integers, ignoring blanks and trailing junk such as "1,2,3,4 ;comment".</summary>
        public static bool TryParseInts(string? text, out int[] values)
        {
            values = Array.Empty<int>();
            if (string.IsNullOrWhiteSpace(text)) return false;
            // an inline comment ends the list: "0,0,0,0   ;//128,25,25,25" (0.70 UI/draw/draw.ini mlist_ebook) is transparent
            int comment = text!.IndexOf(';');
            int slashes = text.IndexOf("//", StringComparison.Ordinal);
            if (slashes >= 0 && (comment < 0 || slashes < comment)) comment = slashes;
            if (comment >= 0) text = text.Substring(0, comment);
            var parts = text.Split(',');
            var list = new List<int>(parts.Length);
            foreach (string raw in parts)
            {
                string p = raw.Trim();
                int cut = p.IndexOfAny(new[] { ' ', '\t', ';', '/' });
                if (cut > 0) p = p.Substring(0, cut);
                if (p.Length == 0) continue;
                if (!IniFile.TryParseInt(p, out int v)) return false;
                list.Add(v);
            }
            values = list.ToArray();
            return values.Length > 0;
        }
    }

    public enum UiDrawKind
    {
        Unknown,
        /// <summary>A sub-rectangle of an interface texture.</summary>
        Texture,
        /// <summary>A filled rectangle (color) with an optional 1-pixel border (linecolor); rect gives the size.</summary>
        Rect,
        /// <summary>Animated texture sequence (declared by the format comment, unused in 1.21 data).</summary>
        Ifl,
        /// <summary>3D model primitive (declared by the format comment, unused in 1.21 data).</summary>
        Model,
    }

    /// <summary>One "draw" primitive (图元): what a control paints for one of its states.</summary>
    public sealed class UiDraw
    {
        public UiDraw(string name) { Name = name; }

        public string Name { get; }
        public UiDrawKind Kind { get; internal set; }
        /// <summary>Texture path relative to resource/TEXTURES without ".tx", e.g. "interface\part2.tga".</summary>
        public string? Texture { get; internal set; }
        /// <summary>Source rectangle (texture) or size (rect: 0,0,w,h).</summary>
        public UiRect Rect { get; internal set; }
        /// <summary>Blend colour for textures (default white) / fill colour for rects, 0xAARRGGBB.</summary>
        public uint Color { get; internal set; } = UiColor.White;
        public bool HasColor { get; internal set; }
        /// <summary>Border colour for rect primitives; 0 = none.</summary>
        public uint LineColor { get; internal set; }
        /// <summary>File that defined (or last overrode) this primitive.</summary>
        public string Source { get; internal set; } = string.Empty;
        public int Width => Rect.Width;
        public int Height => Rect.Height;

        public override string ToString() => Kind == UiDrawKind.Texture ? $"{Name}: {Texture} [{Rect}]" : $"{Name}: {Kind} {Rect.Width}x{Rect.Height} #{Color:X8}";
    }

    /// <summary>
    /// All draw primitives. Sources, in load order (later files override earlier sections key by key):
    /// resource/ini/window/draw.ini, resource/ini/window/draw_En1-8.ow (English-build rect patches),
    /// resource/UI/draw/*.ini (primitives added for the XML dialogs).
    /// </summary>
    public sealed class UiDrawTable
    {
        private readonly Dictionary<string, UiDraw> _draws = new Dictionary<string, UiDraw>(StringComparer.OrdinalIgnoreCase);

        public int Count => _draws.Count;
        public IEnumerable<UiDraw> All => _draws.Values;

        public UiDraw? Get(string? name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            return _draws.TryGetValue(name!.Trim(), out var d) ? d : null;
        }

        public bool Contains(string? name) => Get(name) != null;

        /// <summary>Adds or patches primitives from one INI file. Returns the number of sections applied.</summary>
        public int Load(string path, string? sourceName = null)
        {
            var ini = IniFile.Load(path);
            int count = 0;
            foreach (var section in ini.Sections)
            {
                if (section.Name.Length == 0 || section.Entries.Count == 0) continue;
                if (!_draws.TryGetValue(section.Name, out var draw))
                {
                    draw = new UiDraw(section.Name);
                    _draws[section.Name] = draw;
                }
                Apply(draw, section);
                draw.Source = sourceName ?? path;
                count++;
            }
            return count;
        }

        private static void Apply(UiDraw draw, IniSection section)
        {
            string? type = section.Get("type");
            if (type != null)
            {
                switch (type.Trim().ToLowerInvariant())
                {
                    case "texture": draw.Kind = UiDrawKind.Texture; break;
                    case "rect": draw.Kind = UiDrawKind.Rect; break;
                    case "ifl": draw.Kind = UiDrawKind.Ifl; break;
                    case "gm": draw.Kind = UiDrawKind.Model; break;
                    default: draw.Kind = UiDrawKind.Unknown; break;
                }
            }
            string? texture = section.Get("texture");
            if (texture != null) draw.Texture = texture.Trim().Replace("\\\\", "\\");
            if (UiRect.TryParse(section.Get("rect"), out var rect)) draw.Rect = rect;
            if (UiColor.TryParse(section.Get("color"), out uint color)) { draw.Color = color; draw.HasColor = true; }
            if (UiColor.TryParse(section.Get("linecolor"), out uint line)) draw.LineColor = line;
            if (draw.Kind == UiDrawKind.Unknown && type == null)
                draw.Kind = draw.Texture != null ? UiDrawKind.Texture : draw.HasColor ? UiDrawKind.Rect : UiDrawKind.Unknown;
        }

        public static UiDrawTable LoadDefault(ResourceLocator locator)
        {
            var table = new UiDrawTable();
            foreach (string rel in new[] { "ini/window/draw.ini", "ini/window/draw_En1-8.ow" })
            {
                string? p = locator.Find(rel);
                if (p != null) table.Load(p, rel);
            }
            string? folder = locator.Find("UI/draw");
            if (folder != null && System.IO.Directory.Exists(folder))
            {
                var files = new List<string>(System.IO.Directory.GetFiles(folder, "*.ini"));
                files.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string f in files) table.Load(f, "UI/draw/" + System.IO.Path.GetFileName(f));
            }
            return table;
        }
    }
}
