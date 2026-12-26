using System.Threading;
using Blanketmen.Hypnos.Chrono;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Chrono
{
    [Category("Behavior")]
    public sealed class RemoteTimeTests
    {
        private static readonly RemoteTimeOptions Options = new RemoteTimeOptions(1, 0.25, 0.5);

        private static double Estimate(RemoteTimeSynchronizer sync, double local)
        {
            Assert.IsTrue(sync.TryGetRemoteSeconds(local, out double remote));
            return remote;
        }

        private static void AssertUnsynchronized(RemoteTimeSynchronizer sync)
        {
            Assert.IsTrue(sync.IsValid);
            Assert.IsFalse(sync.IsSynchronized);
            Assert.IsFalse(sync.TryGetFrameRemoteSeconds(out _));
            Assert.IsFalse(sync.TryGetRemoteSeconds(1d, out _));
        }

        [Test]
        public void EachRemoteStartsUnsynchronizedAndAdoptsFirstSampleWithoutJumpEvenAfterReset()
        {
            using ChronoManager manager = new ChronoManager(1f);
            RemoteTimeSynchronizer first = manager.CreateRemoteTimeSynchronizer(Options);
            RemoteTimeSynchronizer other = manager.CreateRemoteTimeSynchronizer(Options);
            first.Jumped += _ => Assert.Fail();
            AssertUnsynchronized(first);
            Assert.IsTrue(first.AddSample(12d, 2d, 2d));
            Assert.IsTrue(first.IsSynchronized);
            Assert.AreEqual(13d, Estimate(first, 3d));
            AssertUnsynchronized(other);
            Assert.IsTrue(other.AddSample(50d, 2d, 2d));
            manager.Advance(0f);
            Assert.IsTrue(first.TryGetFrameRemoteSeconds(out _));
            first.Reset();
            AssertUnsynchronized(first);
            Assert.IsTrue(first.AddSample(-4d, 1d, 1d));
            Assert.AreEqual(-5d, Estimate(first, 0d));
            Assert.AreEqual(51d, Estimate(other, 3d));
        }

        [Test]
        public void AdvanceProvidesNoFrameRemoteTimeBeforeTheFirstSample()
        {
            using ChronoManager manager = new ChronoManager(1f);
            RemoteTimeSynchronizer sync = manager.CreateRemoteTimeSynchronizer(Options);

            manager.Advance(0.25f);
            Assert.IsFalse(sync.TryGetFrameRemoteSeconds(out _));
        }

        [Test]
        public void ResetDiscardsEarlierSamplesEvenWhenTheWindowHasRoomForBoth()
        {
            using ChronoManager manager = new ChronoManager(1f);
            RemoteTimeOptions options = new RemoteTimeOptions(2, 0.25, 0.5);
            RemoteTimeSynchronizer sync = manager.CreateRemoteTimeSynchronizer(options);
            Assert.IsTrue(sync.AddSample(10d, 1d, 1d));
            sync.Reset();

            const double Remote = 100d;
            const double Send = 2d;
            const double Receive = 3d;
            Assert.IsTrue(sync.AddSample(Remote, Send, Receive));
            Assert.That(Estimate(sync, Receive), Is.InRange(Remote, Remote + (Receive - Send)));
        }

        [Test]
        public void ConcurrentLocalTimeReadersEachObserveNondecreasingSeconds()
        {
            const int Count = 4;
            using Barrier barrier = new Barrier(Count);
            Thread[] readers = new Thread[Count];
            bool[] succeeded = new bool[Count];
            for (int i = 0; i < Count; i++)
            {
                int index = i;
                readers[i] = new Thread(() =>
                {
                    barrier.SignalAndWait();
                    double previous = RemoteTimeSynchronizer.LocalSeconds;
                    for (int j = 0; j < 10000; j++)
                    {
                        double current = RemoteTimeSynchronizer.LocalSeconds;
                        if (!(current >= previous))
                        {
                            return;
                        }
                        previous = current;
                    }
                    succeeded[index] = true;
                });
                readers[i].Start();
            }
            foreach (Thread reader in readers)
            {
                reader.Join();
            }
            Assert.That(succeeded, Is.All.EqualTo(true));
        }

        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(double.NegativeInfinity)]
        public void NonFiniteInstantsCannotEstablishOrChangeAnEstimate(double invalid)
        {
            using ChronoManager manager = new ChronoManager(1f);
            RemoteTimeSynchronizer sync = manager.CreateRemoteTimeSynchronizer(Options);
            Assert.IsFalse(sync.AddSample(invalid, 2d, 2d));
            AssertUnsynchronized(sync);
            Assert.IsTrue(sync.AddSample(11d, 1d, 1d));
            Assert.IsFalse(sync.AddSample(invalid, 2d, 2d));
            Assert.IsFalse(sync.AddSample(30d, invalid, 2d));
            Assert.IsFalse(sync.AddSample(30d, 2d, invalid));
            Assert.IsTrue(sync.IsSynchronized);
            Assert.AreEqual(13d, Estimate(sync, 3d));
        }

        [Test]
        public void RejectedSamplesDoNotChangeEstimateOrLastAcceptedReceiveTime()
        {
            using ChronoManager manager = new ChronoManager(1f);
            RemoteTimeSynchronizer sync = manager.CreateRemoteTimeSynchronizer(Options);
            Assert.IsFalse(sync.AddSample(10d, 3d, 2d));
            AssertUnsynchronized(sync);
            Assert.IsTrue(sync.AddSample(12d, 2d, 2d));
            Assert.IsFalse(sync.AddSample(50d, 5d, 4d));
            Assert.IsFalse(sync.AddSample(40d, 1d, 1d));
            Assert.IsTrue(sync.IsSynchronized);
            Assert.AreEqual(12d, Estimate(sync, 2d));
            Assert.IsTrue(sync.AddSample(12d, 2d, 2d));
        }

        [TestCase(0.75)]
        [TestCase(-0.75)]
        public void JumpAboveThresholdImmediatelyAppliesAndReportsSignedDifference(double change)
        {
            using ChronoManager manager = new ChronoManager(1f);
            RemoteTimeSynchronizer sync = manager.CreateRemoteTimeSynchronizer(Options);
            int jumps = 0;
            sync.Jumped += difference =>
            {
                jumps++;
                Assert.AreEqual(change, difference);
                Assert.AreEqual(11d + change, Estimate(sync, 1d));
            };

            Assert.IsTrue(sync.AddSample(10d, 0d, 0d));
            Assert.AreEqual(0, jumps);
            Assert.IsTrue(sync.AddSample(11d + change, 1d, 1d));
            Assert.AreEqual(1, jumps);
            Assert.AreEqual(12d + change, Estimate(sync, 2d));
        }

        [Test]
        public void JumpUsesCurrentOffsetEvenWhenConsecutiveTargetsAreWithinThreshold()
        {
            using ChronoManager manager = new ChronoManager(1f);
            RemoteTimeSynchronizer sync = manager.CreateRemoteTimeSynchronizer(Options);
            int jumps = 0;
            sync.Jumped += difference =>
            {
                jumps++;
                Assert.AreEqual(0.75, difference);
            };

            Assert.IsTrue(sync.AddSample(10d, 1d, 1d));
            Assert.IsTrue(sync.AddSample(10.375, 1d, 1d));
            Assert.AreEqual(0, jumps);
            Assert.IsTrue(sync.AddSample(10.75, 1d, 1d));
            Assert.AreEqual(1, jumps);
            Assert.AreEqual(10.75, Estimate(sync, 1d));
        }

        [Test]
        public void AcceptingASampleWithoutAJumpNeverLowersEstimatesAtTheSameOrLaterInstants()
        {
            using ChronoManager manager = new ChronoManager(1f);
            RemoteTimeSynchronizer sync = manager.CreateRemoteTimeSynchronizer(Options);
            sync.Jumped += _ => Assert.Fail();
            Assert.IsTrue(sync.AddSample(4.2, 10d, 10d));
            double previous = Estimate(sync, 10d);

            Assert.IsTrue(sync.AddSample(4.25, 10d, 10d));
            foreach (double local in new[] { 10d, 10.01, 10.1, 10.5 })
            {
                double current = Estimate(sync, local);
                Assert.GreaterOrEqual(current, previous);
                previous = current;
            }
        }

        [Test]
        public void DecreasingTargetsWithinOrAtThresholdNeverJumpOrMoveEstimatesBackwards()
        {
            using ChronoManager manager = new ChronoManager(1f);
            RemoteTimeSynchronizer sync = manager.CreateRemoteTimeSynchronizer(Options);
            sync.Jumped += _ => Assert.Fail();
            Assert.IsTrue(sync.AddSample(10d, 0d, 0d));
            double previous = Estimate(sync, 0d);
            for (int i = 1; i <= 8; i++)
            {
                double local = i * 0.03125;
                Assert.IsTrue(sync.AddSample(local + 10d - i * 0.0625, local, local));
                double current = Estimate(sync, local);
                Assert.GreaterOrEqual(current, previous);
                previous = current;
            }

            sync.Reset();
            Assert.IsTrue(sync.AddSample(10d, 1d, 1d));
            previous = Estimate(sync, 1d);
            Assert.IsTrue(sync.AddSample(9.5, 1d, 1d));
            Assert.GreaterOrEqual(Estimate(sync, 1d), previous);
        }

        [Test]
        public void TimerCallbackSeesAllClocksAndSynchronizedRemotesUpdatedByAdvance()
        {
            using ChronoManager manager = new ChronoManager(1f);
            Clock child = manager.RealClock.CreateChild(2f);
            RemoteTimeSynchronizer first = manager.CreateRemoteTimeSynchronizer(Options);
            RemoteTimeSynchronizer second = manager.CreateRemoteTimeSynchronizer(Options);
            Assert.IsTrue(first.AddSample(10d, 0d, 0d));
            Assert.IsTrue(second.AddSample(20d, 0d, 0d));
            bool wasCalled = false;
            manager.RealClock.StartTimer(0.25, () =>
            {
                wasCalled = true;
                Assert.AreEqual(0.5d, child.ElapsedSeconds);
                Assert.IsTrue(first.TryGetFrameRemoteSeconds(out _));
                Assert.IsTrue(second.TryGetFrameRemoteSeconds(out _));
            });
            Assert.Catch(() => manager.Advance(-1f));
            Assert.IsFalse(wasCalled);
            Assert.IsFalse(first.TryGetFrameRemoteSeconds(out _));
            manager.Advance(0.25f);
            Assert.IsTrue(wasCalled);
        }

        [Test]
        public void DisposingManagerInvalidatesEverySynchronizer()
        {
            using ChronoManager manager = new ChronoManager(1f);
            RemoteTimeSynchronizer first = manager.CreateRemoteTimeSynchronizer(Options);
            RemoteTimeSynchronizer second = manager.CreateRemoteTimeSynchronizer(Options);
            Assert.IsTrue(first.AddSample(1d, 0d, 0d));
            manager.Dispose();
            manager.Dispose();
            Assert.IsFalse(first.IsValid);
            Assert.IsFalse(second.IsValid);
        }

        [Test]
        public void CloselySpacedQueriesStayMonotonicAsALargeOffsetDecreases()
        {
            using ChronoManager manager = new ChronoManager(1f);
            RemoteTimeSynchronizer sync = manager.CreateRemoteTimeSynchronizer(Options);
            sync.Jumped += _ => Assert.Fail();
            Assert.IsTrue(sync.AddSample(3999999000d, 0d, 0d));
            double previous = Estimate(sync, 0d);
            Assert.IsTrue(sync.AddSample(3999998999.75, 0d, 0d));
            for (int i = 1; i <= 128; i++)
            {
                double current = Estimate(sync, i / 8388608d);
                Assert.GreaterOrEqual(current, previous);
                previous = current;
            }
        }
    }
}
