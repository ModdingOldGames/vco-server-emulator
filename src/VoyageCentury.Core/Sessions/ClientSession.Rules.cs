using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    public const int SeaStanceGuard = 1;
    public const int SeaStancePursuit = 2;
    public const int SeaStanceFullSpeed = 3;
    public const int ChatLength = 64;

    /// <summary>
    /// Letters in one line of a bot. 0.70's 64 is the size of the box a player types in; a bot types in none. Its line stays
    /// whole, so that it is translated as one text (LocalizedPackets) and the chat window wraps it between words.
    /// </summary>
    public const int BotChatLength = OpenVCO.Bots.BotContext.WholeLineLength;
    public const int LeaveSceneLockSeconds = 30;
    public const string ProvisionItem = "IDName00004590";

    private const int ChatSlackMilliseconds = 250;
    private const int CourseChangeTenths = 50;

    private static readonly Dictionary<string, (string Label, int Milliseconds)> ChatIntervals = new()
    {
        ["say"] = ("Normal", 2000),
        ["whisper"] = ("Private Chat", 1000),
        ["world"] = ("Public Chat", 30000),
        ["team"] = ("Team", 1000),
        ["city"] = ("City", 2000),
        ["guild"] = ("Guild Speech", 2000),
        ["guildnotice"] = ("Guild Bulletin", 2000),
        ["department"] = ("Department Speech", 2000),
        ["departmentnotice"] = ("Department Bulletin", 2000),
    };

    private readonly Dictionary<string, long> _chatAt = [];
    private readonly Dictionary<string, long> _stateUntil = [];
    private readonly Dictionary<int, long> _coolingUntil = [];
    private long _attackedAt;
    private long _seaStanceUntil;
    private int _healPool;
    private int _spPool;
    private int _supplyClock;
    /// <summary>Provisions owed by the meals so far that did not make a whole one (lowered sails, small crews).</summary>
    private double _supplyOwed;
    private int _starvingMeals;
    private int _voyageClock;
    private int _overflowStored;
    private bool _warehouseOpen;
    private bool _suppliesWarned, _suppliesLowWarned;
    /// <summary>A meal came round at sea with no provisions aboard: the ship makes only MinimumSpeed and earns no voyage
    /// experience until provisions are aboard again (52pk guide, research-070 v6/rules_found.csv row 41 and v5
    /// rules_found_a/b row 41: "with no provisions the ship sails at minimum speed and gets no voyage experience").</summary>
    public bool Starving { get; private set; }
    private bool _overflowAnnounced;
    private int _shipLoadSent = -1;
    private int _shipLoadMaxSent = -1;

    public int Sp { get; private set; } = 100;

    public int MaxSp { get; private set; } = 100;

    public int SeaStance { get; private set; }

    public int SeaTarget { get; set; }

    public bool WarehouseOpen => _warehouseOpen;

    public float EffectiveSail => SeaStance == SeaStanceGuard ? SailLowest : Sail;

    public float SeaStanceSpeedFactor => SeaStance switch
    {
        // Strengthens Chase (+N %) and Speed Acceleration (+5 % a level) [route passives].
        SeaStancePursuit => MathF.Max(1f, Sea.Data.Rules.PursuitSpeedFactor) * (100f + (float)RouteValue("WORK_USKILL_QHZJ")) / 100f,
        SeaStanceFullSpeed => MathF.Max(1f, Sea.Data.Rules.FullSpeedFactor) * (100f + 5f * WorkStuntLevel("WORK_USKILL_QHQS")) / 100f,
        _ => 1f,
    };

    public int ShipLoadMax => TradeRules.HoldLoadMax(ActiveShipType.Load, Yard.Rules.StructureLoad, ActiveShip.LevelLoad, FittedFigurehead?.Load ?? 0, UniqueSkillLevel("US_HALIEUTICS2"));

    /// <summary>What lies in the ship: her pages and the cabin (and provisions an old save still has in the bag, which are stowed at
    /// world entry). Trade goods in the bag weigh on the captain (RefreshLoad).</summary>
    public int ShipLoad => Character.Items == null ? 0 : (int)MathF.Round(ShipLoadExact);

    /// <summary>The ship's load before rounding. A catch of trade goods on the Article page (Fish, Salmon) weighs what such a find
    /// weighs in the bag (<see cref="ItemCatalog.CarriedWeight"/>), so the hold carries it as the bag did (ClientSession.FishHold).</summary>
    private float ShipLoadExact => Character.Items == null ? 0
        : Items.Values.Where(item => item.Name == ProvisionItem).Sum(Weight)
            + Bags.Where(pair => IsShipHold(pair.Key)).Sum(pair => pair.Value.Values.Sum(item => pair.Key == ViewId.ShipArticle ? CarriedWeight(item) : Weight(item)))
            + (Character.ShipMine?.Amount ?? 0) * MountedMineWeight;

    public void SetSp(int sp)
    {
        Sp = Math.Clamp(sp, 0, MaxSp);
        SetProperty("SP", Sp);
        SetProperty("RatioSP", 100 * Sp / Math.Max(1, MaxSp), visibleToOthers: true);
    }

    public int WarehouseSlots => WarehouseSpace.Slots(Character, Rule.Economy);

    public float WarehouseLoadMax => Rule.Economy.WarehouseLoad + Character.WarehouseLoad;

    public void RefreshStats()
    {
        Dictionary<string, int> before = StatProperties.ToDictionary(name => name, name => Properties.Int(name, -1));
        ComputeStats();
        if (!InWorld) return;
        foreach (string name in StatProperties)
        {
            if (Properties.Int(name) != before[name]) SetProperty(name, Properties[name], visibleToOthers: name is "MaxHP" or "Level");
        }
        if (Properties.Int("MaxHP") != before["MaxHP"]) SetHp(Hp);
        if (Properties.Int("MaxSP") != before["MaxSP"]) SetSp(Sp);
        string fighting = FightingSkill();
        if (Properties.Text("FightSkill") != fighting) SetKnownProperty("FightSkill", fighting);
        RefreshLoad();
        RefreshStallLimits();   // the Eloquence outfits
        RefreshLevelQuests();
        StoriesAfterLevel();
        RefreshItemSkills();
    }

    public string CityName => Context.Data.CityKeyOf(Scene);

    /// <summary>GM /weather overrides for this session's scene state (null = world value).</summary>
    public int? WeatherOverride { get; set; }
    public float? WindLevelOverride { get; set; }
    public int? HourOverride { get; set; }

    public void SendSceneState(GameTime time)
    {
        if (!InWorld) return;
        Send(SceneStatePacket(time), "(time, weather, wind)");
    }

    private byte[] SceneStatePacket(GameTime time)
    {
        if (HourOverride is int hour) time = time with { Hour = hour };
        // a colony's scenes carry no map name in the client data: the colony's name from the server's records
        if (ColonyDirectory.Of(Context).ColonyAt(this) is { } colony)
        {
            string name = ColonyDirectory.DisplayName(colony);
            return ScenePackets.SceneState(time, WeatherOverride ?? WorldSettings.Weather, name, WindLevelOverride ?? Sea.Data.Rules.Wind.LandLevel, sceneName: name);
        }
        // in the storm scene (ClientSession.Storm): the storm sky and a gale, unless a GM override says otherwise; every
        // other scene keeps its own weather (the land fog of WeatherType 5 once washed Sicily Beach out white)
        bool storm = InStorm;
        int weather = WeatherOverride ?? (storm ? StormRule.WeatherType : WorldSettings.Weather);
        // the wind model's level and direction at sea (SeaWind: BBO's 5-9 on the high seas), a breeze on land
        (float wind, float orient) = SceneWind(storm);
        // the city's own weather, unless a GM looks at a fixed WeatherType (/weather <type>, /devstate weather=)
        (string cityWeather, int? cityType) = WeatherOverride == null && BattlefieldSceneName == null ? CityWeather.Of(Context).SceneState(Scene, Copy) : ("", null);
        // the boarding deck (1016014): its files are a Barcelona instance's and give it no map name, so the ribbon read
        // "Barcelona"; 0.70 names the scene nowhere (map/1016014.ini has no name, switchscene.ini only its loading picture)
        if (Scene == BoardingDirectory.Of(Context).DeckScene)
            return ScenePackets.SceneState(time, weather, "", wind, orient, sceneName: BoardingDirectory.DeckSceneName, snow: false);
        return ScenePackets.SceneState(time, cityType ?? weather, CityName, wind, orient, sceneName: BattlefieldSceneName ?? Context.Data.SceneNameKeyOf(Scene),
            snow: HolidaySnowFalls(Context, Scene, Copy), cityWeather: cityWeather);
    }

    public void TickSecond(long tick)
    {
        if (!InWorld) return;
        TickBattleMusic();
        if (AwaitingReturn)
        {
            PublishPartyStatus();
            return;
        }
        long now = GameClock.TickCount64;
        foreach (string state in _stateUntil.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToList()) EndState(state);
        if (SeaStance != 0 && now >= _seaStanceUntil) ClearSeaStance();
        PulsePotions();
        TickBuffs();
        TickSwiftStride();
        ShowWeaponsAway();
        TickHolidaySnow();
        if (AtSea && !SeaSunk)
        {
            // BBO: the crew eats on the high seas only (628 of 628 meals on map 1000001; none in hours of Crete battlefield,
            // pirate battles and smuggler instances, docs/research/bbo-deep/sea.md)
            if (OnOcean) ConsumeSupplies();
            GainVoyageExperience();
        }
        else _voyageClock = 0;
        TickStorm();
        TickShipVoyage();
        TickWorldPorts();
        TickSalvage();
        TickDiscoveryExpedition(now);
        if (AtSea) TickDiscoveryGlint(now);
        else TickLandSurvey();
        TickSeaExits();
        if (tick % AutosaveSeconds == 0) Save();
        RefreshSupplies();
        RefreshLoad();
        RefreshActionSet();
        if (tick % Math.Max(1, Rule.Character.RegenerationSeconds) == 0) Regenerate();
        FlushExperienceFloater();
        TickPvp();
        TickPet(tick);
        TickFashion(tick);
        RefreshSelectionFunctions();
        RefreshGuardLook();
        PublishPartyStatus();
        TickPartySupport();
        TickWalkAway();
        TickAchievements(tick);
    }

    public bool ChatAllowed(string channel, ref string text)
    {
        if (IsBot) text = Commands.TypedText.Cut(text, BotChatLength);
        else if (text.Length > ChatLength)
        {
            text = Commands.TypedText.Cut(text, ChatLength);
            SystemMessage($"You can only enter {ChatLength} letters in the Chat Text Box, so your message was shortened.", SystemMessageKind.Prompt);
        }
        if (!ChatIntervals.TryGetValue(channel, out (string Label, int Milliseconds) rule)) return true;
        long now = GameClock.TickCount64;
        if (_chatAt.TryGetValue(channel, out long last) && now - last < rule.Milliseconds - ChatSlackMilliseconds)
        {
            long wait = (rule.Milliseconds - (now - last) + 999) / 1000;
            SystemMessage($"In the {rule.Label} channel you can write once every {rule.Milliseconds / 1000} seconds. "
                + (wait == 1 ? "Please wait 1 more second to speak." : $"Please wait {wait} more seconds to speak."), SystemMessageKind.Prompt);
            return false;
        }
        _chatAt[channel] = now;
        return true;
    }

    public void MarkAttacked()
    {
        _attackedAt = GameClock.TickCount64;
        StopSmoking();
        // being hit breaks a pet capture [IGG 2007 FAQ]
        InterruptCapture("You were attacked: the capture failed.");
        // and Resipiscence (0.70 Suspend.ini [Resipiscence1]: "stopped if the player ... be attacked")
        InterruptResipiscence("you were attacked");
    }

    /// <summary>When the player was last attacked (GameClock.TickCount64; 0 = not since the scene was entered).</summary>
    public long AttackedAt => _attackedAt;

    /// <summary>How long it still takes until he may leave after the last attack on him.</summary>
    private TimeSpan LockedFor
        => _attackedAt == 0 ? TimeSpan.Zero : TimeSpan.FromMilliseconds(Math.Max(0, LeaveSceneLockSeconds * 1000L - (GameClock.TickCount64 - _attackedAt)));

    public bool SceneLocked()
    {
        if (PrisonLocked()) return true;
        if (_attackedAt == 0) return false;
        long left = LeaveSceneLockSeconds * 1000L - (GameClock.TickCount64 - _attackedAt);
        if (left <= 0) return false;
        SystemMessage($"You are allowed to leave if you can keep {LeaveSceneLockSeconds} seconds without being attacked "
            + $"({(left + 999) / 1000} to go).", SystemMessageKind.Prompt);
        return true;
    }

    public void ResetSceneState()
    {
        SeaStance = 0;
        _seaStanceUntil = 0;
        _attackedAt = 0;
        SeaTarget = 0;
        CloseWarehouse();
    }

    public void StartSeaStance(int stance, int seconds)
    {
        StopPursuitChase();
        SeaStance = stance;
        _seaStanceUntil = GameClock.TickCount64 + seconds * 1000L;
        SendSeaStance();
        ReissueShipMove("sea stance");
    }

    public void ClearSeaStance(bool reissue = true)
    {
        if (SeaStance == 0) return;
        StopPursuitChase();
        SeaStance = 0;
        _seaStanceUntil = 0;
        if (!InWorld || !AtSea) return;
        SendSeaStance();
        if (reissue) ReissueShipMove("sea stance ends");
    }

    public bool FiringEndsFullSpeed()
    {
        if (SeaStance != SeaStanceFullSpeed) return false;
        ClearSeaStance();
        SystemMessage("No attack is allowed at Full Speed. Full Speed was cancelled.", SystemMessageKind.Prompt);
        return true;
    }

    private bool _tooHeavySaid;

    /// <summary>Why the captain walks: said once when his load passes the running limit, also at world entry, and again only after he
    /// was under it. Not at sea, where nobody walks: there it waits for the landing.</summary>
    private void SayTooHeavy()
    {
        if (!Overloaded) _tooHeavySaid = false;
        else if (!_tooHeavySaid && !IsBot && !AtSea && InWorld)
        {
            _tooHeavySaid = true;
            SystemMessage("You carry too much to run. Sell or throw away some of it.", SystemMessageKind.Prompt);
        }
    }

    public void RefreshLoad()
    {
        if (Character.Items == null || Character.Bags == null) return;
        float carried = Items.Values.Where(item => item.Name != ProvisionItem).Sum(CarriedWeight)
            + Bags.Where(pair => !IsShipHold(pair.Key)).SelectMany(pair => pair.Value.Values).Sum(CarriedWeight);
        float most = Rule.Character.BaseLoad + Rule.Character.LoadPerPracticeStuntLevel * StuntLevels(LoadStunts) + WornSum("AddMaxLoad");
        if (Convert.ToSingle(Properties.GetValueOrDefault("Load", -1f)) != carried) SetProperty("Load", carried);
        if (Convert.ToSingle(Properties.GetValueOrDefault("LoadMax", -1f)) != most) SetProperty("LoadMax", most);
        SayTooHeavy();
        SendPackState();
        int hold = ShipLoad;
        int holdMax = ShipLoadMax;
        if (hold == _shipLoadSent && holdMax == _shipLoadMaxSent) return;
        _shipLoadSent = hold;
        _shipLoadMaxSent = holdMax;
        PropertyBag update = SeaPackets.Known(new PropertyBag { ["S/Load"] = hold, ["S/LoadMax"] = holdMax });
        if (update.Count > 0) Send(ViewPackets.UpdateItem(ViewId.Ship, 1, update), "(ship load)");
    }

    /// <summary>The ship sheet's provisions lines (Suspend.ini: "Each Time Decrease ${SupplyCost}", "Total Provisions
    /// ${SupplySum}", "Last for ${SupplyDay} days at sea"), at full sail, so they hold still while she sails, turns or lies
    /// at anchor (what is eaten follows the sail, MealProvisions); the client's provisions icon shows while SupplyDay is below 3
    /// (0.70) or SupplyMinutes is above 0 (<see cref="WatchProvisions"/>).</summary>
    public void RefreshSupplies()
    {
        if (Character.Items == null) return;
        int sum = ProvisionsAboard;
        int cost = SupplyCost;
        int days = FullSailDays(sum);
        if (Properties.Int("SupplySum", -1) != sum) SetProperty("SupplySum", sum);
        if (Properties.Int("SupplyCost", -1) != cost) SetProperty("SupplyCost", cost);
        if (Properties.Int("SupplyDay", -1) != days) SetProperty("SupplyDay", days);
        if (sum > 0) { _suppliesWarned = false; Starving = false; }
        if (days >= 2) _suppliesLowWarned = false;
        WatchProvisions(sum, days);
    }

    private readonly ProvisionWatch _provisionWatch = new();

    /// <summary>0.70's provisions icon shows while SupplyDay is below this (wn_3dwnd role class).</summary>
    private const int OriginalLowSupplyDays = 3;

    /// <summary>The early warning (<see cref="ProvisionWatch"/>): property SupplyMinutes holds the minutes the food lasts at the
    /// present sail while it stands, else 0; the chat tells it once a leg.</summary>
    private void WatchProvisions(int sum, int days)
    {
        int shown = 0;
        if (!AtSea)
        {
            // the deck of a boarded ship is no port: the leg goes on
            if (!OnBoardingDeck) _provisionWatch.InPort();
        }
        else if (Mover != null && !SeaSunk)
        {
            double minute = MealProvisions * 60.0 / Math.Max(1, Sea.Data.Rules.SupplyMealSeconds);
            double weight = ItemCatalog.Weight(ProvisionItem);
            double left = sum / minute, hold = weight > 0 ? ShipLoadMax / weight / minute : double.MaxValue;
            bool tell = _provisionWatch.Look(Sea.Data.Rules, left, hold, days < OriginalLowSupplyDays, GameClock.TickCount64);
            if (_provisionWatch.On && sum > 0) shown = Math.Max(1, (int)Math.Round(left));
            if (tell) SystemMessage($"Your provisions will last about {shown} min at this speed. Buy more in the next port.", SystemMessageKind.Prompt);
        }
        if (Properties.Int("SupplyMinutes") != shown) SetProperty("SupplyMinutes", shown);
    }

    /// <summary>Provisions one meal costs at full sail: one per SailorsPerProvision sailors, wounded ones included, rounded up.</summary>
    public int SupplyCost
    {
        get
        {
            int sailors = Math.Max(1, Sea.Data.Rules.SailorsPerProvision);
            return Math.Max(1, (Character.Sailors + Character.SailorsWounded + sailors - 1) / sailors);
        }
    }

    /// <summary>The ship sheet's "Last for N days at sea" (SupplyDay) for <paramref name="provisions"/> at full sail: BBO shows
    /// ceil(provisions / (SupplyCost x SupplyDayMeals)), two meals a "day" (1,748 of 1,749 readings).</summary>
    private int FullSailDays(int provisions)
        => (int)Math.Ceiling(provisions / (Math.Max(1.0, SupplyCost) * Math.Max(1, Sea.Data.Rules.SupplyDayMeals)));

    /// <summary>Meals of the crew in a game day (SupplyDaySeconds / SupplyMealSeconds: 48).</summary>
    public int MealsPerDay => Math.Max(1, Sea.Data.Rules.SupplyDaySeconds / Math.Max(1, Sea.Data.Rules.SupplyMealSeconds));

    /// <summary>
    /// Provisions the next meal costs (a fraction: the remainder is carried to the next meal): the crew over
    /// SailorsPerProvision, times the sail share. Full sail eats it all, the sails all the way down LowSailSupplyPercent, the
    /// levels in between in proportion (17173 2007; IGG 2009 "lower the sail ... decrease the provision consumption"). A ship
    /// that is not under way has her sails down; in port the full-sail figure is shown.
    /// </summary>
    public double MealProvisions
    {
        get
        {
            int perProvision = Math.Max(1, Sea.Data.Rules.SailorsPerProvision);
            double crew = Math.Max(1, Character.Sailors + Character.SailorsWounded);
            double low = Math.Clamp(Sea.Data.Rules.LowSailSupplyPercent, 0, 100) / 100.0;
            double share = 1.0;
            if (AtSea && Mover != null)
            {
                float sail = Mover.SpeedNow > 0f ? EffectiveSail : SailLowest;
                share = low + (1.0 - low) * Math.Clamp((sail - SailLowest) / (1f - SailLowest), 0f, 1f);
            }
            return crew / perProvision * share;
        }
    }

    /// <summary>The open box is the account's shared storage rather than the character's warehouse.</summary>
    private bool _sharedStore;

    /// <summary>The account's shared storage: one box for every character of the account, at any banker.</summary>
    public Dictionary<int, ItemStack> SharedStorage => Persistent && Account.Length > 0 ? Context.Accounts.SharedStorage(Account) : _localShared;
    private readonly Dictionary<int, ItemStack> _localShared = [];

    /// <summary>The box the warehouse view shows now.</summary>
    private Dictionary<int, ItemStack> OpenStore => _sharedStore ? SharedStorage : Character.Warehouse;

    private int OpenStoreSlots => _sharedStore ? Rule.Economy.SharedStorageSlots : WarehouseSlots;

    public void OpenWarehouse(int npc, bool shared = false)
    {
        CloseShop();
        if (_warehouseOpen && _sharedStore != shared) CloseWarehouse();
        if (!_warehouseOpen)
        {
            _warehouseOpen = true;
            _sharedStore = shared;
            Dictionary<int, ItemStack> store = OpenStore;
            int capacity = Math.Max(OpenStoreSlots, store.Count == 0 ? 0 : store.Keys.Max());
            Send(ViewPackets.Create(ViewId.Warehouse, capacity), shared ? "(shared storage view)" : "(warehouse view)");
            foreach ((int slot, ItemStack item) in store.OrderBy(pair => pair.Key))
                Send(ViewPackets.AddItem(ViewId.Warehouse, slot, ItemProperties(item, slot)), $"(warehouse item {item.Name})");
        }
        SendWarehouseLoad();
        if (shared)
        {
            Send(NpcMenuPacket(npc,
            [
                (DialogueEntry.Text, 0, "Your account storage: every character of your account can open it at any banker or warehouse keeper. "
                    + "Click something in your bag to store it here, click something in the box to take it back. "
                    + (Rule.Economy.SharedStorageLoad > 0 ? $"It holds {Rule.Economy.SharedStorageSlots} stacks within {Rule.Economy.SharedStorageLoad:N0} loads."
                        : $"It holds {Rule.Economy.SharedStorageSlots} stacks, with no weight limit.")),
                (DialogueEntry.Option, (int)DialogueAction.Warehouse, "Open my own warehouse instead"),
                (DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"),
            ]), "(npc dialogue)");
            Log.Info(Tag, $"{Name} opens the shared storage ({OpenStore.Count} stacks)");
            return;
        }
        Send(NpcMenuPacket(npc,
        [
            (DialogueEntry.Text, 0, $"Click something in your bag to store it here. Click something in the warehouse to take it back. "
                + $"It holds {WarehouseSlots} articles within {WarehouseLoadMax:F0} loads in total."),
            .. WarehouseOffers(),
            (DialogueEntry.Option, (int)DialogueAction.SharedStorage, SharedStorageLabel),
            (DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"),
        ]), "(npc dialogue)");
        Log.Info(Tag, $"{Name} opens the warehouse ({Character.Warehouse.Count} stacks)");
    }

    public void CloseWarehouse()
    {
        if (!_warehouseOpen) return;
        _warehouseOpen = false;
        _sharedStore = false;
        Send(ViewPackets.Delete(ViewId.Warehouse), "(close warehouse)");
    }

    public bool OnWarehouseSelect(int view, int how, int index)
    {
        if (!_warehouseOpen || how != 0) return false;
        if (view == ViewId.Warehouse)
        {
            if (Hand != null) StoreHand();
            else WarehouseTake(index, int.MaxValue);
            return true;
        }
        if (view == ViewId.Cargo && Cargo.TryGetValue(index, out ItemStack? goods) && Bought(goods))
        {
            SystemMessage("Trade goods can't be stored. Keep them in your ship's cabin.", SystemMessageKind.Prompt);
            return true;
        }
        if (view == CatchPage && ShipPageStack(index) is { } aboard)
        {
            // the catch (ClientSession.FishHold) is stored straight from the ship's Article page; provisions feed the crew
            if (aboard.Name == ProvisionItem) SystemMessage("Provisions stay aboard: they feed your crew at sea.", SystemMessageKind.Prompt);
            else WarehouseDeposit(view, index, aboard.Amount);
            return true;
        }
        Dictionary<int, ItemStack>? bag = MailBagOf(view);
        if (bag == null || !bag.TryGetValue(index, out ItemStack? item)) return false;
        WarehouseDeposit(view, index, item.Amount);
        return true;
    }

    /// <summary>A stack of the ship's Article page while the hold is in reach (ClientSession.FishHold), else null.</summary>
    private ItemStack? ShipPageStack(int index)
        => HoldInReach() && OwnSlots(CatchPage)!.TryGetValue(index, out ItemStack? stack) ? stack : null;

    public void WarehouseTake(int index, int amount)
    {
        Dictionary<int, ItemStack> store = OpenStore;
        if (!_warehouseOpen || !store.TryGetValue(index, out ItemStack? stored) || amount <= 0) return;
        amount = Math.Min(amount, stored.Amount);
        int view = ItemCatalog.Number(stored.Name, "ItemType") == SeaPackets.ItemTypeEquipment ? ViewId.BagEquip : ViewId.BagItems;
        if (!MailStore(view, Part(stored, amount), "(taken from warehouse)"))
        {
            SystemMessage("Your bag is full.");
            return;
        }
        stored.Maps?.RemoveRange(0, Math.Min(amount, stored.Maps.Count));
        stored.Amount -= amount;
        if (stored.Amount > 0)
        {
            Send(ViewPackets.UpdateItem(ViewId.Warehouse, index, new PropertyBag { ["Amount"] = stored.Amount }), "(warehouse item)");
        }
        else
        {
            store.Remove(index);
            Send(ViewPackets.RemoveItem(ViewId.Warehouse, index), "(warehouse item)");
        }
        SendWarehouseLoad();
        Save();
        Log.Info(Tag, $"{Name} takes {amount} x {stored.Name} from the {(_sharedStore ? "shared storage" : "warehouse")}");
    }

    /// <summary>Stores into the character's warehouse (mail overflow, bag compaction), or into the open box when
    /// <paramref name="openBox"/> (a deposit: the warehouse or the shared storage).</summary>
    public bool WarehouseStore(ItemStack item, bool anySlot = false, bool openBox = false)
    {
        Dictionary<int, ItemStack> stored = openBox ? OpenStore : Character.Warehouse;
        bool shown = _warehouseOpen && ReferenceEquals(stored, OpenStore);
        bool stacks = ItemCatalog.Number(item.Name, "ItemType") != SeaPackets.ItemTypeEquipment && !Economy.ItemQuality.Distinct(item);
        int slot = stacks ? stored.FirstOrDefault(pair => Economy.ItemQuality.TakesMore(pair.Value, item.Name, item.Found)).Key : 0;
        if (slot != 0)
        {
            stored[slot].Amount += item.Amount;
            if (item.Maps != null) (stored[slot].Maps ??= []).AddRange(item.Maps);
            if (shown)
                Send(ViewPackets.UpdateItem(ViewId.Warehouse, slot, new PropertyBag { ["Amount"] = stored[slot].Amount }), "(warehouse item)");
            return true;
        }
        slot = FreeSlot(stored, anySlot ? int.MaxValue - 1 : openBox ? OpenStoreSlots : WarehouseSlots);
        if (slot == 0) return false;
        stored[slot] = item;
        if (shown) Send(ViewPackets.AddItem(ViewId.Warehouse, slot, ItemProperties(item, slot)), "(warehouse item)");
        return true;
    }

    private void StoreHand()
    {
        ItemStack held = Hand!;
        int view = _handView, slot = _handSlot;
        SetHand(null);
        if (TryBagStack(view, slot, out var stock) && stock.Name == held.Name && stock.Amount >= held.Amount)
            WarehouseDeposit(view, slot, held.Amount);
    }

    /// <summary><paramref name="amount"/> pieces of a stack with everything the copy carries: bonus, wear and a whistle's pet.</summary>
    private static ItemStack Part(ItemStack stack, int amount)
    {
        ItemStack part = stack.Clone();
        part.Amount = amount;
        if (part.Maps != null) part.Maps = part.Maps.Take(amount).ToList();
        return part;
    }

    /// <summary>The whistle of the pet that is out stays with its owner (trade, stall, mail, warehouse): says so when true.</summary>
    private bool PetIsOut(ItemStack item)
    {
        if (item.Pet == null || item.Pet != ActivePet) return false;
        SystemMessage("Call your pet back before you give its whistle away.", SystemMessageKind.Prompt);
        return true;
    }

    private void WarehouseDeposit(int view, int index, int amount)
    {
        Dictionary<int, ItemStack> bag = view == CatchPage ? OwnSlots(CatchPage)! : MailBagOf(view)!;
        ItemStack item = bag[index];
        if (PetIsOut(item)) return;
        amount = Math.Clamp(amount, 1, item.Amount);
        if (Hand != null && Hand.Name == item.Name) SetHand(null);
        float room = OpenStoreLoadMax - OpenStore.Values.Sum(CarriedWeight);
        float unit = ItemCatalog.CarriedWeight(item.Name);
        if (unit > 0 && unit * amount > room)
        {
            amount = (int)(room / unit);
            if (amount <= 0)
            {
                SystemMessage($"Your {(_sharedStore ? "shared storage" : "warehouse")} cannot hold more than {OpenStoreLoadMax:F0} loads.");
                return;
            }
        }
        ItemStack part = WithReadings(Part(item, amount));
        if (!WarehouseStore(part, openBox: true))
        {
            KeepReadings(part);
            SystemMessage(_sharedStore ? "Your shared storage is full." : "Your warehouse is full.");
            return;
        }
        if (view == CatchPage)
        {
            TakeFrom(view, index, amount, "(stored in warehouse)");
            RefreshLoad();
        }
        else MailTake(view, index, amount, "(stored in warehouse)");
        SendWarehouseLoad();
        Save();
        Log.Info(Tag, $"{Name} stores {amount} x {item.Name} in the {(_sharedStore ? "shared storage" : "warehouse")}");
    }

    private void SendWarehouseLoad()
    {
        float load = OpenStore.Values.Sum(CarriedWeight); // as in the bag, where everything in a box came from
        SetKnownProperty("BoxLoad", load);
        SetKnownProperty("BoxMaxLoad", _sharedStore ? Math.Max(OpenStoreLoadMax == float.MaxValue ? load + 100000f : OpenStoreLoadMax, load) : WarehouseLoadMax);
    }

    /// <summary>Load limit of the open box: the warehouse's, or the shared storage's (Economy.SharedStorageLoad; 0 = none).
    /// A box already over it (contents stored before the limit) keeps everything; deposits wait until it is below.</summary>
    private float OpenStoreLoadMax => !_sharedStore ? WarehouseLoadMax : Rule.Economy.SharedStorageLoad > 0 ? Rule.Economy.SharedStorageLoad : float.MaxValue;

    private void CompactBags()
    {
        var tabs = new List<Dictionary<int, ItemStack>> { Items, Bags[ViewId.BagEquip], Bags[ViewId.BagArticle] };
        foreach (Dictionary<int, ItemStack> tab in tabs) Compact(tab, BagCapacity, null);
        Compact(Bags[ViewId.Equipped], ViewId.EquippedSlots, Bags[ViewId.BagEquip]);
        SplitGearStacks();
        if (_overflowStored > 0) Log.Info(Tag, $"{Name}: {_overflowStored} stack(s) did not fit the bag and were moved to the warehouse");
    }

    private void Compact(Dictionary<int, ItemStack> slots, int capacity, Dictionary<int, ItemStack>? spill)
    {
        foreach (int slot in slots.Keys.Where(key => key < 1 || key > capacity).Order().ToList())
        {
            ItemStack item = slots[slot];
            slots.Remove(slot);
            int free = FreeSlot(slots, capacity);
            if (free != 0)
            {
                slots[free] = item;
                continue;
            }
            free = spill == null ? 0 : FreeSlot(spill, BagCapacity);
            if (free != 0)
            {
                spill![free] = item;
                continue;
            }
            WarehouseStore(item, anySlot: true);
            _overflowStored++;
        }
    }

    private void AnnounceOverflow()
    {
        if (_overflowAnnounced) return;
        _overflowAnnounced = true;
        RehomeThrowers();
        if (_overflowStored > 0)
            SystemMessage($"Your bag holds {BagCapacity} articles per tab. {_overflowStored} stack(s) that did not fit were moved to your warehouse.");
        foreach ((string item, bool bag) in _takenOff)
        {
            string name = ItemLabel(item);
            if (ItemCatalog.Text(item, "WearProp") == "Badge" && !Auxiliary(item))
                SystemMessage(bag ? $"You can wear only one badge at a time. {name} was moved to your bag." : $"You can wear only one badge at a time. {name} was moved to your warehouse.");
            else
                SystemMessage(bag ? $"{name} has no free cell on your character any more and was moved to your bag." : $"{name} has no free cell on your character any more and was moved to your warehouse.");
        }
        _takenOff.Clear();
    }

    private void StartState(string name, int seconds)
    {
        _stateUntil[name] = GameClock.TickCount64 + seconds * 1000L;
        SetKnownProperty(name, 1);
        if (StatStates.Contains(name)) RefreshStats();
    }

    private bool StateActive(string name) => _stateUntil.TryGetValue(name, out long until) && until > GameClock.TickCount64;

    private void EndState(string name)
    {
        if (!_stateUntil.Remove(name)) return;
        SetKnownProperty(name, 0);
        if (StatStates.Contains(name)) RefreshStats();
    }

    private void SendSeaStance()
    {
        PropertyBag update = SeaPackets.Known(new PropertyBag { ["MarineStrategy"] = SeaStance, ["ShipSpeedAdj"] = EffectiveSail });
        if (update.Count == 0) return;
        Send(ScenePackets.ObjectProperties(ProtocolConstants.SelfObjectId, update), "(sea stance)");
        update.Remove("ShipSpeedAdj");
        if (update.Count > 0) ToOthers(ScenePackets.ObjectProperties(ObjectId, update), $"({Name} sea stance)");
    }

    private bool OnCourseChanged(int before, int after)
    {
        if (!AtSea)
        {
            // Enhanced Defensive Stance / Enhanced Kiss of the Holy Gun (route passives): the stance holds while moving.
            if (WorkStuntLevel("WORK_USKILL_QLFS") <= 0) EndState("IsUSAxe3");
            if (WorkStuntLevel("WORK_USKILL_SQZW") <= 0) EndState("IsUSShot4");
            return false;
        }
        PotshotMoved();
        if (SeaStance is not (SeaStancePursuit or SeaStanceFullSpeed)) return false;
        int turned = Math.Abs(after - before) % 3600;
        if (Math.Min(turned, 3600 - turned) <= CourseChangeTenths) return false;
        ClearSeaStance(reissue: false);
        SystemMessage("You changed course and lost your speed.", SystemMessageKind.Prompt);
        return true;
    }

    private int ShipEquipmentArmType(int slot)
    {
        if (slot == SeaPackets.LeftCannonSlot) return Character.CannonsLeft > 0 ? SeaPackets.CannonArmType : -1;
        if (slot == SeaPackets.RightCannonSlot) return Character.CannonsRight > 0 ? SeaPackets.CannonArmType : -1;
        if (slot == RamItemSlot) return Character.ShipRam.Length > 0 ? RamArmType : -1;
        if (slot == HookSlot) return Character.ShipHook.Length > 0 ? ShipArmHook : -1;
        return -1;
    }

    /// <summary>
    /// Colour of the rising heal number (3DA info "+N", colo): green, the same INTERFACE bitmap font and the same rise as the
    /// damage numbers (the client draws every 3DA text alike). The original server's value is not in the 0.70 client files
    /// (wn_3dwnd takes the colour from the message; red only when none is given); green follows the user's memory of the
    /// 2007 game: green for HP, blue for SP (user, 2026-12-11) [estimate].
    /// </summary>
    internal const uint HealColour = 0x00ff00;

    /// <summary>Colour of the rising SP number (potion / refresh pulses): blue (user's memory of the 2007 game) [estimate].</summary>
    internal const uint SpColour = 0x3399ff;

    private void PulsePotions()
    {
        if (_healPool <= 0 && _spPool <= 0) return;
        CharacterRules rules = Rule.Character;
        int pulse = rules.PotionPerSecond + rules.PotionPerHealingLevel * UniqueSkillLevel("US_HEAL");
        int restored = 0;
        if (_healPool > 0)
        {
            int amount = Math.Min(pulse, _healPool);
            _healPool -= amount;
            int before = Hp;
            if (Hp > 0 && Hp < MaxHp) SetHp(Hp + amount);
            restored += Hp - before;
            // Every pulse of a lasting potion shows its rising "+N" over the drinker (seen by him and the players around).
            if (Hp > before) ShowHeal(Hp - before);
            if (_healPool <= 0 || Hp >= MaxHp || Hp <= 0)
            {
                _healPool = 0;
                SetKnownProperty("HealCondition", 0);
            }
        }
        if (_spPool > 0)
        {
            int amount = Math.Min(pulse, _spPool);
            _spPool -= amount;
            int before = Sp;
            if (Sp < MaxSp) SetSp(Sp + amount);
            restored += Sp - before;
            if (Sp > before) ShowHeal(Sp - before, sp: true);
            if (_spPool <= 0 || Sp >= MaxSp)
            {
                _spPool = 0;
                SetKnownProperty("FreshCondition", 0);
            }
        }
        if (restored > 0) GainSkillExperience(Medicine, (long)restored * Rule.Skills.MedicineExperiencePerPoint);
    }

    /// <summary>The heal floater over this player (green HP, blue SP): to himself (object 1) and to everyone who sees him.</summary>
    internal void ShowHeal(int amount, bool sp = false)
    {
        if (amount <= 0) return;
        uint colour = sp ? SpColour : HealColour;
        if (!IsBot) Send(ChatPackets.FloatingText(ProtocolConstants.SelfObjectId, $"+{amount}", colour), "(heal number)");
        ToOthers(ChatPackets.FloatingText(ObjectId, $"+{amount}", colour), "(heal number)");
    }

    private int LastingPotion(int amount) => amount * (100 + 10 * UniqueSkillLevel("US_ALCHEMY3")) / 100;

    private bool ItemCooling(string name)
    {
        int kind = ItemCatalog.Number(name, "CoolingKind");
        if (kind <= 0 || !_coolingUntil.TryGetValue(kind, out long until)) return false;
        long left = until - GameClock.TickCount64;
        if (left <= 0) return false;
        SystemMessage($"That article is cooling down: {(left + 999) / 1000} seconds to go.", SystemMessageKind.Prompt);
        return true;
    }

    private void StartItemCooling(string name)
    {
        int kind = ItemCatalog.Number(name, "CoolingKind");
        int milliseconds = ItemCatalog.Number(name, "CoolTime");
        if (kind <= 0 || milliseconds <= 0) return;
        _coolingUntil[kind] = GameClock.TickCount64 + milliseconds;
        Send(ChatPackets.Script(0, $"ToolCooling {kind} {milliseconds}"), "(item cooldown)");
    }

    /// <summary>Saves the character (and its position) this often, so a killed client or server loses little.</summary>
    private const int AutosaveSeconds = 60;

    /// <summary>
    /// The crew eats a meal every SupplyMealSeconds (30 s) on the high seas (not in sea battles or other sea instances):
    /// MealProvisions, one provision a sailor at full sail (BBO and the 17173 2007 rule), less with the sails lowered or at
    /// anchor, taken from the ship's Article page. Running out
    /// never stops the ship; the crew starves (the slowest speed, no Voyage experience, scurvy) and the captain is told once
    /// a game day while it lasts.
    /// </summary>
    private void ConsumeSupplies()
    {
        // Soldier96 rc8 SHIP-08 and rc10 ("provisions still dont consume when u sail in highseas"): one meal of SupplyCost a
        // game day (24 real minutes), then six (every 4 minutes), took one or two provisions over a whole crossing. A meal
        // now comes every 30 s as in the 17173 2007 measure, so the Article page count drops while she sails; the clock is
        // kept in the save, so a relog does not skip a meal.
        int ticks = MealsPerDay;
        int interval = Math.Max(1, Sea.Data.Rules.SupplyMealSeconds);
        _supplyClock = Math.Max(_supplyClock, Character.SupplyClock);
        Character.SupplyClock = ++_supplyClock;
        if (_supplyClock < interval) return;
        _supplyClock = 0;
        Character.SupplyClock = 0;
        if (ProvisionsAboard <= 0)
        {
            bool first = !Starving;
            Starving = true;
            // told once a game day while it lasts, not at every meal
            if (!first && ++_starvingMeals % ticks != 0)
            {
                Scurvy();
                return;
            }
            SystemMessage("Your crew has no provisions left and goes hungry: the ship makes only the slowest speed and the voyage teaches "
                + "nothing. Buy provisions from a Docker in the next port.", SystemMessageKind.Prompt);
            if (first) ReissueShipMove("crew starving");
            Scurvy();
            return;
        }
        double meal = MealProvisions;
        _supplyOwed += meal;
        int eat = Math.Min((int)Math.Floor(_supplyOwed + 1e-9), ProvisionsAboard);
        if (eat > 0)
        {
            _supplyOwed -= eat;
            EatProvisionsAboard(eat);
        }
        // the warning when the provisions last less than two days at full sail (vc.woniu.com 2008, research-070
        // woniu/rules_found.csv row 9), once until they last two days again
        int left = ProvisionsAboard;
        if (left > 0 && FullSailDays(left) < 2 && !_suppliesLowWarned)
        {
            _suppliesLowWarned = true;
            SystemMessage("Your provisions will last less than two days at sea.", SystemMessageKind.Prompt);
        }
        if (left > 0 || _suppliesWarned) return;
        _suppliesWarned = true;
        SystemMessage("Your ship has run out of provisions. Buy more from a Docker.", SystemMessageKind.Prompt);
    }

    /// <summary>Takes the crew's meal from the provisions on the ship's Article page (the client's ship window shows the count
    /// drop at once; the HUD and the ship sheet follow through SupplySum / SupplyDay).</summary>
    private void EatProvisionsAboard(int count)
    {
        if (Character.Bags?.GetValueOrDefault(ViewId.ShipArticle) is not { } article) return;
        foreach (int slot in article.Where(pair => pair.Value.Name == ProvisionItem).Select(pair => pair.Key).Order().ToList())
        {
            if (count <= 0) break;
            int taken = Math.Min(count, article[slot].Amount);
            TakeFrom(ViewId.ShipArticle, slot, taken, "(provisions eaten)");
            count -= taken;
        }
        RefreshSupplies();
    }

    private void GainVoyageExperience()
    {
        // VKen85's Jan 2007 FAQ (Maneuverability, Experience & Skills): a provisioned
        // ship can train at anchor on the high seas. The storm exception requires movement.
        bool moving = Mover!.SpeedNow > 0;
        // A storm teaches a ship under way only (BBO: nothing at anchor), at the raised rate for a while (StormRules); after
        // that at the ordinary rate of the high seas.
        bool storm = InStorm;
        long now = SeaWorld.Now;
        if (storm) GuardStorm();
        bool sailingStorm = storm && moving && !_stormGuarded && Sea.StormLessonWait(this, now) == 0;
        if (storm && moving && !sailingStorm && !_stormLessonTold) TellStormLesson();
        bool ordinary = ProvisionsAboard > 0;
        if ((!OnOcean && !moving) || (!sailingStorm && !ordinary))
        {
            _voyageClock = 0;
            return;
        }
        if (++_voyageClock < Math.Max(1, Rule.Skills.VoyageExperienceSeconds)) return;
        _voyageClock = 0;
        if (sailingStorm) Sea.SpendStormLesson(this, Math.Max(1, Rule.Skills.VoyageExperienceSeconds), now);
        var tick = Rule.Skills.SailingTick(OnOcean || storm ? ActiveShipType : null);
        // the storm's own share is paid when she is out of it (EndStorm): it depends on the Sea Mermaid having stayed down throughout
        if (sailingStorm)
        {
            int extra = Math.Max(1, StormRule.VoyageExperienceFactor) - (ordinary ? 1 : 0);
            _stormVoyageBonus += (long)tick.Voyage * extra;
            _stormMoveBonus += (long)tick.Maneuver * extra;
        }
        if (!ordinary) return;
        GainSkillExperience("SKILL_NAVIGATE", tick.Voyage);
        // Maneuverability is trained by sailing, not by riding at anchor (owner 2026-12-23): the anchored ship keeps its
        // Voyage training (the FAQ above), the helm idles
        if (moving) GainShipExperience(ShipAttribute.Move, tick.Maneuver);
    }

    /// <summary>Provisions and trade goods: the kinds of article a ship carries as cargo, wherever this stack lies.</summary>
    private static bool InHold(ItemStack item)
        => item.Name == ProvisionItem || ItemCatalog.Number(item.Name, "ItemType") == SeaPackets.ItemTypeGoods;

    private static float Weight(ItemStack item) => ItemCatalog.Weight(item.Name) * item.Amount;

    private static float CarriedWeight(ItemStack item) => ItemCatalog.CarriedWeight(item.Name) * item.Amount;
}
