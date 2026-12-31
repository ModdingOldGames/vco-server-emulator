using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed record UniqueSkillDefinition(string Key, string Skill, int Scenes = 0, string FightSkill = "", int Equipment = 0,
    int CooldownSeconds = 0, int SpCost = 0, int CooldownStep = 0)
{
    public const int OnLand = 1;
    public const int Offshore = 2;
    public const int HighSea = 4;
    public const int Workshop = 8;
    public const int Boarding = 16;

    public bool Active => CooldownSeconds > 0;

    /// <summary>The wait after a use at this level: every level above the first takes CooldownStep off.</summary>
    public int CooldownAt(int level) => CooldownSeconds - CooldownStep * (Math.Max(1, level) - 1);

    /// <summary>"300 s", or "300 to 120 s" where the level shortens it.</summary>
    public string CooldownText(int topLevel) => CooldownStep > 0 ? $"{CooldownSeconds} to {CooldownAt(topLevel)} s" : $"{CooldownSeconds} s";
}

/// <summary>A Skill Tutor lesson: its price, what it builds on and the 0.70 client's fee for it (NpcMenuStr.ini, kept for the
/// record; docs/research/bbo-wiki-crossref-skills.md).</summary>
public sealed record SkillLesson(string Key, int Price, string Requires = "", int RequiredLevel = 0, bool AnyBattleSkill = false, int Price070 = 0);

public sealed partial class ClientSession
{
    private const float SkillReach = 12f;
    private const string BareHands = "SKILL_HAND";
    private const string Medicine = "SKILL_LEECHCRAFT";
    private const int ShipArmHook = 5;
    private const int RamSlot = 2;
    private const int AnyAuxiliarySlot = 7;
    private const int TutorListLength = 1000;

    private static readonly string[] BattleSkills = ["SKILL_HAND", "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT"];

    /// <summary>
    /// What learning any new skill costs: 1,000 silver, the BBO live Skill Tutor's fee ("Learnning [Fishing] costs [1000]
    /// silvers", BBO-Wiki observation #389, 2026-12-15) and the user's decision (2026-12-17) to take it for every lesson, so
    /// that players and bots can afford many skills. The 0.70 fees (1,200-18,000, client NpcMenuStr.ini) stay in Price070.
    /// Promotions, special skills and titles keep their own prices (docs/research/bbo-wiki-crossref-skills.md).
    /// </summary>
    public const int LessonPrice = 1000;

    private static readonly SkillLesson[] Lessons =
    [
        new("SKILL_MINING", LessonPrice, Price070: 5000),
        new("SKILL_LUMBER", LessonPrice, Price070: 5000),
        new("SKILL_PLANTING", LessonPrice, Price070: 5000),
        new("SKILL_HALIEUTICS", LessonPrice, Price070: 5000),
        new("SKILL_FOUNDRY", LessonPrice, "SKILL_MINING", 5, Price070: 5000),
        new("SKILL_ALCHEMY", LessonPrice, "SKILL_PLANTING", 3, Price070: 1200),
        new("SKILL_SEWING", LessonPrice, "SKILL_PLANTING", 5, Price070: 18000),
        new("SKILL_SHIPBUILDING", LessonPrice, Price070: 8000),
        new("SKILL_FALCHION", LessonPrice, Price070: 7000),
        new("SKILL_SWORD", LessonPrice, Price070: 7000),
        new("SKILL_AXE", LessonPrice, Price070: 7000),
        new("SKILL_SHOT", LessonPrice, Price070: 10000),
        new("SKILL_LEECHCRAFT", LessonPrice, "", 4, true, Price070: 10000),
    ];

    /// <summary>The Skill Tutor's lessons (price, prerequisite), read by the population simulation.</summary>
    public static IReadOnlyList<SkillLesson> LessonCatalog => Lessons;

    /// <summary>Rapid Repair (US_FOUNDRY3 weapons, US_SEWING3 clothes and hats): seconds between two uses at level 1, and what every
    /// further level takes off. 0.70 promises "The higher the level is, the better the effect is" without a number [server].</summary>
    public const int RapidRepairWait = 300;
    public const int RapidRepairWaitStep = 20;

    private static readonly UniqueSkillDefinition[] UniqueSkillCatalog =
    [
        // SP costs as the 0.70 English hover texts state them (Suspend.ini US_*: "Costs 100 SP", ultimates "Costs 200 SP",
        // Sniping "consumes 30 points of SP") [client]; cooldowns are not in the client texts [server].
        new("US_SWORD1", "SKILL_SWORD", 1, "SKILL_SWORD", 0, 30, 100),
        new("US_SWORD3", "SKILL_SWORD", 1, "SKILL_SWORD", 0, 30, 100),
        new("US_SWORD4", "SKILL_SWORD", 1, "SKILL_SWORD", 0, 120, 200),
        new("US_FALCHION1", "SKILL_FALCHION", 1, "SKILL_FALCHION", 0, 30, 100),
        new("US_FALCHION3", "SKILL_FALCHION", 1, "SKILL_FALCHION", 0, 30, 100),
        new("US_FALCHION4", "SKILL_FALCHION", 1, "SKILL_FALCHION", 0, 120, 200),
        new("US_AXE1", "SKILL_AXE", 1, "SKILL_AXE", 0, 30, 100),
        new("US_AXE3", "SKILL_AXE", 1, "SKILL_AXE", 0, 30, 100),
        new("US_AXE4", "SKILL_AXE", 1, "SKILL_AXE", 0, 120, 200),
        new("US_SHOT1", "SKILL_SHOT", 1, "SKILL_SHOT", 0, 30, 100),
        new("US_SHOT3", "SKILL_SHOT", 1, "SKILL_SHOT", 0, 6, 30),
        new("US_SHOT4", "SKILL_SHOT", 1, "SKILL_SHOT", 0, 120, 200),
        // Voyage stunts: 100 SP, 120 s cooldown in the English 2007 beta (research sec3_stunts [high]; CN 2005 had 30 SP).
        new("US_ATTACK", "SKILL_NAVIGATE", 2, "", 0, 120, 100),
        new("US_CHASE", "SKILL_NAVIGATE", 2, "", 0, 120, 100),
        new("US_SPEEDUP", "SKILL_NAVIGATE", 6, "", 0, 120, 100),
        // Ramming / Grappling: "Costs 100 SP." (0.70 Suspend.ini; research sec3_stunts EN 100 SP, CN 2005 10 SP) [client].
        new("US_BUMP", "SKILL_SEABATTLE", 2, "", 2, 20, 100),
        new("US_HOOK", "SKILL_SEABATTLE", 2, "", 7, 20, 100),
        new("US_PLANTING3", "SKILL_PLANTING", 1, "", 0, 10, 10),
        new("US_SEWING3", "SKILL_SEWING", 9, "", 0, RapidRepairWait, 200, RapidRepairWaitStep),
        new("US_SEWING4", "SKILL_SEWING", 9, "", 0, 10, 100),
        new("US_FOUNDRY3", "SKILL_FOUNDRY", 9, "", 0, RapidRepairWait, 200, RapidRepairWaitStep),
        new("US_SHIPBUILDING3", "SKILL_SHIPBUILDING", 2, "", 0, 300, 100),
        new("US_SHIPBUILDING4", "SKILL_SHIPBUILDING", 16, "", 0, 900, 100),
        new("US_FOUNDRY4", "SKILL_FOUNDRY", 1, "", 0, 180, 100),
        new("US_ALCHEMY4", "SKILL_ALCHEMY", 1, "", 0, 300, 100),
        new("US_SWORD2", "SKILL_SWORD"),
        new("US_FALCHION2", "SKILL_FALCHION"),
        new("US_AXE2", "SKILL_AXE"),
        new("US_SHOT2", "SKILL_SHOT"),
        new("US_CANNON", "SKILL_SEABATTLE"),
        new("US_TRADE", "SKILL_SPEECHCRAFT"),
        new("US_NEGOTIATE", "SKILL_SPEECHCRAFT"),
        new("US_STALL", "SKILL_SPEECHCRAFT"),
        new("US_HAND1", "SKILL_HAND"),
        new("US_HAND2", "SKILL_HAND"),
        new("US_HAND3", "SKILL_HAND"),
        new("US_LUMBER1", "SKILL_LUMBER"),
        new("US_LUMBER2", "SKILL_LUMBER"),
        new("US_LUMBER3", "SKILL_LUMBER"),
        new("US_MINING1", "SKILL_MINING"),
        new("US_MINING2", "SKILL_MINING"),
        new("US_MINING3", "SKILL_MINING"),
        new("US_PLANTING1", "SKILL_PLANTING"),
        new("US_PLANTING2", "SKILL_PLANTING"),
        new("US_HALIEUTICS1", "SKILL_HALIEUTICS"),
        new("US_HALIEUTICS2", "SKILL_HALIEUTICS"),
        new("US_HALIEUTICS3", "SKILL_HALIEUTICS"),
        new("US_ALCHEMY1", "SKILL_ALCHEMY"),
        new("US_ALCHEMY2", "SKILL_ALCHEMY"),
        new("US_ALCHEMY3", "SKILL_ALCHEMY"),
        new("US_SEWING1", "SKILL_SEWING"),
        new("US_SEWING2", "SKILL_SEWING"),
        new("US_FOUNDRY1", "SKILL_FOUNDRY"),
        new("US_FOUNDRY2", "SKILL_FOUNDRY"),
        new("US_SHIPBUILDING1", "SKILL_SHIPBUILDING"),
        new("US_SHIPBUILDING2", "SKILL_SHIPBUILDING"),
        new("US_HEAL", "SKILL_LEECHCRAFT"),
        new("US_TOXIC", "SKILL_LEECHCRAFT"),
        new("US_EXCITE", "SKILL_LEECHCRAFT"),
    ];

