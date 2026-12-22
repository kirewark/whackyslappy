using UnityEngine;
using UnityEngine.Rendering;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Builds the arena's event set dressing outside the fence: north-edge
    /// bunting, hay bales, barrels, a painted centre ring, and a scoreboard
    /// sign with chalk-mark "writing". Pure decoration; every part is a
    /// collider-less, shadow-less Environment prop, merged by
    /// EnvironmentBuilder.CombineInto. Called once by EnvironmentBuilder
    /// right after ArenaProps.Build.
    /// </summary>
    public static class ArenaDressing
    {
        // Five shared colours so CombineInto's colour buckets stay cheap:
        // everything merges into at most one chunk per colour.
        private static readonly Color FlagRed = new Color(0.85f, 0.22f, 0.20f);
        private static readonly Color FlagYellow = new Color(0.98f, 0.78f, 0.25f);
        private static readonly Color FlagBlue = new Color(0.25f, 0.45f, 0.85f);
        private static readonly Color Wood = new Color(0.62f, 0.45f, 0.28f);
        private static readonly Color Chalk = new Color(0.95f, 0.95f, 0.92f);

        // The scoreboard's dark face is the one sanctioned sixth colour:
        // a single part, so a single extra chunk at most.
        private static readonly Color BoardFace = new Color(0.13f, 0.13f, 0.16f);

        // Bunting runs outside the north fence (floor edge at z = 20).
        private const float BuntZ = 21.2f;
        private const float BuntHalfSpan = 9f;
        private const float PostHeight = 3.4f;
        private const float PostDiameter = 0.14f;
        private const int FlagCount = 9;
        private const float FlagStep = 2.25f;
        private const float CordTopY = 3.25f;
        private const float CordSag = 0.55f;
        private const float FlagWidth = 0.42f;
        private const float FlagHeight = 0.30f;

        /// <summary>
        /// Creates the whole dressing under one "ArenaDressing" child of the
        /// arena root and chunks it. Idempotent: a second call is a no-op.
        /// </summary>
        public static void Build(GameObject arenaRoot)
        {
            if (arenaRoot == null)
                return;
            if (arenaRoot.transform.Find("ArenaDressing") != null)
                return;

            GameObject root = new GameObject("ArenaDressing");
            root.transform.SetParent(arenaRoot.transform, false);
            root.layer = GameLayers.Environment;

            Material wood = MakeColour(Wood);
            Material chalk = MakeColour(Chalk);
            Material boardFace = MakeColour(BoardFace);
            Material[] flagMats =
            {
                MakeColour(FlagRed),
                MakeColour(FlagYellow),
                MakeColour(FlagBlue),
            };

            BuildBunting(root.transform, wood, flagMats);
            BuildHayBales(root.transform, wood);
            BuildBarrels(root.transform, wood);
            BuildCentreRing(root.transform, chalk);
            BuildScoreboard(root.transform, wood, boardFace, chalk);

            // One chunk per colour (six buckets at most), same deal
            // SkyDressing does with its cloud lumps.
            EnvironmentBuilder.CombineInto(arenaRoot, "ArenaDressing",
                false, "Dress_");

            // CombineInto turns the chunk's cast shadows off but leaves
            // receiveShadows at its default; enforce both so no dressing
            // piece takes or throws a shadow.
            MeshRenderer[] renderers = root.GetComponentsInChildren<MeshRenderer>();
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].shadowCastingMode = ShadowCastingMode.Off;
                renderers[i].receiveShadows = false;
            }
        }

        // Bunting: two posts at x = +/-9 with nine pennants strung on a
        // sagging cord between them, all outside the north fence.
        private static void BuildBunting(Transform parent, Material wood,
            Material[] flagMats)
        {
            // Unity's cylinder primitive is 1 m wide and 2 m tall, so the
            // y scale is half the wanted height (same idiom as ArenaProps).
            AddPrimitive(parent, PrimitiveType.Cylinder, "Dress_Bunting_PostL",
                new Vector3(-BuntHalfSpan, PostHeight * 0.5f, BuntZ),
                new Vector3(PostDiameter, PostHeight * 0.5f, PostDiameter),
                Vector3.zero, wood);
            AddPrimitive(parent, PrimitiveType.Cylinder, "Dress_Bunting_PostR",
                new Vector3(BuntHalfSpan, PostHeight * 0.5f, BuntZ),
                new Vector3(PostDiameter, PostHeight * 0.5f, PostDiameter),
                Vector3.zero, wood);

            // One pennant mesh built in code and reused nine times. Built
            // in the local YZ plane with its normals pinned to -X; the
            // per-flag -90 deg yaw puts that pinned normal at world -Z,
            // facing the arena, and lands the pennant width on world X.
            // Doubled winding like ImpactBurst so no side is ever culled;
            // normals stay pinned because RecalculateNormals would average
            // the mirrored winding down to nothing.
            Mesh pennant = BuildPennantMesh();
            for (int i = 0; i < FlagCount; i++)
            {
                float x = -BuntHalfSpan + i * FlagStep;
                float cordY = SagY(x);
                AddMeshPart(parent, "Dress_Bunting_Flag" + i, pennant,
                    new Vector3(x, cordY - FlagHeight * 0.5f, BuntZ),
                    new Vector3(0f, -90f, 0f), flagMats[i % flagMats.Length]);
            }

            // The cord itself: three straight boxes sampling the same sag
            // curve at x = -9/-3/3/9, tilted about Z to join the samples.
            float[] edgeXs =
            {
                -BuntHalfSpan, -BuntHalfSpan / 3f,
                BuntHalfSpan / 3f, BuntHalfSpan,
            };
            for (int i = 0; i < edgeXs.Length - 1; i++)
            {
                float x0 = edgeXs[i], x1 = edgeXs[i + 1];
                float y0 = SagY(x0), y1 = SagY(x1);
                float dx = x1 - x0, dy = y1 - y0;
                float len = Mathf.Sqrt(dx * dx + dy * dy) + 0.06f;
                float tiltDeg = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                AddPrimitive(parent, PrimitiveType.Cube, "Dress_Bunting_Cord" + i,
                    new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, BuntZ),
                    new Vector3(len, 0.03f, 0.03f),
                    new Vector3(0f, 0f, tiltDeg), wood);
            }
        }

        // Sag curve of the bunting cord: ends at CordTopY, middle sags
        // CordSag below it (parabola through the post tops).
        private static float SagY(float x)
        {
            float t = x / BuntHalfSpan;
            return CordTopY - CordSag * (1f - t * t);
        }

        // Downward pennant: 0.42 m along local Z, 0.30 m tall, top edge at
        // +0.15 so the flag object sits with its top on the cord.
        private static Mesh BuildPennantMesh()
        {
            Mesh mesh = new Mesh();
            mesh.vertices = new Vector3[]
            {
                new Vector3(0f, FlagHeight * 0.5f, -FlagWidth * 0.5f),
                new Vector3(0f, FlagHeight * 0.5f, FlagWidth * 0.5f),
                new Vector3(0f, -FlagHeight * 0.5f, 0f),
            };
            mesh.triangles = new int[] { 0, 1, 2, 0, 2, 1 };
            mesh.normals = new Vector3[]
            {
                Vector3.left, Vector3.left, Vector3.left,
            };
            mesh.RecalculateBounds();
            return mesh;
        }

        // Four stacked-looking hay bales in the meadow outside the fence,
        // yawed off-axis so they read as casually dumped.
        private static void BuildHayBales(Transform parent, Material wood)
        {
            Vector3[] centres =
            {
                new Vector3(-24f, 0.35f, 9f),
                new Vector3(24.5f, 0.35f, -7f),
                new Vector3(18f, 0.35f, 24.5f),
                new Vector3(-17f, 0.35f, -24.5f),
            };
            float[] yaws = { 15f, 40f, 70f, 110f };
            Material straw = DefaultLitMaterial.Create();
            if (straw != null)
                straw.color = new Color(0.96f, 0.78f, 0.36f);
            for (int i = 0; i < centres.Length; i++)
            {
                AddPrimitive(parent, PrimitiveType.Cube, "Dress_HayBale" + i,
                    centres[i], new Vector3(1.2f, 0.7f, 0.7f),
                    new Vector3(0f, yaws[i], 0f), straw != null ? straw : wood);
            }
        }

        // Three barrels, again outside the fence line, never near the
        // south spawn-house strip (x in [-4,4], z < -18 stays clear).
        private static void BuildBarrels(Transform parent, Material wood)
        {
            Vector3[] centres =
            {
                new Vector3(-26f, 0.45f, -15f),
                new Vector3(26.5f, 0.45f, 13f),
                new Vector3(11f, 0.45f, 26f),
            };
            for (int i = 0; i < centres.Length; i++)
            {
                AddPrimitive(parent, PrimitiveType.Cylinder, "Dress_Barrel" + i,
                    centres[i], new Vector3(0.62f, 0.45f, 0.62f),
                    Vector3.zero, wood);
            }
        }

        // Painted centre circle: a flat chalk annulus just above the floor.
        private static void BuildCentreRing(Transform parent, Material chalk)
        {
            AddMeshPart(parent, "Dress_CentreRing", BuildCentreRingMesh(),
                new Vector3(0f, 0.012f, 0f), Vector3.zero, chalk);
        }

        // Flat annulus in the XZ plane, 32 segments, normals pinned up.
        // Mirrored winding again so the ring is never culled from one side.
        private static Mesh BuildCentreRingMesh()
        {
            const int Segments = 32;
            const float OuterR = 3.0f;
            const float InnerR = 2.85f;

            Vector3[] verts = new Vector3[Segments * 2];
            Vector3[] norms = new Vector3[Segments * 2];
            for (int i = 0; i < Segments; i++)
            {
                float a = 2f * Mathf.PI * i / Segments;
                float c = Mathf.Cos(a), s = Mathf.Sin(a);
                verts[i * 2] = new Vector3(c * OuterR, 0f, s * OuterR);
                verts[i * 2 + 1] = new Vector3(c * InnerR, 0f, s * InnerR);
                norms[i * 2] = Vector3.up;
                norms[i * 2 + 1] = Vector3.up;
            }

            int[] tris = new int[Segments * 12];
            int t = 0;
            for (int i = 0; i < Segments; i++)
            {
                int o = i * 2;
                int n = o + 1;
                int o2 = ((i + 1) % Segments) * 2;
                int n2 = o2 + 1;
                tris[t++] = o; tris[t++] = o2; tris[t++] = n2;
                tris[t++] = o; tris[t++] = n2; tris[t++] = n;
                tris[t++] = o; tris[t++] = n2; tris[t++] = o2;
                tris[t++] = o; tris[t++] = n; tris[t++] = n2;
            }

            Mesh mesh = new Mesh();
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        // Scoreboard on the north fence, facing -z into the arena. The
        // "writing" is three plain chalk bars: no font, no TextMesh,
        // no textures, on purpose.
        private static void BuildScoreboard(Transform parent, Material wood,
            Material face, Material chalk)
        {
            AddPrimitive(parent, PrimitiveType.Cube, "Dress_Scoreboard_Board",
                new Vector3(0f, 2.25f, 20.9f), new Vector3(3.4f, 1.4f, 0.12f),
                Vector3.zero, wood);
            AddPrimitive(parent, PrimitiveType.Cube, "Dress_Scoreboard_Face",
                new Vector3(0f, 2.25f, 20.83f), new Vector3(3.2f, 1.2f, 0.02f),
                Vector3.zero, face);

            // Three lines of fake writing, stacked top-down inside the
            // dark panel (panel spans y 1.65..2.85).
            float markZ = 20.81f;
            Vector3[] marks =
            {
                new Vector3(0f, 2.62f, markZ),
                new Vector3(0f, 2.30f, markZ),
                new Vector3(0f, 1.98f, markZ),
            };
            Vector3[] markSizes =
            {
                new Vector3(2.2f, 0.10f, 0.02f),
                new Vector3(1.6f, 0.10f, 0.02f),
                new Vector3(1.6f, 0.10f, 0.02f),
            };
            for (int i = 0; i < marks.Length; i++)
            {
                AddPrimitive(parent, PrimitiveType.Cube,
                    "Dress_Scoreboard_Mark" + i, marks[i], markSizes[i],
                    Vector3.zero, chalk);
            }
        }

        // One material per colour, all from the shared lit fallback so
        // every part answers to DefaultLit exactly like ArenaProps does.
        private static Material MakeColour(Color color)
        {
            Material mat = DefaultLitMaterial.Create();
            if (mat != null)
                mat.color = color;
            return mat;
        }

        private static void AddPrimitive(Transform parent, PrimitiveType type,
            string name, Vector3 position, Vector3 scale,
            Vector3 eulerAngles, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = scale;
            go.transform.localEulerAngles = eulerAngles;
            FinishPart(go, mat);
        }

        private static void AddMeshPart(Transform parent, string name,
            Mesh mesh, Vector3 position, Vector3 eulerAngles, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localEulerAngles = eulerAngles;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>();
            FinishPart(go, mat);
        }

        // Common part contract: Environment layer, no collider, no
        // shadows, one shared material (each builder keeps its own copy
        // of this helper, same as ArenaProps / ParkHorizon do).
        private static void FinishPart(GameObject go, Material mat)
        {
            go.layer = GameLayers.Environment;

            Collider col = go.GetComponent<Collider>();
            if (col != null)
                Object.DestroyImmediate(col);

            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer == null)
                return;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (mat != null)
                renderer.material = mat;
        }
    }
}
