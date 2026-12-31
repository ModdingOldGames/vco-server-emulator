using System;
using System.Collections.Generic;
using OpenVCO.Client.World;

namespace OpenVCO.Bots.Autopilot
{
    /// <summary>
    /// The parts of the 0.70 auto play that run while the player plays himself (no script running): "Open HP
    /// Auto-recovery" (the Recovery rules, also during Harvest and trade routes), "Open Autoloot" (the spoils of each kill by
    /// the Pick Up filters) and "Passive Attack" (fight back a monster that attacks, land only). In 0.70 the first two ran on the
    /// client's 1.2 s auto play tick once OK was pressed, with or without Active Attack; Passive Attack is the server's
    /// counter-attack switch. The switches of the Control Panel (team invitations, trade requests) are kept the same way.
    /// </summary>
    public sealed class AutoPlayHelpers
    {
        private readonly Supplies _supplies;
        private readonly Dictionary<string, double> _switchedAt = new Dictionary<string, double>();

        public AutoPlayHelpers(Supplies supplies)
        {
            _supplies = supplies;
        }

        public Looting Looting { get; } = new Looting();
        /// <summary>What the player allows others (Control Panel, Game Functions); the server is told when it holds something else.</summary>
        public Func<(bool Team, bool Trade)>? Allows { get; set; }

        public void Tick(BotContext c, AutopilotProfile p, AutopilotMode mode)
        {
            // the farm and the sea battle drink and repair by their own switches; the others (and no script) by this one
            if (p.AutoRecover && mode != AutopilotMode.Farm && mode != AutopilotMode.SeaBattle)
                _supplies.Tick(c, p.Supplies, _ => true);
            if (Allows != null)
            {
                (bool team, bool trade) = Allows();
                Switch(c, "Team", team);
                Switch(c, "Exchange", trade);
            }
            // a running script has its own answer to an attack
            Switch(c, "Retort", p.PassiveAttack && mode == AutopilotMode.Off);
            if (mode == AutopilotMode.Off && p.PickUp.Always) Looting.Tick(c, p.PickUp);
        }

        /// <summary>"Switch X" turns the server's switch over; its property Enable X tells how it stands. Asked again only after the answer had time
        /// to come, or it would be turned back.</summary>
        private void Switch(BotContext c, string what, bool on)
        {
            if (!c.World.Self.Properties.ContainsKey("Enable" + what) || c.World.Self.Int("Enable" + what) != 0 == on) return;
            if (_switchedAt.TryGetValue(what, out double at) && c.Time - at < 5) return;
            _switchedAt[what] = c.Time;
            c.Client.Command("Switch " + what);
        }
    }
}
