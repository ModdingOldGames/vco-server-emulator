using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The pack animal (docs/design/packanimal.md; [server], neither 0.70 nor BBO has one). It is no pet and no object of the
/// world: the server keeps its goods and tells the clients whose animal walks where (scPackShow), and each client lets it walk
/// on its owner's own trail. Its goods lie in a view of their own that no other rule of the bag reaches: nothing here can be
/// traded, put in a stall, used up by a craft or a quest, or lost to another player before it is back in the bag.
/// </summary>
public sealed partial class ClientSession
{
    private const int LongestPackName = 16;
    private string _packStateSent = "", _packShown = "";

    private PackAnimalCatalog PackBook => PackAnimalCatalog.For(Context.Settings);
    private PackTrain? Train => Character.PackTrain;

    /// <summary>What expeditions ask: whether an animal carries for the captain, his own or a lent one.</summary>
    public bool HasPackAnimal => PackBook.Active(Train) != null;
    public int PackFreeSlots => Math.Max(0, PackBook.Slots(Train) - (Train?.Goods.Count ?? 0));
    public float PackFreeLoad => Math.Max(0, PackBook.LoadMax(Train) - PackAnimalCatalog.Load(Train));

    /// <summary>It walks behind its owner here: on land, outdoors, dungeons and expeditions included, not in prison or an arena.</summary>
    private bool PackWalks => Train is { Out: true } && HasPackAnimal && InWorld && !AtSea && !Imprisoned && !PackBook.IsIndoors(Scene) && !PackWaitsOutside && !OnBoardingDeck && ArenaDirectory.Of(Context).MatchOf(this) == null;

    private Dictionary<int, ItemStack>? SaleSlots(int view) => view == ViewId.PackGoods ? Train?.Goods : OwnSlots(view);

    /// <summary>The PackTrain command (Commands/PackCommands.cs).</summary>
    public void ManagePackTrain(string action, string[] args)
    {
        if (!InWorld) return;
        int Number(int at) => int.TryParse(args.ElementAtOrDefault(at), out int value) ? value : -1;
        switch (action)
        {
            case "stable": SendStable(); return;
            case "buy" when args.Length == 1: BuyPackAnimal(args[0]); return;
            case "choose" when args.Length == 1: ChoosePackAnimal(args[0]); return;
            case "sell" when args.Length == 1: SellPackAnimal(args[0]); return;
        }
        if (!HasPackAnimal)
        {
            SystemMessage("You have no pack animal. Stable Keepers sell them.", SystemMessageKind.Prompt);
            return;
        }
        switch (action)
        {
            case "call": CallPackAnimal(); break;
            case "name": NamePackAnimal(string.Join(' ', args)); break;
            case "finds" when args.Length == 1:
                Train!.LoadFinds = Number(0) == 1;
                PackChanged();
                break;
            case "wear" when args.Length == 2: WearPack(Number(0), Number(1)); break;
            case "unwear" when args.Length == 1: TakeOffPack(Number(0)); break;
            case "put" when args.Length == 4: PutOnAnimal(Number(0), Number(1), Number(2), args[3]); break;
            case "take" when args.Length == 3: TakeOffAnimal(Number(0), Number(1), args[2]); break;
            case "move" when args.Length == 3: MoveOnAnimal(Number(0), Number(1), args[2]); break;
            case "throw" when args.Length == 3: ThrowOffAnimal(Number(0), Number(1), args[2]); break;
        }
    }

    // ---- the Stable Keeper ---------------------------------------------------------------------------------------

    private bool AtStable()
        => !AtSea && Context.Data.Npcs.TryGetValue(TalkingTo, out NpcDefinition? npc) && PackBook.KeeperIs(npc.Id) && npc.Scene == Scene && InTalkReach(npc.X, npc.Z);

    /// <summary>The stable window: every animal with its price, what it asks and what it carries, and whether it is the captain's.</summary>
    public void SendStable()
    {
        if (!AtStable()) return;
        int best = PackAnimalCatalog.BestSkill(Character);
        List<string> fields = [best.ToString()];
        foreach (PackAnimal a in PackBook.Animals)
            fields.Add(string.Join(',', a.Key, a.Price, a.Skill, a.Slots, a.Load, a.MaxGrade, Train?.Owned.Contains(a.Key) == true ? 1 : 0, Train is { Lent: false } t && t.Active == a.Key ? 1 : 0, SalePrice(a)));
        Send(ChatPackets.Script(0, "scPackStable \b" + string.Join('\b', fields)), "(stable)");
    }

