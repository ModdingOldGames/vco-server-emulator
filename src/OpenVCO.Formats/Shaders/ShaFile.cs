using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using OpenVCO.Formats.IO;

namespace OpenVCO.Formats.Shaders
{
    public enum ShaStatementKind
    {
        /// <summary><c>Name = value</c> or <c>Name[stage] = value</c>.</summary>
        State,
        /// <summary><c>Render.Draw</c>: the pass hands over to the caller to draw.</summary>
        Draw,
        /// <summary><c>Restore.States</c>: the saved states are put back.</summary>
        Restore,
        /// <summary>Any other line inside a pass (kept as written).</summary>
        Other,
    }

    /// <summary>One line of a pass.</summary>
    public sealed class ShaStatement
    {
        public ShaStatementKind Kind { get; set; }
        /// <summary>State name as written (e.g. "ColorOp", "AlphaBlendEnable", "texture").</summary>
        public string Name { get; set; } = string.Empty;
        /// <summary>Stage or sampler index of <c>Name[n]</c>, or null.</summary>
        public int? Index { get; set; }
        /// <summary>Value as written, defines substituted, quotes removed.</summary>
        public string Value { get; set; } = string.Empty;
        /// <summary>A leading <c>!</c>: the state is set without being saved for <c>Restore.States</c>.</summary>
        public bool NoRestore { get; set; }
        public int Line { get; set; }

        public override string ToString() => Kind switch
        {
            ShaStatementKind.Draw => "Render.Draw",
            ShaStatementKind.Restore => "Restore.States",
            _ => (NoRestore ? "!" : "") + Name + (Index.HasValue ? "[" + Index.Value.ToString(CultureInfo.InvariantCulture) + "]" : "") + " = " + Value,
        };
    }

    public sealed class ShaPass
    {
        public string Name { get; set; } = string.Empty;
        public List<ShaStatement> Statements { get; } = new List<ShaStatement>();

        /// <summary>The render states this pass sets before it draws (the statements before the first Render.Draw).</summary>
        public ShaRenderStates States => ShaRenderStates.From(this);
    }

    public sealed class ShaTechnique
    {
        public string Name { get; set; } = string.Empty;
        public List<ShaPass> Passes { get; } = new List<ShaPass>();
    }

    /// <summary><c>block Name(params) { technique { pass { ... } } }</c>. The engine only ever runs technique 0; the block is
    /// chosen by name (a scene model's <c>Technic=</c>, an object's TECHNIC, or a module's fixed name).</summary>
    public sealed class ShaBlock
    {
        public string Name { get; set; } = string.Empty;
        /// <summary>The text between the parentheses (usually empty).</summary>
        public string Parameters { get; set; } = string.Empty;
        public List<ShaTechnique> Techniques { get; } = new List<ShaTechnique>();
        public string File { get; set; } = string.Empty;
        public int Line { get; set; }

        /// <summary>Technique 0, pass 0 (what the engine draws with), or null for an empty block.</summary>
        public ShaPass? FirstPass => Techniques.Count > 0 && Techniques[0].Passes.Count > 0 ? Techniques[0].Passes[0] : null;

        public override string ToString() => Name + " (" + File + ")";
    }

    /// <summary>A <c>VertexShader Name { decl { } asm { } }</c> or <c>PixelShader Name { asm { } }</c> program, kept as text.</summary>
    public sealed class ShaProgram
    {
        public bool IsPixelShader { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Declaration { get; set; } = string.Empty;
        public string Assembly { get; set; } = string.Empty;
    }

