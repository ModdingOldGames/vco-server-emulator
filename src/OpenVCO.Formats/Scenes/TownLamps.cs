using System;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Models;

namespace OpenVCO.Formats.Scenes
{
    /// <summary>What burns in a town lamp: it decides the colour and how much the light moves.</summary>
    public enum LampKind
    {
        /// <summary>Glass lantern on a post, a wall or a chain.</summary>
        Lantern,
        /// <summary>Red or orange paper and silk lantern (China).</summary>
        RedPaper,
        /// <summary>White paper or stone lantern (Japan, Korea, the bridge posts of Zhigu).</summary>
        PalePaper,
        /// <summary>Fire basket, torch, hearth or camp fire.</summary>
        Fire,
        /// <summary>Candles and small lamps on counters and tables.</summary>
        Candle,
    }

    /// <summary>One lamp of a town scene.</summary>
    public sealed class TownLamp
    {
        public TownLamp(Vector3 position, LampKind kind, bool labelled) { Position = position; Kind = kind; Labelled = labelled; }
        public Vector3 Position { get; }
        public LampKind Kind { get; }
        /// <summary>The scene carries a light label here (0.70 has usually baked the light on ground and walls as well).</summary>
        public bool Labelled { get; }
        public override string ToString() => Kind + (Labelled ? " (label) " : " ") + Position;
    }

    /// <summary>
    /// The lamps of a town scene (OpenVCO addition, docs/city-life.md "Street lamps"). 0.70 marks most of them with labels in the
    /// groups lamp, chandelier, candle and heater, but its lights.ini knows only "lamp", so the others stayed dark; other towns
    /// (Seville Port, Athens Port, Cruz, San Francisco ...) have lamp models without any label. Both are found here: the labels,
    /// and every connected piece of a model that has the texture and the shape of a known lamp body.
    /// </summary>
    public static class TownLamps
    {
        sealed class Body
        {
            public readonly string Texture; public readonly int MinPoints, MaxPoints; public readonly float MinHeight, MaxHeight, MinWidth, MaxWidth;
            public readonly LampKind Kind; public readonly bool NamedOnly;
            public Body(string texture, int n0, int n1, float h0, float h1, float w0, float w1, LampKind kind, bool namedOnly = false)
            { Texture = texture; MinPoints = n0; MaxPoints = n1; MinHeight = h0; MaxHeight = h1; MinWidth = w0; MaxWidth = w1; Kind = kind; NamedOnly = namedOnly; }
        }

