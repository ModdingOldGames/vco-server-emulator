using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Perception;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Client.World;

// Interactivity (docs/bots.md "Interactivity"): bots hear what players say near them and answer like players of 2007 did,
// with facts from the game data (shops, monsters, ports, trade goods, the market), a voice per persona, a memory of the
// players they talked to, and rate limits so a busy quay does not turn into a chat flood. Ideas inspired by uo-offline
// (Klein187, MIT): the "one bot answers, the closest" claim, typing delays, cooldowns per bot, ignoring other bots. The code
// is our own.
namespace OpenVCO.Bots.Behaviours
{
    /// <summary>What a line said near a bot is about.</summary>
    public enum ChatIntent
    {
        None,
        Greeting,
        Farewell,
        Thanks,
        HowAreYou,
        Doing,
        Level,
        Party,
        Trade,
        Compliment,
        Insult,
        CalledBot,
        WhereBuy,
        WhereHunt,
        HowToGo,
        Price,
        Quest,
        Question,
        Chat,
    }

    /// <summary>A heard line, read: its intent, the thing it is about (an item key, a monster name, a place), whether it names the bot.</summary>
    public sealed class ChatRead
    {
        public ChatIntent Intent { get; set; }
        /// <summary>Item key (WhereBuy, Price), monster name (WhereHunt) or place (HowToGo); empty when none was recognised.</summary>
        public string Subject { get; set; } = "";
        public bool Named { get; set; }
        public bool Question { get; set; }
        /// <summary>The normalised text (lower case, shorthand expanded).</summary>
        public string Text { get; set; } = "";

        public string Topic => Intent + (Subject.Length > 0 ? ":" + Subject : "");

        /// <summary>A question about the game a bot can answer from what it knows.</summary>
        public bool AboutTheGame => Intent == ChatIntent.WhereBuy || Intent == ChatIntent.WhereHunt || Intent == ChatIntent.HowToGo
                                    || Intent == ChatIntent.Price || Intent == ChatIntent.Quest;

        public override string ToString() => $"{Topic}{(Named ? " (named)" : "")}";
    }

    /// <summary>Reads chat lines the way a player skims them: shorthand, keywords, and the names of things in the game.</summary>
    public static class ChatParser
    {
        private static readonly Dictionary<string, string> Shorthand = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["u"] = "you", ["ya"] = "you", ["ur"] = "your", ["r"] = "are", ["wanna"] = "want to", ["gonna"] = "going to", ["pls"] = "please",
            ["plz"] = "please", ["ne1"] = "anyone", ["any1"] = "anyone", ["some1"] = "someone", ["lvl"] = "level", ["lv"] = "level",
            ["thx"] = "thanks", ["ty"] = "thanks", ["tyvm"] = "thanks", ["thnx"] = "thanks", ["thanx"] = "thanks", ["pt"] = "party",
            ["wat"] = "what", ["wut"] = "what", ["whats"] = "what is", ["wheres"] = "where is", ["hows"] = "how is", ["im"] = "i am",
            ["dont"] = "do not", ["cant"] = "can not", ["k"] = "ok", ["kk"] = "ok", ["cya"] = "bye", ["gtg"] = "bye", ["g2g"] = "bye",
            ["cu"] = "bye", ["ppl"] = "people", ["n00b"] = "noob", ["nub"] = "noob", ["gj"] = "good job", ["nm"] = "nothing much",
            ["2"] = "to", ["4"] = "for", ["sry"] = "sorry",
        };

        private static readonly string[] Greetings = { "hi", "hello", "hey", "heya", "hiya", "yo", "ahoy", "greetings", "sup", "hail", "howdy", "o/", "hallo", "hola", "morning", "evening" };
        private static readonly string[] Farewells = { "bye", "goodbye", "farewell", "later", "laters", "gn", "good night", "see you", "take care", "fair winds" };
        private static readonly string[] QuestionWords = { "who", "what", "where", "when", "why", "how", "which", "anyone", "can", "does", "do", "is", "are", "any" };
        private static readonly string[] Insults = { "noob", "idiot", "stupid", "loser", "moron", "dumb", "shut up", "stfu", "suck", "sucks", "fool", "fuck", "wtf is wrong", "retard", "ugly", "go away", "lame" };
        private static readonly string[] Praise = { "nice", "cool", "awesome", "great", "good job", "well done", "pretty", "beautiful", "love your", "like your", "you rock", "respect", "impressive", "sweet", "amazing" };

