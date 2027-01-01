using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Behaviours;

namespace OpenVCO.Bots.Personas
{
    /// <summary>
    /// Who a bot is: its character name and the mix of behaviours it prefers (weights multiply each behaviour's own score),
    /// plus a few social traits. Personas are plain data; <see cref="PersonaBrain.Create"/> turns one into a brain.
    /// </summary>
    public sealed class Persona
    {
        public string Key { get; set; } = "";
        /// <summary>Character name the server provisions for the bot's account (empty = named after the account).</summary>
        public string CharacterName { get; set; } = "";
        /// <summary>Behaviour name (Grind, Trade, Craft, Gather, Socialize, Pirate, Wander, SellLoot, Repair, Rebuild) -> weight; 0 or absent = never.</summary>
        public Dictionary<string, double> Weights { get; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Chance to answer a greeting said nearby that does not name the bot.</summary>
        public double Chattiness { get; set; } = 0.3;
        /// <summary>
        /// Chance that a bot of this persona greets players it meets at all (a fixed draw per bot name, see
        /// GreetingEtiquette): about one bot in four over the population's persona mix.
        /// </summary>
        public double GreetChance { get; set; } = 0.25;
        public bool AcceptParties { get; set; } = true;
        public bool AcceptTrades { get; set; } = true;
        public bool InvitesPlayers { get; set; } = false;
        /// <summary>Accepts duel challenges (and challenges players who whisper "duel").</summary>
        public bool AcceptDuels { get; set; } = true;
        /// <summary>May attack player ships at sea where the PK rules allow (pirate persona; off unless the host enables it,
        /// config PlayerBots.AttackPlayers).</summary>
        public bool AttacksPlayers { get; set; }
        /// <summary>
        /// Share of online time spent idle in town (AFK, sitting, browsing shops, chatting in a group; LoiterBehaviour and the
        /// population's Idle activity), before the hour-of-day factor (IdleBudget). 0 = always efficient. [estimate: tuned so
        /// the population's persona mix idles about a quarter of its online time, log-in and log-off spells included]
        /// </summary>
        public double Idleness { get; set; } = 0.2;
        /// <summary>Extra idle lines in this persona's voice.</summary>
        public List<string> Lines { get; } = new List<string>();

        public double Weight(string behaviour) => Weights.TryGetValue(behaviour, out double weight) ? weight : 0;

        public Persona With(string behaviour, double weight)
        {
            Weights[behaviour] = weight;
            return this;
        }

        public Persona Say(params string[] lines)
        {
            Lines.AddRange(lines);
            return this;
        }

        public Persona Clone(string? characterName = null)
        {
            var copy = new Persona
            {
                Key = Key,
                CharacterName = characterName ?? CharacterName,
                Chattiness = Chattiness,
                GreetChance = GreetChance,
                AcceptParties = AcceptParties,
                AcceptTrades = AcceptTrades,
                InvitesPlayers = InvitesPlayers,
                AcceptDuels = AcceptDuels,
                AttacksPlayers = AttacksPlayers,
                Idleness = Idleness,
            };
            foreach (KeyValuePair<string, double> pair in Weights) copy.Weights[pair.Key] = pair.Value;
            copy.Lines.AddRange(Lines);
            return copy;
        }

        public override string ToString() => $"{CharacterName} ({Key}: {string.Join(", ", Weights.Where(w => w.Value > 0).Select(w => w.Key + " " + w.Value))})";
    }

    /// <summary>The built-in personas and character names.</summary>
    public static class PersonaCatalog
    {
        /// <summary>Character names for bots (valid server names: letters only, at most 16).</summary>
        public static readonly string[] Names =
        {
            "Marco", "Helena", "Diego", "Ines", "Hendrik", "Sofia", "Tomas", "Ingrid", "Rafael", "Lucia", "Anders", "Beatriz",
            "Willem", "Chiara", "Nuno", "Astrid", "Lorenzo", "Mariana", "Pieter", "Elena", "Joao", "Freya", "Matteo", "Carmen",
        };

        public static Persona Grinder() => new Persona { Key = "grinder", Chattiness = 0.2, GreetChance = 0.1, Idleness = 0.1 }.With("Pet", 0.6)
            .With("Grind", 1.0).With("Defend", 1.0).With("Rest", 1.0).With("Repair", 1.0).With("SellLoot", 0.9).With("Wander", 0.4).With("Socialize", 0.2).With("Quest", 0.4).With("Rebuild", 0.4)
            .Say("These crabs won't fight themselves.", "Need to sharpen my blade after this.");

