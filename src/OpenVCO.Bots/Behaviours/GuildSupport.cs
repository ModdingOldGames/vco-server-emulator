namespace OpenVCO.Bots.Behaviours
{
    /// <summary>What a bot says in the team chat when it signs for its captain's new guild (server GuildDirectory.Create).</summary>
    public static class GuildSupport
    {
        private static readonly string[] Joins =
        {
            "Signed! Count me in, captain.",
            "My name is on the parchment. To our guild!",
            "Where do I sign? There. We sail together now.",
            "Signed and proud of it. Lead on!",
        };

        private static readonly string[] Witnesses =
        {
            "I sign as a witness. My own guild keeps me, though.",
            "You have my signature. I stay with my own guild.",
            "Witnessed! Fair winds to your new guild.",
            "Signed. My guild and yours should be friends.",
        };

        /// <summary>The line of the supporter at this place in the team: a new member's or a witness's.</summary>
        public static string Line(bool joins, int place)
        {
            string[] lines = joins ? Joins : Witnesses;
            return lines[place % lines.Length];
        }
    }
}
