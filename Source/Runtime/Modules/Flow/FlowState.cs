using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.Flow
{
    /// <summary>
    /// Entry and exit must complete on the Unity main thread.
    /// Signal expected failures instead of throwing. Handle cancellation, completion and errors of any background work.
    /// </summary>
    public abstract class FlowState : IDisposable
    {
        /// <summary>
        /// Only ending the flow can interrupt a transition. Waiting here delays processing of queued signals.
        /// The token is canceled before ExitAsync or when the flow ends, whichever comes first.
        /// </summary>
        public abstract UniTask EnterAsync(FlowEntry entry, CancellationToken token);

        /// <summary>
        /// Clean up even a partially completed entry. The flow calls this after a failed entry unless
        /// an assertion or disposal ends the flow first.
        /// </summary>
        /// <param name="targetId">The current destination, or an invalid ID when the failure state could not be entered.</param>
        /// <param name="token">Canceled only when the flow ends.</param>
        public abstract UniTask ExitAsync(FlowStateId targetId, CancellationToken token);

        /// <summary>Updates start after entry, pause before departure and resume if recovery retains the state.</summary>
        public virtual void Tick(float deltaSeconds) { }

        /// <summary>Runs under the same conditions as <see cref="Tick"/>.</summary>
        public virtual void FixedTick(float fixedDeltaSeconds) { }

        /// <summary>
        /// On <see cref="FlowMachine.Dispose"/> or unrecoverable failure, final cleanup calls Dispose
        /// directly without starting another ExitAsync or waiting for pending calls. Release all resources
        /// whether the state is active, has never entered, or is still entering or exiting.
        /// </summary>
        public abstract void Dispose();
    }
}
