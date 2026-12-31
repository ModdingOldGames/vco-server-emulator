using System.Globalization;
using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data;

// Guide tables about the economy: trading (docs/guides/trading.md), banking (banking.md), gathering (gathering.md) and
// crafting (crafting.md).
public static partial class GuideTables
{
    // ---------------------------------------------------------------- shared helpers

    /// <summary>An item link when the catalogue knows the key, else its plain name.</summary>
    private static string EconItem(Context context, string key)
    {
        context.LoadItems();
        string name = context.Name(key);
        return ItemCatalog.Find(key) != null ? Link("item", key, name) : name;
    }

    /// <summary>"3" or "1-3" for a set of levels.</summary>
    private static string EconRange(IEnumerable<int> values)
    {
        var list = values.Distinct().Order().ToList();
        if (list.Count == 0) return "";
        return list[0] == list[^1] ? list[0].ToString(CultureInfo.InvariantCulture) : $"{list[0]}-{list[^1]}";
    }

    private static string EconSkill(Context context, string key) => context.Name(key);

    private static StuntEffects.Inputs EconStuntInputs(Context context)
        => new(context.Rules, new ShipRules(), new EncounterRules(), RecipeBook.For(context.Settings).Rules.SuccessStuntPercentPerLevel);

    /// <summary>Stunt rows (name, skill, levels, effect at level 1 and at the top level) for stunts of the given skills.</summary>
    private static string EconStunts(Context context, string[] skills)
    {
        var inputs = EconStuntInputs(context);
        var rows = new List<object?[]>();
        foreach (string skill in skills)
            foreach (var info in StuntEffects.All(inputs).Where(i => i.Skill == skill))
            {
                string first = info.Levels.Count > 0 ? info.Levels[0] : "";
                string last = info.Levels.Count > 0 ? info.Levels[^1] : "";
                rows.Add([context.Name(info.Key), EconSkill(context, skill), info.MaxLevel,
                    info.CooldownSeconds > 0 ? $"active, {info.SpCost} SP, {ClientSession.UniqueSkills.First(d => d.Key == info.Key).CooldownText(info.MaxLevel)}" : "passive",
                    first, info.MaxLevel > 1 ? last : ""]);
            }
        return Table(["Stunt", "Skill", "Max level", "Use", "Level 1", "Top level"], rows);
    }

    // ---------------------------------------------------------------- trading

    /// <summary>The numbers of the port market: sell-back, distance premium, oversupply, recovery, amity, trend, tax.</summary>
    [GuideTable("trading-rules")]
    private static string TradingRules(Context context, string args)
    {
        var market = GameplayData.For(context.Settings).Market;
        var economy = context.Rules.Economy;
        var rows = new List<object?[]>
        {
            new object?[] { "Selling where the good is produced", $"{market.SellBackPercent}% of the local price" },
            new object?[] { "Distance premium elsewhere", $"{market.PremiumBasePercent}% + {market.PremiumPer1000Percent}% per 1,000 world-map units from the nearest producer, at most {market.PremiumMaxPercent}%" },
            new object?[] { "Distance between the western and eastern maps", Cell(market.CrossMapDistance) + " units" },
            new object?[] { "Oversupply / scarcity", string.Create(CultureInfo.InvariantCulture, $"each crate sold lowers the price {market.SaturationPermillePerUnit * 0.1:0.#}%, each crate bought raises it as much; at most {market.SaturationMaxPercent}% either way") },
            new object?[] { "Market recovery", $"{market.RecoveryUnitsPerMinute} crates' worth per minute" },
            new object?[] { "Amity with the port's nation", $"{market.AmityPercentPer10}% cheaper buying and dearer selling per 10 amity, at most {market.AmityMaxPercent}%" },
            new object?[] { "Fashion trend", market.TrendMinutes > 0 ? $"one good every {market.TrendMinutes} minutes sells {market.TrendBonusPercent}% dearer away from its producers" : "none" },
            new object?[] { "Eloquent captain", $"{economy.TradeDiscountPercent}% off buying, {economy.TradeBonusPercent}% more when selling" },
            new object?[] { "Trade tax on a sale", $"{economy.TradeTaxPercent}%" },
            new object?[] { "Highest sale price", $"{economy.TradePriceCapFactor} x the good's base price" },
            new object?[] { "Other articles sold to a shop", $"{economy.SellBackPercent}% of the base price" },
            new object?[] { "Clothes and arms made only of shop goods, sold to a shop", economy.CraftSilverPerHour.Count > 0 ? "at most the materials and a wage; pieces bought, found or given as other articles" : $"{economy.SellBackPercent}% of the base price" },
            new object?[] { "Command weapon drawings sold to a shop", $"at most {Cell(economy.CommandDrawingSellBack)} silver" },
        };
        return Table(["Rule", "Value"], rows);
    }

