using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Everything outside the arena: rolling hills as one mesh, and mixed
    /// woods (broadleaf, pine, blossom) merged into two renderers.
    /// </summary>
    public static class ParkHorizon
    {
        private const float InnerRadius = 25.5f;
        private const float OuterRadius = 215f;
        private const int Spokes = 144;
        private const int Rings = 34;
        private const int NearTrees = 46;
        private const int FarTrees = 170;

        private static readonly Color LeafDark = new Color(0.16f, 0.40f, 0.20f);
        private static readonly Color LeafLight = new Color(0.52f, 0.76f, 0.26f);
        private static readonly Color PineDark = new Color(0.10f, 0.32f, 0.26f);
        private static readonly Color PineLight = new Color(0.32f, 0.60f, 0.36f);
        private static readonly Color PinkDark = new Color(0.80f, 0.36f, 0.52f);
        private static readonly Color PinkLight = new Color(1.00f, 0.74f, 0.82f);
        private static readonly Color GoldDark = new Color(0.78f, 0.45f, 0.12f);
        private static readonly Color GoldLight = new Color(1.00f, 0.80f, 0.28f);
        private static readonly Color TrunkColor = new Color(0.45f, 0.30f, 0.20f);

        /// <summary>Builds hills and woods once under the arena.</summary>
        public static void Build(GameObject parent)
        {
            if (parent == null || parent.transform.Find("Horizon") != null)
                return;
            var horizon = new GameObject("Horizon");
            horizon.transform.SetParent(parent.transform, false);
            BuildHills(horizon.transform);
            BuildWoods(horizon.transform);
        }

        /// <summary>Leaf colours for tree number i: mostly green, some blossom and gold.</summary>
        internal static void LeafColors(int i, out Color dark, out Color light)
        {
            int k = i % 9;
            if (k == 2 || k == 6) { dark = PinkDark; light = PinkLight; }
            else if (k == 4) { dark = GoldDark; light = GoldLight; }
            else
            {
                float t = (i * 0.37f) % 1f;
                dark = Color.Lerp(LeafDark, new Color(0.22f, 0.46f, 0.16f), t);
                light = Color.Lerp(LeafLight, new Color(0.66f, 0.82f, 0.30f), t);
            }
        }

        private static float Height(float x, float z)
        {
            float r = Mathf.Sqrt(x * x + z * z);
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, 105f, r));
            float big = Mathf.PerlinNoise(x * 0.016f + 40f, z * 0.016f + 40f);
            float small = Mathf.PerlinNoise(x * 0.05f + 90f, z * 0.05f + 90f);
            return -0.12f + rise * (big * big * 27f + small * 4.5f);
        }

        private static void BuildHills(Transform parent)
        {
            Shader shader = Resources.Load<Shader>("Shaders/Ground");
            if (shader == null)
                return;
            int cols = Spokes + 1;
            var verts = new Vector3[(Rings + 1) * cols];
            var normals = new Vector3[verts.Length];
            for (int r = 0; r <= Rings; r++)
            {
                float t = r / (float)Rings;
                float radius = Mathf.Lerp(InnerRadius, OuterRadius, t * t * 0.7f + t * 0.3f);
                for (int c = 0; c < cols; c++)
                {
                    float a = c * Mathf.PI * 2f / Spokes;
                    float x = Mathf.Cos(a) * radius, z = Mathf.Sin(a) * radius;
                    int i = r * cols + c;
                    verts[i] = new Vector3(x, Height(x, z), z);
                    const float E = 0.8f;
                    normals[i] = new Vector3(Height(x - E, z) - Height(x + E, z), 2f * E,
                        Height(x, z - E) - Height(x, z + E)).normalized;
                }
            }
            var tris = new int[Rings * Spokes * 6];
            int n = 0;
            for (int r = 0; r < Rings; r++)
            {
                for (int c = 0; c < Spokes; c++)
                {
                    int i = r * cols + c;
                    tris[n++] = i; tris[n++] = i + 1; tris[n++] = i + cols;
                    tris[n++] = i + 1; tris[n++] = i + cols + 1; tris[n++] = i + cols;
                }
            }
            var mesh = new Mesh { name = "Hills", vertices = verts, normals = normals, triangles = tris };
            mesh.RecalculateBounds();
            var go = new GameObject("Hills");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var draw = go.AddComponent<MeshRenderer>();
            draw.sharedMaterial = new Material(shader);
            draw.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void BuildWoods(Transform parent)
        {
            var rng = new System.Random(4711);
            var near = new FoliageBuilder(11);
            var distant = new FoliageBuilder(12);
            var trunks = new List<CombineInstance>();
            bool low = GraphicsQuality.Level != GraphicsQuality.Tier.High;
            int total = NearTrees + (low ? FarTrees / 2 : FarTrees);
            for (int i = 0; i < total; i++)
            {
                bool close = i < NearTrees;
                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                float r = close
                    ? Mathf.Lerp(33f, 52f, (float)rng.NextDouble())
                    : Mathf.Lerp(55f, 165f, Mathf.Sqrt((float)rng.NextDouble()));
                float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                // Trees stand in groves, with open meadow between them.
                if (Mathf.PerlinNoise(x * 0.035f + 7f, z * 0.035f + 3f) < (close ? 0.36f : 0.42f))
                    continue;
                var foot = new Vector3(x, Height(x, z), z);
                float size = Mathf.Lerp(0.8f, 1.35f, (float)rng.NextDouble());
                bool pine = rng.NextDouble() < 0.42;
                FoliageBuilder into = close ? near : distant;
                float trunkH = pine ? 1.6f * size : 2.4f * size;
                if (pine)
                {
                    into.AddPine(foot + Vector3.up * 0.7f, 8.5f * size, close ? 8 : 5, PineDark, PineLight);
                }
                else
                {
                    LeafColors(rng.Next(0, 40), out Color dark, out Color light);
                    into.AddCrown(foot + Vector3.up * (trunkH + 1.7f * size), 5.2f * size, close ? 48 : 18, dark, light);
                }
                if (r < 90f)
                    trunks.Add(new CombineInstance
                    {
                        mesh = ToonMeshes.Trunk(),
                        transform = Matrix4x4.TRS(foot + Vector3.up * (trunkH * 0.5f), Quaternion.identity,
                            new Vector3(0.55f * size, trunkH * 0.6f, 0.55f * size))
                    });
            }
            near.Build("WoodsNear", parent, true);
            distant.Build("WoodsFar", parent, false);

            var mesh = new Mesh { name = "WoodsTrunks", indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(trunks.ToArray(), true, true);
            var go = new GameObject("WoodsTrunks");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var draw = go.AddComponent<MeshRenderer>();
            draw.shadowCastingMode = ShadowCastingMode.Off;
            Material mat = DefaultLitMaterial.Create();
            if (mat != null)
            {
                mat.color = TrunkColor;
                draw.sharedMaterial = mat;
            }
        }
    }
}
