using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenVCO.Bots.Knowledge
{
    /// <summary>One plant of the 0.70 Planting skill: the seed sown, the crop it yields, its level and the model of the ripe plant.</summary>
    public sealed class CropKind
    {
        public CropKind(string seed, string crop, int level, int model, string source)
        {
            Seed = seed;
            Crop = crop;
            Level = level;
            Model = model;
            Source = source;
        }

        /// <summary>The seed article (namelist IDName000044xx, "Linen seed" ...).</summary>
        public string Seed { get; }
        /// <summary>The crop it grows (namelist IDName000002xx, "Linen" ...): seed and crop keys run in step (seed - 4167; Linen 4413 / 245).</summary>
        public string Crop { get; }
        /// <summary>Seed and crop level: sowing it needs the Planting stunt Botany Study at this level and a hoe whose tier
        /// reaches it (Inferior hoe 1-3).</summary>
        public int Level { get; }
        /// <summary>object\NNNNNNN of the ripe plant.</summary>
        public int Model { get; }
        public string Source { get; }
    }

    /// <summary>
    /// The Planting loop of 0.70 (skill SKILL_PLANTING, "Planting" in skill_info.ini; collecting skill with the hoe):
    /// <list type="bullet">
    /// <item>wild plants in a suburb's agricultural district give seeds when picked with a hoe ("Equip your Inferior Hoe and
    /// collect some seeds in the suburb", task.ini 8240301; "Wild plants appear randomly outside cities ... left-click to get
    /// seeds and crops", 17173 guide 14 [high]);</item>
    /// <item>a right-click on a seed in the item bag, inside the agricultural district ("the region where you find
    /// jackstraws"), sows it at the player's feet; the skill level has to reach the seed level (task.ini 8240301 / 8320301
    /// [high]): the level of the Planting stunt Botany Study (the video reference's seed tooltip "Special Skill requirement:
    /// Botany Study 5") [high];</item>
    /// <item>it ripens in 20 real minutes ("You can harvest your crops in real time twenty minutes later", 17173 guide 14 and
    /// the IGG community guide [high]); "You can do something else during the growing period but don't forget to harvest"
    /// (task.ini 8240302 [high]);</item>
    /// <item>the planter alone may harvest it for a while ("It will leave some time as a protection for the players to harvest
    /// their crops" [high]; the length is not given [estimate: 5 minutes]); a left click harvests the crop and seeds for the
    /// next sowing ("Mature crops also yield seeds when harvested, so you can replant repeatedly" [high]).</item>
    /// </list>
    /// Seed levels: StrategyWiki "Voyage Century/Plants" (rev. 2009-11-28) via data/game/research-070/gathering_found.csv
    /// [high]; the rest [estimate]. Ripe-plant models: the plants the 0.70 agricultural districts preload (scenes\1024999.ini
    /// premodel 4000548-4000553, 4000803, 4000807, 4000814, 4000816 banlan = Isatis, 4000818 langducao = Langdu), matched to
    /// the crops by their textures [estimate, except Isatis / Langdu / mushrooms by texture name].
    /// </summary>
    public static class Crops070
    {
        private const string Sw = "StrategyWiki Plants 2009 [high]";

        /// <summary>Former growing-stage models (0.70 object\4000584, a 0.1 m leaf tuft, and object\4000586, a 0.3 m leafy
        /// plant). No longer used: the video reference shows a sown plant with the ripe plant's model from the start; kept so
        /// older objects still read as unripe.</summary>
        public const int SproutModel = 4000584, YoungModel = 4000586;

        /// <summary>A crop object's RatioHP once it is ripe (the server sends the growth there: 0, 33, 100) [server].</summary>
        public const int GrowthRipe = 100;

        /// <summary>SP one sowing costs (video reference: the SP bar drops 5 with each sowing; a harvest costs none) [high].</summary>
        public const int SowSpCost = 5;

        /// <summary>Name of a planted crop, at every stage: "[Owner]'s foliage" (video reference "[Nederland]'s foliage") [high].</summary>
        public static string CropLabel(string owner) => "[" + owner + "]'s foliage";

        /// <summary>A crop object belongs to this player: its name is the owner's label (or the older "Crop (Owner)").</summary>
        public static bool IsOwnCropName(string name, string owner)
            => name == CropLabel(owner) || name.EndsWith("(" + owner + ")", StringComparison.Ordinal);

        /// <summary>A crop object is ripe: its growth (RatioHP) reached GrowthRipe, or (no growth sent) its model is not a
        /// growing-stage model.</summary>
        public static bool IsRipe(int ratioHp, int model) => ratioHp >= 0 ? ratioHp >= GrowthRipe : RipeModel(model);

        /// <summary>Object ids of planted crops (server FarmDirectory): 930000-939999.</summary>
        public const int FirstCropId = 930_000, CropIdCount = 10_000;
        /// <summary>Object ids of the gathering spots (wild plants, ore, trees): 900000 up to the crops.</summary>
        public const int FirstGatherSpotId = 900_000;
        /// <summary>Growing time: "You can harvest your crops in real time twenty minutes later" (17173 guide 14) [high].</summary>
        public const int GrowSeconds = 20 * 60;
        /// <summary>Most plants a character tends at once (server FarmDirectory.MostPerPlayer) [estimate: the video reference
        /// shows one planter with some 6 rows of about 20 plants; the 0.70 limit is not known].</summary>
        public const int MostPlants = 150;
        public const string Skill = "SKILL_PLANTING";

        public static bool IsCropObject(int id) => id >= FirstCropId && id < FirstCropId + CropIdCount;
        public static bool IsWildPlantObject(int id) => id >= FirstGatherSpotId && id < FirstCropId;

        /// <summary>A crop object's model shows it ripe (neither the sprout nor the young plant).</summary>
        public static bool RipeModel(int model) => model != 0 && model != SproutModel && model != YoungModel;

        /// <summary>The Planting stunt that opens the seed levels: Botany Study (US_PLANTING2, granted at level 1 with the skill).
        /// The video reference's Sisal Seed (level 5) tooltip reads "Special Skill requirement: Botany Study 5" and Suspend.ini
        /// says to "upgrade the Special Skill before planting Crops of higher Levels" [high].</summary>
        public const string BotanyStudy = "US_PLANTING2";

        /// <summary>Botany Study level a seed of this level needs: the seed level (video reference) [high].</summary>
        public static int StuntFor(int level) => Math.Max(1, level);

        /// <summary>Planting level at which Botany Study reaches this level: a stunt level L is bought at skill 6L - 5
        /// (SkillRules.StuntSkillLevel) [server rule].</summary>
        public static int SkillFor(int level) => Math.Max(1, 6 * StuntFor(level) - 5);

        /// <summary>Planting level a wild plant of this level needs to be picked (server GatheringRules: ten levels a grade).</summary>
        public static int PickSkillFor(int level) => 1 + (Math.Max(1, level) - 1) * 10;

        /// <summary>
        /// A task whose top level is at most this is a beginner's: the wild plants it asks for can be picked without skill, study
        /// or hoe (server ClientSession.QuestPlants) [Reborn addition: no 0.70, period or BBO source gives a level for picking].
        /// </summary>
        public const int BeginnerTopLevel = 20;

        public static bool BeginnersTask(int maxLevel) => maxLevel > 0 && maxLevel <= BeginnerTopLevel;

        /// <summary>
        /// The hoes and the highest seed level each grows (itemprops.json GatherLevelMax; 0 = any): Inferior Hoe 3, Hoe 7,
        /// High-level Hoe any.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, int> Hoes = new Dictionary<string, int>
        {
            ["IDName00003403"] = 3,
            ["IDName00003404"] = 7,
            ["IDName00003405"] = 0,
        };

        /// <summary>The seeds this Botany Study level and best hoe cap (0 = any) can grow.</summary>
        public static IEnumerable<CropKind> Sowable(int botanyStudy, int hoeCap)
            => All.Where(kind => botanyStudy >= StuntFor(kind.Level) && (hoeCap == 0 || kind.Level <= hoeCap));

        /// <summary>Rows of a field as the video reference's planter lays them out: about 3 m between rows, about 2 m between
        /// the plants of a row [video estimate]. The Planting script sows on these points, one at its feet each time.</summary>
        public const float RowSpacing = 3f, PlantSpacing = 2f;

        /// <summary>Nearest a seed can be sown to another plant (server FarmDirectory.Spacing): "This place is planted." closer.</summary>
        public const float ClearRadius = 1.2f;

        /// <summary>The agricultural districts (suburb scenes) where this seed grows wild.</summary>
        public static IEnumerable<int> WildScenesOf(string seed) => Wild.Where(pair => pair.Value.Contains(seed)).Select(pair => pair.Key);

        public static readonly IReadOnlyList<CropKind> All = new[]
        {
            new CropKind("IDName00004413", "IDName00000245", 1, 4000548, Sw + "; model: blue-flowered flax 4000548 [estimate]" + "; model 4000548 seen on the BBO server [bbo-live, high]"),
            new CropKind("IDName00004414", "IDName00000247", 3, 4000616, Sw + "; model 4000616: the wild plant seen on the BBO server (was 4000553) [bbo-live, high]"),
            new CropKind("IDName00004416", "IDName00000249", 5, 4000617, Sw + "; model 4000617: the wild plant seen on the BBO server (was 4000552) [bbo-live, high]"),
            new CropKind("IDName00004418", "IDName00000251", 7, 4000549, Sw + "; model 4000549 seen on the BBO server [bbo-live, high]"),
            new CropKind("IDName00004419", "IDName00000252", 8, 4000552, "level [estimate]"),
            new CropKind("IDName00004420", "IDName00000253", 9, 4000553, Sw + " (Kendyr = Bluish Dogbane)"),
            new CropKind("IDName00004421", "IDName00000254", 10, 4000550, Sw),
            new CropKind("IDName00004422", "IDName00000255", 1, 4000550, Sw + "; model 4000550: the wild plant seen on the BBO server (was 4000814) [bbo-live, high]"),
            new CropKind("IDName00004423", "IDName00000256", 1, 4000818, Sw + "; model langducao [high]" + "; model 4000818 seen on the BBO server [bbo-live, high]"),
            new CropKind("IDName00004424", "IDName00000257", 1, 4000551, Sw + "; model 4000551 seen on the BBO server [bbo-live, high]"),
            new CropKind("IDName00004425", "IDName00000258", 2, 4000814, Sw + "; model 4000814: the wild plant seen on the BBO server (was 4000550) [bbo-live, high]"),
            new CropKind("IDName00004426", "IDName00000259", 2, 4000553, Sw + "; model 4000553: the wild plant seen on the BBO server (was 4000814) [bbo-live, high]"),
            new CropKind("IDName00004427", "IDName00000260", 1, 4000803, "finding_plant.ini grade 1 [medium]; model mogu (mushrooms) [high]"),
            new CropKind("IDName00004428", "IDName00000261", 3, 4000807, Sw + "; model 4000807: the wild plant seen on the BBO server (was 4000551) [bbo-live, high]"),
            new CropKind("IDName00004429", "IDName00000262", 3, 4000816, Sw + "; model banlan [high]" + "; model 4000816 seen on the BBO server [bbo-live, high]"),
            new CropKind("IDName00004430", "IDName00000263", 3, 4000552, Sw + "; model 4000552: the wild plant seen on the BBO server (was 4000814) [bbo-live, high]"),
            new CropKind("IDName00004431", "IDName00000264", 4, 4000817, Sw + "; model 4000817: the wild plant seen on the BBO server (was 4000549) [bbo-live, high]"),
            new CropKind("IDName00004432", "IDName00000265", 4, 4000811, Sw + "; model 4000811: the wild plant seen on the BBO server (was 4000816) [bbo-live, high]"),
            new CropKind("IDName00004433", "IDName00000266", 5, 4000801, Sw + "; model: small tree 4000807 [estimate]" + "; model 4000801: the wild plant seen on the BBO server (was 4000807) [bbo-live, high]"),
            new CropKind("IDName00004434", "IDName00000267", 4, 4000800, Sw + "; model 4000800: the wild plant seen on the BBO server (was 4000550) [bbo-live, high]"),
            new CropKind("IDName00004435", "IDName00000268", 5, 4000804, Sw + "; model 4000804: the wild plant seen on the BBO server (was 4000818) [bbo-live, high]"),
            new CropKind("IDName00004436", "IDName00000269", 6, 4000806, Sw + "; model 4000806: the wild plant seen on the BBO server (was 4000549) [bbo-live, high]"),
            new CropKind("IDName00004437", "IDName00000270", 6, 4000813, Sw + "; model 4000813: the wild plant seen on the BBO server (was 4000548) [bbo-live, high]"),
            new CropKind("IDName00004438", "IDName00000271", 7, 4000802, Sw + "; model 4000802: the wild plant seen on the BBO server (was 4000816) [bbo-live, high]"),
            new CropKind("IDName00004439", "IDName00000272", 8, 4000549, "makingitem.ini Senior Crop; level 8: fr.wikibooks 'Où trouver des plantes' PDF 2008-12-19 (Commons) and wikibook 2009-02 'Plante de haut niveau', Congo Dungeon [medium]"),
            new CropKind("IDName00004440", "IDName00000273", 8, 4000799, Sw + "; model mogu [estimate]" + "; model 4000799: the wild plant seen on the BBO server (was 4000803) [bbo-live, high]"),
            new CropKind("IDName00004441", "IDName00000274", 8, 4000812, Sw + " (Pure White Lotus = Saussurea)" + "; model 4000812: the wild plant seen on the BBO server (was 4000548) [bbo-live, high]"),
            new CropKind("IDName00004442", "IDName00000275", 9, 4000805, Sw + "; model 4000805: the wild plant seen on the BBO server (was 4000548) [bbo-live, high]"),
            new CropKind("IDName00004443", "IDName00000276", 9, 4000549, "level [estimate]"),
            new CropKind("IDName00004444", "IDName00000277", 10, 4000550, "level [estimate]"),
            new CropKind("IDName00004445", "IDName00000278", 10, 4000814, "level [estimate]"),
        };

        private static readonly Dictionary<string, CropKind> BySeedKey = All.ToDictionary(c => c.Seed, StringComparer.Ordinal);
        private static readonly Dictionary<string, CropKind> ByCropKey = All.ToDictionary(c => c.Crop, StringComparer.Ordinal);

        public static CropKind? BySeed(string item) => item != null && BySeedKey.TryGetValue(item, out CropKind? kind) ? kind : null;
        public static CropKind? ByCrop(string item) => item != null && ByCropKey.TryGetValue(item, out CropKind? kind) ? kind : null;
        public static bool IsSeed(string item) => BySeed(item) != null;
        public static bool IsCrop(string item) => ByCrop(item) != null;

        /// <summary>
        /// Wild plants of each agricultural district (suburb scene): StrategyWiki lists Athens (Linen, Catnip, Jute),
        /// Alexandria (Langdu, Catnip, Jute), Istanbul (Mystic Fruit, Rosemary, Thyme), Reykjavik (Pure White Lotus) and
        /// Semarang (American Ginseng, Reishi, Bloodthirsty Flower) [high]; the other districts [estimate, by region]. Three seeds the
        /// Labourers' Guild tasks need and no source places (data/game/research-070/labour_quests_070.csv) grow wild where their plant
        /// is native [estimate]: Graceful Jessamine in Beijing (Secondary Poison), Crinum Lily in Semarang (High-level Poison, the
        /// Semarang task; fr.wikibooks 2008 names the Congo dungeon, which has no fields). The BBO live server (BBO-Atlas, 2026-12-20)
        /// shows the wild plants of 26 suburbs and islands: it agrees with StrategyWiki on all five listed districts, so its lists are
        /// taken for the others it saw [bbo-live, medium], and its plant models replace the estimated ones (every model is in the 0.70
        /// MODELS/object folder). Affine Cudweed grows wild in Beirut Suburb (was the Alexandria estimate); Beirut, the islands and
        /// the suburbs without a field show their plants at the seen spots and can only be picked there (resources.json WildPlants).
        /// </summary>
        private static readonly Dictionary<int, string[]> Wild = new Dictionary<int, string[]>
        {
            [1024999] = new[] { "IDName00004413", "IDName00004425", "IDName00004414" },
            [1032999] = new[] { "IDName00004423", "IDName00004425", "IDName00004414" },
            [1026999] = new[] { "IDName00004424", "IDName00004426", "IDName00004430" },
            [1004999] = new[] { "IDName00004441" },
            [1051999] = new[] { "IDName00004438", "IDName00004440", "IDName00004442", "IDName00004439" },
            [1001999] = new[] { "IDName00004413", "IDName00004416" },
            [1003999] = new[] { "IDName00004433", "IDName00004437" },
            [1007999] = new[] { "IDName00004413", "IDName00004418" },
            [1043999] = new[] { "IDName00004418", "IDName00004420" },
            [1058999] = new[] { "IDName00004421", "IDName00004432", "IDName00004440", "IDName00004431" },
            // BBO live server 2026-12-20 (BBO-Atlas world resources, research-070/bbo/bbo_atlas_plants_070.csv) [bbo-live, medium]
            [1011999] = new[] { "IDName00004416" },
            [1012999] = new[] { "IDName00004433" },
            [1016999] = new[] { "IDName00004432" },
            [1018999] = new[] { "IDName00004431" },
            [1022999] = new[] { "IDName00004428", "IDName00004430" },
            [1030999] = new[] { "IDName00004422", "IDName00004426", "IDName00004430" },
            [1033999] = new[] { "IDName00004429", "IDName00004414" },
            [1034999] = new[] { "IDName00004434" },
            [1036999] = new[] { "IDName00004416" },
            [1037999] = new[] { "IDName00004435" },
            [1501001] = new[] { "IDName00004433", "IDName00004432", "IDName00004436" },
            [1502001] = new[] { "IDName00004425", "IDName00004431", "IDName00004414" },
            [1506001] = new[] { "IDName00004434", "IDName00004426", "IDName00004430" },
            [1507001] = new[] { "IDName00004431", "IDName00004414", "IDName00004416" },
            [1508001] = new[] { "IDName00004432", "IDName00004426", "IDName00004430" },
            [1509001] = new[] { "IDName00004437", "IDName00004418", "IDName00004416" },
            [1509011] = new[] { "IDName00004433", "IDName00004438", "IDName00004436" },
        };

        /// <summary>The wild plants of an agricultural district (Linen where nothing is known).</summary>
        public static IReadOnlyList<CropKind> WildIn(int scene)
            => Wild.TryGetValue(scene, out string[]? seeds) ? seeds.Select(s => BySeedKey[s]).ToList() : new List<CropKind> { All[0] };
    }
}
