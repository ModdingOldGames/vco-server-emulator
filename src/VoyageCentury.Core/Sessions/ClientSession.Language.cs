using OpenVCO.Formats.I18n;
using VoyageCentury.Core.Localization;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The session's language (docs/i18n.md): set at login from the OpenVCO client's login tag ("OVL:de"), changed while
/// playing with "Language &lt;code&gt;". The original clients send no tag and stay English, byte for byte.
/// </summary>
public sealed partial class ClientSession
{
    private string _language = Languages.English;
    private Translator? _text;
    private Translator? _botText;

    /// <summary>"en", "de", "fr", "es", "tr" or "zh".</summary>
    public string Language
    {
        get => _language;
        set
        {
            string code = Languages.Normalize(value);
            if (code == _language && _text != null) return;
            _language = code;
            _text = null;
            _botText = null;
        }
    }

    /// <summary>The client draws the project's own models (it says so at login); the others get their 0.70 fallbacks
    /// (<see cref="Protocol.ItemModelFallbacks"/>).</summary>
    public bool DrawsItemModels { get; set; }

    /// <summary>The client said at login that it can open the project's own rooms (ClientPackets.OpensRooms).</summary>
    public bool OpensRooms { get; set; }

    /// <summary>He sees the camps of our own on 0.70 maps, so they stand in his way too. For an older one the map is as it was.</summary>
    public bool ShowsCamps { get => _showsCamps || IsBot; set => _showsCamps = value; }
    private bool _showsCamps;

    public bool English => _language == Languages.English;

    /// <summary>The session's text tables (an empty English translator for English sessions).</summary>
    public Translator Text => _text ??= Localizer.For(Context.Settings, Context.Data.Strings).Of(_language);

    private Translator BotText => _botText ??= Localizer.For(Context.Settings, Context.Data.Strings).BotsOf(_language);

    /// <summary>An English text in the session's language (unchanged when no table knows it).</summary>
    public string Tr(string english) => English ? english : Text.Translate(english);

    /// <summary>An article's name as this player reads it, for his searches (found under the English name too).</summary>
    public string ArticleShown(string key)
    {
        if (English) return Context.Data.NameOf(key);
        return Text.Key(Localizer.Strings, key) ?? Text.Exact(Context.Data.NameOf(key)) ?? Context.Data.NameOf(key);
    }

    /// <summary>Does the article's name, in English or in the player's language, hold what he typed?</summary>
    public bool ArticleMatches(string key, string wanted)
        => OpenVCO.Formats.I18n.SearchText.Contains(Context.Data.NameOf(key), wanted) || !English && OpenVCO.Formats.I18n.SearchText.Contains(ArticleShown(key), wanted);

    /// <summary>Is this the article's whole name, in English or in the player's language?</summary>
    public bool ArticleIs(string key, string wanted)
        => Same(Context.Data.NameOf(key), wanted) || !English && Same(ArticleShown(key), wanted);

    private static bool Same(string name, string wanted)
        => OpenVCO.Formats.I18n.SearchText.Contains(name, wanted) && OpenVCO.Formats.I18n.SearchText.Contains(wanted, name);

    /// <summary>The name of a client string key (namelist IDName..., SKILL_...) in the session's language.</summary>
    public string NameOfKey(string key)
        => !English && Text.Key(Localizer.Strings, key) is { } name ? name : Context.Data.NameOf(key);

    /// <summary>The 0.70 client text of a key (NpcTxt..., task:N) in the session's language, or null.</summary>
    public string? ClientTextOf(string key) => English ? null : Text.Key(Localizer.ClientTextTable, key);

    private byte[] Localize(byte[] body)
    {
        if (!English) return LocalizedPackets.Rewrite(body, Text, BotText);
        if (MissingText.Enabled)
        {
            Localizer tables = Localizer.For(Context.Settings, Context.Data.Strings);
            MissingText.Check(body, tables.Of(MissingText.Language), tables.BotsOf(MissingText.Language));
        }
        return body;
    }
}
