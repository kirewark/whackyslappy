using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using WhackySlappy.Player;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Hit feedback: camera kick (pitch/roll) and hit-stop.
    /// Design 3.7: ~1-2 degrees, recovers in 0.1 s.
    /// Hit-stop (default on, toggled with F1) is banded by hit strength so
    /// the strongest slaps hold much longer: strength >= m_staggerMinStrength
    /// staggers at m_staggerTimeScale for m_staggerDuration; strength >=
    /// m_launchMinStrength launches at m_launchTimeScale for m_launchDuration.
    /// The launch band also fires the cosmetic ImpactFrame shock frame.
    /// Weak hits get the kick without freezing time. All requests go through
    /// TimeScaleController (the single timeScale owner).
    /// Lives on the camera pivot. In LateUpdate it reads the controller's
    /// base pitch and adds a decaying kick offset on top, after the FPS
    /// controller has written its pose in Update, so the two never fight.
    /// </summary>
    public class HitFeedback : MonoBehaviour
    {
        /// <summary>
        /// Strength floor: even a zero-strength hit gets a visible kick,
        /// so weak hits never feel like dead inputs. Hit-stop is gated
        /// separately by the stagger/launch band floors below (the 0.25
        /// kick floor stays below every band floor).
        /// </summary>
        private const float MinStrength = 0.25f;

        [Header("Camera Kick")]
        [SerializeField] private float m_kickPitch = 1.5f;
        [SerializeField] private float m_kickRoll = 0.5f;
        [SerializeField] private float m_kickDuration = 0.1f;

        /// <summary>Cap per accumulated kick offset, in degrees, so
        /// overlapping hits cannot spin the view.</summary>
        [SerializeField] private float m_maxKick = 4f;

        [Header("Hit-Stop")]
        [SerializeField] private bool m_hitStopEnabled = true;

        // Banded hit-stop so the strongest slaps hold much longer. The pure
        // mapping lives in BuildPlan below; EditMode tests (HitStopPlanTests)
        // pin the band borders and the safety clamps.
        [SerializeField] private float m_staggerMinStrength = 0.60f;
        [SerializeField] private float m_staggerTimeScale = 0.05f;
        [SerializeField] private float m_staggerDuration = 0.06f;

        [SerializeField] private float m_launchMinStrength = 0.85f;
        [SerializeField] private float m_launchTimeScale = 0.02f;
        [SerializeField] private float m_launchDuration = 0.10f;

        private FirstPersonController m_player;
        private float m_currentKickPitch;
        private float m_currentKickRoll;
        private float m_kickElapsed;
        private bool m_kickActive;

        private Coroutine m_hitStopCoroutine;

        /// <summary>
        /// Call this on every hit to trigger camera kick and hit-stop.
        /// Safe against overlapping calls: the kick accumulates, and a hit
        /// during hit-stop releases the old request and restarts the freeze
        /// through TimeScaleController.
        /// </summary>
        public static void Trigger(float strength = 1f)
        {
            var instance = FindAnyObjectByType<HitFeedback>();
            if (instance == null) return;
            instance.TriggerLocally(strength);
        }

        private void Awake()
        {
            // HitFeedback sits on the camera pivot, a child of the player.
            m_player = GetComponentInParent<FirstPersonController>();
        }

        private void TriggerLocally(float strength)
        {
            // Re-enable in case anything disabled us mid-life; the bootstrap
            // now keeps us enabled from the start so F1 polling runs in Update.
            enabled = true;

            strength = Mathf.Max(strength, MinStrength);

            // Camera kick: accumulate into current offset (each hit adds more
            // shake), capped in magnitude by m_maxKick.
            m_currentKickPitch = Mathf.Clamp(m_currentKickPitch + m_kickPitch * strength, -m_maxKick, m_maxKick);
            m_currentKickRoll = Mathf.Clamp(m_currentKickRoll + m_kickRoll * strength, -m_maxKick, m_maxKick);
            m_kickElapsed = 0f;
            m_kickActive = true;

            // Hit-stop: cancel the running stop AND release its request
            // FIRST, so a cancelled coroutine can never leave the world in
            // slow motion. The band plan from BuildPlan then decides whether
            // to request a new (possibly longer) freeze; weak hits and F1-off
            // leave the released (normal/pause) scale in place.
            CancelHitStop();

            if (m_hitStopEnabled)
            {
                HitStopPlan plan = BuildPlan(strength);
                if (plan.Active)
                {
                    m_hitStopCoroutine = StartCoroutine(HitStopCoroutine(plan));
                }
            }

            // The strongest slaps get the shock frame; it is cosmetic and ImpactFrame restores itself.
            if (m_hitStopEnabled && Mathf.Clamp01(strength) >= m_launchMinStrength)
                ImpactFrame.Trigger();
        }

        /// <summary>
        /// Stops any running hit-stop coroutine and releases its timeScale
        /// request. Ordering rule: always release before re-requesting or
        /// returning, so no path can strand a slow-motion request.
        /// </summary>
        private void CancelHitStop()
        {
            if (m_hitStopCoroutine != null)
            {
                StopCoroutine(m_hitStopCoroutine);
                m_hitStopCoroutine = null;
            }
            TimeScaleController.SetHitStop(false);
        }

        private IEnumerator HitStopCoroutine(HitStopPlan plan)
        {
            // The freeze goes through the single owner: request the slow
            // scale now; the owner resolves pause/hit-stop/normal on every
            // change. Time.fixedDeltaTime is left alone: physics just steps
            // less often instead of smaller.
            TimeScaleController.SetHitStop(true, plan.TimeScale);

            // Measure the hold in unscaled realtime: Time.timeScale is
            // 0.02-0.05 during the stop, so any scaled timing would run
            // ~20-50x longer than intended. WaitForSecondsRealtime ignores
            // timeScale; recomputing the remaining time from
            // Time.unscaledTime each loop also self-corrects a short wake.
            float deadline = Time.unscaledTime + plan.Duration;
            while (Time.unscaledTime < deadline)
            {
                yield return new WaitForSecondsRealtime(deadline - Time.unscaledTime);
            }

            m_hitStopCoroutine = null;
            TimeScaleController.SetHitStop(false);
        }

        private void OnDisable()
        {
            // Disabling stops the coroutine before its SetHitStop(false) can
            // run, so release the request here or the game stays slow-motion
            // forever. We never self-disable during hit-stop.
            CancelHitStop();
        }

        private void OnDestroy()
        {
            // Belt and braces: a destroyed host must never strand the request.
            m_hitStopCoroutine = null;
            TimeScaleController.SetHitStop(false);
        }

        private void Update()
        {
            // Toggle hit-stop at runtime with F1 (Input System only:
            // legacy UnityEngine.Input throws in this project).
            if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame)
            {
                m_hitStopEnabled = !m_hitStopEnabled;
                if (!m_hitStopEnabled)
                {
                    // Turning hit-stop off mid-freeze: cancel the coroutine
                    // and release the request so the world returns to normal.
                    CancelHitStop();
                }
            }
        }

        private void LateUpdate()
        {
            if (!m_kickActive) return;

            m_kickElapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(m_kickElapsed / m_kickDuration);
            float decay = 1f - t * t; // quadratic ease-out

            // Kick is an offset on top of the controller's own pitch, so the
            // base view is never snapped to 0 and the controller's next Update
            // simply rewrites the pitch underneath our offset in LateUpdate.
            float basePitch = m_player != null ? m_player.Pitch : 0f;
            transform.localEulerAngles = new Vector3(
                basePitch + m_currentKickPitch * decay,
                0f,
                m_currentKickRoll * decay
            );

            if (t >= 1f)
            {
                // Kick finished: hand the pivot back to the plain look pose.
                m_kickActive = false;
                m_currentKickPitch = 0f;
                m_currentKickRoll = 0f;
                transform.localEulerAngles = new Vector3(basePitch, 0f, 0f);
            }
        }

        /// <summary>
        /// The band a hit falls into for hit-stop: which timeScale to
        /// request and for how long. An inactive plan is (false, 1, 0).
        /// </summary>
        public readonly struct HitStopPlan
        {
            public readonly bool Active;
            public readonly float TimeScale;
            public readonly float Duration;

            public HitStopPlan(bool active, float timeScale, float duration)
            {
                Active = active;
                TimeScale = timeScale;
                Duration = duration;
            }
        }

        /// <summary>
        /// Pure strength-band mapping (only Mathf, no scene or Unity state,
        /// so EditMode tests can pin the borders against any tuning values):
        /// strength clamps to 0..1 and launchMin is raised to at least
        /// staggerMin; strength >= launchMin takes the launch band; strength
        /// >= staggerMin the stagger band; weak hits are inactive. Every
        /// timeScale clamps to 0..1 and every duration to 0..0.25 s, so no
        /// tuning value can freeze the world permanently.
        /// </summary>
        public static HitStopPlan BuildPlan(
            float strength,
            float staggerMin, float launchMin,
            float staggerScale, float staggerDur,
            float launchScale, float launchDur)
        {
            strength = Mathf.Clamp01(strength);
            launchMin = Mathf.Max(launchMin, staggerMin);
            staggerScale = Mathf.Clamp01(staggerScale);
            launchScale = Mathf.Clamp01(launchScale);
            staggerDur = Mathf.Clamp(staggerDur, 0f, 0.25f);
            launchDur = Mathf.Clamp(launchDur, 0f, 0.25f);

            if (strength >= launchMin)
            {
                return new HitStopPlan(true, launchScale, launchDur);
            }
            if (strength >= staggerMin)
            {
                return new HitStopPlan(true, staggerScale, staggerDur);
            }
            return new HitStopPlan(false, 1f, 0f);
        }

        /// <summary>Instance helper: BuildPlan with this component's tuned
        /// band fields.</summary>
        public HitStopPlan BuildPlan(float strength)
        {
            return BuildPlan(strength,
                m_staggerMinStrength, m_launchMinStrength,
                m_staggerTimeScale, m_staggerDuration,
                m_launchTimeScale, m_launchDuration);
        }
    }
}
