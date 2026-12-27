using System;

namespace OpenVCO.Formats.Audio
{
    /// <summary>
    /// How loud the music plays behind the slider (owner, 2026-12-26: "the music should just be more quiet all the time"). The tracks of 0.70 lie
    /// between -8 and -37 LUFS: Quanzhou and London played 15 dB louder than Athens, whose music he found good and which lies just under
    /// the street there (-25). So each kind of place has one loudness, and every louder track is brought down to it by a constant gain.
    /// A quieter one stays as it is, for a source cannot play a file louder than it was recorded. The files are the player's own, untouched.
    /// </summary>
    public static class MusicLevel
    {
        /// <summary>LUFS at full slider: the peace music of towns, land and sea; a fight; the front end; a room of our own.</summary>
        public const float Peace = -28f, Battle = -23f, Login = -25f, Room = -30f;

        /// <summary>The gain (0 to 1) that brings a track such as "1023_1.ogg" down to that loudness.</summary>
        public static float Gain(string? file, float loudness) => (float)Math.Min(1, Math.Pow(10, (loudness - TalkDip.LoudnessOf(file)) / 20));
    }
}
