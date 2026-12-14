using System;

namespace OpenVCO.Bots.Knowledge
{
    /// <summary>
    /// The ambient sea traffic by its ship names (server SeaWorld.Traffic, docs/sea-combat.md 4d): a nation's merchant
    /// (trading ships, armed merchant convoys), its navy (patrols, cruisers, frigates) or a pirate smuggler. Attacking a
    /// merchant or navy ship costs amity with its nation, a navy ship also notoriety; navy ships hunt notorious captains.
    /// </summary>
    public static class TrafficShips
    {
        public enum Role { None, Merchant, Navy, Smuggler }

        public static Role RoleOf(string? name)
        {
            if (string.IsNullOrEmpty(name)) return Role.None;
            string n = name!;
            if (n.EndsWith("Smuggling Ship", StringComparison.OrdinalIgnoreCase)) return Role.Smuggler;
            if (n.IndexOf("Trading Ship", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Armed Merchant", StringComparison.OrdinalIgnoreCase) >= 0) return Role.Merchant;
            if (n.IndexOf("Patroling", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Patrolling", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Frigate", StringComparison.OrdinalIgnoreCase) >= 0 && n.IndexOf("Pirate", StringComparison.OrdinalIgnoreCase) < 0
                || n.IndexOf("Cruiser", StringComparison.OrdinalIgnoreCase) >= 0 || n.Equals("Patrol Warship", StringComparison.OrdinalIgnoreCase))
                return Role.Navy;
            return Role.None;
        }
    }
}
