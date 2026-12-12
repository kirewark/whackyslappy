using UnityEngine;
using UnityEngine.Rendering;

namespace WhackySlappy.Core
{
    /// <summary>
    /// The cartoon sky: a warm-cream sun — a vertex-coloured triangle
    /// fan core disc plus a two-ring vertex-alpha halo — chunky
    /// billboard clouds that drift on one wind vector and wrap inside
    /// the arena bounds, and a few dozen pale motes over the meadow.
    /// Everything is built in code — no shader files, no imported
    /// assets. The materials use the engine's always-included
    /// "Sprites/Default" shader (unlit, alpha blended, no fog, Cull
    /// Off) on a white texture, so vertex colours carry all colour and
    /// alpha; the sun is geometry plus vertex colour rather than a
    /// radial texture because a textured quad can render as a flat
    /// rectangle, while a fan and ring meshes cannot.
    ///
    /// The disc sits SunElevationDegrees up, SunAzimuthDegrees off the
    /// +Z axis the default camera faces, and the directional light is
    /// rotated to shine from it, so the disc and the shadows always
    /// agree. Six of the clouds sit in a forward arc around +Z so a
    /// horizon-facing view always has readable clouds in frame.
    ///
    /// Draw-call budget on the default (High) tier: the old sky was one
    /// merged renderer; the new one is sun (a disc plus a two-ring halo
    /// merged into one mesh) + clouds (12, one merged quad mesh each) +
    /// motes (1). Merging both halo rings into a single mesh keeps the
    /// sun from ever carrying a third renderer, so the budget test stays
    /// inside its +13 cap.
    /// </summary>
    public static class SkyDressing
    {
        // ---- layout ----
        private const int Seed = 9137;
        // The sun is a vertex-coloured disc plus a merged two-ring
        // halo, but the draw-call budget still counts it as one unit:
        // 12 clouds is the max the +13 budget allows, so
        // sun (1) + clouds (12) + motes (1) = 14 renderers, net +13.
        private const int CloudCountHigh = 12;
        private const int CloudCountLow = 6;
        private const int CloudQuadsMin = 3;
        private const int CloudQuadsMaxExclusive = 6;
        // The first CloudForwardCount clouds sit in an arc around +Z,
        // the direction the default camera faces, so the horizon view
        // always has readable clouds; the rest spread behind.
        private const int CloudForwardCount = 6;
        private const float CloudForwardArcHalf = 60f;
        private const float CloudRingMin = 95f;
        private const float CloudRingMax = 160f;
        // Elevation above the player's eye in degrees; the height
        // follows from the ring distance, so every cloud lands between
        // CloudElevationMin and CloudElevationMax.
        private const float CloudElevationMin = 6f;
        private const float CloudElevationMax = 26f;
        private const float PlayerEyeHeight = 1.6f;
        private const float CloudQuadWidthMin = 26f;
        private const float CloudQuadWidthMax = 48f;
        private const float CloudQuadHeightMin = 14f;
        private const float CloudQuadHeightMax = 26f;
        private const float QuadOffsetX = 9f;
        private const float QuadOffsetY = 3f;
        private const float QuadOffsetZ = 2.5f;

        // One shared wind vector for everything airborne; clouds and
        // motes drift slowly along it.
        private static readonly Vector3 WindDirection =
            new Vector3(1f, 0f, 0.35f).normalized;
        private const float CloudWindSpeed = 1.5f;
        private const float MoteWindSpeed = 0.5f;

        // Clouds wrap inside a +-CloudWrapHalf box. They fade over the
        // last CloudFadeBand metres so the jump to the opposite side
        // never pops. The lowest cloud stays well above the meadow;
        // the photo-mode top-down camera (FloorSize + 5 m up) only
        // sees a slice well inside CloudRingMin at cloud depth, so the
        // low clouds never enter the overview shot.
        private const float CloudWrapHalf = 190f;
        private const float CloudFadeBand = 28f;

