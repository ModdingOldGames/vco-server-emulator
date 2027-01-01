using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>A clickable gathering object in a mining, timber-felling or agricultural district.</summary>
public sealed record GatherSpot(int Id, ResourceNode Node, int Model, int SelectState, float X, float Y, float Z);

/// <summary>
/// Gathering from the original UI. The beta only offers a gathering cursor over objects whose SelectState names a gathering
/// type, and only while the player's ActionSet matches the tool (window/MouseShape.ini: [8] ore heap with ActionSet 3,
/// pick or hoe; [9] tree pile with ActionSet 1, axe; [12] "can be picked up" with any) [RE]. So each district gets a few
/// server objects of that type, the player's ActionSet follows the weapon or the gathering tool in the weapon hand, and a
/// click on such an object walks the player over and works it until the player does something else.
/// Gathering tools are gear: the 0.70 weapon cell says "Tools are necessary Equipment for collection. (You can start
/// collecting Material only after the Tools are equipped.)" (tooltip Other_00000326 [RE]); a tool is worn in the weapon hand
/// in place of the weapon, wears a point of DFG per attempt and cannot be repaired (suspend_goods.ini: "Necessity for
/// mining, unrepairable." [RE]), and its tier caps the material level it reaches (Inferior 1-3, plain 4-7, High-level
/// 8-10: IGG tool table [high]).
/// </summary>
public sealed partial class ClientSession
{
    public const int FirstGatherSpotId = 900_000;
    public const int OreSelectState = 8;
    public const int TreeSelectState = 9;
    public const int PickUpSelectState = 12;
    /// <summary>The little marker object the beta preloads in every district scene (object\\4000065).</summary>
    public const int GatherMarkerModel = 4000065;
    public const int StandingTreeModel = 4000236; // tree04, 6.35 m above ground, plus its hidden pick mesh
    /// <summary>Crop models preloaded in the agricultural districts (object\\40005xx, CJ* gathering textures).</summary>
    private static readonly int[] CropModels = [4000548, 4000550, 4000551, 4000552, 4000553];
    private const int SpotsPerNode = 4;

    /// <summary>More places for one plant of a district, by scene: the Crinum Lily grows wild in the Semarang Suburb only and stood
    /// there once, while the guild orders 74803 and 75601 ask 80 to 99 of it. Three places in all, within what other plants of
    /// levels 7-9 have in a suburb (1 to 20) [our value; coordinator 2026-12-25].</summary>
    private const int MoreLilies = 2;
    private static readonly Dictionary<int, (string Crop, int Count)> MorePlants = new() { [1051999] = ("IDName00000272", MoreLilies) };
    private const float GatherReach = 2.5f;
    /// <summary>
    /// Where the worker stands, from the gathering object's centre: at a tree the trunk (about 0.4 m in radius in the 0.70
    /// scene models) plus the felling axe's reach (about 0.7 m), so the blade meets the bark; at the ore and plant markers
    /// 1.3 m [estimate]. The worker used to stop wherever the walk grid ended (2-5 m off, beside the trunk, not at it).
    /// </summary>
    private const float TrunkStandOff = 1.1f;
    private const float SpotStandOff = 1.3f;
    private const float StandOffSlack = 0.2f;

    private static readonly object GatherSpotsLock = new();
    private static List<GatherSpot>? _gatherSpots;
    private static object? _gatherSpotsFrom;

    private GatherSpot? _autoGather;
    private long _nextAutoGatherAt;

    /// <summary>Strokes a worker makes for one ore or log (a player of the original, Cod 2026-12-24 GATHER-01: three, the find on
    /// the third) [player report].</summary>
    public const int StrokesPerFind = 3;

    // the strokes left before the next attempt, their action and the time of the next one
    private int _strokesLeft, _strokeAction;
    private long _nextStrokeAt;

    /// <summary>Mining and felling: the pause up to the next attempt is filled with strokes. The first attempt keeps its moment, the
    /// very first stroke, so nobody waits longer than before; every later find comes after three strokes.</summary>
    private void PlanStrokes(string skill, int action, long now)
    {
        bool swings = !AtSea && skill is "SKILL_MINING" or "SKILL_LUMBER";
        _strokesLeft = swings && Gameplay.Gathering.Interval(skill) >= 6000 ? StrokesPerFind - 1 : 0;
        _strokeAction = action;
        _nextStrokeAt = now + Gameplay.Gathering.Interval(skill) / StrokesPerFind;
    }

