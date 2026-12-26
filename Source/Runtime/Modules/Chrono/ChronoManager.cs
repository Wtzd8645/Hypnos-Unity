using System;
using System.Collections.Generic;

namespace Blanketmen.Hypnos.Chrono
{
    public sealed class ChronoManager : IDisposable
    {
        public const float DefaultMaxStepSeconds = 1f / 3f;

        private readonly List<Clock> dueClocks = new List<Clock>();
        private readonly List<RemoteTimeSynchronizer> synchronizers = new List<RemoteTimeSynchronizer>();
        private bool isAdvancing;

        public float MaxStepSeconds { get; }
        public Clock RealClock { get; }

        public ChronoManager(float maxStepSeconds = DefaultMaxStepSeconds)
        {
            if (!(maxStepSeconds > 0f) || float.IsInfinity(maxStepSeconds))
            {
                throw new ArgumentOutOfRangeException(nameof(maxStepSeconds));
            }

            MaxStepSeconds = maxStepSeconds;
            RealClock = new Clock();
        }

        public void Advance(float realDeltaSeconds)
        {
            RequireActive();
            if (isAdvancing)
            {
                throw new InvalidOperationException("Cannot advance time during an advance.");
            }
            if (!(realDeltaSeconds >= 0f) || float.IsInfinity(realDeltaSeconds))
            {
                throw new ArgumentOutOfRangeException(nameof(realDeltaSeconds));
            }

            isAdvancing = true;
            try
            {
                double now = RemoteTimeSynchronizer.LocalSeconds;
                RealClock.Advance(realDeltaSeconds, MaxStepSeconds, dueClocks);
                foreach (RemoteTimeSynchronizer synchronizer in synchronizers)
                {
                    synchronizer.UpdateFrame(now);
                }
                foreach (Clock clock in dueClocks)
                {
                    if (!RealClock.IsValid)
                    {
                        break;
                    }
                    clock.NotifyDueTimers();
                }
            }
            finally
            {
                dueClocks.Clear();
                isAdvancing = false;
            }
        }

        private void RequireActive()
        {
            if (!RealClock.IsValid)
            {
                throw new ObjectDisposedException(nameof(ChronoManager));
            }
        }

        public void Dispose()
        {
            if (RealClock.IsValid)
            {
                RealClock.Invalidate();
                foreach (RemoteTimeSynchronizer synchronizer in synchronizers)
                {
                    synchronizer.Invalidate();
                }
                synchronizers.Clear();
            }
        }

        public RemoteTimeSynchronizer CreateRemoteTimeSynchronizer(RemoteTimeOptions options = null)
        {
            RequireActive();
            RemoteTimeSynchronizer synchronizer = new RemoteTimeSynchronizer(this, options ?? new RemoteTimeOptions());
            synchronizers.Add(synchronizer);
            return synchronizer;
        }

        internal void Remove(RemoteTimeSynchronizer synchronizer)
        {
            synchronizers.Remove(synchronizer);
        }
    }
}
