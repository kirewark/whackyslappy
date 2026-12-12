using NUnit.Framework;
using UnityEngine;
using WhackySlappy.NPC;

namespace WhackySlappy.Tests.EditMode
{
    /// <summary>
    /// EditMode coverage for the pure steering math: seek points at the
    /// target, arrive slows inside the slow radius, slot targets sit on a
    /// ring 90 degrees apart, tangential blends radial with a
    /// perpendicular push, and separation pushes away from crowding
    /// neighbours only inside the radius.
    /// </summary>
    public class NpcSteeringTests
    {
        [Test]
        public void Seek_PointsAtTargetAtFullSpeed()
        {
            Vector3 self = new Vector3(1f, 0f, -2f);
            Vector3 target = new Vector3(4f, 0f, 2f); // delta (3, 0, 4), length 5
            Vector3 velocity = NpcSteering.SeekTo(self, target, 2f);

            // Direction matches the normalised delta (3, 0, 4) / 5 * 2.
            Assert.That(velocity.x, Is.EqualTo(1.2f).Within(1e-4f));
            Assert.That(velocity.y, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(velocity.z, Is.EqualTo(1.6f).Within(1e-4f));
            Assert.That(velocity.magnitude, Is.EqualTo(2f).Within(1e-4f));
        }

        [Test]
        public void Seek_CoincidentPointsReturnsZero()
        {
            Vector3 p = new Vector3(3f, 7f, -1f);
            Assert.That(NpcSteering.SeekTo(p, p, 5f).magnitude, Is.EqualTo(0f));
        }

        [Test]
        public void Arrive_FullSpeedOutsideSlowRadius()
        {
            Vector3 self = Vector3.zero;
            Vector3 target = new Vector3(0f, 0f, 10f);
            Vector3 velocity = NpcSteering.Arrive(self, target, 3f, 2f);

            Assert.That(velocity.magnitude, Is.EqualTo(3f).Within(1e-4f));
            Assert.That(velocity.z, Is.GreaterThan(0f));
        }

        [Test]
        public void Arrive_SlowsInsideSlowRadius()
        {
            // Distance 1 inside a slow radius of 2: half speed.
            Vector3 velocity = NpcSteering.Arrive(Vector3.zero, new Vector3(0f, 0f, 1f), 3f, 2f);
            Assert.That(velocity.magnitude, Is.EqualTo(1.5f).Within(1e-4f));

            // Distance 0.5: quarter speed.
            velocity = NpcSteering.Arrive(Vector3.zero, new Vector3(0f, 0f, 0.5f), 3f, 2f);
            Assert.That(velocity.magnitude, Is.EqualTo(0.75f).Within(1e-4f));
        }

        [Test]
        public void Arrive_CoincidentPointsReturnsZero()
        {
            Vector3 p = new Vector3(-2f, 0f, 4f);
            Assert.That(NpcSteering.Arrive(p, p, 3f, 2f).magnitude, Is.EqualTo(0f));
        }

        [Test]
        public void SlotTarget_FourSlotsAreNinetyDegreesApart()
        {
            Vector3 player = new Vector3(1f, 0f, -2f);
            Vector3 forward = new Vector3(0f, 0f, 1f);
            float ring = 2.2f;
            Vector3[] slots = new Vector3[4];
            for (int i = 0; i < 4; i++)
                slots[i] = NpcSteering.SlotTarget(player, forward, i, 4, ring, 0f);

            Vector3[] dirs = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                // Every slot sits exactly ringRadius from the player...
                Assert.That((slots[i] - player).magnitude, Is.EqualTo(ring).Within(1e-4f));
                dirs[i] = (slots[i] - player).normalized;
            }

            // ...and consecutive slots are 90 degrees apart around the player.
            Assert.That(Vector3.Angle(dirs[0], dirs[1]), Is.EqualTo(90f).Within(1e-3f));
            Assert.That(Vector3.Angle(dirs[1], dirs[2]), Is.EqualTo(90f).Within(1e-3f));
            Assert.That(Vector3.Angle(dirs[2], dirs[3]), Is.EqualTo(90f).Within(1e-3f));
            Assert.That(Vector3.Angle(dirs[3], dirs[0]), Is.EqualTo(90f).Within(1e-3f));
        }