    private void TickStroke(GatherSpot spot, long now)
    {
        if (_strokesLeft <= 0 || now < _nextStrokeAt) return;
        _strokesLeft--;
        _nextStrokeAt = now + Gameplay.Gathering.Interval(spot.Node.Skill) / StrokesPerFind;
        if (WornTool(spot.Node) == null) return;
        Mover?.Face(spot.X, spot.Z);
        PlayAction(_strokeAction, "(work)");
    }
    private bool _gatherFinalStep;

    private static float StandOffFor(GatherSpot spot) => spot.SelectState == TreeSelectState ? TrunkStandOff : SpotStandOff;

    public IReadOnlyList<GatherSpot> GatherSpots
    {
        get
        {
            lock (GatherSpotsLock)
            {
                if (_gatherSpots == null || !ReferenceEquals(_gatherSpotsFrom, Gameplay))
                {
                    _gatherSpotsFrom = Gameplay;
                    _gatherSpots = BuildGatherSpots(Gameplay, Context.Data.Scenes);
                }
                return _gatherSpots;
            }
        }
    }

    /// <summary>
    /// One target per actual trunk across the map, assigned to the nearest local
    /// district even outside its search radius. Only maps without trunks need a fallback.
    /// </summary>
    public static List<GatherSpot> BuildGatherSpots(GameplayData gameplay, SceneFiles? scenes)
    {
        var spots = new List<GatherSpot>();
        int id = FirstGatherSpotId;
        foreach (ResourceNode node in gameplay.Nodes.Where(node => node.Reach < 1000f).OrderBy(node => node.Id, StringComparer.Ordinal))
        {
            int state = node.Skill switch
            {
                "SKILL_MINING" => OreSelectState,
                "SKILL_LUMBER" => TreeSelectState,
                _ => PickUpSelectState,
            };
            if (state == TreeSelectState && scenes != null)
            {
                var trees = scenes.TreeTrunks(node.Scene);
                if (trees.Count > 0)
                {
                    var districts = gameplay.Nodes.Where(n => n.Scene == node.Scene && n.Skill == node.Skill).ToArray();
                    if (node != districts[0]) continue;
                    foreach (var tree in trees)
                    {
                        var nearest = districts.MinBy(n => (tree.X - n.X) * (tree.X - n.X) + (tree.Z - n.Z) * (tree.Z - n.Z))!;
                        spots.Add(new GatherSpot(id++, nearest, GatherMarkerModel, state, tree.X, tree.Y, tree.Z));
                    }
                    // BBO 2026-12-14 06:35, player chopping beside the Athens exit.
                    // This tree is absent from the baked 0.70 tree.gm. Place a real tree here.
                    if (node.Scene == 1024999 && !trees.Any(t => Math.Abs(t.X - 262) < 3 && Math.Abs(t.Z + 118) < 3))
                        spots.Add(new GatherSpot(id++, node, StandingTreeModel, state, 263f, 3.43f, -118.6f));
                    continue;
                }
            }
            // an agricultural district with wild plant spots seen on the BBO server within it shows its plants there (WildPlantSpots)
            if (node.Skill == PlantingSkill && gameplay.WildPlants.Any(w => w.Scene == node.Scene && InDistrict(node, w.X, w.Z))) continue;
            float radius = Math.Min(6f, node.Reach / 3f);
            for (int i = 0; i < SpotsPerNode; i++)
            {
                double angle = Math.PI * 2 * i / SpotsPerNode;
                // an agricultural district's wild plants stand as the plants that grow there (Crops070.WildIn)
                IReadOnlyList<OpenVCO.Bots.Knowledge.CropKind> wild = OpenVCO.Bots.Knowledge.Crops070.WildIn(node.Scene);
                int model = node.Skill == PlantingSkill ? wild[i % wild.Count].Model
                    : state == PickUpSelectState ? CropModels[i % CropModels.Length] : state == TreeSelectState ? StandingTreeModel : GatherMarkerModel;
                (float sx, float sy, float sz) = OnDistrictFloor(scenes, node, node.X + radius * (float)Math.Cos(angle), node.Z + radius * (float)Math.Sin(angle));
                spots.Add(new GatherSpot(id++, node, model, state, sx, sy, sz));
            }
            // two more places for a plant that would stand here only once
            if (node.Skill == PlantingSkill && MorePlants.TryGetValue(node.Scene, out var more) && OpenVCO.Bots.Knowledge.Crops070.ByCrop(more.Crop) is { } rare)
                for (int i = 0; i < more.Count; i++)
                {
                    double angle = Math.PI * 2 * (i + 0.5) / more.Count + Math.PI / 4;
                    (float sx, float sy, float sz) = OnDistrictFloor(scenes, node, node.X + 2 * radius * (float)Math.Cos(angle), node.Z + 2 * radius * (float)Math.Sin(angle));
                    spots.Add(new GatherSpot(id++, node, rare.Model, state, sx, sy, sz));
                }
        }
        id = WildPlantSpots(gameplay, spots, id);
        return spots;
    }

