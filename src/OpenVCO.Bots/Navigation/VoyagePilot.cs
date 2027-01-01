using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenVCO.Bots.Knowledge;
using OpenVCO.Bots.Perception;
using OpenVCO.Client;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Navigation
{
    /// <summary>A port the "Auto Navigate" feature can sail to: a port mark on a high-seas chart and the berth behind it.</summary>
    public sealed class PortDestination
    {
        /// <summary>Display name (the ocean link's name without "To "; the Unity client replaces it with the chart mark's text).</summary>
        public string Name { get; set; } = "";
        /// <summary>Chart region the port is listed under ("Mediterranean", "Northern Europe", ...).</summary>
        public string Region { get; set; } = "";
        /// <summary>The high-seas chart (1000001 west, 1000003 east) the port mark is on.</summary>
        public int OceanScene { get; set; }
        /// <summary>The port mark (the ocean link) on that chart.</summary>
        public float X { get; set; }
        public float Z { get; set; }
        /// <summary>The scene the ocean link leads to: the port's offshore scene (xx003) or an island.</summary>
        public int EntryScene { get; set; }
        /// <summary>Where the voyage ends: the berth (dock) scene of the port.</summary>
        public int DockScene { get; set; }
        /// <summary>The docker of the berth (the NPC offering "Sail"); the voyage stops beside him. Null: arrival on entry.</summary>
        public float? DockX { get; set; }
        public float? DockZ { get; set; }
        /// <summary>Name of the NPC the voyage stops beside ("Docker").</summary>
        public string DockerName { get; set; } = "";
        /// <summary>No port but a point of a chart (<see cref="SeaChart.PointAt"/>): the voyage ends there at sea.</summary>
        public bool IsPoint { get; set; }

        public override string ToString() => $"{Name} ({Region}, berth {DockScene})";
    }

    /// <summary>
    /// The ports of the high-seas charts, from the atlas: every ocean link to a non-ocean scene is a port mark (the content
    /// pipeline makes one per chart mark, ContentGen "world map mark"), its berth is the dock its offshore scene lands at.
    /// </summary>
    public static class PortDirectory
    {
        /// <summary>The high seas: the world maps 1000001 (west), 1000002 (birthplace sea) and 1000003 (east).</summary>
        public static bool IsHighSeas(int scene) => scene >= 1000001 && scene <= 1000003;

        /// <summary>The storm scene a ship is taken into (server SeaWorld.Storms) and the storm's cloud on the world map.</summary>
        public const int StormScene = 1900003;
        public const int StormCloud = 4000259;

        /// <summary>How far from the docker the voyage ends (metres, towards the berth's arrival point).</summary>
        public const float DockerStandOff = 2.5f;

        public static List<PortDestination> Build(WorldAtlas atlas)
        {
            var list = new List<PortDestination>();
            var seen = new HashSet<int>();
            foreach (AtlasLink link in atlas.Links.Where(l => IsHighSeas(l.Scene)).OrderBy(l => l.Scene).ThenBy(l => l.Name, StringComparer.Ordinal))
            {
                if (link.TargetScene <= 0 || atlas.KindOf(link.TargetScene) == SceneKind.Ocean) continue;
                int dock = DockOf(atlas, link.TargetScene);
                if (!seen.Add(dock)) continue;
                string name = link.Name.StartsWith("To ", StringComparison.Ordinal) ? link.Name.Substring(3) : link.Name;
                var port = new PortDestination
                {
                    Name = name.Length > 0 ? name : atlas.NameOf(dock),
                    Region = RegionOf(link.Scene, link.X, link.Z),
                    OceanScene = link.Scene,
                    X = link.X,
                    Z = link.Z,
                    EntryScene = link.TargetScene,
                    DockScene = dock,
                };
                // the Docker (the berth's sailing NPC; the Shipyard Boss offers "Sail" too), else whoever offers it
                List<AtlasNpc> sailing = atlas.NpcsIn(dock).Where(npc => npc.Options.Contains("Sail")).ToList();
                AtlasNpc? docker = sailing.FirstOrDefault(npc => npc.Name.IndexOf("Docker", StringComparison.OrdinalIgnoreCase) >= 0) ?? sailing.FirstOrDefault();
                if (docker != null)
                {
                    // stop beside him, a step towards the berth's arrival point, not on his spot
                    float dx = 0f, dz = 0f;
                    if (atlas.Scenes.TryGetValue(dock, out AtlasScene? scene))
                    {
                        dx = scene.SpawnX - docker.X;
                        dz = scene.SpawnZ - docker.Z;
                    }
                    float length = (float)Math.Sqrt(dx * dx + dz * dz);
                    if (length < 0.5f) { dx = 1f; dz = 0f; length = 1f; }
                    float step = Math.Min(DockerStandOff, length);
                    port.DockX = docker.X + dx / length * step;
                    port.DockZ = docker.Z + dz / length * step;
                    port.DockerName = docker.Name;
                }
                list.Add(port);
            }
            return list;
        }

        /// <summary>The berth behind an ocean link's target: an offshore scene's landing (the port's dock scene xx002 first),
        /// any other scene as it is.</summary>
        public static int DockOf(WorldAtlas atlas, int entry)
        {
            if (!WorldAtlas.IsSeaKind(atlas.KindOf(entry))) return entry;
            int best = 0;
            foreach (AtlasLink link in atlas.LinksFrom(entry))
            {
                int target = link.TargetScene;
                if (target <= 0 || WorldAtlas.IsSeaKind(atlas.KindOf(target))) continue;
                if (target == WorldAtlas.PortOf(entry) * 1000 + 2) return target;
                if (best == 0 || atlas.KindOf(target) == SceneKind.Dock) best = target;
            }
            return best != 0 ? best : entry;
        }

        /// <summary>Chart regions by position (derived from the 0.70 chart marks; a listing aid, not game data).</summary>
        public static string RegionOf(int oceanScene, float x, float z)
        {
            if (oceanScene == 1000002) return "Birthplace";
            if (oceanScene == 1000003)
            {
                if (x > -900f) return "East Africa & Arabia";
                if (x > -1300f) return "India";
                if (x <= -2500f) return "Pacific America";
                return z > 100f ? "East Indies" : "East Asia";
            }
            if (x > 900f) return "New World";
            if (z > 0f) return "West Africa";
            if (z < -500f) return "Northern Europe";
            if (x >= 180f) return "Atlantic";
            return "Mediterranean";
        }

        /// <summary>
        /// Rough sailing distance from a position to the port's berth along the atlas route: straight legs between the links
        /// (ocean legs and the others reported apart, as ships sail the high seas slower). Negative when no route is known.
        /// </summary>
        public static float SailingDistance(WorldAtlas atlas, int fromScene, float x, float z, PortDestination port, out float oceanPart)
        {
            oceanPart = 0f;
            List<RouteStep>? route = atlas.Route(fromScene, port.DockScene);
            if (route == null) return -1f;
            float other = 0f;
            float px = x, pz = z;
            foreach (RouteStep step in route)
            {
                AtlasLink? link = step.Link;
                if (link == null)
                {
                    float last = port.DockX != null && port.DockZ != null ? Distance(px, pz, port.DockX.Value, port.DockZ.Value) : 0f;
                    if (atlas.KindOf(step.Scene) == SceneKind.Ocean) oceanPart += last;
                    else other += last;
                    break;
                }
                float leg = Distance(px, pz, link.X, link.Z);
                if (atlas.KindOf(step.Scene) == SceneKind.Ocean) oceanPart += leg;
                else other += leg;
                px = link.TargetX;
                pz = link.TargetZ;
                if (Math.Abs(px) < 0.01f && Math.Abs(pz) < 0.01f)
                {
                    // no arrival point in the data: ships come in by the way back (an offshore scene's "To the high
                    // seas"), else at the scene's spawn
                    AtlasLink? back = atlas.LinksFrom(link.TargetScene).FirstOrDefault(l => l.TargetScene == step.Scene);
                    if (back != null)
                    {
                        px = back.X;
                        pz = back.Z;
                    }
                    else if (atlas.Scenes.TryGetValue(link.TargetScene, out AtlasScene? scene))
                    {
                        px = scene.SpawnX;
                        pz = scene.SpawnZ;
                    }
                }
            }
            return oceanPart + other;
        }

        private static float Distance(float ax, float az, float bx, float bz)
            => (float)Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
    }

    public enum VoyageState
    {
        Idle,
        Sailing,
        /// <summary>Stopped by an encounter, a hit, the player, provisions, damage or a failure; stays stopped until Resume or Cancel.</summary>
        Stopped,
        Arrived,
    }

    public enum VoyageStop
    {
        None,
        /// <summary>Pirates, a navy patrol, a hunter turning on the ship, a ram, boarders, the bribe box.</summary>
        Encounter,
        /// <summary>The hull lost points (cannon fire or any other hit).</summary>
        UnderFire,
        /// <summary>The player steered or clicked in the world.</summary>
        Manual,
        Provisions,
        Damage,
        /// <summary>The route could not be followed (a scene change failed, no way found).</summary>
        Failed,
        Sunk,
        Cancelled,
        /// <summary>Caught in a storm: the voyage waits until the ship is out of it.</summary>
        Storm,
    }

    /// <summary>
    /// "Auto Navigate": sails the own ship to a port's berth over the atlas route (the playerbot <see cref="Navigator"/>: the
    /// sea mask inside a scene, the scene links and the landing between scenes) and stops beside the docker. Safety first:
    /// any encounter (SeaEvent Ambush / Fight / Aggro / Engaged / Rammed / Boarded / BattleMoved, the pirates' bribe box or
    /// any other question box, the English sea alert lines), a hull hit, a click of the player's own, running low on
    /// provisions, heavy damage or a failed scene change stops the voyage at once, and it stays stopped: only
    /// <see cref="Resume"/> (the player's choice) sails on. Call <see cref="Update"/> every frame / tick.
    /// </summary>
    public sealed class VoyagePilot : IDisposable
    {
        private static readonly string[] EncounterEvents = { "Ambush", "Fight", "Aggro", "Engaged", "Rammed", "Boarded", "BattleMoved" };
        private static readonly string[] EncounterLines =
        {
            "Pirates!", "A navy patrol has found you", "turns toward you and runs out her guns", "engages you", "The battle moves to",
            "rams your ship", "board your ship",
        };
        private static readonly string[] ProvisionLines = { "has no provisions left", "run out of provisions" };

        private readonly GameClient _client;
        private readonly BotPerception _see;
        private readonly Navigator _nav;
        private readonly Action<string> _log;
        private int _lastHull = -1;
        private int _lastSupplySum = -1;
        private int _lastSupplyDays = -1;

        public VoyagePilot(GameClient client, BotPerception perception, Navigator navigator, Action<string>? log = null)
        {
            _client = client;
            _see = perception;
            _nav = navigator;
            _log = log ?? (_ => { });
            _client.ScriptReceived += OnScript;
            _client.SystemMessageReceived += OnSystem;
        }

        /// <summary>Hull percentage below which the voyage stops (and will not start).</summary>
        public int DamageStopPercent { get; set; } = 30;
        /// <summary>Provisions for this many days or fewer stop the voyage when the count drops to it.</summary>
        public int LowProvisionDays { get; set; } = 1;

        public VoyageState State { get; private set; } = VoyageState.Idle;
        public VoyageStop StopKind { get; private set; } = VoyageStop.None;
        /// <summary>Why the voyage stopped, ended or was refused (player-facing).</summary>
        public string Reason { get; private set; } = "";
        /// <summary>A warning given when the voyage started (low provisions), else empty.</summary>
        public string Warning { get; private set; } = "";
        public PortDestination? Destination { get; private set; }
        public double StartedAt { get; private set; }
        public double StoppedAt { get; private set; }
        public int Stops { get; private set; }
        public Navigator Navigator => _nav;

        /// <summary>Raised on every state change (start, stop, resume, arrival, cancel).</summary>
        public event Action<VoyagePilot>? Changed;

        public bool CanResume => State == VoyageState.Stopped && Destination != null && StopKind != VoyageStop.Sunk;

        public bool Start(PortDestination destination)
        {
            if (State == VoyageState.Sailing) _nav.Stop();
            Destination = destination;
            if (!Ready(out string why))
            {
                State = VoyageState.Idle;
                StopKind = VoyageStop.None;
                Reason = why;
                Destination = null;
                Changed?.Invoke(this);
                return false;
            }
            Warning = ProvisionsLow(out int days) ? $"Provisions for {days} day(s) only: buy more from a Docker." : "";
            Stops = 0;
            Begin("Auto Navigate to " + destination.Name);
            return true;
        }

        /// <summary>Sails on after a stop (the player's choice; nothing resumes by itself).</summary>
        public bool Resume()
        {
            if (!CanResume) return false;
            if (!Ready(out string why))
            {
                Reason = why;
                Changed?.Invoke(this);
                return false;
            }
            Begin("Auto Navigate to " + Destination!.Name + " resumed");
            return true;
        }

        public void Cancel(string why = "Auto Navigate cancelled")
        {
            if (State == VoyageState.Idle && StopKind == VoyageStop.Cancelled) return;
            if (State == VoyageState.Sailing) _nav.Stop();
            State = VoyageState.Idle;
            StopKind = VoyageStop.Cancelled;
            Reason = why;
            Destination = null;
            _log(why);
            Changed?.Invoke(this);
        }

        /// <summary>Stops the voyage now (the ship stops too); it stays stopped until <see cref="Resume"/>.</summary>
        public void Interrupt(VoyageStop kind, string why)
        {
            if (State != VoyageState.Sailing) return;
            _nav.Stop();
            State = VoyageState.Stopped;
            StopKind = kind;
            Reason = why;
            StoppedAt = _see.Now;
            Stops++;
            _log($"stopped ({kind}): {why}");
            Changed?.Invoke(this);
        }

        public void Update()
        {
            if (State != VoyageState.Sailing || Destination == null) return;
            Entity self = _see.Self;
            if (self.Int("Dead") != 0)
            {
                Interrupt(VoyageStop.Sunk, "Your ship sank: Auto Navigate ended.");
                return;
            }
            if (_see.SceneId == PortDirectory.StormScene)
            {
                Interrupt(VoyageStop.Storm, "Caught in a storm: Auto Navigate stopped. Your ship lies at anchor; resume once you are out.");
                _lastHull = -1;
                return;
            }
            if (_see.AtSea)
            {
                int hull = Hull(self);
                if (_lastHull >= 0 && hull < _lastHull)
                {
                    Interrupt(VoyageStop.UnderFire, "Your ship was hit: Auto Navigate stopped.");
                    return;
                }
                _lastHull = hull;
                int percent = HullPercent(self);
                if (percent < DamageStopPercent)
                {
                    Interrupt(VoyageStop.Damage, $"Hull at {percent} %: Auto Navigate stopped. Repair the ship.");
                    return;
                }
                int sum = self.Int("SupplySum", -1), days = self.Int("SupplyDay", -1);
                bool ranOut = sum == 0 && _lastSupplySum > 0;
                bool low = days >= 0 && days <= LowProvisionDays && _lastSupplyDays > LowProvisionDays;
                _lastSupplySum = sum;
                _lastSupplyDays = days;
                if (ranOut || low)
                {
                    Interrupt(VoyageStop.Provisions, ranOut ? "Provisions have run out: Auto Navigate stopped." : $"Provisions for {Math.Max(0, days)} day(s) left: Auto Navigate stopped.");
                    return;
                }
            }
            else _lastHull = -1;

            NavStatus status;
            try { status = _nav.Update(); }
            catch (Exception exception)
            {
                Interrupt(VoyageStop.Failed, "Auto Navigate failed: " + exception.Message);
                return;
            }
            if (!_nav.Travelling && _nav.TravelStatus == NavStatus.Failed)
            {
                Interrupt(VoyageStop.Failed, "Auto Navigate stopped: " + _nav.LastFailure);
                return;
            }
            if (_nav.Travelling) return;
            if (_see.SceneId == Destination.DockScene && (status == NavStatus.Arrived || _nav.TravelStatus == NavStatus.Arrived || status == NavStatus.Idle))
            {
                State = VoyageState.Arrived;
                StopKind = VoyageStop.None;
                Reason = Destination.IsPoint ? $"Arrived at {Destination.Name}" : $"Arrived in {Destination.Name}";
                _log(Reason);
                Changed?.Invoke(this);
                return;
            }
            if (status == NavStatus.Failed) Interrupt(VoyageStop.Failed, "Auto Navigate stopped: " + _nav.LastFailure);
        }

        public void Dispose()
        {
            _client.ScriptReceived -= OnScript;
            _client.SystemMessageReceived -= OnSystem;
        }

        // ---- helpers ------------------------------------------------------------------------------------------------------

        private bool Ready(out string why)
        {
            why = "";
            Entity self = _see.Self;
            if (_see.SceneId == PortDirectory.StormScene)
            {
                why = "Auto Navigate waits until your ship is out of the storm.";
                return false;
            }
            if (!_see.AtSea && _see.SceneId != Destination!.DockScene)
            {
                why = "Auto Navigate works only at sea.";
                return false;
            }
            if (self.Int("Dead") != 0 || _see.ShipWrecked)
            {
                why = "The ship is a wreck: Auto Navigate cannot sail.";
                return false;
            }
            if (_see.AtSea && HullPercent(self) < DamageStopPercent)
            {
                why = $"Hull at {HullPercent(self)} %: repair the ship before Auto Navigate.";
                return false;
            }
            if (_see.SceneId != Destination!.DockScene && _see.Atlas.Route(_see.SceneId, Destination.DockScene) == null)
            {
                why = "No known route to " + Destination.Name + ".";
                return false;
            }
            return true;
        }

        private void Begin(string what)
        {
            PortDestination d = Destination!;
            _nav.Stop();
            _nav.TravelTo(d.DockScene, d.DockX, d.DockZ);
            State = VoyageState.Sailing;
            StopKind = VoyageStop.None;
            Reason = what;
            StartedAt = _see.Now;
            _lastHull = _see.AtSea ? Hull(_see.Self) : -1;
            _lastSupplySum = _see.Self.Int("SupplySum", -1);
            _lastSupplyDays = _see.Self.Int("SupplyDay", -1);
            _log(what + (Warning.Length > 0 ? " (" + Warning + ")" : ""));
            Changed?.Invoke(this);
        }

        private bool ProvisionsLow(out int days)
        {
            days = _see.Self.Int("SupplyDay", -1);
            return days >= 0 && days <= LowProvisionDays;
        }

        private static int Hull(Entity self) => self.Properties.ContainsKey("S/HP") ? self.Int("S/HP") : self.Int("RatioShipHP", 100);

        private static int HullPercent(Entity self)
        {
            int max = self.Int("S/MaxHP", 0);
            return max > 0 && self.Properties.ContainsKey("S/HP") ? (int)Math.Round(100.0 * self.Int("S/HP") / max) : self.Int("RatioShipHP", 100);
        }

        private void OnScript(ScriptMessage message)
        {
            if (State != VoyageState.Sailing) return;
            string command = message.Command;
            if (command == "ShowQBox" || command == "QBox")
            {
                Interrupt(VoyageStop.Encounter, "A question needs your answer: Auto Navigate stopped.");
                return;
            }
            if (command != "SeaEvent") return;
            string[] words = (message.Text ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length < 2) return;
            string kind = ScriptText.Untoken(words[1]);
            if (Array.IndexOf(EncounterEvents, kind) < 0) return;
            string why = kind switch
            {
                "Ambush" => "Pirates sighted",
                "Aggro" => "A hostile ship turns on you",
                "Rammed" => "Your ship was rammed",
                "Boarded" => "Boarders on deck",
                "BattleMoved" => "The battle moved offshore",
                _ => "Sea battle",
            };
            Interrupt(VoyageStop.Encounter, why + ": Auto Navigate stopped.");
        }

        private void OnSystem(SystemTextMessage message)
        {
            string text = _client.Notice(message.Text);
            if (State == VoyageState.Stopped && StopKind == VoyageStop.Encounter && _see.Now - StoppedAt < 3
                && EncounterLines.Any(line => text.IndexOf(line, StringComparison.Ordinal) >= 0) && Reason.StartsWith("Pirates sighted", StringComparison.Ordinal))
            {
                // the line names the pirates (or the navy); it arrives with the SeaEvent
                Reason = Shorten(text) + " Auto Navigate stopped.";
                Changed?.Invoke(this);
                return;
            }
            if (State != VoyageState.Sailing) return;
            if (EncounterLines.Any(line => text.IndexOf(line, StringComparison.Ordinal) >= 0))
                Interrupt(VoyageStop.Encounter, Shorten(text) + " Auto Navigate stopped.");
            else if (ProvisionLines.Any(line => text.IndexOf(line, StringComparison.Ordinal) >= 0))
                Interrupt(VoyageStop.Provisions, "Provisions have run out: Auto Navigate stopped.");
        }

        private static string Shorten(string text)
        {
            int cut = text.IndexOfAny(new[] { '.', '!' }, Math.Min(text.Length, 10));
            return cut > 0 && cut < text.Length - 1 ? text.Substring(0, cut + 1) : text;
        }

        /// <summary>"12 min" / "45 s" for an ETA in seconds.</summary>
        public static string Eta(double seconds)
        {
            if (seconds < 0 || double.IsNaN(seconds) || double.IsInfinity(seconds)) return "?";
            if (seconds < 60) return ((int)Math.Ceiling(seconds)).ToString(CultureInfo.InvariantCulture) + " s";
            return ((int)Math.Ceiling(seconds / 60.0)).ToString(CultureInfo.InvariantCulture) + " min";
        }
    }
}
