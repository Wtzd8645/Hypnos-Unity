using System;

namespace Blanketmen.Hypnos.Flow
{
    /// <summary>Case-sensitive within the flow. The default value represents an absent source or destination.</summary>
    public readonly struct FlowStateId : IEquatable<FlowStateId>
    {
        public static bool operator ==(FlowStateId left, FlowStateId right) => left.Equals(right);
        public static bool operator !=(FlowStateId left, FlowStateId right) => !left.Equals(right);

        private readonly string name;

        /// <summary>False for a missing, empty or whitespace-only name.</summary>
        public bool IsValid => !string.IsNullOrWhiteSpace(name);

        public FlowStateId(string name)
        {
            this.name = name;
        }

        public bool Equals(FlowStateId other) => name == other.name;
        public override bool Equals(object obj) => obj is FlowStateId other && Equals(other);
        public override int GetHashCode() => name?.GetHashCode() ?? 0;
        public override string ToString() => name ?? string.Empty;
    }
}
