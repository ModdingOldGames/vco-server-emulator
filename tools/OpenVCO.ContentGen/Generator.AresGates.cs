using System.Globalization;

namespace OpenVCO.ContentGen;

public sealed partial class Generator
{
    /// <summary>
    /// Who gets an Ares task (data/game/research-070/ares-gates-17173.csv; owner's decision 2026-12-25): Sea Battle and any one
    /// of blade, sword, axe and shooting at the levels of the 17173 table of 2005-2007. The IGG table of 2009 agrees except for
    /// twelve early tasks (Sea Battle 8 instead of 10). An errand of several steps asks at its first step only, so whoever has
    /// begun it can go on. Runs after the pacing passes: they judge a task without this gate, as before.
    /// </summary>
    private void ApplyAresGates()
    {
        string path = Path.Combine(_gameFolder, "research-070", "ares-gates-17173.csv");
        if (!File.Exists(path)) return;
        int gated = 0;
        var log = new List<string>();
        foreach (string line in File.ReadLines(path).Skip(1).Where(l => l.Length > 0))
        {
            int[] row = line.Split(',').Select(cell => int.Parse(cell, CultureInfo.InvariantCulture)).ToArray();
            var parts = _quests.Where(q => q.Id == row[0] || q.StepOf == row[0]).ToList();
            // the first step: none of the errand's own steps comes before it
            QuestOut? first = parts.FirstOrDefault(q => q.Prerequisites?.Any(p => parts.Any(other => other.Id == p)) != true);
            if (first == null) { log.Add($"{row[0]}: not among the generated quests (quests.json has it)"); continue; }
            if (row[1] > 0) (first.MinSkills ??= new())["SKILL_SEABATTLE"] = row[1];
            if (row[2] > 0) first.MinWeapon = row[2];
            first.Source += $"; gate: Sea Battle {row[1]}, a weapon skill {row[2]} (17173 table, ares-gates-17173.csv) [high]";
            gated++;
        }
        _notes.Add($"Ares gates of the 17173 table: {gated} tasks" + (log.Count > 0 ? ": " + string.Join("; ", log) : ""));
    }
}
