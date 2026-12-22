using UnityEngine;
using P = WhackySlappy.Core.FxParticles.Particle;
using S = WhackySlappy.Core.FxParticles.Shape;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Recipes for the cartoon effects: slap burst, flight smoke, hand swoosh
    /// and drifting pollen. World-space only; the camera is never touched.
    /// </summary>
    public static class SlapFx
    {
        private static readonly Color Cream = new Color(1f, 0.97f, 0.86f);
        private static readonly Color Gold = new Color(1f, 0.80f, 0.18f);
        private static readonly Color Hot = new Color(1f, 0.42f, 0.16f);
        private static readonly Color Dust = new Color(0.96f, 0.90f, 0.76f);
        private static readonly Color[] Confetti =
        {
            new Color(1f, 0.33f, 0.42f), new Color(1f, 0.80f, 0.20f), new Color(0.25f, 0.78f, 0.95f),
            new Color(0.45f, 0.88f, 0.42f), new Color(0.76f, 0.48f, 1f)
        };

        /// <summary>Where the newest slap landed; WorldFx centres the jelly there.</summary>
        public static Vector3 LastPoint { get; private set; }

        /// <summary>Everything that flies off a landed slap. Scales with strength.</summary>
        public static void Burst(Vector3 point, float strength)
        {
            LastPoint = point;
            float k = Mathf.Clamp(strength, 0.25f, 1.25f);

            // Two shock rings, one fast and thin, one fat and warm.
            Ring(point, 0.15f, 1.0f * k + 0.35f, 0.26f, new Color(Cream.r, Cream.g, Cream.b, 0.75f), false);
            Ring(point, 0.10f, 0.6f * k + 0.2f, 0.34f, k > 0.8f ? Hot : Gold, false);
            // A dust ring rolls over the grass.
            Ring(new Vector3(point.x, 0.25f, point.z), 0.3f, 2.6f * k, 0.45f,
                new Color(Dust.r, Dust.g, Dust.b, 0.55f), true);

            int streaks = Mathf.RoundToInt(10 + 14 * k);
            for (int i = 0; i < streaks; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                FxParticles.Emit(new P
                {
                    Pos = point + dir * 0.15f, Vel = dir * Random.Range(5f, 13f) * k, Drag = 5f,
                    SizeFrom = 0.16f, SizeTo = 0.03f, MaxLife = Random.Range(0.22f, 0.42f),
                    Color = i % 3 == 0 ? Cream : Gold, Shape = S.Streak
                });
            }
            int stars = Mathf.RoundToInt(4 + 6 * k);
            for (int i = 0; i < stars; i++)
            {
                Vector3 dir = (Random.onUnitSphere + Vector3.up * 0.6f).normalized;
                FxParticles.Emit(new P
                {
                    Pos = point, Vel = dir * Random.Range(2.5f, 6f), Drag = 2f, Gravity = 6f,
                    SizeFrom = Random.Range(0.10f, 0.20f) * (0.6f + k * 0.6f), SizeTo = 0.04f,
                    MaxLife = Random.Range(0.5f, 0.9f), Spin = Random.Range(-9f, 9f),
                    Color = i % 2 == 0 ? Gold : Cream, Shape = S.Star
                });
            }
            for (int i = 0; i < 7; i++)
            {
                float a = i * Mathf.PI * 2f / 7f + Random.value;
                Puff(new Vector3(point.x, 0.18f, point.z),
                    new Vector3(Mathf.Cos(a), 0.25f, Mathf.Sin(a)) * Random.Range(2f, 3.6f) * k,
                    Random.Range(0.18f, 0.32f) * (0.5f + 0.6f * k));
            }
            if (k > 0.75f)
            {
                for (int i = 0; i < 34; i++)
                {
                    Vector3 dir = (Random.onUnitSphere + Vector3.up * 1.1f).normalized;
                    FxParticles.Emit(new P
                    {
                        Pos = point, Vel = dir * Random.Range(3f, 8f), Drag = 2.2f, Gravity = 4.5f,
                        SizeFrom = 0.045f, SizeTo = 0.035f, MaxLife = Random.Range(1.1f, 2.1f),
                        Angle = Random.value * 6f, Spin = Random.Range(-10f, 10f),
                        Color = Confetti[i % Confetti.Length], Shape = S.Chip
                    });
                }
            }
        }

        /// <summary>One cartoon smoke puff.</summary>
        public static void Puff(Vector3 pos, Vector3 vel, float size)
        {
            FxParticles.Emit(new P
            {
                Pos = pos, Vel = vel, Drag = 3.5f, Gravity = -0.5f, SizeFrom = size * 0.45f, SizeTo = size,
                MaxLife = Random.Range(0.45f, 0.75f), Angle = Random.Range(-0.4f, 0.4f),
                Spin = Random.Range(-0.8f, 0.8f), Color = Dust, Shape = S.Smoke
            });
        }

        /// <summary>Soft white smear left behind the swinging hand.</summary>
        public static void Swoosh(Vector3 from, Vector3 to)
        {
            for (int i = 0; i < 4; i++)
            {
                FxParticles.Emit(new P
                {
                    Pos = Vector3.Lerp(from, to, i / 4f), SizeFrom = 0.055f, SizeTo = 0.01f, MaxLife = 0.16f,
                    Color = new Color(1f, 1f, 1f, 0.35f), Shape = S.Dot
                });
            }
        }

        /// <summary>Slow glowing pollen around the viewer.</summary>
        public static void Pollen(Vector3 around)
        {
            Vector2 r = Random.insideUnitCircle * 11f;
            FxParticles.Emit(new P
            {
                Pos = new Vector3(around.x + r.x, Random.Range(0.3f, 3f), around.z + r.y),
                Vel = new Vector3(0.45f, Random.Range(-0.05f, 0.18f), 0.2f),
                SizeFrom = 0.02f, SizeTo = 0.045f, MaxLife = Random.Range(4f, 7f),
                Color = new Color(1f, 0.95f, 0.65f, 0.75f), Shape = S.Dot
            });
        }

        private static void Ring(Vector3 pos, float from, float to, float life, Color c, bool lie)
        {
            FxParticles.Emit(new P
            {
                Pos = pos, SizeFrom = from, SizeTo = to, MaxLife = life, Color = c,
                Shape = S.Ring, Flat = lie
            });
        }
    }
}
