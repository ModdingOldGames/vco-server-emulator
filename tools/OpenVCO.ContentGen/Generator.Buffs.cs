using System.Globalization;
using System.Text.RegularExpressions;
using OpenVCO.Formats.I18n;
using OpenVCO.Formats.Ini;

namespace OpenVCO.ContentGen;

/// <summary>
/// Buffs and debuffs (0.70: 856, 1.21: 103): resource/ini/window/Buffs.ini (IsDebuff, IsShowTime, icon) and the hover texts
/// of suspend/data/Buffs_suspend.ini. The client has no table of effects, so the numbers are parsed out of the English
/// hover text ("Attack increases by 5 points within 2 minutes", "HP decreases by 20 points every 5 seconds for 1 minute")
/// [client text, parsed: medium]; buffs whose title is an article's name (namelist.idres) are applied by using that
/// article, with the article's own hover text (suspend_goods.ini) giving the duration when the buff text has none.
/// Durations nobody states are server numbers. The server applies, times and shows them (docs/buffs.md).
/// </summary>
public sealed partial class Generator
{
    private sealed class BuffOut
    {
        public string Key { get; set; } = "";
        public bool Debuff { get; set; }
        public bool ShowTime { get; set; }
        public string Title { get; set; } = "";
        public string Text { get; set; } = "";
        public int Seconds { get; set; }
        public string SecondsSource { get; set; } = "";
        public bool RealTime { get; set; }
        public SortedDictionary<string, int> Effects { get; set; } = new(StringComparer.Ordinal);
        public List<BuffTickOut> Ticks { get; set; } = new();
        public SortedDictionary<string, int> Instant { get; set; } = new(StringComparer.Ordinal);
        public List<string> Flags { get; set; } = new();
        public string? Practice { get; set; }
        public List<string> Items { get; set; } = new();
        /// <summary>"N% chance to ..." effects (proc on a landed blow) [client text, parsed].</summary>
        public List<BuffProcOut>? Procs { get; set; }
        /// <summary>An active skill's cooldown and SP cost ("Lasts 30 sec. 120 sec cooldown. Costs 100 SP.") [client text]; 0 = none stated.</summary>
        public int Cooldown { get; set; }
        public int SpCost { get; set; }
    }

    private sealed class BuffProcOut
    {
        public int Chance { get; set; }
        /// <summary>Bleed (extra damage), Weaken (target's stats for Seconds), Immobile / Ground (sea target stops), SeaDebuff, Stun.</summary>
        public string Kind { get; set; } = "";
        public int Amount { get; set; }
        public int Seconds { get; set; }
        public SortedDictionary<string, int>? Stats { get; set; }
        public bool Sea { get; set; }
    }

    private sealed class BuffTickOut
    {
        public string Stat { get; set; } = "";
        public int Amount { get; set; }
        public int Every { get; set; }
    }

