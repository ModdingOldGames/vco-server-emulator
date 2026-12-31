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
        GainFightExperience(monster.KillExp, monster.KillExp);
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

    /// <summary>The captain's land fighting stats as his sheet shows them (AT, DF, HitRatio, DodgeRatio): BBO's deck sailors
    /// take their defence, hit and dodge from these and half the attack (docs/research/bbo-deep/sea.md).</summary>
    public (int Attack, int Defence, int Hit, int Dodge) DeckFightStats
        => (Math.Max(1, Properties.Int("AT", 1)), Math.Max(0, Properties.Int("DF", 0)), Math.Max(0, Properties.Int("HitRatio", 0)),
            Math.Max(0, Properties.Int("DodgeRatio", 0)));

    /// <summary>The fitted grappling hook's grade (item Level) and durability left in percent (100 for a hook that never wears).</summary>
    internal (int Grade, int DurabilityPercent) HookGrade()
    {
        string hook = Character.ShipHook;
        int grade = Math.Max(1, ItemCatalog.Number(hook, "Level", 1));
        int max = DurabilityMax(hook);
        return (grade, max <= 0 ? 100 : 100 * ArmDurability(hook, ram: false) / max);
    }

    /// <summary>A captain beaten on deck lost the boarding: it counts as his ship sunk in a sea battle [owner decision
    /// 2026-12-21], with the sinking's own settlement (LoseShip: wreck durability, the cannon rule, reputation) and its return
    /// (RespawnAfterSinking: the last port beside its Docker, else the port of the sea he fought in, the crew made up to the
    /// survivors). He goes from the deck straight to port, never back to the sea copy. toPort false (he is logging out): the
    /// settlement only; the next login is in the last port anyway.</summary>
    internal void LoseShipOnDeck(string by, int byShip, int seaScene, bool toPort)
    {
        if (!InWorld) return;
        LoseShip(by, byShip, boarded: true);
        if (toPort && SeaSunk) RespawnAfterSinking(seaScene);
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
