using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenVCO.Bots.Knowledge
{
    /// <summary>
    /// Matching a journal's kill target against a killed monster's or sunk ship's name. The 0.70 journal texts use plurals and
    /// spellings that differ from the namelist's monster names ("Bullfrogs" / "Bull Frog", "Spearman Goblins" / "Goblin
    /// Spearman", "Bewitch Mummies" / "Bewitched Mummy", "Syren" / "Siren"); these are matched by normalised words, and a few
    /// names no monster carries are mapped to the closest one [server].
    /// </summary>
    public static class TargetNames
    {
        /// <summary>Journal names with no monster of that name -> the monster that stands in [server].</summary>
        public static readonly IReadOnlyDictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Ghost Shape Bats"] = "Ghost Bat",
            ["Black Wing Bats"] = "Black Bat",
            ["Syren"] = "Siren",
            ["poisonous Stinging Bees"] = "Killer Bee",
            ["Guarding Elftiger"] = "Guardian Elf Tiger",
            // Tasks.ini uses both Iron Fist and Iron Hand for the Crete rank 2 ships.
            ["Cretan Peg Leg Armed Ship"] = "Crete Peg Leg Armed Ship",
            ["Crete Iron Fist Armed Ship"] = "Crete Iron Hand Armed Ship",
            // a ship's captain is beaten on the boarding deck (BoardingDirectory.CaptainName), not sunk with the ship: the
            // captain tasks (quest 760) count "Crete Peg Leg Ship Captain" / "Crete Iron Hand Ship Captain" only
            ["Creten Iron Hand Ship Captain"] = "Crete Iron Hand Ship Captain",
            ["Creten Golden Eye Ship"] = "Crete Golden Eye",
            ["Armored Sea Serpent"] = "Armoured Sea Serpent",
            ["Armored Sea Serpents"] = "Armoured Sea Serpent",
            ["Guard Beast"] = "Guardian Beast",
        };

        /// <summary>Ships of one rank whatever their kind: "Peg Leg Ship" counts the Smuggling, Raiding and Armed ones of every
        /// region (quest 1005), but not their captain ("Crete Peg Leg Ship Captain").</summary>
        public static readonly IReadOnlyDictionary<string, string> ShipClasses = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Peg Leg Ship"] = "Peg Leg ",
        };

        public static bool Matches(string wanted, string name)
        {
            if (wanted.Length == 0 || name.Length == 0) return false;
            if (ShipClasses.TryGetValue(wanted.Trim(), out string? rank))
                return name.Contains(rank, StringComparison.OrdinalIgnoreCase) && name.EndsWith(" Ship", StringComparison.OrdinalIgnoreCase);
            if (Same(wanted, name)) return true;
            if (Aliases.TryGetValue(wanted.Trim(), out string? alias) && Same(alias, name)) return true;
            return false;
        }

        /// <summary>
        /// The targets of one quest a kill may count for: those that name it best. A target naming this very creature goes before one
        /// whose name is only held in it, a longer held name before a shorter one, so with "Viking" and "Viking Lord" on the list a
        /// Viking Lord is never a "Viking", whatever is still open. More than one only when they name it equally well; none when no
        /// target means it.
        /// </summary>
        public static List<string> Best(IEnumerable<string> targets, string name)
        {
            var best = new List<string>();
            int most = 0;
            foreach (string target in targets)
            {
                if (!Matches(target, name)) continue;
                int fit = SameCreature(target, name) ? int.MaxValue : target.Trim().Length;
                if (fit < most) continue;
                if (fit > most) best.Clear();
                most = fit;
                best.Add(target);
            }
            return best;
        }

        /// <summary>A kill of that name counts for this one of the quest's targets (<see cref="Best"/>).</summary>
        public static bool CountsFor(IEnumerable<string> targets, string target, string name)
            => Matches(target, name) && Best(targets, name).Contains(target);

        /// <summary>
        /// The same creature by name (equal words, joined words, word order, or an alias), without the containment rule of
        /// &lt;see cref="Matches"/&gt; that lets a ship class count longer ship names: "captain" is no "Mausoleum Guard Captain".
        /// </summary>
        public static bool SameCreature(string wanted, string name)
        {
            if (wanted.Length == 0 || name.Length == 0) return false;
            if (SameWords(wanted, name)) return true;
            return Aliases.TryGetValue(wanted.Trim(), out string? alias) && SameWords(alias, name);
        }

        private static bool SameWords(string wanted, string name)
        {
            if (wanted.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
            return SameStems(wanted, name);
        }

        private static bool Same(string wanted, string name)
        {
            if (wanted.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
            // Ship classes: "Falcon Armed Ship" counts any "... Falcon Armed Ship".
            if (wanted.Length >= 6 && name.Contains(wanted, StringComparison.OrdinalIgnoreCase)) return true;
            return SameStems(wanted, name);
        }

        private static bool SameStems(string wanted, string name)
        {
            (string Joined, string Sorted) a = Stems(wanted), b = Stems(name);
            if (a.Joined.Length == 0 || b.Joined.Length == 0) return false;
            return a.Joined == b.Joined     // bullfrog = bull frog
                || a.Sorted == b.Sorted;    // spearman goblin = goblin spearman
        }

        /// <summary>Each name's words, joined and in alphabetical order. Kept: the quest check compares every kill target with every
        /// monster at each server start (some 8 s of taking the same few thousand names apart).</summary>
        private static readonly ConcurrentDictionary<string, (string Joined, string Sorted)> Known = new ConcurrentDictionary<string, (string, string)>(StringComparer.Ordinal);
        private const int MostKnown = 20000;

        private static (string Joined, string Sorted) Stems(string text)
        {
            if (Known.TryGetValue(text, out var stems)) return stems;
            string[] words = Words(text);
            stems = (string.Concat(words), string.Join(" ", words.OrderBy(w => w, StringComparer.Ordinal)));
            if (Known.Count >= MostKnown) Known.Clear();
            Known[text] = stems;
            return stems;
        }

        private static string[] Words(string text)
            => Regex.Split(text.ToLowerInvariant(), "[^a-z]+").Where(w => w.Length > 0).Select(Stem).ToArray();

        private static string Stem(string word)
        {
            if (word.EndsWith("ies") && word.Length > 4) word = word[..^3] + "y";
            else if (word.EndsWith("ses") || word.EndsWith("xes")) word = word[..^2];
            else if (word.EndsWith('s') && !word.EndsWith("ss") && word.Length > 3) word = word[..^1];
            if (word.EndsWith("ed") && word.Length > 5) word = word[..^2];
            return word;
        }
    }
}
