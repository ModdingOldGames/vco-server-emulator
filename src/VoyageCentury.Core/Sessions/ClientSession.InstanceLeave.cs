using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The Leave button in a land instance (rc10 owner request): the same HUD button as the sea battlefield's (0.70
/// Other_00000546 "切出场景", server script <c>CanLeaveGroup</c>, click sends <c>LeaveGroup</c>, see ClientSession.OffshoreDock).
/// It shows on every floor of an instance copy, greys while the player is in combat (hit by a monster or a player within
/// <see cref="InstanceLeaveQuietSeconds"/>, auto-attacking, or a live monster is after him) and takes him back outside to
/// the instance's portal (InstanceDirectory.Leave), which leaves the copy. In combat the click says
/// "You cannot leave during combat." [server: the 0.70 land instances had no such button; owner decision 2026-12-19].
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Seconds without being attacked before the Leave button of an instance works again [server estimate].</summary>
    public const int InstanceLeaveQuietSeconds = 10;

    public const string InstanceLeaveCombatText = "You cannot leave during combat.";

    private LeaveGroupState _instanceLeaveSent = LeaveGroupState.Hidden;
    private (int Scene, int Copy) _instanceLeaveScene;

    /// <summary>In a land fight now: attacked lately, auto-attacking, or a live monster of this floor's copy is after him.</summary>
    public bool InLandCombat
    {
        get
        {
            if (_attackedAt != 0 && GameClock.TickCount64 - _attackedAt < InstanceLeaveQuietSeconds * 1000L) return true;
            if (AutoAttackTarget != 0) return true;
            foreach (MonsterDefinition monster in Context.Data.Monsters.Values)
            {
                if (monster.Scene != Scene) continue;
                MonsterState state = Context.World.Monster(monster, Copy);
                if (!state.Dead && state.Target == this) return true;
            }
            return false;
        }
    }

    /// <summary>The Leave button's LeaveGroup in a land instance copy: out to the portal, or refused in combat. False
    /// outside a land instance copy.</summary>
    public bool LeaveInstance()
    {
        InstanceDirectory instances = InstanceDirectory.Of(Context);
        if (instances.LandCopyOf(this) == null) return false;
        if (InLandCombat)
        {
            SystemMessage(InstanceLeaveCombatText, SystemMessageKind.Prompt);
            RefreshInstanceLeave();
            return true;
        }
        _instanceLeaveSent = LeaveGroupState.Hidden;
        Send(UiPackets.CanLeaveGroup(LeaveGroupState.Hidden), "(instance leave button hidden)");
        return instances.Leave(this);
    }

    /// <summary>Once a second (InstanceDirectory.Tick): the Leave button's state in a land instance copy, sent on a change
    /// and again in each new floor; hidden once he is out (unless another Leave button owns it: offshore, battlefields).</summary>
    public void RefreshInstanceLeave()
    {
        if (!InWorld) return;
        bool inside = InstanceDirectory.Of(Context).LandCopyOf(this) != null;
        if (!inside)
        {
            if (_instanceLeaveSent == LeaveGroupState.Hidden) return;
            _instanceLeaveSent = LeaveGroupState.Hidden;
            if (!AtSea) Send(UiPackets.CanLeaveGroup(LeaveGroupState.Hidden), "(instance leave button hidden)");
            return;
        }
        LeaveGroupState state = InLandCombat ? LeaveGroupState.Disabled : LeaveGroupState.Scene;
        if (state == _instanceLeaveSent && _instanceLeaveScene == (Scene, Copy)) return;
        _instanceLeaveSent = state;
        _instanceLeaveScene = (Scene, Copy);
        Send(UiPackets.CanLeaveGroup(state), state == LeaveGroupState.Scene ? "(instance leave button)" : "(instance leave button greyed: in combat)");
    }

    /// <summary>0x0f SceneLoaded: the Leave button again (a CanLeaveGroup sent while the floor was still loading is lost).</summary>
    public void ResendInstanceLeave()
    {
        if (_instanceLeaveSent == LeaveGroupState.Hidden) return;
        _instanceLeaveScene = (0, 0);
        RefreshInstanceLeave();
    }
}
