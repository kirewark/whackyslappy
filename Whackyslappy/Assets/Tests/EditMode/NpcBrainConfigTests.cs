using NUnit.Framework;
using WhackySlappy.NPC;

namespace WhackySlappy.Tests.EditMode
{
    /// <summary>
    /// Pins the default tuning values of the NPC brain config so a silent
    /// change to a design number fails the test job.
    /// </summary>
    public class NpcBrainConfigTests
    {
        [Test]
        public void Defaults_MatchDesignValues()
        {
            NpcBrainConfig config = new NpcBrainConfig();

            Assert.That(config.aggroEnterRadius, Is.EqualTo(14f));
            Assert.That(config.aggroExitRadius, Is.EqualTo(19f));
            Assert.That(config.chaseSpeed, Is.EqualTo(3.3f));
            Assert.That(config.wanderSpeed, Is.EqualTo(1.1f));
            Assert.That(config.ringRadius, Is.EqualTo(2.2f));
            Assert.That(config.tangentWeight, Is.EqualTo(0.35f));
            Assert.That(config.separationRadius, Is.EqualTo(1.2f));
            Assert.That(config.separationWeight, Is.EqualTo(0.6f));
            Assert.That(config.slotRefreshSeconds, Is.EqualTo(0.25f));
            // Reserved for the ranged branch, still defaulted here.
            Assert.That(config.preferredRange, Is.EqualTo(8f));
            Assert.That(config.strafeWeight, Is.EqualTo(0.5f));
        }
    }
}