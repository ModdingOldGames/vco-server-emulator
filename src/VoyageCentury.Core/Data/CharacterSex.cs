using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Data;

/// <summary>
/// The sex of a player character, read from its look (docs/models.md section 8 "Who is female"): an even Face id is a female head
/// (3101002, 3102002, ...), an odd one a male head; without a Face, an even BodyType is a female garment (items carry
/// WearModel odd / WearModelF even). The role is the rig of that sex: 3001001 (ini/objects/3001001.ini, man / mainman) for
/// men, 3001002 (woman / mainwoman) for women; the 3101 / 3102 heads and 3401 / 3402 bodies are the two skin groups, each
/// with both sexes (scenes/Login.ini Role0-3: 3001001 + 3401001, 3001002 + 3401002, 3001001 + 3402001, 3001002 + 3402002).
/// </summary>
public static class CharacterSex
{
    public const int MaleRole = 3001001, FemaleRole = 3001002;

    /// <summary>True for a female look: an even Face, or without a Face an even BodyType.</summary>
    public static bool IsFemale(int face, int body) => face != 0 ? face % 2 == 0 : body != 0 && body % 2 == 0;

    public static bool IsFemale(CharacterRecord character) => IsFemale(character.Face, character.Body);

    /// <summary>The player rig (main model) for a sex.</summary>
    public static int RoleFor(bool female) => female ? FemaleRole : MaleRole;

    /// <summary>
    /// Makes a saved character's rig and base body agree with its head: the role becomes the rig of the head's sex, and a base
    /// body of the other sex is replaced by the creation body of the head's sex in the same skin group (3401xxx / 3402xxx),
    /// else the first one of that sex. Hair, colours, items and progress are kept. True when something changed.
    /// </summary>
    public static bool Repair(CharacterRecord character, CreationData creation)
    {
        bool female = IsFemale(character);
        bool changed = false;
        int role = RoleFor(female);
        if (character.Role != role)
        {
            character.Role = role;
            changed = true;
        }
        if (character.Face != 0 && character.Body != 0 && BodySex(character.Body, creation) != female)
        {
            int sex = female ? 1 : 0;
            CreationChoice? body = creation.Bodies.FirstOrDefault(b => b.Sex == sex && !b.Bare && b.Id / 1000 == character.Body / 1000)
                ?? creation.Bodies.FirstOrDefault(b => b.Sex == sex && !b.Bare)
                ?? creation.Bodies.FirstOrDefault(b => b.Sex == sex);
            if (body != null)
            {
                character.Body = body.Id;
                changed = true;
            }
        }
        return changed;
    }

    private static bool BodySex(int body, CreationData creation)
        => creation.Bodies.FirstOrDefault(b => b.Id == body) is { } known ? known.Sex == 1 : body % 2 == 0;
}
