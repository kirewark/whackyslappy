using UnityEngine;
using WhackySlappy.NPC;
using WhackySlappy.Player;
using WhackySlappy.Slap;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Feeds the shaders each frame: clock, sun, things standing in the grass
    /// and the jelly ripple of a slapped NPC. Also queues contact shadows and
    /// flight smoke, and lowers the graphics cost when the game runs slowly.
    /// </summary>
    public class WorldFx : MonoBehaviour
    {
        [SerializeField] private float m_jellyRadius = 1.0f;
        [SerializeField] private float m_jellyAmount = 0.30f;
        [SerializeField] private float m_jellySeconds = 0.75f;
        [SerializeField] private float m_smokeSpeed = 5.5f;
        [SerializeField] private float m_swooshSpeed = 3.5f;
        [SerializeField] private float m_slowFps = 42f;

        private const int kBenders = 8;
        private const float kFpsWindow = 3f;

        private static readonly int ClockId = Shader.PropertyToID("_WsClock");
        private static readonly int SunId = Shader.PropertyToID("_WsSunDir");
        private static readonly int HitId = Shader.PropertyToID("_WsHit");
        private static readonly int HitDirId = Shader.PropertyToID("_WsHitDir");
        private static readonly int BendersId = Shader.PropertyToID("_WsBenders");

        private readonly Vector4[] m_benders = new Vector4[kBenders];
        private NpcController[] m_npcs = new NpcController[0];
        private Vector3[] m_npcLast = new Vector3[0];
        private float m_rescan, m_smoke, m_pollen;
        private Transform m_player, m_hand;
        private Vector3 m_handLast;

        private Transform m_hitNpc;
        private Vector3 m_hitOffset, m_hitDir;
        private float m_hitAge = 99f, m_hitStrength;

        private float m_fpsTime;
        private int m_fpsFrames, m_cuts;

        /// <summary>Starts the driver and pushes a first set of values.</summary>
        public static void Create(GameObject arenaRoot, Light sun)
        {
            Vector3 dir = SkyDressing.SunDirectionFrom(sun != null
                ? sun.transform.rotation : Quaternion.Euler(50f, -30f, 0f));
            Shader.SetGlobalVector(SunId, dir);
            Shader.SetGlobalVectorArray(BendersId, new Vector4[kBenders]);
            FxParticles.Create(arenaRoot.transform);
            if (arenaRoot.GetComponent<WorldFx>() == null)
                arenaRoot.AddComponent<WorldFx>();
#if !UNITY_EDITOR
            bool high = GraphicsQuality.Level == GraphicsQuality.Tier.High;
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = high ? ShadowResolution.VeryHigh : ShadowResolution.Medium;
            QualitySettings.shadowProjection = ShadowProjection.StableFit;
            QualitySettings.shadowCascades = high ? 2 : 1;
            QualitySettings.shadowDistance = high ? 46f : 24f;
            QualitySettings.antiAliasing = high ? 4 : 0;
#endif
        }

        private void OnEnable()
        {
            NpcController.AnyHit += OnHit;
        }

        private void OnDisable()
        {
            NpcController.AnyHit -= OnHit;
        }

        private void OnHit(NpcController npc, float strength, bool isSweep)
        {
            m_hitNpc = npc.transform;
            m_hitOffset = SlapFx.LastPoint - npc.transform.position;
            Camera cam = Camera.main;
            m_hitDir = cam != null ? npc.transform.position - cam.transform.position : Vector3.forward;
            m_hitDir.y = 0f;
            m_hitDir = m_hitDir.normalized;
            m_hitStrength = Mathf.Clamp(strength, 0.3f, 1.2f);
            m_hitAge = 0f;
        }

        private void LateUpdate()
        {
            Shader.SetGlobalFloat(ClockId, Time.unscaledTime);
            Rescan();
            PushJelly();
            PushBenders();
            TrailHand();
            Pollen();
            FxParticles.Tick();
            WatchFrameRate();
        }

        private void Rescan()
        {
            m_rescan -= Time.unscaledDeltaTime;
            if (m_rescan > 0f)
                return;
            m_rescan = 0.2f;
            m_npcs = FindObjectsByType<NpcController>(FindObjectsSortMode.InstanceID);
            m_npcLast = new Vector3[m_npcs.Length];
            for (int i = 0; i < m_npcs.Length; i++)
                m_npcLast[i] = m_npcs[i].transform.position;
            if (m_player == null)
            {
                var p = FindAnyObjectByType<FirstPersonController>();
                m_player = p != null ? p.transform : null;
            }
            if (m_hand == null)
            {
                var h = FindAnyObjectByType<SlapHand>();
                m_hand = h != null ? h.transform : null;
                if (m_hand != null && m_player != null)
                    m_handLast = m_player.InverseTransformPoint(m_hand.position);
            }
        }

        private void PushJelly()
        {
            m_hitAge += Time.deltaTime; // scaled: the dent holds during hit-stop
            Vector4 dir = Vector4.zero;
            if (m_hitNpc != null && m_hitAge < m_jellySeconds)
            {
                float k = m_hitAge / m_jellySeconds;
                float wave = Mathf.Cos(m_hitAge * 34f) * (1f - k) * (1f - k);
                dir = m_hitDir * (wave * m_jellyAmount * m_hitStrength);
                Vector3 at = m_hitNpc.position + m_hitOffset;
                Shader.SetGlobalVector(HitId, new Vector4(at.x, at.y, at.z, m_jellyRadius));
            }
            Shader.SetGlobalVector(HitDirId, dir);
        }

        private void PushBenders()
        {
            int n = 0;
            if (m_player != null)
            {
                Vector3 p = m_player.position;
                m_benders[n++] = new Vector4(p.x, p.y, p.z, 0.75f);
            }
            m_smoke -= Time.deltaTime;
            bool smoke = m_smoke <= 0f && Time.deltaTime > 0f;
            if (smoke)
                m_smoke = 0.035f;
            for (int i = 0; i < m_npcs.Length; i++)
            {
                if (m_npcs[i] == null)
                    continue;
                Vector3 p = m_npcs[i].transform.position;
                float feet = Mathf.Max(0f, p.y - 0.8f);
                if (n < kBenders)
                    m_benders[n++] = new Vector4(p.x, feet, p.z, 0.85f);
                FxParticles.GroundShadow(p, 0.62f + feet * 0.12f, 0.50f / (1f + feet * 1.6f));

                if (smoke)
                {
                    Vector3 v = (p - m_npcLast[i]) / Mathf.Max(Time.deltaTime, 0.001f);
                    if (v.magnitude > m_smokeSpeed && v.magnitude < 60f)
                        SlapFx.Puff(p + Random.insideUnitSphere * 0.2f, v * 0.12f, Random.Range(0.16f, 0.30f));
                }
                m_npcLast[i] = p;
            }
            while (n < kBenders)
                m_benders[n++] = new Vector4(0f, 99f, 0f, 0.001f);
            Shader.SetGlobalVectorArray(BendersId, m_benders);
        }

        private void TrailHand()
        {
            if (m_hand == null || m_player == null || Time.deltaTime <= 0f)
                return;
            // Measured against the body, so walking and turning leave no trail.
            Vector3 now = m_hand.position;
            Vector3 local = m_player.InverseTransformPoint(now);
            Vector3 before = m_handLast;
            if ((local - before).magnitude / Time.deltaTime > m_swooshSpeed)
                SlapFx.Swoosh(m_player.TransformPoint(before), now);
            m_handLast = local;
        }

        private void Pollen()
        {
            if (!SkyDressing.HasMotesFor(GraphicsQuality.Level) || m_player == null)
                return;
            m_pollen -= Time.deltaTime;
            if (m_pollen > 0f)
                return;
            m_pollen = 0.16f;
            SlapFx.Pollen(m_player.position);
        }

        /// <summary>
        /// Averages three seconds of real play. Too slow: first drop smoothing
        /// and shadow range, then half of the grass. An explicit ?q= wins.
        /// </summary>
        private void WatchFrameRate()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (m_cuts >= 2 || PhotoMode.Active || Time.timeScale < 0.5f || PauseOverlay.CardVisible
                || GraphicsQuality.QueryValue(Application.absoluteURL, "q") != null
                || Time.unscaledDeltaTime > 0.5f)
                return;
            m_fpsTime += Time.unscaledDeltaTime;
            m_fpsFrames++;
            if (m_fpsTime < kFpsWindow)
                return;
            float fps = m_fpsFrames / m_fpsTime;
            m_fpsTime = 0f;
            m_fpsFrames = 0;
            if (fps >= m_slowFps)
                return;
            m_cuts++;
            Debug.Log("[quality] " + Mathf.RoundToInt(fps) + " fps, step down " + m_cuts);
            if (m_cuts == 1)
            {
                QualitySettings.antiAliasing = 0;
                QualitySettings.shadowDistance = 22f;
                QualitySettings.shadowCascades = 1;
                CameraFx.StepLimit = 3;
            }
            else
            {
                GrassTufts.ThinOut();
            }
#endif
        }
    }
}
