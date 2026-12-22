using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WhackySlappy.Core;

namespace WhackySlappy.NPC
{
    /// <summary>
    /// Curated look for spawned NPCs. Instead of random per-channel colours
    /// (which produced garish pinks), a static counter walks NPCs through a
    /// fixed cast of shirts, cartoon head colours and four hat shapes.
    /// Heads use a candy palette that never reads as human skin. Only 3
    /// of every 5 cast NPCs wear a hat, and the shape cycles across
    /// hatted NPCs only. Hats start visual-only: they hang off a "Hat"
    /// root under the physics head with their colliders destroyed, so a
    /// worn hat never takes part in slaps or physics — NpcController
    /// stores the root AddHat returns and DetachHat rips it off as a
    /// physics prop when the NPC is slapped or killed.
    /// </summary>
    public static class NpcLook
    {
        // The head child is scaled 0.6 (NpcController.Create), so every
        // hat part's localScale is its world-metre size divided by that,
        // the same inverse-scale trick NpcFace's Build uses.
        private const float HeadLocalScale = 0.6f;

        private static readonly Color[] Shirts =
        {
            new Color(0.86f, 0.30f, 0.28f), // red
            new Color(0.98f, 0.72f, 0.22f), // yellow
            new Color(0.30f, 0.62f, 0.92f), // blue
            new Color(0.42f, 0.80f, 0.45f), // green
            new Color(0.72f, 0.45f, 0.90f), // purple
            new Color(0.98f, 0.55f, 0.75f), // pink
            new Color(0.95f, 0.95f, 0.95f), // white
            new Color(0.35f, 0.85f, 0.85f), // cyan
        };

        // Cartoon head palette, deliberately no human skin tones (the
        // old peach/brown set read as real people, not monsters). The
        // assignment rule is unchanged: skin steps once every two NPCs.
        private static readonly Color[] Skins =
        {
            new Color(1.00f, 0.80f, 0.62f), // peach
            new Color(0.62f, 0.90f, 0.68f), // mint
            new Color(0.80f, 0.66f, 1.00f), // lilac
            new Color(1.00f, 0.68f, 0.74f), // bubblegum
            new Color(0.58f, 0.82f, 1.00f), // sky
            new Color(0.80f, 0.56f, 0.40f), // cocoa
        };

        // Static counters leak across play sessions (AGENTS rule 21), so
        // these reset at SubsystemRegistration. s_hattedIndex counts only
        // hatted NPCs, so the hat shape cycles across hatted NPCs and
        // two consecutive hatted NPCs never share a shape.
        private static int s_index;
        private static int s_hattedIndex;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCounter()
        {
            s_index = 0;
            s_hattedIndex = 0;
        }

        /// <summary>
        /// Advances the cast by one NPC: shirts cycle mod 8, skins
        /// step backwards mod 6, so neighbours never share a skin. hasHat is derived from the same
        /// cast index — 3 of every 5 NPCs (the 0, 1 and 3 slots of the
        /// 5-cycle) wear a hat. hatIndex cycles 0..3 across HATTED NPCs
        /// only (separate counter), so consecutive hatted NPCs get
        /// different shapes; it is unused when hasHat is false. The hat
        /// colour is the NPC shirt colour blended 55% toward white —
        /// AddHat paints each hat with Color.Lerp(shirt, white, 0.55).
        /// </summary>
        public static void Next(out Color shirt, out Color skin, out Color hat, out int hatIndex, out bool hasHat)
        {
            int i = s_index;
            s_index = i + 1;

            shirt = Shirts[i % Shirts.Length];
            skin = Skins[(i * 5) % Skins.Length];
            hasHat = (i % 5) == 0 || (i % 5) == 1 || (i % 5) == 3;
            hatIndex = s_hattedIndex % 4;
            if (hasHat)
                s_hattedIndex++;
            hat = Darken(shirt);
        }

