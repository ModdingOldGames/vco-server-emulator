using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The numbers achievements count, read from the saved record alone, so a player, a full bot and a simulated bot are measured
/// alike. "deed:x" is a counter of CharacterRecord.Deeds, "set:x" the size of a CharacterRecord.DeedSets list, "places:kind"
/// the scenes of that kind among the places seen; the others are named in <see cref="Named"/>.
/// </summary>
public sealed class AchievementMeasures
{
    public const string Places = "places";

    private static readonly string[] WeaponSkills = ["SKILL_HAND", "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT"];
    private static readonly string[] CraftSkills = ["SKILL_SEWING", "SKILL_FOUNDRY", "SKILL_SHIPBUILDING", "SKILL_ALCHEMY"];
    private static readonly string[] GatheringSkills = ["SKILL_LUMBER", "SKILL_MINING", "SKILL_HALIEUTICS", "SKILL_PLANTING"];
    /// <summary>The kinds of find the client has a catalogue for (finding_&lt;kind&gt;.ini).</summary>
    private static readonly string[] FindingKinds = ["animal", "plant", "relic", "conch", "nature"];
    /// <summary>Amity from which a nation counts as friendly (ours, docs/design/achievements.md).</summary>
    private const int FriendlyAmity = 50;

    private readonly GameData _data;
    private readonly DiscoveryBook _finds;
    private readonly QuestBook _quests;
    private readonly PackAnimalCatalog _packs;
    private readonly ShipCatalogData _yard;
    private readonly Dictionary<int, string> _kinds;
    private readonly Dictionary<int, int> _regions;
    private readonly HashSet<string> _usualShipNames;
    private readonly Dictionary<string, Func<CharacterRecord, long>> _named;

