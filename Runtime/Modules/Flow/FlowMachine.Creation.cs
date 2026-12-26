using System;
using System.Collections.Generic;
using System.Linq;

namespace Blanketmen.Hypnos.Flow
{
    public sealed partial class FlowMachine
    {
        private sealed class Node
        {
            public FlowStateDefinition Definition { get; }
            public Node[] Path { get; set; }
            public FlowState State { get; set; }

            public Node(FlowStateDefinition definition)
            {
                Definition = definition;
            }
        }

        private readonly Dictionary<FlowStateId, Node> nodes = new Dictionary<FlowStateId, Node>();

        /// <summary>
        /// Validates the entire graph before invoking factories in declaration order.
        /// The initial state may have ancestors. The failure state must be a root.
        /// </summary>
        /// <remarks>
        /// The required onFailure callback receives each unexpected entry, exit or cancellation
        /// callback error before recovery, including cancellation exceptions but excluding assertions.
        /// After the flow ends, it receives only late non-cancellation errors. An assertion from the
        /// callback ends a running flow. Its other exceptions go to UniTask's unobserved exception
        /// handler and do not interrupt recovery.
        /// </remarks>
        public FlowMachine(IEnumerable<FlowStateDefinition> states, FlowStateId initialId,
            FlowStateId failureId, Action<Exception> onFailure)
        {
            this.onFailure = onFailure ?? throw new ArgumentNullException(nameof(onFailure));
            if (states == null)
            {
                throw new ArgumentNullException(nameof(states));
            }

            List<Node> ordered = new List<Node>();
            foreach (FlowStateDefinition definition in states)
            {
                if (definition == null)
                {
                    throw new ArgumentException("Missing state definition.", nameof(states));
                }
                Node node = new Node(definition);
                if (!definition.Id.IsValid || definition.Factory == null || !nodes.TryAdd(definition.Id, node))
                {
                    throw new ArgumentException($"Invalid or duplicate state '{definition.Id}'.", nameof(states));
                }
                ordered.Add(node);
            }

            Node requestedInitialNode = RequireNode(initialId);
            failureNode = RequireNode(failureId);
            if (failureNode.Definition.ParentId.HasValue)
            {
                throw new ArgumentException($"Failure state '{failureId}' must be a root.", nameof(failureId));
            }
            foreach (Node node in ordered)
            {
                Validate(node);
            }

            // Keep identities even if a factory calls Dispose before returning a previous instance.
            List<FlowState> created = new List<FlowState>(ordered.Count);
            foreach (Node node in ordered)
            {
                try
                {
                    FlowState state = node.Definition.Factory(this);
                    if (state == null || created.Any(other => ReferenceEquals(state, other)))
                    {
                        throw new InvalidOperationException("The state factory must return a distinct instance.");
                    }
                    node.State = state;
                    created.Add(state);
                    if (isEnded)
                    {
                        throw new ObjectDisposedException(nameof(FlowMachine));
                    }
                }
                catch (Exception error)
                {
                    List<Exception> errors = new List<Exception> { error };
                    End(errors);
                    string message = $"Could not create state '{node.Definition.Id}'.";
                    if (errors.Count > 1)
                    {
                        throw new AggregateException(message, errors);
                    }
                    throw new InvalidOperationException(message, error);
                }
            }
            // Assign last so RunAsync rejects calls from factories until construction is complete.
            initialNode = requestedInitialNode;
        }

        private Node RequireNode(FlowStateId id, FlowStateId? source = null)
        {
            if (!nodes.TryGetValue(id, out Node node))
            {
                string location = source.HasValue ? $" in state '{source}'" : string.Empty;
                throw new ArgumentException($"Undefined state '{id}'{location}.");
            }
            return node;
        }

        private void Validate(Node node)
        {
            List<Node> ancestry = new List<Node> { node };
            Node currentNode = node;
            while (currentNode.Definition.ParentId.HasValue)
            {
                currentNode = RequireNode(currentNode.Definition.ParentId.Value, currentNode.Definition.Id);
                if (ancestry.Count == nodes.Count)
                {
                    throw new ArgumentException($"Parent cycle at '{currentNode.Definition.Id}'.");
                }
                ancestry.Add(currentNode);
            }
            ancestry.Reverse();
            node.Path = ancestry.ToArray();

            FlowStateId id = node.Definition.Id;
            foreach (FlowTransition transition in node.Definition.Transitions)
            {
                if (transition == null || !transition.SignalId.IsValid)
                {
                    throw new ArgumentException($"Invalid transition from '{id}'.");
                }
                RequireNode(transition.TargetId, id);
                if (transition.OverrideId.HasValue)
                {
                    RequireNode(transition.OverrideId.Value, id);
                }
            }
        }

        private void DisposeStates(List<Exception> errors)
        {
            foreach (Node node in nodes.Values.OrderByDescending(node => node.Path.Length))
            {
                try
                {
                    node.State?.Dispose();
                }
                catch (Exception error)
                {
                    errors.Add(error);
                }
                node.State = null;
            }
        }
    }
}
