using System;
using System.IO;
using System.Numerics;
using OpenVCO.Formats.IO;

namespace OpenVCO.Formats.Animation
{
    /// <summary>
    /// Skeletal animation (.an / .AN): bone hierarchy + per-frame root translation + per-frame, per-bone local rotation.
    /// <code>
    /// int   frameCount
    /// int   boneCount
    /// float framesPerSecond        (15 or 30)
    /// int   parent[boneCount]      (-1 for bone 0)
    /// [vec3 startPosition[boneCount]]   only in files without a .BON (detected by size)
    /// vec3  rootPosition[frameCount]
    /// quat  rotation[boneCount][frameCount]   (x,y,z,w; bone-major)
    /// </code>
    /// </summary>
    public sealed class AnFile
    {
        public int FrameCount { get; set; }
        public int BoneCount { get; set; }
        public float FramesPerSecond { get; set; }
        public int[] Parents { get; set; } = Array.Empty<int>();
        /// <summary>Embedded bone offsets (parent space); null when the skeleton comes from a .BON.</summary>
        public Vector3[]? StartPositions { get; set; }
        /// <summary>Root (bone 0) translation per frame. Multiply component-wise by <see cref="BonFile.RootScale"/>.</summary>
        public Vector3[] RootPositions { get; set; } = Array.Empty<Vector3>();
        /// <summary>[bone][frame] local rotation (D3DX quaternion, row-vector convention).</summary>
        public Quaternion[][] Rotations { get; set; } = Array.Empty<Quaternion[]>();

        public float Duration => FramesPerSecond > 0 ? FrameCount / FramesPerSecond : 0;

        public static AnFile Load(string path) => Read(File.ReadAllBytes(path));

        public static AnFile Read(byte[] data)
        {
            var c = new BinaryCursor(data);
            int frames = c.ReadInt32();
            int bones = c.ReadInt32();
            float fps = c.ReadSingle();
            if (frames < 1 || bones < 1 || bones > 256 || frames > 1_000_000 || !(fps > 0 && fps <= 1000))
                throw new FormatException($"Invalid AN header: {frames} frames, {bones} bones, {fps} fps.");
            var an = new AnFile { FrameCount = frames, BoneCount = bones, FramesPerSecond = fps };
            an.Parents = new int[bones];
            for (int i = 0; i < bones; i++)
            {
                an.Parents[i] = c.ReadInt32();
                if (i > 0 && (an.Parents[i] < 0 || an.Parents[i] >= bones || an.Parents[i] == i))
                    throw new FormatException($"Bone {i} has invalid parent {an.Parents[i]}.");
            }
            long withoutStart = 12L + 4L * bones + 12L * frames + 16L * frames * bones;
            long withStart = withoutStart + 12L * bones;
            if (data.Length == withStart)
            {
                an.StartPositions = new Vector3[bones];
                for (int i = 0; i < bones; i++) an.StartPositions[i] = c.ReadVector3();
            }
            else if (data.Length != withoutStart)
            {
                throw new FormatException($"AN size {data.Length} matches neither {withoutStart} nor {withStart}.");
            }
            an.RootPositions = new Vector3[frames];
            for (int f = 0; f < frames; f++) an.RootPositions[f] = c.ReadVector3();
            an.Rotations = new Quaternion[bones][];
            for (int b = 0; b < bones; b++)
            {
                an.Rotations[b] = new Quaternion[frames];
                for (int f = 0; f < frames; f++) an.Rotations[b][f] = c.ReadQuaternion();
            }
            return an;
        }
    }

    /// <summary>
    /// Skeleton bind data (.BON): per-bone offset from the parent joint (parent space), then one vec3 that scales the
    /// animated root translation component-wise. Bone count comes from the matching .AN (file = count*12 + 12).
    /// </summary>
    public sealed class BonFile
    {
        public Vector3[] Offsets { get; set; } = Array.Empty<Vector3>();
        public Vector3 RootScale { get; set; } = Vector3.One;
        public int BoneCount => Offsets.Length;

        public static BonFile Load(string path) => Read(File.ReadAllBytes(path));

        /// <summary>Reads a .BON; the bone count is implied by the size ((size - 12) / 12).</summary>
        public static BonFile Read(byte[] data)
        {
            if (data.Length < 24 || data.Length % 12 != 0)
                throw new FormatException($"BON size {data.Length} is not 12*(bones+1).");
            int bones = data.Length / 12 - 1;
            var c = new BinaryCursor(data);
            var bon = new BonFile { Offsets = new Vector3[bones] };
            for (int i = 0; i < bones; i++) bon.Offsets[i] = c.ReadVector3();
            bon.RootScale = c.ReadVector3();
            return bon;
        }
    }
}