        public static Persona Trader() => new Persona { Key = "trader", Chattiness = 0.4, GreetChance = 0.25, Idleness = 0.15 }.With("Pet", 0.35)
            .With("Trade", 1.0).With("Defend", 1.0).With("Rest", 1.0).With("Repair", 0.6).With("SellLoot", 0.6).With("Wander", 0.2).With("Socialize", 0.2).With("Interior", 0.3).With("Stall", 0.75).With("Rebuild", 0.8)
            .Say("Buy low in one port, sell high in the next.", "Anyone know today's price of spice?");

        public static Persona Crafter() => new Persona { Key = "crafter", Chattiness = 0.3, GreetChance = 0.15, Idleness = 0.17 }.With("Pet", 0.3)
            .With("Craft", 1.0).With("Gather", 0.6).With("Trade", 0.3).With("Grind", 0.3).With("SellLoot", 0.8).With("Defend", 1.0).With("Rest", 1.0).With("Repair", 0.6).With("Wander", 0.2).With("Socialize", 0.2).With("Rebuild", 0.4)
            .Say("A good tool is half the work.", "Looking for materials, if anyone has spare.");

        public static Persona Gatherer() => new Persona { Key = "gatherer", Chattiness = 0.3, GreetChance = 0.15, Idleness = 0.17 }.With("Pet", 0.4)
            .With("Gather", 1.0).With("Craft", 0.5).With("Grind", 0.4).With("Trade", 0.3).With("SellLoot", 0.8).With("Defend", 1.0).With("Rest", 1.0).With("Wander", 0.3).With("Socialize", 0.2).With("Stall", 0.5).With("Rebuild", 0.4)
            .Say("The suburbs have the best finds.", "Keep your eyes on the ground and you'll get rich.");

        public static Persona Socialite() => new Persona { Key = "socialite", Chattiness = 0.9, GreetChance = 0.7, Idleness = 0.35 }.With("Pet", 0.5)
            .With("Socialize", 1.0).With("Wander", 0.6).With("Grind", 0.3).With("Defend", 1.0).With("Rest", 1.0).With("SellLoot", 0.4).With("Interior", 1.0).With("Quest", 0.3).With("Rebuild", 0.3)
            .Say("Has anyone seen the sunset from the docks?", "I collect sailors' stories. Tell me one!", "The tavern is the heart of every port.");

        public static Persona Pirate() => new Persona { Key = "pirate", Chattiness = 0.3, GreetChance = 0.05, Idleness = 0.1, InvitesPlayers = false }.With("Pet", 0.2)
            .With("Pirate", 1.0).With("Grind", 0.4).With("Quest", 0.3).With("Defend", 1.0).With("Rest", 1.0).With("Repair", 0.5).With("Socialize", 0.1).With("Rebuild", 0.8)
            .Say("Pirates off the coast again. My cannons are ready.", "Nothing like the smell of gunpowder at sea.");

        public static Persona Adventurer() => new Persona { Key = "adventurer", Chattiness = 0.5, GreetChance = 0.3, Idleness = 0.18 }.With("Pet", 0.7)
            .With("Grind", 0.7).With("Trade", 0.5).With("Pirate", 0.4).With("Craft", 0.3).With("Gather", 0.3).With("Socialize", 0.4)
            .With("Defend", 1.0).With("Rest", 1.0).With("Repair", 0.8).With("SellLoot", 0.7).With("Wander", 0.3).With("Quest", 1.2).With("Interior", 0.5).With("Rebuild", 0.6)
            .Say("A bit of everything - that's the sailor's life.");

        public static readonly string[] Keys = { "grinder", "trader", "crafter", "socialite", "pirate", "adventurer", "gatherer" };

        public static Persona ByKey(string key)
        {
            switch (key.Trim().ToLowerInvariant())
            {
                case "grinder": return Grinder();
                case "trader": return Trader();
                case "crafter": return Crafter();
                case "gatherer": return Gatherer();
                case "socialite": return Socialite();
                case "pirate":
                case "sailor": return Pirate();
                case "adventurer":
                case "mixed": return Adventurer();
                default: throw new ArgumentException($"unknown persona '{key}' (known: {string.Join(", ", Keys)})", nameof(key));
            }
        }

        /// <summary>The persona for bot number i (0-based): the given keys in turn (default: all), with a name from <see cref="Names"/>.</summary>
        public static Persona ForIndex(int index, IReadOnlyList<string>? keys = null)
        {
            IReadOnlyList<string> pool = keys != null && keys.Count > 0 ? keys : Keys;
            Persona persona = ByKey(pool[index % pool.Count]);
            persona.CharacterName = NameFor(index);
            return persona;
        }

        public static string NameFor(int index)
        {
            string name = Names[index % Names.Length];
            int round = index / Names.Length;
            return round == 0 ? name : name + new string('x', Math.Min(round, 16 - name.Length));
        }
    }

    /// <summary>A <see cref="UtilityBrain"/> playing a <see cref="Persona"/>.</summary>
    public sealed class PersonaBrain : IPersonaBrain
    {
        private PersonaBrain(Persona persona, UtilityBrain brain)
        {
            Persona = persona;
            Brain = brain;
        }