    private bool PackPrompt(string text)
    {
        SystemMessage(text, SystemMessageKind.Prompt);
        return false;
    }

    private bool BuyPackAnimal(string key)
    {
        if (!AtStable()) return PackPrompt("Go to a Stable Keeper to buy an animal.");
        if (PackBook.Animal(key) is not { } animal) return false;
        if (Train?.Owned.Contains(key) == true) return PackPrompt($"You already own a {animal.Name}.");
        if (PackAnimalCatalog.BestSkill(Character) < animal.Skill) return PackPrompt($"Raise any one skill to level {animal.Skill} before you buy a {animal.Name}.");
        if (Money < animal.Price) return PackPrompt("You do not have enough silver.");
        SetMoney(Money - animal.Price);
        PackTrain train = Character.PackTrain ??= new PackTrain();
        train.Owned.Add(key);
        // the lent donkey goes home; what it carried moves over, and the smallest animal carries as much as the lent one
        if (PackBook.Animal(train.Active) == null || CanSwitch(train, animal) == null)
        {
            train.Active = key;
            train.Lent = false;
            PackBook.Settle(train);
        }
        Log.Info(Tag, $"{Name} buys a pack animal: {key} for {animal.Price}");
        SystemMessage($"You bought a {animal.Name}. It walks behind you, and your bag has a tab for what it carries.", SystemMessageKind.Upgrade);
        PackChanged(resize: true);
        SendStable();
        return true;
    }

    /// <summary>Why this animal cannot take over the packs and goods of the active one, or null.</summary>
    private string? CanSwitch(PackTrain train, PackAnimal to)
    {
        if (train.Worn.Values.FirstOrDefault(item => PackBook.Piece(item.Name) is { } piece && !PackAnimalCatalog.Wears(to, piece)) is { } big)
            return $"A {to.Name} cannot wear the {ItemLabel(big.Name)}. Take it off first.";
        int slots = to.Slots + train.Worn.Values.Sum(item => PackBook.Piece(item.Name)?.Slots ?? 0);
        int load = to.Load + train.Worn.Values.Sum(item => PackBook.Piece(item.Name)?.Load ?? 0);
        return PackAnimalCatalog.Holds(train, slots, load) ? null : $"A {to.Name} cannot carry all your goods. Take some off first.";
    }

    private bool ChoosePackAnimal(string key)
    {
        if (!AtStable()) return PackPrompt("Go to a Stable Keeper to change animals.");
        if (Train is not { Lent: false } train || !train.Owned.Contains(key) || train.Active == key || PackBook.Animal(key) is not { } animal) return false;
        if (CanSwitch(train, animal) is { } why) return PackPrompt(why);
        train.Active = key;
        PackBook.Settle(train);
        SystemMessage($"The {animal.Name} carries your goods now. The other animal stays in the stable, free of charge.");
        PackChanged(resize: true);
        SendStable();
        return true;
    }

    /// <summary>What the Stable Keeper pays for an animal: half of its price.</summary>
    private static int SalePrice(PackAnimal animal) => animal.Price / 2;

    private bool SellPackAnimal(string key)
    {
        if (!AtStable()) return PackPrompt("Go to a Stable Keeper to sell an animal.");
        if (SaleRefusal(key) is { } why) return PackPrompt(why);
        if (Train?.Owned.Contains(key) != true || PackBook.Animal(key) is not { } animal) return false;
        int price = SalePrice(animal);
        AskNoFirst($"Sell your {animal.Name} for {Silver(price)} silver?", yes =>
        {
            if (!yes || !AtStable() || Train?.Owned.Contains(key) != true || SaleRefusal(key) != null) return;
            PackTrain train = Train;
            train.Owned.Remove(key);
            if (!train.Lent && train.Active == key)
            {
                PackAnimal? next = train.Owned.Select(PackBook.Animal).OfType<PackAnimal>().OrderByDescending(a => a.Slots).FirstOrDefault();
                train.Active = next?.Key ?? "";
                if (next != null) PackBook.Settle(train);
            }
            if (train.Owned.Count == 0 && !train.Lent) Character.PackTrain = null;
            SetMoney(Money + price);
            Log.Info(Tag, $"{Name} sells a pack animal: {key} for {price}");
            SystemMessage($"You sold your {animal.Name} for {Silver(price)} silver.");
            PackChanged(resize: true);
            SendStable();
        });
        return true;
    }

