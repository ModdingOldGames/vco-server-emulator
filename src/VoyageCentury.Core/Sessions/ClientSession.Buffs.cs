using OpenVCO.Formats.I18n;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// Buffs and debuffs (docs/buffs.md). The client keeps a text table 10 per object (wn_3dwnd StateMan, RE): the script verb
/// "ut 10\b&lt;Buffs.ini key&gt;\b&lt;level&gt;\b&lt;seconds&gt;" (object id of the 0x1b message = the buffed object) adds or updates a row, the
/// state view of that object draws interface\state icon, Buffs_suspend.ini hover text and the seconds left (counted down
/// by the client); "dt 10\b&lt;key&gt;" removes it, "ct 10" clears the object's rows. Selecting a target makes the client send
/// "csBuffTable", answered with the target's rows. Effects and durations come from buffs.json (client text, parsed).
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>The client's buff table (wn_3dwnd table 10: 3 columns, keyed by object and key) [RE].</summary>
    public const int BuffTable = 10;

    private sealed class ActiveBuff
    {
        public required BuffDefinition Definition { get; init; }
        /// <summary>GameClock.TickCount64 when it ends (online time), or unix seconds for real-time buffs.</summary>
        public long Ends { get; set; }
        public int Stacks { get; set; } = 1;
        public string Source { get; set; } = "";
        public int Age { get; set; }
        public int HealingPerSecond { get; set; }
        public Dictionary<string, int>? StuntEffects { get; set; }

        public int Effect(string stat) => StuntEffects?.GetValueOrDefault(stat) ?? Definition.Effect(stat);
        /// <summary>It lasts to the end of the overland expedition; Ends counts only after it (ClientSession.RoadEffects.cs).</summary>
        public bool Road { get; set; }
        public string Why { get; set; } = "";
        /// <summary>The order in which the road's effects were taken: a dictionary does not keep it.</summary>
        public int Turn { get; set; }
        /// <summary>Damage a "Shield" buff has absorbed so far.</summary>
        public int Absorbed { get; set; }
        /// <summary>Share of the buff's Shield amount it absorbs (Strengthens Defense raises the Guard stunt's).</summary>
        public int ShieldPercent { get; set; } = 100;
    }

    private readonly Dictionary<string, ActiveBuff> _buffs = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Most stacks of one buff (repeated doses add up to this many times the effect) [server].</summary>
    public const int MaxBuffStacks = 3;

    public IReadOnlyCollection<string> BuffKeys => _buffs.Keys;

    public bool HasBuff(string key) => _buffs.ContainsKey(key);

    public int BuffSecondsLeft(string key) => _buffs.TryGetValue(key, out ActiveBuff? buff) ? SecondsLeft(buff) : 0;

    public int BuffStacks(string key) => _buffs.TryGetValue(key, out ActiveBuff? buff) ? buff.Stacks : 0;

    /// <summary>Sum of one parsed effect over the active buffs (stacks multiply).</summary>
    public int BuffEffect(string stat)
    {
        (int up, int down, int road) = BuffParts(stat);
        // what an expedition has left in him and another buff of the same kind do not add up: the stronger one holds
        return up + down + (road > 0 ? Math.Max(0, road - up) : Math.Min(0, road - down)) + RouteEffect(stat) + ItemSkillEffect(stat);
    }

    /// <summary>The effects a task gives for an hour (QuestDefinition.RewardBuff): against a medicine for the same value they do not add up,
    /// the stronger one counts.</summary>
    private static readonly HashSet<string> TaskEffects = ["BF1005", "BF1006", "BF1007", "BF1008", "BF1009", "BF1010"];

    private (int Up, int Down, int Road) BuffParts(string stat)
    {
        int up = 0, down = 0, road = 0, task = 0, medicine = 0;
        foreach (ActiveBuff buff in _buffs.Values)
        {
            int effect = buff.Effect(stat) * buff.Stacks;
            if (effect == 0) continue;
            if (buff.Definition.Key.StartsWith("ROAD_", StringComparison.Ordinal)) road += effect;
            else if (effect > 0 && TaskEffects.Contains(buff.Definition.Key)) task = Math.Max(task, effect);
            else if (effect > 0)
            {
                up += effect;
                if (buff.Definition.Items.Count > 0) medicine += effect;
            }
            else down += effect;
        }
        return (up + Math.Max(0, task - medicine), down, road);
    }

    /// <summary>The percent of a stat that also has buffs in points (a potion's defence +60): against the road's percent those count by what they
    /// make of <paramref name="value"/>, so that there, too, only the stronger one holds.</summary>
    private int BuffPercent(string stat, double value, double each = 1)
    {
        int percent = BuffEffect(stat + "Percent");
        (int up, _, int road) = BuffParts(stat + "Percent");
        int over = road - up; // the part of the percent that is the road's
        int flat = BuffParts(stat).Up;
        if (over <= 0 || flat <= 0) return percent;
        if (value <= 0) return percent - over; // he has nothing of his own the percent could raise: only the points count
        double points = flat * each * 100 / value;
        return percent - (int)Math.Round(Math.Min(over, points));
    }

    /// <summary>
    /// Stat effects of the item skills of the worn equipment (0.70 suspend_goods.ini "Skill:" lines -> buffs.json ItemSkills;
    /// e.g. the dragon squama armours' Flying / Soaraway Dragon: +3000 / +4000 HP, +200 / +300 defence). Only stats: the
    /// skill buff's flags and procs are not the wearer's. Broken articles give nothing.
    /// </summary>
    public int ItemSkillEffect(string stat)
    {
        if (Context.Data.Buffs.ItemSkills.Count == 0 || Character.Bags == null || !Character.Bags.TryGetValue(ViewId.Equipped, out Dictionary<int, ItemStack>? worn)) return 0;
        int total = 0;
        foreach (ItemStack item in StatGear(worn))
        {
            if (!Context.Data.Buffs.ItemSkills.TryGetValue(item.Name, out string? key) || Context.Data.Buffs.Find(key) is not { } skill || skill.Active) continue;
            if (DurabilityMax(item.Name) > 0 && Durability(item) <= 0) continue;
            total += skill.Effect(stat);
        }
        return total;
    }

    private bool BuffFlag(string flag) => _buffs.Values.Any(buff => buff.Definition.Has(flag));

    public bool Stunned => BuffFlag("Stun") || GameClock.TickCount64 < BossSleepUntil;

    public bool KeepsItemsOnDeath => BuffFlag("KeepItems");

    private static int SecondsLeft(ActiveBuff buff)
        => buff.Road ? buff.Definition.Seconds : (int)Math.Max(0, buff.Definition.RealTime
            ? buff.Ends - GameClock.UnixSeconds
            : (buff.Ends - GameClock.TickCount64 + 999) / 1000);

    private static long EndOf(BuffDefinition definition, int seconds)
        => definition.RealTime ? GameClock.UnixSeconds + seconds : GameClock.TickCount64 + seconds * 1000L;

    /// <summary>
    /// Applies a buff. A debuff is refused while an "Immune" buff runs; a "Cleanse" buff removes every debuff first. The same
    /// buff again refreshes the duration (the longer of the two) and adds a stack up to <see cref="MaxBuffStacks"/> when
    /// <paramref name="stack"/> [server rule]; different buffs on the same stat add up. <paramref name="byPlayer"/>: another
    /// player causes it, against whom a "NotInPvp" immunity (Gingerbread) does not help.
    /// </summary>
    public bool ApplyBuff(string key, int seconds = 0, string source = "", bool stack = false, bool byPlayer = false)
    {
        BuffDefinition? definition = Context.Data.Buffs.Find(key);
        if (definition == null || !InWorld) return false;
        if (definition.Debuff && _buffs.Values.Any(b => b.Definition.Has("Immune") && !(byPlayer && b.Definition.Has("NotInPvp")))) return false;
        // an antidote's ward (Poisoning, US_TOXIC) keeps new poison off
        if (definition.Debuff && definition.Has("Poison") && Detoxed) return false;
        // Same-line buffs (one title, different ranks: "Deadly Sword (Rank 3)"): a stronger or equal rank replaces the active
        // one, a weaker one fails; different lines stack (research secF #7 [high]).
        if (Context.Data.Research070.Buffs.SameLineReplacesWeaker && BuffRank(definition.Title) is int rank)
        {
            string line = BuffLine(definition.Title);
            ActiveBuff? same = _buffs.Values.FirstOrDefault(b => b.Definition.Key != definition.Key && BuffRank(b.Definition.Title) is not null && BuffLine(b.Definition.Title) == line);
            if (same != null)
            {
                if (BuffRank(same.Definition.Title) > rank) return false;
                RemoveBuff(same.Definition.Key);
            }
        }
        if (definition.Has("Cleanse")) CleanseDebuffs();
        int duration = seconds > 0 ? seconds : definition.Seconds;
        foreach ((string stat, int amount) in definition.Instant)
        {
            if (stat.StartsWith("Exp:", StringComparison.Ordinal))
            {
                // "Gives the user 300000 Profession Exp" (Maltese Glory): Exp:PROFESSION is vocation experience
                if (stat == "Exp:PROFESSION") GainVocationExperience(amount);
                else GainSkillExperience(stat[4..], amount);
                continue;
            }
            // Route passives: First-aid Master (medic and sailor kits), Repair Master (repair kits), Medical Knowledge (healing stunts).
            int bonus = source.StartsWith("article", StringComparison.Ordinal)
                ? stat is "HP" or "Sailors" ? BuffEffect("MedicKitPercent") : stat is "Hull" or "Sail" ? BuffEffect("RepairKitPercent") : 0
                : source.Contains("stunt", StringComparison.Ordinal) && stat == "HP" ? BuffEffect("HealingPercent") : 0;
            if (amount < 0) bonus = 0; // a price in health (Poisoning Potion), nothing a medic's skill raises
            int hp = Hp, sp = Sp;
            ApplyBuffAmount(stat, amount * (100 + bonus) / 100);
            if (Hp > hp) ShowHeal(Hp - hp);
            if (Sp > sp) ShowHeal(Sp - sp, sp: true);
        }
        if (definition.InstantOnly) return true;
        if (_buffs.TryGetValue(definition.Key, out ActiveBuff? active))
        {
            if (stack) active.Stacks = Math.Min(MaxBuffStacks, active.Stacks + 1);
            active.Ends = Math.Max(active.Ends, EndOf(definition, duration));
        }
        else
        {
            active = new ActiveBuff { Definition = definition, Ends = EndOf(definition, duration), Source = source };
            _buffs[definition.Key] = active;
        }
        ShowBuff(active, replace: true);
        if (BuffChangesStats(definition)) RefreshStats();
        Log.Debug(Tag, $"buff {definition.Key} ({definition.Title}) {SecondsLeft(active)} s, x{active.Stacks} from {source}");
        return true;
    }

    private static readonly System.Text.RegularExpressions.Regex RankPattern =
        new(@"\(?\b(?:rank|level|lv)\.?\s*(\d+)\b\)?", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Rank of a buff title ("Deadly Sword (Rank 3)", "Savage Totems lv2", "Level 1 shooting accuracy skill"), or null.</summary>
    public static int? BuffRank(string title)
        => RankPattern.Match(title) is { Success: true } m ? int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : null;

    /// <summary>The buff's line: its title without the rank, lower case.</summary>
    public static string BuffLine(string title) => System.Text.RegularExpressions.Regex.Replace(RankPattern.Replace(title, " "), @"\s+", " ").Trim().ToLowerInvariant();

    public bool RemoveBuff(string key)
    {
        if (!_buffs.Remove(key, out ActiveBuff? buff)) return false;
        SendBuffRow(buff, remove: true);
        if (BuffChangesStats(buff.Definition)) RefreshStats();
        return true;
    }

    public int CleanseDebuffs()
    {
        List<string> debuffs = _buffs.Values.Where(buff => buff.Definition.Debuff).Select(buff => buff.Definition.Key).ToList();
        foreach (string key in debuffs) RemoveBuff(key);
        return debuffs.Count;
    }

    private static bool BuffChangesStats(BuffDefinition definition)
        => definition.Effects.Keys.Any(stat => stat is "AT" or "DF" or "Dodge" or "Hit" or "MaxHP" or "MaxSP" or "ATPercent" or "DFPercent"
            or "DodgePercent" or "HitPercent" or "MaxHPPercent" or "MaxSPPercent");

    /// <summary>Uses an article whose effect is a buff (buffs.json Items); false when the article has no buff.</summary>
    private bool TryUseBuffItem(int index, ItemStack item)
    {
        BuffDefinition? definition = Context.Data.Buffs.ForItem(item.Name);
        if (definition == null) return false;
        if (definition.Instant.ContainsKey("Hull") && !AtSea)
        {
            SystemMessage("This can only be used on your ship at sea.");
            return true;
        }
        if (definition.Instant.TryGetValue("HP", out int health) && health < 0 && Hp <= -health)
        {
            SystemMessage("You do not have enough health for this article.", SystemMessageKind.Prompt);
            return true;
        }
        // nothing to restore: the kit stays in the bag, as a potion does at full health
        if (definition.InstantOnly && definition.Instant.Keys.All(stat => stat == "HP") && Hp >= MaxHp)
        {
            SystemMessage("You are already at full health.");
            return true;
        }
        if (definition.InstantOnly && definition.Instant.ContainsKey("Hull") && ShipHull >= ShipHullMax && ShipSail >= FleetSailMax)
        {
            SystemMessage("Your ship needs no repairs.");
            return true;
        }
        if (ItemCooling(item.Name)) return true;
        int seconds = BuffSecondsFor(item.Name, definition);
        // Blood Rage (US_EXCITE): Incitantia last longer (ClientSession.ProfessionStunts).
        if (seconds > 0) seconds += BloodRageSecondsPerLevel * UniqueSkillLevel("US_EXCITE");
        ApplyBuff(definition.Key, seconds, "article " + item.Name);
        if (definition.Has("Party")) SharePartyBuff(definition, item.Name);
        SystemMessage($"{BuffName(definition)}: {(definition.Text.Length > 0 ? EffectText(definition.Text) : Tr("in effect"))}");
        StartItemCooling(item.Name);
        TakeFromBag(index, 1, "(buff article used)");
        Save();
        Log.Info(Tag, $"{Name} uses {item.Name} -> buff {definition.Key}");
        return true;
    }

    /// <summary>Windspeed Medicine works for "all teammates ... in the same scene" [article text]: the same instance copy, on
    /// land or at sea like the user, and alive.</summary>
    private void SharePartyBuff(BuffDefinition definition, string article)
    {
        foreach (ClientSession mate in Team?.Members.Where(m => m != this && m.InWorld && m.Hp > 0 && m.Scene == Scene && m.Copy == Copy && m.AtSea == AtSea).ToList() ?? [])
            if (mate.ApplyBuff(definition.Key, 0, "article " + article))
                mate.SystemMessage($"{Name} shares {mate.BuffName(definition)} with the party.");
    }

    /// <summary>Incitantia come in three strengths of one buff: the stronger the longer [server].</summary>
    private static int BuffSecondsFor(string item, BuffDefinition definition) => item switch
    {
        "IDName00003661" => 60,
        "IDName00003663" => 120,
        "IDName00003665" => 180,
        _ => 0,
    };

    /// <summary>Once a second: expiry, periodic effects, automatic practice.</summary>
    private void TickBuffs()
    {
        if (_buffs.Count == 0) return;
        if (_buffs.Values.Any(b => b.Road) && !OnTheRoadNow) EndRoadEffects();
        foreach (ActiveBuff buff in _buffs.Values.ToList())
        {
            if (SecondsLeft(buff) <= 0)
            {
                RemoveBuff(buff.Definition.Key);
                SystemMessage($"{BuffName(buff.Definition)} has worn off.");
                continue;
            }
            buff.Age++;
            if (buff.HealingPerSecond > 0 && buff.Age <= 15 && Hp > 0 && !AtSea)
                RestorePartyHp(buff.HealingPerSecond);
            foreach (BuffTick tick in buff.Definition.Ticks)
                if (tick.Every > 0 && buff.Age % tick.Every == 0) ApplyBuffAmount(tick.Stat, tick.Amount * buff.Stacks);
            // Ignite / Chaos / Leak (sea battle accidents) hurt the ship every second (ClientSession.SeaWeapons.cs).
            SeaAccidentTick(buff.Definition.Key, buff.Stacks);
            if (Hp <= 0) break;
        }
    }

    /// <summary>An effect's title in this player's language.</summary>
    private string BuffName(BuffDefinition definition) => definition.Title.Length > 0 ? EffectText(definition.Title).TrimEnd('.', '。') : definition.Key;

    /// <summary>A title or description out of the 0.70 effect list. Those are kept in the hover table, by their text with a hole
    /// for every number, as the client looks them up for the effect's tip.</summary>
    private string EffectText(string english) => English ? english : HoverText.Translate(Text, english, _ => "") ?? Text.Translate(english);

    private void ApplyBuffAmount(string stat, int amount)
    {
        if (amount == 0) return;
        switch (stat)
        {
            case "HP":
                if (Hp > 0) SetHp(Math.Max(1, Hp + amount));
                break;
            case "SP":
                SetSp(Math.Clamp(Sp + amount, 0, MaxSp));
                break;
            case "Hull":
                if (!AtSea || SeaSunk) break;
                if (amount > 0) SetShipHull(ShipHull + amount);
                else if (HarmShip(-amount, 0, 0, boarding: false)) LoseShip("the sea");
                break;
            case "Sail":
                if (!AtSea || SeaSunk) break;
                SetShipSail(ShipSail + amount);
                break;
            case "Sailors":
                if (!AtSea || SeaSunk) break;
                if (amount > 0) SetSailors(Character.Sailors + amount, Character.SailorsWounded);
                else
                {
                    int hurt = Math.Min(-amount, Math.Max(0, Character.Sailors - 1));
                    SetSailors(Character.Sailors - hurt, Character.SailorsWounded + hurt);
                }
                break;
        }
    }

    // ---------------------------------------------------------------- the client's view

    private static string BuffRowText(ActiveBuff buff, int seconds)
        => $"ut {BuffTable}{UiPackets.FieldSeparator}{buff.Definition.Key}{UiPackets.FieldSeparator}{buff.Stacks}{UiPackets.FieldSeparator}{(buff.Road ? 0 : Math.Max(1, seconds))}";

    private static string BuffRemoveText(string key) => $"dt {BuffTable}{UiPackets.FieldSeparator}{key}";

    /// <summary>
    /// Shows a buff to the player (own state view, object 1) and to the players who watch him (team members and whoever has
    /// him selected). A changed row is removed first: an update of an existing row makes the client count it up as a stack.
    /// </summary>
    private void ShowBuff(ActiveBuff buff, bool replace)
    {
        if (replace) SendBuffRow(buff, remove: true);
        SendBuffRow(buff, remove: false);
    }

    private void SendBuffRow(ActiveBuff buff, bool remove)
    {
        string text = remove ? BuffRemoveText(buff.Definition.Key) : BuffRowText(buff, SecondsLeft(buff));
        if (!InWorld) return;
        if (!remove) DescribeRoadEffect(buff, [this, .. BuffWatchers()]);
        Send(ChatPackets.Script(ProtocolConstants.SelfObjectId, text), remove ? "(buff off)" : $"(buff {buff.Definition.Key})");
        foreach (ClientSession watcher in BuffWatchers())
            watcher.Send(ChatPackets.Script(ObjectId, text), $"({Name} buff)");
    }

    private IEnumerable<ClientSession> BuffWatchers()
    {
        var seen = new HashSet<ClientSession>();
        if (Team != null)
            foreach (ClientSession member in Team.Members)
                if (member != this && member.InWorld && seen.Add(member)) yield return member;
        foreach (ClientSession other in Context.World.Sessions)
            if (other != this && other.InWorld && other.SelectedPlayerId == ObjectId && seen.Add(other)) yield return other;
    }

    /// <summary>Every active buff again (world entry, scene change: the client's state views are rebuilt).</summary>
    public void SendBuffs()
    {
        if (!InWorld) return;
        Send(ChatPackets.Script(ProtocolConstants.SelfObjectId, $"ct {BuffTable}"), "(buffs cleared)");
        foreach (ActiveBuff buff in _buffs.Values) SendBuffRow(buff, remove: false);
    }

    /// <summary>"csBuffTable": the client selected an object and asks for its buffs (wn_3dwnd, RE).</summary>
    public void AnswerBuffTable()
    {
        ClientSession? target = Context.World.Sessions.FirstOrDefault(s => s.InWorld && s.ObjectId == SelectedPlayerId && s != this);
        if (target == null && SelectedSailor is { } sailor) Boarding.SendBuffTable(this, sailor);
        if (target == null) return;
        Send(ChatPackets.Script(target.ObjectId, $"ct {BuffTable}"), "(target buffs cleared)");
        foreach (ActiveBuff buff in target._buffs.Values)
        {
            target.DescribeRoadEffect(buff, [this]);
            Send(ChatPackets.Script(target.ObjectId, BuffRowText(buff, SecondsLeft(buff))), $"({target.Name} buff)");
        }
    }

    // ---------------------------------------------------------------- persistence

    private void LoadBuffs()
    {
        _buffs.Clear();
        long now = GameClock.UnixSeconds;
        foreach (SavedBuff saved in Character.Buffs ?? [])
        {
            BuffDefinition? definition = Context.Data.Buffs.Find(saved.Key);
            // saves from before 2026-12-24 kept a cell for instant kits ("LH" of the Large high level first-aid kit)
            if (definition == null || definition.InstantOnly) continue;
            long ends = definition.RealTime ? saved.Until : GameClock.TickCount64 + saved.Left * 1000L;
            if (definition.RealTime ? saved.Until <= now : saved.Left <= 0) continue;
            _buffs[definition.Key] = new ActiveBuff { Definition = definition, Ends = ends, Stacks = Math.Clamp(saved.Stacks, 1, MaxBuffStacks), Source = "saved", Road = saved.Road, Why = saved.Why, Turn = ++_roadTurn };
        }
        if (_buffs.Values.Any(buff => BuffChangesStats(buff.Definition))) RefreshStats();
    }

    private void StoreBuffs()
    {
        Character.Buffs = _buffs.Values.Where(buff => SecondsLeft(buff) > 0).OrderBy(buff => buff.Turn).Select(buff => new SavedBuff
        {
            Key = buff.Definition.Key,
            Until = buff.Definition.RealTime ? buff.Ends : 0,
            Left = buff.Definition.RealTime ? 0 : SecondsLeft(buff),
            Stacks = buff.Stacks,
            Road = buff.Road,
            Why = buff.Why,
        }).ToList();
    }

    // ---------------------------------------------------------------- sources

    /// <summary>Monster debuffs on a landed blow [server: the client names the debuffs, not who casts them].</summary>
    private void MonsterDebuff(MonsterDefinition monster)
    {
        if (monster.OwnEffects) return;
        string name = monster.Name.ToLowerInvariant();
        // The 2005 17173 table gives each research monster's poison level (施毒等级, 0 = none) [high]; others keep the name rule.
        if (monster.PoisonLevel > 0 || (monster.PoisonLevel < 0 && System.Text.RegularExpressions.Regex.IsMatch(name, "snake|viper|cobra|serpent|spider|widow|scorpion|toad|poison|venom|wasp|mamba")))
        {
            if (Random.Shared.Next(100) < MonsterPoisonPercent) ApplyBuff("ZhongDu1", source: monster.Name);
        }
        else if (System.Text.RegularExpressions.Regex.IsMatch(name, "crab|turtle|tortoise|slime|frog|octopus|jelly|swamp|mud"))
        {
            if (Random.Shared.Next(100) < MonsterSlowPercent) ApplyBuff("HuanMan1", source: monster.Name);
        }
        if (BossMonster(monster) && Random.Shared.Next(100) < BossDebuffPercent)
        {
            string[] blows = ["BF0552", "BF0559", "BF0553", "BF0551"];
            string blow = blows[Random.Shared.Next(blows.Length)];
            ApplyBuff(blow, blow == "BF0553" ? BossStunSeconds : BossDebuffSeconds, monster.Name);
        }
    }

    public const int MonsterPoisonPercent = 15;
    public const int MonsterSlowPercent = 15;
    public const int BossDebuffPercent = 10;
    public const int BossDebuffSeconds = 15;
    public const int BossStunSeconds = 3;

    private static bool BossMonster(MonsterDefinition monster)
        => System.Text.RegularExpressions.Regex.IsMatch(monster.Name,
            @"\b(Leader|King|Chieftain|Lord|Pontifex|Taskmaster|Dante|Harold|Hoiin|Guardian Beast|Tyrannosaurus|Minotaur|Lens|Evil Mage)\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>Sea monsters and pirate bosses: billow (hull) and cyclone (sail) attacks by rank [server].</summary>
    private void SeaDebuff(SeaNpcDefinition ship)
    {
        if (ship.Rank < SeaDebuffMinRank || Random.Shared.Next(100) >= SeaDebuffPercent) return;
        // Damage Control (route passive): a chance to shrug the debuff off.
        if (CombatRules.Chance(Math.Clamp(BuffEffect("SeaDebuffResistPercent"), 0, 100))) return;
        int level = ship.Rank >= 11 ? 3 : ship.Rank >= 8 ? 2 : 1;
        ApplyBuff((Random.Shared.Next(2) == 0 ? "JuLang" : "JuFeng") + level, SeaDebuffSeconds, ship.Name);
    }

    public const int SeaDebuffMinRank = 6;
    public const int SeaDebuffPercent = 10;
    public const int SeaDebuffSeconds = 60;

    /// <summary>A crew without provisions gets scurvy ("blood poisoning": sailors wounded every 30 seconds) [server].</summary>
    private void Scurvy()
    {
        if (!HasBuff("BaiXieZheng1")) ApplyBuff("BaiXieZheng1", source: "no provisions");
    }

    /// <summary>Event weather on login: rose rain at Valentine's, cherry blossom in spring [server dates]. The Christmas Snowflake
    /// is no login gift: it comes from standing in the Athens Port snow (ClientSession.HolidaySnow).</summary>
    private void EventBuffs()
    {
        DateTime today = DateTime.Today;
        string? key = (today.Month, today.Day) switch
        {
            (2, >= 7 and <= 21) => "VIP001",
            (3, >= 20) or (4, _) => "VIP004",
            _ => null,
        };
        if (key != null && !HasBuff(key)) ApplyBuff(key, EventBuffSeconds, "event");
    }

    public const int EventBuffSeconds = 3600;
}
