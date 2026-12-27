using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The work and trade stunts that had no effect (docs/special-skills.md, audit of 2026-12-12): Urgent Repair
/// (US_SHIPBUILDING4), Vendition (US_STALL), Lumber Study / Ore Study (US_LUMBER2 / US_MINING2), Fishing Net Maintenance
/// (US_HALIEUTICS3, with the fishing nets themselves), Poisoning (US_TOXIC) and Blood Rage (US_EXCITE). The texts are the
/// 0.70 Suspend.ini hover lines (data/game/generated/catalog-tooltips.json); numbers no source gives are marked [estimate].
/// </summary>
public sealed partial class ClientSession
{
    // ------------------------------------------------------------------ Urgent Repair (US_SHIPBUILDING4)

    /// <summary>
    /// How long after grappling hooks fly (this ship boarding or being boarded, by a player or an NPC boarding party) the
    /// ship counts as being in a boarding fight. 0.70 had a boarding scene ("Can be only used in the scene of grasping",
    /// Suspend.ini US_SHIPBUILDING4); this server resolves a boarding at once, so the fight is this window [server].
    /// </summary>
    public const int BoardingFightSeconds = 30;

    /// <summary>Urgent Repair lasts 10 s (research_2007 sec3_stunts "Restores 5% hull/sec for 10s (boarding scene only)",
    /// fandom / Sina 2005 / 17173 [high]).</summary>
    public const int UrgentRepairSeconds = 10;

    private long _boardingUntil;

    /// <summary>The ship is in a boarding fight (see <see cref="BoardingFightSeconds"/>).</summary>
    public bool InBoardingFight => AtSea && !SeaSunk && GameClock.TickCount64 < _boardingUntil || OnBoardingDeck;

    /// <summary>Grappling hooks fly between this ship and another: the boarding fight starts (or goes on).</summary>
    public void MarkBoardingFight() => _boardingUntil = GameClock.TickCount64 + BoardingFightSeconds * 1000L;

    /// <summary>Hull share (permille of the hull) Urgent Repair restores each second: 5 % at level 1 (research_2007
    /// sec3_stunts [high]); Suspend.ini says the amount "depends on the level of the skill", +0.5 % a level above 1
    /// [estimate].</summary>
    public static int UrgentRepairPermille(int level) => 50 + 5 * Math.Max(0, level - 1);

    /// <summary>
    /// Urgent Repair (US_SHIPBUILDING4, Suspend.ini: "It will consume 100 SP. Active skill, after using it, it can keep the
    /// durability of your ship recovering to a certain state. The amount of durability recovered is depends on the level of
    /// the skill. Can be only used in the scene of grasping" [client text]): in a boarding fight, the hull mends
    /// <see cref="UrgentRepairPermille"/> a second for <see cref="UrgentRepairSeconds"/> s, each mend a green "+N" over the
    /// ship like Combat repairing's. No clip or particle effect: the 0.70 files give the stunt none (no ActGroup, sound.ini
    /// or SpecialEffect.ini entry names it) [client].
    /// </summary>
    private bool UrgentRepair(int level)
    {
        if (ShipHull >= ShipHullMax)
        {
            SystemMessage("Your ship needs no repair.");
            return false;
        }
        int scene = Scene;
        int permille = UrgentRepairPermille(level);
        for (int tick = 1; tick <= UrgentRepairSeconds; tick++)
        {
            Sea.Later(tick, () =>
            {
                // at sea, or on the boarding deck for the ship held alongside (the retained ship: research HANDOVER 3)
                if (!InWorld || !(AtSea || OnBoardingDeck) || Scene != scene || SeaSunk || ShipHull >= ShipHullMax) return;
                int before = ShipHull;
                SetShipHull(ShipHull + Math.Max(1, ShipHullMax * permille / 1000));
                if (ShipHull > before) Send(ChatPackets.FloatingText(ProtocolConstants.SelfObjectId, $"+{ShipHull - before}", HealColour), "(urgent repair)");
            });
        }
        SystemMessage("Your carpenters rush to stop the leaks while the crews fight on deck.");
        return true;
    }


