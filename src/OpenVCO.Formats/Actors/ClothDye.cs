using System;

namespace OpenVCO.Formats.Actors
{
    /// <summary>
    /// Dyes the violet and blue cloth of a figure's own texture in memory (docs/city-life.md "Beggars, monks and worshippers"): the black habit
    /// of an Orthodox monk, and another shirt for a second beggar of the same model. Skin, hair, leather and brown cloth keep their colours.
    /// Nothing is written to disk.
    /// </summary>
    public static class ClothDye
    {
        public static readonly string[] Names = { "black", "grey", "green", "brown" };

        /// <summary>RGBA, eight bits each.</summary>
        public static void Dye(byte[] rgba, string dye)
        {
            float r, g, b;
            switch (dye)
            {
                case "black": r = .40f; g = .39f; b = .41f; break;
                case "grey": r = 1.02f; g = 1f; b = .95f; break;
                case "green": r = .80f; g = .92f; b = .62f; break;
                case "brown": r = 1.10f; g = .86f; b = .62f; break;
                default: return;
            }
            for (int i = 0; i + 3 < rgba.Length; i += 4)
            {
                float share = Cool(rgba[i], rgba[i + 1], rgba[i + 2]);
                if (share <= 0f) continue;
                float light = rgba[i] * .30f + rgba[i + 1] * .59f + rgba[i + 2] * .11f;
                rgba[i] = Mix(rgba[i], light * r, share);
                rgba[i + 1] = Mix(rgba[i + 1], light * g, share);
                rgba[i + 2] = Mix(rgba[i + 2], light * b, share);
            }
        }

        /// <summary>0..1: how much a colour is cloth from cyan over blue and violet to wine red; skin and leather have more green than blue.</summary>
        public static float Cool(byte r, byte g, byte b)
        {
            float most = Math.Max(r, Math.Max(g, b));
            if (most < 3f) return 1f;
            return Math.Clamp((b - g) / most * 12f + .1f, 0f, 1f);
        }

        static byte Mix(byte a, float b, float share) => (byte)Math.Clamp(a + (b - a) * share + .5f, 0f, 255f);
    }
}