    /// <summary>
    /// A .sha technique file (<c>voyage/DLL/Techniques/**</c>), parsed with the engine's technique grammar (docs/formats.md
    /// ".sha techniques", Storm behaviour): <c>//</c> and <c>;</c> start comments; <c>#include</c> / <c>#define</c> lines;
    /// <c>block</c>s of techniques of passes; pass lines are render/stage states by Direct3D name, <c>Render.Draw</c> and
    /// <c>Restore.States</c>; vertex/pixel shader programs are kept as text.
    /// </summary>
    public sealed class ShaFile
    {
        public string Path { get; set; } = string.Empty;
        public List<ShaBlock> Blocks { get; } = new List<ShaBlock>();
        public List<ShaProgram> Programs { get; } = new List<ShaProgram>();
        public List<string> Includes { get; } = new List<string>();
        public Dictionary<string, string> Defines { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
        public List<string> Warnings { get; } = new List<string>();

        public static ShaFile Load(string path)
        {
            var file = Parse(Latin1.GetString(System.IO.File.ReadAllBytes(path)));
            file.Path = path;
            foreach (var block in file.Blocks) block.File = System.IO.Path.GetFileName(path);
            return file;
        }

        private enum TokenKind { Word, Open, Close, Raw }

        private readonly struct Token
        {
            public Token(TokenKind kind, string text, int line) { Kind = kind; Text = text; Line = line; }
            public TokenKind Kind { get; }
            public string Text { get; }
            public int Line { get; }
            public override string ToString() => Kind + " " + Text;
        }

        public static ShaFile Parse(string text)
        {
            var file = new ShaFile();
            var tokens = Tokenize(text, file);
            int at = 0;
            while (at < tokens.Count)
            {
                var t = tokens[at];
                if (t.Kind != TokenKind.Word) { at++; continue; }
                string head = FirstWord(t.Text);
                if (head.Equals("block", StringComparison.OrdinalIgnoreCase))
                {
                    var block = new ShaBlock { Line = t.Line };
                    string rest = t.Text.Substring(5).Trim();
                    int paren = rest.IndexOf('(');
                    if (paren >= 0)
                    {
                        block.Name = rest.Substring(0, paren).Trim();
                        int close = rest.IndexOf(')', paren);
                        block.Parameters = close > paren ? rest.Substring(paren + 1, close - paren - 1).Trim() : rest.Substring(paren + 1).Trim();
                    }
                    else block.Name = rest;
                    at++;
                    ParseBlockBody(tokens, ref at, block, file);
                    file.Blocks.Add(block);
                }
                else if (head.Equals("VertexShader", StringComparison.OrdinalIgnoreCase) || head.Equals("PixelShader", StringComparison.OrdinalIgnoreCase))
                {
                    var program = new ShaProgram { IsPixelShader = head.Equals("PixelShader", StringComparison.OrdinalIgnoreCase), Name = t.Text.Substring(head.Length).Trim() };
                    at++;
                    ParseProgram(tokens, ref at, program);
                    file.Programs.Add(program);
                }
                else
                {
                    file.Warnings.Add($"line {t.Line}: unexpected '{t.Text}' at top level");
                    at++;
                }
            }
            return file;
        }

        private static string FirstWord(string s)
        {
            int i = 0;
            while (i < s.Length && !char.IsWhiteSpace(s[i]) && s[i] != '(' && s[i] != '=' && s[i] != '[') i++;
            return s.Substring(0, i);
        }

        private static void Expect(List<Token> tokens, ref int at, TokenKind kind)
        {
            if (at < tokens.Count && tokens[at].Kind == kind) at++;
            else throw new FormatException($"line {(at < tokens.Count ? tokens[at].Line : -1)}: expected {(kind == TokenKind.Open ? "{" : "}")}");
        }

        private static void ParseBlockBody(List<Token> tokens, ref int at, ShaBlock block, ShaFile file)
        {
            Expect(tokens, ref at, TokenKind.Open);
            while (at < tokens.Count && tokens[at].Kind != TokenKind.Close)
            {
                var t = tokens[at];
                if (t.Kind == TokenKind.Word && FirstWord(t.Text).Equals("technique", StringComparison.OrdinalIgnoreCase))
                {
                    var technique = new ShaTechnique { Name = t.Text.Substring(9).Trim() };
                    at++;
                    Expect(tokens, ref at, TokenKind.Open);
                    while (at < tokens.Count && tokens[at].Kind != TokenKind.Close)
                    {
                        var p = tokens[at];
                        if (p.Kind == TokenKind.Word && FirstWord(p.Text).Equals("pass", StringComparison.OrdinalIgnoreCase))
                        {
                            var pass = new ShaPass { Name = p.Text.Substring(4).Trim() };
                            at++;
                            Expect(tokens, ref at, TokenKind.Open);
                            while (at < tokens.Count && tokens[at].Kind != TokenKind.Close)
                            {
                                var s = tokens[at++];
                                if (s.Kind == TokenKind.Word) pass.Statements.Add(ParseStatement(s.Text, s.Line, file.Defines));
                                else if (s.Kind == TokenKind.Open) SkipGroup(tokens, ref at);
                            }
                            Expect(tokens, ref at, TokenKind.Close);
                            technique.Passes.Add(pass);
                        }
                        else
                        {
                            file.Warnings.Add($"line {p.Line}: '{p.Text}' outside a pass");
                            at++;
                        }
                    }
                    Expect(tokens, ref at, TokenKind.Close);
                    block.Techniques.Add(technique);
                }
                else
                {
                    file.Warnings.Add($"line {t.Line}: '{t.Text}' outside a technique");
                    at++;
                    if (t.Kind == TokenKind.Open) SkipGroup(tokens, ref at);
                }
            }
            Expect(tokens, ref at, TokenKind.Close);
        }

        private static void SkipGroup(List<Token> tokens, ref int at)
        {
            int depth = 1;
            while (at < tokens.Count && depth > 0)
            {
                if (tokens[at].Kind == TokenKind.Open) depth++;
                else if (tokens[at].Kind == TokenKind.Close) depth--;
                at++;
            }
        }

        private static void ParseProgram(List<Token> tokens, ref int at, ShaProgram program)
        {
            Expect(tokens, ref at, TokenKind.Open);
            string? pending = null;
            while (at < tokens.Count && tokens[at].Kind != TokenKind.Close)
            {
                var t = tokens[at++];
                if (t.Kind == TokenKind.Word) pending = t.Text.Trim();
                else if (t.Kind == TokenKind.Raw)
                {
                    if (string.Equals(pending, "decl", StringComparison.OrdinalIgnoreCase)) program.Declaration = t.Text;
                    else program.Assembly = t.Text;
                    pending = null;
                }
                else if (t.Kind == TokenKind.Open) SkipGroup(tokens, ref at);
            }
            Expect(tokens, ref at, TokenKind.Close);
        }

        private static ShaStatement ParseStatement(string text, int line, Dictionary<string, string> defines)
        {
            string s = text.Trim();
            if (s.Equals("Render.Draw", StringComparison.OrdinalIgnoreCase)) return new ShaStatement { Kind = ShaStatementKind.Draw, Name = s, Line = line };
            if (s.Equals("Restore.States", StringComparison.OrdinalIgnoreCase)) return new ShaStatement { Kind = ShaStatementKind.Restore, Name = s, Line = line };
            var statement = new ShaStatement { Line = line };
            if (s.StartsWith("!", StringComparison.Ordinal))
            {
                statement.NoRestore = true;
                s = s.Substring(1).TrimStart();
            }
            int eq = s.IndexOf('=');
            if (eq < 0)
            {
                statement.Kind = ShaStatementKind.Other;
                statement.Name = s;
                return statement;
            }
            statement.Kind = ShaStatementKind.State;
            string name = s.Substring(0, eq).Trim();
            string value = s.Substring(eq + 1).Trim();
            int bracket = name.IndexOf('[');
            if (bracket >= 0)
            {
                int close = name.IndexOf(']', bracket);
                string index = close > bracket ? name.Substring(bracket + 1, close - bracket - 1).Trim() : name.Substring(bracket + 1).Trim();
                if (defines.TryGetValue(index, out string? defined)) index = defined;
                if (int.TryParse(index, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) statement.Index = n;
                name = name.Substring(0, bracket).Trim();
            }
            if (defines.TryGetValue(value, out string? substituted)) value = substituted;
            if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"') value = value.Substring(1, value.Length - 2);
            statement.Name = name;
            statement.Value = value;
            return statement;
        }

        private static List<Token> Tokenize(string text, ShaFile file)
        {
            var tokens = new List<Token>();
            var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string clean = StripComment(lines[i]).Trim();
                if (clean.Length == 0) continue;
                if (clean.StartsWith("#", StringComparison.Ordinal))
                {
                    Directive(clean, file);
                    continue;
                }
                // asm / decl bodies are kept raw (their ';' comments, #defines and registers are not technique syntax)
                string word = FirstWord(clean);
                if ((word.Equals("asm", StringComparison.OrdinalIgnoreCase) || word.Equals("decl", StringComparison.OrdinalIgnoreCase))
                    && clean.Substring(word.Length).Trim().TrimStart('{').Trim().Length == 0)
                {
                    tokens.Add(new Token(TokenKind.Word, word, i + 1));
                    var raw = new StringBuilder();
                    int depth = 0;
                    bool started = false;
                    int j = i;
                    string rest = clean.Substring(word.Length);
                    for (; j < lines.Length; j++)
                    {
                        string body = j == i ? rest : lines[j];
                        string braces = StripLineComment(body);
                        foreach (char ch in braces)
                        {
                            if (ch == '{') { depth++; started = true; }
                            else if (ch == '}') depth--;
                        }
                        if (j > i || started) raw.Append(body).Append('\n');
                        if (started && depth <= 0) break;
                    }
                    string content = raw.ToString();
                    int open = content.IndexOf('{'), last = content.LastIndexOf('}');
                    content = open >= 0 && last > open ? content.Substring(open + 1, last - open - 1) : content;
                    tokens.Add(new Token(TokenKind.Raw, content.Trim('\n'), i + 1));
                    i = j;
                    continue;
                }
                int start = 0;
                for (int k = 0; k < clean.Length; k++)
                {
                    char ch = clean[k];
                    if (ch == '{' || ch == '}')
                    {
                        string before = clean.Substring(start, k - start).Trim();
                        if (before.Length > 0) tokens.Add(new Token(TokenKind.Word, before, i + 1));
                        tokens.Add(new Token(ch == '{' ? TokenKind.Open : TokenKind.Close, ch.ToString(), i + 1));
                        start = k + 1;
                    }
                }
                string tail = clean.Substring(start).Trim();
                if (tail.Length > 0) tokens.Add(new Token(TokenKind.Word, tail, i + 1));
            }
            return tokens;
        }

        private static void Directive(string line, ShaFile file)
        {
            string body = line.Substring(1).Trim();
            string word = FirstWord(body);
            string rest = body.Substring(word.Length).Trim();
            if (word.Equals("include", StringComparison.OrdinalIgnoreCase)) file.Includes.Add(rest.Trim('"', '<', '>'));
            else if (word.Equals("define", StringComparison.OrdinalIgnoreCase))
            {
                string name = FirstWord(rest);
                if (name.Length > 0) file.Defines[name] = rest.Substring(name.Length).Trim();
            }
        }

        private static string StripLineComment(string line)
        {
            int slash = line.IndexOf("//", StringComparison.Ordinal);
            return slash >= 0 ? line.Substring(0, slash) : line;
        }

        private static string StripComment(string line)
        {
            line = StripLineComment(line);
            int semicolon = line.IndexOf(';');
            return semicolon >= 0 ? line.Substring(0, semicolon) : line;
        }
    }

