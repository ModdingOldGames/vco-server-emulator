using System;
using System.Collections.Generic;

namespace OpenVCO.Formats.Ui
{
    /// <summary>
    /// Which rings the minimap and the town map show for the gates of a scene. 0.70 draws them from the marks of its map file
    /// (ini/window/map); it leaves some gates out (Istanbul City's southern gate, the pyramid) and has others metres from where
    /// they are (Semarang Suburb 96 m). The gates are those the server sends: each has one ring, where it stands.
    /// </summary>
    public static class ExitRings
    {
        /// <summary>A mark this close to its gate stays where 0.70 drew it (m; the marks are whole numbers).</summary>
        public const float Close = 3f;

        /// <summary>An exit mark of another name this close to a gate is its ring (m).</summary>
        public const float Same = 6f;

        /// <summary>A tavern or church icon this close to a gate is its sign: the door gets no ring as well (m).</summary>
        public const float Building = 12f;

        /// <summary>The Docker's icon this close to a "Set sail" door is its sign (m).</summary>
        public const float Quay = 5f;

        /// <summary>The ring in interface/part9 for a gate without a mark, as 0.70 cuts it (left, top, right, bottom).</summary>
        public static readonly int[] Ring = { 463, 0, 480, 18 };

        public enum Icon { Other, Exit, Building, Docker }

        /// <summary>What a mark's icon is, by its place in interface/part9.</summary>
        public static Icon IconOf(string image, int[] rect)
        {
            if (rect == null || rect.Length < 4 || image == null || image.IndexOf("part9", StringComparison.OrdinalIgnoreCase) < 0) return Icon.Other;
            return rect[0] == 463 || rect[0] == 464 ? Icon.Exit : rect[0] == 369 || rect[0] == 405 || rect[0] == 406 ? Icon.Building
                : rect[0] == 387 || rect[0] == 388 ? Icon.Docker : Icon.Other;
        }

        /// <summary>
        /// The changes to the marks of the map file: (mark, gate) puts the mark on the gate, (-1, gate) is a new ring. Marks that
        /// are not named stay as they are. A mark and a gate of one name belong together, the nearest first.
        /// </summary>
        public static List<(int Mark, int Gate)> Arrange(IReadOnlyList<(Icon Icon, float X, float Z, string Name)> marks, IReadOnlyList<(float X, float Z, string Name)> gates)
        {
            var changes = new List<(int Mark, int Gate)>();
            var usedMark = new bool[marks.Count];
            var usedGate = new bool[gates.Count];
            void Pair(Func<int, int, float, bool> fits)
            {
                while (true)
                {
                    int mark = -1, gate = -1;
                    float best = float.MaxValue;
                    for (int m = 0; m < marks.Count; m++)
                        for (int g = 0; g < gates.Count; g++)
                        {
                            if (usedMark[m] || usedGate[g] || marks[m].Icon != Icon.Exit) continue;
                            float away = Away(marks[m].X, marks[m].Z, gates[g].X, gates[g].Z);
                            if (away < best && fits(m, g, away)) (mark, gate, best) = (m, g, away);
                        }
                    if (mark < 0) return;
                    usedMark[mark] = usedGate[gate] = true;
                    if (best > Close) changes.Add((mark, gate));
                }
            }
            Pair((m, g, away) => Plain(marks[m].Name).Length > 0 && Plain(marks[m].Name) == Plain(gates[g].Name));
            Pair((m, g, away) => away <= Same);
            for (int g = 0; g < gates.Count; g++)
            {
                if (usedGate[g]) continue;
                bool sign = false;
                for (int m = 0; m < marks.Count; m++)
                {
                    float reach = marks[m].Icon == Icon.Building ? Building : marks[m].Icon == Icon.Docker ? Quay : -1f;
                    sign |= Away(marks[m].X, marks[m].Z, gates[g].X, gates[g].Z) <= reach;
                }
                if (!sign) changes.Add((-1, g));
            }
            return changes;
        }

        private static float Away(float ax, float az, float bx, float bz) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

        /// <summary>Letters and digits only (the client spaces and trims the names for display), without a leading "Go to" or "To":
        /// 0.70's marks say one, some gates the other.</summary>
        private static string Plain(string name)
        {
            var kept = new System.Text.StringBuilder();
            foreach (char c in name ?? "") if (char.IsLetterOrDigit(c)) kept.Append(char.ToLowerInvariant(c));
            string plain = kept.ToString(), start = (name ?? "").TrimStart();
            return start.StartsWith("Go to ", StringComparison.OrdinalIgnoreCase) ? plain.Substring(4) : start.StartsWith("To ", StringComparison.OrdinalIgnoreCase) ? plain.Substring(2) : plain;
        }
    }
}
