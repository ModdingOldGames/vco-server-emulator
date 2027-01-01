using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The 0.70 dialog systems on the player's side (docs/systems-070.md): skill development routes and work stunts
/// (SelectWork, WORK_USKILL_*), auto-play skills (csAddAutoSkill / csRemoveAutoSkill), captain fleets (AskFleet*,
/// ChangeCaptain, JoinFleet; FleetName / FleetOpen), the auction house (AskPostSell*) and the sailor bar quiz
/// (csShowSailorBarWnd, csQuizSubject, csQuizAnswer). The client words are the client's own [RE: UILogic_Main format strings];
/// what the server answers is shown as system messages, since the data feeds of these windows are not decoded.
/// </summary>
public sealed partial class ClientSession
{
    /// <summary>
    /// Skill development routes, 0.70 property WorkType [RE: dlgSkillInterfaceMan "PopSelectWorkWnd" opens dlgSelectWork for
    /// WorkType 0, else the route window dlg{RegiusArmy,CrossArmy,SeaRover,Hunter,WeaponDealer}SkillRoute of that WorkType].
    /// </summary>
    public static readonly string[] WorkRoutes = ["", "Regius Army", "Cross Army", "Sea Rover", "Hunter", "Weapon Dealer"];

    /// <summary>The six route-window keys that show "level + bonus" from property ADD_US_&lt;suffix&gt; [RE].</summary>
    public static readonly string[] WorkBonusSuffixes = ["YLZS", "YHCS", "QD", "JJ", "XFZ", "SSLK"];

    /// <summary>Silver per level of the old "WorkSkill &lt;key&gt;" text command; kept for reference, points replace it [server].</summary>
    public const int WorkStuntSilverPerLevel = 50_000;

    public const int AutoSkillSlots = 4;

    private Systems070Directory Systems => Systems070Directory.Of(Context);

    // ---------------------------------------------------------------- routes and work stunts

    /// <summary>Opens the route window (dlgSelectWork while no route is chosen) and refreshes the points it shows.</summary>
    public void OpenWorkWindow()
    {
        RefreshWorkProperties();
        // TableRows appends. Unlike initial login, the profession window opens
        // with SkillAdv and UniqueSkill already populated. Replace their rows so
        // each UseUniqueSkill index still matches the saved skill list.
        SendSkillState();
        if (Character.WorkRoute > 0) SendRouteTree();
        Send(ChatPackets.Script(0, "PopSelectWorkWnd"), "(route window)");
    }

    public string SelectWork(int route)
    {
        if (route < 1 || route >= WorkRoutes.Length) return "There is no such development route.";
        // 0.70: the profession is chosen once (dlgSelectWork only opens while WorkType is 0; ebooktask: no way to change
        // it). A typed "SelectWork n" after the choice must not switch routes and re-spend the points [client].
        if (Character.WorkRoute != 0 && Character.WorkRoute != route)
            return $"You already follow the {WorkRoutes[Character.WorkRoute]} route. A profession is chosen once and cannot be changed.";
        bool first = Character.WorkRoute == 0;
        Character.WorkRoute = route;
        Save();
        RefreshStats();
        // the guide marks "The Birth of New Hero" done once a route is chosen
        if (Character.Quests.Any(q => q.Id == ProfessionQuestId)) SendQuestState();
        OpenWorkWindow();
        // after the route window, so the notice shows above it
        if (first) PointToProfessionMentor();
        // both names: the choice window has the route's, the character window and the articles the profession's
        if (first) return $"You chose {ProfessionOutfits.NameOf(route)} and follow the {WorkRoutes[route]} route. Spend your sea, land and crafting points on its special skills ({WorkStuntCatalog.Stunts.Count} known).";
        return $"You follow the {WorkRoutes[route]} route. Spend your sea, land and crafting points on its special skills ({WorkStuntCatalog.Stunts.Count} known).";
    }

    /// <summary>
    /// After the first profession choice: "The Birth of New Hero" (740) asks the player to report to the Profession Mentor
    /// (NewTask.idres [1-740-N]). A character that chose before taking the task gets it now; the [Information] notice and the
    /// Voyage Log tracker (objective ready, walk link to the mentor) point the way [server choice: the 0.70 client has no
    /// redirect window of its own].
    /// </summary>
    private void PointToProfessionMentor()
    {
        if (!IsV070 || QuestCompleted(ProfessionQuestId) || QuestBook.Find(ProfessionQuestId) is not { } quest) return;
        if (!QuestActive(ProfessionQuestId))
        {
            if (!QuestAvailable(quest)) return;
            StartQuest(quest);
        }
        string mentor = Context.Data.Npcs.TryGetValue(quest.ReturnTo, out NpcDefinition? npc) ? npc.Called : "the Profession Mentor";
        SystemMessage($"[Information] Profession chosen. Report to {mentor} to finish {QuestTitle(quest)}.", SystemMessageKind.Information);
        Send(UiPackets.Custom("NewTaskFlash"), "(task ready)");
    }

