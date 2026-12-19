using System.Globalization;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data;

// Guide tables about reputation, nations, guilds, fleets, teams and pets (docs/guides/reputation.md, guilds.md, pets.md).
public static partial class GuideTables
{
    // ---------------------------------------------------------------- helpers (Society prefix: other groups have their own)

    private static string SocietyNpc(Context context, int id, string label)
        => context.Data.Npcs.ContainsKey(id) ? Link("npc", id, label) : label;

    private static string SocietyScene(Context context, int scene)
        => context.Data.SceneNameKeys.ContainsKey(scene) ? Link("scene", scene, context.Scene(scene)) : context.Scene(scene);

    private static string SocietyItem(Context context, string key, string? fallback = null)
    {
        context.LoadItems();
        string name = context.Name(key);
        if (name.Length == 0 || name == key) name = fallback ?? key;
        return ItemCatalog.Find(key) != null ? Link("item", key, name) : name;
    }

    private static string SocietySigned(int value) => value > 0 ? "+" + Cell(value) : Cell(value);

    private static string SocietyMinutes(int seconds)
    {
        if (seconds <= 0) return "-";
        if (seconds % 3600 == 0) return (seconds / 3600).ToString(CultureInfo.InvariantCulture) + " h";
        return (seconds / 60).ToString(CultureInfo.InvariantCulture) + " min";
    }

    // ---------------------------------------------------------------- reputation and nations

    /// <summary>The noble ranks: reputation, amity with the court's nation and fee per rank, and the title of each ladder.</summary>
    [GuideTable("reputation-titles")]
    private static string ReputationTitles(Context context, string args)
    {
        NobilityRules nobility = context.Rules.Nobility;
        string[] ladders = ["European", "Japanese", "Chinese", "Korean", "Pirate"];
        var header = new List<string> { "Rank", "Reputation", "Amity with the court's nation", "Fee (silver)" };
        header.AddRange(ladders);
        var rows = new List<IReadOnlyList<object?>>();
        for (int rank = 0; rank <= nobility.MaxRank; rank++)
        {
            var row = new List<object?>
            {
                rank,
                rank == 0 ? "-" : (object)nobility.Reputation(rank),
                rank == 0 ? "-" : (object)nobility.Amity(rank),
                rank == 0 ? "-" : (object)nobility.Fee(rank),
            };
            foreach (string ladder in ladders) row.Add(nobility.RankName(rank, ladder));
            rows.Add(row);
        }
        return Table(header, rows);
    }

    /// <summary>The rulers who grant titles: who, where, for which nation, which ladder.</summary>
    [GuideTable("reputation-courts")]
    private static string ReputationCourts(Context context, string args)
    {
        NobilityRules nobility = context.Rules.Nobility;
        var rows = nobility.Courts
            .Where(court => context.Data.Courts.ContainsKey(court.NpcId))
            .Select(court => (IReadOnlyList<object?>)new object?[]
            {
                SocietyNpc(context, court.NpcId, court.Name),
                SocietyScene(context, court.Scene),
                court.Nation,
                nobility.Ladder(court.Nation),
            });
        return Table(["Ruler", "Where", "Nation", "Titles granted"], rows);
    }

