using System.Collections.Generic;
using UnityEngine;
using WhackySlappy.Core;
using WhackySlappy.Slap;

namespace WhackySlappy.NPC
{
    /// <summary>
    /// Controls a single goofy NPC: body + head, wandering, tumbling,
    /// self-righting, despawn and respawn. Implements ISlappable.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class NpcController : MonoBehaviour, ISlappable
    {
        // -------------------------------------------------------------------------
        // Tuning (Design.md §4.3, §4.4)
        // -------------------------------------------------------------------------

        /// <summary>Horizontal walking pace used by the wander steering
        /// (m/s). Velocity steering only ever drives up to this speed, so a
        /// knockback impulse above it is never speed-capped back down.</summary>
        [SerializeField] private float m_wanderSpeed = 1.6f;

        /// <summary>Horizontal-velocity acceleration (m/s^2) the wander
        /// steering applies toward the desired velocity (NpcWander.
        /// SteerHorizontal max step per fixed tick is this times the fixed
        /// timestep). Replace the old 5 N wander push, which friction and
        /// damping swamped at mass 1.5.</summary>
        [SerializeField] private float m_wanderAccel = 8f;

        /// <summary>Idle pause (s) after reaching a wander target, before
        /// starting to walk to the next one. Range endpoints.</summary>
        [SerializeField] private float m_idlePauseMin = 0.5f;
        [SerializeField] private float m_idlePauseMax = 2.5f;

        /// <summary>Distance (m) to the wander target counted as arrived.</summary>
        [SerializeField] private float m_wanderArriveDistance = 0.8f;

        /// <summary>Minimum horizontal distance (m) from the current
        /// position a fresh wander target must be, so the NPC never picks a
        /// point it is already standing on.</summary>
        [SerializeField] private float m_wanderMinTargetDistance = 3f;

        /// <summary>Horizontal speed (m/s) under which the NPC counts as
        /// blocked while it should be walking (wedged against a prop).</summary>
        [SerializeField] private float m_stuckSpeed = 0.2f;

        /// <summary>How long (s) the NPC must stay below m_stuckSpeed while
        /// walking before it gives up on the target and picks a new one.
        /// m_stuckBrakeTime is the short standstill after that.</summary>
        [SerializeField] private float m_stuckTime = 1f;
        [SerializeField] private float m_stuckBrakeTime = 0.3f;

        /// <summary>Phase 5b aggro chase. The NPC locks onto the player
        /// when the horizontal distance drops to m_aggroEnterRadius and
        /// stays locked until it exceeds m_aggroExitRadius (hysteresis
        /// lives in NpcAggro.Evaluate). m_chaseSpeed replaces the wander
        /// pace while locked, and m_attackRange is the stopping distance:
        /// the NPC brakes to a standstill there and keeps facing the
        /// player. Nothing here pushes or damages the player (strikes are
        /// a later phase); chase only runs inside State.Wander.</summary>
        [SerializeField] private float m_aggroEnterRadius = 14f;
        [SerializeField] private float m_aggroExitRadius = 19f;
        [SerializeField] private float m_chaseSpeed = 3.3f;
        [SerializeField] private float m_attackRange = 1.6f;

        /// <summary>Pass B: brain tuning (aggro radii, speeds, ring shape)
        /// for the NpcBrain decision layer. The serialized aggro fields
        /// above mirror its enter/exit radii and chase speed.</summary>
        [SerializeField] private NpcBrainConfig m_brain = new();

        /// <summary>Chase brake lead: the chase stop decision fires at
        /// m_attackRange + clamp(horizontal speed * m_brakeLeadTime,
        /// 0, m_brakeLeadMax), so the low-friction foot's momentum
        /// settles the standstill near m_attackRange (which stays the
        /// semantic strike range for TickStrike).</summary>
        [SerializeField] private float m_brakeLeadTime = 0.25f;
        [SerializeField] private float m_brakeLeadMax = 0.8f;

        /// <summary>Phase 6 strike telegraph angular accelerations
        /// (rad/s^2, AddTorque with ForceMode.Acceleration — mass
        /// independent) on both right arm ragdoll limbs (forearm at half
        /// strength): Windup raises them forward/up about the joint swing
        /// axis (limb-local right; negative pitches the hanging limb
        /// forward, toward the faced player), scaled by phase progress
        /// floored at 0.4 so the lift starts at once; Swing snaps them
        /// back down. Nothing reaches the player: no forces on it, no
        /// collider changes, no damage — the strike is telegraph only.</summary>
        [SerializeField] private float m_strikeRaiseAccel = 60f;
        [SerializeField] private float m_strikeSwingAccel = 120f;

        /// <summary>Max yaw rate (deg/s) the facing controller turns the
        /// NPC toward its travel direction, and the P gain (1/s) turning
        /// the yaw error into that rate.</summary>
        [SerializeField] private float m_turnSpeedDeg = 360f;
        [SerializeField] private float m_turnProportional = 4f;

        /// <summary>Self-righting angular-velocity damping in Wander state.</summary>
        [SerializeField] private float m_uprightDampingWander = 2.0f;

        /// <summary>Self-righting angular-velocity damping in GettingUp state.</summary>
        [SerializeField] private float m_uprightDampingGettingUp = 3.0f;

        /// <summary>Speed threshold (m/s) considered "settled" for state transitions.</summary>
        [SerializeField] private float m_settleSpeed = 0.5f;

        /// <summary>Time (s) the NPC must stay below settleSpeed before GettingUp.</summary>
        [SerializeField] private float m_settleTime = 0.4f;

        /// <summary>Safety cap (s) on time spent in Tumbling. A slowly rocking
        /// NPC can keep its speed just above settleSpeed forever, so the
        /// settle timer never fills and the NPC lies on the ground (Tumbling
        /// applies no righting torque). Past this long the GettingUp
        /// transition is forced. Never cuts the sweep knockdown window short.</summary>
        [SerializeField] private float m_maxTumbleTime = 3.5f;

        /// <summary>Cooldown (s) after a hit during which the NPC ignores new hits.</summary>
        [SerializeField] private float m_hitCooldown = 0.1f;

        /// <summary>Short cooldown (s) after a leg sweep, separate from the
        /// slap hit-cooldown so one sweep does not re-trip every physics tick
        /// while leaving the NPC still slap-able.</summary>
        [SerializeField] private float m_sweepCooldown = 0.3f;

        /// <summary>Weight pass B: fraction of the slap impulse re-applied
        /// to EVERY limb rigidbody on an accepted hit (limb flail), plus
        /// the random tangential fraction added per limb so limbs do not
        /// flail in lockstep. Both are Impulse-mode kg·m/s fractions of
        /// the root impulse; 0 disables each.</summary>
        [SerializeField] private float m_limbHitFraction = 0.12f;
        [SerializeField] private float m_limbTangentialFraction = 0.03f;

        /// <summary>Weight pass B: topple spin (Impulse-mode angular
        /// impulse) kicked onto the root about the horizontal axis
        /// perpendicular to the slap direction, scaled by hit.Strength
        /// (0..1). Impulse torque on the mass-1.5 root; 0 disables.</summary>
        [SerializeField] private float m_hitSpinTorque = 1.2f;

        /// <summary>Weight pass B: one-time downward impulse (kg·m/s) on
        /// the root at Die() so a standing corpse folds down into its
        /// ragdoll instead of coasting upright on the kill momentum.</summary>
        [SerializeField] private float m_deathSlumpImpulse = 1.5f;

        /// <summary>Kill height (y) below which the NPC despawns.</summary>
        [SerializeField] private float m_killHeight = -10.0f;

        /// <summary>Platform half-size for wander bounds (m). Reads the
        /// shared GameBootstrap arena constant.</summary>
        [SerializeField] private float m_platformHalfSize = GameBootstrap.FloorHalf;

        /// <summary>Margin (m) from platform edge for safe wander points.
        /// 3 m keeps the target limit (±17 m) clear of the fence line at
        /// 19.4 m even when the prop-rejection probe bulges past it.</summary>
        [SerializeField] private float m_wanderMargin = 3f;

        /// <summary>Color for the head mesh (randomized on spawn).</summary>
        [SerializeField] private Color m_headColor = Color.cyan;

        // -------------------------------------------------------------------------
        // Balance tuning (Plan A1, A3)
        // -------------------------------------------------------------------------

        /// <summary>Offset of the rigidbody's center of mass above the feet (m).
        /// Lower values keep the NPC bottom-heavy so it rights itself like a
        /// inflatable punching clown.</summary>
        [SerializeField] private float m_centerOfMassOffset = 0.3f;

        /// <summary>Angle (degrees) between the NPC's up and world up at which
        /// Wander treats the NPC as fallen and switches to Tumbling.</summary>
        [SerializeField] private float m_tiltedThreshold = 45f;

        /// <summary>Base self-righting torque multiplier (wider range 25-40 for
        /// stronger upright recovery in both Wander and GettingUp).</summary>
        [SerializeField] private float m_uprightStrength = 30f;

        // -------------------------------------------------------------------------
        // Sweep reaction tuning
        // -------------------------------------------------------------------------

        /// <summary>Topple torque added about the horizontal axis perpendicular
        /// to the sweep tangent when this NPC is hit by a leg sweep. Strong
        /// enough to pitch the body past 90 degrees so it lies flat over
        /// rather than just wobbling.</summary>
        [SerializeField] private float m_sweepTorque = 18f;

        /// <summary>Upward velocity (m/s) a sweep hit is clamped to, so a
        /// tripped NPC slides and falls instead of being launched far.</summary>
        [SerializeField] private float m_maxSweepUpVelocity = 3f;

        /// <summary>Duration (s) after a sweep hit during which the NPC is
        /// held down: self-righting is off (the NPC stays in Tumbling, which
        /// is pure physics) and the GettingUp transition is blocked, so the
        /// knocked-over body stays on the ground briefly. A second sweep
        /// simply refreshes this window.</summary>
        [SerializeField] private float m_knockdownTime = 1.6f;

        // -------------------------------------------------------------------------
        // Weight pass A (owner feedback: "floaty"). Global gravity lives in
        // ProjectSettings (-9.81) and must not be changed, so weight is added
        // per body: extra downward force while airborne and stronger angular
        // damping while tumbling.
        // -------------------------------------------------------------------------

        /// <summary>Effective gravity multiplier while Tumbling: an extra
        /// (multiplier - 1) x gravity of downward force is added every
        /// physics tick so falls land sooner and read heavier (1 = normal
        /// gravity). Skipped while the silly hang counter-force is active so
        /// the hang window still reads as impact hang. New in weight pass A;
        /// no old value (there was no tumble gravity boost before).</summary>
        [SerializeField] private float m_tumbleGravityMultiplier = 1.7f;

        // Hit-location zones (feedback A, see ApplyHitHeightReaction) and
        // upward-launch gravity grace in physics seconds (feedback B).
        [SerializeField] private float m_npcHeight = 1.7f;    // feet to head-top
        [SerializeField] private float m_headHitHeight = 0.78f;  // head zone floor
        [SerializeField] private float m_lowHitHeight = 0.35f;   // trip zone ceiling
        // Root-spin fallback torque: m_headHitTorque is tuned for the
        // heavy root (~2.1 kg); m_headWhiplashTorque is tuned for the
        // light 0.5 kg physics head rigidbody (see m_headMass).
        [SerializeField] private float m_headHitTorque = 2.5f;   // whiplash, x strength (root fallback)
        [SerializeField] private float m_headWhiplashTorque = 0.1f; // whiplash on head rb (tuned for 0.5 kg head)
        [SerializeField] private float m_headHitKick = 0.3f;     // x impulse, limbs+root
        [SerializeField] private float m_lowHitFootKick = 0.5f;  // x impulse, at feet
        [SerializeField] private float m_lowHitTopple = 1.8f;    // topple, x strength
        [SerializeField] private float m_launchGravityGraceTime = 0.35f; // physics seconds

        /// <summary>Mass (kg) of the physics head: the head child gets its
        /// own Rigidbody jointed to the root at the neck point
        /// (NpcBodyBuilder.AddHeadPhysics, swing 35 deg / twist 25 deg).
        /// Kept light (0.5 vs root ~2.1) so the neck joint, the root
        /// support capsule and the low centre of mass still hold the
        /// standing height: the head's weight rides the joint into the
        /// root, which the floor support already carries.</summary>
        [SerializeField] private float m_headMass = 0.5f;

        /// <summary>Multiplier applied to the root rigidbody mass at Awake
        /// (base 1.5, so 2.1 at this default). A heavier NPC keeps more of
        /// its own inertia while WeightyHit trims the effective launch
        /// impulse, which is what makes hits read as heavy. Limb
        /// rigidbodies (NpcBodyBuilder: arms 0.15, legs 0.25) are left
        /// unchanged, so raising the root from 1.5 to 2.1 CHANGES the
        /// limb-to-root mass ratio (e.g. leg 0.25 vs root 1.5 -> 2.1):
        /// the limbs end up relatively lighter and flail more freely
        /// against the heavier root.</summary>
        [SerializeField] private float m_npcMassScale = 1.4f;

        /// <summary>Angular damping used at spawn and in every non-Tumbling
        /// state (0.5f, the old value kept as a field so the Tumbling raise
        /// below can restore it on state change). Linear damping (0.1f) is
        /// untouched.</summary>
        [SerializeField] private float m_spawnAngularDamping = 0.5f;

        /// <summary>Angular damping while Tumbling (raised from 0.5f to 0.9f
        /// in weight pass A) so flung bodies stop windmilling and settle.</summary>
        [SerializeField] private float m_tumblingAngularDamping = 0.9f;

        // -------------------------------------------------------------------------
        // Silly physics (Pass 2, Phase 4). All lerp endpoints for the feel
        // multipliers live in SillyPhysics; these are NPC-local values.
        // -------------------------------------------------------------------------

        /// <summary>Extra angular-velocity headroom granted per unit of
        /// SillyPhysics.SpinTorque, so wild launch spin is not capped away.</summary>
        private const float kSpinAngularVelocityBonus = 2f;

        /// <summary>Duration (s) of one squash-and-stretch pulse. Fixed feel
        /// constant (not silliness-scaled), as specced.</summary>
        private const float kSquashDuration = 0.25f;

        // -------------------------------------------------------------------------
        // Body proportions (NpcController.Create and NpcBodyBuilder must agree)
        // -------------------------------------------------------------------------

        /// <summary>Distance (m) from the root pivot down to the foot level.
        /// The jointed legs reach this far below the pivot; the torso sits
        /// above it, from hip level (y = 0) to the neck (y = 0.9). Raising
        /// the pivot by exactly this height snaps the feet to the ground on
        /// spawn.</summary>
        private const float kFeetBelowRoot = 0.8f;

        /// <summary>Radius (m) of the invisible support capsule: exactly
        /// the old full-height torso collider's radius (primitive capsule
        /// radius 0.5 scaled by the old 0.7 x/z).</summary>
        private const float kSupportRadius = 0.35f;

        /// <summary>Height (m) of the invisible support capsule: exactly
        /// the old torso collider's world height (2 m primitive scaled
        /// 0.8 tall), centred on the pivot, so its bottom sits at foot
        /// level and the standing root y stays kFeetBelowRoot.</summary>
        private const float kSupportHeight = 2f * kFeetBelowRoot;

        // -------------------------------------------------------------------------
        // Internal state
        // -------------------------------------------------------------------------

        private enum State
        {
            Wander,
            Tumbling,
            GettingUp,
            // Death: the body stays down as a passive ragdoll. Wander
            // forces, self-righting torque and the GettingUp transition
            // are all skipped; only gravity and collisions keep acting.
            Dead
        }

        private State m_state = State.Wander;
        private Rigidbody m_rb;
        private NpcSpawner m_spawner;
        private float m_settleTimer = 0f;
        // Counts up while in Tumbling; forces GettingUp past m_maxTumbleTime.
        private float m_tumbleTimer = 0f;
        private float m_hitCooldownTimer = 0f;
        private float m_sweepCooldownTimer = 0f;
        // Knockdown window: > 0 while a swept NPC must stay on the ground
        // (self-righting suppressed, GettingUp transition blocked).
        private float m_knockdownTimer = 0f;
        private Vector3 m_wanderTarget = Vector3.zero;
        // Phase 5a wander steering state: > 0 while pausing at an arrival,
        // accumulates while walking below m_stuckSpeed, false once a valid
        // target exists. All reset by ResetToWander and state transitions.
        private bool m_hasWanderTarget = false;
        private float m_idleTimer = 0f;
        private float m_stuckTimer = 0f;
        private bool m_isWalking = false;

        // Phase 5b: aggro lock (hysteresis in NpcAggro.Evaluate) plus
        // the obstacle-detour hold timer for the chase steering.
        private bool m_aggro;
        private float m_avoidTimer;
        private float m_avoidSign;

        // Pass B: the brain decision layer (NpcBrain) plus its inputs. The
        // squad id comes from NpcSquad.Register in OnEnable; neighbour
        // positions are gathered into the reused buffer every chase tick
        // (no per-tick allocations).
        private NpcBrain m_brainAi;
        private int m_squadId = -1;
        private readonly List<Vector3> m_neighbourPositions = new();

        // Live NPCs for squad separation: NpcSquad tracks ids only (no
        // positions), so the controller keeps the instances. Same
        // OnEnable/OnDisable pair as the NpcSquad registration.
        private static readonly List<NpcController> s_liveNpcs = new();

        // Phase 6: pure strike timing machine (NpcStrike, no Unity deps).
        // Ticked in UpdateWander's FixedUpdate path while aggro; Reset
        // whenever the NPC is not chasing or not in State.Wander.
        private NpcStrike m_strike = new NpcStrike();
        // Lazily cached Rigidbody of the limb NpcBodyBuilder names
        // "Arm_R_Upper" (jointed ragdoll child of the NPC root).
        private Rigidbody m_rightUpperArmRb;
        private Rigidbody m_rightLowerArmRb;

        // Weight pass B: one-time (lazy) cache of every non-root Rigidbody
        // under this NPC — the 8 jointed limb bodies from
        // NpcBodyBuilder.AddLimbs plus the physics head's own Rigidbody
        // (NpcBodyBuilder.AddHeadPhysics). Built once at the first
        // accepted hit or death, reused by every later hit, so the per-hit
        // flail loop never allocates. Spawner recycling reuses the same
        // GameObject and limbs, so the cache stays valid across
        // ResetToWander.
        private Rigidbody[] m_limbRbs;
        private bool m_limbCacheBuilt;

        // Physics head: the head child's Rigidbody, jointed to the root at
        // the neck by a CharacterJoint (set in Create(); hand-placed or
        // prefab NPCs without one leave it null, and whiplash then falls
        // back to the root). Its build-time local pose is captured for
        // spawner recycling, which must not inherit whiplash velocity or
        // a wound-up neck pose.
        private Rigidbody m_headRb;
        private Vector3 m_headHomeLocalPosition;
        private Quaternion m_headHomeLocalRotation;

        /// <summary>Angle (deg) the chase heading swings around a blocked
        /// forward prop raycast and how long the detour holds; the probe
        /// mirrors the wander prop ray (0.5 m up, Environment layer,
        /// 1 m ahead).</summary>
        private const float kAvoidAngleDeg = 60f;
        private const float kAvoidDuration = 0.5f;
        private const float kAvoidProbeDistance = 1f;

        // World distance from the root pivot down to the feet. The jointed
        // legs, NOT the torso capsule, reach the floor in the current body
        // proportions; sweep impulses push exactly there.
        private float m_feetHalfHeight = kFeetBelowRoot;

        // The NPC's own torso capsule, built by Create(). Once
        // NpcBodyBuilder.AddLimbs runs, every capsule collider under the
        // root belongs to a limb rigidbody EXCEPT the torso's and the
        // invisible support's (see m_supportCollider), which both attach
        // to the root rigidbody — so GetComponentInChildren<
        // CapsuleCollider>() is no longer safe and every read goes through
        // this cached reference (see SetTorso / EnsureTorsoCollider).
        private CapsuleCollider m_torsoCollider;

        // Invisible full-height support capsule on the root Rigidbody
        // GameObject (no renderer). The short torso no longer reaches the
        // floor and the jointed limbs cannot carry it (loose joints), so
        // the NPC crumples without it; this reproduces the old full-height
        // torso collider exactly (centre on the pivot, radius 0.35, height
        // 1.6, bottom at foot level). Same NPC layer as the torso, so it
        // is also part of the slap hitbox. Assigned by Create().
        private CapsuleCollider m_supportCollider;

        // Reactive face built by Create() through NpcFace.Build(); may be
        // null (e.g. hand-placed prefab NPCs). NpcFace is a MonoBehaviour,
        // so never use ?. / ?? on it (UnityEngine.Object semantics): use
        // explicit != null checks instead.
        [System.NonSerialized] private NpcFace m_face;

        // Silly physics: post-launch hang-time countdown in physics seconds;
        // while > 0, part of this NPC's gravity is cancelled in FixedUpdate.
        private float m_hangTimer = 0f;

        // Upward-launch grace countdown, cleared like m_hangTimer.
        private float m_launchGravityGraceTimer = 0f;

        // Impact-ouch cooldown shared by ground landings and side slams
        // (OnCollisionEnter). Starts far in the past so the first hard
        // impact yelps at once.
        private float m_lastImpactYelpTime = -10f;

        // Silly physics: bounce material created once in Start; its
        // bounciness tracks SillyPhysics.BounceFactor each physics tick.
        private PhysicsMaterial m_bounceMaterial;

        // Dedicated skate material for the support capsule's floor contact.
        [System.NonSerialized]
        private PhysicsMaterial m_supportMaterial;

        // Rigidbody angular-velocity cap captured at Awake; the spin boost is
        // added on top of it every tick and vanishes with Silliness 0.
        private float m_baseMaxAngularVelocity = 7f;

        // Squash-and-stretch pulse. m_visualPivot is a renderer-only child
        // transform (never the rigidbody root, never a transform that also
        // carries a collider), so scaling it cannot affect physics. It stays
        // null for the primitive-built NPCs, whose colliders sit on the same
        // child GameObjects as their meshes: scaling those would scale the
        // colliders, so squash is skipped for them (SetupSquashPivot).
        private Transform m_visualPivot;
        private Vector3 m_visualPivotBaseScale = Vector3.one;
        private Vector3 m_squashDirLocal = Vector3.up;
        private float m_squashAmount = 0f;
        private float m_squashTime = 1f;
        private bool m_squashActive = false;

        // Re-entry guard for Despawn: Tumbling exit and CheckDespawn can both
        // fire in one tick, which would double-notify the spawner.
        private bool m_despawned = false;

        // Voice band picked once in Awake and kept across pool recycles.
        private VoiceTier m_voiceTier;
        private bool m_voiceTierRolled = false;

        // Health and death (Phase 2b): starts at NpcDamage.MaxHealth and
        // drops per accepted slap; 0 means dead. m_isDead doubles as the
        // Die() re-entry guard and the gate that turns every later OnHit
        // into a no-op.
        private float m_health = NpcDamage.MaxHealth;
        private bool m_isDead = false;

        // Cast pass: the "Hat" root NpcLook.AddHat built for this NPC
        // (null when the NPC has no hat, and null once the hat has
        // flown off). DetachHat rips it free as a physics prop on
        // accepted slaps and on death.
        private Transform m_hat;

        // Cached player transform: found once, reused every physics tick
        // instead of FindAnyObjectByType per tick. Unity's null check
        // re-finds it if the player object is ever destroyed.
        private static Transform s_playerTransform;

        private static Transform GetCachedPlayerTransform()
        {
            if (s_playerTransform == null)
            {
                var cc = Object.FindAnyObjectByType<CharacterController>();
                if (cc != null)
                    s_playerTransform = cc.transform;
            }
            return s_playerTransform;
        }

        // Statics must not leak across play sessions when the editor skips
        // domain reload (same pattern as SlapAudio / SillyPhysics).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            AnyStrikeLanded = null;
            AnyDied = null;
            AnyHit = null;
            // Pass B: the live-NPC list must not leak across sessions.
            s_liveNpcs.Clear();
        }

