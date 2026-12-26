using System;
using Blanketmen.Hypnos.Chrono;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Chrono
{
    [Category("Behavior")]
    public sealed class ClockTimerTests
    {
        [TestCase(1)]
        [TestCase(16)]
        public void ElapsedIntervalsDetermineNotificationsRegardlessOfStepCount(int steps)
        {
            using ChronoManager manager = new ChronoManager(0.25f);
            Clock clock = manager.RealClock;
            manager.Advance(0.5f);
            int singles = 0;
            int limited = 0;
            int repeats = 0;
            ClockTimer single = clock.StartTimer(0.75, () => singles++);
            ClockTimer finite = clock.StartRepeatingTimer(0.25, 3, () => limited++);
            ClockTimer continuous = clock.StartRepeatingTimer(0.375, () => repeats++);
            Assert.IsTrue(single.IsActive);
            Assert.AreEqual(0.75, single.RemainingSeconds);

            const float Total = 1.5f;
            for (int i = 1; i <= steps; i++)
            {
                manager.Advance(Total / steps);
                double elapsed = i * Total / steps;
                Assert.AreEqual(Math.Min(1, (int)(elapsed / 0.75)), singles);
                Assert.AreEqual(Math.Min(3, (int)(elapsed / 0.25)), limited);
                Assert.AreEqual((int)(elapsed / 0.375), repeats);
                if (elapsed < 0.75)
                {
                    Assert.AreEqual(0.75 - elapsed, single.RemainingSeconds);
                }
                Assert.AreEqual(0.375 - elapsed % 0.375, continuous.RemainingSeconds);
            }

            Assert.IsFalse(single.IsActive);
            Assert.IsFalse(finite.IsActive);
            Assert.IsTrue(continuous.IsActive);
            single.Cancel();
            finite.Cancel();
        }

        [TestCase(0d)]
        [TestCase(-1d)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(double.NegativeInfinity)]
        public void AllTimersRejectNonPositiveOrNonFiniteDurations(double seconds)
        {
            using ChronoManager manager = new ChronoManager(1f);
            Clock clock = manager.RealClock;
            Action unexpected = () => Assert.Fail();
            Assert.Catch(() => clock.StartTimer(seconds, unexpected));
            Assert.Catch(() => clock.StartRepeatingTimer(seconds, unexpected));
            Assert.Catch(() => clock.StartRepeatingTimer(seconds, 1, unexpected));
            manager.Advance(1f);
        }

        [Test]
        public void TimersRequireCallbacksAndPositiveRepeatCounts()
        {
            using ChronoManager manager = new ChronoManager(1f);
            Clock clock = manager.RealClock;
            Assert.Catch(() => clock.StartTimer(1d, null));
            Assert.Catch(() => clock.StartRepeatingTimer(1d, null));
            Assert.Catch(() => clock.StartRepeatingTimer(1d, 1, null));
            Assert.Catch(() => clock.StartRepeatingTimer(1d, 0, () => Assert.Fail()));
            Assert.Catch(() => clock.StartRepeatingTimer(1d, -1, () => Assert.Fail()));
            manager.Advance(1f);
        }

        [Test]
        public void TimerUsesScaledClockTimeAndStopsDuringEitherPause()
        {
            using ChronoManager manager = new ChronoManager(1f);
            Clock parent = manager.RealClock.CreateChild(0.5f);
            Clock clock = parent.CreateChild(4f);
            int calls = 0;
            ClockTimer timer = clock.StartRepeatingTimer(1d, () => calls++);
            manager.Advance(0.25f);
            Assert.AreEqual(0.5, timer.RemainingSeconds);
            clock.IsPaused = true;
            manager.Advance(1f);
            clock.IsPaused = false;
            parent.IsPaused = true;
            manager.Advance(1f);
            Assert.AreEqual(0, calls);
            Assert.AreEqual(0.5, timer.RemainingSeconds);
            parent.IsPaused = false;
            manager.Advance(0.25f);
            Assert.AreEqual(1, calls);
            timer.Cancel();
            timer.Cancel();
            Assert.IsFalse(timer.IsActive);
            manager.Advance(1f);
            Assert.AreEqual(1, calls);
        }

        [Test]
        public void FirstCallbackCanCancelBothDueTimersIncludingItself()
        {
            using ChronoManager manager = new ChronoManager(1f);
            ClockTimer first = null;
            ClockTimer second = null;
            int calls = 0;
            void OnTimer()
            {
                calls++;
                first.Cancel();
                second.Cancel();
            }

            first = manager.RealClock.StartRepeatingTimer(0.25, OnTimer);
            second = manager.RealClock.StartRepeatingTimer(0.5, OnTimer);
            manager.Advance(1f);
            manager.Advance(1f);
            Assert.AreEqual(1, calls);
            Assert.IsFalse(first.IsActive);
            Assert.IsFalse(second.IsActive);
        }

        [Test]
        public void RemovingSubtreeDuringNotificationSuppressesAllItsPendingCallbacks()
        {
            using ChronoManager manager = new ChronoManager(1f);
            Clock parent = manager.RealClock.CreateChild();
            Clock child = parent.CreateChild();
            int calls = 0;
            void OnTimer()
            {
                calls++;
                parent.Remove();
                Assert.IsFalse(parent.IsValid);
                Assert.IsFalse(child.IsValid);
            }

            ClockTimer first = parent.StartRepeatingTimer(0.25, OnTimer);
            ClockTimer second = child.StartRepeatingTimer(0.25, OnTimer);
            manager.Advance(1f);
            Assert.IsFalse(parent.IsValid);
            Assert.IsFalse(child.IsValid);
            Assert.IsFalse(first.IsActive);
            Assert.IsFalse(second.IsActive);
            manager.Advance(1f);
            Assert.AreEqual(1, calls);
        }

        [Test]
        public void DisposalInCallbackEndsAllClocksAndStopsFurtherNotifications()
        {
            using ChronoManager manager = new ChronoManager(1f);
            Clock child = manager.RealClock.CreateChild();
            int calls = 0;
            void OnTimer()
            {
                calls++;
                manager.Dispose();
            }

            ClockTimer rootTimer = manager.RealClock.StartRepeatingTimer(0.25, OnTimer);
            ClockTimer childTimer = child.StartRepeatingTimer(0.25, OnTimer);
            manager.Advance(1f);
            Assert.AreEqual(1, calls);
            Assert.IsFalse(manager.RealClock.IsValid);
            Assert.IsFalse(child.IsValid);
            Assert.IsFalse(rootTimer.IsActive);
            Assert.IsFalse(childTimer.IsActive);
            manager.Dispose();
            Assert.Catch(() => manager.Advance(0f));
        }

        [Test]
        public void CallbackSeesAdvancedClocksAndCanCreatePauseAndRescaleThem()
        {
            using ChronoManager manager = new ChronoManager(1f);
            Clock first = manager.RealClock.CreateChild(2f);
            Clock second = manager.RealClock.CreateChild();
            Clock created = null;
            first.StartTimer(0.25, () =>
            {
                Assert.AreEqual(1d, first.ElapsedSeconds);
                Assert.AreEqual(0.5d, second.ElapsedSeconds);
                second.Rate = 0.5f;
                first.IsPaused = true;
                created = second.CreateChild(2f);
                ClockTimer timer = created.StartTimer(0.25, () => { });
                Assert.IsTrue(timer.IsActive);
                timer.Cancel();
            });

            manager.Advance(0.5f);
            Assert.IsNotNull(created);
            Assert.AreEqual(0d, created.ElapsedSeconds);
            manager.Advance(0.25f);
            Assert.AreEqual(1d, first.ElapsedSeconds);
            Assert.AreEqual(0.625d, second.ElapsedSeconds);
            Assert.AreEqual(0.25d, created.ElapsedSeconds);
        }
    }
}
