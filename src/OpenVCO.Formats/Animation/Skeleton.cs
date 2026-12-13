using System;
using System.Numerics;

namespace OpenVCO.Formats.Animation
{
    /// <summary>
    /// Evaluates the client's skeletal animation (all matrices in Direct3D row-vector convention, as System.Numerics uses:
    /// <c>v' = v * M</c>, translation in M41..M43).
    /// <para>local(bone) = R(rotation[bone][frame]) with translation = bone offset (BON, else AN start position);
    /// the root's translation is rootPosition[frame] * BON.RootScale (component-wise).
    /// world(bone) = local(bone) * world(parent).</para>
    /// <para>Bind pose = the same evaluation at frame 0 of the animation, with the root at its BON offset; skin matrix =
    /// inverse(bindWorld) * world. Vertices of skinned GMs are stored in that bind pose (verified: zero distortion at frame 0,
    /// small distortion in other frames; identity bind rotations do not fit).</para>
    /// </summary>
    public sealed class Skeleton
    {
        public Skeleton(AnFile animation, BonFile? bones)
        {
            Animation = animation ?? throw new ArgumentNullException(nameof(animation));
            Bones = bones;
            if (bones != null && bones.BoneCount != animation.BoneCount)
                throw new ArgumentException($"BON has {bones.BoneCount} bones, AN has {animation.BoneCount}.");
            Offsets = bones?.Offsets ?? animation.StartPositions ?? new Vector3[animation.BoneCount];
            RootScale = bones?.RootScale ?? Vector3.One;
            BindWorld = Evaluate(0, useBindRoot: true);
            InverseBind = new Matrix4x4[BindWorld.Length];
            for (int i = 0; i < BindWorld.Length; i++)
                InverseBind[i] = Matrix4x4.Invert(BindWorld[i], out var inverse) ? inverse : Matrix4x4.Identity;
        }

        public AnFile Animation { get; }
        public BonFile? Bones { get; }
        public Vector3[] Offsets { get; }
        public Vector3 RootScale { get; }
        public int BoneCount => Animation.BoneCount;
        public int[] Parents => Animation.Parents;
        public Matrix4x4[] BindWorld { get; }
        public Matrix4x4[] InverseBind { get; }

        /// <summary>Local transform of a bone at an integer frame (frames are clamped).</summary>
        public Matrix4x4 Local(int bone, int frame, bool useBindRoot = false)
        {
            frame = Math.Max(0, Math.Min(Animation.FrameCount - 1, frame));
            var m = Matrix4x4.CreateFromQuaternion(Animation.Rotations[bone][frame]);
            Vector3 t = bone == 0 && !useBindRoot ? Animation.RootPositions[frame] * RootScale : Offsets[bone];
            m.M41 = t.X;
            m.M42 = t.Y;
            m.M43 = t.Z;
            return m;
        }

        /// <summary>World (model-space) transforms of all bones at a fractional frame (slerp / lerp between frames).</summary>
        public Matrix4x4[] Evaluate(float frame, bool useBindRoot = false)
        {
            int count = BoneCount;
            int f0 = (int)Math.Floor(frame);
            float t = frame - f0;
            if (f0 >= Animation.FrameCount - 1)
            {
                f0 = Animation.FrameCount - 1;
                t = 0;
            }
            if (f0 < 0)
            {
                f0 = 0;
                t = 0;
            }
            int f1 = Math.Min(f0 + 1, Animation.FrameCount - 1);
            var local = new Matrix4x4[count];
            for (int b = 0; b < count; b++)
            {
                var q = t == 0 ? Animation.Rotations[b][f0] : Quaternion.Slerp(Animation.Rotations[b][f0], Animation.Rotations[b][f1], t);
                var m = Matrix4x4.CreateFromQuaternion(q);
                Vector3 translation = Offsets[b];
                if (b == 0 && !useBindRoot)
                    translation = Vector3.Lerp(Animation.RootPositions[f0], Animation.RootPositions[f1], t) * RootScale;
                m.M41 = translation.X;
                m.M42 = translation.Y;
                m.M43 = translation.Z;
                local[b] = m;
            }
            return Compose(local, Animation.Parents);
        }

        /// <summary>world[b] = local[b] * world[parent[b]], in any bone order (cycles are cut).</summary>
        public static Matrix4x4[] Compose(Matrix4x4[] local, int[] parents)
        {
            var world = new Matrix4x4[local.Length];
            var state = new byte[local.Length];
            for (int b = 0; b < local.Length; b++) Resolve(b);
            return world;

            void Resolve(int b)
            {
                if (state[b] == 2) return;
                state[b] = 1;
                int parent = parents[b];
                if (parent >= 0 && parent < local.Length && state[parent] != 1)
                {
                    Resolve(parent);
                    world[b] = local[b] * world[parent];
                }
                else
                {
                    world[b] = local[b];
                }
                state[b] = 2;
            }
        }

        /// <summary>Skinning matrices (inverse bind * world) at a frame.</summary>
        public Matrix4x4[] SkinMatrices(float frame)
        {
            var world = Evaluate(frame);
            for (int i = 0; i < world.Length; i++) world[i] = InverseBind[i] * world[i];
            return world;
        }
    }
}
