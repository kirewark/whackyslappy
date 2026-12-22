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
        [SerializeField] private float m_scoreSize = 0.085f;  // fraction of screen height
        [SerializeField] private float m_marginFrac = 0.045f;

        private const float kPunchTime = 0.22f;
        private const float kPunchAmount = 0.35f;
        private const int kShowComboFrom = 2;

        private static readonly Color kInk = new Color(0.20f, 0.09f, 0.22f);
        private static readonly Color kGold = new Color(1.00f, 0.80f, 0.20f);
        private static readonly Color kCream = new Color(1.00f, 0.97f, 0.88f);
        private static readonly Color kCoral = new Color(1.00f, 0.42f, 0.36f);

        /// <summary>
        /// Score source. The bootstrap adds this component by itself, so
        /// a default keeper is created in Awake when nothing is assigned.
        /// </summary>
        public ScoreKeeper Keeper;

        private string m_scoreText = "0", m_killsText = "", m_comboText = "";
        private int m_shownScore, m_shownKills = -1, m_shownTarget = -1, m_shownCombo;
        private float m_punch, m_comboPunch, m_bar;
        private WinState m_winState;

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

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            m_punch = Mathf.Max(0f, m_punch - dt);
            m_comboPunch = Mathf.Max(0f, m_comboPunch - dt);
            if (Keeper.Score != m_shownScore)
            {
                if (Keeper.Score > m_shownScore)
                    m_punch = kPunchTime;
                m_shownScore = Keeper.Score;
                m_scoreText = m_shownScore.ToString();
            }
            if (m_winState == null)
                m_winState = GetComponent<WinState>();
            int target = m_winState != null ? m_winState.KillTarget : 0;
            if (Keeper.Kills != m_shownKills || target != m_shownTarget)
            {
                m_shownKills = Keeper.Kills;
                m_shownTarget = target;
                m_killsText = target > 0 ? m_shownKills + " / " + target : m_shownKills.ToString();
            }
            if (Keeper.Combo != m_shownCombo)
            {
                if (Keeper.Combo > m_shownCombo)
                    m_comboPunch = kPunchTime;
                m_shownCombo = Keeper.Combo;
                m_comboText = "X" + m_shownCombo + " COMBO!";
            }
            float goal = target > 0 ? Mathf.Clamp01(m_shownKills / (float)target) : 0f;
            m_bar = Mathf.Lerp(m_bar, goal, 1f - Mathf.Exp(-8f * dt));
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || PauseOverlay.CardVisible || WinState.CardVisible)
                return;
            float h = Screen.height, w = Screen.width;
            float margin = h * m_marginFrac;
            float label = h * 0.022f;

            // Score, top right, free-floating.
            float size = h * m_scoreSize * (1f + kPunchAmount * m_punch / kPunchTime);
            float right = w - margin;
            float y = margin + label * 0.5f;
            ChunkyText.Draw(new Vector2(right - ChunkyText.Width("SCORE", label) * 0.5f, y), label, "SCORE", kGold, kInk);
            y += label * 1.9f + h * m_scoreSize * 0.5f;
            ChunkyText.Draw(new Vector2(right - ChunkyText.Width(m_scoreText, size) * 0.5f, y),
                size, m_scoreText, kCream, kInk);

            if (Keeper.Combo >= kShowComboFrom && Keeper.ComboActive(Time.time))
            {
                float c = h * 0.040f * (1f + 0.5f * m_comboPunch / kPunchTime);
                y += h * m_scoreSize * 0.5f + h * 0.055f;
                ChunkyText.Draw(new Vector2(right - ChunkyText.Width(m_comboText, c) * 0.5f, y),
                    c, m_comboText, Color.Lerp(kGold, kCoral, Mathf.Clamp01((m_shownCombo - 2) / 5f)), kInk, 0.05f);
            }

            // Slap progress, top left.
            float barH = h * 0.034f, barW = Mathf.Min(h * 0.40f, w * 0.34f);
            float top = margin + label * 1.6f;
            ChunkyText.Draw(new Vector2(margin + ChunkyText.Width("SLAPPED", label) * 0.5f, margin + label * 0.5f),
                label, "SLAPPED", kGold, kInk);
            Bar(new Rect(margin - 4f, top - 4f, barW + 8f, barH + 8f), kInk);
            Bar(new Rect(margin, top, barW, barH), new Color(0.40f, 0.25f, 0.44f));
            if (m_bar > 0.005f)
                Bar(new Rect(margin, top, Mathf.Max(barH, barW * m_bar), barH), kCoral);
            ChunkyText.Draw(new Vector2(margin + barW * 0.5f, top + barH * 0.5f), barH * 0.56f, m_killsText,
                Color.white, kInk, 0f, 0f);
        }

        private static void Bar(Rect r, Color c)
        {
            UiShapes.DrawRoundedRect(r, c, Mathf.RoundToInt(r.height * 0.5f));
        }
    }
}
