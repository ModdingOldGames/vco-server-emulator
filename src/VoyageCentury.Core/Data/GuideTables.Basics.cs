using System.Globalization;
using VoyageCentury.Core.Sessions;

namespace VoyageCentury.Core.Data;

// Guide tables of the Basics and Character guides: getting-started.md, professions.md, skills.md and character-stats.md
// (docs/guides). Every number comes from the server's rules and data; helpers carry the "Basics" prefix.
public static partial class GuideTables
{
    // ---------------------------------------------------------------- shared helpers

    /// <summary>A skill link with the skill's display name ("Sword-playing").</summary>
    private static string BasicsSkill(Context context, string key) => Link("skill", key, context.Name(key));

    /// <summary>An item link when the catalogue knows the key, else its plain name.</summary>
    private static string BasicsItem(Context context, string key)
    {
        context.LoadItems();
        string name = context.Name(key);
        return ItemCatalog.Find(key) != null ? Link("item", key, name) : name;
    }

    /// <summary>A profession's short name: "Empery Guardian / Imperial Guardian" -> "Imperial Guardian".</summary>
    private static string BasicsProfession(ProfessionRule profession)
        => profession.Name.Contains('/') ? profession.Name[(profession.Name.LastIndexOf('/') + 1)..].Trim() : profession.Name;

    private static string BasicsSilver(long amount) => amount.ToString("#,0", CultureInfo.InvariantCulture) + " silver";

