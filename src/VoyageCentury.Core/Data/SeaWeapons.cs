using VoyageCentury.Core.Configuration;

namespace VoyageCentury.Core.Data;

/// <summary>A sea mine (bag article, laid at sea by using it): one of the five namelist series x ten levels.</summary>
public sealed class MineDefinition
{
    public string Key { get; init; } = "";
    public string Series { get; init; } = "";
    public int Level { get; init; }
    public int Damage { get; init; }
    public float Radius { get; init; }
    /// <summary>Seconds until a timed mine goes off (0 = a contact mine).</summary>
    public int FuseSeconds { get; init; }
    /// <summary>A contact mine goes off when a hostile ship comes within its trigger radius (after arming).</summary>
    public bool Contact { get; init; }
    /// <summary>0.70 suspend_goods.ini "Triggered explosion Radius" (${TriggerRange}): how close a hostile ship sets a contact
    /// mine off; the blast then hits everything within <see cref="Radius"/> (BBO 203 keeps the two separate, MINES.md).</summary>
    public float TriggerRadius { get; init; }
    /// <summary>0.70 "Adherence Limit" (${AdhereRange}): a sticky mine fastens to a hostile ship this close to where it is laid.</summary>
    public float AdhereRange { get; init; }
    /// <summary>0.70 "Discovery Radius" (${ShowRange}): a concealed (Half-submerge) mine shows to other ships only this close;
    /// 0 = every ship sees it.</summary>
    public float ShowRange { get; init; }
    /// <summary>A sticky mine fastens to the nearest hostile ship within reach and goes with it.</summary>
    public bool Sticky { get; init; }
    public int Price { get; init; }
}

/// <summary>A thrower for the grappling slot (Greek Fire / Smoke Thrower series): used with the Grappling stunt.</summary>
public sealed class ThrowerDefinition
{
    public string Key { get; init; } = "";
    /// <summary>"Fire" (burns the target ship), "Smoke" (lowers its cannon accuracy), "Slow" (a Mechanical Hook: the target
    /// loses speed) or "Tracer" (a Tracer Thrower marks the target: the thrower's own cannons hit better).</summary>
    public string Kind { get; init; } = "";
    /// <summary>Picture number (item-pictures.json).</summary>
    public int Photo { get; init; } = SeaWeapons.ThrowerPhoto;
    public int Level { get; init; }
    public float Range { get; init; }
    /// <summary>Fire: hull burnt over <see cref="SeaWeapons.FireSeconds"/>; Smoke: hit rating taken off; Slow: speed taken
    /// off (percent); Tracer: own cannon hit rate added (percent).</summary>
    public int Amount { get; init; }
    /// <summary>Smoke: seconds it lasts.</summary>
    public int Seconds { get; init; }
    public int Price { get; init; }
    public int Durability { get; init; }
}

/// <summary>
/// Sea mines and throwers (docs/sea-combat.md "Mines, throwers, special ammunition"). The client namelist names five mine
/// series (Time, Mechanical, Sticky, Half-submerge, Cross Wave; ids IDName00004807-4856, ten levels each in id order) and the
/// Greek Fire / Smoke Thrower series (IDName00003604-3623) but carries no stats for them (no goods row: they never reached
/// items.json). Mine damage, blast radius and price per level from WikiHouse ShipItem/Mine (data/game/research-070/items/
/// ship_equipment_tables.csv, IGG English 2007) [research high]: damage 41/67/98/148/195/281/435/636/914/1286, radius
/// 92..168, price 420..3300; fuse 20 s (sticky 10 s), weight 10 (research_2007 sec2, 17173 ship/06, ship/08); fire thrower range
/// 25 + 5 a level and 35 / 51 / 75 / 108 / 153 / 219 / 339 / 495 / 714 / 1002 burn a second over 25 s; smoke thrower range
/// 10 + 3 a level, -13 % accuracy - 3 a level for 20..40 s; weight 50; thrower prices and durability as the hook of their
/// level (hook durability 300 a level, WikiHouse) [research high; BBO-Wiki live mine prices identical]. The radius read as 1/4 of the research number in scene
/// units, the contact mines' life and the series rules (Mechanical / Half-submerge = contact, Cross Wave = timed with a 25 %
/// wider blast) are [server].
/// </summary>
public static class SeaWeapons
{
    public const string MineGoodsType = "Mine";
    /// <summary>Icon of the first mine key (IDName00004807); the client's mine icons 190524-190573 follow the key order
    /// (5 series x 10 levels) [estimate: no client table names them; 190101 is the cannonball].</summary>
    public const int MinePhoto = 190524;
    public const int FirstMineKey = 4807;
    /// <summary>What a thrower shows that item-pictures.json does not list: the plain cannon.</summary>
    public const int ThrowerPhoto = 160101;
    /// <summary>A fire thrower's burn lasts this long (research: "burn/25s").</summary>
    public const int FireSeconds = 25;
    /// <summary>Seconds a contact mine floats before it sinks harmlessly [server].</summary>
    public const int ContactMineSeconds = 180;
    /// <summary>A mine arms this long after it is laid (the layer sails clear) [server].</summary>
    public const int ArmSeconds = 2;
    /// <summary>Seconds between two mines laid by one ship; Rapidly Lay Mines takes 1 s a level off [server].</summary>
    public const int LayIntervalSeconds = 5;
    /// <summary>A contact mine's trigger radius as a share (percent) of its blast radius [server: no source gives
    /// TriggerRange values; BBO 203 has the field apart from BlastRadius].</summary>
    public const int TriggerPercent = 50;
    /// <summary>A sticky mine's adherence limit as a share (percent) of its blast radius [server].</summary>
    public const int AdherePercent = 200;
    /// <summary>A Half-submerge mine's discovery radius as a share (percent) of its blast radius: other ships see it only
    /// inside the blast, just before they reach the trigger [server].</summary>
    public const int ShowPercent = 100;

