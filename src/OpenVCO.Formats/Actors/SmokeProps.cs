using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenVCO.Formats.Actors
{
    /// <summary>
    /// Tobacco pipes of the towns and the water pipe of the coffee drinkers, with what stands round it: OpenVCO's own small shapes
    /// (docs/city-life.md "Pipes and water pipes"); no items, no item model ids. A pipe lies with the tip of its mouthpiece in the origin, the
    /// stem along +Z away from the lips, the bowl open to +Y. The things of the carpet stand on the ground in the origin.
    /// </summary>
    public static class SmokeProps
    {
        /// <summary>One kind of pipe: where the fist takes it (m from the lips, and how far the stem has sunk there), which way the stem runs
        /// there (towards the lips), the middle of the glowing tobacco, how far it hangs at the mouth (degrees).</summary>
        public readonly struct Pipe
        {
            public Pipe(string name, Vector3 grip, Vector3 along, Vector3 ember, float droop, float aside)
            { Name = name; Grip = grip; Along = Vector3.Normalize(along); Ember = ember; Droop = droop; Aside = aside; }
            public readonly string Name; public readonly Vector3 Grip, Along, Ember; public readonly float Droop, Aside;
        }

        static readonly Pipe[] Pipes =
        {
            new Pipe("pipe-bent", new Vector3(0f, -.028f, .150f), new Vector3(0f, .27f, -1f), new Vector3(0f, .006f, .236f), 12f, 10f),
            new Pipe("pipe-straight", new Vector3(0f, 0f, .148f), new Vector3(0f, 0f, -1f), new Vector3(0f, .036f, .230f), 16f, -6f),
            new Pipe("pipe-chibouk", new Vector3(0f, 0f, .36f), new Vector3(0f, 0f, -1f), new Vector3(0f, .036f, .662f), 27f, 8f),
            new Pipe("pipe-kiseru", new Vector3(0f, 0f, .205f), new Vector3(0f, 0f, -1f), new Vector3(0f, .015f, .352f), 14f, 12f),
            new Pipe("pipe-carved", new Vector3(0f, 0f, .190f), new Vector3(0f, 0f, -1f), new Vector3(0f, .040f, .284f), 15f, 6f),
            new Pipe("hose-end", new Vector3(0f, 0f, .100f), new Vector3(0f, 0f, -1f), new Vector3(0f, 0f, .205f), 34f, 14f),
        };

        public static readonly IReadOnlyList<string> Names = new[]
        {
            "pipe-bent", "pipe-straight", "pipe-chibouk", "pipe-kiseru", "pipe-carved", "hose-end",
            "narghile-1", "narghile-2", "coffee-tray", "coffee-cup", "bolster", "carpet-1", "carpet-2",
        };

        public static Pipe Of(string name)
        {
            foreach (var p in Pipes) if (p.Name == name) return p;
            throw new ArgumentException(name);
        }

        /// <summary>The pipes a culture smokes; the n-th smoker of a town gets the n-th.</summary>
        public static string For(string culture, int n)
        {
            switch (culture)
            {
                case "ottoman": case "maghreb": case "arabia": return "pipe-chibouk";
                case "china": case "korea": case "japan": return "pipe-kiseru";
                case "africa": case "india": case "southeast": return "pipe-carved";
                default: return n % 2 == 0 ? "pipe-bent" : "pipe-straight";
            }
        }

        /// <summary>Where a hose leaves the water pipe, for the smoker at yaw (radians) round it, and which way.</summary>
        public static (Vector3 At, Vector3 Out) Port(float yaw)
        {
            var side = new Vector3((float)Math.Sin(yaw), 0f, (float)Math.Cos(yaw));
            return (new Vector3(0f, .352f, 0f) + side * .082f, Vector3.Normalize(side + new Vector3(0f, .55f, 0f)));
        }

        /// <summary>Top of the coals over the ground.</summary>
        public const float Coals = .685f;

        internal static List<AlmsProps.Part>? Make(string name)
        {
            var s = new AlmsProps.Shape();
            switch (name)
            {
                case "pipe-bent":
                {
                    // briar brown, the stem sinking in a soft bow to the bowl
                    var line = new List<Vector3>(); var r = new List<float>();
                    for (int i = 0; i <= 12; i++)
                    {
                        float t = i / 12f, z = .222f * t;
                        line.Add(new Vector3(0f, -.042f * t * t * (3f - 2f * t), z));
                        r.Add(i == 0 ? .0058f : i < 3 ? .0046f : .0046f + .0036f * t * t);
                    }
                    s.Tube("Ink", line.GetRange(0, 4), r.GetRange(0, 4), 8);
                    s.Tube("Handle", line.GetRange(3, 10), r.GetRange(3, 10), 8);
                    Bowl(s, "Handle", new Vector3(0f, -.062f, .236f), .068f, .0195f, .0125f);
                    break;
                }
                case "pipe-straight":
                    s.Tube("Rind", new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, .008f), new Vector3(0f, 0f, .034f) }, new[] { .0062f, .0050f, .0046f }, 8);
                    s.Tube("Handle", new[] { new Vector3(0f, 0f, .032f), new Vector3(0f, 0f, .036f), new Vector3(0f, 0f, .10f), new Vector3(0f, -.001f, .22f) }, new[] { .0066f, .0054f, .0056f, .0082f }, 8);
                    Bowl(s, "Handle", new Vector3(0f, -.018f, .230f), .054f, .0180f, .0120f);
                    s.Turn("Brass", new Vector3(0f, .030f, .230f), 12, (0f, .0184f), (.0055f, .0188f), (.0062f, .0170f));
                    break;
                case "pipe-chibouk":
                    // a long cherry stem with an amber mouthpiece and rings of brass, a bowl of red clay at the end
                    s.Tube("Rind", new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, .006f), new Vector3(0f, 0f, .020f), new Vector3(0f, 0f, .036f) }, new[] { .0065f, .0098f, .0104f, .0060f }, 10);
                    s.Tube("Handle", new[] { new Vector3(0f, 0f, .034f), new Vector3(0f, 0f, .30f), new Vector3(0f, 0f, .642f) }, new[] { .0062f, .0074f, .0084f }, 8);
                    foreach (float z in new[] { .040f, .235f, .245f, .470f, .480f, .625f }) s.Tube("Brass", new[] { new Vector3(0f, 0f, z), new Vector3(0f, 0f, z + .006f) }, new[] { .0095f, .0095f }, 10);
                    Bowl(s, "Clay", new Vector3(0f, -.016f, .662f), .054f, .0225f, .0165f);
                    s.Turn("Brass", new Vector3(0f, .031f, .662f), 14, (0f, .0232f), (.004f, .0240f), (.0072f, .0232f), (.0074f, .0215f));
                    break;
                case "pipe-kiseru":
                    s.Tube("Brass", new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, .052f), new Vector3(0f, 0f, .062f) }, new[] { .0034f, .0052f, .0060f }, 8);
                    s.Tube("Handle", new[] { new Vector3(0f, 0f, .060f), new Vector3(0f, 0f, .292f) }, new[] { .0054f, .0054f }, 8);
                    s.Tube("Brass", new[] { new Vector3(0f, 0f, .288f), new Vector3(0f, 0f, .300f), new Vector3(0f, -.003f, .332f), new Vector3(0f, -.002f, .344f), new Vector3(0f, .004f, .351f) }, new[] { .0062f, .0056f, .0042f, .0042f, .0044f }, 8);
                    s.Turn("Brass", new Vector3(0f, .002f, .352f), 12, (0f, .004f), (.005f, .0085f), (.015f, .0102f), (.0155f, .0085f), (.012f, .0078f));
                    s.Turn("Ink", new Vector3(0f, .002f, .352f), 12, (.0125f, .0080f), (.0128f, 0f));
                    break;
                case "pipe-carved":
                    // a stout stem with cut rings, a tall bowl cut in steps
                    s.Tube("Cork", new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, .012f), new Vector3(0f, 0f, .07f), new Vector3(0f, 0f, .268f) }, new[] { .0064f, .0058f, .0070f, .0088f }, 8);
                    foreach (float z in new[] { .052f, .063f, .242f, .253f }) s.Tube("Ink", new[] { new Vector3(0f, 0f, z), new Vector3(0f, 0f, z + .005f) }, new[] { .0094f, .0094f }, 8);
                    s.Turn("Handle", new Vector3(0f, -.026f, .284f), 14, (0f, 0f), (0f, .010f), (.006f, .0165f), (.018f, .0175f), (.020f, .0205f), (.030f, .0210f), (.032f, .0185f), (.044f, .0195f), (.046f, .0225f), (.066f, .0235f), (.067f, .0170f), (.062f, .0155f));
                    s.Turn("Ink", new Vector3(0f, -.026f, .284f), 14, (.0625f, .0157f), (.063f, 0f));
                    break;
                case "hose-end":
                    s.Tube("Rind", new[] { new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, .008f), new Vector3(0f, 0f, .026f), new Vector3(0f, 0f, .042f) }, new[] { .0060f, .0092f, .0096f, .0062f }, 10);
                    s.Tube("Brass", new[] { new Vector3(0f, 0f, .040f), new Vector3(0f, 0f, .046f) }, new[] { .0098f, .0098f }, 10);
                    s.Tube("Handle", new[] { new Vector3(0f, 0f, .044f), new Vector3(0f, 0f, .070f), new Vector3(0f, 0f, .10f), new Vector3(0f, 0f, .15f), new Vector3(0f, 0f, .19f) }, new[] { .0072f, .0088f, .0080f, .0088f, .0098f }, 10);
                    s.Tube("Brass", new[] { new Vector3(0f, 0f, .186f), new Vector3(0f, 0f, .205f) }, new[] { .0112f, .0108f }, 10);
                    break;
                case "narghile-1": Narghile(s, true); break;
                case "narghile-2": Narghile(s, false); break;
                case "coffee-tray":
                    s.Turn("Brass", Vector3.Zero, 28, (.012f, 0f), (.012f, .135f), (0f, .140f), (.004f, .150f), (.022f, .178f), (.025f, .180f), (.023f, .172f), (.014f, .150f), (.013f, 0f));
                    // the long-handled little pot
                    s.Turn("Brass", new Vector3(.03f, .013f, -.02f), 16, (0f, 0f), (0f, .040f), (.02f, .046f), (.055f, .034f), (.072f, .030f), (.084f, .038f), (.085f, .035f), (.070f, .026f));
                    s.Turn("Ink", new Vector3(.03f, .013f, -.02f), 16, (.071f, .029f), (.072f, 0f));
                    s.Tube("Handle", new[] { new Vector3(.06f, .083f, -.04f), new Vector3(.12f, .108f, -.075f), new Vector3(.165f, .122f, -.105f) }, new[] { .0055f, .0068f, .0085f }, 8);
                    Cup(s, new Vector3(-.075f, .013f, -.045f)); // the second one is in the hand of who drinks
                    break;
                case "coffee-cup": Cup(s, new Vector3(0f, -Smoking.CupFoot, 0f)); break; // the fingers are round its foot
                case "bolster":
                {
                    // a long cushion lying across, its ends gathered round a button
                    var line = new List<Vector3>(); var r = new List<float>();
                    foreach (var (x, k) in new[] { (-.30f, .018f), (-.297f, .055f), (-.285f, .088f), (-.25f, .103f), (-.12f, .108f), (.02f, .104f), (.14f, .109f), (.25f, .102f), (.285f, .088f), (.297f, .055f), (.30f, .018f) })
                    { line.Add(new Vector3(x, .092f + .004f * (float)Math.Sin(x * 19f), 0f)); r.Add(k); }
                    s.Tube("kilim", line, r, 18);
                    foreach (float x in new[] { -.302f, .302f }) s.Tube("Wax", new[] { new Vector3(x - .006f, .092f, 0f), new Vector3(x + .006f, .092f, 0f) }, new[] { .021f, .021f }, 10);
                    break;
                }
                case "carpet-1": case "carpet-2": AlmsProps.Woven(s, name, .84f, 1.24f, 0f, .007f, 96); break;
                default: return null;
            }
            return s.Parts;
        }

        /// <summary>A round bowl with thick walls and tobacco in it.</summary>
        static void Bowl(AlmsProps.Shape s, string tile, Vector3 foot, float high, float r, float hollow)
        {
            s.Turn(tile, foot, 14, (0f, 0f), (.001f, r * .45f), (high * .10f, r * .80f), (high * .30f, r * .98f), (high * .62f, r), (high * .94f, r * .94f), (high, r * .86f), (high, hollow), (high * .93f, hollow * .97f));
            s.Turn("Ink", foot, 14, (high * .935f, hollow), (high * .95f, 0f));
        }

        static void Cup(AlmsProps.Shape s, Vector3 at)
        {
            s.Turn("China", at, 16, (0f, 0f), (0f, .014f), (.004f, .015f), (.014f, .024f), (.034f, .030f), (.048f, .033f), (.0485f, .0315f), (.036f, .028f));
            s.Turn("Ink", at, 16, (.038f, .0285f), (.0385f, 0f));
        }

        /// <summary>A water pipe of the time: a coconut in brass or a belly of green glass, a turned stem with a brass plate, a bowl of red clay with coals.</summary>
        static void Narghile(AlmsProps.Shape s, bool coconut)
        {
            var o = Vector3.Zero;
            s.Turn("Brass", o, 24, (0f, 0f), (0f, .100f), (.006f, .104f), (.014f, .098f), (.022f, .070f), (.040f, .046f), (.052f, .050f));
            if (coconut)
            {
                s.Turn("Handle", o, 24, (.048f, .046f), (.066f, .080f), (.096f, .104f), (.130f, .112f), (.166f, .106f), (.198f, .084f), (.222f, .054f), (.236f, .036f));
                foreach (var (y, r) in new[] { (.090f, .1015f), (.166f, .1075f) }) s.Turn("Brass", new Vector3(0f, y, 0f), 24, (-.006f, r), (-.004f, r + .003f), (.004f, r + .003f), (.006f, r));
            }
            else
            {
                s.Turn("Glass", o, 24, (.048f, .046f), (.058f, .092f), (.082f, .116f), (.112f, .119f), (.146f, .100f), (.180f, .066f), (.214f, .042f), (.238f, .036f));
                s.Turn("Brass", new Vector3(0f, .112f, 0f), 24, (-.004f, .1185f), (0f, .1215f), (.004f, .1180f));
            }
            s.Turn("Brass", o, 20, (.230f, .034f), (.234f, .044f), (.246f, .046f), (.252f, .036f), (.262f, .030f));
            // the heart where the hoses leave
            s.Turn("Handle", o, 18, (.258f, .026f), (.280f, .024f), (.300f, .030f), (.318f, .046f), (.340f, .054f), (.362f, .046f), (.380f, .030f), (.398f, .022f), (.420f, .020f), (.440f, .027f), (.456f, .032f), (.472f, .027f), (.490f, .019f), (.530f, .017f), (.548f, .022f), (.560f, .024f));
            foreach (float y in new[] { .300f, .380f, .456f }) s.Turn("Brass", new Vector3(0f, y, 0f), 18, (-.004f, y > .4f ? .031f : .029f), (-.002f, y > .4f ? .035f : .033f), (.002f, y > .4f ? .035f : .033f), (.004f, y > .4f ? .031f : .029f));
            s.Turn("Brass", o, 28, (.556f, .024f), (.562f, .060f), (.568f, .098f), (.580f, .112f), (.582f, .110f), (.572f, .094f), (.568f, .030f), (.580f, .026f), (.592f, .024f));
            s.Turn("Clay", o, 20, (.590f, .022f), (.606f, .026f), (.622f, .044f), (.642f, .056f), (.660f, .058f), (.664f, .053f), (.656f, .050f));
            s.Turn("Ink", o, 20, (.655f, .051f), (.660f, 0f));
            for (int i = 0; i < 6; i++)
            {
                double a = i * 1.257; float d = i == 5 ? 0f : .028f, h = .012f + .003f * (i % 3);
                s.Turn("coal", new Vector3(d * (float)Math.Sin(a), .656f + (i == 5 ? .008f : 0f), d * (float)Math.Cos(a)), 6, (0f, .012f), (h * .7f, .0145f), (h, .008f), (h + .002f, 0f));
            }
            foreach (float yaw in new[] { (float)Math.PI, (float)Math.PI * -.5f })
            {
                var (at, way) = Port(yaw);
                s.Tube("Brass", new[] { at - way * .046f, at - way * .010f, at }, new[] { .0125f, .0125f, .0150f }, 10);
            }
        }
    }
}
