namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The wording of the bounty boards (docs/design/bounty-boards.md "Generation"). Each entry is a whole template with {0} holes, so
/// tools/i18n/extract.py puts it in the translation tables as it is; proper names (data/game/bounties.json) fill the holes and
/// stay as they are in every language.
/// </summary>
public static class BountyTexts
{
    /// <summary>Difficulty words, also the seal's.</summary>
    public static readonly string[] Difficulties = ["Easy", "Medium", "Hard"];

    /// <summary>Epithets of people: outlaws ashore and pirate captains.</summary>
    public static readonly string[] Outlaws =
    [
        "{0} the Red", "{0} the Cruel", "{0} One-Eye", "{0} the Limping", "{0} Halfhand", "{0} the Silent", "{0} the Butcher",
        "{0} Blackteeth", "{0} the Faithless", "{0} the Gallows Bird", "{0} the Laughing", "{0} Scarface", "{0} the Pale", "{0} Ropeburn",
    ];

    /// <summary>Epithets of women: the translations inflect the others for men.</summary>
    public static readonly string[] Women = ["{0} the Sea Witch", "{0} the Viper", "{0} the Vixen", "{0} the Widow"];

    private static readonly string[] Enchantresses = ["{0} the Temptress", "{0} the Enchantress", "{0} the Viper"];

    /// <summary>Epithets of beasts, by what the beast is.</summary>
    private static readonly string[] Predators =
    [
        "{0} the Man-Eater", "{0} the Grey", "{0} Broken Fang", "{0} the Old", "{0} the Lame", "{0} the Night Prowler",
        "{0} the Herd Killer", "{0} the Hungry", "{0} Torn Ear", "{0} the Scarred",
    ];
    private static readonly string[] SmallGame = ["{0} the Hungry", "{0} Torn Ear", "{0} the Unseen", "{0} the Sly", "{0} the Thief", "{0} the Lame"];
    private static readonly string[] Birds = ["{0} the Hungry", "{0} the Unseen", "{0} the Sly", "{0} the Thief", "{0} the Lame"];
    private static readonly string[] Foxes = ["{0} the Sly", "{0} the Thief", "{0} Torn Ear", "{0} the Night Prowler", "{0} the Unseen", "{0} the Hungry"];
    private static readonly string[] Horned = ["{0} the Stubborn", "{0} the Old", "{0} the Scarred", "{0} Torn Ear", "{0} the Grey"];
    private static readonly string[] Brutes = ["{0} the Stubborn", "{0} Ironhide", "{0} the Old", "{0} the Scarred", "{0} the Hungry"];
    private static readonly string[] Venomous = ["{0} the Venomous", "{0} the Unseen", "{0} the Old", "{0} the Hungry"];
    private static readonly string[] Scaled = ["{0} the Man-Eater", "{0} Ironhide", "{0} the Old", "{0} the Hungry", "{0} the Scarred", "{0} the Unseen"];
    private static readonly string[] NightFliers = ["{0} the Night Prowler", "{0} the Hungry", "{0} the Unseen", "{0} the Old"];

    /// <summary>Epithets of the dead and of enchanted things.</summary>
    public static readonly string[] Restless =
    [
        "{0} the Restless", "{0} the Unburied", "{0} the Hollow", "{0} the Grave-Cold", "{0} the Cursed", "{0} the Whispering", "{0} the Forsaken", "{0} the Oathbound", "{0} the Sleepless",
    ];

    private static readonly string[] Enchanted = ["{0} the Hollow", "{0} the Cursed", "{0} the Whispering", "{0} the Sleepless", "{0} the Restless"];

    /// <summary>Reasons for a price on an outlaw's head; {0} = the name, {1} = the place.</summary>
    private static readonly string[] OutlawReasons =
    [
        "{0} robbed the tax wagon near {1} and left the driver in a ditch. The magistrate wants the matter settled.",
        "{0} holds the road by {1} and takes a toll from every pedlar. The merchants have put their purses together.",
        "{0} broke out of the town gaol and was last seen near {1}. Two warders did not live to tell it.",
        "{0} burned a farmstead near {1} over a debt of three silver. The widow pays what she has left.",
        "{0} sells stolen church silver around {1}. The bishop asks no questions about how it ends.",
        "{0} was once a soldier of this town. Now {1} is not safe after dark, and his old captain has signed the warrant.",
    ];

    private static readonly string[] PredatorReasons =
    [
        "{0} has taken nine sheep and a shepherd boy near {1}. The village will not wait for a tenth.",
        "{0} haunts the paths by {1}. The charcoal burners refuse to go back to work.",
        "{0} mauled the governor's hunting party near {1}. His lordship wants the hide, or word that it is done.",
        "{0} has learned to follow the caravans past {1}. The drovers offer a reward.",
        "Three hunters went after {0} near {1}. One came back, and he will not speak of it.",
    ];