    /// <summary>Every special skill the server knows (key, skill, scenes, weapon, cooldown, SP), for StuntEffects and the handbook.</summary>
    public static IReadOnlyList<UniqueSkillDefinition> UniqueSkills => UniqueSkillCatalog;

    internal static readonly string[] LoadStunts = ["US_HAND1", "US_LUMBER1", "US_MINING1", "US_PLANTING1"];

    private static readonly string[] MaxSpStunts =
    [
        "US_LUMBER3", "US_MINING3", "US_HALIEUTICS1", "US_ALCHEMY1", "US_SEWING1", "US_FOUNDRY1", "US_SHIPBUILDING1",
    ];

    private static readonly string[] LateStunts = ["US_ALCHEMY4", "US_SEWING4", "US_FOUNDRY4", "US_SHIPBUILDING4"];

    private static readonly string[] UltimateStunts = ["US_SWORD4", "US_FALCHION4", "US_AXE4", "US_SHOT4"];

    private static readonly string[] OtherWorkingStunts =
    [
        "US_HAND2", "US_HAND3", "US_HALIEUTICS2", "US_ALCHEMY3", "US_SEWING2", "US_FOUNDRY2",
    ];

    private readonly Dictionary<string, DateTime> _skillReady = [];

    public int CombatTarget { get; set; }

    public int SkillLevel(string key)
    {
        int id = Context.Data.Creation.Skills.IndexOf(key);
        if (id >= 0) return Character.Skills.FirstOrDefault(skill => skill.Id == id)?.Level ?? 0;
        // a stunt as an item's NeedSkill (rams US_BUMP, hooks and throwers US_HOOK): its level in the UniqueSkill table
        if (key.StartsWith("US_", StringComparison.Ordinal)) return UniqueSkillLevel(key);
        return Character.LearnedSkills.GetValueOrDefault(key);
    }

    /// <summary>
    /// Highest level of a skill: phase one 31, phase two 100 (2007 rules); the 0.70 client plays with the 2008 cap of 120
    /// (patch 0.30 "Doom Treasure": skill cap 100 -> 120, research-070 secA [high]).
    /// </summary>
    public int SkillCap(string key) => Character.AdvancedSkills.Contains(key)
        ? IsV070 ? Math.Max(Rule.Skills.PhaseTwoCap, Context.Data.Research070.Patches.SkillCap) : Rule.Skills.PhaseTwoCap
        : Rule.Skills.PhaseOneCap;

    public int SkillExperienceMax(string key) => Rule.Skills.ExperienceToNext(Math.Max(1, SkillLevel(key)));

    public int UniqueSkillLevel(string key) => Character.UniqueSkills.FirstOrDefault(entry => entry.Key == key)?.Level ?? 0;

    public int StuntLevels(IEnumerable<string> keys) => keys.Sum(UniqueSkillLevel);

    public int SkillPoints(string key)
    {
        int level = SkillLevel(key);
        if (level <= 0) return 0;
        int spent = Character.UniqueSkills
            .Where(entry => UniqueSkillCatalog.Any(definition => definition.Key == entry.Key && definition.Skill == key))
            .Sum(entry => entry.Level);
        return Math.Max(0, Rule.Skills.StuntPoints(level) - spent);
    }

    /// <summary>Work skills (gathering and crafting): their level-ups flash the profession button (FlashWorkButton).</summary>
    private static readonly HashSet<string> WorkSkills =
        ["SKILL_MINING", "SKILL_LUMBER", "SKILL_PLANTING", "SKILL_HALIEUTICS", "SKILL_FOUNDRY", "SKILL_SEWING", "SKILL_ALCHEMY", "SKILL_SHIPBUILDING"];

    /// <summary>Experience earned since the last floater ("+N EXP" over the own head, flushed once a second).</summary>
    private long _floatExperience, _floatVoyage;
    private readonly Dictionary<ShipAttribute, long> _floatShip = new();

    // Aggregate by track so a broadside or a batch sale produces only one line per attribute.
    private void FlushExperienceFloater()
    {
        SumKillVocation();
        FlushVocationFloater();
        if (_floatExperience > 0) FloatExp(_floatExperience, "EXP", 0xfdfd66);
        if (_floatVoyage > 0) FloatExp(_floatVoyage, "xp", 0xfdfd66);
        foreach (long amount in _floatShip.Values)
            FloatExp(amount, "xp", 0x80eaff);
        _floatExperience = _floatVoyage = 0;
        _floatShip.Clear();

        void FloatExp(long amount, string unit, uint color)
        {
            if (!IsBot) Send(ChatPackets.FloatingText(ProtocolConstants.SelfObjectId, $"+{amount} {unit}", color), "(experience number)");
        }
    }

    /// <summary>The level-up effect (SpecialEffect.ini uplevel0 on land, uplevel2 at sea; ships uplevel3 / uplevel5) over
    /// this player for everyone around, with the client's skill-up sound coming from the [Upgrade] line. The character's own
    /// glow (specialeffectres.ini spec85 "人物升级特效", the character's level-up effect: effect\uplevel) plays for the
    /// vocation (character) level only, not for a skill level (FX-01, 2026-12-18: "if character levels, only then"); a skill
    /// level keeps its [Upgrade] line, sound and button flash [client comment + player report].</summary>
    private void ShowLevelUp(bool ship = false)
    {
        string effect = ship ? (AtSea ? "uplevel5" : "uplevel3") : AtSea ? "uplevel2" : "uplevel0";
        Send(ChatPackets.Effect(ProtocolConstants.SelfObjectId, effect), "(level up)");
        ToOthers(ChatPackets.Effect(ObjectId, effect), "(level up)");
    }

    public void GainSkillExperience(string key, long amount, bool floating = true)
    {
        int level = SkillLevel(key);
        if (amount <= 0 || level <= 0) return;
        SkillRules rules = Rule.Skills;
        int cap = SkillCap(key);
        if (key == "SKILL_SEABATTLE") GainShipExperience(ShipAttribute.Fight, amount * rules.MilitarySharePercent / 100);
        if (key == "SKILL_SPEECHCRAFT") GainShipExperience(ShipAttribute.Load, amount * rules.StructureSharePercent / 100);
        if (level >= cap) return;
        long experience = Character.SkillExperience.GetValueOrDefault(key) + amount;
        bool raised = false;
        while (level < cap && experience >= rules.ExperienceToNext(level))
        {
            experience -= rules.ExperienceToNext(level);
            level++;
            raised = true;
        }
        long credited = level >= cap ? amount - experience : amount;
        if (floating && key == "SKILL_NAVIGATE") _floatVoyage += credited;
        else if (floating) _floatExperience += credited;
        if (level >= cap) experience = 0;
        Character.SkillExperience[key] = (int)Math.Min(int.MaxValue, experience);
        if (!raised)
        {
            int row = SkillRowIndex(key);
            if (row >= 0) Send(TablePackets.UpdateCell(GameTables.Skill, row, 2, experience.ToString()), "(skill experience)");
            // the vocation learns with the skill (BBO chat: skill EXP raises the Vocation level) [estimate share]
            ShareSkillExperience(key, amount);
            return;
        }
        SetSkillLevel(key, level);
        FlushExperienceFloater();
        Send(UiPackets.Custom(WorkSkills.Contains(key) ? "FlashWorkButton" : "FlashRoleButton"), "(skill up flash)");
        SystemMessage(level >= cap && cap == rules.PhaseOneCap
            ? $"Your skill reached level {level}. Visit a Skill Tutor to open its second phase."
            : $"Your skill reached level {level}.", SystemMessageKind.Upgrade);
        Log.Info(Tag, $"{Name} raises {key} to {level}");
        KeepTotalSkillCap(key);
        SendSkillState();
        RefreshStats();
        // after the skill's own lines, as the BBO chat orders them: skill promotion, then the Vocation level
        ShareSkillExperience(key, amount);
        Save();
    }

