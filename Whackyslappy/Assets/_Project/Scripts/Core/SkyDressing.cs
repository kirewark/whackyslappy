using UnityEngine;
using UnityEngine.Rendering;

namespace WhackySlappy.Core
{
    /// <summary>
    /// The cartoon sky: one warm-cream sun disc with two stacked halo
    /// rings baked into a single radial texture, chunky billboard clouds
    /// that drift on one wind vector and wrap inside the arena bounds,
    /// and a few dozen pale motes over the meadow. Everything is built
    /// in code — no shader files, no imported assets. The materials use
    /// the engine's always-included "Sprites/Default" shader (unlit,
    /// alpha blended, no fog, Cull Off) through the same build-in-code
    /// pattern as DefaultLitMaterial, so a WebGL build with only stock
    /// shader variants still shows the sky.
    ///
    /// Draw-call budget on the default (High) tier: the old sky was one
    /// merged renderer; the new one is sun (1) + clouds (10, one merged
    /// quad mesh each) + motes (1) = 12 renderers, a net +11 against
    /// the +12 cap. The sun disc is placed from the directional light's
    /// rotation so the disc and the shadows always agree, and the fog
    /// end distance is untouched — Sprites/Default ignores fog, so the
    /// sun stays visible past the fog line.
    /// </summary>
    public static class SkyDressing
    {
        // ---- layout ----
        private const int Seed = 9137;
        private const int CloudCountHigh = 10;
        private const int CloudCountLow = 5;
        private const int CloudQuadsMin = 3;
        private const int CloudQuadsMaxExclusive = 6;
        private const float CloudRingMin = 95f;
        private const float CloudRingMax = 160f;
        private const float CloudYMin = 59f;
        private const float CloudYMax = 76f;
        private const float CloudQuadWidthMin = 12f;
        private const float CloudQuadWidthMax = 22f;
        private const float CloudQuadHeightMin = 6.5f;
        private const float CloudQuadHeightMax = 11f;
        private const float QuadOffsetX = 7f;
        private const float QuadOffsetY = 2.4f;
        private const float QuadOffsetZ = 2f;

        // One shared wind vector for everything airborne; clouds and
        // motes drift slowly along it.
        private static readonly Vector3 WindDirection =
            new Vector3(1f, 0f, 0.35f).normalized;
        private const float CloudWindSpeed = 1.5f;
        private const float MoteWindSpeed = 0.5f;

        // Clouds wrap inside a +-CloudWrapHalf box. They fade over the
        // last CloudFadeBand metres so the jump to the opposite side
        // never pops on screen. The lowest cloud vertex stays above
        // 51 m, clear of the ground and of the photo-mode top-down
        // camera (FloorSize + 5 m).
        private const float CloudWrapHalf = 190f;
        private const float CloudFadeBand = 28f;

        // ---- sun ----
        // The disc sits SunDistance away along the light's opposite
        // direction. The quad is SunQuadSize across; the radial texture
        // maps r = 1 to the quad half-size.
        private const float SunDistance = 300f;
        private const float SunQuadSize = 64f;
        private const float SunCoreInner = 0.185f;
        private const float SunRimOuter = 0.225f;
        private const float SunRimInner = 0.14f;
        private const float Ring1Center = 0.36f;
        private const float Ring1Width = 0.06f;
        private const float Ring1Peak = 0.34f;
        private const float Ring2Center = 0.56f;
        private const float Ring2Width = 0.085f;
        private const float Ring2Peak = 0.2f;
        private static readonly Color SunCoreColor = new Color(1.0f, 0.96f, 0.82f);
        private static readonly Color SunRimColor = new Color(0.93f, 0.82f, 0.58f);
        private static readonly Color SunHaloColor = new Color(1.0f, 0.95f, 0.8f);

