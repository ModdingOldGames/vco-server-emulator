using System.Runtime.CompilerServices;
using System.Text.Json;
using OpenVCO.Formats.Scenes;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>How hard enemies strike in a country of a level: fitted by simulated fights so that an ordinary captain of that level, alone
/// and without a potion, loses about a third of his strength in an ambush, and wins the last fight of a short run nearly always, of
/// the longest three times in four (OverlandBalanceTests; the ordinary monsters' attack is far too weak for a fight that counts).</summary>
public sealed class OverlandAttack
{
    public int Level { get; set; }
    public int Foe { get; set; }
    /// <summary>By the lengths, in their order.</summary>
    public List<int> Boss { get; set; } = [];
    /// <summary>What a shot takes in percent of a blow, for an enemy with a gun (OverlandFoe.Shoots). Fitted at 15 stops: a gunner who steps back
    /// after every shot wins at least 85 %, after every second one at least 45 %.</summary>
    public int Shot { get; set; }
}

/// <summary>What a run of one length is like (data/game/overland/rules.json).</summary>
public sealed class OverlandLength
{
    public int Stops { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Minutes a captain alone needs; the reward goes by it [ours].</summary>
    public int Minutes { get; set; }
    public int ChestPiecePercent { get; set; }
    /// <summary>The choice before the last fight (the owner, 2026-12-28): the same enemy striking with so many percent of his usual attack, for a better chance
    /// at the country's own piece and nothing else. 0 = this length offers none.</summary>
    public int HardAttackPercent { get; set; }
    public int HardChestPiecePercent { get; set; }
    public int PieceChance(bool hard) => hard && HardAttackPercent > 0 ? HardChestPiecePercent : ChestPiecePercent;
    /// <summary>The last fight: share of an ordinary monster's hit points; how hard he strikes is in OverlandRules.Attacks.</summary>
    public int BossHpPercent { get; set; }
    /// <summary>Of those minutes, what the last stop takes [estimate].</summary>
    public int LastMinutes { get; set; }
    /// <summary>Experience of all steps before the last stop together, and of the finished road, in percent of what ordinary hunting would
    /// teach in all the minutes [ours; the owner, 2026-12-27: steps that grow, and a big reward at the end].</summary>
    public int StepsPercent { get; set; } = 65;
    public int EndPercent { get; set; } = 55;
}

/// <summary>Every number of the overland expeditions (docs/design/expeditions.md; the value ledger names each as ours).</summary>
public sealed class OverlandRules
{
    public List<OverlandLength> Lengths { get; set; } = [];
    /// <summary>What a run pays in silver, of what ordinary hunting would in that time; the part its stops pay, the rest is in the last chest.
    /// Experience goes by the lengths (OverlandPay).</summary>
    public int RewardPercent { get; set; } = 80;
    public int StopsSharePercent { get; set; } = 60;
    public int StopPiecePercent { get; set; } = 4;
    public int SuppliesPercent { get; set; } = 10;
    public int RestPercent { get; set; } = 40;
    public int PickedUpPercent { get; set; } = 30;
    public int CheckBase { get; set; } = 60;
    public int CheckStep { get; set; } = 5;
    public int CheckStepFighting { get; set; } = 2;
    public int CheckLeast { get; set; } = 10;
    public int CheckMost { get; set; } = 95;
    public int EasyLess { get; set; } = 3;
    public int HardMore { get; set; } = 4;
    public double NeedPerLevel { get; set; } = 0.3;
    public int NeedMost { get; set; } = 30;
    public int FoeHpPercent { get; set; } = 90;
    /// <summary>Every how many milliseconds an enemy of an expedition strikes, busy computer or not; all last fights are fitted to it.</summary>
    public int EnemyBlowMs { get; set; } = 2000;
    public List<OverlandAttack> Attacks { get; set; } = [];
    public int BossLevelMore { get; set; } = 2;
    /// <summary>For each one more in the party.</summary>
    public int PartyHpPercent { get; set; } = 60;
    public int PartyAttackPercent { get; set; } = 8;
    /// <summary>Party sizes from which one more enemy comes.</summary>
    public List<int> MoreFoesFrom { get; set; } = [3, 5];
    public int WarnLevelsBelow { get; set; } = 10;
    /// <summary>The Waymaster calls a road hard whose worst fight would cost the captain so much of his hit points (percent, on average).</summary>
    public int HardFrom { get; set; } = 90;
    /// <summary>After so many fights without pressing a ready gear skill the next one calls it to mind.</summary>
    public int GearIdleFights { get; set; } = 2;
    /// <summary>So many levels above his own strength a captain can still learn from: a higher country gives him no more experience.</summary>
    public int LearnLevelsAbove { get; set; } = 3;
    /// <summary>Experience of an encounter met again before an expedition was finished in that country, in percent.</summary>
    public int AgainPercent { get; set; } = 25;
    /// <summary>The first and the last step of a road, in percent of the mean step: going on is worth more than turning round.</summary>
    public int StepFirstPercent { get; set; } = 70;
    public int StepLastPercent { get; set; } = 130;
    /// <summary>A camp on the road, in percent of a step at its place.</summary>
    public int CampStepPercent { get; set; } = 50;
    public int OwnFights { get; set; } = 4;
    public int OwnOthers { get; set; } = 8;
    public int OwnLasts { get; set; } = 2;
    public int PiecesInSet { get; set; } = 6;

