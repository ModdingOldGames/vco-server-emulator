using System;

namespace OpenVCO.Bots.Navigation
{
    /// <summary>How long a leg of a journey may take: <see cref="Patience"/> seconds, and as long again each time the ship has come nearer
    /// to its end. A slow ship arrives late; one that circles or hangs is given up.</summary>
    public sealed class LegClock
    {
        public const double Patience = 240;
        /// <summary>So much nearer than ever before counts as nearer.</summary>
        public const float Nearer = 5f;

        private double _since;
        private float _nearest;

        public LegClock(double now, float distance)
        {
            _since = now;
            _nearest = distance;
        }

        /// <summary>True when the leg is to be given up.</summary>
        public bool Over(double now, float distance)
        {
            if (distance < _nearest - Nearer)
            {
                _nearest = distance;
                _since = now;
            }
            return now - _since > Patience;
        }
    }
}
