using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// Player-facing hooks, on every bot, every tick: answers whispers (commands: help, follow, stop, come, party, leave,
    /// trade, duel, status, where, assist; anything else gets a chatty reply), answers lines said near it that name it,
    /// accepts team invitations and trade requests (persona permitting) and completes the trade.
    /// </summary>
    public sealed class SocialReflex : IReflex
    {
        private double _tradeOpenedAt = double.NegativeInfinity;
        private double _nextTradeStep;
        private int _tradeSteps;
        private double _lastReply;

        public static readonly string[] Commands = { "help", "follow", "stop", "come", "party", "leave", "trade", "duel", "status", "where", "assist" };

        private readonly Conversation _conversation = new Conversation();
        private readonly List<(string To, string Text, double AskedAt)> _answers = new List<(string, string, double)>();
        private string _tradePartner = "";
        private int _tradeTheirs, _tradeMine;

        public SocialReflex()
        {
            _conversation.OpenTrade = (c, who) =>
            {
                c.Client.Command("Exchange " + who);
                StartTrade(c);
                _tradePartner = who;
            };
        }

        /// <summary>Conversations with players nearby (docs/bots.md "Interactivity").</summary>
        public Conversation Conversation => _conversation;

        public void Tick(BotContext c)
        {
            BotPerception see = c.See;
            if (see.Question != null)
            {
                PendingQuestion question = see.Question;
                see.Question = null;
                bool party = question.Text.IndexOf("team", StringComparison.OrdinalIgnoreCase) >= 0;
                bool duel = question.YesCommand.StartsWith("DuelAnswer", StringComparison.Ordinal);
                if (question.YesCommand.StartsWith("PirateAnswer 0", StringComparison.Ordinal))
                {
                    // A ship the bot's own task asks for is in sight: give chase on a sound hull, else let her go.
                    bool chase = c.See.ShipHullRatio > 0.8;
                    c.Client.Command(chase ? question.YesCommand : question.NoCommand);
                    c.Log(chase ? "gave chase to a ship of the task" : "let a ship of the task go");
                    question = new PendingQuestion("", "", "", 0);
                }
                else if (question.YesCommand.StartsWith("PirateAnswer", StringComparison.Ordinal))
                {
                    // Pirates demand a bribe: traders and weak ships pay, a sea hunter on a sound hull fights.
                    bool fight = (c.Persona?.Weight("Pirate") ?? 0) >= 0.8 && c.See.ShipHullRatio > 0.6;
                    c.Client.Command(fight ? question.NoCommand : question.YesCommand);
                    c.Log(fight ? "refused the pirates' demand" : "paid the pirates off");
                    question = new PendingQuestion("", "", "", 0);
                }
                bool accept = duel ? (c.Persona?.AcceptDuels ?? true) && c.See.OnLand && c.See.HpRatio > 0.6 : party && AcceptsParty(c, question.Text);
                if (duel && !accept && question.NoCommand.Length > 0)
                {
                    c.Client.Command(question.NoCommand);
                    c.Log($"declined: {question.Text}");
                    question = new PendingQuestion("", "", "", 0);
                }
                if (question.YesCommand.Length > 0 && (accept || !party))
                {
                    c.Client.Command(question.YesCommand);
                    if (party) c.Stats.PartiesJoined++;
                    c.Log($"accepted: {question.Text}");
                }
                else if (question.NoCommand.Length > 0)
                {
                    c.Client.Command(question.NoCommand);
                }
            }

            if (see.TradeRequestFrom != null)
            {
                string from = see.TradeRequestFrom;
                see.TradeRequestFrom = null;
                if (c.Persona?.AcceptTrades ?? true)
                {
                    c.Client.Command("Exchange " + from);
                    StartTrade(c);
                    _tradePartner = from;
                    WaitForPlayerBehaviour.Wait(c, from, WaitForPlayerBehaviour.TalkSeconds);
                    c.Log($"accepting a trade with {from}");
                }
            }
            StepTrade(c);

            foreach (HeardLine line in see.TakeHeard(l => !l.Team))
            {
                if (line.Whisper) OnWhisper(c, line);
                else _conversation.OnSaid(c, line);
            }
            _conversation.Tick(c);
            for (int i = _answers.Count - 1; i >= 0; i--)
            {
                (string to, string text, double askedAt) = _answers[i];
                string? refusal = Conversation.Refusal(c, to, askedAt);
                if (refusal == null && c.Time - askedAt < Conversation.AnswerSeconds) continue;
                _answers.RemoveAt(i);
                Reply(c, to, refusal ?? text);
            }
        }

        /// <summary>
        /// Persona- and level-aware answer to a team invitation ("&lt;name&gt; invites you to join a team."): personas that refuse
        /// parties never join; sociable personas (socialite, adventurer) always do; the others join a captain whose total level
        /// is within reach of their own (at least half of it, or 40 levels), so veterans do not babysit newcomers for long
        /// unless that is their nature. A bot busy with a stall does not leave it.
        /// </summary>
        public static bool AcceptsParty(BotContext c, string invitation)
        {
            if (!(c.Persona?.AcceptParties ?? true)) return false;
            if (c.Self.Int("SelectState") == 21) return false;
            string key = c.Persona?.Key ?? "";
            if (key == "socialite" || key == "adventurer") return true;
            int cut = invitation.IndexOf(" invites", StringComparison.OrdinalIgnoreCase);
            Entity? inviter = cut > 0 ? c.See.FindPlayer(invitation.Substring(0, cut).Trim()) : null;
            int theirs = inviter?.Int("Level", -1) ?? -1;
            if (theirs < 0) return true;
            int mine = c.See.TotalLevel;
            return theirs >= Math.Min(mine / 2, mine - 40);
        }

        private void StartTrade(BotContext c)
        {
            _tradeOpenedAt = c.Time;
            _nextTradeStep = c.Time + 1.5;
            _tradeSteps = 0;
        }

        /// <summary>Seconds a bot keeps an open trade window without any change before it cancels the trade.</summary>
        public const double TradeIdleSeconds = 300;

        /// <summary>
        /// While a trade window is open, whoever opened it: follows the trade state (view 12 IsReady/IsOk, view 13 IsReady)
        /// and ticks Confirm whenever its own tick was cleared (the player changed the offer), then OK once both sides have
        /// ticked Confirm. The bot takes what the player offers. A trade nobody touches for <see cref="TradeIdleSeconds"/> is
        /// cancelled.
        /// </summary>
        private void StepTrade(BotContext c)
        {
            if (c.Time < _nextTradeStep) return;
            ItemView? mine = c.World.View(ViewId.TradeMine);
            ItemView? theirs = c.World.View(ViewId.TradeTheirs);
            if (mine == null && theirs == null)
            {
                if (_tradeSteps > 0) c.Stats.TradesAccepted++;
                // a gift (they gave, the bot gave nothing): thanks, and the giver is remembered kindly
                if (_tradeSteps > 0 && _tradeTheirs > 0 && _tradeMine == 0 && _tradePartner.Length > 0)
                {
                    Acquaintances.Remember(c.See.Name, _tradePartner, "", "", 2, c.FriendOf?.Invoke(_tradePartner) ?? false);
                    c.Say(Voice.Style(c, Voice.Pick(c, $"ty {_tradePartner}!", "thanks a lot!", "wow thx", "ty, very kind")));
                }
                _tradeTheirs = _tradeMine = 0;
                _tradePartner = "";
                _tradeSteps = 0;
                _tradeOpenedAt = double.NegativeInfinity;
                _tradeState = "";
                _nextTradeStep = c.Time + 1;
                return;
            }
            bool ready = Flag(mine, "IsReady");
            bool ok = Flag(mine, "IsOk");
            bool theirReady = Flag(theirs, "IsReady");
            _tradeTheirs = theirs?.Items.Count ?? 0;
            _tradeMine = mine?.Items.Count ?? 0;
            string state = $"{ready}{ok}{theirReady}{mine?.Items.Count}{theirs?.Items.Count}";
            if (double.IsNegativeInfinity(_tradeOpenedAt) || state != _tradeState)
            {
                // A trade the player opened (or a change in it) restarts the idle clock.
                _tradeOpenedAt = c.Time;
                _tradeState = state;
            }
            if (c.Time - _tradeOpenedAt > TradeIdleSeconds)
            {
                c.Client.Command("CancelExchange");
                _nextTradeStep = c.Time + 2;
                return;
            }
            if (!ready) c.Client.Command("SureExchange");
            else if (theirReady && !ok) c.Client.Command("DoExchange");
            else
            {
                _nextTradeStep = c.Time + 0.5;
                return;
            }
            _tradeSteps++;
            _nextTradeStep = c.Time + 1.0;
        }

        private string _tradeState = "";

        private static bool Flag(ItemView? view, string name)
            => view != null && view.Properties.TryGetValue(name, out object? value) && Convert.ToInt32(value, CultureInfo.InvariantCulture) != 0;

        private void Reply(BotContext c, string to, string text)
        {
            c.Whisper(to, text);
            c.Stats.WhispersAnswered++;
            _lastReply = c.Time;
        }

        private void OnWhisper(BotContext c, HeardLine line)
        {
            string text = line.Text.Trim();
            string word = text.Split(' ').FirstOrDefault()?.Trim('!', '?', '.', ',').ToLowerInvariant() ?? "";
            if (word == "please" && text.Contains(' ')) word = text.Split(' ')[1].ToLowerInvariant();
            string who = line.Speaker;
            Entity? player = c.See.FindPlayer(who);
            WaitForPlayerBehaviour.Talk(c, who);
            switch (word)
            {
                case "help":
                case "commands":
                    Reply(c, who, "Try: follow, stop, come, party, leave, trade, duel, status, where");
                    break;
                case "follow":
                    c.Orders.Follow = who;
                    c.Orders.FollowSince = c.Time;
                    Reply(c, who, player != null ? "Lead the way, I'm right behind you." : "I'll follow you once I can see you.");
                    c.Stats.CommandsObeyed++;
                    break;
                case "stop":
                case "stay":
                case "wait":
                    c.Orders.Follow = null;
                    c.Orders.Assist = null;
                    c.Orders.HoldUntil = c.Time + 20;
                    c.Orders.WaitReach = 0; // where it is, not on the way to him
                    WaitForPlayerBehaviour.Wait(c, who, WaitForPlayerBehaviour.AnswerSeconds);
                    c.Nav.Stop();
                    Reply(c, who, "Alright, I'll stay here.");
                    c.Stats.CommandsObeyed++;
                    break;
                case "come":
                    if (player == null) Reply(c, who, $"I can't see you. I'm in {c.Atlas.NameOf(c.See.SceneId)}.");
                    else
                    {
                        (float x, float z) = player.PositionAt(GameClient.Now);
                        c.Orders.Follow = who;
                        c.Orders.FollowSince = c.Time;
                        c.Nav.GoTo(x, z, 2f);
                        Reply(c, who, "On my way.");
                        c.Stats.CommandsObeyed++;
                    }
                    break;
                case "party":
                case "invite":
                case "join":
                case "team":
                case "group":
                    c.Client.Command("TeamInvite " + who);
                    WaitForPlayerBehaviour.Wait(c, who, WaitForPlayerBehaviour.AnswerSeconds);
                    c.Stats.InvitesSent++;
                    _answers.Add((who, "Sent you a team invitation - accept it and we sail together.", c.Time));
                    c.Stats.CommandsObeyed++;
                    break;
                case "leave":
                    c.Client.Command("FallOut");
                    Reply(c, who, "Leaving the team. Fair winds!");
                    c.Stats.CommandsObeyed++;
                    break;
                case "trade":
                    if (player == null || c.See.DistanceTo(player) > 10f)
                    {
                        Reply(c, who, "Come closer and I'll trade with you.");
                        WaitForPlayerBehaviour.Wait(c, who, WaitForPlayerBehaviour.TradeSeconds, WaitForPlayerBehaviour.TradeReach);
                    }
                    else
                    {
                        WaitForPlayerBehaviour.Wait(c, who, WaitForPlayerBehaviour.TradeSeconds);
                        c.Client.Command("Exchange " + who);
                        StartTrade(c);
                        _answers.Add((who, "Opening a trade - put in what you like and confirm.", c.Time));
                    }
                    c.Stats.CommandsObeyed++;
                    break;
                case "duel":
                case "fight":
                case "pvp":
                    if (!(c.Persona?.AcceptDuels ?? true) || !c.See.OnLand)
                        Reply(c, who, "Not today, friend. Find me on land some other time.");
                    else if (player == null)
                    {
                        Reply(c, who, "Come find me first - I'll duel you where I can see you.");
                        WaitForPlayerBehaviour.Wait(c, who, WaitForPlayerBehaviour.TradeSeconds);
                    }
                    else
                    {
                        // the server takes a challenge from 30 m at most (Pvp.DuelLeash / 2): from farther off it comes first
                        if (c.See.DistanceTo(player) > 20f)
                            WaitForPlayerBehaviour.Wait(c, who, WaitForPlayerBehaviour.TradeSeconds, WaitForPlayerBehaviour.DuelReach, () => c.Client.Command("Duel " + who));
                        else
                        {
                            WaitForPlayerBehaviour.Wait(c, who, WaitForPlayerBehaviour.AnswerSeconds);
                            c.Client.Command("Duel " + who);
                        }
                        Reply(c, who, "A duel it is! Accept my challenge and have at you.");
                    }
                    c.Stats.CommandsObeyed++;
                    break;
                case "assist":
                    c.Orders.Assist = who;
                    c.Orders.AssistUntil = c.Time + 120;
                    c.Orders.Follow = who;
                    c.Orders.FollowSince = c.Time;
                    Reply(c, who, "I've got your back. I'll follow you and hit whatever attacks us.");
                    c.Stats.CommandsObeyed++;
                    break;
                case "status":
                case "stats":
                case "level":
                    Reply(c, who, Status(c));
                    c.Stats.CommandsObeyed++;
                    break;
                case "where":
                    (float px, float pz) = c.See.Position;
                    Reply(c, who, $"I'm in {c.Atlas.NameOf(c.See.SceneId)} near ({px:F0}, {pz:F0}).");
                    c.Stats.CommandsObeyed++;
                    break;
                default:
                    string answer = Voice.Style(c, _conversation.Whispered(c, line, out Action? then));
                    if (then == null) Reply(c, who, answer);
                    else
                    {
                        then();
                        _answers.Add((who, answer, c.Time));
                    }
                    break;
            }
        }

        public static string Status(BotContext c)
        {
            return $"Total skill level {c.See.TotalLevel}, {c.See.Money} silver, {c.Stats.Kills} kills, {c.Stats.TradeLoops} trade runs. Right now: {BotDoings.Phrase(c.Stats.Behaviour)}.";
        }
    }

    /// <summary>
    /// Greeting manners shared by the bots of one process (live 0.70 audit: about six first-meeting greetings a minute on a
    /// busy quay). Only some bots greet the players they meet at all (<see cref="Persona.GreetChance"/>, a fixed draw per bot
    /// name: about one bot in four over the persona mix); a bot greets a player at most once per <see cref="MemoryHours"/>
    /// (one play session), never greets another bot of this process, and a scene hears at most one bot greeting per
    /// <see cref="SceneQuietSeconds"/>. A greeting a player says to nobody in particular is answered by at most
    /// <see cref="AnswersPerGreeting"/> bots, and bots do not answer each other's greetings.
    /// </summary>
    public static class GreetingEtiquette
    {
        public static double MemoryHours { get; set; } = 6;
        public static double SceneQuietSeconds { get; set; } = 20;
        public static int AnswersPerGreeting { get; set; } = 1;
        /// <summary>Seconds after a player's greeting in which further bot answers count against it.</summary>
        public static double AnswerWindowSeconds { get; set; } = 30;

        /// <summary>The clock (tests replace it).</summary>
        public static Func<DateTime> Clock { get; set; } = () => OpenVCO.Protocol.GameClock.UtcNow;

        private static readonly object Sync = new object();
        private static readonly HashSet<string> Bots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, DateTime> Greeted = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int, DateTime> SceneLast = new Dictionary<int, DateTime>();
        private static readonly Dictionary<string, (DateTime At, int Answers)> Answered = new Dictionary<string, (DateTime, int)>(StringComparer.OrdinalIgnoreCase);

        public static void RegisterBot(string name)
        {
            if (name.Length == 0) return;
            lock (Sync) Bots.Add(name);
        }

        public static void UnregisterBot(string name)
        {
            lock (Sync) Bots.Remove(name);
        }

        /// <summary>A bot played in this process (bots know each other and do not greet or answer each other).</summary>
        public static bool IsBot(string name)
        {
            lock (Sync) return Bots.Contains(name);
        }

        /// <summary>Whether this bot greets strangers at all: a fixed draw from its name against the persona's chance.</summary>
        public static bool IsGreeter(string bot, Persona? persona) => Draw(bot) < (persona?.GreetChance ?? 0.25);

        /// <summary>Stable value in [0, 1) from a name (FNV-1a with a final mix), so a bot keeps its manners across logins.</summary>
        public static double Draw(string name)
        {
            uint hash = 2166136261;
            foreach (char ch in name.ToLowerInvariant())
            {
                hash ^= ch;
                hash *= 16777619;
            }
            hash ^= hash >> 15;
            hash *= 0x2c1b3c6d;
            hash ^= hash >> 12;
            hash *= 0x297a2d39;
            hash ^= hash >> 15;
            return hash / 4294967296.0;
        }

        /// <summary>Whether the bot would greet this player now (no state change).</summary>
        public static bool WouldGreet(string bot, Persona? persona, string player, int scene)
        {
            if (player.Length == 0 || string.Equals(bot, player, StringComparison.OrdinalIgnoreCase) || !IsGreeter(bot, persona)) return false;
            DateTime now = Clock();
            lock (Sync)
            {
                if (Bots.Contains(player)) return false;
                if (Greeted.TryGetValue(Key(bot, player), out DateTime at) && (now - at).TotalHours < MemoryHours) return false;
                return !(SceneLast.TryGetValue(scene, out DateTime last) && (now - last).TotalSeconds < SceneQuietSeconds);
            }
        }

        /// <summary>Claims the greeting (true = say it): <see cref="WouldGreet"/> and then remembers it.</summary>
        public static bool TryGreet(string bot, Persona? persona, string player, int scene)
        {
            if (!WouldGreet(bot, persona, player, scene)) return false;
            DateTime now = Clock();
            lock (Sync)
            {
                Greeted[Key(bot, player)] = now;
                SceneLast[scene] = now;
                if (Greeted.Count > 20000)
                    foreach (string old in Greeted.Where(pair => (now - pair.Value).TotalHours >= MemoryHours).Select(pair => pair.Key).ToList()) Greeted.Remove(old);
            }
            return true;
        }

        /// <summary>Seconds between two idle lines of bots in one scene (small talk, not greetings).</summary>
        public static double SceneChatterSeconds { get; set; } = 15;

        private static readonly Dictionary<int, DateTime> ChatterLast = new Dictionary<int, DateTime>();

        /// <summary>Claims the scene's next idle line (false: another bot spoke in this scene less than SceneChatterSeconds ago).</summary>
        public static bool MayChatter(int scene)
        {
            DateTime now = Clock();
            lock (Sync)
            {
                if (ChatterLast.TryGetValue(scene, out DateTime last) && (now - last).TotalSeconds < SceneChatterSeconds) return false;
                ChatterLast[scene] = now;
                return true;
            }
        }

        /// <summary>Claims one answer to a greeting by <paramref name="speaker"/> (false: a bot, or enough bots answered).</summary>
        public static bool MayAnswerGreeting(string speaker, int scene)
        {
            DateTime now = Clock();
            lock (Sync)
            {
                if (Bots.Contains(speaker)) return false;
                string key = speaker + "@" + scene.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (Answered.TryGetValue(key, out (DateTime At, int Answers) seen) && (now - seen.At).TotalSeconds < AnswerWindowSeconds)
                {
                    if (seen.Answers >= AnswersPerGreeting) return false;
                    Answered[key] = (seen.At, seen.Answers + 1);
                    return true;
                }
                Answered[key] = (now, 1);
                return AnswersPerGreeting > 0;
            }
        }

        /// <summary>Forgets everything (tests).</summary>
        public static void Reset()
        {
            lock (Sync)
            {
                Bots.Clear();
                Greeted.Clear();
                SceneLast.Clear();
                Answered.Clear();
                ChatterLast.Clear();
            }
        }

        private static string Key(string bot, string player) => bot + "\u0001" + player;
    }

    /// <summary>Canned but contextual lines (place, activity, weather, the listener's name).</summary>
    public static class Chatter
    {
        private static readonly string[] Greetings = { "hi", "hello", "hey", "ahoy", "greetings", "yo", "hiya" };

        public static bool IsGreeting(string text)
        {
            string first = text.Trim().Split(' ').FirstOrDefault()?.Trim('!', ',', '.', '?').ToLowerInvariant() ?? "";
            return Greetings.Contains(first);
        }

        public static string Place(BotContext c)
        {
            // CityName is a string-table key ("IDName00000306") the client resolves; the atlas has the English name.
            string city = c.World.SceneText("CityName");
            if (city.Length > 0 && !city.StartsWith("IDName", StringComparison.Ordinal)) return city;
            return c.Atlas.Scenes.TryGetValue(c.See.SceneId, out AtlasScene? scene) && scene.Place.Length > 0 ? scene.Place : c.Atlas.NameOf(c.See.SceneId);
        }

        public static string ReplyTo(BotContext c, HeardLine line)
        {
            string text = line.Text.ToLowerInvariant();
            string place = Place(c);
            if (IsGreeting(line.Text)) return Pick(c, $"Ahoy, {line.Speaker}!", $"Hello {line.Speaker}, good to see a friendly face in {place}.", $"Hey {line.Speaker}! Fair winds.");
            if (text.Contains("how are you") || text.Contains("how's it going")) return Pick(c, "Can't complain - the sea's been kind.", "Busy as a dock rat, but well. You?");
            if (text.Contains("what are you doing") || text.Contains("what's up") || text.Contains("doing")) return $"Right now: {BotDoings.Phrase(c.Stats.Behaviour)} in {place}.";
            if (text.Contains("where")) return $"I'm in {place}. Whisper me 'come' and I'll find you.";
            if (text.Contains("money") || text.Contains("silver") || text.Contains("gold")) return $"I've got {c.See.Money} silver to my name. Trade goods pay best between ports.";
            if (text.Contains("thank")) return Pick(c, "Anytime!", "Glad to help.", "You'd do the same for me.");
            if (text.Contains("bye") || text.Contains("later")) return Pick(c, "Fair winds!", "See you on the waves.", "Take care out there.");
            if (text.Contains("?")) return Pick(c, "Good question. Whisper me 'help' for what I can do.", "Hmm, not sure. Ask the Docker in the port?", "No idea, friend.");
            return Pick(c, "Aye.", "Ha, true enough.", $"Never a dull day in {place}.", "Interesting... tell me more.");
        }

        /// <summary>No rain and no thick clouds over this city.</summary>
        public static bool FairSky(BotContext c)
        {
            WeatherNow sky = c.World.WeatherNow;
            return sky.Rain <= 0f && sky.Clouds <= 0.6f && sky.Mist <= 0.4f;
        }

        public static string Idle(BotContext c)
        {
            string place = Place(c);
            int hour = c.World.SceneProperties.TryGetValue("Hour", out object? h) ? Convert.ToInt32(h, CultureInfo.InvariantCulture) : -1;
            WeatherNow sky = c.World.WeatherNow;
            // the city's weather, now and then (nobody calls a rainy day lovely)
            if ((sky.Rain > WeatherSpells.RainsFrom || sky.RainIn > 0f) && c.Random.NextDouble() < 0.35)
                return sky.Rain <= WeatherSpells.RainsFrom ? Pick(c, "Dark clouds up there. Rain soon, I'd say.", "Smells like rain.")
                    : sky.Thunder > 0.5f ? Pick(c, "Hear that thunder?", "What a thunderstorm!", "I'll stay near a roof until this passes.")
                    : sky.Rain >= WeatherSpells.HeavyFrom ? Pick(c, "It's pouring!", "Soaked to the bone already.")
                    : Pick(c, "Rain again. Good for the crops, they say.", "Just a bit of rain.", "The tavern looks inviting in this rain.");
            var lines = new List<string>
            {
                FairSky(c) ? $"Lovely day in {place}." : $"Never a dull day in {place}.",
                "Anyone heading out to sea? Looking for company.",
                "Fair winds, everyone!",
                "Trade goods are cheap here, I hear.",
                "Whisper me 'help' if you want a hand.",
            };
            if (hour >= 18 || (hour >= 0 && hour < 6)) lines.Add("Getting dark - watch out for pirates tonight.");
            if (c.Stats.Kills > 0) lines.Add($"Taken down {c.Stats.Kills} beasts so far. Who's counting? Me.");
            if (c.Stats.TradeLoops > 0) lines.Add("Just back from a trade run, the hold smelled of spice for days.");
            if (c.Persona != null) lines.AddRange(c.Persona.Lines);
            return lines[c.Random.Next(lines.Count)];
        }

        public static string Pick(BotContext c, params string[] options) => options[c.Random.Next(options.Length)];
    }

    /// <summary>
    /// Mingles: walks up to players nearby, greets them by name, makes small talk about the place and its own doings, and
    /// does not invite players unasked (InviteChance 0: a player asks with "party" / "invite" in a whisper).
    /// </summary>
    public sealed class SocializeBehaviour : Behaviour
    {
        private readonly Dictionary<string, double> _greeted = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, double> _invited = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private double _lastLine = double.NegativeInfinity;
        private string? _partner;
        private int _lines;

        public double LineInterval { get; set; } = 25;
        /// <summary>Chance to invite a greeted player to a team unasked; 0 = never (players found random invites intrusive).</summary>
        public double InviteChance { get; set; } = 0;

        public override double Score(BotContext c)
        {
            if (!c.See.OnLand || c.Time < c.Orders.HoldUntil) return 0;
            if (Stranger(c) != null) return 0.6;
            return c.Time - _lastLine > LineInterval ? 0.3 : 0;
        }

        public override void Start(BotContext c)
        {
            _lines = 0;
            Entity? partner = Stranger(c) ?? c.See.NearestPlayer(25f);
            _partner = partner?.Name;
            if (partner != null)
            {
                (float x, float z) = partner.PositionAt(GameClient.Now);
                c.Nav.GoTo(x, z, 3f);
            }
        }

        public override BehaviourResult Tick(BotContext c)
        {
            Entity? partner = _partner != null ? c.See.FindPlayer(_partner) : null;
            if (partner == null)
            {
                if (GreetingEtiquette.MayChatter(c.See.SceneId)) c.Say(Chatter.Idle(c));
                _lastLine = c.Time;
                return BehaviourResult.Done;
            }
            NavStatus status = c.Nav.Update();
            if (status == NavStatus.Moving && c.See.DistanceTo(partner) > 4f) return BehaviourResult.Running;
            if (c.Time - _lastLine < 3) return BehaviourResult.Running;
            if (!_greeted.ContainsKey(partner.Name))
            {
                _greeted[partner.Name] = c.Time;
                // Greeting manners (GreetingEtiquette): most bots do not greet, none greets twice in a session or another
                // bot, and one greeting at a time per scene. Without a greeting the bot leaves the player be.
                if (!GreetingEtiquette.TryGreet(c.See.Name, c.Persona, partner.Name, c.See.SceneId))
                {
                    _lastLine = c.Time;
                    return BehaviourResult.Done;
                }
                c.Say(Chatter.Pick(c, $"Ahoy, {partner.Name}!", $"Well met, {partner.Name}.", Chatter.FairSky(c) ? $"Hello {partner.Name}! Lovely day in {Chatter.Place(c)}." : $"Hello {partner.Name}, good to see a friendly face in {Chatter.Place(c)}."));
            }
            else if (GreetingEtiquette.MayChatter(c.See.SceneId))
            {
                c.Say(Chatter.Idle(c));
            }
            _lastLine = c.Time;
            _lines++;
            if (!_invited.ContainsKey(partner.Name) && c.Random.NextDouble() < InviteChance && (c.Persona?.InvitesPlayers ?? true))
            {
                _invited[partner.Name] = c.Time;
                c.Client.Command("TeamInvite " + partner.Name);
                c.Stats.InvitesSent++;
                c.Log($"invited {partner.Name} to a team");
            }
            return _lines >= 2 ? BehaviourResult.Done : BehaviourResult.Running;
        }

        public override void Stop(BotContext c) => c.Nav.Stop();

        /// <summary>The nearest player in 30 m this bot has not met yet and would greet now (GreetingEtiquette).</summary>
        private Entity? Stranger(BotContext c)
            => c.See.Players.Where(p => !_greeted.ContainsKey(p.Name) && c.See.DistanceTo(p) < 30f
                    && GreetingEtiquette.WouldGreet(c.See.Name, c.Persona, p.Name, c.See.SceneId))
                .OrderBy(c.See.DistanceTo).FirstOrDefault();
    }
}
