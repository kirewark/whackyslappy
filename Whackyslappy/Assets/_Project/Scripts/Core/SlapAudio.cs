using System;
using System.Collections.Generic;
using UnityEngine;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Procedural sound kit. The slap is a short noise burst with fast
    /// exponential decay; each goofy cartoon sound (Sweep, Boing, Squeak,
    /// Honk, SlideWhistle, Whoosh) is a procedurally generated clip baked
    /// once on first use and cached. Slap plays randomly layer one of the
    /// silly sounds on top of the base hit, with a chance scaled by
    /// SillyPhysics.Silliness. Pitch is randomised per play, volume is
    /// scaled by impact strength.
    ///
    /// WebGL-safe: AudioClips are baked with AudioClip.Create + SetData
    /// (no onLoad callback, no threads, no asset files) and AudioSources
    /// are pooled to avoid per-hit GameObject allocations.
    ///
    /// Design 3.7 / Plan Phase C1, goofy kit in Pass-2 Phase 5.
    /// </summary>
    public class SlapAudio : MonoBehaviour
    {
        /// <summary>Which clip the static Play overloads bake and play.
        /// SweepWhoosh is not baked: it plays a real Sweep_Whoosh_* clip
        /// from the sound bank and falls back to the baked Whoosh when
        /// the bank holds no sweep clips.</summary>
        public enum SoundKind
        {
            Slap,
            Sweep,
            Boing,
            Squeak,
            Honk,
            SlideWhistle,
            Whoosh,
            SweepWhoosh,
        }

        [Header("Slap Sound Generation")]
        [SerializeField] private float m_decayTime = 0.06f;
        [SerializeField] private float m_minPitch = 0.8f;
        [SerializeField] private float m_maxPitch = 1.4f;

        [Header("Goofy Sound Kit (Pass-2 Phase 5)")]
        [SerializeField] private float m_sillyLayerChance = 0.6f;
        [SerializeField] private float m_sillyMinPitch = 0.6f;
        [SerializeField] private float m_sillyMaxPitch = 1.8f;
        [SerializeField] private float m_boingDuration = 0.5f;
        [SerializeField] private float m_squeakDuration = 0.12f;
        [SerializeField] private float m_honkDuration = 0.35f;
        [SerializeField] private float m_slideWhistleDuration = 0.5f;
        [SerializeField] private float m_whooshDuration = 0.3f;
        [SerializeField] private float m_sweepDuration = 0.35f;

        [Header("Real Slap Clips (SoundBank)")]
        // Optional Inspector overrides. When empty, Awake loads clips from
        // Resources via SoundBank.Load().
        [SerializeField] private AudioClip[] m_slapLightClips;
        [SerializeField] private AudioClip[] m_slapHardClips;
        [SerializeField] private bool m_sillyLayerWithRealClips = false;
        [SerializeField] private float m_realClipMinPitch = 0.92f;
        [SerializeField] private float m_realClipMaxPitch = 1.08f;
        [SerializeField] private float m_realClipVolumeFloor = 0.35f;

        [Header("Leg Sweep Whoosh (SoundBank)")]
        // Real Sweep_Whoosh_* clips for SoundKind.SweepWhoosh, played by
        // LegSweep. When empty, Awake pulls them from the sound bank and
        // keeps them out of the slap pools. Pitch varies per play.
        [SerializeField] private AudioClip[] m_sweepWhooshClips;
        [SerializeField] private float m_sweepWhooshMinPitch = 0.95f;
        [SerializeField] private float m_sweepWhooshMaxPitch = 1.08f;

        [Header("NPC Yelp Limiter (retunes NpcVoice)")]
        // Root cause 3: NpcVoice dropped ouches in pile-ons. NpcVoice is
        // a static helper and cannot show [SerializeField] fields, so
        // SlapAudio owns the tuning and copies these into NpcVoice's
        // statics in Awake. The gap is per-NPC (MinGapPerNpc); the
        // window cap is global and sized to the 16-source voice pool.
        [SerializeField] private int m_maxYelpsPerSecond = 16;
        [SerializeField] private float m_yelpMinGapSeconds = 0.12f;

        [Header("Spatial Rolloff")]
        // Unity defaults (min 1 / max 500) barely attenuate distant sounds.
        // maxDistance is also the hard-silence point of the custom curve.
        // Pulled in from 40 m: hits inside minDistance were at gain 1.0
        // with almost no panning, so voices did not sound individual.
        [SerializeField] private float m_minDistance = 1.5f;
        [SerializeField] private float m_maxDistance = 28f;

        // Static mirrors of the tuning fields: static Play cannot read
        // instance fields directly. Awake copies them from the component.
        private static float s_minPitch = 0.8f;
        private static float s_maxPitch = 1.4f;
        private static float s_decayTime = 0.06f;
        private static float s_sillyLayerChance = 0.6f;
        private static float s_sillyMinPitch = 0.6f;
        private static float s_sillyMaxPitch = 1.8f;
        private static float s_boingDuration = 0.5f;
        private static float s_squeakDuration = 0.12f;
        private static float s_honkDuration = 0.35f;
        private static float s_slideWhistleDuration = 0.5f;
        private static float s_whooshDuration = 0.3f;
        private static float s_sweepDuration = 0.35f;

        // Real slap clips from Inspector overrides or SoundBank.Load().
        // Null/empty means fall back to the procedural Slap clip.
        private static AudioClip[] s_slapLight;
        private static AudioClip[] s_slapHard;
        // Clip index last played from each pool ([0] light, [1] hard).
        // Only the bag refill guard reads it, so a fresh bag never
        // opens with a back-to-back repeat (same pattern as NpcVoice).
        private static readonly int[] s_slapLast = { -1, -1 };
        // Shuffled-bag selection (replaces the old "uniform pick, skip
        // the last clip" picker): each pool owns a permutation of its
        // non-null clip indices plus a cursor, so every clip plays
        // exactly once per bag before any can repeat. Bags are built
        // when the clip arrays are final (BuildSlapBags from Awake) and
        // refilled - one int[] - only when the cursor runs out, never
        // per hit.
        private static readonly int[][] s_slapBags = new int[2][];
        private static readonly int[] s_slapBagCursors = new int[2];
        private static bool s_sillyLayerWithRealClips;
        private static float s_realClipMinPitch = 0.92f;
        private static float s_realClipMaxPitch = 1.08f;
        private static float s_realClipVolumeFloor = 0.35f;
        // Sweep_Whoosh real clips (bank-resolved) and the index last
        // played, so a quick double sweep never repeats the same clip.
        private static AudioClip[] s_sweepWhooshClips;
        private static int s_sweepWhooshLast = -1;
        private static float s_sweepWhooshMinPitch = 0.95f;
        private static float s_sweepWhooshMaxPitch = 1.08f;
        private static float s_minDistance = 1.5f;
        private static float s_maxDistance = 28f;

        private const float TwoPi = 2f * Mathf.PI;

        // One clip slot per SoundKind, baked lazily on first use. The
        // SweepWhoosh slot stays null: that kind plays a real bank clip
        // instead (see PlaySweepWhoosh).
        private static readonly AudioClip[] s_clips = new AudioClip[(int)SoundKind.SweepWhoosh + 1];

        // Kinds eligible to layer on top of a slap hit.
        private static readonly SoundKind[] s_sillyKinds =
        {
            SoundKind.Boing,
            SoundKind.Squeak,
            SoundKind.Honk,
            SoundKind.SlideWhistle,
        };

        private static readonly List<AudioSource> s_sourcePool = new();

        // Hard cap on the pool: one live source per voice, so 16 covers
        // slaps plus yelps together. Past the cap GetPooledSource
        // returns null and the request is dropped - correct behaviour
        // at the limit.
        private const int MaxPooledSources = 16;

        // Sources tagged to follow a moving Transform (flung NPCs). Capped
        // at the pool size; entries are swap-removed when done, so the
        // LateUpdate sweep never allocates. followOffset lifts a voice to
        // the NPC's chest instead of leaving it at the root (feet).
        private struct FollowEntry
        {
            public AudioSource source;
            public Transform follow;
            public Vector3 followOffset;
        }
        private static readonly List<FollowEntry> s_followers = new();

        // Custom rolloff curve, built once in RolloffCurve() and shared by
        // every pooled source. It is a plain managed object, so unlike the
        // clips/pool sources it must be nulled here for re-tuned distances.
        private static AnimationCurve s_rolloffCurve;

#if UNITY_WEBGL && !UNITY_EDITOR
        // ?audiodebug=1 gate (same URL plumbing as FpsCounter), read once
        // when the first pooled source is configured.
        private static bool s_audioDebugRead;
        private static bool s_audioDebug;
#endif

        // ---- ?audio=1 clip-variety counter ------------------------------
        // Same URL plumbing as FpsCounter's ?fps=1 and the ?audiodebug=1
        // gate above (WebGL player only, read once in Awake, key matched
        // case-insensitively by GraphicsQuality.QueryValue). While on,
        // one console line every 5 s reports per pool - 0 slap light,
        // 1 slap hard, 2-4 ouch low/mid/high - the plays since the last
        // line, the total plays and the distinct clips used in the
        // window, plus one boot line with the SoundBank status and the
        // pool sizes. Nothing logs per hit and nothing at all when the
        // param is absent. The bookkeeping itself is plain statics so
        // NpcVoice can report through NoteOuchPlay without its own
        // #if guards; it costs one branch while off.
        private const int StatPoolCount = 5;
        private const float StatLogInterval = 5f;
        private static readonly string[] StatPoolNames =
        {
            "slapLight", "slapHard", "ouchLow", "ouchMid", "ouchHigh",
        };
        private static bool s_audioStatsRead;
        private static bool s_audioStatsEnabled;
        private static float s_audioStatTimer = StatLogInterval;
        private static readonly int[] s_statWindowPlays = new int[StatPoolCount];
        private static readonly int[] s_statTotalPlays = new int[StatPoolCount];
        private static readonly int[] s_statWindowDistinct = new int[StatPoolCount];
        private static readonly bool[][] s_statSeen = new bool[StatPoolCount][];

        // Clears cached Unity objects on every domain reload: pool sources
        // and baked clips are destroyed with the previous play session but
        // the statics survive, leaving missing-reference entries (same
        // discipline as SillyPhysics/NpcVoice).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            s_sourcePool.Clear();
            s_followers.Clear();
            s_rolloffCurve = null;
            s_slapLight = null;
            s_slapHard = null;
            s_sweepWhooshClips = null;
            s_sweepWhooshLast = -1;
            s_slapLast[0] = s_slapLast[1] = -1;
            s_slapBags[0] = s_slapBags[1] = null;
            s_slapBagCursors[0] = s_slapBagCursors[1] = 0;
            s_audioStatsRead = false;
            s_audioStatsEnabled = false;
            s_audioStatTimer = StatLogInterval;
            System.Array.Clear(s_statWindowPlays, 0, StatPoolCount);
            System.Array.Clear(s_statTotalPlays, 0, StatPoolCount);
            System.Array.Clear(s_statWindowDistinct, 0, StatPoolCount);
            System.Array.Clear(s_statSeen, 0, StatPoolCount);
            s_sillyLayerWithRealClips = false;
            for (int i = 0; i < s_clips.Length; i++)
            {
                s_clips[i] = null;
            }
        }

        // ---- ?audio=1 counter methods -----------------------------------

        // Records one real-clip play. Pool ids: 0 slap light, 1 slap
        // hard, 2-4 ouch low/mid/high. Costs a single branch while the
        // counter is off; the per-pool seen mask is allocated once on
        // the pool's first play, never per hit.
        private static void NoteStatPlay(int pool, int clipIndex, int poolSize)
        {
            if (!s_audioStatsEnabled) return;
            if (pool < 0 || pool >= StatPoolCount) return;

            s_statWindowPlays[pool]++;
            s_statTotalPlays[pool]++;

            bool[] seen = s_statSeen[pool];
            if (seen == null)
            {
                // First play ever from this pool: build the mask now.
                // No earlier play exists, so the window's distinct
                // count starts clean here.
                seen = new bool[Mathf.Max(1, poolSize)];
                s_statSeen[pool] = seen;
            }
            if (clipIndex >= 0 && clipIndex < seen.Length && !seen[clipIndex])
            {
                seen[clipIndex] = true;
                s_statWindowDistinct[pool]++;
            }
        }

        // NpcVoice entry point: records one ouch play. Tier 0/1/2 maps
        // to counter pools 2/3/4 (low/mid/high).
        internal static void NoteOuchPlay(int tier, int clipIndex, int poolSize)
        {
            NoteStatPlay(2 + tier, clipIndex, poolSize);
        }

        // The one 5 s line: per pool, the plays since the last line,
        // the total plays and the distinct clips used in the window.
        // With a shuffled bag, distinct equals the pool size once the
        // window holds at least that many plays - that equality is
        // what proves the fix. Resets the window afterwards.
        private static void LogAudioStats()
        {
            string line = "[Audio] 5s:";
            for (int i = 0; i < StatPoolCount; i++)
            {
                line += " " + StatPoolNames[i] + " +" + s_statWindowPlays[i]
                    + " (" + s_statTotalPlays[i] + " tot, "
                    + s_statWindowDistinct[i] + " distinct)";
                if (i < StatPoolCount - 1) line += " |";
            }
            Debug.Log(line);

            for (int i = 0; i < StatPoolCount; i++)
            {
                s_statWindowPlays[i] = 0;
                s_statWindowDistinct[i] = 0;
                if (s_statSeen[i] != null)
                {
                    System.Array.Clear(s_statSeen[i], 0, s_statSeen[i].Length);
                }
            }
        }

        // The one-time boot line: whether the SoundBank was found and
        // how many clips each pool holds. Called from Awake after
        // FillRealSlapClips; GetOuchTierCounts forces NpcVoice's lazy
        // bank load, so it can never fire before the bank is resolved.
        private static void LogAudioStatsBoot()
        {
            SoundBank bank = SoundBank.Load();
            int low;
            int mid;
            int high;
            NpcVoice.GetOuchTierCounts(out low, out mid, out high);
            Debug.Log("[Audio] boot: SoundBank " +
                (bank != null ? "found" : "MISSING") +
                " | slapLight=" + (s_slapLight != null ? s_slapLight.Length : 0) +
                " slapHard=" + (s_slapHard != null ? s_slapHard.Length : 0) +
                " ouchLow=" + low + " ouchMid=" + mid + " ouchHigh=" + high);
        }

        /// <summary>
        /// Play the slap sound at the given world position with volume
        /// scaled by impact strength. Prefers real clips from the
        /// SoundBank (hard set on strong hits, light set otherwise);
        /// falls back to the procedural Slap clip when none exist.
        /// With probability SillyPhysics.Silliness * m_sillyLayerChance,
        /// one random silly sound (Boing/Squeak/Honk/SlideWhistle) is
        /// layered on top at half volume - but only while the
        /// procedural kit is in use, unless m_sillyLayerWithRealClips.
        /// </summary>
        /// <param name="position">World-space position for spatial audio.</param>
        /// <param name="strength">Impact strength; 1.0 = normal volume.</param>
        public static void Play(Vector3 position, float strength)
        {
            PlaySlapClipOrFallback(position, strength);

            // The silly layer is off while real slap clips play, unless
            // m_sillyLayerWithRealClips opts back in.
            if (HasRealSlapClips() && !s_sillyLayerWithRealClips) return;

            // NpcVoice.Yelp stacks SlideWhistle on loud hits (strength
            // >= 0.7); skip our silly layer there so two silly sounds
            // never pile up on the same impact.
            if (strength < 0.7f)
            {
                float chance = Mathf.Clamp01(SillyPhysics.Silliness * s_sillyLayerChance);
                if (chance > 0f && Random.value < chance)
                {
                    SoundKind sillyKind = s_sillyKinds[Random.Range(0, s_sillyKinds.Length)];
                    Play(sillyKind, position, 0.5f * strength);
                }
            }
        }

        // Plays a real slap clip when one is available: strength >= 0.6
        // picks from the hard set, else the light set; an empty set falls
        // back to the other set, and only if both are empty do we use the
        // procedural Slap clip. No per-hit allocation: the pick walks the
        // pool's shuffled bag (s_slapBags), and a bag is refilled - one
        // int[] - only when the whole pool has been played.
        private static void PlaySlapClipOrFallback(Vector3 position, float strength)
        {
            bool hard = strength >= 0.6f;
            AudioClip[] primary = hard ? s_slapHard : s_slapLight;
            AudioClip[] backup = hard ? s_slapLight : s_slapHard;

            // Check availability before picking so a request dropped at
            // the voice cap below cannot consume a bag slot.
            if (!HasAnyClip(primary) && !HasAnyClip(backup))
            {
                Play(SoundKind.Slap, position, strength);
                return;
            }

            AudioSource source = GetPooledSource();
            if (source == null) return;

            int primarySlot = hard ? 1 : 0;
            AudioClip[] used = primary;
            int usedSlot = primarySlot;
            int usedIndex = PickSlapClipIndex(primary, primarySlot);
            if (usedIndex < 0)
            {
                used = backup;
                usedSlot = 1 - primarySlot;
                usedIndex = PickSlapClipIndex(backup, usedSlot);
            }
            if (usedIndex < 0)
            {
                // Both sets hold only null holes after all: stay on the
                // procedural clip (Play re-acquires the free source).
                Play(SoundKind.Slap, position, strength);
                return;
            }

            source.transform.position = position;
            source.clip = used[usedIndex];
            // Keep light hits audible via a volume floor.
            source.volume = Mathf.Max(strength, s_realClipVolumeFloor);
            source.pitch = Random.Range(s_realClipMinPitch, s_realClipMaxPitch);
            source.spatialBlend = 1f;
            source.Play();
            NoteStatPlay(usedSlot, usedIndex, used.Length);
        }

        // Takes the next clip index from this pool's shuffled bag,
        // refilling with a fresh Fisher-Yates permutation when the
        // cursor runs out. Returns -1 when the pool holds no playable
        // clips. The play path itself never allocates; only a refill
        // does, and refills happen once per pool size plays.
        private static int PickSlapClipIndex(AudioClip[] clips, int poolSlot)
        {
            if (clips == null || clips.Length == 0) return -1;

            int[] bag = s_slapBags[poolSlot];
            if (bag == null || s_slapBagCursors[poolSlot] >= bag.Length)
            {
                RefillSlapBag(poolSlot, clips);
                bag = s_slapBags[poolSlot];
            }
            if (bag == null || s_slapBagCursors[poolSlot] >= bag.Length) return -1;

            int index = bag[s_slapBagCursors[poolSlot]++];
            s_slapLast[poolSlot] = index;
            return index;
        }

        // Refills pool `poolSlot`'s bag with a Fisher-Yates permutation
        // of the non-null clip indices of `clips` (null holes are
        // skipped). If the clip last played from this pool (s_slapLast)
        // lands in slot 0, it is swapped with a random other slot, so a
        // fresh bag never opens with a back-to-back repeat. One int[]
        // per refill. Same helper shape as NpcVoice.RefillTierBag.
        private static void RefillSlapBag(int poolSlot, AudioClip[] clips)
        {
            if (clips == null)
            {
                s_slapBags[poolSlot] = null;
                s_slapBagCursors[poolSlot] = 0;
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

            int last = s_slapLast[poolSlot];
            if (bag.Length > 1 && bag[0] == last)
            {
                int j = Random.Range(1, bag.Length);
                int swap = bag[0];
                bag[0] = bag[j];
                bag[j] = swap;
            }

            s_slapBags[poolSlot] = bag;
            s_slapBagCursors[poolSlot] = 0;
        }

        // Builds both slap bags once the clip arrays are final (end of
        // Awake), so the play path only ever refills a dry bag.
        private static void BuildSlapBags()
        {
            RefillSlapBag(0, s_slapLight);
            RefillSlapBag(1, s_slapHard);
        }

        // Side-effect-free pool probe: it never touches the bag or
        // s_slapLast, so checking availability cannot skew selection.
        private static bool HasAnyClip(AudioClip[] clips)
        {
            if (clips == null) return false;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null) return true;
            }
            return false;
        }

        private static bool HasRealSlapClips()
        {
            return HasAnyClip(s_slapLight) || HasAnyClip(s_slapHard);
        }

        // Inspector overrides win when non-empty; otherwise fill from the
        // SoundBank asset in Resources (null-safe if it was never built).
        private void FillRealSlapClips()
        {
            if (m_slapLightClips != null && m_slapLightClips.Length > 0) s_slapLight = m_slapLightClips;
            if (m_slapHardClips != null && m_slapHardClips.Length > 0) s_slapHard = m_slapHardClips;

            if (s_slapLight == null || s_slapLight.Length == 0 ||
                s_slapHard == null || s_slapHard.Length == 0)
            {
                SoundBank bank = SoundBank.Load();
                if (bank == null) return;
                if ((s_slapLight == null || s_slapLight.Length == 0) &&
                    bank.SlapLight != null && bank.SlapLight.Length > 0)
                {
                    s_slapLight = bank.SlapLight;
                }
                if ((s_slapHard == null || s_slapHard.Length == 0) &&
                    bank.SlapHard != null && bank.SlapHard.Length > 0)
                {
                    s_slapHard = bank.SlapHard;
                }
            }
        }

        // Resolves the Sweep_Whoosh clips for SoundKind.SweepWhoosh.
        // The bank builder files every Audio/Slap clip into SlapLight,
        // so the sweep clips are pulled out of the resolved slap pools
        // here and cached on their own; without this a slap would
        // randomly play a whoosh. Inspector override wins when set.
        private void FillSweepWhooshClips()
        {
            if (m_sweepWhooshClips != null && m_sweepWhooshClips.Length > 0)
            {
                s_sweepWhooshClips = m_sweepWhooshClips;
                return;
            }

            List<AudioClip> sweeps = new List<AudioClip>();
            s_slapLight = SplitSweepClips(s_slapLight, sweeps);
            s_slapHard = SplitSweepClips(s_slapHard, sweeps);
            if (sweeps.Count > 0) s_sweepWhooshClips = sweeps.ToArray();
        }

        // Lazy bank load for Play calls that run before any SlapAudio
        // instance exists (same discipline as EnsureClipForKind). Never
        // mutates the bank asset; only copies matching clip references.
        private static void EnsureSweepWhooshClips()
        {
            if (s_sweepWhooshClips != null && s_sweepWhooshClips.Length > 0) return;

            SoundBank bank = SoundBank.Load();
            if (bank == null) return;

            List<AudioClip> sweeps = new List<AudioClip>();
            SplitSweepClips(bank.SlapLight, sweeps);
            SplitSweepClips(bank.SlapHard, sweeps);
            if (sweeps.Count > 0) s_sweepWhooshClips = sweeps.ToArray();
        }

        // Moves every clip whose name starts with Sweep_Whoosh out of
        // pool into sweepOut and returns the remaining clips. The name
        // prefix is stable: tools/gen_sweep_wav.py writes the files and
        // the bank builder keeps the names.
        private static AudioClip[] SplitSweepClips(AudioClip[] pool, List<AudioClip> sweepOut)
        {
            if (pool == null || pool.Length == 0) return pool;

            List<AudioClip> kept = new List<AudioClip>(pool.Length);
            for (int i = 0; i < pool.Length; i++)
            {
                AudioClip clip = pool[i];
                if (clip != null &&
                    clip.name.StartsWith("Sweep_Whoosh", StringComparison.Ordinal))
                {
                    sweepOut.Add(clip);
                }
                else
                {
                    kept.Add(clip);
                }
            }
            return kept.ToArray();
        }

        /// <summary>
        /// Play any kit sound at the given world position with pitch
        /// randomised per play and volume scaled by strength. The clip is
        /// generated once on first use of its kind and cached afterwards.
        /// </summary>
        /// <param name="kind">Which procedural sound to play.</param>
        /// <param name="position">World-space position for spatial audio.</param>
        /// <param name="strength">Volume strength; 1.0 = normal volume.</param>
        /// <param name="follow">Optional Transform whose position the
        /// sound tracks while playing (e.g. a flung NPC); null keeps the
        /// sound fixed at position.</param>
        /// <param name="followOffset">World-space offset added to the
        /// followed position each frame (e.g. chest height above the NPC
        /// root); only used while follow is set.</param>
        public static void Play(SoundKind kind, Vector3 position, float strength,
            Transform follow = null, Vector3 followOffset = default)
        {
            // SweepWhoosh plays a real bank clip, not a baked one.
            if (kind == SoundKind.SweepWhoosh)
            {
                PlaySweepWhoosh(position, strength, follow, followOffset);
                return;
            }

            EnsureClipForKind(kind);

            AudioClip clip = s_clips[(int)kind];
            if (clip == null) return;

            AudioSource source = GetPooledSource();
            if (source == null) return;

            float pitchMin = kind == SoundKind.Slap ? s_minPitch : s_sillyMinPitch;
            float pitchMax = kind == SoundKind.Slap ? s_maxPitch : s_sillyMaxPitch;

            source.transform.position = position;
            source.clip = clip;
            source.volume = strength;
            source.pitch = Random.Range(pitchMin, pitchMax);
            source.spatialBlend = 1f;
            source.Play();
            TrackFollow(source, follow, followOffset);
        }

        // Plays one of the real Sweep_Whoosh clips (bank-resolved, see
        // FillSweepWhooshClips) with pitch varied per play. Picks a
        // random clip and skips the one just played, so a quick double
        // sweep alternates. Falls back to the procedural Whoosh when
        // the bank holds no sweep clips, so the sweep is never silent.
        private static void PlaySweepWhoosh(Vector3 position, float strength,
            Transform follow, Vector3 followOffset)
        {
            EnsureSweepWhooshClips();
            AudioClip[] clips = s_sweepWhooshClips;
            if (clips == null || clips.Length == 0)
            {
                Play(SoundKind.Whoosh, position, strength, follow, followOffset);
                return;
            }

            int index = Random.Range(0, clips.Length);
            if (clips.Length > 1 && index == s_sweepWhooshLast)
            {
                // Uniform pick among the clips that are not the last one.
                index = (index + 1 + Random.Range(0, clips.Length - 1)) % clips.Length;
            }

            AudioClip clip = clips[index];
            if (clip == null)
            {
                Play(SoundKind.Whoosh, position, strength, follow, followOffset);
                return;
            }
            s_sweepWhooshLast = index;

            AudioSource source = GetPooledSource();
            if (source == null) return;

            source.transform.position = position;
            source.clip = clip;
            source.volume = strength;
            source.pitch = Random.Range(s_sweepWhooshMinPitch, s_sweepWhooshMaxPitch);
            source.spatialBlend = 1f;
            source.Play();
            TrackFollow(source, follow, followOffset);
        }

        /// <summary>
        /// Plays an arbitrary clip through the pooled source path, with
        /// the same position/spatial settings as the other Play
        /// overloads. Null-safe and allocation-free.
        /// </summary>
        /// <param name="clip">Clip to play; null does nothing.</param>
        /// <param name="position">World-space position for spatial audio.</param>
        /// <param name="volume">Linear volume for this play.</param>
        /// <param name="pitch">Playback pitch for this play.</param>
        /// <param name="follow">Optional Transform whose position the
        /// sound tracks while playing (e.g. a flung NPC); null keeps the
        /// sound fixed at position.</param>
        /// <param name="followOffset">World-space offset added to the
        /// followed position each frame (e.g. chest height above the NPC
        /// root); only used while follow is set.</param>
        /// <returns>true when the clip actually started; false when the
        /// request was dropped at the MaxPooledSources voice cap.</returns>
        public static bool PlayClip(AudioClip clip, Vector3 position, float volume,
            float pitch, Transform follow = null, Vector3 followOffset = default)
        {
            if (clip == null) return false;

            AudioSource source = GetPooledSource();
            if (source == null) return false;

            source.transform.position = position;
            source.clip = clip;
            source.volume = volume;
            source.pitch = pitch;
            source.spatialBlend = 1f;
            source.Play();
            TrackFollow(source, follow, followOffset);
            return true;
        }

        private static AudioSource GetPooledSource()
        {
            for (int i = 0; i < s_sourcePool.Count; i++)
            {
                var candidate = s_sourcePool[i];
                if (candidate == null) continue; // destroyed with a previous session
                if (!candidate.isPlaying) return candidate;
            }

            // At the cap there is no free source: drop the request
            // instead of growing the pool (16 live voices is the cap).
            if (s_sourcePool.Count >= MaxPooledSources) return null;

            var go = new GameObject("SlapAudioSource");
            go.hideFlags = HideFlags.HideAndDontSave;
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            ConfigureSource(src);
            s_sourcePool.Add(src);
            return src;
        }

        /// <summary>
        /// Diagnostics helper: how many pooled sources are currently
        /// playing, i.e. the live concurrent voice count up against the
        /// MaxPooledSources cap.
        /// </summary>
        public static int ConcurrentVoiceCount()
        {
            int count = 0;
            for (int i = 0; i < s_sourcePool.Count; i++)
            {
                AudioSource src = s_sourcePool[i];
                if (src != null && src.isPlaying) count++;
            }
            return count;
        }

        // One place that makes every pooled source spatial with real
        // distance rolloff. Unity's Logarithmic mode ignores maxDistance
        // and follows a gentle 1/d law (gain ~0.2 at ten times the min
        // distance), which with loud normalized clips plus volume floors
        // made near and far hits sound the same. Custom mode instead
        // applies a cached curve over the normalized axis, so distant
        // sounds reach hard silence at maxDistance. No doppler (moving
        // sources are hand-tracked), no stereo spread, spatializer off.
        // Called from both pool creation sites.
        private static void ConfigureSource(AudioSource src)
        {
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Custom;
            src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, RolloffCurve());
            src.minDistance = s_minDistance;
            src.maxDistance = s_maxDistance;
            src.dopplerLevel = 0f;
            src.spread = 0f;
            src.spatialize = false;
