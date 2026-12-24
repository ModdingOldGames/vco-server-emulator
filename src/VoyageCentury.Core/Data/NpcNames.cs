using OpenVCO.Formats.Misc;
using VoyageCentury.Core.Configuration;

namespace VoyageCentury.Core.Data;

/// <summary>
/// Personal names and titles of the NPCs (data/game/npc-names.csv, docs/npc-names.md). Every NPC keeps its 0.70 name in
/// NpcDefinition.Name, the key every lookup uses; players see the personal name with the title under it. The content
/// generator keeps the table (one row per NPC, the owner's edits kept); the server applies it to every NPC it loads or makes
/// (generated, hand-made, event envoys, rulers, pet merchants, the Apothecary), so an edit of the table needs no new content.
/// </summary>
public static class NpcNames
{
    public static string TablePath(EmulatorSettings settings) => settings.Resolve(Path.Combine("data", "game", NpcNameTable.FileName));

    /// <summary>
    /// Applies the table: a row by id when its 0.70 name matches, else the one row of that name in that scene; event NPCs by
    /// "event:key". Returns how many NPCs got a row.
    /// </summary>
    public static int Apply(EmulatorSettings settings, IDictionary<int, NpcDefinition> npcs, GameEventCatalog? events = null)
        => Apply(NpcNameTable.Read(TablePath(settings)), npcs, events);

    public static int Apply(IReadOnlyList<NpcNameRow> rows, IDictionary<int, NpcDefinition> npcs, GameEventCatalog? events = null)
    {
        var eventIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (events != null)
            foreach ((int id, (GameEventDefinition _, EventNpc npc)) in events.NpcIds) eventIds[npc.Key] = id;
        var byScene = rows.Where(r => r.Scene != 0).GroupBy(r => (r.Scene, Key(r.Original))).ToDictionary(g => g.Key, g => g.ToList());
        int applied = 0;
        foreach (NpcDefinition npc in npcs.Values)
        {
            NpcNameRow? row = null;
            if (npc.Event.Length > 0 && events != null)
                row = rows.FirstOrDefault(r => r.Id.StartsWith("event:", StringComparison.OrdinalIgnoreCase) && eventIds.TryGetValue(r.Id[6..], out int id) && id == npc.Id);
            row ??= rows.FirstOrDefault(r => r.Id == npc.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) && Key(r.Original) == Key(npc.Name));
            if (row == null && byScene.TryGetValue((npc.Scene, Key(npc.Name)), out List<NpcNameRow>? same) && same.Count == 1) row = same[0];
            if (row == null) continue;
            npc.PersonalName = row.Name;
            npc.Title = row.Title;
            applied++;
        }
        return applied;
    }

    private static string Key(string name) => name.Trim().ToLowerInvariant();

    /// <summary>
    /// A quest or journal text that names one of these NPCs by its 0.70 role ("the Skill Tutor", "Docker of Seville") names
    /// him as players see him ("Nico the Skill Tutor", "Pedro the Dockmaster of Seville"). Only NPCs with a personal name
    /// other than their 0.70 name; a text already personalized is left as it is.
    /// </summary>
    public static string Personalize(string text, IEnumerable<NpcDefinition> npcs)
    {
        if (string.IsNullOrEmpty(text)) return text;
        foreach (NpcDefinition npc in npcs.DistinctBy(n => n.Id))
        {
            string role = npc.Name.Trim(), name = npc.PersonalName.Trim();
            if (name.Length == 0 || role.Length < 3 || string.Equals(role, name, StringComparison.OrdinalIgnoreCase)) continue;
            if (text.IndexOf(role, StringComparison.OrdinalIgnoreCase) < 0) continue;
            string called = npc.Called, n = System.Text.RegularExpressions.Regex.Escape(name);
            text = System.Text.RegularExpressions.Regex.Replace(text,
                $@"(?<!{n}\s)(?<!{n}\sthe\s)(?:\bthe\s+)?(?<!\w){System.Text.RegularExpressions.Regex.Escape(role)}(?!\w)",
                _ => called, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }
        return text;
    }

    /// <summary>
    /// The same for a text already in another language: the first place a role stands in it gets the personal name behind it,
    /// "Lehrer der Fertigkeiten (Andreas)". A role the sentence inflects, or words another way, stays without a name: the text
    /// is right as it is.
    /// </summary>
    public static string PersonalizeLocal(string text, IEnumerable<NpcDefinition> npcs, OpenVCO.Formats.I18n.Translator language)
    {
        if (string.IsNullOrEmpty(text)) return text;
        foreach (NpcDefinition npc in npcs.DistinctBy(n => n.Id))
        {
            string name = npc.PersonalName.Trim(), role = language.Exact(npc.Name.Trim()) ?? "";
            if (name.Length == 0 || role.Length < 2 || string.Equals(npc.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)) continue;
            string shown = language.Exact(name) ?? name;
            if (text.Contains(name, StringComparison.OrdinalIgnoreCase) || text.Contains(shown, StringComparison.OrdinalIgnoreCase)) continue;
            bool chinese = language.Language == "zh";
            string edge = chinese ? "" : @"(?![\w'’-])", start = chinese ? "(?<!（)" : @"(?<![\w(-])"; // in brackets it is another person's title already
            text = new System.Text.RegularExpressions.Regex(start + System.Text.RegularExpressions.Regex.Escape(role) + edge, System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                .Replace(text, m => m.Value + (chinese ? "（" + shown + "）" : " (" + shown + ")"), 1);
        }
        return text;
    }
}