        // texture, points of the piece (welded to 1 cm), height and width in metres; measured on all town scenes of 0.70
        static readonly Body[] Bodies =
        {
            new Body("014s.bmp", 48, 999, .25f, 1.45f, .1f, 1.2f, LampKind.Lantern),
            new Body("014s.bmp", 16, 47, .35f, .8f, .3f, .8f, LampKind.Lantern),
            new Body("ko04020.bmp", 16, 47, .38f, .85f, .38f, 1f, LampKind.Lantern),
            new Body("mo04003.bmp", 16, 29, .38f, .95f, .38f, 1f, LampKind.Lantern),
            new Body("n03w012.bmp", 30, 47, .2f, .6f, .15f, .4f, LampKind.Lantern),
            new Body("in1005o.bmp", 30, 48, .25f, .75f, .2f, .6f, LampKind.Lantern),
            new Body("iuong002.bmp", 30, 99, .45f, .8f, .2f, .6f, LampKind.Lantern),
            new Body("qingla030.bmp", 30, 47, .2f, .6f, .15f, .5f, LampKind.Lantern),
            new Body("dlu077.bmp", 30, 47, .7f, 1f, .35f, .7f, LampKind.Lantern),
            new Body("se1115.bmp", 48, 48, .35f, .7f, .2f, .5f, LampKind.Lantern),
            new Body("mahs051.bmp", 48, 48, .5f, .8f, .3f, .6f, LampKind.Lantern),
            new Body("ngo006.bmp", 30, 99, .2f, .6f, .15f, .5f, LampKind.Lantern),
            new Body("aljl0003.bmp", 8, 15, .8f, 1f, .4f, .8f, LampKind.Lantern),
            // the odds-and-ends texture: pots and bottles share it, so without a label only objects named as lamps count
            new Body("zawu.bmp", 30, 99, .2f, .9f, .12f, .4f, LampKind.Lantern, true),
            new Body("tj012.bmp", 18, 99, .38f, .8f, .3f, .7f, LampKind.RedPaper),
            new Body("beijing0026.bmp", 30, 99, .7f, 1.5f, .2f, 1f, LampKind.RedPaper),
            new Body("tj007.bmp", 49, 99, .38f, .7f, .3f, .6f, LampKind.PalePaper),
            new Body("deng1054001.bmp", 16, 99, 1.5f, 3.5f, 1f, 2.2f, LampKind.PalePaper),
            new Body("jz012.bmp", 30, 47, .5f, .9f, .2f, .5f, LampKind.PalePaper),
            new Body("ri003.bmp", 48, 99, .25f, 1.1f, .15f, .8f, LampKind.PalePaper),
            new Body("ri004.bmp", 48, 99, .25f, .9f, .2f, .7f, LampKind.PalePaper),
            new Body("2040015w.bmp", 16, 29, .5f, .8f, .3f, .7f, LampKind.PalePaper),
            // named only: these textures also cover tools, crates and planks; a label tells the lamp
            new Body("n1054001h.bmp", 8, 40, .35f, .7f, .35f, .7f, LampKind.Lantern, true),
            new Body("daylight.bmp", 8, 15, .15f, .6f, .15f, .7f, LampKind.Lantern, true),
            new Body("tool_m02.bmp", 15, 60, .05f, .6f, .35f, .7f, LampKind.Fire, true),
            new Body("woodpost.tga", 16, 30, .8f, 1.6f, .5f, 3f, LampKind.Fire, true),
            new Body("00ouz11.bmp", 16, 29, .6f, 1f, .4f, .8f, LampKind.Fire, true),
        };

        // file names of lamp models, and object names inside mixed models (guadeng: hanging lamp, huoba: torch)
        static readonly string[] LampFiles = { "ludeng", "denglong", "dengzhao" };
        static readonly string[] LampObjects = { "guadeng", "huoba" };

        // labels that lie far off the scene (Luanda: another town's coordinates) or hang in the air beside roofs and doors
        // (Malacca, Zhigu); the lamp bodies of these towns stand in for them
        static readonly HashSet<int> StrayLabels = new HashSet<int> { 1040002, 1050002, 1057002 };

        const int SeoulTavernYard = 1054007; // the one tavern out of doors

        /// <summary>Streets and quays whose lamps follow the town's clock: cities, docks, suburbs, inhabited islands and guild
        /// colonies. Taverns, dungeons and other instances keep the 0.70 lights, which burn at all hours.</summary>
        public static bool IsTown(int sceneId)
        {
            int area = sceneId / 1000, place = sceneId % 1000;
            if (area == 1000) return false; // the world map
            return place == 1 || place == 2 || place == 11 || place == 12 || place == 999 || area == 1603 && place < 20 || sceneId == SeoulTavernYard || area >= 1701 && area <= 1704;
        }

        /// <summary>The light groups of the scene labels that burn in towns.</summary>
        public static bool IsLightGroup(string? node) => GroupOf(node) != null;

        static string? GroupOf(string? node)
        {
            if (node == null || !node.StartsWith("group_", StringComparison.OrdinalIgnoreCase)) return null;
            string g = node.Substring(6).ToLowerInvariant();
            return g == "lamp" || g == "chandelier" || g == "candle" || g == "heater" ? g : null;
        }

