using System;

namespace WhackySlappy.NPC
{
    /// <summary>
    /// Tuning values for the NPC brain (pass A of the framework). Plain
    /// serializable data with design defaults; the behaviour script owns
    /// the instance and exposes the values it wants to tune as
    /// [SerializeField] overrides.
    /// </summary>
    [Serializable]
    public class NpcBrainConfig
    {
        /// <summary>Distance at which an idle NPC starts chasing.</summary>
        public float aggroEnterRadius = 14f;

        /// <summary>Distance past which an aggro NPC drops the chase.</summary>
        public float aggroExitRadius = 19f;

        /// <summary>Chase speed in metres per second.</summary>
        public float chaseSpeed = 3.3f;

        /// <summary>Wander speed in metres per second.</summary>
        public float wanderSpeed = 1.1f;

        /// <summary>Radius of the ring the squad holds around the player.</summary>
        public float ringRadius = 2.2f;

        /// <summary>Sideways orbit push on the chase path (0 = beeline).</summary>
        public float tangentWeight = 0.35f;

        /// <summary>Neighbour distance that counts as crowding.</summary>
        public float separationRadius = 1.2f;

        /// <summary>Strength multiplier of the crowding push.</summary>
        public float separationWeight = 0.6f;

        /// <summary>Seconds between ring slot refreshes.</summary>
        public float slotRefreshSeconds = 0.25f;

        // preferredRange and strafeWeight are reserved for the future
        // ranged branch (keep a firing distance, strafe sideways while
        // shooting). The melee brain of pass B does not read them yet.

        /// <summary>Reserved (ranged branch): distance to keep from the player.</summary>
        public float preferredRange = 8f;

        /// <summary>Reserved (ranged branch): sideways drift strength.</summary>
        public float strafeWeight = 0.5f;
    }
}