namespace OpenVCO.Bots.Personas
{
    /// <summary>
    /// The ship class a persona's captain rebuilds towards (the rebuild window's Battle / Merchant / Adventure radios;
    /// ShipDefinition.Kind 0 / 1 / 2). A rebuild asks for the ship attribute of that class (Military Equipment, Structure,
    /// Maneuverability), which the role's own work at sea raises: sea fighters sink ships, traders haul and sell, explorers
    /// sail. Shared by the population's abstract tier and the playing bots, so a bot keeps one class whichever tier plays it.
    /// </summary>
    public static class ShipClasses
    {
        public const int Battle = 0, Merchant = 1, Adventure = 2;

        /// <summary>
        /// Traders and the gatherers and crafters who haul their goods: merchant ships; pirate hunters and fighters: battle
        /// ships; adventurers (explorers): adventure ships; socialites have no calling and take one by their seed [server choice].
        /// </summary>
        public static int ForPersona(string persona, int seed)
        {
            switch ((persona ?? "").Trim().ToLowerInvariant())
            {
                case "trader":
                case "gatherer":
                case "crafter":
                    return Merchant;
                case "pirate":
                case "sailor":
                case "grinder":
                    return Battle;
                case "adventurer":
                case "mixed":
                    return Adventure;
                default:
                    return (int)((uint)seed % 3);
            }
        }

        public static string Name(int kind) => kind switch { Merchant => "merchant", Adventure => "adventure", _ => "battle" };
    }
}
