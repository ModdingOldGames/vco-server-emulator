using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The articles one can win rather than buy, gather or make: from the pirates, flagships and bosses of the sea, from wreckage,
/// dungeon bosses, chests, the finds of our own rooms, festivals and the net. For the quest check (QuestCompletability), which
/// knew only the loot of land monsters and so held "Mystic Drawing" (85802) and "Return" (85803) for impossible. A ship counts
/// only when it sails in this world, a chest or boss only when its scene exists. The rolls themselves: ClientSession.
/// ReceiveSeaSpoils, OnTrafficSunk, RollDrifterFinds, RollFloorBossLoot, OpenTreasureChest, TakeFind.
/// </summary>
public static class DropSources
{
    public static IEnumerable<(string Item, string How)> Of(EmulatorSettings settings, GameData data)
        => Sea(settings, data).Concat(Wrecks(settings)).Concat(Dungeons(settings, data)).Concat(Festivals(data))
            .Concat(data.JewelExchange.Fishing.Where(f => f.Permille > 0).Select(f => (f.Item, "in the net")))
            .Where(source => source.Item1.Length > 0);

    /// <summary>The pirates that sail: battlefield flagships, instance fleets and bosses, the ships of the world maps and the
    /// pirates of each region's ranks (without a name of their own).</summary>
    private static IEnumerable<(string Name, int Rank, string Loot)> Pirates(SeaCombatData sea, GameData data)
    {
        foreach (SeaRegion region in sea.Regions)
            for (int rank = region.MinRank; rank <= region.MaxRank; rank++) yield return ("", rank, "");
        foreach (SeaBattlefield field in sea.Battlefields)
        {
            foreach (BattlefieldEntrance entrance in field.Entrances) yield return ("", entrance.Rank, "");
            if (field.Flagship is { } flag) yield return (flag.Name, flag.Rank, flag.Loot);
        }
        foreach (SeaInstance instance in sea.Instances.Where(i => data.Scenes.Exists(i.Scene) && data.Scenes.IsSea(i.Scene)))
        {
            foreach (SeaInstanceFleet fleet in instance.Fleets) yield return (fleet.Name, fleet.Rank, fleet.Loot);
            if (instance.Boss is { } boss) yield return (boss.Name, boss.Rank, boss.Loot);
        }
        foreach (WorldShipSpawn spawn in sea.WorldSpawns.Where(s => s.Points.Count > 0 || s.RoutePorts.Count > 0))
            foreach (int rank in spawn.Ranks) yield return (spawn.Name, rank, spawn.Loot);
    }

    private static IEnumerable<(string Item, string How)> Sea(EmulatorSettings settings, GameData data)
    {
        SeaCombatData sea = SeaContent.Load(settings);
        RecipeBook recipes = RecipeBook.For(settings);
        List<(string Name, int Rank, string Loot)> pirates = Pirates(sea, data).Distinct().ToList();
        foreach ((string name, int rank, string loot) in pirates)
        {
            string ship = name.Length > 0 ? name : $"{sea.RankOf(rank).Name} pirates";
            foreach (SeaLootDrop drop in sea.Loot.GetValueOrDefault(loot) ?? [])
                if (drop.ChancePercent > 0) yield return (drop.Item, "sunk ship " + ship);
            // RecipeBook.RollSeaDrawing: the lists of the ship's name and of its rank, a drawing some recipe needs
            foreach (DrawingDrop drop in recipes.DrawingDrops.Where(d => d.ChancePercent > 0 && (name.Length > 0 && d.Target == "ship:" + name || rank > 0 && d.Target == "rank:" + rank)))
                foreach (string drawing in drop.Drawings.Where(recipes.IsDrawing)) yield return (drawing, "sunk ship " + ship);
            foreach (string item in SeaSpoils.FindsOf(sea, rank, "Raiding").SelectMany(f => f.Items)) yield return (item, "sunk ship " + ship);
            if (rank > 0 && sea.MaterialPercent > 0) yield return (SeaSpoils.ClothOf(rank), "sunk ship " + ship);
        }
        if (!sea.Traffic.Enabled || sea.Traffic.DrawingPercent <= 0) yield break;
        foreach (SeaTrafficClass type in sea.Traffic.Classes.Where(c => c.CountDay + c.CountNight > 0))
        {
            var ranks = type.Tiers.Select(t => t.Rank).Concat(type.Bases.SelectMany(b => Enumerable.Range(b.MinRank, Math.Max(1, b.MaxRank - b.MinRank + 1))));
            foreach (string drawing in ranks.Distinct().SelectMany(SeaWorld.CaptainDrawings).Where(d => ItemCatalog.Find(d) != null))
                yield return (drawing, "sunk ship of the trade lanes");
        }
    }

