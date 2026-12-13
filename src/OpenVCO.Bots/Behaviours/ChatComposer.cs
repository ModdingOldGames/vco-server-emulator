using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

// The optional local-model voice for bot chat (docs/bots.md "Local model option"). OFF by default. The bots never depend on
// it: Conversation asks for a rephrasing of the answer it already has (the facts come from BotKnowledge), waits at most the
// composer's timeout while the bot is "typing", and says its template line when the model is late, fails or writes
// something the filter rejects.
namespace OpenVCO.Bots.Behaviours
{
    /// <summary>Rephrases a bot's chat line through a language model on this machine (host-provided; null = templates only).</summary>
    public interface IChatComposer
    {
        /// <summary>Seconds the bot waits for an answer before it says the template line.</summary>
        double TimeoutSeconds { get; }

        /// <summary>The model's line, or null (busy, timed out, failed). Must not block: the bot loop only polls the task.</summary>
        Task<string?> ComposeAsync(ChatPrompt prompt);
    }

    /// <summary>
    /// Everything the local model is told for one line, and nothing else: the bot's name, persona, level, what it is doing and
    /// where, the player's name and words, what the bot remembers of that player, and the facts of the answer (the template
    /// reply built from the game data). docs/bots.md lists these fields as the data that goes to the endpoint.
    /// </summary>
    public sealed class ChatPrompt
    {
        public string Bot { get; set; } = "";
        public string Persona { get; set; } = "";
        public string Tone { get; set; } = "";
        public int Level { get; set; }
        public string BestSkill { get; set; } = "";
        public string Doing { get; set; } = "";
        public string Place { get; set; } = "";
        public string Player { get; set; } = "";
        public string PlayerSaid { get; set; } = "";
        public string Intent { get; set; } = "";
        /// <summary>What the bot remembers of the player ("talked 3 times, last asked about WhereBuy"), empty for a stranger.</summary>
        public string Memory { get; set; } = "";
        /// <summary>The answer to say, from the game data (the template line): the model only rephrases it.</summary>
        public string Facts { get; set; } = "";
        /// <summary>The player asked whether the bot is a bot (the persona rule: deny it, jokingly).</summary>
        public bool AskedIfBot { get; set; }

        /// <summary>Cache key: the same answer in the same situation gets the cached line.</summary>
        public string CacheKey => string.Join("\u0001", Bot, Persona, Intent, Facts, Memory.Length > 0 ? "known" : "", Place);

        /// <summary>The system message.</summary>
        public string SystemText()
        {
            var sb = new StringBuilder();
            sb.Append("You are ").Append(Bot).Append(", a player of the online game Voyage Century Online in 2007, chatting in game. ");
            sb.Append("Persona: ").Append(Persona.Length > 0 ? Persona : "ordinary player").Append(" (").Append(Tone).Append(" tone). ");
            sb.Append("Write ONE short chat line, at most 80 characters, in casual 2007 MMO chat style (lower case, short words like u, lol, np). ");
            sb.Append("Say only what the FACTS line says; never invent places, prices, items or numbers. Keep every name and number from FACTS exactly. ");
            sb.Append("No emoji, no links, nothing modern. Never say you are an AI, an assistant or a program");
            sb.Append(AskedIfBot ? "; if asked whether you are a bot, deny it jokingly." : ".");
            sb.Append(" Output only the line.");
            return sb.ToString();
        }

        /// <summary>The user message.</summary>
        public string UserText()
        {
            var sb = new StringBuilder();
            sb.Append("You: total level ").Append(Level);
            if (BestSkill.Length > 0) sb.Append(", best skill ").Append(BestSkill);
            sb.Append("; ").Append(Doing).Append(" in ").Append(Place).Append(".\n");
            sb.Append(Player).Append(" says: \"").Append(PlayerSaid).Append("\"\n");
            if (Memory.Length > 0) sb.Append("You remember ").Append(Player).Append(": ").Append(Memory).Append(".\n");
            sb.Append("FACTS: ").Append(Facts);
            return sb.ToString();
        }
    }

    /// <summary>Checks a model's line before a bot says it (anything that fails: the template line is said instead).</summary>
    public static class ChatFilter
    {
        public const int MaxLength = 80;

        private static readonly string[] Modern =
        {
            "http", "www.", ".com", ".net", ".org", "@", "internet", "smartphone", "phone", "discord", "twitch", "youtube", "tiktok",
            "instagram", "facebook", "twitter", "reddit", "wifi", "covid", "bitcoin", "crypto", "selfie", "google", "chatgpt", "openai", "llm",
        };

        private static readonly string[] Machine =
        {
            "as an ai", "an ai", "i am an ai", "i'm an ai", "im an ai", "language model", "assistant", "artificial intelligence", "i am a bot",
            "i'm a bot", "im a bot", "a program", "chatbot", "as a model",
        };

        // strong words only: lighter swearing stays possible in a gruff persona's voice
        private static readonly string[] Profanity = { "fuck", "cunt", "nigg", "fag", "retard", "whore", "slut", "rape" };

        private static readonly char[] Quotes = { '"', '\'', (char)96, ' ' };

        /// <summary>The line to say, or null to fall back to the template.</summary>
        public static string? Accept(string? raw, ChatPrompt prompt)
        {
            if (raw == null || raw.Trim().Length == 0) return null;
            string line = raw.Replace("\r", "\n").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
            // "Marco: hi" / quotes around the line
            if (prompt.Bot.Length > 0 && line.StartsWith(prompt.Bot + ":", StringComparison.OrdinalIgnoreCase)) line = line.Substring(prompt.Bot.Length + 1).Trim();
            line = line.Trim(Quotes);
            if (line.Length == 0 || line.Length > MaxLength) return null;
            foreach (char ch in line)
                if (char.IsSurrogate(ch) || ch > 'ɏ') return null; // emoji, symbols, other scripts
            string lower = line.ToLowerInvariant();
            if (Modern.Any(lower.Contains) || Machine.Any(lower.Contains) || Profanity.Any(lower.Contains)) return null;
            // grounding: the numbers of the facts are kept, and no number is made up
            if (!Numbers(prompt.Facts).SetEquals(Numbers(line))) return null;
            // ... and so are the names (shops, scenes, ports, monsters: capitalised words of 4+ letters after the first word)
            foreach (string name in Names(prompt.Facts))
                if (lower.IndexOf(name, StringComparison.Ordinal) < 0) return null;
            return line;
        }

        private static HashSet<string> Numbers(string text)
            => new HashSet<string>(Regex.Matches(text, @"\d+").Cast<Match>().Select(m => m.Value.TrimStart('0').PadLeft(1, '0')));

        private static IEnumerable<string> Names(string text)
        {
            string[] words = Regex.Split(text, @"[^A-Za-z']+").Where(w => w.Length > 0).ToArray();
            for (int i = 1; i < words.Length; i++)
                if (words[i].Length >= 4 && char.IsUpper(words[i][0])) yield return words[i].ToLowerInvariant();
        }
    }
}
