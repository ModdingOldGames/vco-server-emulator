using OpenVCO.Bots.Personas;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Population;

/// <summary>
/// Which profession a new population bot takes and which weapon it fights with (docs/bots.md "Weapons and professions"):
/// every persona has a main profession and some others, and nine bots in ten carry a weapon their profession is good at
/// (0.70: rules.json Vocation.FavouredSkills). What the profession then trains, spends its points on and sails is in
/// <see cref="BotPlan"/>. About one bot in five goes its own way in one respect, fixed by its seed: another weapon, another
/// class of ship, another profession's work. The shares are Reborn's own choice (owner decisions 2026-12-24 and 2026-12-26).
/// <para>A fitting weapon pays half as much profession experience again per kill. The bots are not to level faster for it:
/// their records keep the profession and weapon they would have had before (<see cref="CharacterRecord.PaceRoute"/>,
/// <see cref="CharacterRecord.PaceWeapon"/>), and their experience is paid by those.</para>
/// </summary>
public static class BotProfession
{
    public const int Officer = 1, Guardian = 2, Pirate = 3, Hunter = 4, Businessman = 5;
    /// <summary>Percent of the bots whose weapon is one their profession is good at.</summary>
    public const int FittingPercent = 90;

    public static readonly string[] Weapons = ["SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT"];

    /// <summary>Percent of a persona's bots by profession, the main one first. Treasure Hunters and Armed Businessmen, whose
    /// weapon is the gun, are about 26 % of all, so that about a third of the new bots shoot (owner decision 2026-12-24).</summary>
    public static (int Profession, int Percent)[] Mix(string persona) => persona switch
    {
        "grinder" => [(Guardian, 60), (Officer, 40)],
        "socialite" => [(Guardian, 55), (Officer, 35), (Businessman, 10)],
        "pirate" => [(Pirate, 100)],
        "adventurer" => [(Hunter, 45), (Pirate, 35), (Guardian, 20)],
        "trader" => [(Businessman, 70), (Officer, 20), (Hunter, 10)],
        _ => [(Guardian, 40), (Pirate, 35), (Businessman, 25)],
    };

    private static readonly string[] Blades = ["SKILL_SWORD", "SKILL_FALCHION"];

    /// <summary>
    /// Percent of a profession's bots that mean to hold a pistol beside their sword or falchion (owner 2026-12-26: a fitting
    /// share, pirates and hunters most). They hold two only once both skills are high enough.
    /// </summary>
    public static int PairPercent(int profession) => profession is >= Officer and <= Businessman ? PairPercents[profession - 1] : 0;

