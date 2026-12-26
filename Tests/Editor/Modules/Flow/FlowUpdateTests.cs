using System;
using System.Collections.Generic;
using Blanketmen.Hypnos.Flow;
using Cysharp.Threading.Tasks;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Flow
{
    [Category("Behavior")]
    public sealed class FlowUpdateTests
    {
        private static readonly FlowSignalId Next = new FlowSignalId("Next");

        [Test]
        public void UpdatesForwardTimeFromParentToChildAndOnlyTickProcessesSignalsAfterwards()
        {
            List<string> calls = new List<string>();
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState child = new TestFlowState("Child", calls);
            FlowSignalId check = new FlowSignalId("Check");
            Action checkReentry = null;
            FlowStateDefinition[] states =
            {
                parent.Define(null, new FlowTransition(check, parent.Id, () =>
                {
                    checkReentry();
                    calls.Add("Checked");
                    return false;
                })),
                child.Define(parent.Id, new FlowTransition(Next, parent.Id))
            };
            using FlowMachine machine = new FlowMachine(states, child.Id, parent.Id, _ => { });
            checkReentry = () =>
            {
                Assert.Throws<InvalidOperationException>(() => machine.Tick(1));
                Assert.Throws<InvalidOperationException>(() => machine.FixedTick(1));
            };
            machine.Tick(2);
            machine.FixedTick(4);
            Assert.IsEmpty(calls);
            machine.RunAsync().Forget();
            bool wasAccepted = false;
            parent.OnTick = _ =>
            {
                wasAccepted = machine.Send(Next);
                calls.Add("Sent");
            };
            calls.Clear();

            machine.Send(check);
            machine.FixedTick(float.PositiveInfinity);
            machine.Tick(-0.75f);

            Assert.IsTrue(wasAccepted);
            CollectionAssert.AreEqual(new[]
            {
                "FixedTick Parent", "FixedTick Child", "Tick Parent", "Sent", "Tick Child", "Checked", "Exit Child"
            }, calls);
            foreach (TestFlowState state in new[] { parent, child })
            {
                CollectionAssert.AreEqual(new[] { float.PositiveInfinity }, state.FixedTicks);
                CollectionAssert.AreEqual(new[] { -0.75f }, state.Ticks);
            }
        }

        [Test]
        public void OnlyRetainedAndFullyEnteredStatesUpdateWhileExitAndEntryArePending()
        {
            List<string> calls = new List<string>();
            TestFlowState root = new TestFlowState("Root", calls);
            TestFlowState left = new TestFlowState("Left", calls);
            TestFlowState from = new TestFlowState("From", calls);
            TestFlowState right = new TestFlowState("Right", calls);
            TestFlowState to = new TestFlowState("To", calls);
            FlowStateDefinition[] states =
            {
                root.Define(),
                left.Define(root.Id),
                from.Define(left.Id, new FlowTransition(Next, to.Id)),
                right.Define(root.Id),
                to.Define(right.Id, new FlowTransition(Next, root.Id))
            };
            UniTaskCompletionSource exit = new UniTaskCompletionSource();
            UniTaskCompletionSource enter = new UniTaskCompletionSource();
            from.OnExit = (_, _) => exit.Task;
            to.OnEnter = (_, _) => enter.Task;
            using FlowMachine machine = new FlowMachine(states, from.Id, root.Id, _ => { });
            machine.RunAsync().Forget();
            machine.Send(Next);
            calls.Clear();

            machine.Tick(1);
            Assert.IsTrue(machine.Send(Next));
            machine.FixedTick(2);
            machine.Tick(3);
            CollectionAssert.AreEqual(new[]
            {
                "Tick Root", "Tick Left", "Tick From", "Exit From", "FixedTick Root", "Tick Root"
            }, calls);
            Assert.IsFalse(left.EntryTokens[0].IsCancellationRequested);
            Assert.IsFalse(from.ExitTokens[0].IsCancellationRequested);
            calls.Clear();

            exit.TrySetResult();
            machine.Tick(4);
            machine.FixedTick(5);
            CollectionAssert.AreEqual(new[]
            {
                "Exit Left", "Enter Right", "Enter To", "Tick Root", "Tick Right", "FixedTick Root", "FixedTick Right"
            }, calls);
            calls.Clear();

            root.OnTick = _ => enter.TrySetResult();
            machine.Tick(6);
            CollectionAssert.AreEqual(new[] { "Tick Root", "Tick Right", "Exit To", "Exit Right" }, calls);
        }

        [Test]
        public void StateEnteredByRecoveryDuringAnUpdateWaitsUntilTheNextUpdate()
        {
            List<string> calls = new List<string>();
            TestFlowState root = new TestFlowState("Root", calls);
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState leaf = new TestFlowState("Leaf", calls);
            TestFlowState fallback = new TestFlowState("Fallback", calls);
            FlowStateDefinition[] states =
            {
                root.Define(),
                parent.Define(root.Id, new FlowTransition(Next, leaf.Id, overrideId: fallback.Id)),
                leaf.Define(parent.Id),
                fallback.Define(root.Id)
            };
            UniTaskCompletionSource gate = new UniTaskCompletionSource();
            leaf.OnEnter = (_, _) => gate.Task;
            using FlowMachine machine = new FlowMachine(states, parent.Id, root.Id, _ => { });
            machine.RunAsync().Forget();
            machine.Send(Next);
            machine.Tick(1);
            calls.Clear();

            root.OnTick = _ => gate.TrySetException(new Exception());
            machine.Tick(2);
            CollectionAssert.AreEqual(new[] { "Tick Root", "Exit Leaf", "Exit Parent", "Enter Fallback" }, calls);

            root.OnTick = null;
            machine.Tick(3);
            CollectionAssert.AreEqual(new[] { 3f }, fallback.Ticks);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EitherUpdateRejectsBothNestedUpdatesAndAllowsTheNextUpdate(bool isFixed)
        {
            List<string> calls = new List<string>();
            TestFlowState state = new TestFlowState("State", calls);
            using FlowMachine machine = new FlowMachine(new[] { state.Define() }, state.Id, state.Id, _ => { });
            machine.RunAsync().Forget();
            calls.Clear();

            void OnUpdate(float seconds)
            {
                state.OnTick = null;
                state.OnFixedTick = null;
                Assert.Throws<InvalidOperationException>(() => machine.Tick(seconds));
                Assert.Throws<InvalidOperationException>(() => machine.FixedTick(seconds));
            }

            state.OnTick = OnUpdate;
            state.OnFixedTick = OnUpdate;
            Action<float> update = isFixed ? machine.FixedTick : machine.Tick;
            update(1);
            update(2);
            string expected = isFixed ? "FixedTick State" : "Tick State";
            CollectionAssert.AreEqual(new[] { expected, expected }, calls);
        }

        [TestCase(true, false)]
        [TestCase(false, false)]
        [TestCase(false, true)]
        public void UpdateErrorSkipsChildrenAndOnlyTickStillProcessesSignals(bool isFixed, bool doesConditionThrow)
        {
            List<string> calls = new List<string>();
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState child = new TestFlowState("Child", calls);
            Exception updateError = new Exception();
            Exception conditionError = new Exception();
            List<Exception> failures = new List<Exception>();
            FlowStateDefinition[] states =
            {
                parent.Define(),
                child.Define(parent.Id, new FlowTransition(Next, parent.Id,
                    () => doesConditionThrow ? throw conditionError : true))
            };
            using FlowMachine machine = new FlowMachine(states, child.Id, parent.Id, failures.Add);
            machine.RunAsync().Forget();
            machine.Send(Next);
            parent.OnTick = _ => throw updateError;
            parent.OnFixedTick = _ => throw updateError;

            Action<float> update = isFixed ? machine.FixedTick : machine.Tick;
            Exception error = Assert.Catch(() => update(1));

            Assert.IsEmpty(child.Ticks);
            Assert.IsEmpty(child.FixedTicks);
            Assert.IsEmpty(failures);
            if (doesConditionThrow)
            {
                Assert.IsInstanceOf<AggregateException>(error);
                CollectionAssert.AreEquivalent(new[] { updateError, conditionError },
                    ((AggregateException)error).InnerExceptions);
                Assert.IsEmpty(child.ExitTargets);
                return;
            }
            Assert.AreSame(updateError, error);
            if (isFixed)
            {
                Assert.IsEmpty(child.ExitTargets);
                parent.OnTick = null;
                machine.Tick(2);
            }
            CollectionAssert.AreEqual(new[] { parent.Id }, child.ExitTargets);
        }

        [Test]
        public void TickAssertionIsThrownWithSignalsLeftForTheNextTick()
        {
            List<string> calls = new List<string>();
            TestFlowState parent = new TestFlowState("Parent", calls);
            TestFlowState child = new TestFlowState("Child", calls);
            Exception assertion = new UnityEngine.Assertions.AssertionException("assertion", "test");
            FlowStateDefinition[] states =
            {
                parent.Define(), child.Define(parent.Id, new FlowTransition(Next, parent.Id))
            };
            using FlowMachine machine = new FlowMachine(states, child.Id, parent.Id, _ => { });
            machine.RunAsync().Forget();
            machine.Send(Next);
            child.OnTick = _ => throw assertion;

            Assert.AreSame(assertion, Assert.Catch(() => machine.Tick(1)));
            Assert.IsEmpty(child.ExitTargets);

            child.OnTick = null;
            machine.Tick(2);
            CollectionAssert.AreEqual(new[] { parent.Id }, child.ExitTargets);
        }
    }
}
