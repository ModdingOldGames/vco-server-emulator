using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Data;

/// <summary>What a consumed bag or ship chest makes larger.</summary>
public enum SlotUnlockKind { Bag, ShipChest }

/// <summary>An article that makes room when it is used: each one works once per character.</summary>
public sealed record SlotUnlock(string Key, SlotUnlockKind Kind, int Size, int Slots);

/// <summary>
/// How many slots a character has (OpenVCO feature, docs/guides/banking.md "Bag space"): the only place that knows it. The
/// three bag tabs start at 18 slots and end at the 36 cells the 0.70 bag window draws: +2 at vocation levels 30, 60, 90 and
/// 120, +2 for each of the three crafted bags, +2 for each of two quest rewards. The ship's Article page starts at 18 and
/// ends at 36: +6 for each of the three ship chests; those slots are the captain's, not the ship's. Everything a character
/// earned is kept in the record and only ever grows, so no reset, lost level or changed ship takes slots away.
/// </summary>
public static class BagSpace
{
    /// <summary>Vocation levels that each add <see cref="LevelSlots"/> slots to every bag tab.</summary>
    public static readonly int[] Levels = [30, 60, 90, 120];

    public const int LevelSlots = 2;

    /// <summary>Most slots per tab quests give in all (two rewards of 2).</summary>
    public const int QuestSlotsMax = 4;

    public static readonly SlotUnlock[] Unlocks =
    [
        new("OVR301", SlotUnlockKind.Bag, 1, 2),
        new("OVR302", SlotUnlockKind.Bag, 2, 2),
        new("OVR303", SlotUnlockKind.Bag, 3, 2),
        new("OVR311", SlotUnlockKind.ShipChest, 1, 6),
        new("OVR312", SlotUnlockKind.ShipChest, 2, 6),
        new("OVR313", SlotUnlockKind.ShipChest, 3, 6),
    ];

    private static readonly Dictionary<string, SlotUnlock> ByKey = Unlocks.ToDictionary(unlock => unlock.Key, StringComparer.Ordinal);

    public static SlotUnlock? Find(string item) => ByKey.GetValueOrDefault(item);

    /// <summary>Slots of each of the three bag tabs (Equipment, Articles, Items).</summary>
    public static int Capacity(CharacterRecord record)
        => Math.Min(ViewId.BagMaxSlots, ViewId.BagBaseSlots + LevelSlots * Levels.Count(level => record.BagLevel >= level)
            + UsedSlots(record, SlotUnlockKind.Bag) + Math.Min(QuestSlotsMax, record.BagQuests.Values.Sum()));

    /// <summary>Slots of the ship's Article page.</summary>
    public static int ShipCapacity(CharacterRecord record)
        => Math.Min(ViewId.ShipArticleMaxSlots, ViewId.ShipArticleBaseSlots + UsedSlots(record, SlotUnlockKind.ShipChest));

    /// <summary>Slots of any view the character keeps articles in.</summary>
    public static int Capacity(CharacterRecord record, int view) => view switch
    {
        ViewId.Equipped => ViewId.EquippedSlots,
        ViewId.Cargo => ViewId.CargoSlots,
        ViewId.ShipEquip => ViewId.ShipEquipSlots,
        ViewId.ShipArticle => ShipCapacity(record),
        _ => Capacity(record),
    };

    public static int Capacity(CharacterRecord record, SlotUnlockKind kind) => kind == SlotUnlockKind.Bag ? Capacity(record) : ShipCapacity(record);

    public static int Most(SlotUnlockKind kind) => kind == SlotUnlockKind.Bag ? ViewId.BagMaxSlots : ViewId.ShipArticleMaxSlots;

    public static bool Used(CharacterRecord record, SlotUnlock unlock) => record.SlotItemsUsed.Contains(unlock.Key);

    /// <summary>True when using the article would add slots for this character.</summary>
    public static bool Useful(CharacterRecord record, SlotUnlock unlock)
        => !Used(record, unlock) && Capacity(record, unlock.Kind) < Most(unlock.Kind);

    /// <summary>Marks the article as used; false (nothing changed) when this character used one before or has every slot.</summary>
    public static bool Use(CharacterRecord record, SlotUnlock unlock) => Useful(record, unlock) && record.SlotItemsUsed.Add(unlock.Key);

    /// <summary>Remembers the highest vocation level reached; true when that opened slots.</summary>
    public static bool NoteLevel(CharacterRecord record, int level)
    {
        if (level <= record.BagLevel) return false;
        int before = Capacity(record);
        record.BagLevel = level;
        return Capacity(record) > before;
    }

    /// <summary>A quest's bag slots, once per character and quest; true when that opened slots.</summary>
    public static bool GrantQuest(CharacterRecord record, int quest, int slots)
    {
        if (slots <= 0 || record.BagQuests.ContainsKey(quest)) return false;
        int before = Capacity(record);
        record.BagQuests[quest] = slots;
        return Capacity(record) > before;
    }

    private static int UsedSlots(CharacterRecord record, SlotUnlockKind kind)
        => Unlocks.Where(unlock => unlock.Kind == kind && Used(record, unlock)).Sum(unlock => unlock.Slots);
}
