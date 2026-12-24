using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace OpenVCO.Protocol
{
    public enum WeatherKind
    {
        /// <summary>Clouds without rain.</summary>
        Clouds = 0,
        Drizzle = 1,
        Rain = 2,
        HeavyRain = 3,
        Thunderstorm = 4,
        Mist = 5,
    }

    /// <summary>What a city's sky does at one moment, for texts, bots and the original client's WeatherType.</summary>
    public enum WeatherState
    {
        Clear = 0,
        Cloudy = 1,
        /// <summary>Clouds gather: rain starts soon.</summary>
        Gathering = 2,
        Drizzle = 3,
        Rain = 4,
        HeavyRain = 5,
        Thunderstorm = 6,
        /// <summary>The rain is over, the clouds break up.</summary>
        Clearing = 7,
        Mist = 8,
    }

    /// <summary>
    /// One spell of weather over a city. Start and End (seconds) bound the rain itself; the clouds gather before it and break up
    /// after it. Of a cloud or mist spell they bound the whole spell.
    /// </summary>
    public readonly struct WeatherSpell
    {
        public WeatherSpell(WeatherKind kind, float peak, double start, double end, int seed)
        {
            Kind = kind;
            Peak = peak;
            Start = start;
            End = end;
            Seed = seed;
        }

        public WeatherKind Kind { get; }

        /// <summary>Strength 0..1 of the rain, the clouds or the mist.</summary>
        public float Peak { get; }

        public double Start { get; }

        public double End { get; }

        public int Seed { get; }

        public bool Wet => Kind >= WeatherKind.Drizzle && Kind <= WeatherKind.Thunderstorm;

        public WeatherSpell Shift(double seconds) => new WeatherSpell(Kind, Peak, Start + seconds, End + seconds, Seed);

        /// <summary>The same clouds without the rain (the sea in front of a rainy city, Athens in the holiday snow).</summary>
        public WeatherSpell Dry() => !Wet ? this
            : new WeatherSpell(WeatherKind.Clouds, WeatherSpells.CloudsOf(Kind), Start - WeatherSpells.GatherSeconds, End + WeatherSpells.ClearSeconds, Seed);
    }

    /// <summary>The weather at one moment, every value 0..1 and without jumps.</summary>
    public struct WeatherNow
    {
        public float Clouds;
        /// <summary>Drizzle up to .25, rain about .5, heavy rain and thunderstorms from .7.</summary>
        public float Rain;
        /// <summary>A thunderstorm is over the city (0 none; rises as it draws near).</summary>
        public float Thunder;
        public float Mist;
        public float Wind;
        /// <summary>Wet ground: rises in the rain, dries for DrySeconds after it.</summary>
        public float Wet;
        /// <summary>Seconds until rain starts, 0 while it rains, -1 when none is near.</summary>
        public float RainIn;
        public WeatherState State;
    }

    /// <summary>One lightning stroke of a thunderstorm; the same for every player in the city.</summary>
    public readonly struct LightningStroke
    {
        public LightningStroke(double at, float metres, float bearing, int seed)
        {
            At = at;
            Metres = metres;
            Bearing = bearing;
            Seed = seed;
        }

        /// <summary>When it flashes (seconds, on the spell's clock).</summary>
        public double At { get; }

        public float Metres { get; }

        /// <summary>Direction from the town in degrees (0 = +Z, 90 = +X).</summary>
        public float Bearing { get; }

        public int Seed { get; }

        /// <summary>Seconds from the flash to the thunder (sound travels 340 m a second).</summary>
        public float ThunderDelay => Metres / 340f;
    }

    /// <summary>
    /// The weather of a city as the server hands it out (scene property CityWeather): a few spells with their times relative to
    /// the moment of sending. Server, client and bots work out the same curve from them (docs/city-weather.md).
    /// </summary>
    public static class WeatherSpells
    {
        public const float GatherSeconds = 110f, ClearSeconds = 170f, DrySeconds = 480f, WarningSeconds = 90f;

        /// <summary>From which rain strength everybody treats it as rain (RainAmount of the client's CityWeather uses the same).</summary>
        public const float RainsFrom = 0.12f, HeavyFrom = 0.6f;

        /// <summary>The property holds at most this many spells (a short string of 255 letters).</summary>
        public const int Most = 6;

        private const string Version = "1";

        public static float CloudsOf(WeatherKind kind) => kind switch
        {
            WeatherKind.Drizzle => 0.65f,
            WeatherKind.Rain => 0.82f,
            WeatherKind.HeavyRain => 0.95f,
            WeatherKind.Thunderstorm => 1f,
            _ => 0f,
        };

        /// <summary>"1;kind,peak %,start,end,seed;..." with the times in tenths of a second from <paramref name="now"/>.</summary>
        public static string Write(IEnumerable<WeatherSpell> spells, double now)
        {
            var text = new StringBuilder(Version);
            int count = 0;
            foreach (WeatherSpell s in spells)
            {
                if (count++ >= Most) break;
                text.Append(';').Append((int)s.Kind).Append(',').Append((int)Math.Round(s.Peak * 100f))
                    .Append(',').Append(Tenths(s.Start - now)).Append(',').Append(Tenths(s.End - now)).Append(',').Append(s.Seed.ToString(CultureInfo.InvariantCulture));
            }
            return text.ToString();
        }

        private static string Tenths(double seconds) => ((long)Math.Round(Math.Max(-9e6, Math.Min(9e6, seconds)) * 10.0)).ToString(CultureInfo.InvariantCulture);

        /// <summary>Reads the property; the times come back as seconds from the moment it was sent. Null: no city weather here
        /// (empty text, an unknown version or a broken one).</summary>
        public static List<WeatherSpell>? Read(string? text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string[] parts = text!.Split(';');
            if (parts[0] != Version) return null;
            var spells = new List<WeatherSpell>();
            for (int i = 1; i < parts.Length; i++)
            {
                string[] f = parts[i].Split(',');
                if (f.Length < 5 || !int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int kind) || kind < 0 || kind > (int)WeatherKind.Mist
                    || !int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int peak)
                    || !long.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long start)
                    || !long.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out long end)
                    || !int.TryParse(f[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int seed)) return null;
                spells.Add(new WeatherSpell((WeatherKind)kind, Math.Max(0, Math.Min(100, peak)) / 100f, start / 10.0, end / 10.0, seed));
            }
            return spells;
        }

        public static WeatherNow At(IReadOnlyList<WeatherSpell> spells, double t)
        {
            var now = new WeatherNow { RainIn = -1f };
            bool gathering = false, clearing = false;
            for (int i = 0; i < spells.Count; i++)
            {
                WeatherSpell s = spells[i];
                if (s.End <= s.Start) continue;
                if (!s.Wet)
                {
                    float value = s.Peak * Edge(t - s.Start, s.End - t, Math.Min(120.0, (s.End - s.Start) * 0.35));
                    if (s.Kind == WeatherKind.Mist) now.Mist = Math.Max(now.Mist, value);
                    else now.Clouds = Math.Max(now.Clouds, value);
                    continue;
                }
                float clouds = CloudsOf(s.Kind) * Smooth((t - (s.Start - GatherSeconds)) / GatherSeconds) * Smooth((s.End + ClearSeconds - t) / ClearSeconds);
                now.Clouds = Math.Max(now.Clouds, clouds);
                float rain = RainOf(s, t);
                now.Rain = Math.Max(now.Rain, rain);
                now.Wet = Math.Max(now.Wet, WetOf(s, t));
                float wind = s.Kind == WeatherKind.Thunderstorm ? 1f : s.Kind == WeatherKind.HeavyRain ? 0.7f : s.Kind == WeatherKind.Rain ? 0.35f : 0.1f;
                now.Wind = Math.Max(now.Wind, wind * Smooth((t - (s.Start - 40)) / 60) * Smooth((s.End + 60 - t) / 90));
                if (s.Kind == WeatherKind.Thunderstorm)
                    now.Thunder = Math.Max(now.Thunder, Smooth((t - (s.Start - 45)) / 60) * Smooth((s.End + 45 - t) / 60));
                double until = s.Start - t;
                if (until > 0 && until <= WarningSeconds && (now.RainIn < 0 || until < now.RainIn)) now.RainIn = (float)until;
                if (until > 0 && until <= GatherSeconds) gathering = true;
                if (t >= s.End && t < s.End + ClearSeconds) clearing = true;
            }
            if (now.Rain > 0f) now.RainIn = 0f;
            // the mist does not stand in the rain, and the sun does not break through it
            now.Mist *= 1f - Math.Min(1f, now.Rain * 4f);
            now.State = now.Rain > 0.02f
                ? now.Thunder > 0.5f ? WeatherState.Thunderstorm : now.Rain < 0.3f ? WeatherState.Drizzle : now.Rain < 0.7f ? WeatherState.Rain : WeatherState.HeavyRain
                : gathering ? WeatherState.Gathering
                : clearing ? WeatherState.Clearing
                : now.Mist > 0.25f ? WeatherState.Mist
                : now.Clouds > 0.3f ? WeatherState.Cloudy
                : WeatherState.Clear;
            return now;
        }

        /// <summary>The WeatherType of the original client: 3 sunny, 4 cloudy, 5 heavy cloud (it draws no rain).</summary>
        public static int OriginalType(in WeatherNow now) => now.Rain >= 0.7f || now.Thunder > 0.5f ? 5 : now.Rain > 0.02f || now.Clouds > 0.45f ? 4 : 3;

        private static float RainOf(in WeatherSpell s, double t)
        {
            if (t <= s.Start || t >= s.End) return 0f;
            double length = s.End - s.Start;
            float edge = Smooth((t - s.Start) / Math.Min(70.0, length * 0.25)) * Smooth((s.End - t) / Math.Min(100.0, length * 0.3));
            // the shower breathes a little, each in its own way
            double phase = (s.Seed & 1023) * 0.0061;
            float breath = 1f - 0.14f * (float)(0.5 + 0.5 * Math.Sin(phase + (t - s.Start) * 0.071) * Math.Cos(phase * 1.7 + (t - s.Start) * 0.031));
            return s.Peak * edge * breath;
        }

        private static float WetOf(in WeatherSpell s, double t)
        {
            if (t <= s.Start) return 0f;
            float cap = s.Kind == WeatherKind.Drizzle ? 0.5f : s.Kind == WeatherKind.Rain ? 0.85f : 1f;
            float soaked = cap * Smooth((Math.Min(t, s.End) - s.Start) / 130.0);
            return t <= s.End ? soaked : soaked * (float)Math.Max(0.0, 1.0 - (t - s.End) / (DrySeconds * cap));
        }

        /// <summary>
        /// The strokes that flash in (from, to]. A storm draws near, stands over the town in the middle and moves off: the first
        /// and last strokes are 5-7 km away, the nearest some hundred metres.
        /// </summary>
        public static IEnumerable<LightningStroke> Strokes(IReadOnlyList<WeatherSpell> spells, double from, double to)
        {
            for (int i = 0; i < spells.Count; i++)
            {
                WeatherSpell s = spells[i];
                if (s.Kind != WeatherKind.Thunderstorm || to < s.Start - 40 || from > s.End + 40) continue;
                double at = s.Start - 40;
                for (int n = 0; at < s.End + 40 && n < 4000; n++)
                {
                    ulong h = Hash((ulong)(uint)s.Seed, (ulong)n, 77);
                    double x = Math.Min(1.0, Math.Abs(2.0 * (at - s.Start) / (s.End - s.Start) - 1.0)); // 0 in the middle, 1 at the ends
                    float metres = (float)(450.0 + 5200.0 * x * x + 1500.0 * Unit(h));
                    if (at > from && at <= to) yield return new LightningStroke(at, metres, (float)(360.0 * Unit(Hash(h, 1, 0))), (int)(h & 0x7fffffff));
                    at += 9.0 + 17.0 * Unit(Hash(h, 2, 0)) + 8.0 * x;
                }
            }
        }

        /// <summary>0..1..0 between two edges of the same width.</summary>
        private static float Edge(double since, double left, double width) => Smooth(since / Math.Max(1.0, width)) * Smooth(left / Math.Max(1.0, width));

        private static float Smooth(double x)
        {
            if (x <= 0) return 0f;
            if (x >= 1) return 1f;
            return (float)(x * x * (3.0 - 2.0 * x));
        }

        /// <summary>A fixed hash (splitmix64): the same numbers on every machine and .NET version.</summary>
        public static ulong Hash(ulong a, ulong b, ulong c)
        {
            unchecked
            {
                ulong z = a * 0x9E3779B97F4A7C15UL ^ (b + 0xD1B54A32D192ED03UL) * 0xBF58476D1CE4E5B9UL ^ (c + 0x8CB92BA72F3D8DD7UL) * 0x94D049BB133111EBUL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        public static double Unit(ulong hash) => (hash >> 11) * (1.0 / (1UL << 53));
    }
}