    private static readonly string[] MineSeries = ["Time", "Mechanical", "Sticky", "Half-submerge", "Cross Wave"];
    // WikiHouse ShipItem/Mine (IGG English, 2007-01-18) [research high]: per level, the same for every series.
    private static readonly int[] MineDamage = [41, 67, 98, 148, 195, 281, 435, 636, 914, 1286];
    private static readonly int[] MineBlast = [92, 101, 109, 118, 126, 134, 143, 151, 160, 168];
    private static readonly int[] MinePrice = [420, 720, 990, 1260, 1500, 1830, 2130, 2430, 2880, 3300];
    /// <summary>Greek Fire Thrower burn a second over 25 s: WikiHouse ShipItem/Grappling (IGG English, 2007) [research high]
    /// (52pk gives 33 for level 1). Was 33/68/120/195/290/405/535/680/835/1002 [research medium]: docs/research/bbo-wiki-crossref-ships.md.</summary>
    private static readonly int[] FireBurn = [35, 51, 75, 108, 153, 219, 339, 495, 714, 1002];
    /// <summary>Smoke Thrower effect seconds (WikiHouse: 20 + 2 a level, then 37 and 40 at levels 9 and 10) [research high].</summary>
    private static readonly int[] SmokeSeconds = [20, 22, 24, 26, 28, 30, 32, 34, 37, 40];
    /// <summary>Tracer Thrower: own cannon hit rate +10..18, 20 % for 20..34, 37, 40 s (WikiHouse ShipItem/Grappling, IGG
    /// English 2007-02-16) [research high].</summary>
    private static readonly int[] TracerPercent = [10, 11, 12, 13, 14, 15, 16, 17, 18, 20];
    private static readonly int[] TracerSeconds = [20, 22, 24, 26, 28, 30, 32, 34, 37, 40];
    /// <summary>Mechanical Hook: "slows target" (WikiHouse: about 6 s, level 1 observed 4 s) [research high for the effect];
    /// 4 s at level 1 to 6 s at level 10 and half the speed [estimate: no source gives the amount].</summary>
    public const int MechanicalSlowPercent = 50;
    private static readonly int[] MechanicalSeconds = [4, 4, 4, 5, 5, 5, 5, 6, 6, 6];
    private static readonly (string Kind, string Suffix)[] ThrowerSeries =
        [("Fire", "Greek Fire Thrower"), ("Smoke", "Smoke Thrower"), ("Slow", "Mechanical Hook"), ("Tracer", "Tracer Thrower")];
    /// <summary>Weight of a grappling-slot thrower (WikiHouse: 50, like the hooks) [research high].</summary>
    private const int ThrowerWeight = 50;
    private static readonly int[] ArmPrice = [50, 400, 1500, 3500, 6800, 12000, 18000, 25000, 35000, 45000];
    /// <summary>Grappling hook durability 300 a level (WikiHouse ShipItem/Grapple) [research high]; throwers share it.</summary>
    private static readonly int[] ArmDurability = [300, 600, 900, 1200, 1500, 1800, 2100, 2400, 2700, 3000];

