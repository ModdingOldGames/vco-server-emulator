using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using OpenVCO.Formats.Models;

namespace OpenVCO.Formats.Navigation
{
    /// <summary>One kind of outdoor seat: a piece of a 0.70 scene model (nothing of it is shipped: the client cuts it out of the
    /// player's own install), how it is turned and scaled, and where one sits on it. Local frame: the origin on the ground under
    /// the middle, +Z the way a sitter faces, +X to his right.</summary>
    public sealed class SeatProp
    {
        public SeatProp(string id, string kind, string model, string textures, Vector3 center, Vector3 size, int turn, float scale, float rise, float forward, params float[] places)
        {
            Id = id; Kind = kind; Model = model; TextureFolders = textures.Split(';'); Center = center; Size = size; Turn = turn; Scale = scale;
            Rise = rise * scale; Forward = forward; Places = places;
        }

        public string Id { get; }
        /// <summary>The seats' kind (SeatPlace.Kind): "bench", "chair" or "stool".</summary>
        public string Kind { get; }
        /// <summary>The scene model the piece is cut from, under resource/MODELS.</summary>
        public string Model { get; }
        public string[] TextureFolders { get; }
        /// <summary>The piece in its scene: the middle and size of its box.</summary>
        public Vector3 Center { get; }
        public Vector3 Size { get; }
        /// <summary>Quarter turns in degrees that bring the piece's front to +Z.</summary>
        public int Turn { get; }
        public float Scale { get; }
        /// <summary>Height of the seat above the ground (m, scaled).</summary>
        public float Rise { get; }
        /// <summary>How far in front of the middle one sits (m).</summary>
        public float Forward { get; }
        /// <summary>The places, metres to the sitter's right.</summary>
        public float[] Places { get; }

        public float Width => (Turn % 180 == 0 ? Size.X : Size.Z) * Scale;
        public float Depth => (Turn % 180 == 0 ? Size.Z : Size.X) * Scale;
        public float Height => Size.Y * Scale;
    }

    /// <summary>A seat put down in a town (data/game/seats.json "Props").</summary>
    public sealed class PlacedSeat
    {
        public string Prop { get; set; } = "";
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        /// <summary>Tenths of a degree, 0 = +Z (the protocol's orient).</summary>
        public int Heading { get; set; }
    }

    /// <summary>A place on an edge of the scene itself (data/game/seats.json "Ledges"): a quay, pier or terrace with the legs hanging
    /// over it, or a low wall or rim with the feet on the ground before it.</summary>
    public sealed class PlacedLedge
    {
        /// <summary>A point of the edge, at the height one sits on.</summary>
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        /// <summary>The way one looks, square to the edge; tenths of a degree, 0 = +Z.</summary>
        public int Heading { get; set; }
        /// <summary>+1 or -1: to which side (his right or left) one turns to sit down over a high edge.</summary>
        public int Way { get; set; } = 1;
        /// <summary>The feet reach the ground.</summary>
        public bool Low { get; set; }
        /// <summary>How far it goes down (m), and whether into water.</summary>
        public float Drop { get; set; }
        public bool Water { get; set; }

        /// <summary>How far behind a high edge the ground begins that one can walk on (m).</summary>
        public float Behind { get; set; } = 0.95f;
        /// <summary>How far the back of a low wall's sitter is from its edge (m).</summary>
        public const float LowSeat = 0.16f;

        /// <summary>Whether a child may sit there: never high over stone.</summary>
        public bool ForChildren() => Low || Water || Drop <= 1f;

        /// <summary>The seat as the seat list has it: kind "ledge-r" or "ledge-l" (X, Z on the edge; the side one turns to), with "c" when children may sit there, or
        /// "wall-c" (X, Z under the hips).</summary>
        public static SeatPlace Place(PlacedLedge ledge)
        {
            double a = ledge.Heading * Math.PI / 1800;
            float sin = (float)Math.Sin(a), cos = (float)Math.Cos(a), seat = ledge.Low ? -LowSeat : 0f, stand = ledge.Low ? 0.6f : -ledge.Behind;
            return new SeatPlace
            {
                X = (float)Math.Round(ledge.X + seat * sin, 2), Y = ledge.Y, Z = (float)Math.Round(ledge.Z + seat * cos, 2),
                Heading = ledge.Heading, Kind = ledge.Low ? "wall-c" : (ledge.Way < 0 ? "ledge-l" : "ledge-r") + (ledge.ForChildren() ? "c" : ""), Rise = ledge.Low ? ledge.Drop : 0f,
                StandX = (float)Math.Round(ledge.X + stand * sin, 2), StandZ = (float)Math.Round(ledge.Z + stand * cos, 2),
            };
        }
    }

