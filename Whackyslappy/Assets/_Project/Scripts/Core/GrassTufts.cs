using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhackySlappy.Core
{
    /// <summary>
    /// The meadow: tens of thousands of tapered blades plus wild flowers, in a
    /// few merged meshes. Wind, bending and colour happen in the Grass shader.
    /// </summary>
    public static class GrassTufts
    {
        private const int Seed = 20261125;
        private const int ChunksPerSide = 4;
        private const int BladesHigh = 60000;
        private const int BladesLow = 18000;
        private const float FringeShare = 0.18f;   // part of the budget outside the fence
        private const float FringeWidth = 13f;
        private const int BladesPerTuft = 6;
        private const float TuftRadius = 0.16f;
        private const float HeightMin = 0.15f;
        private const float HeightMax = 0.34f;
        private const float WidthMin = 0.030f;
        private const float WidthMax = 0.055f;
        private const int FlowerPatches = 34;
        private const int FlowersPerPatch = 13;

        private static readonly Color[] FlowerColors =
        {
            new Color(1.00f, 0.98f, 0.93f), new Color(1.00f, 0.84f, 0.25f), new Color(1.00f, 0.52f, 0.62f),
            new Color(0.74f, 0.58f, 1.00f), new Color(1.00f, 0.42f, 0.30f)
        };

        private static GameObject s_secondHalf;

        private sealed class Batch
        {
            public readonly List<Vector3> Pos = new List<Vector3>();
            public readonly List<Color32> Col = new List<Color32>();
            public readonly List<Vector2> Root = new List<Vector2>();
            public readonly List<Vector3> Tint = new List<Vector3>();
            public readonly List<int> Tri = new List<int>();
        }

        /// <summary>Blade budget for a graphics tier.</summary>
        public static int BladeCountFor(GraphicsQuality.Tier tier)
        {
            switch (tier)
            {
                case GraphicsQuality.Tier.High: return BladesHigh;
                case GraphicsQuality.Tier.Low: return BladesLow;
                default: return 0;
            }
        }

        /// <summary>Hides half of the blades; used when the game runs slowly.</summary>
        public static void ThinOut()
        {
            if (s_secondHalf != null)
                s_secondHalf.SetActive(false);
        }

        /// <summary>Builds the meadow once under the arena.</summary>
        public static void Build(GameObject parent, GraphicsQuality.Tier tier)
        {
            if (parent == null || parent.transform.Find("GrassTufts") != null)
                return;
            int budget = BladeCountFor(tier);
            Shader shader = Resources.Load<Shader>("Shaders/Grass");
            if (budget == 0 || shader == null)
                return;

            var mat = new Material(shader);
            var rng = new System.Random(Seed);
            var root = new GameObject("GrassTufts");
            root.transform.SetParent(parent.transform, false);
            var halves = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                halves[i] = new GameObject("Half" + i).transform;
                halves[i].SetParent(root.transform, false);
            }
            s_secondHalf = halves[1].gameObject;

            float half = GameBootstrap.FloorHalf + 0.6f;
            float cell = 2f * half / ChunksPerSide;
            int perChunk = Mathf.RoundToInt(budget * (1f - FringeShare)) / (ChunksPerSide * ChunksPerSide * 2);
            for (int part = 0; part < 2; part++)
            {
                for (int cz = 0; cz < ChunksPerSide; cz++)
                {
                    for (int cx = 0; cx < ChunksPerSide; cx++)
                    {
                        var b = new Batch();
                        float x0 = -half + cx * cell, z0 = -half + cz * cell;
                        for (int i = 0; i < perChunk; i += BladesPerTuft)
                            AddTuft(b, rng, x0 + R(rng) * cell, z0 + R(rng) * cell, 1f);
                        Finish(b, halves[part], mat, "Blades");
                    }
                }
                // Taller, looser grass between the path and the hills.
                int fringe = Mathf.RoundToInt(budget * FringeShare * 0.5f);
                for (int side = 0; side < 4; side++)
                {
                    var b = new Batch();
                    float inner = GameBootstrap.FloorHalf + 2.0f;
                    float span = 2f * (inner + FringeWidth);
                    for (int i = 0; i < fringe / 4; i += BladesPerTuft)
                    {
                        float u = (R(rng) - 0.5f) * span;
                        float v = inner + R(rng) * R(rng) * FringeWidth;
                        float x = side < 2 ? u : (side == 2 ? v : -v);
                        float z = side < 2 ? (side == 0 ? v : -v) : u;
                        // The spawn house stands here.
                        if (z > 19f && z < 26f && Mathf.Abs(x) < 2.8f)
                            continue;
                        AddTuft(b, rng, x, z, 1.55f);
                    }
                    Finish(b, halves[part], mat, "Fringe");
                }
            }

            var flowers = new Batch();
            for (int p = 0; p < FlowerPatches; p++)
            {
                float reach = p < 24 ? 18.5f : 28f;
                var c = new Vector2((R(rng) * 2f - 1f) * reach, (R(rng) * 2f - 1f) * reach);
                Color tint = FlowerColors[p % FlowerColors.Length];
                for (int f = 0; f < FlowersPerPatch; f++)
                {
                    float a = R(rng) * 6.283f, d = Mathf.Sqrt(R(rng)) * 1.5f;
                    float x = c.x + Mathf.Cos(a) * d, z = c.y + Mathf.Sin(a) * d;
                    if (Mathf.Abs(x) < 3f && z > 17f)
                        continue;
                    AddFlower(flowers, rng, x, z, tint);
                }
            }
            Finish(flowers, root.transform, mat, "Flowers");
        }

        private static float R(System.Random rng)
        {
            return (float)rng.NextDouble();
        }

        private static void AddTuft(Batch b, System.Random rng, float x, float z, float scale)
        {
            for (int i = 0; i < BladesPerTuft; i++)
            {
                float a = R(rng) * 6.283f;
                float d = R(rng) * TuftRadius * scale;
                float px = x + Mathf.Cos(a) * d, pz = z + Mathf.Sin(a) * d;
                float h = Mathf.Lerp(HeightMin, HeightMax, R(rng) * R(rng) * 0.6f + R(rng) * 0.4f) * scale;
                float w = Mathf.Lerp(WidthMin, WidthMax, R(rng)) * scale;
                // Blades fan outward from the tuft.
                float lean = (0.25f + R(rng) * 0.35f) * h;
                AddBlade(b, px, pz, h, w, R(rng) * 6.283f, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * lean,
                    (byte)rng.Next(256));
            }
        }

        private static void AddBlade(Batch b, float x, float z, float h, float w, float turn, Vector2 lean, byte rnd)
        {
            int v = b.Pos.Count;
            var side = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * (w * 0.5f);
            var foot = new Vector3(x, -0.02f, z);
            Vector3 mid = foot + new Vector3(lean.x * 0.30f, h * 0.55f, lean.y * 0.30f);
            Vector3 tip = foot + new Vector3(lean.x, h, lean.y);
            b.Pos.Add(foot - side); b.Pos.Add(foot + side);
            b.Pos.Add(mid - side * 0.8f); b.Pos.Add(mid + side * 0.8f);
            b.Pos.Add(tip);
            byte half = 128;
            b.Col.Add(new Color32(0, rnd, 0, 255)); b.Col.Add(new Color32(0, rnd, 0, 255));
            b.Col.Add(new Color32(half, rnd, 0, 255)); b.Col.Add(new Color32(half, rnd, 0, 255));
            b.Col.Add(new Color32(255, rnd, 0, 255));
            for (int i = 0; i < 5; i++)
            {
                b.Root.Add(new Vector2(x, z));
                b.Tint.Add(Vector3.zero);
            }
            b.Tri.Add(v); b.Tri.Add(v + 2); b.Tri.Add(v + 1);
            b.Tri.Add(v + 1); b.Tri.Add(v + 2); b.Tri.Add(v + 3);
            b.Tri.Add(v + 2); b.Tri.Add(v + 4); b.Tri.Add(v + 3);
        }

        private static void AddFlower(Batch b, System.Random rng, float x, float z, Color tint)
        {
            float h = 0.24f + R(rng) * 0.16f;
            byte rnd = (byte)rng.Next(256);
            AddBlade(b, x, z, h, 0.022f, R(rng) * 6.283f, Vector2.zero, rnd);
            float size = 0.055f + R(rng) * 0.035f;
            Quaternion tilt = Quaternion.Euler((R(rng) - 0.5f) * 60f, R(rng) * 360f, (R(rng) - 0.5f) * 60f);
            var head = new Vector3(x, h - 0.02f, z);
            var root = new Vector2(x, z);
            Vector3 petal = Linear(Color.Lerp(tint, Color.white, R(rng) * 0.25f));
            for (int k = 0; k < 5; k++)
            {
                float a = k * Mathf.PI * 0.4f;
                Vector3 o = tilt * new Vector3(Mathf.Cos(a), 0.18f, Mathf.Sin(a)) * size;
                Vector3 s = tilt * new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * (size * 0.52f);
                AddQuad(b, head, head + o * 0.65f - s, head + o * 1.2f, head + o * 0.65f + s, petal, root, rnd);
            }
            Vector3 up = tilt * Vector3.up * (size * 0.22f);
            Vector3 ex = tilt * Vector3.right * (size * 0.34f), ez = tilt * Vector3.forward * (size * 0.34f);
            Vector3 heart = Linear(new Color(1f, 0.72f, 0.12f));
            AddQuad(b, head + up - ex, head + up - ez, head + up + ex, head + up + ez, heart, root, rnd);
        }

        private static Vector3 Linear(Color c)
        {
            Color l = c.linear;
            return new Vector3(l.r, l.g, l.b);
        }

        private static void AddQuad(Batch b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3,
            Vector3 tint, Vector2 root, byte rnd)
        {
            int v = b.Pos.Count;
            b.Pos.Add(p0); b.Pos.Add(p1); b.Pos.Add(p2); b.Pos.Add(p3);
            for (int i = 0; i < 4; i++)
            {
                b.Col.Add(new Color32(255, rnd, 255, 255));
                b.Root.Add(root);
                b.Tint.Add(tint);
            }
            b.Tri.Add(v); b.Tri.Add(v + 1); b.Tri.Add(v + 2);
            b.Tri.Add(v); b.Tri.Add(v + 2); b.Tri.Add(v + 3);
        }

        private static void Finish(Batch b, Transform parent, Material mat, string name)
        {
            if (b.Pos.Count == 0)
                return;
            var mesh = new Mesh { name = name };
            if (b.Pos.Count > 65000)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(b.Pos);
            mesh.SetColors(b.Col);
            mesh.SetUVs(0, b.Root);
            mesh.SetUVs(1, b.Tint);
            mesh.SetTriangles(b.Tri, 0);
            mesh.RecalculateBounds();
            Bounds box = mesh.bounds;
            box.Expand(1f);
            mesh.bounds = box;
            mesh.UploadMeshData(true);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var draw = go.AddComponent<MeshRenderer>();
            draw.sharedMaterial = mat;
            draw.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}
