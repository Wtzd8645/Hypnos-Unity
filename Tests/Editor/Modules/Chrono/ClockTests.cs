using Blanketmen.Hypnos.Chrono;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Chrono
{
    [Category("Behavior")]
    public sealed class ClockTests
    {
        private static void AssertTime(Clock clock, float delta, double elapsed, float effectiveRate)
        {
            Assert.AreEqual(delta, clock.DeltaSeconds);
            Assert.AreEqual(elapsed, clock.ElapsedSeconds);
            Assert.AreEqual(effectiveRate, clock.EffectiveRate);
        }

        [Test]
        public void ManagerStartsWithAValidRealClockAtZero()
        {
            using ChronoManager manager = new ChronoManager(0.5f);
            Assert.AreEqual(0.5f, manager.MaxStepSeconds);
            Assert.IsTrue(manager.RealClock.IsValid);
            Assert.AreEqual(0f, manager.RealClock.DeltaSeconds);
            Assert.AreEqual(0d, manager.RealClock.ElapsedSeconds);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void MaximumStepMustBePositiveAndFinite(float step)
        {
            Assert.Catch(() => new ChronoManager(step));
        }

        [Test]
        public void OnlyFirstLevelClampsRealTimeBeforeScalingAndDescendantsInheritPauses()
        {
            using ChronoManager manager = new ChronoManager(0.5f);
            Clock real = manager.RealClock;
            manager.Advance(0.25f);
            Clock parent = real.CreateChild(2f);
            Clock child = parent.CreateChild(0.5f);
            Clock leaf = child.CreateChild(4f);
            Clock sibling = real.CreateChild();
            AssertTime(parent, 0f, 0d, 2f);
            Assert.IsFalse(parent.IsPaused);
            Assert.AreEqual(1f, sibling.Rate);

            manager.Advance(2f);
            AssertTime(real, 2f, 2.25d, 1f);
            AssertTime(parent, 1f, 1d, 2f);
            AssertTime(child, 0.5f, 0.5d, 1f);
            AssertTime(leaf, 2f, 2d, 4f);
            AssertTime(sibling, 0.5f, 0.5d, 1f);

            child.IsPaused = true;
            manager.Advance(0.25f);
            AssertTime(real, 0.25f, 2.5d, 1f);
            AssertTime(parent, 0.5f, 1.5d, 2f);
            AssertTime(child, 0f, 0.5d, 0f);
            AssertTime(leaf, 0f, 2d, 0f);
            Assert.IsTrue(child.IsPaused);
            Assert.AreEqual(0.5f, child.Rate);

            child.IsPaused = false;
            sibling.Rate = 0f;
            manager.Advance(0.25f);
            AssertTime(child, 0.25f, 0.75d, 1f);
            AssertTime(leaf, 1f, 3d, 4f);
            AssertTime(sibling, 0f, 0.75d, 0f);
            Assert.IsFalse(sibling.IsPaused);
            manager.Advance(0f);
            AssertTime(real, 0f, 2.75d, 1f);
            AssertTime(leaf, 0f, 3d, 4f);
        }

        [Test]
        public void RateAndPauseChangesPreserveDeltaAndElapsedTimeBetweenAdvances()
        {
            using ChronoManager manager = new ChronoManager(1f);
            Clock clock = manager.RealClock.CreateChild(2f);
            manager.Advance(0.5f);
            manager.Advance(0.25f);

            clock.Rate = 0.5f;
            Assert.AreEqual(0.5f, clock.DeltaSeconds);
            Assert.AreEqual(1.5d, clock.ElapsedSeconds);
            clock.IsPaused = true;
            Assert.AreEqual(0.5f, clock.DeltaSeconds);
            Assert.AreEqual(1.5d, clock.ElapsedSeconds);
        }

        [Test]
        public void RealClockRejectsRatePauseAndRemovalWithoutChangingTime()
        {
            using ChronoManager manager = new ChronoManager(0.25f);
            Clock real = manager.RealClock;
            manager.Advance(1f);
            Assert.Catch(() => real.Rate = 2f);
            Assert.Catch(() => real.IsPaused = true);
            Assert.Catch(real.Remove);
            Assert.IsTrue(real.IsValid);
            Assert.IsFalse(real.IsPaused);
            Assert.AreEqual(1f, real.Rate);
            AssertTime(real, 1f, 1d, 1f);
        }

        [TestCase(-0.25f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void InvalidRateOrStepLeavesClocksUnchanged(float invalid)
        {
            using ChronoManager manager = new ChronoManager(1f);
            Clock child = manager.RealClock.CreateChild(2f);
            manager.Advance(0.25f);
            Assert.Catch(() => child.CreateChild(invalid));
            Assert.Catch(() => child.Rate = invalid);
            Assert.Catch(() => manager.Advance(invalid));
            Assert.AreEqual(2f, child.Rate);
            AssertTime(manager.RealClock, 0.25f, 0.25d, 1f);
            AssertTime(child, 0.5f, 0.5d, 2f);
        }

        [Test]
        public void RemovingMiddleClockInvalidatesOnlyItsSubtree()
        {
            using ChronoManager manager = new ChronoManager(1f);
            Clock parent = manager.RealClock.CreateChild();
            Clock middle = parent.CreateChild();
            Clock leaf = middle.CreateChild();
            Clock sibling = parent.CreateChild(2f);
            manager.Advance(0.25f);
            middle.Remove();
            Assert.IsFalse(middle.IsValid);
            Assert.IsFalse(leaf.IsValid);
            manager.Advance(0.5f);
            AssertTime(parent, 0.5f, 0.75d, 1f);
            AssertTime(sibling, 1f, 1.5d, 2f);
        }
    }
}
