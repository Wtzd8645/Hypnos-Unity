using System;
using System.Collections.Generic;
using Blanketmen.Hypnos.Flow;
using Cysharp.Threading.Tasks;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Flow
{
    [Category("Behavior")]
    public sealed class FlowDisposalTests
    {
        private static readonly FlowSignalId Next = new FlowSignalId("Next");

        [TestCase(false)]
        [TestCase(true)]
        public void DisposalEndsTheFlowPermanentlyAndReleasesStatesChildFirst(bool hasStarted)
        {
            List<string> calls = new List<string>();
            TestFlowState root = new TestFlowState("Root", calls);
            TestFlowState child = new TestFlowState("Child", calls);
            FlowStateDefinition[] states = { root.Define(), child.Define(root.Id) };
            using FlowMachine machine = new FlowMachine(states, child.Id, root.Id, _ => { });
            UniTask run = default;
            if (hasStarted)
            {
                run = machine.RunAsync();
                root.EntryTokens[0].Register(() => calls.Add("Cancel Root"));
                child.EntryTokens[0].Register(() => calls.Add("Cancel Child"));
            }

            calls.Clear();
            machine.Dispose();
            string[] expected = hasStarted
                ? new[] { "Cancel Child", "Cancel Root", "Dispose Child", "Dispose Root" }
                : new[] { "Dispose Child", "Dispose Root" };
            CollectionAssert.AreEqual(expected, calls);
            if (hasStarted)
            {
                Assert.AreEqual(UniTaskStatus.Succeeded, run.Status);
                run.GetAwaiter().GetResult();
            }

            Assert.Throws<ObjectDisposedException>(() => machine.RunAsync());
            Assert.IsFalse(machine.Send(Next));
            machine.Tick(1);
            machine.FixedTick(2);
            machine.Dispose();
            CollectionAssert.AreEqual(expected, calls);
        }

        [Test]
        public void CleanupErrorsAreCollectedWithoutInterruptingCancellationOrFaultingRun()
        {
            List<string> calls = new List<string>();
            Exception entryCancellationError = new Exception();
            Exception exitCancellationError = new Exception();
            Exception childError = new Exception();
            Exception rootError = new Exception();
            TestFlowState root = new TestFlowState("Root", calls) { OnDispose = () => throw rootError };
            TestFlowState child = new TestFlowState("Child", calls) { OnDispose = () => throw childError };
            TestFlowState leaf = new TestFlowState("Leaf", calls);
            UniTaskCompletionSource gate = new UniTaskCompletionSource();
            leaf.OnExit = (_, _) => gate.Task;
            FlowStateDefinition[] states =
            {
                root.Define(), child.Define(root.Id), leaf.Define(child.Id, new FlowTransition(Next, root.Id))
            };
            using FlowMachine machine = new FlowMachine(states, leaf.Id, root.Id, _ => { });
            UniTask run = machine.RunAsync();
            try
            {
                machine.Send(Next);
                machine.Tick(1);
                child.EntryTokens[0].Register(() => throw entryCancellationError);
                leaf.ExitTokens[0].Register(() => throw exitCancellationError);
                calls.Clear();

                AggregateException error = Assert.Throws<AggregateException>(machine.Dispose);
                CollectionAssert.AreEquivalent(new[] { entryCancellationError, exitCancellationError, childError, rootError },
                    error.Flatten().InnerExceptions);
                Assert.IsTrue(child.EntryTokens[0].IsCancellationRequested);
                Assert.IsTrue(root.EntryTokens[0].IsCancellationRequested);
                Assert.IsTrue(leaf.ExitTokens[0].IsCancellationRequested);
                CollectionAssert.AreEqual(new[] { "Dispose Leaf", "Dispose Child", "Dispose Root" }, calls);
                Assert.IsFalse(machine.Send(Next));
                Assert.AreEqual(UniTaskStatus.Succeeded, run.Status);
                run.GetAwaiter().GetResult();
            }
            finally
            {
                gate.TrySetResult();
            }
        }

        [TestCase(false, "success")]
        [TestCase(false, "canceled")]
        [TestCase(false, "error")]
        [TestCase(false, "assertion")]
        [TestCase(true, "success")]
        [TestCase(true, "canceled")]
        [TestCase(true, "error")]
        [TestCase(true, "assertion")]
        public void DisposalDoesNotWaitForEntryOrExitAndOnlyReportsLateNonCancellationErrors(
            bool isExiting, string outcome)
        {
            List<string> calls = new List<string>();
            List<Exception> failures = new List<Exception>();
            TestFlowState root = new TestFlowState("Root", calls);
            TestFlowState child = new TestFlowState("Child", calls);
            TestFlowState leaf = new TestFlowState("Leaf", calls);
            UniTaskCompletionSource gate = new UniTaskCompletionSource();
            if (isExiting)
            {
                leaf.OnExit = (_, _) => gate.Task;
            }
            else
            {
                child.OnEnter = (_, _) => gate.Task;
            }
            FlowStateDefinition[] states =
            {
                root.Define(), child.Define(root.Id), leaf.Define(child.Id, new FlowTransition(Next, root.Id))
            };
            using FlowMachine machine = new FlowMachine(states, leaf.Id, root.Id, failures.Add);
            UniTask run = machine.RunAsync();
            try
            {
                if (isExiting)
                {
                    machine.Send(Next);
                    machine.Tick(1);
                    Assert.IsTrue(leaf.EntryTokens[0].IsCancellationRequested);
                    leaf.ExitTokens[0].Register(() => calls.Add("Cancel Exit"));
                }
                child.EntryTokens[0].Register(() => calls.Add("Cancel Child"));
                root.EntryTokens[0].Register(() => calls.Add("Cancel Root"));
                Assert.AreEqual(UniTaskStatus.Pending, run.Status);
                calls.Clear();

                machine.Dispose();
                Assert.AreEqual(UniTaskStatus.Succeeded, run.Status);
                run.GetAwaiter().GetResult();
                List<string> expected = new List<string> { "Cancel Child", "Cancel Root" };
                if (isExiting)
                {
                    expected.Add("Cancel Exit");
                }
                expected.AddRange(new[] { "Dispose Leaf", "Dispose Child", "Dispose Root" });
                CollectionAssert.AreEqual(expected, calls);
                Assert.IsEmpty(failures);

                Exception lateError = null;
                switch (outcome)
                {
                    case "success": gate.TrySetResult(); break;
                    case "canceled": gate.TrySetCanceled(); break;
                    case "error":
                        lateError = new Exception();
                        gate.TrySetException(lateError);
                        break;
                    case "assertion":
                        lateError = new UnityEngine.Assertions.AssertionException("assertion", "test");
                        gate.TrySetException(lateError);
                        break;
                }

                machine.Tick(1);
                machine.FixedTick(2);
                machine.Dispose();
                CollectionAssert.AreEqual(expected, calls);
                CollectionAssert.AreEqual(lateError == null ? Array.Empty<Exception>() : new[] { lateError }, failures);
            }
            finally
            {
                gate.TrySetResult();
            }
        }

        [TestCase("enter")]
        [TestCase("update")]
        [TestCase("condition true")]
        [TestCase("condition false")]
        [TestCase("cancel")]
        public void DisposalInsideACallbackStopsAllFurtherWork(string phase)
        {
            List<string> calls = new List<string>();
            List<Exception> failures = new List<Exception>();
            TestFlowState root = new TestFlowState("Root", calls);
            TestFlowState child = new TestFlowState("Child", calls);
            Action dispose = null;
            bool CanLeave()
            {
                if (phase == "condition true" || phase == "condition false")
                {
                    dispose();
                }
                return phase != "condition false";
            }

            FlowStateDefinition[] states =
            {
                root.Define(),
                child.Define(root.Id, new FlowTransition(Next, root.Id, CanLeave),
                    new FlowTransition(Next, root.Id, () => throw new Exception()))
            };
            using FlowMachine machine = new FlowMachine(states, child.Id, root.Id, failures.Add);
            dispose = machine.Dispose;
            if (phase == "enter")
            {
                root.OnEnter = (_, _) =>
                {
                    machine.Dispose();
                    return UniTask.CompletedTask;
                };
            }
            if (phase == "update")
            {
                root.OnTick = _ => machine.Dispose();
            }
            UniTask run = machine.RunAsync();
            if (phase == "cancel")
            {
                child.EntryTokens[0].Register(machine.Dispose);
            }
            machine.Send(Next);
            machine.Tick(1);

            Assert.AreEqual(UniTaskStatus.Succeeded, run.Status);
            run.GetAwaiter().GetResult();
            Assert.IsTrue(root.EntryTokens[0].IsCancellationRequested);
            if (phase != "enter")
            {
                Assert.IsTrue(child.EntryTokens[0].IsCancellationRequested);
            }
            Assert.IsEmpty(failures);
            machine.Dispose();
            List<string> expected = new List<string> { "Enter Root" };
            if (phase != "enter")
            {
                expected.Add("Enter Child");
                expected.Add("Tick Root");
                if (phase != "update")
                {
                    expected.Add("Tick Child");
                }
            }
            expected.AddRange(new[] { "Dispose Child", "Dispose Root" });
            CollectionAssert.AreEqual(expected, calls);
        }
    }
}
