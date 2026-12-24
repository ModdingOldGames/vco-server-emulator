using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The "Smoke" emote (docs/protocol.md): the player takes out a pipe and smokes until he moves, fights, is hit, speaks to an NPC,
/// plays another action or asks again; chat goes on over a pipe. It is a state of the player and no 0x11 action, since it goes on: the property
/// <see cref="SmokingProperty"/> (0 = no, else the pipe) goes to him and to everyone around, also to those who come later
/// (PublicProperties). It costs nothing and does nothing. The 0.70 client does not know the property and shows nothing.
/// </summary>
public sealed partial class ClientSession
{
    public const string SmokingProperty = "Smoking";

    /// <summary>The emote's name in "DoAction &lt;name&gt;".</summary>
    public const string SmokeEmote = "smoke";

    /// <summary>The pipe smoked: 1 short and bent, 2 short and straight (3 chibouk, 4 kiseru, 5 carved: SmokeProps.Pipes).
    /// Nationality is not modelled and all player looks are European, so men get the bent and women the straight one.</summary>
    private int OwnPipe => Properties.Int("Face", 1) % 2 == 0 ? 2 : 1;

    public bool Smoking => Properties.Int(SmokingProperty, 0) > 0;

    /// <summary>Starts smoking, standing or seated, or puts the pipe away.</summary>
    public void ToggleSmoking()
    {
        if (Smoking)
        {
            StopSmoking();
            return;
        }
        if (Mover == null || !InWorld || !PropertyTable.Has(SmokingProperty)) return;
        if (AtSea)
        {
            SystemMessage("This function cannot be used at sea.");
            return;
        }
        if (Hp <= 0 || StallOpen || InCombat || InBoardingFight || AwaitingReturn)
        {
            SystemMessage("You cannot smoke now.");
            return;
        }
        StopAutoAttack();
        StopAutoGather();
        StopLootWalk();
        if (!Resting)
        {
            // stops walking where he is, like every emote (PlayAction)
            ClearRoute();
            (float x, float z) = Mover.Now();
            Mover.MoveTo(x, z);
            int facing = Mover.HeadingNow();
            Send(ScenePackets.PlaceObject(ProtocolConstants.SelfObjectId, x, Height, z, orient: facing), "(smokes)");
            ToOthers(ScenePackets.PlaceObject(ObjectId, x, Height, z, orient: facing), $"({Name} smokes)");
        }
        SetProperty(SmokingProperty, OwnPipe, visibleToOthers: true);
    }

    /// <summary>Puts the pipe away. Called by whatever ends it: moves and actions (ClearRoute), blows, death, an NPC's dialogue, a stall,
    /// leaving the scene.</summary>
    public void StopSmoking()
    {
        if (Smoking) SetProperty(SmokingProperty, 0, visibleToOthers: true);
    }
}