    public int WorkStuntLevel(string key) => Character.UniqueSkills.FirstOrDefault(e => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Level ?? 0;

    private static readonly string[] NonCraftSkills = ["SKILL_HAND", "SKILL_SWORD", "SKILL_FALCHION", "SKILL_AXE", "SKILL_SHOT", "SKILL_SEABATTLE", "SKILL_NAVIGATE", "SKILL_SPEECHCRAFT"];

    /// <summary>Profession level of the route points and the profession HP/SP bonus: the vocation level (at most 120).</summary>
    public int ProfessionPoints070Level => Math.Min(VocationRule.MaxLevel, VocationLevel);

    /// <summary>
    /// Route points of one pool, from the profession level alone (0.70 ebooktask [EB040901-905], research secB [high]): each
    /// profession gets a Land / Sea / Production point at fixed profession levels (Royal Military Officer 20 / 35 / 5 at 120,
    /// Imperial Guardian 35 / 20 / 5, Pirate, Hunter and Armed Businessman 28 / 28 / 5); minus the levels already spent on the
    /// stunts of that pool (WorkStunt.Pool). No route chosen: no points. Without the research file the old [server] rule
    /// (skill level / 2) stays.
    /// </summary>
    public int WorkPointsEarned(string pool)
    {
        if (Context.Data.Research070.Professions.Count > 0)
            return Context.Data.Research070.Profession(Character.WorkRoute)?.Points(pool, ProfessionPoints070Level) ?? 0;
        return pool switch
        {
            "Sea" => SkillLevel("SKILL_SEABATTLE") / 2,
            "Land" => BattleSkills.Max(SkillLevel) / 2,
            _ => SkillKeys().Where(k => !NonCraftSkills.Contains(k)).Select(SkillLevel).DefaultIfEmpty(0).Max() / 2,
        };
    }

    public int WorkPointsSpent(string pool)
        => Character.UniqueSkills.Where(e => WorkStuntCatalog.Find(e.Key) is { } s && s.Pool == pool).Sum(e => e.Level);

    public int WorkPoints(string pool) => Math.Max(0, WorkPointsEarned(pool) - WorkPointsSpent(pool));

    /// <summary>The levels of the special skills bought with profession points.</summary>
    private Dictionary<string, int> WorkStuntLevels()
        => Character.UniqueSkills.Where(e => WorkStuntCatalog.Find(e.Key) != null).GroupBy(e => WorkStuntCatalog.Find(e.Key)!.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Max(e => e.Level), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The tree of the character's profession for the route window, before it opens: "usRoute" (it replaces the list) and
    /// "usRoute+" with four words a skill: "&lt;key&gt; &lt;highest level&gt; &lt;points to spend on its page first&gt; &lt;key=level,...&gt;" ("-" for
    /// none). The 0.70 client does not know the word and ignores it.
    /// </summary>
    private void SendRouteTree()
    {
        var parts = new List<string> { "" };
        foreach (WorkStuntNode node in WorkStuntCatalog.Nodes.Values.Where(n => n.Profession == Character.WorkRoute))
        {
            string entry = $" {node.Key} {node.MaxLevel} {node.Points} {(node.Requires.Count == 0 ? "-" : string.Join(",", node.Requires.Select(r => $"{r.Key}={r.Level}")))}";
            if (parts[^1].Length + entry.Length > TutorListLength) parts.Add("");
            parts[^1] += entry;
        }
        for (int i = 0; i < parts.Count; i++) Send(ChatPackets.Script(0, (i == 0 ? "usRoute" : "usRoute+") + parts[i]), "(profession tree)");
    }

    /// <summary>WorkType, SeaPoints / LandPoints / MakePoints and the ADD_US_* bonuses (0 [server]) of the route windows.</summary>
    public void RefreshWorkProperties()
    {
        void Put(string name, object value)
        {
            if (PropertyTable.Has(name) && !Equals(Properties.TryGetValue(name, out object? old) ? old : null, value))
                SetProperty(name, value, visibleToOthers: name == "WorkType");
        }
        Put("WorkType", Character.WorkRoute);
        Put("SeaPoints", WorkPoints("Sea"));
        Put("LandPoints", WorkPoints("Land"));
        Put("MakePoints", WorkPoints("Make"));
        foreach (string suffix in WorkBonusSuffixes) Put("ADD_US_" + suffix, 0);
    }

    /// <summary>The old text twin "WorkSkill &lt;key&gt;": one level, through the same point rule as the route window.</summary>
    public string LearnWorkStunt(string key)
    {
        WorkStunt? stunt = WorkStuntCatalog.Find(key);
        return stunt == null ? $"No work stunt {key}." : RaiseWorkStunts([(stunt.Key, 1)]);
    }

    /// <summary>
    /// The route window's btnSure: "WorkUSKill &lt;KEY&gt; &lt;levels&gt; &lt;KEY&gt; &lt;levels&gt; ..." [RE]. All raises are checked first
    /// (route chosen, a skill of this profession's tree, highest level, one point of the key's pool per level, and what the tree asks
    /// for: other skills and points already spent on the page, in whatever order it can be learned); then applied together.
    /// </summary>
    public string RaiseWorkStunts(IReadOnlyList<(string Key, int Levels)> raises)
        => RaiseWorkStunts(raises, out _);

    internal string RaiseWorkStunts(IReadOnlyList<(string Key, int Levels)> raises, out SystemMessageKind kind)
    {
        kind = SystemMessageKind.Information;
        if (Character.WorkRoute == 0) return "Choose a development route first (SelectWork).";
        var wanted = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, int levels) in raises)
        {
            WorkStunt? stunt = WorkStuntCatalog.Find(key);
            if (stunt == null) return $"No work stunt {key}.";
            if (levels <= 0) continue;
            wanted[stunt.Key] = wanted.GetValueOrDefault(stunt.Key) + levels;
        }
        if (wanted.Count == 0) return "Nothing to learn.";
        foreach ((string key, int levels) in wanted)
        {
            WorkStunt stunt = WorkStuntCatalog.Find(key)!;
            if (WorkStuntCatalog.Node(Character.WorkRoute, key) is not { } node) return $"{stunt.Title} is not a special skill of your profession.";
            if (WorkStuntLevel(key) + levels > node.MaxLevel) return $"{stunt.Title} is at its highest level ({node.MaxLevel}).";
        }
        foreach (IGrouping<string, KeyValuePair<string, int>> pool in wanted.GroupBy(pair => WorkStuntCatalog.Find(pair.Key)!.Pool))
        {
            int need = pool.Sum(pair => pair.Value);
            if (need > WorkPoints(pool.Key))
                return $"That needs {need} {pool.Key.ToLowerInvariant()} point(s); you have {WorkPoints(pool.Key)}.";
        }
        if (WorkStuntTree.Raise(Character.WorkRoute, WorkStuntLevels(), wanted) is { } lack)
        {
            string title = WorkStuntCatalog.Find(lack.Key)!.Title;
            if (lack.Reason == "skill") return $"{title} needs {WorkStuntCatalog.Find(lack.Other)!.Title} level {lack.Want} (you have {lack.Have}).";
            return WorkStuntCatalog.Find(lack.Key)!.Sea
                ? $"{title} needs {lack.Want} points spent on Sea Battle skills first ({lack.Have} so far)."
                : $"{title} needs {lack.Want} points spent on Land Battle skills first ({lack.Have} so far).";
        }
        foreach ((string key, int levels) in wanted)
        {
            UniqueSkillEntry? entry = Character.UniqueSkills.FirstOrDefault(e => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (entry == null) Character.UniqueSkills.Add(new UniqueSkillEntry { Key = key, Level = levels });
            else entry.Level += levels;
            Log.Info(Tag, $"{Name} raises work stunt {key} to {WorkStuntLevel(key)}");
        }
        SendSkillState();
        RefreshWorkProperties();
        RefreshStats();
        Save();
        // One upgrade sound per confirmed batch, even when buying several ranks.
        kind = SystemMessageKind.Upgrade;
        return "You learn " + string.Join(", ", wanted.Keys.Select(key => $"{WorkStuntCatalog.Find(key)!.Title} level {WorkStuntLevel(key)}")) + ".";
    }

    /// <summary>Uses an active work stunt from the Command window (UseUniqueSkill row): SP, cooldown, the buff of its title.</summary>
    private void UseWorkStunt(UniqueSkillEntry entry, ClientSession? patient = null)
    {
        WorkStunt? stunt = WorkStuntCatalog.Find(entry.Key);
        if (stunt == null) return;
        if (!stunt.Active)
        {
            SystemMessage("That special skill is passive: it works without being used.");
            return;
        }
        if (stunt.Sea != AtSea)
        {
            SystemMessage(stunt.Sea ? "That special skill can only be used at sea." : "That special skill can only be used on land.");
            return;
        }
        if (_skillReady.TryGetValue(entry.Key, out DateTime ready) && ready > GameClock.UtcNow)
        {
            SystemMessage($"That special skill is ready again in {Math.Ceiling((ready - GameClock.UtcNow).TotalSeconds)} seconds.");
            return;
        }
        if (Sp < stunt.SpCost)
        {
            SystemMessage($"That special skill needs {stunt.SpCost} SP.");
            return;
        }
        if (WorkStuntRefusal(stunt) is { } refusal)
        {
            SystemMessage(refusal);
            return;
        }
        if (Hp <= 0 || !InWorld || (AtSea && SeaSunk)) return;
        bool support = IsSupport(stunt.Key);
        if (support && !CastSupport(stunt.Key, entry.Level, patient)) return;
        SetSp(Sp - stunt.SpCost);
        int cooldown = WorkStuntCooldown(stunt);
        _skillReady[entry.Key] = GameClock.UtcNow.AddSeconds(cooldown);
        Send(ChatPackets.Script(0, $"UniqueSkillReload {entry.Key} {cooldown * 1000}"), "(work stunt cooldown)");
        if (!support)
        {
            if (stunt.Buff.Length > 0) ApplyBuff(stunt.Buff, stunt.DurationSeconds, "work stunt " + entry.Key);
            PerformWorkStunt(stunt, entry.Level);
        }
        SystemMessage($"{stunt.Title} (level {entry.Level}).");
        Log.Info(Tag, $"{Name} uses work stunt {entry.Key}");
    }

    // ---------------------------------------------------------------- auto-play skills

    /// <summary>
    /// dlgPetShortCut's four auto slots [RE]: "csAddAutoSkill &lt;key&gt; &lt;slot 0-3&gt;" / "csRemoveAutoSkill &lt;slot&gt;"; the server answers
    /// "scSkillSet 1" (confirmed; anything else cancels the client's change) and "scSkillUpdate a,b,c,d", and sets the pet's
    /// AutoSkillList. A learned special skill fits a slot; while the player auto-attacks the first ready one is used [server].
    /// </summary>
    public string AddAutoSkill(string key, int slot)
    {
        // with a pet out, its skills go into the pet bar's slots (ClientSession.PetSkills.cs)
        if (TryAddPetAutoSkill(key, slot, out string petMessage)) return petMessage;
        string refusal = slot < 0 || slot >= AutoSkillSlots ? $"Auto skill slots are 0-{AutoSkillSlots - 1}."
            : (PetAutoSkillLock & (1 << slot)) == 0 ? "That auto skill slot is locked."
            : !Character.UniqueSkills.Any(e => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) ? "You have not learned that special skill." : "";
        if (refusal.Length > 0)
        {
            Send(ChatPackets.Script(0, "scSkillSet 0"), "(auto skill refused)");
            return refusal;
        }
        Character.AutoSkills[slot] = Character.UniqueSkills.First(e => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Key;
        Save();
        SendAutoSkills(confirm: true);
        return $"Auto skill slot {slot}: {key}.";
    }

    public string RemoveAutoSkill(int slot)
    {
        if (TryRemovePetAutoSkill(slot, out string petMessage)) return petMessage;
        if (!Character.AutoSkills.Remove(slot))
        {
            Send(ChatPackets.Script(0, "scSkillSet 0"), "(auto skill refused)");
            return "That auto skill slot is empty.";
        }
        Save();
        SendAutoSkills(confirm: true);
        return $"Auto skill slot {slot} cleared.";
    }

    /// <summary>Unlocked pet bar slots (bit n = slot n): all four [server].</summary>
    public int PetAutoSkillLock => (1 << AutoSkillSlots) - 1;

    /// <summary>The four slot keys, comma-joined ("" = empty slot): scSkillUpdate and the pet's AutoSkillList.</summary>
    public string AutoSkillList()
    {
        Character.AutoSkills.Keys.Where(k => k < 0 || k >= AutoSkillSlots).ToList().ForEach(k => Character.AutoSkills.Remove(k));
        return string.Join(",", Enumerable.Range(0, AutoSkillSlots).Select(i => Character.AutoSkills.GetValueOrDefault(i, "")));
    }

    private void SendAutoSkills(bool confirm)
    {
        if (confirm) Send(ChatPackets.Script(0, "scSkillSet 1"), "(auto skill confirmed)");
        Send(ChatPackets.Script(0, "scSkillUpdate " + AutoSkillList()), "(auto skills)");
        if (PropertyTable.Has("AutoSkillList")) UpdatePet(new PropertyBag { ["AutoSkillList"] = AutoSkillList() });
    }

    /// <summary>While auto-attacking, the first ready auto skill (in slot order) with enough SP is used [server rule].</summary>
    private void TickAutoSkills()
    {
        if (Character.AutoSkills.Count == 0 || Hp <= 0 || Stunned) return;
        foreach ((int _, string key) in Character.AutoSkills.OrderBy(pair => pair.Key))
        {
            int row = Character.UniqueSkills.FindIndex(e => e.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (row < 0 || (_skillReady.TryGetValue(Character.UniqueSkills[row].Key, out DateTime ready) && ready > GameClock.UtcNow)) continue;
            UseUniqueSkill(row);
            return;
        }
    }

    // ---------------------------------------------------------------- captain fleets

    /// <summary>FleetName (visible) and FleetOpen = the own fleet recruits (AskFleetOpen toggles it) [RE: dlgConsortia fleet pages].</summary>
    public void RefreshFleetProperties()
    {
        FleetGroup? fleet = Systems.FleetOf(Name);
        Character.FleetGroup = fleet?.Name ?? "";
        if (PropertyTable.Has("FleetName")) SetProperty("FleetName", fleet?.Name ?? "", visibleToOthers: true);
        if (PropertyTable.Has("FleetOpen")) SetProperty("FleetOpen", fleet is { Recruiting: true } ? 1 : 0);
    }

    private void TellFleet(FleetGroup fleet, string text)
    {
        foreach (ClientSession member in Context.World.Sessions.Where(s => s.InWorld && fleet.Members.Contains(s.Name, StringComparer.OrdinalIgnoreCase)))
            member.SystemMessage(text, SystemMessageKind.System);
    }

    private static string Fleetless => "You are in no captain's fleet.";

    /// <summary>A wn_3dwnd text-table row "ut &lt;table&gt;\b&lt;cell&gt;..." (cells cleaned of 0x08 and line breaks, empty stays empty).</summary>
    public static string TextRow(int table, params object[] cells)
        => $"ut {table}" + string.Concat(cells.Select(cell => UiPackets.FieldSeparator + (Convert.ToString(cell, System.Globalization.CultureInfo.InvariantCulture) ?? "")
            .Replace("\r", "").Replace('\n', ' ').Replace(UiPackets.FieldSeparator, ' ')));

    private void SendText(string text, string note) => Send(ChatPackets.Script(0, text), note);

    /// <summary>
    /// A listing that only repeats what a 0.70 window already shows (route tree, auction pages, fleet lists, celebrity lists):
    /// kept as the text twin for the 1.21 client and headless tools, dropped for 0.70 sessions so the original's chat is not
    /// flooded with raw keys (audit 73.6). Results of actions and refusals are still told.
    /// </summary>
    public string WindowEcho(string text) => IsV070 ? "" : text;

    /// <summary>A 0x1b script line on object 0 (wn_3dwnd text tables, window verbs).</summary>
    public void SendScript(string text, string note) => SendText(text, note);

    /// <summary>One space-free token for verbs the client splits on spaces (0x03 joins the words, as the client's own chat does).</summary>
    public static string SpaceFree(string text) => string.IsNullOrEmpty(text) ? "-" : text.Replace(' ', '\u0003');

    private bool FleetOfficer(FleetGroup fleet) => fleet.Captain.Equals(Name, StringComparison.OrdinalIgnoreCase) || fleet.ViceCaptain.Equals(Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>dlgMarineList [RE]: "ShowFleetList" opens it; table 16 rows: fleet, open 1|0, members, max, glory, fund, captain, vice, bulletin.</summary>
    public void ShowFleetList()
    {
        SendText("ShowFleetList", "(fleet list)");
        SendText("ct 16", "(fleet list cleared)");
        foreach (FleetGroup fleet in Systems.Fleets)
            SendText(TextRow(16, fleet.Name, fleet.Recruiting ? 1 : 0, fleet.Members.Count, Systems.FleetLimit, fleet.Glory, fleet.Fund,
                fleet.Captain, fleet.ViceCaptain, fleet.Bulletin), "(fleet row)");
    }

    private void SendFleetMembers(FleetGroup fleet)
    {
        SendText("ct 11", "(fleet members cleared)");
        foreach (string member in fleet.Members)
        {
            int job = member.Equals(fleet.Captain, StringComparison.OrdinalIgnoreCase) ? 2 : member.Equals(fleet.ViceCaptain, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            SendText(TextRow(11, member, job switch { 2 => "Captain", 1 => "Vice captain", _ => "Member" }, job, Context.World.FindPlayer(member) != null ? 1 : 0), "(fleet member)");
        }
    }

    private void SendFleetApplicants(FleetGroup fleet)
    {
        SendText("ct 12", "(fleet applicants cleared)");
        foreach (string applicant in fleet.Applicants)
        {
            CharacterRecord? record = MailDirectory.Find(Context, applicant);
            string time = fleet.AppliedAt.TryGetValue(applicant, out long at) ? DateTimeOffset.FromUnixTimeSeconds(at).ToLocalTime().ToString("MM-dd HH:mm") : "";
            SendText(TextRow(12, applicant, record?.Skills.Sum(s => s.Level) ?? 0, NationOf(record), time, "", "", "", applicant), "(fleet applicant)");
        }
    }

    private string NationOf(CharacterRecord? record)
        => record == null ? "" : Nations.NationOf(record, Rule.Nobility);

    public string FleetCommand(string verb, string[] args, bool agreed = false)
    {
        string Arg(int i) => args.Length > i ? args[i] : "";
        FleetGroup? mine = Systems.FleetOf(Name);
        FleetGroup? named = args.Length > 0 ? Systems.Fleet(Arg(0)) : null;
        switch (verb)
        {
            case "AskFleetOpen":
            {
                // The fleet page's recruit switch [RE: "AskFleetOpen <fleet>"]; without a fleet the word founds one (text twin).
                if (mine != null)
                {
                    if (!mine.Captain.Equals(Name, StringComparison.OrdinalIgnoreCase)) return "Only the captain opens or closes recruiting.";
                    mine.Recruiting = !mine.Recruiting;
                    Systems.Save();
                    foreach (string member in mine.Members) Context.World.FindPlayer(member)?.RefreshFleetProperties();
                    return mine.Recruiting ? $"{mine.Name} takes new members." : $"{mine.Name} takes no new members.";
                }
                string name = string.Join(' ', args).Replace('\u0003', ' ').Trim();
                if (name.Length is < 2 or > 16) return "A fleet name has 2 to 16 letters.";
                if (Systems.Fleet(name) != null) return $"A fleet named {name} exists.";
                // Research secF #0 [high]: a fleet is founded inside a guild for 100,000 silver (its first fund), at most 10 a guild.
                FleetRule070 rule = Context.Data.Research070.Fleets;
                Guild? guild = GuildDirectory.Of(Context, Name);
                if (guild == null) return "A captain's fleet is founded inside a guild: join a guild first.";
                if (Systems.Fleets.Count(f => GuildDirectory.Same(f.Guild, guild.Name)) >= rule.MaxPerGuild) return $"{guild.Name} already has {rule.MaxPerGuild} fleets.";
                if (Money < rule.CreateFee) return $"Founding a fleet costs {rule.CreateFee:N0} silver coins.";
                if (!agreed) return AskToPay($"Founding a fleet costs {rule.CreateFee:N0} silver coins. Do you pay?", () => FleetCommand(verb, args, agreed: true));
                SetMoney(Money - rule.CreateFee);
                FleetGroup fleet = Systems.Open(name, Name, guild.Name, rule.CreateFee);
                RefreshFleetProperties();
                return $"You open the fleet {fleet.Name} of {guild.Name} as its captain ({rule.CreateFee:N0} silver coins into its fund).";
            }
            case "AskFleetState":
            case "JoinFleet" when args.Length == 0:
                ShowFleetList();
                if (IsV070) return "";
                return Systems.Fleets.Count == 0 ? "No captain's fleet sails yet." : "Fleets: " + string.Join(", ", Systems.Fleets.Select(f => $"{f.Name} ({f.Members.Count}, captain {f.Captain}{(f.Recruiting ? "" : ", closed")})"));
            case "JoinFleet":
            case "AskFleetJoin" when args.Length < 2:
            {
                FleetGroup? fleet = Systems.Fleet(string.Join(' ', args).Replace('\u0003', ' '));
                if (fleet == null) return "No such fleet.";
                if (mine != null) return $"You already sail in {mine.Name}.";
                if (!fleet.Recruiting) return $"{fleet.Name} takes no new members.";
                if (!fleet.Applicants.Contains(Name, StringComparer.OrdinalIgnoreCase)) fleet.Applicants.Add(Name);
                fleet.AppliedAt[Name] = GameClock.UnixSeconds;
                Systems.Save();
                TellFleet(fleet, $"{Name} asks to join {fleet.Name}.");
                return $"You ask to join {fleet.Name}.";
            }
            case "AskFleetJoin":
            {
                // AskFleetJoin <fleet> <player> 1 = admit, 0 = refuse [RE: "%s %s %d"]; captain or vice captain.
                FleetGroup? fleet = named;
                if (fleet == null || !FleetOfficer(fleet)) return "Only the captain admits members.";
                string player = Arg(1);
                fleet.Applicants.RemoveAll(a => a.Equals(player, StringComparison.OrdinalIgnoreCase));
                fleet.AppliedAt.Remove(player);
                if (Arg(2) != "1")
                {
                    Systems.Save();
                    SendFleetApplicants(fleet);
                    return $"You turn {player} away.";
                }
                if (fleet.Members.Count >= Systems.FleetLimit) return $"A fleet holds {Systems.FleetLimit} captains.";
                if (Systems.FleetOf(player) != null) return $"{player} already sails in a fleet.";
                fleet.Members.Add(MailDirectory.Find(Context, player)?.Name ?? player);
                Systems.Save();
                Context.World.FindPlayer(player)?.RefreshFleetProperties();
                TellFleet(fleet, $"{player} joins {fleet.Name}.");
                SendFleetApplicants(fleet);
                SendFleetMembers(fleet);
                return "";
            }
            case "AskFleetKick":
            {
                if (mine == null || !FleetOfficer(mine)) return "Only the captain sends members away.";
                string player = Arg(args.Length > 1 ? 1 : 0);
                if (player.Equals(Name, StringComparison.OrdinalIgnoreCase) || player.Equals(mine.Captain, StringComparison.OrdinalIgnoreCase)
                    || mine.Members.RemoveAll(m => m.Equals(player, StringComparison.OrdinalIgnoreCase)) == 0) return $"{player} is not in your fleet.";
                if (mine.ViceCaptain.Equals(player, StringComparison.OrdinalIgnoreCase)) mine.ViceCaptain = "";
                Systems.Save();
                Context.World.FindPlayer(player)?.RefreshFleetProperties();
                TellFleet(mine, $"{player} was sent away from {mine.Name}.");
                SendFleetMembers(mine);
                return $"{player} leaves {mine.Name}.";
            }
            case "AskFleetQuit":
            {
                if (mine == null) return Fleetless;
                mine.Members.RemoveAll(m => m.Equals(Name, StringComparison.OrdinalIgnoreCase));
                if (mine.ViceCaptain.Equals(Name, StringComparison.OrdinalIgnoreCase)) mine.ViceCaptain = "";
                if (mine.Members.Count == 0) Systems.Dismiss(mine);
                else
                {
                    if (mine.Captain.Equals(Name, StringComparison.OrdinalIgnoreCase))
                    {
                        mine.Captain = mine.ViceCaptain.Length > 0 ? mine.ViceCaptain : mine.Members[0];
                        if (mine.ViceCaptain.Equals(mine.Captain, StringComparison.OrdinalIgnoreCase)) mine.ViceCaptain = "";
                    }
                    Systems.Save();
                    TellFleet(mine, $"{Name} leaves {mine.Name}; captain {mine.Captain}.");
                }
                RefreshFleetProperties();
                return $"You leave {mine.Name}.";
            }
            case "AskFleetDismiss":
            {
                if (mine == null || !mine.Captain.Equals(Name, StringComparison.OrdinalIgnoreCase)) return "Only the captain dismisses the fleet.";
                List<string> members = mine.Members.ToList();
                Systems.Dismiss(mine);
                foreach (string member in members) Context.World.FindPlayer(member)?.RefreshFleetProperties();
                foreach (string member in members) Context.World.FindPlayer(member)?.SystemMessage($"{mine.Name} is dismissed.", SystemMessageKind.System);
                return "";
            }
            case "AskFleetInstate":
            {
                // AskFleetInstate <fleet> <player> <job>: 0 member, 1 vice captain [RE]; 2 hands the fleet over [server].
                if (mine == null || !mine.Captain.Equals(Name, StringComparison.OrdinalIgnoreCase)) return "Only the captain appoints officers.";
                string? found = mine.Members.FirstOrDefault(m => m.Equals(Arg(1), StringComparison.OrdinalIgnoreCase));
                if (found == null) return $"{Arg(1)} is not in your fleet.";
                switch (Arg(2))
                {
                    case "1":
                        mine.ViceCaptain = found;
                        TellFleet(mine, $"{found} is now the vice captain of {mine.Name}.");
                        break;
                    case "2":
                        if (mine.ViceCaptain.Equals(found, StringComparison.OrdinalIgnoreCase)) mine.ViceCaptain = "";
                        mine.Captain = found;
                        TellFleet(mine, $"{found} is now the captain of {mine.Name}.");
                        break;
                    default:
                        if (mine.ViceCaptain.Equals(found, StringComparison.OrdinalIgnoreCase)) mine.ViceCaptain = "";
                        TellFleet(mine, $"{found} is a member of {mine.Name}.");
                        break;
                }
                Systems.Save();
                SendFleetMembers(mine);
                return "";
            }
            case "AskFleetModifyBulletin":
            {
                if (mine == null || !FleetOfficer(mine)) return "Only the captain writes the bulletin.";
                mine.Bulletin = string.Join(' ', args.Skip(1)).Replace('\u0003', ' ');
                Systems.Save();
                SendText("Bulletin " + mine.Bulletin, "(fleet bulletin)");
                return "The fleet bulletin is changed.";
            }
            case "AskFleetApplyerList":
            {
                FleetGroup? fleet = named ?? mine;
                if (fleet == null) return Fleetless;
                SendFleetApplicants(fleet);
                return WindowEcho(fleet.Applicants.Count == 0 ? "Nobody asks to join." : "Applicants: " + string.Join(", ", fleet.Applicants));
            }
            case "AskFleetInfo":
            {
                FleetGroup? fleet = named ?? mine;
                if (fleet == null) return Fleetless;
                // "FleetInfo <captain>,<vice>,<fund>,<glory>,<members>,<max>" [RE: comma-separated].
                SendText($"FleetInfo {fleet.Captain},{fleet.ViceCaptain},{fleet.Fund},{fleet.Glory},{fleet.Members.Count},{Systems.FleetLimit}", "(fleet info)");
                return WindowEcho($"{fleet.Name}: captain {fleet.Captain}; {string.Join(", ", fleet.Members)}");
            }
            case "AskFleetQueryBulletin":
            {
                FleetGroup? fleet = named ?? mine;
                if (fleet == null) return Fleetless;
                SendText("Bulletin " + fleet.Bulletin, "(fleet bulletin)");
                return "";
            }
            case "AskFleetMemberList":
            {
                FleetGroup? fleet = named ?? mine;
                if (fleet == null) return Fleetless;
                SendFleetMembers(fleet);
                return "";
            }
            case "AskFleetMemberInfo":
            {
                FleetGroup? fleet = named ?? mine;
                string member = Arg(1).Length > 0 ? Arg(1) : Name;
                CharacterRecord? record = MailDirectory.Find(Context, member);
                if (fleet == null || record == null) return "No such fleet member.";
                ClientSession? online = Context.World.FindPlayer(record.Name);
                int total = online?.TotalSkillLevel ?? record.Skills.Sum(s => s.Level);
                int photo = online != null && online.Portrait != 0 ? online.Portrait : record.Face;
                // "FleetMemberInfo <profession 1-5>,<level>,<nation>,<title>,<total skill>,<photo>,<name>" [RE]; profession = the
                // work route, level = the highest skill level [server].
                int level = online != null ? online.SkillKeys().Select(online.SkillLevel).DefaultIfEmpty(0).Max() : record.Skills.Select(s => s.Level).DefaultIfEmpty(0).Max();
                SendText($"FleetMemberInfo {Math.Max(1, record.WorkRoute)},{level},{NationOf(record).Replace(',', ' ')},{record.Title.Replace(',', ' ')},{total},{photo},{record.Name}", "(fleet member info)");
                return "";
            }
        }
        return "";
    }

    // ---------------------------------------------------------------- auction house (0.70 dlgLeaveExchange)

    /// <summary>Item views of dlgLeaveExchange [RE]: 39 search results, 40 the article being consigned (slot 1), 41 own lots.</summary>
    public const int AuctionResultsView = 39;
    public const int AuctionConsignView = 40;
    public const int AuctionOwnView = 41;
    /// <summary>"POSTSELL_PAYTYPE n": 3 = silver price input, 4 = points [RE]; the server sells for silver only.</summary>
    public const int AuctionPaySilver = 3;

    private bool _auctionOpen;
    private int _auctionPage;
    private string[] _auctionCriteria = [];
    private readonly Dictionary<int, int> _auctionResults = [];
    private readonly Dictionary<int, int> _auctionOwn = [];
    private (int View, int Slot, string Item)? _consign;
    /// <summary>The copy on the sale slot: another whistle or worn piece that has come to its bag slot since is not sold for it.</summary>
    private ItemStack? _consigned;
    private int _auctionModify;

    /// <summary>The bag slot of the article in view 40, if any (tests).</summary>
    public string? ConsignedItem => _consign?.Item;

    /// <summary>"Select 40 0 1" [RE]: puts the article held on the cursor into the consign slot (it stays in the bag until sold), or takes it out.</summary>
    public bool OnAuctionSelect(int view, int how, int index)
    {
        if (view != AuctionConsignView) return false;
        if (Hand != null)
        {
            // the very copy in the hand: of two whistles each has its own pet
            (string item, int fromView, int fromSlot) = (Hand.Name, _handView, _handSlot);
            SetHand(null);
            return Consign(item, fromView, fromSlot);
        }
        ClearConsign();
        return true;
    }

    /// <summary>Text twin of the cursor drop: "AskPostSellPut &lt;view&gt; &lt;index&gt;" consigns that bag slot.</summary>
    public bool Consign(int view, int index)
    {
        if (OwnSlots(view) is not { } bag || !bag.TryGetValue(index, out ItemStack? item)) return false;
        return Consign(item.Name, view, index);
    }

    private bool Consign(string item, int view = 0, int index = 0)
    {
        if (index == 0)
            foreach (int v in new[] { ViewId.BagItems, ViewId.BagEquip, ViewId.BagArticle })
            {
                int slot = OwnSlots(v)!.Where(pair => pair.Value.Name == item).Select(pair => pair.Key).DefaultIfEmpty(0).Min();
                if (slot != 0)
                {
                    (view, index) = (v, slot);
                    break;
                }
            }
        if (index == 0 || OwnSlots(view) is not { } bag || !bag.TryGetValue(index, out ItemStack? stack)) return false;
        if (ConsignRefusal(stack, view) is { } refusal)
        {
            ClearConsign();
            Refuse(refusal);
            return true;
        }
        ClearConsign();
        _consign = (view, index, stack.Name);
        _consigned = stack;
        Send(ViewPackets.AddItem(AuctionConsignView, 1, ItemProperties(stack, 1)), "(consigned article)");
        return true;
    }

    /// <summary>Why an article cannot go up for auction, or null: quest articles and discovery logbooks (they belong to their
    /// owner's story), the ship's provisions, trade goods in the cabin and a pet that is out [server].</summary>
    private string? ConsignRefusal(ItemStack stack, int view)
    {
        // a lot taken back, unsold or bought in another city would carry the goods there without the ship
        if (view == ViewId.Cargo && Bought(stack)) return GoodsStayAboard;
        string name = Context.Data.NameOf(stack.Name);
        string type = Data.ItemCatalog.Text(stack.Name, "GoodsType");
        if (type == "Task") return $"{name} is a quest article and cannot go up for auction.";
        if (type == "Logbook") return $"{name} is a discovery logbook and cannot go up for auction.";
        if (stack.Name == ProvisionItem) return "Provisions cannot go up for auction.";
        if (Data.StarterClothes.Is(stack.Name)) return "Starter clothes cannot go up for auction: any tailor sells them.";
        if (stack.Pet != null && stack.Pet == ActivePet) return "Call your pet back before you put its whistle up for auction.";
        if (stack.Amount <= 0) return "Choose an article from your bag.";
        return null;
    }

    /// <summary>
    /// An auction refusal: a [Prompt] notice, which the client shows in the middle of the screen as well as in the chat
    /// (rc10 player report: "I can't sell or buy" - the plain chat line went unnoticed). Returns "" so the command adds
    /// no second line.
    /// </summary>
    private string Refuse(string text)
    {
        SystemMessage(text, SystemMessageKind.Prompt);
        return "";
    }

    /// <summary>A price as typed: digits with optional thousands separators ("12,000", "12 000", "12.000").</summary>
    private static long ParsePrice(string[] args, int i)
    {
        if (args.Length <= i) return 0;
        string digits = args[i].Replace(",", "").Replace(".", "").Replace("'", "").Replace("\u0003", "").Trim();
        return long.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long n) ? n : -1;
    }

    /// <summary>Highest price per piece a lot may ask [server]: keeps price x amount inside the silver a character can hold.</summary>
    public const long AuctionMaxPrice = 999_999_999;

    private void ClearConsign()
    {
        if (_consign == null) return;
        _consign = null;
        Send(ViewPackets.RemoveItem(AuctionConsignView, 1), "(consign slot empty)");
    }

    private static string TimeLeft(AuctionLot lot)
    {
        long seconds = Math.Max(0, lot.ExpiresAt - GameClock.UnixSeconds);
        return seconds >= 3600 ? $"{seconds / 3600}h" : $"{Math.Max(1, seconds / 60)}m";
    }

    private List<AuctionLot> OwnLots() => Systems.Lots.Where(l => l.Seller.Equals(Name, StringComparison.OrdinalIgnoreCase)).OrderBy(l => l.Id).ToList();

    /// <summary>Own lots: view 41 (Index = grid position + 1) and table 41 rows Index, name, -, price, time left, password.</summary>
    private void SendOwnLots()
    {
        ClearAuctionView(AuctionOwnView, _auctionOwn, Systems070Directory.LotsPerSeller);
        SendText("ct 41", "(own lots cleared)");
        List<AuctionLot> lots = OwnLots();
        for (int i = 0; i < lots.Count; i++)
        {
            AuctionLot lot = lots[i];
            _auctionOwn[i + 1] = lot.Id;
            Send(ViewPackets.AddItem(AuctionOwnView, i + 1, ItemProperties(lot.Copy(lot.Amount), i + 1)), "(own lot)");
            SendText(TextRow(41, i + 1, Context.Data.NameOf(lot.Item), "", lot.Price, TimeLeft(lot), lot.Password), "(own lot row)");
        }
    }

    private bool AuctionMatches(AuctionLot lot)
    {
        string[] c = _auctionCriteria;
        if (c.Length == 0) return true;
        if (c[0] == "1")
        {
            int Number(int i) => c.Length > i && int.TryParse(c[i], out int n) ? n : 0;
            int quality = Number(1), from = Number(2), to = Number(3);
            int level = Data.ItemCatalog.Number(lot.Item, "Level", 1);
            if (Data.ItemCatalog.Number(lot.Item, "Quality") < quality) return false;
            if (from > 0 && level < from) return false;
            if (to > 0 && level > to) return false;
            string name = Commands.TypedText.Of(c.Skip(4));
            return name.Length == 0 || ArticleMatches(lot.Item, name);
        }
        string wanted = Commands.TypedText.Of(c.Skip(c[0] == "0" ? 1 : 0));
        return wanted.Length == 0 || ArticleMatches(lot.Item, wanted);
    }

    /// <summary>Search page: view 39 (Index = grid position + 1), table 40 rows Index, name, -, price, amount, password, seller; PsSearchPage.</summary>
    private string SendAuctionPage()
    {
        var lots = Systems.Lots.Where(AuctionMatches).OrderBy(l => l.Id).ToList();
        int pages = Math.Max(1, (lots.Count + Systems070Directory.PageSize - 1) / Systems070Directory.PageSize);
        _auctionPage = Math.Clamp(_auctionPage, 0, pages - 1);
        var page = lots.Skip(_auctionPage * Systems070Directory.PageSize).Take(Systems070Directory.PageSize).ToList();
        ClearAuctionView(AuctionResultsView, _auctionResults, Systems070Directory.PageSize);
        SendText("ct 40", "(auction results cleared)");
        for (int i = 0; i < page.Count; i++)
        {
            AuctionLot lot = page[i];
            _auctionResults[i + 1] = lot.Id;
            Send(ViewPackets.AddItem(AuctionResultsView, i + 1, ItemProperties(lot.Copy(lot.Amount), i + 1)), "(auction lot)");
            SendText(TextRow(40, i + 1, Context.Data.NameOf(lot.Item), "", lot.Price, lot.Amount, lot.Password, lot.Seller), "(auction lot row)");
        }
        if (PropertyTable.Has("PsSearchPage")) SetProperty("PsSearchPage", lots.Count == 0 ? 0 : _auctionPage + 1);
        if (IsV070) return "";
        if (lots.Count == 0) return "No lot matches.";
        return $"Auction house page {_auctionPage + 1}/{pages}: " + string.Join("; ", page.Select((l, i) => $"{i + 1}) {LotText(l)}"));
    }

    private readonly HashSet<int> _auctionViews = [];

    /// <summary>
    /// Empties a dlgLeaveExchange grid item by item. The view itself stays: a ViewDelete + ViewCreate of view 39 with every
    /// results page re-showed the window, whose OnShow selects the Sell tab and sends AskPostSellPageSell, so the Buy tab
    /// flipped back to Sell after each search (audit 73.4) [RE: dlgLeaveExchange show handler].
    /// </summary>
    private void ClearAuctionView(int view, Dictionary<int, int> shown, int capacity)
    {
        if (_auctionViews.Add(view)) Send(ViewPackets.Create(view, capacity), "(auction view)");
        foreach (int index in shown.Keys.OrderBy(i => i)) Send(ViewPackets.RemoveItem(view, index), "(auction row removed)");
        shown.Clear();
    }

    public string AuctionCommand(string verb, string[] args)
    {
        int Number(int i) => args.Length > i && int.TryParse(args[i], out int n) ? n : 0;
        Systems.ExpireLots();
        switch (verb)
        {
            case "AskPostSellOpen":
                _auctionOpen = true;
                _auctionResults.Clear();
                _auctionOwn.Clear();
                foreach ((int view, int size) in new[] { (AuctionResultsView, Systems070Directory.PageSize), (AuctionConsignView, 1), (AuctionOwnView, Systems070Directory.LotsPerSeller) })
                {
                    Send(ViewPackets.Delete(view), "(auction view)");
                    Send(ViewPackets.Create(view, size), "(auction view)");
                    _auctionViews.Add(view);
                }
                SendText($"POSTSELL_PAYTYPE {AuctionPaySilver}", "(auction pay type)");
                if (PropertyTable.Has("PsSearchPage")) SetProperty("PsSearchPage", 0);
                return "";
            case "AskPostSellPageSell":
            {
                SendOwnLots();
                List<AuctionLot> own = OwnLots();
                if (IsV070) return "";
                return own.Count == 0 ? "You have nothing up for sale." : "Your lots: " + string.Join("; ", own.Select((l, i) => $"{i + 1}) {LotText(l)}"));
            }
            case "AskPostSellPageSearch":
                _auctionPage = 0;
                _auctionCriteria = [];
                return SendAuctionPage();
            case "AskPostSellSearch":
                _auctionPage = 0;
                _auctionCriteria = args;
                return SendAuctionPage();
            case "AskPostSellNext":
            case "AskPostSellPrev":
                if (args.Length > 0) _auctionCriteria = args;
                _auctionPage += verb == "AskPostSellNext" ? 1 : -1;
                return SendAuctionPage();
            case "AskPostSellPut":
            {
                if (!Consign(Number(0), Number(1))) return Refuse("Choose an article from your bag: pick it up there and drop it on the sale slot.");
                return _consign is { } put ? $"{Context.Data.NameOf(put.Item)} is in the sale slot: set a price and press Sell." : "";
            }
            case "AskPostSellSell":
            {
                // AskPostSellSell <payType> <price> <24|48> [<password>] [RE]: the article in view 40.
                long price = ParsePrice(args, 1);
                int hours = Number(2) == 48 ? 48 : 24;
                string password = args.Length > 3 ? args[3].Trim() : "";
                if (Number(0) == 4) return Refuse("The auction house takes silver coins only.");
                if (price < 0) return Refuse("Enter the price as a whole number of silver coins.");
                if (price == 0) return Refuse("Enter a price in silver coins first.");
                if (price > AuctionMaxPrice) return Refuse($"The highest price the auction house takes is {AuctionMaxPrice:N0} silver coins.");
                if (OwnLots().Count >= Systems070Directory.LotsPerSeller) return Refuse($"You can have {Systems070Directory.LotsPerSeller} lots up at once: take one back or wait until one sells.");
                if (_consign is not { } consigned || OwnSlots(consigned.View) is not { } bag || !bag.TryGetValue(consigned.Slot, out ItemStack? item) || item.Name != consigned.Item
                    || item.Found != (_consigned?.Found == true)
                    || (Economy.ItemQuality.Distinct(item) || Economy.ItemQuality.Distinct(_consigned)) && !ReferenceEquals(item, _consigned))
                {
                    ClearConsign();
                    return Refuse("Put an article into the sale slot first: pick it up in your bag and drop it on the slot.");
                }
                if (ConsignRefusal(item, consigned.View) is { } refusal)
                {
                    ClearConsign();
                    return Refuse(refusal);
                }
                ClearConsign();
                AuctionLot lot = Systems.List(Name, item.Name, item.Photo, item.Amount, price, hours, password, copy: WithReadings(Part(item, item.Amount)));
                if (Hand != null && Hand.Name == item.Name) SetHand(null);
                TakeFrom(consigned.View, consigned.Slot, item.Amount, "(put up for auction)");
                Save();
                SendOwnLots();
                return $"Lot {lot.Id}: {lot.Amount} x {Context.Data.NameOf(lot.Item)} for {price:N0} silver coins each, {hours} hours.";
            }
            case "AskPostSellUnSell":
            {
                AuctionLot? lot = _auctionOwn.TryGetValue(Number(0), out int id) ? Systems.Lot(id) : null;
                if (lot == null || !lot.Seller.Equals(Name, StringComparison.OrdinalIgnoreCase)) return Refuse("Choose one of your own lots first.");
                if (!HasRoomFor(lot.Item, lot.Amount, lot.Copy(1))) return Refuse($"Your bag has no room for {lot.Amount} x {Context.Data.NameOf(lot.Item)}: make room first.");
                Systems.Remove(lot);
                ReceiveIntoBag(lot.Item, lot.Photo, lot.Amount, "(auction lot withdrawn)", lot.Copy(lot.Amount));
                Save();
                SendOwnLots();
                return $"You take your {Context.Data.NameOf(lot.Item)} back.";
            }
            case "AskPostSellModify":
            {
                // The client sends only the row [RE]: the server asks the new price with an input box, answered by
                // "AskPostSellPrice <price>"; a second number sets it at once (text twin).
                AuctionLot? lot = _auctionOwn.TryGetValue(Number(0), out int id) ? Systems.Lot(id) : null;
                if (lot == null || !lot.Seller.Equals(Name, StringComparison.OrdinalIgnoreCase)) return Refuse("Choose one of your own lots first.");
                if (Number(1) > 0) return Reprice(lot, Number(1));
                _auctionModify = lot.Id;
                Send(UiPackets.InputBox("AskPostSellPrice", "New price", $"{Context.Data.NameOf(lot.Item)}: {lot.Price:N0} silver coins each now"), "(ask new price)");
                return "";
            }
            case "AskPostSellPrice":
            {
                AuctionLot? lot = Systems.Lot(_auctionModify);
                _auctionModify = 0;
                if (lot == null || !lot.Seller.Equals(Name, StringComparison.OrdinalIgnoreCase)) return Refuse("That lot is gone: it sold or expired.");
                long newPrice = ParsePrice(args, 0);
                if (newPrice <= 0) return Refuse("Enter the new price as a whole number of silver coins.");
                if (newPrice > AuctionMaxPrice) return Refuse($"The highest price the auction house takes is {AuctionMaxPrice:N0} silver coins.");
                return Reprice(lot, newPrice);
            }
            case "AskPostSellBuy":
            {
                if (!_auctionResults.TryGetValue(Number(0), out int id)) return Refuse("Choose a lot in the list first.");
                return BuyLot(id, Math.Max(1, Number(1)));
            }
            case "AskPostSellClose":
                CloseAuction();
                return "";
        }
        return "";
    }

    /// <summary>Buys from a lot. A total from AskSilverFrom on is asked about first; agreed: the price each he said yes to, and
    /// then the lot must still have that price and as many pieces as he was asked about.</summary>
    private string BuyLot(int id, int amount, long? agreed = null)
    {
        if (Systems.Lot(id) is not { } lot)
        {
            SendAuctionPage();
            return Refuse("That lot is gone: someone bought it or it expired.");
        }
        if (lot.Seller.Equals(Name, StringComparison.OrdinalIgnoreCase)) return Refuse("That is your own lot: take it back on the Sell page.");
        if (agreed is { } price && (lot.Price != price || lot.Amount < amount))
        {
            SendAuctionPage();
            return Refuse("That lot has changed: look at it again.");
        }
        amount = Math.Min(amount, lot.Amount);
        long cost = lot.Price * amount;
        if (Money < cost)
            return Refuse($"Not enough silver: {amount} x {Context.Data.NameOf(lot.Item)} cost {cost:N0} silver coins and you carry {Money:N0}.");
        if (!HasRoomFor(lot.Item, amount, lot.Copy(1))) return Refuse($"Your bag has no room for {amount} x {Context.Data.NameOf(lot.Item)}: make room first.");
        if (agreed == null && cost >= AskSilverFrom)
        {
            (long each, int scene, bool open) = (lot.Price, Scene, _auctionOpen);
            return AskToPay($"{amount} x {Context.Data.NameOf(lot.Item)} cost {cost:N0} silver coins in all. Do you pay?", () =>
            {
                if (Scene != scene || open && !_auctionOpen) return Refuse("You have left the auction house: open it again to buy.");
                Systems.ExpireLots();
                return BuyLot(id, amount, each);
            });
        }
        SetMoney(Money - cost);
        ItemStack bought = lot.Copy(amount);
        Systems.Sell(lot, amount, buyer: Name);
        ReceiveIntoBag(lot.Item, lot.Photo, amount, "(bought at auction)", bought);
        Systems.PaySeller(lot, cost);
        Save();
        Log.Info(Tag, $"{Name} buys {amount} of auction lot {lot.Id} ({lot.Item}) from {lot.Seller} for {cost}");
        SendAuctionPage();
        return $"You buy {amount} x {Context.Data.NameOf(lot.Item)} for {cost:N0} silver coins.";
    }

    private string Reprice(AuctionLot lot, long price)
    {
        lot.Price = price;
        Systems.Save();
        SendOwnLots();
        return $"Your {Context.Data.NameOf(lot.Item)} now costs {lot.Price:N0} silver coins each.";
    }

    /// <summary>Closing the window: the consigned article just leaves the slot (it never left the bag).</summary>
    public void CloseAuction()
    {
        if (!_auctionOpen) return;
        _auctionOpen = false;
        _consign = null;
        foreach (int view in new[] { AuctionResultsView, AuctionConsignView, AuctionOwnView }) Send(ViewPackets.Delete(view), "(auction closed)");
        _auctionViews.Clear();
        _auctionResults.Clear();
        _auctionOwn.Clear();
        if (PropertyTable.Has("PsSearchPage")) SetProperty("PsSearchPage", 0);
    }

    private string LotText(AuctionLot lot) => $"{lot.Amount} x {Context.Data.NameOf(lot.Item)} {lot.Price:N0} each ({lot.Seller}, {TimeLeft(lot)})";

    // ---------------------------------------------------------------- sailor bar quiz (0.70 dlgSailorBar, game type 1)

    private (int Id, int Answer)? _quiz;

    /// <summary>The open quiz question's right answer (tests, GM).</summary>
    public int? OpenQuizAnswer => _quiz?.Answer;

    /// <summary>Silver for a right answer [server]; the vocation experience is GameRules.Vocation.QuizExperience.</summary>
    public const int QuizSilver = 1000;
    /// <summary>Questions of one quiz run [RE: dlgSailorBar counts 20] and seconds per question [RE: scQuizText default 15].</summary>
    public const int QuizQuestions = 20;
    public const int QuizSeconds = 15;

    /// <summary>Questions of the daily quota answered today (the welcome scroll's "number of questions you can answer" is the rest).</summary>
    public int QuizAnsweredToday
    {
        get
        {
            if (Character.QuizDay != TodayKey)
            {
                Character.QuizDay = TodayKey;
                Character.QuizToday = 0;
            }
            return Character.QuizToday;
        }
    }

    public int QuizLeftToday => Math.Max(0, QuizQuestions - QuizAnsweredToday);

    private int _quizRunAsked;
    private int _quizRunGain;
    private bool _quizRun;

    /// <summary>A quiz question from the world's own data: which port's Trader sells a trade good [server].</summary>
    private (string Question, List<string> Choices, int Answer)? MakeQuizQuestion()
    {
        var traders = Context.Data.Npcs.Values.Where(n => n.Name == "Trader" && n.Shop != null && n.Shop.Values.Any(v => v.Count > 0))
            .Select(n => (Port: Context.Data.NameOf(Context.Data.CityKeyOf(n.Scene)), Goods: n.Shop!.Values.SelectMany(v => v).ToList()))
            .Where(t => t.Port.Length > 0 && !t.Port.StartsWith("IDName", StringComparison.Ordinal)).GroupBy(t => t.Port).Select(g => g.First()).ToList();
        if (traders.Count < 4) return null;
        var random = Random.Shared;
        var right = traders[random.Next(traders.Count)];
        string good = right.Goods[random.Next(right.Goods.Count)];
        var choices = traders.Where(t => t.Port != right.Port && !t.Goods.Contains(good)).OrderBy(_ => random.Next()).Take(3).Select(t => t.Port).ToList();
        if (choices.Count < 3) return null;
        int answer = random.Next(4);
        choices.Insert(answer, right.Port);
        return ($"Which port's trader sells {Context.Data.NameOf(good)}?", choices, answer + 1);
    }

    /// <summary>Text twin: one question as a system message (answer with csQuizAnswer &lt;id&gt; &lt;1-4&gt;).</summary>
    public string QuizQuestion()
    {
        _quizRun = false;
        if (QuizLevelRefusal() is { } young) return young;
        if (MakeQuizQuestion() is not { } q) return "The bartender has no questions today.";
        int id = Random.Shared.Next(1000, 9999);
        _quiz = (id, q.Answer);
        return $"Sailor bar quiz {id}: {q.Question} 1) {q.Choices[0]} 2) {q.Choices[1]} 3) {q.Choices[2]} 4) {q.Choices[3]} (answer: csQuizAnswer {id} <1-4>)";
    }

    /// <summary>"csShowSailorBarWnd &lt;new&gt; &lt;old&gt;" [RE]: type 1 opens the quiz's difficulty screen ("scOpenQuizMatch 0"); type 0, the boat race, is closed ("scShipMatchInfo 0 0").</summary>
    public string ShowSailorBar(int type)
    {
        if (type == 0)
        {
            BoatRaceDirectory race = BoatRaceDirectory.Of(Context);
            race.Open(this);
            return IsV070 ? "" : race.Status(this);
        }
        BoatRaceDirectory.Of(Context).Close(this);
        SendText("scOpenQuizMatch 0", "(quiz start screen)");
        // "scQuizExp" arms the welcome scroll [RE: riddle page, flag + question number 0]: it then shows 20 minus the last
        // question number as "the number of questions you can answer"; without it the scroll says 0 (audit 73.5). The
        // argument is the experience bonus step the 0.70 quiz windows read (0 = none). A spent quota sends nothing: 0 is right.
        if (QuizLeftToday > 0) SendText("scQuizExp 0", "(quiz quota open)");
        SendQuizRanking();
        return "";
    }

    /// <summary>"csQuizSubject" [RE]: starts a run of 20 questions ("scOpenQuizMatch 2" and the first "scQuizText").</summary>
    /// <summary>The quiz is for captains of profession level 20 and above (research secF #4, vc.woniu.com/jjzl/slz.html [high]).</summary>
    public string? QuizLevelRefusal()
        => ProfessionLevel < Context.Data.Research070.SailorBar.QuizMinLevel
            ? $"The sailor bar quiz is for captains of level {Context.Data.Research070.SailorBar.QuizMinLevel} and above." : null;

    public string StartQuiz()
    {
        if (QuizLevelRefusal() is { } young)
        {
            SendText("scQuizOver 0", "(quiz level)");
            return young;
        }
        if (QuizLeftToday <= 0)
        {
            SendText("scQuizOver 0", "(quiz quota spent)");
            return $"You have answered all {QuizQuestions} of today's questions. Come back tomorrow.";
        }
        _quizRun = true;
        _quizRunAsked = 0;
        _quizRunGain = 0;
        SendText("scOpenQuizMatch 2", "(quiz answer screen)");
        return NextQuizQuestion();
    }

    /// <summary>"scQuizText &lt;qno&gt; &lt;question&gt; &lt;A&gt; &lt;B&gt; &lt;C&gt; &lt;D&gt; &lt;seconds&gt;": tokens split on spaces, words joined by 0x03.</summary>
    private string NextQuizQuestion()
    {
        if (QuizLeftToday <= 0 || MakeQuizQuestion() is not { } q) return FinishQuiz();
        _quizRunAsked++;
        // Question numbers run through the day (1-20): the client shows 20 - qno as the questions left.
        int qno = QuizAnsweredToday + 1;
        _quiz = (qno, q.Answer);
        SendText($"scQuizText {qno} {SpaceFree(q.Question)} {string.Join(' ', q.Choices.Select(SpaceFree))} {QuizSeconds}", "(quiz question)");
        return IsV070 ? "" : $"Question {_quizRunAsked}: {q.Question} 1) {q.Choices[0]} 2) {q.Choices[1]} 3) {q.Choices[2]} 4) {q.Choices[3]}";
    }

    private string FinishQuiz()
    {
        _quizRun = false;
        _quiz = null;
        SendText($"scQuizOver {_quizRunGain}", "(quiz over)");
        SendQuizRanking();
        Save();
        return $"The quiz is over: you earned {_quizRunGain:N0} silver coins ({Character.QuizCorrect}/{Character.QuizAnswered} right in all).";
    }

    /// <summary>Quiz ranking, table 42: name, right answers [RE: 2 columns].</summary>
    private void SendQuizRanking()
    {
        SendText("ct 42", "(quiz ranking cleared)");
        foreach (CharacterRecord record in Context.Accounts.AllCharacters().Where(c => c.QuizCorrect > 0).OrderByDescending(c => c.QuizCorrect).Take(10))
            SendText(TextRow(42, record.Name, record.QuizCorrect), "(quiz ranking row)");
    }

    /// <summary>"csQuizAnswer &lt;qno&gt; &lt;1-4 | -1&gt; [seconds]" [RE]: "scQuizResult &lt;right&gt; &lt;yours&gt;", then the next question of a run.</summary>
    public string QuizAnswer(int id, int answer)
    {
        if (_quiz is not { } quiz || quiz.Id != id) return "There is no open question.";
        _quiz = null;
        Character.QuizAnswered++;
        if (_quizRun) Character.QuizToday = QuizAnsweredToday + 1;
        bool right = answer == quiz.Answer;
        SendText($"scQuizResult {quiz.Answer} {(answer is >= 1 and <= 4 ? answer : -1)}", "(quiz result)");
        string reply;
        if (right)
        {
            Character.QuizCorrect++;
            SetMoney(Money + QuizSilver);
            // "a certain Profession Exps" per right answer (numtostring.ini RiddleQuizHelp [client]); amount [server estimate]
            GainVocationExperience(VocationRule.QuizExperience);
            _quizRunGain += QuizSilver;
            reply = $"Right! The bartender pays {QuizSilver:N0} silver coins ({Character.QuizCorrect}/{Character.QuizAnswered} right).";
        }
        else reply = $"Wrong: the answer was {quiz.Answer}.";
        Save();
        if (!_quizRun) return reply;
        string next = NextQuizQuestion();
        return IsV070 ? "" : reply + " " + next;
    }

    /// <summary>"csHideSailorBarWnd &lt;type&gt; [qno choice]": leaving the quiz ends the run.</summary>
    public string HideSailorBar()
    {
        BoatRaceDirectory.Of(Context).Close(this);
        if (!_quizRun) return "";
        return FinishQuiz();
    }
}
