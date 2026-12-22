using UnityEngine;
using WhackySlappy.Core;

namespace WhackySlappy.NPC
{
    /// <summary>
    /// Silly reactive cartoon face for the NPC head: bulging googly eyes
    /// with dark pupils, tilted brow bars, a five-cube parabolic grin,
    /// blush cheeks and a tongue. Expressions (Idle, Angry, Recover, Hurt,
    /// Hit, Dizzy, Dead) are made by lerping face-part transforms toward
    /// per-expression targets. Built once by Build(); the head itself is
    /// never rescaled.
    /// </summary>
    public class NpcFace : MonoBehaviour
    {
        public enum Expression { Idle, Angry, Recover, Hurt, Hit, Dizzy, Dead }

        [Header("Tuning")]
        [SerializeField] private float m_lerpSpeed = 12f;
        [SerializeField] private float m_orbitSpeed = 8f;        // Dizzy pupil orbit, rad/s
        [SerializeField] private float m_blinkMinDelay = 2f;     // Idle blink, seconds
        [SerializeField] private float m_blinkMaxDelay = 5f;
        [SerializeField] private float m_blinkDuration = 0.12f;
        [SerializeField] private float m_hurtDuration = 0.6f;    // Hurt flinch, seconds

        // Part transforms (cached once, never fetched in Update).
        private Transform m_leftEye, m_rightEye;
        private Transform m_leftPupil, m_rightPupil;
        private Transform m_leftBrow, m_rightBrow;
        private Transform m_mouth, m_tongue;
        private bool m_ready;

        // Base geometry in Face local space (unit scale, front is +Z).
        // NpcController.Create reparents the Face onto the head and
        // divides out the head's 0.6 scale, so 1 Face unit is 1 world
        // metre and the head is a radius-0.3 sphere centred on the Face
        // origin; parts pushed onto the surface use SurfaceZ(x, y).
        private const float HeadRadius = 0.3f;

        // Eyes: big white googly spheres of radius 0.085 (scale 0.17),
        // centres pushed onto the head sphere surface at x +-0.085,
        // y +0.09 so they bulge halfway out of the face.
        private const float EyeX = 0.092f;
        private const float EyeY = 0.09f;
        private static readonly Vector3 EyeBaseScale = new Vector3(0.18f, 0.20f, 0.17f);
        private static readonly float EyeZ = SurfaceZ(EyeX, EyeY);
        private static readonly Vector3 LeftEyePos = new Vector3(-EyeX, EyeY, EyeZ);
        private static readonly Vector3 RightEyePos = new Vector3(EyeX, EyeY, EyeZ);

        // Pupils: dark spheres of radius 0.045 (scale 0.09) sitting
        // PupilOffset in front of each sclera centre along the face
        // normal. The head sphere is centred on the Face origin, so the
        // normal at a surface point IS its normalised position.
        private const float PupilOffset = 0.055f;
        private static readonly Vector3 PupilBaseScale = new Vector3(0.09f, 0.09f, 0.09f);
        private static readonly Vector3 LeftEyeNormal = LeftEyePos / HeadRadius;
        private static readonly Vector3 RightEyeNormal = RightEyePos / HeadRadius;
        private static readonly Vector3 LeftPupilPos = LeftEyePos + LeftEyeNormal * PupilOffset;
        private static readonly Vector3 RightPupilPos = RightEyePos + RightEyeNormal * PupilOffset;

        // Brows: dark bars above the eyes, rolled +-BrowTiltDeg at idle
        // so the inner ends lift for the surprised, silly read.
        private static readonly Vector3 LeftBrowPos = new Vector3(-EyeX, 0.215f, 0.262f);
        private static readonly Vector3 RightBrowPos = new Vector3(EyeX, 0.215f, 0.262f);
        private static readonly Vector3 BrowBaseScale = new Vector3(0.17f, 0.055f, 0.06f);
        private const float BrowTiltDeg = 12f;
        private static readonly Quaternion LeftBrowIdleRot = Quaternion.Euler(0f, 0f, BrowTiltDeg);
        private static readonly Quaternion RightBrowIdleRot = Quaternion.Euler(0f, 0f, -BrowTiltDeg);

