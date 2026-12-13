using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The production skills' active stunts that had no effect (docs/audit-crafting.md): Harvesting (US_PLANTING3), Split
/// (US_SEWING4) and Poison (US_ALCHEMY4). Their texts are the 0.70 Suspend.ini lines quoted on each; numbers the client does
/// not give are server estimates, named as such.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>Reach of Harvesting around the player [estimate: about the gathering reach of a field].</summary>
    public const float HarvestingRadius = 15f;

    /// <summary>Alchemy poisons Poison may use, strongest first (the 0.70 Low-level / Secondary / High-Level Poison) [estimate:
    /// Suspend.ini only says "special poison is required"].</summary>
    public static readonly string[] StuntPoisons = ["IDName00003647", "IDName00003645", "IDName00003643"];

    public const float PoisonRadius = 8f;
    public const int PoisonTicks = 5, PoisonTickMilliseconds = 2000;

    /// <summary>
    /// Harvesting (US_PLANTING3, Suspend.ini: "Active skill, you can gather nearby plants, every single upgrade can collect one
    /// more crop" [client text]): the ripe plants around the player that may be harvested, up to 1 + the stunt level, at once;
    /// their crops and seeds wait in one Pick Up window, as a single harvest's do. Plants still protected for their owner stay.
    /// </summary>
    private bool HarvestingStunt(int level)
    {
        if (Mover == null || AtSea) return false;
        (float x, float z) = Mover.Now();
        List<PlantedCrop> ripe = Farm.InScene(Scene)
            .Where(crop => CannotHarvest(crop) == null)
            .Select(crop => (crop, distance: (crop.X - x) * (crop.X - x) + (crop.Z - z) * (crop.Z - z)))
            .Where(pair => pair.distance <= HarvestingRadius * HarvestingRadius)
            .OrderBy(pair => pair.distance)
            .Take(1 + Math.Max(1, level))
            .Select(pair => pair.crop)
            .ToList();
        if (ripe.Count == 0)
        {
            SystemMessage("There are no ripe plants nearby that you may harvest.", SystemMessageKind.Prompt);
            return false;
        }
        var harvest = new Dictionary<string, int>();
        int plants = 0;
        foreach (PlantedCrop crop in ripe)
        {
            if (!Farm.Remove(crop)) continue;
            plants++;
            int crops = Random.Shared.Next(HarvestCropsMin, Math.Max(HarvestCropsMin, HarvestCropsMax) + 1);
            int seeds = Random.Shared.Next(HarvestSeedsMin, Math.Max(HarvestSeedsMin, HarvestSeedsMax) + 1);
            harvest[crop.Kind.Crop] = harvest.GetValueOrDefault(crop.Kind.Crop) + crops;
            if (seeds > 0) harvest[crop.Kind.Seed] = harvest.GetValueOrDefault(crop.Kind.Seed) + seeds;
        }
        if (plants == 0) return false;
        PlayAction(Context.Data.Actions.IndexOf(HarvestActionCode) is >= 0 and int pick ? pick : 0, "(harvesting)");
        List<(string Item, int Amount)> found = harvest.Select(pair => (pair.Key, pair.Value)).ToList();
        if (IsBot) foreach ((string item, int amount) in found) { if (ReceiveIntoBag(item, Context.Data.PhotoOf(item), amount, "(harvested)")) AnnounceGain(item, amount); }
        else OfferSpoils(found, "(harvesting)");
        LastHarvestingPlants = plants;
        OnEventGathered();
        RefreshLoad();
        Save();
        Log.Info(Tag, $"{Name} harvests {plants} plant(s) at once (Harvesting {level})");
        return true;
    }

    /// <summary>Plants the last Harvesting took (tests).</summary>
    public int LastHarvestingPlants { get; private set; }

    /// <summary>
    /// Split (US_SEWING4, Suspend.ini: "Active skill, it will split the armor into cloth and material. It will consume 100 SP"
    /// [client text]): the outfit or hat picked (the stunt's item target; else the first one in the equipment tab) is taken
    /// apart. An article with a recipe gives back half of each material (at least 1) [estimate]; one without gives its level's
    /// cloth [estimate].
    /// </summary>
    private bool SplitStunt(int itemView, int itemIndex)
    {
        Dictionary<int, ItemStack>? slots = itemView is ViewId.BagEquip or ViewId.BagItems ? OwnSlots(itemView) : null;
        int view = itemView;
        int slot = itemIndex;
        if (slots == null || !slots.TryGetValue(slot, out ItemStack? article) || GearClass(article.Name) is not (2 or 3))
        {
            view = ViewId.BagEquip;
            slots = Bags[ViewId.BagEquip];
            (slot, article) = slots.OrderBy(pair => pair.Key).FirstOrDefault(pair => GearClass(pair.Value.Name) is 2 or 3);
        }
        if (article == null)
        {
            SystemMessage("Split needs an outfit or a hat in your bag.", SystemMessageKind.Prompt);
            return false;
        }
        List<(string Item, int Amount)> parts = SplitParts(article.Name);
        if (parts.Count == 0)
        {
            SystemMessage("That article cannot be split.", SystemMessageKind.Prompt);
            return false;
        }
        if (FreeSlots(Items) < parts.Count(part => !Items.Values.Any(item => item.Name == part.Item)))
        {
            SystemMessage("Your bag is full.", SystemMessageKind.Prompt);
            return false;
        }
        string label = ItemLabel(article.Name);
        slots.Remove(slot);
        Send(ViewPackets.RemoveItem(view, slot), "(split)");
        PlayAction(StuntAction("US_SEWING4"), "(split)");
        foreach ((string item, int amount) in parts)
            if (ReceiveIntoBag(item, Context.Data.PhotoOf(item), amount, "(split)")) AnnounceGain(item, amount);
        SystemMessage($"You split the {label}.");
        RefreshLoad();
        Save();
        return true;
    }

    /// <summary>What Split gives for an article (see SplitStunt).</summary>
    public List<(string Item, int Amount)> SplitParts(string article)
    {
        if (Recipes.ByName.TryGetValue(article, out RecipeDefinition? recipe) && recipe.Ingredients.Count > 0)
            return recipe.Ingredients.Select(ingredient => (ingredient.Name, Math.Max(1, ingredient.Amount / 2))).ToList();
        int level = Math.Clamp(ItemCatalog.Number(article, "Level"), 1, 10);
        return Recipes.Families.TryGetValue("Cloth", out List<string>? cloth) && cloth.Count > 0
            ? [(cloth[Math.Min(level, cloth.Count) - 1], 1)]
            : [];
    }

    /// <summary>
    /// Poison (US_ALCHEMY4, Suspend.ini: "Select the target, and right click the special poison. It will consume 100 SP. Poison
    /// the target in the appointed range. This will do a lasting and poisoning damage on the target. Special poison is
    /// required. The damage of the target will increase as the level raising of gold-refining" [client text]): one alchemy
    /// poison from the bag is used up; every enemy within PoisonRadius of the target takes PoisonTicks blows of
    /// (5 + Alchemy level / 2) x stunt level, one each PoisonTickMilliseconds [estimate].
    /// </summary>
    private bool PoisonStunt(int level)
    {
        MonsterDefinition? target = SkillTarget();
        if (target == null)
        {
            SystemMessage("There is no enemy within reach.");
            return false;
        }
        string? poison = StuntPoisons.FirstOrDefault(key => CraftCarried(key) > 0);
        if (poison == null)
        {
            SystemMessage("Poison needs a special poison (an alchemy poison) in your bag.", SystemMessageKind.Prompt);
            return false;
        }
        int slot = Items.Where(pair => pair.Value.Name == poison).Select(pair => pair.Key).Min();
        TakeFromBag(slot, 1, "(poison used)");
        PlayAction(StuntAction("US_ALCHEMY4"), "(poison)", attack: true);
        MonsterState targetState = Context.World.Monster(target, Copy);
        float cx = targetState.X, cz = targetState.Z;
        List<MonsterDefinition> struck = Context.Data.Monsters.Values
            .Where(monster => monster.Scene == Scene && !Context.World.Monster(monster, Copy).Dead)
            .Where(monster => { MonsterState s = Context.World.Monster(monster, Copy); return (s.X - cx) * (s.X - cx) + (s.Z - cz) * (s.Z - cz) <= PoisonRadius * PoisonRadius; })
            .ToList();
        int damage = PoisonTickDamage(level);
        foreach (MonsterDefinition monster in struck) Context.World.Provoke(monster, this);
        LastPoisonTargets = struck.Count;
        SystemMessage($"Your poison spreads over {struck.Count} enem{(struck.Count == 1 ? "y" : "ies")}.");
        // Poisoning (US_TOXIC) makes the poison last longer (ClientSession.ProfessionStunts).
        int ticks = PoisonTicksFor(UniqueSkillLevel("US_TOXIC"));
        LastPoisonTicks = ticks;
        _ = Task.Run(async () =>
        {
            for (int tick = 0; tick < ticks; tick++)
            {
                await Task.Delay(PoisonTickMilliseconds);
                lock (Context.World.Sync)
                {
                    if (_closed || !InWorld) return;
                    foreach (MonsterDefinition monster in struck)
                    {
                        MonsterState state = Context.World.Monster(monster, Copy);
                        if (!state.Dead && monster.Scene == Scene) Wound(monster, state, damage, 0x00c000);
                    }
                }
            }
        });
        Save();
        return true;
    }

    /// <summary>One Poison blow: (5 + Alchemy level / 2) x stunt level [estimate].</summary>
    public int PoisonTickDamage(int level) => (5 + SkillLevel("SKILL_ALCHEMY") / 2) * Math.Max(1, level);

    /// <summary>Enemies the last Poison reached (tests).</summary>
    public int LastPoisonTargets { get; private set; }

    /// <summary>Blows the last Poison was set to deal (tests).</summary>
    public int LastPoisonTicks { get; private set; }
}