    private string? SaleRefusal(string key)
    {
        if (Train is not { } train || train.Lent || train.Active != key) return null;
        PackAnimal? next = train.Owned.Where(k => k != key).Select(PackBook.Animal).OfType<PackAnimal>().OrderByDescending(a => a.Slots).FirstOrDefault();
        if (next != null) return CanSwitch(train, next);
        return train.Goods.Count > 0 || train.Worn.Count > 0 ? "Take all goods and packs off the animal before you sell it." : null;
    }

    // ---- the animal ----------------------------------------------------------------------------------------------

    private void CallPackAnimal()
    {
        Train!.Out = !Train.Out;
        SystemMessage(Train.Out ? "Your pack animal follows you." : "Your pack animal stays out of sight. You can still reach its goods.");
        PackChanged();
    }

    private void NamePackAnimal(string name)
    {
        name = name.Replace('\u0003', ' ').Replace('\b', ' ').Trim();
        Train!.Name = Commands.TypedText.Cut(name, LongestPackName);
        PackChanged();
    }

    /// <summary>A right click on a pack in the bag: the animal wears it. False when the article is no pack.</summary>
    private bool TryWearPack(int view, int slot)
    {
        if (OwnSlots(view)?.GetValueOrDefault(slot) is not { } item || PackBook.Piece(item.Name) == null) return false;
        if (HasPackAnimal) WearPack(view, slot);
        else PackPrompt("You have no pack animal. Stable Keepers sell them.");
        return true;
    }

    private bool WearPack(int view, int slot)
    {
        if (!IsBagPage(view) || OwnSlots(view)!.GetValueOrDefault(slot) is not { } item || PackBook.Piece(item.Name) is not { } piece) return false;
        if (PackMoveRefusal(view, slot) is { } why) return PackPrompt(why);
        PackTrain train = Train!;
        PackAnimal animal = PackBook.Active(train)!;
        if (!PackAnimalCatalog.Wears(animal, piece)) return PackPrompt($"A {animal.Name} is too small for the {ItemLabel(item.Name)}.");
        ItemStack? old = train.Worn.GetValueOrDefault(piece.Place);
        if (old?.Name == item.Name) return PackPrompt("Your animal wears one already.");
        PackPiece? oldPiece = PackBook.Piece(old?.Name);
        if (!PackAnimalCatalog.Holds(train, PackBook.Slots(train) + piece.Slots - (oldPiece?.Slots ?? 0), PackBook.LoadMax(train) + piece.Load - (oldPiece?.Load ?? 0)))
            return PackPrompt("There would be too little room for the goods on the animal. Take some off first.");
        if (old != null && item.Amount > 1 && !HasRoomFor(old.Name, 1, old)) return PackPrompt(PackageFull);
        ItemStack worn = Part(item, 1);
        if (Hand != null && _handView == view && _handSlot == slot) SetHand(null);
        TakeFrom(view, slot, 1, "(pack put on the animal)");
        if (old != null) PlaceStack(StackView(old.Name), old, "(pack taken off)");
        train.Worn[piece.Place] = worn;
        PackBook.Settle(train);
        PackChanged(resize: true);
        return true;
    }

    private bool TakeOffPack(int place)
    {
        PackTrain train = Train!;
        if (!train.Worn.TryGetValue(place, out ItemStack? old)) return false;
        if (PackMoveRefusal() is { } why) return PackPrompt(why);
        PackPiece? piece = PackBook.Piece(old.Name);
        if (!PackAnimalCatalog.Holds(train, PackBook.Slots(train) - (piece?.Slots ?? 0), PackBook.LoadMax(train) - (piece?.Load ?? 0)))
            return PackPrompt("There would be too little room for the goods on the animal. Take some off first.");
        if (!PlaceStack(StackView(old.Name), old, "(pack taken off)")) return PackPrompt(PackageFull);
        train.Worn.Remove(place);
        PackBook.Settle(train);
        PackChanged(resize: true);
        return true;
    }

