using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;
using OpenVCO.Formats.Scenes;

namespace OpenVCO.Formats.Trails
{
    /// <summary>One picture of a trail's ground and how much of it lies on every corner; the first covers everything.</summary>
    public sealed class TrailLayer
    {
        public string Texture = "", Folders = "";
        /// <summary>Metres one picture covers.</summary>
        public float Metres = 4;
        /// <summary>For cliffs: laid on from the side, not from above.</summary>
        public bool Side;
        /// <summary>0 .. 255 for every corner; empty for the first.</summary>
        public byte[] Share = Array.Empty<byte>();
    }

    /// <summary>A height for every corner of a grid, with the light that lies on it.</summary>
    public sealed class TrailLand
    {
        public float X, Z, Step;
        public int Columns, Rows;
        public short[] Height = Array.Empty<short>();
        public uint[] Light = Array.Empty<uint>();
        /// <summary>Squares left out: the finer land lies there.</summary>
        public bool[] Hole = Array.Empty<bool>();
        public readonly List<TrailLayer> Layers = new List<TrailLayer>();

        public Vector3 At(int c, int r) => new Vector3(X + c * Step, Height[r * Columns + c] / 100f, Z + r * Step);

        public Vector3 Normal(int c, int r)
        {
            Vector3 w = At(Math.Max(0, c - 1), r), e = At(Math.Min(Columns - 1, c + 1), r), s = At(c, Math.Max(0, r - 1)), n = At(c, Math.Min(Rows - 1, r + 1));
            return Vector3.Normalize(Vector3.Cross(n - s, e - w));
        }

        /// <summary>What is drawn of it: one mesh for each picture, softly over each other.</summary>
        /// <param name="flat">For a drawing without the game's shader: every triangle takes a cliff's picture from the side it looks to.</param>
        public List<TrailMesh> Meshes(bool flat = false)
        {
            var result = new List<TrailMesh>();
            for (int l = 0; l < Layers.Count; l++)
            {
                TrailLayer layer = Layers[l];
                var m = new TrailMesh { Texture = layer.Texture, Folders = layer.Folders, Soft = l > 0, Side = layer.Side ? layer.Metres : 0 };
                var at = new Dictionary<int, int>();
                int Corner(int c, int r, int side)
                {
                    int key = (r * Columns + c) * 3 + side;
                    if (at.TryGetValue(key, out int k)) return k;
                    int i = r * Columns + c;
                    Vector3 p = At(c, r);
                    Vector2 uv = side == 0 ? new Vector2(p.X, -p.Z) : side == 1 ? new Vector2(p.Z, -p.Y) : new Vector2(p.X, -p.Y);
                    m.Rgba.Add(l == 0 ? Light[i] : Light[i] & 0xffffff | (uint)layer.Share[i] << 24);
                    return at[key] = m.Add(p, Normal(c, r), uv / layer.Metres);
                }
                for (int r = 0; r < Rows - 1; r++)
                    for (int c = 0; c < Columns - 1; c++)
                    {
                        if (Hole.Length > 0 && Hole[r * (Columns - 1) + c]) continue;
                        void Tri(int c0, int r0, int c1, int r1, int c2, int r2)
                        {
                            if (l > 0 && layer.Share[r0 * Columns + c0] == 0 && layer.Share[r1 * Columns + c1] == 0 && layer.Share[r2 * Columns + c2] == 0) return;
                            int side = 0;
                            if (layer.Side && !flat) side = 2;
                            else if (layer.Side) { Vector3 n = Vector3.Cross(At(c1, r1) - At(c0, r0), At(c2, r2) - At(c0, r0)); side = Math.Abs(n.X) > Math.Abs(n.Z) ? 1 : 2; }
                            m.Tri(Corner(c0, r0, side), Corner(c1, r1, side), Corner(c2, r2, side));
                        }
                        Tri(c, r, c + 1, r + 1, c + 1, r); Tri(c, r, c, r + 1, c + 1, r + 1);
                    }
                if (m.Index.Count > 0) result.Add(m);
            }
            return result;
        }
    }

    /// <summary>A thing standing on the map, with the light on each of its corners (as TrailThing.Load gives them, mesh after mesh).</summary>
    public sealed class TrailProp
    {
        public string Id = "";
        public TrailThing Thing = new TrailThing();
        public Vector3 At;
        /// <summary>Degrees clockwise from north, and the size.</summary>
        public float Turn, Scale = 1;
        /// <summary>The camera stops at it.</summary>
        public bool Camera;
        /// <summary>As TrailMesh.When.</summary>
        public string When = "";
        /// <summary>One colour alone is meant for all corners: far away.</summary>
        public uint[] Light = Array.Empty<uint>();
        public uint LightOf(int corner) => Light.Length == 1 ? Light[0] : corner < Light.Length ? Light[corner] : 0xff808080;

