using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>
/// Progress on a saved character without a session, by the server's own rules (ClientSession.Skills/Inventory/Fleet):
/// skill levels and experience (ExperienceToNext, phase caps, the total-level cap), the bag, worn gear, the fleet, money.
/// Abstract bots change their CharacterRecord only through this class, so a promoted bot logs in with a record the
/// session code reads like any player's.
/// </summary>
public sealed class RecordProgress
{
    private readonly GameData _data;
    private readonly bool _v070;

    public RecordProgress(GameData data, bool v070)
    {
        _data = data;
        _v070 = v070;
    }

    public SkillRules Rules => _data.Rules.Skills;

    /// <summary>The ship catalogue (ship attribute experience needs the flagship's level); null = no ship experience.</summary>
    public ShipCatalogData? Yard { get; set; }

    /// <summary>The beginner ship's model (a character without a fleet gets one, as ClientSession.EnsureFleet).</summary>
    public int StarterShip { get; set; } = 2011001;

    public int SkillLevel(CharacterRecord record, string key)
    {
        int id = _data.Creation.Skills.IndexOf(key);
        if (id >= 0) return record.Skills.FirstOrDefault(skill => skill.Id == id)?.Level ?? 0;
        // a stunt as an item's NeedSkill (rams US_BUMP, hooks US_HOOK), as ClientSession.SkillLevel
        if (key.StartsWith("US_", StringComparison.Ordinal)) return record.UniqueSkills.FirstOrDefault(entry => entry.Key == key)?.Level ?? 0;
        return record.LearnedSkills.GetValueOrDefault(key);
    }

    public IEnumerable<string> SkillKeys(CharacterRecord record)
        => record.Skills.Where(skill => skill.Id >= 0 && skill.Id < _data.Creation.Skills.Count).Select(skill => _data.Creation.Skills[skill.Id])
            .Concat(record.LearnedSkills.Keys);

    public int TotalLevel(CharacterRecord record) => SkillKeys(record).Sum(key => SkillLevel(record, key));

    public int HighestLevel(CharacterRecord record) => SkillKeys(record).Select(key => SkillLevel(record, key)).DefaultIfEmpty(0).Max();

    public VocationRules Vocation => _data.Rules.Vocation;

    /// <summary>The vocation experience of a record, counted from its skills the first time (ClientSession.EnsureVocation).</summary>
    public long VocationExperience(CharacterRecord record)
    {
        if (record.VocationExp < 0)
            record.VocationExp = Vocation.Migrated(SkillKeys(record).Select(key => (SkillLevel(record, key), (long)record.SkillExperience.GetValueOrDefault(key))), Rules);
        return record.VocationExp;
    }

    /// <summary>The vocation (0.70 profession) level: quest, instance and arena gates (ClientSession.VocationLevel).</summary>
    public int VocationLevel(CharacterRecord record) => Vocation.LevelOf(VocationExperience(record));

    /// <summary>Adds vocation experience (ClientSession.GainVocationExperience without lines): levels gained.</summary>
    public int GainVocation(CharacterRecord record, long amount)
    {
        if (amount <= 0) return 0;
        int before = VocationLevel(record);
        BagSpace.NoteLevel(record, before);
        if (before >= Vocation.MaxLevel) return 0;
        record.VocationExp = Math.Min(Vocation.TotalAt(Vocation.MaxLevel), record.VocationExp + amount);
        int after = Vocation.LevelOf(record.VocationExp);
        BagSpace.NoteLevel(record, after);
        return after - before;
    }

    /// <summary>Experience of a quest reward key: "PROFESSION" = vocation, any other = that skill.</summary>
    public void GainQuestExperience(CharacterRecord record, string key, long amount)
    {
        if (key == "SHIP_MOVE") GainShipExperience(record, ShipAttribute.Move, amount);
        else if (key == "PROFESSION") GainVocation(record, amount);
        else GainExperience(record, key, amount);
    }

    public void SetSkillLevel(CharacterRecord record, string key, int level)
    {
        int id = _data.Creation.Skills.IndexOf(key);
        SkillEntry? entry = id >= 0 ? record.Skills.FirstOrDefault(skill => skill.Id == id) : null;
        if (entry != null) entry.Level = level;
        else if (id >= 0) record.Skills.Add(new SkillEntry { Id = id, Level = level });
        else record.LearnedSkills[key] = level;
    }