    // ---- its goods -----------------------------------------------------------------------------------------------

    private string? PackMoveRefusal(int view = 0, int slot = 0)
    {
        if (Hp <= 0 || AwaitingReturn) return "You cannot do this while you are knocked out.";
        return view != 0 && SlotPromised(view, slot) ? SlotOffered : null;
    }

    /// <summary>PackTrain put: pieces of a bag stack go on the animal.</summary>
    public bool PutOnAnimal(int view, int slot, int amount, string name)
    {
        if (!HasPackAnimal || !IsBagPage(view)) return false;
        if (OwnSlots(view)!.GetValueOrDefault(slot) is not { } item || item.Name != name || amount < 1 || amount > item.Amount) return PackPrompt(ArticleMoved);
        if (PackMoveRefusal(view, slot) is { } why) return PackPrompt(why);
        if (PackBook.Refusal(item, AtSea) is { } barred) return PackPrompt(barred);
        PackTrain train = Train!;
        ItemStack part = Part(item, amount);
        float load = PackAnimalCatalog.Load(train), more = PackAnimalCatalog.Weight(part);
        int most = PackBook.LoadMax(train);
        if (load + more > most) return PackPrompt($"That is too heavy for the animal: its load would be {load + more:0.#}/{most}.");
        if (PackBook.SlotFor(train, part) == 0) return PackPrompt("Your animal has no free slot.");
        if (Hand != null && _handView == view && _handSlot == slot) SetHand(null);
        TakeFrom(view, slot, amount, "(put on the animal)");
        ShowPackSlot(PackBook.Put(train, part, AtSea));
        PackMoved();
        return true;
    }

    /// <summary>PackTrain take: pieces come back into the bag.</summary>
    public bool TakeOffAnimal(int slot, int amount, string name)
    {
        if (Train?.Goods.GetValueOrDefault(slot) is not { } item || item.Name != name || amount < 1 || amount > item.Amount) return PackPrompt(ArticleMoved);
        if (PackMoveRefusal() is { } why) return PackPrompt(why);
        ItemStack part = Part(item, amount);
        float carried = Convert.ToSingle(Properties.GetValueOrDefault("Load", 0f)), most = Convert.ToSingle(Properties.GetValueOrDefault("LoadMax", 0f));
        float more = CarriedWeight(part);
        if (most > 0 && more > 0 && carried + more > most) return PackPrompt($"You cannot carry {amount} x {ItemLabel(name)}: your load would be {carried + more:0.#}/{most:0}.");
        if (!PlaceStack(PackReturnPage(part), part, "(taken off the animal)")) return PackPrompt(PackageFull);
        TakeFrom(ViewId.PackGoods, slot, amount, "(taken off the animal)");
        PackMoved();
        return true;
    }

    private int PackReturnPage(ItemStack item)
        => Unstackable(item.Name) ? FreeSlotIn(ViewId.BagEquip) != 0 ? ViewId.BagEquip : ViewId.BagItems : StackView(item.Name);

    private bool MoveOnAnimal(int from, int to, string name)
    {
        PackTrain train = Train!;
        if (from == to || to < 1 || to > PackBook.Slots(train)) return false;
        if (train.Goods.GetValueOrDefault(from) is not { } moved || moved.Name != name) return PackPrompt(ArticleMoved);
        train.Goods.Remove(from);
        if (train.Goods.TryGetValue(to, out ItemStack? other) && Piles(moved, other) && other.Amount <= int.MaxValue - moved.Amount) other.Amount += moved.Amount;
        else
        {
            train.Goods[to] = moved;
            if (other != null) train.Goods[from] = other;
        }
        ShowPackSlot(from);
        ShowPackSlot(to);
        Save();
        return true;
    }

    private bool ThrowOffAnimal(int slot, int amount, string name)
    {
        if (Train!.Goods.GetValueOrDefault(slot) is not { } item || item.Name != name || amount < 1 || amount > item.Amount) return PackPrompt(ArticleMoved);
        if (PackMoveRefusal() is { } why) return PackPrompt(why);
        TakeFrom(ViewId.PackGoods, slot, amount, "(thrown off the animal)");
        Log.Info(Tag, $"{Name} throws away {amount} x {name} from the pack animal");
        PackMoved();
        return true;
    }

