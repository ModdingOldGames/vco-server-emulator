using System.Numerics;
using System.Text;
using OpenVCO.Formats.Models;
using OpenVCO.Formats.Scenes;

namespace VoyageCentury.Core.Data;

public sealed class SceneFiles
{
    private const int MaterialSize = 56;
    private const int LightSize = 60;
    private const int LabelSize = 108;
    private const int ObjectSize = 104;

    private readonly string _resourcePath;
    private const int SeaBattleArena = 1602400;
    private readonly HashSet<int> _seaScenes = [];
    private readonly Dictionary<int, Vector3?> _spawnPoints = [];
    private readonly Dictionary<int, IReadOnlyList<Vector3>> _treeTrunks = [];

    public SceneFiles(string resourcePath)
    {
        _resourcePath = resourcePath;
        string folder = Path.Combine(resourcePath, "ini", "scenes");
        if (!Directory.Exists(folder)) return;
        foreach (string file in Directory.EnumerateFiles(folder, "*.ini"))
        {
            if (!int.TryParse(Path.GetFileNameWithoutExtension(file), out int scene)) continue;
            SceneCount++;
            string header = File.ReadAllText(file, Encoding.Latin1).ToUpperInvariant().Split('[')[0];
            var words = header.Split('\n').Select(line => line.Trim()).ToHashSet();
            if (words.Contains("SEA") && !words.Contains("CITY")) _seaScenes.Add(scene);
            // The 0.70 Sea Battle Arena (CJ602400) is flagged SEA CITY but is fought under sail.
            else if (scene == SeaBattleArena && words.Contains("SEA")) _seaScenes.Add(scene);
        }
    }

    public int SeaSceneCount => _seaScenes.Count;

    /// <summary>Scene INIs found in the client install (resource/ini/scenes). 0 means the client path is wrong: then no
    /// scene "exists", every quest looks uncompletable and the world has no scene travel.</summary>
    public int SceneCount { get; }

    public string ResourcePath => _resourcePath;

    public bool Exists(int scene) => RoomFile.IsRoom(scene) ? Rooms.Get(scene) != null : File.Exists(IniPath(scene));

    /// <summary>Sea scenes: the client's SEA flag, plus the open ocean (group 1000: high seas, prologue battle sea), whose
    /// scene INIs carry no SEA flag but are always sailed.</summary>
    public bool IsSea(int scene) => _seaScenes.Contains(scene) || scene / 1000 == 1000;

    public Vector3 SpawnPoint(int scene)
    {
        if (Rooms.Get(scene)?.Place("entrance") is { } entrance) return new Vector3(entrance.X, entrance.Y, entrance.Z);
        lock (_spawnPoints)
        {
            if (!_spawnPoints.TryGetValue(scene, out Vector3? point))
                _spawnPoints[scene] = point = FindSpawnPoint(scene);
            return point ?? Vector3.Zero;
        }
    }

    // In 0.70 even tree.gm contains market stalls, lamps, stonework and fences.
    // These are the diffuse materials used by trunks, palms, bamboo and whole
    // tree billboards in the district maps. Mixed terrain has a narrower set.
    private static bool IsTreePart(GmModel model, GmObject part, bool mixed)
    {
        if (!part.IsVisible || (uint)part.MaterialIndex >= model.Materials.Length) return false;
        int texture = model.Materials[part.MaterialIndex].DiffuseTexture;
        if ((uint)texture >= model.Textures.Length) return false;
        string material = model.Textures[texture].ToLowerInvariant();
        if (material is "yrd copy.bmp" or "shuc.bmp" or "treepi.bmp") return true;
        if (mixed) return false;
        return material is
            // Bark on broadleaf and conifer meshes
            "022.bmp" or "027.bmp" or "sg.bmp" or "ngw001.bmp" or "cwood_mo5cb.bmp" or
            "n05o00036.bmp" or "n1ot012.bmp" or "newbeijingt02.bmp" or "shuc01.bmp" or
            "tree.bmp" or "tree01.bmp" or "tree1.bmp" or "tree1_1.tga" or "treed.bmp" or
            "treematmap5.bmp" or "treemttoo.bmp" or
            // Palms, banana trees and bamboo
            "reda.bmp" or "rdy.tga" or "rdy11.tga" or "shu001.tga" or "shu001(2).tga" or
            "daye.tga" or "y2.tga" or "zhuzhi.tga" or
            // Full trees rendered on crossed planes, including bare winter trees
            "kglkw002.tga" or "kgw003.tga" or "knorw01.tga" or "tree3.tga" or "yz4.tga" or
            "seatwotreeiu10.tga" or "seatwotreeiu12.tga";
    }

