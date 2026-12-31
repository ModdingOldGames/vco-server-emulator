using System.Runtime.CompilerServices;
using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>A captain's fleet: a named group of players under one captain (0.70 AskFleet* words, FleetName/FleetOpen).</summary>
public sealed class FleetGroup
{
    public string Name { get; set; } = "";
    public string Captain { get; set; } = "";
    public List<string> Members { get; set; } = [];
    public List<string> Applicants { get; set; } = [];
    public string Bulletin { get; set; } = "";
    public string ViceCaptain { get; set; } = "";
    /// <summary>The fleet takes applications (dlgMarineList "open"; AskFleetOpen toggles it; property FleetOpen).</summary>
    public bool Recruiting { get; set; } = true;
    public long Glory { get; set; }
    public long Fund { get; set; }
    /// <summary>When each applicant asked (unix seconds).</summary>
    public Dictionary<string, long> AppliedAt { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The guild the fleet belongs to (research: fleets are founded inside a guild).</summary>
    public string Guild { get; set; } = "";
    /// <summary>Day (yyyy-MM-dd, local) of the last daily upkeep and the unpaid days in a row.</summary>
    public string UpkeepDay { get; set; } = "";
    public int UnpaidDays { get; set; }
}

/// <summary>An auction house lot (0.70 AskPostSell* words): an article put up by a player at a fixed price.</summary>
public sealed class AuctionLot
{
    public int Id { get; set; }
    private string _item = "";
    private int _photo;
    public string Seller { get; set; } = "";
    public string Item { get => _item; set => _item = MistakenArticles.NameOf(value); }
    public int Photo { get => MistakenArticles.PhotoOf(_item, _photo); set => _photo = value; }
    public int Amount { get; set; }
    /// <summary>Price of one piece (the buyer chooses how many of the lot to buy).</summary>
    public long Price { get; set; }
    public long ListedAt { get; set; }
    /// <summary>End of the listing (unix seconds): 24 or 48 hours after ListedAt; then the article goes back by parcel.</summary>
    public long ExpiresAt { get; set; }
    /// <summary>Buy password ("" = none): dlgLeaveExchange shows a lock and checks a typed password itself [RE].</summary>
    public string Password { get; set; } = "";
    /// <summary>The lot's crafted bonus and wear (ItemStack.Bonus / Wear / MaxLoss): a crafted copy keeps them through the
    /// auction house (a lot of such a copy is one piece; gear never stacks).</summary>
    public Dictionary<string, int>? Bonus { get; set; }
    public int Wear { get; set; }
    public int MaxLoss { get; set; }
    /// <summary>ItemStack.FullPrice of the piece put up: it stays a full-price piece for the buyer, or back with the seller.</summary>
    public bool FullPrice { get; set; }
    /// <summary>ItemStack.Found of the goods put up (FoundGoods): they stay found goods for the buyer, or back with the seller.</summary>
    public bool Found { get; set; }
    /// <summary>The pet in a whistle put up for auction: it goes to the buyer, or back to the seller.</summary>
    public PetRecord? Pet { get; set; }
    /// <summary>What the treasure maps of the lot show (ItemStack.Maps).</summary>
    public List<TreasureMapRecord>? Maps { get; set; }

    public bool HasQuality => Bonus is { Count: > 0 } || Wear > 0 || MaxLoss > 0;

    /// <summary>&lt;paramref name="amount"/&gt; pieces of the lot as bag articles, bonus and wear included.</summary>
    public ItemStack Copy(int amount)
        => new() { Name = Item, Photo = Photo, Amount = amount, Bonus = Bonus == null ? null : new(Bonus), Wear = Wear, MaxLoss = MaxLoss, FullPrice = FullPrice, Found = Found, Pet = Pet?.Clone(), Maps = Maps?.Take(amount).ToList() };
}

/// <summary>A finished arena match (0.70 dlgBattleQuery / dlgHeroQuery / dlgConfrontQuery feeds).</summary>
public sealed class ArenaResult
{
    public int Id { get; set; }
    /// <summary>0 solo land, 1 solo sea, 2 team land, 3 team sea [RE: the arena windows' type].</summary>
    public int Type { get; set; }
    public long At { get; set; }
    public List<string> SideA { get; set; } = [];
    public List<string> SideB { get; set; } = [];
    /// <summary>1 = side A won, 2 = side B, 0 = draw.</summary>
    public int Winner { get; set; }
    /// <summary>Knock-outs scored by each side.</summary>
    public int KnockOutsA { get; set; }
    public int KnockOutsB { get; set; }

