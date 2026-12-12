using System.Collections.Generic;
using UnityEngine;

namespace WhackySlappy.NPC
{
    /// <summary>
    /// Lifecycle states of the NPC brain (pass B of the framework). Pure
    /// state: the brain never touches Unity components, the controller
    /// maps DesiredVelocity onto its own steering.
    /// </summary>
    public enum NpcBrainState
    {
        /// <summary>Not aggro: no chase steering from the brain.</summary>
        Idle,
        /// <summary>Wandering (reserved for the wander branch; the
        /// controller currently keeps its own wander steering).</summary>
        Wander,
        /// <summary>Aggro just flipped on: a short pause before the
        /// approach starts.</summary>
        Alert,
        /// <summary>Closing on the player from outside the ring.</summary>
        Approach,
        /// <summary>On the formation slot: arcing around the player
        /// instead of walking the straight line.</summary>
        Encircle,
        /// <summary>In range and swinging: the brain stands still.</summary>
        Strike,
        /// <summary>A strike just ended: a short settle before moving
        /// again.</summary>
        Recover,
        /// <summary>The NPC is dead: sticky until Reset().</summary>
        Dead,
    }

    /// <summary>
    /// One tick of world facts, gathered by the controller. A readonly
    /// struct passed by 'in' to Tick: no copying, no mutation after
    /// construction. Neighbours may be null (no separation); the brain
    /// only reads the list.
    /// </summary>
    public readonly struct NpcBrainInput
    {
        public readonly Vector3 Self;
        public readonly Vector3 SelfForward;
        public readonly Vector3 Player;
        public readonly Vector3 PlayerForward;
        /// <summary>Horizontal distance Self -> Player. The controller
        /// already measures it; the brain does not recompute it.</summary>
        public readonly float Distance;
        /// <summary>False when there is no player to chase.</summary>
        public readonly bool IsPlayerVisible;
        public readonly bool IsDead;
        /// <summary>True while a strike phase is running: the brain
        /// stands still in Strike instead of chasing.</summary>
        public readonly bool IsStriking;
        /// <summary>Positions of the other live squad members (a reused
        /// list is fine; no per-tick allocations). May be null.</summary>
        public readonly IReadOnlyList<Vector3> Neighbours;

        public NpcBrainInput(
            Vector3 self, Vector3 selfForward,
            Vector3 player, Vector3 playerForward,
            float distance, bool isPlayerVisible, bool isDead,
            bool isStriking, IReadOnlyList<Vector3> neighbours)
        {
            Self = self;
            SelfForward = selfForward;
            Player = player;
            PlayerForward = playerForward;
            Distance = distance;
            IsPlayerVisible = isPlayerVisible;
            IsDead = isDead;
            IsStriking = isStriking;
            Neighbours = neighbours;
        }
    }

    /// <summary>
    /// The NPC brain (pass B): aggro hysteresis plus the
    /// Approach / Encircle / Strike / Recover decision layer on top of
    /// NpcSteering. A plain C# class (no MonoBehaviour): the controller
    /// ticks it from its FixedUpdate path and applies DesiredVelocity.
    /// Allocation-free per tick: no LINQ, no new lists, no string
    /// building.
    /// </summary>
    public class NpcBrain
    {
        // Aggro just flipped on: stand still this long before closing.
        private const float kAlertSeconds = 0.25f;
        // A strike just ended: settle this long before moving again.
        private const float kRecoverSeconds = 0.3f;
        // Encircle triggers within this factor of the ring radius around
        // the NPC's formation slot.
        private const float kSlotEnterFactor = 1.4f;
        // Below this squared magnitude a direction/velocity counts as zero.
        private const float kMinSqr = 1e-10f;

        private readonly NpcBrainConfig m_config;

        private NpcBrainState m_state = NpcBrainState.Idle;
        private bool m_aggro;
        private bool m_dead;
        private bool m_wasStriking;
        private float m_alertTimer;
        private float m_recoverTimer;

        /// <summary>
        /// NpcSquad id this NPC is registered under (set by the controller
        /// in OnEnable). Used to look up the formation slot; an unregistered
        /// id falls back to the single front slot.
        /// </summary>
        public int SquadId { get; set; } = -1;

        /// <summary>Current lifecycle state.</summary>
        public NpcBrainState State
        {
            get { return m_state; }
        }

        /// <summary>Desired horizontal velocity in m/s (zero while Idle,
        /// Alert, Strike, Recover or Dead).</summary>
        public Vector3 DesiredVelocity { get; private set; }

        /// <summary>Point the NPC should face: the player while visible,
        /// otherwise straight ahead of itself.</summary>
        public Vector3 FaceTarget { get; private set; }

        public NpcBrain(NpcBrainConfig config)
        {
            m_config = config != null ? config : new NpcBrainConfig();
        }

        /// <summary>
        /// Clears every bit of state. The controller calls this when an NPC
        /// is recycled (ResetToWander) so a reused body does not inherit a
        /// dead flag or an aggro lock.
        /// </summary>
        public void Reset()
        {
            m_state = NpcBrainState.Idle;
            m_aggro = false;
            m_dead = false;
            m_wasStriking = false;
            m_alertTimer = 0f;
            m_recoverTimer = 0f;
            DesiredVelocity = Vector3.zero;
            FaceTarget = Vector3.zero;
        }