    /// <summary>Find tall, narrow connected pieces of tree materials and merge
    /// branches within 2.5 m of the lowest foot into a single chopping target.</summary>
    public IReadOnlyList<Vector3> TreeTrunks(int scene)
    {
        lock (_treeTrunks)
        {
            if (!_treeTrunks.TryGetValue(scene, out IReadOnlyList<Vector3>? trunks))
                _treeTrunks[scene] = trunks = FindTreeTrunks(scene);
            return trunks;
        }
    }

    private List<Vector3> FindTreeTrunks(int scene)
    {
        var pieces = new List<Vector3>();
        foreach ((string name, string path) in Models(scene))
        {
            // Some maps keep the crown cards in tree.gm but bake the bark into the terrain
            // (London, Oslo) or city.gm (Semarang). Only inspect known bark materials there.
            bool mixed = name == "city" || name == scene.ToString();
            if (!mixed && !name.Contains("tree", StringComparison.Ordinal) && !name.Contains("kanshu", StringComparison.Ordinal)) continue;
            GmModel model;
            try { model = GmModel.Load(path); }
            catch (Exception exception) when (exception is IOException or FormatException or ArgumentException or IndexOutOfRangeException or UnauthorizedAccessException) { continue; }
            foreach (GmObject part in model.Objects)
            {
                if (part.BufferIndex < 0 || part.BufferIndex >= model.Buffers.Length || part.VertexCount <= 0) continue;
                if (!IsTreePart(model, part, mixed)) continue;
                Vector3[] positions = model.Buffers[part.BufferIndex].Positions;
                if (part.FirstVertex + part.VertexCount > positions.Length) continue;
                int[] root = Enumerable.Range(0, part.VertexCount).ToArray();
                int Find(int at)
                {
                    while (root[at] != at) at = root[at] = root[root[at]];
                    return at;
                }
                foreach ((int a, int b, int c) in model.ObjectTriangles(part))
                {
                    int ra = Find(a - part.FirstVertex), rb = Find(b - part.FirstVertex), rc = Find(c - part.FirstVertex);
                    root[ra] = rb;
                    root[rb] = rc;
                }
                foreach (IGrouping<int, int> piece in Enumerable.Range(0, part.VertexCount).GroupBy(Find))
                {
                    Vector3 min = new(float.MaxValue), max = new(float.MinValue);
                    foreach (int i in piece)
                    {
                        min = Vector3.Min(min, positions[part.FirstVertex + i]);
                        max = Vector3.Max(max, positions[part.FirstVertex + i]);
                    }
                    float height = max.Y - min.Y, width = MathF.Max(max.X - min.X, max.Z - min.Z);
                    if (height < 3f || height < 2f * width) continue;
                    if (width <= 3f)
                    {
                        pieces.Add(new Vector3((min.X + max.X) / 2f, min.Y, (min.Z + max.Z) / 2f));
                        continue;
                    }
                    // Tall trees in Sicily include branches wider than the trunk.
                    // Measure the base itself so the target doesn't end up under a branch.
                    if (height < 10f) continue;
                    Vector3 low = new(float.MaxValue), high = new(float.MinValue);
                    int count = 0;
                    foreach (int i in piece)
                    {
                        var v = positions[part.FirstVertex + i];
                        if (v.Y > min.Y + 1f) continue;
                        low = Vector3.Min(low, v);
                        high = Vector3.Max(high, v);
                        count++;
                    }
                    if (count >= 3 && MathF.Max(high.X - low.X, high.Z - low.Z) is >= 0.2f and <= 3f)
                        pieces.Add(new Vector3((low.X + high.X) / 2f, min.Y, (low.Z + high.Z) / 2f));
                }
            }
        }
        var trees = new List<Vector3>();
        foreach (Vector3 piece in pieces.OrderBy(p => p.Y))
        {
            if (trees.Any(tree => (tree.X - piece.X) * (tree.X - piece.X) + (tree.Z - piece.Z) * (tree.Z - piece.Z) < 2.5f * 2.5f)) continue;
            trees.Add(piece);
        }
        return trees;
    }

