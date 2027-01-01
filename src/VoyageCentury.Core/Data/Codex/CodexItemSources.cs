using System.Globalization;
using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Population;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data.Codex;

/// <summary>Every other way the server hands out an article: shipyards, treasure hunting, wrecks, events, instances, chests,
/// rewards, gifts, the field, the Split stunt. Each entry is one line under a heading of the item's page, made from the data
/// the server rolls with.</summary>
public sealed partial class CodexBook
{
    /// <summary>Lines of one list on a page; the rest is counted ("... and 12 more.").</summary>
    private const int ListedMost = 40;

    private const string AtShipyards = "Sold at shipyards", ByTreasure = "Treasure hunting", ByEvent = "Events", ByInstance = "Instances and chests",
        AsReward = "Rewards", AsGift = "Given to you", ByGrowing = "Grown", BySplitting = "From taking apart", ByTaming = "Tamed", ByExploring = "Found by exploring";

    private readonly Dictionary<string, List<(string Heading, string Text)>> _otherSources = new(StringComparer.Ordinal);

    private TreasureBook Treasures => TreasureBook.For(_settings);

    private static void More(List<CodexBlock> b, int count, int shown)
    {
        if (count > shown) P(b, $"... and {count - shown} more.");
    }

    /// <summary>A list, cut with the number of entries left out; returns how many there are.</summary>
    private static int Lines(List<CodexBlock> b, IEnumerable<string> lines, int most = ListedMost)
    {
        List<string> all = lines.ToList();
        foreach (string line in all.Take(most)) Li(b, line);
        More(b, all.Count, most);
        return all.Count;
    }

    /// <summary>Links in one line, cut with the number left out: "Bread, Fish (+3)".</summary>
    private static string Some(IEnumerable<string> links, int most)
    {
        List<string> all = links.ToList();
        return string.Join(", ", all.Take(most)) + (all.Count > most ? $" (+{all.Count - most})" : "");
    }

    private void Source(string item, string heading, string text)
    {
        if (item.Length == 0 || !Shown(item)) return;
        if (!_otherSources.TryGetValue(item, out var list)) _otherSources[item] = list = [];
        if (!list.Contains((heading, text))) list.Add((heading, text));
    }

    private bool OtherSourcesOf(string key, List<CodexBlock> b)
    {
        if (!_otherSources.TryGetValue(key, out var list)) return false;
        foreach (var group in list.GroupBy(s => s.Heading))
        {
            H(b, group.Key);
            Lines(b, group.Select(s => s.Text));
        }
        return true;
    }

    private void IndexOtherSources()
    {
        IndexShipyards();
        IndexTreasures();
        IndexEvents();
        IndexInstances();
        IndexGifts();
        IndexGrowing();
    }

    private void IndexShipyards()
    {
        SeaData sea = SeaNpcs.Load(_settings);
        var sold = new Dictionary<string, (int Price, List<ShipyardPort> Yards)>(StringComparer.Ordinal);
        void Sell(ShipyardPort yard, string item, int price)
        {
            if (!sold.TryGetValue(item, out var offer)) sold[item] = offer = (price, []);
            if (!offer.Yards.Contains(yard)) offer.Yards.Add(yard);
        }
        foreach (ShipyardPort yard in _gameplay.Shipyards)
        {
            foreach (CannonDefinition cannon in sea.Cannons.Where(c => c.SoldAt(yard.Place))) Sell(yard, cannon.Name, cannon.Price);
            foreach (string part in ClientSession.YardItemShelf(_data, yard.MaxTier).Concat(ClientSession.YardArmourShelf(_data, yard.MaxTier))) Sell(yard, part, _data.PriceOf(part));
            foreach (AmmunitionDefinition round in sea.Ammunition.Where(a => a.Sold && _data.Strings.ContainsKey(a.Name))) Sell(yard, round.Name, round.Price);
            foreach (SupplyDefinition supply in _ships.Supplies.Where(s => s.Sold)) Sell(yard, supply.Item, supply.Price);
        }
        foreach ((string item, (int price, List<ShipyardPort> yards)) in sold)
        {
            if (yards.Count == _gameplay.Shipyards.Count) { Source(item, AtShipyards, $"At every shipyard, for {N(price)} silver"); continue; }
            foreach (ShipyardPort yard in yards.OrderBy(y => y.Place, StringComparer.Ordinal))
                Source(item, AtShipyards, $"At the shipyard of {YardLink(yard)}, for {N(price)} silver");
        }
    }

    private string YardLink(ShipyardPort yard)
        => yard.Groups.FirstOrDefault() is > 0 and var group ? LinkTo("scene", (yard.Scenes.Count > 0 ? yard.Scenes[0] : group * 1000 + 2).ToString(CultureInfo.InvariantCulture), yard.Place) : yard.Place;