        // -------------------------------------------------------------------------
        // Pass B: squad registration (NpcSquad) plus the live-NPC list the
        // chase steering uses for separation positions.
        // -------------------------------------------------------------------------

        private void OnEnable()
        {
            m_squadId = NpcSquad.Register(gameObject.GetInstanceID());
            if (m_brainAi != null)
                m_brainAi.SquadId = m_squadId;
            s_liveNpcs.Add(this);
        }

        private void OnDisable()
        {
            NpcSquad.Unregister(m_squadId);
            s_liveNpcs.Remove(this);
        }

        // -------------------------------------------------------------------------
        // MonoBehaviour
        // -------------------------------------------------------------------------

        private void Awake()
        {
            // Pass B: the brain decision layer; tuning from the serialized
            // m_brain config (the field initializer guarantees a default).
            if (m_brain == null)
                m_brain = new NpcBrainConfig();
            m_brainAi = new NpcBrain(m_brain);

            m_rb = GetComponent<Rigidbody>();
            // Heavier NPC (weighty hits): base 1.5 * m_npcMassScale.
            m_rb.mass = 1.5f * m_npcMassScale;
            m_rb.linearDamping = 0.1f;
            m_rb.angularDamping = m_spawnAngularDamping; // 0.5f; raised only while Tumbling
            m_rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            // Silly physics: remember the spawn angular-velocity cap so the
            // spin boost is relative to it (returns to it at Silliness 0).
            m_baseMaxAngularVelocity = m_rb.maxAngularVelocity;
            // Plan A1: lower center of mass so gravity doesn't tip the NPC.
            ApplyLowCenterOfMass();

            // Pick the voice band once per lifetime: Low 0.3, Mid 0.4, High 0.3.
            if (!m_voiceTierRolled)
            {
                m_voiceTierRolled = true;
                float voiceRoll = Random.value;
                m_voiceTier = voiceRoll < 0.3f ? VoiceTier.Low
                          : voiceRoll < 0.7f ? VoiceTier.Mid : VoiceTier.High;
            }
        }