    /// <summary>
    /// The render and stage states one pass sets (in order, the last assignment of a state winning), with typed accessors
    /// for what a material needs: blending, alpha test, depth, cull, fog, lighting, texture factor and the texture-stage ops.
    /// Names and values are compared case-insensitively; values are kept lower case.
    /// </summary>
    public sealed class ShaRenderStates
    {
        private readonly Dictionary<string, string> _states = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly SortedDictionary<int, Dictionary<string, string>> _stages = new SortedDictionary<int, Dictionary<string, string>>();

        public IReadOnlyDictionary<string, string> States => _states;
        /// <summary>Stage index -&gt; stage/sampler states (ColorOp, ColorArg1, AlphaOp, AddressU, texture, ...).</summary>
        public IReadOnlyDictionary<int, Dictionary<string, string>> Stages => _stages;
        /// <summary>The pass has a Render.Draw.</summary>
        public bool Draws { get; private set; }
        /// <summary>The pass ends with Restore.States.</summary>
        public bool Restores { get; private set; }

        public static ShaRenderStates From(ShaPass pass)
        {
            var result = new ShaRenderStates();
            foreach (var s in pass.Statements)
            {
                if (s.Kind == ShaStatementKind.Draw) { result.Draws = true; continue; }
                if (s.Kind == ShaStatementKind.Restore) { result.Restores = true; continue; }
                if (s.Kind != ShaStatementKind.State || result.Draws) continue;
                string value = s.Value.Trim().ToLowerInvariant();
                if (s.Index.HasValue)
                {
                    if (!result._stages.TryGetValue(s.Index.Value, out var stage))
                        result._stages[s.Index.Value] = stage = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    stage[s.Name] = value;
                }
                else result._states[s.Name] = value;
            }
            return result;
        }