    /// <summary>A find goes on the animal when the bag has no room for it or could not carry it, and the captain wants that.</summary>
    private bool FindGoesOnAnimal(string name, int amount)
    {
        if (Train is not { LoadFinds: true } train || !HasPackAnimal) return false;
        float most = Convert.ToSingle(Properties.GetValueOrDefault("LoadMax", 0f));
        bool heavy = most > 0 && Convert.ToSingle(Properties.GetValueOrDefault("Load", 0f)) + ItemCatalog.CarriedWeight(name) * amount > most * Rule.Character.RunLoadPercent / 100f;
        return (heavy || !HasRoomFor(name, amount)) && PackBook.Takes(train, Find(name, amount), AtSea);
    }

    /// <summary>The stack a find makes, as ReceiveIntoBag marks it.</summary>
    private ItemStack Find(string name, int amount)
        => new() { Name = name, Photo = Context.Data.PhotoOf(name), Amount = amount, FullPrice = Unstackable(name), Found = FoundGoods.Is(name) };

    /// <summary>Room for a find in the bag or, when it may go there, on the animal.</summary>
    private bool HasRoomForFind(string name, int amount = 1) => HasRoomFor(name, amount) || FindGoesOnAnimal(name, amount);

    /// <summary>Puts a find on the animal; false when it does not go there.</summary>
    private bool LoadFind(string name, int amount, string note)
    {
        // gear lies one to a slot, everywhere
        if (!FindGoesOnAnimal(name, amount) || amount > 1 && Unstackable(name)) return false;
        int slot = PackBook.Put(Train, Find(name, amount), AtSea);
        if (slot == 0) return false;
        ShowPackSlot(slot);
        PackMoved();
        Log.Info(Tag, $"{Name}: {amount} x {name} {note} goes on the pack animal");
        return true;
    }

    /// <summary>A bot in a shop takes goods off its animal into the bag, as far as half the bag's slots and load go, and sells them with the rest.</summary>
    private void BotUnpacks()
    {
        if (!IsBot || Train is not { Goods.Count: > 0 } train) return;
        float most = Convert.ToSingle(Properties.GetValueOrDefault("LoadMax", 0f)) / 2, load = Convert.ToSingle(Properties.GetValueOrDefault("Load", 0f));
        foreach ((int slot, ItemStack item) in train.Goods.OrderBy(pair => pair.Key).ToList())
        {
            int page = PackReturnPage(item);
            if (load + CarriedWeight(item) > most || OwnSlots(page)!.Count >= Capacity(page) / 2 || !PlaceStack(page, item, "(taken off the animal)")) continue;
            load += CarriedWeight(item);
            train.Goods.Remove(slot);
        }
        PackMoved();
    }

    // ---- expeditions ---------------------------------------------------------------------------------------------

    /// <summary>Lends a donkey to a captain who owns no animal; false when he has one.</summary>
    public bool LendPackAnimal()
    {
        if (HasPackAnimal) return false;
        Character.PackTrain = new PackTrain { Lent = true };
        PackChanged(resize: true);
        return true;
    }

    /// <summary>The lent donkey goes home. Its goods and the captain's own packs on it go into the bag, what finds no room there into the
    /// warehouse: nothing is lost.</summary>
    public void ReturnPackAnimal()
    {
        if (Train is not { Lent: true } train) return;
        int stored = 0;
        foreach (ItemStack item in train.Goods.OrderBy(pair => pair.Key).Concat(train.Worn.OrderBy(pair => pair.Key)).Select(pair => pair.Value))
        {
            if (PlaceStack(PackReturnPage(item), item, "(from the lent donkey)")) continue;
            WarehouseStore(item, anySlot: true);
            stored++;
        }
        Character.PackTrain = null;
        SystemMessage(stored > 0 ? "The lent donkey goes home. What did not fit into your bag lies in your warehouse." : "The lent donkey goes home. Its goods are in your bag.");
        RefreshLoad();
        PackChanged(resize: true);
    }

    // ---- what the clients are told -------------------------------------------------------------------------------

    private void ShowPackSlot(int slot)
    {
        if (slot == 0 || IsBot) return;
        // a second add for a filled slot does nothing on the client: clear it first
        Send(ViewPackets.RemoveItem(ViewId.PackGoods, slot), "(pack slot)");
        if (Train?.Goods.GetValueOrDefault(slot) is not { } item) return;
        Send(ViewPackets.AddItem(ViewId.PackGoods, slot, ItemProperties(item, slot)), "(pack slot)");
        PriceOwnItem(ViewId.PackGoods, slot);
    }

