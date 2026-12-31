using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Active equipment item skills (docs/buffs.md "Equipment item skills"): an article's skill whose 0.70 text gives a cooldown and
/// an SP cost ("Hidden Dragon (Rank 4): Increases health by 2000, defense by 200 ... Lasts 30 sec. 120 sec cooldown. Costs 100
/// SP.") is used, not worn. While it runs it is an ordinary buff (icon, seconds); when it ends the Max HP falls back and HP above
/// the new maximum is lost (RefreshStats clamps). Skills without a cooldown in their text stay worn stats.
/// <list type="bullet">
/// <item>Players (owner request 2026-12-23): no 0.70 control for it is known (suspend_goods.ini only names the skill and its
/// effect; skillitem.ini is the potion skills; the BBO research has nothing), so a worn piece's active skill becomes a row of
/// the UniqueSkill table after the learned stunts (Name = buff key, Level 1, Value = the On Land grid, Skill = the article):
/// the skills window, the Command window and the shortcut bar show and use it as a stunt ("UseUniqueSkill row"), the
/// cooldown runs on its icon ("UniqueSkillReload key ms") and "usEffect" gives its SP, cooldown and effect. It goes to a free
/// cell of the land bar when the piece is put on, and leaves the bar when it is taken off (offered again when worn again).
/// The cooldown belongs to the skill, not the piece: changing gear does not reset it.</item>
/// <item>Bots [server rule]: the server uses it for them, as a player would: a skill that guards (HP, defence, dodge, damage
/// reduction, parry) when a blow leaves the bot below ItemSkillGuardPercent of its HP, a skill that only strikes (attack,
/// hit, critical, damage) on its own blow; SP paid, cooldown kept. BossFightSim uses the same rule for its fighters.</item>
/// </list>
/// </summary>
public sealed partial class ClientSession
{
    public const int ItemSkillGuardPercent = 70;

    private readonly Dictionary<string, long> _itemSkillReady = new(StringComparer.Ordinal);

    /// <summary>The item skill rows last sent after the learned stunts of the UniqueSkill table (skill, article).</summary>
    private List<(BuffDefinition Skill, string Article)> _itemSkillRows = [];

    private readonly HashSet<string> _itemSkillEffectsSent = new(StringComparer.Ordinal);