    /// <summary>Every port trader: what it sells and at what local price.</summary>
    [GuideTable("trading-ports")]
    private static string TradingPorts(Context context, string args)
    {
        context.LoadItems();
        var ports = GameplayData.For(context.Settings).Ports.OrderBy(p => p.Place, StringComparer.Ordinal);
        return Table(["Port", "Goods (level, local price)"], ports.Select(p => new object?[]
        {
            p.Place,
            string.Join(", ", p.Produces.OrderBy(g => ItemCatalog.Number(g.Key, "Level", 1)).ThenBy(g => g.Value)
                .Select(g => $"{context.Name(g.Key)} (L{ItemCatalog.Number(g.Key, "Level", 1)}, {Cell(g.Value)})")),
        }));
    }

    /// <summary>Trade goods by level: how many, the Purchasing level to buy them and the Eloquence for the 10 % edge.</summary>
    [GuideTable("trading-goods-levels")]
    private static string TradingGoodsLevels(Context context, string args)
    {
        context.LoadItems();
        var goods = GameplayData.For(context.Settings).Ports.SelectMany(p => p.Produces.Keys).Distinct().ToList();
        var rows = goods.GroupBy(g => Math.Max(1, ItemCatalog.Number(g, "Level", 1))).OrderBy(g => g.Key).Select(g => new object?[]
        {
            g.Key, g.Count(), g.Key <= 1 ? "none" : $"Purchasing {g.Key}", 10 * g.Key - 4,
            string.Join(", ", g.Select(k => context.Name(k)).Order(StringComparer.Ordinal).Take(4)) + (g.Count() > 4 ? ", ..." : ""),
        });
        return Table(["Goods level", "Goods", "To buy", "Eloquence for the 10% edge", "Examples"], rows);
    }

    // ---------------------------------------------------------------- banking

    /// <summary>Storage limits: the warehouse, the account storage and the purse.</summary>
    [GuideTable("banking-storage")]
    private static string BankingStorage(Context context, string args)
    {
        var e = context.Rules.Economy;
        var rows = new List<object?[]>
        {
            new object?[] { "Warehouse (per character)", $"{e.WarehouseSlots} slots, {Cell(e.WarehouseLoad)} load", $"up to {WarehouseSpace.Most(e)} slots; load at {Cell(e.WarehouseLoadPrice)} silver each" },
            new object?[] { "Account storage (all characters)", $"{e.SharedStorageSlots} slots, {Cell(e.SharedStorageLoad)} load", "fixed" },
            new object?[] { "Bank and purse", $"up to {Cell(e.SilverCap)} silver each", "fixed" },
        };
        return Table(["Storage", "Holds", "Expansion"], rows);
    }

    /// <summary>The rows of slots a captain adds to his warehouse, and what each costs.</summary>
    [GuideTable("banking-rows")]
    private static string BankingRows(Context context, string args)
    {
        var e = context.Rules.Economy;
        return Table(["Row", "Slots in all", "Silver"], e.WarehouseRowPrices.Select((price, i) => new object?[] { i + 1, e.WarehouseSlots + (i + 1) * e.WarehouseRowSlots, price }));
    }

