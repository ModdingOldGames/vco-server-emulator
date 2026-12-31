using System.Text.Json;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Data.Codex;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// What the Workshop window (OpenVCO client, docs/design/crafting-window.md) asks for. It changes nothing about crafting: every
/// number comes from the function the craft itself uses (CraftChance, CraftExperience, CraftLoss, CraftTime, CraftRefusal).
/// "Workshop" answers "List": every recipe of the game with its materials and the higher materials that may stand in, once per
/// login. "Workshop &lt;item&gt;" answers "Recipe": that recipe for this character, here and now. Replies are JSON in base64 pieces
/// as the Codex sends them: "Workshop &lt;List|Recipe&gt; &lt;offset&gt; &lt;length&gt; &lt;piece&gt;". Once asked, the server also says
/// "scCraftExp &lt;amount&gt;" before each result and "scCraftEnd &lt;reason&gt;" when a condition is missing; the original client never
/// asks and never hears either.
/// </summary>
public sealed partial class ClientSession
{
    public const string WorkshopCommand = "Workshop";

    private bool _workshop;

    private sealed record WorkshopRow(string K, string S, int L, int P, string G, string[] M, int[] N);
    private sealed record WorkshopHigher(string K, string[] H);
    private sealed record WorkshopList(WorkshopRow[] Recipes, WorkshopHigher[] Higher);
    private sealed record WorkshopMaterial(string K, int N, int P, int Store, string Skill, int Level, List<WorkshopSource> From);
    private sealed record WorkshopRecipe(string K, string S, int L, int P, int Have, int Chance, long Exp, long FailExp, int Ms, int Sp, int Loss, bool Known,
        string Drawing, List<WorkshopSource> From, string Tool, string ToolName, string Refusal, bool Busy, bool Soon, WorkshopMaterial[] Materials,
        int Fine, int FineMost); // weapons, outfits and hats: chance in percent of more than +1, and the most possible (0 = the article has no such points)

    public void ShowWorkshop()
    {
        _workshop = true;
        WorkshopRow[] rows = Recipes.All.Select(r => new WorkshopRow(r.Name, r.Category, r.SkillLevel, CraftProduct(r).Photo, WorkshopGroup(r),
            r.Ingredients.Select(i => i.Name).ToArray(), r.Ingredients.Select(i => i.Amount).ToArray())).ToArray();
        WorkshopHigher[] higher = Recipes.All.SelectMany(r => r.Ingredients).Select(i => i.Name).Distinct()
            .Select(name => new WorkshopHigher(name, Recipes.HigherMaterials(name).ToArray())).Where(h => h.H.Length > 0).ToArray();
        SendWorkshop("List", new WorkshopList(rows, higher));
    }

    public void ShowWorkshop(string name)
    {
        _workshop = true;
        if (!Recipes.ByName.TryGetValue(name, out RecipeDefinition? recipe)) return;
        // the book is made in the background after a start; until then the window shows everything but the sources ("Soon": it asks again)
        CodexBook? book = CodexBook.Of(Context);
        (float x, float z) = Mover is { } mover ? (mover.Now().X, mover.Now().Z) : (0f, 0f);
        List<WorkshopSource> From(string item) => book?.WorkshopSources(item, Scene, x, z) ?? [];
        bool known = KnowsRecipe(recipe);
        string tool = "", toolName = "";
        if (Recipes.NeedsTool(recipe))
        {
            (_, ItemStack? worn) = WornCraftTool(recipe.Category);
            tool = worn == null ? "none" : CraftToolCap(worn.Name) is > 0 and int cap && cap < Recipes.ProductLevel(recipe) ? "weak" : "ok";
            toolName = worn?.Name ?? Rule.Skills.GrantedTools.GetValueOrDefault(recipe.Category, "");
        }
        WorkshopMaterial[] materials = recipe.Ingredients.Select(i =>
        {
            RecipeDefinition? own = Recipes.ByName.GetValueOrDefault(i.Name);
            return new WorkshopMaterial(i.Name, i.Amount, Context.Data.PhotoOf(i.Name) is not 0 and int photo ? photo : own?.Photo ?? 0,
                StoredCount(i.Name), own?.Category ?? "", own?.SkillLevel ?? 0, From(i.Name));
        }).ToArray();
        int have = SkillLevel(recipe.Category), fineMost = Economy.ItemQuality.MostCraftBonus(Rule.Economy.FineWork, recipe.Name, have, recipe.SkillLevel);
        SendWorkshop("Recipe", new WorkshopRecipe(recipe.Name, recipe.Category, recipe.SkillLevel, CraftProduct(recipe).Photo, SkillLevel(recipe.Category), CraftChance(recipe),
            CraftExperience(recipe, true), CraftExperience(recipe, false), CraftTime(recipe), Recipes.Rules.SpCost, CraftLoss(recipe), known,
            known ? "" : recipe.Drawing, known ? [] : From(recipe.Drawing), tool, toolName, CraftRefusal(recipe, false).Code, _craftJob != null, book == null, materials,
            fineMost > 0 ? Rule.Economy.FineWork.Chance(have, recipe.SkillLevel) : 0, fineMost));
    }

