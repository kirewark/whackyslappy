using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WhackySlappy.NPC;

namespace WhackySlappy.Tests.EditMode
{
    /// <summary>
    /// EditMode coverage for the pass B brain state machine: the lifecycle
    /// order (Idle -> Alert -> Approach -> Encircle), the sticky Dead
    /// state, the standstill while striking and the squad separation
    /// push. The brain reads the static NpcSquad registry, so every test
    /// that registers an id unregisters it in TearDown (same convention
    /// as NpcSquadTests).
    /// </summary>
    public class NpcBrainTests
    {
        private const float kDt = 0.02f;

        private NpcBrainConfig m_config;
        private NpcBrain m_brain;
        private readonly List<int> m_tracked = new List<int>();

        [SetUp]
        public void SetUp()
        {
            m_config = new NpcBrainConfig();
            m_brain = new NpcBrain(m_config);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < m_tracked.Count; i++)
                NpcSquad.Unregister(m_tracked[i]);
            m_tracked.Clear();
        }

        private int RegisterId(int id)
        {
            m_tracked.Add(id);
            NpcSquad.Register(id);
            return id;
        }

        private static NpcBrainInput MakeInput(
            Vector3 self,
            Vector3 player,
            Vector3 playerForward = default,
            bool visible = true,
            bool dead = false,
            bool striking = false,
            IReadOnlyList<Vector3> neighbours = null)
        {
            if (playerForward == Vector3.zero)
                playerForward = Vector3.forward;
            Vector3 flat = player - self;
            flat.y = 0f;
            return new NpcBrainInput(
                self,
                Vector3.forward,
                player,
                playerForward,
                flat.magnitude,
                visible,
                dead,
                striking,
                neighbours);
        }

        [Test]
        public void NewBrain_StartsIdle_WithZeroVelocity()
        {
            Assert.AreEqual(NpcBrainState.Idle, m_brain.State);
            Assert.AreEqual(Vector3.zero, m_brain.DesiredVelocity);

            // Far outside the aggro radius: still idle, still stopped.
            m_brain.Tick(
                MakeInput(Vector3.zero, new Vector3(0f, 0f, 30f)), kDt);
            Assert.AreEqual(NpcBrainState.Idle, m_brain.State);
            Assert.AreEqual(Vector3.zero, m_brain.DesiredVelocity);
        }

        [Test]
        public void VisiblePlayerInsideEnterRadius_GoesAlertThenApproach()
        {
            m_brain.SquadId = RegisterId(91001);
            Vector3 self = Vector3.zero;
            // 10 m: inside the 14 m enter radius, outside the attack range.
            NpcBrainInput input = MakeInput(self, new Vector3(0f, 0f, 10f));

            m_brain.Tick(input, kDt);
            Assert.AreEqual(NpcBrainState.Alert, m_brain.State);
            // Alert stalks toward the slot at half chase speed instead of
            // standing still (a zero velocity would trigger the
            // controller's straight-line fallback).
            Assert.AreEqual(
                m_config.chaseSpeed * 0.5f,
                m_brain.DesiredVelocity.magnitude, 0.001f);

            // Past the alert pause the brain closes on the player.
            for (int i = 0; i < 30; i++)
                m_brain.Tick(input, kDt);
            Assert.AreEqual(NpcBrainState.Approach, m_brain.State);
            Assert.Greater(m_brain.DesiredVelocity.magnitude, 0.01f);
        }

        [Test]
        public void WithinSlotEnterRadius_ReachesEncircle()
        {
            m_brain.SquadId = RegisterId(91002);
            Vector3 player = Vector3.zero;
            Vector3 playerForward = Vector3.forward;
            // Slot 0 of a squad of one: ringRadius in front of the player.
            Vector3 slot = player + playerForward * m_config.ringRadius;
            // 1 m from the slot: inside the 1.4 x ringRadius trigger.
            Vector3 self = slot + playerForward * 1f;
            NpcBrainInput input = MakeInput(self, player, playerForward);

            m_brain.Tick(input, kDt);
            Assert.AreEqual(NpcBrainState.Alert, m_brain.State);
            for (int i = 0; i < 30; i++)
                m_brain.Tick(input, kDt);

            Assert.AreEqual(NpcBrainState.Encircle, m_brain.State);
            Assert.Greater(m_brain.DesiredVelocity.magnitude, 0.01f);
        }

