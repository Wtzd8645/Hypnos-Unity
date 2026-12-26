using System.Threading;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>A dialog that returns a choice and takes no opening parameter.</summary>
    public abstract class DialogBase<TChoice> : DialogBase<System.ValueTuple, TChoice> { }

    /// <summary>Closing without a choice cancels WaitAsync, even when WaitForCloseAsync succeeds.</summary>
    public abstract class DialogBase<TParameter, TChoice> : GuiInterface<TParameter>
    {
        public bool CanCloseOnBack => entry.canCloseOnBack;

        /// <summary>Commits the first choice and starts closing. Subsequent choices are ignored.</summary>
        protected void Choose(TChoice choice) => Gui.Choose(entry, new GuiResult<TChoice>(choice));

        /// <summary>Canceling this wait leaves the dialog and other waiters intact.</summary>
        public UniTask<GuiResult<TChoice>> WaitAsync(CancellationToken cancellationToken = default)
        {
            Gui.EnsureActive();
            return entry.WaitForChoiceAsync<TChoice>(cancellationToken);
        }
    }
}