        // ---- motes ----
        // Motes are pale crossed-quad specks in one 40 m tile repeated
        // 3x3, drifting near the meadow. They stay above MoteYMin so
        // they never enter the player camera's near plane.
        private const int MotesPerTile = 20;
        private const float MoteTileHalf = 20f;
        private const int MoteTileRepeat = 3;
        private const float MoteYMin = 3.5f;
        private const float MoteYMax = 12f;
        private const float MoteSizeMin = 0.22f;
        private const float MoteSizeMax = 0.42f;
        private const float MoteAlpha = 0.3f;
        private static readonly Color MoteColor = new Color(1.0f, 0.98f, 0.9f);

        // Cloud quads are flat cartoon whites on top fading to this
        // pale blue underneath, with a soft alpha edge.
        private static readonly Color CloudWhiteColor = new Color(1f, 1f, 1f);
        private static readonly Color CloudShadowColor = new Color(0.76f, 0.83f, 0.95f);
        private const float CloudSoftInner = 0.5f;
        private const float CloudSoftOuter = 0.95f;

        // Shared textures and base materials, built once and cached for
        // the process lifetime (they survive scene reloads; only the
        // per-cloud material clones are per Build call).
        private static Texture2D m_sunTexture;
        private static Texture2D m_cloudTexture;
        private static Texture2D m_moteTexture;
        private static Material m_sunMaterial;
        private static Material m_cloudMaterialBase;
        private static Material m_moteMaterial;
        private static bool m_assetsChecked;
        private static bool m_assetsReady;

        /// <summary>
        /// Number of billboard clouds for a quality tier. The low tier
        /// keeps the sun, drops the motes and halves the clouds; the
        /// Off tier keeps only the sun disc.
        /// </summary>
        public static int CloudCountFor(GraphicsQuality.Tier tier)
        {
            switch (tier)
            {
                case GraphicsQuality.Tier.High:
                    return CloudCountHigh;
                case GraphicsQuality.Tier.Low:
                    return CloudCountLow;
                default:
                    return 0;
            }
        }

        /// <summary>Motes drift only on the High tier.</summary>
        public static bool HasMotesFor(GraphicsQuality.Tier tier)
        {
            return tier == GraphicsQuality.Tier.High;
        }

        /// <summary>
        /// Direction from the arena towards the sun disc: opposite the
        /// direction the light travels, so the disc and the shadows it
        /// casts always agree.
        /// </summary>
        public static Vector3 SunDirectionFrom(Quaternion lightRotation)
        {
            return -(lightRotation * Vector3.forward).normalized;
        }

        /// <summary>
        /// Builds the whole sky under parent: sun disc, cloud ring and
        /// (High tier only) motes. Idempotent — while a "SkyDressing"
        /// child exists, a second call does nothing.
        /// </summary>
        public static void Build(GameObject parent, Light sun, GraphicsQuality.Tier tier)
        {
            if (parent == null)
            {
                return;
            }

            if (parent.transform.Find("SkyDressing") != null)
            {
                return;
            }

            if (!EnsureSkyAssets())
            {
                return;
            }

            GameObject root = new GameObject("SkyDressing");
            root.layer = GameLayers.Environment;
            root.transform.SetParent(parent.transform, false);

            System.Random rng = new System.Random(Seed);

            Transform sunTransform = BuildSun(root, sun);

            int cloudCount = CloudCountFor(tier);
            Transform[] cloudTransforms = new Transform[cloudCount];
            Material[] cloudMaterials = new Material[cloudCount];
            for (int i = 0; i < cloudCount; i++)
            {
                cloudTransforms[i] = BuildCloud(root, rng, i);
                cloudMaterials[i] =
                    cloudTransforms[i].GetComponent<MeshRenderer>().sharedMaterial;
            }

            Transform moteTransform =
                HasMotesFor(tier) ? BuildMotes(root, rng) : null;

            root.AddComponent<SkyAnimator>().Init(
                sunTransform, cloudTransforms, cloudMaterials, moteTransform,
                WindDirection * CloudWindSpeed, WindDirection * MoteWindSpeed);
        }

