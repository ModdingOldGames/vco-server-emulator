using System;
using System.Collections.Generic;

namespace OpenVCO.Formats.Ui
{
    /// <summary>Engine-neutral control kinds shared by both of the client's UI systems.</summary>
    public enum UiControlKind
    {
        Window,
        Button,
        RadioButton,
        CheckButton,
        Label,
        Image,
        InputBox,
        Edit,
        ComboBox,
        ScrollBar,
        ListBox,
        Grid,
        ProgressBar,
        ToolBar,
        ModelView,
        Map,
        Custom,
    }

    /// <summary>Which definition system an element came from.</summary>
    public enum UiSource
    {
        /// <summary>resource/UI/**/*.xml (C3D* controls, loaded by UILogic_Main.dll via dlgload.xml).</summary>
        Xml,
        /// <summary>resource/ini/window/control.ini (+ interface_main.ini) templates, instantiated by code in Login.dll / wn_3dwnd.dll.</summary>
        Ini,
        /// <summary>A screen composed by OpenVCO from several windows (see UiScreens).</summary>
        Screen,
    }

    /// <summary>
    /// One resolved control: template inheritance applied, position relative to its parent, size known.
    /// This is the shape consumed by ui2png and the Unity UI builder.
    /// </summary>
    public sealed class UiElement
    {
        private readonly List<UiElement> _children = new List<UiElement>();
        private readonly Dictionary<string, string> _properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public UiElement(string name, UiControlKind kind, string className, UiSource source)
        {
            Name = name;
            Kind = kind;
            ClassName = className;
            Source = source;
        }

        /// <summary>Control name (unique within its window in practice; used for event binding). May be empty.</summary>
        public string Name { get; set; }
        public UiControlKind Kind { get; set; }
        /// <summary>XML element (C3DButton ...) or INI template section name.</summary>
        public string ClassName { get; }
        public UiSource Source { get; }
        /// <summary>"file:line" or "control.ini [section]" for diagnostics.</summary>
        public string Origin { get; set; } = string.Empty;

        /// <summary>Position in pixels relative to the parent's top-left (1024x768 reference space for top-level windows).</summary>
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        /// <summary>Raw tamode: bit 0 centre horizontally in parent, bit 1 centre vertically; higher bits screen-anchor hints (see docs/ui-formats.md).</summary>
        public int AlignMode { get; set; }
        public bool AnchorRight { get; set; }
        public bool AnchorBottom { get; set; }

        /// <summary>Draw primitive names per state (see <see cref="UiDrawTable"/>). Null = nothing painted.</summary>
        public string? DrawDefault { get; set; }
        public string? DrawMouseIn { get; set; }
        public string? DrawMouseDown { get; set; }
        public string? DrawDisable { get; set; }

        /// <summary>Caption as written (text id or literal) and resolved display text.</summary>
        public string? CaptionKey { get; set; }
        public string Caption { get; set; } = string.Empty;
        /// <summary>Tooltip text id / resolved text ("help").</summary>
        public string Help { get; set; } = string.Empty;
        /// <summary>Font section in fonts.ini (ST12, ST16, DIALOG ...).</summary>
        public string? Font { get; set; }
        public uint CaptionColor { get; set; } = 0xFFFFFFFF;
        public bool Visible { get; set; } = true;
        /// <summary>Comma list of logic handlers (XML "logic"), e.g. "dlgRole,dlgRoleDatum,LogicTAB".</summary>
        public string? Logic { get; set; }
        /// <summary>Text inset for input boxes / labels (char_left, char_top).</summary>
        public int TextLeft { get; set; }
        public int TextTop { get; set; }
        public bool Password { get; set; }
        public int MaxChars { get; set; }

        public UiElement? Parent { get; private set; }
        public IReadOnlyList<UiElement> Children => _children;
        /// <summary>All attributes after template merge (XML) / all keys (INI), for anything not modelled above.</summary>
        public IDictionary<string, string> Properties => _properties;

        public string? Get(string key) => _properties.TryGetValue(key, out var v) ? v : null;

        public void Add(UiElement child)
        {
            child.Parent = this;
            _children.Add(child);
        }

        public bool IsInteractive => Kind == UiControlKind.Button || Kind == UiControlKind.RadioButton || Kind == UiControlKind.CheckButton;

        /// <summary>Absolute position (sum of parents).</summary>
        public (int X, int Y) AbsolutePosition
        {
            get
            {
                int x = X, y = Y;
                for (var p = Parent; p != null; p = p.Parent) { x += p.X; y += p.Y; }
                return (x, y);
            }
        }

        public IEnumerable<UiElement> Descendants()
        {
            foreach (var c in _children)
            {
                yield return c;
                foreach (var d in c.Descendants()) yield return d;
            }
        }

        public UiElement? Find(string name)
        {
            foreach (var d in Descendants())
                if (string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)) return d;
            return null;
        }

        public override string ToString() => $"{Kind} '{Name}' ({ClassName}) @{X},{Y} {Width}x{Height}";
    }
}
