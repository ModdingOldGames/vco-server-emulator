using System;
using System.Collections.Generic;
using System.Globalization;
using OpenVCO.Protocol;

namespace OpenVCO.Client.World
{
    public enum EntityCategory
    {
        Self,
        Player,
        /// <summary>Land NPC (people you talk to).</summary>
        Npc,
        /// <summary>
        /// Land creature you fight. The protocol sends monsters with the same object kind as NPCs; the client tells them apart by
        /// model family (33xxxxx creature models vs 32xxxxx people), see <see cref="Entity.IsMonsterModel"/>.
        /// </summary>
        Monster,
        Ship,
        Door,
        Goods,
        Other,
    }

    /// <summary>A scene object as the client knows it. Positions are on the ground plane (x, z) with height y.</summary>
    public sealed class Entity
    {
        internal Entity(int id) => Id = id;

        public int Id { get; }

        public ObjectKind Kind { get; internal set; }

        public int Model { get; internal set; }

        public Dictionary<string, object> Properties { get; } = new Dictionary<string, object>();

        /// <summary>The 0.70 name: for an NPC the key the services are known by ("Skill Tutor"). Show &lt;see cref="Shown"/&gt;.</summary>
        public string Name => Text("Name");

        /// <summary>An NPC's personal name ("Nico", server property PersonalName; docs/npc-names.md); "" = none.</summary>
        public string PersonalName => Text("PersonalName");

        /// <summary>An NPC's title, shown under the personal name ("Skill Tutor", server property NpcTitle); "" = none.</summary>
        public string NpcTitle => Text("NpcTitle");

        /// <summary>The name to show: an NPC's personal name, else &lt;see cref="Name"/&gt;.</summary>
        public string Shown => PersonalName.Trim().Length > 0 ? PersonalName.Trim() : Name;

        /// <summary>One line: "Nico, Skill Tutor" (the shown name alone without a title).</summary>
        public string Label => NpcTitle.Trim().Length > 0 && !string.Equals(NpcTitle.Trim(), Shown, StringComparison.OrdinalIgnoreCase) ? Shown + ", " + NpcTitle.Trim() : Shown;

        public bool Visible { get; internal set; }

        public EntityCategory Category
        {
            get
            {
                if (Id == ProtocolConstants.SelfObjectId) return EntityCategory.Self;
                EntityCategory category = CategoryOf(Kind);
                // a pet (PetLevel, docs/pets.md) wears a creature model but is nobody's prey: it stays an NPC
                return category == EntityCategory.Npc && IsMonsterModel(Model) && !Properties.ContainsKey("PetLevel") ? EntityCategory.Monster : category;
            }
        }

        /// <summary>SelectState of whoever may be fought (the server's word: ClientSession.HostileSelectState). An own sailor on a boarding deck has 28,
        /// the people of the towns 23.</summary>
        public const int HostileSelectState = 1;

        /// <summary>
        /// A monster to fight, by the server's word (SelectState 1) and not by its look: many monsters wear people's models (the tigers and
        /// cavemen of Madagascar, the skeletons of Crete, Vikings, pirates ashore), so <see cref="Category"/>, which goes by the model and tells how a
        /// figure is drawn, calls them people. Never a city guard, a pet or one of the own sailors. It says nothing about who begins the fight.
        /// </summary>
        public bool IsFoe
        {
            get
            {
                if (Kind != ObjectKind.Npc || Id == ProtocolConstants.SelfObjectId || IsGuardPost(Id) || Properties.ContainsKey("PetLevel")) return false;
                // an older server without the sign: by the model
                return Properties.ContainsKey("SelectState") ? Int("SelectState") == HostileSelectState : Category == EntityCategory.Monster;
            }
        }

        /// <summary>The guards' own numbers: from 895000 on come the enemies of our rooms (RoomCatalog.FirstEnemy), who are fought.</summary>
        private static bool IsGuardPost(int id) => id >= 890_000 && id < 895_000;

        /// <summary>A city guard of the server (vco-server-emulator CityGuards: object ids 890000 up; from 897000 on they are the
        /// people of our own rooms and of the companies, RoomCatalog.FirstPerson). It wears a people model
        /// and so counts as an NPC here; an honest captain talks to it, a marked one fights it.</summary>
        public bool IsCityGuard => IsCityGuardId(Id);