    private static readonly object Gate = new();
    private static string? _builtFor;
    private static Dictionary<string, MineDefinition> _mines = new(StringComparer.Ordinal);
    private static Dictionary<string, ThrowerDefinition> _throwers = new(StringComparer.Ordinal);

    public static IReadOnlyDictionary<string, MineDefinition> Mines { get { Ensure(); return _mines; } }

    public static IReadOnlyDictionary<string, ThrowerDefinition> Throwers { get { Ensure(); return _throwers; } }

    public static MineDefinition? Mine(string key) => Mines.TryGetValue(key, out MineDefinition? mine) ? mine : null;

    public static ThrowerDefinition? Thrower(string key) => Throwers.TryGetValue(key, out ThrowerDefinition? thrower) ? thrower : null;

    private static void Ensure()
    {
        lock (Gate)
        {
            if (_builtFor != null) return;
        }
        try { Build(EmulatorSettings.Load()); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { lock (Gate) _builtFor = ""; }
    }

    /// <summary>Builds the catalogue from the client's namelist (generated strings.json of the configured client).</summary>
    public static void Build(EmulatorSettings settings)
    {
        IReadOnlyDictionary<string, string> names = GeneratedContent.Strings(settings);
        var mines = new Dictionary<string, MineDefinition>(StringComparer.Ordinal);
        foreach (string series in MineSeries)
        {
            List<string> keys = names.Where(pair => pair.Key.StartsWith("IDName", StringComparison.Ordinal)
                    && pair.Value.Trim().EndsWith(series + " Mine", StringComparison.OrdinalIgnoreCase))
                .Select(pair => pair.Key).OrderBy(key => key, StringComparer.Ordinal).Take(10).ToList();
            for (int i = 0; i < keys.Count; i++)
            {
                int level = i + 1;
                bool contact = series is "Mechanical" or "Half-submerge";
                // Cross Wave: the tables' blast like the others (its own 25 % wider blast had no source; decision 2026-12-26)
                float radius = MineBlast[i] / 4f;
                mines[keys[i]] = new MineDefinition
                {
                    Key = keys[i],
                    Series = series,
                    Level = level,
                    Damage = MineDamage[i],
                    Radius = radius,
                    // Sticky 10 s: it clings to a passing hostile ship and goes off after 10 seconds (fandom "Sea mine" page, as
                    // Soldier96 sent it 2026-12-26; the 2007/2009 tables give every series 20 s). Cross Wave: that page says
                    // "20 seconds after being triggered", a lone source: it keeps the tables' plain 20 s fuse.
                    FuseSeconds = contact ? 0 : series == "Sticky" ? 10 : 20,
                    Contact = contact,
                    Sticky = series == "Sticky",
                    TriggerRadius = contact ? radius * TriggerPercent / 100f : 0f,
                    AdhereRange = series == "Sticky" ? radius * AdherePercent / 100f : 0f,
                    ShowRange = series == "Half-submerge" ? radius * ShowPercent / 100f : 0f,
                    Price = MinePrice[i],
                };
            }
        }
        var throwers = new Dictionary<string, ThrowerDefinition>(StringComparer.Ordinal);
        Dictionary<string, int> pictures = GeneratedContent.ArticlePictures(settings);
        foreach ((string kind, string suffix) in ThrowerSeries)
        {
            List<string> keys = names.Where(pair => pair.Key.StartsWith("IDName", StringComparison.Ordinal)
                    && pair.Value.Trim().EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                .Select(pair => pair.Key).OrderBy(key => key, StringComparer.Ordinal).Take(10).ToList();
            for (int i = 0; i < keys.Count; i++)
            {
                int level = i + 1;
                throwers[keys[i]] = new ThrowerDefinition
                {
                    Key = keys[i],
                    Kind = kind,
                    Photo = pictures.GetValueOrDefault(keys[i], ThrowerPhoto),
                    Level = level,
                    // fire 25 + 5 a level; smoke, mechanical hook and tracer 10 + 3 a level (WikiHouse) [research high]
                    Range = kind == "Fire" ? 25 + 5 * (level - 1) : 10 + 3 * (level - 1),
                    Amount = kind switch { "Fire" => FireBurn[i], "Slow" => MechanicalSlowPercent, "Tracer" => TracerPercent[i], _ => 13 + 3 * (level - 1) },
                    Seconds = kind switch { "Fire" => FireSeconds, "Slow" => MechanicalSeconds[i], "Tracer" => TracerSeconds[i], _ => SmokeSeconds[i] },
                    Price = ArmPrice[i],
                    Durability = ArmDurability[i],
                };
            }
        }
        lock (Gate)
        {
            _mines = mines;
            _throwers = throwers;
            _builtFor = settings.ResourcePath ?? "";
        }
    }

    /// <summary>The mine icon of a key: 190524 + its offset from IDName00004807 (50 icons, 50 keys) [estimate].</summary>
    public static int MineIcon(string key)
        => int.TryParse(key.AsSpan("IDName".Length), out int number) && number - FirstMineKey is >= 0 and < 50 ? MinePhoto + number - FirstMineKey : MinePhoto;

    /// <summary>Item properties of the mines and throwers (ItemCatalog merges them under hand-made and generated rows).</summary>
    public static Dictionary<string, Dictionary<string, object>> ItemProps()
    {
        var props = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
        foreach (MineDefinition mine in Mines.Values)
        {
            props[mine.Key] = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["Photo"] = (long)MineIcon(mine.Key), ["Kind"] = 0L, ["ItemType"] = 13L, ["GoodsType"] = MineGoodsType, ["Weight"] = 10L,
                ["Level"] = (long)mine.Level, ["NeedShipLevel"] = (long)mine.Level,
                ["MineDamage"] = (long)mine.Damage, ["MineRadius"] = (long)Math.Round(mine.Radius),
                // the 0.70 tooltip rows (suspend_goods.ini [common]: Detonation Time, Explosion Radius, Explosion Damages,
                // Adherence Limit, Discovery Radius, Triggered explosion Radius) [client]; a row only for what the series has
                ["BlastRadius"] = (long)Math.Round(mine.Radius), ["BlastHarm"] = (long)mine.Damage,
            };
            if (mine.FuseSeconds > 0) props[mine.Key]["DetonateTime"] = (long)mine.FuseSeconds;
            if (mine.TriggerRadius > 0) props[mine.Key]["TriggerRange"] = (long)Math.Round(mine.TriggerRadius);
            if (mine.AdhereRange > 0) props[mine.Key]["AdhereRange"] = (long)Math.Round(mine.AdhereRange);
            if (mine.ShowRange > 0) props[mine.Key]["ShowRange"] = (long)Math.Round(mine.ShowRange);
        }
        foreach (ThrowerDefinition thrower in Throwers.Values)
            props[thrower.Key] = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["Photo"] = (long)thrower.Photo, ["Kind"] = 0L, ["ItemType"] = 13L, ["GoodsType"] = "Hook", ["Weight"] = (long)ThrowerWeight,
                ["Level"] = (long)thrower.Level, ["DFG"] = (long)thrower.Durability, ["DFGMax"] = (long)thrower.Durability,
                ["ShipArmType"] = 5L, ["NeedSkill"] = "US_HOOK", ["NeedSkillLevel"] = (long)thrower.Level,
                ["GrappleRange"] = (long)thrower.Range, ["Thrower"] = thrower.Kind,
            };
        return props;
    }

