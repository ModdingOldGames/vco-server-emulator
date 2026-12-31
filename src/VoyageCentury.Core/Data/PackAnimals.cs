using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Economy;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data;

/// <summary>An animal a Stable Keeper sells: what it carries without packs, and the best sewn grade of pack it can wear.</summary>
public sealed class PackAnimal
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public int Price { get; set; }
    /// <summary>The level any one skill of the buyer must have.</summary>
    public int Skill { get; set; }
    public int Slots { get; set; }
    public int Load { get; set; }
    public int MaxGrade { get; set; }
}

/// <summary>An article a pack animal wears.</summary>
public sealed class PackPiece
{
    /// <summary>The grade of the found pieces: every animal wears them.</summary>
    public const int FoundGrade = 4;

    public string Key { get; set; } = "";
    /// <summary>1 saddle, 2 side packs, 3 top roll.</summary>
    public int Place { get; set; }
    /// <summary>1 Simple, 2 Sturdy, 3 Caravan, 4 Old Drover's.</summary>
    public int Grade { get; set; }
    public int Slots { get; set; }
    public int Load { get; set; }
    /// <summary>On the Stable Keeper's shelf.</summary>
    public bool Sold { get; set; }
}

public sealed class StableKeeper
{
    public int Id { get; set; }
    public string City { get; set; } = "";
    public int Scene { get; set; }
    public int Model { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
}

/// <summary>One roll a kill, and then one of <see cref="Items"/>.</summary>
public sealed class PackDrop
{
    public int Scene { get; set; }
    public string Monster { get; set; } = "";
    public int ChancePercent { get; set; }
    public List<string> Items { get; set; } = [];
}

/// <summary>
/// The pack animals (docs/design/packanimal.md; data/game/pack-animals.json): the animals, their packs, the Stable Keepers and
/// the finds, and the one place that knows how much an animal carries and what may lie on it. Shared by the players' sessions
/// and the bots that only exist as records. All of it is ours: neither 0.70 nor BBO has pack animals.
/// </summary>
public sealed class PackAnimalCatalog
{
    public const int Saddle = 1, SidePacks = 2, TopRoll = 3;
    public const string LentAnimal = "donkey";
    /// <summary>What a lent donkey is seen to carry where its captain has put on nothing of his own: looks only, no slots and no load.</summary>
    public const int LentLook = 1;
    private static readonly Dictionary<string, PackAnimalCatalog> Loaded = [];
    private static readonly object Gate = new();

    public List<PackAnimal> Animals { get; private init; } = [];
    public List<PackPiece> Packs { get; private init; } = [];
    public List<StableKeeper> Keepers { get; private init; } = [];
    public List<PackDrop> Drops { get; private init; } = [];
    private Dictionary<string, PackAnimal> ByKey { get; init; } = [];
    private Dictionary<string, PackPiece> PieceByKey { get; init; } = [];
    private HashSet<int> Indoors { get; init; } = [];
    private HashSet<string> TreasureMaps { get; init; } = [];

    public PackAnimal? Animal(string? key) => key == null ? null : ByKey.GetValueOrDefault(key);

    public PackPiece? Piece(string? article) => article == null ? null : PieceByKey.GetValueOrDefault(article);

    public bool KeeperIs(int npc) => Keepers.Exists(keeper => keeper.Id == npc);

    /// <summary>Houses, shops and taverns: the animal waits outside, its goods stay in reach.</summary>
    public bool IsIndoors(int scene) => Indoors.Contains(scene);

    public PackDrop? DropOf(MonsterDefinition monster)
        => Drops.Find(d => d.Scene == monster.Scene && d.Monster.Equals(monster.Name, StringComparison.OrdinalIgnoreCase));

