using System;
using System.Collections.Generic;

namespace Blanketmen.Hypnos.Chrono
{
    public sealed class Clock
    {
        private static void ValidateRate(float rate, string parameterName)
        {
            if (!(rate >= 0f) || float.IsInfinity(rate))
            {
                throw new ArgumentOutOfRangeException(parameterName);
            }
        }

        private readonly List<Clock> children = new List<Clock>();
        private Clock parent;
        private float rate;
        private bool isPaused;

        // The earliest timer is last so dispatch can remove it without shifting the list.
        private readonly List<ClockTimer> timers = new List<ClockTimer>();
        private long nextTimerOrder;

        public bool IsValid { get; private set; } = true;

        public float Rate
        {
            get => rate;
            set
            {
                RequireValid();
                RequireChild();
                ValidateRate(value, nameof(value));
                rate = value;
            }
        }

        public bool IsPaused
        {
            get => isPaused;
            set
            {
                RequireValid();
                RequireChild();
                isPaused = value;
            }
        }

        public float EffectiveRate => !IsValid || IsStopped ? 0f : rate * (parent?.EffectiveRate ?? 1f);
        public float DeltaSeconds { get; private set; }
        public double ElapsedSeconds { get; private set; }

        // Multiplying zero by an infinite parent rate or delta would produce NaN.
        private bool IsStopped => isPaused || rate == 0f;

        internal Clock(Clock parent = null, float rate = 1f)
        {
            this.parent = parent;
            this.rate = rate;
        }

        public Clock CreateChild(float rate = 1f)
        {
            RequireValid();
            ValidateRate(rate, nameof(rate));
            Clock child = new Clock(this, rate);
            children.Add(child);
            return child;
        }

        internal void Advance(float seconds, float maxStepSeconds, List<Clock> dueClocks)
        {
            DeltaSeconds = IsStopped ? 0f : seconds * rate;
            ElapsedSeconds += DeltaSeconds;
            if (timers.Count > 0 && timers[timers.Count - 1].DueSeconds <= ElapsedSeconds)
            {
                dueClocks.Add(this);
            }

            float childStep = parent == null ? Math.Min(seconds, maxStepSeconds) : DeltaSeconds;
            foreach (Clock child in children)
            {
                child.Advance(childStep, maxStepSeconds, dueClocks);
            }
        }

        private void RequireValid()
        {
            if (!IsValid)
            {
                throw new InvalidOperationException("Cannot modify an invalid clock.");
            }
        }

        private void RequireChild()
        {
            if (parent == null)
            {
                throw new InvalidOperationException("Cannot change or remove the real clock.");
            }
        }

        public void Remove()
        {
            if (!IsValid)
            {
                return;
            }

            RequireChild();
            parent.children.Remove(this);
            Invalidate();
        }

        internal void Invalidate()
        {
            IsValid = false;
            DeltaSeconds = 0f;
            parent = null;
            foreach (Clock child in children)
            {
                child.Invalidate();
            }
            children.Clear();
            foreach (ClockTimer timer in timers)
            {
                timer.End();
            }
            timers.Clear();
        }

        public ClockTimer StartTimer(double seconds, Action callback)
        {
            return StartTimer(seconds, 1, callback, nameof(seconds));
        }

        public ClockTimer StartRepeatingTimer(double intervalSeconds, Action callback)
        {
            return StartTimer(intervalSeconds, null, callback, nameof(intervalSeconds));
        }

        public ClockTimer StartRepeatingTimer(double intervalSeconds, int count, Action callback)
        {
            return StartTimer(intervalSeconds, count, callback, nameof(intervalSeconds));
        }

        private ClockTimer StartTimer(double interval, int? count, Action callback, string intervalName)
        {
            RequireValid();
            if (!(interval > 0d) || double.IsInfinity(interval))
            {
                throw new ArgumentOutOfRangeException(intervalName);
            }
            if (count < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            return new ClockTimer(this, nextTimerOrder++, interval, count, callback);
        }

        internal void Schedule(ClockTimer timer)
        {
            int index = timers.Count;
            while (index > 0)
            {
                ClockTimer previous = timers[index - 1];
                if (previous.DueSeconds > timer.DueSeconds ||
                    (previous.DueSeconds == timer.DueSeconds && previous.StartOrder > timer.StartOrder))
                {
                    break;
                }
                index--;
            }
            timers.Insert(index, timer);
        }

        internal void Unschedule(ClockTimer timer)
        {
            timers.Remove(timer);
        }

        internal void NotifyDueTimers()
        {
            while (timers.Count > 0)
            {
                ClockTimer timer = timers[timers.Count - 1];
                if (timer.DueSeconds > ElapsedSeconds)
                {
                    break;
                }

                timers.RemoveAt(timers.Count - 1);
                timer.Notify();
            }
        }
    }
}