    public void MigrateSkills()
    {
        SkillRules rules = Rule.Skills;
        // Runs before the saved scene is entered (BeginWorld): records saved at sea by older builds start in port.
        MoveSavedSeaPositionAshore();
        GrantStarterWeaponSkill();
        if (Character.RulesVersion < 1)
        {
            Character.RulesVersion = 1;
            Character.ShipHull = -1;
            Character.ShipSail = -1;
            foreach (OwnedShip ship in Character.Fleet ?? [])
            {
                ship.Hull = -1;
                ship.Sail = -1;
            }
        }
        if (rules.BornPromoted.Length > 0 && SkillLevel(rules.BornPromoted) > 0) Character.AdvancedSkills.Add(rules.BornPromoted);
        foreach (UniqueSkillEntry entry in Character.UniqueSkills)
            entry.Level = Math.Clamp(entry.Level, 1, StuntLevelMax(entry.Key));
        foreach (string key in SkillKeys().ToList())
        {
            int cap = SkillCap(key);
            if (SkillLevel(key) > cap) SetSkillLevel(key, cap);
            if (Character.SkillExperience.GetValueOrDefault(key) >= rules.ExperienceToNext(Math.Max(1, SkillLevel(key))))
                Character.SkillExperience[key] = 0;
        }
    }

    private void KeepTotalSkillCap(string raised)
    {
        int cap = Rule.Skills.TotalLevelCap;
        while (cap > 0 && TotalSkillLevel > cap)
        {
            string? lowest = SkillKeys().Where(key => key != raised && SkillLevel(key) > 1).MinBy(SkillLevel);
            if (lowest == null) return;
            SetSkillLevel(lowest, SkillLevel(lowest) - 1);
            Character.SkillExperience.Remove(lowest);
            SystemMessage("The total of your skill levels is at its limit, so your lowest skill dropped one level.", SystemMessageKind.Prompt);
        }
    }

    private int StuntLevelMax(string key) => UltimateStunts.Contains(key) ? Rule.Skills.UltimateStuntLevelMax : Rule.Skills.StuntLevelMax;

    private int StuntSkillLevelFor(string key, int stuntLevel) => StuntSkillNeeded(Rule.Skills, key, stuntLevel);

    /// <summary>Skill level a stunt level needs (LearnUniqueSkill's rule; also the population simulation's).</summary>
    public static int StuntSkillNeeded(SkillRules rules, string key, int stuntLevel)
    {
        int needed = rules.StuntSkillLevel(stuntLevel);
        if (UltimateStunts.Contains(key)) needed = Math.Max(needed, rules.UltimateStuntSkillLevel);
        if (LateStunts.Contains(key)) needed = Math.Max(needed, rules.LateStuntSkillLevel);
        return needed;
    }

    /// <summary>Highest level of a stunt (ultimates 1) without a session.</summary>
    public static int StuntLevelCap(SkillRules rules, string key) => UltimateStunts.Contains(key) ? rules.UltimateStuntLevelMax : rules.StuntLevelMax;

    /// <summary>The skill a stunt belongs to ("" = unknown): its points are that skill's.</summary>
    public static string StuntSkill(string key) => UniqueSkillCatalog.FirstOrDefault(definition => definition.Key == key)?.Skill ?? "";

    private int PromotionCost()
    {
        int fee = PlaceFee(Character.AdvancedSkills.Count);
        return fee > 0 && Character.PromotionCredit > 0 ? 0 : fee;
    }

    public List<object[]> ProgressSkillRows() => SkillKeys().Select(key => SkillRow(key, SkillLevel(key))).ToList();

    public void SendSkillState(bool clear = true)
    {
        if (clear)
        {
            Send(TablePackets.Clear(GameTables.Skill), "(clear Skill)");
            Send(TablePackets.Rows(GameTables.Skill, ProgressSkillRows()), "(skills)");
        }
        SendTable(ProgressTables.SkillAdv, Character.AdvancedSkills.Select(key => new object[] { key, 1 }), clear);
        if (!IsBot) _itemSkillRows = WornItemSkills();
        SendTable(ProgressTables.UniqueSkill, UniqueSkillTableRows(), clear);
        SendItemSkillEffects();
        string fighting = FightingSkill();
        if (Properties.Text("FightSkill") != fighting) SetKnownProperty("FightSkill", fighting);
        // Vendition raises the booth's limits (ClientSession.ProfessionStunts).
        RefreshStallLimits();
        SendStuntEffects();
        // a newly learned active stunt goes onto its bar (ClientSession.Hotbar)
        if (!IsBot && _inventorySent && PlaceLearnedStunts()) SendShortcuts();
    }

    private readonly Dictionary<string, int> _stuntEffectsSent = [];

    /// <summary>The stunt effect lines (StuntEffects) the tooltips show, for the inputs this server runs with.</summary>
    public StuntEffects.Inputs StuntEffectInputs
        => new(Rule, Sea.Data.Rules, Sea.Combat.Encounters, Recipes.Rules.SuccessStuntPercentPerLevel);

    /// <summary>
    /// What each level of a special skill does (Soldier96 rc6 SKILL-03 follow-up): once a session for every stunt of a learned
    /// skill, "usEffect &lt;key&gt; &lt;skill&gt; &lt;SP&gt; &lt;cooldown s&gt; &lt;top level&gt; &lt;skill level per stunt level, comma-separated&gt; &lt;silver per
    /// stunt level, comma-separated&gt; &lt;effect of level 1&gt; ... &lt;effect of the top level&gt;" (effects as ScriptText tokens). The
    /// Skill Tutor, skills window, Command window and shortcut bar show them under the 0.70 hover text.
    /// </summary>
    private void SendStuntEffects()
    {
        StuntEffects.Inputs inputs = StuntEffectInputs;
        // the wait that goes with the own level: sent again when that changes
        foreach (UniqueSkillDefinition definition in UniqueSkillCatalog.Where(d => _stuntEffectsSent.GetValueOrDefault(d.Key, -1) != d.CooldownAt(UniqueSkillLevel(d.Key)) && SkillLevel(d.Skill) > 0))
        {
            if (StuntEffects.For(definition.Key, inputs) is not { } info) continue;
            _stuntEffectsSent[definition.Key] = definition.CooldownAt(UniqueSkillLevel(definition.Key));
            string needs = string.Join(",", Enumerable.Range(1, info.MaxLevel).Select(level => StuntSkillLevelFor(definition.Key, level)));
            string costs = string.Join(",", Enumerable.Range(1, info.MaxLevel).Select(level => Rule.Skills.StuntPrice(level)));
            string effects = string.Concat(info.Levels.Select(line => " " + OpenVCO.Protocol.ScriptText.Token(line)));
            Send(ChatPackets.Script(0, $"usEffect {definition.Key} {definition.Skill} {info.SpCost} {definition.CooldownAt(UniqueSkillLevel(definition.Key))} {info.MaxLevel} {needs} {costs}{effects}"), "(stunt effects)");
        }
    }

    /// <summary>Command window grid of a special skill: the UniqueSkill table's Value column.</summary>
    public const int GridHidden = 0;
    public const int GridOnLand = 1;
    public const int GridAtSea = 2;

    /// <summary>
    /// UniqueSkill "Value" column [RE, UILogic_Main dlgCommand]: the Command window rebuilds its "Enable special Skills"
    /// grids from the UniqueSkill table; a row with Value 0 gets no icon, 1 goes to the On Land grid, any other value to the
    /// At Sea grid. The icon's command is "UseUniqueSkill &lt;row&gt;" (the row index), its picture skilllphoto.ini[name].
    /// Passive stunts (no cooldown) stay hidden; workshop stunts count as land ones.
    /// </summary>
    public static int CommandGrid(string key)
    {
        if (WorkStuntCatalog.Find(key) is { } work) return !work.Active ? GridHidden : work.Sea ? GridAtSea : GridOnLand;
        UniqueSkillDefinition? definition = UniqueSkillCatalog.FirstOrDefault(candidate => candidate.Key == key);
        if (definition is not { Active: true }) return GridHidden;
        const int sea = UniqueSkillDefinition.Offshore | UniqueSkillDefinition.HighSea | UniqueSkillDefinition.Boarding;
        return (definition.Scenes & sea) != 0 && (definition.Scenes & UniqueSkillDefinition.OnLand) == 0 ? GridAtSea : GridOnLand;
    }

    public void OpenSkillTutor()
    {
        SendTutorLists();
        // The dialogue window stays above the Learn skills window, covering its Skill/Stunt/Title tabs and the upper icon rows
        // (audit 3); close it first. TalkingTo is kept: special-skill lessons are capped by the tutor being talked to.
        Send(ChatPackets.CloseMenu(), "(close the tutor dialogue)");
        Send(ChatPackets.Script(0, "ShowSkillTeacher"), "(skill tutor)");
    }

