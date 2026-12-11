using UnityEngine;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Runtime IMGUI shape helper. Builds two tiny white textures once and
    /// draws rounded rectangles and pills from a flat two-band fill plus
    /// four corner patches, so the corner radius never stretches and no
    /// seam can show between slices. No assets, no shaders, WebGL-safe.
    /// </summary>
    public static class UiShapes
    {
        private const int kTexSize = 32;
        private const int kCornerRadius = 10;

        private static Texture2D s_rounded;
        private static Texture2D s_solid;
        private static bool s_warmedUp;

        /// <summary>
        /// Builds the cached textures. Safe to call every frame; the build
        /// runs at most once. The draw methods call it automatically.
        /// </summary>
        public static void WarmUp()
        {
            if (s_warmedUp && s_rounded != null && s_solid != null)
            {
                return;
            }

            s_rounded = BuildRoundedSquare();
            s_solid = BuildSolidSquare();
            s_warmedUp = true;
        }

        /// <summary>
        /// Draws a filled rounded rectangle inside r. cornerPx is the corner
        /// radius in pixels, clamped to half the shorter side. Draws nothing
        /// when the rect has no area.
        /// </summary>
        public static void DrawRoundedRect(Rect r, Color c, int cornerPx)
        {
            if (r.width <= 0f || r.height <= 0f)
            {
                return;
            }

            WarmUp();

            float rad = Mathf.Min(cornerPx, Mathf.Min(r.width, r.height) * 0.5f);
            if (rad < 1f)
            {
                // Too small to round: one flat slice.
                GUI.color = c;
                GUI.DrawTexture(r, s_solid);
                GUI.color = Color.white;
                return;
            }

            // Corner size as a fraction of the 32 px source texture.
            float c0 = kCornerRadius / (float)kTexSize;
            float c1 = 1f - c0;

            float x = r.x;
            float y = r.y;
            float w = r.width;
            float h = r.height;
            float radW = rad;
            float radH = rad;

            // Flat fill first: two solid bands that overlap in the middle
            // cover everything except the four corner squares. Overlapping
            // quads leave no seam; the old nine-slice version showed 1 px
            // background gaps where adjacent slices met (the card rim and
            // the key-cap middles in the first CI frames).
            GUI.color = c;
            GUI.DrawTexture(new Rect(x + radW, y, w - 2f * radW, h), s_solid);
            GUI.DrawTexture(new Rect(x, y + radH, w, h - 2f * radH), s_solid);
            GUI.color = Color.white;

            // Then the four corner patches from the rounded texture, drawn
            // on top. Each patch is dilated 1 px INWARD (toward the bands)
            // so it always overlaps the solid fill: edge-to-edge patches
            // left a 1 px seam where the corner texture's antialiased
            // border met the bands. The dilation never grows past the rect,
            // so the rounded silhouette stays exactly rad. Source UVs are
            // Unity bottom-up; GUI rects are top-down.
            const float seam = 1f;
            DrawSlice(c, new Rect(x, y, radW + seam, radH + seam), new Rect(0f, c1, c0, c0));           // top-left
            DrawSlice(c, new Rect(x + w - radW - seam, y, radW + seam, radH + seam), new Rect(c1, c1, c0, c0)); // top-right
            DrawSlice(c, new Rect(x, y + h - radH - seam, radW + seam, radH + seam), new Rect(0f, 0f, c0, c0)); // bottom-left
            DrawSlice(c, new Rect(x + w - radW - seam, y + h - radH - seam, radW + seam, radH + seam), new Rect(c1, 0f, c0, c0)); // bottom-right

            GUI.color = Color.white;
        }

        /// <summary>
        /// Draws a pill (fully rounded ends) inside r: a rounded rectangle
        /// whose corner radius is half the rect height. Draws nothing when
        /// the rect has no area.
        /// </summary>
        public static void DrawPill(Rect r, Color c)
        {
            DrawRoundedRect(r, c, Mathf.RoundToInt(r.height * 0.5f));
        }

        // One of the four corner patches. The source rect is a patch of the
        // rounded texture; stretching it over the destination keeps the
        // corners round. (The flat bands cover the edges and the middle —
        // see DrawRoundedRect.)
        private static void DrawSlice(Color c, Rect dst, Rect src)
        {
            if (dst.width <= 0f || dst.height <= 0f)
            {
                return;
            }

            GUI.color = c;
            GUI.DrawTextureWithTexCoords(dst, s_rounded, src);
        }

        private static Texture2D BuildRoundedSquare()
        {
            var tex = new Texture2D(kTexSize, kTexSize, TextureFormat.RGBA32, false)
            {
                name = "UiShapes.Rounded",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };

            var pixels = new Color[kTexSize * kTexSize];
            float radius = kCornerRadius;
            float halfEdge = 0.5f; // 1 px soft edge, centred on the boundary.

            for (int py = 0; py < kTexSize; py++)
            {
                for (int px = 0; px < kTexSize; px++)
                {
                    // The rounded square is the inset rectangle grown by a
                    // radius: a pixel is inside when its distance to the
                    // inset rect is <= radius. Alpha ramps over 1 px.
                    float cx = Mathf.Clamp(px + 0.5f, radius, kTexSize - radius);
                    float cy = Mathf.Clamp(py + 0.5f, radius, kTexSize - radius);
                    float dx = px + 0.5f - cx;
                    float dy = py + 0.5f - cy;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(radius - dist + halfEdge);
                    pixels[py * kTexSize + px] = new Color(1f, 1f, 1f, alpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static Texture2D BuildSolidSquare()
        {
            var tex = new Texture2D(3, 3, TextureFormat.RGBA32, false)
            {
                name = "UiShapes.Solid",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };

            var pixels = new Color[9];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = Color.white;
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }
    }
}