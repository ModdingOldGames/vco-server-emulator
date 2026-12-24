using System.Globalization;

namespace OpenVCO.Protocol
{
    /// <summary>
    /// Text of client commands (payload of <see cref="ClientPackets.Command"/> / <see cref="ClientPackets.Text"/>).
    /// The beta client sends most game actions as words, e.g. "3DST x z" (stop), "DoAction n" (emote), "Select v i n" (shop).
    /// The full catalogue is in docs/protocol.md.
    /// </summary>
    public static class TextCommands
    {
        public static string Stop(float x, float z) => "3DST " + F(x) + " " + F(z);

        public const string Walk = "3DWALK";
        public const string Run = "3DRUN";

        /// <summary>Play an emote/action by its code (as listed in the client's action table, e.g. "103").</summary>
        public static string DoAction(string action) => "DoAction " + action;

        /// <summary>Unique (active) skill from the skill table row, optionally aimed at an item view/index.</summary>
        public static string UseUniqueSkill(int row) => "UseUniqueSkill " + row.ToString(CultureInfo.InvariantCulture);

        public static string UseUniqueSkill(int stunt, int view, int index)
            => string.Format(CultureInfo.InvariantCulture, "UseUniqueSkill {0} {1} {2}", stunt, view, index);

        /// <summary>Skill tutor command: "Skill &lt;kind&gt; &lt;name&gt;".</summary>
        public static string Skill(int kind, string name) => "Skill " + kind.ToString(CultureInfo.InvariantCulture) + " " + name;

        /// <summary>Click an item slot: "Select &lt;view&gt; &lt;how&gt; &lt;index&gt;" (how 0 = left click, 2 = right click / use / equip).</summary>
        public static string Select(int view, int how, int index)
            => string.Format(CultureInfo.InvariantCulture, "Select {0} {1} {2}", view, how, index);

        /// <summary>Buy from a shop, shipyard or booth view: "Buy &lt;view&gt; &lt;index&gt; &lt;count&gt;".</summary>
        public static string Buy(int view, int index, int count)
            => string.Format(CultureInfo.InvariantCulture, "Buy {0} {1} {2}", view, index, count);

        /// <summary>Sell to a shop: "Sell &lt;shopView&gt; &lt;view&gt; &lt;index&gt; &lt;count&gt;".</summary>
        public static string Sell(int shopView, int view, int index, int count)
            => string.Format(CultureInfo.InvariantCulture, "Sell {0} {1} {2} {3}", shopView, view, index, count);

        /// <summary>Channel chat: "c&lt;channel&gt; &lt;text&gt;" (c1 team, c2 city, c4 public, c5 whisper "c5 name text", c6 guild...).</summary>
        public static string ChannelChat(ChatChannel channel, string text) => "c" + ((int)channel).ToString(CultureInfo.InvariantCulture) + " " + text;

        public static string Whisper(string name, string text) => "c5 " + name + " " + text;

        public const string AskLogout = "AskLogout";
        public const string CancelLogout = "CancelLogout";
        public const string GoHome = "GoHome";
        public const string Search = "Search";

        public static string GetPlayerInfo(string name) => "GetPlayerInfo " + name;

        /// <summary>OpenVCO: "Language &lt;code&gt;" switches the session's text tables while playing (docs/i18n.md); the login
        /// message already carries the language the client started with.</summary>
        public static string Language(string code) => "Language " + code;

        internal static string F(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
