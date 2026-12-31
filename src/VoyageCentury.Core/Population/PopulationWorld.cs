using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>A land scene with fightable monsters (the abstract bots' hunting ground).</summary>
public sealed class HuntingGround
{
    public int Scene { get; init; }
    public List<MonsterDefinition> Monsters { get; init; } = [];
    public int MinLevel { get; init; }
    public int MaxLevel { get; init; }
    public float X { get; init; }
    public float Z { get; init; }
}

/// <summary>A market port with its trade-goods trader (where trade runs buy and sell) on the world map.</summary>
public sealed class TradePort
{
    public MarketPort Market { get; init; } = new();
    public int Scene { get; init; }
    public float X { get; init; }
    public float Z { get; init; }
}

/// <summary>A gear article sold by an NPC shop: a weapon of a fighting skill.</summary>
public sealed record Weapon(string Item, int Price, string Skill, int Level, int Attack);

/// <summary>Shop clothes (gear class 2) and hats (3): the skill and level they ask for, their defence.</summary>
public sealed record Armour(string Item, int Price, int GearClass, string Skill, int Level, int Defence);

/// <summary>
/// What the abstract simulation knows of the world, built once from the same tables the server plays by (GameData, the
/// generated gameplay tables, quests, recipes, ship catalogue, skill lessons): hunting grounds, market ports, quests with
/// their giver's spot, gathering nodes, recipes, shop weapons, ships, lessons, and a spot in every city for errands.
/// </summary>
public sealed class PopulationWorld
{
    private static readonly string[] BattleSkills = ["SKILL_HAND", "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT"];

    public List<HuntingGround> Grounds { get; } = [];
    public List<TradePort> Ports { get; } = [];
    public List<(QuestDefinition Quest, int Scene, float X, float Z)> Quests { get; } = [];
    public List<ResourceNode> Nodes { get; } = [];
    public List<RecipeDefinition> Recipes { get; } = [];
    public List<Weapon> Weapons { get; } = [];
    public List<Armour> Armours { get; } = [];

    /// <summary>The profession outfits the merchants sell, by profession (WorkRoute); empty while the setting is off.</summary>
    public List<(int Route, Armour Piece)> Outfits { get; } = [];

    /// <summary>The smiths' additional weapons at the smiths' price; empty while the setting is off (docs/outfit-vendors.md).</summary>
    public List<Weapon> DearWeapons { get; } = [];
    /// <summary>Articles some NPC shop sells at its base price (Bring quests for them can be bought; others must be found or
    /// made). Gatherables are left out even where a merchant sells them: the merchant charges the BBO live price, 20-50 x the
    /// base (GoodsDefinition.ShopPrice), so the abstract bots buy them from the gatherers at the auction house.</summary>
    public HashSet<string> ShopItems { get; } = [];
    /// <summary>Recipe ingredients no shop sells (loot and harvest): what the bots trade among themselves at the auction house.</summary>
    public HashSet<string> CraftMaterials { get; } = [];
    /// <summary>What the gathering professions produce (ore, logs, smelted metal, timber, fish, plants): the bots supply them
    /// (OpenVCO design, docs/market-prices.md "Gatherables"), so gatherers list what they do not use at the auction house,
    /// under the merchants' far higher price where a merchant sells them.</summary>
    public HashSet<string> Gatherables { get; } = [];
    public List<ShipDefinition> Ships { get; } = [];
    public IReadOnlyList<SkillLesson> Lessons { get; private set; } = [];
    /// <summary>City spots (scene, x, z) by scene group: a Skill Tutor or any city NPC.</summary>
    public Dictionary<int, (int Scene, float X, float Z)> CitySpots { get; } = [];
    public GameplayData Gameplay { get; private set; } = new();
    public ShipCatalogData Yard { get; private set; } = new();
    public HashSet<int> ReachableScenes { get; } = [];

    /// <summary>The bots' fields: one place a scene, with the seeds and crops of the plants that really grow there; also scenes
    /// without a district, whose plants stand in the open country (sage in the suburb of Beirut).</summary>
    private static IEnumerable<ResourceNode> Fields(GameplayData gameplay)
    {
        List<ResourceNode> districts = gameplay.Nodes.Where(n => n.Skill == Crops070.Skill).ToList();
        if (districts.Count == 0) yield break;
        foreach (var places in gameplay.GatherPlaces().Where(p => p.Skill == Crops070.Skill).GroupBy(p => p.Scene))
        {
            ResourceNode at = districts.FirstOrDefault(d => d.Scene == places.Key) ?? places.First();
            yield return new ResourceNode
            {
                Id = at.Id.Length > 0 ? at.Id : "plants-" + places.Key, Scene = places.Key, Name = at.Name, Skill = Crops070.Skill,
                Tools = districts[0].Tools, X = at.X, Y = at.Y, Z = at.Z, Reach = at.Reach,
                Yields = places.SelectMany(p => p.Gives).DistinctBy(y => y.Item).ToList(),
            };
        }
    }

    public static PopulationWorld Build(ServerContext context)
    {
        EmulatorSettings settings = context.Settings;
        GameData data = context.Data;
        var world = new PopulationWorld
        {
            Gameplay = GameplayData.For(settings),
            Yard = ShipCatalog.Load(settings),
            Lessons = ClientSession.LessonCatalog,
        };
        SceneLinkData links = SceneLinks.Load(settings);
        foreach (SceneLink link in links.Links)
        {
            if (data.Scenes.Exists(link.TargetScene)) world.ReachableScenes.Add(link.TargetScene);
            if (data.Scenes.Exists(link.Scene)) world.ReachableScenes.Add(link.Scene);
        }
        HashSet<int> eventMonsters = [.. data.Events.MonsterIds.Keys];
        foreach (IGrouping<int, MonsterDefinition> scene in data.Monsters.Values
                     .Where(m => m.Boss.Length == 0 && m.SummonedBy.Length == 0 && !eventMonsters.Contains(m.Id) && m.Hp > 0)
                     .Where(m => !data.Scenes.IsSea(m.Scene) && world.ReachableScenes.Contains(m.Scene) && m.Scene / 1000 is < 1701 or > 1704)
                     .GroupBy(m => m.Scene))
        {
            List<MonsterDefinition> monsters = scene.ToList();
            world.Grounds.Add(new HuntingGround
            {
                Scene = scene.Key,
                Monsters = monsters,
                MinLevel = monsters.Min(m => m.Level),
                MaxLevel = monsters.Max(m => m.Level),
                X = monsters.Average(m => m.X),
                Z = monsters.Average(m => m.Z),
            });
        }
        foreach (MarketPort market in world.Gameplay.Ports)
        {
            NpcDefinition? trader = data.Npcs.Values
                .Where(npc => npc.Shop != null && npc.Shop.ContainsKey(ViewId.TradeGoods) && world.Gameplay.PortOf(npc.Scene) == market && npc.Event.Length == 0)
                .OrderBy(npc => npc.Scene % 1000).FirstOrDefault();
            if (trader == null || market.Produces.Count == 0) continue;
            world.Ports.Add(new TradePort { Market = market, Scene = trader.Scene, X = trader.X, Z = trader.Z });
        }
        foreach (NpcDefinition npc in data.Npcs.Values.Where(npc => npc.Event.Length == 0 && !data.Scenes.IsSea(npc.Scene)).OrderBy(npc => npc.Name == "Skill Tutor" ? 0 : 1))
            world.CitySpots.TryAdd(world.Gameplay.PlaceKey(npc.Scene), (npc.Scene, npc.X, npc.Z));
        foreach (QuestDefinition quest in QuestBook.For(settings).Quests)
        {
            // event quests too: the simulation offers them only inside their window (ActivitySimulator.EventQuestOpen)
            if (quest.Giver == 0 || !data.Npcs.TryGetValue(quest.Giver, out NpcDefinition? giver)) continue;
            if (quest.Gold <= 0 && quest.Experience <= 0 && quest.SkillRewards.Count == 0 && quest.Reputation <= 0) continue;
            world.Quests.Add((quest, giver.Scene, giver.X, giver.Z));
        }
        world.Nodes.AddRange(world.Gameplay.Nodes.Where(node => node.Yields.Count > 0 && node.Skill.Length > 0 && node.Skill != Crops070.Skill));
        world.Nodes.AddRange(Fields(world.Gameplay));
        world.Recipes.AddRange(RecipeBook.For(settings).All.Where(recipe => recipe.Category.StartsWith("SKILL_", StringComparison.Ordinal) && recipe.Ingredients.Count > 0));
        var sold = new HashSet<string>();
        foreach (NpcDefinition npc in data.Npcs.Values.Where(npc => npc.Shop != null && npc.Event.Length == 0))
            foreach (List<string> shelf in npc.Shop!.Values)
                foreach (string item in shelf)
                    sold.Add(item);
        if (data.Outfits is { } outfits)
        {
            sold.ExceptWith(outfits.Items); // a bot buys the outfit of its own profession only (ActivitySimulator.Outfits.cs)
            sold.ExceptWith(outfits.Weapons);
            foreach (string item in outfits.Weapons)
                world.DearWeapons.Add(new Weapon(item, data.ShopPriceOf(item), ItemCatalog.Text(item, "NeedSkill"), Math.Max(1, ItemCatalog.Number(item, "NeedSkillLevel")), ItemCatalog.Number(item, "AddAT")));
            foreach (string item in outfits.Items)
                world.Outfits.Add((outfits.RouteOf(item), new Armour(item, data.ShopPriceOf(item), RecordProgress.GearClass(item), ItemCatalog.Text(item, "NeedSkill"),
                    Math.Max(1, ItemCatalog.Number(item, "NeedSkillLevel")), ItemCatalog.Number(item, "AddDF"))));
        }
        world.Gatherables.UnionWith(Economy.MarketPricing.Gatherables(settings));
        sold.ExceptWith(world.Gatherables);
        world.ShopItems.UnionWith(sold);
        world.CraftMaterials.UnionWith(world.Recipes.SelectMany(r => r.Ingredients).Select(i => i.Name).Where(i => !sold.Contains(i)));
        foreach (string item in sold)
        {
            int kind = ItemCatalog.Number(item, "Kind");
            string skill = ItemCatalog.Text(item, "NeedSkill");
            if (kind is 3 or 4 && ItemCatalog.Text(item, "WearProp").Length > 0 && ItemCatalog.Number(item, "AddDF") > 0)
                world.Armours.Add(new Armour(item, data.PriceOf(item), RecordProgress.GearClass(item), skill,
                    Math.Max(1, ItemCatalog.Number(item, "NeedSkillLevel")), ItemCatalog.Number(item, "AddDF")));
            if (kind is < 5 or > 8 || !BattleSkills.Contains(skill)) continue;
            world.Weapons.Add(new Weapon(item, data.PriceOf(item), skill, Math.Max(1, ItemCatalog.Number(item, "NeedSkillLevel")), ItemCatalog.Number(item, "AddAT")));
        }
        world.Ships.AddRange(world.Yard.Ships.Where(ship => ship.Sold && ship.Price > 0).OrderBy(ship => ship.Tier).ThenBy(ship => ship.Price));
        return world;
    }

    public TradePort? PortNamed(string place) => Ports.FirstOrDefault(port => port.Market.Place == place);

    /// <summary>The market port of a scene's group, else the nearest one by the scene group's number (a crude neighbour).</summary>
    public TradePort? PortNear(int scene)
        => Ports.FirstOrDefault(port => port.Market == Gameplay.PortOf(scene))
           ?? Ports.OrderBy(port => Math.Abs(port.Scene / 1000 - scene / 1000)).FirstOrDefault();

    public (int Scene, float X, float Z) CitySpot(int scene)
        => CitySpots.TryGetValue(Gameplay.PlaceKey(scene), out (int Scene, float X, float Z) spot) ? spot
            : CitySpots.Values.OrderBy(s => Math.Abs(s.Scene / 1000 - scene / 1000)).FirstOrDefault();

    /// <summary>World-map distance between two ports (the market model's units; cross-map = MarketRules.CrossMapDistance).</summary>
    public float Distance(TradePort a, TradePort b)
        => a.Market.Map == b.Market.Map
            ? MathF.Sqrt((a.Market.X - b.Market.X) * (a.Market.X - b.Market.X) + (a.Market.Z - b.Market.Z) * (a.Market.Z - b.Market.Z))
            : Gameplay.Market.CrossMapDistance;
}
