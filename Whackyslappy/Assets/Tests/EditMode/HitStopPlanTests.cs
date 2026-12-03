using NUnit.Framework;
using WhackySlappy.Core;

namespace WhackySlappy.Tests.EditMode
{
    /// <summary>
    /// Pure-logic checks on HitFeedback.BuildPlan, the banded hit-stop
    /// mapping: stagger (strength >= 0.60) and launch (strength >= 0.85)
    /// bands, plus the safety clamps (strength 0..1, launchMin >=
    /// staggerMin, timeScales 0..1, durations capped at 0.25 s so a stuck
    /// slow-motion freeze is impossible whatever the tuning values).
    /// BuildPlan is static and uses only Mathf, so no scene, physics step
    /// or TimeScaleController needed (skill rule: strength tiers need
    /// tested monotonic caps).
    /// </summary>
    public class HitStopPlanTests
    {
        // Shipped defaults from HitFeedback's serialized band fields. If
        // tuning changes, update these constants — the borders below are
        // the contract the feel work leans on.
        private const float StaggerMin = 0.60f;
        private const float LaunchMin = 0.85f;
        private const float StaggerScale = 0.05f;
        private const float StaggerDur = 0.06f;
        private const float LaunchScale = 0.02f;
        private const float LaunchDur = 0.10f;

        private static HitFeedback.HitStopPlan Plan(float strength)
        {
            return HitFeedback.BuildPlan(strength,
                StaggerMin, LaunchMin,
                StaggerScale, StaggerDur,
                LaunchScale, LaunchDur);
        }

        private static void AssertInactive(HitFeedback.HitStopPlan plan)
        {
            Assert.IsFalse(plan.Active, "weak hit must not freeze time");
            Assert.AreEqual(1f, plan.TimeScale, 1e-5f);
            Assert.AreEqual(0f, plan.Duration, 1e-5f);
        }

        [Test]
        public void WeakHits_AreInactive()
        {
            AssertInactive(Plan(0.59f));
            AssertInactive(Plan(0.25f));
            AssertInactive(Plan(0f));
        }

        [Test]
        public void StaggerBorder_IsInclusiveAtStaggerMin()
        {
            var plan = Plan(0.60f);
            Assert.IsTrue(plan.Active);
            Assert.AreEqual(StaggerScale, plan.TimeScale, 1e-5f);
            Assert.AreEqual(StaggerDur, plan.Duration, 1e-5f);
        }

        [Test]
        public void LaunchBorder_BelowIsStagger_AtAndAboveIsLaunch()
        {
            var below = Plan(0.849f);
            Assert.IsTrue(below.Active);
            Assert.AreEqual(StaggerScale, below.TimeScale, 1e-5f);
            Assert.AreEqual(StaggerDur, below.Duration, 1e-5f);

            var at = Plan(0.85f);
            Assert.IsTrue(at.Active);
            Assert.AreEqual(LaunchScale, at.TimeScale, 1e-5f);
            Assert.AreEqual(LaunchDur, at.Duration, 1e-5f);

            var max = Plan(1f);
            Assert.AreEqual(LaunchScale, max.TimeScale, 1e-5f);
            Assert.AreEqual(LaunchDur, max.Duration, 1e-5f);
        }

        [Test]
        public void StrongerHits_HoldLongerAndRunSlower_MonotonicBands()
        {
            var stagger = Plan(0.61f);
            var launch = Plan(0.9f);

            Assert.LessOrEqual(launch.TimeScale, stagger.TimeScale);
            Assert.LessOrEqual(stagger.Duration, launch.Duration);
            Assert.LessOrEqual(launch.Duration, 0.25f);
        }

        [Test]
        public void OutOfRangeStrength_IsClampedIntoBands()
        {
            var over = Plan(1.5f);
            Assert.IsTrue(over.Active);
            Assert.AreEqual(LaunchScale, over.TimeScale, 1e-5f);
            Assert.AreEqual(LaunchDur, over.Duration, 1e-5f);

            AssertInactive(Plan(-0.3f));
        }

        [Test]
        public void LaunchMinBelowStaggerMin_IsRepairedUpToStaggerMin()
        {
            // launchMin 0.30 < staggerMin 0.60 -> repair to 0.60, so 0.70
            // takes the launch band instead of the stagger band.
            var plan = HitFeedback.BuildPlan(0.70f,
                StaggerMin, 0.30f,
                StaggerScale, StaggerDur,
                LaunchScale, LaunchDur);
            Assert.IsTrue(plan.Active);
            Assert.AreEqual(LaunchScale, plan.TimeScale, 1e-5f);
            Assert.AreEqual(LaunchDur, plan.Duration, 1e-5f);
        }

        [Test]
        public void OutOfRangeScalesAndDurations_AreClampedToSafeRanges()
        {
            var high = HitFeedback.BuildPlan(0.9f,
                StaggerMin, LaunchMin,
                2f, 9f,
                5f, 99f);
            Assert.IsTrue(high.Active);
            Assert.AreEqual(1f, high.TimeScale, 1e-5f);    // scale > 1 -> 1
            Assert.AreEqual(0.25f, high.Duration, 1e-5f);  // duration cap

            var low = HitFeedback.BuildPlan(0.65f,
                StaggerMin, LaunchMin,
                -3f, -4f,
                LaunchScale, LaunchDur);
            Assert.IsTrue(low.Active);
            Assert.AreEqual(0f, low.TimeScale, 1e-5f);    // negative -> 0
            Assert.AreEqual(0f, low.Duration, 1e-5f);     // negative -> 0
        }
    }
}