        /// <summary>
        /// Advances the brain one fixed step. dt is the fixed timestep.
        /// </summary>
        public void Tick(in NpcBrainInput input, float dt)
        {
            // Dead is sticky: nothing revives an NPC except Reset().
            if (input.IsDead)
                m_dead = true;
            if (m_dead)
            {
                m_state = NpcBrainState.Dead;
                DesiredVelocity = Vector3.zero;
                FaceTarget = input.Player;
                return;
            }

            Vector3 selfFlat = Flatten(input.Self);

            // Aggro hysteresis (NpcAggro.Evaluate): enter inside
            // aggroEnterRadius, hold until aggroExitRadius, drop at once
            // when the player is not visible.
            bool wasAggro = m_aggro;
            m_aggro = input.IsPlayerVisible
                && NpcAggro.Evaluate(
                    m_aggro, input.Distance,
                    m_config.aggroEnterRadius, m_config.aggroExitRadius);
            if (m_aggro && !wasAggro)
                m_alertTimer = kAlertSeconds;

            // Face the player while visible, otherwise straight ahead.
            FaceTarget = input.IsPlayerVisible
                ? input.Player
                : input.Self + input.SelfForward;

            if (!m_aggro)
            {
                m_state = NpcBrainState.Idle;
                DesiredVelocity = Vector3.zero;
                return;
            }

            // Strike just ended: remember it so the next tick can settle.
            bool striking = input.IsStriking;
            if (m_wasStriking && !striking)
                m_recoverTimer = kRecoverSeconds;
            m_wasStriking = striking;

            // In range and swinging: stand still (the controller brakes to
            // a stop inside the brake window anyway).
            if (striking)
            {
                m_state = NpcBrainState.Strike;
                DesiredVelocity = Vector3.zero;
                return;
            }

            // Just after a strike: a short settle before moving again.
            if (m_recoverTimer > 0f)
            {
                m_recoverTimer -= dt;
                m_state = NpcBrainState.Recover;
                DesiredVelocity = Vector3.zero;
                return;
            }

            // Aggro just flipped on: a beat before closing in.
            if (m_alertTimer > 0f)
            {
                m_alertTimer -= dt;
                m_state = NpcBrainState.Alert;
                int alertSlotIndex = NpcSquad.IndexOf(SquadId);
                int alertSlotCount = NpcSquad.Count;
                if (alertSlotIndex < 0)
                {
                    alertSlotIndex = 0;
                    alertSlotCount = 1;
                }
                Vector3 alertSlot = NpcSteering.SlotTarget(
                    input.Player, input.PlayerForward,
                    alertSlotIndex, alertSlotCount,
                    m_config.ringRadius, 0f);
                // Stalk at half speed toward the slot instead of standing
                // still: a zero brain velocity makes the controller fall
                // back to a straight-line heading, which would walk the
                // NPC straight through its own alert beat.
                DesiredVelocity = NpcSteering.SeekTo(
                    selfFlat, alertSlot, m_config.chaseSpeed) * 0.5f;
                return;
            }

            // Formation slot from the squad registry (no allocations): an
            // unregistered or lone NPC gets the single front slot.
            int slotIndex = NpcSquad.IndexOf(SquadId);
            int slotCount = NpcSquad.Count;
            if (slotIndex < 0)
            {
                slotIndex = 0;
                slotCount = 1;
            }
            Vector3 slot = NpcSteering.SlotTarget(
                input.Player, input.PlayerForward,
                slotIndex, slotCount, m_config.ringRadius, 0f);

            // Squad separation: push away from crowding squadmates so the
            // ring does not collapse into one body.
            Vector3 separation = Vector3.zero;
            IReadOnlyList<Vector3> neighbours = input.Neighbours;
            if (neighbours != null && neighbours.Count > 0)
            {
                separation = NpcSteering.Separation(
                    selfFlat, neighbours,
                    m_config.separationRadius, m_config.separationWeight)
                    * m_config.chaseSpeed;
            }

            Vector3 toSlot = slot - selfFlat;
            float slotDistance = toSlot.magnitude;

            if (slotDistance <= kSlotEnterFactor * m_config.ringRadius)
            {
                // On the slot: arc around the player instead of walking the
                // straight line. The tangential blend curves the heading;
                // the ease keeps the NPC from jittering once it reaches the
                // slot point.
                Vector3 arc = NpcSteering.Tangential(
                    selfFlat, slot, m_config.tangentWeight);
                if (arc.sqrMagnitude > kMinSqr)
                    arc.Normalize();
                float ease = m_config.ringRadius > 1e-4f
                    ? Mathf.Clamp01(slotDistance / m_config.ringRadius)
                    : 1f;
                DesiredVelocity =
                    arc * (m_config.chaseSpeed * ease) + separation;
                m_state = NpcBrainState.Encircle;
                return;
            }

            // Far from the slot: close on this NPC's own ring slot, so
            // each one takes its own lane from the moment it aggros
            // instead of every NPC walking the same line at the player.
            DesiredVelocity = NpcSteering.SeekTo(
                selfFlat, slot, m_config.chaseSpeed) + separation;
            m_state = NpcBrainState.Approach;
        }

        private static Vector3 Flatten(Vector3 v)
        {
            v.y = 0f;
            return v;
        }
    }
}