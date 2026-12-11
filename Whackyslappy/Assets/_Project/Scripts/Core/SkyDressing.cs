using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Dresses the empty sky with ten seeded cloud clusters on a
    /// 120..190 m ring at 52..76 m height. Every lump is one puffy
    /// cartoon cloud: four low-poly spheres (a main ball, two side
    /// balls, one top ball) merged with CombineMeshes into a single
    /// mesh and flattened in y, so the sky reads as clouds instead of
    /// the old flat grey plates. All puffs share one warm near-white
    /// colour and ONE DefaultLitMaterial instance, and every puff of
    /// every cluster is combined into a single mesh under the root —
    /// the whole dressing stays one draw call, the same budget as the
    /// old EnvironmentBuilder.CombineInto chunk. Purely visual: no
    /// colliders are ever created, shadows are off, and the layer is
    /// Environment, so nothing here can be slapped, raycast-hit, or
    /// shadow anything.
    ///
    /// Square rule (rule 16): the photo-mode top-down camera sits at
    /// y 45 looking straight down over the ±20 m arena, so every cloud
    /// lump must keep max(|x|,|z|) >= 105 m. Cluster centres are pushed
    /// out along their ray until max(|x|,|z|) reaches 113 m, which is
    /// 105 m plus the 8 m maximum lump offset, so every lump centre of
    /// the closest cluster stays past 105 m; the puff halves reach a
    /// little further in, but that camera sits below the cloud band
    /// (y 52..76 vs 45), so nothing peeks into the top-down view.
    ///
    /// Placement is seeded (System.Random, ParkHorizon style) with the
    /// exact draw order of the old lump build, so every cluster keeps
    /// its previous position and only the lump shape changed. A second
    /// call while the "SkyDressing" child exists does nothing.
    /// </summary>
    public static class SkyDressing
    {
        private const int Seed = 9137;
        private const int ClusterCount = 10;
        // rng.Next(3, 6) -> 3..5 lumps per cluster.
        private const int SpheresMin = 3;
        private const int SpheresMaxExclusive = 6;
        private const float CloudRingMin = 120f;
        private const float CloudRingMax = 190f;
        private const float CloudYMin = 52f;
        private const float CloudYMax = 76f;
        // 105 m of photo-camera clearance plus the 8 m lump reach.
        private const float ClusterCenterClearance = 113f;
        private const float LumpOffsetRange = 8f;

        // One warm near-white cloud colour for every cluster, carried
        // by ONE shared DefaultLitMaterial instance (no shaders, no
        // keywords, one colour -> one merged mesh).
        private static readonly Color CloudColor = new Color(0.98f, 0.97f, 0.93f);

        // Puff shape in units of the main sphere radius R: main sphere
        // R at the puff centre, two 0.72R side spheres at local x
        // +-0.85R / y -0.10R, one 0.55R top sphere at local x +0.15R /
        // y +0.62R, and the whole puff flattened to 0.62 in local y so
        // it reads as a cloud, not a stone.
        private const float PuffFlattenY = 0.62f;
        private const float SideRatio = 0.72f;
        private const float SideOffsetX = 0.85f;
        private const float SideOffsetY = 0.10f;
        private const float TopRatio = 0.55f;
        private const float TopOffsetX = 0.15f;
        private const float TopOffsetY = 0.62f;
        // Low-poly sphere resolution: 10 longitudes x 6 latitudes
        // (70 verts / 100 tris per sphere) — cheap, smooth normals.
        private const int SphereSegLon = 10;
        private const int SphereSegLat = 6;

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

            // The ONE shared cloud material for every puff.
            Material cloudMat = DefaultLitMaterial.Create();
            if (cloudMat != null)
                cloudMat.color = CloudColor;

            // Puff meshes (local space, centred on their lump) plus the
            // world centre each one is placed at; combined into ONE
            // mesh at the end so the whole sky stays one draw call.
            var puffMeshes = new List<Mesh>();
            var puffCenters = new List<Vector3>();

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
                    // Seeded draws in the OLD order and count (three
                    // offsets, then the three old lump scales): the
                    // offsets place the puff exactly where the old lump
                    // sat, and the scale draws — including the two the
                    // new shape no longer uses — keep the stream
                    // identical so every later cluster keeps its old
                    // position.
                    Vector3 lumpOffset = new Vector3(
                        Range(rng, -LumpOffsetRange, LumpOffsetRange),
                        Range(rng, -LumpOffsetRange, LumpOffsetRange),
                        Range(rng, -LumpOffsetRange, LumpOffsetRange));
                    float lumpWidth = Range(rng, 12f, 26f);
                    Range(rng, 4f, 7f);   // old height draw, stream-only
                    Range(rng, 12f, 22f); // old depth draw, stream-only

                    // Main sphere radius = half of the old lump width
                    // (12..26 m), so the cloud core keeps the old
                    // footprint; the side and top balls add the puff.
                    puffMeshes.Add(BuildPuffMesh(lumpWidth * 0.5f));
                    puffCenters.Add(center + lumpOffset);
                }
            }

            // Stage 2: every puff of every cluster into ONE mesh (one
            // colour, one material, one draw call). The old build also
            // ended in a single CombineInto chunk, so the budget does
            // not grow; the per-lump GameObjects never exist at all.
            var cloudInstances = new CombineInstance[puffMeshes.Count];
            int vertexCount = 0;
            for (int i = 0; i < puffMeshes.Count; i++)
            {
                cloudInstances[i] = new CombineInstance
                {
                    mesh = puffMeshes[i],
                    transform = Matrix4x4.TRS(
                        puffCenters[i], Quaternion.identity, Vector3.one)
                };
                vertexCount += puffMeshes[i].vertexCount;
            }
            Mesh cloudMesh = new Mesh { name = "SkyDressing_Clouds" };
            if (vertexCount > 65000)
                cloudMesh.indexFormat = IndexFormat.UInt32;
            cloudMesh.CombineMeshes(cloudInstances, true, false);
            cloudMesh.RecalculateBounds();
            for (int i = 0; i < puffMeshes.Count; i++)
                Object.DestroyImmediate(puffMeshes[i]);

            GameObject clouds = new GameObject("SkyDressing_Clouds");
            clouds.transform.SetParent(root.transform, false);
            clouds.layer = GameLayers.Environment;
            clouds.AddComponent<MeshFilter>().sharedMesh = cloudMesh;
            MeshRenderer cloudRenderer = clouds.AddComponent<MeshRenderer>();
            if (cloudMat != null)
                cloudRenderer.sharedMaterial = cloudMat;

            // The "no shadows from the sky" contract, enforced right on
            // the one cloud renderer (no CombineInto chunk this time,
            // so nothing else touches these flags).
            cloudRenderer.shadowCastingMode = ShadowCastingMode.Off;
            cloudRenderer.receiveShadows = false;
        }

        /// <summary>
        /// One puff in local space around its centre: the main sphere
        /// (radius R) at the origin, two SideRatio R side spheres at
        /// local x +-SideOffsetX R / y -SideOffsetY R, and one
        /// TopRatio R top sphere at local x +TopOffsetX R / y
        /// +TopOffsetY R — the y offsets flattened by PuffFlattenY
        /// like the rest of the puff. The four spheres are combined
        /// with CombineMeshes into this single mesh; the three sphere
        /// templates are destroyed again (the side template is shared
        /// by both side instances).
        /// </summary>
        private static Mesh BuildPuffMesh(float radius)
        {
            Mesh main = CreatePuffSphereMesh(radius);
            Mesh side = CreatePuffSphereMesh(radius * SideRatio);
            Mesh top = CreatePuffSphereMesh(radius * TopRatio);

            var instances = new CombineInstance[4];
            instances[0] = new CombineInstance
            {
                mesh = main,
                transform = Matrix4x4.TRS(
                    Vector3.zero, Quaternion.identity, Vector3.one)
            };
            instances[1] = new CombineInstance
            {
                mesh = side,
                transform = Matrix4x4.TRS(new Vector3(
                    -SideOffsetX * radius,
                    -SideOffsetY * radius * PuffFlattenY,
                    0f), Quaternion.identity, Vector3.one)
            };
            instances[2] = new CombineInstance
            {
                mesh = side,
                transform = Matrix4x4.TRS(new Vector3(
                    SideOffsetX * radius,
                    -SideOffsetY * radius * PuffFlattenY,
                    0f), Quaternion.identity, Vector3.one)
            };
            instances[3] = new CombineInstance
            {
                mesh = top,
                transform = Matrix4x4.TRS(new Vector3(
                    TopOffsetX * radius,
                    TopOffsetY * radius * PuffFlattenY,
                    0f), Quaternion.identity, Vector3.one)
            };

            Mesh puff = new Mesh { name = "CloudPuff" };
            puff.CombineMeshes(instances, true, false);
            puff.RecalculateBounds();

            Object.DestroyImmediate(main);
            Object.DestroyImmediate(side);
            Object.DestroyImmediate(top);
            return puff;
        }

        /// <summary>
        /// One low-poly sphere (SphereSegLon longitudes x SphereSegLat
        /// latitudes, 70 verts / 100 tris) of the given radius, already
        /// flattened in y by PuffFlattenY: vertices at (dx R, dy R
        /// 0.62, dz R) with the matching outward normals (dx, dy/0.62,
        /// dz), so the flattening needs no transform later and no
        /// normals are skewed by CombineMeshes. Triangles wind
        /// CLOCKWISE seen from outside — Unity's front-face convention
        /// (same as ParkHorizon's PineConeMesh) — and the two pole
        /// bands emit one fan triangle each because their other half
        /// collapses onto the pole vertex.
        /// </summary>
        private static Mesh CreatePuffSphereMesh(float radius)
        {
            int rings = SphereSegLat + 1;      // pole rings included
            int vertCount = rings * SphereSegLon;
            var verts = new Vector3[vertCount];
            var norms = new Vector3[vertCount];
            var tris = new List<int>(
                (SphereSegLat - 2) * SphereSegLon * 2 + SphereSegLon * 2);

            for (int i = 0; i < rings; i++)
            {
                float phi = Mathf.PI * i / SphereSegLat;
                float sinPhi = Mathf.Sin(phi);
                float cosPhi = Mathf.Cos(phi);
                for (int j = 0; j < SphereSegLon; j++)
                {
                    float theta = 2f * Mathf.PI * j / SphereSegLon;
                    float dx = sinPhi * Mathf.Cos(theta);
                    float dy = cosPhi;
                    float dz = sinPhi * Mathf.Sin(theta);
                    int v = i * SphereSegLon + j;
                    verts[v] = new Vector3(
                        dx * radius, dy * radius * PuffFlattenY, dz * radius);
                    norms[v] = new Vector3(dx, dy / PuffFlattenY, dz).normalized;
                }
            }

            for (int i = 0; i < SphereSegLat; i++)
            {
                for (int j = 0; j < SphereSegLon; j++)
                {
                    int jn = (j + 1) % SphereSegLon;
                    int a = i * SphereSegLon + j;
                    int b = i * SphereSegLon + jn;
                    int c = (i + 1) * SphereSegLon + jn;
                    int d = (i + 1) * SphereSegLon + j;
                    if (i == 0)
                    {
                        // Top band: ring 0 is all one pole vertex, so
                        // (a, b, d) collapses; the fan is (b, c, d).
                        tris.Add(b); tris.Add(c); tris.Add(d);
                    }
                    else if (i == SphereSegLat - 1)
                    {
                        // Bottom band: ring SphereSegLat is the south
                        // pole, so (b, c, d) collapses; the fan is
                        // (a, b, d).
                        tris.Add(a); tris.Add(b); tris.Add(d);
                    }
                    else
                    {
                        tris.Add(a); tris.Add(b); tris.Add(d);
                        tris.Add(b); tris.Add(c); tris.Add(d);
                    }
                }
            }

            Mesh mesh = new Mesh { name = "PuffSphere" };
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Seeded float draw, same shape as ParkHorizon/GrassTufts:
        // System.Random so the sky reads identically every run.
        private static float Range(System.Random rng, float min, float max)
        {
            return (float)(rng.NextDouble() * (max - min)) + min;
        }
    }
}