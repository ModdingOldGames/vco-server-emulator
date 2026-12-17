namespace VoyageCentury.Core.Persistence;

/// <summary>The F1-F12 bar's per-character state besides the two layouts (Shortcuts / SeaShortcuts): ClientSession.Hotbar.</summary>
public sealed partial class CharacterRecord
{
    /// <summary>The page (0-3) the sea bar shows; ShortcutPage is the land bar's. Each bar keeps its own page.</summary>
    public int SeaShortcutPage { get; set; }

    /// <summary>Layout version of the two bars: 0 = an older save (one bar, no defaults), 1 = split into land and sea bars,
    /// default actions placed on empty bars and learned stunts accounted for (ClientSession.EnsureHotbars).</summary>
    public int HotbarVersion { get; set; }

    /// <summary>What was ever put on a bar for the player, as "L:&lt;name&gt;" (land bar) or "S:&lt;name&gt;" (sea bar): a default
    /// action or a newly learned stunt is placed once only, so one the player took off the bar stays off.</summary>
    public SortedSet<string> ShortcutsOffered { get; set; } = [];
}
