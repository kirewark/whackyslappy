using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace WhackySlappy.Core
{
    /// <summary>Makes the browser build fill its page or iframe.</summary>
    public static class PageStyle
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void WsFillPage();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Apply()
        {
            WsFillPage();
        }
#endif
    }
}
