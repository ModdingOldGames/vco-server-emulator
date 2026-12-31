using System;

namespace OpenVCO.Protocol
{
    /// <summary>The pieces of treasure maps by their article keys (namelist cbtsp1-5), for the server and the scripts alike; whole maps
    /// are other articles.</summary>
    public static class MapPieces
    {
        private const string Key = "cbtsp";

        /// <summary>A piece of any of the five kinds, those of the open sea (cbtsp5) too.</summary>
        public static bool Any(string item) => item.Length == Key.Length + 1 && item.StartsWith(Key, StringComparison.Ordinal);

        /// <summary>One of the four kinds that make treasure maps: Metal Board, Slate, Old scroll and Parchment (cbtsp1-4).</summary>
        public static bool OfTreasureMaps(string item) => Any(item) && item[Key.Length] >= '1' && item[Key.Length] <= '4';
    }
}