    /// <summary>
    /// The outdoor seats of the towns (OpenVCO addition, docs/city-life.md "Seats in the open"). 0.70 has benches, stools, stumps
    /// and crates only as parts of its scene models, so each kind names a scene model and the box of the piece in it;
    /// <see cref="Cut"/> takes the triangles inside that box.
    /// </summary>
    public static class SeatProps
    {
        /// <summary>How far in front of a seat one stands before sitting down (m).</summary>
        public const float StandAhead = 0.75f;

        public static readonly IReadOnlyList<SeatProp> All = new[]
        {
            // the slatted garden bench with a back of 022/001, the plain and the trestle benches of the taverns
            new SeatProp("bench-back", "bench", "scene/022/001/tree.gm", "SCENE/022/001;SCENE", new Vector3(20.8629f, 0.4239f, 72.8465f), new Vector3(0.600f, 0.943f, 1.401f), 90, 1.15f, 0.37f, 0.02f, -0.34f, 0.34f),
            new SeatProp("bench-trestle", "bench", "scene/026/004/yizi.gm", "SCENE/026/004;SCENE", new Vector3(35.1838f, -1.2359f, 3.4710f), new Vector3(1.827f, 0.562f, 0.389f), 0, 0.9f, 0.56f, 0f, -0.42f, 0.42f),
            new SeatProp("bench-pine", "bench", "scene/018/004/yizi.gm", "SCENE/018/004;SCENE", new Vector3(35.1264f, 0.3418f, -17.7104f), new Vector3(0.389f, 0.562f, 1.827f), 90, 0.9f, 0.56f, 0f, -0.42f, 0.42f),
            new SeatProp("bench-red", "bench", "scene/052/004/nocamera.gm", "SCENE/052/004;SCENE", new Vector3(-14.3573f, 4.5715f, -3.0091f), new Vector3(2.000f, 0.550f, 0.424f), 0, 0.88f, 0.55f, 0f, -0.45f, 0.45f),
            new SeatProp("bench-dark", "bench", "scene/505/004/nocamera.gm", "SCENE/505/004;SCENE", new Vector3(-51.5839f, 4.5715f, -13.0249f), new Vector3(2.000f, 0.550f, 0.424f), 0, 0.88f, 0.55f, 0f, -0.45f, 0.45f),
            new SeatProp("bench-plank", "bench", "scene/057/002/tree.gm", "SCENE/057/001;SCENE/TREE;SCENE", new Vector3(6.0506f, 2.3338f, 138.8371f), new Vector3(2.000f, 0.500f, 0.460f), 0, 0.95f, 0.50f, 0f, -0.45f, 0.45f),
            new SeatProp("bench-low", "bench", "scene/058/001/smallmodel.gm", "SCENE/058/001", new Vector3(-2.1582f, 0.1083f, 58.4948f), new Vector3(1.171f, 0.428f, 0.328f), 0, 1.1f, 0.43f, 0f, -0.31f, 0.31f),
            new SeatProp("stool-red", "stool", "scene/058/004/smallmodel.gm", "SCENE/058/004;SCENE", new Vector3(39.4462f, 0.4948f, 16.5210f), new Vector3(0.471f, 0.467f, 0.471f), 0, 1f, 0.467f, 0f, 0f),
            new SeatProp("stool-turned", "stool", "scene/039/002/small.gm", "SCENE/039/001", new Vector3(28.1632f, 5.4210f, -9.3417f), new Vector3(0.468f, 0.478f, 0.439f), 0, 1f, 0.478f, 0f, 0f),
            new SeatProp("chair", "chair", "scene/018/004/smallmodel.gm", "SCENE/018/004;SCENE", new Vector3(38.1353f, 5.5517f, 0.2981f), new Vector3(0.433f, 1.091f, 0.574f), 180, 1f, 0.48f, 0.03f, 0f),
            // felled trees: two stumps of the Athens-side forest, a log of the colonies
            new SeatProp("stump-a", "stool", "scene/018/999/xiao.gm", "SCENE/018/001;SCENE", new Vector3(-30.4957f, 26.1405f, 29.0548f), new Vector3(1.914f, 0.627f, 1.677f), 0, 0.75f, 0.62f, 0f, 0f),
            new SeatProp("stump-b", "stool", "scene/018/999/xiao.gm", "SCENE/018/001;SCENE", new Vector3(-45.3000f, 26.1405f, 31.0645f), new Vector3(2.057f, 0.627f, 1.817f), 0, 0.72f, 0.62f, -0.05f, 0f),
            new SeatProp("log", "bench", "scene/701/003/1702003.gm", "SCENE/701;SCENE", new Vector3(1.5045f, 10.6218f, -12.6060f), new Vector3(0.336f, 0.336f, 1.946f), 90, 1.3f, 0.33f, 0f, -0.55f, 0.55f),
            // goods and stone of the quays and squares
            new SeatProp("crate", "stool", "scene/012/001/1012001.gm", "SCENE/012/001;SCENE", new Vector3(21.3265f, -1.6629f, 132.1089f), new Vector3(0.658f, 0.515f, 0.712f), 0, 0.95f, 0.515f, 0.12f, 0f),
            // the same crate as somebody's table: the client puts a meal on it, and it has no place to sit
            new SeatProp("crate-meal", "stool", "scene/012/001/1012001.gm", "SCENE/012/001;SCENE", new Vector3(21.3265f, -1.6629f, 132.1089f), new Vector3(0.658f, 0.515f, 0.712f), 0, 0.95f, 0.515f, 0.12f),
            new SeatProp("crate-small", "stool", "scene/053/002/small.gm", "SCENE/053/001", new Vector3(0.6381f, 2.1937f, 26.2256f), new Vector3(0.454f, 0.454f, 0.454f), 0, 1.05f, 0.454f, 0.03f, 0f),
            new SeatProp("crate-long", "bench", "scene/038/002/small.gm", "SCENE/038/001", new Vector3(5.1936f, 2.4327f, 58.0180f), new Vector3(1.565f, 0.485f, 0.663f), 0, 1f, 0.485f, 0.12f, -0.38f, 0.38f),
            new SeatProp("barrel", "stool", "scene/034/002/smallmodel.gm", "SCENE/034/001;SCENE", new Vector3(-43.9334f, 11.6282f, -152.6461f), new Vector3(0.438f, 0.573f, 0.439f), 0, 0.9f, 0.57f, 0f, 0f),
            new SeatProp("stone-block", "stool", "scene/900/123/1900123.gm", "SCENE/900/123;SCENE", new Vector3(123.0384f, 24.4830f, 89.9829f), new Vector3(0.687f, 0.515f, 0.687f), 0, 0.92f, 0.515f, 0.11f, 0f),
            new SeatProp("stone-plinth", "stool", "scene/035/001/1035001.gm", "SCENE/035/001", new Vector3(77.6561f, 2.7957f, -62.7291f), new Vector3(0.468f, 0.468f, 0.468f), 0, 1f, 0.468f, 0.02f, 0f),
        };

