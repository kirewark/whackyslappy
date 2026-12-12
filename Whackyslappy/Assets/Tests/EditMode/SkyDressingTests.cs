using NUnit.Framework;
using UnityEngine;
using WhackySlappy.Core;

namespace WhackySlappy.Tests.EditMode
{
    /// <summary>
    /// Pure-logic EditMode tests for the sky dressing: tier gating and
    /// the sun-direction helper only. No scene, no GameObjects.
    /// </summary>
    public class SkyDressingTests
    {
        [Test]
        public void OffTierHasNoClouds()
        {
            Assert.That(SkyDressing.CloudCountFor(GraphicsQuality.Tier.Off), Is.EqualTo(0));
        }

        [Test]
        public void LowTierKeepsHalfTheHighTierClouds()
        {
            Assert.That(
                SkyDressing.CloudCountFor(GraphicsQuality.Tier.Low),
                Is.EqualTo(SkyDressing.CloudCountFor(GraphicsQuality.Tier.High) / 2));
        }

        [Test]
        public void MotesOnlyDriftOnTheHighTier()
        {
            Assert.That(SkyDressing.HasMotesFor(GraphicsQuality.Tier.High), Is.True);
            Assert.That(SkyDressing.HasMotesFor(GraphicsQuality.Tier.Low), Is.False);
            Assert.That(SkyDressing.HasMotesFor(GraphicsQuality.Tier.Off), Is.False);
        }

        [Test]
        public void SunSitsOppositeTheLightTravelDirection()
        {
            Vector3 dir = SkyDressing.SunDirectionFrom(Quaternion.identity);
            Assert.That(dir.x, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(dir.y, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(dir.z, Is.EqualTo(-1f).Within(0.0001f));
        }

        [Test]
        public void LightPointingStraightDownPutsTheSunOverhead()
        {
            Vector3 dir = SkyDressing.SunDirectionFrom(Quaternion.Euler(90f, 0f, 0f));
            Assert.That(dir.x, Is.EqualTo(0f).Within(0.001f));
            Assert.That(dir.y, Is.EqualTo(1f).Within(0.001f));
            Assert.That(dir.z, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void HighTierSkyStaysInsideTheDrawCallBudget()
        {
            // The old sky was one renderer; the new one must stay
            // within +12 draw calls on the default tier.
            int renderers = SkyDressing.CloudCountFor(GraphicsQuality.Tier.High)
                + (SkyDressing.HasMotesFor(GraphicsQuality.Tier.High) ? 1 : 0)
                + 1; // the sun disc
            Assert.That(renderers - 1, Is.LessThanOrEqualTo(12));
        }
    }
}
