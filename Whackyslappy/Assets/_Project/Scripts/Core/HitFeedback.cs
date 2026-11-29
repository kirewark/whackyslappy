using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using WhackySlappy.Player;

namespace WhackySlappy.Core
{
    /// <summary>
    /// Hit feedback: camera kick (pitch/roll) and hit-stop.
    /// Design 3.7: ~1-2 degrees, recovers in 0.1 s.
    /// Hit-stop (default on, toggled with F1): requests timeScale 0.05 for
    /// ~0.05 s from TimeScaleController (the single timeScale owner), only
    /// for strong hits (strength >= m_hitStopMinStrength); weak hits get the
    /// kick without freezing time.
    /// Lives on the camera pivot. In LateUpdate it reads the controller's
    /// base pitch and adds a decaying kick offset on top, after the FPS
    /// controller has written its pose in Update, so the two never fight.
    /// </summary>
    public class HitFeedback : MonoBehaviour
    {
        /// <summary>
        /// Strength floor: even a zero-strength hit gets a visible kick,
        /// so weak hits never feel like dead inputs. Hit-stop is gated
        /// separately by m_hitStopMinStrength (weight pass A).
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
        [SerializeField] private float m_hitStopTimeScale = 0.05f;
        [SerializeField] private float m_hitStopDuration = 0.05f; // 0.04 -> 0.05 (weight pass A)

        /// <summary>Minimum hit strength that triggers hit-stop (weight pass
        /// A: freezes only punctuate strong hits; weak hits just kick the
        /// camera). Compared against the floored strength (MinStrength 0.25
        /// floor stays below this gate).</summary>
        [SerializeField] private float m_hitStopMinStrength = 0.6f;

        private FirstPersonController m_player;
        private float m_currentKickPitch;
        private float m_currentKickRoll;
        private float m_kickElapsed;
        private bool m_kickActive;

        private Coroutine m_hitStopCoroutine;

        /// <summary>
        /// Call this on every hit to trigger camera kick and hit-stop.
        /// Safe against overlapping calls: the kick accumulates, and a hit
        /// during hit-stop just restarts the freeze timer through
        /// TimeScaleController.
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

            // Hit-stop: a new strong hit restarts the timer. Stopping the
            // running coroutine skips its SetHitStop(false), but the restart
            // immediately re-requests the freeze, so the game never un-freezes
            // between hits. Weak hits (or F1-off) take the else branch and end
            // any freeze early rather than starting one.
            if (m_hitStopCoroutine != null)
            {
                StopCoroutine(m_hitStopCoroutine);
                m_hitStopCoroutine = null;
            }

            if (m_hitStopEnabled && strength >= m_hitStopMinStrength)
            {
                m_hitStopCoroutine = StartCoroutine(HitStopCoroutine());
            }
            else
            {
                TimeScaleController.SetHitStop(false);
            }
        }

        private IEnumerator HitStopCoroutine()
        {
            // The freeze goes through the single owner: request the slow
            // scale now; the owner resolves pause/hit-stop/normal on every
            // change. Time.fixedDeltaTime is left alone: physics just steps
            // less often instead of smaller.
            TimeScaleController.SetHitStop(true, m_hitStopTimeScale);

            // Wait in realtime: scaled time is nearly frozen, so a scaled
            // WaitForSeconds would take ~20x longer than intended.
            yield return new WaitForSecondsRealtime(m_hitStopDuration);

            m_hitStopCoroutine = null;
            TimeScaleController.SetHitStop(false);
        }

        private void OnDisable()
        {
            // Disabling stops the coroutine before its SetHitStop(false) can
            // run, so release the request here or the game stays slow-motion
            // forever. We never self-disable during hit-stop.
            TimeScaleController.SetHitStop(false);
        }

        private void OnDestroy()
        {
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
                    if (m_hitStopCoroutine != null)
                    {
                        StopCoroutine(m_hitStopCoroutine);
                        m_hitStopCoroutine = null;
                    }
                    TimeScaleController.SetHitStop(false);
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
    }
}
