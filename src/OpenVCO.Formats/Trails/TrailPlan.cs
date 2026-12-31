using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using OpenVCO.Formats.Scenes;

namespace OpenVCO.Formats.Trails
{
    /// <summary>A trail from above for the minimap: drawn like a map of the time, light ground, hatched slopes, ink where nobody walks.</summary>
    public static class TrailPlan
    {
        public const int Size = 512;

        /// <summary>The square the plan shows: smallest x and z, and its side.</summary>
        public static (float X, float Z, float Side) Area(TrailFile t)
        {
            float w = (t.Land.Columns - 1) * t.Land.Step, d = (t.Land.Rows - 1) * t.Land.Step, side = Math.Max(w, d);
            return (t.Land.X + (w - side) / 2, t.Land.Z + (d - side) / 2, side);
        }

        /// <summary>RGBA, rows top to bottom, turned as 0.70 turns its maps: the smallest z at the top, x growing to the left.</summary>
        public static byte[] Draw(TrailFile t)
        {
            var (x0, z0, side) = Area(t); RoomFile room = t.ReadRoom(); RoomGround g = room.Ground ?? throw new FormatException("no ground"); var grid = room.Grid();
            Vector3 paper = new Vector3(214, 196, 152), shade = new Vector3(168, 146, 104), ink = new Vector3(74, 56, 38), green = new Vector3(122, 128, 84), way = new Vector3(236, 222, 184);
            int path = t.Land.Layers.FindIndex(l => l.Share.Length > 0 && !l.Side);
            var trees = t.Props.Where(p => p.Thing.Size != Vector3.Zero).Select(p => (p.At, R: Math.Max(p.Thing.Size.X, p.Thing.Size.Z) * p.Scale * 0.36f)).ToList();
            var rgba = new byte[Size * Size * 4];
            Parallel.For(0, Size, row =>
            {
                float z = z0 + (row + 0.5f) / Size * side;
                for (int i = 0; i < Size; i++)
                {
                    float x = x0 + side - (i + 0.5f) / Size * side; var c = paper;
                    if (g.LandAt(x, z) is float h)
                    {
                        float slope = Math.Min(1.6f, (float)Math.Sqrt(Math.Pow((g.LandAt(x + 0.6f, z) ?? h) - (g.LandAt(x - 0.6f, z) ?? h), 2) + Math.Pow((g.LandAt(x, z + 0.6f) ?? h) - (g.LandAt(x, z - 0.6f) ?? h), 2)) / 1.2f);
                        if (path > 0) { int k = Math.Min(t.Land.Rows - 1, (int)((z - t.Land.Z) / t.Land.Step)) * t.Land.Columns + Math.Min(t.Land.Columns - 1, (int)((x - t.Land.X) / t.Land.Step)); c = Vector3.Lerp(c, way, t.Land.Layers[path].Share[k] / 255f * 0.8f); }
                        c = Vector3.Lerp(c, shade, Math.Min(1, slope * 0.9f));
                        // steep: strokes, closer the steeper
                        if (slope > 0.77f && (row + i) % 7 < 2 + (int)(slope * 1.5f)) c = Vector3.Lerp(c, ink, 0.55f);
                        else if (!grid.IsWalkable(x, z)) c = Vector3.Lerp(c, shade, 0.35f);
                    }
                    foreach (var tree in trees)
                    {
                        float d = (float)Math.Sqrt((x - tree.At.X) * (x - tree.At.X) + (z - tree.At.Z) * (z - tree.At.Z)) - tree.R * (0.9f + 0.12f * (float)Math.Sin(Math.Atan2(x - tree.At.X, z - tree.At.Z) * 7 + tree.At.X));
                        if (d < -0.12f) c = Vector3.Lerp(c, green, 0.7f); else if (d < 0.05f) c = Vector3.Lerp(c, ink, 0.6f);
                    }
                    foreach (RoomBlock b in room.Blocks)
                    {
                        if (b.HalfX < 0.55f && b.HalfZ < 0.55f && b.Top - b.Bottom > 3) continue; // a trunk: its crown is drawn
                        float d = b.Distance(x, z); if (d <= 0) c = new Vector3(150, 120, 82); else if (d < 0.14f) c = ink;
                    }
                    float edge = Math.Min(Math.Min(row, Size - 1 - row), Math.Min(i, Size - 1 - i)); c *= 0.72f + 0.28f * Math.Min(1, edge / 26f);
                    int at = (row * Size + i) * 4; rgba[at] = (byte)c.X; rgba[at + 1] = (byte)c.Y; rgba[at + 2] = (byte)c.Z; rgba[at + 3] = 255;
                }
            });
            return rgba;
        }
    }
}
