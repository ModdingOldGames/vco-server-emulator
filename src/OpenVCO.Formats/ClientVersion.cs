using System.IO;

namespace OpenVCO.Formats
{
    /// <summary>
    /// The original client builds OpenVCO supports. 0.70 (Sept 2009, the last full client) is the primary target;
    /// beta 1.21 (2007) is kept working. The install itself carries no version string, so the build is recognised by
    /// files only 0.70 ships (resource/animation_new, DLL/VoyCli.dll, DLL/ADClient.dll, DLL/UIEdit.dll).
    /// </summary>
    public static class ClientVersion
    {
        public const string V070 = "0.70";
        public const string V121 = "1.21";

        /// <summary>The version used when nothing is configured and no install can be inspected.</summary>
        public const string Default = V070;

        /// <summary>"0.70" or "1.21" for an install folder (the one holding resource/, or resource/ itself); null when it is no client install.</summary>
        public static string? Detect(string? clientRoot)
        {
            if (string.IsNullOrEmpty(clientRoot)) return null;
            string root = clientRoot!;
            if (!Directory.Exists(Path.Combine(root, "resource")))
            {
                if (!Directory.Exists(Path.Combine(root, "ini")) && !Directory.Exists(Path.Combine(root, "MODELS"))) return null;
                root = Path.GetDirectoryName(Path.GetFullPath(root).TrimEnd('/', '\\')) ?? root;
            }
            if (Directory.Exists(Path.Combine(root, "resource", "animation_new"))
                || File.Exists(Path.Combine(root, "DLL", "VoyCli.dll"))
                || File.Exists(Path.Combine(root, "DLL", "UIEdit.dll")))
                return V070;
            return V121;
        }

        /// <summary>Normalises a configured value ("0.70", "070", "0.7", "1.21", "121", "beta"); null/empty/"auto" = null.</summary>
        public static string? Parse(string? value)
        {
            string v = (value ?? "").Trim().ToLowerInvariant();
            switch (v)
            {
                case "0.70": case "070": case "0.7": case "70": case "2009": return V070;
                case "1.21": case "121": case "beta": case "2007": return V121;
                default: return null;
            }
        }

        /// <summary>Folder name under data/game for ContentGen output of a version: generated (0.70) or generated-121.</summary>
        public static string GeneratedFolderName(string? version) => version == V121 ? "generated-121" : "generated";
    }
}
