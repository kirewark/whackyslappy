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
        [SerializeField, Range(0f, 1f)] private float m_dimAlpha = 0.45f;

        // Poster look: a lower full-screen dim plus a centred dark
        // plaque, so the arena stays visible around the title block.
        // WebGL blends UI alpha in linear space, so 0.6 renders dimmer
        // than it reads; the plaques keep a heavier alpha on purpose.
        private const float kPlaqueAlpha = 0.72f;
        private const float kPausePlaqueTop = 0.18f;
        private const float kLaunchBlockTop = 0.16f;    // where the card content starts
        private static readonly Color kOutline = new Color(0f, 0f, 0f, 0.85f);
        private static readonly Color kTitleOutline = new Color(0f, 0f, 0f, 0.9f);
        private static readonly Color kShadow = new Color(0f, 0f, 0f, 0.45f);
        private static readonly Color kTaglineFace = new Color(1f, 0.85f, 0.4f);
        private static readonly Color kStarTint = new Color(1f, 0.72f, 0.15f, 0.95f);

        // Keys verified against PlayerInputReader bindings and README controls.
        // The slap line states the verified mechanic: PRESS left mouse to start
        // the aim hold, DRAG/flick, RELEASE to swing; a tap or a flick below the
        // drag threshold cancels; look is slowed while held.
        private const string kTitle = "WHACKYSLAPPY";
        private const string kTagline = "a slap physics comedy";
        private const string kBody = "Find the goobers. Slap them silly. The physics does the rest.";
        private const string kHowToHeading = "HOW TO PLAY";
        private const string kControlsLaunch =
            "WASD move    Space jump    Left Shift sprint\n" +
            "Hold LEFT MOUSE and flick the mouse to aim, then release to SLAP\n" +
            "Flick left, right, up or down - the swing follows your flick\n" +
            "Right mouse leg sweep    Esc pause";
        private const string kCta = "CLICK TO PLAY";
        private const string kHintResume = "Paused - click to resume";
        private const string kControlsPause =
            "WASD move    Space jump    Left Shift sprint\n" +
            "Hold Left Mouse, flick, release to slap    Right Mouse leg sweep\n" +
            "Esc pause    Click to resume";

        // Fixed per-spike outer-radius multipliers for the star burst, in
        // spike order. Length must equal kStarSpikes.
        private static readonly float[] kStarVariation =
        {
            1.0f, 0.86f, 0.95f, 0.78f, 1.0f, 0.9f, 0.82f, 0.97f, 0.88f, 1.0f, 0.92f
        };
        private const int kStarSpikes = 11;
        private const float kStarOuter = 96f;
        private const float kStarInner = 53f;

        private GUIStyle m_titleStyle, m_taglineStyle, m_bodyStyle,
            m_headingStyle, m_controlsStyle, m_ctaStyle, m_pauseTitleStyle;
        private bool m_shown, m_played;
        private float m_cachedHeight = -1f;
        private static Texture2D s_starTexture;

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
            float w = Screen.width;
            float h = Screen.height;

            // Rebuild cached styles on (re)size only: browser resizes change
            // Screen.height, and a GUIStyle must never be allocated per frame.
            if (Mathf.Abs(h - m_cachedHeight) > 1f)
            {
                m_cachedHeight = h;
                int fTitle = Mathf.Clamp(Mathf.RoundToInt(h * 0.085f), 24, 88);
                int fTag = Mathf.Clamp(Mathf.RoundToInt(h * 0.030f), 13, 26);
                int fBody = Mathf.Clamp(Mathf.RoundToInt(h * 0.023f), 11, 20);
                int fHead = Mathf.Clamp(Mathf.RoundToInt(h * 0.026f), 12, 24);
                int fCtrl = Mathf.Clamp(Mathf.RoundToInt(h * 0.022f), 11, 19);
                int fCta = Mathf.Clamp(Mathf.RoundToInt(h * 0.030f), 14, 28);
                m_titleStyle = MakeCenteredStyle(fTitle, 18);
                m_taglineStyle = MakeCenteredStyle(fTag, 6);
                m_bodyStyle = MakeCenteredStyle(fBody, 8);
                m_bodyStyle.wordWrap = true;
                m_headingStyle = MakeCenteredStyle(fHead, 6);
                m_controlsStyle = MakeCenteredStyle(fCtrl, 6);
                m_ctaStyle = MakeCenteredStyle(fCta, 8);
                m_pauseTitleStyle = MakeCenteredStyle(Mathf.Max(24, (int)(fTitle * 0.72f)), 18);
            }

            if (m_played)
                DrawPauseCard(w, h);
            else
                DrawLaunchCard(w, h);
        }

        private void DrawLaunchCard(float w, float h)
        {
            float cw = Mathf.Min(760f, w - 40f);
            float x = (w - cw) * 0.5f;
            float y = h * kLaunchBlockTop;
            float line = 4f; // slack so descenders never clip at these sizes

            // Lower full-screen dim under the plaque.
            GUI.color = new Color(0f, 0f, 0f, m_dimAlpha);
            GUI.DrawTexture(new Rect(0f, 0f, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Measure the block first, then draw one plaque behind the whole card.
            float fTitle = m_titleStyle.fontSize;
            float fTag = m_taglineStyle.fontSize;
            float fBody = m_bodyStyle.fontSize;
            float fHead = m_headingStyle.fontSize;
            float fCtrl = m_controlsStyle.fontSize;
            float fCta = m_ctaStyle.fontSize;
            float titleY = y;
            float titleH = fTitle + line;
            float tagY = titleY + titleH + fTag * 0.25f;
            float tagH = fTag + line;
            float bodyY = tagY + tagH + fBody * 0.5f;
            float bodyH = m_bodyStyle.CalcHeight(new GUIContent(kBody), cw) + line;
            float headY = bodyY + bodyH + fHead * 0.9f;
            float headH = fHead + line;
            float ctrlY = headY + headH + fCtrl * 0.4f;
            float ctrlH = m_controlsStyle.CalcHeight(new GUIContent(kControlsLaunch), cw) + line;
            float ctaY = ctrlY + ctrlH + fCta * 1.2f;
            float ctaH = fCta + line;
            float ctaBottom = ctaY + ctaH;
            float plaqueTop = Mathf.Max(12f, titleY - 26f);
            float plaqueBottom = Mathf.Min(h - 8f, ctaBottom + 18f);
            float plaqueH = Mathf.Max(0f, plaqueBottom - plaqueTop);
            GUI.color = new Color(0f, 0f, 0f, kPlaqueAlpha);
            GUI.DrawTexture(new Rect(x, plaqueTop, cw, plaqueH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Wide comic star burst sized to the TITLE (not the plaque),
            // centred on the title line so it stays clear of the tagline.
            Vector2 titleSize = m_titleStyle.CalcSize(new GUIContent(kTitle));
            float starW = Mathf.Min(cw, titleSize.x * 1.14f);
            float starH = fTitle * 1.55f;
            float titleCentreY = titleY + titleH * 0.5f;
            GUI.color = kStarTint;
            GUI.DrawTexture(new Rect(w * 0.5f - starW * 0.5f, titleCentreY - starH * 0.5f, starW, starH),
                GetStarTexture());
            GUI.color = Color.white;

            // Title: soft drop shadow, 8-direction outline, white face; the
            // whole stack rotated -2.5 degrees about the title centre.
            Matrix4x4 savedMatrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(-2.5f, new Vector2(w * 0.5f, titleCentreY));
            int tOff = Mathf.Max(2, Mathf.RoundToInt(fTitle * 0.05f));
            // Soft drop shadow: swap the style colour, draw, restore.
            Color savedTitleColor = m_titleStyle.normal.textColor;
            m_titleStyle.normal.textColor = kShadow;
            GUI.Label(new Rect(0f, titleY + fTitle * 0.09f, w, titleH), kTitle, m_titleStyle);
            m_titleStyle.normal.textColor = savedTitleColor;
            DrawOutlined(new Rect(0f, titleY, w, titleH), kTitle, m_titleStyle, Color.white, kTitleOutline, tOff);
            GUI.matrix = savedMatrix;

            DrawOutlined(new Rect(0f, tagY, w, tagH), kTagline, m_taglineStyle, kTaglineFace, kOutline, 2);
            GUI.Label(new Rect(x, bodyY, cw, bodyH), kBody, m_bodyStyle);
            DrawOutlined(new Rect(x, headY, cw, headH), kHowToHeading, m_headingStyle,
                kTaglineFace, kOutline, 1);
            GUI.Label(new Rect(x, ctrlY, cw, ctrlH), kControlsLaunch, m_controlsStyle);

            // Pulse the face colour through DrawOutlined: GUI.color does not
            // tint GUI.Label text, so the alpha must ride on the style colour.
            // Floored at 0.85 so a screenshot never catches it nearly transparent.
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 6f);
            DrawOutlined(new Rect(0f, ctaY, w, ctaH), kCta, m_ctaStyle,
                new Color(1f, 1f, 1f, pulse), kOutline, 3);
        }

        private void DrawPauseCard(float w, float h)
        {
            float cw = Mathf.Min(760f, w - 40f);
            float x = (w - cw) * 0.5f;
            float line = 4f;

            GUI.color = new Color(0f, 0f, 0f, m_dimAlpha);
            GUI.DrawTexture(new Rect(0f, 0f, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float fTitle = m_pauseTitleStyle.fontSize;
            float fTag = m_taglineStyle.fontSize;
            float fCtrl = m_controlsStyle.fontSize;
            float titleY = h * 0.22f;
            float titleH = fTitle + line;
            float tagY = titleY + titleH + fTag * 0.25f;
            float tagH = fTag + line;
            float resumeY = tagY + tagH + fTag * 0.9f;
            float resumeH = fTag + line;
            float ctrlY = resumeY + resumeH + fCtrl * 0.8f;
            float ctrlH = 3f * (fCtrl + line);

            // Compact plaque: title, tagline, resume hint, three control lines.
            float plaqueTop = h * kPausePlaqueTop;
            float plaqueH = Mathf.Min(340f, h * 0.85f);
            GUI.color = new Color(0f, 0f, 0f, kPlaqueAlpha);
            GUI.DrawTexture(new Rect(x, plaqueTop, cw, plaqueH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(new Rect(0f, titleY, w, titleH), kTitle, m_pauseTitleStyle);
            DrawOutlined(new Rect(0f, tagY, w, tagH), kTagline, m_taglineStyle, kTaglineFace, kOutline, 1);
            GUI.Label(new Rect(x, resumeY, cw, resumeH), kHintResume, m_taglineStyle);
            GUI.Label(new Rect(x, ctrlY, cw, ctrlH), kControlsPause, m_controlsStyle);

        }

        private static GUIStyle MakeCenteredStyle(int fontSize, int padding)
        {
            var style = new GUIStyle(GUI.skin.label);
            style.fontSize = fontSize;
            style.alignment = TextAnchor.MiddleCenter;
            style.normal.textColor = Color.white;
            style.padding = new RectOffset(padding, padding, padding, padding);
            return style;
        }

        /// <summary>Comic star-burst sprite, built once on first use: white
        /// RGB with an alpha mask so GUI.color tints it. Polar test per pixel:
        /// the star edge at an angle is the linear interpolation between the
        /// spike-tip and valley radii, with the tip radius scaled per spike by
        /// kStarVariation. Static because the pause/launch cards are long-lived
        /// and the texture must survive domain reload without a re-upload.</summary>
        private static Texture2D GetStarTexture()
        {
            if (s_starTexture != null)
                return s_starTexture;

            const int size = 192;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            float cx = size * 0.5f;
            float cy = size * 0.5f;
            float slice = Mathf.PI * 2f / kStarSpikes;
            for (int py = 0; py < size; py++)
            {
                for (int px = 0; px < size; px++)
                {
                    float dx = px - cx;
                    float dy = py - cy;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float inside = 0f;
                    if (dist <= kStarOuter)
                    {
                        // Normalise angle to [0, 2PI); atan2 is (-PI, PI].
                        float ang = Mathf.Atan2(dy, dx);
                        if (ang < 0f)
                            ang += Mathf.PI * 2f;
                        int spike = Mathf.FloorToInt(ang / slice);
                        if (spike >= kStarSpikes) // guard atan2 rounding at 2PI
                            spike = kStarSpikes - 1;
                        // Distance from the tip line of this spike; the star
                        // edge runs from the tip (rOuter*variation) to the
                        // midpoint (rInner) between two tips.
                        float rel = ang - (spike + 0.5f) * slice;
                        float t = Mathf.Abs(rel) / (slice * 0.5f); // 0 at tip, 1 at valley
                        float rTip = kStarOuter * kStarVariation[spike];
                        float rEdge = Mathf.Lerp(rTip, kStarInner, t);
                        inside = dist <= rEdge ? 1f : 0f;
                    }
                    // White RGB with an alpha mask: GUI.color tints the whole sprite.
                    pixels[py * size + px] = new Color(1f, 1f, 1f, inside);
                }
            }
            tex.SetPixels(pixels);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(false);
            s_starTexture = tex;
            return s_starTexture;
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
