using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Formats.Misc;

namespace OpenVCO.Formats.Audio
{
    /// <summary>Whose voice a model needs. None: a child, a soldier, a monk, or a look nobody has put in a list: silent.</summary>
    public enum VoiceBody { None, Woman, Man, OldWoman, OldMan }

    /// <summary>Why somebody makes a sound (docs/voices.md).</summary>
    public enum VoiceMoment { Greeting, Talking, Passing, Tired, Wet, Drunk, Beggar, Farewell }

    /// <summary>One recorded clip: a row of voices.csv.</summary>
    public sealed class VoiceClip
    {
        /// <summary>File name in the voices folder.</summary>
        public string File = "";
        /// <summary>One of <see cref="VoiceBook.Kinds"/>.</summary>
        public string Kind = "";
        /// <summary>"woman", "man" or "both"; anything else is not known and never plays.</summary>
        public string Sex = "";
        /// <summary>"adult", "old" or "any".</summary>
        public string Age = "adult";
        /// <summary>The language of a spoken clip ("en"); "" = no words, fits every culture. A sigh or yawn that may hold a word has one too.</summary>
        public string Tongue = "";
        /// <summary>The speaker: a person of the game keeps to one of them.</summary>
        public string Voice = "";
        public string Author = "", Page = "", Licence = "";
        /// <summary>The "author" of the phrases a computer speaks; players are told so.</summary>
        public const string Machine = "VoxCPM2";
        public bool Generated => Author == Machine;
        /// <summary>The day a person read the licence on the page; a clip without it is not shipped.</summary>
        public string Confirmed = "";
        /// <summary>dB the clip is turned down by (never up), so that all voices are heard equally loud; 0 when the row says nothing.</summary>
        public float Gain;
        /// <summary>The same as a factor for the volume.</summary>
        public float Volume => (float)Math.Pow(10, Gain / 20);

        public bool Fits(VoiceBody body)
        {
            bool woman = body == VoiceBody.Woman || body == VoiceBody.OldWoman, old = body == VoiceBody.OldWoman || body == VoiceBody.OldMan;
            return body != VoiceBody.None && (Sex == "both" || Sex == (woman ? "woman" : "man")) && (Age == "any" || Age == (old ? "old" : "adult"));
        }
    }

    /// <summary>voices.csv (docs/voices.md): file, kind, sex, age, tongue, voice, author, page, licence, confirmed, gain. Players may add rows of their own.</summary>
    public static class VoiceBook
    {
        public const string FileName = "voices.csv";
        /// <summary>Sounds without words.</summary>
        public static readonly string[] Wordless = { "laugh", "sigh", "grumble", "hmm", "yawn", "cough" };
        /// <summary>
        /// Spoken phrases; morning, afternoon and evening only at that time of day, welcome only from who sells, fair ("a fine day") and
        /// heat only when the weather is so, bye only as a conversation ends. "yes" answers a call, "careful" is for a passer-by.
        /// </summary>
        public static readonly string[] Spoken = { "hello", "welcome", "morning", "afternoon", "evening", "yes", "news", "careful", "fair", "heat", "bye" };
        public static IEnumerable<string> Kinds => Wordless.Concat(Spoken);

        /// <summary>The usable rows: a known kind, words only with their language, no path in the file name.</summary>
        public static List<VoiceClip> Parse(string text)
        {
            var clips = new List<VoiceClip>();
            List<List<string>> records = NpcNameTable.Records(text);
            if (records.Count == 0) return clips;
            List<string> header = records[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
            foreach (List<string> r in records.Skip(1))
            {
                string Cell(string name) { int i = header.IndexOf(name); return i >= 0 && i < r.Count ? r[i].Trim() : ""; }
                var c = new VoiceClip
                {
                    File = Cell("file"), Kind = Cell("kind").ToLowerInvariant(), Sex = Cell("sex").ToLowerInvariant(), Age = Cell("age").ToLowerInvariant(),
                    Tongue = Cell("tongue").ToLowerInvariant(), Voice = Cell("voice"), Author = Cell("author"), Page = Cell("page"), Licence = Cell("licence"), Confirmed = Cell("confirmed"),
                };
                if (float.TryParse(Cell("gain"), NumberStyles.Float, CultureInfo.InvariantCulture, out float gain)) c.Gain = Math.Max(-24f, Math.Min(0f, gain));
                if (c.Age.Length == 0) c.Age = "adult";
                if (c.Voice.Length == 0) c.Voice = c.File;
                if (c.File.Length == 0 || c.File.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || !Kinds.Contains(c.Kind)) continue;
                if (Spoken.Contains(c.Kind) && c.Tongue.Length == 0) continue;
                clips.Add(c);
            }
            return clips;
        }
    }

