using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace OpenVCO.Formats.Ui
{
    /// <summary>A dialog listed in a dlgload.xml group.</summary>
    public sealed class UiDialogEntry
    {
        public UiDialogEntry(string group, string rootWindow, string file)
        {
            Group = group;
            RootWindow = rootWindow;
            File = file;
        }

        public string Group { get; }
        public string RootWindow { get; }
        /// <summary>Path as written (e.g. "resource/ui/main/dlg/dlgChat.xml").</summary>
        public string File { get; }
        /// <summary>Resource-relative path ("UI/main/dlg/dlgChat.xml") or null when the file is missing.</summary>
        public string? ResolvedPath { get; internal set; }
    }

    /// <summary>
    /// Everything needed to build the original UI: draw primitives, INI templates, XML control templates
    /// (UI/type/*.xml), dialog lists (dlgload.xml), fonts and display text; plus resolution of a window name into a
    /// <see cref="UiElement"/> tree.
    /// </summary>
    public sealed class UiLibrary
    {
        private readonly Dictionary<string, UiXmlNode> _types = new Dictionary<string, UiXmlNode>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _xmlWindows = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, UiXmlDocument> _docs = new Dictionary<string, UiXmlDocument>(StringComparer.OrdinalIgnoreCase);
        private readonly Encoding? _gbk;

        private UiLibrary(ResourceLocator locator, Encoding? gbk)
        {
            Locator = locator;
            _gbk = gbk;
        }

        public ResourceLocator Locator { get; }
        public UiDrawTable Draws { get; private set; } = new UiDrawTable();
        public UiControlIni Controls { get; private set; } = new UiControlIni();
        public UiTextTable Text { get; private set; } = new UiTextTable();
        public UiFontTable Fonts { get; private set; } = new UiFontTable();
        public List<UiDialogEntry> Dialogs { get; } = new List<UiDialogEntry>();
        public IReadOnlyDictionary<string, UiXmlNode> Types => _types;
        /// <summary>XML window name (root element "name") -> resource-relative file.</summary>
        public IReadOnlyDictionary<string, string> XmlWindows => _xmlWindows;
        /// <summary>Unresolved references met while building (missing draws, types, textures are checked by callers).</summary>
        public List<string> Warnings { get; } = new List<string>();

        /// <param name="locator">Client install.</param>
        /// <param name="gbk">Optional GB2312/GBK encoding (code page 936) for Chinese text; Latin-1 is used otherwise.</param>
        /// <param name="chineseText">Load the original Chinese strings (ui_template) instead of the English ones.</param>
        public static UiLibrary Load(ResourceLocator locator, Encoding? gbk = null, bool chineseText = false)
        {
            var lib = new UiLibrary(locator, gbk);
            lib.Draws = UiDrawTable.LoadDefault(locator);
            lib.Controls = UiControlIni.LoadDefault(locator);
            lib.Text = UiTextTable.LoadDefault(locator, chineseText, gbk);
            string? fonts = locator.Find("ini/fonts.ini");
            if (fonts != null) lib.Fonts = UiFontTable.Load(fonts, gbk);
            lib.LoadTypes();
            lib.LoadDialogLists();
            lib.IndexXmlWindows();
            return lib;
        }

        // ------------------------------------------------------------------ loading

        private void LoadTypes()
        {
            string? folder = Locator.Find("UI/type");
            if (folder == null) return;
            var files = new List<string>(Directory.GetFiles(folder, "*.xml"));
            files.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (string f in files)
            {
                var doc = UiXmlDocument.Load(f, _gbk);
                foreach (var top in doc.Root.Children)
                    foreach (var t in top.Children)
                    {
                        string? name = t.Get("name");
                        if (string.IsNullOrEmpty(name)) continue;
                        // the first definition wins (files in name order): button.xml's Button/Default (gold
                        // caption 232,191,32) and CheckButton/Default (check box art) over default.xml's later copies
                        // (magenta caption, 65x22 button art), as the 0.70 and 1.21 captures show
                        string key = t.Element + "|" + name;
                        if (!_types.ContainsKey(key)) _types[key] = t;
                        if (!_types.ContainsKey(name!)) _types[name!] = t;
                    }
            }
        }

        private void LoadDialogLists()
        {
            foreach (string rel in new[] { "UI/dlgload.xml", "UI/main/dlgload.xml" })
            {
                string? path = Locator.Find(rel);
                if (path == null) continue;
                var doc = UiXmlDocument.Load(path, _gbk);
                foreach (var load in doc.Root.Children)
                    foreach (var group in load.Children)
                    {
                        if (!group.Element.Equals("group", StringComparison.OrdinalIgnoreCase)) continue;
                        foreach (var dialog in group.Children)
                        {
                            string? file = dialog.Get("createfile");
                            if (file == null) continue;
                            var entry = new UiDialogEntry(group.Get("name") ?? "", group.Get("rootwnd") ?? "", file);
                            string relative = StripResource(file);
                            entry.ResolvedPath = Locator.Find(relative) != null ? relative : null;
                            if (rel == "UI/dlgload.xml") Dialogs.Add(entry);
                        }
                    }
            }
        }

        private void IndexXmlWindows()
        {
            string? ui = Locator.Find("UI");
            if (ui == null) return;
            foreach (string f in Directory.GetFiles(ui, "*.xml", SearchOption.AllDirectories))
            {
                string rel = "UI/" + f.Substring(ui.Length).TrimStart('\\', '/').Replace('\\', '/');
                if (rel.StartsWith("UI/type/", StringComparison.OrdinalIgnoreCase) || rel.EndsWith("dlgload.xml", StringComparison.OrdinalIgnoreCase)) continue;
                var doc = Document(rel);
                if (doc == null) continue;
                foreach (var top in doc.Root.Children)
                    foreach (var w in top.Children)
                    {
                        string? name = w.Get("name");
                        if (!string.IsNullOrEmpty(name) && !_xmlWindows.ContainsKey(name!)) _xmlWindows[name!] = rel;
                    }
                string stem = Path.GetFileNameWithoutExtension(f);
                if (!_xmlWindows.ContainsKey(stem)) _xmlWindows[stem] = rel;
            }
        }

        private static string StripResource(string path)
        {
            string p = path.Replace('\\', '/');
            return p.StartsWith("resource/", StringComparison.OrdinalIgnoreCase) ? p.Substring(9) : p;
        }

        /// <summary>Parsed XML by resource-relative path (cached).</summary>
        public UiXmlDocument? Document(string relativeOrAbsolute)
        {
            if (_docs.TryGetValue(relativeOrAbsolute, out var cached)) return cached;
            string? path = File.Exists(relativeOrAbsolute) ? relativeOrAbsolute : Locator.Find(StripResource(relativeOrAbsolute));
            if (path == null) return null;
            var doc = UiXmlDocument.Load(path, _gbk);
            _docs[relativeOrAbsolute] = doc;
            return doc;
        }

        /// <summary>Absolute path of a draw's texture (resource/TEXTURES/&lt;texture&gt;.tx), or null.</summary>
        public string? TexturePath(UiDraw? draw)
        {
            if (draw?.Texture == null) return null;
            return Locator.Find("TEXTURES/" + draw.Texture.Replace('\\', '/') + ".tx");
        }

        // ------------------------------------------------------------------ public entry points

        /// <summary>Every name <see cref="Open"/> accepts: screens, XML windows/files, INI window sections.</summary>
        public IEnumerable<string> WindowNames()
        {
            foreach (var s in UiScreens.Names) yield return s;
            foreach (var k in _xmlWindows.Keys) yield return k;
        }

        /// <summary>
        /// Builds a window by name: a screen (UiScreens), an XML window name ("dlgRoleGoods") or file stem
        /// ("DlgRoleGoods"), an XML path, or a control.ini / interface_main.ini section ("Login", "ControlPanel").
        /// </summary>
        public UiElement? Open(string name)
        {
            var screen = UiScreens.Build(this, name);
            if (screen != null) return screen;
            if (name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) return BuildXmlFile(name);
            if (_xmlWindows.TryGetValue(name, out var rel))
            {
                var doc = Document(rel);
                if (doc == null) return null;
                foreach (var top in doc.Root.Children)
                    foreach (var w in top.Children)
                        if (string.Equals(w.Get("name"), name, StringComparison.OrdinalIgnoreCase)) return BuildXml(w, rel);
                return BuildXmlFile(rel);
            }
            return Controls.Get(name) != null ? BuildIni(name) : null;
        }

        /// <summary>Builds the top-level controls of an XML file; a file with several becomes a 1024x768 screen holding them.</summary>
        public UiElement? BuildXmlFile(string relativeOrAbsolute)
        {
            var doc = Document(relativeOrAbsolute);
            if (doc == null) return null;
            var roots = new List<UiXmlNode>();
            foreach (var top in doc.Root.Children) roots.AddRange(top.Children);
            if (roots.Count == 0) return null;
            if (roots.Count == 1) return BuildXml(roots[0], relativeOrAbsolute);
            var screen = new UiElement(Path.GetFileNameWithoutExtension(relativeOrAbsolute), UiControlKind.Window, "screen", UiSource.Screen) { Width = 1024, Height = 768 };
            foreach (var r in roots) screen.Add(BuildXml(r, relativeOrAbsolute));
            return screen;
        }

        // ------------------------------------------------------------------ XML system

        /// <summary>Resolves a template reference: "type" attribute, matched by element then by name.</summary>
        public UiXmlNode? FindType(string element, string? type)
        {
            if (string.IsNullOrEmpty(type)) return null;
            if (_types.TryGetValue(element + "|" + type, out var t)) return t;
            return _types.TryGetValue(type!, out t) ? t : null;
        }

        private sealed class Merged
        {
            public readonly Dictionary<string, string> Attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public readonly List<UiXmlNode> Children = new List<UiXmlNode>();
        }

        private Merged Merge(UiXmlNode node, int depth)
        {
            var merged = new Merged();
            var type = depth < 8 ? FindType(node.Element, node.Get("type")) : null;
            if (node.Get("type") is string tn && tn.Length > 0 && type == null) Warnings.Add("type '" + tn + "' not found (" + node.Element + ")");
            if (type != null && !ReferenceEquals(type, node))
            {
                var baseMerged = Merge(type, depth + 1);
                foreach (var kv in baseMerged.Attributes)
                    if (!kv.Key.Equals("name", StringComparison.OrdinalIgnoreCase)) merged.Attributes[kv.Key] = kv.Value;
                merged.Children.AddRange(baseMerged.Children);
            }
            foreach (var kv in node.Attributes)
                if (!kv.Key.Equals("type", StringComparison.OrdinalIgnoreCase)) merged.Attributes[kv.Key] = kv.Value;
            foreach (var child in node.Children)
            {
                int index = merged.Children.FindIndex(c => c.Element.Equals(child.Element, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrEmpty(child.Get("name")) && string.Equals(c.Get("name"), child.Get("name"), StringComparison.OrdinalIgnoreCase));
                if (index >= 0)
                {
                    // instance child refines the template child: template attributes first, then the instance's
                    var combined = new UiXmlNode(child.Element, child.Line);
                    foreach (var kv in merged.Children[index].Attributes) combined.Set(kv.Key, kv.Value);
                    foreach (var kv in child.Attributes) combined.Set(kv.Key, kv.Value);
                    foreach (var c in merged.Children[index].Children) combined.AddChild(c);
                    foreach (var c in child.Children) combined.AddChild(c);
                    merged.Children[index] = combined;
                }
                else merged.Children.Add(child);
            }
            return merged;
        }

        public static UiControlKind KindOfElement(string element)
        {
            switch (element.ToLowerInvariant())
            {
                case "c3dwnd": return UiControlKind.Window;
                case "c3dbutton": return UiControlKind.Button;
                case "c3dradiobutton": return UiControlKind.RadioButton;
                case "c3dcheckbutton": return UiControlKind.CheckButton;
                case "c3dlabel": return UiControlKind.Label;
                case "c3dimagebox":
                case "c3dviewimagebox": return UiControlKind.Image;
                case "c3dtinputbox":
                case "ccmdinput": return UiControlKind.InputBox;
                case "c3dtedit": return UiControlKind.Edit;
                case "c3dcombobox": return UiControlKind.ComboBox;
                case "c3dscrollbar": return UiControlKind.ScrollBar;
                case "c3dtmultilistbox":
                case "c3dmultilistbox": return UiControlKind.ListBox;
                case "c3dgrid":
                case "c3dimagegrid":
                case "c3dgridview":
                case "c3dtextgrid": return UiControlKind.Grid;
                case "c3dprogressbar": return UiControlKind.ProgressBar;
                case "c3dtoolsbar": return UiControlKind.ToolBar;
                case "c3dmodelbox": return UiControlKind.ModelView;
                case "cfullmap": return UiControlKind.Map;
                default: return UiControlKind.Custom;
            }
        }

        /// <summary>Builds one XML control (and its subtree) with template inheritance and layout applied.</summary>
        public UiElement BuildXml(UiXmlNode node, string? file = null)
        {
            var e = BuildXmlRecursive(node, file, 0);
            ApplyScreenAnchors(e);
            return e;
        }

        private UiElement BuildXmlRecursive(UiXmlNode node, string? file, int depth)
        {
            var m = Merge(node, 0);
            var a = m.Attributes;
            string Attr(string k) => a.TryGetValue(k, out var v) ? v : string.Empty;
            var e = new UiElement(Attr("name"), KindOfElement(node.Element), node.Element, UiSource.Xml)
            {
                Origin = (file ?? "?") + ":" + node.Line,
            };
            foreach (var kv in a) e.Properties[kv.Key] = kv.Value;
            e.X = Int(a, "left") ?? Int(a, "letf") ?? 0;
            e.Y = Int(a, "top") ?? 0;
            e.Width = Int(a, "width") ?? 0;
            e.Height = Int(a, "height") ?? Int(a, "heght") ?? 0;
            e.AlignMode = Int(a, "tamode") ?? 0;
            e.DrawDefault = NonEmpty(Attr("draw_default"));
            e.DrawMouseIn = NonEmpty(Attr("draw_mousein"));
            e.DrawMouseDown = NonEmpty(Attr("draw_mousedown"));
            e.DrawDisable = NonEmpty(Attr("draw_disable"));
            e.CaptionKey = NonEmpty(Attr("caption"));
            e.Caption = Text.Resolve(e.CaptionKey);
            e.Help = Text.Resolve(NonEmpty(Attr("help")));
            e.Font = NonEmpty(Attr("font"));
            string color = Attr("caption_color");
            if (color.Length == 0) color = Attr("color_default");
            if (color.Length == 0) color = Attr("force_color");
            if (color.Length == 0) color = Attr("forecolor");
            e.CaptionColor = UiColor.Parse(color, 0xFFFFFFFF);
            e.Visible = !IsFalse(Attr("visible"));
            e.Logic = NonEmpty(Attr("logic"));
            e.TextLeft = Int(a, "char_left") ?? 0;
            e.TextTop = Int(a, "char_top") ?? 0;
            e.MaxChars = Int(a, "maxword") ?? 0;
            if (e.Kind == UiControlKind.ListBox && a.TryGetValue("list_default", out var list)) e.Properties["list_default_text"] = ResolveList(list);

            foreach (var child in m.Children)
                if (depth < 32) e.Add(BuildXmlRecursive(child, file, depth + 1));

            SizeFromContent(e, Int(a, "showwidth"));
            if (e.Kind == UiControlKind.ScrollBar) LayoutScrollBar(e, a);
            LayoutChildren(e);
            return e;
        }

        private string ResolveList(string list)
        {
            var parts = list.Split(',');
            for (int i = 0; i < parts.Length; i++) parts[i] = Text.Resolve(parts[i].Trim());
            return string.Join("\n", parts);
        }

        private void SizeFromContent(UiElement e, int? showWidth)
        {
            var draw = Draws.Get(e.DrawDefault);
            if (e.DrawDefault != null && draw == null) Warnings.Add("draw '" + e.DrawDefault + "' not found (" + e.Origin + ")");
            if (e.Width <= 0 && draw != null) e.Width = draw.Width;
            if (e.Height <= 0 && draw != null) e.Height = draw.Height;
            if (e.Kind == UiControlKind.Label || ((e.Kind == UiControlKind.Button || e.Kind == UiControlKind.RadioButton) && draw == null))
            {
                int h = Fonts.HeightOf(e.Font);
                if (e.Width <= 0) e.Width = showWidth ?? Math.Max(8, e.Caption.Length * (h / 2 + 1));
                if (e.Height <= 0) e.Height = h + 2;
            }
            if ((e.Width <= 0 || e.Height <= 0) && e.Children.Count > 0)
            {
                int w = 0, h = 0;
                foreach (var c in e.Children)
                {
                    if ((c.AlignMode & 3) != 0) continue;
                    w = Math.Max(w, c.X + c.Width);
                    h = Math.Max(h, c.Y + c.Height);
                }
                if (e.Width <= 0) e.Width = w;
                if (e.Height <= 0) e.Height = h;
            }
        }

        private void LayoutScrollBar(UiElement bar, Dictionary<string, string> a)
        {
            UiElement? sub = null, track = null, add = null;
            foreach (var c in bar.Children)
            {
                if (c.Name.Equals("btn_sub", StringComparison.OrdinalIgnoreCase)) sub = c;
                else if (c.Name.Equals("btn_track", StringComparison.OrdinalIgnoreCase)) track = c;
                else if (c.Name.Equals("btn_add", StringComparison.OrdinalIgnoreCase)) add = c;
            }
            if (bar.Width <= 0) bar.Width = Math.Max(sub?.Width ?? 0, add?.Width ?? 0);
            if (sub != null) Place(sub, a, "btn_sub", 0, 0);
            if (track != null) Place(track, a, "btn_track", 0, sub?.Height ?? 0);
            if (add != null) Place(add, a, "btn_add", 0, Math.Max(0, bar.Height - add.Height));
        }

        private static void Place(UiElement c, Dictionary<string, string> barAttributes, string prefix, int defaultX, int defaultY)
        {
            bool hasTop = c.Properties.ContainsKey("top"), hasLeft = c.Properties.ContainsKey("left");
            if (Int(barAttributes, prefix + "_x") is int x) c.X = x; else if (!hasLeft) c.X = defaultX;
            if (Int(barAttributes, prefix + "_y") is int y && (y != 0 || !hasTop)) c.Y = y; else if (!hasTop) c.Y = defaultY;
        }

        private static void LayoutChildren(UiElement e)
        {
            foreach (var c in e.Children)
            {
                if ((c.AlignMode & 1) != 0 && e.Width > 0) c.X = (e.Width - c.Width) / 2;
                if ((c.AlignMode & 2) != 0 && e.Height > 0) c.Y = (e.Height - c.Height) / 2;
                // a list box's scroll bar without a position sits on the right edge, full height
                if (c.Kind == UiControlKind.ScrollBar && e.Kind == UiControlKind.ListBox && !c.Properties.ContainsKey("left") && !c.Properties.ContainsKey("top"))
                {
                    c.X = Math.Max(0, e.Width - c.Width);
                    c.Y = 0;
                }
            }
        }

        /// <summary>
        /// Top-level screen anchoring from tamode (hypothesis, see docs/ui-formats.md): 8/64 = keep distance to the right
        /// edge, 32/128 = keep distance to the bottom edge; 1/2 at top level = centre on screen.
        /// </summary>
        public static void ApplyScreenAnchors(UiElement e)
        {
            int m = e.AlignMode;
            e.AnchorRight = (m & (8 | 64)) != 0;
            e.AnchorBottom = (m & (32 | 128)) != 0;
            if (e.Parent == null)
            {
                if ((m & 1) != 0) e.X = (1024 - e.Width) / 2;
                if ((m & 2) != 0) e.Y = (768 - e.Height) / 2;
            }
        }

        // ------------------------------------------------------------------ INI system

        /// <summary>Builds a control.ini / interface_main.ini section as a control tree.</summary>
        public UiElement? BuildIni(string section, string? instanceName = null, IDictionary<string, string?>? overrides = null)
        {
            var template = Controls.Get(section);
            if (template == null && Draws.Get(section) == null) return null;
            return BuildIniRecursive(section, instanceName ?? section, overrides, 0);
        }

        private UiElement BuildIniRecursive(string templateName, string name, IDictionary<string, string?>? overrides, int depth)
        {
            var template = Controls.Get(templateName);
            var props = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            if (template != null)
                foreach (var kv in template.Entries)
                    if (kv.Key.IndexOf('.') < 0 && !props.ContainsKey(kv.Key)) props[kv.Key] = kv.Value;
            if (template == null && Draws.Get(templateName) != null) props["draw_default"] = templateName;
            if (overrides != null)
                foreach (var kv in overrides) props[kv.Key] = kv.Value;
            string? P(string k) => props.TryGetValue(k, out var v) ? v : null;
            bool Flag(string k) => props.ContainsKey(k);

            var e = new UiElement(name, UiControlKind.Window, templateName, UiSource.Ini)
            {
                Origin = (template?.Source ?? "draw") + " [" + templateName + "]",
            };
            foreach (var kv in props) e.Properties[kv.Key] = kv.Value ?? string.Empty;
            e.X = IntOf(P("x")) ?? IntOf(P("m_x")) ?? 0;
            e.Y = IntOf(P("y")) ?? IntOf(P("m_y")) ?? 0;
            e.Width = IntOf(P("width")) ?? 0;
            e.Height = IntOf(P("height")) ?? 0;
            e.DrawDefault = NonEmpty(P("draw_default"));
            e.DrawMouseIn = NonEmpty(P("draw_mouseIn"));
            e.DrawMouseDown = NonEmpty(P("draw_mouseDown"));
            e.DrawDisable = NonEmpty(P("draw_disable"));
            e.CaptionKey = NonEmpty(P("caption"));
            e.Caption = Text.Resolve(e.CaptionKey);
            e.Help = Text.Resolve(NonEmpty(P("help")));
            e.Font = NonEmpty(P("font"));
            e.CaptionColor = UiColor.Parse(P("color") ?? P("Force_color"), 0xFFFFFFFF);
            e.TextLeft = IntOf(P("char_left")) ?? 0;
            e.TextTop = IntOf(P("char_top")) ?? 0;
            e.MaxChars = IntOf(P("maxword")) ?? 0;
            e.Password = IntOf(P("password")) == 1;
            if (Flag("CenterX")) e.AlignMode |= 1;
            if (Flag("CenterY")) e.AlignMode |= 2;
            e.Visible = !IsFalse(P("visible") ?? "");

            if (template != null && depth < 16)
            {
                foreach (var (childName, childTemplate) in template.Children())
                {
                    var childProps = template.ChildProperties(childName);
                    // property spelling used for children differs from templates in places
                    if (childProps.TryGetValue("Caption", out var cap)) childProps["caption"] = cap;
                    string tmpl = childTemplate ?? string.Empty;
                    UiElement child;
                    if (tmpl.Length > 0 && (Controls.Get(tmpl) != null || Draws.Get(tmpl) != null))
                        child = BuildIniRecursive(tmpl, childName, childProps, depth + 1);
                    else
                    {
                        if (tmpl.Length > 0) Warnings.Add("ini child template '" + tmpl + "' not found in [" + templateName + "]");
                        child = BuildIniRecursive(childName, childName, childProps, depth + 1);
                    }
                    e.Add(child);
                }
            }
            e.Kind = InferIniKind(props, e);
            if (e.Kind == UiControlKind.Label && e.Width <= 0)
            {
                int h = Fonts.HeightOf(e.Font);
                e.Width = Math.Max(8, e.Caption.Length * (h / 2 + 1));
                e.Height = h + 2;
            }
            SizeFromContent(e, null);
            LayoutChildren(e);
            return e;
        }

        private static UiControlKind InferIniKind(Dictionary<string, string?> p, UiElement e)
        {
            bool Has(string k) => p.ContainsKey(k);
            if (Has("btn_sub") || Has("btn_track") || Has("up_default") || (Has("ScrollBar") && !Has("RectWork") && p["ScrollBar"] != null && !Has("draw_default"))) return UiControlKind.ScrollBar;
            if (Has("RectWork") || Has("ScrollBar") || Has("ShowSelectBar") || Has("LineHeight")) return UiControlKind.ListBox;
            if (Has("draw_mouseIn") || Has("draw_mouseDown")) return UiControlKind.Button;
            if (Has("maxword") || Has("password")) return UiControlKind.InputBox;
            if (e.CaptionKey != null) return UiControlKind.Label;
            if (e.Children.Count > 0) return UiControlKind.Window;
            return e.DrawDefault != null ? UiControlKind.Image : UiControlKind.Window;
        }

        // ------------------------------------------------------------------ helpers

        private static int? Int(Dictionary<string, string> a, string key) => a.TryGetValue(key, out var v) ? IntOf(v) : null;

        private static int? IntOf(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            return Ini.IniFile.TryParseInt(text!, out int v) ? v : (int?)null;
        }

        private static string? NonEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s!.Trim();

        private static bool IsFalse(string s) => s.Equals("false", StringComparison.OrdinalIgnoreCase) || s == "0";
    }
}