    /// <summary>What a shot takes in percent of a blow in a country of this level: the row at or above it.</summary>
    public int Shot(int level) => (Attacks.Find(r => r.Level >= level) ?? Attacks.LastOrDefault())?.Shot ?? 0;

    /// <summary>The attack at a level: straight lines between the rows. -1 = an ordinary enemy, else the last one of a length.</summary>
    public double? Attack(int level, int length)
    {
        if (Attacks.Count == 0) return null;
        double Of(OverlandAttack row) => length < 0 || length >= row.Boss.Count ? row.Foe : row.Boss[length];
        int next = Attacks.FindIndex(r => r.Level >= level);
        if (next < 0) return Of(Attacks[^1]);
        if (next == 0 || Attacks[next].Level == level) return Of(Attacks[next]);
        (OverlandAttack a, OverlandAttack b) = (Attacks[next - 1], Attacks[next]);
        return Of(a) + (Of(b) - Of(a)) * (level - a.Level) / (b.Level - a.Level);
    }
}

/// <summary>Help for a check: something found out or brought.</summary>
public sealed class OverlandHelp
{
    public string When { get; set; } = "";
    /// <summary>An article that helps and is used up; "" = none.</summary>
    public string Item { get; set; } = "";
    public int Add { get; set; } = 10;
    public string Say { get; set; } = "";
}

public sealed class OverlandCheck
{
    /// <summary>One of these; the best the party has counts.</summary>
    public List<string> Skills { get; set; } = [];
    /// <summary>"easy", "" (normal) or "hard".</summary>
    public string Hard { get; set; } = "";
    /// <summary>A level of its own instead of the city's; 0 = the city's.</summary>
    public int Needed { get; set; }
    public List<OverlandHelp> Help { get; set; } = [];
}

/// <summary>What a page, a thing looked at, a won fight or an ending does. Once in a run.</summary>
public sealed class OverlandDeed
{
    public Dictionary<string, string> Set { get; set; } = [];
    /// <summary>Hit points in percent of all he has; hurting never knocks out.</summary>
    public int Hurt { get; set; }
    public int Heal { get; set; }
    public int Silver { get; set; }
    public List<LootDrop> Give { get; set; } = [];
    /// <summary>A word known for the rest of this run.</summary>
    public string Learn { get; set; } = "";
    /// <summary>A word the character keeps for good (StoryChoices).</summary>
    public string Remember { get; set; } = "";
    /// <summary>The fight that begins, by its key.</summary>
    public string Fight { get; set; } = "";
    /// <summary>What it does to everybody on the road until its end, and why (docs/design/expeditions.md 6.5).</summary>
    public List<OverlandFeeling> Feel { get; set; } = [];
    /// <summary>Takes the bad effects of the road away.</summary>
    public bool Ease { get; set; }
    /// <summary>The ending that settles the stop.</summary>
    public string End { get; set; } = "";
}

/// <summary>An effect of the road (data/game/overland/effects.json) and where it comes from: "from a spoon of thyme honey".</summary>
public sealed class OverlandFeeling
{
    public string Effect { get; set; } = "";
    public string Why { get; set; } = "";
}

public sealed class OverlandEffect
{
    public string Key { get; set; } = "";
    public bool Debuff { get; set; }
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    /// <summary>The client's effect whose picture it borrows.</summary>
    public string Icon { get; set; } = "";
    /// <summary>Goes when this one comes.</summary>
    public string Opposite { get; set; } = "";
    public Dictionary<string, int> Effects { get; set; } = [];
}

/// <summary>data/game/overland/effects.json</summary>
public sealed class OverlandEffects
{
    public int MostGood { get; set; } = 3;
    public int MostBad { get; set; } = 2;
    /// <summary>How long a good one stays after the road's end, however it ended (the owner, 2026-12-27).</summary>
    public int AfterSeconds { get; set; } = 3600;
    public List<OverlandEffect> Effects { get; set; } = [];

