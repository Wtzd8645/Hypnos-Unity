using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.Flow
{
    /// <summary>
    /// All operations, including completion of state entry and exit, must run on the Unity main thread.
    /// Only the owner should drive Tick and FixedTick. Both update active states from parent to child.
    /// Neither update may be called from within an update.
    /// </summary>
    public sealed partial class FlowMachine : IDisposable
    {
        private sealed class Activation
        {
            public Node Node { get; }
            public StateCancellation Cancellation { get; } = new StateCancellation();
            public bool HasEntered { get; set; }

            public Activation(Node node)
            {
                Node = node;
            }
        }

        private sealed class StateCancellation
        {
            private readonly CancellationTokenSource source = new CancellationTokenSource();
            private bool isCalling;
            private bool isCancelling;

            public CancellationToken BeginCall()
            {
                isCalling = true;
                return source.Token;
            }

            public void FinishCall()
            {
                isCalling = false;
                if (source.IsCancellationRequested && !isCancelling)
                {
                    source.Dispose();
                }
            }

            public IReadOnlyList<Exception> Cancel()
            {
                if (source.IsCancellationRequested)
                {
                    return Array.Empty<Exception>();
                }

                // Cancellation can synchronously complete the call or reenter Dispose.
                isCancelling = true;
                try
                {
                    source.Cancel();
                    return Array.Empty<Exception>();
                }
                catch (AggregateException error)
                {
                    return error.InnerExceptions;
                }
                finally
                {
                    isCancelling = false;
                    if (!isCalling)
                    {
                        source.Dispose();
                    }
                }
            }
        }

        private readonly Node initialNode;
        private readonly Node failureNode;
        private readonly Action<Exception> onFailure;

        private UniTaskCompletionSource completion;
        private bool isEnded;

        private readonly List<Activation> path = new List<Activation>();
        private readonly StateCancellation exitCancellation = new StateCancellation();
        private bool isTransitioning;

        private readonly Queue<FlowSignalId> signals = new Queue<FlowSignalId>();

        private readonly List<Activation> updateSnapshot = new List<Activation>();
        private int updateCount;
        private bool isUpdating;

        /// <summary>
        /// Starts entry immediately. Call once and await the result exactly once. It completes
        /// only when the flow ends, normally on disposal or with an exception on an assertion
        /// during a transition or failure to enter the failure state.
        /// </summary>
        public UniTask RunAsync()
        {
            if (isEnded)
            {
                throw new ObjectDisposedException(nameof(FlowMachine));
            }
            if (initialNode == null)
            {
                throw new InvalidOperationException("Cannot start a flow during construction.");
            }
            if (completion != null)
            {
                throw new InvalidOperationException("The flow has already started.");
            }

            completion = new UniTaskCompletionSource();
            TransitionAsync(initialNode, default, failureNode).Forget();
            return completion.Task;
        }

        /// <summary>
        /// Queues a valid signal for a later Tick, even during a transition. Returns false
        /// before startup or after the flow ends. An invalid ID always throws ArgumentException.
        /// </summary>
        public bool Send(FlowSignalId signalId)
        {
            if (!signalId.IsValid)
            {
                throw new ArgumentException("A signal must have a name.", nameof(signalId));
            }
            if (isEnded || completion == null)
            {
                return false;
            }
            signals.Enqueue(signalId);
            return true;
        }

        /// <summary>
        /// After updating states, processes queued signals in order while idle, stopping at the first transition.
        /// An assertion in a state update leaves them queued.
        /// </summary>
        public void Tick(float deltaSeconds)
        {
            Update(deltaSeconds, false);
        }

        /// <summary>Does not process queued signals.</summary>
        public void FixedTick(float fixedDeltaSeconds)
        {
            Update(fixedDeltaSeconds, true);
        }

        private void Update(float seconds, bool isFixed)
        {
            if (isEnded || completion == null)
            {
                return;
            }
            if (isUpdating)
            {
                throw new InvalidOperationException("Cannot update a flow during an update.");
            }

            isUpdating = true;
            try
            {
                try
                {
                    UpdateStates(seconds, isFixed);
                }
                catch (Exception updateError) when (!isFixed && !IsAssertion(updateError))
                {
                    try
                    {
                        ProcessSignals();
                    }
                    catch (Exception conditionError)
                    {
                        throw new AggregateException(updateError, conditionError);
                    }
                    throw;
                }

                if (!isFixed)
                {
                    ProcessSignals();
                }
            }
            finally
            {
                isUpdating = false;
            }
        }

        private void ProcessSignals()
        {
            while (!isTransitioning && signals.Count > 0)
            {
                FlowSignalId signalId = signals.Dequeue();
                FlowStateId sourceId = path[path.Count - 1].Node.Definition.Id;
                for (int i = path.Count - 1; i >= 0; i--)
                {
                    IReadOnlyList<FlowTransition> transitions = path[i].Node.Definition.Transitions;
                    for (int j = 0; j < transitions.Count; j++)
                    {
                        FlowTransition transition = transitions[j];
                        if (transition.SignalId != signalId)
                        {
                            continue;
                        }
                        bool isMatch = transition.Condition?.Invoke() ?? true;
                        if (isEnded)
                        {
                            return;
                        }
                        if (isMatch)
                        {
                            FlowEntry entry = new FlowEntry(sourceId, signalId, null);
                            Node fallbackNode = transition.OverrideId.HasValue
                                ? nodes[transition.OverrideId.Value] : failureNode;
                            TransitionAsync(nodes[transition.TargetId], entry, fallbackNode).Forget();
                            return;
                        }
                    }
                }
            }
        }

        private void UpdateStates(float seconds, bool isFixed)
        {
            // An update can complete a pending transition synchronously, even reentering a state.
            updateSnapshot.Clear();
            for (int i = 0; i < updateCount; i++)
            {
                updateSnapshot.Add(path[i]);
            }
            for (int i = 0; i < updateSnapshot.Count && i < updateCount; i++)
            {
                if (path[i] != updateSnapshot[i])
                {
                    break;
                }
                FlowState state = path[i].Node.State;
                if (isFixed)
                {
                    state.FixedTick(seconds);
                }
                else
                {
                    state.Tick(seconds);
                }
            }
        }

        /// <summary>
        /// Ends the flow synchronously. Cancels all tokens and disposes every state child first
        /// without calling ExitAsync or waiting for pending operations. Cleanup errors are thrown
        /// together as an AggregateException. Repeated calls have no effect.
        /// </summary>
        public void Dispose()
        {
            if (isEnded)
            {
                return;
            }

            List<Exception> errors = new List<Exception>();
            End(errors);
            completion?.TrySetResult();
            if (errors.Count != 0)
            {
                throw new AggregateException(errors);
            }
        }

        private void End(List<Exception> errors)
        {
            isEnded = true;
            signals.Clear();
            updateCount = 0;
            updateSnapshot.Clear();
            for (int i = path.Count - 1; i >= 0; i--)
            {
                errors.AddRange(path[i].Cancellation.Cancel());
            }
            path.Clear();
            errors.AddRange(exitCancellation.Cancel());
            DisposeStates(errors);
        }
    }
}
