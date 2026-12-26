using System;
using System.Collections.Generic;
using System.Linq;
using Blanketmen.Hypnos.Flow;
using Cysharp.Threading.Tasks;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Flow
{
    [Category("Behavior")]
    public sealed class FlowCreationTests
    {
        private static readonly FlowStateId Root = new FlowStateId("Root");
        private static readonly FlowStateId Child = new FlowStateId("Child");
        private static readonly FlowStateId Missing = new FlowStateId("Missing");

        private static IEnumerable<Exception> Causes(Exception error)
        {
            if (error is AggregateException aggregate)
            {
                return aggregate.InnerExceptions.SelectMany(Causes);
            }
            return error.InnerException == null ? new[] { error } : Causes(error.InnerException);
        }

        private int factoryCalls;

        private FlowStateDefinition RootDefinition => new FlowStateDefinition(Root, CreateState);
        private FlowStateDefinition ChildDefinition => new FlowStateDefinition(Child, CreateState, Root);

        private FlowState CreateState(FlowMachine machine)
        {
            factoryCalls++;
            return new TestFlowState("Created", new List<string>());
        }

        private string AssertRejectedBeforeAnyFactoryRuns(FlowStateDefinition[] states, FlowStateId initialId,
            FlowStateId failureId, Action<Exception> onFailure)
        {
            factoryCalls = 0;
            FlowMachine machine = null;
            try
            {
                Exception error = Assert.Catch(() => machine = new FlowMachine(states, initialId, failureId, onFailure));
                Assert.AreEqual(0, factoryCalls);
                return error.Message;
            }
            finally
            {
                machine?.Dispose();
            }
        }

        private string AssertRejectedWithRoot(FlowStateDefinition definition)
        {
            return AssertRejectedBeforeAnyFactoryRuns(new[] { RootDefinition, definition }, Root, Root, _ => { });
        }

        [Test]
        public void CreationBuildsEachStateOnceInDeclarationOrderWithoutEntering()
        {
            List<string> calls = new List<string>();
            TestFlowState child = new TestFlowState("child", calls);
            TestFlowState parent = new TestFlowState("Child", calls);

            FlowState Create(TestFlowState state)
            {
                calls.Add($"Create {state.Id}");
                return state;
            }

            FlowStateDefinition[] states =
            {
                new FlowStateDefinition(child.Id, _ => Create(child), parent.Id),
                new FlowStateDefinition(parent.Id, _ => Create(parent))
            };

            using FlowMachine machine = new FlowMachine(states, child.Id, parent.Id, _ => { });
            CollectionAssert.AreEqual(new[] { "Create child", "Create Child" }, calls);
        }

        [Test]
        public void EmptyDefinitionsAreRejected()
        {
            AssertRejectedBeforeAnyFactoryRuns(Array.Empty<FlowStateDefinition>(), Root, Root, _ => { });
        }

        [Test]
        public void NullDefinitionCollectionIsRejected()
        {
            AssertRejectedBeforeAnyFactoryRuns(null, Root, Root, _ => { });
        }

        [Test]
        public void NullDefinitionIsRejectedBeforeAnyFactoryRuns()
        {
            AssertRejectedWithRoot(null);
        }

        [Test]
        public void MissingFactoryIsRejectedBeforeAnyFactoryRuns()
        {
            string message = AssertRejectedWithRoot(new FlowStateDefinition(Child, null));
            StringAssert.Contains("Child", message);
        }

        [Test]
        public void NullTransitionIsRejectedBeforeAnyFactoryRuns()
        {
            string message = AssertRejectedWithRoot(new FlowStateDefinition(Child, CreateState, Root, (FlowTransition)null));
            StringAssert.Contains("Child", message);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("  ")]
        public void InvalidStateIdIsRejectedBeforeAnyFactoryRuns(string name)
        {
            FlowStateId id = name == null ? default : new FlowStateId(name);
            AssertRejectedWithRoot(new FlowStateDefinition(id, CreateState));
        }

        [Test]
        public void DuplicateStateIdIsRejectedBeforeAnyFactoryRuns()
        {
            string message = AssertRejectedWithRoot(new FlowStateDefinition(Root, CreateState));
            StringAssert.Contains("Root", message);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" ")]
        public void InvalidSignalIdIsRejectedBeforeAnyFactoryRuns(string name)
        {
            FlowSignalId signal = name == null ? default : new FlowSignalId(name);
            FlowTransition transition = new FlowTransition(signal, Root);
            string message = AssertRejectedWithRoot(new FlowStateDefinition(Child, CreateState, Root, transition));
            StringAssert.Contains("Child", message);
        }

        [Test]
        public void UndefinedInitialStateIsRejectedBeforeAnyFactoryRuns()
        {
            FlowStateDefinition[] states = { RootDefinition, ChildDefinition };
            string message = AssertRejectedBeforeAnyFactoryRuns(states, Missing, Root, _ => { });
            StringAssert.Contains("Missing", message);
        }

        [Test]
        public void UndefinedFailureStateIsRejectedBeforeAnyFactoryRuns()
        {
            FlowStateDefinition[] states = { RootDefinition, ChildDefinition };
            string message = AssertRejectedBeforeAnyFactoryRuns(states, Root, Missing, _ => { });
            StringAssert.Contains("Missing", message);
        }

        [Test]
        public void UndefinedParentIsRejectedBeforeAnyFactoryRuns()
        {
            string message = AssertRejectedWithRoot(new FlowStateDefinition(Child, CreateState, Missing));
            StringAssert.Contains("Missing", message);
        }

        [Test]
        public void UndefinedTargetIsRejectedBeforeAnyFactoryRuns()
        {
            FlowTransition transition = new FlowTransition(new FlowSignalId("Go"), Missing);
            string message = AssertRejectedWithRoot(new FlowStateDefinition(Child, CreateState, Root, transition));
            StringAssert.Contains("Missing", message);
        }

        [Test]
        public void UndefinedOverrideIsRejectedBeforeAnyFactoryRuns()
        {
            FlowTransition transition = new FlowTransition(new FlowSignalId("Go"), Root, overrideId: Missing);
            string message = AssertRejectedWithRoot(new FlowStateDefinition(Child, CreateState, Root, transition));
            StringAssert.Contains("Missing", message);
        }

        [Test]
        public void ParentCycleIsRejectedBeforeAnyFactoryRuns()
        {
            FlowStateId other = new FlowStateId("Other");
            FlowStateDefinition[] states =
            {
                RootDefinition,
                new FlowStateDefinition(Child, CreateState, other),
                new FlowStateDefinition(other, CreateState, Child)
            };
            string message = AssertRejectedBeforeAnyFactoryRuns(states, Root, Root, _ => { });
            Assert.That(message, Does.Contain("Child").Or.Contain("Other"));
        }

        [Test]
        public void FailureStateWithAParentIsRejectedBeforeAnyFactoryRuns()
        {
            FlowStateDefinition[] states = { RootDefinition, ChildDefinition };
            string message = AssertRejectedBeforeAnyFactoryRuns(states, Root, Child, _ => { });
            StringAssert.Contains("Child", message);
        }

        [Test]
        public void MissingFailureHandlerIsRejectedBeforeAnyFactoryRuns()
        {
            FlowStateDefinition[] states = { RootDefinition, ChildDefinition };
            AssertRejectedBeforeAnyFactoryRuns(states, Root, Root, null);
        }

        [TestCase("throw")]
        [TestCase("null")]
        [TestCase("reused")]
        public void FactoryFailureReleasesCreatedStatesChildFirstAndPreservesAllErrors(string fault)
        {
            List<string> calls = new List<string>();
            Exception creationError = new Exception();
            Exception childError = new Exception();
            Exception parentError = new Exception();
            TestFlowState parent = new TestFlowState("Parent", calls) { OnDispose = () => throw parentError };
            TestFlowState child = new TestFlowState("Child", calls);

            FlowState Fail(FlowMachine machine)
            {
                child.OnDispose = () =>
                {
                    child.OnDispose = null;
                    machine.Dispose();
                    throw childError;
                };
                if (fault == "throw")
                {
                    throw creationError;
                }
                return fault == "null" ? null : child;
            }

            FlowStateDefinition[] states =
            {
                parent.Define(),
                child.Define(parent.Id),
                new FlowStateDefinition(new FlowStateId("Third"), Fail)
            };

            FlowMachine machine = null;
            Exception error;
            try
            {
                error = Assert.Catch(() => machine = new FlowMachine(states, child.Id, parent.Id, _ => { }));
            }
            finally
            {
                machine?.Dispose();
            }
            CollectionAssert.AreEqual(new[] { "Dispose Child", "Dispose Parent" }, calls);
            StringAssert.Contains("Third", error.Message);
            Exception[] causes = Causes(error).ToArray();
            Assert.AreEqual(3, causes.Length);
            CollectionAssert.Contains(causes, childError);
            CollectionAssert.Contains(causes, parentError);
            if (fault == "throw")
            {
                CollectionAssert.Contains(causes, creationError);
            }
        }

        [Test]
        public void AFactoryCannotEnterStatesDuringConstruction()
        {
            List<string> calls = new List<string>();
            TestFlowState initial = new TestFlowState("Initial", calls);
            TestFlowState other = new TestFlowState("Other", calls);
            FlowState Create(FlowMachine flow)
            {
                try
                {
                    flow.RunAsync().Forget();
                }
                catch (Exception)
                {
                    // The factory can continue even if the premature start is rejected.
                }
                return other;
            }

            FlowStateDefinition[] states = { initial.Define(), new FlowStateDefinition(other.Id, Create) };
            using FlowMachine machine = new FlowMachine(states, initial.Id, initial.Id, _ => { });
            Assert.IsEmpty(calls);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DisposalDuringConstructionCannotReviveTheFlowOrReleaseAStateTwice(bool returnsSameInstance)
        {
            List<string> calls = new List<string>();
            TestFlowState initial = new TestFlowState("Initial", calls);
            TestFlowState other = new TestFlowState("Other", calls);
            FlowMachine captured = null;
            FlowState Create(FlowMachine flow)
            {
                captured = flow;
                flow.Dispose();
                return returnsSameInstance ? initial : other;
            }

            FlowStateDefinition[] states = { initial.Define(), new FlowStateDefinition(other.Id, Create) };
            try
            {
                using FlowMachine machine = new FlowMachine(states, initial.Id, initial.Id, _ => { });
            }
            catch (Exception) when (captured != null)
            {
                // Construction may fail once its lifetime has ended.
            }

            Assert.IsNotNull(captured);
            captured.Dispose();
            Assert.Throws<ObjectDisposedException>(() => captured.RunAsync());
            string[] expected = returnsSameInstance
                ? new[] { "Dispose Initial" }
                : new[] { "Dispose Initial", "Dispose Other" };
            CollectionAssert.AreEquivalent(expected, calls);
        }
    }
}