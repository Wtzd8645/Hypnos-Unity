using System;

namespace Blanketmen.Hypnos.Network
{
    /// <summary>Identifies a single server connection, including after its slot has been reused.</summary>
    public readonly struct ConnectionHandle : IEquatable<ConnectionHandle>
    {
        private readonly object identity;

        internal ConnectionHandle(object identity) => this.identity = identity;

        public bool Equals(ConnectionHandle other) => ReferenceEquals(identity, other.identity);

        public override bool Equals(object obj) => obj is ConnectionHandle other && Equals(other);

        public override int GetHashCode() => identity?.GetHashCode() ?? 0;

        public static bool operator ==(ConnectionHandle left, ConnectionHandle right) => left.Equals(right);

        public static bool operator !=(ConnectionHandle left, ConnectionHandle right) => !left.Equals(right);
    }
}
