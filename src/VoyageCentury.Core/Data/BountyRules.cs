using System.Runtime.CompilerServices;
using System.Text.Json;
using VoyageCentury.Core.Configuration;

namespace VoyageCentury.Core.Data;

/// <summary>Tuning of the bounty boards (data/game/bounties.json "Rules"; docs/design/bounty-boards.md has the measured results).
/// Arrays are easy, medium, hard. Every value is an estimate of this remake.</summary>
public sealed class BountyAttackRow
{
    public int Level { get; set; }
    /// <summary>Easy, medium, hard.</summary>
    public int[] Percent { get; set; } = [100, 100, 100];
    /// <summary>Hit points, percent of the median monster of the target's level, easy, medium, hard; a row without them takes
    /// <see cref="BountyRules.LandHpPercent"/>.</summary>
    public int[]? HpPercent { get; set; }
}

public sealed class BountyRules
{
    /// <summary>Levels a land target stands above the character's fighting strength.</summary>
    public int[] LandLevelOffset { get; set; } = [0, 2, 4];
    /// <summary>Land target stats, percent of the median monster of its level.</summary>
    public int[] LandHpPercent { get; set; } = [220, 360, 520];
    /// <summary>Land target attack, percent of the ordinary monster of its level, by the character's strength (straight lines
    /// between the rows): a character's hit points outgrow the wild, so a harder target must hit ever harder
    /// (fitted with BossFightSim, BountyBalanceTests).</summary>
    public List<BountyAttackRow> LandAttackPercent { get; set; } = [new() { Level = 1, Percent = [100, 125, 145] }];

    /// <summary>Land target hit points by the character's strength, straight lines between the rows as <see cref="LandAttack"/>.</summary>
    public int LandHp(double level, int difficulty)
    {
        int Of(BountyAttackRow r) => r.HpPercent is { Length: 3 } p ? p[difficulty] : LandHpPercent[difficulty];
        int next = LandAttackPercent.FindIndex(r => r.Level > level);
        if (next == 0) return Of(LandAttackPercent[0]);
        if (next < 0) return Of(LandAttackPercent[^1]);
        BountyAttackRow a = LandAttackPercent[next - 1], b = LandAttackPercent[next];
        return (int)Math.Round(Of(a) + (Of(b) - Of(a)) * (level - a.Level) / (b.Level - a.Level));
    }

    public int LandAttack(double level, int difficulty)
    {
        int next = LandAttackPercent.FindIndex(r => r.Level > level);
        if (next == 0) return LandAttackPercent[0].Percent[difficulty];
        if (next < 0) return LandAttackPercent[^1].Percent[difficulty];
        BountyAttackRow a = LandAttackPercent[next - 1], b = LandAttackPercent[next];
        return (int)Math.Round(a.Percent[difficulty] + (b.Percent[difficulty] - a.Percent[difficulty]) * (level - a.Level) / (b.Level - a.Level));
    }
    public int[] LandDefencePercent { get; set; } = [100, 110, 120];
    /// <summary>Share of the best gear ever owned in the fighting strength; the rest is the weapon skill.</summary>
    public int GearSharePercent { get; set; } = 25;
    /// <summary>How much of the defence a weapon's stance takes away counts against the fighting strength (ClientSession.StanceFactor):
    /// at 100 a gun without Armor Knowledge (0.3 of the defence) counts for 30 %.</summary>
    public int StanceSharePercent { get; set; }
    /// <summary>Weapon skill level from which a captain rated with that weapon gets land sheets (the axe and the gun win too few easy
    /// fights below it, coordinator 2026-12-23).</summary>
    public Dictionary<string, int> LandOpensAtLevel { get; set; } = [];
    /// <summary>Share of the way out a reward pays for: three bounties can be done on one trip.</summary>
    public int TravelSharePercent { get; set; } = 33;
    /// <summary>What a bounty pays of the same time spent hunting.</summary>
    public int[] RewardPercent { get; set; } = [70, 80, 90];
    /// <summary>The same at sea, lower: three sea bounties lie on one course more often.</summary>
    public int[] SeaRewardPercent { get; set; } = [55, 65, 75];
    /// <summary>Duels out of a hundred the player's best ship must win against the ship posted for her.</summary>
    public int[] SeaWinPercent { get; set; } = [90, 70, 45];
    public int[] SeaHullPercent { get; set; } = [110, 135, 165];
    public int[] SeaCannonsPercent { get; set; } = [100, 110, 125];
    public int[] SeaSailorsPercent { get; set; } = [100, 110, 125];
    public int SeaDuels { get; set; } = 24;
    /// <summary>Seconds between two ordinary fights at sea: finding the next ship, repairs.</summary>
    public int SeaSearchSeconds { get; set; } = 180;
    /// <summary>Seconds an ordinary land kill takes in the comparison (InstanceBalanceTests: 6-15 s).</summary>
    public int HuntKillSeconds { get; set; } = 12;
    public int SettleSeconds { get; set; } = 30;
    /// <summary>Order experience, percent of making the articles. Every order pays it in full, however many are handed in.</summary>
    public int OrderExperiencePercent { get; set; } = 50;
    public int MaxOrderAmount { get; set; } = 20;
    public int MaxWearables { get; set; } = 5;
    public int MaxOrderWeight { get; set; } = 250;
    public float ClaimRange { get; set; } = 9;
    /// <summary>Metres between a land target and any way into its scene, or any NPC.</summary>
    public float EntryDistance { get; set; } = 30;
    public float NpcDistance { get; set; } = 20;
    /// <summary>World-map units between a sea target and any port mark, and how far off its port it may lie.</summary>
    public float PortDistance { get; set; } = 45;
    public float PortSearchRadius { get; set; } = 110;
    public float SeaAggroRadius { get; set; } = 40;
    /// <summary>0.70 sail cloths (textures/object/sails) and black flags (textures/object/flags) the captains fly, one of each.</summary>
    public int[] SailCloths { get; set; } = [SeaNpcDefinition.PirateBlackSailCloth];
    public int[] Flags { get; set; } = [0];
}