    /// <summary>
    /// Whose voice the 0.70 people have, by model: each portrait looked at. The texture variants 3206xxx and 3207xxx are the people of
    /// 3205xxx. Children, soldiers and the men of faith are in no list.
    /// </summary>
    public static class VoicePeople
    {
        static readonly HashSet<int> Women = new HashSet<int>
        {
            3201002, 3201004, 3201007, 3201008, 3201026, 3201027, 3201030, 3201037, 3201038, 3201039, 3201040, 3201041, 3201042, 3201066, 3201075, 3201076,
            3202004, 3202006, 3202013, 3202019, 3202024, 3202025, 3202026, 3202032, 3202033, 3202034, 3202037, 3202040, 3202041,
            3203004, 3205005, 3205012, 3205013, 3205031, 3205045, 3205106, 3205107,
        };
        static readonly HashSet<int> OldWomen = new HashSet<int> { 3201065, 3205030 };
        static readonly HashSet<int> Men = new HashSet<int>
        {
            3201003, 3201005, 3201006, 3201013, 3201014, 3201016, 3201019, 3201020, 3201023, 3201032, 3201048, 3201053, 3201054,
            3201062, 3201063, 3201064, 3201070, 3201071, 3201072, 3201073, 3201074, 3201077, 3201078, 3201079, 3201080, 3201081, 3201082, 3201083, 3201084,
            3202003, 3202005, 3202008, 3202009, 3202011, 3202012, 3202021, 3202022, 3202023, 3202027, 3202028, 3202029, 3202030, 3202031, 3202042, 3202043, 3202044,
            3203001, 3203002, 3203003, 3203006, 3203007, 3203008, 3203009, 3203011, 3203012, 3203015,
            3205001, 3205002, 3205003, 3205006, 3205007, 3205009, 3205010, 3205011, 3205014, 3205017, 3205018, 3205020, 3205022, 3205023, 3205029,
            3205035, 3205036, 3205037, 3205039, 3205043, 3205044, 3205088, 3205103, 3205125, 3205126, 3205127, 3205136,
        };
        static readonly HashSet<int> OldMen = new HashSet<int> { 3201012, 3201015, 3201069, 3202001, 3202020, 3202038, 3202039, 3205087 };

        /// <summary>
        /// Who is silent in the street but greets in a talk: officers and captains, officials, men of faith, and the people of 0.70 who
        /// exist once (Shakespeare, Elizabeth). Not the boy 3201057.
        /// </summary>
        static readonly HashSet<int> TalkWomen = new HashSet<int> { 3201018, 3201100, 3205008 };
        static readonly HashSet<int> TalkOldMen = new HashSet<int> { 3201001, 3201021, 3201031, 3205016 };
        static readonly HashSet<int> TalkMen = new HashSet<int>
        {
            3201011, 3201017, 3201022, 3201025, 3201028, 3201029, 3201033, 3201035, 3201036, 3201043, 3201045, 3201046, 3201047, 3201050, 3201051, 3201055, 3201056, 3201099, 3201110,
            3202014, 3202015, 3202017, 3205004, 3205019, 3205021, 3205025, 3205026, 3205027, 3205028, 3205034, 3205038, 3205040, 3205086, 3205102, 3205104, 3205105,
            3205132, 3205133, 3205134, 3205135, 3212009,
        };

        /// <summary>The voice of an NPC the player talks with; <see cref="Of"/> is for people nobody has spoken to.</summary>
        public static VoiceBody InTalk(int model)
        {
            VoiceBody body = Of(model);
            if (body != VoiceBody.None) return body;
            if (model / 1000 == 3206 || model / 1000 == 3207) model = 3205000 + model % 1000;
            return TalkMen.Contains(model) ? VoiceBody.Man : TalkOldMen.Contains(model) ? VoiceBody.OldMan : TalkWomen.Contains(model) ? VoiceBody.Woman : VoiceBody.None;
        }