        /// <summary>
        /// Plan A1: place the rigidbody center of mass just above the feet.
        /// The feet sit m_feetHalfHeight below the root pivot; with the
        /// short torso the legs (not the torso capsule) reach the floor, so
        /// the foot level comes from that cached depth instead of the torso
        /// extent. The NPC stays bottom-heavy like an inflatable punching
        /// clown (COM ends up at about -0.5 local Y, unchanged by this
        /// proportions change).
        /// </summary>
        private void ApplyLowCenterOfMass()
        {
            float feetLocalY = -m_feetHalfHeight;
            m_rb.centerOfMass = new Vector3(0f, feetLocalY + m_centerOfMassOffset, 0f);
        }

        /// <summary>
        /// Assigns the torso capsule collider built by Create(). Called from
        /// Create() right after the controller exists, so every physics read
        /// (center of mass, feet height, bounce material) targets the torso
        /// even though the ragdoll-style limbs also carry CapsuleColliders.
        /// </summary>
        internal void SetTorso(CapsuleCollider torso)
        {
            m_torsoCollider = torso;
        }

        /// <summary>
        /// Assigns the face built by Create() via NpcFace.Build().
        /// </summary>
        internal void SetFace(NpcFace face)
        {
            m_face = face;
        }

        /// <summary>
        /// Fallback for m_torsoCollider when the NPC was not built by
        /// Create(): the torso is the only body collider (besides the
        /// invisible support, excluded via m_supportCollider) whose
        /// attached rigidbody is the NPC root (each limb capsule has its
        /// own rigidbody), so the root-rigidbody match identifies it
        /// unambiguously. Idempotent.
        /// </summary>
        private void EnsureTorsoCollider()
        {
            if (m_torsoCollider != null)
                return;
            CapsuleCollider[] caps = GetComponentsInChildren<CapsuleCollider>();
            for (int i = 0; i < caps.Length; i++)
            {
                if (caps[i] != null && caps[i] != m_supportCollider
                    && caps[i].attachedRigidbody == m_rb)
                {
                    m_torsoCollider = caps[i];
                    break;
                }
            }
        }

        private void Start()
        {
            // Grab the spawner reference (created once per scene by NpcBootstrap).
            m_spawner = Object.FindAnyObjectByType<NpcSpawner>();

            // The feet sit m_feetHalfHeight (= kFeetBelowRoot) below the
            // pivot by body design: the jointed legs reach the floor, the
            // short torso does not, so there is no collider formula here.
            // The cached torso collider (NOT GetComponentInChildren) keeps
            // limb capsules out and only feeds the bounce material.
            EnsureTorsoCollider();
            var bodyCapsule = m_torsoCollider;

            // Silly physics: one bouncy material on the body collider, plus a
            // squash pivot that is safe to scale (null for primitive NPCs).
            SetupBounceMaterial(bodyCapsule);
            // The support capsule (not the short torso) is what stands on
            // the floor. It gets a dedicated low-friction 'skate' material,
            // NOT the shared bounce instance: with that one (dynamicFriction
            // 0.6, Average combine against the floor's default 0.6) ground
            // friction removes up to mu*N*dt = 0.6*3.1*9.81*0.02 = 0.36 N*s
            // of momentum per physics step - more than SteerHorizontal can
            // add (8 m/s^2 * 0.02 s on the 1.5 kg root = 0.24 N*s) - so
            // static friction re-grips every step and the NPC never passes
            // ~0.2 m/s. Skate friction (0.05, Minimum combine) removes
            // 0.03 N*s per step. Bounce feel stays on the torso material.
            if (m_supportCollider != null)
                m_supportCollider.material = CreateSupportMaterial();
            SetupSquashPivot();
        }

        /// <summary>
        /// Low-friction 'skate' material for the support capsule. Created
        /// once per controller. Minimum combine so the low value wins
        /// against the floor's default 0.6 material.
        /// </summary>
        private PhysicsMaterial CreateSupportMaterial()
        {
            if (m_supportMaterial == null)
            {
                m_supportMaterial = new PhysicsMaterial(
                    name + "_SupportSkate");
                m_supportMaterial.staticFriction = 0.05f;
                m_supportMaterial.dynamicFriction = 0.05f;
                m_supportMaterial.frictionCombine =
                    PhysicsMaterialCombine.Minimum;
                m_supportMaterial.bounciness = 0f;
                m_supportMaterial.bounceCombine =
                    PhysicsMaterialCombine.Minimum;
            }
            return m_supportMaterial;
        }

        /// <summary>
        /// Attach a bouncy material to the body collider exactly once. Unity 6
        /// uses PhysicsMaterial (NOT the legacy PhysicMaterial name). Bounce
        /// combine is Maximum only while BounceFactor > 0 so the value wins
        /// against the platform's low-bounce material; at 0 it drops to
        /// Average so Silliness 0 behaves like default physics. Bounciness
        /// and combine are kept in sync with Silliness in FixedUpdate.
        /// </summary>
        private void SetupBounceMaterial(Collider bodyCollider)
        {
            if (bodyCollider == null)
                return;
            m_bounceMaterial = new PhysicsMaterial(name + "_SillyBounce");
            float bounce = SillyPhysics.BounceFactor;
            m_bounceMaterial.bounciness = bounce;
            m_bounceMaterial.dynamicFriction = 0.6f;
            m_bounceMaterial.staticFriction = 0.6f;
            m_bounceMaterial.frictionCombine = PhysicsMaterialCombine.Average;
            m_bounceMaterial.bounceCombine = bounce > 0f
                ? PhysicsMaterialCombine.Maximum
                : PhysicsMaterialCombine.Average;
            bodyCollider.material = m_bounceMaterial;
        }

        /// <summary>
        /// Find a child transform that covers every renderer but no collider:
        /// only such a subtree may be squash-scaled, because scaling the
        /// rigidbody root or any collider-bearing transform changes physics.
        /// The primitive test NPCs fail this check and keep squash disabled
        /// until art splits meshes away from colliders.
        /// </summary>
        private void SetupSquashPivot()
        {
            Renderer[] renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
                return;

            Transform candidate = renderers[0].transform.parent;
            if (candidate == null || candidate == transform)
                return; // only the root visual exists: never scale the rb root

            foreach (var r in renderers)
                if (!r.transform.IsChildOf(candidate))
                    return; // renderers scattered: no single visual subtree

            foreach (var c in GetComponentsInChildren<Collider>())
                if (c.transform.IsChildOf(candidate))
                    return; // scaling would shrink/grow colliders: skip

            m_visualPivot = candidate;
            m_visualPivotBaseScale = candidate.localScale;
        }

        private void FixedUpdate()
        {
            // Hit cooldown countdown.
            if (m_hitCooldownTimer > 0f)
                m_hitCooldownTimer -= Time.fixedDeltaTime;

            // Sweep cooldown countdown (separate timer, see m_sweepCooldown).
            if (m_sweepCooldownTimer > 0f)
                m_sweepCooldownTimer -= Time.fixedDeltaTime;

            if (m_launchGravityGraceTimer > 0f)
                m_launchGravityGraceTimer -= Time.fixedDeltaTime;

            // Knockdown window countdown. While it runs, Tumbling stays
            // pure physics (no self-righting), so the body lies flat.
            if (m_knockdownTimer > 0f)
                m_knockdownTimer -= Time.fixedDeltaTime;

            // Out-of-arena kill check runs every tick regardless of state, so
            // an NPC sliding off the platform mid-Wander or mid-GettingUp
            // still despawns (previously only checked in Tumbling).
            CheckDespawn();

            // Silly physics: hard global speed cap so launches never become
            // rockets (MaxSpeed 12-22 m/s; far above the wander cap, so
            // wander behaviour is untouched).
            float maxSpeed = SillyPhysics.MaxSpeed;
            if (m_rb.linearVelocity.sqrMagnitude > maxSpeed * maxSpeed)
                m_rb.linearVelocity = m_rb.linearVelocity.normalized * maxSpeed;

            // Silly physics: allow wild launch spin; returns to the spawn cap
            // exactly when Silliness is 0.
            m_rb.maxAngularVelocity = m_baseMaxAngularVelocity
                + SillyPhysics.SpinTorque * kSpinAngularVelocityBonus;

            // Weight pass A: raise angular damping to m_tumblingAngularDamping
            // (0.5 -> 0.9) only while Tumbling so flung bodies stop
            // windmilling and settle; restored outside Tumbling (GettingUp,
            // Wander, Dead, recycle). Written per tick in the same style as
            // the spin cap and bounce material sync below, which covers every
            // state-change site (slap, sweep, tilt-fall, settle, max-tumble,
            // die, reset) with no per-site bookkeeping.
            m_rb.angularDamping = m_state == State.Tumbling
                ? m_tumblingAngularDamping
                : m_spawnAngularDamping;

            // Silly physics: hang time is applied as a counter-force instead
            // of toggling useGravity, so contacts and sleeping stay intact.
            // Cancels (1 - HangGravityScale) of gravity; plain arithmetic,
            // GC-free. At Silliness 0 the cancel term is exactly 0.
            bool hangActive = m_hangTimer > 0f;
            if (m_hangTimer > 0f)
            {
                m_hangTimer -= Time.fixedDeltaTime;
                float cancel = m_rb.mass * (1f - SillyPhysics.HangGravityScale);
                m_rb.AddForce(-Physics.gravity * cancel, ForceMode.Force);
            }

            // Weight pass A: heavier falls. While airborne in State.Tumbling,
            // add an extra (multiplier - 1) x gravity of downward force
            // (mass-scaled, ForceMode.Force) so the descent reads snappier
            // than the old floaty arc. Skipped while the hang counter-force
            // above is live (same tick) so the hang window still reads as
            // impact hang; GettingUp is near-grounded, so recovery untouched.
            if (m_state == State.Tumbling && !hangActive
                && m_launchGravityGraceTimer <= 0f)
            {
                m_rb.AddForce(Physics.gravity
                    * (m_rb.mass * (m_tumbleGravityMultiplier - 1f)), ForceMode.Force);
            }

            // Keep the one-shot bounce material in sync with the master
            // slider (float/enum writes per tick; never re-created). While
            // BounceFactor is 0 (Silliness 0) the combine drops to Average so
            // the material cannot out-bounce the platform: bounciness 0 with
            // Average matches Unity's default physics.
            if (m_bounceMaterial != null)
            {
                float bounce = SillyPhysics.BounceFactor;
                m_bounceMaterial.bounciness = bounce;
                m_bounceMaterial.bounceCombine = bounce > 0f
                    ? PhysicsMaterialCombine.Maximum
                    : PhysicsMaterialCombine.Average;
            }

            // Phase 6: no strike may be in progress outside State.Wander
            // (slap/sweep knockdowns, GettingUp and Die all leave Wander in
            // the same breath they clear m_aggro, so this single guard covers
            // every state-change site; Reset is cheap and idempotent).
            if (m_state != State.Wander)
                m_strike.Reset();

            switch (m_state)
            {
                case State.Wander:
                    UpdateWander();
                    ApplySelfRighting(m_uprightStrength, m_uprightDampingWander);
                    break;

                case State.Tumbling:
                    // Pure physics — do nothing here. (The kill-height check
                    // runs unconditionally earlier in FixedUpdate.)
                    CheckTransitionToGettingUp();
                    break;

                case State.GettingUp:
                    ApplySelfRighting(m_uprightStrength, m_uprightDampingGettingUp);
                    CheckTransitionToWander();
                    break;

                case State.Dead:
                    // Passive ragdoll: gravity and collisions keep acting,
                    // and the unconditional CheckDespawn above still
                    // recycles a corpse that slides off the platform, but
                    // there is no wander push, no self-righting torque and
                    // no transition check — the body stays exactly where
                    // the killing slap left it.
                    break;
            }
        }

