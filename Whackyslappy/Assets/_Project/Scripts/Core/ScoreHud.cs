using UnityEngine;
using WhackySlappy.NPC;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Top-right score HUD drawn with OnGUI: a gold-rimmed dark plaque with
    /// a small gold 'SCORE' chip above the big outlined score number and a
    /// white 'SLAPPED  <n>' row below it, plus a gold 'x<n> COMBO' pill
    /// under the plaque from combo 3 while the last hit's combo window is
    /// still open. Accepted hits and kills arrive through the static
    /// NpcController.AnyHit / AnyDied events and are scored by a plain
    /// hit-based ScoreKeeper. Label strings are rebuilt only when a value
    /// changes, so the draw path allocates nothing per frame.
    /// </summary>
    public class ScoreHud : MonoBehaviour
    {
        [SerializeField] private int m_scoreFontSize = 42;    // large score number
        [SerializeField] private int m_comboFontSize = 26;    // combo pill label
        [SerializeField] private float m_plaqueInsetPx = 26f; // plaque inset, top and right
        [SerializeField] private float m_plaqueWFrac = 0.26f; // plaque width, fraction of screen
        [SerializeField] private float m_plaqueHFrac = 0.17f; // plaque height floor, fraction of screen
        [SerializeField] private float m_plaquePadPx = 10f;   // content padding inside the plaque

        // Cartoon styling constants: an 8-direction black outline, a gold
        // rim around the dark plaque, a font punch on the score and a
        // 1.00 -> 1.06 pill pulse on each combo increase. Colours are
        // static structs, so drawing them allocates nothing per frame.
        private const float kPunchTime = 0.18f;
        private const float kPunchAmount = 0.18f;
        private const float kComboPunchAmount = 0.06f;
        private const int kComboPillMinCombo = 3;     // pill appears at combo >= 3
        private const float kComboPillGapPx = 8f;     // pill top below the plaque bottom
        private const float kComboPillPadPx = 24f;    // pill width = label + 24 px
        private const int kRimPx = 3;                 // gold rim thickness
        private const int kRimCornerPx = 16;          // rim corner radius
        private static readonly Color kOutline = new Color(0f, 0f, 0f, 1f);
        private static readonly Color kGold = new Color(1.00f, 0.80f, 0.25f);
        private static readonly Color kPlaqueColor = new Color(0.10f, 0.11f, 0.16f, 0.88f);
        private static readonly Color kComboPillGold = new Color(1.00f, 0.85f, 0.25f);
        private static readonly Color kComboInk = new Color(0.15f, 0.10f, 0.05f);

        /// <summary>
        /// Score source. The bootstrap adds this component by itself, so
        /// a default keeper is created in Awake when nothing is assigned.
        /// </summary>
        public ScoreKeeper Keeper;

        private GUIStyle m_scoreStyle;
        private GUIStyle m_comboStyle;
        private GUIStyle m_killsStyle;
        private GUIStyle m_chipStyle;

        // Small font for the SCORE chip and the SLAPPED row: 0.45x the
        // score font, computed once alongside the styles.
        private int m_smallFontSize;

        // Cached label strings plus the values they were built from, so
        // each string is rebuilt only when its number actually changes.
        private string m_scoreText = "";
        private string m_comboText = "";
        private string m_killsText = "";
        private int m_shownScore = -1;
        private int m_shownKills = -1;
        private int m_shownCombo = -1;
        private bool m_shownComboActive;

        // Combo pill width, cached with the label: CalcSize runs only when
        // the combo text is rebuilt, never per frame.
        private float m_comboPillWidth;

        // Countdowns of the score font punch and the combo pill pulse;
        // > 0 while the punch/pulse is running.
        private float m_punch;
        private float m_comboPunch;

        private void Awake()
        {
            if (Keeper == null)
                Keeper = new ScoreKeeper();
        }

        private void OnEnable()
        {
            NpcController.AnyDied += OnNpcDied;
            NpcController.AnyHit += OnNpcHit;
        }

        private void OnDisable()
        {
            NpcController.AnyDied -= OnNpcDied;
            NpcController.AnyHit -= OnNpcHit;
        }

        private void OnNpcDied(NpcController npc)
        {
            Keeper.RegisterKill(Time.time);
        }

        private void OnNpcHit(NpcController npc, float strength, bool isSweep)
        {
            Keeper.RegisterHit(strength, isSweep, Time.time);
        }

        private void OnGUI()
        {
            // The pause card covers the screen: never draw the plaque on
            // top of it. CardVisible is set by PauseOverlay.Update every
            // frame. Disabling this component hides the whole HUD too.
            if (PauseOverlay.CardVisible)
                return;

            if (m_scoreStyle == null)
            {
                m_smallFontSize = Mathf.RoundToInt(m_scoreFontSize * 0.45f);
                m_scoreStyle = MakeLabelStyle(m_scoreFontSize);
                m_killsStyle = MakeLabelStyle(m_smallFontSize);
                m_chipStyle = MakeLabelStyle(m_smallFontSize);
                m_chipStyle.normal.textColor = kGold;
                // The combo pill label: bold, dark, centred inside the pill.
                m_comboStyle = MakeLabelStyle(m_comboFontSize);
                m_comboStyle.alignment = TextAnchor.MiddleCenter;
                m_comboStyle.fontStyle = FontStyle.Bold;
                m_comboStyle.normal.textColor = kComboInk;
            }

            if (Keeper.Score != m_shownScore)
            {
                m_shownScore = Keeper.Score;
                m_scoreText = m_shownScore.ToString();
                m_punch = kPunchTime;
            }
            if (Keeper.Kills != m_shownKills)
            {
                m_shownKills = Keeper.Kills;
                m_killsText = "SLAPPED  " + m_shownKills;
            }

            bool comboActive = Keeper.Combo > 1 && Keeper.ComboActive(Time.time);
            if (comboActive && (Keeper.Combo != m_shownCombo || !m_shownComboActive))
            {
                // Pulse on each combo increase, decaying over the same
                // kPunchTime window as the score punch.
                if (Keeper.Combo > m_shownCombo)
                    m_comboPunch = kPunchTime;
                m_shownCombo = Keeper.Combo;
                m_comboText = "x" + m_shownCombo + " COMBO";
                m_comboPillWidth = m_comboStyle.CalcSize(new GUIContent(m_comboText)).x
                    + kComboPillPadPx;
            }
            m_shownComboActive = comboActive;

            // Score punch: the font overshoots by kPunchAmount at the hit
            // and decays back over kPunchTime seconds. The cached style is
            // resized in place — no new GUIStyle per frame.
            if (m_punch > 0f)
            {
                m_scoreStyle.fontSize = Mathf.RoundToInt(m_scoreFontSize
                    * (1f + kPunchAmount * (m_punch / kPunchTime)));
                m_punch -= Time.unscaledDeltaTime;
                if (m_punch <= 0f)
                {
                    m_punch = 0f;
                    m_scoreStyle.fontSize = m_scoreFontSize;
                }
            }

            // The combo pulse decays whether or not the pill is on screen,
            // so a stale countdown never scales a later pill.
            if (m_comboPunch > 0f)
            {
                m_comboPunch -= Time.unscaledDeltaTime;
                if (m_comboPunch <= 0f)
                    m_comboPunch = 0f;
            }

            // Plaque: 26 px in from the top and right of the screen, 26%
            // of the screen wide, at least 17% of the screen tall and
            // always tall enough for the three content rows plus 10 px
            // padding top and bottom. Gold rim first (3 px larger on every
            // side, corner radius 16), dark face drawn on top.
            float chipH = LabelHeight(m_smallFontSize);
            float scoreH = LabelHeight(m_scoreFontSize);
            float contentH = chipH + scoreH + chipH;
            float plaqueH = Mathf.Max(Screen.height * m_plaqueHFrac,
                contentH + 2f * m_plaquePadPx);
            float plaqueW = Screen.width * m_plaqueWFrac;
            float plaqueX = Screen.width - m_plaqueInsetPx - plaqueW;
            float plaqueY = m_plaqueInsetPx;

            UiShapes.DrawRoundedRect(new Rect(plaqueX - kRimPx, plaqueY - kRimPx,
                plaqueW + 2f * kRimPx, plaqueH + 2f * kRimPx), kGold, kRimCornerPx);
            UiShapes.DrawRoundedRect(new Rect(plaqueX, plaqueY, plaqueW, plaqueH),
                kPlaqueColor, kRimCornerPx - kRimPx);

            // Content column, right-aligned inside the plaque: the gold
            // SCORE chip, the big outlined number, the SLAPPED row. Every
            // rect is the 1.9x-font + 4 px floor box, so the rows stack
            // edge to edge without overlapping.
            float contentX = plaqueX + m_plaquePadPx;
            float contentW = plaqueW - 2f * m_plaquePadPx;
            float rowY = plaqueY + m_plaquePadPx;

            GUI.Label(new Rect(contentX, rowY, contentW, chipH), "SCORE", m_chipStyle);
            rowY += chipH;
            DrawOutlined(new Rect(contentX, rowY, contentW, scoreH),
                m_scoreText, m_scoreStyle, Color.white, kOutline, 3);
            rowY += scoreH;
            GUI.Label(new Rect(contentX, rowY, contentW, chipH), m_killsText, m_killsStyle);

            // Combo pill under the plaque: gold with dark bold text, shown
            // from combo 3 while the window is open, right-aligned with the
            // plaque and pulsing 1.00 -> 1.06 around its own centre.
            if (comboActive && Keeper.Combo >= kComboPillMinCombo)
            {
                float pillH = LabelHeight(m_comboFontSize);
                Rect pillRect = new Rect(plaqueX + plaqueW - m_comboPillWidth,
                    plaqueY + plaqueH + kComboPillGapPx, m_comboPillWidth, pillH);

                Matrix4x4 savedMatrix = GUI.matrix;
                if (m_comboPunch > 0f)
                {
                    float pulse = 1f + kComboPunchAmount * (m_comboPunch / kPunchTime);
                    GUIUtility.ScaleAroundPivot(new Vector2(pulse, pulse),
                        new Vector2(pillRect.center.x, pillRect.center.y));
                }
                UiShapes.DrawPill(pillRect, kComboPillGold);
                GUI.Label(pillRect, m_comboText, m_comboStyle);
                GUI.matrix = savedMatrix;
            }
        }

        /// <summary>
        /// Label rect floor: 1.9x the font plus 4 px of padding room, the
        /// IMGUI rule that keeps the style's padding from eating a glyph.
        /// </summary>
        private static float LabelHeight(int fontSize)
        {
            return Mathf.RoundToInt(fontSize * 1.9f) + 4f;
        }

        /// <summary>Right-aligned label style built once from GUI.skin.</summary>
        private static GUIStyle MakeLabelStyle(int fontSize)
        {
            var style = new GUIStyle(GUI.skin.label);
            style.fontSize = fontSize;
            style.alignment = TextAnchor.UpperRight;
            style.normal.textColor = Color.white;
            return style;
        }

        /// <summary>
        /// Draws the same label eight times shifted by (+/-offset,
        /// +/-offset) in the outline colour, then once in the rect itself
        /// in the face colour. The style's text colour is swapped and
        /// restored around the nine draws, so shared styles stay reusable
        /// and nothing is allocated.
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
