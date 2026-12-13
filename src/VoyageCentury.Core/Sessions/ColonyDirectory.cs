using System.Runtime.CompilerServices;
using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

public sealed class ColonyRecord
{
    public string Guild { get; set; } = "";
    public string Name { get; set; } = "";
    public int Style { get; set; } = 1;
    public int Site { get; set; }
    public int Level { get; set; }
    public long Fund { get; set; }
    public Dictionary<string, int> Store { get; set; } = [];
    /// <summary>Development indices: Industry, Commerce, Collection, Military.</summary>
    public Dictionary<string, long> Indices { get; set; } = [];
    public long LevelledAt { get; set; }
    public long FoundedAt { get; set; }
    public int DevelopmentPoints { get; set; }
    /// <summary>A locked colony admits only its guild's members (IGG: "Colonies can also be locked").</summary>
    public bool Locked { get; set; }
    /// <summary>Development talents (IGG "Develop Directions"): Industry, Commerce, Collection, Military, levels 0-5 [server].</summary>
    public Dictionary<string, int> Talents { get; set; } = [];
    /// <summary>Development routes (0.70 dlg*DevRoute windows): route 0-3 -> level of each item; a direction's talent is their sum.</summary>
    public Dictionary<int, int[]> DevRoutes { get; set; } = [];
    /// <summary>Share (percent) of the guild members' shop purchases the colony collects into its fund [server].</summary>
    public int TaxPercent { get; set; }
    public long TaxCollected { get; set; }
    /// <summary>Guild besieging the colony now ("" = none), the siege's end (unix seconds) and its kill score.</summary>
    public string Besieger { get; set; } = "";
    public long SiegeEnds { get; set; }
    /// <summary>Start of a declared siege (unix seconds; 0 = at once): sieges are fought in the weekend window.</summary>
    public long SiegeStarts { get; set; }
    public int SiegeAttackerKills { get; set; }
    public int SiegeDefenderKills { get; set; }
    /// <summary>The start of the declared siege was announced (DeclareSiege "now" or ColonyDirectory.Tick).</summary>
    public bool SiegeAnnounced { get; set; }
    /// <summary>No new siege before this time (unix seconds).</summary>
    public long SiegeCooldownUntil { get; set; }
    /// <summary>Last hourly upkeep taken from the fund, and since when the fund has failed to pay it (unix seconds; 0 = paid).</summary>
    public long UpkeepPaidAt { get; set; }
    public long UnpaidSince { get; set; }
}

public sealed class ColonyStore
{
    public List<ColonyRecord> Colonies { get; set; } = [];
}

/// <summary>
/// Guild colonies on the 0.70 colony scenes 1701xxx-1704xxx (data/game/colonies.json): founding by a level-5 guild's leader
/// with the Cornerstone of quest 150, one colony per guild and site, development index, funds and materials, levelling with
/// the official cooling times, a scene per development stage entered as the colony's own copy (InstanceDirectory), locking.
/// Persisted next to the guilds file (colonies.json). docs/instances-colonies-arenas.md.
/// </summary>
public sealed class ColonyDirectory
{
    public static readonly string[] IndexNames = ["Industry", "Commerce", "Collection", "Military"];

    private static readonly ConditionalWeakTable<ServerContext, ColonyDirectory> Directories = new();
    private readonly ServerContext _context;
    private readonly string _path;
    private readonly ColonyStore _store = new();
    private readonly Dictionary<string, InstanceCopy> _copies = new(StringComparer.OrdinalIgnoreCase);

    private ColonyDirectory(ServerContext context)
    {
        _context = context;
        string guilds = context.Settings.Resolve(context.Settings.GuildsFile);
        _path = Path.Combine(Path.GetDirectoryName(guilds) ?? ".", "colonies.json");
        try
        {
            if (File.Exists(_path)) _store = JsonSerializer.Deserialize<ColonyStore>(File.ReadAllText(_path), EmulatorSettings.Json) ?? new ColonyStore();
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Error("Colonies", $"Load failed: {exception.Message}");
        }
    }

    public static ColonyDirectory Of(ServerContext context) => Directories.GetValue(context, key => new ColonyDirectory(key));

    public ColonyRules Rules => ColonyRules.Load(_context.Settings, _context.Data.Scenes);

    public IReadOnlyList<ColonyRecord> Colonies => _store.Colonies;

    public ColonyRecord? OfGuild(string guild) => _store.Colonies.FirstOrDefault(c => GuildDirectory.Same(c.Guild, guild));