    public bool TutorCommand(int kind, string name)
    {
        if (kind is < 1 or > 7) return false;
        // every Skill Tutor request (learn, promote, stunt learn / upgrade / erase, title, demote, reset) needs a tutor at hand:
        // the window stays open after walking away, and a crafted "Skill n key" must not teach from across the map
        if (!NearSkillTutor())
        {
            SystemMessage("You are too far away from the skill tutor.");
            return true;
        }
        switch (kind)
        {
            case 1:
                LearnSkill(name);
                return true;
            case 2:
                PromoteSkill(name);
                return true;
            case 3:
                LearnUniqueSkill(name);
                return true;
            case 4:
                ApplyForTitle(name);
                return true;
            case 5:
                DemoteSkill(name);
                return true;
            case 6:
                EraseSpecialSkills(name);
                return true;
            case 7:
                ResetProfessionPoints(name);
                return true;
            default:
                return false;
        }
    }

    /// <summary>How close a skill tutor must stand for the Skill Tutor window's requests: the 10-unit NPC reach the
    /// identifiers use (ClientSession.Discovery IdentifierReach) [estimate: the 0.70 server's range is not known].</summary>
    public const float TutorReach = IdentifierReach;

    /// <summary>A skill tutor (an NPC offering the SkillTutor option, its event running) stands in this scene within
    /// TutorReach of the player.</summary>
    public bool NearSkillTutor()
    {
        if (Mover == null || AtSea) return false;
        (float x, float z) = Mover.Now();
        return Context.Data.Npcs.Values.Any(npc => npc.Scene == Scene
            && npc.Options.Any(option => option.Action == DialogueAction.SkillTutor) && Events.Visible(npc)
            && (npc.X - x) * (npc.X - x) + (npc.Z - z) * (npc.Z - z) <= TutorReach * TutorReach);
    }

    /// <summary>The UniqueSkill table: the learned stunts, then the active skills of the worn equipment (ClientSession.ItemSkills).</summary>
    private List<object[]> UniqueSkillTableRows() => Character.UniqueSkills.Select(entry => new object[]
        {
            entry.Key, entry.Level, CommandGrid(entry.Key), UniqueSkillCatalog.FirstOrDefault(definition => definition.Key == entry.Key)?.Skill ?? "",
        }).Concat(ItemSkillTableRows()).ToList();

    public void UseUniqueSkill(int row, int itemView = 0, int itemIndex = 0)
    {
        if (row >= Character.UniqueSkills.Count && row < Character.UniqueSkills.Count + _itemSkillRows.Count)
        {
            if (Stunned) SystemMessage("You are stunned.");
            else if (Silenced) SystemMessage("You are silenced.");
            else UseItemSkillRow(row - Character.UniqueSkills.Count);
            return;
        }
        if (row < 0 || row >= Character.UniqueSkills.Count)
        {
            SystemMessage("You have not learned that special skill.");
            return;
        }
        if (Stunned)
        {
            SystemMessage("You are stunned.");
            return;
        }
        if (Silenced)
        {
            SystemMessage("You are silenced.");
            return;
        }
        UniqueSkillEntry entry = Character.UniqueSkills[row];
        if (entry.Key.StartsWith("WORK_USKILL_", StringComparison.OrdinalIgnoreCase))
        {
            UseWorkStunt(entry);
            return;
        }
        UniqueSkillDefinition? definition = UniqueSkillCatalog.FirstOrDefault(candidate => candidate.Key == entry.Key);
        if (definition == null || Mover == null) return;
        if (!definition.Active)
        {
            StuntRefusal("That special skill is passive: it works without being used.");
            return;
        }
        if (!StuntSceneAllows(definition))
        {
            StuntRefusal(StuntSceneRefusal(definition));
            return;
        }
        // the special skills of the off-hand weapon work too (ClientSession.DualWield.cs)
        bool offHand = OffHandWeapon != null && definition.FightSkill == OffHandSkill && FightingSkill() != OffHandSkill;
        if (offHand && Broken(OffHandWeapon!))
        {
            StuntRefusal($"The {Context.Data.NameOf(OffHandWeapon!.Name)} in your off hand is broken.");
            return;
        }
        if (definition.FightSkill.Length > 0 && !offHand && FightingSkill() != definition.FightSkill)
        {
            StuntRefusal($"You are not holding the weapon that special skill needs ({Context.Data.NameOf(definition.FightSkill)}).");
            return;
        }
        if (!StuntEquipmentFitted(definition))
        {
            SystemMessage(definition.Equipment == RamSlot
                ? "Your ship has no ram fitted."
                : "Your ship has no grappling hook fitted.");
            return;
        }
        if (_skillReady.TryGetValue(entry.Key, out DateTime ready) && ready > GameClock.UtcNow)
        {
            SystemMessage($"That special skill is ready again in {Math.Ceiling((ready - GameClock.UtcNow).TotalSeconds)} seconds.");
            return;
        }
        if (Sp < definition.SpCost)
        {
            SystemMessage($"That special skill needs {definition.SpCost} SP.");
            return;
        }
        if (!(offHand ? WithOffHand(() => PerformStunt(definition, entry.Level, itemView, itemIndex)) : PerformStunt(definition, entry.Level, itemView, itemIndex))) return;
        if (offHand && definition.Key is not ("US_SHOT4" or "US_SWORD3" or "US_FALCHION3" or "US_FALCHION4" or "US_AXE3")) OffHandStuntCostsSwing(); // a stance strikes nothing

        if (!AtSea && definition.FightSkill.Length > 0) DrawWeapons(); // a stance too
        SetSp(Sp - definition.SpCost);
        int wait = definition.CooldownAt(entry.Level);
        _skillReady[entry.Key] = GameClock.UtcNow.AddSeconds(wait);
        Send(ChatPackets.Script(0, $"UniqueSkillReload {entry.Key} {wait * 1000}"), "(special skill cooldown)");
        Log.Info(Tag, $"{Name} uses {entry.Key} (level {entry.Level})");
    }

    private bool StuntSceneAllows(UniqueSkillDefinition definition)
    {
        // Urgent Repair: only in a boarding fight (ClientSession.ProfessionStunts InBoardingFight).
        if ((definition.Scenes & UniqueSkillDefinition.Boarding) != 0 && InBoardingFight) return true;
        int flag = SceneType switch
        {
            0 => UniqueSkillDefinition.OnLand,
            1 => UniqueSkillDefinition.Offshore,
            _ => UniqueSkillDefinition.HighSea,
        };
        return (definition.Scenes & flag) != 0;
    }

    private static string StuntSceneRefusal(UniqueSkillDefinition definition)
    {
        if ((definition.Scenes & UniqueSkillDefinition.OnLand) != 0) return "That special skill can only be used on land.";
        if ((definition.Scenes & UniqueSkillDefinition.HighSea) != 0) return "That special skill can only be used at sea.";
        if ((definition.Scenes & UniqueSkillDefinition.Offshore) != 0) return "That special skill can only be used offshore, not on land or on the high sea.";
        return "That special skill can only be used in a boarding fight, while grappling hooks hold the ships together.";
    }

    private bool StuntEquipmentFitted(UniqueSkillDefinition definition)
    {
        if (definition.Equipment == 0) return true;
        if (definition.Equipment != AnyAuxiliarySlot) return ShipEquipmentArmType(definition.Equipment) >= 0;
        return Enumerable.Range(6, 3).Any(slot => ShipEquipmentArmType(slot) == ShipArmHook);
    }

