using System;
using System.Collections.Generic;
using System.IO;
using OpenVCO.Formats.Ini;

namespace OpenVCO.Formats.Scenes
{
    /// <summary>One model part of an object definition (the global section or a sub-part section such as [HeadT]).</summary>
    public sealed class ObjectPart
    {
        public string SectionName { get; set; } = string.Empty;
        /// <summary>MODEL= path under resource/MODELS without extension ("object\3201001").</summary>
        public string? Model { get; set; }
        /// <summary>TEX1..TEX3 folders under resource/TEXTURES.</summary>
        public List<string> TexturePaths { get; } = new List<string>();
        /// <summary>ANIMATION= base name of resource/animation/&lt;name&gt;.ani (e.g. "man").</summary>
        public string? Animation { get; set; }
        /// <summary>BONE= base name of resource/animation/&lt;name&gt;.BON.</summary>
        public string? Bone { get; set; }
        public int ModelType { get; set; }
        public IniSection Section { get; set; } = null!;
    }

    /// <summary>
    /// resource/ini/objects/&lt;id&gt;.ini: how the client builds an object/character/NPC/ship model: MODEL, TEX1..3,
    /// ANIMATION (.ani name), BONE (.BON name), RADIUS, HEIGHT, MODELTYPE, SHIP, SubModel=, plus named sub-part sections.
    /// </summary>
    public sealed class ObjectDefinition
    {
        public int Id { get; set; }
        public IniFile Ini { get; set; } = null!;
        public List<ObjectPart> Parts { get; } = new List<ObjectPart>();
        public ObjectPart Main => Parts[0];
        public float Radius => Ini.Global.GetFloat("RADIUS", 0);
        public float Height => Ini.Global.GetFloat("HEIGHT", 0);
        public bool IsShip => Ini.Global.GetInt("SHIP", 0) != 0;

        public static ObjectDefinition Load(string path)
        {
            int.TryParse(Path.GetFileNameWithoutExtension(path), out int id);
            return Parse(IniFile.Load(path), id);
        }

        public static ObjectDefinition Parse(IniFile ini, int id = 0)
        {
            var definition = new ObjectDefinition { Ini = ini, Id = id };
            foreach (var section in ini.Sections)
            {
                if (section != ini.Global && section.Get("MODEL") == null) continue;
                var part = new ObjectPart
                {
                    SectionName = section.Name,
                    Model = NullIfEmpty(section.Get("MODEL")),
                    Animation = NullIfEmpty(section.Get("ANIMATION")),
                    Bone = NullIfEmpty(section.Get("BONE")),
                    ModelType = section.GetInt("MODELTYPE", 0),
                    Section = section,
                };
                for (int i = 1; i <= 3; i++)
                {
                    string? folder = NullIfEmpty(section.Get("TEX" + i));
                    if (folder != null) part.TexturePaths.Add(folder);
                }
                definition.Parts.Add(part);
            }
            return definition;
        }

        private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value!.Trim();
    }
}