    // ------------------------------------------------------------------ Vendition (US_STALL)

    /// <summary>Articles a stall sells (and buys) without Vendition: the 4 the server always sent [server].</summary>
    public const int StallBaseLimit = 4;

    /// <summary>
    /// Vendition (US_STALL, Suspend.ini: "Passive Skill. After this is improved, you can sell or buy more kinds of items"
    /// [client text]; research_2007 sec3_stunts "Increases player booth/stall buy &amp; sell slots" [high]; IGG forum booth
    /// guide 2007: "items a booth can list grow with the Eloquence stunt Vendition, Eloquence clothes and booth rebuilds"
    /// [medium-high]): one more kind to sell and one more to buy a level [estimate: the step is not published], at most the
    /// booth's slots. The client's booth window (dlgBooth) counts against StallSellMax / StallBuyMax itself, so both go to it.
    /// </summary>
    public int StallSellLimit => Math.Min(StallSlots, StallBaseLimit + UniqueSkillLevel("US_STALL") + WornSum("AddStallSellMax"));

    /// <summary>As above. The Eloquence outfits add 1 to 10 of each while worn (Almanac 1.09, 2008: "Booth Slots +N"; the 0.70 tooltip has a
    /// line for each side), one body slot, so they never add up.</summary>
    public int StallBuyLimit => Math.Min(StallSlots, StallBaseLimit + UniqueSkillLevel("US_STALL") + WornSum("AddStallBuyMax"));

    private void RefreshStallLimits()
    {
        if (Properties.Int("StallSellMax", StallBaseLimit) != StallSellLimit) SetKnownProperty("StallSellMax", StallSellLimit);
        if (Properties.Int("StallBuyMax", StallBaseLimit) != StallBuyLimit) SetKnownProperty("StallBuyMax", StallBuyLimit);
    }

    // ------------------------------------------------------------------ Lumber Study / Ore Study (US_LUMBER2 / US_MINING2)

    /// <summary>
    /// The gathering stunt that opens the material levels of a skill: Ore Study (US_MINING2, Suspend.ini: "Passive Skill,
    /// increase collectable Ore Level, upgrade the Special Skill before mining Ores of higher Levels") and Lumber Study
    /// (US_LUMBER2, the same for logs) [client text]; Botany Study does it for seeds (ClientSession.Farming). Null: the skill
    /// has none (fishing).
    /// </summary>
    public static string? StudyStunt(string skill) => skill switch
    {
        "SKILL_MINING" => "US_MINING2",
        "SKILL_LUMBER" => "US_LUMBER2",
        _ => null,
    };

    /// <summary>Highest material level the study lets this player gather: a level-L ore or log needs the study at level L, as a
    /// level-L seed needs Botany Study L [client text; the one-to-one step follows Botany Study, estimate]. Level 1 is always
    /// open (the study comes with the skill, GrantedStunts); no study: no limit.</summary>
    public int GatherStudyLevel(string skill) => StudyStunt(skill) is { } key ? Math.Max(1, UniqueSkillLevel(key)) + (KnowsGathering(skill) ? 1 : 0) : int.MaxValue;