    private void PackMoved()
    {
        RefreshLoad();
        AchievementMeasures.MeetPack(Character, PackBook);
        SendPackState();
        Save();
    }

    private void PackChanged(bool resize = false)
    {
        AchievementMeasures.MeetPack(Character, PackBook);
        if (resize) SendPackViews();
        SendPackState();
        ShowPackTrain();
        Save();
    }

    /// <summary>The goods and the worn packs as two views; a view's size travels only when it is created.</summary>
    private void SendPackViews()
    {
        if (IsBot) return;
        Send(ViewPackets.Delete(ViewId.PackGoods), "(pack goods)");
        Send(ViewPackets.Delete(ViewId.PackWorn), "(packs worn)");
        if (!HasPackAnimal) return;
        PackTrain train = Train!;
        Send(ViewPackets.Create(ViewId.PackGoods, Math.Max(PackBook.Slots(train), train.Goods.Keys.DefaultIfEmpty(0).Max())), "(pack goods)");
        foreach ((int slot, ItemStack item) in train.Goods.OrderBy(pair => pair.Key))
        {
            Send(ViewPackets.AddItem(ViewId.PackGoods, slot, ItemProperties(item, slot)), "(pack goods)");
            PriceOwnItem(ViewId.PackGoods, slot);
        }
        Send(ViewPackets.Create(ViewId.PackWorn, PackAnimalCatalog.TopRoll), "(packs worn)");
        foreach ((int place, ItemStack item) in train.Worn.OrderBy(pair => pair.Key))
            Send(ViewPackets.AddItem(ViewId.PackWorn, place, ItemProperties(item, place)), "(packs worn)");
    }

    /// <summary>scPackTrain: animal, name, out, finds, lent, slots, load, most load, animals owned. No animal: an empty first field.</summary>
    private void SendPackState()
    {
        if (IsBot) return;
        PackAnimal? animal = PackBook.Active(Train);
        string line = "scPackTrain \b" + (animal == null ? "" : string.Join('\b', animal.Key, Train!.Name, Train.Out ? 1 : 0, Train.LoadFinds ? 1 : 0, Train.Lent ? 1 : 0,
            PackBook.Slots(Train), PackAnimalCatalog.Load(Train).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture), PackBook.LoadMax(Train), string.Join(',', Train.Owned)));
        if (line == _packStateSent || animal == null && _packStateSent.Length == 0) return;
        _packStateSent = line;
        Send(ChatPackets.Script(0, line), "(pack animal)");
    }

    private string PackLine()
        => PackWalks ? "scPackShow \b" + string.Join('\b', PackBook.Active(Train)!.Key, Train!.Name, Worn(PackAnimalCatalog.Saddle), Worn(PackAnimalCatalog.SidePacks), Worn(PackAnimalCatalog.TopRoll), PackStand()) : "";

    private string Worn(int place)
        => Train!.Worn.GetValueOrDefault(place)?.Name ?? (Train.Lent ? PackBook.Packs.Find(p => p.Place == place && p.Grade == PackAnimalCatalog.LentLook)?.Key : null) ?? "";

    /// <summary>Tells everybody around whose animal walks here, when that changed.</summary>
    private void ShowPackTrain()
    {
        string line = PackLine();
        if (line == _packShown) return;
        _packShown = line;
        foreach (ClientSession viewer in Others().Append(this)) SendPackLine(viewer, line);
    }

    /// <summary>At world and scene entry: the own animal, whether or not it was shown in the place before.</summary>
    private void EnterWithPackTrain()
    {
        _packShown = PackLine();
        if (_packShown.Length > 0) SendPackLine(this, _packShown);
    }

    private void ShowPackTo(ClientSession viewer)
    {
        if (PackLine() is { Length: > 0 } line) SendPackLine(viewer, line);
    }

    private void SendPackLine(ClientSession viewer, string line)
    {
        if (!viewer.IsBot) viewer.Send(ChatPackets.Script(viewer == this ? ProtocolConstants.SelfObjectId : ObjectId, line.Length > 0 ? line : "scPackHide"), "(pack animal walks)");
    }
}
