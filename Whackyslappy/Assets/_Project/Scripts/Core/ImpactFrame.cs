using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Comic "impact frame": for a couple of frames on the strongest
    /// slaps the world is drawn completely differently — solid black
    /// background, scenery hidden, player/NPC renderers flat white.
    ///
    /// ImpactFrame.Trigger() is the only entry point; callers gate it,
    /// so only big hits flash. Like ImpactBurst, Trigger() lazily
    /// ensures one hidden host GameObject ("ImpactFrameHost",
    /// HideAndDontSave) and WarmUp() builds that host at boot without
    /// showing anything, so the first big slap never pays host cost
    /// mid-swing.
    ///
    /// Apply (guarded against re-entry): the deepest camera found in
    /// Camera.allCameras — or, if that scan comes back empty, the
    /// deepest camera of a second inactive-inclusive search that skips
    /// render-to-texture cameras — gets clearFlags = SolidColor with a
    /// black background (previous values, camera enabled flag included,
    /// saved first); RenderSettings.fog is
    /// forced off so the fog colour cannot fill the "black" sky; one
    /// FindObjectsByType<Renderer> pass hides every enabled Environment
    /// renderer and paints NPC/Player/PlayerHand renderers flat white
    /// through a cached MaterialPropertyBlock on "_Color" (the Standard
    /// main-colour property, the one Material.color aliases repo-wide),
    /// so no runtime material is touched.
    ///
    /// The hold runs on UNSCALED realtime: Update() checks a deadline
    /// held on Time.unscaledTime (never deltaTime) because hit-stop
    /// drops Time.timeScale to ~0.02 on the same slap, and a coroutine
    /// on this HideAndDontSave host never visibly ran in the WebGL
    /// player. A second Trigger while active only extends the
    /// deadline; a Trigger outside the pulse inside m_minInterval is
    /// ignored so a crowd cannot strobe. Restore runs in apply-reverse
    /// when the deadline passes and again from OnDisable/OnDestroy, so
    /// a frame can never be left in the shock state.
    /// </summary>
    public sealed class ImpactFrame : MonoBehaviour
    {
        // Gameplay hold is about two 60 fps frames; photo mode holds
        // long enough for the CI screenshot to land inside the flash.
        [SerializeField] private float m_gameplayHold = 0.033f;
        [SerializeField] private float m_photoHold = 0.6f;
        [SerializeField] private float m_minInterval = 0.4f;
        [SerializeField] private Color m_frameColor = Color.black;

        // Statics leak across play sessions (rule 21), so this is
        // nulled at SubsystemRegistration like ImpactBurst's host.
        private static ImpactFrame s_host;

        private MaterialPropertyBlock m_block;
        // Only the renderers THIS pulse changed, so restore re-enables
        // exactly what apply hid and clears exactly what apply tinted.
        private readonly List<Renderer> m_tinted = new List<Renderer>();
        private readonly List<Renderer> m_hidden = new List<Renderer>();

        private Camera m_cam;
        private bool m_savedCamEnabled;
        private CameraClearFlags m_savedClearFlags;
        private Color m_savedBackground;
        private bool m_savedFog;
        private bool m_applied;
        private float m_deadline;
        // Rule 11: default 0 would reject the first flash for
        // m_minInterval seconds after boot; -infinity never rejects.
        private float m_lastTrigger = float.NegativeInfinity;

        /// <summary>True while the world is in the shock state.</summary>
        public static bool Active => s_host != null && s_host.m_applied;

        /// <summary>
        /// Builds the hidden host without flashing anything, so the
        /// first big slap never builds the host mid-swing. Idempotent.
        /// </summary>
        public static void WarmUp()
        {
            EnsureHost();
        }

        public static void Trigger()
        {
            EnsureHost();
            s_host.TriggerPulse();
        }

        private static void EnsureHost()
        {
            if (s_host == null)
            {
                GameObject host = new GameObject("ImpactFrameHost");
                host.hideFlags = HideFlags.HideAndDontSave;
                s_host = host.AddComponent<ImpactFrame>();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            s_host = null;
        }

        private void Awake()
        {
            m_block = new MaterialPropertyBlock();
        }

        /// <summary>Photo mode exists only in the WebGL player build, so the
        /// photo-mode hold must be compile-gated the same way.</summary>
        private static float HoldSeconds(float gameplayHold, float photoHold)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return PhotoMode.Active ? photoHold : gameplayHold;
#else
            return gameplayHold;
#endif
        }

        private void TriggerPulse()
        {
            if (m_applied)
            {
                // Already shocking: extend the deadline, never re-apply
                // (re-Finding renderers mid-pulse could adopt a just-
                // spawned NPC and then restore it wrong).
                float hold = HoldSeconds(m_gameplayHold, m_photoHold);
                float extended = Time.unscaledTime + hold;
                if (extended > m_deadline)
                    m_deadline = extended;
                return;
            }

            if (Time.unscaledTime - m_lastTrigger < m_minInterval)
                return;

            if (!Apply())
                return;
            m_lastTrigger = Time.unscaledTime;
            // No coroutine: the hold is driven by the Update() deadline
            // check below, the same pattern ImpactBurst proves runs on a
            // HideAndDontSave host (its coroutine never visibly ran in
            // the WebGL player).
        }

        private void Update()
        {
            // Hit-stop sets Time.timeScale to ~0.02 on the same slap, so
            // the deadline is held on UNSCALED time, never deltaTime.
            // Apply sets m_deadline once per pulse and a Trigger during
            // a pulse only extends it; checking against Time.unscaledTime
            // every frame self-corrects and picks up extensions.
            if (m_applied && Time.unscaledTime >= m_deadline)
                Restore();
        }

        /// <summary>True when the shock state was actually entered.</summary>
        private bool Apply()
        {
            if (m_applied)
                return false;

            // The camera actually rendering is the one with the greatest
            // depth (last in the render order, so the one whose clear
            // colour fills the screen). Camera.allCameras lists only
            // ENABLED cameras and can come back empty when every camera
            // is disabled (PhotoMode disables the player camera on its
            // fixed shots), so if that scan finds nothing, search a
            // second, tag-independent source that includes disabled
            // cameras and keep the one with the greatest depth.
            Camera cam = null;
            Camera[] cams = Camera.allCameras;
            for (int i = 0; i < cams.Length; i++)
            {
                if (cams[i] == null)
                    continue;
                if (cam == null || cams[i].depth >= cam.depth)
                    cam = cams[i];
            }
            if (cam == null)
            {
                Camera[] any = Object.FindObjectsByType<Camera>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < any.Length; i++)
                {
                    if (any[i] == null || any[i].targetTexture != null)
                        continue;      // skip render-to-texture cameras
                    if (cam == null || any[i].depth >= cam.depth)
                        cam = any[i];
                }
            }
            Debug.Log("[shot] impact cams=" + cams.Length +
                      " pick=" + (cam != null ? cam.name : "none") +
                      " active=" + m_applied);
            if (cam == null)
                return false;

            m_cam = cam;
            // A camera found disabled stays disabled — the frame never
            // turns one on — but its state is recorded and restored
            // like the renderers' so the pulse ends as it started.
            m_savedCamEnabled = cam.enabled;
            m_savedClearFlags = cam.clearFlags;
            m_savedBackground = cam.backgroundColor;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = m_frameColor;

            // The fog colour would tint the far scenery back into the
            // "black" sky; fog is global RenderSettings state.
            m_savedFog = RenderSettings.fog;
            RenderSettings.fog = false;

            // One snapshot per pulse, never per frame.
            Renderer[] renderers =
                Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null)
                    continue;
                int layer = r.gameObject.layer;
                if (layer == GameLayers.Environment)
                {
                    // Scenery vanishes: remember only the ones that
                    // were already enabled so restore re-enables
                    // exactly those.
                    if (r.enabled)
                    {
                        r.enabled = false;
                        m_hidden.Add(r);
                    }
                }
                else if (layer == GameLayers.NPC || layer == GameLayers.Player ||
                         layer == GameLayers.PlayerHand)
                {
                    // Flat white through the property block only: the
                    // shared DefaultLit materials stay untouched.
                    // "_Color" is the Standard main-colour property
                    // (what Material.color aliases).
                    m_block.Clear();
                    m_block.SetColor("_Color", Color.white);
                    r.SetPropertyBlock(m_block);
                    m_tinted.Add(r);
                }
            }

            m_deadline = Time.unscaledTime +
                HoldSeconds(m_gameplayHold, m_photoHold);
            m_applied = true;
            return true;
        }

        private void Restore()
        {
            if (!m_applied)
                return;
            m_applied = false;

            // Reverse of the visible build-up, per spec: clear the
            // blocks, re-enable exactly the hidden scenery, then the
            // camera state, then fog. Null guards: a renderer can be
            // destroyed with its NPC mid-pulse.
            for (int i = 0; i < m_tinted.Count; i++)
            {
                Renderer r = m_tinted[i];
                if (r != null)
                    r.SetPropertyBlock(null);
            }
            m_tinted.Clear();

            for (int i = 0; i < m_hidden.Count; i++)
            {
                Renderer r = m_hidden[i];
                if (r != null)
                    r.enabled = true;
            }
            m_hidden.Clear();

            if (m_cam != null)
            {
                m_cam.clearFlags = m_savedClearFlags;
                m_cam.backgroundColor = m_savedBackground;
                // The frame must not leave the camera off: put back the
                // enabled state Apply recorded, the same way the hidden
                // renderers above are re-enabled.
                if (m_cam.enabled != m_savedCamEnabled)
                    m_cam.enabled = m_savedCamEnabled;
                m_cam = null;
            }

            RenderSettings.fog = m_savedFog;
        }

        // The host object lives until the scene tears down; either
        // callback fires, and Restore's m_applied guard makes the
        // double call harmless.
        private void OnDisable()
        {
            Restore();
        }

        private void OnDestroy()
        {
            Restore();
        }
    }
}
