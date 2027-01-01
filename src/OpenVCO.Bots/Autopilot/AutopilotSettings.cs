using System;
using System.Collections.Generic;

namespace OpenVCO.Bots.Autopilot
{
    /// <summary>Which monster / ship the autopilot attacks first among those its filters allow.</summary>
    public enum TargetPriority
    {
        Nearest,
        LowestLevel,
        HighestLevel,
        /// <summary>Lowest HP (land) or hull (sea) first: finishes the wounded.</summary>
        Weakest,
    }

    /// <summary>How the ship fights (SeaBattleBehaviour).</summary>
    public enum SeaStrategy
    {
        /// <summary>Close to about 60 % of the gun range and circle, firing whenever a battery bears.</summary>
        Broadside,
        /// <summary>Stay near the edge of the gun range and open the distance when the enemy closes (slow / short-range foes).</summary>
        Kite,
        /// <summary>Close right in, ram when the Ram stunt is ready and a ram is fitted, keep firing at short range.</summary>
        Aggressive,
        /// <summary>Only fight ships that hit this ship; otherwise hold course (convoy escort).</summary>
        Defensive,
        /// <summary>Close to grappling reach and board with the Grappling stunt (US_HOOK, a grappling hook fitted), firing
        /// while closing in; the crew fights theirs and a beaten crew loses the ship. Without the stunt it fights at close range.</summary>
        Boarding,
    }

    /// <summary>The answer to pirates who demand silver (the bribe question box).</summary>
    public enum BribePolicy
    {
        /// <summary>Leave the box to the player; a route waits until it is answered.</summary>
        Ask,
        Fight,
        Pay,
        /// <summary>Pay when the demand is at most <see cref="SeaBattleSettings.MaxBribe"/>, fight otherwise.</summary>
        PayUpTo,
    }

    /// <summary>The rows of the 0.70 auto play's Recovery page (window/AutoRecover.ini sections).</summary>
    public enum SupplyKind
    {
        /// <summary>HP (HP1): medicine when HP falls below the cordon, at most once per interval.</summary>
        Hp,
        /// <summary>SP (MP1).</summary>
        Sp,
        /// <summary>Hull Durability (SHIP), at sea.</summary>
        Hull,
        /// <summary>Wounded Sailor (SAILOR), at sea.</summary>
        Sailors,
        /// <summary>HP FirstAid (HP2): first-aid medicine below a lower cordon, no interval.</summary>
        HpFirstAid,
        /// <summary>SP First Aid (MP2).</summary>
        SpFirstAid,
        /// <summary>Special State (BUFF): a stimulant every interval, no cordon.</summary>
        Special,
        /// <summary>Other (BUFF2): another item every interval, no cordon.</summary>
        Other,
    }

    /// <summary>One "use an item when X drops below N %" rule (potions, repair kits, sailor recruits).</summary>
    public sealed class SupplyRule
    {
        public SupplyKind Kind { get; set; }
        public bool On { get; set; } = true;
        public int BelowPercent { get; set; } = 50;
        /// <summary>Item keys (namelist ids, e.g. IDName00001234) tried in order; the host fills them from Drug.ini.</summary>
        public List<string> Items { get; set; } = new List<string>();
        /// <summary>"Medicine Selection": the item used first ("" = the first of <see cref="Items"/> the bag holds); when the
        /// bag has none of it the others of the list are tried, as the 0.70 auto play does with its Drug.ini list.</summary>
        public string Selected { get; set; } = "";
        /// <summary>"Time Interval (sec)": at most one use per this many seconds. First aid has none in 0.70 (used on every
        /// 1.2 s check below its cordon); Special State and Other are used once per interval with no cordon.</summary>
        public double CooldownSeconds { get; set; } = 3;

        /// <summary>First aid (HP2 / MP2) and the no-cordon rows (BUFF / BUFF2) as the 0.70 window lays them out.</summary>
        public static bool IsFirstAid(SupplyKind kind) => kind == SupplyKind.HpFirstAid || kind == SupplyKind.SpFirstAid;
        public static bool HasCordon(SupplyKind kind) => kind != SupplyKind.Special && kind != SupplyKind.Other;

