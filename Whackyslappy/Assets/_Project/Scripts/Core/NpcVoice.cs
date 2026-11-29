// NpcVoice: static yelp helper for NPC reaction sounds (Pass-2 Phase 5b).
// Limits each NPC's own yelp rate (MinGapPerNpc) and caps the total across
// all NPCs (MaxYelpsPerWindow), so a pile-on of hits neither machine-guns
// one squeak nor drops the 7th+ ouch of the whole crowd.
using System.Collections.Generic;
using UnityEngine;

namespace WhackySlappy.Core
{
    /// <summary>Pitch band of an NPC's voice clips; each NPC keeps one tier.</summary>
    public enum VoiceTier { Low, Mid, High }

    public static class NpcVoice
    {
        // Yelp limiter (reworked). Root cause 3: ONE global 0.08 s gap
        // plus a 6/s cap let one NPC mute every other NPC, dropping the
        // 7th+ ouch of a crowd. Now each NPC has its own MinGapPerNpc
        // gap (keyed by its follow Transform's instance ID) and the
        // global cap is 16/s, sized to SlapAudio's 16-source voice pool.
        // Mutable and public because NpcVoice is a static class and
        // cannot show [SerializeField] fields in the Inspector: SlapAudio,
        // which the bootstrap now always creates, owns the serialized
        // tuning and copies it into these statics in Awake (the repo's
        // serialized-into-static pattern).
        public static float MinGapPerNpc = 0.12f;
        public static int MaxYelpsPerWindow = 16;
        private const float WindowSeconds = 1.0f;

        // Fixed-size ring of (key, time): each NPC's own last-yelp time.
        // No per-call allocation and no growing dictionary; NPCs that
        // fall out of the 8-entry ring can yelp again immediately, which
        // is fine (pooled respawns get a fresh instance ID anyway).
        private static readonly int[] s_gapKeys = new int[8];
        private static readonly float[] s_gapTimes = new float[8];
        private static int s_gapWriteIndex;

        // Fixed-size ring buffer of recent yelp times: no per-call
        // allocation. Sized to the cap (16 = 16 default cap): only
        // allowed yelps are recorded, so the ring can never hold more
        // entries than one window's worth at the cap.
        private static readonly float[] s_recentTimes = new float[16];
        private static int s_writeIndex;

        // Real Ouch clips from the SoundBank, loaded once lazily on the
        // first Yelp. Null/empty bank falls back to the procedural kit.
        private static AudioClip[] s_ouchClips;
        private static bool s_ouchLoadAttempted;
        private static readonly AudioClip[][] s_tierClips = new AudioClip[3][];
        private static readonly int[] s_tierLast = { -1, -1, -1 };

        // Phase 2: the bank's comedic Boing_* clips are plain members of
        // the regular Low/Mid/High Ouch tier pools (BuildVoiceTiers sorts
        // by name suffix only). No separate Boing bucket and no
        // Launch-strength bias — every clip in a tier, Boing_ or not,
        // is picked uniformly from that tier's pool.

        /// <summary>
        /// Play one NPC reaction/yelp sound: rate-limited per NPC and
        /// capped globally across all NPCs. Pass the NPC's root
        /// Transform as follow so the sound travels with the NPC (at
        /// chest height) while it is flying away.
        /// </summary>
        public static void Yelp(Vector3 position, float strength, Transform follow = null,
            VoiceTier tier = VoiceTier.Mid)
        {
            float now = Time.unscaledTime; // hit-stop safe: ignores Time.timeScale

            // Per-NPC gap: this same follow target cannot yelp twice
            // inside MinGapPerNpc. Key 0 covers yelps with no follow
            // target, which then share one gap as before the rework.
            int key = follow != null ? follow.GetInstanceID() : 0;
            float lastTime = float.NegativeInfinity;
            for (int i = 0; i < s_gapKeys.Length; i++)
            {
                if (s_gapKeys[i] == key && s_gapTimes[i] > lastTime)
                {
                    lastTime = s_gapTimes[i];
                }
            }
            if (now - lastTime < MinGapPerNpc)
            {
                return;
            }

            // Count yelps inside the rolling 1 s window from the ring buffer.
            int recentCount = 0;
            for (int i = 0; i < s_recentTimes.Length; i++)
            {
                if (now - s_recentTimes[i] <= WindowSeconds)
                {
                    recentCount++;
                }
            }
            if (recentCount >= MaxYelpsPerWindow)
            {
                return;
            }

            // Prefer a real Ouch clip from the SoundBank; the procedural
            // kit below is the fallback when the bank is missing or empty.
            AudioClip ouchClip = PickOuchClip(tier);
            // Headroom below a slap's full blast so a crowd of yelps
            // does not clip when many voices overlap (16-voice budget).
            float volume = Mathf.Lerp(0.25f, 0.85f, strength)
                         * Mathf.Lerp(0.6f, 1f, SillyPhysics.Silliness);

            s_gapKeys[s_gapWriteIndex] = key;
            s_gapTimes[s_gapWriteIndex] = now;
            s_gapWriteIndex = (s_gapWriteIndex + 1) % s_gapKeys.Length;
            s_recentTimes[s_writeIndex] = now;
            s_writeIndex = (s_writeIndex + 1) % s_recentTimes.Length;

            if (ouchClip != null)
            {
                // Real clips only get +/-5% jitter: the tier sets the pitch band.
                float ouchPitch = Random.Range(0.95f, 1.05f);
                // Chest height, not feet: the voice rides the NPC torso.
                SlapAudio.PlayClip(ouchClip, position, volume, ouchPitch, follow,
                    new Vector3(0f, 1.0f, 0f));
                return;
            }

            SlapAudio.SoundKind kind;
            if (strength < 0.35f)
            {
                kind = SlapAudio.SoundKind.Squeak;
            }
            else if (strength < 0.7f)
            {
                kind = Random.value < 0.5f
                    ? SlapAudio.SoundKind.Boing
                    : SlapAudio.SoundKind.Honk;
            }
            else
            {
                kind = SlapAudio.SoundKind.SlideWhistle;
            }

            // volume is fed through Play's strength parameter to scale the sound.
            // Same chest-height follow offset as the real-clip path.
            SlapAudio.Play(kind, position, volume, follow, new Vector3(0f, 1.0f, 0f));
        }