    /// <summary>The arena cup the match belonged to (0 = a queue match) and its bracket unit (1 = the final).</summary>
    public int Cup { get; set; }
    public int Unit { get; set; }
    /// <summary>Team labels of the two sides (team matches: the named team or "&lt;leader&gt;'s party"; solo: empty).</summary>
    public string LabelA { get; set; } = "";
    public string LabelB { get; set; } = "";

    /// <summary>One space-free token naming the match (table 39 MatchTime, side list column 0).</summary>
    public string Token => DateTimeOffset.FromUnixTimeSeconds(At).ToLocalTime().ToString("MMdd-HHmm", System.Globalization.CultureInfo.InvariantCulture) + "#" + Id;
}

public sealed class Systems070Store : System.Text.Json.Serialization.IJsonOnDeserializing
{
    /// <summary>Step of OwnedFullPrice the lots are at; a file without the field is from before.</summary>
    public int FullPriceVersion { get; set; } = OwnedFullPrice.Current;

    /// <summary>Step of OwnedMadePieces the lots are at.</summary>
    public int MadePiecesVersion { get; set; } = OwnedMadePieces.Current;

    /// <summary>Step of DrawingRefund the lots are at.</summary>
    public int DrawingRefundVersion { get; set; } = DrawingRefund.Current;

    void System.Text.Json.Serialization.IJsonOnDeserializing.OnDeserializing()
    {
        FullPriceVersion = 0;
        MadePiecesVersion = 0;
        DrawingRefundVersion = 0;
    }

    public List<ArenaResult> Arena { get; set; } = [];
    public int NextMatch { get; set; } = 1;
    public List<FleetGroup> Fleets { get; set; } = [];
    public List<AuctionLot> Lots { get; set; } = [];
    public int NextLot { get; set; } = 1;
    /// <summary>Arena team leaders named in dlgAppointCaptain: guild -> team name -> leader [server: persisted].</summary>
    public Dictionary<string, Dictionary<string, string>> MatchLeaders { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Arena cups (single-elimination tournaments): open, running and the finished ones (newest 50).</summary>
    public List<ArenaCup> Cups { get; set; } = [];
    public int NextCup { get; set; } = 1;
}

/// <summary>Server-wide state of the 0.70 dialog systems, persisted next to the guilds file (systems070.json).</summary>
public sealed class Systems070Directory
{
    /// <summary>Most members of a captain's fleet: 20 (research secF #0, vc.woniu.com/jjzl/jd.html [high]; was 10 [server]).</summary>
    public int FleetLimit => Math.Max(2, _context.Data.Research070.Fleets.MaxMembers);
    /// <summary>Lots a seller may have up at once, and the house's cut of a sale (percent) [server].</summary>
    public const int LotsPerSeller = 10;
    public const int AuctionCutPercent = 5;
    /// <summary>Lots per page of a search: the 7 rows of dlgLeaveExchange's gridBuyGoods [client UI].</summary>
    public const int PageSize = 7;

    private static readonly ConditionalWeakTable<ServerContext, Systems070Directory> Directories = new();
    private readonly ServerContext _context;
    private readonly string _path;
    private readonly Systems070Store _store = new();
    private readonly Persistence.AccountRepository.Companion _file;

    private Systems070Directory(ServerContext context)
    {
        _context = context;
        string guilds = context.Settings.Resolve(context.Settings.GuildsFile);
        _path = Path.Combine(Path.GetDirectoryName(guilds) ?? ".", "systems070.json");
        _store = Persistence.SaveFiles.Load<Systems070Store>(_path, SavedText.Json, "Systems070") ?? new Systems070Store();
        _file = context.Accounts.Join(_path, () => JsonSerializer.Serialize(_store, EmulatorSettings.Json));
        if (OwnedMadePieces.Apply(_store, seller => context.Accounts.AccountOf(seller) is { } account && context.Settings.IsBotAccount(account),
                RecipeBook.For(context.Settings), context.Data.Rules.Economy.FineWork.Least)) Save();
        if (OwnedFullPrice.Apply(_store, seller => context.Accounts.AccountOf(seller) is { } account && context.Settings.IsBotAccount(account))) Save();
        if (DrawingRefund.Apply(_store, context.Accounts, context.Settings.IsBotAccount, context.Data.Rules.Economy.SilverCap)) Save();
    }

