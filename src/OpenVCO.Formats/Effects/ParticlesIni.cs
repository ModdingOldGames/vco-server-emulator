using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using OpenVCO.Formats.Ini;

namespace OpenVCO.Formats.Effects
{
    /// <summary>
    /// A particle curve (<c>key_alpha</c>, <c>key_psize</c>, <c>key_pspeed</c>, <c>key_spin</c>, <c>key_angle</c>,
    /// <c>key_windeffect</c>): up to 16 keys <c>value, time_ms</c> in file order. Evaluation follows the engine's ini
    /// particle class (docs/formats.md "particles.ini", Storm behaviour): before the first key the value runs linearly from an
    /// implicit (time 0, value 0); a key's own time returns its value; past the last key the last value holds; a curve with no
    /// keys is 0 everywhere; negative times are 0.
    /// </summary>
    public sealed class ParticleCurve
    {
        public const int MaxKeys = 16;

        public ParticleCurve(IReadOnlyList<(float Value, int TimeMs)> keys) => Keys = keys;

        public IReadOnlyList<(float Value, int TimeMs)> Keys { get; }
        public bool IsEmpty => Keys.Count == 0;

        public float Evaluate(float timeMs)
        {
            if (timeMs < 0 || Keys.Count == 0) return 0f;
            float previousValue = 0f;
            int previousTime = 0;
            for (int i = 0; i < Keys.Count; i++)
            {
                var (value, time) = Keys[i];
                if (timeMs == time) return value;
                if (timeMs > time)
                {
                    previousValue = value;
                    previousTime = time;
                    continue;
                }
                if (time == previousTime) return value;
                return previousValue + (timeMs - previousTime) * (value - previousValue) / (time - previousTime);
            }
            // past the last key: hold it (a full table of 16 keys ends at 0)
            return Keys.Count >= MaxKeys ? 0f : Keys[Keys.Count - 1].Value;
        }

        public static ParticleCurve Parse(IEnumerable<string> lines)
        {
            var keys = new List<(float, int)>();
            foreach (string line in lines)
            {
                if (keys.Count >= MaxKeys) break;
                int comma = line.IndexOf(',');
                if (comma < 0) continue;
                IniFile.TryParseFloat(line.Substring(0, comma), out float value);
                string timeText = line.Substring(comma + 1).Trim();
                int end = 0;
                while (end < timeText.Length && (char.IsDigit(timeText[end]) || (end == 0 && (timeText[end] == '-' || timeText[end] == '+')))) end++;
                int.TryParse(timeText.Substring(0, end), NumberStyles.Integer, CultureInfo.InvariantCulture, out int time);
                keys.Add((value, time));
            }
            return new ParticleCurve(keys);
        }
    }

    /// <summary>
    /// One <c>particles.ini</c> section, typed with the engine's units (docs/formats.md "particles.ini"):
    /// times in milliseconds; <c>speed</c> in metres per millisecond, multiplied each step by <c>key_pspeed(t)</c> (so a
    /// particle stands still until its first curve update); <c>weight</c> x <c>gravity</c> is a constant sinking speed in
    /// metres per millisecond (not an acceleration); spin in radians per millisecond x <c>key_spin(t)</c>; <c>key_psize</c> is
    /// the full quad edge in metres; <c>key_alpha</c> x 255 is the vertex alpha. VCO's extra keys are kept in
    /// <see cref="Section"/>.
    /// </summary>
    public sealed class ParticleSystemDefinition
    {
        public string Name { get; set; } = string.Empty;
        public string Technique { get; set; } = string.Empty;
        /// <summary>Every <c>texture</c> line (the engine keeps up to 4).</summary>
        public List<string> Textures { get; } = new List<string>();
        /// <summary><c>particles_num</c> (default 32): the pool size.</summary>
        public int ParticleCount { get; set; } = 32;
        /// <summary><c>emissiontime</c> (ms between emissions, default 0).</summary>
        public float EmissionTimeMs { get; set; }
        /// <summary><c>emissiontime_rand</c> (ms, default 0): a random 0..this is added per emission.</summary>
        public float EmissionTimeRandomMs { get; set; }
        /// <summary><c>lifetime</c> (ms, default 1000).</summary>
        public int LifetimeMs { get; set; } = 1000;
        /// <summary><c>speed</c>: initial speed scale in metres per millisecond.</summary>
        public float Speed { get; set; }
        /// <summary><c>speed_deviation</c>: uniform +- half of it.</summary>
        public float SpeedDeviation { get; set; }
        /// <summary><c>ddeviation</c>: each axis of the emit direction is jittered by +- half of it before normalising.</summary>
        public float DirectionDeviation { get; set; }
        /// <summary><c>gravity</c> (default 0).</summary>
        public float Gravity { get; set; }
        /// <summary><c>weight</c> (default 0).</summary>
        public float Weight { get; set; }
        public float WeightDeviation { get; set; }
        /// <summary><c>spin</c>: radians per millisecond.</summary>
        public float Spin { get; set; }
        public float SpinDeviation { get; set; }
        /// <summary><c>windeffect</c>: metres per millisecond per unit wind power, times <c>key_windeffect(t)</c>.</summary>
        public float WindEffect { get; set; }
        /// <summary><c>emit_radius</c>: particles start within a cube of this edge around the emitter (+- half).</summary>
        public float EmitRadius { get; set; }
        /// <summary><c>surfaceoffset</c>.</summary>
        public float SurfaceOffset { get; set; }
        /// <summary><c>color</c> (0xFFFFFFFF default; another value randomises the RGB per particle).</summary>
        public uint Color { get; set; } = 0xFFFFFFFF;
        /// <summary><c>nonstopemit</c>: keeps emitting (otherwise each slot is used once).</summary>
        public bool NonStopEmit { get; set; }
        /// <summary><c>randomdirection</c>: uniform random directions instead of the emitter direction.</summary>
        public bool RandomDirection { get; set; }
        public bool UniformEmit { get; set; }
        public bool InverseColor { get; set; }