    /// <summary>
    /// The route window's knowledge stunts (WORK_MAKE_*, "Highest Level:1", Make points) and the skill each serves. Their 0.70
    /// tooltips: "Enables you to pick up metal mines / non-metal mines / gather hardwood / soft wood / plant high-level textile
    /// plants / medical herbs / catch high-level aquatic products" and "Enables you to produce falchions, swords and axes / guns,
    /// cannons and ammunitions / amours, rams and grapplings / figureheads, sails ... / heavy armor / light armor / potions /
    /// chemical products" [client]. The client gives no numbers; Reborn reads them as [server]: a gathering knowledge opens one
    /// material level above the study stunt (with Metal Mine Knowledge, Ore Study 9 is enough for the top ore, Black Gold
    /// Ore, level 10), a crafting knowledge adds RecipeRules.KnowledgeSuccessPercent to that craft's success.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> KnowledgeStunts = new Dictionary<string, string[]>
    {
        ["SKILL_MINING"] = ["WORK_MAKE_METAL", "WORK_MAKE_METAL_NON"],
        ["SKILL_LUMBER"] = ["WORK_MAKE_WOOD_HARD", "WORK_MAKE_WOOD_CORK"],
        [PlantingSkill] = ["WORK_MAKE_TEXTILE", "WORK_MAKE_DRUGGERY"],
        ["SKILL_HALIEUTICS"] = ["WORK_MAKE_FISHERY"],
        ["SKILL_FOUNDRY"] = ["WORK_MAKE_WEAPON_COLD", "WORK_MAKE_WEAPON_HOT", "WORK_MAKE_ARMOR_HEAVY"],
        ["SKILL_SEWING"] = ["WORK_MAKE_ARMOR_LIGHT"],
        ["SKILL_SHIPBUILDING"] = ["WORK_MAKE_SHIP_ARMS", "WORK_MAKE_SHIP_EQUIP"],
        ["SKILL_ALCHEMY"] = ["WORK_MAKE_LIQUID_MEDICINE", "WORK_MAKE_CHEMISTRY_ITEM"],
    };

    /// <summary>True when the player learned one of the skill's knowledge stunts (KnowledgeStunts).</summary>
    public bool KnowsGathering(string skill)
        => KnowledgeStunts.TryGetValue(skill, out string[]? keys) && keys.Any(k => WorkStuntLevel(k) > 0);

    // ------------------------------------------------------------------ Fishing Net Maintenance (US_HALIEUTICS3)

    /// <summary>The three 0.70 fishing nets, as the client names them (suspend_goods.ini: "Necessity for fishing,
    /// unrepairable." on each [client]): Inferior Fishing Net (levels 1-3), Fishing Net (S/Fishnet, 4-7) and High-level Fishing
    /// Net (8-10) (vc.woniu.com 2008 tool table [medium]).</summary>
    public static readonly string[] FishingNets = ["IDName00003395", "S/Fishnet", "IDName00003396"];

    /// <summary>A fishing net: a gathering tool for Fishing (itemprops GatherSkill).</summary>
    public static bool FishingNet(string name) => ItemCatalog.Text(name, "GatherSkill") == "SKILL_HALIEUTICS";

    // ------------------------------------------------------------------ Poisoning (US_TOXIC) and Blood Rage (US_EXCITE)

    /// <summary>
    /// Poisoning (US_TOXIC, Suspend.ini: "After the skill is improved, the effective time of antidotes and poisons will last
    /// longer" [client text]): the Poison stunt's blows (US_ALCHEMY4) go on longer, 10 % more a level [estimate], so 5 blows
    /// become 10 at level 10.
    /// </summary>
    public static int PoisonTicksFor(int poisoning) => PoisonTicks * (10 + Math.Max(0, poisoning)) / 10;

    /// <summary>... and an antidote keeps working after the cure: no new poison takes for 10 s a level of Poisoning
    /// [estimate]. Without the stunt the antidote only cures (the server's rule before).</summary>
    public const int AntidoteWardSecondsPerLevel = 10;

    private long _detoxUntil;

    /// <summary>An antidote's ward is running: poison debuffs do not take.</summary>
    public bool Detoxed => GameClock.TickCount64 < _detoxUntil;

    private void StartAntidoteWard()
    {
        int seconds = AntidoteWardSecondsPerLevel * UniqueSkillLevel("US_TOXIC");
        if (seconds <= 0) return;
        _detoxUntil = GameClock.TickCount64 + seconds * 1000L;
        SystemMessage($"Your knowledge of poisons keeps the antidote working for {seconds} seconds.");
    }

    /// <summary>
    /// Blood Rage (US_EXCITE, Suspend.ini: "After the skill is improved, the effective time of Incitantia will last longer"
    /// [client text]): +10 s a level (research_2007 sec3_stunts: Blood Rage "10s/lv", Incitantia duration [medium]: the row
    /// mixes the 2005 active stunt with the 0.70 passive one).
    /// </summary>
    public const int BloodRageSecondsPerLevel = 10;
}