        public Vector3 Place(Vector3 p) => At + Direction(p) * Scale;
        public Vector3 Direction(Vector3 p)
        {
            double a = Turn * Math.PI / 180; float sin = (float)Math.Sin(a), cos = (float)Math.Cos(a);
            return new Vector3(p.X * cos + p.Z * sin, p.Y, p.Z * cos - p.X * sin);
        }
    }

    /// <summary>A flame, for its glow and its flicker; what it gives to the things around is in their colours.</summary>
    public sealed class TrailLamp { public string Kind = "", When = ""; public Vector3 At; public float Range, Strength; }

    public sealed class TrailSound { public string Sound = ""; public Vector3 At; public float Radius; }

    /// <summary>Tufts of one type of ini/grass.ini.</summary>
    public sealed class TrailGrass
    {
        public int Type;
        public Vector3 Colour = new Vector3(0.66f, 0.7f, 0.42f);
        /// <summary>Foot, turn (0..1), size (0..1) and picture (0..255).</summary>
        public readonly List<(Vector3 At, float Turn, float Size, int Frame)> Tufts = new List<(Vector3, float, float, int)>();
    }

    /// <summary>
    /// A small outdoor map of our own as the client draws it, made by tools/OpenVCO.Trails from a recipe: land, our own bodies (walls, a
    /// kiln, rocks), 0.70 things by number, grass, lamps, and the light on all of it for the one hour that rules there. The same
    /// file holds the map's .room text, so that server and client walk on the same ground. No picture and no model of 0.70 is in it.
    /// </summary>
    public sealed class TrailFile
    {
        public const string Extension = ".trail";
        const int Magic = 0x334C5254; // "TRL3"

        public int Scene;
        public string Name = "", Title = "", Climate = "", Music = "";
        public float Hour = 12, Haze;
        /// <summary>The light people get here, as a share of a noon street's.</summary>
        public Vector3 People = Vector3.One;
        public TrailLand Land = new TrailLand(), Around = new TrailLand();
        public readonly List<TrailMesh> Bodies = new List<TrailMesh>();
        public readonly List<TrailProp> Props = new List<TrailProp>();
        public readonly List<TrailGrass> Grass = new List<TrailGrass>();
        public readonly List<TrailLamp> Lamps = new List<TrailLamp>();
        public readonly List<TrailSound> Sounds = new List<TrailSound>();
        /// <summary>By trigger id: the number of the prop one clicks.</summary>
        public readonly Dictionary<string, int> Clicked = new Dictionary<string, int>();
        public string Room = "";

        public RoomFile ReadRoom() => RoomFile.Parse(Room.Split('\n'));

        // ---- file ------------------------------------------------------------------------------------------------

