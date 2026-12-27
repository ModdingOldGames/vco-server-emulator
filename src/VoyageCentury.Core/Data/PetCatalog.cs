using System.Text.Json;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Data;

/// <summary>
/// Pets (data/game/pets.json, docs/pets.md): the tamable species of the 0.70 client guide with their tame places, the
/// capture foods, whistles, first-aid kits, medicines, skill manuals, the pet bag and the pet equipment, the five basic pet
/// skills and the four Pet Merchants of the client minimaps. Every number carries its source in the file and in docs/pets.md
/// ([client], [IGG 2008], [IGG 2007], [Snail 2006], [estimate], [server]).
/// </summary>
public sealed class PetCatalog
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, PetCatalog> Loaded = [];

    /// <summary>Tamable monster ids: 109000 + species index * 10 + copy (generated spawns use 100000-101999).</summary>
    public const int FirstTamableId = 109000;

    public PetRuleSet Rules { get; private init; } = new();
    public List<PetSpecies> Species { get; private init; } = [];
    public List<PetItem> Items { get; private init; } = [];
    public List<PetSkillDefinition> Skills { get; private init; } = [];
    public List<PetMerchant> Merchants { get; private init; } = [];

    public Dictionary<string, PetSpecies> ByKey { get; private init; } = [];
    public Dictionary<string, PetSpecies> ByWhistle { get; private init; } = [];
    public Dictionary<string, PetItem> ItemsByKey { get; private init; } = [];
    public Dictionary<string, PetSkillDefinition> SkillsByKey { get; private init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<int, PetSpecies> ByTamable { get; private init; } = [];

    public bool Present => Species.Count > 0;

    public bool IsWhistle(string item) => ByWhistle.ContainsKey(item) || ItemsByKey.TryGetValue(item, out PetItem? pet) && pet.Kind == PetItemKind.Whistle;

    public PetItem? Item(string key) => ItemsByKey.GetValueOrDefault(key);

    /// <summary>The level a skill key belongs to within its family ("2*Hanhua&amp;3" -> family "2*Hanhua").</summary>
    /// <summary>A newly tamed pet of the species: start satiation, health and loyalty, growth rolled [IGG 2008 ranges].</summary>
    public PetRecord Create(PetSpecies species, Random? random = null, int level = 1)
    {
        random ??= Random.Shared;
        int Roll(int min, int max) => random.Next(min, max + 1);
        var pet = new PetRecord
        {
            Name = species.Name,
            Kind = species.Key,
            Level = Math.Clamp(level, 1, Rules.MaxLevel),
            Gorge = Rules.StartGorge,
            Health = Rules.StartHealth,
            Fealty = Rules.StartFealty,
            HpGrowth = Roll(Rules.HpGrowthMin, Rules.HpGrowthMax),
            AttackGrowth = Roll(Rules.StatGrowthTenthsMin, Rules.StatGrowthTenthsMax),
            DefenceGrowth = Roll(Rules.StatGrowthTenthsMin, Rules.StatGrowthTenthsMax),
            HitGrowth = Roll(Rules.StatGrowthTenthsMin, Rules.StatGrowthTenthsMax),
            DodgeGrowth = Roll(Rules.StatGrowthTenthsMin, Rules.StatGrowthTenthsMax),
            // the auto recovery window starts at the client's warning lines (pets.json AutoFeedBelow / AutoHealthBelow);
            // the owner may change or clear them (PetRecover)
            AutoFeedBelow = Math.Clamp(Rules.AutoFeedBelow, 0, 100),
            AutoHealthBelow = Math.Clamp(Rules.AutoHealthBelow, 0, 100),
        };
        pet.Hp = species.BaseHp + (pet.Level - 1) * pet.HpGrowth;
        return pet;
    }

    public static string Family(string skill) => skill.IndexOf('&') is >= 0 and int amp ? skill[..amp] : skill;

    public static PetCatalog For(EmulatorSettings settings)
    {
        string path = settings.Resolve("data\\game\\pets.json");
        lock (Gate)
        {
            if (Loaded.TryGetValue(path, out PetCatalog? catalog)) return catalog;
            PetFile file = new();
            if (File.Exists(path))
            {
                try
                {
                    file = JsonSerializer.Deserialize<PetFile>(File.ReadAllText(path), EmulatorSettings.Json) ?? new();
                }
                catch (Exception exception) when (exception is JsonException or IOException)
                {
                    Log.Warn("Pets", $"Could not read {path}: {exception.Message}");
                }
            }
            catalog = new PetCatalog
            {
                Rules = file.Rules,
                Species = file.Species,
                Items = file.Items,
                Skills = file.Skills,
                Merchants = file.Merchants,
                ByKey = file.Species.Concat(file.SeaSpecies).ToDictionary(s => s.Key),
                ByWhistle = file.Species.Concat(file.SeaSpecies).ToDictionary(s => s.Whistle),
                ItemsByKey = file.Items.GroupBy(i => i.Key).ToDictionary(g => g.Key, g => g.First()),
            };
            foreach (PetSkillDefinition skill in file.Skills) catalog.SkillsByKey[skill.Key] = skill;
            for (int i = 0; i < file.Species.Count; i++)
            {
                for (int copy = 0; copy < Math.Max(1, file.Rules.TamablesPerSpot); copy++) catalog.ByTamable[FirstTamableId + i * 10 + copy] = file.Species[i];
            }
            Log.Info("Pets", $"{catalog.Species.Count} tamable species, {catalog.Items.Count} pet item(s), {catalog.Skills.Count} pet skill(s), {catalog.Merchants.Count} pet merchant(s)");
            return Loaded[path] = catalog;
        }
    }

    /// <summary>Item properties of the pet goods for the item catalogue (tooltips, weight): ItemType 12 (used from the bag).</summary>
    public Dictionary<string, Dictionary<string, object>> ItemProps()
    {
        var props = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
        foreach (PetItem item in Items)
        {
            props[item.Key] = new Dictionary<string, object>
            {
                ["Photo"] = (long)item.Photo,
                ["Kind"] = 0L,
                ["ItemType"] = 12L,
                ["GoodsType"] = item.Kind == PetItemKind.Equipment ? "Pet Equipment" : "Pet",
                ["Weight"] = (double)item.Weight,
                ["Level"] = (long)Math.Max(1, item.PetLevel),
            };
            if (item.Kind == PetItemKind.Equipment) props[item.Key]["PetGear"] = item.GearText;
        }
        return props;
    }

    /// <summary>
    /// Adds the Pet Merchants (client minimap markers petnpc01: Seville, Athens, Cape Town port, Zhigu port) with their
    /// stock, the pet goods, and the tamable animals at the tame places of the client guide, before the placement fixes
    /// set them on open ground. A merchant or monster id already in use is skipped (logged).
    /// </summary>
    public void Install(Dictionary<int, NpcDefinition> npcs, Dictionary<int, MonsterDefinition> monsters, ItemData items)
    {
        if (!Present) return;
        foreach (PetItem item in Items)
            items.Goods.TryAdd(item.Key, new GoodsDefinition { Photo = item.Photo, Price = item.Price });
        List<string> stock = Items.Where(i => i.Price > 0 && (i.Kind != PetItemKind.Whistle || i.Sold) && (i.Kind != PetItemKind.Equipment || i.Sold))
            .Select(i => i.Key).ToList();
        foreach (PetMerchant merchant in Merchants)
        {
            if (npcs.ContainsKey(merchant.Id))
            {
                Log.Warn("Pets", $"NPC id {merchant.Id} is taken: no Pet Merchant in {merchant.City}");
                continue;
            }
            npcs[merchant.Id] = new NpcDefinition
            {
                Id = merchant.Id,
                Scene = merchant.Scene,
                Model = merchant.Model,
                Name = merchant.Name,
                X = merchant.X,
                Y = merchant.Y,
                Z = merchant.Z,
                Greeting = "Capture foods for every kind of tamable beast, first-aid kits, medicines, skill books and gear for your pet.",
                Options = [new DialogueOption { Action = DialogueAction.Trade, Text = "Trade" }, new DialogueOption { Action = DialogueAction.Bye, Text = "Bye" }],
                Shop = new Dictionary<int, List<string>> { [17] = stock.ToList() },
            };
        }
        foreach ((int id, PetSpecies species) in ByTamable)
        {
            if (monsters.ContainsKey(id))
            {
                Log.Warn("Pets", $"Monster id {id} is taken: one tamable {species.Name} fewer");
                continue;
            }
            int copy = id % 10;
            // spread round the tame place (2.5 m apart) so the placement fixes do not stack them
            float angle = copy * 2.1f;
            monsters[id] = new MonsterDefinition
            {
                Id = id,
                Scene = species.Scene,
                Model = species.Model,
                Name = "Tamable " + species.Name,
                Level = species.WildLevel,
                Hp = species.WildHp,
                Attack = species.WildAttack,
                Defence = species.WildDefence,
                Hit = species.WildHit,
                Dodge = species.WildDodge,
                Aggressive = false,
                KillExp = Math.Max(1, species.WildHp / 2),
                RespawnSeconds = Rules.CatchRespawnSeconds,
                RespawnMaxSeconds = Rules.CatchRespawnMaxSeconds,
                X = species.X + MathF.Cos(angle) * 2.5f * copy,
                Y = species.Y,
                Z = species.Z + MathF.Sin(angle) * 2.5f * copy,
            };
        }
    }

    private sealed class PetFile
    {
        public PetRuleSet Rules { get; set; } = new();
        public List<PetSpecies> Species { get; set; } = [];
        public List<PetSpecies> SeaSpecies { get; set; } = [];
        public List<PetItem> Items { get; set; } = [];
        public List<PetSkillDefinition> Skills { get; set; } = [];
        public List<PetMerchant> Merchants { get; set; } = [];
    }
}

