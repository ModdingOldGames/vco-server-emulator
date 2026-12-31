using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The automatic counter-attack of 0.70 ("Switch Retort", self property EnableRetort; "Attack any targets that attack you first, land targets
/// only"). What the 0.70 server did with it is not known; here [design]: a captain who stands idle takes up the fight with the monster that
/// strikes at him, as if he had clicked it. Off at every login; the client switches it on for a player who chose it.
/// A party bot told to stay does the same by itself, from where it stands (owner, 2026-12-30): only at what it reaches from there.
/// </summary>
public sealed partial class ClientSession
{
    public bool RetortEnabled { get; private set; }

    public void SwitchRetort()
    {
        RetortEnabled = !RetortEnabled;
        SetSocialProperty("EnableRetort", RetortEnabled ? 1 : 0);
    }

    /// <summary>On land, on his feet and with nothing in hand: no walk, fight, gathering, crafting, trade, stall or conversation.</summary>
    public bool StandsIdle => InWorld && !AtSea && Mover is { SecondsLeft: <= 0f } && RouteLegsLeft == 0 && Hp > 0
        && AutoAttackTarget == 0 && !Gathering && GameClock.TickCount64 >= _nextGatherAt && !GroundPickPending
        && _craftJob == null && !Trading && !StallOpen && !Talking;

    private bool Talking => TalkingTo != 0 && Context.Data.Npcs.TryGetValue(TalkingTo, out NpcDefinition? npc) && npc.Scene == Scene && InTalkReach(npc.X, npc.Z);

    /// <summary>A guard is left alone: to fight him is a crime, and that is the player's own choice.</summary>
    private void Retort(MonsterDefinition monster)
    {
        if (monster.Guard || !StandsIdle || !RetortEnabled && !HoldsPlace) return;
        if (HoldsPlace && !ReachesFromHere(monster)) return;
        StartAutoAttack(monster);
    }

    /// <summary>A party bot told to stay, on land: it strikes back, but goes after nobody (TickAutoAttack).</summary>
    private bool HoldsPlace => IsBot && PartyHold && !AtSea;

    private bool ReachesFromHere(MonsterDefinition monster)
    {
        MonsterState state = Context.World.Monster(monster, Copy);
        (float x, float z) = Mover!.Now();
        return ReachesFromHere(MathF.Sqrt((state.X - x) * (state.X - x) + (state.Z - z) * (state.Z - z)));
    }

    /// <summary>With the main hand, or with a loaded pistol in the other.</summary>
    private bool ReachesFromHere(float distance) => distance <= AttackReach || OffHandLoaded && distance <= OffHandShotReach;
}