    public static Systems070Directory Of(ServerContext context) => Directories.GetValue(context, key => new Systems070Directory(key));

    /// <summary>Written soon and always together with the characters (AccountRepository.Join): after a crash an article is
    /// either in the bag or in the auction house, never in both or in neither.</summary>
    public void Save()
    {
        _file.Save();
        Economy.MarketLedger.Of(_context).SaveIfDue(); // the market history is saved with the systems (docs/market-prices.md)
    }

    // ---------------------------------------------------------------- captain fleets

    public IReadOnlyList<FleetGroup> Fleets => _store.Fleets;

    public FleetGroup? Fleet(string name) => _store.Fleets.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public FleetGroup? FleetOf(string player) => _store.Fleets.FirstOrDefault(f => f.Members.Any(m => m.Equals(player, StringComparison.OrdinalIgnoreCase)));

    public FleetGroup Open(string name, string captain, string guild = "", long fund = 0)
    {
        var fleet = new FleetGroup
        {
            Name = name, Captain = captain, Members = [captain], Guild = guild, Fund = fund,
            UpkeepDay = GameClock.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        };
        _store.Fleets.Add(fleet);
        Save();
        return fleet;
    }

    /// <summary>
    /// Daily fleet upkeep (research secF #0 [high]): at 20:00 every fleet pays 10,000 silver from its fund; a fleet that could
    /// not pay three days in a row disbands. Returns the fleets disbanded (their members are told).
    /// </summary>
    public List<FleetGroup> TickFleets(DateTime? at = null)
    {
        FleetRule070 rule = _context.Data.Research070.Fleets;
        DateTime now = at ?? GameClock.Now;
        string today = now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var gone = new List<FleetGroup>();
        if (now.Hour < rule.UpkeepHour) return gone;
        bool changed = false;
        foreach (FleetGroup fleet in _store.Fleets.ToList())
        {
            if (fleet.UpkeepDay == today) continue;
            fleet.UpkeepDay = today;
            changed = true;
            if (fleet.Fund >= rule.DailyUpkeep)
            {
                fleet.Fund -= rule.DailyUpkeep;
                fleet.UnpaidDays = 0;
                continue;
            }
            if (++fleet.UnpaidDays < rule.UnpaidDays) continue;
            _store.Fleets.Remove(fleet);
            gone.Add(fleet);
            Log.Info("Systems070", $"Fleet {fleet.Name} disbands: {fleet.UnpaidDays} days of upkeep unpaid");
            foreach (string member in fleet.Members)
                if (_context.World.FindPlayer(member) is { } online)
                {
                    online.SystemMessage($"The fleet {fleet.Name} could not pay its upkeep for {fleet.UnpaidDays} days and disbands.", SystemMessageKind.System);
                    online.RefreshFleetProperties();
                }
        }
        if (changed) Save();
        return gone;
    }

    public void Dismiss(FleetGroup fleet)
    {
        _store.Fleets.Remove(fleet);
        Save();
    }

    // ---------------------------------------------------------------- arena history

    /// <summary>Most finished arena matches kept [server].</summary>
    public const int ArenaHistoryLimit = 500;

    public IReadOnlyList<ArenaResult> ArenaHistory => _store.Arena;

    /// <summary>Arena team leaders a guild leader named in dlgAppointCaptain: team name -> leader (persisted; Save after a change) [server].</summary>
    public Dictionary<string, string> MatchLeaders(string guild)
    {
        if (!_store.MatchLeaders.TryGetValue(guild, out Dictionary<string, string>? teams)) _store.MatchLeaders[guild] = teams = new(StringComparer.OrdinalIgnoreCase);
        else if (!Equals(teams.Comparer, StringComparer.OrdinalIgnoreCase)) _store.MatchLeaders[guild] = teams = new(teams, StringComparer.OrdinalIgnoreCase);
        return teams;
    }

    /// <summary>The team a named leader leads (guild, team name), if any guild named him.</summary>
    public (string Guild, string Team)? TeamLedBy(string leader)
    {
        foreach ((string guild, Dictionary<string, string> teams) in _store.MatchLeaders)
            foreach ((string team, string name) in teams)
                if (name.Equals(leader, StringComparison.OrdinalIgnoreCase)) return (guild, team);
        return null;
    }

    // ---------------------------------------------------------------- arena cups

    /// <summary>Finished cups kept [server].</summary>
    public const int CupHistoryLimit = 50;