    public OverlandEffect? Find(string key) => Effects.Find(e => e.Key == key);
}

public sealed class OverlandAnswer
{
    public string When { get; set; } = "";
    public string Text { get; set; } = "";
    /// <summary>A page, or "leave".</summary>
    public string To { get; set; } = "";
    public string Else { get; set; } = "";
    public OverlandCheck? Check { get; set; }
    public int Silver { get; set; }
    public string Item { get; set; } = "";
}

public sealed class OverlandPage
{
    public string Id { get; set; } = "";
    /// <summary>Who speaks (a person of the stop, "pack" = the Packmaster); "" = told, not spoken.</summary>
    public string Who { get; set; } = "";
    public string Says { get; set; } = "";
    public List<TalkVariant> Instead { get; set; } = [];
    public OverlandDeed Do { get; set; } = new();
    public List<OverlandAnswer> Answers { get; set; } = [];
}

public sealed class OverlandPerson
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Title { get; set; } = "";
    public int Model { get; set; }
    /// <summary>A place of the map; "" = named like the person.</summary>
    public string Place { get; set; } = "";
    /// <summary>States of the map in which he is there, as in a room.</summary>
    public string When { get; set; } = "";
    /// <summary>"sit" = he sits on the ground; "" = he stands.</summary>
    public string Pose { get; set; } = "";
    /// <summary>What one of our own animals carries, 0 to 4 (OwnAnimals).</summary>
    public int PackLoad { get; set; }
    /// <summary>The page a talk with him begins with.</summary>
    public string Page { get; set; } = "start";
}

public sealed class OverlandFoe
{
    public string Name { get; set; } = "";
    public int Model { get; set; }
    /// <summary>The ordinary kind whose weapon he carries (MonsterArms); "" = by his name.</summary>
    public string Kin { get; set; } = "";
    public string Place { get; set; } = "";
    /// <summary>Levels above or below the city's.</summary>
    public int Level { get; set; }
    public int Hp { get; set; } = 100;
    public int Attack { get; set; } = 100;
    /// <summary>Hit rate in percent of usual.</summary>
    public int Hit { get; set; } = 100;
    public bool Boss { get; set; }
    /// <summary>He has a gun and shoots at whom he can not strike; at most one in a fight, in at most a third of a city's fights, not in Athens.</summary>
    public bool Shoots { get; set; }
    /// <summary>Not there when this holds.</summary>
    public string Unless { get; set; } = "";
}

/// <summary>What the last enemy does besides striking: a spot of the ground is marked, a moment later it hurts whoever stands on it. Each spot is a
/// place of the map and a state of the same name with off, warn and on.</summary>
public sealed class OverlandTrick
{
    /// <summary>At these shares of his hit points, in percent.</summary>
    public List<int> At { get; set; } = [50];
    public List<string> Spots { get; set; } = [];
    public float Radius { get; set; } = 3;
    /// <summary>Seconds from the mark to the harm, and how long the harm stays.</summary>
    public int Warn { get; set; } = 2;
    public int Lasts { get; set; } = 8;
    /// <summary>Percent of all hit points a second.</summary>
    public int Hurt { get; set; } = 4;
    /// <summary>How many spots at once, those nearest to the captain.</summary>
    public int Count { get; set; } = 1;
    /// <summary>What the Packmaster calls, and what is said of it.</summary>
    public string Cry { get; set; } = "";
    public string Says { get; set; } = "";
}

public sealed class OverlandFight
{
    public OverlandTrick? Trick { get; set; }
    public List<OverlandFoe> Foes { get; set; } = [];
    /// <summary>Who comes as well when the party is bigger, in this order.</summary>
    public List<OverlandFoe> More { get; set; } = [];
    /// <summary>The page after the victory.</summary>
    public string Won { get; set; } = "";
}