#if UNITY_WEBGL && !UNITY_EDITOR
            if (!s_audioDebugRead)
            {
                s_audioDebugRead = true;
                s_audioDebug = GraphicsQuality.QueryValue(
                    Application.absoluteURL, "audiodebug") == "1";
            }
            if (s_audioDebug)
                Debug.Log($"SlapAudio source: mode={src.rolloffMode}, " +
                    $"min={src.minDistance:F1}, max={src.maxDistance:F1}, " +
                    $"blend={src.spatialBlend:F1}, spread={src.spread:F1}, " +
                    $"spatialize={src.spatialize}, " +
                    $"voices={ConcurrentVoiceCount()}");
#endif
        }

        // Custom rolloff curve, built once from the tuned distances and
        // shared by every source. Unity evaluates Custom curves over the
        // normalized axis: time 0..1 maps 0..maxDistance metres, the value
        // is the volume gain. Flat until the min-distance knee (which
        // doubles as the reference radius and lands at ~0.05 with the
        // tuned 1.5/28 m defaults), then a steep falloff - 0.35 by 20%
        // and 0.12 by 45% of maxDistance - reaching silence exactly at
        // maxDistance. The old 0.45-at-0.18 curve was far too flat:
        // distant hits kept near-hit loudness. Zero tangents on every
        // key keep the spline from overshooting below 0 or above 1.
        private static AnimationCurve RolloffCurve()
        {
            if (s_rolloffCurve != null) return s_rolloffCurve;
            float knee = Mathf.Clamp(
                s_minDistance / Mathf.Max(0.01f, s_maxDistance), 0.001f, 0.17f);
            s_rolloffCurve = new AnimationCurve(
                new Keyframe(0.00f, 1.00f, 0.00f, 0.00f),
                new Keyframe(knee, 1.00f, 0.00f, 0.00f),
                new Keyframe(0.20f, 0.35f, 0.00f, 0.00f),
                new Keyframe(0.45f, 0.12f, 0.00f, 0.00f),
                new Keyframe(1.00f, 0.00f, 0.00f, 0.00f));
            return s_rolloffCurve;
        }

        // Register, update or clear the follow entry for a source.
        // follow == null clears a stale entry left on a recycled source.
        // The list never grows past the pool size, so this stays
        // allocation-free after warm-up; swap-remove keeps it O(1).
        private static void TrackFollow(AudioSource source, Transform follow,
            Vector3 followOffset = default)
        {
            for (int i = 0; i < s_followers.Count; i++)
            {
                if (s_followers[i].source != source) continue;
                if (follow == null)
                {
                    int last = s_followers.Count - 1;
                    s_followers[i] = s_followers[last];
                    s_followers.RemoveAt(last);
                }
                else
                {
                    // Struct in a List: mutate through a local, then
                    // write it back (indexer returns a copy).
                    FollowEntry entry = s_followers[i];
                    entry.follow = follow;
                    entry.followOffset = followOffset;
                    s_followers[i] = entry;
                }
                return;
            }
            if (follow != null && s_followers.Count < s_sourcePool.Count)
            {
                s_followers.Add(new FollowEntry
                {
                    source = source,
                    follow = follow,
                    followOffset = followOffset,
                });
            }
        }

        // Drag follow-tagged sources along with their target (a flung
        // NPC) and swap-remove entries whose clip finished or whose
        // source/target was destroyed.
        private void LateUpdate()
        {
            for (int i = s_followers.Count - 1; i >= 0; i--)
            {
                FollowEntry entry = s_followers[i];
                if (entry.source == null || entry.follow == null || !entry.source.isPlaying)
                {
                    int last = s_followers.Count - 1;
                    s_followers[i] = s_followers[last];
                    s_followers.RemoveAt(last);
                }
                else
                {
                    entry.source.transform.position =
                        entry.follow.position + entry.followOffset;
                }
            }

#if UNITY_WEBGL && !UNITY_EDITOR
            // ?audio=1: one counter line every 5 s, unscaled so hit-stop
            // never stretches the window. Nothing logs when the param
            // is absent.
            if (s_audioStatsEnabled)
            {
                s_audioStatTimer -= Time.unscaledDeltaTime;
                if (s_audioStatTimer <= 0f)
                {
                    s_audioStatTimer = StatLogInterval;
                    LogAudioStats();
                }
            }
#endif
        }

        private void Awake()
        {
            // Route serialized tuning through the static fields so Play
            // (static) honours them, including m_decayTime for the clip.
            s_minPitch = m_minPitch;
            s_maxPitch = m_maxPitch;
            s_decayTime = m_decayTime;
            s_sillyLayerChance = m_sillyLayerChance;
            s_sillyMinPitch = m_sillyMinPitch;
            s_sillyMaxPitch = m_sillyMaxPitch;
            s_boingDuration = m_boingDuration;
            s_squeakDuration = m_squeakDuration;
            s_honkDuration = m_honkDuration;
            s_slideWhistleDuration = m_slideWhistleDuration;
            s_whooshDuration = m_whooshDuration;
            s_sweepDuration = m_sweepDuration;
            s_realClipMinPitch = m_realClipMinPitch;
            s_realClipMaxPitch = m_realClipMaxPitch;
            s_realClipVolumeFloor = m_realClipVolumeFloor;
            s_sweepWhooshMinPitch = m_sweepWhooshMinPitch;
            s_sweepWhooshMaxPitch = m_sweepWhooshMaxPitch;
            s_minDistance = m_minDistance;
            s_maxDistance = m_maxDistance;
            s_sillyLayerWithRealClips = m_sillyLayerWithRealClips;
            NpcVoice.MinGapPerNpc = m_yelpMinGapSeconds;
            NpcVoice.MaxYelpsPerWindow = m_maxYelpsPerSecond;
            FillRealSlapClips();
            // Pull the Sweep_Whoosh clips out of the slap pools before
            // the no-repeat bags are built from them.
            FillSweepWhooshClips();
            BuildSlapBags();

#if UNITY_WEBGL && !UNITY_EDITOR
            // ?audio=1 variety counter (same URL plumbing as FpsCounter's
            // ?fps=1 and the ?audiodebug=1 gate): read once, then log
            // the boot line. FillRealSlapClips has resolved the slap
            // arrays and GetOuchTierCounts forces NpcVoice's lazy bank
            // load, so the boot log can never fire before the bank is
            // resolved.
            if (!s_audioStatsRead)
            {
                s_audioStatsRead = true;
                s_audioStatsEnabled = GraphicsQuality.QueryValue(
                    Application.absoluteURL, "audio") == "1";
                if (s_audioStatsEnabled)
                {
                    s_audioStatTimer = StatLogInterval;
                    LogAudioStatsBoot();
                }
            }
#endif

            EnsureAllClips();

            if (s_sourcePool.Count == 0)
            {
                for (int i = 0; i < 8; i++)
                {
                    var go = new GameObject("SlapAudioSource");
                    go.hideFlags = HideFlags.HideAndDontSave;
                    var src = go.AddComponent<AudioSource>();
                    src.playOnAwake = false;
                    ConfigureSource(src);
                    s_sourcePool.Add(src);
                }
            }
        }

        /// <summary>
        /// Low-pitched body thud for an NPC launched by a slap hitting
        /// the ground, and for an NPC swing impact. Root cause 2: these
        /// landings and strikes were silent. Reuses the procedural Slap
        /// kit clip pitched hard down (no new SoundBank entry) through
        /// the same pooled, fully-spatial source path as PlayClip.
        /// Impact sounds play at the impact point (rule 18).
        /// </summary>
        /// <param name="position">World-space impact point.</param>
        /// <param name="strength">Volume strength; 1.0 = full volume.</param>
        public static void PlayThud(Vector3 position, float strength)
        {
            EnsureClipForKind(SoundKind.Slap);

            AudioClip clip = s_clips[(int)SoundKind.Slap];
            if (clip == null) return;

            AudioSource source = GetPooledSource();
            if (source == null) return;

            source.transform.position = position;
            source.clip = clip;
            source.volume = strength;
            source.pitch = Random.Range(0.30f, 0.50f); // pitched-down thud
            source.spatialBlend = 1f;
            source.Play();
            TrackFollow(source, null);
        }

        // Bakes every kit clip once so the first slap does not hitch on
        // clip generation. EnsureClipForKind stays as the lazy fallback
        // for Play calls that run before any instance exists.
        private static void EnsureAllClips()
        {
            for (int i = 0; i <= (int)SoundKind.Whoosh; i++)
            {
                EnsureClipForKind((SoundKind)i);
            }
        }

        private static void EnsureClipForKind(SoundKind kind)
        {
            int slot = (int)kind;
            if (s_clips[slot] != null) return;

            switch (kind)
            {
                case SoundKind.Slap:
                    s_clips[slot] = BakeSlap(s_decayTime);
                    break;
                case SoundKind.Sweep:
                    s_clips[slot] = BakeNoiseSweep("Sweep", s_sweepDuration, 200f, 1200f);
                    break;
                case SoundKind.Boing:
                    s_clips[slot] = BakeBoing("Boing", s_boingDuration);
                    break;
                case SoundKind.Squeak:
                    s_clips[slot] = BakeSqueak("Squeak", s_squeakDuration);
                    break;
                case SoundKind.Honk:
                    s_clips[slot] = BakeHonk("Honk", s_honkDuration);
                    break;
                case SoundKind.SlideWhistle:
                    s_clips[slot] = BakeSlideWhistle("SlideWhistle", s_slideWhistleDuration);
                    break;
                case SoundKind.Whoosh:
                    s_clips[slot] = BakeNoiseSweep("Whoosh", s_whooshDuration, 300f, 1800f);
                    break;
            }
        }

        private static int SampleRate()
        {
            int sampleRate = AudioSettings.outputSampleRate;
            if (sampleRate <= 0) sampleRate = 44100;
            return sampleRate;
        }

        private static AudioClip Bake(string name, float[] samples, int sampleRate)
        {
            AudioClip clip = AudioClip.Create(name, samples.Length, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static void Normalize(float[] samples, float peakTarget)
        {
            float peak = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float magnitude = Mathf.Abs(samples[i]);
                if (magnitude > peak) peak = magnitude;
            }
            if (peak < 1e-5f) return;

            float gain = peakTarget / peak;
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] *= gain;
            }
        }

        // Original slap: white noise burst with fast exponential decay.
        private static AudioClip BakeSlap(float decayTime)
        {
            decayTime = Mathf.Max(0.01f, decayTime);
            int sampleRate = SampleRate();
            int lengthSamples = Mathf.CeilToInt(sampleRate * decayTime);

            var samples = new float[lengthSamples];
            for (int i = 0; i < lengthSamples; i++)
            {
                float t = (float)i / sampleRate;
                float decay = Mathf.Exp(-3.0f * t / decayTime);
                samples[i] = (Random.value * 2f - 1f) * decay;
            }

            return Bake("SlapPlaceholder", samples, sampleRate);
        }

        // Sine whose pitch drops then bounces back up, exponential decay.
        private static AudioClip BakeBoing(string name, float duration)
        {
            duration = Mathf.Max(0.01f, duration);
            int sampleRate = SampleRate();
            int lengthSamples = Mathf.CeilToInt(sampleRate * duration);

            var samples = new float[lengthSamples];
            float phase = 0f;
            for (int i = 0; i < lengthSamples; i++)
            {
                float t = (float)i / sampleRate;
                float p = t / duration;

                float pitchFactor = p < 0.35f
                    ? Mathf.Lerp(1f, 0.35f, p / 0.35f)
                    : Mathf.Lerp(0.35f, 0.8f, (p - 0.35f) / 0.65f);
                float freq = 420f * pitchFactor
                    * (1f + 0.15f * Mathf.Sin(TwoPi * 7f * t));

                phase += TwoPi * freq / sampleRate;
                float env = Mathf.Exp(-4f * p) * Mathf.Clamp01((1f - p) * 10f);
                samples[i] = Mathf.Sin(phase) * env;
            }

            Normalize(samples, 0.85f);
            return Bake(name, samples, sampleRate);
        }

        // Very short high sine with rising pitch.
        private static AudioClip BakeSqueak(string name, float duration)
        {
            duration = Mathf.Max(0.01f, duration);
            int sampleRate = SampleRate();
            int lengthSamples = Mathf.CeilToInt(sampleRate * duration);

            var samples = new float[lengthSamples];
            float phase = 0f;
            for (int i = 0; i < lengthSamples; i++)
            {
                float t = (float)i / sampleRate;
                float p = t / duration;

                float freq = Mathf.Lerp(1800f, 3200f, p);
                phase += TwoPi * freq / sampleRate;

                float attack = Mathf.Clamp01(t / 0.008f);
                float env = attack * Mathf.Exp(-5f * p) * Mathf.Clamp01((1f - p) * 10f);
                samples[i] = Mathf.Sin(phase) * env;
            }

            Normalize(samples, 0.8f);
            return Bake(name, samples, sampleRate);
        }

        // Two detuned oscillators around 220 Hz with a soft envelope.
        private static AudioClip BakeHonk(string name, float duration)
        {
            duration = Mathf.Max(0.01f, duration);
            int sampleRate = SampleRate();
            int lengthSamples = Mathf.CeilToInt(sampleRate * duration);

            var samples = new float[lengthSamples];
            float phaseA = 0f;
            float phaseB = 0f;
            for (int i = 0; i < lengthSamples; i++)
            {
                float t = (float)i / sampleRate;
                float p = t / duration;

                float vibrato = 1f + 0.04f * Mathf.Sin(TwoPi * 5.5f * t);
                phaseA += TwoPi * 220f * vibrato / sampleRate;
                phaseB += TwoPi * 227f * vibrato / sampleRate;

                float square = Mathf.Sin(phaseA) >= 0f ? 1f : -1f;
                float saw = 2f * (phaseB / TwoPi % 1f) - 1f;

                float env = t < 0.03f
                    ? t / 0.03f
                    : Mathf.Lerp(1f, 0.25f, (p - 0.03f) / 0.97f);
                samples[i] = 0.5f * (square + saw) * env;
            }

            Normalize(samples, 0.7f);
            return Bake(name, samples, sampleRate);
        }

        // Sine sweeping up through the kit's whistling range.
        private static AudioClip BakeSlideWhistle(string name, float duration)
        {
            duration = Mathf.Max(0.01f, duration);
            int sampleRate = SampleRate();
            int lengthSamples = Mathf.CeilToInt(sampleRate * duration);

            var samples = new float[lengthSamples];
            float phase = 0f;
            for (int i = 0; i < lengthSamples; i++)
            {
                float t = (float)i / sampleRate;
                float p = t / duration;

                float freq = Mathf.Lerp(400f, 1600f, p);
                phase += TwoPi * freq / sampleRate;

                float env = p < 0.08f
                    ? p / 0.08f
                    : Mathf.Lerp(1f, 0.2f, (p - 0.08f) / 0.92f);
                samples[i] = Mathf.Sin(phase) * env;
            }

            Normalize(samples, 0.8f);
            return Bake(name, samples, sampleRate);
        }

        // Noise through a one-pole low-pass whose cutoff sweeps from
        // startHz to endHz; fast attack, medium decay. Used by Sweep too.
        private static AudioClip BakeNoiseSweep(string name, float duration, float startHz, float endHz)
        {
            duration = Mathf.Max(0.01f, duration);
            int sampleRate = SampleRate();
            int lengthSamples = Mathf.CeilToInt(sampleRate * duration);

            var samples = new float[lengthSamples];
            float lpState = 0f;
            for (int i = 0; i < lengthSamples; i++)
            {
                float t = (float)i / sampleRate;
                float p = t / duration;

                float cutoff = startHz * Mathf.Pow(endHz / startHz, p);
                float alpha = 1f - Mathf.Exp(-TwoPi * cutoff / sampleRate);
                float noise = Random.value * 2f - 1f;
                lpState += alpha * (noise - lpState);

                float attack = Mathf.Clamp01(t / 0.02f);
                float env = attack * Mathf.Exp(-3.5f * p);
                samples[i] = lpState * env;
            }

            Normalize(samples, 0.9f);
            return Bake(name, samples, sampleRate);
        }
    }
}