    /// <summary>
    /// The wild plants of the BBO observation (resources.json WildPlants; docs/research/bbo-atlas-spawns.md): one object per seen
    /// spot, as the plant of its crop (Crops070 model), at the seen height. A scene's spots belong to its agricultural district
    /// when it has one (so picking and the district name stay as they were); else to a picking-only "Wild Plants" node made here,
    /// which is not a field (it is not in GameplayData.Nodes, so nobody sows there).
    /// </summary>
    private static int WildPlantSpots(GameplayData gameplay, List<GatherSpot> spots, int id)
    {
        foreach (IGrouping<int, WildPlantSpot> scene in gameplay.WildPlants.GroupBy(w => w.Scene).OrderBy(g => g.Key))
        {
            ResourceNode? district = gameplay.Nodes.FirstOrDefault(n => n.Scene == scene.Key && n.Skill == PlantingSkill);
            var inside = scene.Where(w => district != null && InDistrict(district, w.X, w.Z)).ToList();
            var outside = scene.Except(inside).ToList();
            ResourceNode? wilds = null;
            if (outside.Count > 0)
            {
                // the plants out in the country: a picking-only node of their own (sowing stays in the district's fields)
                float cx = outside.Average(w => w.X), cz = outside.Average(w => w.Z);
                wilds = new ResourceNode
                {
                    Id = $"{scene.Key}-wild", Scene = scene.Key, Name = "Wild Plants", Skill = PlantingSkill,
                    Tools = district?.Tools ?? gameplay.Nodes.FirstOrDefault(n => n.Skill == PlantingSkill)?.Tools ?? [],
                    X = cx, Y = outside.Average(w => w.Y), Z = cz,
                    Reach = outside.Max(w => MathF.Sqrt((w.X - cx) * (w.X - cx) + (w.Z - cz) * (w.Z - cz))) + 5f,
                    Source = "BBO live wild plant spots (Generator.BboSpawns070) [bbo-live, medium]",
                };
            }
            foreach (WildPlantSpot wild in scene)
            {
                if (OpenVCO.Bots.Knowledge.Crops070.ByCrop(wild.Crop) is not { } kind) continue;
                spots.Add(new GatherSpot(id++, inside.Contains(wild) ? district! : wilds!, kind.Model, PickUpSelectState, wild.X, wild.Y, wild.Z));
            }
        }
        return id;
    }

    /// <summary>
    /// A spot within an agricultural district's reach (its fields), as the district's own wild plants stand: the same circle
    /// as FieldInReach, where seeds can be sown. (A square of side 2 x Reach took BBO's Athens plant at (95.3, 204.1), 26.2 m
    /// from the 25 m fields, for one of the district's: a player who picked it stood outside the fields and could not sow,
    /// FarmingTests' "Seeds can only be sown in an agricultural district".)
    /// </summary>
    public static bool InDistrict(ResourceNode node, float x, float z)
    {
        float reach = Math.Max(2f, node.Reach);
        return (x - node.X) * (x - node.X) + (z - node.Z) * (z - node.Z) <= reach * reach;
    }