        public void Save(string path)
        {
            using var raw = new MemoryStream();
            using (var w = new BinaryWriter(raw, Encoding.UTF8, true))
            {
                w.Write(Scene); w.Write(Name); w.Write(Title); w.Write(Climate); w.Write(Music); w.Write(Hour); w.Write(Haze); V(w, People);
                foreach (TrailLand land in new[] { Land, Around })
                {
                    w.Write(land.X); w.Write(land.Z); w.Write(land.Step); w.Write(land.Columns); w.Write(land.Rows);
                    Planes(w, land.Height.Select((h, i) => (uint)(ushort)(h - (i % land.Columns > 0 ? land.Height[i - 1] : (short)0))).ToArray(), 2);
                    Planes(w, Coarser(land.Light), 3);
                    w.Write(land.Hole.Length); foreach (bool h in land.Hole) w.Write(h);
                    w.Write(land.Layers.Count);
                    foreach (TrailLayer l in land.Layers) { w.Write(l.Texture); w.Write(l.Folders); w.Write(l.Metres); w.Write(l.Side); w.Write(l.Share.Length); w.Write(l.Share.Select(s => (byte)(s >= 248 ? 255 : (s + 8) / 16 * 16)).ToArray()); }
                }
                w.Write(Bodies.Count);
                foreach (TrailMesh m in Bodies)
                {
                    w.Write(m.Texture); w.Write(m.Folders); w.Write(m.When); w.Write((byte)((m.Cutout ? 1 : 0) | (m.TwoSided ? 2 : 0) | (m.Soft ? 4 : 0) | (m.Camera ? 8 : 0)));
                    w.Write(m.Pos.Count);
                    // places and picture places as shares of their box: a hair's breadth on the biggest wall
                    Shares(w, m.Pos.Select(p => p.X)); Shares(w, m.Pos.Select(p => p.Y)); Shares(w, m.Pos.Select(p => p.Z)); Shares(w, m.Uv.Select(u => u.X)); Shares(w, m.Uv.Select(u => u.Y));
                    foreach (Vector3 n in m.Nrm) { w.Write((sbyte)(n.X * 127)); w.Write((sbyte)(n.Y * 127)); w.Write((sbyte)(n.Z * 127)); }
                    Planes(w, Coarser(m.Rgba), 4);
                    w.Write(m.Index.Count); foreach (int i in m.Index) w.Write((ushort)i);
                }
                w.Write(Props.Count);
                foreach (TrailProp p in Props)
                {
                    w.Write(p.Id); w.Write(p.When); w.Write(p.Thing.Model); w.Write(p.Thing.Folders); V(w, p.Thing.Center); V(w, p.Thing.Size); V(w, p.At); w.Write(p.Turn); w.Write(p.Scale); w.Write(p.Camera);
                    w.Write(p.Light.Length); Planes(w, Coarser(p.Light), 3);
                }
                w.Write(Grass.Count);
                foreach (TrailGrass g in Grass)
                {
                    w.Write(g.Type); V(w, g.Colour); w.Write(g.Tufts.Count);
                    foreach (var t in g.Tufts) { w.Write((short)(t.At.X * 100)); w.Write((short)(t.At.Y * 100)); w.Write((short)(t.At.Z * 100)); w.Write((byte)(t.Turn * 255)); w.Write((byte)(t.Size * 255)); w.Write((byte)t.Frame); }
                }
                w.Write(Lamps.Count); foreach (TrailLamp l in Lamps) { w.Write(l.Kind); w.Write(l.When); V(w, l.At); w.Write(l.Range); w.Write(l.Strength); }
                w.Write(Sounds.Count); foreach (TrailSound s in Sounds) { w.Write(s.Sound); V(w, s.At); w.Write(s.Radius); }
                w.Write(Clicked.Count); foreach (var c in Clicked.OrderBy(c => c.Key, StringComparer.Ordinal)) { w.Write(c.Key); w.Write(c.Value); }
                w.Write(Room);
            }
            using FileStream file = File.Create(path);
            file.Write(BitConverter.GetBytes(Magic), 0, 4); file.Write(BitConverter.GetBytes(Scene), 0, 4); file.Write(BitConverter.GetBytes((int)raw.Length), 0, 4);
            using var pack = new DeflateStream(file, CompressionLevel.Optimal);
            raw.Position = 0; raw.CopyTo(pack);
        }

        /// <summary>The scene number of a file, or 0 when it is none of ours.</summary>
        public static int SceneOf(string path)
        {
            using FileStream f = File.OpenRead(path);
            var head = new byte[8];
            return f.Read(head, 0, 8) == 8 && BitConverter.ToInt32(head, 0) == Magic ? BitConverter.ToInt32(head, 4) : 0;
        }