        // Mouth: five small dark cubes on a parabola (centres span x
        // -0.06..+0.06, the ends lifted GrinEndLift over the middle, so
        // the whole grin stands ~0.05 tall), merged into ONE mesh by
        // BuildGrin. The merged GameObject sits at GrinCentre with unit
        // scale; MouthBaseScale stays the expression multiplier base.
        private const int GrinCubeCount = 9;
        private const float GrinHalfWidth = 0.085f;
        private const float GrinEndLift = 0.04f;
        private const float GrinBaseY = -0.115f;
        private static readonly Vector3 GrinCubeScale = new Vector3(0.034f, 0.028f, 0.03f);
        private static readonly Vector3 GrinCentre =
            new Vector3(0f, GrinBaseY, SurfaceZ(0f, GrinBaseY));
        private static readonly Vector3 MouthBaseScale = Vector3.one;


        private static readonly Vector3 TonguePos = new Vector3(0f, -0.130f, 0.3f);
        private const float OrbitR = 0.045f;   // Dizzy pupil orbit radius around eye centre.
        private const float CrossShift = 0.035f; // Hit pupils slide toward the nose.

        // Current targets, lerped to every frame (struct fields, no allocations).
        private Vector3 m_leftEyeScaleT, m_rightEyeScaleT;
        private Vector3 m_leftPupilPosT, m_rightPupilPosT;
        private Vector3 m_leftPupilScaleT, m_rightPupilScaleT;
        private Vector3 m_leftBrowPosT, m_rightBrowPosT;
        private Quaternion m_leftBrowRotT, m_rightBrowRotT;
        private Vector3 m_mouthScaleT;

        private Expression m_expression = Expression.Idle;
        private float m_returnTimer;   // >0 counts down, then expression resets to Idle.
        private float m_dizzyAngle;
        private float m_blinkIn = 2f;  // Seconds until the next blink.
        private float m_blinkTimer;    // >0 while a blink is playing.

        /// <summary>
        /// Builds the face as a unit-scale 'Face' child of the head's parent
        /// (the NPC root), placed at the head centre, so head scaling never
        /// distorts the parts. Colliders are destroyed: these are visual only.
        /// NOTE: NpcController.Create reparents the Face onto the head
        /// itself right after Build (zeroing the local position and
        /// dividing out the head's local scale) so the face rides the head
        /// through the neck joint instead of hanging where the head used to
        /// be; the parent-at-Build choice only keeps the parts at full size
        /// during construction.
        /// </summary>
        public static NpcFace Build(Transform npcRoot, Transform head, Material baseMaterial)
        {
            Transform faceParent = head.parent != null ? head.parent : npcRoot;

            var faceGO = new GameObject("Face");
            faceGO.transform.SetParent(faceParent, false);
            faceGO.transform.localPosition = head.localPosition;
            faceGO.transform.localRotation = head.localRotation;
            faceGO.transform.localScale = Vector3.one;
            faceGO.layer = head.gameObject.layer;

            var face = faceGO.AddComponent<NpcFace>();

            int layer = head.gameObject.layer;

            // Eyes: big white googly spheres, centres pushed onto the
            // head sphere surface so they bulge out of the face.
            face.m_leftEye = MakePart("EyeL", PrimitiveType.Sphere, faceGO.transform,
                LeftEyePos, EyeBaseScale, baseMaterial, Color.white, layer).transform;
            face.m_rightEye = MakePart("EyeR", PrimitiveType.Sphere, faceGO.transform,
                RightEyePos, EyeBaseScale, baseMaterial, Color.white, layer).transform;

            // Pupils: dark spheres sitting PupilOffset in front of each
            // sclera centre along the face normal.
            face.m_leftPupil = MakePart("PupilL", PrimitiveType.Sphere, faceGO.transform,
                LeftPupilPos, PupilBaseScale,
                baseMaterial, new Color(0.05f, 0.05f, 0.05f), layer).transform;
            face.m_rightPupil = MakePart("PupilR", PrimitiveType.Sphere, faceGO.transform,
                RightPupilPos, PupilBaseScale,
                baseMaterial, new Color(0.05f, 0.05f, 0.05f), layer).transform;

            // Brows: thick dark bars above the eyes, rolled +-12 degrees
            // at idle so the inner ends lift (surprised and silly).
            face.m_leftBrow = MakePart("BrowL", PrimitiveType.Sphere, faceGO.transform,
                LeftBrowPos, BrowBaseScale, baseMaterial,
                new Color(0.15f, 0.12f, 0.1f), layer).transform;
            face.m_rightBrow = MakePart("BrowR", PrimitiveType.Sphere, faceGO.transform,
                RightBrowPos, BrowBaseScale, baseMaterial,
                new Color(0.15f, 0.12f, 0.1f), layer).transform;
            face.m_leftBrow.localRotation = LeftBrowIdleRot;
            face.m_rightBrow.localRotation = RightBrowIdleRot;

            // Cheeks: pale warm blush spheres below the eyes.

            // Mouth: five dark cubes on a parabola, merged into one mesh
            // (one extra GameObject never exists; see BuildGrin).
            face.m_mouth = BuildGrin(faceGO.transform, baseMaterial, layer);

            // Tongue: small red sphere, hidden until Hit or Dizzy.
            face.m_tongue = MakePart("Tongue", PrimitiveType.Sphere, faceGO.transform,
                TonguePos, new Vector3(0.05f, 0.05f, 0.05f), baseMaterial,
                new Color(0.85f, 0.2f, 0.2f), layer).transform;
            face.m_tongue.gameObject.SetActive(false);

            foreach (Transform pupil in new[] { face.m_leftPupil, face.m_rightPupil })
            {
                GameObject glint = MakePart("Glint", PrimitiveType.Sphere, pupil,
                    new Vector3(0.16f, 0.24f, 0.36f), Vector3.one * 0.34f, baseMaterial, Color.white, layer);
                ToonMeshes.Absorb(pupil.gameObject, glint);
            }
            foreach (Renderer r in faceGO.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (r.name.StartsWith("Pupil") || r.name == "Mouth")
                    r.sharedMaterial.SetFloat("_OutlineWidth", 0f);
                if (r.name.StartsWith("Eye") || r.name.StartsWith("Pupil"))
                    r.sharedMaterial.SetFloat("_Glossiness", 0.7f);
            }
            face.InitTargets();
            return face;
        }

