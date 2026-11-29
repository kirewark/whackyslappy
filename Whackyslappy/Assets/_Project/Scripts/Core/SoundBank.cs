using UnityEngine;

namespace WhackySlappy.Core
{
    /// <summary>
    /// ScriptableObject that groups the slap and ouch sound clips.
    /// Stored at Assets/_Project/Resources/SoundBank.asset and loaded
    /// at runtime with SoundBank.Load(). Built by the editor tool
    /// WhackySlappy/Build Sound Bank.
    /// </summary>
    public class SoundBank : ScriptableObject
    {
        /// <summary>Path under Resources/ that Load() uses.</summary>
        public const string ResourceName = "SoundBank";

        /// <summary>Light slap sounds: every clip under Audio/Slap except the
        /// heavy family (names containing _Hard/_Thud).</summary>
        public AudioClip[] SlapLight = new AudioClip[0];

        /// <summary>Heavy slap sounds: Audio/Slap clips whose names contain
        /// _Hard or _Thud.</summary>
        public AudioClip[] SlapHard = new AudioClip[0];

        /// <summary>Reaction sounds: every clip under Audio/Ouch (Ouch_,
        /// Oof_, Aah_, Hurt_, Ouchie_, Boing_ — each with _Low/_Mid/_High
        /// pitch variants).</summary>
        public AudioClip[] Ouch = new AudioClip[0];

        /// <summary>Returns the sound bank from Resources, or null if it was never built.</summary>
        public static SoundBank Load() => Resources.Load<SoundBank>(ResourceName);
    }
}
