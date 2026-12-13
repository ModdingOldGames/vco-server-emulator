using System;
using System.Collections.Generic;
using System.Numerics;
using OpenVCO.Formats.Ini;

namespace OpenVCO.Formats.Effects
{
    /// <summary>
    /// One light type of <c>resource/ini/lights.ini</c> (0.70: <c>[lamp]</c>), with the engine's defaults and normalisation
    /// (docs/formats.md "lights.ini", Storm behaviour): colour r/g/b (1), <c>range</c> (10), <c>att0</c> (0), <c>att1</c>
    /// (0), <c>att2</c> (1), <c>flicker</c>/<c>freq</c> (fast random flicker), <c>flickerSlow</c>/<c>freqSlow</c> (smooth
    /// flicker), <c>corona</c> texture, <c>coronaRange</c> (20), <c>coronaSize</c> (1). Flicker amplitudes are clamped to 1;
    /// an amplitude &lt;= 0 switches its frequency off and a frequency &lt;= 0 switches its amplitude off.
    /// </summary>
    public sealed class LampType
    {
        /// <summary>Corona fade-in/out speed: alpha share per millisecond.</summary>
        public const float CoronaFadePerMillisecond = 0.008f;

        public string Name { get; set; } = string.Empty;
        /// <summary>Colour (may exceed 1: 0.70's lamp is (3, 1.5, 1)).</summary>
        public Vector3 Color { get; set; } = Vector3.One;
        public float Range { get; set; } = 10f;
        /// <summary>Direct3D attenuation (constant, linear, quadratic).</summary>
        public Vector3 Attenuation { get; set; } = new Vector3(0f, 0f, 1f);
        public float Flicker { get; set; }
        public float Frequency { get; set; }
        public float FlickerSlow { get; set; }
        public float FrequencySlow { get; set; }
        public string? Corona { get; set; }
        public float CoronaRange { get; set; } = 20f;
        public float CoronaSize { get; set; } = 1f;

        public bool Flickers => Flicker != 0f || FlickerSlow != 0f;
        /// <summary>A corona is drawn (a texture and a positive range and size).</summary>
        public bool HasCorona => !string.IsNullOrEmpty(Corona) && CoronaRange > 0f && CoronaSize > 0f;

        /// <summary>Direct3D point-light attenuation at a distance (0 beyond the range).</summary>
        public float AttenuationAt(float distance)
        {
            if (distance > Range) return 0f;
            float denominator = Attenuation.X + Attenuation.Y * distance + Attenuation.Z * distance * distance;
            return denominator <= 1e-6f ? 1f : 1f / denominator;
        }

        /// <summary>
        /// Corona opacity 0..255 at a camera distance, for a fade state 0..1 and a current flicker offset: the distance as a
        /// share of the corona range d (capped at 1) ramps the alpha up from 0.2 to 1 over d 0..0.3, holds it to 0.4, then
        /// falls off as ((1 - (d - 0.4) / 0.6))^2; the flicker scales it by 1 + clamp(0.4 x offset, -0.1, 0.1).
        /// </summary>
        public float CoronaAlpha(float distance, float fade, float flickerOffset)
        {
            if (!HasCorona || distance * distance >= CoronaRange * CoronaRange) return 0f;
            float d = Math.Min(1f, distance / CoronaRange);
            float alpha = 1f;
            if (d < 0.3f) alpha *= 0.2f + 0.8f * d / 0.3f;
            if (d > 0.4f)
            {
                alpha *= 1f - (d - 0.4f) / 0.6f;
                alpha *= alpha;
            }
            alpha *= Math.Max(0f, Math.Min(1f, fade)) * 255f * CoronaScale(flickerOffset);
            return Math.Max(0f, Math.Min(255f, alpha));
        }

        /// <summary>Corona half size (metres) for a flicker offset: CoronaSize x (1 + clamp(0.4 x offset, -0.1, 0.1)).</summary>
        public float CoronaHalfSize(float flickerOffset) => CoronaSize * CoronaScale(flickerOffset);

        private static float CoronaScale(float offset) => 1f + Math.Max(-0.1f, Math.Min(0.1f, offset * 0.4f));

