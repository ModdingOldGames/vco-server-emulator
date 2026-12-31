using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The Docker has a ship brought that lies in another port (owner's decision 2026-12-28). BBO brings her at once for its Pierage;
/// here she sails the measured way in her own time, also while her captain is away. The fee is paid when she is ordered, one ship
/// at a time, no calling back. She belongs to the new port from that moment and is only closed until she is in, so a crash can
/// neither lose nor double her. What she carries stays aboard; hold and crew go with the captain anyway.
/// </summary>
public sealed partial class ClientSession
{
    public const string BringShipCommand = "BringShip";

    /// <summary>Seconds until she is in; 0 for a ship that lies in port. Never more than the whole trip, whatever the clock says.</summary>
    public static int VoyageSeconds(OwnedShip owned, long now)
    {
        if (owned.ArrivesAt == 0) return 0;
        int trip = Math.Max(0, owned.TripSeconds);
        if (owned.ArrivesAt - now > trip) owned.ArrivesAt = now + trip; // the clock was set back: the rest begins anew, once
        return (int)Math.Max(0, owned.ArrivesAt - now);
    }

    private static bool UnderWay(OwnedShip owned) => VoyageSeconds(owned, GameClock.UnixSeconds) > 0;

    /// <summary>A colony lies on no chart, so nobody sails there or from there: "there" for a ship lying in one, "here" for a
    /// captain standing in one, else empty. The dock window shows the reason in place of the order.</summary>
    private string ColonyInTheWay(OwnedShip owned)
        => IsColony(DockOf(owned)) ? "there" : IsColony(HerePort) ? "here" : "";

    private static bool IsColony(string place) => place.StartsWith("Colony ", StringComparison.Ordinal);

    private static int Minutes(double seconds) => Math.Max(1, (int)Math.Ceiling(seconds / 60));

    private string UnderWayWords(OwnedShip owned) => $"{OwnedName(owned)} is under way to {PortShown(DockOf(owned))}, {Minutes(VoyageSeconds(owned, GameClock.UnixSeconds))} min left.";

    private int BringFee(OwnedShip owned)
    {
        int level = Math.Max(1, ShipTypeOf(owned).Tier);
        return Yard.Rules.BringShipFee * level * level;
    }

    /// <summary>How long a docked ship sails here from her port: her own sails, a full crew and an empty hold. Null: no known way.</summary>
    private int? BringSeconds(OwnedShip owned)
    {
        if (SeaDistances.For(Context.Settings).Between(DockOf(owned), HerePort) is not { } way) return null;
        ShipDefinition type = ShipTypeOf(owned);
        return Math.Max(60, (int)Math.Ceiling(SailingSeconds(way, type.Triangular + type.Square + type.Oar, 0, 1)));
    }

    /// <summary>Why this ship cannot be brought here now, or null.</summary>
    private string? BringRefusal(OwnedShip owned)
    {
        if (AtSea) return "Ships are brought to a port, not to a ship at sea.";
        if (ReferenceEquals(owned, ActiveShip)) return "That ship is already your flagship.";
        if (UnderWay(owned)) return UnderWayWords(owned);
        if (LiesHere(owned)) return $"{OwnedName(owned)} already lies in this port.";
        if (ColonyInTheWay(owned) is { Length: > 0 } colony)
            return colony == "there" ? "Your ship lies in a colony. Nobody sails there for you; fetch her yourself." : "You are in a colony. Nobody brings a ship here for you.";
        if (Character.Fleet!.Find(UnderWay) is { } other) return $"Only one ship can be brought at a time, and {OwnedName(other)} is still under way.";
        if (BringSeconds(owned) == null) return $"No crew knows the way from {PortShown(DockOf(owned))} to {PortShown(HerePort)}. She cannot be brought here.";
        if (Money < BringFee(owned)) return $"You need {BringFee(owned):N0} silver coins to have her brought here. You have {Money:N0}.";
        return null;
    }

    /// <summary>
    /// Orders a ship of the dock list to this port. <paramref name="serial"/> is that of the list the captain chose from and
    /// <paramref name="fee"/> what he agreed to: a second click, or a list from before a change, orders and costs nothing.
    /// </summary>
    public void BringShip(int serial, int index, int fee)
    {
        EnsureFleet();
        EnsureShipState();
        if (!_dockOpen)
        {
            SystemMessage("Visit the dock at a shipyard to change ships.");
            return;
        }
        if (serial != _fleetSerial || _listMode != FleetListDock || index < 1 || index > _listRows.Count || _listRows[index - 1] >= Character.Fleet!.Count)
        {
            OpenDock();
            return;
        }
        OwnedShip owned = Character.Fleet![_listRows[index - 1]];
        if (BringRefusal(owned) is { } refusal)
        {
            SystemMessage(refusal, SystemMessageKind.Prompt);
            OpenDock();
            return;
        }
        if (fee != BringFee(owned) || BringSeconds(owned) is not { } seconds)
        {
            OpenDock();
            return;
        }
        string from = DockOf(owned);
        SetMoney(Money - fee);
        (owned.Port, owned.Berth) = (DockHere, BerthHere);
        (owned.TripSeconds, owned.ArrivesAt) = (seconds, GameClock.UnixSeconds + seconds);
        Save();
        SystemMessage($"You pay {fee:N0} silver coins. {OwnedName(owned)} sails from {PortShown(from)} to {PortShown(HerePort)} and arrives in {Minutes(seconds)} min.");
        Log.Info(Tag, $"{Name} has {OwnedName(owned)} ({owned.Model}) brought from {from} to {HerePort} for {fee}, {seconds} s");
        OpenDock();
    }

    /// <summary>Tells the captain that his ship is in, at the moment or when he is back in the world.</summary>
    private void TickShipVoyage()
    {
        if (Character.Fleet is not { } fleet) return;
        bool any = false;
        foreach (OwnedShip owned in fleet)
        {
            if (owned.ArrivesAt == 0 || UnderWay(owned)) continue;
            (owned.ArrivesAt, owned.TripSeconds) = (0, 0);
            any = true;
            SystemMessage($"{OwnedName(owned)} has arrived in {PortShown(DockOf(owned))}.", SystemMessageKind.Upgrade);
        }
        if (!any) return;
        Save();
        if (_dockOpen) OpenDock();
    }
}