        public static VoiceBody Of(int model)
        {
            if (model / 1000 == 3206 || model / 1000 == 3207) model = 3205000 + model % 1000;
            return Women.Contains(model) ? VoiceBody.Woman : Men.Contains(model) ? VoiceBody.Man : OldMen.Contains(model) ? VoiceBody.OldMan
                : OldWomen.Contains(model) ? VoiceBody.OldWoman : VoiceBody.None;
        }
    }

    /// <summary>
    /// Who may be heard, when, and with which clip. One voice at a time; a long pause between two sounds nobody asked for and a longer one
    /// for each person; never the same clip twice in a row; coughs, sighs and yawns seldom, so that a town does not sound like a sick ward.
    /// Times are seconds of any steady clock.
    /// </summary>
    public sealed class VoiceDirector
    {
        /// <summary>Between two sounds of passers-by, and before the same passer-by is heard again.</summary>
        public const double PassingPause = 22, PersonPause = 300;
        /// <summary>Before somebody who is spoken to again makes another sound, and between two sounds of the same tiresome kind (cough, sigh, yawn) in a town.</summary>
        public const double AnswerPause = 45, KindPause = 100;
        /// <summary>Before the same clip is heard again, unasked or as an answer: rather nobody than the same laugh all over the town.</summary>
        public const double ClipPause = 240, ClipAnswerPause = 120;
        /// <summary>
        /// There are few recordings of men without words: twice the pause for each of them, and this long between two men passing by. Not for
        /// a man who has words in his language.
        /// </summary>
        public const double MenPause = 75;
        /// <summary>Before the goodbye of somebody who has just greeted.</summary>
        public const double FarewellPause = 6;
        /// <summary>A beggar is heard at most this often.</summary>
        public const double BeggarPause = 900;

        static readonly Dictionary<VoiceMoment, (string Kind, int Weight)[]> Wishes = new Dictionary<VoiceMoment, (string, int)[]>
        {
            [VoiceMoment.Greeting] = new[] { ("hmm", 6), ("laugh", 2) },
            [VoiceMoment.Talking] = new[] { ("laugh", 5), ("hmm", 4), ("grumble", 1) },
            [VoiceMoment.Passing] = new[] { ("hmm", 5), ("sigh", 2), ("grumble", 1), ("cough", 1) },
            [VoiceMoment.Tired] = new[] { ("yawn", 5), ("sigh", 2), ("hmm", 2) },
            [VoiceMoment.Wet] = new[] { ("grumble", 4), ("sigh", 3), ("cough", 1) },
            [VoiceMoment.Drunk] = new[] { ("laugh", 5), ("grumble", 2), ("hmm", 2) },
            [VoiceMoment.Beggar] = new[] { ("sigh", 2), ("cough", 1) },
            [VoiceMoment.Farewell] = new (string, int)[0],
        };

        /// <summary>The words of a moment, for who speaks the language; "time" is the greeting of the hour. Hush: the share of times it is a sound without words instead.</summary>
        static readonly Dictionary<VoiceMoment, (double Hush, (string Kind, int Weight)[] Words)> Words = new Dictionary<VoiceMoment, (double, (string, int)[])>
        {
            [VoiceMoment.Greeting] = (0, new[] { ("time", 4), ("hello", 4), ("welcome", 5), ("yes", 3) }),
            [VoiceMoment.Talking] = (.4, new[] { ("news", 4), ("fair", 2), ("heat", 2) }),
            [VoiceMoment.Passing] = (.4, new[] { ("time", 3), ("hello", 2), ("careful", 2), ("fair", 2), ("heat", 2) }),
            [VoiceMoment.Farewell] = (0, new[] { ("bye", 1) }),
        };

        /// <summary>What a passer-by with neither "careful" nor "hello" says: "looking for somebody?"</summary>
        static readonly string[][] Meeting = { new[] { "yes" } };

