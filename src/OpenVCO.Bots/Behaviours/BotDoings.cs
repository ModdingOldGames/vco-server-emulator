using System.Collections.Generic;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// What a bot is doing, in words a player understands: its answers named the behaviour's class ("Right now: grind."), which no
    /// language table knows. Every phrase stands in data/i18n/&lt;language&gt;/bots.json. None contains " in ": the place may follow.
    /// </summary>
    public static class BotDoings
    {
        public const string Nothing = "looking around", Unknown = "busy with something";

        public static readonly IReadOnlyDictionary<string, string> Phrases = new Dictionary<string, string>
        {
            ["Appraise"] = "getting my finds authenticated",
            ["ArenaFight"] = "fighting an arena match",
            ["ArenaPrep"] = "getting ready for the arena",
            ["ArenaSea"] = "fighting an arena match",
            ["BrowseStalls"] = "browsing the stalls",
            ["Craft"] = "crafting stuff",
            ["Defend"] = "fighting back",
            ["Duel"] = "fighting a duel",
            ["Evade"] = "running from an attacker",
            ["Farm"] = "hunting monsters",
            ["Fish"] = "fishing",
            ["Follow"] = "following a friend",
            ["Gather"] = "gathering",
            ["Grind"] = "hunting monsters",
            ["Guard"] = "standing guard",
            ["HangAround"] = "taking it easy",
            ["Harvest"] = "gathering",
            ["LeaveGuardedTown"] = "keeping away from the guards",
            ["Loiter"] = "taking it easy",
            ["Outfit"] = "shopping for clothes",
            ["Party"] = "travelling with my team",
            ["PetTame"] = "taming a pet",
            ["Pirate"] = "hunting pirates",
            ["Planting"] = "tending my crops",
            ["Quest"] = "doing a quest",
            ["Repair"] = "getting my gear fixed",
            ["Repent"] = "lying low to clear my name",
            ["Rest"] = "resting a bit",
            ["SeaBattle"] = "fighting at sea",
            ["SeaEvade"] = "running from a stronger ship",
            ["SellLoot"] = "selling loot",
            ["ShipRebuild"] = "having my ship rebuilt",
            ["Socialize"] = "chatting with people",
            ["Stall"] = "minding my stall",
            ["Tavern"] = "having a drink at the tavern",
            ["Trade"] = "on a trade run",
            ["TradeRoute"] = "on a trade run",
            ["TreasureHunt"] = "digging for treasure",
            ["Unload"] = "clearing out my bag",
            ["VisitInterior"] = "having a look inside",
            ["WaitForPlayer"] = "waiting for a friend",
            ["Wander"] = "strolling about",
        };

        /// <param name="behaviour">BotStats.Behaviour: the behaviour's name, with its phase behind a colon in an arena fight; empty between two</param>
        public static string Phrase(string? behaviour)
        {
            if (string.IsNullOrEmpty(behaviour)) return Nothing;
            int phase = behaviour!.IndexOf(':');
            return Phrases.TryGetValue(phase < 0 ? behaviour : behaviour.Substring(0, phase), out string? phrase) ? phrase : Unknown;
        }
    }
}