        private static readonly Dictionary<string, SeatProp> ById = All.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);

        public static SeatProp? Of(string id) => id != null && ById.TryGetValue(id, out SeatProp? prop) ? prop : null;

        /// <summary>A point of the prop's local frame in the scene.</summary>
        public static Vector2 At(PlacedSeat placed, float right, float ahead)
        {
            double a = placed.Heading * Math.PI / 1800;
            float sin = (float)Math.Sin(a), cos = (float)Math.Cos(a);
            return new Vector2(placed.X + right * cos + ahead * sin, placed.Z - right * sin + ahead * cos);
        }

        /// <summary>The places to sit of a prop put down in a scene.</summary>
        public static IEnumerable<SeatPlace> Places(PlacedSeat placed)
        {
            SeatProp? prop = Of(placed.Prop);
            if (prop == null) yield break;
            foreach (float right in prop.Places)
            {
                Vector2 seat = At(placed, right, prop.Forward), stand = At(placed, right, prop.Forward + StandAhead);
                yield return new SeatPlace
                {
                    X = (float)Math.Round(seat.X, 2), Y = (float)Math.Round(placed.Y + prop.Rise, 2), Z = (float)Math.Round(seat.Y, 2),
                    Heading = placed.Heading, Kind = prop.Kind, Rise = (float)Math.Round(prop.Rise, 2),
                    StandX = (float)Math.Round(stand.X, 2), StandZ = (float)Math.Round(stand.Y, 2),
                };
            }
        }

