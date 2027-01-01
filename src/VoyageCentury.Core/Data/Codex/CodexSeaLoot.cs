using System.Globalization;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data.Codex;

/// <summary>What sunk ships give, by the rules of ClientSession.ReceiveSeaSpoils and OnTrafficSunk: the named loot tables of
/// flagships, lured pirates and sea bosses, and what every ship of a rank or a trade can carry.</summary>
public sealed partial class CodexBook
{
    /// <summary>One roll of a ship: with this chance it gives one of the articles.</summary>
    private sealed record ShipLoot(string Ship, int Rank, IReadOnlyList<string> OneOf, double Percent, int Min, int Max);

    private readonly SeaCombatData _sea;
    private readonly Dictionary<string, List<ShipLoot>> _shipLoot = new(StringComparer.Ordinal);

    private static string Percent(double percent) => percent.ToString(percent < 1 ? "0.##" : "0.#", CultureInfo.InvariantCulture) + "%";
    private static string Amount(int min, int max) => max > min ? min + "-" + max : min.ToString(CultureInfo.InvariantCulture);

    /// <summary>The drawing roll of a ship (RecipeBook.RollSeaDrawing): the lists of its name and its rank in turn until one gives.</summary>
    private IEnumerable<ShipLoot> SeaDrawings(string label, string ship, int rank, bool byRank)
    {
        double left = 1;
        foreach (DrawingDrop drop in _recipes.DrawingDrops)
        {
            if (drop.Target != "ship:" + ship && !(byRank && rank > 0 && drop.Target == "rank:" + rank)) continue;
            List<string> live = drop.Drawings.Where(_recipes.IsDrawing).ToList();
            if (live.Count == 0) continue;
            double chance = Math.Clamp(drop.ChancePercent, 0, 100);
            yield return new ShipLoot(label, rank, live, left * chance, 1, 1);
            left *= 1 - chance / 100;
        }
    }

    private IEnumerable<ShipLoot> NamedLoot(string ship, int rank, string table)
        => _sea.Loot.TryGetValue(table, out List<SeaLootDrop>? drops)
            ? drops.Where(d => d.Item.Length > 0).Select(d => new ShipLoot(ship, rank, [d.Item], Math.Clamp(d.ChancePercent, 0, 100), Math.Max(1, d.Amount), Math.Max(1, d.Amount)))
            : [];

    private ShipLoot RankCloth(string label, int rank) => new(label, rank, [SeaSpoils.ClothOf(rank)], _sea.MaterialPercent, 1, SeaSpoils.ClothMax);

    private IEnumerable<ShipLoot> RankFinds(string label, int rank, string kind)
        => SeaSpoils.FindsOf(_sea, rank, kind).Select(f => new ShipLoot(label, rank, f.Items, f.ChancePercent, f.Min, f.Max));

    /// <summary>What every raiding or armed pirate of a rank can give, whatever its name.</summary>
    private IEnumerable<ShipLoot> RankLoot(int rank)
    {
        string label = $"{_sea.RankOf(rank).Name} Raiding or Armed Ship";
        var both = SeaDrawings(label, "", rank, byRank: true).Prepend(RankCloth(label, rank)).Concat(RankFinds(label, rank, "Armed"));
        // what only the raiders have
        return SeaSpoils.ProvisionsOf(_sea, rank) is { } p
            ? both.Append(new ShipLoot($"{_sea.RankOf(rank).Name} Raiding Ship", rank, p.Items, p.ChancePercent, p.Min, p.Max)) : both;
    }

    /// <summary>All a named pirate can give: its own table, its cloth and the drawings of its name and rank.</summary>
    private IEnumerable<ShipLoot> AllOf(string ship, int rank, string table, string kind)
        => NamedLoot(ship, rank, table).Concat(SeaDrawings(ship, ship, rank, byRank: true)).Append(RankCloth(ship, rank)).Concat(RankFinds(ship, rank, kind));

    /// <summary>The named pirates that sail this world: battlefield flagships, instance ships, lured pirates and sea bosses.</summary>
    private IEnumerable<(string Name, int Rank, string Loot)> NamedPirates()
    {
        foreach (SeaBattlefield field in _battlefields)
            if (field.Flagship is { } flag) yield return (Name(flag.Name), flag.Rank, flag.Loot);
        if (_settings.SeaCombat.Instances)
            foreach (SeaInstance instance in _sea.Instances.Where(i => _data.Scenes.Exists(i.Scene) && _data.Scenes.IsSea(i.Scene)))
            {
                foreach (SeaInstanceFleet fleet in instance.Fleets.Where(f => f.Name.Length > 0)) yield return (fleet.Name, fleet.Rank, fleet.Loot);
                if (instance.Boss is { } boss) yield return (boss.Name, boss.Rank, boss.Loot);
            }
        if (!_settings.SeaCombat.Ai) yield break;
        foreach (WorldShipSpawn spawn in _sea.WorldSpawns)
        {
            if (spawn.Name.Length == 0 || spawn.Points.Count == 0 && spawn.RoutePorts.Count == 0) continue;
            if (_battlefields.Any(f => f.Replaces.Contains(spawn.Key, StringComparer.OrdinalIgnoreCase))) continue;
            yield return (spawn.Name, spawn.Ranks.FirstOrDefault(1), spawn.Loot);
        }
    }