public sealed class BountyCulture
{
    public List<string> Places { get; set; } = [];
    public List<string> Men { get; set; } = [];
    public List<string> Women { get; set; } = [];
    public List<string> Beasts { get; set; } = [];

    /// <summary>The list a nature draws its names from (BountyTexts.Nature.Names).</summary>
    public List<string> Named(string kind) => kind switch { Sessions.BountyTexts.BeastNames => Beasts, Sessions.BountyTexts.WomenNames => Women, _ => Men };
}

public sealed class BountyWanderers
{
    public List<string> Kinds { get; set; } = [];
    public List<int> Scenes { get; set; } = [];
}

public sealed class BountyData
{
    private static readonly ConditionalWeakTable<EmulatorSettings, BountyData> All = new();

    public BountyRules Rules { get; set; } = new();
    public Dictionary<string, BountyCulture> Cultures { get; set; } = [];
    /// <summary>What a story calls a wild map: "near Lisbon", not "near Lisbon Suburb" (no translation can bend that).</summary>
    public Dictionary<string, string> StoryPlaces { get; set; } = [];
    /// <summary>Nature (BountyTexts.Natures) to the monster kinds that are of it.</summary>
    public Dictionary<string, List<string>> Kinds { get; set; } = [];

    /// <summary>Kinds that also hide on grounds where they have no home (scenes), at any strength: outlaws, the dead, beasts of prey.</summary>
    public List<BountyWanderers> Wanderers { get; set; } = [];

    private Dictionary<string, Sessions.BountyTexts.Nature>? _natures;

    /// <summary>What a monster kind is to a bounty; null when it is never one.</summary>
    public Sessions.BountyTexts.Nature? NatureOf(string kind)
        => (_natures ??= Kinds.SelectMany(k => k.Value.Select(name => (name, Nature: Sessions.BountyTexts.Natures[k.Key]))).ToDictionary(k => k.name, k => k.Nature)).GetValueOrDefault(kind);

    public static BountyData For(EmulatorSettings settings) => All.GetValue(settings, key =>
    {
        string path = key.Resolve(Path.Combine("data", "game", "bounties.json"));
        return File.Exists(path) ? JsonSerializer.Deserialize<BountyData>(File.ReadAllText(path), EmulatorSettings.Json) ?? new() : new();
    });

    /// <summary>The culture whose names fit a place; the western one when no list has it.</summary>
    public BountyCulture CultureOf(string place)
        => Cultures.Values.FirstOrDefault(c => c.Places.Contains(place, StringComparer.OrdinalIgnoreCase))
           ?? Cultures.GetValueOrDefault("western") ?? new BountyCulture();
}