    /// <summary>What lies in the warehouse and the shared storage: shown, but a craft takes only from the bag.</summary>
    private int StoredCount(string item) => Character.Warehouse.Values.Concat(SharedStorage.Values).Where(s => s.Name == item).Sum(s => s.Amount);

    private void SendWorkshop<T>(string kind, T answer)
    {
        string payload = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(answer, CodexBook.Wire));
        for (int i = 0; i < payload.Length; i += Commands.Commands.CodexCommands.Piece)
            Send(UiPackets.Custom($"{WorkshopCommand} {kind} {i} {payload.Length} {payload.Substring(i, Math.Min(Commands.Commands.CodexCommands.Piece, payload.Length - i))}"), "(workshop)");
    }

    /// <summary>The heading an article stands under in the window's list.</summary>
    public static string WorkshopGroup(RecipeDefinition recipe) => recipe.Category switch
    {
        "SKILL_MINING" => "Metals",
        "SKILL_LUMBER" => "Timber",
        "SKILL_ALCHEMY" => "Potions",
        _ => ItemCatalog.Text(recipe.Name, "GoodsType") switch
        {
            "Sword" => "Swords",
            "Falchion" => "Falchions",
            "Axe" => "Axes",
            "Gun" => "Guns",
            "Cannon" => "Cannons",
            "Hat" => "Hats",
            "Bag" => "Bags",
            "Clothes" or "Task" => "Clothes",
            "Figurehead" => "Figureheads",
            "Ram" => "Rams",
            "Ship Armor" => "Ship armour",
            "Ship Chest" => "Ship chests",
            "Ship Part" => "Masts and helms",
            "Pack" => "Packs for animals", // saddle, side packs and top roll of a pack animal (docs/design/packanimal.md)
            "Material" => recipe.Category == "SKILL_FOUNDRY" ? "Anchors" : "Cloth, sails and hawsers",
            _ => "Other",
        },
    };

    // ---- the numbers of a craft, for the craft itself and for the window ---------------------------------------------

    /// <summary>Skill EXP of a try: a quarter when it fails, none at the skill's limit (GainSkillExperience gives none there).</summary>
    private long CraftExperience(RecipeDefinition recipe, bool success)
        => SkillLevel(recipe.Category) >= SkillCap(recipe.Category) ? 0 : Rule.Skills.WorkExperienceAt(Math.Max(1, recipe.SkillLevel)) / (success ? 1 : 4);

    /// <summary>Share of each material a failed try destroys, in percent.</summary>
    private int CraftLoss(RecipeDefinition recipe) => Recipes.FailureLossPercent(recipe);

    private int CraftTime(RecipeDefinition recipe) => Recipes.Rules.CraftMilliseconds(recipe, SkillLevel(recipe.Category));

    private void TellWorkshop(string words)
    {
        if (_workshop) Send(ChatPackets.Script(0, words), "(workshop)");
    }
}
