namespace VoyageCentury.Core.Data;

/// <summary>
/// The weapon a humanoid monster carries (NPC-01: "even the shooters were bare handed"). People models (ini/objects 32xxxxx with
/// [LeftWeapon] / [RightWeapon] INCLUDEADJ sections) draw the object id of their RightHand property on s_weapon and play the
/// clips of their ActionSet, as a player's worn weapon does (0 bare, 1 axe, 2 falchion, 4 sword, 5 pistol). 0.70 keeps
/// monster gear on its server, so the weapon follows the monster's name and the level-4 to -6 weapons of the item table
/// [estimate]: Swordsman a sword, Saberer a falchion, Sharp Shooter / Gunner a pistol, Axeman an axe.
/// </summary>
public static class MonsterArms
{
    public const int Sword = 4000208, Falchion = 4000209, Pistol = 4000161, Axe = 4001250;

    private static readonly Dictionary<string, (int RightHand, int ActionSet)> ByName = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Pirate Swordsman"] = (Sword, 4),
        ["Pirate Saberer"] = (Falchion, 2),
        ["Pirate Sharp Shooter"] = (Pistol, 5),
        ["Pirate King"] = (Falchion, 2),
        ["Viking Swordsman"] = (Sword, 4),
        ["Viking Gunner"] = (Pistol, 5),
        ["Viking Axeman"] = (Axe, 1),
        ["Viking Lord"] = (Falchion, 2),
        ["Tomb Raider Swordsman"] = (Sword, 4),
        ["Tomb Raider Axeman"] = (Axe, 1),
        ["Tomb Raider Musketeer"] = (Pistol, 5),
        ["Tomb Raider Leader"] = (Falchion, 2),
    };

    /// <summary>The weapon object and ActionSet for a monster, or null when it fights bare-handed or has no hands.</summary>
    public static (int RightHand, int ActionSet)? Of(string name) => ByName.TryGetValue(name, out var arms) ? arms : null;
}