    /// <summary>Where the Bank Clerks and Warehouse Managers stand, one row per city.</summary>
    [GuideTable("banking-bankers")]
    private static string BankingBankers(Context context, string args)
    {
        bool Has(NpcDefinition n, DialogueAction action) => n.Options.Any(o => o.Action == action);
        var npcs = context.Data.Npcs.Values.Where(n => n.Event.Length == 0 && n.Hidden.Length == 0
            && (Has(n, DialogueAction.Bank) || Has(n, DialogueAction.Warehouse))).ToList();
        var rows = npcs.Where(n => !Context.IsColony(n.Scene)).GroupBy(n => n.Scene).Select(g => (Scene: g.Key, Name: context.Scene(g.Key), Npcs: g.ToList()))
            .OrderBy(g => g.Name, StringComparer.Ordinal).Select(g => new object?[]
            {
                Link("scene", g.Scene, g.Name),
                string.Join(", ", g.Npcs.Where(n => Has(n, DialogueAction.Bank)).Select(n => Link("npc", n.Id, n.Label))),
                string.Join(", ", g.Npcs.Where(n => Has(n, DialogueAction.Warehouse) && !Has(n, DialogueAction.Bank)).Select(n => Link("npc", n.Id, n.Label))),
            }).ToList();
        return Table(["Town", "Bank", "Warehouse"], rows);
    }

    // ---------------------------------------------------------------- gathering

    private static readonly string[] EconGatherSkills = ["SKILL_LUMBER", "SKILL_MINING", "SKILL_HALIEUTICS", "SKILL_PLANTING"];

    /// <summary>The gathering rules: interval, SP, chance, tool wear.</summary>
    [GuideTable("gathering-rules")]
    private static string GatheringRulesTable(Context context, string args)
    {
        var g = GameplayData.For(context.Settings).Gathering;
        var rows = new List<object?[]>
        {
            new object?[] { "Time between attempts", string.Create(CultureInfo.InvariantCulture, $"{g.CooldownMilliseconds / 1000.0:0.#} s (picking wild plants and sowing {g.Interval("SKILL_PLANTING") / 1000.0:0.#} s)") },
            new object?[] { "SP per attempt", g.SpCost },
            new object?[] { "Tool wear per attempt", $"{g.ToolWear} durability" },
            new object?[] { "Skill levels per material level", g.LevelsPerMaterialLevel },
            new object?[] { "Success at the lowest skill for a material", $"{g.BaseChancePercent}%" },
            new object?[] { "Success per skill level above that", $"+{g.ChancePerLevelPercent}%" },
            new object?[] { "Least success (felling, mining)", $"{g.MinChancePercent}%" },
            new object?[] { "Sowing and picking wild plants", $"{g.MinChancePercentBySkill.GetValueOrDefault("SKILL_PLANTING", g.MinChancePercent)}%" },
            new object?[] { "Best success", $"{Math.Max(g.MaxChancePercent, g.MinChancePercent)}%" },
            new object?[] { "Ore and log grades", g.StudyOpensGrade ? "opened by Ore Study / Lumber Study alone" : "need the skill and the study" },
            new object?[] { "A failed attempt", g.FailureExperiencePercent > 0 ? $"{g.FailureExperiencePercent}% of the work EXP" : "no work EXP" },
        };
        return Table(["Rule", "Value"], rows);
    }

    /// <summary>Per material level: the skill, study stunt and tool it takes, and the success chance.</summary>
    [GuideTable("gathering-chance")]
    private static string GatheringChance(Context context, string args)
    {
        var g = GameplayData.For(context.Settings).Gathering;
        var rows = Enumerable.Range(1, 10).Select(level =>
        {
            int min = g.StudyOpensGrade ? ClientSession.StuntSkillNeeded(context.Rules.Skills, "US_MINING2", level) : 1 + (level - 1) * g.LevelsPerMaterialLevel;
            int best = Enumerable.Range(min, 200).First(s => g.Chance(s, level) >= g.MaxChancePercent);
            return new object?[] { level, min, level, level <= 3 ? "any" : level <= 7 ? "plain or High-level" : "High-level",
                $"{g.Chance(min, level)}%", $"{g.Chance(min + 5, level)}%", best };
        });
        return Table(["Material level", "Skill needed", "Ore/Log Study level", "Tool", "Success at that skill", "5 levels higher", $"Skill for {g.MaxChancePercent}%"], rows);
    }

