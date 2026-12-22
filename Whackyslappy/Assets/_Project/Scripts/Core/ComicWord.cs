using UnityEngine;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Comic hit words ("WHAP!") in the chunky lettering. They hang on a
    /// world point, pop in, drift up and shrink away. Drawing only.
    /// </summary>
    public class ComicWord : MonoBehaviour
    {
        private struct Word
        {
            public string Text;
            public Vector3 Pos;
            public Color Color;
            public float Age, Tilt;
        }

        private const int kMax = 6;
        private const float kLife = 0.80f;
        private const float kPop = 0.09f;
        private const float kShrinkFrom = 0.55f;
        private static readonly Color Ink = new Color(0.20f, 0.09f, 0.22f);

        [SerializeField] private float m_worldHeight = 0.34f;

        private static ComicWord s_instance;
        private readonly Word[] m_words = new Word[kMax];
        private int m_count;
        private int m_shown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_instance = null;
        }

        /// <summary>Pops a word at a world position; the oldest makes room.</summary>
        public static void Show(string text, Vector3 position, Color color)
        {
            if (string.IsNullOrEmpty(text))
                return;
            if (s_instance == null)
                s_instance = new GameObject("ComicWords").AddComponent<ComicWord>();
            ComicWord host = s_instance;
            if (host.m_count == kMax)
                host.RemoveAt(0);
            host.m_words[host.m_count++] = new Word
            {
                Text = text, Pos = position, Color = color, Tilt = host.m_shown++ % 2 == 0 ? -7f : 7f
            };
        }

        private void RemoveAt(int at)
        {
            m_count--;
            for (int i = at; i < m_count; i++)
                m_words[i] = m_words[i + 1];
        }

        private void Update()
        {
            for (int i = m_count - 1; i >= 0; i--)
            {
                m_words[i].Age += Time.deltaTime;
                m_words[i].Pos += Vector3.up * (0.45f * Time.deltaTime);
                if (m_words[i].Age >= kLife)
                    RemoveAt(i);
            }
        }

        private void OnGUI()
        {
            Camera cam = Camera.main;
            if (cam == null || m_count == 0 || Event.current.type != EventType.Repaint)
                return;
            float perMetre = Screen.height * 0.5f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            Matrix4x4 saved = GUI.matrix;
            for (int i = 0; i < m_count; i++)
            {
                Vector3 p = cam.WorldToScreenPoint(m_words[i].Pos);
                if (p.z < 0.2f)
                    continue;
                float age = m_words[i].Age;
                float pop = age < kPop
                    ? Mathf.Lerp(0.4f, 1.25f, age / kPop)
                    : Mathf.Lerp(1.25f, 1f, (age - kPop) / kPop);
                pop *= 1f - Mathf.Clamp01((age - kShrinkFrom) / (kLife - kShrinkFrom));
                float size = Mathf.Clamp(m_worldHeight * perMetre / p.z, Screen.height * 0.035f, Screen.height * 0.13f) * pop;
                if (size < 2f)
                    continue;
                var at = new Vector2(p.x, Mathf.Max(Screen.height - p.y, size));
                GUIUtility.RotateAroundPivot(m_words[i].Tilt, at);
                ChunkyText.Draw(at, size, m_words[i].Text, m_words[i].Color, Ink);
                GUI.matrix = saved;
            }
        }
    }
}