    private void IndexShipLoot()
    {
        void Add(ShipLoot loot)
        {
            foreach (string item in loot.OneOf.Where(Shown)) Push(_shipLoot, item, loot with { OneOf = [item], Percent = loot.Percent / loot.OneOf.Count });
        }
        foreach ((string name, int rank, string table) in NamedPirates().Distinct())
            foreach (ShipLoot loot in NamedLoot(name, rank, table).Concat(SeaDrawings(name, name, rank, byRank: false))) Add(loot);
        foreach (PirateRank rank in _sea.Ranks)
        {
            foreach (ShipLoot loot in RankLoot(rank.Rank)) Add(loot);
            if (SeaSpoils.GoodsOf(_data, rank.Rank) is { Count: > 0 } goods && _sea.Kinds.Any(k => k.Cargo))
                Add(new ShipLoot($"{rank.Name} Smuggling Ship", rank.Rank, goods, 100, 1, SeaSpoils.GoodsMax));
        }
        IndexTraffic(Add);
    }

    /// <summary>The ships that sail between the ports (SeaWorld.Traffic): goods of their port and their captain's drawing.</summary>
    private void IndexTraffic(Action<ShipLoot> add)
    {
        SeaTrafficRules rules = _sea.Traffic;
        if (!_settings.SeaCombat.Ai || !rules.Enabled) return;
        static float Off(MarketPort a, float x, float z) => MathF.Sqrt((a.X - x) * (a.X - x) + (a.Z - z) * (a.Z - z));
        foreach (SeaTrafficClass type in rules.Classes.Where(c => c.CountDay + c.CountNight > 0))
        {
            if (type.Role == SeaWorld.RoleSmuggler)
            {
                foreach (SeaTrafficBase home in type.Bases)
                {
                    List<string> goods = _gameplay.Ports.Where(p => p.Map == home.Map).OrderBy(p => Off(p, home.X, home.Z)).Take(Math.Max(1, type.Neighbours))
                        .SelectMany(p => p.Produces.Keys).Distinct().ToList();
                    int low = Math.Max(1, home.MinRank), high = Math.Max(home.MinRank, home.MaxRank);
                    if (goods.Count > 0) add(new ShipLoot($"Smugglers of {home.Prefix}, at night", high, goods, 100, 1, high * Math.Max(1, type.CargoPerRank)));
                    for (int rank = low; rank <= high; rank++) CaptainDrawings($"Smugglers of {home.Prefix}, at night", rank, 1.0 / (high - low + 1));
                }
                continue;
            }
            foreach (SeaTrafficTier tier in type.Tiers)
            {
                // the drawing follows the pirate rung whose strength the ship has, as SeaWorld.LaunchTraffic sets its rank
                int rung = 1;
                while (rung < _sea.Ranks.Count && _sea.RankOf(rung + 1).Level <= tier.Rank) rung++;
                CaptainDrawings(tier.NameKey.Length > 0 && Name(tier.NameKey) is { Length: > 0 } name && name != tier.NameKey ? name : tier.Name, rung, 1);
            }
            if (!type.Cargo || type.Area.Length >= 3) continue;
            IEnumerable<MarketPort> origins = type.Lanes.Count > 0
                ? type.Lanes.Where(l => l.Count >= 2).Select(l => l.Take(2).Select(place => _gameplay.Ports.FirstOrDefault(p => p.Place == place)).ToArray())
                    .Where(l => l[0] != null && l[1] != null && l[0]!.Map == l[1]!.Map).SelectMany(l => l).Select(p => p!).Distinct()
                : _gameplay.Ports.Where(p => rules.Nations.ContainsKey(p.Place) && (type.Ports.Count == 0 || type.Ports.Contains(p.Place)));
            foreach (MarketPort port in origins)
            {
                List<SeaTrafficTier> tiers = type.Tiers.Where(t => t.Ports.Count == 0 || t.Ports.Contains(port.Place)).ToList();
                if (port.Produces.Count == 0 || tiers.Count == 0) continue;
                add(new ShipLoot(type.Lanes.Count > 0 ? $"Convoys from {port.Place}" : $"Merchant ships from {port.Place}", 0, port.Produces.Keys.ToList(), 100, 1,
                    tiers.Max(t => t.Rank) * Math.Max(1, type.CargoPerRank)));
            }
        }

        void CaptainDrawings(string ship, int rank, double share)
        {
            string[] drawings = SeaWorld.CaptainDrawings(rank).ToArray();
            foreach (string drawing in drawings.Where(d => ItemCatalog.Find(d) != null))
                add(new ShipLoot(ship, 0, [drawing], Math.Clamp(rules.DrawingPercent, 0, 100) * share / drawings.Length, 1, 1));
        }
    }

