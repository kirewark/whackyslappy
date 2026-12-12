using System.Collections.Generic;
using UnityEngine;

namespace WhackySlappy.NPC
{
    /// <summary>
    /// Pure steering math for the NPC brain (pass A of the framework).
    /// Every method is a static function of plain Vector3/Mathf values:
    /// no MonoBehaviour, no state, no per-call allocations. Behaviour
    /// scripts decide when and with which inputs these run.
    /// </summary>
    public static class NpcSteering
    {
        /// <summary>
        /// Velocity that moves 'self' straight towards 'target' at 'speed'.
        /// Zero when the two points coincide.
        /// </summary>
        public static Vector3 SeekTo(Vector3 self, Vector3 target, float speed)
        {
            Vector3 delta = target - self;
            float sqrMagnitude = delta.sqrMagnitude;
            if (sqrMagnitude < 1e-10f)
                return Vector3.zero;
            return delta * (speed / Mathf.Sqrt(sqrMagnitude));
        }

        /// <summary>
        /// SeekTo with arrival slowing: at full speed outside 'slowRadius',
        /// then the speed ramps down linearly with the remaining distance
        /// until it reaches zero at the target.
        /// </summary>
        public static Vector3 Arrive(Vector3 self, Vector3 target, float speed, float slowRadius)
        {
            Vector3 delta = target - self;
            float distance = delta.magnitude;
            if (distance < 1e-6f)
                return Vector3.zero;
            float t = slowRadius > 0f ? Mathf.Min(1f, distance / slowRadius) : 1f;
            return delta * ((speed * t) / distance);
        }

        /// <summary>
        /// A point on the ring of radius 'ringRadius' around 'player', one
        /// slot per member. Slot 0 (with 'slotAngleOffset' 0) sits directly
        /// in front of the player along 'playerForward'; angles grow towards
        /// the player's right. The ring stays horizontal: the height of
        /// 'playerForward' is ignored. Returns 'player' when 'slotCount'
        /// is not positive.
        /// </summary>
        public static Vector3 SlotTarget(
            Vector3 player, Vector3 playerForward, int slotIndex, int slotCount,
            float ringRadius, float slotAngleOffset)
        {
            if (slotCount <= 0)
                return player;

            Vector3 forward = playerForward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-10f)
                forward = Vector3.forward;
            forward.Normalize();
            // Right-hand rule in Unity's left-handed space: up x forward
            // gives the direction to the player's right.
            Vector3 right = Vector3.Cross(Vector3.up, forward);

            // Same slot spacing as NpcSquad.GetSlot: 360 degrees over the
            // whole ring, wrapped into [0, slotCount).
            int slot = ((slotIndex % slotCount) + slotCount) % slotCount;
            float angleDeg = slotAngleOffset + slot * (360f / slotCount);
            float rad = angleDeg * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            Vector3 dir = forward * cos + right * sin;
            return player + dir * ringRadius;
        }

        /// <summary>
        /// Blend of a radial approach and a sideways push: the unit vector
        /// towards 'target' plus 'tangentWeight' times a horizontal vector
        /// perpendicular to it (up x radial: 90 degrees to the right of
        /// travel). Useful for orbiting instead of beelining.
        /// Zero when the two points coincide.
        /// </summary>
        public static Vector3 Tangential(Vector3 self, Vector3 target, float tangentWeight)
        {
            Vector3 delta = target - self;
            if (delta.sqrMagnitude < 1e-10f)
                return Vector3.zero;
            Vector3 radial = delta.normalized;
            Vector3 tangent = Vector3.Cross(Vector3.up, radial);
            return radial + tangent * tangentWeight;
        }

        /// <summary>
        /// Push away from crowding neighbours: for every position in
        /// 'others' closer than 'radius', a unit vector away from it
        /// weighted by (radius - distance) / radius, so closer neighbours
        /// push harder. Scaled by 'weight'. Zero when no neighbour is
        /// inside the radius.
        /// </summary>
        public static Vector3 Separation(
            Vector3 self, IReadOnlyList<Vector3> others, float radius, float weight)
        {
            Vector3 push = Vector3.zero;
            for (int i = 0; i < others.Count; i++)
            {
                Vector3 delta = self - others[i];
                float distance = delta.magnitude;
                if (distance < 1e-6f || distance >= radius)
                    continue;
                float strength = (radius - distance) / radius;
                push += (delta / distance) * strength;
            }
            return push * weight;
        }
    }
}