    public ColonyRecord? Find(string name) => _store.Colonies.FirstOrDefault(c => GuildDirectory.Same(c.Name, name) || GuildDirectory.Same(c.Guild, name));

    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_store, EmulatorSettings.Json));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error("Colonies", $"Save failed: {exception.Message}");
        }
    }

    /// <summary>Founds a colony for the session's guild (leader of a level-5 guild, Cornerstone, a free site).</summary>
    /// <summary>Why the session cannot found a colony now ("" = it can): the checks of Found before style, site and name.</summary>
    public string FoundingRefusal(ClientSession session)
    {
        ColonyRules rules = Rules;
        if (rules.Styles.Count == 0) return "This world has no colony sites.";
        Guild? guild = GuildDirectory.Of(_context, session.Name);
        if (guild == null || guild.Member(session.Name)?.Duty != GuildDuty.Leader) return "Only a guild leader can found a colony.";
        if (guild.Level < rules.GuildLevel) return $"Your guild must be level {rules.GuildLevel} to found a colony.";
        if (OfGuild(guild.Name) != null) return "Your guild already has a colony: each guild can only create one port.";
        if (rules.Quest != 0 && !session.QuestCompleted(rules.Quest)) return "Only a Discovery Captain may found a colony (complete 'The dawn of colony - colony time').";
        if (rules.Cornerstone.Length > 0 && session.OwnedAnywhereOf(rules.Cornerstone) <= 0) return $"You need the {_context.Data.NameOf(rules.Cornerstone)}.";
        if (rules.Sites.All(s => _store.Colonies.Any(c => c.Site == s.Id))) return "There is no free colony site left.";
        return "";
    }

    public string Found(ClientSession session, int style, int site, string name)
    {
        ColonyRules rules = Rules;
        string refusal = FoundingRefusal(session);
        if (refusal.Length > 0 && !(site != 0 && refusal == "There is no free colony site left.")) return refusal;
        Guild guild = GuildDirectory.Of(_context, session.Name)!;
        if (rules.Styles.All(s => s.Id != style)) return $"Choose a style: {string.Join(", ", rules.Styles.Select(s => $"{s.Id} {s.Name}"))}.";
        if (site == 0) site = rules.Sites.Select(s => s.Id).FirstOrDefault(id => _store.Colonies.All(c => c.Site != id));
        ColonySite? spot = rules.Sites.FirstOrDefault(s => s.Id == site);
        if (spot == null) return "There is no free colony site left.";
        if (_store.Colonies.Any(c => c.Site == site)) return $"{spot.Name} is already built.";
        if (name.Trim().Length == 0) name = guild.Name + " Colony";
        if (_store.Colonies.Any(c => GuildDirectory.Same(c.Name, name))) return $"A colony named {name} already exists.";
        if (rules.Cornerstone.Length > 0) session.TakeOwnedAnywhere(rules.Cornerstone, 1);
        var colony = new ColonyRecord
        {
            Guild = guild.Name, Name = name.Trim(), Style = style, Site = site, FoundedAt = Now, LevelledAt = Now,
            Indices = IndexNames.ToDictionary(n => n, _ => 0L),
        };
        _store.Colonies.Add(colony);
        Save();
        Log.Info("Colonies", $"{session.Name} founds {colony.Name} ({StyleOf(colony).Name}) at {spot.Name} for {guild.Name}");
        return $"{colony.Name} is founded at {spot.Name} ({spot.Area}) as a {StyleOf(colony).Name}. Develop it and level it up with the Construction Minister.";
    }

    public ColonyStyle StyleOf(ColonyRecord colony) => Rules.Styles.FirstOrDefault(s => s.Id == colony.Style) ?? Rules.Styles[0];

    public int SceneOf(ColonyRecord colony)
    {
        ColonyStyle style = StyleOf(colony);
        int stage = Math.Min(style.Scenes.Count - 1, Rules.StageOf(colony.Level));
        return style.Scenes[stage];
    }

    /// <summary>The colony whose copy the session stands in (null outside colonies).</summary>
    public ColonyRecord? ColonyAt(ClientSession session)
    {
        if (session.Copy == 0) return null;
        foreach ((string name, InstanceCopy copy) in _copies)
            if (copy.Id == session.Copy) return Find(name);
        return null;
    }

    /// <summary>The name a colony scene shows on the minimap ribbon and as its city: the colony's own name, "&lt;guild&gt;
    /// Colony" when it has none [server: the 0.70 map inis of 1701001-1704002 name no scene, the HUD showed "Scene 1701001"].</summary>
    public static string DisplayName(ColonyRecord colony) => colony.Name.Trim().Length > 0 ? colony.Name.Trim() : colony.Guild + " Colony";

    /// <summary>Takes the player to a colony (its stage scene, in the colony's own copy). Locked colonies: members only.</summary>
    public string Visit(ClientSession session, ColonyRecord colony)
    {
        bool member = SideOf(session) is { } guild && GuildDirectory.Same(guild, colony.Guild);
        if (colony.Locked && !member && !UnderSiegeBy(colony, session)) return $"{colony.Name} is closed to outsiders.";
        if (session.AtSea) return "Come ashore first.";
        ColonyStyle style = StyleOf(colony);
        InstanceDirectory instances = InstanceDirectory.Of(_context);
        if (!_copies.TryGetValue(colony.Name, out InstanceCopy? copy) || instances.Copy(copy.Id) == null)
        {
            var definition = new InstanceDefinition { Key = "colony-" + colony.Name, Name = colony.Name, Entry = session.Scene, Floors = style.Scenes.ToList() };
            _copies[colony.Name] = copy = instances.Open(definition, colony.Guild, managed: true);
        }
        instances.Send(session, copy);
        session.ForceLand = true;
        int scene = SceneOf(colony);
        session.Travel(scene, session.OpenArrival(scene));
        session.ForceLand = false;
        session.SystemMessage($"Welcome to {colony.Name}, colony of {colony.Guild} (level {colony.Level}).", SystemMessageKind.Prompt);
        return "";
    }

    /// <summary>Pays silver into the colony fund (any guild member).</summary>
    public string Donate(ClientSession session, long silver)
    {
        if (!Member(session, out ColonyRecord colony, out string refusal)) return refusal;
        if (silver <= 0 || silver > session.Money) return "You do not carry that much silver.";
        session.SetMoney(session.Money - silver);
        colony.Fund += silver;
        Save();
        return $"You pay {silver} silver coins into the fund of {colony.Name} (fund {colony.Fund}).";
    }

    /// <summary>Delivers materials from the bag into the colony store.</summary>
    public string Deliver(ClientSession session, string item, int amount)
    {
        if (!Member(session, out ColonyRecord colony, out string refusal)) return refusal;
        int owned = session.OwnedAnywhereOf(item);
        amount = Math.Min(amount, owned);
        if (amount <= 0) return $"You carry no {_context.Data.NameOf(item)}.";
        session.TakeOwnedAnywhere(item, amount);
        if (IndexOfMaterial(item) is { } index)
        {
            long before = colony.Indices.GetValueOrDefault(index);
            colony.Indices[index] = Math.Min(Research.Colony.IndexMax, before + (long)amount * Research.Colony.IndexPerMaterial);
            Save();
            return $"You deliver {amount} x {_context.Data.NameOf(item)}: the {index} index of {colony.Name} rises to {colony.Indices[index]}.";
        }
        colony.Store[item] = colony.Store.GetValueOrDefault(item) + amount;
        Save();
        return $"You deliver {amount} x {_context.Data.NameOf(item)} to the store of {colony.Name}.";
    }

    /// <summary>
    /// "Colony develop": development indices are not bought with silver (research secD #2 [high], vc.woniu.com/2j/zmsd_1.htm):
    /// they grow when members deliver level 12 colony materials (ores: Military, timbers: Industry, crystals and crops:
    /// Collection; Commerce by colony goods trade). The answer names the materials of the index.
    /// </summary>
    public string Develop(ClientSession session, string index, long silver)
    {
        if (!Member(session, out ColonyRecord colony, out string refusal)) return refusal;
        string? name = IndexNames.FirstOrDefault(n => n.Equals(index, StringComparison.OrdinalIgnoreCase));
        if (name == null) return $"Indices: {string.Join(", ", IndexNames)}.";
        List<string> materials = Research.Colony.IndexMaterials.GetValueOrDefault(name) ?? [];
        return materials.Count == 0
            ? $"The {name} index of {colony.Name} ({colony.Indices.GetValueOrDefault(name)}) grows with the colony's trade, not with silver."
            : $"The {name} index of {colony.Name} ({colony.Indices.GetValueOrDefault(name)}) grows with deliveries of {string.Join(", ", materials.Select(_context.Data.NameOf))} (Colony deliver), not with silver.";
    }

    private Research070Rules Research => _context.Data.Research070;

    /// <summary>The index a delivered material raises (research070 Colony.IndexMaterials), or null.</summary>
    public string? IndexOfMaterial(string item)
        => Research.Colony.IndexMaterials.FirstOrDefault(pair => pair.Value.Any(key => key.Equals(item, StringComparison.OrdinalIgnoreCase))).Key;

    /// <summary>What the next level asks for, line by line.</summary>
    public IEnumerable<string> Requirements(ColonyRecord colony)
    {
        ColonyLevel? next = Rules.LevelRule(colony.Level + 1);
        if (next == null)
        {
            yield return $"{colony.Name} has reached the highest level.";
            yield break;
        }
        string main = StyleOf(colony).Index;
        long wait = colony.LevelledAt + next.CoolingMinutes * 60L - Now;
        yield return $"{colony.Name} ({StyleOf(colony).Name}, level {colony.Level}) -> level {next.Level}:";
        yield return $"fund {colony.Fund}/{next.Fund}; cooling {(wait > 0 ? $"{wait / 60 + 1} min left" : "done")}";
        yield return string.Join(", ", IndexNames.Select(n => $"{n} {colony.Indices.GetValueOrDefault(n)}/{(n == main ? next.MainIndex : next.OtherIndex)}"));
        foreach ((string item, int amount) in next.Materials)
            yield return $"{_context.Data.NameOf(item)} {colony.Store.GetValueOrDefault(item)}/{amount}";
    }

    /// <summary>Levels the colony up (leader or vice leader) when funds, indices, materials and the cooling time allow.</summary>
    public string LevelUp(ClientSession session)
    {
        if (!Member(session, out ColonyRecord colony, out string refusal)) return refusal;
        if ((GuildDirectory.Of(_context, session.Name)?.Member(session.Name)?.Duty ?? 0) < GuildDuty.ViceLeader)
            return "Only the leader or a vice leader can level up the port.";
        ColonyLevel? next = Rules.LevelRule(colony.Level + 1);
        if (next == null) return $"{colony.Name} has reached the highest level.";
        long wait = colony.LevelledAt + next.CoolingMinutes * 60L - Now;
        if (wait > 0) return $"Residual levelling time: {wait / 60 + 1} minutes.";
        if (colony.Fund < next.Fund) return $"The fund holds {colony.Fund} of {next.Fund} silver coins.";
        string main = StyleOf(colony).Index;
        foreach (string index in IndexNames)
        {
            long need = index == main ? next.MainIndex : next.OtherIndex;
            if (colony.Indices.GetValueOrDefault(index) < need) return $"The {index} index is {colony.Indices.GetValueOrDefault(index)} of {need}.";
        }
        foreach ((string item, int amount) in next.Materials)
            if (colony.Store.GetValueOrDefault(item) < amount) return $"The store holds {colony.Store.GetValueOrDefault(item)} of {amount} {_context.Data.NameOf(item)}.";
        colony.Fund -= next.Fund;
        foreach ((string item, int amount) in next.Materials) colony.Store[item] -= amount;
        int before = SceneOf(colony);
        colony.Level = next.Level;
        colony.LevelledAt = Now;
        colony.DevelopmentPoints++;
        Save();
        Log.Info("Colonies", $"{colony.Name} reaches level {colony.Level}");
        string moved = SceneOf(colony) != before ? " The colony grows: its town is rebuilt." : "";
        return $"{colony.Name} is now a level {colony.Level} port (development points {colony.DevelopmentPoints}).{moved}";
    }

    public string Lock(ClientSession session, bool locked)
    {
        if (!Member(session, out ColonyRecord colony, out string refusal)) return refusal;
        if ((GuildDirectory.Of(_context, session.Name)?.Member(session.Name)?.Duty ?? 0) < GuildDuty.ViceLeader)
            return "Only the leader or a vice leader decides who may enter.";
        colony.Locked = locked;
        Save();
        return locked ? $"{colony.Name} is closed to outsiders." : $"{colony.Name} is open to everyone.";
    }

    // ---------------------------------------------------------------- talents, taxes, sieges [server rules]

    public const int MaxTaxPercent = 10;
    public const int CommerceTaxPerLevel = 1;
    /// <summary>Length of a siege: the research's two-hour siege window (secD #5 [high]; was 30 minutes [server]).</summary>
    public int SiegeMinutes => Math.Max(1, Research.Colony.SiegeMinutes);
    public const int SiegeCooldownHours = 24;
    public const int SiegePlunderPercent = 20;
    public const long SiegeFee = 1_000_000;

    /// <summary>
    /// Items of the four development routes, in the order of the 0.70 windows' buttons [RE: dlgIndustryDevRoute ...
    /// dlgMilitaryDevRoute; "SetDLMap &lt;i&gt;" names the item by this index]. Route n is the direction IndexNames[n].
    /// </summary>
    public static readonly string[][] RouteItems =
    [
        ["DevPaper", "AdvRandD", "Pistol", "Axe", "Sword", "Glaive", "Helmet", "Leder", "Armor", "LederHut", "Garment", "Chapeau"],
        ["TradeOpen", "GoodSupply", "TaxDes", "Profit", "CommIncorp"],
        ["Ore", "Timber", "Fishing", "Crop"],
        ["Artillery", "ArtiExpert", "FlagShip", "GunShip", "MerchantShip", "YachtShip", "Navy", "ShipHorn", "ShipHook", "ShipSymbol", "ShipArmor"],
    ];

    /// <summary>Highest level of a route item without the research file [server].</summary>
    public const int RouteItemMax = 3;

    /// <summary>Highest level of one route item: the true limits of the 0.70 Suspend.ini tree (1, 2, 4 or 5; research secD [high]).</summary>
    public int ItemMax(int route, int item)
        => Research.Talent(route, RouteItems[route][item])?.Max ?? (Research.ColonyTalents.Count > 0 ? 1 : RouteItemMax);

    /// <summary>Why an item cannot be developed for want of its prerequisite ("" = it can): e.g. Advanced R&D needs Blueprint R&D 1.</summary>
    public string PrerequisiteRefusal(ColonyRecord colony, int route, int item)
    {
        if (Research.Talent(route, RouteItems[route][item]) is not { Requires.Length: > 0 } talent) return "";
        string[] parts = talent.Requires.Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[0], out int needRoute) || needRoute is < 0 or > 3) return "";
        int needItem = Array.IndexOf(RouteItems[needRoute], parts[1]);
        if (needItem < 0) return "";
        int have = Route(colony, needRoute)[needItem];
        string needName = Research.Talent(needRoute, parts[1])?.Name ?? parts[1];
        return have >= talent.RequiresLevel ? "" : $"{talent.Name} needs {needName} level {talent.RequiresLevel}.";
    }

    /// <summary>The item levels of a route; older colonies' talent levels are spread over the items once.</summary>
    public int[] Route(ColonyRecord colony, int route)
    {
        if (colony.DevRoutes.TryGetValue(route, out int[]? levels) && levels.Length == RouteItems[route].Length) return levels;
        int[] fresh = new int[RouteItems[route].Length];
        if (levels != null) Array.Copy(levels, fresh, Math.Min(levels.Length, fresh.Length));
        else
            for (int left = colony.Talents.GetValueOrDefault(IndexNames[route]), i = 0; left > 0 && i < fresh.Length * RouteItemMax; i++)
                if (fresh[i % fresh.Length] < ItemMax(route, i % fresh.Length)) { fresh[i % fresh.Length]++; left--; }
        colony.DevRoutes[route] = fresh;
        return fresh;
    }

    /// <summary>A direction's talent level: the sum of its route's item levels (drives the talent effects).</summary>
    public int TalentOf(ColonyRecord colony, string direction)
    {
        int route = Array.FindIndex(IndexNames, n => n.Equals(direction, StringComparison.OrdinalIgnoreCase));
        return route < 0 ? 0 : Route(colony, route).Sum();
    }

    /// <summary>"ShowDLMap|UpdataDLMap &lt;routeId&gt; &lt;points&gt; &lt;enabled,level,max&gt; ..." [RE]; enabled = the item's prerequisite is met,
    /// max = its true highest level (research secD [high]).</summary>
    public string RouteFeed(ColonyRecord colony, int route, bool update)
        => $"{(update ? "UpdataDLMap" : "ShowDLMap")} {route} {colony.DevelopmentPoints} "
            + string.Join(' ', Route(colony, route).Select((level, item) => $"{(PrerequisiteRefusal(colony, route, item).Length == 0 ? 1 : 0)},{level},{ItemMax(route, item)}"));

    public ColonyRecord? OwnColony(ClientSession session) => GuildDirectory.Of(_context, session.Name) is { } guild ? OfGuild(guild.Name) : null;

    /// <summary>Spends a development point on item &lt;item&gt; of a route (leader/vice leader). "" when done.</summary>
    public string SpendRoutePoint(ClientSession session, int route, int item)
    {
        if (!Member(session, out ColonyRecord colony, out string refusal)) return refusal;
        if (route is < 0 or > 3) return "There is no such development route.";
        if ((GuildDirectory.Of(_context, session.Name)?.Member(session.Name)?.Duty ?? 0) < GuildDuty.ViceLeader)
            return "Only the leader or a vice leader develops the colony's talents.";
        int[] levels = Route(colony, route);
        if (item < 0 || item >= levels.Length) return "There is no such development item.";
        if (levels[item] >= ItemMax(route, item)) return $"{RouteItems[route][item]} is fully developed.";
        if (PrerequisiteRefusal(colony, route, item) is { Length: > 0 } missing) return missing;
        if (colony.DevelopmentPoints <= 0) return "No development point is free: level the colony up to earn one.";
        colony.DevelopmentPoints--;
        levels[item]++;
        colony.Talents[IndexNames[route]] = levels.Sum();
        Save();
        Log.Info("Colonies", $"{session.Name} develops {colony.Name} {IndexNames[route]} {RouteItems[route][item]} to {levels[item]}");
        return "";
    }

    /// <summary>Spends a development point on a direction (text twin): the first item of its route that is not at its highest level.</summary>
    public string Talent(ClientSession session, string direction)
    {
        if (!Member(session, out ColonyRecord colony, out string refusal)) return refusal;
        int route = Array.FindIndex(IndexNames, n => n.Equals(direction, StringComparison.OrdinalIgnoreCase));
        if (route < 0)
            return $"{colony.Name} talents: {string.Join(", ", IndexNames.Select(n => $"{n} {TalentOf(colony, n)}/{MaxTalent(Array.IndexOf(IndexNames, n))}"))}; {colony.DevelopmentPoints} development point(s) free. "
                + "Industry: fund income, Commerce: tax yield, Collection: materials, Military: siege defence.";
        string name = IndexNames[route];
        int[] items = Route(colony, route);
        int item = Enumerable.Range(0, items.Length).Where(i => items[i] < ItemMax(route, i) && PrerequisiteRefusal(colony, route, i).Length == 0).DefaultIfEmpty(-1).First();
        if (item < 0) return $"{name} is fully developed.";
        string failed = SpendRoutePoint(session, route, item);
        return failed.Length > 0 ? failed : $"{colony.Name}: {name} talent {TalentOf(colony, name)}/{MaxTalent(route)}.";
    }

    private int MaxTalent(int route) => Enumerable.Range(0, RouteItems[route].Length).Sum(item => ItemMax(route, item));

    /// <summary>
    /// Commerce share of the guild's purchases that goes into the fund: Commercial Financing 1 % / 3 % (research secD
    /// TradeDevRoute-CommIncorp [high]); without the research file 1 % per Commerce talent level [server].
    /// </summary>
    public int CommerceTaxPercent(ColonyRecord colony)
    {
        if (Research.Talent(1, "CommIncorp") is null) return CommerceTaxPerLevel * TalentOf(colony, "Commerce");
        return Route(colony, 1)[Array.IndexOf(RouteItems[1], "CommIncorp")] switch { <= 0 => 0, 1 => 1, _ => 3 };
    }

    public string SetTax(ClientSession session, int percent)
    {
        if (!Member(session, out ColonyRecord colony, out string refusal)) return refusal;
        if (GuildDirectory.Of(_context, session.Name)?.Member(session.Name)?.Duty != GuildDuty.Leader) return "Only the guild leader sets the colony tax.";
        colony.TaxPercent = Math.Clamp(percent, 0, MaxTaxPercent);
        Save();
        return $"{colony.Name} collects {colony.TaxPercent} % (+{CommerceTaxPercent(colony)} % Commercial Financing) of its members' shop purchases (collected so far: {colony.TaxCollected}).";
    }

    /// <summary>Called on every shop purchase: a colony with a tax rate takes its share into the fund (the NPC's share, not the buyer's).</summary>
    public void CollectTax(ClientSession buyer, long price)
    {
        if (price <= 0 || GuildDirectory.Of(_context, buyer.Name) is not { } guild || OfGuild(guild.Name) is not { TaxPercent: > 0 } colony) return;
        long tax = price * (colony.TaxPercent + CommerceTaxPercent(colony)) / 100;
        if (tax <= 0) return;
        colony.Fund += tax;
        colony.TaxCollected += tax;
        Save();
    }

    /// <summary>
    /// A guild leader declares a siege on another guild's colony: for 30 minutes the two guilds may fight in the colony's
    /// scenes (locked or not); the side with more kills wins; attackers who win plunder 20 % of the fund. Fee 1,000,000;
    /// one siege per colony a day; the Military talent counts each defender kill (1 + level / 2) times [server].
    /// </summary>
    public string DeclareSiege(ClientSession session, string target)
    {
        Guild? guild = GuildDirectory.Of(_context, session.Name);
        if (guild == null || guild.Member(session.Name)?.Duty != GuildDuty.Leader) return "Only a guild leader can declare a siege.";
        ColonyRecord? colony = Find(target);
        if (colony == null) return "No such colony.";
        if (GuildDirectory.Same(colony.Guild, guild.Name)) return "You cannot besiege your own colony.";
        if (colony.Besieger.Length > 0) return $"{colony.Name} is already under siege.";
        if (colony.SiegeCooldownUntil > Now) return $"{colony.Name} cannot be besieged again for {(colony.SiegeCooldownUntil - Now) / 60 + 1} minutes.";
        if (session.Money < SiegeFee) return $"Declaring a siege costs {SiegeFee} silver coins.";
        session.SetMoney(session.Money - SiegeFee);
        colony.Besieger = guild.Name;
        // Sieges are fought in the weekend window (research secD #5 [high]: "scheduled weekend siege window, typically
        // 2 hours"; days and hour Research.Colony.SiegeDays / SiegeHour [server: the hour]).
        (long starts, long ends) = SiegeWindow(DateTime.Now);
        colony.SiegeStarts = starts;
        colony.SiegeEnds = ends;
        colony.SiegeAttackerKills = colony.SiegeDefenderKills = 0;
        colony.SiegeAnnounced = starts <= Now;
        Save();
        Log.Info("Colonies", $"{guild.Name} besieges {colony.Name} ({DateTimeOffset.FromUnixTimeSeconds(starts).ToLocalTime().ToString("ddd HH:mm", System.Globalization.CultureInfo.InvariantCulture)})");
        // Day names in English whatever the host's culture (live 0.70 check: "starts on niedziela at 20:00" on a Polish Windows).
        string when = starts <= Now ? "now" : "on " + DateTimeOffset.FromUnixTimeSeconds(starts).ToLocalTime().ToString("dddd 'at' HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        foreach (ClientSession other in _context.World.Sessions.Where(s => s.InWorld))
            other.SystemMessage($"{guild.Name} lays siege to {colony.Name}, colony of {colony.Guild}! The siege starts {when} and lasts {(ends - Math.Max(starts, Now)) / 60} minutes.", SystemMessageKind.System);
        return "";
    }

    /// <summary>
    /// The siege window a declaration falls into: inside a weekend window the siege runs from now to the window's end;
    /// otherwise it starts with the next window (Saturday or Sunday at SiegeHour, SiegeMinutes long).
    /// </summary>
    public (long Starts, long Ends) SiegeWindow(DateTime now)
    {
        ColonyRule070 rule = Research.Colony;
        List<int> days = rule.SiegeDays.Count > 0 ? rule.SiegeDays : [6, 0];
        for (int offset = -1; offset <= 8; offset++)
        {
            DateTime day = now.Date.AddDays(offset);
            if (!days.Contains((int)day.DayOfWeek)) continue;
            DateTime start = day.AddHours(Math.Clamp(rule.SiegeHour, 0, 23)), end = start.AddMinutes(SiegeMinutes);
            if (end <= now) continue;
            long s = new DateTimeOffset(start).ToUnixTimeSeconds(), e = new DateTimeOffset(end).ToUnixTimeSeconds();
            return (Math.Max(s, new DateTimeOffset(now).ToUnixTimeSeconds()), e);
        }
        long at = new DateTimeOffset(now).ToUnixTimeSeconds();
        return (at, at + SiegeMinutes * 60L);
    }

    /// <summary>
    /// Ephemeral siege mercenaries (ArenaDirectory.Bots.cs): bot name -> the guild it fights for in a running siege. They
    /// are no guild members (nothing is saved); the siege rules count them for that guild's side. In memory only.
    /// </summary>
    public Dictionary<string, string> Mercenaries { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The guild a fighter's siege side is: its own guild, else the guild it is a mercenary of.</summary>
    public string? SideOf(ClientSession session)
        => GuildDirectory.Of(_context, session.Name)?.Name ?? Mercenaries.GetValueOrDefault(session.Name);

    /// <summary>A declared siege whose window is running now.</summary>
    public bool SiegeRunning(ColonyRecord colony) => colony.Besieger.Length > 0 && colony.SiegeStarts <= Now && colony.SiegeEnds > Now;

    /// <summary>The sessions standing in a colony's copy.</summary>
    public IEnumerable<ClientSession> InColony(ColonyRecord colony)
        => _copies.TryGetValue(colony.Name, out InstanceCopy? copy) ? _context.World.Sessions.Where(s => s.InWorld && s.Copy == copy.Id) : [];

    /// <summary>The colony two players fight over now (both in its scenes, one besieger and one owner), if any.</summary>
    public ColonyRecord? SiegeBetween(ClientSession a, ClientSession b)
    {
        if (a.Scene / 1000 is < 1701 or > 1704 || b.Scene != a.Scene || b.Copy != a.Copy) return null;
        string? ga = SideOf(a), gb = SideOf(b);
        if (ga == null || gb == null) return null;
        return _store.Colonies.FirstOrDefault(c => c.Besieger.Length > 0 && c.SiegeEnds > Now && c.SiegeStarts <= Now
            && ((GuildDirectory.Same(c.Guild, ga) && GuildDirectory.Same(c.Besieger, gb)) || (GuildDirectory.Same(c.Guild, gb) && GuildDirectory.Same(c.Besieger, ga))));
    }

    public bool UnderSiegeBy(ColonyRecord colony, ClientSession session)
        => colony.Besieger.Length > 0 && colony.SiegeEnds > Now && colony.SiegeStarts <= Now && SideOf(session) is { } g && GuildDirectory.Same(colony.Besieger, g);

    public void SiegeKill(ClientSession killer, ClientSession victim)
    {
        if (SiegeBetween(killer, victim) is not { } colony) return;
        bool attacker = SideOf(killer) is { } g && GuildDirectory.Same(colony.Besieger, g);
        if (attacker) colony.SiegeAttackerKills++;
        else colony.SiegeDefenderKills += 1 + TalentOf(colony, "Military") / 2;
        Save();
    }

    /// <summary>
    /// The two 48-hour rules (research secD #0 and #3 [high], vc.woniu.com/jjzl/cdxs.html): a colony still at level 0 48 hours
    /// after its founding vanishes, and so does one whose fund has not paid the hourly upkeep (HourlyUpkeepPerLevel x level
    /// [server amount]) for 48 hours in a row. The site becomes free; the guild hears it.
    /// </summary>
    public void TickUpkeep()
    {
        long now = Now;
        ColonyRule070 rule = Research.Colony;
        bool changed = false;
        foreach (ColonyRecord colony in _store.Colonies.ToList())
        {
            string? why = null;
            if (colony.Level <= 0 && colony.FoundedAt > 0 && now - colony.FoundedAt >= rule.FoundingDeadlineHours * 3600L)
                why = $"{colony.Name} did not reach level 1 within {rule.FoundingDeadlineHours} hours and is abandoned.";
            else if (colony.Level > 0)
            {
                if (colony.UpkeepPaidAt == 0) colony.UpkeepPaidAt = Math.Max(colony.LevelledAt, colony.FoundedAt);
                while (why == null && now - colony.UpkeepPaidAt >= 3600)
                {
                    changed = true;
                    colony.UpkeepPaidAt += 3600;
                    long upkeep = rule.HourlyUpkeepPerLevel * colony.Level;
                    if (colony.Fund >= upkeep)
                    {
                        colony.Fund -= upkeep;
                        colony.UnpaidSince = 0;
                    }
                    else if (colony.UnpaidSince == 0) colony.UnpaidSince = colony.UpkeepPaidAt;
                    if (colony.UnpaidSince > 0 && colony.UpkeepPaidAt - colony.UnpaidSince >= rule.UnpaidHours * 3600L)
                        why = $"The fund of {colony.Name} could not pay its upkeep for {rule.UnpaidHours} hours: the colony is abandoned.";
                }
            }
            if (why == null) continue;
            changed = true;
            _store.Colonies.Remove(colony);
            Log.Info("Colonies", why);
            foreach (ClientSession other in _context.World.Sessions.Where(s => s.InWorld && GuildDirectory.Of(_context, s.Name) is { } g && GuildDirectory.Same(g.Name, colony.Guild)))
                other.SystemMessage(why, SystemMessageKind.System);
        }
        if (changed) Save();
    }

    private long _upkeepCheckedAt;

    public void Tick()
    {
        if (Now - _upkeepCheckedAt >= 60)
        {
            _upkeepCheckedAt = Now;
            TickUpkeep();
        }
        foreach (ColonyRecord colony in _store.Colonies.Where(c => c.Besieger.Length > 0 && !c.SiegeAnnounced && c.SiegeStarts <= Now && c.SiegeEnds > Now).ToList())
        {
            // A siege declared for the weekend window: everybody hears when it begins.
            colony.SiegeAnnounced = true;
            Save();
            string begins = $"The siege of {colony.Name} begins: {colony.Besieger} attacks, {colony.Guild} defends. It lasts until "
                + $"{DateTimeOffset.FromUnixTimeSeconds(colony.SiegeEnds).ToLocalTime():HH:mm}; the side with more kills wins.";
            Log.Info("Colonies", begins);
            foreach (ClientSession other in _context.World.Sessions.Where(s => s.InWorld)) other.SystemMessage(begins, SystemMessageKind.System);
        }
        foreach (ColonyRecord colony in _store.Colonies.Where(c => c.Besieger.Length > 0 && c.SiegeEnds <= Now).ToList())
        {
            string besieger = colony.Besieger;
            bool won = colony.SiegeAttackerKills > colony.SiegeDefenderKills;
            long plunder = won ? colony.Fund * SiegePlunderPercent / 100 : 0;
            colony.Fund -= plunder;
            colony.Besieger = "";
            colony.SiegeCooldownUntil = Now + SiegeCooldownHours * 3600L;
            Save();
            if (plunder > 0 && GuildDirectory.Find(_context, besieger) is { } guild)
            {
                guild.Fund = (int)Math.Min(int.MaxValue, guild.Fund + plunder);
                GuildDirectory.SaveAll();
            }
            string text = won
                ? $"{besieger} wins the siege of {colony.Name} ({colony.SiegeAttackerKills}:{colony.SiegeDefenderKills}) and plunders {plunder} silver coins."
                : $"{colony.Guild} holds {colony.Name} against {besieger} ({colony.SiegeDefenderKills}:{colony.SiegeAttackerKills}).";
            Log.Info("Colonies", text);
            foreach (ClientSession other in _context.World.Sessions.Where(s => s.InWorld)) other.SystemMessage(text, SystemMessageKind.System);
        }
    }

    /// <summary>
    /// GM / QA "/colonysiege rival [guild]": gives another guild than the asker's (by default the population guild with the
    /// most members and no colony) a level-1 colony on a free site with a 2,000,000 fund, so a siege can be declared on it.
    /// </summary>
    public string GmRivalColony(ClientSession session, string guildName)
    {
        Guild? own = GuildDirectory.Of(_context, session.Name);
        Guild? rival = guildName.Length > 0
            ? GuildDirectory.Find(_context, guildName)
            : GuildDirectory.All(_context).Where(g => (own == null || !GuildDirectory.Same(g.Name, own.Name)) && OfGuild(g.Name) == null)
                .OrderByDescending(g => g.Members.Count).FirstOrDefault();
        if (rival == null) return guildName.Length > 0 ? $"No guild named {guildName}." : "There is no other guild without a colony.";
        if (own != null && GuildDirectory.Same(rival.Name, own.Name)) return "That is your own guild.";
        if (OfGuild(rival.Name) is { } existing) return $"{rival.Name} already has the colony {existing.Name}.";
        ColonyRules rules = Rules;
        int site = rules.Sites.Select(s => s.Id).FirstOrDefault(id => _store.Colonies.All(c => c.Site != id));
        if (site == 0 || rules.Styles.Count == 0) return "There is no free colony site left.";
        string name = rival.Name + " Haven";
        for (int n = 2; _store.Colonies.Any(c => GuildDirectory.Same(c.Name, name)); n++) name = $"{rival.Name} Haven {n}";
        var colony = new ColonyRecord
        {
            Guild = rival.Name, Name = name, Style = rules.Styles[0].Id, Site = site, Level = 1, Fund = 2_000_000, FoundedAt = Now, LevelledAt = Now,
            Indices = IndexNames.ToDictionary(n => n, _ => 0L),
        };
        Add(colony);
        Log.Info("Colonies", $"GM: {name} founded for {rival.Name} by {session.Name}");
        return $"{name} (level 1, fund 2000000) now belongs to {rival.Name} ({rival.Members.Count} members, leader "
            + $"{rival.Members.FirstOrDefault(m => m.Duty == GuildDuty.Leader)?.Name ?? "-"}).";
    }

    /// <summary>GM / QA "/colonysiege start &lt;colony&gt; [minutes]": the declared siege starts now and lasts the given minutes.</summary>
    public string GmStartSiege(string target, int minutes)
    {
        ColonyRecord? colony = Find(target);
        if (colony == null) return "No such colony.";
        if (colony.Besieger.Length == 0) return $"Nobody has declared a siege on {colony.Name} (a guild leader: /cmd Colony siege {colony.Name}).";
        colony.SiegeStarts = Now;
        colony.SiegeEnds = Now + Math.Clamp(minutes, 1, 600) * 60L;
        colony.SiegeAnnounced = false;
        Save();
        Tick();
        return $"The siege of {colony.Name} runs for {Math.Clamp(minutes, 1, 600)} minutes.";
    }

    /// <summary>GM / QA "/colonysiege end &lt;colony&gt;": the running siege ends now (score, plunder, messages).</summary>
    public string GmEndSiege(string target)
    {
        ColonyRecord? colony = Find(target);
        if (colony == null) return "No such colony.";
        if (colony.Besieger.Length == 0) return $"{colony.Name} is not under siege.";
        colony.SiegeEnds = Now;
        if (colony.SiegeStarts > Now) colony.SiegeStarts = Now;
        Save();
        Tick();
        return "";
    }

    /// <summary>Test/GM helper: adds a colony record as it is (no founding checks).</summary>
    public void Add(ColonyRecord colony)
    {
        _store.Colonies.Add(colony);
        Save();
    }

    /// <summary>Test/GM helper: removes a colony (its site becomes free).</summary>
    public void Remove(ColonyRecord colony)
    {
        _store.Colonies.Remove(colony);
        Save();
    }

    /// <summary>Test/GM helper: moves the last levelling into the past.</summary>
    public void SkipCooling(ColonyRecord colony, int minutes)
    {
        colony.LevelledAt -= minutes * 60L;
        Save();
    }

    private bool Member(ClientSession session, out ColonyRecord colony, out string refusal)
    {
        colony = null!;
        refusal = "";
        Guild? guild = GuildDirectory.Of(_context, session.Name);
        ColonyRecord? own = guild == null ? null : OfGuild(guild.Name);
        if (own == null)
        {
            refusal = "Your guild has no colony.";
            return false;
        }
        colony = own;
        return true;
    }
}