    private void IndexTreasures()
    {
        TreasureBook book = Treasures;
        if (!book.Present) return;
        TreasureRules rules = book.Rules;
        double kinds = Math.Max(1, rules.PieceItems.Count);
        foreach (string piece in rules.PieceItems)
        {
            if (rules.LandPieceDropPercent > 0)
                Source(piece, ByTreasure, $"On land creatures below level {rules.LandPieceHighLevel}: {Percent(rules.LandPieceDropPercent / kinds)}, on stronger ones {Percent(rules.LandPieceHighPercent / kinds)}; {rules.LandPieceAmount} at a time");
            foreach (TreasurePieceKinds own in rules.LandPieceKinds)
                Source(piece, ByTreasure, $"On {string.Join(", ", own.Names.Select(Name))}: {Percent(own.Percent / kinds)}; {rules.LandPieceAmount} at a time");
            if (rules.SeaPieceDropPercent > 0) Source(piece, ByTreasure, $"On any pirate or merchant ship you sink: {Percent(rules.SeaPieceDropPercent / kinds)} each");
            foreach (TreasureDrifter drifter in rules.Drifters)
                Source(piece, ByTreasure, $"Salvaged from {Name(drifter.Name)} at sea: {Percent(drifter.PieceChancePercent / kinds)}, {Amount(Math.Max(1, drifter.PiecesMin), Math.Max(drifter.PiecesMin, drifter.PiecesMax))} at a time");
            if (book.PieceSpots.Count > 0) Source(piece, ByTreasure, "At flashing places at sea: explore one for 1-3 pieces of one kind");
        }
        foreach (TreasureDrifter drifter in rules.Drifters)
            for (int level = 1; level <= Math.Clamp(drifter.TelescopeMaxLevel, 0, 9); level++)
                Source($"IDName{4797 + level:D8}", ByTreasure, $"Salvaged from {Name(drifter.Name)} at sea: {Percent(drifter.TelescopeChancePercent / (double)drifter.TelescopeMaxLevel)}");
        for (int i = 0; i < rules.MapItems.Count; i++)
            Source(rules.MapItems[i], ByTreasure, $"{NpcLink(book.Npcs.Hunter)} puts it together from {(i < rules.LevelThresholds.Count ? rules.LevelThresholds[i] : rules.MaxPieces)} or more treasure map pieces of one kind");
        foreach (TreasureDefinition treasure in book.Treasures)
            Source(treasure.Key, ByTreasure, $"Dug up with a treasure map of level {treasure.Level} or higher");
    }

    private void IndexEvents()
    {
        foreach (GameEventDefinition festival in _data.Events.Events)
        {
            foreach (EventTurnIn turnIn in festival.TurnIns)
            {
                if (festival.Npcs.FirstOrDefault(n => n.Key == turnIn.Npc) is not { Id: > 0 } keeper || !_data.Npcs.ContainsKey(keeper.Id)) continue;
                string at = NpcLink(keeper.Id) is { Length: > 0 } link ? link : keeper.Name;
                foreach (string item in turnIn.Items.Keys.Concat(turnIn.ItemsBySex.Values.SelectMany(s => s.Keys))) Source(item, ByEvent, $"During {festival.Title}: a reward from {at}");
                foreach (string item in turnIn.RandomItem) Source(item, ByEvent, $"During {festival.Title}: one of several rewards from {at}");
            }
            foreach (string item in festival.KillDrops.Keys)
                Source(item, ByEvent, $"During {festival.Title}: one of the {festival.KillDrops.Count} gifts its creatures leave ({Some(festival.Monsters.Where(m => m.Id > 0).Select(m => LinkTo("monster", m.Id.ToString(CultureInfo.InvariantCulture), m.Name)), 6)})");
            if (festival.GatherDrop is { } find) Source(find.Item, ByEvent, $"During {festival.Title}: {find.Percent}% of everything you gather or harvest");
            if (festival.Race is { Item.Length: > 0 } race) Source(race.Item, ByEvent, $"During {festival.Title}: for finishing the race");
        }
    }

    /// <summary>The boss of each instance floor whose instance adds loot of its own (ClientSession.RollFloorBossLoot).</summary>
    private IEnumerable<(InstanceDefinition Instance, MonsterDefinition Boss)> FloorBosses()
        => (_instances?.Instances ?? []).Where(i => i.FloorBossLoot.Count > 0)
            .SelectMany(i => i.Floors.Select(floor => (i, InstanceDirectory.BossOf(_data, floor)))).Where(f => f.Item2 != null).Select(f => (f.i, f.Item2!));