    /// <summary>
    /// MINE-01: the ring of gathering objects round a district took the district's height and stood where the ring fell, so in
    /// the Athens Suburb mine (1024999) an ore heap sat on a boulder 1 m up or hung in the air beside it. Each object now goes
    /// to the nearest walkable cell within 4 m (OpenGroundMap, 1 m grid of the walk surface and the highest scenery) on the
    /// district's floor (within 0.6 m of its height) with no rock between 0.3 and 2.5 m high within 1.5 m (a cave roof
    /// above is fine), at that cell's ground height. Without the map or a free cell it keeps the old place.
    /// </summary>
    public static (float X, float Y, float Z) OnDistrictFloor(SceneFiles? scenes, ResourceNode node, float x, float z)
    {
        var map = scenes != null ? OpenVCO.Formats.Navigation.OpenGroundCache.Get(scenes.ResourcePath, node.Scene) : null;
        if (map == null) return (x, node.Y, z);
        (int cx, int cz) = map.Cell(x, z);
        int reach = (int)Math.Ceiling(4f / map.CellSize), clear = (int)Math.Ceiling(1.5f / map.CellSize);
        (float X, float Y, float Z)? best = null;
        float bestDistance = float.MaxValue;
        for (int dz = -reach; dz <= reach; dz++)
        for (int dx = -reach; dx <= reach; dx++)
        {
            float ground = map.Ground(cx + dx, cz + dz);
            if (float.IsNaN(ground) || Math.Abs(ground - node.Y) > 0.6f) continue;
            (float px, float pz) = map.Center(cx + dx, cz + dz);
            float distance = (px - x) * (px - x) + (pz - z) * (pz - z);
            if (distance >= bestDistance) continue;
            bool free = true;
            for (int ez = -clear; ez <= clear && free; ez++)
            for (int ex = -clear; ex <= clear && free; ex++)
            {
                if ((ex * ex + ez * ez) * map.CellSize * map.CellSize > 2.25f) continue;
                float g = map.Ground(cx + dx + ex, cz + dz + ez), top = map.Top(cx + dx + ex, cz + dz + ez);
                if (float.IsNaN(g)) { free = false; break; }
                if (!float.IsNaN(top) && top - ground > 0.3f && top - ground < 2.5f) free = false;
            }
            if (!free) continue;
            best = (px, ground, pz);
            bestDistance = distance;
        }
        return best ?? (x, node.Y, z);
    }

    public void SendGatherSpots()
    {
        if (AtSea) return;
        WildPlants wild = WildPlants.Of(Context);
        foreach (GatherSpot spot in GatherSpots.Where(spot => spot.Node.Scene == Scene))
        {
            if (WildPlants.IsWildPlant(spot) && wild.Gone(spot.Id)) continue;
            SendGatherSpot(wild.Current(spot));
        }
    }

    /// <summary>
    /// One gathering object to this player. A wild plant carries its plant's name (Linen, Catnip, Jute ...: the crop it is of,
    /// Crops070.WildIn), not the district's ("Agricultural District"), so its name tab tells what grows there; ore heaps and
    /// trees carry the 0.70 names of the objects, "Ore stack" and "Tree" (namelist IDName00004409 / IDName00004861; BBO shows "Ore
    /// stack", "Rock" and "Small Tree"); the district's name stays on the map [client].
    /// </summary>
    public void SendGatherSpot(GatherSpot spot)
    {
        if (AtSea || spot.Node.Scene != Scene) return;
        string note = $"(gathering object {spot.Node.Name})";
        OpenVCO.Bots.Knowledge.CropKind? plant = PlantOf(spot);
        string name = plant != null ? Context.Data.NameOf(plant.Crop) : GatherObjectName(spot.Node);
        Send(ScenePackets.CreateObject(spot.Id, ObjectKind.Npc, spot.Model), note);
        Send(ScenePackets.ObjectProperties(spot.Id, new PropertyBag
        {
            ["Name"] = name,
            ["Model"] = spot.Model,
            ["Photo"] = GatherPicture(Context.Data, spot),
            ["SelectState"] = spot.SelectState,
            ["ActionSet"] = 0,
            ["CollideRadius"] = 1.0f,
        }), note);
        Send(ScenePackets.PlaceObject(spot.Id, spot.X, spot.Y, spot.Z), note);
        Send(ScenePackets.ShowObject(spot.Id), note);
    }

    private static OpenVCO.Bots.Knowledge.CropKind? PlantOf(GatherSpot spot)
        => WildPlants.IsWildPlant(spot) ? OpenVCO.Bots.Knowledge.Crops070.WildIn(spot.Node.Scene).FirstOrDefault(kind => kind.Model == spot.Model) : null;

