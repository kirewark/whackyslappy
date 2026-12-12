using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Builds the cartoon atmosphere for the arena: solid sky colour on the
    /// cameras, trilight ambient light, soft horizon-matching linear fog, a
    /// warm sun, a procedural grass texture on the floor, a big visual-only
    /// meadow ground plane with a mown-path border, in-arena cartoon props
    /// (ArenaProps) and a distant hill and tree horizon (ParkHorizon). The
    /// sky is a plain camera clear colour: the earlier emission-keyword
    /// gradient dome rendered BLACK in WebGL builds (runtime-created shader
    /// variants get stripped) and hid the clear colour, so it is gone.
    /// Called once by GameBootstrap after the
    /// floor exists. Safe to call twice: settings are re-applied and objects
    /// are not duplicated.
    /// </summary>
    public static class EnvironmentBuilder
    {
        // Tuning values live here as constants because a static builder
        // has no Inspector (same style as GameBootstrap.FloorSize).
        // Sky and fog are deliberately CLOSE but not identical: fog is
        // the horizon haze band, the camera clear colour the sky just
        // above it — close enough that fogged geometry melts into the
        // sky without a visible seam. No skybox material and no sky
        // dome: the earlier emission-keyword dome created a shader
        // variant WebGL builds strip, rendering BLACK over the clear
        // colour.
        // Cheerful cartoon daylight: a brighter, warmer blue zenith —
        // the old mid-blue read as flat empty fog — over a warm pale
        // horizon haze, so the cloud dressing (SkyDressing) reads as a
        // sunny sky. HorizonHaze stays CLOSE to SkyColor (rule above:
        // fogged geometry melts in without a seam; still no skybox and
        // no sky dome).
        private static readonly Color SkyColor = new Color(0.56f, 0.74f, 0.95f);
        private static readonly Color HorizonHaze = new Color(0.80f, 0.86f, 0.92f);
        private static readonly Color AmbientSky = new Color(0.46f, 0.56f, 0.70f);
        // Ambient trilight: ground bounce is a PALE BLUE-GREY, not the
        // old warm brown — the old dark warm ground colour made cloud
        // undersides, NPC chins and fence-rail undersides read mud-brown.
        // Equator neutral, sky unchanged.
        private static readonly Color AmbientEquator = new Color(0.60f, 0.61f, 0.60f);
        private static readonly Color AmbientGround = new Color(0.46f, 0.49f, 0.52f);
        private static readonly Color SunColor = new Color(1.0f, 0.92f, 0.80f);
        // V9 warm pass: turf bands, flecks and the meadow plane move a
        // little warmer and yellower so the field reads as sunlit
        // meadow instead of flat mid-green (VISUAL_PASS V9 turf).
        private static readonly Color GrassLightGreen = new Color(0.48f, 0.70f, 0.28f);
        private static readonly Color GrassDarkGreen = new Color(0.42f, 0.64f, 0.24f);
        private static readonly Color FleckLight = new Color(0.60f, 0.80f, 0.32f);
        private static readonly Color FleckDark = new Color(0.36f, 0.54f, 0.20f);
        private static readonly Color MeadowColor = new Color(0.42f, 0.62f, 0.24f);
        private static readonly Color PathColor = new Color(0.60f, 0.45f, 0.28f);
        // Spawn-house palette (Phase 3): a shack just outside the south
        // arena edge that NPCs walk out of. The door panel is almost pure
        // black so it reads as a dark opening even unlit from inside.
        private static readonly Color HouseWallColor = new Color(0.62f, 0.46f, 0.32f);
        private static readonly Color HouseRoofColor = new Color(0.36f, 0.22f, 0.18f);
        private static readonly Color DoorBlackColor = new Color(0.03f, 0.03f, 0.03f);

        /// <summary>
        /// Point just inside the spawn-house doorway where NPCs appear
        /// (y is the usual NPC body spawn height). Stays zero when no
        /// spawn house was built, which is how NpcSpawner knows to fall
        /// back to random spawns in isolated tests.
        /// </summary>
        public static Vector3 SpawnDoorPosition { get; private set; }

        /// <summary>
        /// Unit forward NPCs face at SpawnDoorPosition: out of the house
        /// and into the arena. Zero until the spawn house is built.
        /// </summary>
        public static Vector3 SpawnDoorForward { get; private set; }

        // Fog spans the park: near props stay crisp, far geometry melts
        // into the haze. The end is pulled out to 240 m because the sky
        // dressing (clouds, sun disc) sits at 120-190 m: the far clouds
        // blend into the haze instead of ending in a hard edge.
        private const float FogStart = 25f;
        private const float FogEnd = 240f;
        // Far plane for every camera: covers the sky dressing (clouds at
        // 120..190 m, sun disc at 220 m); ground past it is far beyond
        // the fog end (opaque at 240 m) so any clipping is invisible.
        private const float CameraFarPlane = 500f;
        private const float SunIntensity = 0.85f;
        // With fog end at 240 m the plane edge must stay fogged out:
        // 800 m wide, so even its corners (~566 m) sit past the fog.
        private const float GroundPlaneSize = 800f;
        // One grass texture tile spans 8 m of world, so the light/dark
        // mowing bands baked two-per-tile are about 4 m wide in world space.
        private const float GrassTileWorldSize = 8f;

        // V9 field patches: six small, very soft colour patches on the
        // arena floor so the field never reads as one flat green. Each
        // patch is a squashed cylinder (the ParkHorizon MeadowPatch
        // pattern); the CombineInto call in Build merges all six into
        // ONE mesh with ONE material: 1 draw call total. The slab is
        // 4 cm tall and centred on the floor top (y = 0): top face at
        // +0.02, bottom face at -0.02 buried in the floor. No face is
        // coplanar with the floor top, so nothing z-fights.
        //
        // Layout: deterministic, exact 60 degree angular slots (no
        // jitter), ring distance 9..13 m, disc radius 2.5..4.0 m.
        // Non-overlap proof: two points 60 degrees apart on ring radii
        // a, b in [9,13] are sqrt(a^2+b^2-a*b) >= 9.0 m apart (the
        // expression is minimised at a = b = 9), and the largest radius
        // sum is 4.0 + 4.0 = 8.0 m, so EVERY pair keeps an edge gap of
        // at least 1.0 m. The farthest disc edge is 13 + 4 = 17 m from
        // the centre: inside the 20 m floor half and >= 2.4 m clear of
        // the fence line (0.6 m inside the wall face).
        private const int FieldPatchCount = 6;
        // Ring distance (m from the arena centre) and disc radius (m)
        // per patch; index = angular slot (i * 60 degrees). Must stay
        // FieldPatchCount long. Ring distance stays in 9..13 m and the
        // radius in 2.5..4.0 m so the proof above holds.
        private static readonly float[] FieldPatchRingDist =
            new float[] { 9f, 13f, 10f, 12f, 9.5f, 11f };
        private static readonly float[] FieldPatchRadius =
            new float[] { 4f, 2.5f, 3.5f, 3f, 4f, 3f };
        private const float FieldPatchY = 0f;            // slab centre = floor top
        private const float FieldPatchThick = 0.04f;     // world slab height
        private const float FieldPatchEdgeMargin = 0.5f; // whole disc stays inside the floor
        // Soft tonal shift, not a stain: +0.03 per channel over the
        // light mow band (0.48, 0.70, 0.28), so each disc reads as a
        // slightly different patch of turf, not a stain.
        private static readonly Color FieldPatchColor = new Color(0.51f, 0.73f, 0.31f);

        /// <summary>
        /// Applies sky, ambient and fog settings, and adds the grass floor
        /// look, the meadow ground plane, a path border, the soft field
        /// patches, the NPC spawn house and the horizon under arenaRoot.
        /// </summary>
        public static void Build(GameObject arenaRoot)
        {
            ApplySky(arenaRoot);
            ApplyAmbientAndFog();
            Light sunLight = EnsureSun(arenaRoot);
            ApplyFloorLook(arenaRoot);
            CreateGroundPlane(arenaRoot);
            CreatePathBorder(arenaRoot);
            CreateFieldPatches(arenaRoot);
            GrassTufts.Build(arenaRoot, GraphicsQuality.Level);
            ArenaProps.Build(arenaRoot);
            ArenaDressing.Build(arenaRoot);
            ParkHorizon.Build(arenaRoot);

            // Small NPC spawn house just outside the south floor edge;
            // publishes the doorway point for NpcSpawner. It is not a
            // CombineInto root below, so the prop chunker ignores it.
            BuildSpawnHouse(arenaRoot.transform, GameBootstrap.FloorHalf);

            // Phase 3a: batching is off, so merge same-colour props into
            // chunks once every builder above has run; grass is already chunked.
            CombineInto(arenaRoot, "PathBorder", true, "PathStrip_");
            // The six field patches share one colour, so this merges
            // them into ONE chunk with ONE material: 1 draw call total.
            // The "_" prefix keeps the merged chunk ("FieldPatches_
            // Chunk0") from re-matching on a second Build call.
            CombineInto(arenaRoot, "FieldPatches", false, "FieldPatch_");
            CombineInto(arenaRoot, "ArenaProps", false,
                "FencePost", "FenceRail", "FlowerStem", "Flower_");
            CombineInto(arenaRoot, "ArenaProps", true, "Tree_");
            CombineInto(arenaRoot, "Horizon", true, "MeadowPatch");
            CombineInto(arenaRoot, "Horizon", false, "TreeTrunk");

            // The cartoon sky: a sun disc + halo aligned with the
            // light's own rotation, chunky billboard clouds drifting on
            // one wind vector (wrapping inside the arena, faded at the
            // wrap edge), and motes near the meadow on the High tier.
            // Each cloud is one merged mesh, so the whole sky stays
            // inside its draw-call budget and outside the CombineInto
            // chunking above.
            SkyDressing.Build(arenaRoot, sunLight, GraphicsQuality.Level);
        }

        /// <summary>
        /// Removes any skybox material and makes every camera clear to a
        /// single plain sky colour. No dome mesh, no emission keyword,
        /// no extra shader variant — a WebGL build with only the stock
        /// lit variant still shows the clear colour. Far planes are
        /// raised to CameraFarPlane so the horizon and the sky dressing
        /// never clip.
        /// </summary>
        private static void ApplySky(GameObject arenaRoot)
        {
            RenderSettings.skybox = null;

            Camera[] cameras = Camera.allCameras;
            for (int i = 0; i < cameras.Length; i++)
            {
                cameras[i].clearFlags = CameraClearFlags.SolidColor;
                cameras[i].backgroundColor = SkyColor;
                if (cameras[i].farClipPlane < CameraFarPlane)
                    cameras[i].farClipPlane = CameraFarPlane;
            }
        }

        /// <summary>
        /// Trilight ambient light plus linear fog. The fog colour is
        /// close to the camera clear colour, so the hills and the 800 m
        /// meadow plane fade out before
        /// their edges ever show against the sky.
        /// </summary>
        private static void ApplyAmbientAndFog()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = AmbientSky;
            RenderSettings.ambientEquatorColor = AmbientEquator;
            RenderSettings.ambientGroundColor = AmbientGround;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = HorizonHaze;
            RenderSettings.fogStartDistance = FogStart;
            RenderSettings.fogEndDistance = FogEnd;
        }

        /// <summary>
        /// Creates the warm directional sun if none exists, otherwise
        /// only re-tunes the existing one. Parented under arenaRoot.
        /// Returns the light so callers (the sky dressing) can align
        /// their own visuals with the shadows it casts.
        /// </summary>
        private static Light EnsureSun(GameObject arenaRoot)
        {
            Light sun = Object.FindAnyObjectByType<Light>();
            if (sun == null || sun.type != LightType.Directional)
            {
                var sunObj = new GameObject("Sun");
                sunObj.transform.SetParent(arenaRoot.transform, false);
                sunObj.transform.position = new Vector3(0f, 10f, 0f);
                sunObj.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
                sun = sunObj.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.shadows = LightShadows.Soft;
            }

            sun.color = SunColor;
            sun.intensity = SunIntensity;
            return sun;
        }

        /// <summary>
        /// Replaces the floor's texture with procedural grass (base greens,
        /// blade flecks and faint mowing bands). Only the renderer material
        /// is touched; the collider and size stay as-is.
        /// </summary>
        private static void ApplyFloorLook(GameObject arenaRoot)
        {
            Transform floorTf = arenaRoot.transform.Find("Floor");
            if (floorTf == null)
            {
                Debug.LogWarning("[EnvironmentBuilder] Floor object not found; skipped grass texture.");
                return;
            }

            var floorRenderer = floorTf.GetComponent<MeshRenderer>();
            if (floorRenderer == null)
                return;

            // renderer.material gives a per-object instance, so the shared
            // primitive material is never modified (repo material pattern).
            Material floorMat = floorRenderer.material;
            floorMat.mainTexture = MakeGrassTexture();
            // GrassTileWorldSize (8 m) spans one tile, so flecks and the
            // ~4 m mowing bands keep the same world size on any arena size.
            floorMat.mainTextureScale = new Vector2(
                GameBootstrap.FloorSize / GrassTileWorldSize,
                GameBootstrap.FloorSize / GrassTileWorldSize);
        }

        /// <summary>
        /// 128x128 procedural grass tile: the two cartoon greens alternate
        /// as faint full-tile mowing bands (two per tile), a smooth seeded
        /// value-noise blotch adds large-scale variation, and random light
        /// or dark flecks read as blades. Fully deterministic; the noise
        /// grid indices wrap so the tile is seamless.
        /// </summary>
        private static Texture2D MakeGrassTexture()
        {
            const int Size = 128;
            const int BlotchCells = 8;

            var rng = new System.Random(20261125);
            var blotch = new float[BlotchCells, BlotchCells];
            for (int by = 0; by < BlotchCells; by++)
                for (int bx = 0; bx < BlotchCells; bx++)
                    blotch[bx, by] = (float)rng.NextDouble();

            var tex = new Texture2D(Size, Size, TextureFormat.RGB24, true);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Repeat;

            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    // Two mowing bands per tile: hard edges read as a
                    // mown-lawn stripe in the cartoon palette.
                    bool lightBand = ((int)(x * 2f / Size)) % 2 == 0;
                    Color c = lightBand ? GrassLightGreen : GrassDarkGreen;

                    float b = SampleTilingNoise(blotch, BlotchCells, x, y, Size) - 0.5f;
                    c += new Color(b, b, b, 0f) * 0.12f;

                    double r = rng.NextDouble();
                    if (r < 0.12)
                        c = Color.Lerp(c, FleckLight, 0.45f);
                    else if (r > 0.88)
                        c = Color.Lerp(c, FleckDark, 0.45f);

                    pixels[y * Size + x] = c;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        /// <summary>
        /// Bilinear sample of a small seeded random grid whose indices wrap
        /// at the grid edge, so the noise tiles seamlessly across the whole
        /// texture (Mathf.PerlinNoise alone does not tile at small scales).
        /// </summary>
        private static float SampleTilingNoise(float[,] values, int cells, int x, int y, int size)
        {
            float gx = x * (cells / (float)size);
            float gy = y * (cells / (float)size);
            int x0 = Mathf.FloorToInt(gx) % cells;
            int y0 = Mathf.FloorToInt(gy) % cells;
            int x1 = (x0 + 1) % cells;
            int y1 = (y0 + 1) % cells;

            float tx = gx - Mathf.FloorToInt(gx);
            float ty = gy - Mathf.FloorToInt(gy);
            tx = tx * tx * (3f - 2f * tx); // smoothstep so blotches have no creases
            ty = ty * ty * (3f - 2f * ty);

            float a = Mathf.Lerp(values[x0, y0], values[x1, y0], tx);
            float b = Mathf.Lerp(values[x0, y1], values[x1, y1], tx);
            return Mathf.Lerp(a, b, ty);
        }

        /// <summary>
        /// Wide plain meadow-green plane (no texture: low contrast, so the
        /// tiled grass inside the arena reads as a mown lawn). Visual only:
        /// its collider is removed and its top face sits just under the
        /// floor top (y = -0.05). 800 m wide so its far edge sits well
        /// beyond the fog end (200 m) and never shows a hard line.
        /// </summary>
        private static void CreateGroundPlane(GameObject arenaRoot)
        {
            // Guard against a second call duplicating the plane.
            if (arenaRoot.transform.Find("GroundPlane") != null)
                return;

            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "GroundPlane";
            ground.transform.SetParent(arenaRoot.transform, false);
            ground.transform.position = new Vector3(0f, -0.1f, 0f);
            ground.transform.localScale = new Vector3(GroundPlaneSize, 0.1f, GroundPlaneSize);

            // DestroyImmediate: this runs at scene init, before the first
            // physics step, so the huge BoxCollider must be gone at once.
            var groundCollider = ground.GetComponent<Collider>();
            if (groundCollider != null)
                Object.DestroyImmediate(groundCollider);

            // Standard-shader base from DefaultLitMaterial (repo pattern: no
            // Shader.Find, no copy of the primitive's stripped built-in).
            var mat = DefaultLitMaterial.Create();
            if (mat != null)
            {
                mat.color = MeadowColor;
                ground.GetComponent<MeshRenderer>().material = mat;
            }
        }

        /// <summary>
        /// Thin warm-brown mown-path strip hugging the arena edge, sitting
        /// above the meadow plane and below the floor top. Visual only:
        /// every collider is destroyed and the four strips share one
        /// material instance.
        /// </summary>
        private static void CreatePathBorder(GameObject arenaRoot)
        {
            if (arenaRoot.transform.Find("PathBorder") != null)
                return;

            var border = new GameObject("PathBorder");
            border.transform.SetParent(arenaRoot.transform, false);

            var half = GameBootstrap.FloorHalf;
            const float Offset = 1.1f; // strip centre distance from the arena edge
            const float Width = 1.4f;
            const float StripY = -0.03f; // below the floor top (0), above the meadow (-0.05)

            Vector3[] positions =
            {
                new Vector3(0f, StripY, half + Offset), new Vector3(0f, StripY, -(half + Offset)),
                new Vector3(half + Offset, StripY, 0f), new Vector3(-(half + Offset), StripY, 0f)
            };
            Vector3[] scales =
            {
                new Vector3(GameBootstrap.FloorSize + 2f * Width, 0.05f, Width),
                new Vector3(GameBootstrap.FloorSize + 2f * Width, 0.05f, Width),
                new Vector3(Width, 0.05f, GameBootstrap.FloorSize),
                new Vector3(Width, 0.05f, GameBootstrap.FloorSize)
            };

            Material pathMat = DefaultLitMaterial.Create();
            if (pathMat != null)
                pathMat.color = PathColor;

            for (int i = 0; i < 4; i++)
            {
                var strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
                strip.name = "PathStrip_" + i;
                strip.transform.SetParent(border.transform, false);
                strip.transform.position = positions[i];
                strip.transform.localScale = scales[i];

                var stripCollider = strip.GetComponent<Collider>();
                if (stripCollider != null)
                    Object.DestroyImmediate(stripCollider);

                if (pathMat != null)
                    strip.GetComponent<MeshRenderer>().material = pathMat;
            }
        }

        /// <summary>
        /// V9: six small, very soft colour patches on the arena floor so
        /// the field never reads as one flat green. Each patch is a
        /// squashed cylinder (the ParkHorizon MeadowPatch pattern) in an
        /// exact 60 degree ring 9-13 m from the arena centre; the tables
        /// above prove no two discs overlap. Visual only: colliders
        /// are destroyed, shadows stay off, and the whole disc is kept
        /// inside the arena square. Build merges the six into ONE mesh
        /// with ONE material (1 draw call) via CombineInto.
        /// </summary>
        private static void CreateFieldPatches(GameObject arenaRoot)
        {
            if (arenaRoot == null)
                return;
            if (arenaRoot.transform.Find("FieldPatches") != null)
                return;

            var patches = new GameObject("FieldPatches");
            patches.transform.SetParent(arenaRoot.transform, false);

            // One material instance for all six discs; CombineInto
            // buckets them by colour into a single merged chunk.
            Material patchMat = DefaultLitMaterial.Create();
            if (patchMat != null)
                patchMat.color = FieldPatchColor;

            float half = GameBootstrap.FloorHalf;

            for (int i = 0; i < FieldPatchCount; i++)
            {
                // Exact 60 degree angular slot; ring distance and disc
                // radius come from the tables above. The worst-case pair
                // distance (9.0 m) minus the worst-case radius sum
                // (8.0 m) keeps every pair at least 1.0 m apart, so no
                // two discs overlap for any table values.
                float angle = i * (Mathf.PI * 2f / FieldPatchCount);
                float dist = FieldPatchRingDist[i];
                float r = FieldPatchRadius[i];
                float cx = Mathf.Cos(angle) * dist;
                float cz = Mathf.Sin(angle) * dist;

                // Clamp against the arena SQUARE (rule: max(|x|,|z|)
                // plus radius plus margin), never one axis alone: the
                // whole disc stays on the floor, off the path border.
                // Never fires with the table values (farthest edge is
                // 15 m, the tightest limit is 15.5 m); kept as a guard.
                float limit = half - FieldPatchEdgeMargin - r;
                cx = Mathf.Clamp(cx, -limit, limit);
                cz = Mathf.Clamp(cz, -limit, limit);

                var patch = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                patch.name = "FieldPatch_" + i;
                patch.transform.SetParent(patches.transform, false);
                patch.transform.position = new Vector3(cx, FieldPatchY, cz);
                // Native cylinder is 2 m tall, so scale.y is half the
                // world height: the slab spans y -0.02 .. +0.02 around
                // the floor top (y = 0); the buried half is hidden by
                // the floor and no face is coplanar with it.
                patch.transform.localScale = new Vector3(
                    r * 2f, FieldPatchThick * 0.5f, r * 2f);

                var patchCollider = patch.GetComponent<Collider>();
                if (patchCollider != null)
                    Object.DestroyImmediate(patchCollider);

                if (patchMat != null)
                    patch.GetComponent<MeshRenderer>().sharedMaterial = patchMat;
            }
        }

        /// <summary>
        /// Merges matching-name MeshRenderers into one chunk per distinct
        /// (colour, texture) pair, one DefaultLitMaterial each (1 draw
        /// call per chunk). Prop tints are shared constants, so plain
        /// props still bucket by colour alone; textured props (tree bark,
        /// canopy) carry their pattern and tiling onto the chunk. These
        /// groups wrap the camera; colliders stay on their objects.
        /// Random-tint props (rocks, hills, canopies) are left out.
        /// Untested in the Unity editor (Roslyn-compiled).
        /// </summary>
        internal static void CombineInto(GameObject arenaRoot,
            string childRootName, bool shadowsOn, params string[] prefixes)
        {
            Transform childRoot = arenaRoot.transform.Find(childRootName);
            if (childRoot == null) return;
            var buckets = new List<List<MeshRenderer>>();
            var colors = new List<Color>();
            var textures = new List<Texture>();
            var scales = new List<Vector2>();
            var layers = new List<int>();
            foreach (var r in childRoot.GetComponentsInChildren<MeshRenderer>(false))
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || r.sharedMaterial == null)
                    continue;
                bool match = false;
                foreach (var p in prefixes)
                    if (r.name.StartsWith(p, System.StringComparison.Ordinal))
                    { match = true; break; }
                if (!match) continue;
                int gi = -1;
                for (int c = 0; c < colors.Count; c++)
                    if (colors[c] == r.sharedMaterial.color &&
                        textures[c] == r.sharedMaterial.mainTexture)
                    { gi = c; break; }
                if (gi < 0)
                {
                    gi = colors.Count;
                    colors.Add(r.sharedMaterial.color);
                    textures.Add(r.sharedMaterial.mainTexture);
                    scales.Add(r.sharedMaterial.mainTextureScale);
                    layers.Add(r.gameObject.layer);
                    buckets.Add(new List<MeshRenderer>());
                }
                buckets[gi].Add(r);
            }
            for (int gi = 0; gi < buckets.Count; gi++)
            {
                var group = buckets[gi];
                var instances = new CombineInstance[group.Count];
                int vertexCount = 0;
                for (int i = 0; i < group.Count; i++)
                {
                    var mr = group[i];
                    var mf = mr.GetComponent<MeshFilter>();
                    instances[i] = new CombineInstance
                    {
                        mesh = mf.sharedMesh,
                        transform = mr.transform.localToWorldMatrix
                    };
                    vertexCount += mf.sharedMesh.vertexCount;
                    if (mr.GetComponent<Collider>() == null)
                        Object.DestroyImmediate(mr.gameObject);
                    else
                    {
                        Object.DestroyImmediate(mf);
                        Object.DestroyImmediate(mr);
                    }
                }
                var mesh = new Mesh { name = childRootName + "_Chunk" + gi };
                if (vertexCount > 65000)
                    mesh.indexFormat = IndexFormat.UInt32;
                mesh.CombineMeshes(instances, true, true);
                mesh.RecalculateBounds();
                var chunk = new GameObject(childRootName + "_Chunk" + gi);
                chunk.transform.SetParent(childRoot, false);
                chunk.layer = layers[gi];
                chunk.AddComponent<MeshFilter>().sharedMesh = mesh;
                var chunkRenderer = chunk.AddComponent<MeshRenderer>();
                Material chunkMat = DefaultLitMaterial.Create();
                if (chunkMat != null)
                {
                    chunkMat.color = colors[gi];
                    if (textures[gi] != null)
                    {
                        // Textured chunks (tree bark / canopy) keep the
                        // pattern and its tiling from the bucket sources.
                        chunkMat.mainTexture = textures[gi];
                        chunkMat.mainTextureScale = scales[gi];
                    }
                }
                chunkRenderer.sharedMaterial = chunkMat;
                chunkRenderer.shadowCastingMode =
                    shadowsOn ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
        }

        // ------------------------------------------------------------------
        // NPC spawn house (Phase 3)
        // ------------------------------------------------------------------

        private const float HouseWidth = 4.4f;        // outer x extent (m)
        private const float HouseDepth = 4.4f;        // outer z extent (m)
        private const float HouseWallThick = 0.3f;    // wall slab thickness (m)
        private const float HouseWallHeight = 3.0f;   // wall height (m)
        private const float HouseDoorWidth = 2.0f;    // doorway gap width (m)
        private const float HouseDoorHeight = 2.6f;   // doorway panel height (m)

        // Doorway statics must not leak across play sessions when the
        // editor skips domain reload (same pattern as NpcController).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSpawnDoorStatics()
        {
            SpawnDoorPosition = Vector3.zero;
            SpawnDoorForward = Vector3.zero;
        }

        /// <summary>
        /// Builds a small shack just outside the south arena floor edge,
        /// centred at x = 0, z = floorHalf + 2.5 and facing -Z into the
        /// arena. Its front face sits flush against the invisible blocker
        /// wall ring, so an NPC walking out of the doorway steps straight
        /// onto the floor. Walls, floor and roof are on the Environment
        /// layer, which the layer matrix collides with the NPC layer, so
        /// NPCs are funnelled to the single doorway. The almost black
        /// door panel plugs that gap visually and carries the box
        /// collider on the PlayerBlocker layer: per the matrix that
        /// layer collides with the Player only, so the door is solid for
        /// the player and a ghost for NPCs, which walk through it into
        /// the arena. Publishes SpawnDoorPosition / SpawnDoorForward for
        /// NpcSpawner.
        /// </summary>
        private static void BuildSpawnHouse(Transform root, float floorHalf)
        {
            if (root == null || root.Find("SpawnHouse") != null)
                return;

            var house = new GameObject("SpawnHouse");
            house.transform.SetParent(root, false);
            float centreZ = floorHalf + 2.5f;
            // Front wall centre z: the front face lands at floorHalf +
            // the 0.3 m blocker wall thickness, touching its outer side.
            float frontWallZ = centreZ - HouseDepth * 0.5f + HouseWallThick * 0.5f;
            float sideX = HouseWidth * 0.5f - HouseWallThick * 0.5f;

            // Dirt floor slab; its top face is level with the arena floor.
            AddHouseBox(house.transform, "SpawnHouse_Floor",
                new Vector3(0f, -0.25f, centreZ),
                new Vector3(HouseWidth, 0.5f, HouseDepth),
                PathColor, GameLayers.Environment);

            // Side walls run the full depth; the back wall butts between.
            AddHouseBox(house.transform, "SpawnHouse_Wall_SideL",
                new Vector3(-sideX, HouseWallHeight * 0.5f, centreZ),
                new Vector3(HouseWallThick, HouseWallHeight, HouseDepth),
                HouseWallColor, GameLayers.Environment);
            AddHouseBox(house.transform, "SpawnHouse_Wall_SideR",
                new Vector3(sideX, HouseWallHeight * 0.5f, centreZ),
                new Vector3(HouseWallThick, HouseWallHeight, HouseDepth),
                HouseWallColor, GameLayers.Environment);
            AddHouseBox(house.transform, "SpawnHouse_Wall_Back",
                new Vector3(0f, HouseWallHeight * 0.5f,
                    centreZ + HouseDepth * 0.5f - HouseWallThick * 0.5f),
                new Vector3(HouseWidth - 2f * HouseWallThick, HouseWallHeight,
                    HouseWallThick),
                HouseWallColor, GameLayers.Environment);

            // Front wall: two segments leaving a HouseDoorWidth gap at x = 0.
            float segWidth = (HouseWidth - HouseDoorWidth) * 0.5f;
            float segX = HouseDoorWidth * 0.5f + segWidth * 0.5f;
            AddHouseBox(house.transform, "SpawnHouse_Wall_FrontL",
                new Vector3(-segX, HouseWallHeight * 0.5f, frontWallZ),
                new Vector3(segWidth, HouseWallHeight, HouseWallThick),
                HouseWallColor, GameLayers.Environment);
            AddHouseBox(house.transform, "SpawnHouse_Wall_FrontR",
                new Vector3(segX, HouseWallHeight * 0.5f, frontWallZ),
                new Vector3(segWidth, HouseWallHeight, HouseWallThick),
                HouseWallColor, GameLayers.Environment);

            // Flat roof slab with a 0.3 m overhang all round.
            AddHouseBox(house.transform, "SpawnHouse_Roof",
                new Vector3(0f, HouseWallHeight + 0.1f, centreZ),
                new Vector3(HouseWidth + 0.6f, 0.2f, HouseDepth + 0.2f),
                HouseRoofColor, GameLayers.Environment);

            // Black door panel in the gap: it reads as a dark opening,
            // and the cube's box collider on the PlayerBlocker layer is
            // what stops the Player layer from entering while NPCs (who
            // ignore that layer entirely) stroll straight through it.
            GameObject door = AddHouseBox(house.transform, "SpawnHouse_Door",
                new Vector3(0f, HouseDoorHeight * 0.5f, frontWallZ),
                new Vector3(HouseDoorWidth, HouseDoorHeight, 0.12f),
                DoorBlackColor, GameLayers.PlayerBlocker);
            if (door.GetComponent<BoxCollider>() == null)
                door.AddComponent<BoxCollider>();

            // Point just inside the doorway at NPC body spawn height.
            SpawnDoorPosition = new Vector3(0f, 1f, centreZ - 0.7f);
            SpawnDoorForward = Vector3.back;
        }

        /// <summary>
        /// One scaled cube primitive with its own DefaultLit material copy
        /// (a per-object copy, so the prop chunker above never merges the
        /// house into another chunk). Colliders stay on: the house is
        /// meant to be solid.
        /// </summary>
        private static GameObject AddHouseBox(Transform parent, string name,
            Vector3 position, Vector3 size, Color color, int layer)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.position = position;
            box.transform.localScale = size;
            box.layer = layer;
            Material mat = DefaultLitMaterial.Create();
            var renderer = box.GetComponent<Renderer>();
            if (mat != null && renderer != null)
            {
                mat.color = color;
                renderer.material = mat;
            }
            return box;
        }
    }
}