        public SupplyRule() { }

        public SupplyRule(SupplyKind kind, int below, params string[] items)
        {
            Kind = kind;
            BelowPercent = below;
            Items.AddRange(items);
        }
    }

    /// <summary>Land auto farm (FarmBehaviour).</summary>
    public sealed class FarmSettings
    {
        /// <summary>Fight only monsters within this distance (m) of the spot where farming started.</summary>
        public float Radius { get; set; } = DefaultRadius;
        public const float DefaultRadius = 40f;
        /// <summary>The captain left the radius as it was: with its circle empty the farm then looks a little further (FarmBehaviour.Further).</summary>
        internal bool RadiusLeft => Math.Abs(Radius - DefaultRadius) < 0.01f;
        /// <summary>Highest monster level = own fighting level + this.</summary>
        public int LevelsAbove { get; set; } = 3;
        /// <summary>Lowest monster level = own fighting level - this; -1 = no lower limit.</summary>
        public int LevelsBelow { get; set; } = -1;
        public TargetPriority Priority { get; set; } = TargetPriority.Nearest;
        /// <summary>Leave monsters alone that another player stands next to (already fighting them).</summary>
        public bool SkipTaken { get; set; } = true;
        /// <summary>Do not pull a monster with this many or more others around it (they would join in).</summary>
        public bool AvoidGroups { get; set; }
        public int GroupSize { get; set; } = 3;
        public float GroupRadius { get; set; } = 7f;
        /// <summary>0.70 "Active Attack": look for monsters to fight. Off = only "Passive Attack" (fight what attacks you
        /// first), standing at the spot.</summary>
        public bool ActiveAttack { get; set; } = true;
        /// <summary>0.70 "Auto-Attack" (the lock under Active Attack): keep to one kind of monster, the one selected when
        /// the farm starts or else the first one attacked.</summary>
        public bool AttackLock { get; set; }
        /// <summary>Give up a target whose HP has not dropped for this many seconds (0.70 auto play: 60 s; 0 = never).</summary>
        public int GiveUpSeconds { get; set; } = 60;
        /// <summary>0.70 "Passive Attack": always fight back a monster that attacks, even outside the level window (unless
        /// fleeing).</summary>
        public bool FightBack { get; set; } = true;
        /// <summary>Use the weapon's strike stunts and Heal when SP allows.</summary>
        public bool UseStunts { get; set; } = true;
        /// <summary>Use the potions of the HP / SP supply rules.</summary>
        public bool UsePotions { get; set; } = true;
        /// <summary>Stand still between fights until HP is back to RestUntil % once it fell below RestBelow %.</summary>
        public bool Rest { get; set; } = true;
        public int RestBelow { get; set; } = 45;
        public int RestUntil { get; set; } = 90;
        /// <summary>Run away when HP falls below FleeBelow % (with potions in the bag only when FleeWithPotions).</summary>
        public bool Flee { get; set; } = true;
        public int FleeBelow { get; set; } = 25;
        public bool FleeWithPotions { get; set; }
        /// <summary>Pick up loot lying within the radius.</summary>
        public bool Loot { get; set; } = true;
        /// <summary>Stop when knocked out (the server sends the character to the hospital).</summary>
        public bool StopOnKnockOut { get; set; } = true;
        /// <summary>Stop after this many kills / minutes (0 = never).</summary>
        public int StopAfterKills { get; set; }
        public int StopAfterMinutes { get; set; }
    }