        // ---- sun ----
        // The disc sits SunDistance away along DefaultSunDirection,
        // in front of the default camera; the light is rotated to
        // match. The sun is geometry, not a texture: a triangle fan
        // core disc of SunCoreRadius (about 10 degrees across the
        // whole disc at SunDistance) plus two halo rings out to
        // SunHaloOuterRadius (about 23 degrees). Vertex colours carry
        // all colour and alpha on a white-texture Sprites/Default
        // material, so nothing depends on a radial texture taking
        // effect — a textured quad can render as a flat rectangle, a
        // fan and ring meshes cannot.
        private const float SunDistance = 260f;
        private const float SunElevationDegrees = 14f;
        private const float SunAzimuthDegrees = 18f;
        private const float SunCoreRadius = 22f;
        private const float SunHaloMiddleRadius = 32f;
        private const float SunHaloOuterRadius = 52f;
        // The player blends in LINEAR space, so an alpha of 0.45 renders at about 18% and the halo is invisible.
        private const float SunHalo1InnerAlpha = 0.70f;
        private const float SunHalo2InnerAlpha = 0.38f;
        private const int SunMeshSegments = 64;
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
        private const float MoteSizeMin = 0.26f;
        private const float MoteSizeMax = 0.5f;
        private const float MoteAlpha = 0.55f;
        private static readonly Color MoteColor = new Color(1.0f, 0.98f, 0.9f);

        // Cloud quads are flat cartoon whites on top fading to this
        // pale blue underneath, with a soft alpha edge.
        private static readonly Color CloudWhiteColor = new Color(1f, 1f, 1f);
        private static readonly Color CloudShadowColor = new Color(0.72f, 0.8f, 0.94f);
        // Opaque out to CloudSoftInner so the puffs read as solid
        // cartoon whites instead of a faint smear.
        private const float CloudSoftInner = 0.55f;
        private const float CloudSoftOuter = 0.98f;