/// <summary>pets.json "Rules": the chosen ruleset (sources in "RuleSources" and docs/pets.md).</summary>
public sealed class PetRuleSet
{
    public int CatchSeconds { get; set; } = 60; // [Snail 2006] (pets.json RuleSources)
    public float CatchRange { get; set; } = 10; // [estimate] (pets.json RuleSources)
    public int CatchRespawnSeconds { get; set; } = 1800; // [estimate] 30-60 min (pets.json RuleSources)
    public int CatchRespawnMaxSeconds { get; set; } = 3600; // [estimate] 30-60 min (pets.json RuleSources)
    public int TamablesPerSpot { get; set; } = 3; // [estimate] (pets.json RuleSources)
    public int SatiationPerMinute { get; set; } = 1; // [IGG 2008] (pets.json RuleSources)
    public int SatiationOnDismiss { get; set; } = 1; // [IGG 2007] (pets.json RuleSources)
    public int FoodSatiation { get; set; } = 1; // [IGG 2008] (pets.json RuleSources)
    public float FeedRange { get; set; } = 10; // [IGG 2008] (pets.json RuleSources)
    public int FullFrom { get; set; } = 70; // [IGG 2008] (pets.json RuleSources)
    public int HungryBelow { get; set; } = 50; // [IGG 2008] (pets.json RuleSources)
    public int FullLoyaltyMinutes { get; set; } = 30; // [IGG 2007] (pets.json RuleSources)
    public int HungryLoyaltyMinutes { get; set; } = 5; // [IGG 2007] (pets.json RuleSources)
    public int HealthLossMinutes { get; set; } = 15; // [IGG 2008] (pets.json RuleSources)
    public int StartGorge { get; set; } = 80; // [estimate] (pets.json RuleSources)
    public int StartHealth { get; set; } = 100; // [estimate] (pets.json RuleSources)
    public int StartFealty { get; set; } = 60; // [estimate] (pets.json RuleSources)
    public int ObedientFealty { get; set; } = 30; // [estimate] (pets.json RuleSources)
    public int LevelUpFealty { get; set; } = 10; // [IGG 2008] (pets.json RuleSources)
    public int MaxLevel { get; set; } = 100; // [IGG 2008] (pets.json RuleSources)
    public int ExperiencePerMinute { get; set; } = 1; // [IGG 2008] (pets.json RuleSources)
    public int ExperienceMultiplier { get; set; } = 12; // [IGG 2008] next = level x 12 + 6 (pets.json RuleSources)
    public int ExperienceAdd { get; set; } = 6; // [IGG 2008] next = level x 12 + 6 (pets.json RuleSources)
    public int BattleExperienceBase { get; set; } = 1000; // [IGG 2008] (pets.json RuleSources)
    public int BattleExperienceDivisor { get; set; } = 250; // [IGG 2008] (pets.json RuleSources)
    public int BattleExperienceMax { get; set; } = 5; // [IGG 2008] (pets.json RuleSources)
    public int DeathFealtyLoss { get; set; } = 12; // [IGG 2007] [IGG 2008] (pets.json RuleSources)
    public int DeathWaitSeconds { get; set; } = 300; // [IGG 2008] (pets.json RuleSources)
    public int HpRegenSeconds { get; set; } = 3; // [IGG 2008] (pets.json RuleSources)
    public int FullAttackPercent { get; set; } = 120; // [IGG 2008] (pets.json RuleSources)
    public int FullDefencePercent { get; set; } = 90;
    public int HungryAttackPercent { get; set; } = 80;
    public int HungryDefencePercent { get; set; } = 80;
    public int HpGrowthMin { get; set; } = 40; // [estimate] around IGG 2008 46 (pets.json RuleSources)
    public int HpGrowthMax { get; set; } = 52;
    public int StatGrowthTenthsMin { get; set; }
    public int StatGrowthTenthsMax { get; set; } = 40; // [estimate] 0-4 a level, IGG 2008 (pets.json RuleSources)
    public float FollowRunBeyond { get; set; } = 5; // [IGG 2008] (pets.json RuleSources)
    public float FollowStopWithin { get; set; } = 1;
    public float ActiveRange { get; set; } = 10; // [IGG 2008] [client] (pets.json RuleSources)
    public int AttackSeconds { get; set; } = 2;
    public int MaxBagSlots { get; set; } = 10; // [client] (pets.json RuleSources)
    public int MaxPets { get; set; }
    public int AutoFeedBelow { get; set; } = 12; // [client] AutoRecover.ini (pets.json RuleSources)
    public int AutoHealthBelow { get; set; } = 64; // [client] AutoRecover.ini (pets.json RuleSources)