        public Persona Persona { get; }
        public UtilityBrain Brain { get; }

        public void Tick(BotContext context) => Brain.Tick(context);

        /// <summary>All behaviours with the persona's weights, plus the social reflex and the always-on Follow.</summary>
        public static PersonaBrain Create(Persona persona)
        {
            var brain = new UtilityBrain();
            brain.Add(new PartyReflex());
            brain.Add(new SocialReflex());
            brain.Add(new AcknowledgeReflex());
            brain.Add(new EventReflex());
            brain.Add(new PetCareReflex());
            brain.Add(new KeepApartReflex());
            brain.Add(new PartyBehaviour(), 1.0);
            brain.Add(new FollowBehaviour(), 1.0);
            brain.Add(new DefendBehaviour(), persona.Weight("Defend") > 0 ? persona.Weight("Defend") : 1.0);
            brain.Add(new GuardBehaviour(), persona.Weight("Guard"));
            brain.Add(new WaitForPlayerBehaviour(), 1.0);
            brain.Add(new DuelBehaviour(), 1.0);
            brain.Add(new ArenaFightBehaviour(), 1.0);
            brain.Add(new ArenaPrepBehaviour(), 1.0);
            brain.Add(new ArenaSeaBehaviour(), 1.0);
            brain.Add(new EvadeBehaviour(), 1.0);
            brain.Add(new LeaveGuardedTownBehaviour(), 1.0);
            brain.Add(new RepentBehaviour(), 1.0);
            brain.Add(new SeaEvadeBehaviour(), 1.0);
            brain.Add(new QuestBehaviour(), persona.Weight("Quest"));
            brain.Add(new VisitInteriorBehaviour(), persona.Weight("Interior"));
            brain.Add(new RestBehaviour(), persona.Weight("Rest") > 0 ? persona.Weight("Rest") : 1.0);
            brain.Add(new GrindBehaviour(), persona.Weight("Grind"));
            brain.Add(new TradeBehaviour(), persona.Weight("Trade"));
            brain.Add(new CraftBehaviour(), persona.Weight("Craft"));
            brain.Add(new GatherBehaviour(), persona.Weight("Gather"));
            brain.Add(new SellLootBehaviour(), persona.Weight("SellLoot"));
            // a heavy bag (the server makes it walk) is dealt with by every persona unless a GM errand holds the bot
            brain.Add(new UnloadBehaviour(), persona.Weights.TryGetValue("Unload", out double unload) ? unload : 1.0);
            brain.Add(new RepairBehaviour(), persona.Weight("Repair"));
            if (!persona.Weights.ContainsKey("Repair")) brain.Add(new RepairBehaviour { WreckOnly = true }, 0.8);
            brain.Add(new ShipRebuildBehaviour(persona.Key), persona.Weight("Rebuild"));
            // its profession's outfit, where the server sells them; a GM errand sets "Outfit" to 0
            brain.Add(new OutfitBehaviour(), persona.Weights.TryGetValue("Outfit", out double outfit) ? outfit : 1.0);
            brain.Add(new PirateBehaviour(), persona.Weight("Pirate"));
            brain.Add(new SocializeBehaviour(), persona.Weight("Socialize"));
            brain.Add(new StallBehaviour(), persona.Weight("Stall"));
            brain.Add(new BrowseStallsBehaviour(), persona.Weight("Browse") > 0 ? persona.Weight("Browse") : 1.0);
            brain.Add(new WanderBehaviour(), persona.Weight("Wander"));
            brain.Add(new HangAroundBehaviour(), persona.Weight("HangAround"));
            // idle spells in town on every persona (the budget is Persona.Idleness); a GM errand sets "Loiter" to 0
            brain.Add(new LoiterBehaviour(), persona.Weights.TryGetValue("Loiter", out double loiter) ? loiter : 1.0);
            // an evening at the tavern table (docs/city-life.md); a GM errand sets "Tavern" to 0
            brain.Add(new TavernBehaviour(), persona.Weights.TryGetValue("Tavern", out double tavern) ? tavern : 1.0);
            // pursuits by role (PursuitInterest): treasure maps dug up, discoveries authenticated, fishing grounds worked
            brain.Add(new TreasureHuntBehaviour(), PursuitInterest.Of(persona, "Treasure"));
            brain.Add(new AppraiseBehaviour(), persona.Weights.TryGetValue("Appraise", out double appraise) ? appraise : 1.0);
            brain.Add(new FishBehaviour(), PursuitInterest.Of(persona, "Fish"));
            // pets (docs/pets.md): tamed and kept under the players' rules; the score carries the persona's interest
            brain.Add(new PetTameBehaviour(persona), 1.0);
            return new PersonaBrain(persona, brain);
        }
    }
}
