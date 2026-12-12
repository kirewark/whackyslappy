using System.Collections.Generic;
using UnityEngine;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Code-generated cartoon surface detail: bark, canopy and the NPC
    /// shirt pattern. Every texture is 128x128 RGBA32 (uncompressed) with
    /// mipmaps, bilinear filtering and Repeat wrap, built once per key and
    /// cached, so builders never regenerate pixels and never call Apply
    /// repeatedly. Patterns tile seamlessly (integer sine frequencies and
    /// wrapped knot/blob distances). Built-in pipeline friendly: plain
    /// textures on the shared DefaultLit material, no shader keywords.
    /// </summary>
    public static class ProceduralTextures
    {
        private const int Size = 128;

        private static readonly Dictionary<string, Texture2D> Cache =
            new Dictionary<string, Texture2D>();

        // Bark stripes alternate two browns; the average sits close to the
        // old flat TrunkBrown so the trunks read the same at a distance.
        private static readonly Color BarkLight = new Color(0.50f, 0.36f, 0.22f);
        private static readonly Color BarkDark = new Color(0.38f, 0.26f, 0.15f);
        private static readonly Color BarkKnot = new Color(0.27f, 0.18f, 0.10f);

        // Canopy tones: {light green, dark green, pale highlight}. The dark
        // green is the base fill, the light green dapples over it, so each
        // palette averages near the old flat leaf tints it replaces.
        private static readonly Color[][] CanopyPalettes =
        {
            // Light tone (was LeafLight 0.45, 0.72, 0.32).
            new[]
            {
                new Color(0.48f, 0.74f, 0.34f),
                new Color(0.36f, 0.60f, 0.27f),
                new Color(0.76f, 0.88f, 0.52f),
            },
            // Mid tone (was LeafMid 0.36, 0.64, 0.28).
            new[]
            {
                new Color(0.40f, 0.67f, 0.31f),
                new Color(0.30f, 0.53f, 0.24f),
                new Color(0.70f, 0.84f, 0.48f),
            },
            // Dark tone (was LeafDark 0.28, 0.56, 0.26).
            new[]
            {
                new Color(0.33f, 0.60f, 0.28f),
                new Color(0.23f, 0.45f, 0.21f),
                new Color(0.62f, 0.78f, 0.42f),
            },
        };

        private static readonly Color ShirtWhite = new Color(1f, 1f, 1f);
        private static readonly Color ShirtNearWhite = new Color(0.85f, 0.85f, 0.85f);

        /// <summary>
        /// Bark: vertical wobbling stripes alternating two browns with a
        /// few darker knots. The seed picks the wobble phases and knot
        /// placement; callers should cycle a handful of seeds so merged
        /// trunks stay inside the draw-call budget.
        /// </summary>
        public static Texture2D Bark(int seed)
        {
            return GetOrBuild("bark_" + seed, pixels => FillBark(pixels, seed));
        }

        /// <summary>
        /// Canopy: dappled leaf blobs in two greens with a few pale
        /// highlights. seed % 3 picks the green tone (light/mid/dark,
        /// matching the old flat leaf tints); the seed also scatters the
        /// blobs.
        /// </summary>
        public static Texture2D Canopy(int seed)
        {
            return GetOrBuild("canopy_" + seed, pixels => FillCanopy(pixels, seed));
        }

        /// <summary>
        /// Shirt: bold horizontal stripes in white and near-white. The
        /// pattern carries no hue - the per-NPC body tint multiplies it and
        /// keeps supplying the colour.
        /// </summary>
        public static Texture2D ShirtPattern()
        {
            return GetOrBuild("shirt", FillShirt);
        }

        private static Texture2D GetOrBuild(string key, System.Action<Color[]> fill)
        {
            Texture2D tex;
            if (Cache.TryGetValue(key, out tex) && tex != null)
                return tex;

            tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Repeat;
            var pixels = new Color[Size * Size];
            fill(pixels);
            tex.SetPixels(pixels);
            tex.Apply(true);
            Cache[key] = tex;
            return tex;
        }

        private static void FillBark(Color[] pixels, int seed)
        {
            var rng = new System.Random(seed * 48611 + 13);
            float phase1 = (float)rng.NextDouble() * Mathf.PI * 2f;
            float phase2 = (float)rng.NextDouble() * Mathf.PI * 2f;

            // 8 stripes of 16 px: the stripe width divides the texture, so
            // the wobbling bands tile seamlessly left-to-right.
            const int stripeCount = 8;
            const int stripeWidth = Size / stripeCount;

            int knots = 3 + rng.Next(3);
            var knotX = new int[knots];
            var knotY = new int[knots];
            var knotRX = new float[knots];
            var knotRY = new float[knots];
            for (int k = 0; k < knots; k++)
            {
                knotX[k] = rng.Next(Size);
                knotY[k] = rng.Next(Size);
                knotRX[k] = 4.5f + (float)rng.NextDouble() * 3.5f;
                knotRY[k] = 6f + (float)rng.NextDouble() * 4f; // taller than wide
            }

            for (int y = 0; y < Size; y++)
            {
                // Integer sine frequencies (2 and 5 cycles per texture) keep
                // the wobble periodic, so the pattern tiles top-to-bottom too.
                float wobble =
                    4f * Mathf.Sin(2f * Mathf.PI * 2f * y / Size + phase1) +
                    2f * Mathf.Sin(2f * Mathf.PI * 5f * y / Size + phase2);

                for (int x = 0; x < Size; x++)
                {
                    float shifted = Mathf.Repeat(x + wobble, Size);
                    int stripe = (int)(shifted / stripeWidth);
                    Color c = (stripe & 1) == 0 ? BarkLight : BarkDark;

                    // Wrapped (toroidal) distance so knots straddling an edge
                    // appear whole on both sides.
                    for (int k = 0; k < knots; k++)
                    {
                        float dx = Mathf.Abs(x - knotX[k]);
                        dx = Mathf.Min(dx, Size - dx);
                        float dy = Mathf.Abs(y - knotY[k]);
                        dy = Mathf.Min(dy, Size - dy);
                        if ((dx * dx) / (knotRX[k] * knotRX[k]) +
                            (dy * dy) / (knotRY[k] * knotRY[k]) <= 1f)
                        {
                            c = BarkKnot;
                            break;
                        }
                    }

                    // Subtle grain so the flat stripes do not band.
                    float grain = 0.97f + 0.06f * Hash01(x, y, seed);
                    pixels[y * Size + x] =
                        new Color(c.r * grain, c.g * grain, c.b * grain, 1f);
                }
            }
        }

        private static void FillCanopy(Color[] pixels, int seed)
        {
            Color[] palette = CanopyPalettes[Mathf.Abs(seed) % CanopyPalettes.Length];
            var rng = new System.Random(seed * 1299709 + 17);

            const int blobs = 16;
            var blobX = new float[blobs];
            var blobY = new float[blobs];
            var blobR = new float[blobs];
            for (int b = 0; b < blobs; b++)
            {
                blobX[b] = (float)rng.NextDouble() * Size;
                blobY[b] = (float)rng.NextDouble() * Size;
                blobR[b] = 7f + (float)rng.NextDouble() * 8f; // 7-15 px
            }

            const int sparks = 8;
            var sparkX = new float[sparks];
            var sparkY = new float[sparks];
            var sparkR = new float[sparks];
            for (int s = 0; s < sparks; s++)
            {
                sparkX[s] = (float)rng.NextDouble() * Size;
                sparkY[s] = (float)rng.NextDouble() * Size;
                sparkR[s] = 2f + (float)rng.NextDouble() * 1.5f; // 2-3.5 px
            }

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    // Dark green base, light green dapple, pale highlights.
                    Color c = palette[1];

                    for (int b = 0; b < blobs; b++)
                    {
                        float d = WrappedRadius(x, y, blobX[b], blobY[b]);
                        if (d < blobR[b])
                        {
                            float t = Mathf.Clamp01((blobR[b] - d) / 2.5f);
                            c = Color.Lerp(c, palette[0], t);
                        }
                    }

                    for (int s = 0; s < sparks; s++)
                    {
                        float d = WrappedRadius(x, y, sparkX[s], sparkY[s]);
                        if (d < sparkR[s])
                        {
                            float t = Mathf.Clamp01((sparkR[s] - d) / 1.5f);
                            c = Color.Lerp(c, palette[2], t);
                        }
                    }

                    pixels[y * Size + x] = new Color(c.r, c.g, c.b, 1f);
                }
            }
        }

        private static void FillShirt(Color[] pixels)
        {
            // Four bold horizontal bands (32 px each) alternating white and
            // near-white. The wobble uses an integer sine frequency, so the
            // bands tile seamlessly on all four edges.
            const int bands = 4;
            const int bandHeight = Size / bands;

            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float wobble = 2.5f * Mathf.Sin(2f * Mathf.PI * 3f * x / Size);
                    float shifted = Mathf.Repeat(y + wobble, Size);
                    int band = (int)(shifted / bandHeight);
                    pixels[y * Size + x] =
                        (band & 1) == 0 ? ShirtWhite : ShirtNearWhite;
                }
            }
        }

        /// <summary>
        /// Distance from (x, y) to a float centre, wrapped at the texture
        /// edges so blobs near a border stay whole when the texture tiles.
        /// </summary>
        private static float WrappedRadius(int x, int y, float cx, float cy)
        {
            float dx = Mathf.Abs(x - cx);
            dx = Mathf.Min(dx, Size - dx);
            float dy = Mathf.Abs(y - cy);
            dy = Mathf.Min(dy, Size - dy);
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// Deterministic per-pixel hash in [0, 1]; unsigned overflow wraps,
        /// so this is safe in every compile configuration.
        /// </summary>
        private static float Hash01(int x, int y, int seed)
        {
            uint h = (uint)x * 374761393u + (uint)y * 668265263u +
                     (uint)seed * 2246822519u;
            h ^= h >> 13;
            h *= 3266489917u;
            h ^= h >> 16;
            return h / (float)0xFFFFFFFFu;
        }
    }
}