        /// <summary>
        /// Requests an expression; a live one only yields to a higher enum
        /// value (Idle < Angry < Recover < Hurt < Hit < Dizzy < Dead; Idle
        /// may replace Angry). Lapsed Hit chains to Hurt; Dead is final.
        /// </summary>
        public void SetExpression(Expression e, float duration)
        {
            if ((int)e < (int)m_expression &&
                !(e == Expression.Idle && m_expression == Expression.Angry))
                return;

            m_expression = e;
            m_returnTimer = Mathf.Max(0f, duration);
            if (e == Expression.Dizzy)
                m_dizzyAngle = 0f;
        }

        private static GameObject MakePart(string name, PrimitiveType type, Transform parent,
            Vector3 localPos, Vector3 localScale, Material baseMaterial, Color color, int layer)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localScale = localScale;
            part.layer = layer;

            // Visual only: remove the primitive collider so nothing on the NPC
            // layer adds hit surface to the face.
            var col = part.GetComponent<Collider>();
            if (col != null)
                Destroy(col);

            // Clone the head material the caller passes (or a DefaultLitMaterial
            // Standard-shader base when it passes none), then tint it.
            var renderer = part.GetComponent<Renderer>();
            var mat = baseMaterial != null
                ? new Material(baseMaterial)
                : DefaultLitMaterial.Create();
            if (mat != null)
            {
                mat.color = color;
                renderer.sharedMaterial = mat;
            }

            return part;
        }

        /// <summary>
        /// Front z of the head sphere (radius HeadRadius, centred on the
        /// Face origin) at a given x/y — where a part's centre sits when
        /// it is pushed onto the surface. Returns 0 past the sphere edge.
        /// </summary>
        private static float SurfaceZ(float x, float y)
        {
            float r2 = HeadRadius * HeadRadius - x * x - y * y;
            // ToonMeshes.Head has cheeks: follow the same bulge, or the
            // mouth sinks into the skin.
            float k = y / (2f * HeadRadius) + 0.20f;
            float jowl = 1f + 0.07f * Mathf.Exp(-k * k / 0.03f);
            return r2 > 0f ? Mathf.Sqrt(r2) * jowl + 0.004f : 0f;
        }

