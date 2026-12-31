namespace VoyageCentury.Core.Persistence;

/// <summary>
/// Articles our data took for others, turned into the right one wherever a saved copy is read, one for one. "Sage": two 0.70
/// names read so in English, IDName00006670 (Chinese for a wise man, no plant) and the crop IDName00000255 (Chinese for the
/// herb, "Affine Cudweed" in English). The recipe of the Low-level Healing Potion names the herb
/// (window_template/makingitem.ini), ours asked for the wise man until 2026-12-24. "Cashmere", IDName00004417: Chinese for the
/// seeds of Fine Wool, a slot of the namelist and no article; goats dropped it beside Fine Wool until 2026-12-29.
/// </summary>
public static class MistakenArticles
{
    private static readonly Dictionary<string, (string Name, int Photo)> Right = new()
    {
        ["IDName00006670"] = ("IDName00000255", 110414), ["IDName00004417"] = ("IDName00000250", 190419),
    };

    public static string NameOf(string article) => article != null && Right.TryGetValue(article, out var right) ? right.Name : article!;

    /// <summary>The right article's picture for a saved copy that carries the mistaken one's.</summary>
    public static int PhotoOf(string article, int saved) => saved == WisePhoto && Right.Values.FirstOrDefault(r => r.Name == article) is { Photo: > 0 } right ? right.Photo : saved;

    /// <summary>The olive the generator gave the mistaken Sage for want of a picture.</summary>
    private const int WisePhoto = 170116;
}

public sealed class ItemStack
{
    private string _name = "";
    private int _photo;
    public string Name { get => _name; set => _name = MistakenArticles.NameOf(value); }
    public int Photo { get => MistakenArticles.PhotoOf(_name, _photo); set => _photo = value; }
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

    /// <summary>Clothes and arms bought from a merchant, found as spoils or given as a reward: a merchant pays the usual share of
    /// the price, however cheaply the article can be made (GameData.SellBackOf). A home-made piece never has it.</summary>
    public bool FullPrice { get; set; }

    /// <summary>Trade goods and high-level gear that dropped or came as a reward (FoundGoods): a Trader pays half for such goods, a shop
    /// a tenth for such gear, whoever holds them. Never set on what was bought or made, nor on anything from saves older than the mark.</summary>
    public bool Found { get; set; }

    /// <summary>A profession outfit got in exchange for another (ProfessionOutfits): a merchant pays at most what he paid for that one; 0 = as usual.</summary>
    public int SellsFor { get; set; }

    /// <summary>The pet a whistle holds (docs/pets.md): it travels with the whistle through trades, mail and storage.</summary>
    public PetRecord? Pet { get; set; }

    /// <summary>What treasure maps of this stack show while they are not carried (warehouse, mail, trade, stall, auction): the
    /// character keeps the records of the maps carried (CharacterRecord.TreasureMaps), so there this is null.</summary>
    public List<TreasureMapRecord>? Maps { get; set; }

    public ItemStack Clone() => new() { Name = Name, Photo = Photo, Amount = Amount, Cost = Cost, Wear = Wear, MaxLoss = MaxLoss, FullPrice = FullPrice, Found = Found, SellsFor = SellsFor, Bonus = Bonus == null ? null : new(Bonus), Pet = Pet?.Clone(), Maps = Maps == null ? null : [.. Maps] };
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
    /// <summary>The Profession Mentor has exchanged this captain's outfits of other professions (once, ClientSession.OutfitExchange).</summary>
    public bool OutfitsExchanged { get; set; }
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

public sealed partial class AccountRecord
{
    public List<CharacterRecord> Characters { get; set; } = [];
    /// <summary>Shared storage of the account: one box every character of the account opens at a banker (server feature).</summary>
    public Dictionary<int, ItemStack> SharedStorage { get; set; } = [];
}