        public string? Get(string state) => _states.TryGetValue(state, out string? v) ? v : null;
        public string? Stage(int stage, string state) => _stages.TryGetValue(stage, out var s) && s.TryGetValue(state, out string? v) ? v : null;

        public bool? Bool(string state)
        {
            string? v = Get(state);
            if (v == null) return null;
            if (v == "true" || v == "1") return true;
            if (v == "false" || v == "0") return false;
            return null;
        }

        public uint? UInt(string state)
        {
            string? v = Get(state);
            if (v == null) return null;
            if (v.StartsWith("0x", StringComparison.Ordinal) && uint.TryParse(v.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint hex)) return hex;
            return uint.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint n) ? n : (uint?)null;
        }

        public bool? AlphaBlendEnable => Bool("AlphaBlendEnable");
        public bool? AlphaTestEnable => Bool("AlphaTestEnable");
        public string? SrcBlend => Get("SrcBlend");
        public string? DestBlend => Get("DestBlend");
        public string? AlphaFunc => Get("AlphaFunc");
        public int? AlphaRef => (int?)UInt("AlphaRef");
        public string? CullMode => Get("CullMode");
        public bool? ZEnable => Bool("ZEnable");
        public bool? ZWriteEnable => Bool("ZWriteEnable");
        public bool? FogEnable => Bool("FogEnable");
        public bool? Lighting => Bool("Lighting");
        public uint? TextureFactor => UInt("TextureFactor");
        public string? VertexShader => Get("VertexShader");
        public string? PixelShader => Get("PixelShader");
        public string? ColorOp(int stage) => Stage(stage, "ColorOp");
        public string? AlphaOp(int stage) => Stage(stage, "AlphaOp");
        public string? ColorArg1(int stage) => Stage(stage, "ColorArg1");
        public string? ColorArg2(int stage) => Stage(stage, "ColorArg2");
        public string? AlphaArg1(int stage) => Stage(stage, "AlphaArg1");
        public string? AlphaArg2(int stage) => Stage(stage, "AlphaArg2");
    }

