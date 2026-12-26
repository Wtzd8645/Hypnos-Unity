using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using Blanketmen.Hypnos.Network;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Network
{
    [Category("Behavior")]
    public sealed class NetworkManagerTests
    {
        private sealed class CustomDataException : Exception
        {
            private readonly bool shouldThrow;

            public override IDictionary Data => shouldThrow
                ? throw new NotSupportedException()
                : new ReadOnlyDictionary<object, object>(new Dictionary<object, object>());

            internal CustomDataException(bool shouldThrow) => this.shouldThrow = shouldThrow;
        }

        [Test]
        public void OnlyTheFirstOwnerCanStartAndReleaseItsCommunicators()
        {
            using NetworkManager first = new NetworkManager();
            using NetworkManager second = new NetworkManager();
            TestCommunicator owned = new TestCommunicator();
            TestCommunicator peer = new TestCommunicator();
            TestCommunicator independent = new TestCommunicator();

            Assert.That(first.Add(owned), Is.True);
            Assert.That(first.Add(owned), Is.False);
            Assert.That(second.Add(owned), Is.False);
            Assert.That(first.Add(peer), Is.True);
            Assert.That(second.Add(independent), Is.True);
            Assert.That(owned.CanOperate, Is.False);
            Assert.That(second.Initialize(), Is.True);
            Assert.That(owned.CanOperate, Is.False);

            peer.InitializeHandler = () => !owned.CanOperate && !peer.CanOperate;
            Assert.That(first.Initialize(), Is.True);
            Assert.That(owned.CanOperate && peer.CanOperate, Is.True);
            Assert.That(owned.Post(1) && independent.Post(2), Is.True);
            first.Update();
            Assert.That(owned.Delivered, Is.EqualTo(new[] { 1 }));
            Assert.That(independent.Delivered, Is.Empty);
            first.Dispose();
            first.Dispose();

            Assert.That(owned.CanOperate || peer.CanOperate, Is.False);
            Assert.That(owned.DisposeCount, Is.EqualTo(1));
            Assert.That(peer.DisposeCount, Is.EqualTo(1));
            Assert.That(independent.CanOperate, Is.True);
            Assert.That(independent.DisposeCount, Is.Zero);
            second.Update();
            Assert.That(independent.Delivered, Is.EqualTo(new[] { 2 }));
        }

        [Test]
        public void FailedInitializationStopsAndReleasesEveryRegistrationPermanently()
        {
            using NetworkManager manager = new NetworkManager();
            TestCommunicator first = new TestCommunicator();
            TestCommunicator failure = new TestCommunicator { InitializeHandler = () => false };
            TestCommunicator last = new TestCommunicator();

            Assert.That(manager.Add(first) && manager.Add(failure) && manager.Add(last), Is.True);
            Assert.That(manager.Initialize(), Is.False);
            Assert.That(first.CanOperate || failure.CanOperate || last.CanOperate, Is.False);
            Assert.That(first.DisposeCount, Is.EqualTo(1));
            Assert.That(failure.DisposeCount, Is.EqualTo(1));
            Assert.That(last.DisposeCount, Is.EqualTo(1));

            Assert.That(manager.Initialize(), Is.False);
            manager.Dispose();
            Assert.That(first.InitializeCount, Is.EqualTo(1));
            Assert.That(failure.InitializeCount, Is.EqualTo(1));
            Assert.That(last.InitializeCount, Is.Zero);
            Assert.That(first.DisposeCount + failure.DisposeCount + last.DisposeCount, Is.EqualTo(3));

            using NetworkManager another = new NetworkManager();
            Assert.That(another.Add(last), Is.False);
        }

        [Test]
        public void UpdateFixesEveryFifoPrefixBeforeTheFirstCallback()
        {
            using NetworkManager manager = new NetworkManager();
            TestCommunicator left = new TestCommunicator(limit: 4);
            TestCommunicator right = new TestCommunicator(limit: 4);
            Assert.That(manager.Add(left) && manager.Add(right) && manager.Initialize(), Is.True);
            int caller = Thread.CurrentThread.ManagedThreadId;
            int callbacks = 0;
            void OnReceived(int value)
            {
                Assert.That(Thread.CurrentThread.ManagedThreadId, Is.EqualTo(caller));
                if (++callbacks == 1)
                {
                    PostFromWorker(3);
                }
            }

            void PostFromWorker(int value)
            {
                Task<bool> post = Task.Run(() => left.Post(value) && right.Post(value));
                Assert.That(post.Wait(TimeSpan.FromSeconds(5)), Is.True);
                Assert.That(post.Result, Is.True);
            }

            left.Received += OnReceived;
            right.Received += OnReceived;
            PostFromWorker(1);
            PostFromWorker(2);
            Assert.That(callbacks, Is.Zero);
            manager.Update();
            Assert.That(left.Delivered, Is.EqualTo(new[] { 1, 2 }));
            Assert.That(right.Delivered, Is.EqualTo(new[] { 1, 2 }));
            Assert.That(left.Released, Is.EquivalentTo(left.Delivered));
            Assert.That(right.Released, Is.EquivalentTo(right.Delivered));

            manager.Update();
            Assert.That(left.Delivered, Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(right.Delivered, Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(callbacks, Is.EqualTo(6));
        }

        [Test]
        public void QueueSlotsAreIndependentAndOnlyAcceptedEventsAreReleased()
        {
            using NetworkManager manager = new NetworkManager();
            TestCommunicator single = new TestCommunicator(capacity: 1);
            TestCommunicator pair = new TestCommunicator(capacity: 2);
            Assert.That(manager.Add(single) && manager.Add(pair), Is.True);
            Assert.That(single.Post(0), Is.False);
            Assert.That(manager.Initialize(), Is.True);

            Assert.That(single.Post(1), Is.True);
            Assert.That(single.Post(2), Is.False);
            Assert.That(single.PendingCount, Is.EqualTo(1));
            Assert.That(pair.Post(3) && pair.Post(4), Is.True);
            Assert.That(pair.Post(5), Is.False);
            Assert.That(pair.PendingCount, Is.EqualTo(2));

            single.Received += value =>
            {
                Assert.That(single.Released, Is.Empty);
                Assert.That(single.PendingCount, Is.Zero);
                Assert.That(single.Post(6), Is.True);
            };
            manager.Update();
            Assert.That(single.Delivered, Is.EqualTo(new[] { 1 }));
            Assert.That(single.Released, Is.EqualTo(new[] { 1 }));
            Assert.That(single.PendingCount, Is.EqualTo(1));
            manager.Dispose();
            Assert.That(single.Post(7), Is.False);
            manager.Update();
            Assert.That(single.PendingCount + pair.PendingCount, Is.Zero);
            Assert.That(single.Delivered, Is.EqualTo(new[] { 1 }));
            Assert.That(single.Released, Is.EquivalentTo(new[] { 1, 6 }));
            Assert.That(pair.Released, Is.EquivalentTo(new[] { 3, 4 }));
            Assert.That(single.ReclaimedByProducer, Is.EqualTo(new[] { 0, 2, 7 }));
            Assert.That(pair.ReclaimedByProducer, Is.EqualTo(new[] { 5 }));
        }

        [Test]
        public void ThrowingCallbackStopsTheEntireRoundAndOnlyItsEventIsReleased()
        {
            using NetworkManager manager = new NetworkManager();
            TestCommunicator left = new TestCommunicator(limit: 4);
            TestCommunicator right = new TestCommunicator(limit: 4);
            Assert.That(manager.Add(left) && manager.Add(right) && manager.Initialize(), Is.True);
            InvalidOperationException expected = new InvalidOperationException();
            void OnReceived(int value) => throw expected;

            left.Received += OnReceived;
            right.Received += OnReceived;
            Assert.That(left.Post(1) && left.Post(2) && right.Post(3) && right.Post(4), Is.True);
            Assert.That(Assert.Throws<InvalidOperationException>(manager.Update), Is.SameAs(expected));
            Assert.That(left.Delivered.Count + right.Delivered.Count, Is.EqualTo(1));
            Assert.That(left.Released, Is.EqualTo(left.Delivered));
            Assert.That(right.Released, Is.EqualTo(right.Delivered));
            Assert.That(left.PendingCount + right.PendingCount, Is.EqualTo(3));

            left.Received -= OnReceived;
            right.Received -= OnReceived;
            manager.Update();
            Assert.That(left.Delivered, Is.EqualTo(new[] { 1, 2 }));
            Assert.That(right.Delivered, Is.EqualTo(new[] { 3, 4 }));
            Assert.That(left.Released, Is.EquivalentTo(left.Delivered));
            Assert.That(right.Released, Is.EquivalentTo(right.Delivered));
        }

        [Test]
        public void ThrowingReleaseDoesNotReplaceAnExistingCallbackException()
        {
            CheckCallbackFailure(new InvalidOperationException());
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ACallbackExceptionWithInaccessibleDataStillSurvivesAReleaseFailure(bool shouldThrow)
        {
            CheckCallbackFailure(new CustomDataException(shouldThrow));
        }

        private void CheckCallbackFailure(Exception callbackFailure)
        {
            using NetworkManager manager = new NetworkManager();
            TestCommunicator communicator = new TestCommunicator();
            Assert.That(manager.Add(communicator) && manager.Initialize(), Is.True);
            Exception cleanupFailure = new InvalidOperationException();
            communicator.Received += value => throw callbackFailure;
            communicator.ReleaseHandler = value => throw cleanupFailure;
            Assert.That(communicator.Post(1), Is.True);

            Assert.That(Assert.Catch(manager.Update), Is.SameAs(callbackFailure));
            Assert.That(communicator.Released, Is.EqualTo(new[] { 1 }));
            Assert.That(communicator.PendingCount, Is.Zero);
        }

        [Test]
        public void DisposalRevokesOperationsAndReleasesEveryEventEvenAfterCleanupFailures()
        {
            using NetworkManager manager = new NetworkManager();
            TestCommunicator first = new TestCommunicator();
            TestCommunicator second = new TestCommunicator();
            Assert.That(manager.Add(first) && manager.Add(second) && manager.Initialize(), Is.True);
            Assert.That(first.Post(1) && first.Post(2) && second.Post(3), Is.True);

            bool couldStillOperate = true;
            first.StoppingHandler = () =>
            {
                couldStillOperate = first.CanOperate || second.Post(4);
                throw new InvalidOperationException();
            };
            first.DisposeHandler = () => throw new InvalidOperationException();
            first.ReleaseHandler = value => throw new InvalidOperationException();
            Assert.Catch(manager.Dispose);
            manager.Dispose();

            Assert.That(couldStillOperate, Is.False);
            Assert.That(first.DisposeCount, Is.EqualTo(1));
            Assert.That(second.DisposeCount, Is.EqualTo(1));
            Assert.That(first.PendingCount + second.PendingCount, Is.Zero);
            Assert.That(first.Delivered.Count + second.Delivered.Count, Is.Zero);
            Assert.That(first.Released, Is.EquivalentTo(new[] { 1, 2 }));
            Assert.That(second.Released, Is.EqualTo(new[] { 3 }));
        }
    }
}