    /// <summary>EXP from level L to L+1: L * 12 + 6 [IGG 2008].</summary>
    public int ExperienceToNext(int level) => level * ExperienceMultiplier + ExperienceAdd;
}

public sealed class PetSpecies
{
    public bool Sea { get; set; }
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Family { get; set; } = "";
    public string Whistle { get; set; } = "";
    public string Bait { get; set; } = "";
    public bool EatsMeat { get; set; }
    public int Model { get; set; }
    /// <summary>Pet bar / window portrait: the creature picture TEXTURES/interface/icon/&lt;model&gt; where the client has one,
    /// else the one of the model whose mesh it draws (MonsterPortraits). Never the whistle's icon: that is PetItem.Photo.</summary>
    public int Photo { get; set; }
    public int Scene { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public int WildLevel { get; set; }
    public int WildHp { get; set; }
    public int WildAttack { get; set; }
    public int WildDefence { get; set; }
    public int WildHit { get; set; }
    public int WildDodge { get; set; }
    public int Tier { get; set; } = 1;
    public int CatchPercent { get; set; } = 60;
    public int BaseHp { get; set; } = 120;
    public int BaseAttack { get; set; } = 8;
    public int BaseDefence { get; set; } = 4;
    public int BaseHit { get; set; } = 80;
    public int BaseDodge { get; set; } = 10;
}

public enum PetItemKind
{
    Food,
    Whistle,
    Kit,
    Medicine,
    Manual,
    BagSlot,
    RosterSlot,
    Equipment,
}

public sealed class PetItem
{
    public string Key { get; set; } = "";
    public PetItemKind Kind { get; set; }
    public string Family { get; set; } = "";
    public int Photo { get; set; }
    public int Price { get; set; }
    public float Weight { get; set; }
    public int Health { get; set; }
    public int Hp { get; set; }
    public int Fealty { get; set; }
    public string Skill { get; set; } = "";
    /// <summary>Equipment: dlgPet PetEquip cell (0 collar, 1 leash, 2 nameplate, 3 blood certificate, 4 feet ring).</summary>
    public int Slot { get; set; } = -1;
    public string Grade { get; set; } = "";
    public int Tier { get; set; }
    public int PetLevel { get; set; }
    public Dictionary<string, int> Stats { get; set; } = [];
    public bool Sold { get; set; }

    /// <summary>What a piece of pet gear does, for its tooltip (property PetGear): cell, pet level, then HP, attack, defence, hit, dodge.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string GearText => string.Join(":", new[] { Slot, PetLevel }.Concat(GearStats.Select(stat => Stats.GetValueOrDefault(stat))));

    private static readonly string[] GearStats = ["MaxHp", "Attack", "Defence", "Hit", "Dodge"];
}

public sealed class PetSkillDefinition
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>frenzy, alert, yelling, treasure, sense.</summary>
    public string Kind { get; set; } = "";
    public int Level { get; set; } = 1;
    public int Items { get; set; }
    public int Percent { get; set; }
    public float Range { get; set; }
    public int Seconds { get; set; }
    public int Cooldown { get; set; }
}

public sealed class PetMerchant
{
    public int Id { get; set; }
    public int Scene { get; set; }
    /// <summary>The hooded figure the Pet Merchants of Athens and Cape Town show in the BBO-Wiki survey (dialogue portrait
    /// 3201110; docs/research/bbo-wiki-crossref-npc-models.md) [medium; Seville and Zhigu: same NPC, not surveyed].</summary>
    public int Model { get; set; } = 3201110;
    public string Name { get; set; } = "Pet Merchant";
    public string City { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
}
