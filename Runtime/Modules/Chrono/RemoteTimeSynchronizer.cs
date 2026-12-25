using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Blanketmen.Hypnos.Chrono
{
    public sealed class RemoteTimeSynchronizer
    {
        public static double LocalSeconds => (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;

        private static bool IsFinite(double seconds) => !double.IsNaN(seconds) && !double.IsInfinity(seconds);

        public event Action<double> Jumped;

        private readonly RemoteTimeOptions options;
        private readonly Queue<(double RoundTrip, double Offset)> samples = new Queue<(double, double)>();
        private ChronoManager manager;

        private double lastReceiveSeconds;
        private double selectedRoundTrip;
        private double targetOffset;

        // Without a jump, keep the active offset independent of the target to preserve existing estimates exactly.
        // At any jump threshold, corrections can fall below a large offset's floating-point spacing. Carry the remainder.
        private double offset;
        private double correctionRemainder;
        private double evaluationSeconds;

        private double frameRemoteSeconds;
        private bool hasFrame;

        public bool IsValid => manager != null;
        public bool IsSynchronized { get; private set; }

        private double OffsetDifference => targetOffset - offset - correctionRemainder;

        internal RemoteTimeSynchronizer(ChronoManager manager, RemoteTimeOptions options)
        {
            this.manager = manager;
            this.options = options;
        }

        public bool AddSample(double remoteSeconds, double localSendSeconds, double localReceiveSeconds)
        {
            RequireValid();
            if (!IsFinite(remoteSeconds) || !IsFinite(localSendSeconds) || !IsFinite(localReceiveSeconds) ||
                localReceiveSeconds < localSendSeconds || (IsSynchronized && localReceiveSeconds < lastReceiveSeconds))
            {
                return false;
            }

            lastReceiveSeconds = localReceiveSeconds;
            if (samples.Count == options.SampleWindow)
            {
                samples.Dequeue();
            }
            samples.Enqueue((localReceiveSeconds - localSendSeconds,
                remoteSeconds - (localSendSeconds + localReceiveSeconds) * 0.5));

            selectedRoundTrip = double.PositiveInfinity;
            foreach ((double RoundTrip, double Offset) sample in samples)
            {
                if (sample.RoundTrip <= selectedRoundTrip)
                {
                    selectedRoundTrip = sample.RoundTrip;
                    targetOffset = sample.Offset;
                }
            }

            if (!IsSynchronized)
            {
                ApplyTarget();
                evaluationSeconds = localReceiveSeconds;
                IsSynchronized = true;
                return true;
            }

            double change = OffsetDifference;
            if (Math.Abs(change) > options.JumpThresholdSeconds)
            {
                ApplyTarget();
                Jumped?.Invoke(change);
            }
            return true;
        }

        private void ApplyTarget()
        {
            offset = targetOffset;
            correctionRemainder = 0d;
        }

        public bool TryGetRemoteSeconds(double localSeconds, out double remoteSeconds)
        {
            if (!IsFinite(localSeconds))
            {
                throw new ArgumentOutOfRangeException(nameof(localSeconds));
            }

            if (!IsSynchronized)
            {
                remoteSeconds = 0d;
                return false;
            }

            if (localSeconds > evaluationSeconds)
            {
                double limit = options.SlewRateLimit * (localSeconds - evaluationSeconds);
                double change = OffsetDifference;
                if (Math.Abs(change) <= limit)
                {
                    ApplyTarget();
                }
                else
                {
                    double correction = Math.Sign(change) * limit + correctionRemainder;
                    double next = offset + correction;
                    correctionRemainder = correction - (next - offset);
                    offset = next;
                }
                evaluationSeconds = localSeconds;
            }

            remoteSeconds = offset + (localSeconds + correctionRemainder);
            return true;
        }

        public bool TryGetErrorBoundSeconds(out double errorBoundSeconds)
        {
            errorBoundSeconds = IsSynchronized ? selectedRoundTrip * 0.5 + Math.Abs(OffsetDifference) : 0d;
            return IsSynchronized;
        }

        public bool TryGetFrameRemoteSeconds(out double remoteSeconds)
        {
            remoteSeconds = frameRemoteSeconds;
            return hasFrame;
        }

        internal void UpdateFrame(double localSeconds)
        {
            hasFrame = TryGetRemoteSeconds(localSeconds, out frameRemoteSeconds);
        }

        private void RequireValid()
        {
            if (!IsValid)
            {
                throw new InvalidOperationException("Cannot modify an invalid remote time synchronizer.");
            }
        }

        public void Reset()
        {
            RequireValid();
            hasFrame = false;
            frameRemoteSeconds = 0d;
            samples.Clear();
            IsSynchronized = false;
        }

        public void Remove()
        {
            if (!IsValid)
            {
                return;
            }

            manager.Remove(this);
            Invalidate();
        }

        internal void Invalidate()
        {
            Reset();
            Jumped = null;
            manager = null;
        }
    }
}