        public ParticleCurve Alpha { get; set; } = new ParticleCurve(Array.Empty<(float, int)>());
        public ParticleCurve Size { get; set; } = new ParticleCurve(Array.Empty<(float, int)>());
        public ParticleCurve SpeedCurve { get; set; } = new ParticleCurve(Array.Empty<(float, int)>());
        public ParticleCurve SpinCurve { get; set; } = new ParticleCurve(Array.Empty<(float, int)>());
        /// <summary><c>key_angle</c>: when present it sets the angle outright (<see cref="HasAngleCurve"/>).</summary>
        public ParticleCurve Angle { get; set; } = new ParticleCurve(Array.Empty<(float, int)>());
        public ParticleCurve WindCurve { get; set; } = new ParticleCurve(Array.Empty<(float, int)>());
        public bool HasAngleCurve => !Angle.IsEmpty;

        /// <summary>The whole section (VCO extensions: frames_u/v, tailtime, emit_radiusX/Y/Z, psize_min/max, ...).</summary>
        public IniSection? Section { get; set; }

        /// <summary>Constant sinking speed in metres per millisecond (weight x gravity), before deviation.</summary>
        public float SinkPerMillisecond => Weight * Gravity;

        /// <summary>Speed of a particle of the given age (ms) along its direction, metres per millisecond, for a particle whose
        /// own speed value is <paramref name="speedValue"/> (<see cref="Speed"/> +- deviation).</summary>
        public float SpeedAt(float ageMs, float speedValue) => speedValue * SpeedCurve.Evaluate(ageMs);

        /// <summary>Vertex alpha 0..255 at an age (ms).</summary>
        public int AlphaAt(float ageMs) => (int)Math.Max(0, Math.Min(255, 255f * Alpha.Evaluate(ageMs)));

        public static ParticleSystemDefinition FromSection(IniSection section)
        {
            var d = new ParticleSystemDefinition
            {
                Name = section.Name,
                Technique = section.Get("technique") ?? string.Empty,
                ParticleCount = section.GetInt("particles_num", 32),
                EmissionTimeMs = section.GetFloat("emissiontime", 0f),
                EmissionTimeRandomMs = section.GetFloat("emissiontime_rand", 0f),
                LifetimeMs = section.GetInt("lifetime", 1000),
                Speed = section.GetFloat("speed", 0f),
                SpeedDeviation = section.GetFloat("speed_deviation", 0f),
                DirectionDeviation = section.GetFloat("ddeviation", 0f),
                Gravity = section.GetFloat("gravity", 0f),
                Weight = section.GetFloat("weight", 0f),
                WeightDeviation = section.GetFloat("weight_deviation", 0f),
                Spin = section.GetFloat("spin", 0f),
                SpinDeviation = section.GetFloat("spin_deviation", 0f),
                WindEffect = section.GetFloat("windeffect", 0f),
                EmitRadius = section.GetFloat("emit_radius", 0f),
                SurfaceOffset = section.GetFloat("surfaceoffset", 0f),
                NonStopEmit = section.HasFlag("nonstopemit") || section.ContainsKey("nonstopemit"),
                RandomDirection = section.HasFlag("randomdirection") || section.ContainsKey("randomdirection"),
                UniformEmit = section.HasFlag("uniformemit") || section.ContainsKey("uniformemit"),
                InverseColor = section.HasFlag("inversecolor") || section.ContainsKey("inversecolor"),
                Alpha = ParticleCurve.Parse(section.GetAll("key_alpha")),
                Size = ParticleCurve.Parse(section.GetAll("key_psize")),
                SpeedCurve = ParticleCurve.Parse(section.GetAll("key_pspeed")),
                SpinCurve = ParticleCurve.Parse(section.GetAll("key_spin")),
                Angle = ParticleCurve.Parse(section.GetAll("key_angle")),
                WindCurve = ParticleCurve.Parse(section.GetAll("key_windeffect")),
                Section = section,
            };
            string? color = section.Get("color");
            if (color != null && IniFile.TryParseInt(color, out int c)) d.Color = unchecked((uint)c);
            foreach (string texture in section.GetAll("texture")) d.Textures.Add(texture);
            return d;
        }

