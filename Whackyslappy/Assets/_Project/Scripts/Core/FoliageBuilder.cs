using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Collects leaf clumps for many tree crowns into one mesh. The Foliage
    /// shader opens each clump toward the viewer, which gives the soft,
    /// hand-painted crown look without any imported texture.
    /// </summary>
    public class FoliageBuilder
    {
        private readonly List<Vector3> m_pos = new List<Vector3>();
        private readonly List<Vector3> m_normal = new List<Vector3>();
        private readonly List<Color> m_color = new List<Color>();
        private readonly List<Vector2> m_uv = new List<Vector2>();
        private readonly List<Vector2> m_size = new List<Vector2>();
        private readonly System.Random m_rng;

        private static Material s_material;

        /// <summary>Same seed, same trees.</summary>
        public FoliageBuilder(int seed)
        {
            m_rng = new System.Random(seed);
        }

        private float Rand(float a, float b)
        {
            return a + (float)m_rng.NextDouble() * (b - a);
        }

        /// <summary>Adds one round mass of leaves.</summary>
        public void AddPuff(Vector3 centre, float radius, float squash, int clumps, float clumpSize,
            Vector3 crownCentre, Color dark, Color light)
        {
            for (int i = 0; i < clumps; i++)
            {
                // Even spread over the ball (golden spiral), then jitter.
                float y = 1f - 2f * (i + 0.5f) / clumps;
                float ring = Mathf.Sqrt(1f - y * y);
                float a = i * 2.39996f + Rand(-0.25f, 0.25f);
                var dir = new Vector3(Mathf.Cos(a) * ring, y, Mathf.Sin(a) * ring);
                bool inner = i % 6 == 0;
                float r = radius * (inner ? 0.45f : Rand(0.80f, 1.0f));
                Vector3 p = centre + new Vector3(dir.x * r, dir.y * r * squash, dir.z * r);
                Vector3 outward = (p - crownCentre).normalized;
                Vector3 n = (dir * 0.6f + outward * 0.5f + Vector3.up * 0.12f).normalized;
                float shade = Mathf.Clamp01(0.45f + outward.y * 0.40f + Rand(-0.18f, 0.18f));
                Color c = Color.Lerp(dark, light, inner ? 0f : shade).linear;
                c.a = inner ? 0f : Mathf.Clamp01(0.45f + outward.y * 0.55f);
                AddClump(p, n, c, clumpSize * Rand(0.8f, 1.2f), Rand(0f, 1f));
            }
        }

        private void AddClump(Vector3 p, Vector3 n, Color c, float half, float phase)
        {
            for (int k = 0; k < 4; k++)
            {
                m_pos.Add(p);
                m_normal.Add(n);
                m_color.Add(c);
                m_uv.Add(new Vector2(k == 1 || k == 2 ? 1f : 0f, k >= 2 ? 1f : 0f));
                m_size.Add(new Vector2(half, phase));
            }
        }

        /// <summary>Round broadleaf crown made of overlapping puffs.</summary>
        public void AddCrown(Vector3 centre, float width, int detail, Color dark, Color light)
        {
            float r = width * 0.5f;
            float clump = r * (detail > 60 ? 0.30f : 0.42f);
            AddPuff(centre, r * 0.72f, 0.92f, detail, clump, centre, dark, light);
            int side = detail > 60 ? 6 : 4;
            float turn = Rand(0f, 6f);
            for (int i = 0; i < side; i++)
            {
                float a = turn + i * Mathf.PI * 2f / side;
                var off = new Vector3(Mathf.Cos(a) * r * 0.62f, Rand(-0.32f, 0.12f) * r, Mathf.Sin(a) * r * 0.62f);
                AddPuff(centre + off, r * Rand(0.40f, 0.54f), 0.88f, detail / 3, clump * 0.9f, centre, dark, light);
            }
            AddPuff(centre + new Vector3(Rand(-0.2f, 0.2f) * r, r * 0.62f, Rand(-0.2f, 0.2f) * r),
                r * 0.50f, 0.85f, detail / 3, clump * 0.9f, centre, dark, light);
        }

        /// <summary>Layered conifer.</summary>
        public void AddPine(Vector3 foot, float height, int layers, Color dark, Color light)
        {
            for (int i = 0; i < layers; i++)
            {
                float t = i / (float)(layers - 1);
                float r = Mathf.Lerp(0.30f, 0.06f, t) * height;
                Vector3 c = foot + Vector3.up * Mathf.Lerp(0.18f, 0.95f, t) * height;
                AddPuff(c, r, 0.45f, Mathf.RoundToInt(Mathf.Lerp(12f, 4f, t)), Mathf.Max(r * 0.55f, height * 0.05f),
                    c - Vector3.up * r, dark, Color.Lerp(dark, light, 0.4f + 0.6f * t));
            }
        }

        /// <summary>Creates the renderer that holds everything added so far.</summary>
        public GameObject Build(string name, Transform parent, bool shadows)
        {
            Material mat = SharedMaterial();
            if (mat == null || m_pos.Count == 0)
                return null;
            var tris = new int[m_pos.Count / 4 * 6];
            for (int q = 0; q < m_pos.Count / 4; q++)
            {
                int v = q * 4, t = q * 6;
                tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2;
                tris[t + 3] = v; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
            }
            var mesh = new Mesh { name = name };
            if (m_pos.Count > 65000)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(m_pos);
            mesh.SetNormals(m_normal);
            mesh.SetColors(m_color);
            mesh.SetUVs(0, m_uv);
            mesh.SetUVs(1, m_size);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            Bounds b = mesh.bounds;
            b.Expand(3f);
            mesh.bounds = b;

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var draw = go.AddComponent<MeshRenderer>();
            draw.sharedMaterial = mat;
            draw.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        private static Material SharedMaterial()
        {
            if (s_material != null)
                return s_material;
            Shader shader = Resources.Load<Shader>("Shaders/Foliage");
            if (shader == null)
                return null;
            s_material = new Material(shader) { mainTexture = LeafMask() };
            return s_material;
        }

        /// <summary>A sprig of pointed leaves: alpha = shape, red = leaf brightness.</summary>
        private static Texture2D LeafMask()
        {
            const int Size = 128;
            const int Leaves = 13;
            var rng = new System.Random(77);
            var px = new Color[Size * Size];
            for (int i = 0; i < px.Length; i++)
                px[i] = new Color(0.5f, 0f, 0f, 0f);
            for (int l = 0; l < Leaves; l++)
            {
                float a = l * 2.39996f;
                float dist = 0.62f * Mathf.Sqrt((l + 0.3f) / Leaves);
                var c = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * dist;
                float turn = a + ((float)rng.NextDouble() - 0.5f) * 1.2f;
                float cs = Mathf.Cos(turn), sn = Mathf.Sin(turn);
                float tone = (float)rng.NextDouble();
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        float dx = (x + 0.5f) / Size * 2f - 1f - c.x;
                        float dy = (y + 0.5f) / Size * 2f - 1f - c.y;
                        float u = (dx * cs + dy * sn) / 0.36f;
                        float v = (-dx * sn + dy * cs) / 0.19f;
                        // Pointed oval: width shrinks faster toward the tip.
                        float edge = 1f - Mathf.Abs(u) - v * v * 0.9f;
                        float alpha = Mathf.Clamp01(edge * 5f + 0.4f);
                        if (alpha <= px[y * Size + x].a * 0.99f && alpha < 0.5f)
                            continue;
                        if (alpha > 0.02f)
                            px[y * Size + x] = new Color(Mathf.Clamp01(tone + v * 0.25f), 0f, 0f,
                                Mathf.Max(alpha, px[y * Size + x].a));
                    }
                }
            }
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true)
            {
                name = "LeafMask", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            tex.SetPixels(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
