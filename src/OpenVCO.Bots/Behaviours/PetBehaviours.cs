using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Navigation;
using OpenVCO.Bots.Perception;
using OpenVCO.Bots.Personas;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// Pets for the headless bots, under the players' rules (docs/pets.md, docs/bots.md "Pets"): what a bot knows of its own
    /// pet from what the client sees (the whistles in its bag, scPetShow / scPetHide, the pet object's gorge, health and
    /// fealty), and how interested each persona is.
    /// </summary>
    public static class BotPets
    {
        /// <summary>Persona interest in keeping pets (0 = never) and how many it keeps [server].</summary>
        private static readonly Dictionary<string, (double Interest, int Keep)> Defaults = new Dictionary<string, (double, int)>(StringComparer.OrdinalIgnoreCase)
        {
            ["adventurer"] = (0.7, 2),
            ["grinder"] = (0.6, 2),
            ["socialite"] = (0.5, 1),
            ["gatherer"] = (0.4, 1),
            ["trader"] = (0.35, 1),
            ["crafter"] = (0.3, 1),
            ["pirate"] = (0.2, 1),
        };

        public static double Interest(Persona? persona)
        {
            if (persona == null) return 0;
            if (persona.Weights.TryGetValue("Pet", out double own)) return own; // the persona catalogue sets it (Only() in tests zeroes it)
            return Defaults.TryGetValue(persona.Key, out var d) ? d.Interest : 0;
        }

        public static int Keep(Persona? persona) => persona != null && Defaults.TryGetValue(persona.Key, out var d) ? d.Keep : 1;

        public sealed class State
        {
            /// <summary>Object id of the own pet while it is out (scPetShow), 0 when none.</summary>
            public int PetId;
            public double RecoveringUntil;
            public double LastTamed;
            public double CaptureStartedAt;
            public string LastOutcome = "";
            public bool RecoverSet;
            public string ModeSent = "";
            public HashSet<string> Taught = new HashSet<string>();
        }

        private const string Key = "pets.state";

        public static State Of(BotContext c)
        {
            if (c.Memory.TryGetValue(Key, out object? value) && value is State state) return state;
            state = new State();
            c.Memory[Key] = state;
            State s = state;
            c.Client.ScriptReceived += message =>
            {
                if (message.Text == "scPetShow") { s.PetId = message.ObjectId; s.RecoverSet = false; s.ModeSent = ""; }
                else if (message.Text == "scPetHide") s.PetId = 0;
            };
            c.Client.SystemMessageReceived += message =>
            {
                string text = c.Client.Notice(message.Text);
                if (text.Contains("You tamed a")) { s.LastOutcome = "tamed"; s.LastTamed = c.Time; }
                else if (text.Contains("breaks free") || text.Contains("capture failed") || text.Contains("does not care for that food")) s.LastOutcome = "failed";
                else if (text.Contains("Get closer")) s.LastOutcome = "closer";
                else if (text.Contains("already capturing")) s.LastOutcome = "busy";
                else if (text.Contains("still recovering") || text.Contains("has died")) s.RecoveringUntil = c.Time + 330;
            };
            return state;
        }

        /// <summary>The whistles in the bag that hold a pet (the server names them IDName_call####).</summary>
        public static List<ItemSlot> Whistles(BotContext c) => c.See.Bag.Where(i => i.Name.StartsWith("IDName_call", StringComparison.Ordinal)).ToList();

        public static Entity? Pet(BotContext c)
        {
            State s = Of(c);
            return s.PetId != 0 ? c.World.Find(s.PetId) : null;
        }

        public static ItemSlot? First(BotContext c, Func<string, bool> match) => c.See.Bag.FirstOrDefault(i => match(i.Name));

        /// <summary>
        /// Whether the bot keeps its pet in the whistle here: in a settled town (a city, a dock or a building; not a beach or a
        /// bandit camp, as the server's SettledGround). A pet trotting behind its owner there reads as a wild monster by the
        /// arrival point (rc10 install video: a bot's Killer Bee, 1520 HP, beside the Athens Port arrival point at night).
        /// </summary>
        public static bool KeepsInWhistle(WorldAtlas atlas, int scene)
        {
            SceneKind kind = atlas.KindOf(scene);
            if (kind != SceneKind.City && kind != SceneKind.Dock && kind != SceneKind.Interior) return false;
            string name = atlas.Scenes.TryGetValue(scene, out AtlasScene? info) ? info.Name : "";
            return name.IndexOf("Beach", StringComparison.OrdinalIgnoreCase) < 0 && name.IndexOf("Camp", StringComparison.OrdinalIgnoreCase) < 0;
        }

        /// <summary>The nearest tame place by the atlas route whose species suits the bot's level [server: tier 1 + level / 20].</summary>
        public static AtlasTameSpot? Spot(BotContext c, int keep)
        {
            int tier = 1 + Math.Max(0, c.See.TotalLevel) / 20;
            var owned = new HashSet<string>(Whistles(c).Select(w => w.Name));
            return c.Atlas.TameSpots
                .Where(s => s.Tier <= tier && (owned.Count == 0 || !owned.Contains(s.Whistle) || keep > 1))
                .Select(s => (Spot: s, Route: c.Atlas.Route(c.See.SceneId, s.Scene, false)))
                .Where(p => p.Route != null)
                .OrderBy(p => p.Route!.Count).ThenByDescending(p => p.Spot.Tier)
                .Select(p => p.Spot).FirstOrDefault();
        }
    }

    /// <summary>
    /// Keeps the pet as a player does (always on outside the towns): calls it with its whistle on land, and recalls it in a
    /// settled town (BotPets.KeepsInWhistle) so it does not stand by the arrival point like a wild monster; sets the auto-recover thresholds of
    /// dlgPetRecover, feeds it (PetCmd Pet_Feed) and doses it with first-aid kits and loyalty paste when the pet object shows
    /// low satiation, health or loyalty, teaches it the skill books it carries and puts the skills on the pet bar, and
    /// switches its mode with the bot's activity: Defend while fighting, Follow otherwise.
    /// </summary>
    public sealed class PetCareReflex : IReflex
    {
        private double _next;

        /// <summary>Behaviours in which the pet guards (attacks what attacks the owner).</summary>
        private static readonly HashSet<string> Fighting = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Grind", "Defend", "Guard", "Quest", "TreasureHunt", "Duel" };

        /// <summary>Skill books and the pet bar slot each goes to (Frenzy, Alert, Yelling, Treasure Hunting).</summary>
        private static readonly (string Book, string Skill, int Slot)[] Books =
        {
            ("Pet_SB0020", "1*Pet_D", 0), ("Pet_SB0010", "1*Pet_A", 1), ("Pet_SB0030", "2*Hanhua&1", 2), ("Pet_SB0040", "3*tanbao&1", 3),
        };

        public void Tick(BotContext c)
        {
            if (c.Time < _next) return;
            _next = c.Time + 3;
            BotPets.State s = BotPets.Of(c);
            if (!c.See.OnLand || c.See.Hp <= 0) return;
            List<ItemSlot> whistles = BotPets.Whistles(c);
            Entity? pet = BotPets.Pet(c);
            if (BotPets.KeepsInWhistle(c.Atlas, c.See.SceneId))
            {
                if (pet != null)
                {
                    c.Client.Command("PetCmd Pet_Dismiss");
                    _next = c.Time + 8;
                }
                return;
            }
            if (pet == null)
            {
                if (whistles.Count == 0 || c.Time < s.RecoveringUntil || c.Stats.Behaviour == "PetTame") return;
                c.Client.UseItem(ViewId.BagItems, whistles[0].Index);
                _next = c.Time + 8;
                return;
            }
            if (!s.RecoverSet)
            {
                // the dlgPetRecover boxes: feed below 40 satiation, a kit below 64 health (AutoRecover.ini warning line)
                c.Client.Command("PetRecover 40 64 0");
                s.RecoverSet = true;
            }
            if (pet.Int("gorge", 100) < 50) c.Client.Command("PetCmd Pet_Feed");
            if (pet.Int("health", 100) < 64 && BotPets.First(c, n => n.StartsWith("IDName_Vet", StringComparison.Ordinal) || n == "petmedicine001") is { } kit)
                c.Client.UseItem(ViewId.BagItems, kit.Index);
            if (pet.Int("fealty", 100) < 40 && BotPets.First(c, n => n == "petmedicine005") is { } paste)
                c.Client.UseItem(ViewId.BagItems, paste.Index);
            foreach ((string book, string skill, int slot) in Books)
            {
                if (BotPets.First(c, n => n == book) is { } manual && !s.Taught.Contains(book))
                {
                    c.Client.UseItem(ViewId.BagItems, manual.Index);
                    c.Client.Command($"csAddAutoSkill {skill} {slot}");
                    s.Taught.Add(book);
                    return;
                }
            }
            string mode = Fighting.Contains(c.Stats.Behaviour.Split(':')[0]) ? "Pet_Defend" : "Pet_Follow";
            if (mode != s.ModeSent)
            {
                c.Client.Command("PetCmd " + mode);
                s.ModeSent = mode;
            }
        }
    }

    /// <summary>
    /// Tames a pet as a player does: buys the species' favourite food (and a first-aid kit, a skill book when it can spare
    /// the silver) from a Pet Merchant, travels to the tame place of the client guide, walks up to a "Tamable ..." animal,
    /// right-clicks the food and uses it on the animal, stands still through the capture and tries again when it breaks
    /// free. Keeps up to the persona's number of pets (BotPets.Keep).
    /// </summary>
    public sealed class PetTameBehaviour : Behaviour
    {
        private readonly Persona? _persona;
        private AtlasTameSpot? _spot;
        private AtlasNpc? _merchant;
        private NpcVisit? _visit;
        private int _stage;
        private double _stageAt;
        private int _tries;
        private int _target;

        public PetTameBehaviour(Persona? persona = null) => _persona = persona;

        public override string Name => "PetTame";

        public override double Score(BotContext c)
        {
            double interest = BotPets.Interest(_persona);
            if (interest <= 0 || !c.See.OnLand || c.Orders.PartyLeader != null || c.See.BagFree < 2 || c.Atlas.TameSpots.Count == 0) return 0;
            int owned = BotPets.Whistles(c).Count;
            if (owned >= BotPets.Keep(_persona) || owned > 0 && c.Time - BotPets.Of(c).LastTamed < 3600) return 0;
            if (c.See.Money < 2000) return 0;
            // a bot settles into its session first (5 min) unless taming is what it is for (weight 1+) [server]
            if (c.Time < 300 && interest < 1) return 0;
            return owned == 0 ? 0.45 * interest + 0.2 : 0.2 * interest;
        }

        public override void Start(BotContext c)
        {
            _spot = BotPets.Spot(c, BotPets.Keep(_persona));
            _merchant = null;
            _visit = null;
            _stage = 0;
            _tries = 0;
            _stageAt = c.Time;
            c.Stats.Behaviour = Name;
            if (_spot != null) c.Log($"wants a {_spot.Name} ({_spot})");
        }

        private void Stage(BotContext c, int stage)
        {
            if (stage != _stage) c.Log($"pet taming: stage {stage}");
            _stage = stage;
            _stageAt = c.Time;
        }

        public override BehaviourResult Tick(BotContext c)
        {
            if (_spot == null) return BehaviourResult.Failed;
            BotPets.State s = BotPets.Of(c);
            if (c.Time - _stageAt > 900) return BehaviourResult.Failed;
            switch (_stage)
            {
                case 0: // food in the bag?
                    if (c.See.CountOf(_spot.Bait) >= 1) { Stage(c, 3); return BehaviourResult.Running; }
                    _merchant = c.Atlas.Npcs.Where(n => n.Sells(_spot.Bait))
                        .Select(n => (Npc: n, Route: c.Atlas.Route(c.See.SceneId, n.Scene, false)))
                        .Where(p => p.Route != null).OrderBy(p => p.Route!.Count).Select(p => p.Npc).FirstOrDefault();
                    if (_merchant == null) return BehaviourResult.Failed;
                    Stage(c, 1);
                    return BehaviourResult.Running;
                case 1: // to the Pet Merchant
                    if (c.See.SceneId != _merchant!.Scene)
                    {
                        c.Nav.TravelTo(_merchant.Scene, _merchant.X, _merchant.Z);
                        c.Nav.Update();
                        return c.Nav.TravelStatus == NavStatus.Failed ? BehaviourResult.Failed : BehaviourResult.Running;
                    }
                    _visit ??= new NpcVisit(_merchant.Id);
                    BehaviourResult visit = _visit.Tick(c);
                    if (visit == BehaviourResult.Failed) return BehaviourResult.Failed;
                    if (visit == BehaviourResult.Done)
                    {
                        _visit.Choose(c, DialogueAction.Trade);
                        Stage(c, 2);
                    }
                    return BehaviourResult.Running;
                case 2: // buy: food for capture tries and meals, a kit, a skill book when rich
                    if (!Shopping.AnyShelfOpen(c)) return c.Time - _stageAt > 6 ? BehaviourResult.Failed : BehaviourResult.Running;
                    Shopping.Buy(c, _spot.Bait, 40);
                    Shopping.Buy(c, "IDName_Vet0010", 3);
                    foreach (string book in new[] { "Pet_SB0020", "Pet_SB0010" })
                        if (c.See.Money > 30000 && c.See.CountOf(book) == 0 && !s.Taught.Contains(book)) Shopping.Buy(c, book, 1);
                    if (_persona?.Weight("Stall") > 0 && c.See.Money > 20000 && !s.Taught.Contains("Pet_SB0030")) Shopping.Buy(c, "Pet_SB0030", 1);
                    if (_persona?.Key == "adventurer" && c.See.Money > 20000 && !s.Taught.Contains("Pet_SB0040")) Shopping.Buy(c, "Pet_SB0040", 1);
                    Stage(c, 3);
                    return BehaviourResult.Running;
                case 3: // to the tame place
                    if (c.Time - _stageAt < 1) return BehaviourResult.Running;
                    if (c.See.CountOf(_spot.Bait) == 0) return BehaviourResult.Failed;
                    if (c.See.SceneId != _spot.Scene || c.See.DistanceTo(_spot.X, _spot.Z) > 40)
                    {
                        c.Nav.TravelTo(_spot.Scene, _spot.X, _spot.Z);
                        c.Nav.Update();
                        return c.Nav.TravelStatus == NavStatus.Failed ? BehaviourResult.Failed : BehaviourResult.Running;
                    }
                    Stage(c, 4);
                    return BehaviourResult.Running;
                case 4: // find a marked animal and walk up to it
                {
                    Entity? animal = c.See.Monsters.Where(m => m.Name == "Tamable " + _spot.Name && c.Hunts(m)).OrderBy(m => c.See.DistanceTo(m)).FirstOrDefault();
                    if (animal == null) return c.Time - _stageAt > 120 ? BehaviourResult.Failed : BehaviourResult.Running; // wait for one to come back
                    _target = animal.Id;
                    if (c.See.DistanceTo(animal) > 6f)
                    {
                        (float x, float z) = animal.PositionAt(GameClient.Now);
                        if (c.Nav.Status != NavStatus.Moving) c.Nav.GoTo(x, z, 4f);
                        c.Nav.Update();
                        return BehaviourResult.Running;
                    }
                    if (c.See.IsMoving) c.Client.Stop();
                    Stage(c, 5);
                    return BehaviourResult.Running;
                }
                case 5: // right-click the food, use it on the animal, stand still
                {
                    if (c.Time - _stageAt < 1) return BehaviourResult.Running;
                    ItemSlot? food = BotPets.First(c, n => n == _spot.Bait);
                    if (food == null) return BehaviourResult.Failed;
                    s.LastOutcome = "";
                    c.Client.UseItem(ViewId.BagItems, food.Index);
                    c.Client.Command($"UseTo {ViewId.BagItems} {food.Index}", _target);
                    s.CaptureStartedAt = c.Time;
                    Stage(c, 6);
                    return BehaviourResult.Running;
                }
                default: // waiting out the capture (60 s [Snail 2006]) without moving
                    if (s.LastOutcome == "tamed")
                    {
                        c.Log($"tamed a {_spot.Name}");
                        return BehaviourResult.Done;
                    }
                    if (s.LastOutcome == "closer") { Stage(c, 4); return BehaviourResult.Running; }
                    if (s.LastOutcome == "failed" || s.LastOutcome == "busy" || c.Time - s.CaptureStartedAt > 90)
                    {
                        if (++_tries >= 5) return BehaviourResult.Failed;
                        Stage(c, c.See.CountOf(_spot.Bait) > 0 ? 4 : 0);
                    }
                    return BehaviourResult.Running;
            }
        }

        public override void Stop(BotContext c) => c.Nav.Stop();
    }
}
