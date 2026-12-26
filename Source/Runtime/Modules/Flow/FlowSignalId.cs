using System;

namespace Blanketmen.Hypnos.Flow
{
    /// <summary>Case-sensitive within the flow. The default value represents entry without a signal.</summary>
    public readonly struct FlowSignalId : IEquatable<FlowSignalId>
    {
        public static bool operator ==(FlowSignalId left, FlowSignalId right) => left.Equals(right);
        public static bool operator !=(FlowSignalId left, FlowSignalId right) => !left.Equals(right);

        private readonly string name;

        /// <summary>False for a missing, empty or whitespace-only name.</summary>
        public bool IsValid => !string.IsNullOrWhiteSpace(name);

        public FlowSignalId(string name)
        {
            this.name = name;
        }

        public bool Equals(FlowSignalId other) => name == other.name;
        public override bool Equals(object obj) => obj is FlowSignalId other && Equals(other);
        public override int GetHashCode() => name?.GetHashCode() ?? 0;
        public override string ToString() => name ?? string.Empty;
    }
}