        /// <summary>
        /// Adds one of four silly hats (hatIndex 0-3) on the physics head,
        /// coloured a pastel tint of the shirt (lerped 55% toward white) so
        /// the hat separates from the body colour. Parts are parented to the
        /// head so the hat rides the head's whiplash through the neck
        /// joint. Sizes are world metres; the head's 0.6 localScale is
        /// compensated here. Brims and rims sit low, at head-local y
        /// 0.42-0.44 (below the head's 0.50 head-local radius) and are wider
        /// than the 0.6 m head, so the brim visibly cuts into the skull and
        /// a hat reads as a hat instead of a saucer floating on the crown.
        /// The tallest variant (top hat) reaches 0.58 m of world height
        /// above the head centre.
        ///
        /// Every part hangs off a new "Hat" root child of the head (local
        /// position zero, local scale one): the head's 0.6 scale flows
        /// through the chain exactly as when the parts were parented
        /// straight to the head, so sizes, offsets and colours are
        /// unchanged, but the caller gets one transform — the returned
        /// root — it can rip off as a physics object.
        /// </summary>
        public static Transform AddHat(Transform head, Color shirt, int hatIndex)
        {
            Color hatColour = Color.Lerp(shirt, Color.white, 0.55f);

            // One root so the whole hat detaches as a single physics
            // object (NpcController.DetachHat). The parts' existing
            // scale-compensating local offsets stay valid because the
            // root sits at the head's origin with unit local scale.
            GameObject hatRoot = new GameObject("Hat");
            hatRoot.transform.SetParent(head, false);
            hatRoot.transform.localPosition = Vector3.zero;
            hatRoot.transform.localScale = Vector3.one;

            switch (hatIndex)
            {
                case 0: // Flat cap: rounder dome, low brim pushed 0.08 m forward (+z).
                    AddSpherePart(hatRoot.transform, head, "HatCapDome",
                        new Vector3(0f, 0.50f, 0f),
                        new Vector3(0.62f, 0.34f, 0.62f), hatColour);
                    AddCylinderPart(hatRoot.transform, head, "HatCapBrim",
                        new Vector3(0f, 0.42f, 0.08f / HeadLocalScale),
                        0.74f, 0.04f, hatColour);
                    break;
                case 1: // Top hat: tall crown, brim low enough to cut into the skull.
                    AddCylinderPart(hatRoot.transform, head, "HatTopCrown",
                        new Vector3(0f, 0.66f, 0f), 0.52f, 0.36f, hatColour);
                    AddCylinderPart(hatRoot.transform, head, "HatTopBrim",
                        new Vector3(0f, 0.42f, 0f), 0.78f, 0.05f, hatColour);
                    break;
                case 2: // Bucket: straight cylinder with a low, slightly flared rim.
                    AddCylinderPart(hatRoot.transform, head, "HatBucketBody",
                        new Vector3(0f, 0.60f, 0f), 0.56f, 0.30f, hatColour);
                    AddCylinderPart(hatRoot.transform, head, "HatBucketRim",
                        new Vector3(0f, 0.44f, 0f), 0.66f, 0.06f, hatColour);
                    break;
                default: // 3: Beanie: rounder dome pulled down onto the skull, pom on top.
                    AddSpherePart(hatRoot.transform, head, "HatBeanieDome",
                        new Vector3(0f, 0.50f, 0f),
                        new Vector3(0.60f, 0.30f, 0.60f), hatColour);
                    AddSpherePart(hatRoot.transform, head, "HatBeaniePom",
                        new Vector3(0f, 0.68f, 0f),
                        new Vector3(0.12f, 0.12f, 0.12f), hatColour);
                    break;
            }

            return hatRoot.transform;
        }

        /// <summary>Trousers and sneakers that go with a shirt.</summary>
        public static void Outfit(Color shirt, out Color pants, out Color shoes)
        {
            Color.RGBToHSV(shirt, out float h, out float s, out float v);
            pants = Color.HSVToRGB((h + 0.55f) % 1f, 0.42f, 0.44f);
            shoes = Color.HSVToRGB((h + 0.50f) % 1f, 0.75f, 0.95f);
        }

        /// <summary>
        /// Nose and ears for everybody, one of four hair styles for the
        /// bare-headed. Parts hang on the head and have no colliders.
        /// </summary>
        public static void AddFeatures(Transform head, Material headMat, Color skin, bool hasHat)
        {
            Color warm = Color.Lerp(skin, new Color(1f, 0.35f, 0.30f), 0.38f);
            var pieces = new List<ToonMeshes.Piece>();
            Feature(pieces, ToonMeshes.Ball(), new Vector3(0f, -0.01f, 0.53f),
                new Vector3(0.20f, 0.17f, 0.17f), Quaternion.identity, warm);
            for (int side = -1; side <= 1; side += 2)
                Feature(pieces, ToonMeshes.Ball(), new Vector3(side * 0.51f, 0.02f, -0.02f),
                    new Vector3(0.12f, 0.24f, 0.19f), Quaternion.Euler(0f, side * 20f, side * -10f), skin);
            for (int side = -1; side <= 1; side += 2)
                Feature(pieces, ToonMeshes.Ball(), new Vector3(side * 0.30f, -0.09f, 0.395f),
                    new Vector3(0.17f, 0.12f, 0.06f), Quaternion.Euler(0f, side * 37f, 0f),
                    Color.Lerp(skin, new Color(1f, 0.30f, 0.34f), 0.55f));
            if (!hasHat)
                AddHair(pieces);
            if (headMat == null)
                return;
            var part = new GameObject("Features");
            part.layer = head.gameObject.layer;
            part.transform.SetParent(head, false);
            part.AddComponent<MeshFilter>().mesh = ToonMeshes.Merge("Features", pieces);
            part.AddComponent<MeshRenderer>().sharedMaterial = new Material(headMat) { color = Color.white };
        }