        readonly List<VoiceClip> _clips;
        readonly Func<double> _random;
        readonly Dictionary<int, double> _heard = new Dictionary<int, double>();
        readonly Dictionary<string, double> _kinds = new Dictionary<string, double>();
        readonly Dictionary<string, double> _files = new Dictionary<string, double>();
        double _busyUntil = double.MinValue, _lastAt = double.MinValue, _manAt = double.MinValue;
        string _last = "";
        /// <summary>The voice heard now belongs to a talk; and when each NPC last spoke in one.</summary>
        bool _talk, _parting;
        readonly Dictionary<int, (double At, bool Farewell)> _talked = new Dictionary<int, (double At, bool Farewell)>();

        public VoiceDirector(IEnumerable<VoiceClip> clips, Func<double> random) { _clips = clips.ToList(); _random = random; }

        public int Clips => _clips.Count;

        /// <summary>Speech rate and height of a person's voice: up to 4 % either way, always the same for the same person.</summary>
        public static float Pitch(int person) => 0.96f + 0.08f * (Hash(person) % 1000 / 999f);

        static uint Hash(int person) { uint h = (uint)person * 2654435761u; return h ^ (h >> 15); }

        /// <summary>
        /// The clip for this person now, or null for silence. person: a number that stays the same for the same person; tongue: the language
        /// spoken by birth ("" = one we have no words for); asked: the player clicked or began a talk; seller: keeps a shop or a tavern;
        /// fair: a clear sky.
        /// </summary>
        public VoiceClip? Next(int person, VoiceBody body, VoiceMoment moment, bool asked, string tongue, float hour, double now, bool seller = false, bool fair = false)
        {
            if (body == VoiceBody.None || now < _busyUntil || !asked && now - _lastAt < PassingPause) return null;
            bool man = body == VoiceBody.Man || body == VoiceBody.OldMan;
            List<VoiceClip> mine = _clips.Where(c => c.Fits(body) && (c.Tongue.Length == 0 || c.Tongue == tongue) && (seller || c.Kind != "welcome")).ToList();
            if (mine.Count == 0) return null;
            bool scarce = man && !mine.Any(c => VoiceBook.Spoken.Contains(c.Kind));
            if (scarce && !asked && now - _manAt < MenPause) return null;
            double pause = moment == VoiceMoment.Beggar ? BeggarPause : moment == VoiceMoment.Farewell ? FarewellPause : (asked ? AnswerPause : PersonPause) * (scarce ? 2 : 1);
            if (_heard.TryGetValue(person, out double heard) && now - heard < pause) return null;
            // who speaks the language has the voice of one with words, a seller of one who bids welcome, where there is one
            string own = Own(person, mine);
            bool ownLaugh = mine.Any(c => c.Voice == own && c.Kind == "laugh");
            var has = new HashSet<string>(mine.Where(c => c.Voice == own).Select(c => c.Kind));
            mine.RemoveAll(c => c.File == _last || _files.TryGetValue(c.File, out double played) && now - played < (asked ? ClipAnswerPause : ClipPause));
            if (tongue.Length > 0 && Words.TryGetValue(moment, out var say) && !(say.Hush > 0 && _random() < say.Hush))
            {
                // words come from the person's own voice only; who has none hums like the others
                string time = hour >= 5f && hour < 12f ? "morning" : hour >= 12f && hour < 18f ? "afternoon" : "evening";
                bool sun = fair && hour >= 7f && hour < 18f;
                VoiceClip? word = Pick(say.Words.Where(w => w.Kind == "heat" ? sun && hour >= 11f : w.Kind != "fair" || sun)
                    .Select(w => (w.Weight, mine.Where(c => c.Voice == own && c.Kind == (w.Kind == "time" ? time : w.Kind)).ToList())));
                VoiceClip? Instead(string[][] groups, List<VoiceClip> from) => groups.Select(kinds => Pick(kinds.Where(k => k != "fair" || sun)
                    .Select(k => (1, from.Where(c => c.Voice == own && c.Kind == (k == "time" ? time : k)).ToList())))).FirstOrDefault(c => c != null);
                if (word == null && moment == VoiceMoment.Passing && !has.Contains("careful") && !has.Contains("hello")) word = Instead(Meeting, mine);
                if (word != null) return word;
            }
            return Pick(Wishes[moment].Select(w => (w.Weight, Fitting(mine, own, w.Kind, ownLaugh, now))));
        }

