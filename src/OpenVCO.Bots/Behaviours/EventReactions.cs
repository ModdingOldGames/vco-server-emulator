using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Client.World;

// Event reactions, the bot's diary and bots talking among themselves (docs/bots.md "Interactivity").
namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// The action codes behind the wire action index of 0x11 PlayAction: ActGroup.ini [prior] of the 0.70 install (index ->
    /// code: 216 wave, 220 bow, 301 pick up / fish, 302 gather, 303 plant, 401 sit down ...). Empty without the install.
    /// </summary>
    public static class ActionCodes
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, List<string>> Cache = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        public static string CodeOf(string? clientPath, int index)
        {
            List<string> codes = Load(clientPath);
            return index >= 0 && index < codes.Count ? codes[index] : "";
        }

        public static List<string> Load(string? clientPath)
        {
            string root = clientPath ?? "";
            lock (Sync)
            {
                if (Cache.TryGetValue(root, out List<string>? cached)) return cached;
                var codes = new List<string>();
                try
                {
                    string ini = Path.Combine(root, "resource", "ini");
                    string? path = root.Length > 0 && Directory.Exists(ini)
                        ? Directory.EnumerateFiles(ini).FirstOrDefault(f => string.Equals(Path.GetFileName(f), "actgroup.ini", StringComparison.OrdinalIgnoreCase))
                        : null;
                    if (path != null)
                    {
                        bool prior = false;
                        var byIndex = new SortedDictionary<int, string>();
                        foreach (string raw in File.ReadLines(path))
                        {
                            string line = raw.Split(';')[0].Trim();
                            if (line.StartsWith("[", StringComparison.Ordinal)) prior = string.Equals(line.Trim('[', ']').Trim(), "prior", StringComparison.OrdinalIgnoreCase);
                            else if (prior && line.Contains("="))
                            {
                                string[] parts = line.Split(new[] { '=' }, 2);
                                if (int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int at) && at >= 0) byIndex[at] = parts[1].Trim();
                            }
                        }
                        if (byIndex.Count > 0)
                            for (int i = 0; i <= byIndex.Keys.Max(); i++) codes.Add(byIndex.TryGetValue(i, out string? code) ? code : "");
                    }
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                }
                Cache[root] = codes;
                return codes;
            }
        }

        /// <summary>The emote a bot answers an emote with (wave for a wave, bow for a bow ...); null: none.</summary>
        public static string? Answer(string code, bool gruff)
        {
            switch (code)
            {
                case "216": case "217": case "231": return Emotes070.Wave;
                case "210": case "220": return Emotes070.Bow;
                case "208": case "236": return Emotes070.TidyHair;
                case "207": return gruff ? Emotes070.Taunt : Emotes070.ShakeHead;
                case "213": case "233": case "204": case "230": return Emotes070.Nod;
                case "215": case "245": case "214": case "234": return Emotes070.Shrug;
                default: return null;
            }
        }

        public static bool IsEmote(string code) => code.Length == 3 && code[0] == '2';

        /// <summary>Working a node: 301 pick up (fishing), 302 gather / dig, 303 plant.</summary>
        public static bool IsWork(string code) => code == "301" || code == "302" || code == "303";
    }

    /// <summary>
    /// What the bot did lately, in its own words, for small talk: kills, trade runs, crafts, finds, level-ups, voyages
    /// (written by <see cref="EventReflex"/> from its perception), plus the story lines the population host passes from the
    /// abstract tier's history (Memory <see cref="StoriesKey"/>: "kind|text").
    /// </summary>
    public static class BotDiary
    {
        public const string Key = "Social.Diary";
        /// <summary>Memory key: list of "kind|text" story lines from the abstract simulation (host-provided).</summary>
        public const string StoriesKey = "Social.Stories";

        public sealed class Entry
        {
            public string Kind { get; set; } = "";
            public string Text { get; set; } = "";
            public string Subject { get; set; } = "";
            public long Number { get; set; }
            public double At { get; set; }
            public int Told { get; set; }
        }

        public static List<Entry> Of(BotContext c)
        {
            if (!(c.Memory.TryGetValue(Key, out object? value) && value is List<Entry> list)) c.Memory[Key] = list = new List<Entry>();
            return list;
        }

        /// <summary>Adds a fact; one of the same kind and subject in the last half hour is updated instead.</summary>
        public static void Add(BotContext c, string kind, string text, string subject = "", long number = 0)
        {
            List<Entry> list = Of(c);
            Entry? same = list.LastOrDefault(e => e.Kind == kind && e.Subject == subject && c.Time - e.At < 1800);
            if (same != null) list.Remove(same);
            list.Add(new Entry { Kind = kind, Text = text, Subject = subject, Number = number, At = c.Time, Told = same?.Told ?? 0 });
            if (list.Count > 20) list.RemoveAt(0);
        }

        /// <summary>The newest fact of the last hour, null when none.</summary>
        public static string? Latest(BotContext c)
            => Of(c).Where(e => c.Time - e.At < 3600).OrderByDescending(e => e.At).Select(e => e.Text).FirstOrDefault();

        /// <summary>A story to tell: a fresh diary entry (least told first), else a line of the abstract history.</summary>
        public static (string Kind, string Text, string Subject)? Story(BotContext c)
        {
            Entry? entry = Of(c).Where(e => c.Time - e.At < 7200).OrderBy(e => e.Told).ThenByDescending(e => e.At).FirstOrDefault();
            if (entry != null && entry.Told < 2)
            {
                entry.Told++;
                return (entry.Kind, entry.Text, entry.Subject);
            }
            if (c.Memory.TryGetValue(StoriesKey, out object? value) && value is IList<string> stories && stories.Count > 0)
            {
                string line = stories[c.Random.Next(stories.Count)];
                int bar = line.IndexOf('|');
                return bar > 0 ? (line.Substring(0, bar), line.Substring(bar + 1), "") : ("", line, "");
            }
            return null;
        }
    }

    /// <summary>
    /// Bots in a gathering (LoiterBehaviour's chat circle) talk about what they did: one tells a story from its diary
    /// ("made 420 on a silk run to Venice"), another answers a few seconds later ("nice, what did silk go for?"). The board is
    /// shared by the bots of one process; lines still go through <see cref="ChatBoard"/>.
    /// </summary>
    public static class GroupTalk
    {
        private sealed class Cue
        {
            public string Teller = "";
            public string Kind = "";
            public string Subject = "";
            public DateTime At;
            public string AnsweredBy = "";
        }

        public static Func<DateTime> Clock { get; set; } = () => OpenVCO.Protocol.GameClock.UtcNow;
        private static readonly object Sync = new object();
        private static readonly Dictionary<int, Cue> Cues = new Dictionary<int, Cue>();

        public static int Told { get; private set; }
        public static int Answers { get; private set; }

        /// <summary>The bot's next line in the circle: a story when it has one, else small talk; leaves a cue for an answer.</summary>
        public static string Tell(BotContext c, int gathering)
        {
            (string Kind, string Text, string Subject)? story = BotDiary.Story(c);
            string text = story?.Text ?? Chatter.Idle(c);
            lock (Sync)
            {
                Cues[gathering] = new Cue { Teller = c.See.Name, Kind = story?.Kind ?? "", Subject = story?.Subject ?? "", At = Clock() };
                if (Cues.Count > 200) Cues.Clear();
                Told++;
            }
            return text;
        }

        /// <summary>An answer to another member's story once it is 2.5 s old (one answer per story), null when none is due.</summary>
        public static string? Answer(BotContext c, int gathering)
        {
            Cue? cue;
            DateTime now = Clock();
            lock (Sync)
            {
                if (!Cues.TryGetValue(gathering, out cue) || cue.AnsweredBy.Length > 0 || string.Equals(cue.Teller, c.See.Name, StringComparison.OrdinalIgnoreCase)) return null;
                double age = (now - cue.At).TotalSeconds;
                if (age < 2.5) return null;
                if (age > 20) return null;
                // not every story gets an answer
                cue.AnsweredBy = c.Random.NextDouble() < 0.7 ? c.See.Name : "-";
                if (cue.AnsweredBy == "-") return null;
            }
            (float x, float z) = c.See.Position;
            if (!ChatBoard.TrySpeak(c.See.Name, c.See.SceneId, x, z)) return null;
            lock (Sync) Answers++;
            string subject = cue.Subject.Length > 0 ? c.Atlas.DisplayName(cue.Subject).ToLowerInvariant() : "";
            switch (cue.Kind)
            {
                case "trade": return Voice.Pick(c, "nice profit", "not bad at all", subject.Length > 0 ? $"what does {subject} go for there?" : "what were you carrying?", "i lost money on my last run lol", "worth the trip?");
                case "kill": return Voice.Pick(c, "anything good drop?", "grinding is so slow", subject.Length > 0 ? $"{BotKnowledge.Plural(subject)} give ok exp" : "ok exp there?", "my arms hurt just hearing it");
                case "craft": return Voice.Pick(c, "nice, sell me one?", "how much do they sell for?", "crafting takes forever", "gj");
                case "treasure": return Voice.Pick(c, "lucky!", "where was it??", "jealous", "nice find");
                case "loot": return Voice.Pick(c, "lucky drop", "gz", "sell it to me lol", "nice");
                case "level":
                case "deed": return Voice.Pick(c, "gz", "grats", "nice, gz");
                case "voyage": return Voice.Pick(c, "pirates out there?", "how were the seas?", "long trip", "welcome back");
                case "quest": return Voice.Pick(c, "good reward?", "i did that one too", "nice");
                case "sea": return Voice.Pick(c, "nice shooting", "they hit hard out there", "gj");
                default: return Voice.Pick(c, "true", "lol", "yeah", "haha", "same", "hmm");
            }
        }

        public static void Reset()
        {
            lock (Sync)
            {
                Cues.Clear();
                Told = 0;
                Answers = 0;
            }
        }
    }

    /// <summary>
    /// Reacts to what happens around the bot (docs/bots.md "Interactivity"): emotes back at a player who emotes at it, says gz
    /// to a level-up, rip to a knock-out, comments on a ship going down, a stall opening, someone gathering next to it, warns of
    /// a strong aggressive monster, brags about its own finds and level-ups, says something when it comes ashore, answers a
    /// player who attacks it, thanks a player who helped it kill what was attacking it, greets players it knows by name, and
    /// keeps its diary for small talk. One bot reacts to one event (<see cref="ChatBoard.Claim"/>), every line goes through
    /// the chat limits, and say lines are only spent when a real player is within <see cref="AudienceRange"/> m.
    /// </summary>
    public sealed class EventReflex : IReflex
    {
        /// <summary>Off: no reactions (the diary is still kept).</summary>
        public static bool Enabled { get; set; } = true;
        public const float AudienceRange = 30f;
        /// <summary>Base price from which a looted article is worth a brag.</summary>
        public static int RareValue { get; set; } = 1500;
        /// <summary>A player is congratulated on a big achievement at most once in this time [ours].</summary>
        public const double CongratulationSeconds = 1800;

        private readonly Dictionary<string, double> _next = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly List<(double At, string Text, bool Team, string? Emote)> _queue = new List<(double, string, bool, string?)>();
        private readonly Dictionary<string, int> _kills = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private double _nextDiary, _nextLook;
        private int _crafted, _tradeLoops = -1, _moneyAtLoop = -1, _seaHits;
        private int _attackerId;
        private string _attackerName = "";
        private (double At, int Kills, string Monster)? _helpCheck;
        private double _lastPk = double.NegativeInfinity;
        private int _weather = -1;
        private readonly HashSet<string> _metThisVisit = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private int _visitScene;

        public int Reactions { get; private set; }

        public void Tick(BotContext c)
        {
            if (!c.World.InScene) return;
            Flush(c);
            KeepDiary(c);
            List<Sighting> seen = c.See.TakeSightings();
            if (!Enabled) return;
            foreach (Sighting s in seen) React(c, s);
            if (c.Time < _nextLook) return;
            _nextLook = c.Time + 1;
            WatchAttackers(c);
            WatchWeather(c);
            GreetKnown(c);
            WarnOfMonsters(c);
        }

        // ---- the diary ---------------------------------------------------------------------------------------------------------

        private void KeepDiary(BotContext c)
        {
            if (c.Time < _nextDiary) return;
            _nextDiary = c.Time + 3;
            foreach (KeyValuePair<string, int> pair in c.See.KillsByName)
            {
                int before = _kills.TryGetValue(pair.Key, out int n) ? n : 0;
                if (pair.Value > before)
                {
                    _kills[pair.Key] = pair.Value;
                    BotDiary.Add(c, "kill", pair.Value == 1 ? $"killed a {pair.Key.ToLowerInvariant()}" : $"killed {pair.Value} {BotKnowledge.Plural(pair.Key)} today", pair.Key, pair.Value);
                }
            }
            if (c.See.CraftedCount > _crafted)
            {
                _crafted = c.See.CraftedCount;
                string made = c.Atlas.DisplayName(c.See.LastCrafted);
                if (made.Length > 0) BotDiary.Add(c, "craft", $"made a {made.ToLowerInvariant()}", c.See.LastCrafted, 1);
            }
            if (_tradeLoops < 0)
            {
                _tradeLoops = c.Stats.TradeLoops;
                _moneyAtLoop = c.See.Money;
            }
            else if (c.Stats.TradeLoops > _tradeLoops)
            {
                _tradeLoops = c.Stats.TradeLoops;
                int profit = c.See.Money - _moneyAtLoop;
                _moneyAtLoop = c.See.Money;
                BotDiary.Add(c, "trade", profit > 0 ? $"made {profit} silver on my last trade run" : "my last trade run barely paid", "", profit);
            }
            if (c.Stats.SeaTargetsHit > _seaHits)
            {
                _seaHits = c.Stats.SeaTargetsHit;
                BotDiary.Add(c, "sea", "sank a pirate ship earlier", "", _seaHits);
            }
        }

        // ---- reactions ---------------------------------------------------------------------------------------------------------

        private bool Due(BotContext c, string kind, double cooldown)
        {
            if (_next.TryGetValue(kind, out double at) && c.Time < at) return false;
            _next[kind] = c.Time + cooldown;
            return true;
        }

        private bool Audience(BotContext c)
            => c.See.Players.Any(p => !GreetingEtiquette.IsBot(p.Name) && !string.Equals(p.Name, c.See.Name, StringComparison.OrdinalIgnoreCase) && c.See.DistanceTo(p) <= AudienceRange);

        /// <summary>Queues a line (typed after a short delay) if the limits allow; team lines need no audience.</summary>
        private bool Speak(BotContext c, string text, bool team = false)
        {
            if (text.Length == 0) return false;
            if (!team && !Audience(c)) return false;
            (float x, float z) = c.See.Position;
            if (!ChatBoard.TrySpeak(c.See.Name, c.See.SceneId, x, z)) return false;
            string styled = Voice.Style(c, text);
            _queue.Add((c.Time + 0.8 + styled.Length * 0.05 + c.Random.NextDouble(), styled, team, null));
            Reactions++;
            return true;
        }

        private void Emote(BotContext c, string emote, double delay)
        {
            if (!SocialBoard.TryEmote(c.See.Name, c.See.SceneId)) return;
            _queue.Add((c.Time + delay, "", false, emote));
            Reactions++;
        }

        private void Flush(BotContext c)
        {
            for (int i = 0; i < _queue.Count; i++)
            {
                if (c.Time < _queue[i].At) continue;
                (double _, string text, bool team, string? emote) = _queue[i];
                _queue.RemoveAt(i--);
                if (emote != null)
                {
                    if (!c.See.IsMoving && !(c.Memory.TryGetValue(LoiterBehaviour.SeatedKey, out object? seated) && seated is true))
                    {
                        c.Client.DoAction(emote);
                        c.Stats.Emotes++;
                    }
                }
                else if (team) c.TeamSay(text);
                else c.Say(text);
                c.Log($"reacts: {(emote ?? text)}");
            }
        }

        private static bool Gruff(BotContext c) => Voice.ToneOf(c.Persona) == Voice.Tone.Gruff;
        private double Chatty(BotContext c) => c.Persona?.Chattiness ?? 0.3;

        private void React(BotContext c, Sighting s)
        {
            string me = c.See.Name;
            switch (s.Kind)
            {
                case Sighting.Action:
                {
                    if (GreetingEtiquette.IsBot(s.Who)) return;
                    Entity? who = c.World.Find(s.ObjectId);
                    if (who == null) return;
                    float d = c.See.DistanceTo(who);
                    string code = ActionCodes.CodeOf(c.ClientPath, s.Number);
                    if (ActionCodes.IsEmote(code) && d <= 6f)
                    {
                        string? answer = ActionCodes.Answer(code, Gruff(c));
                        if (answer != null && Due(c, "emote:" + s.Who, 20) && c.Random.NextDouble() < 0.5 + 0.5 * Chatty(c))
                        {
                            (float px, float pz) = who.PositionAt(GameClient.Now);
                            (float x, float z) = c.See.Position;
                            if (LoiterBehaviour.Calm.Contains(c.Stats.Behaviour) && !c.See.IsMoving) IdleSpots.Face(c, IdleSpots.HeadingTo(x, z, px, pz), 0.25f);
                            Emote(c, answer, 0.9 + c.Random.NextDouble() * 0.6);
                            Acquaintances.Remember(me, s.Who, "", "", 0.3, c.FriendOf?.Invoke(s.Who) ?? false);
                        }
                    }
                    else if (ActionCodes.IsWork(code) && d <= 10f && Due(c, "work", 600) && ChatBoard.Claim("work:" + s.Who, 600) && c.Random.NextDouble() < 0.25 + 0.3 * Chatty(c))
                    {
                        bool busyToo = c.Stats.Behaviour == "Gather" || c.Stats.Behaviour == "Fish";
                        Speak(c, busyToo
                            ? Voice.Pick(c, "good spot this", "any luck?", "plenty for both of us", "dont take all of it lol")
                            : Voice.Pick(c, "finding much?", "any luck?", "good spot?"));
                    }
                    break;
                }
                case Sighting.LevelUp:
                    if (GreetingEtiquette.IsBot(s.Who) && !c.See.TeamMembers.Contains(s.Who)) return;
                    if (Due(c, "gz", 120) && c.Random.NextDouble() < 0.3 + 0.5 * Chatty(c) && ChatBoard.Claim("lvl:" + s.Who, 60))
                        Speak(c, Voice.Pick(c, "gz", "grats", $"gz {s.Who}", "gratz!", "nice ding"), c.See.TeamMembers.Contains(s.Who));
                    break;
                case Sighting.Achieved:
                    // the server tells big ones only: the bot's own, and a player's who has his hands free (ClientSession.TellBigDeed)
                    if (string.Equals(s.Who, me, StringComparison.OrdinalIgnoreCase))
                    {
                        BotDiary.Add(c, "deed", $"got the achievement '{s.Detail}'", s.Detail);
                        if (Due(c, "brag", 300) && c.Random.NextDouble() < 0.6) Speak(c, Voice.Pick(c, $"'{s.Detail}', finally done!", $"got '{s.Detail}' at last"), c.See.InTeam);
                    }
                    else if (ChatBoard.Claim("deed:" + s.Who, CongratulationSeconds))
                        Speak(c, Voice.Pick(c, $"gz {s.Who}!", $"'{s.Detail}', nice one {s.Who}", $"well done {s.Who}", "grats, that took me ages"), c.See.TeamMembers.Contains(s.Who));
                    break;
                case Sighting.KnockedOut:
                    if (Due(c, "ko", 120) && c.Random.NextDouble() < 0.6 && ChatBoard.Claim("ko:" + s.Who, 90))
                        Speak(c, Gruff(c) ? Voice.Pick(c, $"{s.Who} went down", "ha, too slow", "should have run") : Voice.Pick(c, $"rip {s.Who}", "ouch", "oof", $"{s.Who} got knocked out :(", "rip"));
                    break;
                case Sighting.Sank:
                    if (s.Detail == "player")
                    {
                        if (Due(c, "sank", 120) && c.Random.NextDouble() < 0.6 && ChatBoard.Claim("sank:" + s.Who, 120))
                            Speak(c, Voice.Pick(c, $"{s.Who} is going down!", "ouch, that ship is done", $"rip {s.Who}'s ship", "man overboard lol"), c.See.InTeam);
                    }
                    else if (c.Stats.Behaviour != "Pirate" && Due(c, "sank", 120) && c.Random.NextDouble() < 0.4 && ChatBoard.Claim("sank:" + s.ObjectId, 120))
                    {
                        Speak(c, Voice.Pick(c, "nice shot", "one less pirate", "boom", "that one's done"), c.See.InTeam);
                    }
                    break;
                case Sighting.Stall:
                {
                    if (GreetingEtiquette.IsBot(s.Who)) return;
                    string key = c.Persona?.Key ?? "";
                    if ((key == "trader" || key == "socialite" || key == "adventurer" || key == "crafter") && Due(c, "stall", 300)
                        && c.Random.NextDouble() < 0.4 && ChatBoard.Claim("stall:" + s.Who, 600))
                        Speak(c, Voice.Pick(c, $"what are you selling {s.Who}?", "ooh a stall", "anything cheap in there?", "selling what?"));
                    break;
                }
                case Sighting.Treasure:
                    BotDiary.Add(c, "treasure", $"dug up a {s.Detail.ToLowerInvariant()}", s.Detail);
                    if (c.Random.NextDouble() < 0.8) Speak(c, Voice.Pick(c, $"woot! dug up a {s.Detail.ToLowerInvariant()}", $"treasure!! {s.Detail.ToLowerInvariant()}", "found it!!"), c.See.InTeam);
                    break;
                case Sighting.Received:
                {
                    string key = c.Atlas.ItemKey(s.Detail);
                    if (c.Atlas.PriceOf(key) < RareValue || c.Stats.Behaviour == "SellLoot" || c.Stats.Behaviour == "Stall") break;
                    BotDiary.Add(c, "loot", $"got a {s.Detail.ToLowerInvariant()} drop", key);
                    if (Due(c, "brag", 300) && c.Random.NextDouble() < 0.6) Speak(c, Voice.Pick(c, $"nice, a {s.Detail.ToLowerInvariant()}!", $"woot {s.Detail.ToLowerInvariant()}", "finally a good drop"), c.See.InTeam);
                    break;
                }
                case Sighting.SelfLevelUp:
                    BotDiary.Add(c, "level", $"hit level {s.Number} earlier", "", s.Number);
                    if (Due(c, "ding", 600) && c.Random.NextDouble() < 0.4) Speak(c, Voice.Pick(c, $"ding {s.Number}", "ding!", $"finally {s.Number}"), c.See.InTeam);
                    break;
                case Sighting.Arrived:
                    if (s.Detail.Length > 0) BotDiary.Add(c, "voyage", $"just sailed in from {s.Detail}", s.Detail);
                    if (s.Number >= 90 && Due(c, "ashore", 600) && c.Random.NextDouble() < 0.3 + 0.3 * Chatty(c))
                        Speak(c, Voice.Pick(c, "finally ashore", "land! my legs missed you", s.Detail.Length > 0 ? $"long way from {s.Detail}" : "long trip", "home sweet port"));
                    break;
                case Sighting.MonsterDown:
                    if (s.ObjectId == _attackerId && _attackerId != 0) _helpCheck = (c.Time, c.See.Kills, s.Who);
                    break;
            }
        }

        /// <summary>A player attacking the bot; a monster that was attacking it killed by someone else (help).</summary>
        private void WatchAttackers(BotContext c)
        {
            Entity? attacker = c.See.Attacker;
            if (attacker != null)
            {
                _attackerId = attacker.Id;
                _attackerName = attacker.Name;
            }
            if (_helpCheck is { } help && c.Time - help.At >= 1.5)
            {
                _helpCheck = null;
                _attackerId = 0;
                if (c.See.Kills == help.Kills)
                {
                    Entity? helper = c.See.Players.Where(p => !string.Equals(p.Name, c.See.Name, StringComparison.OrdinalIgnoreCase) && c.See.DistanceTo(p) <= 12f)
                        .OrderBy(c.See.DistanceTo).FirstOrDefault();
                    if (helper != null && Due(c, "thanks", 60))
                    {
                        Acquaintances.Remember(c.See.Name, helper.Name, "", "", 1.5, c.FriendOf?.Invoke(helper.Name) ?? false);
                        Speak(c, Voice.Pick(c, $"ty {helper.Name}!", "thanks for the help", "saved me there, thx", "ty"), c.See.TeamMembers.Contains(helper.Name));
                    }
                }
            }
            if (c.See.PlayerAttacker is string pk && c.See.PlayerAttackedAt > _lastPk)
            {
                _lastPk = c.See.PlayerAttackedAt;
                if (c.See.DuelOpponent != null || c.See.InArenaMatch) return;
                if (!Due(c, "pk:" + pk, 300)) return;
                Acquaintances.Remember(c.See.Name, pk, "", "", -3, false);
                string line = Gruff(c)
                    ? Voice.Pick(c, "you picked the wrong ship", "bring it", "big mistake")
                    : Voice.ToneOf(c.Persona) == Voice.Tone.Friendly
                        ? Voice.Pick(c, "hey! stop it!", "why??", "leave me alone!")
                        : Voice.Pick(c, "wtf", "pk!! help", "stop", "seriously?");
                if (c.See.InTeam) Speak(c, $"{pk} is attacking me!", team: true);
                else if (!Speak(c, line))
                {
                    (float x, float z) = c.See.Position;
                    if (ChatBoard.TrySpeak(c.See.Name, c.See.SceneId, x, z)) _queue.Add((c.Time + 0.6, Voice.Style(c, line), false, null));
                }
            }
        }

        /// <summary>A storm catching the ship (WeatherType 5 at sea).</summary>
        private void WatchWeather(BotContext c)
        {
            int weather = c.World.SceneProperties.TryGetValue("WeatherType", out object? w) ? Convert.ToInt32(w, CultureInfo.InvariantCulture) : -1;
            if (weather == _weather) return;
            bool storm = weather == 5 && _weather != 5 && c.See.AtSea;
            _weather = weather;
            if (storm)
            {
                BotDiary.Add(c, "voyage", "got caught in a storm out there");
                if (Due(c, "storm", 600) && c.Random.NextDouble() < 0.5) Speak(c, Voice.Pick(c, "storm!! hold on", "here comes the weather", "great, a storm", "reef the sails lol"), c.See.InTeam);
            }
        }

        /// <summary>Players the bot talked to before get a hello by name when they come near again (friends more often).</summary>
        private void GreetKnown(BotContext c)
        {
            if (c.See.SceneId != _visitScene)
            {
                _visitScene = c.See.SceneId;
                _metThisVisit.Clear();
            }
            if (!c.See.OnLand || c.See.UnderAttack) return;
            foreach (Entity p in c.See.Players)
            {
                if (_metThisVisit.Contains(p.Name) || GreetingEtiquette.IsBot(p.Name) || c.See.DistanceTo(p) > 12f) continue;
                _metThisVisit.Add(p.Name);
                Acquaintances.Memory? known = Acquaintances.Recall(c.See.Name, p.Name);
                if (known == null || known.Friendliness < 0) continue;
                DateTime now = Acquaintances.Clock();
                if ((now - known.LastTalk).TotalMinutes < 10 || (now - known.LastGreeted).TotalHours < 2) continue;
                bool friend = known.Friend || (c.FriendOf?.Invoke(p.Name) ?? false);
                if (c.Random.NextDouble() >= (friend ? 0.9 : 0.4 + 0.4 * Chatty(c))) continue;
                Acquaintances.MarkGreeted(c.See.Name, p.Name);
                if (Speak(c, Voice.Pick(c, $"hey {p.Name}!", $"{p.Name}! long time", $"oh hi {p.Name}", $"yo {p.Name}")))
                    Emote(c, Emotes070.Wave, 1.5);
                return;
            }
        }

        /// <summary>A strong monster that attacks on sight, close to a player: one warning per kind of monster and scene.</summary>
        private void WarnOfMonsters(BotContext c)
        {
            if (!c.See.OnLand || !Due(c, "warn-look", 5)) return;
            int mine = Math.Max(1, c.See.TotalLevel / 6);
            foreach (Entity m in c.See.Monsters)
            {
                if (c.See.DistanceTo(m) > 25f) continue;
                AtlasMonster? info = c.Atlas.Monsters.FirstOrDefault(a => a.Id == m.Id && a.Scene == c.See.SceneId)
                                     ?? c.Atlas.Monsters.FirstOrDefault(a => a.Scene == c.See.SceneId && string.Equals(a.Name, m.Name, StringComparison.OrdinalIgnoreCase));
                if (info == null || !info.Aggressive || info.Level < mine + 10) continue;
                bool nearPlayer = c.See.Players.Any(p => !GreetingEtiquette.IsBot(p.Name) && Dist(p, m) <= 20f);
                if (!nearPlayer) continue;
                if (!ChatBoard.Claim("warn:" + c.See.SceneId + ":" + info.Name, 600)) continue;
                Speak(c, Voice.Pick(c, $"careful, {BotKnowledge.Plural(info.Name)} here hit hard", $"watch out, {info.Name.ToLowerInvariant()} incoming", $"{info.Name.ToLowerInvariant()}! run"));
                return;
            }
        }

        private static float Dist(Entity a, Entity b)
        {
            (float ax, float az) = a.PositionAt(GameClient.Now);
            (float bx, float bz) = b.PositionAt(GameClient.Now);
            return (float)Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
        }
    }
}
