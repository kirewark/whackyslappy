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
        private const float SunPitch = 34f;
        private const float SunYaw = 232f;
        private const float GroundPlaneSize = 60f; // the hills take over past 25 m
        private static readonly Color AmbientFlat = new Color(0.62f, 0.68f, 0.76f);
        private static readonly Color PathColor = new Color(0.80f, 0.64f, 0.44f);
        private static readonly Color HouseWallColor = new Color(0.98f, 0.90f, 0.74f);
        private static readonly Color HouseTrimColor = new Color(0.52f, 0.33f, 0.24f);
        private static readonly Color HouseRoofColor = new Color(0.86f, 0.34f, 0.26f);
        private static readonly Color DoorBlackColor = new Color(0.10f, 0.05f, 0.09f);
        private static readonly Color WindowColor = new Color(0.55f, 0.84f, 0.95f);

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

        /// <summary>
        /// Applies sky, ambient and fog settings, and adds the grass floor
        /// look, the meadow ground plane, a path border, the soft field
        /// patches, the NPC spawn house and the horizon under arenaRoot.
        /// </summary>
        public static void Build(GameObject arenaRoot)
        {
            Light sun = EnsureSun(arenaRoot);
            SkyDressing.Build();
            WorldFx.Create(arenaRoot, sun);
            Camera[] cameras = Camera.allCameras;
            for (int c = 0; c < cameras.Length; c++)
                CameraFx.Attach(cameras[c]);
            // Haze lives in the shaders (WsHaze), so built-in fog is off.
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = AmbientFlat;

            PaintGround(arenaRoot);
            GrassTufts.Build(arenaRoot, GraphicsQuality.Level);
            ArenaProps.Build(arenaRoot);
            ArenaDressing.Build(arenaRoot);
            ParkHorizon.Build(arenaRoot);

            // Small NPC spawn house just outside the south floor edge;
            // publishes the doorway point for NpcSpawner.
            BuildSpawnHouse(arenaRoot.transform, GameBootstrap.FloorHalf);

            // Batching is off, so merge same-colour props into chunks.
            CombineInto(arenaRoot, "ArenaProps", true, "FencePost", "FenceRail");
            CombineInto(arenaRoot, "ArenaProps", true, "Tree_");
        }

        /// <summary>
        /// One warm sun, ahead and to the right of the start view: it rims
        /// the characters, lights the grass from behind and throws long shadows.
        /// </summary>
        private static Light EnsureSun(GameObject arenaRoot)
        {
            Light sun = Object.FindAnyObjectByType<Light>();
            if (sun == null || sun.type != LightType.Directional)
            {
                var sunObj = new GameObject("Sun");
                sunObj.transform.SetParent(arenaRoot.transform, false);
                sun = sunObj.AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.transform.rotation = Quaternion.Euler(SunPitch, SunYaw, 0f);
            sun.shadows = LightShadows.Soft;
            sun.shadowBias = 0.03f;
            sun.shadowNormalBias = 0.25f;
            sun.color = Color.white; // the shaders carry the sun colour
            sun.intensity = 1f;
            return sun;
        }

        /// <summary>
        /// Gives the floor the painted lawn, hides the old orange edge strips
        /// and lays a wide meadow plane under everything.
        /// </summary>
        private static void PaintGround(GameObject arenaRoot)
        {
            Shader shader = Resources.Load<Shader>("Shaders/Ground");
            if (shader == null)
                return;
            var mat = new Material(shader);
            foreach (MeshRenderer r in arenaRoot.GetComponentsInChildren<MeshRenderer>())
            {
                if (r.name == "Floor")
                    r.sharedMaterial = mat;
                else if (r.name.StartsWith("FloorEdge", System.StringComparison.Ordinal))
                    r.enabled = false;
            }
            if (arenaRoot.transform.Find("GroundPlane") != null)
                return;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "GroundPlane";
            ground.transform.SetParent(arenaRoot.transform, false);
            ground.transform.position = new Vector3(0f, -0.08f, 0f);
            ground.transform.localScale = new Vector3(GroundPlaneSize, 0.1f, GroundPlaneSize);
            Object.DestroyImmediate(ground.GetComponent<Collider>());
            ground.GetComponent<MeshRenderer>().sharedMaterial = mat;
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
            DressHouse(house.transform, centreZ, frontWallZ);

            SpawnDoorPosition = new Vector3(0f, 1f, centreZ - 0.7f);
            SpawnDoorForward = Vector3.back;
        }

        /// <summary>Gable roof, beams, windows and chimney. Looks only: no colliders.</summary>
        private static void DressHouse(Transform house, float centreZ, float frontZ)
        {
            float face = frontZ - HouseWallThick * 0.5f;
            float w = HouseWidth * 0.5f;
            Vector3 eaves = new Vector3(0f, HouseWallHeight + 0.15f, centreZ);
            AddHouseMesh(house, "Gable", GableMesh(w, 1.9f, HouseDepth * 0.5f), eaves, HouseWallColor);
            foreach (int side in new[] { -1, 1 })
            {
                float len = Mathf.Sqrt((w + 0.45f) * (w + 0.45f) + 2.25f * 2.25f);
                GameObject slab = Trim(house, "RoofSlab", eaves + new Vector3(side * (w + 0.45f) * 0.5f, 0.98f, -0.05f),
                    new Vector3(len, 0.20f, HouseDepth + 0.9f), HouseRoofColor);
                slab.transform.rotation = Quaternion.Euler(0f, 0f, -side * Mathf.Atan2(2.25f, w + 0.45f) * Mathf.Rad2Deg);
                Trim(house, "Post", new Vector3(side * (w - 0.10f), 1.5f, face - 0.03f),
                    new Vector3(0.22f, 3.1f, 0.12f), HouseTrimColor);
                Trim(house, "DoorPost", new Vector3(side * (HouseDoorWidth * 0.5f + 0.06f), HouseDoorHeight * 0.5f, face - 0.05f),
                    new Vector3(0.18f, HouseDoorHeight, 0.16f), HouseTrimColor);
                float wx = side * (HouseDoorWidth * 0.5f + 0.62f);
                Trim(house, "WindowFrame", new Vector3(wx, 1.75f, face - 0.02f), new Vector3(0.66f, 0.86f, 0.08f), HouseTrimColor);
                Trim(house, "Window", new Vector3(wx, 1.75f, face - 0.05f), new Vector3(0.50f, 0.70f, 0.06f), WindowColor);
                Trim(house, "WindowBar", new Vector3(wx, 1.75f, face - 0.08f), new Vector3(0.05f, 0.70f, 0.05f), HouseTrimColor);
                Trim(house, "FlowerBox", new Vector3(wx, 1.22f, face - 0.14f), new Vector3(0.70f, 0.18f, 0.22f), HouseRoofColor);
                for (int f = 0; f < 4; f++)
                {
                    GameObject bloom = Trim(house, "Bloom", new Vector3(wx - 0.24f + f * 0.16f, 1.37f, face - 0.16f),
                        Vector3.one * 0.17f, f % 2 == 0 ? new Color(1f, 0.55f, 0.66f) : new Color(1f, 0.86f, 0.35f));
                    ToonMeshes.Swap(bloom, ToonMeshes.Ball());
                }
            }
            Trim(house, "Lintel", new Vector3(0f, HouseDoorHeight + 0.08f, face - 0.06f),
                new Vector3(HouseDoorWidth + 0.42f, 0.20f, 0.20f), HouseTrimColor);
            Trim(house, "Beam", new Vector3(0f, HouseWallHeight + 0.14f, face - 0.04f),
                new Vector3(HouseWidth + 0.1f, 0.20f, 0.16f), HouseTrimColor);
            GameObject round = Trim(house, "RoundWindow", new Vector3(0f, HouseWallHeight + 0.95f, face - 0.02f),
                new Vector3(0.74f, 0.74f, 0.10f), HouseTrimColor);
            ToonMeshes.Swap(round, ToonMeshes.Ball());
            GameObject pane = Trim(house, "RoundPane", new Vector3(0f, HouseWallHeight + 0.95f, face - 0.05f),
                new Vector3(0.56f, 0.56f, 0.10f), WindowColor);
            ToonMeshes.Swap(pane, ToonMeshes.Ball());
            Trim(house, "Chimney", new Vector3(1.35f, HouseWallHeight + 1.75f, centreZ + 0.8f),
                new Vector3(0.55f, 1.7f, 0.55f), HouseTrimColor);
            Trim(house, "ChimneyCap", new Vector3(1.35f, HouseWallHeight + 2.65f, centreZ + 0.8f),
                new Vector3(0.72f, 0.16f, 0.72f), HouseRoofColor);
        }

        private static GameObject Trim(Transform parent, string name, Vector3 pos, Vector3 size, Color color)
        {
            GameObject go = AddHouseBox(parent, "SpawnHouse_" + name, pos, size, color, GameLayers.Environment);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        private static void AddHouseMesh(Transform parent, string name, Mesh mesh, Vector3 pos, Color color)
        {
            ToonMeshes.Swap(Trim(parent, name, pos, Vector3.one, color), mesh);
        }

        /// <summary>Triangular prism with its ridge along Z.</summary>
        private static Mesh GableMesh(float halfW, float height, float halfD)
        {
            Vector3 a = new Vector3(-halfW, 0f, -halfD), b = new Vector3(halfW, 0f, -halfD), c = new Vector3(0f, height, -halfD);
            Vector3 d = new Vector3(-halfW, 0f, halfD), e = new Vector3(halfW, 0f, halfD), f = new Vector3(0f, height, halfD);
            var verts = new[] { a, c, b, d, e, f };
            var mesh = new Mesh { name = "Gable", vertices = verts, uv = new Vector2[6], triangles = new[] { 0, 1, 2, 3, 4, 5 } };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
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
