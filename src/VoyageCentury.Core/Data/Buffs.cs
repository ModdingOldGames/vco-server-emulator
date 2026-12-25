using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>A periodic buff effect: Stat (HP, SP, Hull, Sail, Sailors) changes by Amount every Every seconds.</summary>
public sealed class BuffTick
{
    public string Stat { get; set; } = "";
    public int Amount { get; set; }
    public int Every { get; set; } = 1;
}

/// <summary>
/// A "N% chance to ..." effect of a buff (Buffs_suspend.ini text, parsed by ContentGen): rolled on every landed blow (land) or
/// broadside hit (Sea). Kinds: Bleed (Amount extra damage), Weaken (the target's Stats lowered for Seconds), Stun (the target
/// cannot strike for Seconds), Double (double damage), Dodge (the next blow taken misses), Immobile (a sea target stops for
/// Seconds), SeaDebuff (a sea debuff on the target ship).
/// </summary>
public sealed class BuffProc
{
    public int Chance { get; set; }
    public string Kind { get; set; } = "";
    public int Amount { get; set; }
    public int Seconds { get; set; }
    public Dictionary<string, int>? Stats { get; set; }
    public bool Sea { get; set; }
}

/// <summary>
/// One buff or debuff of the client's Buffs.ini (generated buffs.json, tools/OpenVCO.ContentGen Generator.Buffs.cs):
/// flags and icon are the client's, effects are parsed from the client's hover text, unknown durations are server numbers.
/// </summary>
public sealed class BuffDefinition
{
    public string Key { get; set; } = "";
    public bool Debuff { get; set; }
    public bool ShowTime { get; set; } = true;
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public int Seconds { get; set; } = 300;
    public string SecondsSource { get; set; } = "";
    /// <summary>The duration runs whether the player is online or not ("measured in real time").</summary>
    public bool RealTime { get; set; }
    public Dictionary<string, int> Effects { get; set; } = [];
    public List<BuffTick> Ticks { get; set; } = [];
    public Dictionary<string, int> Instant { get; set; } = [];
    public List<string> Flags { get; set; } = [];
    /// <summary>Skill key the buff practises on its own (automatic practice scrolls, combat drills). Parsed for the tooltips
    /// only: those are item-mall articles (no-cash-shop.json), so the server gives no practice EXP for it (AGENTS.md). The
    /// same holds for the "ExpPercent" effect of the double-EXP pellets and scrolls.</summary>
    public string? Practice { get; set; }
    public List<string> Items { get; set; } = [];
    public List<BuffProc>? Procs { get; set; }
    /// <summary>An active skill's cooldown in seconds and SP cost (0.70 text "Lasts 30 sec. 120 sec cooldown. Costs 100 SP."). An
    /// equipment item skill with a cooldown is used, not worn: it gives its stats only while it runs (ClientSession.ItemSkills.cs).</summary>
    public int Cooldown { get; set; }
    public int SpCost { get; set; }
    public bool Active => Cooldown > 0;

    public bool Has(string flag) => Flags.Contains(flag);

    /// <summary>Everything it does happens at once ("Instantly recover 500 HP", the ship repair kits): no effect runs on, so it
    /// takes no cell in the state view and is not saved.</summary>
    public bool InstantOnly => Instant.Count > 0 && Effects.Count == 0 && Ticks.Count == 0 && Flags.Count == 0 && (Procs?.Count ?? 0) == 0 && Practice == null;

    public int Effect(string stat) => Effects.TryGetValue(stat, out int value) ? value : 0;
}

public sealed class BuffCatalog
{
    public Dictionary<string, BuffDefinition> ByKey { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> ByItem { get; } = new(StringComparer.Ordinal);
    /// <summary>Equipment item skills: article -> buff key whose stat effects the article gives while worn (suspend_goods.ini
    /// "Skill:&lt;title&gt;", e.g. Refined dragon squama armor -> Soaraway Dragon +4000 HP +300 DF).</summary>
    public Dictionary<string, string> ItemSkills { get; } = new(StringComparer.Ordinal);

    public BuffDefinition? Find(string key) => ByKey.TryGetValue(key, out BuffDefinition? buff) ? buff : null;

    public BuffDefinition? ForItem(string item) => ByItem.TryGetValue(item, out string? key) ? Find(key) : null;

    private sealed class BuffFile
    {
        public List<BuffDefinition> Buffs { get; set; } = [];
        public Dictionary<string, string>? ItemSkills { get; set; }
    }

    public static BuffCatalog Load(EmulatorSettings settings)
    {
        var catalog = new BuffCatalog();
        string path = Path.Combine(GeneratedContent.Folder(settings), "buffs.json");
        if (!File.Exists(path)) return catalog;
        try
        {
            var file = JsonSerializer.Deserialize<BuffFile>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            foreach (BuffDefinition buff in file?.Buffs ?? [])
            {
                if (buff.Seconds <= 0) buff.Seconds = 300;
                catalog.ByKey[buff.Key] = buff;
                foreach (string item in buff.Items) catalog.ByItem.TryAdd(item, buff.Key);
            }
            foreach ((string item, string key) in file?.ItemSkills ?? [])
                if (catalog.ByKey.ContainsKey(key)) catalog.ItemSkills[item] = key;
            Log.Info("Content", $"buffs {catalog.ByKey.Count} ({catalog.ByItem.Count} articles)");
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            Log.Warn("Content", "buffs.json unreadable: " + exception.Message);
        }
        return catalog;
    }
}