    /// <summary>The picture in the target frame: 0.70 has none of an ore heap, a tree or a plant, so the article it gives stands for it: a plant's
    /// crop, else the material of the lowest level of that place (player report 2026-12-28: the frame stayed empty).</summary>
    public static int GatherPicture(GameData data, GatherSpot spot)
        => PlantOf(spot) is { } plant ? PictureOf(data, plant.Crop)
            : spot.Node.Yields.OrderBy(yield => yield.Level).Select(yield => PictureOf(data, yield.Item)).FirstOrDefault(photo => photo > 0);

    /// <summary>What an ore heap or a tree is called: its 0.70 object name; any other place keeps its own.</summary>
    private string GatherObjectName(ResourceNode node) => Context.Data.NameOf(node.Skill switch
    {
        "SKILL_MINING" => "IDName00004409", // Ore stack
        "SKILL_LUMBER" => "IDName00004861", // Tree
        _ => node.Name,
    });

    public bool OnGatherSpotClicked(int objectId)
    {
        if (OnCropClicked(objectId)) return true;
        if (objectId < FirstGatherSpotId || objectId >= FirstGatherSpotId + GatherSpots.Count) return false;
        GatherSpot spot = GatherSpots[objectId - FirstGatherSpotId];
        if (spot.Node.Scene != Scene || AtSea) return false;
        // a wild plant somebody has just picked: gone (a click that crossed the removal)
        if (WildPlants.IsWildPlant(spot))
        {
            if (WildPlants.Of(Context).Gone(spot.Id)) return true;
            spot = WildPlants.Of(Context).Current(spot);
        }
        StopAutoAttack();
        // Never a silent click: without the skill or the tool in the weapon hand the answer comes at once, and the player
        // does not walk off to stand at the tree ("Tools are necessary Equipment for collection. (You can start collecting
        // Material only after the Tools are equipped.)", 0.70 tooltip Other_00000326 [RE]; no evidence that 0.70 equipped
        // the tool by itself, so it says what to do).
        if (CannotGather(spot.Node) is { } why && TaskPlant(spot) == null)
        {
            StopAutoGather();
            PromptOnce(why, SystemMessageKind.Prompt);
            return true;
        }
        BreakOffCraft();
        _autoGather = spot;
        _approachX = _approachZ = float.NaN;
        _gatherFinalStep = false;
        _nextAutoGatherAt = 0;
        TickAutoGather();
        return true;
    }

    public bool Gathering => _autoGather != null;

    public void StopAutoGather()
    {
        _autoGather = null;
        _gatherFinalStep = false;
        _strokesLeft = 0;
        HideFishingNet();
        _approachX = _approachZ = float.NaN;
    }

    /// <summary>Called by the world's combat clock: walk to the clicked gathering object, then work it at the gathering pace.</summary>
    public void TickAutoGather()
    {
        GatherSpot? spot = _autoGather;
        if (spot == null) return;
        if (!InWorld || AtSea || Mover == null || Hp <= 0 || spot.Node.Scene != Scene
            || (WildPlants.IsWildPlant(spot) && WildPlants.Of(Context).Gone(spot.Id)))
        {
            StopAutoGather();
            return;
        }
        TakeToolInHand();
        (float x, float z) = Mover.Now();
        float dx = spot.X - x;
        float dz = spot.Z - z;
        float distance = MathF.Sqrt(dx * dx + dz * dz);
        float standOff = StandOffFor(spot);
        if (distance > standOff + StandOffSlack)
        {
            if (!float.IsNaN(_approachX))
            {
                if (RouteLegsLeft > 0 || Mover.SecondsLeft > 0f) return;
                if (distance > GatherReach + 3f)
                {
                    SystemMessage($"You cannot get any closer to the {spot.Node.Name}.", SystemMessageKind.Prompt);
                    StopAutoGather();
                    return;
                }
                if (!_gatherFinalStep)
                {
                    // The walk grid closes the cells round a trunk, so the route ends a cell or two short: the last metres
                    // go straight up to the object, which also leaves the worker facing it.
                    _gatherFinalStep = true;
                    float step = (distance - standOff) / distance;
                    ClearRoute();
                    StartRoute([(x + dx * step, z + dz * step)]);
                    return;
                }
            }
            else
            {
                _approachX = spot.X;
                _approachZ = spot.Z;
                float scale = (distance - standOff) / distance;
                MoveTo(x + dx * scale, z + dz * scale);
                return;
            }
        }
        long now = GameClock.TickCount64;
        if (now < _nextAutoGatherAt)
        {
            TickStroke(spot, now);
            return;
        }
        if (FarmDirectory.IsCropId(spot.Id))
        {
            // a planted crop (ClientSession.Farming): one harvest, then the plant is gone
            StopAutoGather();
            HarvestCrop(spot.Id);
            return;
        }
        ResourceNode node = spot.Node;
        bool able = SkillLevel(node.Skill) > 0 && (node.Tools.Count == 0 || WornTool(node) != null)
            && Sp >= Gameplay.Gathering.SpCost && (node.Skill == PlantingSkill
                ? WildSeedYields(node, spot) : node.Yields).Any(y => HasRoomForFind(y.Item));
        able |= TaskPlant(spot) != null && Sp >= Gameplay.Gathering.SpCost;
        TryGatherAt(node, spot);
        _nextAutoGatherAt = _nextGatherAt;
        if (!able) StopAutoGather();
    }

