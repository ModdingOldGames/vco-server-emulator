using System;
using System.Collections.Generic;
using System.Linq;
using OpenVCO.Bots.Behaviours;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;

namespace OpenVCO.Bots.Autopilot
{
    public enum AutopilotMode
    {
        Off,
        Farm,
        SeaBattle,
        TradeRoute,
        Harvest,
    }

    /// <summary>
    /// A script that can be paused and picked up again where it was (PlayerAutopilot.Pause / Resume): its settings, counts,
    /// spot and progress stay; Resume re-plans from wherever the player stands now (walks back to the farming spot, the
    /// field, the route's stop...). pausedSeconds is how long it was paused (time limits do not count it).
    /// </summary>
    public interface IResumable
    {
        void Resume(BotContext context, double pausedSeconds);
    }

    /// <summary>
    /// The player's own autopilot (OpenVCO feature): land auto farm, sea auto battle and trade routes run on the player's
    /// live client with the playerbot machinery (perception, navigation, errands). The host (the Unity client, or a test)
    /// calls <see cref="Tick"/> every frame after pumping the client; one mode runs at a time. Settings live in
    /// <see cref="Profile"/> (saved by the host with <see cref="SettingsJson"/>).
    /// </summary>
    public sealed class PlayerAutopilot : IDisposable
    {
        private readonly double _start;
        private double _last;
        private IBehaviour? _current;

        public PlayerAutopilot(GameClient client, WorldAtlas atlas, string? clientPath, Action<string>? log = null, int seed = 0, AutopilotProfile? profile = null)
        {
            Profile = profile ?? new AutopilotProfile();
            Profile.Upgrade();
            Context = new BotContext("autopilot", client, new Random(seed == 0 ? Environment.TickCount : seed), log ?? (_ => { }), atlas, clientPath) { HuntsPeopleShaped = true, SecondWeaponFrom = 10, KeepsApart = false };
            _start = GameClient.Now;
            Watch = new SeaWatch(client, () => Context.Time);
            Supplies = new Supplies();
            Prices = new PriceBook(Profile.Prices);
            Farm = new FarmBehaviour(Profile.Farm, () => Profile.Supplies, Supplies, () => Profile.PickUp);
            SeaBattle = new SeaBattleBehaviour(Profile.Sea, Watch, () => Profile.Supplies, Supplies);
            Route = new TradeRouteBehaviour(new SeaBattleBehaviour(Profile.Sea, Watch, () => Profile.Supplies, Supplies) { Escort = true }, Watch, Prices);
            Harvest = new HarvestBehaviour(Profile.Harvest);
            Planting = new PlantingBehaviour(Profile.Harvest, Storage);
            Helpers = new AutoPlayHelpers(Supplies);
        }

        /// <summary>The 0.70 auto play parts that run outside the scripts (recovery, autoloot, passive attack).</summary>
        public AutoPlayHelpers Helpers { get; }

        public HarvestBehaviour Harvest { get; private set; }
        /// <summary>The Harvest script for Planting (sows the chosen seed, tends and harvests the plants).</summary>
        public PlantingBehaviour Planting { get; private set; }
        /// <summary>The storage box as last seen open (the Harvest window counts the seeds kept there).</summary>
        public StorageMemory Storage { get; } = new StorageMemory();
        private bool Farming => Mode == AutopilotMode.Harvest && _current == Planting;

        public AutopilotProfile Profile { get; private set; }
        public BotContext Context { get; }
        public SeaWatch Watch { get; }
        public Supplies Supplies { get; }
        public PriceBook Prices { get; private set; }
        public FarmBehaviour Farm { get; private set; }
        public SeaBattleBehaviour SeaBattle { get; private set; }
        public TradeRouteBehaviour Route { get; private set; }

