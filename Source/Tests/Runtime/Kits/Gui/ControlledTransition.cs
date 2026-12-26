using Blanketmen.Hypnos.Gui;
using UnityEngine;

namespace Blanketmen.Hypnos.Tests.Gui
{
    public sealed class ControlledTransition : GuiTransition
    {
        public bool shouldHoldEntrance;
        public bool shouldHoldExit;
        private bool isWaiting;

        public bool IsExiting { get; private set; }
        public bool HasFinished { get; private set; }
        public int Entrances { get; private set; }

        public override void BeginEnter()
        {
            ++Entrances;
            isWaiting = shouldHoldEntrance;
            HasFinished = false;
            IsExiting = false;
            transform.localScale = Vector3.one * 0.5f;
        }

        public override void BeginExit()
        {
            isWaiting = shouldHoldExit;
            HasFinished = false;
            IsExiting = true;
        }

        public void Complete()
        {
            isWaiting = false;
        }

        public override bool Advance(float unscaledDeltaTime)
        {
            if (isWaiting)
            {
                return false;
            }
            HasFinished = true;
            transform.localScale = IsExiting ? Vector3.zero : Vector3.one;
            return true;
        }

        public override void ResetToShown()
        {
            isWaiting = false;
            HasFinished = true;
            IsExiting = false;
            transform.localScale = Vector3.one;
        }
    }
}