    /// <summary>
    /// ActionSet of the player: a tool in the weapon hand (3 pick, hoe or hammer, 1 felling axe), which picks the gathering
    /// cursor over district objects, else the weapon stance (0 bare hands, 1 axe, 8 one-handed axe, 2 falchion, 4 sword, 5 pistol, 6 long gun)
    /// [RE]. A tool that is only carried in the bag gives none: it has to be worn (it swaps out the weapon).
    /// </summary>
    public int CurrentActionSet()
    {
        // a fishing net in hand gives no stance of its own (it works from the ship; 0.70 has no hand-held net) [server]
        if (HeldTool() is { } tool && !FishingNet(tool.Name)) return ItemCatalog.Text(tool.Name, "GatherSkill") == "SKILL_LUMBER" ? 1 : 3;
        // the hammer is held in both hands like the pickaxe [BBO live: LeftHand 4001190 always with ActionSet 3]; with 0 the
        // bare-handed pose let it hang from one hand (Soldier96 2026-12-26, ANIM-02)
        if (Character.Bags != null && Character.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn) && worn.Values.Any(item => HandCraftTool(item.Name))) return HammerStance;
        return FightingSkill() switch
        {
            "SKILL_AXE" => WornGear is { } gear && MainWeapon(gear) is { } axe && OneHanded(axe.Name) ? HandAxeStance : 1,
            "SKILL_FALCHION" => 2,
            "SKILL_SWORD" => 4,
            "SKILL_SHOT" => WornLongGun() ? 6 : 5,
            _ => 0,
        };
    }

    /// <summary>A gathering tool (pickaxe, timber felling axe or hoe, Inferior, plain or High-level): GatherSkill in its item
    /// properties names the gathering skill it serves (data/game/itemprops.json).</summary>
    public static bool GatheringTool(string name) => ItemCatalog.Text(name, "GatherSkill").Length > 0;

    /// <summary>Highest material level the tool reaches (GatherLevelMax; 0 = no cap): Inferior 3, plain 7, High-level any.</summary>
    public static int ToolLevelCap(string tool) => ItemCatalog.Number(tool, "GatherLevelMax");

    /// <summary>The gathering tool worn in the weapon hand, if any.</summary>
    public ItemStack? HeldTool()
        => Character.Bags != null && Character.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)
            ? worn.OrderBy(pair => pair.Key).Select(pair => pair.Value).FirstOrDefault(item => GatheringTool(item.Name))
            : null;

    /// <summary>
    /// The worn tool that works this node: one of the node's tools, not worn out (a tool without DFGMax never wears out), the
    /// best tier first (no level cap, then the highest cap). Null when none is worn.
    /// </summary>
    public ItemStack? WornTool(ResourceNode node) => WornTools(node).FirstOrDefault(pair => DurabilityMax(pair.Value.Name) <= 0 || Durability(pair.Value) > WearFloor(pair.Value.Name)).Value;

    private IEnumerable<KeyValuePair<int, ItemStack>> WornTools(ResourceNode node)
        => FittedNet(node).Concat(NetViews(node).SelectMany(view => DurabilitySlots(view) is { } bag ? bag.Where(pair => node.Tools.Contains(pair.Value.Name)) : []))
            .OrderByDescending(pair => ToolLevelCap(pair.Value.Name) is 0 ? int.MaxValue : ToolLevelCap(pair.Value.Name)).ToList();

    /// <summary>
    /// Where a node's tool counts: the weapon hand, except that a fishing net works from the bag too (suspend_goods.ini
    /// "Necessity for fishing" [client]; the net is cast from the ship, no hand-held tool) [server].
    /// </summary>
    /// <summary>The net fitted to the ship (SHIP-06) when the node is fished with it (key 0: not a bag slot).</summary>
    private IEnumerable<KeyValuePair<int, ItemStack>> FittedNet(ResourceNode node)
        => node.Skill == "SKILL_HALIEUTICS" && Character.ShipNet is { } net && node.Tools.Contains(net.Name)
            ? [new KeyValuePair<int, ItemStack>(0, net)]
            : [];

    private static int[] NetViews(ResourceNode node)
        => node.Skill == "SKILL_HALIEUTICS" ? [ViewId.Equipped, ViewId.BagItems, ViewId.BagEquip] : [ViewId.Equipped];

    /// <summary>
    /// Older saves put gathering tools in the ring cells (slots 4-8: they were no gear class). A tool found there moves to
    /// the weapon hand when it is free, else back to the equipment tab (or the item tab), as 0.70 has them in the weapon cell.
    /// </summary>
    private void RehomeWornTools()
    {
        Dictionary<int, ItemStack> worn = Bags[ViewId.Equipped];
        foreach ((int slot, ItemStack tool) in worn.Where(pair => pair.Key != 1 && GatheringTool(pair.Value.Name)).ToList())
        {
            Dictionary<int, ItemStack>? target = !worn.ContainsKey(1) ? worn : null;
            int free = target != null ? 1 : 0;
            foreach (Dictionary<int, ItemStack> bag in new[] { Bags[ViewId.BagEquip], Items })
            {
                if (target != null) break;
                free = FreeSlot(bag, BagCapacity);
                if (free != 0) target = bag;
            }
            if (target == null) continue;
            worn.Remove(slot);
            target[free] = tool;
            Log.Info(Tag, $"{Name}: {tool.Name} moved from ring cell {slot} ({(ReferenceEquals(target, worn) ? "to the weapon hand" : "to the bag")})");
        }
    }

    /// <summary>
    /// Guns come in two 0.70 stances (resource/ini/ActGroup.ini, animation/mainman.ani; MouseShape.ini gives both the
    /// pistol cursor): set 5 is the pistol in the right hand (mainman.ani attack5_1 fires it one-handed with the arm out,
    /// mainwoman.ani attack5_1 aims it with both hands; muzzle event "t, 19, s_weapon"), set 6 shoulders it with the left
    /// hand forward on the barrel (attack6_1). Which one a gun takes is its family's: the item model audit gives every gun
    /// a LongGun item property (1 for the Long-barrel Gun, Breech-loading Gun and Musket families, the quest long-gun line
    /// of Hunter's Long Spear, the named rifles and the command guns that wear their models: 1.2-1.5 m; 0 for the pistols,
    /// 0.3-0.8 m, including the quest "Spear" pistols), so a gun given another model keeps its stance
    /// (tools/analysis/item_model_audit.py gun_hold) [estimate: model length; the original server tables are not available].
    /// </summary>
    public static bool LongGun(string name) => ItemCatalog.Number(name, "Kind") == 8 && ItemCatalog.Number(name, "LongGun") == 1;

    /// <summary>A worn gun that is a long gun (<see cref="LongGun"/>).</summary>
    public bool WornLongGun()
        => Character.Bags != null && Character.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)
            && StatGear(worn).Any(item => LongGun(item.Name));

    /// <summary>The stance that goes with the weapon worn. At sea as well: nobody is drawn there, but the captain's own sheet shows the
    /// figure in his weapon's pose, and kept the old one until the next landfall (player report 2027-01-01).</summary>
    public void RefreshActionSet()
    {
        if (!InWorld) return;
        ShowWeaponsAway();
        if (PropertyTable.Has("OffHandActionSet") && CurrentOffHandActionSet() is var left && Properties.Int("OffHandActionSet", 0) != left)
            SetProperty("OffHandActionSet", left, visibleToOthers: true);
        int set = CurrentActionSet();
        if (Properties.Int("ActionSet", 0) == set) return;
        SetProperty("ActionSet", set, visibleToOthers: true);
    }
}