    /// <summary>The active item skills of the worn, unbroken equipment (one per skill) with the article that gives it.</summary>
    public List<(BuffDefinition Skill, string Article)> WornItemSkills()
    {
        var skills = new List<(BuffDefinition, string)>();
        if (Context.Data.Buffs.ItemSkills.Count == 0 || Character.Bags == null || !Character.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)) return skills;
        foreach (ItemStack item in StatGear(worn)) // both hands' weapons; two alike give the skill once
        {
            if (!Context.Data.Buffs.ItemSkills.TryGetValue(item.Name, out string? key) || Context.Data.Buffs.Find(key) is not { Active: true } skill) continue;
            if (DurabilityMax(item.Name) > 0 && Durability(item) <= 0) continue;
            if (!skills.Any(entry => entry.Item1 == skill)) skills.Add((skill, item.Name));
        }
        return skills;
    }

    /// <summary>The active item skills of the worn, unbroken equipment (one per skill).</summary>
    public List<BuffDefinition> ActiveItemSkills() => WornItemSkills().Select(entry => entry.Skill).ToList();

    /// <summary>A skill that guards the wearer (the rest only strike).</summary>
    public static bool GuardingSkill(BuffDefinition skill)
        => skill.Effect("MaxHP") > 0 || skill.Effect("DF") > 0 || skill.Effect("Dodge") > 0 || skill.Effect("DamageReducePercent") > 0 || skill.Effect("Parry") > 0;

    /// <summary>Seconds until an item skill is ready again (0 when ready).</summary>
    public int ItemSkillCooldownLeft(string key)
        => _itemSkillReady.TryGetValue(key, out long ready) ? (int)Math.Max(0, Math.Ceiling((ready - GameClock.TickCount64) / 1000.0)) : 0;

    /// <summary>The UniqueSkill rows of the worn item skills, after the learned stunts.</summary>
    private IEnumerable<object[]> ItemSkillTableRows()
        => _itemSkillRows.Select(entry => new object[] { entry.Skill.Key, 1, GridOnLand, entry.Article });

    /// <summary>
    /// After a change of the worn gear (RefreshStats): when the worn active item skills differ from the rows sent, the
    /// UniqueSkill table is sent again, a new skill goes to a free cell of the land bar and a skill no longer worn leaves it.
    /// </summary>
    private void RefreshItemSkills()
    {
        if (IsBot) return;
        List<(BuffDefinition Skill, string Article)> now = WornItemSkills();
        if (now.Select(e => e.Skill.Key + "/" + e.Article).SequenceEqual(_itemSkillRows.Select(e => e.Skill.Key + "/" + e.Article))) return;
        List<string> gone = _itemSkillRows.Select(e => e.Skill.Key).Except(now.Select(e => e.Skill.Key)).ToList();
        _itemSkillRows = now;
        if (!InWorld) return;
        SendTable(ProgressTables.UniqueSkill, UniqueSkillTableRows(), true);
        SendItemSkillEffects();
        if (!_inventorySent || Character.SeaShortcuts == null) return;
        bool changed = false;
        foreach (string key in gone)
        {
            // the bar cell goes with the piece and is remembered (wherever the player had moved it); a skill the player had
            // taken off the bar stays off when the piece is worn again (its offer tag is kept)
            List<int> cells = Character.Shortcuts.Where(pair => pair.Value.Kind == SkillShortcutKind && pair.Value.Name == key).Select(pair => pair.Key).ToList();
            if (cells.Count == 0) continue;
            foreach (int slot in cells) Character.Shortcuts.Remove(slot);
            Character.ShortcutsOffered.RemoveWhere(tag => tag.StartsWith(ItemSkillCellTag(key), StringComparison.Ordinal));
            Character.ShortcutsOffered.Add(ItemSkillCellTag(key) + cells[0].ToString(System.Globalization.CultureInfo.InvariantCulture));
            Character.ShortcutsOffered.Remove(OfferTag(false, key));
            changed = true;
        }
        foreach ((BuffDefinition skill, string _) in now)
        {
            if (!Character.ShortcutsOffered.Add(OfferTag(false, skill.Key))) continue;
            string? remembered = Character.ShortcutsOffered.FirstOrDefault(tag => tag.StartsWith(ItemSkillCellTag(skill.Key), StringComparison.Ordinal));
            int wanted = remembered != null && int.TryParse(remembered[ItemSkillCellTag(skill.Key).Length..], out int cell) ? cell : -1;
            if (remembered != null) Character.ShortcutsOffered.Remove(remembered);
            if (Character.Shortcuts.Values.Any(entry => entry.Kind == SkillShortcutKind && entry.Name == skill.Key)) continue;
            if (PlaceShortcut(Character.Shortcuts, SkillShortcutKind, skill.Key, wanted))
            {
                changed = true;
                Log.Info(Tag, $"{Name}: item skill {skill.Key} put on the land bar");
            }
            else SystemMessage($"{skill.Title}: no free cell on the land bar; drag it there from the skills window.");
        }
        if (changed) SendShortcuts();
    }

    /// <summary>Remembers the land bar cell of an item skill while its piece is off (ShortcutsOffered "IS:key@cell").</summary>
    private static string ItemSkillCellTag(string key) => "IS:" + key + "@";

    /// <summary>"usEffect" for the worn item skills (SP, cooldown, one level with its effect) for their tooltips.</summary>
    private void SendItemSkillEffects()
    {
        foreach ((BuffDefinition skill, string article) in _itemSkillRows)
        {
            if (!_itemSkillEffectsSent.Add(skill.Key)) continue;
            string effect = ItemSkillEffectText(skill);
            Send(ChatPackets.Script(0, $"usEffect {skill.Key} {article} {skill.SpCost} {skill.Cooldown} 1 0 0 {ScriptText.Token(effect)}"), "(item skill effect)");
        }
    }

    /// <summary>The effect line of an item skill: its stat effects and duration ("Max HP +2000, DF +200 ... for 30 s").</summary>
    public static string ItemSkillEffectText(BuffDefinition skill)
    {
        var parts = new List<string>();
        foreach ((string stat, int value) in skill.Effects)
        {
            if (value == 0) continue;
            string sign = value > 0 ? "+" : "";
            parts.Add(stat switch
            {
                "MaxHP" => $"Max HP {sign}{value}",
                "MaxSP" => $"Max SP {sign}{value}",
                "AT" => $"attack {sign}{value}",
                "DF" => $"defence {sign}{value}",
                "Dodge" => $"dodge {sign}{value}",
                "Hit" => $"hit {sign}{value}",
                "Parry" => $"parry {sign}{value}",
                "DamageReducePercent" => $"damage taken -{value} %",
                "DamagePercent" => $"damage dealt {sign}{value} %",
                "CritPercent" => $"critical chance {sign}{value} %",
                _ => $"{stat} {sign}{value}",
            });
        }
        return (parts.Count > 0 ? string.Join(", ", parts) : skill.Title) + $" for {skill.Seconds} s (worn equipment)";
    }

    /// <summary>"UseUniqueSkill row" on an item skill row (row = index among the item skill rows).</summary>
    private void UseItemSkillRow(int index)
    {
        if (index < 0 || index >= _itemSkillRows.Count) return;
        BuffDefinition skill = _itemSkillRows[index].Skill;
        if (Hp <= 0 || !InWorld) return;
        if (AtSea && !InBoardingFight)
        {
            SystemMessage("That equipment skill can only be used on land or in a boarding fight.");
            return;
        }
        if (!ActiveItemSkills().Contains(skill))
        {
            SystemMessage("You are no longer wearing the piece with that skill.");
            return;
        }
        int left = ItemSkillCooldownLeft(skill.Key);
        if (left > 0)
        {
            SystemMessage($"That skill is ready again in {left} seconds.");
            return;
        }
        if (Sp < skill.SpCost)
        {
            SystemMessage($"That skill needs {skill.SpCost} SP.");
            return;
        }
        if (!ApplyBuff(skill.Key, skill.Seconds, "item skill")) return;
        SetSp(Sp - skill.SpCost);
        if (Character.Overland is { } road) road.GearIdle = 0;
        _itemSkillReady[skill.Key] = GameClock.TickCount64 + skill.Cooldown * 1000L;
        Send(ChatPackets.Script(0, $"UniqueSkillReload {skill.Key} {skill.Cooldown * 1000}"), "(item skill cooldown)");
        Log.Info(Tag, $"{Name} uses item skill {skill.Key}");
    }

    /// <summary>Bots only (players use the skills themselves): uses the ready active item skills that fit the moment:
    /// struck = a blow was taken, else the wearer strikes.</summary>
    public void UseItemSkills(bool struck)
    {
        if (!IsBot || Hp <= 0 || AtSea) return;
        if (struck && Hp * 100L >= MaxHp * (long)ItemSkillGuardPercent) return;
        List<BuffDefinition> skills = ActiveItemSkills();
        if (skills.Count == 0) return;
        long now = GameClock.TickCount64;
        foreach (BuffDefinition skill in skills)
        {
            if (GuardingSkill(skill) != struck || HasBuff(skill.Key) || Sp < skill.SpCost) continue;
            if (_itemSkillReady.TryGetValue(skill.Key, out long ready) && now < ready) continue;
            if (!ApplyBuff(skill.Key, skill.Seconds, "item skill")) continue;
            SetSp(Sp - skill.SpCost);
            _itemSkillReady[skill.Key] = now + skill.Cooldown * 1000L;
        }
    }
}