        public static bool IsCityGuardId(int id) => id >= 890_000 && id < 897_000;

        /// <summary>Heuristic: creature models are numbered 33xxxxx (people 32xxxxx, player roles 30xxxxx); our own wild ones
        /// 4998901 to 4998999 (VoyageCentury.Core OwnAnimals), without 4998903, the macaque, who is only looked at: no target for anybody.</summary>
        public static bool IsMonsterModel(int model) => model / 100000 == 33 || (model >= 4998901 && model <= 4998999 && model != 4998903);

        /// <summary>Position at <see cref="MoveStartTime"/>.</summary>
        public float X { get; internal set; }
        public float Y { get; internal set; }
        public float Z { get; internal set; }

        public float DestX { get; internal set; }
        public float DestZ { get; internal set; }

        /// <summary>Units per second (the wire carries speed * 100).</summary>
        public float Speed { get; internal set; }

        /// <summary>Heading in the client's u16 units.</summary>
        public int Heading { get; internal set; }

        /// <summary>Heading at &lt;see cref="MoveStartTime"/&gt; (the 0x2a's first heading; tenths of a degree).</summary>
        public int Orient { get; internal set; }

        /// <summary>Signed TURN of the last placement: tenths of a degree per second, negative when the bow swings to port;
        /// 0 on a straight leg (the original client then keeps its last rate and rights the ship).</summary>
        public int Turn { get; internal set; }

        /// <summary>The last non-zero |TURN| (the original client's rate of turn, kept over straight legs).</summary>
        public int TurnRate { get; internal set; }

        /// <summary>Animation/action id sent with the last placement (14 run, 12 walk, 0 idle/sail).</summary>
        public int Action { get; internal set; }

        public double MoveStartTime { get; internal set; }

        /// <summary>A full-size ship's movement as one unbroken track (null for everything else and on the world map).</summary>
        public ShipTrack? Track { get; internal set; }

        /// <summary>Number of placement updates received (spawn included).</summary>
        public int MoveCount { get; internal set; }

        public bool IsMoving(double now) => Speed > 0 && DistanceLeft(now) > 0.01f;

        /// <summary>Extrapolated (x, z) at clock time now, assuming a straight line at constant speed.</summary>
        public (float X, float Z) PositionAt(double now)
        {
            float dx = DestX - X, dz = DestZ - Z;
            float distance = MathF.Sqrt(dx * dx + dz * dz);
            if (distance < 1e-4f || Speed <= 0) return (Speed <= 0 ? X : DestX, Speed <= 0 ? Z : DestZ);
            float travelled = (float)Math.Max(0, now - MoveStartTime) * Speed;
            if (travelled >= distance) return (DestX, DestZ);
            float t = travelled / distance;
            return (X + dx * t, Z + dz * t);
        }

        public float DistanceLeft(double now)
        {
            (float x, float z) = PositionAt(now);
            float dx = DestX - x, dz = DestZ - z;
            return MathF.Sqrt(dx * dx + dz * dz);
        }

        public int Int(string name, int fallback = 0)
            => Properties.TryGetValue(name, out object? value) ? Convert.ToInt32(value, CultureInfo.InvariantCulture) : fallback;

        public string Text(string name, string fallback = "")
            => Properties.TryGetValue(name, out object? value) ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? fallback : fallback;

        public override string ToString() => $"#{Id} {Category} '{Name}' model {Model} at ({X:F1}, {Z:F1})";

        public static EntityCategory CategoryOf(ObjectKind kind)
        {
            switch (kind)
            {
                case ObjectKind.Self:
                case ObjectKind.SeaSelf:
                case ObjectKind.OceanSelf:
                    return EntityCategory.Self;
                case ObjectKind.Player:
                    return EntityCategory.Player;
                case ObjectKind.Npc:
                    return EntityCategory.Npc;
                case ObjectKind.SeaPlayer:
                case ObjectKind.SeaNpc:
                case ObjectKind.OceanPlayer:
                case ObjectKind.OceanNpc:
                    return EntityCategory.Ship;
                case ObjectKind.Door:
                    return EntityCategory.Door;
                case ObjectKind.Goods:
                    return EntityCategory.Goods;
                default:
                    return EntityCategory.Other;
            }
        }
    }
}
