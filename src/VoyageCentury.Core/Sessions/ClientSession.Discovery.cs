using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Exploration (2007 GameFAQs FAQ, VKen85): glittering spots at sea are exploration points; the captain sends sailors to
/// explore (command tab, number of sailors) and makes a discovery after a while. Without a telescope only grade 1
/// discoveries are visible, each telescope level adds one grade. The logbook is authenticated by an identifier (Athens:
/// Pascal, elsewhere mostly in the taverns) for reputation and silver. Radius, timing, chances and rewards: server rules.
/// Land creatures of the finding_animal catalogue (Bellwether, Wolf Lord, skeletons, golems ...) are recorded by their first
/// kill [server rule: the IGG 2007 Monster illustration lists them by birth place, the BBO 1.9 client shows the card among
/// the herd; the 0.70 trigger itself is not known]. Every discovery reaches the client as the 0.70 script line
/// "Found finding_&lt;category&gt; &lt;section&gt;" (HUD notice icon, dlgFinding card) and as a task_finding row (logbook
/// Discoveries tab).
/// </summary>
public sealed partial class ClientSession
{
    public const float ExploreRadius = 45f;
    public const float IdentifierReach = 10f;
    /// <summary>The identifiers' menu option "Authenticate discovery records" [server number]: the discovery logbook items
    /// had no way to an identifier in play (only the Authenticate text command and GM /authenticate reached it).</summary>
    public const int AuthenticateDiscoveriesOption = 690;
    private const int ExploreSeconds = 3;
    private const int ExploreCooldownMs = 6000;

    private long _exploreReadyAt;

    private DiscoveryBook Discoveries => DiscoveryBook.For(Context.Settings);

