using UnityEngine;
using WhackySlappy.NPC;

namespace WhackySlappy.Core
{
    /// <summary>
    /// The living title picture: three characters bounce in the meadow while a
    /// second camera drifts around them. Everything is removed on play. The
    /// game is paused meanwhile, so physics never sees the performers.
    /// </summary>
    public class TitleStage : MonoBehaviour
    {
        [SerializeField] private Vector3 m_centre = new Vector3(0f, 0f, 6.5f);
        [SerializeField] private float m_distance = 5.6f;

        private const int kCast = 3;
        private readonly Transform[] m_cast = new Transform[kCast];
        private readonly Vector3[] m_home = new Vector3[kCast];
        private readonly Transform[][] m_arms = new Transform[kCast][];
        private readonly Vector3[][] m_armPos = new Vector3[kCast][];
        private Camera m_cam, m_playerCam;
        private int m_savedMask;

        private static readonly string[] ArmNames = { "Arm_L_Upper", "Arm_L_Lower", "Arm_R_Upper", "Arm_R_Lower" };
        private static readonly Vector3[] Shoulders =
        {
            new Vector3(-0.33f, 0.68f, 0f), new Vector3(-0.33f, 0.68f, 0f),
            new Vector3(0.33f, 0.68f, 0f), new Vector3(0.33f, 0.68f, 0f)
        };

        private void Start()
        {
            // The player camera stays enabled (Camera.main users need it) but
            // draws nothing while the title camera covers the screen.
            m_playerCam = Camera.main;
            if (m_playerCam != null)
            {
                m_savedMask = m_playerCam.cullingMask;
                m_playerCam.cullingMask = 0;
                SetGrade(m_playerCam, false);
            }
            var camGo = new GameObject("TitleCamera");
            camGo.transform.SetParent(transform, false);
            m_cam = camGo.AddComponent<Camera>();
            m_cam.depth = 50f;
            m_cam.fieldOfView = 46f;
            m_cam.nearClipPlane = 0.1f;
            CameraFx.Attach(m_cam);
            for (int i = 0; i < kCast; i++)
            {
                Vector3 at = m_centre + new Vector3((i - 1) * 1.75f, 0f, i == 1 ? -0.5f : 0.25f);
                NpcController npc = NpcController.Create(at, null);
                npc.enabled = false;
                npc.AggroEnabled = false;
                m_cast[i] = npc.transform;
                m_home[i] = npc.transform.position;
                m_arms[i] = new Transform[ArmNames.Length];
                m_armPos[i] = new Vector3[ArmNames.Length];
                for (int a = 0; a < ArmNames.Length; a++)
                {
                    m_arms[i][a] = npc.transform.Find(ArmNames[a]);
                    if (m_arms[i][a] != null)
                        m_armPos[i][a] = m_arms[i][a].localPosition;
                }
                foreach (Rigidbody rb in npc.GetComponentsInChildren<Rigidbody>())
                    rb.interpolation = RigidbodyInterpolation.None;
            }
            Pose();
        }

        private void Update()
        {
            Pose();
        }

        private void Pose()
        {
            float t = Time.unscaledTime;
            float a = 180f + Mathf.Sin(t * 0.22f) * 16f;
            Vector3 eye = m_centre + Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 1.05f, m_distance);
            m_cam.transform.position = eye;
            // Aim above the heads: the cast fills the lower half, the title the upper.
            m_cam.transform.rotation = Quaternion.LookRotation(m_centre + Vector3.up * 1.75f - eye);

            for (int i = 0; i < kCast; i++)
            {
                if (m_cast[i] == null)
                    continue;
                float beat = t * 5.2f + i * 2.1f;
                float hop = Mathf.Abs(Mathf.Sin(beat));
                m_cast[i].position = m_home[i] + Vector3.up * hop * 0.20f;
                Vector3 look = eye - m_home[i];
                look.y = 0f;
                m_cast[i].rotation = Quaternion.LookRotation(look) * Quaternion.Euler(0f, 0f, Mathf.Sin(beat) * 7f);
                for (int k = 0; k < ArmNames.Length; k++)
                {
                    if (m_arms[i][k] == null)
                        continue;
                    float side = k < 2 ? -1f : 1f;
                    // Both halves share the shoulder swing; the forearm then
                    // bends about the elbow, so the arm never comes apart.
                    float swing = Mathf.Sin(beat * 2f + (k < 2 ? 0f : 1.3f));
                    Quaternion q = Quaternion.Euler(0f, 0f, side * (122f + swing * 12f));
                    Vector3 shoulder = Shoulders[k];
                    Vector3 rest = m_armPos[i][k] - new Vector3(side * 0.42f, 0.8f, 0f);
                    if (k % 2 == 0)
                    {
                        m_arms[i][k].localPosition = shoulder + q * rest;
                        m_arms[i][k].localRotation = q;
                        continue;
                    }
                    var elbow = new Vector3(0f, -0.40f, 0f);
                    Quaternion bend = q * Quaternion.Euler(0f, 0f, side * (28f + swing * 16f));
                    m_arms[i][k].localPosition = shoulder + q * elbow + bend * (rest - elbow);
                    m_arms[i][k].localRotation = bend;
                }
            }
        }

        private static void SetGrade(Camera cam, bool on)
        {
            var fx = cam.GetComponent<CameraFx>();
            if (fx != null)
                fx.enabled = on;
        }

        /// <summary>Clears the stage when play starts.</summary>
        private void OnDestroy()
        {
            if (m_playerCam != null)
            {
                m_playerCam.cullingMask = m_savedMask;
                SetGrade(m_playerCam, true);
            }
            for (int i = 0; i < kCast; i++)
                if (m_cast[i] != null)
                    Destroy(m_cast[i].gameObject);
        }
    }
}