        /// <summary>Before the same NPC greets again after a greeting; and between a greeting and a goodbye, either way round.</summary>
        public const double TalkPause = 12, TalkFarewellPause = 3;

        /// <summary>
        /// What an NPC says as a talk with the player begins or ends: always words, never a hum. The owner heard no voices in 0.2.0: a second
        /// talk within 45 s was silent, a phrase used in the last two minutes gave way to a hum, and so did a language without recordings.
        /// Here a used phrase is only the second choice, and "yes?" the last. A passer-by's voice does not hold him up. He parts with a
        /// goodbye or, where his speaker has none, in silence: never with a greeting. place: see <see cref="VoiceNeighbours"/>, -1 = not known.
        /// </summary>
        public VoiceClip? Talk(int person, VoiceBody body, bool farewell, string tongue, float hour, double now, bool seller = false, int place = -1)
        {
            if (body == VoiceBody.None || tongue.Length == 0 || _talk && now < _busyUntil) return null;
            if (_talked.TryGetValue(person, out var before) && now - before.At < (farewell || before.Farewell ? TalkFarewellPause : TalkPause)) return null;
            string time = hour >= 5f && hour < 12f ? "morning" : hour >= 12f && hour < 18f ? "afternoon" : "evening";
            string own = TalkVoice(person, body, tongue, place).Voice;
            List<VoiceClip> words = _clips.Where(c => c.Voice == own && c.Tongue == tongue).ToList();
            (string Kind, int Weight)[][] wishes = farewell
                ? new[] { new[] { ("bye", 1) } }
                : new[] { new[] { (time, 4), ("hello", 4), ("welcome", 5) }, new[] { ("welcome", 1) }, new[] { ("yes", 1) } };
            foreach ((string Kind, int Weight)[] wish in wishes)
                foreach (bool fresh in new[] { true, false })
                {
                    VoiceClip? word = Pick(wish.Where(w => w.Kind != "welcome" || seller || wish.Length == 1)
                        .Select(w => (w.Weight, words.Where(c => c.Kind == w.Kind
                            && (!fresh || c.File != _last && !(_files.TryGetValue(c.File, out double played) && now - played < ClipAnswerPause))).ToList())));
                    if (word == null) continue;
                    _parting = farewell;
                    return word;
                }
            return null;
        }

        /// <summary>The pitch of the first, second and third of the neighbours who share a speaker.</summary>
        static readonly float[] Pitches = { 1f, 1.035f, 0.965f };

        /// <summary>
        /// The speaker and the pitch an NPC has in every talk, at any hour: a speaker who can greet at every hour and say goodbye, else one who
        /// can greet. The old borrow a younger voice when none of theirs can: there are no words of old women, and those of old men mostly fit
        /// one part of the day. Neighbours have different places, and so another speaker each or, if there are too few, another pitch.
        /// </summary>
        public (string Voice, float Pitch) TalkVoice(int person, VoiceBody body, string tongue, int place = -1)
        {
            VoiceBody younger = body == VoiceBody.OldMan ? VoiceBody.Man : body == VoiceBody.OldWoman ? VoiceBody.Woman : body;
            List<string> Speakers(VoiceBody b, bool greets, bool parts) => _clips.Where(c => c.Fits(b) && c.Tongue == tongue && VoiceBook.Spoken.Contains(c.Kind))
                .GroupBy(c => c.Voice).Where(g => (!greets || g.Any(c => c.Kind is "hello" or "welcome")) && (!parts || g.Any(c => c.Kind == "bye")))
                .Select(g => g.Key).OrderBy(v => v, StringComparer.Ordinal).ToList();
            foreach ((bool greets, bool parts) in new[] { (true, true), (true, false), (false, false) })
                foreach (VoiceBody b in new[] { body, younger })
                {
                    List<string> voices = Speakers(b, greets, parts);
                    if (voices.Count == 0) continue;
                    return place < 0 ? (voices[(int)(Hash(person) % (uint)voices.Count)], Pitch(person)) : (voices[place % voices.Count], Pitches[place / voices.Count % Pitches.Length]);
                }
            return ("", 1f);
        }