    public void Learn(CharacterRecord record, string key)
    {
        if (SkillLevel(record, key) > 0) return;
        SetSkillLevel(record, key, 1);
        if (Rules.GrantedStunts.TryGetValue(key, out string? stunt) && record.UniqueSkills.All(entry => entry.Key != stunt))
            record.UniqueSkills.Add(new UniqueSkillEntry { Key = stunt, Level = 1 });
        if (Rules.GrantedTools.TryGetValue(key, out string? tool)) AddItem(record, tool, 1);
    }

    public int Cap(CharacterRecord record, string key)
        => record.AdvancedSkills.Contains(key)
            ? _v070 ? Math.Max(Rules.PhaseTwoCap, _data.Research070.Patches.SkillCap) : Rules.PhaseTwoCap
            : Rules.PhaseOneCap;

    /// <summary>Adds experience to a skill (the session's GainSkillExperience without packets): levels gained.</summary>
    public int GainExperience(CharacterRecord record, string key, long amount, bool vocationShare = true)
    {
        int level = SkillLevel(record, key);
        if (amount <= 0 || level <= 0) return 0;
        VocationExperience(record);
        // the flagship learns with its captain (ClientSession.GainSkillExperience): a share of Sea Battle -> Military
        // Equipment, a share of Eloquence -> Structure
        if (key == "SKILL_SEABATTLE") GainShipExperience(record, ShipAttribute.Fight, amount * Rules.MilitarySharePercent / 100);
        if (key == "SKILL_SPEECHCRAFT") GainShipExperience(record, ShipAttribute.Load, amount * Rules.StructureSharePercent / 100);
        int cap = Cap(record, key);
        if (level >= cap) return 0;
        // the vocation learns with the skill, as for a player (ClientSession.ShareSkillExperience)
        if (vocationShare) GainVocation(record, Vocation.SkillShare(key, record.PaidRoute, amount));
        long experience = record.SkillExperience.GetValueOrDefault(key) + amount;
        int gained = 0;
        while (level < cap && experience >= Rules.ExperienceToNext(level))
        {
            experience -= Rules.ExperienceToNext(level);
            level++;
            gained++;
        }
        if (level >= cap) experience = 0;
        record.SkillExperience[key] = (int)Math.Min(int.MaxValue, experience);
        if (gained == 0) return 0;
        SetSkillLevel(record, key, level);
        // The total-level cap lowers the lowest other skill (KeepTotalSkillCap).
        while (Rules.TotalLevelCap > 0 && TotalLevel(record) > Rules.TotalLevelCap)
        {
            string? lowest = SkillKeys(record).Where(other => other != key && SkillLevel(record, other) > 1).MinBy(other => SkillLevel(record, other));
            if (lowest == null) break;
            SetSkillLevel(record, lowest, SkillLevel(record, lowest) - 1);
            record.SkillExperience.Remove(lowest);
        }
        return gained;
    }

