using System.Text;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Data;

public sealed class ActionTable
{
    private readonly List<string> _codes;
    private readonly Dictionary<string, string> _codeOfAnimation;

    private ActionTable(List<string> codes, Dictionary<string, string> codeOfAnimation)
    {
        _codes = codes;
        _codeOfAnimation = codeOfAnimation;
    }

    public int Count => _codes.Count;

    public int Attack
    {
        get
        {
            int index = _codes.IndexOf(ProtocolConstants.AttackActionCode);
            return index >= 0 ? index : ProtocolConstants.AttackActionFallback;
        }
    }

    public int IndexOf(string code) => _codes.IndexOf(code);

    /// <summary>
    /// Wire action index of an emote as the client's Command window sends it in <c>DoAction &lt;name&gt;</c>
    /// (window/Action.ini names such as <c>wave_1</c>, <c>salute</c>, <c>overlook_1</c>). The name maps to the animation of
    /// action set 0 (ActGroup.ini [0]: <c>wave_1</c> -&gt; <c>wave0_1</c>, <c>salute</c> -&gt; <c>salute0</c>), its code (216)
    /// and that code's position in [prior] (31), which is what 0x11 PlayAction carries. A raw code ("216") or a full
    /// animation name ("wave0_1") also resolves. -1 when unknown.
    /// </summary>
    public int Resolve(string name)
    {
        if (name.Length == 0) return -1;
        int direct = _codes.IndexOf(name);
        if (direct >= 0) return direct;
        string lower = name.ToLowerInvariant();
        int split = lower.IndexOf('_');
        string animation = split < 0 ? lower + "0" : lower[..split] + "0" + lower[split..];
        foreach (string candidate in new[] { animation, lower })
        {
            if (_codeOfAnimation.TryGetValue(candidate, out string? code) && _codes.IndexOf(code) is var index and >= 0)
                return index;
        }
        return -1;
    }

    public static ActionTable Load(string resourcePath)
    {
        string path = Path.Combine(resourcePath, "ini", "actgroup.ini");
        var codes = new Dictionary<int, string>();
        var animations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(path))
        {
            string section = "";
            foreach (string raw in File.ReadLines(path, Encoding.Latin1))
            {
                string line = raw.Split(';')[0].Trim();
                if (line.StartsWith('['))
                {
                    section = line.Trim('[', ']').Trim().ToLowerInvariant();
                }
                else if (line.Contains('='))
                {
                    string[] parts = line.Split('=', 2);
                    string key = parts[0].Trim();
                    string value = parts[1].Trim();
                    if (section == "prior" && int.TryParse(key, out int position) && position >= 0)
                        codes[position] = value;
                    else if (section == "0" && value.Length > 0)
                        animations.TryAdd(value.ToLowerInvariant(), key);
                }
            }
        }
        var list = new List<string>();
        if (codes.Count > 0)
        {
            for (int i = 0; i <= codes.Keys.Max(); i++)
                list.Add(codes.GetValueOrDefault(i, ""));
        }
        return new ActionTable(list, animations);
    }
}
