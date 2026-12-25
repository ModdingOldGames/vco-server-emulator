using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The wild plants a beginner's task asks for (746 "Collect Special Plants": 4 Jute and 4 Linen near the Athens suburb,
/// levels 1-20). 0.70 limits growing: "You won't be able to grow crops if your skill level is below the level of the seeds"
/// [client]; no source names a level for picking a wild plant ("a left click picks its seeds and crops", 17173 guide 14
/// [high]). Our level gate on picking (GatheringRules.CanCollect) shut a beginner out of Jute (level 3 = Planting 21), and no shop sells it.
/// So while such a task is open its plants can be picked by hand, without skill, study or hoe, and each pick gives the crop
/// itself, up to what the task still lacks [Reborn addition]. Everything else, sowing and the Labour tasks above all, keeps
/// its rules.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>How near a wanted plant must stand for the Search command to pick it (a click walks up from anywhere).</summary>
    private const float SearchPlantReach = 6f;

    /// <summary>A task for beginners that asks for plants: it has a top level within Crops070.BeginnerTopLevel and is done once.</summary>
    public static bool BeginnersPlantTask(QuestDefinition quest)
        => quest.Kind == QuestKind.Bring && !quest.Repeatable && quest.CooldownHours == 0 && Crops070.BeginnersTask(quest.MaxLevel);

    /// <summary>How many of this crop the open beginners' tasks still lack (carried and stored ones count).</summary>
    public int TaskPlantsMissing(string crop)
    {
        int wanted = 0;
        foreach (QuestProgress progress in Character.Quests)
            if (QuestBook.TaskOf(progress) is { } quest && BeginnersPlantTask(quest))
                wanted += quest.Requires.Where(i => i.Name == crop).Sum(i => i.Amount) + (quest.Requires.Count == 0 && quest.Item == crop ? quest.Count : 0);
        return wanted == 0 ? 0 : Math.Max(0, wanted - Owned(crop) - StoredAmount(crop));
    }

    private int StoredAmount(string item)
        => Character.Warehouse.Values.Concat(SharedStorage.Values).Where(stack => stack.Name == item).Sum(stack => stack.Amount);

    /// <summary>The kind of this wild plant when an open beginners' task still lacks its crop, else null.</summary>
    private CropKind? TaskPlant(GatherSpot spot)
        => WildPlants.IsWildPlant(spot) && KindOf(spot) is { } kind && TaskPlantsMissing(kind.Crop) > 0 ? kind : null;

    private static CropKind? KindOf(GatherSpot spot)
        => Crops070.WildIn(spot.Node.Scene).FirstOrDefault(kind => kind.Model == spot.Model);

    /// <summary>The nearest standing plant an open beginners' task lacks, within reach of the Search command.</summary>
    private GatherSpot? TaskPlantInReach()
    {
        if (Mover == null || AtSea || !Character.Quests.Any(p => QuestBook.TaskOf(p) is { } q && BeginnersPlantTask(q))) return null;
        (float x, float z) = Mover.Now();
        return StandingPlants(Scene).Where(spot => TaskPlant(spot) != null)
            .Select(spot => (spot, distance: MathF.Sqrt((spot.X - x) * (spot.X - x) + (spot.Z - z) * (spot.Z - z))))
            .Where(pair => pair.distance <= SearchPlantReach).OrderBy(pair => pair.distance).Select(pair => pair.spot).FirstOrDefault();
    }

    /// <summary>The wild plants standing now (0: in every scene), each where it grows at the moment.</summary>
    private IEnumerable<GatherSpot> StandingPlants(int scene = 0)
    {
        WildPlants wild = WildPlants.Of(Context);
        return GatherSpots.Where(spot => (scene == 0 || spot.Node.Scene == scene) && WildPlants.IsWildPlant(spot) && !wild.Gone(spot.Id)).Select(wild.Current);
    }

    /// <summary>A plant picked by hand for a task: the crop, no seed and no work EXP.</summary>
    private void PickTaskPlant(GatherSpot spot, CropKind kind)
    {
        if (!ReceiveIntoBag(kind.Crop, Context.Data.PhotoOf(kind.Crop), 1, "(picked for a task)"))
        {
            SystemMessage("Your bag is full.");
            return;
        }
        AnnounceGain(kind.Crop, 1);
        StopAutoGather();
        WildPlants.Of(Context).Picked(spot);
        RefreshLoad();
        Save();
        SendQuestState();
        Log.Info(Tag, $"{Name} picks {kind.Crop} for a task at {spot.Node.Id}");
    }

    /// <summary>What an article is called in a task's text: a beginner's plant says that it is one, for the Athens trader sells
    /// a trade good of the same name (Linen, IDName00003456).</summary>
    private string TaskArticleName(QuestDefinition quest, string item)
        => BeginnersPlantTask(quest) && Crops070.ByCrop(item) != null ? $"{ItemName(item)} (wild plant)" : ItemName(item);

    /// <summary>The task log's links to the plants a beginners' task asks for: where one stands now; when all of a kind are picked,
    /// where they grow.</summary>
    private JournalHunt[] JournalPlants(QuestDefinition quest)
    {
        if (!BeginnersPlantTask(quest)) return [];
        var wanted = quest.Requires.Count > 0 ? quest.Requires.Select(i => (i.Name, i.Amount)) : [(quest.Item, quest.Count)];
        return wanted.Where(i => Crops070.ByCrop(i.Item1) != null).Select(i =>
        {
            bool Grows(GatherSpot spot) => KindOf(spot)?.Crop == i.Item1;
            List<GatherSpot> spots = StandingPlants().Where(Grows).ToList();
            if (spots.Count == 0) spots = GatherSpots.Where(spot => WildPlants.IsWildPlant(spot) && Grows(spot)).ToList();
            return new JournalHunt(TaskArticleName(quest, i.Item1), Math.Min(Owned(i.Item1), i.Item2), Math.Max(1, i.Item2),
                spots.Select(spot => new JournalSpot(spot.Node.Scene, spot.X, spot.Z)).ToArray(), Plant: true);
        }).ToArray();
    }

    /// <summary>Highest plant level this hoe reaches.</summary>
    private int PlantLevelCap(ItemStack? hoe) => hoe != null && ToolLevelCap(hoe.Name) is > 0 and int max ? max : int.MaxValue;

    private bool CanPick(CropKind kind, ItemStack? hoe)
        => Gameplay.Gathering.CanCollect(kind.Level, SkillLevel(PlantingSkill), GatherStudyLevel(PlantingSkill), PlantLevelCap(hoe));

    /// <summary>Why this plant cannot be picked: what it needs, what the worker has, and the best plant of the district that he
    /// can pick.</summary>
    private string CannotPickMessage(ResourceNode field, CropKind wanted, ItemStack? hoe)
    {
        string plant = ItemName(wanted.Crop);
        CropKind? fitting = Crops070.WildIn(field.Scene).Where(kind => CanPick(kind, hoe)).MaxBy(kind => kind.Level);
        string? other = fitting == null ? null : ItemName(fitting.Crop);
        // picking goes by the Planting level (GatheringRules.CanCollect), sowing by Botany Study (CannotSow)
        int need = 1 + (wanted.Level - 1) * Gameplay.Gathering.LevelsPerMaterialLevel, level = SkillLevel(PlantingSkill), cap = PlantLevelCap(hoe);
        if (level < need)
            return other == null
                ? $"To pick {plant} you need Planting level {need}; yours is {level}. Picking and sowing easier plants raises it."
                : $"To pick {plant} you need Planting level {need}; yours is {level}. You can pick {other} here.";
        return other == null
            ? $"Your {ItemLabel(hoe?.Name ?? "")} is good for plants up to level {cap}; {plant} is level {wanted.Level}. You need a better hoe."
            : $"Your {ItemLabel(hoe?.Name ?? "")} is good for plants up to level {cap}; {plant} is level {wanted.Level}. You need a better hoe. You can pick {other} here.";
    }
}
