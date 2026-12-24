using System.Globalization;

namespace VoyageCentury.Core.Data.Codex;

public sealed partial class CodexBook
{
    private static string N(long value) => value.ToString("#,0", CultureInfo.InvariantCulture);

    private static void H(List<CodexBlock> b, string text) => b.Add(new CodexBlock { T = "h3", Text = text });
    private static void P(List<CodexBlock> b, string text) => b.Add(new CodexBlock { T = "p", Text = text });
    private static void Li(List<CodexBlock> b, string text) => b.Add(new CodexBlock { T = "li", Text = text });
    private static void Kv(List<CodexBlock> b, string label, string value) { if (value.Length > 0) b.Add(new CodexBlock { T = "kv", Text = label, Value = value }); }
    private static void Note(List<CodexBlock> b, string text) => b.Add(new CodexBlock { T = "quote", Text = text });

    private static void Table(List<CodexBlock> b, string[] header, IEnumerable<string[]> rows)
    {
        var list = rows.Select(r => new CodexRow { Cells = r }).ToList();
        if (list.Count == 0) return;
        list.Insert(0, new CodexRow { Cells = header });
        b.Add(new CodexBlock { T = "table", Rows = list.ToArray() });
    }

    private void Go(List<CodexBlock> b, CodexGo go, string caption = "Go there")
    {
        if (go.Scene == 0 && go.Spots.Length == 0) return;
        b.Add(new CodexBlock { T = "go", Text = caption, Go = go });
    }

    private string NpcLink(int id) => _data.Npcs.TryGetValue(id, out NpcDefinition? n) && NpcShown(n) ? LinkTo("npc", id.ToString(CultureInfo.InvariantCulture), NpcLabel(n)) : "";
    private string ItemLink(string key) => LinkTo("item", key, Name(key));
    private string SceneLink(int scene) => LinkTo("scene", scene.ToString(CultureInfo.InvariantCulture), SceneName(scene));
    private string QuestLink(int id) => _quests.Find(id) is { } q && QuestShown(q) ? LinkTo("quest", id.ToString(CultureInfo.InvariantCulture), QuestTitle(q)) : "";
    private string SkillName(string key) => _skills.TryGetValue(key, out SkillInfo? s) ? s.Name : key is "" or "PROFESSION" ? "Profession" : Name(key);
    private string SkillLink(string key) => LinkTo("skill", key, SkillName(key));

    private CodexGo NpcGo(NpcDefinition n) => new() { Name = NpcLabel(n), Id = n.Id, Scene = n.Scene, X = n.X, Z = n.Z };

    // ---- guides --------------------------------------------------------------------------------------------------

    private void GuidePage(string id, List<CodexBlock> b, Func<string, string>? markdown = null)
    {
        Guide g = Guides.ById[id];
        b.AddRange(CodexMarkdown.ToBlocks(markdown != null ? markdown(g.Body) : g.Body, ResolveLink));
        var related = g.Related.Select(r => r.Split(':', 2)).Where(r => r.Length == 2).Select(r => LinkTo(r[0], r[1])).Where(l => l.StartsWith("[[", StringComparison.Ordinal)).ToList();
        if (related.Count > 0)
        {
            b.Add(new CodexBlock { T = "rule" });
            H(b, "See also");
            foreach (string link in related) Li(b, link);
        }
    }

    // ---- items ---------------------------------------------------------------------------------------------------

    private static readonly (string Prop, string Label)[] ItemStats =
    [
        ("AddAT", "Attack"), ("AddDF", "Defence"), ("AddHitRatio", "Hit"), ("AddDodgeRatio", "Dodge"), ("AddMaxHP", "Max HP"), ("AddMaxSP", "Max SP"),
        ("AddMaxLoad", "Load"), ("ReduceSailorDamage", "Sailor protection"), ("GrappleRange", "Grapple range"),
        ("AddShipMaxHP", "Ship hull"), ("AddSailHP", "Sails"), ("AddMaxSailor", "Crew"), ("AddMaxCannon", "Cannons"), ("AddShipLoad", "Ship load"),
        ("AddHull", "Hull"), ("AddSail", "Sail"), ("AddSailors", "Sailors"), ("AddCannons", "Cannons"),
        ("BurntResist", "Fire resistance"), ("FogEffectResist", "Smoke resistance"), ("Stormproof", "Storm resistance"),
        ("ResistBurn", "Fire resistance"), ("ResistSmoke", "Smoke resistance"), ("ResistStorm", "Storm resistance"),
        ("DDShip", "Hull damage"), ("DDSail", "Sail damage"), ("DDBump", "Ramming damage"), ("ArmourHull", "Hull armour"), ("ArmourSail", "Sail armour"),
    ];

    private static readonly Dictionary<string, string> WornOn = new()
    {
        ["BodyType"] = "Body", ["Hat"] = "Head", ["RightHand"] = "Right hand", ["LeftHand"] = "Left hand",
        ["Badge"] = "Amulet", ["Necklace"] = "Neck", ["Ring"] = "Finger",
    };

