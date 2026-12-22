using UnityEngine;
using UnityEngine.Rendering;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Small sprite engine: every effect in the game goes into one mesh and
    /// one draw call. Shapes are drawn by the Fx shader, so no textures.
    /// </summary>
    public class FxParticles : MonoBehaviour
    {
        /// <summary>Sprite shapes; the numbers match Fx.shader.</summary>
        public enum Shape { Dot = 0, Ring = 1, Star = 2, Smoke = 3, Streak = 4, Chip = 5 }

        /// <summary>One sprite. Life counts up from 0 to MaxLife.</summary>
        public struct Particle
        {
            public Vector3 Pos, Vel;
            public float Drag, Gravity, SizeFrom, SizeTo, Life, MaxLife, Angle, Spin;
            public Color Color;
            public Shape Shape;
            public bool Flat; // lies on the ground instead of facing the camera
        }

        private const int kMax = 640;
        private const int kGroundMax = 32;
        private const float kFloorY = 0.03f;

        private static FxParticles s_instance;

        private readonly Particle[] m_items = new Particle[kMax];
        private int m_count;
        private readonly Vector4[] m_ground = new Vector4[kGroundMax]; // xyz, alpha
        private readonly float[] m_groundSize = new float[kGroundMax];
        private int m_groundCount;

        private Mesh m_mesh;
        private readonly Vector3[] m_verts = new Vector3[(kMax + kGroundMax) * 4];
        private readonly Color[] m_colors = new Color[(kMax + kGroundMax) * 4];
        private readonly Vector2[] m_shape = new Vector2[(kMax + kGroundMax) * 4];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_instance = null;
        }

        /// <summary>Creates the engine under the arena.</summary>
        public static void Create(Transform parent)
        {
            Shader shader = Resources.Load<Shader>("Shaders/Fx");
            if (s_instance != null || shader == null)
                return;
            var go = new GameObject("FxParticles");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>();
            var draw = go.AddComponent<MeshRenderer>();
            draw.sharedMaterial = new Material(shader);
            draw.shadowCastingMode = ShadowCastingMode.Off;
            draw.receiveShadows = false;
            s_instance = go.AddComponent<FxParticles>();
        }

        /// <summary>Adds one sprite; silently dropped when the pool is full.</summary>
        public static void Emit(in Particle p)
        {
            if (s_instance != null && s_instance.m_count < kMax)
                s_instance.m_items[s_instance.m_count++] = p;
        }

        /// <summary>Soft contact shadow for this frame only.</summary>
        public static void GroundShadow(Vector3 pos, float size, float alpha)
        {
            FxParticles fx = s_instance;
            if (fx == null || fx.m_groundCount >= kGroundMax)
                return;
            fx.m_ground[fx.m_groundCount] = new Vector4(pos.x, kFloorY, pos.z, alpha);
            fx.m_groundSize[fx.m_groundCount++] = size;
        }

        private void Awake()
        {
            int quads = kMax + kGroundMax;
            var uv = new Vector2[quads * 4];
            var tris = new int[quads * 6];
            for (int i = 0; i < quads; i++)
            {
                int v = i * 4, t = i * 6;
                uv[v] = new Vector2(0f, 0f);
                uv[v + 1] = new Vector2(1f, 0f);
                uv[v + 2] = new Vector2(1f, 1f);
                uv[v + 3] = new Vector2(0f, 1f);
                tris[t] = v; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
                tris[t + 3] = v; tris[t + 4] = v + 3; tris[t + 5] = v + 2;
            }
            m_mesh = new Mesh { name = "FxParticles" };
            m_mesh.MarkDynamic();
            m_mesh.vertices = m_verts;
            m_mesh.uv = uv;
            m_mesh.triangles = tris;
            m_mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 400f);
            GetComponent<MeshFilter>().sharedMesh = m_mesh;
        }

        private void OnDestroy()
        {
            if (m_mesh != null)
                Destroy(m_mesh);
        }

        private static Camera ViewCamera()
        {
            Camera best = null;
            int n = Camera.allCamerasCount;
            if (n == 1)
                return Camera.main != null ? Camera.main : Camera.allCameras[0];
            Camera[] all = Camera.allCameras;
            for (int i = 0; i < all.Length; i++)
                if (best == null || all[i].depth > best.depth)
                    best = all[i];
            return best;
        }

        // Runs after WorldFx (which queues the contact shadows) via the order
        // of WorldFx.Tick, not via Unity's script order.
        internal static void Tick()
        {
            if (s_instance != null)
                s_instance.Rebuild();
        }

        private void Rebuild()
        {
            Camera cam = ViewCamera();
            if (cam == null)
                return;
            Vector3 right = cam.transform.right;
            Vector3 up = cam.transform.up;
            float dt = Time.deltaTime;
            int q = 0;

            for (int i = 0; i < m_groundCount; i++)
            {
                Vector4 g = m_ground[i];
                float s = m_groundSize[i];
                Quad(q++, g, Vector3.right * s, Vector3.forward * s,
                    new Color(0.03f, 0.06f, 0.05f, g.w), Shape.Dot, 0f);
            }
            m_groundCount = 0;

            for (int i = 0; i < m_count; i++)
            {
                ref Particle p = ref m_items[i];
                p.Life += dt;
                if (p.Life >= p.MaxLife)
                {
                    m_items[i] = m_items[--m_count];
                    i--;
                    continue;
                }
                p.Vel *= Mathf.Exp(-p.Drag * dt);
                p.Vel.y -= p.Gravity * dt;
                p.Pos += p.Vel * dt;
                if (p.Pos.y < kFloorY && p.Gravity > 0f)
                {
                    p.Pos.y = kFloorY;
                    p.Vel = new Vector3(p.Vel.x * 0.5f, -p.Vel.y * 0.3f, p.Vel.z * 0.5f);
                }
                p.Angle += p.Spin * dt;

                float t = p.Life / p.MaxLife;
                float ease = 1f - (1f - t) * (1f - t) * (1f - t);
                float size = Mathf.Lerp(p.SizeFrom, p.SizeTo, ease);
                Color c = p.Color;
                if (p.Shape != Shape.Smoke)
                    c.a *= Mathf.Clamp01((1f - t) * 2.5f) * (p.Shape == Shape.Dot ? Mathf.Clamp01(t * 8f) : 1f);

                Vector3 ax, ay;
                if (p.Shape == Shape.Streak)
                {
                    // Streaks stretch along their motion.
                    Vector3 view = p.Pos - cam.transform.position;
                    Vector3 dir = p.Vel.sqrMagnitude > 0.01f ? p.Vel.normalized : up;
                    ax = dir * size * Mathf.Clamp(p.Vel.magnitude * 0.12f, 0.6f, 5f);
                    ay = Vector3.Cross(dir, view).normalized * size * 0.22f;
                }
                else
                {
                    Vector3 r = p.Flat ? Vector3.right : right;
                    Vector3 u = p.Flat ? Vector3.forward : up;
                    float cs = Mathf.Cos(p.Angle) * size, sn = Mathf.Sin(p.Angle) * size;
                    ax = r * cs + u * sn;
                    ay = u * cs - r * sn;
                    if (p.Shape == Shape.Chip)
                        ax *= Mathf.Cos(p.Angle * 1.7f + i); // confetti flutter
                }
                Quad(q++, p.Pos, ax, ay, c, p.Shape, t);
            }

            for (int i = q * 4; i < m_verts.Length && m_colors[i].a > 0f; i++)
            {
                m_verts[i] = Vector3.zero;
                m_colors[i] = Color.clear;
            }
            m_mesh.vertices = m_verts;
            m_mesh.colors = m_colors;
            m_mesh.uv2 = m_shape;
        }

        private void Quad(int q, Vector3 pos, Vector3 ax, Vector3 ay, Color c, Shape shape, float t)
        {
            int v = q * 4;
            m_verts[v] = pos - ax - ay;
            m_verts[v + 1] = pos + ax - ay;
            m_verts[v + 2] = pos + ax + ay;
            m_verts[v + 3] = pos - ax + ay;
            // Vertex colours reach the shader raw, so convert them here.
            Color lin = c.linear;
            lin.a = Mathf.Max(c.a, 0.001f);
            var k = new Vector2((int)shape, t);
            for (int i = 0; i < 4; i++)
            {
                m_colors[v + i] = lin;
                m_shape[v + i] = k;
            }
        }
    }
}
