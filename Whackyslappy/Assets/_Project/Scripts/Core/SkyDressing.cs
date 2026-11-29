using UnityEngine;
using UnityEngine.Rendering;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Dresses the empty sky over the park: ten seeded cloud clusters
    /// (flat-lump spheres) on a 120..190 m ring at 52..76 m height.
    /// Purely visual: every collider is destroyed, shadows are
    /// off, and the layer is Environment, so nothing here can be
    /// slapped, raycast-hit, or shadow the arena.
    ///
    /// Square rule (rule 16): the photo-mode top-down camera sits at
    /// y 45 looking straight down over the ±20 m arena, so every cloud
    /// lump must keep max(|x|,|z|) >= 105 m. Cluster centres are pushed
    /// out along their ray until max(|x|,|z|) reaches 113 m, which is
    /// 105 m plus the 8 m maximum lump offset, so even the widest lump
    /// of the closest cluster stays past 105 m.
    ///
    /// Placement is seeded (System.Random, ParkHorizon style), so the
    /// sky reads identically every run. After the lumps are placed all
    /// cloud spheres share one colour and EnvironmentBuilder.CombineInto
    /// merges them into a single chunk, so the whole dressing is that
    /// one merged chunk. Called from EnvironmentBuilder.Build; a second
    /// call while the "SkyDressing" child exists does nothing.
    /// </summary>
    public static class SkyDressing
    {
        private const int Seed = 9137;
        private const int ClusterCount = 10;
        // rng.Next(3, 6) -> 3..5 spheres per cluster.
        private const int SpheresMin = 3;
        private const int SpheresMaxExclusive = 6;
        private const float CloudRingMin = 120f;
        private const float CloudRingMax = 190f;
        private const float CloudYMin = 52f;
        private const float CloudYMax = 76f;
        // 105 m of photo-camera clearance plus the 8 m lump reach.
        private const float ClusterCenterClearance = 113f;
        private const float LumpOffsetRange = 8f;

        // One cloud colour for all clusters (one CombineInto colour
        // bucket -> one merged chunk).
        private static readonly Color CloudColor = new Color(1f, 1f, 0.99f);

        public static void Build(GameObject parent)
        {
            if (parent == null)
                return;
            if (parent.transform.Find("SkyDressing") != null)
                return;

            GameObject root = new GameObject("SkyDressing");
            root.transform.SetParent(parent.transform, false);
            root.layer = GameLayers.Environment;

            System.Random rng = new System.Random(Seed);

            Material cloudMat = DefaultLitMaterial.Create();
            if (cloudMat != null)
                cloudMat.color = CloudColor;

            for (int c = 0; c < ClusterCount; c++)
            {
                // Ring position: any angle, radius 120..190 m.
                float radius = Range(rng, CloudRingMin, CloudRingMax);
                float angle = (float)(rng.NextDouble() * 2.0 * System.Math.PI);
                float x = radius * Mathf.Cos(angle);
                float z = radius * Mathf.Sin(angle);

                // Square clearance (rule 16): a radial ring does not
                // express max(|x|,|z|) >= 105, so a near-diagonal
                // cluster would peek into the top-down camera view.
                // Push the centre out along its ray instead of
                // re-rolling: the ring radius can only grow (never
                // past 113*sqrt(2) < 190, so the ring band holds).
                float maxNorm = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
                if (maxNorm < ClusterCenterClearance)
                {
                    float push = ClusterCenterClearance / maxNorm;
                    x *= push;
                    z *= push;
                }
                Vector3 center = new Vector3(x, Range(rng, CloudYMin, CloudYMax), z);

                int spheres = rng.Next(SpheresMin, SpheresMaxExclusive);
                for (int s = 0; s < spheres; s++)
                {
                    GameObject lump = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    lump.name = "CloudCluster" + c + "_Lump" + s;
                    lump.transform.SetParent(root.transform, false);
                    lump.transform.position = center + new Vector3(
                        Range(rng, -LumpOffsetRange, LumpOffsetRange),
                        Range(rng, -LumpOffsetRange, LumpOffsetRange),
                        Range(rng, -LumpOffsetRange, LumpOffsetRange));
                    // Wide but round-ish lumps: tall enough to catch
                    // light on their tops (rounder, less pancake).
                    lump.transform.localScale = new Vector3(
                        Range(rng, 12f, 26f),
                        Range(rng, 4f, 7f),
                        Range(rng, 12f, 22f));
                    lump.layer = GameLayers.Environment;

                    MeshRenderer lumpRenderer = lump.GetComponent<MeshRenderer>();
                    if (cloudMat != null)
                        lumpRenderer.sharedMaterial = cloudMat;
                    lumpRenderer.shadowCastingMode = ShadowCastingMode.Off;
                    lumpRenderer.receiveShadows = false;

                    // DestroyImmediate so EnvironmentBuilder.CombineInto's
                    // GetComponent<Collider>() check sees nothing in this
                    // same frame and removes the whole source object.
                    Collider lumpCollider = lump.GetComponent<Collider>();
                    if (lumpCollider != null)
                        Object.DestroyImmediate(lumpCollider);
                }
            }

            // Merge every cloud lump (one shared colour, prefix
            // "CloudCluster") into a single mesh through the helper
            // EnvironmentBuilder already uses for the horizon and props.
            EnvironmentBuilder.CombineInto(parent, "SkyDressing", false, "CloudCluster");

            // CombineInto turns the chunk's cast shadows off but leaves
            // receiveShadows at its default; enforce both here so the
            // contract "no sky object takes or casts shadows" holds
            // for the chunk.
            MeshRenderer[] renderers = root.GetComponentsInChildren<MeshRenderer>();
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].shadowCastingMode = ShadowCastingMode.Off;
                renderers[i].receiveShadows = false;
            }
        }

        // Seeded float draw, same shape as ParkHorizon/GrassTufts:
        // System.Random so the look is reproducible run to run.
        private static float Range(System.Random rng, float min, float max)
        {
            return (float)(rng.NextDouble() * (max - min)) + min;
        }
    }
}
