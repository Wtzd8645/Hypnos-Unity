using System;
using System.Collections.Generic;
using System.Threading;
using Blanketmen.Hypnos.Flow;
using Cysharp.Threading.Tasks;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Flow
{
    [Category("Behavior")]
    public sealed class FlowRecoveryTests
    {
        private static readonly FlowSignalId Next = new FlowSignalId("Next");
        private static readonly FlowSignalId Retry = new FlowSignalId("Retry");

        private static FlowMachine CreateTransitionFromChild(TestFlowState parent, TestFlowState source,
            TestFlowState target, TestFlowState failure, List<Exception> reported = null, FlowStateId? overrideId = null)
        {
            FlowStateDefinition[] states =
            {
                parent.Define(null, new FlowTransition(Retry, source.Id)),
                source.Define(parent.Id, new FlowTransition(Next, target.Id, overrideId: overrideId)),
                target.Define(),
                failure.Define(null, new FlowTransition(Retry, source.Id))
            };
            return new FlowMachine(states, source.Id, failure.Id, error =>
            {
                if (reported != null)
                {
                    reported.Add(error);
                    source.Calls.Add("Reported");
                }
            });
        }

        private static void BeginTransition(FlowMachine machine, List<string> calls)
        {
            machine.RunAsync().Forget();
            calls.Clear();
            machine.Send(Next);
            machine.Tick(1);
        }

        private static void AssertRecoveryEntry(FlowEntry entry, FlowStateId sourceId, Exception error)
        {
            Assert.AreEqual(sourceId, entry.SourceId);
            Assert.AreEqual(Next, entry.SignalId);
            Assert.AreSame(error, entry.Failure);
        }

        private static FlowMachine CreateTransition(TestFlowState source, TestFlowState target,
            TestFlowState failure, List<Exception> reported)
        {
            FlowStateDefinition[] states =
            {
                source.Define(null, new FlowTransition(Next, target.Id)), target.Define(), failure.Define()
            };
            return new FlowMachine(states, source.Id, failure.Id, error =>
            {
                reported.Add(error);
                source.Calls.Add("Reported");
            });
        }

        private static void AssertFailureExitedWithoutTargetAndFlowEnded(FlowMachine machine, TestFlowState failure,
            List<string> calls)
        {
            Assert.AreEqual(1, failure.ExitTargets.Count);
            Assert.IsFalse(failure.ExitTargets[0].IsValid);
            Assert.IsTrue(failure.EntryTokens[0].IsCancellationRequested);
            Assert.IsTrue(failure.ExitTokens[0].IsCancellationRequested);
            CollectionAssert.AreEquivalent(new[] { "Dispose Start", "Dispose Failure", "Dispose Unused" },
                calls.FindAll(call => call.StartsWith("Dispose ")));
            Assert.IsFalse(machine.Send(Next));
        }

        private static Exception FailEntryWithThrowingHandler(TestFlowState start, TestFlowState failure,
            Exception error, Exception handlerError, bool shouldEndBeforeFailure = false)
        {
            UniTaskCompletionSource gate = new UniTaskCompletionSource();
            start.OnEnter = (_, _) => gate.Task;
            List<Exception> reported = new List<Exception>();
            List<Exception> published = new List<Exception>();
            using FlowMachine machine = new FlowMachine(new[] { start.Define(), failure.Define() },
                start.Id, failure.Id, exception =>
                {
                    reported.Add(exception);
                    throw handlerError;
                });
            UniTaskScheduler.UnobservedTaskException += published.Add;
            try
            {
                machine.RunAsync().Forget();
                if (shouldEndBeforeFailure)
                {
                    machine.Dispose();
                }
                gate.TrySetException(error);
                CollectionAssert.AreEqual(new[] { error }, reported);
                Assert.AreEqual(1, published.Count);
                return published[0];
            }
            finally
            {
                UniTaskScheduler.UnobservedTaskException -= published.Add;
            }
        }

        private static void AssertFailureEntryReportsErrorsInOrder(FlowEntry entry, FlowStateId sourceId,
            List<Exception> reported, params Exception[] errors)
        {
            CollectionAssert.AreEqual(errors, reported);
            Assert.AreEqual(sourceId, entry.SourceId);
            Assert.AreEqual(Next, entry.SignalId);
            Assert.IsInstanceOf<AggregateException>(entry.Failure);
            CollectionAssert.AreEqual(errors, ((AggregateException)entry.Failure).InnerExceptions);
        }

        private static List<Exception> EndFlowInCancellationCallbackAndThrow(Exception error)
        {
            List<string> calls = new List<string>();
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState child = new TestFlowState("Child", calls);
            FlowStateDefinition[] states =
            {
                parent.Define(),
                child.Define(parent.Id, new FlowTransition(Next, parent.Id))
            };
            List<Exception> reported = new List<Exception>();
            using FlowMachine machine = new FlowMachine(states, child.Id, parent.Id, reported.Add);
            UniTask run = machine.RunAsync();
            child.EntryTokens[0].Register(() =>
            {
                machine.Dispose();
                throw error;
            });
            calls.Clear();

            machine.Send(Next);
            machine.Tick(1);

            Assert.AreEqual(UniTaskStatus.Succeeded, run.Status);
            run.GetAwaiter().GetResult();
            CollectionAssert.AreEqual(new[] { "Tick Parent", "Tick Child", "Dispose Child", "Dispose Parent" }, calls);
            return reported;
        }

        private static List<Exception> CancelWithTwoCallbackErrors(Exception first, Exception second)
        {
            List<string> calls = new List<string>();
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState child = new TestFlowState("Child", calls);
            FlowStateDefinition[] states =
            {
                parent.Define(),
                child.Define(parent.Id, new FlowTransition(Next, parent.Id))
            };
            List<Exception> reported = new List<Exception>();
            List<UniTaskStatus> statusesBeforeDispose = new List<UniTaskStatus>();
            UniTask run = default;
            Action dispose = null;
            using FlowMachine machine = new FlowMachine(states, child.Id, parent.Id, error =>
            {
                reported.Add(error);
                statusesBeforeDispose.Add(run.Status);
                dispose();
            });
            dispose = machine.Dispose;
            run = machine.RunAsync();

            int callbackCount = 0;
            void OnCancellation()
            {
                callbackCount++;
                throw callbackCount == 1 ? first : second;
            }

            child.EntryTokens[0].Register(OnCancellation);
            child.EntryTokens[0].Register(OnCancellation);
            machine.Send(Next);
            machine.Tick(1);

            Assert.AreEqual(2, callbackCount);
            Assert.AreEqual(UniTaskStatus.Faulted, run.Status);
            AggregateException failure = Assert.Throws<AggregateException>(() => run.GetAwaiter().GetResult());
            CollectionAssert.AreEqual(new[] { first, second }, failure.InnerExceptions);
            Assert.IsEmpty(child.ExitTargets);
            Assert.That(statusesBeforeDispose, Is.All.EqualTo(UniTaskStatus.Faulted));
            return reported;
        }

        [Test]
        public void StartupFailureAllowsQueuedRetryAndLaterOrdinaryEntryIntoTheFailureState()
        {
            List<string> calls = new List<string>();
            TestFlowState start = new TestFlowState("Start", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            Exception error = new Exception();
            List<Exception> reported = new List<Exception>();
            UniTaskCompletionSource gate = new UniTaskCompletionSource();
            start.OnEnter = (_, _) => throw error;
            failure.OnEnter = (_, _) => gate.Task;
            FlowStateDefinition[] states =
            {
                start.Define(null, new FlowTransition(Next, failure.Id)),
                failure.Define(null, new FlowTransition(Next, start.Id))
            };
            using FlowMachine machine = new FlowMachine(states, start.Id, failure.Id, reported.Add);
            machine.RunAsync().Forget();
            CollectionAssert.AreEqual(new[] { error }, reported);
            CollectionAssert.AreEqual(new[] { "Enter Start", "Exit Start", "Enter Failure" }, calls);
            CollectionAssert.AreEqual(new[] { failure.Id }, start.ExitTargets);
            FlowEntry recovery = failure.Entries[0];
            Assert.IsFalse(recovery.SourceId.IsValid);
            Assert.IsFalse(recovery.SignalId.IsValid);
            Assert.AreSame(error, recovery.Failure);

            Assert.IsTrue(machine.Send(Next));
            machine.Tick(1);
            Assert.IsEmpty(failure.ExitTargets);
            start.OnEnter = null;
            failure.OnEnter = null;
            gate.TrySetResult();
            calls.Clear();
            machine.Tick(2);
            Assert.IsTrue(machine.Send(Next));
            machine.Tick(3);

            CollectionAssert.AreEqual(new[]
            {
                "Tick Failure", "Exit Failure", "Enter Start", "Tick Start", "Exit Start", "Enter Failure"
            }, calls);
            Assert.IsNull(start.Entries[1].Failure);
            Assert.IsNull(failure.Entries[1].Failure);
            CollectionAssert.AreEqual(new[] { error }, reported);
        }

        [Test]
        public void ExitCancellationIsReportedOnceBeforeLeavingTheParentForFailure()
        {
            List<string> calls = new List<string>();
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState source = new TestFlowState("Source", calls);
            TestFlowState target = new TestFlowState("Target", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            Exception error = new OperationCanceledException();
            source.OnExit = (_, _) => throw error;
            List<Exception> reported = new List<Exception>();
            using FlowMachine machine = CreateTransitionFromChild(parent, source, target, failure, reported);

            BeginTransition(machine, calls);

            CollectionAssert.AreEqual(new[] { error }, reported);
            CollectionAssert.AreEqual(new[] { target.Id }, source.ExitTargets);
            CollectionAssert.AreEqual(new[] { failure.Id }, parent.ExitTargets);
            AssertRecoveryEntry(failure.Entries[0], source.Id, error);
            CollectionAssert.AreEqual(new[]
            {
                "Tick Parent", "Tick Source", "Exit Source", "Reported", "Exit Parent", "Enter Failure"
            }, calls);
        }

        [Test]
        public void EntryCancellationIsReportedOnceBeforeExitingTheTargetForTheParentOverride()
        {
            List<string> calls = new List<string>();
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState source = new TestFlowState("Source", calls);
            TestFlowState target = new TestFlowState("Target", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            Exception error = new OperationCanceledException();
            target.OnEnter = (_, _) => throw error;
            List<Exception> reported = new List<Exception>();
            using FlowMachine machine = CreateTransitionFromChild(parent, source, target, failure, reported, parent.Id);

            BeginTransition(machine, calls);

            CollectionAssert.AreEqual(new[] { error }, reported);
            CollectionAssert.AreEqual(new[] { target.Id }, source.ExitTargets);
            CollectionAssert.AreEqual(new[] { parent.Id }, target.ExitTargets);
            AssertRecoveryEntry(parent.Entries[1], source.Id, error);
            CollectionAssert.AreEqual(new[]
            {
                "Tick Parent", "Tick Source", "Exit Source", "Exit Parent", "Enter Target", "Reported",
                "Exit Target", "Enter Parent"
            }, calls);
        }

        [Test]
        public void DelayedExitErrorIsReportedOnceAndKeepsTheParentOverrideActive()
        {
            List<string> calls = new List<string>();
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState source = new TestFlowState("Source", calls);
            TestFlowState target = new TestFlowState("Target", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            UniTaskCompletionSource exit = new UniTaskCompletionSource();
            source.OnExit = (_, _) => exit.Task;
            Exception error = new Exception();
            List<Exception> reported = new List<Exception>();
            using FlowMachine machine = CreateTransitionFromChild(parent, source, target, failure, reported, parent.Id);

            BeginTransition(machine, calls);
            Assert.IsEmpty(reported);
            exit.TrySetException(error);

            CollectionAssert.AreEqual(new[] { error }, reported);
            CollectionAssert.AreEqual(new[] { target.Id }, source.ExitTargets);
            Assert.IsFalse(parent.EntryTokens[0].IsCancellationRequested);
            CollectionAssert.AreEqual(new[] { "Tick Parent", "Tick Source", "Exit Source", "Reported" }, calls);
        }

        [Test]
        public void DelayedEntryErrorIsReportedOnceBeforeExitingTheTargetForFailure()
        {
            List<string> calls = new List<string>();
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState source = new TestFlowState("Source", calls);
            TestFlowState target = new TestFlowState("Target", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            UniTaskCompletionSource enter = new UniTaskCompletionSource();
            target.OnEnter = (_, _) => enter.Task;
            Exception error = new Exception();
            List<Exception> reported = new List<Exception>();
            using FlowMachine machine = CreateTransitionFromChild(parent, source, target, failure, reported);

            BeginTransition(machine, calls);
            Assert.IsEmpty(reported);
            enter.TrySetException(error);

            CollectionAssert.AreEqual(new[] { error }, reported);
            CollectionAssert.AreEqual(new[] { target.Id }, source.ExitTargets);
            CollectionAssert.AreEqual(new[] { failure.Id }, target.ExitTargets);
            AssertRecoveryEntry(failure.Entries[0], source.Id, error);
            CollectionAssert.AreEqual(new[]
            {
                "Tick Parent", "Tick Source", "Exit Source", "Exit Parent", "Enter Target", "Reported",
                "Exit Target", "Enter Failure"
            }, calls);
        }

        [Test]
        public void RetainedParentHandlesTheSignalQueuedDuringAFailedExitOnTheNextTick()
        {
            List<string> calls = new List<string>();
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState source = new TestFlowState("Source", calls);
            TestFlowState target = new TestFlowState("Target", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            UniTaskCompletionSource exit = new UniTaskCompletionSource();
            source.OnExit = (_, _) => exit.Task;
            using FlowMachine machine = CreateTransitionFromChild(parent, source, target, failure, overrideId: parent.Id);

            BeginTransition(machine, calls);
            Assert.IsTrue(machine.Send(Retry));
            exit.TrySetException(new Exception());
            CollectionAssert.AreEqual(new[] { "Tick Parent", "Tick Source", "Exit Source" }, calls);

            calls.Clear();
            machine.Tick(2);
            CollectionAssert.AreEqual(new[] { "Tick Parent", "Enter Source" }, calls);
            Assert.AreEqual(parent.Id, source.Entries[1].SourceId);
            Assert.AreEqual(Retry, source.Entries[1].SignalId);
        }

        [Test]
        public void FailureStateHandlesTheSignalQueuedDuringAFailedEntryOnTheNextTick()
        {
            List<string> calls = new List<string>();
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState source = new TestFlowState("Source", calls);
            TestFlowState target = new TestFlowState("Target", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            UniTaskCompletionSource enter = new UniTaskCompletionSource();
            target.OnEnter = (_, _) => enter.Task;
            using FlowMachine machine = CreateTransitionFromChild(parent, source, target, failure);

            BeginTransition(machine, calls);
            Assert.IsTrue(machine.Send(Retry));
            enter.TrySetException(new Exception());
            CollectionAssert.AreEqual(new[]
            {
                "Tick Parent", "Tick Source", "Exit Source", "Exit Parent", "Enter Target", "Exit Target", "Enter Failure"
            }, calls);

            calls.Clear();
            machine.Tick(2);
            CollectionAssert.AreEqual(new[] { "Tick Failure", "Exit Failure", "Enter Parent", "Enter Source" }, calls);
            Assert.AreEqual(failure.Id, source.Entries[1].SourceId);
            Assert.AreEqual(Retry, source.Entries[1].SignalId);
        }

        [Test]
        public void FailedParentExitsAndReentersWithItsOverrideChildUsingTheSameRecoveryCause()
        {
            List<string> calls = new List<string>();
            TestFlowState start = new TestFlowState("Start", calls);
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState target = new TestFlowState("Target", calls);
            TestFlowState fallback = new TestFlowState("Fallback", calls);
            FlowStateDefinition[] states =
            {
                start.Define(null, new FlowTransition(Next, target.Id, overrideId: fallback.Id)),
                parent.Define(),
                target.Define(parent.Id),
                fallback.Define(parent.Id)
            };
            Exception error = new Exception();
            parent.OnEnter = (_, _) => parent.Entries.Count == 1 ? throw error : UniTask.CompletedTask;
            using FlowMachine machine = new FlowMachine(states, start.Id, start.Id, _ => { });
            machine.RunAsync().Forget();
            calls.Clear();
            machine.Send(Next);
            machine.Tick(1);

            CollectionAssert.AreEqual(new[]
            {
                "Tick Start", "Exit Start", "Enter Parent", "Exit Parent", "Enter Parent", "Enter Fallback"
            }, calls);
            CollectionAssert.AreEqual(new[] { fallback.Id }, parent.ExitTargets);
            Assert.IsTrue(parent.EntryTokens[0].IsCancellationRequested);
            Assert.IsFalse(parent.EntryTokens[1].IsCancellationRequested);
            foreach (FlowEntry entry in new[] { parent.Entries[1], fallback.Entries[0] })
            {
                Assert.AreEqual(start.Id, entry.SourceId);
                Assert.AreEqual(Next, entry.SignalId);
                Assert.AreSame(error, entry.Failure);
            }
        }

        [Test]
        public void TargetExitErrorSkipsTheOverrideAndRecoveryCollectsTheParentExitError()
        {
            List<string> calls = new List<string>();
            TestFlowState root = new TestFlowState("Root", calls);
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState source = new TestFlowState("Source", calls);
            TestFlowState target = new TestFlowState("Target", calls);
            TestFlowState fallback = new TestFlowState("Fallback", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            FlowStateDefinition[] states =
            {
                root.Define(), parent.Define(root.Id),
                source.Define(parent.Id, new FlowTransition(Next, target.Id, overrideId: fallback.Id)),
                target.Define(parent.Id),
                fallback.Define(root.Id),
                failure.Define()
            };
            Exception entryError = new Exception();
            Exception exitError = new Exception();
            Exception parentExitError = new Exception();
            target.OnEnter = (_, _) => throw entryError;
            target.OnExit = (_, _) => throw exitError;
            parent.OnExit = (_, _) => throw parentExitError;
            List<Exception> reported = new List<Exception>();
            using FlowMachine machine = new FlowMachine(states, source.Id, failure.Id, reported.Add);

            BeginTransition(machine, calls);

            CollectionAssert.AreEqual(new[] { fallback.Id }, target.ExitTargets);
            Assert.IsEmpty(fallback.Entries);
            CollectionAssert.AreEqual(new[] { failure.Id }, parent.ExitTargets);
            CollectionAssert.AreEqual(new[] { failure.Id }, root.ExitTargets);
            AssertFailureEntryReportsErrorsInOrder(failure.Entries[0], source.Id, reported,
                entryError, exitError, parentExitError);
        }

        [Test]
        public void OverrideEntryErrorFallsBackToFailureDespiteTheParentExitError()
        {
            List<string> calls = new List<string>();
            TestFlowState root = new TestFlowState("Root", calls);
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState source = new TestFlowState("Source", calls);
            TestFlowState target = new TestFlowState("Target", calls);
            TestFlowState fallback = new TestFlowState("Fallback", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            FlowStateDefinition[] states =
            {
                root.Define(), parent.Define(root.Id),
                source.Define(parent.Id, new FlowTransition(Next, target.Id, overrideId: fallback.Id)),
                target.Define(parent.Id),
                fallback.Define(parent.Id),
                failure.Define()
            };
            Exception entryError = new Exception();
            Exception overrideError = new Exception();
            Exception parentExitError = new Exception();
            target.OnEnter = (_, _) => throw entryError;
            fallback.OnEnter = (_, _) => throw overrideError;
            parent.OnExit = (_, _) => throw parentExitError;
            List<Exception> reported = new List<Exception>();
            using FlowMachine machine = new FlowMachine(states, source.Id, failure.Id, reported.Add);

            BeginTransition(machine, calls);

            CollectionAssert.AreEqual(new[] { fallback.Id }, target.ExitTargets);
            CollectionAssert.AreEqual(new[] { failure.Id }, fallback.ExitTargets);
            CollectionAssert.AreEqual(new[] { failure.Id }, parent.ExitTargets);
            CollectionAssert.AreEqual(new[] { failure.Id }, root.ExitTargets);
            AssertFailureEntryReportsErrorsInOrder(failure.Entries[0], source.Id, reported,
                entryError, overrideError, parentExitError);
        }

        [Test]
        public void FailedRecoveryExitsFailureWithoutATargetAndFaultsRunWithAllErrorsInOrder()
        {
            List<string> calls = new List<string>();
            TestFlowState start = new TestFlowState("Start", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            TestFlowState unused = new TestFlowState("Unused", calls);
            Exception initial = new Exception();
            Exception entry = new Exception();
            Exception exit = new Exception();
            Exception cleanup = new Exception();
            start.OnEnter = (_, _) => throw initial;
            failure.OnExit = (_, _) => throw exit;
            failure.OnEnter = (_, _) => throw entry;
            List<Exception> reported = new List<Exception>();
            FlowStateDefinition[] states = { start.Define(), failure.Define(), unused.Define() };
            using FlowMachine machine = new FlowMachine(states, start.Id, failure.Id, reported.Add);
            unused.OnDispose = () => throw cleanup;

            UniTask run = machine.RunAsync();
            unused.OnDispose = null;
            Assert.AreEqual(UniTaskStatus.Faulted, run.Status);
            AggregateException error = Assert.Throws<AggregateException>(() => run.GetAwaiter().GetResult());
            CollectionAssert.AreEqual(new[] { initial, entry, exit }, reported);
            CollectionAssert.AreEqual(new[] { initial, entry, exit, cleanup }, error.InnerExceptions);
            AssertFailureExitedWithoutTargetAndFlowEnded(machine, failure, calls);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FailureStateEntryErrorDuringStartupExitsWithoutATargetAndFaultsRunEvenWithOneError(
            bool isChildInitial)
        {
            List<string> calls = new List<string>();
            TestFlowState start = new TestFlowState("Start", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            TestFlowState unused = new TestFlowState("Unused", calls);
            Exception entry = new Exception();
            failure.OnEnter = (_, _) => throw entry;
            List<Exception> reported = new List<Exception>();
            FlowStateDefinition[] states = { start.Define(failure.Id), failure.Define(), unused.Define() };
            FlowStateId initialId = isChildInitial ? start.Id : failure.Id;
            using FlowMachine machine = new FlowMachine(states, initialId, failure.Id, reported.Add);

            UniTask run = machine.RunAsync();
            Assert.AreEqual(UniTaskStatus.Faulted, run.Status);
            AggregateException error = Assert.Throws<AggregateException>(() => run.GetAwaiter().GetResult());
            CollectionAssert.AreEqual(new[] { entry }, reported);
            CollectionAssert.AreEqual(new[] { entry }, error.InnerExceptions);
            Assert.IsEmpty(start.Entries);
            AssertFailureExitedWithoutTargetAndFlowEnded(machine, failure, calls);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EntryAssertionFaultsRunWithTheOriginalErrorWithoutReportingOrExiting(bool isNested)
        {
            List<string> calls = new List<string>();
            TestFlowState source = new TestFlowState("Source", calls);
            TestFlowState target = new TestFlowState("Target", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            Exception assertion = new UnityEngine.Assertions.AssertionException("assertion", "test");
            Exception error = isNested ? new AggregateException(new AggregateException(assertion)) : assertion;
            target.OnEnter = (_, _) => throw error;
            List<Exception> reported = new List<Exception>();
            using FlowMachine machine = CreateTransition(source, target, failure, reported);
            UniTask run = machine.RunAsync();

            calls.Clear();
            machine.Send(Next);
            machine.Tick(1);

            Assert.AreEqual(UniTaskStatus.Faulted, run.Status);
            Assert.AreSame(error, Assert.Catch(() => run.GetAwaiter().GetResult()));
            Assert.IsEmpty(reported);
            CollectionAssert.AreEqual(new[] { "Tick Source", "Exit Source", "Enter Target" },
                calls.FindAll(call => !call.StartsWith("Dispose ")));
            CollectionAssert.AreEquivalent(new[] { "Dispose Source", "Dispose Target", "Dispose Failure" },
                calls.FindAll(call => call.StartsWith("Dispose ")));
            Assert.IsFalse(machine.Send(Next));
        }

        [Test]
        public void NestedExitAssertionStopsRecoveryAndPreservesAllErrorsIncludingCleanup()
        {
            List<string> calls = new List<string>();
            TestFlowState source = new TestFlowState("Source", calls);
            TestFlowState target = new TestFlowState("Target", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            Exception initial = new Exception();
            Exception assertion = new UnityEngine.Assertions.AssertionException("assertion", "test");
            Exception nested = new AggregateException(new AggregateException(assertion));
            Exception cleanup = new Exception();
            target.OnEnter = (_, _) => throw initial;
            target.OnExit = (_, _) => throw nested;
            List<Exception> reported = new List<Exception>();
            using FlowMachine machine = CreateTransition(source, target, failure, reported);
            source.OnDispose = () => throw cleanup;
            UniTask run = machine.RunAsync();

            calls.Clear();
            machine.Send(Next);
            machine.Tick(1);
            source.OnDispose = null;

            Assert.AreEqual(UniTaskStatus.Faulted, run.Status);
            Exception terminal = Assert.Catch(() => run.GetAwaiter().GetResult());
            Assert.IsInstanceOf<AggregateException>(terminal);
            CollectionAssert.AreEqual(new[] { initial, nested, cleanup }, ((AggregateException)terminal).InnerExceptions);
            CollectionAssert.AreEqual(new[] { initial }, reported);
            CollectionAssert.AreEqual(new[] { "Tick Source", "Exit Source", "Enter Target", "Reported", "Exit Target" },
                calls.FindAll(call => !call.StartsWith("Dispose ")));
            CollectionAssert.AreEquivalent(new[] { "Dispose Source", "Dispose Target", "Dispose Failure" },
                calls.FindAll(call => call.StartsWith("Dispose ")));
            Assert.IsFalse(machine.Send(Next));
        }

        [Test]
        public void CancellationErrorIsReportedBeforeExitAndCausesRecovery()
        {
            List<string> calls = new List<string>();
            TestFlowState source = new TestFlowState("Source", calls);
            TestFlowState target = new TestFlowState("Target", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            Exception cancellation = new Exception();
            List<Exception> reported = new List<Exception>();
            using FlowMachine machine = CreateTransition(source, target, failure, reported);
            machine.RunAsync().Forget();
            using CancellationTokenRegistration registration = source.EntryTokens[0].Register(() => throw cancellation);

            calls.Clear();
            machine.Send(Next);
            machine.Tick(1);

            Assert.IsEmpty(target.Entries);
            CollectionAssert.AreEqual(new[] { target.Id }, source.ExitTargets);
            CollectionAssert.AreEqual(new[] { cancellation }, reported);
            CollectionAssert.AreEqual(new[] { "Tick Source", "Reported", "Exit Source", "Enter Failure" }, calls);
            Assert.AreSame(cancellation, failure.Entries[0].Failure);
        }

        [Test]
        public void CancellationAndExitErrorsAreReportedAndPassedToFailureInOrder()
        {
            List<string> calls = new List<string>();
            TestFlowState source = new TestFlowState("Source", calls);
            TestFlowState target = new TestFlowState("Target", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            Exception cancellation = new Exception();
            Exception exit = new Exception();
            source.OnExit = (_, _) => throw exit;
            List<Exception> reported = new List<Exception>();
            using FlowMachine machine = CreateTransition(source, target, failure, reported);
            machine.RunAsync().Forget();
            using CancellationTokenRegistration registration = source.EntryTokens[0].Register(() => throw cancellation);

            calls.Clear();
            machine.Send(Next);
            machine.Tick(1);

            Assert.IsEmpty(target.Entries);
            CollectionAssert.AreEqual(new[] { target.Id }, source.ExitTargets);
            CollectionAssert.AreEqual(new[] { cancellation, exit }, reported);
            CollectionAssert.AreEqual(new[] { "Tick Source", "Reported", "Exit Source", "Reported", "Enter Failure" }, calls);
            AggregateException cause = (AggregateException)failure.Entries[0].Failure;
            CollectionAssert.AreEqual(reported, cause.InnerExceptions);
        }

        [Test]
        public void CancellationAssertionFaultsRunWithoutReportingExitingOrRecovering()
        {
            List<string> calls = new List<string>();
            TestFlowState source = new TestFlowState("Source", calls);
            TestFlowState target = new TestFlowState("Target", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            Exception assertion = new UnityEngine.Assertions.AssertionException("assertion", "test");
            List<Exception> reported = new List<Exception>();
            using FlowMachine machine = CreateTransition(source, target, failure, reported);
            UniTask run = machine.RunAsync();
            using CancellationTokenRegistration registration = source.EntryTokens[0].Register(() => throw assertion);

            machine.Send(Next);
            machine.Tick(1);

            Assert.IsEmpty(target.Entries);
            Assert.AreEqual(UniTaskStatus.Faulted, run.Status);
            Assert.AreSame(assertion, Assert.Catch(() => run.GetAwaiter().GetResult()));
            Assert.IsEmpty(source.ExitTargets);
            Assert.IsEmpty(failure.Entries);
            Assert.IsEmpty(reported);
        }

        [Test]
        public void FailureHandlerErrorIsPublishedOnceWithoutInterruptingRecovery()
        {
            List<string> calls = new List<string>();
            TestFlowState start = new TestFlowState("Start", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            Exception handlerError = new Exception();

            Exception published = FailEntryWithThrowingHandler(start, failure, new Exception(), handlerError);

            Assert.AreSame(handlerError, published);
            Assert.AreEqual(1, failure.Entries.Count);
            Assert.AreEqual(1, start.ExitTargets.Count);
        }

        [Test]
        public void FailureHandlerCancellationIsPublishedOnceWithoutInterruptingRecovery()
        {
            List<string> calls = new List<string>();
            TestFlowState start = new TestFlowState("Start", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            Exception cancellation = new OperationCanceledException();

            Exception published = FailEntryWithThrowingHandler(start, failure, new Exception(), cancellation);

            while (published != cancellation && published.InnerException != null)
            {
                published = published.InnerException;
            }
            Assert.AreSame(cancellation, published);
            Assert.AreEqual(1, failure.Entries.Count);
            Assert.AreEqual(1, start.ExitTargets.Count);
        }

        [Test]
        public void FailureHandlerAssertionFaultsRunWithAllErrorsWithoutRecovering()
        {
            List<string> calls = new List<string>();
            TestFlowState start = new TestFlowState("Start", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            Exception error = new Exception();
            Exception assertion = new UnityEngine.Assertions.AssertionException("assertion", "test");
            start.OnEnter = (_, _) => throw error;
            using FlowMachine machine = new FlowMachine(new[] { start.Define(), failure.Define() },
                start.Id, failure.Id, _ => throw assertion);

            UniTask run = machine.RunAsync();

            Assert.AreEqual(UniTaskStatus.Faulted, run.Status);
            AggregateException terminal = Assert.Throws<AggregateException>(() => run.GetAwaiter().GetResult());
            CollectionAssert.AreEqual(new[] { error, assertion }, terminal.InnerExceptions);
            CollectionAssert.AreEquivalent(new[] { "Enter Start", "Dispose Start", "Dispose Failure" }, calls);
            Assert.IsFalse(machine.Send(Next));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FailureHandlerRethrowingALateErrorPublishesItOnceWithoutRecovery(bool isAssertion)
        {
            List<string> calls = new List<string>();
            TestFlowState start = new TestFlowState("Start", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            Exception error = isAssertion
                ? new UnityEngine.Assertions.AssertionException("assertion", "test") : new Exception();

            Exception published = FailEntryWithThrowingHandler(start, failure, error, error, shouldEndBeforeFailure: true);

            Assert.AreSame(error, published);
            Assert.IsEmpty(failure.Entries);
            Assert.IsEmpty(start.ExitTargets);
        }

        [Test]
        public void DisposalByFailureHandlerCancelsEntryAndPreventsRecovery()
        {
            List<string> calls = new List<string>();
            TestFlowState start = new TestFlowState("Start", calls);
            TestFlowState failure = new TestFlowState("Failure", calls);
            Exception error = new Exception();
            start.OnEnter = (_, _) => throw error;
            List<Exception> reported = new List<Exception>();
            Action dispose = null;
            using FlowMachine machine = new FlowMachine(new[] { start.Define(failure.Id), failure.Define() },
                start.Id, failure.Id, exception =>
                {
                    reported.Add(exception);
                    dispose();
                });
            dispose = machine.Dispose;
            UniTask run = machine.RunAsync();

            Assert.AreEqual(UniTaskStatus.Succeeded, run.Status);
            run.GetAwaiter().GetResult();
            CollectionAssert.AreEqual(new[] { error }, reported);
            Assert.IsTrue(start.EntryTokens[0].IsCancellationRequested);
            Assert.IsTrue(failure.EntryTokens[0].IsCancellationRequested);
            CollectionAssert.AreEqual(new[] { "Enter Failure", "Enter Start", "Dispose Start", "Dispose Failure" }, calls);
        }

        [Test]
        public void CancellationCallbackErrorAfterEndingTheFlowIsReportedOnce()
        {
            Exception error = new Exception();

            CollectionAssert.AreEqual(new[] { error }, EndFlowInCancellationCallbackAndThrow(error));
        }

        [Test]
        public void CancellationExceptionFromTheCallbackThatEndsTheFlowIsIgnored()
        {
            Assert.IsEmpty(EndFlowInCancellationCallbackAndThrow(new OperationCanceledException()));
        }

        [Test]
        public void TwoCancellationAssertionsFaultRunInOrderWithoutBeingReported()
        {
            Exception first = new UnityEngine.Assertions.AssertionException("first", "test");
            Exception second = new UnityEngine.Assertions.AssertionException("second", "test");

            Assert.IsEmpty(CancelWithTwoCallbackErrors(first, second));
        }

        [Test]
        public void CancellationAssertionFaultsRunBeforeTheFollowingCancellationErrorIsReported()
        {
            Exception assertion = new UnityEngine.Assertions.AssertionException("assertion", "test");
            Exception cancellation = new OperationCanceledException();

            CollectionAssert.AreEqual(new[] { cancellation }, CancelWithTwoCallbackErrors(assertion, cancellation));
        }

        [Test]
        public void CancellationAssertionFaultsRunBeforeThePrecedingCallbackErrorIsReported()
        {
            Exception error = new Exception();
            Exception assertion = new UnityEngine.Assertions.AssertionException("assertion", "test");

            CollectionAssert.AreEqual(new[] { error }, CancelWithTwoCallbackErrors(error, assertion));
        }
    }
}