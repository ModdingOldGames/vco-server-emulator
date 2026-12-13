using System.Text.RegularExpressions;
using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

/// <summary>
/// Tooltip texts of the client (resource/ini/window/suspend/data): Suspend.ini holds the hover text of skills, stunts
/// (unique skills, US_* per level), pets, faces and UI elements; Buffs_suspend.ini the buff/state texts. 0.70 has 912 and
/// 856 sections (1.21: 420 and 102). Numbers the server fills in stay as ${NAME} placeholders. For stunts the SP cost
/// and the weapon/tool requirement are parsed out of the text [high: client text]; effects stay text.
/// </summary>
public sealed partial class Generator
{
    private static readonly Regex SpCost = new(@"(?:consumes?|costs?)\s*(\d+)\s*(?:points?\s*of\s*)?SP", RegexOptions.IgnoreCase);

    private sealed class TooltipOut
    {
        public string Key { get; set; } = "";
        public string Title { get; set; } = "";
        public List<string> Lines { get; set; } = new();
        public int? SpCost { get; set; }
        public string? Requires { get; set; }
    }

    private void WriteTooltips(string path)
    {
        const string suspend = "ini/window/suspend/data/Suspend.ini", buffs = "ini/window/suspend/data/Buffs_suspend.ini";
        List<TooltipOut> Read(string file, bool stunts)
        {
            var list = new List<TooltipOut>();
            if (!_client.Exists(file)) return list;
            foreach (IniSection section in _client.Ini(file).Sections)
            {
                if (section.Name.Length == 0) continue;
                bool isStunt = section.Name.StartsWith("US_", StringComparison.OrdinalIgnoreCase);
                if (stunts != isStunt) continue;
                var lines = new List<string>();
                for (int i = 0; i < 16; i++)
                    if (section.Get(i + ".item") is { } raw && Clean(raw) is { Length: > 0 } line) lines.Add(line);
                if (lines.Count == 0) continue;
                var tip = new TooltipOut { Key = section.Name.Trim(), Title = lines[0], Lines = lines.Skip(1).ToList() };
                if (SpCost.Match(string.Join(" ", lines)) is { Success: true } sp) tip.SpCost = int.Parse(sp.Groups[1].Value);
                tip.Requires = lines.FirstOrDefault(l => l.Contains("requires", StringComparison.OrdinalIgnoreCase));
                list.Add(tip);
            }
            return list;
        }
        Json.Write(path, new
        {
            Header = Header("resource/" + suspend + " (stunts US_*, other hover texts)", "resource/" + buffs + " (buffs/states)"),
            Stunts = Read(suspend, true),
            Buffs = Read(buffs, false),
            Other = Read(suspend, false),
        });
    }
}