        public AutopilotMode Mode { get; private set; }
        /// <summary>One line for the HUD ("Fighting Wild Boar (82 % HP)").</summary>
        public string Status { get; private set; } = "";
        /// <summary>Why the last run ended (empty while running).</summary>
        public string LastEnd { get; private set; } = "";
        /// <summary>
        /// The script is paused (the player took the wheel, or the banner's Pause): <see cref="Mode"/> and the script's
        /// state stay, it does not tick; <see cref="Resume"/> carries on where it was.
        /// </summary>
        public bool Paused { get; private set; }
        /// <summary>Why the script was paused (empty while it runs).</summary>
        public string PauseReason { get; private set; } = "";
        private double _pausedAt;
        public event Action? Changed;

        /// <summary>Replaces the settings (a profile loaded for another character); stops what runs.</summary>
        public void UseProfile(AutopilotProfile profile)
        {
            Stop("");
            Profile = profile;
            Profile.Upgrade();
            Prices = new PriceBook(profile.Prices);
            Farm = new FarmBehaviour(profile.Farm, () => Profile.Supplies, Supplies, () => Profile.PickUp);
            SeaBattle = new SeaBattleBehaviour(profile.Sea, Watch, () => Profile.Supplies, Supplies);
            Route = new TradeRouteBehaviour(new SeaBattleBehaviour(profile.Sea, Watch, () => Profile.Supplies, Supplies) { Escort = true }, Watch, Prices);
            Harvest = new HarvestBehaviour(profile.Harvest);
            Planting = new PlantingBehaviour(profile.Harvest, Storage);
        }

        /// <summary>Harvests the district / fishing ground <paramref name="node"/> (resources.json id) until stopped.</summary>
        public bool StartHarvest(string node)
        {
            Profile.Harvest.Node = node;
            // an agricultural district is farmed, not just searched: rows, hoe, harvest (no seed chosen: the field's wild seeds)
            if (Context.Atlas.Nodes.FirstOrDefault(n => n.Id == node)?.Skill == Crops070.Skill) return StartPlanting("", node);
            return Begin(AutopilotMode.Harvest, Harvest);
        }

        /// <summary>
        /// Farms with <paramref name="seed"/> (namelist key): fetches seeds and a hoe, walks to the agricultural district
        /// <paramref name="node"/> (resources.json id; "" = the nearest where the seed grows), sows, tends and harvests.
        /// </summary>
        public bool StartPlanting(string seed, string node = "")
        {
            Profile.Harvest.Seed = seed;
            Profile.Harvest.Node = node;
            return Begin(AutopilotMode.Harvest, Planting);
        }

        public bool StartFarm() => Begin(AutopilotMode.Farm, Farm);

        public bool StartSeaBattle()
        {
            SeaBattle.Escort = false;
            return Begin(AutopilotMode.SeaBattle, SeaBattle);
        }

        /// <summary>Sails a route from its beginning or from a stop.</summary>
        public bool StartRoute(TradeRoute route, int stop = 0) => StartRoute(route, stop, false);

        /// <summary>Sails a route from a stop; with <paramref name="goOn"/> the stopped route goes on and keeps the rounds it has done.</summary>
        public bool StartRoute(TradeRoute route, int stop, bool goOn)
        {
            foreach (RouteStop saved in route.Stops) saved.Upgrade();
            List<string> problems = route.Check();
            if (problems.Count > 0)
            {
                LastEnd = problems[0];
                Status = LastEnd;
                Changed?.Invoke();
                return false;
            }
            Route.Load(route, stop, goOn);
            return Begin(AutopilotMode.TradeRoute, Route);
        }