        /// <summary>All lamps of a town. Models: file name, model and whether it is drawn (labels count in hidden models too).</summary>
        public static List<TownLamp> Find(int sceneId, IEnumerable<(string File, GmModel Model, bool Visible)> models)
        {
            var labels = new List<(Vector3 At, string Group)>();
            var bodies = new List<(Vector3 At, Body Body, bool Named)>();
            foreach (var (file, model, visible) in models)
            {
                if (!StrayLabels.Contains(sceneId))
                    foreach (var l in model.Labels)
                        if (GroupOf(l.NodeName) is string g) labels.Add((l.Position, g));
                if (visible) Collect(file, model, bodies);
            }
            var lamps = new List<TownLamp>();
            foreach (var (at, group) in labels)
            {
                Body? nearest = null; float best = 1.3f;
                foreach (var b in bodies)
                {
                    float d = Vector3.Distance(b.At, at);
                    if (d < best) { best = d; nearest = b.Body; }
                }
                var kind = nearest != null ? nearest.Kind : group == "heater" ? LampKind.Fire : group == "chandelier" ? LampKind.Lantern : LampKind.Candle;
                if (!Taken(lamps, at)) lamps.Add(new TownLamp(at, kind, true));
            }
            foreach (var (at, body, named) in bodies)
                if ((!body.NamedOnly || named) && !Taken(lamps, at)) lamps.Add(new TownLamp(at, body.Kind, false));
            return lamps;
        }

        // the two halves of one lantern, a lamp with its label, or a basket and its label above the coals
        static bool Taken(List<TownLamp> lamps, Vector3 at)
        {
            foreach (var l in lamps)
            {
                float x = l.Position.X - at.X, z = l.Position.Z - at.Z;
                if (x * x + z * z < .7f * .7f && Math.Abs(l.Position.Y - at.Y) < 1.4f) return true;
            }
            return false;
        }

        static void Collect(string file, GmModel model, List<(Vector3, Body, bool)> into)
        {
            foreach (var o in model.Objects)
            {
                if (o.TriangleCount <= 0 || o.BufferIndex < 0 || o.MaterialIndex < 0 || o.MaterialIndex >= model.Materials.Length) continue;
                int t = model.Materials[o.MaterialIndex].DiffuseTexture;
                if (t < 0 || t >= model.Textures.Length) continue;
                string texture = model.Textures[t];
                if (!Array.Exists(Bodies, b => b.Texture.Equals(texture, StringComparison.OrdinalIgnoreCase))) continue;
                bool named = Array.Exists(LampFiles, n => file.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)
                    || Array.Exists(LampObjects, n => (o.Name ?? "").IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0);
                foreach (var (min, max, points) in Pieces(model, o))
                {
                    var size = max - min; float width = Math.Max(size.X, size.Z);
                    foreach (var b in Bodies)
                    {
                        if (points < b.MinPoints || points > b.MaxPoints || size.Y < b.MinHeight || size.Y > b.MaxHeight || width < b.MinWidth || width > b.MaxWidth
                            || !b.Texture.Equals(texture, StringComparison.OrdinalIgnoreCase)) continue;
                        into.Add(((min + max) * .5f, b, named));
                        break;
                    }
                }
            }
        }

        /// <summary>The connected pieces of a model object (points welded to 1 cm): bounds and number of points.</summary>
        public static IEnumerable<(Vector3 Min, Vector3 Max, int Points)> Pieces(GmModel model, GmObject o)
        {
            var pos = model.Buffers[o.BufferIndex].Positions;
            var ids = new Dictionary<(int, int, int), int>();
            var parent = new List<int>(); var points = new List<Vector3>();
            int Root(int x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
            int Id(int i)
            {
                var p = pos[i];
                var key = ((int)Math.Round(p.X * 100), (int)Math.Round(p.Y * 100), (int)Math.Round(p.Z * 100));
                if (!ids.TryGetValue(key, out int id)) { id = parent.Count; parent.Add(id); points.Add(p); ids[key] = id; }
                return id;
            }
            foreach (var (a, b, c) in model.ObjectTriangles(o))
            {
                int x = Id(a), y = Id(b), z = Id(c);
                parent[Root(x)] = Root(y); parent[Root(y)] = Root(z);
            }
            var found = new Dictionary<int, (Vector3 Min, Vector3 Max, int Points)>();
            for (int i = 0; i < points.Count; i++)
            {
                int r = Root(i);
                found[r] = found.TryGetValue(r, out var f) ? (Vector3.Min(f.Min, points[i]), Vector3.Max(f.Max, points[i]), f.Points + 1) : (points[i], points[i], 1);
            }
            return found.Values;
        }
    }
}
