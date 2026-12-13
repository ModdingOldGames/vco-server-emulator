using VoyageCentury.Core.Configuration;

namespace VoyageCentury.Core.Data;

/// <summary>
/// Character packs: alternative player models that the OpenVCO client loads from separate downloads (client
/// Models/&lt;pack&gt;/model.json, docs/models.md section 9). The server ships and knows no pack: a character carries a pack id
/// (CharacterRecord.CharModel, sent as the public string property CharModel), set with /charmodel; bots draw from the
/// emulator.json allow-list (&lt;see cref="CharacterModelSettings"/&gt;). A client without the pack shows the native look.
/// </summary>
public static class CharacterModels
{
    public const string Property = "CharModel";

    /// <summary>Pack ids are 1-32 lowercase letters, digits, '-' or '_'.</summary>
    public static bool ValidId(string? id)
        => id is { Length: >= 1 and <= 32 } && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_');

    /// <summary>The pack of a new bot: for women, &lt;see cref="CharacterModelSettings.BotShare"/&gt; of them wear one of the
    /// allow-listed packs (packs are female models); "" = the native look.</summary>
    public static string ForBot(CharacterModelSettings settings, bool female, Random random)
    {
        List<string> ids = settings.Bots.Where(ValidId).Distinct(StringComparer.Ordinal).ToList();
        if (!female || ids.Count == 0 || random.NextDouble() >= settings.BotShare) return "";
        return ids[random.Next(ids.Count)];
    }
}
