using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Town services of the 0.70 NPC menus (Data/TownServices070.cs): the Docker's and the Tavern Keeper's "Sailors" (recruit,
/// dismiss, heal the wounded; the tavern's medicine is cheaper than the docks', NpcTxt00000284) and the Priest's "Healing".
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Silver per hit point and spirit point the Priest restores: a donation for his services (NpcTxt00000311,
    /// no amount in 0.70) [estimate].</summary>
    public const int PriestHealingPointsPerSilver = 2;

    /// <summary>Wounded sailors cost half a recruit's wage to treat at the docks (the shipyard's old rate) and half that at a
    /// tavern, whose "medicine is cheaper than what you can buy at the docks" (NpcTxt00000284) [estimate: the ratio].</summary>
    public int WoundedSailorCost(bool tavern) => SailorCost / (tavern ? 4 : 2);

    private bool HandleTownServiceOption(int target, int option)
    {
        if (option is < TownServiceOption.First or > TownServiceOption.Last) return false;
        if (!Context.Data.Npcs.TryGetValue(target, out NpcDefinition? npc) || npc.Scene != Scene || TalkingTo != target || AtSea) return true;
        bool tavern = TownServices070.IsTavernKeeper(npc);
        bool sailors = tavern || TownServices070.IsDocker(npc);
        switch (option)
        {
            case TownServiceOption.Sailors when sailors:
                ShowSailorMenu(npc, tavern);
                break;
            case TownServiceOption.HireFull when sailors:
                EnsureShipState();
                HireShipSailors(FleetSailorsMax - Character.Sailors - Character.SailorsWounded);
                ShowSailorMenu(npc, tavern);
                break;
            case TownServiceOption.Hire when sailors:
                AskHireSailors();
                break;
            case TownServiceOption.Dismiss when sailors:
                AskDismissSailors();
                break;
            case TownServiceOption.HealSailors when sailors:
                HealShipSailors(WoundedSailorCost(tavern));
                ShowSailorMenu(npc, tavern);
                break;
            case TownServiceOption.PriestHealing when TownServices070.IsPriest(npc):
                PriestHealing(npc);
                break;
        }
        return true;
    }

    private void ShowSailorMenu(NpcDefinition npc, bool tavern)
    {
        EnsureShipState();
        int room = Math.Max(0, FleetSailorsMax - Character.Sailors - Character.SailorsWounded);
        int wounded = Character.SailorsWounded;
        var entries = new List<(DialogueEntry, int, string)>
        {
            // NpcTxt00000277 (tavern) / NpcTxt00000008 (docker)
            (DialogueEntry.Text, 0, (tavern ? "There are able sailors here looking for work. Shall I sign some on? "
                : "A captain needs a good crew, under sail and in battle. ")
                + (wounded > 0 ? $"The {ShipName} has {Character.Sailors} of {FleetSailorsMax} sailors aboard, {wounded} of them wounded."
                    : $"The {ShipName} has {Character.Sailors} of {FleetSailorsMax} sailors aboard.")),
        };
        if (room > 0)
        {
            entries.Add((DialogueEntry.Option, TownServiceOption.HireFull,
                $"Fill my ship with sailors ({room} sailors{(SailorCost > 0 ? $", {room * SailorCost:N0} silver" : "")})"));
            entries.Add((DialogueEntry.Option, TownServiceOption.Hire,
                SailorCost > 0 ? $"Recruit a stated number of sailors ({SailorCost:N0} silver each)" : "Recruit a stated number of sailors"));
        }
        if (Character.Sailors > 0) entries.Add((DialogueEntry.Option, TownServiceOption.Dismiss, "Dismiss a stated number of sailors"));
        if (wounded > 0)
        {
            int cost = wounded * WoundedSailorCost(tavern);
            entries.Add((DialogueEntry.Option, TownServiceOption.HealSailors, cost > 0 ? $"Healing ({wounded} wounded, {cost:N0} silver)" : $"Healing ({wounded} wounded)"));
        }
        entries.Add((DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"));
        Send(NpcMenuPacket(npc.Id, entries), "(sailors)");
    }

    /// <summary>The Priest heals the captain's HP and SP at once, for a donation (gnnpc010 -45072 "Healing").</summary>
    private void PriestHealing(NpcDefinition npc)
    {
        int missing = Math.Max(0, MaxHp - Hp) + Math.Max(0, MaxSp - Sp);
        string reply;
        if (missing == 0) reply = "God bless you, my child! You are in good health.";
        else
        {
            int fee = (missing + PriestHealingPointsPerSilver - 1) / PriestHealingPointsPerSilver;
            if (Money < fee) reply = $"Child, I must ask a donation of {fee:N0} silver coins for my services.";
            else
            {
                SetMoney(Money - fee);
                SetHp(MaxHp);
                SetSp(MaxSp);
                Save();
                Log.Info(Tag, $"{Name} is healed by {npc.Name} ({npc.Id}) for {fee}");
                reply = $"God bless you, my child! Your wounds are healed and your strength restored. (Donation: {fee:N0} silver coins)";
            }
        }
        Send(NpcMenuPacket(npc.Id,
        [
            (DialogueEntry.Text, 0, reply),
            (DialogueEntry.Option, (int)DialogueAction.Bye, "Goodbye"),
        ]), "(priest healing)");
    }
}
