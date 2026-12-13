using System;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Models;

namespace OpenVCO.Formats.Scenes
{
    /// <summary>One label of a scene's locator model: a named point with a facing.</summary>
    public readonly struct LocatorPoint
    {
        public LocatorPoint(string group, string name, Vector3 position, float yaw)
        {
            Group = group;
            Name = name;
            Position = position;
            Yaw = yaw;
        }

        /// <summary>Label group ("locator", "npc", "particles", "sound", "Animals", ...).</summary>
        public string Group { get; }
        /// <summary>Label name ("start", "out1", "npc3", "SE4008", "fire_medium", ...).</summary>
        public string Name { get; }
        /// <summary>World position (matrix row 4).</summary>
        public Vector3 Position { get; }
        /// <summary>Facing in radians about +Y, 0 = +Z, clockwise from above: atan2(m31, m33).</summary>
        public float Yaw { get; }

        /// <summary>Facing in tenths of a degree, 0..3599 (the server's heading unit).</summary>
        public int YawTenths
        {
            get
            {
                int t = (int)Math.Round(Yaw * 1800.0 / Math.PI) % 3600;
                return t < 0 ? t + 3600 : t;
            }
        }

        public override string ToString() => $"{Group}/{Name} ({Position.X:F1}, {Position.Y:F1}, {Position.Z:F1}) yaw {Yaw * 180 / Math.PI:F0}";
    }

    /// <summary>
    /// The labels of a scene's <c>locator</c> model(s) (the engine's locator rule: each label group is a point set; position =
    /// matrix row 4, facing = atan2 of the forward row's X and Z; docs/formats.md "Locators").
    /// </summary>
    public sealed class SceneLocators
    {
        public List<LocatorPoint> Points { get; } = new List<LocatorPoint>();

        public IEnumerable<LocatorPoint> InGroup(string group)
        {
            foreach (var p in Points)
                if (string.Equals(p.Group, group, StringComparison.OrdinalIgnoreCase)) yield return p;
        }

        /// <summary>The first point of a group whose name starts with the prefix (e.g. "locator", "start"), or null.</summary>
        public LocatorPoint? Find(string group, string namePrefix)
        {
            foreach (var p in InGroup(group))
                if (p.Name.StartsWith(namePrefix, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        public static SceneLocators FromModel(GmModel model)
        {
            var result = new SceneLocators();
            foreach (var label in model.Labels)
                result.Points.Add(new LocatorPoint(label.Group, label.Name, label.Position, label.Yaw));
            return result;
        }

        /// <summary>Every label of the scene's models named "locator" (MODELPATH/FILENAME, any time-of-day folder); empty
        /// when the scene has none.</summary>
        public static SceneLocators Load(ResourceLocator locator, SceneDefinition scene)
        {
            var result = new SceneLocators();
            foreach (var entry in scene.Models)
            {
                if (!entry.FileName.Equals("locator", StringComparison.OrdinalIgnoreCase)) continue;
                string? path = locator.FindModel(entry.ModelFile) ?? locator.FindSceneModel(entry)?.Path;
                if (path == null) continue;
                result.Points.AddRange(FromModel(GmModel.Load(path)).Points);
            }
            return result;
        }
    }
}
