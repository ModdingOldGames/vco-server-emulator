using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Attacking on the world map (High Seas). A click on an NPC ship or an attack on a captain no longer moves the fight offshore
/// at once: the ship sails after the target on the world map and the battle starts (in the offshore scene of the nearest
/// port, IGG "Fight in a Sea Battle": "When the battle begins, it will turn into the scene in offing") only once the two
/// ships meet (OceanContactRadius, the radius at which world-map hunters catch a captain; Soldier96 2026-12-18 SEA-05). The player's own sailing order
/// ends the pursuit. [Soldier96 rc6 SEA-01: "it needs a fix with the encounters, as they work if ur really close chasing
/// someone, same worked for player pvp too" - tester memory of 0.70; the distances are estimates.]
/// </summary>
public sealed partial class ClientSession
{
    private int _pursuitShip;
    private ClientSession? _pursuitPlayer;
    private long _pursuitStartedAt;
    private long _pursuitSteeredAt;
    private (float X, float Z) _pursuitAimedAt;

    /// <summary>True while the ship sails after a target on the world map.</summary>
    public bool OceanPursuing => _pursuitShip != 0 || _pursuitPlayer != null;

    /// <summary>Object id of the world-map NPC ship being pursued (0 = none).</summary>
    public int OceanPursuitShip => _pursuitShip;

    /// <summary>The captain being pursued on the world map (null = none).</summary>
    public ClientSession? OceanPursuitPlayer => _pursuitPlayer;

    private bool BeginOceanPursuit(float targetX, float targetZ, string name)
    {
        (float x, float z) = Mover!.Now();
        if (SeaDistance(x, z, targetX, targetZ) > Sea.Combat.OceanPursuitRadius)
        {
            SeaNotice($"The {name} is too far away to pursue.");
            return false;
        }
        _pursuitStartedAt = SeaWorld.Now;
        _pursuitSteeredAt = 0;
        _pursuitAimedAt = (float.NaN, float.NaN);
        return true;
    }

    private void PursueShip(SeaNpcState ship)
    {
        StopOceanPursuit();
        if (!BeginOceanPursuit(ship.X, ship.Z, ship.Definition.Name)) return;
        _pursuitShip = ship.Definition.Id;
        SeaNotice($"Pursuing the {ship.Definition.Name}.");
        TickOceanPursuit();
    }

    private void PursuePlayer(ClientSession target)
    {
        StopOceanPursuit();
        if (target.Mover == null) return;
        (float tx, float tz) = target.Mover.Now();
        if (!BeginOceanPursuit(tx, tz, $"ship of {target.Name}")) return;
        _pursuitPlayer = target;
        SeaNotice($"Pursuing {target.Name}.");
        TickOceanPursuit();
    }

    public void StopOceanPursuit()
    {
        _pursuitShip = 0;
        _pursuitPlayer = null;
    }

    /// <summary>World combat clock (250 ms): steer after the target and engage when close.</summary>
    public void TickOceanPursuit()
    {
        if (!OceanPursuing) return;
        if (!InWorld || !OnOcean || SeaSunk || AwaitingReturn || Mover == null)
        {
            StopOceanPursuit();
            return;
        }
        float targetX, targetZ;
        string name;
        SeaNpcState? ship = null;
        ClientSession? player = _pursuitPlayer;
        if (player != null)
        {
            if (!player.InWorld || !player.OnOcean || player.Scene != Scene || player.Copy != Copy || player.Mover == null || player.SeaSunk)
            {
                SeaNotice($"You lost sight of {player.Name}.");
                StopOceanPursuit();
                return;
            }
            (targetX, targetZ) = player.Mover.Now();
            name = player.Name;
        }
        else
        {
            ship = Sea.FindFor(this, _pursuitShip);
            if (ship == null || ship.Dead || ship.Gone || ship.Engaged)
            {
                StopOceanPursuit();
                return;
            }
            (targetX, targetZ) = (ship.X, ship.Z);
            name = "the " + ship.Definition.Name;
        }
        (float x, float z) = Mover.Now();
        float distance = SeaDistance(x, z, targetX, targetZ);
        long now = SeaWorld.Now;
        if (distance <= Sea.Combat.OceanContactRadius)
        {
            StopOceanPursuit();
            if (ship != null) Sea.Engage(ship, this, byHand: true);
            else EngagePlayerOffshore(player!);
            return;
        }
        if (distance > Sea.Combat.OceanPursuitRadius || now - _pursuitStartedAt > Sea.Combat.OceanPursuitSeconds * 1000L)
        {
            SeaNotice($"{char.ToUpperInvariant(name[0])}{name[1..]} got away.");
            StopOceanPursuit();
            return;
        }
        // steer again when the target has moved away from the point aimed at, at most once a second
        bool drifted = float.IsNaN(_pursuitAimedAt.X) || SeaDistance(_pursuitAimedAt.X, _pursuitAimedAt.Z, targetX, targetZ) > Sea.Combat.OceanAggroRadius * 0.25f;
        if (!drifted || now - _pursuitSteeredAt < 1000) return;
        _pursuitSteeredAt = now;
        _pursuitAimedAt = (targetX, targetZ);
        MoveTo(targetX, targetZ);
    }

    /// <summary>Two captains close on the world map: both are taken to the offshore scene of the port nearest the attacker,
    /// where the attacker opens fire. The attack counts (notoriety, reputation) when it begins.</summary>
    private void EngagePlayerOffshore(ClientSession target)
    {
        if (!MayAttackPlayer(target, out string reason))
        {
            if (reason.Length > 0) SystemMessage(reason, SystemMessageKind.Prompt);
            return;
        }
        // SEA-03: both captains go into one open-sea battle copy (else the nearest port's offshore scene)
        OpenSeaBattle? battle = Sea.OpenSeaBattlesOn ? Sea.OpenSeaBattleFor(this) : null;
        SceneLink? link = battle == null ? NearestOffshoreLink() : null;
        if (battle == null && link == null) return;
        if (DuelPartner != target && !AtWarWith(target)) OnAttackInitiated(target);
        target.StopOceanPursuit();
        string? place = battle != null ? (Sea.EnterOpenSeaBattle(this, battle, 0) ? OpenSeaPlace : null) : EnterSeaBattle(link!);
        if (place == null) return;
        if (battle != null) Sea.EnterOpenSeaBattle(target, battle, 1);
        else target.EnterSeaBattle(link!);
        SystemMessage($"You catch up with {target.Name}: {BattleMovedText(place)}.", SystemMessageKind.System);
        target.SystemMessage($"{Name} catches up with you: {BattleMovedText(place)}.", SystemMessageKind.System);
        target.MarkAttacked();
        MarkAttacked();
        Log.Info(Tag, $"{Name} engages {target.Name} on the world map; fought offshore in {Scene}");
        FirePlayerBroadside(target);
    }
}
