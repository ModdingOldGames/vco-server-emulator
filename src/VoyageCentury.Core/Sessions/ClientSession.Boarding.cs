using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>The captain's part of a deck fight (BoardingDirectory): orders, the deck's experience, the result on his ship.</summary>
public sealed partial class ClientSession
{
    private BoardingDirectory Boarding => BoardingDirectory.Of(Context);

    /// <summary>On the deck of a boarding that is still being fought.</summary>
    public bool OnBoardingDeck => Boarding.Fighting(this);

    /// <summary>SailorAi n (the 0.70 deck panel's three buttons): the own sailors' order.</summary>
    public bool SailorOrder(int order)
    {
        if (Boarding.Order(this, order)) return true;
        SystemMessage("You can only order your sailors during a boarding.");
        return false;
    }

    /// <summary>The kill EXP of a deck sailor or captain cut down by this captain (no silver, no spoils on deck).</summary>
    internal void DeckKillExperience(MonsterDefinition monster)
    {
        if (monster.KillExp <= 0) return;
        GainFightExperience(monster.KillExp);
        GainKillVocation(monster);
    }

    /// <summary>Kill credit for an enemy ship's captain beaten on deck ("Crete Peg Leg Ship Captain"), for the captain and his
    /// party in the sea copy: distinct from the ship's sinking credit (OnSeaNpcSunk).</summary>
    public void OnShipCaptainDefeated(string captain)
    {
        foreach (ClientSession mate in PartyRecipients()) mate.CountKill(0, captain);
        Log.Info(Tag, $"{Name} beat {captain} on deck");
    }

    /// <summary>The captain's own land level: his best fighting skill's (0.70 has no character level).</summary>
    internal int CaptainLandLevel
    {
        get
        {
            // the weapon in hand, or his best fighting skill when that is higher (a swordsman who boards with an untrained
            // weapon or bare hands still leads as a swordsman)
            return Math.Max(SkillLevel(FightingSkill()), new[] { "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT", BareHands }.Max(SkillLevel));
        }
    }

    /// <summary>The fitted grappling hook's grade (item Level) and durability left in percent (100 for a hook that never wears).</summary>
    internal (int Grade, int DurabilityPercent) HookGrade()
    {
        string hook = Character.ShipHook;
        int grade = Math.Max(1, ItemCatalog.Number(hook, "Level", 1));
        int max = DurabilityMax(hook);
        return (grade, max <= 0 ? 100 : 100 * ArmDurability(hook, ram: false) / max);
    }

    /// <summary>A captain beaten on deck: back at sea his ship is lost (taken or, without her mast, sunk). Sent ashore by a
    /// fallback (his sea copy gone), the ship is lost there the same (wreck durability, reputation).</summary>
    internal void LoseShipOnDeck(string by, int byShip, bool captured)
    {
        if (!InWorld) return;
        if (AtSea)
        {
            LoseShip(by, byShip, captured);
            return;
        }
        ShipRules rules = Sea.Data.Rules;
        Character.ShipHull = Math.Clamp(rules.SunkDurability, 0, ShipHullMax);
        LoseReputation(rules.SinkReputationLossPercent);
        SystemMessage(captured ? $"Your crew was beaten: the {by} took your ship." : $"Your ship was lost to the {by}.", SystemMessageKind.System);
        Save();
    }

    /// <summary>Turns the ship to a heading where she lies (the heading she had before the boarding).</summary>
    internal void TurnShip(int heading)
    {
        if (Mover == null) return;
        (float x, float z) = Mover.Now();
        Mover = new Mover(x, z, Mover.Speed, heading, Mover.TurnRate);
        Send(ScenePackets.PlaceObject(ProtocolConstants.SelfObjectId, x, Height, z, orient: heading), "(ship heading)");
        ToOthers(ScenePackets.PlaceObject(ObjectId, x, Height, z, orient: heading), $"({Name} heading)");
    }

    /// <summary>Fallback of a deck fight with no sea left to go back to: the last port's dock.</summary>
    internal void ReturnToLastPort()
    {
        (int port, float[]? at) = PortLanding();
        ForceLand = false;
        if (at != null) GoTo(port, at[0], at[1], at[2]);
        else Travel(port);
    }
}
