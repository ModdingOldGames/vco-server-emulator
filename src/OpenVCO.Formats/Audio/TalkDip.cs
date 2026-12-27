using System;
using System.Collections.Generic;

namespace OpenVCO.Formats.Audio
{
    /// <summary>
    /// Music steps back while an NPC speaks to the player, as far as the voice needs to stand 6 dB above it, with 2 dB in reserve
    /// for a swell (by need, at most 10 dB: the music is quiet by itself, MusicLevel, and a deeper dip is heard as one). The street gives way by a few dB at every talk: in Athens it covers a voice more than the music does. Quickly down, slowly
    /// back, and held between two sentences so that it does not pump. Passers-by do not move it.
    /// </summary>
    public sealed class TalkDip
    {
        /// <summary>So far (dB) the voice stands above the music; the most the music gives way for it; and what the beds of the street do.</summary>
        public const float Above = 8f, Most = 10f, StreetDip = 6f;
        /// <summary>Seconds down, held after the last word, and back.</summary>
        public const float Down = 0.5f, Hold = 2f, Back = 3f;
        /// <summary>Spoken clips at full volume, LUFS of the sounding part (the gain column of voices.csv brings them there).</summary>
        public const float Speech = -21f;

        /// <summary>Loudness of the 0.70 music as recorded, LUFS of the whole file (ffmpeg ebur128).</summary>
        static readonly Dictionary<int, float> Recorded = new Dictionary<int, float>
        {
            [1001] = -14.1f, [1002] = -14.5f, [1003] = -11.1f, [1004] = -21.7f, [1005] = -28.2f, [1006] = -13.9f, [1007] = -19.4f, [1008] = -14.7f, [1009] = -19.0f,
            [1010] = -13.8f, [1011] = -20.0f, [1012] = -12.4f, [1013] = -16.3f, [1014] = -12.9f, [1015] = -14.2f, [1016] = -15.2f, [1017] = -28.2f, [1018] = -12.7f,
            [1019] = -11.5f, [1020] = -16.6f, [1021] = -15.6f, [1022] = -14.6f, [1023] = -14.6f, [1024] = -8.3f, [1025] = -18.8f, [1026] = -14.9f, [1027] = -12.6f,
            [1028] = -21.3f, [1029] = -16.1f, [1030] = -14.3f, [1031] = -14.6f, [1032] = -36.8f, [1033] = -14.1f, [1034] = -18.6f, [1035] = -16.6f, [1037] = -21.9f,
            [1040] = -12.9f, [1041] = -19.4f, [1042] = -12.0f, [1043] = -16.2f, [1044] = -10.9f, [1045] = -13.6f, [1046] = -14.2f, [1047] = -16.3f, [1048] = -15.9f,
            [1049] = -14.4f, [1050] = -14.5f, [1051] = -15.0f, [1052] = -12.8f,
        };

        /// <summary>The loudness of a track such as "1005_1.ogg"; one nobody measured counts as an average city's.</summary>
        public static float LoudnessOf(string? file)
            => file != null && file.Length >= 4 && int.TryParse(file.Substring(0, 4), out int n) && Recorded.TryGetValue(n, out float l) ? l : -14.5f;

        /// <summary>What is left of a level at a volume of 0 to 1, in dB.</summary>
        public static float Decibels(float volume) => volume <= 0.0001f ? -80f : 20f * (float)Math.Log10(volume);

        /// <summary>By how many dB the music has to go down.</summary>
        public static float Need(float music, float voice) => Math.Max(0f, Math.Min(Most, music + Above - voice));

        // the music just before the talk against its own average: a loud passage needs more than the average of the file says
        float _short = float.NaN, _long = float.NaN, _peak, _listened;

        /// <summary>By how many dB the passage of the last seconds is louder than the track so far; 0 to 8.</summary>
        public float Passage => float.IsNaN(_long) ? 0f : Math.Max(0f, Math.Min(8f, Decibels((float)Math.Sqrt(_peak)) - Decibels((float)Math.Sqrt(_long))));

        /// <summary>Hears the music while it plays unfaded: the mean square of what sounds now, without the dip. Also during a talk, for a track may swell in it.</summary>
        public void Hear(float square, float dt)
        {
            if (square <= 1e-9f) return;
            if (float.IsNaN(_long)) { _short = _long = _peak = square; _listened = dt; return; }
            _listened += dt;
            _short += (square - _short) * Math.Min(1f, dt / 0.4f);
            _long += (square - _long) * Math.Min(1f, dt / Math.Min(40f, _listened)); // the plain mean at first, so that a quiet beginning does not stay the measure
            _peak = Math.Max(_short, _peak - _peak * Math.Min(1f, dt / 4f));
        }

        /// <summary>Another track, or another volume.</summary>
        public void Unheard() { _short = _long = float.NaN; _peak = _listened = 0f; }

        float _depth, _held, _street;
        double _spoken = double.MinValue;

        /// <summary>The dip now, 0 to 10 dB; and what it leaves of the music and of the street's beds, as a factor.</summary>
        public float Depth { get; private set; }
        public float Music => (float)Math.Pow(10, -Depth / 20);
        public float Street => (float)Math.Pow(10, -_street / 20);

        /// <summary>And of a single sound of the street (a hammer, a gull, a cart), twice as far down: one of them covers a whole word.</summary>
        public float Single => Street * Street;

        /// <summary>speaking: an NPC speaks to the player or is about to; need: dB for this voice over this music.</summary>
        public void Step(double now, float dt, bool speaking, float need)
        {
            if (speaking)
            {
                // a second sentence may take it deeper, but not half way up again
                _held = now - _spoken <= Hold ? Math.Max(_held, need) : need;
                _spoken = now;
            }
            float to = now - _spoken <= Hold ? _held : 0f;
            if (to > 0f) _depth = to;
            float step = dt * _depth / (to > Depth ? Down : Back);
            Depth = to > Depth ? Math.Min(to, Depth + step) : Math.Max(to, Depth - step);
            float street = now - _spoken <= Hold ? StreetDip : 0f;
            _street = street > _street ? Math.Min(street, _street + dt * StreetDip / Down) : Math.Max(street, _street - dt * StreetDip / Back);
        }
    }
}
