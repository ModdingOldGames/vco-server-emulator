using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Autopilot
{
    /// <summary>What the autopilot last saw in the storage box (the warehouse / shared storage window shows it only while
    /// open): article key -> count. Null until a box was opened this session.</summary>
    public sealed class StorageMemory
    {
        public Dictionary<string, int>? Counts { get; private set; }
        public bool Shared { get; private set; }

        /// <summary>Called every tick: records the box while it is open.</summary>
        public void Watch(BotContext c, bool shared)
        {
            if (c.World.View(ViewId.Warehouse) == null) return;
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (ItemSlot slot in c.See.Items(ViewId.Warehouse))
                counts[slot.Name] = counts.TryGetValue(slot.Name, out int n) ? n + slot.Amount : slot.Amount;
            Counts = counts;
            Shared = shared;
        }

        /// <summary>Seen count, or -1 when the box was not opened yet.</summary>
        public int CountOf(string item) => Counts == null ? -1 : Counts.TryGetValue(item, out int n) ? n : 0;
    }

    /// <summary>
    /// The Harvest script for Planting (OpenVCO feature, Bots.Knowledge.Crops070): sows one chosen seed in an agricultural
    /// district and tends the plants by itself. Seeds missing from the bag are fetched from the storage box (warehouse, or the
    /// shared storage at a banker) or from the ship's cabin beside the port's Docker; the hoe is worn in the weapon hand;
    /// then it walks to the field (the one chosen in the Harvest window, else the nearest district where the seed grows wild,
    /// else the nearest district) and loops: harvest the own ripe plants (and take the harvest from the Pick Up window), sow
    /// up to the plant limit (walking onto a free point of the rows first: a seed is sown at the feet only), pick wild plants for
    /// seeds while the crops grow, store the crops when the bag fills (the seeds stay in the bag). Rests for SP. Stops with
    /// a reason when the seeds are gone everywhere, the skill or hoe is too low, or the way cannot be found.
    /// </summary>
    public sealed class PlantingBehaviour : ErrandBehaviour, IResumable
    {
        private enum Stage { Plan, ToBox, Box, ToDock, Dock, ToShop, Buy, ToField, Farm, Rest }

        private readonly HarvestSettings _s;
        private readonly StorageMemory _memory;
        private Stage _stage;
        private CropKind? _kind;
        /// <summary>No seed chosen ("wild seeds"): sow the seeds of the field's own wild plants, whichever are in the bag.</summary>
        private bool _wild;
        private AtlasNode? _field;
        private AtlasNpc? _docker;
        private double _next, _stageAt, _boxOpenedAt, _wildAt;
        private bool _boxForSeeds, _boxForHoe;
        private int _cropsBefore;
        /// <summary>Own plants seen: object id -> the time it was first seen (the growing clock).</summary>
        private readonly Dictionary<int, double> _plants = new Dictionary<int, double>();

        public PlantingBehaviour(HarvestSettings settings, StorageMemory memory)
        {
            _s = settings;
            _memory = memory;
        }

        public string Status { get; private set; } = "";
        public string EndReason { get; private set; } = "";
        public int Sown { get; private set; }
        public int Harvested { get; private set; }
        public int Stored { get; private set; }
        public AtlasNode? Field => _field;

        public override double Score(BotContext c) => 1;

        public override void Start(BotContext c)
        {
            EndReason = "";
            Sown = Harvested = Stored = 0;
            _plants.Clear();
            _tried.Clear();
            _sowAt = null;
            _wild = _s.Seed.Length == 0;
            _kind = Crops070.BySeed(_s.Seed);
            _field = null;
            _docker = null;
            _startedAt = 0;
            EndErrand();
            Set(c, Stage.Plan, "Farming: planning");
        }

        /// <summary>Back from a pause: the field, the own plants and the counts stay; the plan is made again from here
        /// (seeds and hoe, then back to the field). The time limit does not count the pause.</summary>
        public void Resume(BotContext c, double pausedSeconds)
        {
            if (_startedAt > 0) _startedAt += pausedSeconds;
            EndErrand();
            _sowAt = null;
            Set(c, Stage.Plan, "Farming: planning");
        }

        /// <summary>Display name of an article key; the host sets it from its namelist (bots alone show the key).</summary>
        public static Func<string, string> ItemName { get; set; } = key => key;

        private string SeedName(BotContext c) => _kind == null ? "" : ItemName(_kind.Seed);

        private void Set(BotContext c, Stage stage, string status)
        {
            if (_stage != stage) _stageAt = c.Time;
            _stage = stage;
            if (status.Length > 0) Status = status;
        }

        private BehaviourResult End(BotContext c, string why, bool done = false)
        {
            EndReason = why;
            Status = why;
            c.Log("planting: " + why);
            if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
            EndErrand();
            c.Nav.Stop();
            return done ? BehaviourResult.Done : BehaviourResult.Failed;
        }

        // ---- counts ---------------------------------------------------------------------------------------------------

        private int BagSeeds(BotContext c) => c.See.Bag.Where(s => s.Name == _kind!.Seed).Sum(s => s.Amount);
        private int CabinSeeds(BotContext c) => c.See.Cargo.Where(s => s.Name == _kind!.Seed).Sum(s => s.Amount);
        private int BagCrops(BotContext c) => c.See.BagAndMaterials.Where(s => Crops070.IsCrop(s.Name)).Sum(s => s.Amount);

        /// <summary>Best hoe carried or worn and not worn out: its seed-level cap (0 = any), or -1 when there is none.</summary>
        public static int BestHoeCap(BotContext c)
        {
            int best = -1;
            foreach (ItemSlot slot in c.See.Worn.Concat(c.See.GearBag).Concat(c.See.Items(ViewId.BagArticle)).Concat(c.See.Bag))
            {
                if (!Crops070.Hoes.TryGetValue(slot.Name, out int cap) || !Gear.Usable(slot)) continue;
                if (cap == 0) return 0;
                best = Math.Max(best, cap);
            }
            return best;
        }

        private static bool CapAllows(int cap, int level) => cap == 0 || cap >= level;

        private string SelfName(BotContext c) => c.See.Self.Name;

        /// <summary>The player's Botany Study level (the UniqueSkill table: key, level ...; 0 when not learned): it opens the
        /// seed levels (Crops070.StuntFor).</summary>
        public static int BotanyLevel(BotContext c)
        {
            ClientTable? table = c.World.Table("UniqueSkill");
            if (table == null) return 0;
            foreach (object[] row in table.Rows)
                if (row.Length >= 2 && string.Equals(Convert.ToString(row[0], CultureInfo.InvariantCulture), Crops070.BotanyStudy, StringComparison.Ordinal))
                    return Convert.ToInt32(row[1], CultureInfo.InvariantCulture);
            return 0;
        }

        /// <summary>The own plants in sight (crop objects named "[Name]'s foliage", Crops070.CropLabel).</summary>
        private List<Entity> OwnPlants(BotContext c)
        {
            string self = SelfName(c);
            var own = c.World.Entities.Values.Where(e => Crops070.IsCropObject(e.Id) && e.Visible && Crops070.IsOwnCropName(e.Name, self)).ToList();
            // a plant sown before the script started (or before the game was restarted) has grown for a while already
            foreach (Entity e in own) if (!_plants.ContainsKey(e.Id)) _plants[e.Id] = c.Time - Crops070.GrowSeconds * Math.Max(0, Math.Min(100, e.Int("RatioHP", 0))) / 100.0;
            foreach (int gone in _plants.Keys.Where(id => own.All(e => e.Id != id)).ToList()) _plants.Remove(gone);
            return own;
        }

        private int MostPlants => Math.Max(1, Math.Min(_s.MostPlants, Crops070.MostPlants));

        // ---- the field ------------------------------------------------------------------------------------------------

        private AtlasNode? ChooseField(BotContext c)
        {
            List<AtlasNode> fields = c.Atlas.Nodes.Where(n => n.Skill == Crops070.Skill).ToList();
            AtlasNode? chosen = fields.FirstOrDefault(n => n.Id == _s.Node);
            if (chosen != null) return chosen;
            int scene = c.See.SceneId;
            var wild = new HashSet<int>(_kind == null ? Array.Empty<int>() : Crops070.WildScenesOf(_kind.Seed));
            return fields.Select(n => (n, route: c.Atlas.Route(scene, n.Scene, false) ?? c.Atlas.Route(scene, n.Scene, true)))
                .Where(x => x.route != null)
                .OrderBy(x => wild.Contains(x.n.Scene) ? 0 : 1)
                .ThenBy(x => x.route!.Count)
                .ThenBy(x => x.n.Scene == scene ? c.See.DistanceTo(x.n.X, x.n.Z) : 0)
                .Select(x => x.n).FirstOrDefault();
        }

        private bool AtField(BotContext c, float within) => _field != null && c.See.SceneId == _field.Scene && c.See.DistanceTo(_field.X, _field.Z) <= within;

        // ---- the loop -------------------------------------------------------------------------------------------------

        public override BehaviourResult Tick(BotContext c)
        {
            _memory.Watch(c, _s.SharedStorage);
            if (_wild)
            {
                _field ??= ChooseField(c);
                if (_field == null) return End(c, "No agricultural district can be reached");
                _kind = WildKind(c, _field);
            }
            if (_kind == null) return End(c, "Choose a seed to sow first");
            int skill = c.See.SkillLevel(Crops070.Skill);
            if (skill <= 0) return End(c, "You need the Planting skill (a Skill Tutor teaches it)");
            if (BotanyLevel(c) < Crops070.StuntFor(_kind.Level))
                return End(c, $"Botany Study {Crops070.StuntFor(_kind.Level)} is needed to sow {SeedName(c)} (a Skill Tutor raises it from Planting {Crops070.SkillFor(_kind.Level)})");
            if (_s.StopAfterMinutes > 0 && _startedAt > 0 && c.Time >= _s.StopAfterMinutes * 60 + _startedAt)
                return End(c, $"Done: {_s.StopAfterMinutes} minutes, {Harvested} harvested", done: true);
            if (c.See.OnLand && c.See.Hp <= 0) return End(c, "Knocked out");
            if (_field == null)
            {
                _field = ChooseField(c);
                if (_field == null) return End(c, "No agricultural district can be reached");
            }
            switch (_stage)
            {
                case Stage.Plan: return Plan(c);
                case Stage.ToBox:
                case Stage.Box: return Box(c);
                case Stage.ToDock:
                case Stage.Dock: return Dock(c);
                case Stage.ToShop:
                case Stage.Buy: return BuyHoe(c);
                case Stage.ToField: return ToField(c);
                case Stage.Farm: return Farm(c);
                case Stage.Rest:
                {
                    int sp = c.See.Self.Int("SP"), spMax = Math.Max(1, c.See.Self.Int("MaxSP", 1));
                    if (sp * 100 >= spMax * 60 || c.Time - _stageAt > 180) Set(c, Stage.Farm, "Farming at the " + FieldLabel(c));
                    else Status = $"Farming: resting for SP ({sp}/{spMax})";
                    return BehaviourResult.Running;
                }
            }
            return BehaviourResult.Running;
        }

        /// <summary>Of the field's wild kinds that the player can grow: the one being sown while its seeds last, else the first in
        /// the bag, else the easiest. Other seeds in the bag (bought ones, a task's) are never sown without being chosen.</summary>
        private CropKind? WildKind(BotContext c, AtlasNode field)
        {
            int botany = BotanyLevel(c), cap = BestHoeCap(c);
            List<CropKind> kinds = Crops070.WildIn(field.Scene).OrderBy(k => k.Level).ToList();
            List<CropKind> grown = kinds.Where(k => botany >= Crops070.StuntFor(k.Level) && (cap < 0 || CapAllows(cap, k.Level))).ToList();
            bool InBag(CropKind k) => c.See.Bag.Any(s => s.Name == k.Seed);
            if (_kind != null && grown.Contains(_kind) && (_sowAt != null || InBag(_kind))) return _kind;
            return grown.FirstOrDefault(InBag) ?? grown.FirstOrDefault() ?? kinds.FirstOrDefault();
        }

        private double _startedAt;

        private string FieldLabel(BotContext c) => _field == null ? "field" : _field.Name + " (" + c.Atlas.NameOf(_field.Scene) + ")";

        /// <summary>What is missing before farming: a hoe, seeds; where to get them.</summary>
        private BehaviourResult Plan(BotContext c)
        {
            if (_startedAt <= 0) _startedAt = c.Time;
            int cap = BestHoeCap(c);
            if (cap < 0 || !CapAllows(cap, _kind!.Level))
            {
                if (_memory.Counts == null || Crops070.Hoes.Keys.Any(h => _memory.CountOf(h) > 0 && CapAllows(Crops070.Hoes[h], _kind!.Level)))
                {
                    if (BeginBox(c, seeds: false, hoe: true)) return BehaviourResult.Running;
                }
                if (_s.BuyTools && ToolShops.Find(c, HoesFor(_kind!)) is { } shop)
                {
                    c.Client.Stop();
                    BeginErrand(shop);
                    Set(c, Stage.ToShop, "Buying a tool");
                    return BehaviourResult.Running;
                }
                return End(c, cap < 0 ? "No hoe in the bag or the storage: a Skill Tutor or a shop has one"
                    : $"Your hoe is too poor for {SeedName(c)}: a better hoe is needed");
            }
            if (!_wild && BagSeeds(c) == 0 && OwnPlants(c).Count < MostPlants)
            {
                if (CabinSeeds(c) > 0) { BeginDock(c); return BehaviourResult.Running; }
                if (_memory.CountOf(_kind!.Seed) != 0 && BeginBox(c, seeds: true, hoe: false)) return BehaviourResult.Running;
                if (_plants.Count == 0 && !AtField(c, _field!.Reach))
                    return End(c, $"Out of {SeedName(c)}: none in the bag, the storage or the ship's cabin");
            }
            Set(c, Stage.ToField, "Farming: walking to the " + FieldLabel(c));
            return BehaviourResult.Running;
        }

        private BehaviourResult ToField(BotContext c)
        {
            AtlasNode field = _field!;
            if (AtField(c, Math.Min(field.Reach * 0.5f, 10f)) && !c.See.IsMoving)
            {
                c.Nav.Stop();
                _cropsBefore = BagCrops(c);
                Set(c, Stage.Farm, "Farming at the " + FieldLabel(c));
                return BehaviourResult.Running;
            }
            c.Nav.TravelTo(field.Scene, field.X, field.Z);
            c.Nav.Update();
            if (c.Nav.TravelStatus == NavStatus.Failed)
                return End(c, "Cannot find the way to the " + FieldLabel(c) + (c.Nav.LastFailure.Length > 0 ? ": " + c.Nav.LastFailure : ""));
            return BehaviourResult.Running;
        }

        /// <summary>The harvest waits in the Pick Up window (spoils view 25) for a player: take it as the Farm script takes kill
        /// loot. With a full bag it stays there (the crops are stored first).</summary>
        private bool TakeSpoils(BotContext c)
        {
            var ready = c.See.Items(FarmBehaviour.SpoilsView).Where(c.See.CanStackHarvest).ToList();
            if (ready.Count == 0) return false;
            if (c.Time < _spoilsAt) return true;
            foreach (var drop in ready) c.Client.ClickItem(drop.View, drop.Index);
            _spoilsAt = c.Time + 1.5;
            Status = "Farming: taking the harvest";
            return true;
        }

        private double _spoilsAt, _sowSince;
        private (float X, float Z)? _sowAt;
        /// <summary>Row points tried lately (sown on, or not reached): key -&gt; when.</summary>
        private readonly Dictionary<(int, int), double> _tried = new Dictionary<(int, int), double>();

        private static (int, int) SpotKey(float x, float z) => ((int)Math.Round(x * 10), (int)Math.Round(z * 10));

        /// <summary>
        /// The nearest free point of the field's rows (Crops070.RowSpacing x PlantSpacing around the district's middle, within
        /// 80 % of its reach): walkable, no plant within the clear radius, not tried in the last moments. A seed is sown only at
        /// the feet (the server answers "This place is planted." where a plant stands), so the script walks there first.
        /// </summary>
        private (float X, float Z)? FreeSpot(BotContext c, AtlasNode field)
        {
            float reach = Math.Min(field.Reach * 0.8f, 30f);
            int columns = (int)(reach / Crops070.PlantSpacing), rows = (int)(reach / Crops070.RowSpacing);
            var plants = c.World.Entities.Values.Where(e => Crops070.IsCropObject(e.Id) && e.Visible).Select(e => (e.X, e.Z)).ToList();
            float clear = Crops070.ClearRadius + 0.3f;
            var grid = c.Nav.Grid;
            (float X, float Z)? best = null;
            float bestD = float.MaxValue;
            for (int j = -rows; j <= rows; j++)
            for (int i = -columns; i <= columns; i++)
            {
                float x = field.X + i * Crops070.PlantSpacing, z = field.Z + j * Crops070.RowSpacing;
                if ((x - field.X) * (x - field.X) + (z - field.Z) * (z - field.Z) > reach * reach) continue;
                if (grid != null && !grid.IsWalkable(x, z)) continue;
                if (_tried.TryGetValue(SpotKey(x, z), out double at) && c.Time - at < 60) continue;
                if (plants.Any(p => (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z) < clear * clear)) continue;
                float d = c.See.DistanceTo(x, z);
                if (d < bestD) { bestD = d; best = (x, z); }
            }
            return best;
        }

        private BehaviourResult Farm(BotContext c)
        {
            AtlasNode field = _field!;
            if (TakeSpoils(c)) return BehaviourResult.Running;
            int crops = BagCrops(c);
            if (crops > _cropsBefore) Harvested += crops - _cropsBefore;
            _cropsBefore = crops;
            if (!AtField(c, field.Reach)) { Set(c, Stage.ToField, "Farming: walking back to the " + FieldLabel(c)); return BehaviourResult.Running; }
            if (crops > 0 && (c.See.ArticleFree <= _s.FreeSlots || _s.StoreAt > 0 && crops >= _s.StoreAt
                || _s.LoadPercent > 0 && UnloadBehaviour.Share(c) * 100f >= _s.LoadPercent))
            {
                if (BeginBox(c, seeds: false, hoe: false)) return BehaviourResult.Running;
                return End(c, "No warehouse keeper to store the crops");
            }
            if (c.Time < _next) return BehaviourResult.Running;
            int cap = BestHoeCap(c);
            if (cap < 0 || !CapAllows(cap, _kind!.Level)) { Set(c, Stage.Plan, "Farming: the hoe wore out"); return BehaviourResult.Running; }
            int sp = c.See.Self.Int("SP", 100);
            if (sp < Crops070.SowSpCost) { Set(c, Stage.Rest, "Farming: resting for SP"); return BehaviourResult.Running; }

            List<Entity> own = OwnPlants(c);
            Entity? ripe = own.Where(e => Crops070.IsRipe(e.Int("RatioHP", -1), e.Model)).OrderBy(e => c.See.DistanceTo(e)).FirstOrDefault();
            if (ripe != null)
            {
                c.Client.Interact(ripe.Id);
                _next = c.Time + 3.0;
                Status = $"Farming: harvesting {ItemName((Crops070.All.FirstOrDefault(k => k.Model == ripe.Model) ?? _kind!).Crop)} ({Harvested} harvested)";
                return BehaviourResult.Running;
            }
            int seeds = BagSeeds(c);
            if (seeds > 0 && own.Count < MostPlants && (_sowAt ?? FreeSpot(c, field)) is { } spot)
            {
                if (!Gear.WearTool(c, field.Tools)) { Status = "Farming: taking the hoe in hand"; return BehaviourResult.Running; }
                Status = $"Farming: sowing {SeedName(c)} {own.Count + 1}/{MostPlants}";
                if (_sowAt == null) _sowSince = c.Time;
                _sowAt = spot;
                // a seed goes in at the feet only: walk onto the free point first
                if (c.See.DistanceTo(spot.X, spot.Z) > 0.5f || c.See.IsMoving)
                {
                    if (c.Time - _sowSince > 25)
                    {
                        _tried[SpotKey(spot.X, spot.Z)] = c.Time;   // not reached: another point
                        _sowAt = null;
                        c.Nav.Stop();
                        return BehaviourResult.Running;
                    }
                    if (c.See.DistanceTo(spot.X, spot.Z) > 0.5f) c.Nav.GoTo(spot.X, spot.Z, 0.35f);
                    c.Nav.Update();
                    return BehaviourResult.Running;
                }
                c.Nav.Stop();
                ItemSlot slot = c.See.Bag.First(s => s.Name == _kind!.Seed);
                c.Client.Command(TextCommands.Select(ViewId.BagItems, 2, slot.Index));
                _tried[SpotKey(spot.X, spot.Z)] = c.Time;
                _sowAt = null;
                Sown++;
                _next = c.Time + 2.8;
                return BehaviourResult.Running;
            }
            if (seeds == 0 && own.Count < MostPlants)
            {
                if (!_wild && CabinSeeds(c) > 0) { BeginDock(c); return BehaviourResult.Running; }
                if (!_wild && _memory.CountOf(_kind!.Seed) != 0 && BeginBox(c, seeds: true, hoe: false)) return BehaviourResult.Running;
                if (own.Count == 0 && !(_s.PickWildPlants && Crops070.WildIn(field.Scene).Any(k => k.Seed == _kind!.Seed)
                        && c.See.SkillLevel(Crops070.Skill) >= Crops070.PickSkillFor(_kind!.Level)))
                    return End(c, $"Out of {SeedName(c)}: none in the bag, the storage or the ship's cabin");
            }
            // the crops grow: pick wild plants for seeds meanwhile
            double left = own.Count == 0 ? 0 : own.Min(e => Math.Max(0, Crops070.GrowSeconds - (c.Time - _plants[e.Id])));
            string wait = own.Count == 0 ? "Farming: picking wild plants for seeds"
                : $"Farming: waiting for crops {(int)(left / 60)}:{(int)(left % 60):00} ({own.Count} growing, {Harvested} harvested)";
            if (_wild && _s.PickWildPlants)
            {
                // no seed chosen: search the whole district for seeds at the gathering pace, as the Harvest script does elsewhere
                if (!Gear.WearTool(c, field.Tools)) { Status = "Farming: taking the hoe in hand"; return BehaviourResult.Running; }
                c.Client.Command("Gather");
                Status = wait;
                _next = c.Time + 2.8;
                return BehaviourResult.Running;
            }
            if (_s.PickWildPlants && c.Time >= _wildAt && sp * 100 >= Math.Max(1, c.See.Self.Int("MaxSP", 1)) * 30)
            {
                // a plant gives its own seed only, and the server refuses one above the worker: the wanted kind first
                IReadOnlyList<CropKind> wild = Crops070.WildIn(field.Scene);
                int planting = c.See.SkillLevel(Crops070.Skill), hoeCap = BestHoeCap(c);
                bool Fits(CropKind? kind) => kind == null || planting >= Crops070.PickSkillFor(kind.Level) && CapAllows(hoeCap, kind.Level);
                Entity? plant = c.World.Entities.Values.Where(e => Crops070.IsWildPlantObject(e.Id) && e.Visible
                        && (e.X - field.X) * (e.X - field.X) + (e.Z - field.Z) * (e.Z - field.Z) <= field.Reach * field.Reach)
                    .Select(e => (Plant: e, Kind: wild.FirstOrDefault(k => k.Model == e.Model))).Where(p => Fits(p.Kind))
                    .OrderBy(p => p.Kind?.Seed == _kind!.Seed ? 0 : 1).ThenBy(p => c.See.DistanceTo(p.Plant)).Select(p => p.Plant).FirstOrDefault();
                if (plant != null)
                {
                    if (!Gear.WearTool(c, field.Tools)) { Status = "Farming: taking the hoe in hand"; return BehaviourResult.Running; }
                    c.Client.Interact(plant.Id);   // one pick and the plant is gone (server WildPlants): the next one soon after
                    _wildAt = c.Time + 6;
                }
            }
            if (own.Count == 0 && seeds == 0 && !_s.PickWildPlants) return End(c, $"Out of {SeedName(c)}");
            Status = wait;
            _next = c.Time + 1.0;
            return BehaviourResult.Running;
        }

        // ---- the storage box: store crops, take seeds / a hoe ---------------------------------------------------------

        private bool StorageOpen(BotContext c) => c.World.View(ViewId.Warehouse) != null;

        private bool BeginBox(BotContext c, bool seeds, bool hoe)
        {
            int port = WorldAtlas.PortOf(_field?.Scene ?? c.See.SceneId);
            bool Keeper(AtlasNpc npc) => npc.Options.Contains("Warehouse") || _s.SharedStorage && npc.Options.Contains("Bank");
            AtlasNpc? keeper = NearestNpc(c, npc => WorldAtlas.PortOf(npc.Scene) == port && Keeper(npc)) ?? NearestNpc(c, Keeper);
            if (keeper == null) return false;
            c.Client.Stop();
            BeginErrand(keeper);
            _boxForSeeds = seeds || BagSeeds(c) == 0;
            _boxForHoe = hoe;
            _boxOpenedAt = 0;
            string box = _s.SharedStorage ? "the shared storage" : "the warehouse";
            Set(c, Stage.ToBox, seeds ? $"Farming: fetching {SeedName(c)} from {box}" : hoe ? "Farming: fetching a hoe from " + box : "Farming: storing the crops at " + box);
            return true;
        }

        private BehaviourResult Box(BotContext c)
        {
            if (ErrandNpc == null) { Set(c, Stage.Plan, ""); return BehaviourResult.Running; }
            if (_stage == Stage.ToBox)
            {
                int option = _s.SharedStorage ? (int)DialogueAction.SharedStorage : (int)DialogueAction.Warehouse;
                BehaviourResult r = Errand(c, visit => option, () => StorageOpen(c));
                if (r == BehaviourResult.Failed) return End(c, "Cannot reach the " + ErrandNpc.Name);
                if (r == BehaviourResult.Done) { Set(c, Stage.Box, ""); _boxOpenedAt = c.Time; _next = 0; }
                return BehaviourResult.Running;
            }
            if (!StorageOpen(c)) { Set(c, Stage.ToBox, ""); return BehaviourResult.Running; }
            if (c.Time < _next) return BehaviourResult.Running;
            _next = c.Time + 0.5;
            if (c.Time - _boxOpenedAt > 30) return End(c, (_s.SharedStorage ? "The shared storage" : "The warehouse") + " is full");
            // hand in the crops (the seeds stay)
            ItemSlot? crop = c.See.BagAndMaterials.FirstOrDefault(s => Crops070.IsCrop(s.Name));
            if (crop != null)
            {
                Stored += crop.Amount;
                c.Client.Command(TextCommands.Select(crop.View, 0, crop.Index));
                return BehaviourResult.Running;
            }
            if (_boxForSeeds && BagSeeds(c) == 0)
            {
                ItemSlot? seeds = c.See.Items(ViewId.Warehouse).FirstOrDefault(s => s.Name == _kind!.Seed);
                if (seeds != null && c.See.BagFree > 0)
                {
                    c.Client.Command("TakeUp " + ViewId.Warehouse.ToString(CultureInfo.InvariantCulture) + " " + seeds.Index.ToString(CultureInfo.InvariantCulture)
                        + " " + seeds.Amount.ToString(CultureInfo.InvariantCulture));
                    _next = c.Time + 1.2;
                    return BehaviourResult.Running;
                }
            }
            if (_boxForHoe && BestHoeCap(c) is int cap && (cap < 0 || !CapAllows(cap, _kind!.Level)))
            {
                ItemSlot? hoe = c.See.Items(ViewId.Warehouse).Where(s => Crops070.Hoes.TryGetValue(s.Name, out int h) && CapAllows(h, _kind!.Level) && Gear.Usable(s)).FirstOrDefault();
                if (hoe != null)
                {
                    c.Client.Command("TakeUp " + ViewId.Warehouse.ToString(CultureInfo.InvariantCulture) + " " + hoe.Index.ToString(CultureInfo.InvariantCulture) + " 1");
                    _next = c.Time + 1.2;
                    return BehaviourResult.Running;
                }
            }
            _memory.Watch(c, _s.SharedStorage);
            CloseDialogue(c, ErrandNpc.Id);
            EndErrand();
            Set(c, Stage.Plan, "");
            return BehaviourResult.Running;
        }

        // ---- a new hoe from a shop ------------------------------------------------------------------------------------

        private static List<string> HoesFor(CropKind kind) => Crops070.Hoes.Where(h => CapAllows(h.Value, kind.Level)).Select(h => h.Key).ToList();

        private BehaviourResult BuyHoe(BotContext c)
        {
            List<string> hoes = HoesFor(_kind!);
            if (BestHoeCap(c) is int cap && cap >= 0 && CapAllows(cap, _kind!.Level) || ErrandNpc == null)
            {
                if (ErrandNpc != null) CloseDialogue(c, ErrandNpc.Id);
                EndErrand();
                Set(c, Stage.Plan, "Farming: planning");
                return BehaviourResult.Running;
            }
            if (_stage == Stage.Buy) return c.Time - _stageAt > 5 ? End(c, "Could not buy a tool") : BehaviourResult.Running;
            AtlasNpc seller = ErrandNpc;
            BehaviourResult r = Errand(c, visit => ToolShops.Option(seller, visit, hoes), () => hoes.Any(hoe => Shopping.Find(c, hoe) != null));
            if (r == BehaviourResult.Failed) return End(c, "Cannot reach a tool shop");
            if (r != BehaviourResult.Done) return BehaviourResult.Running;
            if (Shopping.Buy(c, hoes.First(hoe => Shopping.Find(c, hoe) != null), 1) == 0) return End(c, "Cannot afford a tool for the " + FieldLabel(c));
            Set(c, Stage.Buy, "Buying a tool");
            return BehaviourResult.Running;
        }

        // ---- the ship's cabin (beside the Docker) ---------------------------------------------------------------------

        private void BeginDock(BotContext c)
        {
            int port = WorldAtlas.PortOf(_field?.Scene ?? c.See.SceneId);
            _docker = NearestNpc(c, npc => WorldAtlas.PortOf(npc.Scene) == port && npc.Options.Contains("Sail")) ?? NearestNpc(c, npc => npc.Options.Contains("Sail"));
            c.Client.Stop();
            Set(c, Stage.ToDock, $"Farming: fetching {SeedName(c)} from the ship's cabin");
        }

        private BehaviourResult Dock(BotContext c)
        {
            if (_docker == null) return End(c, "No Docker to reach the ship's cabin");
            if (_stage == Stage.ToDock)
            {
                if (c.See.SceneId == _docker.Scene && c.See.DistanceTo(_docker.X, _docker.Z) <= 4.5f && !c.See.IsMoving)
                {
                    c.Nav.Stop();
                    Set(c, Stage.Dock, "");
                    _next = 0;
                    return BehaviourResult.Running;
                }
                c.Nav.TravelTo(_docker.Scene, _docker.X, _docker.Z);
                c.Nav.Update();
                if (c.Nav.TravelStatus == NavStatus.Failed) return End(c, "Cannot reach the Docker");
                return BehaviourResult.Running;
            }
            if (BagSeeds(c) > 0 || CabinSeeds(c) == 0) { Set(c, Stage.Plan, ""); return BehaviourResult.Running; }
            if (c.Time - _stageAt > 10) return End(c, "Could not take the seeds out of the ship's cabin");
            if (c.Time < _next) return BehaviourResult.Running;
            ItemSlot slot = c.See.Cargo.First(s => s.Name == _kind!.Seed);
            c.Client.Command(TextCommands.Select(ViewId.Cargo, 2, slot.Index));
            _next = c.Time + 1.5;
            return BehaviourResult.Running;
        }

        public override void Stop(BotContext c)
        {
            if (ErrandNpc != null && StorageOpen(c)) CloseDialogue(c, ErrandNpc.Id);
            base.Stop(c);
        }
    }
}
