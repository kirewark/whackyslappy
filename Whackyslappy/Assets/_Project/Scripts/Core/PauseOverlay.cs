using UnityEngine;

namespace WhackySlappy.Core
{
    /// <summary>Click-to-play / paused OnGUI screen, WebGL-player-only like PhotoMode:
    /// shown while the pointer is unlocked (the browser boots unlocked and Escape
    /// releases it) and photo mode is off, pausing through TimeScaleController
    /// until a left click re-locks the cursor via FirstPersonController.HandleCursorLock.
    /// The first (launch) card doubles as the how-to-play poster; after the first
    /// unlock the card becomes the compact pause card.</summary>
    public class PauseOverlay : MonoBehaviour
    {
        /// <summary>True while a title or pause card covers the screen.</summary>
        public static bool CardVisible;

        [SerializeField, Range(0f, 1f)] private float m_dimAlpha = 0.45f;

        private static readonly Color kInk = new Color(0.20f, 0.09f, 0.22f);
        private static readonly Color kCream = new Color(1.00f, 0.97f, 0.88f);
        private static readonly Color kGold = new Color(1.00f, 0.80f, 0.20f);
        private static readonly Color kCoral = new Color(1.00f, 0.42f, 0.36f);
        private static readonly Color kClear = new Color(0f, 0f, 0f, 0f);

        private static readonly string[] kKeys = { "WASD", "LEFT MOUSE", "RIGHT MOUSE", "SHIFT", "ESC" };
        private static readonly string[] kActions = { "WALK", "HOLD TO SLAP", "LEG SWEEP", "SPRINT", "PAUSE" };

        private bool m_shown, m_played;
        private GameObject m_stage;

        private void Update()
        {
            // Only show/hide transitions touch time — the single owner
            // TimeScaleController re-applies the freeze whenever hit-stop
            // changes while paused, so no per-frame "keep frozen" poll here.
            bool show = ShouldShow();
            if (show && !m_shown) { m_shown = true; TimeScaleController.SetPaused(true); OpenStage(); }
            else if (!show && m_shown) { m_shown = false; m_played = true; CloseStage(); TimeScaleController.SetPaused(false); }
            CardVisible = m_shown;
        }

        private static bool ShouldShow()
        {
            // The victory card owns the screen while it is up: never stack
            // the pause plaque on top of it (the win card restarts with R).
            if (WinState.CardVisible)
                return false;
#if UNITY_WEBGL && !UNITY_EDITOR
            if (PhotoMode.Active)
                return false;
            return Cursor.lockState != CursorLockMode.Locked;
#else
            return false; // inert in editor/test players: they never lock, pause would freeze tests
#endif
        }

        /// <summary>Photo mode only: shows the pause card instead of the title.</summary>
        internal void PreviewPause()
        {
            m_played = true;
            CloseStage();
        }

        private void OnDisable() { Restore(); }
        private void OnDestroy() { Restore(); }

        private void Restore()
        {
            CloseStage();
            if (m_shown) { m_shown = false; TimeScaleController.SetPaused(false); }
        }

        private void OpenStage()
        {
            if (!m_played && m_stage == null)
            {
                m_stage = new GameObject("TitleStage");
                m_stage.AddComponent<TitleStage>();
            }
        }

        private void CloseStage()
        {
            if (m_stage != null)
                Destroy(m_stage);
            m_stage = null;
        }

        private void OnGUI()
        {
            if (!m_shown || Event.current.type != EventType.Repaint)
                return;
            if (m_played)
                DrawPause(Screen.width, Screen.height);
            else
                DrawTitle(Screen.width, Screen.height);
        }

        /// <summary>Text height that fits a line into maxWidth.</summary>
        private static float Fit(string text, float height, float maxWidth)
        {
            float w = ChunkyText.Width(text, height);
            return w > maxWidth ? height * maxWidth / w : height;
        }