        /// <summary>The piece of its scene model as a model of its own in the local frame, or null when the box holds nothing (another
        /// edition of the client). The scene's baked light is left out.</summary>
        public static GmModel? Cut(GmModel scene, SeatProp prop)
        {
            Vector3 half = prop.Size * 0.5f + new Vector3(0.015f);
            Vector3 lo = prop.Center - half, hi = prop.Center + half;
            bool inside(Vector3 v) => v.X >= lo.X && v.X <= hi.X && v.Y >= lo.Y && v.Y <= hi.Y && v.Z >= lo.Z && v.Z <= hi.Z;
            double turn = prop.Turn * Math.PI / 180;
            float sin = (float)Math.Sin(turn), cos = (float)Math.Cos(turn);
            Vector3 spin(Vector3 v) => new Vector3(v.X * cos + v.Z * sin, v.Y, v.Z * cos - v.X * sin);
            var foot = new Vector3(prop.Center.X, prop.Center.Y - prop.Size.Y * 0.5f, prop.Center.Z);
            var pos = new List<Vector3>(); var nrm = new List<Vector3>(); var uvs = new List<Vector2>();
            var indices = new List<ushort>(); var objects = new List<GmObject>();
            foreach (var group in scene.Objects.Where(o => o.IsVisible && o.BufferIndex >= 0 && o.BufferIndex < scene.Buffers.Length).GroupBy(o => o.MaterialIndex))
            {
                int firstVertex = pos.Count, firstTriangle = indices.Count / 3;
                foreach (GmObject obj in group)
                {
                    GmVertexBuffer buffer = scene.Buffers[obj.BufferIndex];
                    var map = new Dictionary<int, ushort>();
                    ushort add(int v)
                    {
                        if (map.TryGetValue(v, out ushort at)) return at;
                        pos.Add(spin(buffer.Positions[v] - foot) * prop.Scale);
                        nrm.Add(spin(buffer.Normals[v]));
                        uvs.Add(buffer.UVs[0][v]);
                        return map[v] = (ushort)(pos.Count - 1 - firstVertex);
                    }
                    foreach ((int a, int b, int c) in scene.ObjectTriangles(obj))
                    {
                        if (a >= buffer.VertexCount || b >= buffer.VertexCount || c >= buffer.VertexCount) continue;
                        if (!inside(buffer.Positions[a]) || !inside(buffer.Positions[b]) || !inside(buffer.Positions[c])) continue;
                        indices.Add(add(a)); indices.Add(add(b)); indices.Add(add(c));
                    }
                }
                if (pos.Count == firstVertex) continue;
                objects.Add(new GmObject
                {
                    Name = prop.Id, Flags = (uint)GmObjectFlags.Visible, BufferIndex = 0, MaterialIndex = group.Key,
                    FirstVertex = firstVertex, VertexCount = pos.Count - firstVertex, FirstTriangle = firstTriangle, TriangleCount = indices.Count / 3 - firstTriangle,
                });
            }
            if (objects.Count == 0) return null;
            return new GmModel
            {
                Textures = scene.Textures, Materials = scene.Materials, Objects = objects.ToArray(), Indices = indices.ToArray(),
                Buffers = new[] { new GmVertexBuffer { VertexCount = pos.Count, Positions = pos.ToArray(), Normals = nrm.ToArray(), UVs = new[] { uvs.ToArray() } } },
            };
        }
    }
}