        public static LampType FromSection(IniSection section)
        {
            var t = new LampType
            {
                Name = section.Name,
                Color = new Vector3(section.GetFloat("r", 1f), section.GetFloat("g", 1f), section.GetFloat("b", 1f)),
                Range = section.GetFloat("range", 10f),
                Attenuation = new Vector3(section.GetFloat("att0", 0f), section.GetFloat("att1", 0f), section.GetFloat("att2", 1f)),
                Flicker = section.GetFloat("flicker", 0f),
                Frequency = section.GetFloat("freq", 0f),
                FlickerSlow = section.GetFloat("flickerSlow", 0f),
                FrequencySlow = section.GetFloat("freqSlow", 0f),
                Corona = section.Get("corona"),
                CoronaRange = section.GetFloat("coronaRange", 20f),
                CoronaSize = section.GetFloat("coronaSize", 1f),
            };
            if (t.Flicker <= 0f) t.Frequency = 0f;
            if (t.Flicker > 1f) t.Flicker = 1f;
            if (t.Frequency <= 0f) t.Flicker = 0f;
            if (t.FlickerSlow <= 0f) t.FrequencySlow = 0f;
            if (t.FlickerSlow > 1f) t.FlickerSlow = 1f;
            if (t.FrequencySlow <= 0f) t.FlickerSlow = 0f;
            return t;
        }
    }

    /// <summary>
    /// Flicker of one lamp: a fast offset re-drawn uniformly in [-flicker, +flicker] every 1/freq seconds, plus a slow offset
    /// that moves linearly from its last random target (in [-flickerSlow, +flickerSlow]) to a new one over 1/freqSlow seconds.
    /// The lamp colour is the type colour x max(0, 1 + fast + slow).
    /// </summary>
    public sealed class LampFlicker
    {
        private readonly LampType _type;
        private readonly Random _random;
        private float _fast, _fastTime;
        private float _slowFrom, _slowTo, _slowTime;

        public LampFlicker(LampType type, int seed = 0)
        {
            _type = type ?? throw new ArgumentNullException(nameof(type));
            _random = new Random(seed);
        }

        /// <summary>Current intensity offset (fast + slow).</summary>
        public float Offset { get; private set; }
        /// <summary>Brightness multiplier max(0, 1 + offset).</summary>
        public float Brightness => Math.Max(0f, 1f + Offset);
        public Vector3 Color => _type.Color * Brightness;

        public void Step(float deltaMs)
        {
            if (!_type.Flickers) { Offset = 0f; return; }
            float dt = deltaMs * 0.001f;
            if (_type.Frequency > 0f)
            {
                _fastTime += dt;
                float period = 1f / _type.Frequency;
                if (_fastTime > period)
                {
                    _fastTime -= period;
                    _fast = Signed() * _type.Flicker;
                }
            }
            float k = 0f;
            if (_type.FrequencySlow > 0f)
            {
                _slowTime += dt;
                k = Math.Max(0f, _slowTime * _type.FrequencySlow);
                if (k >= 1f)
                {
                    k = 0f;
                    _slowTime -= 1f / _type.FrequencySlow;
                    _slowFrom = _slowTo;
                    _slowTo = Signed() * _type.FlickerSlow;
                }
            }
            Offset = _slowFrom + k * (_slowTo - _slowFrom) + _fast;
        }

        private float Signed() => 1f - (float)_random.NextDouble() * 2f;
    }

    /// <summary><c>resource/ini/lights.ini</c>: the lamp types by name (a repeated section is ignored, as in the engine).</summary>
    public sealed class LightsIni
    {
        public Dictionary<string, LampType> Types { get; } = new Dictionary<string, LampType>(StringComparer.OrdinalIgnoreCase);

        public LampType? Find(string name) => Types.TryGetValue(name, out var t) ? t : null;

        public static LightsIni Load(string path) => Parse(IniFile.Load(path));

        public static LightsIni Parse(IniFile ini)
        {
            var result = new LightsIni();
            for (int i = 1; i < ini.Sections.Count; i++)
                if (!result.Types.ContainsKey(ini.Sections[i].Name)) result.Types[ini.Sections[i].Name] = LampType.FromSection(ini.Sections[i]);
            return result;
        }
    }
}
