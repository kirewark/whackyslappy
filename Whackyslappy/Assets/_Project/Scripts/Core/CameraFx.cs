using UnityEngine;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Bloom and colour grade for one camera. Purely ambient: nothing here
    /// reacts to hits (no flashes, no shake). Off tier skips it.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CameraFx : MonoBehaviour
    {
        [SerializeField] private float m_bloom = 0.55f;
        [SerializeField] private int m_steps = 4;

        private const int kBright = 0, kShrink = 1, kGrow = 2, kMix = 3;
        private Material m_mat;

        /// <summary>Lowered by WorldFx when the machine is too slow.</summary>
        public static int StepLimit = 4;

        /// <summary>Adds the sky background and the grade to a camera once.</summary>
        public static void Attach(Camera cam)
        {
            if (cam == null)
                return;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.farClipPlane = Mathf.Max(cam.farClipPlane, 500f);
            if (GraphicsQuality.Level != GraphicsQuality.Tier.Off
                && cam.GetComponent<CameraFx>() == null)
                cam.gameObject.AddComponent<CameraFx>();
        }

        private void OnEnable()
        {
            Shader shader = Resources.Load<Shader>("Shaders/Post");
            if (shader == null || !shader.isSupported)
            {
                enabled = false;
                return;
            }
            m_mat = new Material(shader);
            GetComponent<Camera>().allowHDR = false;
        }

        private void OnDisable()
        {
            if (m_mat != null)
                Destroy(m_mat);
        }

        private void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            int steps = Mathf.Clamp(Mathf.Min(m_steps, StepLimit), 1, 6);
            var chain = new RenderTexture[steps];
            int w = Mathf.Max(8, src.width / 2);
            int h = Mathf.Max(8, src.height / 2);
            RenderTexture from = src;
            for (int i = 0; i < steps; i++)
            {
                chain[i] = RenderTexture.GetTemporary(w, h, 0, src.format);
                chain[i].filterMode = FilterMode.Bilinear;
                Graphics.Blit(from, chain[i], m_mat, i == 0 ? kBright : kShrink);
                from = chain[i];
                w = Mathf.Max(8, w / 2);
                h = Mathf.Max(8, h / 2);
            }
            for (int i = steps - 1; i > 0; i--)
                Graphics.Blit(chain[i], chain[i - 1], m_mat, kGrow);
            m_mat.SetTexture("_BloomTex", chain[0]);
            m_mat.SetFloat("_Bloom", m_bloom);
            Graphics.Blit(src, dst, m_mat, kMix);
            for (int i = 0; i < steps; i++)
                RenderTexture.ReleaseTemporary(chain[i]);
        }
    }
}
