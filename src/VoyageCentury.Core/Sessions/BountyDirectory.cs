using System.Runtime.CompilerServices;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The private target of one bounty, carried by its monster or ship definition (the battle copy of a ship shares it). Only the
/// holder and the people of his party see and touch it; a bot of his party joins once he is fighting it himself; everybody else
/// (players, bots, their pets and ships) is never told it exists.
/// </summary>
public sealed class BountyTarget
{
    public required ClientSession Holder { get; init; }
    public required int BountyId { get; init; }
    /// <summary>The ordinary monster it is drawn from: the target bears its own name but that kind's weapon.</summary>
    public string Kin { get; init; } = "";
    /// <summary>The holder has struck the target or been struck by it.</summary>
    public bool Engaged { get; set; }

    public bool Sees(ClientSession session)
        => session == Holder || (Holder.Team != null && session.Team == Holder.Team && (!session.IsBot || Engaged));
}

/// <summary>
/// The bounty boards (docs/design/bounty-boards.md): writes the sheets of a character's board, measures its strength, and keeps the
/// private targets. A target stands in the world only while its holder is in its scene; <see cref="Tick"/> raises and
/// removes them, so every way into and out of a scene (travel, logout, death, abandoning, the claim) is covered by one rule.
/// </summary>
public sealed partial class BountyDirectory
{
    private static readonly ConditionalWeakTable<ServerContext, BountyDirectory> All = new();

    public const int FirstTargetId = 870_000, LastTargetId = 879_999;
    public const string Tag = "bounty:";
    /// <summary>Seconds before a pirate who was escaped from lies in wait again.</summary>
    public const int SeaReturnSeconds = 45;

    private readonly ServerContext _context;
    private readonly BountyData _data;
    private readonly Lazy<WorldAtlas> _atlas;
    private readonly Lazy<Dictionary<int, GeneratedContent.SceneSummary>> _scenes;
    private readonly List<Live> _live = [];
    private int _nextTarget = FirstTargetId;

    private sealed class Live
    {
        public required BountyTarget Target { get; init; }
        public MonsterDefinition? Monster { get; init; }
        public int Copy { get; init; }
        public int ShipId { get; init; }
        public int Scene { get; init; }
        public bool Down { get; set; }
        public HashSet<ClientSession> Shown { get; } = [];
    }

    private BountyDirectory(ServerContext context)
    {
        _context = context;
        _data = BountyData.For(context.Settings);
        _scenes = new(() => GeneratedContent.SceneSummaries(context.Settings));
        _atlas = new(() => WorldAtlas.Load(context.Settings.Resolve(Path.Combine("data", "game")),
            OpenVCO.Formats.ClientVersion.GeneratedFolderName(OpenVCO.Formats.ClientVersion.Detect(context.Settings.ClientPath))));
    }

    public static BountyDirectory Of(ServerContext context) => All.GetValue(context, key => new BountyDirectory(key));

    public BountyRules Rules => _data.Rules;

    private int _warmed;

    /// <summary>Reads the atlas, the sea charts and the wild scenes' walk grids in the background when the first player comes in, so that the first
    /// board opened does not hold up the world (all are caches of files, safe off the world lock).</summary>
    public void Warm()
    {
        if (Interlocked.Exchange(ref _warmed, 1) != 0) return;
        int[] maps = GameplayData.For(_context.Settings).Ports.Select(p => p.Map).Where(m => m != 0).Distinct().ToArray();
        int[] wild = _context.Data.Monsters.Values.Select(m => m.Scene).Distinct().ToArray();
        Task.Run(() =>
        {
            try
            {
                _ = _atlas.Value;
                foreach (int map in maps) OceanGrid(map);
                foreach (int scene in wild)
                    if (SoloInstanceScenes.Contains(scene) || _scenes.Value.TryGetValue(scene, out var s) && s.Kind is "suburb" or "island") MonsterGround.Of(_context.Settings, scene);
            }
            catch (Exception e) { Log.Warn("Bounty", $"reading ahead failed: {e.Message}"); }
        });
    }

    private SeaWorld Sea => SeaWorld.Of(_context);

    private static long Now => GameClock.TickCount64;

    public static string Today() { DateTime now = GameClock.Now; return $"{now.Year}-{now.Month:00}-{now.Day:00}"; }

    public static int SecondsToReset() { DateTime now = GameClock.Now; return (int)Math.Ceiling((now.Date.AddDays(1) - now).TotalSeconds); }

    public string StoryPlace(int scene) => _data.StoryPlaces.GetValueOrDefault(PlaceName(scene), PlaceName(scene));

    public string PlaceName(int scene) => _scenes.Value.TryGetValue(scene, out var s) ? s.Name : "";

    // ---------------------------------------------------------------- the sheets of a board

    /// <summary>
    /// A character's sheets at a city's board, written when first read that day. Sheets he has taken stay whatever the day; the
    /// others are re-rolled. Boards of other days without a taken sheet are forgotten.
    /// </summary>
    public List<Bounty> Sheets(ClientSession session, int cityScene)
    {
        BountyLog log = LogOf(session);
        string today = Today();
        int city = cityScene / 1000;
        foreach ((int key, BountyBoardSheets old) in log.Boards.ToList())
            if (key != city && old.Day != today)
            {
                old.Sheets.RemoveAll(b => b.State == Bounty.Open);
                if (old.Sheets.Count == 0) log.Boards.Remove(key);
            }
        if (!log.Boards.TryGetValue(city, out BountyBoardSheets? board)) log.Boards[city] = board = new BountyBoardSheets();
        if (board.Day != today)
        {
            board.Sheets.RemoveAll(b => b.State == Bounty.Open);
            board.Day = today;
        }
        Measure(session);
        foreach (string slot in Slots) Fill(session, log, board, cityScene, slot);
        return board.Sheets;
    }

    public static readonly string[] CombatSlots = ["land-0", "land-1", "land-2", "sea-0", "sea-1", "sea-2"];

    /// <summary>The crafts of the Compose window: the four trades, smelting (Mining) and sawing (Timber-felling). Fishing and
    /// planting only gather.</summary>
    public static readonly string[] Crafts = ["SKILL_SEWING", "SKILL_FOUNDRY", "SKILL_ALCHEMY", "SKILL_SHIPBUILDING", "SKILL_MINING", "SKILL_LUMBER"];

    private static readonly string[] Slots = [.. CombatSlots, .. Crafts.Select(c => "craft-" + c)];

    /// <summary>Tests and fits only: draws the sheets from this seed (with the log's serial), so a measurement can be repeated.</summary>
    public int? SheetSeed { get; set; }

