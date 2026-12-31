using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenVCO.Bots.Behaviours
{
    public enum BehaviourResult
    {
        Running,
        Done,
        Failed,
    }

    /// <summary>
    /// One thing a bot can decide to do for a while (grind, trade, rest...). <see cref="Score"/> says how much the bot wants
    /// it right now (0..1, before the persona weight); the brain runs the best one until it ends or something else becomes
    /// clearly more desirable.
    /// </summary>
    public interface IBehaviour
    {
        string Name { get; }
        double Score(BotContext context);
        void Start(BotContext context);
        BehaviourResult Tick(BotContext context);
        void Stop(BotContext context);
    }

    /// <summary>Always-on reaction that runs every tick before the chosen behaviour (answer whispers, accept invites...).</summary>
    public interface IReflex
    {
        void Tick(BotContext context);
    }

    /// <summary>Base class with no-op Start/Stop and the bot's own name.</summary>
    public abstract class Behaviour : IBehaviour
    {
        public virtual string Name => GetType().Name.Replace("Behaviour", "");
        public abstract double Score(BotContext context);
        public virtual void Start(BotContext context) { }
        public abstract BehaviourResult Tick(BotContext context);
        public virtual void Stop(BotContext context) { }
        public override string ToString() => Name;
    }

    /// <summary>
    /// Utility-AI brain: reflexes every tick, then every <see cref="DecideInterval"/> seconds it scores all behaviours
    /// (score x persona weight) and switches when another one beats the current by <see cref="Hysteresis"/>. A behaviour that
    /// ends rests for <see cref="DoneCooldown"/> (or <see cref="FailedCooldown"/>) seconds before it can be picked again.
    /// </summary>
    public sealed class UtilityBrain : IBotBrain
    {
        private readonly List<(IBehaviour Behaviour, double Weight)> _behaviours = new List<(IBehaviour, double)>();
        private readonly List<IReflex> _reflexes = new List<IReflex>();
        private readonly Dictionary<IBehaviour, double> _cooldownUntil = new Dictionary<IBehaviour, double>();
        private double _nextDecision;
        private double _currentScore;

        public UtilityBrain Add(IBehaviour behaviour, double weight = 1.0)
        {
            if (weight > 0) _behaviours.Add((behaviour, weight));
            return this;
        }

        public UtilityBrain Add(IReflex reflex)
        {
            _reflexes.Add(reflex);
            return this;
        }

        public IReadOnlyList<(IBehaviour Behaviour, double Weight)> Behaviours => _behaviours;
        public IReadOnlyList<IReflex> Reflexes => _reflexes;
        public IBehaviour? Current { get; private set; }
        public double DecideInterval { get; set; } = 1.0;
        public double Hysteresis { get; set; } = 0.15;
        public double DoneCooldown { get; set; } = 3.0;
        public double FailedCooldown { get; set; } = 20.0;

        /// <summary>Refused sailings in a row, ashore all the while, after which the behaviour that asks for them is given up.</summary>
        public int MaxSailRefusals { get; set; } = 4;
        private int _sailRefusalsSeen;

        private readonly Dictionary<IBehaviour, int> _failedInRow = new Dictionary<IBehaviour, int>();

        /// <summary>Failed endings per behaviour name (diagnostics).</summary>
        public Dictionary<string, int> Failures { get; } = new Dictionary<string, int>();

        /// <summary>Seconds spent in each behaviour.</summary>
        public Dictionary<string, double> TimeIn { get; } = new Dictionary<string, double>();

        /// <summary>Behaviour switches, newest last (bounded).</summary>
        public List<string> History { get; } = new List<string>();

        public T? Find<T>() where T : class, IBehaviour => _behaviours.Select(b => b.Behaviour).OfType<T>().FirstOrDefault();

        public void Tick(BotContext context)
        {
            foreach (IReflex reflex in _reflexes) reflex.Tick(context);

            double now = context.Time;
            if (Current == null || now >= _nextDecision)
            {
                _nextDecision = now + DecideInterval;
                Decide(context, now);
            }
            if (Current == null) return;
            string name = Current.Name;
            TimeIn[name] = (TimeIn.TryGetValue(name, out double spent) ? spent : 0) + context.DeltaTime;
            BehaviourResult result;
            try
            {
                result = Current.Tick(context);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                context.Log($"{name} threw: {exception.Message}");
                result = BehaviourResult.Failed;
            }
            // whatever keeps the ship in port (a wreck, no provisions, a closed harbour): a behaviour that tries again every tick
            // would stand at the Docker for ever. It ends as failed here, rests, and the brain chooses anew
            if (context.See.AtSea) _sailRefusalsSeen = context.Nav.SailRefusals;
            else if (result == BehaviourResult.Running && context.Nav.SailRefusals - _sailRefusalsSeen >= MaxSailRefusals)
            {
                context.Log($"{name} given up: the ship could not put to sea {context.Nav.SailRefusals - _sailRefusalsSeen} times ({context.Nav.LastFailure})");
                result = BehaviourResult.Failed;
            }
            if (result == BehaviourResult.Running) return;
            if (result == BehaviourResult.Failed)
            {
                Failures[name] = (Failures.TryGetValue(name, out int failed) ? failed : 0) + 1;
                _failedInRow[Current] = (_failedInRow.TryGetValue(Current, out int row) ? row : 0) + 1;
            }
            else _failedInRow.Remove(Current);
            // Repeated failures back off (x2 each time, up to x16): a behaviour that cannot work yet (no skill, no money)
            // stops retrying every 20 s.
            double backoff = result == BehaviourResult.Failed ? FailedCooldown * Math.Pow(2, Math.Min(4, _failedInRow[Current] - 1)) : DoneCooldown;
            _cooldownUntil[Current] = now + backoff;
            Note(context, $"{name} {(result == BehaviourResult.Done ? "done" : "failed")}");
            Current.Stop(context);
            Current = null;
            context.Stats.Behaviour = "";
            _nextDecision = now;
        }

        private void Decide(BotContext context, double now)
        {
            IBehaviour? best = null;
            double bestScore = 0.02;
            double currentScore = 0;
            foreach ((IBehaviour behaviour, double weight) in _behaviours)
            {
                if (behaviour != Current && _cooldownUntil.TryGetValue(behaviour, out double until) && now < until) continue;
                double score;
                try
                {
                    score = Math.Max(0, behaviour.Score(context)) * weight;
                }
                catch (Exception exception) when (!(exception is OutOfMemoryException))
                {
                    context.Log($"{behaviour.Name} score threw: {exception.Message}");
                    score = 0;
                }
                if (behaviour == Current) currentScore = score;
                if (score > bestScore)
                {
                    best = behaviour;
                    bestScore = score;
                }
            }
            _currentScore = currentScore;
            if (best == null || best == Current) return;
            if (Current != null && currentScore > 0.02 && bestScore < currentScore + Hysteresis) return;
            if (Current != null)
            {
                Current.Stop(context);
                Note(context, $"{Current.Name} interrupted");
            }
            Current = best;
            _sailRefusalsSeen = context.Nav.SailRefusals;
            context.Stats.Behaviour = best.Name;
            Note(context, $"-> {best.Name} ({bestScore:F2})");
            best.Start(context);
        }

        private void Note(BotContext context, string text)
        {
            History.Add($"{context.Time:F0}s {text}");
            if (History.Count > 60) History.RemoveAt(0);
            context.Log(text);
        }
    }
}
