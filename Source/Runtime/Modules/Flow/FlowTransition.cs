using System;

namespace Blanketmen.Hypnos.Flow
{
    /// <summary>The first match wins, starting at the deepest active state and working up to the root.</summary>
    public sealed class FlowTransition
    {
        public FlowSignalId SignalId { get; }

        /// <summary>Already active states on the target path stay entered. Children are never entered automatically.</summary>
        public FlowStateId TargetId { get; }

        /// <summary>
        /// Evaluated only for a matching signal. Null accepts it and false continues the search.
        /// An exception consumes the signal and propagates through Tick without starting a transition.
        /// </summary>
        public Func<bool> Condition { get; }

        /// <summary>
        /// Optional recovery target attempted before the failure state if the transition fails.
        /// Not attempted after a failed entry into the failure state, which ends the flow.
        /// If already active, it stays entered and only the failure callback receives the error.
        /// </summary>
        public FlowStateId? OverrideId { get; }

        /// <summary>Both the target and any recovery override must be defined in the same flow.</summary>
        public FlowTransition(FlowSignalId signalId, FlowStateId targetId, Func<bool> condition = null,
            FlowStateId? overrideId = null)
        {
            SignalId = signalId;
            TargetId = targetId;
            Condition = condition;
            OverrideId = overrideId;
        }
    }
}
