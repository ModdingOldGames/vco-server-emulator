using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.Versioning;
using OpenVCO.Formats.Textures;
using OpenVCO.Formats.Ui;

namespace OpenVCO.Dump;

/// <summary>Software compositor for decoded UI windows (for eyeballing; the Unity builder is the real consumer).</summary>
public sealed class UiRenderer(UiLibrary lib)
{
    private readonly Dictionary<string, (int W, int H, byte[] Rgba)?> _textures = new(StringComparer.OrdinalIgnoreCase);
    private byte[] _canvas = [];
    private int _w, _h;

    public bool Outlines { get; set; }
    public string State { get; set; } = "default";
    public int MissingTextures { get; private set; }
    public int MissingDraws { get; private set; }
    public HashSet<string> MissingTextureNames { get; } = new(StringComparer.OrdinalIgnoreCase);

    public byte[] Render(UiElement root, bool onScreen, out int width, out int height)
    {
        bool screen = onScreen || root.Source == UiSource.Screen;
        _w = screen ? Math.Max(1024, root.Width) : Math.Max(1, root.Width);
        _h = screen ? Math.Max(768, root.Height) : Math.Max(1, root.Height);
        _canvas = new byte[_w * _h * 4];
        if (screen)
        {
            for (int y = 0; y < _h; y++)
                for (int x = 0; x < _w; x++)
                {
                    int i = (y * _w + x) * 4;
                    // sea-and-sky stand-in for the 3D scene behind the UI
                    float t = y / (float)_h;
                    _canvas[i] = (byte)(40 + 20 * t); _canvas[i + 1] = (byte)(70 + 30 * t); _canvas[i + 2] = (byte)(100 + 20 * (1 - t)); _canvas[i + 3] = 255;
                }
        }
        int ox = screen && root.Source != UiSource.Screen ? root.X : 0, oy = screen && root.Source != UiSource.Screen ? root.Y : 0;
        if (root.Source == UiSource.Screen) foreach (var c in root.Children) Draw(c, 0, 0, true);
        else Draw(root, ox - root.X, oy - root.Y, true);
        width = _w;
        height = _h;
        return _canvas;
    }

    private void Draw(UiElement e, int px, int py, bool isRoot)
    {
        if (!e.Visible && !isRoot) return;
        int x = px + e.X, y = py + e.Y;
        string? drawName = State switch
        {
            "mousein" => e.DrawMouseIn ?? e.DrawDefault,
            "mousedown" => e.DrawMouseDown ?? e.DrawDefault,
            "disable" => e.DrawDisable ?? e.DrawDefault,
            _ => e.DrawDefault,
        };
        var draw = lib.Draws.Get(drawName);
        if (drawName != null && draw == null) MissingDraws++;
        int w = e.Width > 0 ? e.Width : draw?.Width ?? 0, h = e.Height > 0 ? e.Height : draw?.Height ?? 0;
        if (draw != null) Paint(draw, x, y, w, h);
        if (e.Caption.Length > 0 && OperatingSystem.IsWindows()) DrawText(e, x, y, w, h);
        if (Outlines) Outline(x, y, w, h, e.IsInteractive ? 0xFF00FF00u : e.Kind == UiControlKind.Label ? 0xFF00FFFFu : 0x80FFFF00u);
        foreach (var c in e.Children) Draw(c, x, y, false);
    }

    private void Paint(UiDraw draw, int x, int y, int w, int h)
    {
        if (w <= 0 || h <= 0) return;
        if (draw.Kind == UiDrawKind.Rect)
        {
            if ((draw.Color >> 24) != 0) Fill(x, y, w, h, draw.Color);
            if ((draw.LineColor >> 24) != 0) Outline(x, y, w, h, draw.LineColor);
            return;
        }
        if (draw.Kind != UiDrawKind.Texture) return;
        var tex = Texture(draw);
        if (tex == null)
        {
            MissingTextures++;
            if (draw.Texture != null) MissingTextureNames.Add(draw.Texture);
            Fill(x, y, w, h, 0x50FF00FF);
            Outline(x, y, w, h, 0xC0FF00FF);
            return;
        }
        var (tw, th, rgba) = tex.Value;
        var r = draw.Rect;
        int sw = Math.Max(1, r.Width), sh = Math.Max(1, r.Height);
        uint mod = draw.Color;
        for (int dy = 0; dy < h; dy++)
        {
            int ty = y + dy;
            if (ty < 0 || ty >= _h) continue;
            int sy = r.Top + (int)((long)dy * sh / h);
            if (sy < 0 || sy >= th) continue;
            for (int dx = 0; dx < w; dx++)
            {
                int tx = x + dx;
                if (tx < 0 || tx >= _w) continue;
                int sx = r.Left + (int)((long)dx * sw / w);
                if (sx < 0 || sx >= tw) continue;
                int si = (sy * tw + sx) * 4;
                uint a = (uint)(rgba[si + 3] * ((mod >> 24) & 0xFF) / 255);
                uint cr = (uint)(rgba[si] * ((mod >> 16) & 0xFF) / 255), cg = (uint)(rgba[si + 1] * ((mod >> 8) & 0xFF) / 255), cb = (uint)(rgba[si + 2] * (mod & 0xFF) / 255);
                Blend(tx, ty, (a << 24) | (cr << 16) | (cg << 8) | cb);
            }
        }
    }

