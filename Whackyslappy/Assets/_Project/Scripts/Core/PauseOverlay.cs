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
        private const float kPlaqueAlpha = 0.88f;
        private const float kLaunchBlockTop = 0.16f;    // where the card content starts
        private static readonly Color kOutline = new Color(0f, 0f, 0f, 0.85f);
        private static readonly Color kTaglineFace = new Color(1f, 0.85f, 0.4f);

        // Set every frame from Update (CardVisible = m_shown): ScoreHud
        // reads it and skips its draw pass while a card covers the
        // screen, so COMBO/KOs never render on top of the plaque.
        public static bool CardVisible;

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

        private GUIStyle m_titleStyle, m_taglineStyle, m_bodyStyle,
            m_headingStyle, m_controlsStyle, m_ctaStyle, m_pauseTitleStyle;
        private bool m_shown, m_played;
        private float m_cachedHeight = -1f;

        private void Update()
        {
            // Only show/hide transitions touch time — the single owner
            // TimeScaleController re-applies the freeze whenever hit-stop
            // changes while paused, so no per-frame "keep frozen" poll here.
            bool show = ShouldShow();
            if (show && !m_shown) { m_shown = true; TimeScaleController.SetPaused(true); }
            else if (!show && m_shown) { m_shown = false; m_played = true; TimeScaleController.SetPaused(false); }
            CardVisible = m_shown;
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
                // Plain gold face, no outline: the 8-copy DrawOutlined trick
                // smears at this size (12-24 px) into grey ghosts on the plaque.
                m_headingStyle.normal.textColor = kTaglineFace;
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

            // Fixed plaque: a set fraction of the screen, NOT derived from the
            // content chain (three derivations of the bottom edge came out
            // wrong; the fixed panel is the settled design). Drawn before any
            // content, so dim first, plaque second, content third.
            float plaqueTop = h * 0.10f;
            float plaqueH = h * 0.70f;
            GUI.color = new Color(0f, 0f, 0f, kPlaqueAlpha);
            GUI.DrawTexture(new Rect(x, plaqueTop, cw, plaqueH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Measure the content stack, then draw it over the plaque.
            float fTitle = m_titleStyle.fontSize;
            float fTag = m_taglineStyle.fontSize;
            float fBody = m_bodyStyle.fontSize;
            float fHead = m_headingStyle.fontSize;
            float fCtrl = m_controlsStyle.fontSize;
            float fCta = m_ctaStyle.fontSize;
            float titleY = y;
            float titleH = fTitle + line;

            // Measure the banner BEFORE the text stack: the tagline must
            // start below the banner's lowest point, so bandBottom feeds tagY.
            Vector2 titleSize = m_titleStyle.CalcSize(new GUIContent(kTitle));
            float titleCentreY = titleY + titleH * 0.5f;
            // Wide enough that no glyph spills off the band onto the sky,
            // capped at 94% of the screen width.
            float bandW = Mathf.Min(w * 0.94f, titleSize.x + fTitle * 1.25f);
            float bandH = fTitle * 1.70f;
            // Rotating the band about its centre drops its corners past the
            // flat bottom edge by bandW*0.5*sin(2.5 deg) ~= bandW*0.0218.
            float bandBottom = titleCentreY + bandH * 0.5f + bandW * 0.5f * 0.0218f + 6f;

            float tagY = Mathf.Max(titleY + titleH + line * 0.75f, bandBottom);
            // +10f (not +line): descenders on p/y need more room than the
            // +4f slack at tagline sizes, or they clip against the rect.
            // RoomyHeight snaps it up when the style's vertical padding
            // would still eat the glyphs (padding 6 -> floor fTag + 16).
            float tagH = RoomyHeight(fTag, m_taglineStyle, fTag + 10f);
            float bodyY = tagY + tagH + fBody * 0.5f;
            float bodyH = RoomyHeight(fBody, m_bodyStyle,
                m_bodyStyle.CalcHeight(new GUIContent(kBody), cw) + line);
            float headY = bodyY + bodyH + fHead * 0.9f;
            // 1.9x font height: a rect of font+4 clips the glyphs, since
            // MiddleCenter needs vertical slack to centre a full line.
            // RoomyHeight adds the style's vertical padding when the 1.9x
            // box alone is shorter than font + padding + 4.
            float headH = RoomyHeight(fHead, m_headingStyle, Mathf.RoundToInt(fHead * 1.9f));
            float ctrlY = headY + headH + fCtrl * 0.4f;
            float ctrlH = m_controlsStyle.CalcHeight(new GUIContent(kControlsLaunch), cw) + line;
            float ctaY = ctrlY + ctrlH + fCta * 1.2f;
            float ctaH = RoomyHeight(fCta, m_ctaStyle, Mathf.RoundToInt(fCta * 1.9f));

            // Banner lockup: ONE rotated GUI space holds the gold band and
            // the outlined title, so they rotate together. Dark ink on gold
            // reads across the whole wide word; no drop shadow, no burst.
            // The plaque is drawn above, so the band can never cover it.
            Matrix4x4 savedMatrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(-2.5f, new Vector2(w * 0.5f, titleCentreY));

            GUI.color = new Color(1f, 0.78f, 0.15f, 0.97f);
            GUI.DrawTexture(new Rect(w * 0.5f - bandW * 0.5f, titleCentreY - bandH * 0.5f, bandW, bandH),
                Texture2D.whiteTexture);
            GUI.color = Color.white;

            int tOff = Mathf.Max(2, Mathf.RoundToInt(fTitle * 0.055f));
            DrawOutlined(new Rect(w * 0.5f - bandW * 0.5f, titleCentreY - bandH * 0.5f, bandW, bandH),
                kTitle, m_titleStyle, new Color(0.07f, 0.08f, 0.10f), new Color(1f, 1f, 1f, 0.95f), tOff);

            GUI.matrix = savedMatrix;

            DrawOutlined(new Rect(0f, tagY, w, tagH), kTagline, m_taglineStyle, kTaglineFace, kOutline, 2);
            GUI.Label(new Rect(x, bodyY, cw, bodyH), kBody, m_bodyStyle);
            // Plain gold label, no outline: at 12-24 px the 8-copy outline
            // smears into a grey ghost on the dark plaque.
            GUI.Label(new Rect(x, headY, cw, headH), kHowToHeading, m_headingStyle);
            GUI.Label(new Rect(x, ctrlY, cw, ctrlH), kControlsLaunch, m_controlsStyle);

            // Plain white label, no outline (same smearing as the heading).
            // GUI.color does not tint GUI.Label text, so the pulse rides on
            // the style colour; floored at 0.90 so a screenshot never catches
            // it nearly transparent.
            m_ctaStyle.normal.textColor =
                new Color(1f, 1f, 1f, 0.90f + 0.10f * Mathf.Sin(Time.unscaledTime * 6f));
            GUI.Label(new Rect(0f, ctaY, w, ctaH), kCta, m_ctaStyle);
        }

        private void DrawPauseCard(float w, float h)
        {
            float cw = Mathf.Min(760f, w - 40f);
            float x = (w - cw) * 0.5f;

            // Fixed panel, same maths as the launch plaque: dim first,
            // panel second, content third.
            float plaqueTop = h * 0.16f;
            float plaqueH = h * 0.68f;

            // Measure the whole content stack first: title, resume hint,
            // three control lines. Every rect is a 1.9x line box plus the
            // style's vertical padding, so padding can never eat a glyph.
            float fTitle = m_pauseTitleStyle.fontSize;
            float fTag = m_taglineStyle.fontSize;
            float fCtrl = m_controlsStyle.fontSize;
            float titleH = Mathf.RoundToInt(fTitle * 1.9f) + m_pauseTitleStyle.padding.vertical;
            float resumeH = Mathf.RoundToInt(fTag * 1.9f) + m_taglineStyle.padding.vertical;
            // The controls string is three lines: three line boxes plus one
            // padding pass (RectOffset pads the whole block, not each line).
            float ctrlH = 3f * Mathf.RoundToInt(fCtrl * 1.9f) + m_controlsStyle.padding.vertical;
            float gapTitle = fTitle * 0.35f;
            float gapCtrl = fCtrl * 0.9f;
            float stackH = titleH + gapTitle + resumeH + gapCtrl + ctrlH;

            // Centre the measured stack in the fixed panel.
            float y = plaqueTop + (plaqueH - stackH) * 0.5f;

            GUI.color = new Color(0f, 0f, 0f, m_dimAlpha);
            GUI.DrawTexture(new Rect(0f, 0f, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.color = new Color(0f, 0f, 0f, kPlaqueAlpha);
            GUI.DrawTexture(new Rect(x, plaqueTop, cw, plaqueH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float titleY = y;
            float resumeY = titleY + titleH + gapTitle;
            float ctrlY = resumeY + resumeH + gapCtrl;

            GUI.Label(new Rect(0f, titleY, w, titleH), kTitle, m_pauseTitleStyle);
            GUI.Label(new Rect(x, resumeY, cw, resumeH), kHintResume, m_taglineStyle);
            GUI.Label(new Rect(x, ctrlY, cw, ctrlH), kControlsPause, m_controlsStyle);
        }

        /// <summary>
        /// Label-rect floor: a rect shorter than font + vertical padding + 4
        /// lets the style's padding eat the glyphs (the pause-card bug). Such
        /// rects snap up to the 1.9x line-box formula; taller rects keep
        /// their measured height.
        /// </summary>
        private static float RoomyHeight(float fontSize, GUIStyle style, float height)
        {
            float floor = fontSize + style.padding.vertical + 4f;
            return height < floor ? Mathf.RoundToInt(fontSize * 1.9f) + style.padding.vertical : height;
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
