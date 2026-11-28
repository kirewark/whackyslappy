using System.Collections.Generic;
using UnityEngine;
using WhackySlappy.Core;

namespace WhackySlappy.NPC
{
    /// <summary>
    /// Adds capsule arms and legs with CharacterJoints to an NPC body built
    /// by NpcController.Create(). Pure construction helper: no behaviour,
    /// no Update. The torso root Rigidbody stays the only balance body.
    /// </summary>
    public static class NpcBodyBuilder
    {
        // Arm proportions (metres).
        private const float ArmRadius = 0.09f;
        private const float ArmLength = 0.45f;
        private const float ArmMass = 0.15f;

        // Leg proportions (metres). Slightly thicker so the legs read
        // clearly next to the wide short torso. internal for PlayerBody.
        internal const float LegRadius = 0.13f;
        internal const float LegLength = 0.5f;
        private const float LegMass = 0.25f;

        // Attachment points, relative to the npcRoot transform: the root
        // origin sits at hip level; the torso spans y = 0..0.9 with radius
        // 0.35 (NpcController.Create); feet at -0.8. Hips at x = 0.25 tuck
        // the upper legs into the rounded torso bottom (cross-section
        // radius about 0.245 at y = 0.1, so no gap) while their outer edge
        // at 0.38 sits outside the torso silhouette; below y = 0 the legs
        // are fully exposed. Shoulders at y = 0.8 sit near the top of the
        // torso; at x = 0.42 the upper arm (radius 0.09, inner edge 0.33)
        // just clears the rounded torso top (cross-section radius about
        // 0.245 at y = 0.8), and with ArmLength 0.45 and Overlap 0.1 the
        // hands end around y = -0.1, well above the feet.
        private const float ShoulderX = 0.42f;
        private const float ShoulderY = 0.8f;
        internal const float HipX = 0.25f;
        internal const float HipY = 0.1f;

        // How far lower segments overlap upper segments so joints have no gap.
        internal const float Overlap = 0.1f;

        // Joint anchor at the top of a capsule primitive. A capsule
        // primitive is 2 units tall in its own local space (before scaling),
        // so y = 1 is its top; Unity scales the anchor with the transform,
        // landing the joint at the limb's upper end. CharacterJoint.axis is
        // the twist axis (set to down, along the hanging limb); swingAxis
        // is the primary swing axis (set to right, bending forward/back).
        private static readonly Vector3 TopAnchor = new Vector3(0f, 1f, 0f);

        // Neck joint limits (deg): the head swings about 35 deg off
        // vertical and twists about 25 deg. Mirrors the limb limit style,
        // including the same negative/positive twist pair arms/legs pass.
        private const float NeckSwingLimit1 = 35f;
        private const float NeckSwingLimit2 = 25f;
        private const float NeckTwistLimit = 25f;