    public List<ArenaCup> Cups => _store.Cups;

    public ArenaCup NewCup(int type, long startsAt)
    {
        var cup = new ArenaCup { Id = _store.NextCup++, Type = type, State = ArenaCup.Signup, OpenedAt = GameClock.UnixSeconds, StartsAt = startsAt };
        _store.Cups.Add(cup);
        int done = _store.Cups.Count(c => c.State == ArenaCup.Done);
        if (done > CupHistoryLimit) _store.Cups.Remove(_store.Cups.First(c => c.State == ArenaCup.Done));
        Save();
        return cup;
    }

    public ArenaResult RecordMatch(int type, IEnumerable<string> sideA, IEnumerable<string> sideB, int winner, int knockOutsA, int knockOutsB,
        int cup = 0, int unit = 0, string labelA = "", string labelB = "")
    {
        var result = new ArenaResult
        {
            Id = _store.NextMatch++, Type = type, At = GameClock.UnixSeconds, SideA = sideA.ToList(), SideB = sideB.ToList(),
            Winner = winner, KnockOutsA = knockOutsA, KnockOutsB = knockOutsB, Cup = cup, Unit = unit, LabelA = labelA, LabelB = labelB,
        };
        _store.Arena.Add(result);
        if (_store.Arena.Count > ArenaHistoryLimit) _store.Arena.RemoveRange(0, _store.Arena.Count - ArenaHistoryLimit);
        Save();
        return result;
    }

    // ---------------------------------------------------------------- auction house

    public IReadOnlyList<AuctionLot> Lots => _store.Lots;

    public AuctionLot? Lot(int id) => _store.Lots.FirstOrDefault(l => l.Id == id);

    /// <summary>
    /// Puts a lot up for &lt;paramref name="hours"/&gt;. &lt;paramref name="listedAt"/&gt; (unix seconds, 0 = now) dates a lot listed in
    /// a simulated past (a population bot's head start or catch-up), so it expires on that timeline and not 24 h from now.
    /// </summary>
    /// <summary>Changes made with save: false (the population's simulation, many a minute) go to the disk with the next write of
    /// the characters, at the latest with BotPopulation's periodic save.</summary>
    public void Flush()
    {
        Economy.MarketLedger.Of(_context).SaveIfDirty();
        _context.Accounts.Save();
    }

    public AuctionLot List(string seller, string item, int photo, int amount, long price, int hours = 24, string password = "", long listedAt = 0, bool save = true,
        ItemStack? copy = null)
    {
        long now = listedAt > 0 ? listedAt : GameClock.UnixSeconds;
        var lot = new AuctionLot
        {
            Id = _store.NextLot++, Seller = seller, Item = item, Photo = photo, Amount = amount, Price = price, ListedAt = now,
            ExpiresAt = now + hours * 3600L, Password = password,
            Bonus = copy?.Bonus is { Count: > 0 } bonus ? new(bonus) : null, Wear = copy?.Wear ?? 0, MaxLoss = copy?.MaxLoss ?? 0, FullPrice = copy?.FullPrice == true, Found = copy?.Found == true,
            Pet = copy?.Pet?.Clone(), Maps = copy?.Maps,
        };
        _store.Lots.Add(lot);
        if (save) Save(); else Touch();
        return lot;
    }

    /// <summary>Marks lots changed in place (the market re-prices bots' lots) for the next <see cref="Flush"/>.</summary>
    public void Touch() => _file.Touch();

    /// <summary>A buyer takes &lt;amount&gt; pieces; an emptied lot is removed. The sale goes into the market ledger
    /// (&lt;paramref name="at"/&gt;: unix seconds of a simulated sale, 0 = the ledger clock).</summary>
    public void Sell(AuctionLot lot, int amount, bool save = true, string buyer = "", long at = 0)
    {
        Economy.MarketLedger.Of(_context).Record(Economy.MarketLedger.Auction, lot.Item, Math.Min(amount, lot.Amount), lot.Price, 0, lot.Seller, buyer, at,
            lot.HasQuality ? lot.Copy(1) : null);
        lot.Maps?.RemoveRange(0, Math.Min(amount, lot.Maps.Count));
        lot.Amount -= amount;
        if (lot.Amount <= 0) _store.Lots.Remove(lot);
        if (save) Save(); else Touch();
    }

