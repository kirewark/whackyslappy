using System.Collections.Generic;
using UnityEngine;

namespace WhackySlappy.Core
{
    /// <summary>
    /// The game's own fat cartoon lettering. Letters are described as strokes
    /// and drawn into small textures on first use, so no font file is needed.
    /// </summary>
    public static class ChunkyText
    {
        // Strokes on a grid 4 wide and 6 high, y up. "x,y x,y ..." per stroke,
        // strokes split by '|'. An 'o' prefix marks an ellipse: cx,cy,rx,ry,from,to.
        private static readonly Dictionary<char, string> s_strokes = new Dictionary<char, string>
        {
            ['A'] = "0,0 2,6 4,0|0.8,2 3.2,2", ['B'] = "0,0 0,6 2.2,6|0,3 2.4,3|0,0 2.4,0|o2.2,4.5,1.4,1.5,-90,90|o2.4,1.5,1.6,1.5,-90,90",
            ['C'] = "o2.2,3,2.2,3,50,310", ['D'] = "0,0 0,6 1.4,6|0,0 1.4,0|o1.4,3,2.5,3,-90,90",
            ['E'] = "3.4,6 0,6 0,0 3.4,0|0,3 2.8,3", ['F'] = "3.4,6 0,6 0,0|0,3 2.8,3",
            ['G'] = "o2.2,3,2.2,3,50,330|2.6,2.6 4.1,2.6 4.1,1", ['H'] = "0,0 0,6|4,0 4,6|0,3 4,3",
            ['I'] = "0.6,0 0.6,6", ['J'] = "3.2,6 3.2,1.8|o1.6,1.8,1.6,1.8,180,360", ['K'] = "0,0 0,6|3.8,6 0,2.6|1.4,3.8 4,0",
            ['L'] = "0,6 0,0 3.3,0", ['M'] = "0,0 0.3,6 2.4,2 4.5,6 4.8,0", ['N'] = "0,0 0,6 4,0 4,6",
            ['O'] = "o2.2,3,2.2,3,0,360", ['P'] = "0,0 0,6 2.2,6|0,2.8 2.2,2.8|o2.2,4.4,1.7,1.6,-90,90",
            ['Q'] = "o2.2,3,2.2,3,0,360|2.6,1.6 4.3,-0.3", ['R'] = "0,0 0,6 2.2,6|0,2.8 2.2,2.8|o2.2,4.4,1.7,1.6,-90,90|1.8,2.8 3.9,0",
            ['S'] = "o2,4.4,1.8,1.6,40,270|o2,1.4,1.9,1.4,-140,90", ['T'] = "0,6 4,6|2,6 2,0",
            ['U'] = "0,6 0,2|4,6 4,2|o2,2,2,2,180,360", ['V'] = "0,6 2,0 4,6", ['W'] = "0,6 1.2,0 2.7,4.2 4.2,0 5.4,6",
            ['X'] = "0,0 4,6|0,6 4,0", ['Y'] = "0,6 2,3 4,6|2,3 2,0", ['Z'] = "0,6 3.8,6 0,0 3.8,0",
            ['0'] = "o2,3,2,3,0,360", ['1'] = "0,4.6 1.6,6 1.6,0", ['2'] = "o1.9,4.2,1.8,1.8,-20,170|3.5,3.4 0,0 3.8,0",
            ['3'] = "o1.8,4.5,1.7,1.5,-90,150|o1.8,1.5,2,1.5,-150,90", ['4'] = "3,0 3,6 0,2 4,2",
            ['5'] = "3.5,6 0.4,6 0.2,3.4|o1.8,2,2,2,-150,140", ['6'] = "o2,1.9,1.9,1.9,0,360|0.2,2.4 2.6,6",
            ['7'] = "0,6 3.8,6 1.4,0", ['8'] = "o2,4.5,1.6,1.5,0,360|o2,1.5,2,1.6,0,360", ['9'] = "o2,4.1,1.9,1.9,0,360|3.8,3.6 1.4,0",
            ['-'] = "0,3 2.2,3", ['/'] = "0,0 2.6,6", ['!'] = "0.6,6 0.6,2.2|0.6,0 0.6,0.05", ['.'] = "0.6,0 0.6,0.05",
            ['+'] = "0,3 3,3|1.5,1.5 1.5,4.5", [':'] = "0.6,1 0.6,1.05|0.6,4 0.6,4.05"
        };

        private const int kPx = 18;          // texture pixels per grid unit
        private const float kPad = 1.35f;    // room for stroke and outline, grid units
        private const float kStroke = 0.72f; // half thickness
        private const float kInk = 0.50f;    // outline beyond the stroke
        private const float kGap = 1.72f;    // letter spacing beyond the strokes
        private const float kSpace = 2.6f;

        private sealed class Glyph
        {
            public Texture2D Fill, Ink;
            public float Width; // grid units, without padding
        }

        private static readonly Dictionary<char, Glyph> s_glyphs = new Dictionary<char, Glyph>();

        /// <summary>Width of a line in pixels at a given capital height.</summary>
        public static float Width(string text, float height)
        {
            float w = 0f;
            foreach (char c in text)
                w += Advance(c);
            return Mathf.Max(0f, w - kGap + 2f * kStroke) * height / 6f;
        }

