using System.Globalization;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Articles a task asks for that only luck used to give (owner 2026-12-29): a treasure of one map among dozens, one drawing of a
/// captain's twelve. While the task is open and the article is missing, a new treasure map of its level or higher leads to the
/// treasure, once for each task, and the captain gives the drawing up more often. The offer and the Voyage Log say where to look.
/// </summary>
public sealed partial class ClientSession
{
    private static IEnumerable<(string Name, int Amount)> ArticlesOf(QuestDefinition quest)
    {
        foreach (QuestItem item in quest.Requires) yield return (item.Name, Math.Max(1, item.Amount));
        if (quest.Kind == QuestKind.Bring && quest.Item.Length > 0) yield return (quest.Item, Math.Max(1, quest.Count));
    }

    private IEnumerable<string> MissingArticles(QuestDefinition quest)
        => ArticlesOf(quest).Where(a => Owned(a.Name) < a.Amount).Select(a => a.Name).Distinct();

    private TreasureDefinition? TreasureOf(string item)
        => Treasures.Present && Treasures.Rules.WantedTreasurePercent > 0 && Treasures.ByKey.TryGetValue(item, out TreasureDefinition? treasure)
            && treasure.Spots.Any(Treasures.Spots.ContainsKey) ? treasure : null;

    /// <summary>The map of this level that leads to a treasure an open task still misses; null when there is none.</summary>
    public TreasureMapRecord? MapForTask(int level, int material, Random random)
    {
        var wanted = RecordedQuests().SelectMany(open => MissingArticles(open.Quest).Select(item => (open.Progress, Treasure: TreasureOf(item))))
            .Where(w => w.Treasure != null && w.Treasure.Level <= level && w.Progress.Mapped?.Contains(w.Treasure.Key) != true && Character.TreasureMaps.All(m => m.Treasure != w.Treasure.Key)) // not TreasureMaps: that one calls here for a map without a record
            .OrderByDescending(w => w.Treasure!.Level).FirstOrDefault();
        if (wanted.Treasure == null || random.Next(100) >= Treasures.Rules.WantedTreasurePercent) return null;
        (wanted.Progress.Mapped ??= []).Add(wanted.Treasure.Key);
        return TreasureBook.MapTo(wanted.Treasure, level, material, random);
    }

    /// <summary>The drawing a sunk ship's captain leaves, if any (RecipeBook.RollSeaDrawing).</summary>
    public string? RollCaptainsDrawing(SeaNpcDefinition definition, Random random)
    {
        var missing = RecordedQuests().SelectMany(open => MissingArticles(open.Quest)).ToHashSet();
        return Recipes.RollSeaDrawing(definition.Name, definition.Rank, SeaWorld.IsTraffic(definition), random, missing.Contains, Sea.Combat.QuestDrawingPercent);
    }

    /// <summary>Where the task's lucky finds are, for the offer and the Voyage Log.</summary>
    private IEnumerable<ObjectivePart> FindsFor(QuestDefinition quest)
    {
        QuestProgress? open = Character.Quests.FirstOrDefault(p => p.Id == quest.Id);
        List<string> missing = MissingArticles(quest).ToList();
        TreasureRules rules = Treasures.Rules;
        foreach (var level in missing.Select(TreasureOf).Where(t => t != null && open?.Mapped?.Contains(t.Key) != true).GroupBy(t => t!.Level).OrderBy(g => g.Key))
        {
            long cost = rules.Cost(rules.PiecesFor(level.Key)) + (level.Key > 1 ? rules.AuthenticateCost : 0);
            yield return Objective("While this task is open, a treasure map of level {0} or higher leads to {1}. {2} in Barcelona puts maps together, for about {3} silver each.",
                Named(level.Key.ToString(CultureInfo.InvariantCulture)), NamedList(level.Select(t => ItemName(t!.Key))), Person(Treasures.Npcs.Hunter), Named(Silver(cost)));
        }
        SeaWorld sea = Sea;
        foreach (string drawing in missing.Where(Recipes.IsDrawing))
        {
            List<string> ships = Recipes.DrawingDrops.Where(d => d.Target.StartsWith("ship:", StringComparison.Ordinal) && d.Drawings.Contains(drawing)).Select(d => d.Target[5..])
                .Where(name => sea.Combat.WorldSpawns.Any(s => s.Name == name) || sea.Data.Ships.Any(s => s.Name == name)).Distinct().ToList();
            if (ships.Count > 0 && sea.Combat.QuestDrawingPercent > 0)
                yield return Objective("While this task is open, {0} is found on {1} of 100 of these ships you sink: {2}.",
                    Named(ItemName(drawing)), Named(sea.Combat.QuestDrawingPercent.ToString(CultureInfo.InvariantCulture)), NamedList(ships));
        }
    }
}
