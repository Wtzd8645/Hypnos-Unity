using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>
    /// Samples a dedicated Animator using the GUI clock. Use full paths to non-looping states on layer 0
    /// with no outgoing transitions. Mirror the entrance in the exit clip for seamless interruptions.
    /// </summary>
    public sealed class GuiAnimatorTransition : GuiTransition
    {
        [SerializeField] private Animator target;
        [SerializeField] private string enterState = "Base Layer.Enter";
        [SerializeField] private string exitState = "Base Layer.Exit";

        private int state;
        private float progress;
        private float duration;
        private float originalSpeed;

        private void OnDestroy() => Stop();

        public override void BeginEnter() => Begin(enterState, 0f);

        public override void BeginExit()
        {
            float start = IsPlaying && state == Animator.StringToHash(enterState) ? 1f - progress : 0f;
            Begin(exitState, start);
        }

        private void Begin(string path, float start)
        {
            state = Animator.StringToHash(path);
            if (!isActiveAndEnabled || !CanSample(state))
            {
                Stop();
                Logging.Record(LogLevel.Error, Logging.HypnosCategory, nameof(GuiAnimatorTransition),
                    "Cannot play transition. Check the transition, Animator and layer 0 state.",
                    ("State", path), ("Object", name));
                return;
            }

            if (!IsPlaying)
            {
                originalSpeed = target.speed;
            }
            IsPlaying = true;
            progress = start;
            duration = Sample(state, progress);
            if (float.IsInfinity(duration) || float.IsNaN(duration))
            {
                Stop();
                Logging.Record(LogLevel.Error, Logging.HypnosCategory, nameof(GuiAnimatorTransition),
                    "Animator state has no finite duration.", ("State", path), ("Object", name));
            }
        }

        public override bool Advance(float unscaledDeltaTime)
        {
            if (!IsPlaying)
            {
                return true;
            }

            if (!isActiveAndEnabled || !CanSample(state))
            {
                Logging.Record(LogLevel.Error, Logging.HypnosCategory, nameof(GuiAnimatorTransition),
                    "The Animator transition, target or state is no longer available.", ("Object", name));
                ResetToShown();
                return true;
            }

            progress = duration > 0f ? Mathf.Min(1f, progress + unscaledDeltaTime / duration) : 1f;
            Sample(state, progress);
            if (progress >= 1f)
            {
                Stop();
            }
            return !IsPlaying;
        }

        public override void ResetToShown()
        {
            Stop();
            int shown = Animator.StringToHash(enterState);
            if (CanSample(shown))
            {
                Sample(shown, 1f);
            }
        }

        private bool CanSample(int hash)
        {
            return target != null && target.isActiveAndEnabled && target.runtimeAnimatorController != null
                && target.HasState(0, hash);
        }

        private float Sample(int hash, float normalizedTime)
        {
            // At speed zero Unity reports an infinite state length. Pause only between samples.
            float speed = target.speed;
            target.speed = 1f;
            target.Play(hash, 0, normalizedTime);
            target.Update(0f);
            float length = target.GetCurrentAnimatorStateInfo(0).length;
            target.speed = IsPlaying ? 0f : speed;
            return length;
        }

        private void Stop()
        {
            if (IsPlaying && target != null)
            {
                target.speed = originalSpeed;
            }
            IsPlaying = false;
        }
    }
}