    private bool PerformStunt(UniqueSkillDefinition definition, int level, int itemView, int itemIndex)
    {
        CombatRuleSet combat = Rule.Combat;
        switch (definition.Key)
        {
            // Route passives (ClientSession.RouteStunts.cs): Enhanced Stab / Power Slash / Hack deepen the reduction, Enhanced
            // Sniping and Rage of God add damage, Enhanced Sword Dance steadies and raises the dance's hits.
            case "US_SWORD1":
                return StrikeStunt(level, "OnUSSword1", "Hit", weakenPercent: RoutePercent("WORK_USKILL_CS", 100), key: definition.Key);
            case "US_FALCHION1":
                return StrikeStunt(level, "OnUSFalchion1", "DF", weakenPercent: RoutePercent("WORK_USKILL_PJHK", 100), key: definition.Key);
            case "US_AXE1":
                return StrikeStunt(level, "OnUSAxe1", "Dodge", weakenPercent: RoutePercent("WORK_USKILL_ZSPK", 100), key: definition.Key);
            case "US_SHOT1":
                // Wounding Shot holds the target (Enhanced Wounding Shot: longer, and a chance of paralysis).
                return StrikeStunt(level, "OnUSShot1", "", after: (monster, state) => WoundingShotHits(monster, state, level), key: definition.Key);
            case "US_SHOT3":
                return StrikeStunt(level, "", "", percent: RoutePercent("WORK_USKILL_JJ", 100 + combat.SnipingBonusPercentPerLevel * level), key: definition.Key);
            case "US_SWORD4":
                bool steady = WorkStuntLevel("WORK_USKILL_SJZW") > 0;
                return StrikeStunt(level, "", "", hits: combat.SwordDanceHits, percent: steady ? 110 : 100, spread: steady ? 0.5 : 1, key: definition.Key, mayMiss: combat.SwordDanceCanMiss);
            case "US_AXE4":
                return StrikeStunt(level, "", "", percent: RouteFixedPercent("WORK_USKILL_TFZL", combat.RageOfGodPercent, 10), ignoreDefence: true, key: definition.Key);
            case "US_SWORD3":
                return SelfStunt(definition.Key, "IsUSSword3", combat.StuntSeconds);
            case "US_FALCHION3":
                return SelfStunt(definition.Key, "IsUSFalchion3", combat.StuntSeconds);
            case "US_FALCHION4":
                return SelfStunt(definition.Key, "IsUSFalchion4", combat.StuntSeconds);
            case "US_AXE3":
                return SelfStunt(definition.Key, "IsUSAxe3", combat.StuntSeconds);
            case "US_SHOT4":
                return SelfStunt(definition.Key, "IsUSShot4", combat.HolyGunSeconds);
            case "US_FOUNDRY4":
                return HammerStunt(level);
            case "US_SHIPBUILDING3":
                return CombatRepair(level);
            case "US_SHIPBUILDING4":
                return UrgentRepair(level);
            case "US_ATTACK":
                StartSeaStance(SeaStanceGuard, 30 + 5 * level);
                return true;
            case "US_CHASE":
                if (Sea.Find(SeaTarget, Scene, Copy) is not { Dead: false })
                {
                    SystemMessage("Pursuit needs a target: attack a ship first.");
                    return false;
                }
                StartSeaStance(SeaStancePursuit, 10 + 2 * level);
                // "Select the target you want to chase, and then your ship will chase it automatically" (0.70 US_CHASE)
                StartPursuitChase();
                return true;
            case "US_SPEEDUP":
                int sailLimit = FullSpeedSailLimit(Sea.Data.Rules.FullSpeedSailPercent);
                if (sailLimit > 0 && 100 * ShipSail >= FleetSailMax * sailLimit)
                {
                    SystemMessage($"Full Speed can only be applied when Sail Durability is lower than {sailLimit}%.");
                    return false;
                }
                StartSeaStance(SeaStanceFullSpeed, 10 + 2 * level);
                return true;
            case "US_BUMP":
                return RamStunt(level);
            case "US_HOOK":
                return GrappleStunt(level);
            case "US_SEWING3":
                return RapidRepair(3, itemView, itemIndex);
            case "US_FOUNDRY3":
                return RapidRepair(0, itemView, itemIndex);
            case "US_PLANTING3":
                return HarvestingStunt(level);
            case "US_SEWING4":
                return SplitStunt(itemView, itemIndex);
            case "US_ALCHEMY4":
                return PoisonStunt(level);
            default:
                SystemMessage("That special skill has no effect on this server yet.");
                return false;
        }
    }

    /// <summary>
    /// The stunt's own clip. ActGroup.ini codes 309-313 ([prior] 82-86) name skill<set>_1 .. skill<set>_5 in each weapon
    /// ActionSet; mainman.ani / mainwoman.ani give every weapon one clip per stunt number: skill4_1 Stab (one blow, "asubs4_1"),
    /// skill4_3 Launch Stab (no blow), skill4_4 Sword Dance (four "asubs4_4" blows), skill1_1 Thunder Hack, skill1_3 Defensive
    /// Stance, skill1_4 Rage of God, skill5_1 Wounding Shot, skill5_3 Sniping (long aim, one shot), skill5_4 Kiss of Holy Gun
    /// (no shot) [client]. The clip's .ani events carry the stunt's effect ("zskill4_4" -> sound.ini -> SpecialEffect.ini
    /// sub_yyshine02) and sounds, so the client shows them with the clip. Was the plain attack (code 307) for every stunt.
    /// </summary>
    public int StuntAction(string key)
    {
        char last = key.Length > 0 ? key[^1] : '0';
        if (last is >= '1' and <= '5')
        {
            int index = Context.Data.Actions.IndexOf((309 + last - '1').ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (index >= 0) return index;
        }
        return Context.Data.Actions.Attack;
    }

    /// <summary>A stance stunt on oneself (Launch Stab, Fury Slash, Soul of Sabre, Defensive Stance, Kiss of Holy Gun): its
    /// state property (OBJSTATE.INI statelist icon) for the time, and its own clip.</summary>
    private bool SelfStunt(string key, string state, int seconds)
    {
        StartState(state, seconds);
        PlayAction(StuntAction(key), "(special skill)", faceAt: CombatTargetAt());
        return true;
    }

    /// <summary>
    /// Hammer (US_FOUNDRY4, Suspend.ini: "Select the target ... It will consume 100 SP. There will be some odds to make the
    /// target coma for a short time") [client text]. The odds and the time are not in the client: 20 % + 5 % a level, 3 s
    /// [server estimate]. Monsters: StunnedUntil keeps them from striking (land monsters have no buff rows). The player this one
    /// is fighting (arena, duel, siege, PK; within SkillReach): the stun buff BF0553 that weapon procs use, the same odds and
    /// time [server].
    /// </summary>
    private bool HammerStunt(int level)
    {
        MonsterDefinition? monster = SkillTarget();
        if (monster == null)
        {
            if (HammerPlayer(level)) return true;
            SystemMessage(NoSkillTarget());
            return false;
        }
        MonsterState state = Context.World.Monster(monster, Copy);
        Context.World.Provoke(monster, this);
        PlayAction(Context.Data.Actions.Attack, "(hammer)", attack: true);
        if (Random.Shared.Next(100) < 20 + 5 * level)
        {
            state.StunnedUntil = GameClock.TickCount64 + 3000;
            Send(ChatPackets.FloatingText(monster.Id, "Stunned", 0xffff00), "(hammer stun)");
            SystemMessage("The hammer blow stuns your target.");
        }
        else Send(ChatPackets.FloatingText(monster.Id, "Miss", 0xffffff), "(hammer miss)");
        return true;
    }

    private bool HammerPlayer(int level)
    {
        if (SkillOpponent() is not { Mover: not null } target) return false;
        (float x, float z) = Mover!.Now();
        (float tx, float tz) = target.Mover.Now();
        if (MathF.Sqrt((tx - x) * (tx - x) + (tz - z) * (tz - z)) > SkillReach) return false;
        PlayAction(Context.Data.Actions.Attack, "(hammer)", attack: true);
        if (Random.Shared.Next(100) < 20 + 5 * level)
        {
            target.ApplyBuff("BF0553", 3, "hammer of " + Name, byPlayer: true);
            Send(ChatPackets.FloatingText(target.ObjectId, "Stunned", 0xffff00), "(hammer stun)");
            SystemMessage("The hammer blow stuns your target.");
        }
        else Send(ChatPackets.FloatingText(target.ObjectId, "Miss", 0xffffff), "(hammer miss)");
        return true;
    }

    /// <summary>
    /// Combat repairing (US_SHIPBUILDING3, Suspend.ini: "After using it, you can repair your ship while you are moving. The
    /// higher special skill is, the better repair effect will be. It can only be used in offing") [client text]. Amount and
    /// time are not in the client: 0.5 % of the hull a level every 2 s for 20 s [server estimate], so 50 % in all at level 10,
    /// as much as Urgent Repair's sourced level 1 (5 % a second for 10 s) — it was 1 % a level, which made level 10 a full
    /// repair under way, more than the late boarding stunt (docs/research/bbo-wiki-crossref-skills.md "Balance changes").
    /// The repaired points rise as green floaters over the ship.
    /// </summary>
    public const int CombatRepairPermillePerLevel = 5;

    private bool CombatRepair(int level)
    {
        if (ShipHull >= ShipHullMax && ShipSail >= FleetSailMax)
        {
            SystemMessage("Your ship needs no repair.");
            return false;
        }
        int scene = Scene;
        for (int tick = 1; tick <= 10; tick++)
        {
            Sea.Later(2 * tick, () =>
            {
                if (!InWorld || !AtSea || Scene != scene || SeaSunk) return;
                int before = ShipHull;
                if (ShipHull < ShipHullMax) SetShipHull(ShipHull + Math.Max(1, ShipHullMax * level * CombatRepairPermillePerLevel / 1000));
                if (ShipHull > before) Send(ChatPackets.FloatingText(ProtocolConstants.SelfObjectId, $"+{ShipHull - before}", HealColour), "(combat repair)");
                // hull and sail (research 2005-07 sec3_stunts "Allows hull/sail repair offshore while moving" [high]; same rate [estimate])
                if (ShipSail < FleetSailMax) SetShipSail(Math.Min(FleetSailMax, ShipSail + Math.Max(1, FleetSailMax * level * CombatRepairPermillePerLevel / 1000)));
            });
        }
        SystemMessage("Your carpenters repair the hull under way and mend the sails.");
        return true;
    }

    private bool StrikeStunt(int level, string targetState, string weakens, int hits = 1, int percent = 100, bool ignoreDefence = false, int weakenPercent = 100, double spread = 1,
        Action<MonsterDefinition, MonsterState>? after = null, string key = "", bool mayMiss = false)
    {
        MonsterDefinition? monster = SkillTarget();
        if (monster == null)
        {
            if (StrikePlayerStunt(hits, percent, ignoreDefence, spread, key, mayMiss)) return true;
            SystemMessage(NoSkillTarget());
            return false;
        }
        CombatRuleSet combat = Rule.Combat;
        MonsterState state = Context.World.Monster(monster, Copy);
        Context.World.Provoke(monster, this);
        after?.Invoke(monster, state);
        if (weakens.Length > 0)
            state.Weakened[weakens] = (Math.Min(90, combat.DebuffPercentPerLevel * level * weakenPercent / 100), GameClock.TickCount64 + combat.StuntSeconds * 1000L);
        if (targetState.Length > 0 && PropertyTable.Has(targetState))
        {
            byte[] marked = ScenePackets.ObjectProperties(monster.Id, new PropertyBag { [targetState] = 1 });
            byte[] cleared = ScenePackets.ObjectProperties(monster.Id, new PropertyBag { [targetState] = 0 });
            foreach (ClientSession session in Context.World.InScene(Scene, Copy)) session.Send(marked, "(stunt state)");
            int scene = Scene, copy = Copy;
            Sea.Later(combat.StuntSeconds, () =>
            {
                foreach (ClientSession session in Context.World.InScene(scene, copy)) session.Send(cleared, "(stunt state ends)");
            });
        }
        PlayAction(key.Length > 0 ? StuntAction(key) : Context.Data.Actions.Attack, "(special skill)", attack: true, faceAt: (state.X, state.Z));
        for (int hit = 0; hit < hits; hit++)
        {
            if (mayMiss && !CombatRules.Hits(combat, BlowHit, MonsterDodge(monster, state)))
            {
                ShowMiss(monster.Id);
                continue;
            }
            int dealt = CombatRules.Damage(combat, StrikeAttack, ignoreDefence ? 0 : MonsterDefence(monster, state), StuntPercent(percent, player: false), spread);
            if (!Wound(monster, state, dealt, 0xff8000)) break;
        }
        return true;
    }

    /// <summary>
    /// A strike stunt on the player this one is fighting (arena opponent, duel partner, siege or war enemy, PK target, within
    /// SkillReach): the stunt's damage as against a monster, the target's DF and damage reduction applying; the stunt's
    /// debuffs and marks are monster-only on this server [server].
    /// </summary>
    private bool StrikePlayerStunt(int hits, int percent, bool ignoreDefence, double spread, string key, bool mayMiss)
    {
        if (SkillOpponent() is not { Mover: not null } target) return false;
        (float x, float z) = Mover!.Now();
        (float tx, float tz) = target.Mover.Now();
        if (MathF.Sqrt((tx - x) * (tx - x) + (tz - z) * (tz - z)) > StuntReach) return false;
        CombatRuleSet combat = Rule.Combat;
        PlayAction(key.Length > 0 ? StuntAction(key) : Context.Data.Actions.Attack, "(special skill)", attack: true, faceAt: (tx, tz));
        for (int hit = 0; hit < hits && target.Hp > 0; hit++)
        {
            if (mayMiss && !CombatRules.Hits(combat, BlowHit, target.Properties.Int("DodgeRatio")))
            {
                Send(ChatPackets.FloatingText(target.ObjectId, "Miss", 0xffffff), "(pvp miss)");
                target.Send(ChatPackets.FloatingText(ProtocolConstants.SelfObjectId, "Miss", 0xffffff), "(pvp miss)");
                continue;
            }
            int dealt = target.ReduceTaken(CombatRules.Damage(combat, StrikeAttack, ignoreDefence ? 0 : target.Properties.Int("DF"), StuntPercent(percent, player: true), spread));
            if (dealt > 0) target.TakePlayerHit(this, dealt);
        }
        return true;
    }

    private bool RapidRepair(int kind, int itemView, int itemIndex)
    {
        if (!Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)) return NothingToRepair();
        List<KeyValuePair<int, ItemStack>> damaged = worn
            .Where(pair => pair.Value.Wear > 0 && ItemCatalog.Number(pair.Value.Name, "Unrepairable") == 0)
            .Where(pair => kind == 3 ? SewnGear(pair.Value.Name) : ItemCatalog.Number(pair.Value.Name, "Kind") is >= 5 and <= 8)
            .Where(pair => itemView != ViewId.Equipped || itemIndex == pair.Key)
            .ToList();
        if (damaged.Count == 0) return NothingToRepair();
        foreach ((int slot, ItemStack item) in damaged)
        {
            item.Wear = 0;
            RefreshDurability(ViewId.Equipped, slot);
        }
        SystemMessage("Your equipment is as good as new.");
        Save();
        return true;
    }

