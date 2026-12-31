using OpenVCO.Bots.Knowledge;
using VoyageCentury.Core.Configuration;
using VoyageCentury.Core.Persistence;

namespace VoyageCentury.Core.Data;

/// <summary>Why a quest cannot be completed (one line per failed condition).</summary>
public sealed record QuestProblem(int Quest, string Name, string Category, string Reason);

/// <summary>
/// Completability of every quest against the loaded world (OpenVCO server check, docs/research/bbo-wiki-crossref-quests.md section 8): the giver and
/// the turn-in NPC exist in a scene the world reaches (scene links, sea), the requirements can be met (skill and level gates under
/// the caps, prerequisites that exist, are completable and form no cycle, the event exists), the targets exist (monsters or sea
/// NPCs of that name somewhere reachable, visit scenes that exist) and every article asked for can be had: sold, gathered,
/// looted, won at sea or in a dungeon (DropSources), crafted from obtainable materials, dropped by the quest itself or handed out by another completable quest (a fixpoint
/// over quests and articles). Reward articles must be known items. Quests that fail are not offered (QuestBook.Hidden).
/// </summary>
public sealed class QuestCompletability
{
    public List<QuestProblem> Problems { get; } = [];
    public HashSet<int> Completable { get; } = [];
    public HashSet<string> Obtainable { get; } = new(StringComparer.Ordinal);
    /// <summary>How each obtainable article is first had (shop, gather, loot, craft, quest N, start).</summary>
    public Dictionary<string, string> SourceOf { get; } = new(StringComparer.Ordinal);
    public HashSet<int> ReachableScenes { get; } = [];

    /// <summary>The prologue's first task, started by ClientSession.StartPrologue.</summary>
    private const int PrologueFirst = 24100;

    public IEnumerable<int> Failing => Problems.Select(p => p.Quest).Distinct();

    public static QuestCompletability Check(EmulatorSettings settings, GameData data, QuestBook book)
    {
        var check = new QuestCompletability();
        check.Run(settings, data, book);
        return check;
    }

    /// <summary>The hidden list, data/game/quest-hidden.csv (id,category,name,reason).</summary>
    public const string HiddenListFile = "quest-hidden.csv";

    /// <summary>
    /// Quests retired by an owner decision: the rows of quest-hidden.csv whose reason starts with "retired" (level, skill-total,
    /// voucher and chat giveaways with no objective of their own, docs/design/quest-gaps.md). They stay in the data and are
    /// never offered; the other rows of the file only record what this check finds by itself. A reason that starts with "held"
    /// keeps back a quest that could be done, until the owner has decided about it.
    /// </summary>
    public static Dictionary<int, string> Retired(EmulatorSettings settings)
    {
        var list = new Dictionary<int, string>();
        string path = settings.Resolve(Path.Combine("data", "game", HiddenListFile));
        if (!File.Exists(path)) return list;
        foreach (string line in File.ReadLines(path).Skip(1))
        {
            List<string> cells = CsvCells(line);
            if (cells.Count < 4 || !int.TryParse(cells[0], out int id)) continue;
            string reason = cells[^1].Trim();
            if (reason.StartsWith("retired", StringComparison.OrdinalIgnoreCase) || reason.StartsWith("held", StringComparison.OrdinalIgnoreCase)) list[id] = reason;
        }
        return list;
    }

