using System;

namespace Blanketmen.Hypnos.Flow
{
    /// <summary>
    /// All states entered on the way to the same target share this information.
    /// Both IDs are invalid during startup, including recovery from a startup error.
    /// </summary>
    public readonly struct FlowEntry
    {
        /// <summary>The deepest state when the transition began.</summary>
        public FlowStateId SourceId { get; }

        /// <summary>Recovery preserves the original signal.</summary>
        public FlowSignalId SignalId { get; }

        /// <summary>
        /// Null if no error occurred, even for a normal transition to the failure state.
        /// Multiple errors are grouped in an AggregateException in the order they occurred.
        /// </summary>
        public Exception Failure { get; }

        internal FlowEntry(FlowStateId sourceId, FlowSignalId signalId, Exception failure)
        {
            SourceId = sourceId;
            SignalId = signalId;
            Failure = failure;
        }
    }
}
