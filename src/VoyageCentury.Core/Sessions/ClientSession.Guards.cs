using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The city guards at the suburb gates (Data/CityGuards): they set on a notorious captain (Pink or Red name, a wanted pirate
/// outside the pirates' haven) or an enemy of their nation (negative amity) who comes in sight, and a captain they beat is
/// not knocked out but arrested and taken to prison, as the guards of the cities and docks do on entry (ClientSession.Pvp
/// CheckGuards; 2007 FAQ "notorious ... attacked by NPC and put into prison" [2007]). Whoever attacks a guard turns pink
/// (by the rule of the city fleets at sea: attacking a patrol earns notoriety, 0.70 Suspend.ini Other_000010503) [server].
/// </summary>
public sealed partial class ClientSession
{
    private long _guardWarnedAt;

    /// <summary>Whether the guard sets on this player when it sees him.</summary>
    public bool WantedByGuards(MonsterDefinition guard)
    {
        if (!InWorld || AtSea || Hp <= 0 || Fallen || Imprisoned || _guardArrest) return false;
        if (Character.Notoriety > 0) return !(IsPirate && Pvp.PirateHavenGroups.Contains(guard.Scene / 1000));
        string nation = GuardNation(guard);
        return nation.Length > 0 && NationAmity(nation) < 0;
    }

    /// <summary>The nation the guard serves: the one of its city.</summary>
    private string GuardNation(MonsterDefinition guard) => NationOfScene(guard.Scene / 1000 * 1000 + 1);

    /// <summary>A guard has set on this player: say so (once in a while).</summary>
    public void GuardsSetOn(MonsterDefinition guard)
    {
        long now = GameClock.TickCount64;
        if (now - _guardWarnedAt < 15_000) return;
        _guardWarnedAt = now;
        SystemMessage(Character.Notoriety > 0
            ? $"The {guard.Name} recognises you: \"Halt, in the name of the law!\""
            : $"The {guard.Name} of {GuardNation(guard)} recognises an enemy of the country: \"Halt!\"", SystemMessageKind.System);
    }

    /// <summary>The guard's blow would have knocked the player out: he is overpowered and arrested instead.</summary>
    private void ArrestedByGuard(MonsterDefinition guard, MonsterState state)
    {
        state.Target = null;
        if (_guardArrest) return;
        _guardArrest = true;
        SetHp(Math.Max(1, MaxHp / 4));
        StopAutoAttack();
        StopAutoGather();
        // the shot is seen and the captain led off a moment later (as the guards at a port gate, CheckNationGuards)
        Sea.Later(1.5, () =>
        {
            _guardArrest = false;
            if (!InWorld || Imprisoned || Scene != guard.Scene) return;
            LeadAway(guard);
        });
    }

    private bool _guardArrest;

    private void LeadAway(MonsterDefinition guard)
    {
        string nation = GuardNation(guard);
        if (Character.Notoriety <= 0 && nation.Length > 0 && NationAmity(nation) < 0)
        {
            // served, the prisoner is a friend of the nation again (as CheckNationGuards)
            Character.NationAmity[nation] = 0;
            SendCountryAmity();
            Arrest($"The guards of {nation} overpower an enemy of their country");
            return;
        }
        Arrest("The guards overpower you");
    }

    /// <summary>A blow at a guard: the attacker's name turns pink (no experience, silver or spoils come from a guard).</summary>
    private void OffendGuards(MonsterDefinition guard)
    {
        if (Character.Notoriety >= Pvp.PinkNotoriety) return;
        Character.Notoriety = Pvp.PinkNotoriety;
        Character.NotorietyClock = 0;
        SetProperty("Notoriety", Character.Notoriety, visibleToOthers: true);
        SystemMessage($"You attacked a {guard.Name}: your name turns pink, and the guards will arrest you.", SystemMessageKind.System);
        Save();
    }
}