        [Test]
        public void IsDead_ReachesDead_StaysDead_UntilReset()
        {
            m_brain.SquadId = RegisterId(91003);
            NpcBrainInput alive =
                MakeInput(Vector3.zero, new Vector3(0f, 0f, 10f));
            NpcBrainInput dead =
                MakeInput(Vector3.zero, new Vector3(0f, 0f, 10f), dead: true);

            m_brain.Tick(alive, kDt);
            Assert.AreEqual(NpcBrainState.Alert, m_brain.State);
            m_brain.Tick(dead, kDt);
            Assert.AreEqual(NpcBrainState.Dead, m_brain.State);
            Assert.AreEqual(Vector3.zero, m_brain.DesiredVelocity);

            // Sticky: the player alive and close again does not revive it.
            for (int i = 0; i < 30; i++)
                m_brain.Tick(alive, kDt);
            Assert.AreEqual(NpcBrainState.Dead, m_brain.State);

            m_brain.Reset();
            Assert.AreEqual(NpcBrainState.Idle, m_brain.State);
            Assert.AreEqual(Vector3.zero, m_brain.DesiredVelocity);
        }

        [Test]
        public void Striking_BrakesToZeroVelocity()
        {
            m_brain.SquadId = RegisterId(91004);
            Vector3 self = Vector3.zero;
            NpcBrainInput input = MakeInput(self, new Vector3(0f, 0f, 10f));

            for (int i = 0; i < 30; i++)
                m_brain.Tick(input, kDt);
            Assert.AreEqual(NpcBrainState.Approach, m_brain.State);
            Assert.Greater(m_brain.DesiredVelocity.magnitude, 0.01f);

            // The standstill while a strike phase runs.
            m_brain.Tick(
                MakeInput(self, new Vector3(0f, 0f, 10f), striking: true),
                kDt);
            Assert.AreEqual(NpcBrainState.Strike, m_brain.State);
            Assert.AreEqual(Vector3.zero, m_brain.DesiredVelocity);
        }

        [Test]
        public void CloseNeighbour_SeparationPushesVelocityAway()
        {
            m_brain.SquadId = RegisterId(91005);
            Vector3 self = Vector3.zero;
            // 10 m: aggroed, and far enough from the slot to stay in
            // Approach. The neighbour sits 0.5 m away on +x.
            NpcBrainInput input = MakeInput(
                self, new Vector3(0f, 0f, 10f),
                neighbours: new List<Vector3> { new Vector3(0.5f, 0f, 0f) });

            for (int i = 0; i < 30; i++)
                m_brain.Tick(input, kDt);

            Assert.AreEqual(NpcBrainState.Approach, m_brain.State);
            // The neighbour sits on +x; the separation push is towards -x.
            Assert.Less(m_brain.DesiredVelocity.x, -0.1f);
        }

        [Test]
        public void DifferentSquadSlots_ApproachVelocitiesDiverge()
        {
            // Lane separation: two squads in one ring (slot 0 in front of
            // the player, slot 1 behind) from the same self position must
            // steer along different lanes, not one shared line at the
            // player. The player sits 10 m away, visible.
            int idA = RegisterId(91006);
            int idB = RegisterId(91007);
            NpcBrain brainA = new NpcBrain(m_config) { SquadId = idA };
            NpcBrain brainB = new NpcBrain(m_config) { SquadId = idB };
            Vector3 player = Vector3.zero;
            // Exactly 10 m from the player, off to the side so the two
            // ring slots give clearly different seek directions.
            Vector3 self = new Vector3(6f, 0f, 8f);
            NpcBrainInput input = MakeInput(self, player);

            for (int i = 0; i < 30; i++)
            {
                brainA.Tick(input, kDt);
                brainB.Tick(input, kDt);
            }

            Assert.AreEqual(NpcBrainState.Approach, brainA.State);
            Assert.AreEqual(NpcBrainState.Approach, brainB.State);
            Vector3 dirA = brainA.DesiredVelocity.normalized;
            Vector3 dirB = brainB.DesiredVelocity.normalized;
            Assert.Greater(Vector3.Angle(dirA, dirB), 1f);
        }
    }
}