    /// <summary>Highest discovery grade this captain can see: 1 + the level of the telescope worn.</summary>
    public int DiscoveryGrade
    {
        get
        {
            int telescope = 0;
            if (Character.Bags != null && Character.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn))
                foreach (ItemStack item in worn.Values)
                    telescope = Math.Max(telescope, TelescopeLevel(item.Name));
            return 1 + telescope;
        }
    }

    /// <summary>The nine telescope levels of the 0.70 namelist (IDName00004798-4806: Telescope, Pilot, Guerrilla, Look Over,
    /// High Wind, Nightingale, Dawn, Dark Pupil, Starry Night = telescope 1-9, sfvc forum guide 2008 rows 11-19). Only the first
    /// has "Telescope" in its name, so the level comes from the key; other items named "... Telescope" count by their Level.
    /// The 0.70 files carry the names only (no item record), so the server has no telescope items yet (audit-discoveries-sea.md).</summary>
    public int TelescopeLevel(string item) => TelescopeLevel(item, Context.Data.NameOf);

    /// <summary>The telescope level of an article (see the instance overload), for callers without a session (population).</summary>
    public static int TelescopeLevel(string item, Func<string, string> nameOf)
    {
        if (item.StartsWith("IDName0000", StringComparison.Ordinal) && int.TryParse(item.AsSpan(10), out int number) && number is >= 4798 and <= 4806)
            return number - 4797;
        return nameOf(item).Contains("Telescope", StringComparison.OrdinalIgnoreCase) ? Math.Clamp(ItemCatalog.Number(item, "Level", 1), 1, 9) : 0;
    }

    /// <summary>Sends sailors out to explore around the ship (0 = half the healthy crew).</summary>
    public void Explore(int sailors)
    {
        if (Mover == null) return;
        if (!AtSea)
        {
            // the land Explore skill: treasure maps (ClientSession.Treasure)
            TreasureExplore(always: true);
            return;
        }
        long now = Environment.TickCount64;
        if (now < _exploreReadyAt)
        {
            SystemMessage("Your sailors are still exploring.", SystemMessageKind.Prompt);
            return;
        }
        EnsureShipState();
        int crew = Character.Sailors;
        if (crew <= 0)
        {
            SystemMessage("You have no healthy sailors to send.");
            return;
        }
        sailors = Math.Clamp(sailors <= 0 ? Math.Max(1, crew / 2) : sailors, 1, crew);
        (float x, float z) = Mover.Now();
        int grade = DiscoveryGrade;
        List<DiscoveryDefinition> near = Discoveries.ByScene[Scene]
            .Where(spot => !Character.Discoveries.Contains(spot.Id) && SeaDistance(x, z, spot.X, spot.Z) <= ExploreRadius + ShoreGap(spot.X, spot.Z))
            .OrderBy(spot => SeaDistance(x, z, spot.X, spot.Z) - ShoreGap(spot.X, spot.Z)).ToList();
        _exploreReadyAt = now + ExploreCooldownMs;
        if (near.Count == 0)
        {
            if (TryExplorePieceSpot(x, z)) return;
            DiscoveryDefinition? hint = Discoveries.ByScene[Scene].Where(spot => !Character.Discoveries.Contains(spot.Id) && spot.Grade <= grade)
                .OrderBy(spot => SeaDistance(x, z, spot.X, spot.Z)).FirstOrDefault();
            SystemMessage(hint == null
                ? "Your sailors find nothing worth noting in these waters."
                : $"Nothing here. Your lookout sees something glitter to the {Compass(hint.X - x, hint.Z - z)}, about {SeaDistance(x, z, hint.X, hint.Z):F0} units away.");
            return;
        }
        DiscoveryDefinition? found = near.FirstOrDefault(spot => spot.Grade <= grade);
        if (found == null)
        {
            SystemMessage($"Something glitters here, but it stays hidden: you need a telescope of level {near.Min(spot => spot.Grade) - 1} or better.");
            return;
        }
        SystemMessage($"You send {sailors} sailor(s) to explore...");
        int scene = Scene;
        int chance = DiscoveryBook.ExploreChancePercent(sailors, SkillLevel("SKILL_NAVIGATE"), found.Grade);
        Sea.Later(ExploreSeconds, () =>
        {
            if (!InWorld || Scene != scene || Character.Discoveries.Contains(found.Id)) return;
            if (!CombatRules.Chance(chance))
            {
                SystemMessage("Your sailors come back empty-handed. Try again.");
                return;
            }
            Discover(found);
        });
    }

    private void Discover(DiscoveryDefinition spot)
    {
        string item = spot.Item.Length > 0 ? spot.Item : spot.Key;
        // A discovery needs a free Article slot for its record (research items/equipment_rules.csv row 42): with a full bag
        // nothing is recorded and the spot can be explored again.
        if (!HasRoomFor(item))
        {
            SystemMessage($"You found {spot.Name}, but your bag is full: free an Article slot to record the discovery.", SystemMessageKind.Prompt);
            return;
        }
        Character.Discoveries.Add(spot.Id);
        bool kept = ReceiveIntoBag(item, Context.Data.PhotoOf(item), 1, "(discovery logbook)");
        GainSkillExperience("SKILL_NAVIGATE", DiscoveryBook.DiscoveryExperience(spot.Grade));
        // "Found" plays soundlist.ini SE3010 ("found object") itself and queues the HUD notice icon
        Send(UiPackets.Found(spot.Catalogue, spot.Section), "(discovery)");
        SendTable(ProgressTables.TaskFinding, [[spot.Key]], clear: false);
        SystemMessage($"Discovery! {spot.Name} (grade {spot.Grade}, {spot.Category})."
            + (kept ? $" Take the {Context.Data.NameOf(item)} to an identifier (tavern keepers and adventurer alliance masters) to have it authenticated." : " Your bag is full: the logbook is lost."),
            SystemMessageKind.Upgrade);
        Save();
        Log.Info(Tag, $"{Name} discovers {spot.Name} ({spot.Id})");
    }

    /// <summary>The first kill of a creature of the finding_animal catalogue records it (see the class summary).</summary>
    public void DiscoverCreature(MonsterDefinition monster)
    {
        if (!Discoveries.Creatures.TryGetValue(monster.Name, out DiscoveryDefinition? spot) || Character.Discoveries.Contains(spot.Id)) return;
        Discover(spot);
    }

    /// <summary>The logbook's Discoveries tab: one task_finding row (the finding's name key) per discovery made.</summary>
    public void SendDiscoveries(bool clear = true)
    {
        IReadOnlyDictionary<int, DiscoveryDefinition> byId = Discoveries.ById;
        SendTable(ProgressTables.TaskFinding, Character.Discoveries.Where(byId.ContainsKey).Select(id => new object[] { byId[id].Key }), clear);
    }

    /// <summary>Authenticates every discovery item in the bag at a nearby identifier: reputation and silver by grade.</summary>
    public void Authenticate()
    {
        if (Mover == null) return;
        (float x, float z) = Mover.Now();
        bool identifier = Context.Data.Npcs.Values.Any(npc => npc.Scene == Scene && IsIdentifier(npc)
            && MathF.Sqrt((npc.X - x) * (npc.X - x) + (npc.Z - z) * (npc.Z - z)) <= IdentifierReach);
        if (!identifier)
        {
            SystemMessage("Find an identifier first: tavern keepers and adventurer alliance masters authenticate discoveries.");
            return;
        }
        IReadOnlyDictionary<string, int> worth = Discoveries.Items;
        List<KeyValuePair<int, ItemStack>> logbooks = Items.Where(pair => worth.ContainsKey(pair.Value.Name)).OrderBy(pair => pair.Key).ToList();
        if (logbooks.Count == 0)
        {
            SystemMessage("You carry nothing to authenticate.");
            return;
        }
        int reputation = 0, silver = 0;
        // counted before the stacks are taken from the bag (counted after, the message said "0 discovery record(s)")
        int records = logbooks.Sum(pair => pair.Value.Amount);
        foreach ((int slot, ItemStack stack) in logbooks)
        {
            if (Treasures.Art(stack.Name) is { } treasure)
            {
                // dug-up treasures: the guide's Rep and Money (treasures.json)
                reputation += treasure.Reputation * stack.Amount;
                silver += treasure.Silver * stack.Amount;
                TakeFromBag(slot, stack.Amount, "(authenticated)");
                continue;
            }
            // DiscoveryBook.AuthenticationWorth: 1,000 silver a grade [fitted], 5 x grade^2 reputation [server]
            (int paid, int fame) = DiscoveryBook.AuthenticationWorth(worth[stack.Name]);
            reputation += fame * stack.Amount;
            silver += paid * stack.Amount;
            TakeFromBag(slot, stack.Amount, "(authenticated)");
        }
        SetMoney(Money + silver);
        GainReputation(reputation);
        SystemMessage($"{records} discovery record(s) authenticated: {silver} silver coins and {reputation} reputation.");
        Save();
        Log.Info(Tag, $"{Name} authenticates {logbooks.Count} discovery record(s) for {silver} silver and {reputation} reputation");
    }

    public static bool IsIdentifier(NpcDefinition npc)
        => npc.Name is "Tavern Keeper" or "Adventurer Alliance Master" or "Identifier" or "Pascal";

    private static string Compass(float dx, float dz)
    {
        string[] names = ["north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west"];
        double angle = (Math.Atan2(dx, dz) * 180.0 / Math.PI + 360.0 + 22.5) % 360.0;
        return names[(int)(angle / 45.0) % 8];
    }
}