    private static IEnumerable<(string Item, string How)> Wrecks(EmulatorSettings settings)
    {
        TreasureBook treasures = TreasureBook.For(settings);
        if (!treasures.Present) yield break;
        foreach (TreasureDrifter kind in treasures.Rules.Drifters.Where(k => k.PerScene + k.PerMap > 0))
        {
            if (kind.PieceChancePercent > 0) foreach (string piece in treasures.Rules.PieceItems) yield return (piece, "wreck " + kind.Name);
            if (kind.TelescopeChancePercent <= 0) continue;
            for (int level = 1; level <= Math.Clamp(kind.TelescopeMaxLevel, 0, 9); level++) yield return ($"IDName{4797 + level:D8}", "wreck " + kind.Name);
        }
    }

    private static IEnumerable<(string Item, string How)> Dungeons(EmulatorSettings settings, GameData data)
    {
        GameplayData gameplay = GameplayData.For(settings);
        foreach (InstanceDefinition instance in InstanceData.Load(settings, data.Scenes).Instances)
            foreach (LootDrop drop in instance.FloorBossLoot.Where(d => d.ChancePercent > 0)) yield return (drop.Item, "floor boss of " + instance.Name);
        foreach ((string table, int scene) in new[] { ("hurricane-6f-chest", data.Research070.Keys.ChestScene), ("maya-3f-chest", World.MayanRescueFloor) })
            if (data.Scenes.Exists(scene))
                foreach (LootDrop drop in (gameplay.LootTables.GetValueOrDefault(table) ?? []).Where(d => d.ChancePercent > 0)) yield return (drop.Item, "chest " + table);
        foreach (RoomEntry room in RoomCatalog.Load(settings).Entries)
            foreach (LootDrop find in room.Finds.Values.SelectMany(f => f.Items)) yield return (find.Item, "found in " + room.Name);
        PackAnimalCatalog packs = PackAnimalCatalog.For(settings);
        foreach (MonsterDefinition monster in data.Monsters.Values.Where(m => m.Hp > 0 && data.Scenes.Exists(m.Scene)))
        {
            if (packs.DropOf(monster) is { ChancePercent: > 0 } old)
                foreach (string piece in old.Items) yield return (piece, "loot " + monster.Name);
            if (gameplay.OutfitsOf(monster) is { ChancePercent: > 0 } outfits)
                foreach (string piece in outfits.Items) yield return (piece, "loot " + monster.Name);
        }
    }

    private static IEnumerable<(string Item, string How)> Festivals(GameData data)
    {
        foreach (GameEventDefinition festival in data.Events.Events)
        {
            foreach (EventTurnIn turnIn in festival.TurnIns)
                foreach (string item in turnIn.Items.Keys.Concat(turnIn.ItemsBySex.Values.SelectMany(s => s.Keys)).Concat(turnIn.RandomItem))
                    yield return (item, $"festival ({festival.Key})");
            foreach (string item in festival.KillDrops.Keys) yield return (item, $"festival ({festival.Key})");
            if (festival.GatherDrop is { Percent: > 0 } gathered) yield return (gathered.Item, $"festival ({festival.Key})");
            if (festival.Race is { } race) yield return (race.Item, $"festival ({festival.Key})");
        }
    }
}
