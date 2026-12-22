using UnityEngine;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Sky setup. The sky itself (gradient, sun, clouds, mountains) is painted
    /// by the Sky shader; drifting pollen comes from SlapFx.
    /// </summary>
    public static class SkyDressing
    {
        private const int CloudBanksHigh = 2;
        private const int CloudBanksLow = 1;

        /// <summary>Cloud banks wanted per graphics tier.</summary>
        public static int CloudCountFor(GraphicsQuality.Tier tier)
        {
            switch (tier)
            {
                case GraphicsQuality.Tier.High: return CloudBanksHigh;
                case GraphicsQuality.Tier.Low: return CloudBanksLow;
                default: return 0;
            }
        }

        /// <summary>Pollen only drifts on the high tier.</summary>
        public static bool HasMotesFor(GraphicsQuality.Tier tier)
        {
            return tier == GraphicsQuality.Tier.High;
        }

        /// <summary>Direction from the scene to the sun for a light rotation.</summary>
        public static Vector3 SunDirectionFrom(Quaternion lightRotation)
        {
            return -(lightRotation * Vector3.forward);
        }

        /// <summary>Installs the painted sky as the scene skybox.</summary>
        public static void Build()
        {
            Shader shader = Resources.Load<Shader>("Shaders/Sky");
            if (shader == null)
            {
                Debug.LogWarning("SkyDressing: sky shader missing; plain background kept.");
                return;
            }
            RenderSettings.skybox = new Material(shader);
        }
    }
}