    /// <summary>Sea auto battle (SeaBattleBehaviour) and the pirates' bribe answer.</summary>
    public sealed class SeaBattleSettings
    {
        public SeaStrategy Strategy { get; set; } = SeaStrategy.Broadside;
        public TargetPriority Priority { get; set; } = TargetPriority.Nearest;
        /// <summary>Attack NPC ships up to this many levels above the own Sea Battle level.</summary>
        public int LevelsAbove { get; set; } = 5;
        /// <summary>Sail away from NPC ships more than this many levels above the own Sea Battle level when they come close.</summary>
        public bool AvoidStronger { get; set; } = true;
        public int AvoidAbove { get; set; } = 15;
        /// <summary>Look for prey within this distance (m) of the ship; 0 = only fight what attacks.</summary>
        public float HuntRadius { get; set; } = 300f;
        /// <summary>Break off and run when the hull / crew falls below these percentages.</summary>
        public int RetreatHull { get; set; } = 25;
        public int RetreatSailors { get; set; } = 20;
        /// <summary>Use the repair / sailor items of the Hull / Sailors supply rules.</summary>
        public bool UseRepairItems { get; set; } = true;
        /// <summary>Keep ships that board (Raiding ships, or after boarders came over) at long range, whatever the strategy
        /// (except Aggressive): a small crew loses every boarding fight.</summary>
        public bool AvoidBoarding { get; set; } = true;
        /// <summary>Ram with the Ram stunt (US_BUMP) when it is learned (Aggressive strategy).</summary>
        public bool Ram { get; set; } = true;
        /// <summary>Boarding strategy: only throw the grappling hooks while the own crew is at least this share (percent) of
        /// the crew the battle started with; below it the ship fights on with its guns.</summary>
        public int BoardMinCrew { get; set; } = 60;
        /// <summary>Grappling reach (m) the boarding strategy closes to (the server's PvpRules.GrappleReach is 25).</summary>
        public float BoardReach { get; set; } = 22f;
        public BribePolicy Bribe { get; set; } = BribePolicy.Ask;
        public int MaxBribe { get; set; } = 2000;
        /// <summary>Stop the battle mode after this many ships sunk (0 = never).</summary>
        public int StopAfterSinkings { get; set; }
    }

    /// <summary>Resource harvesting (HarvestBehaviour).</summary>
    public sealed class HarvestSettings
    {
        /// <summary>The district / fishing ground (resources.json node id) last chosen.</summary>
        public string Node { get; set; } = "";
        /// <summary>Store the harvest in the account's shared storage instead of the character's own warehouse.</summary>
        public bool SharedStorage { get; set; }
        /// <summary>Buy a tool at a shop when neither the bag nor the storage has one.</summary>
        public bool BuyTools { get; set; } = true;
        /// <summary>Go and store once this few bag slots are left.</summary>
        public int FreeSlots { get; set; } = 1;
        /// <summary>Go and store once this many harvested articles are carried (one kind of fish or ore stacks in a single
        /// slot, so the bag alone may never fill); 0 = only when the bag is full.</summary>
        public int StoreAt { get; set; } = 100;
        /// <summary>Go and store once the load reaches this share of the most carried at a run (percent; the server makes a
        /// character past 90 % walk); 0 = ignore the load.</summary>
        public int LoadPercent { get; set; } = 85;
        /// <summary>Stop after this many minutes (0 = until stopped).</summary>
        public int StopAfterMinutes { get; set; }
        /// <summary>Planting: the seed the farming script sows (namelist key, Crops070); "" = none chosen.</summary>
        public string Seed { get; set; } = "";
        /// <summary>Planting: most plants tended at once (the server's limit is 32).</summary>
        public int MostPlants { get; set; } = 32;
        /// <summary>Planting: pick the field's wild plants for seeds while the crops grow.</summary>
        public bool PickWildPlants { get; set; } = true;
    }

