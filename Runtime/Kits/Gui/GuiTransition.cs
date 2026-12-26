using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>
    /// Changes the appearance of one interface while it enters or exits.
    /// The GUI decides when to play it and advances it with unscaled time.
    /// </summary>
    public abstract class GuiTransition : MonoBehaviour
    {
        private protected bool IsPlaying { get; set; }

        /// <summary>
        /// Current change to the interface root's anchoredPosition in root Canvas reference pixels.
        /// Override when moving a toast, snackbar or callout so placement preserves the offset.
        /// Placement reads this after BeginEnter or BeginExit and until all transitions on the
        /// interface finish, including when this transition finishes before the others.
        /// </summary>
        public virtual Vector2 RootOffset => Vector2.zero;

        /// <summary>Starts entering from the hidden appearance. Shows the hidden appearance before returning.</summary>
        public abstract void BeginEnter();

        /// <summary>Starts exiting from the current appearance, including one left by an unfinished entrance.</summary>
        public abstract void BeginExit();

        /// <summary>Advances the entrance or exit in progress.</summary>
        /// <returns><c>true</c> once it has completed.</returns>
        public abstract bool Advance(float unscaledDeltaTime);

        /// <summary>Ends any entrance or exit at once and restores the fully shown appearance.</summary>
        public abstract void ResetToShown();
    }
}