    public static PackAnimalCatalog For(EmulatorSettings settings)
    {
        string path = settings.Resolve("data\\game\\pack-animals.json");
        lock (Gate)
        {
            if (Loaded.TryGetValue(path, out PackAnimalCatalog? catalog)) return catalog;
            PackFile file = new();
            if (File.Exists(path))
            {
                try
                {
                    file = JsonSerializer.Deserialize<PackFile>(File.ReadAllText(path), EmulatorSettings.Json) ?? new();
                }
                catch (Exception exception) when (exception is JsonException or IOException)
                {
                    Log.Warn("PackAnimals", $"Could not read {path}: {exception.Message}");
                }
            }
            catalog = new PackAnimalCatalog
            {
                Animals = file.Animals,
                Packs = file.Packs,
                Keepers = file.Keepers,
                Drops = file.Drops,
                ByKey = file.Animals.ToDictionary(a => a.Key, StringComparer.Ordinal),
                PieceByKey = file.Packs.ToDictionary(p => p.Key, StringComparer.Ordinal),
                TreasureMaps = TreasureBook.For(settings).Rules.MapItems.ToHashSet(StringComparer.Ordinal),
                Indoors = GeneratedContent.SceneSummaries(settings).Where(s => s.Value.Kind == "interior").Select(s => s.Key).ToHashSet(),
            };
            return Loaded[path] = catalog;
        }
    }

    /// <summary>Adds the Stable Keepers with their shelf. An id already in use is skipped (logged).</summary>
    public void Install(Dictionary<int, NpcDefinition> npcs)
    {
        List<string> shelf = Packs.Where(p => p.Sold).Select(p => p.Key).ToList();
        foreach (StableKeeper keeper in Keepers)
        {
            if (npcs.ContainsKey(keeper.Id))
            {
                Log.Warn("PackAnimals", $"NPC id {keeper.Id} is taken: no Stable Keeper in {keeper.City}");
                continue;
            }
            npcs[keeper.Id] = new NpcDefinition
            {
                Id = keeper.Id,
                Scene = keeper.Scene,
                Model = keeper.Model,
                Name = "Stable Keeper",
                X = keeper.X,
                Y = keeper.Y,
                Z = keeper.Z,
                Greeting = "A good animal walks behind you and carries what your bag cannot. I sell the animals and simple packs. A tailor sews better ones.",
                Options =
                [
                    new DialogueOption { Action = DialogueAction.Stable, Text = "Pack animals" },
                    new DialogueOption { Action = DialogueAction.Trade, Text = "Trade" },
                    new DialogueOption { Action = DialogueAction.Bye, Text = "Bye" },
                ],
                Shop = new Dictionary<int, List<string>> { [ViewId.ShopItem] = shelf.ToList() },
            };
        }
    }

    // ---- what an animal carries ----------------------------------------------------------------------------------

    /// <summary>The animal that carries now: the active one, or the donkey lent for an expedition.</summary>
    public PackAnimal? Active(PackTrain? train) => train == null ? null : Animal(train.Lent ? LentAnimal : train.Active);

    public int Slots(PackTrain? train)
        => Active(train) is { } animal ? animal.Slots + train!.Worn.Values.Sum(item => Piece(item.Name)?.Slots ?? 0) : 0;

    public int LoadMax(PackTrain? train)
        => Active(train) is { } animal ? animal.Load + train!.Worn.Values.Sum(item => Piece(item.Name)?.Load ?? 0) : 0;

    public static float Weight(ItemStack item) => ItemCatalog.CarriedWeight(item.Name) * item.Amount;

    /// <summary>What the goods weigh. The packs themselves weigh nothing on the animal.</summary>
    public static float Load(PackTrain? train) => train?.Goods.Values.Sum(Weight) ?? 0;

    /// <summary>Whether an animal wears the piece: the found grade fits all, a sewn one goes by the animal.</summary>
    public static bool Wears(PackAnimal animal, PackPiece piece) => piece.Grade == PackPiece.FoundGrade || piece.Grade <= animal.MaxGrade;

    /// <summary>Whether the goods still fit when the animal and its packs give this much.</summary>
    public static bool Holds(PackTrain train, int slots, int load) => train.Goods.Count <= slots && (train.Goods.Count == 0 || Load(train) <= load);

