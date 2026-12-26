using System;
using System.Collections.Generic;
using Blanketmen.Hypnos.Flow;
using Cysharp.Threading.Tasks;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Flow
{
    [Category("Behavior")]
    public sealed class FlowTransitionTests
    {
        private static readonly FlowSignalId Next = new FlowSignalId("Next");

        [Test]
        public void StartEntersAncestorsInOrderAndRejectsRestartDuringAndAfterEntry()
        {
            List<string> calls = new List<string>();
            TestFlowState root = new TestFlowState("Root", calls);
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState leaf = new TestFlowState("Leaf", calls);
            UniTaskCompletionSource gate = new UniTaskCompletionSource();
            parent.OnEnter = (_, _) => gate.Task;
            FlowStateDefinition[] states = { root.Define(), parent.Define(root.Id), leaf.Define(parent.Id) };
            using FlowMachine machine = new FlowMachine(states, leaf.Id, root.Id, _ => { });

            UniTask run = machine.RunAsync();
            CollectionAssert.AreEqual(new[] { "Enter Root", "Enter Parent" }, calls);
            Assert.Throws<InvalidOperationException>(() => machine.RunAsync());
            gate.TrySetResult();
            Assert.Throws<InvalidOperationException>(() => machine.RunAsync());
            CollectionAssert.AreEqual(new[] { "Enter Root", "Enter Parent", "Enter Leaf" }, calls);
            foreach (TestFlowState state in new[] { root, parent, leaf })
            {
                FlowEntry entry = state.Entries[0];
                Assert.IsFalse(entry.SourceId.IsValid);
                Assert.IsFalse(entry.SignalId.IsValid);
                Assert.IsNull(entry.Failure);
            }
            Assert.AreEqual(UniTaskStatus.Pending, run.Status);
            machine.Dispose();
            run.GetAwaiter().GetResult();
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" \t")]
        public void InvalidSignalThrowsRegardlessOfFlowLifetime(string name)
        {
            TestFlowState state = new TestFlowState("Start", new List<string>());
            using FlowMachine machine = new FlowMachine(new[] { state.Define() }, state.Id, state.Id, _ => { });
            FlowSignalId invalid = name == null ? default : new FlowSignalId(name);
            UniTaskCompletionSource gate = new UniTaskCompletionSource();
            state.OnEnter = (_, _) => gate.Task;

            Assert.Throws<ArgumentException>(() => machine.Send(invalid));
            machine.RunAsync().Forget();
            Assert.Throws<ArgumentException>(() => machine.Send(invalid));
            gate.TrySetResult();
            Assert.Throws<ArgumentException>(() => machine.Send(invalid));
            machine.Dispose();
            Assert.Throws<ArgumentException>(() => machine.Send(invalid));
        }

        [Test]
        public void SignalsQueuedDuringEntryWaitForTicksAndReenterSiblingsWithFreshTokens()
        {
            List<string> calls = new List<string>();
            TestFlowState root = new TestFlowState("Root", calls);
            TestFlowState first = new TestFlowState("First", calls);
            TestFlowState second = new TestFlowState("Second", calls);
            FlowSignalId back = new FlowSignalId("Back");
            FlowStateDefinition[] states =
            {
                root.Define(),
                first.Define(root.Id, new FlowTransition(Next, second.Id), new FlowTransition(back, root.Id)),
                second.Define(root.Id, new FlowTransition(Next, root.Id), new FlowTransition(back, first.Id))
            };
            using FlowMachine machine = new FlowMachine(states, first.Id, root.Id, _ => { });
            UniTaskCompletionSource gate = new UniTaskCompletionSource();
            bool wasAccepted = false;
            bool wasCancelledBeforeExit = false;
            first.OnEnter = (_, _) =>
            {
                wasAccepted = machine.Send(Next);
                return gate.Task;
            };
            first.OnExit = (_, _) =>
            {
                wasCancelledBeforeExit = first.EntryTokens[0].IsCancellationRequested;
                return UniTask.CompletedTask;
            };

            Assert.IsFalse(machine.Send(back));
            machine.RunAsync().Forget();
            Assert.IsTrue(wasAccepted);
            Assert.IsTrue(machine.Send(new FlowSignalId("next")));
            Assert.IsTrue(machine.Send(back));
            machine.Tick(1);
            Assert.IsEmpty(first.ExitTargets);
            gate.TrySetResult();
            first.OnEnter = null;
            Assert.IsFalse(first.EntryTokens[0].IsCancellationRequested);
            Assert.IsEmpty(second.Entries);
            Assert.IsTrue(machine.Send(Next));
            Assert.IsEmpty(first.ExitTargets);

            machine.Tick(1);
            Assert.IsTrue(wasCancelledBeforeExit);
            Assert.IsFalse(first.ExitTokens[0].IsCancellationRequested);
            CollectionAssert.AreEqual(new[] { second.Id }, first.ExitTargets);
            Assert.AreEqual(1, second.Entries.Count);
            Assert.IsEmpty(second.ExitTargets);

            machine.Tick(1);
            CollectionAssert.AreEqual(new[] { first.Id }, second.ExitTargets);
            Assert.AreEqual(2, first.Entries.Count);
            Assert.IsFalse(first.EntryTokens[1].IsCancellationRequested);
            Assert.IsFalse(first.ExitTokens[0].IsCancellationRequested);
            Assert.IsEmpty(root.ExitTargets);
            Assert.AreEqual(1, root.Entries.Count);
            Assert.IsFalse(root.EntryTokens[0].IsCancellationRequested);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void FirstMatchingTransitionFromTheDeepestStateSelectsTheTargetPath(bool canStay)
        {
            List<string> calls = new List<string>();
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState child = new TestFlowState("Child", calls);
            TestFlowState other = new TestFlowState("Other", calls);
            TestFlowState target = new TestFlowState("Target", calls);
            FlowStateDefinition[] states =
            {
                parent.Define(null, new FlowTransition(Next, target.Id), new FlowTransition(Next, parent.Id)),
                child.Define(parent.Id, new FlowTransition(Next, child.Id, () => canStay),
                    new FlowTransition(Next, parent.Id, () => canStay)),
                other.Define(),
                target.Define(other.Id)
            };
            using FlowMachine machine = new FlowMachine(states, child.Id, parent.Id, _ => { });
            machine.RunAsync().Forget();
            calls.Clear();
            machine.Send(Next);
            machine.Tick(1);
            if (canStay)
            {
                CollectionAssert.AreEqual(new[] { "Tick Parent", "Tick Child" }, calls);
                Assert.IsFalse(child.EntryTokens[0].IsCancellationRequested);
                return;
            }

            CollectionAssert.AreEqual(
                new[] { "Tick Parent", "Tick Child", "Exit Child", "Exit Parent", "Enter Other", "Enter Target" }, calls);
            CollectionAssert.AreEqual(new[] { target.Id }, child.ExitTargets);
            CollectionAssert.AreEqual(new[] { target.Id }, parent.ExitTargets);
            foreach (TestFlowState state in new[] { other, target })
            {
                FlowEntry entry = state.Entries[0];
                Assert.AreEqual(child.Id, entry.SourceId);
                Assert.AreEqual(Next, entry.SignalId);
                Assert.IsNull(entry.Failure);
            }
        }

        [Test]
        public void ThrowingConditionConsumesItsSignalAndDefersTheQueuedReturnToParent()
        {
            List<string> calls = new List<string>();
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState child = new TestFlowState("Child", calls);
            Exception error = new Exception();
            FlowSignalId back = new FlowSignalId("Back");
            FlowStateDefinition[] states =
            {
                parent.Define(),
                child.Define(parent.Id, new FlowTransition(Next, parent.Id, () => throw error),
                    new FlowTransition(back, parent.Id))
            };
            using FlowMachine machine = new FlowMachine(states, child.Id, parent.Id, _ => { });
            machine.RunAsync().Forget();
            calls.Clear();
            machine.Send(Next);
            machine.Send(back);

            Assert.AreSame(error, Assert.Catch(() => machine.Tick(1)));
            CollectionAssert.AreEqual(new[] { "Tick Parent", "Tick Child" }, calls);
            machine.Tick(1);
            CollectionAssert.AreEqual(new[] { "Tick Parent", "Tick Child", "Tick Parent", "Tick Child", "Exit Child" }, calls);
            Assert.IsFalse(parent.EntryTokens[0].IsCancellationRequested);
        }
    }
}
