using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Population;

/// <summary>
/// Which profession a new population bot takes and which weapon it fights with (docs/bots.md "Weapons and professions"):
/// every persona has a main profession and some others, and four bots in five carry a weapon their profession is good at
/// (0.70: rules.json Vocation.FavouredSkills). The shares are Reborn's own choice (owner decision 2026-12-24).
/// <para>A fitting weapon pays half as much profession experience again per kill. The bots are not to level faster for it:
/// their records keep the profession and weapon they would have had before (<see cref="CharacterRecord.PaceRoute"/>,
/// <see cref="CharacterRecord.PaceWeapon"/>), and their experience is paid by those.</para>
/// </summary>
public static class BotProfession
{
    public const int Officer = 1, Guardian = 2, Pirate = 3, Hunter = 4, Businessman = 5;
    /// <summary>Percent of the bots whose weapon is one their profession is good at.</summary>
    public const int FittingPercent = 80;

    public static readonly string[] Weapons = ["SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT"];

    /// <summary>Percent of a persona's bots by profession, the main one first. Treasure Hunters and Armed Businessmen, whose
    /// weapon is the gun, are about 26 % of all, so that about a third of the new bots shoot (owner decision 2026-12-24).</summary>
    public static (int Profession, int Percent)[] Mix(string persona) => persona switch
    {
        "grinder" => [(Guardian, 65), (Officer, 35)],
        "socialite" => [(Guardian, 55), (Officer, 30), (Businessman, 15)],
        "pirate" => [(Pirate, 100)],
        "adventurer" => [(Hunter, 45), (Pirate, 35), (Guardian, 20)],
        "trader" => [(Businessman, 45), (Officer, 30), (Guardian, 20), (Hunter, 5)],
        _ => [(Businessman, 35), (Guardian, 35), (Pirate, 30)],
    };

    /// <summary>The profession a persona took before professions were drawn; also the one its experience is paid by.</summary>
    public static int Former(string persona) => persona switch
    {
        "grinder" => Officer, "socialite" => Guardian, "pirate" => Pirate, "adventurer" => Hunter, _ => Businessman,
    };

    /// <summary>The weapon of a bot before weapons followed the profession: pirates shot, everyone else by the seed.</summary>
    public static string FormerWeapon(PopulationBot bot) => bot.Persona == "pirate" ? "SKILL_SHOT" : Weapons[(int)((uint)bot.Seed >> 3) % Weapons.Length];

    /// <summary>Draws the profession and the weapon of a new bot from its seed.</summary>
    public static void Draw(PopulationBot bot, VocationRules rules)
    {
        var random = new Random(bot.Seed ^ 0x57EA90);
        int roll = random.Next(100);
        foreach ((int profession, int percent) in Mix(bot.Persona))
        {
            bot.Profession = profession;
            if ((roll -= percent) < 0) break;
        }
        List<string> good = rules.FavouredSkills.GetValueOrDefault(bot.Profession) ?? [];
        string[] fitting = Weapons.Where(good.Contains).ToArray();
        // a pirate whose weapon does not fit has a gun, as all of them used to
        string[] others = bot.Profession == Pirate ? ["SKILL_SHOT"] : Weapons.Except(fitting).ToArray();
        string[] pool = fitting.Length > 0 && random.Next(100) < FittingPercent ? fitting : others;
        bot.Weapon = pool[random.Next(pool.Length)];
    }

    /// <summary>Writes into a new character's record what its profession experience is paid by.</summary>
    public static void KeepPace(PopulationBot bot, CharacterRecord record)
    {
        record.PaceRoute = Former(bot.Persona);
        // traders, gatherers and crafters had no weapon in their plan and stayed with the starter sword
        record.PaceWeapon = bot.Persona is "trader" or "gatherer" or "crafter" ? "SKILL_SWORD" : FormerWeapon(bot);
    }
}
