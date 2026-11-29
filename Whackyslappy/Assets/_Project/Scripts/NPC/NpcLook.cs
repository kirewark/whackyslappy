using UnityEngine;
using UnityEngine.Rendering;
using WhackySlappy.Core;

namespace WhackySlappy.NPC
{
    /// <summary>
    /// Curated look for spawned NPCs. Instead of random per-channel colours
    /// (which produced garish pinks), a static counter walks NPCs through a
    /// fixed cast of shirts, skins and four hat shapes. Hats are visual
    /// only: they are parented to the physics head with their colliders
    /// destroyed, so they never take part in slaps or physics.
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

        private static readonly Color[] Skins =
        {
            new Color(0.98f, 0.82f, 0.68f),
            new Color(0.85f, 0.65f, 0.48f),
            new Color(0.62f, 0.44f, 0.30f),
            new Color(0.45f, 0.30f, 0.22f),
        };

        // Static counters leak across play sessions (AGENTS rule 21), so
        // this resets at SubsystemRegistration.
        private static int s_index;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCounter()
        {
            s_index = 0;
        }

        /// <summary>
        /// Advances the cast by one NPC: shirts cycle mod 8, skins step
        /// once every two NPCs mod 4, hats cycle mod 4. The returned hat
        /// colour is the shirt darkened 30%, while AddHat paints each hat
        /// with the shirt lerped 55% toward white.
        /// </summary>
        public static void Next(out Color shirt, out Color skin, out Color hat, out int hatIndex)
        {
            int i = s_index;
            s_index = i + 1;

            shirt = Shirts[i % Shirts.Length];
            skin = Skins[(i / 2) % Skins.Length];
            hatIndex = i % 4;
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
        /// </summary>
        public static void AddHat(Transform head, Color shirt, int hatIndex)
        {
            Color hatColour = Color.Lerp(shirt, Color.white, 0.55f);

            switch (hatIndex)
            {
                case 0: // Flat cap: rounder dome, low brim pushed 0.08 m forward (+z).
                    AddSpherePart(head, "HatCapDome",
                        new Vector3(0f, 0.50f, 0f),
                        new Vector3(0.62f, 0.34f, 0.62f), hatColour);
                    AddCylinderPart(head, "HatCapBrim",
                        new Vector3(0f, 0.42f, 0.08f / HeadLocalScale),
                        0.74f, 0.04f, hatColour);
                    break;
                case 1: // Top hat: tall crown, brim low enough to cut into the skull.
                    AddCylinderPart(head, "HatTopCrown",
                        new Vector3(0f, 0.66f, 0f), 0.52f, 0.36f, hatColour);
                    AddCylinderPart(head, "HatTopBrim",
                        new Vector3(0f, 0.42f, 0f), 0.78f, 0.05f, hatColour);
                    break;
                case 2: // Bucket: straight cylinder with a low, slightly flared rim.
                    AddCylinderPart(head, "HatBucketBody",
                        new Vector3(0f, 0.60f, 0f), 0.56f, 0.30f, hatColour);
                    AddCylinderPart(head, "HatBucketRim",
                        new Vector3(0f, 0.44f, 0f), 0.66f, 0.06f, hatColour);
                    break;
                default: // 3: Beanie: rounder dome pulled down onto the skull, pom on top.
                    AddSpherePart(head, "HatBeanieDome",
                        new Vector3(0f, 0.50f, 0f),
                        new Vector3(0.60f, 0.30f, 0.60f), hatColour);
                    AddSpherePart(head, "HatBeaniePom",
                        new Vector3(0f, 0.68f, 0f),
                        new Vector3(0.12f, 0.12f, 0.12f), hatColour);
                    break;
            }
        }

        private static Color Darken(Color c)
        {
            return new Color(c.r * 0.7f, c.g * 0.7f, c.b * 0.7f, c.a);
        }

        // A sphere primitive is a 1 m diameter, so its localScale IS the
        // world size (before dividing by the head's 0.6).
        private static void AddSpherePart(Transform head, string partName,
            Vector3 localPosition, Vector3 worldSize, Color colour)
        {
            AddPart(head, PrimitiveType.Sphere, partName,
                localPosition, worldSize / HeadLocalScale, colour);
        }

        // A cylinder primitive is 2 m tall, so its y localScale is the
        // HALF height (primitive height = 2 * scale.y), never the full
        // world height.
        private static void AddCylinderPart(Transform head, string partName,
            Vector3 localPosition, float worldDiameter, float worldHeight,
            Color colour)
        {
            Vector3 localScale = new Vector3(
                worldDiameter / HeadLocalScale,
                (worldHeight * 0.5f) / HeadLocalScale,
                worldDiameter / HeadLocalScale);
            AddPart(head, PrimitiveType.Cylinder, partName,
                localPosition, localScale, colour);
        }

        private static void AddPart(Transform head, PrimitiveType type,
            string partName, Vector3 localPosition, Vector3 localScale,
            Color colour)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = partName;
            part.transform.SetParent(head, false);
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
                Material mat = DefaultLitMaterial.Create();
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