    private static readonly (Regex Pattern, string Stat)[] BuffStats =
    {
        (new(@"(?:the )?chance to be critically hit|anti-critical|critical strike resist\w*(?: chance| rating)?", RegexOptions.IgnoreCase), "CritResistPercent"),
        (new(@"passive skill hap|passive chance|triggering rate of passive skills|\bskill hap|damage frequency", RegexOptions.IgnoreCase), "PassivePercent"),
        (new(@"damage taken|damage suffered", RegexOptions.IgnoreCase), "DamageTakenPercent"),
        // "Damage Reduction by 20" (Hidden Dragon, God Slaying, Evil Light, the stones) = 20 % less damage TAKEN, not dealt
        (new(@"damage reduction", RegexOptions.IgnoreCase), "DamageReducePercent"),
        // the ship's own: cannon damage and defence, and the damage its sailors, sails, hull, mines and rams take; "Damage
        // Control level"; none of these is the captain's blow on land
        (new(@"cannon damage", RegexOptions.IgnoreCase), "CannonDamagePercent"),
        (new(@"cannon defen[cs]e", RegexOptions.IgnoreCase), "CannonDefencePercent"),
        (new(@"(?:all )?sailor damage(?: rate)?", RegexOptions.IgnoreCase), "SailorsTakenPercent"),
        (new(@"sail damage(?: rate)?", RegexOptions.IgnoreCase), "SailTakenPercent"),
        (new(@"(?:ship'?s? )?hull damage", RegexOptions.IgnoreCase), "HullTakenPercent"),
        (new(@"(?:both )?mine damage(?: and ramming damage)?|ramming damage", RegexOptions.IgnoreCase), "MineRamTakenPercent"),
        (new(@"damage control(?: level)?", RegexOptions.IgnoreCase), "DamageControl"),
        (new(@"healing effect", RegexOptions.IgnoreCase), "HealPercent"),
        (new(@"item drop (?:chance|rate)|\bdrop rate", RegexOptions.IgnoreCase), "DropPercent"),
        (new(@"parry(?: rating)?", RegexOptions.IgnoreCase), "Parry"),
        (new(@"\btechnique", RegexOptions.IgnoreCase), "Technique"),
        (new(@"\bphysique", RegexOptions.IgnoreCase), "Physique"),
        (new(@"\bwillpower", RegexOptions.IgnoreCase), "Willpower"),
        (new(@"\breaction", RegexOptions.IgnoreCase), "Reaction"),
        (new(@"bombar\w*(?: hitting rate| accuracy)", RegexOptions.IgnoreCase), "ShipHitPercent"),
        (new(@"probab\w* of being hit by the enemy cannon", RegexOptions.IgnoreCase), "ShipDodgePercentInverse"),
        (new(@"(?:square |triangular )?sail (?:power|propulsion)", RegexOptions.IgnoreCase), "SailPower"),
        (new(@"(?<=increases? )hp\b(?! recover)", RegexOptions.IgnoreCase), "MaxHP"),
        (new(@"max(?:imum|\.)?\s*(?:hp|health)|hp upper limit|upper limit of hp", RegexOptions.IgnoreCase), "MaxHP"),
        (new(@"(?<=increases? )health\b", RegexOptions.IgnoreCase), "MaxHP"),
        (new(@"max(?:imum|\.)?\s*sp", RegexOptions.IgnoreCase), "MaxSP"),
        (new(@"attack(?:ing)? speed", RegexOptions.IgnoreCase), "AttackSpeedPercent"),
        (new(@"move(?:ment|ing)?(?: speed)?|moving speed", RegexOptions.IgnoreCase), "MoveSpeed"),
        (new(@"cannon (?:hit|accuracy)|bombard\w*(?: hitting rate| accuracy)|shooting accuracy|accuracy increases by \d+%", RegexOptions.IgnoreCase), "ShipHitPercent"),
        (new(@"cannon dodge|ship'?s? dodg\w*|dodging ability|probabilit\w* of being hit by the enemy cannon", RegexOptions.IgnoreCase), "ShipDodgePercent"),
        (new(@"sail (?:power|propulsion)|sail propulsion", RegexOptions.IgnoreCase), "SailPower"),
        (new(@"steer degree", RegexOptions.IgnoreCase), "RotSpeed"),
        (new(@"critical strike (?:chance|rating)", RegexOptions.IgnoreCase), "CritPercent"),
        (new(@"(?:max(?:imum)? )?damage(?: upper limit)?(?! frequency)", RegexOptions.IgnoreCase), "DamagePercent"),
        (new(@"attack(?: power)?|\bat\b", RegexOptions.IgnoreCase), "AT"),
        (new(@"defen[cs]e", RegexOptions.IgnoreCase), "DF"),
        (new(@"dodg\w*(?: rat\w*)?", RegexOptions.IgnoreCase), "Dodge"),
        (new(@"accuracy|hit(?:ting)? rat\w*", RegexOptions.IgnoreCase), "Hit"),
        (new(@"hp recovery|recovery speed of hp", RegexOptions.IgnoreCase), "HpRegenPercent"),
        (new(@"sp re(?:covery|storation)", RegexOptions.IgnoreCase), "SpRegenPercent"),
        (new(@"all stats", RegexOptions.IgnoreCase), "All"),
    };

    private static readonly Dictionary<string, string> PracticeSkills = new(StringComparer.OrdinalIgnoreCase)
    {
        ["voyage"] = "SKILL_NAVIGATE", ["trade"] = "SKILL_SPEECHCRAFT", ["sea battle"] = "SKILL_SEABATTLE",
        ["medicine"] = "SKILL_LEECHCRAFT", ["bare-handed fighting"] = "SKILL_HAND", ["bare handed fighting"] = "SKILL_HAND",
        ["hand to hand combat"] = "SKILL_HAND", ["falchion-play"] = "SKILL_FALCHION", ["falchion"] = "SKILL_FALCHION",
        ["sword-play"] = "SKILL_SWORD", ["sword"] = "SKILL_SWORD", ["axe-play"] = "SKILL_AXE", ["axe"] = "SKILL_AXE",
        ["shooting"] = "SKILL_SHOT", ["timber-felling"] = "SKILL_LUMBER", ["mining"] = "SKILL_MINING",
        ["planting"] = "SKILL_PLANTING", ["forging"] = "SKILL_FOUNDRY", ["ship-building"] = "SKILL_SHIPBUILDING",
        ["sewing"] = "SKILL_SEWING", ["alchemy"] = "SKILL_ALCHEMY", ["fishing"] = "SKILL_HALIEUTICS",
    };

