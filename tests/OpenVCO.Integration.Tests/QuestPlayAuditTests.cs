using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Client;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;
using Xunit.Abstractions;

namespace OpenVCO.Integration.Tests;

/// <summary>
/// The quests as they are met, where RouteAuditTests and QuestAudit ask only whether they can be done (owner, 2026-12-29: four faults
/// were found in the game while both were green). From every scene a player can stand in: does a click on the link find a way. In every
/// step: is the person of the link there for the captain who has that step. At the place the link itself picks (not the kindest of all
/// places): how many stand there, how long the task takes, what attacks at once, what stands along the way. At sea: how long until the
/// ship is sighted. VCO_WRITE_QUEST_AUDIT=1 writes docs/quest-audit-play.csv and docs/quest-audit-spots.csv (the monsters each link leads
/// to: whoever moves or thins them out looks there first; tools/quest-audit.sh runs all of it and says what got worse).
/// </summary>
[Collection("server")]
public sealed class QuestPlayAuditTests(ServerFixture fixture, ITestOutputHelper output)
{
    private const int Athens = 1024001;
    private sealed record Row(string Check, string Grade, string Id, string Name, int Level, int Scene, string Detail);
    private sealed record Spot(int Scene, float X, float Z, bool Encounter, int MinSea = 0);
    private readonly List<Row> _rows = [];
    private readonly List<string> _spots = [];
    private readonly Dictionary<int, HashSet<int>> _reach = [];
    private readonly Dictionary<int, NavGrid?> _grids = [];
    private WorldAtlas _atlas = null!;
    private ServerContext Context => fixture.Server!.Context;

    /// <summary>What the client's Route finds a way to from there (every link, the sea too).</summary>
    private HashSet<int> Reach(int from)
    {
        if (_reach.TryGetValue(from, out var known)) return known;
        var seen = new HashSet<int> { from };
        var queue = new Queue<int>([from]);
        while (queue.Count > 0)
            foreach (AtlasLink link in _atlas.LinksFrom(queue.Dequeue()))
                if (link.TargetScene > 0 && seen.Add(link.TargetScene)) queue.Enqueue(link.TargetScene);
        return _reach[from] = seen;
    }

    private NavGrid? Grid(int scene)
    {
        if (!_grids.TryGetValue(scene, out NavGrid? grid))
            _grids[scene] = grid = WorldAtlas.IsSeaKind(_atlas.KindOf(scene)) && !RoomFile.IsRoom(scene) ? null
                : Rooms.Get(scene) is { } room ? NavGrid.FromRoom(room, []) : SceneNavigation.ForMovement(TestEnvironment.ClientPath, scene, false);
        return grid;
    }

    private static float Length(float x, float z, IEnumerable<(float X, float Z)> path)
    {
        float sum = 0;
        foreach ((float px, float pz) in path) { sum += QuestAudit.Far(x, z, px, pz); (x, z) = (px, pz); }
        return sum;
    }

    /// <summary>The place the client goes to (NpcFinderController.NearestSpawn, and again on arrival), and where he comes in there.</summary>
    private (Spot Spot, float X, float Z)? Picked(int from, float x, float z, List<Spot> spots)
    {
        if (spots.Exists(s => s.Scene == from)) return Local(from, x, z, spots) is { } here ? (here, x, z) : null;
        (int Scene, float X, float Z, float Far)? best = null;
        foreach (var group in spots.GroupBy(s => s.Scene))
        {
            if (!Reach(from).Contains(group.Key) || _atlas.Route(from, group.Key) is not { } route) continue;
            (float legs, float px, float pz) = (0, x, z);
            foreach (AtlasLink exit in route.Select(step => step.Link).OfType<AtlasLink>()) { legs += QuestAudit.Far(px, pz, exit.X, exit.Z); (px, pz) = (exit.TargetX, exit.TargetZ); }
            float far = legs + group.Min(s => QuestAudit.Far(px, pz, s.X, s.Z));
            if (best == null || far < best.Value.Far) best = (group.Key, px, pz, far);
        }
        return best is { } b && Local(b.Scene, b.X, b.Z, spots) is { } spot ? (spot, b.X, b.Z) : null;
    }

    private Spot? Local(int scene, float x, float z, List<Spot> spots)
    {
        NavGrid? grid = Grid(scene);
        var here = spots.Where(s => s.Scene == scene).OrderBy(s => QuestAudit.Far(x, z, s.X, s.Z)).ToList();
        if (grid == null) return here.FirstOrDefault();
        if (grid.NearestWalkable(x, z, 40) is { } start) (x, z) = start;
        (Spot? found, float best) = (null, float.PositiveInfinity);
        foreach (Spot s in here)
        {
            if (grid.NearestWalkable(s.X, s.Z) is not { } at || QuestAudit.Far(x, z, at.X, at.Z) >= best || grid.FindPath(x, z, at.X, at.Z) is not { } path) continue;
            float length = Length(x, z, path);
            if (length < best) (found, best) = (s, length);
        }
        return found;
    }

