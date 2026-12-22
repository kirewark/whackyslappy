using System.Collections.Generic;
using UnityEngine;
using WhackySlappy.Core;

namespace WhackySlappy.NPC
{
    /// <summary>
    /// Adds capsule arms and legs with CharacterJoints to an NPC body built
    /// by NpcController.Create(), plus the visual-only cartoon shoes and
    /// mittens of VISUAL_PASS V6 (stubby legs, chunky shoes, cream
    /// mittens). Pure construction: no behaviour, no Update. The torso
    /// root Rigidbody stays the only balance body.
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

        // Cartoon-body pass (VISUAL_PASS V6): the NPC build thickens the
        // shared leg radius by this factor — 35 % thicker, full shared
        // length — for a stubby stance that matches the chunky shoes.
        // Shortening the legs was tried and reverted: it lifted the feet
        // off the support capsule's foot plane (root y -0.8), so the
        // stubby read comes from thickness plus the shoes alone. The
        // shared constants above stay untouched because PlayerBody
        // reuses them.
        private const float NpcLegThickScale = 1.35f;

        // Cartoon shoes and mittens (VISUAL_PASS V6), world sizes in
        // metres. A shoe is a flattened sphere 0.20 wide, 0.10 tall and
        // 0.28 deep, sitting on the leg's bottom cap — the foot plane —
        // and pushed 0.05 forward along the NPC's +Z so a toe sticks
        // out; the dark warm brown reads darker than every shirt in the
        // NpcLook cast. A mitten is a 0.075-radius sphere capping each
        // arm end, offset outward and forward (see below); the light
        // warm cream reads against both shirt and ground. Both
        // are visual only: no collider, no Rigidbody, so the rig count
        // (Design.md) and every joint stay untouched. They stay four
        // separate parts rather than two merged meshes the way NpcFace
        // merges its grin: a merged mesh can only hang off one
        // transform, and the parts must ride their two separate jointed
        // limbs through ragdoll.
        private const float ShoeWidth = 0.25f;
        private const float ShoeHeight = 0.18f;
        private const float ShoeDepth = 0.38f;
        private const float ShoeToeForward = 0.07f;
        private const float MittenRadius = 0.105f;
        private static readonly Color MittenColour = new Color(1.00f, 0.98f, 0.94f);

        // Mitten placement offset from the arm's bottom tip, in the
        // body's local frame: outward along X (away from the centre
        // line) and forward along +Z. The thickened thigh's top cap is
        // wide at arm-tip height — capsule radius 0.1755 at x = 0.25 —
        // so a mitten centred on the tip intersects it: 0.03 outward
        // with the 0.02 forward leaves a -0.036 m gap. The smallest
        // outward offset that clears the thigh is ~0.068; 0.075 leaves
        // +0.007 m at idle while the mitten still overlaps the
        // forearm's bottom cap, so it keeps reading as attached.
        private const float MittenOutward = 0.03f;
        private const float MittenForward = 0.02f;

        // Attachment points, relative to the npcRoot transform: the root
        // origin sits at hip level; the torso spans y = 0..0.9 with radius
        // 0.35 (NpcController.Create). Hips at x = 0.25 tuck the upper
        // legs into the rounded torso bottom (cross-section radius about
        // 0.245 at y = 0.1, so no gap) while the stubby legs' outer edge
        // at about 0.43 (HipX + LegRadius * NpcLegThickScale) sits
        // outside the torso silhouette; below y = 0 the legs are fully
        // exposed. The NPC legs keep the shared LegLength — shortening
        // them lifted the feet off the floor — and read stubby from
        // thickness alone, so the shin bottom tips stay at
        // HipY - 2 * LegLength + Overlap = -0.8, exactly where the
        // root's support capsule (NpcController, kFeetBelowRoot 0.8)
        // bottoms out; the shoes' soles sit on that same plane.
        // Shoulders at y = 0.8 sit near the top of the torso; at x =
        // 0.42 the upper arm (radius 0.09, inner edge 0.33) just clears
        // the rounded torso top (cross-section radius about 0.245 at y
        // = 0.8), and with ArmLength 0.45 and Overlap 0.1 the arms end
        // at y = 0 (ShoulderY - 2 * ArmLength + Overlap), where the
        // mittens cap them — well above the feet.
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
        /// lower capsule each) under npcRoot, joins them with CharacterJoints,
        /// hangs the visual-only cartoon shoes and mittens of VISUAL_PASS V6
        /// off the lower limbs, and turns off collisions between all body
        /// colliders.
        /// </summary>
        public static void AddLimbs(GameObject npcRoot, Material material, Transform torso,
            Color skin, Color pants, Color shoes)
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
            Material skinMaterial = CreatePartMaterial(skin);
            Material pantsMaterial = CreatePartMaterial(pants);

            Rigidbody leftUpperArm = BuildLimb(npcRoot, material, "Arm_L_Upper",
                new Vector3(-ShoulderX, ShoulderY - ArmLength * 0.5f, 0f),
                ArmRadius, ArmLength, ArmMass);
            AddJoint(leftUpperArm.gameObject, rootRigidbody, TopAnchor, 70f, 50f, -30f, 30f);