    /// <summary>
    /// Why the article never goes on an animal, or null. What a ship is there for stays off it, wherever the captain stands:
    /// goods bought from a Trader (and goods from saves older than the mark that tells found from bought), provisions,
    /// ammunition, ship equipment. Found goods go on it ashore only, so it is no extra hold at sea.
    /// </summary>
    public string? Refusal(ItemStack stack, bool atSea)
    {
        if (stack.Pet != null) return "A pet whistle stays with you.";
        if (stack.Name == ClientSession.ProvisionItem) return "Provisions belong to your ship.";
        int type = ItemCatalog.Number(stack.Name, "ItemType");
        if (type == Protocol.Packets.SeaPackets.ItemTypeGoods)
        {
            if (!stack.Found) return "Bought trade goods belong in your ship's cabin. Only goods you found yourself go on the animal.";
            if (atSea) return "Trade goods cannot be put on the animal at sea.";
        }
        if (type is Protocol.Packets.SeaPackets.ItemTypeAmmunition or Protocol.Packets.SeaPackets.ItemTypeShip
            || ClientSession.IsShipEquipment(stack.Name) || SeaWeapons.Mine(stack.Name) != null) return "Ship equipment belongs on your ship.";
        string kind = ItemCatalog.Text(stack.Name, "GoodsType");
        // the recipes and drawings that 0.70 files under "Task" with item type 15 are ordinary ones
        if (kind == "Task" && type != Protocol.Packets.SeaPackets.ItemTypeResource) return "Quest articles stay in your bag.";
        if (kind == "Logbook") return "A discovery logbook stays with you.";
        return stack.Maps != null || TreasureMaps.Contains(stack.Name) ? "Treasure maps stay in your bag." : null;
    }

    /// <summary>A stack on the animal the article can join, or a free slot; 0 when there is none.</summary>
    public int SlotFor(PackTrain? train, ItemStack stack)
    {
        if (train == null) return 0;
        if (!ClientSession.Unstackable(stack.Name) && !ItemQuality.Distinct(stack))
            foreach ((int used, ItemStack other) in train.Goods)
                if (ItemQuality.TakesMore(other, stack.Name, stack.Found) && other.Cost == stack.Cost && other.Amount <= int.MaxValue - stack.Amount) return used;
        return Enumerable.Range(1, Slots(train)).FirstOrDefault(slot => !train.Goods.ContainsKey(slot));
    }

    /// <summary>Whether the animal takes the whole stack here and now.</summary>
    public bool Takes(PackTrain? train, ItemStack stack, bool atSea)
        => Active(train) != null && stack.Amount > 0 && Refusal(stack, atSea) == null && Load(train) + Weight(stack) <= LoadMax(train) && SlotFor(train, stack) != 0;

    /// <summary>Puts the stack on the animal; the slot it lies in, or 0 (nothing changed).</summary>
    public int Put(PackTrain? train, ItemStack stack, bool atSea)
    {
        if (!Takes(train, stack, atSea)) return 0;
        int slot = SlotFor(train, stack);
        if (train!.Goods.TryGetValue(slot, out ItemStack? other)) other.Amount += stack.Amount;
        else train.Goods[slot] = stack;
        return slot;
    }

    /// <summary>Goods in slots the animal no longer has move to free ones. Called after its packs changed; the goods fit then.</summary>
    public void Settle(PackTrain train)
    {
        int slots = Slots(train);
        foreach (int slot in train.Goods.Keys.Where(slot => slot > slots).Order().ToList())
        {
            int free = Enumerable.Range(1, slots).FirstOrDefault(to => !train.Goods.ContainsKey(to));
            if (free == 0) return;
            train.Goods[free] = train.Goods[slot];
            train.Goods.Remove(slot);
        }
    }

    /// <summary>The best level the captain has in any one skill.</summary>
    public static int BestSkill(CharacterRecord record)
        => Math.Max(record.Skills.Select(skill => skill.Level).DefaultIfEmpty(0).Max(), record.LearnedSkills.Values.DefaultIfEmpty(0).Max());

    private sealed class PackFile
    {
        public List<PackAnimal> Animals { get; set; } = [];
        public List<PackPiece> Packs { get; set; } = [];
        public List<StableKeeper> Keepers { get; set; } = [];
        public List<PackDrop> Drops { get; set; } = [];
    }
}
