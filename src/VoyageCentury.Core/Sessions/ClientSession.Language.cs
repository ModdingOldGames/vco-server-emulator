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

    public bool English => _language == Languages.English;

    /// <summary>The session's text tables (an empty English translator for English sessions).</summary>
    public Translator Text => _text ??= Localizer.For(Context.Settings, Context.Data.Strings).Of(_language);

    private Translator BotText => _botText ??= Localizer.For(Context.Settings, Context.Data.Strings).BotsOf(_language);

    /// <summary>An English text in the session's language (unchanged when no table knows it).</summary>
    public string Tr(string english) => English ? english : Text.Translate(english);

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
