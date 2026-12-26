using System;

namespace Blanketmen.Hypnos.Gui
{
    internal sealed class ScrollMotion
    {
        private const float VelocityWindow = .08f;
        private const float HoldDuration = .1f;

        private double velocity;
        private double lastDragTime;
        private float remaining;

        internal double Position { get; set; }
        internal bool IsDragging { get; private set; }
        internal bool IsAnimating => remaining > 0;

        internal void Stop()
        {
            IsDragging = false;
            velocity = 0;
            remaining = 0;
        }

        internal void Begin(double time)
        {
            Stop();
            IsDragging = true;
            lastDragTime = time;
        }

        internal void Drag(double delta, double time, float frameDuration)
        {
            Position += delta;
            float elapsed = Math.Max(.001f, (float)(time - lastDragTime));
            // A single long frame with movement is still part of the swipe.
            if (elapsed >= HoldDuration && elapsed > frameDuration)
            {
                velocity = 0;
            }
            // Weight the recent motion by elapsed time, so a noisy final frame cannot
            // dominate release speed. Only pointer movement contributes, never layout shifts.
            double weight = Math.Exp(-elapsed / VelocityWindow);
            velocity = velocity * weight + delta / elapsed * (1 - weight);
            lastDragTime = time;
        }

        internal void Release(double time)
        {
            float pause = (float)(time - lastDragTime);
            velocity = pause >= HoldDuration ? 0 : velocity * Math.Exp(-pause / VelocityWindow);
            IsDragging = false;
        }

        internal void Animate(float duration)
        {
            Stop();
            remaining = duration;
        }

        internal void Advance(float deltaTime, double target)
        {
            if (IsDragging)
            {
                return;
            }

            if (IsAnimating)
            {
                float fraction = Math.Min(1, deltaTime / remaining);
                Position += (target - Position) * fraction;
                remaining = Math.Max(0, remaining - deltaTime);
            }
            else if (Math.Abs(velocity) > 1)
            {
                double decay = Math.Exp(-6 * deltaTime);
                Position += velocity * (1 - decay) / 6;
                velocity *= decay;
            }
        }
    }
}