    private (int W, int H, byte[] Rgba)? Texture(UiDraw draw)
    {
        string key = draw.Texture ?? "";
        if (_textures.TryGetValue(key, out var cached)) return cached;
        (int, int, byte[])? result = null;
        string? path = lib.TexturePath(draw);
        if (path != null)
        {
            try
            {
                var tx = TxTexture.Load(path);
                result = (tx.Width, tx.Height, tx.DecodeRgba32());
            }
            catch (Exception ex) { Console.Error.WriteLine($"texture {path}: {ex.Message}"); }
        }
        _textures[key] = result;
        return result;
    }

    private void Fill(int x, int y, int w, int h, uint argb)
    {
        for (int dy = 0; dy < h; dy++)
            for (int dx = 0; dx < w; dx++) Blend(x + dx, y + dy, argb);
    }

    private void Outline(int x, int y, int w, int h, uint argb)
    {
        if (w <= 0 || h <= 0) return;
        for (int dx = 0; dx < w; dx++) { Blend(x + dx, y, argb); Blend(x + dx, y + h - 1, argb); }
        for (int dy = 1; dy < h - 1; dy++) { Blend(x, y + dy, argb); Blend(x + w - 1, y + dy, argb); }
    }

    private void Blend(int x, int y, uint argb)
    {
        if (x < 0 || y < 0 || x >= _w || y >= _h) return;
        uint a = argb >> 24;
        if (a == 0) return;
        int i = (y * _w + x) * 4;
        byte r = (byte)(argb >> 16), g = (byte)(argb >> 8), b = (byte)argb;
        if (a == 255) { _canvas[i] = r; _canvas[i + 1] = g; _canvas[i + 2] = b; _canvas[i + 3] = 255; return; }
        uint inv = 255 - a;
        _canvas[i] = (byte)((r * a + _canvas[i] * inv) / 255);
        _canvas[i + 1] = (byte)((g * a + _canvas[i + 1] * inv) / 255);
        _canvas[i + 2] = (byte)((b * a + _canvas[i + 2] * inv) / 255);
        _canvas[i + 3] = (byte)Math.Min(255, _canvas[i + 3] + a * inv / 255 + a);
    }

    [SupportedOSPlatform("windows")]
    private void DrawText(UiElement e, int x, int y, int w, int h)
    {
        int px = lib.Fonts.HeightOf(e.Font);
        int boxW = Math.Max(w, 8), boxH = Math.Max(h, px + 4);
        using var bmp = new Bitmap(boxW, boxH, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
            using var font = new Font("SimSun", px, FontStyle.Regular, GraphicsUnit.Pixel);
            uint c = e.CaptionColor;
            using var brush = new SolidBrush(Color.FromArgb((int)(c >> 24), (int)((c >> 16) & 255), (int)((c >> 8) & 255), (int)(c & 255)));
            using var format = new StringFormat(StringFormatFlags.NoWrap);
            bool centre = e.IsInteractive || (e.AlignMode & 1) != 0;
            format.Alignment = centre ? StringAlignment.Center : StringAlignment.Near;
            format.LineAlignment = e.IsInteractive ? StringAlignment.Center : StringAlignment.Near;
            g.DrawString(e.Caption, font, brush, new RectangleF(e.TextLeft, e.TextTop, boxW - e.TextLeft, boxH - e.TextTop), format);
        }
        var data = bmp.LockBits(new Rectangle(0, 0, boxW, boxH), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var row = new byte[boxW * 4];
        for (int yy = 0; yy < boxH; yy++)
        {
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + yy * data.Stride, row, 0, row.Length);
            for (int xx = 0; xx < boxW; xx++)
            {
                uint argb = (uint)(row[xx * 4 + 3] << 24 | row[xx * 4 + 2] << 16 | row[xx * 4 + 1] << 8 | row[xx * 4]);
                Blend(x + xx, y + yy, argb);
            }
        }
        bmp.UnlockBits(data);
    }
}