        /// <summary>The speaker a person keeps to: one with words where there is one, for a seller one who bids welcome.</summary>
        static string Own(int person, List<VoiceClip> mine)
        {
            List<VoiceClip> able = mine.Where(c => c.Kind == "welcome").ToList();
            if (able.Count == 0) able = mine.Where(c => VoiceBook.Spoken.Contains(c.Kind)).ToList();
            List<string> voices = (able.Count > 0 ? able : mine).Select(c => c.Voice).Distinct().OrderBy(v => v, StringComparer.Ordinal).ToList();
            return voices.Count == 0 ? "" : voices[(int)(Hash(person) % (uint)voices.Count)];
        }

        /// <summary>A clip of one of the kinds that have any, by weight.</summary>
        VoiceClip? Pick(IEnumerable<(int Weight, List<VoiceClip> Fit)> all)
        {
            var wishes = all.Where(w => w.Fit.Count > 0).ToList();
            int roll = Roll(wishes.Sum(w => w.Weight));
            foreach ((int weight, List<VoiceClip> fit) in wishes)
            {
                if (roll < weight) return fit[Roll(fit.Count)];
                roll -= weight;
            }
            return null;
        }

        /// <summary>The own voice's clips of a kind; another's cough or sigh of the same sex is as good, but not one with words in it, and a laugh is known again.</summary>
        List<VoiceClip> Fitting(List<VoiceClip> mine, string own, string kind, bool ownLaugh, double now)
        {
            if (kind is "cough" or "sigh" or "yawn" && _kinds.TryGetValue(kind, out double at) && now - at < KindPause) return new List<VoiceClip>();
            List<VoiceClip> all = mine.Where(c => c.Kind == kind).ToList(), fit = all.Where(c => c.Voice == own).ToList();
            return fit.Count > 0 || kind == "laugh" && ownLaugh ? fit : all.Where(c => !c.Generated).ToList();
        }

        int Roll(int n) => n <= 1 ? 0 : Math.Min(n - 1, (int)(_random() * n));

        /// <summary>The clip is being played, for so many seconds.</summary>
        public void Began(int person, VoiceClip clip, double now, double seconds, bool talk = false)
        {
            _talk = talk;
            if (talk) _talked[person] = (now, _parting);
            _heard[person] = _lastAt = _kinds[clip.Kind] = _files[clip.File] = now;
            if (clip.Sex == "man") _manAt = now;
            _busyUntil = now + seconds + 0.5;
            _last = clip.File;
        }

        /// <summary>Another scene: other people (the last clip and the pauses of the town stay).</summary>
        public void Forget() { _heard.Clear(); _talked.Clear(); }
    }

    /// <summary>
    /// Gives NPCs who stand near each other different places, so that they do not all speak with one voice (VoiceDirector.TalkVoice). It
    /// depends only on who stands where, so everybody keeps his voice.
    /// </summary>
    public static class VoiceNeighbours
    {
        /// <summary>So near (m) two voices must differ; and how many places there are: two speakers of a sex in most languages, three pitches each.</summary>
        public const float Reach = 30f;
        public const int Count = 6;

        /// <summary>The place of each person; only those of the same group (language and sex) are kept apart.</summary>
        public static Dictionary<int, int> Places(IEnumerable<(int Id, string Group, float X, float Z)> people)
        {
            var places = new Dictionary<int, int>();
            foreach (var group in people.GroupBy(p => p.Group))
            {
                var done = new List<(float X, float Z, int Place)>();
                foreach (var p in group.OrderBy(p => p.Id))
                {
                    var nearest = Enumerable.Repeat(float.MaxValue, Count).ToArray();
                    foreach (var o in done) nearest[o.Place] = Math.Min(nearest[o.Place], (o.X - p.X) * (o.X - p.X) + (o.Z - p.Z) * (o.Z - p.Z));
                    // the first place nobody near has; in a crowd that of whoever is farthest off
                    int place = Array.FindIndex(nearest, d => d > Reach * Reach);
                    if (place < 0) place = Array.IndexOf(nearest, nearest.Max());
                    places[p.Id] = place;
                    done.Add((p.X, p.Z, place));
                }
            }
            return places;
        }
    }
}