    /// <summary>The 0.70 auto play's Pick Up page (AutoRecover.ini LOAD, Exception0..3, COLLECTMODE, AUTOCOLLECT): which spoils
    /// are taken from the spoils window (view 25).</summary>
    public sealed class PickUpSettings
    {
        /// <summary>"Weight Warning Line": take nothing once the load reaches LoadLine (percent of the most carried; 0.70 used
        /// a load value). Treasure map pieces are taken all the same (Looting.Reason).</summary>
        public bool LoadCheck { get; set; }
        public int LoadLine { get; set; } = 90;
        /// <summary>"Loot Everything Except White Gear": leave equipment (ItemType 10) of QualityLevel 0 or 1.</summary>
        public bool SkipWhite { get; set; }
        /// <summary>"Loot Everything Except Green Gear": QualityLevel 2.</summary>
        public bool SkipGreen { get; set; }
        /// <summary>"Loot Everything Except Purple Gear": QualityLevel 3.</summary>
        public bool SkipPurple { get; set; }
        /// <summary>"Don't pick up the items that are heavy": leave anything with a weight (0.70: Weight above 0) but
        /// treasure map pieces.</summary>
        public bool SkipHeavy { get; set; }
        /// <summary>0.70 COLLECTMODE (safe mode, on by default, no control in the 0.70 window): leave equipment when the gear bag
        /// has 2 or fewer free slots and ItemType 12 goods when the article bag has 4 or fewer.</summary>
        public bool SafeMode { get; set; } = true;
        /// <summary>"Open Autoloot" outside the scripts: take the spoils of every kill while you play yourself (no script
        /// running). The farm script loots by its own "Pick up loot" switch with these filters.</summary>
        public bool Always { get; set; }
    }

    /// <summary>Everything the autopilot keeps per character (saved by the host as JSON, see SettingsJson).</summary>
    public sealed class AutopilotProfile
    {
        public FarmSettings Farm { get; set; } = new FarmSettings();
        public PickUpSettings PickUp { get; set; } = new PickUpSettings();
        /// <summary>"Open HP Auto-recovery" outside the scripts: the Recovery rules also run while you play yourself and
        /// during Harvest and trade routes (the farm and the sea battle use them by their own switches).</summary>
        public bool AutoRecover { get; set; }
        /// <summary>"Passive Attack" outside the scripts: fight back a monster that attacks you while no script runs (land
        /// only, as in 0.70).</summary>
        public bool PassiveAttack { get; set; }
        public HarvestSettings Harvest { get; set; } = new HarvestSettings();
        public SeaBattleSettings Sea { get; set; } = new SeaBattleSettings();
        public List<SupplyRule> Supplies { get; set; } = new List<SupplyRule>
        {
            new SupplyRule(SupplyKind.Hp, 50),
            new SupplyRule(SupplyKind.Sp, 30) { On = false },
            new SupplyRule(SupplyKind.Hull, 50),
            new SupplyRule(SupplyKind.Sailors, 50),
            new SupplyRule(SupplyKind.HpFirstAid, 25) { On = false, CooldownSeconds = 0 },
            new SupplyRule(SupplyKind.SpFirstAid, 15) { On = false, CooldownSeconds = 0 },
            new SupplyRule(SupplyKind.Special, 100) { On = false, CooldownSeconds = 600 },
            new SupplyRule(SupplyKind.Other, 100) { On = false, CooldownSeconds = 600 },
        };
        public List<TradeRoute> Routes { get; set; } = new List<TradeRoute>();
        /// <summary>Prices seen at markets: "port|goods" -> buy / sell price and when.</summary>
        public List<PriceNote> Prices { get; set; } = new List<PriceNote>();

        /// <summary>Brings saved routes to the six New World ports up to date (RouteStop.Upgrade). Prices noted for the six
        /// together say nothing about any one of them and go.</summary>
        public void Upgrade()
        {
            foreach (TradeRoute route in Routes)
                foreach (RouteStop stop in route.Stops) stop.Upgrade();
            Prices.RemoveAll(note => note.Port == Knowledge.WorldAtlas.NewWorldGroup);
        }

        public SupplyRule Rule(SupplyKind kind)
        {
            foreach (SupplyRule r in Supplies) if (r.Kind == kind) return r;
            var added = kind switch
            {
                SupplyKind.HpFirstAid => new SupplyRule(kind, 25) { On = false, CooldownSeconds = 0 },
                SupplyKind.SpFirstAid => new SupplyRule(kind, 15) { On = false, CooldownSeconds = 0 },
                SupplyKind.Special or SupplyKind.Other => new SupplyRule(kind, 100) { On = false, CooldownSeconds = 600 },
                _ => new SupplyRule(kind, 50) { On = false },
            };
            Supplies.Add(added);
            return added;
        }
    }
}
