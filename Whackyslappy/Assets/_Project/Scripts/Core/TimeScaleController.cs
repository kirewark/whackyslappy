using UnityEngine;

namespace WhackySlappy.Core
{
    /// <summary>
    /// The single owner of Time.timeScale. Pause (PauseOverlay) and hit-stop
    /// (HitFeedback) register boolean requests here instead of writing
    /// Time.timeScale themselves, so they can never fight: pause wins while it
    /// is on, otherwise hit-stop applies, otherwise normal speed. The old
    /// PauseOverlay per-frame "keep frozen" poll is gone — the rule is
    /// re-applied on every request instead.
    /// </summary>
    public static class TimeScaleController
    {
        private static bool m_paused;
        private static bool m_hitStop;
        private static float m_hitStopScale = 1f;

        /// <summary>True while PauseOverlay holds the game frozen.</summary>
        public static bool Paused => m_paused;

        /// <summary>
        /// Called by PauseOverlay on show (true) and hide/OnDisable/OnDestroy
        /// (false). While paused, Time.timeScale is always 0 regardless of
        /// hit-stop requests.
        /// </summary>
        public static void SetPaused(bool paused)
        {
            m_paused = paused;
            Apply();
        }

        /// <summary>
        /// Called by HitFeedback when a freeze starts (true, with the slow
        /// scale) and when it ends (false). Ignored into the final value while
        /// paused: unpausing later restores the hit-stop scale if still active.
        /// </summary>
        public static void SetHitStop(bool active, float scale = 1f)
        {
            m_hitStop = active;
            m_hitStopScale = scale;
            Apply();
        }

        private static void Apply()
        {
            if (m_paused)
                Time.timeScale = 0f;
            else if (m_hitStop)
                Time.timeScale = m_hitStopScale;
            else
                Time.timeScale = 1f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            m_paused = false;
            m_hitStop = false;
            m_hitStopScale = 1f;
            Time.timeScale = 1f;
        }
    }
}