        /// <summary>
        /// Impact reactions (Pass-2 Phase 5b, reworked): every hard
        /// impact - launch landing, tumble, ordinary fall or side slam
        /// against a wall/arena edge - plays a thud at the contact point
        /// and yelps from the NPC (rule 18: impact at the impact point,
        /// voice at the NPC). The old m_hangTimer gate meant only
        /// hang-time launches were ever audible. Speed comes from
        /// collision.relativeVelocity: the pre-impact closure speed,
        /// because m_rb.linearVelocity is already damped by this
        /// collision's bounce by the time the callback runs. A 0.35 s
        /// cooldown plus NpcVoice's per-NPC gap keep walking, dragging
        /// and gentle contact silent. Ground contact also clears the
        /// silly hang-time window so the NPC cannot hover or get its
        /// gravity cancelled again while sitting still.
        /// </summary>
        private void OnCollisionEnter(Collision collision)
        {
            if (m_isDead)
                return;
            if (collision.gameObject.layer == GameLayers.NPC)
                return;

            float speed = collision.relativeVelocity.magnitude;
            var contacts = collision.contacts;

            // Ground contacts (mostly-upward normal): hard landings and
            // tumbles react; ANY ground touch ends the hang windows,
            // exactly as before the rework.
            for (int i = 0; i < contacts.Length; i++)
            {
                if (contacts[i].normal.y <= 0.5f)
                    continue;

                if (speed > 3f && Time.time - m_lastImpactYelpTime > 0.35f)
                {
                    m_lastImpactYelpTime = Time.time;
                    float impact = Mathf.Clamp01(speed / 15f);
                    SlapAudio.PlayThud(contacts[i].point, impact);
                    NpcVoice.Yelp(transform.position, impact,
                        transform, m_voiceTier);
                }

                m_hangTimer = 0f;
                m_launchGravityGraceTimer = 0f; // landed: fall resumes
                return;
            }

            // Side slams (wall or arena edge, near-horizontal normals):
            // same ouch path and cooldown, higher speed gate because
            // brushing a wall while walking is routine.
            for (int i = 0; i < contacts.Length; i++)
            {
                if (Mathf.Abs(contacts[i].normal.y) > 0.5f)
                    continue;

                if (speed > 6f && Time.time - m_lastImpactYelpTime > 0.35f)
                {
                    m_lastImpactYelpTime = Time.time;
                    float impact = Mathf.Clamp01(speed / 15f);
                    SlapAudio.PlayThud(contacts[i].point, impact);
                    NpcVoice.Yelp(transform.position, impact,
                        transform, m_voiceTier);
                    return;
                }
            }
        }

        // -------------------------------------------------------------------------
        // ISlappable implementation
        // -------------------------------------------------------------------------

        /// <summary>
        /// Read-only views of the private state machine and the cached
        /// body for headless photo mode / diagnostics. Pure getters:
        /// they add no behavior of their own.
        /// </summary>
        public bool IsTumbling => m_state == State.Tumbling;
        public bool IsGettingUp => m_state == State.GettingUp;

        /// <summary>True while the NPC is actively steering toward its
        /// wander target (false during idle pauses). Read by photo mode
        /// and EditMode tests.</summary>
        public bool IsWalking => m_isWalking;

        /// <summary>The point the NPC is walking to this phase (read
        /// only; photo mode / EditMode tests).</summary>
        public Vector3 WanderTarget => m_wanderTarget;

        /// <summary>True while this NPC has aggro-locked the player and
        /// is chasing (read-only; surfaced in the WebGL photo
        /// telemetry).</summary>
        public bool IsAggro => m_aggro;

        /// <summary>Fires once per strike, on the fixed tick the Swing
        /// phase begins (Swing entry only; the telegraph does not damage
        /// or touch the player — later player-side feedback, e.g. a dodge
        /// prompt, subscribes to this instead of polling).</summary>
        public event System.Action<NpcController> StrikeLanded;

        /// <summary>Static mirror of StrikeLanded, fired for every NPC, so
        /// one global listener (StrikeFeedback) covers all NPCs and NPC
        /// recycling can never cause double subscriptions. Cleared at the
        /// start of each play session by ResetStaticState.</summary>
        public static event System.Action<NpcController> AnyStrikeLanded;

        /// <summary>Static mirror of Died, fired for every NPC, so one
        /// global listener (ScoreHud) counts every KO without per-NPC
        /// subscriptions. Cleared at the start of each play session by
        /// ResetStaticState.</summary>
        public static event System.Action<NpcController> AnyDied;

        /// <summary>Static mirror of one accepted hit on any NPC: fires
        /// once per hit the NPC actually takes (with hit.Strength and
        /// whether it was a leg sweep), so ScoreHud scores every hit
        /// without per-NPC subscriptions. Cooldown-rejected hits and
        /// hits on dead NPCs never fire it. Cleared at the start of each
        /// play session by ResetStaticState.</summary>
        public static event System.Action<NpcController, float, bool> AnyHit;

        /// <summary>Current strike timing phase (read-only; surfaced in the
        /// WebGL photo telemetry next to the aggro flag).</summary>
        public NpcStrikePhase StrikePhase => m_strike.Phase;

        /// <summary>Master switch for the aggro chase. The WebGL photo
        /// shots stage it off so slap/getup telemetry stays comparable,
        /// and the slap shot re-arms it mid-shot to watch the NPC close
        /// in. Defaults to true.</summary>
        public bool AggroEnabled { get; set; } = true;

        /// <summary>Angle (degrees) between this NPC's up axis and world up.</summary>
        public float TiltDegrees => Vector3.Angle(transform.up, Vector3.up);

        /// <summary>Rigidbody speed (m/s); 0 before the body is cached.</summary>
        public float Speed => m_rb != null ? m_rb.linearVelocity.magnitude : 0f;

        /// <summary>Current health (NpcDamage.MaxHealth when fresh, 0 once dead).</summary>
        public float Health => m_health;

        /// <summary>True once this NPC has died and stays down as a ragdoll.</summary>
        public bool IsDead => m_isDead;

        /// <summary>Raised exactly once when this NPC's health reaches 0.</summary>
        public event System.Action<NpcController> Died;

        /// <summary>
        /// State reaction for an accepted slap: switches to Tumbling and
        /// arms the hit-cooldown. No physics here — the impulse itself is
        /// applied once in the OnHit path (see ApplySlapImpulse).
        /// </summary>
        public void OnSlapped(Vector3 impulse, Vector3 point)
        {
            // Defensive: OnHit already gates accepted hits, but direct
            // callers must not bypass the hit-cooldown (no double hits).
            if (m_hitCooldownTimer > 0f)
                return;

            // State change only; the OnHit path owns the impulse.

            m_state = State.Tumbling;
            ClearAggro();
            m_hitCooldownTimer = m_hitCooldown;
            m_settleTimer = 0f;
            m_tumbleTimer = 0f;
        }

        /// <summary>
        /// Explicit interface entry point: SlapHand and LegSweep call OnHit
        /// through ISlappable, and interface default methods are not callable
        /// on the concrete type, so we dispatch on Kind here. Slap runs the
        /// reaction below, which OWNS the impulse application (the hand
        /// delivers the raw hit without touching physics); Sweep runs the
        /// trip handler below.
        /// </summary>
        void ISlappable.OnHit(in SlapHitInfo hit)
        {
            // Dead NPCs ignore every further hit: the corpse is scenery.
            if (m_isDead)
                return;

            if (hit.Kind == SlapKind.Sweep)
            {
                // Sweeps respect the slap hit-cooldown AND their own short
                // sweep cooldown, so one continuous sweep leg cannot re-trip
                // the NPC every physics tick.
                if (m_hitCooldownTimer > 0f || m_sweepCooldownTimer > 0f)
                    return;
                OnSwept(in hit);
                SlapFx.Burst(hit.Point, hit.Strength);
                NpcVoice.Yelp(transform.position, hit.Strength, transform, m_voiceTier);

                // Scoring: the sweep passed both cooldown gates, so it is
                // an accepted hit (isSweep = true for the half value).
                AnyHit?.Invoke(this, hit.Strength, true);
            }
            else
            {
                // Slap path: a hit during the slap hit-cooldown does
                // nothing at all — no impulse, no reaction, no damage —
                // matching the sweep gates above. The hand no longer
                // applies raw force, so a blocked hit leaves the NPC
                // completely untouched (there is no subtract-back left).
                if (m_hitCooldownTimer > 0f)
                    return;

                // State/ragdoll reaction (no physics here).
                OnSlapped(hit.Impulse, hit.Point);
                SlapFx.Burst(hit.Point, hit.Strength);

                // WeightyHit pass: this NPC owns the slap impulse and
                // applies it ONCE at the contact point (ApplySlapImpulse),
                // replacing the old hand-applies-raw + subtract-back chain.
                // Map the hit height to the same zones the height
                // reactions already use (no duplicated thresholds), then
                // let hit strength pick the tier — slow swings reel, fast
                // swings launch.
                HitZone zone = ZoneForHeight(hit.Point);
                HitResponse r = WeightyHit.Evaluate(hit.Strength, zone);
                ApplySlapImpulse(in hit, r);
                // Cast pass: a real slap knocks the hat clean off the
                // head. This branch runs only past both cooldown gates,
                // so blocked hits never strip it.
                DetachHat(in hit);
                ApplyLaunchReaction(hit.Impulse, hit.Strength, r);
                // Weight pass B: flail the limbs and kick a topple
                // spin onto the root (see ApplyLimbHitReaction).
                ApplyLimbHitReaction(in hit);
                // Feedback A: height-zoned reaction atop the baseline,
                // now tier- and zone-scaled through WeightyHit.
                ApplyHitHeightReaction(hit.Impulse, hit.Strength, zone, r);

                // Feedback B: upward slap -> suspend the tumble-gravity
                // bonus and hold hang >= 0.25 s while the grace runs.
                float impMag = hit.Impulse.magnitude;
                if (impMag > 1e-6f && hit.Impulse.y > 0.35f * impMag)
                {
                    m_launchGravityGraceTimer = m_launchGravityGraceTime;
                    m_hangTimer = Mathf.Max(m_hangTimer, 0.25f);
                }

                NpcVoice.Yelp(transform.position, hit.Strength, transform, m_voiceTier);
                // Facial reaction only for accepted hits; cooldown-gated
                // slaps stay expression-free. m_face is a MonoBehaviour:
                // explicit null check, never ?..
                if (m_face != null)
                    m_face.SetExpression(NpcFace.Expression.Hit, 0.8f);

                // Comic hit word: spawn the tier word at the hit point in
                // world space (parent null, so it stays put when the NPC is
                // launched). Uses the tier already computed above (r.Tier);
                // no second physics query. ComicWord caps live words and
                // drops the oldest at the cap.
                string word;
                Color wordColor;
                switch (r.Tier)
                {
                    case HitTier.Reel:
                        word = "WHAP!";
                        wordColor = new Color(1f, 1f, 1f);
                        break;
                    case HitTier.Stagger:
                        word = "BONK!";
                        wordColor = new Color(1f, 0.88f, 0.25f);
                        break;
                    case HitTier.Launch:
                        word = "SPROING!";
                        wordColor = new Color(1f, 0.55f, 0.15f);
                        break;
                    default:
                        word = null;
                        wordColor = Color.white;
                        break;
                }
                if (word != null)
                    ComicWord.Show(word, hit.Point + Vector3.up * 0.75f, wordColor);

                // Scoring: fired before health so the hit is always
                // counted, even when this same slap lands the kill.
                AnyHit?.Invoke(this, hit.Strength, false);

                // Health (Phase 2b): an accepted slap subtracts
                // NpcDamage damage; a sweep never reaches this branch,
                // and Compute returns 0 for any non-slap kind anyway.
                // Zero health kills the NPC in place.
                m_health = NpcDamage.Apply(m_health,
                    NpcDamage.Compute(hit.Kind, hit.Strength));
                if (NpcDamage.IsDead(m_health))
                    Die();
            }
        }

        /// <summary>
        /// Leg-sweep reaction: push at the feet so the base slides out from
        /// under the body, add topple torque about the sweep tangent's
        /// horizontal axis, clamp upward velocity so the NPC is not launched
        /// far, and force Tumbling so the normal self-righting sequence runs.
        /// </summary>
        private void OnSwept(in SlapHitInfo hit)
        {
            // Reached only after both cooldown gates passed in OnHit, so a
            // Dizzy face here always accompanies an accepted sweep.
            if (m_face != null)
                m_face.SetExpression(NpcFace.Expression.Dizzy, 3f);

            Vector3 impulse = hit.Impulse;

            // Horizontal part of the impulse is the sweep tangent.
            Vector3 tangent = impulse;
            tangent.y = 0f;
            bool hasTangent = tangent.sqrMagnitude > 0.0001f;
            if (hasTangent)
                tangent.Normalize();

            float prevUp = m_rb.linearVelocity.y;

            // Impulse at the feet, not the body centre.
            Vector3 feet = m_rb.position - Vector3.up * m_feetHalfHeight;
            m_rb.AddForceAtPosition(impulse, feet, ForceMode.Impulse);

            // Topple spin: axis perpendicular to the tangent, pitching the
            // body back as the feet slide forward.
            if (hasTangent)
                m_rb.AddTorque(Vector3.Cross(tangent, Vector3.up) * m_sweepTorque, ForceMode.Force);

            // Clamp upward velocity the sweep itself adds (a slap may already
            // have launched us higher — then leave that launch alone).
            if (prevUp < m_maxSweepUpVelocity && m_rb.linearVelocity.y > m_maxSweepUpVelocity)
            {
                Vector3 v = m_rb.linearVelocity;
                v.y = m_maxSweepUpVelocity;
                m_rb.linearVelocity = v;
            }

            // Sweep-specific cooldown, NOT the slap hit-cooldown: the NPC
            // must stay slap-able right after a trip.
            m_sweepCooldownTimer = m_sweepCooldown;
            m_state = State.Tumbling;
            ClearAggro();
            m_settleTimer = 0f;
            m_tumbleTimer = 0f;

            // Knockdown window: re-sweeping a downed NPC just refreshes the
            // timer, so it stays held down for m_knockdownTime from the last
            // hit. The upward clamp above keeps it a knockdown, not a launch.
            m_knockdownTimer = m_knockdownTime;

            // Silly physics: a sweep gets the hang window and squash only.
            // No random-axis spin here — the trip already got its topple
            // torque, and a random spin would fight the fall.
            m_hangTimer = SillyPhysics.HangTimeSeconds;
            BeginSquash(hasTangent ? tangent : impulse, hit.Strength);
        }

