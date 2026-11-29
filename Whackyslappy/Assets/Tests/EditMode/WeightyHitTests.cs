using NUnit.Framework;
using WhackySlappy.NPC;

namespace WhackySlappy.Tests.EditMode
{
    /// <summary>
    /// Pure-logic EditMode tests for the WeightyHit tuning helper: tier
    /// borders, input clamping, impulse monotonicity and cap, and the
    /// zone-specific response ordering. Only static methods are touched:
    /// no scene, no GameObjects.
    /// </summary>
    public class WeightyHitTests
    {
        [Test]
        public void TierForUsesHalfOpenTierBorders()
        {
            Assert.That(WeightyHit.TierFor(0.0f), Is.EqualTo(HitTier.Reel));
            Assert.That(WeightyHit.TierFor(0.44999f), Is.EqualTo(HitTier.Reel));
            Assert.That(WeightyHit.TierFor(WeightyHit.ReelMax), Is.EqualTo(HitTier.Stagger));
            Assert.That(WeightyHit.TierFor(0.79999f), Is.EqualTo(HitTier.Stagger));
            Assert.That(WeightyHit.TierFor(WeightyHit.StaggerMax), Is.EqualTo(HitTier.Launch));
            Assert.That(WeightyHit.TierFor(1.0f), Is.EqualTo(HitTier.Launch));
        }

        [Test]
        public void TierBordersMatchDeclaredConstants()
        {
            Assert.That(WeightyHit.ReelMax, Is.EqualTo(0.45f).Within(1e-5f));
            Assert.That(WeightyHit.StaggerMax, Is.EqualTo(0.80f).Within(1e-5f));
        }

        [Test]
        public void OutOfRangeStrengthIsClampedNotRejected()
        {
            HitResponse low = WeightyHit.Evaluate(-0.5f, HitZone.Torso);
            HitResponse zero = WeightyHit.Evaluate(0.0f, HitZone.Torso);
            Assert.That(low.Tier, Is.EqualTo(HitTier.Reel));
            Assert.That(low.ImpulseScale, Is.EqualTo(zero.ImpulseScale));
            Assert.That(low.UpBias, Is.EqualTo(zero.UpBias));
            Assert.That(low.SpinScale, Is.EqualTo(zero.SpinScale));

            HitResponse high = WeightyHit.Evaluate(1.5f, HitZone.Legs);
            HitResponse one = WeightyHit.Evaluate(1.0f, HitZone.Legs);
            Assert.That(high.Tier, Is.EqualTo(HitTier.Launch));
            Assert.That(high.ImpulseScale, Is.EqualTo(one.ImpulseScale));
            Assert.That(high.UpBias, Is.EqualTo(one.UpBias));
            Assert.That(high.SpinScale, Is.EqualTo(one.SpinScale));
        }

        [Test]
        public void ImpulseScaleRisesMonotonicallyWithinEachTier()
        {
            HitZone[] zones = { HitZone.Head, HitZone.Torso, HitZone.Legs };
            float[][] samples =
            {
                new[] { 0.0f, 0.1f, 0.2f, 0.3f, 0.44999f },  // inside Reel
                new[] { 0.45f, 0.55f, 0.65f, 0.75f, 0.79999f },  // inside Stagger
                new[] { 0.80f, 0.85f, 0.9f, 0.95f, 1.0f },  // inside Launch
            };
            foreach (HitZone zone in zones)
            {
                foreach (float[] strengths in samples)
                {
                    AssertIncreasingImpulse(zone, strengths);
                }
            }
        }

        [Test]
        public void ImpulseScaleNeverExceedsCap()
        {
            HitZone[] zones = { HitZone.Head, HitZone.Torso, HitZone.Legs };
            float[] strengths = { -3.0f, 0.0f, 0.17f, 0.35f, 0.52f, 0.70f, 0.85f, 1.0f, 4.0f };
            foreach (HitZone zone in zones)
            {
                foreach (float s in strengths)
                {
                    Assert.That(WeightyHit.Evaluate(s, zone).ImpulseScale,
                        Is.LessThanOrEqualTo(WeightyHit.MaxImpulseScale),
                        zone + " at strength " + s);
                }
            }
            // Cap: 0.85 -> 0.45 after the 10-15 m launch playtest, then
            // 0.45 -> 0.40 this pass while toning light/medium slaps down.
            Assert.That(WeightyHit.MaxImpulseScale, Is.EqualTo(0.40f).Within(1e-5f));
        }

        [Test]
        public void ImpulseBandsAreMonotonicWithStepUpAtLaunchBorder()
        {
            // Band ladder pinned: Reel 0.06-0.12, Stagger 0.12-0.22,
            // Launch 0.25-0.40, cap 0.40. Reel's top equals Stagger's bottom
            // (contiguous), but Stagger's top sits BELOW Launch's bottom: the
            // 0.22 -> 0.25 step-up reserves flight for very hard, fast slaps.
            // Every band still rises (monotonic) and impulse never drops.
            Assert.That(WeightyHit.ReelImpulseMin, Is.EqualTo(0.06f).Within(1e-5f));
            Assert.That(WeightyHit.ReelImpulseMax, Is.EqualTo(0.12f).Within(1e-5f));
            Assert.That(WeightyHit.StaggerImpulseMin, Is.EqualTo(0.12f).Within(1e-5f));
            Assert.That(WeightyHit.StaggerImpulseMax, Is.EqualTo(0.22f).Within(1e-5f));
            Assert.That(WeightyHit.LaunchImpulseMin, Is.EqualTo(0.25f).Within(1e-5f));
            Assert.That(WeightyHit.LaunchImpulseMax, Is.EqualTo(0.40f).Within(1e-5f));
            Assert.That(WeightyHit.MaxImpulseScale, Is.EqualTo(0.40f).Within(1e-5f));

            Assert.That(WeightyHit.ReelImpulseMax, Is.EqualTo(WeightyHit.StaggerImpulseMin));
            Assert.That(WeightyHit.LaunchImpulseMin, Is.GreaterThan(WeightyHit.StaggerImpulseMax));
            Assert.That(WeightyHit.LaunchImpulseMax, Is.EqualTo(WeightyHit.MaxImpulseScale));
            Assert.That(WeightyHit.ReelImpulseMin, Is.LessThan(WeightyHit.ReelImpulseMax));
            Assert.That(WeightyHit.StaggerImpulseMin, Is.LessThan(WeightyHit.StaggerImpulseMax));
            Assert.That(WeightyHit.LaunchImpulseMin, Is.LessThan(WeightyHit.LaunchImpulseMax));
        }