    private void ItemPage(string key, List<CodexBlock> b)
    {
        string goods = ItemCatalog.Text(key, "GoodsType");
        int level = ItemCatalog.Number(key, "Level");
        Kv(b, "Type", ItemGroups.TryGetValue(goods, out var g) ? g.Group : goods);
        if (level > 0) Kv(b, "Level", level.ToString(CultureInfo.InvariantCulture));
        string need = ItemCatalog.Text(key, "NeedSkill");
        if (need.Length > 0) Kv(b, "Requires", SkillLink(need) + " " + ItemCatalog.Number(key, "NeedSkillLevel"));
        if (ItemCatalog.Number(key, "NeedShipLevel") is > 0 and var shipLevel) Kv(b, "Ship level", shipLevel.ToString(CultureInfo.InvariantCulture));
        if (WornOn.TryGetValue(ItemCatalog.Text(key, "WearProp"), out string? slot)) Kv(b, "Worn on", slot);
        int? sex = ItemCatalog.NeedSex(key);
        if (sex != null) Kv(b, "For", sex == ItemSex.Male ? "Men" : "Women");
        foreach ((string prop, string label) in ItemStats)
            if (ItemCatalog.Number(key, prop) is var v && v != 0) Kv(b, label, (v > 0 ? "+" : "") + N(v));
        if (_data.HealOf(key) is > 0 and var heal) Kv(b, "Restores HP", N(heal));
        if (_data.SpOf(key) is > 0 and var sp) Kv(b, "Restores SP", N(sp));
        if (ItemCatalog.Number(key, "DFGMax") is > 0 and var dur) Kv(b, "Durability", N(dur));
        float weight = ItemCatalog.Weight(key);
        if (weight > 0) Kv(b, "Weight", weight.ToString("0.##", CultureInfo.InvariantCulture));
        Kv(b, "Base price", N(_data.PriceOf(key)) + " silver");

        if (BagSpace.Find(key) is { } unlock)
        {
            H(b, "How to use it");
            P(b, unlock.Kind == SlotUnlockKind.Bag
                ? $"Right-click it in your bag: it is used up and opens {unlock.Slots} more slots in every bag tab, for good. Each size works once per character."
                : $"Right-click it in your bag or on the ship's Article page, in a port or at sea: it is used up and opens {unlock.Slots} more slots on that page, for good and on every ship you sail. Each size works once per character.");
            P(b, "Made by players and never sold in a shop. One you have already used can still be sold or traded.");
        }

        if (goods == "Trade Goods")
            Note(b, "Bought from a Trader, trade goods stay in the ship's cabin until you sell them: they can't be stored, mailed or auctioned, and you can't return home with them aboard. Gathered, looted or quest goods lie in your bag and can be stored.");

        int sources = 0;
        if (_soldBy.TryGetValue(key, out var sellers))
        {
            H(b, "Sold by");
            foreach (var group in sellers.GroupBy(s => PlaceOf(_data.Npcs[s.Npc].Scene)).OrderBy(x => x.Key, StringComparer.Ordinal).Take(40))
            {
                var first = group.First();
                Li(b, string.Join(", ", group.Select(s => NpcLink(s.Npc)).Distinct()) + " - " + group.Key + " (" + N(first.Price) + " silver)");
                sources++;
            }
        }
        var producers = _gameplay.ProducersOf(key);
        if (goods == "Trade Goods" && producers.Count > 0)
        {
            H(b, "Produced at (cheapest at these markets)");
            foreach (MarketPort port in producers.OrderBy(p => p.Place, StringComparer.Ordinal))
            {
                int group = port.Groups.FirstOrDefault();
                Li(b, (group > 0 ? LinkTo("scene", (group * 1000 + 2).ToString(CultureInfo.InvariantCulture), port.Place) : port.Place)
                      + (port.Produces.TryGetValue(key, out int price) && price > 0 ? " (" + N(price) + " silver)" : ""));
                sources++;
            }
        }
        if (_droppedBy.TryGetValue(key, out var drops))
        {
            H(b, "Dropped by");
            foreach (var d in drops.OrderByDescending(d => d.Chance).ThenBy(d => _monsterGroups[d.Group][0].Level).Take(40))
            {
                MonsterDefinition m = _monsterGroups[d.Group][0];
                Li(b, LinkTo("monster", d.Group) + " (Lv " + m.Level + ") - " + d.Chance + "%" + (d.AmountMax > d.Amount ? ", " + d.Amount + "-" + d.AmountMax : d.Amount > 1 ? ", x" + d.Amount : ""));
                sources++;
            }
        }
        if (_drawingDrops.TryGetValue(key, out var drawingDrops))
        {
            H(b, "Found on");
            foreach (var d in drawingDrops.Take(30)) { Li(b, LinkTo("monster", d.Group) + " - " + d.Chance + "%"); sources++; }
        }
        if (_gatheredAt.TryGetValue(key, out var nodes))
        {
            H(b, "Gathered");
            foreach (var group in nodes.GroupBy(n => (n.Skill, n.Scene)).Take(30))
            {
                ResourceNode node = group.First();
                int lv = node.Yields.Where(y => y.Item == key).Select(y => y.Level).DefaultIfEmpty(1).Min();
                Li(b, SkillLink(node.Skill) + " (material level " + lv + ") at " + SceneLink(node.Scene));
                sources++;
            }
            ResourceNode near = nodes[0];
            Go(b, new CodexGo { Name = Name(key), Spots = nodes.Take(60).Select(n => new CodexSpot { Scene = n.Scene, X = n.X, Z = n.Z, Name = Name(key) }).ToArray() }, "Go to the nearest spot");
        }
        if (_madeBy.TryGetValue(key, out var recipes))
        {
            H(b, "Crafted");
            foreach (RecipeDefinition r in recipes.Take(6))
            {
                Li(b, SkillLink(r.Category) + " " + r.SkillLevel + ": " + string.Join(", ", r.Ingredients.Select(i => i.Amount + " x " + ItemLink(i.Name)))
                      + (r.Drawing.Length > 0 && Shown(r.Drawing) ? " (recipe: " + ItemLink(r.Drawing) + ")" : ""));
                sources++;
            }
        }
        if (_rewardOf.TryGetValue(key, out var quests))
        {
            H(b, "Quest reward");
            foreach (int q in quests.Distinct().Take(20)) { Li(b, QuestLink(q)); sources++; }
        }
        if (_questDrops.TryGetValue(key, out var questDrops))
        {
            H(b, "Quest item");
            foreach (var (q, drop) in questDrops.Where(x => _quests.Find(x.Quest) is { } qd && QuestShown(qd)).Take(10))
                Li(b, "While on " + QuestLink(q) + ": " + drop.ChancePercent + "% from creatures in " + string.Join(", ", drop.Scenes.Distinct().Take(4).Select(SceneLink)));
        }
        if (_pets.Item(key) is { } petItem && petItem.Sold && _pets.Merchants.Count > 0)
        {
            H(b, "Pet merchants");
            foreach (PetMerchant m in _pets.Merchants) { string link = NpcLink(m.Id); Li(b, (link.Length > 0 ? link : m.Name) + " - " + m.City); }
            sources++;
        }
        if (_recipes.IsDrawing(key))
        {
            H(b, "Teaches");
            foreach (RecipeDefinition r in _recipes.TaughtBy(key).Take(20)) Li(b, ItemLink(r.Name) + " (" + SkillName(r.Category) + " " + r.SkillLevel + ")");
        }
        if (_usedIn.TryGetValue(key, out var uses))
        {
            H(b, "Used to make");
            foreach (RecipeDefinition r in uses.DistinctBy(r => r.Name).OrderBy(r => r.SkillLevel).Take(25))
                Li(b, ItemLink(r.Name) + " (" + SkillName(r.Category) + " " + r.SkillLevel + ")");
        }
        // the Rare Gold jewel exchange (JewelExchangeCatalog, docs/research/rare-gold.md)
        JewelExchangeCatalog exchange = _data.JewelExchange;
        var exchangedAt = exchange.OffersFor(key).ToList();
        if (exchangedAt.Count > 0)
        {
            H(b, "Exchanged at");
            foreach (JewelExchangeOffer o in exchangedAt) { Li(b, JewelNpcLink(o.Npc) + " - " + JewelCostText(o)); sources++; }
        }
        var exchangedFor = exchange.OffersTaking(key).GroupBy(o => (o.Npc, o.Group)).ToList();
        if (exchangedFor.Count > 0)
        {
            H(b, "Exchanged for jewels");
            foreach (var group in exchangedFor)
                Li(b, group.Key.Group + ": " + string.Join(", ", group.Select(o => ItemLink(o.Item))) + " - " + JewelCostText(group.First()) + ", at " + JewelNpcLink(group.Key.Npc));
        }
        if (exchange.Fishing.FirstOrDefault(f => f.Item == key) is { Permille: > 0 } fished)
        {
            H(b, "Fished");
            Li(b, SkillLink("SKILL_HALIEUTICS") + " at sea: comes up with about " + (fished.Permille / 10.0).ToString("0.#", CultureInfo.InvariantCulture) + "% of the catches");
            sources++;
        }
        if (sources == 0 && !_questDrops.ContainsKey(key))
            Note(b, "No shop, creature, recipe or quest in this world gives this article.");
    }