        // -------------------------------------------------------------------------
        // Silly physics launch reaction (Pass 2, Phase 4)
        // -------------------------------------------------------------------------

        /// <summary>
        /// Extra reaction applied after a slap launch impulse is in the body:
        /// random-axis spin torque scaled by SillyPhysics.SpinTorque, hit
        /// strength and the WeightyHit tier's SpinScale (Reel 0.3 .. Launch
        /// 1.0), a hang-time window reducing this NPC's gravity, and a
        /// squash-and-stretch pulse. Does nothing at Silliness 0.
        /// </summary>
        private void ApplyLaunchReaction(Vector3 impulse, float strength, in HitResponse r)
        {
            float spinTorque = SillyPhysics.SpinTorque;
            float hang = SillyPhysics.HangTimeSeconds;
            if (spinTorque <= 0f && hang <= 0f && SillyPhysics.SquashAmount <= 0f)
                return;

            strength = Mathf.Clamp01(strength);

            // Random-axis spin, scaled by spin torque, hit strength and the
            // tier SpinScale so slow swings barely rotate the body.
            if (spinTorque > 0f && strength > 0f)
                m_rb.AddTorque(Random.onUnitSphere
                    * (spinTorque * strength * r.SpinScale), ForceMode.Impulse);

            // Hang-time window: gravity partially cancelled for
            // HangTimeSeconds of physics ticks (countdown in FixedUpdate).
            if (hang > 0f)
                m_hangTimer = hang;

            BeginSquash(impulse, strength);
        }

        /// <summary>
        /// Begin a decaying squash-and-stretch pulse along the impulse
        /// direction. No-op without a safe visual pivot (see SetupSquashPivot)
        /// or at Silliness 0.
        /// </summary>
        private void BeginSquash(Vector3 impulse, float strength)
        {
            if (m_visualPivot == null)
                return;

            float amount = SillyPhysics.SquashAmount * Mathf.Clamp01(strength);
            if (amount <= 0.001f)
                return;

            // Snap the impulse to the nearest local axis: a clean diagonal
            // localScale pulse without building a rotation (GC-free).
            Vector3 local = transform.InverseTransformDirection(impulse);
            Vector3 abs = new Vector3(Mathf.Abs(local.x), Mathf.Abs(local.y), Mathf.Abs(local.z));
            if (abs.x >= abs.y && abs.x >= abs.z)
                m_squashDirLocal = new Vector3(Mathf.Sign(local.x), 0f, 0f);
            else if (abs.y >= abs.z)
                m_squashDirLocal = new Vector3(0f, Mathf.Sign(local.y), 0f);
            else
                m_squashDirLocal = new Vector3(0f, 0f, Mathf.Sign(local.z));

            m_squashAmount = amount;
            m_squashTime = 0f;
            m_squashActive = true;
        }

        private void Update()
        {
            if (!m_squashActive)
                return;

            // Hit-stop scales Time.timeScale, so drive the pulse with
            // unscaled delta time: it always restores in kSquashDuration
            // real seconds even while the world is slowed.
            m_squashTime += Time.unscaledDeltaTime;
            float t = m_squashTime / kSquashDuration;

            if (t >= 1f)
            {
                m_squashActive = false;
                m_visualPivot.localScale = m_visualPivotBaseScale;
                return;
            }

            // Quadratic decay pulse. m_squashDirLocal is an axis-aligned
            // local-space unit vector, so the pulse is a pure diagonal
            // localScale: stretch along the impulse direction, squash the
            // two perpendicular axes by half the stretch (volume-preserving).
            float decay = (1f - t) * (1f - t);
            float a = m_squashAmount * decay;
            Vector3 s = Vector3.one + m_squashDirLocal * a
                - (Vector3.one - m_squashDirLocal) * (0.5f * a);
            m_visualPivot.localScale = Vector3.Scale(m_visualPivotBaseScale, s);
        }

        /// <summary>
        /// Knockdown/tumble aggro release: clears aggro and drops an
        /// active Angry glare back to Idle immediately. Safe because
        /// NpcFace.SetExpression's priority guard only lets Idle replace
        /// Angry: Hit/Hurt/Dizzy/Dead faces are never overridden.
        /// </summary>
        private void ClearAggro()
        {
            m_aggro = false;
            if (m_face != null)
                m_face.SetExpression(NpcFace.Expression.Idle, 0f);
        }

        /// <summary>
        /// Cast pass: knock the hat off the head as a physics prop. The
        /// worn hat is a collider-less "Hat" root under the physics head
        /// (NpcLook.AddHat). Reparent it world-position-stays so it keeps
        /// its place, rotation and size (the root still carries the
        /// head's 0.6 scale), then give it a light rigidbody and a
        /// capsule — radius 0.5 / height 0.8 in the root's shrunken
        /// local space, so about 0.3 m in world — and fling it with a
        /// quarter of the slap impulse plus an upward pop, a random
        /// tumble torque, and a 10 s despawn so hats never pile up.
        /// </summary>
        private void DetachHat(in SlapHitInfo hit)
        {
            if (m_isDead)
                return;
            if (m_hat == null)
                return;
            Transform hat = m_hat;
            m_hat = null;

            // World-position-stays: place, rotation and scale all hold,
            // so nothing visibly pops or resizes on detach.
            hat.SetParent(null, true);

            var hatRb = hat.gameObject.AddComponent<Rigidbody>();
            hatRb.mass = 0.4f;
            hatRb.linearDamping = 0.1f;
            hatRb.angularDamping = 0.4f;

            // Default PhysicsMaterial: the hat just tumbles and slides,
            // no bounce wanted on a cloth prop.
            var col = hat.gameObject.AddComponent<CapsuleCollider>();
            col.radius = 0.5f;
            col.height = 0.8f;
            col.center = new Vector3(0f, 0.1f, 0f);

            hatRb.AddForceAtPosition(
                hit.Impulse * 0.25f + Vector3.up * 2f, hit.Point,
                ForceMode.Impulse);
            hatRb.AddTorque(new Vector3(
                    Random.Range(-6f, 6f), Random.Range(-6f, 6f),
                    Random.Range(-6f, 6f)),
                ForceMode.Impulse);

            // Gone 10 s after leaving the head.
            Object.Destroy(hat.gameObject, 10f);
        }

        // -------------------------------------------------------------------------
        // Wander logic
        // -------------------------------------------------------------------------

        private void UpdateWander()
        {
            // Plan A2: if the NPC is tilted more than the threshold, it has
            // fallen over gently (not from a slap) — go to Tumbling so the
            // normal recovery sequence runs.
            float tiltAngle = Vector3.Angle(transform.up, Vector3.up);
            if (tiltAngle > m_tiltedThreshold)
            {
                m_state = State.Tumbling;
                m_settleTimer = 0f;
                m_tumbleTimer = 0f;
                m_isWalking = false;
                ClearAggro();
                return; // no wander push while fallen
            }

            // Phase 5a: the cached player lookup is retained for the
            // later aggro work, but wandering no longer depends on the
            // player existing or being near, and no longer stops when a
            // player stands in front of the NPC.
            Transform player = GetCachedPlayerTransform();

            float dt = Time.fixedDeltaTime;

            // Phase 5b: aggro override. Evaluated before the idle,
            // target-picking and stuck logic so none of them run while
            // chasing (standing still at attack range is intended).
            bool wasAggro = m_aggro;
            Vector3 flatToPlayer = Vector3.zero;
            float flatDistance = 0f;
            if (!AggroEnabled || player == null)
            {
                ClearAggro();
            }
            else
            {
                // NpcAggro.FlatDirection returns a unit vector, so its
                // magnitude can never be the distance (the old code read
                // 1 and kept every NPC permanently aggro). Measure the
                // real horizontal distance and derive the unit
                // direction from it.
                Vector3 toPlayer = player.position - transform.position;
                toPlayer.y = 0f;
                flatDistance = toPlayer.magnitude;
                flatToPlayer = flatDistance > 1e-5f
                    ? toPlayer / flatDistance
                    : Vector3.zero;
                m_aggro = NpcAggro.Evaluate(
                    wasAggro, flatDistance,
                    m_aggroEnterRadius, m_aggroExitRadius);
            }

            if (wasAggro && !m_aggro)
            {
                // Aggro just released: resume wandering from a fresh
                // target, with no carry-over of the brake/stuck state.
                m_hasWanderTarget = false;
                m_idleTimer = 0f;
                m_stuckTimer = 0f;
                m_isWalking = false;
                // Aggro released: the Angry glare drops back to Idle.
                if (m_face != null)
                    m_face.SetExpression(NpcFace.Expression.Idle, 0f);
            }

            if (m_aggro)
            {
                if (!wasAggro)
                    m_avoidTimer = 0f;
                // Glare, re-requested each tick: refills after timed faces lapse.
                if (m_face != null)
                    m_face.SetExpression(NpcFace.Expression.Angry, 0f);
                // Pass B: advance the brain decision layer before the
                // chase steering reads its desired velocity.
                TickNpcBrain(player, flatDistance, dt);
                ChasePlayer(flatToPlayer, flatDistance, dt);
                TickStrike(flatDistance, dt);
                return;
            }

            // Phase 6: not chasing (or aggro disabled / no player) — drop
            // any strike in progress. The arm pose releases on its own: the
            // telegraph applies torque only while a phase is running.
            m_strike.Reset();

            // Idle pause after reaching a target (also the short brake
            // after getting wedged on a prop): drive the horizontal
            // velocity to zero and stand still.
            if (m_idleTimer > 0f)
            {
                m_idleTimer -= dt;
                m_isWalking = false;
                m_stuckTimer = 0f;
                SteerWander(Vector3.zero, dt);
                return;
            }

            Vector3 flatToTarget = m_wanderTarget - transform.position;
            flatToTarget.y = 0f; // Only move on XZ plane.

            // No target yet (fresh spawn / recycled NPC), the target
            // turned invalid, or close enough to call it an arrival:
            // pick a fresh point, then idle a moment before walking.
            if (!m_hasWanderTarget
                || flatToTarget.magnitude < m_wanderArriveDistance
                || !IsValidWanderPoint(m_wanderTarget))
            {
                m_wanderTarget = RandomWanderPoint();
                m_hasWanderTarget = true;
                m_idleTimer = Random.Range(m_idlePauseMin, m_idlePauseMax);
                m_isWalking = false;
                m_stuckTimer = 0f;
                SteerWander(Vector3.zero, dt);
                return;
            }

            Vector3 dir = flatToTarget.normalized;

            // Walking straight into a prop (trees/rocks are Environment;
            // a horizontal ray 0.5 m up never clips the floor collider,
            // whose top sits at y 0): drop this target immediately and
            // steer toward a fresh one, no idle pause.
            if (Physics.Raycast(transform.position + Vector3.up * 0.5f, dir,
                                1f, GameLayers.MaskEnvironment))
            {
                m_wanderTarget = RandomWanderPoint();
                m_hasWanderTarget = true;
                flatToTarget = m_wanderTarget - transform.position;
                flatToTarget.y = 0f;
                dir = flatToTarget.normalized;
            }

            // Stuck handling: should be walking but barely moving
            // (wedged against a prop): after m_stuckTime, take a new
            // target and brake for m_stuckBrakeTime.
            Vector3 velocity = m_rb.linearVelocity;
            Vector3 horizVel = new Vector3(velocity.x, 0f, velocity.z);
            if (horizVel.magnitude < m_stuckSpeed)
            {
                m_stuckTimer += dt;
                if (m_stuckTimer >= m_stuckTime)
                {
                    m_wanderTarget = RandomWanderPoint();
                    m_hasWanderTarget = true;
                    m_idleTimer = m_stuckBrakeTime;
                    m_stuckTimer = 0f;
                    m_isWalking = false;
                    SteerWander(Vector3.zero, dt);
                    return;
                }
            }
            else
            {
                m_stuckTimer = 0f;
            }

            // Velocity steering (Phase 5a): the capsule collider's
            // ground friction plus linear damping swamps any push force
            // a mass-1.5 body can apply (the old 5 N AddForce produced
            // ~0 m/s), so the horizontal velocity is driven directly
            // toward the walk pace. linearVelocity.y is left untouched
            // for gravity, collisions and hang-time.
            Vector3 steered = NpcWander.SteerHorizontal(
                horizVel, dir * m_wanderSpeed, m_wanderAccel, dt);
            m_rb.linearVelocity = new Vector3(steered.x, velocity.y, steered.z);
            m_isWalking = true;

            ApplyFacingTorque(dir);
        }