    private void IndexInstances()
    {
        foreach ((InstanceDefinition instance, MonsterDefinition boss) in FloorBosses())
            foreach (LootDrop drop in instance.FloorBossLoot)
                Source(drop.Item, ByInstance, $"On {LinkTo("monster", _monsterGroupOf.GetValueOrDefault(boss.Id, ""), Name(boss.Name))} in your own copy of the {Name(instance.Name)}: {drop.ChancePercent}% (alone: only the first boss you defeat)");
        void Chest(string table, int scene)
        {
            foreach (LootDrop drop in _gameplay.LootTables.GetValueOrDefault(table) ?? [])
                Source(drop.Item, ByInstance, $"In the chests of {SceneLink(scene)}: {drop.ChancePercent}%, {Amount(Math.Max(1, drop.Amount), Math.Max(drop.Amount, drop.AmountMax))} at a time");
        }
        KeyRule070 keys = _data.Research070.Keys;
        Chest("hurricane-6f-chest", keys.ChestScene);
        Chest("maya-3f-chest", World.MayanRescueFloor);
        Source(keys.ChestKey, ByInstance, $"In the chest at the entrance of {SceneLink(keys.ChestScene)}");
        foreach (NpcDefinition npc in _data.Npcs.Values.Where(n => NpcShown(n) && n.Extra.Any(o => o.Option == ClientSession.GraveKeyOption)))
            Source(keys.KeyItem, ByInstance, $"{NpcLink(npc.Id)} gives it for {keys.HeartsPerKey} x {ItemLink(keys.HeartItem)}");
        foreach (RoomEntry room in RoomCatalog.Load(_settings).Entries)
            foreach (LootDrop find in room.Finds.Values.SelectMany(f => f.Items)) Source(find.Item, ByInstance, InstanceDirectory.HasArticle(room.Name) ? $"To be found in {room.Name}" : $"To be found in the {room.Name}");
    }

    private void IndexGifts()
    {
        foreach (string item in _data.Items.StarterItems.Concat(_data.Items.StarterEquipment).Select(s => s.Name))
            Source(item, AsGift, StarterKit.SexOf(_data, item) switch
            {
                ItemSex.Male => "Every new male character starts with it",
                ItemSex.Female => "Every new female character starts with it",
                _ => "Every new character starts with it",
            });
        foreach (string item in new[] { StarterClothes.European, StarterClothes.Arabian }) Source(item, AsGift, "Every new character of that origin starts with it");
        foreach ((string skill, string tool) in _data.Rules.Skills.GrantedTools) Source(tool, AsGift, $"From the Skill Tutor who teaches you {SkillLink(skill)}, if you own none");
        foreach (string craft in _recipes.All.Select(r => r.Category).Distinct())
            if (_recipes.All.Where(r => r.Category == craft && r.Drawing.Length > 0).OrderBy(r => r.SkillLevel).ThenBy(r => r.Name, StringComparer.Ordinal).FirstOrDefault() is { } first)
                Source(first.Drawing, AsGift, $"From the Skill Tutor who teaches you {SkillLink(craft)}, if you own none");
        foreach (QuestDefinition q in _quests.Quests.Where(QuestShown))
        {
            foreach (QuestItem item in q.GiveItems) Source(item.Name, AsGift, $"Handed to you for the task {QuestLink(q.Id)}");
            if (q.Kind == QuestKind.Dig) Source(q.Item, ByTreasure, $"Dug up for the task {QuestLink(q.Id)}");
        }
        foreach (DiscoveryDefinition found in DiscoveryBook.For(_settings).ById.Values) Source(found.Item, ByExploring, $"With the discovery of {Name(found.Name)}");
        foreach (var (goal, _, _, gold) in ClientSession.Milestones.Where(m => m.Gold > 0))
            Source("DJ007069", AsReward, $"{gold} of them for {goal} exploration points in one region, from a port's authenticator of findings");
        Source(ExpeditionRules.Fish, ByExploring, "Landing parties sometimes bring some back");
        Source(ExpeditionRules.HighKit, ByExploring, $"{ExpeditionRules.RescueKits} of them when a landing party for a level 10 discovery rescues a chief");
        Source(ExpeditionRules.RescueGift, ByExploring, "When a landing party for a level 10 discovery rescues a chief");
        foreach (PetSpecies pet in _pets.Species) Source(pet.Whistle, ByTaming, $"Catch a wild {LinkTo("pet", pet.Key, Name(pet.Name))}: the whistle holds it");
    }

    private void IndexGrowing()
    {
        foreach (CropKind kind in Crops070.All)
        {
            Source(kind.Crop, ByGrowing, $"Sow {ItemLink(kind.Seed)} in a farming field and harvest: {Amount(ClientSession.HarvestCropsMin, Math.Max(ClientSession.HarvestCropsMin, ClientSession.HarvestCropsMax))} a plant");
            if (ClientSession.HarvestSeedsMax > 0)
                Source(kind.Seed, ByGrowing, $"A harvested plant gives {Amount(ClientSession.HarvestSeedsMin, Math.Max(ClientSession.HarvestSeedsMin, ClientSession.HarvestSeedsMax))} of its seeds back");
        }
        // Split (US_SEWING4): half of each material of an outfit or hat, the cloth of its level when it has no recipe
        string split = SkillLink("US_SEWING4");
        var made = _recipes.All.Where(r => RecordProgress.GearClass(r.Name) is 2 or 3).ToList();
        foreach (string material in made.SelectMany(r => r.Ingredients).Select(i => i.Name).Distinct())
            Source(material, BySplitting, $"{split} takes clothes and hats apart that are made of it, and gives back half");
        for (int level = 1; level <= 10; level++) Source(SeaSpoils.ClothOf(level), BySplitting, $"{split} takes clothes and hats of level {level} apart that nobody can make");
    }
}
