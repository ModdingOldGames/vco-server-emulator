using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public static class CraftingTables
{
    public static readonly TableDefinition MakingItem = new(15, "MakingItem",
    [
        new("Name", PropertyType.String),
        new("Kind", PropertyType.String),
    ]);

    public static readonly TableDefinition[] All = [MakingItem];
}

public sealed partial class ClientSession
{
    public const int RecipeView = 27;

    private bool _recipeViewOpen;
    private bool _recipeShown;
    private RecipeDefinition? _craftJob;

    private RecipeBook Recipes => RecipeBook.For(Context.Settings);

    public void SendRecipes()
    {
        List<object[]> rows = Recipes.All.Where(KnowsRecipe).Select(recipe => new object[] { recipe.Name, recipe.Category }).ToList();
        if (rows.Count > 0) Send(TablePackets.Rows(CraftingTables.MakingItem, rows), "(recipes)");
    }

    /// <summary>A recipe shows in the Compose window once its drawing is learned (or when it has none).</summary>
    public bool KnowsRecipe(RecipeDefinition recipe)
        => !Recipes.Rules.DrawingsRequired || recipe.Drawing.Length == 0 || Character.Drawings.Contains(recipe.Drawing);

    /// <summary>
    /// The MakingItem table again, from its 0x22 on: the Compose window (UILogic_Main dlgCompose) caches the table when the
    /// table manager announces "MakingItem" and cannot open while it has none [RE]. A production skill learnt in the session
    /// gets the table re-announced right away, so the new Compose icons work without a relog.
    /// </summary>
    public void ResendRecipes()
    {
        Send(TablePackets.Clear(CraftingTables.MakingItem), "(clear MakingItem)");
        Send(LoginPackets.TableCreate(CraftingTables.MakingItem), "(MakingItem table)");
        SendRecipes();
    }

    /// <summary>A craft tool (hammer, sewing kit, vessel): CraftSkill in its item properties names the craft it serves.</summary>
    public static bool CraftTool(string name) => ItemCatalog.Text(name, "CraftSkill").Length > 0;

    /// <summary>Highest product level the craft tool reaches (CraftLevelMax; 0 = any): Inferior 3, plain 7, High-level 10.</summary>
    public static int CraftToolCap(string tool) => ItemCatalog.Number(tool, "CraftLevelMax");