    /// <summary>The scene ini; a stand-in tavern or church (OpenVCO.Formats.Scenes.SceneStandIns) is built from its template's.</summary>
    private string IniPath(int scene)
    {
        string own = Path.Combine(_resourcePath, "ini", "scenes", scene + ".ini");
        int template = OpenVCO.Formats.Scenes.SceneStandIns.FilesOf(scene);
        return template == scene || File.Exists(own) ? own : Path.Combine(_resourcePath, "ini", "scenes", template + ".ini");
    }

    private Dictionary<string, string> Models(int scene)
    {
        var models = new Dictionary<string, string>();
        string ini = IniPath(scene);
        if (!File.Exists(ini)) return models;
        string modelPath = "";
        foreach (string line in File.ReadLines(ini, Encoding.Latin1))
        {
            int equals = line.IndexOf('=');
            if (equals < 0) continue;
            string key = line[..equals].Trim().ToUpperInvariant();
            string value = line[(equals + 1)..].Split(';')[0].Trim();
            if (key == "MODELPATH") modelPath = value;
            else if (key == "FILENAME" && value.Length > 0)
                models[value.ToLowerInvariant()] = Path.Combine(_resourcePath, "MODELS", modelPath, value + ".GM");
        }
        return models;
    }

    private Vector3? FindSpawnPoint(int scene)
    {
        Dictionary<string, string> models = Models(scene);
        foreach (string name in new[] { "walk_patch", "walkpatch", "walk" })
        {
            if (!models.TryGetValue(name, out string? path)) continue;
            List<Vector3> vertices = ReadVertices(path);
            if (vertices.Count < 3) continue;
            float middleX = vertices.Select(v => v.X).Order().ElementAt(vertices.Count / 2);
            float middleZ = vertices.Select(v => v.Z).Order().ElementAt(vertices.Count / 2);
            return vertices.MinBy(v => (v.X - middleX) * (v.X - middleX) + (v.Z - middleZ) * (v.Z - middleZ));
        }
        return null;
    }

    private static List<Vector3> ReadVertices(string path)
    {
        var vertices = new List<Vector3>();
        try
        {
            byte[] data = File.ReadAllBytes(path);
            int[] header = new int[9];
            for (int i = 0; i < 9; i++) header[i] = BitConverter.ToInt32(data, 8 + 4 * i);
            (int nameSize, int names, int textures, int materials, int lights, int labels, int objects, int triangles, int buffers) =
                (header[0], header[1], header[2], header[3], header[4], header[5], header[6], header[7], header[8]);

            int offset = 0x48 + nameSize + 4 * names + 4 * textures + MaterialSize * materials + LightSize * lights;
            offset += LabelSize * labels;

            var counts = new List<(int Buffer, int Vertices)>();
            for (int i = 0; i < objects; i++)
            {
                counts.Add((BitConverter.ToInt32(data, offset + 28), BitConverter.ToInt32(data, offset + 40)));
                offset += ObjectSize;
            }
            offset += 6 * triangles;

            var sizes = new List<int>();
            for (int i = 0; i < buffers; i++) sizes.Add(BitConverter.ToInt32(data, offset + 8 * i + 4));
            offset += 8 * buffers;

            for (int i = 0; i < buffers; i++)
            {
                int total = counts.Where(count => count.Buffer == i).Sum(count => count.Vertices);
                int stride = total > 0 ? sizes[i] / total : 36;
                if (stride >= 12)
                {
                    for (int k = 0; k < sizes[i] / stride; k++)
                    {
                        int at = offset + k * stride;
                        vertices.Add(new Vector3(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4), BitConverter.ToSingle(data, at + 8)));
                    }
                }
                offset += sizes[i];
            }
        }
        catch (Exception exception) when (exception is IOException or ArgumentException or UnauthorizedAccessException)
        {
            vertices.Clear();
        }
        return vertices;
    }
}