        /// <summary>
        /// Builds the grin as ONE merged mesh (the SkyDressing cloud
        /// pattern): five dark cubes on a parabola across the face, each
        /// pushed onto the head sphere surface, combined with
        /// CombineMeshes and the template cube destroyed again, so the
        /// mouth still costs one GameObject and one draw call. The merged
        /// GO sits at GrinCentre with unit scale, so the expression code
        /// scales the whole grin like the old single cube.
        /// </summary>
        private static Transform BuildGrin(Transform faceGO, Material baseMaterial, int layer)
        {
            // One cube template supplies the mesh for all five instances.

            var instances = new CombineInstance[GrinCubeCount];
            for (int i = 0; i < GrinCubeCount; i++)
            {
                // t runs -1..+1 across the grin; the parabola lifts the
                // ends GrinEndLift over the middle cube.
                float t = -1f + 2f * i / (GrinCubeCount - 1);
                float x = t * GrinHalfWidth;
                float y = GrinBaseY + GrinEndLift * t * t;
                instances[i] = new CombineInstance
                {
                    mesh = ToonMeshes.Ball(),
                    transform = Matrix4x4.TRS(
                        new Vector3(x, y, SurfaceZ(x, y)) - GrinCentre,
                        Quaternion.identity,
                        GrinCubeScale)
                };
            }

            Mesh grin = new Mesh { name = "NpcFace_Grin" };
            grin.CombineMeshes(instances, true, true);
            grin.RecalculateBounds();

            var mouth = new GameObject("Mouth");
            mouth.transform.SetParent(faceGO, false);
            mouth.transform.localPosition = GrinCentre;
            mouth.transform.localScale = Vector3.one;
            mouth.layer = layer;
            mouth.AddComponent<MeshFilter>().sharedMesh = grin;

            // Same material contract as MakePart: clone the head material
            // the caller passes, or fall back to a DefaultLitMaterial.
            var renderer = mouth.AddComponent<MeshRenderer>();
            var mat = baseMaterial != null
                ? new Material(baseMaterial)
                : DefaultLitMaterial.Create();
            if (mat != null)
            {
                mat.color = new Color(0.28f, 0.09f, 0.09f);
                renderer.sharedMaterial = mat;
            }

            return mouth.transform;
        }

        private void InitTargets()
        {
            SetIdleTargets(1f);
            m_ready = true;
        }

        private void Update()
        {
            if (!m_ready)
                return;

            float dt = Time.deltaTime;

            // Auto-return: a lapsed slap face settles into a short Hurt
            // flinch before Idle; chase re-asserts Angry next tick.
            if (m_returnTimer > 0f)
            {
                m_returnTimer -= dt;
                if (m_returnTimer <= 0f)
                {
                    bool wasHit = m_expression == Expression.Hit;
                    m_expression = wasHit ? Expression.Hurt : Expression.Idle;
                    m_returnTimer = wasHit ? m_hurtDuration : 0f;
                }
            }

            // Idle blink timer.
            if (m_expression == Expression.Idle)
            {
                if (m_blinkTimer > 0f)
                {
                    m_blinkTimer -= dt;
                }
                else
                {
                    m_blinkIn -= dt;
                    if (m_blinkIn <= 0f)
                    {
                        m_blinkTimer = m_blinkDuration;
                        m_blinkIn = Random.Range(m_blinkMinDelay, m_blinkMaxDelay);
                    }
                }
            }
            else
            {
                m_blinkTimer = 0f;
            }

            float blinkY = m_blinkTimer > 0f ? 0.1f : 1f;

            switch (m_expression)
            {
                case Expression.Hit:
                    SetHitTargets();
                    break;
                case Expression.Dizzy:
                    m_dizzyAngle += m_orbitSpeed * dt;
                    SetDizzyTargets();
                    break;
                case Expression.Recover:
                    SetRecoverTargets();
                    break;
                case Expression.Angry:
                    SetAngryTargets();
                    break;
                case Expression.Hurt:
                    SetHurtTargets();
                    break;
                case Expression.Dead:
                    SetDeadTargets();
                    break;
                default:
                    SetIdleTargets(blinkY);
                    break;
            }

            // Tongue shows from Hit upward (Hit, Dizzy, Dead). Toggle once.
            bool showTongue = (int)m_expression >= (int)Expression.Hit;
            if (m_tongue.gameObject.activeSelf != showTongue)
                m_tongue.gameObject.SetActive(showTongue);

            // Ease every part toward its target.
            float t = Mathf.Clamp01(dt * m_lerpSpeed);
            m_leftEye.localScale = Vector3.Lerp(m_leftEye.localScale, m_leftEyeScaleT, t);
            m_rightEye.localScale = Vector3.Lerp(m_rightEye.localScale, m_rightEyeScaleT, t);
            m_leftPupil.localPosition = Vector3.Lerp(m_leftPupil.localPosition, m_leftPupilPosT, t);
            m_rightPupil.localPosition = Vector3.Lerp(m_rightPupil.localPosition, m_rightPupilPosT, t);
            m_leftPupil.localScale = Vector3.Lerp(m_leftPupil.localScale, m_leftPupilScaleT, t);
            m_rightPupil.localScale = Vector3.Lerp(m_rightPupil.localScale, m_rightPupilScaleT, t);
            m_leftBrow.localPosition = Vector3.Lerp(m_leftBrow.localPosition, m_leftBrowPosT, t);
            m_rightBrow.localPosition = Vector3.Lerp(m_rightBrow.localPosition, m_rightBrowPosT, t);
            m_leftBrow.localRotation = Quaternion.Slerp(m_leftBrow.localRotation, m_leftBrowRotT, t);
            m_rightBrow.localRotation = Quaternion.Slerp(m_rightBrow.localRotation, m_rightBrowRotT, t);
            m_mouth.localScale = Vector3.Lerp(m_mouth.localScale, m_mouthScaleT, t);
        }