            Rigidbody leftForearm = BuildLimb(npcRoot, skinMaterial, "Arm_L_Lower",
                new Vector3(-ShoulderX, ShoulderY - ArmLength - ArmLength * 0.5f + Overlap, 0f),
                ArmRadius, ArmLength, ArmMass);
            AddJoint(leftForearm.gameObject, leftUpperArm, TopAnchor, 60f, 40f, -10f, 10f);

            Rigidbody rightUpperArm = BuildLimb(npcRoot, material, "Arm_R_Upper",
                new Vector3(ShoulderX, ShoulderY - ArmLength * 0.5f, 0f),
                ArmRadius, ArmLength, ArmMass);
            AddJoint(rightUpperArm.gameObject, rootRigidbody, TopAnchor, 70f, 50f, -30f, 30f);

            Rigidbody rightForearm = BuildLimb(npcRoot, skinMaterial, "Arm_R_Lower",
                new Vector3(ShoulderX, ShoulderY - ArmLength - ArmLength * 0.5f + Overlap, 0f),
                ArmRadius, ArmLength, ArmMass);
            AddJoint(rightForearm.gameObject, rightUpperArm, TopAnchor, 60f, 40f, -10f, 10f);

            // Cartoon-body pass (VISUAL_PASS V6): stubby legs from
            // thickness only — 35 % thicker than the shared proportions,
            // full shared length, so the shin bottom tips stay on the
            // support capsule's foot plane (root y -0.8). The hip
            // attach points are unchanged: BuildLimb centres each thigh
            // at HipY - LegLength * 0.5, so the thigh top still sits at
            // HipY, and AddJoint snaps the joint anchors to these
            // placements.
            float legRadius = LegRadius * NpcLegThickScale;

            Rigidbody leftThigh = BuildLimb(npcRoot, pantsMaterial, "Leg_L_Upper",
                new Vector3(-HipX, HipY - LegLength * 0.5f, 0f),
                legRadius, LegLength, LegMass);
            AddJoint(leftThigh.gameObject, rootRigidbody, TopAnchor, 35f, 20f, -15f, 15f);

            Rigidbody leftShin = BuildLimb(npcRoot, pantsMaterial, "Leg_L_Lower",
                new Vector3(-HipX, HipY - LegLength - LegLength * 0.5f + Overlap, 0f),
                legRadius, LegLength, LegMass);
            AddJoint(leftShin.gameObject, leftThigh, TopAnchor, 60f, 25f, -10f, 10f);

            Rigidbody rightThigh = BuildLimb(npcRoot, pantsMaterial, "Leg_R_Upper",
                new Vector3(HipX, HipY - LegLength * 0.5f, 0f),
                legRadius, LegLength, LegMass);
            AddJoint(rightThigh.gameObject, rootRigidbody, TopAnchor, 35f, 20f, -15f, 15f);

            Rigidbody rightShin = BuildLimb(npcRoot, pantsMaterial, "Leg_R_Lower",
                new Vector3(HipX, HipY - LegLength - LegLength * 0.5f + Overlap, 0f),
                legRadius, LegLength, LegMass);
            AddJoint(rightShin.gameObject, rightThigh, TopAnchor, 60f, 25f, -10f, 10f);

            // Cartoon-body extras (VISUAL_PASS V6): a chunky shoe on each
            // leg's bottom cap, a cream mitten on each arm end. Built
            // here so the lower limbs exist to parent to; both are
            // collider- and Rigidbody-free visuals, so the ignore pass
            // below never sees them and the rig count stays ten.
            Material shoeMaterial = CreatePartMaterial(shoes);
            if (shoeMaterial != null)
            {
                shoeMaterial.SetColor("_TrimColor", Color.white);
                shoeMaterial.SetFloat("_TrimHeight", 0.30f);
                shoeMaterial.SetFloat("_Glossiness", 0.45f);
            }
            AddShoe(npcRoot, leftShin, "Shoe_L", shoeMaterial);
            AddShoe(npcRoot, rightShin, "Shoe_R", shoeMaterial);
            Material mittenMaterial = CreatePartMaterial(MittenColour);
            AddMitten(npcRoot, leftForearm, "Mitten_L", mittenMaterial);
            AddMitten(npcRoot, rightForearm, "Mitten_R", mittenMaterial);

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
            ToonMeshes.Swap(limb, ToonMeshes.Limb());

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

        /// <summary>
        /// Creates a tinted material through DefaultLitMaterial.Create(),
        /// the same path NpcLook colours its hat parts through — never a
        /// new shader or imported asset. Returns null when the factory
        /// fails; callers then skip the tint instead of assigning null.
        /// </summary>
        private static Material CreatePartMaterial(Color colour)
        {
            Material material = DefaultLitMaterial.CreateInk(0.012f, 1f);
            if (material != null)
            {
                material.color = colour;
            }
            return material;
        }

