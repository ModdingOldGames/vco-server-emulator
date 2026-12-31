using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Personas;

namespace VoyageCentury.Core.Population;

/// <summary>
/// Pets in the abstract tier (docs/bots.md "Pets", docs/pets.md): cheap bookkeeping so a promoted bot has a sensible pet.
/// A bot whose persona keeps pets (BotPets.Interest) tames one now and then - the capture food bought at the Pet Merchant
/// price, a species of its level's tier (tier 1 + level / 20, as the live PetTameBehaviour) - and the whistle goes into
/// its bag with the pet inside, as a player's would. While the bot is online the pet is out: 1 EXP a minute, next level
/// L x 12 + 6, +10 loyalty a level [IGG 2008]; it is fed (one food a minute keeps satiation up [IGG 2008], paid in silver)
/// or, when the bot cannot pay, goes hungry and loses loyalty (1 per 5 minutes [IGG 2007]).
/// </summary>
public sealed partial class ActivitySimulator
{
    /// <summary>Expected online hours between two tamings of a persona with interest 1 [estimate].</summary>
    private const double TameHours = 6;

    private void KeepPets(PopulationBot bot, CharacterRecord record, long from, long to, Random random)
    {
        if (Quiet || to <= from || !bot.Online) return;
        PetCatalog book = PetCatalog.For(_context.Settings);
        if (book.Species.Count == 0) return;
        PetRuleSet rules = book.Rules;
        long minutes = (to - from) / 60;
        if (minutes <= 0) return;
        Persona persona = PersonaOf(bot);
        List<ItemStack> whistles = record.Items?.Values.Where(stack => stack.Pet != null).ToList() ?? [];

        double interest = BotPets.Interest(persona);
        if (interest > 0 && whistles.Count < BotPets.Keep(persona) && record.Money >= 2000 && _progress.FreeSlots(record) > 2
            && random.NextDouble() < interest * minutes / (TameHours * 60))
        {
            int tier = 1 + _progress.TotalLevel(record) / 20;
            PetSpecies[] fit = book.Species.Where(s => s.Tier <= tier).ToArray();
            if (fit.Length > 0)
            {
                PetSpecies species = fit[random.Next(fit.Length)];
                int foodPrice = book.Item(species.Bait)?.Price ?? 10;
                int tries = 1 + random.Next(Math.Max(1, 100 / Math.Max(1, species.CatchPercent)) + 1);
                var whistle = new ItemStack { Name = species.Whistle, Amount = 1, Pet = book.Create(species, random) };
                if (_progress.AddCopy(record, whistle))
                {
                    _progress.AddMoney(record, -foodPrice * tries);
                    // AddCopy clones a distinct item. Apply this tick's care
                    // and growth to the copy that survives in the bag.
                    whistles.Add(record.Items!.Values.Single(i => i.Pet?.Id == whistle.Pet!.Id));
                    bot.Note($"tames a {species.Name}", to);
                    bot.Count("pet tamed");
                    AchievementMeasures.Meet(record, "pets", species.Key);
                    AchievementMeasures.Count(record, "escape", tries - 1);
                }
            }
        }

        if (whistles.Count == 0) return;
        PetRecord pet = whistles[0].Pet!;
        if (pet.DeadUntil > 0 || pet.Fealty <= 0) return;
        PetSpecies? kind = book.ByKey.GetValueOrDefault(pet.Kind);
        int food = kind == null ? 10 : book.Item(kind.Bait)?.Price ?? 10;
        long meals = minutes * rules.FoodSatiation;
        if (record.Money >= meals * food * 4)
        {
            _progress.AddMoney(record, -meals * food);
            pet.Gorge = Math.Max(pet.Gorge, rules.FullFrom + 10);
            pet.Fealty = Math.Min(100, pet.Fealty + (int)(minutes / Math.Max(1, rules.FullLoyaltyMinutes)));
        }
        else
        {
            pet.Gorge = (int)Math.Max(0, pet.Gorge - minutes);
            if (pet.Gorge < rules.HungryBelow) pet.Fealty = (int)Math.Max(1, pet.Fealty - minutes / Math.Max(1, rules.HungryLoyaltyMinutes));
        }
        pet.MinutesOut += minutes;
        long exp = pet.Experience + minutes * rules.ExperiencePerMinute;
        while (pet.Level < rules.MaxLevel && exp >= rules.ExperienceToNext(pet.Level))
        {
            exp -= rules.ExperienceToNext(pet.Level);
            pet.Level++;
            pet.Fealty = Math.Min(100, pet.Fealty + rules.LevelUpFealty);
        }
        pet.Experience = (int)Math.Min(int.MaxValue, exp);
        if (kind != null) pet.Hp = kind.BaseHp + (pet.Level - 1) * pet.HpGrowth;
    }
}
