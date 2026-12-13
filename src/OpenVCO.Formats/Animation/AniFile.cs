using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Formats.Ini;

namespace OpenVCO.Formats.Animation
{
    /// <summary>How an action plays its frame range (.ani <c>type</c>).</summary>
    public enum AnimationPlayback
    {
        /// <summary>start -&gt; end (the default).</summary>
        Normal,
        /// <summary>end -&gt; start.</summary>
        Reverse,
        /// <summary>start -&gt; end -&gt; start.</summary>
        PingPong,
        /// <summary>end -&gt; start -&gt; end.</summary>
        ReversePingPong,
    }

    /// <summary>When an event fires (.ani event mode).</summary>
    public enum AnimationEventMode
    {
        /// <summary>While the action plays forward (the default, and what an unknown word means).</summary>
        Normal,
        /// <summary>In both directions.</summary>
        Always,
        /// <summary>While the action plays backward.</summary>
        Reverse,
    }

    /// <summary>A named frame range of an .an file, from an .ani text file.</summary>
    public sealed class AnimationClip
    {
        /// <summary>Most events one action keeps (the engine ignores the rest).</summary>
        public const int MaxEvents = 8;

        public string Name { get; set; } = string.Empty;
        /// <summary>First frame (inclusive).</summary>
        public int StartFrame { get; set; }
        /// <summary>Last frame (inclusive).</summary>
        public int EndFrame { get; set; }
        /// <summary><c>speed</c>: playback rate multiplier (default 1).</summary>
        public float Speed { get; set; } = 1f;
        /// <summary><c>type</c>: normal, reverse, pingpong or rpingpong (default normal; an unknown word is normal).</summary>
        public AnimationPlayback Playback { get; set; } = AnimationPlayback.Normal;
        /// <summary><c>loop</c>: true/false. A missing key loops (the engine's reading: only an explicit "false" stops at the
        /// end); an unrecognised value is false.</summary>
        public bool Loop { get; set; } = true;
        /// <summary>The <c>loop</c> key was present.</summary>
        public bool LoopSpecified { get; set; }
        /// <summary>VCO-only keys (<c>blendweight</c>, <c>fadein</c>, <c>fadeout</c>), 0 in every shipped file.</summary>
        public float BlendWeight { get; set; }
        public float FadeIn { get; set; }
        public float FadeOut { get; set; }
        /// <summary><c>event = "name", frame | N%, mode</c> lines, in file order.</summary>
        public List<AnimationEvent> Events { get; } = new List<AnimationEvent>();
        /// <summary><c>data = "key", "value"</c> user data.</summary>
        public Dictionary<string, string> Data { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Every key of the section (some clips carry extra keys).</summary>
        public IniSection? Section { get; set; }

        public int FrameCount => Math.Max(0, EndFrame - StartFrame);

        /// <summary>Playback position advance per millisecond as a share of the range (0..1 covers start..end):
        /// 0.001 * fps / (end - start) * speed. 0 for an empty range.</summary>
        public float RatePerMillisecond(float framesPerSecond)
        {
            int frames = EndFrame - StartFrame;
            return frames <= 0 ? 0f : 0.001f * framesPerSecond / frames * Speed;
        }

        /// <summary>Seconds one pass of the range takes at the given fps (a ping-pong takes two passes).</summary>
        public float PassSeconds(float framesPerSecond)
        {
            float rate = RatePerMillisecond(framesPerSecond);
            return rate <= 0f ? 0f : 0.001f / rate;
        }

        /// <summary>
        /// The frame shown after <paramref name="seconds"/> of play (fractional), following the playback type and loop flag:
        /// normal runs start-&gt;end, reverse end-&gt;start, the ping-pongs go there and back; a non-looping action holds its
        /// last frame (start for pingpong/reverse, end for normal/rpingpong).
        /// </summary>
        public float FrameAt(float seconds, float framesPerSecond)
        {
            int frames = EndFrame - StartFrame;
            if (frames <= 0) return StartFrame;
            float pass = PassSeconds(framesPerSecond);
            bool twoWay = Playback == AnimationPlayback.PingPong || Playback == AnimationPlayback.ReversePingPong;
            float cycle = twoWay ? 2f * pass : pass;
            float t = Math.Max(0f, seconds);
            if (Loop) t %= cycle;
            else if (t >= cycle) t = cycle;
            float s = t / pass;                                   // 0..1 (or 0..2 for the ping-pongs)
            float u;
            switch (Playback)
            {
                case AnimationPlayback.Reverse: u = 1f - Math.Min(1f, s); break;
                case AnimationPlayback.PingPong: u = s <= 1f ? s : 2f - s; break;
                case AnimationPlayback.ReversePingPong: u = s <= 1f ? 1f - s : s - 1f; break;
                default: u = Math.Min(1f, s); break;
            }
            return StartFrame + u * frames;
        }

        /// <summary>True when the playback direction at this moment is backwards (for event mode filtering).</summary>
        public bool IsReversedAt(float seconds, float framesPerSecond)
        {
            float pass = PassSeconds(framesPerSecond);
            if (pass <= 0f) return false;
            bool twoWay = Playback == AnimationPlayback.PingPong || Playback == AnimationPlayback.ReversePingPong;
            float t = Math.Max(0f, seconds);
            if (Loop) t %= twoWay ? 2f * pass : pass;
            bool second = twoWay && t >= pass;
            switch (Playback)
            {
                case AnimationPlayback.Reverse: return true;
                case AnimationPlayback.PingPong: return second;
                case AnimationPlayback.ReversePingPong: return !second;
                default: return false;
            }
        }

        public override string ToString() => $"{Name} [{StartFrame}..{EndFrame}] x{Speed.ToString(CultureInfo.InvariantCulture)} {Playback}{(Loop ? " loop" : "")}";
    }

