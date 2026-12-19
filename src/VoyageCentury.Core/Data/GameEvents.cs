using System.Text.Json;
using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The 2008-2009 events (hand-made data/game/events.json from research secH; research070.json Events): their NPCs, turn-ins,
/// event monsters, gathering drops and the regatta. GameEvents.Install adds the event NPCs and monsters to the world data
/// (NpcDefinition.Event / MonsterDefinition.SummonedBy "event:key"); the server shows them only while the event runs
/// (EventDirectory). docs/content-sources.md "0.70 research import" -> Events.
/// </summary>
public sealed class GameEventCatalog
{
    public List<GameEventDefinition> Events { get; set; } = [];

    public GameEventDefinition? Find(string key)
        => Events.FirstOrDefault(e => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
            ?? Events.FirstOrDefault(e => e.Title.Contains(key, StringComparison.OrdinalIgnoreCase) || e.Key.StartsWith(key, StringComparison.OrdinalIgnoreCase));

    /// <summary>The event and NPC definition of an event NPC id.</summary>
    public Dictionary<int, (GameEventDefinition Event, EventNpc Npc)> NpcIds { get; } = [];

    /// <summary>The event and monster definition of an event monster id.</summary>
    public Dictionary<int, (GameEventDefinition Event, EventMonster Monster)> MonsterIds { get; } = [];

    /// <summary>First id of the event NPCs and monsters (outside the generated ranges).</summary>
    public const int FirstNpcId = 960000, FirstMonsterId = 960000;
    public const int NpcModel = 3201046;

    public static GameEventCatalog Load(EmulatorSettings settings)
    {
        string path = settings.Resolve(Path.Combine("data", "game", "events.json"));
        if (!File.Exists(path)) return new GameEventCatalog();
        try
        {
            return JsonSerializer.Deserialize<GameEventCatalog>(File.ReadAllText(path), EmulatorSettings.Json) ?? new GameEventCatalog();
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warn("Content", $"Could not read {path}: {exception.Message}");
            return new GameEventCatalog();
        }
    }

    /// <summary>
    /// Places the event NPCs (beside an NPC of the wanted scene of their port: the kind asked, else the dock, else the city)
    /// and the event monsters (in the port's suburb, at one of its monster spots), and adds the event articles to the goods.
    /// </summary>
    public void Install(EmulatorSettings settings, Dictionary<int, NpcDefinition> npcs, Dictionary<int, MonsterDefinition> monsters, ItemData items)
    {
        Dictionary<int, GeneratedContent.SceneSummary> scenes = GeneratedContent.SceneSummaries(settings);
        int nextNpc = FirstNpcId, nextMonster = FirstMonsterId, npcCount = 0, monsterCount = 0;
        int SceneOf(string place, string kind)
        {
            foreach (string wanted in new[] { kind, "dock", "city" })
                if (scenes.Values.Where(s => s.Place.Equals(place, StringComparison.OrdinalIgnoreCase) && s.Kind == wanted).OrderBy(s => s.Id).FirstOrDefault() is { } found)
                    return found.Id;
            return 0;
        }
        foreach (GameEventDefinition definition in Events)
        {
            foreach (EventNpc npc in definition.Npcs)
            {
                int id = nextNpc++;
                int scene = SceneOf(npc.Place, npc.Kind);
                if (scene == 0)
                {
                    Log.Debug("Content", $"event NPC {npc.Key}: no scene for {npc.Place}");
                    continue;
                }
                NpcDefinition? beside = npcs.Values.Where(n => n.Scene == scene && n.Event.Length == 0).OrderBy(n => n.Id).Skip(npcCount % 3).FirstOrDefault()
                    ?? npcs.Values.Where(n => n.Scene == scene && n.Event.Length == 0).OrderBy(n => n.Id).FirstOrDefault();
                var spawn = new System.Numerics.Vector3(beside?.X ?? 0f, beside?.Y ?? 0f, beside?.Z ?? 0f);
                if (beside == null)
                {
                    var point = new SceneFiles(settings.ResourcePath).SpawnPoint(scene);
                    spawn = point;
                }
                (float x, float y, float z) = OpenGround(settings, scene, spawn.X + 2.5f, spawn.Z + 1.5f, spawn.Y);
                var made = new NpcDefinition
                {
                    Id = id, Scene = scene, Model = npc.Model != 0 ? npc.Model : NpcModel, Name = npc.Name, X = x, Y = y, Z = z, Facing = Facing(settings, scene, x, z, y),
                    Greeting = npc.Greeting, Event = definition.Key,
                    Options = [new DialogueOption { Action = DialogueAction.Bye, Text = "Goodbye" }],
                };
                if (npc.Shop.Count > 0)
                {
                    made.Shop = new Dictionary<int, List<string>> { [17] = npc.Shop.Keys.ToList() };
                    made.Options.Insert(0, new DialogueOption { Action = DialogueAction.Trade, Text = "Trade" });
                    foreach ((string item, int price) in npc.Shop) EnsureGoods(items, item, price);
                }
                npc.Id = id;
                npcs[id] = made;
                NpcIds[id] = (definition, npc);
                npcCount++;
            }
            // Options: one per turn-in of this NPC (EventOption + index in the event's TurnIns), the race, "about".
            for (int i = 0; i < definition.TurnIns.Count; i++)
            {
                EventTurnIn turnIn = definition.TurnIns[i];
                foreach (string item in turnIn.Needs.Keys.Concat(turnIn.Items.Keys).Concat(turnIn.RandomItem).Concat(turnIn.ItemsBySex.Values.SelectMany(v => v.Keys)))
                    EnsureGoods(items, item, 1000);
                if (definition.Npcs.FirstOrDefault(n => n.Key == turnIn.Npc) is { Id: > 0 } owner && npcs.TryGetValue(owner.Id, out NpcDefinition? npcDef))
                    npcDef.Extra.Add(new NpcOption { Option = EventOptions.FirstTurnIn + i, Text = turnIn.Text });
            }
            if (definition.Race is { } race && definition.Npcs.FirstOrDefault(n => n.Key == race.Npc) is { Id: > 0 } starter && npcs.TryGetValue(starter.Id, out NpcDefinition? starterDef))
            {
                starterDef.Extra.Add(new NpcOption { Option = EventOptions.RaceStart, Text = "Start the regatta" });
                starterDef.Extra.Add(new NpcOption { Option = EventOptions.RaceFinish, Text = "Finish the regatta" });
                if (race.Item.Length > 0) EnsureGoods(items, race.Item, 1000);
            }
            foreach (NpcDefinition npcDef in definition.Npcs.Where(n => n.Id > 0 && npcs.ContainsKey(n.Id)).Select(n => npcs[n.Id]))
                npcDef.Extra.Add(new NpcOption { Option = EventOptions.About, Text = $"About the {definition.Title}" });
            foreach (string item in definition.KillDrops.Keys) EnsureGoods(items, item, 1000);
            if (definition.GatherDrop is { } drop) EnsureGoods(items, drop.Item, 1000);

            foreach (EventMonster monster in definition.Monsters)
            {
                int scene = scenes.Values.Where(s => s.Place.Equals(monster.Place, StringComparison.OrdinalIgnoreCase) && s.Kind == "suburb").Select(s => s.Id).FirstOrDefault();
                if (scene == 0) continue;
                MonsterDefinition? spot = monsters.Values.Where(m => m.Scene == scene && m.SummonedBy.Length == 0).OrderBy(m => m.Id).FirstOrDefault();
                var at = spot != null ? new System.Numerics.Vector3(spot.X, spot.Y, spot.Z) : new SceneFiles(settings.ResourcePath).SpawnPoint(scene);
                (float x, float y, float z) = OpenGround(settings, scene, at.X + 4f, at.Z + 4f, at.Y);
                // A creature needs room for its size, its feet on the ground and a way in (MonsterGround): the Christmas elk
                // stood pressed into a rock in Oslo Suburb.
                if (settings.World.Collision && MonsterGround.Of(settings, scene) is { } ground
                    && ground.Nearest(at.X + 4f, at.Z + 4f, MonsterGround.Clearance(GeneratedContent.CreatureHeights(settings), monster.Model), (px, pz)
                        => monsters.Values.Where(m => m.Scene == scene).All(m => (m.X - px) * (m.X - px) + (m.Z - pz) * (m.Z - pz) >= 2.25f), 30f) is { } open)
                    (x, y, z) = (open.X, open.Y, open.Z);
                int id = nextMonster++;
                // An event creature fights as the 0.70 creature of its model does (the Christmas elk wears the Reindeer,
                // 3300026: Lv 10, 35 HP, attack 10, passive; sec1_land_monsters #8). The old [server] Lv 30-40 elks (attack 80)
                // knocked out a level 7 player in Athens Suburb (Soldier96, EVENT-02). An explicit Level keeps the formula.
                MonsterDefinition? kind = monster.Level > 0 ? null : monsters.Values
                    .Where(m => m.Model == monster.Model && m.SummonedBy.Length == 0 && m.Boss.Length == 0 && m.Level > 0)
                    .OrderBy(m => m.Level).ThenBy(m => m.Id).FirstOrDefault();
                int level = kind?.Level ?? Math.Max(1, monster.Level > 0 ? monster.Level : 10);
                monsters[id] = kind != null
                    ? new MonsterDefinition
                    {
                        Id = id, Scene = scene, Model = monster.Model, Name = monster.Name, Level = level, Hp = kind.Hp, Attack = kind.Attack,
                        Defence = kind.Defence, Hit = kind.Hit, Dodge = kind.Dodge, KillExp = kind.KillExp, PoisonLevel = kind.PoisonLevel,
                        Aggressive = false, Flees = true, Gold = kind.Gold, GoldMax = kind.GoldMax, SummonedBy = "event:" + definition.Key,
                        X = x, Y = y, Z = z,
                    }
                    : new MonsterDefinition
                    {
                        Id = id, Scene = scene, Model = monster.Model, Name = monster.Name, Level = level, Hp = 60 * level, Attack = 2 * level, Defence = level / 2,
                        Aggressive = false, Flees = true, Gold = 100 * level, GoldMax = 150 * level, SummonedBy = "event:" + definition.Key,
                        X = x, Y = y, Z = z,
                    };
                monster.Id = id;
                MonsterIds[id] = (definition, monster);
                monsterCount++;
            }
        }
        if (npcCount + monsterCount > 0) Log.Info("Content", $"events: {Events.Count} ({npcCount} NPCs, {monsterCount} monsters)");

        // Roman Arena on the Arena Manager (Seville); the Oslo Fleet Contention envoy (research secE #0, secF #1).
        foreach (NpcDefinition manager in npcs.Values.Where(n => n.Name == "Arena Manager"))
        {
            manager.Extra.Add(new NpcOption { Option = EventOptions.RomanEnter, Text = "Enter the Roman Arena (Fri-Sun 20:00-22:00)" });
            manager.Extra.Add(new NpcOption { Option = EventOptions.RomanStanding, Text = "Roman Arena standings" });
        }
        const int oslo = 1001001;
        if (scenes.ContainsKey(oslo) && !npcs.ContainsKey(FleetEnvoyId))
        {
            NpcDefinition? beside = npcs.Values.Where(n => n.Scene == oslo && n.Event.Length == 0).OrderBy(n => n.Id).FirstOrDefault();
            var at = beside != null ? new System.Numerics.Vector3(beside.X, beside.Y, beside.Z) : new SceneFiles(settings.ResourcePath).SpawnPoint(oslo);
            (float fx, float fy, float fz) = OpenGround(settings, oslo, at.X - 2.5f, at.Z + 1.5f, at.Y);
            npcs[FleetEnvoyId] = new NpcDefinition
            {
                Id = FleetEnvoyId, Scene = oslo, Model = NpcModel, Name = "Fleet Contention Envoy", X = fx, Y = fy, Z = fz, Facing = Facing(settings, oslo, fx, fz, fy),
                Greeting = "Twenty bases lie off Oslo. The fleet that holds them wins glory and silver.",
                Options = [new DialogueOption { Action = DialogueAction.Bye, Text = "Goodbye" }],
                Extra = [new NpcOption { Option = EventOptions.FleetRegister, Text = "Register our fleet for the Fleet Contention" }, new NpcOption { Option = EventOptions.FleetStatus, Text = "Fleet Contention standings" }],
            };
        }
    }

    /// <summary>NPC id of the Oslo Fleet Contention envoy (server-made).</summary>
    public const int FleetEnvoyId = 959999;

    /// <summary>The heading toward the open street (StandingGround.OpenFacing); -1 without collision data.</summary>
    internal static int Facing(EmulatorSettings settings, int scene, float x, float z, float y)
        => settings.World.Collision && StandingGround.Get(settings.ResourcePath, scene) is { } ground ? ground.OpenFacing(x, z, y) : -1;

    /// <summary>The nearest point a person can stand at (StandingGround: open walk grid, no wall through the body) and the
    /// walk surface height there; the feet of the NPC beside, offset a few metres, floated or sank on steps and slopes.</summary>
    internal static (float X, float Y, float Z) OpenGround(EmulatorSettings settings, int scene, float x, float z, float y)
    {
        if (!settings.World.Collision) return (x, y, z);
        if (StandingGround.Get(settings.ResourcePath, scene) is { } ground && ground.Nearest(x, z, maxDistance: 24f) is { } spot)
            return (spot.X, ground.FloorAt(spot.X, spot.Z) ?? y, spot.Z);
        NavGrid? grid = SceneNavigation.ForMovement(settings.ResourcePath, scene, false);
        if (grid == null || grid.IsWalkable(x, z)) return (x, y, z);
        (float X, float Z) open = grid.NearestWalkable(x, z, 24) ?? (x, z);
        return (open.X, y, open.Z);
    }

    private static void EnsureGoods(ItemData items, string item, int price)
    {
        if (item.Length == 0 || items.Goods.ContainsKey(item)) return;
        // Token/medal icon (140817) [estimate]; 190101 is the cannonball and was a placeholder here before.
        items.Goods[item] = new GoodsDefinition { Photo = 140817, Price = Math.Max(1, price) };
    }
}

/// <summary>Raw option numbers of the event NPCs (700-729; other 0.70 options are 600-652).</summary>
public static class EventOptions
{
    public const int FirstTurnIn = 700;
    public const int LastTurnIn = 724;
    public const int RaceStart = 725;
    public const int RaceFinish = 726;
    public const int About = 727;
    /// <summary>Roman Arena (Arena Manager) and the Oslo Fleet Contention envoy.</summary>
    public const int RomanEnter = 730;
    public const int RomanStanding = 731;
    public const int FleetRegister = 732;
    public const int FleetStatus = 733;
}

public sealed class GameEventDefinition
{
    public string Key { get; set; } = "";
    /// <summary>Words of the research070.json event name this definition runs.</summary>
    public string Research { get; set; } = "";
    public string Title { get; set; } = "";
    public List<int> Months { get; set; } = [];
    /// <summary>Day-of-month window [from, to] (null = the whole month).</summary>
    public List<int>? Days { get; set; }
    /// <summary>Days of the week (0 Sunday .. 6 Saturday) the event runs (null = every day).</summary>
    public List<int>? Weekdays { get; set; }
    public string Source { get; set; } = "";
    public List<EventNpc> Npcs { get; set; } = [];
    public List<EventTurnIn> TurnIns { get; set; } = [];
    public List<EventMonster> Monsters { get; set; } = [];
    public Dictionary<string, int> KillDrops { get; set; } = [];
    public EventGatherDrop? GatherDrop { get; set; }
    public EventRace? Race { get; set; }