        /// <summary>
        /// Adds two arms (upper + lower capsule each) and two legs (upper +
        /// lower capsule each) under npcRoot, joins them with CharacterJoints
        /// and turns off collisions between all body colliders.
        /// </summary>
        public static void AddLimbs(GameObject npcRoot, Material material, Transform torso)
        {
            if (npcRoot == null)
            {
                Debug.LogWarning("NpcBodyBuilder: npcRoot is null, skipping limbs.");
                return;
            }

            Rigidbody rootRigidbody = npcRoot.GetComponent<Rigidbody>();
            if (rootRigidbody == null && torso != null)
            {
                rootRigidbody = torso.GetComponent<Rigidbody>();
            }
            if (rootRigidbody == null)
            {
                Debug.LogWarning("NpcBodyBuilder: no Rigidbody on npcRoot, skipping limbs.");
                return;
            }

            // Left is -x, right is +x (character forward is +z).
            Rigidbody leftUpperArm = BuildLimb(npcRoot, material, "Arm_L_Upper",
                new Vector3(-ShoulderX, ShoulderY - ArmLength * 0.5f, 0f),
                ArmRadius, ArmLength, ArmMass);
            AddJoint(leftUpperArm.gameObject, rootRigidbody, TopAnchor, 70f, 50f, -30f, 30f);

            Rigidbody leftForearm = BuildLimb(npcRoot, material, "Arm_L_Lower",
                new Vector3(-ShoulderX, ShoulderY - ArmLength - ArmLength * 0.5f + Overlap, 0f),
                ArmRadius, ArmLength, ArmMass);
            AddJoint(leftForearm.gameObject, leftUpperArm, TopAnchor, 60f, 40f, -10f, 10f);

            Rigidbody rightUpperArm = BuildLimb(npcRoot, material, "Arm_R_Upper",
                new Vector3(ShoulderX, ShoulderY - ArmLength * 0.5f, 0f),
                ArmRadius, ArmLength, ArmMass);
            AddJoint(rightUpperArm.gameObject, rootRigidbody, TopAnchor, 70f, 50f, -30f, 30f);

            Rigidbody rightForearm = BuildLimb(npcRoot, material, "Arm_R_Lower",
                new Vector3(ShoulderX, ShoulderY - ArmLength - ArmLength * 0.5f + Overlap, 0f),
                ArmRadius, ArmLength, ArmMass);
            AddJoint(rightForearm.gameObject, rightUpperArm, TopAnchor, 60f, 40f, -10f, 10f);

            Rigidbody leftThigh = BuildLimb(npcRoot, material, "Leg_L_Upper",
                new Vector3(-HipX, HipY - LegLength * 0.5f, 0f),
                LegRadius, LegLength, LegMass);
            AddJoint(leftThigh.gameObject, rootRigidbody, TopAnchor, 35f, 20f, -15f, 15f);

            Rigidbody leftShin = BuildLimb(npcRoot, material, "Leg_L_Lower",
                new Vector3(-HipX, HipY - LegLength - LegLength * 0.5f + Overlap, 0f),
                LegRadius, LegLength, LegMass);
            AddJoint(leftShin.gameObject, leftThigh, TopAnchor, 60f, 25f, -10f, 10f);

            Rigidbody rightThigh = BuildLimb(npcRoot, material, "Leg_R_Upper",
                new Vector3(HipX, HipY - LegLength * 0.5f, 0f),
                LegRadius, LegLength, LegMass);
            AddJoint(rightThigh.gameObject, rootRigidbody, TopAnchor, 35f, 20f, -15f, 15f);

            Rigidbody rightShin = BuildLimb(npcRoot, material, "Leg_R_Lower",
                new Vector3(HipX, HipY - LegLength - LegLength * 0.5f + Overlap, 0f),
                LegRadius, LegLength, LegMass);
            AddJoint(rightShin.gameObject, rightThigh, TopAnchor, 60f, 25f, -10f, 10f);

            // Ignore collisions between every pair of body colliders
            // (support capsule, torso, head and all limbs) so the joints
            // do not self-collide and the limbs hang through the
            // invisible full-height support capsule on the root.
            List<Collider> allColliders =
                new List<Collider>(npcRoot.GetComponentsInChildren<Collider>());
            for (int a = 0; a < allColliders.Count; a++)
            {
                for (int b = a + 1; b < allColliders.Count; b++)
                {
                    if (allColliders[a] != null && allColliders[b] != null)
                    {
                        Physics.IgnoreCollision(allColliders[a], allColliders[b]);
                    }
                }
            }
        }

        /// <summary>
        /// Gives the head child of an NPC built by NpcController.Create()
        /// its own Rigidbody and a CharacterJoint to the root Rigidbody at
        /// the neck point (top of the torso capsule, derived from the
        /// torso collider's height — not a new magic constant), so a head
        /// hit swings the head on its neck while the torso keeps only the
        /// baseline spin. Mirrors BuildLimb's body settings and reuses
        /// AddJoint (twist axis down, swing axis right, auto-configured
        /// connected anchor) with 35 deg swing / 25 deg twist limits. The
        /// head collider was created before AddLimbs, so that method's
        /// pairwise IgnoreCollision pass (GetComponentsInChildren) already
        /// covers it: once the head gets its own Rigidbody it never
        /// self-collides with the torso, support capsule or limbs.
        /// Returns the head Rigidbody (null if head/root/torso missing).
        /// </summary>
        public static Rigidbody AddHeadPhysics(Transform npcRoot, Transform head,
            Rigidbody rootRigidbody, Transform torso, float headMass)
        {
            if (head == null || rootRigidbody == null || torso == null)
            {
                Debug.LogWarning("NpcBodyBuilder: head, root Rigidbody or torso "
                    + "missing, skipping physics head (head stays fixed to root).");
                return null;
            }

            // Same body settings as BuildLimb (damping etc.) so the head
            // settles on its joint at the same rate as the ragdoll limbs.
            Rigidbody headRb = head.gameObject.AddComponent<Rigidbody>();
            headRb.mass = headMass;
            headRb.linearDamping = 0.2f;
            headRb.angularDamping = 0.3f;
            headRb.interpolation = RigidbodyInterpolation.None;
            // Collision detection stays at the default (Discrete).

            // Neck anchor = top of the torso capsule (root-local y). The
            // torso is a primitive CapsuleCollider (height 2, never
            // overridden) scaled with the transform, so its top sits at
            // torso local y + (collider height / 2) * scale y. For the
            // built NPC: 0.45 + (2 * 0.5) * 0.45 = 0.9, right at the
            // head sphere's lower edge (head bottom 0.7, centre 1.0).
            CapsuleCollider torsoCollider = torso.GetComponent<CapsuleCollider>();
            float torsoColliderHeight = torsoCollider != null ? torsoCollider.height : 2f;
            float neckRootLocalY = torso.localPosition.y
                + torsoColliderHeight * 0.5f * torso.localScale.y;

            // CharacterJoint.anchor is head-local; Unity scales the anchor
            // with the transform (same reason limbs use TopAnchor), so the
            // neck point is inverse-transformed through the head to land
            // exactly there under the head's 0.6 scale.
            Vector3 neckWorld = npcRoot.TransformPoint(
                new Vector3(torso.localPosition.x, neckRootLocalY, torso.localPosition.z));
            Vector3 neckAnchorLocal = head.InverseTransformPoint(neckWorld);

            AddJoint(head.gameObject, rootRigidbody, neckAnchorLocal,
                NeckSwingLimit1, NeckSwingLimit2, -NeckTwistLimit, NeckTwistLimit);
            return headRb;
        }