        // Returns a random non-null Ouch clip from the tier pool, the
        // comedic Boing_* clips included: BuildVoiceTiers puts every bank
        // clip into a tier by name suffix, so no strength-based bias is
        // needed here. Loads the bank lazily once; returns null when no
        // clips are available.
        private static AudioClip PickOuchClip(VoiceTier tier)
        {
            if (!s_ouchLoadAttempted)
            {
                s_ouchLoadAttempted = true;
                SoundBank bank = SoundBank.Load();
                s_ouchClips = bank != null ? bank.Ouch : null;
                BuildVoiceTiers();
            }

            int tierIndex = (int)tier;
            AudioClip[] clips = s_tierClips[tierIndex];
            if (clips == null || clips.Length == 0) clips = s_ouchClips;
            return PickFromPool(clips, s_tierLast, tierIndex);
        }

        // Picks uniformly from the pool entries other than the one played
        // last from that pool, so the same clip never repeats back-to-back
        // when the pool holds more than one (pick from the n-1 other
        // indices, allocation-free). The scan below only steps over null
        // holes left by a rebuilt bank.
        private static AudioClip PickFromPool(AudioClip[] pool, int[] lastPick, int poolIndex)
        {
            if (pool == null || pool.Length == 0) return null;

            int count = pool.Length;
            int last = lastPick[poolIndex];

            int first;
            if (count > 1 && last >= 0 && last < count)
            {
                // Random.Range(int, int) max is exclusive: r lands in
                // 0..count-2, then skipping over `last` makes the choice
                // uniform across the count-1 entries that are not `last`.
                int r = Random.Range(0, count - 1);
                first = r < last ? r : r + 1;
            }
            else
            {
                first = Random.Range(0, count);
            }

            for (int n = 0; n < count; n++)
            {
                int index = (first + n) % count;
                AudioClip candidate = pool[index];
                if (candidate == null) continue;
                if (index == last && count > 1) continue;
                lastPick[poolIndex] = index;
                return candidate;
            }

            // Only one non-null clip exists (it matched lastPick):
            // replay it rather than staying silent.
            for (int n = 0; n < pool.Length; n++)
            {
                if (pool[n] != null)
                {
                    lastPick[poolIndex] = n;
                    return pool[n];
                }
            }
            return null;
        }

        // Bucket the loaded clips once into the three tiers by name suffix
        // only — no hard-coded clip names, every bank clip lands in a tier,
        // the comedic Boing_* clips included (Phase 2: they live directly
        // in the Low/Mid/High Ouch pools, no separate bucket).
        private static void BuildVoiceTiers()
        {
            if (s_ouchClips == null) return;
            List<AudioClip>[] buckets = new List<AudioClip>[3];
            for (int t = 0; t < buckets.Length; t++)
            {
                buckets[t] = new List<AudioClip>();
            }
            foreach (AudioClip clip in s_ouchClips)
            {
                if (clip == null) continue;
                string name = clip.name;
                int t = name.EndsWith("_Low", System.StringComparison.Ordinal) ? 0
                      : name.EndsWith("_High", System.StringComparison.Ordinal) ? 2 : 1;
                buckets[t].Add(clip);
            }
            for (int t = 0; t < buckets.Length; t++)
            {
                s_tierClips[t] = buckets[t].ToArray();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            // Tunables revert to defaults here; SlapAudio.Awake re-applies
            // any serialized tuning after scene load.
            MinGapPerNpc = 0.12f;
            MaxYelpsPerWindow = 16;
            for (int i = 0; i < s_recentTimes.Length; i++)
            {
                s_recentTimes[i] = float.NegativeInfinity;
            }
            s_writeIndex = 0;
            for (int i = 0; i < s_gapTimes.Length; i++)
            {
                s_gapTimes[i] = float.NegativeInfinity;
            }
            s_gapWriteIndex = 0;
            s_ouchClips = null;
            s_ouchLoadAttempted = false;
            System.Array.Clear(s_tierClips, 0, s_tierClips.Length);
            s_tierLast[0] = s_tierLast[1] = s_tierLast[2] = -1;
        }
    }
}