    /// <summary>Gathering and crafting tools: tier, levels they reach, durability, price, where sold.</summary>
    private static string EconTools(Context context, string prop, string capProp, string[] skills)
    {
        context.LoadItems();
        var sellers = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        foreach (var npc in context.Data.Npcs.Values.Where(n => n.Shop != null && n.Event.Length == 0))
            foreach (string item in npc.Shop!.Values.SelectMany(v => v))
            {
                if (!sellers.TryGetValue(item, out var set)) sellers[item] = set = new SortedSet<string>(StringComparer.Ordinal);
                set.Add(npc.Title.Length > 0 ? npc.Title : npc.Name); // the trade, not the person (docs/npc-names.md)
            }
        var rows = new List<object?[]>();
        foreach (string skill in skills)
            foreach (string tool in ItemCatalog.Names.Where(n => ItemCatalog.Text(n, prop).Split(',').Contains(skill))
                         .OrderBy(n => ItemCatalog.Number(n, capProp) is var c && c > 0 ? c : 99).ThenBy(n => n, StringComparer.Ordinal))
            {
                int cap = ItemCatalog.Number(tool, capProp);
                int need = RecipeBook.ToolSkillLevel(tool);
                string sold = skill == "SKILL_HALIEUTICS" ? "Shipyard"
                    : sellers.TryGetValue(tool, out var who) ? string.Join(", ", who) : "";
                rows.Add([EconSkill(context, skill), EconItem(context, tool), cap > 0 ? $"1-{cap}" : "all",
                    need > 0 ? need : 1, ItemCatalog.Number(tool, "DFGMax"), context.Data.ShopPriceOf(tool), sold]);
            }
        return Table(["Skill", "Tool", "Levels", "Skill to use", "Durability", "Price", "Sold by"], rows);
    }

    [GuideTable("gathering-tools")]
    private static string GatheringTools(Context context, string args)
        => EconTools(context, "GatherSkill", "GatherLevelMax", EconGatherSkills);

    /// <summary>Land districts per town: what timber, ore and wild plants they hold (material levels).</summary>
    [GuideTable("gathering-districts")]
    private static string GatheringDistricts(Context context, string args)
    {
        var nodes = GameplayData.For(context.Settings).Nodes.Where(n => n.Skill != "SKILL_HALIEUTICS").ToList();
        string Levels(IEnumerable<ResourceNode> list, string skill)
        {
            var match = list.Where(n => n.Skill == skill).ToList();
            if (match.Count == 0) return "";
            if (skill == "SKILL_PLANTING")
                return string.Join(", ", match.SelectMany(n => Crops070.WildIn(n.Scene)).Select(c => context.Name(c.Crop)).Distinct());
            return EconRange(match.SelectMany(n => n.Yields).Select(y => y.Level));
        }
        var rows = nodes.GroupBy(n => n.Scene).Select(g => (Scene: g.Key, Name: context.Scene(g.Key), List: g.ToList()))
            .OrderBy(g => g.Name, StringComparer.Ordinal).ThenBy(g => g.Scene)
            .Select(g => new object?[] { Link("scene", g.Scene, g.Name), Levels(g.List, "SKILL_LUMBER"), Levels(g.List, "SKILL_MINING"), Levels(g.List, "SKILL_PLANTING") });
        return Table(["Place", "Timber (levels)", "Ore (levels)", "Wild plants"], rows);
    }

    /// <summary>Fishing grounds: every offshore scene and its catch levels.</summary>
    [GuideTable("gathering-fishing")]
    private static string GatheringFishing(Context context, string args)
    {
        var nodes = GameplayData.For(context.Settings).Nodes.Where(n => n.Skill == "SKILL_HALIEUTICS" && !Context.IsColony(n.Scene));
        var rows = nodes.GroupBy(n => n.Scene).Select(g => (Scene: g.Key, Name: context.Scene(g.Key), Yields: g.SelectMany(n => n.Yields).ToList()))
            .OrderBy(g => g.Name, StringComparer.Ordinal).ThenBy(g => g.Scene)
            .Select(g => new object?[]
            {
                Link("scene", g.Scene, g.Name), EconRange(g.Yields.Select(y => y.Level)),
                string.Join(", ", g.Yields.GroupBy(y => y.Item).Select(y => $"{context.Name(y.Key)} ({y.Min(v => v.Level)})")),
            });
        return Table(["Waters", "Catch levels", "Catches (level)"], rows);
    }