        /// <summary>
        /// Pass B: ticks the brain decision layer once per chase step.
        /// Gathers the neighbour positions for squad separation into the
        /// reused buffer (no per-tick allocations). NpcSquad tracks ids
        /// only, so the positions come from the live-NPC list kept in
        /// sync with the squad registration.
        /// </summary>
        private void TickNpcBrain(Transform player, float flatDistance, float dt)
        {
            if (m_brainAi == null)
                return;

            m_neighbourPositions.Clear();
            for (int i = 0; i < s_liveNpcs.Count; i++)
            {
                NpcController other = s_liveNpcs[i];
                if (other == null || other == this)
                    continue;
                m_neighbourPositions.Add(other.transform.position);
            }

            bool hasPlayer = player != null;
            NpcBrainInput input = new NpcBrainInput(
                transform.position,
                transform.forward,
                hasPlayer ? player.position : transform.position,
                hasPlayer ? player.forward : transform.forward,
                flatDistance,
                hasPlayer,
                m_isDead,
                m_strike.Phase != NpcStrikePhase.Idle,
                m_neighbourPositions);
            m_brainAi.Tick(in input, dt);
        }

        /// <summary>
        /// Phase 5b chase (called only from UpdateWander while m_aggro):
        /// steer toward the player's XZ position with the shared
        /// SteerHorizontal acceleration at m_chaseSpeed, brake to a
        /// standstill near m_attackRange (start braking a speed-dependent
        /// lead time early) while keeping facing on the
        /// player, and detour around a blocked forward prop raycast by
        /// swinging the desired heading kAvoidAngleDeg to the first free
        /// side for up to kAvoidDuration. The NPC never pushes or
        /// damages the player; it just stops at m_attackRange.
        /// </summary>
        private void ChasePlayer(
            Vector3 flatDir, float flatDistance, float dt)
        {
            m_isWalking = true;

            Vector3 chaseVel = m_rb.linearVelocity;
            float horizSpeed =
                new Vector3(chaseVel.x, 0f, chaseVel.z).magnitude;
            float brakeDistance = m_attackRange + Mathf.Clamp(
                horizSpeed * m_brakeLeadTime, 0f, m_brakeLeadMax);

            if (flatDistance <= brakeDistance)
            {
                // Inside the brake window: zero desired velocity (the same
                // acceleration), still facing the player. The speed-based
                // lead covers the low-friction foot's coasting, so the
                // standstill lands near m_attackRange.
                SteerWander(Vector3.zero, dt);
                ApplyFacingTorque(flatDir);
                return;
            }

            // Pass B: the brain decides the chase heading (approach, the
            // encircle arc and squad separation). Its velocity is a
            // direction here — SteerWander drives the actual m_chaseSpeed.
            // A near-zero brain velocity (Alert, Strike, arrived at the
            // slot) falls back to the straight-at-player line.
            Vector3 dir = flatDir;
            Vector3 brainVelocity =
                m_brainAi != null ? m_brainAi.DesiredVelocity : Vector3.zero;
            if (brainVelocity.sqrMagnitude > 1e-6f)
                dir = brainVelocity.normalized;

            if (m_avoidTimer > 0f)
            {
                // Holding a detour heading: swing the straight-at-player
                // direction to the side chosen when the detour started.
                m_avoidTimer -= dt;
                dir = RotateXZ(dir, m_avoidSign * kAvoidAngleDeg);
            }
            else
            {
                // The same prop ray the wander steering uses: 0.5 m up
                // so it never clips the platform top at y 0.
                Vector3 probeOrigin =
                    transform.position + Vector3.up * 0.5f;
                if (Physics.Raycast(probeOrigin, dir, kAvoidProbeDistance,
                                    GameLayers.MaskEnvironment))
                {
                    Vector3 left = RotateXZ(dir, kAvoidAngleDeg);
                    bool leftBlocked = Physics.Raycast(
                        probeOrigin, left, kAvoidProbeDistance,
                        GameLayers.MaskEnvironment);
                    m_avoidSign = leftBlocked ? -1f : 1f;
                    m_avoidTimer = kAvoidDuration;
                    dir = RotateXZ(dir, m_avoidSign * kAvoidAngleDeg);
                }
            }

            SteerWander(dir * m_chaseSpeed, dt);

            // Face the player itself (not the detour heading).
            ApplyFacingTorque(flatDir);
        }

        /// <summary>Phase 6 strike tick (called only from UpdateWander's
        /// FixedUpdate path while m_aggro): advances the pure NpcStrike
        /// timer machine (windup, swing, 2 s cooldown) and telegraphs it
        /// on the right upper-arm AND forearm limbs. inRange pads
        /// m_attackRange by 0.4 m. Facing is not re-applied here:
        /// ChasePlayer already calls ApplyFacingTorque(flatDir) on every
        /// aggro tick before this, so the windup always faces the
        /// player. Torque acts on the arm limbs ONLY — never the root,
        /// the player, colliders or triggers; no damage. Fires
        /// StrikeLanded exactly once, on the tick Swing begins.</summary>
        private void TickStrike(float flatDistance, float dt)
        {
            bool landed = m_strike.Tick(
                dt, flatDistance <= m_attackRange + 0.4f);

            if (m_strike.Phase == NpcStrikePhase.Windup
                || m_strike.Phase == NpcStrikePhase.Swing)
            {
                Rigidbody upper = GetRightUpperArmRb();
                if (upper != null)
                {
                    // Real hinge axis: AddJoint sets the arm joint's
                    // swingAxis to limb-local right, so each limb is
                    // driven about its own transform.right. Negative
                    // pitches a hanging limb forward/up toward the faced
                    // player; positive snaps it back down. Acceleration
                    // mode ignores mass and inertia so the 0.15 kg limb
                    // reliably spins visibly; the 0.4 progress floor
                    // starts the lift at once. Forearm gets half power.
                    float progress =
                        Mathf.Max(0.4f, m_strike.PhaseProgress);
                    float k = m_strike.Phase == NpcStrikePhase.Windup
                        ? -m_strikeRaiseAccel * progress
                        : m_strikeSwingAccel * progress;
                    upper.AddTorque(
                        upper.transform.right * k,
                        ForceMode.Acceleration);
                    Rigidbody lower = GetRightLowerArmRb();
                    if (lower != null)
                        lower.AddTorque(
                            lower.transform.right * (k * 0.5f),
                            ForceMode.Acceleration);
                }
            }

            if (landed)
            {
                StrikeLanded?.Invoke(this);
                AnyStrikeLanded?.Invoke(this);

                // Root cause 2: an NPC strike was silent. The swing
                // impact thud plays at the NPC's striking side (its own
                // transform position) and the ouch vocalises from the
                // NPC transform through the existing spatial helper
                // (rule 18: voice at the NPC).
                SlapAudio.PlayThud(transform.position, 0.45f);
                NpcVoice.Yelp(transform.position, 0.55f, transform,
                    m_voiceTier);
            }
        }

        /// <summary>
        /// Weight pass B: physics reaction for one accepted slap hit,
        /// called right after ApplyLaunchReaction. Wakes and flails every
        /// cached limb rigidbody with a fraction of the root slap impulse
        /// plus a small random tangential kick (WakeUp before forces per
        /// the physics-feel rule: the ragdoll may have gone to sleep
        /// between hits), then kicks a topple spin onto the root about
        /// Cross(up, hit direction) — the horizontal axis that pitches the
        /// body the way it was slapped. ForceMode.Impulse throughout (one
        /// instantaneous push on the current physics step, not a
        /// continuous Force push); the spin is skipped for sweeps, which
        /// trip at the feet with their own topple torque. Allocation-free
        /// after the one-time limb cache is built.</summary>
        private void ApplyLimbHitReaction(in SlapHitInfo hit)
        {
            Vector3 impulse = hit.Impulse;
            float mag = impulse.magnitude;
            if (mag <= 1e-6f)
                return;

            Rigidbody[] limbs = GetLimbRbs();
            for (int i = 0; i < limbs.Length; i++)
            {
                Rigidbody limb = limbs[i];
                if (limb == null || limb.isKinematic)
                    continue;
                limb.WakeUp();
                limb.AddForce(
                    impulse * m_limbHitFraction
                    + Random.insideUnitSphere * (mag * m_limbTangentialFraction),
                    ForceMode.Impulse);
            }

            m_rb.WakeUp();
            if (hit.Kind != SlapKind.Sweep)
                m_rb.AddTorque(
                    Vector3.Cross(Vector3.up, impulse / mag)
                    * (hit.Strength * m_hitSpinTorque),
                    ForceMode.Impulse);
        }

        /// <summary>Weight pass B: lazily builds the one cached array of
        /// every Rigidbody under this NPC except the root — the 8 jointed
        /// limb bodies from NpcBodyBuilder.AddLimbs plus the physics head
        /// from NpcBodyBuilder.AddHeadPhysics (it has its own Rigidbody
        /// since the neck-joint pass, so the head flails directly instead
        /// of through its jointed neighbours). Built once at the first
        /// accepted hit or death, never per frame or per hit.</summary>
        private Rigidbody[] GetLimbRbs()
        {
            if (!m_limbCacheBuilt)
            {
                m_limbCacheBuilt = true;
                var found = new List<Rigidbody>(GetComponentsInChildren<Rigidbody>());
                found.Remove(m_rb);
                m_limbRbs = found.ToArray();
            }
            return m_limbRbs;
        }

        /// <summary>Maps a contact point to a WeightyHit reaction zone from
        /// the existing height thresholds (m_headHitHeight / m_lowHitHeight)
        /// — the one place those zone boundaries are read; the height
        /// reaction below branches on the returned zone instead.</summary>
        private HitZone ZoneForHeight(Vector3 point)
        {
            float feetY = m_rb.position.y - m_feetHalfHeight;
            float h = Mathf.InverseLerp(feetY, feetY + m_npcHeight, point.y);
            if (h >= m_headHitHeight)
                return HitZone.Head;
            if (h < m_lowHitHeight)
                return HitZone.Legs;
            return HitZone.Torso;
        }

        /// <summary>WeightyHit: this NPC owns the slap impulse — SlapHand
        /// and PhotoMode deliver the raw SlapHitInfo without touching
        /// physics. The applied root impulse is ImpulseScale x raw
        /// (0.15..0.45 before zone multipliers): slow swings reel the NPC
        /// in place, fast swings still launch it. UpBias adds an upward
        /// launch component scaled by the same impulse magnitude. Applied
        /// ONCE at the contact point, not the COM: the off-centre hit is
        /// what pitches and spins the body (this replaces the old hand-
        /// applies-raw + NPC-subtracts-(ImpulseScale-1) chain). WakeUp
        /// first: AddForce on a sleeping body does nothing.</summary>
        private void ApplySlapImpulse(in SlapHitInfo hit, in HitResponse r)
        {
            float mag = hit.Impulse.magnitude;
            if (mag <= 1e-6f)
                return;

            m_rb.WakeUp();
            m_rb.AddForceAtPosition(hit.Impulse * r.ImpulseScale,
                hit.Point, ForceMode.Impulse);
            if (r.UpBias > 0f)
                m_rb.AddForce(Vector3.up * (r.UpBias * mag), ForceMode.Impulse);
        }

