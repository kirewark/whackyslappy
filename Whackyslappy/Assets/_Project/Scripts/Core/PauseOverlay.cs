using UnityEngine;

namespace WhackySlappy.Core
{
    /// <summary>Click-to-play / paused OnGUI screen, WebGL-player-only like PhotoMode:
    /// shown while the pointer is unlocked (the browser boots unlocked and Escape
    /// releases it) and photo mode is off, pausing through TimeScaleController
    /// until a left click re-locks the cursor via FirstPersonController.HandleCursorLock.</summary>
    public class PauseOverlay : MonoBehaviour
    {
        [SerializeField] private int m_titleFontSize = 72;
        [SerializeField] private int m_taglineFontSize = 22;
        [SerializeField] private int m_hintFontSize = 24;
        [SerializeField] private int m_controlsFontSize = 15;
        [SerializeField, Range(0f, 1f)] private float m_dimAlpha = 0.35f;

        // Poster look: a lower full-screen dim plus a centred dark
        // plaque, so the arena stays visible around the title block.
        private const float kPlaqueWidthCap = 720f;
        private const float kPlaqueHeight = 320f;
        private const float kPlaqueTop = 0.22f;    // fraction of screen height
        private static readonly Color kOutline = new Color(0f, 0f, 0f, 0.85f);
        private static readonly Color kTaglineFace = new Color(1f, 0.85f, 0.4f);
        private static readonly Color kPlaqueTint = new Color(0f, 0f, 0f, 0.45f);

        // Keys verified against PlayerInputReader bindings and README controls.
        private const string kTitle = "WHACKYSLAPPY";
        private const string kTagline = "a slap physics comedy";
        private const string kHintFirst = "Click to play";
        private const string kHintResume = "Paused - click to resume";
        private const string kControls =
            "WASD move    Space jump    Left Shift sprint\n" +
            "Hold Left Mouse slap (drag steers the swing)    Right Mouse leg sweep\n" +
            "Esc pause    Click to resume";

        private GUIStyle m_titleStyle, m_taglineStyle, m_hintStyle, m_controlsStyle;
        private bool m_shown, m_played;

        private void Update()
        {
            // Only show/hide transitions touch time — the single owner
            // TimeScaleController re-applies the freeze whenever hit-stop
            // changes while paused, so no per-frame "keep frozen" poll here.
            bool show = ShouldShow();
            if (show && !m_shown) { m_shown = true; TimeScaleController.SetPaused(true); }
            else if (!show && m_shown) { m_shown = false; m_played = true; TimeScaleController.SetPaused(false); }
        }

        private static bool ShouldShow()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (PhotoMode.Active)
                return false;
            return Cursor.lockState != CursorLockMode.Locked;
#else
            return false; // inert in editor/test players: they never lock, pause would freeze tests
#endif
        }

        private void OnDisable() { Restore(); }
        private void OnDestroy() { Restore(); }

        private void Restore()
        {
            if (m_shown) { m_shown = false; TimeScaleController.SetPaused(false); }
        }

        private void OnGUI()
        {
            if (!m_shown)
                return;
            if (m_titleStyle == null)
            {
                m_titleStyle = MakeCenteredStyle(m_titleFontSize);
                m_taglineStyle = MakeCenteredStyle(m_taglineFontSize);
                m_hintStyle = MakeCenteredStyle(m_hintFontSize);
                m_controlsStyle = MakeCenteredStyle(m_controlsFontSize);
            }
            float w = Screen.width;
            float h = Screen.height;
            GUI.color = new Color(0f, 0f, 0f, m_dimAlpha);
            GUI.DrawTexture(new Rect(0f, 0f, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Centred plaque behind title+tagline+hint: the first frame
            // should read like a poster with the arena visible around it,
            // not a black screen.
            float plaqueW = Mathf.Min(kPlaqueWidthCap, w - 80f);
            float plaqueX = (w - plaqueW) * 0.5f;
            float plaqueY = h * kPlaqueTop;
            GUI.color = kPlaqueTint;
            GUI.DrawTexture(new Rect(plaqueX, plaqueY, plaqueW, kPlaqueHeight),
                Texture2D.whiteTexture);
            GUI.color = Color.white;

            float y = h * 0.30f;
            DrawOutlined(new Rect(0f, y, w, m_titleFontSize + 10f),
                kTitle, m_titleStyle, Color.white, kOutline, 3);
            y += m_titleFontSize + 20f;
            DrawOutlined(new Rect(0f, y, w, m_taglineFontSize + 10f),
                kTagline, m_taglineStyle, kTaglineFace, kOutline, 1);
            y += m_taglineFontSize + 20f;
            GUI.Label(new Rect(0f, y, w, m_hintFontSize + 10f), m_played ? kHintResume : kHintFirst, m_hintStyle);
            GUI.Label(new Rect(0f, h * 0.55f, w, 3f * (m_controlsFontSize + 8f)), kControls, m_controlsStyle);
        }

        private static GUIStyle MakeCenteredStyle(int fontSize)
        {
            var style = new GUIStyle(GUI.skin.label);
            style.fontSize = fontSize;
            style.alignment = TextAnchor.MiddleCenter;
            style.normal.textColor = Color.white;
            return style;
        }

        /// <summary>
        /// Chunky cartoon outline: the same label eight times shifted by
        /// (+/-offset, +/-offset) in the outline colour, then once in the
        /// rect itself in the face colour. The style's text colour is
        /// swapped and restored around the nine draws, so shared styles
        /// stay reusable and nothing is allocated. (Deliberately copied
        /// from ScoreHud rather than shared: one assembly but no new file
        /// was wanted for ~15 lines.)
        /// </summary>
        private static void DrawOutlined(Rect rect, string text, GUIStyle style,
            Color face, Color outline, int offset)
        {
            Color saved = style.normal.textColor;
            style.normal.textColor = outline;
            GUI.Label(new Rect(rect.x - offset, rect.y - offset, rect.width, rect.height), text, style);
            GUI.Label(new Rect(rect.x + offset, rect.y - offset, rect.width, rect.height), text, style);
            GUI.Label(new Rect(rect.x - offset, rect.y + offset, rect.width, rect.height), text, style);
            GUI.Label(new Rect(rect.x + offset, rect.y + offset, rect.width, rect.height), text, style);
            GUI.Label(new Rect(rect.x - offset, rect.y, rect.width, rect.height), text, style);
            GUI.Label(new Rect(rect.x + offset, rect.y, rect.width, rect.height), text, style);
            GUI.Label(new Rect(rect.x, rect.y - offset, rect.width, rect.height), text, style);
            GUI.Label(new Rect(rect.x, rect.y + offset, rect.width, rect.height), text, style);
            style.normal.textColor = face;
            GUI.Label(rect, text, style);
            style.normal.textColor = saved;
        }
    }
}