    /// <summary>Every .sha under a techniques folder, blocks found by name (case-insensitive; the first file in path
    /// order wins when two files define the same block).</summary>
    public sealed class ShaLibrary
    {
        private readonly Dictionary<string, ShaBlock> _blocks = new Dictionary<string, ShaBlock>(StringComparer.OrdinalIgnoreCase);

        public List<ShaFile> Files { get; } = new List<ShaFile>();
        public IReadOnlyDictionary<string, ShaBlock> Blocks => _blocks;
        /// <summary>Block names defined by more than one file.</summary>
        public List<string> Duplicates { get; } = new List<string>();

        public ShaBlock? Find(string name) => _blocks.TryGetValue(name.Trim(), out var b) ? b : null;

        /// <summary>Loads <c>voyage/DLL/Techniques</c> (pass that folder, or the install root).</summary>
        public static ShaLibrary Load(string folder)
        {
            string techniques = Directory.Exists(System.IO.Path.Combine(folder, "DLL", "Techniques")) ? System.IO.Path.Combine(folder, "DLL", "Techniques") : folder;
            var library = new ShaLibrary();
            var paths = new List<string>(Directory.EnumerateFiles(techniques, "*.sha", SearchOption.AllDirectories));
            paths.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths)
            {
                var file = ShaFile.Load(path);
                library.Files.Add(file);
                foreach (var block in file.Blocks)
                {
                    if (library._blocks.ContainsKey(block.Name)) library.Duplicates.Add(block.Name);
                    else library._blocks[block.Name] = block;
                }
            }
            return library;
        }
    }
}
