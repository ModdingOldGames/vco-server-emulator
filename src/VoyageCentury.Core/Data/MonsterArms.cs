namespace VoyageCentury.Core.Data;

/// <summary>
/// The weapon a humanoid monster carries (NPC-01: "even the shooters were bare handed"). People models (ini/objects 32xxxxx with
/// [LeftWeapon] / [RightWeapon] INCLUDEADJ sections) draw the object id of their RightHand property on s_weapon and play the
/// clips of their ActionSet, as a player's worn weapon does (0 bare, 1 axe, 2 falchion, 4 sword, 5 pistol, 6 long gun). 0.70 keeps
/// monster gear on its server, so the weapon follows the monster's name and the level-4 to -6 weapons of the item table
/// [estimate]: Swordsman a sword, Saberer a falchion, Sharp Shooter / Gunner a pistol, Musketeer a musket, Axeman an axe.
/// The pistol is the 0.70 Short Gun 4000160 (0.45 m). Until 2026-12-26 it was 4000161, which is the Long-barrel Gun (1.21 m):
/// in the pistol stance it was held upright by the middle and fired above the head (Soldier96's boarding video).
/// The skeletons of the caves take the weapons BBO sends for them [BBO, 33 to 145 sightings each; the objects and the stances are
/// in 0.70, and the short blade is in the picture of the Voyage Log]: the axe is held in the left hand.
/// </summary>
public static class MonsterArms
{
    /// <summary>What a monster holds (object ids, 0 = that hand is empty) and the ActionSet it stands and strikes in.</summary>
    public readonly record struct Arms(int RightHand, int ActionSet, int LeftHand = 0)
    {
        /// <summary>The properties the client draws it from.</summary>
        public IEnumerable<(string Key, int Value)> Properties()
        {
            if (RightHand != 0) yield return ("RightHand", RightHand);
            if (LeftHand != 0) yield return ("LeftHand", LeftHand);
            yield return ("ActionSet", ActionSet);
        }
    }

    public const int Sword = 4000208, Falchion = 4000209, Pistol = 4000160, Musket = 4000191, Axe = 4001250;

    private static readonly Dictionary<string, Arms> ByName = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Pirate Swordsman"] = new(Sword, 4),
        ["Pirate Saberer"] = new(Falchion, 2),
        ["Pirate Sharp Shooter"] = new(Pistol, 5),
        ["Pirate King"] = new(Falchion, 2),
        ["Viking Swordsman"] = new(Sword, 4),
        ["Viking Gunner"] = new(Pistol, 5),
        ["Viking Axeman"] = new(Axe, 1),
        ["Viking Lord"] = new(Falchion, 2),
        ["Tomb Raider Swordsman"] = new(Sword, 4),
        ["Tomb Raider Axeman"] = new(Axe, 1),
        ["Tomb Raider Musketeer"] = new(Musket, 6),
        ["Tomb Raider Leader"] = new(Falchion, 2),
        ["Skeleton Swordsman"] = new(4000039, 10),
        ["Skeletal Swordsman"] = new(4000819, 11),
        ["Skeletal Axeman"] = new(0, 1, LeftHand: 4001270),
        ["Skeletal Knight"] = new(4000041, 9),
        // the opponents of the companies' stories, our own [design]
        ["Beirut Smuggler"] = new(Falchion, 2),
        ["Grave Robber"] = new(Axe, 1),
        ["Treasure Digger"] = new(Axe, 1),
        ["Bay Raider"] = new(Falchion, 2),
        ["Goree Warden"] = new(Falchion, 2),
        ["Powder Watchman"] = new(Sword, 4),
        ["Warder"] = new(Falchion, 2),
        ["Pay House Sentry"] = new(Sword, 4),
        ["Hired Man"] = new(Falchion, 2),
        ["Quint's Guard Captain"] = new(Sword, 4),
    };

    /// <summary>Every armed monster with its weapon (tests).</summary>
    public static IReadOnlyDictionary<string, Arms> All => ByName;

    /// <summary>The weapon object and ActionSet for a monster, or null when it fights bare-handed or has no hands.</summary>
    public static Arms? Of(string name) => ByName.TryGetValue(name, out Arms arms) ? arms : null;
}