    public sealed class AnimationEvent
    {
        public string Name { get; set; } = string.Empty;
        /// <summary>Frame as written (for a percentage, the resolved absolute frame).</summary>
        public int Frame { get; set; }
        /// <summary>The time was written as a percentage of the range (<c>N%</c>).</summary>
        public bool IsPercent { get; set; }
        /// <summary>The percentage when <see cref="IsPercent"/>.</summary>
        public float Percent { get; set; }
        /// <summary>The mode word as written (e.g. "normal").</summary>
        public string Mode { get; set; } = string.Empty;
        /// <summary>Typed mode: always / normal / reverse (anything else, e.g. the typo "mormal", reads as normal).</summary>
        public AnimationEventMode EventMode { get; set; } = AnimationEventMode.Normal;
        public string Raw { get; set; } = string.Empty;

        /// <summary>The event frame clamped into the action's range (the engine clamps event times).</summary>
        public int ClampedFrame(AnimationClip clip) => Math.Max(clip.StartFrame, Math.Min(clip.EndFrame, Frame));

        /// <summary>Fires for the given playback direction.</summary>
        public bool FiresWhen(bool reversed) =>
            EventMode == AnimationEventMode.Always || (EventMode == AnimationEventMode.Reverse) == reversed;
    }

    /// <summary>
    /// .ani: INI text. Global <c>animation = file.an</c>, then one <c>[clip]</c> section per action with
    /// <c>start_time</c>/<c>end_time</c> frame numbers, optional <c>speed</c>, <c>type</c>, <c>loop</c>, <c>data</c> and
    /// <c>event = "sound or effect", frame, normal</c> lines (docs/formats.md ".ani", "Storm behaviour").
    /// </summary>
    public sealed class AniFile
    {
        public string AnimationFile { get; set; } = string.Empty;
        public List<AnimationClip> Clips { get; } = new List<AnimationClip>();

        public AnimationClip? Find(string name)
        {
            foreach (var clip in Clips)
                if (string.Equals(clip.Name, name, StringComparison.OrdinalIgnoreCase)) return clip;
            return null;
        }

        public static AniFile Load(string path) => Parse(IniFile.Load(path));

        public static AniFile Parse(IniFile ini)
        {
            var ani = new AniFile { AnimationFile = ini.Global.Get("animation") ?? string.Empty };
            for (int i = 1; i < ini.Sections.Count; i++)
            {
                var section = ini.Sections[i];
                var clip = new AnimationClip
                {
                    Name = section.Name,
                    StartFrame = section.GetInt("start_time", 0),
                    EndFrame = section.GetInt("end_time", 0),
                    Speed = section.GetFloat("speed", 1f),
                    Playback = ParsePlayback(section.Get("type")),
                    BlendWeight = section.GetFloat("blendweight", 0f),
                    FadeIn = section.GetFloat("fadein", 0f),
                    FadeOut = section.GetFloat("fadeout", 0f),
                    Section = section,
                };
                string? loop = section.Get("loop");
                if (loop != null)
                {
                    clip.LoopSpecified = true;
                    clip.Loop = string.Equals(loop.Trim(), "true", StringComparison.OrdinalIgnoreCase);
                }
                foreach (string raw in section.GetAll("event")) clip.Events.Add(ParseEvent(raw, clip));
                foreach (string raw in section.GetAll("data"))
                {
                    var parts = raw.Split(',');
                    if (parts.Length >= 2) clip.Data[IniFile.Unquote(parts[0])] = IniFile.Unquote(string.Join(",", parts, 1, parts.Length - 1));
                }
                ani.Clips.Add(clip);
            }
            return ani;
        }

        public static AnimationPlayback ParsePlayback(string? text)
        {
            switch ((text ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "reverse": return AnimationPlayback.Reverse;
                case "pingpong": return AnimationPlayback.PingPong;
                case "rpingpong": return AnimationPlayback.ReversePingPong;
                default: return AnimationPlayback.Normal;
            }
        }

        private static AnimationEvent ParseEvent(string raw, AnimationClip clip)
        {
            var evt = new AnimationEvent { Raw = raw };
            string rest = raw.Trim();
            if (rest.StartsWith("\"", StringComparison.Ordinal))
            {
                int close = rest.IndexOf('"', 1);
                if (close > 0)
                {
                    evt.Name = rest.Substring(1, close - 1);
                    rest = rest.Substring(close + 1);
                }
            }
            var parts = rest.Split(',');
            int at = string.IsNullOrEmpty(evt.Name) ? 0 : 1;
            if (string.IsNullOrEmpty(evt.Name) && parts.Length > 0) evt.Name = parts[0].Trim();
            if (parts.Length > at)
            {
                string time = parts[at].Trim();
                if (time.EndsWith("%", StringComparison.Ordinal) && IniFile.TryParseFloat(time.Substring(0, time.Length - 1), out float percent))
                {
                    evt.IsPercent = true;
                    evt.Percent = Math.Max(0f, Math.Min(100f, percent));
                    evt.Frame = (int)Math.Round(clip.StartFrame + 0.01f * evt.Percent * (clip.EndFrame - clip.StartFrame));
                }
                else if (IniFile.TryParseInt(time, out int frame)) evt.Frame = frame;
            }
            if (parts.Length > at + 1) evt.Mode = parts[at + 1].Trim();
            string mode = evt.Mode.ToLowerInvariant();
            evt.EventMode = mode.StartsWith("always", StringComparison.Ordinal) ? AnimationEventMode.Always
                : mode.StartsWith("reverse", StringComparison.Ordinal) ? AnimationEventMode.Reverse
                : AnimationEventMode.Normal;
            return evt;
        }
    }
}
