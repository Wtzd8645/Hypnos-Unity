using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Interpolates one property between its hidden value and its authored, fully shown value.</summary>
    public abstract class GuiTweenTransition<TTarget, TValue> : GuiTransition where TTarget : Component
    {
        [SerializeField] private TTarget target;
        [SerializeField, Min(0f)] private float duration = 0.2f;

        private TTarget shownTarget;
        private TValue shown;
        private TValue start;
        private TValue end;
        private float elapsed;

        private protected TTarget Target => target;

        public sealed override void BeginEnter() => Begin(true);

        public sealed override void BeginExit() => Begin(false);

        private void Begin(bool isEntering)
        {
            if (!CanPlay())
            {
                return;
            }

            // An interrupted or completed exit can leave the target short of its shown value.
            if (shownTarget != target)
            {
                shownTarget = target;
                shown = Read(target);
            }

            TValue hidden = GetHidden(shown);
            start = isEntering ? hidden : Read(target);
            end = isEntering ? shown : hidden;
            elapsed = 0f;
            IsPlaying = true;
            if (isEntering)
            {
                Apply(target, start, end, 0f);
            }
        }

        public sealed override bool Advance(float unscaledDeltaTime)
        {
            if (!IsPlaying || !CanPlay())
            {
                return true;
            }

            elapsed += unscaledDeltaTime;
            IsPlaying = elapsed < duration;
            Apply(target, start, end, IsPlaying ? elapsed / duration : 1f);
            return !IsPlaying;
        }

        public sealed override void ResetToShown()
        {
            IsPlaying = false;
            if (shownTarget != null)
            {
                Apply(shownTarget, shown, shown, 1f);
            }
        }

        private bool CanPlay()
        {
            if (isActiveAndEnabled && target != null)
            {
                return true;
            }

            Logging.Record(LogLevel.Error, Logging.HypnosCategory, GetType().Name,
                "Transition is disabled or missing its target.", ("Object", name));
            ResetToShown();
            return false;
        }

        private protected abstract TValue Read(TTarget target);
        private protected abstract TValue GetHidden(TValue shown);
        private protected abstract void Apply(TTarget target, TValue start, TValue end, float progress);
    }
}