    public AchievementMeasures(GameData data, EmulatorSettings settings)
    {
        _data = data;
        _finds = DiscoveryBook.For(settings);
        _quests = QuestBook.For(settings);
        _packs = PackAnimalCatalog.For(settings);
        _yard = ShipCatalog.Load(settings);
        _kinds = GeneratedContent.SceneSummaries(settings).ToDictionary(pair => pair.Key, pair => pair.Value.Kind);
        GameplayData gameplay = GameplayData.For(settings);
        _regions = _finds.Spots.ToDictionary(find => find.Id, find => ClientSession.FindingCoast(find, gameplay));
        _usualShipNames = _yard.Ships.Select(ClientSession.UsualShipName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _named = new Dictionary<string, Func<CharacterRecord, long>>
        {
            ["vocation"] = record => record.VocationExp < 0 ? 0 : _data.Rules.Vocation.LevelOf(record.VocationExp),
            ["skill:voyage"] = record => Skill(record, "SKILL_NAVIGATE"),
            ["skill:seabattle"] = record => Skill(record, "SKILL_SEABATTLE"),
            ["skill:eloquence"] = record => Skill(record, "SKILL_SPEECHCRAFT"),
            ["skill:weapon"] = record => WeaponSkills.Max(key => Skill(record, key)),
            ["skill:craft"] = record => CraftSkills.Max(key => Skill(record, key)),
            ["skill:gathering"] = record => GatheringSkills.Max(key => Skill(record, key)),
            ["tasks"] = record => record.CompletedQuests.Count,
            ["finds"] = record => record.Discoveries.Count,
            ["finds:kinds"] = record => Found(record).Select(find => find.Category).Where(FindingKinds.Contains).Distinct().Count(),
            // authenticated ones: a beast of a high grade is also sighted by walking past it, at any level
            ["finds:grade"] = record => (record.AuthenticatedDiscoveries ?? []).Select(id => _finds.ById.GetValueOrDefault(id)?.Grade ?? 0).DefaultIfEmpty(0).Max(),
            ["finds:proven"] = record => record.AuthenticatedDiscoveries?.Count ?? 0,
            ["finds:regions"] = record => Found(record).Select(find => _regions[find.Id]).Distinct().Count(),
            ["bounties"] = record => record.Bounties?.Done ?? 0,
            ["arena"] = record => record.ArenaWins,
            ["sunk"] = record => record.ShipsSunk,
            ["ships"] = record => record.Fleet?.Count ?? 0,
            ["ships:tier"] = record => (record.Fleet ?? []).Select(ship => _yard.Find(ship.Model)?.Tier ?? 0).DefaultIfEmpty(0).Max(),
            ["ships:maneuver"] = record => (record.Fleet ?? []).Select(ship => ship.LevelMove).DefaultIfEmpty(0).Max(),
            ["ships:named"] = record => Named(record.ShipName) || (record.Fleet ?? []).Any(ship => ship.Company.Length == 0 && Named(ship.Name)) ? 1 : 0,
            ["ships:fitted"] = record => record.ShipFigurehead != null && record.ShipArmour != null && record.ShipRam.Length > 0 && record.ShipHook.Length > 0 ? 1 : 0,
            ["ships:crew"] = record => record.Sailors,
            ["ships:company"] = record => (record.Fleet ?? []).Where(ship => ship.Company.Length > 0).Select(ship => ship.Grade).DefaultIfEmpty(0).Max(),
            ["purse"] = record => (long)Math.Max(0, record.Money) + record.Bank,
            ["drawings"] = record => record.Drawings.Count,
            ["companies:heard"] = record => record.StoryChoices.Count(choice => choice.StartsWith("heard-", StringComparison.Ordinal)),
            ["companies:rank"] = record => record.Companies.Values.Select(standing => standing.Rank).DefaultIfEmpty(0).Max(),
            ["companies:tasks"] = record => record.CompletedQuests.Count(done => _quests.Find(done.Id)?.Company.Length > 0),
            ["noble"] = record => record.Rank,
            ["amity"] = record => record.NationAmity.Values.Count(amity => amity >= FriendlyAmity),
            ["citizen"] = record => record.Nation.Length > 0 ? 1 : 0,
            ["titles"] = record => record.Titles.Count,
            ["guild"] = record => record.Guild.Length > 0 ? 1 : 0,
            ["friends"] = record => record.Friends.Count,
            ["quiz"] = record => record.QuizCorrect,
            ["pets:level"] = record => PetsOf(record).Select(pet => pet.Level).DefaultIfEmpty(0).Max(),
        };
    }

    public bool Knows(string measure) => _named.ContainsKey(measure) || Counted(measure) || measure.StartsWith("places:", StringComparison.Ordinal);

    /// <summary>Whether the number changes only where a deed is counted (ClientSession.Deed), so it is looked at only then.</summary>
    public static bool Counted(string measure) => measure.StartsWith("deed:", StringComparison.Ordinal) || measure.StartsWith("set:", StringComparison.Ordinal);

    public long Of(CharacterRecord record, string measure)
    {
        if (_named.TryGetValue(measure, out Func<CharacterRecord, long>? read)) return read(record);
        int colon = measure.IndexOf(':');
        if (colon < 0) return 0;
        string key = measure[(colon + 1)..];
        return measure[..colon] switch
        {
            "deed" => record.Deeds.GetValueOrDefault(key),
            "set" => record.DeedSets.TryGetValue(key, out SortedSet<string>? met) ? met.Count : 0,
            "places" => record.DeedSets.TryGetValue(Places, out SortedSet<string>? seen) ? seen.Count(place => IsPlace(place, key)) : 0,
            _ => 0,
        };
    }

    /// <summary>The kind of a scene in generated scenes.json ("city", "suburb", "island", "dock", "interior"), "" when it has none.</summary>
    public string KindOf(int scene) => _kinds.GetValueOrDefault(scene, "");

    /// <summary>Whether a scene is kept among the places seen: a town, its suburb, an island or a tavern of the world.</summary>
    public bool Counts(int scene) => new[] { "city", "suburb", "island", "tavern" }.Any(kind => IsPlace(scene.ToString(System.Globalization.CultureInfo.InvariantCulture), kind));

    private bool IsPlace(string place, string kind)
    {
        // a guild's colony is no island to discover
        if (!int.TryParse(place, out int scene) || scene / 1000 is >= 1701 and <= 1704) return false;
        // the taverns are the scenes <place>004 (docs/world-content.md)
        return kind == "tavern" ? scene % 1000 == 4 && KindOf(scene) == "interior" : KindOf(scene) == kind;
    }

    /// <summary>
    /// What a save from before the system proves about the new counters, as a lower limit: the hunts, logs, ore and catches of the
    /// Exploration Log, the places of the finds, the pets still owned. Everything else starts at nothing.
    /// </summary>
    public void Seed(CharacterRecord record)
    {
        void AtLeast(string deed, long amount) { if (amount > record.Deeds.GetValueOrDefault(deed)) record.Deeds[deed] = amount; }
        long Field(string activity) => record.ExplorationCounts.Where(pair => pair.Key.EndsWith(":" + activity, StringComparison.Ordinal)).Sum(pair => (long)pair.Value);
        AtLeast("kill", Field("wildlife"));
        AtLeast("wood", Field("SKILL_LUMBER"));
        AtLeast("ore", Field("SKILL_MINING"));
        AtLeast("fish", Field("SKILL_HALIEUTICS"));
        foreach (int scene in Found(record).Select(find => find.Scene).Append(record.LastPort).Append(record.Scene).Distinct())
        {
            // a port or a tavern lies in its town: who was at the quay of Lisbon was in Lisbon
            if (Counts(scene)) Meet(record, Places, scene.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (scene % 1000 is 2 or 4 && KindOf(scene / 1000 * 1000 + 1) == "city")
                Meet(record, Places, (scene / 1000 * 1000 + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        foreach (PetRecord pet in PetsOf(record)) Meet(record, "pets", pet.Kind);
        MeetPack(record, _packs);
    }

    /// <summary>
    /// What a captain's own pack animals show (docs/design/packanimal.md section 11a): the kinds owned, the Old Drover's packs worn,
    /// the heaviest load, an animal of its captain's name. Looked at after every change; the lent donkey is not his.
    /// </summary>
    public static void MeetPack(CharacterRecord record, PackAnimalCatalog book)
    {
        if (record.PackTrain is not { } train) return;
        foreach (string animal in train.Owned) Meet(record, "packanimals", animal);
        foreach (ItemStack worn in train.Worn.Values)
            if (book.Piece(worn.Name) is { Grade: PackPiece.FoundGrade }) Meet(record, "packdrover", worn.Name);
        if (train.Lent || train.Owned.Count == 0) return;
        Best(record, "packload", (long)Math.Floor(PackAnimalCatalog.Load(train)));
        if (train.Name.Length > 0 && train.Name.Equals(record.Name, StringComparison.OrdinalIgnoreCase)) Best(record, "packnamesake", 1);
    }

    /// <summary>A pack for an animal, sewn by the captain himself.</summary>
    public static void Sewn(CharacterRecord record, PackAnimalCatalog book, string article)
    {
        if (book.Piece(article) != null) Count(record, "packsewn");
    }

    public static void Count(CharacterRecord record, string deed, long amount = 1)
    {
        if (amount > 0) record.Deeds[deed] = record.Deeds.GetValueOrDefault(deed) + amount;
    }

    /// <summary>Keeps the highest number reached.</summary>
    public static void Best(CharacterRecord record, string deed, long value)
    {
        if (value > record.Deeds.GetValueOrDefault(deed)) record.Deeds[deed] = value;
    }

    /// <summary>Notes something met; true when it is new.</summary>
    public static bool Meet(CharacterRecord record, string set, string what)
    {
        if (what.Length == 0) return false;
        if (!record.DeedSets.TryGetValue(set, out SortedSet<string>? met)) record.DeedSets[set] = met = new SortedSet<string>(StringComparer.Ordinal);
        return met.Add(what);
    }

    private IEnumerable<DiscoveryDefinition> Found(CharacterRecord record)
        => record.Discoveries.Select(id => _finds.ById.GetValueOrDefault(id)).OfType<DiscoveryDefinition>();

    private static IEnumerable<PetRecord> PetsOf(CharacterRecord record)
        => record.PetRoster.Concat(record.Items?.Values.AsEnumerable() ?? [])
            .Concat((record.Bags ?? []).Where(bag => bag.Key != ViewId.BagItems).SelectMany(bag => bag.Value.Values)).Select(item => item.Pet).OfType<PetRecord>();

    private bool Named(string name) => name.Length > 0 && !_usualShipNames.Contains(name);

    private int Skill(CharacterRecord record, string key)
    {
        int id = _data.Creation.Skills.IndexOf(key);
        return id >= 0 ? record.Skills.FirstOrDefault(skill => skill.Id == id)?.Level ?? 0 : record.LearnedSkills.GetValueOrDefault(key);
    }
}