        /// <summary>Lower case, punctuation to spaces (a question mark kept as a word), shorthand expanded, spaces collapsed.</summary>
        public static string Normalise(string text)
        {
            var sb = new StringBuilder(text.Length + 8);
            foreach (char ch in text.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(ch) || ch == ' ' || ch == '/') sb.Append(ch);
                else if (ch == '\'') continue;
                else if (ch == '?') sb.Append(" ? ");
                else sb.Append(' ');
            }
            var words = sb.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(w => Shorthand.TryGetValue(w, out string? full) ? full : w);
            return string.Join(" ", words);
        }

        public static bool HasWord(string text, string word)
        {
            if (word.Length == 0) return false;
            int i = 0;
            while ((i = text.IndexOf(word, i, StringComparison.Ordinal)) >= 0)
            {
                bool start = i == 0 || text[i - 1] == ' ';
                int end = i + word.Length;
                bool stop = end >= text.Length || text[end] == ' ';
                if (start && stop) return true;
                i = end;
            }
            return false;
        }

        private static bool Any(string text, IEnumerable<string> words) => words.Any(w => HasWord(text, w));

        public static ChatRead Read(string line, string botName, WorldAtlas atlas)
        {
            string text = Normalise(line);
            var read = new ChatRead { Text = text };
            string first = FirstName(botName);
            read.Named = first.Length >= 2 && HasWord(text, first);
            string[] words = text.Split(' ');
            read.Question = text.EndsWith("?", StringComparison.Ordinal) || words.Length > 0 && QuestionWords.Contains(words[0]) || read.Named && words.Length > 1 && QuestionWords.Contains(words[1]);
            ChatIndex index = ChatIndex.Of(atlas);

            bool where = HasWord(text, "where") || text.Contains("who sells") || text.Contains("anyone sell") || text.Contains("any shop");
            bool buy = Any(text, new[] { "buy", "get", "find", "purchase", "sells", "sell", "sold" });
            if (HasWord(text, "bot") && (HasWord(text, "you") || HasWord(text, "are")) && !HasWord(text, "boat")) read.Intent = ChatIntent.CalledBot;
            else if (Any(text, Insults) && (HasWord(text, "you") || HasWord(text, "your") || read.Named || words.Length <= 3)) read.Intent = ChatIntent.Insult;
            else if (where && buy && index.Item(text) is string item)
            {
                read.Intent = ChatIntent.WhereBuy;
                read.Subject = item;
            }
            else if ((where || HasWord(text, "hunt") || HasWord(text, "kill")) && index.Monster(text) is string monster)
            {
                read.Intent = ChatIntent.WhereHunt;
                read.Subject = monster;
            }
            else if (where && Any(text, new[] { "hunt", "level", "grind", "exp", "xp", "train", "farm" }))
            {
                read.Intent = ChatIntent.WhereHunt;
            }
            else if ((HasWord(text, "how") && Any(text, new[] { "get", "go", "sail", "reach", "find" }) || where || HasWord(text, "way")) && index.Place(text) is string place)
            {
                read.Intent = ChatIntent.HowToGo;
                read.Subject = place;
            }
            else if ((Any(text, new[] { "price", "prices", "cost", "costs", "worth", "cheap", "cheapest", "expensive" }) || text.Contains("how much")) && index.Item(text) is string priced)
            {
                read.Intent = ChatIntent.Price;
                read.Subject = priced;
            }
            else if (where && buy)
            {
                read.Intent = ChatIntent.WhereBuy; // a thing the bot does not know
            }
            else if (Any(text, new[] { "quest", "quests", "mission", "missions", "task", "tasks" }) && (read.Question || HasWord(text, "any") || HasWord(text, "need")))
            {
                read.Intent = ChatIntent.Quest;
            }
            else if (HasWord(text, "level") && (read.Question || HasWord(text, "your")) && !where)
            {
                read.Intent = ChatIntent.Level;
            }
            else if (Any(text, new[] { "party", "team", "group", "lfg", "lfp", "join me", "come with me", "hunt together", "go together" }))
            {
                read.Intent = ChatIntent.Party;
            }
            else if (Any(text, new[] { "trade", "wts", "wtb", "want to buy", "want to sell", "selling", "buying" }))
            {
                read.Intent = ChatIntent.Trade;
            }
            else if (text.Contains("what are you doing") || text.Contains("what you doing") || text.Contains("what are you up to") || text.Contains("what you up to")
                     || text.Contains("doing what") || text.Contains("been up to") || text.Contains("whatcha doing"))
            {
                read.Intent = ChatIntent.Doing;
            }
            else if (text.Contains("how are you") || text.Contains("how is it going") || text.Contains("how you doing") || text.Contains("how is life") || text.Contains("you ok"))
            {
                read.Intent = ChatIntent.HowAreYou;
            }
            else if (HasWord(text, "thanks") || HasWord(text, "thank"))
            {
                read.Intent = ChatIntent.Thanks;
            }
            else if (words.Length > 0 && (Greetings.Contains(words[0]) || read.Named && words.Length > 1 && Greetings.Contains(words[1]) || text.StartsWith("good morning", StringComparison.Ordinal) || text.StartsWith("good evening", StringComparison.Ordinal)))
            {
                read.Intent = ChatIntent.Greeting;
            }
            else if (Any(text, Farewells))
            {
                read.Intent = ChatIntent.Farewell;
            }
            else if (Any(text, Praise))
            {
                read.Intent = ChatIntent.Compliment;
            }
            else if (read.Question)
            {
                read.Intent = ChatIntent.Question;
            }
            else
            {
                read.Intent = text.Length > 0 ? ChatIntent.Chat : ChatIntent.None;
            }
            return read;
        }

        public static string FirstName(string name)
        {
            int space = name.IndexOf(' ');
            return (space > 0 ? name.Substring(0, space) : name).ToLowerInvariant();
        }
    }

    /// <summary>The names of things players ask about, from the world atlas: articles some shop sells, trade goods, monsters, places.</summary>
    internal sealed class ChatIndex
    {
        private static readonly object Sync = new object();
        private static readonly List<(WorldAtlas Atlas, ChatIndex Index)> Cache = new List<(WorldAtlas, ChatIndex)>();

        private readonly List<(string Name, string Key)> _items = new List<(string, string)>();
        private readonly List<(string Name, string Monster)> _monsters = new List<(string, string)>();
        private readonly List<(string Name, string Place)> _places = new List<(string, string)>();

        public static ChatIndex Of(WorldAtlas atlas)
        {
            lock (Sync)
            {
                foreach ((WorldAtlas a, ChatIndex i) in Cache)
                    if (ReferenceEquals(a, atlas)) return i;
                var index = new ChatIndex(atlas);
                Cache.Add((atlas, index));
                if (Cache.Count > 8) Cache.RemoveAt(0);
                return index;
            }
        }

        private ChatIndex(WorldAtlas atlas)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (AtlasNpc npc in atlas.Npcs)
                foreach (List<string> shelf in npc.Shop.Values)
                    foreach (string key in shelf) keys.Add(key);
            foreach (AtlasMarket market in atlas.Markets)
                foreach (string key in market.Produces.Keys) keys.Add(key);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string key in keys)
            {
                string name = atlas.DisplayName(key);
                if (name == key || name.Length < 3) continue;
                string lower = ChatParser.Normalise(name);
                if (seen.Add(lower)) _items.Add((lower, key));
            }
            foreach (string monster in atlas.Monsters.Select(m => m.Name).Where(n => n.Length >= 3).Distinct(StringComparer.OrdinalIgnoreCase))
                _monsters.Add((ChatParser.Normalise(monster), monster));
            foreach (AtlasMarket market in atlas.Markets)
                _places.Add((ChatParser.Normalise(market.Place), market.Place));
            foreach (AtlasScene scene in atlas.Scenes.Values)
                if (scene.Place.Length >= 4 && !_places.Any(p => p.Place == scene.Place) && !scene.Place.StartsWith("Colony", StringComparison.Ordinal)
                    && !scene.Place.StartsWith("High Seas", StringComparison.Ordinal))
                    _places.Add((ChatParser.Normalise(scene.Place), scene.Place));
            // longest names first: "high level sewing kit" before "sewing kit"
            _items.Sort((a, b) => b.Name.Length.CompareTo(a.Name.Length));
            _monsters.Sort((a, b) => b.Name.Length.CompareTo(a.Name.Length));
            _places.Sort((a, b) => b.Name.Length.CompareTo(a.Name.Length));
        }

        public string? Item(string text) => Find(text, _items);
        public string? Monster(string text) => Find(text, _monsters);
        public string? Place(string text) => Find(text, _places);

        /// <summary>The longest name said in full (plurals too); failing that, a name whose last word (4+ letters) was said.</summary>
        private static string? Find(string text, List<(string Name, string Value)> names)
        {
            foreach ((string name, string value) in names)
                if (Said(text, name)) return value;
            foreach ((string name, string value) in names)
            {
                int space = name.LastIndexOf(' ');
                if (space < 0) continue;
                string head = name.Substring(space + 1);
                if (head.Length >= 4 && Said(text, head)) return value;
            }
            return null;
        }

        private static bool Said(string text, string name)
            => ChatParser.HasWord(text, name) || ChatParser.HasWord(text, name + "s") || ChatParser.HasWord(text, name + "es")
               || name.EndsWith("y", StringComparison.Ordinal) && ChatParser.HasWord(text, name.Substring(0, name.Length - 1) + "ies");
    }

    /// <summary>
    /// What a player of the time would tell another from experience: where a shop sells something, where a monster lives, which
    /// way a port lies, what a good costs and where it is cheap, who has work. Everything comes from the world atlas (the
    /// server's own data: shops, spawns, quests, the trade-goods markets) and the host's market ledger, so answers are true.
    /// </summary>
    public static class BotKnowledge
    {
        public static string SceneLabel(WorldAtlas atlas, int scene) => atlas.NameOf(scene);

        public static string PlaceOf(WorldAtlas atlas, int scene)
            => atlas.Scenes.TryGetValue(scene, out AtlasScene? info) && info.Place.Length > 0 ? info.Place : atlas.NameOf(scene);

        /// <summary>Where to buy an article: a shop of this port first, else the nearest port that has one; trade goods: the
        /// cheapest trader. Null when no shop in the data sells it.</summary>
        public static string? WhereToBuy(WorldAtlas atlas, int scene, string key, Func<string, long>? market = null)
        {
            string name = atlas.DisplayName(key);
            int here = WorldAtlas.PortOf(scene);
            List<AtlasNpc> sellers = atlas.Npcs.Where(n => n.Shop.Any(s => s.Key != ViewIdTradeGoods && s.Value.Contains(key))).ToList();
            if (sellers.Count > 0)
            {
                AtlasNpc? local = sellers.FirstOrDefault(n => WorldAtlas.PortOf(n.Scene) == here);
                int price = atlas.PriceOf(key);
                // short enough for one chat line (BotContext wraps at 64 characters)
                string cost = price > 0 ? $", {price} silver" : "";
                if (local != null) return $"{name}: {local.Name} in {SceneLabel(atlas, local.Scene)}{cost}";
                AtlasNpc far = sellers.OrderBy(n => Distance(atlas, here, WorldAtlas.PortOf(n.Scene))).First();
                return $"not here. {far.Name} in {SceneLabel(atlas, far.Scene)}{cost}";
            }
            var producers = atlas.Markets.Where(m => m.Produces.ContainsKey(key)).OrderBy(m => m.Produces[key]).ToList();
            if (producers.Count > 0)
            {
                AtlasMarket cheapest = producers[0];
                AtlasMarket? local = producers.FirstOrDefault(m => m.Is(here));
                if (local != null && local != cheapest)
                    return $"{name}? the trader here has it for {local.Produces[key]}, but {cheapest.Place} sells it for {cheapest.Produces[key]}";
                return $"{name}? trader in {cheapest.Place}, around {cheapest.Produces[key]} each";
            }
            long lately = market?.Invoke(key) ?? 0;
            return lately > 0 ? $"no shop has {name}, try the stalls. goes for about {lately}" : null;
        }

        /// <summary>What a good or article costs: trade goods at their producers, articles in the shop and on the market.</summary>
        public static string? PriceOf(WorldAtlas atlas, int scene, string key, Func<string, long>? market = null)
        {
            string name = atlas.DisplayName(key);
            var producers = atlas.Markets.Where(m => m.Produces.ContainsKey(key)).OrderBy(m => m.Produces[key]).ToList();
            long lately = market?.Invoke(key) ?? 0;
            if (producers.Count > 0)
            {
                string where = string.Join(", ", producers.Take(2).Select(m => $"{m.Place} {m.Produces[key]}"));
                return producers.Count > 1 ? $"{name} is cheapest in {where}. sells better far away" : $"{name} only comes from {where}. sells better far away";
            }
            int price = atlas.PriceOf(key);
            if (price <= 0 && lately <= 0) return null;
            if (lately > 0 && price > 0) return $"{name} is {price} in the shop, stalls had it around {lately} lately";
            return lately > 0 ? $"{name} goes for about {lately} on the stalls" : $"{name} is {price} silver in the shop";
        }

        /// <summary>Where a monster lives (this port first), with its level.</summary>
        public static string? WhereToHunt(WorldAtlas atlas, int scene, string monster)
        {
            int here = WorldAtlas.PortOf(scene);
            List<AtlasMonster> spawns = atlas.Monsters.Where(m => string.Equals(m.Name, monster, StringComparison.OrdinalIgnoreCase)).ToList();
            if (spawns.Count == 0) return null;
            AtlasMonster best = spawns.FirstOrDefault(m => WorldAtlas.PortOf(m.Scene) == here) ?? spawns.OrderBy(m => Distance(atlas, here, WorldAtlas.PortOf(m.Scene))).First();
            string plural = Plural(best.Name);
            string aggro = best.Aggressive ? ", they attack on sight" : "";
            return $"{plural} are in {SceneLabel(atlas, best.Scene)}, level {best.Level}{aggro}";
        }

        /// <summary>A hunting ground for someone of this total level (the grind rule: monsters up to total level / 6) near here.</summary>
        public static string? WhereToLevel(WorldAtlas atlas, int scene, int totalLevel)
        {
            int here = WorldAtlas.PortOf(scene);
            int cap = Math.Max(3, totalLevel / 6);
            AtlasMonster? best = atlas.Monsters.Where(m => WorldAtlas.PortOf(m.Scene) == here && m.Level > 0 && m.Level <= cap && !WorldAtlas.IsSeaKind(atlas.KindOf(m.Scene)))
                .OrderByDescending(m => m.Level).FirstOrDefault();
            if (best == null) return null;
            return $"try the {Plural(best.Name)} in {SceneLabel(atlas, best.Scene)}, level {best.Level}";
        }

        /// <summary>Which way a port lies from here (world map positions of the markets).</summary>
        public static string? HowToGet(WorldAtlas atlas, int scene, string place)
        {
            int here = WorldAtlas.PortOf(scene);
            AtlasMarket? from = atlas.MarketOf(here);
            AtlasMarket? to = atlas.Markets.FirstOrDefault(m => string.Equals(m.Place, place, StringComparison.OrdinalIgnoreCase));
            AtlasScene? land = atlas.Scenes.Values.FirstOrDefault(s => string.Equals(s.Place, place, StringComparison.OrdinalIgnoreCase));
            if (from != null && to == from || land != null && WorldAtlas.PortOf(land.Id) == here) return $"you are in {place} already lol";
            if (to == null)
                return land != null ? $"{place}? sail from the docks, the docker knows the way" : null;
            if (from == null) return $"{place}? get a ship at the docks and ask the docker";
            if (from.Map != to.Map) return to.Map > from.Map ? $"{to.Place} is way out east, past Suez. long trip" : $"{to.Place} is way back west. long trip";
            float dx = to.X - from.X, dz = to.Z - from.Z;
            string ns = dz < -60 ? "north" : dz > 60 ? "south" : "";
            string ew = dx > 60 ? "west" : dx < -60 ? "east" : "";
            string dir = ns + ew;
            if (dir.Length == 0) dir = "close by";
            double far = Math.Sqrt(dx * dx + dz * dz);
            string trip = far < 150 ? "short hop" : far < 400 ? "not far" : "long trip, bring food";
            return $"{to.Place}? sail from the docks, it's {dir} of {from.Place}. {trip}";
        }

        /// <summary>Quests on offer at this port (quest givers of the atlas quest book), not the gated ones.</summary>
        public static string? Quests(WorldAtlas atlas, int scene, Random random)
        {
            int here = WorldAtlas.PortOf(scene);
            var npcs = atlas.Npcs.Where(n => WorldAtlas.PortOf(n.Scene) == here).ToDictionary(n => n.Id, n => n);
            List<AtlasQuest> open = atlas.Quests.Values.Where(q => !q.Gated && q.Prerequisites.Count == 0 && npcs.ContainsKey(q.Giver)).ToList();
            if (open.Count == 0) return null;
            AtlasQuest quest = open[random.Next(open.Count)];
            AtlasNpc giver = npcs[quest.Giver];
            return $"{(giver.PersonalName.Length > 0 ? giver.Called : "the " + giver.Name)} in {SceneLabel(atlas, giver.Scene)} has work, '{quest.Name}'";
        }

        private const int ViewIdTradeGoods = OpenVCO.Protocol.ViewId.TradeGoods;

        private static double Distance(WorldAtlas atlas, int portA, int portB)
        {
            if (portA == portB) return 0;
            AtlasMarket? a = atlas.MarketOf(portA), b = atlas.MarketOf(portB);
            if (a == null || b == null) return 1e6 + Math.Abs(portA - portB);
            if (a.Map != b.Map) return 5e5;
            return Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
        }

        public static string Plural(string name)
        {
            string lower = name.ToLowerInvariant();
            if (lower.EndsWith("s", StringComparison.Ordinal)) return lower;
            if (lower.EndsWith("y", StringComparison.Ordinal) && lower.Length > 2 && "aeiou".IndexOf(lower[lower.Length - 2]) < 0) return lower.Substring(0, lower.Length - 1) + "ies";
            return lower + (lower.EndsWith("sh", StringComparison.Ordinal) || lower.EndsWith("ch", StringComparison.Ordinal) ? "es" : "s");
        }
    }

    /// <summary>
    /// How a bot types. Lines are written in the casual chat of a 2007 MMO (lower case, "u", "lol", "np"); the persona sets the
    /// tone (grinders terse, socialites friendly, traders talk numbers, pirates gruff) and about one bot in four types properly
    /// (capitals, full words), a fixed draw per name.
    /// </summary>
    public static class Voice
    {
        public enum Tone { Plain, Terse, Friendly, Business, Gruff }

        public static Tone ToneOf(Persona? persona)
        {
            switch (persona?.Key ?? "")
            {
                case "grinder": return Tone.Terse;
                case "socialite": return Tone.Friendly;
                case "trader": return Tone.Business;
                case "pirate": return Tone.Gruff;
                default: return Tone.Plain;
            }
        }

        /// <summary>Types properly (capitals, "you" not "u"): a fixed draw per bot name.</summary>
        public static bool Proper(string bot) => GreetingEtiquette.Draw(bot + "#typing") < 0.25;

        /// <summary>The line as this bot would type it.</summary>
        public static string Style(BotContext c, string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return line;
            line = line.Trim();
            Tone tone = ToneOf(c.Persona);
            if (tone == Tone.Terse)
            {
                line = line.Replace(" you ", " u ").Replace("you ", "u ").Replace(" your ", " ur ").Replace("!", "");
                if (line.EndsWith(".", StringComparison.Ordinal)) line = line.TrimEnd('.');
            }
            if (tone == Tone.Friendly && !line.EndsWith(")", StringComparison.Ordinal) && !line.EndsWith("?", StringComparison.Ordinal) && c.Random.NextDouble() < 0.25)
                line += c.Random.NextDouble() < 0.7 ? " :)" : " ^^";
            if (Proper(c.See.Name.Length > 0 ? c.See.Name : c.Name))
            {
                line = (" " + line + " ").Replace(" u ", " you ").Replace(" ur ", " your ").Replace(" im ", " I'm ").Replace(" i ", " I ")
                    .Replace(" dont ", " don't ").Replace(" cant ", " can't ").Replace(" its ", " it's ").Trim();
                if (line.Length > 0 && char.IsLetter(line[0])) line = char.ToUpperInvariant(line[0]) + line.Substring(1);
                char last = line[line.Length - 1];
                if (char.IsLetterOrDigit(last)) line += ".";
            }
            return line;
        }

        /// <summary>One of the options, avoiding the bot's last few lines.</summary>
        public static string Pick(BotContext c, params string[] options)
        {
            if (options.Length == 0) return "";
            if (!(c.Memory.TryGetValue(RecentKey, out object? value) && value is List<string> recent))
                c.Memory[RecentKey] = recent = new List<string>();
            List<string> fresh = options.Where(o => !recent.Contains(o)).ToList();
            string pick = fresh.Count > 0 ? fresh[c.Random.Next(fresh.Count)] : options[c.Random.Next(options.Length)];
            recent.Add(pick);
            if (recent.Count > 8) recent.RemoveAt(0);
            return pick;
        }

        private const string RecentKey = "Voice.Recent";
    }

    /// <summary>
    /// What a bot remembers of the players it talked to: when, about what, how friendly it went. Shared by the bots of one
    /// process (keyed by bot and player), so a population bot that is demoted and promoted again still knows you. Players who
    /// keep the bot on their friend list are remembered for <see cref="FriendDays"/>, others for <see cref="MemoryDays"/>.
    /// The population host saves them with its store (<see cref="Export"/> / <see cref="Import"/>), so a restart remembers.
    /// </summary>
    public static class Acquaintances
    {
        public sealed class Memory
        {
            /// <summary>The bot that remembers (saved with the population store).</summary>
            public string Bot { get; set; } = "";
            public string Player { get; set; } = "";
            public DateTime FirstMet { get; set; }
            public DateTime LastTalk { get; set; }
            public string LastTopic { get; set; } = "";
            public string LastSubject { get; set; } = "";
            /// <summary>-5 (grudge) .. +5 (good friend).</summary>
            public double Friendliness { get; set; }
            public int Talks { get; set; }
            public bool Friend { get; set; }
            /// <summary>The bot greeted this player by name at this time.</summary>
            public DateTime LastGreeted { get; set; }
        }

        public static double MemoryDays { get; set; } = 3;
        public static double FriendDays { get; set; } = 30;
        public static int Capacity { get; set; } = 20000;
        public static Func<DateTime> Clock { get; set; } = () => OpenVCO.Protocol.GameClock.UtcNow;

        private static readonly object Sync = new object();
        private static readonly Dictionary<string, Memory> Book = new Dictionary<string, Memory>(StringComparer.OrdinalIgnoreCase);

        private static string Key(string bot, string player) => bot + "\u0001" + player;

        /// <summary>The bot's memory of the player, null when it never met him or forgot.</summary>
        public static Memory? Recall(string bot, string player)
        {
            DateTime now = Clock();
            lock (Sync)
            {
                if (!Book.TryGetValue(Key(bot, player), out Memory? m)) return null;
                if ((now - m.LastTalk).TotalDays > (m.Friend ? FriendDays : MemoryDays))
                {
                    Book.Remove(Key(bot, player));
                    return null;
                }
                return m;
            }
        }

        /// <summary>Notes a talk: topic, subject and the change in friendliness.</summary>
        public static Memory Remember(string bot, string player, string topic, string subject, double friendliness, bool friend)
        {
            DateTime now = Clock();
            lock (Sync)
            {
                if (!Book.TryGetValue(Key(bot, player), out Memory? m) || (now - m.LastTalk).TotalDays > (m.Friend ? FriendDays : MemoryDays))
                    Book[Key(bot, player)] = m = new Memory { Bot = bot, Player = player, FirstMet = now };
                m.LastTalk = now;
                if (topic.Length > 0)
                {
                    m.LastTopic = topic;
                    m.LastSubject = subject;
                }
                m.Friendliness = Math.Max(-5, Math.Min(5, m.Friendliness + friendliness));
                m.Talks++;
                m.Friend |= friend;
                if (Book.Count > Capacity)
                {
                    foreach (string old in Book.OrderBy(p => p.Value.LastTalk).Take(Book.Count / 10).Select(p => p.Key).ToList()) Book.Remove(old);
                }
                return m;
            }
        }

        public static void MarkGreeted(string bot, string player)
        {
            lock (Sync)
            {
                if (Book.TryGetValue(Key(bot, player), out Memory? m)) m.LastGreeted = Clock();
            }
        }

        public static int Count
        {
            get { lock (Sync) return Book.Count; }
        }

        /// <summary>The memories to save (the bots <paramref name="keep"/> selects), expired ones left out: the population store
        /// keeps them across server restarts.</summary>
        public static List<Memory> Export(Func<string, bool> keep)
        {
            DateTime now = Clock();
            lock (Sync)
                return Book.Values.Where(m => keep(m.Bot) && (now - m.LastTalk).TotalDays <= (m.Friend ? FriendDays : MemoryDays))
                    .OrderByDescending(m => m.LastTalk).Take(Capacity)
                    .Select(m => new Memory
                    {
                        Bot = m.Bot, Player = m.Player, FirstMet = m.FirstMet, LastTalk = m.LastTalk, LastTopic = m.LastTopic, LastSubject = m.LastSubject,
                        Friendliness = m.Friendliness, Talks = m.Talks, Friend = m.Friend, LastGreeted = m.LastGreeted,
                    }).ToList();
        }

        /// <summary>Loads saved memories (expired ones dropped; a newer one in memory wins). Returns how many were taken.</summary>
        public static int Import(IEnumerable<Memory>? saved)
        {
            if (saved == null) return 0;
            DateTime now = Clock();
            int taken = 0;
            lock (Sync)
                foreach (Memory m in saved)
                {
                    if (m.Bot.Length == 0 || m.Player.Length == 0 || (now - m.LastTalk).TotalDays > (m.Friend ? FriendDays : MemoryDays)) continue;
                    string key = Key(m.Bot, m.Player);
                    if (Book.TryGetValue(key, out Memory? have) && have.LastTalk >= m.LastTalk) continue;
                    Book[key] = m;
                    taken++;
                }
            return taken;
        }

        public static void Reset()
        {
            lock (Sync) Book.Clear();
        }
    }

    /// <summary>
    /// Chat limits shared by the bots of one process, so bots sound like a few players and not a chat channel: a bot speaks at
    /// most every <see cref="BotGapSeconds"/> and <see cref="BotLinesPerMinute"/> times a minute; all bots together say at
    /// most <see cref="AreaLinesPerMinute"/> lines a minute within <see cref="AreaRadius"/> m of a spot; one line said near
    /// several bots is answered by one of them (the best bid in <see cref="BidSeconds"/>: whoever was named, else the nearest),
    /// and a reaction to one event (a level-up, a knock-out) comes from one bot.
    /// </summary>
    public static class ChatBoard
    {
        public static double BotGapSeconds { get; set; } = 4;
        public static int BotLinesPerMinute { get; set; } = 4;
        public static int AreaLinesPerMinute { get; set; } = 6;
        public static float AreaRadius { get; set; } = 25f;
        public static double BidSeconds { get; set; } = 0.8;
        public static Func<DateTime> Clock { get; set; } = () => OpenVCO.Protocol.GameClock.UtcNow;

        private static readonly object Sync = new object();
        private static readonly Dictionary<string, List<DateTime>> BotLines = new Dictionary<string, List<DateTime>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<int, List<(DateTime At, float X, float Z)>> SceneLines = new Dictionary<int, List<(DateTime, float, float)>>();
        private static readonly Dictionary<string, (DateTime Opened, string Best, double Priority)> Bids = new Dictionary<string, (DateTime, string, double)>(StringComparer.Ordinal);
        private static readonly Dictionary<string, DateTime> Claims = new Dictionary<string, DateTime>(StringComparer.Ordinal);

        public static int Said { get; private set; }
        public static int Refused { get; private set; }

        /// <summary>Whether the bot may say a line here now (no state change).</summary>
        public static bool MaySpeak(string bot, int scene, float x, float z)
        {
            DateTime now = Clock();
            lock (Sync) return Allowed(bot, scene, x, z, now);
        }

        /// <summary>Claims a line for the bot at this spot (true = say it); counts it against the limits.</summary>
        public static bool TrySpeak(string bot, int scene, float x, float z)
        {
            DateTime now = Clock();
            lock (Sync)
            {
                if (!Allowed(bot, scene, x, z, now))
                {
                    Refused++;
                    return false;
                }
                if (!BotLines.TryGetValue(bot, out List<DateTime>? mine)) BotLines[bot] = mine = new List<DateTime>();
                mine.Add(now);
                if (!SceneLines.TryGetValue(scene, out var lines)) SceneLines[scene] = lines = new List<(DateTime, float, float)>();
                lines.Add((now, x, z));
                Said++;
                return true;
            }
        }

        private static bool Allowed(string bot, int scene, float x, float z, DateTime now)
        {
            if (BotLines.TryGetValue(bot, out List<DateTime>? mine))
            {
                mine.RemoveAll(t => (now - t).TotalSeconds >= 60);
                if (mine.Count >= BotLinesPerMinute) return false;
                if (mine.Count > 0 && (now - mine[mine.Count - 1]).TotalSeconds < BotGapSeconds) return false;
            }
            if (SceneLines.TryGetValue(scene, out var lines))
            {
                lines.RemoveAll(l => (now - l.At).TotalSeconds >= 60);
                float r2 = AreaRadius * AreaRadius;
                if (lines.Count(l => (l.X - x) * (l.X - x) + (l.Z - z) * (l.Z - z) <= r2) >= AreaLinesPerMinute) return false;
            }
            return true;
        }

        /// <summary>Bids to answer a line (lower priority wins); the bidding stays open <see cref="BidSeconds"/>.</summary>
        public static void Bid(string line, string bot, double priority)
        {
            DateTime now = Clock();
            lock (Sync)
            {
                if (Bids.Count > 500)
                    foreach (string old in Bids.Where(b => (now - b.Value.Opened).TotalSeconds > 30).Select(b => b.Key).ToList()) Bids.Remove(old);
                if (!Bids.TryGetValue(line, out var bid) || (now - bid.Opened).TotalSeconds > 10)
                    Bids[line] = (now, bot, priority);
                else if (priority < bid.Priority)
                    Bids[line] = (bid.Opened, bot, priority);
            }
        }

        /// <summary>The bidding for a line is over (null: still open) and whether this bot won it.</summary>
        public static bool? Won(string line, string bot)
        {
            DateTime now = Clock();
            lock (Sync)
            {
                if (!Bids.TryGetValue(line, out var bid)) return false;
                if ((now - bid.Opened).TotalSeconds < BidSeconds) return null;
                return string.Equals(bid.Best, bot, StringComparison.OrdinalIgnoreCase);
            }
        }

        /// <summary>Claims an event for one reaction across all bots for the given seconds (true = this bot reacts).</summary>
        public static bool Claim(string what, double seconds)
        {
            DateTime now = Clock();
            lock (Sync)
            {
                if (Claims.TryGetValue(what, out DateTime at) && (now - at).TotalSeconds < seconds) return false;
                Claims[what] = now;
                if (Claims.Count > 2000)
                    foreach (string old in Claims.Where(c => (now - c.Value).TotalMinutes > 60).Select(c => c.Key).ToList()) Claims.Remove(old);
                return true;
            }
        }

        public static void Reset()
        {
            lock (Sync)
            {
                BotLines.Clear();
                SceneLines.Clear();
                Bids.Clear();
                Claims.Clear();
                Said = 0;
                Refused = 0;
            }
        }
    }

    /// <summary>
    /// A bot's side of conversations with players: lines said near it ("say") and whispers. Lines that name the bot are always
    /// answered (a short guard against name spam); greetings, questions about the game, party and trade asks are answered by
    /// one bot in earshot (<see cref="ChatBoard"/> bids), if its persona feels like it; small talk only when named or right next
    /// to the speaker. Replies come after a typing delay, face the speaker, use the game data and remember the player.
    /// Other bots of the process are never answered (no echo loops); they talk among themselves in <see cref="GroupTalk"/>.
    /// </summary>
    public sealed class Conversation
    {
        /// <summary>Off: lines said near the bot are not answered (whispers still are, by SocialReflex).</summary>
        public static bool Enabled { get; set; } = true;

        /// <summary>Metres within which a bot hears a line said nearby (the server's say range is larger).</summary>
        public const float HearRange = 15f;

        private sealed class Pending
        {
            public HeardLine Line = null!;
            public ChatRead Read = null!;
            public string BidKey = "";
            public double DecideAt;
            public double SayAt;
            public string Reply = "";
            public Action? Then;
            /// <summary>When Then was done: the words follow once a refusal could come back.</summary>
            public double DoneAt = double.NaN;
            /// <summary>The local model's rephrasing (null: none asked), its prompt and how long the bot waits for it.</summary>
            public System.Threading.Tasks.Task<string?>? Rewrite;
            public ChatPrompt? Prompt;
            public double RewriteUntil;
        }

        /// <summary>Lines the local model wrote that were said / its answers rejected or too late (diagnostics, tests).</summary>
        public int ModelLines { get; private set; }
        public int ModelFallbacks { get; private set; }

        private readonly List<Pending> _pending = new List<Pending>();
        private double _lastNamedReply = double.NegativeInfinity;
        private readonly Dictionary<string, (string Topic, double At, int Times)> _asked = new Dictionary<string, (string, double, int)>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, double> _greetedBack = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Opens a trade with a player (SocialReflex's trade window handling).</summary>
        public Action<BotContext, string>? OpenTrade { get; set; }

        public int Answered { get; private set; }

        /// <summary>A line said near the bot.</summary>
        public void OnSaid(BotContext c, HeardLine line)
        {
            if (!Enabled || GreetingEtiquette.IsBot(line.Speaker) || string.Equals(line.Speaker, c.See.Name, StringComparison.OrdinalIgnoreCase)) return;
            Entity? speaker = c.See.FindPlayer(line.Speaker);
            float distance = speaker != null ? c.See.DistanceTo(speaker) : HearRange;
            if (distance > HearRange) return;
            if (distance <= 6) c.Memory[LoiterBehaviour.SpokenToKey] = c.Time;
            ChatRead read = ChatParser.Read(line.Text, c.See.Name, c.Atlas);
            Acquaintances.Memory? known = Acquaintances.Recall(c.See.Name, line.Speaker);
            if (known != null && known.Friendliness <= -4 && !read.Named) return; // holds a grudge
            double chatty = c.Persona?.Chattiness ?? 0.3;
            double want;
            switch (read.Intent)
            {
                case ChatIntent.None: return;
                case ChatIntent.Greeting:
                    if (!read.Named)
                    {
                        if (_greetedBack.TryGetValue(line.Speaker, out double since) && c.Time - since < 600) return;
                        want = known != null ? 0.9 : chatty;
                    }
                    else want = 1;
                    break;
                case ChatIntent.WhereBuy:
                case ChatIntent.WhereHunt:
                case ChatIntent.HowToGo:
                case ChatIntent.Price:
                case ChatIntent.Quest:
                    want = read.Named ? 1 : 0.55 + 0.45 * chatty;
                    break;
                case ChatIntent.Party:
                case ChatIntent.Trade:
                case ChatIntent.Level:
                case ChatIntent.Doing:
                case ChatIntent.HowAreYou:
                case ChatIntent.Compliment:
                case ChatIntent.Insult:
                case ChatIntent.CalledBot:
                case ChatIntent.Thanks:
                case ChatIntent.Farewell:
                    want = read.Named ? 1 : distance <= 6 ? 0.3 + 0.6 * chatty : 0;
                    break;
                case ChatIntent.Question:
                    want = read.Named ? 1 : distance <= 6 ? chatty * 0.6 : 0;
                    break;
                default:
                    want = read.Named ? 0.9 : 0;
                    break;
            }
            if (read.Named && c.Time - _lastNamedReply < 8) return; // "marco marco marco"
            if (want <= 0 || c.Random.NextDouble() >= want) return;
            // one bot answers a line: the one named, else the nearest (with a little chance), friends of the speaker first
            double priority = (read.Named ? -1000 : 0) + distance + c.Random.NextDouble() * 3 - (known != null ? 2 : 0);
            string key = line.Speaker + "\u0001" + read.Text + "\u0001" + c.See.SceneId.ToString(CultureInfo.InvariantCulture);
            ChatBoard.Bid(key, c.See.Name, priority);
            _pending.Add(new Pending { Line = line, Read = read, BidKey = key, DecideAt = c.Time + ChatBoard.BidSeconds + 0.05 });
        }

        /// <summary>A whisper the social reflex did not treat as a command: always answered, privately, after a short pause.</summary>
        /// <param name="then">to do before the answer is sent (a party invite, a trade), null when it is words only</param>
        public string Whispered(BotContext c, HeardLine line, out Action? then)
        {
            ChatRead read = ChatParser.Read(line.Text, c.See.Name, c.Atlas);
            read.Named = true;
            string reply = Compose(c, line, read, out then, whisper: true);
            return reply.Length > 0 ? reply : Voice.Pick(c, "hm?", "what do you mean?", "huh", "not sure what u mean");
        }

        /// <summary>Decides bids and sends replies whose typing time is over; call every tick.</summary>
        public void Tick(BotContext c)
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                Pending p = _pending[i];
                if (p.Reply.Length == 0)
                {
                    if (c.Time < p.DecideAt) continue;
                    bool? won = ChatBoard.Won(p.BidKey, c.See.Name);
                    if (won == null) continue;
                    if (won == false || c.Time - p.Line.Time > 20
                        // a "hi" to nobody in particular: GreetingEtiquette's answers per greeting (30 s window) still hold
                        || p.Read.Intent == ChatIntent.Greeting && !p.Read.Named && !GreetingEtiquette.MayAnswerGreeting(p.Line.Speaker, c.See.SceneId))
                    {
                        _pending.RemoveAt(i);
                        continue;
                    }
                    string reply = Compose(c, p.Line, p.Read, out Action? then, whisper: false);
                    if (reply.Length == 0)
                    {
                        _pending.RemoveAt(i);
                        continue;
                    }
                    p.Reply = Voice.Style(c, reply);
                    p.Then = then;
                    if (c.ChatComposer is { } composer)
                    {
                        // the local model may rephrase the answer while the bot "types"; the template line is the fallback
                        p.Prompt = PromptFor(c, p.Line, p.Read, p.Reply);
                        try
                        {
                            p.Rewrite = composer.ComposeAsync(p.Prompt);
                            p.RewriteUntil = c.Time + composer.TimeoutSeconds;
                        }
                        catch (Exception exception) when (!(exception is OutOfMemoryException))
                        {
                            p.Rewrite = null;
                        }
                    }
                    // typing: a beat to read, then about 0.06 s a character, a little random
                    p.SayAt = c.Time + 0.8 + p.Reply.Length * 0.06 + c.Random.NextDouble() * 1.2;
                    WaitForPlayerBehaviour.Talk(c, p.Line.Speaker);
                    Face(c, p.Line.Speaker);
                    continue;
                }
                if (c.Time < p.SayAt) continue;
                if (p.Rewrite != null)
                {
                    if (!p.Rewrite.IsCompleted && c.Time < p.RewriteUntil) continue; // still "typing", never blocks the loop
                    string? better = p.Rewrite.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? ChatFilter.Accept(p.Rewrite.Result, p.Prompt!) : null;
                    if (better != null)
                    {
                        p.Reply = better;
                        ModelLines++;
                    }
                    else ModelFallbacks++;
                    p.Rewrite = null;
                }
                if (double.IsNaN(p.DoneAt))
                {
                    (float x, float z) = c.See.Position;
                    if (!ChatBoard.TrySpeak(c.See.Name, c.See.SceneId, x, z) && !p.Read.Named)
                    {
                        _pending.RemoveAt(i);
                        continue;
                    }
                    p.DoneAt = c.Time;
                    if (p.Then != null)
                    {
                        p.Then();
                        p.SayAt = c.Time + AnswerSeconds;
                        continue;
                    }
                }
                _pending.RemoveAt(i);
                if (p.Then != null && Refusal(c, p.Line.Speaker, p.DoneAt) is { } refused) p.Reply = refused;
                c.Say(p.Reply);
                Answered++;
                if (p.Read.Named) _lastNamedReply = c.Time;
                if (p.Read.Intent == ChatIntent.Greeting) _greetedBack[p.Line.Speaker] = c.Time;
                c.Log($"says to {p.Line.Speaker} ({p.Read}): {p.Reply}");
            }
        }

        /// <summary>How long a bot that sent an invitation or a trade request waits for the player's settings to refuse it before it says so.</summary>
        public const double AnswerSeconds = 1.5;

        /// <summary>What a bot says instead when the settings of the player who asked refused it; null when they did not.</summary>
        public static string? Refusal(BotContext c, string player, double since) => c.See.RefusedBy(player, since) switch
        {
            false => "Your settings refuse team invitations (Ctrl+Q).",
            true => "Your settings refuse trade requests (Ctrl+Q).",
            _ => null,
        };

        private static void Face(BotContext c, string player)
        {
            Entity? who = c.See.FindPlayer(player);
            if (who == null || c.See.IsMoving || c.Memory.TryGetValue(LoiterBehaviour.SeatedKey, out object? seated) && seated is true) return;
            (float px, float pz) = who.PositionAt(GameClient.Now);
            (float x, float z) = c.See.Position;
            if (!LoiterBehaviour.Calm.Contains(c.Stats.Behaviour)) return; // a step to turn would break a walk or a fight
            IdleSpots.Face(c, IdleSpots.HeadingTo(x, z, px, pz), 0.25f);
        }

        /// <summary>The reply (empty: say nothing) and what to do once it is said (a party invite, a trade).</summary>
        public string Compose(BotContext c, HeardLine line, ChatRead read, out Action? then, bool whisper)
        {
            then = null;
            string who = line.Speaker;
            string me = c.See.Name;
            bool friend = c.FriendOf?.Invoke(who) ?? false;
            Acquaintances.Memory? known = Acquaintances.Recall(me, who);
            double warmth = (known?.Friendliness ?? 0) + (friend ? 2 : 0);
            Voice.Tone tone = Voice.ToneOf(c.Persona);
            int scene = c.See.SceneId;
            WorldAtlas atlas = c.Atlas;

            // the same question again within two minutes: one "i just said", then silence
            if (_asked.TryGetValue(who, out var asked) && asked.Topic == read.Topic && c.Time - asked.At < 120 && read.Intent != ChatIntent.Greeting && !whisper)
            {
                _asked[who] = (asked.Topic, c.Time, asked.Times + 1);
                return asked.Times == 1 ? Voice.Pick(c, "i just told you", "see above", "read up lol", "already said") : "";
            }
            _asked[who] = (read.Topic, c.Time, 1);
            if (_asked.Count > 200) _asked.Clear();

            double delta = 0.2;
            string reply;
            switch (read.Intent)
            {
                case ChatIntent.Greeting:
                {
                    string name = who;
                    if (known != null && known.Talks > 0)
                    {
                        string follow = FollowUp(c, known);
                        reply = Voice.Pick(c, $"hey {name}!", $"{name}! back again", $"oh hi {name}", $"yo {name}, good to see you") + (follow.Length > 0 ? " " + follow : "");
                    }
                    else reply = tone switch
                    {
                        Voice.Tone.Terse => Voice.Pick(c, "hi", "yo", "hey", "o/"),
                        Voice.Tone.Friendly => Voice.Pick(c, $"hi {name}!", "hello there", $"hey {name}, welcome to {Chatter.Place(c)}", "heya"),
                        Voice.Tone.Gruff => Voice.Pick(c, "ahoy", "yo", "hey"),
                        Voice.Tone.Business => Voice.Pick(c, "hello", $"hi {name}", "hey there"),
                        _ => Voice.Pick(c, "hi", "hey", "hello", $"hi {name}"),
                    };
                    break;
                }
                case ChatIntent.Farewell:
                    reply = Voice.Pick(c, "bye", "cya", "take care", "fair winds", "later");
                    break;
                case ChatIntent.Thanks:
                    reply = Voice.Pick(c, "np", "no problem", "anytime", "np :)", "you're welcome");
                    delta = 1;
                    break;
                case ChatIntent.HowAreYou:
                    reply = Voice.Pick(c, "good, you?", "not bad, busy", "tired lol", "fine thx", "ok, just " + Doing(c));
                    break;
                case ChatIntent.Doing:
                    reply = Voice.Pick(c, "just ", "", "") + Doing(c) + (BotDiary.Latest(c) is string done ? Voice.Pick(c, $". {done}", "", "") : "");
                    break;
                case ChatIntent.Level:
                {
                    int level = c.See.TotalLevel;
                    string best = c.See.Skills().OrderByDescending(s => s.Level).Select(s => atlas.DisplayName(s.Name)).FirstOrDefault() ?? "";
                    reply = best.Length > 0 && best != "" ? $"total {level}, mostly {best.ToLowerInvariant()}" : $"total {level}";
                    if (level < 40) reply += Voice.Pick(c, ", still a newbie", "", " lol");
                    break;
                }
                case ChatIntent.Party:
                    if (c.Persona?.AcceptParties ?? true)
                    {
                        if (c.See.InTeam) reply = Voice.Pick(c, "already in a team sry", "got a group already");
                        else if (c.See.AtSea) reply = "at sea right now, find me ashore";
                        else
                        {
                            reply = Voice.Pick(c, "sure, sent you an invite", "ok inv sent", "sure why not", "k, invite sent");
                            then = () =>
                            {
                                c.Client.Command("TeamInvite " + who);
                                c.Stats.InvitesSent++;
                                WaitForPlayerBehaviour.Wait(c, who, WaitForPlayerBehaviour.AnswerSeconds);
                            };
                        }
                    }
                    else reply = Voice.Pick(c, "no thx, busy", "sorry, solo today", "nah");
                    break;
                case ChatIntent.Trade:
                {
                    Entity? player = c.See.FindPlayer(who);
                    if (!(c.Persona?.AcceptTrades ?? true)) reply = Voice.Pick(c, "not trading atm", "no thx");
                    else if (player != null && c.See.DistanceTo(player) <= 10f && OpenTrade != null)
                    {
                        reply = Voice.Pick(c, "sure, opening trade", "ok, put it in the window", "k");
                        then = () =>
                        {
                            OpenTrade(c, who);
                            WaitForPlayerBehaviour.Wait(c, who, WaitForPlayerBehaviour.TradeSeconds);
                        };
                    }
                    else
                    {
                        reply = Voice.Pick(c, "come closer then", "sure, come here");
                        WaitForPlayerBehaviour.Wait(c, who, WaitForPlayerBehaviour.TradeSeconds, WaitForPlayerBehaviour.TradeReach);
                    }
                    break;
                }
                case ChatIntent.Compliment:
                    reply = Voice.Pick(c, "thx :)", "ty!", "haha thanks", "took me ages", "thanks, you too");
                    delta = 1;
                    break;
                case ChatIntent.Insult:
                    delta = -2;
                    reply = tone switch
                    {
                        Voice.Tone.Gruff => Voice.Pick(c, "say that at sea", "watch it", "come say that to my cannons"),
                        Voice.Tone.Friendly => Voice.Pick(c, "aw why so mean :(", "rude", "someone had a bad day"),
                        Voice.Tone.Terse => c.Random.NextDouble() < 0.5 ? "" : Voice.Pick(c, "k", "whatever", "lol ok"),
                        _ => Voice.Pick(c, "whatever", "lol ok", "grow up", "ignored"),
                    };
                    if (known != null && known.Friendliness - 2 <= -4) reply = Voice.Pick(c, "ignored", "/ignore", "");
                    break;
                case ChatIntent.CalledBot:
                    reply = Voice.Pick(c, "lol im not a bot", "a bot? no", "beep boop. jk", "rude lol", "im just slow at typing");
                    break;
                case ChatIntent.WhereBuy:
                    reply = read.Subject.Length > 0
                        ? BotKnowledge.WhereToBuy(atlas, scene, read.Subject, c.MarketPrice) ?? Voice.Pick(c, "no idea, never bought one", "dunno sorry")
                        : Voice.Pick(c, "buy what?", "dunno, try the items store", "no idea, ask at the shops");
                    delta = 0.5;
                    break;
                case ChatIntent.WhereHunt:
                {
                    Entity? player = c.See.FindPlayer(who);
                    int theirs = player?.Int("Level", -1) ?? -1;
                    reply = read.Subject.Length > 0
                        ? BotKnowledge.WhereToHunt(atlas, scene, read.Subject) ?? "never seen any"
                        : BotKnowledge.WhereToLevel(atlas, scene, theirs > 0 ? theirs : c.See.TotalLevel) ?? Voice.Pick(c, "go out past the city gate", "dunno, the suburbs?");
                    delta = 0.5;
                    break;
                }
                case ChatIntent.HowToGo:
                    reply = BotKnowledge.HowToGet(atlas, scene, read.Subject) ?? Voice.Pick(c, "never been", "no idea, ask the docker");
                    delta = 0.5;
                    break;
                case ChatIntent.Price:
                    reply = BotKnowledge.PriceOf(atlas, scene, read.Subject, c.MarketPrice) ?? Voice.Pick(c, "no idea what it goes for", "dunno, check the market");
                    delta = 0.5;
                    break;
                case ChatIntent.Quest:
                    reply = BotKnowledge.Quests(atlas, scene, c.Random) ?? Voice.Pick(c, "no quests here i know of", "try the guild NPCs");
                    delta = 0.5;
                    break;
                case ChatIntent.Question:
                    reply = tone == Voice.Tone.Friendly
                        ? Voice.Pick(c, "hmm not sure", "good question", "no idea sorry", "ask at the docks maybe?")
                        : Voice.Pick(c, "dunno", "no idea", "not sure", "beats me");
                    break;
                default:
                    reply = read.Named
                        ? Voice.Pick(c, "yeah?", "hm?", "what", "?", "yes?", "here")
                        : "";
                    break;
            }
            if (warmth >= 3 && reply.Length > 0 && read.Intent != ChatIntent.Greeting && c.Random.NextDouble() < 0.2) reply += Voice.Pick(c, " :)", " mate", " buddy");
            Acquaintances.Remember(me, who, read.AboutTheGame || read.Intent == ChatIntent.Party || read.Intent == ChatIntent.Trade ? read.Intent.ToString() : known?.LastTopic ?? "",
                read.AboutTheGame ? read.Subject : known?.LastSubject ?? "", reply.Length > 0 ? delta : delta / 2, friend);
            return reply;
        }

        /// <summary>The local model's prompt for a reply: the bot's own facts, the player's words, the memory and the answer.</summary>
        public static ChatPrompt PromptFor(BotContext c, HeardLine line, ChatRead read, string facts)
        {
            Acquaintances.Memory? known = Acquaintances.Recall(c.See.Name, line.Speaker);
            string memory = "";
            if (known != null && known.Talks > 1)
            {
                memory = $"talked {known.Talks - 1} time(s) before";
                if (known.LastTopic.Length > 0)
                    memory += $", last about {known.LastTopic}{(known.LastSubject.Length > 0 ? " " + c.Atlas.DisplayName(known.LastSubject) : "")}";
                memory += known.Friendliness >= 2 ? ", friendly" : known.Friendliness <= -2 ? ", rude" : "";
            }
            string best = c.See.Skills().OrderByDescending(s => s.Level).Select(s => c.Atlas.DisplayName(s.Name)).FirstOrDefault() ?? "";
            return new ChatPrompt
            {
                Bot = c.See.Name,
                Persona = c.Persona?.Key ?? "",
                Tone = Voice.ToneOf(c.Persona).ToString().ToLowerInvariant(),
                Level = c.See.TotalLevel,
                BestSkill = best.ToLowerInvariant(),
                Doing = Doing(c),
                Place = BotKnowledge.SceneLabel(c.Atlas, c.See.SceneId),
                Player = line.Speaker,
                PlayerSaid = line.Text.Length > 120 ? line.Text.Substring(0, 120) : line.Text,
                Intent = read.Intent.ToString(),
                Memory = memory,
                Facts = facts,
                AskedIfBot = read.Intent == ChatIntent.CalledBot,
            };
        }

        /// <summary>A follow-up about what the player asked last time ("did you find the sabre?").</summary>
        private static string FollowUp(BotContext c, Acquaintances.Memory known)
        {
            if ((Acquaintances.Clock() - known.LastTalk).TotalMinutes < 10 || c.Random.NextDouble() > 0.6) return "";
            string subject = known.LastSubject.Length > 0 ? c.Atlas.DisplayName(known.LastSubject) : "";
            switch (known.LastTopic)
            {
                case nameof(ChatIntent.WhereBuy) when subject.Length > 0: return $"did you get the {subject.ToLowerInvariant()}?";
                case nameof(ChatIntent.WhereHunt) when subject.Length > 0: return $"how was the {BotKnowledge.Plural(subject)} hunt?";
                case nameof(ChatIntent.HowToGo) when subject.Length > 0: return $"made it to {subject}?";
                case nameof(ChatIntent.Price) when subject.Length > 0: return $"did the {subject.ToLowerInvariant()} pay off?";
                case nameof(ChatIntent.Party): return "wanna team up again?";
                default: return "";
            }
        }

        /// <summary>What the bot is doing, in a few words.</summary>
        public static string Doing(BotContext c)
        {
            string place = Chatter.Place(c);
            switch (c.Stats.Behaviour)
            {
                case "Grind": return $"hunting around {place}";
                case "Loiter": return Voice.Pick(c, "afk-ish", "chilling", "waiting for a friend");
                case null:
                case "":
                case "HangAround":
                case "Wander": return $"hanging around {place}";
                default: return BotDoings.Phrase(c.Stats.Behaviour);
            }
        }
    }
}
