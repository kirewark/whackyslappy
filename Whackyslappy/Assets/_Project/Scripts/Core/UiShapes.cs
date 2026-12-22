using System.Collections.Generic;
using UnityEngine;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Runtime IMGUI shape helper. Builds one tiny white texture per
    /// integer corner radius, each holding the four corner patches at
    /// their exact on-screen size, and draws rounded rectangles and pills
    /// from solid bands plus those 1:1 patches, so a corner arc is never
    /// magnified and its edge carries an analytic antialiased fringe
    /// instead of binary stair-steps. No assets, no shaders, WebGL-safe.
    /// </summary>
    public static class UiShapes
    {
        // Corner patches are drawn 1 px wider than the radius so they
        // overlap the solid bands inward and no seam can show (edge-to-
        // edge patches left 1 px gaps where the corner texture met the
        // bands in the first CI frames).
        private const int kSeamPx = 1;

        // One texture per integer radius the callers ask for, keyed on
        // the radius alone. Clamped to [1, floor(min(w,h)/2)] at draw
        // time, so the sheet count stays tiny.
        private static readonly Dictionary<int, Texture2D> s_cornerTextures =
            new Dictionary<int, Texture2D>();

        private static Texture2D s_solid;
        private static bool s_warmedUp;

        /// <summary>
        /// Builds the cached band texture. Safe to call every frame; the
        /// build runs at most once. Corner textures build lazily per
        /// radius. The draw methods call this automatically.
        /// </summary>
        public static void WarmUp()
        {
            if (s_warmedUp && s_solid != null)
            {
                return;
            }

            s_solid = BuildSolidSquare();
            s_warmedUp = true;
        }

        /// <summary>
        /// Draws a filled rounded rectangle inside r. cornerPx is the corner
        /// radius in pixels, clamped to half the shorter side. Draws nothing
        /// when the rect has no area. The rect is snapped to whole pixels
        /// so the bands meet the corner patches on pixel boundaries and
        /// every texel lands 1:1 on the screen.
        /// </summary>
        public static void DrawRoundedRect(Rect r, Color c, int cornerPx)
        {
            if (r.width <= 0f || r.height <= 0f)
            {
                return;
            }

            WarmUp();

            int px = Mathf.RoundToInt(r.x);
            int py = Mathf.RoundToInt(r.y);
            int pw = Mathf.RoundToInt(r.width);
            int ph = Mathf.RoundToInt(r.height);

            int maxRad = Mathf.FloorToInt(Mathf.Min(pw, ph) * 0.5f);
            if (maxRad < 1)
            {
                // Too small to round: one flat slice.
                GUI.color = c.linear;
                GUI.DrawTexture(new Rect(px, py, pw, ph), s_solid);
                GUI.color = Color.white;
                return;
            }

            int rad = Mathf.Clamp(cornerPx, 1, maxRad);
            Texture2D corners = GetCornerTexture(rad);

            // Flat fill first: two solid bands that overlap in the middle
            // cover everything except the four corner squares.
            GUI.color = c.linear;
            if (pw > 2 * rad)
            {
                GUI.DrawTexture(new Rect(px + rad, py, pw - 2 * rad, ph), s_solid);
            }
            if (ph > 2 * rad)
            {
                GUI.DrawTexture(new Rect(px, py + rad, pw, ph - 2 * rad), s_solid);
            }

            // Then the four corner patches on top, each drawn at its native
            // size (rad + kSeamPx texels into rad + kSeamPx pixels, 1:1)
            // from its quadrant of the shared corner sheet. The 1 px seam
            // dilation keeps every patch overlapping the bands inward, and
            // never grows past the rect, so the silhouette stays exactly
            // rad. Quadrant UVs are Unity bottom-up; GUI rects are
            // top-down.
            int patch = rad + kSeamPx;
            const float half = 0.5f;
            var uvTL = new Rect(0f, half, half, half);
            var uvTR = new Rect(half, half, half, half);
            var uvBL = new Rect(0f, 0f, half, half);
            var uvBR = new Rect(half, 0f, half, half);
            GUI.DrawTextureWithTexCoords(new Rect(px, py, patch, patch), corners, uvTL);
            GUI.DrawTextureWithTexCoords(new Rect(px + pw - patch, py, patch, patch), corners, uvTR);
            GUI.DrawTextureWithTexCoords(new Rect(px, py + ph - patch, patch, patch), corners, uvBL);
            GUI.DrawTextureWithTexCoords(new Rect(px + pw - patch, py + ph - patch, patch, patch), corners, uvBR);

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

        /// <summary>
        /// Repo teardown path for static state: runs on subsystem
        /// registration (play-mode entry / domain reload) and destroys
        /// every generated texture so nothing leaks between sessions.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            foreach (Texture2D tex in s_cornerTextures.Values)
            {
                if (tex != null)
                {
                    Object.Destroy(tex);
                }
            }
            s_cornerTextures.Clear();

            if (s_solid != null)
            {
                Object.Destroy(s_solid);
                s_solid = null;
            }
            s_warmedUp = false;
        }

        // The per-radius corner sheet, built once and cached. Never
        // rebuilt per frame: the dictionary makes steady-state drawing
        // allocation-free.
        private static Texture2D GetCornerTexture(int radius)
        {
            if (s_cornerTextures.TryGetValue(radius, out Texture2D tex) && tex != null)
            {
                return tex;
            }

            Texture2D fresh = BuildCornerTexture(radius);
            s_cornerTextures[radius] = fresh;
            return fresh;
        }

        // One 2s x 2s sheet (s = radius + kSeamPx) holding the four corner
        // patches, each s x s texels, so a patch draws 1:1 from its
        // quadrant at any radius. Alpha is analytic: the signed distance
        // from each texel centre to the rounded-rect boundary drives a
        // ~1 px coverage fringe, so arcs and edges stay smooth with no
        // magnification and no binary step. RGB stays white; GUI.color
        // tints it at draw time.
        private static Texture2D BuildCornerTexture(int radius)
        {
            int s = radius + kSeamPx;
            int size = 2 * s;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "UiShapes.Corner" + radius,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };

            var pixels = new Color[size * size];
            for (int row = 0; row < size; row++)
            {
                for (int col = 0; col < size; col++)
                {
                    // Distance of the texel centre from the nearest rect
                    // corner; each quadrant ends up holding the correctly
                    // oriented patch for that corner of the destination.
                    float cx = (col < s ? col : size - 1 - col) + 0.5f;
                    float cy = (row < s ? row : size - 1 - row) + 0.5f;

                    // Rounded-box signed distance with the corner arc
                    // centred at (radius, radius): negative inside, zero
                    // on the boundary. Clamp01(0.5 - sd) is the coverage
                    // alpha: 1 a half pixel inside, 0 a half pixel out.
                    float qx = radius - cx;
                    float qy = radius - cy;
                    float dx = Mathf.Max(qx, 0f);
                    float dy = Mathf.Max(qy, 0f);
                    float sd = Mathf.Sqrt(dx * dx + dy * dy)
                             + Mathf.Min(Mathf.Max(qx, qy), 0f)
                             - radius;
                    float alpha = Mathf.Clamp01(0.5f - sd);
                    pixels[row * size + col] = new Color(1f, 1f, 1f, alpha);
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
                hideFlags = HideFlags.HideAndDontSave,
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