    /// <summary>
    /// Lots past their hours go back to the seller as a parcel from the "Auction House" (the mail window's received articles),
    /// online or not [server]. Checked whenever someone uses the auction house and at every world entry.
    /// The bots' auction errands (ActivitySimulator) check it too, hundreds of times while the population catches up on a
    /// fresh start: the Info log gets one summary line per <see cref="ExpirySummarySeconds"/> (the first expiry of a window
    /// starts it, the next check after it ends writes the total); the lots themselves are Debug lines.
    /// </summary>
    public int ExpireLots()
    {
        long now = GameClock.UnixSeconds;
        // The bots' errands call this thousands of times while a fresh population catches up (43,333 lots in 138 s in the third
        // test build): one pass that copies nothing when nothing is due, and one removal instead of a search per lot.
        List<AuctionLot>? expired = null;
        foreach (AuctionLot lot in _store.Lots)
            if (lot.ExpiresAt > 0 && lot.ExpiresAt <= now) (expired ??= []).Add(lot);
        if (expired == null)
        {
            SummarizeExpiry(0, now);
            return 0;
        }
        _store.Lots.RemoveAll(l => l.ExpiresAt > 0 && l.ExpiresAt <= now);
        foreach (AuctionLot lot in expired)
        {
            CharacterRecord? seller = MailDirectory.Find(_context, lot.Seller);
            if (seller == null) continue;
            seller.Parcels.Add(new ParcelEntry
            {
                Sender = "Auction House", Date = GameClock.Now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
                Message = "Your lot was not sold.", View = ViewId.BagItems,
                Item = lot.Copy(lot.Amount),
            });
            ClientSession? online = _context.World.FindPlayer(seller.Name);
            if (online != null)
            {
                online.SendParcels();
                online.Send(Protocol.Packets.ChatPackets.Script(0, "HaveRecvItem"), "(parcel waiting)");
                online.SystemMessage($"Auction house: your {_context.Data.NameOf(lot.Item)} did not sell and comes back by parcel.", SystemMessageKind.System);
            }
            // one line per lot only at Debug: a long downtime expires thousands of bot lots at startup
            Log.Debug("Systems070", $"auction lot {lot.Id} of {lot.Seller} expired");
        }
        if (expired.Count > 0)
        {
            Save();
            _context.Accounts.Save();
        }
        SummarizeExpiry(expired.Count, now);
        return expired.Count;
    }

    /// <summary>Seconds one Info summary of expired lots covers (ExpireLots).</summary>
    public const int ExpirySummarySeconds = 60;
    private int _expiredUnreported;
    private int _expiryChecks;
    private long _expiryWindowStart;

    private void SummarizeExpiry(int count, long now)
    {
        if (count > 0 && _expiredUnreported == 0) _expiryWindowStart = now;
        _expiredUnreported += count;
        if (count > 0) _expiryChecks++;
        if (_expiredUnreported == 0 || now - _expiryWindowStart < ExpirySummarySeconds) return;
        Log.Info("Systems070", $"auction: {_expiredUnreported} unsold lot(s) expired in {_expiryChecks} check(s) over the last " +
            $"{Math.Max(1, now - _expiryWindowStart)} s and went back to their sellers by parcel");
        _expiredUnreported = 0;
        _expiryChecks = 0;
    }

    public void Remove(AuctionLot lot)
    {
        _store.Lots.Remove(lot);
        Save();
    }

    /// <summary>Pays a sale into the seller's bank (online or not), minus the house's cut.</summary>
    public long PaySeller(AuctionLot lot, long price, bool save = true)
    {
        long net = price - price * AuctionCutPercent / 100;
        ClientSession? online = _context.World.Sessions.FirstOrDefault(s => s.InWorld && s.Name.Equals(lot.Seller, StringComparison.OrdinalIgnoreCase));
        CharacterRecord? record = online?.Character ?? _context.Accounts.AllCharacters().FirstOrDefault(c => c.Name.Equals(lot.Seller, StringComparison.OrdinalIgnoreCase));
        if (record == null) return 0;
        record.Bank = (int)Math.Min(int.MaxValue, record.Bank + net);
        AchievementMeasures.Count(record, "lot");
        if (online != null)
        {
            online.SetProperty("BankMoney", record.Bank);
            online.SystemMessage($"Auction house: your {_context.Data.NameOf(lot.Item)} sold for {price:N0} silver coins; {net:N0} were paid into your bank.", SystemMessageKind.System);
        }
        if (save) _context.Accounts.Save();
        return net;
    }
}
