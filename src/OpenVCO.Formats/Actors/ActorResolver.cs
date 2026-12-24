using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using OpenVCO.Formats.Ini;
using OpenVCO.Formats.Scenes;

namespace OpenVCO.Formats.Actors
{
    /// <summary>How a resolved model part is drawn.</summary>
    public enum ActorPartKind
    {
        /// <summary>MODELTYPE 7: a skinned GM deformed by the actor's skeleton (bone indices refer to the skeleton).</summary>
        Skinned,
        /// <summary>MODELTYPE 8: a rigid GM that follows one bone, attached at a label named by POINT.</summary>
        Rigid,
    }

    /// <summary>One GM of an assembled actor.</summary>
    public sealed class ActorPart
    {
        public string Section { get; set; } = string.Empty;
        /// <summary>The ini file the part came from (resource-relative).</summary>
        public string Source { get; set; } = string.Empty;
        /// <summary>Absolute GM path.</summary>
        public string ModelPath { get; set; } = string.Empty;
        /// <summary>MODELS-relative folder of the GM (texture fallback).</summary>
        public string ModelFolder { get; set; } = string.Empty;
        /// <summary>TEXTURES-relative folders, in search order, with %d already substituted.</summary>
        public List<string> TextureFolders { get; } = new List<string>();
        public ActorPartKind Kind { get; set; }
        /// <summary>POINT: label name for rigid parts (a "RigidBone" label of another part, or a socket like s_cap / s_weapon).</summary>
        public string? Point { get; set; }
        /// <summary>MODVISIBLE = 0: the part only carries the skeleton/labels and is not drawn.</summary>
        public bool Visible { get; set; } = true;
        /// <summary>TECHNIC (render technique number).</summary>
        public int Technique { get; set; }

        public override string ToString() => $"{Section}: {ModelPath} ({Kind}{(Visible ? "" : ", hidden")}{(Point != null ? " @" + Point : "")})";
    }

    /// <summary>The result of resolving an object id: skeleton files plus the GMs to draw.</summary>
    public sealed class ActorRecipe
    {
        public int ObjectId { get; set; }
        /// <summary>Absolute .ani path (clip list), or null for unanimated objects.</summary>
        public string? AniPath { get; set; }
        /// <summary>Absolute .an path named by the .ani's "animation =" line.</summary>
        public string? AnPath { get; set; }
        /// <summary>Absolute .BON path, or null (then the .an must carry start positions).</summary>
        public string? BonPath { get; set; }
        public float Radius { get; set; }
        public float Height { get; set; }
        public bool IsShip { get; set; }
        public List<ActorPart> Parts { get; } = new List<ActorPart>();
        /// <summary>Why parts or includes were skipped (missing files, missing property values).</summary>
        public List<string> Notes { get; } = new List<string>();

        public bool HasSkeleton => AnPath != null;
    }

    /// <summary>
    /// Resolves a server model id (the entity "Model" property) to the GM parts, textures and skeleton the original client
    /// assembles from resource/ini/objects. See docs/models.md in the server repository.
    /// <para>Rules: the object ini's global section and every section with MODEL= is a part. MDADJUST / TPnADJUST name an
    /// entity property whose value replaces %d in MODEL / TEXn. Sections with INCLUDE= pull in another object ini whose path
    /// is formatted with the values of the comma-separated INCLUDEADJ properties (Face, BodyType, Hat, LeftHand ...); the
    /// include's POINT is inherited by included rigid parts that have none. The first part with ANIMATION (not GLOBAL) and
    /// BONE defines the skeleton; ANIMATION=GLOBAL parts share it.</para>
    /// </summary>
    public sealed class ActorResolver
    {
        private readonly ResourceLocator _locator;
        private readonly Dictionary<string, IniFile?> _inis = new Dictionary<string, IniFile?>(StringComparer.OrdinalIgnoreCase);

        public ActorResolver(ResourceLocator locator) => _locator = locator ?? throw new ArgumentNullException(nameof(locator));

        /// <summary>Includes of these kinds are status effects / stall signs, not body geometry, and are skipped.</summary>
        public bool SkipEffects { get; set; } = true;

        public string? FindObjectIni(int objectId) => _locator.Find("ini/objects/" + objectId.ToString(CultureInfo.InvariantCulture) + ".ini");

        /// <summary>Resolves an object id. Returns null when neither ini/objects/&lt;id&gt;.ini nor a plain object's GM exists.</summary>
        /// <param name="objectId">The entity model id (ini/objects/&lt;id&gt;.ini).</param>
        /// <param name="property">Entity property lookup by name (null = not set).</param>
        public ActorRecipe? Resolve(int objectId, Func<string, int?> property)
        {
            string relative = "ini/objects/" + objectId.ToString(CultureInfo.InvariantCulture) + ".ini";
            var ini = LoadIni(relative);
            if (ini == null || objectId == IsatisRoot) return PlainObject(objectId);
            var recipe = new ActorRecipe
            {
                ObjectId = objectId,
                Radius = ini.Global.GetFloat("RADIUS", 0),
                Height = ini.Global.GetFloat("HEIGHT", 0),
                IsShip = ini.Global.GetInt("SHIP", 0) != 0,
            };
            Visit(recipe, ini, relative, null, property ?? (_ => null), 0);
            return recipe;
        }

