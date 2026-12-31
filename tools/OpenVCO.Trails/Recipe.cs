using System.Numerics;

namespace OpenVCO.Trails;

/// <summary>A recipe as written: words line by line, what follows a "set" up to "end" with it. The words are explained in
/// docs/design/expedition-writing.md, "The map".</summary>
sealed class Recipe
{
    public sealed class Line
    {
        public int Number; public string Word = ""; public List<string> Args = new(); public readonly Dictionary<string, string> Named = new(); public List<Line> Inside = new();
        /// <summary>What stands behind the ":", points divided by "|".</summary>
        public List<float[]> Points = new();
        public string File = "";
        public Exception Bad(string why) => new FormatException($"{File}, line {Number} ({Word}): {why}");
        public float F(int i) => i < Args.Count && float.TryParse(Args[i], out float v) ? v : throw Bad($"number {i + 1} is missing or no number");
        public string S(int i) => i < Args.Count ? Args[i] : throw Bad($"word {i + 1} is missing");
        public float N(string name, float otherwise) => !Named.TryGetValue(name, out var s) ? otherwise : float.TryParse(s, out float v) ? v : throw Bad(name + " is no number");
        public string T(string name, string otherwise = "") => Named.TryGetValue(name, out var s) ? s : otherwise;
        public Vector3 Tint => Named.TryGetValue("tint", out var s) ? s.Split(',') is { Length: 3 } c ? new(float.Parse(c[0]), float.Parse(c[1]), float.Parse(c[2])) : throw Bad("tint r,g,b") : Vector3.One;
        /// <summary>The colour of all the light, "tint r,g,b" or "tint tint=r,g,b": a line that says neither is a mistake and not a map without a colour.</summary>
        public Vector3 Whole { get { if (!Named.ContainsKey("tint")) Named["tint"] = S(0); return Tint; } }
    }

    public readonly List<Line> Lines = new();
    public IEnumerable<Line> All(string word) => Lines.Where(l => l.Word == word);
    public Line? One(string word) => Lines.LastOrDefault(l => l.Word == word);

    public static Recipe Read(string path)
    {
        var r = new Recipe(); r.Read(path, 0); return r;
    }