        [Test]
        public void SlotTarget_SingleSlotSitsInFrontOfPlayer()
        {
            Vector3 player = new Vector3(2f, 0.5f, -3f);
            Vector3 forward = new Vector3(0f, 0f, 1f);
            Vector3 slot = NpcSteering.SlotTarget(player, forward, 0, 1, 2.2f, 0f);

            // Angle 0 is straight along the (flattened) player forward.
            Vector3 expected = player + new Vector3(0f, 0f, 2.2f);
            Assert.That((slot - expected).magnitude, Is.LessThan(1e-4f));
        }

        [Test]
        public void SlotTarget_OffsetRotatesTheRing()
        {
            Vector3 forward = new Vector3(0f, 0f, 1f);
            Vector3 noOffset = NpcSteering.SlotTarget(Vector3.zero, forward, 0, 4, 2f, 0f);
            Vector3 halfTurn = NpcSteering.SlotTarget(Vector3.zero, forward, 0, 4, 2f, 180f);

            // A 180 degree offset puts slot 0 opposite the front direction.
            Assert.That(Vector3.Dot(noOffset.normalized, halfTurn.normalized),
                Is.EqualTo(-1f).Within(1e-3f));
        }

        [Test]
        public void Tangential_PushIsPerpendicularToRadial()
        {
            Vector3 self = Vector3.zero;
            Vector3 target = new Vector3(0f, 0f, 5f);
            float weight = 0.35f;
            Vector3 result = NpcSteering.Tangential(self, target, weight);

            Vector3 radialDir = new Vector3(0f, 0f, 1f);
            float along = Vector3.Dot(result, radialDir);
            Vector3 tangentialPart = result - radialDir * along;

            // The sideways part is perpendicular to the radial approach...
            Assert.That(Vector3.Dot(tangentialPart, radialDir), Is.EqualTo(0f).Within(1e-5f));
            // ...and its magnitude is exactly the tangent weight.
            Assert.That(tangentialPart.magnitude, Is.EqualTo(weight).Within(1e-5f));
            // The radial part stays a unit approach.
            Assert.That(along, Is.EqualTo(1f).Within(1e-5f));
        }

        [Test]
        public void Tangential_CoincidentPointsReturnsZero()
        {
            Vector3 p = new Vector3(1f, 2f, 3f);
            Assert.That(NpcSteering.Tangential(p, p, 0.35f).magnitude, Is.EqualTo(0f));
        }

        [Test]
        public void Separation_PushesAwayFromCrowdingNeighbour()
        {
            // Neighbour 0.5 m away on +X: push along -X, strength
            // weight * (radius - distance) / radius.
            Vector3[] others = new Vector3[] { new Vector3(0.5f, 0f, 0f) };
            Vector3 push = NpcSteering.Separation(Vector3.zero, others, 1.2f, 0.6f);

            Assert.That(push.x, Is.LessThan(0f));
            float expected = 0.6f * (1.2f - 0.5f) / 1.2f;
            Assert.That(push.magnitude, Is.EqualTo(expected).Within(1e-5f));
        }

        [Test]
        public void Separation_IgnoresNeighboursOutsideRadius()
        {
            Vector3[] others = new Vector3[] { new Vector3(5f, 0f, 0f) };
            Assert.That(
                NpcSteering.Separation(Vector3.zero, others, 1.2f, 0.6f).magnitude,
                Is.EqualTo(0f));
        }

        [Test]
        public void Separation_EmptyListReturnsZero()
        {
            Vector3[] others = new Vector3[0];
            Assert.That(
                NpcSteering.Separation(Vector3.zero, others, 1.2f, 0.6f).magnitude,
                Is.EqualTo(0f));
        }

        [Test]
        public void Separation_SymmetricCrowdCancelsOut()
        {
            // Two equidistant neighbours on opposite sides cancel.
            Vector3[] others = new Vector3[]
            {
                new Vector3(1f, 0f, 0f),
                new Vector3(-1f, 0f, 0f)
            };
            Assert.That(
                NpcSteering.Separation(Vector3.zero, others, 1.2f, 0.6f).magnitude,
                Is.LessThan(1e-5f));
        }
    }
}