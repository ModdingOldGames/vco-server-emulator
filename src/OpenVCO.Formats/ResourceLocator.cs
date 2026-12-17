using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats.Scenes;
namespace OpenVCO.Formats
{
    /// <summary>
    /// Resolves client resource paths case-insensitively (the data mixes ".GM"/".gm", "SCENE"/"scene" etc., which matters
    /// on case-sensitive file systems) relative to the install's <c>resource</c> folder.
    /// </summary>
    public sealed class ResourceLocator
    {
        private readonly Dictionary<string, Dictionary<string, string>?> _directories =
            new Dictionary<string, Dictionary<string, string>?>(StringComparer.OrdinalIgnoreCase);

        /// <param name="clientRoot">The install folder that contains <c>resource</c> (e.g. ".../Voyage Century Online/voyage"),
        /// or the resource folder itself.</param>
        public ResourceLocator(string clientRoot)
        {
            string candidate = Path.Combine(clientRoot, "resource");
            ResourceRoot = Directory.Exists(candidate) ? candidate : clientRoot;
            ClientRoot = Directory.Exists(candidate) ? clientRoot : Path.GetDirectoryName(clientRoot) ?? clientRoot;
        }

        public string ClientRoot { get; }
        public string ResourceRoot { get; }

        /// <summary>
        /// 0.70 (2009) ships a second, smaller action set for the main characters in resource/animation_new
        /// (man.an, woman.an, mainman.ani, mainwoman.ani; no .BON - the skeletons stay in animation/). Animation.dll picks
        /// it when system_set.ini [game] OldAction = 0; the shipped default is OldAction = 1 (old set). When true,
        /// <see cref="FindAnimation"/> prefers animation_new. Beta 1.21 has no animation_new, so this is a no-op there.
        /// </summary>
        public bool NewActions { get; set; }

        /// <summary>True when the install has resource/animation_new (0.70 and later).</summary>
        public bool HasNewActionSet => Find("animation_new") != null;

        /// <summary>Reads system_set.ini [game] OldAction (missing = old set) the way Animation.dll does.</summary>
        public bool ReadNewActionsSetting()
        {
            string ini = Path.Combine(ClientRoot, "system_set.ini");
            if (!File.Exists(ini)) return false;
            string? value = Ini.IniFile.Load(ini).Get("game", "OldAction");
            return value != null && value.Trim() == "0";
        }

        /// <summary>A file of resource/animation (or resource/animation_new first when <see cref="NewActions"/>).</summary>
        public string? FindAnimation(string fileName)
        {
            if (NewActions)
            {
                string? fresh = Find("animation_new/" + fileName);
                if (fresh != null) return fresh;
            }
            return Find("animation/" + fileName);
        }

        /// <summary>Absolute path of a resource-relative path (any separators, any case), or null when missing.</summary>
        public string? Find(string relativePath)
        {
            string current = ResourceRoot;
            var parts = relativePath.Replace('\\', '/').Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if (part == ".") continue;
                var listing = List(current);
                if (listing == null || !listing.TryGetValue(part, out string? actual)) return null;
                current = Path.Combine(current, actual);
            }
            return current;
        }

        public bool Exists(string relativePath) => Find(relativePath) != null;

        /// <summary>Model file under resource/MODELS.</summary>
        public string? FindModel(string modelPath) => Find(ScenePaths.Combine("MODELS", modelPath));

        /// <summary>
        /// Finds a texture (GM texture name such as "KA004t.tga") as &lt;name&gt;.tx in the given TEXTURES sub-folders,
        /// then in TEXTURES itself, then in the model's own folder.
        /// </summary>
        public string? FindTexture(string textureName, IEnumerable<string>? textureFolders = null, string? modelFolder = null)
        {
            if (string.IsNullOrEmpty(textureName)) return null;
            string file = textureName.EndsWith(".tx", StringComparison.OrdinalIgnoreCase) ? textureName : textureName + ".tx";
            if (textureFolders != null)
                foreach (string folder in textureFolders)
                {
                    string? hit = Find(ScenePaths.Combine("TEXTURES", folder, file));
                    if (hit != null) return hit;
                }
            string? root = Find(ScenePaths.Combine("TEXTURES", file));
            if (root != null) return root;
            if (modelFolder != null)
            {
                string? local = Find(ScenePaths.Combine("MODELS", modelFolder, file));
                if (local != null) return local;
            }
            return null;
        }

        /// <summary>The scene ini; a stand-in tavern or church without its own (Scenes.SceneStandIns) gets its template's.</summary>
        public string? FindScene(int sceneId) => Find("ini/scenes/" + sceneId + ".ini")
            ?? (Scenes.SceneStandIns.IsStandIn(sceneId) ? Find("ini/scenes/" + Scenes.SceneStandIns.FilesOf(sceneId) + ".ini") : null);

        /// <summary>
        /// Resolves a scene model. Most live at MODELPATH/FILENAME.GM; time-of-day variants (light, sound1, night,
        /// *_particles ...) exist only in MODELPATH/day/&lt;n&gt;/ and MODELPATH/night/&lt;n&gt;/ (n = weather/phase folder,
        /// e.g. 3 or 4). Returns the GM path and the resource-relative folder it was found in (for .col lookup).
        /// </summary>
        public (string Path, string Folder)? FindSceneModel(SceneModelEntry entry, string timeOfDay = "day")
        {
            string? direct = FindModel(entry.ModelFile);
            if (direct != null) return (direct, entry.ModelPath);
            string? variants = Find(ScenePaths.Combine("MODELS", entry.ModelPath, timeOfDay));
            if (variants == null || !Directory.Exists(variants)) return null;
            var folders = new List<string>(Directory.EnumerateDirectories(variants));
            folders.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (string folder in folders)
            {
                string folderName = Path.GetFileName(folder);
                string relative = ScenePaths.Combine(entry.ModelPath, timeOfDay, folderName);
                string? hit = FindModel(ScenePaths.Combine(relative, entry.FileName + ".GM"));
                if (hit != null) return (hit, relative);
            }
            return null;
        }

        private Dictionary<string, string>? List(string directory)
        {
            if (_directories.TryGetValue(directory, out var cached)) return cached;
            Dictionary<string, string>? map = null;
            if (Directory.Exists(directory))
            {
                map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
                {
                    string name = Path.GetFileName(entry);
                    if (!map.ContainsKey(name)) map[name] = name;
                }
            }
            _directories[directory] = map;
            return map;
        }
    }
}