        /// <summary>The plant Isatis Root: its GM is the plant (texture banlan), but 4000816.ini is a carrier for another object
        /// (hidden box 4999999 and 4001803) and draws nothing of it.</summary>
        private const int IsatisRoot = 4000816;

        /// <summary>
        /// A plain object (4000001-4009999) whose GM the client ships without a recipe: the 0.70 scenes draw it straight from the
        /// GM, and 17 of the 24 plant models of the fields (Jute 4000616, Catnip 4000814 ...) are such objects. It is drawn as the
        /// plants with a recipe are (4000548.ini: one rigid part, MODELTYPE 8, TEX1 object\, TECHNIC 5). Null when no GM exists.
        /// </summary>
        private ActorRecipe? PlainObject(int objectId)
        {
            if (objectId <= 4000000 || objectId >= 4010000) return null;
            string? gm = FindGm("object\\" + objectId.ToString(CultureInfo.InvariantCulture));
            if (gm == null) return null;
            var recipe = new ActorRecipe { ObjectId = objectId };
            var part = new ActorPart { Source = "MODELS/object", ModelPath = gm, ModelFolder = "object", Kind = ActorPartKind.Rigid, Technique = 5 };
            part.TextureFolders.Add("object\\");
            recipe.Parts.Add(part);
            return recipe;
        }

        /// <summary>Convenience overload taking a name/value dictionary.</summary>
        public ActorRecipe? Resolve(int objectId, IReadOnlyDictionary<string, int> properties)
            => Resolve(objectId, name => properties != null && properties.TryGetValue(name, out int v) ? v : (int?)null);

        private void Visit(ActorRecipe recipe, IniFile ini, string source, string? inheritedPoint, Func<string, int?> property, int depth)
        {
            if (depth > 6) { recipe.Notes.Add(source + ": include depth limit"); return; }
            foreach (var section in ini.Sections)
            {
                string? include = Clean(section.Get("INCLUDE"));
                if (include != null)
                {
                    VisitInclude(recipe, section, include, source, inheritedPoint, property, depth);
                    continue;
                }
                string? model = Clean(section.Get("MODEL"));
                if (model == null) continue;
                AddPart(recipe, section, model, source, inheritedPoint, property);
            }
        }

        private void VisitInclude(ActorRecipe recipe, IniSection section, string include, string source, string? inheritedPoint, Func<string, int?> property, int depth)
        {
            if (SkipEffects && (include.IndexOf("\\effect\\", StringComparison.OrdinalIgnoreCase) >= 0 || include.IndexOf("/effect/", StringComparison.OrdinalIgnoreCase) >= 0)) return;
            var names = (Clean(section.Get("INCLUDEADJ")) ?? string.Empty).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            int holes = CountHoles(include);
            if (holes > 0 && names.Length < holes) { recipe.Notes.Add($"{source} [{section.Name}]: INCLUDE needs {holes} values"); return; }
            var values = new int[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int? value = property(names[i].Trim());
                if (value == null) return; // property not set on this entity: the slot is empty
                values[i] = value.Value;
            }
            // The last value is the item/part id; 0 means "nothing worn".
            if (values.Length > 0 && values[values.Length - 1] == 0) return;
            string path = Format(include, values);
            if (path.StartsWith("resource", StringComparison.OrdinalIgnoreCase)) path = path.Substring("resource".Length).TrimStart('\\', '/');
            var child = LoadIni(path);
            if (child == null) { recipe.Notes.Add($"{source} [{section.Name}]: missing {path}"); return; }
            string? point = Clean(section.Get("POINT")) ?? inheritedPoint;
            Visit(recipe, child, path, point, property, depth + 1);
        }

        private void AddPart(ActorRecipe recipe, IniSection section, string model, string source, string? inheritedPoint, Func<string, int?> property)
        {
            int type = section.GetInt("MODELTYPE", 7);
            if (type != 7 && type != 8) return; // 9 = placeholder ("nothing")
            if (!TryFormat(model, Clean(section.Get("MDADJUST")), property, out string modelPath)) { recipe.Notes.Add($"{source} [{section.Name}]: no value for {section.Get("MDADJUST")}"); return; }
            // A zero id in the file-name position ("object\\%d" with Hat = 0) selects object\\0.gm, a 0.4 m placeholder plane: nothing worn.
            if (ParentFolder(modelPath).Length < modelPath.Length && modelPath.Substring(modelPath.Replace('/', '\\').LastIndexOf('\\') + 1) == "0") return;
            string? gm = FindGm(modelPath);
            if (gm == null) { recipe.Notes.Add($"{source} [{section.Name}]: missing model {modelPath}"); return; }

            string? animation = Clean(section.Get("ANIMATION"));
            string? bone = Clean(section.Get("BONE"));
            if (recipe.AnPath == null && animation != null && !animation.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase))
                ResolveSkeleton(recipe, animation, bone, source);