        public static TrailFile Load(string path)
        {
            byte[] file = File.ReadAllBytes(path);
            if (file.Length < 12 || BitConverter.ToInt32(file, 0) != Magic) throw new FormatException("no trail of this version: " + Path.GetFileName(path));
            int size = BitConverter.ToInt32(file, 8);
            if (size < 0 || size > 64 << 20) throw new FormatException("size " + size);
            var raw = new byte[size];
            using (var unpack = new DeflateStream(new MemoryStream(file, 12, file.Length - 12), CompressionMode.Decompress))
                for (int n = 0; n < size;) { int got = unpack.Read(raw, n, size - n); if (got == 0) throw new FormatException("cut short: " + Path.GetFileName(path)); n += got; }
            using var r = new BinaryReader(new MemoryStream(raw), Encoding.UTF8);
            var t = new TrailFile { Scene = r.ReadInt32(), Name = r.ReadString(), Title = r.ReadString(), Climate = r.ReadString(), Music = r.ReadString(), Hour = r.ReadSingle(), Haze = r.ReadSingle(), People = V(r) };
            foreach (TrailLand land in new[] { t.Land, t.Around })
            {
                land.X = r.ReadSingle(); land.Z = r.ReadSingle(); land.Step = r.ReadSingle(); land.Columns = r.ReadInt32(); land.Rows = r.ReadInt32();
                int corners = land.Columns * land.Rows;
                land.Height = Planes(r, corners, 2).Select(v => (short)(ushort)v).ToArray();
                for (int i = 0; i < corners; i++) if (i % land.Columns > 0) land.Height[i] += land.Height[i - 1];
                land.Light = Planes(r, corners, 3).Select(v => v | 0xff000000).ToArray();
                land.Hole = new bool[r.ReadInt32()]; for (int i = 0; i < land.Hole.Length; i++) land.Hole[i] = r.ReadBoolean();
                for (int n = r.ReadInt32(); n > 0; n--) { var l = new TrailLayer { Texture = r.ReadString(), Folders = r.ReadString(), Metres = r.ReadSingle(), Side = r.ReadBoolean() }; l.Share = r.ReadBytes(r.ReadInt32()); land.Layers.Add(l); }
            }
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                var m = new TrailMesh { Texture = r.ReadString(), Folders = r.ReadString(), When = r.ReadString() };
                int flags = r.ReadByte(); m.Cutout = (flags & 1) != 0; m.TwoSided = (flags & 2) != 0; m.Soft = (flags & 4) != 0; m.Camera = (flags & 8) != 0;
                int count = r.ReadInt32();
                float[] x = Shares(r, count), y = Shares(r, count), z = Shares(r, count), u = Shares(r, count), v = Shares(r, count);
                for (int i = 0; i < count; i++) { m.Pos.Add(new Vector3(x[i], y[i], z[i])); m.Uv.Add(new Vector2(u[i], v[i])); }
                for (int i = 0; i < count; i++) m.Nrm.Add(Vector3.Normalize(new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()) + new Vector3(1e-5f)));
                m.Rgba.AddRange(Planes(r, count, 4));
                for (int i = r.ReadInt32(); i > 0; i--) m.Index.Add(r.ReadUInt16());
                t.Bodies.Add(m);
            }
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                var p = new TrailProp { Id = r.ReadString(), When = r.ReadString(), Thing = new TrailThing { Model = r.ReadString(), Folders = r.ReadString(), Center = V(r), Size = V(r) }, At = V(r), Turn = r.ReadSingle(), Scale = r.ReadSingle(), Camera = r.ReadBoolean() };
                p.Light = Planes(r, r.ReadInt32(), 3).Select(v => v | 0xff000000).ToArray();
                t.Props.Add(p);
            }
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                var g = new TrailGrass { Type = r.ReadInt32(), Colour = V(r) };
                for (int i = r.ReadInt32(); i > 0; i--) g.Tufts.Add((new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()) / 100f, r.ReadByte() / 255f, r.ReadByte() / 255f, r.ReadByte()));
                t.Grass.Add(g);
            }
            for (int n = r.ReadInt32(); n > 0; n--) t.Lamps.Add(new TrailLamp { Kind = r.ReadString(), When = r.ReadString(), At = V(r), Range = r.ReadSingle(), Strength = r.ReadSingle() });
            for (int n = r.ReadInt32(); n > 0; n--) t.Sounds.Add(new TrailSound { Sound = r.ReadString(), At = V(r), Radius = r.ReadSingle() });
            for (int n = r.ReadInt32(); n > 0; n--) t.Clicked[r.ReadString()] = r.ReadInt32();
            t.Room = r.ReadString();
            return t;
        }

        static void Shares(BinaryWriter w, IEnumerable<float> values)
        {
            float[] v = values.ToArray(); float lo = v.DefaultIfEmpty(0).Min(), size = Math.Max(1e-6f, v.DefaultIfEmpty(0).Max() - lo); w.Write(lo); w.Write(size);
            uint before = 0; var step = new uint[v.Length];
            for (int i = 0; i < v.Length; i++) { uint now = (uint)Math.Round((v[i] - lo) / size * 65535); step[i] = (now - before) & 0xffff; before = now; }
            Planes(w, step, 2);
        }

        static float[] Shares(BinaryReader r, int count)
        {
            float lo = r.ReadSingle(), size = r.ReadSingle(); uint at = 0;
            return Planes(r, count, 2).Select(s => { at = (at + s) & 0xffff; return lo + size * at / 65535f; }).ToArray();
        }

        /// <summary>Light in 64 steps: not to be seen between two corners, and packed to half.</summary>
        static uint[] Coarser(IEnumerable<uint> light) => light.Select(v => (v & 0xfcfcfcfc) | (v >> 6 & 0x03030303)).ToArray();

        static void V(BinaryWriter w, Vector3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
        static Vector3 V(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        /// <summary>First all lowest bytes, then all next ones: like beside like packs well.</summary>
        static void Planes(BinaryWriter w, uint[] v, int bytes) { for (int b = 0; b < bytes; b++) foreach (uint x in v) w.Write((byte)(x >> b * 8)); }
        static uint[] Planes(BinaryReader r, int count, int bytes)
        {
            var v = new uint[count];
            for (int b = 0; b < bytes; b++) { byte[] p = r.ReadBytes(count); if (p.Length < count) throw new FormatException("cut short"); for (int i = 0; i < count; i++) v[i] |= (uint)p[i] << b * 8; }
            return v;
        }
    }
}