    // ---- the pages -----------------------------------------------------------------------------------------------

    /// <summary>"Looted from ships" of an item page; false when no ship carries it.</summary>
    private bool ShipLootOf(string key, List<CodexBlock> b)
    {
        if (!_shipLoot.TryGetValue(key, out List<ShipLoot>? ships)) return false;
        // two rolls of one ship for the same amount are one chance to the reader
        var rows = ships.GroupBy(s => (s.Ship, s.Rank, s.Min, s.Max)).Select(g => g.First() with { Percent = 100 * (1 - g.Select(s => s.Percent).Distinct().Aggregate(1.0, (left, p) => left * (1 - p / 100))) })
            .OrderByDescending(s => s.Percent).ThenBy(s => s.Rank).ThenBy(s => s.Ship, StringComparer.Ordinal).Select(s => new[]
        {
            _battlefields.FirstOrDefault(f => f.Flagship != null && Name(f.Flagship.Name) == s.Ship) is { } field ? LinkTo("scene", "bf-" + field.Key, s.Ship) : s.Ship,
            s.Rank > 0 ? s.Rank.ToString(CultureInfo.InvariantCulture) : "-", Percent(s.Percent), Amount(s.Min, s.Max),
        }).ToList();
        H(b, "Looted from ships");
        Table(b, ["Ship", "Pirate rank", "Chance", "Amount"], rows.Take(ListedMost));
        More(b, rows.Count, ListedMost);
        return true;
    }

    /// <summary>What the pirates of a place carry, ship by ship.</summary>
    private void PirateLoot(List<CodexBlock> b, IEnumerable<ShipLoot> loot)
    {
        var rows = loot.Select(l => (Loot: l, Items: l.OneOf.Where(ItemShown).ToList())).Where(l => l.Items.Count > 0).ToList();
        if (rows.Count == 0) return;
        H(b, "What the pirates carry");
        Table(b, ["Ship", "Item", "Chance", "Amount"], rows.Select(r => new[]
            { r.Loot.Ship, string.Join(" / ", r.Items.Select(ItemLink)), Percent(r.Loot.Percent), Amount(r.Loot.Min, r.Loot.Max) }));
        if (rows.Any(r => r.Items.Count > 1)) P(b, "Where several articles stand in one row, the ship gives one of them.");
        if (Treasures.Rules is { SeaPieceDropPercent: > 0 } rules && rules.PieceItems.Any(ItemShown))
            P(b, $"Every ship also has a treasure map piece aboard in {Percent(rules.SeaPieceDropPercent)} of cases: {string.Join(", ", rules.PieceItems.Where(ItemShown).Select(ItemLink))}.");
    }

    private void BattlefieldLoot(SeaBattlefield field, List<CodexBlock> b)
    {
        var ranks = field.Entrances.SelectMany(e => new[] { e.Rank, _sea.BattlefieldRules.OuterShips > 0 ? Math.Max(1, e.Rank - 1) : e.Rank }).Distinct().Order();
        IEnumerable<ShipLoot> flagship = field.Flagship is { } flag ? AllOf(Name(flag.Name), flag.Rank, flag.Loot, flag.Kind) : [];
        PirateLoot(b, flagship.Concat(ranks.SelectMany(RankLoot)));
    }

    private void SeaInstanceLoot(int scene, List<CodexBlock> b)
    {
        if (!_settings.SeaCombat.Instances) return;
        foreach (SeaInstance instance in _sea.Instances.Where(i => i.Scene == scene))
        {
            var ranks = instance.Fleets.Where(f => f.Name.Length == 0).Select(f => f.Rank).Distinct().Order();
            IEnumerable<ShipLoot> boss = instance.Boss is { } lord ? AllOf(lord.Name, lord.Rank, lord.Loot, lord.Kind) : [];
            PirateLoot(b, boss.Concat(instance.Fleets.Where(f => f.Name.Length > 0).SelectMany(f => AllOf(f.Name, f.Rank, f.Loot, f.Kind))).Concat(ranks.SelectMany(RankLoot)));
        }
    }
}