    /// <summary>Levels from args ("15 30 60"), else the defaults.</summary>
    private static List<int> BasicsLevels(string args, params int[] defaults)
    {
        var levels = args.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)
            .Select(word => int.TryParse(word, NumberStyles.Integer, CultureInfo.InvariantCulture, out int level) ? level : 0)
            .Where(level => level > 0).ToList();
        return levels.Count > 0 ? levels : defaults.ToList();
    }

    /// <summary>The highest level of a promoted skill on this server (the 0.70 patch cap when it is higher than the rule's).</summary>
    private static int BasicsSkillCap(Context context)
        => Math.Max(context.Rules.Skills.PhaseTwoCap, context.Data.Research070.Patches.SkillCap);

    // ---------------------------------------------------------------- getting-started.md

    /// <summary>What a new character carries: silver, starter gear and supplies.</summary>
    [GuideTable("getting-started-starter-kit")]
    private static string GettingStartedStarterKit(Context context, string args)
    {
        var rows = new List<object?[]> { new object?[] { "Silver coins", context.Settings.World.StartMoney } };
        // the two cuts of a garment are one row: each character gets the one of its sex
        var men = StarterKit.Equipment(context.Data, false).ToList();
        var women = StarterKit.Equipment(context.Data, true).ToList();
        for (int i = 0; i < men.Count; i++)
            rows.Add([i >= women.Count || men[i].Name == women[i].Name ? BasicsItem(context, men[i].Name) : $"{BasicsItem(context, men[i].Name)} or {BasicsItem(context, women[i].Name)}", men[i].Amount]);
        foreach (var item in context.Data.Items.StarterItems) rows.Add([BasicsItem(context, item.Name), item.Amount]);
        return Table(["You start with", "Amount"], rows);
    }

    /// <summary>The ship every new captain owns (World.ShipModel).</summary>
    [GuideTable("getting-started-first-ship")]
    private static string GettingStartedFirstShip(Context context, string args)
    {
        ShipDefinition? ship = context.Ships.Ships.FirstOrDefault(s => s.Model == context.Settings.World.ShipModel);
        if (ship == null) return Table(["Ship", "Value"], []);
        return Table(["Ship", "Hull", "Sails", "Cannons", "Sailors", "Load"],
            [[Link("ship", ship.Name, context.Name(ship.Name)), ship.Hull, ship.Sail, ship.Cannons, ship.Sailors, ship.Load]]);
    }

    /// <summary>The monsters around a port (args: the city's scene group, default 1024 = Athens), one row per kind and scene.</summary>
    [GuideTable("getting-started-monsters")]
    private static string GettingStartedMonsters(Context context, string args)
    {
        int group = int.TryParse(args, NumberStyles.Integer, CultureInfo.InvariantCulture, out int g) && g > 0 ? g : 1024;
        var kinds = context.Data.Monsters.Values
            .Where(m => m.Scene / 1000 == group && !m.Guard && m.KillExp > 0 && m.SummonedBy.Length == 0)
            .GroupBy(m => (m.Scene, m.Name))
            .Select(kind => kind.OrderBy(m => m.Id).First())
            .OrderBy(m => m.Level).ThenBy(m => m.Hp).ThenBy(m => m.Name, StringComparer.Ordinal)
            .Take(30);
        return Table(["Monster", "Where", "Level", "HP", "Attack", "Defence", "Kill EXP", "Silver", "Attacks first"],
            kinds.Select(m => new object?[]
            {
                Link("monster", m.Id, m.Name), Link("scene", m.Scene, context.Scene(m.Scene)), m.Level, m.Hp, m.Attack, m.Defence,
                m.KillExp, m.GoldMax > m.Gold ? $"{m.Gold}-{m.GoldMax}" : Cell(m.Gold), m.Aggressive,
            }));
    }

    // ---------------------------------------------------------------- professions.md

    /// <summary>The five professions: the skills they are good at, their route points at the top level, HP / SP per level.</summary>
    [GuideTable("professions-overview")]
    private static string ProfessionsOverview(Context context, string args)
    {
        VocationRules vocation = context.Rules.Vocation;
        int top = vocation.MaxLevel;
        return Table(["Profession", "Good at", $"Land points at {top}", $"Sea points at {top}", $"Production points at {top}", "Per level"],
            context.Data.Research070.Professions.OrderBy(p => p.Id).Select(p => new object?[]
            {
                BasicsProfession(p),
                vocation.FavouredSkills.TryGetValue(p.Id, out List<string>? good) ? string.Join(", ", good.Select(k => BasicsSkill(context, k))) : "",
                p.Points("Land", top), p.Points("Sea", top), p.Points("Make", top),
                $"+{p.HpPerLevel} max HP, +{p.SpPerLevel} max SP",
            }));
    }

    /// <summary>Route points (land / sea / production) each profession has earned by a profession level (args: levels).</summary>
    [GuideTable("professions-points")]
    private static string ProfessionsPoints(Context context, string args)
    {
        var professions = context.Data.Research070.Professions.OrderBy(p => p.Id).ToList();
        var levels = BasicsLevels(args, 3, 15, 18, 30, 45, 60, 90, 120);
        var header = new List<string> { "Profession level" };
        header.AddRange(professions.Select(BasicsProfession));
        return Table(header, levels.Select(level =>
        {
            var row = new List<object?> { level };
            row.AddRange(professions.Select(p => (object?)$"{p.Points("Land", level)} / {p.Points("Sea", level)} / {p.Points("Make", level)}"));
            return (IReadOnlyList<object?>)row;
        }));
    }

    /// <summary>Profession (vocation) EXP: to the next level and in all, levels 1-10 and every args levels (default 10) after.</summary>
    [GuideTable("professions-levels")]
    private static string ProfessionsLevels(Context context, string args)
    {
        VocationRules vocation = context.Rules.Vocation;
        int step = int.TryParse(args, NumberStyles.Integer, CultureInfo.InvariantCulture, out int s) && s > 0 ? s : 10;
        var levels = Enumerable.Range(1, vocation.MaxLevel).Where(l => l <= 10 || l % step == 0 || l == vocation.MaxLevel);
        return Table(["Profession level", "EXP to the next level", "Total EXP to reach it"],
            levels.Select(l => new object?[] { l, l >= vocation.MaxLevel ? "top level" : Cell(vocation.ToNext(l)), vocation.TotalAt(l) }));
    }

    /// <summary>What one quest asks for, in a short line.</summary>
    private static string BasicsObjective(Context context, QuestDefinition quest)
    {
        string Items(IEnumerable<QuestItem> list) => string.Join(", ", list.Select(i => $"{i.Amount} {context.Name(i.Name)}"));
        string npc = context.Data.Npcs.TryGetValue(quest.Target, out NpcDefinition? target) ? target.Name : "";
        string text = quest.Kind switch
        {
            QuestKind.Talk => npc.Length > 0 ? $"talk to {npc}" : "report back",
            QuestKind.Learn => quest.TargetName.Length > 0 ? $"learn {context.Name(quest.TargetName)} at a Skill Tutor" : "take any lesson at a Skill Tutor",
            QuestKind.Kill => "defeat " + (quest.Targets.Count > 0 ? Items(quest.Targets) : $"{quest.Count} {context.Name(quest.TargetName)}"),
            QuestKind.Bring => "bring " + (quest.Requires.Count > 0 ? Items(quest.Requires) : $"{quest.Count} {context.Name(quest.Item)}"),
            QuestKind.Skill => quest.Skill.StartsWith("US_", StringComparison.Ordinal)
                ? $"learn the special skill {context.Name(quest.Skill)}"
                : $"raise {context.Name(quest.Skill)} to level {quest.Count}",
            QuestKind.Deposit => $"keep at least {Cell(quest.Count)} silver in the bank",
            QuestKind.Earn when quest.Gain => $"earn {Cell(quest.Count)} silver more than when the task was taken",
            QuestKind.Earn => $"carry {Cell(quest.Count)} silver",
            QuestKind.Visit => $"go to {context.Scene(quest.Scene)}",
            QuestKind.Board => $"board and take {quest.Count} {quest.TargetName}",
            QuestKind.Hear => "hear the people of the three companies, then choose one of them or none",
            QuestKind.Join => "sign on with a company",
            QuestKind.Expedition => $"go on the expedition {quest.TargetName}",
            QuestKind.Dig => quest.Item.Length > 0 ? $"dig up {context.Name(quest.Item)} at a marked spot" : "dig at a marked spot",
            _ => "",
        };
        if (quest.Kind == QuestKind.Kill && quest.Requires.Count > 0) text += " and bring " + Items(quest.Requires);
        if (quest.ExactSilver > 0) text += $", with exactly {Cell(quest.ExactSilver)} silver in the purse";
        if (quest.Sailors > 0) text += $", with {quest.Sailors} sailors aboard (a full crew, if your ship holds fewer)";
        if (quest.Id == ClientSession.ProfessionQuestId) text = "optional: choose a profession (Ctrl+S) when you are ready, then " + text;
        return text.Length > 0 ? char.ToUpperInvariant(text[0]) + text[1..] : text;
    }

    /// <summary>
    /// The Profession Mentor's line: from quest args (default 740, "The Birth of New Hero") along Next, one row a step with
    /// its objective, profession EXP, silver and other rewards.
    /// </summary>
    [GuideTable("professions-mentor-quests")]
    private static string ProfessionsMentorQuests(Context context, string args)
    {
        int first = int.TryParse(args, NumberStyles.Integer, CultureInfo.InvariantCulture, out int f) && f > 0 ? f : ClientSession.ProfessionQuestId;
        var rows = new List<object?[]>();
        var seen = new HashSet<int>();
        // a step beside the chain is told where it is offered (QuestDefinition.After)
        QuestDefinition? After(QuestDefinition quest) => (context.Quests.StepAfter(quest.Id) is { WaitsFor: "" } beside ? beside : null) ?? context.Quests.Find(quest.Next)
            ?? (quest.After != 0 && context.Quests.Find(quest.After) is { } before ? context.Quests.Find(before.Next) : null);
        for (QuestDefinition? quest = context.Quests.Find(first); quest != null && seen.Add(quest.Id) && rows.Count < 60; quest = After(quest))
        {
            long profession = (quest.Skill == "PROFESSION" && quest.Kind != QuestKind.Skill ? quest.Experience : 0)
                + quest.SkillRewards.GetValueOrDefault("PROFESSION");
            var other = new List<string>();
            if (quest.Skill.Length > 0 && quest.Skill != "PROFESSION" && quest.Kind != QuestKind.Skill && quest.Experience > 0)
                other.Add($"{Cell(quest.Experience)} {context.Name(quest.Skill)} EXP");
            foreach ((string skill, int amount) in quest.SkillRewards.Where(pair => pair.Key != "PROFESSION"))
                other.Add($"{Cell(amount)} {context.Name(skill)} EXP");
            if (quest.RewardItems.Count > 0)
            {
                string items = string.Join(quest.RewardChoice ? " or " : ", ", quest.RewardItems.Select(i => (i.Amount > 1 ? $"{i.Amount} x " : "") + context.Name(i.Name)));
                other.Add(quest.RewardChoice ? "one of " + items : items);
            }
            rows.Add([rows.Count + 1, Link("quest", quest.Id, quest.Name), BasicsObjective(context, quest), profession, quest.Gold, string.Join("; ", other)]);
        }
        return Table(["Step", "Quest", "What to do", "Profession EXP", "Silver", "Also"], rows);
    }

    // ---------------------------------------------------------------- skills.md

    /// <summary>Every skill: whether a new captain has it, the Skill Tutor's lesson price and prerequisite, and what the tutor hands over.</summary>
    [GuideTable("skills-lessons")]
    private static string SkillsLessons(Context context, string args)
    {
        context.LoadItems();
        SkillRules rules = context.Rules.Skills;
        var starterWeaponSkills = context.Data.Items.StarterEquipment.Select(item => ItemCatalog.Text(item.Name, "NeedSkill"))
            .Where(skill => skill.StartsWith("SKILL_", StringComparison.Ordinal)).ToHashSet();
        var keys = rules.InitialSkills.Concat(starterWeaponSkills).Concat(ClientSession.LessonCatalog.Select(l => l.Key)).Distinct().ToList();
        var recipes = RecipeBook.For(context.Settings).All;
        var rows = new List<object?[]>();
        foreach (string key in keys)
        {
            SkillLesson? lesson = ClientSession.LessonCatalog.FirstOrDefault(l => l.Key == key);
            string start = rules.InitialSkills.Contains(key) ? "yes" : starterWeaponSkills.Contains(key) ? "yes (for the starter weapon)" : "";
            if (key == rules.BornPromoted && start.Length > 0) start += ", already promoted";
            string needs = lesson == null ? ""
                : lesson.AnyBattleSkill ? $"any fighting skill at level {lesson.RequiredLevel}"
                : lesson.Requires.Length > 0 ? $"{context.Name(lesson.Requires)} level {lesson.RequiredLevel}" : "";
            var gifts = new List<string>();
            if (rules.GrantedTools.TryGetValue(key, out string? tool)) gifts.Add(BasicsItem(context, tool));
            if (rules.GrantedStunts.TryGetValue(key, out string? stunt)) gifts.Add($"special skill {context.Name(stunt)} level 1");
            if (recipes.Any(r => r.Category == key && r.Drawing.Length > 0)) gifts.Add("its first recipe drawing");
            rows.Add([BasicsSkill(context, key), start, lesson == null || start.Length > 0 ? "" : BasicsSilver(lesson.Price), needs, string.Join(", ", gifts)]);
        }
        return Table(["Skill", "New captains have it", "Lesson", "Needs", "The tutor also gives"], rows);
    }

    /// <summary>The skill rules: phase caps, promotions, the total cap, lesson price, special-skill points and prices.</summary>
    [GuideTable("skills-rules")]
    private static string SkillsRules(Context context, string args)
    {
        SkillRules s = context.Rules.Skills;
        int free = Math.Max(0, s.FreePromotions - (s.BornPromoted.Length > 0 ? 1 : 0));
        var rows = new List<object?[]>
        {
            new object?[] { "Highest level before promotion", s.PhaseOneCap },
            new object?[] { "Highest level of a promoted skill", BasicsSkillCap(context) },
            new object?[] { "Promoted skills you can hold", $"{s.PromotedSkillLimit} (including {context.Name(s.BornPromoted)}, promoted from birth)" },
            new object?[] { "Promotions that cost nothing", $"the first {free} you take" },
            new object?[] { "Every promotion after those", BasicsSilver(s.PaidPromotionFee) },
            new object?[] { "Total of all your skill levels", $"at most {Cell(s.TotalLevelCap)}" },
            new object?[] { "Learning a new skill", BasicsSilver(ClientSession.LessonPrice) },
            new object?[] { "Special-skill points of a skill", $"{s.StuntPointsAtLearning} when learned, +1 every {s.LevelsPerStuntPoint} skill levels" },
            new object?[] { "Skill level a special-skill level N needs", $"{s.StuntLevelStep} x N - {s.StuntLevelOffset}" },
            new object?[] { "Top level of a special skill", $"{s.StuntLevelMax} (ultimate skills {s.UltimateStuntLevelMax})" },
            new object?[] { "Ultimate special skills open at skill level", s.UltimateStuntSkillLevel },
            new object?[] { "Late crafting special skills open at skill level", s.LateStuntSkillLevel },
            new object?[] { "Price of special-skill level 1, 2, 3", string.Join(" / ", Enumerable.Range(1, 3).Select(n => Cell(s.StuntPrice(n)))) + " silver" },
            new object?[] { "Price of special-skill level N above that", $"{Cell(s.StuntCurveBase)} + {Cell(s.StuntCurveStep)} x (N - 1)³ silver" },
            new object?[] { "Erasing special skills at a Skill Tutor", "free, and the price of the lessons comes back" },
            new object?[] { "Taking profession points back at a Skill Tutor", "free" },
            new object?[] { "Demoting a promoted skill to level " + s.PhaseOneCap, "free, and its promotion fee comes back" },
        };
        return Table(["Rule", "Value"], rows);
    }

    /// <summary>Skill EXP: to the next level and in all, levels 1-5, every args levels (default 10), the phase cap and the top.</summary>
    [GuideTable("skills-exp")]
    private static string SkillsExp(Context context, string args)
    {
        SkillRules rules = context.Rules.Skills;
        int cap = BasicsSkillCap(context);
        int step = int.TryParse(args, NumberStyles.Integer, CultureInfo.InvariantCulture, out int s) && s > 0 ? s : 10;
        var levels = Enumerable.Range(1, cap).Where(l => l <= 5 || l % step == 0 || l == rules.PhaseOneCap || l == cap).ToList();
        var rows = new List<object?[]>();
        long total = 0;
        int at = 1;
        foreach (int level in levels)
        {
            for (; at < level; at++) total += rules.ExperienceToNext(at);
            rows.Add([level, level >= cap ? "top level" : Cell(rules.ExperienceToNext(level)), total]);
        }
        return Table(["Skill level", "EXP to the next level", "Total EXP to reach it"], rows);
    }

    /// <summary>Gathering, planting and crafting EXP by the level of the resource or recipe (args: highest level, default 12).</summary>
    [GuideTable("skills-work-exp")]
    private static string SkillsWorkExp(Context context, string args)
    {
        SkillRules rules = context.Rules.Skills;
        int top = int.TryParse(args, NumberStyles.Integer, CultureInfo.InvariantCulture, out int t) && t > 0 ? t : 12;
        return Table(["Level of the resource or recipe", "EXP on success", "EXP on failure"],
            Enumerable.Range(1, top).Select(level => new object?[] { level, rules.WorkExperienceAt(level), rules.WorkExperienceAt(level) / 4 }));
    }

    /// <summary>Voyage EXP per sailing tick by the ship's level (standard and adventure hulls).</summary>
    [GuideTable("skills-voyage-exp")]
    private static string SkillsVoyageExp(Context context, string args)
    {
        SkillRules rules = context.Rules.Skills;
        var rows = new List<object?[]> { new object?[] { "Starter ship, or any ship offshore", rules.VoyageExperience, rules.VoyageExperience } };
        for (int tier = 1; tier <= Math.Max(rules.VoyageByTier.Count, rules.AdventureVoyageByTier.Count); tier++)
            rows.Add([$"Level {tier} ship on the high seas",
                tier <= rules.VoyageByTier.Count ? rules.VoyageByTier[tier - 1] : rules.VoyageByTier.LastOrDefault(),
                tier <= rules.AdventureVoyageByTier.Count ? rules.AdventureVoyageByTier[tier - 1] : rules.AdventureVoyageByTier.LastOrDefault()]);
        return Table(["Ship", $"Voyage EXP every {rules.VoyageExperienceSeconds} s", "Adventure ship"], rows);
    }

    /// <summary>
    /// Special skills (stunts) of the skills in args (comma-separated keys; all when empty): use, top level, the skill levels
    /// their first and top levels need, and their effect at level 1 and at the top level.
    /// </summary>
    [GuideTable("skills-stunts")]
    private static string SkillsStunts(Context context, string args)
    {
        SkillRules rules = context.Rules.Skills;
        var skills = args.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var inputs = new StuntEffects.Inputs(context.Rules, SeaNpcs.Load(context.Settings).Rules, SeaContent.Load(context.Settings).Encounters,
            RecipeBook.For(context.Settings).Rules.SuccessStuntPercentPerLevel);
        var order = skills.Count > 0 ? skills : ClientSession.UniqueSkills.Select(d => d.Skill).Distinct().ToList();
        var rows = new List<object?[]>();
        foreach (string skill in order)
            foreach (UniqueSkillDefinition stunt in ClientSession.UniqueSkills.Where(d => d.Skill == skill))
            {
                if (StuntEffects.For(stunt.Key, inputs) is not { } info) continue;
                int top = ClientSession.StuntLevelCap(rules, stunt.Key);
                int needFirst = ClientSession.StuntSkillNeeded(rules, stunt.Key, 1), needTop = ClientSession.StuntSkillNeeded(rules, stunt.Key, top);
                rows.Add(
                [
                    context.Name(stunt.Key),
                    context.Name(skill),
                    stunt.Active ? $"{stunt.SpCost} SP, every {stunt.CooldownText(top)}" : "passive",
                    top,
                    top > 1 ? $"{needFirst} / {needTop}" : Cell(needFirst),
                    info.Levels.Count > 0 ? info.Levels[0] : "",
                    info.Levels.Count > 1 ? info.Levels[^1] : "",
                ]);
            }
        return Table(["Special skill", "Skill", "Use", "Top level", "Skill level needed (first / top)", "Level 1", "Top level"], rows);
    }

    /// <summary>The Skill Tutor's title ladder: the five titles of every skill by milestone level.</summary>
    [GuideTable("skills-titles")]
    private static string SkillsTitles(Context context, string args)
    {
        var milestones = context.Rules.Skills.TitleFees.Keys.ToList();
        var header = new List<string> { "Skill" };
        header.AddRange(milestones.Select(level => $"Level {level}"));
        return Table(header, SkillTitles.Skills.Select(skill =>
        {
            var titles = SkillTitles.Of(skill);
            var row = new List<object?> { BasicsSkill(context, skill) };
            row.AddRange(milestones.Select((_, i) => (object?)(i < titles.Count ? titles[i] : "")));
            return (IReadOnlyList<object?>)row;
        }));
    }

    /// <summary>What each title milestone costs and the reputation it brings.</summary>
    [GuideTable("skills-title-fees")]
    private static string SkillsTitleFees(Context context, string args)
    {
        SkillRules rules = context.Rules.Skills;
        return Table(["Skill level", "Fee", "Reputation"],
            rules.TitleFees.Select(pair => new object?[] { pair.Key, BasicsSilver(pair.Value), rules.TitleReputation.GetValueOrDefault(pair.Key) }));
    }

    /// <summary>Where Skill Tutors stand and the highest special-skill level each teaches.</summary>
    [GuideTable("skills-tutors")]
    private static string SkillsTutors(Context context, string args)
    {
        var tutors = context.Data.Npcs.Values
            .Where(npc => npc.Event.Length == 0 && npc.Options.Any(option => option.Action == DialogueAction.SkillTutor))
            .GroupBy(npc => npc.Scene)
            .Select(scene => scene.OrderBy(npc => npc.Id).First())
            .OrderBy(npc => npc.StuntCap).ThenBy(npc => context.Scene(npc.Scene), StringComparer.Ordinal)
            .Take(60);
        return Table(["Where", "Tutor", "Teaches special skills up to level"],
            tutors.Select(npc => new object?[] { Link("scene", npc.Scene, context.Scene(npc.Scene)), Link("npc", npc.Id, npc.Label), npc.StuntCap }));
    }

    // ---------------------------------------------------------------- character-stats.md

    /// <summary>The body rules: base HP / SP / load, what raises them, regeneration, rest, potions, falling.</summary>
    [GuideTable("character-stats-rules")]
    private static string CharacterStatsRules(Context context, string args)
    {
        CharacterRules body = context.Rules.Character;
        CombatRuleSet combat = context.Rules.Combat;
        ProfessionRule? profession = context.Data.Research070.Professions.FirstOrDefault();
        var rows = new List<object?[]>
        {
            new object?[] { "Base max HP", body.BaseHp },
            new object?[] { "Max HP per Bare-handed Fighting level", $"+{body.HpPerBareHandedLevel}" },
            new object?[] { "Base max SP", body.BaseSp },
            new object?[] { "Max SP per Medicine level", $"+{body.SpPerMedicineLevel}" },
            new object?[] { "Max SP per level of a Spirit special skill", $"+{body.SpPerSpiritStuntLevel}" },
            new object?[] { "Max HP / SP per profession level (once you have a profession)", profession == null ? "" : $"+{profession.HpPerLevel} / +{profession.SpPerLevel}" },
            new object?[] { "Base attack", combat.BaseAttack },
            new object?[] { "Base hit rating", combat.BaseHitRatio },
            new object?[] { "Lowest hit chance", $"{combat.HitFloorPercent} %" },
            new object?[] { "Base load", Cell(body.BaseLoad) },
            new object?[] { "Load per level of a Practice special skill", $"+{body.LoadPerPracticeStuntLevel}" },
            new object?[] { "You can only walk above", $"{body.RunLoadPercent} % of your load" },
            new object?[] { "HP and SP recovery", body.HpRegenerationPercentPerSecond > 0 || body.HpRegenerationMilliseconds > 0
                ? $"{body.HpRegenerationPercentPerSecond:0.####} % of max HP and {body.SpRegenerationPercentPerSecond:0.####} % of max SP a second, but at least 1 HP every {body.HpRegenerationMilliseconds / 1000.0:0.##} s and 1 SP every {body.SpRegenerationMilliseconds / 1000.0:0.##} s"
                : $"{body.HpRegenerationPermille / 10.0:0.#} % of max HP and {body.SpRegenerationPermille / 10.0:0.#} % of max SP every {body.RegenerationSeconds} s" },
            new object?[] { "Weapon skill levels that add no attack", $"1-{combat.WeaponSkillAttackFromLevel}, then +{combat.WeaponSkillAttackPercent / 100.0:0.##} a level" },
            new object?[] { "Recovery while resting (sitting)", $"{body.RestRegenerationPercent} % of the standing speed" },
            new object?[] { "Recovery in a fight", body.CombatRegenPauseSeconds > 0 ? $"none while standing: it waits {body.CombatRegenPauseSeconds} s after your last blow dealt or taken" : "as usual" },
            new object?[] { "Lasting potions restore", $"{body.PotionPerSecond} HP or SP a second, +{body.PotionPerHealingLevel} per Healing level" },
            new object?[] { "Reputation lost when you fall", $"{body.DeathReputationLossPercent} %" },
        };
        return Table(["Rule", "Value"], rows);
    }

    /// <summary>How the weapon in hand changes hit rating and the share of armour defence that counts.</summary>
    [GuideTable("character-stats-weapons")]
    private static string CharacterStatsWeapons(Context context, string args)
    {
        CombatRuleSet combat = context.Rules.Combat;
        string[] skills = ["SKILL_HAND", "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT"];
        return Table(["Fighting with", "Hit rating bonus", "Armour defence that counts"],
            skills.Select(skill =>
            {
                int hit = combat.HitBonus.GetValueOrDefault(skill);
                int share = 100 + combat.DefencePercent.GetValueOrDefault(skill);
                return new object?[] { BasicsSkill(context, skill), hit > 0 ? $"+{hit}" : Cell(hit), $"{share} %" };
            }));
    }

    /// <summary>Potions and medicines that restore HP or SP: how much and whether at once or over time.</summary>
    [GuideTable("character-stats-potions")]
    private static string CharacterStatsPotions(Context context, string args)
    {
        var potions = context.Data.Items.Goods
            .Where(pair => pair.Value.Heal > 0 || pair.Value.Sp > 0)
            .OrderBy(pair => pair.Value.Instant).ThenBy(pair => pair.Value.Heal + pair.Value.Sp).ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Take(40);
        return Table(["Article", "HP", "SP", "Works"],
            potions.Select(pair => new object?[]
            {
                BasicsItem(context, pair.Key), pair.Value.Heal > 0 ? Cell(pair.Value.Heal) : "", pair.Value.Sp > 0 ? Cell(pair.Value.Sp) : "",
                pair.Value.Instant ? "at once" : "over time",
            }));
    }
}