        private static void DrawTitle(float w, float h)
        {
            float cx = w * 0.5f;
            float size = Fit("WHACKY", h * 0.150f, w * 0.46f);
            // Two halves in two colours on one line, or stacked when narrow.
            float gap = size * 0.36f;
            float a = ChunkyText.Width("WHACKY", size), b = ChunkyText.Width("SLAPPY", size);
            float y = h * 0.17f;
            if (a + b + gap > w * 0.94f)
                size *= w * 0.94f / (a + b + gap);
            a = ChunkyText.Width("WHACKY", size);
            b = ChunkyText.Width("SLAPPY", size);
            gap = size * 0.36f;
            float left = cx - (a + b + gap) * 0.5f;
            ChunkyText.Draw(new Vector2(left + a * 0.5f, y), size, "WHACKY", kGold, kInk, 0.045f);
            ChunkyText.Draw(new Vector2(left + a + gap + b * 0.5f, y), size, "SLAPPY", kCoral, kInk, 0.045f);
            ChunkyText.Draw(new Vector2(cx, y + size * 0.98f), Fit("A SLAP PHYSICS COMEDY", h * 0.030f, w * 0.8f),
                "A SLAP PHYSICS COMEDY", kCream, kInk);

            float pulse = 1f + 0.035f * Mathf.Sin(Time.unscaledTime * 5f);
            float cta = Fit("CLICK TO PLAY", h * 0.046f, w * 0.5f) * pulse;
            float pillW = ChunkyText.Width("CLICK TO PLAY", cta) + cta * 2.4f, pillH = cta * 2.3f;
            var pill = new Rect(cx - pillW * 0.5f, h * 0.835f - pillH * 0.5f, pillW, pillH);
            Pill(new Rect(pill.x - 5f, pill.y - 5f, pillW + 10f, pillH + 14f), kInk);
            Pill(pill, kGold);
            ChunkyText.Draw(pill.center, cta, "CLICK TO PLAY", Color.white, kInk, 0f, 0f);

            DrawKeys(cx, h * 0.945f, h * 0.0185f, w * 0.94f);
        }

        /// <summary>One centred row of key caps with their actions.</summary>
        private static void DrawKeys(float cx, float y, float size, float maxWidth)
        {
            float total = KeysWidth(size);
            if (total > maxWidth)
            {
                size *= maxWidth / total;
                total = KeysWidth(size);
            }
            float x = cx - total * 0.5f;
            for (int i = 0; i < kKeys.Length; i++)
            {
                float capW = ChunkyText.Width(kKeys[i], size) + size * 1.4f;
                var cap = new Rect(x, y - size * 1.05f, capW, size * 2.1f);
                UiShapes.DrawRoundedRect(cap, kInk, Mathf.Max(3, Mathf.RoundToInt(size * 0.5f)));
                ChunkyText.Draw(cap.center, size, kKeys[i], kCream, kClear, 0f, 0f);
                x += capW + size * 0.7f;
                float actW = ChunkyText.Width(kActions[i], size);
                ChunkyText.Draw(new Vector2(x + actW * 0.5f, y), size, kActions[i], Color.white, kInk, 0f, 0f);
                x += actW + size * 2.2f;
            }
        }

        private static float KeysWidth(float size)
        {
            float total = -size * 2.2f;
            for (int i = 0; i < kKeys.Length; i++)
                total += ChunkyText.Width(kKeys[i], size) + ChunkyText.Width(kActions[i], size) + size * 4.3f;
            return total;
        }

        private void DrawPause(float w, float h)
        {
            GUI.color = new Color(0.10f, 0.05f, 0.16f, m_dimAlpha).linear;
            GUI.DrawTexture(new Rect(0f, 0f, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
            ChunkyText.Draw(new Vector2(w * 0.5f, h * 0.38f), Fit("PAUSED", h * 0.15f, w * 0.8f),
                "PAUSED", kGold, kInk, 0.03f);
            ChunkyText.Draw(new Vector2(w * 0.5f, h * 0.56f), Fit("CLICK TO RESUME", h * 0.042f, w * 0.8f),
                "CLICK TO RESUME", Color.white, kInk);
            DrawKeys(w * 0.5f, h * 0.945f, h * 0.0185f, w * 0.94f);
        }

        private static void Pill(Rect r, Color c)
        {
            UiShapes.DrawRoundedRect(r, c, Mathf.RoundToInt(Mathf.Min(r.height * 0.5f, 60f)));
        }
    }
}