    public void Fill(ClientSession session, BountyLog log, BountyBoardSheets board, int cityScene, string slot)
    {
        if (board.Sheets.Any(b => b.Slot == slot)) return;
        int id = ++log.Serial;
        var random = SheetSeed is int seed ? new Random(seed * 7919 + id) : new Random(HashCode.Combine(id, session.Name.Length, Random.Shared.Next()));
        int difficulty = slot[^1] - '0';
        Bounty? sheet = slot.StartsWith("land-") ? (LandOpen(session) ? LandBounty(session, board, cityScene, difficulty, random) : null)
            : slot.StartsWith("sea-") ? SeaBounty(session, board, cityScene, difficulty, random)
            : Order(session, slot["craft-".Length..], random);
        if (sheet == null) return;
        sheet.Id = id;
        sheet.Slot = slot;
        sheet.City = cityScene / 1000;
        board.Sheets.Add(sheet);
    }

    public static BountyLog LogOf(ClientSession session) => session.Character.Bounties ??= new BountyLog();

    // ---------------------------------------------------------------- strength

    /// <summary>Measures the character and keeps the best of every value: selling or taking off gear, or sailing a smaller ship, never
    /// brings an easier target.</summary>
    public void Measure(ClientSession session)
    {
        BountyLog log = LogOf(session);
        // after a reset or a demotion the rating is measured anew, from the next day on (BountyLog.RemeasureOn): a reset
        // repeated the same day gives no easy sheets before relearning
        if (log.RemeasureOn.Length > 0 && string.CompareOrdinal(Today(), log.RemeasureOn) >= 0)
        {
            (log.LandPower, log.SeaHull, log.SeaSailors, log.SeaCannons, log.SeaBattle, log.CannonFight, log.SeaCannon, log.SeaCannonAttack) = (0, 0, 0, 0, 0, 0, "", 0);
            log.RemeasureOn = "";
        }
        (double strength, string weapon) = session.LandRating(Rules.GearSharePercent, Rules.StanceSharePercent);
        log.LandPower = Math.Max(log.LandPower, strength);
        log.LandWeapon = log.LandPower > strength ? log.LandWeapon : weapon;
        session.MeasureFleet(log);
    }

    /// <summary>A skill or profession reset or a demotion: the ratings are measured anew from the next day.</summary>
    public void RatingReset(ClientSession session)
    {
        if (session.Character.Bounties is not { } log) return;
        DateTime tomorrow = GameClock.Now.Date.AddDays(1);
        log.RemeasureOn = $"{tomorrow.Year}-{tomorrow.Month:00}-{tomorrow.Day:00}";
    }

    /// <summary>Whether the board offers land sheets: a captain whose rated weapon is one that new captains cannot win easy
    /// sheets with yet (BountyRules.LandOpensAtLevel: axe and gun before level 15) gets sea and craft sheets only.</summary>
    public bool LandOpen(ClientSession session)
    {
        BountyLog log = LogOf(session);
        return !(Rules.LandOpensAtLevel.TryGetValue(log.LandWeapon, out int level) && session.SkillLevel(log.LandWeapon) < level);
    }

    // ---------------------------------------------------------------- travel

    public const float RunSpeed = 6f, OffshoreSpeed = 12f, OceanSpeed = 9f;
    private const double SceneChangeSeconds = 6;

    /// <summary>Seconds of the way between two spots over the scene links, at a brisk pace in straight lines (a lower bound: detours,
    /// dialogues and loading only make it longer); infinity when there is no way.</summary>
    public double Travel(int from, float x, float z, int to, float tx, float tz)
    {
        List<RouteStep>? route = _atlas.Value.Route(from, to);
        if (route == null) return double.PositiveInfinity;
        double seconds = 0;
        foreach (RouteStep step in route)
        {
            float speed = _atlas.Value.KindOf(step.Scene) switch { SceneKind.Ocean => OceanSpeed, SceneKind.Offshore => OffshoreSpeed, _ => RunSpeed };
            (float gx, float gz) = step.Link == null ? (tx, tz) : (step.Link.X, step.Link.Z);
            seconds += Distance(x, z, gx, gz) / speed;
            if (step.Link == null) break;
            seconds += SceneChangeSeconds;
            (x, z) = step.Link.TargetX != 0 || step.Link.TargetZ != 0 ? (step.Link.TargetX, step.Link.TargetZ)
                : _atlas.Value.Scenes.TryGetValue(step.Link.TargetScene, out AtlasScene? scene) ? (scene.SpawnX, scene.SpawnZ) : (gx, gz);
        }
        return seconds;
    }