        /// <summary>
        /// The sun disc: one camera-facing quad carrying the radial
        /// core + halo texture, parked along the light's opposite
        /// direction. Unlit, so it reads at the fog distance.
        /// </summary>
        private static Transform BuildSun(GameObject root, Light sun)
        {
            Quaternion lightRotation = sun != null
                ? sun.transform.rotation
                : Quaternion.Euler(50f, -30f, 0f);
            Vector3 sunDirection = SunDirectionFrom(lightRotation);

            GameObject sunGo = new GameObject("SkyDressing_Sun");
            sunGo.layer = GameLayers.Environment;
            sunGo.transform.SetParent(root.transform, false);
            sunGo.transform.position =
                root.transform.position + sunDirection * SunDistance;

            MeshFilter filter = sunGo.AddComponent<MeshFilter>();
            filter.sharedMesh = BuildSunMesh();

            MeshRenderer renderer = sunGo.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = m_sunMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            return sunGo.transform;
        }

        /// <summary>
        /// One chunky cloud: 3-5 overlapping soft quads merged into a
        /// single mesh, so each cloud is exactly one draw call.
        /// </summary>
        private static Transform BuildCloud(GameObject root, System.Random rng, int index)
        {
            float angle = (float)(rng.NextDouble() * 2.0 * System.Math.PI);
            float radius = RandomRange(rng, CloudRingMin, CloudRingMax);
            float height = RandomRange(rng, CloudYMin, CloudYMax);

            GameObject cloud = new GameObject("SkyDressing_Cloud_" + index);
            cloud.layer = GameLayers.Environment;
            cloud.transform.SetParent(root.transform, false);
            cloud.transform.position = new Vector3(
                Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);

            MeshFilter filter = cloud.AddComponent<MeshFilter>();
            filter.sharedMesh = BuildCloudMesh(rng);

            MeshRenderer renderer = cloud.AddComponent<MeshRenderer>();
            // One material instance per cloud so the wrap-edge fade can
            // dim a single cloud without touching its neighbours.
            renderer.sharedMaterial = new Material(m_cloudMaterialBase);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            return cloud.transform;
        }

        /// <summary>
        /// The motes: one mesh of crossed-quad specks tiled 3x3, so the
        /// drifting mesh always covers the arena and the wrap by one
        /// tile period is invisible.
        /// </summary>
        private static Transform BuildMotes(GameObject root, System.Random rng)
        {
            GameObject motesGo = new GameObject("SkyDressing_Motes");
            motesGo.layer = GameLayers.Environment;
            motesGo.transform.SetParent(root.transform, false);

            MeshFilter filter = motesGo.AddComponent<MeshFilter>();
            filter.sharedMesh = BuildMoteMesh(rng);

            MeshRenderer renderer = motesGo.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = m_moteMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            return motesGo.transform;
        }

