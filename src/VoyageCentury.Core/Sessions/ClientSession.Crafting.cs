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
        new("Level", PropertyType.U16),   // [server]: the skill level the recipe needs, for the Compose window (UI-08)
    ]);

    public static readonly TableDefinition[] All = [MakingItem];
}

public sealed partial class ClientSession
{
    public const int RecipeView = 27;

    private bool _recipeViewOpen;
    private bool _recipeShown;
    private RecipeDefinition? _craftJob;
    private int _craftSerial; // which piece the running timer belongs to: one broken off never ends the next

    private RecipeBook Recipes => RecipeBook.For(Context.Settings);

    public void SendRecipes()
    {
        List<object[]> rows = Recipes.All.Where(KnowsRecipe).Select(recipe => new object[] { recipe.Name, recipe.Category, (ushort)Math.Max(1, recipe.SkillLevel) }).ToList();
        if (rows.Count > 0) Send(TablePackets.Rows(CraftingTables.MakingItem, rows), "(recipes)");
    }

    /// <summary>A recipe shows in the Compose window once its drawing is learned (or when it has none).</summary>
    public bool KnowsRecipe(RecipeDefinition recipe)
        => !Recipes.Rules.DrawingsRequired || recipe.KnownWith(Character.Drawings);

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

    /// <summary>The hammer: a craft tool held in the weapon hand. The vessel and the sewing kit go to the badge slot.</summary>
    public static bool HandCraftTool(string name) => CraftTool(name) && ItemCatalog.Text(name, "WearProp") == "LeftHand";

    /// <summary>ActionSet with a hammer in hand: the two-handed tool stance of pickaxe and hoe [BBO live, 86 of 86 sightings].</summary>
    public const int HammerStance = 3;

    /// <summary>Highest product level the craft tool reaches (CraftLevelMax; 0 = any): Inferior 3, plain 7, High-level 10.</summary>
    public static int CraftToolCap(string tool) => ItemCatalog.Number(tool, "CraftLevelMax");