    private static readonly string[] SmallReasons =
    [
        "{0} strips the kitchen gardens near {1} every night. The village is tired of eating what is left.",
        "{0} leads the rest into the seed corn near {1}. Without it there is no harvest.",
        "{0} goes for the ankles of every traveller near {1}. The surgeon has bandaged eleven of them this month.",
        "No snare near {1} has ever held {0}. The gamekeeper has wagered his wages and wants the matter ended.",
    ];

    private static readonly string[] FoxReasons =
    [
        "{0} has emptied four hen houses near {1}. The farmers' wives have put together a reward.",
        "{0} steals the lambs near {1} and leaves the dogs bleeding.",
        "{0} bit a pedlar near {1}, and the surgeon fears rabies. There must not be a second bite.",
        "{0} digs in the graveyard by {1}. The priest begs for a steady hand.",
    ];

    private static readonly string[] HornedReasons =
    [
        "{0} has trampled the barley near {1} twice. The farmers will not sow a third time.",
        "{0} knocks down every fence near {1} and leads the herds astray.",
        "{0} charged a pilgrim near {1} and broke his leg. The road must be made safe.",
    ];

    private static readonly string[] BruteReasons =
    [
        "{0} tore up the vineyard near {1} and maimed the man who tried to stop it.",
        "{0} overturned a loaded cart near {1}. The driver lies in the hospital.",
        "{0} haunts the paths by {1}. The charcoal burners refuse to go back to work.",
    ];

    private static readonly string[] SwarmReasons =
    [
        "{0} has driven the beekeepers from {1}. There will be no honey and no candles this year.",
        "The stings of {0} killed a mule near {1}. The carters will not pass there.",
        "{0} nests beside the well near {1}. Nobody can fetch water.",
    ];

    private static readonly string[] FrogReasons =
    [
        "Since {0} came to the pond near {1}, the cattle that drink there fall sick.",
        "Children near {1} touched {0}, and their hands are still swollen. Their mothers want it gone.",
        "The apothecary swears that {0} near {1} is as deadly as a cup of arsenic. He pays to see it dead.",
    ];

    private static readonly string[] CrawlerReasons =
    [
        "The venom of {0} killed two woodcutters near {1} in one week.",
        "{0} lurks under the stones near {1}. The quarrymen have laid down their tools.",
        "Three hunters went after {0} near {1}. One came back, and he will not speak of it.",
    ];

    private static readonly string[] BatReasons =
    [
        "{0} drinks the blood of the goats near {1}. By morning they are too weak to stand.",
        "The saltpetre diggers near {1} will not enter the cave while {0} hangs there.",
        "{0} haunts the paths by {1}. The charcoal burners refuse to go back to work.",
    ];

    private static readonly string[] LizardReasons =
    [
        "{0} dragged a donkey into its hole near {1}, load and all.",
        "{0} lies on the only path near {1} and will not be driven off.",
        "Three hunters went after {0} near {1}. One came back, and he will not speak of it.",
    ];

    private static readonly string[] SerpentReasons =
    [
        "The fishermen near {1} found half a boat, and the teeth of {0} in the planks.",
        "{0} crushed the landing stage near {1}. The pilots refuse to put in there.",
        "Three hunters went after {0} near {1}. One came back, and he will not speak of it.",
    ];

    private static readonly string[] SavageReasons =
    [
        "{0} raids the outlying farms near {1} and leaves nothing that can be carried off.",
        "{0} has sworn that no stranger leaves {1} alive. The governor means to prove him wrong.",
        "Two mapmakers went to {1}. {0} sent back their boots.",
    ];

    private static readonly string[] EnchantedReasons =
    [
        "{0} moves near {1} when nobody is looking. The people have bolted their shutters.",
        "A travelling scholar gave {0} life near {1} and left without paying his bill. The town wants it broken.",
        "{0} guards something near {1} that nobody dares to fetch. The scholars pay for safe passage.",
    ];

    private static readonly string[] SpiritReasons =
    [
        "{0} sings near {1}, and the young men who follow the song do not come home.",
        "{0} wore a bride's face near {1} and emptied three houses of their silver.",
        "{0} was seen at {1} by a monk who had not been drinking. The abbey pays for quiet nights.",
    ];

    private static readonly string[] RestlessReasons =
    [
        "{0} walks near {1} when the lamps go out. The watch will not patrol there any more.",
        "Grave robbers woke {0} near {1} and ran. Somebody has to finish what they began.",
        "{0} was seen at {1} by a monk who had not been drinking. The abbey pays for quiet nights.",
        "Lights burn near {1}, and {0} stands among them. The townsfolk want them put out.",
        "{0} guards something near {1} that nobody dares to fetch. The scholars pay for safe passage.",
    ];

    /// <summary>
    /// What a kind of creature is to a bounty: whose names and epithets it bears, why somebody pays for it, and how readily it is
    /// chosen (a fox makes a better poster than a hare). data/game/bounties.json "Kinds" says which kind is what; a kind that is not
    /// listed there (tamable animals, event monsters, bosses and other special ones) is never a target.
    /// </summary>
    public sealed record Nature(string Names, string[] Epithets, string[] Reasons, int Weight, bool Small = false)
    {
        /// <summary>People: an outlaw may be of any strength, whatever his kind is elsewhere.</summary>
        public bool Outlaw => Epithets == Outlaws;
    }