    /// <summary>The amity every new character starts with.</summary>
    [GuideTable("reputation-starting-amity")]
    private static string ReputationStartingAmity(Context context, string args)
    {
        var rows = context.Rules.Nobility.StartingAmity
            .OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => (IReadOnlyList<object?>)new object?[] { pair.Key, SocietySigned(pair.Value) });
        return Table(["Nation or faction", "Starting amity"], rows);
    }

    /// <summary>Nations and factions: their market ports, their courts, the ladder they grant and the starting amity.</summary>
    [GuideTable("reputation-nations")]
    private static string ReputationNations(Context context, string args)
    {
        NobilityRules nobility = context.Rules.Nobility;
        SeaTrafficRules traffic = SeaContent.Load(context.Settings).Traffic;
        var ports = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void AddPort(string nation, string port)
        {
            if (nation.Length == 0) return;
            if (!ports.TryGetValue(nation, out List<string>? list)) ports[nation] = list = [];
            if (port.Length > 0 && !list.Contains(port)) list.Add(port);
        }
        foreach ((string place, string nation) in traffic.Nations) AddPort(nation, place);
        foreach ((int group, string nation) in nobility.GroupNations) AddPort(nation, context.Scene(group * 1000 + 1));
        foreach (NobleCourt court in nobility.Courts) AddPort(court.Nation, "");
        foreach (string nation in nobility.StartingAmity.Keys) AddPort(nation, "");
        AddPort(traffic.PirateNation, "");
        foreach (string force in traffic.PirateForces.Values) AddPort(force, "");
        var rows = ports.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => (IReadOnlyList<object?>)new object?[]
        {
            pair.Key,
            pair.Value.Count == 0 ? "-" : string.Join(", ", pair.Value),
            string.Join(", ", nobility.Courts.Where(court => court.Nation == pair.Key && context.Data.Courts.ContainsKey(court.NpcId)).Select(court => court.City)) is { Length: > 0 } cities ? cities : "-",
            nobility.Courts.Any(court => court.Nation == pair.Key) ? nobility.Ladder(pair.Key) : "-",
            nobility.StartingAmity.TryGetValue(pair.Key, out int start) ? SocietySigned(start) : "0",
        });
        return Table(["Nation or faction", "Ports", "Title courts", "Title ladder", "Starting amity"], rows);
    }

    /// <summary>Quests whose reward names the nations it changes amity with.</summary>
    [GuideTable("reputation-quest-amity")]
    private static string ReputationQuestAmity(Context context, string args)
    {
        var table = QuestAmityTable.For(context.Settings);
        var rows = table.Quests.OrderBy(pair => pair.Key).Select(pair => (IReadOnlyList<object?>)new object?[]
        {
            context.Quests.Find(pair.Key) != null ? Link("quest", pair.Key, pair.Value.Quest) : pair.Value.Quest,
            string.Join(", ", pair.Value.Nations.Where(n => n.Value != 0).Select(n => $"{n.Key} {SocietySigned(n.Value)}")),
        });
        return Table(["Quest", "Amity"], rows);
    }

    /// <summary>The skill title milestones: skill level, fee and the reputation each title brings.</summary>
    [GuideTable("reputation-skill-titles")]
    private static string ReputationSkillTitles(Context context, string args)
    {
        SkillRules skills = context.Rules.Skills;
        IReadOnlyList<string> eloquence = SkillTitles.Of("SKILL_SPEECHCRAFT");
        IReadOnlyList<string> sword = SkillTitles.Of("SKILL_SWORD");
        int tier = 0;
        var rows = new List<IReadOnlyList<object?>>();
        foreach ((int level, int fee) in skills.TitleFees)
        {
            rows.Add(new object?[]
            {
                level,
                fee,
                skills.TitleReputation.GetValueOrDefault(level),
                tier < eloquence.Count ? eloquence[tier] : "",
                tier < sword.Count ? sword[tier] : "",
            });
            tier++;
        }
        return Table(["Skill level", "Fee (silver)", "Reputation gained", "Eloquence title", "Sword title"], rows);
    }

    /// <summary>What raises and lowers reputation, with the server's numbers.</summary>
    [GuideTable("reputation-changes")]
    private static string ReputationChanges(Context context, string args)
    {
        GameRules rules = context.Rules;
        PvpRules pvp = rules.Pvp;
        int sink = SeaNpcs.Load(context.Settings).Rules.SinkReputationLossPercent;
        var rows = new List<IReadOnlyList<object?>>
        {
            new object?[] { "Knocked out by a monster on land", $"-{rules.Character.DeathReputationLossPercent} % of your reputation" },
            new object?[] { "Your ship sunk by an NPC ship", $"-{sink} % of your reputation" },
            new object?[] { "Killed by another player (not a duel or guild war)", $"-{pvp.KillReputationDestroyedPercent} % destroyed, then {pvp.KillReputationTransferPercent} % of the rest goes to the killer" },
            new object?[] { "Attacking a Blue captain with less reputation than you", $"-{pvp.AttackReputationPercent} % of the difference" },
            new object?[] { "Sinking an NPC ship", $"the ship's reputation value ({rules.Economy.PirateReputationPerLevel} per ship level when it has none)" },
            new object?[] { "Sinking a port barbette in a siege", $"+{rules.Siege.CaptureReputation}" },
        };
        return Table(["Event", "Reputation"], rows);
    }

    // ---------------------------------------------------------------- guilds, fleets, teams

    /// <summary>Founding and running a guild: the rules.json Guild numbers and the guild limits.</summary>
    [GuideTable("guilds-founding")]
    private static string GuildsFounding(Context context, string args)
    {
        GuildRules guild = context.Rules.Guild;
        var rows = new List<IReadOnlyList<object?>>
        {
            new object?[] { "Skill level needed by the founder (any one skill)", guild.FounderSkillLevel },
            new object?[] { "Founding fee (silver, becomes the first guild fund)", guild.CreationFee },
            new object?[] { "Supporters in the founder's team (in no guild)", guild.RequireSupporters ? guild.Supporters : 0 },
            new object?[] { "Members per guild level", guild.MemberLimit },
            new object?[] { "Open applications at once", GuildDirectory.ApplicantLimit },
            new object?[] { "Departments", GuildDirectory.DepartmentLimit },
            new object?[] { "Longest guild name (characters, no spaces)", GuildDirectory.NameLength },
        };
        return Table(["Rule", "Value"], rows);
    }

    /// <summary>Guild levels: the commercialization each level needs, its member limit, and the tasks and gifts that raise it.</summary>
    [GuideTable("guilds-levels")]
    private static string GuildsLevels(Context context, string args)
    {
        GuildRules guild = context.Rules.Guild;
        var rows = new List<IReadOnlyList<object?>>();
        for (int level = 1; level <= GuildProgress.TopLevel(guild); level++)
            rows.Add(new object?[] { level, level == 1 ? "0 (new guild)" : Cell(guild.LevelCommerce[level]), guild.MemberLimit * level });
        string Material(List<string> list, int level) => list.Count >= level ? context.Name(list[level - 1]) : "-";
        var tasks = Enumerable.Range(1, Math.Min(guild.TaskMetals.Count, guild.TaskTimbers.Count)).Select(level => (IReadOnlyList<object?>)new object?[]
        {
            level, $"{guild.TaskBase - level} {Material(guild.TaskMetals, level)} or {guild.TaskBase - level} {Material(guild.TaskTimbers, level)}",
            level, level * guild.TaskContributionPerLevel,
        });
        return Table(["Guild level", "Commercialization needed", "Members"], rows).TrimEnd()
            + "\n\n" + Table(["Task level", "Hand in", "Commercialization", "Contribution"], tasks).TrimEnd()
            + $"\n\nSilver given to the guild fund: 1 contribution per {Cell(guild.SilverPerContribution)} silver.";
    }

    /// <summary>Guild wars and port sieges (rules Siege).</summary>
    [GuideTable("guilds-sieges")]
    private static string GuildsSieges(Context context, string args)
    {
        SiegeRules siege = context.Rules.Siege;
        var rows = new List<IReadOnlyList<object?>>
        {
            new object?[] { "War declaration fee (from the guild fund)", siege.WarDeclareFee },
            new object?[] { "A declared war lasts", $"{siege.WarHours} h" },
            new object?[] { "Ports that can be besieged", string.Join(", ", siege.Ports) },
            new object?[] { "Guild level needed to bid", siege.SiegeMinGuildLevel },
            new object?[] { "Bid (war reserve) from the guild fund", $"{Cell(siege.MinBid)} to {Cell(siege.MaxBid)} (default {Cell(siege.SiegeFee)})" },
            new object?[] { "Siege time", siege.SiegeDay.Length > 0 ? $"{siege.SiegeDay} {siege.SiegeHour:00}:00 server time, at least {siege.SiegeDelayMinutes} min after the bid" : $"{siege.SiegeDelayMinutes} min after the bid" },
            new object?[] { "Siege length", $"{siege.SiegeMinutes} min" },
            new object?[] { "Barbette", $"hull {Cell(siege.BarbetteHull)}, {siege.BarbetteCannons} cannons, {siege.DefenderShips} defender ships" },
            new object?[] { "Attackers win", $"the port, {siege.PlunderPercent} % of the defenders' fund; defenders lose {siege.DefeatCommerceIndustryLossPercent} % commerce and industry" },
            new object?[] { "Defenders hold", "the attackers' whole bid" },
            new object?[] { "Port tax to the holding guild", $"{siege.TaxPercent} % of every shop purchase in the port, paid hourly" },
            new object?[] { "Next siege of the same port", $"after {siege.SiegeCooldownMinutes / 60} h" },
        };
        return Table(["Rule", "Value"], rows);
    }

    /// <summary>Captains' fleets (research070 Fleets).</summary>
    [GuideTable("guilds-fleets")]
    private static string GuildsFleets(Context context, string args)
    {
        FleetRule070 fleets = context.Data.Research070.Fleets;
        var rows = new List<IReadOnlyList<object?>>
        {
            new object?[] { "Founding fee (silver, becomes the fleet fund)", fleets.CreateFee },
            new object?[] { "Members", fleets.MaxMembers },
            new object?[] { "Fleets per guild", fleets.MaxPerGuild },
            new object?[] { "Daily upkeep from the fleet fund", $"{Cell(fleets.DailyUpkeep)} at {fleets.UpkeepHour:00}:00" },
            new object?[] { "Unpaid days before the fleet disbands", fleets.UnpaidDays },
            new object?[] { "Oslo Fleet Contention: winner's prize to the fleet fund", fleets.WinnerFund },
        };
        return Table(["Rule", "Value"], rows);
    }

    /// <summary>Teams (parties): size and the share of kill experience.</summary>
    [GuideTable("guilds-teams")]
    private static string GuildsTeams(Context context, string args)
    {
        int share = context.Rules.Skills.PartyExperiencePercent;
        var rows = new List<IReadOnlyList<object?>>
        {
            new object?[] { "Most members", TeamDirectory.MaxMembers },
            new object?[] { "Invitation expires after", $"{TeamDirectory.InviteSeconds} s" },
            new object?[] { "Kill EXP for each nearby teammate", $"{share} % of the kill's EXP (the killer keeps 100 %)" },
            new object?[] { "Profession EXP for each nearby teammate", $"{share} % of the killer's" },
            new object?[] { "Sea Battle EXP for each nearby teammate (sinking)", $"{share} % of the sinker's" },
        };
        return Table(["Rule", "Value"], rows);
    }

    // ---------------------------------------------------------------- pets

    private static readonly string[] SocietyPetCells = ["Collar", "Leash", "Nameplate", "Blood certificate", "Foot ring"];

    private static bool SocietyPetSold(Context context, PetItem item)
        => item.Price > 0 && (item.Kind != PetItemKind.Whistle || item.Sold) && (item.Kind != PetItemKind.Equipment || item.Sold)
            && !context.Data.CashShop.IsBlocked(item.Key);

    private static string SocietyPetPrice(Context context, PetItem item) => SocietyPetSold(context, item) ? Cell(item.Price) : "not sold";

    private static string SocietyPetStats(PetItem item)
        => string.Join(", ", item.Stats.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"{(pair.Key == "MaxHp" ? "Max HP" : pair.Key)} +{pair.Value}"));

    /// <summary>The tamable species: where, how hard, which food, base attributes.</summary>
    [GuideTable("pets-species")]
    private static string PetsSpecies(Context context, string args)
    {
        PetCatalog pets = PetCatalog.For(context.Settings);
        var rows = pets.Species.Select((species, index) =>
        {
            int tamable = PetCatalog.FirstTamableId + index * 10;
            string where = SocietyScene(context, species.Scene);
            return (IReadOnlyList<object?>)new object?[]
            {
                context.Data.Monsters.ContainsKey(tamable) ? Link("monster", tamable, species.Name) : species.Name,
                where,
                species.WildLevel,
                species.Tier,
                $"{species.CatchPercent} %",
                SocietyItem(context, species.Bait),
                species.EatsMeat,
                $"{species.BaseHp} / {species.BaseAttack} / {species.BaseDefence} / {species.BaseHit} / {species.BaseDodge}",
            };
        });
        return Table(["Species", "Tame place", "Wild level", "Tier", "Capture chance", "Capture food", "Also eats meat", "Base HP / Attack / Defence / Hit / Dodge"], rows);
    }

    /// <summary>Pet EXP from each level to the next every <c>args</c> levels (default 5), with the total and the hours out.</summary>
    [GuideTable("pets-levels")]
    private static string PetsLevels(Context context, string args)
    {
        PetRuleSet rules = PetCatalog.For(context.Settings).Rules;
        int step = int.TryParse(args, out int s) && s > 0 ? s : 5;
        var rows = new List<IReadOnlyList<object?>>();
        long total = 0;
        for (int level = 1; level < rules.MaxLevel; level++)
        {
            total += rules.ExperienceToNext(level);
            if (level != 1 && level % step != 0 && level != rules.MaxLevel - 1) continue;
            double hours = total / (double)Math.Max(1, rules.ExperiencePerMinute) / 60.0;
            rows.Add(new object?[] { level, rules.ExperienceToNext(level), total, Math.Round(hours, 1) });
        }
        return Table(["Level", "EXP to the next level", "Total EXP to reach the next level", "Hours out at 1 EXP a minute"], rows);
    }

    /// <summary>The care, growth and death rules of pets.json Rules.</summary>
    [GuideTable("pets-care")]
    private static string PetsCare(Context context, string args)
    {
        PetRuleSet r = PetCatalog.For(context.Settings).Rules;
        var rows = new List<IReadOnlyList<object?>>
        {
            new object?[] { "A new pet", $"satiation {r.StartGorge}, health {r.StartHealth}, loyalty {r.StartFealty}, level 1" },
            new object?[] { "Satiation", $"-{r.SatiationPerMinute} a minute out, -{r.SatiationOnDismiss} when recalled; one food +{r.FoodSatiation}; full {r.FullFrom}-100, hungry below {r.HungryBelow}" },
            new object?[] { "Full pet", $"attack {r.FullAttackPercent} %, defence {r.FullDefencePercent} %, +1 loyalty every {r.FullLoyaltyMinutes} min out" },
            new object?[] { "Hungry pet", $"attack {r.HungryAttackPercent} %, defence {r.HungryDefencePercent} %, -1 loyalty every {r.HungryLoyaltyMinutes} min out" },
            new object?[] { "Health", $"-1 every {r.HealthLossMinutes} min out; 60-100 healthy, 30-59 sick (60 % speed), 1-29 weak (30 % speed); 0 = the pet dies" },
            new object?[] { "Loyalty", $"+{r.LevelUpFealty} each level; below {r.ObedientFealty} the pet ignores attack orders and skills; 0 = it runs away for good" },
            new object?[] { "HP", $"+1 every {r.HpRegenSeconds} s while out; full again on each level" },
            new object?[] { "EXP", $"{r.ExperiencePerMinute} a minute out; next level = level x {r.ExperienceMultiplier} + {r.ExperienceAdd}; highest level {r.MaxLevel}" },
            new object?[] { "Battle EXP (each strike, every " + r.AttackSeconds + " s)", $"{r.AttackSeconds} x clamp((monster kill EXP + {r.BattleExperienceBase}) / {r.BattleExperienceDivisor} - pet level, 0, {r.BattleExperienceMax})" },
            new object?[] { "Growth per level (rolled once when tamed)", $"HP +{r.HpGrowthMin}-{r.HpGrowthMax}; attack, defence, hit, dodge +{r.StatGrowthTenthsMin / 10.0:0.#}-{r.StatGrowthTenthsMax / 10.0:0.#}" },
            new object?[] { "Death (HP 0 or health 0)", $"-{r.DeathFealtyLoss} loyalty, cannot be called for {r.DeathWaitSeconds / 60} min" },
            new object?[] { "Taming", $"stand still {r.CatchSeconds} s within {r.CatchRange:0} m; a tamed animal returns after {r.CatchRespawnSeconds / 60}-{r.CatchRespawnMaxSeconds / 60} min; {r.TamablesPerSpot} animals per tame place" },
        };
        return Table(["Rule", "Value"], rows);
    }

    /// <summary>The Pet Merchant's care goods (foods, kits, medicines, roster places, sea pet whistles) with effect and price.</summary>
    [GuideTable("pets-goods")]
    private static string PetsGoods(Context context, string args)
    {
        PetCatalog pets = PetCatalog.For(context.Settings);
        var kinds = new[] { PetItemKind.Food, PetItemKind.Kit, PetItemKind.Medicine, PetItemKind.RosterSlot, PetItemKind.BagSlot };
        var seaWhistles = pets.ByKey.Values.Where(s => s.Sea).ToDictionary(s => s.Whistle, s => s);
        string Effect(PetItem item) => item.Kind switch
        {
            PetItemKind.Food => $"capture food and feed of the {item.Family} family: satiation +{pets.Rules.FoodSatiation}",
            PetItemKind.RosterSlot => "+1 place in the pet roster",
            PetItemKind.BagSlot => "+1 pet bag slot",
            PetItemKind.Whistle when seaWhistles.TryGetValue(item.Key, out PetSpecies? sea) => $"a sea pet: {sea.Name}",
            _ => string.Join(", ", new[]
            {
                item.Health > 0 ? $"health +{item.Health}" : "",
                item.Hp > 0 ? $"HP +{Cell(item.Hp)}" : "",
                item.Fealty > 0 ? $"loyalty +{item.Fealty}" : "",
            }.Where(text => text.Length > 0)),
        };
        var rows = pets.Items
            .Where(item => kinds.Contains(item.Kind) || item.Kind == PetItemKind.Whistle && seaWhistles.ContainsKey(item.Key))
            .Select(item => (IReadOnlyList<object?>)new object?[]
            {
                SocietyItem(context, item.Key, item.Kind == PetItemKind.RosterSlot ? "Pet roster place"
                    : seaWhistles.TryGetValue(item.Key, out PetSpecies? sea) ? sea.Name + " whistle" : null),
                Effect(item),
                SocietyPetPrice(context, item),
            });
        return Table(["Article", "Effect", "Price (silver)"], rows);
    }

    /// <summary>The pet skills: the book that teaches each, its price and what it does.</summary>
    [GuideTable("pets-skills")]
    private static string PetsSkills(Context context, string args)
    {
        PetCatalog pets = PetCatalog.For(context.Settings);
        string Effect(PetSkillDefinition skill) => skill.Kind switch
        {
            "frenzy" => $"attacks enemies within {skill.Range:0} m on its own",
            "alert" => $"attacks enemies within {skill.Range:0} m that attack you",
            "yelling" => $"while your stall is open: names the first {skill.Items} article(s) and the stall's place in city chat, every {SocietyMinutes(skill.Seconds)}",
            "treasure" => $"within {skill.Range:0} m of a treasure spot on one of your maps: {skill.Percent} % to dig it up",
            "sense" => "name a player: you are taken to him (both ashore, not in an instance)",
            _ => skill.Kind,
        };
        var rows = pets.Skills.Select(skill =>
        {
            PetItem? book = pets.Items.FirstOrDefault(item => item.Kind == PetItemKind.Manual && item.Skill == skill.Key);
            return (IReadOnlyList<object?>)new object?[]
            {
                skill.Name,
                book == null ? "-" : SocietyItem(context, book.Key),
                book == null ? "-" : SocietyPetPrice(context, book),
                Effect(skill),
                SocietyMinutes(skill.Seconds),
                SocietyMinutes(skill.Seconds + skill.Cooldown),
            };
        });
        return Table(["Skill", "Skill book", "Book price (silver)", "Effect", "Lasts", "Usable again (after use)"], rows);
    }

    /// <summary>Pet equipment by cell and tier: the Normal piece (sold or not), the Good and Worn grades.</summary>
    [GuideTable("pets-equipment")]
    private static string PetsEquipment(Context context, string args)
    {
        PetCatalog pets = PetCatalog.For(context.Settings);
        var gear = pets.Items.Where(item => item.Kind == PetItemKind.Equipment).ToList();
        var rows = gear.GroupBy(item => (item.Slot, item.Tier)).OrderBy(g => g.Key.Slot).ThenBy(g => g.Key.Tier).Select(group =>
        {
            PetItem? normal = group.FirstOrDefault(item => item.Grade == "Normal");
            PetItem? good = group.FirstOrDefault(item => item.Grade == "Good");
            PetItem? worn = group.FirstOrDefault(item => item.Grade == "Worn");
            PetItem first = normal ?? group.First();
            return (IReadOnlyList<object?>)new object?[]
            {
                first.Slot >= 0 && first.Slot < SocietyPetCells.Length ? SocietyPetCells[first.Slot] : first.Slot.ToString(CultureInfo.InvariantCulture),
                Math.Max(1, first.PetLevel),
                normal == null ? "-" : SocietyItem(context, normal.Key),
                normal == null ? "-" : SocietyPetStats(normal),
                normal == null ? "-" : SocietyPetPrice(context, normal),
                good == null ? "-" : SocietyPetStats(good),
                worn == null ? "-" : SocietyPetStats(worn),
            };
        });
        return Table(["Cell", "Pet level", "Piece", "Normal", "Price (silver)", "Good grade", "Worn grade"], rows);
    }

    /// <summary>The Pet Merchants and where they stand.</summary>
    [GuideTable("pets-merchants")]
    private static string PetsMerchants(Context context, string args)
    {
        PetCatalog pets = PetCatalog.For(context.Settings);
        var rows = pets.Merchants.Where(m => context.Data.Npcs.ContainsKey(m.Id)).Select(m => (IReadOnlyList<object?>)new object?[]
        {
            m.City,
            SocietyNpc(context, m.Id, m.Name),
            SocietyScene(context, m.Scene),
        });
        return Table(["City", "Merchant", "Scene"], rows);
    }
}
