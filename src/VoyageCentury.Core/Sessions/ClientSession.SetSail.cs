using VoyageCentury.Core.Data;
using OpenVCO.Formats.Navigation;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// "Set sail" and "Cast anchor" of the Command Window (fun.ini fun4 / fun5, "AutoDrive 1" / "AutoDrive 0"). Set sail: the ship
/// gathers way and holds her course until the anchor is cast; a click on the sea gives a new course, and she sails on beyond
/// the point clicked. Cast anchor: she loses way and stands. Until 2026-12-29 the two only wrote the property the buttons are
/// lit by and the ship did not stir (SEA-13). How far ahead a course is laid and that she stops before land are ours [server];
/// the original's client only knows the property (0.70 window/fun.ini, CommandFunctions in the client).
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>How far ahead of her the course is laid (units), and how much of it may be left before it is laid anew.</summary>
    private const float SailOnReach = 240f, SailOnRenew = 40f, SailOnLeast = 12f;
    private const double SailOnSeconds = 1.0;

    private int _sailOnSerial;

    /// <summary>The ship sails on until the anchor is cast.</summary>
    public bool SailsOn => Properties.Int("AutoDrive", 0) > 0;

    public void SetSailOrAnchor(bool sail)
    {
        if (!AtSea || Mover == null || AwaitingReturn)
        {
            SystemMessage("This works at sea only.", SystemMessageKind.Prompt);
            EndSailOn();
            return;
        }
        if (HelmHeld)
        {
            SystemMessage("Your crew is still at the last manoeuvre.", SystemMessageKind.Prompt);
            return;
        }
        if (!sail)
        {
            EndSailOn();
            CastAnchor();
            SystemMessage("The anchor is cast.", SystemMessageKind.Prompt);
            return;
        }
        // under way already: she keeps the course she is on and sails on beyond its end
        bool underWay = RouteLegsLeft > 0 || Mover.SecondsLeft > 0f;
        if (!underWay && !SailAhead())
        {
            SystemMessage("Land lies ahead: click on open water to give a course.", SystemMessageKind.Prompt);
            return;
        }
        SetProperty("AutoDrive", 1);
        SystemMessage("The sails are set.", SystemMessageKind.Prompt);
        WatchSailOn(++_sailOnSerial, Scene);
    }

    private void EndSailOn()
    {
        _sailOnSerial++;
        if (SailsOn) SetProperty("AutoDrive", 0);
    }

    /// <summary>She loses way along her bow, as at the end of any course; on the world map she stands at once.</summary>
    private void CastAnchor()
    {
        (float x, float z) = Mover!.Now();
        float way = Mover.SpeedNow;
        EndHandHelm();
        if (way > 0.05f && !OnOcean)
        {
            double bow = Mover.HeadingNow() * Math.PI / 1800.0;
            float run = ShipManeuver.BrakingDistance(way, ManoeuvreSettings()) + 0.3f;
            float gx = x + (float)Math.Sin(bow) * run, gz = z + (float)Math.Cos(bow) * run;
            if (MovementGrid is not { } grid || grid.LineOfSight(x, z, gx, gz))
            {
                SailStunt(gx, gz, ShipSpeed);
                _atAnchor = true;
                return;
            }
        }
        ClearRoute();
        StraightLeg(x, z, 0.05f);
        _atAnchor = true;
    }

    /// <summary>Lays a course straight ahead as far as there is water; false when there is hardly any.</summary>
    private bool SailAhead()
    {
        (float x, float z) = Mover!.Now();
        double bow = Mover.HeadingNow() * Math.PI / 1800.0;
        (float dx, float dz) = ((float)Math.Sin(bow), (float)Math.Cos(bow));
        float reach = SailOnReach;
        if (MovementGrid is { } grid)
            while (reach >= SailOnLeast && !grid.LineOfSight(x, z, x + dx * (reach + 6f), z + dz * (reach + 6f))) reach -= 6f;
        if (reach < SailOnLeast) return false;
        MoveTo(x + dx * reach, z + dz * reach);
        return true;
    }

    private void WatchSailOn(int serial, int scene)
    {
        Sea.Later(SailOnSeconds, () =>
        {
            if (serial != _sailOnSerial) return;
            if (!InWorld || !AtSea || Mover == null || Scene != scene || AwaitingReturn)
            {
                EndSailOn();
                return;
            }
            // a ram, a grapple or an order in hand goes first; the course is laid anew when little of it is left and her bow
            // points along it (never in the middle of a turn: she would straighten up there)
            (float ex, float ez) = RouteEnd;
            (float x, float z) = Mover.Now();
            float left = RouteLegsLeft > 0 || Mover.SecondsLeft > 0f ? SeaDistance(x, z, ex, ez) : 0f;
            if (SteeringByHand)
            {
                WatchSailOn(serial, scene);
                return;
            }
            bool onCourse = left < 0.5f || Math.Abs(RelativeBearing(Mover.HeadingNow(), ex - x, ez - z)) < 30;
            if (!HelmHeld && left < SailOnRenew && onCourse && !SailAhead() && left < 0.5f)
            {
                EndSailOn();
                SystemMessage("Land lies ahead: the anchor is cast.", SystemMessageKind.Prompt);
                return;
            }
            WatchSailOn(serial, scene);
        });
    }
}