    private static readonly Dictionary<string, int> BuffNumberWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8,
        ["ten"] = 10, ["twelve"] = 12, ["twenty"] = 20, ["thirty"] = 30,
    };

    /// <summary>Articles the server already sells whose effect is one of the client's buffs [server mapping by meaning].</summary>
    private static readonly (string Item, string Buff, int Seconds)[] CuratedBuffItems =
    {
        ("NEW_004", "AT1", 0), ("NEW_005", "DF1", 0), ("NEW_006", "Dodge1", 0),
        ("NEW_007", "MaxHP1", 0), ("NEW_008", "HuiChunShu1", 120),
        ("IDName00003661", "BF0514", 60), ("IDName00003663", "BF0514", 120), ("IDName00003665", "BF0514", 180),
        // Phase-3 infantry/naval articles whose names differ from the buff title by a spelling (namelist "Assaulting Potion",
        // "Urgent Rapair Kit", "Evading ... Naval Ship" vs Buffs_suspend "Assault Potion", "Urgent Repair Kit", "Evade ...") [client names].
        ("DJ003656", "BF0831", 0), ("DJ003657", "BF0832", 0), ("DJ003658", "BF0833", 0),
        ("DJ003662", "BF0837", 0), ("DJ003663", "BF0838", 0), ("DJ003664", "BF0839", 0),
        ("DJ003668", "BF0843", 0), ("DJ003669", "BF0844", 0), ("DJ003670", "BF0845", 0),
        // Gingerbread: one minute of immunity to harmful effects [article text]
        ("DJ007038", "BF0751", 0),
    };

    /// <summary>
    /// Where our effect knowingly differs from what the parser reads (owner 2026-12-25; docs/values/world.csv). The Poisoning
    /// Potion and the High-level Carronade order follow their article's text, which is lower than the effect's; the two
    /// weaker assault potions get the movement bonus the parser rounds away (hundredths of a point); Windspeed Medicine works
    /// for "all teammates ... in the same scene" as its article says; Gingerbread does not help against other players.
    /// </summary>
    private static readonly Dictionary<string, Action<BuffOut>> BuffChanges = new(StringComparer.Ordinal)
    {
        ["BF0513"] = b => { b.Effects["AT"] = 30; b.Text = b.Text.Replace("150", "30"); },
        ["BF0842"] = b => { b.Effects["ShipHitPercent"] = 30; b.Text = b.Text.Replace("40%", "30%"); },
        // Bombardment Evading (the 20 navy hats): "Bombardment Hitting Rate reduced by 15%" is the enemy's (0.70's own Chinese
        // title: dodging the bombardment), its counterpart Fusillade raises the wearer's own (Soldier96 2026-12-26)
        ["BF0021"] = b => { b.Effects.Remove("ShipHitPercent"); b.Effects["ShipDodgePercent"] = 15; },
        ["BF0831"] = b => b.Effects["MoveSpeedHundredths"] = 25,
        ["BF0832"] = b => b.Effects["MoveSpeedHundredths"] = 50,
        ["BF0515"] = b => b.Flags.Add("Party"),
        ["BF0751"] = b => { b.Title = "Gingerbread"; b.Flags.Add("NotInPvp"); },
    };

    private const int DefaultBuffSeconds = 300;

    /// <summary>
    /// Articles named like a buff that are not taken like a medicine: the socket stones ("Right click to fill an item socket",
    /// "Usable on weapons ...") and Release Curfew, whose speech ban this server does not have. Drinking one would only
    /// waste it (Soldier96 ITEM-07).
    /// </summary>
    private static bool NoBuffOnUse(string item, string articleText)
        => item == "DJ003194" || Regex.IsMatch(articleText, @"fill\s*an\s*item\s*socket|usable\s*on\s*weapons", RegexOptions.IgnoreCase);

    private static int EditDistance(string a, string b)
    {
        var row = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) row[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int above = row[j];
                row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = above;
            }
        }
        return row[b.Length];
    }

    private void WriteBuffs(string path)
    {
        const string iniFile = "ini/window/Buffs.ini", tipFile = "ini/window/suspend/data/Buffs_suspend.ini", goodsFile = "ini/window/suspend/data/suspend_goods.ini";
        if (!_client.Exists(iniFile)) return;
        IniFile? tips = _client.Exists(tipFile) ? _client.Ini(tipFile) : null;
        var goodsText = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (_client.Exists(goodsFile))
            foreach (IniSection section in _client.Ini(goodsFile).Sections)
                foreach (IniEntry entry in section.Entries)
                {
                    int dot = entry.Key.IndexOf('.');
                    if (dot <= 0 || entry.Value == null) continue;
                    string item = entry.Key[..dot].Trim();
                    goodsText[item] = (goodsText.GetValueOrDefault(item, "") + " " + Clean(entry.Value)).Trim();
                }
        var itemsByName = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach ((string key, string name) in _client.Names)
        {
            if (!Regex.IsMatch(key, @"^(IDName|DJ\d|NEW_|prop)", RegexOptions.IgnoreCase)) continue;
            string n = Norm(name);
            if (n.Length == 0) continue;
            if (!itemsByName.TryGetValue(n, out List<string>? list)) itemsByName[n] = list = new List<string>();
            list.Add(key);
        }

        var buffs = new List<BuffOut>();
        var unusable = new List<string>();
        var itemProps = new SortedDictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
        foreach (IniSection section in _client.Ini(iniFile).Sections)
        {
            string key = section.Name.Trim();
            if (key.Length == 0) continue;
            var lines = new List<string>();
            IniSection? tip = tips?.GetSection(key);
            for (int i = 0; i < 16 && tip != null; i++)
                if (tip.Get(i + ".item") is { } raw && Clean(raw) is { Length: > 0 } line && line != "0") lines.Add(line.Replace('\u001a', ' '));
            var buff = new BuffOut
            {
                Key = key,
                Debuff = section.Get("IsDebuff")?.Trim() == "1",
                ShowTime = section.Get("IsShowTime")?.Trim() != "0",
                Title = lines.FirstOrDefault() ?? "",
                Text = string.Join(" ", lines.Skip(1)),
            };
            if (itemsByName.TryGetValue(Norm(buff.Title), out List<string>? items) && buff.Title.Length > 0)
                foreach (string item in items.OrderBy(k => k, StringComparer.Ordinal))
                    if (goodsText.Count > 0 && goodsText.GetValueOrDefault(item, "").Length == 0) continue; // an NPC or a prop of that name ("Guard", "Treasure Chest", "Chip"), no article
                    else if (NoBuffOnUse(item, goodsText.GetValueOrDefault(item, ""))) unusable.Add(item);
                    else buff.Items.Add(item);
            // before the text is read: the article's own hover text states the duration ("over 10 minutes")
            foreach ((string item, string buffKey, int _) in CuratedBuffItems)
                if (buffKey == key && !buff.Items.Contains(item)) buff.Items.Add(item);
            ParseBuff(buff, buff.Items.Select(k => goodsText.GetValueOrDefault(k) ?? "").FirstOrDefault(t => t.Length > 0) ?? "");
            ApplyResearch070Buff(buff);
            if (BuffChanges.TryGetValue(key, out Action<BuffOut>? change)) change(buff);
            buffs.Add(buff);
        }
        // Articles that only exist for their buff get item properties (a medicine-like consumable) when the server lacks them.
        // The ones that no longer give a buff keep theirs: a player may still own one.
        foreach (IEnumerable<string> articles in buffs.Select(b => (IEnumerable<string>)b.Items).Append(unusable))
            foreach (string item in articles)
                if (!HandHasProps(item) && (!_itemProps.TryGetValue(item, out Dictionary<string, object>? had) || (had.GetValueOrDefault("GoodsType") is "Task" || _itemResearchRetyped.Contains(item)) && _itemProps.Remove(item) && DropQuestGoods(item)))
                    itemProps[item] = new Dictionary<string, object> { ["Kind"] = 1, ["ItemType"] = 12, ["GoodsType"] = "Medicine", ["Weight"] = 1, ["Level"] = 1, ["UseCount"] = 1 };

        // Equipment item skills: an article's hover text "Skill:<title>" (suspend_goods.ini, e.g. Refined dragon squama armor
        // "Skill: Soaraway Dragon") names the buff of that title the article gives while worn [client text; matched by title].
        var itemSkills = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var buffByTitle = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (BuffOut buff in buffs.Where(b => !b.Debuff && b.Effects.Count > 0)) buffByTitle.TryAdd(Norm(buff.Title), buff.Key);
        if (_client.Exists(goodsFile))
            foreach (IniSection section in _client.Ini(goodsFile).Sections)
                foreach (IniEntry entry in section.Entries)
                {
                    int dot = entry.Key.IndexOf('.');
                    if (dot <= 0 || entry.Value == null) continue;
                    string text = Clean(entry.Value).Trim();
                    if (!text.StartsWith("Skill:", StringComparison.OrdinalIgnoreCase)) continue;
                    string wanted = Norm(text[6..]).Replace(" ", "");
                    // Exact title, else the nearest title within 2 edits (the client misspells "Drangon").
                    string? skillBuff = buffByTitle.FirstOrDefault(kv => kv.Key.Replace(" ", "") == wanted).Value
                        ?? buffByTitle.Where(kv => Math.Abs(kv.Key.Replace(" ", "").Length - wanted.Length) <= 2)
                            .Select(kv => (kv.Value, Distance: EditDistance(kv.Key.Replace(" ", ""), wanted))).Where(p => p.Distance <= 2)
                            .OrderBy(p => p.Distance).Select(p => p.Value).FirstOrDefault();
                    if (skillBuff != null) itemSkills.TryAdd(entry.Key[..dot].Trim(), skillBuff);
                }

        Json.Write(path, new
        {
            Header = Header("resource/" + iniFile + " (IsDebuff, IsShowTime)", "resource/" + tipFile + " (title and effect text, parsed)",
                "resource/" + goodsFile + " (article durations, equipment item skills)", "namelist.idres (articles named like a buff)",
                "Generator.Buffs.cs CuratedBuffItems [server]"),
            DefaultSeconds = DefaultBuffSeconds,
            Buffs = buffs,
            ItemProps = itemProps,
            ItemSkills = itemSkills,
        });
        var skillLines = new SortedDictionary<string, string>(itemSkills, StringComparer.Ordinal);
        foreach (BuffOut skill in buffs.Where(b => itemSkills.ContainsValue(b.Key)))
            skillLines[skill.Key] = ArticleSkill.Line(skill.Effects, skill.Seconds, skill.Cooldown, skill.SpCost);
        Json.Write(Path.Combine(Path.GetDirectoryName(path)!, ArticleSkill.File), skillLines);
        Console.WriteLine($"{"Buffs",-28} {buffs.Count} ({buffs.Count(b => b.Debuff)} debuffs, {buffs.Count(b => b.Items.Count > 0)} from articles, "
            + $"{buffs.Count(b => b.Effects.Count + b.Ticks.Count + b.Instant.Count + b.Flags.Count > 0 || b.Practice != null)} with parsed effects)");
    }

    /// <summary>The generic goods row a journal step gave a buff article (the server then shows the buff article's potion icon).</summary>
    private bool DropQuestGoods(string item)
    {
        if (_goodsSources.GetValueOrDefault(item)?.Contains("(quest article)") == true) { _goods.Remove(item); _goodsSources.Remove(item); }
        return true;
    }

    private static int SecondsOf(string number, string unit)
    {
        int n = int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : BuffNumberWords.GetValueOrDefault(number, 1);
        return unit.ToLowerInvariant() switch
        {
            var u when u.StartsWith("h") => n * 3600,
            var u when u.StartsWith("m") => n * 60,
            var u when u.StartsWith("d") => n * 86400,
            _ => n,
        };
    }

    private static readonly Regex DurationPattern = new(
        @"(?:within|for|lasts? for|over|\()\s*(?:for\s*)?(\d+|one|two|three|four|five|six|ten|twelve|twenty|thirty)\s*(seconds?|secs?|minutes?|mins?|hours?|days?)\b",
        RegexOptions.IgnoreCase);

    private static readonly Regex ArticleDuration = new(@"(\d+|one|two|three|four|five|six|ten|twelve|twenty|thirty)\s*(hours?|minutes?|days?)", RegexOptions.IgnoreCase);

    private static void ParseBuff(BuffOut buff, string articleText)
    {
        string text = buff.Text;
        string all = buff.Title + " " + text;
        string lower = all.ToLowerInvariant();

        // Duration: the buff text, else the article's hover text, else a server default.
        Match duration = DurationPattern.Match(all);
        if (duration.Success && !Regex.IsMatch(all[..duration.Index], @"every\s*\d*\s*$|per\s*\d*\s*$", RegexOptions.IgnoreCase))
        {
            buff.Seconds = SecondsOf(duration.Groups[1].Value, duration.Groups[2].Value);
            buff.SecondsSource = "buff text [client]";
        }
        else if (ArticleDuration.Match(articleText) is { Success: true } article)
        {
            buff.Seconds = SecondsOf(article.Groups[1].Value, article.Groups[2].Value);
            buff.SecondsSource = "article text [client]";
        }
        else
        {
            buff.Seconds = DefaultBuffSeconds;
            buff.SecondsSource = "default [server]";
        }
        if (lower.Contains("real time") || Regex.IsMatch(articleText, @"whether(you)?(are)?online|whether you are online", RegexOptions.IgnoreCase))
            buff.RealTime = true;

        // Periodic effects.
        foreach (Match m in Regex.Matches(lower, @"\b(hp|sp)\s*(?:will\s*)?(increases?|decreases?)\s*by\s*(\d+)\s*points?\s*(?:every|per)\s*(\d+)?\s*(seconds?|second|minutes?)"))
            buff.Ticks.Add(new BuffTickOut { Stat = m.Groups[1].Value.ToUpperInvariant(), Amount = (m.Groups[2].Value.StartsWith("de") ? -1 : 1) * int.Parse(m.Groups[3].Value), Every = SecondsOf(m.Groups[4].Success && m.Groups[4].Value.Length > 0 ? m.Groups[4].Value : "1", m.Groups[5].Value) });
        foreach (Match m in Regex.Matches(lower, @"(\d+)\s*sailors?\s*are\s*wounded\s*every\s*(\d+)\s*seconds"))
            buff.Ticks.Add(new BuffTickOut { Stat = "Sailors", Amount = -int.Parse(m.Groups[1].Value), Every = int.Parse(m.Groups[2].Value) });
        foreach (Match m in Regex.Matches(lower, @"(hull|sail) is damaged for (\d+) points every (\d+) seconds"))
            buff.Ticks.Add(new BuffTickOut { Stat = m.Groups[1].Value == "hull" ? "Hull" : "Sail", Amount = -int.Parse(m.Groups[2].Value), Every = int.Parse(m.Groups[3].Value) });
        foreach (Match m in Regex.Matches(lower, @"generate (\d+) sailors per (\d+) seconds"))
            buff.Ticks.Add(new BuffTickOut { Stat = "Sailors", Amount = int.Parse(m.Groups[1].Value), Every = int.Parse(m.Groups[2].Value) });
        foreach (Match m in Regex.Matches(lower, @"restores (\d+) (?:health|hp) (?:every|per) sec"))
            buff.Ticks.Add(new BuffTickOut { Stat = "HP", Amount = int.Parse(m.Groups[1].Value), Every = 1 });
        foreach (Match m in Regex.Matches(lower, @"restores the ship'?s durability by (\d+) per min"))
            buff.Ticks.Add(new BuffTickOut { Stat = "Hull", Amount = int.Parse(m.Groups[1].Value), Every = 60 });

        // Instant effects.
        foreach (Match m in Regex.Matches(lower, @"instantly recover (\d+) (hp|sp)"))
            buff.Instant[m.Groups[2].Value.ToUpperInvariant()] = int.Parse(m.Groups[1].Value);
        // The article's own text where the effect's text leaves it out: the infantry first-aid kits "Restores 350 health and
        // 100 SP", the Poisoning Potion "at a cost of 2000 health".
        if (Regex.Match(articleText, @"restores\s*(\d+)\s*health\s*and\s*(\d+)\s*sp", RegexOptions.IgnoreCase) is { Success: true } restores)
        {
            buff.Instant["HP"] = int.Parse(restores.Groups[1].Value);
            buff.Instant["SP"] = int.Parse(restores.Groups[2].Value);
        }
        if (Regex.Match(articleText, @"at\s*a\s*cost\s*of\s*(\d+)\s*health", RegexOptions.IgnoreCase) is { Success: true } cost)
            buff.Instant["HP"] = -int.Parse(cost.Groups[1].Value);
        if (Regex.Match(lower, @"ship durability and sail durability\s*(?:both\s*)?by (\d+)") is { Success: true } repair)
        {
            buff.Instant["Hull"] = int.Parse(repair.Groups[1].Value);
            buff.Instant["Sail"] = int.Parse(repair.Groups[1].Value);
        }
        if (Regex.Match(lower, @"instantly increases? movement speed to (\d+)") is { Success: true } speed) buff.Effects["MoveSpeed"] = int.Parse(speed.Groups[1].Value);

        // Flags.
        if (Regex.IsMatch(lower, @"vertigo|\bstun")) buff.Flags.Add("Stun");
        if (Regex.IsMatch(lower, @"clears all harmful effects")) buff.Flags.Add("Cleanse");
        if (Regex.IsMatch(lower, @"immune")) buff.Flags.Add("Immune");
        if (Regex.IsMatch(lower, @"no loss of any inventory items|will not drop|not los[et] any items") || Regex.IsMatch(articleText, @"willnotlostanyitems|articleswillnotdrop", RegexOptions.IgnoreCase)) buff.Flags.Add("KeepItems");
        if (Regex.IsMatch(lower, @"double experience") || Regex.IsMatch(articleText, @"doubleexperience", RegexOptions.IgnoreCase)) buff.Effects["ExpPercent"] = 100;
        if (buff.Debuff && Regex.IsMatch(lower, @"\bpoison")) buff.Flags.Add("Poison"); // the Poisoning Potion strengthens, no antidote ends it
        bool slow = lower.StartsWith("slow down") || Regex.IsMatch(lower, @"movement speed decrease");
        if (slow) buff.Flags.Add("Slow");

        // Automatic practice: "Automatic Skill Practice Scroll-Voyage (for 6 hours)", "Sword Combat Drills", "Encouragement (Axe-play)".
        foreach (string pattern in new[] { @"practice scroll\s*(?:-|of)\s*([a-z\- ]+?)\s*(?:\(|$)", @"encouragement \(([a-z\- ]+)\)", @"^([a-z\- ]+?)\s*(?:combat )?drills" })
        {
            Match practice = Regex.Match(buff.Title.Trim(), pattern, RegexOptions.IgnoreCase);
            if (!practice.Success || !PracticeSkills.TryGetValue(practice.Groups[1].Value.Trim(), out string? skill)) continue;
            buff.Practice = skill;
            break;
        }

        // Stat changes: every "by N" closes a span whose stat words take the number(s).
        int start = 0, lastSign = 1;
        bool targetSentence = false;
        foreach (Match by in Regex.Matches(text, @"\bby\s+(-?\d+(?:\.\d+)?%?(?:\s*points?)?(?:\s*(?:,\s*and|,|and)\s*-?\d+(?:\.\d+)?%?)*)", RegexOptions.IgnoreCase))
        {
            string span = text[start..by.Index];
            start = by.Index + by.Length;
            if (span.Contains('.')) targetSentence = false;
            if (Regex.IsMatch(span, @"chance to reduce the target|target's", RegexOptions.IgnoreCase)) targetSentence = true;
            if (targetSentence) continue;
            // only the sentence that holds the number ("Takes 200 damage. Healing effect reduces by 50%": the healing)
            if (Regex.Matches(span, @"(?<!\bmax)\.\s", RegexOptions.IgnoreCase) is { Count: > 0 } ends) span = span[(ends[^1].Index + 1)..];
            // "Unable to move and cast any spell other than defense, Damage Reduction ... increase by 500%": the stats, not the speed
            span = Regex.Replace(span, @"unable to move and cast any spell other than", "", RegexOptions.IgnoreCase);
            // damage over time is the debuff's blow, not a damage modifier ("suffers damage by 3500 in 25 second", "Damages the
            // target by 500 per sec")
            if (Regex.IsMatch(span, @"suffers damage|damages the target|takes \d+ damage", RegexOptions.IgnoreCase)) continue;
            // a stat named "... chance" ("critical strike chance", "the chance to be critically hit") is not a proc's chance
            string filter = Regex.Replace(span, @"critical strike chance|chance to be critically hit|passive chance", "", RegexOptions.IgnoreCase);
            if (Regex.IsMatch(filter, @"every|chance|per\s", RegexOptions.IgnoreCase) && !Regex.IsMatch(filter, @"increase|reduce|decrease", RegexOptions.IgnoreCase)) continue;
            // The target's stats a proc lowers ("10% chance to reduce the target's damage by 50%") belong to the proc.
            if (Regex.IsMatch(span, @"chance to reduce the target|target's", RegexOptions.IgnoreCase)) continue;
            if (Regex.IsMatch(span, @"\bwounded|damaged for|durability", RegexOptions.IgnoreCase)) continue;
            // "Increases ... Damage Reduction by 20": the stat's name is not the direction
            // a span without a verb of its own (", and the chance to be critically hit by 15%") goes the way of the one before
            string verbs = Regex.Replace(span, @"damage reduction", "", RegexOptions.IgnoreCase);
            int sign = Regex.IsMatch(verbs, @"reduc|decreas|lower|\bloss", RegexOptions.IgnoreCase) ? -1
                : Regex.IsMatch(verbs, @"increas|rais|boost|\badd|enhanc|improv|gives?\b|grants?\b", RegexOptions.IgnoreCase) ? 1 : lastSign;
            lastSign = sign;
            var stats = new List<(int At, string Stat)>();
            string rest = span;
            foreach ((Regex pattern, string stat) in BuffStats)
            {
                foreach (Match m in pattern.Matches(rest))
                {
                    stats.Add((m.Index, stat));
                    rest = rest[..m.Index] + new string('#', m.Length) + rest[(m.Index + m.Length)..];
                }
            }
            if (stats.Count == 0) continue;
            stats.Sort((a, b) => a.At.CompareTo(b.At));
            string[] numbers = Regex.Matches(by.Groups[1].Value, @"-?\d+(?:\.\d+)?%?").Select(m => m.Value).ToArray();
            for (int i = 0; i < stats.Count; i++)
            {
                string raw = numbers[Math.Min(i, numbers.Length - 1)];
                if (numbers.Length > 1 && i >= numbers.Length) break;
                bool percent = raw.EndsWith('%');
                int value = (int)Math.Round(double.Parse(raw.TrimEnd('%'), CultureInfo.InvariantCulture));
                if (value == 0) continue;
                string name = stats[i].Stat;
                int signed = sign;
                // "reduces the chance to be critically hit by 15%" = 15 % critical resistance; "probability of being hit by the
                // enemy cannon reduced by 35%" = 35 % cannon dodge.
                if (name == "CritResistPercent" && Regex.IsMatch(span, "critically hit", RegexOptions.IgnoreCase)) signed = -sign;
                if (name == "ShipDodgePercentInverse") { name = "ShipDodgePercent"; signed = -sign; }
                if (name == "DamageTakenPercent") percent = true;
                if (percent && name is "AT" or "DF" or "Dodge" or "Hit" or "MoveSpeed" or "MaxHP" or "MaxSP") name += "Percent";
                if (name == "MoveSpeedPercent" && buff.Effects.ContainsKey("MoveSpeed") && value == 0) continue;
                if (name == "All")
                {
                    foreach (string each in new[] { "AT", "DF", "Dodge", "Hit" }) buff.Effects[each] = buff.Effects.GetValueOrDefault(each) + sign * value;
                    continue;
                }
                buff.Effects[name] = buff.Effects.GetValueOrDefault(name) + signed * value;
            }
        }
        ParseBuffExtras(buff, text, lower);
        if (slow) buff.Effects.TryAdd("MoveSpeed", -5);
        // "Attack, defense, dodge and accuracy increase 5 by points" (YeXing1): the number before "by".
        if (buff.Effects.Count == 0 && Regex.Match(text, @"^(.*?)\s*increases?\s*(\d+)\s*by points", RegexOptions.IgnoreCase) is { Success: true } odd)
            foreach ((Regex pattern, string stat) in BuffStats)
                if (pattern.IsMatch(odd.Groups[1].Value) && stat is "AT" or "DF" or "Dodge" or "Hit")
                    buff.Effects[stat] = int.Parse(odd.Groups[2].Value);
    }

    private static int Int(string text) => (int)Math.Round(double.Parse(text, CultureInfo.InvariantCulture));

    /// <summary>
    /// Effects the "by N" spans miss: "+2 Dodge Rating", "Bombardment Hitting Rate increases 15%", "Gives the user 300000
    /// Profession Exp", absorbing shields, drop chances, sailors, sail propulsion; and the "N% chance to ..." procs
    /// [client text, parsed: medium].
    /// </summary>
    private static void ParseBuffExtras(BuffOut buff, string text, string lower)
    {
        // "+2 Dodge Rating", "+1 Critical Strike Rating".
        foreach (Match plus in Regex.Matches(text, @"\+\s*(\d+)\s+([A-Za-z\- ]+?)(?:[.,;]|$)"))
            foreach ((Regex pattern, string stat) in BuffStats)
                if (pattern.IsMatch(plus.Groups[2].Value))
                {
                    buff.Effects.TryAdd(stat, int.Parse(plus.Groups[1].Value));
                    break;
                }
        // "damage and critical strike chance both 5%" (no "by", Quick Snipe).
        foreach (Match both in Regex.Matches(text, @"(?:^|[,.;]\s*)([A-Za-z ]+?)\s+both\s+(\d+)%", RegexOptions.IgnoreCase))
        {
            string names = both.Groups[1].Value;
            foreach ((Regex pattern, string stat) in BuffStats)
                foreach (Match m in pattern.Matches(names))
                {
                    buff.Effects.TryAdd(stat, int.Parse(both.Groups[2].Value));
                    names = names[..m.Index] + new string('#', m.Length) + names[(m.Index + m.Length)..];
                }
        }
        // "<stat> increases 15%" (no "by").
        foreach (Match bare in Regex.Matches(text, @"([A-Za-z ]+?)\s+(increases?|reduced|decreases?)\s+(\d+)%", RegexOptions.IgnoreCase))
            foreach ((Regex pattern, string stat) in BuffStats)
                if (pattern.IsMatch(bare.Groups[1].Value))
                {
                    string name = stat is "AT" or "DF" or "Dodge" or "Hit" ? stat + "Percent" : stat;
                    buff.Effects.TryAdd(name, (bare.Groups[2].Value.StartsWith("inc", StringComparison.OrdinalIgnoreCase) ? 1 : -1) * int.Parse(bare.Groups[3].Value));
                    break;
                }
        // Active skills: "Lasts 30 sec. 120 sec cooldown. Costs 100 SP.", "60 second cooldown. 150 SP.", "Cooldown 120 second and
        // consume SP 100 Points", "Cooling time is 60 seconds ... consume 10 points stamina".
        if (Regex.Match(lower, @"(\d+) sec(?:ond)?s? cooldown|cooldown:? (\d+) sec|cooling time is (\d+) sec") is { Success: true } cool)
            buff.Cooldown = int.Parse(cool.Groups.Values.Skip(1).First(g => g.Success).Value);
        if (Regex.Match(lower, @"costs? (\d+) sp|(\d+) sp\.|consumes? sp (\d+)|consumes? (\d+) points stamina") is { Success: true } cost)
            buff.SpCost = int.Parse(cost.Groups.Values.Skip(1).First(g => g.Success).Value);
        if (Regex.Match(lower, @"instantly increases? (?:triangular |square )?sail propulsion to (\d+)") is { Success: true } sail) buff.Effects["SailPower"] = int.Parse(sail.Groups[1].Value);
        if (Regex.Match(lower, @"counteracts? (\d+) damage|absorbs? (\d+) damage") is { Success: true } shield)
            buff.Effects["Shield"] = int.Parse(shield.Groups[1].Success && shield.Groups[1].Value.Length > 0 ? shield.Groups[1].Value : shield.Groups[2].Value);
        if (Regex.IsMatch(lower, @"double drop rate")) buff.Effects["DropPercent"] = 100;
        else if (Regex.IsMatch(lower, @"increase item drop chance") && !buff.Effects.ContainsKey("DropPercent")) buff.Effects["DropPercent"] = 50; // no number given [server]
        if (Regex.Match(lower, @"increases the number of sailors by (\d+)") is { Success: true } crew) buff.Instant["Sailors"] = int.Parse(crew.Groups[1].Value);
        foreach (Match exp in Regex.Matches(lower, @"(\d+) (profession|sea battle|navigation|trade) exp"))
            buff.Instant["Exp:" + (exp.Groups[2].Value switch { "profession" => "PROFESSION", "sea battle" => "SKILL_SEABATTLE", "navigation" => "SKILL_NAVIGATE", _ => "SKILL_SPEECHCRAFT" })] = int.Parse(exp.Groups[1].Value);

        // Procs: "Has a 15% chance of forcing a boat to become immobile for 5 seconds", "Grants you a 35% chance to cause the
        // target to bleed for 150 (over 10 sec)", "a 5% chance to cause the target to lose 1200 health and also bleed for 300
        // every sec for 5 sec", "a 10% chance to reduce the target's damage by 50% and defense by 100 for 15 sec", "a 3%
        // chance to ground the target when hitting it with cannon", "an extra 2% chance to cause debuff on the target".
        var procs = new List<BuffProcOut>();
        foreach (Match m in Regex.Matches(lower, @"(\d+)%\s*(?:chance|probability|rate)\s*(?:of|to)?\s*(?<what>[^.]*)"))
        {
            int chance = int.Parse(m.Groups[1].Value);
            string what = m.Groups["what"].Value;
            if (chance <= 0) continue;
            Match seconds = Regex.Match(what, @"for (\d+) sec");
            if (Regex.IsMatch(what, @"immobile"))
                procs.Add(new BuffProcOut { Chance = chance, Kind = "Immobile", Seconds = seconds.Success ? int.Parse(seconds.Groups[1].Value) : 5, Sea = true });
            else if (Regex.IsMatch(what, @"ground the target"))
                procs.Add(new BuffProcOut { Chance = chance, Kind = "Immobile", Seconds = 10, Sea = true });
            else if (Regex.IsMatch(what, @"cause debuff"))
                procs.Add(new BuffProcOut { Chance = chance, Kind = "SeaDebuff", Sea = true });
            else if (Regex.Match(what, @"lose (\d+) health(?: and also bleed for (\d+) every sec for (\d+) sec)?") is { Success: true } lose)
                procs.Add(new BuffProcOut { Chance = chance, Kind = "Bleed", Amount = int.Parse(lose.Groups[1].Value) + (lose.Groups[2].Success ? int.Parse(lose.Groups[2].Value) * int.Parse(lose.Groups[3].Value) : 0), Seconds = lose.Groups[3].Success ? int.Parse(lose.Groups[3].Value) : 0 });
            else if (Regex.Match(what, @"bleed for (\d+)(?: over (\d+) sec)?") is { Success: true } bleed)
                procs.Add(new BuffProcOut { Chance = chance, Kind = "Bleed", Amount = int.Parse(bleed.Groups[1].Value), Seconds = bleed.Groups[2].Success ? int.Parse(bleed.Groups[2].Value) : 0 });
            else if (Regex.IsMatch(what, @"\bstun|vertigo|paraly"))
                procs.Add(new BuffProcOut { Chance = chance, Kind = "Stun", Seconds = seconds.Success ? int.Parse(seconds.Groups[1].Value) : 3 });
            else if (Regex.Match(what, @"reduce the target'?s (?<list>.+?) for (?<s>\d+) sec") is { Success: true } weaken)
            {
                var stats = new SortedDictionary<string, int>(StringComparer.Ordinal);
                foreach (Match part in Regex.Matches(weaken.Groups["list"].Value, @"(?<stat>[a-z ]+?) by (?<n>\d+)(?<p>%)?"))
                {
                    string stat = part.Groups["stat"].Value.Trim().TrimStart(',').Replace("and ", "").Trim();
                    string? key = stat switch
                    {
                        "damage" => "DamagePercent",
                        "defense" or "defence" => part.Groups["p"].Success ? "DFPercent" : "DF",
                        "attack power" or "attack" => "AT",
                        "hit rating" or "accuracy" => "Hit",
                        "critical strike chance" => "CritPercent",
                        "passive skill hap" => "PassivePercent",
                        _ => null,
                    };
                    if (key != null) stats[key] = int.Parse(part.Groups["n"].Value);
                }
                if (stats.Count > 0) procs.Add(new BuffProcOut { Chance = chance, Kind = "Weaken", Seconds = int.Parse(weaken.Groups["s"].Value), Stats = stats });
            }
            else if (Regex.IsMatch(what, @"double damage|deal double"))
                procs.Add(new BuffProcOut { Chance = chance, Kind = "Double" });
            else if (Regex.IsMatch(what, @"dodge|evade"))
                procs.Add(new BuffProcOut { Chance = chance, Kind = "Dodge" });
        }
        if (procs.Count > 0) buff.Procs = procs;
    }
}
