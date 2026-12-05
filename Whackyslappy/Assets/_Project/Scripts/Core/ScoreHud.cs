using UnityEngine;
using WhackySlappy.NPC;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Top-right score HUD drawn with OnGUI: a large 'SCORE 1200' line,
    /// a 'COMBO x3' line shown only while the last hit's combo window is
    /// still open, and a small 'KOs 7' line. Accepted hits and kills
    /// arrive through the static NpcController.AnyHit / AnyDied events
    /// and are scored by a plain hit-based ScoreKeeper. Label strings
    /// are rebuilt only when a value changes, so the draw pass itself
    /// allocates nothing per frame.
    /// </summary>
    public class ScoreHud : MonoBehaviour
    {
        [SerializeField] private int m_scoreFontSize = 42;   // large score line
        [SerializeField] private int m_comboFontSize = 26;   // combo line
        [SerializeField] private int m_killsFontSize = 22;   // KO count line
        [SerializeField] private int m_panelWidth = 280;     // right-anchored box
        [SerializeField] private int m_margin = 12;          // px from screen edge
        [SerializeField] private int m_lineGap = 10;         // px between lines

        // Cartoon styling constants: an 8-direction black outline, a 35%
        // black plaque behind the column, and a short font punch when the
        // score changes. Colours are static structs, so drawing them
        // allocates nothing per frame.
        private const float kPunchTime = 0.18f;
        private const float kPunchAmount = 0.18f;
        private static readonly Color kOutline = new Color(0f, 0f, 0f, 1f);
        private static readonly Color kComboFace = new Color(1f, 0.85f, 0.25f);
        // 0.82 not 0.6: the on-screen darkening measured only a 0.65
        // factor through the old alpha — correct maths, but the plaque
        // read as a haze. 0.82 makes it read as a plate.
        private static readonly Color kPlaqueTint = new Color(0f, 0f, 0f, 0.82f);

        /// <summary>
        /// Score source. The bootstrap adds this component by itself, so
        /// a default keeper is created in Awake when nobody assigned one.
        /// </summary>
        public ScoreKeeper Keeper;

        private GUIStyle m_scoreStyle;
        private GUIStyle m_comboStyle;
        private GUIStyle m_killsStyle;

        // Cached label strings plus the values they were built from, so
        // each string is rebuilt only when its number actually changes.
        private string m_scoreText = "";
        private string m_comboText = "";
        private string m_killsText = "";
        private int m_shownScore = -1;
        private int m_shownKills = -1;
        private int m_shownCombo = -1;
        private bool m_shownComboActive;

        // Countdown of the score font punch; > 0 while the punch plays.
        private float m_punch;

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
            // The pause card covers the screen: never draw COMBO/KOs on top
            // of it. CardVisible is set by PauseOverlay.Update every frame.
            if (PauseOverlay.CardVisible)
                return;

            if (m_scoreStyle == null)
            {
                m_scoreStyle = MakeLabelStyle(m_scoreFontSize);
                m_comboStyle = MakeLabelStyle(m_comboFontSize);
                m_killsStyle = MakeLabelStyle(m_killsFontSize);
            }

            if (Keeper.Score != m_shownScore)
            {
                m_shownScore = Keeper.Score;
                m_scoreText = "SCORE " + m_shownScore;
                m_punch = kPunchTime;
            }
            if (Keeper.Kills != m_shownKills)
            {
                m_shownKills = Keeper.Kills;
                m_killsText = "KOs " + m_shownKills;
            }

            bool comboActive = Keeper.Combo > 1 && Keeper.ComboActive(Time.time);
            if (comboActive && (Keeper.Combo != m_shownCombo || !m_shownComboActive))
            {
                m_shownCombo = Keeper.Combo;
                m_comboText = "COMBO x" + m_shownCombo;
            }
            m_shownComboActive = comboActive;

            // Right-anchored column: score, then combo, then the KO count.
            float x = Screen.width - m_panelWidth - m_margin;
            float y = m_margin;

            // Cartoon plaque behind the whole column (score + gap +
            // combo + gap + kills), 12 px wider and 8 px taller on each
            // side, drawn as a tinted white texture.
            float blockHeight = m_scoreFontSize + m_lineGap
                + m_comboFontSize + m_lineGap + m_killsFontSize;
            GUI.color = kPlaqueTint;
            GUI.DrawTexture(new Rect(x - 12f, m_margin - 8f,
                m_panelWidth + 24f, blockHeight + 16f), Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Score punch: the font overshoots by kPunchAmount at the
            // hit and decays back over kPunchTime seconds. The cached
            // style is resized in place — no new GUIStyle per frame.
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

            DrawOutlined(new Rect(x, y, m_panelWidth, m_scoreFontSize + 8f),
                m_scoreText, m_scoreStyle, Color.white, kOutline, 3);

            y += m_scoreFontSize + m_lineGap;
            if (comboActive)
            {
                DrawOutlined(new Rect(x, y, m_panelWidth, m_comboFontSize + 8f),
                    m_comboText, m_comboStyle, kComboFace, kOutline, 2);
            }

            y += m_comboFontSize + m_lineGap;
            DrawOutlined(new Rect(x, y, m_panelWidth, m_killsFontSize + 8f),
                m_killsText, m_killsStyle, Color.white, kOutline, 2);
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
        /// Chunky cartoon outline: the same label eight times shifted by
        /// (+/-offset, +/-offset) in the outline colour, then once in the
        /// rect itself in the face colour. The style's text colour is
        /// swapped and restored around the nine draws, so shared styles
        /// stay reusable and nothing is allocated.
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