    /// <summary>Whether the calendar runs the event at this local time.</summary>
    public bool Scheduled(DateTime now)
        => Months.Contains(now.Month)
            && (Days is not { Count: 2 } || (now.Day >= Days[0] && now.Day <= Days[1]))
            && (Weekdays is not { Count: > 0 } || Weekdays.Contains((int)now.DayOfWeek));
}

public sealed class EventNpc
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string NameKey { get; set; } = "";
    public string Place { get; set; } = "";
    public string Kind { get; set; } = "city";
    public string Greeting { get; set; } = "";
    /// <summary>Months the NPC is out (the fishing envoy's port of the month); empty = every month of the event.</summary>
    public List<int> Months { get; set; } = [];
    /// <summary>Articles the NPC sells and their prices.</summary>
    public Dictionary<string, int> Shop { get; set; } = [];
    public int Id { get; set; }
    /// <summary>The NPC's model; 0 = the default event NPC model (GameEvents.NpcModel).</summary>
    public int Model { get; set; }
}

public sealed class EventTurnIn
{
    public string Npc { get; set; } = "";
    public string Text { get; set; } = "";
    public Dictionary<string, int> Needs { get; set; } = [];
    /// <summary>Event monsters (keys) the player must have killed during this event.</summary>
    public List<string> Kills { get; set; } = [];
    /// <summary>The player must be in a party of exactly this many (0 = alone or not).</summary>
    public int Party { get; set; }
    public long Silver { get; set; }
    public int Reputation { get; set; }
    public Dictionary<string, int> Items { get; set; } = [];
    public Dictionary<string, Dictionary<string, int>> ItemsBySex { get; set; } = [];
    public List<string> RandomItem { get; set; } = [];
    public Dictionary<string, long> Experience { get; set; } = [];
    /// <summary>"" = any number of times, "day" = once a day, "month" = once a month, "event" = once per year's event.</summary>
    public string Once { get; set; } = "";
}

public sealed class EventMonster
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Place { get; set; } = "";
    /// <summary>0: the level and stats of the 0.70 creature wearing the same model (GameEvents.Load).</summary>
    public int Level { get; set; }
    public int Model { get; set; } = 3300026;
    public int Id { get; set; }
}

public sealed class EventGatherDrop
{
    public string Item { get; set; } = "";
    public int Percent { get; set; } = 10;
}

public sealed class EventRace
{
    public string Npc { get; set; } = "";
    public List<string> Checkpoints { get; set; } = [];
    public List<long> Prizes { get; set; } = [];
    public string Item { get; set; } = "";
}
