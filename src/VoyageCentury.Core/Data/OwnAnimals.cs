namespace VoyageCentury.Core.Data;

/// <summary>Our own creatures (docs/design/expedition-new-models.md, "Animals"; docs/models.md 10): the client draws them by their number,
/// so a new one needs its files and nothing here. PackLoad says what one that carries has on its back.</summary>
public static class OwnAnimals
{
    /// <summary>4998191 donkey, 4998192 mule, 4998193 horse, 4998194 camel, 4998195 ox, 4998196 bull, 4998197 buffalo; two are free.</summary>
    public const int First = 4998191, Last = 4998199;
    /// <summary>4998901 spotted hyena, 4998902 striped hyena, 4998903 monkey, 4998904 Barbary ape, 4998905 baboon; the rest is free.</summary>
    public const int FirstWild = 4998901, LastWild = 4998999;
    /// <summary>0 bare, 1 simple, 2 sturdy, 3 caravan, 4 the old drover's.</summary>
    public const int MostLoad = 4;

    public static bool Is(int model) => Tame(model) || model is >= FirstWild and <= LastWild;

    /// <summary>Those who can only be looked at: 4998903, the long-tailed macaque, has no blow, no wound and no death. He may stand somewhere as
    /// a person (OverlandPerson), never as an enemy: nothing makes a monster of him, so neither captain, bot nor pet can strike him.</summary>
    public static bool OnlySeen(int model) => model == 4998903;

    /// <summary>One of ours that has no blow: the beasts of burden, and the one who is only looked at.</summary>
    public static bool CannotFight(int model) => OnlySeen(model) || Tame(model) && model is not (4998196 or 4998197);

    private static bool Tame(int model) => model is >= First and <= Last;

    /// <summary>Metres from its middle to the captain's at which a creature with a long head halts: a bull's horns reach 1.4 m ahead of its
    /// middle and would stand in him at the usual 1.5 m. Only where it halts; whom it can strike is MeleeReach (2.5 m) for all.</summary>
    public const float BullHalt = 1.8f;
    public const float BuffaloHalt = 1.8f;

    /// <summary>The halt of a model's own, 0 = the usual one.</summary>
    public static float Halt(int model) => model switch { 4998196 => BullHalt, 4998197 => BuffaloHalt, _ => 0f };

    /// <summary>Metres between the middles of two enemies of an expedition who fight the same captain (World.OwnGround): people and
    /// small animals, and our animals of the size of a horse or an ox.</summary>
    public const float FoeSpace = 0.8f;
    public const float BigFoeSpace = 1f;
    /// <summary>The share of that room they make do with when there is no more.</summary>
    public const float TightSpace = 0.76f;

    public static float Space(int model) => Tame(model) ? BigFoeSpace : FoeSpace;

    /// <summary>What is wrong with this load on this model; "" = nothing.</summary>
    public static string Wrong(int model, int load)
        => load == 0 ? "" : load is < 0 or > MostLoad ? $"PackLoad {load}, it goes from 0 to {MostLoad}" : !Tame(model) ? $"PackLoad {load}, but model {model} is no animal of ours that carries" : "";
}