        /// <summary>Feedback A: zone accepted slaps by contact height over
        /// the feet (zone from ZoneForHeight, scales from WeightyHit).
        /// Whiplash is no longer head-only on/off: r.WhiplashScale (Head
        /// 1.5, Torso 0.5, Legs 0) rides m_headWhiplashTorque on the head
        /// rb (m_headHitTorque on the root fallback) at any height.
        /// Head keeps a downward-flipped spin (tier SpinScale-scaled) and
        /// the limb/root kick, but the kick is now tier-gated (Launch
        /// only). Low: foot kick and topple scaled by r.FootKickScale and
        /// r.ToppleScale; needs a horizontal impulse.</summary>
        private void ApplyHitHeightReaction(Vector3 impulse, float strength,
            HitZone zone, in HitResponse r)
        {
            float mag = impulse.magnitude;
            if (mag <= 1e-6f)
                return;

            // Head snap (or torso half-nudge): extra topple past the
            // baseline, no longer gated on head height alone. Whiplash
            // (r.WhiplashScale Head 1.5 / Torso 0.5 / Legs 0) rides the
            // physics head's Rigidbody when this NPC has one: the neck
            // joint lets the head whip while the torso only keeps the
            // baseline spin from ApplyLimbHitReaction. Hand-placed or
            // prefab NPCs without a head Rigidbody fall back to the old
            // root-spin path.
            Rigidbody whiplashTarget = m_headRb != null ? m_headRb : m_rb;
            float whiplashTorque = m_headRb != null ? m_headWhiplashTorque
                : m_headHitTorque;
            whiplashTarget.WakeUp();
            whiplashTarget.AddTorque(Vector3.Cross(Vector3.up, impulse / mag)
                * (strength * whiplashTorque * r.WhiplashScale), ForceMode.Impulse);

            if (zone == HitZone.Head)
            {
                // Downward-flipped spin adds to the baseline spin, now
                // tier-scaled so Reel-tier head hits barely whirl.
                Vector3 spin = Random.onUnitSphere
                    * (SillyPhysics.SpinTorque * strength * r.SpinScale);
                spin.y = -Mathf.Abs(spin.y);
                m_rb.AddTorque(spin, ForceMode.Impulse);
                // The physics head is in the limb cache, so the kick
                // swings the head itself too. Only Launch-tier cracks
                // snap the clown around.
                if (r.Tier == HitTier.Launch)
                {
                    Vector3 kick = impulse * m_headHitKick;
                    Rigidbody[] limbs = GetLimbRbs();
                    for (int i = 0; i < limbs.Length; i++)
                    {
                        if (limbs[i] == null || limbs[i].isKinematic)
                            continue;
                        limbs[i].AddForce(kick, ForceMode.Impulse);
                    }
                    m_rb.AddForce(kick, ForceMode.Impulse);
                }
            }
            else if (zone == HitZone.Legs)
            {
                // Leg trip: kick the feet out, then topple along the impact.
                Vector3 dirH = new Vector3(impulse.x, 0f, impulse.z);
                if (dirH.sqrMagnitude <= 1e-12f)
                    return;
                dirH.Normalize();
                m_rb.AddForceAtPosition(dirH * (mag * m_lowHitFootKick * r.FootKickScale),
                    m_rb.position - Vector3.up * m_feetHalfHeight, ForceMode.Impulse);
                m_rb.AddTorque(Vector3.Cross(Vector3.up, dirH)
                    * (strength * m_lowHitTopple * r.ToppleScale), ForceMode.Impulse);
            }
        }

        /// <summary>Lazily caches the Rigidbody of the "Arm_R_Lower" limb
        /// that NpcBodyBuilder.AddLimbs builds under the NPC root (same
        /// null-safe lookup as the upper arm).</summary>
        private Rigidbody GetRightLowerArmRb()
        {
            if (m_rightLowerArmRb == null)
            {
                Transform arm = transform.Find("Arm_R_Lower");
                if (arm != null)
                    m_rightLowerArmRb = arm.GetComponent<Rigidbody>();
            }
            return m_rightLowerArmRb;
        }

        /// <summary>Lazily caches the Rigidbody of the "Arm_R_Upper" limb
        /// that NpcBodyBuilder.AddLimbs builds under the NPC root. Null-safe:
        /// stays a plain lookup if the build ever omits limbs.</summary>
        private Rigidbody GetRightUpperArmRb()
        {
            if (m_rightUpperArmRb == null)
            {
                Transform arm = transform.Find("Arm_R_Upper");
                if (arm != null)
                    m_rightUpperArmRb = arm.GetComponent<Rigidbody>();
            }
            return m_rightUpperArmRb;
        }