        [Test]
        public void ImpulseNeverDropsAcrossTierBorders()
        {
            // A strength ladder through both borders: root impulse must be
            // non-decreasing as strength crosses Reel -> Stagger -> Launch.
            float[] ladder =
                { 0.10f, 0.44f, 0.44999f, 0.45f, 0.65f, 0.79999f, 0.80f, 0.95f, 1.0f };
            HitZone[] zones = { HitZone.Head, HitZone.Torso, HitZone.Legs };
            foreach (HitZone zone in zones)
            {
                float previous = WeightyHit.Evaluate(ladder[0], zone).ImpulseScale;
                for (int i = 1; i < ladder.Length; i++)
                {
                    float current = WeightyHit.Evaluate(ladder[i], zone).ImpulseScale;
                    Assert.That(current, Is.GreaterThanOrEqualTo(previous),
                        zone + " between " + ladder[i - 1] + " and " + ladder[i]);
                    previous = current;
                }
            }
        }

        [Test]
        public void WhiplashOrderIsHeadStrongestThenTorsoThenLegs()
        {
            HitResponse head = WeightyHit.Evaluate(0.5f, HitZone.Head);
            HitResponse torso = WeightyHit.Evaluate(0.5f, HitZone.Torso);
            HitResponse legs = WeightyHit.Evaluate(0.5f, HitZone.Legs);
            Assert.That(head.WhiplashScale, Is.GreaterThan(torso.WhiplashScale));
            Assert.That(torso.WhiplashScale, Is.GreaterThan(legs.WhiplashScale));
            Assert.That(legs.WhiplashScale, Is.EqualTo(0.0f));
        }

        [Test]
        public void ToppleAndFootKickOnlyFireOnLegsZone()
        {
            Assert.That(WeightyHit.Evaluate(0.5f, HitZone.Legs).ToppleScale, Is.GreaterThan(0.0f));
            Assert.That(WeightyHit.Evaluate(0.5f, HitZone.Legs).FootKickScale, Is.GreaterThan(0.0f));
            Assert.That(WeightyHit.Evaluate(0.5f, HitZone.Head).ToppleScale, Is.EqualTo(0.0f));
            Assert.That(WeightyHit.Evaluate(0.5f, HitZone.Head).FootKickScale, Is.EqualTo(0.0f));
            Assert.That(WeightyHit.Evaluate(0.5f, HitZone.Torso).ToppleScale, Is.EqualTo(0.0f));
            Assert.That(WeightyHit.Evaluate(0.5f, HitZone.Torso).FootKickScale, Is.EqualTo(0.0f));
        }

        [Test]
        public void ZoneMultipliersShapeSpinUpBiasAndImpulse()
        {
            // Launch tier at strength 1: base Spin 1.0, UpBias 0.12, Impulse
            // 0.40 (lowered again this pass; Spin unchanged since playtest).
            Assert.That(WeightyHit.Evaluate(1.0f, HitZone.Head).SpinScale,
                Is.EqualTo(1.2f).Within(1e-5f));
            Assert.That(WeightyHit.Evaluate(1.0f, HitZone.Torso).SpinScale,
                Is.EqualTo(1.0f).Within(1e-5f));
            Assert.That(WeightyHit.Evaluate(1.0f, HitZone.Legs).SpinScale,
                Is.EqualTo(0.6f).Within(1e-5f));
            // LegsUpBiasMultiplier 0.5 x LaunchUpBias 0.12.
            Assert.That(WeightyHit.Evaluate(1.0f, HitZone.Legs).UpBias,
                Is.EqualTo(0.06f).Within(1e-5f));
            Assert.That(WeightyHit.Evaluate(1.0f, HitZone.Torso).UpBias,
                Is.EqualTo(0.12f).Within(1e-5f));
            Assert.That(WeightyHit.Evaluate(1.0f, HitZone.Head).ImpulseScale,
                Is.EqualTo(0.40f * 0.85f).Within(1e-5f));
            Assert.That(WeightyHit.Evaluate(1.0f, HitZone.Legs).ImpulseScale,
                Is.EqualTo(0.40f * 0.7f).Within(1e-5f));
            // Reel has no up bias at all.
            Assert.That(WeightyHit.Evaluate(0.2f, HitZone.Torso).UpBias, Is.EqualTo(0.0f));
        }

        private static void AssertIncreasingImpulse(HitZone zone, float[] strengths)
        {
            float previous = WeightyHit.Evaluate(strengths[0], zone).ImpulseScale;
            for (int i = 1; i < strengths.Length; i++)
            {
                float current = WeightyHit.Evaluate(strengths[i], zone).ImpulseScale;
                Assert.That(current, Is.GreaterThan(previous),
                    zone + " between " + strengths[i - 1] + " and " + strengths[i]);
                previous = current;
            }
        }
    }
}
