using System;
using System.Collections.Generic;

namespace OpenVCO.Formats.Audio
{
    /// <summary>
    /// Makes an endless bed out of a short recording (docs/voices.md, "Beds"). The 0.70 town, sea and weather loops are 1 to 9
    /// seconds long and repeat with a hard cut; here a stretch of the file, never the same twice, runs into the next one with an
    /// equal-power cross-fade, so neither the cut nor the rhythm of the repetition is heard. A spot that stands out (one voice in
    /// a crowd) is left out of every second stretch at least. Works on the samples the player's own file gives; Read is made for
    /// the audio thread: it allocates nothing and takes no lock.
    /// </summary>
    public sealed class SoundBed
    {
        /// <summary>Loops that are a rhythm or single noises, not a bed: the smith's anvil and the creaking wood (its file is silent
        /// at both ends). They keep their plain loop.</summary>
        static readonly HashSet<string> Plain = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "SE4012", "SE4066" };
        /// <summary>Steady noises which soundlist.ini plays once with a pause, so that they break in and off: the murmur of a crowd
        /// and running water; and the rush of the sea under a sailing ship ("sailing at sea", 2.5 s).</summary>
        static readonly HashSet<string> Paused = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "SE4011", "SE4048", "SE5255" };

        /// <summary>Is this entry of soundlist.ini played as a bed? loop: it is marked so there.</summary>
        public static bool Wanted(string id, bool loop) => id != null && (loop ? !Plain.Contains(id) : Paused.Contains(id));

        /// <summary>A crowd gets a second, softer layer from elsewhere in the file: voices come back less recognisably.</summary>
        public static bool Crowd(string id) => id != null && (id.Equals("SE4011", StringComparison.OrdinalIgnoreCase) || id.Equals("SE4004", StringComparison.OrdinalIgnoreCase)
            || id.Equals("SE4007", StringComparison.OrdinalIgnoreCase) || id.Equals("SE4033", StringComparison.OrdinalIgnoreCase));

        /// <summary>Seconds of a cross-fade; a short file gets a shorter one (at most this share of a stretch).</summary>
        public const float ShortFade = 1.5f, LongFade = 3f, FadeShare = 0.4f;
        const float SecondLayer = 0.45f, Wander = 0.115f;   // -7 dB; +-1 dB

        struct Stretch { public int From, Length, Out, At; }

        sealed class Layer { public Stretch Now, Next; public bool HadSpot; public float Gain; }

        readonly float[] _s;
        readonly Layer[] _layers;
        readonly double _slowA, _slowB, _phaseA, _phaseB;
        uint _random;
        long _frame;

        public int Channels { get; }
        public int Rate { get; }
        /// <summary>The part of the file that is used (frames): silence at its ends is left out.</summary>
        public int First { get; }
        public int Last { get; }
        /// <summary>The spot that stands out (frames), empty when there is none.</summary>
        public int SpotFrom { get; private set; }
        public int SpotTo { get; private set; }

        /// <summary>samples: interleaved; kept, not copied, never written. seed: another one for every place, so that two are not in step.</summary>
        public SoundBed(float[] samples, int channels, int rate, int seed, bool crowd = false)
        {
            _s = samples ?? throw new ArgumentNullException(nameof(samples));
            Channels = Math.Max(1, channels);
            Rate = Math.Max(1, rate);
            _random = (uint)seed * 2654435761u | 1u;
            int frames = samples.Length / Channels;
            if (frames < 2) throw new ArgumentException("no samples", nameof(samples));
            var level = Levels(false, out int step);
            Trim(level, step, frames, out int first, out int last);
            First = first; Last = last;
            FindSpot(Levels(true, out step), step);
            _slowA = 2 * Math.PI / (Rate * (17 + 8 * Roll())); _slowB = 2 * Math.PI / (Rate * (29 + 14 * Roll()));
            _phaseA = 2 * Math.PI * Roll(); _phaseB = 2 * Math.PI * Roll();
            _layers = new Layer[crowd ? 2 : 1];
            float whole = crowd ? (float)Math.Sqrt(1 + SecondLayer * SecondLayer) : 1f;
            for (int i = 0; i < _layers.Length; i++)
            {
                var l = _layers[i] = new Layer { Gain = (i == 0 ? 1f : SecondLayer) / whole };
                l.Now = Draw(l, 0);
                // begins somewhere inside its first stretch
                l.Now.At = (int)(Roll() * 0.8 * (l.Now.Length - l.Now.Out));
                l.Next = Draw(l, l.Now.Out);
            }
        }

        double Roll()
        {
            _random ^= _random << 13; _random ^= _random >> 17; _random ^= _random << 5;
            return _random / 4294967296.0;
        }

        /// <summary>Level (dB) in steps of 50 ms; bright: only what a voice carries by, about 1 to 4 kHz.</summary>
        float[] Levels(bool bright, out int step)
        {
            int frames = _s.Length / Channels;
            step = Math.Max(1, Math.Min(Rate / 20, frames));
            var r = new float[Math.Max(1, frames / step)];
            float low = 0, lower = 0;
            float a = 1f - (float)Math.Exp(-2 * Math.PI * 4000 / Rate), b = 1f - (float)Math.Exp(-2 * Math.PI * 1000 / Rate);
            for (int i = 0; i < r.Length; i++)
            {
                double sum = 0;
                for (int f = i * step; f < (i + 1) * step; f++)
                {
                    float v = _s[f * Channels];
                    if (bright) { low += a * (v - low); lower += b * (low - lower); v = low - lower; }
                    sum += v * v;
                }
                r[i] = (float)(10 * Math.Log10(sum / step + 1e-10));
            }
            return r;
        }

        static float Median(float[] x) { var c = (float[])x.Clone(); Array.Sort(c); return c[c.Length / 2]; }

        void Trim(float[] level, int step, int frames, out int first, out int last)
        {
            float floor = Median(level) - 18f;
            int a = 0, b = level.Length - 1;
            while (a < level.Length / 4 && level[a] < floor) a++;
            while (b > level.Length * 3 / 4 && level[b] < floor) b--;
            first = a * step;
            last = b == level.Length - 1 ? frames : (b + 1) * step;
        }

        void FindSpot(float[] level, int step)
        {
            const int wide = 5;   // a quarter of a second
            int from = First / step, to = Math.Min(level.Length, Last / step);
            if (to - from < 60) return;
            var smooth = new float[to - from];
            for (int i = 0; i < smooth.Length; i++)
            {
                double sum = 0; int n = 0;
                for (int j = Math.Max(0, i - wide / 2); j <= Math.Min(smooth.Length - 1, i + wide / 2); j++, n++) sum += Math.Pow(10, level[from + j] / 10);
                smooth[i] = (float)(10 * Math.Log10(sum / n));
            }
            int top = 0;
            for (int i = 1; i < smooth.Length; i++) if (smooth[i] > smooth[top]) top = i;
            float edge = Median(smooth) + 2f;
            if (smooth[top] < edge + 1.5f) return;
            int a = top, b = top;
            while (a > 0 && smooth[a - 1] > edge) a--;
            while (b < smooth.Length - 1 && smooth[b + 1] > edge) b++;
            if (b - a + 1 > smooth.Length / 4) return;   // a swell of the whole, such as a wave
            SpotFrom = (from + Math.Max(0, a - 2)) * step;
            SpotTo = Math.Min(Last, (from + b + 3) * step);
        }

        /// <summary>The next stretch of the file. fadeIn: the length of the cross-fade it comes in with (0: the first one).</summary>
        Stretch Draw(Layer l, int fadeIn)
        {
            int from = First, to = Last;
            if (l.HadSpot && SpotTo > SpotFrom)
            {
                int before = SpotFrom - First, after = Last - SpotTo, need = Math.Max(3 * Rate, (int)(fadeIn / FadeShare));
                bool canBefore = before >= need, canAfter = after >= need;
                if (canBefore && (!canAfter || Roll() * (before + after) < before)) to = SpotFrom;
                else if (canAfter) from = SpotTo;
            }
            int all = to - from;
            // a long file: any stretch of more than half of it; a short one gives up less
            double least = all > 5 * Rate ? 0.6 : 0.85;
            int length = (int)(all * (least + (1 - least) * Roll()));
            length = Math.Max(2, Math.Min(all, Math.Max(length, (int)(fadeIn / FadeShare) + 1)));
            int start = from + (int)((all - length) * Roll());
            double fade = Rate * (ShortFade + (LongFade - ShortFade) * Roll());
            int cap = (int)Math.Min(length * FadeShare, (Last - First) * least * FadeShare);
            // the one after a stretch with the spot has to fit beside it
            bool spot = SpotTo > SpotFrom && start < SpotTo && start + length > SpotFrom;
            int beside = Math.Max(SpotFrom - First, Last - SpotTo);
            if (spot && beside >= 3 * Rate) cap = Math.Min(cap, (int)(beside * FadeShare) - 1);
            var s = new Stretch { From = start, Length = length, Out = Math.Max(1, Math.Min((int)fade, cap)) };
            l.HadSpot = spot;
            return s;
        }

        /// <summary>Fills the buffer (interleaved, as many channels as the file) with the next piece of the bed.</summary>
        public void Read(float[] data)
        {
            int n = data.Length / Channels;
            for (int f = 0; f < n; f++)
            {
                for (int c = 0; c < Channels; c++) data[f * Channels + c] = 0f;
                float loud = 1f + Wander * 0.5f * (float)(Math.Sin(_phaseA + _slowA * _frame) + Math.Sin(_phaseB + _slowB * _frame));
                _frame++;
                foreach (var l in _layers)
                {
                    float g = l.Gain * loud;
                    int left = l.Now.Length - l.Now.At;
                    if (left <= l.Now.Out)
                    {
                        double t = (l.Now.Out - left + 0.5) / l.Now.Out * (Math.PI / 2);
                        Add(data, f, l.Now.From + l.Now.At, g * (float)Math.Cos(t));
                        Add(data, f, l.Next.From + l.Next.At, g * (float)Math.Sin(t));
                        l.Next.At++;
                    }
                    else Add(data, f, l.Now.From + l.Now.At, g);
                    if (++l.Now.At < l.Now.Length) continue;
                    l.Now = l.Next;
                    l.Next = Draw(l, l.Now.Out);
                }
            }
        }

        void Add(float[] data, int frame, int at, float gain)
        {
            for (int c = 0; c < Channels; c++) data[frame * Channels + c] += _s[at * Channels + c] * gain;
        }

        /// <summary>The stretch now playing, for the tests: from, length and fade in frames.</summary>
        public (int From, int Length, int Fade) Playing => (_layers[0].Now.From, _layers[0].Now.Length, _layers[0].Now.Out);
    }
}