        /// <summary>
        /// Adds one chunky cartoon shoe parented to a lower-leg Rigidbody
        /// (VISUAL_PASS V6): a flattened sphere ShoeWidth x ShoeHeight x
        /// ShoeDepth in world metres — a sphere primitive is 1 m across,
        /// so its scale IS the size (the NpcLook.AddPart convention) —
        /// sitting on the leg's bottom cap (the foot plane) and pushed
        /// ShoeToeForward along the NPC's +Z so a toe sticks out. The
        /// sole lands exactly on the support capsule's bottom (root y
        /// -0.8, NpcController kFeetBelowRoot): the centre sits
        /// ShoeHeight / 2 above the shin's bottom tip, so the shoe's
        /// lowest point matches the foot plane to 0.000 m, and the leg
        /// thickness factor only scales x and z, so it matches the same
        /// at every thickness. Visual only: the primitive collider is
        /// destroyed on creation and no Rigidbody is added, so the rig,
        /// the collider ignore pass and every joint stay untouched.
        /// Parenting keeps the world placement (the BuildLimb pattern),
        /// so the shoe keeps its size and rides the leg through
        /// ragdoll — the reason the two shoes stay separate parts
        /// instead of one merged mesh.
        /// </summary>
        private static void AddShoe(GameObject npcRoot, Rigidbody shin,
            string shoeName, Material material)
        {
            // The leg's bottom cap in world space: the capsule primitive
            // spans local y = -1..+1, so (0, -1, 0) is the bottom tip at
            // any leg length, and TransformPoint applies the limb's scale.
            Vector3 centre = shin.transform.TransformPoint(new Vector3(0f, -1f, 0f));
            // Raise the centre by half the shoe height so the sole sits
            // on the foot plane instead of hanging ShoeHeight below it.
            centre += npcRoot.transform.TransformDirection(Vector3.up)
                * (ShoeHeight * 0.5f);
            centre += npcRoot.transform.TransformDirection(Vector3.forward)
                * ShoeToeForward;

            GameObject shoe = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            shoe.name = shoeName;
            ToonMeshes.Swap(shoe, ToonMeshes.Shoe());
            shoe.transform.position = centre;
            shoe.transform.rotation = Quaternion.identity;
            shoe.transform.localScale =
                new Vector3(ShoeWidth, ShoeHeight, ShoeDepth);
            shoe.layer = GameLayers.NPC;
            StripCollider(shoe);

            Renderer renderer = shoe.GetComponent<Renderer>();
            if (material != null && renderer != null)
            {
                renderer.material = material;
            }

            // Keep the world placement and follow the leg from here on.
            shoe.transform.SetParent(shin.transform);
            ToonMeshes.Absorb(shin.gameObject, shoe);
        }

        /// <summary>
        /// Adds one mitten hand capping an arm end (VISUAL_PASS V6): a
        /// sphere of radius MittenRadius (scale = diameter, since a
        /// sphere primitive is 1 m across) centred on the forearm's
        /// bottom tip, pushed MittenOutward along the body's local X
        /// (away from the centre line) and MittenForward along +Z so it
        /// clears the thickened thigh — +0.007 m gap at idle (see the
        /// constants' comment for the arithmetic) while still
        /// overlapping the forearm's bottom cap. Same visual-only
        /// rules as AddShoe: no collider, no Rigidbody, parented to
        /// the forearm so it rides the arm through ragdoll.
        /// </summary>
        private static void AddMitten(GameObject npcRoot, Rigidbody forearm,
            string mittenName, Material material)
        {
            // The arm's bottom tip in world space (see AddShoe).
            Vector3 centre = forearm.transform.TransformPoint(new Vector3(0f, -1f, 0f));
            // Outward = away from the body's centre line (the forearm's
            // local x sign: -1 left, +1 right), forward = the NPC's +Z,
            // both in the root's frame via TransformDirection.
            float sideSign = Mathf.Sign(forearm.transform.localPosition.x);
            centre += npcRoot.transform.TransformDirection(
                new Vector3(sideSign, 0f, 0f)) * MittenOutward;
            centre += npcRoot.transform.TransformDirection(Vector3.forward)
                * MittenForward;

            GameObject mitten = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            mitten.name = mittenName;
            mitten.transform.position = centre;
            mitten.transform.rotation = Quaternion.identity;
            mitten.transform.localScale = Vector3.one * (MittenRadius * 2f);
            mitten.layer = GameLayers.NPC;
            StripCollider(mitten);

            Renderer renderer = mitten.GetComponent<Renderer>();
            if (material != null && renderer != null)
            {
                renderer.material = material;
            }

            mitten.transform.SetParent(forearm.transform);
            ToonMeshes.Absorb(forearm.gameObject, mitten);
        }

        /// <summary>
        /// Destroys the collider a primitive ships with so the part stays
        /// visual only (the NpcLook.AddPart pattern): it never joins
        /// AddLimbs' collider ignore pass and never blocks the limbs or
        /// the floor. DestroyImmediate removes it the same frame.
        /// </summary>
        private static void StripCollider(GameObject part)
        {
            Collider collider = part.GetComponent<Collider>();
            if (collider != null)
            {
                Object.DestroyImmediate(collider);
            }
        }
    }
}