        private bool Begin(AutopilotMode mode, IBehaviour behaviour)
        {
            Stop("");
            if (!Context.Client.World.InScene)
            {
                LastEnd = "Not in the world";
                return false;
            }
            Context.Time = GameClient.Now - _start;
            Mode = mode;
            _current = behaviour;
            LastEnd = "";
            Status = mode switch
            {
                AutopilotMode.Farm => "Auto farm on",
                AutopilotMode.SeaBattle => "Sea auto battle on",
                AutopilotMode.Harvest => behaviour == Planting ? "Farming on" : "Harvest on",
                _ => "Trade route on",
            };
            behaviour.Start(Context);
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Pauses the running script: it lets go of the wheel (stops walking, attacking, closes an errand's window) but keeps
        /// its mode, settings, spot and progress. False when nothing runs or it is paused already.
        /// </summary>
        public bool Pause(string why = "Paused")
        {
            if (Mode == AutopilotMode.Off || Paused) return false;
            if (_current != null)
            {
                try { _current.Stop(Context); }
                catch (Exception e) { Context.Log("pause: " + e.Message); }
            }
            Paused = true;
            PauseReason = why ?? "";
            _pausedAt = GameClient.Now - _start;
            Context.Log("autopilot paused: " + PauseReason);
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Carries on with the paused script from where the player stands now (IResumable.Resume re-plans: back to the farming
        /// spot, the resource, the route's stop). False when nothing is paused or the player is between scenes.
        /// </summary>
        public bool Resume()
        {
            if (!Paused || _current == null) return false;
            if (!Context.Client.World.InScene) return false;
            double now = GameClient.Now - _start;
            Context.Time = now;
            Paused = false;
            PauseReason = "";
            if (_current is IResumable resumable) resumable.Resume(Context, Math.Max(0, now - _pausedAt));
            else _current.Start(Context);
            Context.Log("autopilot resumed");
            Changed?.Invoke();
            return true;
        }

        public void Stop(string why = "Stopped")
        {
            if (_current != null)
            {
                try { _current.Stop(Context); }
                catch (Exception e) { Context.Log("stop: " + e.Message); }
            }
            _current = null;
            Paused = false;
            PauseReason = "";
            if (Mode != AutopilotMode.Off && why.Length > 0)
            {
                LastEnd = why;
                Status = why;
            }
            Mode = AutopilotMode.Off;
            Changed?.Invoke();
        }

        /// <summary>Advances the running mode (call every frame / tick after the client was pumped).</summary>
        public void Tick()
        {
            double now = GameClient.Now - _start;
            Context.DeltaTime = now - _last;
            Context.Time = now;
            _last = now;
            Context.TickCount++;
            Context.FlushChat();
            if (Context.Client.World.InScene) Storage.Watch(Context, false);
            if (Context.Client.World.InScene && Context.Client.World.Self != null)
            {
                // a paused script leaves the 0.70 helpers (recovery, autoloot, passive attack) as when no script runs
                try { Helpers.Tick(Context, Profile, Paused ? AutopilotMode.Off : Mode); }
                catch (Exception e) { Context.Log("auto play helpers: " + e.Message); }
            }
            if (_current == null || Paused) return;
            if (!Context.Client.World.InScene) return; // between scenes
            BehaviourResult result;
            try { result = _current.Tick(Context); }
            catch (Exception e)
            {
                Context.Log("autopilot error: " + e);
                Stop("Autopilot error: " + e.Message);
                return;
            }
            string status = Mode switch
            {
                AutopilotMode.Farm => Farm.Status,
                AutopilotMode.SeaBattle => SeaBattle.Status,
                AutopilotMode.Harvest => Farming ? Planting.Status : Harvest.Status,
                _ => Route.Status,
            };
            if (status.Length > 0 && status != Status)
            {
                Status = status;
                Changed?.Invoke();
            }
            if (result == BehaviourResult.Running) return;
            string end = Mode switch
            {
                AutopilotMode.Farm => Farm.EndReason,
                AutopilotMode.SeaBattle => SeaBattle.EndReason,
                AutopilotMode.Harvest => Farming ? Planting.EndReason : Harvest.EndReason,
                _ => Route.EndReason,
            };
            Stop(end.Length > 0 ? end : result == BehaviourResult.Done ? "Done" : "Stopped");
        }

        public void Dispose()
        {
            Stop("");
            Watch.Dispose();
        }
    }
}
