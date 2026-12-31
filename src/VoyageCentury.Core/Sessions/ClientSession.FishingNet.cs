using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The fishing net on the ship (OpenVCO addition, not 0.70 behaviour). While the captain fishes at sea the ship property
/// S/FishNet is 1, for the own ship and for every player who sees it; the OpenVCO client then hangs the round net
/// MODELS/fishnet.gm over both sides into the water (ShipFishingNet). 0.70 always sends 0: its ship inis keep the net
/// sections commented out and GameProj.dll never reads the value, so the 0.70 and BBO clients draw nothing for it.
/// The net goes out with a fishing attempt (TryGatherAt on a SKILL_HALIEUTICS node at sea) and comes in when the ship is
/// ordered to move, leaves the scene, the captain rests on land / stops working, the ship sinks or no attempt follows
/// within <see cref="FishingNetIdleMilliseconds"/> (the harvest autopilot rests up to 120 s for SP between attempts).
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>How long the net stays out after the last fishing attempt.</summary>
    public const int FishingNetIdleMilliseconds = 150_000;

    /// <summary>S/FishNet while the net is out (OpenVCO meaning; 0 = no net).</summary>
    public const int FishingNetShown = 1;

    private bool _fishingNetOut;
    private long _fishingNetUntil;

    /// <summary>The ship's net is out (S/FishNet = 1).</summary>
    public bool FishingNetOut => _fishingNetOut;

    /// <summary>A fishing attempt at sea: put the net out (or keep it out) for another idle period.</summary>
    public void ShowFishingNet()
    {
        if (!InWorld || !AtSea) return;
        _fishingNetUntil = GameClock.TickCount64 + FishingNetIdleMilliseconds;
        if (_fishingNetOut) return;
        _fishingNetOut = true;
        SendFishingNet();
    }

    /// <summary>Hauls the net in (no-op when it is not out).</summary>
    public void HideFishingNet()
    {
        if (!_fishingNetOut) return;
        _fishingNetOut = false;
        if (InWorld && AtSea) SendFishingNet();
    }

    /// <summary>The cast repeats on the same clock as a manual attempt. A move, a spent net,
    /// leaving the fishing ground or running out of SP or space ends it.</summary>
    public void TickFishingNet()
    {
        if (!_fishingNetOut) return;
        long now = GameClock.TickCount64;
        if (!InWorld || !AtSea || ShipHull <= 0 || now >= _fishingNetUntil)
        {
            HideFishingNet();
            return;
        }
        if (now < _nextGatherAt) return;
        if (NodeInReach() is not { Skill: "SKILL_HALIEUTICS" } ground || CannotGather(ground) != null ||
            Sp < Gameplay.Gathering.SpCost || !ground.Yields.Any(y => HasRoomForFind(y.Item)))
        {
            HideFishingNet();
            return;
        }
        TryGatherAt(ground);
    }

    /// <summary>
    /// The Command window's "Fish" (At Sea): one fishing attempt here, as the Harvest script's Gather step at a sea node, the
    /// net then casting again by itself while the ship lies still (TickFishingNet). Each refusal says what to do. Before, the
    /// Command window had no way to fish at sea, only the script (Soldier96 2026-12-26).
    /// </summary>
    public void FishHere()
    {
        if (!AtSea)
        {
            SystemMessage("You fish from your ship: put to sea and sail into the offshore waters around a port.");
            return;
        }
        if (NodeInReach() is not { Skill: "SKILL_HALIEUTICS" } ground)
        {
            SystemMessage("There are no fishing grounds here: fish in the offshore waters around a port (the \"... Offshore\" waters).");
            return;
        }
        if (CannotGather(ground) is { } why)
        {
            SystemMessage(why);
            return;
        }
        if (Mover != null && Distance(Mover.Now(), RouteEnd) > 0.5f)
        {
            SystemMessage("Stop your ship first: the net is cast while she lies still.");
            return;
        }
        TryGatherAt(ground);
    }

    private static float Distance((float X, float Z) a, (float X, float Z) b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    private void SendFishingNet()
    {
        PropertyBag update = SeaPackets.Known(new PropertyBag { ["S/FishNet"] = _fishingNetOut ? FishingNetShown : 0 });
        if (update.Count == 0) return;
        Send(ScenePackets.ObjectProperties(ProtocolConstants.SelfObjectId, update), _fishingNetOut ? "(net out)" : "(net in)");
        ToOthers(ScenePackets.ObjectProperties(ObjectId, update), $"({Name} net {(_fishingNetOut ? "out" : "in")})");
    }
}
