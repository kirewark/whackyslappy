using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using WhackySlappy.NPC;

namespace WhackySlappy.Core
{
    /// <summary>
    /// End-of-round win state. Reaching <c>m_killTarget</c> KOs ends the
    /// round: it freezes the arena through the existing TimeScaleController
    /// path (the same single owner PauseOverlay uses), stops the spawner and
    /// draws a cartoon victory card in the PauseOverlay launch-card style.
    /// R reloads the scene; Esc leaves the card up. The whole component is
    /// inert while the WebGL photo/screenshot mode drives the game, so the
    /// CI screenshot job never sees the card.
    /// </summary>
    public class WinState : MonoBehaviour
    {
        // ---- Serialized tuning ----
        [SerializeField] private int m_killTarget = 20;
        [SerializeField] private bool m_enabled = true;
        [SerializeField] private bool m_useRealTime = true;

        // Optional direct reference; resolved once in Awake and again on
        // the win if still null (the bootstrap may add this component
        // before the spawner exists). Never searched per frame.
        [SerializeField] private NpcSpawner m_spawner;

        // ---- Card palette: the PauseOverlay launch-card colours ----
        private static readonly Color kLetterInk = new Color(0.20f, 0.09f, 0.22f);
        private static readonly Color kDimColor = new Color(0f, 0f, 0f, 0.55f);
        private static readonly Color kCardFaceColor = new Color(1.00f, 0.97f, 0.88f);
        private static readonly Color kCardEdgeColor = new Color(0.14f, 0.11f, 0.09f);
        private static readonly Color kBandGoldColor = new Color(1.00f, 0.78f, 0.15f);
        private static readonly Color kTitleInk = new Color(0.10f, 0.09f, 0.09f);
        private static readonly Color kRowInk = new Color(0.20f, 0.16f, 0.12f);
        private static readonly Color kWinkInk = new Color(0.36f, 0.22f, 0.10f);

        private const string kTitle = "YOU WIN!";
        private const string kHintRestart = "PRESS  R  TO  RESTART";

        // One random wink line per win, picked in TriggerWin.
        private static readonly string[] kWinkLines =
        {
            "the meadow is safe",
            "the punchers have punched",
            "no NPCs were harmed (they were all harmed)",
        };

        // ---- Public read API (ScoreHud and tests read these) ----

        /// <summary>True once the kill target has been reached.</summary>
        public bool HasWon => m_won;

        /// <summary>KOs still needed to win; 0 after the win.</summary>
        public int KillsRemaining => Mathf.Max(0, m_killTarget - m_kills);

        /// <summary>The configured kill target.</summary>
        public int KillTarget => m_killTarget;

        /// <summary>
        /// Pure win check: the round ends exactly when kills reach the
        /// target, never below it. Static and allocation-free so EditMode
        /// tests can cover it without a scene.
        /// </summary>
        public static bool ReachedTarget(int kills, int target) =>
            target > 0 && kills >= target;

        // Set every frame from Update while the card is up. ScoreHud and
        // PauseOverlay read it and stay out of the card's way (same
        // gating pattern as PauseOverlay.CardVisible).
        public static bool CardVisible;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState() { CardVisible = false; }

        // ---- Runtime state ----
        private int m_kills;
        private int m_slaps;
        private bool m_won;
        private bool m_timerStarted;
        private float m_startTime;
        private float m_winElapsed;
        private string m_winkLine = kWinkLines[0];

        // Cached card strings, rebuilt once per win (never per frame).
        private string m_killsLine = "";
        private string m_slapsLine = "";
        private string m_timeLine = "";

        // Styles are rebuilt only when the canvas height changes.
        private GUIStyle m_titleStyle, m_statStyle, m_winkStyle, m_hintStyle;
        private float m_cachedHeight = -1f;

