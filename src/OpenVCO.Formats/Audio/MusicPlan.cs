using System;
using System.Collections.Generic;

namespace OpenVCO.Formats.Audio
{
    /// <summary>
    /// The music of places that take turns between several tracks: the player colonies, and halls of our own. Tracks 1047 to 1052, 1004, 1015 and
    /// 1032 of 0.70 are named by none of its scenes. The files are the player's own; docs/design/music-places.md has every place, also those not built yet.
    /// </summary>
    public sealed class MusicPlan
    {
        public sealed class Track
        {
            public string File { get; }
            /// <summary>1 = as recorded. A source cannot play a file louder than it is.</summary>
            public float Gain { get; }
            public Track(string file, float gain) { File = file; Gain = gain; }
        }

        public IReadOnlyList<Track> Tracks { get; }
        /// <summary>A pause after every track, not only after each round.</summary>
        public bool RestAfterEach { get; }

        public MusicPlan(bool restAfterEach, params Track[] tracks) { RestAfterEach = restAfterEach; Tracks = tracks; }

        /// <summary>The tracks, none louder than that (MusicLevel: Room for a hall, a little below its city outside; Peace for a colony).</summary>
        public static MusicPlan At(float loudness, bool restAfterEach, params int[] tracks)
        {
            var list = new Track[tracks.Length];
            for (int i = 0; i < tracks.Length; i++) list[i] = new Track(tracks[i] + "_1.ogg", MusicLevel.Gain(tracks[i] + "_1.ogg", loudness));
            return new MusicPlan(restAfterEach, list);
        }

        static readonly Dictionary<int, MusicPlan> Places = Known();

        static Dictionary<int, MusicPlan> Known()
        {
            var d = new Dictionary<int, MusicPlan>
            {
                [1990001] = At(MusicLevel.Room, false, 1049, 1004), // East India House, London
                [1990002] = At(MusicLevel.Room, false, 1051, 1047), // Astrolabe Society House, Lisbon
                [1990003] = At(MusicLevel.Room, false, 1050, 1048), // House of the Black Pennant, Genoa
            };
            // the player colonies of styles 1 to 3 (owner's decision, 2026-12-26); 1704001-4 keep their 1011
            var colony = At(MusicLevel.Peace, false, 1046, 1047, 1052);
            for (int style = 1701; style <= 1703; style++)
                for (int n = 1; n <= 4; n++) d[style * 1000 + n] = colony;
            return d;
        }

        /// <summary>The plan of a scene; null = its one track loops, as everywhere in 0.70.</summary>
        public static MusicPlan? For(int scene) => Places.TryGetValue(scene, out MusicPlan? plan) ? plan : null;
    }

    /// <summary>Whose turn it is. No track follows itself without a pause, and after each round there are one to three quiet minutes.</summary>
    public sealed class MusicTurn
    {
        public const double ShortestRest = 60, LongestRest = 180;

        readonly MusicPlan _plan;
        readonly Func<double> _random;
        readonly HashSet<string> _missing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int _at, _played;
        double _quietUntil = double.MinValue;

        public MusicTurn(MusicPlan plan, Func<double> random)
        {
            _plan = plan;
            _random = random;
            _at = Math.Min(plan.Tracks.Count - 1, (int)(random() * plan.Tracks.Count));
        }

        /// <summary>The track to be heard now; null in a pause, and when the player has none of the files.</summary>
        public MusicPlan.Track? Wanted(double now) => now < _quietUntil || _missing.Contains(_plan.Tracks[_at].File) ? null : _plan.Tracks[_at];

        /// <summary>The track has run to its end.</summary>
        public void Ended(double now)
        {
            _played++;
            if (_plan.RestAfterEach || _played >= _plan.Tracks.Count - _missing.Count)
            {
                _played = 0;
                _quietUntil = now + ShortestRest + (LongestRest - ShortestRest) * _random();
            }
            Step();
        }

        /// <summary>The player's installation does not have the file: the others play without it.</summary>
        public void Missing(string file)
        {
            if (_missing.Add(file) && string.Equals(_plan.Tracks[_at].File, file, StringComparison.OrdinalIgnoreCase)) Step();
        }

        void Step()
        {
            for (int i = 0; i < _plan.Tracks.Count; i++)
            {
                _at = (_at + 1) % _plan.Tracks.Count;
                if (!_missing.Contains(_plan.Tracks[_at].File)) return;
            }
        }
    }
}