        private void SetIdleTargets(float blinkY)
        {
            m_leftEyeScaleT = new Vector3(EyeBaseScale.x, EyeBaseScale.y * blinkY, EyeBaseScale.z);
            m_rightEyeScaleT = new Vector3(EyeBaseScale.x, EyeBaseScale.y * blinkY, EyeBaseScale.z);
            m_leftPupilPosT = LeftPupilPos;
            m_rightPupilPosT = RightPupilPos;
            m_leftPupilScaleT = PupilBaseScale;
            m_rightPupilScaleT = PupilBaseScale;
            m_leftBrowPosT = LeftBrowPos;
            m_rightBrowPosT = RightBrowPos;
            // Idle keeps the +-12 degree brow tilt.
            m_leftBrowRotT = LeftBrowIdleRot;
            m_rightBrowRotT = RightBrowIdleRot;
            m_mouthScaleT = MouthBaseScale;
        }

        private void SetHitTargets()
        {
            // Eyes pop big; pupils shrink and go cross-eyed.
            m_leftEyeScaleT = EyeBaseScale * 1.6f;
            m_rightEyeScaleT = EyeBaseScale * 1.6f;
            // The eye is x1.6, so its surface sits further out; the pupils
            // ride out along the face normal to stay in front of it.
            m_leftPupilPosT = LeftEyePos + LeftEyeNormal * 0.13f
                + new Vector3(CrossShift, 0f, 0f);
            m_rightPupilPosT = RightEyePos + RightEyeNormal * 0.13f
                - new Vector3(CrossShift, 0f, 0f);
            m_leftPupilScaleT = PupilBaseScale * 0.5f;
            m_rightPupilScaleT = PupilBaseScale * 0.5f;
            // Brows raised and angled (inner ends down, like a dazed glare).
            m_leftBrowPosT = LeftBrowPos + new Vector3(0f, 0.045f, 0f);
            m_rightBrowPosT = RightBrowPos + new Vector3(0f, 0.045f, 0f);
            m_leftBrowRotT = Quaternion.Euler(0f, 0f, -25f);
            m_rightBrowRotT = Quaternion.Euler(0f, 0f, 25f);
            // Mouth stretches into a wide-open O.
            m_mouthScaleT = new Vector3(
                MouthBaseScale.x * 0.6f,
                MouthBaseScale.y * 3.0f,
                MouthBaseScale.z);
        }

