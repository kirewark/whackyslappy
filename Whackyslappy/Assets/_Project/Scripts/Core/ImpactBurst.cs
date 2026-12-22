using UnityEngine;
using UnityEngine.Rendering;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Comic impact pop at an accepted slap/sweep contact: star shards
    /// fly out of the hit point, a ring flashes then shrinks away,
    /// dust puffs fall below the hit point.
    /// ImpactBurst.Spawn(point, strength) is the only entry point;
    /// callers gate it, so blocked hits show nothing (NpcController
    /// calls it only after its cooldown gates).
    ///
    /// The first Spawn lazily creates a hidden host GameObject
    /// ("ImpactBurstHost", same hideFlags trick as SlapAudio's pooled
    /// hosts) owning a pool of 8 bursts, each 6 star quads + 1 ring
    /// quad + 3 dust spheres, built inactive in Awake and round-
    /// robined (the longest-running burst is reused when the pool is
    /// saturated). Star and ring meshes are built in code once and
    /// cached, each triangle duplicated with mirrored winding so no
    /// camera can backface-cull the pop away; dust keeps the
    /// CreatePrimitive sphere mesh but loses its collider, so a burst
    /// can never block a slap or nudge physics.
    ///
    /// strength picks one of three tiers (white below 0.5, yellow below
    /// 0.8, orange above): a shared plain DefaultLit material colour and
    /// a matching size scale (TierScale). No transparency, no keywords,
    /// scale-to-zero is the only fade.
    /// Update animates from cached Transform arrays plus a pre-sized
    /// struct array of motion data per burst, so Spawning allocates
    /// nothing, and every burst hides itself at end of life.
    /// </summary>
    public class ImpactBurst : MonoBehaviour
    {
        private const int PoolSize = 8;
        private const int StarCount = 6;
        private const int DustCount = 3;
        // Part order inside one burst: Star0..Star5, Ring, Dust0..Dust2.
        private const int PartsPerBurst = StarCount + 1 + DustCount;
        private const int RingIndex = StarCount;

        private const float BurstLife = 0.35f;
        private const float StarTravelMin = 0.30f;
        private const float StarTravelMax = 0.55f;
        private const float StarSpinMin = 360f;
        private const float StarSpinMax = 720f;
        private const float StarEndScale = 0.02f;

        // Ring timeline: grow to full size by RingGrowTime, hold until
        // RingHoldEnd, then shrink to zero by RingShrinkEnd — a few
        // ticks (0.05 s) before BurstLife ends, so the opaque ring never
        // pops out of existence at full size.
        private const float RingGrowTime = 0.16f;
        private const float RingHoldEnd = 0.22f;
        private const float RingShrinkEnd = 0.30f;
        // The ring mesh keeps outer radius 0.5 (diameter 1 m), so a
        // localScale of d is a d-metre-wide ring; 0.90 gives a ring of
        // 0.45 m radius. The star mesh's outer radius is now 0.25, so
        // the same d gives a 0.5d-metre star.
        private const float RingStartDiameter = 0.15f;
        private const float RingFullDiameter = 0.90f;

        // Dust falls below the hit point (dirt kicked up, not more
        // stars); the sizes are sphere-primitive scales, so they are
        // puff diameters in metres.
        private const float DustFall = 0.10f;
        private const float DustSizeMin = 0.07f;
        private const float DustSizeMax = 0.17f;
        // Dust reaches full size after 60% of the life, then shrinks
        // to nothing by the end; scale-to-zero is the only fade.
        private const float DustGrowCut = 0.6f;

        // Star mesh: 5 points in the XY plane, 10 outline verts.
        // Outer radius 0.25 gives a 0.50 m-wide star at scale 1, the
        // reel-tier size; launch scales up through TierScale.
        private const float StarOuter = 0.25f;
        private const float StarInner = 0.11f;
        // Ring mesh: flat annulus.
        private const int RingSegments = 16;
        private const float RingOuter = 0.5f;
        private const float RingInner = 0.42f;

        // Tier colours: white below 0.5, yellow below 0.8, orange above.
        private static readonly Color TierWhite = new Color(0.95f, 0.95f, 0.95f);
        private static readonly Color TierYellow = new Color(1.0f, 0.84f, 0.25f);
        private static readonly Color TierOrange = new Color(1.0f, 0.45f, 0.12f);
        // Tier size scale, applied to the burst root so stars, ring and
        // dust all rescale proportionally: reel is the base size, launch
        // the biggest. The launch ring stays under the 1.3 m diameter cap
        // (RingFullDiameter 0.90 * 1.30 = 1.17 m across, 0.585 m radius).
        // Static, so no per-hit allocation.
        private static readonly float[] TierScale = { 1.0f, 1.15f, 1.30f };

        // Statics leak across play sessions (rule 21), so this is
        // nulled at SubsystemRegistration; a host destroyed with the
        // previous session also reads null here, and the next Spawn
        // rebuilds it.
        private static ImpactBurst s_host;

        /// <summary>One part's animation inputs, written at Spawn and
        /// read by Update. The array is sized in Awake, never reallocated,
        /// so reusing a burst allocates nothing.</summary>
        private struct PartMotion
        {
            public Vector3 Direction;  // star scatter / dust rise axis
            public float Travel;       // metres over the burst life
            public float SpinSpeed;    // deg/s around the billboard axis
        }

        private class Burst
        {
            public bool Active;
            public float Start;  // Time.time at Spawn, for oldest-wins
            public Transform Root;
            public readonly Transform[] Parts = new Transform[PartsPerBurst];
            public readonly MeshRenderer[] Draw = new MeshRenderer[PartsPerBurst];
            public readonly PartMotion[] Motion = new PartMotion[PartsPerBurst];
        }

        private Burst[] m_bursts;
        private Material[] m_tierMats;
        private Mesh m_starMesh;
        private Mesh m_ringMesh;
        private Camera m_cam;
        // Last known camera attitude; used when Camera.main is briefly
        // null mid photo-mode swap.
        private Quaternion m_lastCamRot = Quaternion.identity;
        private int m_nextBurst;

        /// <summary>
        /// Builds the hidden host and its pool without showing a burst, so
        /// the first real slap never pays construction cost mid-swing.
        /// </summary>
        public static void WarmUp()
        {
            EnsureHost();
        }

        public static void Spawn(Vector3 point, float strength)
        {
            EnsureHost();
            s_host.SpawnBurst(point, strength);
            SlapFx.Burst(point, strength);
        }

        private static void EnsureHost()
        {
            if (s_host == null)
            {
                GameObject host = new GameObject("ImpactBurstHost");
                host.hideFlags = HideFlags.HideAndDontSave;
                s_host = host.AddComponent<ImpactBurst>();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            s_host = null;
        }

        private void Awake()
        {
            m_starMesh = BuildStarMesh();
            m_ringMesh = BuildRingMesh();

            m_tierMats = new Material[3];
            m_tierMats[0] = MakeTierMaterial(TierWhite);
            m_tierMats[1] = MakeTierMaterial(TierYellow);
            m_tierMats[2] = MakeTierMaterial(TierOrange);

            m_bursts = new Burst[PoolSize];
            for (int b = 0; b < PoolSize; b++)
            {
                Burst burst = new Burst();
                GameObject root = new GameObject("Burst" + b);
                root.transform.SetParent(transform, false);
                burst.Root = root.transform;

                for (int p = 0; p < PartsPerBurst; p++)
                {
                    GameObject part;
                    if (p < StarCount)
                    {
                        part = new GameObject("Star" + p);
                        part.AddComponent<MeshFilter>().sharedMesh = m_starMesh;
                        part.AddComponent<MeshRenderer>();
                    }
                    else if (p == RingIndex)
                    {
                        part = new GameObject("Ring");
                        part.AddComponent<MeshFilter>().sharedMesh = m_ringMesh;
                        part.AddComponent<MeshRenderer>();
                    }
                    else
                    {
                        part = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        part.name = "Dust" + (p - RingIndex - 1);

                        // No collider: a puff must never block a slap
                        // raycast or push a rigidbody. DestroyImmediate
                        // so it is gone the same frame (SkyDressing's
                        // cloud-lump trick).
                        Collider puffCollider = part.GetComponent<Collider>();
                        if (puffCollider != null)
                            Object.DestroyImmediate(puffCollider);
                    }

                    part.transform.SetParent(root.transform, false);
                    MeshRenderer partRenderer = part.GetComponent<MeshRenderer>();
                    if (partRenderer != null)
                    {
                        burst.Draw[p] = partRenderer;
                        if (m_tierMats[0] != null)
                            partRenderer.sharedMaterial = m_tierMats[0];
                        // Comic pops float in mid air: no shadow blobs
                        // on the arena floor.
                        partRenderer.shadowCastingMode = ShadowCastingMode.Off;
                        partRenderer.receiveShadows = false;
                    }
                    burst.Parts[p] = part.transform;
                }

                root.SetActive(false);
                m_bursts[b] = burst;
            }
        }

        private void Update()
        {
            // Photo mode swaps cameras out and Camera.main only tracks
            // the main-tagged one, so re-arm whenever it reads null.
            if (m_cam == null)
                m_cam = Camera.main;
            if (m_cam != null)
                m_lastCamRot = m_cam.transform.rotation;

            for (int b = 0; b < PoolSize; b++)
            {
                Burst burst = m_bursts[b];
                if (!burst.Active)
                    continue;

                float age = Time.time - burst.Start;
                if (age >= BurstLife)
                {
                    burst.Active = false;
                    burst.Root.gameObject.SetActive(false);
                    continue;
                }
                float u = age / BurstLife;

                for (int p = 0; p < StarCount; p++)
                {
                    PartMotion motion = burst.Motion[p];
                    Transform part = burst.Parts[p];
                    part.localPosition = motion.Direction * (motion.Travel * u);
                    part.localScale = Vector3.one * Mathf.Lerp(1f, StarEndScale, u);
                    part.rotation = m_lastCamRot
                        * Quaternion.Euler(0f, 0f, motion.SpinSpeed * age);
                }

                // Ring grows to full size, holds briefly, then shrinks
                // to nothing a few ticks before the burst is recycled:
                // the material is opaque, so a full-size ring must never
                // pop out of existence.
                Transform ring = burst.Parts[RingIndex];
                float ringScale;
                if (age < RingGrowTime)
                    ringScale = Mathf.Lerp(RingStartDiameter, RingFullDiameter,
                        age / RingGrowTime);
                else if (age < RingHoldEnd)
                    ringScale = RingFullDiameter;
                else if (age < RingShrinkEnd)
                    ringScale = Mathf.Lerp(RingFullDiameter, 0f,
                        (age - RingHoldEnd) / (RingShrinkEnd - RingHoldEnd));
                else
                    ringScale = 0f;
                ring.localScale = Vector3.one * ringScale;
                ring.rotation = m_lastCamRot;

                for (int p = RingIndex + 1; p < PartsPerBurst; p++)
                {
                    PartMotion motion = burst.Motion[p];
                    Transform part = burst.Parts[p];
                    part.localPosition = motion.Direction * (motion.Travel * u);
                    float size;
                    if (u < DustGrowCut)
                        size = Mathf.Lerp(DustSizeMin, DustSizeMax, u / DustGrowCut);
                    else
                        size = Mathf.Lerp(DustSizeMax, 0f,
                            (u - DustGrowCut) / (1f - DustGrowCut));
                    part.localScale = Vector3.one * size;
                }
            }
        }

        // Round-robin from the last pick; when every slot is still
        // alive, steal the one animating longest.
        private int PickBurst()
        {
            for (int i = 0; i < PoolSize; i++)
            {
                int candidate = (m_nextBurst + i) % PoolSize;
                if (!m_bursts[candidate].Active)
                    return candidate;
            }

            int oldest = m_nextBurst;
            for (int b = 0; b < PoolSize; b++)
            {
                if (m_bursts[b].Start < m_bursts[oldest].Start)
                    oldest = b;
            }
            return oldest;
        }

        private void SpawnBurst(Vector3 point, float strength)
        {
            if (m_cam == null)
                m_cam = Camera.main;
            if (m_cam != null)
                m_lastCamRot = m_cam.transform.rotation;

            int pick = PickBurst();
            Burst burst = m_bursts[pick];

            // One tier material for the whole burst, picked by strength.
            int tier = strength < 0.5f ? 0 : (strength < 0.8f ? 1 : 2);
            if (m_tierMats[tier] != null)
            {
                for (int p = 0; p < PartsPerBurst; p++)
                {
                    if (burst.Draw[p] != null)
                        burst.Draw[p].sharedMaterial = m_tierMats[tier];
                }
            }

            // Direction toward the lens; stars landing in the far
            // hemisphere get mirrored, so the pop always faces the
            // player instead of hiding inside the NPC.
            Vector3 toCam = m_cam != null
                ? m_cam.transform.position - point
                : Vector3.up;
            if (toCam.sqrMagnitude < 0.0001f)
                toCam = Vector3.up;
            else
                toCam = toCam.normalized;

            for (int p = 0; p < StarCount; p++)
            {
                Vector3 dir = Random.insideUnitSphere;
                if (dir.sqrMagnitude < 0.0001f)
                    dir = toCam;
                else
                    dir = dir.normalized;
                if (Vector3.Dot(dir, toCam) < 0f)
                    dir = -dir;

                PartMotion motion = burst.Motion[p];
                motion.Direction = dir;
                motion.Travel = Mathf.Lerp(StarTravelMin, StarTravelMax, Random.value);
                motion.SpinSpeed = Mathf.Lerp(StarSpinMin, StarSpinMax, Random.value);
                burst.Motion[p] = motion;

                // Reset the transform at once so the reused burst never
                // shows last life's end state for a frame.
                Transform part = burst.Parts[p];
                part.localPosition = Vector3.zero;
                part.localScale = Vector3.one;
                part.rotation = m_lastCamRot;
            }

            Transform ring = burst.Parts[RingIndex];
            ring.localPosition = Vector3.zero;
            ring.localScale = Vector3.one * RingStartDiameter;
            ring.rotation = m_lastCamRot;

            // Dust falls below the hit point plus a small random lean
            // so the three puffs fan out instead of stacking inside
            // each other: dirt kicked down and out, not more stars.
            for (int p = RingIndex + 1; p < PartsPerBurst; p++)
            {
                Vector3 dir = Vector3.down + Random.insideUnitSphere * 0.35f;
                if (dir.sqrMagnitude < 0.0001f)
                    dir = Vector3.down;
                else
                    dir = dir.normalized;

                PartMotion motion = burst.Motion[p];
                motion.Direction = dir;
                motion.Travel = DustFall;
                motion.SpinSpeed = 0f;
                burst.Motion[p] = motion;

                Transform part = burst.Parts[p];
                part.localPosition = Vector3.zero;
                part.localScale = Vector3.one * DustSizeMin;
            }

            burst.Root.position = point;
            // Tier size lives on the root: stars, ring and dust all
            // rescale proportionally, and the per-part animations below
            // stay in root space, so nothing else needs a tier factor.
            burst.Root.localScale = Vector3.one * TierScale[tier];
            burst.Root.gameObject.SetActive(true);
            burst.Start = Time.time;
            burst.Active = true;
            m_nextBurst = (pick + 1) % PoolSize;
        }

        private static Material MakeTierMaterial(Color color)
        {
            // Rule 9 factory; null means Resources/DefaultLit is gone,
            // and the null guards above keep the effect hidden instead
            // of crashing (same shape as SkyDressing's cloudMat).
            Material mat = DefaultLitMaterial.Create();
            if (mat != null)
                mat.color = color;
            return mat;
        }

        // 5-point star in the XY plane: centre vert + 10 outline verts,
        // 10 fan triangles, each duplicated with mirrored winding so the
        // star reads from both sides (DefaultLit has no double-sided
        // variant and backfaces would just vanish).
        private static Mesh BuildStarMesh()
        {
            Vector3[] verts = new Vector3[11];
            verts[0] = Vector3.zero;
            for (int i = 0; i < 10; i++)
            {
                float angle = (90f + i * 36f) * Mathf.Deg2Rad;
                float radius = (i % 2 == 0) ? StarOuter : StarInner;
                verts[1 + i] = new Vector3(
                    radius * Mathf.Cos(angle), radius * Mathf.Sin(angle), 0f);
            }

            int[] tris = new int[60];
            int t = 0;
            for (int i = 0; i < 10; i++)
            {
                int a = 1 + i;
                int next = 1 + (i + 1) % 10;
                tris[t] = 0;
                tris[t + 1] = a;
                tris[t + 2] = next;
                tris[t + 3] = 0;
                tris[t + 4] = next;
                tris[t + 5] = a;
                t += 6;
            }

            Mesh mesh = new Mesh();
            mesh.vertices = verts;
            mesh.triangles = tris;
            // Both windings share one vertex list, so RecalculateNormals
            // would sum each mirrored face pair to a zero-length normal
            // (a dark pop, exactly the sun-disc failure mode); pin flat
            // -Z normals instead. The parts billboard by copying the
            // camera rotation, and a camera's +Z points AWAY from the
            // viewer, so the face the player sees must carry -Z to be
            // lit frontally by DefaultLit instead of back-lit (ambient
            // only).
            Vector3[] norms = new Vector3[verts.Length];
            for (int i = 0; i < norms.Length; i++)
                norms[i] = Vector3.back;
            mesh.normals = norms;
            return mesh;
        }

        // Flat annulus in the XY plane, 16 segments, both windings for
        // the same backface reason as the star.
        private static Mesh BuildRingMesh()
        {
            Vector3[] verts = new Vector3[RingSegments * 2];
            for (int i = 0; i < RingSegments; i++)
            {
                float angle = i * (360f / RingSegments) * Mathf.Deg2Rad;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                verts[i] = new Vector3(cos * RingOuter, sin * RingOuter, 0f);
                verts[RingSegments + i] = new Vector3(
                    cos * RingInner, sin * RingInner, 0f);
            }

            int[] tris = new int[RingSegments * 12];
            int t = 0;
            for (int i = 0; i < RingSegments; i++)
            {
                int outerA = i;
                int outerB = (i + 1) % RingSegments;
                int innerA = RingSegments + i;
                int innerB = RingSegments + (i + 1) % RingSegments;
                tris[t] = outerA;
                tris[t + 1] = outerB;
                tris[t + 2] = innerB;
                tris[t + 3] = outerA;
                tris[t + 4] = innerB;
                tris[t + 5] = innerA;
                tris[t + 6] = outerA;
                tris[t + 7] = innerB;
                tris[t + 8] = outerB;
                tris[t + 9] = outerA;
                tris[t + 10] = innerA;
                tris[t + 11] = innerB;
                t += 12;
            }

            Mesh mesh = new Mesh();
            mesh.vertices = verts;
            mesh.triangles = tris;
            // Both windings share one vertex list, so RecalculateNormals
            // would sum each mirrored face pair to a zero-length normal
            // (a dark pop, exactly the sun-disc failure mode); pin flat
            // -Z normals instead. The parts billboard by copying the
            // camera rotation, and a camera's +Z points AWAY from the
            // viewer, so the face the player sees must carry -Z to be
            // lit frontally by DefaultLit instead of back-lit (ambient
            // only).
            Vector3[] norms = new Vector3[verts.Length];
            for (int i = 0; i < norms.Length; i++)
                norms[i] = Vector3.back;
            mesh.normals = norms;
            return mesh;
        }
    }
}
