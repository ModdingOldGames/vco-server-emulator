namespace VoyageCentury.Core.Persistence;

public sealed class ItemStack
{
    public string Name { get; set; } = "";
    public int Photo { get; set; }
    public int Amount { get; set; } = 1;
    public int Cost { get; set; }
    /// <summary>
    /// Durability points this copy has lost: its DFG is DFGMax - Wear (0 = as new, so a bought, looted or crafted copy starts
    /// at full DFGMax). In 0.70 every piece of gear carries its own DFG, so a spare copy is not worn by the one in use and a
    /// repair mends only the copy repaired [RE: per-item DFG in the item view].
    /// </summary>
    public int Wear { get; set; }

    /// <summary>DFGMax points this copy lost for good to NPC repairs (FleetRules.RepairMaxLossPercent).</summary>
    public int MaxLoss { get; set; }

    /// <summary>Points a crafter's skill added to this copy (crafted gear: "AddAT" on weapons, "AddDF" on clothes and hats),
    /// on top of the catalogue's values; null for an ordinary copy.</summary>
    public Dictionary<string, int>? Bonus { get; set; }

    /// <summary>The pet a whistle holds (docs/pets.md): it travels with the whistle through trades, mail and storage.</summary>
    public PetRecord? Pet { get; set; }

    public ItemStack Clone() => new() { Name = Name, Photo = Photo, Amount = Amount, Cost = Cost, Wear = Wear, MaxLoss = MaxLoss, Bonus = Bonus == null ? null : new(Bonus), Pet = Pet?.Clone() };
}

public sealed class ShortcutEntry
{
    public int Kind { get; set; }
    public string Name { get; set; } = "";
}

public sealed class SkillEntry
{
    public int Id { get; set; }
    public int Level { get; set; } = 1;
}

public sealed partial class CharacterRecord
{
    public string Name { get; set; } = "Player";
    public int Role { get; set; } = 3001001;
    public int Face { get; set; } = 3101001;
    public int Body { get; set; } = 3401001;
    /// <summary>Character pack id the OpenVCO client draws this character with when the pack is installed there ("" = the
    /// native look). Packs are separate client downloads; the server knows none of them (docs/models.md section 9).</summary>
    public string CharModel { get; set; } = "";
    public int Hair { get; set; }
    public int HairColor { get; set; }
    public int City { get; set; }
    public int ShortcutPage { get; set; }
    public List<string> Titles { get; set; } = [];
    public int Sailors { get; set; } = 10;
    public int Money { get; set; } = -1;
    public int Bank { get; set; }
    public int Reputation { get; set; }
    public int Amity { get; set; }
    public int Rank { get; set; }
    public int WarehouseLoad { get; set; }
    public int LastPort { get; set; }
    public int RulesVersion { get; set; }
    public int Scene { get; set; }
    public float[]? Position { get; set; }
    public string Title { get; set; } = "";
    public List<SkillEntry> Skills { get; set; } = [];
    public Dictionary<int, ItemStack>? Items { get; set; }
    public Dictionary<int, Dictionary<int, ItemStack>>? Bags { get; set; }
    public Dictionary<int, ShortcutEntry> Shortcuts { get; set; } = [];
    /// <summary>
    /// The F1-F12 bar used while the player is at sea (offshore, sea battles, the high seas): its own layout, swapped in
    /// when the player sails off and out again ashore (ClientSession.ShownShortcuts). null only in older saves, which
    /// ClientSession.EnsureHotbars splits at login (CharacterRecord.HotbarVersion). Source: tester's memory of the original (Soldier96, rc6
    /// feedback 2026-12-15: "if u go into sea battle, the skill tab should switch to the sea mode skills").
    /// </summary>
    public Dictionary<int, ShortcutEntry>? SeaShortcuts { get; set; }
    public SortedSet<string> Friends { get; set; } = [];
    public SortedSet<string> Blacklist { get; set; } = [];
}

public sealed class AccountRecord
{
    public List<CharacterRecord> Characters { get; set; } = [];
    /// <summary>Shared storage of the account: one box every character of the account opens at a banker (server feature).</summary>
    public Dictionary<int, ItemStack> SharedStorage { get; set; } = [];
}