    [Client070InstallFact]
    public async Task Every_quest_works_the_way_its_links_lead()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        _atlas = WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"));
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "playaudit", Password = "secret", ClientVersion = ProtocolVersion.V070, DrawsItemModels = true, OpensRooms = true });
        await client.JoinAsync("playaudit");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, TimeSpan.FromSeconds(10)), "not in the world");
        int quests = 0, people = 0, hunts = 0, seen = 0, listed = 0;
        lock (Context.World.Sync)
        {
            ClientSession session = Context.World.FindPlayer("playaudit")!;
            var audit = new QuestAudit(Context, session);
            QuestBook book = audit.Book;
            SeaCombatSettingsScope sea = new(Context);
            var targets = new Dictionary<int, string>(); // scene -> the first quest with a link there
            var contacts = new Dictionary<int, QuestDefinition>(); // everybody a quest links to, and the first quest
            MethodInfo task = typeof(ClientSession).GetMethod("JournalTask", BindingFlags.Instance | BindingFlags.NonPublic)!;
            float chart = Context.Settings.World.WorldMapCoordinateSpeed(session.ShipSpeed);
            output.WriteLine($"the first ship: {session.ShipSpeed:F1} units a second offshore, {chart:F2} on the world map");
            foreach (QuestDefinition q in book.Quests.Where(q => !book.IsHidden(q.Id)).OrderBy(q => q.Id))
            {
                quests++;
                people += Present(session, book, q);
                int hand = Math.Max(audit.LevelOf(q), audit.WeaponOf(q));
                foreach (string skill in QuestRewards.WeaponSkills) Research070Helpers.SetSkill(Context, session, skill, hand);
                Research070Helpers.SetSkill(Context, session, "SKILL_SEABATTLE", Math.Max(audit.LevelOf(q), q.MinSkills.GetValueOrDefault("SKILL_SEABATTLE")));
                var sent = JsonSerializer.SerializeToElement(task.Invoke(session, [q, new QuestProgress { Id = q.Id }]));
                foreach (JsonElement c in sent.GetProperty("Contacts").EnumerateArray())
                {
                    targets.TryAdd(c.GetProperty("Scene").GetInt32(), $"{q.Id} {c.GetProperty("Label").GetString()}");
                    contacts.TryAdd(c.GetProperty("Id").GetInt32(), q);
                }
                (int scene, float x, float z) = Context.Data.Npcs.TryGetValue(q.Giver, out NpcDefinition? giver) && _atlas.Scenes.ContainsKey(giver.Scene) ? (giver.Scene, giver.X, giver.Z) : (Athens, 45f, -14f);
                foreach (int id in q.Hear.Select(who => who.Npc).Append(q.ReturnTo).Append(q.Kind is QuestKind.Talk or QuestKind.Deliver or QuestKind.Join or QuestKind.Sell ? q.Target : 0).Distinct())
                    if (Context.Data.Npcs.TryGetValue(id, out NpcDefinition? person) && person.Scene != 0) Way(q, audit, person.Label, (scene, x, z), (person.Scene, person.X, person.Z));
                if (q.Kind == QuestKind.Visit && q.Scene > 0 && _atlas.Scenes.TryGetValue(q.Scene, out AtlasScene? place)) Way(q, audit, place.Name, (scene, x, z), (q.Scene, place.SpawnX, place.SpawnZ));
                foreach (JsonElement h in sent.GetProperty("Hunts").EnumerateArray())
                {
                    hunts++;
                    string name = h.GetProperty("Name").GetString()!;
                    int goal = h.GetProperty("Goal").GetInt32();
                    var spots = h.GetProperty("Spots").EnumerateArray().Select(s => new Spot(s.GetProperty("Scene").GetInt32(), s.GetProperty("X").GetSingle(), s.GetProperty("Z").GetSingle(), s.GetProperty("Encounter").GetBoolean(), s.GetProperty("MinSeaBattle").GetInt32())).ToList();
                    foreach (Spot s in spots) targets.TryAdd(s.Scene, $"{q.Id} {name}");
                    if (h.GetProperty("Errand").GetBoolean()) continue; // to a merchant, not to a foe
                    if (h.GetProperty("Plant").GetBoolean())
                    {
                        // where the link leads, as many of the plant must stand as the task asks for
                        int stand = Picked(scene, x, z, spots) is { } field ? spots.Count(s => s.Scene == field.Spot.Scene) : 0;
                        output.WriteLine($"{q.Id} {goal} {name}: {stand} grow where the link leads, {spots.Count} in all");
                        if (stand < goal) Add("place", stand == 0 ? "stop" : "note", q, audit, spots.Count > 0 ? spots[0].Scene : 0, $"{goal} {name}: {stand} grow where the link leads, {spots.Count} in all");
                        continue;
                    }
                    if (q.Kind is QuestKind.Kill or QuestKind.Board && spots.Count == 0) Add("place", "hard", q, audit, 0, $"{name}: no place at his level, the tracker has no link");
                    if (q.Kind is not (QuestKind.Kill or QuestKind.Board) || spots.Count == 0) continue;
                    if (Picked(scene, x, z, spots) is not { } way) { Add("place", "note", q, audit, spots[0].Scene, $"{name}: no way from {_atlas.NameOf(scene)}, where it is given"); continue; }
                    if (way.Spot.Encounter || WorldAtlas.IsSeaKind(_atlas.KindOf(way.Spot.Scene))) AtSea(q, audit, name, goal, way.Spot, session.ShipSpeed, chart);
                    else { seen++; OnLand(q, audit, name, goal, way, spots); }
                    if (!way.Spot.Encounter) Way(q, audit, name, (scene, x, z), (way.Spot.Scene, way.Spot.X, way.Spot.Z));
                }
            }
            sea.Dispose();
            Starts(targets);
            listed = Listed(session, contacts, audit);
        }
        output.WriteLine($"{quests} quests, {people} people in their step, {hunts} hunts, {seen} on land, {listed} people looked up in Find NPC; " + string.Join(", ", _rows.GroupBy(r => (r.Check, r.Grade)).OrderBy(g => g.Key).Select(g => $"{g.Key.Check} {g.Key.Grade} {g.Count()}")));
        var rows = _rows.Distinct().OrderBy(r => r.Check, StringComparer.Ordinal).ThenBy(r => r.Grade == "stop" ? 0 : r.Grade == "hard" ? 1 : 2).ThenBy(r => r.Level).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
        if (Environment.GetEnvironmentVariable("VCO_WRITE_QUEST_AUDIT") == "1")
        {
            static string Cell(string s) => s.IndexOfAny([',', '"', '\n']) < 0 ? s : "\"" + s.Replace("\"", "\"\"") + "\"";
            var text = new StringBuilder("check,grade,id,name,level,scene,detail\n");
            foreach (Row r in rows) text.Append($"{r.Check},{r.Grade},{r.Id},{Cell(r.Name)},{r.Level},{r.Scene},{Cell(r.Detail)}\n");
            File.WriteAllText(Path.Combine(TestEnvironment.RepositoryRoot, "docs", "quest-audit-play.csv"), text.ToString());
            File.WriteAllText(Path.Combine(TestEnvironment.RepositoryRoot, "docs", "quest-audit-spots.csv"),
                "scene,place,monster,monster_level,x,z,attack_with_him,quest,quest_name,weapon_skill,target,wanted,places_there,places_in_all\n" + string.Join("\n", _spots.Order(StringComparer.Ordinal)) + "\n");
        }
        Assert.True(quests > 1000 && people > 10 && hunts > 300 && listed > 1000, $"looked at too little: {quests} quests, {people} people, {hunts} hunts");
        var broken = rows.Where(r => r.Grade == "stop").Select(r => $"{r.Check} {r.Id} {r.Name}: {r.Detail}").ToList();
        Assert.True(broken.Count == 0, $"{broken.Count} links do not hold what they promise:\n" + string.Join("\n", broken));
    }

    private void Add(string check, string grade, QuestDefinition q, QuestAudit audit, int scene, string detail) => _rows.Add(new(check, grade, q.Id.ToString(), q.Name, audit.LevelOf(q), scene, detail));

    /// <summary>The server as the game ships it, for a captain who may enter every sea battle.</summary>
    private sealed class SeaCombatSettingsScope : IDisposable
    {
        private readonly ServerContext _context;
        private readonly bool _encounters, _levels;
        public SeaCombatSettingsScope(ServerContext context)
        {
            _context = context;
            (_encounters, _levels) = (context.Settings.SeaCombat.Encounters, context.Settings.SeaCombat.EnforceInstanceLevels);
            (context.Settings.SeaCombat.Encounters, context.Settings.SeaCombat.EnforceInstanceLevels) = (true, true);
        }
        public void Dispose() => (_context.Settings.SeaCombat.Encounters, _context.Settings.SeaCombat.EnforceInstanceLevels) = (_encounters, _levels);
    }

    /// <summary>From every scene of the world: which of the places quests link to does the click find no way to.</summary>
    private void Starts(Dictionary<int, string> targets)
    {
        var home = Reach(Athens);
        var known = targets.Where(t => home.Contains(t.Key)).ToList();
        foreach (int start in _atlas.Scenes.Keys.Concat(_atlas.Links.Select(l => l.Scene)).Concat(_atlas.Links.Select(l => l.TargetScene)).Where(s => s > 0 && s != new BoardingRules().DeckScene).Distinct().Order()) // the boarding deck: its fight brings one in and out
        {
            var missing = known.Where(t => !Reach(start).Contains(t.Key)).ToList();
            if (missing.Count == 0) continue;
            bool entered = home.Contains(start);
            _rows.Add(new("start", entered ? "stop" : "note", start.ToString(), _atlas.NameOf(start), 0, start,
                $"{(entered ? "" : "entered by no link of the map: ")}{_atlas.KindOf(start)}; {missing.Count} of {known.Count} places have no way from here, first {_atlas.NameOf(missing[0].Key)} ({missing[0].Value})"));
        }
    }

    /// <summary>Find NPC in every scene of a town: everybody a quest links to is in the list, at the place the server has him, and with a way.</summary>
    private int Listed(ClientSession session, Dictionary<int, QuestDefinition> contacts, QuestAudit audit)
    {
        int looked = 0, was = session.Scene;
        PropertyInfo at = typeof(ClientSession).GetProperty(nameof(ClientSession.Scene))!;
        // what the server tells the client about this town (Npc_Places)
        List<NpcPlace> Places(int scene)
        {
            at.SetValue(session, scene);
            return session.GroupNpcs().Select(npc =>
            {
                var place = new NpcPlace { Id = npc.Id, Scene = npc.Scene, X = npc.X, Z = npc.Z, Name = npc.Name, PersonalName = npc.PersonalName, Title = npc.Title, Company = CompanyBook.For(Context.Settings).Of(npc.Id)?.Name ?? "" };
                foreach (var option in npc.Options) place.Options.Add(option.Action.ToString());
                return place;
            }).ToList();
        }
        try
        {
        var home = Reach(Athens);
        RoomCatalog rooms = RoomCatalog.Load(Context.Settings);
        foreach (int scene in _atlas.Scenes.Keys.Concat(_atlas.Links.Select(l => l.TargetScene)).Distinct().Where(s => home.Contains(s) && NpcDirectory.IsLandScene(_atlas, s) && !RoomCatalog.Private(s)).Order())
        {
            AtlasLink? entry = _atlas.Links.FirstOrDefault(l => l.TargetScene == scene);
            List<NpcPlace> places = Places(scene);
            var list = NpcDirectory.Build(_atlas, scene, entry?.TargetX ?? 0, entry?.TargetZ ?? 0, null, null, places).GroupBy(n => n.Id).ToDictionary(g => g.Key, g => g.First());
            foreach ((int id, QuestDefinition q) in contacts)
            {
                NpcDefinition npc = Context.Data.Npcs[id];
                if (npc.Story.Count > 0 || !npc.When.IsAlways || npc.Doorkeeper || RoomCatalog.Private(npc.Scene) || !EventDirectory.Of(Context).Visible(npc)) continue; // there for a while only: Present
                int street = rooms.Of(npc.Scene)?.Door?.Scene ?? npc.Scene; // who stands in a company's house belongs to its town
                if (WorldAtlas.PortOf(street) != WorldAtlas.PortOf(rooms.Of(scene)?.Door?.Scene ?? scene) || !home.Contains(npc.Scene) || !NpcDirectory.IsLandScene(_atlas, npc.Scene)) continue;
                looked++;
                if (!list.TryGetValue(id, out NpcListing? row)) Add("list", "stop", q, audit, scene, $"{npc.Label} ({id}) is not in Find NPC");
                else if (!row.Reachable && row.BySea) { } // the list says "by ship"
                else if (!row.Reachable) Add("list", Reach(scene).Contains(npc.Scene) ? "note" : "stop", q, audit, scene, $"{npc.Label} ({id}) in {_atlas.NameOf(npc.Scene)}: {(Reach(scene).Contains(npc.Scene) ? "only by ship, Find NPC says no route" : "no way")}");
                else if (row.Scene != npc.Scene || QuestAudit.Far(row.X, row.Z, npc.X, npc.Z) > 1f) Add("list", "stop", q, audit, scene, $"{npc.Label} ({id}) is listed at {row.X:0}, {row.Z:0} and stands at {npc.X:0}, {npc.Z:0}");
            }
        }
        }
        finally { at.SetValue(session, was); }
        return looked;
    }

    /// <summary>The people of a step who come and go with the story: is each there for the captain who has the step, whichever way he came.</summary>
    private int Present(ClientSession session, QuestBook book, QuestDefinition q)
    {
        bool Changes(int id) => Context.Data.Npcs.TryGetValue(id, out NpcDefinition? npc) && (npc.Story.Count > 0 || !npc.When.IsAlways);
        int[] during = q.Hear.Select(who => who.Npc).Append(q.ReturnTo).Append(q.Target).Where(Changes).Distinct().ToArray();
        bool offers = Changes(q.Giver);
        if (during.Length == 0 && !offers) return 0;
        (List<QuestProgress> done, List<QuestProgress> open) = (session.Character.CompletedQuests, session.Character.Quests);
        try
        {
            foreach (int by in q.PrerequisiteAny.DefaultIfEmpty(0))
            {
                var before = new HashSet<int>();
                void Before(int id)
                {
                    if (id == 0 || !before.Add(id) || book.Find(id) is not { } p) return;
                    foreach (int e in p.Prerequisites) Before(e);
                    if (p.PrerequisiteAny.Count > 0 && !p.PrerequisiteAny.Exists(before.Contains)) Before(p.PrerequisiteAny[0]);
                    if (p.Prerequisites.Count == 0 && p.PrerequisiteAny.Count == 0 && book.Predecessors[p.Id].ToList() is { Count: > 0 } chain && !chain.Exists(before.Contains)) Before(chain[0]);
                }
                foreach (int p in q.Prerequisites) Before(p);
                Before(by);
                if (q.Prerequisites.Count == 0 && by == 0 && book.Predecessors[q.Id].ToList() is { Count: > 0 } line) Before(line[0]);
                session.Character.CompletedQuests = before.Select(id => new QuestProgress { Id = id }).ToList();
                session.Character.Quests = [];
                RoomDirectory rooms = RoomDirectory.Of(Context);
                void Look(int id, string step)
                {
                    NpcDefinition npc = Context.Data.Npcs[id];
                    if (!rooms.Finds(session, npc)) _rows.Add(new("person", "stop", q.Id.ToString(), q.Name, 0, npc.Scene, $"{npc.Label} ({id}) is not there when the captain {step}{(by > 0 ? $" after {by}" : "")}"));
                }
                if (offers) Look(q.Giver, "is to be offered it");
                session.Character.Quests = [new QuestProgress { Id = q.Id }];
                foreach (int id in during) Look(id, "has the step");
            }
        }
        finally { (session.Character.CompletedQuests, session.Character.Quests) = (done, open); }
        return during.Length + (offers ? 1 : 0);
    }

    /// <summary>The offer itself says that this foe is too strong for one alone.</summary>
    private bool Warned(QuestDefinition q) => QuestAdvice.For(Context.Settings).TryGetValue(q.Id, out QuestAdvice? advice) && advice.Foe.Length > 0;

    private void OnLand(QuestDefinition q, QuestAudit audit, string name, int goal, (Spot Spot, float X, float Z) way, List<Spot> spots)
    {
        Spot spot = way.Spot;
        MonsterDefinition? At(Spot s) => Context.Data.Monsters.InScene(s.Scene).Where(m => m.Hp > 0).MinBy(m => QuestAudit.Far(m.X, m.Z, s.X, s.Z));
        if (At(spot) is not { } monster || QuestAudit.Far(monster.X, monster.Z, spot.X, spot.Z) > 1f) { Add("place", "stop", q, audit, spot.Scene, $"{name}: nothing stands at {spot.X:0}, {spot.Z:0}"); return; }
        int level = audit.WeaponOf(q);
        int hand = Math.Max(audit.LevelOf(q), level);
        if (monster.Level > hand + 5 && Context.Data.Monsters.Values.FirstOrDefault(m => m.Scene > 0 && m.Bounty == null && m.Boss != World.ExecutionerMarker && m.Level <= hand + 5 && m.CountsFor(q.Id) && m.SummonedBy.Length == 0
            && (q.Targets.Count == 0 ? QuestNames.Matches(name, m.Name) : QuestNames.CountsFor(q, name, m.Name))) is { } nearer)
            Add("place", "stop", q, audit, spot.Scene, $"the link leads a captain of {hand} to {monster.Name} of level {monster.Level}; {nearer.Name} of level {nearer.Level} stands in {_atlas.NameOf(nearer.Scene)}");
        QuestAudit.Fight fight = audit.FightOf(monster, level);
        int beside = audit.Neighbours(monster).Count;
        static string Csv(string s) => s.IndexOfAny([',', '"']) < 0 ? s : "\"" + s.Replace("\"", "\"\"") + "\"";
        _spots.Add($"{spot.Scene},{Csv(_atlas.NameOf(spot.Scene))},{Csv(monster.Name)},{monster.Level},{spot.X:0.#},{spot.Z:0.#},{beside},{q.Id},{Csv(q.Name)},{level},{Csv(name)},{goal},{spots.Count(s => s.Scene == spot.Scene)},{spots.Count}");
        // the same kind elsewhere that is easier, if the link leads to a hard one
        if (fight.Behind < 50)
        {
            var kinder = spots.GroupBy(s => s.Scene).SelectMany(g => g.Select(At).OfType<MonsterDefinition>().DistinctBy(m => (m.Name, m.Level, audit.Neighbours(m).Count)).Take(4)).Select(m => (Monster: m, Fight: audit.FightOf(m, level))).MaxBy(f => (f.Fight.Behind, f.Fight.Best));
            bool better = kinder.Monster != null && kinder.Fight.Behind >= fight.Behind + 20;
            Add("fight", fight.Best >= 50 ? "note" : Warned(q) ? "said" : "hard", q, audit, spot.Scene, $"{monster.Name} (level {monster.Level}, {monster.Hp} HP, attack {monster.Attack}), {1 + beside} at once, weapon skill {level}: won {fight.Behind} % in ordinary gear, {fight.Best} % in the best{(better ? $"; the link passes by an easier one in {_atlas.NameOf(kinder.Monster!.Scene)} at {kinder.Monster.X:0}, {kinder.Monster.Z:0}: {kinder.Fight.Behind} %" : "")}");
        }
        // the time, at that place
        var stand = Context.Data.Monsters.InScene(spot.Scene).Where(m => spots.Exists(s => s.Scene == m.Scene && QuestAudit.Far(s.X, s.Z, m.X, m.Z) < 1f)).ToList();
        double back = stand.Average(m => m.RespawnSeconds) / Math.Max(1, stand.Count), each = Math.Max((fight.Behind > 0 ? fight.Seconds / (1.0 + beside) : 60) + InstanceBalanceTests.WalkPerPullSeconds, back);
        double minutes = (Math.Max(0, goal - stand.Count) * each + Math.Min(goal, stand.Count) * Math.Min(each, 60 + InstanceBalanceTests.WalkPerPullSeconds)) / 60;
        if (minutes > QuestAudit.LongMinutes) Add("time", "note", q, audit, spot.Scene, $"{goal} {name}: {stand.Count} stand there, back after {stand.Average(m => m.RespawnSeconds):0} s: about {minutes:0} min");
    }

    private readonly Dictionary<string, (List<MonsterDefinition> Near, bool Round)> _legs = [];
    private Dictionary<int, SceneLink>? _doors;

    /// <summary>The whole way from the giver to a place of the step, for the captain it is offered to: does every door let him through
    /// (ClientSession.UseLink, InstanceDirectory.Admit), and what far above him sees him on the ground between.</summary>
    private void Way(QuestDefinition q, QuestAudit audit, string name, (int Scene, float X, float Z) from, (int Scene, float X, float Z) to)
    {
        if (_atlas.Route(from.Scene, to.Scene) is not { } route) return; // RouteAuditTests
        _doors ??= SceneLinks.Load(Context.Settings).Links.GroupBy(l => l.Id).ToDictionary(g => g.Key, g => g.First());
        int level = audit.LevelOf(q), hand = Math.Max(level, audit.WeaponOf(q));
        InstanceDefinition? inside = null;
        var asks = new List<string>();
        bool shut = false;
        (int scene, float x, float z) = from;
        void Leg(float tx, float tz)
        {
            (List<MonsterDefinition> near, bool round) = Danger(scene, x, z, tx, tz, level, hand, audit);
            if (scene == to.Scene) near = near.Where(m => !(q.Targets.Count == 0 ? QuestNames.Matches(q.TargetName, m.Name) : q.Targets.Exists(t => QuestNames.CountsFor(q, t.Name, m.Name)))).ToList(); // the fight itself
            if (near.Count == 0) return;
            string who = string.Join(", ", near.OrderByDescending(m => m.Level).DistinctBy(m => m.Name).Take(3).Select(m => $"{m.Name} (level {m.Level}) at {m.X:0}, {m.Z:0}"));
            Add("way", round ? "note" : "hard", q, audit, scene, $"on the way to {name}: {near.Count} that beat him, {who}{(round ? "; the link walks past them, a way round is free" : "; no way round")}");
        }
        foreach (AtlasLink link in route.Select(step => step.Link).OfType<AtlasLink>())
        {
            Leg(link.X, link.Z);
            if (_doors.TryGetValue(link.Id, out SceneLink? door))
            {
                if (door.RequiredItem.Length > 0) { asks.Add(Context.Data.NameOf(door.RequiredItem)); shut = true; }
                if (door.Fee > 0 && !door.FreeFor.Contains(q.Id)) { asks.Add($"{door.Fee:N0} silver"); shut |= door.Fee > 10_000 * level; }
                if (door.When.Count > 0) { asks.Add("a story that opens it (" + string.Join("/", door.When) + ")"); }
            }
            InstanceDefinition? next = InstanceDirectory.Of(Context).Data.Of(link.TargetScene);
            if (next is { SharedFloors: true } && door?.Instance.Length == 0) next = null;
            bool free = next != null && next.FreeFor.Contains(q.Id) && next.Floors[0] == link.TargetScene;
            if (next != null && next != inside && !free && !RoomFile.IsRoom(link.TargetScene))
            {
                if (next.MinLevel > level) { asks.Add($"{(next.Skill.Length > 0 ? next.Skill : "profession")} level {next.MinLevel}"); shut = true; }
                if (next.EntryItem.Length > 0) { asks.Add(Context.Data.NameOf(next.EntryItem)); shut = true; }
                if (next.TeamRequired) { asks.Add("a team"); shut = true; }
            }
            if (next != null && next.Floors.IndexOf(link.TargetScene) is > 0 and int floor && !RoomFile.IsRoom(link.TargetScene) && InstanceDirectory.BossOf(Context.Data, next.Floors[floor - 1]) is { } boss)
                { asks.Add($"{boss.Name} (level {boss.Level}) beaten"); shut |= audit.FightOf(boss, hand).Best < 50; }
            if (next?.FloorKeys.TryGetValue(link.TargetScene, out string? key) == true) { asks.Add(Context.Data.NameOf(key)); shut = true; }
            inside = next;
            (scene, x, z) = (link.TargetScene, link.TargetX, link.TargetZ);
        }
        if (asks.Count > 0) Add("door", shut ? "hard" : "note", q, audit, to.Scene, $"{name} in {_atlas.NameOf(to.Scene)}: the way asks for {string.Join(", ", asks.Distinct())}");
        if (scene == to.Scene) Leg(to.X, to.Z);
    }

    /// <summary>What sees him between two places of one scene and beats him in the best gear of his level; Round: a path clear of them all exists.</summary>
    private (List<MonsterDefinition> Near, bool Round) Danger(int scene, float x, float z, float tx, float tz, int level, int hand, QuestAudit audit)
    {
        string about = FormattableString.Invariant($"{scene} {x:0} {z:0} {tx:0} {tz:0} {hand}");
        if (_legs.TryGetValue(about, out var known)) return known;
        (List<MonsterDefinition> Near, bool Round) Look()
        {
            var strong = Context.Data.Monsters.InScene(scene).Where(m => m.Aggressive && !m.Guard && m.Bounty == null && m.SummonedBy.Length == 0 && m.Hp > 0 && m.Level > hand + 5 && QuestAudit.Far(m.X, m.Z, tx, tz) > 3f).ToList();
            if (strong.Count == 0 || Grid(scene) is not { } grid || grid.NearestWalkable(x, z, 40) is not { } from || grid.NearestWalkable(tx, tz) is not { } to || grid.FindPath(from.X, from.Z, to.X, to.Z) is not { } path) return ([], true);
            float sight = Context.Data.Rules.Combat.AggroRadius;
            var line = new List<(float X, float Z)>();
            (float px, float pz) = from;
            foreach ((float nx, float nz) in path)
            {
                int steps = 1 + (int)(QuestAudit.Far(px, pz, nx, nz) / 2);
                for (int i = 0; i <= steps; i++) line.Add((px + (nx - px) * i / steps, pz + (nz - pz) * i / steps));
                (px, pz) = (nx, nz);
            }
            var near = strong.Where(m => line.Exists(p => QuestAudit.Far(p.X, p.Z, m.X, m.Z) < sight) && audit.FightOf(m, hand).Best < 50).ToList();
            if (near.Count == 0) return (near, true);
            NavGrid clear = grid.Without((cx, cz) => strong.Exists(m => QuestAudit.Far(cx, cz, m.X, m.Z) < sight));
            var round = clear.FindPath(from.X, from.Z, to.X, to.Z);
            return (near, round is { Count: > 0 } && QuestAudit.Far(round[^1].X, round[^1].Z, to.X, to.Z) < 3f && !strong.Exists(m => QuestAudit.Far(from.X, from.Z, m.X, m.Z) < sight));
        }
        return _legs[about] = Look();
    }

    /// <summary>A captain alone gets to the Caveman Chieftain (620, 859, 679) past everything that is too strong for him, as before BBO's numbers
    /// (coordinator 2026-12-30). With OPENVCO_WAY_OUT set to a file: which of our monsters have to stay away for that, as few as it takes.</summary>
    [Client070InstallFact]
    public void A_captain_alone_finds_a_way_round_to_the_Chieftain()
    {
        const int Cave = 1503018;
        _atlas = WorldAtlas.Load(Path.Combine(TestEnvironment.RepositoryRoot, "data", "game"));
        float sight = Context.Data.Rules.Combat.AggroRadius;
        MonsterDefinition chief = Context.Data.Monsters.InScene(Cave).Single(m => m.Name == "Caveman Chieftain");
        // level 50 is the lowest it is offered at; the audit counts what is more than five levels above
        List<MonsterDefinition> strong = Context.Data.Monsters.InScene(Cave).Where(m => m.Aggressive && !m.Guard && m.Bounty == null && m.SummonedBy.Length == 0 && m.Hp > 0 && m.Level > 55
            && QuestAudit.Far(m.X, m.Z, chief.X, chief.Z) > 3f).ToList();
        NavGrid grid = Grid(Cave)!;
        (float X, float Z) to = grid.NearestWalkable(chief.X, chief.Z)!.Value;
        QuestBook book = QuestBook.For(Context.Settings);
        var starts = new List<(int Quest, float X, float Z)>();
        foreach (int id in new[] { 620, 859, 679 })
        {
            NpcDefinition giver = Context.Data.Npcs[book.Find(id)!.Giver];
            AtlasLink last = _atlas.Route(giver.Scene, Cave)!.Select(step => step.Link).OfType<AtlasLink>().Last(l => l.TargetScene == Cave);
            (float X, float Z) from = grid.NearestWalkable(last.TargetX, last.TargetZ, 40)!.Value;
            starts.Add((id, from.X, from.Z));
        }
        var away = new HashSet<int>();
        bool Free((int Quest, float X, float Z) from)
        {
            List<MonsterDefinition> there = strong.Where(m => !away.Contains(m.Id)).ToList();
            if (there.Exists(m => QuestAudit.Far(from.X, from.Z, m.X, m.Z) < sight)) return false;
            var round = grid.Without((cx, cz) => there.Exists(m => QuestAudit.Far(cx, cz, m.X, m.Z) < sight)).FindPath(from.X, from.Z, to.X, to.Z);
            return round is { Count: > 0 } && QuestAudit.Far(round[^1].X, round[^1].Z, to.X, to.Z) < 3f;
        }
        if (Environment.GetEnvironmentVariable("OPENVCO_WAY_OUT") is not { Length: > 0 } file)
        {
            Assert.All(starts, from => Assert.True(Free(from), $"{from.Quest}: no way round from {from.X:0}, {from.Z:0}"));
            return;
        }
        // the way that meets the fewest: a step costs those who see him there and did not before; the one strong one that was there before us keeps his place
        int width = grid.Width;
        foreach (float margin in new[] { 0f, grid.CellSize })
        {
            foreach (var from in starts.Where(s => !Free(s)))
            {
                var seen = new Dictionary<int, List<int>>();
                for (int i = 0; i < strong.Count; i++)
                {
                    if (away.Contains(strong[i].Id)) continue;
                    (int mx, int mz) = grid.Cell(strong[i].X, strong[i].Z);
                    int reach = (int)((sight + margin) / grid.CellSize) + 2;
                    for (int cz = mz - reach; cz <= mz + reach; cz++)
                    for (int cx = mx - reach; cx <= mx + reach; cx++)
                    {
                        if (!grid.IsOpen(cx, cz)) continue;
                        (float px, float pz) = grid.Center(cx, cz);
                        if (QuestAudit.Far(px, pz, strong[i].X, strong[i].Z) >= sight + margin) continue;
                        if (!seen.TryGetValue(cz * width + cx, out var those)) seen[cz * width + cx] = those = [];
                        those.Add(i);
                    }
                }
                List<int> None = [];
                List<int> By(int cell) => seen.GetValueOrDefault(cell, None);
                long Price(IEnumerable<int> those) => those.Sum(i => strong[i].Id == 100648 ? 100_000_000L : strong[i].Name == "Caveman Sorcerer" ? 999_000L : 1_000_000L);
                (int sx, int sz) = grid.Cell(from.X, from.Z);
                var cost = new Dictionary<int, long>();
                var back = new Dictionary<int, int>();
                var queue = new PriorityQueue<int, long>();
                int start = sz * width + sx, end = -1;
                cost[start] = Price(By(start));
                queue.Enqueue(start, cost[start]);
                var done = new HashSet<int>();
                while (queue.TryDequeue(out int cell, out _))
                {
                    if (!done.Add(cell)) continue;
                    (int cx, int cz) = (cell % width, cell / width);
                    if (grid.Center(cx, cz) is var (x, z) && QuestAudit.Far(x, z, to.X, to.Z) < 1.5f) { end = cell; break; }
                    foreach ((int dx, int dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        if (!grid.IsOpen(cx + dx, cz + dz)) continue;
                        int next = (cz + dz) * width + cx + dx;
                        long price = cost[cell] + 1 + Price(By(next).Except(By(cell)));
                        if (cost.TryGetValue(next, out long known) && known <= price) continue;
                        (cost[next], back[next]) = (price, cell);
                        queue.Enqueue(next, price);
                    }
                }
                Assert.True(end >= 0, $"{from.Quest}: the Chieftain can't be reached at all");
                for (int cell = end; ; cell = back[cell])
                {
                    foreach (int i in By(cell)) away.Add(strong[i].Id);
                    if (cell == start) break;
                }
            }
        }
        // whoever is not needed after all stays, the Sorcerer last
        foreach (MonsterDefinition m in strong.Where(m => away.Contains(m.Id)).OrderBy(m => m.Name == "Caveman Sorcerer").ThenByDescending(m => m.Id).ToList())
        {
            away.Remove(m.Id);
            if (!starts.TrueForAll(Free)) away.Add(m.Id);
        }
        Assert.All(starts, from => Assert.True(Free(from), $"{from.Quest}: still no way round"));
        Assert.DoesNotContain(100648, away);
        var out_ = strong.Where(m => away.Contains(m.Id)).Select(m => new { m.Id, m.Name, m.X, m.Z }).ToList();
        foreach (var m in out_) output.WriteLine($"stays away: {m.Name} {m.Id} at {m.X:0}, {m.Z:0}");
        File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(out_));
    }

    private void AtSea(QuestDefinition q, QuestAudit audit, string name, int goal, Spot spot, float offshore, float chart)
    {
        SeaWorld sea = SeaWorld.Of(Context);
        if (spot.Encounter)
        {
            if (sea.QuestBattleBook.Find(name) != null) return;
            EncounterRules rules = sea.Combat.Encounters;
            double dice = 100 / (rules.QuestShipChancePercentPer100Units / 100) / 60; // minutes at one unit a second
            double Minutes(float speed) => rules.QuestShipSureSeconds <= 0 ? dice / speed : rules.QuestShipSureSeconds / 60.0 * Mean(dice / speed / (rules.QuestShipSureSeconds / 60.0));
            static double Mean(double m) => m * (1 - Math.Exp(-1 / m)); // drawn at random, at the latest at 1
            double quiet = rules.CooldownSeconds / 60.0, map = goal * (Minutes(chart) + 1) + (goal - 1) * quiet, port = goal * (Minutes(offshore) + 1) + (goal - 1) * quiet;
            if (map > QuestAudit.LongMinutes || port > QuestAudit.LongMinutes) Add("time", "note", q, audit, spot.Scene, $"{goal} {name}, sighted by chance: about {map:0} min on the world map, where the link leads, {port:0} min in the offshore waters of the port");
            return;
        }
        var ships = sea.WorldShips().Concat(sea.Data.Ships).Where(s => s.Scene == spot.Scene && (q.Targets.Count > 0 ? QuestNames.CountsFor(q, name, s.Name) : QuestNames.Matches(name, s.Name))).ToList();
        if (ships.Count == 0) return; // a battlefield's entrance or an instance: its own fleet
        double back = ships.Average(s => s.RespawnSeconds), minutes = Math.Max(0, goal - ships.Count) * Math.Max(60, back / ships.Count) / 60 + Math.Min(goal, ships.Count);
        if (minutes > QuestAudit.LongMinutes) Add("time", "note", q, audit, spot.Scene, $"{goal} {name}: {ships.Count} sail there, back after {back:0} s: about {minutes:0} min");
    }
}