    /// <summary>
    /// Goods rows (photo, price) and shelves: every shipyard boss that sells a level-L grappling hook (view 18) also sells the
    /// fire and smoke throwers of that level; mines are sold on the shipyard's item tab by the yard's tier (ClientSession
    /// ShipPartsSoldHere) [server].
    /// </summary>
    public static int Register(Dictionary<string, GoodsDefinition> goods, Dictionary<int, NpcDefinition> npcs)
    {
        int added = 0;
        foreach (MineDefinition mine in Mines.Values)
            if (goods.TryAdd(mine.Key, new GoodsDefinition { Photo = MineIcon(mine.Key), Price = mine.Price })) added++;
        foreach (ThrowerDefinition thrower in Throwers.Values)
            if (goods.TryAdd(thrower.Key, new GoodsDefinition { Photo = thrower.Photo, Price = thrower.Price })) added++;
        foreach (NpcDefinition npc in npcs.Values)
        {
            if (npc.Shop == null || !npc.Shop.TryGetValue(18, out List<string>? shelf)) continue;
            var hookLevels = shelf.Where(item => ItemCatalog.Text(item, "GoodsType") == "Hook" && ItemCatalog.Text(item, "Thrower").Length == 0)
                .Select(item => ItemCatalog.Number(item, "Level", 1)).ToHashSet();
            foreach (ThrowerDefinition thrower in Throwers.Values.Where(t => hookLevels.Contains(t.Level)).OrderBy(t => t.Level).ThenBy(t => t.Kind))
                if (!shelf.Contains(thrower.Key)) shelf.Add(thrower.Key);
        }
        return added;
    }
}