        /// <summary>Rotate a flat direction in the XZ plane by a yaw
        /// angle (degrees); used for the chase obstacle detour.</summary>
        private static Vector3 RotateXZ(Vector3 dir, float angleDeg)
        {
            float rad = angleDeg * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad);
            float s = Mathf.Sin(rad);
            return new Vector3(dir.x * c - dir.z * s, 0f,
                               dir.x * s + dir.z * c);
        }

        /// <summary>
        /// Yaw-only PD facing, extracted verbatim from UpdateWander so
        /// the chase path faces the player with identical behaviour;
        /// UpdateWander now calls it with its travel direction.
        /// </summary>
        private void ApplyFacingTorque(Vector3 dir)
        {
            // Facing: turn toward the travel direction by yaw only —
            // +z forward faces the target (NpcBodyBuilder's layout).
            // Torque about world up, not MoveRotation: MoveRotation
            // would teleport a dynamic body and fight collisions. The
            // P control adds the righting damping's yaw bite back
            // (ApplySelfRighting subtracts angularVelocity * damping;
            // its own yaw component is ~0 for a near-upright body, so
            // the two torques compose without fighting).
            Vector3 flatForward = transform.forward;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude > 0.0001f)
            {
                float yawErrorDeg =
                    Vector3.SignedAngle(flatForward, dir, Vector3.up);
                float desiredSpinRad = Mathf.Deg2Rad * Mathf.Clamp(
                    yawErrorDeg * m_turnProportional,
                    -m_turnSpeedDeg, m_turnSpeedDeg);
                float spinError = desiredSpinRad
                    + m_uprightDampingWander
                      * Vector3.Dot(m_rb.angularVelocity, Vector3.up);
                m_rb.AddTorque(Vector3.up * (spinError * m_rb.mass),
                    ForceMode.Force);
            }
        }

        /// <summary>
        /// Drives the horizontal velocity toward desiredHorizontal via
        /// the shared pure helper; linearVelocity.y stays untouched.
        /// </summary>
        private void SteerWander(Vector3 desiredHorizontal, float dt)
        {
            Vector3 velocity = m_rb.linearVelocity;
            Vector3 steered = NpcWander.SteerHorizontal(
                new Vector3(velocity.x, 0f, velocity.z), desiredHorizontal,
                m_wanderAccel, dt);
            m_rb.linearVelocity = new Vector3(steered.x, velocity.y, steered.z);
        }

        private Vector3 RandomWanderPoint()
        {
            Vector3 point = Vector3.zero;
            int attempts = 0;
            do
            {
                float x = Random.Range(-m_platformHalfSize + m_wanderMargin,
                                        m_platformHalfSize - m_wanderMargin);
                float z = Random.Range(-m_platformHalfSize + m_wanderMargin,
                                        m_platformHalfSize - m_wanderMargin);
                point = new Vector3(x, transform.position.y, z);
                attempts++;
            } while (!IsValidWanderPoint(point) && attempts < 10);
            return point;
        }

        /// <summary>
        /// A wander target must sit on the platform, at least
        /// m_wanderMinTargetDistance from where the NPC stands, and away
        /// from Environment props: tree trunks (2.2 m cylinders) and
        /// rocks are Environment colliders, so the probe is a 1.2 m
        /// radius sphere centred 1.5 m up (its bottom at 0.3 m stays
        /// clear of the floor collider — GameBootstrap.CreateFloor puts a
        /// unit cube centred at y -0.5, top at y 0 — while clipping
        /// every prop; 1.2 m is the ~1.5 m specced stand-off).
        /// </summary>
        private bool IsValidWanderPoint(Vector3 point)
        {
            Vector3 flat = point - transform.position;
            flat.y = 0f;
            if (flat.magnitude < m_wanderMinTargetDistance)
                return false;
            if (Mathf.Abs(point.x) > m_platformHalfSize
                || Mathf.Abs(point.z) > m_platformHalfSize)
                return false; // Ensure it's on the platform.
            return !Physics.CheckSphere(
                point + Vector3.up * 1.5f, 1.2f, GameLayers.MaskEnvironment);
        }

        // -------------------------------------------------------------------------
        // Self-righting (inflatable clown)
        // -------------------------------------------------------------------------

        /// <summary>
        /// Applies a torque that keeps the NPC upright (Plan A3: tilt-proportional).
        /// torque = Cross(up, up_world) * strength * (1 + tilt/90°) - angularVelocity * damping
        /// The tilt factor doubles the righting torque when the NPC is near-flat (90°),
        /// so even a gently tipped NPC recovers firmly.
        /// </summary>
        private void ApplySelfRighting(float strength, float damping)
        {
            Vector3 cross = Vector3.Cross(transform.up, Vector3.up);
            float tilt = Vector3.Angle(transform.up, Vector3.up);
            float tiltFactor = 1f + tilt / 90f; // 1.0 at upright → ~2.0 at 90° flat
            Vector3 torque = cross * strength * tiltFactor - m_rb.angularVelocity * damping;
            m_rb.AddTorque(torque, ForceMode.Force);
        }

        // -------------------------------------------------------------------------
        // State transitions
        // -------------------------------------------------------------------------

        /// <summary>
        /// In Tumbling: if speed drops below settleSpeed and the NPC is on ground,
        /// transition to GettingUp. If below kill height, despawn.
        /// </summary>
        private void CheckTransitionToGettingUp()
        {
            if (transform.position.y < m_killHeight)
            {
                Despawn();
                return;
            }

            // Knockdown lockout: while a swept NPC is still held down, stay
            // in Tumbling (pure physics, no self-righting torque is applied
            // there) and do not let the settle timer accumulate, so the
            // full m_knockdownTime passes before normal GettingUp recovery.
            if (m_knockdownTimer > 0f)
            {
                m_settleTimer = 0f;
                return;
            }

            // Max-tumble safety: a slowly rocking NPC can hold its speed just
            // above settleSpeed forever, so the settle timer below never
            // fills and the body would lie flat (Tumbling applies no righting
            // torque). Cap the Tumbling time and force the same GettingUp
            // transition the settle path performs. The knockdown countdown
            // returned above, so it is never cut short, and the m_isDead
            // check keeps a dead NPC passive.
            m_tumbleTimer += Time.fixedDeltaTime;
            if (!m_isDead && m_tumbleTimer > m_maxTumbleTime)
            {
                EnterGettingUp();
                return;
            }

            if (m_rb.linearVelocity.magnitude < m_settleSpeed)
            {
                m_settleTimer += Time.fixedDeltaTime;
                if (m_settleTimer >= m_settleTime)
                    EnterGettingUp();
            }
            else
            {
                m_settleTimer = 0f;
            }
        }

        /// <summary>
        /// Shared Tumbling -> GettingUp transition, used by the normal
        /// settle path and by the m_maxTumbleTime safety above.
        /// </summary>
        private void EnterGettingUp()
        {
            m_state = State.GettingUp;
            m_aggro = false;
            m_settleTimer = 0f;
            m_tumbleTimer = 0f;
            // The recovery animation plays with a strained face.
            if (m_face != null)
                m_face.SetExpression(NpcFace.Expression.Recover, 1.5f);
        }

        /// <summary>
        /// In GettingUp: if the NPC is roughly upright, transition back to Wander.
        /// </summary>
        private void CheckTransitionToWander()
        {
            // Check if upright: the angle between transform.up and Vector3.up should be small.
            float dot = Vector3.Dot(transform.up, Vector3.up);
            if (dot > 0.9f) // Within ~25 degrees of upright.
            {
                // Also ensure speed is low.
                if (m_rb.linearVelocity.magnitude < m_settleSpeed * 2f)
                {
                    m_state = State.Wander;
                    m_settleTimer = 0f;
                    // Phase 5a: start the steering clean; a fresh target
                    // is picked on the first UpdateWander tick.
                    m_hasWanderTarget = false;
                    m_idleTimer = 0f;
                    m_stuckTimer = 0f;
                    m_isWalking = false;
                }
            }
        }

        /// <summary>
        /// Check if the NPC fell off the platform and needs despawning.
        /// </summary>
        private void CheckDespawn()
        {
            if (transform.position.y < m_killHeight)
            {
                Despawn();
            }
        }

        // -------------------------------------------------------------------------
        // Despawn / respawn
        // -------------------------------------------------------------------------

        /// <summary>
        /// Kill the NPC in place (Phase 2b): it stays down as a passive
        /// ragdoll until the kill-height path in CheckDespawn or the
        /// spawner's corpse cap eventually destroys it. Idempotent —
        /// later hits never even reach it because OnHit early-outs once
        /// the NPC is dead.
        /// </summary>
        private void Die()
        {
            if (m_isDead)
                return;
            // Cast pass: death drops the hat too. Runs before m_isDead
            // flips because DetachHat early-outs on a dead NPC; a
            // killing slap already stripped the hat in the accepted
            // branch above, leaving m_hat null and this a no-op.
            if (m_hat != null)
                DetachHat(new SlapHitInfo(transform.position + Vector3.up,
                    Vector3.up * 3f, SlapKind.Slap, 0.5f));
            m_isDead = true;
            m_state = State.Dead;
            m_aggro = false;
            // End the silly hang-time window so kill gravity pulls the body
            // straight down; the knockdown/settle/tumble timers no longer
            // matter because the Dead state skips every transition check.
            m_hangTimer = 0f;
            m_launchGravityGraceTimer = 0f;
            m_tumbleTimer = 0f;

            // Weight pass B: Dead runs no upright/facing/wander/strike
            // force (verified: the FixedUpdate switch only despawn-checks
            // for State.Dead), but a standing corpse still coasts upright
            // on the killing slap's momentum. One-time downward impulse on
            // the root plus waking every limb folds the ragdoll down right
            // away. Die() is guarded by m_isDead, so this lands exactly
            // once per NPC.
            m_rb.WakeUp();
            m_rb.AddForce(
                Vector3.down * m_deathSlumpImpulse, ForceMode.Impulse);
            Rigidbody[] corpseLimbs = GetLimbRbs();
            for (int i = 0; i < corpseLimbs.Length; i++)
                if (corpseLimbs[i] != null)
                    corpseLimbs[i].WakeUp();

            // Dead is final: NpcFace ignores later requests; ResetToIdle
            // (recycle) clears it. m_face is a MonoBehaviour: explicit
            // null check, never ?..
            if (m_face != null)
                m_face.SetExpression(NpcFace.Expression.Dead, 0f);

            // The killing slap already yelped in OnHit's accepted branch;
            // no second sound here (keeping it simple).

            // Announce the death, then tell the spawner this NPC no longer
            // counts as alive and hand the corpse to its cap. Do NOT
            // Destroy here and do NOT set m_despawned: a body that later
            // slides below m_killHeight must still go through Despawn(),
            // and the spawner's m_alive set dedupes that NotifyDespawn.
            Died?.Invoke(this);
            AnyDied?.Invoke(this);
            if (m_spawner != null)
            {
                m_spawner.NotifyDespawn(this);
                m_spawner.RegisterCorpse(this);
            }
        }

        private void Despawn()
        {
            if (m_despawned)
                return;
            m_despawned = true;
            Debug.Log("[NpcController] Despawn " + name + " at " + transform.position + " state=" + m_state);
            // Notify the spawner before destroying.
            if (m_spawner != null)
            {
                m_spawner.NotifyDespawn(this);
            }
            Destroy(gameObject);
        }

        // -------------------------------------------------------------------------
        // Public helpers (used by spawner / bootstrap)
        // -------------------------------------------------------------------------

        /// <summary>
        /// Called by the spawner after an NPC is destroyed and being replaced.
        /// Resets the NPC to its initial state.
        /// </summary>
        public void ResetToWander()
        {
            m_state = State.Wander;
            m_settleTimer = 0f;
            m_tumbleTimer = 0f;
            m_hitCooldownTimer = 0f;
            m_sweepCooldownTimer = 0f;
            m_knockdownTimer = 0f;
            m_despawned = false;
            // Phase 5a: clear the wander steering state so a recycled
            // NPC picks a fresh target instead of inheriting a pause.
            m_hasWanderTarget = false;
            m_idleTimer = 0f;
            m_stuckTimer = 0f;
            m_isWalking = false;
            // Phase 5b: a recycled NPC must not inherit an aggro lock.
            m_aggro = false;
            m_avoidTimer = 0f;
            // Pass B: the brain must not inherit an aggro lock, an Alert
            // pause or a Dead flag either.
            if (m_brainAi != null)
                m_brainAi.Reset();
            // Phase 2b: a recycled NPC must not inherit a dead flag or
            // missing health or a frozen Dead face.
            m_isDead = false;
            m_health = NpcDamage.MaxHealth;
            if (m_face != null)
                m_face.ResetToIdle();
            m_rb.linearVelocity = Vector3.zero;
            m_rb.angularVelocity = Vector3.zero;
            // Physics head: a recycled NPC must not inherit whiplash
            // velocity or a wound-up neck pose; snap the head back to the
            // local pose captured at build (null-guarded: hand-placed or
            // prefab NPCs have no physics head).
            if (m_headRb != null)
            {
                m_headRb.WakeUp();
                m_headRb.linearVelocity = Vector3.zero;
                m_headRb.angularVelocity = Vector3.zero;
                m_headRb.transform.localPosition = m_headHomeLocalPosition;
                m_headRb.transform.localRotation = m_headHomeLocalRotation;
            }
            transform.rotation = Quaternion.identity;

            // Silly physics: clear hang time and any live squash pulse so a
            // recycled NPC spawns at rest and visually neutral.
            m_hangTimer = 0f;
            m_launchGravityGraceTimer = 0f;
            m_squashActive = false;
            if (m_visualPivot != null)
                m_visualPivot.localScale = m_visualPivotBaseScale;
        }

        // -------------------------------------------------------------------------
        // Factory
        // -------------------------------------------------------------------------

        /// <summary>
        /// Factory that builds an NPC from code primitives: capsule body,
        /// sphere head child, and one Rigidbody on the root.
        /// </summary>
        public static NpcController Create(Vector3 position, NpcSpawner spawner)
        {
            var go = new GameObject("Npc");
            go.transform.position = position;
            go.layer = GameLayers.NPC;

            // Short torso: radius 0.35, spanning y = 0 (hip level) up to
            // 0.9 (neck), so the jointed legs hanging from the hips down to
            // -0.8 stay visible for their whole reach. The primitive
            // CapsuleCollider (height 2, radius 0.5, never overridden here)
            // scales with the transform, so it still matches the mesh. The
            // head (unchanged: y = 1, radius 0.3, bottom at 0.7) overlaps
            // the torso top at 0.9; head top stays 1.3, total height 2.1 m.
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.transform.SetParent(go.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            body.transform.localScale = new Vector3(0.7f, 0.45f, 0.7f);
            body.layer = GameLayers.NPC;
            // Curated cast (NpcLook) replaces per-channel Random.Range,
            // which produced garish pinks and purples. The out vars live
            // here, outside the material blocks, so AddHat below can see
            // shirt and hatIndex; hasHat says whether this NPC wears a
            // hat at all (3 of every 5 do).
            NpcLook.Next(out Color shirt, out Color skin, out Color hat, out int hatIndex, out bool hasHat);
            ToonMeshes.Swap(body, ToonMeshes.Torso());
            NpcLook.Outfit(shirt, out Color pants, out Color shoes);
            var bodyMat = DefaultLitMaterial.CreateInk(0.012f, 1f);
            if (bodyMat != null)
            {
                bodyMat.color = shirt;
                bodyMat.SetColor("_TrimColor", pants);
                bodyMat.SetFloat("_TrimHeight", 0.30f);
                bodyMat.SetFloat("_Glossiness", 0f); // cloth does not shine
                body.GetComponent<Renderer>().material = bodyMat;
            }

            // Sphere head child.
            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.transform.SetParent(go.transform, false);
            head.transform.localPosition = new Vector3(0, 1f, 0);
            head.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
            head.layer = GameLayers.NPC;
            ToonMeshes.Swap(head, ToonMeshes.Head());
            var headMat = DefaultLitMaterial.CreateInk(0.012f, 1f);
            if (headMat != null)
            {
                headMat.color = skin;
                head.GetComponent<Renderer>().material = headMat;
            }

            // One non-kinematic Rigidbody on root.
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 1.5f;
            rb.linearDamping = 0.1f;
            rb.angularDamping = 0.5f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            // Invisible support capsule on the root Rigidbody GameObject
            // (AddComponent: no renderer, never visible). Before the torso
            // was shortened, the torso collider itself spanned y = -0.8 to
            // +0.8 around the pivot and held the NPC up; now only the
            // jointed limb rigidbodies reach the floor and they cannot
            // carry the torso through their loose joints, so the NPC
            // crumples. Recreate the old extents exactly: centre on the
            // pivot, radius 0.35, height 1.6, so the bottom sits at foot
            // level (-0.8) and the standing root y is kFeetBelowRoot. Must
            // run BEFORE NpcBodyBuilder.AddLimbs so the ignore-collision
            // pass (GetComponentsInChildren<Collider>) covers it and limbs
            // hang through it. Being on the root GameObject it shares the
            // NPC layer (slap queries use GameLayers.MaskNPC) and the root
            // carries NpcController, so a hit here resolves through
            // GetComponentInParent<ISlappable> exactly like a torso hit.
            var support = go.AddComponent<CapsuleCollider>();
            support.radius = kSupportRadius;
            support.height = kSupportHeight;
            support.center = Vector3.zero;

            // Ragdoll-style arms and legs (8 jointed capsules, each with its
            // own Rigidbody + CapsuleCollider, children of the root). Must
            // run after the root Rigidbody exists (the joints connect to it)
            // and before the feet snap below. Limbs get a slightly lighter
            // tint of the body colour: Create already tints, so a matched
            // variant instead of the exact body material.
            Material limbMat = null;
            if (bodyMat != null)
            {
                limbMat = new Material(bodyMat);
                Color limbColor = bodyMat.color;
                limbMat.color = new Color(
                    Mathf.Clamp01(limbColor.r * 1.15f + 0.05f),
                    Mathf.Clamp01(limbColor.g * 1.15f + 0.05f),
                    Mathf.Clamp01(limbColor.b * 1.15f + 0.05f),
                    limbColor.a);
            }
            if (limbMat != null)
                limbMat.SetFloat("_TrimHeight", 0f);
            NpcBodyBuilder.AddLimbs(go, limbMat, body.transform, skin, pants, shoes);

            // Cartoon shirt pattern on the torso only: white / near-white
            // stripes, so the per-NPC shirt tint above keeps supplying the
            // hue. Applied after the limbMat clone so limbs stay flat
            // colour. The texture is cached and shared (ProceduralTextures),
            // and every NPC already had its own torso material, so this
            // adds no draw calls.
            if (bodyMat != null)
            {
                bodyMat.mainTexture = ProceduralTextures.ShirtPattern();
                bodyMat.mainTextureScale = new Vector2(2f, 1f);
            }

            // Reactive cartoon face parented to the head, tinted to match
            // the head. Built after the limbs so the face's primitive
            // colliders (destroyed inside Build) never enter the limb
            // collision-ignore matrix; it stays collider-free afterwards.
            NpcFace face = NpcFace.Build(go.transform, head.transform, headMat);

            // Rule-10 re-derivation for the physics head: NpcFace.Build
            // parents the Face to the head's PARENT (so the head's 0.6
            // scale never shrinks the parts) at the head's local centre —
            // it would hang in mid-air once the head whips on its neck
            // joint. Reparent the Face onto the head itself: the head
            // pivot is the sphere centre, so the local position is zero,
            // and dividing out the head's local scale keeps the parts at
            // their original world size (shoulders/hips/neck joints ride
            // the torso root and need no change).
            if (face != null)
            {
                Transform headT = head.transform;
                face.transform.SetParent(headT, false);
                face.transform.localPosition = Vector3.zero;
                face.transform.localRotation = Quaternion.identity;
                Vector3 headScale = headT.localScale;
                face.transform.localScale = new Vector3(
                    1f / headScale.x, 1f / headScale.y, 1f / headScale.z);
            }

            // Silly hat (curated cast, NpcLook): only 3 of every 5 NPCs
            // wear one (hasHat). Built after NpcFace.Build so the face
            // never sweeps hat colliders; AddHat hangs every part off a
            // "Hat" root under the physics head so the hat rides the
            // head's whiplash through the neck joint, and hat parts
            // destroy their colliders with DestroyImmediate on creation.
            // Keep the returned root so the controller can DetachHat it.
            Transform hatRoot = null;
            if (hasHat)
                hatRoot = NpcLook.AddHat(head.transform, shirt, hatIndex);
            NpcLook.AddFeatures(head.transform, headMat, skin, hasHat);

            // Plan A4: snap feet to y=0 on spawn. The foot level sits
            // kFeetBelowRoot below the pivot (the legs reach there, the
            // short torso no longer does), so raise the pivot exactly that
            // high — the same 0.8 m the old full-height torso collider gave
            // via bounds.extents.y. No collider/bounds read here, so the
            // stale-bounds-after-creation trap and the fresh limb capsules
            // cannot change the snap value.
            var capsule = body.GetComponent<CapsuleCollider>();
            go.transform.position = new Vector3(position.x, kFeetBelowRoot, position.z);

            var controller = go.AddComponent<NpcController>();
            controller.m_spawner = spawner;
            // Cast pass: hand over the hat root (null = this NPC never
            // had a hat) so slaps and death can knock it off.
            controller.m_hat = hatRoot;
            // Cache the physics-critical/behaviour references before any
            // controller code can run (Awake already fired ApplyLowCenter-
            // OfMass during AddComponent, and Create repeats it below).
            controller.SetTorso(capsule);
            controller.m_supportCollider = support;
            controller.SetFace(face);

            // Physics head: give the head child its own Rigidbody and
            // neck CharacterJoint to the root (NpcBodyBuilder.AddHead-
            // Physics). Called after AddLimbs, whose pairwise collider-
            // ignore pass (GetComponentsInChildren<Collider>) already
            // includes the head collider created above, so the head never
            // self-collides with the torso, support capsule or limbs once
            // it is its own body; after the controller exists so the
            // serialized m_headMass is read; and after the Face
            // reparenting above, so the face rides the head through the
            // joint. The root support collider and low centre of mass
            // (unchanged) keep the standing height — the 0.5 kg head
            // weight rides the neck joint into the root.
            controller.m_headRb = NpcBodyBuilder.AddHeadPhysics(
                go.transform, head.transform, rb, body.transform, controller.m_headMass);
            if (controller.m_headRb != null)
            {
                controller.m_headHomeLocalPosition = head.transform.localPosition;
                controller.m_headHomeLocalRotation = head.transform.localRotation;
            }

            // Plan A1: set center of mass after controller is created.
            controller.ApplyLowCenterOfMass();

            return controller;
        }
    }
}