public sealed class OverlandEnd
{
    /// <summary>Of a stop's full pay: 100 whatever way it was solved, 80 half solved, 60 after a failed check, 0 walked past.</summary>
    public int Pay { get; set; } = 100;
    public List<LootDrop> Goods { get; set; } = [];
    public string Say { get; set; } = "";
    /// <summary>Nothing is taken from this place: silver and finds come from the Waymaster, and the lines say so.</summary>
    public bool Handed { get; set; }
}

public sealed class OverlandNeed
{
    public int Silver { get; set; }
    public string Item { get; set; } = "";
    public string Skill { get; set; } = "";
    public int Level { get; set; }
}

/// <summary>One encounter: a small map, its people, what they say, what can come of it.</summary>
public sealed class OverlandStop
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>fight, people, find, riddle, rest, camp or last.</summary>
    public string Kind { get; set; } = "";
    public int Map { get; set; }
    public string Landform { get; set; } = "";
    /// <summary>What the Packmaster has heard of it.</summary>
    public string Hearsay { get; set; } = "";
    /// <summary>The way is marked "unknown" instead of by its kind.</summary>
    public bool Unknown { get; set; }
    public OverlandNeed? Need { get; set; }
    /// <summary>Only offered to a captain of whom this holds; "" = to all.</summary>
    public string After { get; set; } = "";
    /// <summary>Stops that should not come in the same journey as this one (two gem pits). A wish: it gives way before a journey would get shorter.</summary>
    public List<string> NotWith { get; set; } = [];
    /// <summary>Stops, or moods ("merry", "serious"), that should not come directly before or after this one; a camp between them is enough. A wish as well.</summary>
    public List<string> NotNextTo { get; set; } = [];
    /// <summary>"merry", "serious" or "" for neither: only for NotNextTo.</summary>
    public string Mood { get; set; } = "";
    public string Piece { get; set; } = "";
    /// <summary>"none": no named piece is ever found here, for a stop where a find would be out of place (a grave).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool NoPiece => Piece == "none";
    public List<OverlandPerson> People { get; set; } = [];
    public List<OverlandPage> Talk { get; set; } = [];
    /// <summary>Things of the map one can look at, open or dig up: the page by the thing's name.</summary>
    public Dictionary<string, string> Things { get; set; } = [];
    public Dictionary<string, OverlandFight> Fights { get; set; } = [];
    public Dictionary<string, OverlandEnd> Ends { get; set; } = [];
    /// <summary>For the editor, never shown: what makes a fight more than one against robbers or beasts; "" = nothing does. At most three such in a city.</summary>
    public string Twist { get; set; } = "";
    /// <summary>For the editor, never shown: which piece of this city's history or trade it stands on, so that no other city could have it.</summary>
    public string OnlyHere { get; set; } = "";
    /// <summary>Said by the Packmaster on arriving; "" = nothing.</summary>
    public string Arrive { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore] public bool Shared { get; set; }
    public bool IsFight => Kind == "fight";
    public OverlandPage? Page(string id) => Talk.Find(p => p.Id == id);

    /// <summary>The page with which somebody goes on: the one he was left at, but his first one again when that leads nowhere any more and the first still does.
    /// Whoever had asked Jens where the wine is could never tell him the answer.</summary>
    public string PageNow(string person, string first, IReadOnlyDictionary<string, string> left, Func<string, bool> knows, Func<string, bool> tried)
    {
        string at = left.GetValueOrDefault(person, first);
        return at != first && !LeadsOn(at, knows, tried) && LeadsOn(first, knows, tried) ? first : at;
    }

    /// <summary>What was told after a fight and still waits for its answer (the page of nobody in particular), or "". The Packmaster asks again.</summary>
    public string Unanswered(IReadOnlyDictionary<string, string> left, Func<string, bool> knows, Func<string, bool> tried)
        => left.GetValueOrDefault("") is { } told && LeadsOn(told, knows, tried) ? told : "";

    private bool LeadsOn(string id, Func<string, bool> knows, Func<string, bool> tried)
        => Page(id) is { } page && page.Answers.Where((a, i) => a.To != "leave" && a.Silver == 0 && a.Item.Length == 0 && (a.When.Length == 0 || knows(a.When)) && !tried(page.Id + "/" + i)).Any();
}

