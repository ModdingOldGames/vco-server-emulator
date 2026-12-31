using OpenVCO.Bots.Personas;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Population;

/// <summary>
/// Pack animals of the bots (docs/design/packanimal.md "Bots"), under the players' rules: a share of each persona wants one,
/// buys it when the silver and a skill allow, puts on the packs it finds, makes or buys at the auction house, and loads the
/// animal when the bag is heavy or full. In town the goods come off it again and are sold like the rest of the bag.
/// </summary>
public sealed partial class ActivitySimulator
{
    /// <summary>Of a hundred bots of the persona, those who ever want an animal [our choice]: who gathers wants it most.</summary>
    private static readonly Dictionary<string, int> PackAnimalShare = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gatherer"] = GathererShare, ["trader"] = TraderShare, ["adventurer"] = AdventurerShare, ["crafter"] = CrafterShare, ["grinder"] = GrinderShare, ["socialite"] = SeldomShare, ["pirate"] = SeldomShare,
    };

    private const int GathererShare = 60, TraderShare = 40, AdventurerShare = 35, CrafterShare = 30, GrinderShare = 25, SeldomShare = 5;

    /// <summary>Expected online hours between having the silver for an animal and buying it [our choice].</summary>
    private const double PackAnimalHours = 24;

    /// <summary>A bot buys an animal or a pack only when its purse holds this many times the price [our choice].</summary>
    private const int PackPurse = 3;

    private PackAnimalCatalog PackBook => PackAnimalCatalog.For(_context.Settings);

    public static bool WantsPackAnimal(PopulationBot bot)
        => new Random(bot.Seed ^ 0x9A6D).Next(100) < PackAnimalShare.GetValueOrDefault(bot.Persona, 5);

    private void KeepPackAnimal(PopulationBot bot, CharacterRecord record, long from, long to, Random random)
    {
        if (!_settings.PackAnimals || Quiet || to <= from || !bot.Online || !WantsPackAnimal(bot)) return;
        PackAnimalCatalog book = PackBook;
        if (random.NextDouble() < (to - from) / 3600.0 / PackAnimalHours) BuyPackAnimal(bot, record, book, to);
        if (book.Active(record.PackTrain) != null) WearPacks(bot, record, book, to);
        AchievementMeasures.MeetPack(record, book);
    }

    /// <summary>The next larger animal than the bot's own, when purse and skill allow; the old one stays in the stable.</summary>
    private void BuyPackAnimal(PopulationBot bot, CharacterRecord record, PackAnimalCatalog book, long at)
    {
        if (record.PackTrain is { Lent: true }) return;
        int slots = book.Active(record.PackTrain)?.Slots ?? 0, skill = PackAnimalCatalog.BestSkill(record);
        PackAnimal? next = book.Animals.Where(a => a.Slots > slots).OrderBy(a => a.Slots).FirstOrDefault();
        if (next == null || skill < next.Skill || Purse(bot, record) < (long)next.Price * PackPurse) return;
        _progress.AddMoney(record, -next.Price);
        PackTrain train = record.PackTrain ??= new PackTrain();
        train.Owned.Add(next.Key);
        train.Active = next.Key;
        bot.Note($"bought a {next.Name}", at);
        bot.Count("pack animal bought");
    }

    private static int PackWorth(PackPiece? piece) => piece == null ? 0 : piece.Slots * 10 + piece.Load;

    /// <summary>Puts on the best pack of each place from the bag; without one there, buys a better one: at the auction house what
    /// tailors made, else the simple one of the Stable Keeper.</summary>
    private void WearPacks(PopulationBot bot, CharacterRecord record, PackAnimalCatalog book, long at)
    {
        PackTrain train = record.PackTrain!;
        PackAnimal animal = book.Active(train)!;
        foreach (int place in new[] { PackAnimalCatalog.Saddle, PackAnimalCatalog.SidePacks, PackAnimalCatalog.TopRoll })
        {
            ItemStack? old = train.Worn.GetValueOrDefault(place);
            PackPiece? oldPiece = book.Piece(old?.Name);
            bool Better(string item) => book.Piece(item) is { } p && p.Place == place && PackAnimalCatalog.Wears(animal, p) && PackWorth(p) > PackWorth(oldPiece)
                && p.Slots >= (oldPiece?.Slots ?? 0) && p.Load >= (oldPiece?.Load ?? 0);
            string? found = record.Items?.Values.Where(s => Better(s.Name)).MaxBy(s => PackWorth(book.Piece(s.Name)))?.Name;
            if (found != null) _progress.RemoveItem(record, found, 1);
            else
            {
                long most = Purse(bot, record) / PackPurse;
                AuctionLot? lot = Market ? Systems070Directory.Of(_context).Lots.Where(l => l.Amount > 0 && l.Password.Length == 0 && l.Price <= most && Better(l.Item)
                        && !l.Seller.Equals(record.Name, StringComparison.OrdinalIgnoreCase) && Pricing.BotMayPay(l.Item, PlainPrice(l), Ledger.PriceOf(l.Item)))
                    .MaxBy(l => PackWorth(book.Piece(l.Item))) : null;
                PackPiece? shop = book.Packs.Find(p => p.Sold && Better(p.Key) && Data.ShopPriceOf(p.Key) <= most);
                if (lot != null) Pay(record, new GearOffer(found = lot.Item, lot.Price, 0, lot), at);
                else if (shop != null) Pay(record, new GearOffer(found = shop.Key, Data.ShopPriceOf(shop.Key), 0, null), at);
                else continue;
                bot.Note($"bought a {Data.NameOf(found)}", at);
            }
            train.Worn[place] = new ItemStack { Name = found, Photo = Data.PhotoOf(found), Amount = 1 };
            if (old != null) _progress.AddItem(record, old.Name, 1);
        }
    }

    /// <summary>A heavy or full bag, after the animal took what it can: what the bot does not work with, the heaviest first.</summary>
    private bool StillFull(CharacterRecord record, long now)
    {
        if (!Heavy(record) && !Crowded(record)) return false;
        PackAnimalCatalog book = PackBook;
        if (book.Active(record.PackTrain) == null || record.PackTrain is not { LoadFinds: true } train || record.Items == null) return true;
        HashSet<string> quest = QuestArticles(record, now);
        foreach ((int slot, ItemStack stack) in record.Items.Where(pair => !InUse(record, pair.Value, quest)).OrderByDescending(pair => RecordProgress.CarriedWeight(pair.Value)).ToList())
        {
            if (_progress.Load(record) <= _progress.LoadMax(record) * UnloadTo && _progress.FreeSlots(record) >= RoomySlots) break;
            if (book.Put(train, stack, atSea: false) != 0) record.Items.Remove(slot);
        }
        AchievementMeasures.MeetPack(record, book);
        return Heavy(record) || Crowded(record);
    }

    /// <summary>Takes goods off the animal into the bag while that has room; true when some came.</summary>
    private bool TakeOffAnimal(CharacterRecord record)
    {
        if (record.PackTrain is not { Goods.Count: > 0 } train) return false;
        float most = _progress.LoadMax(record) * HeavyShare;
        bool any = false;
        foreach ((int slot, ItemStack stack) in train.Goods.OrderBy(pair => pair.Key).ToList())
        {
            if (_progress.FreeSlots(record) <= CrowdedSlots || _progress.Load(record) + RecordProgress.CarriedWeight(stack) > most) continue;
            train.Goods.Remove(slot);
            if (!_progress.AddCopy(record, stack)) { train.Goods[slot] = stack; break; }
            any = true;
        }
        return any;
    }
}