    /// <summary>By profession number, from the Officer to the Armed Businessman.</summary>
    public static readonly int[] PairPercents = [10, 8, 30, 25, 8];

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
        bool fits = fitting.Length > 0 && random.Next(100) < FittingPercent;
        // a blade fighter whose weapon does not fit mostly has a gun
        string[] others = Weapons.Except(fitting).ToArray();
        string[] pool = fits ? fitting : others.Contains("SKILL_SHOT") && random.Next(100) < 70 ? ["SKILL_SHOT"] : others;
        bot.Weapon = pool[random.Next(pool.Length)];
        bot.Planned = true;
        bot.Pair = Roll(bot, 0x2B1ADE, 100) < PairPercent(bot.Profession);
        if (!bot.Pair || Blades.Contains(bot.Weapon)) return;
        string[] blades = Blades.Where(good.Contains).ToArray();
        if (blades.Length == 0) blades = Blades;
        bot.Weapon = blades[Roll(bot, 0x2B1ADF, blades.Length)];
    }

    /// <summary>
    /// A bot from before its weapon was drawn: it keeps its profession, and a weapon it has practised. Only below
    /// <see cref="ChangeWeaponBelow"/> it takes up one its profession is good at (next lesson, next purchase); its profession
    /// experience goes on being paid by what it had.
    /// </summary>
    public static void Adopt(PopulationBot bot, CharacterRecord record, string held, int level, VocationRules rules)
    {
        if (bot.Weapon.Length > 0) return;
        if (record.PaceRoute == 0) (record.PaceRoute, record.PaceWeapon) = (record.WorkRoute > 0 ? record.WorkRoute : Former(bot.Persona), held);
        if (bot.Profession == 0) bot.Profession = record.WorkRoute > 0 ? record.WorkRoute : Former(bot.Persona);
        string[] fitting = Weapons.Where((rules.FavouredSkills.GetValueOrDefault(bot.Profession) ?? []).Contains).ToArray();
        bot.Weapon = !Weapons.Contains(held) || level < ChangeWeaponBelow && fitting.Length > 0 && !fitting.Contains(held)
            ? fitting.Length > 0 ? fitting[Roll(bot, 0x3A11, fitting.Length)] : "SKILL_SWORD" : held;
        bot.Pair = Blades.Contains(bot.Weapon) && Roll(bot, 0x2B1ADE, 100) < PairPercent(bot.Profession);
    }

    /// <summary>Above this weapon level a bot from before stays with its weapon.</summary>
    public const int ChangeWeaponBelow = 30;

    /// <summary>Total skill level at which a bot takes its profession; a few take their time, a few never do.</summary>
    public const int RouteLevel = 30, LateRouteLevel = 60;

    public static int RouteFrom(PopulationBot bot)
        => !bot.Planned ? RouteLevel : Roll(bot, 0x1A7E, 100) switch { < 2 => int.MaxValue, < 7 => LateRouteLevel, _ => RouteLevel };

    /// <summary>
    /// The class of ship a captain rebuilds towards. By profession the class of its 0.70 flagship (Officer a battle ship,
    /// Businessman a merchant ship, Guardian and Treasure Hunter an adventure ship); pirates, whose Ghost Ship is an adventure
    /// ship and whose trade is sinking others, six in ten a battle ship. A trader of any profession keeps his merchant ship.
    /// One in twenty sails another class, one in five of those whose weapon does not fit either.
    /// </summary>
    public static int ShipClass(PopulationBot bot, VocationRules rules)
    {
        int profession = bot.Profession > 0 ? bot.Profession : Former(bot.Persona);
        if (bot.Persona == "trader") return ShipClasses.Merchant;
        int kind = profession switch
        {
            Officer => ShipClasses.Battle,
            Businessman => ShipClasses.Merchant,
            Pirate => Roll(bot, 0x6057, 100) < 60 ? ShipClasses.Battle : ShipClasses.Adventure,
            _ => ShipClasses.Adventure,
        };
        bool odd = bot.Planned && Roll(bot, 0x0DD5, 100) < (FitsWeapon(bot, rules) ? 5 : 20);
        return odd ? (kind + 1 + Roll(bot, 0x0DD6, 2)) % 3 : kind;
    }

    public static bool FitsWeapon(PopulationBot bot, VocationRules rules)
        => rules.FavouredSkills.TryGetValue(bot.Profession, out List<string>? good) && (good.Contains(bot.Weapon) || bot.Pair && good.Contains("SKILL_SHOT"));

    /// <summary>A number below <paramref name="below"/> that stays the same for this bot for good.</summary>
    private static int Roll(PopulationBot bot, int salt, int below) => new Random(bot.Seed ^ salt).Next(below);

    /// <summary>Writes into a new character's record what its profession experience is paid by.</summary>
    public static void KeepPace(PopulationBot bot, CharacterRecord record)
    {
        record.PaceRoute = Former(bot.Persona);
        // traders, gatherers and crafters had no weapon in their plan and stayed with the starter sword
        record.PaceWeapon = bot.Persona is "trader" or "gatherer" or "crafter" ? "SKILL_SWORD" : FormerWeapon(bot);
    }
}