public sealed class OverlandGuide
{
    public string Name { get; set; } = "";
    public int Model { get; set; }
    public int Scene { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public int Facing { get; set; }
    public string Greeting { get; set; } = "";
    /// <summary>What he answers when asked how it goes; one after another.</summary>
    public List<string> Rules { get; set; } = [];
}

public sealed class OverlandPiece
{
    public string Item { get; set; } = "";
    /// <summary>weapon, outfit, hat or recipe.</summary>
    public string Kind { get; set; } = "";
    /// <summary>Where one hears of it: "from the kiln at Eleusis".</summary>
    public string From { get; set; } = "";
}

/// <summary>What one can set out on: a city's own country, or a fixed trip like the Honey Road.</summary>
public sealed class OverlandTrip
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Region { get; set; } = "";
    public int Level { get; set; }
    public OverlandGuide Waymaster { get; set; } = new();
    public OverlandGuide Packmaster { get; set; } = new();
    /// <summary>A trip whose stops are always these, in this order; empty = drawn.</summary>
    public List<string> Fixed { get; set; } = [];
    public int Minutes { get; set; }
    /// <summary>Of a fixed trip: what OverlandLength says for the drawn ones.</summary>
    public int LastMinutes { get; set; }
    public int StepsPercent { get; set; } = 65;
    public int EndPercent { get; set; } = 55;
    /// <summary>Costs nothing, and a fall takes no reputation.</summary>
    public bool Free { get; set; }
    /// <summary>The word kept for the first ending: this and "treasure", "early" or "beaten"; "" = none.</summary>
    public string Remember { get; set; } = "";
    /// <summary>The article that is in the chest the first time only.</summary>
    public string Keepsake { get; set; } = "";
    public List<OverlandStop> Stops { get; set; } = [];
    public List<OverlandPiece> Pieces { get; set; } = [];
    public List<LootDrop> Goods { get; set; } = [];

    /// <summary>Articles without another source that may lie in the last chest here (gear.json).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public List<OverlandGear> Gear { get; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public List<string> Problems { get; } = [];
    /// <summary>Whether its pack is complete: only then it is offered.</summary>
    public bool Open => Problems.Count == 0;
    public bool IsFixed => Fixed.Count > 0;
    public OverlandStop? Stop(string key) => Stops.Find(s => s.Key == key);

    /// <summary>Every article one can bring home from it.</summary>
    public IEnumerable<string> Finds()
        => Pieces.Select(p => p.Item).Append(Keepsake).Concat(Goods.Select(g => g.Item)).Concat(Gear.Select(g => g.Item))
            .Concat(Stops.SelectMany(s => s.Ends.Values.SelectMany(e => e.Goods).Concat(s.Talk.SelectMany(p => p.Do.Give))).Select(g => g.Item))
            .Where(item => item.Length > 0).Distinct();
}

/// <summary>The trips, their stops and people (data/game/overland).</summary>
public sealed class OverlandBook
{
    private static readonly ConditionalWeakTable<EmulatorSettings, OverlandBook> All = new();
    public const int FirstPerson = 830_000, FirstFoe = 840_000, LastFoe = 849_999;
    public static readonly string[] Kinds = ["fight", "people", "find", "riddle", "rest", "camp", "last"];

    public OverlandRules Rules { get; private init; } = new();
    public OverlandEffects Effects { get; private init; } = new();
    public List<OverlandTrip> Trips { get; private init; } = [];
    /// <summary>Who of which stop an NPC is: the trip, the stop's key, the person ("pack" = the Packmaster).</summary>
    public Dictionary<int, (string Trip, string Stop, string Person)> People { get; } = [];
    public Dictionary<int, OverlandTrip> Waymasters { get; } = [];

    public static bool IsTrail(int scene) => RoomFile.IsRoom(scene) && Rooms.Get(scene) is { Kind: "trail" };

    public OverlandTrip? Trip(string key) => Trips.Find(t => t.Key == key);
    public OverlandTrip? TripOf(int map) => Trips.Find(t => t.Stops.Any(s => s.Map == map));
    public OverlandLength? Length(int stops) => Rules.Lengths.Find(l => l.Stops == stops);

    public static OverlandBook For(EmulatorSettings settings) => All.GetValue(settings, Load);

