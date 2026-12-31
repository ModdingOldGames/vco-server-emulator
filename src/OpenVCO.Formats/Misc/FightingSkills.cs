using System;

namespace OpenVCO.Formats.Misc
{
    /// <summary>The skills one fights with on land. One list for the overland expeditions: how hard a road is for a captain goes by the best of them
    /// (OverlandChance), and the roads' own coats and hats ask for any one of them (the content generator).</summary>
    public static class FightingSkills
    {
        public static readonly string[] All = { "SKILL_HAND", "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT" };

        public static bool Has(string skill) => Array.IndexOf(All, skill) >= 0;
    }
}
