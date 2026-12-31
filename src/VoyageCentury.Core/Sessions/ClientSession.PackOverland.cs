using System.Globalization;
using OpenVCO.Formats.Navigation;
using OpenVCO.Formats.Scenes;
using VoyageCentury.Core.Data;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The pack animal on an overland expedition (docs/design/packanimal.md 11, docs/design/expeditions.md 12). It comes along and
/// its bag stays open. At a stop it stands beside the Packmaster, off the ways, the talks and the fights; that is a picture on
/// the client only and blocks nobody. A captain who has none is lent a donkey for the road.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Metres from the Packmaster to the middle of the animal, and from there to its head and tail.</summary>
    private const float PackBesideMaster = 1.9f, PackHalfLength = 1.1f;

    /// <summary>The run has begun. The first road, which is a lesson, lends nothing.</summary>
    private void PackSetsOut(OverlandTrip trip)
    {
        if (trip.Free || !LendPackAnimal()) return;
        SystemMessage($"{trip.Packmaster.Name} lends you a donkey for the road. Your bag has a tab for what it carries.", SystemMessageKind.Information);
    }

    /// <summary>A find of the road when the bag is full: on the animal, if its captain wants that.</summary>
    private bool PackTakesFind(string item, int amount) => LoadFind(item, amount, "(overland find)");

    /// <summary>Whether it is out of the way here: somebody else's animal at a stop, or a room of ours that is no road.</summary>
    private bool PackWaitsOutside
        => RoomFile.IsRoom(Scene) && (Rooms.Get(Scene) is not { IsTrail: true } || Overland.At(this) is { } live && live.Holder != this);

    /// <summary>Where it stands at a stop: "x,y,z,degrees"; "" = it walks behind its owner.</summary>
    private string PackStand()
    {
        if (Overland.At(this) is not { } live || live.Holder != this || Rooms.Get(live.Map) is not { } room || room.Place("packmaster") is not { } master) return "";
        NavGrid? grid = MovementGridOf(live.Map, atSea: false);
        (float Room, float X, float Z, float Facing) best = (float.MinValue, master.X, master.Z, master.Facing);
        for (int i = 0; i < 16; i++)
        {
            double turn = (master.Facing + i * 22.5) * Math.PI / 180;
            float x = master.X + PackBesideMaster * (float)Math.Sin(turn), z = master.Z + PackBesideMaster * (float)Math.Cos(turn);
            // it stands across the line to him: he is at its shoulder, not under its feet
            foreach (float facing in new[] { master.Facing + i * 22.5f + 90f, master.Facing + i * 22.5f + 270f })
            {
                (float dx, float dz) = ((float)Math.Sin(facing * Math.PI / 180) * PackHalfLength, (float)Math.Cos(facing * Math.PI / 180) * PackHalfLength);
                if (grid != null && !(grid.IsWalkable(x, z) && grid.IsWalkable(x + dx, z + dz) && grid.IsWalkable(x - dx, z - dz))) continue;
                // as far as can be from where people arrive, stand, fight and look at things; before him nobody can talk
                float room1 = room.Places.Where(p => p != master).Select(p => Distance(p.X, p.Z)).Concat(room.Triggers.Select(t => Distance(t.X, t.Z))).DefaultIfEmpty(99f).Min();
                if (i is <= 2 or >= 14) room1 -= 100f;
                if (Math.Abs(((facing - master.Facing) % 360 + 540) % 360 - 180) < 91f) room1 += 0.5f; // it looks where he looks
                if (room1 > best.Room) best = (room1, x, z, facing);
            }

            float Distance(float px, float pz) => (float)Math.Sqrt((px - x) * (px - x) + (pz - z) * (pz - z));
        }
        if (best.Room == float.MinValue) return "";
        return string.Create(CultureInfo.InvariantCulture, $"{best.X:0.##},{master.Y:0.##},{best.Z:0.##},{(best.Facing % 360 + 360) % 360:0.#}");
    }
}