    private static OverlandBook Load(EmulatorSettings settings)
    {
        RoomCatalog.Load(settings); // the maps
        string folder = settings.World.OverlandFolder.Length > 0 ? settings.Resolve(settings.World.OverlandFolder) : settings.Resolve(Path.Combine("data", "game", "overland"));
        T? Read<T>(string path) where T : class
        {
            try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), EmulatorSettings.Json) : null; }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Warn("Overland", $"{Path.GetFileName(path)}: {e.Message}"); return null; }
        }
        var book = new OverlandBook { Rules = Read<OverlandRules>(Path.Combine(folder, "rules.json")) ?? new(), Effects = Read<OverlandEffects>(Path.Combine(folder, "effects.json")) ?? new() };
        if (!Directory.Exists(folder)) return book;
        OverlandGearFile? found = Read<OverlandGearFile>(Path.Combine(folder, "gear.json"));
        OverlandGearFile gear = found ?? new();
        if (found != null) OverlandFinds.Use(found); // a folder of a test without the file leaves the shipped points alone
        var shared = new Dictionary<string, List<OverlandStop>>();
        foreach (string file in Directory.GetFiles(folder, "shared-*.json").Order(StringComparer.Ordinal))
            shared[Path.GetFileNameWithoutExtension(file)["shared-".Length..]] = Read<List<OverlandStop>>(file) ?? [];
        foreach (string file in Directory.GetFiles(folder, "*.json").Order(StringComparer.Ordinal))
        {
            if (Path.GetFileName(file) is "rules.json" or "effects.json" or "gear.json" || Path.GetFileName(file).StartsWith("shared-", StringComparison.Ordinal)) continue;
            if (Read<OverlandTrip>(file) is not { } trip) continue;
            if (!trip.IsFixed)
                foreach (OverlandStop stop in shared.GetValueOrDefault(trip.Region) ?? [])
                {
                    stop.Shared = true;
                    trip.Stops.Add(stop);
                }
            trip.Gear.AddRange(gear.Found.GetValueOrDefault(trip.Key) ?? []);
            trip.Problems.AddRange(OverlandCheckup.Of(trip, book.Rules, book.Effects));
            book.Trips.Add(trip);
        }
        return book;
    }

    /// <summary>Puts the Waymasters into the cities and the people of the stops onto their maps.</summary>
    public void AddPeople(Dictionary<int, NpcDefinition> npcs, bool unfinished)
    {
        int id = FirstPerson;
        var seen = new Dictionary<(string Stop, string Person), int>();
        foreach (OverlandTrip trip in Trips)
        {
            if (!trip.Open) Log.Info("Overland", $"{trip.Key} stays closed: {trip.Problems.Count} thing(s) missing, first: {trip.Problems[0]}");
            if (!trip.Open && !unfinished) continue;
            OverlandGuide way = trip.Waymaster;
            if (!npcs.Values.Any(n => Waymasters.ContainsKey(n.Id) && n.Scene == way.Scene))
            {
                npcs[id] = new NpcDefinition { Id = id, Scene = way.Scene, Model = way.Model, Name = way.Name, PersonalName = way.Name, Title = "Waymaster", X = way.X, Y = way.Y, Z = way.Z, Facing = way.Facing, Greeting = way.Greeting };
                Waymasters[id++] = trip;
            }
            foreach (OverlandStop stop in trip.Stops)
            {
                if (Rooms.Get(stop.Map) is not { } room) continue;
                void Add(string person, string name, string title, int model, RoomPlace place, string when, bool sits = false, int load = 0)
                {
                    npcs[id] = new NpcDefinition
                    {
                        Id = id, Scene = stop.Map, Room = stop.Map, Model = model, Name = name, PersonalName = title.Length > 0 ? name : "", Title = title, X = place.X, Y = place.Y, Z = place.Z,
                        Facing = (int)(((place.Facing % 360) + 360) % 360 * 10), When = RoomWhen.Parse(when), Greeting = "", Sits = sits, PackLoad = load,
                    };
                    People[id++] = (person == "pack" ? trip.Key : "", stop.Key, person);
                }
                if (room.Place("packmaster") is { } cart) Add("pack", trip.Packmaster.Name, "Packmaster", trip.Packmaster.Model, cart, "");
                foreach (OverlandPerson person in stop.People)
                    if (room.Place(person.Place.Length > 0 ? person.Place : person.Id) is { } place && seen.TryAdd((stop.Key, person.Id), id))
                        Add(person.Id, person.Name, person.Title, person.Model, place, person.When, person.Pose == "sit", person.PackLoad);
            }
        }
    }
}
