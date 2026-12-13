using OpenVCO.Client.World;

namespace OpenVCO.Bots.Autopilot
{
    /// <summary>
    /// The parts of the 0.70 auto play that run while the player plays himself (no script running): "Open HP
    /// Auto-recovery" (the Recovery rules, also during Harvest and trade routes), "Open Autoloot" (the spoils of each kill by
    /// the Pick Up filters) and "Passive Attack" (fight back a monster that attacks, land only). In 0.70 these ran on the
    /// client's 1.2 s auto play tick once OK was pressed, with or without Active Attack.
    /// </summary>
    public sealed class AutoPlayHelpers
    {
        private readonly Supplies _supplies;
        private int _answered;
        private double _answeredAt;

        public AutoPlayHelpers(Supplies supplies)
        {
            _supplies = supplies;
        }

        public Looting Looting { get; } = new Looting();
        /// <summary>Monsters fought back while no script ran (tests, QA).</summary>
        public int FoughtBack { get; private set; }

        public void Tick(BotContext c, AutopilotProfile p, AutopilotMode mode)
        {
            // the farm and the sea battle drink and repair by their own switches; the others (and no script) by this one
            if (p.AutoRecover && mode != AutopilotMode.Farm && mode != AutopilotMode.SeaBattle)
                _supplies.Tick(c, p.Supplies, _ => true);
            if (mode != AutopilotMode.Off) return;
            if (p.PickUp.Always) Looting.Tick(c, p.PickUp);
            if (p.PassiveAttack && !c.See.AtSea) FightBack(c);
        }

        private void FightBack(BotContext c)
        {
            Entity? attacker = c.See.Attacker;
            if (attacker == null) return;
            // one click starts the server's auto-attack; repeat now and then while it keeps swinging
            if (attacker.Id == _answered && c.Time - _answeredAt < 4) return;
            if (attacker.Id != _answered) FoughtBack++;
            _answered = attacker.Id;
            _answeredAt = c.Time;
            c.Log($"auto play: Passive Attack on {attacker.Name}");
            c.Client.Attack(attacker.Id);
        }
    }
}