    private string JewelNpcLink(string npcKey)
        => _data.JewelExchange.NpcByKey(npcKey) is { } npc ? (NpcLink(npc.Id) is { Length: > 0 } link ? link : _data.Npcs.TryGetValue(npc.Id, out NpcDefinition? made) ? NpcLabel(made) : npc.Name) + " (" + SceneLink(npc.Scene) + ")" : npcKey;

    private string JewelCostText(JewelExchangeOffer offer)
        => string.Join(", ", offer.Needs.Select(n => N(n.Value) + " x " + ItemLink(n.Key))) + (offer.Silver > 0 ? " and " + N(offer.Silver) + " silver" : "");

    // ---- monsters ------------------------------------------------------------------------------------------------

    private void MonsterPage(string id, List<CodexBlock> b)
    {
        List<MonsterDefinition> spawns = _monsterGroups[id];
        MonsterDefinition m = spawns[0];
        Kv(b, "Level", m.Level.ToString(CultureInfo.InvariantCulture));
        Kv(b, "HP", N(m.Hp));
        Kv(b, "Attack", N(m.Attack));
        Kv(b, "Defence", N(m.Defence));
        if (m.Hit > 0) Kv(b, "Hit", N(m.Hit));
        if (m.Dodge > 0) Kv(b, "Dodge", N(m.Dodge));
        Kv(b, "Behaviour", m.Guard ? "City guard: arrests notorious captains and enemies of its nation" : m.Aggressive ? "Aggressive: attacks on sight" : m.Flees ? "Shy: runs away" : "Passive: fights back when attacked");
        if (m.Reach > 0) Kv(b, "Reach", m.Reach.ToString("0.#", CultureInfo.InvariantCulture) + " m");
        if (m.PoisonLevel > 0) Kv(b, "Poison", "level " + m.PoisonLevel);
        if (!m.Guard)
        {
            Kv(b, "Kill EXP", m.KillExp > 0 ? N(m.KillExp) : "by damage dealt");
            if (m.Gold > 0) Kv(b, "Silver", m.GoldMax > m.Gold ? N(m.Gold) + "-" + N(m.GoldMax) : N(m.Gold));
        }
        int respawn = m.RespawnSeconds, most = Math.Max(m.RespawnSeconds, m.RespawnMaxSeconds);
        static string Span(int s) => s < 120 ? s + " s" : s / 60 + " min";
        if (respawn > 0) Kv(b, "Returns after", most > respawn ? Span(respawn) + " to " + Span(most) : Span(respawn));
        if (m.Boss.Length > 0) Kv(b, "Boss", m.SummonedBy.Length > 0 ? "summoned in a boss fight" : "yes");

        var loot = m.Guard ? [] : _gameplay.LootFor(m).Where(d => d.Item.Length > 0 && Shown(d.Item)).ToList();
        H(b, "Drops");
        if (loot.Count == 0) P(b, "Nothing but silver.");
        else Table(b, ["Item", "Chance", "Amount"], loot.OrderByDescending(d => d.ChancePercent)
            .Select(d => new[] { ItemLink(d.Item), d.ChancePercent + "%", d.AmountMax > d.Amount ? d.Amount + "-" + d.AmountMax : d.Amount.ToString(CultureInfo.InvariantCulture) }));
        var drawings = _recipes.DrawingDrops.Where(d => d.Target.Equals(Name(m.Name), StringComparison.OrdinalIgnoreCase) || d.Target.Equals(m.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (DrawingDrop d in drawings)
            Li(b, "Recipe: " + string.Join(", ", d.Drawings.Where(Shown).Take(6).Select(ItemLink)) + " - " + d.ChancePercent + "%");

        H(b, "Where");
        foreach (var scene in spawns.GroupBy(s => s.Scene).OrderBy(s => s.Key))
        {
            Li(b, SceneLink(scene.Key) + " - " + scene.Count() + (scene.Count() == 1 ? " spawn" : " spawns"));
            Go(b, new CodexGo { Name = Name(m.Name), Spots = scene.Select(s => new CodexSpot { Scene = s.Scene, X = s.X, Z = s.Z, Name = Name(m.Name) }).ToArray() });
        }
        string name = Name(m.Name);
        var hunts = _quests.Quests.Where(q => QuestShown(q) && q.Kind == QuestKind.Kill
            && (q.Target == m.Id || QuestNames.Matches(q.TargetName, name) || q.Targets.Any(t => QuestNames.Matches(t.Name, name)))).Take(15).ToList();
        if (hunts.Count > 0)
        {
            H(b, "Quests");
            foreach (QuestDefinition q in hunts) Li(b, QuestLink(q.Id));
        }
    }

    // ---- NPCs ----------------------------------------------------------------------------------------------------

    private IEnumerable<string> Services(NpcDefinition npc)
    {
        var list = new List<string>();
        foreach (DialogueOption o in npc.Options)
        {
            string? s = o.Action switch
            {
                DialogueAction.Trade => "Shop",
                DialogueAction.Bank or DialogueAction.Deposit or DialogueAction.Withdraw => "Bank",
                DialogueAction.Sail or DialogueAction.SailHighSea or DialogueAction.SailOffshore => "Sets sail (provisions, sailors)",
                DialogueAction.SkillTutor => "Skill tutor (special skills up to level " + npc.StuntCap + "; resets for free)",
                DialogueAction.Quests => "Quests",
                DialogueAction.Pet => "Pets",
                DialogueAction.Mail or DialogueAction.Collect => "Mail",
                DialogueAction.Warehouse or DialogueAction.WarehouseExpand => "Warehouse",
                DialogueAction.Nobility or DialogueAction.NobilityApply => "Titles",
                DialogueAction.SharedStorage => "Shared storage",
                DialogueAction.Guild => "Guilds",
                _ => null,
            };
            if (s != null && !list.Contains(s)) list.Add(s);
        }
        foreach (NpcOption o in npc.Extra)
        {
            string text = Name(o.Text).Trim();
            if (text.Length > 0 && !list.Contains(text)) list.Add(text);
        }
        return list;
    }

    private void NpcPage(int id, List<CodexBlock> b)
    {
        NpcDefinition n = _data.Npcs[id];
        if (n.Title.Length > 0) Kv(b, "Title", n.Title);
        // the 0.70 name the guides of the time used (docs/npc-names.md)
        if (n.PersonalName.Length > 0 && !string.Equals(Name(n.Name), n.PersonalName, StringComparison.OrdinalIgnoreCase)) Kv(b, "Known as", Name(n.Name));
        Kv(b, "Where", SceneLink(n.Scene) + (PlaceOf(n.Scene) != SceneName(n.Scene) ? " (" + PlaceOf(n.Scene) + ")" : ""));
        Kv(b, "Position", n.X.ToString("0", CultureInfo.InvariantCulture) + ", " + n.Z.ToString("0", CultureInfo.InvariantCulture));
        Go(b, NpcGo(n));
        if (n.Event.Length > 0)
            Note(b, "Stands here only while the " + (_data.Events.Find(n.Event)?.Title is { Length: > 0 } title ? title : n.Event) + " event is on.");
        else if (n.QuestWindows.Count > 0)
            Note(b, "Stands here only during " + string.Join(", ", n.QuestWindows.Select(w => w.Replace("..", " to "))) + " (month-day).");
        var services = Services(n).ToList();
        if (services.Count > 0) { H(b, "Services"); foreach (string s in services) Li(b, s); }
        if (n.Shop != null && n.Shop.Count > 0)
        {
            var stock = n.Shop.Values.SelectMany(s => s).Distinct().Where(ItemShown).ToList();
            if (stock.Count > 0)
            {
                H(b, "Sells");
                Table(b, ["Item", "Price"], stock.Take(120).Select(k => new[] { ItemLink(k), N(_data.ShopPriceOf(k)) }));
            }
        }
        var gives = _quests.ByGiver[id].Where(QuestShown).ToList();
        if (gives.Count > 0) { H(b, "Gives quests"); foreach (QuestDefinition q in gives.Take(40)) Li(b, QuestLink(q.Id) + (q.MinLevel > 0 ? " (Lv " + q.MinLevel + ")" : "")); }
        var takes = _quests.Quests.Where(q => QuestShown(q) && q.ReturnTo == id && q.Giver != id).Take(30).ToList();
        if (takes.Count > 0) { H(b, "Takes back quests"); foreach (QuestDefinition q in takes) Li(b, QuestLink(q.Id)); }
        if (_pets.Merchants.Any(m => m.Id == id))
        {
            H(b, "Pet merchant");
            P(b, "Sells pet food, pet equipment and skill books, and looks after your pets. See " + LinkTo("guide", "pets", "Pets") + ".");
        }
    }

    // ---- places --------------------------------------------------------------------------------------------------

    private void ScenePage(string id, List<CodexBlock> b)
    {
        if (id.StartsWith("bf-", StringComparison.Ordinal))
        {
            SeaBattlefield field = _battlefields.First(f => "bf-" + f.Key == id);
            Kv(b, "Pirates", field.Pirates);
            Kv(b, "Sea", SceneLink(field.Map));
            if (field.MinSeaBattleLevel > 0) Kv(b, "Needs", SkillLink("SKILL_SEABATTLE") + " " + field.MinSeaBattleLevel);
            P(b, "A sea battlefield: sail into one of its blue anchor marks on the world map. Each entrance leads to its own copy with pirates of its rank; the hardest one also holds the flagship.");
            if (field.Entrances.Count > 0)
            {
                Table(b, ["Entrance", "Pirate rank"], field.Entrances.Select((e, i) => new[] { (i + 1).ToString(CultureInfo.InvariantCulture), e.Rank.ToString(CultureInfo.InvariantCulture) }));
                BattlefieldEntrance easiest = field.Entrances.OrderBy(e => e.Rank).First();
                Go(b, new CodexGo { Name = Name(field.NameKey) is { Length: > 0 } nm && nm != field.NameKey ? nm : field.MarkName, Scene = field.Map, X = easiest.X, Z = easiest.Z }, "Sail to the easiest entrance");
            }
            if (field.Flagship != null) Kv(b, "Flagship", Name(field.Flagship.Name));
            return;
        }
        int scene = int.Parse(id, CultureInfo.InvariantCulture);
        SceneInfo s = _scenes[scene];
        Kv(b, "Kind", SceneKindNames.GetValueOrDefault(s.Kind, s.Kind));
        if (s.Place.Length > 0 && s.Place != s.Name) Kv(b, "City", s.Place);
        if (s.Kind is not ("ocean" or "instance")) Go(b, new CodexGo { Name = s.Name, Scene = scene, X = s.SpawnX, Z = s.SpawnZ });
        if (_instances?.Of(scene) is { } inst)
        {
            H(b, "Instance");
            Kv(b, "Name", Name(inst.Name));
            if (inst.MinLevel > 0) Kv(b, "Level", inst.MinLevel + (inst.MaxLevel > inst.MinLevel ? "-" + inst.MaxLevel : "+") + (inst.Skill.Length > 0 ? " " + SkillName(inst.Skill) : ""));
            if (inst.TeamMax > 0) Kv(b, "Team", (inst.TeamRequired ? "required, " : "alone or a team, ") + "up to " + inst.TeamMax);
            if (inst.EntryItem.Length > 0) Kv(b, "Entry", ItemLink(inst.EntryItem) + (inst.ConsumeEntryItem ? " (used up)" : ""));
            if (inst.DailyEntries > 0) Kv(b, "Entries per day", inst.DailyEntries.ToString(CultureInfo.InvariantCulture));
            if (inst.FloorBossLoot.Count > 0)
                Kv(b, "Floor bosses also drop", string.Join(", ", inst.FloorBossLoot.Select(d => ItemLink(d.Item) + " (" + d.ChancePercent.ToString(CultureInfo.InvariantCulture) + "%)")) + ", in a team copy");
            if (inst.Entry > 0) { Kv(b, "Entrance", SceneLink(inst.Entry)); if (_scenes.TryGetValue(inst.Entry, out SceneInfo? e)) Go(b, new CodexGo { Name = e.Name, Scene = e.Id, X = e.SpawnX, Z = e.SpawnZ }, "Go to the entrance"); }
        }
        if (_gameplay.ShipyardOf(scene) is { } yard && scene % 1000 == 2)
        {
            H(b, "Shipyard");
            Kv(b, "Ships up to tier", yard.MaxTier.ToString(CultureInfo.InvariantCulture));
        }
        if (_gameplay.PortOf(scene) is { } port && port.Produces.Count > 0 && scene % 1000 == 2)
        {
            H(b, "Market: local goods");
            foreach ((string item, int price) in port.Produces.Where(p => ItemShown(p.Key)).OrderBy(p => Name(p.Key), StringComparer.Ordinal).Take(30))
                Li(b, ItemLink(item) + (price > 0 ? " (" + N(price) + ")" : ""));
        }
        var npcs = _data.Npcs.Values.Where(n => n.Scene == scene && NpcShown(n)).OrderBy(n => NpcLabel(n), StringComparer.Ordinal).ToList();
        if (npcs.Count > 0) { H(b, "Characters"); foreach (NpcDefinition n in npcs.Take(80)) Li(b, NpcLink(n.Id) + (Services(n).FirstOrDefault() is { } sv && sv != "Quests" ? " - " + sv : "")); }
        var creatures = _monsterGroups.Where(g => g.Value.Any(m => m.Scene == scene)).OrderBy(g => g.Value[0].Level).ToList();
        if (creatures.Count > 0)
        {
            H(b, "Creatures");
            foreach (var (gid, list) in creatures.Take(60)) Li(b, LinkTo("monster", gid) + " (Lv " + list[0].Level + ") x" + list.Count(m => m.Scene == scene));
        }
        var gathering = _gameplay.Nodes.Where(n => n.Scene == scene).GroupBy(n => n.Skill).ToList();
        if (gathering.Count > 0)
        {
            H(b, "Gathering");
            foreach (var g in gathering) Li(b, SkillLink(g.Key) + ": " + string.Join(", ", g.SelectMany(n => n.Yields).Select(y => y.Item).Distinct().Where(ItemShown).Take(8).Select(ItemLink)));
        }
        var pets = _pets.Species.Where(p => p.Scene == scene).ToList();
        if (pets.Count > 0) { H(b, "Tamable pets"); foreach (PetSpecies p in pets) Li(b, LinkTo("pet", p.Key)); }
    }

    // ---- quests --------------------------------------------------------------------------------------------------

    private string Objective(QuestDefinition q)
    {
        string Join(IEnumerable<string> parts) => string.Join(", ", parts);
        return q.Kind switch
        {
            QuestKind.Kill when q.Targets.Count > 0 => "Defeat " + Join(q.Targets.Select(t => Math.Max(1, t.Amount) + " " + t.Name)),
            QuestKind.Kill => "Defeat " + q.Count + " " + q.TargetName,
            QuestKind.Bring when q.Requires.Count > 0 => "Bring " + Join(q.Requires.Select(i => Math.Max(1, i.Amount) + " x " + ItemLink(i.Name))),
            QuestKind.Bring => "Bring " + q.Count + " x " + ItemLink(q.Item),
            QuestKind.Talk => "Talk to " + (NpcLink(q.Target != 0 ? q.Target : q.ReturnTo) is { Length: > 0 } t ? t : "the contact"),
            QuestKind.Deliver => "Deliver " + Join(q.GiveItems.Select(i => ItemLink(i.Name))) + " to " + NpcLink(q.Target),
            QuestKind.Visit => "Travel to " + (q.Scene > 0 ? SceneLink(q.Scene) : q.TargetName),
            QuestKind.Earn => "Carry " + N(q.Count) + " silver coins",
            QuestKind.Deposit => "Keep " + N(q.Count) + " silver coins in the bank",
            QuestKind.Skill => "Reach " + SkillLink(q.Skill) + (q.Count > 1 ? " " + q.Count : ""),
            QuestKind.Learn => "Learn " + SkillLink(q.Skill),
            QuestKind.Discovery => "Discover and authenticate " + q.TargetName,
            QuestKind.Board => "Board and take " + q.Count + " " + q.TargetName,
            QuestKind.Dig => "Dig " + (q.Item.Length > 0 ? "up " + ItemLink(q.Item) + " " : "") + "at a marked spot" + (TreasureBook.For(_settings).Spots.TryGetValue(q.Spot, out TreasureSpot? spot) ? " in " + SceneLink(spot.Scene) : ""),
            _ => q.Kind.ToString(),
        };
    }

    private void QuestPage(int id, List<CodexBlock> b)
    {
        QuestDefinition q = _quests.Find(id)!;
        if (q.MinLevel > 0) Kv(b, "Level", q.MinLevel + (q.MaxLevel > q.MinLevel ? "-" + q.MaxLevel : "+"));
        if (_data.Npcs.TryGetValue(q.Giver, out NpcDefinition? giver) && NpcShown(giver))
        {
            Kv(b, "Given by", NpcLink(giver.Id) + " in " + SceneLink(giver.Scene));
            Go(b, NpcGo(giver), "Go to " + NpcCalled(giver));
        }
        if (q.ReturnTo != 0 && q.ReturnTo != q.Giver && NpcLink(q.ReturnTo) is { Length: > 0 } back) Kv(b, "Turn in to", back);
        H(b, "Objective");
        P(b, Objective(q));
        string offer = q.Offer is { Length: > 0 } o && o != "Will you help me?" ? Name(o) : "";
        if (offer.Length > 0 && !offer.StartsWith("IDName", StringComparison.Ordinal)) Note(b, offer);
        var rewards = new List<string>();
        if (q.Gold > 0) rewards.Add(N(q.Gold) + " silver");
        if (q.Experience > 0) rewards.Add(N(q.Experience) + " " + SkillName(q.Skill) + " EXP");
        foreach ((string skill, int amount) in q.SkillRewards) if (amount > 0) rewards.Add(N(amount) + " " + SkillName(skill) + " EXP");
        var items = q.RewardItems.Where(i => Shown(i.Name)).ToList();
        var choice = items.Where(i => i.Choice || q.RewardChoice).ToList();
        foreach (QuestItem item in items.Except(choice)) rewards.Add(Math.Max(1, item.Amount) + " x " + ItemLink(item.Name));
        if (choice.Count == 1) rewards.Add(Math.Max(1, choice[0].Amount) + " x " + ItemLink(choice[0].Name));
        else if (choice.Count > 1) rewards.Add("one of: " + string.Join(", ", choice.Select(i => Math.Max(1, i.Amount) + " x " + ItemLink(i.Name))));
        if (q.Reputation > 0) rewards.Add(N(q.Reputation) + " reputation");
        if (q.RewardTitle.Length > 0) rewards.Add("title: " + Name(q.RewardTitle));
        if (rewards.Count > 0) { H(b, "Rewards"); foreach (string r in rewards) Li(b, r); }
        var needs = new List<string>();
        foreach (int pre in q.Prerequisites) if (QuestLink(pre) is { Length: > 0 } l) needs.Add("finish " + l);
        if (q.PrerequisiteAny.Count > 0) needs.Add("finish one of " + string.Join(", ", q.PrerequisiteAny.Select(QuestLink).Where(l => l.Length > 0)));
        foreach ((string skill, int level) in q.MinSkills) needs.Add(SkillLink(skill) + " " + level);
        if (q.Fee > 0) needs.Add("a fee of " + N(q.Fee) + " silver");
        if (needs.Count > 0) { H(b, "Requires"); foreach (string n in needs) Li(b, n); }
        var chain = new List<string>();
        foreach (int prev in _quests.Predecessors[id]) if (QuestLink(prev) is { Length: > 0 } l) chain.Add("Before: " + l);
        if (q.Next != 0 && QuestLink(q.Next) is { Length: > 0 } next) chain.Add("Next: " + next);
        if (chain.Count > 0) { H(b, "Chain"); foreach (string c in chain) Li(b, c); }
        if (q.Repeatable || q.CooldownHours > 0) Kv(b, "Repeat", q.CooldownHours > 0 ? "every " + q.CooldownHours + " h" : "repeatable");
        if (q.Event.Length > 0) Kv(b, "Season", q.Event.Replace("..", " to "));
        if (CodexQuestLinks.GuideOf(id) is { } guide && Guides.ById.ContainsKey(guide)) Kv(b, "Guide", LinkTo("guide", guide));
    }

    // ---- ships ---------------------------------------------------------------------------------------------------

    private void ShipPage(int model, List<CodexBlock> b)
    {
        ShipDefinition s = _ships.Find(model)!;
        Kv(b, "Class", ShipClass(s.Kind));
        Kv(b, "Tier", s.Tier.ToString(CultureInfo.InvariantCulture));
        if (s.Price > 0) Kv(b, "Price", N(s.Price) + " silver");
        Kv(b, "Hull", N(s.Hull));
        Kv(b, "Sails", N(s.Sail));
        Kv(b, "Crew", N(s.Sailors));
        Kv(b, "Load", N(s.Load));
        Kv(b, "Cannons", s.Cannons + " (" + s.CannonsPerSide + " a side)");
        Kv(b, "Square sails", s.Square.ToString(CultureInfo.InvariantCulture));
        Kv(b, "Lateen sails", s.Triangular.ToString(CultureInfo.InvariantCulture));
        if (s.Oar > 0) Kv(b, "Oars", s.Oar.ToString(CultureInfo.InvariantCulture));
        Kv(b, "Turning", s.Turning.ToString(CultureInfo.InvariantCulture));
        if (s.Voyage > 0) Kv(b, "Needs", SkillLink("SKILL_NAVIGATE") + " " + s.Voyage + (s.SecondSkill > 0 ? ", " + SkillLink(s.SecondSkillKey) + " " + s.SecondSkill : ""));
        var yards = _gameplay.Shipyards.Where(y => s.Sold && (y.Ships.Count > 0 ? y.Ships.Contains(s.Model) : s.Tier <= y.MaxTier && _ships.Rules.SoldTiers.Contains(s.Tier))).ToList();
        H(b, "Where to buy");
        if (yards.Count == 0) P(b, s.Sold ? "Not sold at any shipyard: rebuild a smaller ship of its line." : "Not sold: rebuild a smaller ship of its line at a shipyard.");
        foreach (ShipyardPort yard in yards.OrderBy(y => y.Place, StringComparer.Ordinal))
        {
            int group = yard.Groups.FirstOrDefault();
            Li(b, group > 0 ? LinkTo("scene", (group * 1000 + 2).ToString(CultureInfo.InvariantCulture), yard.Place) : yard.Place);
        }
        var steps = _ships.Rebuilds.Where(r => r.Tier > s.Tier).OrderBy(r => r.Tier).Take(4).ToList();
        if (steps.Count > 0)
        {
            H(b, "Rebuilding");
            P(b, "A shipyard rebuilds a ship into the next tier of its line; each step costs silver and materials.");
            Table(b, ["Tier", "Silver", "Materials", "Where"], steps.Select(r => new[]
            {
                r.Tier.ToString(CultureInfo.InvariantCulture), N(r.Silver),
                string.Join(", ", new[] { r.Timber.Count > 0 ? r.Count + " x timber (level " + string.Join("/", r.Timber) + ")" : "", r.Metal.Count > 0 ? r.Count + " x metal (level " + string.Join("/", r.Metal) + ")" : "" }
                    .Concat(r.Items.Select(i => i.Value + " x " + ItemLink(i.Key))).Where(x => x.Length > 0)),
                string.Join(", ", r.Cities.Take(6)),
            }));
        }
    }

    // ---- skills --------------------------------------------------------------------------------------------------

    private void SkillPage(string key, List<CodexBlock> b)
    {
        SkillInfo s = _skills[key];
        Kv(b, "Kind", SkillGroup(s.Category).TrimEnd('s'));
        foreach (string line in s.Lines) P(b, line);
        var tutors = _data.Npcs.Values.Where(n => NpcShown(n) && n.Options.Any(o => o.Action == DialogueAction.SkillTutor)).ToList();
        if (tutors.Count > 0 && s.Category == "special")
        {
            H(b, "Learn it at a Skill Tutor");
            foreach (var city in tutors.GroupBy(n => PlaceOf(n.Scene)).OrderBy(g => g.Key, StringComparer.Ordinal).Take(20))
            {
                NpcDefinition n = city.OrderByDescending(t => t.StuntCap).First();
                Li(b, NpcLink(n.Id) + " - " + city.Key + " (up to level " + n.StuntCap + ")");
            }
            P(b, "Every Skill Tutor also erases it again, for free: the points and the price of the lessons come back.");
        }
        var recipes = _recipes.All.Where(r => r.Category == key).ToList();
        if (recipes.Count > 0)
        {
            H(b, "Crafting");
            P(b, recipes.Count + " recipes, skill level " + recipes.Min(r => r.SkillLevel) + " to " + recipes.Max(r => r.SkillLevel) + ".");
            foreach (RecipeDefinition r in recipes.OrderBy(r => r.SkillLevel).DistinctBy(r => r.Name).Take(12)) Li(b, r.SkillLevel + ": " + ItemLink(r.Name));
        }
        var nodes = _gameplay.Nodes.Where(n => n.Skill == key).ToList();
        if (nodes.Count > 0)
        {
            H(b, "Where to gather");
            foreach (var g in nodes.GroupBy(n => n.Scene).Take(20)) Li(b, SceneLink(g.Key) + ": " + string.Join(", ", g.SelectMany(n => n.Yields).Select(y => y.Item).Distinct().Where(ItemShown).Take(5).Select(ItemLink)));
        }
        var gear = ItemCatalog.Names.Where(k => ItemCatalog.Text(k, "NeedSkill") == key && ItemShown(k)).OrderBy(k => ItemCatalog.Number(k, "NeedSkillLevel")).ToList();
        if (gear.Count > 0)
        {
            H(b, "Items that need it");
            foreach (string k in gear.Take(20)) Li(b, ItemCatalog.Number(k, "NeedSkillLevel") + ": " + ItemLink(k));
            if (gear.Count > 20) P(b, "... and " + (gear.Count - 20) + " more.");
        }
    }

    // ---- pets ----------------------------------------------------------------------------------------------------

    private void PetPage(string key, List<CodexBlock> b)
    {
        PetSpecies p = _pets.ByKey[key];
        PetRuleSet rules = _pets.Rules;
        Kv(b, "Kind", (p.Sea ? "Sea" : "Land") + " pet" + (p.Family.Length > 0 ? " · " + p.Family : ""));
        Kv(b, "Tier", p.Tier.ToString(CultureInfo.InvariantCulture));
        H(b, "Taming");
        Kv(b, "Where", SceneLink(p.Scene));
        Go(b, new CodexGo { Name = Name(p.Name), Scene = p.Scene, X = p.X, Z = p.Z }, "Go to the taming ground");
        if (p.Bait.Length > 0) Kv(b, "Capture food", ItemLink(p.Bait));
        if (p.Whistle.Length > 0 && ItemShown(p.Whistle)) Kv(b, "Whistle", ItemLink(p.Whistle));
        Kv(b, "Catch chance", p.CatchPercent + "%");
        P(b, "Hold the capture food, stand within " + rules.CatchRange.ToString("0", CultureInfo.InvariantCulture) + " m of a wild one and keep still for " + rules.CatchSeconds + " seconds. Up to " + rules.TamablesPerSpot + " roam each spot and return " + rules.CatchRespawnSeconds / 60 + "-" + rules.CatchRespawnMaxSeconds / 60 + " minutes after a catch. See " + LinkTo("guide", "pets", "Pets") + ".");
        H(b, "In the wild");
        Table(b, ["Level", "HP", "Attack", "Defence", "Hit", "Dodge"], [[p.WildLevel.ToString(CultureInfo.InvariantCulture), N(p.WildHp), N(p.WildAttack), N(p.WildDefence), N(p.WildHit), N(p.WildDodge)]]);
        H(b, "As your pet (level 1)");
        Table(b, ["HP", "Attack", "Defence", "Hit", "Dodge"], [[N(p.BaseHp), N(p.BaseAttack), N(p.BaseDefence), N(p.BaseHit), N(p.BaseDodge)]]);
        P(b, "Each level adds " + rules.HpGrowthMin + "-" + rules.HpGrowthMax + " HP and up to " + (rules.StatGrowthTenthsMax / 10.0).ToString("0.#", CultureInfo.InvariantCulture)
             + " to each other stat; up to level " + rules.MaxLevel + ". A fed pet (satiation " + rules.FullFrom + "+) fights at " + rules.FullAttackPercent + "% attack, a hungry one at " + rules.HungryAttackPercent + "%.");
        var items = _pets.Items.Where(i => (i.Family.Length == 0 || i.Family == p.Family) && ItemShown(i.Key)).ToList();
        if (items.Count > 0)
        {
            H(b, "Pet items");
            foreach (var g in items.GroupBy(i => i.Kind).OrderBy(g => g.Key))
                Li(b, g.Key + ": " + string.Join(", ", g.Take(10).Select(i => ItemLink(i.Key))));
        }
        if (_pets.Skills.Count > 0)
        {
            H(b, "Pet skills");
            P(b, string.Join(", ", _pets.Skills.Select(s => Name(s.Name)).Where(s => s.Length > 0).Distinct().Take(30)) + ". Pets learn them from skill books.");
        }
        if (_pets.Merchants.Count > 0)
        {
            H(b, "Pet merchants");
            foreach (PetMerchant m in _pets.Merchants)
            {
                Li(b, (NpcLink(m.Id) is { Length: > 0 } l ? l : m.Name) + " - " + m.City);
                if (_data.Npcs.TryGetValue(m.Id, out NpcDefinition? n) && NpcShown(n)) Go(b, NpcGo(n), "Go to the pet merchant in " + m.City);
            }
        }
    }
}
