using System.Collections.Generic;

namespace WhackySlappy.NPC
{
    /// <summary>
    /// Static registry of the live NPCs (pass A of the framework).
    /// Registration order defines the ring slot: the first registered NPC
    /// holds slot 0, the next slot 1, and so on. GetSlot maps a slot index
    /// and a squad size to the ring angle in degrees, so the formation
    /// spreads evenly however many members are alive. One shared List,
    /// no per-call allocations; the behaviour scripts own registration
    /// (Awake/OnDestroy) and slot refreshes.
    /// </summary>
    public static class NpcSquad
    {
        private static readonly List<int> s_members = new List<int>();

        /// <summary>Number of live NPCs in the squad.</summary>
        public static int Count
        {
            get { return s_members.Count; }
        }

        /// <summary>
        /// Adds an NPC to the squad and returns its ring slot (its position
        /// in registration order). Registering an id twice returns the
        /// existing slot instead of adding a duplicate.
        /// </summary>
        public static int Register(int id)
        {
            int existing = s_members.IndexOf(id);
            if (existing >= 0)
                return existing;
            s_members.Add(id);
            return s_members.Count - 1;
        }

        /// <summary>
        /// Removes an NPC from the squad. Unknown ids are ignored. Members
        /// after the removed one shift down, so they take the freed slot;
        /// query IndexOf again after membership changes.
        /// </summary>
        public static void Unregister(int id)
        {
            s_members.Remove(id);
        }

        /// <summary>
        /// Current ring slot of an id, or -1 when it is not registered.
        /// </summary>
        public static int IndexOf(int id)
        {
            return s_members.IndexOf(id);
        }

        /// <summary>
        /// Ring angle in degrees for one slot of a squad of 'count' members:
        /// slot 0 is the reference direction, the ring spans 360 degrees and
        /// the angle grows slot by slot. Indexes outside [0, count) wrap
        /// around; a non-positive count yields 0. NpcSteering.SlotTarget
        /// uses the same spacing plus its own offset.
        /// </summary>
        public static float GetSlot(int index, int count)
        {
            if (count <= 0)
                return 0f;
            int slot = ((index % count) + count) % count;
            return slot * (360f / count);
        }
    }
}