        private static float Advance(char c)
        {
            Glyph g = Get(c);
            return g == null ? kSpace : g.Width + kGap;
        }

        /// <summary>
        /// Draws one centred line. wave lifts and tilts letters in turn, in
        /// fractions of the height; shadow is the drop in the same unit.
        /// </summary>
        public static void Draw(Vector2 centre, float height, string text, Color fill, Color ink,
            float wave = 0f, float shadow = 0.10f)
        {
            float u = height / 6f;
            float x0 = centre.x - Width(text, height) * 0.5f + kStroke * u;
            Color saved = GUI.color;
            Matrix4x4 savedMatrix = GUI.matrix;
            // Whole outline first, so no letter's ink covers its neighbour.
            for (int pass = shadow > 0f ? 0 : 1; pass < 3; pass++)
            {
                float x = x0;
                for (int i = 0; i < text.Length; i++)
                {
                    Glyph g = Get(text[i]);
                    if (g != null)
                    {
                        float phase = Time.unscaledTime * 3.2f - i * 0.55f;
                        float lift = Mathf.Sin(phase) * wave * height;
                        var r = new Rect(x - kPad * u, centre.y - height * 0.5f - kPad * u - lift,
                            (g.Width + 2f * kPad) * u, (6f + 2f * kPad) * u);
                        if (wave > 0f)
                            GUIUtility.RotateAroundPivot(Mathf.Cos(phase) * wave * 50f + (i % 2 == 0 ? -3f : 3f), r.center);
                        if (pass == 0)
                        {
                            r.y += shadow * height;
                            GUI.color = new Color(ink.r * 0.5f, ink.g * 0.5f, ink.b * 0.5f, 0.45f * ink.a * saved.a).linear;
                            GUI.DrawTexture(r, g.Ink);
                        }
                        else
                        {
                            // GUI tints reach the screen raw in linear colour space.
                            GUI.color = (pass == 1 ? ink * saved : fill * saved).linear;
                            GUI.DrawTexture(r, pass == 1 ? g.Ink : g.Fill);
                        }
                        GUI.matrix = savedMatrix;
                    }
                    x += Advance(text[i]) * u;
                }
            }
            GUI.color = saved;
        }

        private static Glyph Get(char c)
        {
            c = char.ToUpperInvariant(c);
            if (s_glyphs.TryGetValue(c, out Glyph g) && (g == null || g.Fill != null))
                return g;
            g = s_strokes.TryGetValue(c, out string def) ? Bake(def) : null;
            s_glyphs[c] = g;
            return g;
        }

        private static Glyph Bake(string def)
        {
            var seg = new List<Vector4>();
            foreach (string stroke in def.Split('|'))
            {
                var pts = new List<Vector2>();
                if (stroke[0] == 'o')
                {
                    string[] p = stroke.Substring(1).Split(',');
                    float from = N(p[4]), to = N(p[5]);
                    int steps = Mathf.CeilToInt(Mathf.Abs(to - from) / 18f);
                    for (int i = 0; i <= steps; i++)
                    {
                        float a = Mathf.Lerp(from, to, i / (float)steps) * Mathf.Deg2Rad;
                        pts.Add(new Vector2(N(p[0]) + Mathf.Cos(a) * N(p[2]), N(p[1]) + Mathf.Sin(a) * N(p[3])));
                    }
                }
                else
                {
                    foreach (string pair in stroke.Split(' '))
                    {
                        string[] p = pair.Split(',');
                        pts.Add(new Vector2(N(p[0]), N(p[1])));
                    }
                }
                for (int i = 0; i + 1 < pts.Count; i++)
                    seg.Add(new Vector4(pts[i].x, pts[i].y, pts[i + 1].x, pts[i + 1].y));
            }
            float width = 0f;
            foreach (Vector4 s in seg)
                width = Mathf.Max(width, Mathf.Max(s.x, s.z));

            int w = Mathf.CeilToInt((width + 2f * kPad) * kPx), h = Mathf.CeilToInt((6f + 2f * kPad) * kPx);
            var fill = new Color32[w * h];
            var ink = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2((x + 0.5f) / kPx - kPad, (y + 0.5f) / kPx - kPad);
                    float best = 99f;
                    for (int i = 0; i < seg.Count; i++)
                    {
                        var a = new Vector2(seg[i].x, seg[i].y);
                        var ab = new Vector2(seg[i].z, seg[i].w) - a;
                        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                        best = Mathf.Min(best, (p - a - ab * t).magnitude);
                    }
                    // Glossy top light and a darker foot, tinted by GUI.color.
                    float tone = Mathf.Lerp(0.80f, 1f, Mathf.Clamp01(p.y / 6f * 1.5f));
                    byte v = (byte)(255f * tone);
                    fill[y * w + x] = new Color32(v, v, v, Cover(kStroke - best));
                    ink[y * w + x] = new Color32(255, 255, 255, Cover(kStroke + kInk - best));
                }
            }
            return new Glyph { Fill = Make(fill, w, h), Ink = Make(ink, w, h), Width = width };
        }

        private static float N(string s)
        {
            return float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        }

        private static byte Cover(float d)
        {
            return (byte)(255f * Mathf.Clamp01(d * kPx * 0.7f + 0.5f));
        }

        private static Texture2D Make(Color32[] px, int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true)
            {
                hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear
            };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