    /// <summary>The worn craft tool for this recipe's skill, not worn out, best tier first; (0, null) when none.</summary>
    private (int Slot, ItemStack? Tool) WornCraftTool(string skill)
    {
        if (Character.Bags == null || !Character.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)) return (0, null);
        KeyValuePair<int, ItemStack> best = worn
            .Where(pair => ItemCatalog.Text(pair.Value.Name, "CraftSkill") == skill)
            .Where(pair => DurabilityMax(pair.Value.Name) <= 0 || Durability(pair.Value) > WearFloor(pair.Value.Name))
            .OrderByDescending(pair => CraftToolCap(pair.Value.Name) is 0 ? int.MaxValue : CraftToolCap(pair.Value.Name))
            .FirstOrDefault();
        return (best.Key, best.Value);
    }

    /// <summary>
    /// Right-click on a drawing or recipe book in the bag: its recipes join the Compose window and the article is used up
    /// (RU forum 2007-07: "right-click the recipe in the bag" [medium]; consumed [estimate]). A drawing of a craft not learned yet
    /// is refused, so it is not wasted.
    /// </summary>
    public bool TryLearnDrawing(int index, ItemStack item)
    {
        if (!Recipes.IsDrawing(item.Name)) return false;
        List<RecipeDefinition> taught = Recipes.TaughtBy(item.Name).ToList();
        string skill = taught.Select(recipe => recipe.Category).FirstOrDefault() ?? "";
        if (Character.Drawings.Contains(item.Name))
        {
            SystemMessage("You have already learned this drawing.", SystemMessageKind.Prompt);
            return true;
        }
        if (skill.Length > 0 && SkillLevel(skill) <= 0)
        {
            SystemMessage($"You must learn {Context.Data.NameOf(skill)} before you can study this drawing.", SystemMessageKind.Prompt);
            return true;
        }
        Character.Drawings.Add(item.Name);
        TakeFromBag(index, 1, "(drawing learned)");
        string made = string.Join(", ", taught.Select(recipe => ItemLabel(recipe.Name)));
        SystemMessage($"You have learned the {ItemLabel(item.Name)}: {made}.", SystemMessageKind.Gain);
        ResendRecipes();
        Save();
        return true;
    }

    public void QueryRecipe(string name)
    {
        if (!_recipeViewOpen)
        {
            _recipeViewOpen = true;
            Send(ViewPackets.Create(RecipeView, 1), "(recipe view)");
        }
        if (_recipeShown)
        {
            _recipeShown = false;
            Send(ViewPackets.RemoveItem(RecipeView, 1), "(recipe cleared)");
        }
        if (name.Length == 0) return;
        if (!Recipes.ByName.TryGetValue(name, out RecipeDefinition? recipe))
        {
            SystemMessage("Nobody here knows how to make that.");
            return;
        }
        _recipeShown = true;
        Send(ViewPackets.AddItem(RecipeView, 1, ItemProperties(CraftProduct(recipe), 1)), $"(recipe {recipe.Name})");
        SendRecipeNeeds(recipe);
    }

    /// <summary>
    /// "MakingItem &lt;item&gt;" from the Compose window's OK button; "MakingItem &lt;item&gt; 1" when its "replace with high level
    /// materials" box is ticked (UILogic_Main "MakingItem %s 1" / "MakingItem %s", dlgCompose cbxRecover [RE]).
    /// </summary>
    public void Craft(string name, bool substitute = false)
    {
        if (!Recipes.ByName.TryGetValue(name, out RecipeDefinition? recipe))
        {
            SystemMessage("Nobody here knows how to make that.");
            return;
        }
        if (_craftJob != null)
        {
            SystemMessage("You are already making something.");
            return;
        }
        if (!CraftPossible(recipe, substitute)) return;
        _craftJob = recipe;
        _craftSubstitute = substitute;
        int milliseconds = Math.Max(1, recipe.Seconds) * 1000;
        Send(ChatPackets.Script(0, $"MakingItemTimer {milliseconds}"), "(crafting timer)");
        Log.Info(Tag, $"{Name} starts making {recipe.Name}{(substitute ? " (higher materials allowed)" : "")}");
        _ = Task.Run(async () =>
        {
            await Task.Delay(milliseconds);
            lock (Context.World.Sync) FinishCraft(recipe);
        });
    }

    private bool _craftSubstitute;

    private void FinishCraft(RecipeDefinition recipe)
    {
        if (_craftJob != recipe) return;
        _craftJob = null;
        if (_closed || !InWorld) return;
        Send(ChatPackets.Script(0, "MakingItemTimer 0"), "(crafting timer done)");
        List<(string Item, int Amount)>? plan = CraftPossible(recipe, _craftSubstitute) ? MaterialPlan(recipe, _craftSubstitute) : null;
        if (plan == null)
        {
            Send(ChatPackets.Script(0, $"MakingItemFailed {ProductLabel(recipe.Name)}"), "(crafting failed)");
            return;
        }
        RecipeRules rules = Recipes.Rules;
        bool success = CraftSucceeds(recipe);
        int loss = success ? 100 : Recipes.FailureLossPercent(recipe);
        foreach ((string item, int amount) in plan)
        {
            int needed = amount * loss / 100;
            foreach (int slot in Items.Where(pair => pair.Value.Name == item).Select(pair => pair.Key).Order().ToList())
            {
                if (needed <= 0) break;
                int used = Math.Min(needed, Items[slot].Amount);
                TakeFromBag(slot, used, "(crafting material)");
                needed -= used;
            }
        }
        if (rules.SpCost > 0) SetSp(Sp - rules.SpCost);
        if (Recipes.NeedsTool(recipe) && WornCraftTool(recipe.Category) is { Tool: { } tool, Slot: var toolSlot })
            WearDown(toolSlot, tool, rules.ToolWearPerCompose);
        if (!success)
        {
            Send(ChatPackets.Script(0, $"MakingItemFailed {ProductLabel(recipe.Name)}"), "(crafting failed)");
            SystemMessage(loss >= 100 ? "The work failed and the materials are lost." : "The work failed and part of the materials is spoiled.");
            GainSkillExperience(recipe.Category, Rule.Skills.WorkExperienceAt(Math.Max(1, recipe.SkillLevel)) / 4);
            if (_recipeShown) SendRecipeNeeds(recipe);
            Save();
            Log.Info(Tag, $"{Name} fails to make {recipe.Name}");
            return;
        }
        ItemStack product = CraftProduct(recipe);
        product.Bonus = CraftBonus(recipe);
        CraftStore(product);
        Send(ChatPackets.Script(0, $"MakingItemOK {ProductLabel(recipe.Name)}"), "(crafting done)");
        AnnounceGain(recipe.Name, product.Amount);
        if (product.Bonus != null)
            SystemMessage($"Fine work: {string.Join(", ", product.Bonus.Select(pair => $"{(pair.Key == "AddAT" ? "attack" : "defence")} +{pair.Value}"))}.", SystemMessageKind.Gain);
        GainSkillExperience(recipe.Category, Rule.Skills.WorkExperienceAt(Math.Max(1, recipe.SkillLevel)));
        if (_recipeShown) SendRecipeNeeds(recipe);
        Save();
        Log.Info(Tag, $"{Name} makes {recipe.Amount} x {recipe.Name}");
    }

    /// <summary>
    /// The bonus a crafted weapon (AddAT), outfit or hat (AddDF) may carry: up to one point per RecipeRules.BonusLevelsPerPoint
    /// skill levels above the recipe's, rolled evenly from 0, capped at BonusMax [low-medium source, estimated step]. Null when
    /// none rolled or the product is no gear.
    /// </summary>
    private Dictionary<string, int>? CraftBonus(RecipeDefinition recipe)
    {
        // the rule lives in Economy.ItemQuality so the population's crafting bots roll the same bonus
        return Economy.ItemQuality.RollCraftBonus(Recipes.Rules, recipe.Name, SkillLevel(recipe.Category), recipe.SkillLevel, Random.Shared);
    }

    /// <summary>
    /// What a compose takes: each ingredient from the article itself, and with &lt;paramref name="substitute"/&gt; the shortfall from
    /// the same family's higher levels, nearest first (makingitem.ini "or other metals of higher level"). Null when short.
    /// </summary>
    private List<(string Item, int Amount)>? MaterialPlan(RecipeDefinition recipe, bool substitute)
    {
        var taken = new Dictionary<string, int>();
        foreach (RecipeIngredient ingredient in recipe.Ingredients)
        {
            int needed = ingredient.Amount;
            IEnumerable<string> sources = substitute ? Recipes.HigherMaterials(ingredient.Name).Prepend(ingredient.Name) : [ingredient.Name];
            foreach (string source in sources)
            {
                if (needed <= 0) break;
                int free = CraftCarried(source) - taken.GetValueOrDefault(source);
                int used = Math.Min(needed, Math.Max(0, free));
                if (used <= 0) continue;
                taken[source] = taken.GetValueOrDefault(source) + used;
                needed -= used;
            }
            if (needed > 0) return null;
        }
        return taken.Select(pair => (pair.Key, pair.Value)).ToList();
    }

    private bool CraftPossible(RecipeDefinition recipe, bool substitute = false)
    {
        RecipeRules rules = Recipes.Rules;
        if (recipe.Category.Length > 0 && SkillLevel(recipe.Category) < recipe.SkillLevel)
        {
            SystemMessage($"Composition requires Skill Level {recipe.SkillLevel}. Have not learned the required Skill.");
            return false;
        }
        if (!KnowsRecipe(recipe))
        {
            SystemMessage($"You have not learned the {ItemLabel(recipe.Drawing)} yet.", SystemMessageKind.Prompt);
            return false;
        }
        if (Recipes.NeedsTool(recipe))
        {
            (_, ItemStack? tool) = WornCraftTool(recipe.Category);
            if (tool == null)
            {
                SystemMessage($"You need your craft tool ({ToolNameFor(recipe.Category)} or better) in your hand to compose this.", SystemMessageKind.Prompt);
                return false;
            }
            int level = Recipes.ProductLevel(recipe);
            if (CraftToolCap(tool.Name) is > 0 and int cap && cap < level)
            {
                SystemMessage($"Your {ItemLabel(tool.Name)} is not good enough for a level {level} article: use a better tool.", SystemMessageKind.Prompt);
                return false;
            }
        }
        if (rules.SpCost > 0 && Sp < rules.SpCost)
        {
            SystemMessage("You do not have enough SP to compose.", SystemMessageKind.Prompt);
            return false;
        }
        if (MaterialPlan(recipe, substitute) == null)
        {
            RecipeIngredient missing = recipe.Ingredients.First(ingredient => CraftCarried(ingredient.Name) < ingredient.Amount);
            int lack = missing.Amount - CraftCarried(missing.Name);
            // ru-forum 2007-07: "There is not enough resourses to compose [level 2 timber]: need level 2[log] 3, but there is a lack of 3."
            SystemMessage($"There are not enough resources to compose [{ItemLabel(recipe.Name)}]: need [{ItemLabel(missing.Name)}] {missing.Amount}, but there is a lack of {lack}.");
            return false;
        }
        bool room = Unstackable(recipe.Name)
            ? GearRoom() > 0 || recipe.Ingredients.Any(ingredient => CraftCarried(ingredient.Name) == ingredient.Amount)
            : Items.Count < ViewId.BagSlots || Items.Values.Any(item => item.Name == recipe.Name)
                || recipe.Ingredients.Any(ingredient => CraftCarried(ingredient.Name) == ingredient.Amount);
        if (!room) SystemMessage("Your bag is full.");
        return room;
    }

    /// <summary>The lowest craft tool of a skill (for the "need a tool" prompt).</summary>
    private string ToolNameFor(string skill)
        => Rule.Skills.GrantedTools.TryGetValue(skill, out string? tool) ? ItemLabel(tool) : "tool";

    /// <summary>Recipe success: SuccessPercent at the required level plus the recipe rules' bonus a level above, plus the craft's
    /// success stunt (Optimize refine / Optimized Manufacture) at RecipeRules.SuccessStuntPercentPerLevel a level.</summary>
    public int CraftChance(RecipeDefinition recipe)
    {
        int stunt = Recipes.Rules.SuccessStunts.TryGetValue(recipe.Category, out string? key) ? UniqueSkillLevel(key) : 0;
        return Recipes.Chance(recipe, SkillLevel(recipe.Category), stunt);
    }

    private bool CraftSucceeds(RecipeDefinition recipe) => CombatRules.Chance(CraftChance(recipe));

    /// <summary>A material's display name as one MIRes token: "\u0003Linen" (leading shown space after "Level 1").</summary>
    public string MaterialLabel(string name) => MaterialLabel(name, 0);

    /// <summary>
    /// As above; a name that already starts with the "Level N" the format prints is shortened, so "Level 1 Cloth" does not show
    /// as "Need 1 Level 1 Level 1 Cloth" (audit 3).
    /// </summary>
    public string MaterialLabel(string name, int level)
    {
        string shown = Context.Data.NameOf(name).Trim();
        string prefix = $"Level {level} ";
        if (level > 0 && shown.Length > prefix.Length && shown.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) shown = shown[prefix.Length..];
        return "\u0003" + shown.Replace(' ', '\u0003');
    }

    /// <summary>
    /// The product as the one token of MakingItemOK / MakingItemFailed. The beta prints that token verbatim in its result box
    /// ("&lt;token&gt; Assembly succeed!"; audit 3 saw "IDName00003858 Assembly succeed!"), so it goes as the display name with
    /// 0x03 for the spaces, as MIRes does.
    /// </summary>
    public string ProductLabel(string name) => Context.Data.NameOf(name).Trim().Replace(' ', '\u0003');

    private int CraftCarried(string name) => Items.Values.Where(item => item.Name == name).Sum(item => item.Amount);

    private ItemStack CraftProduct(RecipeDefinition recipe) => new()
    {
        Name = recipe.Name,
        Photo = recipe.Photo != 0 ? recipe.Photo : Context.Data.PhotoOf(recipe.Name),
        Amount = Math.Max(1, recipe.Amount),
    };

    private void CraftStore(ItemStack product)
    {
        // Gear never stacks: the product goes to the equipment tab ("the product appears in the equipment bag", vc.woniu.com
        // cjwt [medium]), else the item tab, one copy per slot, with its own bonus.
        if (Unstackable(product.Name))
        {
            for (int i = 0; i < product.Amount; i++)
            {
                int view = FreeSlot(Bags[ViewId.BagEquip], ViewId.BagSlots) != 0 ? ViewId.BagEquip : ViewId.BagItems;
                Dictionary<int, ItemStack> slots = OwnSlots(view)!;
                int free = FreeSlot(slots, ViewId.BagSlots);
                if (free == 0) return;
                slots[free] = new ItemStack { Name = product.Name, Photo = product.Photo, Amount = 1, Bonus = product.Bonus };
                Send(ViewPackets.AddItem(view, free, ItemProperties(slots[free], free)), "(crafted item)");
            }
            return;
        }
        foreach ((int used, ItemStack stack) in Items)
        {
            if (stack.Name != product.Name) continue;
            stack.Amount += product.Amount;
            Send(ViewPackets.UpdateItem(ViewId.BagItems, used, new PropertyBag { ["Amount"] = stack.Amount }), "(crafted item)");
            return;
        }
        int slot = FreeSlot(Items, ViewId.BagSlots);
        if (slot == 0) return;
        Items[slot] = product;
        Send(ViewPackets.AddItem(ViewId.BagItems, slot, ItemProperties(product, slot)), "(crafted item)");
    }

    private void SendRecipeNeeds(RecipeDefinition recipe)
    {
        // MIRes tokens fill formatstring.ini [compose_condition1] "Need${0}Level${1}${2}(lack${3})" verbatim, split at plain
        // spaces [RE]: the material goes as its display name with 0x03 (the English client's shown space) for spaces.
        IEnumerable<string> needs = recipe.Ingredients.Select(ingredient =>
            $"{ingredient.Level} {ingredient.Amount} {MaterialLabel(ingredient.Name, ingredient.Level)} {Math.Max(0, ingredient.Amount - CraftCarried(ingredient.Name))}");
        Send(ChatPackets.Script(0, ("MIRes " + string.Join(' ', needs)).TrimEnd()), "(recipe materials)");
    }
}
