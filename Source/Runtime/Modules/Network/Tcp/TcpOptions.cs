using System;

namespace Blanketmen.Hypnos.Network
{
    /// <summary>Per-communicator totals or individual server connection limits. Sizes are bytes.</summary>
    public class TcpLimits
    {
        public int MaxPendingEvents { get; set; } = 1024;
        public int MaxPendingReceiveBytes { get; set; } = 4 * 1024 * 1024;
        public int MaxPendingSends { get; set; } = 1024;
        public int MaxPendingSendBytes { get; set; } = 4 * 1024 * 1024;

        internal void Validate(int minimumReceiveBytes)
        {
            if (MaxPendingEvents <= 0) throw new ArgumentOutOfRangeException(nameof(MaxPendingEvents));
            if (MaxPendingReceiveBytes < minimumReceiveBytes) throw new ArgumentOutOfRangeException(nameof(MaxPendingReceiveBytes));
            if (MaxPendingSends <= 0) throw new ArgumentOutOfRangeException(nameof(MaxPendingSends));
            if (MaxPendingSendBytes <= 0) throw new ArgumentOutOfRangeException(nameof(MaxPendingSendBytes));
        }

        internal TcpLimits Copy() => (TcpLimits)MemberwiseClone();
    }

    /// <summary>Copied at construction. A server's MaxPendingEvents also bounds active listeners
    /// plus undelivered listen failures outside the event queue, counted separately from that queue.</summary>
    public sealed class TcpOptions : TcpLimits
    {
        internal const int MaxBufferSize = 0x7FEFFFFF;

        /// <summary>Null permits delivery of the entire prefix present at the start of Update.</summary>
        public int? MaxEventsPerUpdate { get; set; }
        public int StreamBufferSize { get; set; } = 16 * 1024;
        public int MaxFrameSize { get; set; } = 64 * 1024;

        /// <summary>Total drain and remote close time from the first normal close.</summary>
        public TimeSpan DisconnectTimeout { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>Per address, starting after DNS resolution.</summary>
        public TimeSpan ConnectAttemptTimeout { get; set; } = TimeSpan.FromSeconds(10);

        public int MaxConnections { get; set; } = 128;

        /// <summary>Use IPv6Any to accept both IPv4 and IPv6 on one listener.</summary>
        public bool IsDualMode { get; set; }

        /// <summary>Server only. Each accepted connection has a separate usage count.</summary>
        public TcpLimits PerConnection { get; set; } = new TcpLimits();

        internal TcpOptions Snapshot(bool isServer, bool isStream)
        {
            if (isStream)
            {
                if (StreamBufferSize <= 0 || StreamBufferSize > MaxBufferSize)
                    throw new ArgumentOutOfRangeException(nameof(StreamBufferSize));
            }
            else if (MaxFrameSize <= 0 || MaxFrameSize > MaxBufferSize)
            {
                throw new ArgumentOutOfRangeException(nameof(MaxFrameSize));
            }

            if (DisconnectTimeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(DisconnectTimeout));
            int minimumReceiveBytes = isStream ? 1 : MaxFrameSize;
            Validate(minimumReceiveBytes);
            TcpOptions copy = (TcpOptions)MemberwiseClone();
            if (isServer)
            {
                if (MaxConnections <= 0) throw new ArgumentOutOfRangeException(nameof(MaxConnections));
                if (PerConnection == null) throw new ArgumentNullException(nameof(PerConnection));
                PerConnection.Validate(minimumReceiveBytes);
                copy.PerConnection = PerConnection.Copy();
            }
            else
            {
                if (ConnectAttemptTimeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(ConnectAttemptTimeout));
                copy.PerConnection = null;
            }

            return copy;
        }
    }
}
