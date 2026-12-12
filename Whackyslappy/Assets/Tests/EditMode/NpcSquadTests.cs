using System.Collections.Generic;
using NUnit.Framework;
using WhackySlappy.NPC;

namespace WhackySlappy.Tests.EditMode
{
    /// <summary>
    /// EditMode coverage for the squad ring registry: slots are handed out
    /// by registration order, unregistering frees a slot for the members
    /// behind it, and a single-member squad gets the front slot (angle 0).
    /// The registry is static, so every test unregisters its own ids in
    /// TearDown to keep the tests independent.
    /// </summary>
    public class NpcSquadTests
    {
        private readonly List<int> m_tracked = new List<int>();

        [TearDown]
        public void TearDown()
        {
            foreach (int id in m_tracked)
                NpcSquad.Unregister(id);
            m_tracked.Clear();
            Assert.That(NpcSquad.Count, Is.EqualTo(0), "squad registry leaked between tests");
        }

        private int Reg(int id)
        {
            m_tracked.Add(id);
            return NpcSquad.Register(id);
        }

        [Test]
        public void Register_GivesUniqueSlotsInRegistrationOrder()
        {
            int a = Reg(101);
            int b = Reg(202);
            int c = Reg(303);
            int d = Reg(404);

            Assert.That(NpcSquad.Count, Is.EqualTo(4));
            Assert.That(a, Is.EqualTo(0));
            Assert.That(b, Is.EqualTo(1));
            Assert.That(c, Is.EqualTo(2));
            Assert.That(d, Is.EqualTo(3));

            // The four slots are evenly spread over the ring.
            Assert.That(NpcSquad.GetSlot(a, NpcSquad.Count), Is.EqualTo(0f).Within(1e-4f));
            Assert.That(NpcSquad.GetSlot(b, NpcSquad.Count), Is.EqualTo(90f).Within(1e-4f));
            Assert.That(NpcSquad.GetSlot(c, NpcSquad.Count), Is.EqualTo(180f).Within(1e-4f));
            Assert.That(NpcSquad.GetSlot(d, NpcSquad.Count), Is.EqualTo(270f).Within(1e-4f));
        }

        [Test]
        public void Register_DuplicateIdKeepsExistingSlot()
        {
            Reg(101);
            Reg(202);
            int again = NpcSquad.Register(101);

            Assert.That(again, Is.EqualTo(0));
            Assert.That(NpcSquad.Count, Is.EqualTo(2));
        }

        [Test]
        public void Unregister_FreesSlotForMembersBehind()
        {
            Reg(101);
            Reg(202);
            Reg(303);

            NpcSquad.Unregister(202);
            m_tracked.Remove(202);

            Assert.That(NpcSquad.Count, Is.EqualTo(2));
            // The member behind moves into the freed slot.
            Assert.That(NpcSquad.IndexOf(101), Is.EqualTo(0));
            Assert.That(NpcSquad.IndexOf(303), Is.EqualTo(1));
            Assert.That(NpcSquad.IndexOf(202), Is.EqualTo(-1));

            // The remaining members spread over two slots: 0 and 180.
            Assert.That(NpcSquad.GetSlot(NpcSquad.IndexOf(101), NpcSquad.Count),
                Is.EqualTo(0f).Within(1e-4f));
            Assert.That(NpcSquad.GetSlot(NpcSquad.IndexOf(303), NpcSquad.Count),
                Is.EqualTo(180f).Within(1e-4f));

            // A new member takes a slot again once more.
            int d = Reg(404);
            Assert.That(d, Is.EqualTo(2));
            Assert.That(NpcSquad.GetSlot(d, NpcSquad.Count), Is.EqualTo(240f).Within(1e-4f));
        }

        [Test]
        public void Unregister_UnknownIdIsIgnored()
        {
            Reg(101);
            NpcSquad.Unregister(999);

            Assert.That(NpcSquad.Count, Is.EqualTo(1));
            Assert.That(NpcSquad.IndexOf(101), Is.EqualTo(0));
        }

        [Test]
        public void GetSlot_SingleMemberGetsFrontSlot()
        {
            // Angle 0 is the reference (front) direction used by
            // NpcSteering.SlotTarget, so one NPC stands in front.
            Assert.That(NpcSquad.GetSlot(0, 1), Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void GetSlot_WrapsIndexAndGuardsEmptySquad()
        {
            Assert.That(NpcSquad.GetSlot(4, 4), Is.EqualTo(0f).Within(1e-4f));
            Assert.That(NpcSquad.GetSlot(-1, 4), Is.EqualTo(270f).Within(1e-4f));
            Assert.That(NpcSquad.GetSlot(0, 0), Is.EqualTo(0f));
        }
    }
}