    private static List<string> CsvCells(string line)
    {
        var cells = new List<string>();
        var cell = new System.Text.StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else cell.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { cells.Add(cell.ToString()); cell.Clear(); }
            else cell.Append(c);
        }
        cells.Add(cell.ToString());
        return cells;
    }

    private bool Reachable(GameData data, int scene) => scene > 0 && (ReachableScenes.Contains(scene) || data.Scenes.IsSea(scene));

    private void Have(string item, string how)
    {
        if (item.Length > 0 && Obtainable.Add(item)) SourceOf[item] = how;
    }

    private static bool KnownItem(GameData data, string item)
        => item.Length > 0 && (ItemCatalog.Find(item) != null || data.Items.Goods.ContainsKey(item));

    private void Run(EmulatorSettings settings, GameData data, QuestBook book)
    {
        foreach (SceneLink link in SceneLinks.Load(settings).Links)
        {
            if (data.Scenes.Exists(link.Scene)) ReachableScenes.Add(link.Scene);
            if (data.Scenes.Exists(link.TargetScene)) ReachableScenes.Add(link.TargetScene);
        }
        GameplayData gameplay = GameplayData.For(settings);
        RecipeBook recipes = RecipeBook.For(settings);
        SeaBattleBook battles = SeaBattleBook.For(settings);
        // the named ships of the quest battles (Halcyon, Good Intent, ...) sail to be boarded too
        List<string> sea = SeaNpcs.Load(settings).Ships.Select(s => s.Name).Concat(SeaShipNames(settings)).Concat(DeckCaptainNames(settings))
            .Concat(battles.ShipNames).Distinct().ToList();
        // instance and dungeon scenes are entered by passport or NPC, not by a link: a monster spawned in a scene file counts,
        // summoned ones too (the Mayan King rises after the 3F rescue)
        var landMonsters = data.Monsters.Values.Where(m => m.Hp > 0 && data.Scenes.Exists(m.Scene)).ToList();
        List<string> landNames = landMonsters.Select(m => m.Name).Distinct().ToList();

        foreach (ItemStack stack in data.Items.StarterItems.Concat(data.Items.StarterEquipment)) Have(stack.Name, "start");
        foreach (NpcDefinition npc in data.Npcs.Values.Where(n => n.Shop != null))
            foreach (List<string> page in npc.Shop!.Values)
                foreach (string item in page) Have(item, npc.Event.Length > 0 ? $"event shop ({npc.Event})" : "shop");
        // what a place gives, not its Yields: a field's list the client's 516 plants to discover, of which 31 kinds grow
        foreach (ResourceNode place in gameplay.GatherPlaces().Where(n => Reachable(data, n.Scene)))
            foreach (NodeYield y in place.Gives) Have(y.Item, $"gather {place.Skill} {place.Scene}");
        bool fields = gameplay.Nodes.Any(n => n.Skill == Crops070.Skill && Reachable(data, n.Scene));
        foreach (MonsterDefinition monster in landMonsters)
            foreach (LootDrop drop in gameplay.LootFor(monster).Where(d => d.ChancePercent > 0)) Have(drop.Item, $"loot {monster.Name}");
        // treasure hunting: a map's dig spot gives one of the treasures of its level (ClientSession treasure digging), and a
        // discovery gives its logbook (the 0.70 stories 401-415 ask for treasures and a discovery's logbook)
        TreasureBook treasures = TreasureBook.For(settings);
        if (treasures.Present)
            foreach (TreasureDefinition t in treasures.Treasures.Where(t => t.Spots.Any(treasures.Spots.ContainsKey))) Have(t.Key, "treasure dig");
        foreach (DiscoveryDefinition d in DiscoveryBook.For(settings).ById.Values.Where(d => d.Item.Length > 0)) Have(d.Item, $"discovery {d.Name}");
        // what is won: pirates and sea bosses, wrecks, dungeon bosses, chests, festivals
        foreach ((string item, string how) in DropSources.Of(settings, data)) Have(item, how);

        var quests = book.Quests.ToList();
        var byId = quests.ToDictionary(q => q.Id);
        var staticFail = new Dictionary<int, List<string>>();
        void Fail(QuestDefinition q, string why)
        {
            if (!staticFail.TryGetValue(q.Id, out List<string>? list)) staticFail[q.Id] = list = [];
            list.Add(why);
        }
        var chained = quests.Where(q => q.Next != 0).Select(q => q.Next).ToHashSet();
        ClientText text = ClientText.For(settings.ResourcePath);
        int skillCap = Math.Max(120, data.Research070.Patches.SkillCap);
        Dictionary<int, string> retired = Retired(settings);
        IReadOnlyDictionary<int, DiscoveryDefinition> finds = DiscoveryBook.For(settings).ById;
        foreach (QuestDefinition q in quests)
        {
            if (retired.TryGetValue(q.Id, out string? retiredWhy)) Fail(q, retiredWhy);
            if (q.WaitsFor.Length > 0) Fail(q, "waits for " + q.WaitsFor);
            // a quest battle at sea (SeaWorld.QuestBattles): its name must be a battle of data/game/sea-battles.json
            if (q.Kind == QuestKind.Battle && (q.TargetName.Length == 0 || battles.Find(q.TargetName) is not { Board: false }))
                Fail(q, $"no quest battle named '{q.TargetName}' in sea-battles.json");
            if (q.Giver != 0)
            {
                if (!data.Npcs.TryGetValue(q.Giver, out NpcDefinition? giver)) Fail(q, $"giver NPC {q.Giver} does not exist");
                else if (giver.Hidden.Length > 0) Fail(q, $"giver {giver.Name} is kept out of the world ({giver.Hidden})");
                else if (!Reachable(data, giver.Scene) && !data.Scenes.Exists(giver.Scene)) Fail(q, $"giver {giver.Name} stands in scene {giver.Scene}, which does not exist");
            }
            else if (!chained.Contains(q.Id) && !byId.ContainsKey(q.Follows) && q.Id != PrologueFirst && !(text.GuideGroup(q.Id) > 0 && (q.Source.Contains("NewTask", StringComparison.Ordinal) || q.Source.Contains("Tasks.ini", StringComparison.Ordinal))))
                Fail(q, "no giver, and neither a quest (Next), the prologue nor the 0.70 quest guide starts it");
            if (q.Kind is QuestKind.Talk or QuestKind.Deliver || q.Kind == QuestKind.Bring && q.Target != 0)
            {
                int target = q.Target != 0 ? q.Target : q.Giver;
                NpcDefinition? turnIn = null;
                if (target != 0 && !data.Npcs.TryGetValue(target, out turnIn)) Fail(q, $"turn-in NPC {target} does not exist");
                else if (turnIn is { Hidden.Length: > 0 }) Fail(q, $"turn-in NPC {turnIn.Name} is kept out of the world ({turnIn.Hidden})");
            }
            if (q.ReturnNpc != 0 && (!data.Npcs.TryGetValue(q.ReturnNpc, out NpcDefinition? reportTo) || reportTo.Hidden.Length > 0))
                Fail(q, $"turn-in NPC {q.ReturnNpc} does not exist or is kept out of the world");
            foreach (int person in q.Hear.Select(who => who.Npc).Append(q.Kind == QuestKind.Join ? q.Target : 0).Append(q.TalkAt).Where(id => id != 0))
                if (!data.Npcs.TryGetValue(person, out NpcDefinition? met) || met.Hidden.Length > 0) Fail(q, $"NPC {person} does not exist or is kept out of the world");
            if (q.After != 0 && !byId.ContainsKey(q.After)) Fail(q, $"it stands behind {q.After}, which does not exist");
            if (q.Kind == QuestKind.Hear && (q.Hear.Count == 0 || q.Count != q.Hear.Count)) Fail(q, "its count is not the number of people to be heard");
            if (q.Kind == QuestKind.Kill)
            {
                var wanted = q.Targets.Count > 0 ? q.Targets.Select(t => t.Name).ToList()
                    : [data.Monsters.TryGetValue(q.Target, out MonsterDefinition? byId2) ? byId2.Name : q.TargetName];
                foreach (string name in wanted)
                {
                    bool Meant(string creature) => q.Targets.Count > 0 ? QuestNames.CountsFor(q, name, creature) : QuestNames.Matches(name, creature);
                    bool eventMonster = q.Event.Length > 0 && data.Events.Find(q.Event)?.Monsters.Any(m => Meant(m.Name)) == true;
                    if (name.Length == 0) Fail(q, "kill target has no name");
                    else if (!eventMonster && !landNames.Any(Meant) && !sea.Any(Meant))
                        Fail(q, $"no monster or sea NPC named '{name}' is spawned");
                }
            }
            if (q.Kind == QuestKind.Sell)
            {
                if (!data.Npcs.TryGetValue(q.Target, out NpcDefinition? buyer) || buyer.Shop?.ContainsKey(ViewId.TradeGoods) != true) Fail(q, $"{q.Target} is no Trader");
                if (!KnownItem(data, q.Item)) Fail(q, $"article to sell {q.Item} is not an item");
            }
            if (q.Kind == QuestKind.Visit && !data.Scenes.Exists(q.Scene) && !data.Scenes.IsSea(q.Scene)) Fail(q, $"visit scene {q.Scene} does not exist");
            // a boarding is won against an NPC ship: one of that name must sail (a region's pirates, a world-map captain)
            if (q.Kind == QuestKind.Board && (q.TargetName.Length == 0 || !sea.Any(s => QuestNames.Matches(q.TargetName, s))))
                Fail(q, $"no sea NPC named '{q.TargetName}' sails to be boarded");
            // a company's story cannot go on without its find: it must be on the catalogue's map
            if (q.Kind == QuestKind.Discovery && q.Company.Length > 0 && (!finds.TryGetValue(q.DiscoveryId, out DiscoveryDefinition? find) || !QuestNames.Matches(q.TargetName, find.Name)))
                Fail(q, $"no discovery {q.DiscoveryId} '{q.TargetName}'");
            if (q.Kind == QuestKind.Dig)
            {
                if (!TreasureBook.For(settings).Spots.TryGetValue(q.Spot, out TreasureSpot? cross)) Fail(q, $"treasure spot {q.Spot} does not exist");
                else if (!Reachable(data, cross.Scene)) Fail(q, $"treasure spot {q.Spot} lies in scene {cross.Scene}, which no one reaches");
                if (q.Item.Length > 0 && !KnownItem(data, q.Item)) Fail(q, $"dug-up article {q.Item} is not an item");
            }
            if (q.Kind == QuestKind.Deliver)
                foreach (QuestItem item in q.GiveItems.Where(i => !KnownItem(data, i.Name))) Fail(q, $"delivered article {item.Name} is not an item");
            if (q.Kind == QuestKind.Skill && q.Count > skillCap) Fail(q, $"skill level {q.Count} is over the cap {skillCap}");
            if (q.Kind == QuestKind.Learn && !data.Npcs.Values.Any(n => n.Options.Any(o => o.Action == DialogueAction.SkillTutor) && Reachable(data, n.Scene)))
                Fail(q, "no Skill Tutor stands in a reachable scene");
            if (q.Kind == QuestKind.Deposit && !data.Npcs.Values.Any(n => n.Options.Any(o => o.Action == DialogueAction.Bank) && Reachable(data, n.Scene)))
                Fail(q, "no Bank Clerk stands in a reachable scene");
            foreach ((string skill, int level) in q.MinSkills.Where(s => s.Value > skillCap)) Fail(q, $"needs {skill} {level}, over the cap {skillCap}");
            if (q.MinAnySkill.Count > 0 && q.MinAnySkill.Values.Min() > skillCap) Fail(q, $"needs one of {string.Join(", ", q.MinAnySkill.Keys)} at {q.MinAnySkill.Values.Min()}, over the cap {skillCap}");
            if (q.MinWeapon > skillCap) Fail(q, $"needs a weapon skill {q.MinWeapon}, over the cap {skillCap}");
            if (q.MinLevel > 0 && q.MaxLevel > 0 && q.MinLevel > q.MaxLevel) Fail(q, $"level window {q.MinLevel}-{q.MaxLevel} is empty");
            if (q.Event.Length > 0 && data.Events.Find(q.Event) == null && !EventWindow(q.Event)) Fail(q, $"event window '{q.Event}' is neither an event nor MM-DD..MM-DD");
            foreach (int pre in q.Prerequisites.Where(p => !byId.ContainsKey(p) && !(p == 93208))) Fail(q, $"prerequisite {pre} does not exist");
            if (q.PrerequisiteAny.Count > 0 && !q.PrerequisiteAny.Any(byId.ContainsKey)) Fail(q, "none of its alternative prerequisites exists");
            foreach (QuestItem item in q.RewardItems.Concat(q.GiveItems).Where(i => !KnownItem(data, i.Name))) Fail(q, $"reward or handed article {item.Name} is not an item");
            // ClientSession counts a Bring quest with Requires one per article carried, a Kill quest with Targets one per kill
            if (q.Kind == QuestKind.Bring && q.Requires.Count > 0 && q.Count > q.Requires.Count) Fail(q, $"count {q.Count} exceeds its {q.Requires.Count} required articles");
            if (q.Kind == QuestKind.Kill && q.Targets.Count > 0 && q.Count > q.Targets.Sum(t => Math.Max(1, t.Amount))) Fail(q, $"count {q.Count} exceeds its targets' kills");
        }
        // a company's story is told as a whole: a step that cannot be done holds back the steps that lead to it
        for (bool more = true; more;)
        {
            more = false;
            foreach (QuestDefinition q in quests.Where(q => q.Company.Length > 0 && q.Next != 0 && !staticFail.ContainsKey(q.Id)))
            {
                if (byId.ContainsKey(q.Next) && !staticFail.ContainsKey(q.Next)) continue;
                Fail(q, $"its next step {q.Next} cannot be done");
                more = true;
            }
        }
        // prerequisite cycles
        var state = new Dictionary<int, int>();
        bool Cycle(int id)
        {
            if (state.TryGetValue(id, out int s)) return s == 1;
            state[id] = 1;
            bool found = byId.TryGetValue(id, out QuestDefinition? q) && q.Prerequisites.Any(Cycle);
            state[id] = 2;
            return found;
        }
        foreach (QuestDefinition q in quests) { state.Clear(); if (byId[q.Id].Prerequisites.Any(p => { state.Clear(); state[q.Id] = 1; return Cycle(p); })) Fail(q, "its prerequisites form a cycle"); }

        // fixpoint: crafted articles and quest hand-outs widen what can be had; completable quests widen the hand-outs
        // a Kill quest's articles to bring along (742 Crab Pincers) count like a Bring quest's
        IEnumerable<(string Item, int Amount)> Needs(QuestDefinition q) => q.Kind is not (QuestKind.Bring or QuestKind.Kill) ? []
            : q.Requires.Count > 0 ? q.Requires.Select(i => (i.Name, i.Amount)) : q.Kind == QuestKind.Kill ? [] : [(q.Item, q.Count)];
        bool changed = true;
        while (changed)
        {
            changed = false;
            // a seed one holds is sown in a district and harvested (ClientSession.Farming): the crop and more seeds
            foreach (CropKind kind in Crops070.All)
                if (fields && Obtainable.Contains(kind.Seed) && !Obtainable.Contains(kind.Crop)) { Have(kind.Crop, $"planting {kind.Seed}"); changed = true; }
            foreach (RecipeDefinition recipe in recipes.All)
            {
                if (Obtainable.Contains(recipe.Name) || recipe.Ingredients.Count == 0) continue;
                if (!recipe.Ingredients.All(i => Obtainable.Contains(i.Name))) continue;
                // A drawing still gating after RecipeBook.PlaceDrawings is sold or can be had elsewhere (quest, loot, pirate drop):
                // PlaceDrawings lifts the gate of a drawing that can be had nowhere.
                if (!string.IsNullOrEmpty(recipe.Drawing) && !Obtainable.Contains(recipe.Drawing) && !recipes.IsDrawing(recipe.Drawing)) continue;
                Have(recipe.Name, $"craft {recipe.Category} {recipe.SkillLevel}");
                changed = true;
            }
            foreach (QuestDefinition q in quests)
            {
                if (Completable.Contains(q.Id) || staticFail.ContainsKey(q.Id)) continue;
                if (!q.Prerequisites.All(p => Completable.Contains(p) || p == 93208)) continue;
                if (q.PrerequisiteAny.Count > 0 && !q.PrerequisiteAny.Any(Completable.Contains)) continue;
                // what the giver hands over with the task (61001's letter) need not be found
                bool items = Needs(q).All(n => Obtainable.Contains(n.Item) || q.GiveItems.Any(i => i.Name == n.Item && i.Amount >= n.Amount) || QuestDrops(q, n.Item, landMonsters));
                if (!items) continue;
                Completable.Add(q.Id);
                foreach (QuestItem item in q.RewardItems.Concat(q.GiveItems)) Have(item.Name, $"quest {q.Id}");
                changed = true;
            }
        }
        foreach (QuestDefinition q in quests)
        {
            if (staticFail.TryGetValue(q.Id, out List<string>? why))
            {
                foreach (string w in why) Problems.Add(new QuestProblem(q.Id, q.Name, q.Category, w));
                continue;
            }
            if (Completable.Contains(q.Id)) continue;
            var missingPre = q.Prerequisites.Where(p => !Completable.Contains(p) && p != 93208).ToList();
            var missingItems = Needs(q).Where(n => !Obtainable.Contains(n.Item) && !QuestDrops(q, n.Item, landMonsters)).Select(n => n.Item).ToList();
            if (missingItems.Count > 0) Problems.Add(new QuestProblem(q.Id, q.Name, q.Category, "cannot obtain " + string.Join(", ", missingItems.Select(data.NameOf))));
            if (missingPre.Count > 0) Problems.Add(new QuestProblem(q.Id, q.Name, q.Category, "prerequisite not completable: " + string.Join(", ", missingPre)));
            if (q.PrerequisiteAny.Count > 0 && !q.PrerequisiteAny.Any(Completable.Contains)) Problems.Add(new QuestProblem(q.Id, q.Name, q.Category, "no alternative prerequisite is completable"));
        }
    }

    /// <summary>
    /// Names the sea can field (seacombat.json): region pirates "{prefix} {rank} {kind} Ship" over each region's rank band
    /// (encounters, SeaContent.Pirate), world spawns and battlefield entrances (prefix x ranks x kind), and every named
    /// fleet, flagship and boss of the world spawns, battlefields and sea instances.
    /// </summary>
    /// <summary>
    /// The captains beaten on the boarding deck (BoardingDirectory.CaptainName): the region's ship prefix and the rank's
    /// captain ("Crete Peg Leg Ship Captain", 0.70 IDName00005019-5031). A captain task (quest 760) is done on the deck, not by
    /// sinking his ship; with the deck off, a crew beaten in the calculated rounds counts the same captain.
    /// </summary>
    public static IEnumerable<string> DeckCaptainNames(EmulatorSettings settings)
    {
        SeaCombatData data = SeaContent.Load(settings);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (SeaRegion region in data.Regions)
            for (int rank = region.MinRank; rank <= region.MaxRank; rank++)
                names.Add($"{(region.ShipPrefix.Length > 0 ? region.ShipPrefix + " " : "")}{data.RankOf(rank).Name} Ship Captain");
        return names;
    }

    public static IEnumerable<string> SeaShipNames(EmulatorSettings settings)
    {
        SeaCombatData data = SeaContent.Load(settings);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string Ship(string prefix, int rank, string kind) => $"{(prefix.Length > 0 ? prefix + " " : "")}{data.RankOf(rank).Name} {kind} Ship";
        // a region's ships at sea are the attackers (Raiding) and those sighted for an open task (Raiding, Smuggling:
        // SeaWorld.QuestShipFor): its Armed ships sail in the battlefields and world spawns, which the walk below counts
        var kinds = data.Kinds.Select(k => k.Name).Where(k => data.Encounters.EncounterKinds.Count == 0
            || data.Encounters.EncounterKinds.Concat(data.Encounters.QuestShipKinds).Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
        foreach (SeaRegion region in data.Regions)
            for (int rank = region.MinRank; rank <= region.MaxRank; rank++)
                foreach (string kind in kinds) names.Add(Ship(region.ShipPrefix, rank, kind));
        string path = settings.Resolve("data\\game\\seacombat.json");
        if (File.Exists(path))
        {
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
            void Walk(System.Text.Json.JsonElement e, string prefix)
            {
                if (e.ValueKind == System.Text.Json.JsonValueKind.Array) { foreach (var item in e.EnumerateArray()) Walk(item, prefix); return; }
                if (e.ValueKind != System.Text.Json.JsonValueKind.Object) return;
                string Str(string key) => e.TryGetProperty(key, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() ?? "" : "";
                string p = Str("ShipPrefix") is { Length: > 0 } sp ? sp : Str("Prefix") is { Length: > 0 } pp ? pp : prefix;
                if (Str("Region") is { Length: > 0 } reg && data.RegionOf(reg) is { } r && Str("ShipPrefix").Length == 0) p = r.ShipPrefix;
                string kind = Str("Kind");
                if (Str("Name") is { Length: > 0 } n && (kind.Length > 0 || e.TryGetProperty("Rank", out _))) names.Add(n);
                if (kind.Length > 0)
                {
                    if (e.TryGetProperty("Rank", out var rk) && rk.ValueKind == System.Text.Json.JsonValueKind.Number) names.Add(Ship(p, rk.GetInt32(), kind));
                    if (e.TryGetProperty("Ranks", out var rks) && rks.ValueKind == System.Text.Json.JsonValueKind.Array)
                        foreach (var x in rks.EnumerateArray()) if (x.ValueKind == System.Text.Json.JsonValueKind.Number) names.Add(Ship(p, x.GetInt32(), kind));
                }
                foreach (var prop in e.EnumerateObject())
                {
                    if (prop.Name == "Entrances" && kind.Length > 0)
                        foreach (var ent in prop.Value.EnumerateArray()) if (ent.TryGetProperty("Rank", out var er)) names.Add(Ship(p, er.GetInt32(), kind));
                    if (prop.Value.ValueKind is System.Text.Json.JsonValueKind.Object or System.Text.Json.JsonValueKind.Array) Walk(prop.Value, p);
                }
            }
            foreach (string section in new[] { "Instances", "WorldSpawns", "Battlefields" })
                if (doc.RootElement.TryGetProperty(section, out var list)) Walk(list, "");
        }
        return names;
    }

    /// <summary>A quest event window "MM-DD..MM-DD" (ClientSession.EventWindowOpen) with real days.</summary>
    private static bool EventWindow(string window)
    {
        string[] parts = window.Split("..");
        return parts.Length == 2 && parts.All(p => DateTime.TryParseExact("2000-" + p.Trim(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _));
    }

    private static bool QuestDrops(QuestDefinition q, string item, List<MonsterDefinition> monsters)
        => q.Drops.Any(d => d.Item == item && d.ChancePercent > 0 && monsters.Any(m => (d.Scenes.Count == 0 || d.Scenes.Contains(m.Scene)) && (d.Monster.Length == 0 || TargetNames.SameCreature(d.Monster, m.Name))));
}