        // PhotoMode only exists in WebGL builds; the property keeps the
        // #if out of the gameplay code (same pattern as PauseOverlay).
        private static bool PhotoModeActive
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return PhotoMode.Active;
#else
                return false;
#endif
            }
        }

        // Real time when m_useRealTime (default): hit-stop must not skew
        // the round clock. Time.time otherwise.
        private float Now => m_useRealTime ? Time.unscaledTime : Time.time;

        private void Awake()
        {
            // One-time fallback for the spawner reference; Update never
            // searches the scene.
            if (m_spawner == null)
                m_spawner = FindAnyObjectByType<NpcSpawner>();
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

        private void OnDestroy()
        {
            // Safety net: the card must never leave the time scale frozen
            // (Restart already unfroze; this covers any other teardown).
            if (m_won)
                TimeScaleController.SetPaused(false);
            CardVisible = false;
        }

        private void Update()
        {
            CardVisible = m_enabled && m_won && !PhotoModeActive;

            if (!m_enabled)
                return;

            if (m_won)
            {
                // R restarts; Esc deliberately does nothing (the card
                // stays up — PauseOverlay is gated off while it is).
                if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
                    Restart();
                return;
            }

            // The round clock starts on the first player input (the first
            // kill also starts it, via the event handlers below).
            if (!m_timerStarted && FirstInputPressed())
                StartTimer();
        }

        private static bool FirstInputPressed()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame)
                return true;
            Mouse ms = Mouse.current;
            if (ms == null)
                return false;
            return ms.leftButton.wasPressedThisFrame
                || ms.rightButton.wasPressedThisFrame
                || ms.middleButton.wasPressedThisFrame;
        }

        private void StartTimer()
        {
            m_timerStarted = true;
            m_startTime = Now;
        }

        private void OnNpcDied(NpcController npc)
        {
            if (!m_enabled || m_won || PhotoModeActive)
                return;
            if (!m_timerStarted)
                StartTimer();
            m_kills++;
            if (ReachedTarget(m_kills, m_killTarget))
                TriggerWin();
        }

        private void OnNpcHit(NpcController npc, float strength, bool isSweep)
        {
            if (!m_enabled || m_won || PhotoModeActive)
                return;
            m_slaps++;
            if (!m_timerStarted)
                StartTimer();
        }

        /// <summary>Photo mode only: shows the card with sample numbers.</summary>
        internal void PreviewCard()
        {
            if (m_won)
                return;
            m_kills = m_killTarget;
            m_slaps = 34;
            StartTimer();
            m_startTime -= 107f;
            TriggerWin();
        }

        private void TriggerWin()
        {
            m_won = true;
            m_winElapsed = m_timerStarted ? Now - m_startTime : 0f;
            m_winkLine = kWinkLines[Random.Range(0, kWinkLines.Length)];
            BuildCardTexts();
            CardVisible = true;

            // Stop new NPCs behind the card. The freeze already stalls the
            // spawn interval; disabling is explicit and survives any
            // later un-pause.
            if (m_spawner == null)
                m_spawner = FindAnyObjectByType<NpcSpawner>();
            if (m_spawner != null)
                m_spawner.enabled = false;

            // The existing pause path: TimeScaleController is the single
            // owner of Time.timeScale (the same call PauseOverlay makes).
            TimeScaleController.SetPaused(true);
        }

        private void Restart()
        {
            // Statics survive a scene load in a build: unfreeze first so
            // the fresh scene never boots paused.
            TimeScaleController.SetPaused(false);
            CardVisible = false;
            m_won = false;

            Scene scene = SceneManager.GetActiveScene();
            if (scene.buildIndex >= 0)
                SceneManager.LoadScene(scene.buildIndex);
            else
                SceneManager.LoadScene(scene.name);
        }

        private void BuildCardTexts()
        {
            m_killsLine = "SLAPPED  " + m_kills + " / " + m_killTarget;
            m_slapsLine = "TOTAL SLAPS  " + m_slaps;
            m_timeLine = "TIME  " + FormatClock(m_winElapsed);
        }

        // mm:ss, the round clock the card shows.
        private static string FormatClock(float seconds)
        {
            int total = Mathf.FloorToInt(Mathf.Max(0f, seconds));
            int minutes = total / 60;
            int secs = total % 60;
            return minutes.ToString("00") + ":" + secs.ToString("00");
        }

        private void OnGUI()
        {
            if (!CardVisible)
                return;

            float w = Screen.width;
            float h = Screen.height;

            if (m_cachedHeight != h)
            {
                m_cachedHeight = h;
                BuildStyles(h);
            }

            // Dim the arena behind the card (same recipe as the pause card).
            GUI.color = kDimColor.linear;
            GUI.DrawTexture(new Rect(0f, 0f, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Measure the stacked content first (1.9x-font line boxes plus
            // the style padding, the PauseOverlay rule), then size the card
            // around it so nothing is clipped at short canvas heights.
            float fTitle = m_titleStyle.fontSize;
            float fStat = m_statStyle.fontSize;
            float fWink = m_winkStyle.fontSize;
            float fHint = m_hintStyle.fontSize;

            float titleH = Mathf.RoundToInt(fTitle * 1.9f) + m_titleStyle.padding.vertical;
            float statH = Mathf.RoundToInt(fStat * 1.9f) + m_statStyle.padding.vertical;
            float winkH = Mathf.RoundToInt(fWink * 1.9f) + m_winkStyle.padding.vertical;
            float hintH = Mathf.RoundToInt(fHint * 1.9f) + m_hintStyle.padding.vertical;

            float bandPadY = fStat * 0.45f;
            float bandH = titleH + 2f * bandPadY;
            float gapTitle = fTitle * 0.35f;
            float gapStat = fStat * 0.4f;
            float gapWink = fWink * 0.8f;
            float gapHint = fHint * 0.9f;

            float stackH = bandH + gapTitle
                + 3f * statH + 2f * gapStat
                + gapWink + winkH
                + gapHint + hintH;

            float padY = Mathf.RoundToInt(fTitle * 0.45f);
            float cardH = Mathf.Min(h * 0.90f, stackH + 2f * padY);
            float cardW = Mathf.Min(w * 0.88f, h * 1.25f);
            float cardX = (w - cardW) * 0.5f;
            float cardY = (h - cardH) * 0.5f;

            // Card face: dark rim first, cream face on top (the
            // launch-card recipe), then the content stack.
            const int kBorderPx = 4;
            const int kCornerPx = 24;
            UiShapes.DrawRoundedRect(new Rect(cardX - kBorderPx, cardY - kBorderPx,
                cardW + 2f * kBorderPx, cardH + 2f * kBorderPx), kCardEdgeColor, kCornerPx + kBorderPx);
            UiShapes.DrawRoundedRect(new Rect(cardX, cardY, cardW, cardH), kCardFaceColor, kCornerPx);

            float y = cardY + padY;

            // Gold title band with the title centred in it.
            float bandPadX = cardW * 0.06f;
            Rect bandRect = new Rect(cardX + bandPadX, y, cardW - 2f * bandPadX, bandH);
            UiShapes.DrawRoundedRect(bandRect, kBandGoldColor, kCornerPx - 8);
            ChunkyText.Draw(bandRect.center, Mathf.Min(fTitle * 0.95f, bandRect.height * 0.55f), kTitle, Color.white, kLetterInk, 0.03f);
            y += bandH + gapTitle;

            // The three stat lines: kills, total slaps, round time.
            ChunkyText.Draw(new Vector2(cardX + cardW * 0.5f, y + statH * 0.5f), fStat * 0.85f, m_killsLine, kRowInk, Color.clear, 0f, 0f);
            y += statH + gapStat;
            ChunkyText.Draw(new Vector2(cardX + cardW * 0.5f, y + statH * 0.5f), fStat * 0.85f, m_slapsLine, kRowInk, Color.clear, 0f, 0f);
            y += statH + gapStat;
            ChunkyText.Draw(new Vector2(cardX + cardW * 0.5f, y + statH * 0.5f), fStat * 0.85f, m_timeLine, kRowInk, Color.clear, 0f, 0f);
            y += statH + gapWink;

            // The wink line, then the restart pill.
            GUI.Label(new Rect(cardX, y, cardW, winkH), m_winkLine, m_winkStyle);
            y += winkH + gapHint;

            float pillW = cardW * 0.56f;
            Rect pillRect = new Rect(cardX + (cardW - pillW) * 0.5f, y, pillW, hintH);
            UiShapes.DrawPill(pillRect, kBandGoldColor);
            ChunkyText.Draw(pillRect.center, fHint * 0.75f, kHintRestart, Color.white, kLetterInk, 0f, 0f);
        }

        private void BuildStyles(float h)
        {
            m_titleStyle = MakeCenteredStyle(Mathf.Clamp(Mathf.RoundToInt(h * 0.075f), 24, 88), 6);
            m_titleStyle.normal.textColor = kTitleInk;

            m_statStyle = MakeCenteredStyle(Mathf.Clamp(Mathf.RoundToInt(h * 0.030f), 14, 32), 4);
            m_statStyle.normal.textColor = kRowInk;

            m_winkStyle = MakeCenteredStyle(Mathf.Clamp(Mathf.RoundToInt(h * 0.024f), 12, 26), 4);
            m_winkStyle.normal.textColor = kWinkInk;

            m_hintStyle = MakeCenteredStyle(Mathf.Clamp(Mathf.RoundToInt(h * 0.028f), 13, 30), 4);
            m_hintStyle.normal.textColor = kTitleInk;
        }

        // Same factory as PauseOverlay's private helper (copied, not
        // shared: one screen-sized card does not justify a new file).
        private static GUIStyle MakeCenteredStyle(int fontSize, int padding)
        {
            var style = new GUIStyle(GUI.skin.label);
            style.fontSize = fontSize;
            style.alignment = TextAnchor.MiddleCenter;
            style.normal.textColor = Color.white;
            style.padding = new RectOffset(padding, padding, padding, padding);
            return style;
        }
    }
}