        /// <summary>
        /// One quad in the local XY plane, facing +Z. The animator
        /// copies the camera rotation onto the renderers, so the disc
        /// always faces the player.
        /// </summary>
        private static Mesh BuildSunMesh()
        {
            float half = SunQuadSize * 0.5f;
            Mesh mesh = new Mesh { name = "SkyDressing_SunMesh" };
            mesh.vertices = new Vector3[]
            {
                new Vector3(-half, -half, 0f),
                new Vector3(half, -half, 0f),
                new Vector3(half, half, 0f),
                new Vector3(-half, half, 0f),
            };
            mesh.uv = new Vector2[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            mesh.colors = SolidWhite(4);
            mesh.triangles = new int[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Merges 3-5 soft quads (seeded sizes and offsets) into the
        /// one mesh of a single cloud.
        /// </summary>
        private static Mesh BuildCloudMesh(System.Random rng)
        {
            int quadCount = rng.Next(CloudQuadsMin, CloudQuadsMaxExclusive);
            int vertexCount = quadCount * 4;
            Vector3[] vertices = new Vector3[vertexCount];
            Vector2[] uvs = new Vector2[vertexCount];
            int[] triangles = new int[quadCount * 6];

            for (int q = 0; q < quadCount; q++)
            {
                float w = RandomRange(rng, CloudQuadWidthMin, CloudQuadWidthMax);
                float h = RandomRange(rng, CloudQuadHeightMin, CloudQuadHeightMax);
                float ox = RandomRange(rng, -QuadOffsetX, QuadOffsetX);
                float oy = RandomRange(rng, -QuadOffsetY, QuadOffsetY);
                float oz = RandomRange(rng, -QuadOffsetZ, QuadOffsetZ);

                int v = q * 4;
                vertices[v] = new Vector3(ox - w * 0.5f, oy - h * 0.5f, oz);
                vertices[v + 1] = new Vector3(ox + w * 0.5f, oy - h * 0.5f, oz);
                vertices[v + 2] = new Vector3(ox + w * 0.5f, oy + h * 0.5f, oz);
                vertices[v + 3] = new Vector3(ox - w * 0.5f, oy + h * 0.5f, oz);

                uvs[v] = new Vector2(0f, 0f);
                uvs[v + 1] = new Vector2(1f, 0f);
                uvs[v + 2] = new Vector2(1f, 1f);
                uvs[v + 3] = new Vector2(0f, 1f);

                int t = q * 6;
                triangles[t] = v;
                triangles[t + 1] = v + 1;
                triangles[t + 2] = v + 2;
                triangles[t + 3] = v;
                triangles[t + 4] = v + 2;
                triangles[t + 5] = v + 3;
            }

            Mesh mesh = new Mesh { name = "SkyDressing_CloudMesh" };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.colors = SolidWhite(vertexCount);
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Motes as crossed quads (one facing +Z, one facing +X) so a
        /// speck never disappears edge-on, one 40 m tile repeated 3x3.
        /// All specks stay above MoteYMin, clear of the player camera.
        /// </summary>
        private static Mesh BuildMoteMesh(System.Random rng)
        {
            Vector3[] centers = new Vector3[MotesPerTile];
            float[] sizes = new float[MotesPerTile];
            for (int i = 0; i < MotesPerTile; i++)
            {
                centers[i] = new Vector3(
                    RandomRange(rng, -MoteTileHalf, MoteTileHalf),
                    RandomRange(rng, MoteYMin, MoteYMax),
                    RandomRange(rng, -MoteTileHalf, MoteTileHalf));
                sizes[i] = RandomRange(rng, MoteSizeMin, MoteSizeMax);
            }

            int tileCopies = MoteTileRepeat * MoteTileRepeat;
            int quadCount = MotesPerTile * 2 * tileCopies;
            Vector3[] vertices = new Vector3[quadCount * 4];
            Vector2[] uvs = new Vector2[quadCount * 4];
            int[] triangles = new int[quadCount * 6];
            int v = 0;
            int t = 0;

            for (int copy = 0; copy < tileCopies; copy++)
            {
                float cx = (copy % MoteTileRepeat - 1) * MoteTileHalf * 2f;
                float cz = (copy / MoteTileRepeat - 1) * MoteTileHalf * 2f;

                for (int i = 0; i < MotesPerTile; i++)
                {
                    Vector3 c = centers[i] + new Vector3(cx, 0f, cz);
                    float s = sizes[i] * 0.5f;

                    // Quad A: vertical, faces +Z.
                    vertices[v] = c + new Vector3(-s, -s, 0f);
                    vertices[v + 1] = c + new Vector3(s, -s, 0f);
                    vertices[v + 2] = c + new Vector3(s, s, 0f);
                    vertices[v + 3] = c + new Vector3(-s, s, 0f);

                    // Quad B: vertical, faces +X (crossed with A).
                    int b = v + 4;
                    vertices[b] = c + new Vector3(0f, -s, -s);
                    vertices[b + 1] = c + new Vector3(0f, -s, s);
                    vertices[b + 2] = c + new Vector3(0f, s, s);
                    vertices[b + 3] = c + new Vector3(0f, s, -s);

                    uvs[v] = new Vector2(0f, 0f);
                    uvs[v + 1] = new Vector2(1f, 0f);
                    uvs[v + 2] = new Vector2(1f, 1f);
                    uvs[v + 3] = new Vector2(0f, 1f);
                    uvs[b] = uvs[v];
                    uvs[b + 1] = uvs[v + 1];
                    uvs[b + 2] = uvs[v + 2];
                    uvs[b + 3] = uvs[v + 3];

                    triangles[t] = v;
                    triangles[t + 1] = v + 1;
                    triangles[t + 2] = v + 2;
                    triangles[t + 3] = v;
                    triangles[t + 4] = v + 2;
                    triangles[t + 5] = v + 3;
                    triangles[t + 6] = b;
                    triangles[t + 7] = b + 1;
                    triangles[t + 8] = b + 2;
                    triangles[t + 9] = b;
                    triangles[t + 10] = b + 2;
                    triangles[t + 11] = b + 3;

                    v += 8;
                    t += 12;
                }
            }

            Mesh mesh = new Mesh { name = "SkyDressing_MoteMesh" };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.colors = SolidWhite(quadCount * 4);
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Radial sun sprite: warm-cream disc with a slightly darker
        /// rim plus two stacked halo rings, straight alpha (the shader
        /// premultiplies it). Generated in code, no texture asset.
        /// </summary>
        private static Texture2D MakeSunTexture()
        {
            const int size = 256;
            Texture2D tex = new Texture2D(size, size);
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);

                    float coreA = 1f - Mathf.SmoothStep(SunCoreInner, SunRimOuter, r);
                    float rimMix = Mathf.SmoothStep(SunRimInner, SunRimOuter, r);
                    float d1 = (r - Ring1Center) / Ring1Width;
                    float d2 = (r - Ring2Center) / Ring2Width;
                    float haloA = Mathf.Clamp01(
                        Ring1Peak * Mathf.Exp(-d1 * d1)
                        + Ring2Peak * Mathf.Exp(-d2 * d2));

                    float a = coreA + haloA * (1f - coreA);
                    Color core = Color.Lerp(SunCoreColor, SunRimColor, rimMix);
                    Color rgb = a > 0.0001f
                        ? (core * coreA + SunHaloColor * (haloA * (1f - coreA))) / a
                        : Color.clear;
                    pixels[y * size + x] = new Color(rgb.r, rgb.g, rgb.b, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        /// <summary>
        /// One soft cloud blob: flat cartoon white on top fading to
        /// pale blue underneath, soft alpha edge, straight alpha.
        /// </summary>
        private static Texture2D MakeCloudTexture()
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size);
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                float v01 = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = 1f - Mathf.SmoothStep(CloudSoftInner, CloudSoftOuter, r);
                    Color col = Color.Lerp(
                        CloudShadowColor, CloudWhiteColor,
                        Mathf.SmoothStep(0.05f, 0.9f, v01));
                    pixels[y * size + x] = new Color(col.r, col.g, col.b, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        /// <summary>Soft pale speck for the motes, straight alpha.</summary>
        private static Texture2D MakeMoteTexture()
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size);
            Color[] pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f;
                    float v = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = (1f - Mathf.SmoothStep(0.1f, 0.95f, r)) * 0.9f;
                    pixels[y * size + x] =
                        new Color(MoteColor.r, MoteColor.g, MoteColor.b, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        /// <summary>
        /// Builds the shared textures and base materials once. The
        /// shader is the engine's always-included "Sprites/Default"
        /// (unlit, alpha blended, no fog, Cull Off), found through the
        /// same Shader.Find fallback the DefaultLitMaterial pattern
        /// uses — no shader file, no imported asset.
        /// </summary>
        private static bool EnsureSkyAssets()
        {
            if (m_assetsChecked)
            {
                return m_assetsReady;
            }

            m_assetsChecked = true;
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                Debug.LogWarning(
                    "SkyDressing: Sprites/Default shader missing; sky dressing skipped.");
                return false;
            }

            m_sunTexture = MakeSunTexture();
            m_cloudTexture = MakeCloudTexture();
            m_moteTexture = MakeMoteTexture();

            m_sunMaterial = new Material(shader)
            {
                mainTexture = m_sunTexture,
                color = Color.white,
            };
            m_cloudMaterialBase = new Material(shader)
            {
                mainTexture = m_cloudTexture,
                color = Color.white,
            };
            m_moteMaterial = new Material(shader)
            {
                mainTexture = m_moteTexture,
                color = new Color(1f, 1f, 1f, MoteAlpha),
            };

            m_assetsReady = true;
            return true;
        }

        private static Color[] SolidWhite(int count)
        {
            Color[] colors = new Color[count];
            for (int i = 0; i < count; i++)
            {
                colors[i] = Color.white;
            }
            return colors;
        }

        private static float RandomRange(System.Random rng, float min, float max)
        {
            return (float)(rng.NextDouble() * (max - min)) + min;
        }

        /// <summary>
        /// Drifts the clouds and motes along the shared wind vector,
        /// wraps them (clouds fade at the wrap edge so nothing pops)
        /// and keeps the sun and cloud billboards facing the camera.
        /// No per-frame allocations.
        /// </summary>
        private sealed class SkyAnimator : MonoBehaviour
        {
            private Transform m_sun;
            private Transform[] m_clouds;
            private Material[] m_cloudMats;
            private Transform m_motes;
            private Vector3 m_cloudWind;
            private Vector3 m_moteWind;
            private Camera m_camera;

            public void Init(Transform sun, Transform[] clouds, Material[] cloudMats,
                Transform motes, Vector3 cloudWind, Vector3 moteWind)
            {
                m_sun = sun;
                m_clouds = clouds;
                m_cloudMats = cloudMats;
                m_motes = motes;
                m_cloudWind = cloudWind;
                m_moteWind = moteWind;
            }

            private void Update()
            {
                float dt = Time.deltaTime;

                for (int i = 0; i < m_clouds.Length; i++)
                {
                    Vector3 p = m_clouds[i].position + m_cloudWind * dt;
                    if (p.x > CloudWrapHalf)
                    {
                        p.x -= CloudWrapHalf * 2f;
                    }
                    else if (p.x < -CloudWrapHalf)
                    {
                        p.x += CloudWrapHalf * 2f;
                    }
                    if (p.z > CloudWrapHalf)
                    {
                        p.z -= CloudWrapHalf * 2f;
                    }
                    else if (p.z < -CloudWrapHalf)
                    {
                        p.z += CloudWrapHalf * 2f;
                    }
                    m_clouds[i].position = p;

                    // Fade towards the wrap edge so the jump to the
                    // opposite side never pops on screen.
                    float fx = Mathf.Clamp01(
                        (CloudWrapHalf - Mathf.Abs(p.x)) / CloudFadeBand);
                    float fz = Mathf.Clamp01(
                        (CloudWrapHalf - Mathf.Abs(p.z)) / CloudFadeBand);
                    m_cloudMats[i].color = new Color(1f, 1f, 1f, fx * fz);
                }

                if (m_motes != null)
                {
                    Vector3 m = m_motes.position + m_moteWind * dt;
                    m.x = WrapTile(m.x);
                    m.z = WrapTile(m.z);
                    m_motes.position = m;
                }
            }

            private void LateUpdate()
            {
                if (m_camera == null)
                {
                    m_camera = Camera.main;
                }
                if (m_camera == null)
                {
                    return;
                }

                Quaternion face = m_camera.transform.rotation;
                m_sun.rotation = face;
                for (int i = 0; i < m_clouds.Length; i++)
                {
                    m_clouds[i].rotation = face;
                }
            }

            /// <summary>
            /// Wraps one axis into the mote tile period. The 3x3 tiling
            /// makes a shift of exactly one period invisible.
            /// </summary>
            private static float WrapTile(float value)
            {
                float span = MoteTileHalf * 2f;
                return Mathf.Repeat(value + MoteTileHalf, span) - MoteTileHalf;
            }
        }
    }
}
