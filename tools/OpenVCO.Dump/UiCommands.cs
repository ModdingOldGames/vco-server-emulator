using System.Text;
using OpenVCO.Formats;
using OpenVCO.Formats.Ui;

namespace OpenVCO.Dump;

public static class UiCommands
{
    private static UiLibrary? _lib;

    public static UiLibrary Library(ResourceLocator locator)
    {
        if (_lib != null) return _lib;
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        _lib = UiLibrary.Load(locator, Encoding.GetEncoding(936));
        return _lib;
    }

    private static UiElement Open(UiLibrary lib, string name)
    {
        if (File.Exists(name) && name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) return lib.BuildXmlFile(Path.GetFullPath(name)) ?? throw new ArgumentException("no controls in " + name);
        return lib.Open(Path.GetFileName(name).EndsWith(".ini", StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(name) : name)
            ?? throw new ArgumentException("unknown window '" + name + "' (see ui-list)");
    }

    public static int ToPng(ResourceLocator locator, string window, string output, Dictionary<string, string> options)
    {
        var lib = Library(locator);
        var root = Open(lib, window);
        var renderer = new UiRenderer(lib) { Outlines = options.ContainsKey("outline"), State = options.GetValueOrDefault("state") ?? "default" };
        var rgba = renderer.Render(root, options.ContainsKey("screen"), out int w, out int h);
        string? dir = Path.GetDirectoryName(Path.GetFullPath(output));
        if (dir != null) Directory.CreateDirectory(dir);
        File.WriteAllBytes(output, Png.Encode(w, h, rgba));
        int controls = root.Descendants().Count() + 1;
        Console.WriteLine($"{root.Name}: {controls} controls, {w}x{h}, missing draws {renderer.MissingDraws}, missing textures {renderer.MissingTextures}" +
                          (renderer.MissingTextureNames.Count > 0 ? " (" + string.Join(", ", renderer.MissingTextureNames) + ")" : "") + " -> " + output);
        return 0;
    }

    public static int Tree(ResourceLocator locator, string window, Dictionary<string, string> options)
    {
        var lib = Library(locator);
        var root = Open(lib, window);
        void Print(UiElement e, int depth)
        {
            var d = lib.Draws.Get(e.DrawDefault);
            string draw = e.DrawDefault == null ? "" : d == null ? $" draw={e.DrawDefault}(MISSING)" : $" draw={e.DrawDefault}[{d.Texture ?? d.Kind.ToString()} {d.Rect}]";
            string text = e.Caption.Length > 0 ? $" \"{e.Caption}\"" : "";
            Console.WriteLine($"{new string(' ', depth * 2)}{e.Kind} {(e.Name.Length > 0 ? e.Name : "-")} <{e.ClassName}> @{e.X},{e.Y} {e.Width}x{e.Height}{(e.AlignMode != 0 ? " tamode=" + e.AlignMode : "")}{draw}{text}{(e.Logic != null ? " logic=" + e.Logic : "")}{(e.Visible ? "" : " hidden")}");
            foreach (var c in e.Children) Print(c, depth + 1);
        }
        Print(root, 0);
        foreach (var w in lib.Warnings.Distinct().Take(int.Parse(options.GetValueOrDefault("warnings") ?? "20"))) Console.Error.WriteLine("warning: " + w);
        return 0;
    }

    /// <summary>Title of an XML window: caption of a control named lblTitle, else the first ST16 label.</summary>
    public static string TitleOf(UiElement root)
    {
        var title = root.Find("lblTitle");
        if (title != null && title.Caption.Length > 0) return title.Caption;
        foreach (var d in root.Descendants())
            if (d.Kind == UiControlKind.Label && string.Equals(d.Font, "ST16", StringComparison.OrdinalIgnoreCase) && d.Caption.Length > 0) return d.Caption;
        return "";
    }

    public static int List(ResourceLocator locator, Dictionary<string, string> options)
    {
        var lib = Library(locator);
        bool md = options.ContainsKey("md");
        if (md) Console.WriteLine("| Window | File | Logic | Size | Title (English text table) | dlgload |\n|---|---|---|---|---|---|");
        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in lib.XmlWindows.Values.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var doc = lib.Document(file);
            if (doc == null) continue;
            bool loaded = lib.Dialogs.Any(d => string.Equals(d.ResolvedPath, file, StringComparison.OrdinalIgnoreCase));
            foreach (var top in doc.Root.Children)
                foreach (var node in top.Children)
                {
                    var e = lib.BuildXml(node, file);
                    string name = e.Name.Length > 0 ? e.Name : Path.GetFileNameWithoutExtension(file);
                    if (!listed.Add(file + "|" + name)) continue;
                    string row = md
                        ? $"| {name} | {file} | {e.Logic ?? ""} | {e.Width}x{e.Height} | {TitleOf(e).Replace("|", "/")} | {(loaded ? "yes" : "no")} |"
                        : $"{name,-28} {file,-44} {e.Logic ?? "",-40} {e.Width}x{e.Height} {TitleOf(e)}{(loaded ? "" : " [not in dlgload]")}";
                    Console.WriteLine(row);
                }
        }
        foreach (string s in UiScreens.Names) Console.WriteLine(md ? $"| {s} | (screen, UiScreens) | | 1024x768 | | |" : $"{s,-28} (screen)");
        Console.Error.WriteLine($"{lib.XmlWindows.Count} xml names, {lib.Dialogs.Count} dlgload entries, {lib.Types.Count} type keys, {lib.Draws.Count} draws, {lib.Controls.Count} ini sections, {lib.Text.Count} strings");
        return 0;
    }
}
