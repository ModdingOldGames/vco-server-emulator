using System;
using System.Collections.Generic;

namespace OpenVCO.Bots
{
    /// <summary>Walks to random points near its spawn and now and then says a line.</summary>
    public sealed class WanderBrain : IBotBrain
    {
        private double _nextMove;
        private double _nextLine;

        private const string LovelyWeather = "Lovely weather for sailing.";

        public float Radius { get; set; } = 8f;

        /// <summary>Seconds between new destinations (random in [Min, Max]).</summary>
        public double MinInterval { get; set; } = 1.5;
        public double MaxInterval { get; set; } = 4.0;

        /// <summary>Chance per destination change to say something.</summary>
        public double TalkChance { get; set; } = 0.25;

        public IList<string> Lines { get; set; } = new List<string>
        {
            "Fair winds!",
            "Anyone heading to Athens?",
            LovelyWeather,
            "Looking for a crew.",
            "Trade goods, anyone?",
        };

        public int MovesIssued { get; private set; }
        public int LinesSaid { get; private set; }

        public void Tick(BotContext context)
        {
            if (context.Time >= _nextMove)
            {
                double angle = context.Random.NextDouble() * Math.PI * 2;
                double distance = Radius * Math.Sqrt(context.Random.NextDouble());
                float x = context.Spawn.X + (float)(Math.Cos(angle) * distance);
                float z = context.Spawn.Z + (float)(Math.Sin(angle) * distance);
                context.Client.MoveTo(x, z);
                MovesIssued++;
                _nextMove = context.Time + MinInterval + context.Random.NextDouble() * (MaxInterval - MinInterval);

                if (Lines.Count > 0 && context.Time >= _nextLine && context.Random.NextDouble() < TalkChance)
                {
                    string line = Lines[context.Random.Next(Lines.Count)];
                    if (line == LovelyWeather && !Behaviours.Chatter.FairSky(context)) line = Lines[0];
                    context.Client.Say(line);
                    LinesSaid++;
                    _nextLine = context.Time + 3;
                }
            }
        }
    }
}