        private static void AddHair(List<ToonMeshes.Piece> pieces)
        {
            int style = (s_index * 7 + 3) % 4;
            Color hair = HairColors[(s_index * 5) % HairColors.Length];
            switch (style)
            {
                case 0: // Mohawk of fat spikes.
                    for (int i = 0; i < 6; i++)
                    {
                        float a = Mathf.Lerp(-48f, 70f, i / 5f);
                        Quaternion q = Quaternion.Euler(-a, 0f, 0f);
                        Feature(pieces, ToonMeshes.Spike(), q * new Vector3(0f, 0.43f, 0f),
                            new Vector3(0.15f, 0.36f, 0.24f), q, hair);
                    }
                    break;
                case 1: // Curls.
                    for (int i = 0; i < 13; i++)
                    {
                        float a = i * 2.39996f, tilt = 10f + i * 5.2f;
                        Quaternion q = Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f) * Quaternion.Euler(tilt, 0f, 0f);
                        Vector3 at = q * new Vector3(0f, 0.47f, 0f) + new Vector3(0f, 0.02f, -0.07f);
                        Feature(pieces, ToonMeshes.Ball(), at, Vector3.one * 0.27f, q, hair);
                    }
                    break;
                case 2: // Three springy strands.
                    for (int i = -1; i <= 1; i++)
                    {
                        Quaternion q = Quaternion.Euler(-8f, 0f, i * -26f);
                        Feature(pieces, ToonMeshes.Spike(), q * new Vector3(0f, 0.45f, 0f),
                            new Vector3(0.10f, 0.42f - Mathf.Abs(i) * 0.08f, 0.10f), q, hair);
                    }
                    break;
                default: // Big quiff.
                    Feature(pieces, ToonMeshes.Ball(), new Vector3(0f, 0.27f, -0.12f),
                        new Vector3(0.98f, 0.62f, 0.82f), Quaternion.Euler(-14f, 0f, 0f), hair);
                    Feature(pieces, ToonMeshes.Ball(), new Vector3(0.05f, 0.53f, 0.20f),
                        new Vector3(0.66f, 0.34f, 0.48f), Quaternion.Euler(-24f, 0f, -8f), hair);
                    break;
            }
        }

        private static readonly Color[] HairColors =
        {
            new Color(0.38f, 0.20f, 0.14f), new Color(1.00f, 0.52f, 0.16f), new Color(1.00f, 0.84f, 0.36f),
            new Color(0.24f, 0.20f, 0.34f), new Color(0.98f, 0.36f, 0.62f), new Color(0.20f, 0.72f, 0.72f)
        };

        private static void Feature(List<ToonMeshes.Piece> pieces, Mesh mesh, Vector3 pos, Vector3 scale,
            Quaternion turn, Color colour)
        {
            pieces.Add(new ToonMeshes.Piece
            {
                Mesh = mesh, Place = Matrix4x4.TRS(pos, turn, scale), Color = colour
            });
        }

        private static Color Darken(Color c)
        {
            return new Color(c.r * 0.7f, c.g * 0.7f, c.b * 0.7f, c.a);
        }

        // A sphere primitive is a 1 m diameter, so its localScale IS the
        // world size (before dividing by the head's 0.6).
        private static void AddSpherePart(Transform parent, Transform head,
            string partName, Vector3 localPosition, Vector3 worldSize,
            Color colour)
        {
            AddPart(parent, head, PrimitiveType.Sphere, partName,
                localPosition, worldSize / HeadLocalScale, colour);
        }

        // A cylinder primitive is 2 m tall, so its y localScale is the
        // HALF height (primitive height = 2 * scale.y), never the full
        // world height.
        private static void AddCylinderPart(Transform parent, Transform head,
            string partName, Vector3 localPosition, float worldDiameter,
            float worldHeight, Color colour)
        {
            Vector3 localScale = new Vector3(
                worldDiameter / HeadLocalScale,
                (worldHeight * 0.5f) / HeadLocalScale,
                worldDiameter / HeadLocalScale);
            AddPart(parent, head, PrimitiveType.Cylinder, partName,
                localPosition, localScale, colour);
        }

        private static void AddPart(Transform parent, Transform head,
            PrimitiveType type, string partName, Vector3 localPosition,
            Vector3 localScale, Color colour)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = partName;
            // Parented to the hat root (a child sitting at the head's
            // origin): identical world transform to parenting straight
            // to head, but the whole hat can detach as one object. head
            // still supplies the layer so hat meshes stay in the NPC
            // layer.
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;
            part.layer = head.gameObject.layer;

            // Visual only: DestroyImmediate (SkyDressing/ParkHorizon
            // pattern) so no hat collider exists the same frame, before
            // anything sweeps children for colliders.
            Collider hatCollider = part.GetComponent<Collider>();
            if (hatCollider != null)
                Object.DestroyImmediate(hatCollider);

            Renderer partRenderer = part.GetComponent<Renderer>();
            if (partRenderer != null)
            {
                Material mat = DefaultLitMaterial.CreateInk(0.012f, 1f);
                if (mat != null)
                {
                    mat.color = colour;
                    partRenderer.material = mat;
                }
                // Small head props: no extra shadow passes on WebGL.
                partRenderer.shadowCastingMode = ShadowCastingMode.Off;
                partRenderer.receiveShadows = false;
            }
        }
    }
}
