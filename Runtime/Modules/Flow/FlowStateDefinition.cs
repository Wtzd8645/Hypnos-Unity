using System;
using System.Collections.Generic;

namespace Blanketmen.Hypnos.Flow
{
    /// <summary>Each flow owns one instance per definition, including states it never enters.</summary>
    public sealed class FlowStateDefinition
    {
        /// <summary>Must be valid and unique within the flow.</summary>
        public FlowStateId Id { get; }

        /// <summary>Null for a root. Parents stay active while their children are active.</summary>
        public FlowStateId? ParentId { get; }

        /// <summary>Return a distinct, non-null instance. The flow cannot start until all factories have returned.</summary>
        public Func<FlowMachine, FlowState> Factory { get; }

        /// <summary>Checked in declaration order.</summary>
        public IReadOnlyList<FlowTransition> Transitions { get; }

        /// <summary>Later changes to the supplied array do not affect the flow.</summary>
        public FlowStateDefinition(FlowStateId id, Func<FlowMachine, FlowState> factory,
            FlowStateId? parentId = null, params FlowTransition[] transitions)
        {
            Id = id;
            ParentId = parentId;
            Factory = factory;
            Transitions = Array.AsReadOnly((FlowTransition[])transitions?.Clone() ?? Array.Empty<FlowTransition>());
        }
    }
}