    /// <summary>danger &lt;name&gt; x z &lt;radius&gt; &lt;bees, fire, dust, ice, stones, buckets, flood, glare or none&gt;: a spot of the last enemy's trick, a ring that warns, then what it warns of</summary>
    static IEnumerable<string> Danger(string line)
    {
        string[] w = line.Split('#')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (w.Length == 0 || w[0] != "danger") { yield return line; yield break; }
        if (w.Length < 6) throw new FormatException("danger needs a name, x, z, a radius and a look: " + line);
        float r = float.Parse(w[4]); string Ring(string tint, float shine) => $"  lathe SCENE/di03.bmp 0 0.03 0 sides=28 metres=1 block=no tint={tint} glow={shine} : {r - 0.28f:0.##} 0 | {r - 0.24f:0.##} 0.05 | {r:0.##} 0.05 | {r + 0.04f:0.##} 0";
        yield return $"state {w[1]} off|warn|on";
        yield return $"place {w[1]} {w[2]} {w[3]} 0";
        yield return $"set {w[1]}-warn {w[2]} {w[3]} when={w[1]}=warn"; yield return Ring("1.7,1.25,0.35", 1); yield return "end";
        yield return $"set {w[1]}-on {w[2]} {w[3]} when={w[1]}=on"; yield return Ring("1.7,0.4,0.15", 1);
        for (int i = 0; i < 5; i++)
        {
            float a = i * 1.257f + 0.4f, d = i == 0 ? 0 : r * 0.55f; string at = $"{MathF.Sin(a) * d:0.##}", az = $"{MathF.Cos(a) * d:0.##}";
            if (w[5] is "bees" or "dust") yield return $"  lamp smoke {at} {(w[5] == "bees" ? 0.7f : 0.1f):0.##} {az} {(w[5] == "bees" ? 0.9f : 1.6f):0.##} 1.1";
            if (w[5] == "fire") yield return $"  lamp flames {at} 0.05 {az} 0.8 1";
        }
        yield return "end";
        if (w[5] is "steam" or "fumes" or "sand" or "shot")
        {
            // clouds and shots are the client's alone, but a shot tears a few clods out of the ground; sand leaves a heap under what still trickles down
            yield return $"set {w[1]}-lies {w[2]} {w[3]} when={w[1]}=on";
            if (w[5] == "sand") yield return $"  lathe SCENE/ays004.bmp 0 0.02 0 sides=22 metres=4 block=no : {r * 0.92f:0.##} 0 | {r * 0.5f:0.##} 0.3 | {r * 0.2f:0.##} 0.55 | 0 0.6";
            if (w[5] == "shot") for (int i = 0; i < 6; i++) yield return $"  box SCENE/di01.bmp {MathF.Sin(i * 2.4f) * (0.15f + 0.1f * i):0.##} -0.03 {MathF.Cos(i * 2.4f) * (0.15f + 0.1f * i):0.##} 0.16 0.1 0.13 turn={i * 67 % 360} lean={10 + i * 23 % 25} rough=0.03 metres=1.5 tint=0.6,0.52,0.45 block=no";
            yield return $"  lamp {w[5]} 0 0 0 {r:0.##} 1";
            yield return "end"; yield break;
        }
        if (w[5] == "logs")
        {
            // three trunks that roll in from the side their spot lies on, each with a condition (said twice, three, four times) and a lamp of its own
            for (int i = 0; i < 3; i++)
            {
                string when = string.Join("&", Enumerable.Repeat(w[1] + "=on", i + 2)); float at = (i - 1) * r * 0.55f, lng = r * (1.5f - 0.18f * i);
                yield return $"set {w[1]}-log{i} {w[2]} {w[3]} when={when}";
                yield return $"  lamp logs {at:0.##} 0.3 0 {r:0.##} 1";
                yield return $"  lathe SCENE/treepi.bmp {at:0.##} -0.02 {-lng / 2:0.##} sides=9 lie=yes turn=0 metres=1.2 tint=1,0.9,0.72 block=no : 0 0 | 0.33 0.01 | 0.3 {lng:0.##} | 0 {lng + 0.01f:0.##}";
                yield return "end";
            }
            yield break;
        }
        if (w[5] is "flood" or "glare")
        {
            // a sheet of water, or a spot of hot light, as wide as the ring; what sprays or burns over it is the client's
            yield return $"set {w[1]}-lies {w[2]} {w[3]} when={w[1]}=on";
            yield return $"  lathe SCENE/di03.bmp 0 0.02 0 sides=28 metres=1.5 block=no tint={(w[5] == "flood" ? "0.42,0.6,0.68" : "2,1.9,1.6")} glow={(w[5] == "flood" ? "0.25" : "1")} : 0 0.04 | {r - 0.3f:0.##} 0.04 | {r - 0.26f:0.##} 0";
            yield return $"  lamp {w[5]} 0 0 0 {r:0.##} 1";
            yield return "end"; yield break;
        }
        if (w[5] is not ("ice" or "stones" or "buckets" or "snow")) yield break;
        // what comes down from above: the client lets everything fall that shares its condition with a lamp of one of these kinds. The
        // condition is said twice, so that the ring, which has it once, stays where it is
        yield return $"set {w[1]}-fall {w[2]} {w[3]} when={w[1]}=on&{w[1]}=on";
        yield return $"  lamp {w[5]} 0 0 0 {r:0.##} 1";
        for (int i = 0; i < 7; i++)
        {
            float a = i * 2.4f + 0.7f, d = r * 0.8f * MathF.Sqrt((i + 0.3f) / 7), s = 0.75f + 0.25f * MathF.Cos(i * 5.1f), turn = i * 67 % 360, lean = 8 + i * 23 % 25; string at = $"{MathF.Sin(a) * d:0.##} {(w[5] == "buckets" ? 0 : -0.06f):0.##} {MathF.Cos(a) * d:0.##}";
            if (w[5] == "ice") yield return $"  box SCENE/JQ009.bmp {at} {0.8f * s:0.##} {0.5f * s:0.##} {0.65f * s:0.##} turn={turn} lean={lean} rough=0.06 metres=1.9 tint=0.95,1.2,1.35 glow=0.12 block=no";
            if (w[5] == "stones") yield return $"  box SCENE/JQ008.bmp {at} {0.62f * s:0.##} {0.48f * s:0.##} {0.55f * s:0.##} turn={turn} lean={lean} rough=0.12 metres=1.6 block=no";
            if (w[5] == "snow") yield return $"  box SCENE/602/201/hanghai2ayssnow006.bmp {at} {0.75f * s:0.##} {0.42f * s:0.##} {0.7f * s:0.##} turn={turn} lean={lean} rough=0.14 metres=3 block=no";
            if (w[5] == "buckets" && i < 4) yield return $"  lathe SCENE/wood_c0.bmp {at} sides=12 lie=yes turn={turn} metres=0.6 tint=0.8,0.9,0.95 block=no : 0 0 | 0.2 0 | 0.27 0.42 | 0.24 0.42 | 0.2 0.1 | 0 0.1";
        }
        yield return "end";
    }

    void Read(string path, int depth)
    {
        Line? set = null; int n = 0;
        foreach ((string raw, int number) in File.ReadAllLines(path).SelectMany((l, i) => Danger(l).Select(x => (x, i + 1))))
        {
            n = number;
            string text = raw.Split('#')[0].Trim();
            if (text.Length == 0) continue;
            var line = new Line { Number = n, File = Path.GetFileName(path) };
            int colon = text.IndexOf(" : ", StringComparison.Ordinal);
            if (colon >= 0)
            {
                foreach (string p in text[(colon + 3)..].Split('|')) line.Points.Add(p.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => float.TryParse(x, out float v) ? v : throw line.Bad("\"" + x + "\" is no number")).ToArray());
                text = text[..colon];
            }
            var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries); line.Word = words[0];
            // name=value anywhere, the rest in order
            foreach (string w in words.Skip(1)) { int eq = w.IndexOf('='); if (eq > 0) line.Named[w[..eq]] = w[(eq + 1)..]; else line.Args.Add(w); }
            if (line.Word == "title") { line.Args = new() { text[5..].Trim() }; }
            if (line.Word == "use") { if (depth > 3) throw line.Bad("files use each other"); Read(Path.Combine(Path.GetDirectoryName(path)!, line.S(0)), depth + 1); continue; }
            if (line.Word == "end") { if (set == null) throw line.Bad("no set to end"); set = null; continue; }
            if (set != null) { set.Inside.Add(line); continue; }
            Lines.Add(line);
            if (line.Word == "set") set = line;
        }
        if (set != null) throw set.Bad("has no \"end\"");
    }
}