    /// <summary>The fighting skill: the worn weapon's, else the best battle skill.</summary>
    public string FightSkill(CharacterRecord record)
    {
        if (record.Bags != null && record.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn))
            if (ClientSession.MainWeapon(worn) is { } item && ItemCatalog.Number(item.Name, "Kind") is >= 5 and <= 8 && ItemCatalog.Text(item.Name, "NeedSkill") is { Length: > 0 } skill)
                return skill;
        return new[] { "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT" }.Where(key => SkillLevel(record, key) > 0)
            .OrderByDescending(key => SkillLevel(record, key)).FirstOrDefault() ?? "SKILL_HAND";
    }

    /// <summary>What a worn copy gives: the article's value and the copy's own points, as ClientSession.WornSum counts them.</summary>
    private static int Worth(ItemStack item, string stat) => ItemCatalog.Number(item.Name, stat) + (item.Bonus?.GetValueOrDefault(stat) ?? 0);

    /// <summary>Attack of the worn weapon (0 bare-handed).</summary>
    public int WeaponAttack(CharacterRecord record)
        => record.Bags != null && record.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)
            ? worn.Where(pair => pair.Key != ViewId.OffHandSlot && ItemCatalog.Number(pair.Value.Name, "Kind") is >= 5 and <= 8).Select(pair => Worth(pair.Value, "AddAT")).DefaultIfEmpty(0).Max()
            : 0;

    /// <summary>The worn articles' AddDF (ClientSession.ComputeStats' WornSum("AddDF")).</summary>
    public int WornDefence(CharacterRecord record)
        => record.Bags != null && record.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)
            ? ClientSession.StatGear(worn).Sum(item => Worth(item, "AddDF"))
            : 0;

    public string? WornWeapon(CharacterRecord record)
        => record.Bags != null && record.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)
            ? worn.Where(pair => pair.Key != ViewId.OffHandSlot && ItemCatalog.Number(pair.Value.Name, "Kind") is >= 5 and <= 8).OrderBy(pair => pair.Key).FirstOrDefault().Value?.Name
            : null;

    /// <summary>Gear class of a wearable as ClientSession.MoveGear sorts it: 1 weapon hand (weapons and gathering tools),
    /// 2 clothes, 3 hat (0 other).</summary>
    public static int GearClass(string item) => ItemCatalog.Number(item, "Kind") switch
    {
        >= 5 and <= 8 => 1,
        _ when ClientSession.GatheringTool(item) || ClientSession.HandCraftTool(item) => 1,
        3 => 2,
        4 => 3,
        _ => 0,
    };

    /// <summary>Defence (AddDF) of the worn article of a gear class, 0 when none is worn.</summary>
    public int WornDefence(CharacterRecord record, int gearClass)
        => record.Bags != null && record.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)
            ? worn.Values.Where(item => GearClass(item.Name) == gearClass).Select(item => Worth(item, "AddDF")).DefaultIfEmpty(0).Max()
            : 0;

    /// <summary>
    /// Wears an article in its gear-class slot (ClientSession.MoveGear: the slot already holding that class, else the slot
    /// numbered as the class). Whatever it replaces, and any other article of the same class worn elsewhere, comes off and
    /// is returned (the caller sells it: bots do not hoard old gear in the bag).
    /// </summary>
    public List<string> Wear(CharacterRecord record, string item) => Wear(record, item, null);

    /// <summary>Wears &lt;paramref name="item"/&gt;, keeping the crafted bonus and wear of &lt;paramref name="copy"/&gt; (null: a plain copy).</summary>
    public List<string> Wear(CharacterRecord record, string item, ItemStack? copy)
    {
        EnsureBags(record);
        Dictionary<int, ItemStack> worn = record.Bags![ViewId.Equipped];
        int gear = GearClass(item);
        var removed = new List<string>();
        // what the off hand holds stays beside a new blade it may be paired with
        foreach (int slot in worn.Where(pair => gear != 0 && GearClass(pair.Value.Name) == gear && !(pair.Key == ViewId.OffHandSlot && MayHoldPair(record, item, pair.Value.Name)))
            .Select(pair => pair.Key).ToList())
        {
            removed.Add(worn[slot].Name);
            worn.Remove(slot);
        }
        int cell = Sessions.ClientSession.WearCell(worn, item);
        if (cell != 0 && Sessions.ClientSession.MovesAside(worn, item) && worn.Remove(Sessions.ClientSession.BadgeSlot, out ItemStack? aside))
            worn[Sessions.ClientSession.SecondBadgeSlot] = aside;
        int target = gear != 0 ? gear
            : cell != 0 ? cell
            : Enumerable.Range(4, Math.Max(0, ViewId.EquippedSlots - 3)).FirstOrDefault(s => !worn.ContainsKey(s) && !Sessions.ClientSession.AccessoryCell(s) && s != ViewId.OffHandSlot);
        if (target == 0) return removed;
        if (worn.Remove(target, out ItemStack? displaced)) removed.Add(displaced.Name);
        worn[target] = new ItemStack { Name = item, Photo = _data.PhotoOf(item), Amount = 1, Bonus = copy?.Bonus == null ? null : new(copy.Bonus), Wear = copy?.Wear ?? 0, MaxLoss = copy?.MaxLoss ?? 0, Found = copy?.Found == true };
        return removed;
    }

    /// <summary>These two may be worn as a pair, and the record has both skills at the level a pair asks for.</summary>
    public bool MayHoldPair(CharacterRecord record, string main, string off)
        => ClientSession.MayPair(main, off) && SkillLevel(record, ItemCatalog.Text(main, "NeedSkill")) >= _data.Rules.Combat.OffHandSkillLevel
            && SkillLevel(record, ItemCatalog.Text(off, "NeedSkill")) >= _data.Rules.Combat.OffHandSkillLevel;

    /// <summary>Puts a one-handed weapon into the off hand beside the worn one, as ClientSession.MoveGear does for a player.
    /// False when the two are no pair or a skill is too low; <paramref name="removed"/> is what it replaces.</summary>
    public bool WearOffHand(CharacterRecord record, string item, ItemStack? copy, out string? removed)
    {
        removed = null;
        EnsureBags(record);
        Dictionary<int, ItemStack> worn = record.Bags![ViewId.Equipped];
        if (ClientSession.MainWeapon(worn) is not { } main || !MayHoldPair(record, main.Name, item)) return false;
        if (worn.Remove(ViewId.OffHandSlot, out ItemStack? before)) removed = before.Name;
        worn[ViewId.OffHandSlot] = new ItemStack { Name = item, Photo = _data.PhotoOf(item), Amount = 1, Bonus = copy?.Bonus == null ? null : new(copy.Bonus), Wear = copy?.Wear ?? 0, MaxLoss = copy?.MaxLoss ?? 0 };
        return true;
    }

    /// <summary>Puts one copy with a crafted bonus or wear into a slot of its own (it never stacks onto a plain one); a plain
    /// copy goes the usual way (&lt;see cref="AddItem"/&gt;). False when the bag is full.</summary>
    public bool AddCopy(CharacterRecord record, ItemStack copy)
    {
        if (!Economy.ItemQuality.Distinct(copy)) return AddItem(record, copy.Name, copy.Amount, copy.Found);
        EnsureBags(record);
        int free = Enumerable.Range(1, BagSpace.Capacity(record)).FirstOrDefault(slot => !record.Items!.ContainsKey(slot));
        if (free == 0) return false;
        ItemStack stored = copy.Clone();
        if (stored.Photo == 0) stored.Photo = _data.PhotoOf(stored.Name);
        record.Items![free] = stored;
        return true;
    }

    public void EnsureBags(CharacterRecord record)
    {
        record.Items ??= [];
        record.Bags ??= [];
        foreach (int view in new[] { ViewId.BagEquip, ViewId.BagArticle, ViewId.Equipped, ViewId.ShipArticle, ViewId.Cargo })
            record.Bags.TryAdd(view, []);
        if (record.Items.Values.Any(s => s.Name == ClientSession.ProvisionItem)) ClientSession.StowProvisions(record);
    }

    /// <summary>A trade good (item type 14): in the ship's hold when bought, in the bag when found (as a player's).</summary>
    public static bool IsGoods(string item) => ItemCatalog.Number(item, "ItemType") == Protocol.Packets.SeaPackets.ItemTypeGoods;

    /// <summary>Weight of the goods in the hold (the hold's own Loading Capacity rule, ClientSession.ShipHold).</summary>
    public static float HoldWeight(CharacterRecord record)
        => (record.Bags?.GetValueOrDefault(ViewId.Cargo)?.Values ?? Enumerable.Empty<ItemStack>()).Sum(Weight);

    private Dictionary<int, ItemStack> ItemSlots(CharacterRecord record, string item)
    {
        EnsureBags(record);
        return item == ClientSession.ProvisionItem ? record.Bags![ViewId.ShipArticle] : record.Items!;
    }

    public int Count(CharacterRecord record, string item)
    {
        int count = record.Items?.Values.Where(stack => stack.Name == item).Sum(stack => stack.Amount) ?? 0;
        if (item == ClientSession.ProvisionItem && record.Bags?.GetValueOrDefault(ViewId.ShipArticle) is { } supply)
            count += supply.Values.Where(s => s.Name == item).Sum(s => s.Amount);
        if (IsGoods(item) && record.Bags?.GetValueOrDefault(ViewId.Cargo) is { } hold)
            count += hold.Values.Where(s => s.Name == item).Sum(s => s.Amount);
        return count;
    }

    public int FreeSlots(CharacterRecord record) => BagSpace.Capacity(record) - (record.Items?.Count ?? 0);

    /// <summary>Puts items in the bag (stacks onto the same article, else a free slot); false when the bag is full.
    /// <paramref name="found"/>: ItemStack.Found of the pieces; left out, a bot's Wool or Hide counts as found (FoundGoods),
    /// but not its high-level gear, which it may have made or bought.</summary>
    public bool AddItem(CharacterRecord record, string item, int amount, bool? found = null)
    {
        bool mark = found ?? FoundGoods.Is(item) && !FoundGoods.IsGear(item);
        var slots = ItemSlots(record, item);
        ItemStack? stack = slots.Values.FirstOrDefault(s => Economy.ItemQuality.TakesMore(s, item, mark));
        if (stack != null)
        {
            stack.Amount += amount;
            return true;
        }
        int capacity = ReferenceEquals(slots, record.Items) ? BagSpace.Capacity(record)
            : ReferenceEquals(slots, record.Bags!.GetValueOrDefault(ViewId.ShipArticle)) ? BagSpace.ShipCapacity(record) : BagSpace.Capacity(record);
        int free = Enumerable.Range(1, capacity).FirstOrDefault(slot => !slots.ContainsKey(slot));
        if (free == 0) return false;
        slots[free] = new ItemStack { Name = item, Photo = _data.PhotoOf(item), Amount = amount, Found = mark };
        return true;
    }

    /// <summary>Uses every bag and ship chest carried that still adds slots for this character (ClientSession.TryUseSlotUnlock):
    /// one of each size, for good. Returns what was used; the others stay to be sold.</summary>
    public List<string> UseSlotItems(CharacterRecord record)
    {
        var used = new List<string>();
        foreach (SlotUnlock unlock in BagSpace.Unlocks)
        {
            if (Count(record, unlock.Key) == 0 || !BagSpace.Use(record, unlock)) continue;
            RemoveItem(record, unlock.Key, 1);
            used.Add(unlock.Key);
        }
        return used;
    }

    /// <summary>Weight carried, as ClientSession.RefreshLoad counts it: the bag and every bag view but the ship's hold.</summary>
    public float Load(CharacterRecord record)
        => (record.Items?.Values ?? Enumerable.Empty<ItemStack>()).Where(s => s.Name != ClientSession.ProvisionItem).Sum(CarriedWeight)
           + (record.Bags?.Where(pair => pair.Key is not (ViewId.ShipEquip or ViewId.ShipArticle or ViewId.Cargo)).SelectMany(pair => pair.Value.Values) ?? Enumerable.Empty<ItemStack>()).Sum(CarriedWeight);

    /// <summary>Most a character carries and still runs (ClientSession.RefreshLoad): base load, the load stunts, worn AddMaxLoad.</summary>
    public float LoadMax(CharacterRecord record)
    {
        int stunts = record.UniqueSkills.Where(entry => ClientSession.LoadStunts.Contains(entry.Key)).Sum(entry => entry.Level);
        int worn = record.Bags != null && record.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? gear)
            ? ClientSession.StatGear(gear).Sum(item => ItemCatalog.Number(item.Name, "AddMaxLoad")) : 0;
        return _data.Rules.Character.BaseLoad + _data.Rules.Character.LoadPerPracticeStuntLevel * stunts + worn;
    }

    public static float Weight(ItemStack item) => ItemCatalog.Weight(item.Name) * item.Amount;

    /// <summary>What a stack weighs in the bag (trade goods as single finds, ItemCatalog.CarriedWeight).</summary>
    public static float CarriedWeight(ItemStack item) => ItemCatalog.CarriedWeight(item.Name) * item.Amount;

    /// <summary>Moves a bag stack into the character's warehouse (onto the same article, else a free slot), within its slots
    /// and load; false when it does not fit.</summary>
    public bool Store(CharacterRecord record, int bagSlot)
    {
        if (record.Items == null || !record.Items.TryGetValue(bagSlot, out ItemStack? stack)) return false;
        record.Warehouse ??= [];
        float stored = record.Warehouse.Values.Sum(CarriedWeight);
        if (stored + CarriedWeight(stack) > _data.Rules.Economy.WarehouseLoad + record.WarehouseLoad) return false;
        if (record.Warehouse.Values.FirstOrDefault(s => s.Name == stack.Name && s.Found == stack.Found) is { } same) same.Amount += stack.Amount;
        else
        {
            int Free() => Enumerable.Range(1, WarehouseSpace.Slots(record, _data.Rules.Economy)).FirstOrDefault(slot => !record.Warehouse.ContainsKey(slot));
            int free = Free();
            if (free == 0 && WarehouseSpace.BotBuys(record, _data.Rules.Economy)) free = Free();
            if (free == 0) return false;
            record.Warehouse[free] = stack;
        }
        record.Items.Remove(bagSlot);
        return true;
    }

    public int RemoveItem(CharacterRecord record, string item, int amount)
    {
        var slots = ItemSlots(record, item);
        int taken = 0;
        foreach ((int slot, ItemStack stack) in slots.Where(pair => pair.Value.Name == item).OrderBy(pair => pair.Key).ToList())
        {
            int take = Math.Min(stack.Amount, amount - taken);
            stack.Amount -= take;
            taken += take;
            if (stack.Amount <= 0) slots.Remove(slot);
            if (taken >= amount) break;
        }
        // goods an older record still has in the hold
        if (taken < amount && IsGoods(item) && record.Bags?.GetValueOrDefault(ViewId.Cargo) is { } hold && !ReferenceEquals(slots, hold))
            foreach ((int slot, ItemStack stack) in hold.Where(pair => pair.Value.Name == item).OrderBy(pair => pair.Key).ToList())
            {
                int take = Math.Min(stack.Amount, amount - taken);
                stack.Amount -= take;
                taken += take;
                if (stack.Amount <= 0) hold.Remove(slot);
                if (taken >= amount) break;
            }
        return taken;
    }

    public void AddMoney(CharacterRecord record, long amount)
    {
        if (record.Money < 0) record.Money = 0;
        record.Money = (int)Math.Clamp(record.Money + amount, 0, _data.Rules.Economy.SilverCap);
    }

    /// <summary>
    /// Ship attribute experience on the flagship (ClientSession.GainShipExperience without packets): up to
    /// ShipRebuildRules.AttributeCap of the ship's level. True when a level was gained.
    /// </summary>
    public bool GainShipExperience(CharacterRecord record, ShipAttribute attribute, long amount)
    {
        if (Yard == null || amount <= 0) return false;
        OwnedShip owned = ActiveShip(record, StarterShip, Yard.Rules.Port);
        int tier = Yard.Find(owned.Model)?.Tier ?? 0;
        bool raised = ShipRebuildRules.GainExperience(owned, attribute, amount, ShipRebuildRules.AttributeCap(Yard.Rules, tier), Rules);
        // mended by the level, as for a player (ClientSession.MendShipOnLevel); a wreck (hull 1) stays one
        if (raised && attribute == ShipAttribute.Fight && Rules.MilitaryLevelMendsShip && record.ShipHull is < 0 or > 1) (record.ShipHull, record.ShipSail) = (-1, -1);
        return raised;
    }

    /// <summary>A simulated captain's new flagship. At <paramref name="most"/> ships (FleetRules.BotFleetMax) the oldest docked one
    /// goes, so the harbours stay as full as they were.</summary>
    public static void AddFlagship(CharacterRecord record, OwnedShip ship, int most)
    {
        record.Fleet ??= [];
        while (record.Fleet.Count >= Math.Max(1, most))
        {
            int drop = Enumerable.Range(0, record.Fleet.Count).FirstOrDefault(i => i != record.ActiveShip);
            record.Fleet.RemoveAt(drop);
            if (record.ActiveShip > drop) record.ActiveShip--;
        }
        record.Fleet.Add(ship);
        record.ActiveShip = record.Fleet.Count - 1;
    }

    public OwnedShip ActiveShip(CharacterRecord record, int starterModel, string port)
    {
        if (record.Fleet is not { Count: > 0 })
        {
            record.Fleet = [new OwnedShip { Model = starterModel, Port = port, GiftTier = 0 }];
            record.ActiveShip = 0;
        }
        if (record.ActiveShip < 0 || record.ActiveShip >= record.Fleet.Count) record.ActiveShip = 0;
        return record.Fleet[record.ActiveShip];
    }
}