        /// <summary>
        /// Creates one hanging capsule limb under npcRoot and returns its
        /// Rigidbody. centerLocal is the limb centre offset from npcRoot.
        /// </summary>
        private static Rigidbody BuildLimb(GameObject npcRoot, Material material,
            string limbName, Vector3 centerLocal, float radius, float length, float mass)
        {
            GameObject limb = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            limb.name = limbName;

            // Place at its centre in world space before any physics is added.
            limb.transform.position = npcRoot.transform.position + centerLocal;
            limb.transform.rotation = Quaternion.identity;
            // A capsule primitive is 2 high and 1 wide, so these scales give
            // a capsule of the wanted radius and segment length.
            limb.transform.localScale = new Vector3(2f * radius, length * 0.5f, 2f * radius);
            limb.transform.SetParent(npcRoot.transform);
            limb.layer = GameLayers.NPC;

            Renderer renderer = limb.GetComponent<Renderer>();
            if (material == null)
            {
                // No caller material: use a Standard-shader base instead of
                // the primitive's built-in (stripped from WebGL, magenta).
                material = DefaultLitMaterial.Create();
            }
            if (material != null && renderer != null)
            {
                renderer.sharedMaterial = material;
            }

            Rigidbody rb = limb.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.linearDamping = 0.2f;
            rb.angularDamping = 0.3f;
            rb.interpolation = RigidbodyInterpolation.None;
            // Collision detection stays at the default (Discrete).
            return rb;
        }

        /// <summary>
        /// Adds a CharacterJoint on limbGo joined to connectedBody, with
        /// degrees for the swing and twist limits. axis is the twist axis
        /// (Vector3.down, along the hanging limb); swingAxis is Vector3.right
        /// so swing1 governs the forward/back bend of knees and elbows.
        /// </summary>
        private static void AddJoint(GameObject limbGo, Rigidbody connectedBody,
            Vector3 anchor, float swing1, float swing2, float twistLow, float twistHigh)
        {
            CharacterJoint joint = limbGo.AddComponent<CharacterJoint>();
            joint.connectedBody = connectedBody;
            joint.axis = Vector3.down;          // twist axis runs along the hanging limb
            joint.swingAxis = Vector3.right;    // primary swing axis: bend forward/back
            joint.anchor = anchor;
            joint.enablePreprocessing = false;
            joint.enableProjection = true;

            // SoftJointLimit is a struct: copy, change, assign back.
            SoftJointLimit swing1Limit = joint.swing1Limit;
            swing1Limit.limit = swing1;
            joint.swing1Limit = swing1Limit;

            SoftJointLimit swing2Limit = joint.swing2Limit;
            swing2Limit.limit = swing2;
            joint.swing2Limit = swing2Limit;

            SoftJointLimit lowTwistLimit = joint.lowTwistLimit;
            lowTwistLimit.limit = twistLow;
            joint.lowTwistLimit = lowTwistLimit;

            SoftJointLimit highTwistLimit = joint.highTwistLimit;
            highTwistLimit.limit = twistHigh;
            joint.highTwistLimit = highTwistLimit;

            // Snap the connected anchor to the current world position.
            joint.autoConfigureConnectedAnchor = true;
        }
    }
}