            var part = new ActorPart
            {
                Section = section.Name,
                Source = source,
                ModelPath = gm,
                ModelFolder = ParentFolder(modelPath),
                Kind = type == 8 ? ActorPartKind.Rigid : ActorPartKind.Skinned,
                Point = Clean(section.Get("POINT")) ?? inheritedPoint,
                Visible = section.GetInt("MODVISIBLE", 1) != 0,
                Technique = section.GetInt("TECHNIC", 0),
            };
            for (int i = 1; i <= 3; i++)
            {
                string? folder = Clean(section.Get("TEX" + i));
                if (folder == null) continue;
                string? adjust = Clean(section.Get("TP" + i + "ADJUST"));
                if (!TryFormat(folder, adjust, property, out string resolved)) resolved = Format(folder, new[] { 0 });
                part.TextureFolders.Add(resolved);
            }
            recipe.Parts.Add(part);
        }

        private void ResolveSkeleton(ActorRecipe recipe, string animation, string? bone, string source)
        {
            string? ani = _locator.FindAnimation(animation + ".ani");
            string? an = null;
            if (ani != null)
            {
                string? anName = Clean(LoadIniAbsolute(ani)?.Global.Get("animation"));
                if (anName != null) an = ani.Replace('\\', '/').IndexOf("/animation_new/", StringComparison.OrdinalIgnoreCase) >= 0
                        ? _locator.Find("animation_new/" + anName) ?? _locator.Find("animation/" + anName)
                        : _locator.Find("animation/" + anName);
            }
            if (an == null) an = _locator.FindAnimation(animation + ".an");
            if (an == null) { recipe.Notes.Add($"{source}: animation {animation} not found"); return; }
            recipe.AniPath = ani;
            recipe.AnPath = an;
            recipe.BonPath = bone != null ? _locator.Find("animation/" + bone + ".BON") : null;
        }

        private string? FindGm(string modelPath)
        {
            string rel = modelPath.Replace('\\', '/');
            foreach (string candidate in new[] { "MODELS/" + rel + ".GM", "MODELS/" + rel })
            {
                string? path = _locator.Find(candidate);
                if (path != null && File.Exists(path)) return path;
            }
            return null;
        }

        private IniFile? LoadIni(string relative)
        {
            string key = relative.Replace('\\', '/');
            if (_inis.TryGetValue(key, out var cached)) return cached;
            string? path = _locator.Find(key);
            IniFile? ini = null;
            if (path != null && File.Exists(path))
            {
                try { ini = IniFile.Load(path); }
                catch (Exception) { ini = null; }
            }
            _inis[key] = ini;
            return ini;
        }

        private IniFile? LoadIniAbsolute(string path)
        {
            if (_inis.TryGetValue(path, out var cached)) return cached;
            IniFile? ini = null;
            try { ini = IniFile.Load(path); } catch (Exception) { }
            _inis[path] = ini;
            return ini;
        }

        private static bool TryFormat(string template, string? adjust, Func<string, int?> property, out string result)
        {
            if (CountHoles(template) == 0) { result = template; return true; }
            var names = (adjust ?? string.Empty).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            var values = new int[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int? v = property(names[i].Trim());
                if (v == null) { result = template; return false; }
                values[i] = v.Value;
            }
            if (values.Length < CountHoles(template)) { result = template; return false; }
            result = Format(template, values);
            return true;
        }

        private static int CountHoles(string s)
        {
            int n = 0;
            for (int i = s.IndexOf("%d", StringComparison.Ordinal); i >= 0; i = s.IndexOf("%d", i + 2, StringComparison.Ordinal)) n++;
            return n;
        }

        /// <summary>printf-style %d substitution, values in order (missing values become 0).</summary>
        public static string Format(string template, int[] values)
        {
            var sb = new System.Text.StringBuilder();
            int v = 0;
            for (int i = 0; i < template.Length; i++)
            {
                if (template[i] == '%' && i + 1 < template.Length && template[i + 1] == 'd')
                {
                    sb.Append((v < values.Length ? values[v] : 0).ToString(CultureInfo.InvariantCulture));
                    v++;
                    i++;
                }
                else sb.Append(template[i]);
            }
            return sb.ToString();
        }

        private static string ParentFolder(string modelPath)
        {
            string p = modelPath.Replace('/', '\\');
            int cut = p.LastIndexOf('\\');
            return cut > 0 ? p.Substring(0, cut) : string.Empty;
        }

        private static string? Clean(string? value)
        {
            if (value == null) return null;
            string v = value.Trim();
            return v.Length == 0 ? null : v;
        }
    }
}