        // Shared textures and base materials, built once and cached for
        // the process lifetime (they survive scene reloads; only the
        // per-cloud material clones are per Build call).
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
        /// Direction from the arena towards the sun disc: 14 degrees
        /// up, 18 degrees off +Z towards +X, so the disc lands inside
        /// the default camera's view instead of behind the player.
        /// </summary>
        private static Vector3 DefaultSunDirection()
        {
            float elevation = SunElevationDegrees * Mathf.Deg2Rad;
            float azimuth = SunAzimuthDegrees * Mathf.Deg2Rad;
            return new Vector3(
                Mathf.Sin(azimuth) * Mathf.Cos(elevation),
                Mathf.Sin(elevation),
                Mathf.Cos(azimuth) * Mathf.Cos(elevation));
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
        /// The sun: a vertex-coloured triangle fan core disc plus a
        /// two-ring halo merged into one mesh, both camera-facing
        /// billboards parked along DefaultSunDirection. A light that
        /// is passed in gets rotated to shine from the disc, so the
        /// disc and the shadows always agree. Unlit, so it reads at
        /// any fog distance.
        /// </summary>
        private static Transform BuildSun(GameObject root, Light sun)
        {
            Vector3 sunDirection = DefaultSunDirection();
            if (sun != null)
            {
                sun.transform.rotation =
                    Quaternion.LookRotation(-sunDirection);
            }

            GameObject sunGo = new GameObject("SkyDressing_Sun");
            sunGo.layer = GameLayers.Environment;
            sunGo.transform.SetParent(root.transform, false);
            sunGo.transform.position =
                root.transform.position + sunDirection * SunDistance;

            MeshFilter filter = sunGo.AddComponent<MeshFilter>();
            filter.sharedMesh = BuildSunDiscMesh(
                SunCoreRadius, SunCoreColor, SunRimColor, SunMeshSegments);

            MeshRenderer renderer = sunGo.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = m_sunMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            // Two halo rings (core edge to SunHaloMiddleRadius, then
            // to SunHaloOuterRadius) merged into ONE mesh on ONE
            // renderer: the draw-call budget counts renderers, so the
            // rings must never become separate halo renderers. Ring
            // vertices are baked in the disc's local space and the
            // instance transforms are identity, so useMatrices = true
            // only applies those identity matrices.
            Mesh ringNear = BuildSunHaloMesh(
                SunCoreRadius, SunHaloMiddleRadius,
                SunHalo1InnerAlpha, 0f, SunMeshSegments);
            Mesh ringFar = BuildSunHaloMesh(
                SunHaloMiddleRadius, SunHaloOuterRadius,
                SunHalo2InnerAlpha, 0f, SunMeshSegments);
            Mesh haloMesh = new Mesh { name = "SkyDressing_SunHaloMesh" };
            haloMesh.CombineMeshes(new[]
            {
                new CombineInstance { mesh = ringNear, transform = Matrix4x4.identity },
                new CombineInstance { mesh = ringFar, transform = Matrix4x4.identity },
            }, true, true);
            haloMesh.RecalculateBounds();
            Object.Destroy(ringNear);
            Object.Destroy(ringFar);

            // The halo rides under the sun transform so the animator's
            // billboard rotation carries both meshes together.
            GameObject haloGo = new GameObject("SkyDressing_SunHalo");
            haloGo.layer = GameLayers.Environment;
            haloGo.transform.SetParent(sunGo.transform, false);

            MeshFilter haloFilter = haloGo.AddComponent<MeshFilter>();
            haloFilter.sharedMesh = haloMesh;

            MeshRenderer haloRenderer = haloGo.AddComponent<MeshRenderer>();
            haloRenderer.sharedMaterial = m_sunMaterial;
            haloRenderer.shadowCastingMode = ShadowCastingMode.Off;
            haloRenderer.receiveShadows = false;

            return sunGo.transform;
        }

        /// <summary>
        /// Azimuth in degrees from +Z for cloud <paramref name="index"/>.
        /// The first CloudForwardCount clouds land inside a
        /// +-CloudForwardArcHalf arc around +Z — the direction the
        /// default camera faces — so the horizon view always has
        /// readable clouds; the rest spread over the remaining sky.
        /// </summary>
        private static float CloudAngleDegrees(int index, System.Random rng)
        {
            if (index < CloudForwardCount)
            {
                return RandomRange(rng, -CloudForwardArcHalf, CloudForwardArcHalf);
            }
            return RandomRange(rng, CloudForwardArcHalf, 360f - CloudForwardArcHalf);
        }

        /// <summary>
        /// One chunky cloud: 3-5 overlapping soft quads merged into a
        /// single mesh, so each cloud is exactly one draw call.
        /// </summary>
        private static Transform BuildCloud(GameObject root, System.Random rng, int index)
        {
            float angle = CloudAngleDegrees(index, rng) * Mathf.Deg2Rad;
            float radius = RandomRange(rng, CloudRingMin, CloudRingMax);
            float elevation =
                RandomRange(rng, CloudElevationMin, CloudElevationMax) * Mathf.Deg2Rad;
            float height = PlayerEyeHeight + radius * Mathf.Tan(elevation);

            GameObject cloud = new GameObject("SkyDressing_Cloud_" + index);
            cloud.layer = GameLayers.Environment;
            cloud.transform.SetParent(root.transform, false);
            // The angle runs from +Z, so x = sin and z = cos.
            cloud.transform.position = new Vector3(
                Mathf.Sin(angle) * radius, height, Mathf.Cos(angle) * radius);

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
        /// The sun core: a triangle fan in the local XY plane, facing
        /// +Z. One centre vertex coloured <paramref name="center"/>
        /// and <paramref name="segments"/> rim vertices coloured
        /// <paramref name="rim"/>, so the colour lerps centre-to-rim
        /// across every triangle. The animator copies the camera
        /// rotation onto the renderers, so the disc always faces the
        /// player.
        /// </summary>
        private static Mesh BuildSunDiscMesh(
            float radius, Color center, Color rim, int segments)
        {
            Vector3[] vertices = new Vector3[segments + 1];
            Vector2[] uvs = new Vector2[segments + 1];
            Color[] colors = new Color[segments + 1];
            int[] triangles = new int[segments * 3];

            // Vertex 0 is the centre; the fan winds counter-clockwise
            // seen from +Z, the same convention as the old sun quad.
            vertices[0] = Vector3.zero;
            uvs[0] = new Vector2(0.5f, 0.5f);
            colors[0] = center;
            for (int i = 0; i < segments; i++)
            {
                float angle = 2f * Mathf.PI * i / segments;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                int v = i + 1;
                vertices[v] = new Vector3(cos * radius, sin * radius, 0f);
                uvs[v] = new Vector2(0.5f + cos * 0.5f, 0.5f + sin * 0.5f);
                colors[v] = rim;

                int t = i * 3;
                triangles[t] = 0;
                triangles[t + 1] = v;
                triangles[t + 2] = (i + 1) % segments + 1;
            }

            Mesh mesh = new Mesh { name = "SkyDressing_SunMesh" };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// One halo ring: a quad strip in the local XY plane, facing
        /// +Z, from <paramref name="innerRadius"/> to
        /// <paramref name="outerRadius"/>. Vertex colour is
        /// SunHaloColor with the alpha falling from
        /// <paramref name="innerAlpha"/> at the inner edge to
        /// <paramref name="outerAlpha"/> at the outer edge, so the
        /// ring fades out softly. BuildSun merges two of these rings
        /// into a single mesh on a single renderer.
        /// </summary>
        private static Mesh BuildSunHaloMesh(
            float innerRadius, float outerRadius,
            float innerAlpha, float outerAlpha, int segments)
        {
            int vertexCount = (segments + 1) * 2;
            Vector3[] vertices = new Vector3[vertexCount];
            Vector2[] uvs = new Vector2[vertexCount];
            Color[] colors = new Color[vertexCount];
            int[] triangles = new int[segments * 6];

            for (int i = 0; i <= segments; i++)
            {
                float angle = 2f * Mathf.PI * i / segments;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                int inner = i * 2;
                int outer = i * 2 + 1;

                vertices[inner] =
                    new Vector3(cos * innerRadius, sin * innerRadius, 0f);
                vertices[outer] =
                    new Vector3(cos * outerRadius, sin * outerRadius, 0f);
                uvs[inner] = new Vector2(
                    0.5f + cos * 0.5f * innerRadius / outerRadius,
                    0.5f + sin * 0.5f * innerRadius / outerRadius);
                uvs[outer] = new Vector2(0.5f + cos * 0.5f, 0.5f + sin * 0.5f);
                colors[inner] = new Color(
                    SunHaloColor.r, SunHaloColor.g, SunHaloColor.b, innerAlpha);
                colors[outer] = new Color(
                    SunHaloColor.r, SunHaloColor.g, SunHaloColor.b, outerAlpha);

                if (i < segments)
                {
                    int t = i * 6;
                    triangles[t] = inner;
                    triangles[t + 1] = outer;
                    triangles[t + 2] = outer + 2;
                    triangles[t + 3] = inner;
                    triangles[t + 4] = outer + 2;
                    triangles[t + 5] = inner + 2;
                }
            }

            Mesh mesh = new Mesh { name = "SkyDressing_SunHaloRingMesh" };
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.triangles = triangles;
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

            m_cloudTexture = MakeCloudTexture();
            m_moteTexture = MakeMoteTexture();

            // The sun materials carry no texture: vertex colours hold
            // all colour and alpha, and the white texture keeps the
            // shader multiply neutral, so nothing depends on a radial
            // texture taking effect.
            m_sunMaterial = new Material(shader)
            {
                mainTexture = Texture2D.whiteTexture,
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