        public override string ToString() => $"[{Name}] {Technique} x{ParticleCount} life {LifetimeMs} ms";
    }

    /// <summary>The motion state of one particle (engine units: metres, milliseconds, radians).</summary>
    public struct ParticleState
    {
        public Vector3 Position;
        /// <summary>Unit emit direction.</summary>
        public Vector3 Direction;
        /// <summary>The particle's own speed value (speed +- deviation), metres per millisecond.</summary>
        public float SpeedValue;
        /// <summary>The particle's own weight (weight +- deviation).</summary>
        public float Weight;
        /// <summary>The particle's own spin value (spin +- deviation), radians per millisecond.</summary>
        public float SpinValue;
        /// <summary>Per-step damping 0.9..1.0 drawn once per particle.</summary>
        public float Damping;
        /// <summary>Current speed (metres per millisecond): 0 at birth, then SpeedValue x key_pspeed(age) after each step.</summary>
        public float Speed;
        public float SpinRate;
        public float Angle;
        public float AgeMs;
        public float Size;
        public int Alpha;
    }

    /// <summary>
    /// The engine's per-step particle update, written from the behaviour description (docs/formats.md): integrate with the raw
    /// millisecond delta (position += dt x direction x speed; angle += dt x spin; y -= weight x gravity x dt; speed x=
    /// damping), then sample the curves at the new age (alpha, size, speed = value x key_pspeed, spin = value x key_spin,
    /// angle from key_angle when present) and drift with the wind (dt x key_windeffect x windeffect x windPower along the
    /// wind direction).
    /// </summary>
    public static class ParticleMotion
    {
        /// <summary>Advances one particle by <paramref name="deltaMs"/>; false once it outlives the system's lifetime.</summary>
        public static bool Step(ref ParticleState p, ParticleSystemDefinition system, float deltaMs, Vector3 windDirection = default, float windPower = 0f)
        {
            p.AgeMs += deltaMs;
            if (p.AgeMs > system.LifetimeMs) return false;
            p.Position += p.Direction * (p.Speed * deltaMs);
            p.Angle += deltaMs * p.SpinRate;
            p.Position.Y -= p.Weight * system.Gravity * deltaMs;
            p.Speed *= p.Damping <= 0 ? 1f : p.Damping;
            p.Alpha = system.AlphaAt(p.AgeMs);
            p.Size = system.Size.Evaluate(p.AgeMs);
            p.Speed = p.SpeedValue * system.SpeedCurve.Evaluate(p.AgeMs);
            p.SpinRate = p.SpinValue * system.SpinCurve.Evaluate(p.AgeMs);
            if (system.HasAngleCurve) p.Angle = system.Angle.Evaluate(p.AgeMs);
            if (system.WindEffect != 0f && windPower != 0f)
                p.Position += windDirection * (deltaMs * system.WindCurve.Evaluate(p.AgeMs) * system.WindEffect * windPower);
            return true;
        }

        /// <summary>A particle born at <paramref name="emitter"/> with the centre of every deviation (no randomness).</summary>
        public static ParticleState Born(ParticleSystemDefinition system, Vector3 emitter, Vector3 direction) => new ParticleState
        {
            Position = emitter,
            Direction = direction.LengthSquared() > 0 ? Vector3.Normalize(direction) : Vector3.UnitY,
            SpeedValue = system.Speed,
            Weight = system.Weight,
            SpinValue = system.Spin,
            Damping = 1f,
        };
    }

    /// <summary><c>resource/ini/particles.ini</c>: every section as a typed particle system.</summary>
    public sealed class ParticlesIni
    {
        public Dictionary<string, ParticleSystemDefinition> Systems { get; } = new Dictionary<string, ParticleSystemDefinition>(StringComparer.OrdinalIgnoreCase);

        public ParticleSystemDefinition? Find(string name) => Systems.TryGetValue(name, out var d) ? d : null;

        public static ParticlesIni Load(string path) => Parse(IniFile.Load(path));

        public static ParticlesIni Parse(IniFile ini)
        {
            var result = new ParticlesIni();
            for (int i = 1; i < ini.Sections.Count; i++)
            {
                var section = ini.Sections[i];
                if (!result.Systems.ContainsKey(section.Name)) result.Systems[section.Name] = ParticleSystemDefinition.FromSection(section);
            }
            return result;
        }
    }
}