    /// <summary>Every plant: seed, crop, level, the Botany Study and Planting skill to sow it, where it grows wild.</summary>
    [GuideTable("gathering-crops")]
    private static string GatheringCrops(Context context, string args)
    {
        var rows = Crops070.All.OrderBy(c => c.Level).ThenBy(c => context.Name(c.Crop), StringComparer.Ordinal).Select(c => new object?[]
        {
            context.Name(c.Crop), EconItem(context, c.Seed), c.Level, Crops070.StuntFor(c.Level), Crops070.SkillFor(c.Level),
            string.Join(", ", Crops070.WildScenesOf(c.Seed).Select(s => Link("scene", s, context.Scene(s)))),
        });
        return Table(["Crop", "Seed", "Level", "Botany Study", "Planting for 60%", "Grows wild in"], rows);
    }

    /// <summary>Work EXP of a gathered material or a crafted recipe, by its level.</summary>
    [GuideTable("gathering-work-exp")]
    private static string GatheringWorkExp(Context context, string args)
    {
        var skills = context.Rules.Skills;
        var levels = Enumerable.Range(1, 11);
        var g = GameplayData.For(context.Settings).Gathering;
        return Table(["Material level", "EXP on success", "EXP on failure"], levels.Select(l => new object?[] { l, skills.WorkExperienceAt(l), g.FailureExperience(skills.WorkExperienceAt(l)) }));
    }

    [GuideTable("gathering-stunts")]
    private static string GatheringStunts(Context context, string args) => EconStunts(context, EconGatherSkills);

    // ---------------------------------------------------------------- crafting

    private static readonly string[] EconCraftSkills = ["SKILL_FOUNDRY", "SKILL_SEWING", "SKILL_ALCHEMY", "SKILL_SHIPBUILDING", "SKILL_MINING", "SKILL_LUMBER"];

    /// <summary>The compose rules: SP, success, failure loss, tool wear, fine work bonus.</summary>
    [GuideTable("crafting-rules")]
    private static string CraftingRules(Context context, string args)
    {
        var r = RecipeBook.For(context.Settings).Rules;
        var rows = new List<object?[]>
        {
            new object?[] { "SP per compose", r.SpCost },
            new object?[] { "Success above the recipe's level", $"+{r.SuccessPerLevelPercent}% per skill level, at most {r.MaxSuccessPercent}%" },
            new object?[] { "Success of potions and ship parts", $"{string.Join(" / ", RecipeBook.For(context.Settings).All.Where(x => x.FlatSuccess).Select(x => x.SuccessPercent).Distinct())}% at every skill level" },
            new object?[] { "Materials lost on a failure", $"{r.FailureLossPercent}% of each" + string.Concat(r.FailureLossPercentBySkill.Select(p => $" ({context.Name(p.Key)}: {p.Value}%)")) },
            new object?[] { "The same for clothes and arms made only of shop goods", r.ShopMadeFailureLossPercent == 0 ? "nothing" : $"{r.ShopMadeFailureLossPercent}% of each" },
            new object?[] { "EXP on a failure", "a quarter of the recipe's work EXP" },
            new object?[] { "Tool wear per compose", $"{r.ToolWearPerCompose} durability" },
            new object?[] { "Crafts that need a tool", string.Join(", ", r.ToolSkills.Select(context.Name)) },
            new object?[] { "Skill levels per product level", r.LevelsPerProductLevel },
            new object?[] { "Fine work bonus", $"at least +{context.Rules.Economy.FineWork.Least} on every weapon, outfit and hat; more by chance, see Fine work" },
            new object?[] { "Success stunts", string.Join(", ", r.SuccessStunts.Select(p => $"{context.Name(p.Value)} ({context.Name(p.Key)}) +{r.SuccessStuntPercentPerLevel}% per level")) },
        };
        return Table(["Rule", "Value"], rows);
    }

