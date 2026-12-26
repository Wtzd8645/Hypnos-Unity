using System;

namespace Blanketmen.Hypnos.Chrono
{
    public sealed class ClockTimer
    {
        private readonly double startSeconds;
        private readonly double intervalSeconds;
        private Clock clock;
        private Action callback;
        private int? remainingCount;
        private long nextIndex = 1;

        public bool IsActive => clock != null;
        public double RemainingSeconds => IsActive ? Math.Max(0d, DueSeconds - clock.ElapsedSeconds) : 0d;

        internal long StartOrder { get; }
        internal double DueSeconds => startSeconds + nextIndex * intervalSeconds;

        internal ClockTimer(Clock clock, long startOrder, double intervalSeconds, int? count, Action callback)
        {
            this.clock = clock;
            startSeconds = clock.ElapsedSeconds;
            this.intervalSeconds = intervalSeconds;
            remainingCount = count;
            this.callback = callback;
            StartOrder = startOrder;
            clock.Schedule(this);
        }

        public void Cancel()
        {
            clock?.Unschedule(this);
            End();
        }

        internal void End()
        {
            clock = null;
            callback = null;
        }

        internal void Notify()
        {
            Action notify = callback;
            if (--remainingCount == 0)
            {
                End();
            }
            else
            {
                nextIndex++;
                clock.Schedule(this);
            }
            notify();
        }
    }
}
