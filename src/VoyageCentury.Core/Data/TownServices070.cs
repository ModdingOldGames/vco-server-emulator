using System.Text.RegularExpressions;

namespace VoyageCentury.Core.Data;

/// <summary>Option numbers of the town services (ClientSession.TownServices.cs) [server numbers].</summary>
public static class TownServiceOption
{
    public const int First = 290;
    /// <summary>Docker (0.70 gnnpc001.ini -40003) and Tavern Keeper (gnnpc009.ini -24): NpcTxt00000026 "Sailors".</summary>
    public const int Sailors = 290;
    /// <summary>gnnpc001/009 -40006 "Recruit the full capacity of my ship."</summary>
    public const int HireFull = 291;
    /// <summary>gnnpc001 -40007 "Recruit a stated number of sailors." (dlgSailorConscribe).</summary>
    public const int Hire = 292;
    /// <summary>gnnpc001 -40009 "Dismiss a stated number of sailors." (dlgSailorDismiss).</summary>
    public const int Dismiss = 293;
    /// <summary>gnnpc001/009 -40008 "Healing": the wounded sailors.</summary>
    public const int HealSailors = 294;
    /// <summary>Priest (gnnpc010.ini / gnnpc0101.ini -45072 "Healing"): the captain's HP and SP.</summary>
    public const int PriestHealing = 295;
    public const int Last = 299;
}

/// <summary>
/// The town NPC menus as the 0.70 client's npc_menu/*.ini lay them out (docs/npc-presence.md "Menus"), applied to the
/// hand-made and generated NPCs at load:
/// <list type="bullet">
/// <item>Warehouse keepers (gnnpc007: Deposit, Hunt, Deliver) keep no mail desk: parcels and letters go through the mail
/// window (N), so "Send a parcel" and "Collect my mail" are dropped.</item>
/// <item>Bank clerks (gnnpc006 -40061 "Deposit") open the bank window (DlgBank: Deposit and Transfer tabs).</item>
/// <item>Dockers (gnnpc001 -40003) and Tavern Keepers (gnnpc009 -24) have "Sailors": recruit, dismiss, heal the wounded;
/// the Shipyard Boss (gnnpc002) has no sailor options.</item>
/// <item>Priests and missionaries (gnnpc010 -45072) heal.</item>
/// </list>
/// </summary>
public static class TownServices070
{
    private static readonly Regex ParcelGreeting = new(@",? and parcels and letters (?:for every port pass through it|pass through my hands)", RegexOptions.CultureInvariant);

    public static bool IsTavernKeeper(NpcDefinition npc) => npc.Event.Length == 0 && npc.Name == "Tavern Keeper";

    public static bool IsDocker(NpcDefinition npc) => npc.Event.Length == 0 && npc.Options.Any(option => option.Action == DialogueAction.Sail)
        && npc.Shop?.ContainsKey(ViewId.Shipyard) != true;

    public static bool IsPriest(NpcDefinition npc) => npc.Event.Length == 0 && npc.Name is "Priest" or "Missionary";

    public static void Apply(Dictionary<int, NpcDefinition> npcs)
    {
        static void Add(NpcDefinition npc, int option, string text)
        {
            if (npc.Extra.All(extra => extra.Option != option)) npc.Extra.Add(new NpcOption { Option = option, Text = text });
        }
        foreach (NpcDefinition npc in npcs.Values)
        {
            if (npc.Options.RemoveAll(option => option.Action is DialogueAction.Mail or DialogueAction.Collect) > 0)
                npc.Greeting = ParcelGreeting.Replace(npc.Greeting, "");
            foreach (DialogueOption option in npc.Options.Where(option => option.Action == DialogueAction.Bank)) option.Text = "Deposit";
            if (IsDocker(npc) || IsTavernKeeper(npc)) Add(npc, TownServiceOption.Sailors, "Sailors");
            if (IsPriest(npc)) Add(npc, TownServiceOption.PriestHealing, "Healing");
        }
    }
}