    /// <summary>Fine work by the crafter's lead over the recipe: chance of more than +1 and the most possible, on a middle weapon of that level.</summary>
    [GuideTable("crafting-fine-work")]
    private static string CraftingFineWork(Context context, string args)
    {
        FineWorkRules fine = context.Rules.Economy.FineWork;
        int[] leads = [0, 5, 10, 20, 40];
        var weapons = RecipeBook.For(context.Settings).All.Where(r => r.Category == "SKILL_FOUNDRY" && Economy.ItemQuality.BonusStat(r.Name) == "AddAT").ToList();
        var rows = new[] { 1, 10, 30, 50, 70, 100 }.Select(level =>
        {
            int[] attacks = [.. weapons.Where(r => Math.Abs(r.SkillLevel - level) <= 3).Select(r => ItemCatalog.Number(r.Name, "AddAT")).Order()];
            int attack = attacks.Length == 0 ? 0 : attacks[attacks.Length / 2];
            return new object?[] { level, attack }.Concat(leads.Select(lead => (object?)(level + lead > BasicsSkillCap(context) ? "-" : $"{fine.Chance(level + lead, level)}%, +{fine.Most(attack, level + lead, level)}"))).ToArray();
        }).ToList();
        return Table(["Recipe level", "Attack of the piece", .. leads.Select(lead => lead == 0 ? "Your skill the same" : $"{lead} above")], rows);
    }

    /// <summary>Per crafting skill: recipes, levels, base success, how many need a drawing, tool.</summary>
    [GuideTable("crafting-skills")]
    private static string CraftingSkills(Context context, string args)
    {
        var book = RecipeBook.For(context.Settings);
        var rows = EconCraftSkills.Select(skill => (Skill: skill, List: book.All.Where(r => r.Category == skill).ToList()))
            .Where(s => s.List.Count > 0).Select(s => new object?[]
            {
                EconSkill(context, s.Skill), s.List.Count, EconRange(s.List.Select(r => r.SkillLevel)),
                string.Join(" / ", s.List.Select(r => r.SuccessPercent <= 0 ? "always" : r.SuccessPercent + "%").Distinct()),
                s.List.Count(r => r.Drawing.Length > 0),
                book.Rules.ToolSkills.Contains(s.Skill) ? "yes" : "no",
            });
        return Table(["Skill", "Recipes", "Recipe levels", "Base success", "Need a drawing", "Needs a tool"], rows);
    }

    /// <summary>The crafted bags and ship chests (args: Bag or ShipChest): skill, materials, slots.</summary>
    [GuideTable("bag-crafts")]
    private static string BagCrafts(Context context, string args)
    {
        var book = RecipeBook.For(context.Settings);
        var kind = Enum.Parse<SlotUnlockKind>(args.Trim());
        var rows = BagSpace.Unlocks.Where(unlock => unlock.Kind == kind).Select(unlock => (Unlock: unlock, Recipe: book.All.First(r => r.Name == unlock.Key)))
            .Select(x => new object?[]
            {
                EconItem(context, x.Unlock.Key), context.Name(x.Recipe.Category) + " " + x.Recipe.SkillLevel, "+" + x.Unlock.Slots,
                string.Join(", ", x.Recipe.Ingredients.Select(i => $"{i.Amount} {context.Name(i.Name)}")),
            });
        return Table(["Product", "Skill level", "Slots", "Materials"], rows);
    }

    /// <summary>Everything that opens slots in the three bag tabs.</summary>
    [GuideTable("bag-slots")]
    private static string BagSlotsTable(Context context, string args)
    {
        int at = ViewId.BagBaseSlots;
        var rows = new List<object?[]> { new object?[] { "Every character", at } };
        foreach (int level in BagSpace.Levels) rows.Add(["Profession level " + level, "+" + BagSpace.LevelSlots]);
        foreach (var unlock in BagSpace.Unlocks.Where(u => u.Kind == SlotUnlockKind.Bag)) rows.Add([EconItem(context, unlock.Key), "+" + unlock.Slots]);
        foreach (var quest in context.Quests.Quests.Where(q => q.BagSlots > 0).OrderBy(q => q.Id))
            rows.Add([Link("quest", quest.Id, context.Name(quest.Name)), "+" + quest.BagSlots]);
        rows.Add(["At most", ViewId.BagMaxSlots]);
        return Table(["Source", "Slots per tab"], rows);
    }

