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

    // Assign by creation ordinal, not login order. A population may warm up in parallel with
    // loopback players and visiting crowds. All three groups continue the same rotation.
    public static int PopulationSlots(EmulatorSettings settings)
        => settings.Population.Enabled ? Math.Max(0, settings.Population.Size) : 0;

    public static int DirectorStart(EmulatorSettings settings)
        => PopulationSlots(settings) + Math.Max(0, settings.PlayerBots.Count);

    public static int CrowdStart(EmulatorSettings settings)
        => DirectorStart(settings) + (settings.Bots.Enabled ? Math.Max(0, settings.Bots.Count) : 0);

    public static (CreationChoice Role, string Model)? BalancedLook(CharacterModelSettings settings,
        CreationData creation, int index, int variant)
    {
        if (settings.BalancedFemalePercent is not (>= 0 and <= 100) || index < 0) return null;
        int percent = settings.BalancedFemalePercent.Value;
        // Comparing adjacent rounded totals bounds the female count error to half a bot.
        long before = (index * (long)percent + 50) / 100;
        bool female = ((index + 1L) * percent + 50) / 100 > before;
        var roles = creation.Roles.Where(r => r.Sex == (female ? 1 : 0)).ToArray();
        if (roles.Length == 0) return null;
        var role = roles[variant % roles.Length];
        if (!female) return (role, "");
        var packs = settings.Bots.Where(ValidId).Distinct(StringComparer.Ordinal).ToArray();
        int slot = (int)(before % (packs.Length + 1));
        return (role, slot == 0 ? "" : packs[slot - 1]);
    }

    /// <summary>The pack of a new bot: for women, &lt;see cref="CharacterModelSettings.BotShare"/&gt; of them wear one of the
    /// allow-listed packs (packs are female models); "" = the native look.</summary>
    public static string ForBot(CharacterModelSettings settings, bool female, Random random)
    {
        List<string> ids = settings.Bots.Where(ValidId).Distinct(StringComparer.Ordinal).ToList();
        if (!female || ids.Count == 0 || random.NextDouble() >= settings.BotShare) return "";
        return ids[random.Next(ids.Count)];
    }
}
