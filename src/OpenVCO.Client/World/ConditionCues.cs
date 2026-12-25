using System;
using System.Collections.Generic;

namespace OpenVCO.Client.World
{
    /// <summary>
    /// When a lasting state (a healing potion at work, poison, excitement) is heard and when its particles are drawn. The
    /// sound comes once, as the state begins or a further potion changes its value (server: HealCondition 1, 2, 1 ...); the
    /// particles go on calmly while it lasts. A state somebody already has when he comes into view (a login, a scene change, a
    /// player met on the way) is silent. Other people's sounds keep a distance in time, so a crowd is no chorus.
    /// </summary>
    public sealed class ConditionCues
    {
        /// <summary>Seconds after first sight in which states only arrive, without a sound.</summary>
        public const double Arrival = 1;

        /// <summary>Seconds between two bursts of particles of a lasting state [ours: no 0.70 program file starts these effects].</summary>
        public const double ParticleSeconds = 4;

        /// <summary>One potion that heals HP and SP changes two states: one sound.</summary>
        public const double SameDrink = 0.5;

        /// <summary>Seconds between two sounds of the same kind from other people.</summary>
        public const double OthersGap = 4;

        private sealed class Owner
        {
            public double Seen;
            public bool Alive;
            public readonly HashSet<string> Asked = new HashSet<string>();
            public readonly Dictionary<string, int> Values = new Dictionary<string, int>();
            public readonly Dictionary<string, double> Drawn = new Dictionary<string, double>();
            public readonly Dictionary<string, double> Heard = new Dictionary<string, double>();
        }

        private readonly Dictionary<long, Owner> _owners = new Dictionary<long, Owner>();
        private readonly Dictionary<string, double> _others = new Dictionary<string, double>();

        /// <summary>The object is in view this frame, with or without a state.</summary>
        public void See(long owner, double now) => Of(owner, now);

        private Owner Of(long owner, double now)
        {
            if (!_owners.TryGetValue(owner, out Owner? o)) _owners[owner] = o = new Owner { Seen = now };
            o.Alive = true;
            return o;
        }

        /// <summary>One state of one object, asked every frame while it lasts.</summary>
        /// <param name="owner">The object's appearance in the scene: a new one after a scene change.</param>
        /// <param name="own">The player himself.</param>
        /// <param name="state">The property, such as HealCondition.</param>
        /// <param name="effect">The effect it plays; HealCondition and FreshCondition share "heal".</param>
        public (bool Particles, bool Sound) Step(long owner, bool own, string state, string effect, int value, double now)
        {
            Owner o = Of(owner, now);
            o.Asked.Add(state);
            o.Values.TryGetValue(state, out int before);
            o.Values[state] = value;
            if (value == 0) return (false, false);
            bool begins = value != before;
            bool sound = begins && now - o.Seen >= Arrival && Since(o.Heard, effect, now) >= SameDrink
                && (own || Since(_others, effect, now) >= OthersGap);
            if (sound)
            {
                o.Heard[effect] = now;
                if (!own) _others[effect] = now;
            }
            bool particles = sound || Since(o.Drawn, effect, now) >= ParticleSeconds;
            if (particles) o.Drawn[effect] = now;
            return (particles, sound);
        }

        /// <summary>After a frame's steps: forgets the objects that are gone and the states not asked for.</summary>
        public void EndFrame()
        {
            foreach (long id in new List<long>(_owners.Keys))
                if (!_owners[id].Alive) _owners.Remove(id);
                else
                {
                    Owner o = _owners[id];
                    foreach (string state in new List<string>(o.Values.Keys)) if (!o.Asked.Contains(state)) o.Values.Remove(state);
                    o.Asked.Clear();
                    o.Alive = false;
                }
        }

        private static double Since(Dictionary<string, double> times, string key, double now)
            => times.TryGetValue(key, out double at) ? now - at : double.MaxValue;
    }
}
