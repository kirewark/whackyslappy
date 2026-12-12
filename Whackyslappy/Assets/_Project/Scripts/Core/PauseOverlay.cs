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

        // Pause card: a lower full-screen dim plus a centred dark
        // plaque, so the arena stays visible around the title block.
        // WebGL blends UI alpha in linear space, so 0.6 renders dimmer
        // than it reads; the plaque keeps a heavier alpha on purpose.
        private const float kPlaqueAlpha = 0.88f;

        // Launch card geometry: a fixed fraction of the screen, centred
        // (the plaque lesson carries over — never derived from the
        // content chain). The whole card leans -1.5 degrees around its
        // centre; the gold title band leans a further -2.5 degrees.
        private const float kCardWFrac = 0.60f;
        private const float kCardHFrac = 0.68f;
        private const float kCardTiltDeg = -1.5f;
        private const float kBandTiltDeg = -2.5f;
        private const float kShadowDropY = 7f;       // shadow offset under the card
        private const int kCardBorderPx = 4;         // dark rim around the cream face
        private const int kCardCornerPx = 24;
        private const int kBandCornerPx = 14;
        private const int kKeyCornerPx = 8;
        private const int kKeyPadPx = 12;            // key cap width = label + 12 px
        private const int kCtaBorderPx = 3;
        private const float kBandTopFrac = 0.06f;    // band top, fraction of card height
        private const float kBandWFrac = 0.86f;      // band width, fraction of card width
        private const float kRowsTopFrac = 0.46f;    // first key-cap row
        private const float kRowPitchFrac = 0.085f;  // row-to-row spacing
        private const float kKeyCapHFrac = 1.35f;    // key cap height = 1.35 * row font
        private const float kCtaWFrac = 0.42f;       // pill width, fraction of card width
        private const float kCtaHFrac = 0.10f;       // pill height, fraction of card height
        private const float kCtaBottomFrac = 0.06f;  // pill bottom above the card bottom

        // Set every frame from Update (CardVisible = m_shown): ScoreHud
        // reads it and skips its draw pass while a card covers the
        // screen, so COMBO/KOs never render on top of the plaque.
        public static bool CardVisible;

        // Launch card palette: warm cream face, dark rim, gold band, inky
        // text. The rim is a rounded rect 4 px larger on every side, drawn
        // first, with the cream face on top.
        private static readonly Color kShadowColor = new Color(0f, 0f, 0f, 0.30f);
        private static readonly Color kCardFaceColor = new Color(1.00f, 0.97f, 0.88f);
        private static readonly Color kCardEdgeColor = new Color(0.14f, 0.11f, 0.09f);
        private static readonly Color kBandGoldColor = new Color(1.00f, 0.78f, 0.15f);
        private static readonly Color kCtaGoldColor = new Color(1.00f, 0.70f, 0.10f);
        private static readonly Color kTitleInk = new Color(0.10f, 0.09f, 0.09f);
        private static readonly Color kTaglineInk = new Color(0.36f, 0.22f, 0.10f);
        private static readonly Color kKeyCapColor = new Color(0.18f, 0.16f, 0.20f);
        private static readonly Color kRowInk = new Color(0.20f, 0.16f, 0.12f);

        // Keys verified against PlayerInputReader bindings and README controls.
        // One row per input: a dark key cap with the key label, then the
        // action text 10 px after it.
        private static readonly string[] kRowKeys = { "W A S D", "LEFT MOUSE", "RIGHT MOUSE", "ESC" };
        private static readonly string[] kRowActions =
            { "walk", "slap - hold to charge", "leg sweep", "pause" };
        private const string kTitle = "WHACKYSLAPPY";
        private const string kTagline = "a slap physics comedy";
        private const string kCta = "CLICK TO PLAY";
        private const string kHintResume = "Paused - click to resume";
        private const string kControlsPause =
            "WASD move    Space jump    Left Shift sprint\n" +
            "Hold Left Mouse, flick, release to slap    Right Mouse leg sweep\n" +
            "Esc pause    Click to resume";

        private GUIStyle m_titleStyle, m_launchTagStyle, m_keyStyle, m_rowStyle,
            m_taglineStyle, m_controlsStyle, m_ctaStyle, m_pauseTitleStyle;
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
                // Launch card: every size scales with Screen.height; the
                // clamps keep the card legible from 440 px up.
                int fTitle = Mathf.Clamp(Mathf.RoundToInt(h * 0.075f), 24, 88);
                int fTag = Mathf.Clamp(Mathf.RoundToInt(h * 0.030f), 13, 26);
                int fRow = Mathf.Clamp(Mathf.RoundToInt(h * 0.022f), 12, 19);
                int fCta = Mathf.Clamp(Mathf.RoundToInt(h * 0.038f), 14, 30);
                // Pause card: unchanged fractions, its own cached styles.
                int fCtrl = Mathf.Clamp(Mathf.RoundToInt(h * 0.022f), 11, 19);
                int fPauseTitle = Mathf.Clamp(Mathf.RoundToInt(h * 0.085f), 24, 88);
                m_titleStyle = MakeCenteredStyle(fTitle, 4);
                m_titleStyle.fontStyle = FontStyle.Bold;
                m_launchTagStyle = MakeCenteredStyle(fTag, 4);
                m_launchTagStyle.fontStyle = FontStyle.Bold;
                m_launchTagStyle.normal.textColor = kTaglineInk;
                // Key caps and rows: padding 0 so the 1.9x row box can never
                // be taller than the row pitch (the floor rule still holds).
                m_keyStyle = MakeCenteredStyle(fRow, 0);
                m_keyStyle.fontStyle = FontStyle.Bold;
                m_rowStyle = MakeCenteredStyle(fRow, 0);
                m_rowStyle.alignment = TextAnchor.MiddleLeft;
                m_rowStyle.normal.textColor = kRowInk;
                m_ctaStyle = MakeCenteredStyle(fCta, 4);
                m_ctaStyle.fontStyle = FontStyle.Bold;
                m_ctaStyle.normal.textColor = kTitleInk;
                m_taglineStyle = MakeCenteredStyle(fTag, 6);
                m_controlsStyle = MakeCenteredStyle(fCtrl, 6);
                m_pauseTitleStyle = MakeCenteredStyle(Mathf.Max(24, (int)(fPauseTitle * 0.72f)), 18);
            }

            if (m_played)
                DrawPauseCard(w, h);
            else
                DrawLaunchCard(w, h);
        }

        private void DrawLaunchCard(float w, float h)
        {
            // Card geometry: fixed fractions of the screen, centred, leaning
            // -1.5 degrees. ONE rotated GUI space holds the whole card, so
            // shadow, band, rows and pill share the tilt and every rect
            // below is measured in card space.
            float cardW = w * kCardWFrac;
            float cardH = h * kCardHFrac;
            float cardX = (w - cardW) * 0.5f;
            float cardY = (h - cardH) * 0.5f;
            float cardCX = w * 0.5f;
            float cardCY = h * 0.5f;

            // Dim the playfield behind the card, same as the plaque did.
            GUI.color = new Color(0f, 0f, 0f, m_dimAlpha);
            GUI.DrawTexture(new Rect(0f, 0f, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;

            Matrix4x4 savedMatrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(kCardTiltDeg, new Vector2(cardCX, cardCY));
            Matrix4x4 cardMatrix = GUI.matrix;

            // Shadow: card-sized, dropped kShadowDropY, same corners.
            UiShapes.DrawRoundedRect(new Rect(cardX, cardY + kShadowDropY, cardW, cardH),
                kShadowColor, kCardCornerPx);
            // Then the rim: a rounded rect 4 px larger on every side (corner
            // radius grows by the same 4 px), cream face drawn on top.
            UiShapes.DrawRoundedRect(new Rect(cardX - kCardBorderPx, cardY - kCardBorderPx,
                cardW + 2f * kCardBorderPx, cardH + 2f * kCardBorderPx),
                kCardEdgeColor, kCardCornerPx + kCardBorderPx);
            UiShapes.DrawRoundedRect(new Rect(cardX, cardY, cardW, cardH),
                kCardFaceColor, kCardCornerPx);

            // Title band: gold, 1.9x the title font tall, 86% of the card
            // wide, top edge kBandTopFrac down the card, leaning a further
            // kBandTiltDeg about its own centre.
            float fTitle = m_titleStyle.fontSize;
            float bandW = cardW * kBandWFrac;
            float bandH = fTitle * 1.9f;
            float bandTop = cardY + cardH * kBandTopFrac;
            float bandCX = cardCX;
            float bandCY = bandTop + bandH * 0.5f;
            Rect bandRect = new Rect(bandCX - bandW * 0.5f, bandTop, bandW, bandH);
            // Rotating the band drops its corners past the flat bottom edge
            // by bandW*0.5*sin(2.5 deg) ~= bandW*0.0218; the tagline starts
            // below that lowest point, so nothing overlaps.
            float bandBottom = bandTop + bandH + bandW * 0.0218f;

            GUIUtility.RotateAroundPivot(kBandTiltDeg, new Vector2(bandCX, bandCY));
            UiShapes.DrawRoundedRect(bandRect, kBandGoldColor, kBandCornerPx);
            // The one outlined text on the card: dark face, 3 px white
            // outline (eight copies first, face last).
            DrawOutlined(bandRect, kTitle, m_titleStyle, kTitleInk, Color.white, 3);
            GUI.matrix = cardMatrix; // back to card space for the rest

            // Tagline: bold dark brown, centred, no outline.
            float fTag = m_launchTagStyle.fontSize;
            float tagH = RoomyHeight(fTag, m_launchTagStyle, fTag * 1.9f);
            float tagY = bandBottom + fTag * 0.3f;
            GUI.Label(new Rect(cardX, tagY, cardW, tagH), kTagline, m_launchTagStyle);

            // Key-cap rows: first row top at kRowsTopFrac of the card, row
            // pitch kRowPitchFrac. Each row is centred as a whole: cap,
            // 10 px gap, action text. The row box is the 1.9x-font + 4 px
            // floor box; at short canvas heights it can exceed the row
            // pitch by a couple of px (invisible overlap — the drawn
            // caps and action glyphs stay well apart).
            float fRow = m_keyStyle.fontSize;
            float capH = fRow * kKeyCapHFrac;
            float rowH = Mathf.RoundToInt(fRow * 1.9f) + 4f;
            float rowsTop = cardY + cardH * kRowsTopFrac;
            float rowPitch = cardH * kRowPitchFrac;
            for (int i = 0; i < kRowKeys.Length; i++)
            {
                Vector2 keySize = m_keyStyle.CalcSize(new GUIContent(kRowKeys[i]));
                Vector2 actSize = m_rowStyle.CalcSize(new GUIContent(kRowActions[i]));
                float capW = keySize.x + kKeyPadPx;
                float rowX = cardCX - (capW + 10f + actSize.x) * 0.5f;
                float rowY = rowsTop + rowPitch * i;

                // Cap, vertically centred in the row box.
                Rect capRect = new Rect(rowX, rowY + (rowH - capH) * 0.5f, capW, capH);
                UiShapes.DrawRoundedRect(capRect, kKeyCapColor, kKeyCornerPx);
                GUI.Label(capRect, kRowKeys[i], m_keyStyle);

                // Action text starts 10 px after the cap; the +8f slack
                // keeps a wide glyph from clipping the measured width.
                GUI.Label(new Rect(capRect.xMax + 10f, rowY, actSize.x + 8f, rowH),
                    kRowActions[i], m_rowStyle);
            }

            // CTA pill near the card bottom: dark rim, gold face, dark bold
            // label. The whole lockup scales 1.00-1.05 around the pill centre
            // at 1.2 Hz (7.54 rad/s); the pulse rides the matrix, not the
            // style colour, so the label scales with the pill.
            float pillW = cardW * kCtaWFrac;
            float pillH = cardH * kCtaHFrac;
            float pillCY = cardY + cardH * (1f - kCtaBottomFrac) - pillH * 0.5f;
            float pulse = 1.025f + 0.025f * Mathf.Sin(Time.unscaledTime * 7.54f);
            GUIUtility.ScaleAroundPivot(new Vector2(pulse, pulse), new Vector2(cardCX, pillCY));
            Rect pillRect = new Rect(cardCX - pillW * 0.5f, pillCY - pillH * 0.5f, pillW, pillH);
            UiShapes.DrawRoundedRect(new Rect(pillRect.x - kCtaBorderPx, pillRect.y - kCtaBorderPx,
                pillW + 2f * kCtaBorderPx, pillH + 2f * kCtaBorderPx),
                kCardEdgeColor, Mathf.RoundToInt(pillH * 0.5f) + kCtaBorderPx);
            UiShapes.DrawPill(pillRect, kCtaGoldColor);
            GUI.Label(pillRect, kCta, m_ctaStyle);

            GUI.matrix = savedMatrix;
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
