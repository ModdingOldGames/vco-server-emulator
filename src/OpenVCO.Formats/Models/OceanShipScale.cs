using System;
using System.Numerics;

namespace OpenVCO.Formats.Models
{
    /// <summary>
    /// Drawn size of the small world-map ships (models/object/6011NNN.gm, the sea map's stand-ins for ship type 2011NNN, about
    /// 1/22 of the hull). The owner (2026-12-24): high-tier ships grew too big on the sea map, none may be bigger than the
    /// biggest everyday ship of 0.70's own sea map. Ceiling: the longest and the tallest model of the launch block scene
    /// 1000001.ini preloads first (premodel2-24, 6011001-6011034): both are the Destroyer 6011029, 2.37 long, 1.73 high
    /// (header bounds) [client]. A model above it is scaled down evenly by the one factor that fits it under both limits;
    /// everything else keeps its 0.70 size. Drawing only: speed, arrival distances and the server's collision stay.
    /// </summary>
    public static class OceanShipScale
    {
        /// <summary>Length (bounds z) of the longest launch-block world-map ship, the Destroyer 6011029 [client].</summary>
        public const float MaxLength = 2.3663f;

        /// <summary>Height (bounds y, keel to masthead) of the tallest launch-block world-map ship, also 6011029 [client].</summary>
        public const float MaxHeight = 1.7296f;

        /// <summary>The scale for a world-map ship model of these header bounds (x beam, y height, z length): 1, or less.</summary>
        public static float Factor(Vector3 boundsSize)
        {
            float f = 1f;
            if (boundsSize.Z > MaxLength) f = Math.Min(f, MaxLength / boundsSize.Z);
            if (boundsSize.Y > MaxHeight) f = Math.Min(f, MaxHeight / boundsSize.Y);
            return f;
        }

        /// <summary>World-map ship models: 6011001-6011998 except 6011099 (6011000 is their shared skeleton, 6011099 and
        /// 6011999 the battlefield marker).</summary>
        public static bool IsWorldMapShip(int model) => model > 6011000 && model < 6011999 && model != 6011099;
    }
}