    /// <summary>The worn craft tool for this recipe's skill, not worn out, best tier first; (0, null) when none.</summary>
    private (int Slot, ItemStack? Tool) WornCraftTool(string skill)
    {
        if (Character.Bags == null || !Character.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)) return (0, null);
        KeyValuePair<int, ItemStack> best = worn
            .Where(pair => RecipeBook.Serves(pair.Value.Name, skill))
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
            // Refused before anything is taken: the drawing stays in the bag (one learn per character).
            SystemMessage($"You already know the {ItemLabel(item.Name)}.", SystemMessageKind.Prompt);
            return true;
        }
        if (skill.Length > 0 && SkillLevel(skill) <= 0)
        {
            SystemMessage($"You must learn {Context.Data.NameOf(skill)} before you can study this drawing.", SystemMessageKind.Prompt);
            return true;
        }
        Character.Drawings.Add(item.Name);
        string made = string.Join(", ", taught.Select(recipe => ItemLabel(recipe.Name)));
        // Said while the drawing is still in the bag: the client's notice box takes the picture of the article in [brackets] from there.
        SystemMessage($"You have learned the [{ItemLabel(item.Name)}]: {made}.", SystemMessageKind.Gain);
        TakeFromBag(index, 1, "(drawing learned)");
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
        int serial = ++_craftSerial;
        _craftSubstitute = substitute;
        int milliseconds = CraftTime(recipe);
        PutPickDown(milliseconds);
        Send(ChatPackets.Script(0, $"MakingItemTimer {milliseconds}"), "(crafting timer)");
        Log.Info(Tag, $"{Name} starts making {recipe.Name}{(substitute ? " (higher materials allowed)" : "")}");
        _ = Task.Run(async () =>
        {
            await GameClock.Delay(milliseconds);
            lock (Context.World.Sync) if (serial == _craftSerial) FinishCraft(recipe);
        });
    }

    private bool _craftSubstitute;
    private long _strokeHeldUntil; // when the piece in hand ends, if a gathering stroke waits behind it; 0: none does

    /// <summary>
    /// Making something ends his gathering at once, whether he still stands at the vein or has stepped away in the middle of a stroke.
    /// A stroke pays when it begins, so what was left of it is not forgiven: that rest waits until the piece is done, and gathering
    /// and making together take as long as one after the other [server].
    /// </summary>
    private void PutPickDown(int milliseconds)
    {
        StopAutoGather();
        long now = GameClock.TickCount64;
        _strokeHeldUntil = 0;
        if (now >= _nextGatherAt) return;
        _nextGatherAt += milliseconds;
        _strokeHeldUntil = now + milliseconds;
    }

    /// <summary>The piece was broken off early: the waiting rest of the stroke runs from now, so nobody gathers slower for it.</summary>
    private void ReleaseHeldStroke()
    {
        if (_strokeHeldUntil > 0) _nextGatherAt -= Math.Max(0, _strokeHeldUntil - GameClock.TickCount64);
        _strokeHeldUntil = 0;
    }

    /// <summary>
    /// Why nothing can be made now, whatever the recipe: he is down, fights, trades or walks (owner, round 1229, CRAFT-01). Null when
    /// his hands are free. Gathering does not refuse, it ends (PutPickDown). A ship under sail does not count: her crew sails her.
    /// 0.70 names no such rule [server].
    /// </summary>
    private (string Code, string Words)? OtherWork()
    {
        if (Hp <= 0 || AwaitingReturn) return ("dead", "You cannot make anything while you are down.");
        if (HandsFull || _autoAttack != null || _autoAttackPlayer != null || DuelPartner != null) return ("fight", "You cannot make anything during a fight.");
        if (Trading || StallOpen) return ("busy", "You cannot make anything while you trade.");
        return !AtSea && (RouteLegsLeft > 0 || Mover is { SecondsLeft: > 0f }) ? ("busy", "Stand still to make something.") : null;
    }

    /// <summary>
    /// He begins something else, or is hit: the piece in hand is put aside. Materials, SP and the tool's wear are only taken when a
    /// piece is finished, so nothing is lost.
    /// </summary>
    internal void BreakOffCraft(string code = "busy")
    {
        if (_craftJob is not { } recipe) return;
        _craftJob = null;
        _craftSerial++;
        ReleaseHeldStroke();
        if (_closed || !InWorld) return;
        Send(ChatPackets.Script(0, "MakingItemTimer 0"), "(crafting broken off)");
        // the 2007 window waits for a result; the Workshop is told the reason instead
        if (_workshop) TellWorkshop($"scCraftEnd {code}");
        else Send(ChatPackets.Script(0, $"MakingItemFailed {ProductLabel(recipe.Name)}"), "(crafting broken off)");
        SystemMessage("You break off your work. No material is lost.");
        Log.Info(Tag, $"{Name} breaks off making {recipe.Name}");
    }

    private void FinishCraft(RecipeDefinition recipe)
    {
        if (_craftJob != recipe) return;
        _craftJob = null;
        ReleaseHeldStroke();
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
        int loss = success ? 100 : CraftLoss(recipe);
        long experience = CraftExperience(recipe, success);
        TellWorkshop($"scCraftExp {experience}");
        foreach ((string item, int amount) in plan) TakeForWork(item, amount * loss / 100, "(crafting material)");
        if (rules.SpCost > 0) SetSp(Sp - rules.SpCost);
        if (Recipes.NeedsTool(recipe) && WornCraftTool(recipe.Category) is { Tool: { } tool, Slot: var toolSlot })
            WearDown(toolSlot, tool, rules.ToolWearPerCompose);
        if (!success)
        {
            Send(ChatPackets.Script(0, $"MakingItemFailed {ProductLabel(recipe.Name)}"), "(crafting failed)");
            SystemMessage(loss >= 100 ? "The work failed and the materials are lost." : loss == 0 ? "The work failed, but the materials are still good." : "The work failed and part of the materials is spoiled.");
            Deed("fumble");
            GainSkillExperience(recipe.Category, experience);
            if (_recipeShown) SendRecipeNeeds(recipe);
            Save();
            Log.Info(Tag, $"{Name} fails to make {recipe.Name}");
            return;
        }
        ItemStack product = CraftProduct(recipe);
        product.Bonus = CraftBonus(recipe);
        CraftStore(product);
        Deed("craft");
        AchievementMeasures.Sewn(Character, PackBook, recipe.Name);
        if (product.Bonus?.Values.Any(points => points > Rule.Economy.FineWork.Least) == true) Deed("fine");
        Send(ChatPackets.Script(0, $"MakingItemOK {ProductLabel(recipe.Name)}"), "(crafting done)");
        AnnounceGain(recipe.Name, product.Amount);
        if (product.Bonus != null)
            SystemMessage($"Fine work: {string.Join(", ", product.Bonus.Select(pair => $"{(pair.Key == "AddAT" ? "attack" : "defence")} +{pair.Value}"))}.", SystemMessageKind.Gain);
        GainSkillExperience(recipe.Category, experience);
        if (_recipeShown) SendRecipeNeeds(recipe);
        Save();
        Log.Info(Tag, $"{Name} makes {recipe.Amount} x {recipe.Name}");
    }

    /// <summary>
    /// The bonus a crafted weapon (AddAT), outfit or hat (AddDF) carries: at least one point, by the crafter's lead over the
    /// recipe perhaps more (FineWorkRules). Null when the product is no gear.
    /// </summary>
    private Dictionary<string, int>? CraftBonus(RecipeDefinition recipe)
    {
        // the rule lives in Economy.ItemQuality so the population's crafting bots roll the same bonus
        return Economy.ItemQuality.RollCraftBonus(Rule.Economy.FineWork, recipe.Name, SkillLevel(recipe.Category), recipe.SkillLevel, Random.Shared);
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
        (string code, string words, SystemMessageKind? kind) = CraftRefusal(recipe, substitute);
        if (code.Length == 0) return true;
        if (kind is { } shown) SystemMessage(words, shown);
        else SystemMessage(words);
        TellWorkshop($"scCraftEnd {code}");
        return false;
    }

    /// <summary>Why this cannot be made now: a code for the Workshop window and the words for the player; empty when it can.</summary>
    private (string Code, string Words, SystemMessageKind? Kind) CraftRefusal(RecipeDefinition recipe, bool substitute)
    {
        if (OtherWork() is { } other) return (other.Code, other.Words, SystemMessageKind.Prompt);
        RecipeRules rules = Recipes.Rules;
        if (recipe.Category.Length > 0 && SkillLevel(recipe.Category) < recipe.SkillLevel)
        {
            return ("skill", $"Composition requires Skill Level {recipe.SkillLevel}. Have not learned the required Skill.", null);
        }
        if (!KnowsRecipe(recipe))
        {
            return ("drawing", $"You have not learned the {ItemLabel(recipe.Drawing)} yet. The Codex (Ctrl+G) shows where to find it.", SystemMessageKind.Prompt);
        }
        if (Recipes.NeedsTool(recipe))
        {
            (_, ItemStack? tool) = WornCraftTool(recipe.Category);
            if (tool == null)
            {
                return ("tool", Rule.Skills.GrantedTools.TryGetValue(recipe.Category, out string? own) && !HandCraftTool(own)
                    ? $"You need your craft tool ({ToolNameFor(recipe.Category)} or better) in the badge slot to compose this."
                    : $"You need your craft tool ({ToolNameFor(recipe.Category)} or better) in your hand to compose this.", SystemMessageKind.Prompt);
            }
            int level = Recipes.ProductLevel(recipe);
            if (CraftToolCap(tool.Name) is > 0 and int cap && cap < level)
            {
                return ("weak", $"Your {ItemLabel(tool.Name)} is not good enough for a level {level} article: use a better tool.", SystemMessageKind.Prompt);
            }
        }
        if (rules.SpCost > 0 && Sp < rules.SpCost)
        {
            return ("sp", "You do not have enough SP to compose.", SystemMessageKind.Prompt);
        }
        var plan = MaterialPlan(recipe, substitute);
        if (plan == null)
        {
            RecipeIngredient missing = recipe.Ingredients.First(ingredient => CraftCarried(ingredient.Name) < ingredient.Amount);
            int lack = missing.Amount - CraftCarried(missing.Name);
            // ru-forum 2007-07: "There is not enough resourses to compose [level 2 timber]: need level 2[log] 3, but there is a lack of 3."
            return ("material", $"There are not enough resources to compose [{ItemLabel(recipe.Name)}]: need [{ItemLabel(missing.Name)}] {missing.Amount}, but there is a lack of {lack}.", null);
        }
        // The product goes to its own page (gear: the Equipment page, never the Item page); only slots freed on that page
        // by the materials used up can make room for it. Checked before anything is consumed (and again when the work ends).
        int target = Unstackable(recipe.Name) ? ViewId.BagEquip : StackView(recipe.Name);
        int freed = plan.Count(part => StackView(part.Item) == target && BagCount(part.Item) == part.Amount
            && OwnSlots(target)!.Values.Any(stack => stack.Name == part.Item));
        bool room = Unstackable(recipe.Name) ? GearRoom() + freed >= Math.Max(1, recipe.Amount)
            : HasRoomFor(recipe.Name) || freed > 0;
        return room ? ("", "", null) : ("bag", PackageFull, SystemMessageKind.Prompt);
    }

    /// <summary>The lowest craft tool of a skill (for the "need a tool" prompt).</summary>
    private string ToolNameFor(string skill)
        => Rule.Skills.GrantedTools.TryGetValue(skill, out string? tool) ? ItemLabel(tool) : "tool";

    /// <summary>Recipe success: SuccessPercent at the required level plus the recipe rules' bonus a level above (none for potions and ship parts), plus the craft's
    /// success stunt (Optimize refine / Optimized Manufacture) at RecipeRules.SuccessStuntPercentPerLevel a level.</summary>
    public int CraftChance(RecipeDefinition recipe)
    {
        int stunt = Recipes.Rules.SuccessStunts.TryGetValue(recipe.Category, out string? key) ? UniqueSkillLevel(key) : 0;
        int knowledge = KnowsGathering(recipe.Category) ? Recipes.Rules.KnowledgeSuccessPercent : 0;
        return Math.Min(100, Recipes.Chance(recipe, SkillLevel(recipe.Category), stunt) + knowledge);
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

    /// <summary>The bag, and beside the ship its hold (the catch, ClientSession.FishHold): the recipe window's shortage reads the same.</summary>
    private int CraftCarried(string name) => WorkCount(name);

    private ItemStack CraftProduct(RecipeDefinition recipe) => new()
    {
        Name = recipe.Name,
        // the article's own picture first: a recipe's Photo can be older than the catalogue's (SHIP-13: rams came out with the
        // cannon picture)
        Photo = Context.Data.PhotoOf(recipe.Name) is not 0 and int photo ? photo : recipe.Photo,
        Amount = Math.Max(1, recipe.Amount),
    };

    private void CraftStore(ItemStack product)
        => ReceiveIntoBag(product.Name, product.Photo, product.Amount, "(crafted item)", product);

    /// <summary>
    /// The level shown with a recipe's material: the article's own, as its tooltip says. RecipeIngredient.Level is its place on
    /// the ladder of all crops, ores, logs ... (Pure White Lotus: 323), which stands in only for an article without a level.
    /// 0 (nothing shown) when the name says another level than the ladder: "Level 5 log" is the ladder's 6th.
    /// </summary>
    public static int NeedLevel(RecipeIngredient ingredient, Func<string, string> nameOf)
    {
        int own = ItemCatalog.Number(ingredient.Name, "Level", ingredient.Level);
        return own != ingredient.Level && nameOf(ingredient.Name).TrimStart().StartsWith("Level", StringComparison.OrdinalIgnoreCase) ? 0 : own;
    }

    private void SendRecipeNeeds(RecipeDefinition recipe)
    {
        // MIRes tokens fill formatstring.ini [compose_condition1] "Need${0}Level${1}${2}(lack${3})" verbatim, split at plain
        // spaces [RE]: the material goes as its display name with 0x03 (the English client's shown space) for spaces.
        IEnumerable<string> needs = recipe.Ingredients.Select(ingredient =>
            $"{NeedLevel(ingredient, Context.Data.NameOf)} {ingredient.Amount} {MaterialLabel(ingredient.Name, NeedLevel(ingredient, Context.Data.NameOf))} {Math.Max(0, ingredient.Amount - CraftCarried(ingredient.Name))}");
        Send(ChatPackets.Script(0, ("MIRes " + string.Join(' ', needs)).TrimEnd()), "(recipe materials)");
    }
}