        private void SetDizzyTargets()
        {
            // Pupils orbit their idle positions.
            float x = Mathf.Cos(m_dizzyAngle) * OrbitR;
            float y = Mathf.Sin(m_dizzyAngle) * OrbitR;
            m_leftPupilPosT = LeftPupilPos + new Vector3(x, y, 0f);
            m_rightPupilPosT = RightPupilPos + new Vector3(x, y, 0f);
            m_leftPupilScaleT = PupilBaseScale;
            m_rightPupilScaleT = PupilBaseScale;
            m_leftEyeScaleT = EyeBaseScale;
            m_rightEyeScaleT = EyeBaseScale;
            // Brows keep the idle tilt, mouth wobbles via y-scale.
            m_leftBrowPosT = LeftBrowPos;
            m_rightBrowPosT = RightBrowPos;
            m_leftBrowRotT = LeftBrowIdleRot;
            m_rightBrowRotT = RightBrowIdleRot;
            m_mouthScaleT = new Vector3(
                MouthBaseScale.x * 1.2f,
                MouthBaseScale.y * (1.4f + 0.8f * Mathf.Sin(m_dizzyAngle * 1.3f)),
                MouthBaseScale.z);
        }

        private void SetRecoverTargets()
        {
            // Groggy and a bit sad: normal eyes, sad brows, small mouth.
            m_leftEyeScaleT = EyeBaseScale;
            m_rightEyeScaleT = EyeBaseScale;
            m_leftPupilPosT = LeftPupilPos;
            m_rightPupilPosT = RightPupilPos;
            m_leftPupilScaleT = PupilBaseScale;
            m_rightPupilScaleT = PupilBaseScale;
            // Inner brow ends lift for a sad look.
            m_leftBrowPosT = LeftBrowPos + new Vector3(0f, 0.02f, 0f);
            m_rightBrowPosT = RightBrowPos + new Vector3(0f, 0.02f, 0f);
            m_leftBrowRotT = Quaternion.Euler(0f, 0f, 15f);
            m_rightBrowRotT = Quaternion.Euler(0f, 0f, -15f);
            m_mouthScaleT = new Vector3(
                MouthBaseScale.x * 0.7f,
                MouthBaseScale.y * 0.6f,
                MouthBaseScale.z);
        }

        private void SetAngryTargets()
        {
            SetIdleTargets(1f);
            m_leftEyeScaleT.y *= 0.75f;
            m_rightEyeScaleT.y *= 0.75f;
            m_leftBrowPosT = LeftBrowPos + new Vector3(0.015f, -0.03f, 0f);
            m_rightBrowPosT = RightBrowPos + new Vector3(-0.015f, -0.03f, 0f);
            m_leftBrowRotT = Quaternion.Euler(0f, 0f, -32f);
            m_rightBrowRotT = Quaternion.Euler(0f, 0f, 32f);
            m_mouthScaleT = new Vector3(MouthBaseScale.x * 1.25f, MouthBaseScale.y * 0.5f,
                MouthBaseScale.z);
        }

        // Flinch: brows up-in, squinted eyes, shrunken pupils, small mouth.
        private void SetHurtTargets()
        {
            SetIdleTargets(1f);
            m_leftEyeScaleT.y *= 0.45f;
            m_rightEyeScaleT.y *= 0.45f;
            m_leftPupilScaleT = PupilBaseScale * 0.6f;
            m_rightPupilScaleT = PupilBaseScale * 0.6f;
            m_leftBrowPosT = LeftBrowPos + new Vector3(0.02f, 0.05f, 0f);
            m_rightBrowPosT = RightBrowPos + new Vector3(-0.02f, 0.05f, 0f);
            m_leftBrowRotT = Quaternion.Euler(0f, 0f, 18f);
            m_rightBrowRotT = Quaternion.Euler(0f, 0f, -18f);
            m_mouthScaleT = new Vector3(MouthBaseScale.x * 0.8f, MouthBaseScale.y * 1.6f,
                MouthBaseScale.z);
        }

        private void SetDeadTargets()
        {
            SetIdleTargets(1f);
            m_leftEyeScaleT.y *= 0.15f;
            m_rightEyeScaleT.y *= 0.15f;
            m_leftPupilScaleT = PupilBaseScale * 0.35f;
            m_rightPupilScaleT = PupilBaseScale * 0.35f;
            m_mouthScaleT = new Vector3(MouthBaseScale.x * 0.9f, MouthBaseScale.y * 2.6f,
                MouthBaseScale.z);
        }

        /// <summary>Back to Idle; clears a final Dead face for a recycle.</summary>
        public void ResetToIdle()
        {
            m_expression = Expression.Idle;
            m_returnTimer = 0f;
        }
    }
}