    [GuideTable("crafting-tools")]
    private static string CraftingTools(Context context, string args)
        => EconTools(context, "CraftSkill", "CraftLevelMax", ["SKILL_FOUNDRY", "SKILL_SHIPBUILDING", "SKILL_SEWING", "SKILL_ALCHEMY"]);

    /// <summary>Recipes of one skill (args: the skill key and optionally a band width, default 10): the first recipes of each
    /// band of levels, at most 3 a band; every recipe when the skill has 20 or fewer.</summary>
    [GuideTable("crafting-recipes")]
    private static string CraftingRecipes(Context context, string args)
    {
        string[] words = args.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string skill = words.Length > 0 ? words[0] : "SKILL_FOUNDRY";
        int band = words.Length > 1 && int.TryParse(words[1], out int b) && b > 0 ? b : 10;
        var book = RecipeBook.For(context.Settings);
        var list = book.All.Where(r => r.Category == skill).OrderBy(r => r.SkillLevel).ThenBy(r => context.Name(r.Name), StringComparer.Ordinal).ToList();
        if (list.Count > 20)
            list = list.GroupBy(r => (r.SkillLevel - 1) / band).SelectMany(g => g.Take(3)).ToList();
        var rows = list.Select(r => new object?[]
        {
            EconItem(context, r.Name), r.SkillLevel,
            string.Join(", ", r.Ingredients.Select(i => $"{i.Amount} {context.Name(i.Name)}")),
            r.Drawing.Length > 0 ? context.Name(r.Drawing) : "none",
            r.SuccessPercent <= 0 ? "always" : r.SuccessPercent + "%", r.Seconds,
        });
        return Table(["Product", "Skill level", "Materials", "Drawing", "Base success", "Seconds"], rows);
    }

    /// <summary>Drawing drops from sunk pirates: the target, the chance and how many drawings it can give.</summary>
    [GuideTable("crafting-drawing-drops")]
    private static string CraftingDrawingDrops(Context context, string args)
    {
        var drops = RecipeBook.For(context.Settings).DrawingDrops;
        var rank = drops.Where(d => d.Target.StartsWith("rank:", StringComparison.Ordinal))
            .OrderBy(d => int.TryParse(d.Target[5..], out int n) ? n : 0)
            .Select(d => new object?[] { $"Pirate of rank {d.Target[5..]}", $"{d.ChancePercent}%", d.Drawings.Count,
                string.Join(", ", d.Drawings.Take(3).Select(context.Name)) + (d.Drawings.Count > 3 ? ", ..." : "") });
        var named = drops.Where(d => d.Target.StartsWith("ship:", StringComparison.Ordinal)).OrderBy(d => d.Target, StringComparer.Ordinal)
            .Select(d => new object?[] { d.Target[5..], $"{d.ChancePercent}%", d.Drawings.Count,
                string.Join(", ", d.Drawings.Take(3).Select(context.Name)) + (d.Drawings.Count > 3 ? ", ..." : "") });
        return Table(["Sunk ship", "Chance", "Drawings", "For example"], rank.Concat(named));
    }

    /// <summary>Work EXP of a recipe by its skill level (success; a failure gives a quarter).</summary>
    [GuideTable("crafting-work-exp")]
    private static string CraftingWorkExp(Context context, string args)
    {
        var skills = context.Rules.Skills;
        int[] levels = [1, 5, 10, 11, 21, 31, 41, 51, 61, 71, 81, 91, 100];
        return Table(["Recipe level", "EXP on success", "EXP on failure"], levels.Select(l => new object?[] { l, skills.WorkExperienceAt(l), skills.WorkExperienceAt(l) / 4 }));
    }

    [GuideTable("crafting-stunts")]
    private static string CraftingStunts(Context context, string args)
        => EconStunts(context, ["SKILL_FOUNDRY", "SKILL_SEWING", "SKILL_ALCHEMY", "SKILL_SHIPBUILDING"]);
}
