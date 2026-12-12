using NUnit.Framework;
using WhackySlappy.Core;

namespace WhackySlappy.Tests.EditMode
{
    /// <summary>
    /// The pure win check behind WinState: the round ends exactly when
    /// kills reach the target, never below it.
    /// </summary>
    public class WinStateTests
    {
        [Test]
        public void ReachedTarget_FalseBelowTarget()
        {
            Assert.That(WinState.ReachedTarget(0, 20), Is.False);
            Assert.That(WinState.ReachedTarget(1, 20), Is.False);
            Assert.That(WinState.ReachedTarget(19, 20), Is.False);
        }

        [Test]
        public void ReachedTarget_TrueAtAndAboveTarget()
        {
            Assert.That(WinState.ReachedTarget(20, 20), Is.True);
            Assert.That(WinState.ReachedTarget(21, 20), Is.True);
        }

        [Test]
        public void ReachedTarget_FalseWithoutPositiveTarget()
        {
            Assert.That(WinState.ReachedTarget(5, 0), Is.False);
            Assert.That(WinState.ReachedTarget(5, -1), Is.False);
        }
    }
}