    private static float Distance(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    private (float X, float Z) BoardAt(int cityScene)
        => _context.Data.Npcs.TryGetValue(BountyBoards.IdOf(cityScene, BountyBoards.Combat), out NpcDefinition? board) ? (board.X, board.Z) : (0, 0);

    /// <summary>The city's place name ("Athens") as the ports and cultures have it.</summary>
    private string PlaceOf(int scene) => _scenes.Value.TryGetValue(scene / 1000 * 1000 + 1, out var s) && s.Place.Length > 0 ? s.Place
        : _scenes.Value.TryGetValue(scene, out s) ? s.Place : "";

    // ---------------------------------------------------------------- land

    /// <summary>First floors a lone captain enters without an entry article (docs/instances): the only indoor hunting grounds used.</summary>
    public static readonly int[] SoloInstanceScenes = [1508018, 1505005, 1503018, 1048020];

    public sealed record Ground(int Scene, int MinLevel, int MaxLevel, List<MonsterDefinition> Spawns);

    private List<Ground>? _grounds;
    private readonly Dictionary<(int City, int Scene), double> _ways = [];

    /// <summary>Wild scenes a land target may stand in: suburbs, islands and the solo first floors that have ordinary monsters. No
    /// town or dock, no colony, no floor behind an entry article or a fee.</summary>
    public List<Ground> Grounds => _grounds ??= _context.Data.Monsters.Values
        .Where(m => m.Boss.Length == 0 && m.SummonedBy.Length == 0 && !m.Guard && m.KillExp > 0 && !m.Flees && m.Bounty == null
            && _data.NatureOf(m.Name) != null)
        .GroupBy(m => m.Scene).Where(g => Wild(g.Key)).OrderBy(g => g.Key)
        .Select(g => new Ground(g.Key, g.Min(m => m.Level), g.Max(m => m.Level), g.OrderBy(m => m.Id).ToList())).ToList();

    private bool Wild(int scene)
    {
        if (SoloInstanceScenes.Contains(scene)) return true;
        if (scene / 100_000 is 16 or 17 || !_scenes.Value.TryGetValue(scene, out var s) || s.Kind is not ("suburb" or "island")) return false;
        return !SettledGround.IsTown(_context.Settings, scene, _context.Data.Npcs.Values, MonsterZones.Of(_context.Data, scene));
    }

    private double WayTo(int cityScene, Ground ground)
    {
        if (_ways.TryGetValue((cityScene, ground.Scene), out double seconds)) return seconds;
        (float x, float z) = BoardAt(cityScene);
        MonsterDefinition middle = ground.Spawns[ground.Spawns.Count / 2];
        return _ways[(cityScene, ground.Scene)] = Travel(cityScene, x, z, ground.Scene, middle.X, middle.Z);
    }

    /// <summary>A kind of monster on a ground: at home there, or a wanderer hiding there. <paramref name="Homes"/> are the spawns he may stand near,
    /// all of them no danger to a captain of the level.</summary>
    public sealed record Haunt(Ground Ground, double Seconds, MonsterDefinition Kin, List<MonsterDefinition> Homes);

    /// <summary>How much stronger or weaker than the target the locals and its own kind may be.</summary>
    private const int LevelAbove = 6, SmallGameBelow = 15, WanderersFrom = 8;
    /// <summary>Days in which a board does not name the same kind at the same place again.</summary>
    public const int WeekDays = 7;
    private const int EnoughHaunts = 24, EnoughGrounds = 4;

    private Dictionary<string, MonsterDefinition>? _kin;

    /// <summary>
    /// Everything that may be hunted at a level, the nearest grounds first. The target gets the strength of its own level, so
    /// a ground may be tamer than it, but never wilder than 6 levels above. Small game stays within 15 levels of its kind; bandits,
    /// beasts of prey, the dead and the like may outgrow theirs. Wanderers (bounties.json "Wanderers") hide where their kind has no home.
    /// </summary>
    public List<Haunt> HauntsFor(int cityScene, int level)
    {
        _kin ??= Grounds.SelectMany(g => g.Spawns).GroupBy(m => m.Name).ToDictionary(k => k.Key, k => k.OrderBy(m => m.Id).First());
        var haunts = new List<Haunt>();
        foreach ((Ground ground, double seconds) in Grounds.Select(g => (g, WayTo(cityScene, g))).Where(g => double.IsFinite(g.Item2)).OrderBy(g => g.Item2))
        {
            List<MonsterDefinition> safe = ground.Spawns.Where(m => m.Level <= level + LevelAbove).ToList();
            if (safe.Count == 0) continue;
            foreach (IGrouping<string, MonsterDefinition> kind in safe.GroupBy(m => m.Name))
                if (!_data.NatureOf(kind.Key)!.Small || level - kind.Max(m => m.Level) <= SmallGameBelow) haunts.Add(new Haunt(ground, seconds, kind.First(), kind.ToList()));
            if (level < WanderersFrom) continue;
            foreach (string name in _data.Wanderers.Where(w => w.Scenes.Contains(ground.Scene)).SelectMany(w => w.Kinds).Distinct())
                if (ground.Spawns.All(m => m.Name != name) && _kin.TryGetValue(name, out MonsterDefinition? kin)
                    && (_data.NatureOf(name)!.Outlaw || kin.Level <= level + LevelAbove))
                    haunts.Add(new Haunt(ground, seconds, kin, safe));
        }
        return haunts;
    }

    private Dictionary<int, HashSet<int>>? _neighbours;

    /// <summary>The boards a captain passes on one round: each city's two nearest, and the cities whose nearest it is.</summary>
    public HashSet<int> NeighboursOf(int city)
    {
        if (_neighbours == null)
        {
            int[] cities = _context.Data.Npcs.Values.Where(n => n.Board == BountyBoards.Combat).Select(n => n.Scene).Distinct().Order().ToArray();
            _neighbours = cities.ToDictionary(c => c / 1000, _ => new HashSet<int>());
            foreach (int from in cities)
            {
                (float x, float z) = BoardAt(from);
                foreach (int to in cities.Where(c => c != from).OrderBy(c => { (float tx, float tz) = BoardAt(c); return Travel(from, x, z, c, tx, tz); }).ThenBy(c => c).Take(2))
                {
                    _neighbours[from / 1000].Add(to / 1000);
                    _neighbours[to / 1000].Add(from / 1000);
                }
            }
        }
        return _neighbours.GetValueOrDefault(city) ?? [];
    }

    /// <summary>
    /// Draws a target: three kinds on a board, none that a neighbouring board shows the same day, and no kind at the same place twice in
    /// a week on one board. Where the wild has too little for all of that, the neighbours' rule gives way first. The nearest grounds that
    /// offer enough are used, the nearer the likelier.
    /// </summary>
    private Bounty? LandBounty(ClientSession session, BountyBoardSheets board, int cityScene, int difficulty, Random random)
    {
        BountyLog log = LogOf(session);
        int speciality = random.Next(5); // first of all: the measured strength of seeded sheets must not hang on what is chosen below
        int city = cityScene / 1000, level = Math.Clamp((int)Math.Round(log.LandPower) + Rules.LandLevelOffset[difficulty], 1, 125);
        string today = Today();
        log.Posted.RemoveAll(p => !DateTime.TryParse(p.Day, System.Globalization.CultureInfo.InvariantCulture, out DateTime day) || (GameClock.Now.Date - day).Days is >= WeekDays or < 0);
        HashSet<int> neighbours = NeighboursOf(city);
        HashSet<string> here = board.Sheets.Where(b => b.Kind == "land").Select(b => b.Species).ToHashSet();
        HashSet<string> nextDoor = log.Posted.Where(p => p.Day == today && neighbours.Contains(p.City)).Select(p => p.Species).ToHashSet();
        List<BountyPosted> week = log.Posted.Where(p => p.City == city).ToList();
        HashSet<(string, int)> used = week.Select(p => (p.Species, p.Scene)).ToHashSet();
        HashSet<string> lately = week.Select(p => p.Species).ToHashSet();
        HashSet<int> places = board.Sheets.Where(b => b.Kind == "land").Select(b => b.Scene).ToHashSet();
        // people, beasts and women of magic: a board mixes them
        HashSet<string> sorts = here.Select(kind => _data.NatureOf(kind)?.Names ?? "").ToHashSet();

        List<Haunt> all = HauntsFor(cityScene, level);
        Func<Haunt, bool>[] rules =
        [
            h => !here.Contains(h.Kin.Name) && !used.Contains((h.Kin.Name, h.Ground.Scene)) && !nextDoor.Contains(h.Kin.Name),
            h => !here.Contains(h.Kin.Name) && !used.Contains((h.Kin.Name, h.Ground.Scene)),
            h => !here.Contains(h.Kin.Name),
            _ => true,
        ];
        foreach (Func<Haunt, bool> rule in rules)
        {
            var near = new List<Haunt>();
            foreach (IGrouping<int, Haunt> ground in all.Where(rule).GroupBy(h => h.Ground.Scene))
            {
                near.AddRange(ground);
                if (near.Count >= EnoughHaunts && near.Select(h => h.Ground.Scene).Distinct().Count() >= EnoughGrounds) break;
            }
            while (near.Count > 0)
            {
                double first = near.Min(h => h.Seconds);
                List<double> weights = near.Select(h => _data.NatureOf(h.Kin.Name)!.Weight * (lately.Contains(h.Kin.Name) ? 1 : 3) * (places.Contains(h.Ground.Scene) ? 1 : 3) * (sorts.Contains(_data.NatureOf(h.Kin.Name)!.Names) ? 1 : 3)
                    / (1 + (h.Seconds - first) / Math.Max(120, first))).ToList();
                double draw = random.NextDouble() * weights.Sum();
                int chosen = 0;
                while (chosen < weights.Count - 1 && (draw -= weights[chosen]) >= 0) chosen++;
                Haunt haunt = near[chosen];
                for (int tries = 0; tries < 8; tries++)
                    if (LandSpot(haunt.Ground.Scene, Pick(haunt.Homes, random), random) is { } at)
                    {
                        log.Posted.Add(new BountyPosted { Day = today, City = city, Species = haunt.Kin.Name, Scene = haunt.Ground.Scene });
                        return Outlaw(session, board, cityScene, difficulty, level, haunt.Kin, haunt.Ground.Scene, at, speciality, random);
                    }
                near.RemoveAt(chosen);
            }
        }
        return null;
    }

    private readonly Dictionary<int, List<(float X, float Z)>> _entries = [];
    private static readonly Dictionary<int, float> NoHeights = [];

    /// <summary>A spot near a home of the ground's monsters: on the walk ground players reach, room for its body, away from the ways in and
    /// from every NPC (the rules of SpawnPlacementTests).</summary>
    private (float X, float Y, float Z)? LandSpot(int scene, MonsterDefinition home, Random random)
    {
        double angle = random.NextDouble() * Math.PI * 2;
        float reach = 4 + (float)random.NextDouble() * 14;
        float x = home.X + reach * (float)Math.Sin(angle), z = home.Z + reach * (float)Math.Cos(angle);
        if (!_entries.TryGetValue(scene, out var entries)) _entries[scene] = entries = MonsterGround.Entries(_context.Settings, scene);
        List<NpcDefinition> people = _context.Data.Npcs.Values.Where(n => n.Scene == scene && n.Hidden.Length == 0).ToList();
        float entry = SoloInstanceScenes.Contains(scene) ? Rules.EntryDistance / 2 : Rules.EntryDistance;
        bool Clear(float px, float pz) => entries.All(e => Distance(e.X, e.Z, px, pz) >= entry) && people.All(n => Distance(n.X, n.Z, px, pz) >= Rules.NpcDistance);
        SpawnGround? ground = MonsterGround.Of(_context.Settings, scene);
        if (ground == null) return Clear(home.X, home.Z) ? (home.X, home.Y, home.Z) : null;
        return ground.Nearest(x, z, 2f, (px, pz) => Clear(px, pz) && ground.HasRoom(px, pz, 1f), 12f) is { } spot && ground.Reachable(spot.X, spot.Z) ? (spot.X, spot.Y, spot.Z) : null;
    }

    private static T Pick<T>(IReadOnlyList<T> list, Random random) => list[random.Next(list.Count)];

    /// <summary>One of the list that no sheet of the board bears yet (a name, a reason), when there is one.</summary>
    private static string PickNew(IReadOnlyList<string> list, BountyBoardSheets board, Func<string, Bounty, bool> bears, Random random)
    {
        List<string> free = list.Where(entry => !board.Sheets.Any(b => bears(entry, b))).ToList();
        return Pick(free.Count > 0 ? free : list, random);
    }

    private static string NameFrom(IReadOnlyList<string> names, string[] epithets, BountyBoardSheets board, Random random)
        => string.Format(Pick(epithets, random), PickNew(names, board, (name, b) => b.Name.Contains(name, StringComparison.Ordinal), random));

    private static string StoryFrom(string[] reasons, string name, string place, BountyBoardSheets board, Random random)
        => string.Format(PickNew(reasons, board, (reason, b) => b.Story == string.Format(reason, b.Name, place), random), name, place);

    private Bounty Outlaw(ClientSession session, BountyBoardSheets board, int cityScene, int difficulty, int level, MonsterDefinition kin, int scene, (float X, float Y, float Z) at, int speciality, Random random)
    {
        BountyTexts.Nature nature = _data.NatureOf(kin.Name)!;
        BountyCulture culture = _data.CultureOf(PlaceOf(scene) is { Length: > 0 } near ? near : PlaceOf(cityScene));
        string name = NameFrom(culture.Named(nature.Names), nature.Epithets, board, random);
        string story = StoryFrom(nature.Reasons, name, StoryPlace(scene), board, random);
        WildStats wild = WildAt(level);
        int hp = Rules.LandHp(level - Rules.LandLevelOffset[difficulty], difficulty), attack = Rules.LandAttack(level - Rules.LandLevelOffset[difficulty], difficulty), defence = Rules.LandDefencePercent[difficulty], dodge = 100;
        string trait = "";
        switch (speciality)
        {
            case 0: (hp, attack, trait) = (hp * 120 / 100, attack * 90 / 100, BountyTexts.Sturdy); break;
            case 1: (hp, attack, trait) = (hp * 85 / 100, attack * 112 / 100, BountyTexts.Savage); break;
            case 2: (hp, dodge, trait) = (hp * 90 / 100, 115, BountyTexts.Nimble); break;
            case 3: (hp, defence, trait) = (hp * 90 / 100, defence * 125 / 100, BountyTexts.Armoured); break;
        }
        (float bx, float bz) = BoardAt(cityScene);
        double way = Travel(cityScene, bx, bz, scene, at.X, at.Z);
        double fight = Rules.HuntKillSeconds * hp / 100.0;
        (double xpHour, double silverHour) = LandRate(level);
        double hours = (way * Rules.TravelSharePercent / 100 + fight + Rules.SettleSeconds) / 3600;
        double share = Rules.RewardPercent[difficulty] / 100.0;
        // the target pays its own kill as one ordinary monster does (twice its kill experience); the reward is the rest
        return new Bounty
        {
            Kind = "land", Difficulty = difficulty, Name = name, Species = kin.Name, Trait = trait, Story = story, Model = kin.Model, Level = level,
            Scene = scene, X = at.X, Y = at.Y, Z = at.Z, TravelSeconds = (int)way,
            Hp = Math.Max(1, (int)(wild.Hp * hp / 100)), Attack = Math.Max(1, (int)Math.Round(wild.Attack * attack / 100)), Defence = (int)(wild.Defence * defence / 100),
            Hit = (int)wild.Hit, Dodge = (int)(wild.Dodge * dodge / 100), KillExp = Math.Max(1, (int)wild.KillExp),
            Skill = session.BestFightingSkill, Experience = Round(Math.Max(xpHour * hours * share * 0.1, xpHour * hours * share - 2.0 * wild.KillExp)),
            Silver = (int)Round(Math.Max(5, silverHour * hours * share)),
        };
    }

    public readonly record struct WildStats(double Hp, double Attack, double Defence, double Hit, double Dodge, double KillExp, double Gold);

    private List<(int Level, WildStats Stats)>? _wild;

    /// <summary>The ordinary wild monster of a level: the medians of each level that has five or more (tamable animals and lone
    /// brutes left out), straight lines between them. The wild ends at level 92; above, the curve goes on (hit points with the
    /// square of the level, the rest with its power 1.5) instead of turning to the monsters made for parties in the instances.</summary>
    public WildStats WildAt(double level)
    {
        _wild ??= Grounds.SelectMany(g => g.Spawns).Where(m => !m.Further && !m.Name.StartsWith("Tamable", StringComparison.Ordinal)).GroupBy(m => m.Level).Where(g => g.Count() >= 5)
            .OrderBy(g => g.Key).Select(g =>
            {
                double Median(Func<MonsterDefinition, double> pick) => g.Select(pick).Order().ElementAt(g.Count() / 2);
                return (g.Key, new WildStats(Median(m => m.Hp), Median(m => m.Attack), Median(m => m.Defence), Median(m => m.Hit), Median(m => m.Dodge),
                    Median(m => m.KillExp), Median(m => (m.Gold + Math.Max(m.Gold, m.GoldMax)) / 2.0)));
            }).ToList();
        if (_wild.Count == 0) return new WildStats(6 * level + 10, level + 2, level / 4, 100 + level, level, 70 * level, 10 * level);
        (int top, WildStats last) = _wild[^1];
        if (level >= top)
        {
            double more = Math.Pow(level / top, 1.5);
            return new WildStats(last.Hp * (level / top) * (level / top), last.Attack * more, last.Defence * more, last.Hit * level / top, last.Dodge * level / top, last.KillExp * more, last.Gold * more);
        }
        int next = _wild.FindIndex(w => w.Level > level);
        if (next == 0) return _wild[0].Stats;
        (int below, WildStats a) = _wild[next - 1];
        (int above, WildStats b) = _wild[next];
        double t = (level - below) / (above - below);
        double Mix(double p, double q) => p + (q - p) * t;
        return new WildStats(Mix(a.Hp, b.Hp), Mix(a.Attack, b.Attack), Mix(a.Defence, b.Defence), Mix(a.Hit, b.Hit), Mix(a.Dodge, b.Dodge), Mix(a.KillExp, b.KillExp), Mix(a.Gold, b.Gold));
    }

    /// <summary>Experience and silver an hour of ordinary hunting at a level pays: the ordinary monster of the level killed one after
    /// the other (ActivitySimulator.KillsPerHour).</summary>
    public (double Experience, double Silver) LandRate(int level)
    {
        WildStats wild = WildAt(level);
        double kills = ActivitySimulator.KillsPerHour(Rules.HuntKillSeconds);
        return (kills * 2 * wild.KillExp, kills * wild.Gold);
    }

    /// <summary>Two leading figures: a poster names a round sum.</summary>
    public static long Round(double value)
    {
        if (value < 10) return Math.Max(0, (long)value);
        double unit = Math.Pow(10, Math.Floor(Math.Log10(value)) - 1);
        return (long)(Math.Floor(value / unit) * unit);
    }

    // ---------------------------------------------------------------- sea

    public SeaDuelCaptain CaptainOf(BountyLog log) => new()
    {
        Hull = Math.Max(1, log.SeaHull), Sailors = Math.Max(1, log.SeaSailors), CannonsPerSide = Math.Max(1, log.SeaCannons),
        SeaBattleLevel = Math.Max(1, log.SeaBattle), CannonFightLevel = log.CannonFight,
        Cannon = Sea.Data.FindCannon(log.SeaCannon) ?? Sea.Data.DefaultCannon, Ammunition = Sea.Data.DefaultAmmunition,
    };

    public ShipGrade GradeOf(int difficulty, double scale = 1) => new()
    {
        HullPercent = (int)(Rules.SeaHullPercent[difficulty] * scale), CannonsPercent = (int)(Rules.SeaCannonsPercent[difficulty] * scale),
        SailorsPercent = (int)(Rules.SeaSailorsPercent[difficulty] * scale),
    };

    /// <summary>The strongest rank of a ship kind the captain still beats as often as the difficulty asks (SeaBattleSim), and how much
    /// the ship is weakened when even the lowest rank is too strong for a starter ship.</summary>
    public (int Rank, double Scale) RankFor(SeaDuelCaptain captain, int difficulty, string kind, int seed)
    {
        int Wins(int rank, double scale) => SeaBattleSim.Wins(Sea.Data, Sea.Combat, captain, () => Ship(rank, kind, GradeOf(difficulty, scale)), seed, Rules.SeaDuels);
        int needed = (int)Math.Ceiling(Rules.SeaDuels * Rules.SeaWinPercent[difficulty] / 100.0);
        int best = 0;
        for (int rank = 1; rank <= Sea.Combat.Ranks.Max(r => r.Rank) && rank <= best + 2; rank++)
            if (Wins(rank, 1) >= needed) best = rank;
        if (best > 0)
        {
            // the ranks are far apart: arm the ship up to the odds asked for (an easy one stays an ordinary ship of its rank)
            double more = 1;
            while (difficulty > 0 && more < 1.75 && Wins(best, more + 0.15) >= needed) more += 0.15;
            return (best, more);
        }
        double scale = 0.9;
        while (scale > 0.4 && Wins(1, scale) < needed) scale -= 0.1;
        return (1, scale);
    }

    private SeaNpcDefinition Ship(int rank, string kind, ShipGrade grade)
    {
        SeaNpcDefinition ship = SeaContent.Pirate(Sea.Combat, 0, 0, "", rank, kind, 0, 0, "", grade);
        ship.FleePercent = 0;
        return ship;
    }

    /// <summary>Sea Battle experience and silver an hour of ordinary pirate hunting pays the captain: the plain ship of the rank he
    /// beats easily, a fight and the search for the next one at a time.</summary>
    public (double Experience, double Silver) SeaRate(SeaDuelCaptain captain, int seed)
    {
        (int rank, _) = RankFor(captain, 0, "Raiding", seed);
        var random = new Random(seed);
        double experience = 0, seconds = 0, silver = 0;
        const int fights = 12;
        for (int i = 0; i < fights; i++)
        {
            SeaNpcDefinition ship = Ship(rank, "Raiding", new ShipGrade());
            SeaDuelResult duel = SeaBattleSim.Duel(Sea.Data, Sea.Combat, captain, ship, random, experiencePerDamage: _context.Data.Rules.Skills.SeaBattleExperiencePerDamage);
            seconds += duel.Seconds + Rules.SeaSearchSeconds;
            if (duel.Outcome != SeaDuelOutcome.Sank) continue;
            experience += duel.Experience;
            silver += ship.Gold;
        }
        return (experience * 3600 / seconds, silver * 3600 / seconds);
    }

    private Bounty? SeaBounty(ClientSession session, BountyBoardSheets board, int cityScene, int difficulty, Random random)
    {
        SeaDuelCaptain captain = CaptainOf(LogOf(session));
        string kind = Pick(Sea.Combat.Kinds, random).Name;
        (int rank, double scale) = RankFor(captain, difficulty, kind, random.Next());
        (float bx, float bz) = BoardAt(cityScene);
        List<MarketPort> ports = GameplayData.For(_context.Settings).Ports;
        // the nearest port whose pirates are of that rank; a region a rank or two off when none is
        var waters = Sea.Combat.Regions.SelectMany(region => ports.Where(p => region.Ports.Contains(p.Place, StringComparer.OrdinalIgnoreCase))
                .Select(port => (Region: region, Port: port, Gap: Math.Max(0, Math.Max(region.MinRank - rank, rank - region.MaxRank)),
                    Seconds: Travel(cityScene, bx, bz, port.Map, port.X, port.Z))))
            .Where(w => w.Port.Map != 0 && double.IsFinite(w.Seconds)).OrderBy(w => w.Gap).ThenBy(w => w.Seconds).ToList();
        if (waters.Count == 0) return null;
        waters = waters.Where(w => w.Gap == waters[0].Gap && w.Seconds <= waters[0].Seconds * 1.5 + 40).Take(3).ToList();
        while (waters.Count > 0)
        {
            var water = waters[random.Next(waters.Count)];
            waters.Remove(water);
            if (SeaSpot(water.Port, ports, random) is not { } at) continue;
            BountyCulture culture = _data.CultureOf(water.Port.Place);
            bool woman = random.Next(4) == 0 && culture.Women.Count > 0;
            string name = NameFrom(woman ? culture.Women : culture.Men, woman ? BountyTexts.Women : BountyTexts.Outlaws, board, random);
            var sheet = new Bounty
            {
                Kind = "sea", Difficulty = difficulty, Name = name, Story = StoryFrom(BountyTexts.PirateReasons, name, water.Port.Place, board, random),
                SailCloth = PickLook(Rules.SailCloths, board, b => b.SailCloth, random), Flag = PickLook(Rules.Flags, board, b => b.Flag, random),
                Rank = rank, ShipKind = kind, Prefix = water.Region.ShipPrefix, Scene = water.Port.Map, X = at.X, Z = at.Z, Skill = "SKILL_SEABATTLE",
                HullPercent = GradeOf(difficulty, scale).HullPercent, CannonsPercent = GradeOf(difficulty, scale).CannonsPercent,
                SailorsPercent = GradeOf(difficulty, scale).SailorsPercent,
            };
            // half of the captains have a speciality; it shifts strength, it does not add any
            switch (random.Next(8))
            {
                case 0: (sheet.HullPercent, sheet.CannonsPercent, sheet.Trait) = (sheet.HullPercent * 115 / 100, sheet.CannonsPercent * 90 / 100, BountyTexts.StoutHull); break;
                case 1: (sheet.HullPercent, sheet.CannonsPercent, sheet.Trait) = (sheet.HullPercent * 88 / 100, sheet.CannonsPercent * 112 / 100, BountyTexts.HeavyGuns); break;
                case 2: (sheet.HullPercent, sheet.HitBonus, sheet.Trait) = (sheet.HullPercent * 90 / 100, 5, BountyTexts.GunCrew); break;
                case 3: (sheet.HullPercent, sheet.SailorsPercent, sheet.Trait) = (sheet.HullPercent * 90 / 100, sheet.SailorsPercent * 125 / 100, BountyTexts.LargeCrew); break;
            }
            SeaNpcDefinition ship = ShipOf(sheet);
            sheet.Species = SeaContent.Pirate(Sea.Combat, 0, 0, sheet.Prefix, rank, kind, 0, 0).Name;
            sheet.Model = ship.Model;
            sheet.Level = ship.Level;
            double way = Travel(cityScene, bx, bz, sheet.Scene, sheet.X, sheet.Z);
            sheet.TravelSeconds = (int)way;
            (double xpHour, double silverHour) = SeaRate(captain, random.Next());
            SeaDuelResult duel = SeaBattleSim.Duel(Sea.Data, Sea.Combat, captain, ship, random, experiencePerDamage: _context.Data.Rules.Skills.SeaBattleExperiencePerDamage);
            double hours = (way * Rules.TravelSharePercent / 100 + duel.Seconds + Rules.SettleSeconds + Rules.SeaSearchSeconds / 3.0) / 3600;
            double pay = xpHour * hours * Rules.SeaRewardPercent[difficulty] / 100, own = duel.Won ? duel.Experience : pay / 2;
            sheet.Experience = Round(Math.Max(pay * 0.1, pay - own));
            sheet.Silver = (int)Round(Math.Max(20, silverHour * hours * Rules.SeaRewardPercent[difficulty] / 100));
            return sheet;
        }
        return null;
    }

    /// <summary>A sail cloth or flag of 0.70 that no other captain on the board flies.</summary>
    private static int PickLook(int[] looks, BountyBoardSheets board, Func<Bounty, int> of, Random random)
    {
        int[] free = looks.Where(look => board.Sheets.All(b => of(b) != look)).ToArray();
        return Pick(free.Length > 0 ? free : looks, random);
    }

    public SeaNpcDefinition ShipOf(Bounty sheet)
    {
        SeaNpcDefinition ship = SeaContent.Pirate(Sea.Combat, 0, sheet.Scene, sheet.Prefix, sheet.Rank, sheet.ShipKind, sheet.X, sheet.Z, sheet.Name, new ShipGrade
        {
            HullPercent = sheet.HullPercent, CannonsPercent = sheet.CannonsPercent, SailorsPercent = sheet.SailorsPercent, HitBonus = sheet.HitBonus,
        });
        ship.FleePercent = 0;
        // the hull of his waters, the same one every time; the sails and the flag are his own
        Sea.Dress(ship, SeaShipLooks.Pirate, sheet.Prefix, sheet.Scene, sheet.X, sheet.Z, SeaShipLooks.Seed(sheet.Name));
        if (sheet.SailCloth != 0) ship.SailCloth = sheet.SailCloth;
        ship.Flag = sheet.Flag;
        // half an ordinary ship's experience in the fight and no prize money: the poster pays the rest. Experience comes from the
        // hull shot away, so the hull he was given on top is left out: it makes him harder, not richer
        ship.HitExperiencePercent = ship.HitExperiencePercent * 50 / Math.Max(100, sheet.HullPercent);
        ship.Gold = 0;
        return ship;
    }

    private NavGrid? OceanGrid(int map) => _context.Settings.World.Collision ? SceneNavigation.ForMovement(_context.Settings.ResourcePath, map, atSea: true) : null;

    /// <summary>Open water off a port: on the map's main water with sea all round, clear of every port mark.</summary>
    private (float X, float Z)? SeaSpot(MarketPort port, List<MarketPort> ports, Random random)
    {
        NavGrid? grid = OceanGrid(port.Map);
        for (int tries = 0; tries < 400; tries++)
        {
            double angle = random.NextDouble() * Math.PI * 2;
            // wider rings when the first find only land (a port deep in a gulf)
            float reach = Rules.PortDistance + (float)random.NextDouble() * (Rules.PortSearchRadius - Rules.PortDistance) * (1 + tries / 100);
            float x = port.X + reach * (float)Math.Sin(angle), z = port.Z + reach * (float)Math.Cos(angle);
            if (OpenWater(grid, ports, port.Map, x, z)) return (x, z);
        }
        return null;
    }

    public bool OpenWater(NavGrid? grid, List<MarketPort> ports, int map, float x, float z)
    {
        if (ports.Any(p => p.Map == map && Distance(p.X, p.Z, x, z) < Rules.PortDistance)) return false;
        if (grid is not { IsWaterLevel: true }) return true;
        if (!ClientSession.InMainWater(grid, x, z)) return false;
        for (int i = 0; i < 8; i++)
            if (!ClientSession.InMainWater(grid, x + 8 * MathF.Sin(i * MathF.PI / 4), z + 8 * MathF.Cos(i * MathF.PI / 4))) return false;
        return true;
    }

    // ---------------------------------------------------------------- crafting orders

    private RecipeBook Recipes => RecipeBook.For(_context.Settings);

    private readonly Dictionary<string, bool> _obtainable = [];

    /// <summary>Whether an article can be had by anybody without a trade: a shop sells it, a node yields it, or it is made of such.</summary>
    public bool Obtainable(string item)
    {
        if (_obtainable.TryGetValue(item, out bool known)) return known;
        _obtainable[item] = false; // a recipe that needs its own product is no way to it
        MarketPricing pricing = MarketPricing.Of(_context);
        return _obtainable[item] = pricing.ShopSells(item) || pricing.IsGatherable(item) && !Recipes.ByName.ContainsKey(item)
            || Recipes.ByName.TryGetValue(item, out RecipeDefinition? recipe) && Makeable(recipe);
    }

    public bool Makeable(RecipeDefinition recipe) => recipe.Ingredients.Count > 0 && recipe.Ingredients.All(i => Obtainable(i.Name));

    /// <summary>The recipes an order may ask of a character: of that craft, not above his level in it, known to him or with a drawing on
    /// sale, of materials he can get, and worth something. Known ones only, when there are any.</summary>
    public List<RecipeDefinition> RecipesFor(ClientSession session, string craft)
    {
        int level = session.SkillLevel(craft);
        MarketPricing pricing = MarketPricing.Of(_context);
        List<RecipeDefinition> all = level <= 0 ? [] : Recipes.All.Where(r => r.Category == craft && r.SkillLevel <= level && Makeable(r) && pricing.NpcBuyBack(r.Name) > 1
            && (session.KnowsRecipe(r) || pricing.ShopSells(r.Drawing))).ToList();
        List<RecipeDefinition> known = all.Where(session.KnowsRecipe).ToList();
        return known.Count > 0 ? known : all;
    }

    /// <summary>Null when the character has not learned the craft: the board shows a locked sheet instead.</summary>
    private Bounty? Order(ClientSession session, string craft, Random random)
    {
        int level = session.SkillLevel(craft);
        MarketPricing pricing = MarketPricing.Of(_context);
        long purse = 600 + 160L * level;
        // the hardest things he can make, the ones an order can ask several of before the single masterpieces
        List<RecipeDefinition> recipes = RecipesFor(session, craft).OrderBy(r => _context.Data.PriceOf(r.Name) * 2L > purse).ThenByDescending(r => r.SkillLevel)
            .ThenBy(r => r.Name, StringComparer.Ordinal).Take(8).ToList();
        if (recipes.Any(r => r.SkillLevel >= level - 40)) recipes.RemoveAll(r => r.SkillLevel < level - 40);
        if (recipes.Count == 0) return null;
        RecipeDefinition recipe = Pick(recipes, random);
        long price = Math.Max(1, _context.Data.PriceOf(recipe.Name));
        int amount = Math.Clamp((int)(purse * (0.7 + 0.6 * random.NextDouble()) / price), purse >= 2 * price ? 2 : 1,
            ClientSession.Unstackable(recipe.Name) ? Rules.MaxWearables : Rules.MaxOrderAmount); // clothes and arms take a slot each
        // trade goods go into the hold: no more than a starter ship carries
        amount = Math.Clamp(amount, 1, Math.Max(1, (int)(Rules.MaxOrderWeight / Math.Max(0.1f, ItemCatalog.Weight(recipe.Name)))));
        if (amount >= 10) amount -= amount % 5;
        double crafts = (double)amount / Math.Max(1, recipe.Amount);
        return new Bounty
        {
            Kind = "craft", Skill = craft, Item = recipe.Name, Amount = amount, Level = recipe.SkillLevel, Difficulty = 0,
            Story = Pick(BountyTexts.Orders[craft], random), Experience = Round(Math.Max(1, crafts * _context.Data.Rules.Skills.WorkExperienceAt(Math.Max(1, recipe.SkillLevel)) * Rules.OrderExperiencePercent / 100)),
            Silver = OrderSilver(recipe.Name, amount),
        };
    }

    /// <summary>What an order pays: the NPC shops' buying price, half the base value, and never more than nine tenths of the cheapest way
    /// to buy the articles right now (shop, market price, an open offer). No seller but a careless player ever goes below the
    /// NPC price, so buying for an order cannot turn a profit.</summary>
    public int OrderSilver(string item, int amount)
    {
        MarketPricing pricing = MarketPricing.Of(_context);
        MarketLedger ledger = MarketLedger.Of(_context);
        double cheapest = Math.Min(pricing.NpcSell(item) is > 0 and long shop ? shop : double.MaxValue,
            pricing.ShopMade(item) ? double.MaxValue : ledger.PriceOf(item)); // bots sell one of these at the full price only: an offer counts, their low bid does not
        foreach (MarketOffer offer in ledger.Offers(item)) if (!offer.Buying) cheapest = Math.Min(cheapest, offer.Unit);
        return (int)Math.Min(int.MaxValue, amount * Math.Min(pricing.NpcBuyBack(item), cheapest * 0.9));
    }

    // ---------------------------------------------------------------- targets in the world

    /// <summary>Every second: raise the targets whose holder is in their scene, take away those whose holder is not.</summary>
    public void Tick()
    {
        foreach (Live live in _live.ToList())
        {
            ClientSession holder = live.Target.Holder;
            bool here = holder.InWorld && holder.Scene == live.Scene && _context.World.Sessions.Contains(holder)
                && (live.Monster == null || holder.Copy == live.Copy);
            bool wanted = here && !live.Down && Held(holder, live.Target.BountyId) is { State: Bounty.Taken };
            if (live.Monster is { } monster)
            {
                MonsterState state = _context.World.Monster(monster, live.Copy);
                if (live.Down && here && state.CorpseShown) continue;
                if (wanted)
                {
                    if (state.Target == null && state.Hp >= monster.Hp && live.Target.Engaged) live.Target.Engaged = false;
                    ShowTo(live);
                    continue;
                }
                Remove(live);
            }
            else if (!wanted || Sea.Find(live.ShipId, live.Scene) is not { Gone: false }) Remove(live);
        }
        foreach (ClientSession session in _context.World.Sessions.Where(s => s.InWorld && !s.IsBot && s.Mover != null && s.Character.Bounties != null).ToList())
            foreach (Bounty bounty in TakenBy(session))
            {
                if (bounty.Kind == "craft" || bounty.State != Bounty.Taken || session.Scene != bounty.Scene) continue;
                if (_live.Any(l => l.Target.Holder == session && l.Target.BountyId == bounty.Id)) continue;
                if (bounty.Kind == "land" && !session.AtSea) Raise(session, bounty);
                else if (bounty.Kind == "sea" && session.OnOcean && !session.SeaSunk && Now >= _seaBack.GetValueOrDefault((session.Name, bounty.Id))) Launch(session, bounty);
            }
    }

    private readonly Dictionary<(string Name, int Bounty), long> _seaBack = [];

    public static IEnumerable<Bounty> TakenBy(ClientSession session)
        => session.Character.Bounties?.Boards.Values.SelectMany(b => b.Sheets).Where(b => b.State != Bounty.Open).ToList() ?? [];

    public static Bounty? Held(ClientSession session, int id) => TakenBy(session).FirstOrDefault(b => b.Id == id);

    /// <summary>The living targets, for the tests.</summary>
    public IEnumerable<(BountyTarget Target, MonsterDefinition? Monster, int ShipId, int Scene, int Copy)> Targets
        => _live.Where(l => !l.Down).Select(l => (l.Target, l.Monster, l.ShipId, l.Scene, l.Copy)).ToList();

    public static MonsterDefinition MonsterOf(Bounty b) => new()
    {
        Scene = b.Scene, Model = b.Model, Name = b.Name, Level = b.Level, Hp = b.Hp, Attack = b.Attack, Defence = b.Defence, Hit = b.Hit,
        Dodge = b.Dodge, KillExp = b.KillExp, Aggressive = false, SummonedBy = Tag + b.Id, X = b.X, Y = b.Y, Z = b.Z,
    };

    private void Raise(ClientSession holder, Bounty b)
    {
        var target = new BountyTarget { Holder = holder, BountyId = b.Id, Kin = b.Species };
        int id = NextTargetId();
        MonsterDefinition monster = MonsterOf(b);
        monster.Id = id;
        monster.Bounty = target;
        _context.Data.Monsters[id] = monster;
        MonsterState state = _context.World.Monster(monster, holder.Copy);
        state.Hp = monster.Hp;
        state.Dead = false;
        var live = new Live { Target = target, Monster = monster, Copy = holder.Copy, Scene = b.Scene };
        _live.Add(live);
        ShowTo(live);
        holder.SystemMessage($"{b.Name} is somewhere near. Your bounty awaits.", SystemMessageKind.Information);
        Log.Info("Bounty", $"{b.Name} ({b.Species}, level {b.Level}, {b.Hp} HP) stands in {b.Scene} copy {holder.Copy} at {b.X:0},{b.Z:0} for {holder.Name}");
    }

    /// <summary>Shows the target to party members who came later, or a party bot once the fight is on; hides it from who left the party.</summary>
    private void ShowTo(Live live)
    {
        MonsterDefinition monster = live.Monster!;
        List<ClientSession> here = _context.World.InScene(live.Scene, live.Copy).ToList();
        live.Shown.RemoveWhere(s => !here.Contains(s));
        foreach (ClientSession session in here)
            if (live.Target.Sees(session)) { if (live.Shown.Add(session)) session.SendMonster(monster, "(bounty target)"); }
            else if (live.Shown.Remove(session)) session.Send(ScenePackets.RemoveObject(monster.Id), "(bounty target hidden)");
    }

    /// <summary>The scene has just been sent to this session anew: what it knew of the targets is gone with the old one.</summary>
    public void SceneEntered(ClientSession session)
    {
        foreach (Live live in _live) live.Shown.Remove(session);
    }

    public void Engage(MonsterDefinition monster)
    {
        if (monster.Bounty is not { Engaged: false } target) return;
        target.Engaged = true;
        if (_live.FirstOrDefault(l => l.Monster == monster) is { } live) ShowTo(live);
    }

    private void Launch(ClientSession holder, Bounty b)
    {
        SeaNpcDefinition ship = ShipOf(b);
        ship.Ai = "Hunter";
        ship.AggroRadius = Rules.SeaAggroRadius;
        ship.WanderRadius = 8;
        ship.RespawnSeconds = 0;
        // a starter crew never stands against boarders, and the duels the target is fitted with know only guns
        if (b.Difficulty == 0) ship.Boards = false;
        ship.Bounty = new BountyTarget { Holder = holder, BountyId = b.Id };
        SeaNpcState state = Sea.SpawnBounty(ship, holder);
        _live.Add(new Live { Target = ship.Bounty, ShipId = ship.Id, Scene = b.Scene });
        holder.SystemMessage($"A sail on the chart: {b.Name} is in these waters. Your bounty awaits.", SystemMessageKind.Information);
        Log.Info("Bounty", $"{b.Name} ({b.Species}, level {b.Level}) sails map {b.Scene} at {state.X:0},{state.Z:0} for {holder.Name}");
    }

    private void Remove(Live live)
    {
        _live.Remove(live);
        if (live.Monster is { } monster)
        {
            byte[] gone = ScenePackets.RemoveObject(monster.Id);
            foreach (ClientSession session in _context.World.InScene(live.Scene, live.Copy).Where(live.Shown.Contains)) session.Send(gone, "(bounty target leaves)");
            _context.World.ForgetMonster(monster.Id);
            _context.Data.Monsters.Remove(monster.Id);
            return;
        }
        Sea.Despawn(live.ShipId);
        if (!live.Down) _seaBack[(live.Target.Holder.Name, live.Target.BountyId)] = Now + SeaReturnSeconds * 1000L;
    }

    /// <summary>The bounty was given up or its sheet is gone: its target leaves at once.</summary>
    public void Withdraw(ClientSession holder, int bountyId)
    {
        foreach (Live live in _live.Where(l => l.Target.Holder == holder && l.Target.BountyId == bountyId).ToList()) Remove(live);
        _seaBack.Remove((holder.Name, bountyId));
    }

    /// <summary>The target fell to the holder or somebody of his party: the holder may claim the bounty, wherever he stood.</summary>
    public void TargetDown(BountyTarget target)
    {
        foreach (Live live in _live.Where(l => l.Target == target)) live.Down = true;
        if (Held(target.Holder, target.BountyId) is not { State: Bounty.Taken } bounty) return;
        bounty.State = Bounty.Ready;
        _seaBack.Remove((target.Holder.Name, target.BountyId));
        target.Holder.BountyFulfilled(bounty);
    }

    private int NextTargetId()
    {
        for (int tries = 0; tries <= LastTargetId - FirstTargetId; tries++)
        {
            int id = _nextTarget++;
            if (_nextTarget > LastTargetId) _nextTarget = FirstTargetId;
            if (!_context.Data.Monsters.ContainsKey(id)) return id;
        }
        throw new InvalidOperationException("no bounty target id is free");
    }
}
