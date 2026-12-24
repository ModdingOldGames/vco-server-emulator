using System;
using System.Numerics;

namespace OpenVCO.Formats.Actors
{
    /// <summary>The picture of the "Smoke" emote for the Command window and the shortcut bar, OpenVCO's own drawing: a man with a pipe in pale blue on
    /// dark blue, as the body-language icons are.</summary>
    public static class SmokeIcon
    {
        /// <summary>RGBA, rows from the top.</summary>
        public static byte[] Draw(int size)
        {
            const int fine = 4;
            var px = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var sum = Vector3.Zero;
                    for (int j = 0; j < fine; j++)
                        for (int i = 0; i < fine; i++)
                            sum += Colour(new Vector2((x + (i + .5f) / fine) / size, (y + (j + .5f) / fine) / size));
                    sum = Vector3.Clamp(sum / (fine * fine), Vector3.Zero, Vector3.One) * 255f;
                    int o = (y * size + x) * 4;
                    px[o] = (byte)sum.X; px[o + 1] = (byte)sum.Y; px[o + 2] = (byte)sum.Z; px[o + 3] = 255;
                }
            return px;
        }

        static readonly Vector3 Skin = new Vector3(.47f, .50f, .59f), Shirt = new Vector3(.63f, .73f, .82f), Hair = new Vector3(.05f, .09f, .16f),
            Strap = new Vector3(.07f, .10f, .17f), Wood = new Vector3(.34f, .27f, .27f), Fold = new Vector3(.34f, .43f, .54f);

        static Vector3 Colour(Vector2 p)
        {
            // the light comes from the upper left behind him
            float glow = Math.Max(0f, 1f - Vector2.Distance(p, new Vector2(.42f, .42f)) / .75f);
            var c = Vector3.Lerp(new Vector3(.01f, .05f, .10f), new Vector3(.03f, .19f, .30f), glow * glow * (3f - 2f * glow));

            // smoke over the bowl
            float up = (.40f - p.Y) / .36f;
            if (up > 0f && up < 1f)
            {
                float middle = .795f + .045f * (float)Math.Sin(up * 6.5f) * up, wide = .018f + .05f * up;
                float s = Math.Max(0f, 1f - Math.Abs(p.X - middle) / wide);
                c = Vector3.Lerp(c, new Vector3(.72f, .82f, .92f), s * s * .75f * (1f - up) * Math.Min(1f, up * 8f));
            }

            void Put(float d, Vector3 tone, float light = 0f) { if (d <= 0f) c = tone * (1f + light); }
            float shade = .75f * (.42f - p.X) + .25f * (.5f - p.Y);

            // tail of hair, neck, shoulders and chest
            Put(Limb(p, new Vector2(.36f, .40f), new Vector2(.27f, .55f), .045f, .022f), Hair, shade);
            Put(Limb(p, new Vector2(.455f, .42f), new Vector2(.45f, .62f), .078f, .10f), Skin * .82f, shade);
            float body = Math.Min(Limb(p, new Vector2(.25f, .73f), new Vector2(.66f, .72f), .105f, .105f), Limb(p, new Vector2(.45f, .80f), new Vector2(.45f, 1.1f), .27f, .25f));
            // the open collar
            float open = Math.Abs(p.X - .465f) - .085f * Math.Max(0f, 1f - (p.Y - .60f) / .24f);
            Put(body, open < 0f && p.Y < .84f ? Skin * .92f : Shirt, shade - .10f * Math.Max(0f, p.Y - .7f));
            if (body < 0f)
            {
                Put(Limb(p, new Vector2(.68f, .63f), new Vector2(.25f, 1.02f), .022f, .022f), Strap);
                Put(Limb(p, new Vector2(.25f, .63f), new Vector2(.68f, 1.02f), .026f, .026f), Strap);
                Put(Limb(p, new Vector2(.30f, .84f), new Vector2(.27f, 1.02f), .009f, .004f), Fold);
                Put(Limb(p, new Vector2(.56f, .72f), new Vector2(.52f, .82f), .008f, .003f), Fold);
            }

            // head, turned a little to the pipe
            Put(Oval(p, new Vector2(.445f, .285f), new Vector2(.150f, .165f)), Hair, shade);
            float face = Math.Min(Oval(p, new Vector2(.480f, .315f), new Vector2(.118f, .150f)), Limb(p, new Vector2(.49f, .40f), new Vector2(.515f, .445f), .075f, .042f));
            Put(face, Skin, shade + .12f);
            Put(Limb(p, new Vector2(.572f, .30f), new Vector2(.612f, .365f), .014f, .020f), Skin, .14f);
            Put(Oval(p, new Vector2(.455f, .195f), new Vector2(.125f, .070f)), Hair, shade);
            Put(Limb(p, new Vector2(.375f, .24f), new Vector2(.375f, .36f), .030f, .016f), Hair, shade);
            Put(Limb(p, new Vector2(.445f, .272f), new Vector2(.492f, .266f), .009f, .007f), Hair);
            Put(Limb(p, new Vector2(.540f, .266f), new Vector2(.574f, .272f), .008f, .006f), Hair);
            Put(Oval(p, new Vector2(.474f, .299f), new Vector2(.016f, .010f)), Hair);
            Put(Oval(p, new Vector2(.556f, .299f), new Vector2(.013f, .010f)), Hair);
            Put(Limb(p, new Vector2(.505f, .405f), new Vector2(.572f, .400f), .007f, .007f), Skin * .55f);

            // the pipe, and the hand and sleeve before it
            Put(Limb(p, new Vector2(.565f, .402f), new Vector2(.775f, .500f), .012f, .017f), Wood * 1.2f);
            float bowl = Limb(p, new Vector2(.795f, .43f), new Vector2(.785f, .505f), .043f, .036f);
            Put(Math.Max(bowl, .405f - p.Y), Wood, .35f * (.80f - p.X) / .05f);
            Put(Oval(p, new Vector2(.796f, .409f), new Vector2(.040f, .011f)), new Vector3(.05f, .07f, .12f));
            Put(Limb(p, new Vector2(.80f, .96f), new Vector2(.725f, .68f), .100f, .068f), Shirt, .04f - .5f * Math.Max(0f, p.X - .74f));
            Put(Limb(p, new Vector2(.70f, .665f), new Vector2(.765f, .645f), .012f, .012f), Fold);
            Put(Limb(p, new Vector2(.715f, .64f), new Vector2(.695f, .535f), .042f, .056f), Skin, .06f);
            for (int i = 0; i < 4; i++)
            {
                var a = new Vector2(.655f + .034f * i, .494f + .013f * i);
                Put(Limb(p, a, a + new Vector2(-.006f, .055f), .0185f, .016f), Skin, .20f - .05f * i);
            }
            return c;
        }

        /// <summary>Below 0 inside a rounded limb that is ra thick at a and rb at b.</summary>
        static float Limb(Vector2 p, Vector2 a, Vector2 b, float ra, float rb)
        {
            var ab = b - a;
            float t = Math.Max(0f, Math.Min(1f, Vector2.Dot(p - a, ab) / ab.LengthSquared()));
            return Vector2.Distance(p, a + ab * t) - (ra + (rb - ra) * t);
        }

        static float Oval(Vector2 p, Vector2 middle, Vector2 half) => ((p - middle) / half).Length() - 1f;
    }
}