    private bool NothingToRepair()
    {
        SystemMessage("Nothing you are wearing needs that repair.");
        return false;
    }

    private void SetKnownProperty(string name, object value)
    {
        if (PropertyTable.Has(name)) SetProperty(name, value);
        else Log.Debug(Tag, $"property {name} is not defined, not sent");
    }

    private IEnumerable<string> SkillKeys()
    {
        List<string> keys = Context.Data.Creation.Skills;
        return Character.Skills
            .Where(skill => skill.Id >= 0 && skill.Id < keys.Count)
            .Select(skill => keys[skill.Id])
            .Concat(Character.LearnedSkills.Keys);
    }

    private int SkillRowIndex(string key) => SkillKeys().ToList().IndexOf(key);

    private object[] SkillRow(string key, int level)
        => [key, level, Character.SkillExperience.GetValueOrDefault(key).ToString(), SkillExperienceMax(key).ToString(), SkillPoints(key)];

    private void SendTable(TableDefinition table, IEnumerable<object[]> rows, bool clear = true)
    {
        if (clear) Send(TablePackets.Clear(table), $"(clear {table.Name})");
        List<object[]> list = rows.ToList();
        if (list.Count > 0) Send(TablePackets.Rows(table, list), $"({table.Name})");
    }

    private string _lastRefusal = "";
    private DateTime _lastRefusalAt;

    /// <summary>A special skill refused: said once, not again for the same reason within 3 s (a held F key or repeated
    /// clicks repeated the weapon refusal line after line; Soldier96 rc6 SKILL-01).</summary>
    private void StuntRefusal(string text)
    {
        DateTime now = GameClock.UtcNow;
        if (text == _lastRefusal && now - _lastRefusalAt < TimeSpan.FromSeconds(3)) return;
        _lastRefusal = text;
        _lastRefusalAt = now;
        SystemMessage(text);
    }

