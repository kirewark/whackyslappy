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
        // Clip index last played from each tier pool ([0] low, [1] mid,
        // [2] high). Only the bag refill guard reads it, so a fresh bag
        // never opens with a back-to-back repeat.
        private static readonly int[] s_tierLast = { -1, -1, -1 };
        // Shuffled-bag selection (replaces the old "uniform pick, skip
        // the last clip" picker): each tier owns a permutation of its
        // effective pool's non-null clip indices plus a cursor, so every
        // clip plays exactly once per bag before any can repeat. Bags
        // are built when the bank loads (EnsureLoaded) and refilled -
        // one int[] - only when the cursor runs out, never per yelp. A
        // tier with no clips of its own uses the whole bank, so its bag
        // is built from s_ouchClips. Same helper shape as
        // SlapAudio.RefillSlapBag.
        private static readonly int[][] s_tierBags = new int[3][];
        private static readonly int[] s_tierBagCursors = new int[3];

        // Phase 2: the bank's comedic Boing_* clips are plain members of
        // the regular Low/Mid/High Ouch tier pools (BuildVoiceTiers sorts
        // by name suffix only). No separate Boing bucket and no
        // Launch-strength bias — every clip in a tier, Boing_ or not,
        // plays from that tier's shuffled bag.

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
            int ouchClipIndex;
            int ouchPoolSize;
            AudioClip ouchClip = PickOuchClip(tier, out ouchClipIndex, out ouchPoolSize);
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
                // Chest height, not feet: the voice rides on the NPC's torso.
                bool played = SlapAudio.PlayClip(ouchClip, position, volume, ouchPitch, follow,
                    new Vector3(0f, 1.0f, 0f));
                // Only record yelps that actually sounded: requests
                // discarded at the 16-source voice cap must not reach
                // the ?audio=1 counter.
                if (played)
                {
                    SlapAudio.NoteOuchPlay((int)tier, ouchClipIndex, ouchPoolSize);
                }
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

        // Loads the SoundBank once (first call wins), buckets the clips
        // into the Low/Mid/High tier pools and builds each tier's bag.
        // Idempotent; also called from GetOuchTierCounts so the
        // ?audio=1 boot log can resolve the bank before any yelp.
        private static void EnsureLoaded()
        {
            if (s_ouchLoadAttempted) return;
            s_ouchLoadAttempted = true;
            SoundBank bank = SoundBank.Load();
            s_ouchClips = bank != null ? bank.Ouch : null;
            BuildVoiceTiers();
            BuildTierBags();
        }

        // Returns the next Ouch clip for this tier from the tier's
        // shuffled bag: the comedic Boing_* clips included, since
        // BuildVoiceTiers puts every bank clip into a tier by name
        // suffix. clipIndex and poolSize describe the clip inside the
        // effective pool (the tier's own clips, or the whole bank when
        // the tier is empty) so the ?audio=1 counter can record it.
        // Loads the bank lazily once; returns null when no clips are
        // available.
        private static AudioClip PickOuchClip(VoiceTier tier, out int clipIndex,
            out int poolSize)
        {
            EnsureLoaded();

            clipIndex = -1;
            poolSize = 0;
            int tierIndex = (int)tier;
            AudioClip[] clips = s_tierClips[tierIndex];
            if (clips == null || clips.Length == 0) clips = s_ouchClips;
            if (clips == null || clips.Length == 0) return null;

            int[] bag = s_tierBags[tierIndex];
            if (bag == null || s_tierBagCursors[tierIndex] >= bag.Length)
            {
                RefillTierBag(tierIndex, clips);
                bag = s_tierBags[tierIndex];
            }
            if (bag == null || s_tierBagCursors[tierIndex] >= bag.Length) return null;

            clipIndex = bag[s_tierBagCursors[tierIndex]++];
            s_tierLast[tierIndex] = clipIndex;
            poolSize = clips.Length;
            return clips[clipIndex];
        }

        // Builds each tier's bag from the pool that tier actually uses
        // (its own clips, or the whole bank when it has none), once the
        // bank is loaded.
        private static void BuildTierBags()
        {
            for (int t = 0; t < s_tierBags.Length; t++)
            {
                AudioClip[] clips = s_tierClips[t];
                if (clips == null || clips.Length == 0) clips = s_ouchClips;
                RefillTierBag(t, clips);
            }
        }

        // Refills tier `poolIndex`'s bag with a Fisher-Yates permutation
        // of the non-null clip indices of `clips` (null holes are
        // skipped). If the clip last played from this pool (s_tierLast)
        // lands in slot 0, it is swapped with a random other slot, so a
        // fresh bag never opens with a back-to-back repeat. One int[]
        // per refill. Same helper shape as SlapAudio.RefillSlapBag.
        private static void RefillTierBag(int poolIndex, AudioClip[] clips)
        {
            if (clips == null)
            {
                s_tierBags[poolIndex] = null;
                s_tierBagCursors[poolIndex] = 0;
                return;
            }

            int count = 0;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null) count++;
            }

            int[] bag = new int[count];
            int n = 0;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null) bag[n++] = i;
            }

            for (int i = bag.Length - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                int swap = bag[i];
                bag[i] = bag[j];
                bag[j] = swap;
            }

            int last = s_tierLast[poolIndex];
            if (bag.Length > 1 && bag[0] == last)
            {
                int j = Random.Range(1, bag.Length);
                int swap = bag[0];
                bag[0] = bag[j];
                bag[j] = swap;
            }

            s_tierBags[poolIndex] = bag;
            s_tierBagCursors[poolIndex] = 0;
        }

        // ?audio=1 boot stats (the only caller is SlapAudio's boot log):
        // forces the lazy SoundBank load and reports how many clips each
        // tier pool holds. Internal: same assembly, no public surface.
        internal static void GetOuchTierCounts(out int low, out int mid, out int high)
        {
            EnsureLoaded();
            low = s_tierClips[0] != null ? s_tierClips[0].Length : 0;
            mid = s_tierClips[1] != null ? s_tierClips[1].Length : 0;
            high = s_tierClips[2] != null ? s_tierClips[2].Length : 0;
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
            System.Array.Clear(s_tierBags, 0, s_tierBags.Length);
            s_tierBagCursors[0] = s_tierBagCursors[1] = s_tierBagCursors[2] = 0;
        }
    }
}