    public const string BeastNames = "beasts", MenNames = "men", WomenNames = "women";

    public static readonly Dictionary<string, Nature> Natures = new()
    {
        ["small"] = new(BeastNames, SmallGame, SmallReasons, 1, Small: true),
        ["bird"] = new(BeastNames, Birds, SmallReasons, 1, Small: true),
        ["frog"] = new(BeastNames, Venomous, FrogReasons, 2, Small: true),
        ["horned"] = new(BeastNames, Horned, HornedReasons, 2, Small: true),
        ["fox"] = new(BeastNames, Foxes, FoxReasons, 4, Small: true),
        ["swarm"] = new(BeastNames, Venomous, SwarmReasons, 3, Small: true),
        ["bat"] = new(BeastNames, NightFliers, BatReasons, 4, Small: true),
        ["crawler"] = new(BeastNames, Venomous, CrawlerReasons, 4),
        ["brute"] = new(BeastNames, Brutes, BruteReasons, 4),
        ["predator"] = new(BeastNames, Predators, PredatorReasons, 5),
        ["lizard"] = new(BeastNames, Scaled, LizardReasons, 4),
        ["serpent"] = new(BeastNames, Scaled, SerpentReasons, 5),
        ["human"] = new(MenNames, Outlaws, OutlawReasons, 6),
        ["savage"] = new(MenNames, Outlaws, SavageReasons, 6),
        ["undead"] = new(MenNames, Restless, RestlessReasons, 5),
        ["enchanted"] = new(MenNames, Enchanted, EnchantedReasons, 4),
        ["spirit"] = new(WomenNames, Enchantresses, SpiritReasons, 5),
    };

    /// <summary>Reasons for a price on a pirate; {0} = the captain, {1} = the port.</summary>
    public static readonly string[] PirateReasons =
    [
        "{0} took a grain ship within sight of {1} and put the crew over the side. The harbour master wants that flag struck.",
        "{0} lies in wait off {1} for ships too slow to run. The insurers have lost their patience.",
        "{0} sold forty sailors of {1} to the galleys. Their families have pooled their savings.",
        "{0} swore an oath to this town's fleet and broke it off {1}. The admiral wishes to be reminded of the matter no more.",
        "{0} carries a letter of marque that nobody signed, and hunts off {1}. Sink the ship and the paper with it.",
        "The fishermen of {1} cannot cast their nets while {0} is about. They ask for a captain with powder to spare.",
    ];

    public const string Sturdy = "Sturdy: hard to bring down, slow to strike", Savage = "Savage: strikes hard, falls sooner",
        Nimble = "Nimble: hard to hit", Armoured = "Armoured: blows glance off",
        StoutHull = "Stout hull: takes more shot", HeavyGuns = "Heavy guns: a broadside to respect", GunCrew = "Drilled gun crew: they seldom miss",
        LargeCrew = "Large crew: beware of boarders";

    /// <summary>What an order is for, by craft; {0} = how many, {1} = the article.</summary>
    public static readonly Dictionary<string, string[]> Orders = new()
    {
        ["SKILL_SEWING"] =
        [
            "The wardrobe of a travelling company was lost at sea. They open on Friday and need {0} x {1}.",
            "A garrison marches before the cold sets in. The quartermaster asks for {0} x {1}.",
            "A merchant's daughter weds within the week. The house orders {0} x {1}.",
        ],
        ["SKILL_FOUNDRY"] =
        [
            "The town watch lost its arms in a warehouse fire. The captain orders {0} x {1}.",
            "A captain signs on new hands and wants them armed. He asks for {0} x {1}.",
            "The smith has broken his wrist and his orders are waiting: {0} x {1}.",
        ],
        ["SKILL_ALCHEMY"] =
        [
            "Fever has come ashore with the last convoy. The hospital needs {0} x {1}.",
            "The ship's surgeon of a departing merchantman asks for {0} x {1}.",
            "The apothecary's shelves are bare before the feast days. He will take {0} x {1}.",
        ],
        ["SKILL_SHIPBUILDING"] =
        [
            "Two hulls lie on the slip and the yard has run short. The master shipwright needs {0} x {1}.",
            "A storm sent half the fishing fleet in for repairs. The yard asks for {0} x {1}.",
            "The harbour office is fitting out a pilot boat and orders {0} x {1}.",
        ],
        ["SKILL_MINING"] =
        [
            "The bell founder has the mould ready but no metal. He needs {0} x {1}.",
            "The town mends its gates this month and orders {0} x {1}.",
            "A gunsmith pays for clean metal, no questions asked about the mine: {0} x {1}.",
        ],
        ["SKILL_LUMBER"] =
        [
            "The jetty has rotted through and carts go the long way round. The town orders {0} x {1}.",
            "A new roof goes up over the market hall. The carpenters ask for {0} x {1}.",
            "The cooper cannot keep up with the wine harvest and needs {0} x {1}.",
        ],
    };
}