    /// <summary>
    /// The weapon skill the hand in use trains and fights with: the worn weapon's kind; a gathering tool held in the weapon
    /// hand (pickaxe, felling axe, hoe) swings as an axe and trains Axe-playing (IGG/52pk: tools "can be used as weapons and
    /// give Axe-playing experience" [high]); bare hands otherwise.
    /// </summary>
    public string FightingSkill()
    {
        if (Character.Bags == null || !Character.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)) return BareHands;
        if (MainWeapon(worn) is { } item)
        {
            // a fishing net is no weapon: bare hands [server]
            if (GatheringTool(item.Name)) return FishingNet(item.Name) ? BareHands : "SKILL_AXE";
            switch (ItemCatalog.Number(item.Name, "Kind"))
            {
                case 5:
                    return "SKILL_SWORD";
                case 6:
                    return "SKILL_FALCHION";
                case 7:
                    return "SKILL_AXE";
                case 8:
                    return "SKILL_SHOT";
            }
        }
        return BareHands;
    }

    private void SendTutorLists()
    {
        string learn = string.Concat(Lessons.Where(lesson => SkillLevel(lesson.Key) <= 0).Select(lesson => $" {lesson.Key} {lesson.Price}"));
        string promote = string.Concat(SkillKeys().Where(key => !Character.AdvancedSkills.Contains(key)).Select(key => $" {key} {PromotionCost()}"));
        // Special skills: "<skill> <key> <level> <cost> <top level here> <skill level the next level needs>", in packets of at
        // most TutorListLength characters: the first is laUSkill (it replaces the list), the rest laUSkill+ (appended).
        int tutorCap = TutorStuntCap();
        var unique = new List<string> { "" };
        foreach (UniqueSkillDefinition definition in UniqueSkillCatalog.Where(definition => SkillLevel(definition.Skill) > 0).OrderBy(TutorOrder))
        {
            int level = UniqueSkillLevel(definition.Key);
            string entry = $" {definition.Skill} {definition.Key} {level} {UniqueSkillCost(definition.Key)} {Math.Min(StuntLevelMax(definition.Key), tutorCap)} {StuntSkillLevelFor(definition.Key, level + 1)}";
            if (unique[^1].Length + entry.Length > TutorListLength) unique.Add("");
            unique[^1] += entry;
        }
        // Titles: "<skill> <next title> <fee> <skill level it needs>" for every learned skill; "-" when all are taken.
        string titles = "";
        foreach (string key in SkillTitles.Skills.Where(key => SkillLevel(key) > 0))
        {
            SkillTitleStep? next = NextSkillTitle(key);
            titles += next is { } step
                ? $" {key} {OpenVCO.Protocol.ScriptText.Token(step.Title)} {step.Fee} {step.Level}"
                : $" {key} - 0 0";
        }
        Send(ChatPackets.Script(0, "laSkill" + learn), "(tutor skills)");
        // What each lesson builds on, so the window can say why Learn is refused before asking (Soldier96 rc6 SKILL-04):
        // "<skill> <required skill or * for any battle skill> <level>" for the lessons not learned yet that have one.
        string needs = string.Concat(Lessons.Where(lesson => SkillLevel(lesson.Key) <= 0 && (lesson.AnyBattleSkill || lesson.Requires.Length > 0))
            .Select(lesson => $" {lesson.Key} {(lesson.AnyBattleSkill ? "*" : lesson.Requires)} {lesson.RequiredLevel}"));
        Send(ChatPackets.Script(0, "laSkillNeed" + needs), "(tutor lesson requirements)");
        Send(ChatPackets.Script(0, "laAdvSkill" + promote), "(tutor promotions)");
        for (int i = 0; i < unique.Count; i++) Send(ChatPackets.Script(0, (i == 0 ? "laUSkill" : "laUSkill+") + unique[i]), "(tutor special skills)");
        Send(ChatPackets.Script(0, "laTitle" + titles), "(tutor titles)");
        SendResetList();
    }

    /// <summary>Highest special-skill level the tutor being talked to teaches (npcs.json StuntCap; any level elsewhere).</summary>
    private int TutorStuntCap() => Context.Data.Npcs.TryGetValue(TalkingTo, out NpcDefinition? tutor) ? tutor.StuntCap : Rule.Skills.StuntLevelMax;

    /// <summary>One rung of a skill's title ladder: the title, the skill level it needs, its fee and the reputation it brings.</summary>
    public readonly record struct SkillTitleStep(string Title, int Level, int Fee, int Reputation);

    /// <summary>
    /// The next title of a skill's ladder (SkillTitles, milestones Rule.Skills.TitleFees): the lowest one not held yet, null when
    /// the skill has none left. Titles are applied for in order, each at its milestone (Lv 11 Merchant, 3,500 silver).
    /// </summary>
    public SkillTitleStep? NextSkillTitle(string key)
    {
        SkillRules rules = Rule.Skills;
        IReadOnlyList<string> ladder = SkillTitles.Of(key);
        int tier = 0;
        foreach ((int level, int fee) in rules.TitleFees)
        {
            if (tier >= ladder.Count) break;
            string title = ladder[tier++];
            if (!Character.Titles.Contains(title)) return new SkillTitleStep(title, level, fee, rules.TitleReputation.GetValueOrDefault(level));
        }
        return null;
    }

    /// <summary>Silver for the next level: the price list, less what tuition credit covers.</summary>
    private int UniqueSkillCost(string key)
    {
        int price = Rule.Skills.StuntPrice(UniqueSkillLevel(key) + 1);
        return price - (int)Math.Clamp(Character.TuitionCredit, 0, price);
    }

    private int TutorOrder(UniqueSkillDefinition definition)
    {
        if (UniqueSkillLevel(definition.Key) > 0) return 0;
        if (definition.Active) return 1;
        return LoadStunts.Contains(definition.Key) || MaxSpStunts.Contains(definition.Key) || OtherWorkingStunts.Contains(definition.Key) ? 2 : 3;
    }

    private bool Pay(int price)
    {
        if (Money < price)
        {
            SystemMessage("Not enough coins to learn the skill/promote!");
            return false;
        }
        SetMoney(Money - price);
        return true;
    }

    private void TutorDone(string what)
    {
        Save();
        SendSkillState();
        SendTutorLists();
        RefreshStats();
        Log.Info(Tag, $"{Name} {what}");
    }

    // 0.70 systeminfo.ini maps [Upgrade] to the skill-up sound SE3009.
    // Send it only for a completed lesson, never for a skill table refresh.
    private void TutorUpgrade(string key, int level, bool promotion = false)
    {
        string name = Context.Data.NameOf(key);
        if (name == key || string.IsNullOrWhiteSpace(name)) name = "the skill";
        SystemMessage(promotion ? $"You promote {name} to phase 2." : $"You learn {name} level {level}.", SystemMessageKind.Upgrade);
    }

    private void LearnSkill(string key)
    {
        SkillLesson? lesson = Lessons.FirstOrDefault(candidate => candidate.Key == key);
        if (lesson == null || SkillLevel(key) > 0)
        {
            SystemMessage("You cannot learn that skill here.");
            return;
        }
        if (lesson.AnyBattleSkill && !BattleSkills.Any(skill => SkillLevel(skill) >= lesson.RequiredLevel))
        {
            SystemMessage($"Learning that skill requires one of the battle skills above Level {lesson.RequiredLevel - 1}. You can not learn this skill at present.");
            return;
        }
        if (lesson.Requires.Length > 0 && SkillLevel(lesson.Requires) < lesson.RequiredLevel)
        {
            // name the skill it builds on: "Learn does nothing" was all the player saw (Soldier96 rc6 SKILL-04)
            SystemMessage($"{Context.Data.NameOf(key)} builds on {Context.Data.NameOf(lesson.Requires)}: you have not reached Level {lesson.RequiredLevel} "
                + $"in it (yours: {SkillLevel(lesson.Requires)}). Come and learn it when you meet the requirement.");
            return;
        }
        if (!Pay(lesson.Price)) return;
        GrantSkill(key, 1);
        TutorDone($"learns {key}");
        TutorUpgrade(key, 1);
        OnLessonTaken(key);
        if (Recipes.All.Any(recipe => recipe.Category == key)) ResendRecipes();
    }

    /// <summary>
    /// Sets a skill to a level as a lesson would (the stunt and starter tool of a newly learned skill included), without price
    /// or tutor. Used by the tutor and by the GM command /skill (QA: weapon cursors, gathering).
    /// </summary>
    public void GrantSkill(string key, int level)
    {
        bool learned = SkillLevel(key) <= 0;
        int id = Context.Data.Creation.Skills.IndexOf(key);
        SkillEntry? entry = id >= 0 ? Character.Skills.FirstOrDefault(skill => skill.Id == id) : null;
        if (entry != null) entry.Level = level;
        else if (id >= 0) Character.Skills.Add(new SkillEntry { Id = id, Level = level });
        else Character.LearnedSkills[key] = level;
        if (!learned) return;
        if (Rule.Skills.GrantedStunts.TryGetValue(key, out string? stunt) && UniqueSkillLevel(stunt) == 0)
            Character.UniqueSkills.Add(new UniqueSkillEntry { Key = stunt, Level = 1, Paid = 0 });
        // The tutor hands over the basic tool only to a pupil who has none: a bought axe got the free one stacked onto it
        // (one slot, Amount 2), which the client showed as one axe until the next login ("the axe duplicates").
        if (Rule.Skills.GrantedTools.TryGetValue(key, out string? tool) && OwnedAnywhere(tool) == 0 && HasRoomFor(tool))
        {
            ReceiveIntoBag(tool, Context.Data.PhotoOf(tool), 1, "(tutor's tool)");
            SystemMessage($"The tutor gives you {WithArticle(ItemLabel(tool))} to start with.");
        }
        // ... and the drawing of the craft's first recipe (ru-forum 2007-07: "a sledgehammer and a recipe" [medium]).
        if (Recipes.All.Where(recipe => recipe.Category == key && recipe.Drawing.Length > 0).OrderBy(recipe => recipe.SkillLevel).ThenBy(recipe => recipe.Name, StringComparer.Ordinal).FirstOrDefault() is { } first
            && !Character.Drawings.Contains(first.Drawing) && OwnedAnywhere(first.Drawing) == 0 && HasRoomFor(first.Drawing))
        {
            ReceiveIntoBag(first.Drawing, Context.Data.PhotoOf(first.Drawing), 1, "(tutor's drawing)");
            SystemMessage($"The tutor gives you {WithArticle(ItemLabel(first.Drawing))}: right-click it in your bag to learn it.");
        }
    }

    private void PromoteSkill(string key)
    {
        int level = SkillLevel(key);
        if (level <= 0)
        {
            SystemMessage("That skill cannot be promoted.");
            return;
        }
        if (Character.AdvancedSkills.Contains(key))
        {
            SystemMessage("This skill is already phase 2 skill, can not be promoted!");
            return;
        }
        SkillRules rules = Rule.Skills;
        if (level < rules.PhaseOneCap)
        {
            SystemMessage($"This skill must reach level {rules.PhaseOneCap} before phase 2.");
            return;
        }
        if (Character.AdvancedSkills.Count >= rules.PromotedSkillLimit)
        {
            SystemMessage("You already have as many phase 2 skills as you can.");
            return;
        }
        int cost = PromotionCost(), place = PlaceFee(Character.AdvancedSkills.Count);
        if (!Pay(cost)) return;
        Character.PromotionFees += cost;
        if (cost < place) Character.PromotionCredit--;
        Character.AdvancedSkills.Add(key);
        TutorDone($"promotes {key}");
        TutorUpgrade(key, level, promotion: true);
    }

    private void LearnUniqueSkill(string key)
    {
        UniqueSkillDefinition? definition = UniqueSkillCatalog.FirstOrDefault(candidate => candidate.Key == key);
        if (definition == null || SkillLevel(definition.Skill) <= 0)
        {
            SystemMessage("No special skill available for the current skill.");
            return;
        }
        UniqueSkillEntry? entry = Character.UniqueSkills.FirstOrDefault(candidate => candidate.Key == key);
        int next = (entry?.Level ?? 0) + 1;
        if (next > StuntLevelMax(key) || next > TutorStuntCap())
        {
            SystemMessage("I have got no higher special skill to teach you now. You have to look for others.");
            return;
        }
        int needed = StuntSkillLevelFor(key, next);
        if (SkillLevel(definition.Skill) < needed)
        {
            SystemMessage(entry == null
                ? $"This stunt is not opened yet: the skill it belongs to must reach Level {needed}."
                : $"Insufficient level to upgrade the stunt: the skill it belongs to must reach Level {needed}.");
            return;
        }
        if (SkillPoints(definition.Skill) < 1)
        {
            SystemMessage("You need more skill points for this special skill!");
            return;
        }
        if (Money < UniqueSkillCost(key))
        {
            SystemMessage("Not enough silver coins to learn the special skill / promote.");
            return;
        }
        int tuition = UniqueSkillCost(key);
        long credit = Rule.Skills.StuntPrice(next) - tuition;
        SetMoney(Money - tuition);
        Character.TuitionCredit -= credit;
        if (entry == null) Character.UniqueSkills.Add(entry = new UniqueSkillEntry { Key = key, Level = 0, Paid = 0 });
        (long paid, long credited) = PaidFor(entry);
        (entry.Paid, entry.Credit) = (paid + tuition, credited + credit);
        entry.Level++;
        TutorDone($"raises {key} to {UniqueSkillLevel(key)}");
        TutorUpgrade(key, UniqueSkillLevel(key));
        OnLessonTaken(key);
    }

    private void ApplyForTitle(string key)
    {
        if (SkillLevel(key) <= 0 || SkillTitles.Of(key).Count == 0)
        {
            SystemMessage("No title available!");
            return;
        }
        if (NextSkillTitle(key) is not { } step)
        {
            SystemMessage("No higher title is open to you at present.");
            return;
        }
        if (SkillLevel(key) < step.Level)
        {
            SystemMessage($"The title [{step.Title}] needs the skill at Level {step.Level}.");
            return;
        }
        if (Money < step.Fee)
        {
            SystemMessage("Not enough silver coins to upgrade the title.");
            return;
        }
        SetMoney(Money - step.Fee);
        GrantTitle(step.Title);
        if (step.Reputation > 0) GainReputation(step.Reputation);
        SendTutorLists();
    }

    public void GrantTitle(string title)
    {
        if (Character.Titles.Contains(title)) return;
        Character.Titles.Add(title);
        Save();
        SendTable(GameTables.TitleList, Character.Titles.Select(name => new object[] { name }));
        SystemMessage($"You have earned the title {title}.", SystemMessageKind.Upgrade);
        Log.Info(Tag, $"{Name} earns the title {title}");
    }

    private void SetSkillLevel(string key, int level)
    {
        int id = Context.Data.Creation.Skills.IndexOf(key);
        SkillEntry? entry = id >= 0 ? Character.Skills.FirstOrDefault(skill => skill.Id == id) : null;
        if (entry != null) entry.Level = level;
        else if (Character.LearnedSkills.ContainsKey(key)) Character.LearnedSkills[key] = level;
    }

    /// <summary>The player a skill is meant for: the one this player keeps attacking, else, in a duel or the arena, the opponent
    /// he attacked last and still has as his target (he stepped back in between). Null when he fights no player.</summary>
    private ClientSession? SkillOpponent()
    {
        ClientSession? foe = AutoAttackPlayer
            ?? (CombatTarget == 0 ? null : Context.World.InScene(Scene, Copy).FirstOrDefault(s => s.ObjectId == CombatTarget && (DuelPartner == s || ArenaDirectory.Of(Context).Opponents(this, s))));
        return foe is { InWorld: true, Mover: not null } && Mover != null && MayAttackPlayer(foe, out _) ? foe : null;
    }

    /// <summary>
    /// A skill picks its enemy itself (the nearest, or all around): a city guard is one only for a captain the guards are after,
    /// or who set on this guard with the force attack. A skill used beside a guard struck him, turned the name pink and ended in
    /// prison (Soldier96 2026-12-26).
    /// </summary>
    private bool SkillMayStrike(MonsterDefinition monster)
        => !monster.Guard || _autoAttack == monster || GuardSelectState(monster) == HostileSelectState;

    /// <summary>Why a skill found nobody: the selected player is of the own team, or no enemy stands near.</summary>
    private string NoSkillTarget()
        => Team is { } team && team.Members.Any(m => m != this && m.ObjectId == SelectedPlayerId && m.Scene == Scene)
            ? "You cannot attack a member of your team."
            : "There is no enemy within reach.";

    private MonsterDefinition? SkillTarget()
    {
        // against a player the skill is his: a monster within reach took it instead (measured 2026-12-25)
        if (SkillOpponent() != null) return null;
        (float x, float z) = Mover!.Now();
        List<MonsterDefinition> near = Context.Data.Monsters.InScene(Scene)
            .Where(monster => MaySee(monster) && !Context.World.Monster(monster, Copy).Dead && SkillMayStrike(monster))
            .Where(monster => Distance(monster, x, z) <= StuntReach)
            .ToList();
        return near.FirstOrDefault(monster => monster.Id == CombatTarget) ?? near.MinBy(monster => Distance(monster, x, z));
    }

    private float Distance(MonsterDefinition monster, float x, float z)
    {
        MonsterState state = Context.World.Monster(monster, Copy);
        return MathF.Sqrt((state.X - x) * (state.X - x) + (state.Z - z) * (state.Z - z));
    }

    /// <summary>
    /// New captains carry a starter weapon (items.json StarterEquipment: the Old Cutlass, a sword) that asks for its weapon
    /// skill, but were born with bare hands only (InitialSkills), so the cutlass could not be worn and the first lesson cost
    /// 7000 silver against 1000 in the purse. A character without any weapon skill gets the starter weapon's skill at
    /// level 1. Idempotent: anyone who already has a weapon skill is left alone.
    /// </summary>
    private void GrantStarterWeaponSkill()
    {
        if (BattleSkills.Any(skill => skill != BareHands && SkillLevel(skill) > 0)) return;
        foreach (ItemStack item in Context.Data.Items.StarterEquipment)
        {
            string skill = ItemCatalog.Find(item.Name) is { } properties && properties.TryGetValue("NeedSkill", out object? needed) ? needed as string ?? "" : "";
            if (skill.Length == 0 || !BattleSkills.Contains(skill) || SkillLevel(skill) > 0) continue;
            int level = Math.Max(1, ItemCatalog.Number(item.Name, "NeedSkillLevel"));
            if (Context.Data.Creation.Skills.IndexOf(skill) is >= 0 and int id) Character.Skills.Add(new SkillEntry { Id = id, Level = level });
            else Character.LearnedSkills[skill] = level;
            Log.Info(Tag, $"{Name} gets {skill} {level} for the starter {item.Name}");
            return;
        }
    }

    /// <summary>"a Hammer", "an Inferior Hammer".</summary>
    private static string WithArticle(string label) =>
        (label.Length > 0 && "AEIOUaeiou".IndexOf(label[0]) >= 0 ? "an " : "a ") + label;
}
